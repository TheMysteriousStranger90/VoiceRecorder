using CSCore;
using CSCore.Codecs;
using CSCore.Codecs.WAV;
using Microsoft.Extensions.Logging.Abstractions;
using VoiceRecorder.Models;
using VoiceRecorder.Models.Enums;
using VoiceRecorder.Services;

namespace VoiceRecorder.Tests.Services;

/// <summary>
/// Records from the real default microphone through WASAPI. Skipped (not passed) on machines
/// without a capture device, such as CI runners.
/// </summary>
public sealed class AudioRecorderIntegrationTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("VoiceRecorderTests_");
    private readonly AudioDevice _devices = new(NullLogger<AudioDevice>.Instance);
    private readonly AudioRecorder _recorder = new(NullLogger<AudioRecorder>.Instance);

    [Fact]
    public async Task StartRecording_WhenArmedWithPreRoll_IncludesAudioFromBeforeStart()
    {
        // Arrange
        await ArmDefaultMicrophoneAsync(preRollMilliseconds: 500);
        await Task.Delay(800, TestContext.Current.CancellationToken); // let the pre-roll fill
        string path = Path.Combine(_root.FullName, "preroll.wav");

        // Act
        await _recorder.StartRecordingAsync(path, filter: null, settings: null, TestContext.Current.CancellationToken);
        await Task.Delay(1000, TestContext.Current.CancellationToken);
        await _recorder.StopRecordingAsync(TestContext.Current.CancellationToken);

        // Assert: ~1 s recorded after Start plus ~0.5 s of pre-roll
        var duration = ReadDuration(path);
        Assert.InRange(duration.TotalSeconds, 1.3, 2.2);
        Assert.True(_recorder.IsArmed, "The microphone should stay armed after Stop.");
    }

    [Fact]
    public async Task PauseRecording_ThenResume_DoesNotWriteAudioCapturedWhilePaused()
    {
        // Arrange
        await ArmDefaultMicrophoneAsync(preRollMilliseconds: 0);
        string path = Path.Combine(_root.FullName, "pause.wav");
        await _recorder.StartRecordingAsync(path, filter: null, settings: null, TestContext.Current.CancellationToken);
        await Task.Delay(500, TestContext.Current.CancellationToken);

        // Act
        await _recorder.PauseRecordingAsync(TestContext.Current.CancellationToken);
        await Task.Delay(1500, TestContext.Current.CancellationToken);
        await _recorder.ResumeRecordingAsync(TestContext.Current.CancellationToken);
        await Task.Delay(500, TestContext.Current.CancellationToken);
        await _recorder.StopRecordingAsync(TestContext.Current.CancellationToken);

        // Assert: ~1 s of audio, not ~2.5 s
        var duration = ReadDuration(path);
        Assert.InRange(duration.TotalSeconds, 0.7, 1.6);
    }

    [Theory]
    [InlineData(OutputFormat.Mp3, ".mp3", 44100)]
    [InlineData(OutputFormat.Aac, ".m4a", 48000)]
    public async Task StartRecording_WithCompressedFormat_WritesPlayableFile(OutputFormat format, string extension, int sampleRate)
    {
        // Arrange
        Assert.SkipUnless(AudioEncoders.IsEncoderAvailable(format), $"No {format} encoder on this machine.");
        await ArmDefaultMicrophoneAsync(preRollMilliseconds: 0);
        string path = Path.Combine(_root.FullName, "compressed" + extension);
        var settings = new AudioSettings { OutputFormat = format, SampleRate = sampleRate, Channels = 2, BitsPerSample = 16 };

        // Act
        await _recorder.StartRecordingAsync(path, filter: null, settings, TestContext.Current.CancellationToken);
        await Task.Delay(1000, TestContext.Current.CancellationToken);
        await _recorder.StopRecordingAsync(TestContext.Current.CancellationToken);

        // Assert
        using var decoded = CodecFactory.Instance.GetCodec(path);
        Assert.Equal(sampleRate, decoded.WaveFormat.SampleRate);
        Assert.InRange(decoded.GetLength().TotalSeconds, 0.7, 1.6);
    }

    [Fact]
    public async Task StartRecording_WithVoiceProcessing_WritesFileOnCaptureThread()
    {
        // Arrange
        await ArmDefaultMicrophoneAsync(preRollMilliseconds: 0);
        string path = Path.Combine(_root.FullName, "voice.wav");
        var settings = new AudioSettings
        {
            SampleRate = 48000,
            Channels = 1,
            EnableNoiseReduction = true,
            AutoGainControl = true,
            EnableNoiseGate = true
        };

        // Act
        await _recorder.StartRecordingAsync(path, filter: null, settings, TestContext.Current.CancellationToken);
        await Task.Delay(1500, TestContext.Current.CancellationToken);
        await _recorder.StopRecordingAsync(TestContext.Current.CancellationToken);

        // Assert
        var duration = ReadDuration(path);
        Assert.InRange(duration.TotalSeconds, 1.1, 2.0);
    }

    [Theory]
    [InlineData(SystemAudioMode.MixWithMicrophone)]
    [InlineData(SystemAudioMode.SystemOnly)]
    public async Task StartRecording_WithSystemAudio_WritesFileForTheWholeRecording(SystemAudioMode mode)
    {
        // Arrange
        await ArmDefaultMicrophoneAsync(preRollMilliseconds: 500);
        var outputs = await _devices.GetPlaybackDevicesAsync(TestContext.Current.CancellationToken);
        Assert.SkipWhen(outputs.Count == 0, "No output device to capture system audio from.");
        string path = Path.Combine(_root.FullName, $"system-{mode}.wav");
        var settings = new AudioSettings { SampleRate = 48000, Channels = 2, SystemAudioMode = mode };

        // Act
        await _recorder.StartRecordingAsync(path, filter: null, settings, TestContext.Current.CancellationToken);
        await Task.Delay(1500, TestContext.Current.CancellationToken);
        await _recorder.PauseRecordingAsync(TestContext.Current.CancellationToken);
        await _recorder.ResumeRecordingAsync(TestContext.Current.CancellationToken);
        await Task.Delay(500, TestContext.Current.CancellationToken);
        await _recorder.StopRecordingAsync(TestContext.Current.CancellationToken);

        // Assert: pre-roll + about two seconds, clocked by the microphone.
        var duration = ReadDuration(path);
        Assert.InRange(duration.TotalSeconds, 2.0, 3.0);
    }

    private async Task ArmDefaultMicrophoneAsync(int preRollMilliseconds)
    {
        var devices = await _devices.GetAvailableDevicesWithInfoAsync(TestContext.Current.CancellationToken);
        Assert.SkipWhen(devices.Count == 0, "No capture device on this machine.");

        var target = devices.FirstOrDefault(d => d.IsDefault) ?? devices[0];
        var device = await _devices.SelectDeviceAsync(target.Id, TestContext.Current.CancellationToken);
        await _recorder.SetDeviceAsync(
            device,
            new CaptureOptions(KeepArmed: true, preRollMilliseconds),
            TestContext.Current.CancellationToken);

        Assert.True(_recorder.IsArmed);
    }

    private static TimeSpan ReadDuration(string path)
    {
        Assert.True(File.Exists(path), $"Recording was not written: {path}");
        using var reader = new WaveFileReader(path);
        return TimeSpan.FromSeconds((double)reader.Length / reader.WaveFormat.BytesPerSecond);
    }

    public void Dispose()
    {
        _recorder.Dispose();
        _devices.Dispose();
        _root.Delete(recursive: true);
    }
}
