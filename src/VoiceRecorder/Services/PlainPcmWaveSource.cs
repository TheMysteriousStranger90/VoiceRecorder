using CSCore;

namespace VoiceRecorder.Services;

/// <summary>
/// Re-labels a PCM source with a plain <c>WAVE_FORMAT_PCM</c> header. WASAPI capture formats are
/// WAVE_FORMAT_EXTENSIBLE and CSCore keeps that tag through conversions; the Media Foundation MP3
/// encoder rejects such an input type (MF_E_INVALIDMEDIATYPE) although the samples are plain PCM.
/// The bytes pass through unchanged.
/// </summary>
internal sealed class PlainPcmWaveSource(IWaveSource source) : IWaveSource
{
    public WaveFormat WaveFormat { get; } =
        new(source.WaveFormat.SampleRate, source.WaveFormat.BitsPerSample, source.WaveFormat.Channels);

    public bool CanSeek => source.CanSeek;

    public long Position
    {
        get => source.Position;
        set => source.Position = value;
    }

    public long Length => source.Length;

    public int Read(byte[] buffer, int offset, int count) => source.Read(buffer, offset, count);

    public void Dispose() => source.Dispose();
}
