using Microsoft.Extensions.Logging;

namespace VoiceRecorder.Logging;

/// <summary>Log events of the view models (event ids 7000-7099).</summary>
internal static partial class ViewModelLog
{
    // Recording page
    [LoggerMessage(EventId = 7001, Level = LogLevel.Error, Message = "Failed to load audio devices")]
    public static partial void DeviceLoadFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 7002, Level = LogLevel.Warning, Message = "Audio device error {ErrorType}")]
    public static partial void AudioDeviceError(this ILogger logger, string errorType, Exception exception);

    [LoggerMessage(EventId = 7003, Level = LogLevel.Error, Message = "Failed to select the microphone")]
    public static partial void DeviceSelectFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 7004, Level = LogLevel.Error, Message = "Failed to start recording")]
    public static partial void RecordingStartFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 7005, Level = LogLevel.Error, Message = "Failed to {Operation} recording")]
    public static partial void RecordingOperationFailed(this ILogger logger, string operation, Exception exception);

    [LoggerMessage(EventId = 7006, Level = LogLevel.Warning, Message = "Capture failed: {Reason} (recording saved: {RecordingSaved})")]
    public static partial void CaptureFailed(this ILogger logger, string reason, bool recordingSaved);

    [LoggerMessage(EventId = 7007, Level = LogLevel.Information, Message = "No capture devices available")]
    public static partial void NoCaptureDevices(this ILogger logger);

    // Files page
    [LoggerMessage(EventId = 7020, Level = LogLevel.Information, Message = "Loaded {Count} recording(s)")]
    public static partial void FilesLoaded(this ILogger logger, int count);

    [LoggerMessage(EventId = 7021, Level = LogLevel.Error, Message = "Failed to load recordings")]
    public static partial void FilesLoadFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 7022, Level = LogLevel.Warning, Message = "Skipped an unreadable file while listing recordings")]
    public static partial void FileSkipped(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 7023, Level = LogLevel.Debug, Message = "Duration unavailable for {FilePath}")]
    public static partial void DurationUnavailable(this ILogger logger, string filePath, Exception exception);

    [LoggerMessage(EventId = 7024, Level = LogLevel.Information, Message = "Recording deleted")]
    public static partial void FileDeleted(this ILogger logger);

    [LoggerMessage(EventId = 7025, Level = LogLevel.Error, Message = "Failed to delete a recording")]
    public static partial void FileDeleteFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 7026, Level = LogLevel.Warning, Message = "Playback error: {Error}")]
    public static partial void PlaybackError(this ILogger logger, string error);

    [LoggerMessage(EventId = 7027, Level = LogLevel.Error, Message = "Failed to start playback")]
    public static partial void PlaybackStartFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 7028, Level = LogLevel.Error, Message = "Failed to create the recordings folder")]
    public static partial void RecordingsFolderCreateFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 7029, Level = LogLevel.Warning, Message = "Failed to list playback devices")]
    public static partial void OutputDevicesLoadFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 7030, Level = LogLevel.Warning, Message = "Playback speed and output device could not be saved")]
    public static partial void PlaybackPreferencesNotSaved(this ILogger logger);

    [LoggerMessage(EventId = 7031, Level = LogLevel.Warning, Message = "Failed to switch the playback output")]
    public static partial void OutputSwitchFailed(this ILogger logger, Exception exception);
}
