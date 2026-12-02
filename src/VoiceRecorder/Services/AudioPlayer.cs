using System.Diagnostics.CodeAnalysis;
using CSCore;
using CSCore.Codecs;
using CSCore.SoundOut;
using CSCore.Streams.Effects;
using Microsoft.Extensions.Logging;
using VoiceRecorder.Interfaces;
using VoiceRecorder.Logging;
using VoiceRecorder.Models;
using VoiceRecorder.Models.Events;
using PlaybackState = VoiceRecorder.Models.PlaybackState;

namespace VoiceRecorder.Services;

internal sealed class AudioPlayer(ILogger<AudioPlayer> logger) : IAudioPlayer
{
    /// <summary>Opens and closes a WASAPI output once so the first real playback starts faster.</summary>
    private readonly Task _warmUpTask = Task.Run(() => WarmUpWasapiAsync(logger));

    private IWaveSource? _waveSource;
    private ISampleSource? _sampleSource;
    private Equalizer? _equalizer;

    [SuppressMessage("Performance", "CA1859:Use concrete types when possible for improved performance")]
    private ISoundOut? _soundOut;

    private bool _disposed;
    private float _volume = 1.0f;
    private PlaybackState _playbackState = PlaybackState.Stopped;
    private string? _currentFilePath;
    private readonly SemaphoreSlim _playbackLock = new(1, 1);
    private CancellationTokenSource? _playbackCts;
    private System.Threading.Timer? _progressTimer;

    private readonly float[] _equalizerBands = new float[10];
    private static readonly int[] BandFrequencies = [32, 64, 125, 250, 500, 1000, 2000, 4000, 8000, 16000];

    public float Volume
    {
        get => _volume;
        set
        {
            _volume = Math.Clamp(value, 0f, 1f);
            if (_soundOut != null)
            {
                _soundOut.Volume = _volume;
            }
        }
    }

    public PlaybackState CurrentPlaybackState => _playbackState;

    public TimeSpan Position
    {
        get
        {
            if (_waveSource != null && _waveSource.CanSeek)
            {
                return _waveSource.GetPosition();
            }

            return TimeSpan.Zero;
        }
        set
        {
            if (_waveSource != null && _waveSource.CanSeek)
            {
                _waveSource.SetPosition(value);
            }
        }
    }

    public TimeSpan Duration
    {
        get
        {
            if (_waveSource != null && _waveSource.CanSeek)
            {
                return _waveSource.GetLength();
            }

            return TimeSpan.Zero;
        }
    }

    public IReadOnlyList<int> EqualizerFrequencies => BandFrequencies;

    public event EventHandler<PlaybackStatusEventArgs>? PlaybackStatusChanged;
    public event EventHandler<PlaybackProgressEventArgs>? PlaybackProgressChanged;

    public void SetEqualizerBand(int bandIndex, float gainDb)
    {
        if (bandIndex >= 0 && bandIndex < _equalizerBands.Length)
        {
            _equalizerBands[bandIndex] = Math.Clamp(gainDb, -12f, 12f);

            if (_equalizer != null && bandIndex < _equalizer.SampleFilters.Count)
            {
                _equalizer.SampleFilters[bandIndex].AverageGainDB = _equalizerBands[bandIndex];
            }
        }
    }

    public float GetEqualizerBand(int bandIndex)
    {
        if (bandIndex >= 0 && bandIndex < _equalizerBands.Length)
        {
            return _equalizerBands[bandIndex];
        }

        return 0f;
    }

