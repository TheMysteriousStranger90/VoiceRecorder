using VoiceRecorder.Models;
using VoiceRecorder.Models.Enums;

namespace VoiceRecorder.Utils;

/// <summary>Search and filter rules of the Files page (pure, no UI types).</summary>
internal static class RecordingFilter
{
    public static bool Matches(RecordingFilterCriteria criteria, string name, string? note, string device, DateTime created)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        if (criteria.Device is not null && !string.Equals(criteria.Device, device, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (criteria.FromInclusive is { } from && created < from)
        {
            return false;
        }

        if (criteria.ToExclusive is { } to && created >= to)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(criteria.SearchText))
        {
            return true;
        }

        // Every word must occur in the name or in the note.
        foreach (string word in criteria.SearchText.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            bool found = name.Contains(word, StringComparison.CurrentCultureIgnoreCase)
                         || (note?.Contains(word, StringComparison.CurrentCultureIgnoreCase) ?? false);
            if (!found)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Creation-time range for a preset, relative to <paramref name="now"/> (local time). "Last 7 days" includes today.
    /// <see cref="DateRangePreset.Custom"/> returns the picked dates, the end date included.
    /// </summary>
    public static (DateTime? FromInclusive, DateTime? ToExclusive) RangeFor(
        DateRangePreset preset, DateTime now, DateTime? customFrom = null, DateTime? customTo = null)
    {
        var today = now.Date;
        return preset switch
        {
            DateRangePreset.Today => (today, null),
            DateRangePreset.Last7Days => (today.AddDays(-6), null),
            DateRangePreset.Last30Days => (today.AddDays(-29), null),
            DateRangePreset.Custom => (customFrom?.Date, customTo?.Date.AddDays(1)),
            _ => default((DateTime?, DateTime?))
        };
    }

    /// <summary>The device folder of a recording: the first segment of its path below the recordings root.</summary>
    public static string DeviceOf(string relativePath)
    {
        ArgumentNullException.ThrowIfNull(relativePath);
        int separator = relativePath.IndexOfAny(['\\', '/']);
        return separator > 0 ? relativePath[..separator] : string.Empty;
    }
}
