using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Windows;

namespace GlassBox.Models;

public sealed class WidgetPosition
{
    public double Left { get; set; }
    public double Top { get; set; }
}

public sealed class BoxConfig
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Title { get; set; } = "Box";
    public string FolderPath { get; set; } = "";
    public string AccentHex { get; set; } = "#7C8CFF";
    public double Left { get; set; } = 28;
    public double Top { get; set; } = 28;
    public double Width { get; set; } = 136;
    public double Height { get; set; } = 154;
    public int CornerRadius { get; set; } = 22;
}

public sealed class AppConfig
{
    public bool StartWithWindows { get; set; } = true;
    public bool LockLayout { get; set; } = false;
    public bool SingleClickLaunch { get; set; } = true;
    public bool AutoCloseDrawerOnLaunch { get; set; } = true;
    public bool Use24HourClock { get; set; } = false;
    public bool ShowClock { get; set; } = true;
    public bool ShowCalendar { get; set; } = true;
    public double GlassOpacity { get; set; } = 0.42;
    public string AccentHex { get; set; } = "#7C8CFF";
    public string ThemeId { get; set; } = "fluent_win11";
    public bool EnableQuickSearch { get; set; } = true;
    public bool SnapToGrid { get; set; } = true;
    public bool EnableAlwaysOnTop { get; set; } = true;
    public bool ShowPinBorder { get; set; } = true;
    public int PinBorderThickness { get; set; } = 3;
    public WidgetPosition ClockPos { get; set; } = new();
    public WidgetPosition CalendarPos { get; set; } = new();
    public List<BoxConfig> Boxes { get; set; } = new();
}

public sealed class CalendarTask
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Text { get; set; } = "";
    public bool Done { get; set; }
}

public static class ConfigStore
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    public static string AppDataDir =>
        Path.Combine(AppContext.BaseDirectory, "Data");

    public static string ConfigPath => Path.Combine(AppDataDir, "config.json");
    public static string CalendarNotesPath => Path.Combine(AppDataDir, "calendar_notes.json");

    public static AppConfig LoadOrCreateDefault(out bool isFirstRun)
    {
        Directory.CreateDirectory(AppDataDir);
        if (File.Exists(ConfigPath))
        {
            try
            {
                var json = File.ReadAllText(ConfigPath);
                var cfg = JsonSerializer.Deserialize<AppConfig>(json);
                if (cfg != null && cfg.Boxes != null)
                {
                    isFirstRun = false;
                    return cfg;
                }
            }
            catch
            {
                // Fall through to default config on corrupt JSON
            }
        }

        isFirstRun = true;
        var def = CreateDefaultConfig();
        Save(def);
        return def;
    }

    public static void Save(AppConfig cfg)
    {
        Directory.CreateDirectory(AppDataDir);
        File.WriteAllText(ConfigPath, JsonSerializer.Serialize(cfg, JsonOpts));
    }

    public static AppConfig CreateDefaultConfig()
    {
        var work = SystemParameters.WorkArea;
        double rightX = Math.Max(420, work.Right - 368);

        string libRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "GlassBox_Library");

        var defaults = new (string title, string folder, string accent)[]
        {
            ("AI & Dev", "01_AI_&_Dev", "#7C8CFF"),
            ("Games", "02_Games", "#EC4899"),
            ("Media & Creative", "03_Media_&_Creative", "#F59E0B"),
            ("Browsers & Social", "04_Browsers_&_Social", "#06B6D4"),
            ("Docs & Study", "05_Docs_&_Study", "#10B981"),
            ("Tools & Utilities", "06_Tools_&_Utilities", "#A855F7"),
            ("Notes & Temp", "07_Notes_&_Temp", "#94A3B8"),
        };

        var boxes = new List<BoxConfig>();
        for (int i = 0; i < defaults.Length; i++)
        {
            int col = i / 4;
            int row = i % 4;
            string folderPath = Path.Combine(libRoot, defaults[i].folder);
            Directory.CreateDirectory(folderPath);

            boxes.Add(new BoxConfig
            {
                Id = $"box_{i + 1}",
                Title = defaults[i].title,
                FolderPath = folderPath,
                AccentHex = defaults[i].accent,
                Left = work.Left + 28 + (col * 156),
                Top = work.Top + 108 + (row * 172),
            });
        }

        return new AppConfig
        {
            StartWithWindows = true,
            LockLayout = false,
            SingleClickLaunch = true,
            AutoCloseDrawerOnLaunch = true,
            Use24HourClock = false,
            ShowClock = true,
            ShowCalendar = true,
            GlassOpacity = 0.72,
            AccentHex = "#7C8CFF",
            ClockPos = new WidgetPosition { Left = rightX, Top = work.Top + 28 },
            CalendarPos = new WidgetPosition { Left = rightX, Top = work.Top + 170 },
            Boxes = boxes
        };
    }

    public static Dictionary<string, List<CalendarTask>> LoadCalendarNotes()
    {
        Directory.CreateDirectory(AppDataDir);
        if (!File.Exists(CalendarNotesPath)) return new Dictionary<string, List<CalendarTask>>();
        try
        {
            var json = File.ReadAllText(CalendarNotesPath);
            return JsonSerializer.Deserialize<Dictionary<string, List<CalendarTask>>>(json) ?? new();
        }
        catch
        {
            return new Dictionary<string, List<CalendarTask>>();
        }
    }

    public static void SaveCalendarNotes(Dictionary<string, List<CalendarTask>> notes)
    {
        Directory.CreateDirectory(AppDataDir);
        File.WriteAllText(CalendarNotesPath, JsonSerializer.Serialize(notes, JsonOpts));
    }
}
