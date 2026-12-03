using System.Runtime.InteropServices;
using CSCore;
using CSCore.CoreAudioAPI;
using CSCore.Streams;
using Microsoft.Extensions.Logging;
using VoiceRecorder.Exceptions;
using VoiceRecorder.Filters.Interfaces;
using VoiceRecorder.Interfaces;
using VoiceRecorder.Logging;
using VoiceRecorder.Models;
using VoiceRecorder.Models.Enums;
using VoiceRecorder.Utils;

namespace VoiceRecorder.Services;

/// <summary>
/// One recording: raw captured bytes are pushed in through <see cref="Write"/>, run through the
/// filter / format / encoder chain and written to the output file. Disposing finalizes the file.
/// </summary>
/// <remarks>Called only from the capture thread (or under the recorder's capture lock).</remarks>
internal sealed class RecordingSession : IAudioSink, IDisposable
{
    private const float MixedSystemGain = 0.8f;

    private readonly WriteableBufferingSource _input;
    private readonly IWaveSource _output;
    private readonly IWriteable _writer;
    private readonly ILogger _logger;
    private readonly byte[] _inputSlice;
    private readonly byte[] _outputBuffer;
    private readonly int _outputBytesPerSecond;
    private readonly WaveFormat _captureFormat;
    private readonly bool _captureIsFloat;
    private readonly SystemAudioMixer? _mixer;
    private readonly SystemAudioCapture? _systemAudio;
    private float[]? _lastMixed;
    private long _bytesWritten;
    private bool _disposed;

    private RecordingSession(
        WriteableBufferingSource input,
        IWaveSource output,
        IWriteable writer,
        WaveFormat captureFormat,
        SystemAudioMixer? mixer,
        SystemAudioCapture? systemAudio,
        ILogger logger)
    {
        _input = input;
        _output = output;
        _writer = writer;
        _captureFormat = captureFormat;
        _captureIsFloat = AudioRecorder.IsIeeeFloat(captureFormat);
        _mixer = mixer;
        _systemAudio = systemAudio;
        _logger = logger;

        var inputFormat = input.WaveFormat;
        _inputSlice = new byte[AlignDown(inputFormat.BytesPerSecond / 4, inputFormat.BlockAlign)];

        var outputFormat = output.WaveFormat;
        _outputBuffer = new byte[Math.Max(AlignDown(outputFormat.BytesPerSecond / 10, outputFormat.BlockAlign), 4096)];
        _outputBytesPerSecond = outputFormat.BytesPerSecond;
    }

    public WaveFormat OutputWaveFormat => _output.WaveFormat;

    public long BytesWritten => Interlocked.Read(ref _bytesWritten);

    public TimeSpan Duration => TimeSpan.FromSeconds((double)BytesWritten / _outputBytesPerSecond);

    /// <summary>
    /// Builds the processing chain and opens the output file. With system audio on (see
    /// <see cref="AudioSettings.SystemAudioMode"/>) the loopback capture starts here and is mixed into
    /// every microphone block, as 32-bit float at the microphone's rate and channel count.
    /// </summary>
    public static RecordingSession Create(
        string outputFilePath,
        WaveFormat captureFormat,
        IAudioFilter? filter,
        AudioSettings? settings,
        OutputFormat outputFormat,
        ILogger logger)
    {
        var mode = settings?.SystemAudioMode ?? SystemAudioMode.Off;
        SystemAudioMixer? mixer = mode == SystemAudioMode.Off
            ? null
            : new SystemAudioMixer(
                captureFormat.SampleRate,
                captureFormat.Channels,
                microphoneGain: mode == SystemAudioMode.SystemOnly ? 0f : 1f,
                systemGain: mode == SystemAudioMode.SystemOnly ? 1f : MixedSystemGain);

        var inputFormat = mixer is null
            ? captureFormat
            : new WaveFormat(captureFormat.SampleRate, 32, captureFormat.Channels, AudioEncoding.IeeeFloat);

        // One second of headroom; Write() feeds it in quarter-second slices and drains after each.
        var input = new WriteableBufferingSource(inputFormat, inputFormat.BytesPerSecond)
        {
            FillWithZeros = false
        };

        SystemAudioCapture? systemAudio = null;
        IWaveSource? output = null;
        try
        {
            if (mixer is not null)
            {
                logger.SystemAudioMode(mode);
                systemAudio = StartSystemAudio(mixer, mode, captureFormat.SampleRate, logger);
            }

            // Noise suppression / AGC / gate are meant for a voice, not for music or a call partner.
            output = BuildProcessingChain(input, filter, settings, outputFormat, applyVoiceProcessing: mixer is null, logger);
            var writer = AudioEncoders.CreateWriter(
                outputFilePath, output.WaveFormat, outputFormat, BitrateFor(outputFormat, settings), logger);
            return new RecordingSession(input, output, writer, captureFormat, mixer, systemAudio, logger);
        }
        catch
        {
            systemAudio?.Dispose();
            output?.Dispose();
            input.Dispose();
            throw;
        }
    }

    /// <summary>Without an output device, "system only" cannot record anything; a mix falls back to the microphone.</summary>
    private static SystemAudioCapture? StartSystemAudio(SystemAudioMixer mixer, SystemAudioMode mode, int sampleRate, ILogger logger)
    {
        try
        {
            return SystemAudioCapture.Start(mixer, sampleRate, logger);
        }
        catch (CoreAudioAPIException ex) when (mode == SystemAudioMode.MixWithMicrophone)
        {
            logger.SystemAudioUnavailable(ex);
            return null;
        }
        catch (CoreAudioAPIException ex)
        {
            throw new AudioRecorderException("System audio is unavailable: there is no output device to record from.", ex);
        }
    }

