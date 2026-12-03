using CSCore;
using Microsoft.Extensions.Logging;
using VoiceRecorder.Models.Enums;

namespace VoiceRecorder.Logging;

/// <summary>Log events of <see cref="Services.AudioRecorder"/> and <see cref="Services.RecordingSession"/> (event ids 3000-3099).</summary>
internal static partial class AudioRecorderLog
{
    [LoggerMessage(EventId = 3001, Level = LogLevel.Debug, Message = "Capture device set: {DeviceName}")]
    public static partial void DeviceSet(this ILogger logger, string deviceName);

    [LoggerMessage(EventId = 3002, Level = LogLevel.Information,
        Message = "Microphone armed: {SampleRate} Hz, {BitsPerSample} bit, {Channels} ch, {Encoding}, pre-roll {PreRollMs} ms")]
    public static partial void CaptureArmed(
        this ILogger logger, int sampleRate, int bitsPerSample, int channels, AudioEncoding encoding, int preRollMs);

    [LoggerMessage(EventId = 3003, Level = LogLevel.Information,
        Message = "Recording started: {SampleRate} Hz, {BitsPerSample} bit, {Channels} ch, format {OutputFormat}, filter {Filter}, pre-roll {PreRollBytes} bytes")]
    public static partial void RecordingStarted(
        this ILogger logger, int sampleRate, int bitsPerSample, int channels, OutputFormat outputFormat, string filter, int preRollBytes);

    [LoggerMessage(EventId = 3004, Level = LogLevel.Debug, Message = "Recording file: {FilePath}")]
    public static partial void RecordingFile(this ILogger logger, string filePath);

    [LoggerMessage(EventId = 3005, Level = LogLevel.Warning,
        Message = "No capture data within {TimeoutMs} ms of opening the microphone, recording starts anyway")]
    public static partial void CaptureReadyTimeout(this ILogger logger, int timeoutMs);

    [LoggerMessage(EventId = 3006, Level = LogLevel.Information, Message = "Microphone released")]
    public static partial void CaptureDisarmed(this ILogger logger);

    [LoggerMessage(EventId = 3007, Level = LogLevel.Warning, Message = "Capture device stopped unexpectedly")]
    public static partial void CaptureLost(this ILogger logger, Exception? exception);

    [LoggerMessage(EventId = 3008, Level = LogLevel.Error, Message = "Writing the recording failed, recording stopped")]
    public static partial void RecordingWriteFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 3011, Level = LogLevel.Information,
        Message = "{Encoder} encoder created: {SampleRate} Hz, {Channels} ch, {BitsPerSample} bit, {BitrateKbps} kbps")]
    public static partial void EncoderCreated(
        this ILogger logger, string encoder, int sampleRate, int channels, int bitsPerSample, int bitrateKbps);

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
        this ILogger logger, OutputFormat encoder, int sampleRate, int channels, int bitsPerSample);

    [LoggerMessage(EventId = 3018, Level = LogLevel.Debug,
        Message = "Converting {Property} for the encoder: {From} -> {To}")]
    public static partial void EncoderConversion(this ILogger logger, string property, int from, int to);

    [LoggerMessage(EventId = 3019, Level = LogLevel.Error, Message = "Failed to prepare the source for {Encoder}")]
    public static partial void EncoderSourcePreparationFailed(this ILogger logger, OutputFormat encoder, Exception exception);

    [LoggerMessage(EventId = 3020, Level = LogLevel.Error, Message = "Failed to process captured audio")]
    public static partial void CaptureDataProcessingFailed(this ILogger logger, Exception exception);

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
        Message = "Core Audio error 0x{ErrorCode:X8} while opening the microphone")]
    public static partial void CoreAudioError(this ILogger logger, int errorCode, Exception exception);

    [LoggerMessage(EventId = 3028, Level = LogLevel.Error, Message = "Failed to start recording")]
    public static partial void StartFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 3030, Level = LogLevel.Information,
        Message = "Voice processing applied: noise suppression {NoiseSuppression}, AGC {AutomaticGainControl} (22.05 kHz mono)")]
    public static partial void VoiceProcessingApplied(this ILogger logger, bool noiseSuppression, bool automaticGainControl);

    [LoggerMessage(EventId = 3031, Level = LogLevel.Warning,
        Message = "Voice Capture DSP unavailable, recording continues without noise suppression / AGC")]
    public static partial void VoiceProcessingUnavailable(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 3032, Level = LogLevel.Information, Message = "Noise gate applied at {ThresholdDb} dBFS")]
    public static partial void NoiseGateApplied(this ILogger logger, float thresholdDb);

    [LoggerMessage(EventId = 3029, Level = LogLevel.Error, Message = "Failed to re-arm after the capture device stopped")]
    public static partial void DisarmAfterFailureFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 3033, Level = LogLevel.Information,
        Message = "System audio capture started: {SampleRate} Hz, {Channels} ch, mixed at {TargetSampleRate} Hz")]
    public static partial void SystemAudioStarted(this ILogger logger, int sampleRate, int channels, int targetSampleRate);

    [LoggerMessage(EventId = 3034, Level = LogLevel.Debug, Message = "System audio capture stopped")]
    public static partial void SystemAudioStopped(this ILogger logger);

    [LoggerMessage(EventId = 3035, Level = LogLevel.Warning, Message = "System audio capture failed; the rest of the recording continues")]
    public static partial void SystemAudioFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 3036, Level = LogLevel.Warning, Message = "System audio is unavailable (no output device?); recording the microphone only")]
    public static partial void SystemAudioUnavailable(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 3037, Level = LogLevel.Information,
        Message = "Recording system audio ({Mode}); voice processing is not applied to the mix")]
    public static partial void SystemAudioMode(this ILogger logger, VoiceRecorder.Models.Enums.SystemAudioMode mode);
}
