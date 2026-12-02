using Microsoft.Extensions.Logging;

namespace VoiceRecorder.Logging;

/// <summary>Log events of <see cref="Services.AudioRecorder"/> (event ids 3000-3099).</summary>
internal static partial class AudioRecorderLog
{
    [LoggerMessage(EventId = 3001, Level = LogLevel.Debug, Message = "Capture device set: {DeviceName}")]
    public static partial void DeviceSet(this ILogger logger, string deviceName);

    [LoggerMessage(EventId = 3002, Level = LogLevel.Information,
        Message = "Capture initialized: {SampleRate} Hz, {BitsPerSample} bit, {Channels} ch, {Encoding}")]
    public static partial void CaptureInitialized(
        this ILogger logger, int sampleRate, int bitsPerSample, int channels, CSCore.AudioEncoding encoding);

    [LoggerMessage(EventId = 3003, Level = LogLevel.Information,
        Message = "Recording started: {SampleRate} Hz, {BitsPerSample} bit, {Channels} ch, format {OutputFormat}, filter {Filter}")]
    public static partial void RecordingStarted(
        this ILogger logger, int sampleRate, int bitsPerSample, int channels, Models.Enums.OutputFormat outputFormat, string filter);

    [LoggerMessage(EventId = 3004, Level = LogLevel.Debug, Message = "Recording file: {FilePath}")]
    public static partial void RecordingFile(this ILogger logger, string filePath);

    [LoggerMessage(EventId = 3005, Level = LogLevel.Warning,
        Message = "No capture data after {WaitedMs} ms, recording starts anyway")]
    public static partial void CaptureReadyTimeout(this ILogger logger, int waitedMs);

    [LoggerMessage(EventId = 3006, Level = LogLevel.Information, Message = "First capture data after {WaitedMs} ms")]
    public static partial void CaptureReady(this ILogger logger, int waitedMs);

    [LoggerMessage(EventId = 3007, Level = LogLevel.Debug, Message = "Flushed {Bytes} bytes from the pre-roll buffer")]
    public static partial void PreRollFlushed(this ILogger logger, int bytes);

    [LoggerMessage(EventId = 3008, Level = LogLevel.Error, Message = "Failed to flush the pre-roll buffer")]
    public static partial void PreRollFlushFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 3009, Level = LogLevel.Debug, Message = "Filter chain primed with {Reads} buffer reads")]
    public static partial void FilterChainPrimed(this ILogger logger, int reads);

    [LoggerMessage(EventId = 3010, Level = LogLevel.Warning, Message = "Failed to prime the filter chain")]
    public static partial void FilterChainPrimeFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 3011, Level = LogLevel.Information,
        Message = "{Encoder} encoder created: {SampleRate} Hz, {Channels} ch, {BitsPerSample} bit")]
    public static partial void EncoderCreated(
        this ILogger logger, string encoder, int sampleRate, int channels, int bitsPerSample);

    [LoggerMessage(EventId = 3012, Level = LogLevel.Error, Message = "Failed to create the {Encoder} encoder")]
    public static partial void EncoderCreationFailed(this ILogger logger, string encoder, Exception exception);

    [LoggerMessage(EventId = 3013, Level = LogLevel.Information, Message = "Filter applied: {Filter}")]
    public static partial void FilterApplied(this ILogger logger, string filter);

    [LoggerMessage(EventId = 3014, Level = LogLevel.Warning,
        Message = "Failed to apply filter {Filter}, recording continues without it")]
    public static partial void FilterApplyFailed(this ILogger logger, string filter, Exception exception);

    [LoggerMessage(EventId = 3015, Level = LogLevel.Debug,
        Message = "Output settings applied: {SampleRate} Hz, {BitsPerSample} bit, {Channels} ch")]
    public static partial void SettingsApplied(this ILogger logger, int sampleRate, int bitsPerSample, int channels);

    [LoggerMessage(EventId = 3016, Level = LogLevel.Error, Message = "Failed to apply output settings")]
    public static partial void SettingsApplyFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 3017, Level = LogLevel.Debug,
        Message = "Preparing source for {Encoder}: {SampleRate} Hz, {Channels} ch, {BitsPerSample} bit")]
    public static partial void EncoderSourceFormat(
        this ILogger logger, string encoder, int sampleRate, int channels, int bitsPerSample);

    [LoggerMessage(EventId = 3018, Level = LogLevel.Debug,
        Message = "Converting {Property} for the encoder: {From} -> {To}")]
    public static partial void EncoderConversion(this ILogger logger, string property, int from, int to);

    [LoggerMessage(EventId = 3019, Level = LogLevel.Error, Message = "Failed to prepare the source for {Encoder}")]
    public static partial void EncoderSourcePreparationFailed(this ILogger logger, string encoder, Exception exception);

    [LoggerMessage(EventId = 3020, Level = LogLevel.Error, Message = "Failed to process captured audio")]
    public static partial void CaptureDataProcessingFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 3021, Level = LogLevel.Error, Message = "Failed to compute audio levels")]
    public static partial void AudioLevelProcessingFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 3022, Level = LogLevel.Warning, Message = "Failed to stop audio capture")]
    public static partial void CaptureStopFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 3023, Level = LogLevel.Information,
        Message = "Recording stopped: duration {Duration}, {Bytes} bytes")]
    public static partial void RecordingStopped(this ILogger logger, TimeSpan duration, long bytes);

    [LoggerMessage(EventId = 3024, Level = LogLevel.Information, Message = "Recording paused")]
    public static partial void RecordingPaused(this ILogger logger);

    [LoggerMessage(EventId = 3025, Level = LogLevel.Information, Message = "Recording resumed")]
    public static partial void RecordingResumed(this ILogger logger);

    [LoggerMessage(EventId = 3026, Level = LogLevel.Error, Message = "Failed to finalize the output file")]
    public static partial void WriterDisposeFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 3027, Level = LogLevel.Error,
        Message = "Core Audio error 0x{ErrorCode:X8} while starting capture")]
    public static partial void CoreAudioError(this ILogger logger, int errorCode, Exception exception);

    [LoggerMessage(EventId = 3028, Level = LogLevel.Error, Message = "Failed to start recording")]
    public static partial void StartFailed(this ILogger logger, Exception exception);
}
