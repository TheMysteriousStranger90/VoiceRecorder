namespace VoiceRecorder.Utils;

/// <summary>Validation of a new recording name typed by the user (the part before the extension).</summary>
internal static class RecordingNameRules
{
    public const int MaxLength = 200;

    private static readonly HashSet<string> ReservedNames = new(
        ["CON", "PRN", "AUX", "NUL",
         "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
         "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"],
        StringComparer.OrdinalIgnoreCase);

    /// <summary>Returns a user-facing error, or <c>null</c> when <paramref name="baseName"/> is a valid Windows file name.</summary>
    public static string? Validate(string? baseName)
    {
        if (string.IsNullOrWhiteSpace(baseName))
        {
            return "The name cannot be empty.";
        }

        if (baseName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            return "The name cannot contain \\ / : * ? \" < > | or control characters.";
        }

        if (baseName != baseName.Trim() || baseName.EndsWith('.'))
        {
            return "The name cannot start or end with a space, or end with a dot.";
        }

        if (ReservedNames.Contains(baseName))
        {
            return $"'{baseName}' is reserved by Windows.";
        }

        if (baseName.Length > MaxLength)
        {
            return $"The name is too long (at most {MaxLength} characters).";
        }

        return null;
    }
}
