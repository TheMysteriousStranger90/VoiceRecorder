namespace VoiceRecorder.Utils;

/// <summary>
/// Mixes system audio (WASAPI loopback) into the microphone signal. The microphone is the clock: every
/// microphone block takes the same number of frames from a FIFO that the loopback thread fills.
/// </summary>
/// <remarks>
/// <para>
/// Two independent sound cards never run at exactly the same rate, and loopback delivers in bursts (or
/// not at all while nothing plays). The FIFO therefore works as a jitter buffer: it starts handing out
/// audio once <see cref="PrimeMilliseconds"/> are buffered, pads with silence if it runs dry (and
/// primes again), and drops the oldest audio when more than <see cref="MaxMilliseconds"/> pile up, so the
/// two sources never drift apart by more than that.
/// </para>
/// <para>
/// System audio arrives already resampled to the microphone rate, with any channel count: equal counts
/// are copied, otherwise it is averaged to mono and spread over the microphone channels.
/// <see cref="Push"/> (loopback thread) and <see cref="MixInto"/> (capture thread) may run concurrently.
/// </para>
/// </remarks>
internal sealed class SystemAudioMixer
{
    public const int PrimeMilliseconds = 60;
    public const int MaxMilliseconds = 200;

    private readonly Lock _lock = new();
    private readonly int _channels;
    private readonly int _primeFrames;
    private readonly int _maxFrames;
    private readonly float[] _fifo;
    private readonly float _microphoneGain;
    private readonly float _systemGain;
    private int _head;
    private int _count;
    private bool _primed;
    private float[] _scratch = [];

    /// <param name="sampleRate">Microphone sample rate (system audio must already be at this rate).</param>
    /// <param name="channels">Microphone channel count.</param>
    /// <param name="microphoneGain">0 records only the system audio (the microphone still provides the clock).</param>
    /// <param name="systemGain">Level of the system audio in the mix.</param>
    public SystemAudioMixer(int sampleRate, int channels, float microphoneGain, float systemGain)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sampleRate, 1000);
        ArgumentOutOfRangeException.ThrowIfLessThan(channels, 1);

        _channels = channels;
        _microphoneGain = microphoneGain;
        _systemGain = systemGain;
        _primeFrames = (int)((long)sampleRate * PrimeMilliseconds / 1000);
        _maxFrames = (int)((long)sampleRate * MaxMilliseconds / 1000);

        // Room for a burst on top of the limit before it is trimmed.
        _fifo = new float[2 * _maxFrames * channels];
    }

    /// <summary>System audio frames waiting to be mixed.</summary>
    public int BufferedFrames
    {
        get
        {
            lock (_lock) return _count / _channels;
        }
    }

    /// <summary>Loopback thread: queues interleaved system audio with <paramref name="sourceChannels"/> channels.</summary>
    public void Push(ReadOnlySpan<float> samples, int sourceChannels)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sourceChannels, 1);

        int frames = samples.Length / sourceChannels;
        lock (_lock)
        {
            for (int frame = 0; frame < frames; frame++)
            {
                var source = samples.Slice(frame * sourceChannels, sourceChannels);
                if (sourceChannels == _channels)
                {
                    foreach (float sample in source)
                    {
                        Enqueue(sample);
                    }
                }
                else
                {
                    float sum = 0;
                    foreach (float sample in source)
                    {
                        sum += sample;
                    }

                    float mono = sum / sourceChannels;
                    for (int c = 0; c < _channels; c++)
                    {
                        Enqueue(mono);
                    }
                }
            }

            // Drift (or a stalled microphone): keep only the newest audio, at the priming level.
            if (_count / _channels > _maxFrames)
            {
                Drop(_count - (_primeFrames * _channels));
            }
        }
    }

    /// <summary>Capture thread: mixes the next system audio into <paramref name="microphone"/> (interleaved, in place).</summary>
    public void MixInto(Span<float> microphone)
    {
        int samples = microphone.Length - (microphone.Length % _channels);
        if (_scratch.Length < samples)
        {
            _scratch = new float[samples];
        }

        var system = _scratch.AsSpan(0, samples);
        int taken = Take(system);

        // What the FIFO holds is the most recent system audio, so it belongs at the end of the block. This
        // matters for the pre-roll: that long block of past microphone audio is mixed when recording starts,
        // and the little system audio captured so far must land at its end, not a second too early.
        if (taken < samples)
        {
            system[..taken].CopyTo(system[(samples - taken)..]);
            system[..(samples - taken)].Clear();
        }

        for (int i = 0; i < samples; i++)
        {
            float mixed = (microphone[i] * _microphoneGain) + (system[i] * _systemGain);
            microphone[i] = Math.Clamp(mixed, -1f, 1f);
        }
    }

    /// <summary>Forgets queued system audio, e.g. after a pause, so stale audio is not mixed in.</summary>
    public void Reset()
    {
        lock (_lock)
        {
            _head = 0;
            _count = 0;
            _primed = false;
        }
    }

    private int Take(Span<float> destination)
    {
        lock (_lock)
        {
            if (!_primed)
            {
                if (_count < _primeFrames * _channels)
                {
                    return 0;
                }

                _primed = true;
            }

            int taken = Math.Min(destination.Length, _count);
            for (int i = 0; i < taken; i++)
            {
                destination[i] = _fifo[_head];
                _head = (_head + 1) % _fifo.Length;
            }

            _count -= taken;

            // Ran dry: pad with silence and build the cushion up again before continuing.
            if (taken < destination.Length)
            {
                _primed = false;
            }

            return taken;
        }
    }

    private void Enqueue(float sample)
    {
        if (_count == _fifo.Length)
        {
            Drop(_channels);
        }

        _fifo[(_head + _count) % _fifo.Length] = sample;
        _count++;
    }

    private void Drop(int samples)
    {
        samples -= samples % _channels;
        _head = (_head + samples) % _fifo.Length;
        _count -= samples;
    }
}
