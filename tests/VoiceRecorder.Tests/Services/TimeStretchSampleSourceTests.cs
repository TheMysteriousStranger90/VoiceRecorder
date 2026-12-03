using CSCore;
using VoiceRecorder.Services;

namespace VoiceRecorder.Tests.Services;

public sealed class TimeStretchSampleSourceTests
{
    private const int SampleRate = 16000;

    [Fact]
    public void Read_AtNormalSpeed_PassesSamplesThroughUnchanged()
    {
        // Arrange
        var samples = Sine(seconds: 1.0);
        using var inner = new ArraySampleSource(samples, channels: 1);
        using var source = new TimeStretchSampleSource(inner);

        // Act
        var output = ReadAll(source);

        // Assert
        Assert.Equal(samples, output);
    }

    [Fact]
    public void Read_AtDoubleSpeed_HalvesTheDuration()
    {
        // Arrange
        var samples = Sine(seconds: 2.0);
        using var inner = new ArraySampleSource(samples, channels: 1);
        using var source = new TimeStretchSampleSource(inner) { Speed = 2.0 };

        // Act
        var output = ReadAll(source);

        // Assert
        Assert.InRange(output.Length, (samples.Length / 2) - 1000, (samples.Length / 2) + 1000);
    }

    [Fact]
    public void Position_WhileStretching_TracksTheOriginalAudio()
    {
        // Arrange
        var samples = Sine(seconds: 4.0);
        using var inner = new ArraySampleSource(samples, channels: 1);
        using var source = new TimeStretchSampleSource(inner) { Speed = 2.0 };
        var buffer = new float[SampleRate];

        // Act: one second of output covers about two seconds of the recording.
        int read = 0;
        while (read < buffer.Length)
        {
            read += source.Read(buffer, read, buffer.Length - read);
        }

        // Assert
        Assert.InRange(source.Position, (2 * SampleRate) - 1000, (2 * SampleRate) + 1000);
    }

    [Fact]
    public void Speed_BackToNormal_ContinuesWhereTheStretchedOutputLeftOff()
    {
        // Arrange: a ramp makes every sample identify its position.
        var ramp = Enumerable.Range(0, SampleRate * 2).Select(i => i / (float)(SampleRate * 2)).ToArray();
        using var inner = new ArraySampleSource(ramp, channels: 1);
        using var source = new TimeStretchSampleSource(inner) { Speed = 1.5 };
        var buffer = new float[4000];
        source.Read(buffer, 0, buffer.Length);
        long expectedFrame = source.Position;

        // Act
        source.Speed = 1.0;
        int read = source.Read(buffer, 0, 1);

        // Assert
        Assert.Equal(1, read);
        Assert.Equal(ramp[expectedFrame], buffer[0]);
    }

    [Fact]
    public void Position_Set_RestartsStretchingFromThatPoint()
    {
        // Arrange
        var samples = Sine(seconds: 3.0);
        using var inner = new ArraySampleSource(samples, channels: 1);
        using var source = new TimeStretchSampleSource(inner) { Speed = 1.25 };
        var buffer = new float[2048];
        source.Read(buffer, 0, buffer.Length);

        // Act
        source.Position = 2 * SampleRate;
        var rest = ReadAll(source);

        // Assert
        Assert.InRange(rest.Length, (SampleRate / 1.25) - 1000, (SampleRate / 1.25) + 1000);
    }

    private static float[] ReadAll(TimeStretchSampleSource source)
    {
        var output = new List<float>();
        var buffer = new float[1500];
        int read;
        while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
        {
            output.AddRange(buffer.AsSpan(0, read));
        }

        return [.. output];
    }

    private static float[] Sine(double seconds)
    {
        var samples = new float[(int)(SampleRate * seconds)];
        for (int i = 0; i < samples.Length; i++)
        {
            samples[i] = (float)(0.5 * Math.Sin(2 * Math.PI * 300 * i / SampleRate));
        }

        return samples;
    }

    /// <summary>A seekable in-memory float source (stands in for a decoded file).</summary>
    private sealed class ArraySampleSource(float[] samples, int channels) : ISampleSource
    {
        public WaveFormat WaveFormat { get; } = new(SampleRate, 32, channels, AudioEncoding.IeeeFloat);

        public bool CanSeek => true;

        public long Position { get; set; }

        public long Length => samples.Length;

        public int Read(float[] buffer, int offset, int count)
        {
            int read = (int)Math.Min(count, samples.Length - Position);
            Array.Copy(samples, Position, buffer, offset, read);
            Position += read;
            return read;
        }

        public void Dispose()
        {
        }
    }
}
