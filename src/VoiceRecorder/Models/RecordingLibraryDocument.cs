namespace VoiceRecorder.Models;

/// <summary>On-disk shape of <c>library.json</c>.</summary>
internal sealed class RecordingLibraryDocument
{
    public const int CurrentVersion = 1;

    public int Version { get; set; } = CurrentVersion;

    /// <summary>Keyed by the path below the recordings root.</summary>
    public Dictionary<string, RecordingMetadata> Recordings { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
