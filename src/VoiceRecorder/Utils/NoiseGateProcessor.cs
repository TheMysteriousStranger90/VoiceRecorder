namespace VoiceRecorder.Utils;

/// <summary>
/// Noise gate over interleaved float samples: silences the signal while every channel stays below the
/// threshold, and opens again as soon as it is exceeded. The gain moves linearly (attack / release)
/// instead of jumping, so opening and closing do not click, and a hold time keeps short pauses
/// between words from being chopped.
/// </summary>
/// <remarks>Stateful and not thread-safe: one instance per stream.</remarks>
internal sealed class NoiseGateProcessor
{
    public const float DefaultAttackMs = 5;
    public const float DefaultHoldMs = 150;
    public const float DefaultReleaseMs = 200;

    private readonly int _channels;
    private readonly float _threshold;
    private readonly float _attackStep;
    private readonly float _releaseStep;
    private readonly int _holdFrames;
    private int _holdRemaining;
    private float _gain;

    public NoiseGateProcessor(
        int sampleRate,
        int channels,
        float thresholdDb,
        float attackMs = DefaultAttackMs,
        float holdMs = DefaultHoldMs,
        float releaseMs = DefaultReleaseMs)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sampleRate, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(channels, 1);

        _channels = channels;
        _threshold = (float)Math.Pow(10, thresholdDb / 20.0);
        _attackStep = 1f / Math.Max(1f, sampleRate * attackMs / 1000f);
        _releaseStep = 1f / Math.Max(1f, sampleRate * releaseMs / 1000f);
        _holdFrames = (int)(sampleRate * holdMs / 1000f);
    }

    /// <summary>Current gain in [0, 1] (0 = gate closed).</summary>
    public float Gain => _gain;

    /// <summary>Applies the gate in place. <paramref name="samples"/> holds whole frames of interleaved channels.</summary>
    public void Process(Span<float> samples)
    {
        int frames = samples.Length / _channels;

        for (int frame = 0; frame < frames; frame++)
        {
            var frameSamples = samples.Slice(frame * _channels, _channels);

            float level = 0;
            foreach (float sample in frameSamples)
            {
                level = Math.Max(level, Math.Abs(sample));
            }

            if (level >= _threshold)
            {
                _holdRemaining = _holdFrames;
            }

            bool open = _holdRemaining > 0;
            if (_holdRemaining > 0 && level < _threshold)
            {
                _holdRemaining--;
            }

            _gain = open
                ? Math.Min(1f, _gain + _attackStep)
                : Math.Max(0f, _gain - _releaseStep);

            for (int channel = 0; channel < frameSamples.Length; channel++)
            {
                frameSamples[channel] *= _gain;
            }
        }
    }
}
