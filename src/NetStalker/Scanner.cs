using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using NetStalker.MainLogic;
using NetStalker.Properties;
using PacketDotNet;
using SharpPcap;
using SharpPcap.LibPcap;

namespace NetStalker;

public static class Scanner
{
	private const int FastScanMinMs = 1200;

	private const int FastScanMaxMs = 2200;

	private const int FastScanIdleExitMs = 550;

	private const int DnsResolveTimeoutMs = 1200;

	private const int MibIpNetTypeDynamic = 3;

	private static readonly PhysicalAddress ZeroMac = PhysicalAddress.Parse("00-00-00-00-00-00");

	private static readonly PhysicalAddress BroadcastMac = PhysicalAddress.Parse("FF-FF-FF-FF-FF-FF");

	public static readonly object ClientLock = new object();

	public static LibPcapLiveDevice capturedevice;

	public static bool BackgroundScanDisabled;

	public static bool LoadingBarCalled;

	public static Dictionary<IPAddress, PhysicalAddress> ClientList;

	public static Task ScannerTask;

	public static Timer DiscoveryTimer;

	public static IPAddress myipaddress;

	public static string Root;

	private static long LastDiscoveryTicks;

	private static PacketArrivalEventHandler ActivePacketHandler;

	private static CancellationTokenSource ScanCts;

	private static IView LastView;

	[DllImport("iphlpapi.dll", SetLastError = true)]
	private static extern int GetIpNetTable(IntPtr pIpNetTable, ref int pdwSize, bool bOrder);

	[StructLayout(LayoutKind.Sequential)]
	private struct MIB_IPNETROW
	{
		public int dwIndex;
		public int dwPhysAddrLen;
		[MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
		public byte[] bPhysAddr;
		public int dwAddr;
		public int dwType;
	}

	private static LibPcapLiveDevice ResolveCaptureDevice(string interfaceFriendlyName)
	{
		CaptureDeviceList instance = CaptureDeviceList.New();

		LibPcapLiveDevice matched = null;
		foreach (ILiveDevice item in instance)
		{
			if (item is LibPcapLiveDevice dev && !string.IsNullOrEmpty(interfaceFriendlyName) && (dev.Interface?.FriendlyName == interfaceFriendlyName || dev.Name == interfaceFriendlyName || dev.Description == interfaceFriendlyName))
			{
				matched = dev;
				break;
			}
		}

		if (matched == null && AppConfiguration.LocalIp != null)
		{
			foreach (ILiveDevice item2 in instance)
			{
				if (item2 is LibPcapLiveDevice dev2 && dev2.Interface?.Addresses != null && dev2.Interface.Addresses.Any((PcapAddress a) => a.Addr?.ipAddress?.Equals(AppConfiguration.LocalIp) == true))
				{
					matched = dev2;
					break;
				}
			}
		}

		if (matched == null && !string.IsNullOrEmpty(AppConfiguration.AdapterName))
		{
			matched = instance.OfType<LibPcapLiveDevice>().FirstOrDefault((LibPcapLiveDevice d) => string.Equals(d.Name, AppConfiguration.AdapterName, StringComparison.OrdinalIgnoreCase));
		}

		return matched;
	}

	private static void DetachAndCloseCaptureDevice()
	{
		if (capturedevice == null)
		{
			return;
		}
		try
		{
			if (ActivePacketHandler != null)
			{
				capturedevice.OnPacketArrival -= ActivePacketHandler;
				ActivePacketHandler = null;
			}
		}
		catch
		{
		}
		try
		{
			if (capturedevice.Started)
			{
				capturedevice.StopCapture();
			}
		}
		catch
		{
		}
		try
		{
			if (capturedevice.Opened)
			{
				capturedevice.Close();
			}
		}
		catch
		{
		}
		try
		{
			capturedevice.Dispose();
		}
		catch
		{
		}
		capturedevice = null;
	}

