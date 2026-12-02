using VoiceRecorder.Interfaces;

namespace VoiceRecorder.Utils;

/// <summary>
/// Decides where each captured chunk goes while the microphone is armed:
/// into the pre-roll buffer when idle, into the recording sink when recording, and nowhere when paused.
/// </summary>
/// <remarks>
/// Not thread-safe: the owner serializes calls (the capture thread and Start/Stop share one lock).
/// Chunks must be whole audio blocks when a pre-roll buffer is used.
/// </remarks>
internal sealed class CaptureRouter(AudioRingBuffer? preRoll)
{
    private IAudioSink? _sink;

    public bool IsRecording => _sink is not null;

    public bool IsPaused { get; private set; }

    public void Route(ReadOnlySpan<byte> chunk)
    {
        if (_sink is null)
        {
            preRoll?.Write(chunk);
        }
        else if (!IsPaused)
        {
            _sink.Write(chunk);
        }
    }

    /// <summary>
    /// Starts sending audio to <paramref name="sink"/>. The buffered pre-roll is written first,
    /// so the recording also contains the moments just before "Start".
    /// </summary>
    /// <returns>The number of pre-roll bytes written to the sink.</returns>
    public int Attach(IAudioSink sink)
    {
        ArgumentNullException.ThrowIfNull(sink);

        if (_sink is not null)
        {
            throw new InvalidOperationException("A recording is already attached.");
        }

        byte[] buffered = preRoll?.ToArray() ?? [];
        preRoll?.Clear();

        if (buffered.Length > 0)
        {
            sink.Write(buffered);
        }

        _sink = sink;
        IsPaused = false;
        return buffered.Length;
    }

    /// <summary>Stops sending audio to the current sink and returns it (or <c>null</c> when not recording).</summary>
    public IAudioSink? Detach()
    {
        var sink = _sink;
        _sink = null;
        IsPaused = false;
        return sink;
    }

    /// <summary>While paused, captured audio is dropped instead of piling up for later.</summary>
    public void Pause()
    {
        if (_sink is not null)
        {
            IsPaused = true;
        }
    }

    public void Resume()
    {
        IsPaused = false;
    }
}
