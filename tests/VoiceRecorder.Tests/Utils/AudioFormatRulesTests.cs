using VoiceRecorder.Models.Enums;
using VoiceRecorder.Utils;

namespace VoiceRecorder.Tests.Utils;

public sealed class AudioFormatRulesTests
{
    [Theory]
    [InlineData(OutputFormat.Mp3, 32000, true)]
    [InlineData(OutputFormat.Mp3, 44100, true)]
    [InlineData(OutputFormat.Mp3, 48000, true)]
    [InlineData(OutputFormat.Mp3, 22050, false)]
    [InlineData(OutputFormat.Mp3, 96000, false)]
    [InlineData(OutputFormat.Aac, 44100, true)]
    [InlineData(OutputFormat.Aac, 48000, true)]
    [InlineData(OutputFormat.Aac, 32000, false)]
    [InlineData(OutputFormat.Aac, 16000, false)]
    [InlineData(OutputFormat.Wav, 8000, true)]
    [InlineData(OutputFormat.Wav, 192000, true)]
    public void IsSupported_ForSampleRateAt16BitStereo_MatchesEncoderDocumentation(
        OutputFormat format, int sampleRate, bool expected)
    {
        // Act
        var supported = AudioFormatRules.IsSupported(format, sampleRate, bitsPerSample: 16, channels: 2);

        // Assert
        Assert.Equal(expected, supported);
    }

    [Theory]
    [InlineData(OutputFormat.Mp3, 24)]
    [InlineData(OutputFormat.Mp3, 32)]
    [InlineData(OutputFormat.Aac, 8)]
    [InlineData(OutputFormat.Aac, 24)]
    public void IsSupported_CompressedFormatWithNon16BitInput_ReturnsFalse(OutputFormat format, int bits)
    {
        // Act
        var supported = AudioFormatRules.IsSupported(format, sampleRate: 44100, bits, channels: 2);

        // Assert
        Assert.False(supported);
    }

    [Theory]
    [InlineData(OutputFormat.Aac, 96, true)]
    [InlineData(OutputFormat.Aac, 128, true)]
    [InlineData(OutputFormat.Aac, 160, true)]
    [InlineData(OutputFormat.Aac, 192, true)]
    [InlineData(OutputFormat.Aac, 64, false)]
    [InlineData(OutputFormat.Aac, 256, false)]
    [InlineData(OutputFormat.Mp3, 48, true)]
    [InlineData(OutputFormat.Mp3, 32, false)]
    [InlineData(OutputFormat.Mp3, 320, true)]
    [InlineData(OutputFormat.Mp3, 100, false)]
    [InlineData(OutputFormat.Mp3, 384, false)]
    [InlineData(OutputFormat.Wav, 128, false)]
    public void IsBitrateSupported_ForFormat_MatchesEncoderDocumentation(OutputFormat format, int kbps, bool expected)
    {
        // Act
        var supported = AudioFormatRules.IsBitrateSupported(format, kbps);

        // Assert
        Assert.Equal(expected, supported);
    }

    [Theory]
    [InlineData(1, 48, true)]
    [InlineData(1, 128, true)]
    [InlineData(1, 160, false)]
    [InlineData(1, 320, false)]
    [InlineData(2, 64, false)]
    [InlineData(2, 96, true)]
    [InlineData(2, 320, true)]
    public void IsBitrateSupported_ForMp3Channels_MatchesMeasuredEncoderRange(int channels, int kbps, bool expected)
    {
        // Act
        var supported = AudioFormatRules.IsBitrateSupported(OutputFormat.Mp3, kbps, channels);

        // Assert
        Assert.Equal(expected, supported);
    }

    [Theory]
    [InlineData(22050, 32000)]
    [InlineData(40000, 44100)]
    [InlineData(46050, 48000)]
    [InlineData(96000, 48000)]
    public void Nearest_ForMp3SampleRates_PicksClosestAllowedValue(int requested, int expected)
    {
        // Act
        var nearest = AudioFormatRules.Nearest(AudioFormatRules.SampleRates(OutputFormat.Mp3), requested);

        // Assert
        Assert.Equal(expected, nearest);
    }

    [Fact]
    public void Nearest_WithTie_PrefersHigherValue()
    {
        // Act
        var nearest = AudioFormatRules.Nearest([100, 200], 150);

        // Assert
        Assert.Equal(200, nearest);
    }

    [Fact]
    public void BitratesKbps_ForWav_IsEmpty()
    {
        // Act
        var bitrates = AudioFormatRules.BitratesKbps(OutputFormat.Wav);

        // Assert
        Assert.Empty(bitrates);
    }
}
