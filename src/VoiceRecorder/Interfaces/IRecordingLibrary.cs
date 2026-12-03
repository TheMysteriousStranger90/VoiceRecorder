using VoiceRecorder.Models;

namespace VoiceRecorder.Interfaces;

/// <summary>
/// Per-recording data kept outside the audio files (notes), keyed by the path below
/// <see cref="AppPaths.RecordingsDirectory"/>, plus renaming that keeps that data attached.
/// </summary>
internal interface IRecordingLibrary
{
    /// <summary>Notes of all recordings, keyed by relative path (case-insensitive).</summary>
    Task<IReadOnlyDictionary<string, string>> GetNotesAsync(CancellationToken cancellationToken = default);

    /// <summary>Stores a note; an empty or blank note removes it. Returns <c>false</c> when it could not be saved.</summary>
    Task<bool> SetNoteAsync(string relativePath, string? note, CancellationToken cancellationToken = default);

    /// <summary>
    /// Renames the recording file in place (the extension is kept) and moves its note to the new name.
    /// Never overwrites another file.
    /// </summary>
    Task<RenameResult> RenameAsync(string relativePath, string newBaseName, CancellationToken cancellationToken = default);

    /// <summary>Drops the data of a deleted recording.</summary>
    Task ForgetAsync(string relativePath, CancellationToken cancellationToken = default);

    /// <summary>Drops the data of recordings whose file no longer exists (deleted or moved outside the app).</summary>
    Task PruneAsync(CancellationToken cancellationToken = default);
}