	private static void SafeUiUpdate(IView view, Action action)
	{
		if (view?.MainForm == null || view.MainForm.IsDisposed)
		{
			return;
		}
		try
		{
			if (view.MainForm.InvokeRequired)
			{
				view.MainForm.BeginInvoke(action);
			}
			else
			{
				action();
			}
		}
		catch
		{
		}
	}

	private static int GetActiveInterfaceIndex()
	{
		try
		{
			foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
			{
				if (nic.OperationalStatus != OperationalStatus.Up)
				{
					continue;
				}
				IPInterfaceProperties props = nic.GetIPProperties();
				if (props?.UnicastAddresses != null && props.UnicastAddresses.Any((UnicastIPAddressInformation u) => u.Address != null && u.Address.Equals(myipaddress)))
				{
					return props.GetIPv4Properties()?.Index ?? 0;
				}
			}
		}
		catch
		{
		}
		return 0;
	}

	private static void SeedFromKernelArpCache(IView view, CancellationToken token)
	{
		if (myipaddress == null || myipaddress.Equals(IPAddress.None))
		{
			return;
		}
		int activeIfIndex = GetActiveInterfaceIndex();
		List<IPAddress> cachedIps = new List<IPAddress>();

		try
		{
			int size = 0;
			GetIpNetTable(IntPtr.Zero, ref size, false);
			if (size <= 0)
			{
				return;
			}
			IntPtr buffer = Marshal.AllocCoTaskMem(size);
			try
			{
				if (GetIpNetTable(buffer, ref size, false) != 0)
				{
					return;
				}
				int count = Marshal.ReadInt32(buffer);
				IntPtr rowPtr = IntPtr.Add(buffer, 4);
				int rowSize = Marshal.SizeOf(typeof(MIB_IPNETROW));
				for (int i = 0; i < count; i++)
				{
					MIB_IPNETROW row = (MIB_IPNETROW)Marshal.PtrToStructure(rowPtr, typeof(MIB_IPNETROW));
					rowPtr = IntPtr.Add(rowPtr, rowSize);
					if (row.dwType != MibIpNetTypeDynamic || row.dwPhysAddrLen != 6)
					{
						continue;
					}
					if (activeIfIndex > 0 && row.dwIndex != activeIfIndex)
					{
						continue;
					}
					IPAddress ip = new IPAddress(BitConverter.GetBytes(row.dwAddr));
					if (!Tools.AreCompatibleIPs(ip, myipaddress, AppConfiguration.NetworkSize))
					{
						continue;
					}
					byte[] macBytes = new byte[6];
					Array.Copy(row.bPhysAddr, macBytes, 6);
					// Skip multicast or broadcast MACs
					if ((macBytes[0] & 0x01) != 0)
					{
						continue;
					}
					PhysicalAddress mac = new PhysicalAddress(macBytes);
					if (mac.Equals(ZeroMac) || mac.Equals(BroadcastMac))
					{
						continue;
					}
					RegisterDevice(ip, mac, view);
					cachedIps.Add(ip);
				}
			}
			finally
			{
				Marshal.FreeCoTaskMem(buffer);
			}
		}
		catch
		{
		}

		// Verify cached entries asynchronously with SendARP so live ones refresh timestamp.
		if (cachedIps.Count > 0)
		{
			_ = Task.Run(() =>
			{
				Parallel.ForEach(cachedIps, new ParallelOptions { MaxDegreeOfParallelism = 16, CancellationToken = token }, (IPAddress ip) =>
				{
					if (token.IsCancellationRequested)
					{
						return;
					}
					PhysicalAddress confirmedMac = Tools.ResolveMacViaArp(ip);
					if (confirmedMac != null)
					{
						RegisterDevice(ip, confirmedMac, view);
					}
				});
			}, token);
		}
	}

