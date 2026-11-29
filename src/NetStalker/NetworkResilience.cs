using System;
using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using NetStalker.MainLogic;
using NetStalker.Properties;

namespace NetStalker;

public sealed class SavedDevicePolicy
{
	public bool Blocked { get; set; }

	public bool Redirected { get; set; }

	public bool Limited { get; set; }

	public int DownloadCap { get; set; }

	public int UploadCap { get; set; }
}

/// <summary>
/// Monitors Wi-Fi / LAN interface changes, Windows lock/unlock, and power resume events
/// so NetVanguard automatically recovers Npcap captures and re-applies active Block/Redirect/
/// Limiter/WebFilter policies without requiring close, reopen, or manual refresh.
/// </summary>
public static class NetworkResilience
{
	private static readonly ConcurrentDictionary<string, SavedDevicePolicy> RememberedPolicies = new ConcurrentDictionary<string, SavedDevicePolicy>(StringComparer.OrdinalIgnoreCase);

	private static Main _mainForm;
	private static string _preferredFriendlyName;
	private static string _preferredAdapterId;
	private static string _lastIp;
	private static string _lastGateway;
	private static string _lastGatewayMac;

	private static Timer _watchdogTimer;
	private static volatile bool _monitoringStarted;
	private static volatile bool _disposed;
	private static volatile bool _networkDown;
	private static volatile bool _wantsAutoScan;
	private static int _checkInProgress;
	private static DateTime _lastHandleRecoveryUtc = DateTime.MinValue;

	public static bool IsNetworkDown => _networkDown;

	public static bool WantsAutoScan => _wantsAutoScan;

	public static string NormalizeMacKey(PhysicalAddress mac)
	{
		if (mac == null)
		{
			return null;
		}
		string raw = mac.ToString();
		if (string.IsNullOrWhiteSpace(raw))
		{
			return null;
		}
		return raw.Replace(":", "").Replace("-", "").Trim().ToUpperInvariant();
	}

	public static void RememberPolicy(Device device)
	{
		string macKey = NormalizeMacKey(device?.MAC);
		if (string.IsNullOrEmpty(macKey) || device.IsGateway || device.IsLocalDevice)
		{
			return;
		}
		if (!device.Blocked && !device.Redirected && !device.Limited)
		{
			RememberedPolicies.TryRemove(macKey, out _);
			return;
		}

		RememberedPolicies[macKey] = new SavedDevicePolicy
		{
			Blocked = device.Blocked,
			Redirected = device.Redirected,
			Limited = device.Limited,
			DownloadCap = device.DownloadCap,
			UploadCap = device.UploadCap
		};
		_wantsAutoScan = true;
	}

	public static void ClearPolicy(PhysicalAddress mac)
	{
		string macKey = NormalizeMacKey(mac);
		if (!string.IsNullOrEmpty(macKey))
		{
			RememberedPolicies.TryRemove(macKey, out _);
		}
	}

	public static bool TryGetPolicy(PhysicalAddress mac, out SavedDevicePolicy policy)
	{
		policy = null;
		string macKey = NormalizeMacKey(mac);
		if (string.IsNullOrEmpty(macKey))
		{
			return false;
		}
		return RememberedPolicies.TryGetValue(macKey, out policy);
	}

	public static void ClearAllRememberedPolicies()
	{
		RememberedPolicies.Clear();
	}

	public static bool HasAnyRememberedPolicy()
	{
		return !RememberedPolicies.IsEmpty;
	}

	public static void NotifyScanStarted()
	{
		_wantsAutoScan = true;
	}

