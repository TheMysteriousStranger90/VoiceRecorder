using System.Text.Json;
using Microsoft.Extensions.Logging;
using VoiceRecorder.Interfaces;
using VoiceRecorder.Logging;
using VoiceRecorder.Models;

namespace VoiceRecorder.Services;

internal sealed class SettingsService(AppPaths paths, ILogger<SettingsService> logger) : ISettingsService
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

                logger.SettingsOutOfRange();
            }
        }
        catch (JsonException ex)
        {
            logger.SettingsJsonInvalid(ex);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.SettingsLoadFailed(ex);
        }

        return new AudioSettings();
    }

    public event EventHandler? SettingsSaved;

    public bool SaveSettings(AudioSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (!settings.IsValid())
        {
            logger.SettingsRejected();
            return false;
        }

        string tempPath = paths.SettingsFilePath + ".tmp";
        try
        {
            Directory.CreateDirectory(paths.SettingsDirectory);
            string json = JsonSerializer.Serialize(settings, SerializerOptions);

            // Write next to the target and swap, so a crash mid-write never leaves a truncated settings.json.
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, paths.SettingsFilePath, overwrite: true);

            logger.SettingsSaved(
                settings.SampleRate,
                settings.BitsPerSample,
                settings.Channels,
                settings.OutputFormat,
                settings.Theme);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.SettingsSaveFailed(ex);
            TryDelete(tempPath);
            return false;
        }

        SettingsSaved?.Invoke(this, EventArgs.Empty);
        return true;
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort: a stale .tmp file is overwritten by the next save.
        }
    }
}
