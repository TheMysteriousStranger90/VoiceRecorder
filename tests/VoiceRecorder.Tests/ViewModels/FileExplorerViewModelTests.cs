using System.Reactive.Linq;
using CSCore;
using CSCore.Codecs.WAV;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using VoiceRecorder.Interfaces;
using VoiceRecorder.Models;
using VoiceRecorder.Models.Enums;
using VoiceRecorder.Models.Events;
using VoiceRecorder.Services;
using VoiceRecorder.ViewModels;

namespace VoiceRecorder.Tests.ViewModels;

/// <summary>
/// Real recording library on a temp folder; only the audio player and the save dialog
/// (hardware and native UI boundaries) are replaced.
/// </summary>
public sealed class FileExplorerViewModelTests : IDisposable
{
    private static readonly DateTime Today = new(2026, 12, 3, 12, 0, 0, DateTimeKind.Local);

    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("VoiceRecorderTests_");
    private readonly AppPaths _paths;
    private readonly RecordingLibrary _library;
    private readonly FakeTimeProvider _time = new();
    private readonly SilentPlayer _player = new();
    private readonly FileExplorerViewModel _viewModel;

    public FileExplorerViewModelTests()
    {
        _paths = new AppPaths(
            RecordingsDirectory: Path.Combine(_root.FullName, "Recordings"),
            SettingsDirectory: Path.Combine(_root.FullName, "AppData"));
        _library = new RecordingLibrary(_paths, NullLogger<RecordingLibrary>.Instance);
        _time.SetLocalTimeZone(TimeZoneInfo.Local);
        _time.SetUtcNow(new DateTimeOffset(Today));

        _viewModel = new FileExplorerViewModel(
            _player,
            new AudioExportService(NullLogger<AudioExportService>.Instance),
            new NoDialog(),
            _library,
            _time,
            _paths,
            NullLogger<FileExplorerViewModel>.Instance);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task RefreshFilesCommand_LoadsNotesAndDeviceList()
    {
        // Arrange
        CreateRecording(@"Headset\call.wav", Today);
        CreateRecording(@"Webcam\demo.wav", Today);
        await _library.SetNoteAsync(@"Headset\call.wav", "First line\nsecond line", Ct);

        // Act
        await _viewModel.RefreshFilesCommand.Execute();

        // Assert
        Assert.Equal(2, _viewModel.Files.Count);
        Assert.Equal([FileExplorerViewModel.AllDevices, "Headset", "Webcam"], _viewModel.AvailableDevices);
        var call = _viewModel.Files.Single(f => f.Name == "call.wav");
        Assert.Equal("First line …", call.NotePreview);
        Assert.Empty(_viewModel.FilterSummary);
    }

    [Fact]
    public async Task SelectedDevice_ShowsOnlyThatDeviceAndReportsCount()
    {
        // Arrange
        CreateRecording(@"Headset\call.wav", Today);
        CreateRecording(@"Webcam\demo.wav", Today);
        await _viewModel.RefreshFilesCommand.Execute();

        // Act
        _viewModel.SelectedDevice = "Webcam";

        // Assert
        Assert.Equal("demo.wav", Assert.Single(_viewModel.Files).Name);
        Assert.Equal("Showing 1 of 2", _viewModel.FilterSummary);
    }

    [Fact]
    public async Task SelectedDateRange_Today_HidesOlderRecordings()
    {
        // Arrange
        CreateRecording(@"Mic\today.wav", Today.AddHours(-1));
        CreateRecording(@"Mic\yesterday.wav", Today.AddDays(-1));
        await _viewModel.RefreshFilesCommand.Execute();

        // Act
        _viewModel.SelectedDateRange = DateRangeOption.All.Single(o => o.Preset == DateRangePreset.Today);

        // Assert
        Assert.Equal("today.wav", Assert.Single(_viewModel.Files).Name);
    }

    [Fact]
    public async Task ClearFiltersCommand_ShowsEveryRecordingAgain()
    {
        // Arrange
        CreateRecording(@"Headset\call.wav", Today);
        CreateRecording(@"Webcam\demo.wav", Today.AddDays(-10));
        await _viewModel.RefreshFilesCommand.Execute();
        _viewModel.SelectedDevice = "Webcam";
        _viewModel.SelectedDateRange = DateRangeOption.All.Single(o => o.Preset == DateRangePreset.Today);

        // Act
        await _viewModel.ClearFiltersCommand.Execute();

        // Assert
        Assert.Equal(2, _viewModel.Files.Count);
        Assert.Equal(FileExplorerViewModel.AllDevices, _viewModel.SelectedDevice);
        Assert.Empty(_viewModel.FilterSummary);
    }

    [Fact]
    public async Task CommitRenameCommand_RenamesTheFileAndKeepsItsNote()
    {
        // Arrange
        CreateRecording(@"Mic\take.wav", Today);
        await _library.SetNoteAsync(@"Mic\take.wav", "budget", Ct);
        await _viewModel.RefreshFilesCommand.Execute();
        var item = Assert.Single(_viewModel.Files);
        await _viewModel.BeginRenameCommand.Execute(item);

        // Act
        item.EditName = "  Budget review ";
        await _viewModel.CommitRenameCommand.Execute(item);

        // Assert
        Assert.False(item.IsEditing);
        Assert.Equal("Budget review.wav", item.Name);
        Assert.Equal(@"Mic\Budget review.wav", item.RelativePath);
        Assert.True(File.Exists(item.FullPath));
        Assert.Equal("budget", (await _library.GetNotesAsync(Ct))[item.RelativePath]);
    }

    [Fact]
    public async Task CommitRenameCommand_WithInvalidName_KeepsEditingAndShowsError()
    {
        // Arrange
        string path = CreateRecording(@"Mic\take.wav", Today);
        await _viewModel.RefreshFilesCommand.Execute();
        var item = Assert.Single(_viewModel.Files);
        await _viewModel.BeginRenameCommand.Execute(item);

        // Act
        item.EditName = "what?";
        await _viewModel.CommitRenameCommand.Execute(item);

        // Assert
        Assert.True(item.IsEditing);
        Assert.NotNull(item.RenameError);
        Assert.True(File.Exists(path));
    }

    [Fact]
    public async Task SaveNoteCommand_StoresTheNoteAndClearsTheDirtyFlag()
    {
        // Arrange
        CreateRecording(@"Mic\take.wav", Today);
        await _viewModel.RefreshFilesCommand.Execute();
        _viewModel.SelectedFile = _viewModel.Files[0];

        // Act
        _viewModel.NoteDraft = "Follow up on Friday";
        bool dirtyBeforeSave = _viewModel.IsNoteDirty;
        await _viewModel.SaveNoteCommand.Execute();

        // Assert
        Assert.True(dirtyBeforeSave);
        Assert.False(_viewModel.IsNoteDirty);
        Assert.Equal("Follow up on Friday", _viewModel.Files[0].Note);
        Assert.Equal("Follow up on Friday", (await _library.GetNotesAsync(Ct))[@"Mic\take.wav"]);
    }

    [Fact]
    public async Task DeleteFileCommand_RemovesTheFileAndForgetsItsNote()
    {
        // Arrange
        CreateRecording(@"Mic\take.wav", Today);
        await _library.SetNoteAsync(@"Mic\take.wav", "to be deleted", Ct);
        await _viewModel.RefreshFilesCommand.Execute();

        // Act
        await _viewModel.DeleteFileCommand.Execute(_viewModel.Files[0]);

        // Assert
        Assert.Empty(_viewModel.Files);
        Assert.Empty(await _library.GetNotesAsync(Ct));
    }

    private string CreateRecording(string relativePath, DateTime created)
    {
        string path = Path.Combine(_paths.RecordingsDirectory, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        var format = new WaveFormat(8000, 16, 1);
        using (var writer = new WaveWriter(path, format))
        {
            var silence = new byte[format.BytesPerSecond / 10];
            writer.Write(silence, 0, silence.Length);
        }

        File.SetCreationTime(path, created);
        return path;
    }

    public void Dispose()
    {
        _viewModel.Dispose();
        _player.Dispose();
        _library.Dispose();
        _root.Delete(recursive: true);
    }

    private sealed class SilentPlayer : IAudioPlayer
    {
        public float Volume { get; set; } = 1;
        public PlaybackState CurrentPlaybackState => PlaybackState.Stopped;
        public TimeSpan Position => TimeSpan.Zero;
        public TimeSpan Duration => TimeSpan.Zero;

        public event EventHandler<PlaybackStatusEventArgs>? PlaybackStatusChanged
        {
            add { }
            remove { }
        }

        public event EventHandler<PlaybackProgressEventArgs>? PlaybackProgressChanged
        {
            add { }
            remove { }
        }

        public Task PlayFileAsync(string filePath, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task PausePlaybackAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task ResumePlaybackAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task StopFileAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task SeekAsync(TimeSpan position, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public void Dispose()
        {
        }
    }

    private sealed class NoDialog : IFileDialogService
    {
        public Task<string?> PickSaveFileAsync(string suggestedFileName, string? startDirectory, OutputFormat format) =>
            Task.FromResult<string?>(null);
    }
}
