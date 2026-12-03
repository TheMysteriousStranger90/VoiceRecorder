using VoiceRecorder.Models.Enums;

namespace VoiceRecorder.Models.Events;

internal sealed class HotkeyPressedEventArgs(HotkeyAction action) : EventArgs
{
    public HotkeyAction Action { get; } = action;
}
