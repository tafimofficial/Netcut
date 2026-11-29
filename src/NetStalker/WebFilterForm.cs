using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using NetStalker.MainLogic;

namespace NetStalker;

public sealed class WebFilterForm : Form
{
	private readonly CheckBox _enableCheck;

	private readonly CheckBox _localPcCheck;

	private readonly CheckBox _autoRedirectCheck;

	private readonly TextBox _domainBox;

	private readonly ListBox _domainsList;

	private readonly Label _countLabel;

	private readonly Label _feedbackLabel;

	private readonly Button _saveButton;

	private readonly Button _cancelButton;

	public bool AutoRedirectRequested { get; private set; }

	protected override void OnHandleCreated(EventArgs e)
	{
		base.OnHandleCreated(e);
		FluentTheme.EnableImmersiveDarkMode(Handle);
	}

	public WebFilterForm(bool hasRedirectedDevices)
	{
		Text = "NetVanguard — Website & App Blocker";
		StartPosition = FormStartPosition.CenterParent;
		FormBorderStyle = FormBorderStyle.FixedDialog;
		MaximizeBox = false;
		MinimizeBox = false;
		ShowInTaskbar = false;
		ClientSize = new Size(560, 560);
		BackColor = FluentTheme.MicaBackground;
		ForeColor = Color.FromArgb(242, 245, 250);
		Font = new Font("Segoe UI", 9.5f);

		// Header Banner
		Panel headerPanel = new Panel
		{
			Dock = DockStyle.Top,
			Height = 68,
			BackColor = FluentTheme.HeaderSurface,
			Padding = new Padding(18, 12, 18, 10)
		};
		PictureBox iconBox = new PictureBox
		{
			Location = new Point(18, 18),
			Size = new Size(28, 28),
			SizeMode = PictureBoxSizeMode.CenterImage,
			Image = FluentTheme.CreateVectorIcon("filter", FluentTheme.AccentBlue, 24)
		};
		Label titleLabel = new Label
		{
			Text = "Website & App Blocker",
			Location = new Point(54, 10),
			AutoSize = true,
			Font = new Font("Segoe UI Semibold", 12.5f),
			ForeColor = Color.FromArgb(245, 247, 252)
		};
		Label subtitleLabel = new Label
		{
			Text = "Blocks websites & mobile/desktop apps across redirected LAN devices (DNS + TLS SNI + HTTP + QUIC)",
			Location = new Point(54, 35),
			Size = new Size(490, 20),
			Font = new Font("Segoe UI", 8.5f),
			ForeColor = Color.FromArgb(165, 174, 188)
		};
		headerPanel.Controls.Add(iconBox);
		headerPanel.Controls.Add(titleLabel);
		headerPanel.Controls.Add(subtitleLabel);

		// Bottom Action Bar
		Panel bottomPanel = new Panel
		{
			Dock = DockStyle.Bottom,
			Height = 58,
			BackColor = FluentTheme.HeaderSurface
		};
		_feedbackLabel = new Label
		{
			Location = new Point(18, 18),
			Size = new Size(295, 22),
			Font = new Font("Segoe UI", 8.5f),
			ForeColor = FluentTheme.StatusSky,
			Text = ""
		};
		_cancelButton = new Button
		{
			Text = "CANCEL",
			DialogResult = DialogResult.Cancel,
			Location = new Point(324, 11),
			Size = new Size(96, 36),
			Cursor = Cursors.Hand
		};
		StyleDialogButton(_cancelButton, isPrimary: false, accentOverride: null);

		_saveButton = new Button
		{
			Text = "SAVE & APPLY",
			Location = new Point(428, 11),
			Size = new Size(116, 36),
			Cursor = Cursors.Hand
		};
		StyleDialogButton(_saveButton, isPrimary: true, accentOverride: null);
		_saveButton.Click += SaveButton_Click;

		bottomPanel.Controls.Add(_feedbackLabel);
		bottomPanel.Controls.Add(_cancelButton);
		bottomPanel.Controls.Add(_saveButton);

		// Main Content Container
		Panel bodyPanel = new Panel
		{
			Dock = DockStyle.Fill,
			Padding = new Padding(16, 12, 16, 10),
			BackColor = FluentTheme.MicaBackground
		};

		// Card 1: Options
		Panel optionsCard = new Panel
		{
			Location = new Point(16, 12),
			Size = new Size(528, 106),
			BackColor = FluentTheme.SurfaceCard
		};

		_enableCheck = new CheckBox
		{
			Text = "Enable Website & App Blocker (for Redirected LAN Devices)",
			Location = new Point(14, 12),
			Size = new Size(495, 24),
			Checked = WebFilterManager.Enabled,
			Font = new Font("Segoe UI Semibold", 9.5f),
			ForeColor = Color.FromArgb(240, 244, 250)
		};
		_localPcCheck = new CheckBox
		{
			Text = "Also block on This PC (updates Windows Hosts + flushes DNS)",
			Location = new Point(14, 42),
			Size = new Size(495, 24),
			Checked = WebFilterManager.BlockOnLocalPc,
			Font = new Font("Segoe UI", 9f),
			ForeColor = Color.FromArgb(215, 222, 234)
		};
		_autoRedirectCheck = new CheckBox
		{
			Text = hasRedirectedDevices
				? "LAN devices already redirected (new links apply immediately)"
				: "Auto-enable Redirect on all LAN devices when saved (required for phones/TVs)",
			Location = new Point(14, 72),
			Size = new Size(495, 24),
			Checked = !hasRedirectedDevices,
			Enabled = !hasRedirectedDevices,
			Font = new Font("Segoe UI", 8.8f),
			ForeColor = hasRedirectedDevices ? FluentTheme.StatusOnline : FluentTheme.StatusWarning
		};

		optionsCard.Controls.Add(_enableCheck);
		optionsCard.Controls.Add(_localPcCheck);
		optionsCard.Controls.Add(_autoRedirectCheck);

		// Card 2: Quick Add & Link Input
		Panel inputCard = new Panel
		{
			Location = new Point(16, 128),
			Size = new Size(528, 104),
			BackColor = FluentTheme.SurfaceCard
		};

		Label presetLabel = new Label
		{
			Text = "Quick Presets (blocks website + mobile/desktop app):",
			Location = new Point(14, 10),
			AutoSize = true,
			Font = new Font("Segoe UI", 8.5f),
			ForeColor = Color.FromArgb(165, 174, 188)
		};

		Button ytBtn = CreatePresetButton("+ YouTube", "youtube.com", 14, 30);
		Button fbBtn = CreatePresetButton("+ Facebook", "facebook.com", 112, 30);
		Button igBtn = CreatePresetButton("+ Instagram", "instagram.com", 214, 30);
		Button ttBtn = CreatePresetButton("+ TikTok", "tiktok.com", 320, 30);

		_domainBox = new TextBox
		{
			Location = new Point(14, 67),
			Size = new Size(406, 26),
			BackColor = Color.FromArgb(20, 24, 34),
			ForeColor = Color.FromArgb(242, 245, 250),
			BorderStyle = BorderStyle.FixedSingle,
			Font = new Font("Segoe UI", 9.5f)
		};
		_domainBox.KeyDown += (s, e) =>
		{
			if (e.KeyCode == Keys.Enter)
			{
				e.SuppressKeyPress = true;
				AddDomainFromInput();
			}
		};

		Button addBtn = new Button
		{
			Text = "ADD LINK",
			Location = new Point(428, 65),
			Size = new Size(86, 28),
			Cursor = Cursors.Hand
		};
		StyleDialogButton(addBtn, isPrimary: true, accentOverride: null);
		addBtn.Click += (s, e) => AddDomainFromInput();

		inputCard.Controls.Add(presetLabel);
		inputCard.Controls.Add(ytBtn);
		inputCard.Controls.Add(fbBtn);
		inputCard.Controls.Add(igBtn);
		inputCard.Controls.Add(ttBtn);
		inputCard.Controls.Add(_domainBox);
		inputCard.Controls.Add(addBtn);

		// Card 3: Blocked Domains List
		Panel listCard = new Panel
		{
			Location = new Point(16, 242),
			Size = new Size(528, 178),
			BackColor = FluentTheme.SurfaceCard
		};

		_countLabel = new Label
		{
			Location = new Point(14, 10),
			Size = new Size(400, 20),
			Font = new Font("Segoe UI Semibold", 9f),
			ForeColor = Color.FromArgb(225, 232, 242)
		};

		_domainsList = new ListBox
		{
			Location = new Point(14, 34),
			Size = new Size(406, 130),
			BackColor = Color.FromArgb(20, 24, 34),
			ForeColor = Color.FromArgb(240, 244, 250),
			BorderStyle = BorderStyle.FixedSingle,
			SelectionMode = SelectionMode.MultiExtended,
			Font = new Font("Consolas", 9.5f),
			IntegralHeight = false
		};
		_domainsList.KeyDown += (s, e) =>
		{
			if (e.KeyCode == Keys.Delete)
			{
				RemoveSelectedDomains();
			}
		};

		Button removeBtn = new Button
		{
			Text = "REMOVE",
			Location = new Point(428, 34),
			Size = new Size(86, 34),
			Cursor = Cursors.Hand
		};
		StyleDialogButton(removeBtn, isPrimary: false, accentOverride: null);
		removeBtn.Click += (s, e) => RemoveSelectedDomains();

		Button clearBtn = new Button
		{
			Text = "CLEAR ALL",
			Location = new Point(428, 76),
			Size = new Size(86, 34),
			Cursor = Cursors.Hand
		};
		StyleDialogButton(clearBtn, isPrimary: false, accentOverride: FluentTheme.StatusBlocked);
		clearBtn.Click += (s, e) =>
		{
			_domainsList.Items.Clear();
			UpdateCountLabel();
			_feedbackLabel.ForeColor = FluentTheme.StatusWarning;
			_feedbackLabel.Text = "Cleared all rules (click SAVE & APPLY to confirm).";
		};

		listCard.Controls.Add(_countLabel);
		listCard.Controls.Add(_domainsList);
		listCard.Controls.Add(removeBtn);
		listCard.Controls.Add(clearBtn);

		bodyPanel.Controls.Add(optionsCard);
		bodyPanel.Controls.Add(inputCard);
		bodyPanel.Controls.Add(listCard);

		Controls.Add(bodyPanel);
		Controls.Add(bottomPanel);
		Controls.Add(headerPanel);

		CancelButton = _cancelButton;

		foreach (string d in WebFilterManager.GetBlockedDomainsSnapshot())
		{
			_domainsList.Items.Add(d);
		}
		UpdateCountLabel();
	}

