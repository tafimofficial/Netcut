using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;
using BrightIdeasSoftware;
using NetStalker.Forms.Information;
using NetStalker.MainLogic;
using NetStalker.Properties;
using NetStalker.ToastNotifications;

namespace NetStalker;

public class Main : Form, IView
{
	public static bool OperationIsInProgress;

	public static ConcurrentDictionary<IPAddress, Device> Devices;

	public static Dictionary<string, string> DeviceFriendlyNames = new Dictionary<string, string>();

	public TextOverlay ListOverlay;

	private readonly Timer ValuesTimer;

	private readonly Timer AliveTimer;

	private readonly Timer PacketCountTimer;

	private bool ResizeDone;

	public bool TrayExitFlag;

	private IContainer components;

	public NotifyIcon TrayIcon;

	public HotItemStyle DarkHot;

	public HeaderFormatStyle DarkHeaders;

	public ImageList IconList;

	public HotItemStyle LightHot;

	public HeaderFormatStyle LightHeaders;

	public ToolTip Tooltip;

	private ContextMenuStrip DeviceMenu;

	private ToolStripMenuItem SetName;

	private ToolStripMenuItem ClearName;

	public FastObjectListView DeviceList;

	private OLVColumn olvColumn1;

	private OLVColumn olvColumn2;

	private OLVColumn olvColumn3;

	private OLVColumn olvColumn9;

	private OLVColumn olvColumn4;

	private OLVColumn olvColumn5;

	private OLVColumn olvColumn6;

	private OLVColumn olvColumn8;

	private OLVColumn olvColumn7;

	private Panel BottomPanel;

	private Button ScanButton;

	public PictureBox LoadingIndicator;

	public PictureBox OpIndicator;

	private Button RefreshButton;

	private Button OptionsButton;

	private Button FormHelpButton;

	private Button AboutButton;

	private Label label4;

	private Label DeviceCountLabel;

	private Label CurrentOperationStatusLabel;

	private Button SnifferButton;

	private Button WebFilterButton;

	private Button LimiterButton;

	private ImageList ButtonIcons;

	private Label Divider1;

	private ContextMenuStrip TrayMenu;

	private ToolStripMenuItem sHOWToolStripMenuItem;

	private ToolStripMenuItem eXITToolStripMenuItem;

	private Label Separator;

	private CheckBox RedirectAllCheck;

	private CheckBox BlockAllCheck;

	private Panel HeaderPanel;

	private PictureBox LogoBox;

	private Label TitleLabel;

	private Label SubtitleLabel;

	private Label AdapterInfoBadge;

	private Button BgGuardButton;

	private Panel HeaderBottomLine;

	private Panel ListWrapperPanel;

	private Panel ListCardPanel;

	private Panel RightStatusPanel;

	public static bool BlockAll { get; set; }

	public static bool RedirectAll { get; set; }

	public bool HasGlobalRuleActive => BlockAll || RedirectAll;

	public FastObjectListView DeviceListView => DeviceList;

	public Label DeviceCountIndicator => DeviceCountLabel;

	public Label CurrentOperationStatusIndicator => CurrentOperationStatusLabel;

	public Main MainForm => this;

	public PictureBox LoadingBar => LoadingIndicator;

	public PictureBox PictureBox => OpIndicator;

	public Button SnifferToggle => SnifferButton;

	public Button LimiterToggle => LimiterButton;

	public Button ScanToggle => ScanButton;

	protected override void OnHandleCreated(EventArgs e)
	{
		FluentTheme.EnableImmersiveDarkMode(Handle);
	}

	public Main(string[] args = null)
	{
		InitializeComponent();
		DoubleBuffered = true;
		olvColumn1.ImageGetter = (object rowObject) =>
		{
			Device d = rowObject as Device;
			if (d == null) return "pc";
			if (d.IsGateway) return "router";
			return d.IsLocalDevice ? "local" : "pc";
		};
		olvColumn1.GroupKeyGetter = (object rowObject) =>
		{
			Device device = rowObject as Device;
			if (device.IsGateway)
			{
				return "Gateway";
			}
			return device.IsLocalDevice ? "Own Device" : "Devices";
		};
		olvColumn1.GroupKeyToTitleConverter = (object key) => key.ToString();
		DeviceList.ShowGroups = true;
		DeviceList.UseCellFormatEvents = true;
		DeviceList.FormatCell += (object s, FormatCellEventArgs e) =>
		{
			if (e.Model is Device device)
			{
				if (e.Column == olvColumn4)
				{
					if (device.Blocked && !device.Redirected)
					{
						e.SubItem.ForeColor = FluentTheme.StatusBlocked;
						e.SubItem.Font = FluentTheme.BoldFont;
					}
					else if (device.Redirected)
					{
						e.SubItem.ForeColor = FluentTheme.StatusWarning;
						e.SubItem.Font = FluentTheme.BoldFont;
					}
					else if (device.IsGateway || string.Equals(device.DeviceStatus, "Online", StringComparison.OrdinalIgnoreCase))
					{
						e.SubItem.ForeColor = FluentTheme.StatusOnline;
						e.SubItem.Font = FluentTheme.BoldFont;
					}
					else
					{
						e.SubItem.ForeColor = FluentTheme.TextSecondary;
					}
				}
				else if (e.Column == olvColumn1)
				{
					if (device.IsGateway)
					{
						e.SubItem.ForeColor = FluentTheme.StatusOnline;
						e.SubItem.Font = FluentTheme.BoldFont;
					}
					else if (device.IsLocalDevice)
					{
						e.SubItem.ForeColor = FluentTheme.StatusSky;
						e.SubItem.Font = FluentTheme.BoldFont;
					}
				}
				else if (e.Column == olvColumn8 || e.Column == olvColumn7)
				{
					if (device.Limited)
					{
						e.SubItem.ForeColor = FluentTheme.StatusWarning;
						e.SubItem.Font = FluentTheme.BoldFont;
					}
					else if (device.Redirected)
					{
						e.SubItem.ForeColor = FluentTheme.StatusSky;
					}
				}
			}
		};
		olvColumn5.AspectGetter = (object rowObject) => (rowObject as Device).Redirected;
		olvColumn5.AspectPutter = (object rowObject, object newValue) =>
		{
			(rowObject as Device).Redirected = (bool)newValue;
		};
		olvColumn6.AspectGetter = (object rowObject) => (rowObject as Device).Blocked;
		olvColumn6.AspectPutter = (object rowObject, object newValue) =>
		{
			(rowObject as Device).Blocked = (bool)newValue;
		};
		ListOverlay = DeviceList.EmptyListMsgOverlay as TextOverlay;
		ListOverlay.Font = new Font("Segoe UI Semibold", 14f, FontStyle.Bold);
		DeviceList.CellClick += async (object s, CellClickEventArgs e) =>
		{
			if (e.Model is Device device && (e.Column == olvColumn8 || e.Column == olvColumn7))
			{
				DeviceList.SelectObject(device);
				await OpenSpeedLimiter(device);
			}
		};
		DeviceList.DoubleClick += async (object s, EventArgs e) =>
		{
			if (DeviceList.SelectedObject is Device device)
			{
				await OpenSpeedLimiter(device);
			}
		};
		ToolStripMenuItem toolStripMenuItem = new ToolStripMenuItem("Set Speed Limit (Download / Upload Cap)...");
		toolStripMenuItem.Font = FluentTheme.RegularFont;
		toolStripMenuItem.Click += async (object s, EventArgs e) =>
		{
			if (DeviceList.SelectedObject is Device device)
			{
				await OpenSpeedLimiter(device);
			}
		};
		DeviceMenu.Items.Add(new ToolStripSeparator());
		DeviceMenu.Items.Add(toolStripMenuItem);
		ValuesTimer = new Timer
		{
			Interval = 1000
		};
		ValuesTimer.Tick += ValuesTimerOnTick;
		AliveTimer = new Timer
		{
			Interval = 5000
		};
		AliveTimer.Tick += AliveTimerOnTick;
		PacketCountTimer = new Timer
		{
			Interval = 1000
		};
		PacketCountTimer.Tick += PacketCountTimerOnTick;
	}

	private void AliveTimerOnTick(object sender, EventArgs e)
	{
		if (Devices == null || Scanner.ClientList == null)
		{
			return;
		}
		long timeoutTicks = Settings.Default.NetSize switch
		{
			1 => 900000000L,
			2 => 1200000000L,
			3 => 6000000000L,
			_ => 0L
		};
		if (timeoutTicks == 0L)
		{
			return;
		}
		foreach (KeyValuePair<IPAddress, Device> device in Devices)
		{
			if (!device.Value.IsGateway && !device.Value.IsLocalDevice && DateTime.Now.Ticks - device.Value.TimeSinceLastArp.Ticks > timeoutTicks && Devices.TryRemove(device.Key, out var value))
			{
				int remainingCount;
				lock (Scanner.ClientLock)
				{
					Scanner.ClientList.Remove(value.IP);
					remainingCount = Scanner.ClientList.Count;
				}
				value.Blocked = false;
				value.Redirected = false;
				value.Limited = false;
				DeviceList.RemoveObject(value);
				if (!OperationIsInProgress)
				{
					DeviceCountLabel.Text = remainingCount + " device(s) found";
				}
			}
		}
	}

	private void ValuesTimerOnTick(object sender, EventArgs e)
	{
		if (Devices == null)
		{
			return;
		}
		float num = (float)ValuesTimer.Interval / 1000f;
		if (num <= 0f)
		{
			num = 1f;
		}
		foreach (KeyValuePair<IPAddress, Device> device in Devices)
		{
			if (device.Value.Redirected)
			{
				float num2 = (float)device.Value.PacketsReceivedSinceLastReset * (1f / 1024f) / num;
				float num3 = (float)device.Value.PacketsSentSinceLastReset * (1f / 1024f) / num;
				string text = num2.ToString("0.0") + " KB/s";
				if (device.Value.Limited && device.Value.DownloadCap > 0)
				{
					text = text + " [Cap: " + device.Value.DownloadCap / 1024 + " KB/s]";
				}
				device.Value.DownloadSpeed = text;
				string text2 = num3.ToString("0.0") + " KB/s";
				if (device.Value.Limited && device.Value.UploadCap > 0)
				{
					text2 = text2 + " [Cap: " + device.Value.UploadCap / 1024 + " KB/s]";
				}
				device.Value.UploadSpeed = text2;
				DeviceList.UpdateObject(device.Value);
			}
		}
	}

	private void PacketCountTimerOnTick(object sender, EventArgs e)
	{
		ResetPacketCount();
	}

	private void ResetPacketCount()
	{
		if (Devices == null)
		{
			return;
		}
		foreach (KeyValuePair<IPAddress, Device> device in Devices)
		{
			device.Value.PacketsSentSinceLastReset = 0;
			device.Value.PacketsReceivedSinceLastReset = 0;
		}
	}

