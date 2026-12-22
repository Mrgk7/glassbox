using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GlassBox.Interop;
using GlassBox.Models;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Point = System.Windows.Point;

namespace GlassBox.Views;

public partial class ClockWidgetWindow : Window
{
    private readonly AppConfig _appConfig;
    private readonly Action _onSaveConfig;
    private readonly Action _onOpenSettings;
    private readonly Action _onToggleLock;
    private readonly DispatcherTimer _timer;

    private bool _isDragging;
    private Point _dragStartScreen;
    private double _startLeft;
    private double _startTop;

    public ClockWidgetWindow(
        AppConfig appConfig,
        Action onSaveConfig,
        Action onOpenSettings,
        Action onToggleLock)
    {
        InitializeComponent();

        _appConfig = appConfig;
        _onSaveConfig = onSaveConfig;
        _onOpenSettings = onOpenSettings;
        _onToggleLock = onToggleLock;

        Left = appConfig.ClockPos.Left;
        Top = appConfig.ClockPos.Top;

        var theme = ThemePalette.Get(_appConfig.ThemeId);
        Win32Glass.PinToDesktopLayer(this);
        Win32Glass.EnableAcrylicBlur(this, opacity: (byte)(_appConfig.GlassOpacity * 220), tintRgb: theme.AcrylicTintRgb, cornerRadiusDip: 22);

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => UpdateClock();
        _timer.Start();

        ApplyVisualConfig();
        UpdateClock();
        Closed += (_, _) => _timer.Stop();
    }

    public void ApplyVisualConfig()
    {
        LockMenuItem.Header = _appConfig.LockLayout ? "Unlock Layout" : "Lock Layout";
        var theme = ThemePalette.Get(_appConfig.ThemeId);
        Color accent = ThemePalette.ColorFromHex(_appConfig.AccentHex);
        GreetingDot.Fill = new SolidColorBrush(Color.FromArgb(240, accent.R, accent.G, accent.B));
        GreetingText.Foreground = new SolidColorBrush(Color.FromArgb(230, accent.R, accent.G, accent.B));
        TimeText.Foreground = ThemePalette.BrushFromHex(theme.PrimaryTextHex);
        SecondsText.Foreground = ThemePalette.BrushFromHex(theme.MutedTextHex);
        AmPmText.Foreground = ThemePalette.BrushFromHex(theme.MutedTextHex);
        DateText.Foreground = ThemePalette.BrushFromHex(theme.SecondaryTextHex);

        GlassRoot.Background = theme.GetSurfaceBrush(_appConfig.GlassOpacity, scale: 120, min: 24, max: 205);
        GlassRoot.BorderBrush = theme.GetGlassBorderBrush(hovered: false);
        if (IsLoaded)
        {
            Win32Glass.UpdateAcrylicTint(this, (byte)Math.Clamp((int)(_appConfig.GlassOpacity * 175), 32, 215), theme.AcrylicTintRgb);
        }
        UpdateClock();
    }

    private void UpdateClock()
    {
        var now = DateTime.Now;
        GreetingText.Text = now.Hour switch
        {
            < 12 => "Good morning",
            < 17 => "Good afternoon",
            _ => "Good evening"
        };

        if (_appConfig.Use24HourClock)
        {
            TimeText.Text = now.ToString("HH:mm");
            AmPmText.Text = "24H";
        }
        else
        {
            TimeText.Text = now.ToString("hh:mm");
            AmPmText.Text = now.ToString("tt").ToUpperInvariant();
        }

        SecondsText.Text = now.ToString("ss");
        DateText.Text = now.ToString("dddd, MMMM d");
    }

    private void Widget_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_appConfig.LockLayout) return;
        _isDragging = true;
        _dragStartScreen = PointToScreen(e.GetPosition(this));
        _startLeft = Left;
        _startTop = Top;
        GlassRoot.CaptureMouse();
    }

    private void Widget_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDragging || e.LeftButton != MouseButtonState.Pressed) return;
        var current = PointToScreen(e.GetPosition(this));
        var source = PresentationSource.FromVisual(this);
        double dpiX = source?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
        double dpiY = source?.CompositionTarget?.TransformToDevice.M22 ?? 1.0;

        Left = _startLeft + ((current.X - _dragStartScreen.X) / dpiX);
        Top = _startTop + ((current.Y - _dragStartScreen.Y) / dpiY);
    }

    private void Widget_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDragging) return;
        _isDragging = false;
        GlassRoot.ReleaseMouseCapture();

        var work = SystemParameters.WorkArea;
        double targetLeft = _appConfig.SnapToGrid ? Math.Round(Left / 16.0) * 16.0 : Left;
        double targetTop = _appConfig.SnapToGrid ? Math.Round(Top / 16.0) * 16.0 : Top;
        Left = Math.Clamp(targetLeft, work.Left, work.Right - Width);
        Top = Math.Clamp(targetTop, work.Top, work.Bottom - Height);
        _appConfig.ClockPos.Left = Left;
        _appConfig.ClockPos.Top = Top;
        _onSaveConfig();
    }

    private void MenuSettings_Click(object sender, RoutedEventArgs e) => _onOpenSettings();
    private void MenuToggleLock_Click(object sender, RoutedEventArgs e) => _onToggleLock();
}
