using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using GlassBox.Interop;
using GlassBox.Models;
using GlassBox.Services;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using CheckBox = System.Windows.Controls.CheckBox;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;
using Cursors = System.Windows.Input.Cursors;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Orientation = System.Windows.Controls.Orientation;
using Point = System.Windows.Point;
using TextBox = System.Windows.Controls.TextBox;

namespace GlassBox.Views;

public partial class CalendarWidgetWindow : Window
{
    private readonly AppConfig _appConfig;
    private readonly Action _onSaveConfig;
    private readonly Action _onOpenSettings;
    private readonly Action _onToggleLock;
    private readonly Action<string, string>? _onNotify;

    private Dictionary<string, List<CalendarTask>> _notes;
    private StudySyncData _studySync;
    private DateTime _displayMonth;
    private DateTime _selectedDate;
    private Color _accentColor = Color.FromRgb(124, 140, 255);

    private bool _isDragging;
    private Point _dragStartScreen;
    private double _startLeft;
    private double _startTop;

    // Quick Focus Timer state
    private readonly DispatcherTimer _focusTimer;
    private int _focusTotalSeconds = 25 * 60;
    private int _focusRemainingSeconds = 25 * 60;
    private bool _focusRunning;

    public CalendarWidgetWindow(
        AppConfig appConfig,
        Action onSaveConfig,
        Action onOpenSettings,
        Action onToggleLock,
        Action<string, string>? onNotify = null)
    {
        InitializeComponent();

        _appConfig = appConfig;
        _onSaveConfig = onSaveConfig;
        _onOpenSettings = onOpenSettings;
        _onToggleLock = onToggleLock;
        _onNotify = onNotify;

        _notes = ConfigStore.LoadCalendarNotes();
        _studySync = StudySyncService.Load();
        _selectedDate = DateTime.Today;
        _displayMonth = new DateTime(_selectedDate.Year, _selectedDate.Month, 1);

        Left = appConfig.CalendarPos.Left;
        Top = appConfig.CalendarPos.Top;

        var theme = ThemePalette.Get(_appConfig.ThemeId);
        Win32Glass.PinToDesktopLayer(this);
        Win32Glass.EnableAcrylicBlur(this, opacity: (byte)(_appConfig.GlassOpacity * 220), tintRgb: theme.AcrylicTintRgb, cornerRadiusDip: 22);

        _focusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _focusTimer.Tick += FocusTimer_Tick;
        Closed += (_, _) => _focusTimer.Stop();

        ApplyVisualConfig();
        UpdateTimerUI();
    }

    public void ApplyVisualConfig()
    {
        LockMenuItem.Header = _appConfig.LockLayout ? "Unlock Layout" : "Lock Layout";
        var theme = ThemePalette.Get(_appConfig.ThemeId);
        _accentColor = ThemePalette.ColorFromHex(_appConfig.AccentHex);

        MonthTitle.Foreground = ThemePalette.BrushFromHex(theme.PrimaryTextHex);
        SelectedDayHeader.Foreground = ThemePalette.BrushFromHex(theme.SecondaryTextHex);
        NewNoteBox.Foreground = ThemePalette.BrushFromHex(theme.PrimaryTextHex);
        NewNoteBox.CaretBrush = ThemePalette.BrushFromHex(theme.PrimaryTextHex);
        NotePlaceholder.Foreground = ThemePalette.BrushFromHex(theme.MutedTextHex);
        NoteInputBorder.Background = ThemePalette.BrushFromHex(theme.InnerSurfaceHex);
        NoteInputBorder.BorderBrush = ThemePalette.BrushFromHex(theme.BorderHex);
        DividerLine.Background = ThemePalette.BrushFromHex(theme.BorderHex);
        AddNoteBtn.Background = new SolidColorBrush(_accentColor);

        var mutedBrush = ThemePalette.BrushFromHex(theme.MutedTextHex);
        foreach (var child in WeekdayRow.Children)
        {
            if (child is TextBlock tb) tb.Foreground = mutedBrush;
        }

        GlassRoot.Background = theme.GetSurfaceBrush(_appConfig.GlassOpacity, scale: 120, min: 24, max: 205);
        GlassRoot.BorderBrush = theme.GetGlassBorderBrush(hovered: false);
        TimerToggleBtn.Background = new SolidColorBrush(_accentColor);
        TimerProgressFill.Background = new SolidColorBrush(_accentColor);
        if (IsLoaded)
        {
            Win32Glass.UpdateAcrylicTint(this, (byte)Math.Clamp((int)(_appConfig.GlassOpacity * 175), 32, 215), theme.AcrylicTintRgb);
        }

        RenderCalendar();
        RenderNotesForSelectedDay();
    }

