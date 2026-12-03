namespace VoiceRecorder.Models;

/// <summary>Format of an existing recording, read from its header.</summary>
internal sealed record AudioSourceInfo(int SampleRate, int Channels, TimeSpan Duration);
