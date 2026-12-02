using CSCore.CoreAudioAPI;
using Microsoft.Extensions.Logging;
using VoiceRecorder.Exceptions;
using VoiceRecorder.Interfaces;
using VoiceRecorder.Logging;
using VoiceRecorder.Models;
using VoiceRecorder.Models.Enums;
using VoiceRecorder.Models.Events;

namespace VoiceRecorder.Services;

/// <summary>
/// Capture device enumeration and change notifications. The Core Audio enumerator is created
/// lazily on first use, so a broken audio stack surfaces as an <see cref="AudioDeviceException"/>
/// from a call instead of failing application start-up.
/// </summary>
internal sealed class AudioDevice(ILogger<AudioDevice> logger) : IAudioDevice
{
    private const int DefaultSampleRate = 44100;
    private const int DefaultChannels = 2;

    private readonly SemaphoreSlim _deviceLock = new(1, 1);
    private MMDeviceEnumerator? _enumerator;
    private MMNotificationClient? _notificationClient;
    private bool _disposed;

    public event EventHandler<AudioDeviceChangedEventArgs>? DeviceChanged;
    public event EventHandler<AudioDeviceChangedEventArgs>? DeviceRemoved;
    public event EventHandler<AudioDeviceChangedEventArgs>? DefaultDeviceChanged;

