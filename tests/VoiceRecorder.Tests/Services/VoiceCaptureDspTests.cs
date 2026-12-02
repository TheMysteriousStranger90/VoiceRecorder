using System.Buffers.Binary;
using System.Runtime.InteropServices;
using CSCore;
using CSCore.Codecs.RAW;
using VoiceRecorder.Services;

namespace VoiceRecorder.Tests.Services;

/// <summary>
/// Runs the real Windows Voice Capture DSP (filter mode, SINGLE_CHANNEL_NSAGC) on synthetic input.
/// Skipped when the DSP cannot be created on this machine.
/// </summary>
public sealed class VoiceCaptureDspTests
{
    // WASAPI shared-mode capture format: float32, 48 kHz, stereo, WAVE_FORMAT_EXTENSIBLE.
    private static readonly WaveFormat CaptureFormat = new WaveFormatExtensible(48000, 32, 2, AudioSubTypes.IeeeFloat);

    [Fact]
    public void Read_FromCaptureFormat_Produces22kHzMono16BitOfSameDuration()
    {
        // Arrange
        using var dsp = CreateDspOrSkip(CreateSignal(TimeSpan.FromSeconds(3), (i, rate) => 0.3 * Math.Sin(2 * Math.PI * 300 * i / rate)), true, false);

        // Act
        byte[] output = ReadAll(dsp);

        // Assert
        Assert.Equal(VoiceCaptureDsp.OutputSampleRate, dsp.WaveFormat.SampleRate);
        Assert.Equal(1, dsp.WaveFormat.Channels);
        Assert.Equal(16, dsp.WaveFormat.BitsPerSample);
        double seconds = (double)output.Length / dsp.WaveFormat.BytesPerSecond;
        Assert.InRange(seconds, 2.7, 3.1);
    }

    [Fact]
    public void Read_StationaryNoiseWithNoiseSuppression_IsMuchQuieterThanWithout()
    {
        // Arrange: 4 s of steady white noise, the kind of background hiss noise suppression targets
        double[] noise = CreateWhiteNoise(48000 * 4);
        byte[] signal = CreateSignal(TimeSpan.FromSeconds(4), (i, _) => 0.1 * noise[i]);

        // Act
        double rmsWithout = TailRms(signal, noiseSuppression: false);
        double rmsWith = TailRms(signal, noiseSuppression: true);

        // Assert: measured after the suppressor has adapted (last 1.5 s)
        Assert.True(rmsWith < rmsWithout * 0.5, $"RMS without NS {rmsWithout:0.0000}, with NS {rmsWith:0.0000}");
    }

    private static double TailRms(byte[] signal, bool noiseSuppression)
    {
        using var dsp = CreateDspOrSkip(signal, noiseSuppression, automaticGainControl: false);
        byte[] output = ReadAll(dsp);

        int tailBytes = Math.Min(output.Length, (int)(dsp.WaveFormat.BytesPerSecond * 1.5)) & ~1;
        var tail = output.AsSpan(output.Length - tailBytes, tailBytes);

        double sum = 0;
        for (int i = 0; i < tail.Length; i += 2)
        {
            double sample = BinaryPrimitives.ReadInt16LittleEndian(tail[i..]) / 32768.0;
            sum += sample * sample;
        }

        return Math.Sqrt(sum / (tail.Length / 2));
    }

    private static VoiceCaptureDsp CreateDspOrSkip(byte[] signal, bool noiseSuppression, bool automaticGainControl)
    {
        RawDataReader? source = new(new MemoryStream(signal), CaptureFormat);
        try
        {
            var dsp = new VoiceCaptureDsp(source, noiseSuppression, automaticGainControl);
            source = null; // owned by the DSP now
            return dsp;
        }
        catch (Exception ex) when (ex is COMException or NotSupportedException or TypeLoadException)
        {
            Assert.Skip($"Voice Capture DSP unavailable: {ex.Message}");
            throw;
        }
        finally
        {
            source?.Dispose();
        }
    }

    /// <summary>Deterministic white noise in [-1, 1] (linear congruential generator, no RNG dependency).</summary>
    private static double[] CreateWhiteNoise(int count)
    {
        var noise = new double[count];
        uint state = 12345;
        for (int i = 0; i < count; i++)
        {
            state = (state * 1664525) + 1013904223;
            noise[i] = (state / (double)uint.MaxValue * 2) - 1;
        }

        return noise;
    }

    private static byte[] ReadAll(VoiceCaptureDsp source)
    {
        using var output = new MemoryStream();
        var buffer = new byte[source.WaveFormat.BytesPerSecond / 10];
        int read;
        while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
        {
            output.Write(buffer, 0, read);
        }

        return output.ToArray();
    }

    private static byte[] CreateSignal(TimeSpan length, Func<int, int, double> sampleAt)
    {
        int frames = (int)(CaptureFormat.SampleRate * length.TotalSeconds);
        var bytes = new byte[frames * CaptureFormat.BlockAlign];
        for (int frame = 0; frame < frames; frame++)
        {
            float sample = (float)sampleAt(frame, CaptureFormat.SampleRate);
            for (int channel = 0; channel < CaptureFormat.Channels; channel++)
            {
                BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan((frame * CaptureFormat.BlockAlign) + (channel * 4)), sample);
            }
        }

        return bytes;
    }
}
