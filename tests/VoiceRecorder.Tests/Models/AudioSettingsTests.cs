using VoiceRecorder.Models;
using VoiceRecorder.Models.Enums;

namespace VoiceRecorder.Tests.Models;

public sealed class AudioSettingsTests
{
    [Fact]
    public void IsValid_WithDefaults_ReturnsTrue()
    {
        // Arrange
        var settings = new AudioSettings();

        // Act
        var isValid = settings.IsValid();

        // Assert
        Assert.True(isValid);
    }

    [Theory]
    [InlineData(999, false)]
    [InlineData(1000, true)]
    [InlineData(200000, true)]
    [InlineData(200001, false)]
    public void IsValid_ForSampleRateBoundaries_ReturnsExpected(int sampleRate, bool expected)
    {
        // Arrange
        var settings = new AudioSettings { SampleRate = sampleRate };

        // Act
        var isValid = settings.IsValid();

        // Assert
        Assert.Equal(expected, isValid);
    }

    [Theory]
    [InlineData(8, true)]
    [InlineData(16, true)]
    [InlineData(24, true)]
    [InlineData(32, true)]
    [InlineData(12, false)]
    [InlineData(64, false)]
    public void IsValid_ForBitsPerSample_ReturnsExpected(int bitsPerSample, bool expected)
    {
        // Arrange
        var settings = new AudioSettings { BitsPerSample = bitsPerSample };

        // Act
        var isValid = settings.IsValid();

        // Assert
        Assert.Equal(expected, isValid);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(3, false)]
    public void IsValid_ForChannels_ReturnsExpected(int channels, bool expected)
    {
        // Arrange
        var settings = new AudioSettings { Channels = channels };

        // Act
        var isValid = settings.IsValid();

        // Assert
        Assert.Equal(expected, isValid);
    }

    [Theory]
    [InlineData(OutputFormat.Aac, 44100, 16, true)]
    [InlineData(OutputFormat.Aac, 22050, 16, false)]
    [InlineData(OutputFormat.Aac, 48000, 24, false)]
    [InlineData(OutputFormat.Mp3, 32000, 16, true)]
    [InlineData(OutputFormat.Mp3, 16000, 16, false)]
    [InlineData(OutputFormat.Wav, 16000, 24, true)]
    public void IsValid_ForCompressedFormat_EnforcesEncoderLimits(OutputFormat format, int sampleRate, int bits, bool expected)
    {
        // Arrange
        var settings = new AudioSettings { OutputFormat = format, SampleRate = sampleRate, BitsPerSample = bits };

        // Act
        var isValid = settings.IsValid();

        // Assert
        Assert.Equal(expected, isValid);
    }

    [Fact]
    public void IsValid_ForMonoMp3AboveMonoRange_ReturnsFalse()
    {
        // Arrange: the Windows MP3 encoder caps mono at 128 kbps
        var settings = new AudioSettings { OutputFormat = OutputFormat.Mp3, Channels = 1, Mp3Bitrate = 192 };

        // Act
        var isValid = settings.IsValid();

        // Assert
        Assert.False(isValid);
    }

    [Fact]
    public void IsValid_ForMonoWavWithStereoOnlyMp3Bitrate_ReturnsTrue()
    {
        // Arrange: the stored MP3 bitrate must not invalidate settings that do not record MP3
        var settings = new AudioSettings { OutputFormat = OutputFormat.Wav, Channels = 1, Mp3Bitrate = 320 };

        // Act
        var isValid = settings.IsValid();

        // Assert
        Assert.True(isValid);
    }

    [Theory]
    [InlineData(96, true)]
    [InlineData(192, true)]
    [InlineData(100, false)]
    [InlineData(256, false)]
    public void IsValid_ForAacBitrate_AcceptsOnlyDocumentedValues(int bitrate, bool expected)
    {
        // Arrange
        var settings = new AudioSettings { AacBitrate = bitrate };

        // Act
        var isValid = settings.IsValid();

        // Assert
        Assert.Equal(expected, isValid);
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(3000, true)]
    [InlineData(3001, false)]
    public void IsValid_ForPreRollBoundaries_ReturnsExpected(int preRollMilliseconds, bool expected)
    {
        // Arrange
        var settings = new AudioSettings { PreRollMilliseconds = preRollMilliseconds };

        // Act
        var isValid = settings.IsValid();

        // Assert
        Assert.Equal(expected, isValid);
    }

    [Theory]
    [InlineData(0.49, false)]
    [InlineData(0.5, true)]
    [InlineData(2.0, true)]
    [InlineData(2.01, false)]
    public void IsValid_ForPlaybackSpeedBoundaries_ReturnsExpected(double speed, bool expected)
    {
        // Arrange
        var settings = new AudioSettings { PlaybackSpeed = speed };

        // Act
        var isValid = settings.IsValid();

        // Assert
        Assert.Equal(expected, isValid);
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("Ctrl+Alt+F9", true)]
    [InlineData("Shift+R", false)]
    [InlineData("Ctrl+Nope", false)]
    public void IsValid_ForStoredHotkey_AcceptsEmptyOrValidGesture(string hotkey, bool expected)
    {
        // Arrange
        var settings = new AudioSettings { PauseResumeHotkey = hotkey };

        // Act
        var isValid = settings.IsValid();

        // Assert
        Assert.Equal(expected, isValid);
    }

    [Theory]
    [InlineData(63, false)]
    [InlineData(64, true)]
    [InlineData(320, true)]
    [InlineData(321, false)]
    public void IsValid_ForMp3BitrateBoundaries_ReturnsExpected(int bitrate, bool expected)
    {
        // Arrange
        var settings = new AudioSettings { Mp3Bitrate = bitrate };

        // Act
        var isValid = settings.IsValid();

        // Assert
        Assert.Equal(expected, isValid);
    }
}
