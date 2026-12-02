using CSCore;
using CSCore.Codecs;
using CSCore.CoreAudioAPI;
using CSCore.SoundOut;
using Microsoft.Extensions.Logging;
using VoiceRecorder.Interfaces;
using VoiceRecorder.Logging;
using VoiceRecorder.Models.Events;
using PlaybackState = VoiceRecorder.Models.PlaybackState;

namespace VoiceRecorder.Services;

/// <summary>
/// WASAPI file playback. Every playback gets a generation number: the "stopped" notification of an
/// older playback (for example a track ending just as another one starts) is ignored, so it can
/// never tear down the new one.
/// </summary>
/// <remarks>
/// Public operations are serialized by <see cref="_operationLock"/>. <see cref="_stateLock"/> guards
/// the current output/source, so the progress timer never reads a source that is being disposed.
/// </remarks>
internal sealed class AudioPlayer(ILogger<AudioPlayer> logger) : IAudioPlayer
{
    private const int OutputLatencyMs = 100;
    private static readonly TimeSpan ProgressInterval = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan DisposeTimeout = TimeSpan.FromSeconds(2);

    /// <summary>Opens and closes a WASAPI output once so the first real playback starts faster.</summary>
    private readonly Task _warmUpTask = Task.Run(() => WarmUpWasapiAsync(logger));

    private readonly SemaphoreSlim _operationLock = new(1, 1);
    private readonly Lock _stateLock = new();

    private WasapiOut? _soundOut;
    private IWaveSource? _waveSource;
    private string? _currentFilePath;
    private PlaybackState _playbackState = PlaybackState.Stopped;
    private int _generation;
    private Timer? _progressTimer;
    private float _volume = 1.0f;
    private bool _disposed;

    public float Volume
    {
        get => _volume;
        set
        {
            _volume = Math.Clamp(value, 0f, 1f);
            lock (_stateLock)
            {
                if (_soundOut != null)
                {
                    _soundOut.Volume = _volume;
                }
            }
        }
    }

    public PlaybackState CurrentPlaybackState
    {
        get
        {
            lock (_stateLock) return _playbackState;
        }
    }

    public TimeSpan Position
    {
        get
        {
            lock (_stateLock) return _waveSource is { CanSeek: true } source ? source.GetPosition() : TimeSpan.Zero;
        }
    }

    public TimeSpan Duration
    {
        get
        {
            lock (_stateLock) return _waveSource is { CanSeek: true } source ? source.GetLength() : TimeSpan.Zero;
        }
    }

    public event EventHandler<PlaybackStatusEventArgs>? PlaybackStatusChanged;
    public event EventHandler<PlaybackProgressEventArgs>? PlaybackProgressChanged;

    public async Task PlayFileAsync(string filePath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        // Never create the playback output while the warm-up output still exists.
        await _warmUpTask.ConfigureAwait(false);

        await _operationLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            StopCore();

            string fileName = Path.GetFileName(filePath);
            try
            {
                // COM objects are created and driven from the thread pool (MTA), not the UI thread.
                await Task.Run(() => OpenAndPlay(filePath), cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException
                                           or CoreAudioAPIException or InvalidOperationException)
            {
                string reason = ex switch
                {
                    NotSupportedException => "Unsupported audio format",
                    UnauthorizedAccessException => "Access denied",
                    CoreAudioAPIException => "Audio output unavailable",
                    _ => "File access error"
                };

                logger.PlaybackFailed(reason, ex);
                PlaybackStatusChanged?.Invoke(this, new PlaybackStatusEventArgs($"{reason}: {ex.Message}", fileName));
                return;
            }

            StartProgressTimer();
            PlaybackStatusChanged?.Invoke(this, new PlaybackStatusEventArgs(PlaybackState.Playing, fileName));
        }
        finally
        {
            _operationLock.Release();
        }
    }

    private void OpenAndPlay(string filePath)
    {
        IWaveSource? source = null;
        WasapiOut? output = null;

        try
        {
            source = CodecFactory.Instance.GetCodec(filePath);
            output = new WasapiOut { Latency = OutputLatencyMs };

            int generation;
            lock (_stateLock)
            {
                generation = ++_generation;
            }

            output.Stopped += (_, _) => OnOutputStopped(generation);
            output.Initialize(source);
            output.Volume = _volume;
            output.Play();

            var format = source.WaveFormat;
            logger.PlaybackStarted(format.SampleRate, format.Channels, source.CanSeek ? source.GetLength() : TimeSpan.Zero);
            logger.PlayingFile(filePath);

            lock (_stateLock)
            {
                _soundOut = output;
                _waveSource = source;
                _currentFilePath = filePath;
                _playbackState = PlaybackState.Playing;
            }

            // Ownership moved to the fields.
            output = null;
            source = null;
        }
        finally
        {
            output?.Dispose();
            source?.Dispose();
        }
    }

    /// <summary>
    /// Raised on CSCore's playback thread when a track ends (or is stopped). Cleanup is moved to the
    /// thread pool: disposing the output from its own playback thread would wait for itself.
    /// </summary>
    private void OnOutputStopped(int generation)
    {
        _ = Task.Run(() => HandlePlaybackEndedAsync(generation));
    }

    private async Task HandlePlaybackEndedAsync(int generation)
    {
        try
        {
            await _operationLock.WaitAsync().ConfigureAwait(false);
            try
            {
                bool isCurrent;
                lock (_stateLock)
                {
                    isCurrent = generation == _generation;
                }

                if (!_disposed && isCurrent)
                {
                    StopCore();
                }
            }
            finally
            {
                _operationLock.Release();
            }
        }
        catch (ObjectDisposedException)
        {
            // The player was disposed while the end of the track was being handled.
        }
        catch (Exception ex)
        {
            logger.PlaybackOperationFailed("finish", ex);
        }
    }