	private static void StartSendArpSweep(IView view, CancellationToken token)
	{
		if (myipaddress == null || myipaddress.Equals(IPAddress.None) || view == null)
		{
			return;
		}
		string localSubnet24 = Tools.GetRoot(myipaddress, 1);
		if (string.IsNullOrEmpty(localSubnet24))
		{
			return;
		}

		Task.Run(() =>
		{
			try
			{
				ThreadPool.GetMinThreads(out int minWorker, out int minIo);
				if (minWorker < 64 || minIo < 64)
				{
					ThreadPool.SetMinThreads(Math.Max(64, minWorker), Math.Max(64, minIo));
				}

				// Probe /24 hosts not yet found using 32 concurrent Windows SendARP workers
				// (avoids overflowing the Wi-Fi AP/Windows ARP queue while discovering sleeping phones).
				Parallel.For(1, 255, new ParallelOptions { MaxDegreeOfParallelism = 32, CancellationToken = token }, (int host) =>
				{
					if (token.IsCancellationRequested)
					{
						return;
					}
					if (!IPAddress.TryParse(localSubnet24 + host, out IPAddress targetIp))
					{
						return;
					}
					bool alreadyKnown;
					lock (ClientLock)
					{
						alreadyKnown = ClientList != null && ClientList.ContainsKey(targetIp);
					}
					if (alreadyKnown)
					{
						return;
					}
					PhysicalAddress mac = Tools.ResolveMacViaArp(targetIp);
					if (mac != null && !mac.Equals(ZeroMac) && !mac.Equals(BroadcastMac))
					{
						RegisterDevice(targetIp, mac, view);
					}
				});
			}
			catch (OperationCanceledException)
			{
			}
			catch
			{
			}
		}, token);
	}

