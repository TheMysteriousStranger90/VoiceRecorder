namespace VoiceRecorder.Utils;

/// <summary>
/// Changes playback speed without changing pitch, using WSOLA (waveform-similarity overlap-add).
/// </summary>
/// <remarks>
/// <para>
/// Output is built from Hann-windowed frames of <see cref="FrameLength"/> frames placed every
/// <see cref="Hop"/> (= half a frame) output frames, so overlapping windows sum to exactly one.
/// The nominal input position of each frame advances by <c>Hop * Speed</c>; the frame actually taken
/// is searched within ±<see cref="SearchRadius"/> around it for the best match with the natural
/// continuation of the previous frame, which keeps the waveform periodic and avoids phasing.
/// </para>
/// <para>
/// Streaming and allocation-free after warm-up: <see cref="Write"/> input, <see cref="Read"/> output,
/// <see cref="EndOfInput"/> to drain. Samples are interleaved floats. Not thread-safe.
/// </para>
/// </remarks>
internal sealed class TimeStretchProcessor
{
    public const double MinSpeed = 0.25;
    public const double MaxSpeed = 4.0;

    private const double FrameSeconds = 0.030;
    private const double SearchSeconds = 0.010;

    private readonly int _channels;
    private readonly float[] _window;
    private readonly float[] _tail;
    private readonly float[] _ready;

    /// <summary>Coarse search step and correlation sample step (finer search refines around the best match).</summary>
    private readonly int _stride;

    private float[] _input;
    private int _inputFrames;
    private long _inputStart;
    private long _startFrame;
    private long _realEnd = long.MaxValue;

    private int _readyFrames;
    private int _readyOffset;

    private double _analysisPosition;
    private long _previousStart;
    private bool _started;
    private bool _endOfInput;
    private bool _drained;
    private double _speed = 1.0;

