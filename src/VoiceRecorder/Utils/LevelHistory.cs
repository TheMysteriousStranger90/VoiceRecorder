namespace VoiceRecorder.Utils;

/// <summary>
/// Rolling input-level history for the bar visualizer: every <see cref="Tick"/> turns the samples received
/// since the previous tick into one RMS level and appends it as the newest (rightmost) bar. Bars use the
/// same dBFS scale as the level meter (<see cref="LevelMeterMath"/>), so both always agree.
/// </summary>
/// <remarks>Not thread-safe: the owner calls everything on the UI thread.</remarks>
internal sealed class LevelHistory(int barCount)
{
    private readonly double[] _bars = new double[barCount];
    private double _sumOfSquares;
    private long _sampleCount;
    private double _lastLevel;

    /// <summary>Bar heights as fractions of the meter scale (0 = −60 dBFS or quieter, 1 = 0 dBFS), oldest first.</summary>
    public IReadOnlyList<double> Bars => _bars;

    public bool HasVisibleBars => Array.Exists(_bars, bar => bar > 0);

    /// <summary>Adds captured samples (interleaved channels are fine for an RMS level).</summary>
    public void AddSamples(ReadOnlySpan<float> samples)
    {
        foreach (float sample in samples)
        {
            _sumOfSquares += sample * sample;
        }

        _sampleCount += samples.Length;
    }

    /// <summary>
    /// Appends the level of the samples since the last tick. A tick without new samples (capture packets
    /// do not line up with the timer) repeats the previous level instead of drawing a false dip.
    /// </summary>
    public void Tick()
    {
        if (_sampleCount > 0)
        {
            double rms = Math.Sqrt(_sumOfSquares / _sampleCount);
            _lastLevel = LevelMeterMath.ToFraction(LevelMeterMath.ToDbfs(rms));
            _sumOfSquares = 0;
            _sampleCount = 0;
        }

        Array.Copy(_bars, 1, _bars, 0, _bars.Length - 1);
        _bars[^1] = _lastLevel;
    }

    /// <summary>Lowers every bar by <paramref name="step"/> (microphone off): the history fades out.</summary>
    public void Decay(double step)
    {
        for (int i = 0; i < _bars.Length; i++)
        {
            _bars[i] = Math.Max(0, _bars[i] - step);
        }

        _lastLevel = 0;
        _sumOfSquares = 0;
        _sampleCount = 0;
    }
}
