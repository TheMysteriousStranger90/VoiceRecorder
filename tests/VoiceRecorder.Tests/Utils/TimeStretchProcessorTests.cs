using VoiceRecorder.Utils;

namespace VoiceRecorder.Tests.Utils;

public sealed class TimeStretchProcessorTests
{
    private const int SampleRate = 16000;

    [Theory]
    [InlineData(0.5)]
    [InlineData(0.75)]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(2.0)]
    public void Process_ChangesDurationByTheSpeedFactor(double speed)
    {
        // Arrange
        var input = Sine(220, seconds: 2.0, channels: 1);
        var processor = new TimeStretchProcessor(SampleRate, 1) { Speed = speed };

        // Act
        var output = Process(processor, input, blockSize: 1000);

        // Assert
        double expected = input.Length / speed;
        Assert.InRange(output.Length, expected - processor.FrameLength, expected + (2 * processor.FrameLength));
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(1.5)]
    [InlineData(2.0)]
    public void Process_KeepsThePitch(double speed)
    {
        // Arrange
        var input = Sine(440, seconds: 2.0, channels: 1);
        var processor = new TimeStretchProcessor(SampleRate, 1) { Speed = speed };

        // Act
        var output = Process(processor, input, blockSize: 777);

        // Assert
        double frequency = ZeroCrossingFrequency(Channel(output, 0, 1).AsSpan()[2000..^2000]);
        Assert.InRange(frequency, 440 * 0.98, 440 * 1.02);
    }

    [Fact]
    public void Process_KeepsTheLevel()
    {
        // Arrange
        var input = Sine(300, seconds: 2.0, channels: 1);
        var processor = new TimeStretchProcessor(SampleRate, 1) { Speed = 1.5 };

        // Act
        var output = Process(processor, input, blockSize: 512);

        // Assert
        double inputRms = Rms(input);
        double outputRms = Rms(output.AsSpan(2000, output.Length - 4000));
        Assert.InRange(outputRms / inputRms, 0.9, 1.1);
    }

    [Fact]
    public void Process_KeepsStereoChannelsApart()
    {
        // Arrange
        var left = Sine(300, seconds: 2.0, channels: 1);
        var right = Sine(600, seconds: 2.0, channels: 1);
        var input = new float[left.Length * 2];
        for (int i = 0; i < left.Length; i++)
        {
            input[2 * i] = left[i];
            input[(2 * i) + 1] = right[i];
        }

        var processor = new TimeStretchProcessor(SampleRate, 2) { Speed = 1.25 };

        // Act
        var output = Process(processor, input, blockSize: 1024);

        // Assert
        Assert.Equal(0, output.Length % 2);
        Assert.InRange(ZeroCrossingFrequency(Channel(output, 0, 2).AsSpan()[2000..^2000]), 294, 306);
        Assert.InRange(ZeroCrossingFrequency(Channel(output, 1, 2).AsSpan()[2000..^2000]), 588, 612);
    }

    [Fact]
    public void Process_AtNormalSpeed_StartsWithoutFadeIn()
    {
        // Arrange
        var input = Sine(200, seconds: 0.5, channels: 1);
        var processor = new TimeStretchProcessor(SampleRate, 1);

        // Act
        var output = Process(processor, input, blockSize: 4096);

        // Assert
        for (int i = 0; i < processor.Hop; i++)
        {
            Assert.Equal(input[i], output[i]);
        }
    }

    [Fact]
    public void Read_WithoutEnoughInput_ReturnsNothingUntilAFrameIsAvailable()
    {
        // Arrange
        var processor = new TimeStretchProcessor(SampleRate, 1);
        var buffer = new float[4096];

        // Act
        processor.Write(Sine(200, seconds: 0.01, channels: 1));
        int beforeFrame = processor.Read(buffer);
        processor.Write(Sine(200, seconds: 0.1, channels: 1));
        int afterFrame = processor.Read(buffer);

        // Assert
        Assert.Equal(0, beforeFrame);
        Assert.True(afterFrame > 0);
        Assert.False(processor.IsDrained);
    }

    [Fact]
    public void NextInputFrame_FollowsTheOutputAndCountsFromTheResetPosition()
    {
        // Arrange
        var processor = new TimeStretchProcessor(SampleRate, 1) { Speed = 2.0 };
        processor.Reset(startFrame: 48000);
        var buffer = new float[processor.Hop * 10];

        // Act
        long before = processor.NextInputFrame;
        processor.Write(Sine(200, seconds: 1.0, channels: 1));
        processor.Read(buffer);

        // Assert
        Assert.Equal(48000, before);
        Assert.InRange(processor.NextInputFrame, 48000 + (processor.Hop * 17), 48000 + (processor.Hop * 21));
    }

    [Fact]
    public void Speed_IsClampedToTheSupportedRange()
    {
        // Arrange
        var processor = new TimeStretchProcessor(SampleRate, 1);

        // Act
        processor.Speed = 10;
        double high = processor.Speed;
        processor.Speed = 0.01;

        // Assert
        Assert.Equal(TimeStretchProcessor.MaxSpeed, high);
        Assert.Equal(TimeStretchProcessor.MinSpeed, processor.Speed);
    }

    private static float[] Process(TimeStretchProcessor processor, float[] input, int blockSize)
    {
        var output = new List<float>();
        var buffer = new float[4096];

        for (int offset = 0; offset < input.Length; offset += blockSize)
        {
            processor.Write(input.AsSpan(offset, Math.Min(blockSize, input.Length - offset)));
            Drain(processor, buffer, output);
        }

        processor.EndOfInput();
        Drain(processor, buffer, output);
        Assert.True(processor.IsDrained);
        return [.. output];
    }

    private static void Drain(TimeStretchProcessor processor, float[] buffer, List<float> output)
    {
        int read;
        while ((read = processor.Read(buffer)) > 0)
        {
            output.AddRange(buffer.AsSpan(0, read));
        }
    }

    private static float[] Sine(double frequency, double seconds, int channels)
    {
        int frames = (int)(SampleRate * seconds);
        var samples = new float[frames * channels];
        for (int i = 0; i < frames; i++)
        {
            float value = (float)(0.5 * Math.Sin(2 * Math.PI * frequency * i / SampleRate));
            for (int c = 0; c < channels; c++)
            {
                samples[(i * channels) + c] = value;
            }
        }

        return samples;
    }

    private static float[] Channel(float[] interleaved, int channel, int channels)
    {
        var result = new float[interleaved.Length / channels];
        for (int i = 0; i < result.Length; i++)
        {
            result[i] = interleaved[(i * channels) + channel];
        }

        return result;
    }

    private static double ZeroCrossingFrequency(ReadOnlySpan<float> samples)
    {
        int crossings = 0;
        for (int i = 1; i < samples.Length; i++)
        {
            if ((samples[i - 1] < 0) != (samples[i] < 0))
            {
                crossings++;
            }
        }

        return crossings / 2.0 / ((double)samples.Length / SampleRate);
    }

    private static double Rms(ReadOnlySpan<float> samples)
    {
        double sum = 0;
        foreach (float s in samples)
        {
            sum += s * s;
        }

        return Math.Sqrt(sum / samples.Length);
    }
}
