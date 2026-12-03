namespace VoiceRecorder.Models.Enums;

/// <summary>Modifier keys of a global hotkey; the values are the Win32 <c>MOD_*</c> flags of <c>RegisterHotKey</c>.</summary>
[Flags]
internal enum HotkeyModifiers
{
    None = 0,
    Alt = 0x1,
    Control = 0x2,
    Shift = 0x4,
    Win = 0x8
}
