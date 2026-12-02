using Microsoft.Extensions.Logging;

namespace VoiceRecorder.Logging;

/// <summary>Log events of <see cref="Services.AudioPlayer"/> (event ids 4000-4099).</summary>
internal static partial class AudioPlayerLog
{
    [LoggerMessage(EventId = 4001, Level = LogLevel.Debug, Message = "WASAPI output warmed up")]
    public static partial void WasapiWarmedUp(this ILogger logger);

    [LoggerMessage(EventId = 4002, Level = LogLevel.Warning, Message = "WASAPI output warm-up failed (non-critical)")]
    public static partial void WasapiWarmUpFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 4003, Level = LogLevel.Information,
        Message = "Playback started: {SampleRate} Hz, {Channels} ch, duration {Duration}")]
    public static partial void PlaybackStarted(this ILogger logger, int sampleRate, int channels, TimeSpan duration);

    [LoggerMessage(EventId = 4004, Level = LogLevel.Debug, Message = "Playing file: {FilePath}")]
    public static partial void PlayingFile(this ILogger logger, string filePath);

    [LoggerMessage(EventId = 4005, Level = LogLevel.Warning, Message = "Playback failed: {Reason}")]
    public static partial void PlaybackFailed(this ILogger logger, string reason, Exception exception);

    [LoggerMessage(EventId = 4006, Level = LogLevel.Warning, Message = "Failed to {Operation} playback")]
    public static partial void PlaybackOperationFailed(this ILogger logger, string operation, Exception exception);

    [LoggerMessage(EventId = 4007, Level = LogLevel.Warning, Message = "Error while releasing the playback {Resource}")]
    public static partial void PlaybackCleanupFailed(this ILogger logger, string resource, Exception exception);

    [LoggerMessage(EventId = 4008, Level = LogLevel.Information, Message = "Playback stopped")]
    public static partial void PlaybackStopped(this ILogger logger);

    [LoggerMessage(EventId = 4009, Level = LogLevel.Debug, Message = "Playback speed {Speed}x requested (not implemented)")]
    public static partial void PlaybackSpeedNotImplemented(this ILogger logger, float speed);

    [LoggerMessage(EventId = 4010, Level = LogLevel.Error, Message = "Error while disposing the audio player")]
    public static partial void DisposeFailed(this ILogger logger, Exception exception);
}
