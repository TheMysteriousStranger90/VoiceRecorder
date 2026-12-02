using VoiceRecorder.Models.Enums;
using VoiceRecorder.Utils;

namespace VoiceRecorder.Tests.Utils;

public sealed class AudioFilePathHelperTests
{
    private const string RecordingsRoot = @"C:\Recordings";

    private static readonly DateTimeOffset Timestamp = new(2026, 12, 2, 14, 5, 9, TimeSpan.FromHours(2));

    [Fact]
    public void BuildRecordingPath_WithValidDevice_PutsTimestampedFileInDeviceFolder()
    {
        // Act
        var path = AudioFilePathHelper.BuildRecordingPath(
            RecordingsRoot, "Microphone (USB Audio)", OutputFormat.Wav, Timestamp);

        // Assert
        Assert.Equal(@"C:\Recordings\Microphone (USB Audio)\Recording_2026-12-02_14-05-09.wav", path);
    }

    [Theory]
    [InlineData(OutputFormat.Wav, ".wav")]
    [InlineData(OutputFormat.Mp3, ".mp3")]
    [InlineData(OutputFormat.Aac, ".m4a")]
    [InlineData(OutputFormat.Flac, ".flac")]
    public void BuildRecordingPath_ForEachFormat_UsesMatchingExtension(OutputFormat format, string expectedExtension)
    {
        // Act
        var path = AudioFilePathHelper.BuildRecordingPath(RecordingsRoot, "Mic", format, Timestamp);

        // Assert
        Assert.Equal(expectedExtension, Path.GetExtension(path));
    }

    [Fact]
    public void BuildRecordingPath_WithInvalidFileNameChars_ReplacesThemWithUnderscore()
    {
        // Act
        var path = AudioFilePathHelper.BuildRecordingPath(RecordingsRoot, "Mic: <Headset>|1", OutputFormat.Wav, Timestamp);

        // Assert
        Assert.Equal("Mic_ _Headset__1", GetDeviceFolder(path));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("...")]
    public void BuildRecordingPath_WithBlankOrDotsOnlyDevice_UsesUnknownFolder(string deviceName)
    {
        // Act
        var path = AudioFilePathHelper.BuildRecordingPath(RecordingsRoot, deviceName, OutputFormat.Wav, Timestamp);

        // Assert
        Assert.Equal("Unknown", GetDeviceFolder(path));
    }

    [Fact]
    public void BuildRecordingPath_WithLongDeviceName_TruncatesTo50Characters()
    {
        // Arrange
        var deviceName = new string('a', 80);

        // Act
        var path = AudioFilePathHelper.BuildRecordingPath(RecordingsRoot, deviceName, OutputFormat.Wav, Timestamp);

        // Assert
        Assert.Equal(new string('a', 50), GetDeviceFolder(path));
    }

    [Fact]
    public void BuildRecordingPath_WhenTruncationEndsWithSpaceOrDot_TrimsTrailingCharacters()
    {
        // Arrange: characters 49 and 50 are '.' and ' ', which Windows rejects at the end of a folder name
        var deviceName = new string('a', 48) + ". Bluetooth Headset";

        // Act
        var path = AudioFilePathHelper.BuildRecordingPath(RecordingsRoot, deviceName, OutputFormat.Wav, Timestamp);

        // Assert
        Assert.Equal(new string('a', 48), GetDeviceFolder(path));
    }

    [Fact]
    public void MakeUnique_WhenPathIsFree_ReturnsItUnchanged()
    {
        // Act
        var path = AudioFilePathHelper.MakeUnique(@"C:\Recordings\Mic\Recording.wav", _ => false);

        // Assert
        Assert.Equal(@"C:\Recordings\Mic\Recording.wav", path);
    }

    [Fact]
    public void MakeUnique_WhenPathAndFirstSuffixTaken_ReturnsNextFreeSuffix()
    {
        // Arrange
        HashSet<string> taken = [@"C:\Recordings\Mic\Recording.wav", @"C:\Recordings\Mic\Recording_2.wav"];

        // Act
        var path = AudioFilePathHelper.MakeUnique(@"C:\Recordings\Mic\Recording.wav", taken.Contains);

        // Assert
        Assert.Equal(@"C:\Recordings\Mic\Recording_3.wav", path);
    }

    private static string GetDeviceFolder(string path) =>
        Path.GetFileName(Path.GetDirectoryName(path))!;
}
