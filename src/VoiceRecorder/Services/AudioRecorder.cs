using CSCore;
using CSCore.CoreAudioAPI;
using CSCore.SoundIn;
using CSCore.Streams;
using Microsoft.Extensions.Logging;
using VoiceRecorder.Exceptions;
using VoiceRecorder.Filters.Interfaces;
using VoiceRecorder.Interfaces;
using VoiceRecorder.Logging;
using VoiceRecorder.Models;
using VoiceRecorder.Models.Enums;
using VoiceRecorder.Models.Events;
using VoiceRecorder.Utils;

namespace VoiceRecorder.Services;

/// <summary>
/// WASAPI capture with an "armed" mode: the microphone is opened when it is selected and stays open,
/// a <see cref="CaptureRouter"/> keeps a short pre-roll while idle, and a <see cref="RecordingSession"/>
/// is attached on Start and detached on Stop without touching the device. Bluetooth headsets therefore
/// switch to their hands-free profile once, up front, instead of swallowing the start of every recording.
/// </summary>
internal sealed class AudioRecorder(ILogger<AudioRecorder> logger) : IAudioRecorder
{
    private const int CaptureLatencyMs = 50;
    private const int FirstDataTimeoutMs = 3000;

    // Public operations (SetDevice/Start/Stop/Pause/Resume) are serialized by _operationLock.
    // _captureLock guards the fields shared with the capture thread; it is never held while
    // stopping the capture, because WasapiCapture.Stop joins the capture thread.
    private readonly SemaphoreSlim _operationLock = new(1, 1);
    private readonly Lock _captureLock = new();

    private MMDevice? _device;
    private CaptureOptions _options = new(KeepArmed: true, PreRollMilliseconds: 1000);
    private WasapiCapture? _capture;
    private SoundInSource? _soundIn;
    private CaptureRouter? _router;
    private RecordingSession? _session;
    private TaskCompletionSource? _firstData;
    private byte[] _readBuffer = [];
    private float _peakLevel;
    private float _averageLevel;
    private bool _disposed;

    public bool IsArmed
    {
        get
        {
            lock (_captureLock) return _capture is not null;
        }
    }

    public bool IsRecording
    {
        get
        {
            lock (_captureLock) return _session is not null;
        }
    }

    public bool IsPaused
    {
        get
        {
            lock (_captureLock) return _router?.IsPaused ?? false;
        }
    }

    public TimeSpan RecordingDuration => Volatile.Read(ref _session)?.Duration ?? TimeSpan.Zero;

    public long BytesRecorded => Volatile.Read(ref _session)?.BytesWritten ?? 0;

    public event EventHandler? RecordingStarted;
    public event EventHandler<AudioDataEventArgs>? AudioDataAvailable;
    public event EventHandler<AudioLevelEventArgs>? AudioLevelChanged;
    public event EventHandler<RecordingProgressEventArgs>? RecordingProgressChanged;
    public event EventHandler<CaptureFailedEventArgs>? CaptureFailed;

