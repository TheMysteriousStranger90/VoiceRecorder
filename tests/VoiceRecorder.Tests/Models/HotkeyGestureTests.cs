using VoiceRecorder.Models;
using VoiceRecorder.Models.Enums;

namespace VoiceRecorder.Tests.Models;

public sealed class HotkeyGestureTests
{
    [Theory]
    [InlineData("Ctrl+Alt+R", "Ctrl+Alt+R", 0x52)]
    [InlineData("alt + ctrl + r", "Ctrl+Alt+R", 0x52)]
    [InlineData("Control+Shift+5", "Ctrl+Shift+5", 0x35)]
    [InlineData("Win+F9", "Win+F9", 0x78)]
    [InlineData("Ctrl+F24", "Ctrl+F24", 0x87)]
    [InlineData("Ctrl+Alt+Space", "Ctrl+Alt+Space", 0x20)]
    [InlineData("Ctrl+Alt+Prior", "Ctrl+Alt+PageUp", 0x21)]
    [InlineData("Ctrl+Alt+Del", "Ctrl+Alt+Delete", 0x2E)]
    public void TryParse_WithValidText_ReturnsCanonicalGesture(string text, string expected, int virtualKey)
    {
        // Act
        bool parsed = HotkeyGesture.TryParse(text, out var gesture);

        // Assert
        Assert.True(parsed);
        Assert.Equal(expected, gesture!.ToString());
        Assert.Equal(virtualKey, gesture.VirtualKey);
    }

    [Theory]
    [InlineData("")]
    [InlineData("R")]
    [InlineData("Shift+R")]
    [InlineData("Ctrl+")]
    [InlineData("Ctrl+Alt")]
    [InlineData("Hyper+R")]
    [InlineData("Ctrl+F25")]
    [InlineData("Ctrl+Escape")]
    [InlineData("Ctrl+RR")]
    public void TryParse_WithInvalidText_ReturnsFalse(string text)
    {
        // Act
        bool parsed = HotkeyGesture.TryParse(text, out var gesture);

        // Assert
        Assert.False(parsed);
        Assert.Null(gesture);
    }

    [Theory]
    [InlineData("D7", "Ctrl+Alt+7")]
    [InlineData("F5", "Ctrl+Alt+F5")]
    [InlineData("PageDown", "Ctrl+Alt+PageDown")]
    [InlineData("r", "Ctrl+Alt+R")]
    public void TryCreate_FromAvaloniaKeyName_BuildsGesture(string keyName, string expected)
    {
        // Act
        var gesture = HotkeyGesture.TryCreate(HotkeyModifiers.Control | HotkeyModifiers.Alt, keyName);

        // Assert
        Assert.Equal(expected, gesture?.ToString());
    }

    [Theory]
    [InlineData("LeftCtrl")]
    [InlineData("LeftAlt")]
    [InlineData("Escape")]
    [InlineData("")]
    public void TryCreate_WithModifierOrUnsupportedKey_ReturnsNull(string keyName)
    {
        // Act
        var gesture = HotkeyGesture.TryCreate(HotkeyModifiers.Control, keyName);

        // Assert
        Assert.Null(gesture);
    }

    [Fact]
    public void TryCreate_WithShiftOnly_ReturnsNull()
    {
        // Act
        var gesture = HotkeyGesture.TryCreate(HotkeyModifiers.Shift, "R");

        // Assert
        Assert.Null(gesture);
    }

    [Fact]
    public void ToString_RoundTripsThroughTryParse()
    {
        // Arrange
        var original = HotkeyGesture.TryCreate(HotkeyModifiers.Win | HotkeyModifiers.Shift | HotkeyModifiers.Control, "F12")!;

        // Act
        bool ok = HotkeyGesture.TryParse(original.ToString(), out var parsed);

        // Assert
        Assert.True(ok);
        Assert.Equal("Ctrl+Shift+Win+F12", original.ToString());
        Assert.Equal(original, parsed);
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("Ctrl+Alt+P", true)]
    [InlineData("Shift+P", false)]
    public void Validate_AcceptsEmptyOrValidText(string text, bool valid)
    {
        // Act
        string? error = HotkeyGesture.Validate(text);

        // Assert
        Assert.Equal(valid, error is null);
    }

    [Fact]
    public void Defaults_AreCtrlAltRAndCtrlAltP()
    {
        // Assert
        Assert.Equal("Ctrl+Alt+R", HotkeyGesture.DefaultStartStop.ToString());
        Assert.Equal("Ctrl+Alt+P", HotkeyGesture.DefaultPauseResume.ToString());
    }
}
