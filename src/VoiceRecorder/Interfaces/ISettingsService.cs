using System.Diagnostics.CodeAnalysis;
using VoiceRecorder.Models;

namespace VoiceRecorder.Interfaces;

[SuppressMessage("Design", "CA1515:Consider making public types internal",
    Justification = "Interfaces used across assemblies")]
public interface ISettingsService
{
    /// <summary>Loads the saved settings, or defaults when the file is missing, unreadable or out of range.</summary>
    AudioSettings LoadSettings();

    /// <summary>Saves <paramref name="settings"/> atomically.</summary>
    /// <returns><c>false</c> when the settings are invalid or could not be written.</returns>
    bool SaveSettings(AudioSettings settings);

    /// <summary>Raised after settings were saved successfully.</summary>
    event EventHandler? SettingsSaved;
}
