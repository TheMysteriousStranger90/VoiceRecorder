using System.Collections.Concurrent;
using CSCore;
using CSCore.Codecs.WAV;
using CSCore.MediaFoundation;
using Microsoft.Extensions.Logging;
using VoiceRecorder.Exceptions;
using VoiceRecorder.Logging;
using VoiceRecorder.Models.Enums;
using VoiceRecorder.Utils;

namespace VoiceRecorder.Services;

/// <summary>
/// Output file writers shared by recording and export: WAV, and MP3/AAC through the Media Foundation
/// encoders, whose input limits are in <see cref="AudioFormatRules"/>.
/// </summary>
internal static class AudioEncoders
{
    private static readonly ConcurrentDictionary<OutputFormat, bool> Availability = new();

    /// <summary>
    /// Whether the encoder for <paramref name="format"/> exists on this machine. Windows N/KN editions
    /// without the Media Feature Pack ship no MP3/AAC encoders. The result is cached.
    /// </summary>
    public static bool IsEncoderAvailable(OutputFormat format) => format switch
    {
        OutputFormat.Wav => true,
        OutputFormat.Mp3 or OutputFormat.Aac => Availability.GetOrAdd(format, ProbeEncoder),
        _ => false
    };

    private static bool ProbeEncoder(OutputFormat format)
    {
        try
        {
            return MediaFoundationEncoder.GetEncoderMediaTypes(GetSubType(format)).Length > 0;
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or DllNotFoundException
                                       or TypeInitializationException or MediaFoundationException)
        {
            return false;
        }
    }

    // The Media Foundation AAC encoder outputs MFAudioFormat_AAC (0x1610, CSCore's MPEG_HEAAC),
    // not the ADTS subtype: probing for ADTS always reported "no AAC encoder".
    private static Guid GetSubType(OutputFormat format) =>
        format == OutputFormat.Mp3 ? AudioSubTypes.MpegLayer3 : AudioSubTypes.MPEG_HEAAC;

    /// <summary>
    /// Converts <paramref name="source"/> to what the encoder accepts: 16-bit PCM at the nearest supported
    /// sample rate, mono or stereo. WAV sources are returned unchanged.
    /// </summary>
    public static IWaveSource PrepareForEncoder(IWaveSource source, OutputFormat format, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(source);

        if (!AudioFormatRules.IsCompressed(format))
        {
            return source;
        }

        var current = source.WaveFormat;
        logger.EncoderSourceFormat(format, current.SampleRate, current.Channels, current.BitsPerSample);

        if (AudioFormatRules.IsSupported(format, current.SampleRate, current.BitsPerSample, current.Channels)
            && current.WaveFormatTag == AudioEncoding.Pcm)
        {
            return source;
        }

        try
        {
            if (current.Channels > 2)
            {
                logger.EncoderConversion("channels", current.Channels, 2);
                source = source.ToStereo();
            }

            int targetRate = AudioFormatRules.Nearest(AudioFormatRules.SampleRates(format), current.SampleRate);
            if (targetRate != current.SampleRate)
            {
                logger.EncoderConversion("sample rate", current.SampleRate, targetRate);
                source = source.ChangeSampleRate(targetRate);
            }

            // Both encoders take 16-bit integer PCM only (no float).
            if (current.BitsPerSample != 16 || IsFloat(current))
            {
                logger.EncoderConversion("bit depth", current.BitsPerSample, 16);
                source = source.ToSampleSource().ToWaveSource(16);
            }

            // The MP3 encoder rejects WAVE_FORMAT_EXTENSIBLE input (the capture format's tag survives
            // CSCore conversions), so present the PCM data with a plain header.
            return source.WaveFormat.WaveFormatTag == AudioEncoding.Pcm ? source : new PlainPcmWaveSource(source);
        }
        catch (Exception ex)
        {
            logger.EncoderSourcePreparationFailed(format, ex);
            throw new AudioRecorderException(
                $"Failed to prepare audio for {format} encoding. Your system may not support this format.", ex);
        }
    }

    private static bool IsFloat(WaveFormat format) => format.WaveFormatTag switch
    {
        AudioEncoding.IeeeFloat => true,
        AudioEncoding.Extensible => format is WaveFormatExtensible extensible && extensible.SubFormat == AudioSubTypes.IeeeFloat,
        _ => false
    };

    /// <summary>Opens the output file. <paramref name="bitrateKbps"/> is used by MP3/AAC only.</summary>
    public static IWriteable CreateWriter(
        string filePath, WaveFormat format, OutputFormat outputFormat, int bitrateKbps, ILogger logger)
    {
        try
        {
            return outputFormat switch
            {
                OutputFormat.Mp3 or OutputFormat.Aac =>
                    CreateCompressedEncoder(filePath, format, outputFormat, bitrateKbps, logger),
                _ => new WaveWriter(filePath, format)
            };
        }
        catch (Exception ex) when (ex is not (NotSupportedException or AudioRecorderException))
        {
            throw new AudioRecorderException("Failed to create the output file.", ex);
        }
    }

    private static MediaFoundationEncoder CreateCompressedEncoder(
        string filePath, WaveFormat format, OutputFormat outputFormat, int bitrateKbps, ILogger logger)
    {
        string encoderName = outputFormat == OutputFormat.Mp3 ? "MP3" : "AAC";

        if (!IsEncoderAvailable(outputFormat))
        {
            throw new NotSupportedException(
                $"{encoderName} encoding is not available on this system. " +
                "Install the Windows Media Feature Pack or record in WAV.");
        }

        if (!AudioFormatRules.IsSupported(outputFormat, format.SampleRate, format.BitsPerSample, format.Channels))
        {
            throw new NotSupportedException(
                $"{encoderName} needs 16-bit audio at {string.Join(" / ", AudioFormatRules.SampleRates(outputFormat))} Hz " +
                $"(got {format.SampleRate} Hz, {format.BitsPerSample} bit, {format.Channels} ch).");
        }

        if (!AudioFormatRules.IsBitrateSupported(outputFormat, bitrateKbps, format.Channels))
        {
            throw new NotSupportedException(
                $"{encoderName} {(format.Channels == 1 ? "mono" : "stereo")} supports " +
                $"{string.Join(", ", AudioFormatRules.BitratesKbps(outputFormat, format.Channels))} kbps (got {bitrateKbps}).");
        }

        try
        {
            int bitsPerSecond = bitrateKbps * 1000;
            var encoder = outputFormat == OutputFormat.Mp3
                ? MediaFoundationEncoder.CreateMP3Encoder(format, filePath, bitsPerSecond)
                : MediaFoundationEncoder.CreateAACEncoder(format, filePath, bitsPerSecond);

            logger.EncoderCreated(encoderName, format.SampleRate, format.Channels, format.BitsPerSample, bitrateKbps);
            return encoder;
        }
        catch (Exception ex)
        {
            logger.EncoderCreationFailed(encoderName, ex);
            throw new NotSupportedException(
                $"Failed to create the {encoderName} encoder: {ex.Message}", ex);
        }
    }
}
