using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Forms;
using BrightIdeasSoftware;

namespace NetStalker.MainLogic;

public static class FluentTheme
{
	// Refined Windows 11 Mica / Acrylic Dark Palette
	public static readonly Color MicaBackground = Color.FromArgb(24, 26, 31);       // #181A1F
	public static readonly Color HeaderSurface = Color.FromArgb(31, 34, 41);        // #1F2229
	public static readonly Color SurfaceCard = Color.FromArgb(34, 38, 46);          // #22262E
	public static readonly Color SurfaceCardLight = Color.FromArgb(42, 47, 58);     // #2A2F3A
	public static readonly Color SurfaceHover = Color.FromArgb(52, 58, 71);         // #343A47
	public static readonly Color CardBorder = Color.FromArgb(46, 52, 64);           // #2E3440
	public static readonly Color ListBackground = Color.FromArgb(20, 22, 26);       // #14161A
	public static readonly Color ListAlternateRow = Color.FromArgb(25, 28, 34);     // #191C22
	public static readonly Color ListForeground = Color.FromArgb(240, 242, 246);    // #F0F2F6
	public static readonly Color HeaderBackground = Color.FromArgb(32, 36, 44);     // #20242C
	public static readonly Color HeaderHover = Color.FromArgb(44, 49, 60);          // #2C313C
	public static readonly Color HeaderPressed = Color.FromArgb(26, 29, 36);        // #1A1D24

	// Windows 11 Accent Blue
	public static readonly Color AccentBlue = Color.FromArgb(0, 120, 212);          // #0078D4
	public static readonly Color AccentBlueHover = Color.FromArgb(26, 136, 224);    // #1A88E0
	public static readonly Color AccentBluePressed = Color.FromArgb(0, 100, 180);   // #0064B4
	public static readonly Color AccentText = Color.FromArgb(255, 255, 255);

	// Standard Button Colors
	public static readonly Color ButtonBackground = Color.FromArgb(42, 46, 56);     // #2A2E38
	public static readonly Color ButtonHover = Color.FromArgb(54, 60, 73);          // #363C49
	public static readonly Color ButtonPressed = Color.FromArgb(34, 37, 45);        // #22252D
	public static readonly Color ButtonBorder = Color.FromArgb(60, 67, 82);         // #3C4352
	public static readonly Color ButtonForeground = Color.FromArgb(242, 244, 248);

	// Status & Indicator Colors
	public static readonly Color StatusOnline = Color.FromArgb(16, 185, 129);       // #10B981
	public static readonly Color StatusBlocked = Color.FromArgb(239, 68, 68);       // #EF4444
	public static readonly Color StatusWarning = Color.FromArgb(245, 158, 11);      // #F59E0B
	public static readonly Color StatusSky = Color.FromArgb(56, 189, 248);          // #38BDF8

	// Typography Colors
	public static readonly Color TextPrimary = Color.FromArgb(243, 245, 249);       // #F3F5F9
	public static readonly Color TextSecondary = Color.FromArgb(166, 174, 188);     // #A6AEBC
	public static readonly Color TextMuted = Color.FromArgb(110, 118, 133);         // #6E7685
	public static readonly Color Divider = Color.FromArgb(48, 53, 66);              // #303542

	// Input Controls
	public static readonly Color InputBackground = Color.FromArgb(28, 31, 38);      // #1C1F26
	public static readonly Color InputForeground = Color.FromArgb(243, 245, 249);
	public static readonly Color InputBorder = Color.FromArgb(64, 71, 86);