	private Button CreatePresetButton(string label, string domain, int x, int y)
	{
		Button btn = new Button
		{
			Text = label,
			Location = new Point(x, y),
			Size = new Size(92, 26),
			Cursor = Cursors.Hand,
			Font = new Font("Segoe UI Semibold", 8.5f)
		};
		StyleDialogButton(btn, isPrimary: false, accentOverride: null);
		btn.Click += (s, e) => AddNormalizedDomain(domain);
		return btn;
	}

	private static void StyleDialogButton(Button btn, bool isPrimary, Color? accentOverride)
	{
		btn.FlatStyle = FlatStyle.Flat;
		btn.UseVisualStyleBackColor = false;
		if (isPrimary)
		{
			btn.BackColor = FluentTheme.AccentBlue;
			btn.ForeColor = Color.FromArgb(14, 18, 26);
			btn.FlatAppearance.BorderColor = FluentTheme.AccentBlue;
			btn.FlatAppearance.BorderSize = 1;
			btn.Font = new Font("Segoe UI Semibold", 8.5f);
		}
		else
		{
			btn.BackColor = FluentTheme.SurfaceCardLight;
			btn.ForeColor = accentOverride ?? Color.FromArgb(232, 236, 244);
			btn.FlatAppearance.BorderColor = accentOverride ?? FluentTheme.Divider;
			btn.FlatAppearance.BorderSize = 1;
			btn.Font = new Font("Segoe UI Semibold", 8.5f);
		}
	}

