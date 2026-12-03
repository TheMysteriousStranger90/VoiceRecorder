using VoiceRecorder.Utils;

namespace VoiceRecorder.Tests.Utils;

public sealed class LevelHistoryTests
{
    [Theory]
    [InlineData(-6.0)]
    [InlineData(-20.0)]
    [InlineData(-40.0)]
    public void Tick_WithSine_ShowsItsRmsOnTheMeterScale(double peakDbfs)
    {
        // Arrange: a sine's RMS is 3 dB below its peak.
        var history = new LevelHistory(8);
        var sine = Sine(Math.Pow(10, peakDbfs / 20), 1920);

        // Act
        history.AddSamples(sine);
        history.Tick();

        // Assert
        double expected = LevelMeterMath.ToFraction(peakDbfs - 3.01);
        Assert.Equal(expected, history.Bars[^1], 3);
    }

    [Fact]
    public void Tick_ScrollsNewestLevelInFromTheRight()
    {
        // Arrange
        var history = new LevelHistory(3);

        // Act
        history.AddSamples(Sine(1.0, 960));
        history.Tick();
        history.AddSamples(Sine(0.01, 960));
        history.Tick();

        // Assert
        Assert.Equal(0, history.Bars[0]);
        Assert.Equal(LevelMeterMath.ToFraction(-3.01), history.Bars[1], 3);
        Assert.Equal(LevelMeterMath.ToFraction(-43.01), history.Bars[2], 3);
    }

    [Fact]
    public void Tick_WithoutNewSamples_RepeatsTheLastLevel()
    {
        // Arrange
        var history = new LevelHistory(2);
        history.AddSamples(Sine(0.5, 960));
        history.Tick();

        // Act
        history.Tick();

        // Assert
        Assert.Equal(history.Bars[0], history.Bars[1]);
        Assert.True(history.Bars[1] > 0.8);
    }

    [Fact]
    public void Tick_LoudSignals_DoNotSaturateBeforeFullScale()
    {
        // Arrange: -20 and -6 dBFS must look different (the old visualizer pinned both at the top).
        var quiet = new LevelHistory(1);
        var loud = new LevelHistory(1);

        // Act
        quiet.AddSamples(Sine(0.1, 960));
        quiet.Tick();
        loud.AddSamples(Sine(0.5, 960));
        loud.Tick();

        // Assert
        Assert.InRange(loud.Bars[0] - quiet.Bars[0], 0.2, 0.3);
        Assert.True(loud.Bars[0] < 1.0);
    }

    [Fact]
    public void Decay_LowersBarsToZero()
    {
        // Arrange
        var history = new LevelHistory(2);
        history.AddSamples(Sine(0.5, 960));
        history.Tick();

        // Act
        for (int i = 0; i < 20; i++)
        {
            history.Decay(0.08);
        }

        // Assert
        Assert.False(history.HasVisibleBars);
    }

    private static float[] Sine(double amplitude, int samples) =>
        Enumerable.Range(0, samples).Select(i => (float)(amplitude * Math.Sin(2 * Math.PI * 440 * i / 48000.0))).ToArray();
}
