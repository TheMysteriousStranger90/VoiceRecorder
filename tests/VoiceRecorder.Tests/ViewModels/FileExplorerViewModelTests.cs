using System.Reactive.Linq;
using CSCore;
using CSCore.Codecs.WAV;
using CSCore.CoreAudioAPI;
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
/// Real recording library and settings on a temp folder; only the audio player, the device list and
/// the save dialog (hardware and native UI boundaries) are replaced.
/// </summary>
public sealed class FileExplorerViewModelTests : IDisposable
{
    private static readonly DateTime Today = new(2026, 12, 3, 12, 0, 0, DateTimeKind.Local);

    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("VoiceRecorderTests_");
    private readonly AppPaths _paths;
    private readonly RecordingLibrary _library;
    private readonly SettingsService _settings;
    private readonly FakeTimeProvider _time = new();
    private readonly SilentPlayer _player = new();
    private readonly FakeOutputDevices _devices = new();
    private readonly FileExplorerViewModel _viewModel;

    public FileExplorerViewModelTests()
    {
        _paths = new AppPaths(
            RecordingsDirectory: Path.Combine(_root.FullName, "Recordings"),
            SettingsDirectory: Path.Combine(_root.FullName, "AppData"));
        _library = new RecordingLibrary(_paths, NullLogger<RecordingLibrary>.Instance);
        _settings = new SettingsService(_paths, NullLogger<SettingsService>.Instance);
        _time.SetLocalTimeZone(TimeZoneInfo.Local);
        _time.SetUtcNow(new DateTimeOffset(Today));

        _viewModel = new FileExplorerViewModel(
            _player,
            _devices,
            _settings,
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

    [Fact]
    public async Task OnActivated_AppliesSavedSpeedAndOutputDevice()
    {
        // Arrange
        _settings.SaveSettings(new AudioSettings { PlaybackSpeed = 1.5, PlaybackDeviceId = "id-b" });
        _devices.Playback = [Device("id-a", "Speakers"), Device("id-b", "Headphones")];

        // Act
        _viewModel.OnActivated();
        await _viewModel.LoadOutputDevicesCommand.Execute();

        // Assert
        Assert.Equal(1.5, _viewModel.SelectedSpeed?.Value);
        Assert.Equal(1.5, _player.PlaybackSpeed);
        Assert.Equal(["System default output", "Speakers", "Headphones"], _viewModel.OutputDevices.Select(d => d.Name));
        Assert.Equal("id-b", _viewModel.SelectedOutputDevice?.Id);
        Assert.Equal("id-b", _player.OutputDeviceId);
    }

    [Fact]
    public void SelectedSpeed_AppliesToThePlayerAndIsSaved()
    {
        // Act
        _viewModel.SelectedSpeed = PlaybackSpeedOption.All.Single(o => o.Value == 0.75);

        // Assert
        Assert.Equal(0.75, _player.PlaybackSpeed);
        Assert.Equal(0.75, _settings.LoadSettings().PlaybackSpeed);
    }

    [Fact]
    public async Task SelectedOutputDevice_SwitchesThePlayerAndIsSaved()
    {
        // Arrange
        _devices.Playback = [Device("id-a", "Speakers"), Device("id-b", "Headphones")];
        await _viewModel.LoadOutputDevicesCommand.Execute();

        // Act
        _viewModel.SelectedOutputDevice = _viewModel.OutputDevices.Single(d => d.Id == "id-a");

        // Assert
        Assert.Equal("id-a", _player.OutputDeviceId);
        Assert.Equal("id-a", _settings.LoadSettings().PlaybackDeviceId);
    }

    [Fact]
    public async Task LoadOutputDevicesCommand_WhenPreferredDeviceIsAway_UsesDefaultUntilItReturns()
    {
        // Arrange
        _settings.SaveSettings(new AudioSettings { PlaybackDeviceId = "id-bt" });
        _devices.Playback = [Device("id-a", "Speakers")];
        _viewModel.OnActivated();
        await _viewModel.LoadOutputDevicesCommand.Execute();
        var whileAway = _viewModel.SelectedOutputDevice;
        string? playerWhileAway = _player.OutputDeviceId;

        // Act
        _devices.Playback = [Device("id-a", "Speakers"), Device("id-bt", "Bluetooth headset")];
        await _viewModel.LoadOutputDevicesCommand.Execute();

        // Assert
        Assert.Equal(OutputDeviceOption.SystemDefault, whileAway);
        Assert.Null(playerWhileAway);
        Assert.Equal("id-bt", _settings.LoadSettings().PlaybackDeviceId);
        Assert.Equal("id-bt", _viewModel.SelectedOutputDevice?.Id);
        Assert.Equal("id-bt", _player.OutputDeviceId);
    }

    private static AudioDeviceInfo Device(string id, string name) => new() { Id = id, Name = name };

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
        _devices.Dispose();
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

        public double PlaybackSpeed { get; set; } = 1.0;

        public string? OutputDeviceId { get; private set; }

        public Task SetOutputDeviceAsync(string? deviceId, CancellationToken cancellationToken = default)
        {
            OutputDeviceId = deviceId;
            return Task.CompletedTask;
        }

        public void Dispose()
        {
        }
    }

    /// <summary>Playback device list (hardware boundary); capture-side members are not used by the Files page.</summary>
    private sealed class FakeOutputDevices : IAudioDevice
    {
        public IReadOnlyList<AudioDeviceInfo> Playback { get; set; } = [];

        public event EventHandler<AudioDeviceChangedEventArgs>? DeviceChanged
        {
            add { }
            remove { }
        }

        public event EventHandler<AudioDeviceChangedEventArgs>? DeviceRemoved
        {
            add { }
            remove { }
        }

        public event EventHandler<AudioDeviceChangedEventArgs>? DefaultDeviceChanged
        {
            add { }
            remove { }
        }

        public Task<IReadOnlyList<AudioDeviceInfo>> GetPlaybackDevicesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Playback);

        public Task<IReadOnlyList<AudioDeviceInfo>> GetAvailableDevicesWithInfoAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<MMDevice> SelectDeviceAsync(string deviceId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<MMDevice> OpenPlaybackDeviceAsync(string deviceId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<bool> IsDeviceAvailableAsync(string deviceId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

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
