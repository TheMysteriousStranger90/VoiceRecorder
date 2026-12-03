using System.Collections.ObjectModel;
using System.Reactive;
using System.Reactive.Disposables;
using System.Reactive.Disposables.Fluent;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using System.Windows.Input;
using Avalonia.Threading;
using CSCore;
using CSCore.Codecs;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using VoiceRecorder.Interfaces;
using VoiceRecorder.Logging;
using VoiceRecorder.Models;
using VoiceRecorder.Models.Enums;
using VoiceRecorder.Models.Events;
using VoiceRecorder.Utils;

namespace VoiceRecorder.ViewModels;

/// <summary>
/// Files page. Page-scoped: created when the page is shown and disposed (together with its
/// <see cref="IAudioPlayer"/>) when the user leaves it.
/// </summary>
internal sealed class FileExplorerViewModel : ViewModelBase, IActivatablePage, IDisposable
{
    private static readonly HashSet<string> SupportedExtensions =
        new([".wav", ".mp3", ".m4a", ".aac", ".flac"], StringComparer.OrdinalIgnoreCase);

    private static readonly TimeSpan SeekThrottle = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan SkipStep = TimeSpan.FromSeconds(10);

    /// <summary>First entry of the device filter.</summary>
    public const string AllDevices = "All devices";

    private static readonly TimeSpan SearchThrottle = TimeSpan.FromMilliseconds(250);

    private readonly IAudioPlayer _player;
    private readonly IRecordingLibrary _library;
    private readonly TimeProvider _timeProvider;
    private readonly AppPaths _appPaths;
    private readonly ILogger<FileExplorerViewModel> _logger;
    private readonly CompositeDisposable _disposables = [];
    private readonly Subject<double> _seekRequests = new();

    /// <summary>Every recording found on disk; <see cref="Files"/> is the filtered view of it.</summary>
    private List<AudioFileItem> _allFiles = [];

    private string _searchText = string.Empty;
    private string? _selectedDevice = AllDevices;
    private DateRangeOption _selectedDateRange = DateRangeOption.All[0];
    private DateTime? _customFrom;
    private DateTime? _customTo;
    private string _filterSummary = string.Empty;
    private AudioFileItem? _selectedFile;
    private string _noteDraft = string.Empty;

    private CancellationTokenSource? _loadCts;
    private string? _currentPlayingPath;
    private string _currentPlayingFile = string.Empty;
    private bool _isPlaying;
    private bool _isActuallyPlaying;
    private string _playbackStatus = string.Empty;
    private float _volume = 1.0f;
    private TimeSpan _currentPosition;
    private TimeSpan _totalDuration;
    private double _playbackProgress;
    private bool _isSeeking;
    private bool _disposed;

    public bool IsPlaying
    {
        get => _isPlaying;
        private set => this.RaiseAndSetIfChanged(ref _isPlaying, value);
    }

    public bool IsActuallyPlaying
    {
        get => _isActuallyPlaying;
        private set => this.RaiseAndSetIfChanged(ref _isActuallyPlaying, value);
    }

    /// <summary>File name of the current track (used for display and highlighting).</summary>
    public string CurrentPlayingFile
    {
        get => _currentPlayingFile;
        private set => this.RaiseAndSetIfChanged(ref _currentPlayingFile, value);
    }

    public string PlaybackStatus
    {
        get => _playbackStatus;
        private set => this.RaiseAndSetIfChanged(ref _playbackStatus, value);
    }

    public float Volume
    {
        get => _volume;
        set
        {
            this.RaiseAndSetIfChanged(ref _volume, value);
            _player.Volume = value;
        }
    }

    public TimeSpan CurrentPosition
    {
        get => _currentPosition;
        private set => this.RaiseAndSetIfChanged(ref _currentPosition, value);
    }

    public TimeSpan TotalDuration
    {
        get => _totalDuration;
        private set => this.RaiseAndSetIfChanged(ref _totalDuration, value);
    }

