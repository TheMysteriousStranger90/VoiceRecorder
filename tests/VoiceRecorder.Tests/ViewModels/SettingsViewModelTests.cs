using Microsoft.Extensions.Logging.Abstractions;
using VoiceRecorder.Models;
using VoiceRecorder.Models.Enums;
using VoiceRecorder.Services;
using VoiceRecorder.ViewModels;

namespace VoiceRecorder.Tests.ViewModels;

public sealed class SettingsViewModelTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("VoiceRecorderTests_");
    private readonly SettingsService _settingsService;
    private readonly AppPaths _paths;

    public SettingsViewModelTests()
    {
        _paths = new AppPaths(Path.Combine(_root.FullName, "Recordings"), Path.Combine(_root.FullName, "AppData"));
        _settingsService = new SettingsService(_paths, NullLogger<SettingsService>.Instance);
    }

    [Fact]
    public void OutputFormat_SwitchedToAac_CoercesSampleRateBitDepthAndBitrate()
    {
        // Arrange
        Assert.SkipUnless(AudioEncoders.IsEncoderAvailable(OutputFormat.Aac), "No AAC encoder on this machine.");
        _settingsService.SaveSettings(new AudioSettings { SampleRate = 22050, BitsPerSample = 24 });
        var viewModel = CreateViewModel();

        // Act
        viewModel.OutputFormat = OutputFormat.Aac;

        // Assert
        Assert.Equal(44100, viewModel.SampleRate);
        Assert.Equal(16, viewModel.BitsPerSample);
        Assert.Equal([44100, 48000], viewModel.AvailableSampleRates);
        Assert.Equal([96, 128, 160, 192], viewModel.AvailableBitrates);
        Assert.Contains(viewModel.Bitrate, viewModel.AvailableBitrates);
        Assert.True(viewModel.IsCompressedFormat);
    }

    [Fact]
    public void Channels_SwitchedToMonoForMp3_MovesBitrateIntoMonoRange()
    {
        // Arrange
        Assert.SkipUnless(AudioEncoders.IsEncoderAvailable(OutputFormat.Mp3), "No MP3 encoder on this machine.");
        _settingsService.SaveSettings(new AudioSettings
        {
            OutputFormat = OutputFormat.Mp3, SampleRate = 44100, Channels = 2, Mp3Bitrate = 320
        });
        var viewModel = CreateViewModel();

        // Act
        viewModel.Channels = 1;

        // Assert
        Assert.Equal(128, viewModel.Bitrate);
        Assert.DoesNotContain(320, viewModel.AvailableBitrates);
    }

    [Fact]
    public void SaveSettingsCommand_AfterChoosingMp3_PersistsValidSettingsAndKeepsHiddenFields()
    {
        // Arrange
        Assert.SkipUnless(AudioEncoders.IsEncoderAvailable(OutputFormat.Mp3), "No MP3 encoder on this machine.");
        _settingsService.SaveSettings(new AudioSettings { EnableNoiseReduction = true, SampleRate = 96000 });
        var viewModel = CreateViewModel();
        viewModel.OutputFormat = OutputFormat.Mp3;
        viewModel.Bitrate = 256;

        // Act
        viewModel.SaveSettingsCommand.Execute(null);

        // Assert
        var saved = _settingsService.LoadSettings();
        Assert.Equal(OutputFormat.Mp3, saved.OutputFormat);
        Assert.Equal(48000, saved.SampleRate);
        Assert.Equal(256, saved.Mp3Bitrate);
        Assert.True(saved.EnableNoiseReduction);
        Assert.True(saved.IsValid());
    }

    [Fact]
    public void OutputFormat_SwitchedBackToWav_RestoresFullChoices()
    {
        // Arrange
        Assert.SkipUnless(AudioEncoders.IsEncoderAvailable(OutputFormat.Mp3), "No MP3 encoder on this machine.");
        var viewModel = CreateViewModel();
        viewModel.OutputFormat = OutputFormat.Mp3;

        // Act
        viewModel.OutputFormat = OutputFormat.Wav;

        // Assert
        Assert.Contains(192000, viewModel.AvailableSampleRates);
        Assert.Equal([8, 16, 24, 32], viewModel.AvailableBitsPerSample);
        Assert.Empty(viewModel.AvailableBitrates);
        Assert.False(viewModel.IsCompressedFormat);
    }

    private SettingsViewModel CreateViewModel() =>
        new(_settingsService, new ThemeService(), _paths, NullLogger<SettingsViewModel>.Instance);

    public void Dispose()
    {
        _root.Delete(recursive: true);
    }
}
