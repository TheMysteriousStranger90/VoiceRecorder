namespace VoiceRecorder.Utils;

/// <summary>
/// Fixed-size FIFO byte buffer that keeps the most recent audio and overwrites the oldest data when full.
/// Used as a pre-roll buffer so audio captured shortly before "Start" can be written to the recording.
/// </summary>
/// <remarks>
/// Not thread-safe: the owner must synchronize access. Writes must be whole audio blocks
/// (multiples of <c>blockAlign</c>) so the buffer never starts or ends in the middle of a sample frame.
/// </remarks>
internal sealed class AudioRingBuffer
{
    private readonly byte[] _buffer;
    private readonly int _blockAlign;
    private int _start;
    private int _count;

    public AudioRingBuffer(int capacityBytes, int blockAlign)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(blockAlign, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(capacityBytes, blockAlign);

        _blockAlign = blockAlign;
        _buffer = new byte[capacityBytes - (capacityBytes % blockAlign)];
    }

    /// <summary>Usable capacity in bytes, rounded down to a whole number of blocks.</summary>
    public int Capacity => _buffer.Length;

    /// <summary>Number of buffered bytes.</summary>
    public int Count => _count;

    public void Write(ReadOnlySpan<byte> data)
    {
        if (data.Length % _blockAlign != 0)
        {
            throw new ArgumentException(
                $"Data length {data.Length} is not a multiple of the block alignment {_blockAlign}.",
                nameof(data));
        }

        if (data.Length >= Capacity)
        {
            data[^Capacity..].CopyTo(_buffer);
            _start = 0;
            _count = Capacity;
            return;
        }

        int writePosition = (_start + _count) % Capacity;
        int firstPart = Math.Min(data.Length, Capacity - writePosition);
        data[..firstPart].CopyTo(_buffer.AsSpan(writePosition));
        data[firstPart..].CopyTo(_buffer);

        int overflow = _count + data.Length - Capacity;
        if (overflow > 0)
        {
            _start = (_start + overflow) % Capacity;
            _count = Capacity;
        }
        else
        {
            _count += data.Length;
        }
    }

    /// <summary>Returns the buffered bytes, oldest first.</summary>
    public byte[] ToArray()
    {
        var result = new byte[_count];
        int firstPart = Math.Min(_count, Capacity - _start);
        _buffer.AsSpan(_start, firstPart).CopyTo(result);
        _buffer.AsSpan(0, _count - firstPart).CopyTo(result.AsSpan(firstPart));
        return result;
    }

    public void Clear()
    {
        _start = 0;
        _count = 0;
    }
}