    private void RenderCalendar()
    {
        MonthTitle.Text = _displayMonth.ToString("MMMM yyyy");
        DaysGrid.Children.Clear();

        int firstDayOffset = ((int)_displayMonth.DayOfWeek + 6) % 7; // Monday = 0
        var gridStart = _displayMonth.AddDays(-firstDayOffset);
        var today = DateTime.Today;
        var theme = ThemePalette.Get(_appConfig.ThemeId);
        var inMonthBrush = ThemePalette.BrushFromHex(theme.PrimaryTextHex);
        var outMonthBase = ThemePalette.ColorFromHex(theme.MutedTextHex);
        var outMonthBrush = new SolidColorBrush(Color.FromArgb(100, outMonthBase.R, outMonthBase.G, outMonthBase.B));
        var selectedBorder = ThemePalette.BrushFromHex(theme.HoverBorderHex);
        var selectedBg = ThemePalette.BrushFromHex(theme.InnerSurfaceHex);

        for (int i = 0; i < 42; i++)
        {
            var day = gridStart.AddDays(i);
            bool inMonth = day.Month == _displayMonth.Month;
            bool isToday = day == today;
            bool isSelected = day == _selectedDate;
            string key = day.ToString("yyyy-MM-dd");
            bool hasStudyItems = _studySync.Items.Exists(s => s.Date == key);
            bool hasNotes = (_notes.TryGetValue(key, out var list) && list.Count > 0) || hasStudyItems;

            var cell = new Border
            {
                Margin = new Thickness(1.5),
                CornerRadius = new CornerRadius(9),
                Cursor = Cursors.Hand,
                BorderThickness = new Thickness(isSelected ? 1.2 : 0),
                BorderBrush = isSelected ? selectedBorder : Brushes.Transparent,
                Background = isToday
                    ? new SolidColorBrush(Color.FromArgb(225, _accentColor.R, _accentColor.G, _accentColor.B))
                    : (isSelected ? selectedBg : Brushes.Transparent)
            };

            var stack = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            stack.Children.Add(new TextBlock
            {
                Text = day.Day.ToString(),
                FontSize = 11.5,
                FontWeight = (isToday || isSelected) ? FontWeights.Bold : FontWeights.Normal,
                Foreground = isToday ? Brushes.White : (inMonth ? inMonthBrush : outMonthBrush),
                HorizontalAlignment = HorizontalAlignment.Center
            });

            if (hasNotes)
            {
                stack.Children.Add(new Ellipse
                {
                    Width = 4,
                    Height = 4,
                    Margin = new Thickness(0, 1, 0, 0),
                    Fill = isToday ? Brushes.White : new SolidColorBrush(_accentColor),
                    HorizontalAlignment = HorizontalAlignment.Center
                });
            }

            cell.Child = stack;
            var captured = day;
            cell.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                _selectedDate = captured;
                if (captured.Month != _displayMonth.Month)
                {
                    _displayMonth = new DateTime(captured.Year, captured.Month, 1);
                }
                RenderCalendar();
                RenderNotesForSelectedDay();
            };

            DaysGrid.Children.Add(cell);
        }
    }

    private void RenderNotesForSelectedDay()
    {
        SelectedDayHeader.Text = $"{_selectedDate:MMM d} — Agenda & Notes";
        NotesPanel.Children.Clear();
        _studySync = StudySyncService.Load();
        TodayStudyText.Text = $"Today: {_studySync.TodayMinutes}m studied";

        var theme = ThemePalette.Get(_appConfig.ThemeId);
        var primaryBrush = ThemePalette.BrushFromHex(theme.PrimaryTextHex);
        var mutedBrush = ThemePalette.BrushFromHex(theme.MutedTextHex);

        string key = _selectedDate.ToString("yyyy-MM-dd");
        var studyForDay = _studySync.Items.FindAll(s => s.Date == key);
        bool hasPersonal = _notes.TryGetValue(key, out var list) && list.Count > 0;

        if (!hasPersonal && studyForDay.Count == 0)
        {
            NotesPanel.Children.Add(new TextBlock
            {
                Text = "No notes or exams for this day.",
                Foreground = mutedBrush,
                FontSize = 11.5,
                Margin = new Thickness(2, 4, 0, 0)
            });
            return;
        }

        // Render synced OmniStudy exam/study items first with a crisp tag pill
        foreach (var si in studyForDay)
        {
            var sRow = new Grid { Margin = new Thickness(0, 2, 0, 3) };
            sRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            sRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            bool isExam = string.Equals(si.Tag, "Exam", StringComparison.OrdinalIgnoreCase);
            var badge = new Border
            {
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(5, 1, 5, 1),
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Background = isExam
                    ? new SolidColorBrush(Color.FromArgb(180, 239, 68, 68))
                    : new SolidColorBrush(Color.FromArgb(165, _accentColor.R, _accentColor.G, _accentColor.B)),
                Child = new TextBlock
                {
                    Text = string.IsNullOrWhiteSpace(si.Tag) ? "STUDY" : si.Tag.ToUpperInvariant(),
                    Foreground = Brushes.White,
                    FontSize = 9,
                    FontWeight = FontWeights.Bold
                }
            };

            var sText = new TextBlock
            {
                Text = si.Title,
                Foreground = si.Done ? mutedBrush : primaryBrush,
                TextDecorations = si.Done ? TextDecorations.Strikethrough : null,
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(sText, 1);

            sRow.Children.Add(badge);
            sRow.Children.Add(sText);
            NotesPanel.Children.Add(sRow);
        }

        if (!hasPersonal) return;

        foreach (var task in list.ToArray())
        {
            var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var cb = new CheckBox
            {
                IsChecked = task.Done,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            };
            cb.Checked += (_, _) => { task.Done = true; SaveNotes(); RenderNotesForSelectedDay(); };
            cb.Unchecked += (_, _) => { task.Done = false; SaveNotes(); RenderNotesForSelectedDay(); };

            var text = new TextBlock
            {
                Text = task.Text,
                Foreground = task.Done ? mutedBrush : primaryBrush,
                TextDecorations = task.Done ? TextDecorations.Strikethrough : null,
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(text, 1);

            var delBtn = new Button
            {
                Content = "✕",
                Width = 20,
                Height = 20,
                Background = Brushes.Transparent,
                Foreground = new SolidColorBrush(Color.FromArgb(160, 248, 113, 113)),
                BorderThickness = new Thickness(0),
                FontSize = 10,
                Cursor = Cursors.Hand
            };
            delBtn.Click += (_, _) =>
            {
                list.Remove(task);
                if (list.Count == 0) _notes.Remove(key);
                SaveNotes();
                RenderCalendar();
                RenderNotesForSelectedDay();
            };
            Grid.SetColumn(delBtn, 2);

            row.Children.Add(cb);
            row.Children.Add(text);
            row.Children.Add(delBtn);
            NotesPanel.Children.Add(row);
        }
    }

    private void AddNoteFromInput()
    {
        string txt = NewNoteBox.Text.Trim();
        if (string.IsNullOrEmpty(txt)) return;

        string key = _selectedDate.ToString("yyyy-MM-dd");
        if (!_notes.TryGetValue(key, out var list))
        {
            list = new List<CalendarTask>();
            _notes[key] = list;
        }
        list.Add(new CalendarTask { Text = txt, Done = false });
        NewNoteBox.Text = "";
        SaveNotes();
        RenderCalendar();
        RenderNotesForSelectedDay();
    }

    private void SaveNotes() => ConfigStore.SaveCalendarNotes(_notes);

    private void PrevMonth_Click(object sender, RoutedEventArgs e)
    {
        _displayMonth = _displayMonth.AddMonths(-1);
        RenderCalendar();
    }

    private void NextMonth_Click(object sender, RoutedEventArgs e)
    {
        _displayMonth = _displayMonth.AddMonths(1);
        RenderCalendar();
    }

    private void TodayBtn_Click(object sender, RoutedEventArgs e)
    {
        _selectedDate = DateTime.Today;
        _displayMonth = new DateTime(_selectedDate.Year, _selectedDate.Month, 1);
        RenderCalendar();
        RenderNotesForSelectedDay();
    }

    private void NewNoteBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        NotePlaceholder.Visibility = string.IsNullOrEmpty(NewNoteBox.Text) ? Visibility.Visible : Visibility.Collapsed;
    }

    private void NewNoteBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            AddNoteFromInput();
        }
    }

    private void AddNote_Click(object sender, RoutedEventArgs e) => AddNoteFromInput();

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_appConfig.LockLayout) return;
        if (e.OriginalSource is TextBox || e.OriginalSource is Button || e.OriginalSource is CheckBox) return;
        _isDragging = true;
        _dragStartScreen = PointToScreen(e.GetPosition(this));
        _startLeft = Left;
        _startTop = Top;
        GlassRoot.CaptureMouse();
    }

    private void Header_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDragging || e.LeftButton != MouseButtonState.Pressed) return;
        var current = PointToScreen(e.GetPosition(this));
        var source = PresentationSource.FromVisual(this);
        double dpiX = source?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
        double dpiY = source?.CompositionTarget?.TransformToDevice.M22 ?? 1.0;

        Left = _startLeft + ((current.X - _dragStartScreen.X) / dpiX);
        Top = _startTop + ((current.Y - _dragStartScreen.Y) / dpiY);
    }

    private void Header_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDragging) return;
        _isDragging = false;
        GlassRoot.ReleaseMouseCapture();

        var work = SystemParameters.WorkArea;
        double targetLeft = _appConfig.SnapToGrid ? Math.Round(Left / 16.0) * 16.0 : Left;
        double targetTop = _appConfig.SnapToGrid ? Math.Round(Top / 16.0) * 16.0 : Top;
        Left = Math.Clamp(targetLeft, work.Left, work.Right - Width);
        Top = Math.Clamp(targetTop, work.Top, work.Bottom - Height);
        _appConfig.CalendarPos.Left = Left;
        _appConfig.CalendarPos.Top = Top;
        _onSaveConfig();
    }

    private void MenuSettings_Click(object sender, RoutedEventArgs e) => _onOpenSettings();
    private void MenuToggleLock_Click(object sender, RoutedEventArgs e) => _onToggleLock();

    private void FocusTimer_Tick(object? sender, EventArgs e)
    {
        if (_focusRemainingSeconds > 0)
        {
            _focusRemainingSeconds--;
            UpdateTimerUI();
            if (_focusRemainingSeconds == 0)
            {
                _focusTimer.Stop();
                _focusRunning = false;
                TimerToggleBtn.Content = "Focus";
                int completedMins = Math.Max(1, _focusTotalSeconds / 60);
                int todayTotal = StudySyncService.AddCompletedMinutes(completedMins);
                TodayStudyText.Text = $"Today: {todayTotal}m studied";
                TimerCard.BorderBrush = new SolidColorBrush(Color.FromArgb(220, 52, 211, 153));
                StudySyncService.PlayFocusChime();
                _onNotify?.Invoke("Focus Session Complete!", $"You studied {completedMins}m — Today's total: {todayTotal}m.");
            }
        }
    }

    private void UpdateTimerUI()
    {
        int mins = _focusRemainingSeconds / 60;
        int secs = _focusRemainingSeconds % 60;
        TimerDisplay.Text = $"{mins:D2}:{secs:D2}";
        double pct = _focusTotalSeconds > 0 ? 1.0 - ((double)_focusRemainingSeconds / _focusTotalSeconds) : 0;
        double maxW = Math.Max(0, TimerCard.ActualWidth > 0 ? TimerCard.ActualWidth - 22 : 288);
        TimerProgressFill.Width = Math.Clamp(pct * maxW, 0, maxW);
    }

    private void AdjustFocusMinutes(int delta)
    {
        if (_focusRunning) return;
        int curMins = Math.Max(1, _focusTotalSeconds / 60);
        int nextMins = Math.Clamp(curMins + delta, 1, 180);
        _focusTotalSeconds = nextMins * 60;
        _focusRemainingSeconds = _focusTotalSeconds;
        UpdateTimerUI();
    }

    private void TimerMinus_Click(object sender, RoutedEventArgs e) => AdjustFocusMinutes(-1);
    private void TimerPlus_Click(object sender, RoutedEventArgs e) => AdjustFocusMinutes(1);

    private void TimerToggle_Click(object sender, RoutedEventArgs e)
    {
        if (_focusRunning)
        {
            _focusTimer.Stop();
            _focusRunning = false;
            TimerToggleBtn.Content = "Focus";
        }
        else
        {
            if (_focusRemainingSeconds <= 0) _focusRemainingSeconds = _focusTotalSeconds;
            _focusRunning = true;
            _focusTimer.Start();
            TimerToggleBtn.Content = "Pause";
        }
    }

    private void TimerReset_Click(object sender, RoutedEventArgs e)
    {
        _focusTimer.Stop();
        _focusRunning = false;
        _focusRemainingSeconds = _focusTotalSeconds;
        TimerToggleBtn.Content = "Focus";
        TimerCard.BorderBrush = new SolidColorBrush(Color.FromArgb(44, 255, 255, 255));
        UpdateTimerUI();
    }

    private void LaunchOmniStudy_Click(object sender, RoutedEventArgs e)
    {
        bool ok = StudySyncService.LaunchOmniStudy(_studySync.OmniStudyPath);
        if (!ok)
        {
            _onNotify?.Invoke("OmniStudy Not Found", "Check OmniStudyPath in Data\\study_sync.json.");
        }
    }
}
