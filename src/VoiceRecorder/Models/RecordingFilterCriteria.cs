namespace VoiceRecorder.Models;

/// <summary>What the Files page shows.</summary>
/// <param name="SearchText">Words that must all appear in the name or the note (case-insensitive); empty for no search.</param>
/// <param name="Device">Device folder to show, or <c>null</c> for all devices.</param>
/// <param name="FromInclusive">Earliest creation time (local), or <c>null</c>.</param>
/// <param name="ToExclusive">Creation time limit (local, exclusive), or <c>null</c>.</param>
internal sealed record RecordingFilterCriteria(string? SearchText, string? Device, DateTime? FromInclusive, DateTime? ToExclusive)
{
    public static RecordingFilterCriteria None { get; } = new(null, null, null, null);
}
