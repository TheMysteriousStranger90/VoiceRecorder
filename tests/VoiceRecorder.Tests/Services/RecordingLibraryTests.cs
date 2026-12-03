using Microsoft.Extensions.Logging.Abstractions;
using VoiceRecorder.Models;
using VoiceRecorder.Services;

namespace VoiceRecorder.Tests.Services;

public sealed class RecordingLibraryTests : IDisposable
{
    private const string RelativePath = @"Mic\take.wav";

    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("VoiceRecorderTests_");
    private readonly AppPaths _paths;
    private readonly RecordingLibrary _library;

    public RecordingLibraryTests()
    {
        _paths = new AppPaths(
            RecordingsDirectory: Path.Combine(_root.FullName, "Recordings"),
            SettingsDirectory: Path.Combine(_root.FullName, "AppData"));
        _library = CreateLibrary();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SetNoteAsync_ThenNewInstance_ReadsTheNoteFromDisk()
    {
        // Arrange
        CreateRecording(RelativePath);

        // Act
        bool saved = await _library.SetNoteAsync(RelativePath, "  Call with the bank  ", Ct);
        using var reloaded = CreateLibrary();
        var notes = await reloaded.GetNotesAsync(Ct);

        // Assert
        Assert.True(saved);
        Assert.Equal("Call with the bank", notes[RelativePath]);
        Assert.Equal("Call with the bank", notes[RelativePath.ToUpperInvariant()]);
    }

    [Fact]
    public async Task SetNoteAsync_WithCyrillicText_StoresItReadablyInTheFile()
    {
        // Arrange
        const string relativePath = @"Микрофон\запись.wav";

        // Act
        await _library.SetNoteAsync(relativePath, "Звонок клиенту", Ct);

        // Assert
        string json = await File.ReadAllTextAsync(_paths.LibraryFilePath, Ct);
        Assert.Contains("Звонок клиенту", json, StringComparison.Ordinal);
        Assert.Contains("запись.wav", json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SetNoteAsync_WithBlankNote_RemovesTheNote()
    {
        // Arrange
        await _library.SetNoteAsync(RelativePath, "temporary", Ct);

        // Act
        await _library.SetNoteAsync(RelativePath, "   ", Ct);
        using var reloaded = CreateLibrary();

        // Assert
        Assert.Empty(await reloaded.GetNotesAsync(Ct));
    }

    [Fact]
    public async Task RenameAsync_MovesTheFileAndItsNote()
    {
        // Arrange
        string oldPath = CreateRecording(RelativePath);
        await _library.SetNoteAsync(RelativePath, "keep me", Ct);

        // Act
        var result = await _library.RenameAsync(RelativePath, "Interview", Ct);

        // Assert
        string expectedPath = Path.Combine(_paths.RecordingsDirectory, "Mic", "Interview.wav");
        Assert.True(result.Succeeded);
        Assert.Equal(expectedPath, result.NewFullPath);
        Assert.False(File.Exists(oldPath));
        Assert.True(File.Exists(expectedPath));

        using var reloaded = CreateLibrary();
        var notes = await reloaded.GetNotesAsync(Ct);
        Assert.Equal("keep me", notes[@"Mic\Interview.wav"]);
        Assert.False(notes.ContainsKey(RelativePath));
    }

    [Fact]
    public async Task RenameAsync_WhenTargetExists_FailsAndKeepsBothFiles()
    {
        // Arrange
        string source = CreateRecording(RelativePath);
        string existing = CreateRecording(@"Mic\taken.wav");

        // Act
        var result = await _library.RenameAsync(RelativePath, "taken", Ct);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Contains("already exists", result.Error, StringComparison.Ordinal);
        Assert.True(File.Exists(source));
        Assert.Equal([1, 2, 3], await File.ReadAllBytesAsync(existing, Ct));
    }

    [Fact]
    public async Task RenameAsync_WithInvalidName_FailsWithoutTouchingTheFile()
    {
        // Arrange
        string source = CreateRecording(RelativePath);

        // Act
        var result = await _library.RenameAsync(RelativePath, "bad:name", Ct);

        // Assert
        Assert.False(result.Succeeded);
        Assert.True(File.Exists(source));
    }

    [Fact]
    public async Task RenameAsync_WithCaseOnlyChange_RenamesTheFile()
    {
        // Arrange
        CreateRecording(RelativePath);

        // Act
        var result = await _library.RenameAsync(RelativePath, "TAKE", Ct);

        // Assert
        Assert.True(result.Succeeded);
        Assert.Equal("TAKE.wav", new DirectoryInfo(Path.Combine(_paths.RecordingsDirectory, "Mic")).GetFiles().Single().Name);
    }

    [Fact]
    public async Task RenameAsync_WhenFileIsMissing_Fails()
    {
        // Act
        var result = await _library.RenameAsync(RelativePath, "Other", Ct);

        // Assert
        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task GetNotesAsync_WithCorruptedFile_KeepsABackupAndStartsEmpty()
    {
        // Arrange
        Directory.CreateDirectory(_paths.SettingsDirectory);
        await File.WriteAllTextAsync(_paths.LibraryFilePath, "{ not json", Ct);

        // Act
        var notes = await _library.GetNotesAsync(Ct);

        // Assert
        Assert.Empty(notes);
        Assert.Equal("{ not json", await File.ReadAllTextAsync(_paths.LibraryFilePath + ".bak", Ct));
    }

    [Fact]
    public async Task PruneAsync_RemovesNotesOfMissingFilesOnly()
    {
        // Arrange
        CreateRecording(RelativePath);
        await _library.SetNoteAsync(RelativePath, "exists", Ct);
        await _library.SetNoteAsync(@"Mic\gone.wav", "deleted outside the app", Ct);

        // Act
        await _library.PruneAsync(Ct);
        using var reloaded = CreateLibrary();
        var notes = await reloaded.GetNotesAsync(Ct);

        // Assert
        Assert.Equal([RelativePath], notes.Keys);
    }

    [Fact]
    public async Task PruneAsync_WhenRecordingsFolderIsMissing_KeepsEveryNote()
    {
        // Arrange
        await _library.SetNoteAsync(RelativePath, "drive offline", Ct);

        // Act
        await _library.PruneAsync(Ct);

        // Assert
        Assert.Single(await _library.GetNotesAsync(Ct));
    }

    [Fact]
    public async Task ForgetAsync_RemovesTheNote()
    {
        // Arrange
        await _library.SetNoteAsync(RelativePath, "bye", Ct);

        // Act
        await _library.ForgetAsync(RelativePath, Ct);

        // Assert
        Assert.Empty(await _library.GetNotesAsync(Ct));
    }

    private RecordingLibrary CreateLibrary() => new(_paths, NullLogger<RecordingLibrary>.Instance);

    private string CreateRecording(string relativePath)
    {
        string path = Path.Combine(_paths.RecordingsDirectory, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, [1, 2, 3]);
        return path;
    }

    public void Dispose()
    {
        _library.Dispose();
        _root.Delete(recursive: true);
    }
}
