namespace VoiceRecorder.Models;

/// <summary>Outcome of renaming a recording: the new path, or a user-facing reason why it was not renamed.</summary>
internal sealed record RenameResult(string? NewFullPath, string? Error)
{
    public bool Succeeded => Error is null;

    public static RenameResult Success(string newFullPath) => new(newFullPath, null);

    public static RenameResult Failure(string error) => new(null, error);
}
