using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using System.Windows.Threading;
using GlassBox.Models;
using GlassBox.Views;

namespace GlassBox.Services;

public sealed class AlwaysOnTopService : IDisposable
{
    private const int WM_HOTKEY = 0x0312;
    private const int HOTKEY_TOGGLE_ID = 1;
    private const int HOTKEY_UNPIN_ALL_ID = 2;
    private const int HOTKEY_QUICK_SEARCH_ID = 3;

    private const uint MOD_ALT = 0x0001;
    private const uint MOD_CONTROL = 0x0002;
    private const uint MOD_SHIFT = 0x0004;
    private const uint MOD_NOREPEAT = 0x4000;
    private const uint VK_T = 0x54;
    private const uint VK_SPACE = 0x20;

    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TOPMOST = 0x00000008L;

    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private static readonly IntPtr HWND_NOTOPMOST = new(-2);
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOACTIVATE = 0x0010;

    private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;

    private static readonly HashSet<string> BlockedClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman",
        "WorkerW",
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd",
        "Windows.UI.Core.CoreWindow"
    };

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessageW(string lpString);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextW(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern int GetWindowTextLengthW(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassNameW(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out RECT pvAttribute, int cbAttribute);

    private sealed class MessageSinkWindow : NativeWindow
    {
        private readonly AlwaysOnTopService _owner;
        private readonly int _syncMsg;

        public MessageSinkWindow(AlwaysOnTopService owner, uint syncMsg)
        {
            _owner = owner;
            _syncMsg = unchecked((int)syncMsg);
            CreateHandle(new CreateParams());
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_HOTKEY)
            {
                int id = m.WParam.ToInt32();
                if (id == HOTKEY_TOGGLE_ID)
                {
                    _owner.DispatchToggleActive();
                    return;
                }
                if (id == HOTKEY_UNPIN_ALL_ID)
                {
                    _owner.DispatchUnpinAll();
                    return;
                }
                if (id == HOTKEY_QUICK_SEARCH_ID)
                {
                    _owner.DispatchQuickSearch();
                    return;
                }
            }
            else if (_syncMsg != 0 && m.Msg == _syncMsg)
            {
                IntPtr targetHwnd = m.WParam;
                int state = m.LParam.ToInt32();
                _owner.DispatchExternalSync(targetHwnd, state);
                return;
            }

            base.WndProc(ref m);
        }
    }

    private readonly Dispatcher _dispatcher;
    private readonly uint _syncMessageId;
    private readonly MessageSinkWindow _sink;
    private readonly DispatcherTimer _trackTimer;
    private readonly Dictionary<IntPtr, PinBorderOverlay?> _pinned = new();
    private readonly int _currentPid = Process.GetCurrentProcess().Id;

    private AppConfig _config;
    private bool _hotkeysRegistered;
    private bool _quickSearchRegistered;
    private bool _disposed;

    public event Action? PinnedWindowsChanged;
    public event Action? QuickSearchRequested;

    public AlwaysOnTopService(AppConfig config, Dispatcher dispatcher)
    {
        _config = config;
        _dispatcher = dispatcher;
        _syncMessageId = RegisterWindowMessageW("GlassBox_PinSync");
        _sink = new MessageSinkWindow(this, _syncMessageId);

        _trackTimer = new DispatcherTimer(DispatcherPriority.Render, _dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(80)
        };
        _trackTimer.Tick += TrackTimer_Tick;

        ApplyConfig(config);
    }

    public void ApplyConfig(AppConfig config)
    {
        _config = config;
        if (_disposed) return;

        if (config.EnableAlwaysOnTop && !_hotkeysRegistered)
        {
            bool ok1 = RegisterHotKey(_sink.Handle, HOTKEY_TOGGLE_ID, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, VK_T);
            bool ok2 = RegisterHotKey(_sink.Handle, HOTKEY_UNPIN_ALL_ID, MOD_CONTROL | MOD_ALT | MOD_SHIFT | MOD_NOREPEAT, VK_T);
            _hotkeysRegistered = ok1 || ok2;
        }
        else if (!config.EnableAlwaysOnTop && _hotkeysRegistered)
        {
            UnregisterHotKey(_sink.Handle, HOTKEY_TOGGLE_ID);
            UnregisterHotKey(_sink.Handle, HOTKEY_UNPIN_ALL_ID);
            _hotkeysRegistered = false;
        }

        if (config.EnableQuickSearch && !_quickSearchRegistered)
        {
            _quickSearchRegistered = RegisterHotKey(_sink.Handle, HOTKEY_QUICK_SEARCH_ID, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, VK_SPACE);
        }
        else if (!config.EnableQuickSearch && _quickSearchRegistered)
        {
            UnregisterHotKey(_sink.Handle, HOTKEY_QUICK_SEARCH_ID);
            _quickSearchRegistered = false;
        }

        foreach (var hwnd in new List<IntPtr>(_pinned.Keys))
        {
            if (config.ShowPinBorder)
            {
                var overlay = _pinned[hwnd];
                if (overlay == null)
                {
                    overlay = CreateOverlay();
                    _pinned[hwnd] = overlay;
                }
                else
                {
                    overlay.SetAccent(config.AccentHex, config.PinBorderThickness);
                }
            }
            else
            {
                _pinned[hwnd]?.Close();
                _pinned[hwnd] = null;
            }
        }

        SyncTimerState();
    }

    public IReadOnlyList<(IntPtr Hwnd, string Title)> GetPinnedWindows()
    {
        var list = new List<(IntPtr, string)>();
        foreach (var hwnd in _pinned.Keys)
        {
            if (!IsWindow(hwnd)) continue;
            string title = GetWindowTitle(hwnd);
            if (string.IsNullOrWhiteSpace(title)) title = $"Window 0x{hwnd.ToInt64():X}";
            list.Add((hwnd, title));
        }
        return list;
    }

    public void ToggleActiveWindow()
    {
        IntPtr hwnd = GetForegroundWindow();
        if (!IsEligibleWindow(hwnd)) return;

        bool currentlyTop = IsWindowTopmost(hwnd);
        SetWindowTopmost(hwnd, !currentlyTop);
        if (!currentlyTop)
        {
            TrackPinned(hwnd);
        }
        else
        {
            UntrackPinned(hwnd);
        }
    }

    public void UnpinWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;
        if (IsWindow(hwnd))
        {
            SetWindowTopmost(hwnd, false);
        }
        UntrackPinned(hwnd);
    }

    public void UnpinAll()
    {
        foreach (var hwnd in new List<IntPtr>(_pinned.Keys))
        {
            if (IsWindow(hwnd))
            {
                SetWindowTopmost(hwnd, false);
            }
            _pinned[hwnd]?.Close();
        }
        _pinned.Clear();
        SyncTimerState();
        PinnedWindowsChanged?.Invoke();
    }

    private void DispatchToggleActive()
    {
        if (_disposed || !_config.EnableAlwaysOnTop) return;
        _dispatcher.BeginInvoke(ToggleActiveWindow);
    }

    private void DispatchUnpinAll()
    {
        if (_disposed || !_config.EnableAlwaysOnTop) return;
        _dispatcher.BeginInvoke(UnpinAll);
    }

    private void DispatchQuickSearch()
    {
        if (_disposed || !_config.EnableQuickSearch) return;
        _dispatcher.BeginInvoke(() => QuickSearchRequested?.Invoke());
    }

    private void DispatchExternalSync(IntPtr targetHwnd, int state)
    {
        if (_disposed) return;
        _dispatcher.BeginInvoke(() =>
        {
            if (state == 2)
            {
                foreach (var overlay in _pinned.Values)
                {
                    overlay?.Close();
                }
                _pinned.Clear();
                SyncTimerState();
                PinnedWindowsChanged?.Invoke();
                return;
            }

            if (!IsEligibleWindow(targetHwnd)) return;

            if (state == 1)
            {
                TrackPinned(targetHwnd);
            }
            else if (state == 0)
            {
                UntrackPinned(targetHwnd);
            }
        });
    }

    private void TrackPinned(IntPtr hwnd)
    {
        if (!_pinned.ContainsKey(hwnd))
        {
            _pinned[hwnd] = _config.ShowPinBorder ? CreateOverlay() : null;
            SyncTimerState();
            PinnedWindowsChanged?.Invoke();
        }
        UpdateOverlayForWindow(hwnd);
    }

    private void UntrackPinned(IntPtr hwnd)
    {
        if (_pinned.TryGetValue(hwnd, out var overlay))
        {
            overlay?.Close();
            _pinned.Remove(hwnd);
            SyncTimerState();
            PinnedWindowsChanged?.Invoke();
        }
    }

    private PinBorderOverlay CreateOverlay()
    {
        var overlay = new PinBorderOverlay(_config.AccentHex, _config.PinBorderThickness);
        overlay.Show();
        return overlay;
    }

    private void SyncTimerState()
    {
        if (_pinned.Count > 0)
        {
            if (!_trackTimer.IsEnabled) _trackTimer.Start();
        }
        else
        {
            if (_trackTimer.IsEnabled) _trackTimer.Stop();
        }
    }

    private void TrackTimer_Tick(object? sender, EventArgs e)
    {
        if (_pinned.Count == 0)
        {
            _trackTimer.Stop();
            return;
        }

        bool changed = false;
        foreach (var hwnd in new List<IntPtr>(_pinned.Keys))
        {
            if (!IsWindow(hwnd) || !IsWindowVisible(hwnd) || !IsWindowTopmost(hwnd))
            {
                _pinned[hwnd]?.Close();
                _pinned.Remove(hwnd);
                changed = true;
                continue;
            }

            UpdateOverlayForWindow(hwnd);
        }

        if (changed)
        {
            SyncTimerState();
            PinnedWindowsChanged?.Invoke();
        }
    }

    private void UpdateOverlayForWindow(IntPtr hwnd)
    {
        if (!_pinned.TryGetValue(hwnd, out var overlay) || overlay == null) return;

        if (IsIconic(hwnd))
        {
            if (overlay.IsVisible) overlay.Hide();
            return;
        }

        if (!TryGetWindowBounds(hwnd, out RECT rect)) return;

        int pad = Math.Clamp(_config.PinBorderThickness, 1, 8);
        int left = rect.Left - pad;
        int top = rect.Top - pad;
        int width = (rect.Right - rect.Left) + (pad * 2);
        int height = (rect.Bottom - rect.Top) + (pad * 2);

        if (width <= 0 || height <= 0) return;
        if (!overlay.IsVisible) overlay.Show();
        overlay.UpdateBounds(left, top, width, height);
    }

    private bool IsEligibleWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !IsWindow(hwnd) || !IsWindowVisible(hwnd))
            return false;

        GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == 0 || pid == (uint)_currentPid)
            return false;

        var cls = new StringBuilder(128);
        if (GetClassNameW(hwnd, cls, cls.Capacity) > 0 && BlockedClasses.Contains(cls.ToString()))
            return false;

        return true;
    }

    private static bool IsWindowTopmost(IntPtr hwnd)
    {
        long ex = GetWindowLongPtr64(hwnd, GWL_EXSTYLE).ToInt64();
        return (ex & WS_EX_TOPMOST) != 0;
    }

    private static void SetWindowTopmost(IntPtr hwnd, bool topmost)
    {
        SetWindowPos(
            hwnd,
            topmost ? HWND_TOPMOST : HWND_NOTOPMOST,
            0, 0, 0, 0,
            SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }

    private static bool TryGetWindowBounds(IntPtr hwnd, out RECT rect)
    {
        if (DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out rect, Marshal.SizeOf<RECT>()) == 0)
            return true;
        return GetWindowRect(hwnd, out rect);
    }

    private static string GetWindowTitle(IntPtr hwnd)
    {
        int len = GetWindowTextLengthW(hwnd);
        if (len <= 0) return "";
        var sb = new StringBuilder(len + 1);
        GetWindowTextW(hwnd, sb, sb.Capacity);
        return sb.ToString().Trim();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _trackTimer.Stop();
        if (_hotkeysRegistered)
        {
            UnregisterHotKey(_sink.Handle, HOTKEY_TOGGLE_ID);
            UnregisterHotKey(_sink.Handle, HOTKEY_UNPIN_ALL_ID);
            _hotkeysRegistered = false;
        }
        if (_quickSearchRegistered)
        {
            UnregisterHotKey(_sink.Handle, HOTKEY_QUICK_SEARCH_ID);
            _quickSearchRegistered = false;
        }

        foreach (var overlay in _pinned.Values)
        {
            overlay?.Close();
        }
        _pinned.Clear();

        _sink.DestroyHandle();
    }
}
