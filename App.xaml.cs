using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows;
using GlassBox.Models;
using GlassBox.Services;
using GlassBox.Views;
using Application = System.Windows.Application;

namespace GlassBox;

public partial class App : Application
{
    private Mutex? _singleInstanceMutex;
    private AppConfig _config = null!;
    private TrayService? _tray;
    private AlwaysOnTopService? _alwaysOnTop;

    private readonly List<FolderTileWindow> _tiles = new();
    private ClockWidgetWindow? _clockWindow;
    private CalendarWidgetWindow? _calendarWindow;
    private AppDrawerWindow? _activeDrawer;
    private QuickSearchWindow? _quickSearchWindow;
    private SettingsWindow? _settingsWindow;
    private bool _widgetsVisible = true;

    private static void LogCrash(string source, Exception? ex)
    {
        try
        {
            string logDir = Path.Combine(AppContext.BaseDirectory, "Data");
            Directory.CreateDirectory(logDir);
            string line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{source}] {ex?.GetType().Name}: {ex?.Message}{Environment.NewLine}{ex?.StackTrace}{Environment.NewLine}{Environment.NewLine}";
            File.AppendAllText(Path.Combine(logDir, "crash.log"), line);
        }
        catch { }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += (_, args) =>
        {
            LogCrash("Dispatcher", args.Exception);
            args.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            LogCrash("AppDomain", args.ExceptionObject as Exception);
        };

        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(true, @"Global\GlassBox_SingleInstance", out bool createdNew);
        if (!createdNew)
        {
            Shutdown();
            return;
        }

        _config = ConfigStore.LoadOrCreateDefault(out bool isFirstRun);
        if (isFirstRun || _config.StartWithWindows)
        {
            StartupService.SetStartup(_config.StartWithWindows);
        }

        _alwaysOnTop = new AlwaysOnTopService(_config, Dispatcher);

        _tray = new TrayService(
            onQuickSearch: () => Dispatcher.Invoke(ToggleQuickSearch),
            onOpenSettings: () => Dispatcher.Invoke(OpenSettings),
            onAddBox: () => Dispatcher.Invoke(AddBoxQuick),
            onToggleLock: () => Dispatcher.Invoke(ToggleLock),
            onToggleVisibility: () => Dispatcher.Invoke(ToggleVisibility),
            onResetPositions: () => Dispatcher.Invoke(ResetPositions),
            onUnpinAll: () => Dispatcher.Invoke(() => _alwaysOnTop?.UnpinAll()),
            onQuit: () => Dispatcher.Invoke(Shutdown));

        _alwaysOnTop.PinnedWindowsChanged += RefreshPinnedTrayMenu;
        _alwaysOnTop.QuickSearchRequested += () => Dispatcher.Invoke(ToggleQuickSearch);
        RefreshPinnedTrayMenu();
        _tray.UpdateStates(_config.LockLayout, _widgetsVisible);