    public async Task PausePlaybackAsync(CancellationToken cancellationToken = default)
    {
        await _operationLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            WasapiOut? output;
            string fileName;
            lock (_stateLock)
            {
                if (_playbackState != PlaybackState.Playing || _soundOut is null)
                {
                    return;
                }

                output = _soundOut;
                fileName = Path.GetFileName(_currentFilePath ?? string.Empty);
            }

            try
            {
                await Task.Run(output.Pause, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is InvalidOperationException or CoreAudioAPIException)
            {
                logger.PlaybackOperationFailed("pause", ex);
                return;
            }

            lock (_stateLock)
            {
                _playbackState = PlaybackState.Paused;
            }

            StopProgressTimer();
            PlaybackStatusChanged?.Invoke(this, new PlaybackStatusEventArgs(PlaybackState.Paused, fileName));
        }
        finally
        {
            _operationLock.Release();
        }
    }

    public async Task ResumePlaybackAsync(CancellationToken cancellationToken = default)
    {
        await _operationLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            WasapiOut? output;
            string fileName;
            lock (_stateLock)
            {
                if (_playbackState != PlaybackState.Paused || _soundOut is null)
                {
                    return;
                }

                output = _soundOut;
                fileName = Path.GetFileName(_currentFilePath ?? string.Empty);
            }

            try
            {
                await Task.Run(output.Play, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is InvalidOperationException or CoreAudioAPIException)
            {
                logger.PlaybackOperationFailed("resume", ex);
                return;
            }

            lock (_stateLock)
            {
                _playbackState = PlaybackState.Playing;
            }

            StartProgressTimer();
            PlaybackStatusChanged?.Invoke(this, new PlaybackStatusEventArgs(PlaybackState.Playing, fileName));
        }
        finally
        {
            _operationLock.Release();
        }
    }

    public async Task SeekAsync(TimeSpan position, CancellationToken cancellationToken = default)
    {
        await _operationLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            lock (_stateLock)
            {
                if (_waveSource is not { CanSeek: true } source)
                {
                    return;
                }

                var clamped = position < TimeSpan.Zero ? TimeSpan.Zero : position;
                var length = source.GetLength();
                source.SetPosition(clamped > length ? length : clamped);
            }

            ReportProgress();
        }
        finally
        {
            _operationLock.Release();
        }
    }

    public async Task StopFileAsync(CancellationToken cancellationToken = default)
    {
        await _operationLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            StopCore();
        }
        finally
        {
            _operationLock.Release();
        }
    }

    /// <summary>Stops and releases the current playback. Caller holds <see cref="_operationLock"/> (or is disposing).</summary>
    private void StopCore()
    {
        WasapiOut? output;
        IWaveSource? source;
        string? filePath;
        bool wasActive;

        lock (_stateLock)
        {
            // A new generation makes the Stopped notification caused by output.Stop() below a no-op.
            _generation++;

            output = _soundOut;
            source = _waveSource;
            filePath = _currentFilePath;
            wasActive = _playbackState != PlaybackState.Stopped;

            _soundOut = null;
            _waveSource = null;
            _currentFilePath = null;
            _playbackState = PlaybackState.Stopped;
        }

        StopProgressTimer();

        if (output != null)
        {
            try
            {
                output.Stop();
            }
            catch (Exception ex) when (ex is InvalidOperationException or CoreAudioAPIException)
            {
                logger.PlaybackCleanupFailed("output (stop)", ex);
            }

            output.Dispose();
        }

        source?.Dispose();

        if (wasActive)
        {
            logger.PlaybackStopped();
            PlaybackStatusChanged?.Invoke(this, new PlaybackStatusEventArgs(
                PlaybackState.Stopped,
                Path.GetFileName(filePath ?? string.Empty)));
        }
    }

    private void StartProgressTimer()
    {
        lock (_stateLock)
        {
            _progressTimer?.Dispose();
            _progressTimer = new Timer(_ => ReportProgress(), null, TimeSpan.Zero, ProgressInterval);
        }
    }

    private void StopProgressTimer()
    {
        lock (_stateLock)
        {
            _progressTimer?.Dispose();
            _progressTimer = null;
        }
    }

    /// <summary>Timer callback (thread pool). Reads the position under the state lock, so the source cannot be disposed meanwhile.</summary>
    private void ReportProgress()
    {
        PlaybackProgressEventArgs? args = null;

        try
        {
            lock (_stateLock)
            {
                if (_playbackState == PlaybackState.Playing && _waveSource is { CanSeek: true } source)
                {
                    args = new PlaybackProgressEventArgs(source.GetPosition(), source.GetLength());
                }
            }
        }
        catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException)
        {
            logger.ProgressUpdateSkipped(ex);
            return;
        }

        if (args != null)
        {
            PlaybackProgressChanged?.Invoke(this, args);
        }
    }

    private static async Task WarmUpWasapiAsync(ILogger logger)
    {
        try
        {
            using var tempOut = new WasapiOut();
            await Task.Delay(50).ConfigureAwait(false);
            logger.WasapiWarmedUp();
        }
        catch (Exception ex)
        {
            logger.WasapiWarmUpFailed(ex);
        }
    }

    /// <summary>Releases playback synchronously; no async work is blocked on.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        // Let an in-flight operation finish; if one hangs, release anyway rather than block shutdown.
        bool acquired = _operationLock.Wait(DisposeTimeout);
        try
        {
            StopCore();
        }
        finally
        {
            if (acquired)
            {
                _operationLock.Release();
            }
        }

        _operationLock.Dispose();
    }
}
