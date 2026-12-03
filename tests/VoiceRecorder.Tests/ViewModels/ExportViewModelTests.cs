using System.Reactive.Linq;
using CSCore;
using CSCore.Codecs;
using CSCore.Codecs.WAV;
using Microsoft.Extensions.Logging.Abstractions;
using VoiceRecorder.Interfaces;
using VoiceRecorder.Models;
using VoiceRecorder.Models.Enums;
using VoiceRecorder.Services;
using VoiceRecorder.ViewModels;

namespace VoiceRecorder.Tests.ViewModels;

/// <summary>Real export service and encoders; only the native save dialog (UI boundary) is replaced.</summary>
public sealed class ExportViewModelTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("VoiceRecorderTests_");
    private readonly List<string> _statuses = [];
    private readonly FakeSaveDialog _dialog = new();
    private int _exportedCallbacks;

    [Fact]
    public async Task OpenAsync_ForMonoRecording_OffersMonoMp3Bitrates()
    {
        // Arrange
        Assert.SkipUnless(AudioEncoders.IsEncoderAvailable(OutputFormat.Mp3), "No MP3 encoder on this machine.");
        using var viewModel = CreateViewModel();
        var file = CreateRecording("mono.wav", channels: 1);

        // Act
        await viewModel.OpenAsync(file);
        viewModel.Format = OutputFormat.Mp3;

        // Assert
        Assert.True(viewModel.IsOpen);
        Assert.Contains("mono", viewModel.SourceDescription, StringComparison.Ordinal);
        Assert.Equal([48, 56, 64, 80, 96, 112, 128], viewModel.AvailableBitrates);
        Assert.Contains(viewModel.Bitrate, viewModel.AvailableBitrates);
    }

    [Fact]
    public async Task ExportCommand_WithChosenTarget_WritesFileReportsStatusAndClosesPanel()
    {
        // Arrange
        Assert.SkipUnless(AudioEncoders.IsEncoderAvailable(OutputFormat.Aac), "No AAC encoder on this machine.");
        using var viewModel = CreateViewModel();
        await viewModel.OpenAsync(CreateRecording("stereo.wav", channels: 2));
        viewModel.Format = OutputFormat.Aac;
        viewModel.Bitrate = 192;
        _dialog.Result = Path.Combine(_root.FullName, "converted.m4a");

        // Act
        await viewModel.ExportCommand.Execute();

        // Assert
        using (var decoded = CodecFactory.Instance.GetCodec(_dialog.Result))
        {
            Assert.InRange(decoded.GetLength().TotalSeconds, 0.9, 1.2);
        }

        Assert.False(viewModel.IsOpen);
        Assert.False(viewModel.IsExporting);
        Assert.Equal(1, _exportedCallbacks);
        Assert.Contains(_statuses, s => s.StartsWith("Exported 'converted.m4a' (Aac, 192 kbps)", StringComparison.Ordinal));
        Assert.Equal(OutputFormat.Aac, _dialog.RequestedFormat);
    }

    [Fact]
    public async Task ExportCommand_WhenDialogCancelled_WritesNothingAndKeepsPanelOpen()
    {
        // Arrange
        using var viewModel = CreateViewModel();
        await viewModel.OpenAsync(CreateRecording("keep.wav", channels: 2));
        _dialog.Result = null;

        // Act
        await viewModel.ExportCommand.Execute();

        // Assert
        Assert.True(viewModel.IsOpen);
        Assert.Equal(0, _exportedCallbacks);
        Assert.Single(_root.GetFiles());
    }

    private ExportViewModel CreateViewModel() => new(
        new AudioExportService(NullLogger<AudioExportService>.Instance),
        _dialog,
        _statuses.Add,
        () =>
        {
            _exportedCallbacks++;
            return Task.CompletedTask;
        });

    private AudioFileItem CreateRecording(string name, int channels)
    {
        string path = Path.Combine(_root.FullName, name);
        var format = new WaveFormat(44100, 16, channels);
        var bytes = new byte[format.BytesPerSecond];
        for (int i = 0; i < bytes.Length / 2; i++)
        {
            short sample = (short)(8000 * Math.Sin(2 * Math.PI * 440 * (i / channels) / 44100.0));
            bytes[2 * i] = (byte)sample;
            bytes[(2 * i) + 1] = (byte)(sample >> 8);
        }

        using (var writer = new WaveWriter(path, format))
        {
            writer.Write(bytes, 0, bytes.Length);
        }

        return new AudioFileItem(path, _root.FullName, TimeSpan.FromSeconds(1));
    }

    public void Dispose()
    {
        _root.Delete(recursive: true);
    }

    private sealed class FakeSaveDialog : IFileDialogService
    {
        public string? Result { get; set; }

        public OutputFormat? RequestedFormat { get; private set; }

        public Task<string?> PickSaveFileAsync(string suggestedFileName, string? startDirectory, OutputFormat format)
        {
            RequestedFormat = format;
            return Task.FromResult(Result);
        }
    }
}
