using CSCore;
using CSCore.Codecs;
using CSCore.Codecs.WAV;
using Microsoft.Extensions.Logging.Abstractions;
using VoiceRecorder.Models;
using VoiceRecorder.Models.Enums;
using VoiceRecorder.Services;

namespace VoiceRecorder.Tests.Services;

/// <summary>Exports through the real codec factory and Media Foundation encoders; skipped where an encoder is missing.</summary>
public sealed class AudioExportServiceTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("VoiceRecorderTests_");
    private readonly AudioExportService _service = new(NullLogger<AudioExportService>.Instance);

    [Theory]
    [InlineData(OutputFormat.Mp3, 192, 44100, 2)]
    [InlineData(OutputFormat.Aac, 128, 44100, 2)]
    [InlineData(OutputFormat.Wav, 0, 44100, 2)]
    public async Task ExportAsync_FromWav_WritesDecodableFileOfSameLength(
        OutputFormat format, int bitrate, int expectedRate, int expectedChannels)
    {
        // Arrange
        Assert.SkipUnless(AudioEncoders.IsEncoderAvailable(format), $"No {format} encoder on this machine.");
        string source = CreateWav("source.wav", sampleRate: 44100, channels: 2, seconds: 2);
        string target = TargetPath(format);

        // Act
        var result = await _service.ExportAsync(
            new ExportRequest(source, target, format, bitrate), progress: null, TestContext.Current.CancellationToken);

        // Assert
        using var decoded = CodecFactory.Instance.GetCodec(target);
        Assert.Equal(expectedRate, decoded.WaveFormat.SampleRate);
        Assert.Equal(expectedChannels, decoded.WaveFormat.Channels);
        Assert.InRange(decoded.GetLength().TotalSeconds, 1.9, 2.2);
        Assert.Equal(bitrate, result.BitrateKbps);
    }

    [Fact]
    public async Task ExportAsync_ToAacFromUnsupportedSampleRate_ResamplesToNearestSupported()
    {
        // Arrange: AAC accepts only 44.1 / 48 kHz
        Assert.SkipUnless(AudioEncoders.IsEncoderAvailable(OutputFormat.Aac), "No AAC encoder on this machine.");
        string source = CreateWav("voice16k.wav", sampleRate: 16000, channels: 1, seconds: 2);

        // Act
        var result = await _service.ExportAsync(
            new ExportRequest(source, TargetPath(OutputFormat.Aac), OutputFormat.Aac, 96), null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(44100, result.SampleRate);
        Assert.Equal(1, result.Channels);
    }

    [Fact]
    public async Task ExportAsync_MonoMp3WithStereoOnlyBitrate_UsesNearestMonoBitrate()
    {
        // Arrange: the Windows MP3 encoder caps mono at 128 kbps
        Assert.SkipUnless(AudioEncoders.IsEncoderAvailable(OutputFormat.Mp3), "No MP3 encoder on this machine.");
        string source = CreateWav("mono.wav", sampleRate: 44100, channels: 1, seconds: 1);

        // Act
        var result = await _service.ExportAsync(
            new ExportRequest(source, TargetPath(OutputFormat.Mp3), OutputFormat.Mp3, 320), null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(128, result.BitrateKbps);
    }

    [Fact]
    public async Task ExportAsync_FromMp3ToWav_RoundTripsLength()
    {
        // Arrange
        Assert.SkipUnless(AudioEncoders.IsEncoderAvailable(OutputFormat.Mp3), "No MP3 encoder on this machine.");
        string wav = CreateWav("original.wav", 48000, 2, 2);
        string mp3 = TargetPath(OutputFormat.Mp3);
        await _service.ExportAsync(new ExportRequest(wav, mp3, OutputFormat.Mp3, 192), null, TestContext.Current.CancellationToken);
        string back = Path.Combine(_root.FullName, "back.wav");

        // Act
        await _service.ExportAsync(new ExportRequest(mp3, back, OutputFormat.Wav, 0), null, TestContext.Current.CancellationToken);

        // Assert
        using var reader = new WaveFileReader(back);
        Assert.InRange(reader.GetLength().TotalSeconds, 1.9, 2.2);
    }

    [Fact]
    public async Task ExportAsync_CancelledMidway_ThrowsAndDeletesPartialFile()
    {
        // Arrange
        Assert.SkipUnless(AudioEncoders.IsEncoderAvailable(OutputFormat.Mp3), "No MP3 encoder on this machine.");
        string source = CreateWav("long.wav", 44100, 2, seconds: 20);
        string target = TargetPath(OutputFormat.Mp3);
        using var cts = new CancellationTokenSource();
        var cancelOnFirstReport = new SynchronousProgress(_ => cts.Cancel());

        // Act
        var exception = await Record.ExceptionAsync(() =>
            _service.ExportAsync(new ExportRequest(source, target, OutputFormat.Mp3, 128), cancelOnFirstReport, cts.Token));

        // Assert
        Assert.IsAssignableFrom<OperationCanceledException>(exception);
        Assert.False(File.Exists(target));
    }

    [Fact]
    public async Task ExportAsync_ReportsProgressUpToCompletion()
    {
        // Arrange
        string source = CreateWav("progress.wav", 44100, 2, 3);
        var reports = new List<double>();

        // Act
        await _service.ExportAsync(
            new ExportRequest(source, TargetPath(OutputFormat.Wav), OutputFormat.Wav, 0),
            new SynchronousProgress(reports.Add), TestContext.Current.CancellationToken);

        // Assert
        Assert.NotEmpty(reports);
        Assert.Equal(1.0, reports[^1]);
        Assert.Equal(reports.Order(), reports);
    }

    [Fact]
    public async Task ExportAsync_OntoItsOwnSource_ThrowsWithoutTouchingTheSource()
    {
        // Arrange
        string source = CreateWav("self.wav", 44100, 2, 1);
        long sizeBefore = new FileInfo(source).Length;

        // Act
        var exception = await Record.ExceptionAsync(() =>
            _service.ExportAsync(new ExportRequest(source, source, OutputFormat.Wav, 0), null, TestContext.Current.CancellationToken));

        // Assert
        Assert.IsType<ArgumentException>(exception);
        Assert.Equal(sizeBefore, new FileInfo(source).Length);
    }

    private string TargetPath(OutputFormat format) => Path.Combine(_root.FullName,
        $"export_{format}_{Guid.NewGuid():N}{VoiceRecorder.Utils.AudioFilePathHelper.GetExtensionForFormat(format)}");

    private string CreateWav(string name, int sampleRate, int channels, double seconds)
    {
        string path = Path.Combine(_root.FullName, name);
        var format = new WaveFormat(sampleRate, 16, channels);
        int frames = (int)(sampleRate * seconds);
        var bytes = new byte[frames * format.BlockAlign];
        for (int frame = 0; frame < frames; frame++)
        {
            short sample = (short)(12000 * Math.Sin(2 * Math.PI * 440 * frame / sampleRate));
            for (int channel = 0; channel < channels; channel++)
            {
                int offset = (frame * format.BlockAlign) + (channel * 2);
                bytes[offset] = (byte)sample;
                bytes[offset + 1] = (byte)(sample >> 8);
            }
        }

        using var writer = new WaveWriter(path, format);
        writer.Write(bytes, 0, bytes.Length);
        return path;
    }

    public void Dispose()
    {
        _root.Delete(recursive: true);
    }

    /// <summary>Invokes the callback on the reporting thread (unlike <see cref="Progress{T}"/>), so tests see every report in order.</summary>
    private sealed class SynchronousProgress(Action<double> onReport) : IProgress<double>
    {
        public void Report(double value) => onReport(value);
    }
}
