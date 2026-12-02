using CSCore;
using VoiceRecorder.Utils;

namespace VoiceRecorder.Services;

/// <summary>CSCore sample source that runs a <see cref="NoiseGateProcessor"/> over its input.</summary>
internal sealed class NoiseGateSampleSource(ISampleSource source, float thresholdDb) : ISampleSource
{
    private readonly NoiseGateProcessor _gate =
        new(source.WaveFormat.SampleRate, source.WaveFormat.Channels, thresholdDb);

    public WaveFormat WaveFormat => source.WaveFormat;

    public bool CanSeek => source.CanSeek;

    public long Position
    {
        get => source.Position;
        set => source.Position = value;
    }

    public long Length => source.Length;

    public int Read(float[] buffer, int offset, int count)
    {
        // Keep whole frames so the gate never sees a frame split across two reads.
        int channels = WaveFormat.Channels;
        count -= count % channels;

        int read = source.Read(buffer, offset, count);
        _gate.Process(buffer.AsSpan(offset, read - (read % channels)));
        return read;
    }

    public void Dispose() => source.Dispose();
}
