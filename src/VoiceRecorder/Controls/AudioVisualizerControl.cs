using Avalonia;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Threading;
using VoiceRecorder.Utils;

namespace VoiceRecorder.Controls;

/// <summary>
/// Scrolling input-level visualizer: each bar is the RMS level of one 40 ms slice, newest on the right,
/// about 1.3 s of history, on the same −60…0 dBFS scale as the level meter (<see cref="LevelHistory"/>).
/// The animation timer runs only while the control is in the visual tree and has something to draw.
/// </summary>
/// <remarks>
/// The background is painted here, under the bars; the template's border only draws the outline on top.
/// (A templated control's children render after its own <see cref="Render"/>, so a template background
/// would cover the bars.)
/// </remarks>
internal sealed class AudioVisualizerControl : TemplatedControl
{
    private const int BarCount = 32;
    private const double DecayStep = 0.08;
    private const double BarSpacing = 2;

    // Relative gradient: one immutable brush serves every bar and every frame.
    private static readonly IImmutableBrush BarBrush = new ImmutableLinearGradientBrush(
        [
            new ImmutableGradientStop(0, Colors.Purple),
            new ImmutableGradientStop(0.5, Colors.Magenta),
            new ImmutableGradientStop(1.0, Color.FromRgb(255, 100, 255))
        ],
        startPoint: new RelativePoint(0, 1, RelativeUnit.Relative),
        endPoint: new RelativePoint(0, 0, RelativeUnit.Relative));

    private readonly LevelHistory _history = new(BarCount);
    private readonly DispatcherTimer _timer;
    private bool _isAttached;

    public static readonly StyledProperty<bool> IsActiveProperty =
        AvaloniaProperty.Register<AudioVisualizerControl, bool>(nameof(IsActive), defaultValue: false);

    public static readonly StyledProperty<float[]?> AudioSamplesProperty =
        AvaloniaProperty.Register<AudioVisualizerControl, float[]?>(nameof(AudioSamples), defaultValue: null);

    /// <summary>The latest captured block (interleaved); every new array is added to the current slice.</summary>
    public float[]? AudioSamples
    {
        get => GetValue(AudioSamplesProperty);
        set => SetValue(AudioSamplesProperty, value);
    }

    public bool IsActive
    {
        get => GetValue(IsActiveProperty);
        set => SetValue(IsActiveProperty, value);
    }

    static AudioVisualizerControl()
    {
        AudioSamplesProperty.Changed.AddClassHandler<AudioVisualizerControl>(
            (control, args) => control.OnAudioSamplesChanged(args));
        IsActiveProperty.Changed.AddClassHandler<AudioVisualizerControl>(
            (control, _) => control.EnsureAnimating());
        AffectsRender<AudioVisualizerControl>(BackgroundProperty, CornerRadiusProperty);
    }

    public AudioVisualizerControl()
    {
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        _timer.Tick += OnTimerTick;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _isAttached = true;
        EnsureAnimating();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _isAttached = false;
        _timer.Stop();
    }

    private void EnsureAnimating()
    {
        if (_isAttached && !_timer.IsEnabled && (IsActive || _history.HasVisibleBars))
        {
            _timer.Start();
        }
    }

    private void OnAudioSamplesChanged(AvaloniaPropertyChangedEventArgs args)
    {
        if (args.NewValue is float[] { Length: > 0 } samples)
        {
            _history.AddSamples(samples);
            EnsureAnimating();
        }
    }

    private void OnTimerTick(object? sender, EventArgs e)
    {
        if (IsActive)
        {
            _history.Tick();
        }
        else
        {
            _history.Decay(DecayStep);
        }

        InvalidateVisual();

        if (!IsActive && !_history.HasVisibleBars)
        {
            _timer.Stop();
        }
    }

    public override void Render(DrawingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var bounds = new Rect(Bounds.Size);
        var shape = new RoundedRect(bounds, CornerRadius);
        if (Background is { } background)
        {
            context.DrawRectangle(background, null, shape);
        }

        using (context.PushClip(shape))
        {
            double slot = bounds.Width / BarCount;
            var bars = _history.Bars;

            for (int i = 0; i < BarCount; i++)
            {
                double height = bars[i] * bounds.Height;
                if (height <= 0)
                {
                    continue;
                }

                context.FillRectangle(BarBrush, new Rect(
                    i * slot,
                    bounds.Height - height,
                    Math.Max(1, slot - BarSpacing),
                    height));
            }
        }
    }
}
