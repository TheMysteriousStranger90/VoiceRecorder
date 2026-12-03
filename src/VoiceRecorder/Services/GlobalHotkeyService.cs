using System.Runtime.InteropServices;
using Avalonia.Controls;
using Microsoft.Extensions.Logging;
using VoiceRecorder.Interfaces;
using VoiceRecorder.Logging;
using VoiceRecorder.Models;
using VoiceRecorder.Models.Enums;
using VoiceRecorder.Models.Events;

namespace VoiceRecorder.Services;

/// <summary>
/// Registers hotkeys with <c>RegisterHotKey</c> on the main window and turns <c>WM_HOTKEY</c> (seen through
/// Avalonia's WndProc hook) into <see cref="HotkeyPressed"/>. The hotkey id is the <see cref="HotkeyAction"/> value.
/// </summary>
internal sealed partial class GlobalHotkeyService(ILogger<GlobalHotkeyService> logger) : IGlobalHotkeyService
{
    private const uint WmHotkey = 0x0312;
    private const uint ModNoRepeat = 0x4000;

    private readonly Dictionary<HotkeyAction, HotkeyGesture> _desired = [];
    private readonly HashSet<HotkeyAction> _registered = [];
    private TopLevel? _window;
    private Win32Properties.CustomWndProcHookCallback? _hook;
    private IntPtr _handle;
    private bool _suspended;
    private bool _disposed;

    public event EventHandler<HotkeyPressedEventArgs>? HotkeyPressed;

    [LibraryImport("user32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [LibraryImport("user32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnregisterHotKey(IntPtr hWnd, int id);

    public IReadOnlyList<HotkeyAction> Attach(TopLevel window)
    {
        ArgumentNullException.ThrowIfNull(window);
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_window is not null)
        {
            return RegisterAll();
        }

        _handle = window.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (_handle == IntPtr.Zero)
        {
            logger.HotkeyWindowUnavailable();
            return [.. _desired.Keys];
        }

        _window = window;
        _hook = OnWindowMessage;
        Win32Properties.AddWndProcHookCallback(window, _hook);
        return RegisterAll();
    }

    public IReadOnlyList<HotkeyAction> Apply(IReadOnlyDictionary<HotkeyAction, HotkeyGesture> hotkeys)
    {
        ArgumentNullException.ThrowIfNull(hotkeys);
        ObjectDisposedException.ThrowIf(_disposed, this);

        UnregisterAll();
        _desired.Clear();
        foreach (var (action, gesture) in hotkeys)
        {
            _desired[action] = gesture;
        }

        if (_desired.Count == 0)
        {
            logger.HotkeysUnregistered("disabled");
        }

        return RegisterAll();
    }

    public void Suspend()
    {
        if (_suspended || _disposed)
        {
            return;
        }

        _suspended = true;
        UnregisterAll();
        logger.HotkeysUnregistered("editing");
    }

    public IReadOnlyList<HotkeyAction> Resume()
    {
        if (!_suspended || _disposed)
        {
            return [];
        }

        _suspended = false;
        return RegisterAll();
    }

    private List<HotkeyAction> RegisterAll()
    {
        var failed = new List<HotkeyAction>();
        if (_handle == IntPtr.Zero || _suspended)
        {
            return failed;
        }

        foreach (var (action, gesture) in _desired)
        {
            if (_registered.Contains(action))
            {
                continue;
            }

            bool registered = RegisterHotKey(_handle, (int)action, (uint)gesture.Modifiers | ModNoRepeat, (uint)gesture.VirtualKey);
            int error = registered ? 0 : Marshal.GetLastPInvokeError();
            string text = gesture.ToString();

            if (registered)
            {
                _registered.Add(action);
                logger.HotkeyRegistered(action, text);
            }
            else
            {
                logger.HotkeyRegistrationFailed(action, text, error);
                failed.Add(action);
            }
        }

        return failed;
    }

    private void UnregisterAll()
    {
        foreach (var action in _registered)
        {
            UnregisterHotKey(_handle, (int)action);
        }

        _registered.Clear();
    }

    /// <summary>Runs on the UI thread inside the window procedure.</summary>
    private IntPtr OnWindowMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey)
        {
            var action = (HotkeyAction)wParam.ToInt64();
            if (_registered.Contains(action))
            {
                handled = true;
                logger.HotkeyPressed(action);
                HotkeyPressed?.Invoke(this, new HotkeyPressedEventArgs(action));
            }
        }

        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        UnregisterAll();

        if (_window is not null && _hook is not null)
        {
            Win32Properties.RemoveWndProcHookCallback(_window, _hook);
        }

        _window = null;
        _hook = null;
    }
}
