using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;

namespace GlassBox.Models;

public sealed class ThemePalette
{
    public string Id { get; init; } = "midnight";
    public string Name { get; init; } = "Midnight Glass";
    public uint AcrylicTintRgb { get; init; } = 0x141724;
    public byte SurfaceR { get; init; } = 20;
    public byte SurfaceG { get; init; } = 23;
    public byte SurfaceB { get; init; } = 36;
    public string InnerSurfaceHex { get; init; } = "#28FFFFFF";
    public string InnerHoverHex { get; init; } = "#42FFFFFF";
    public string BorderHex { get; init; } = "#42FFFFFF";
    public string HoverBorderHex { get; init; } = "#88FFFFFF";
    public string PrimaryTextHex { get; init; } = "#F8FAFC";
    public string SecondaryTextHex { get; init; } = "#CBD5E1";
    public string MutedTextHex { get; init; } = "#94A3B8";
    public string BadgeBgHex { get; init; } = "#D91E2235";
    public string DefaultAccentHex { get; init; } = "#7C8CFF";
    public bool IsLight { get; init; }

    public static readonly IReadOnlyList<ThemePalette> All = new List<ThemePalette>
    {
        new()
        {
            Id = "fluent_win11",
            Name = "Win11 Frosted Glass",
            AcrylicTintRgb = 0x1B2230,
            SurfaceR = 24, SurfaceG = 30, SurfaceB = 42,
            InnerSurfaceHex = "#1EFFFFFF",
            InnerHoverHex = "#34FFFFFF",
            BorderHex = "#48FFFFFF",
            HoverBorderHex = "#99FFFFFF",
            PrimaryTextHex = "#F8FAFC",
            SecondaryTextHex = "#E2E8F0",
            MutedTextHex = "#B0BCCB",
            BadgeBgHex = "#B81D2433",
            DefaultAccentHex = "#60A5FA",
            IsLight = false
        },
        new()
        {
            Id = "midnight",
            Name = "Midnight Glass",
            AcrylicTintRgb = 0x141724,
            SurfaceR = 20, SurfaceG = 23, SurfaceB = 36,
            InnerSurfaceHex = "#26FFFFFF",
            InnerHoverHex = "#3EFFFFFF",
            BorderHex = "#42FFFFFF",
            HoverBorderHex = "#8CFFFFFF",
            PrimaryTextHex = "#F8FAFC",
            SecondaryTextHex = "#CBD5E1",
            MutedTextHex = "#94A3B8",
            BadgeBgHex = "#D91E2235",
            DefaultAccentHex = "#7C8CFF",
            IsLight = false
        },
        new()
        {
            Id = "frosted_light",
            Name = "Frosted Snow",
            AcrylicTintRgb = 0xE8EEF7,
            SurfaceR = 236, SurfaceG = 242, SurfaceB = 250,
            InnerSurfaceHex = "#52FFFFFF",
            InnerHoverHex = "#80FFFFFF",
            BorderHex = "#70FFFFFF",
            HoverBorderHex = "#CCFFFFFF",
            PrimaryTextHex = "#0F172A",
            SecondaryTextHex = "#334155",
            MutedTextHex = "#64748B",
            BadgeBgHex = "#E8FFFFFF",
            DefaultAccentHex = "#2563EB",
            IsLight = true
        },
        new()
        {
            Id = "aurora",
            Name = "Aurora Teal",
            AcrylicTintRgb = 0x0B1F26,
            SurfaceR = 11, SurfaceG = 31, SurfaceB = 38,
            InnerSurfaceHex = "#222DD4BF",
            InnerHoverHex = "#382DD4BF",
            BorderHex = "#445EEAD4",
            HoverBorderHex = "#995EEAD4",
            PrimaryTextHex = "#F0FDFA",
            SecondaryTextHex = "#CCFBF1",
            MutedTextHex = "#99F6E4",
            BadgeBgHex = "#D90F2933",
            DefaultAccentHex = "#2DD4BF",
            IsLight = false
        },
        new()
        {
            Id = "rose",
            Name = "Rose Quartz",
            AcrylicTintRgb = 0x1F1222,
            SurfaceR = 31, SurfaceG = 18, SurfaceB = 34,
            InnerSurfaceHex = "#22F472B6",
            InnerHoverHex = "#38F472B6",
            BorderHex = "#44F9A8D4",
            HoverBorderHex = "#99F9A8D4",
            PrimaryTextHex = "#FDF2F8",
            SecondaryTextHex = "#FBCFE8",
            MutedTextHex = "#F472B6",
            BadgeBgHex = "#D92A1830",
            DefaultAccentHex = "#F472B6",
            IsLight = false
        },
        new()
        {
            Id = "amber",
            Name = "Amber Sunset",
            AcrylicTintRgb = 0x221711,
            SurfaceR = 34, SurfaceG = 23, SurfaceB = 17,
            InnerSurfaceHex = "#22F59E0B",
            InnerHoverHex = "#38F59E0B",
            BorderHex = "#44FCD34D",
            HoverBorderHex = "#99FCD34D",
            PrimaryTextHex = "#FFFBEB",
            SecondaryTextHex = "#FDE68A",
            MutedTextHex = "#D97706",
            BadgeBgHex = "#D92D1E15",
            DefaultAccentHex = "#F59E0B",
            IsLight = false
        },
        new()
        {
            Id = "oled",
            Name = "Pure OLED",
            AcrylicTintRgb = 0x07080C,
            SurfaceR = 7, SurfaceG = 8, SurfaceB = 12,
            InnerSurfaceHex = "#1AFFFFFF",
            InnerHoverHex = "#2EFFFFFF",
            BorderHex = "#32FFFFFF",
            HoverBorderHex = "#78FFFFFF",
            PrimaryTextHex = "#FAFAFA",
            SecondaryTextHex = "#D4D4D8",
            MutedTextHex = "#A1A1AA",
            BadgeBgHex = "#E612131A",
            DefaultAccentHex = "#A855F7",
            IsLight = false
        }
    };

