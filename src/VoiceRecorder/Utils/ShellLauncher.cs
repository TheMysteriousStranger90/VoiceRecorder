using System.Diagnostics;

namespace VoiceRecorder.Utils;

/// <summary>Opens files and folders with the user's default Windows handler.</summary>
internal static class ShellLauncher
{
    /// <summary>Creates <paramref name="folderPath"/> if needed and opens it in Explorer.</summary>
    public static void OpenFolder(string folderPath)
    {
        Directory.CreateDirectory(folderPath);
        Open(folderPath);
    }

    /// <summary>Opens <paramref name="path"/> with its associated application.</summary>
    public static void Open(string path)
    {
        using var process = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }
}