	public static void StartMonitoring(Main mainForm, string friendlyName)
	{
		_mainForm = mainForm;
		_preferredFriendlyName = friendlyName;
		_disposed = false;

		try
		{
			foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
			{
				if (string.Equals(nic.Name, friendlyName, StringComparison.OrdinalIgnoreCase))
				{
					_preferredAdapterId = nic.Id;
					break;
				}
			}
		}
		catch
		{
		}

		_lastIp = Settings.Default.LocalIp;
		_lastGateway = Settings.Default.Gateway;
		_lastGatewayMac = Settings.Default.GatewayMac;

		if (!_monitoringStarted)
		{
			_monitoringStarted = true;
			try
			{
				NetworkChange.NetworkAvailabilityChanged += OnNetworkChanged;
				NetworkChange.NetworkAddressChanged += OnNetworkChanged;
				SystemEvents.PowerModeChanged += OnPowerModeChanged;
				SystemEvents.SessionSwitch += OnSessionSwitch;
			}
			catch
			{
			}
		}

		if (_watchdogTimer == null)
		{
			_watchdogTimer = new Timer((_) => TriggerCheck(delayMs: 0), null, 3000, 3000);
		}
		else
		{
			_watchdogTimer.Change(3000, 3000);
		}
	}

	public static void StopMonitoring()
	{
		_disposed = true;
		try
		{
			_watchdogTimer?.Dispose();
			_watchdogTimer = null;
		}
		catch
		{
		}

		if (_monitoringStarted)
		{
			_monitoringStarted = false;
			try
			{
				NetworkChange.NetworkAvailabilityChanged -= OnNetworkChanged;
				NetworkChange.NetworkAddressChanged -= OnNetworkChanged;
				SystemEvents.PowerModeChanged -= OnPowerModeChanged;
				SystemEvents.SessionSwitch -= OnSessionSwitch;
			}
			catch
			{
			}
		}
	}

	private static void OnNetworkChanged(object sender, EventArgs e)
	{
		TriggerCheck(delayMs: 400);
	}

	private static void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
	{
		if (e.Mode == PowerModes.Resume && !_disposed)
		{
			_ = Task.Run(() => PowerKeepAwakeManager.RefreshAfterResume());
			TriggerCheck(delayMs: 1200);
		}
	}

	private static void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
	{
		if (_disposed)
		{
			return;
		}
		if (e.Reason == SessionSwitchReason.SessionLock)
		{
			_ = Task.Run(() => PowerKeepAwakeManager.RefreshAfterResume());
		}
		else if (e.Reason == SessionSwitchReason.SessionUnlock)
		{
			_ = Task.Run(() => PowerKeepAwakeManager.RefreshAfterResume());
			_mainForm?.InvokeOnUiSafe(() => _mainForm.OnSessionUnlockedRefresh());
			TriggerCheck(delayMs: 500);
		}
	}

	private static void TriggerCheck(int delayMs)
	{
		if (_disposed || _mainForm == null || string.IsNullOrEmpty(_preferredFriendlyName))
		{
			return;
		}
		if (Interlocked.CompareExchange(ref _checkInProgress, 1, 0) != 0)
		{
			return;
		}

		_ = Task.Run(async () =>
		{
			try
			{
				if (delayMs > 0)
				{
					await Task.Delay(delayMs).ConfigureAwait(false);
				}
				if (_disposed)
				{
					return;
				}
				await CheckAndRecoverAsync().ConfigureAwait(false);
			}
			catch
			{
			}
			finally
			{
				Interlocked.Exchange(ref _checkInProgress, 0);
			}
		});
	}

