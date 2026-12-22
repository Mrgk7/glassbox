using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using GlassBox.Interop;
using GlassBox.Models;
using GlassBox.Services;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;
using DataFormats = System.Windows.DataFormats;
using DragDropEffects = System.Windows.DragDropEffects;
using DragEventArgs = System.Windows.DragEventArgs;
using Image = System.Windows.Controls.Image;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Point = System.Windows.Point;

namespace GlassBox.Views;

public partial class FolderTileWindow : Window
{
    public BoxConfig Config { get; }
    private readonly AppConfig _appConfig;
    private readonly Action<FolderTileWindow, List<DesktopItem>> _onOpenDrawer;
    private readonly Action _onSaveConfig;
    private readonly Action _onOpenSettings;
    private readonly Action _onToggleLock;

    private FileSystemWatcher? _watcher;
    private readonly DispatcherTimer _debounceTimer;
    private List<DesktopItem> _items = new();
    private CancellationTokenSource? _loadCts;

    private bool _isPointerDown;
    private bool _isDragging;
    private bool _isResizing;
    private Point _dragStartScreen;
    private double _startLeft;
    private double _startTop;
    private double _startWidth;
    private double _startHeight;

    public FolderTileWindow(
        BoxConfig config,
        AppConfig appConfig,
        Action<FolderTileWindow, List<DesktopItem>> onOpenDrawer,
        Action onSaveConfig,
        Action onOpenSettings,
        Action onToggleLock)
    {
        InitializeComponent();

        Config = config;
        _appConfig = appConfig;
        _onOpenDrawer = onOpenDrawer;
        _onSaveConfig = onSaveConfig;
        _onOpenSettings = onOpenSettings;
        _onToggleLock = onToggleLock;

        Left = config.Left;
        Top = config.Top;
        Width = Math.Clamp(config.Width > 0 ? config.Width : 136, 96, 360);
        Height = Math.Clamp(config.Height > 0 ? config.Height : 154, 96, 360);

        var theme = ThemePalette.Get(_appConfig.ThemeId);
        Win32Glass.PinToDesktopLayer(this);
        Win32Glass.EnableAcrylicBlur(this, opacity: (byte)(_appConfig.GlassOpacity * 220), tintRgb: theme.AcrylicTintRgb, cornerRadiusDip: 22);

        _debounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        _debounceTimer.Tick += (_, _) =>
        {
            _debounceTimer.Stop();
            _ = RefreshItemsAsync();
        };

        ApplyVisualConfig();
        StartWatcher();
        Loaded += async (_, _) => await RefreshItemsAsync();
        Closed += (_, _) => _watcher?.Dispose();
    }

    public void ApplyVisualConfig()
    {
        TitleText.Text = Config.Title;
        LockMenuItem.Header = _appConfig.LockLayout ? "Unlock Layout" : "Lock Layout";

        var theme = ThemePalette.Get(_appConfig.ThemeId);
        Color accent = ThemePalette.ColorFromHex(Config.AccentHex);
        AccentGlow.Background = new SolidColorBrush(accent);
        CountBadge.BorderBrush = new SolidColorBrush(Color.FromArgb(150, accent.R, accent.G, accent.B));
        CountBadge.Background = ThemePalette.BrushFromHex(theme.BadgeBgHex);
        CountText.Foreground = ThemePalette.BrushFromHex(theme.PrimaryTextHex);
        TitleText.Foreground = ThemePalette.BrushFromHex(theme.PrimaryTextHex);

        int rad = Math.Clamp(Config.CornerRadius > 0 ? Config.CornerRadius : 22, 4, 48);
        GlassRoot.CornerRadius = new CornerRadius(rad);
        InnerFolderGlass.CornerRadius = new CornerRadius(Math.Max(4, rad - 4));
        GlassRoot.Background = theme.GetSurfaceBrush(_appConfig.GlassOpacity, scale: 120, min: 24, max: 205);
        GlassRoot.BorderBrush = theme.GetGlassBorderBrush(hovered: false);
        InnerFolderGlass.Background = ThemePalette.BrushFromHex(theme.InnerSurfaceHex);
        InnerFolderGlass.BorderBrush = theme.GetGlassBorderBrush(hovered: false);

        if (IsLoaded)
        {
            Win32Glass.UpdateAcrylicTint(this, (byte)Math.Clamp((int)(_appConfig.GlassOpacity * 175), 32, 215), theme.AcrylicTintRgb);
        }
    }