    public async Task SetDeviceAsync(MMDevice device, CaptureOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(options);

        await _operationLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (IsRecording)
            {
                device.Dispose();
                throw new InvalidOperationException("Cannot change device while recording.");
            }

            DisarmCore();

            _device?.Dispose();
            _device = device;
            _options = options;
            logger.DeviceSet(device.FriendlyName);

            if (options.KeepArmed)
            {
                ArmCore();
            }
        }
        finally
        {
            _operationLock.Release();
        }
    }

    public async Task StartRecordingAsync(
        string outputFilePath,
        IAudioFilter? filter,
        AudioSettings? settings = null,
        CancellationToken cancellationToken = default)
    {
        await _operationLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        bool armedForThisRecording = false;
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (IsRecording)
            {
                throw new InvalidOperationException("Recording is already in progress.");
            }

            if (_device == null)
            {
                throw new InvalidOperationException("No microphone selected.");
            }

            if (!IsArmed)
            {
                // Not kept armed (setting off, or re-arming after a device failure):
                // open the device now and wait until it actually delivers audio.
                ArmCore();
                armedForThisRecording = true;
                await WaitForFirstDataAsync(cancellationToken).ConfigureAwait(false);
            }

            WaveFormat captureFormat;
            lock (_captureLock)
            {
                captureFormat = _soundIn?.WaveFormat
                                ?? throw new AudioDeviceException(AudioDeviceErrorType.DeviceNotFound,
                                    "The microphone stopped before recording could start.");
            }

            var outputFormat = GetOutputFormatFromPath(outputFilePath);

            // Building the chain and opening the file happens outside the capture lock,
            // so the capture thread keeps filling the pre-roll meanwhile.
            RecordingSession? session = RecordingSession.Create(
                outputFilePath, captureFormat, filter, settings, outputFormat, logger);

            int preRollBytes;
            WaveFormat format;
            try
            {
                lock (_captureLock)
                {
                    if (_router is null)
                    {
                        throw new AudioDeviceException(AudioDeviceErrorType.DeviceNotFound,
                            "The microphone stopped before recording could start.");
                    }

                    preRollBytes = _router.Attach(session);
                    Volatile.Write(ref _session, session);
                }

                format = session.OutputWaveFormat;

                // Ownership moved to the router; it is finished by Stop, Disarm or a capture failure.
                session = null;
            }
            finally
            {
                session?.Dispose();
            }

            logger.RecordingStarted(format.SampleRate, format.BitsPerSample, format.Channels, outputFormat,
                filter?.Name ?? "none", preRollBytes);
            logger.RecordingFile(outputFilePath);

            RecordingStarted?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex) when (ex is not (AudioDeviceException or AudioRecorderException
                                       or InvalidOperationException or NotSupportedException
                                       or OperationCanceledException or ObjectDisposedException))
        {
            logger.StartFailed(ex);
            if (armedForThisRecording)
            {
                DisarmCore();
            }

            throw new AudioRecorderException("Failed to start recording", ex);
        }
        catch when (armedForThisRecording && !_options.KeepArmed)
        {
            DisarmCore();
            throw;
        }
        finally
        {
            _operationLock.Release();
        }
    }

    public async Task StopRecordingAsync(CancellationToken cancellationToken = default)
    {
        await _operationLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var session = DetachSession();
            if (session is null)
            {
                return;
            }

            FinishSession(session);

            if (!_options.KeepArmed)
            {
                DisarmCore();
            }
        }
        finally
        {
            _operationLock.Release();
        }
    }

    public async Task PauseRecordingAsync(CancellationToken cancellationToken = default)
    {
        await _operationLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            lock (_captureLock)
            {
                if (_router is not { IsRecording: true, IsPaused: false })
                {
                    return;
                }

                _router.Pause();
            }

            logger.RecordingPaused();
        }
        finally
        {
            _operationLock.Release();
        }
    }

    public async Task ResumeRecordingAsync(CancellationToken cancellationToken = default)
    {
        await _operationLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            lock (_captureLock)
            {
                if (_router is not { IsPaused: true })
                {
                    return;
                }

                _router.Resume();
                _session?.OnResumed();
            }

            logger.RecordingResumed();
        }
        finally
        {
            _operationLock.Release();
        }
    }

    /// <summary>Opens the current device and starts capturing into the router. Caller holds _operationLock.</summary>
    private void ArmCore()
    {
        var device = _device ?? throw new InvalidOperationException("No microphone selected.");

        WasapiCapture? capture = null;
        SoundInSource? soundIn = null;
        try
        {
            capture = new WasapiCapture(false, AudioClientShareMode.Shared, CaptureLatencyMs) { Device = device };
            capture.Initialize();

            var format = capture.WaveFormat;
            soundIn = new SoundInSource(capture) { FillWithZeros = false };

            int preRollBytes = AlignDown(
                (int)((long)format.BytesPerSecond * _options.PreRollMilliseconds / 1000),
                format.BlockAlign);
            var preRoll = preRollBytes >= format.BlockAlign
                ? new AudioRingBuffer(preRollBytes, format.BlockAlign)
                : null;

            lock (_captureLock)
            {
                _capture = capture;
                _soundIn = soundIn;
                _router = new CaptureRouter(preRoll);
                _readBuffer = new byte[Math.Max(format.BlockAlign, AlignDown(format.BytesPerSecond / 10, format.BlockAlign))];
                _firstData = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                _peakLevel = 0;
                _averageLevel = 0;
            }

            soundIn.DataAvailable += OnDataAvailable;
            capture.Stopped += OnCaptureStopped;
            capture.Start();

            logger.CaptureArmed(format.SampleRate, format.BitsPerSample, format.Channels, format.WaveFormatTag,
                _options.PreRollMilliseconds);
        }
        catch (CoreAudioAPIException ex)
        {
            logger.CoreAudioError(ex.ErrorCode, ex);
            ReleaseAfterFailedArm(capture, soundIn);

            var (errorType, message) = ClassifyCoreAudioException(ex, device.FriendlyName);
            throw new AudioDeviceException(errorType, message, ex);
        }
        catch
        {
            ReleaseAfterFailedArm(capture, soundIn);
            throw;
        }
    }

    private void ReleaseAfterFailedArm(WasapiCapture? capture, SoundInSource? soundIn)
    {
        lock (_captureLock)
        {
            if (ReferenceEquals(_capture, capture))
            {
                _capture = null;
                _soundIn = null;
                _router = null;
                _firstData = null;
            }
        }

        if (soundIn != null)
        {
            soundIn.DataAvailable -= OnDataAvailable;
            soundIn.Dispose();
        }

        if (capture != null)
        {
            capture.Stopped -= OnCaptureStopped;
            capture.Dispose();
        }
    }

    /// <summary>Stops and releases the capture device (finalizing any recording). Caller holds _operationLock.</summary>
    private void DisarmCore()
    {
        WasapiCapture? capture;
        SoundInSource? soundIn;
        RecordingSession? session;

        lock (_captureLock)
        {
            capture = _capture;
            soundIn = _soundIn;
            session = _router?.Detach() as RecordingSession;
            Volatile.Write(ref _session, null);

            _capture = null;
            _soundIn = null;
            _router = null;
            _firstData?.TrySetCanceled();
            _firstData = null;
        }

        if (soundIn != null)
        {
            soundIn.DataAvailable -= OnDataAvailable;
        }

        if (capture != null)
        {
            capture.Stopped -= OnCaptureStopped;
            try
            {
                capture.Stop();
            }
            catch (Exception ex) when (ex is CoreAudioAPIException or InvalidOperationException or ObjectDisposedException)
            {
                logger.CaptureStopFailed(ex);
            }

            capture.Dispose();
        }

        soundIn?.Dispose();

        if (session != null)
        {
            FinishSession(session);
        }

        if (capture != null)
        {
            logger.CaptureDisarmed();
        }
    }

    private async Task WaitForFirstDataAsync(CancellationToken cancellationToken)
    {
        Task? firstData;
        lock (_captureLock)
        {
            firstData = _firstData?.Task;
        }

        if (firstData is null)
        {
            return;
        }

        try
        {
            await firstData.WaitAsync(TimeSpan.FromMilliseconds(FirstDataTimeoutMs), cancellationToken)
                .ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            logger.CaptureReadyTimeout(FirstDataTimeoutMs);
        }
    }

    private RecordingSession? DetachSession()
    {
        lock (_captureLock)
        {
            var session = _router?.Detach() as RecordingSession;
            Volatile.Write(ref _session, null);
            return session;
        }
    }

    private void FinishSession(RecordingSession session)
    {
        var duration = session.Duration;
        var bytes = session.BytesWritten;
        session.Dispose();
        logger.RecordingStopped(duration, bytes);
    }

    /// <summary>Capture thread: drain the device buffer, route it, and report levels.</summary>
    private void OnDataAvailable(object? sender, DataAvailableEventArgs e)
    {
        float[]? samples = null;
        AudioLevelEventArgs? levels = null;
        RecordingProgressEventArgs? progress = null;
        RecordingSession? failedSession = null;
        Exception? writeError = null;

        lock (_captureLock)
        {
            if (_soundIn is null || _router is null || !ReferenceEquals(sender, _soundIn))
            {
                return;
            }

            _firstData?.TrySetResult();

            var format = _soundIn.WaveFormat;
            bool isFloat = IsIeeeFloat(format);

            try
            {
                int read;
                while ((read = _soundIn.Read(_readBuffer, 0, _readBuffer.Length)) > 0)
                {
                    int aligned = read - (read % format.BlockAlign);
                    if (aligned == 0)
                    {
                        continue;
                    }

                    var chunk = _readBuffer.AsSpan(0, aligned);
                    _router.Route(chunk);

                    // With system audio the meters show the mix that goes into the file, not the bare microphone.
                    samples = _session?.TakeMixedSamples()
                              ?? AudioSampleConverter.ToFloatSamples(chunk, format.BitsPerSample, isFloat);
                    UpdateLevels(samples);
                }
            }
            catch (Exception ex) when (ex is not ObjectDisposedException)
            {
                writeError = ex;
                if (_router.IsRecording)
                {
                    // Disk full, encoder failure, ...: keep what was recorded and stop cleanly.
                    failedSession = _router.Detach() as RecordingSession;
                    Volatile.Write(ref _session, null);
                }
            }

            levels = new AudioLevelEventArgs(_peakLevel, _averageLevel);
            if (_session is { } session)
            {
                progress = new RecordingProgressEventArgs(session.Duration, session.BytesWritten, _peakLevel, _averageLevel);
            }
        }

        if (writeError != null)
        {
            if (failedSession != null)
            {
                logger.RecordingWriteFailed(writeError);
                FinishSession(failedSession);
                CaptureFailed?.Invoke(this, new CaptureFailedEventArgs(
                    $"Recording stopped: failed to write the file ({writeError.Message}).", recordingSaved: true));
            }
            else
            {
                logger.CaptureDataProcessingFailed(writeError);
            }
        }

        if (samples is { Length: > 0 })
        {
            AudioDataAvailable?.Invoke(this, new AudioDataEventArgs(samples));
        }

        AudioLevelChanged?.Invoke(this, levels);

        if (progress != null)
        {
            RecordingProgressChanged?.Invoke(this, progress);
        }
    }

    private void UpdateLevels(float[] samples)
    {
        if (samples.Length == 0)
        {
            return;
        }

        float peak = 0f;
        double sumOfSquares = 0;
        foreach (float sample in samples)
        {
            peak = Math.Max(peak, Math.Abs(sample));
            sumOfSquares += sample * sample;
        }

        // The meter bar is an RMS level (what dBFS meters show): a full-scale sine reads −3 dBFS.
        float rms = (float)Math.Sqrt(sumOfSquares / samples.Length);
        _peakLevel = Math.Max(peak, _peakLevel * 0.95f);
        _averageLevel = (_averageLevel * 0.9f) + (rms * 0.1f);
    }

    /// <summary>
    /// The device stopped on its own (unplugged, disabled, exclusive-mode takeover, format change).
    /// Finalize the recording here; release the device on a worker thread, because disposing the
    /// capture from its own thread would deadlock.
    /// </summary>
    private void OnCaptureStopped(object? sender, RecordingStoppedEventArgs e)
    {
        RecordingSession? session;
        lock (_captureLock)
        {
            if (_capture is null || !ReferenceEquals(sender, _capture))
            {
                return;
            }

            session = _router?.Detach() as RecordingSession;
            Volatile.Write(ref _session, null);
        }

        logger.CaptureLost(e.Exception);

        if (session != null)
        {
            FinishSession(session);
        }

        _ = Task.Run(DisarmAfterFailureAsync);

        string message = session != null
            ? "Microphone stopped unexpectedly. The recording has been saved."
            : "Microphone stopped unexpectedly.";
        CaptureFailed?.Invoke(this, new CaptureFailedEventArgs(message, recordingSaved: session != null));
    }

    private async Task DisarmAfterFailureAsync()
    {
        try
        {
            await _operationLock.WaitAsync().ConfigureAwait(false);
            try
            {
                if (!_disposed)
                {
                    DisarmCore();
                }
            }
            finally
            {
                _operationLock.Release();
            }
        }
        catch (ObjectDisposedException)
        {
            // The recorder was disposed (app shutdown) while the failure was being handled.
        }
        catch (Exception ex)
        {
            logger.DisarmAfterFailureFailed(ex);
        }
    }

    private static int AlignDown(int value, int blockAlign) => value - (value % blockAlign);

    private static OutputFormat GetOutputFormatFromPath(string filePath) =>
        Path.GetExtension(filePath).ToUpperInvariant() switch
        {
            ".MP3" => OutputFormat.Mp3,
            ".AAC" or ".M4A" => OutputFormat.Aac,
            _ => OutputFormat.Wav
        };

    /// <summary>True for IEEE-float audio, also when it is described by WAVE_FORMAT_EXTENSIBLE.</summary>
    internal static bool IsIeeeFloat(WaveFormat format) => format.WaveFormatTag switch
    {
        AudioEncoding.IeeeFloat => true,
        AudioEncoding.Extensible => format is not WaveFormatExtensible extensible
                                    || extensible.SubFormat == AudioSubTypes.IeeeFloat,
        _ => false
    };

    private static (AudioDeviceErrorType ErrorType, string Message) ClassifyCoreAudioException(
        CoreAudioAPIException ex, string deviceName) => ex.ErrorCode switch
        {
            unchecked((int)0x88890004) => (
                AudioDeviceErrorType.DeviceDisabled,
                $"Microphone '{deviceName}' was disconnected or disabled."),
            unchecked((int)0x8889000A) or unchecked((int)0x88890017) => (
                AudioDeviceErrorType.DeviceInUse,
                $"Microphone '{deviceName}' is being used by another application."),
            unchecked((int)0x80070005) => (
                AudioDeviceErrorType.AccessDenied,
                $"Access to microphone '{deviceName}' was denied. Check Windows Privacy Settings."),
            _ => (
                AudioDeviceErrorType.InitializationFailed,
                $"Failed to open microphone '{deviceName}'. Error: {ex.Message}")
        };

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        DisarmCore();
        _device?.Dispose();
        _device = null;
        _operationLock.Dispose();
    }
}
