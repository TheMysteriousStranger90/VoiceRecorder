using System.Buffers.Binary;
using CSCore;
using CSCore.Codecs;
using Microsoft.Extensions.Logging.Abstractions;
using VoiceRecorder.Models;
using VoiceRecorder.Models.Enums;
using VoiceRecorder.Services;

namespace VoiceRecorder.Tests.Services;

/// <summary>
/// Encodes a synthetic signal in the capture format (float32, 48 kHz, stereo — what WASAPI shared mode
/// delivers) through <see cref="RecordingSession"/> and decodes the file again. Uses the real
/// Media Foundation encoders; skipped where Windows has none (N editions without the Media Feature Pack).
/// </summary>
public sealed class RecordingSessionEncodingTests : IDisposable
{
    private static readonly WaveFormat CaptureFormat = new(48000, 32, 2, AudioEncoding.IeeeFloat);

    // What WASAPI shared mode actually reports: WAVE_FORMAT_EXTENSIBLE with an IEEE-float subformat.
    private static readonly WaveFormat ExtensibleCaptureFormat = new WaveFormatExtensible(48000, 32, 2, AudioSubTypes.IeeeFloat);

    private static readonly TimeSpan SignalLength = TimeSpan.FromSeconds(2);

    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("VoiceRecorderTests_");

    [Theory]
    [InlineData(OutputFormat.Mp3, 44100, 2, 128, false)]
    [InlineData(OutputFormat.Mp3, 44100, 2, 128, true)]
    [InlineData(OutputFormat.Mp3, 32000, 1, 64, true)]
    [InlineData(OutputFormat.Aac, 48000, 2, 160, false)]
    [InlineData(OutputFormat.Aac, 48000, 2, 160, true)]
    [InlineData(OutputFormat.Aac, 44100, 1, 96, true)]
    [InlineData(OutputFormat.Wav, 22050, 1, 0, true)]
    public void Create_WithFormatSettings_WritesDecodableFileOfExpectedFormatAndLength(
        OutputFormat format, int sampleRate, int channels, int bitrateKbps, bool extensibleCapture)
    {
        // Arrange
        Assert.SkipUnless(AudioEncoders.IsEncoderAvailable(format), $"No {format} encoder on this machine.");
        var settings = CreateSettings(format, sampleRate, channels, bitrateKbps);
        string path = PathFor(format, $"{sampleRate}_{channels}_{extensibleCapture}");
        var captureFormat = extensibleCapture ? ExtensibleCaptureFormat : CaptureFormat;

        // Act
        Encode(path, settings, format, captureFormat);

        // Assert
        using var decoded = CodecFactory.Instance.GetCodec(path);
        Assert.Equal(sampleRate, decoded.WaveFormat.SampleRate);
        Assert.Equal(channels, decoded.WaveFormat.Channels);
        Assert.InRange(decoded.GetLength().TotalSeconds, 1.8, 2.3);
    }

    [Fact]
    public void Create_WithVoiceProcessingAndGate_WritesFileInConfiguredFormat()
    {
        // Arrange: the DSP works at 22.05 kHz mono; the configured output format must still apply
        var settings = CreateSettings(OutputFormat.Wav, 44100, 2, 0);
        settings.EnableNoiseReduction = true;
        settings.AutoGainControl = true;
        settings.EnableNoiseGate = true;
        string path = PathFor(OutputFormat.Wav, "voice");

        // Act
        Encode(path, settings, OutputFormat.Wav, ExtensibleCaptureFormat);

        // Assert
        using var decoded = CodecFactory.Instance.GetCodec(path);
        Assert.Equal(44100, decoded.WaveFormat.SampleRate);
        Assert.Equal(2, decoded.WaveFormat.Channels);
        Assert.InRange(decoded.GetLength().TotalSeconds, 1.6, 2.3);
    }