	public static void StartScan(IView view, string InterfaceFriendlyName)
	{
		LastView = view;
		myipaddress = AppConfiguration.LocalIp;
		Root = Tools.GetRoot(myipaddress, AppConfiguration.NetworkSize);
		BackgroundScanDisabled = true;

		try
		{
			ScanCts?.Cancel();
			ScanCts?.Dispose();
		}
		catch
		{
		}
		ScanCts = new CancellationTokenSource();
		CancellationToken scanToken = ScanCts.Token;

		if (capturedevice != null)
		{
			DetachAndCloseCaptureDevice();
		}
		if (ClientList == null)
		{
			ClientList = new Dictionary<IPAddress, PhysicalAddress>();
		}
		if (Main.Devices == null)
		{
			Main.Devices = new ConcurrentDictionary<IPAddress, Device>();
		}

		LibPcapLiveDevice libPcapLiveDevice = ResolveCaptureDevice(InterfaceFriendlyName);
		if (libPcapLiveDevice == null)
		{
			SafeUiUpdate(view, () =>
			{
				view.DeviceCountIndicator.Text = "No capture device found";
				view.PictureBox.Image = Resources.color_error;
				view.ScanToggle.Enabled = true;
				Main.OperationIsInProgress = false;
			});
			return;
		}

		capturedevice = libPcapLiveDevice;
		try
		{
			if (!capturedevice.Opened)
			{
				DeviceConfiguration config = new DeviceConfiguration
				{
					Mode = DeviceModes.Promiscuous,
					ReadTimeout = 50,
					Immediate = true
				};
				config.ConfigurationFailed += (_, _) => { };
				capturedevice.Open(config);
			}
			capturedevice.Filter = "arp";
			myipaddress = AppConfiguration.LocalIp;

			if (string.IsNullOrEmpty(Settings.Default.GatewayMac) && !AppConfiguration.GatewayIp.Equals(IPAddress.None))
			{
				PhysicalAddress resolvedGw = Tools.ResolveGatewayMacWithRetry(AppConfiguration.GatewayIp, 3, 120);
				if (resolvedGw != null)
				{
					Settings.Default.GatewayMac = resolvedGw.ToString();
					Settings.Default.Save();
				}
			}

			// Start real-time ARP capture before probing so no fast responses are missed.
			BackgroundScanDisabled = false;
			ActivePacketHandler = (_, e) =>
			{
				if (!BackgroundScanDisabled)
				{
					ProcessPacket(e, view);
				}
			};
			capturedevice.OnPacketArrival -= ActivePacketHandler;
			capturedevice.OnPacketArrival += ActivePacketHandler;
			if (!capturedevice.Started)
			{
				capturedevice.StartCapture();
			}
		}
		catch
		{
			DetachAndCloseCaptureDevice();
			Main.OperationIsInProgress = false;
			SafeUiUpdate(view, () =>
			{
				view.DeviceCountIndicator.Text = "Waiting for adapter...";
				view.PictureBox.Image = Resources.color_error;
				view.ScanToggle.Enabled = true;
				view.SnifferToggle.Enabled = true;
				view.LimiterToggle.Enabled = true;
			});
			return;
		}

		// Seed local machine & Windows dynamic ARP table immediately (0-5ms).
		if (myipaddress != null && !myipaddress.Equals(IPAddress.None) && capturedevice.MacAddress != null)
		{
			RegisterDevice(myipaddress, capturedevice.MacAddress, view);
		}
		SeedFromKernelArpCache(view, scanToken);

		Interlocked.Exchange(ref LastDiscoveryTicks, DateTime.UtcNow.Ticks);

		// Kick off Windows kernel SendARP sweep in background for sleeping Wi-Fi phones.
		StartSendArpSweep(view, scanToken);

		ScannerTask = Task.Run(async () =>
		{
			try
			{
				Stopwatch stopwatch = Stopwatch.StartNew();
				await ProbeDevices().ConfigureAwait(false);

				while (stopwatch.ElapsedMilliseconds < FastScanMaxMs && !scanToken.IsCancellationRequested)
				{
					await Task.Delay(100, scanToken).ConfigureAwait(false);

					long elapsed = stopwatch.ElapsedMilliseconds;
					int pct = Math.Min(99, (int)((float)elapsed / FastScanMaxMs * 100f));
					SafeUiUpdate(view, () =>
					{
						view.DeviceCountIndicator.Text = $"Scanning {pct}%";
					});

					if (elapsed >= FastScanMinMs)
					{
						int countSnapshot;
						lock (ClientLock)
						{
							countSnapshot = ClientList.Count;
						}
						long msSinceLastDiscovery = (DateTime.UtcNow.Ticks - Interlocked.Read(ref LastDiscoveryTicks)) / TimeSpan.TicksPerMillisecond;
						if (countSnapshot >= 2 && msSinceLastDiscovery >= FastScanIdleExitMs)
						{
							break;
						}
					}
				}

				stopwatch.Stop();
				Main.OperationIsInProgress = false;
				BackgroundScanStart(view);
			}
			catch (OperationCanceledException)
			{
				Main.OperationIsInProgress = false;
			}
			catch (Exception ex)
			{
				Main.OperationIsInProgress = false;
				SafeUiUpdate(view, () =>
				{
					view.DeviceCountIndicator.Text = "Error: " + ex.Message;
					view.PictureBox.Image = Resources.color_error;
					view.ScanToggle.Enabled = true;
					view.SnifferToggle.Enabled = true;
					view.LimiterToggle.Enabled = true;
				});
			}
		});
	}

	public static void BackgroundScanStart(IView view)
	{
		BackgroundScanDisabled = false;
		if (capturedevice != null && capturedevice.Opened && !capturedevice.Started)
		{
			try
			{
				capturedevice.StartCapture();
			}
			catch
			{
			}
		}

		SafeUiUpdate(view, () =>
		{
			int countSnapshot;
			lock (ClientLock)
			{
				countSnapshot = ClientList?.Count ?? 0;
			}
			view.DeviceCountIndicator.Text = countSnapshot + " device(s) found";
			view.PictureBox.Image = Resources.color_ok;
			view.CurrentOperationStatusIndicator.Text = "READY";
			view.CurrentOperationStatusIndicator.ForeColor = FluentTheme.StatusOnline;
			view.ScanToggle.Enabled = true;
			view.SnifferToggle.Enabled = true;
			view.LimiterToggle.Enabled = true;
			view.MainForm?.ReapplyActivePolicies();
		});

		StartDescoveryTimer(delayFirstRun: true);
		if (!LoadingBarCalled)
		{
			CallTheLoadingBar(view);
		}
	}