	// Fonts
	public static readonly Font RegularFont = new Font("Segoe UI", 9f, FontStyle.Regular);
	public static readonly Font BoldFont = new Font("Segoe UI", 9f, FontStyle.Bold);
	public static readonly Font HeaderFont = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold);
	public static readonly Font TitleFont = new Font("Segoe UI Semibold", 13f, FontStyle.Bold);
	public static readonly Font SubtitleFont = new Font("Segoe UI", 8.25f, FontStyle.Regular);

	private static readonly ConditionalWeakTable<Control, object> RoundedApplied = new ConditionalWeakTable<Control, object>();

	public static GraphicsPath CreateRoundedRectPath(Rectangle bounds, int radius)
	{
		GraphicsPath path = new GraphicsPath();
		int d = Math.Max(2, radius * 2);
		if (bounds.Width < d || bounds.Height < d)
		{
			path.AddRectangle(bounds);
			return path;
		}
		path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
		path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
		path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
		path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
		path.CloseFigure();
		return path;
	}

	public static void ApplyRoundedCorners(Control control, int radius = 6)
	{
		if (control == null || control.IsDisposed)
		{
			return;
		}
		void UpdateRegion()
		{
			if (control.IsDisposed || control.Width <= 2 || control.Height <= 2)
			{
				return;
			}
			using GraphicsPath path = CreateRoundedRectPath(new Rectangle(0, 0, control.Width, control.Height), radius);
			Region oldRegion = control.Region;
			control.Region = new Region(path);
			oldRegion?.Dispose();
		}

		UpdateRegion();
		if (!RoundedApplied.TryGetValue(control, out _))
		{
			RoundedApplied.Add(control, new object());
			control.Resize += (_, _) => UpdateRegion();
		}
	}

	public static void SafeApplyIcon(Form form, NotifyIcon trayIcon = null)
	{
		try
		{
			Icon icon = null;
			string icoPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "app.ico");
			if (File.Exists(icoPath))
			{
				icon = new Icon(icoPath);
			}
			else
			{
				icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
			}
			if (icon != null)
			{
				if (form != null) form.Icon = icon;
				if (trayIcon != null) trayIcon.Icon = icon;
			}
		}
		catch
		{
		}
	}

	public static Bitmap CreateVectorIcon(string kind, Color color, int size = 16)
	{
		Bitmap bmp = new Bitmap(size, size);
		using (Graphics g = Graphics.FromImage(bmp))
		{
			g.SmoothingMode = SmoothingMode.AntiAlias;
			g.PixelOffsetMode = PixelOffsetMode.HighQuality;
			using Pen pen = new Pen(color, 1.7f)
			{
				StartCap = LineCap.Round,
				EndCap = LineCap.Round,
				LineJoin = LineJoin.Round
			};
			using SolidBrush brush = new SolidBrush(color);

			switch (kind)
			{
				case "router":
					g.DrawArc(pen, 2, 2, 12, 12, 220, 100);
					g.DrawArc(pen, 4.5f, 4.5f, 7, 7, 220, 100);
					g.FillRectangle(brush, 3, 10, 10, 4);
					break;

				case "local":
					g.DrawRectangle(pen, 2, 2.5f, 12, 8.5f);
					g.DrawLine(pen, 5, 13.5f, 11, 13.5f);
					g.FillEllipse(brush, 6.2f, 5f, 3.6f, 3.6f);
					break;

				case "pc":
					g.DrawRectangle(pen, 2, 2.5f, 12, 8.5f);
					g.DrawLine(pen, 8, 11, 8, 13.5f);
					g.DrawLine(pen, 4.5f, 13.5f, 11.5f, 13.5f);
					break;

				case "scan":
					g.DrawEllipse(pen, 2.5f, 2.5f, 11, 11);
					g.DrawLine(pen, 8, 8, 12, 4);
					g.FillEllipse(brush, 6.5f, 6.5f, 3, 3);
					break;

				case "refresh":
					g.DrawArc(pen, 3, 3, 10, 10, 40, 275);
					g.FillPolygon(brush, new PointF[] { new PointF(12.5f, 3.5f), new PointF(13.5f, 7.5f), new PointF(9.5f, 6.5f) });
					break;

				case "limiter":
					g.DrawArc(pen, 2.5f, 3.5f, 11, 11, 180, 180);
					g.DrawLine(pen, 8, 9.5f, 11.5f, 6);
					g.FillEllipse(brush, 6.5f, 8.5f, 3, 3);
					break;

				case "sniffer":
					g.DrawLine(pen, 2, 9, 4.5f, 9);
					g.DrawLine(pen, 4.5f, 9, 6.5f, 4);
					g.DrawLine(pen, 6.5f, 4, 9.5f, 12);
					g.DrawLine(pen, 9.5f, 12, 11.5f, 9);
					g.DrawLine(pen, 11.5f, 9, 14, 9);
					break;

				case "options":
					g.DrawLine(pen, 2, 4.5f, 14, 4.5f);
					g.DrawLine(pen, 2, 8.5f, 14, 8.5f);
					g.DrawLine(pen, 2, 12.5f, 14, 12.5f);
					g.FillEllipse(brush, 4, 2.8f, 3.4f, 3.4f);
					g.FillEllipse(brush, 9, 6.8f, 3.4f, 3.4f);
					g.FillEllipse(brush, 5.5f, 10.8f, 3.4f, 3.4f);
					break;

				case "help":
					g.DrawEllipse(pen, 2, 2, 12, 12);
					g.DrawArc(pen, 5.5f, 4.2f, 5, 4, 190, 210);
					g.FillEllipse(brush, 7.2f, 10.5f, 1.8f, 1.8f);
					break;

				case "about":
					g.DrawEllipse(pen, 2, 2, 12, 12);
					g.DrawLine(pen, 8, 7.2f, 8, 11.2f);
					g.FillEllipse(brush, 7.1f, 4.4f, 1.8f, 1.8f);
					break;

				case "filter":
					g.DrawEllipse(pen, 2.2f, 2.2f, 11.6f, 11.6f);
					g.DrawLine(pen, 4.2f, 11.8f, 11.8f, 4.2f);
					break;

				case "play":
					g.FillPolygon(brush, new PointF[] { new PointF(4, 3), new PointF(13, 8), new PointF(4, 13) });
					break;

				case "stop":
					g.FillRectangle(brush, 4, 4, 8, 8);
					break;

				case "clear":
					g.DrawLine(pen, 4, 4, 12, 12);
					g.DrawLine(pen, 12, 4, 4, 12);
					break;

				case "save":
					g.DrawRectangle(pen, 2.5f, 2.5f, 11, 11);
					g.FillRectangle(brush, 5, 2.5f, 6, 4);
					g.DrawRectangle(pen, 4.5f, 8.5f, 7, 5);
					break;

				case "expand":
					g.DrawLine(pen, 3, 13, 13, 3);
					g.DrawLine(pen, 9, 3, 13, 3);
					g.DrawLine(pen, 13, 3, 13, 7);
					break;

				case "request":
					g.DrawLine(pen, 3, 8, 13, 8);
					g.DrawLine(pen, 9, 4, 13, 8);
					g.DrawLine(pen, 9, 12, 13, 8);
					break;

				case "response":
					g.DrawLine(pen, 13, 8, 3, 8);
					g.DrawLine(pen, 7, 4, 3, 8);
					g.DrawLine(pen, 7, 12, 3, 8);
					break;
			}
		}
		return bmp;
	}

	public static Bitmap CreateShieldLogo(int size = 32)
	{
		Bitmap bmp = new Bitmap(size, size);
		using (Graphics g = Graphics.FromImage(bmp))
		{
			g.SmoothingMode = SmoothingMode.AntiAlias;
			Rectangle rect = new Rectangle(1, 1, size - 2, size - 2);
			using GraphicsPath bg = CreateRoundedRectPath(rect, 8);
			using LinearGradientBrush grad = new LinearGradientBrush(rect, AccentBlue, Color.FromArgb(14, 165, 233), 45f);
			g.FillPath(grad, bg);

			using Pen shieldPen = new Pen(Color.White, 2f) { LineJoin = LineJoin.Round };
			PointF[] shieldPts = new PointF[]
			{
				new PointF(size * 0.50f, size * 0.22f),
				new PointF(size * 0.75f, size * 0.32f),
				new PointF(size * 0.72f, size * 0.58f),
				new PointF(size * 0.50f, size * 0.78f),
				new PointF(size * 0.28f, size * 0.58f),
				new PointF(size * 0.25f, size * 0.32f)
			};
			g.DrawPolygon(shieldPen, shieldPts);
			using Pen pulsePen = new Pen(Color.White, 1.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
			g.DrawLine(pulsePen, size * 0.36f, size * 0.50f, size * 0.46f, size * 0.50f);
			g.DrawLine(pulsePen, size * 0.46f, size * 0.50f, size * 0.51f, size * 0.40f);
			g.DrawLine(pulsePen, size * 0.51f, size * 0.40f, size * 0.56f, size * 0.60f);
			g.DrawLine(pulsePen, size * 0.56f, size * 0.60f, size * 0.64f, size * 0.50f);
		}
		return bmp;
	}

	public static void InitImageList(ImageList list)
	{
		if (list == null) return;
		try
		{
			list.ImageSize = new Size(18, 18);
			list.ColorDepth = ColorDepth.Depth32Bit;
			list.Images.Add("router", CreateVectorIcon("router", StatusOnline, 18));
			list.Images.Add("pc", CreateVectorIcon("pc", StatusSky, 18));
			list.Images.Add("local", CreateVectorIcon("local", Color.FromArgb(167, 139, 250), 18));
			list.Images.Add("request", CreateVectorIcon("request", StatusSky, 18));
			list.Images.Add("response", CreateVectorIcon("response", StatusOnline, 18));
		}
		catch
		{
		}
	}

	public static void EnableImmersiveDarkMode(IntPtr handle)
	{
		if (handle == IntPtr.Zero) return;
		try
		{
			if (NativeMethods.DwmSetWindowAttribute(handle, 20, new int[1] { 1 }, 4) != 0)
			{
				NativeMethods.DwmSetWindowAttribute(handle, 19, new int[1] { 1 }, 4);
			}
			// Seamlessly blend Windows 11 title bar caption with HeaderSurface (#1F2229 -> BGR 0x0029221F)
			int captionColorBgr = (HeaderSurface.B << 16) | (HeaderSurface.G << 8) | HeaderSurface.R;
			int borderColorBgr = (CardBorder.B << 16) | (CardBorder.G << 8) | CardBorder.R;
			NativeMethods.DwmSetWindowAttribute(handle, 35, new int[1] { captionColorBgr }, 4);
			NativeMethods.DwmSetWindowAttribute(handle, 34, new int[1] { borderColorBgr }, 4);
		}
		catch
		{
		}
	}

	public static void StyleButton(Button button, bool isPrimary = false, string iconKind = null)
	{
		if (button == null) return;

		button.FlatStyle = FlatStyle.Flat;
		button.Font = isPrimary ? BoldFont : RegularFont;
		button.Cursor = Cursors.Hand;
		button.ImageList = null;

		if (isPrimary)
		{
			button.BackColor = AccentBlue;
			button.ForeColor = AccentText;
			button.FlatAppearance.BorderSize = 0;
			button.FlatAppearance.MouseOverBackColor = AccentBlueHover;
			button.FlatAppearance.MouseDownBackColor = AccentBluePressed;
		}
		else
		{
			button.BackColor = ButtonBackground;
			button.ForeColor = ButtonForeground;
			button.FlatAppearance.BorderSize = 1;
			button.FlatAppearance.BorderColor = ButtonBorder;
			button.FlatAppearance.MouseOverBackColor = ButtonHover;
			button.FlatAppearance.MouseDownBackColor = ButtonPressed;
		}

		if (!string.IsNullOrEmpty(iconKind))
		{
			button.Image = CreateVectorIcon(iconKind, button.ForeColor, 16);
			button.TextImageRelation = TextImageRelation.ImageBeforeText;
			button.ImageAlign = ContentAlignment.MiddleCenter;
			button.TextAlign = ContentAlignment.MiddleCenter;
			button.Padding = new Padding(4, 0, 4, 0);
		}
		else
		{
			button.TextImageRelation = TextImageRelation.Overlay;
			button.TextAlign = ContentAlignment.MiddleCenter;
		}

		ApplyRoundedCorners(button, 6);
	}

	public static void StyleContextMenu(ContextMenuStrip menu)
	{
		if (menu == null) return;
		menu.Renderer = new FluentDarkMenuRenderer();
		menu.BackColor = SurfaceCard;
		menu.ForeColor = TextPrimary;
		menu.Font = RegularFont;
		foreach (ToolStripItem item in menu.Items)
		{
			item.ForeColor = TextPrimary;
			item.Font = RegularFont;
		}
	}

	public static void StyleObjectListView(FastObjectListView list, HeaderFormatStyle headerStyle)
	{
		if (list == null) return;

		HeaderStateStyle normal = new HeaderStateStyle
		{
			BackColor = HeaderBackground,
			ForeColor = TextSecondary,
			Font = HeaderFont
		};

		HeaderStateStyle hot = new HeaderStateStyle
		{
			BackColor = HeaderHover,
			ForeColor = TextPrimary,
			Font = HeaderFont
		};

		HeaderStateStyle pressed = new HeaderStateStyle
		{
			BackColor = HeaderPressed,
			ForeColor = TextPrimary,
			Font = HeaderFont
		};

		if (headerStyle != null)
		{
			headerStyle.Normal = normal;
			headerStyle.Hot = hot;
			headerStyle.Pressed = pressed;
			list.HeaderFormatStyle = headerStyle;
		}

		list.BackColor = ListBackground;
		list.ForeColor = ListForeground;
		list.UseAlternatingBackColors = true;
		list.AlternateRowBackColor = ListAlternateRow;
		list.SelectedBackColor = Color.FromArgb(0, 96, 176);
		list.SelectedForeColor = AccentText;
		list.UnfocusedSelectedBackColor = Color.FromArgb(40, 56, 78);
		list.UnfocusedSelectedForeColor = TextPrimary;
		list.Font = RegularFont;
		list.RowHeight = 36;
		list.GridLines = false;
	}
}

