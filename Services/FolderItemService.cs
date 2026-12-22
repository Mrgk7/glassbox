using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows.Media.Imaging;
using Microsoft.VisualBasic.FileIO;

namespace GlassBox.Services;

public sealed class DesktopItem
{
    public string Name { get; set; } = "";
    public string FileName { get; set; } = "";
    public string FullPath { get; set; } = "";
    public bool IsDirectory { get; set; }
    public DateTime LastWriteTime { get; set; }
    public BitmapSource? Icon { get; set; }
}

public static class FolderItemService
{
    public static List<DesktopItem> GetItems(string folderPath)
    {
        var list = new List<DesktopItem>();
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
            return list;

        try
        {
            var dir = new DirectoryInfo(folderPath);
            foreach (var entry in dir.EnumerateFileSystemInfos())
            {
                if (entry.Name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                if (entry.Name.StartsWith('.')) continue;

                bool isDir = entry is DirectoryInfo;
                string displayName = entry.Name;
                if (!isDir)
                {
                    string ext = entry.Extension.ToLowerInvariant();
                    if (ext == ".lnk" || ext == ".url")
                    {
                        displayName = Path.GetFileNameWithoutExtension(entry.Name);
                    }
                }

                list.Add(new DesktopItem
                {
                    Name = displayName,
                    FileName = entry.Name,
                    FullPath = entry.FullName,
                    IsDirectory = isDir,
                    LastWriteTime = entry.LastWriteTimeUtc
                });
            }
        }
        catch
        {
            // Ignore transient access errors
        }

        return list
            .OrderByDescending(i => i.IsDirectory)
            .ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static void Launch(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    public static void OpenInExplorerAndSelect(string path)
    {
        if (File.Exists(path) || Directory.Exists(path))
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
        }
    }

    public static void OpenFolder(string folderPath)
    {
        if (Directory.Exists(folderPath))
        {
            Process.Start(new ProcessStartInfo(folderPath) { UseShellExecute = true });
        }
    }

    public static void MoveItemToFolder(string sourcePath, string destFolder)
    {
        if (!Directory.Exists(destFolder)) Directory.CreateDirectory(destFolder);
        string name = Path.GetFileName(sourcePath);
        string destPath = Path.Combine(destFolder, name);

        if (string.Equals(Path.GetFullPath(sourcePath), Path.GetFullPath(destPath), StringComparison.OrdinalIgnoreCase))
            return;

        if (File.Exists(destPath) || Directory.Exists(destPath))
        {
            string baseName = Path.GetFileNameWithoutExtension(name);
            string ext = Path.GetExtension(name);
            int i = 1;
            while (File.Exists(destPath) || Directory.Exists(destPath))
            {
                destPath = Path.Combine(destFolder, $"{baseName}_{i}{ext}");
                i++;
            }
        }

        if (Directory.Exists(sourcePath))
            Directory.Move(sourcePath, destPath);
        else if (File.Exists(sourcePath))
            File.Move(sourcePath, destPath);
    }

    public static void MoveToRecycleBin(string path)
    {
        if (Directory.Exists(path))
        {
            FileSystem.DeleteDirectory(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
        }
        else if (File.Exists(path))
        {
            FileSystem.DeleteFile(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
        }
    }
}
