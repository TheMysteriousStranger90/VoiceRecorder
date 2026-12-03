using Microsoft.Extensions.Time.Testing;
using VoiceRecorder.Utils;

namespace VoiceRecorder.Tests.Utils;

public sealed class LevelMeterTests
{
    private static readonly TimeSpan Hold = TimeSpan.FromSeconds(2);

    [Theory]
    [InlineData(1.0, 0)]
    [InlineData(0.5, -6.02)]
    [InlineData(0.1, -20)]
    [InlineData(0.001, -60)]
    public void ToDbfs_ForAmplitude_ReturnsDecibelsRelativeToFullScale(double amplitude, double expectedDb)
    {
        // Act
        var db = LevelMeterMath.ToDbfs(amplitude);

        // Assert
        Assert.Equal(expectedDb, db, precision: 2);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-0.5)]
    [InlineData(0.00001)]
    public void ToDbfs_ForSilenceOrNegative_ReturnsBottomOfScale(double amplitude)
    {
        // Act
        var db = LevelMeterMath.ToDbfs(amplitude);

        // Assert
        Assert.Equal(LevelMeterMath.MinimumDb, db);
    }

    [Fact]
    public void ToDbfs_AboveFullScale_IsClampedToZero()
    {
        // Act
        var db = LevelMeterMath.ToDbfs(1.4);

        // Assert
        Assert.Equal(0, db);
    }

    [Theory]
    [InlineData(-60, 0)]
    [InlineData(-30, 0.5)]
    [InlineData(0, 1)]
    [InlineData(-90, 0)]
    public void ToFraction_ForDbfs_MapsScaleLinearly(double db, double expectedFraction)
    {
        // Act
        var fraction = LevelMeterMath.ToFraction(db);

        // Assert
        Assert.Equal(expectedFraction, fraction, precision: 6);
    }

    [Fact]
    public void Update_WithFullScalePeak_TurnsClipOn()
    {
        // Arrange
        var latch = new ClipLatch(new FakeTimeProvider(), Hold);

        // Act
        var clipping = latch.Update(1.0f);

        // Assert
        Assert.True(clipping);
    }

    [Fact]
    public void Update_BelowThreshold_StaysOff()
    {
        // Arrange
        var latch = new ClipLatch(new FakeTimeProvider(), Hold);

        // Act
        var clipping = latch.Update(0.98f);

        // Assert
        Assert.False(clipping);
    }

    [Fact]
    public void Update_AfterClip_StaysOnUntilHoldExpires()
    {
        // Arrange
        var time = new FakeTimeProvider();
        var latch = new ClipLatch(time, Hold);
        latch.Update(1.0f);

        // Act
        time.Advance(TimeSpan.FromSeconds(1.9));
        var stillClipping = latch.Update(0.2f);
        time.Advance(TimeSpan.FromSeconds(0.2));
        var afterHold = latch.Update(0.2f);

        // Assert
        Assert.True(stillClipping);
        Assert.False(afterHold);
    }

    [Fact]
    public void Reset_AfterClip_TurnsClipOff()
    {
        // Arrange
        var latch = new ClipLatch(new FakeTimeProvider(), Hold);
        latch.Update(1.0f);

        // Act
        latch.Reset();

        // Assert
        Assert.False(latch.IsClipping);
    }
}
