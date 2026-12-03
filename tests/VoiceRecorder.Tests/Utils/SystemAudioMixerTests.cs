using VoiceRecorder.Utils;

namespace VoiceRecorder.Tests.Utils;

public sealed class SystemAudioMixerTests
{
    private const int SampleRate = 1000; // 1 frame per millisecond keeps the arithmetic readable.

    [Fact]
    public void MixInto_BeforeEnoughSystemAudioIsBuffered_LeavesMicrophoneUnchanged()
    {
        // Arrange
        var mixer = new SystemAudioMixer(SampleRate, 1, microphoneGain: 1f, systemGain: 1f);
        mixer.Push(Constant(SystemAudioMixer.PrimeMilliseconds - 1, 0.25f), 1);
        var microphone = Constant(10, 0.5f);

        // Act
        mixer.MixInto(microphone);

        // Assert
        Assert.All(microphone, s => Assert.Equal(0.5f, s));
        Assert.Equal(SystemAudioMixer.PrimeMilliseconds - 1, mixer.BufferedFrames);
    }

    [Fact]
    public void MixInto_OncePrimed_AddsSystemAudioFrameByFrame()
    {
        // Arrange
        var mixer = new SystemAudioMixer(SampleRate, 1, microphoneGain: 1f, systemGain: 1f);
        mixer.Push(Constant(SystemAudioMixer.PrimeMilliseconds, 0.25f), 1);
        var microphone = Constant(10, 0.5f);

        // Act
        mixer.MixInto(microphone);

        // Assert
        Assert.All(microphone, s => Assert.Equal(0.75f, s));
        Assert.Equal(SystemAudioMixer.PrimeMilliseconds - 10, mixer.BufferedFrames);
    }

    [Fact]
    public void MixInto_LoudSum_IsClampedToFullScale()
    {
        // Arrange
        var mixer = new SystemAudioMixer(SampleRate, 1, microphoneGain: 1f, systemGain: 1f);
        mixer.Push(Constant(SystemAudioMixer.PrimeMilliseconds, 0.9f), 1);
        var loud = Constant(5, 0.9f);
        var quiet = Constant(5, -0.9f);

        // Act
        mixer.MixInto(loud);
        mixer.MixInto(quiet);

        // Assert
        Assert.All(loud, s => Assert.Equal(1f, s));
        Assert.All(quiet, s => Assert.Equal(0f, s, 5));
    }

    [Fact]
    public void MixInto_WithMicrophoneGainZero_RecordsOnlySystemAudio()
    {
        // Arrange
        var mixer = new SystemAudioMixer(SampleRate, 1, microphoneGain: 0f, systemGain: 1f);
        mixer.Push(Constant(SystemAudioMixer.PrimeMilliseconds, 0.3f), 1);
        var microphone = Constant(10, 0.8f);

        // Act
        mixer.MixInto(microphone);

        // Assert
        Assert.All(microphone, s => Assert.Equal(0.3f, s));
    }

    [Fact]
    public void MixInto_WhenSystemAudioRunsDry_PadsWithSilenceAndPrimesAgain()
    {
        // Arrange
        var mixer = new SystemAudioMixer(SampleRate, 1, microphoneGain: 0f, systemGain: 1f);
        mixer.Push(Constant(SystemAudioMixer.PrimeMilliseconds, 0.4f), 1);
        var first = new float[SystemAudioMixer.PrimeMilliseconds + 20];
        var second = new float[10];

        // Act
        mixer.MixInto(first);
        mixer.Push(Constant(10, 0.4f), 1); // Less than the cushion: wait for more.
        mixer.MixInto(second);

        // Assert: the available audio is the newest, so it sits at the end of the block.
        Assert.All(first.AsSpan(0, 20).ToArray(), s => Assert.Equal(0f, s));
        Assert.All(first.AsSpan(20).ToArray(), s => Assert.Equal(0.4f, s));
        Assert.All(second, s => Assert.Equal(0f, s));
        Assert.Equal(10, mixer.BufferedFrames);
    }

    [Fact]
    public void MixInto_PreRollBlock_PutsTheSystemAudioCapturedSoFarAtItsEnd()
    {
        // Arrange: 1 s of past microphone audio is mixed when recording starts; only 100 ms of
        // system audio exists by then, captured in the last 100 ms.
        var mixer = new SystemAudioMixer(SampleRate, 1, microphoneGain: 0f, systemGain: 1f);
        mixer.Push(Constant(100, 0.5f), 1);
        var preRoll = new float[1000];

        // Act
        mixer.MixInto(preRoll);

        // Assert
        Assert.All(preRoll.AsSpan(0, 900).ToArray(), s => Assert.Equal(0f, s));
        Assert.All(preRoll.AsSpan(900).ToArray(), s => Assert.Equal(0.5f, s));
    }

    [Fact]
    public void Push_BeyondTheLimit_KeepsOnlyTheNewestAudio()
    {
        // Arrange: a ramp shows which frames survived.
        var mixer = new SystemAudioMixer(SampleRate, 1, microphoneGain: 0f, systemGain: 1f);
        int total = SystemAudioMixer.MaxMilliseconds + 50;
        var ramp = Enumerable.Range(0, total).Select(i => i / 1000f).ToArray();
        var output = new float[1];

        // Act
        mixer.Push(ramp, 1);
        mixer.MixInto(output);

        // Assert
        Assert.Equal(SystemAudioMixer.PrimeMilliseconds - 1, mixer.BufferedFrames);
        Assert.Equal(ramp[total - SystemAudioMixer.PrimeMilliseconds], output[0]);
    }

    [Fact]
    public void Push_StereoIntoMonoMicrophone_AveragesTheChannels()
    {
        // Arrange
        var mixer = new SystemAudioMixer(SampleRate, 1, microphoneGain: 0f, systemGain: 1f);
        var stereo = new float[SystemAudioMixer.PrimeMilliseconds * 2];
        for (int i = 0; i < stereo.Length; i += 2)
        {
            stereo[i] = 0.2f;
            stereo[i + 1] = 0.6f;
        }

        var microphone = new float[4];

        // Act
        mixer.Push(stereo, 2);
        mixer.MixInto(microphone);

        // Assert
        Assert.All(microphone, s => Assert.Equal(0.4f, s, 5));
    }

    [Fact]
    public void Push_MonoIntoStereoMicrophone_FillsBothChannels()
    {
        // Arrange
        var mixer = new SystemAudioMixer(SampleRate, 2, microphoneGain: 0f, systemGain: 1f);
        var microphone = new float[8];

        // Act
        mixer.Push(Constant(SystemAudioMixer.PrimeMilliseconds, 0.5f), 1);
        mixer.MixInto(microphone);

        // Assert
        Assert.All(microphone, s => Assert.Equal(0.5f, s));
        Assert.Equal(SystemAudioMixer.PrimeMilliseconds - 4, mixer.BufferedFrames);
    }

    [Fact]
    public void Reset_DropsQueuedAudio()
    {
        // Arrange
        var mixer = new SystemAudioMixer(SampleRate, 1, microphoneGain: 1f, systemGain: 1f);
        mixer.Push(Constant(SystemAudioMixer.PrimeMilliseconds * 2, 0.5f), 1);
        var microphone = Constant(10, 0.1f);

        // Act
        mixer.Reset();
        mixer.MixInto(microphone);

        // Assert
        Assert.Equal(0, mixer.BufferedFrames);
        Assert.All(microphone, s => Assert.Equal(0.1f, s));
    }

    private static float[] Constant(int frames, float value) => Enumerable.Repeat(value, frames).ToArray();
}
