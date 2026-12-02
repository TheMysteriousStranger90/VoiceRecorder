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
