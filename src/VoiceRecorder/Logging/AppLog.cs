using Microsoft.Extensions.Logging;

namespace VoiceRecorder.Logging;

/// <summary>Application lifecycle, navigation and unhandled-error events (event ids 1000-1099).</summary>
internal static partial class AppLog
{
    [LoggerMessage(EventId = 1001, Level = LogLevel.Information,
        Message = "AzioVoice Recorder {Version} starting on {OperatingSystem}, {Runtime}")]
    public static partial void ApplicationStarting(this ILogger logger, string version, string operatingSystem, string runtime);

    [LoggerMessage(EventId = 1002, Level = LogLevel.Information, Message = "AzioVoice Recorder stopped")]
    public static partial void ApplicationStopped(this ILogger logger);

    [LoggerMessage(EventId = 1003, Level = LogLevel.Critical, Message = "Application terminated unexpectedly")]
    public static partial void ApplicationCrashed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 1004, Level = LogLevel.Critical, Message = "Unhandled exception (terminating: {IsTerminating})")]
    public static partial void UnhandledException(this ILogger logger, bool isTerminating, Exception? exception);

    [LoggerMessage(EventId = 1005, Level = LogLevel.Error, Message = "Unobserved task exception")]
    public static partial void UnobservedTaskException(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 1006, Level = LogLevel.Error, Message = "Unhandled exception in a reactive command or pipeline")]
    public static partial void UnhandledReactiveException(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 1007, Level = LogLevel.Error, Message = "Unhandled exception on the UI thread")]
    public static partial void UnhandledUiException(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 1008, Level = LogLevel.Information, Message = "Another instance is already running, activating it")]
    public static partial void AnotherInstanceRunning(this ILogger logger);

    [LoggerMessage(EventId = 1009, Level = LogLevel.Warning, Message = "Single-instance check failed, starting anyway")]
    public static partial void SingleInstanceCheckFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 1010, Level = LogLevel.Debug, Message = "Activated the existing window (PID {ProcessId})")]
    public static partial void ExistingWindowActivated(this ILogger logger, int processId);

    [LoggerMessage(EventId = 1011, Level = LogLevel.Warning, Message = "Failed to activate the existing window")]
    public static partial void ExistingWindowActivationFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 1012, Level = LogLevel.Debug, Message = "Navigated to {Page}")]
    public static partial void Navigated(this ILogger logger, string page);

    [LoggerMessage(EventId = 1013, Level = LogLevel.Error, Message = "Failed to open page {Page}")]
    public static partial void PageCreationFailed(this ILogger logger, string page, Exception exception);

    [LoggerMessage(EventId = 1014, Level = LogLevel.Error, Message = "Error while closing the main window")]
    public static partial void WindowClosingFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 1015, Level = LogLevel.Warning, Message = "Failed to open {Target} in the shell")]
    public static partial void ShellOpenFailed(this ILogger logger, string target, Exception exception);
}