	public static void StartDescoveryTimer()
	{
		StartDescoveryTimer(delayFirstRun: false);
	}

	private static void StartDescoveryTimer(bool delayFirstRun)
	{
		try
		{
			int period = AppConfiguration.NetworkSize switch
			{
				1 => 30000,
				2 => 60000,
				_ => 90000
			};
			int dueTime = delayFirstRun ? period : (AppConfiguration.NetworkSize <= 1 ? 7000 : 15000);

			if (DiscoveryTimer == null)
			{
				DiscoveryTimer = new Timer(ProbingHandler, null, dueTime, period);
			}
			else
			{
				DiscoveryTimer.Change(dueTime, period);
			}
		}
		catch
		{
		}
	}

	public static void StopDiscoveryTimer()
	{
		if (DiscoveryTimer != null)
		{
			DiscoveryTimer.Dispose();
			DiscoveryTimer = null;
		}
	}

	public static async void ProbingHandler(object stateInfo)
	{
		if (DiscoveryTimer == null)
		{
			return;
		}
		try
		{
			DiscoveryTimer.Change(-1, -1);
			await ProbeDevices().ConfigureAwait(false);
			StartDescoveryTimer(delayFirstRun: true);
		}
		catch
		{
		}
	}

	private static void SendArpProbe(IPAddress targetIp)
	{
		if (targetIp == null || targetIp.Equals(IPAddress.None) || capturedevice == null || !capturedevice.Opened)
		{
			return;
		}
		try
		{
			PhysicalAddress localMac = capturedevice.MacAddress;
			if (localMac == null)
			{
				return;
			}
			ArpPacket payloadPacket = new ArpPacket(ArpOperation.Request, ZeroMac, targetIp, localMac, myipaddress);
			EthernetPacket p = new EthernetPacket(localMac, BroadcastMac, EthernetType.Arp)
			{
				PayloadPacket = payloadPacket
			};
			capturedevice.SendPacket(p);
		}
		catch
		{
		}
	}

	private static void ProbeSubnet24(string subnetRoot)
	{
		if (string.IsNullOrEmpty(subnetRoot))
		{
			return;
		}
		for (int i = 1; i <= 254; i++)
		{
			if (capturedevice == null || !capturedevice.Opened)
			{
				break;
			}
			if (IPAddress.TryParse(subnetRoot + i, out IPAddress targetIp))
			{
				SendArpProbe(targetIp);
			}
			// Pace broadcast bursts to prevent overflowing Wi-Fi AP transmit queues.
			if (i % 16 == 0)
			{
				Thread.Sleep(15);
			}
		}
	}

	public static async Task ProbeDevices()
	{
		await Task.Run(() =>
		{
			if (capturedevice == null || !capturedevice.Opened)
			{
				return;
			}

			if (LastView != null && !Main.OperationIsInProgress)
			{
				CancellationToken token = ScanCts?.Token ?? CancellationToken.None;
				SeedFromKernelArpCache(LastView, token);
			}

			// Always probe the gateway first so the router appears almost immediately.
			IPAddress gatewayIp = AppConfiguration.GatewayIp;
			if (gatewayIp != null && !gatewayIp.Equals(IPAddress.None))
			{
				SendArpProbe(gatewayIp);
			}

			if (AppConfiguration.NetworkSize <= 1)
			{
				ProbeSubnet24(Root);
				return;
			}

			// For /16 or /8 campus networks, probe the active /24 (and gateway /24 if different)
			// instead of millions of empty addresses that stall discovery.
			string localSubnet24 = Tools.GetRoot(myipaddress, 1);
			ProbeSubnet24(localSubnet24);

			if (gatewayIp != null && !gatewayIp.Equals(IPAddress.None))
			{
				string gwSubnet24 = Tools.GetRoot(gatewayIp, 1);
				if (!string.Equals(gwSubnet24, localSubnet24, StringComparison.Ordinal))
				{
					ProbeSubnet24(gwSubnet24);
				}
			}

			if (AppConfiguration.NetworkSize == 2 && myipaddress != null)
			{
				byte[] bytes = myipaddress.GetAddressBytes();
				if (bytes.Length == 4)
				{
					string prefix16 = $"{bytes[0]}.{bytes[1]}.";
					for (int delta = -2; delta <= 2; delta++)
					{
						if (delta == 0)
						{
							continue;
						}
						int thirdOctet = bytes[2] + delta;
						if (thirdOctet >= 0 && thirdOctet <= 255)
						{
							ProbeSubnet24($"{prefix16}{thirdOctet}.");
						}
					}
				}
			}
		}).ConfigureAwait(false);
	}

