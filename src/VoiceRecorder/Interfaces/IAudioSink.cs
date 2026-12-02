namespace VoiceRecorder.Interfaces;

/// <summary>Receives raw captured audio bytes (in the capture format) for one recording.</summary>
internal interface IAudioSink
{
    void Write(ReadOnlySpan<byte> data);
}
