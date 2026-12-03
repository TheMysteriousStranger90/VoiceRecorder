using System.Reactive;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;
using VoiceRecorder.Logging;

namespace VoiceRecorder.Services;

/// <summary>Last-resort handlers that make sure no exception leaves the app without a log entry.</summary>
internal static class GlobalExceptionHandlers
{
    /// <summary>Process-wide handlers; call once, as early as possible.</summary>
    public static void Register(ILogger logger)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            logger.UnhandledException(e.IsTerminating, e.ExceptionObject as Exception);

        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            logger.UnobservedTaskException(e.Exception);
            e.SetObserved();
        };
    }

    /// <summary>
    /// ReactiveUI's default exception handler (passed to <c>UseReactiveUI(b => b.WithExceptionHandler(...))</c>).
    /// Without it ReactiveUI rethrows unhandled command errors on the UI thread and the app dies.
    /// </summary>
    public static IObserver<Exception> CreateReactiveExceptionHandler(ILogger logger)
        => Observer.Create<Exception>(logger.UnhandledReactiveException);

    /// <summary>
    /// UI-thread handler; call after Avalonia is initialized. The exception is logged and marked handled,
    /// so a failing UI action does not take a running recording down with the process.
    /// </summary>
    public static void RegisterUiThread(ILogger logger)
    {
        Dispatcher.UIThread.UnhandledException += (_, e) =>
        {
            logger.UnhandledUiException(e.Exception);
            e.Handled = true;
        };
    }
}
