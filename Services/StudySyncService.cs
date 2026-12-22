using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Media;
using System.Text.Json;

namespace GlassBox.Services;

public sealed class StudySyncItem
{
    public string Date { get; set; } = DateTime.Today.ToString("yyyy-MM-dd");
    public string Title { get; set; } = "";
    public string Tag { get; set; } = "Study";
    public bool Done { get; set; }
}

public sealed class StudySyncData
{
    public string OmniStudyPath { get; set; } = string.Empty;
    public string LastDate { get; set; } = DateTime.Today.ToString("yyyy-MM-dd");
    public int TodayMinutes { get; set; }
    public List<StudySyncItem> Items { get; set; } = new();
}

public static class StudySyncService
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    public static string SyncPath => Path.Combine(AppContext.BaseDirectory, "Data", "study_sync.json");

    public static StudySyncData Load()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SyncPath)!);
            if (File.Exists(SyncPath))
            {
                var data = JsonSerializer.Deserialize<StudySyncData>(File.ReadAllText(SyncPath));
                if (data != null)
                {
                    NormalizeDate(data);
                    return data;
                }
            }
        }
        catch { }

        var def = new StudySyncData();
        Save(def);
        return def;
    }

    public static void Save(StudySyncData data)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SyncPath)!);
            File.WriteAllText(SyncPath, JsonSerializer.Serialize(data, JsonOpts));
        }
        catch { }
    }

    public static int AddCompletedMinutes(int minutes)
    {
        var data = Load();
        data.TodayMinutes += Math.Max(0, minutes);
        Save(data);
        return data.TodayMinutes;
    }

    public static bool LaunchOmniStudy(string? customPath = null)
    {
        string[] candidates =
        {
            customPath ?? "",
            string.Empty
        };

        foreach (var path in candidates)
        {
            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
            {
                try
                {
                    Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
                    return true;
                }
                catch { }
            }
        }
        return false;
    }

    private static void NormalizeDate(StudySyncData data)
    {
        string today = DateTime.Today.ToString("yyyy-MM-dd");
        if (data.LastDate != today)
        {
            data.LastDate = today;
            data.TodayMinutes = 0;
        }
    }

    /// <summary>
    /// Generates and plays a pleasant 3-note harmonic bell chime directly via WAV PCM
    /// so it always plays regardless of the Windows Sound Scheme setting.
    /// </summary>
    public static void PlayFocusChime()
    {
        try
        {
            byte[] wav = BuildChimeWav();
            using var ms = new MemoryStream(wav);
            using var player = new SoundPlayer(ms);
            player.Play();
        }
        catch { }
    }

    private static byte[] BuildChimeWav()
    {
        const int sampleRate = 44100;
        (double freq, double start, double dur)[] notes =
        {
            (523.25, 0.00, 0.45), // C5
            (659.25, 0.16, 0.50), // E5
            (783.99, 0.34, 0.75)  // G5
        };

        double totalSec = 1.2;
        int numSamples = (int)(sampleRate * totalSec);
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);

        int byteRate = sampleRate * 2;
        bw.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
        bw.Write(36 + numSamples * 2);
        bw.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
        bw.Write(16);
        bw.Write((short)1); // PCM
        bw.Write((short)1); // mono
        bw.Write(sampleRate);
        bw.Write(byteRate);
        bw.Write((short)2); // block align
        bw.Write((short)16); // bits per sample
        bw.Write(System.Text.Encoding.ASCII.GetBytes("data"));
        bw.Write(numSamples * 2);

        for (int i = 0; i < numSamples; i++)
        {
            double t = (double)i / sampleRate;
            double sample = 0;
            foreach (var (freq, start, dur) in notes)
            {
                if (t >= start && t <= start + dur)
                {
                    double nt = t - start;
                    double env = Math.Min(1.0, nt / 0.012) * Math.Exp(-nt * 4.5);
                    sample += (Math.Sin(2 * Math.PI * freq * nt) * 0.7 +
                               Math.Sin(4 * Math.PI * freq * nt) * 0.25) * env;
                }
            }
            short s = (short)Math.Clamp(sample * 14000, short.MinValue, short.MaxValue);
            bw.Write(s);
        }

        return ms.ToArray();
    }
}