    private void AnimateHoverState(double scale, double barWidth, int ms)
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var dur = TimeSpan.FromMilliseconds(ms);
        InnerScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(scale, dur) { EasingFunction = ease });
        InnerScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(scale, dur) { EasingFunction = ease });
        AccentGlow.BeginAnimation(FrameworkElement.WidthProperty, new DoubleAnimation(barWidth, dur) { EasingFunction = ease });
    }

    private void StartWatcher()
    {
        try
        {
            Directory.CreateDirectory(Config.FolderPath);
            _watcher = new FileSystemWatcher(Config.FolderPath)
            {
                IncludeSubdirectories = false,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite
            };
            FileSystemEventHandler handler = (_, _) => Dispatcher.BeginInvoke(() =>
            {
                _debounceTimer.Stop();
                _debounceTimer.Start();
            });
            RenamedEventHandler renHandler = (_, _) => Dispatcher.BeginInvoke(() =>
            {
                _debounceTimer.Stop();
                _debounceTimer.Start();
            });
            _watcher.Created += handler;
            _watcher.Deleted += handler;
            _watcher.Changed += handler;
            _watcher.Renamed += renHandler;
            _watcher.EnableRaisingEvents = true;
        }
        catch { }
    }

    public async Task RefreshItemsAsync()
    {
        _loadCts?.Cancel();
        var cts = new CancellationTokenSource();
        _loadCts = cts;

        var items = await Task.Run(() => FolderItemService.GetItems(Config.FolderPath), cts.Token);
        if (cts.IsCancellationRequested) return;

        _items = items;
        CountText.Text = items.Count.ToString();

        var top9 = items.Take(9).ToList();
        var icons = await Task.WhenAll(top9.Select(async item =>
        {
            item.Icon ??= await IconCache.GetIconAsync(item.FullPath);
            return item.Icon;
        }));
        if (cts.IsCancellationRequested) return;

        MiniIconsGrid.Children.Clear();
        for (int i = 0; i < 9; i++)
        {
            if (i < icons.Length && icons[i] != null)
            {
                var img = new Image
                {
                    Source = icons[i],
                    Width = 20,
                    Height = 20,
                    Margin = new Thickness(2),
                    SnapsToDevicePixels = true
                };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                MiniIconsGrid.Children.Add(img);
            }
            else
            {
                MiniIconsGrid.Children.Add(new Border
                {
                    Width = 18,
                    Height = 18,
                    Margin = new Thickness(2),
                    CornerRadius = new CornerRadius(4),
                    Background = new SolidColorBrush(Color.FromArgb(14, 255, 255, 255))
                });
            }
        }
    }

    private void Tile_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _isPointerDown = true;
        _isDragging = false;
        _dragStartScreen = PointToScreen(e.GetPosition(this));
        _startLeft = Left;
        _startTop = Top;
        GlassRoot.CaptureMouse();
        AnimateHoverState(0.95, 52, 70);
    }

    private void Tile_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isPointerDown || e.LeftButton != MouseButtonState.Pressed) return;
        if (_appConfig.LockLayout) return;

        var current = PointToScreen(e.GetPosition(this));
        double dx = current.X - _dragStartScreen.X;
        double dy = current.Y - _dragStartScreen.Y;

        if (!_isDragging && (Math.Abs(dx) > 6 || Math.Abs(dy) > 6))
        {
            _isDragging = true;
        }

        if (_isDragging)
        {
            var source = PresentationSource.FromVisual(this);
            double dpiX = source?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
            double dpiY = source?.CompositionTarget?.TransformToDevice.M22 ?? 1.0;
            Left = _startLeft + (dx / dpiX);
            Top = _startTop + (dy / dpiY);
        }
    }

    private void Tile_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isPointerDown) return;
        _isPointerDown = false;
        GlassRoot.ReleaseMouseCapture();

        if (_isDragging)
        {
            _isDragging = false;
            var work = SystemParameters.WorkArea;
            double targetLeft = _appConfig.SnapToGrid ? Math.Round(Left / 16.0) * 16.0 : Left;
            double targetTop = _appConfig.SnapToGrid ? Math.Round(Top / 16.0) * 16.0 : Top;
            Left = Math.Clamp(targetLeft, work.Left, work.Right - Width);
            Top = Math.Clamp(targetTop, work.Top, work.Bottom - Height);

            Config.Left = Left;
            Config.Top = Top;
            _onSaveConfig();
            AnimateHoverState(IsMouseOver ? 1.06 : 1.0, IsMouseOver ? 66 : 44, 140);
        }
        else
        {
            AnimateHoverState(1.04, 66, 110);
            _onOpenDrawer(this, _items);
        }
    }

    private void Tile_MouseEnter(object sender, MouseEventArgs e)
    {
        var theme = ThemePalette.Get(_appConfig.ThemeId);
        Color accent = ThemePalette.ColorFromHex(Config.AccentHex);
        GlassRoot.BorderBrush = new SolidColorBrush(Color.FromArgb(185, accent.R, accent.G, accent.B));
        InnerFolderGlass.Background = ThemePalette.BrushFromHex(theme.InnerHoverHex);
        if (!_appConfig.LockLayout) ResizeGrip.Opacity = 0.85;
        AnimateHoverState(1.06, 66, 150);
    }

    private void Tile_MouseLeave(object sender, MouseEventArgs e)
    {
        var theme = ThemePalette.Get(_appConfig.ThemeId);
        GlassRoot.BorderBrush = theme.GetGlassBorderBrush(hovered: false);
        InnerFolderGlass.Background = ThemePalette.BrushFromHex(theme.InnerSurfaceHex);
        if (!_isResizing) ResizeGrip.Opacity = 0;
        AnimateHoverState(1.0, 44, 160);
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Move;
            GlassRoot.BorderBrush = AccentGlow.Background;
            AnimateHoverState(1.07, 72, 130);
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }
        e.Handled = true;
    }

    private void Window_DragLeave(object sender, DragEventArgs e)
    {
        var theme = ThemePalette.Get(_appConfig.ThemeId);
        GlassRoot.BorderBrush = ThemePalette.BrushFromHex(theme.BorderHex);
        AnimateHoverState(1.0, 44, 150);
    }

    private async void Window_Drop(object sender, DragEventArgs e)
    {
        var theme = ThemePalette.Get(_appConfig.ThemeId);
        GlassRoot.BorderBrush = ThemePalette.BrushFromHex(theme.BorderHex);
        AnimateHoverState(1.0, 44, 150);
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files)
        {
            foreach (var f in files)
            {
                try { FolderItemService.MoveItemToFolder(f, Config.FolderPath); } catch { }
            }
            await RefreshItemsAsync();
        }
    }

    private void MenuOpenDrawer_Click(object sender, RoutedEventArgs e) => _onOpenDrawer(this, _items);
    private void MenuOpenFolder_Click(object sender, RoutedEventArgs e) => FolderItemService.OpenFolder(Config.FolderPath);
    private void MenuSettings_Click(object sender, RoutedEventArgs e) => _onOpenSettings();
    private void MenuToggleLock_Click(object sender, RoutedEventArgs e) => _onToggleLock();

    private void MenuSetSize_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem mi && mi.Tag is string s)
        {
            var parts = s.Split(',');
            if (parts.Length == 2 && double.TryParse(parts[0], out double w) && double.TryParse(parts[1], out double h))
            {
                Width = Config.Width = w;
                Height = Config.Height = h;
                _onSaveConfig();
            }
        }
    }

    private void MenuSetShape_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem mi && mi.Tag is string s && int.TryParse(s, out int r))
        {
            Config.CornerRadius = r;
            ApplyVisualConfig();
            _onSaveConfig();
        }
    }

    private void ResizeGrip_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_appConfig.LockLayout) return;
        e.Handled = true;
        _isResizing = true;
        _dragStartScreen = PointToScreen(e.GetPosition(this));
        _startWidth = Width;
        _startHeight = Height;
        ResizeGrip.CaptureMouse();
    }

    private void ResizeGrip_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isResizing || e.LeftButton != MouseButtonState.Pressed) return;
        e.Handled = true;
        var current = PointToScreen(e.GetPosition(this));
        var source = PresentationSource.FromVisual(this);
        double dpiX = source?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
        double dpiY = source?.CompositionTarget?.TransformToDevice.M22 ?? 1.0;

        Width = Math.Clamp(_startWidth + ((current.X - _dragStartScreen.X) / dpiX), 96, 360);
        Height = Math.Clamp(_startHeight + ((current.Y - _dragStartScreen.Y) / dpiY), 96, 360);
    }

    private void ResizeGrip_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isResizing) return;
        e.Handled = true;
        _isResizing = false;
        ResizeGrip.ReleaseMouseCapture();
        Config.Width = Math.Round(Width);
        Config.Height = Math.Round(Height);
        if (!IsMouseOver) ResizeGrip.Opacity = 0;
        _onSaveConfig();
    }
}
