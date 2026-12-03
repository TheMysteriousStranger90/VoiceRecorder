using Avalonia.Controls;
using VoiceRecorder.Models;
using VoiceRecorder.Models.Enums;
using VoiceRecorder.Models.Events;

namespace VoiceRecorder.Interfaces;

/// <summary>
/// System-wide hotkeys (Win32 <c>RegisterHotKey</c>) delivered to the main window, which keeps its handle
/// while hidden in the notification area. All members are called on the UI thread.
/// </summary>
internal interface IGlobalHotkeyService : IDisposable
{
    /// <summary>Raised on the UI thread when a registered hotkey is pressed, whichever app is focused.</summary>
    event EventHandler<HotkeyPressedEventArgs>? HotkeyPressed;

    /// <summary>Binds to the main window (its handle receives <c>WM_HOTKEY</c>) and registers the current hotkeys.</summary>
    IReadOnlyList<HotkeyAction> Attach(TopLevel window);

    /// <summary>
    /// Replaces the hotkeys. Returns the actions whose hotkey could not be registered (usually because
    /// another app already owns it).
    /// </summary>
    IReadOnlyList<HotkeyAction> Apply(IReadOnlyDictionary<HotkeyAction, HotkeyGesture> hotkeys);

    /// <summary>Releases the hotkeys temporarily, e.g. while the user types a new combination.</summary>
    void Suspend();

    /// <summary>Registers the hotkeys again after <see cref="Suspend"/>.</summary>
    IReadOnlyList<HotkeyAction> Resume();
}
