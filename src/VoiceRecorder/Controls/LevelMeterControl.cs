using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using VoiceRecorder.Utils;

namespace VoiceRecorder.Controls;

/// <summary>
/// Horizontal input meter on a dBFS scale (−60…0): the bar shows the average level, a thin marker the
/// peak. Zones: green below −12 dBFS, yellow up to −3 dBFS, red above. Redraws only when a value changes.
/// </summary>
internal sealed class LevelMeterControl : Control
{
    private static readonly IImmutableSolidColorBrush TrackBrush = new ImmutableSolidColorBrush(Color.FromArgb(60, 255, 255, 255));
    private static readonly IImmutableSolidColorBrush SafeBrush = new ImmutableSolidColorBrush(Color.FromRgb(0x3C, 0xC8, 0x6E));
    private static readonly IImmutableSolidColorBrush WarningBrush = new ImmutableSolidColorBrush(Color.FromRgb(0xF2, 0xC2, 0x3C));
    private static readonly IImmutableSolidColorBrush DangerBrush = new ImmutableSolidColorBrush(Color.FromRgb(0xE8, 0x3B, 0x3B));
    private static readonly IImmutableSolidColorBrush PeakBrush = new ImmutableSolidColorBrush(Colors.White);
    private static readonly ImmutablePen TickPen = new(new ImmutableSolidColorBrush(Color.FromArgb(90, 255, 255, 255)), 1);

    private static readonly double[] TickDbValues = [-40, -20, LevelMeterMath.WarningDb, -6, LevelMeterMath.DangerDb];

    public static readonly StyledProperty<double> LevelProperty =
        AvaloniaProperty.Register<LevelMeterControl, double>(nameof(Level));

    public static readonly StyledProperty<double> PeakProperty =
        AvaloniaProperty.Register<LevelMeterControl, double>(nameof(Peak));

    static LevelMeterControl()
    {
        AffectsRender<LevelMeterControl>(LevelProperty, PeakProperty);
    }

    /// <summary>Average (linear) amplitude in [0, 1].</summary>
    public double Level
    {
        get => GetValue(LevelProperty);
        set => SetValue(LevelProperty, value);
    }

    /// <summary>Peak (linear) amplitude in [0, 1].</summary>
    public double Peak
    {
        get => GetValue(PeakProperty);
        set => SetValue(PeakProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var bounds = new Rect(Bounds.Size);
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        context.FillRectangle(TrackBrush, bounds, 3);

        double warningX = bounds.Width * LevelMeterMath.ToFraction(LevelMeterMath.WarningDb);
        double dangerX = bounds.Width * LevelMeterMath.ToFraction(LevelMeterMath.DangerDb);
        double levelX = bounds.Width * LevelMeterMath.ToFraction(LevelMeterMath.ToDbfs(Level));

        // Fill each zone up to the current level.
        FillSegment(context, SafeBrush, 0, Math.Min(levelX, warningX), bounds.Height);
        FillSegment(context, WarningBrush, warningX, Math.Min(levelX, dangerX), bounds.Height);
        FillSegment(context, DangerBrush, dangerX, levelX, bounds.Height);

        foreach (double db in TickDbValues)
        {
            double x = bounds.Width * LevelMeterMath.ToFraction(db);
            context.DrawLine(TickPen, new Point(x, 0), new Point(x, bounds.Height));
        }

        if (Peak > 0)
        {
            double peakX = bounds.Width * LevelMeterMath.ToFraction(LevelMeterMath.ToDbfs(Peak));
            context.FillRectangle(PeakBrush, new Rect(Math.Max(0, peakX - 1.5), 0, 3, bounds.Height));
        }
    }

    private static void FillSegment(DrawingContext context, IBrush brush, double fromX, double toX, double height)
    {
        if (toX > fromX)
        {
            context.FillRectangle(brush, new Rect(fromX, 0, toX - fromX, height));
        }
    }
}
