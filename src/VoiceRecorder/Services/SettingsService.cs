using System.Text.Json;
using VoiceRecorder.Interfaces;
using VoiceRecorder.Models;

namespace VoiceRecorder.Services;

internal sealed class SettingsService(AppPaths paths) : ISettingsService
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true
    };

    private static readonly JsonSerializerOptions DeserializerOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public AudioSettings LoadSettings()
    {
        try
        {
            if (File.Exists(paths.SettingsFilePath))
            {
                string json = File.ReadAllText(paths.SettingsFilePath);
                var settings = JsonSerializer.Deserialize<AudioSettings>(json, DeserializerOptions);

                if (settings != null && settings.IsValid())
                {
                    return settings;
                }
            }
        }
        catch (JsonException ex)
        {
            System.Diagnostics.Debug.WriteLine($"Settings JSON error: {ex.Message}");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error loading settings: {ex.Message}");
        }

        return new AudioSettings();
    }

    public void SaveSettings(AudioSettings settings)
    {
        try
        {
            if (settings.IsValid())
            {
                Directory.CreateDirectory(paths.SettingsDirectory);
                string json = JsonSerializer.Serialize(settings, SerializerOptions);
                File.WriteAllText(paths.SettingsFilePath, json);
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error saving settings: {ex.Message}");
        }
    }
}
