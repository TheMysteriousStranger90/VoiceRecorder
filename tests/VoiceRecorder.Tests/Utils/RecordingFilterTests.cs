using VoiceRecorder.Models;
using VoiceRecorder.Models.Enums;
using VoiceRecorder.Utils;

namespace VoiceRecorder.Tests.Utils;

public sealed class RecordingFilterTests
{
    private static readonly DateTime Created = new(2026, 12, 3, 14, 30, 0, DateTimeKind.Local);

    [Fact]
    public void Matches_WithNoCriteria_ReturnsTrue()
    {
        // Act
        bool matches = RecordingFilter.Matches(RecordingFilterCriteria.None, "a.wav", null, "Mic", Created);

        // Assert
        Assert.True(matches);
    }

    [Theory]
    [InlineData("interview", true)]
    [InlineData("INTERVIEW", true)]
    [InlineData("interview budget", true)]
    [InlineData("budget interview", true)]
    [InlineData("interview salary", false)]
    [InlineData("  ", true)]
    public void Matches_WithSearchText_RequiresEveryWordInNameOrNote(string search, bool expected)
    {
        // Arrange
        var criteria = RecordingFilterCriteria.None with { SearchText = search };

        // Act
        bool matches = RecordingFilter.Matches(criteria, "Interview_2026.wav", "Talked about the budget", "Mic", Created);

        // Assert
        Assert.Equal(expected, matches);
    }

    [Fact]
    public void Matches_WithSearchTextAndNoNote_SearchesNameOnly()
    {
        // Arrange
        var criteria = RecordingFilterCriteria.None with { SearchText = "budget" };

        // Act
        bool matches = RecordingFilter.Matches(criteria, "Interview.wav", null, "Mic", Created);

        // Assert
        Assert.False(matches);
    }

    [Theory]
    [InlineData("Headset", true)]
    [InlineData("headset", true)]
    [InlineData("Webcam", false)]
    public void Matches_WithDevice_ComparesIgnoringCase(string device, bool expected)
    {
        // Arrange
        var criteria = RecordingFilterCriteria.None with { Device = device };

        // Act
        bool matches = RecordingFilter.Matches(criteria, "a.wav", null, "Headset", Created);

        // Assert
        Assert.Equal(expected, matches);
    }

    [Fact]
    public void Matches_WithDateRange_IncludesStartAndExcludesEnd()
    {
        // Arrange
        var criteria = RecordingFilterCriteria.None with
        {
            FromInclusive = Created,
            ToExclusive = Created.AddMinutes(1)
        };

        // Act
        bool atStart = RecordingFilter.Matches(criteria, "a.wav", null, "Mic", Created);
        bool beforeStart = RecordingFilter.Matches(criteria, "a.wav", null, "Mic", Created.AddTicks(-1));
        bool atEnd = RecordingFilter.Matches(criteria, "a.wav", null, "Mic", Created.AddMinutes(1));

        // Assert
        Assert.True(atStart);
        Assert.False(beforeStart);
        Assert.False(atEnd);
    }

    [Theory]
    [InlineData((int)DateRangePreset.Today, 0)]
    [InlineData((int)DateRangePreset.Last7Days, 6)]
    [InlineData((int)DateRangePreset.Last30Days, 29)]
    public void RangeFor_WithPreset_StartsAtMidnightIncludingToday(int preset, int daysBack)
    {
        // Act
        var (from, to) = RecordingFilter.RangeFor((DateRangePreset)preset, Created);

        // Assert
        Assert.Equal(Created.Date.AddDays(-daysBack), from);
        Assert.Null(to);
    }

    [Fact]
    public void RangeFor_All_HasNoBounds()
    {
        // Act
        var (from, to) = RecordingFilter.RangeFor(DateRangePreset.All, Created);

        // Assert
        Assert.Null(from);
        Assert.Null(to);
    }

    [Fact]
    public void RangeFor_Custom_IncludesTheWholeEndDay()
    {
        // Arrange
        var pickedFrom = new DateTime(2026, 11, 1, 9, 15, 0, DateTimeKind.Local);
        var pickedTo = new DateTime(2026, 11, 30, 0, 0, 0, DateTimeKind.Local);

        // Act
        var (from, to) = RecordingFilter.RangeFor(DateRangePreset.Custom, Created, pickedFrom, pickedTo);

        // Assert
        Assert.Equal(new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Local), from);
        Assert.Equal(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Local), to);
    }

    [Theory]
    [InlineData(@"Headset (USB)\rec.wav", "Headset (USB)")]
    [InlineData("Mic/rec.wav", "Mic")]
    [InlineData("rec.wav", "")]
    public void DeviceOf_ReturnsFirstPathSegment(string relativePath, string expected)
    {
        // Act
        string device = RecordingFilter.DeviceOf(relativePath);

        // Assert
        Assert.Equal(expected, device);
    }
}
