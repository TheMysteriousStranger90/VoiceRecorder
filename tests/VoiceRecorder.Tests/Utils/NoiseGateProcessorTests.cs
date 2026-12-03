using VoiceRecorder.Utils;

namespace VoiceRecorder.Tests.Utils;

public sealed class NoiseGateProcessorTests
{
    private const int SampleRate = 48000;
    private const float ThresholdDb = -40f; // linear 0.01

    [Fact]
    public void Process_SteadyNoiseBelowThreshold_IsSilencedAfterRelease()
    {
        // Arrange
        var gate = new NoiseGateProcessor(SampleRate, channels: 1, ThresholdDb);
        float[] samples = Tone(seconds: 1, amplitude: 0.003f);

        // Act
        gate.Process(samples);

        // Assert: after hold + release (350 ms) nothing is left
        Assert.All(samples.AsSpan(SampleRate / 2).ToArray(), sample => Assert.Equal(0f, sample));
    }

    [Fact]
    public void Process_SignalAboveThreshold_PassesUnchangedOnceOpen()
    {
        // Arrange
        var gate = new NoiseGateProcessor(SampleRate, channels: 1, ThresholdDb);
        float[] original = Tone(seconds: 1, amplitude: 0.5f);
        float[] samples = (float[])original.Clone();

        // Act
        gate.Process(samples);

        // Assert: after the 5 ms attack the voice is untouched
        int afterAttack = SampleRate / 100;
        for (int i = afterAttack; i < samples.Length; i++)
        {
            Assert.Equal(original[i], samples[i], 1e-6f);
        }
    }

    [Fact]
    public void Process_ShortPauseWithinHoldTime_IsNotGated()
    {
        // Arrange: voice, 100 ms of silence (shorter than the 150 ms hold), voice again
        var gate = new NoiseGateProcessor(SampleRate, channels: 1, ThresholdDb);
        float[] samples = [.. Tone(0.3, 0.5f), .. new float[SampleRate / 10], .. Tone(0.3, 0.5f)];
        gate.Process(samples.AsSpan(0, (int)(SampleRate * 0.3)));

        // Act
        gate.Process(samples.AsSpan((int)(SampleRate * 0.3)));

        // Assert
        Assert.Equal(1f, gate.Gain);
    }

    [Fact]
    public void Process_WhenClosing_ChangesGainGraduallyWithoutClicks()
    {
        // Arrange: loud signal, then a constant DC level below the threshold so the gain curve is visible
        var gate = new NoiseGateProcessor(SampleRate, channels: 1, ThresholdDb);
        gate.Process(Tone(0.2, 0.5f));
        float[] tail = Enumerable.Repeat(0.005f, SampleRate).ToArray();

        // Act
        gate.Process(tail);

        // Assert: no step larger than one release increment (200 ms ramp)
        float maxStep = 0.005f / (SampleRate * 0.2f);
        for (int i = 1; i < tail.Length; i++)
        {
            Assert.True(Math.Abs(tail[i] - tail[i - 1]) <= maxStep * 1.01f, $"Step at {i}");
        }

        Assert.Equal(0f, tail[^1]);
    }

    [Fact]
    public void Process_StereoWithOneLoudChannel_KeepsBothChannelsOpen()
    {
        // Arrange: left loud, right quiet; the gate follows the loudest channel
        var gate = new NoiseGateProcessor(SampleRate, channels: 2, ThresholdDb);
        float[] frames = new float[SampleRate * 2];
        for (int i = 0; i < SampleRate; i++)
        {
            frames[2 * i] = 0.5f * MathF.Sin(2 * MathF.PI * 300 * i / SampleRate);
            frames[(2 * i) + 1] = 0.002f;
        }

        // Act
        gate.Process(frames);

        // Assert
        Assert.Equal(0.002f, frames[^1], 1e-6f);
    }

    private static float[] Tone(double seconds, float amplitude)
    {
        var samples = new float[(int)(SampleRate * seconds)];
        for (int i = 0; i < samples.Length; i++)
        {
            samples[i] = amplitude * MathF.Sin(2 * MathF.PI * 300 * i / SampleRate);
        }

        return samples;
    }
}
