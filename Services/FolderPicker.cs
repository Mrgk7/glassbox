using System.Windows.Forms;

namespace GlassBox.Services;

public static class FolderPicker
{
    public static string? PickFolder(string description = "Select a folder for your GlassBox category")
    {
        using var dlg = new FolderBrowserDialog
        {
            Description = description,
            UseDescriptionForTitle = true,
            ShowNewFolderButton = true
        };
        return dlg.ShowDialog() == DialogResult.OK ? dlg.SelectedPath : null;
    }
}
