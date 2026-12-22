using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GlassBox.Services;

public sealed class TrayService : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly Icon _trayIcon;
    private readonly ToolStripMenuItem _lockItem;
    private readonly ToolStripMenuItem _visibilityItem;
    private readonly ToolStripMenuItem _pinnedMenu;
    private readonly Action _onUnpinAll;

    public TrayService(
        Action onQuickSearch,
        Action onOpenSettings,
        Action onAddBox,
        Action onToggleLock,
        Action onToggleVisibility,
        Action onResetPositions,
        Action onUnpinAll,
        Action onQuit)
    {
        _trayIcon = CreateGlassIcon();
        _onUnpinAll = onUnpinAll;

        var menu = new ContextMenuStrip();
        menu.Items.Add("Quick Search (Ctrl+Alt+Space)", null, (_, _) => onQuickSearch());
        menu.Items.Add("Open Settings", null, (_, _) => onOpenSettings());
        menu.Items.Add("+ New Category Box", null, (_, _) => onAddBox());
        menu.Items.Add(new ToolStripSeparator());

        _pinnedMenu = new ToolStripMenuItem("Pinned Windows (0)");
        _pinnedMenu.DropDownItems.Add(new ToolStripMenuItem("(None)") { Enabled = false });
        menu.Items.Add(_pinnedMenu);
        menu.Items.Add(new ToolStripSeparator());

        _lockItem = new ToolStripMenuItem("Lock Layout", null, (_, _) => onToggleLock());
        _visibilityItem = new ToolStripMenuItem("Hide Widgets", null, (_, _) => onToggleVisibility());
        menu.Items.Add(_lockItem);
        menu.Items.Add(_visibilityItem);
        menu.Items.Add("Reset Positions", null, (_, _) => onResetPositions());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Quit GlassBox", null, (_, _) => onQuit());

        _notifyIcon = new NotifyIcon
        {
            Icon = _trayIcon,
            Text = "GlassBox Desktop Organizer",
            Visible = true,
            ContextMenuStrip = menu
        };

        _notifyIcon.DoubleClick += (_, _) => onOpenSettings();
    }

    public void UpdateStates(bool isLocked, bool isVisible)
    {
        _lockItem.Text = isLocked ? "Unlock Layout" : "Lock Layout";
        _visibilityItem.Text = isVisible ? "Hide Widgets" : "Show Widgets";
    }

    public void ShowNotification(string title, string message)
    {
        try
        {
            _notifyIcon.ShowBalloonTip(5000, title, message, ToolTipIcon.Info);
        }
        catch { }
    }

    public void UpdatePinnedWindows(IReadOnlyList<(IntPtr Hwnd, string Title)> pinned, Action<IntPtr> onUnpinOne)
    {
        _pinnedMenu.Text = $"Pinned Windows ({pinned.Count})";
        _pinnedMenu.DropDownItems.Clear();

        if (pinned.Count == 0)
        {
            _pinnedMenu.DropDownItems.Add(new ToolStripMenuItem("(None — press Ctrl+Alt+T to pin)") { Enabled = false });
            return;
        }

        foreach (var (hwnd, title) in pinned)
        {
            string label = title.Length > 42 ? title[..39] + "..." : title;
            IntPtr target = hwnd;
            _pinnedMenu.DropDownItems.Add($"Unpin: {label}", null, (_, _) => onUnpinOne(target));
        }

        _pinnedMenu.DropDownItems.Add(new ToolStripSeparator());
        _pinnedMenu.DropDownItems.Add("Unpin All Windows", null, (_, _) => _onUnpinAll());
    }

    private static Icon CreateGlassIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        using var bgBrush = new LinearGradientBrush(
            new Rectangle(2, 2, 28, 28),
            Color.FromArgb(245, 124, 140, 255),
            Color.FromArgb(245, 79, 70, 229),
            45f);

        using var path = RoundedRect(new Rectangle(2, 2, 28, 28), 8);
        g.FillPath(bgBrush, path);

        using var borderPen = new Pen(Color.FromArgb(180, 255, 255, 255), 1.5f);
        g.DrawPath(borderPen, path);

        using var tileBrush = new SolidBrush(Color.FromArgb(230, 255, 255, 255));
        g.FillRectangle(tileBrush, 8, 8, 6, 6);
        g.FillRectangle(tileBrush, 18, 8, 6, 6);
        g.FillRectangle(tileBrush, 8, 18, 6, 6);
        g.FillRectangle(tileBrush, 18, 18, 6, 6);

        IntPtr hIcon = bmp.GetHicon();
        try
        {
            using var tmp = Icon.FromHandle(hIcon);
            return (Icon)tmp.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr handle);

    private static GraphicsPath RoundedRect(Rectangle bounds, int radius)
    {
        int d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _trayIcon.Dispose();
    }
}