	private void LoadSavedDeviceInfo()
	{
		try
		{
			string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "DeviceInfo.json");
			if (File.Exists(path))
			{
				DeviceFriendlyNames = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) ?? new Dictionary<string, string>();
			}
			else
			{
				DeviceFriendlyNames = new Dictionary<string, string>();
			}
		}
		catch
		{
			DeviceFriendlyNames = new Dictionary<string, string>();
		}
	}

	public void UpdateHeaderAdapterInfo()
	{
		if (AdapterInfoBadge == null || AdapterInfoBadge.IsDisposed)
		{
			return;
		}
		string nicName = string.IsNullOrEmpty(Settings.Default.FriendlyName) ? "No Adapter Selected" : Settings.Default.FriendlyName;
		string localIp = string.IsNullOrEmpty(Settings.Default.LocalIp) ? "--" : Settings.Default.LocalIp;
		string gwIp = string.IsNullOrEmpty(Settings.Default.Gateway) ? "--" : Settings.Default.Gateway;
		AdapterInfoBadge.Text = $"  {nicName}   •   IP: {localIp}   •   GW: {gwIp}  ";
	}

	private void AdjustColumnWidths()
	{
		if (DeviceList == null || DeviceList.IsDisposed || DeviceList.ClientSize.Width <= 100)
		{
			return;
		}
		int totalWidth = DeviceList.ClientSize.Width - 6;
		const int fixedIpWidth = 148;
		const int fixedMacWidth = 146;
		const int fixedStatusWidth = 96;
		const int fixedRedirectWidth = 76;
		const int fixedBlockWidth = 68;
		int fixedSum = fixedIpWidth + fixedMacWidth + fixedStatusWidth + fixedRedirectWidth + fixedBlockWidth;
		int flexWidth = Math.Max(420, totalWidth - fixedSum);

		int nameWidth = Math.Max(140, (int)(flexWidth * 0.34f));
		int vendorWidth = Math.Max(120, (int)(flexWidth * 0.28f));
		int downWidth = Math.Max(95, (int)(flexWidth * 0.19f));
		int upWidth = Math.Max(95, flexWidth - nameWidth - vendorWidth - downWidth);

		DeviceList.BeginUpdate();
		try
		{
			olvColumn1.Width = fixedIpWidth;
			olvColumn2.Width = fixedMacWidth;
			olvColumn3.Width = nameWidth;
			olvColumn9.Width = vendorWidth;
			olvColumn4.Width = fixedStatusWidth;
			olvColumn5.Width = fixedRedirectWidth;
			olvColumn6.Width = fixedBlockWidth;
			olvColumn8.Width = downWidth;
			olvColumn7.Width = upWidth;
		}
		finally
		{
			DeviceList.EndUpdate();
		}
	}

	public void ApplyModernTheme()
	{
		Text = "NetVanguard - Network Guardian & Bandwidth Controller";
		FluentTheme.EnableImmersiveDarkMode(Handle);

		olvColumn1.Text = "IP Address";
		olvColumn2.Text = "MAC Address";
		olvColumn3.Text = "Device Name";
		olvColumn9.Text = "Vendor";
		olvColumn4.Text = "Status";
		olvColumn5.Text = "Redirect";
		olvColumn6.Text = "Block";
		olvColumn8.Text = "Download Cap";
		olvColumn7.Text = "Upload Cap";

		DeviceList.EmptyListMsg = "No devices detected yet. Click SCAN to discover your network.";
		if (ListOverlay != null)
		{
			ListOverlay.Font = new Font("Segoe UI Semibold", 13.5f, FontStyle.Bold);
			ListOverlay.BackColor = FluentTheme.ListBackground;
			ListOverlay.TextColor = FluentTheme.TextSecondary;
		}

		BackColor = FluentTheme.MicaBackground;
		ForeColor = FluentTheme.TextPrimary;

		if (HeaderPanel != null)
		{
			HeaderPanel.BackColor = FluentTheme.HeaderSurface;
			TitleLabel.ForeColor = FluentTheme.TextPrimary;
			TitleLabel.Font = FluentTheme.TitleFont;
			SubtitleLabel.ForeColor = FluentTheme.TextSecondary;
			SubtitleLabel.Font = FluentTheme.SubtitleFont;
			LogoBox.Image = FluentTheme.CreateShieldLogo(34);
			AdapterInfoBadge.BackColor = FluentTheme.SurfaceCardLight;
			AdapterInfoBadge.ForeColor = FluentTheme.StatusSky;
			AdapterInfoBadge.Font = FluentTheme.BoldFont;
			FluentTheme.ApplyRoundedCorners(AdapterInfoBadge, 10);
			UpdateBgGuardButtonVisual();
			HeaderBottomLine.BackColor = FluentTheme.Divider;
		}

		if (ListWrapperPanel != null)
		{
			ListWrapperPanel.BackColor = FluentTheme.MicaBackground;
			ListCardPanel.BackColor = FluentTheme.CardBorder;
		}

		BottomPanel.BackColor = FluentTheme.SurfaceCard;
		if (RightStatusPanel != null)
		{
			RightStatusPanel.BackColor = FluentTheme.SurfaceCard;
		}

		// Primary Action Button (SCAN) with Windows 11 Fluent Accent Blue & crisp vector icon
		FluentTheme.StyleButton(ScanButton, isPrimary: true, iconKind: "scan");
		ScanButton.Text = "SCAN";

		// Secondary Control Buttons with matching vector icons
		FluentTheme.StyleButton(RefreshButton, isPrimary: false, iconKind: "refresh");
		RefreshButton.Text = "REFRESH";
		FluentTheme.StyleButton(LimiterButton, isPrimary: false, iconKind: "limiter");
		LimiterButton.Text = "LIMITER";
		FluentTheme.StyleButton(SnifferButton, isPrimary: false, iconKind: "sniffer");
		SnifferButton.Text = "SNIFFER";
		UpdateWebFilterButtonVisual();
		FluentTheme.StyleButton(OptionsButton, isPrimary: false, iconKind: "options");
		OptionsButton.Text = "OPTIONS";
		FluentTheme.StyleButton(FormHelpButton, isPrimary: false, iconKind: "help");
		FormHelpButton.Text = "HELP";
		FluentTheme.StyleButton(AboutButton, isPrimary: false, iconKind: "about");
		AboutButton.Text = "ABOUT";

		RedirectAllCheck.Text = "REDIRECT ALL";
		RedirectAllCheck.Font = FluentTheme.BoldFont;
		RedirectAllCheck.ForeColor = FluentTheme.StatusWarning;
		RedirectAllCheck.Cursor = Cursors.Hand;

		BlockAllCheck.Text = "BLOCK ALL";
		BlockAllCheck.Font = FluentTheme.BoldFont;
		BlockAllCheck.ForeColor = FluentTheme.StatusBlocked;
		BlockAllCheck.Cursor = Cursors.Hand;

		label4.Text = "STATUS:";
		label4.Font = FluentTheme.BoldFont;
		label4.ForeColor = FluentTheme.TextSecondary;

		CurrentOperationStatusLabel.Text = "READY";
		CurrentOperationStatusLabel.Font = FluentTheme.BoldFont;
		CurrentOperationStatusLabel.ForeColor = FluentTheme.StatusOnline;

		DeviceCountLabel.Text = "0 device(s) found";
		DeviceCountLabel.Font = FluentTheme.RegularFont;
		DeviceCountLabel.ForeColor = FluentTheme.TextPrimary;

		Divider1.ForeColor = FluentTheme.Divider;
		Separator.BackColor = FluentTheme.Divider;
		Separator.Height = 1;

		FluentTheme.StyleObjectListView(DeviceList, DarkHeaders);
		FluentTheme.StyleContextMenu(DeviceMenu);
		FluentTheme.StyleContextMenu(TrayMenu);
		UpdateHeaderAdapterInfo();
		AdjustColumnWidths();
	}

	private void ToggleDarkMode()
	{
		ApplyModernTheme();
		LoadingIndicator.Image = Resources.spinW;
	}

	private void ToggleLightMode()
	{
		ApplyModernTheme();
	}

	public Task OnItemAdded(Device device)
	{
		if (OperationIsInProgress || device == null || device.IsGateway || device.IsLocalDevice)
		{
			return Task.CompletedTask;
		}
		if (!DeviceList.Objects.Cast<Device>().Any((Device d) => d.MAC != null && d.MAC.Equals(device.MAC)))
		{
			return Task.CompletedTask;
		}
		if (BlockAll)
		{
			if (!device.Blocked && !device.Redirected)
			{
				ApplyDeviceBlock(device, syncCheckbox: true);
				if (WindowState == FormWindowState.Minimized && Settings.Default.SuppressNotifications == 2)
				{
					ToastAPI.ShowPrompt($"{Resources.NewTargetNotificationPrompt}\nIP:{device.IP}\nMAC:{device.MAC}\nDevice has been automatically blocked.", NotificationPurpose.Message, device.IP.ToString(), device.MAC.ToString());
				}
			}
		}
		else if (RedirectAll)
		{
			if (!device.Redirected)
			{
				NetworkResilience.TryGetPolicy(device.MAC, out SavedDevicePolicy savedPol);
				ApplyDeviceRedirect(device, savedPol, syncCheckbox: true);
				if (WindowState == FormWindowState.Minimized && Settings.Default.SuppressNotifications == 2)
				{
					ToastAPI.ShowPrompt($"{Resources.NewTargetNotificationPrompt}\nIP:{device.IP}\nMAC:{device.MAC}\nDevice has been automatically redirected.", NotificationPurpose.Message, device.IP.ToString(), device.MAC.ToString());
				}
			}
		}
		else if (NetworkResilience.TryGetPolicy(device.MAC, out SavedDevicePolicy savedPol))
		{
			if (savedPol.Redirected || savedPol.Limited)
			{
				ApplyDeviceRedirect(device, savedPol, syncCheckbox: true);
			}
			else if (savedPol.Blocked)
			{
				ApplyDeviceBlock(device, syncCheckbox: true);
			}
		}
		return Task.CompletedTask;
	}

	private void Main_Shown(object sender, EventArgs e)
	{
		NicSelection nicSelection = new NicSelection();
		nicSelection.ShowDialog();
		nicSelection.Dispose();
		UpdateHeaderAdapterInfo();
		AdjustColumnWidths();
		if (!IsDisposed && !string.IsNullOrEmpty(Settings.Default.FriendlyName))
		{
			NetworkResilience.StartMonitoring(this, Settings.Default.FriendlyName);
		}
	}

	private void Main_Load(object sender, EventArgs e)
	{
		WebFilterManager.Load();
		PowerKeepAwakeManager.LoadAndInitialize();
		if (AppConfiguration.DarkMode)
		{
			ToggleDarkMode();
		}
		else
		{
			ToggleLightMode();
		}
		Controller.AttachOnExitEventHandler(this);
		try
		{
			ToastAPI.AttachHandler();
		}
		catch
		{
		}
		LoadSavedDeviceInfo();
		AdjustColumnWidths();
	}

	public void Main_Resize(object sender, EventArgs e)
	{
		if (WindowState == FormWindowState.Minimized)
		{
			if (Settings.Default.Minimize == "Tray")
			{
				Hide();
				TrayIcon.Visible = true;
				TrayIcon.ShowBalloonTip(2);
			}
			if (Settings.Default.SuppressNotifications == 0)
			{
				ToastAPI.ShowPrompt(Resources.NotificationsPrompt, NotificationPurpose.NotificationsSuppression);
			}
			return;
		}
		AdjustColumnWidths();
	}

	private void Main_FormClosing(object sender, FormClosingEventArgs e)
	{
		if (Application.OpenForms["NicSelection"] is NicSelection)
		{
			return;
		}
		if (AliveTimer != null)
		{
			AliveTimer.Enabled = false;
			AliveTimer.Dispose();
		}
		if (ValuesTimer != null)
		{
			ValuesTimer.Enabled = false;
			ValuesTimer.Dispose();
		}
		if (PacketCountTimer != null)
		{
			PacketCountTimer.Enabled = false;
			PacketCountTimer.Dispose();
		}
		if (e.CloseReason != CloseReason.UserClosing || TrayExitFlag)
		{
			return;
		}
		using MessageBoxForm messageBoxForm = new MessageBoxForm("Quit", Resources.AppQuit, MessageBoxIcon.Question, MessageBoxButtons.OKCancel);
		if (messageBoxForm.ShowDialog() == DialogResult.Cancel)
		{
			e.Cancel = true;
		}
	}

	private void BeginBackgroundScan(bool autoTriggered)
	{
		if (OperationIsInProgress)
		{
			return;
		}
		NetworkResilience.NotifyScanStarted();
		ScanButton.Enabled = false;
		SnifferButton.Enabled = false;
		LimiterButton.Enabled = false;
		OperationIsInProgress = true;
		ResizeDone = false;
		DeviceCountIndicator.Text = autoTriggered ? "Reconnecting..." : "Scanning...";
		CurrentOperationStatusIndicator.Text = autoTriggered ? "RECONNECTING" : "SCANNING";
		CurrentOperationStatusIndicator.ForeColor = FluentTheme.StatusSky;
		DeviceList.EmptyListMsg = autoTriggered
			? "Wi-Fi reconnected — automatically rediscovering devices..."
			: "Scanning local network for devices...";
		OpIndicator.Image = Resources.color_error;
		AliveTimer.Enabled = true;
		Task.Run(() =>
		{
			Controller.RefreshClients(this);
		});
	}

	public void InvokeOnUiSafe(Action action)
	{
		if (action == null || IsDisposed || Disposing || !IsHandleCreated)
		{
			return;
		}
		try
		{
			if (InvokeRequired)
			{
				BeginInvoke(action);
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

	public void EnterNetworkWaitState()
	{
		if (IsDisposed || Disposing)
		{
			return;
		}
		AliveTimer?.Stop();
		ValuesTimer?.Stop();
		PacketCountTimer?.Stop();
		OperationIsInProgress = false;
		ScanButton.Enabled = true;
		SnifferButton.Enabled = true;
		LimiterButton.Enabled = true;
		CurrentOperationStatusLabel.Text = "WAITING WIFI";
		CurrentOperationStatusLabel.ForeColor = FluentTheme.StatusWarning;
		DeviceCountLabel.Text = "Wi-Fi disconnected — auto-resume standby";
		OpIndicator.Image = Resources.color_error;
	}

	public void ResumeAfterNetworkReconnect(bool autoRescan, bool clearDeviceList)
	{
		if (IsDisposed || Disposing)
		{
			return;
		}
		UpdateHeaderAdapterInfo();
		if (clearDeviceList)
		{
			Devices?.Clear();
			lock (Scanner.ClientLock)
			{
				Scanner.ClientList?.Clear();
			}
			DeviceList.ClearObjects();
		}
		AliveTimer.Enabled = true;
		if (autoRescan)
		{
			BeginBackgroundScan(autoTriggered: true);
			return;
		}
		CurrentOperationStatusLabel.Text = "READY";
		CurrentOperationStatusLabel.ForeColor = FluentTheme.StatusOnline;
		DeviceCountLabel.Text = (Devices?.Count ?? 0) + " device(s) found";
		OpIndicator.Image = Resources.color_ok;
	}

	public void OnSessionUnlockedRefresh()
	{
		if (IsDisposed || Disposing)
		{
			return;
		}
		UpdateHeaderAdapterInfo();
		UpdateBgGuardButtonVisual();
		UpdateWebFilterButtonVisual();
		AdjustColumnWidths();
	}

	private static void StartBlockerRedirectorSafe()
	{
		if (Blocker_Redirector.BRMainSwitch)
		{
			return;
		}
		if (Blocker_Redirector.BRTask != null && Blocker_Redirector.BRTask.Status == TaskStatus.Running)
		{
			try
			{
				Blocker_Redirector.BRTask.Wait(800);
			}
			catch
			{
			}
		}
		Blocker_Redirector.BRMainSwitch = true;
		Blocker_Redirector.BlockAndRedirect();
	}

	private void ApplyDeviceBlock(Device device, bool syncCheckbox)
	{
		if (device == null || device.IsGateway || device.IsLocalDevice)
		{
			return;
		}
		if (Devices != null)
		{
			KeyValuePair<IPAddress, Device> match = Devices.FirstOrDefault((KeyValuePair<IPAddress, Device> d) => d.Value?.MAC != null && d.Value.MAC.Equals(device.MAC));
			if (match.Value != null)
			{
				match.Value.Blocked = true;
				match.Value.Redirected = false;
			}
		}
		device.Blocked = true;
		device.Redirected = false;
		device.DeviceStatus = "Offline";
		NetworkResilience.RememberPolicy(device);
		DeviceList.UpdateObject(device);
		if (syncCheckbox)
		{
			DeviceList.CheckSubItem(device, olvColumn6);
		}
		OpIndicator.Image = Resources.icons8_ok_red;
		StartBlockerRedirectorSafe();
	}

	private void ApplyDeviceRedirect(Device device, SavedDevicePolicy savedLimits, bool syncCheckbox)
	{
		if (device == null || device.IsGateway || device.IsLocalDevice)
		{
			return;
		}
		if (savedLimits != null && savedLimits.Limited)
		{
			device.Limited = true;
			device.DownloadCap = savedLimits.DownloadCap;
			device.UploadCap = savedLimits.UploadCap;
			string downText = (device.DownloadCap > 0) ? (device.DownloadCap / 1024 + " KB/s") : "Unlimited";
			string upText = (device.UploadCap > 0) ? (device.UploadCap / 1024 + " KB/s") : "Unlimited";
			device.DownloadSpeed = "[Cap: " + downText + "]";
			device.UploadSpeed = "[Cap: " + upText + "]";
		}
		else
		{
			device.DownloadCap = 0;
			device.UploadCap = 0;
		}
		EnableRedirection(device);
		if (syncCheckbox)
		{
			DeviceList.CheckSubItem(device, olvColumn5);
		}
	}

	public void ReapplyActivePolicies()
	{
		if (IsDisposed || Disposing || OperationIsInProgress || NetworkResilience.IsNetworkDown || Devices == null)
		{
			return;
		}
		List<Device> snapshot = DeviceList.Objects.Cast<Device>().ToList();
		foreach (Device device in snapshot)
		{
			if (device == null || device.IsGateway || device.IsLocalDevice)
			{
				continue;
			}
			if (BlockAll)
			{
				if (!device.Blocked && !device.Redirected)
				{
					ApplyDeviceBlock(device, syncCheckbox: true);
				}
			}
			else if (RedirectAll)
			{
				if (!device.Redirected)
				{
					NetworkResilience.TryGetPolicy(device.MAC, out SavedDevicePolicy savedLimits);
					ApplyDeviceRedirect(device, savedLimits, syncCheckbox: true);
				}
			}
			else if (NetworkResilience.TryGetPolicy(device.MAC, out SavedDevicePolicy savedPol))
			{
				if ((savedPol.Redirected || savedPol.Limited) && !device.Redirected)
				{
					ApplyDeviceRedirect(device, savedPol, syncCheckbox: true);
				}
				else if (savedPol.Blocked && !device.Blocked && !device.Redirected)
				{
					ApplyDeviceBlock(device, syncCheckbox: true);
				}
			}
		}
	}

	private void UpdateBgGuardButtonVisual()
	{
		if (BgGuardButton == null)
		{
			return;
		}
		bool lidActive = PowerKeepAwakeManager.KeepAwakeOnLidClose;
		BgGuardButton.FlatStyle = FlatStyle.Flat;
		BgGuardButton.UseVisualStyleBackColor = false;
		BgGuardButton.BackColor = FluentTheme.SurfaceCardLight;
		BgGuardButton.Font = FluentTheme.BoldFont;
		BgGuardButton.Cursor = Cursors.Hand;
		if (lidActive)
		{
			BgGuardButton.Text = "LID+LOCK GUARD: ON";
			BgGuardButton.ForeColor = FluentTheme.StatusOnline;
			BgGuardButton.FlatAppearance.BorderColor = FluentTheme.StatusOnline;
			BgGuardButton.FlatAppearance.BorderSize = 1;
			Tooltip?.SetToolTip(BgGuardButton, "Background Guard ACTIVE: Keeps running with laptop lid closed or Windows locked, and auto-recovers on Wi-Fi reconnect. Restores lid setting on exit.");
		}
		else
		{
			BgGuardButton.Text = "LOCK+WIFI GUARD: ON";
			BgGuardButton.ForeColor = FluentTheme.StatusSky;
			BgGuardButton.FlatAppearance.BorderColor = FluentTheme.Divider;
			BgGuardButton.FlatAppearance.BorderSize = 1;
			Tooltip?.SetToolTip(BgGuardButton, "Lid-close sleep override is OFF (safe for carrying laptop in bag). Lock keep-awake & Wi-Fi auto-reconnect remain ACTIVE. Click to enable lid-closed running.");
		}
		FluentTheme.ApplyRoundedCorners(BgGuardButton, 10);
	}

	private void BgGuardButton_Click(object sender, EventArgs e)
	{
		bool next = !PowerKeepAwakeManager.KeepAwakeOnLidClose;
		PowerKeepAwakeManager.SetKeepAwakeOnLidClose(next);
		UpdateBgGuardButtonVisual();
	}

	private void ScanButton_Click(object sender, EventArgs e)
	{
		if (!OperationIsInProgress)
		{
			BeginBackgroundScan(autoTriggered: false);
			return;
		}
		using MessageBoxForm messageBoxForm = new MessageBoxForm("Info", Resources.ScanStillInProgress, MessageBoxIcon.Asterisk, MessageBoxButtons.OK);
		messageBoxForm.ShowDialog();
	}

	private void HelpButton_Click(object sender, EventArgs e)
	{
		using MessageBoxForm messageBoxForm = new MessageBoxForm("Help", Resources.HelpText, MessageBoxIcon.Asterisk, MessageBoxButtons.OK);
		messageBoxForm.ShowDialog();
	}

	private void AboutButton_Click(object sender, EventArgs e)
	{
		new AboutForm().ShowDialog();
	}

	private void UpdateWebFilterButtonVisual()
	{
		if (WebFilterButton == null)
		{
			return;
		}
		FluentTheme.StyleButton(WebFilterButton, isPrimary: false, iconKind: "filter");
		if (WebFilterManager.IsActive)
		{
			int count = WebFilterManager.GetBlockedDomainsSnapshot().Count;
			WebFilterButton.Text = "FILTER ON";
			WebFilterButton.ForeColor = FluentTheme.StatusOnline;
			WebFilterButton.FlatAppearance.BorderColor = FluentTheme.StatusOnline;
			WebFilterButton.FlatAppearance.BorderSize = 1;
			WebFilterButton.Image = FluentTheme.CreateVectorIcon("filter", FluentTheme.StatusOnline, 16);
			if (Tooltip != null)
			{
				Tooltip.SetToolTip(WebFilterButton, $"Website & App Blocker ACTIVE ({count} rule(s)). Click to edit blocked sites/apps.");
			}
		}
		else
		{
			WebFilterButton.Text = "WEB FILTER";
			if (Tooltip != null)
			{
				Tooltip.SetToolTip(WebFilterButton, "Block specific websites & apps (e.g. YouTube, Facebook) on LAN devices or this PC");
			}
		}
	}

	private void WebFilterButton_Click(object sender, EventArgs e)
	{
		bool hasRedirected = Devices != null && Devices.Any((KeyValuePair<IPAddress, Device> d) => d.Value != null && d.Value.Redirected && !d.Value.IsLocalDevice && !d.Value.IsGateway);
		using WebFilterForm filterForm = new WebFilterForm(hasRedirected);
		if (filterForm.ShowDialog(this) == DialogResult.OK)
		{
			UpdateWebFilterButtonVisual();
			if (filterForm.AutoRedirectRequested && !RedirectAllCheck.Checked && !BlockAll)
			{
				bool hasTargets = Devices != null && Devices.Any((KeyValuePair<IPAddress, Device> d) => d.Value != null && !d.Value.IsLocalDevice && !d.Value.IsGateway);
				if (hasTargets && !OperationIsInProgress)
				{
					RedirectAllCheck_CheckedChanged(RedirectAllCheck, EventArgs.Empty);
				}
				else
				{
					RedirectAll = true;
					RedirectAllCheck.Checked = true;
					NetworkResilience.NotifyScanStarted();
				}
			}
		}
	}

	private void OptionsButton_Click(object sender, EventArgs e)
	{
		using Options options = new Options();
		options.ShowDialog();
	}

	private async void Refresh_Click(object sender, EventArgs e)
	{
		try
		{
			if (Scanner.ScannerTask == null || OperationIsInProgress)
			{
				throw new Exception(Resources.RefreshScanNotActive);
			}
			RefreshButton.Enabled = false;
			await Scanner.ProbeDevices();
		}
		catch (Exception ex)
		{
			using MessageBoxForm messageBoxForm = new MessageBoxForm("Error", ex.Message, MessageBoxIcon.Hand, MessageBoxButtons.OK);
			messageBoxForm.ShowDialog();
		}
		finally
		{
			RefreshButton.Enabled = true;
		}
	}

	private void SnifferButton_Click(object sender, EventArgs e)
	{
		try
		{
			if (DeviceList.SelectedObjects.Count == 0)
			{
				throw new ArgumentNullException();
			}
			Device device = DeviceList.SelectedObject as Device;
			if (!device.Redirected && !device.IsGateway && !device.IsLocalDevice)
			{
				throw new CustomExceptions.RedirectionNotActiveException();
			}
			Sniffer sniffer = new Sniffer(device);
			sniffer.ShowDialog(this);
			DeviceList.SelectedObjects.Clear();
			sniffer.Dispose();
			DeviceList.UpdateObject(device);
		}
		catch (ArgumentNullException)
		{
			using MessageBoxForm messageBoxForm = new MessageBoxForm("Error", Resources.SelectDevice, MessageBoxIcon.Hand, MessageBoxButtons.OK);
			messageBoxForm.ShowDialog();
		}
		catch (CustomExceptions.OperationInProgressException)
		{
			using MessageBoxForm messageBoxForm2 = new MessageBoxForm("Error", Resources.SnifferLimiterStillActive, MessageBoxIcon.Hand, MessageBoxButtons.OK);
			messageBoxForm2.ShowDialog();
		}
		catch (CustomExceptions.RedirectionNotActiveException)
		{
			using MessageBoxForm messageBoxForm3 = new MessageBoxForm("Error", Resources.MustRedirectFirst, MessageBoxIcon.Hand, MessageBoxButtons.OK);
			messageBoxForm3.ShowDialog();
		}
	}

	public void EnableRedirection(Device device)
	{
		if (device == null || device.IsGateway || device.IsLocalDevice)
		{
			return;
		}
		if (Devices != null)
		{
			KeyValuePair<IPAddress, Device> keyValuePair = Devices.FirstOrDefault((KeyValuePair<IPAddress, Device> D) => D.Value != null && D.Value.MAC != null && D.Value.MAC.Equals(device.MAC));
			if (keyValuePair.Value != null)
			{
				keyValuePair.Value.Blocked = true;
				keyValuePair.Value.Redirected = true;
				keyValuePair.Value.Limited = device.Limited;
				keyValuePair.Value.DownloadCap = device.DownloadCap;
				keyValuePair.Value.UploadCap = device.UploadCap;
			}
		}
		device.Blocked = true;
		device.Redirected = true;
		NetworkResilience.RememberPolicy(device);
		DeviceList.UpdateObject(device);
		OpIndicator.Image = Resources.icons8_ok_red;
		StartBlockerRedirectorSafe();
		if (!ValuesTimer.Enabled)
		{
			ValuesTimer.Enabled = true;
		}
		if (!PacketCountTimer.Enabled)
		{
			PacketCountTimer.Enabled = true;
		}
	}

	public async Task OpenSpeedLimiter(Device device)
	{
		if (device == null)
		{
			using (MessageBoxForm messageBoxForm = new MessageBoxForm("Error", Resources.LimiterDeviceNotReady, MessageBoxIcon.Hand, MessageBoxButtons.OK))
			{
				messageBoxForm.ShowDialog();
				return;
			}
		}
		if (device.IsGateway || device.IsLocalDevice)
		{
			using (MessageBoxForm messageBoxForm2 = new MessageBoxForm("Error", Resources.NoGatewayOrOwnDevice, MessageBoxIcon.Hand, MessageBoxButtons.OK))
			{
				messageBoxForm2.ShowDialog();
				return;
			}
		}
		LimiterSpeed limiterSpeed = new LimiterSpeed(device);
		if (limiterSpeed.ShowDialog() != DialogResult.OK)
		{
			return;
		}
		if (device.Limited)
		{
			if (!device.Redirected)
			{
				EnableRedirection(device);
			}
			string text = ((device.DownloadCap > 0) ? (device.DownloadCap / 1024 + " KB/s") : "Unlimited");
			string text2 = ((device.UploadCap > 0) ? (device.UploadCap / 1024 + " KB/s") : "Unlimited");
			device.DownloadSpeed = "[Cap: " + text + "]";
			device.UploadSpeed = "[Cap: " + text2 + "]";
		}
		else
		{
			device.DownloadSpeed = (device.Redirected ? "0.0 KB/s" : "");
			device.UploadSpeed = (device.Redirected ? "0.0 KB/s" : "");
		}
		NetworkResilience.RememberPolicy(device);
		DeviceList.UpdateObject(device);
		limiterSpeed.Dispose();
	}

	private async void LimiterButton_Click(object sender, EventArgs e)
	{
		if (DeviceList.SelectedObjects.Count == 0)
		{
			using (MessageBoxForm messageBoxForm = new MessageBoxForm("Error", Resources.LimiterDeviceNotReady, MessageBoxIcon.Hand, MessageBoxButtons.OK))
			{
				messageBoxForm.ShowDialog();
				return;
			}
		}
		Device device = DeviceList.SelectedObject as Device;
		await OpenSpeedLimiter(device);
	}

	private void DeviceList_CellRightClick(object sender, CellRightClickEventArgs e)
	{
		if (e.Item == null)
		{
			DeviceList.ContextMenuStrip = null;
		}
		else
		{
			DeviceList.ContextMenuStrip = DeviceMenu;
		}
		e.Handled = true;
	}

	private void DeviceList_MouseDown(object sender, MouseEventArgs e)
	{
		if (DeviceList.GetItemAt(e.X, e.Y) == null)
		{
			DeviceList.ContextMenu = null;
			DeviceList.SelectedObjects.Clear();
		}
	}

	private void DeviceList_ItemsAdding(object sender, ItemsAddingEventArgs e)
	{
		IEnumerable<Device> source = e.ObjectsToAdd.Cast<Device>();
		if (source.Count() > 0)
		{
			Device device = source.First();
			if (WindowState == FormWindowState.Minimized && Settings.Default.SuppressNotifications == 2)
			{
				ToastAPI.ShowPrompt($"{Resources.NewTargetNotificationPrompt}\nIP:{device.IP}\nMAC:{device.MAC}", NotificationPurpose.TargetDiscovery, device.IP.ToString(), device.MAC.ToString());
			}
		}
	}

	private async void DeviceList_SubItemChecking(object sender, SubItemCheckingEventArgs e)
	{
		try
		{
			if (!(await SubItemCheckingHandler(e.CurrentValue, e.NewValue, e.Column.Index, e.RowObject)))
			{
				e.Canceled = true;
				e.NewValue = e.CurrentValue;
			}
		}
		catch
		{
			e.Canceled = true;
			e.NewValue = e.CurrentValue;
		}
	}

	public async Task<bool> SubItemCheckingHandler(CheckState CurrentValue, CheckState NewValue, int ColumnIndex, object RowObject)
	{
		_ = 1;
		try
		{
			if (OperationIsInProgress)
			{
				using (MessageBoxForm messageBoxForm = new MessageBoxForm("Error", Resources.NoLimiterWhileSniffer, MessageBoxIcon.Hand, MessageBoxButtons.OK))
				{
					messageBoxForm.ShowDialog();
				}
				return false;
			}
			DeviceList.SelectObject(RowObject);
			Device device = RowObject as Device;
			if (device.IsGateway || device.IsLocalDevice)
			{
				using (MessageBoxForm messageBoxForm2 = new MessageBoxForm("Error", Resources.NoGatewayOrOwnDevice, MessageBoxIcon.Hand, MessageBoxButtons.OK))
				{
					messageBoxForm2.ShowDialog();
				}
				return false;
			}
			if (NewValue == CheckState.Checked && ColumnIndex == 6 && !device.Blocked && !device.Redirected)
			{
				KeyValuePair<IPAddress, Device> keyValuePair = Devices.FirstOrDefault((KeyValuePair<IPAddress, Device> D) => D.Value.MAC.Equals(device.MAC));
				if (keyValuePair.Equals(default(KeyValuePair<IPAddress, Device>)))
				{
					throw new CustomExceptions.DeviceNotInListException(Resources.DeviceNotFound);
				}
				ApplyDeviceBlock(device, syncCheckbox: false);
			}
			else if (NewValue == CheckState.Checked && ColumnIndex == 5 && !device.Blocked && !device.Redirected)
			{
				device.DownloadCap = 0;
				device.UploadCap = 0;
				EnableRedirection(device);
			}
			else if (NewValue == CheckState.Unchecked && ColumnIndex == 6 && device.Blocked && !device.Redirected)
			{
				KeyValuePair<IPAddress, Device> keyValuePair2 = Devices.FirstOrDefault((KeyValuePair<IPAddress, Device> D) => D.Value.MAC.Equals(device.MAC));
				if (keyValuePair2.Equals(default(KeyValuePair<IPAddress, Device>)))
				{
					throw new CustomExceptions.DeviceNotInListException(Resources.DeviceNotFound);
				}
				keyValuePair2.Value.Blocked = false;
				device.Blocked = false;
				device.DeviceStatus = "Online";
				NetworkResilience.ClearPolicy(device.MAC);
				DeviceList.UpdateObject(device);
				await Scanner.RestoreDevice(device);
				if (!Devices.Any((KeyValuePair<IPAddress, Device> D) => D.Value.Blocked))
				{
					OpIndicator.Image = Resources.color_ok;
					Blocker_Redirector.BRMainSwitch = false;
				}
			}
			else
			{
				if (NewValue != CheckState.Unchecked || ColumnIndex != 5 || !device.Redirected)
				{
					return false;
				}
				KeyValuePair<IPAddress, Device> keyValuePair3 = Devices.FirstOrDefault((KeyValuePair<IPAddress, Device> D) => D.Value.MAC.Equals(device.MAC));
				if (keyValuePair3.Equals(default(KeyValuePair<IPAddress, Device>)))
				{
					throw new CustomExceptions.DeviceNotInListException(Resources.DeviceNotFound);
				}
				keyValuePair3.Value.Blocked = false;
				keyValuePair3.Value.Redirected = false;
				keyValuePair3.Value.Limited = false;
				keyValuePair3.Value.DownloadCap = 0;
				keyValuePair3.Value.UploadCap = 0;
				device.Blocked = false;
				device.Redirected = false;
				device.Limited = false;
				device.DownloadCap = 0;
				device.UploadCap = 0;
				device.DownloadSpeed = "";
				device.UploadSpeed = "";
				NetworkResilience.ClearPolicy(device.MAC);
				DeviceList.UpdateObject(device);
				await Scanner.RestoreDevice(device);
				if (!Devices.Any((KeyValuePair<IPAddress, Device> D) => D.Value.Redirected))
				{
					OpIndicator.Image = Resources.color_ok;
					Blocker_Redirector.BRMainSwitch = false;
					ValuesTimer.Enabled = false;
					ValuesTimer.Stop();
					PacketCountTimer.Enabled = false;
					PacketCountTimer.Stop();
				}
			}
		}
		catch (CustomExceptions.DeviceNotInListException)
		{
			using (MessageBoxForm messageBoxForm3 = new MessageBoxForm("Error", Resources.DeviceNotFound, MessageBoxIcon.Hand, MessageBoxButtons.OK))
			{
				messageBoxForm3.ShowDialog();
			}
			return false;
		}
		catch
		{
			return false;
		}
		return true;
	}

	private void ToolTip_Draw(object sender, DrawToolTipEventArgs e)
	{
		e.Graphics.FillRectangle(new SolidBrush(FluentTheme.SurfaceCardLight), e.Bounds);
		e.Graphics.DrawRectangle(new Pen(FluentTheme.CardBorder, 1f), new Rectangle(e.Bounds.X, e.Bounds.Y, e.Bounds.Width - 1, e.Bounds.Height - 1));
		e.Graphics.DrawString(e.ToolTipText, FluentTheme.RegularFont, new SolidBrush(FluentTheme.TextPrimary), e.Bounds.X + 8, e.Bounds.Y + 6);
	}

	private void ToolTip_Popup(object sender, PopupEventArgs e)
	{
		e.ToolTipSize = new Size(e.ToolTipSize.Width - 7, e.ToolTipSize.Height - 5);
	}

	private void showToolStripMenuItem_Click(object sender, EventArgs e)
	{
		Show();
		WindowState = FormWindowState.Normal;
		TrayIcon.Visible = false;
	}

	private void exitToolStripMenuItem_Click(object sender, EventArgs e)
	{
		Application.Exit();
	}

	public async Task BlockDevice(string IpAddress, string MacAddress)
	{
		try
		{
			Device ListDevice = DeviceList.Objects.Cast<Device>().FirstOrDefault((Device d) => d.MAC.Equals(PhysicalAddress.Parse(MacAddress)));
			if (ListDevice != null && !ListDevice.IsGateway && !ListDevice.IsLocalDevice && !ListDevice.Blocked && !ListDevice.Redirected && await SubItemCheckingHandler(CheckState.Unchecked, CheckState.Checked, 6, ListDevice))
			{
				DeviceList.CheckSubItem(ListDevice, olvColumn6);
			}
		}
		catch
		{
			using MessageBoxForm messageBoxForm = new MessageBoxForm("Error", Resources.OpFailed, MessageBoxIcon.Hand, MessageBoxButtons.OK);
			messageBoxForm.ShowDialog();
		}
	}

	private void SetName_Click(object sender, EventArgs e)
	{
		Device device = DeviceList.SelectedObject as Device;
		using SetNameDialog setNameDialog = new SetNameDialog(device.DeviceName);
		setNameDialog.ShowDialog();
		if (!string.IsNullOrWhiteSpace(setNameDialog.NameBox.Text))
		{
			string text = setNameDialog.NameBox.Text;
			string MacString = device.MAC.ToString();
			if (!DeviceFriendlyNames.Any((KeyValuePair<string, string> d) => d.Key == MacString))
			{
				DeviceFriendlyNames.Add(MacString, text);
			}
			else
			{
				DeviceFriendlyNames[MacString] = text;
			}
			string contents = JsonSerializer.Serialize(DeviceFriendlyNames);
			File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "DeviceInfo.json"), contents);
			device.DeviceName = text;
			DeviceList.UpdateObject(device);
		}
	}

	private void ClearName_Click(object sender, EventArgs e)
	{
		Device device = DeviceList.SelectedObject as Device;
		DeviceFriendlyNames.Remove(device.MAC.ToString());
		string contents = JsonSerializer.Serialize(DeviceFriendlyNames);
		File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "DeviceInfo.json"), contents);
		device.DeviceName = device.IP.ToString();
		DeviceList.UpdateObject(device);
	}

	private async void BlockAllCheck_CheckedChanged(object sender, EventArgs e)
	{
		if (RedirectAll)
		{
			return;
		}
		if (!BlockAllCheck.Checked)
		{
			BlockAllCheck.Checked = true;
			BlockAll = true;
			NetworkResilience.NotifyScanStarted();
			foreach (Device device in DeviceList.Objects.Cast<Device>().ToList())
			{
				if (!device.IsGateway && !device.IsLocalDevice && !device.Blocked)
				{
					await SubItemCheckingHandler(CheckState.Unchecked, CheckState.Checked, 6, device);
					DeviceList.CheckSubItem(device, olvColumn6);
				}
			}
			return;
		}
		BlockAllCheck.Checked = false;
		BlockAll = false;
		foreach (Device device in DeviceList.Objects.Cast<Device>().ToList())
		{
			if (!device.IsGateway && !device.IsLocalDevice && device.Blocked)
			{
				await SubItemCheckingHandler(CheckState.Checked, CheckState.Unchecked, 6, device);
				DeviceList.UncheckSubItem(device, olvColumn6);
			}
		}
		NetworkResilience.ClearAllRememberedPolicies();
	}

	private async void RedirectAllCheck_CheckedChanged(object sender, EventArgs e)
	{
		if (BlockAll)
		{
			return;
		}
		if (!RedirectAllCheck.Checked)
		{
			RedirectAllCheck.Checked = true;
			RedirectAll = true;
			NetworkResilience.NotifyScanStarted();
			foreach (Device device in DeviceList.Objects.Cast<Device>().ToList())
			{
				if (!device.IsGateway && !device.IsLocalDevice && !device.Redirected)
				{
					await SubItemCheckingHandler(CheckState.Unchecked, CheckState.Checked, 5, device);
					DeviceList.CheckSubItem(device, olvColumn5);
				}
			}
			return;
		}
		RedirectAllCheck.Checked = false;
		RedirectAll = false;
		foreach (Device device in DeviceList.Objects.Cast<Device>().ToList())
		{
			if (!device.IsGateway && !device.IsLocalDevice && device.Redirected)
			{
				await SubItemCheckingHandler(CheckState.Checked, CheckState.Unchecked, 5, device);
				DeviceList.UncheckSubItem(device, olvColumn5);
			}
		}
		NetworkResilience.ClearAllRememberedPolicies();
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing && components != null)
		{
			components.Dispose();
		}
		base.Dispose(disposing);
	}

	private void InitializeComponent()
	{
		this.components = new System.ComponentModel.Container();
		System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(NetStalker.Main));
		BrightIdeasSoftware.HeaderStateStyle headerStateStyle = new BrightIdeasSoftware.HeaderStateStyle();
		BrightIdeasSoftware.HeaderStateStyle headerStateStyle2 = new BrightIdeasSoftware.HeaderStateStyle();
		BrightIdeasSoftware.HeaderStateStyle headerStateStyle3 = new BrightIdeasSoftware.HeaderStateStyle();
		BrightIdeasSoftware.HeaderStateStyle headerStateStyle4 = new BrightIdeasSoftware.HeaderStateStyle();
		BrightIdeasSoftware.HeaderStateStyle headerStateStyle5 = new BrightIdeasSoftware.HeaderStateStyle();
		BrightIdeasSoftware.HeaderStateStyle headerStateStyle6 = new BrightIdeasSoftware.HeaderStateStyle();
		this.DeviceMenu = new System.Windows.Forms.ContextMenuStrip(this.components);
		this.SetName = new System.Windows.Forms.ToolStripMenuItem();
		this.ClearName = new System.Windows.Forms.ToolStripMenuItem();
		this.IconList = new System.Windows.Forms.ImageList(this.components);
		this.DarkHeaders = new BrightIdeasSoftware.HeaderFormatStyle();
		this.DarkHot = new BrightIdeasSoftware.HotItemStyle();
		this.ButtonIcons = new System.Windows.Forms.ImageList(this.components);
		this.TrayIcon = new System.Windows.Forms.NotifyIcon(this.components);
		this.TrayMenu = new System.Windows.Forms.ContextMenuStrip(this.components);
		this.sHOWToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
		this.eXITToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
		this.LightHot = new BrightIdeasSoftware.HotItemStyle();
		this.LightHeaders = new BrightIdeasSoftware.HeaderFormatStyle();
		this.Tooltip = new System.Windows.Forms.ToolTip(this.components);
		this.LoadingIndicator = new System.Windows.Forms.PictureBox();
		this.ScanButton = new System.Windows.Forms.Button();
		this.RefreshButton = new System.Windows.Forms.Button();
		this.OptionsButton = new System.Windows.Forms.Button();
		this.FormHelpButton = new System.Windows.Forms.Button();
		this.AboutButton = new System.Windows.Forms.Button();
		this.SnifferButton = new System.Windows.Forms.Button();
		this.WebFilterButton = new System.Windows.Forms.Button();
		this.LimiterButton = new System.Windows.Forms.Button();
		this.RedirectAllCheck = new System.Windows.Forms.CheckBox();
		this.BlockAllCheck = new System.Windows.Forms.CheckBox();
		this.DeviceList = new BrightIdeasSoftware.FastObjectListView();
		this.olvColumn1 = new BrightIdeasSoftware.OLVColumn();
		this.olvColumn2 = new BrightIdeasSoftware.OLVColumn();
		this.olvColumn3 = new BrightIdeasSoftware.OLVColumn();
		this.olvColumn9 = new BrightIdeasSoftware.OLVColumn();
		this.olvColumn4 = new BrightIdeasSoftware.OLVColumn();
		this.olvColumn5 = new BrightIdeasSoftware.OLVColumn();
		this.olvColumn6 = new BrightIdeasSoftware.OLVColumn();
		this.olvColumn8 = new BrightIdeasSoftware.OLVColumn();
		this.olvColumn7 = new BrightIdeasSoftware.OLVColumn();
		this.BottomPanel = new System.Windows.Forms.Panel();
		this.RightStatusPanel = new System.Windows.Forms.Panel();
		this.Divider1 = new System.Windows.Forms.Label();
		this.CurrentOperationStatusLabel = new System.Windows.Forms.Label();
		this.label4 = new System.Windows.Forms.Label();
		this.DeviceCountLabel = new System.Windows.Forms.Label();
		this.OpIndicator = new System.Windows.Forms.PictureBox();
		this.HeaderPanel = new System.Windows.Forms.Panel();
		this.LogoBox = new System.Windows.Forms.PictureBox();
		this.TitleLabel = new System.Windows.Forms.Label();
		this.SubtitleLabel = new System.Windows.Forms.Label();
		this.AdapterInfoBadge = new System.Windows.Forms.Label();
		this.BgGuardButton = new System.Windows.Forms.Button();
		this.HeaderBottomLine = new System.Windows.Forms.Panel();
		this.ListWrapperPanel = new System.Windows.Forms.Panel();
		this.ListCardPanel = new System.Windows.Forms.Panel();
		this.Separator = new System.Windows.Forms.Label();
		this.DeviceMenu.SuspendLayout();
		this.TrayMenu.SuspendLayout();
		((System.ComponentModel.ISupportInitialize)this.LoadingIndicator).BeginInit();
		((System.ComponentModel.ISupportInitialize)this.DeviceList).BeginInit();
		this.BottomPanel.SuspendLayout();
		this.RightStatusPanel.SuspendLayout();
		((System.ComponentModel.ISupportInitialize)this.OpIndicator).BeginInit();
		this.HeaderPanel.SuspendLayout();
		((System.ComponentModel.ISupportInitialize)this.LogoBox).BeginInit();
		this.ListWrapperPanel.SuspendLayout();
		this.ListCardPanel.SuspendLayout();
		base.SuspendLayout();
		this.DeviceMenu.ImageScalingSize = new System.Drawing.Size(20, 20);
		this.DeviceMenu.Items.AddRange(new System.Windows.Forms.ToolStripItem[2] { this.SetName, this.ClearName });
		this.DeviceMenu.Name = "DeviceMenu";
		this.DeviceMenu.Size = new System.Drawing.Size(208, 52);
		this.SetName.Font = new System.Drawing.Font("Century Gothic", 9f, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, 0);
		this.SetName.Name = "SetName";
		this.SetName.Size = new System.Drawing.Size(207, 24);
		this.SetName.Text = "Set Friendly Name";
		this.SetName.Click += new System.EventHandler(this.SetName_Click);
		this.ClearName.Font = new System.Drawing.Font("Century Gothic", 9f, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, 0);
		this.ClearName.Name = "ClearName";
		this.ClearName.Size = new System.Drawing.Size(207, 24);
		this.ClearName.Text = "Clear Name";
		this.ClearName.Click += new System.EventHandler(this.ClearName_Click);
		this.IconList.TransparentColor = System.Drawing.Color.Transparent;
		FluentTheme.InitImageList(this.IconList);
		headerStateStyle.BackColor = System.Drawing.Color.FromArgb(73, 73, 73);
		headerStateStyle.Font = new System.Drawing.Font("Century Gothic", 9f, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, 0);
		headerStateStyle.ForeColor = System.Drawing.Color.FromArgb(204, 204, 204);
		this.DarkHeaders.Hot = headerStateStyle;
		headerStateStyle2.BackColor = System.Drawing.Color.FromArgb(51, 51, 51);
		headerStateStyle2.Font = new System.Drawing.Font("Century Gothic", 9f, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, 0);
		headerStateStyle2.ForeColor = System.Drawing.Color.FromArgb(204, 204, 204);
		this.DarkHeaders.Normal = headerStateStyle2;
		headerStateStyle3.BackColor = System.Drawing.Color.FromArgb(88, 88, 88);
		headerStateStyle3.Font = new System.Drawing.Font("Century Gothic", 9f, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, 0);
		headerStateStyle3.ForeColor = System.Drawing.Color.FromArgb(204, 204, 204);
		this.DarkHeaders.Pressed = headerStateStyle3;
		this.DarkHot.BackColor = System.Drawing.Color.FromArgb(73, 73, 73);
		this.DarkHot.Font = new System.Drawing.Font("Century Gothic", 9f, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, 0);
		this.DarkHot.ForeColor = System.Drawing.Color.FromArgb(204, 204, 204);
		this.ButtonIcons.TransparentColor = System.Drawing.Color.Transparent;
		this.TrayIcon.BalloonTipIcon = System.Windows.Forms.ToolTipIcon.Info;
		this.TrayIcon.BalloonTipText = "NetStalker is minimized";
		this.TrayIcon.BalloonTipTitle = "Info";
		this.TrayIcon.ContextMenuStrip = this.TrayMenu;
		FluentTheme.SafeApplyIcon(this, this.TrayIcon);
		this.TrayIcon.Text = "NetStalker";
		this.TrayMenu.Font = new System.Drawing.Font("Century Gothic", 9f, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, 0);
		this.TrayMenu.ImageScalingSize = new System.Drawing.Size(20, 20);
		this.TrayMenu.Items.AddRange(new System.Windows.Forms.ToolStripItem[2] { this.sHOWToolStripMenuItem, this.eXITToolStripMenuItem });
		this.TrayMenu.Name = "TrayMenu";
		this.TrayMenu.Size = new System.Drawing.Size(124, 52);
		this.sHOWToolStripMenuItem.Name = "sHOWToolStripMenuItem";
		this.sHOWToolStripMenuItem.Size = new System.Drawing.Size(123, 24);
		this.sHOWToolStripMenuItem.Text = "SHOW";
		this.sHOWToolStripMenuItem.Click += new System.EventHandler(this.showToolStripMenuItem_Click);
		this.eXITToolStripMenuItem.Name = "eXITToolStripMenuItem";
		this.eXITToolStripMenuItem.Size = new System.Drawing.Size(123, 24);
		this.eXITToolStripMenuItem.Text = "EXIT";
		this.eXITToolStripMenuItem.Click += new System.EventHandler(this.exitToolStripMenuItem_Click);
		this.LightHot.BackColor = System.Drawing.Color.FromArgb(235, 235, 235);
		this.LightHot.Font = new System.Drawing.Font("Century Gothic", 9f, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, 0);
		this.LightHot.ForeColor = System.Drawing.Color.FromArgb(54, 54, 54);
		headerStateStyle4.BackColor = System.Drawing.Color.FromArgb(235, 235, 235);
		headerStateStyle4.Font = new System.Drawing.Font("Century Gothic", 9f, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, 0);
		headerStateStyle4.ForeColor = System.Drawing.Color.FromArgb(54, 54, 54);
		this.LightHeaders.Hot = headerStateStyle4;
		headerStateStyle5.BackColor = System.Drawing.Color.WhiteSmoke;
		headerStateStyle5.Font = new System.Drawing.Font("Century Gothic", 9f, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, 0);
		headerStateStyle5.ForeColor = System.Drawing.Color.FromArgb(71, 71, 71);
		this.LightHeaders.Normal = headerStateStyle5;
		headerStateStyle6.BackColor = System.Drawing.Color.FromArgb(214, 214, 214);
		headerStateStyle6.Font = new System.Drawing.Font("Century Gothic", 9f, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, 0);
		this.LightHeaders.Pressed = headerStateStyle6;
		this.Tooltip.AutomaticDelay = 1000;
		this.Tooltip.AutoPopDelay = 10000;
		this.Tooltip.BackColor = System.Drawing.Color.FromArgb(51, 51, 51);
		this.Tooltip.ForeColor = System.Drawing.Color.FromArgb(204, 204, 204);
		this.Tooltip.InitialDelay = 500;
		this.Tooltip.OwnerDraw = true;
		this.Tooltip.ReshowDelay = 200;
		this.Tooltip.ToolTipIcon = System.Windows.Forms.ToolTipIcon.Info;
		this.Tooltip.ToolTipTitle = "Info";
		this.Tooltip.Draw += new System.Windows.Forms.DrawToolTipEventHandler(this.ToolTip_Draw);
		this.Tooltip.Popup += new System.Windows.Forms.PopupEventHandler(this.ToolTip_Popup);
		this.LoadingIndicator.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right;
		this.LoadingIndicator.Location = new System.Drawing.Point(898, 16);
		this.LoadingIndicator.Margin = new System.Windows.Forms.Padding(2);
		this.LoadingIndicator.Name = "LoadingIndicator";
		this.LoadingIndicator.Size = new System.Drawing.Size(30, 29);
		this.LoadingIndicator.SizeMode = System.Windows.Forms.PictureBoxSizeMode.Zoom;
		this.LoadingIndicator.TabIndex = 26;
		this.LoadingIndicator.TabStop = false;
		this.Tooltip.SetToolTip(this.LoadingIndicator, "Background scanning is active");
		this.LoadingIndicator.Visible = false;
		this.ScanButton.BackColor = System.Drawing.Color.White;
		this.ScanButton.BackgroundImageLayout = System.Windows.Forms.ImageLayout.None;
		this.ScanButton.FlatAppearance.BorderSize = 0;
		this.ScanButton.FlatStyle = System.Windows.Forms.FlatStyle.Flat;
		this.ScanButton.Font = new System.Drawing.Font("Century Gothic", 8.25f, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, 0);
		this.ScanButton.ImageKey = "icons8-gps-signal-96.png";
		this.ScanButton.ImageList = this.ButtonIcons;
		this.ScanButton.Location = new System.Drawing.Point(14, 14);
		this.ScanButton.Name = "ScanButton";
		this.ScanButton.Size = new System.Drawing.Size(92, 38);
		this.ScanButton.TabIndex = 2;
		this.ScanButton.Text = "SCAN";
		this.ScanButton.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
		this.ScanButton.TextImageRelation = System.Windows.Forms.TextImageRelation.ImageBeforeText;
		this.Tooltip.SetToolTip(this.ScanButton, "Initiate a fast network device scan");
		this.ScanButton.UseVisualStyleBackColor = false;
		this.ScanButton.Click += new System.EventHandler(this.ScanButton_Click);
		this.RefreshButton.BackColor = System.Drawing.Color.White;
		this.RefreshButton.BackgroundImageLayout = System.Windows.Forms.ImageLayout.None;
		this.RefreshButton.FlatAppearance.BorderSize = 0;
		this.RefreshButton.FlatStyle = System.Windows.Forms.FlatStyle.Flat;
		this.RefreshButton.Font = new System.Drawing.Font("Segoe UI", 9f, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, 0);
		this.RefreshButton.Location = new System.Drawing.Point(111, 14);
		this.RefreshButton.Name = "RefreshButton";
		this.RefreshButton.Size = new System.Drawing.Size(88, 38);
		this.RefreshButton.TabIndex = 29;
		this.RefreshButton.Text = "REFRESH";
		this.RefreshButton.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
		this.RefreshButton.TextImageRelation = System.Windows.Forms.TextImageRelation.ImageBeforeText;
		this.Tooltip.SetToolTip(this.RefreshButton, "Refresh device status and network clients");
		this.RefreshButton.UseVisualStyleBackColor = false;
		this.RefreshButton.Click += new System.EventHandler(this.Refresh_Click);
		this.OptionsButton.BackColor = System.Drawing.Color.White;
		this.OptionsButton.BackgroundImageLayout = System.Windows.Forms.ImageLayout.None;
		this.OptionsButton.FlatAppearance.BorderSize = 0;
		this.OptionsButton.FlatStyle = System.Windows.Forms.FlatStyle.Flat;
		this.OptionsButton.Font = new System.Drawing.Font("Segoe UI", 9f, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, 0);
		this.OptionsButton.Location = new System.Drawing.Point(499, 14);
		this.OptionsButton.Name = "OptionsButton";
		this.OptionsButton.Size = new System.Drawing.Size(88, 38);
		this.OptionsButton.TabIndex = 30;
		this.OptionsButton.Text = "OPTIONS";
		this.OptionsButton.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
		this.OptionsButton.TextImageRelation = System.Windows.Forms.TextImageRelation.ImageBeforeText;
		this.Tooltip.SetToolTip(this.OptionsButton, "Change NetVanguard settings");
		this.OptionsButton.UseVisualStyleBackColor = false;
		this.OptionsButton.Click += new System.EventHandler(this.OptionsButton_Click);
		this.FormHelpButton.BackColor = System.Drawing.Color.White;
		this.FormHelpButton.BackgroundImageLayout = System.Windows.Forms.ImageLayout.None;
		this.FormHelpButton.FlatAppearance.BorderSize = 0;
		this.FormHelpButton.FlatStyle = System.Windows.Forms.FlatStyle.Flat;
		this.FormHelpButton.Font = new System.Drawing.Font("Segoe UI", 9f, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, 0);
		this.FormHelpButton.Location = new System.Drawing.Point(592, 14);
		this.FormHelpButton.Name = "FormHelpButton";
		this.FormHelpButton.Size = new System.Drawing.Size(74, 38);
		this.FormHelpButton.TabIndex = 31;
		this.FormHelpButton.Text = "HELP";
		this.FormHelpButton.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
		this.FormHelpButton.TextImageRelation = System.Windows.Forms.TextImageRelation.ImageBeforeText;
		this.Tooltip.SetToolTip(this.FormHelpButton, "A simple guide on how to use this software properly");
		this.FormHelpButton.UseVisualStyleBackColor = false;
		this.FormHelpButton.Click += new System.EventHandler(this.HelpButton_Click);
		this.AboutButton.BackColor = System.Drawing.Color.White;
		this.AboutButton.BackgroundImageLayout = System.Windows.Forms.ImageLayout.None;
		this.AboutButton.FlatAppearance.BorderSize = 0;
		this.AboutButton.FlatStyle = System.Windows.Forms.FlatStyle.Flat;
		this.AboutButton.Font = new System.Drawing.Font("Segoe UI", 9f, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, 0);
		this.AboutButton.Location = new System.Drawing.Point(671, 14);
		this.AboutButton.Name = "AboutButton";
		this.AboutButton.Size = new System.Drawing.Size(80, 38);
		this.AboutButton.TabIndex = 32;
		this.AboutButton.Text = "ABOUT";
		this.AboutButton.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
		this.AboutButton.TextImageRelation = System.Windows.Forms.TextImageRelation.ImageBeforeText;
		this.Tooltip.SetToolTip(this.AboutButton, "About NetVanguard");
		this.AboutButton.UseVisualStyleBackColor = false;
		this.AboutButton.Click += new System.EventHandler(this.AboutButton_Click);
		this.SnifferButton.BackColor = System.Drawing.Color.White;
		this.SnifferButton.BackgroundImageLayout = System.Windows.Forms.ImageLayout.None;
		this.SnifferButton.FlatAppearance.BorderSize = 0;
		this.SnifferButton.FlatStyle = System.Windows.Forms.FlatStyle.Flat;
		this.SnifferButton.Font = new System.Drawing.Font("Segoe UI", 9f, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, 0);
		this.SnifferButton.Location = new System.Drawing.Point(297, 14);
		this.SnifferButton.Name = "SnifferButton";
		this.SnifferButton.Size = new System.Drawing.Size(88, 38);
		this.SnifferButton.TabIndex = 36;
		this.SnifferButton.Text = "SNIFFER";
		this.SnifferButton.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
		this.SnifferButton.TextImageRelation = System.Windows.Forms.TextImageRelation.ImageBeforeText;
		this.Tooltip.SetToolTip(this.SnifferButton, "Start the Packet Sniffer");
		this.SnifferButton.UseVisualStyleBackColor = false;
		this.SnifferButton.Click += new System.EventHandler(this.SnifferButton_Click);
		this.WebFilterButton.BackColor = System.Drawing.Color.White;
		this.WebFilterButton.BackgroundImageLayout = System.Windows.Forms.ImageLayout.None;
		this.WebFilterButton.FlatAppearance.BorderSize = 0;
		this.WebFilterButton.FlatStyle = System.Windows.Forms.FlatStyle.Flat;
		this.WebFilterButton.Font = new System.Drawing.Font("Segoe UI", 9f, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, 0);
		this.WebFilterButton.Location = new System.Drawing.Point(390, 14);
		this.WebFilterButton.Name = "WebFilterButton";
		this.WebFilterButton.Size = new System.Drawing.Size(104, 38);
		this.WebFilterButton.TabIndex = 38;
		this.WebFilterButton.Text = "WEB FILTER";
		this.WebFilterButton.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
		this.WebFilterButton.TextImageRelation = System.Windows.Forms.TextImageRelation.ImageBeforeText;
		this.Tooltip.SetToolTip(this.WebFilterButton, "Block specific websites & apps (e.g. YouTube, Facebook) on LAN devices or this PC");
		this.WebFilterButton.UseVisualStyleBackColor = false;
		this.WebFilterButton.Click += new System.EventHandler(this.WebFilterButton_Click);
		this.LimiterButton.BackColor = System.Drawing.Color.White;
		this.LimiterButton.BackgroundImageLayout = System.Windows.Forms.ImageLayout.None;
		this.LimiterButton.FlatAppearance.BorderSize = 0;
		this.LimiterButton.FlatStyle = System.Windows.Forms.FlatStyle.Flat;
		this.LimiterButton.Font = new System.Drawing.Font("Segoe UI", 9f, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, 0);
		this.LimiterButton.Location = new System.Drawing.Point(204, 14);
		this.LimiterButton.Name = "LimiterButton";
		this.LimiterButton.Size = new System.Drawing.Size(88, 38);
		this.LimiterButton.TabIndex = 37;
		this.LimiterButton.Text = "LIMITER";
		this.LimiterButton.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
		this.LimiterButton.TextImageRelation = System.Windows.Forms.TextImageRelation.ImageBeforeText;
		this.Tooltip.SetToolTip(this.LimiterButton, "Start the Speed Limiter");
		this.LimiterButton.UseVisualStyleBackColor = false;
		this.LimiterButton.Click += new System.EventHandler(this.LimiterButton_Click);
		this.RedirectAllCheck.AutoCheck = false;
		this.RedirectAllCheck.AutoSize = true;
		this.RedirectAllCheck.Location = new System.Drawing.Point(734, 32);
		this.RedirectAllCheck.Name = "RedirectAllCheck";
		this.RedirectAllCheck.Size = new System.Drawing.Size(119, 23);
		this.RedirectAllCheck.TabIndex = 40;
		this.RedirectAllCheck.Text = "REDIRECT ALL";
		this.Tooltip.SetToolTip(this.RedirectAllCheck, "Redirects all present devices \r\nincluding future detected devices.");
		this.RedirectAllCheck.UseVisualStyleBackColor = true;
		this.RedirectAllCheck.Click += new System.EventHandler(this.RedirectAllCheck_CheckedChanged);
		this.BlockAllCheck.AutoCheck = false;
		this.BlockAllCheck.AutoSize = true;
		this.BlockAllCheck.Location = new System.Drawing.Point(734, 4);
		this.BlockAllCheck.Name = "BlockAllCheck";
		this.BlockAllCheck.Size = new System.Drawing.Size(101, 23);
		this.BlockAllCheck.TabIndex = 39;
		this.BlockAllCheck.Text = "BLOCK ALL";
		this.Tooltip.SetToolTip(this.BlockAllCheck, "Blocks all present devices \r\nincluding future detected devices.");
		this.BlockAllCheck.UseVisualStyleBackColor = true;
		this.BlockAllCheck.Click += new System.EventHandler(this.BlockAllCheck_CheckedChanged);
		this.DeviceList.AllColumns.Add(this.olvColumn1);
		this.DeviceList.AllColumns.Add(this.olvColumn2);
		this.DeviceList.AllColumns.Add(this.olvColumn3);
		this.DeviceList.AllColumns.Add(this.olvColumn9);
		this.DeviceList.AllColumns.Add(this.olvColumn4);
		this.DeviceList.AllColumns.Add(this.olvColumn5);
		this.DeviceList.AllColumns.Add(this.olvColumn6);
		this.DeviceList.AllColumns.Add(this.olvColumn8);
		this.DeviceList.AllColumns.Add(this.olvColumn7);
		this.DeviceList.BackColor = System.Drawing.Color.White;
		this.DeviceList.BorderStyle = System.Windows.Forms.BorderStyle.None;
		this.DeviceList.CellEditUseWholeCell = false;
		this.DeviceList.Columns.AddRange(new System.Windows.Forms.ColumnHeader[9] { this.olvColumn1, this.olvColumn2, this.olvColumn3, this.olvColumn9, this.olvColumn4, this.olvColumn5, this.olvColumn6, this.olvColumn8, this.olvColumn7 });
		this.DeviceList.Cursor = System.Windows.Forms.Cursors.Default;
		this.DeviceList.EmptyListMsg = "Device list is empty";
		this.DeviceList.EmptyListMsgFont = new System.Drawing.Font("Century Gothic", 12f, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, 0);
		this.DeviceList.Dock = System.Windows.Forms.DockStyle.Fill;
		this.DeviceList.Font = new System.Drawing.Font("Segoe UI", 9f, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, 0);
		this.DeviceList.ForeColor = System.Drawing.Color.FromArgb(204, 204, 204);
		this.DeviceList.FullRowSelect = true;
		this.DeviceList.GroupImageList = this.IconList;
		this.DeviceList.HeaderFormatStyle = this.DarkHeaders;
		this.DeviceList.HideSelection = false;
		this.DeviceList.Location = new System.Drawing.Point(1, 1);
		this.DeviceList.Margin = new System.Windows.Forms.Padding(0);
		this.DeviceList.MultiSelect = false;
		this.DeviceList.Name = "DeviceList";
		this.DeviceList.OverlayImage.Alignment = System.Drawing.ContentAlignment.MiddleCenter;
		this.DeviceList.RowHeight = 36;
		this.DeviceList.SelectAllOnControlA = false;
		this.DeviceList.SelectColumnsMenuStaysOpen = false;
		this.DeviceList.SelectColumnsOnRightClick = false;
		this.DeviceList.SelectColumnsOnRightClickBehaviour = BrightIdeasSoftware.ObjectListView.ColumnSelectBehaviour.None;
		this.DeviceList.SelectedBackColor = System.Drawing.Color.FromArgb(88, 88, 88);
		this.DeviceList.SelectedForeColor = System.Drawing.Color.FromArgb(204, 204, 204);
		this.DeviceList.ShowFilterMenuOnRightClick = false;
		this.DeviceList.ShowGroups = false;
		this.DeviceList.ShowImagesOnSubItems = true;
		this.DeviceList.ShowSortIndicators = false;
		this.DeviceList.Size = new System.Drawing.Size(1312, 461);
		this.DeviceList.SmallImageList = this.IconList;
		this.DeviceList.SpaceBetweenGroups = 1;
		this.DeviceList.TabIndex = 0;
		this.DeviceList.UnfocusedSelectedBackColor = System.Drawing.Color.FromArgb(204, 204, 204);
		this.DeviceList.UnfocusedSelectedForeColor = System.Drawing.Color.FromArgb(88, 88, 88);
		this.DeviceList.UseCompatibleStateImageBehavior = false;
		this.DeviceList.UseHotItem = true;
		this.DeviceList.UseNotifyPropertyChanged = true;
		this.DeviceList.UseSubItemCheckBoxes = true;
		this.DeviceList.UseTranslucentSelection = true;
		this.DeviceList.View = System.Windows.Forms.View.Details;
		this.DeviceList.VirtualMode = true;
		this.DeviceList.CellRightClick += new System.EventHandler<BrightIdeasSoftware.CellRightClickEventArgs>(this.DeviceList_CellRightClick);
		this.DeviceList.SubItemChecking += new System.EventHandler<BrightIdeasSoftware.SubItemCheckingEventArgs>(this.DeviceList_SubItemChecking);
		this.DeviceList.ItemsAdding += new System.EventHandler<BrightIdeasSoftware.ItemsAddingEventArgs>(this.DeviceList_ItemsAdding);
		this.DeviceList.MouseDown += new System.Windows.Forms.MouseEventHandler(this.DeviceList_MouseDown);
		this.olvColumn1.AspectName = "IP";
		this.olvColumn1.HeaderTextAlign = System.Windows.Forms.HorizontalAlignment.Left;
		this.olvColumn1.Hideable = false;
		this.olvColumn1.ImageAspectName = "Image";
		this.olvColumn1.IsEditable = false;
		this.olvColumn1.MaximumWidth = 300;
		this.olvColumn1.MinimumWidth = 125;
		this.olvColumn1.Text = "IP Address";
		this.olvColumn1.Width = 148;
		this.olvColumn2.AspectName = "MAC";
		this.olvColumn2.Groupable = false;
		this.olvColumn2.HeaderTextAlign = System.Windows.Forms.HorizontalAlignment.Center;
		this.olvColumn2.Hideable = false;
		this.olvColumn2.IsEditable = false;
		this.olvColumn2.MaximumWidth = 300;
		this.olvColumn2.MinimumWidth = 130;
		this.olvColumn2.Searchable = false;
		this.olvColumn2.Text = "MAC Address";
		this.olvColumn2.TextAlign = System.Windows.Forms.HorizontalAlignment.Center;
		this.olvColumn2.Width = 146;
		this.olvColumn3.AspectName = "DeviceName";
		this.olvColumn3.Groupable = false;
		this.olvColumn3.HeaderTextAlign = System.Windows.Forms.HorizontalAlignment.Center;
		this.olvColumn3.Hideable = false;
		this.olvColumn3.IsEditable = false;
		this.olvColumn3.MaximumWidth = 1000;
		this.olvColumn3.MinimumWidth = 140;
		this.olvColumn3.Searchable = false;
		this.olvColumn3.Text = "Device Name";
		this.olvColumn3.TextAlign = System.Windows.Forms.HorizontalAlignment.Center;
		this.olvColumn3.Width = 260;
		this.olvColumn9.AspectName = "ManName";
		this.olvColumn9.Groupable = false;
		this.olvColumn9.HeaderTextAlign = System.Windows.Forms.HorizontalAlignment.Center;
		this.olvColumn9.Hideable = false;
		this.olvColumn9.IsEditable = false;
		this.olvColumn9.MaximumWidth = 1000;
		this.olvColumn9.MinimumWidth = 120;
		this.olvColumn9.Searchable = false;
		this.olvColumn9.Text = "Vendor";
		this.olvColumn9.TextAlign = System.Windows.Forms.HorizontalAlignment.Center;
		this.olvColumn9.Width = 220;
		this.olvColumn4.AspectName = "DeviceStatus";
		this.olvColumn4.Groupable = false;
		this.olvColumn4.HeaderTextAlign = System.Windows.Forms.HorizontalAlignment.Center;
		this.olvColumn4.Hideable = false;
		this.olvColumn4.IsEditable = false;
		this.olvColumn4.MaximumWidth = 200;
		this.olvColumn4.MinimumWidth = 80;
		this.olvColumn4.Searchable = false;
		this.olvColumn4.Text = "Status";
		this.olvColumn4.TextAlign = System.Windows.Forms.HorizontalAlignment.Center;
		this.olvColumn4.Width = 96;
		this.olvColumn5.AspectName = "Redirected";
		this.olvColumn5.CheckBoxes = true;
		this.olvColumn5.Groupable = false;
		this.olvColumn5.HeaderTextAlign = System.Windows.Forms.HorizontalAlignment.Center;
		this.olvColumn5.Hideable = false;
		this.olvColumn5.MaximumWidth = 150;
		this.olvColumn5.MinimumWidth = 68;
		this.olvColumn5.Searchable = false;
		this.olvColumn5.Text = "Redirect";
		this.olvColumn5.TextAlign = System.Windows.Forms.HorizontalAlignment.Center;
		this.olvColumn5.Width = 76;
		this.olvColumn6.AspectName = "Blocked";
		this.olvColumn6.CheckBoxes = true;
		this.olvColumn6.Groupable = false;
		this.olvColumn6.HeaderTextAlign = System.Windows.Forms.HorizontalAlignment.Center;
		this.olvColumn6.Hideable = false;
		this.olvColumn6.MaximumWidth = 150;
		this.olvColumn6.MinimumWidth = 60;
		this.olvColumn6.Searchable = false;
		this.olvColumn6.Text = "Block";
		this.olvColumn6.TextAlign = System.Windows.Forms.HorizontalAlignment.Center;
		this.olvColumn6.Width = 68;
		this.olvColumn8.AspectName = "DownloadSpeed";
		this.olvColumn8.Groupable = false;
		this.olvColumn8.Hideable = false;
		this.olvColumn8.IsEditable = false;
		this.olvColumn8.MaximumWidth = 600;
		this.olvColumn8.MinimumWidth = 95;
		this.olvColumn8.Searchable = false;
		this.olvColumn8.Text = "Download Cap";
		this.olvColumn8.TextAlign = System.Windows.Forms.HorizontalAlignment.Center;
		this.olvColumn8.Width = 148;
		this.olvColumn7.AspectName = "UploadSpeed";
		this.olvColumn7.Groupable = false;
		this.olvColumn7.Hideable = false;
		this.olvColumn7.IsEditable = false;
		this.olvColumn7.MaximumWidth = 600;
		this.olvColumn7.MinimumWidth = 95;
		this.olvColumn7.Searchable = false;
		this.olvColumn7.Text = "Upload Cap";
		this.olvColumn7.TextAlign = System.Windows.Forms.HorizontalAlignment.Center;
		this.olvColumn7.Width = 148;

		// Top Header Bar
		this.HeaderPanel.Dock = System.Windows.Forms.DockStyle.Top;
		this.HeaderPanel.Height = 58;
		this.HeaderPanel.Name = "HeaderPanel";
		this.HeaderPanel.Controls.Add(this.LogoBox);
		this.HeaderPanel.Controls.Add(this.TitleLabel);
		this.HeaderPanel.Controls.Add(this.SubtitleLabel);
		this.HeaderPanel.Controls.Add(this.BgGuardButton);
		this.HeaderPanel.Controls.Add(this.AdapterInfoBadge);
		this.HeaderPanel.Controls.Add(this.HeaderBottomLine);
		this.LogoBox.Location = new System.Drawing.Point(16, 12);
		this.LogoBox.Name = "LogoBox";
		this.LogoBox.Size = new System.Drawing.Size(34, 34);
		this.LogoBox.SizeMode = System.Windows.Forms.PictureBoxSizeMode.Zoom;
		this.LogoBox.TabStop = false;
		this.TitleLabel.AutoSize = true;
		this.TitleLabel.Location = new System.Drawing.Point(58, 9);
		this.TitleLabel.Name = "TitleLabel";
		this.TitleLabel.Text = "NetVanguard";
		this.SubtitleLabel.AutoSize = true;
		this.SubtitleLabel.Location = new System.Drawing.Point(59, 34);
		this.SubtitleLabel.Name = "SubtitleLabel";
		this.SubtitleLabel.Text = "Network Guardian & Bandwidth Controller";
		this.BgGuardButton.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right;
		this.BgGuardButton.Location = new System.Drawing.Point(696, 15);
		this.BgGuardButton.Name = "BgGuardButton";
		this.BgGuardButton.Size = new System.Drawing.Size(182, 28);
		this.BgGuardButton.TabIndex = 45;
		this.BgGuardButton.TabStop = false;
		this.BgGuardButton.Text = "LID+LOCK GUARD: ON";
		this.BgGuardButton.Click += new System.EventHandler(this.BgGuardButton_Click);
		this.AdapterInfoBadge.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right;
		this.AdapterInfoBadge.Location = new System.Drawing.Point(886, 15);
		this.AdapterInfoBadge.Name = "AdapterInfoBadge";
		this.AdapterInfoBadge.Size = new System.Drawing.Size(420, 28);
		this.AdapterInfoBadge.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
		this.AdapterInfoBadge.Text = "  Initializing Adapter...  ";
		this.HeaderBottomLine.Dock = System.Windows.Forms.DockStyle.Bottom;
		this.HeaderBottomLine.Height = 1;
		this.HeaderBottomLine.Name = "HeaderBottomLine";

		// Center DataGrid Card
		this.ListWrapperPanel.Dock = System.Windows.Forms.DockStyle.Fill;
		this.ListWrapperPanel.Name = "ListWrapperPanel";
		this.ListWrapperPanel.Padding = new System.Windows.Forms.Padding(14, 12, 14, 12);
		this.ListWrapperPanel.Controls.Add(this.ListCardPanel);
		this.ListCardPanel.Dock = System.Windows.Forms.DockStyle.Fill;
		this.ListCardPanel.Name = "ListCardPanel";
		this.ListCardPanel.Padding = new System.Windows.Forms.Padding(1);
		this.ListCardPanel.Controls.Add(this.DeviceList);

		// Bottom Action & Status Dock
		this.BottomPanel.Dock = System.Windows.Forms.DockStyle.Bottom;
		this.BottomPanel.Height = 68;
		this.BottomPanel.Name = "BottomPanel";
		this.BottomPanel.TabIndex = 0;
		this.BottomPanel.Controls.Add(this.Separator);
		this.BottomPanel.Controls.Add(this.ScanButton);
		this.BottomPanel.Controls.Add(this.RefreshButton);
		this.BottomPanel.Controls.Add(this.LimiterButton);
		this.BottomPanel.Controls.Add(this.SnifferButton);
		this.BottomPanel.Controls.Add(this.WebFilterButton);
		this.BottomPanel.Controls.Add(this.OptionsButton);
		this.BottomPanel.Controls.Add(this.FormHelpButton);
		this.BottomPanel.Controls.Add(this.AboutButton);
		this.BottomPanel.Controls.Add(this.RightStatusPanel);

		this.Separator.Dock = System.Windows.Forms.DockStyle.Top;
		this.Separator.Height = 1;
		this.Separator.Name = "Separator";

		this.RightStatusPanel.Dock = System.Windows.Forms.DockStyle.Right;
		this.RightStatusPanel.Width = 372;
		this.RightStatusPanel.Name = "RightStatusPanel";
		this.RightStatusPanel.Controls.Add(this.BlockAllCheck);
		this.RightStatusPanel.Controls.Add(this.RedirectAllCheck);
		this.RightStatusPanel.Controls.Add(this.LoadingIndicator);
		this.RightStatusPanel.Controls.Add(this.Divider1);
		this.RightStatusPanel.Controls.Add(this.label4);
		this.RightStatusPanel.Controls.Add(this.CurrentOperationStatusLabel);
		this.RightStatusPanel.Controls.Add(this.DeviceCountLabel);
		this.RightStatusPanel.Controls.Add(this.OpIndicator);

		this.BlockAllCheck.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left;
		this.BlockAllCheck.Location = new System.Drawing.Point(8, 12);
		this.RedirectAllCheck.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left;
		this.RedirectAllCheck.Location = new System.Drawing.Point(8, 36);
		this.LoadingIndicator.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left;
		this.LoadingIndicator.Location = new System.Drawing.Point(124, 22);
		this.LoadingIndicator.Size = new System.Drawing.Size(22, 22);

		this.Divider1.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left;
		this.Divider1.Font = new System.Drawing.Font("Segoe UI", 18f, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, 0);
		this.Divider1.Location = new System.Drawing.Point(150, 14);
		this.Divider1.Name = "Divider1";
		this.Divider1.Size = new System.Drawing.Size(14, 38);
		this.Divider1.TabIndex = 38;
		this.Divider1.Text = "|";
		this.Divider1.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;

		this.label4.AutoSize = true;
		this.label4.Location = new System.Drawing.Point(168, 13);
		this.label4.Name = "label4";
		this.label4.TabIndex = 34;
		this.label4.Text = "STATUS:";

		this.CurrentOperationStatusLabel.AutoSize = true;
		this.CurrentOperationStatusLabel.Location = new System.Drawing.Point(226, 13);
		this.CurrentOperationStatusLabel.Name = "CurrentOperationStatusLabel";
		this.CurrentOperationStatusLabel.TabIndex = 35;
		this.CurrentOperationStatusLabel.Text = "READY";

		this.DeviceCountLabel.AutoSize = true;
		this.DeviceCountLabel.Location = new System.Drawing.Point(168, 36);
		this.DeviceCountLabel.Name = "DeviceCountLabel";
		this.DeviceCountLabel.TabIndex = 33;
		this.DeviceCountLabel.Text = "0 device(s) found";

		this.OpIndicator.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right;
		this.OpIndicator.Image = NetStalker.Properties.Resources.color_ok;
		this.OpIndicator.Location = new System.Drawing.Point(332, 21);
		this.OpIndicator.Name = "OpIndicator";
		this.OpIndicator.Size = new System.Drawing.Size(26, 26);
		this.OpIndicator.SizeMode = System.Windows.Forms.PictureBoxSizeMode.StretchImage;
		this.OpIndicator.TabIndex = 7;
		this.OpIndicator.TabStop = false;

		base.AutoScaleDimensions = new System.Drawing.SizeF(8f, 17f);
		base.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
		this.BackColor = FluentTheme.MicaBackground;
		base.ClientSize = new System.Drawing.Size(1320, 640);
		this.MinimumSize = new System.Drawing.Size(1180, 560);
		base.Controls.Add(this.ListWrapperPanel);
		base.Controls.Add(this.BottomPanel);
		base.Controls.Add(this.HeaderPanel);
		this.Font = new System.Drawing.Font("Segoe UI", 9f, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, 0);
		base.FormBorderStyle = System.Windows.Forms.FormBorderStyle.Sizable;
		FluentTheme.SafeApplyIcon(this, null);
		base.Margin = new System.Windows.Forms.Padding(2);
		base.MaximizeBox = true;
		base.MinimizeBox = true;
		base.Name = "Main";
		base.StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen;
		this.Text = "NetVanguard";
		base.FormClosing += new System.Windows.Forms.FormClosingEventHandler(this.Main_FormClosing);
		base.Load += new System.EventHandler(this.Main_Load);
		base.Shown += new System.EventHandler(this.Main_Shown);
		base.Resize += new System.EventHandler(this.Main_Resize);
		this.DeviceMenu.ResumeLayout(false);
		this.TrayMenu.ResumeLayout(false);
		((System.ComponentModel.ISupportInitialize)this.LoadingIndicator).EndInit();
		((System.ComponentModel.ISupportInitialize)this.DeviceList).EndInit();
		this.HeaderPanel.ResumeLayout(false);
		this.HeaderPanel.PerformLayout();
		((System.ComponentModel.ISupportInitialize)this.LogoBox).EndInit();
		this.ListWrapperPanel.ResumeLayout(false);
		this.ListCardPanel.ResumeLayout(false);
		this.BottomPanel.ResumeLayout(false);
		this.RightStatusPanel.ResumeLayout(false);
		this.RightStatusPanel.PerformLayout();
		((System.ComponentModel.ISupportInitialize)this.OpIndicator).EndInit();
		base.ResumeLayout(false);
		this.HeaderPanel.SendToBack();
		this.BottomPanel.SendToBack();
		this.ListWrapperPanel.BringToFront();
	}
}
