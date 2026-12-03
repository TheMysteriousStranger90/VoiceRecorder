using Microsoft.Extensions.Logging;

namespace VoiceRecorder.Logging;

/// <summary>Log events of <see cref="Services.RecordingLibrary"/> (event ids 9000-9099).</summary>
internal static partial class LibraryLog
{
    [LoggerMessage(EventId = 9001, Level = LogLevel.Debug, Message = "Recording library loaded: {Count} note(s)")]
    public static partial void LibraryLoaded(this ILogger logger, int count);

    [LoggerMessage(EventId = 9002, Level = LogLevel.Warning,
        Message = "The recording library file is corrupted; a copy was kept as library.json.bak and an empty library is used")]
    public static partial void LibraryCorrupted(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 9003, Level = LogLevel.Warning, Message = "Could not read the recording library")]
    public static partial void LibraryLoadFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 9004, Level = LogLevel.Warning, Message = "Could not save the recording library")]
    public static partial void LibrarySaveFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 9005, Level = LogLevel.Information, Message = "Recording renamed")]
    public static partial void RecordingRenamed(this ILogger logger);

    [LoggerMessage(EventId = 9006, Level = LogLevel.Debug, Message = "Rename {OldPath} -> {NewPath}")]
    public static partial void RecordingRenamePaths(this ILogger logger, string oldPath, string newPath);

    [LoggerMessage(EventId = 9007, Level = LogLevel.Warning, Message = "Failed to rename a recording")]
    public static partial void RecordingRenameFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 9008, Level = LogLevel.Information, Message = "Removed {Count} note(s) of recordings that no longer exist")]
    public static partial void NotesPruned(this ILogger logger, int count);

    [LoggerMessage(EventId = 9009, Level = LogLevel.Warning, Message = "Could not keep a copy of the corrupted recording library")]
    public static partial void LibraryBackupFailed(this ILogger logger, Exception exception);
}