    [Fact]
    public void Create_WithHigherMp3Bitrate_ProducesProportionallyLargerFile()
    {
        // Arrange
        Assert.SkipUnless(AudioEncoders.IsEncoderAvailable(OutputFormat.Mp3), "No MP3 encoder on this machine.");
        string low = PathFor(OutputFormat.Mp3, "96");
        string high = PathFor(OutputFormat.Mp3, "320");

        // Act
        Encode(low, CreateSettings(OutputFormat.Mp3, 44100, 2, 96), OutputFormat.Mp3, CaptureFormat);
        Encode(high, CreateSettings(OutputFormat.Mp3, 44100, 2, 320), OutputFormat.Mp3, CaptureFormat);

        // Assert: the bitrate from the settings reaches the encoder (it used to be fixed at 192 kbps)
        long lowSize = new FileInfo(low).Length;
        long highSize = new FileInfo(high).Length;
        double ratio = (double)highSize / lowSize;
        Assert.True(ratio is >= 2.9 and <= 3.8, $"96 kbps: {lowSize} bytes, 320 kbps: {highSize} bytes, ratio {ratio:0.00}");
    }

    [Fact]
    public void Create_WithAacBitrateOutsideEncoderLimits_ThrowsNotSupported()
    {
        // Arrange
        Assert.SkipUnless(AudioEncoders.IsEncoderAvailable(OutputFormat.Aac), "No AAC encoder on this machine.");
        var settings = CreateSettings(OutputFormat.Aac, 48000, 2, 160);
        settings.AacBitrate = 256;

        // Act
        var exception = Record.Exception(() =>
            RecordingSession.Create(PathFor(OutputFormat.Aac, "bad"), CaptureFormat, null, settings, OutputFormat.Aac,
                NullLogger.Instance).Dispose());

        // Assert
        Assert.IsType<NotSupportedException>(exception);
    }

    private static AudioSettings CreateSettings(OutputFormat format, int sampleRate, int channels, int bitrateKbps)
    {
        var settings = new AudioSettings
        {
            OutputFormat = format,
            SampleRate = sampleRate,
            BitsPerSample = 16,
            Channels = channels
        };

        if (format == OutputFormat.Mp3)
        {
            settings.Mp3Bitrate = bitrateKbps;
        }
        else if (format == OutputFormat.Aac)
        {
            settings.AacBitrate = bitrateKbps;
        }

        return settings;
    }

    private string PathFor(OutputFormat format, string suffix)
    {
        string extension = format switch
        {
            OutputFormat.Mp3 => ".mp3",
            OutputFormat.Aac => ".m4a",
            _ => ".wav"
        };

        return Path.Combine(_root.FullName, $"{format}_{suffix}{extension}");
    }

    /// <summary>Feeds 2 s of a 440 Hz tone in 100 ms chunks, as the capture thread would.</summary>
    private static void Encode(string path, AudioSettings settings, OutputFormat format, WaveFormat captureFormat)
    {
        byte[] signal = CreateTone(captureFormat, SignalLength, frequency: 440);
        int chunk = captureFormat.BytesPerSecond / 10;

        using var session = RecordingSession.Create(path, captureFormat, null, settings, format, NullLogger.Instance);
        for (int offset = 0; offset < signal.Length; offset += chunk)
        {
            session.Write(signal.AsSpan(offset, Math.Min(chunk, signal.Length - offset)));
        }
    }

    private static byte[] CreateTone(WaveFormat format, TimeSpan length, double frequency)
    {
        int frames = (int)(format.SampleRate * length.TotalSeconds);
        var bytes = new byte[frames * format.BlockAlign];

        for (int frame = 0; frame < frames; frame++)
        {
            float sample = (float)(0.5 * Math.Sin(2 * Math.PI * frequency * frame / format.SampleRate));
            for (int channel = 0; channel < format.Channels; channel++)
            {
                BinaryPrimitives.WriteSingleLittleEndian(
                    bytes.AsSpan((frame * format.BlockAlign) + (channel * 4)), sample);
            }
        }

        return bytes;
    }

    public void Dispose()
    {
        _root.Delete(recursive: true);
    }
}
