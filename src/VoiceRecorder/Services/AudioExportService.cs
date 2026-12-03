using CSCore;
using CSCore.Codecs;
using Microsoft.Extensions.Logging;
using VoiceRecorder.Interfaces;
using VoiceRecorder.Logging;
using VoiceRecorder.Models;
using VoiceRecorder.Utils;

namespace VoiceRecorder.Services;

/// <summary>
/// Decodes a recording with the CSCore codec factory and re-encodes it through <see cref="AudioEncoders"/>,
/// the same writers the recorder uses, so the Media Foundation limits are applied identically.
/// </summary>
internal sealed class AudioExportService(ILogger<AudioExportService> logger) : IAudioExportService
{
    public Task<AudioSourceInfo> GetSourceInfoAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        return Task.Run(() =>
        {
            using var source = CodecFactory.Instance.GetCodec(path);
            var format = source.WaveFormat;
            return new AudioSourceInfo(format.SampleRate, format.Channels, source.CanSeek ? source.GetLength() : TimeSpan.Zero);
        }, cancellationToken);
    }

    public Task<ExportResult> ExportAsync(
        ExportRequest request, IProgress<double>? progress, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.Equals(Path.GetFullPath(request.SourcePath), Path.GetFullPath(request.TargetPath),
                StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("The export target must differ from the source file.", nameof(request));
        }

        if (!AudioEncoders.IsEncoderAvailable(request.Format))
        {
            throw new NotSupportedException($"{request.Format} encoding is not available on this system.");
        }

        return Task.Run(() => Export(request, progress, cancellationToken), cancellationToken);
    }

    private ExportResult Export(ExportRequest request, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        logger.ExportStarted(request.Format, request.BitrateKbps);
        logger.ExportPaths(request.SourcePath, request.TargetPath);

        IWaveSource? chain = null;
        IWriteable? writer = null;
        bool completed = false;

        try
        {
            var source = CodecFactory.Instance.GetCodec(request.SourcePath);
            long sourceLength = source.CanSeek ? source.Length : 0;

            chain = AudioEncoders.PrepareForEncoder(source, request.Format, logger);
            var format = chain.WaveFormat;

            int bitrate = AudioFormatRules.IsCompressed(request.Format)
                ? AudioFormatRules.Nearest(AudioFormatRules.BitratesKbps(request.Format, format.Channels), request.BitrateKbps)
                : 0;

            writer = AudioEncoders.CreateWriter(request.TargetPath, format, request.Format, bitrate, logger);

            var buffer = new byte[Math.Max(format.BlockAlign, format.BytesPerSecond / 4 / format.BlockAlign * format.BlockAlign)];
            long written = 0;
            int read;
            while ((read = chain.Read(buffer, 0, buffer.Length)) > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();

                writer.Write(buffer, 0, read);
                written += read;

                if (sourceLength > 0)
                {
                    progress?.Report(Math.Clamp((double)source.Position / sourceLength, 0, 1));
                }
            }

            // Finalize (WAV header / MP4 index) before reporting success.
            (writer as IDisposable)?.Dispose();
            writer = null;
            completed = true;
            progress?.Report(1);

            var result = new ExportResult(format.SampleRate, format.Channels, bitrate,
                TimeSpan.FromSeconds((double)written / format.BytesPerSecond));
            logger.ExportCompleted(result.SampleRate, result.Channels, result.BitrateKbps, result.Duration);
            return result;
        }
        catch (OperationCanceledException)
        {
            logger.ExportCancelled();
            throw;
        }
        catch (Exception ex)
        {
            logger.ExportFailed(ex);
            throw;
        }
        finally
        {
            (writer as IDisposable)?.Dispose();
            chain?.Dispose();

            if (!completed)
            {
                TryDeleteIncomplete(request.TargetPath);
            }
        }
    }

    private void TryDeleteIncomplete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.IncompleteFileNotDeleted(ex);
        }
    }
}