        RebuildAllWindows();
    }

    private void RebuildAllWindows()
    {
        foreach (var tile in _tiles) tile.Close();
        _tiles.Clear();

        foreach (var box in _config.Boxes)
        {
            var tile = new FolderTileWindow(
                box,
                _config,
                onOpenDrawer: OpenDrawerForTile,
                onSaveConfig: () => ConfigStore.Save(_config),
                onOpenSettings: OpenSettings,
                onToggleLock: ToggleLock);
            tile.Show();
            _tiles.Add(tile);
        }

        SyncWidgets();
    }

    private void SyncWidgets()
    {
        if (_config.ShowClock && _widgetsVisible)
        {
            if (_clockWindow == null)
            {
                _clockWindow = new ClockWidgetWindow(
                    _config,
                    onSaveConfig: () => ConfigStore.Save(_config),
                    onOpenSettings: OpenSettings,
                    onToggleLock: ToggleLock);
            }
            _clockWindow.ApplyVisualConfig();
            if (!_clockWindow.IsVisible) _clockWindow.Show();
        }
        else if (_clockWindow != null)
        {
            _clockWindow.Close();
            _clockWindow = null;
        }

        if (_config.ShowCalendar && _widgetsVisible)
        {
            if (_calendarWindow == null)
            {
                _calendarWindow = new CalendarWidgetWindow(
                    _config,
                    onSaveConfig: () => ConfigStore.Save(_config),
                    onOpenSettings: OpenSettings,
                    onToggleLock: ToggleLock,
                    onNotify: (title, msg) => _tray?.ShowNotification(title, msg));
            }
            _calendarWindow.ApplyVisualConfig();
            if (!_calendarWindow.IsVisible) _calendarWindow.Show();
        }
        else if (_calendarWindow != null)
        {
            _calendarWindow.Close();
            _calendarWindow = null;
        }
    }

    private void OpenDrawerForTile(FolderTileWindow tile, List<DesktopItem> items)
    {
        _activeDrawer?.SafeClose();
        var drawer = new AppDrawerWindow(
            tile.Config,
            items,
            _config,
            tile,
            onRefreshBoxes: () =>
            {
                foreach (var t in _tiles) _ = t.RefreshItemsAsync();
            });
        _activeDrawer = drawer;
        // Only clear the field if this drawer is still the active one; an older
        // drawer closing late must not null out the newer one.
        drawer.Closed += (_, _) => { if (ReferenceEquals(_activeDrawer, drawer)) _activeDrawer = null; };
        drawer.Show();
        drawer.Activate();
    }

    private void ToggleQuickSearch()
    {
        if (_quickSearchWindow != null)
        {
            _quickSearchWindow.SafeClose();
            return;
        }

        _quickSearchWindow = new QuickSearchWindow(_config);
        _quickSearchWindow.Closed += (_, _) => _quickSearchWindow = null;
        _quickSearchWindow.Show();
        _quickSearchWindow.Activate();
    }

    private void OpenSettings()
    {
        if (_settingsWindow != null)
        {
            _settingsWindow.Activate();
            return;
        }

        _settingsWindow = new SettingsWindow(
            _config,
            onApplyConfig: ApplyConfigChanges,
            onRebuildBoxes: RebuildAllWindows);
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    private void AddBoxQuick()
    {
        string? folder = FolderPicker.PickFolder("Pick a folder for the new GlassBox category");
        if (string.IsNullOrWhiteSpace(folder)) return;

        string defaultTitle = Path.GetFileName(folder.TrimEnd('\\'));
        if (string.IsNullOrWhiteSpace(defaultTitle)) defaultTitle = "New Box";
        string title = Microsoft.VisualBasic.Interaction.InputBox("Box display name:", "New Category Box", defaultTitle);
        if (string.IsNullOrWhiteSpace(title)) return;

        var work = SystemParameters.WorkArea;
        _config.Boxes.Add(new BoxConfig
        {
            Title = title.Trim(),
            FolderPath = folder,
            AccentHex = _config.AccentHex,
            Left = work.Left + 340,
            Top = work.Top + 40 + ((_config.Boxes.Count % 3) * 170)
        });
        ConfigStore.Save(_config);
        RebuildAllWindows();
    }

    private void RefreshPinnedTrayMenu()
    {
        if (_tray == null || _alwaysOnTop == null) return;
        _tray.UpdatePinnedWindows(
            _alwaysOnTop.GetPinnedWindows(),
            hwnd => Dispatcher.Invoke(() => _alwaysOnTop.UnpinWindow(hwnd)));
    }

    private void ApplyConfigChanges()
    {
        foreach (var tile in _tiles) tile.ApplyVisualConfig();
        SyncWidgets();
        _alwaysOnTop?.ApplyConfig(_config);
        _tray?.UpdateStates(_config.LockLayout, _widgetsVisible);
    }

    private void ToggleLock()
    {
        _config.LockLayout = !_config.LockLayout;
        ConfigStore.Save(_config);
        ApplyConfigChanges();
    }

    private void ToggleVisibility()
    {
        _widgetsVisible = !_widgetsVisible;
        foreach (var tile in _tiles)
        {
            if (_widgetsVisible) tile.Show();
            else tile.Hide();
        }
        SyncWidgets();
        _tray?.UpdateStates(_config.LockLayout, _widgetsVisible);
    }

    private void ResetPositions()
    {
        var def = ConfigStore.CreateDefaultConfig();
        _config.ClockPos = def.ClockPos;
        _config.CalendarPos = def.CalendarPos;

        var work = SystemParameters.WorkArea;
        for (int i = 0; i < _config.Boxes.Count; i++)
        {
            int col = i / 4;
            int row = i % 4;
            _config.Boxes[i].Left = work.Left + 28 + (col * 156);
            _config.Boxes[i].Top = work.Top + 28 + (row * 172);
        }

        ConfigStore.Save(_config);
        _clockWindow?.Close();
        _clockWindow = null;
        _calendarWindow?.Close();
        _calendarWindow = null;
        RebuildAllWindows();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _alwaysOnTop?.Dispose();
        _tray?.Dispose();
        _singleInstanceMutex?.ReleaseMutex();
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }
}
