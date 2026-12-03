using Avalonia.Controls;
using Microsoft.Extensions.Logging.Abstractions;
using VoiceRecorder.Interfaces;
using VoiceRecorder.Models;
using VoiceRecorder.Models.Enums;
using VoiceRecorder.Models.Events;
using VoiceRecorder.Services;
using VoiceRecorder.ViewModels;

namespace VoiceRecorder.Tests.ViewModels;

public sealed class SettingsViewModelTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("VoiceRecorderTests_");
    private readonly SettingsService _settingsService;
    private readonly AppPaths _paths;
    private readonly RecordingHotkeys _hotkeys = new();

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
        using var viewModel = CreateViewModel();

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
        using var viewModel = CreateViewModel();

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
        using var viewModel = CreateViewModel();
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
        using var viewModel = CreateViewModel();
        viewModel.OutputFormat = OutputFormat.Mp3;

        // Act
        viewModel.OutputFormat = OutputFormat.Wav;

        // Assert
        Assert.Contains(192000, viewModel.AvailableSampleRates);
        Assert.Equal([8, 16, 24, 32], viewModel.AvailableBitsPerSample);
        Assert.Empty(viewModel.AvailableBitrates);
        Assert.False(viewModel.IsCompressedFormat);
    }

    [Fact]
    public void Constructor_LoadsTrayAndHotkeyDefaults()
    {
        // Act
        using var viewModel = CreateViewModel();

        // Assert
        Assert.True(viewModel.MinimizeToTrayOnClose);
        Assert.True(viewModel.EnableGlobalHotkeys);
        Assert.Equal("Ctrl+Alt+R", viewModel.StartStopHotkey);
        Assert.Equal("Ctrl+Alt+P", viewModel.PauseResumeHotkey);
        Assert.Empty(viewModel.HotkeyError);
    }

    [Fact]
    public void SaveSettingsCommand_WithNewHotkeyAndTraySetting_PersistsThem()
    {
        // Arrange
        using var viewModel = CreateViewModel();
        viewModel.SetHotkey(HotkeyAction.StartStopRecording, HotkeyGesture.TryCreate(HotkeyModifiers.Control | HotkeyModifiers.Shift, "F9"));
        viewModel.SetHotkey(HotkeyAction.PauseResumeRecording, null);
        viewModel.MinimizeToTrayOnClose = false;

        // Act
        viewModel.SaveSettingsCommand.Execute(null);

        // Assert
        var saved = _settingsService.LoadSettings();
        Assert.Equal("Ctrl+Shift+F9", saved.StartStopHotkey);
        Assert.Empty(saved.PauseResumeHotkey);
        Assert.False(saved.MinimizeToTrayOnClose);
    }

    [Fact]
    public void SaveSettingsCommand_WithSystemAudioMix_PersistsTheMode()
    {
        // Arrange
        using var viewModel = CreateViewModel();
        bool offByDefault = !viewModel.IsSystemAudioOn;

        // Act
        viewModel.SystemAudio = SystemAudioOption.For(SystemAudioMode.MixWithMicrophone);
        viewModel.SaveSettingsCommand.Execute(null);

        // Assert
        Assert.True(offByDefault);
        Assert.True(viewModel.IsSystemAudioOn);
        Assert.Equal(SystemAudioMode.MixWithMicrophone, _settingsService.LoadSettings().SystemAudioMode);
    }

    [Fact]
    public void SetHotkey_SameCombinationForBothActions_ReportsErrorAndSaveKeepsOldValues()
    {
        // Arrange
        using var viewModel = CreateViewModel();

        // Act
        viewModel.SetHotkey(HotkeyAction.PauseResumeRecording, HotkeyGesture.DefaultStartStop);
        viewModel.SaveSettingsCommand.Execute(null);

        // Assert
        Assert.NotEmpty(viewModel.HotkeyError);
        Assert.Equal("Ctrl+Alt+P", _settingsService.LoadSettings().PauseResumeHotkey);
    }

    [Fact]
    public void BeginHotkeyCapture_ReleasesHotkeysUntilCaptureEndsOrPageCloses()
    {
        // Arrange
        using var viewModel = CreateViewModel();

        // Act
        viewModel.BeginHotkeyCapture();
        viewModel.BeginHotkeyCapture();
        int suspendedWhileEditing = _hotkeys.Suspended;
        viewModel.Dispose();

        // Assert
        Assert.Equal(1, suspendedWhileEditing);
        Assert.Equal(1, _hotkeys.Resumed);
    }

    private SettingsViewModel CreateViewModel() =>
        new(_settingsService, new ThemeService(), _hotkeys, _paths, NullLogger<SettingsViewModel>.Instance);

    public void Dispose()
    {
        _hotkeys.Dispose();
        _root.Delete(recursive: true);
    }

    /// <summary>Global hotkeys are a Win32 boundary (they need a real window); this records what the page asks for.</summary>
    private sealed class RecordingHotkeys : IGlobalHotkeyService
    {
        public int Suspended { get; private set; }

        public int Resumed { get; private set; }

        public event EventHandler<HotkeyPressedEventArgs>? HotkeyPressed
        {
            add { }
            remove { }
        }

        public IReadOnlyList<HotkeyAction> Attach(TopLevel window) => [];

        public IReadOnlyList<HotkeyAction> Apply(IReadOnlyDictionary<HotkeyAction, HotkeyGesture> hotkeys) => [];

        public void Suspend() => Suspended++;

        public IReadOnlyList<HotkeyAction> Resume()
        {
            Resumed++;
            return [];
        }

        public void Dispose()
        {
        }
    }
}