	public static async Task RestoreDevice(Device device)
	{
		if (device == null || device.IP == null || device.MAC == null)
		{
			return;
		}

		await Task.Run(() =>
		{
			try
			{
				LibPcapLiveDevice liveDev = (capturedevice != null && capturedevice.Opened) ? capturedevice : Blocker_Redirector.BRDevice;
				if (liveDev == null || !liveDev.Opened)
				{
					try
					{
						liveDev = (LibPcapLiveDevice)CaptureDeviceList.New()[AppConfiguration.AdapterName];
						liveDev.Open(DeviceModes.Promiscuous);
					}
					catch
					{
					}
				}

				if (liveDev == null || !liveDev.Opened)
				{
					return;
				}

				PhysicalAddress localMac = liveDev.MacAddress ?? AppConfiguration.LocalMac;
				PhysicalAddress gatewayMac = AppConfiguration.GatewayMac;
				IPAddress gatewayIp = AppConfiguration.GatewayIp;

				if ((gatewayMac == null || gatewayMac.Equals(PhysicalAddress.None)) && Main.Devices != null)
				{
					if (Main.Devices.TryGetValue(gatewayIp, out var gwDev) && gwDev.MAC != null)
					{
						gatewayMac = gwDev.MAC;
					}
				}

				if (gatewayMac == null || gatewayMac.Equals(PhysicalAddress.None))
				{
					return;
				}

				// Restore Target Device: Tell victim device that Gateway IP has Gateway MAC
				// Ethernet header source must be local adapter MAC to prevent Wi-Fi driver error 31
				ArpPacket arpToDevice = new ArpPacket(ArpOperation.Response, device.MAC, device.IP, gatewayMac, gatewayIp);
				EthernetPacket ethToDevice = new EthernetPacket(localMac, device.MAC, EthernetType.Arp)
				{
					PayloadPacket = arpToDevice
				};

				// Restore Gateway: Tell Router that Target IP has Target MAC
				ArpPacket arpToGateway = new ArpPacket(ArpOperation.Response, gatewayMac, gatewayIp, device.MAC, device.IP);
				EthernetPacket ethToGateway = new EthernetPacket(localMac, gatewayMac, EthernetType.Arp)
				{
					PayloadPacket = arpToGateway
				};

				// Broadcast variants for complete cache restoration
				ArpPacket arpBcastDevice = new ArpPacket(ArpOperation.Response, AppConfiguration.BroadcastMac, device.IP, gatewayMac, gatewayIp);
				EthernetPacket ethBcastDevice = new EthernetPacket(localMac, AppConfiguration.BroadcastMac, EthernetType.Arp)
				{
					PayloadPacket = arpBcastDevice
				};

				ArpPacket arpBcastGateway = new ArpPacket(ArpOperation.Response, AppConfiguration.BroadcastMac, gatewayIp, device.MAC, device.IP);
				EthernetPacket ethBcastGateway = new EthernetPacket(localMac, AppConfiguration.BroadcastMac, EthernetType.Arp)
				{
					PayloadPacket = arpBcastGateway
				};

				for (int i = 0; i < 5; i++)
				{
					try
					{
						liveDev.SendPacket(ethToDevice);
						liveDev.SendPacket(ethToGateway);
						liveDev.SendPacket(ethBcastDevice);
						liveDev.SendPacket(ethBcastGateway);
					}
					catch
					{
						break;
					}
					Thread.Sleep(25);
				}
			}
			catch
			{
			}
		});
	}

