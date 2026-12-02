using Microsoft.Extensions.Logging;

namespace VoiceRecorder.Logging;

/// <summary>Log events of <see cref="Services.AudioDevice"/> (event ids 2000-2099).</summary>
internal static partial class AudioDeviceLog
{
    [LoggerMessage(EventId = 2001, Level = LogLevel.Error, Message = "Failed to initialize the Core Audio device enumerator")]
    public static partial void EnumeratorInitializationFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 2002, Level = LogLevel.Warning, Message = "Device change notifications are unavailable")]
    public static partial void NotificationsUnavailable(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 2003, Level = LogLevel.Information, Message = "Capture device {Change}: {DeviceId}")]
    public static partial void DeviceNotification(this ILogger logger, string change, string deviceId);

    [LoggerMessage(EventId = 2014, Level = LogLevel.Information, Message = "Capture device state changed to {State}: {DeviceId}")]
    public static partial void DeviceStateChanged(this ILogger logger, CSCore.CoreAudioAPI.DeviceState state, string deviceId);

    [LoggerMessage(EventId = 2004, Level = LogLevel.Information, Message = "Found {Count} active capture device(s)")]
    public static partial void DevicesEnumerated(this ILogger logger, int count);

    [LoggerMessage(EventId = 2005, Level = LogLevel.Debug,
        Message = "Device {DeviceName}: default {IsDefault}, {SampleRate} Hz, {Channels} ch")]
    public static partial void DeviceFound(this ILogger logger, string deviceName, bool isDefault, int sampleRate, int channels);

    [LoggerMessage(EventId = 2006, Level = LogLevel.Warning, Message = "Failed to read capture device properties")]
    public static partial void DeviceInfoFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 2007, Level = LogLevel.Error, Message = "Failed to enumerate capture devices")]
    public static partial void EnumerationFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 2008, Level = LogLevel.Debug, Message = "No default capture device")]
    public static partial void NoDefaultDevice(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 2009, Level = LogLevel.Debug, Message = "Mix format unavailable, using defaults")]
    public static partial void MixFormatUnavailable(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 2010, Level = LogLevel.Warning, Message = "Requested capture device is not among {Count} active device(s)")]
    public static partial void DeviceNotFound(this ILogger logger, int count);

    [LoggerMessage(EventId = 2011, Level = LogLevel.Debug, Message = "Requested capture device: {DeviceName}")]
    public static partial void DeviceRequested(this ILogger logger, string deviceName);

    [LoggerMessage(EventId = 2012, Level = LogLevel.Information,
        Message = "Capture device selected (default {IsDefault}, state {State})")]
    public static partial void DeviceSelected(this ILogger logger, bool isDefault, CSCore.CoreAudioAPI.DeviceState state);

    [LoggerMessage(EventId = 2013, Level = LogLevel.Error, Message = "Failed to select capture device")]
    public static partial void DeviceSelectionFailed(this ILogger logger, Exception exception);
}
