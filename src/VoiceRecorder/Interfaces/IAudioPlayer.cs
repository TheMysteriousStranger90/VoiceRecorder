using System.Diagnostics.CodeAnalysis;
using VoiceRecorder.Models;
using VoiceRecorder.Models.Events;

namespace VoiceRecorder.Interfaces;

[SuppressMessage("Design", "CA1515:Consider making public types internal",
    Justification = "Interfaces used across assemblies")]
public interface IAudioPlayer : IDisposable
{
    float Volume { get; set; }

    /// <summary>Playback speed (0.5–2.0) without a change of pitch; applies immediately.</summary>
    double PlaybackSpeed { get; set; }

    /// <summary>Core Audio ID of the output device, or <c>null</c> for the Windows default.</summary>
    string? OutputDeviceId { get; }
    PlaybackState CurrentPlaybackState { get; }
    TimeSpan Position { get; }
    TimeSpan Duration { get; }

    /// <summary>Raised on a background thread.</summary>
    event EventHandler<PlaybackStatusEventArgs>? PlaybackStatusChanged;

    /// <summary>Raised on a background thread about ten times per second while playing.</summary>
    event EventHandler<PlaybackProgressEventArgs>? PlaybackProgressChanged;

    Task PlayFileAsync(string filePath, CancellationToken cancellationToken = default);
    Task PausePlaybackAsync(CancellationToken cancellationToken = default);
    Task ResumePlaybackAsync(CancellationToken cancellationToken = default);
    Task StopFileAsync(CancellationToken cancellationToken = default);
    Task SeekAsync(TimeSpan position, CancellationToken cancellationToken = default);

    /// <summary>
    /// Plays through the device with <paramref name="deviceId"/> (null = Windows default). A running playback
    /// moves to it at the same position; an unavailable device falls back to the default.
    /// </summary>
    Task SetOutputDeviceAsync(string? deviceId, CancellationToken cancellationToken = default);
}
