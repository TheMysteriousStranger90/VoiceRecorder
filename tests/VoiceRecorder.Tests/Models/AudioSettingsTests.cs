using VoiceRecorder.Models;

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