    /// <summary>
    /// Bound two-way to the position slider. User changes are throttled into a single seek,
    /// and progress updates are ignored until that seek has completed.
    /// </summary>
    public double PlaybackProgress
    {
        get => _playbackProgress;
        set
        {
            if (Math.Abs(_playbackProgress - value) < 0.001)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref _playbackProgress, value);
            _isSeeking = true;
            _seekRequests.OnNext(value);
        }
    }

    public string CurrentPositionText => $"{CurrentPosition:mm\\:ss} / {TotalDuration:mm\\:ss}";

    /// <summary>Recordings that match the search and filters, newest first.</summary>
    public ObservableCollection<AudioFileItem> Files { get; } = [];

    /// <summary>Words searched in names and notes (applied after a short pause in typing).</summary>
    public string SearchText
    {
        get => _searchText;
        set => this.RaiseAndSetIfChanged(ref _searchText, value);
    }

    /// <summary><see cref="AllDevices"/> followed by the device folders that hold recordings.</summary>
    public ObservableCollection<string> AvailableDevices { get; } = [AllDevices];

    public string? SelectedDevice
    {
        get => _selectedDevice;
        set
        {
            // The ComboBox reports null while the device list is rebuilt; that means "all".
            this.RaiseAndSetIfChanged(ref _selectedDevice, value);
            ApplyFilter();
        }
    }

    public IReadOnlyList<DateRangeOption> DateRanges { get; } = DateRangeOption.All;

    public DateRangeOption SelectedDateRange
    {
        get => _selectedDateRange;
        set
        {
            this.RaiseAndSetIfChanged(ref _selectedDateRange, value ?? DateRangeOption.All[0]);
            this.RaisePropertyChanged(nameof(IsCustomDateRange));
            ApplyFilter();
        }
    }

    public bool IsCustomDateRange => _selectedDateRange.Preset == DateRangePreset.Custom;

    public DateTime? CustomFrom
    {
        get => _customFrom;
        set
        {
            this.RaiseAndSetIfChanged(ref _customFrom, value);
            ApplyFilter();
        }
    }

    public DateTime? CustomTo
    {
        get => _customTo;
        set
        {
            this.RaiseAndSetIfChanged(ref _customTo, value);
            ApplyFilter();
        }
    }

    /// <summary>"Showing 3 of 12" while a filter hides recordings, otherwise empty.</summary>
    public string FilterSummary
    {
        get => _filterSummary;
        private set => this.RaiseAndSetIfChanged(ref _filterSummary, value);
    }

    /// <summary>Recording whose note is shown in the notes panel.</summary>
    public AudioFileItem? SelectedFile
    {
        get => _selectedFile;
        set
        {
            this.RaiseAndSetIfChanged(ref _selectedFile, value);
            NoteDraft = value?.Note ?? string.Empty;
            this.RaisePropertyChanged(nameof(HasSelection));
        }
    }

    public bool HasSelection => _selectedFile is not null;

    /// <summary>Text of the notes box; saved with <see cref="SaveNoteCommand"/>.</summary>
    public string NoteDraft
    {
        get => _noteDraft;
        set
        {
            this.RaiseAndSetIfChanged(ref _noteDraft, value ?? string.Empty);
            this.RaisePropertyChanged(nameof(IsNoteDirty));
        }
    }

    public bool IsNoteDirty =>
        _selectedFile is not null
        && !string.Equals(_noteDraft.Trim(), _selectedFile.Note?.Trim() ?? string.Empty, StringComparison.Ordinal);

    public ReactiveCommand<Unit, Unit> SaveNoteCommand { get; }
    public ReactiveCommand<Unit, Unit> ClearFiltersCommand { get; }
    public ReactiveCommand<AudioFileItem, Unit> BeginRenameCommand { get; }
    public ReactiveCommand<AudioFileItem, Unit> CommitRenameCommand { get; }
    public ReactiveCommand<AudioFileItem, Unit> CancelRenameCommand { get; }

    public ReactiveCommand<AudioFileItem, Unit> OpenFileCommand { get; }
    public ReactiveCommand<AudioFileItem, Unit> PlayFileCommand { get; }
    public ReactiveCommand<AudioFileItem, Unit> DeleteFileCommand { get; }
    public ReactiveCommand<AudioFileItem, Unit> ExportFileCommand { get; }

    /// <summary>Export panel (format, bitrate, progress) for the selected recording.</summary>
    public ExportViewModel Export { get; }
    public ReactiveCommand<Unit, Unit> RefreshFilesCommand { get; }
    public ICommand PlayPauseCommand { get; }
    public ICommand StopCommand { get; }
    public ICommand SkipForwardCommand { get; }
    public ICommand SkipBackwardCommand { get; }

    public event EventHandler<StatusChangedEventArgs>? StatusChanged;

    public FileExplorerViewModel(
        IAudioPlayer player,
        IAudioExportService exportService,
        IFileDialogService fileDialogs,
        IRecordingLibrary library,
        TimeProvider timeProvider,
        AppPaths appPaths,
        ILogger<FileExplorerViewModel> logger)
    {
        _player = player;
        _library = library;
        _timeProvider = timeProvider;
        _appPaths = appPaths;
        _logger = logger;

        Export = new ExportViewModel(exportService, fileDialogs, UpdateStatus, LoadFilesAsync);
        ExportFileCommand = ReactiveCommand.CreateFromTask<AudioFileItem>(Export.OpenAsync);

        _player.PlaybackStatusChanged += OnPlaybackStatusChanged;
        _player.PlaybackProgressChanged += OnPlaybackProgressChanged;

        OpenFileCommand = ReactiveCommand.CreateFromTask<AudioFileItem>(OpenFileAsync);
        PlayFileCommand = ReactiveCommand.CreateFromTask<AudioFileItem>(PlayFileAsync);
        DeleteFileCommand = ReactiveCommand.CreateFromTask<AudioFileItem>(DeleteFileAsync);
        RefreshFilesCommand = ReactiveCommand.CreateFromTask(LoadFilesAsync);
        PlayPauseCommand = ReactiveCommand.CreateFromTask(PlayPauseAsync);
        StopCommand = ReactiveCommand.CreateFromTask(StopAsync);
        SkipForwardCommand = ReactiveCommand.CreateFromTask(() => SkipAsync(SkipStep));
        SkipBackwardCommand = ReactiveCommand.CreateFromTask(() => SkipAsync(-SkipStep));

        SaveNoteCommand = ReactiveCommand.CreateFromTask(
            SaveNoteAsync,
            this.WhenAnyValue(vm => vm.IsNoteDirty));
        ClearFiltersCommand = ReactiveCommand.Create(ClearFilters);
        BeginRenameCommand = ReactiveCommand.Create<AudioFileItem>(BeginRename);
        CommitRenameCommand = ReactiveCommand.CreateFromTask<AudioFileItem>(CommitRenameAsync);
        CancelRenameCommand = ReactiveCommand.Create<AudioFileItem>(item => item.IsEditing = false);

        this.WhenAnyValue(vm => vm.SearchText)
            .Skip(1)
            .Throttle(SearchThrottle, RxSchedulers.TaskpoolScheduler)
            .ObserveOn(RxSchedulers.MainThreadScheduler)
            .Subscribe(_ => ApplyFilter())
            .DisposeWith(_disposables);

        _seekRequests
            .Throttle(SeekThrottle, RxSchedulers.TaskpoolScheduler)
            .ObserveOn(RxSchedulers.MainThreadScheduler)
            .Select(progress => Observable.FromAsync(() => SeekToProgressAsync(progress), RxSchedulers.MainThreadScheduler))
            .Concat()
            .Subscribe()
            .DisposeWith(_disposables);
    }

    public void OnActivated()
    {
        RefreshFilesCommand.Execute().Subscribe().DisposeWith(_disposables);
    }

    private void UpdateStatus(string message)
    {
        StatusChanged?.Invoke(this, new StatusChangedEventArgs(message));
    }

    private async Task LoadFilesAsync()
    {
        if (_loadCts != null)
        {
            await _loadCts.CancelAsync().ConfigureAwait(true);
            _loadCts.Dispose();
        }

        var cts = new CancellationTokenSource();
        _loadCts = cts;

        UpdateStatus("Loading files...");

        try
        {
            string basePath = _appPaths.RecordingsDirectory;
            var files = await Task.Run(() => ScanRecordings(basePath, cts.Token), cts.Token).ConfigureAwait(true);
            var notes = await _library.GetNotesAsync(cts.Token).ConfigureAwait(true);

            foreach (var file in files)
            {
                file.Note = notes.GetValueOrDefault(file.RelativePath);
            }

            string? selectedPath = SelectedFile?.FullPath;
            _allFiles = files;
            RebuildDeviceList();
            ApplyFilter();
            SelectedFile = Files.FirstOrDefault(f => string.Equals(f.FullPath, selectedPath, StringComparison.OrdinalIgnoreCase));

            UpdateStatus(files.Count != 0 ? $"{files.Count} file(s) loaded." : "No audio files found.");
            _logger.FilesLoaded(files.Count);

            await _library.PruneAsync(cts.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // A newer refresh replaced this one.
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.FilesLoadFailed(ex);
            UpdateStatus($"Error loading files: {ex.Message}");
        }
    }

    /// <summary>Background thread: one pass over the recordings folder, newest first.</summary>
    private List<AudioFileItem> ScanRecordings(string basePath, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(basePath))
        {
            Directory.CreateDirectory(basePath);
            return [];
        }

        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
        var files = new List<AudioFileItem>();

        foreach (var path in Directory.EnumerateFiles(basePath, "*", options))
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!SupportedExtensions.Contains(Path.GetExtension(path)))
            {
                continue;
            }

            try
            {
                files.Add(new AudioFileItem(path, basePath, ReadDuration(path)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.FileSkipped(ex);
            }
        }

        return [.. files.OrderByDescending(f => f.DateCreated)];
    }

    /// <summary>Reads the duration from the file header; unknown formats show as 00:00.</summary>
    private TimeSpan ReadDuration(string filePath)
    {
        try
        {
            using var waveSource = CodecFactory.Instance.GetCodec(filePath);
            return waveSource.GetLength();
        }
        catch (Exception ex) when (ex is NotSupportedException or IOException or UnauthorizedAccessException
                                       or ArgumentException or InvalidOperationException)
        {
            _logger.DurationUnavailable(filePath, ex);
            return TimeSpan.Zero;
        }
    }

    private async Task DeleteFileAsync(AudioFileItem? fileItem)
    {
        if (fileItem == null)
        {
            return;
        }

        try
        {
            if (string.Equals(_currentPlayingPath, fileItem.FullPath, StringComparison.OrdinalIgnoreCase))
            {
                await _player.StopFileAsync().ConfigureAwait(true);
            }

            await Task.Run(() => File.Delete(fileItem.FullPath)).ConfigureAwait(true);

            _allFiles.Remove(fileItem);
            Files.Remove(fileItem);
            if (ReferenceEquals(SelectedFile, fileItem))
            {
                SelectedFile = null;
            }

            UpdateFilterSummary();
            UpdateStatus($"File '{fileItem.Name}' deleted.");
            _logger.FileDeleted();

            await _library.ForgetAsync(fileItem.RelativePath).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.FileDeleteFailed(ex);
            UpdateStatus($"Error deleting file '{fileItem.Name}': {ex.Message}");
        }
    }

    private void RebuildDeviceList()
    {
        string? selected = _selectedDevice;
        var devices = _allFiles
            .Select(f => f.Device)
            .Where(d => d.Length != 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        AvailableDevices.Clear();
        AvailableDevices.Add(AllDevices);
        foreach (string device in devices)
        {
            AvailableDevices.Add(device);
        }

        // Keep the user's choice when that device still has recordings.
        string? match = devices.FirstOrDefault(d => string.Equals(d, selected, StringComparison.OrdinalIgnoreCase));
        _selectedDevice = match ?? AllDevices;
        this.RaisePropertyChanged(nameof(SelectedDevice));
    }

    private RecordingFilterCriteria BuildCriteria()
    {
        var now = _timeProvider.GetLocalNow().DateTime;
        var (from, to) = RecordingFilter.RangeFor(_selectedDateRange.Preset, now, _customFrom, _customTo);
        string? device = _selectedDevice is null or AllDevices ? null : _selectedDevice;
        return new RecordingFilterCriteria(_searchText, device, from, to);
    }

    /// <summary>Rebuilds <see cref="Files"/> from <see cref="_allFiles"/>. UI thread.</summary>
    private void ApplyFilter()
    {
        var criteria = BuildCriteria();
        var visible = _allFiles
            .Where(f => RecordingFilter.Matches(criteria, f.Name, f.Note, f.Device, f.DateCreated))
            .ToList();

        Files.Clear();
        foreach (var file in visible)
        {
            Files.Add(file);
        }

        if (_selectedFile is not null && !visible.Contains(_selectedFile))
        {
            SelectedFile = null;
        }

        UpdateFilterSummary();
    }

    private void UpdateFilterSummary()
    {
        FilterSummary = Files.Count == _allFiles.Count ? string.Empty : $"Showing {Files.Count} of {_allFiles.Count}";
    }

    private void ClearFilters()
    {
        _searchText = string.Empty;
        _selectedDevice = AllDevices;
        _selectedDateRange = DateRangeOption.All[0];
        _customFrom = null;
        _customTo = null;

        this.RaisePropertyChanged(nameof(SearchText));
        this.RaisePropertyChanged(nameof(SelectedDevice));
        this.RaisePropertyChanged(nameof(SelectedDateRange));
        this.RaisePropertyChanged(nameof(IsCustomDateRange));
        this.RaisePropertyChanged(nameof(CustomFrom));
        this.RaisePropertyChanged(nameof(CustomTo));
        ApplyFilter();
    }

    private async Task SaveNoteAsync()
    {
        var file = SelectedFile;
        if (file is null)
        {
            return;
        }

        string note = NoteDraft.Trim();
        if (await _library.SetNoteAsync(file.RelativePath, note).ConfigureAwait(true))
        {
            file.Note = note;
            this.RaisePropertyChanged(nameof(IsNoteDirty));
            UpdateStatus(note.Length == 0 ? "Note removed." : "Note saved.");
        }
        else
        {
            UpdateStatus("Could not save the note. See the log for details.");
        }
    }

    private void BeginRename(AudioFileItem item)
    {
        foreach (var other in _allFiles.Where(f => f.IsEditing && !ReferenceEquals(f, item)))
        {
            other.IsEditing = false;
        }

        item.EditName = item.BaseName;
        item.RenameError = null;
        item.IsEditing = true;
    }

    private async Task CommitRenameAsync(AudioFileItem item)
    {
        if (!item.IsEditing)
        {
            return;
        }

        string newName = item.EditName.Trim();
        if (string.Equals(newName, item.BaseName, StringComparison.Ordinal))
        {
            item.IsEditing = false;
            return;
        }

        if (RecordingNameRules.Validate(newName) is { } error)
        {
            item.RenameError = error;
            return;
        }

        // The player holds the file open; release it first.
        if (string.Equals(_currentPlayingPath, item.FullPath, StringComparison.OrdinalIgnoreCase))
        {
            await _player.StopFileAsync().ConfigureAwait(true);
            _currentPlayingPath = null;
        }

        var result = await _library.RenameAsync(item.RelativePath, newName).ConfigureAwait(true);
        if (!result.Succeeded || result.NewFullPath is null)
        {
            item.RenameError = result.Error;
            UpdateStatus($"Rename failed: {result.Error}");
            return;
        }

        string oldName = item.Name;
        item.MoveTo(result.NewFullPath, _appPaths.RecordingsDirectory);
        item.RenameError = null;
        item.IsEditing = false;
        UpdateStatus($"'{oldName}' renamed to '{item.Name}'.");
    }

    private async Task OpenFileAsync(AudioFileItem? fileItem)
    {
        if (fileItem == null)
        {
            return;
        }

        if (!File.Exists(fileItem.FullPath))
        {
            UpdateStatus($"File not found: {fileItem.Name}");
            return;
        }

        try
        {
            await Task.Run(() => ShellLauncher.Open(fileItem.FullPath)).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _logger.ShellOpenFailed("recording", ex);
            UpdateStatus($"Error opening file: {ex.Message}");
        }
    }

    private async Task PlayFileAsync(AudioFileItem? fileItem)
    {
        if (fileItem == null)
        {
            return;
        }

        if (!File.Exists(fileItem.FullPath))
        {
            UpdateStatus($"File not found: {fileItem.Name}");
            return;
        }

        try
        {
            bool isCurrent = string.Equals(_currentPlayingPath, fileItem.FullPath, StringComparison.OrdinalIgnoreCase);

            switch (isCurrent ? _player.CurrentPlaybackState : PlaybackState.Stopped)
            {
                case PlaybackState.Playing:
                    await _player.PausePlaybackAsync().ConfigureAwait(true);
                    break;
                case PlaybackState.Paused:
                    await _player.ResumePlaybackAsync().ConfigureAwait(true);
                    break;
                default:
                    _currentPlayingPath = fileItem.FullPath;
                    await _player.PlayFileAsync(fileItem.FullPath).ConfigureAwait(true);
                    break;
            }
        }
        catch (Exception ex)
        {
            _logger.PlaybackStartFailed(ex);
            UpdateStatus($"Playback error: {ex.Message}");
        }
    }

    private async Task PlayPauseAsync()
    {
        switch (_player.CurrentPlaybackState)
        {
            case PlaybackState.Playing:
                await _player.PausePlaybackAsync().ConfigureAwait(true);
                break;
            case PlaybackState.Paused:
                await _player.ResumePlaybackAsync().ConfigureAwait(true);
                break;
            default:
                var fileToPlay = _allFiles.FirstOrDefault(f =>
                    string.Equals(f.FullPath, _currentPlayingPath, StringComparison.OrdinalIgnoreCase));
                if (fileToPlay != null)
                {
                    await PlayFileAsync(fileToPlay).ConfigureAwait(true);
                }

                break;
        }
    }

    private Task StopAsync() => _player.StopFileAsync();

    private Task SkipAsync(TimeSpan delta)
    {
        var target = CurrentPosition + delta;
        if (target < TimeSpan.Zero)
        {
            target = TimeSpan.Zero;
        }
        else if (target > TotalDuration)
        {
            target = TotalDuration;
        }

        return _player.SeekAsync(target);
    }

    private async Task SeekToProgressAsync(double progress)
    {
        try
        {
            await _player.SeekAsync(TimeSpan.FromSeconds(TotalDuration.TotalSeconds * progress)).ConfigureAwait(true);
        }
        finally
        {
            _isSeeking = false;
        }
    }

    private void OnPlaybackProgressChanged(object? sender, PlaybackProgressEventArgs e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (_isSeeking || _disposed)
            {
                return;
            }

            CurrentPosition = e.Position;
            TotalDuration = e.Duration;
            _playbackProgress = e.Progress;
            this.RaisePropertyChanged(nameof(PlaybackProgress));
            this.RaisePropertyChanged(nameof(CurrentPositionText));
        });
    }

    private void OnPlaybackStatusChanged(object? sender, PlaybackStatusEventArgs e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (_disposed)
            {
                return;
            }

            CurrentPlayingFile = e.FileName;
            IsPlaying = e.State is PlaybackState.Playing or PlaybackState.Paused;
            IsActuallyPlaying = e.State == PlaybackState.Playing;

            switch (e.State)
            {
                case PlaybackState.Playing:
                    PlaybackStatus = $"Playing: {e.FileName}";
                    UpdateStatus($"Playing: {e.FileName}");
                    break;
                case PlaybackState.Paused:
                    PlaybackStatus = $"Paused: {e.FileName}";
                    UpdateStatus($"Paused: {e.FileName}");
                    break;
                case PlaybackState.Stopped:
                    PlaybackStatus = "Stopped";
                    UpdateStatus("Playback stopped.");
                    CurrentPosition = TimeSpan.Zero;
                    TotalDuration = TimeSpan.Zero;
                    _playbackProgress = 0;
                    this.RaisePropertyChanged(nameof(PlaybackProgress));
                    this.RaisePropertyChanged(nameof(CurrentPositionText));
                    break;
            }

            if (!string.IsNullOrEmpty(e.ErrorMessage))
            {
                _logger.PlaybackError(e.ErrorMessage);
                PlaybackStatus = $"Error: {e.ErrorMessage}";
                UpdateStatus($"Error: {e.ErrorMessage}");
                IsPlaying = false;
                IsActuallyPlaying = false;
                _currentPlayingPath = null;
            }
        });
    }

    /// <summary>Detaches from the player; the player itself is disposed with the page scope.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        _player.PlaybackStatusChanged -= OnPlaybackStatusChanged;
        _player.PlaybackProgressChanged -= OnPlaybackProgressChanged;

        _loadCts?.Cancel();
        _loadCts?.Dispose();
        _loadCts = null;

        Export.Dispose();
        _disposables.Dispose();
        _seekRequests.Dispose();
    }
}
