using CSCore;
using CSCore.CoreAudioAPI;
using CSCore.SoundIn;
using CSCore.Streams;
using Microsoft.Extensions.Logging;
using VoiceRecorder.Logging;
using VoiceRecorder.Utils;

namespace VoiceRecorder.Services;

/// <summary>
/// Captures what the default output device plays (WASAPI loopback), resamples it to the microphone rate
/// and queues it in a <see cref="SystemAudioMixer"/>. Runs for one recording; created on Start, disposed on Stop.
/// </summary>
/// <remarks>Loopback delivers nothing while nothing plays; the mixer turns that into silence.</remarks>
internal sealed class SystemAudioCapture : IDisposable
{
    private const int LatencyMs = 20;

    private readonly WasapiLoopbackCapture _capture;
    private readonly SoundInSource _soundIn;
    private readonly WriteableBufferingSource _buffer;
    private readonly ISampleSource _resampled;
    private readonly SystemAudioMixer _mixer;
    private readonly ILogger _logger;
    private readonly Lock _lock = new();
    private readonly byte[] _readBuffer;
    private readonly float[] _sampleBuffer;
    private readonly int _channels;
    private bool _disposed;

    private SystemAudioCapture(
        WasapiLoopbackCapture capture,
        SoundInSource soundIn,
        WriteableBufferingSource buffer,
        ISampleSource resampled,
        SystemAudioMixer mixer,
        ILogger logger)
    {
        _capture = capture;
        _soundIn = soundIn;
        _buffer = buffer;
        _resampled = resampled;
        _mixer = mixer;
        _logger = logger;

        var format = soundIn.WaveFormat;
        _readBuffer = new byte[format.BytesPerSecond / 10 / format.BlockAlign * format.BlockAlign];
        _channels = resampled.WaveFormat.Channels;
        _sampleBuffer = new float[Math.Max(resampled.WaveFormat.SampleRate / 10, 256) * _channels];
    }

    /// <summary>
    /// Starts loopback capture of the default output into <paramref name="mixer"/> at <paramref name="sampleRate"/>.
    /// Throws <see cref="CoreAudioAPIException"/> when there is no output device to capture.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
        Justification = "The adapters are owned by the returned capture (disposed with _resampled); failures dispose them below.")]
    public static SystemAudioCapture Start(SystemAudioMixer mixer, int sampleRate, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(mixer);

        WasapiLoopbackCapture? capture = null;
        SoundInSource? soundIn = null;
        WriteableBufferingSource? buffer = null;
        ISampleSource? resampled = null;
        try
        {
            capture = new WasapiLoopbackCapture(LatencyMs);
            capture.Initialize();

            var format = capture.WaveFormat;
            soundIn = new SoundInSource(capture) { FillWithZeros = false };
            buffer = new WriteableBufferingSource(format, format.BytesPerSecond) { FillWithZeros = false };

            IWaveSource chain = format.SampleRate == sampleRate ? buffer : buffer.ChangeSampleRate(sampleRate);
            resampled = chain.ToSampleSource();

            var result = new SystemAudioCapture(capture, soundIn, buffer, resampled, mixer, logger);
            soundIn.DataAvailable += result.OnDataAvailable;
            capture.Start();

            logger.SystemAudioStarted(format.SampleRate, format.Channels, sampleRate);

            capture = null;
            soundIn = null;
            buffer = null;
            resampled = null;
            return result;
        }
        finally
        {
            resampled?.Dispose();
            buffer?.Dispose();
            soundIn?.Dispose();
            capture?.Dispose();
        }
    }

    /// <summary>Loopback thread: push the new audio through the resampler into the mixer.</summary>
    private void OnDataAvailable(object? sender, DataAvailableEventArgs e)
    {
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            try
            {
                int read;
                while ((read = _soundIn.Read(_readBuffer, 0, _readBuffer.Length)) > 0)
                {
                    _buffer.Write(_readBuffer, 0, read);

                    int samples;
                    while ((samples = _resampled.Read(_sampleBuffer, 0, _sampleBuffer.Length)) > 0)
                    {
                        _mixer.Push(_sampleBuffer.AsSpan(0, samples - (samples % _channels)), _channels);
                    }
                }
            }
            catch (Exception ex) when (ex is not ObjectDisposedException)
            {
                // The microphone part of the recording goes on; system audio becomes silence.
                _logger.SystemAudioFailed(ex);
            }
        }
    }

    /// <summary>Stops the loopback capture. Must not run on the loopback thread (Stop joins it).</summary>
    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
        }

        _soundIn.DataAvailable -= OnDataAvailable;
        try
        {
            _capture.Stop();
        }
        catch (Exception ex) when (ex is CoreAudioAPIException or InvalidOperationException or ObjectDisposedException)
        {
            _logger.SystemAudioFailed(ex);
        }

        _capture.Dispose();
        _soundIn.Dispose();
        _resampled.Dispose();
        _buffer.Dispose();
        _logger.SystemAudioStopped();
    }
}
