using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GlassBox.Interop;
using GlassBox.Models;
using GlassBox.Services;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;
using Cursors = System.Windows.Input.Cursors;
using Orientation = System.Windows.Controls.Orientation;

namespace GlassBox.Views;

public partial class SettingsWindow : Window
{
    private readonly AppConfig _config;
    private readonly Action _onApplyConfig;
    private readonly Action _onRebuildBoxes;
    private bool _initializing = true;

    private static readonly string[] Swatches =
    {
        "#7C8CFF", "#EC4899", "#F59E0B", "#06B6D4", "#10B981", "#A855F7"
    };

    public SettingsWindow(AppConfig config, Action onApplyConfig, Action onRebuildBoxes)
    {
        InitializeComponent();

        _config = config;
        _onApplyConfig = onApplyConfig;
        _onRebuildBoxes = onRebuildBoxes;

        var theme = ThemePalette.Get(_config.ThemeId);
        Win32Glass.EnableAcrylicBlur(this, opacity: 0xDC, tintRgb: theme.AcrylicTintRgb, cornerRadiusDip: 22);

        ChkStartup.IsChecked = _config.StartWithWindows;
        ChkLock.IsChecked = _config.LockLayout;
        ChkSingleClick.IsChecked = _config.SingleClickLaunch;
        ChkAutoClose.IsChecked = _config.AutoCloseDrawerOnLaunch;
        Chk24Hour.IsChecked = _config.Use24HourClock;
        ChkSnapToGrid.IsChecked = _config.SnapToGrid;
        ChkQuickSearch.IsChecked = _config.EnableQuickSearch;
        ChkAlwaysOnTop.IsChecked = _config.EnableAlwaysOnTop;
        ChkPinBorder.IsChecked = _config.ShowPinBorder;
        ChkShowClock.IsChecked = _config.ShowClock;
        ChkShowCalendar.IsChecked = _config.ShowCalendar;

        OpacitySlider.Value = _config.GlassOpacity;
        OpacityLabel.Text = $"Glass Opacity: {(int)Math.Round(_config.GlassOpacity * 100)}%";

        ApplyWindowTheme(theme);
        BuildThemeCards();
        BuildSwatches();
        RebuildBoxesList();
        RefreshPerformanceStats();

        _initializing = false;
    }

    private void ApplyWindowTheme(ThemePalette theme)
    {
        if (theme.IsLight)
        {
            SettingsRoot.Background = new SolidColorBrush(Color.FromArgb(236, 20, 23, 36));
            SettingsRoot.BorderBrush = new SolidColorBrush(Color.FromArgb(90, 255, 255, 255));
            if (IsLoaded) Win32Glass.UpdateAcrylicTint(this, 0xDC, 0x141724);
        }
        else
        {
            SettingsRoot.Background = theme.GetSurfaceBrush(0.72, scale: 205, min: 135, max: 225);
        SettingsRoot.BorderBrush = theme.GetGlassBorderBrush(hovered: true);
            SettingsRoot.BorderBrush = ThemePalette.BrushFromHex(theme.BorderHex);
            if (IsLoaded) Win32Glass.UpdateAcrylicTint(this, 0xDC, theme.AcrylicTintRgb);
        }
    }

