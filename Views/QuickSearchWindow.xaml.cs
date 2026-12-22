using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using GlassBox.Interop;
using GlassBox.Models;
using GlassBox.Services;
using Color = System.Windows.Media.Color;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace GlassBox.Views;

public sealed class QuickSearchItem
{
    public string Name { get; init; } = "";
    public string FileName { get; init; } = "";
    public string FullPath { get; init; } = "";
    public string BoxTitle { get; init; } = "";
    public SolidColorBrush BoxBadgeBrush { get; init; } = new(Color.FromRgb(124, 140, 255));
    public BitmapSource? Icon { get; set; }
}

public partial class QuickSearchWindow : Window
{
    private readonly AppConfig _config;
    private readonly List<QuickSearchItem> _allItems = new();
    private bool _isClosing;

    public QuickSearchWindow(AppConfig config)
    {
        InitializeComponent();
        _config = config;

        var theme = ThemePalette.Get(_config.ThemeId);
        Win32Glass.MakeToolWindow(this);
        Win32Glass.EnableAcrylicBlur(this, opacity: 0xDC, tintRgb: theme.AcrylicTintRgb, cornerRadiusDip: 22);
        ApplyTheme(theme);

        var work = SystemParameters.WorkArea;
        Left = work.Left + ((work.Width - Width) / 2.0);
        Top = work.Top + Math.Max(48, work.Height * 0.16);

        Loaded += async (_, _) =>
        {
            PlayOpenAnimation();
            QueryBox.Focus();
            await LoadAllItemsAsync();
        };
    }

    private void ApplyTheme(ThemePalette theme)
    {
        LauncherRoot.Background = theme.GetSurfaceBrush(Math.Max(_config.GlassOpacity, 0.62), scale: 195, min: 110, max: 220);
        LauncherRoot.BorderBrush = theme.GetGlassBorderBrush(hovered: true);
        LauncherRoot.BorderBrush = ThemePalette.BrushFromHex(theme.BorderHex);
        InputBorder.Background = ThemePalette.BrushFromHex(theme.InnerSurfaceHex);
        InputBorder.BorderBrush = ThemePalette.BrushFromHex(theme.BorderHex);
        QueryBox.Foreground = ThemePalette.BrushFromHex(theme.PrimaryTextHex);
        QueryBox.CaretBrush = ThemePalette.BrushFromHex(theme.PrimaryTextHex);
        PlaceholderText.Foreground = ThemePalette.BrushFromHex(theme.MutedTextHex);
        HintText.Foreground = ThemePalette.BrushFromHex(theme.MutedTextHex);
        StatusText.Foreground = ThemePalette.BrushFromHex(theme.MutedTextHex);
        TextElement.SetForeground(ResultsList, ThemePalette.BrushFromHex(theme.PrimaryTextHex));
    }

    private void PlayOpenAnimation()
    {
        var dur = TimeSpan.FromMilliseconds(160);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        LauncherRoot.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, dur) { EasingFunction = ease });
        LauncherScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.95, 1.0, dur) { EasingFunction = ease });
        LauncherScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.95, 1.0, dur) { EasingFunction = ease });
        LauncherSlide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-10, 0, dur) { EasingFunction = ease });
    }

    private async Task LoadAllItemsAsync()
    {
        var loaded = await Task.Run(() =>
        {
            var list = new List<QuickSearchItem>();
            foreach (var box in _config.Boxes)
            {
                Color c = ThemePalette.ColorFromHex(box.AccentHex);
                var badgeBrush = new SolidColorBrush(Color.FromArgb(215, c.R, c.G, c.B));
                badgeBrush.Freeze();

                foreach (var item in FolderItemService.GetItems(box.FolderPath))
                {
                    list.Add(new QuickSearchItem
                    {
                        Name = item.Name,
                        FileName = item.FileName,
                        FullPath = item.FullPath,
                        BoxTitle = box.Title,
                        BoxBadgeBrush = badgeBrush
                    });
                }
            }
            return list;
        });

        _allItems.Clear();
        _allItems.AddRange(loaded);
        ApplyFilter();

        foreach (var entry in _allItems)
        {
            if (_isClosing) return;
            entry.Icon = await IconCache.GetIconAsync(entry.FullPath);
        }
        ResultsList.Items.Refresh();
    }

    private void ApplyFilter()
    {
        string q = QueryBox.Text.Trim();
        PlaceholderText.Visibility = string.IsNullOrEmpty(QueryBox.Text) ? Visibility.Visible : Visibility.Collapsed;

        var filtered = string.IsNullOrEmpty(q)
            ? _allItems.Take(30).ToList()
            : _allItems
                .Where(i => i.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                            i.BoxTitle.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                            i.FileName.Contains(q, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(i => i.Name.StartsWith(q, StringComparison.OrdinalIgnoreCase))
                .ThenBy(i => i.Name)
                .Take(30)
                .ToList();

        ResultsList.ItemsSource = filtered;
        if (filtered.Count > 0)
        {
            ResultsList.SelectedIndex = 0;
        }
        StatusText.Text = string.IsNullOrEmpty(q)
            ? $"{_allItems.Count} items across {_config.Boxes.Count} categories"
            : $"{filtered.Count} matching {(filtered.Count == 1 ? "item" : "items")}";
    }

    private void LaunchSelected()
    {
        if (ResultsList.SelectedItem is not QuickSearchItem item) return;
        try
        {
            FolderItemService.Launch(item.FullPath);
            SafeClose();
        }
        catch { }
    }

    private void QueryBox_TextChanged(object sender, TextChangedEventArgs e) => ApplyFilter();

    private void ResultsList_MouseDoubleClick(object sender, MouseButtonEventArgs e) => LaunchSelected();

    private void ResultsList_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_config.SingleClickLaunch) LaunchSelected();
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            SafeClose();
            return;
        }
        if (e.Key == Key.Enter)
        {
            LaunchSelected();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Down && ResultsList.Items.Count > 0)
        {
            ResultsList.SelectedIndex = Math.Min(ResultsList.Items.Count - 1, ResultsList.SelectedIndex + 1);
            ResultsList.ScrollIntoView(ResultsList.SelectedItem);
            e.Handled = true;
        }
        else if (e.Key == Key.Up && ResultsList.Items.Count > 0)
        {
            ResultsList.SelectedIndex = Math.Max(0, ResultsList.SelectedIndex - 1);
            ResultsList.ScrollIntoView(ResultsList.SelectedItem);
            e.Handled = true;
        }
    }

    private void Window_Deactivated(object sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (!_isClosing && !IsActive) SafeClose();
        });
    }

    public void SafeClose()
    {
        if (_isClosing) return;
        _isClosing = true;
        var dur = TimeSpan.FromMilliseconds(100);
        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
        var fade = new DoubleAnimation(0, dur) { EasingFunction = ease };
        fade.Completed += (_, _) => Close();
        LauncherRoot.BeginAnimation(OpacityProperty, fade);
        LauncherScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.96, dur) { EasingFunction = ease });
        LauncherScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.96, dur) { EasingFunction = ease });
    }
}