    public static ThemePalette Get(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return All[0];
        return All.FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase)) ?? All[0];
    }

    public SolidColorBrush GetSurfaceBrush(double glassOpacity, double scale = 125.0, byte min = 26, byte max = 210)
    {
        byte alpha = (byte)Math.Clamp((int)(glassOpacity * scale), min, max);
        return new SolidColorBrush(Color.FromArgb(alpha, SurfaceR, SurfaceG, SurfaceB));
    }

    /// <summary>
    /// Creates a Windows 11 style 1px specular rim border (bright top edge fading softly toward the bottom).
    /// </summary>
    public LinearGradientBrush GetGlassBorderBrush(bool hovered = false)
    {
        byte topAlpha = IsLight ? (byte)(hovered ? 235 : 195) : (byte)(hovered ? 155 : 108);
        byte midAlpha = IsLight ? (byte)(hovered ? 140 : 95) : (byte)(hovered ? 75 : 44);
        byte botAlpha = IsLight ? (byte)(hovered ? 95 : 65) : (byte)(hovered ? 48 : 26);

        var brush = new LinearGradientBrush
        {
            StartPoint = new System.Windows.Point(0, 0),
            EndPoint = new System.Windows.Point(0, 1)
        };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(topAlpha, 255, 255, 255), 0.0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(midAlpha, 255, 255, 255), 0.45));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(botAlpha, 255, 255, 255), 1.0));
        return brush;
    }

    public static string? GetSystemAccentHex()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM");
            if (key?.GetValue("AccentColor") is int abgr)
            {
                byte r = (byte)(abgr & 0xFF);
                byte g = (byte)((abgr >> 8) & 0xFF);
                byte b = (byte)((abgr >> 16) & 0xFF);
                return $"#{r:X2}{g:X2}{b:X2}";
            }
        }
        catch { }
        return null;
    }

    public static Color ColorFromHex(string hex, Color fallback = default)
    {
        try
        {
            return (Color)ColorConverter.ConvertFromString(hex);
        }
        catch
        {
            return fallback == default ? Color.FromRgb(124, 140, 255) : fallback;
        }
    }

    public static SolidColorBrush BrushFromHex(string hex, Color fallback = default)
    {
        return new SolidColorBrush(ColorFromHex(hex, fallback));
    }
}
