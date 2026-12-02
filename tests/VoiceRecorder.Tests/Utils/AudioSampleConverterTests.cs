using System.Buffers.Binary;
using VoiceRecorder.Utils;

namespace VoiceRecorder.Tests.Utils;

public sealed class AudioSampleConverterTests
{
    private const float Tolerance = 1e-6f;

    [Fact]
    public void ToFloatSamples_With8BitPcm_ReturnsSamplesCenteredOn128()
    {
        // Arrange
        byte[] buffer = [128, 0, 255];

        // Act
        var samples = AudioSampleConverter.ToFloatSamples(buffer, bitsPerSample: 8, isIeeeFloat: false);

        // Assert
        Assert.Equal([0f, -1f, 127f / 128f], samples);
    }

    [Fact]
    public void ToFloatSamples_With16BitPcm_ReturnsNormalizedSamples()
    {
        // Arrange
        var buffer = new byte[6];
        BinaryPrimitives.WriteInt16LittleEndian(buffer.AsSpan(0), 0);
        BinaryPrimitives.WriteInt16LittleEndian(buffer.AsSpan(2), 16384);
        BinaryPrimitives.WriteInt16LittleEndian(buffer.AsSpan(4), short.MinValue);

        // Act
        var samples = AudioSampleConverter.ToFloatSamples(buffer, bitsPerSample: 16, isIeeeFloat: false);

        // Assert
        Assert.Equal([0f, 0.5f, -1f], samples);
    }

    [Fact]
    public void ToFloatSamples_With24BitPcm_SignExtendsNegativeSamples()
    {
        // Arrange: 0x400000 (half scale), 0x800000 (minimum), 0xFFFFFF (-1)
        byte[] buffer = [0x00, 0x00, 0x40, 0x00, 0x00, 0x80, 0xFF, 0xFF, 0xFF];

        // Act
        var samples = AudioSampleConverter.ToFloatSamples(buffer, bitsPerSample: 24, isIeeeFloat: false);

        // Assert
        Assert.Equal(3, samples.Length);
        Assert.Equal(0.5f, samples[0], Tolerance);
        Assert.Equal(-1f, samples[1], Tolerance);
        Assert.Equal(-1f / 8388608f, samples[2], Tolerance);
    }

    [Fact]
    public void ToFloatSamples_With32BitFloat_ReturnsValuesUnchanged()
    {
        // Arrange
        var buffer = new byte[8];
        BinaryPrimitives.WriteSingleLittleEndian(buffer.AsSpan(0), 0.25f);
        BinaryPrimitives.WriteSingleLittleEndian(buffer.AsSpan(4), -0.75f);

        // Act
        var samples = AudioSampleConverter.ToFloatSamples(buffer, bitsPerSample: 32, isIeeeFloat: true);

        // Assert
        Assert.Equal([0.25f, -0.75f], samples);
    }

    [Fact]
    public void ToFloatSamples_With32BitPcm_ReturnsNormalizedSamples()
    {
        // Arrange
        var buffer = new byte[8];
        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(0), 1 << 30);
        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(4), int.MinValue);

        // Act
        var samples = AudioSampleConverter.ToFloatSamples(buffer, bitsPerSample: 32, isIeeeFloat: false);

        // Assert
        Assert.Equal([0.5f, -1f], samples);
    }

    [Fact]
    public void ToFloatSamples_WithTrailingPartialSample_IgnoresTail()
    {
        // Arrange: two full 16-bit samples plus one dangling byte
        byte[] buffer = [0x00, 0x40, 0x00, 0x40, 0x7F];

        // Act
        var samples = AudioSampleConverter.ToFloatSamples(buffer, bitsPerSample: 16, isIeeeFloat: false);

        // Assert
        Assert.Equal([0.5f, 0.5f], samples);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(12)]
    [InlineData(64)]
    public void ToFloatSamples_WithUnsupportedBitDepth_ReturnsEmpty(int bitsPerSample)
    {
        // Arrange
        byte[] buffer = [1, 2, 3, 4, 5, 6, 7, 8];

        // Act
        var samples = AudioSampleConverter.ToFloatSamples(buffer, bitsPerSample, isIeeeFloat: false);

        // Assert
        Assert.Empty(samples);
    }

    [Fact]
    public void ToFloatSamples_WithEmptyBuffer_ReturnsEmpty()
    {
        // Act
        var samples = AudioSampleConverter.ToFloatSamples([], bitsPerSample: 16, isIeeeFloat: false);

        // Assert
        Assert.Empty(samples);
    }
}
