using System.Buffers.Binary;

namespace VoiceRecorder.Utils;

/// <summary>
/// Converts interleaved little-endian PCM or IEEE-float audio bytes to normalized float samples in [-1, 1].
/// </summary>
internal static class AudioSampleConverter
{
    /// <summary>
    /// Converts <paramref name="buffer"/> to float samples. A trailing partial sample is ignored.
    /// Unsupported bit depths yield an empty array.
    /// </summary>
    public static float[] ToFloatSamples(ReadOnlySpan<byte> buffer, int bitsPerSample, bool isIeeeFloat)
    {
        if (bitsPerSample is not (8 or 16 or 24 or 32))
        {
            return [];
        }

        int bytesPerSample = bitsPerSample / 8;
        int sampleCount = buffer.Length / bytesPerSample;

        if (sampleCount == 0)
        {
            return [];
        }

        var samples = new float[sampleCount];

        for (int i = 0; i < sampleCount; i++)
        {
            var sample = buffer.Slice(i * bytesPerSample, bytesPerSample);

            samples[i] = (bitsPerSample, isIeeeFloat) switch
            {
                (8, _) => (sample[0] - 128) / 128f,
                (16, _) => BinaryPrimitives.ReadInt16LittleEndian(sample) / 32768f,
                (24, _) => ReadInt24LittleEndian(sample) / 8388608f,
                (32, true) => BinaryPrimitives.ReadSingleLittleEndian(sample),
                _ => BinaryPrimitives.ReadInt32LittleEndian(sample) / 2147483648f
            };
        }

        return samples;
    }

    private static int ReadInt24LittleEndian(ReadOnlySpan<byte> sample)
    {
        int value = sample[0] | (sample[1] << 8) | (sample[2] << 16);

        // Sign-extend from 24 to 32 bits.
        return (value << 8) >> 8;
    }
}
