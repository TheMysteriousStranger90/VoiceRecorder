using System.Globalization;

namespace VoiceRecorder.Models;

/// <summary>An entry of the playback speed ComboBox.</summary>
internal sealed record PlaybackSpeedOption(double Value)
{
    public static IReadOnlyList<PlaybackSpeedOption> All { get; } =
        [new(0.5), new(0.75), new(1.0), new(1.25), new(1.5), new(2.0)];

    public static PlaybackSpeedOption Normal => All[2];

    /// <summary>The listed option closest to <paramref name="speed"/>.</summary>
    public static PlaybackSpeedOption Nearest(double speed) =>
        All.MinBy(option => Math.Abs(option.Value - speed)) ?? Normal;

    public override string ToString() => Value.ToString("0.##", CultureInfo.InvariantCulture) + "×";
}