	private static async Task CheckAndRecoverAsync()
	{
		ActiveAdapterSnapshot snapshot = Tools.TryGetAdapterSnapshot(_preferredFriendlyName, _preferredAdapterId, resolveGatewayMac: false, includePcapName: false);
		if (!snapshot.IsConnected)
		{
			if (!_networkDown)
			{
				_networkDown = true;
				Scanner.PauseForNetworkDrop(_mainForm);
				Blocker_Redirector.PauseForNetworkDrop();
				_mainForm?.InvokeOnUiSafe(() => _mainForm.EnterNetworkWaitState());
			}
			return;
		}

		string curIp = snapshot.LocalIp?.ToString() ?? "";
		string curGw = snapshot.GatewayIp?.ToString() ?? "";
		bool endpointChanged = !string.Equals(curIp, _lastIp, StringComparison.OrdinalIgnoreCase) || !string.Equals(curGw, _lastGateway, StringComparison.OrdinalIgnoreCase);

		bool brDead = Blocker_Redirector.BRMainSwitch && (Blocker_Redirector.BRDevice == null || !Blocker_Redirector.BRDevice.Opened);
		bool scanDead = _wantsAutoScan && !Main.OperationIsInProgress && (Scanner.capturedevice == null || !Scanner.capturedevice.Opened);

		if (!_networkDown && !endpointChanged && !brDead && !scanDead)
		{
			return;
		}

		if (!_networkDown && !endpointChanged && (DateTime.UtcNow - _lastHandleRecoveryUtc).TotalSeconds < 15)
		{
			return;
		}

		// Debounce slightly after Wi-Fi link up so DHCP & gateway ARP finish settling.
		if (_networkDown || endpointChanged)
		{
			await Task.Delay(1200).ConfigureAwait(false);
			if (_disposed)
			{
				return;
			}
		}

		ActiveAdapterSnapshot settled = Tools.TryGetAdapterSnapshot(_preferredFriendlyName, _preferredAdapterId, resolveGatewayMac: true, includePcapName: true);
		if (!settled.IsConnected)
		{
			_networkDown = true;
			return;
		}

		string settledIp = settled.LocalIp?.ToString() ?? "";
		string settledGw = settled.GatewayIp?.ToString() ?? "";
		string settledGwMac = settled.GatewayMac?.ToString() ?? "";

		if (!string.IsNullOrEmpty(settled.FriendlyName))
		{
			Settings.Default.FriendlyName = settled.FriendlyName;
		}
		if (!string.IsNullOrEmpty(settled.AdapterName))
		{
			Settings.Default.AdapterName = settled.AdapterName;
		}
		Settings.Default.LocalIp = settledIp;
		Settings.Default.LocalMac = settled.LocalMac?.ToString() ?? Settings.Default.LocalMac;
		Settings.Default.Gateway = settledGw;
		Settings.Default.GatewayMac = settledGwMac;
		Settings.Default.NetMask = settled.SubnetMask ?? Settings.Default.NetMask;
		Settings.Default.NetSize = settled.NetSize > 0 ? settled.NetSize : Settings.Default.NetSize;
		Settings.Default.BroadcastAddress = settled.BroadcastAddress ?? Settings.Default.BroadcastAddress;
		Settings.Default.Save();

		_lastIp = settledIp;
		_lastGateway = settledGw;
		_lastGatewayMac = settledGwMac;

		bool wasDownOrChanged = _networkDown || endpointChanged;
		_networkDown = false;
		_lastHandleRecoveryUtc = DateTime.UtcNow;

		if (wasDownOrChanged)
		{
			Scanner.PauseForNetworkDrop(_mainForm);
			Blocker_Redirector.PauseForNetworkDrop();
			bool autoRescan = _wantsAutoScan || WebFilterManager.IsActive || !RememberedPolicies.IsEmpty || (_mainForm != null && _mainForm.HasGlobalRuleActive);
			_mainForm?.InvokeOnUiSafe(() => _mainForm.ResumeAfterNetworkReconnect(autoRescan, clearDeviceList: true));
		}
		else
		{
			if (brDead)
			{
				Blocker_Redirector.PauseForNetworkDrop();
				Blocker_Redirector.BRMainSwitch = true;
				Blocker_Redirector.BlockAndRedirect();
			}
			if (scanDead)
			{
				Scanner.PauseForNetworkDrop(_mainForm);
				_mainForm?.InvokeOnUiSafe(() => _mainForm.ResumeAfterNetworkReconnect(autoRescan: true, clearDeviceList: false));
			}
		}
	}
}
