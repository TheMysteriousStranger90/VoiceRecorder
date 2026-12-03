using Microsoft.Extensions.Logging.Abstractions;
using VoiceRecorder.Models;
using VoiceRecorder.Models.Enums;
using VoiceRecorder.Services;

namespace VoiceRecorder.Tests.Services;

public sealed class SettingsServiceTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("VoiceRecorderTests_");
    private readonly AppPaths _paths;
    private readonly SettingsService _service;

    public SettingsServiceTests()
    {
        _paths = new AppPaths(
            RecordingsDirectory: Path.Combine(_root.FullName, "Recordings"),
            SettingsDirectory: Path.Combine(_root.FullName, "AppData"));
        _service = new SettingsService(_paths, NullLogger<SettingsService>.Instance);
    }

    [Fact]
    public void LoadSettings_WhenFileMissing_ReturnsDefaults()
    {
        // Act
        var settings = _service.LoadSettings();

        // Assert
        AssertDefaults(settings);
    }

    [Fact]
    public void SaveSettings_ThenLoadSettings_RoundTripsValues()
    {
        // Arrange
        var saved = new AudioSettings
        {
            SampleRate = 48000,
            BitsPerSample = 24,
            Channels = 1,
            Theme = ThemeVariant.Second,
            Mp3Bitrate = 256
        };

        // Act
        _service.SaveSettings(saved);
        var loaded = _service.LoadSettings();

        // Assert
        Assert.Equal(48000, loaded.SampleRate);
        Assert.Equal(24, loaded.BitsPerSample);
        Assert.Equal(1, loaded.Channels);
        Assert.Equal(ThemeVariant.Second, loaded.Theme);
        Assert.Equal(256, loaded.Mp3Bitrate);
    }

    [Fact]
    public void SaveSettings_WhenSettingsDirectoryMissing_CreatesSettingsFile()
    {
        // Arrange
        Assert.False(Directory.Exists(_paths.SettingsDirectory));

        // Act
        _service.SaveSettings(new AudioSettings());

        // Assert
        Assert.True(File.Exists(_paths.SettingsFilePath));
    }

    [Fact]
    public void SaveSettings_WithValidSettings_ReturnsTrueRaisesEventAndLeavesNoTempFile()
    {
        // Arrange
        int raised = 0;
        _service.SettingsSaved += (_, _) => raised++;

        // Act
        var saved = _service.SaveSettings(new AudioSettings { KeepMicrophoneArmed = false, PreRollMilliseconds = 500 });

        // Assert
        Assert.True(saved);
        Assert.Equal(1, raised);
        Assert.False(File.Exists(_paths.SettingsFilePath + ".tmp"));

        var loaded = _service.LoadSettings();
        Assert.False(loaded.KeepMicrophoneArmed);
        Assert.Equal(500, loaded.PreRollMilliseconds);
    }

    [Fact]
    public void SaveSettings_WithInvalidSettings_ReturnsFalseAndKeepsPreviousFile()
    {
        // Arrange
        _service.SaveSettings(new AudioSettings { SampleRate = 48000 });
        int raised = 0;
        _service.SettingsSaved += (_, _) => raised++;

        // Act
        var saved = _service.SaveSettings(new AudioSettings { SampleRate = 5 });

        // Assert
        Assert.False(saved);
        Assert.Equal(0, raised);
        Assert.Equal(48000, _service.LoadSettings().SampleRate);
    }

    [Fact]
    public void LoadSettings_FromFileWithoutNewFields_UsesDefaultsForThem()
    {
        // Arrange: a settings.json written by version 1.5
        WriteSettingsFile("{ \"SampleRate\": 48000, \"BitsPerSample\": 16, \"Channels\": 2 }");

        // Act
        var settings = _service.LoadSettings();

        // Assert
        Assert.Equal(48000, settings.SampleRate);
        Assert.True(settings.KeepMicrophoneArmed);
        Assert.Equal(1000, settings.PreRollMilliseconds);
    }

    [Fact]
    public void LoadSettings_WithCorruptedJson_ReturnsDefaults()
    {
        // Arrange
        WriteSettingsFile("{ \"SampleRate\": 48000, ");

        // Act
        var settings = _service.LoadSettings();

        // Assert
        AssertDefaults(settings);
    }

    [Fact]
    public void LoadSettings_WithOutOfRangeValues_ReturnsDefaults()
    {
        // Arrange
        WriteSettingsFile("{ \"SampleRate\": 5, \"BitsPerSample\": 16, \"Channels\": 2 }");

        // Act
        var settings = _service.LoadSettings();

        // Assert
        AssertDefaults(settings);
    }

    [Fact]
    public void LoadSettings_WithCommentsAndTrailingCommas_ReadsValues()
    {
        // Arrange
        WriteSettingsFile("""
            {
              // edited by hand
              "sampleRate": 96000,
            }
            """);

        // Act
        var settings = _service.LoadSettings();

        // Assert
        Assert.Equal(96000, settings.SampleRate);
    }

    [Fact]
    public void LoadSettings_FromFileWithoutPlaybackFields_UsesNormalSpeedAndDefaultOutput()
    {
        // Arrange: settings.json written by 1.5 (no playback fields)
        WriteSettingsFile("{ \"SampleRate\": 48000, \"BitsPerSample\": 16, \"Channels\": 2 }");

        // Act
        var settings = _service.LoadSettings();

        // Assert
        Assert.Equal(48000, settings.SampleRate);
        Assert.Equal(1.0, settings.PlaybackSpeed);
        Assert.Null(settings.PlaybackDeviceId);
        Assert.True(settings.MinimizeToTrayOnClose);
        Assert.True(settings.EnableGlobalHotkeys);
        Assert.Equal("Ctrl+Alt+R", settings.StartStopHotkey);
        Assert.Equal("Ctrl+Alt+P", settings.PauseResumeHotkey);
        Assert.Equal(SystemAudioMode.Off, settings.SystemAudioMode);
    }

    public void Dispose()
    {
        _root.Delete(recursive: true);
        GC.SuppressFinalize(this);
    }

    private void WriteSettingsFile(string json)
    {
        Directory.CreateDirectory(_paths.SettingsDirectory);
        File.WriteAllText(_paths.SettingsFilePath, json);
    }

    private static void AssertDefaults(AudioSettings settings)
    {
        var defaults = new AudioSettings();
        Assert.Equal(defaults.SampleRate, settings.SampleRate);
        Assert.Equal(defaults.BitsPerSample, settings.BitsPerSample);
        Assert.Equal(defaults.Channels, settings.Channels);
        Assert.Equal(defaults.Theme, settings.Theme);
    }
}