    /// <summary>After a pause, system audio queued meanwhile is stale; start the mix fresh.</summary>
    public void OnResumed() => _mixer?.Reset();

    private static int BitrateFor(OutputFormat format, AudioSettings? settings) => format switch
    {
        OutputFormat.Mp3 => settings?.Mp3Bitrate ?? AudioFormatRules.DefaultMp3BitrateKbps,
        OutputFormat.Aac => settings?.AacBitrate ?? AudioFormatRules.DefaultAacBitrateKbps,
        _ => 0
    };

    public void Write(ReadOnlySpan<byte> data)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_mixer is null)
        {
            WriteInput(data);
            return;
        }

        float[] samples = AudioSampleConverter.ToFloatSamples(data, _captureFormat.BitsPerSample, _captureIsFloat);
        _mixer.MixInto(samples);
        WriteInput(MemoryMarshal.AsBytes(samples.AsSpan()));
        _lastMixed = samples;
    }

    /// <summary>
    /// The last block as mixed into the file (system audio on), for the level meter and visualizer;
    /// <c>null</c> when nothing was mixed since the previous call. Capture thread only.
    /// </summary>
    public float[]? TakeMixedSamples()
    {
        var samples = _lastMixed;
        _lastMixed = null;
        return samples;
    }

    private void WriteInput(ReadOnlySpan<byte> data)
    {
        while (!data.IsEmpty)
        {
            int count = Math.Min(data.Length, _inputSlice.Length);
            data[..count].CopyTo(_inputSlice);
            _input.Write(_inputSlice, 0, count);
            Drain();
            data = data[count..];
        }
    }

    private void Drain()
    {
        int read;
        while ((read = _output.Read(_outputBuffer, 0, _outputBuffer.Length)) > 0)
        {
            _writer.Write(_outputBuffer, 0, read);
            Interlocked.Add(ref _bytesWritten, read);
        }
    }

    /// <summary>Flushes what is left in the chain and finalizes the file (e.g. the WAV header).</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _systemAudio?.Dispose();

        try
        {
            Drain();
            (_writer as IDisposable)?.Dispose();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ObjectDisposedException
                                       or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            _logger.WriterDisposeFailed(ex);
        }
        finally
        {
            _output.Dispose();
            _input.Dispose();
        }
    }

    private static int AlignDown(int value, int blockAlign) => Math.Max(blockAlign, value - (value % blockAlign));

    private static IWaveSource BuildProcessingChain(
        IWaveSource source,
        IAudioFilter? filter,
        AudioSettings? settings,
        OutputFormat outputFormat,
        bool applyVoiceProcessing,
        ILogger logger)
    {
        IWaveSource processed = applyVoiceProcessing ? ApplyVoiceProcessing(source, settings, logger) : source;

        if (filter != null)
        {
            try
            {
                var filterCompatibleSource = processed
                    .ToSampleSource()
                    .ToWaveSource(16)
                    .ToStereo();

                processed = filter.ApplyFilter(filterCompatibleSource);
                logger.FilterApplied(filter.Name);
            }
            catch (Exception ex)
            {
                logger.FilterApplyFailed(filter.Name, ex);
            }
        }

        if (settings != null && settings.IsValid())
        {
            try
            {
                processed = processed.ChangeSampleRate(settings.SampleRate);
                processed = processed.ToSampleSource().ToWaveSource(settings.BitsPerSample);
                processed = settings.Channels == 1 ? processed.ToMono() : processed.ToStereo();

                logger.SettingsApplied(settings.SampleRate, settings.BitsPerSample, settings.Channels);
            }
            catch (Exception ex)
            {
                logger.SettingsApplyFailed(ex);
                throw new AudioRecorderException($"Cannot apply audio settings: {ex.Message}", ex);
            }
        }

        // Safety net when settings are missing or were written for another format.
        return AudioEncoders.PrepareForEncoder(processed, outputFormat, logger);
    }

    /// <summary>
    /// Voice processing runs first, on the raw microphone signal: noise suppression / AGC through the
    /// Windows Voice Capture DSP, then the noise gate. If the DSP cannot be created the recording
    /// continues without it (logged), like a failing effect filter.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
        Justification = "Each wrapper is owned by the returned source chain and disposed with the session output, like ToSampleSource/ToWaveSource.")]
    private static IWaveSource ApplyVoiceProcessing(IWaveSource source, AudioSettings? settings, ILogger logger)
    {
        if (settings is null)
        {
            return source;
        }

        IWaveSource processed = source;

        if (settings.UsesVoiceCaptureDsp)
        {
            try
            {
                processed = new VoiceCaptureDsp(source, settings.EnableNoiseReduction, settings.AutoGainControl);
                logger.VoiceProcessingApplied(settings.EnableNoiseReduction, settings.AutoGainControl);
            }
            catch (Exception ex)
            {
                logger.VoiceProcessingUnavailable(ex);
            }
        }

        if (settings.EnableNoiseGate)
        {
            processed = new NoiseGateSampleSource(processed.ToSampleSource(), settings.NoiseGateThreshold).ToWaveSource();
            logger.NoiseGateApplied(settings.NoiseGateThreshold);
        }

        return processed;
    }
}
