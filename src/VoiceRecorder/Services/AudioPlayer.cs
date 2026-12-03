using System.Diagnostics.CodeAnalysis;
using CSCore;
using CSCore.Codecs;
using CSCore.CoreAudioAPI;
using CSCore.SoundOut;
using Microsoft.Extensions.Logging;
using VoiceRecorder.Exceptions;
using VoiceRecorder.Interfaces;
using VoiceRecorder.Logging;
using VoiceRecorder.Models;
using VoiceRecorder.Models.Events;
using PlaybackState = VoiceRecorder.Models.PlaybackState;

namespace VoiceRecorder.Services;

/// <summary>
/// WASAPI file playback with pitch-preserving speed (<see cref="TimeStretchSampleSource"/>) on a chosen
/// output device. Every playback gets a generation number: the "stopped" notification of an older
/// playback (for example a track ending just as another one starts) is ignored, so it can never tear
/// down the new one.
/// </summary>
/// <remarks>
/// Public operations are serialized by <see cref="_operationLock"/>. <see cref="_stateLock"/> guards
/// the current output/source, so the progress timer never reads a source that is being disposed.
/// </remarks>
internal sealed class AudioPlayer(IAudioDevice audioDevice, ILogger<AudioPlayer> logger) : IAudioPlayer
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
    [SuppressMessage("Usage", "CA2213:Disposable fields should be disposed",
        Justification = "Part of the _waveSource chain, which disposes it.")]
    private TimeStretchSampleSource? _stretch;
    private MMDevice? _outputDevice;
    private string? _outputDeviceId;
    private string? _currentFilePath;
    private PlaybackState _playbackState = PlaybackState.Stopped;
    private int _generation;
    private Timer? _progressTimer;
    private float _volume = 1.0f;
    private double _speed = 1.0;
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

    public double PlaybackSpeed
    {
        get => _speed;
        set
        {
            _speed = Math.Clamp(value, AudioSettings.MinPlaybackSpeed, AudioSettings.MaxPlaybackSpeed);
            lock (_stateLock)
            {
                _stretch?.Speed = _speed;
            }
        }
    }

    public string? OutputDeviceId => _outputDeviceId;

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
            lock (_stateLock) return _stretch is { CanSeek: true } source ? source.GetPosition() : TimeSpan.Zero;
        }
    }

    public TimeSpan Duration
    {
        get
        {
            lock (_stateLock) return _stretch is { CanSeek: true } source ? source.GetLength() : TimeSpan.Zero;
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
            StopCore(notify: true);

            if (await StartCoreAsync(filePath, TimeSpan.Zero, cancellationToken).ConfigureAwait(false))
            {
                StartProgressTimer();
                PlaybackStatusChanged?.Invoke(this, new PlaybackStatusEventArgs(PlaybackState.Playing, Path.GetFileName(filePath)));
            }
        }
        finally
        {
            _operationLock.Release();
        }
    }

    public async Task SetOutputDeviceAsync(string? deviceId, CancellationToken cancellationToken = default)
    {
        await _warmUpTask.ConfigureAwait(false);

        await _operationLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (string.Equals(_outputDeviceId, deviceId, StringComparison.Ordinal))
            {
                return;
            }

            _outputDeviceId = deviceId;
            logger.OutputDeviceChanged(deviceId is null);

            string? filePath;
            PlaybackState state;
            TimeSpan position;
            lock (_stateLock)
            {
                filePath = _currentFilePath;
                state = _playbackState;
                position = _stretch is { CanSeek: true } source ? source.GetPosition() : TimeSpan.Zero;
            }

            if (filePath is null || state == PlaybackState.Stopped)
            {
                return;
            }

            // Move the running playback to the new device at the same position, without a "stopped" blink.
            StopCore(notify: false);
            string fileName = Path.GetFileName(filePath);

            if (!await StartCoreAsync(filePath, position, cancellationToken).ConfigureAwait(false))
            {
                PlaybackStatusChanged?.Invoke(this, new PlaybackStatusEventArgs(PlaybackState.Stopped, fileName));
                return;
            }

            if (state == PlaybackState.Paused)
            {
                await PauseCoreAsync(cancellationToken).ConfigureAwait(false);
                ReportProgress(force: true);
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

    /// <summary>
    /// Opens <paramref name="filePath"/> on the selected output and starts it at <paramref name="position"/>.
    /// Reports failures through <see cref="PlaybackStatusChanged"/>. Caller holds <see cref="_operationLock"/>.
    /// </summary>
    private async Task<bool> StartCoreAsync(string filePath, TimeSpan position, CancellationToken cancellationToken)
    {
        string fileName = Path.GetFileName(filePath);
        MMDevice? device = await OpenOutputDeviceAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            // COM objects are created and driven from the thread pool (MTA), not the UI thread.
            var owned = device;
            device = null;
            await Task.Run(() => OpenAndPlay(filePath, owned, position), cancellationToken).ConfigureAwait(false);
            return true;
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
            return false;
        }
        finally
        {
            device?.Dispose();
        }
    }

    /// <summary>The chosen output device, or <c>null</c> for the Windows default (also when the chosen one is gone).</summary>
    private async Task<MMDevice?> OpenOutputDeviceAsync(CancellationToken cancellationToken)
    {
        if (_outputDeviceId is null)
        {
            return null;
        }

        try
        {
            return await audioDevice.OpenPlaybackDeviceAsync(_outputDeviceId, cancellationToken).ConfigureAwait(false);
        }
        catch (AudioDeviceException ex)
        {
            logger.OutputDeviceUnavailable(ex);
            return null;
        }
    }

    /// <summary>Takes ownership of <paramref name="device"/> (null = default output).</summary>
    private void OpenAndPlay(string filePath, MMDevice? device, TimeSpan position)
    {
        IWaveSource? codec = null;
        TimeStretchSampleSource? stretch = null;
        IWaveSource? waveSource = null;
        WasapiOut? output = null;

        try
        {
            codec = CodecFactory.Instance.GetCodec(filePath);
            var format = codec.WaveFormat;
            var length = codec.CanSeek ? codec.GetLength() : TimeSpan.Zero;

            stretch = new TimeStretchSampleSource(codec.ToSampleSource()) { Speed = _speed };
            codec = null; // Owned by the stretch chain.

            if (position > TimeSpan.Zero && stretch.CanSeek)
            {
                stretch.SetPosition(position < length ? position : length);
            }

            var chainedStretch = stretch;
            waveSource = stretch.ToWaveSource();
            stretch = null; // Owned by the wave adapter.

            output = new WasapiOut { Latency = OutputLatencyMs };
            if (device is not null)
            {
                output.Device = device;
            }

            int generation;
            lock (_stateLock)
            {
                generation = ++_generation;
            }

            output.Stopped += (_, _) => OnOutputStopped(generation);
            output.Initialize(waveSource);
            output.Volume = _volume;
            output.Play();

            logger.PlaybackStarted(format.SampleRate, format.Channels, length);
            logger.PlayingFile(filePath);

            lock (_stateLock)
            {
                _soundOut = output;
                _waveSource = waveSource;
                _stretch = chainedStretch;
                _outputDevice = device;
                _currentFilePath = filePath;
                _playbackState = PlaybackState.Playing;
            }

            // Ownership moved to the fields.
            output = null;
            waveSource = null;
            device = null;
        }
        finally
        {
            output?.Dispose();
            waveSource?.Dispose();
            stretch?.Dispose();
            codec?.Dispose();
            device?.Dispose();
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
                    StopCore(notify: true);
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
            await PauseCoreAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _operationLock.Release();
        }
    }

    /// <summary>Caller holds <see cref="_operationLock"/>.</summary>
    private async Task PauseCoreAsync(CancellationToken cancellationToken)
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
                if (_stretch is not { CanSeek: true } source)
                {
                    return;
                }

                var clamped = position < TimeSpan.Zero ? TimeSpan.Zero : position;
                var length = source.GetLength();
                source.SetPosition(clamped > length ? length : clamped);
            }

            ReportProgress(force: true);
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
            StopCore(notify: true);
        }
        finally
        {
            _operationLock.Release();
        }
    }

    /// <summary>
    /// Stops and releases the current playback. Caller holds <see cref="_operationLock"/> (or is disposing).
    /// With <paramref name="notify"/> false (switching devices) no "stopped" status is raised.
    /// </summary>
    private void StopCore(bool notify)
    {
        WasapiOut? output;
        IWaveSource? source;
        MMDevice? device;
        string? filePath;
        bool wasActive;

        lock (_stateLock)
        {
            // A new generation makes the Stopped notification caused by output.Stop() below a no-op.
            _generation++;

            output = _soundOut;
            source = _waveSource;
            device = _outputDevice;
            filePath = _currentFilePath;
            wasActive = _playbackState != PlaybackState.Stopped;

            _soundOut = null;
            _waveSource = null;
            _stretch = null;
            _outputDevice = null;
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

        // Disposes the whole chain: wave adapter -> time stretch -> sample adapter -> decoder.
        source?.Dispose();
        device?.Dispose();

        if (wasActive && notify)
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
            _progressTimer = new Timer(_ => ReportProgress(force: false), null, TimeSpan.Zero, ProgressInterval);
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

    /// <summary>
    /// Timer callback (thread pool). Reads the position under the state lock, so the source cannot be
    /// disposed meanwhile. <paramref name="force"/> also reports while paused (after a seek).
    /// </summary>
    private void ReportProgress(bool force)
    {
        PlaybackProgressEventArgs? args = null;

        try
        {
            lock (_stateLock)
            {
                bool active = _playbackState == PlaybackState.Playing || (force && _playbackState == PlaybackState.Paused);
                if (active && _stretch is { CanSeek: true } source)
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
            StopCore(notify: true);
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
