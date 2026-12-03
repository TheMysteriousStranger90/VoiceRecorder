using VoiceRecorder.Utils;

namespace VoiceRecorder.Tests.Utils;

public sealed class AudioRingBufferTests
{
    [Fact]
    public void Constructor_WithCapacityNotMultipleOfBlockAlign_RoundsCapacityDown()
    {
        // Act
        var buffer = new AudioRingBuffer(capacityBytes: 10, blockAlign: 4);

        // Assert
        Assert.Equal(8, buffer.Capacity);
    }

    [Theory]
    [InlineData(8, 0)]
    [InlineData(2, 4)]
    public void Constructor_WithInvalidArguments_Throws(int capacityBytes, int blockAlign)
    {
        // Act
        var exception = Record.Exception(() => new AudioRingBuffer(capacityBytes, blockAlign));

        // Assert
        Assert.IsType<ArgumentOutOfRangeException>(exception);
    }

    [Fact]
    public void Write_WithinCapacity_ReturnsDataInWriteOrder()
    {
        // Arrange
        var buffer = new AudioRingBuffer(capacityBytes: 8, blockAlign: 2);

        // Act
        buffer.Write([1, 2]);
        buffer.Write([3, 4, 5, 6]);

        // Assert
        Assert.Equal([1, 2, 3, 4, 5, 6], buffer.ToArray());
        Assert.Equal(6, buffer.Count);
    }

    [Fact]
    public void Write_BeyondCapacity_KeepsMostRecentBytes()
    {
        // Arrange
        var buffer = new AudioRingBuffer(capacityBytes: 8, blockAlign: 2);
        buffer.Write([1, 2, 3, 4, 5, 6]);

        // Act
        buffer.Write([7, 8, 9, 10]);

        // Assert
        Assert.Equal([3, 4, 5, 6, 7, 8, 9, 10], buffer.ToArray());
        Assert.Equal(buffer.Capacity, buffer.Count);
    }

    [Fact]
    public void Write_WrappingAroundSeveralTimes_KeepsOldestFirst()
    {
        // Arrange
        var buffer = new AudioRingBuffer(capacityBytes: 6, blockAlign: 2);

        // Act
        buffer.Write([1, 2]);
        buffer.Write([3, 4]);
        buffer.Write([5, 6]);
        buffer.Write([7, 8]);
        buffer.Write([9, 10]);

        // Assert
        Assert.Equal([5, 6, 7, 8, 9, 10], buffer.ToArray());
    }

    [Fact]
    public void Write_ChunkLargerThanCapacity_KeepsTailOfChunk()
    {
        // Arrange
        var buffer = new AudioRingBuffer(capacityBytes: 4, blockAlign: 2);
        buffer.Write([1, 2]);

        // Act
        buffer.Write([3, 4, 5, 6, 7, 8]);

        // Assert
        Assert.Equal([5, 6, 7, 8], buffer.ToArray());
    }

    [Fact]
    public void Write_WithLengthNotMultipleOfBlockAlign_ThrowsAndKeepsContent()
    {
        // Arrange
        var buffer = new AudioRingBuffer(capacityBytes: 8, blockAlign: 4);
        buffer.Write([1, 2, 3, 4]);

        // Act
        var exception = Record.Exception(() => buffer.Write([5, 6]));

        // Assert
        Assert.IsType<ArgumentException>(exception);
        Assert.Equal([1, 2, 3, 4], buffer.ToArray());
    }

    [Fact]
    public void Clear_AfterWrites_EmptiesBufferAndAcceptsNewData()
    {
        // Arrange
        var buffer = new AudioRingBuffer(capacityBytes: 4, blockAlign: 2);
        buffer.Write([1, 2, 3, 4]);
        buffer.Write([5, 6]);

        // Act
        buffer.Clear();
        buffer.Write([7, 8]);

        // Assert
        Assert.Equal([7, 8], buffer.ToArray());
    }
}
