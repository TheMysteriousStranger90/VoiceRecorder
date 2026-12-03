using Microsoft.Extensions.Logging;

namespace VoiceRecorder.Logging;

/// <summary>Log events of <see cref="Services.SettingsService"/> (event ids 6000-6099).</summary>
internal static partial class SettingsLog
{
    [LoggerMessage(EventId = 6001, Level = LogLevel.Warning, Message = "Settings file is not valid JSON, using defaults")]
    public static partial void SettingsJsonInvalid(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 6002, Level = LogLevel.Warning, Message = "Settings contain out-of-range values, using defaults")]
    public static partial void SettingsOutOfRange(this ILogger logger);

    [LoggerMessage(EventId = 6003, Level = LogLevel.Error, Message = "Failed to load settings, using defaults")]
    public static partial void SettingsLoadFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 6004, Level = LogLevel.Information,
        Message = "Settings saved: {SampleRate} Hz, {BitsPerSample} bit, {Channels} ch, {OutputFormat}, theme {Theme}")]
    public static partial void SettingsSaved(
        this ILogger logger, int sampleRate, int bitsPerSample, int channels, Models.Enums.OutputFormat outputFormat, Models.Enums.ThemeVariant theme);

    [LoggerMessage(EventId = 6005, Level = LogLevel.Warning, Message = "Refused to save out-of-range settings")]
    public static partial void SettingsRejected(this ILogger logger);

    [LoggerMessage(EventId = 6006, Level = LogLevel.Error, Message = "Failed to save settings")]
    public static partial void SettingsSaveFailed(this ILogger logger, Exception exception);
}
