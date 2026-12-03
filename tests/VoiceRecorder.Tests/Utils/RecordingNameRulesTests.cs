using VoiceRecorder.Utils;

namespace VoiceRecorder.Tests.Utils;

public sealed class RecordingNameRulesTests
{
    [Theory]
    [InlineData("Meeting notes")]
    [InlineData("2026-12-03 interview (part 2)")]
    [InlineData("Звонок клиенту")]
    [InlineData("CONSOLE")]
    [InlineData("a.b")]
    public void Validate_WithValidName_ReturnsNull(string name)
    {
        // Act
        string? error = RecordingNameRules.Validate(name);

        // Assert
        Assert.Null(error);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("a/b")]
    [InlineData("a\\b")]
    [InlineData("what?")]
    [InlineData("a:b")]
    [InlineData("quote\"d")]
    [InlineData("name.")]
    [InlineData(" name")]
    [InlineData("name ")]
    [InlineData("CON")]
    [InlineData("com1")]
    [InlineData("Lpt9")]
    public void Validate_WithInvalidName_ReturnsError(string name)
    {
        // Act
        string? error = RecordingNameRules.Validate(name);

        // Assert
        Assert.NotNull(error);
    }

    [Fact]
    public void Validate_WithNameOverMaxLength_ReturnsError()
    {
        // Arrange
        string name = new('a', RecordingNameRules.MaxLength + 1);

        // Act
        string? error = RecordingNameRules.Validate(name);

        // Assert
        Assert.NotNull(error);
        Assert.Null(RecordingNameRules.Validate(new string('a', RecordingNameRules.MaxLength)));
    }
}
