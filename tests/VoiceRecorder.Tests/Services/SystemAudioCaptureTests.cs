using CSCore;
using CSCore.CoreAudioAPI;
using CSCore.SoundOut;
using CSCore.Streams;
using Microsoft.Extensions.Logging.Abstractions;
using VoiceRecorder.Services;
using VoiceRecorder.Utils;

namespace VoiceRecorder.Tests.Services;

/// <summary>
/// Real WASAPI loopback of the default output. Loopback only delivers while something plays, so the test
/// plays silence (amplitude 0: nothing is audible) to keep the output stream running.
/// </summary>
public sealed class SystemAudioCaptureTests
{
    [Fact]
    public async Task Start_WhileTheOutputPlays_QueuesSystemAudioAtTheMicrophoneRate()
    {
        // Arrange
        Assert.SkipUnless(HasOutputDevice(), "No output device on this machine.");
        var mixer = new SystemAudioMixer(16000, 1, microphoneGain: 0f, systemGain: 1f);
        using var generator = new SineGenerator(440, 0, 0);
        using var silence = generator.ToWaveSource(16);
        using var output = new WasapiOut();
        output.Initialize(silence);
        output.Play();

        // Act
        using (SystemAudioCapture.Start(mixer, sampleRate: 16000, NullLogger.Instance))
        {
            await Task.Delay(700, TestContext.Current.CancellationToken);
        }

        output.Stop();

        // Assert: audio arrived; the mixer keeps at most its 200 ms window.
        Assert.InRange(mixer.BufferedFrames, 1, 16000 * SystemAudioMixer.MaxMilliseconds / 1000);
    }

    private static bool HasOutputDevice()
    {
        using var enumerator = new MMDeviceEnumerator();
        using var devices = enumerator.EnumAudioEndpoints(DataFlow.Render, DeviceState.Active);
        return devices.Count > 0;
    }
}