    /// <summary>Returns the enumerator, creating it on first use. Call while holding <see cref="_deviceLock"/>.</summary>
    private MMDeviceEnumerator GetEnumerator()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_enumerator != null)
        {
            return _enumerator;
        }

        try
        {
            _enumerator = new MMDeviceEnumerator();
        }
        catch (CoreAudioAPIException ex)
        {
            logger.EnumeratorInitializationFailed(ex);
            throw new AudioDeviceException(
                AudioDeviceErrorType.InitializationFailed,
                "Failed to initialize audio device enumerator. Please check your audio drivers.",
                ex);
        }

        InitializeDeviceNotifications(_enumerator);
        return _enumerator;
    }

    private void InitializeDeviceNotifications(MMDeviceEnumerator enumerator)
    {
        try
        {
            _notificationClient = new MMNotificationClient(enumerator);
            _notificationClient.DeviceAdded += OnDeviceAdded;
            _notificationClient.DeviceRemoved += OnDeviceRemoved;
            _notificationClient.DeviceStateChanged += OnDeviceStateChanged;
            _notificationClient.DefaultDeviceChanged += OnDefaultDeviceChanged;
        }
        catch (Exception ex)
        {
            logger.NotificationsUnavailable(ex);
        }
    }

    private void OnDeviceAdded(object? sender, DeviceNotificationEventArgs e)
    {
        logger.DeviceNotification("added", e.DeviceId);
        DeviceChanged?.Invoke(this, new AudioDeviceChangedEventArgs(e.DeviceId, AudioDeviceChangeType.Added));
    }

    private void OnDeviceRemoved(object? sender, DeviceNotificationEventArgs e)
    {
        logger.DeviceNotification("removed", e.DeviceId);
        DeviceRemoved?.Invoke(this, new AudioDeviceChangedEventArgs(e.DeviceId, AudioDeviceChangeType.Removed));
    }

    private void OnDeviceStateChanged(object? sender, DeviceStateChangedEventArgs e)
    {
        logger.DeviceStateChanged(e.DeviceState, e.DeviceId);
        DeviceChanged?.Invoke(this, new AudioDeviceChangedEventArgs(e.DeviceId, AudioDeviceChangeType.StateChanged));
    }

    private void OnDefaultDeviceChanged(object? sender, DefaultDeviceChangedEventArgs e)
    {
        if (e.DataFlow == DataFlow.Capture)
        {
            logger.DeviceNotification("became default", e.DeviceId);
            DefaultDeviceChanged?.Invoke(this,
                new AudioDeviceChangedEventArgs(e.DeviceId, AudioDeviceChangeType.DefaultChanged));
        }
    }

    public async Task<IReadOnlyList<AudioDeviceInfo>> GetAvailableDevicesWithInfoAsync(
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        await _deviceLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await Task.Run(() =>
            {
                var enumerator = GetEnumerator();
                var deviceInfoList = new List<AudioDeviceInfo>();

                try
                {
                    var devices = enumerator
                        .EnumAudioEndpoints(DataFlow.Capture, DeviceState.Active)
                        .ToList();

                    string? defaultDeviceId = GetDefaultDeviceId(enumerator);

                    foreach (var device in devices)
                    {
                        try
                        {
                            var (sampleRate, channels) = GetMixFormat(device);
                            var deviceInfo = new AudioDeviceInfo
                            {
                                Id = device.DeviceID,
                                Name = device.FriendlyName,
                                State = device.DeviceState,
                                IsDefault = device.DeviceID == defaultDeviceId,
                                SampleRate = sampleRate,
                                Channels = channels
                            };
                            deviceInfoList.Add(deviceInfo);

                            logger.DeviceFound(deviceInfo.Name, deviceInfo.IsDefault, sampleRate, channels);
                        }
                        catch (Exception ex)
                        {
                            logger.DeviceInfoFailed(ex);
                        }
                    }
                }
                catch (CoreAudioAPIException ex)
                {
                    logger.EnumerationFailed(ex);
                }

                logger.DevicesEnumerated(deviceInfoList.Count);
                return (IReadOnlyList<AudioDeviceInfo>)deviceInfoList;
            }, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _deviceLock.Release();
        }
    }

    private string? GetDefaultDeviceId(MMDeviceEnumerator enumerator)
    {
        try
        {
            return enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Console).DeviceID;
        }
        catch (CoreAudioAPIException ex)
        {
            logger.NoDefaultDevice(ex);
            return null;
        }
    }

    private (int SampleRate, int Channels) GetMixFormat(MMDevice device)
    {
        try
        {
            using var audioClient = AudioClient.FromMMDevice(device);
            var format = audioClient.GetMixFormat();
            return (format.SampleRate, format.Channels);
        }
        catch (Exception ex)
        {
            logger.MixFormatUnavailable(ex);
            return (DefaultSampleRate, DefaultChannels);
        }
    }

    public async Task<IReadOnlyList<string>> GetAvailableDevicesAsync(CancellationToken cancellationToken = default)
    {
        var devices = await GetAvailableDevicesWithInfoAsync(cancellationToken).ConfigureAwait(false);
        return [.. devices.Select(d => d.Name)];
    }

    public async Task<string?> GetDefaultDeviceNameAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        await _deviceLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await Task.Run(() =>
            {
                try
                {
                    return GetEnumerator().GetDefaultAudioEndpoint(DataFlow.Capture, Role.Console).FriendlyName;
                }
                catch (CoreAudioAPIException ex)
                {
                    logger.NoDefaultDevice(ex);
                    return null;
                }
            }, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _deviceLock.Release();
        }
    }

    public async Task<MMDevice> SelectDeviceAsync(string deviceName, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deviceName);
        ObjectDisposedException.ThrowIf(_disposed, this);

        await _deviceLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await Task.Run(() =>
            {
                logger.DeviceRequested(deviceName);

                try
                {
                    var enumerator = GetEnumerator();
                    var devices = enumerator
                        .EnumAudioEndpoints(DataFlow.Capture, DeviceState.Active)
                        .ToList();

                    var device = devices.FirstOrDefault(d => d.FriendlyName == deviceName);

                    if (device == null)
                    {
                        logger.DeviceNotFound(devices.Count);
                        throw new AudioDeviceException(
                            AudioDeviceErrorType.DeviceNotFound,
                            $"Microphone '{deviceName}' not found. It may have been disconnected.");
                    }

                    ValidateDeviceState(device);

                    bool isDefault = device.DeviceID == GetDefaultDeviceId(enumerator);
                    logger.DeviceSelected(isDefault, device.DeviceState);
                    return device;
                }
                catch (CoreAudioAPIException ex)
                {
                    logger.DeviceSelectionFailed(ex);
                    throw new AudioDeviceException(
                        AudioDeviceErrorType.InitializationFailed,
                        $"Failed to access microphone '{deviceName}'. Please check your audio settings.",
                        ex);
                }
            }, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _deviceLock.Release();
        }
    }

    private static void ValidateDeviceState(MMDevice device)
    {
        if (device.DeviceState != DeviceState.Active)
        {
            var (errorType, message) = device.DeviceState switch
            {
                DeviceState.Disabled => (
                    AudioDeviceErrorType.DeviceDisabled,
                    $"Microphone '{device.FriendlyName}' is disabled. Enable it in Windows Sound Settings."),
                DeviceState.NotPresent => (
                    AudioDeviceErrorType.DeviceNotFound,
                    $"Microphone '{device.FriendlyName}' is not connected."),
                DeviceState.UnPlugged => (
                    AudioDeviceErrorType.DeviceNotFound,
                    $"Microphone '{device.FriendlyName}' is unplugged."),
                _ => (
                    AudioDeviceErrorType.Unknown,
                    $"Microphone '{device.FriendlyName}' is unavailable (State: {device.DeviceState}).")
            };

            throw new AudioDeviceException(errorType, message);
        }
    }

    public async Task<bool> IsDeviceAvailableAsync(string deviceName, CancellationToken cancellationToken = default)
    {
        try
        {
            var devices = await GetAvailableDevicesAsync(cancellationToken).ConfigureAwait(false);
            return devices.Contains(deviceName);
        }
        catch (AudioDeviceException)
        {
            return false;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        if (_notificationClient != null)
        {
            _notificationClient.DeviceAdded -= OnDeviceAdded;
            _notificationClient.DeviceRemoved -= OnDeviceRemoved;
            _notificationClient.DeviceStateChanged -= OnDeviceStateChanged;
            _notificationClient.DefaultDeviceChanged -= OnDefaultDeviceChanged;
            _notificationClient.Dispose();
            _notificationClient = null;
        }

        _enumerator?.Dispose();
        _enumerator = null;
        _deviceLock.Dispose();

        _disposed = true;
    }
}
