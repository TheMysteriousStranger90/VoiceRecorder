using CSCore;
using CSCore.Codecs.WAV;
using CSCore.MediaFoundation;
using CSCore.Streams;
using Microsoft.Extensions.Logging;
using VoiceRecorder.Exceptions;
using VoiceRecorder.Filters.Interfaces;
using VoiceRecorder.Interfaces;
using VoiceRecorder.Logging;
using VoiceRecorder.Models;
using VoiceRecorder.Models.Enums;

namespace VoiceRecorder.Services;

/// <summary>
/// One recording: raw captured bytes are pushed in through <see cref="Write"/>, run through the
/// filter / format / encoder chain and written to the output file. Disposing finalizes the file.
/// </summary>
/// <remarks>Called only from the capture thread (or under the recorder's capture lock).</remarks>
internal sealed class RecordingSession : IAudioSink, IDisposable
{
    private const int CompressedBitrate = 192_000;

    private readonly WriteableBufferingSource _input;
    private readonly IWaveSource _output;
    private readonly IWriteable _writer;
    private readonly ILogger _logger;
    private readonly byte[] _inputSlice;
    private readonly byte[] _outputBuffer;
    private readonly int _outputBytesPerSecond;
    private long _bytesWritten;
    private bool _disposed;

    private RecordingSession(
        WriteableBufferingSource input,
        IWaveSource output,
        IWriteable writer,
        ILogger logger)
    {
        _input = input;
        _output = output;
        _writer = writer;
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

    /// <summary>Builds the processing chain and opens the output file.</summary>
    public static RecordingSession Create(
        string outputFilePath,
        WaveFormat captureFormat,
        IAudioFilter? filter,
        AudioSettings? settings,
        OutputFormat outputFormat,
        ILogger logger)
    {
        // One second of headroom; Write() feeds it in quarter-second slices and drains after each.
        var input = new WriteableBufferingSource(captureFormat, captureFormat.BytesPerSecond)
        {
            FillWithZeros = false
        };

        IWaveSource? output = null;
        try
        {
            output = BuildProcessingChain(input, filter, settings, outputFormat, logger);
            var writer = CreateWriter(outputFilePath, output.WaveFormat, outputFormat, logger);
            return new RecordingSession(input, output, writer, logger);
        }
        catch
        {
            output?.Dispose();
            input.Dispose();
            throw;
        }
    }

    public void Write(ReadOnlySpan<byte> data)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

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
        ILogger logger)
    {
        IWaveSource processed = source;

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
                processed = source;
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

        if (outputFormat is OutputFormat.Mp3 or OutputFormat.Aac)
        {
            processed = PrepareSourceForCompressedEncoder(processed, outputFormat, logger);
        }

        return processed;
    }

    private static IWriteable CreateWriter(string filePath, WaveFormat format, OutputFormat outputFormat, ILogger logger)
    {
        try
        {
            return outputFormat switch
            {
                OutputFormat.Mp3 or OutputFormat.Aac => CreateCompressedEncoder(filePath, format, outputFormat, logger),
                _ => new WaveWriter(filePath, format)
            };
        }
        catch (Exception ex) when (ex is not NotSupportedException)
        {
            throw new AudioRecorderException("Failed to create the output file.", ex);
        }
    }

    private static MediaFoundationEncoder CreateCompressedEncoder(
        string filePath, WaveFormat format, OutputFormat outputFormat, ILogger logger)
    {
        var (audioSubType, encoderName) = outputFormat == OutputFormat.Mp3
            ? (AudioSubTypes.MpegLayer3, "MP3")
            : (AudioSubTypes.MPEG_ADTS_AAC, "AAC");

        try
        {
            var supportedFormats = MediaFoundationEncoder.GetEncoderMediaTypes(audioSubType);

            if (supportedFormats.Length == 0)
            {
                throw new NotSupportedException(
                    $"{encoderName} encoding is not supported on this system. " +
                    "Please install Windows Media Feature Pack or use WAV format.");
            }

            if (!supportedFormats.Any(f => f.SampleRate == format.SampleRate && f.Channels == format.Channels))
            {
                var supportedList = string.Join(", ",
                    supportedFormats.Select(f => $"{f.SampleRate}Hz/{f.Channels}ch").Distinct());

                throw new NotSupportedException(
                    $"{encoderName} encoder does not support {format.SampleRate}Hz with {format.Channels} channels. " +
                    $"Supported combinations: {supportedList}.");
            }

            var encoder = outputFormat == OutputFormat.Mp3
                ? MediaFoundationEncoder.CreateMP3Encoder(format, filePath, CompressedBitrate)
                : MediaFoundationEncoder.CreateAACEncoder(format, filePath, CompressedBitrate);

            logger.EncoderCreated(encoderName, format.SampleRate, format.Channels, format.BitsPerSample);
            return encoder;
        }
        catch (NotSupportedException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.EncoderCreationFailed(encoderName, ex);
            throw new NotSupportedException(
                $"Failed to create {encoderName} encoder. Your system may not support {encoderName} encoding. " +
                "Please use WAV format instead.", ex);
        }
    }

    private static IWaveSource PrepareSourceForCompressedEncoder(IWaveSource source, OutputFormat outputFormat, ILogger logger)
    {
        var audioSubType = outputFormat == OutputFormat.Mp3 ? AudioSubTypes.MpegLayer3 : AudioSubTypes.MPEG_ADTS_AAC;
        var encoderName = outputFormat.ToString();

        try
        {
            var supportedFormats = MediaFoundationEncoder.GetEncoderMediaTypes(audioSubType);

            if (supportedFormats.Length == 0)
            {
                throw new NotSupportedException($"{encoderName} encoding is not supported on this system.");
            }

            var currentFormat = source.WaveFormat;
            logger.EncoderSourceFormat(encoderName, currentFormat.SampleRate, currentFormat.Channels, currentFormat.BitsPerSample);

            bool isFormatSupported = supportedFormats.Any(f =>
                f.SampleRate == currentFormat.SampleRate && f.Channels == currentFormat.Channels);

            if (isFormatSupported && currentFormat.BitsPerSample == 16)
            {
                return source;
            }

            var targetFormat = supportedFormats
                .Where(f => f.Channels == currentFormat.Channels)
                .OrderBy(f => Math.Abs(f.SampleRate - currentFormat.SampleRate))
                .FirstOrDefault();

            if (targetFormat == null)
            {
                targetFormat = supportedFormats
                    .OrderBy(f => Math.Abs(f.SampleRate - currentFormat.SampleRate))
                    .First();

                logger.EncoderConversion("channels", currentFormat.Channels, targetFormat.Channels);
                source = targetFormat.Channels == 1 ? source.ToMono() : source.ToStereo();
            }

            if (currentFormat.SampleRate != targetFormat.SampleRate)
            {
                logger.EncoderConversion("sample rate", currentFormat.SampleRate, targetFormat.SampleRate);
                source = source.ChangeSampleRate(targetFormat.SampleRate);
            }

            if (currentFormat.BitsPerSample != 16)
            {
                logger.EncoderConversion("bit depth", currentFormat.BitsPerSample, 16);
                source = source.ToSampleSource().ToWaveSource(16);
            }

            return source;
        }
        catch (Exception ex)
        {
            logger.EncoderSourcePreparationFailed(encoderName, ex);
            throw new AudioRecorderException(
                $"Failed to prepare audio format for {outputFormat} encoding. Your system may not support this format.", ex);
        }
    }
}
