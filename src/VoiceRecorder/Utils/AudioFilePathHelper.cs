using System.Globalization;
using VoiceRecorder.Models.Enums;

namespace VoiceRecorder.Utils;

internal static class AudioFilePathHelper
{
    private const int MaxDeviceFolderNameLength = 50;
    private const string UnknownDeviceFolderName = "Unknown";

    /// <summary>
    /// Builds <c>{recordingsDirectory}\{device}\Recording_{timestamp}.{ext}</c>.
    /// Pure: does not touch the file system; the caller creates the folder.
    /// </summary>
    public static string BuildRecordingPath(
        string recordingsDirectory,
        string deviceName,
        OutputFormat format,
        DateTimeOffset timestamp)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(recordingsDirectory);

        string fileTimestamp = timestamp.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture);
        string fileName = $"Recording_{fileTimestamp}{GetExtensionForFormat(format)}";

        return Path.Combine(recordingsDirectory, SanitizeDeviceName(deviceName), fileName);
    }

    private static string GetExtensionForFormat(OutputFormat format) => format switch
    {
        OutputFormat.Wav => ".wav",
        OutputFormat.Mp3 => ".mp3",
        OutputFormat.Aac => ".m4a",
        OutputFormat.Flac => ".flac",
        _ => ".wav"
    };

    private static string SanitizeDeviceName(string deviceName)
    {
        if (string.IsNullOrWhiteSpace(deviceName))
        {
            return UnknownDeviceFolderName;
        }

        char[] invalidChars = Path.GetInvalidFileNameChars();
        string sanitized = string.Concat(deviceName.Select(c => invalidChars.Contains(c) ? '_' : c));

        if (sanitized.Length > MaxDeviceFolderNameLength)
        {
            sanitized = sanitized[..MaxDeviceFolderNameLength];
        }

        // Windows does not allow folder names that end with a space or a dot;
        // trim after truncation so the cut cannot reintroduce them.
        sanitized = sanitized.Trim().TrimEnd('.', ' ');

        return string.IsNullOrWhiteSpace(sanitized) ? UnknownDeviceFolderName : sanitized;
    }
}
