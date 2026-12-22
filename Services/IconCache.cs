using System.Collections.Concurrent;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using GlassBox.Interop;

namespace GlassBox.Services;

public static class IconCache
{
    private static readonly ConcurrentDictionary<string, BitmapSource> Cache = new();

    public static int Count => Cache.Count;

    public static async Task<BitmapSource?> GetIconAsync(string path)
    {
        long ticks = 0;
        try
        {
            if (File.Exists(path)) ticks = File.GetLastWriteTimeUtc(path).Ticks;
            else if (Directory.Exists(path)) ticks = Directory.GetLastWriteTimeUtc(path).Ticks;
        }
        catch { }

        string key = $"{path}|{ticks}";
        if (Cache.TryGetValue(key, out var cached))
            return cached;

        var icon = await Task.Run(() => Win32Glass.ExtractShellIcon(path));
        if (icon != null)
        {
            Cache[key] = icon;
        }
        return icon;
    }

    public static void Clear() => Cache.Clear();
}
