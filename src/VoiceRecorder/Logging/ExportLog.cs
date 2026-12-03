using Microsoft.Extensions.Logging;
using VoiceRecorder.Models.Enums;

namespace VoiceRecorder.Logging;

/// <summary>Log events of <see cref="Services.AudioExportService"/> (event ids 8000-8099).</summary>
internal static partial class ExportLog
{
    [LoggerMessage(EventId = 8001, Level = LogLevel.Information, Message = "Export started: {Format}, requested {BitrateKbps} kbps")]
    public static partial void ExportStarted(this ILogger logger, OutputFormat format, int bitrateKbps);

    [LoggerMessage(EventId = 8002, Level = LogLevel.Debug, Message = "Export {SourcePath} -> {TargetPath}")]
    public static partial void ExportPaths(this ILogger logger, string sourcePath, string targetPath);

    [LoggerMessage(EventId = 8003, Level = LogLevel.Information,
        Message = "Export completed: {SampleRate} Hz, {Channels} ch, {BitrateKbps} kbps, duration {Duration}")]
    public static partial void ExportCompleted(this ILogger logger, int sampleRate, int channels, int bitrateKbps, TimeSpan duration);

    [LoggerMessage(EventId = 8004, Level = LogLevel.Information, Message = "Export cancelled")]
    public static partial void ExportCancelled(this ILogger logger);

    [LoggerMessage(EventId = 8005, Level = LogLevel.Error, Message = "Export failed")]
    public static partial void ExportFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 8006, Level = LogLevel.Warning, Message = "Could not delete the incomplete export file")]
    public static partial void IncompleteFileNotDeleted(this ILogger logger, Exception exception);
}