    public void ResetEqualizer()
    {
        for (int i = 0; i < _equalizerBands.Length; i++)
        {
            _equalizerBands[i] = 0f;
            if (_equalizer != null && i < _equalizer.SampleFilters.Count)
            {
                _equalizer.SampleFilters[i].AverageGainDB = 0f;
            }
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

    public async Task PlayFileAsync(string filePath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        // Never create the playback output while the warm-up output still exists.
        await _warmUpTask.ConfigureAwait(false);

        await _playbackLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await StopFileInternalAsync(cancellationToken).ConfigureAwait(false);

            _playbackCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

            try
            {
                _currentFilePath = filePath;
                var token = _playbackCts.Token;

                await Task.Run(async () =>
                {
                    _waveSource = CodecFactory.Instance.GetCodec(_currentFilePath);

                    _sampleSource = _waveSource.ToSampleSource();

                    _equalizer = Equalizer.Create10BandEqualizer(_sampleSource);
                    for (int i = 0; i < _equalizerBands.Length && i < _equalizer.SampleFilters.Count; i++)
                    {
                        _equalizer.SampleFilters[i].AverageGainDB = _equalizerBands[i];
                    }

                    var finalSource = _equalizer.ToWaveSource();

                    var wasapiOut = new WasapiOut { Latency = 100 };
                    _soundOut = wasapiOut;

                    _soundOut.Stopped += OnPlaybackStopped;
                    _soundOut.Initialize(finalSource);
                    _soundOut.Volume = _volume;

                    await Task.Delay(50, token).ConfigureAwait(false);

                    _soundOut.Play();
                }, token).ConfigureAwait(false);

                _playbackState = PlaybackState.Playing;

                var playbackFormat = _waveSource?.WaveFormat;
                logger.PlaybackStarted(playbackFormat?.SampleRate ?? 0, playbackFormat?.Channels ?? 0, Duration);
                logger.PlayingFile(filePath);

                StartProgressTimer();

                PlaybackStatusChanged?.Invoke(this, new PlaybackStatusEventArgs(
                    PlaybackState.Playing,
                    Path.GetFileName(_currentFilePath)));
            }
            catch (OperationCanceledException)
            {
                _currentFilePath = null;
                _playbackState = PlaybackState.Stopped;
                throw;
            }
            catch (IOException ex)
            {
                logger.PlaybackFailed("file access error", ex);
                _currentFilePath = null;
                _playbackState = PlaybackState.Stopped;
                PlaybackStatusChanged?.Invoke(this, new PlaybackStatusEventArgs(
                    $"File access error: {ex.Message}",
                    Path.GetFileName(filePath)));
            }
            catch (NotSupportedException ex)
            {
                logger.PlaybackFailed("unsupported format", ex);
                _currentFilePath = null;
                _playbackState = PlaybackState.Stopped;
                PlaybackStatusChanged?.Invoke(this, new PlaybackStatusEventArgs(
                    $"Unsupported audio format: {ex.Message}",
                    Path.GetFileName(filePath)));
            }
            catch (UnauthorizedAccessException ex)
            {
                logger.PlaybackFailed("access denied", ex);
                _currentFilePath = null;
                _playbackState = PlaybackState.Stopped;
                PlaybackStatusChanged?.Invoke(this, new PlaybackStatusEventArgs(
                    $"Access denied: {ex.Message}",
                    Path.GetFileName(filePath)));
            }
        }
        finally
        {
            _playbackLock.Release();
        }
    }

    public async Task PausePlaybackAsync(CancellationToken cancellationToken = default)
    {
        await _playbackLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_soundOut != null && _playbackState == PlaybackState.Playing)
            {
                await Task.Run(() =>
                {
                    try
                    {
                        _soundOut.Pause();
                        _playbackState = PlaybackState.Paused;
                        StopProgressTimer();
                        PlaybackStatusChanged?.Invoke(this, new PlaybackStatusEventArgs(
                            PlaybackState.Paused,
                            Path.GetFileName(_currentFilePath ?? string.Empty)));
                    }
                    catch (InvalidOperationException ex)
                    {
                        logger.PlaybackOperationFailed("pause", ex);
                    }
                }, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            _playbackLock.Release();
        }
    }

    public async Task ResumePlaybackAsync(CancellationToken cancellationToken = default)
    {
        await _playbackLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_soundOut != null && _playbackState == PlaybackState.Paused)
            {
                await Task.Run(() =>
                {
                    try
                    {
                        _soundOut.Play();
                        _playbackState = PlaybackState.Playing;
                        StartProgressTimer();
                        PlaybackStatusChanged?.Invoke(this, new PlaybackStatusEventArgs(
                            PlaybackState.Playing,
                            Path.GetFileName(_currentFilePath ?? string.Empty)));
                    }
                    catch (InvalidOperationException ex)
                    {
                        logger.PlaybackOperationFailed("resume", ex);
                    }
                }, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            _playbackLock.Release();
        }
    }

    public async Task SeekAsync(TimeSpan position, CancellationToken cancellationToken = default)
    {
        await _playbackLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_waveSource != null && _waveSource.CanSeek)
            {
                await Task.Run(() =>
                {
                    Position = position;
                    NotifyProgressUpdate();
                }, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            _playbackLock.Release();
        }
    }

    public async Task SetPlaybackSpeedAsync(float speed, CancellationToken cancellationToken = default)
    {
        await Task.CompletedTask;
        logger.PlaybackSpeedNotImplemented(speed);
    }

    private void StartProgressTimer()
    {
        StopProgressTimer();
        _progressTimer = new System.Threading.Timer(_ => NotifyProgressUpdate(), null, TimeSpan.Zero,
            TimeSpan.FromMilliseconds(100));
    }

    private void StopProgressTimer()
    {
        _progressTimer?.Dispose();
        _progressTimer = null;
    }

    private void NotifyProgressUpdate()
    {
        if (_waveSource != null && _playbackState == PlaybackState.Playing)
        {
            var position = Position;
            var duration = Duration;
            PlaybackProgressChanged?.Invoke(this, new PlaybackProgressEventArgs(position, duration));
        }
    }

    private async void OnPlaybackStopped(object? sender, EventArgs e)
    {
        if (_playbackState != PlaybackState.Stopped)
        {
            StopProgressTimer();
            string? lastFile = _currentFilePath != null ? Path.GetFileName(_currentFilePath) : null;
            await StopInternalAsync(lastFile, CancellationToken.None).ConfigureAwait(false);
        }
    }

    private async Task StopInternalAsync(string? previousFileOverride = null,
        CancellationToken cancellationToken = default)
    {
        StopProgressTimer();

        await Task.Run(() =>
        {
            if (cancellationToken.IsCancellationRequested)
                return;

            if (_soundOut != null)
            {
                _soundOut.Stopped -= OnPlaybackStopped;

                try
                {
                    _soundOut.Stop();
                }
                catch (Exception ex)
                {
                    logger.PlaybackCleanupFailed("output (stop)", ex);
                }

                try
                {
                    _soundOut.Dispose();
                }
                catch (Exception ex)
                {
                    logger.PlaybackCleanupFailed("output", ex);
                }

                _soundOut = null;
            }

            _equalizer = null;
            _sampleSource = null;

            if (_waveSource != null)
            {
                try
                {
                    _waveSource.Dispose();
                }
                catch (Exception ex)
                {
                    logger.PlaybackCleanupFailed("source", ex);
                }

                _waveSource = null;
            }
        }, cancellationToken).ConfigureAwait(false);

        string? fileForEvent = previousFileOverride ??
                               (_currentFilePath != null ? Path.GetFileName(_currentFilePath) : null);
        _currentFilePath = null;

        if (_playbackState != PlaybackState.Stopped)
        {
            _playbackState = PlaybackState.Stopped;
            logger.PlaybackStopped();
            PlaybackStatusChanged?.Invoke(this, new PlaybackStatusEventArgs(
                PlaybackState.Stopped,
                fileForEvent ?? string.Empty));
        }
    }

    private async Task StopFileInternalAsync(CancellationToken cancellationToken = default)
    {
        if (_playbackState == PlaybackState.Stopped && _soundOut == null && _waveSource == null)
        {
            return;
        }

        if (_playbackCts != null)
        {
            await _playbackCts.CancelAsync().ConfigureAwait(false);
        }

        await StopInternalAsync(null, cancellationToken).ConfigureAwait(false);
    }

    public async Task StopFileAsync(CancellationToken cancellationToken = default)
    {
        await _playbackLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await StopFileInternalAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _playbackLock.Release();
        }
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            StopProgressTimer();

            try
            {
                StopFileAsync().GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                logger.DisposeFailed(ex);
            }

            _playbackCts?.Dispose();
            _playbackLock.Dispose();

            _disposed = true;
        }
    }
}
