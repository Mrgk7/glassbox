using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using GlassBox.Interop;
using GlassBox.Models;
using GlassBox.Services;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;
using DataFormats = System.Windows.DataFormats;
using DragDropEffects = System.Windows.DragDropEffects;
using DragEventArgs = System.Windows.DragEventArgs;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MessageBox = System.Windows.MessageBox;

namespace GlassBox.Views;

public partial class AppDrawerWindow : Window
{
    private readonly BoxConfig _box;
    private readonly AppConfig _appConfig;
    private readonly Action _onRefreshBoxes;
    private List<DesktopItem> _allItems;
    private bool _isClosing;
    private DateTime _lastClickTime = DateTime.MinValue;
    private DesktopItem? _lastClickItem;

    public AppDrawerWindow(
        BoxConfig box,
        List<DesktopItem> items,
        AppConfig appConfig,
        Window anchorTile,
        Action onRefreshBoxes)
    {
        InitializeComponent();

        _box = box;
        _allItems = items;
        _appConfig = appConfig;
        _onRefreshBoxes = onRefreshBoxes;

        var theme = ThemePalette.Get(_appConfig.ThemeId);
        Win32Glass.MakeToolWindow(this);
        Win32Glass.EnableAcrylicBlur(this, opacity: 0xD4, tintRgb: theme.AcrylicTintRgb, cornerRadiusDip: 24);

        HeaderTitle.Text = box.Title;
        HeaderCount.Text = items.Count.ToString();
        ApplyTheme(theme);

        AccentDot.Fill = ThemePalette.BrushFromHex(box.AccentHex);

        PositionNearTile(anchorTile);
        ApplyFilter();

        Loaded += async (_, _) =>
        {
            PlayOpenAnimation();
            SearchBox.Focus();
            await EnsureIconsLoadedAsync();
        };
    }

    private void ApplyTheme(ThemePalette theme)
    {
        DrawerRoot.Background = theme.GetSurfaceBrush(Math.Max(_appConfig.GlassOpacity, 0.56), scale: 185, min: 95, max: 215);
        DrawerRoot.BorderBrush = theme.GetGlassBorderBrush(hovered: true);
        DrawerRoot.BorderBrush = ThemePalette.BrushFromHex(theme.BorderHex);
        System.Windows.Documents.TextElement.SetForeground(AppsItemsControl, ThemePalette.BrushFromHex(theme.PrimaryTextHex));
        HeaderTitle.Foreground = ThemePalette.BrushFromHex(theme.PrimaryTextHex);
        HeaderCount.Foreground = ThemePalette.BrushFromHex(theme.SecondaryTextHex);
        HeaderCountBadge.Background = ThemePalette.BrushFromHex(theme.InnerSurfaceHex);
        SearchBarBorder.Background = ThemePalette.BrushFromHex(theme.InnerSurfaceHex);
        SearchBarBorder.BorderBrush = ThemePalette.BrushFromHex(theme.BorderHex);
        SearchBox.Foreground = ThemePalette.BrushFromHex(theme.PrimaryTextHex);
        SearchBox.CaretBrush = ThemePalette.BrushFromHex(theme.PrimaryTextHex);
        SearchPlaceholder.Foreground = ThemePalette.BrushFromHex(theme.MutedTextHex);
    }

    private void PlayOpenAnimation()
    {
        var dur = TimeSpan.FromMilliseconds(180);
        var cubic = new CubicEase { EasingMode = EasingMode.EaseOut };
        var spring = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.18 };

