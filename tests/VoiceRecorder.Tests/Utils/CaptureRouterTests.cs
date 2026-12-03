using VoiceRecorder.Interfaces;
using VoiceRecorder.Utils;

namespace VoiceRecorder.Tests.Utils;

public sealed class CaptureRouterTests
{
    [Fact]
    public void Attach_AfterIdleCapture_WritesPreRollBeforeLiveAudio()
    {
        // Arrange
        var router = new CaptureRouter(new AudioRingBuffer(capacityBytes: 8, blockAlign: 2));
        var sink = new CollectingSink();
        router.Route([1, 2]);
        router.Route([3, 4]);

        // Act
        int preRollBytes = router.Attach(sink);
        router.Route([5, 6]);

        // Assert
        Assert.Equal(4, preRollBytes);
        Assert.Equal([1, 2, 3, 4, 5, 6], sink.Data);
    }

    [Fact]
    public void Attach_WhenIdleLongerThanPreRoll_KeepsOnlyMostRecentAudio()
    {
        // Arrange
        var router = new CaptureRouter(new AudioRingBuffer(capacityBytes: 4, blockAlign: 2));
        var sink = new CollectingSink();
        router.Route([1, 2]);
        router.Route([3, 4]);
        router.Route([5, 6]);

        // Act
        router.Attach(sink);

        // Assert
        Assert.Equal([3, 4, 5, 6], sink.Data);
    }

    [Fact]
    public void Attach_WithoutPreRollBuffer_RecordsOnlyLiveAudio()
    {
        // Arrange
        var router = new CaptureRouter(preRoll: null);
        var sink = new CollectingSink();
        router.Route([1, 2]);

        // Act
        router.Attach(sink);
        router.Route([3, 4]);

        // Assert
        Assert.Equal([3, 4], sink.Data);
    }

    [Fact]
    public void Route_WhilePaused_DropsAudioInsteadOfDeliveringItAfterResume()
    {
        // Arrange
        var router = new CaptureRouter(new AudioRingBuffer(capacityBytes: 8, blockAlign: 2));
        var sink = new CollectingSink();
        router.Attach(sink);
        router.Route([1, 2]);

        // Act
        router.Pause();
        router.Route([3, 4]);
        router.Resume();
        router.Route([5, 6]);

        // Assert
        Assert.Equal([1, 2, 5, 6], sink.Data);
    }

    [Fact]
    public void Detach_AfterRecording_ReturnsSinkAndBuffersFollowingAudioForNextRecording()
    {
        // Arrange
        var router = new CaptureRouter(new AudioRingBuffer(capacityBytes: 8, blockAlign: 2));
        var first = new CollectingSink();
        var second = new CollectingSink();
        router.Attach(first);
        router.Route([1, 2]);

        // Act
        var detached = router.Detach();
        router.Route([3, 4]);
        router.Attach(second);

        // Assert
        Assert.Same(first, detached);
        Assert.Equal([1, 2], first.Data);
        Assert.Equal([3, 4], second.Data);
    }

    [Fact]
    public void Attach_WhileAlreadyRecording_Throws()
    {
        // Arrange
        var router = new CaptureRouter(preRoll: null);
        router.Attach(new CollectingSink());

        // Act
        var exception = Record.Exception(() => router.Attach(new CollectingSink()));

        // Assert
        Assert.IsType<InvalidOperationException>(exception);
    }

    [Fact]
    public void Pause_WhenNotRecording_HasNoEffect()
    {
        // Arrange
        var router = new CaptureRouter(preRoll: null);

        // Act
        router.Pause();

        // Assert
        Assert.False(router.IsPaused);
        Assert.False(router.IsRecording);
    }

    private sealed class CollectingSink : IAudioSink
    {
        private readonly List<byte> _data = [];

        public byte[] Data => [.. _data];

        public void Write(ReadOnlySpan<byte> data) => _data.AddRange(data);
    }
}