public class FluentDarkColorTable : ProfessionalColorTable
{
	public override Color MenuItemSelected => FluentTheme.AccentBlue;
	public override Color MenuItemBorder => Color.Transparent;
	public override Color MenuBorder => FluentTheme.ButtonBorder;
	public override Color MenuItemSelectedGradientBegin => FluentTheme.AccentBlue;
	public override Color MenuItemSelectedGradientEnd => FluentTheme.AccentBlue;
	public override Color ToolStripDropDownBackground => FluentTheme.SurfaceCard;
	public override Color ImageMarginGradientBegin => FluentTheme.SurfaceCard;
	public override Color ImageMarginGradientMiddle => FluentTheme.SurfaceCard;
	public override Color ImageMarginGradientEnd => FluentTheme.SurfaceCard;
	public override Color SeparatorDark => FluentTheme.Divider;
	public override Color SeparatorLight => Color.FromArgb(30, 30, 30);
	public override Color MenuItemPressedGradientBegin => FluentTheme.AccentBluePressed;
	public override Color MenuItemPressedGradientEnd => FluentTheme.AccentBluePressed;
}

public class FluentDarkMenuRenderer : ToolStripProfessionalRenderer
{
	public FluentDarkMenuRenderer() : base(new FluentDarkColorTable())
	{
	}

	protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
	{
		e.TextColor = e.Item.Selected ? Color.White : FluentTheme.TextPrimary;
		base.OnRenderItemText(e);
	}
}