	public static void PauseForNetworkDrop(IView view = null)
	{
		BackgroundScanDisabled = true;
		Main.OperationIsInProgress = false;
		try
		{
			ScanCts?.Cancel();
			ScanCts?.Dispose();
			ScanCts = null;
		}
		catch
		{
		}
		StopDiscoveryTimer();
		DetachAndCloseCaptureDevice();
		if (ScannerTask != null)
		{
			try
			{
				if (!ScannerTask.IsCompleted)
				{
					ScannerTask.Wait(400);
				}
				ScannerTask.Dispose();
			}
			catch
			{
			}
			ScannerTask = null;
		}
		if (view != null && LoadingBarCalled)
		{
			StopTheLoadingBar(view);
		}
	}

	public static void CloseAllCaptures(IView view = null)
	{
		BackgroundScanDisabled = true;
		try
		{
			ScanCts?.Cancel();
			ScanCts?.Dispose();
			ScanCts = null;
		}
		catch
		{
		}
		StopDiscoveryTimer();
		DetachAndCloseCaptureDevice();
		if (ScannerTask != null)
		{
			try
			{
				if (!ScannerTask.IsCompleted)
				{
					ScannerTask.Wait(500);
				}
				ScannerTask.Dispose();
			}
			catch
			{
			}
			ScannerTask = null;
		}
		if (view != null && LoadingBarCalled)
		{
			StopTheLoadingBar(view);
		}
	}

	public static void CallTheLoadingBar(IView view)
	{
		SafeUiUpdate(view, () =>
		{
			view.LoadingBar.Enabled = true;
			view.LoadingBar.Show();
			LoadingBarCalled = true;
		});
	}

	public static void StopTheLoadingBar(IView view)
	{
		SafeUiUpdate(view, () =>
		{
			view.LoadingBar.Enabled = false;
			view.LoadingBar.Visible = false;
			view.LoadingBar.Hide();
			LoadingBarCalled = false;
		});
	}