    private void BuildThemeCards()
    {
        ThemeCardsPanel.Children.Clear();
        foreach (var theme in ThemePalette.All)
        {
            bool selected = string.Equals(_config.ThemeId, theme.Id, StringComparison.OrdinalIgnoreCase);
            Color accent = ThemePalette.ColorFromHex(theme.DefaultAccentHex);
            var surface = Color.FromArgb(220, theme.SurfaceR, theme.SurfaceG, theme.SurfaceB);

            var content = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            content.Children.Add(new Border
            {
                Width = 14,
                Height = 14,
                CornerRadius = new CornerRadius(7),
                Background = new SolidColorBrush(accent),
                BorderBrush = Brushes.White,
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 8, 0)
            });
            content.Children.Add(new TextBlock
            {
                Text = theme.Name,
                Foreground = ThemePalette.BrushFromHex(theme.PrimaryTextHex),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            });

            var card = new Button
            {
                Content = content,
                Padding = new Thickness(12, 8, 12, 8),
                Margin = new Thickness(0, 0, 8, 8),
                Background = new SolidColorBrush(surface),
                BorderBrush = selected ? new SolidColorBrush(accent) : ThemePalette.BrushFromHex(theme.BorderHex),
                BorderThickness = new Thickness(selected ? 2 : 1),
                Cursor = Cursors.Hand
            };

            var captured = theme;
            card.Click += (_, _) =>
            {
                _config.ThemeId = captured.Id;
                _config.AccentHex = captured.DefaultAccentHex;
                ConfigStore.Save(_config);
                ApplyWindowTheme(captured);
                BuildThemeCards();
                BuildSwatches();
                _onApplyConfig();
            };
            ThemeCardsPanel.Children.Add(card);
        }
    }

    private void BuildSwatches()
    {
        SwatchesPanel.Children.Clear();
        foreach (var hex in Swatches)
        {
            var color = (Color)ColorConverter.ConvertFromString(hex);
            bool selected = string.Equals(_config.AccentHex, hex, StringComparison.OrdinalIgnoreCase);

            var btn = new Button
            {
                Width = 30,
                Height = 30,
                Margin = new Thickness(0, 0, 10, 0),
                Background = new SolidColorBrush(color),
                BorderBrush = selected ? Brushes.White : Brushes.Transparent,
                BorderThickness = new Thickness(selected ? 2.5 : 0),
                Cursor = Cursors.Hand
            };
            btn.Click += (_, _) =>
            {
                _config.AccentHex = hex;
                ConfigStore.Save(_config);
                BuildSwatches();
                _onApplyConfig();
            };
            SwatchesPanel.Children.Add(btn);
        }
    }

    private void RebuildBoxesList()
    {
        BoxesListPanel.Children.Clear();
        foreach (var box in _config.Boxes.ToArray())
        {
            var row = new Border
            {
                CornerRadius = new CornerRadius(12),
                Background = new SolidColorBrush(Color.FromArgb(26, 255, 255, 255)),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 0, 0, 8)
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var info = new StackPanel();
            info.Children.Add(new TextBlock
            {
                Text = box.Title,
                Foreground = new SolidColorBrush(Color.FromRgb(248, 250, 252)),
                FontSize = 13,
                FontWeight = FontWeights.SemiBold
            });
            info.Children.Add(new TextBlock
            {
                Text = box.FolderPath,
                Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                FontSize = 11,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            grid.Children.Add(info);

            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            var renameBtn = new Button
            {
                Content = "Rename",
                Style = (Style)FindResource("ActionBtn"),
                Padding = new Thickness(10, 5, 10, 5),
                Margin = new Thickness(6, 0, 0, 0)
            };
            renameBtn.Click += (_, _) =>
            {
                string input = Microsoft.VisualBasic.Interaction.InputBox("Enter new box name:", "Rename Box", box.Title);
                if (!string.IsNullOrWhiteSpace(input))
                {
                    box.Title = input.Trim();
                    ConfigStore.Save(_config);
                    RebuildBoxesList();
                    _onApplyConfig();
                }
            };

            var delBtn = new Button
            {
                Content = "Remove",
                Style = (Style)FindResource("ActionBtn"),
                Padding = new Thickness(10, 5, 10, 5),
                Margin = new Thickness(6, 0, 0, 0)
            };
            delBtn.Click += (_, _) =>
            {
                _config.Boxes.Remove(box);
                ConfigStore.Save(_config);
                RebuildBoxesList();
                _onRebuildBoxes();
            };

            actions.Children.Add(renameBtn);
            actions.Children.Add(delBtn);
            Grid.SetColumn(actions, 1);
            grid.Children.Add(actions);

            row.Child = grid;
            BoxesListPanel.Children.Add(row);
        }
    }

    private void RefreshPerformanceStats()
    {
        using var proc = Process.GetCurrentProcess();
        double mb = proc.WorkingSet64 / (1024.0 * 1024.0);
        RamText.Text = $"Current RAM Usage: {mb:F1} MB";
        CacheText.Text = $"Cached Shell Icons: {IconCache.Count}";
    }

    private void Tab_Checked(object sender, RoutedEventArgs e)
    {
        if (PanelGeneral == null) return;
        PanelGeneral.Visibility = TabGeneral.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PanelAppearance.Visibility = TabAppearance.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PanelBoxes.Visibility = TabBoxes.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PanelPerformance.Visibility = TabPerformance.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

        if (TabPerformance.IsChecked == true) RefreshPerformanceStats();
    }

    private void SettingChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;

        bool startup = ChkStartup.IsChecked == true;
        if (_config.StartWithWindows != startup)
        {
            _config.StartWithWindows = startup;
            StartupService.SetStartup(startup);
        }

        _config.LockLayout = ChkLock.IsChecked == true;
        _config.SingleClickLaunch = ChkSingleClick.IsChecked == true;
        _config.AutoCloseDrawerOnLaunch = ChkAutoClose.IsChecked == true;
        _config.Use24HourClock = Chk24Hour.IsChecked == true;
        _config.SnapToGrid = ChkSnapToGrid.IsChecked == true;
        _config.EnableQuickSearch = ChkQuickSearch.IsChecked == true;
        _config.EnableAlwaysOnTop = ChkAlwaysOnTop.IsChecked == true;
        _config.ShowPinBorder = ChkPinBorder.IsChecked == true;
        _config.ShowClock = ChkShowClock.IsChecked == true;
        _config.ShowCalendar = ChkShowCalendar.IsChecked == true;

        ConfigStore.Save(_config);
        _onApplyConfig();
    }

    private void OpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_initializing) return;
        _config.GlassOpacity = Math.Round(e.NewValue, 2);
        OpacityLabel.Text = $"Glass Opacity: {(int)Math.Round(_config.GlassOpacity * 100)}%";
        ConfigStore.Save(_config);
        _onApplyConfig();
    }

    private void AddBox_Click(object sender, RoutedEventArgs e)
    {
        string? folder = FolderPicker.PickFolder("Pick a folder for the new GlassBox category");
        if (string.IsNullOrWhiteSpace(folder)) return;

        string defaultTitle = System.IO.Path.GetFileName(folder.TrimEnd('\\'));
        if (string.IsNullOrWhiteSpace(defaultTitle)) defaultTitle = "New Box";
        string title = Microsoft.VisualBasic.Interaction.InputBox("Box display name:", "New Category Box", defaultTitle);
        if (string.IsNullOrWhiteSpace(title)) return;

        var work = SystemParameters.WorkArea;
        _config.Boxes.Add(new BoxConfig
        {
            Title = title.Trim(),
            FolderPath = folder,
            AccentHex = Swatches[_config.Boxes.Count % Swatches.Length],
            Left = work.Left + 340,
            Top = work.Top + 40 + ((_config.Boxes.Count % 3) * 170)
        });

        ConfigStore.Save(_config);
        RebuildBoxesList();
        _onRebuildBoxes();
    }

    private void TrimMemory_Click(object sender, RoutedEventArgs e)
    {
        IconCache.Clear();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        RefreshPerformanceStats();
    }

    private void OpenConfig_Click(object sender, RoutedEventArgs e)
    {
        FolderItemService.OpenFolder(ConfigStore.AppDataDir);
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
