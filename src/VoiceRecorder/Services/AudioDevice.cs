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
/// from a call instead of failing application start-up. Every COM wrapper obtained here is disposed
/// before returning, except the device handed out by <see cref="SelectDeviceAsync"/>.
/// </summary>
internal sealed class AudioDevice(ILogger<AudioDevice> logger) : IAudioDevice
{
    private const int DefaultSampleRate = 44100;
    private const int DefaultChannels = 2;
    private const int ElementNotFound = unchecked((int)0x80070490);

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
            return await Task.Run(EnumerateDevices, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _deviceLock.Release();
        }
    }

    private IReadOnlyList<AudioDeviceInfo> EnumerateDevices()
    {
        var enumerator = GetEnumerator();
        var result = new List<AudioDeviceInfo>();

        try
        {
            string? defaultDeviceId = GetDefaultDeviceId(enumerator);
            using var devices = enumerator.EnumAudioEndpoints(DataFlow.Capture, DeviceState.Active);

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
                    result.Add(deviceInfo);

                    logger.DeviceFound(deviceInfo.Name, deviceInfo.IsDefault, sampleRate, channels);
                }
                catch (CoreAudioAPIException ex)
                {
                    logger.DeviceInfoFailed(ex);
                }
                finally
                {
                    device.Dispose();
                }
            }
        }
        catch (CoreAudioAPIException ex)
        {
            logger.EnumerationFailed(ex);
        }

        logger.DevicesEnumerated(result.Count);
        return result;
    }

    private string? GetDefaultDeviceId(MMDeviceEnumerator enumerator)
    {
        try
        {
            using var defaultDevice = enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Console);
            return defaultDevice.DeviceID;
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

    public async Task<MMDevice> SelectDeviceAsync(string deviceId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deviceId);
        ObjectDisposedException.ThrowIf(_disposed, this);

        await _deviceLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await Task.Run(() => OpenDevice(deviceId), cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _deviceLock.Release();
        }
    }

    private MMDevice OpenDevice(string deviceId)
    {
        var enumerator = GetEnumerator();
        MMDevice? device = null;

        try
        {
            device = enumerator.GetDevice(deviceId);
            logger.DeviceRequested(device.FriendlyName);

            ValidateDeviceState(device);

            bool isDefault = device.DeviceID == GetDefaultDeviceId(enumerator);
            logger.DeviceSelected(isDefault, device.DeviceState);

            var selected = device;
            device = null;
            return selected;
        }
        catch (CoreAudioAPIException ex) when (ex.ErrorCode == ElementNotFound)
        {
            logger.DeviceSelectionFailed(ex);
            throw new AudioDeviceException(
                AudioDeviceErrorType.DeviceNotFound,
                "The selected microphone was not found. It may have been disconnected.",
                ex);
        }
        catch (CoreAudioAPIException ex)
        {
            logger.DeviceSelectionFailed(ex);
            throw new AudioDeviceException(
                AudioDeviceErrorType.InitializationFailed,
                "Failed to access the selected microphone. Please check your audio settings.",
                ex);
        }
        finally
        {
            device?.Dispose();
        }
    }

    private static void ValidateDeviceState(MMDevice device)
    {
        if (device.DeviceState == DeviceState.Active)
        {
            return;
        }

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

    public async Task<bool> IsDeviceAvailableAsync(string deviceId, CancellationToken cancellationToken = default)
    {
        try
        {
            var devices = await GetAvailableDevicesWithInfoAsync(cancellationToken).ConfigureAwait(false);
            return devices.Any(d => d.Id == deviceId);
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
