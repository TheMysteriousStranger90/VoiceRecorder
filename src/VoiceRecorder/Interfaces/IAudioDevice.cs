using CSCore.CoreAudioAPI;
using VoiceRecorder.Models;
using VoiceRecorder.Models.Events;

namespace VoiceRecorder.Interfaces;

/// <summary>Capture device enumeration and change notifications. Devices are identified by their Core Audio ID.</summary>
internal interface IAudioDevice : IDisposable
{
    /// <summary>Active capture devices with their mix format; the default device is flagged.</summary>
    Task<IReadOnlyList<AudioDeviceInfo>> GetAvailableDevicesWithInfoAsync(CancellationToken cancellationToken = default);

    /// <summary>Opens the active device with <paramref name="deviceId"/>. The caller owns (and disposes) the result.</summary>
    Task<MMDevice> SelectDeviceAsync(string deviceId, CancellationToken cancellationToken = default);

    /// <summary>Active playback (render) devices; the default device is flagged.</summary>
    Task<IReadOnlyList<AudioDeviceInfo>> GetPlaybackDevicesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens the active playback device with <paramref name="deviceId"/>. The caller owns (and disposes) the result.
    /// Throws <see cref="Exceptions.AudioDeviceException"/> when it is missing or unavailable.
    /// </summary>
    Task<MMDevice> OpenPlaybackDeviceAsync(string deviceId, CancellationToken cancellationToken = default);

    Task<bool> IsDeviceAvailableAsync(string deviceId, CancellationToken cancellationToken = default);

    event EventHandler<AudioDeviceChangedEventArgs>? DeviceChanged;
    event EventHandler<AudioDeviceChangedEventArgs>? DeviceRemoved;
    event EventHandler<AudioDeviceChangedEventArgs>? DefaultDeviceChanged;
}
