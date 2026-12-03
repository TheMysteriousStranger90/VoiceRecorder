namespace VoiceRecorder.Models;

/// <summary>What the library stores per recording (keyed by its path below the recordings root).</summary>
internal sealed record RecordingMetadata(string Note);
