using System.Globalization;
using System.Text;
using VoiceRecorder.Models.Enums;

namespace VoiceRecorder.Models;

/// <summary>
/// A global hotkey such as <c>Ctrl+Alt+R</c>: modifiers plus one key (A–Z, 0–9, F1–F24 or a few named keys).
/// At least one of Ctrl, Alt or Win is required, so a hotkey never swallows ordinary typing.
/// </summary>
/// <param name="Modifiers">Modifier keys.</param>
/// <param name="Key">Canonical key name, as shown to the user ("R", "5", "F9", "Space").</param>
/// <param name="VirtualKey">Win32 virtual-key code for <c>RegisterHotKey</c>.</param>
internal sealed record HotkeyGesture(HotkeyModifiers Modifiers, string Key, int VirtualKey)
{
    public const HotkeyModifiers RequiredModifiers = HotkeyModifiers.Control | HotkeyModifiers.Alt | HotkeyModifiers.Win;

    public static HotkeyGesture DefaultStartStop { get; } = new(HotkeyModifiers.Control | HotkeyModifiers.Alt, "R", 'R');

    public static HotkeyGesture DefaultPauseResume { get; } = new(HotkeyModifiers.Control | HotkeyModifiers.Alt, "P", 'P');

    private static readonly Dictionary<string, (string Name, int VirtualKey)> NamedKeys =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["Space"] = ("Space", 0x20),
            ["PageUp"] = ("PageUp", 0x21),
            ["Prior"] = ("PageUp", 0x21),
            ["PageDown"] = ("PageDown", 0x22),
            ["Next"] = ("PageDown", 0x22),
            ["End"] = ("End", 0x23),
            ["Home"] = ("Home", 0x24),
            ["Insert"] = ("Insert", 0x2D),
            ["Ins"] = ("Insert", 0x2D),
            ["Delete"] = ("Delete", 0x2E),
            ["Del"] = ("Delete", 0x2E),
            ["Pause"] = ("Pause", 0x13)
        };

    /// <summary>
    /// Builds a gesture from a pressed key. <paramref name="keyName"/> may be a key name as Avalonia reports
    /// it ("R", "D5", "F9", "PageUp"); modifier keys themselves and unsupported keys return <c>null</c>.
    /// </summary>
    public static HotkeyGesture? TryCreate(HotkeyModifiers modifiers, string? keyName)
    {
        if ((modifiers & RequiredModifiers) == 0 || !TryResolveKey(keyName, out string name, out int virtualKey))
        {
            return null;
        }

        return new HotkeyGesture(modifiers, name, virtualKey);
    }

    /// <summary>Parses text such as "Ctrl+Alt+R" (case-insensitive, any modifier order).</summary>
    public static bool TryParse(string? text, out HotkeyGesture? gesture)
    {
        gesture = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        string[] parts = text.Split('+', StringSplitOptions.TrimEntries);
        if (parts.Length < 2 || parts.Any(string.IsNullOrEmpty))
        {
            return false;
        }

        var modifiers = HotkeyModifiers.None;
        foreach (string part in parts[..^1])
        {
            var modifier = part.ToUpperInvariant() switch
            {
                "CTRL" or "CONTROL" => HotkeyModifiers.Control,
                "ALT" => HotkeyModifiers.Alt,
                "SHIFT" => HotkeyModifiers.Shift,
                "WIN" or "WINDOWS" or "META" => HotkeyModifiers.Win,
                _ => HotkeyModifiers.None
            };

            if (modifier == HotkeyModifiers.None)
            {
                return false;
            }

            modifiers |= modifier;
        }

        gesture = TryCreate(modifiers, parts[^1]);
        return gesture is not null;
    }

    /// <summary>
    /// A user-facing error for a stored hotkey, or <c>null</c> when it is valid. Empty text means "no hotkey".
    /// </summary>
    public static string? Validate(string? text) =>
        string.IsNullOrWhiteSpace(text) || TryParse(text, out _)
            ? null
            : "Use Ctrl, Alt or Win with a letter, digit, F1–F24 or Space/Insert/Delete/Home/End/PageUp/PageDown/Pause.";

    public override string ToString()
    {
        var text = new StringBuilder();
        Append(HotkeyModifiers.Control, "Ctrl");
        Append(HotkeyModifiers.Alt, "Alt");
        Append(HotkeyModifiers.Shift, "Shift");
        Append(HotkeyModifiers.Win, "Win");
        return text.Append(Key).ToString();

        void Append(HotkeyModifiers flag, string name)
        {
            if (Modifiers.HasFlag(flag))
            {
                text.Append(name).Append('+');
            }
        }
    }

    private static bool TryResolveKey(string? keyName, out string name, out int virtualKey)
    {
        name = string.Empty;
        virtualKey = 0;
        if (string.IsNullOrWhiteSpace(keyName))
        {
            return false;
        }

        string key = keyName.Trim();

        // Avalonia names the digit keys D0..D9.
        if (key.Length == 2 && (key[0] is 'D' or 'd') && char.IsAsciiDigit(key[1]))
        {
            key = key[1..];
        }

        if (key.Length == 1 && (char.IsAsciiLetter(key[0]) || char.IsAsciiDigit(key[0])))
        {
            name = key.ToUpperInvariant();
            virtualKey = name[0];
            return true;
        }

        if (key.Length is 2 or 3 && (key[0] is 'F' or 'f')
            && int.TryParse(key.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out int number)
            && number is >= 1 and <= 24)
        {
            name = "F" + number.ToString(CultureInfo.InvariantCulture);
            virtualKey = 0x70 + number - 1;
            return true;
        }

        if (NamedKeys.TryGetValue(key, out var named))
        {
            (name, virtualKey) = named;
            return true;
        }

        return false;
    }
}
