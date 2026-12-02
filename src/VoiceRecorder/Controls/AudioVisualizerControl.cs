using Avalonia;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Threading;

namespace VoiceRecorder.Controls;

/// <summary>
/// Bar visualizer for live audio. The animation timer runs only while the control is in the visual
/// tree and has something to draw: it starts when audio arrives or <see cref="IsActive"/> turns on,
/// and stops once the control is inactive and every bar has decayed to zero.
/// </summary>
internal sealed class AudioVisualizerControl : TemplatedControl
{
    private const int BarCount = 32;
    private const double MinimumBarHeight = 0.08;
    private const double AmplificationFactor = 15.0;
    private const double SmoothingFactor = 0.65;
    private const double DecaySpeed = 0.08;
    private const float BarSpacing = 1f;

    // Relative gradient: one immutable brush serves every bar and every frame.
    private static readonly IImmutableBrush BarBrush = new ImmutableLinearGradientBrush(
        [
            new ImmutableGradientStop(0, Colors.Purple),
            new ImmutableGradientStop(0.5, Colors.Magenta),
            new ImmutableGradientStop(1.0, Color.FromRgb(255, 100, 255))
        ],
        startPoint: new RelativePoint(0, 1, RelativeUnit.Relative),
        endPoint: new RelativePoint(0, 0, RelativeUnit.Relative));

    private readonly double[] _barHeights = new double[BarCount];
    private readonly float[] _audioData = new float[BarCount];
    private readonly DispatcherTimer _timer;
    private bool _isAttached;

    public static readonly StyledProperty<bool> IsActiveProperty =
        AvaloniaProperty.Register<AudioVisualizerControl, bool>(nameof(IsActive), defaultValue: false);

    public new static readonly StyledProperty<CornerRadius> CornerRadiusProperty =
        AvaloniaProperty.Register<AudioVisualizerControl, CornerRadius>(nameof(CornerRadius), new CornerRadius(0));

    public static readonly StyledProperty<float[]?> AudioSamplesProperty =
        AvaloniaProperty.Register<AudioVisualizerControl, float[]?>(nameof(AudioSamples), defaultValue: null);

    public float[]? AudioSamples
    {
        get => GetValue(AudioSamplesProperty);
        set => SetValue(AudioSamplesProperty, value);
    }

    public new CornerRadius CornerRadius
    {
        get => GetValue(CornerRadiusProperty);
        set => SetValue(CornerRadiusProperty, value);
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
        if (_isAttached && !_timer.IsEnabled && (IsActive || HasVisibleBars()))
        {
            _timer.Start();
        }
    }

    private bool HasVisibleBars() => Array.Exists(_barHeights, height => height > 0);

    private void OnAudioSamplesChanged(AvaloniaPropertyChangedEventArgs args)
    {
        if (args.NewValue is float[] { Length: > 0 } samples)
        {
            ProcessAudioData(samples);
            EnsureAnimating();
        }
    }

    private void ProcessAudioData(float[] samples)
    {
        int samplesPerBar = Math.Max(1, samples.Length / BarCount);

        for (int i = 0; i < BarCount; i++)
        {
            int startIndex = i * samplesPerBar;
            int endIndex = Math.Min(startIndex + samplesPerBar, samples.Length);
            if (startIndex >= endIndex)
            {
                _audioData[i] = 0;
                continue;
            }

            float sum = 0;
            float maxSample = 0;
            for (int j = startIndex; j < endIndex; j++)
            {
                float absSample = Math.Abs(samples[j]);
                sum += absSample;
                maxSample = Math.Max(maxSample, absSample);
            }

            float average = sum / (endIndex - startIndex);
            _audioData[i] = (average * 0.7f) + (maxSample * 0.3f);
        }
    }

    private void OnTimerTick(object? sender, EventArgs e)
    {
        UpdateBars();
        InvalidateVisual();

        if (!IsActive && !HasVisibleBars())
        {
            _timer.Stop();
        }
    }

    private void UpdateBars()
    {
        for (int i = 0; i < BarCount; i++)
        {
            if (IsActive)
            {
                double rawValue = _audioData[i] * AmplificationFactor;
                double targetHeight = rawValue > 0.001
                    ? Math.Min(1.0, Math.Log10(1 + (rawValue * 9)))
                    : MinimumBarHeight;

                _barHeights[i] = Math.Max(MinimumBarHeight,
                    (_barHeights[i] * SmoothingFactor) + (targetHeight * (1 - SmoothingFactor)));
            }
            else
            {
                _barHeights[i] = Math.Max(0, _barHeights[i] - DecaySpeed);
            }
        }
    }

    public override void Render(DrawingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var bounds = Bounds;
        context.FillRectangle(Brushes.Transparent, new Rect(bounds.Size));

        double barWidth = bounds.Width / BarCount;

        for (int i = 0; i < BarCount; i++)
        {
            double barHeight = _barHeights[i] * bounds.Height;
            if (barHeight <= 0)
            {
                continue;
            }

            var barRect = new Rect(
                i * barWidth,
                bounds.Height - barHeight,
                Math.Max(1, barWidth - BarSpacing),
                barHeight);

            context.FillRectangle(BarBrush, barRect);
        }
    }
}