	public static async Task<string> GetHostName(Device device)
	{
		if (Main.DeviceFriendlyNames.TryGetValue(device.MAC.ToString(), out var value))
		{
			return value;
		}
		Task<IPHostEntry> lookupTask = Dns.GetHostEntryAsync(device.IP);
		_ = lookupTask.ContinueWith((Task<IPHostEntry> t) => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
		Task completed = await Task.WhenAny(lookupTask, Task.Delay(DnsResolveTimeoutMs)).ConfigureAwait(false);
		if (completed != lookupTask)
		{
			return device.IP.ToString();
		}
		IPHostEntry entry = await lookupTask.ConfigureAwait(false);
		return string.IsNullOrWhiteSpace(entry?.HostName) ? device.IP.ToString() : entry.HostName;
	}

	public static async Task<string> GetVendorInfo(string MAC)
	{
		VendorClass vendorClass = await VendorAPI.GetVendorInfo(MAC).ConfigureAwait(false);
		if (vendorClass == null || vendorClass.data == null)
		{
			return string.Empty;
		}
		return vendorClass.data.organization_name ?? string.Empty;
	}

	private static void ResolveDeviceMetadataAsync(Device device, string mac, string ip, bool hasFriendlyName, IView view)
	{
		Task hostTask = hasFriendlyName
			? Task.CompletedTask
			: Task.Run(async () =>
			{
				try
				{
					device.DeviceName = await GetHostName(device).ConfigureAwait(false);
				}
				catch
				{
					device.DeviceName = ip;
				}
				UpdateDeviceRow(view, device);
			});

		Task vendorTask = !string.IsNullOrEmpty(device.ManName) && device.ManName != "Getting information..."
			? Task.CompletedTask
			: Task.Run(async () =>
			{
				try
				{
					device.ManName = await GetVendorInfo(mac).ConfigureAwait(false);
				}
				catch
				{
					device.ManName = string.Empty;
				}
				UpdateDeviceRow(view, device);
			});

		_ = Task.WhenAll(hostTask, vendorTask);
	}

	private static void UpdateDeviceRow(IView view, Device device)
	{
		if (view?.DeviceListView == null || view.DeviceListView.IsDisposed)
		{
			return;
		}
		try
		{
			view.DeviceListView.BeginInvoke((Action)(() =>
			{
				if (!view.DeviceListView.IsDisposed)
				{
					view.DeviceListView.UpdateObject(device);
				}
			}));
		}
		catch
		{
		}
	}

	private static void RegisterDevice(IPAddress ipAddress, PhysicalAddress hardwareAddress, IView view)
	{
		if (ipAddress == null || hardwareAddress == null || ipAddress.ToString() == "0.0.0.0")
		{
			return;
		}
		if (ClientList == null || Main.Devices == null)
		{
			return;
		}

		bool added = false;
		lock (ClientLock)
		{
			if (!ClientList.ContainsKey(ipAddress))
			{
				ClientList.Add(ipAddress, hardwareAddress);
				added = true;
			}
			else if (Main.Devices.TryGetValue(ipAddress, out Device existing))
			{
				existing.TimeSinceLastArp = DateTime.Now;
			}
		}

		if (!added)
		{
			return;
		}

		Interlocked.Exchange(ref LastDiscoveryTicks, DateTime.UtcNow.Ticks);
		string mac = Tools.GetMACString(hardwareAddress);
		string ip = ipAddress.ToString();
		string macKey = mac.Replace(":", "");
		bool hasFriendlyName = Main.DeviceFriendlyNames.TryGetValue(macKey, out string friendlyName);
		string cachedVendor = VendorAPI.TryGetCachedVendor(mac);

		Device device = new Device
		{
			IP = ipAddress,
			MAC = PhysicalAddress.Parse(macKey),
			DeviceName = hasFriendlyName ? friendlyName : "Resolving...",
			ManName = cachedVendor ?? "Getting information...",
			DeviceStatus = "Online",
			TimeSinceLastArp = DateTime.Now
		};

		Main.Devices.TryAdd(ipAddress, device);
		if (view?.DeviceListView != null && !view.DeviceListView.IsDisposed)
		{
			try
			{
				view.DeviceListView.BeginInvoke((Action)(async () =>
				{
					if (view.DeviceListView.IsDisposed)
					{
						return;
					}
					view.DeviceListView.AddObject(device);
					await view.MainForm.OnItemAdded(device);
					if (!Main.OperationIsInProgress)
					{
						int total;
						lock (ClientLock)
						{
							total = ClientList.Count;
						}
						view.DeviceCountIndicator.Text = total + " device(s) found";
					}
				}));
			}
			catch
			{
			}
		}

		ResolveDeviceMetadataAsync(device, mac, ip, hasFriendlyName, view);
	}

	public static void ProcessPacket(PacketCapture packetCapture, IView view)
	{
		RawCapture packet = packetCapture.GetPacket();
		if (packet == null)
		{
			return;
		}
		Packet packet2 = Packet.ParsePacket(packet.LinkLayerType, packet.Data);
		ArpPacket arpPacket = packet2?.Extract<ArpPacket>();
		if (arpPacket == null)
		{
			return;
		}
		if (arpPacket.SenderProtocolAddress.Equals(AppConfiguration.GatewayIp) && string.IsNullOrEmpty(Settings.Default.GatewayMac))
		{
			Settings.Default.GatewayMac = arpPacket.SenderHardwareAddress.ToString();
			Settings.Default.Save();
		}
		if (Tools.AreCompatibleIPs(arpPacket.SenderProtocolAddress, myipaddress, AppConfiguration.NetworkSize))
		{
			RegisterDevice(arpPacket.SenderProtocolAddress, arpPacket.SenderHardwareAddress, view);
		}
	}
}