	private void AddDomainFromInput()
	{
		string raw = _domainBox.Text;
		if (string.IsNullOrWhiteSpace(raw))
		{
			return;
		}
		string[] parts = raw.Split(new[] { ',', ';', '\r', '\n', ' ' }, StringSplitOptions.RemoveEmptyEntries);
		int added = 0;
		foreach (string part in parts)
		{
			if (AddNormalizedDomain(part))
			{
				added++;
			}
		}
		if (added > 0)
		{
			_domainBox.Clear();
			_enableCheck.Checked = true;
		}
	}

	private bool AddNormalizedDomain(string rawInput)
	{
		string norm = WebFilterManager.NormalizeDomain(rawInput);
		if (string.IsNullOrEmpty(norm) || !norm.Contains("."))
		{
			_feedbackLabel.ForeColor = FluentTheme.StatusBlocked;
			_feedbackLabel.Text = "Enter a valid website/domain (e.g. youtube.com).";
			return false;
		}
		foreach (object item in _domainsList.Items)
		{
			if (string.Equals(item?.ToString(), norm, StringComparison.OrdinalIgnoreCase))
			{
				_feedbackLabel.ForeColor = FluentTheme.StatusSky;
				_feedbackLabel.Text = norm + " is already in the block list.";
				return false;
			}
		}
		_domainsList.Items.Add(norm);
		_enableCheck.Checked = true;
		UpdateCountLabel();
		_feedbackLabel.ForeColor = FluentTheme.StatusOnline;
		_feedbackLabel.Text = "Added " + norm + " (app & CDN aliases included).";
		return true;
	}

	private void RemoveSelectedDomains()
	{
		if (_domainsList.SelectedIndices.Count == 0)
		{
			return;
		}
		List<int> indices = _domainsList.SelectedIndices.Cast<int>().OrderByDescending(i => i).ToList();
		foreach (int idx in indices)
		{
			_domainsList.Items.RemoveAt(idx);
		}
		UpdateCountLabel();
	}

	private void UpdateCountLabel()
	{
		_countLabel.Text = $"Blocked Websites & Apps ({_domainsList.Items.Count} rules):";
	}

	private void SaveButton_Click(object sender, EventArgs e)
	{
		if (!string.IsNullOrWhiteSpace(_domainBox.Text))
		{
			AddDomainFromInput();
		}

		List<string> domains = new List<string>();
		foreach (object item in _domainsList.Items)
		{
			if (item != null)
			{
				domains.Add(item.ToString());
			}
		}

		string hostsStatus = WebFilterManager.UpdateAndSave(_enableCheck.Checked, _localPcCheck.Checked, domains);
		AutoRedirectRequested = _enableCheck.Checked && _autoRedirectCheck.Enabled && _autoRedirectCheck.Checked && domains.Count > 0;

		if (!string.IsNullOrEmpty(hostsStatus))
		{
			_feedbackLabel.ForeColor = FluentTheme.StatusWarning;
			_feedbackLabel.Text = hostsStatus;
		}

		DialogResult = DialogResult.OK;
		Close();
	}
}