    public TimeStretchProcessor(int sampleRate, int channels)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sampleRate, 1000);
        ArgumentOutOfRangeException.ThrowIfLessThan(channels, 1);

        _channels = channels;
        Hop = Math.Max(16, (int)Math.Round(sampleRate * FrameSeconds / 2));
        FrameLength = 2 * Hop;
        SearchRadius = Math.Max(4, (int)Math.Round(sampleRate * SearchSeconds));
        _stride = Math.Max(1, sampleRate / 8000);

        // Periodic Hann: w[n] + w[n + Hop] == 1, so overlap-add at half-frame hops keeps the gain at one.
        _window = new float[FrameLength];
        for (int n = 0; n < FrameLength; n++)
        {
            _window[n] = (float)(0.5 - (0.5 * Math.Cos(2 * Math.PI * n / FrameLength)));
        }

        _tail = new float[Hop * channels];
        _ready = new float[Hop * channels];
        _input = new float[(FrameLength + (2 * SearchRadius)) * 4 * channels];
    }

    /// <summary>Frames per analysis/synthesis frame.</summary>
    public int FrameLength { get; }

    /// <summary>Output frames produced per step (half a frame).</summary>
    public int Hop { get; }

    /// <summary>How far (in frames) a frame may be moved to match the previous one.</summary>
    public int SearchRadius { get; }

    /// <summary>Playback speed, clamped to [<see cref="MinSpeed"/>, <see cref="MaxSpeed"/>]. Can change at any time.</summary>
    public double Speed
    {
        get => _speed;
        set => _speed = Math.Clamp(value, MinSpeed, MaxSpeed);
    }

    /// <summary>
    /// Absolute input frame at which unstretched playback would continue seamlessly from what has been
    /// output so far (frame numbers count from the value passed to <see cref="Reset"/>).
    /// </summary>
    public long NextInputFrame => _started ? _previousStart + Hop : _startFrame;

    /// <summary>All input has been turned into output and read.</summary>
    public bool IsDrained => _drained && _readyFrames == 0;

    /// <summary>Discards all buffered audio; the next input written is frame <paramref name="startFrame"/>.</summary>
    public void Reset(long startFrame = 0)
    {
        _inputFrames = 0;
        _inputStart = startFrame;
        _startFrame = startFrame;
        _realEnd = long.MaxValue;
        _readyFrames = 0;
        _readyOffset = 0;
        _analysisPosition = startFrame;
        _previousStart = startFrame;
        _started = false;
        _endOfInput = false;
        _drained = false;
        Array.Clear(_tail);
    }

    /// <summary>Appends interleaved input samples (whole frames).</summary>
    public void Write(ReadOnlySpan<float> samples)
    {
        if (_endOfInput)
        {
            throw new InvalidOperationException("Input already ended; call Reset before writing again.");
        }

        AppendFrames(samples);
    }

    /// <summary>Marks the end of the input, so the remaining audio is drained by <see cref="Read"/>.</summary>
    public void EndOfInput()
    {
        if (_endOfInput)
        {
            return;
        }

        _realEnd = _inputStart + _inputFrames;
        _endOfInput = true;

        // Silence lets the last frames (and their search window) be taken like any other.
        int padFrames = FrameLength + (2 * SearchRadius);
        EnsureCapacity(_inputFrames + padFrames);
        Array.Clear(_input, _inputFrames * _channels, padFrames * _channels);
        _inputFrames += padFrames;
    }

    /// <summary>Fills <paramref name="output"/> with as many whole frames as are ready; returns the samples written.</summary>
    public int Read(Span<float> output)
    {
        int framesWanted = output.Length / _channels;
        int written = 0;

        while (written < framesWanted)
        {
            if (_readyFrames == 0 && !TryProduceHop())
            {
                break;
            }

            int frames = Math.Min(_readyFrames, framesWanted - written);
            _ready.AsSpan(_readyOffset * _channels, frames * _channels).CopyTo(output[(written * _channels)..]);
            _readyOffset += frames;
            _readyFrames -= frames;
            written += frames;
        }

        return written * _channels;
    }

    private bool TryProduceHop()
    {
        if (_drained)
        {
            return false;
        }

        if (!_started)
        {
            return TryProduceFirstHop();
        }

        if (_endOfInput && _analysisPosition >= _realEnd)
        {
            // The overlap of the last frame is the end of the output.
            _tail.CopyTo(_ready, 0);
            SetReady();
            _drained = true;
            return true;
        }

        long inputEnd = _inputStart + _inputFrames;
        long natural = _previousStart + Hop;
        long center = (long)Math.Round(_analysisPosition);
        long low = Math.Max(center - SearchRadius, _inputStart);
        long high = Math.Min(center + SearchRadius, inputEnd - FrameLength);

        if (natural + Hop > inputEnd || high < low)
        {
            if (!_endOfInput)
            {
                return false; // Needs more input.
            }

            // Cannot happen with the end padding, but never leave a reader waiting for input that will not come.
            _tail.CopyTo(_ready, 0);
            SetReady();
            _drained = true;
            return true;
        }

        long start = FindBestStart(low, high, Math.Clamp(center, low, high), natural);
        int offset = (int)(start - _inputStart) * _channels;

        for (int i = 0; i < Hop; i++)
        {
            float rise = _window[i];
            float fall = _window[Hop + i];
            int head = offset + (i * _channels);
            int rest = offset + ((Hop + i) * _channels);
            int target = i * _channels;

            for (int c = 0; c < _channels; c++)
            {
                _ready[target + c] = _tail[target + c] + (rise * _input[head + c]);
                _tail[target + c] = fall * _input[rest + c];
            }
        }

        SetReady();
        _previousStart = start;
        _analysisPosition += Hop * _speed;
        DiscardBefore(Math.Min(_previousStart + Hop, (long)Math.Floor(_analysisPosition) - SearchRadius));
        return true;
    }

    /// <summary>The first hop is copied as is (no fade-in); its second half becomes the overlap tail.</summary>
    private bool TryProduceFirstHop()
    {
        if (_inputFrames < FrameLength)
        {
            if (!_endOfInput)
            {
                return false;
            }

            _drained = true;
            return false;
        }

        _input.AsSpan(0, Hop * _channels).CopyTo(_ready);
        for (int i = 0; i < Hop; i++)
        {
            float fall = _window[Hop + i];
            int source = (Hop + i) * _channels;
            for (int c = 0; c < _channels; c++)
            {
                _tail[(i * _channels) + c] = fall * _input[source + c];
            }
        }

        SetReady();
        _started = true;
        _previousStart = _inputStart;
        _analysisPosition = _inputStart + (Hop * _speed);
        return true;
    }

    private void SetReady()
    {
        _readyFrames = Hop;
        _readyOffset = 0;
    }

    /// <summary>
    /// The start in [<paramref name="low"/>, <paramref name="high"/>] whose first <see cref="Hop"/> frames best
    /// match the continuation at <paramref name="natural"/>: a coarse pass, then a fine pass around the winner.
    /// Ties keep <paramref name="preferred"/> (the nominal position).
    /// </summary>
    private long FindBestStart(long low, long high, long preferred, long natural)
    {
        long best = preferred;
        double bestScore = Similarity(preferred, natural, _stride);

        for (long k = low; k <= high; k += _stride)
        {
            double score = Similarity(k, natural, _stride);
            if (score > bestScore)
            {
                bestScore = score;
                best = k;
            }
        }

        if (_stride == 1)
        {
            return best;
        }

        long coarse = best;
        bestScore = Similarity(coarse, natural, 1);
        for (long k = Math.Max(low, coarse - _stride + 1); k <= Math.Min(high, coarse + _stride - 1); k++)
        {
            double score = Similarity(k, natural, 1);
            if (score > bestScore)
            {
                bestScore = score;
                best = k;
            }
        }

        return best;
    }

    /// <summary>Normalized cross-correlation of the channel-summed signal at two absolute positions.</summary>
    private double Similarity(long candidate, long reference, int step)
    {
        int a = (int)(reference - _inputStart) * _channels;
        int b = (int)(candidate - _inputStart) * _channels;
        double dot = 0;
        double energy = 0;

        for (int i = 0; i < Hop; i += step)
        {
            float x = 0;
            float y = 0;
            int frame = i * _channels;
            for (int c = 0; c < _channels; c++)
            {
                x += _input[a + frame + c];
                y += _input[b + frame + c];
            }

            dot += x * y;
            energy += y * y;
        }

        return dot / Math.Sqrt(energy + 1e-12);
    }

    private void AppendFrames(ReadOnlySpan<float> samples)
    {
        int frames = samples.Length / _channels;
        EnsureCapacity(_inputFrames + frames);
        samples[..(frames * _channels)].CopyTo(_input.AsSpan(_inputFrames * _channels));
        _inputFrames += frames;
    }

    private void DiscardBefore(long frame)
    {
        long drop = Math.Min(frame - _inputStart, _inputFrames);
        if (drop <= 0)
        {
            return;
        }

        int dropSamples = (int)drop * _channels;
        Array.Copy(_input, dropSamples, _input, 0, (_inputFrames * _channels) - dropSamples);
        _inputFrames -= (int)drop;
        _inputStart += drop;
    }

    private void EnsureCapacity(int frames)
    {
        int needed = frames * _channels;
        if (needed > _input.Length)
        {
            Array.Resize(ref _input, Math.Max(needed, _input.Length * 2));
        }
    }
}
