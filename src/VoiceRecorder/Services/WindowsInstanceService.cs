using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using VoiceRecorder.Logging;

namespace VoiceRecorder.Services;

/// <summary>
/// Single-instance guard. A second start signals the running instance through a named event, which then
/// shows its window, also when it is hidden in the notification area (a hidden window has no
/// <c>MainWindowHandle</c>, so activating it by handle would not work).
/// </summary>
internal sealed partial class WindowsInstanceService(ILogger<WindowsInstanceService> logger) : IDisposable
{
    private const string MutexName = "Global\\AzioVoiceRecorder_SingleInstance";
    private const string ShowEventName = "Local\\AzioVoiceRecorder_ShowWindow";

    private Mutex? _mutex;
    private EventWaitHandle? _showEvent;
    private RegisteredWaitHandle? _showWait;
    private bool _disposed;
    private bool _ownsMutex;

    /// <summary>Another start of the app asked this instance to show its window. Raised on a thread-pool thread.</summary>
    public event EventHandler? ShowRequested;

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial IntPtr FindWindowW(string? lpClassName, string? lpWindowName);

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(IntPtr hWnd);

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsIconic(IntPtr hWnd);

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AllowSetForegroundWindow(int dwProcessId);

    private const int SW_RESTORE = 9;
    private const int ASFW_ANY = -1;

    public bool TryStart()
    {
        try
        {
            _mutex = new Mutex(true, MutexName, out _ownsMutex);

            if (!_ownsMutex)
            {
                logger.AnotherInstanceRunning();
                AllowSetForegroundWindow(ASFW_ANY);
                if (!SignalRunningInstance())
                {
                    ActivateExistingWindow();
                }

                return false;
            }

            _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or WaitHandleCannotBeOpenedException)
        {
            logger.SingleInstanceCheckFailed(ex);
            return true;
        }
    }

    /// <summary>Starts raising <see cref="ShowRequested"/> when another start signals this instance.</summary>
    public void ListenForShowRequests()
    {
        if (_showEvent is null || _showWait is not null)
        {
            return;
        }

        _showWait = ThreadPool.RegisterWaitForSingleObject(
            _showEvent,
            (_, _) =>
            {
                logger.ShowRequestReceived();
                ShowRequested?.Invoke(this, EventArgs.Empty);
            },
            state: null,
            Timeout.Infinite,
            executeOnlyOnce: false);
    }

    /// <summary>Second instance: asks the running one to show itself. False when it predates the show event.</summary>
    private bool SignalRunningInstance()
    {
        if (!EventWaitHandle.TryOpenExisting(ShowEventName, out var showEvent))
        {
            return false;
        }

        using (showEvent)
        {
            showEvent.Set();
        }

        logger.ShowRequestSent();
        return true;
    }

    private void ActivateExistingWindow()
    {
        try
        {
            var currentProcessName = Process.GetCurrentProcess().ProcessName;
            var processes = Process.GetProcessesByName(currentProcessName);

            foreach (var process in processes)
            {
                try
                {
                    if (process.Id == Environment.ProcessId)
                    {
                        continue;
                    }

                    var hWnd = process.MainWindowHandle;
                    if (hWnd != IntPtr.Zero)
                    {
                        if (IsIconic(hWnd))
                        {
                            ShowWindow(hWnd, SW_RESTORE);
                        }

                        SetForegroundWindow(hWnd);

                        logger.ExistingWindowActivated(process.Id);
                        break;
                    }
                }
                finally
                {
                    process.Dispose();
                }
            }
        }
        catch (Exception ex)
        {
            logger.ExistingWindowActivationFailed(ex);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            if (_ownsMutex && _mutex != null)
            {
                _mutex.ReleaseMutex();
            }
        }
        catch (ApplicationException)
        {
            // Mutex has already been released or not owned
        }
        finally
        {
            _showWait?.Unregister(null);
            _showWait = null;
            _showEvent?.Dispose();
            _showEvent = null;
            _mutex?.Dispose();
            _mutex = null;
            _disposed = true;
        }
    }
}
