using CSCore;
using VoiceRecorder.Utils;

namespace VoiceRecorder.Services;

/// <summary>
/// Plays <paramref name="source"/> at <see cref="Speed"/> without changing pitch (<see cref="TimeStretchProcessor"/>).
/// At 1× the samples pass through untouched. Speed and position may change while the output thread reads.
/// </summary>
internal sealed class TimeStretchSampleSource(ISampleSource source) : ISampleSource
{
    private const int MinReadSamples = 4096;

    private readonly Lock _lock = new();
    private readonly int _channels = source.WaveFormat.Channels;
    private readonly TimeStretchProcessor _processor = new(source.WaveFormat.SampleRate, source.WaveFormat.Channels);

    private float[] _scratch = [];
    private double _speed = 1.0;
    private bool _stretching;

    public double Speed
    {
        get
        {
            lock (_lock) return _speed;
        }
        set
        {
            lock (_lock)
            {
                _speed = Math.Clamp(value, TimeStretchProcessor.MinSpeed, TimeStretchProcessor.MaxSpeed);
                _processor.Speed = _speed;
            }
        }
    }

    public WaveFormat WaveFormat => source.WaveFormat;

    public bool CanSeek => source.CanSeek;

    public long Length => source.Length;

    /// <summary>Position in the original audio (samples) that has been played so far.</summary>
    public long Position
    {
        get
        {
            lock (_lock)
            {
                return _stretching && source.CanSeek
                    ? Math.Min(_processor.NextInputFrame * _channels, source.Length)
                    : source.Position;
            }
        }
        set
        {
            lock (_lock)
            {
                source.Position = value;
                if (_stretching)
                {
                    _processor.Reset(value / _channels);
                }
            }
        }
    }

    public int Read(float[] buffer, int offset, int count)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        count -= count % _channels;

        lock (_lock)
        {
            if (IsNormalSpeed && !_stretching)
            {
                return source.Read(buffer, offset, count);
            }

            if (IsNormalSpeed && source.CanSeek)
            {
                // Back to 1×: continue the original audio exactly where the stretched output left it.
                source.Position = _processor.NextInputFrame * _channels;
                _stretching = false;
                return source.Read(buffer, offset, count);
            }

            if (!_stretching)
            {
                _processor.Reset(source.CanSeek ? source.Position / _channels : 0);
                _stretching = true;
            }

            return ReadStretched(buffer.AsSpan(offset, count));
        }
    }

    private bool IsNormalSpeed => Math.Abs(_speed - 1.0) < 1e-6;

    /// <summary>Caller holds the lock.</summary>
    private int ReadStretched(Span<float> output)
    {
        int written = 0;

        while (written < output.Length)
        {
            written += _processor.Read(output[written..]);
            if (written >= output.Length || _processor.IsDrained)
            {
                break;
            }

            int wanted = Math.Max(MinReadSamples, output.Length - written);
            wanted -= wanted % _channels;
            if (_scratch.Length < wanted)
            {
                _scratch = new float[wanted];
            }

            int read = source.Read(_scratch, 0, wanted);
            if (read > 0)
            {
                _processor.Write(_scratch.AsSpan(0, read));
            }
            else
            {
                _processor.EndOfInput();
            }
        }

        return written;
    }

    public void Dispose() => source.Dispose();
}
