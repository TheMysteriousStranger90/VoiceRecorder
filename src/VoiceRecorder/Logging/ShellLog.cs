using Microsoft.Extensions.Logging;
using VoiceRecorder.Models.Enums;

namespace VoiceRecorder.Logging;

/// <summary>Log events of the tray, global hotkeys and window activation (event ids 10000-10099).</summary>
internal static partial class ShellLog
{
    [LoggerMessage(EventId = 10001, Level = LogLevel.Information, Message = "Global hotkey {Action} registered: {Gesture}")]
    public static partial void HotkeyRegistered(this ILogger logger, HotkeyAction action, string gesture);

    [LoggerMessage(EventId = 10002, Level = LogLevel.Warning,
        Message = "Global hotkey {Action} ({Gesture}) could not be registered, Win32 error {Error}")]
    public static partial void HotkeyRegistrationFailed(this ILogger logger, HotkeyAction action, string gesture, int error);

    [LoggerMessage(EventId = 10003, Level = LogLevel.Debug, Message = "Global hotkey pressed: {Action}")]
    public static partial void HotkeyPressed(this ILogger logger, HotkeyAction action);

    [LoggerMessage(EventId = 10004, Level = LogLevel.Information, Message = "Global hotkeys unregistered ({Reason})")]
    public static partial void HotkeysUnregistered(this ILogger logger, string reason);

    [LoggerMessage(EventId = 10005, Level = LogLevel.Information, Message = "Window hidden to the notification area")]
    public static partial void WindowHiddenToTray(this ILogger logger);

    [LoggerMessage(EventId = 10006, Level = LogLevel.Information, Message = "Another instance asked to show the window")]
    public static partial void ShowRequestReceived(this ILogger logger);

    [LoggerMessage(EventId = 10007, Level = LogLevel.Information, Message = "Signalled the running instance to show its window")]
    public static partial void ShowRequestSent(this ILogger logger);

    [LoggerMessage(EventId = 10008, Level = LogLevel.Information, Message = "Exit requested from the tray menu")]
    public static partial void TrayExitRequested(this ILogger logger);

    [LoggerMessage(EventId = 10009, Level = LogLevel.Warning, Message = "Global hotkeys are unavailable: no window handle")]
    public static partial void HotkeyWindowUnavailable(this ILogger logger);

    [LoggerMessage(EventId = 10010, Level = LogLevel.Warning, Message = "Tray command {Command} failed")]
    public static partial void TrayCommandFailed(this ILogger logger, string command, Exception exception);
}
