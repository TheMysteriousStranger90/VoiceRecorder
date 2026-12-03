using VoiceRecorder.Models.Enums;

namespace VoiceRecorder.Models;

/// <summary>Convert <paramref name="SourcePath"/> to <paramref name="Format"/> and write it to <paramref name="TargetPath"/>.</summary>
/// <param name="BitrateKbps">Requested MP3/AAC bitrate; moved to the nearest value the encoder supports for the channel count.</param>
internal sealed record ExportRequest(string SourcePath, string TargetPath, OutputFormat Format, int BitrateKbps);
