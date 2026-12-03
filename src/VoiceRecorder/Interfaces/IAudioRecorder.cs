using CSCore.CoreAudioAPI;
using VoiceRecorder.Filters.Interfaces;
using VoiceRecorder.Models;
using VoiceRecorder.Models.Events;

namespace VoiceRecorder.Interfaces;

/// <summary>
/// Captures from one microphone. In armed mode the device stays open between recordings, so
/// <see cref="StartRecordingAsync"/> starts instantly and includes a short pre-roll.
/// </summary>
internal interface IAudioRecorder : IDisposable
{
    /// <summary>True while the capture device is open (levels are reported even when not recording).</summary>
    bool IsArmed { get; }

    bool IsRecording { get; }

    bool IsPaused { get; }

    /// <summary>Length of audio written to the current recording (pauses excluded).</summary>
    TimeSpan RecordingDuration { get; }

    long BytesRecorded { get; }

    /// <summary>
    /// Switches to <paramref name="device"/>; the recorder takes ownership and disposes it.
    /// With <see cref="CaptureOptions.KeepArmed"/> the device is opened immediately, so device errors
    /// (in use, access denied) surface here rather than on "Start".
    /// </summary>
    Task SetDeviceAsync(MMDevice device, CaptureOptions options, CancellationToken cancellationToken = default);

    Task StartRecordingAsync(
        string outputFilePath,
        IAudioFilter? filter,
        AudioSettings? settings = null,
        CancellationToken cancellationToken = default);

    Task StopRecordingAsync(CancellationToken cancellationToken = default);

    Task PauseRecordingAsync(CancellationToken cancellationToken = default);

    Task ResumeRecordingAsync(CancellationToken cancellationToken = default);

    event EventHandler? RecordingStarted;
    event EventHandler<AudioDataEventArgs>? AudioDataAvailable;
    event EventHandler<AudioLevelEventArgs>? AudioLevelChanged;
    event EventHandler<RecordingProgressEventArgs>? RecordingProgressChanged;

    /// <summary>The device stopped unexpectedly; any recording has been finalized and the recorder is disarmed.</summary>
    event EventHandler<CaptureFailedEventArgs>? CaptureFailed;
}
