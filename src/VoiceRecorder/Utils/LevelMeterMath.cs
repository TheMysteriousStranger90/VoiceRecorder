namespace VoiceRecorder.Utils;

/// <summary>Conversions for the input level meter (linear amplitude in [0, 1] → dBFS → bar fraction).</summary>
internal static class LevelMeterMath
{
    /// <summary>Bottom of the meter scale; quieter signals are shown as silence.</summary>
    public const double MinimumDb = -60;

    /// <summary>Above this level the bar turns yellow.</summary>
    public const double WarningDb = -12;

    /// <summary>Above this level the bar turns red: little headroom left before clipping.</summary>
    public const double DangerDb = -3;

    /// <summary>Converts a linear amplitude to dBFS, clamped to [<see cref="MinimumDb"/>, 0].</summary>
    public static double ToDbfs(double amplitude)
    {
        if (amplitude <= 0 || double.IsNaN(amplitude))
        {
            return MinimumDb;
        }

        return Math.Clamp(20 * Math.Log10(amplitude), MinimumDb, 0);
    }

    /// <summary>Position on the meter for a dBFS value: 0 at <see cref="MinimumDb"/>, 1 at 0 dBFS.</summary>
    public static double ToFraction(double dbfs) => (Math.Clamp(dbfs, MinimumDb, 0) - MinimumDb) / -MinimumDb;
}