        DrawerRoot.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, dur) { EasingFunction = cubic });
        DrawerScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.94, 1.0, dur) { EasingFunction = spring });
        DrawerScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.94, 1.0, dur) { EasingFunction = spring });
        DrawerSlide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, dur) { EasingFunction = cubic });
    }

    private void PositionNearTile(Window tile)
    {
        var work = SystemParameters.WorkArea;
        double left = tile.Left + tile.Width + 14;
        if (left + Width > work.Right - 12)
        {
            left = tile.Left - Width - 14;
        }
        left = Math.Clamp(left, work.Left + 12, work.Right - Width - 12);

        double top = Math.Clamp(tile.Top, work.Top + 12, work.Bottom - Height - 12);
        Left = left;
        Top = top;
    }

    private async Task EnsureIconsLoadedAsync()
    {
        bool anyUpdated = false;
        foreach (var item in _allItems)
        {
            if (item.Icon == null)
            {
                item.Icon = await IconCache.GetIconAsync(item.FullPath);
                anyUpdated = true;
            }
        }
        if (anyUpdated)
        {
            ApplyFilter();
        }
    }

    private void ApplyFilter()
    {
        string q = SearchBox.Text.Trim();
        SearchPlaceholder.Visibility = string.IsNullOrEmpty(SearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;

        var filtered = string.IsNullOrEmpty(q)
            ? _allItems
            : _allItems.Where(i => i.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                                   i.FileName.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();

        AppsItemsControl.ItemsSource = null;
        AppsItemsControl.ItemsSource = filtered;
        HeaderCount.Text = filtered.Count.ToString();
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => ApplyFilter();

    private void LaunchItem(DesktopItem item)
    {
        try
        {
            FolderItemService.Launch(item.FullPath);
            if (_appConfig.AutoCloseDrawerOnLaunch)
            {
                SafeClose();
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not open {item.Name}:\n{ex.Message}", "GlassBox", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void AppTile_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.DataContext is not DesktopItem item) return;

        if (_appConfig.SingleClickLaunch)
        {
            LaunchItem(item);
        }
        else
        {
            var now = DateTime.UtcNow;
            if (_lastClickItem == item && (now - _lastClickTime).TotalMilliseconds < 450)
            {
                LaunchItem(item);
                _lastClickItem = null;
            }
            else
            {
                _lastClickItem = item;
                _lastClickTime = now;
            }
        }
    }

    private void AppTile_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.DataContext is not DesktopItem item) return;

        var menu = new ContextMenu();

        var openItem = new MenuItem { Header = "Open" };
        openItem.Click += (_, _) => LaunchItem(item);
        menu.Items.Add(openItem);

        var locateItem = new MenuItem { Header = "Open File Location" };
        locateItem.Click += (_, _) => FolderItemService.OpenInExplorerAndSelect(item.FullPath);
        menu.Items.Add(locateItem);

        var moveMenu = new MenuItem { Header = "Move to Category..." };
        foreach (var targetBox in _appConfig.Boxes.Where(b => b.Id != _box.Id))
        {
            var sub = new MenuItem { Header = targetBox.Title };
            sub.Click += async (_, _) =>
            {
                try
                {
                    FolderItemService.MoveItemToFolder(item.FullPath, targetBox.FolderPath);
                    await ReloadCurrentFolderAsync();
                    _onRefreshBoxes();
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Move failed: {ex.Message}", "GlassBox", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            };
            moveMenu.Items.Add(sub);
        }
        if (moveMenu.Items.Count > 0)
        {
            menu.Items.Add(moveMenu);
        }

        menu.Items.Add(new Separator());

        var deleteItem = new MenuItem { Header = "Move to Recycle Bin" };
        deleteItem.Click += async (_, _) =>
        {
            try
            {
                FolderItemService.MoveToRecycleBin(item.FullPath);
                await ReloadCurrentFolderAsync();
                _onRefreshBoxes();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Delete failed: {ex.Message}", "GlassBox", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        };
        menu.Items.Add(deleteItem);

        menu.IsOpen = true;
    }

    private async Task ReloadCurrentFolderAsync()
    {
        _allItems = await Task.Run(() => FolderItemService.GetItems(_box.FolderPath));
        await EnsureIconsLoadedAsync();
        ApplyFilter();
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    private async void Window_Drop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files)
        {
            foreach (var f in files)
            {
                try { FolderItemService.MoveItemToFolder(f, _box.FolderPath); } catch { }
            }
            await ReloadCurrentFolderAsync();
            _onRefreshBoxes();
        }
    }

    private void OpenFolderBtn_Click(object sender, RoutedEventArgs e) => FolderItemService.OpenFolder(_box.FolderPath);
    private void CloseBtn_Click(object sender, RoutedEventArgs e) => SafeClose();

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            SafeClose();
            return;
        }
        if (e.Key == Key.Enter && AppsItemsControl.ItemsSource is IEnumerable<DesktopItem> items)
        {
            var first = items.FirstOrDefault();
            if (first != null)
            {
                LaunchItem(first);
            }
        }
    }

    private void Window_Deactivated(object sender, EventArgs e)
    {
        // Keep open briefly if a context menu is active; close when focus truly leaves
        Dispatcher.BeginInvoke(() =>
        {
            if (!_isClosing && !IsActive && ContextMenuService.GetContextMenu(this) == null)
            {
                SafeClose();
            }
        });
    }

    public void SafeClose()
    {
        if (_isClosing) return;
        _isClosing = true;
        var dur = TimeSpan.FromMilliseconds(110);
        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
        var fade = new DoubleAnimation(0, dur) { EasingFunction = ease };
        fade.Completed += (_, _) => Close();
        DrawerRoot.BeginAnimation(OpacityProperty, fade);
        DrawerScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.96, dur) { EasingFunction = ease });
        DrawerScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.96, dur) { EasingFunction = ease });
    }
}
