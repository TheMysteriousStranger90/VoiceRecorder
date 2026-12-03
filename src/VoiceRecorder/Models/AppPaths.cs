namespace VoiceRecorder.Models;

/// <summary>
/// File-system locations used by the application. The single source of truth for
/// where recordings and settings live.
/// </summary>
/// <param name="RecordingsDirectory">Root folder for recordings (one sub-folder per device).</param>
/// <param name="SettingsDirectory">Folder for settings and other per-user application data.</param>
internal sealed record AppPaths(string RecordingsDirectory, string SettingsDirectory)
{
    private const string AppFolderName = "AzioVoiceRecorder";

    public string SettingsFilePath => Path.Combine(SettingsDirectory, "settings.json");

    public string LogsDirectory => Path.Combine(SettingsDirectory, "logs");

    /// <summary>Notes and other per-recording data (keyed by path below <see cref="RecordingsDirectory"/>).</summary>
    public string LibraryFilePath => Path.Combine(SettingsDirectory, "library.json");

    /// <summary>
    /// Default locations: <c>Documents\AzioVoiceRecorder</c> for recordings and
    /// <c>%APPDATA%\AzioVoiceRecorder</c> for settings.
    /// </summary>
    public static AppPaths CreateDefault() => new(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), AppFolderName),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppFolderName));
}
