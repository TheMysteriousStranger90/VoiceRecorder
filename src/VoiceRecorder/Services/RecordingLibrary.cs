using System.Text.Json;
using Microsoft.Extensions.Logging;
using VoiceRecorder.Interfaces;
using VoiceRecorder.Logging;
using VoiceRecorder.Models;
using VoiceRecorder.Utils;

namespace VoiceRecorder.Services;

/// <summary>
/// Notes of recordings in a single <c>library.json</c> next to the settings. Loaded lazily, written
/// atomically (temp file + move), serialized through one gate so the page and a rename never race.
/// </summary>
internal sealed class RecordingLibrary(AppPaths paths, ILogger<RecordingLibrary> logger) : IRecordingLibrary, IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,

        // Names and notes stay readable (Cyrillic etc. instead of \uXXXX); the file is local, not HTML.
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private const int SharingViolation = unchecked((int)0x80070020);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private Dictionary<string, RecordingMetadata>? _entries;

    public async Task<IReadOnlyDictionary<string, string>> GetNotesAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var entries = await GetEntriesAsync(cancellationToken).ConfigureAwait(false);
            return entries.ToDictionary(e => e.Key, e => e.Value.Note, StringComparer.OrdinalIgnoreCase);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> SetNoteAsync(string relativePath, string? note, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var entries = await GetEntriesAsync(cancellationToken).ConfigureAwait(false);
            string? trimmed = note?.Trim();

            if (string.IsNullOrEmpty(trimmed))
            {
                if (!entries.Remove(relativePath))
                {
                    return true;
                }
            }
            else
            {
                entries[relativePath] = new RecordingMetadata(trimmed);
            }

            return await SaveAsync(entries, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<RenameResult> RenameAsync(string relativePath, string newBaseName, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);

        if (RecordingNameRules.Validate(newBaseName) is { } error)
        {
            return RenameResult.Failure(error);
        }

        string oldFullPath = Path.Combine(paths.RecordingsDirectory, relativePath);
        string directory = Path.GetDirectoryName(oldFullPath) ?? paths.RecordingsDirectory;
        string newFullPath = Path.Combine(directory, newBaseName + Path.GetExtension(oldFullPath));

        if (string.Equals(oldFullPath, newFullPath, StringComparison.Ordinal))
        {
            return RenameResult.Success(newFullPath);
        }

        // A case-only change is the same file on Windows, so it is not a collision.
        bool caseOnly = string.Equals(oldFullPath, newFullPath, StringComparison.OrdinalIgnoreCase);
        if (!caseOnly && (File.Exists(newFullPath) || Directory.Exists(newFullPath)))
        {
            return RenameResult.Failure($"A file named '{Path.GetFileName(newFullPath)}' already exists.");
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!File.Exists(oldFullPath))
            {
                return RenameResult.Failure("The recording no longer exists.");
            }

            try
            {
                File.Move(oldFullPath, newFullPath, overwrite: false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.RecordingRenameFailed(ex);
                return RenameResult.Failure(ex is IOException { HResult: SharingViolation }
                    ? "The file is in use by another program."
                    : $"Could not rename the file: {ex.Message}");
            }

            logger.RecordingRenamed();
            logger.RecordingRenamePaths(oldFullPath, newFullPath);

            var entries = await GetEntriesAsync(cancellationToken).ConfigureAwait(false);
            if (entries.Remove(relativePath, out var metadata))
            {
                entries[Path.GetRelativePath(paths.RecordingsDirectory, newFullPath)] = metadata;

                // The file is already renamed; a failed save is logged and the note is lost on restart at worst.
                await SaveAsync(entries, cancellationToken).ConfigureAwait(false);
            }

            return RenameResult.Success(newFullPath);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task ForgetAsync(string relativePath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var entries = await GetEntriesAsync(cancellationToken).ConfigureAwait(false);
            if (entries.Remove(relativePath))
            {
                await SaveAsync(entries, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task PruneAsync(CancellationToken cancellationToken = default)
    {
        // An unavailable recordings folder (offline drive) must not wipe every note.
        if (!Directory.Exists(paths.RecordingsDirectory))
        {
            return;
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var entries = await GetEntriesAsync(cancellationToken).ConfigureAwait(false);

            // Checked against the disk, not against a listing, so a file that was merely unreadable keeps its note.
            var stale = entries.Keys
                .Where(key => !File.Exists(Path.Combine(paths.RecordingsDirectory, key)))
                .ToList();

            if (stale.Count == 0)
            {
                return;
            }

            foreach (string key in stale)
            {
                entries.Remove(key);
            }

            if (await SaveAsync(entries, cancellationToken).ConfigureAwait(false))
            {
                logger.NotesPruned(stale.Count);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();

    /// <summary>Caller holds the gate.</summary>
    private async Task<Dictionary<string, RecordingMetadata>> GetEntriesAsync(CancellationToken cancellationToken)
    {
        if (_entries is not null)
        {
            return _entries;
        }

        var entries = new Dictionary<string, RecordingMetadata>(StringComparer.OrdinalIgnoreCase);
        string path = paths.LibraryFilePath;

        try
        {
            if (File.Exists(path))
            {
                string json = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
                var document = JsonSerializer.Deserialize<RecordingLibraryDocument>(json, JsonOptions);

                foreach (var (key, metadata) in document?.Recordings ?? [])
                {
                    if (!string.IsNullOrWhiteSpace(key) && !string.IsNullOrWhiteSpace(metadata?.Note))
                    {
                        entries[key] = metadata;
                    }
                }
            }
        }
        catch (JsonException ex)
        {
            logger.LibraryCorrupted(ex);
            KeepCorruptedCopy(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LibraryLoadFailed(ex);
        }

        logger.LibraryLoaded(entries.Count);
        _entries = entries;
        return entries;
    }

    /// <summary>Caller holds the gate.</summary>
    private async Task<bool> SaveAsync(Dictionary<string, RecordingMetadata> entries, CancellationToken cancellationToken)
    {
        var document = new RecordingLibraryDocument { Recordings = entries };
        string target = paths.LibraryFilePath;
        string tempPath = target + ".tmp";

        try
        {
            Directory.CreateDirectory(paths.SettingsDirectory);
            string json = JsonSerializer.Serialize(document, JsonOptions);

            // Write next to the target and swap, so a crash mid-write never leaves a truncated library.json.
            await File.WriteAllTextAsync(tempPath, json, cancellationToken).ConfigureAwait(false);
            File.Move(tempPath, target, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LibrarySaveFailed(ex);
            TryDelete(tempPath);
            return false;
        }
    }

    private void KeepCorruptedCopy(string path)
    {
        try
        {
            File.Copy(path, path + ".bak", overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LibraryBackupFailed(ex);
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort: a stale .tmp file is overwritten by the next save.
        }
    }
}
