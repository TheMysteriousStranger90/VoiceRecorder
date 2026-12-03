namespace VoiceRecorder.Models;

/// <summary>What was actually written (the bitrate may differ from the request, see <see cref="ExportRequest"/>).</summary>
internal sealed record ExportResult(int SampleRate, int Channels, int BitrateKbps, TimeSpan Duration);
