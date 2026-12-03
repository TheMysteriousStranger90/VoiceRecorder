using VoiceRecorder.Models.Enums;

namespace VoiceRecorder.Models;

/// <summary>An entry of the date filter ComboBox.</summary>
internal sealed record DateRangeOption(DateRangePreset Preset, string Label)
{
    public static IReadOnlyList<DateRangeOption> All { get; } =
    [
        new(DateRangePreset.All, "Any date"),
        new(DateRangePreset.Today, "Today"),
        new(DateRangePreset.Last7Days, "Last 7 days"),
        new(DateRangePreset.Last30Days, "Last 30 days"),
        new(DateRangePreset.Custom, "Custom range…")
    ];

    public override string ToString() => Label;
}
