using System.Collections.ObjectModel;
using System.Reactive;
using System.Windows.Input;
using Avalonia.Threading;
using CSCore;
using CSCore.Codecs;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using VoiceRecorder.Interfaces;
using VoiceRecorder.Logging;
using VoiceRecorder.Models;
using VoiceRecorder.Models.Events;
using VoiceRecorder.Utils;

namespace VoiceRecorder.ViewModels;

internal sealed class FileExplorerViewModel : ViewModelBase, IDisposable
{
    private readonly IAudioPlayer _player;
    private readonly AppPaths _appPaths;
    private readonly ILogger<FileExplorerViewModel> _logger;
    private string _currentPlayingFile = string.Empty;
    private bool _isPlaying;
    private bool _isActuallyPlaying;
    private string _playbackStatus = string.Empty;
    private float _volume = 1.0f;
    private bool _disposed;
    private CancellationTokenSource? _loadCancellationTokenSource;
    private CancellationTokenSource? _playbackCts;
    private TimeSpan _currentPosition;
    private TimeSpan _totalDuration;
    private double _playbackProgress;
    private bool _isSeeking;

    private static readonly string[] SupportedExtensions = ["*.wav", "*.mp3", "*.m4a", "*.aac", "*.flac"];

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

    public double PlaybackProgress
    {
        get => _playbackProgress;
        set
        {
            if (!_isSeeking && Math.Abs(_playbackProgress - value) > 0.001)
            {
                _isSeeking = true;
                this.RaiseAndSetIfChanged(ref _playbackProgress, value);
                var newPosition = TimeSpan.FromSeconds(TotalDuration.TotalSeconds * value);
                Task.Run(async () =>
                {
                    try
                    {
                        await _player.SeekAsync(newPosition).ConfigureAwait(false);
                    }
                    finally
                    {
                        _isSeeking = false;
                    }
                });
            }
        }
    }

    public string CurrentPositionText => $"{CurrentPosition:mm\\:ss} / {TotalDuration:mm\\:ss}";

    private ObservableCollection<string> Folders { get; } = [];
    public ObservableCollection<AudioFileItem> Files { get; } = [];

    public ReactiveCommand<AudioFileItem, Unit> OpenFileCommand { get; }
    public ReactiveCommand<AudioFileItem, Unit> PlayFileCommand { get; }
    public ReactiveCommand<AudioFileItem, Unit> DeleteFileCommand { get; }
    public ReactiveCommand<Unit, Unit> RefreshFilesCommand { get; }
    public ICommand PlayPauseCommand { get; }
    public ICommand StopCommand { get; }
    public ICommand SkipForwardCommand { get; }
    public ICommand SkipBackwardCommand { get; }

    public event EventHandler<StatusChangedEventArgs>? StatusChanged;

    private void UpdateStatus(string message)
    {
        StatusChanged?.Invoke(this, new StatusChangedEventArgs(message));
    }

    public FileExplorerViewModel(IAudioPlayer player, AppPaths appPaths, ILogger<FileExplorerViewModel> logger)
    {
        _appPaths = appPaths;
        _player = player;
        _logger = logger;
        _player.PlaybackStatusChanged += OnPlaybackStatusChanged;
        _player.PlaybackProgressChanged += OnPlaybackProgressChanged;

        OpenFileCommand = ReactiveCommand.CreateFromTask<AudioFileItem>(OpenFileAsync);
        PlayFileCommand = ReactiveCommand.CreateFromTask<AudioFileItem>(PlayFileAsync);
        DeleteFileCommand = ReactiveCommand.CreateFromTask<AudioFileItem>(DeleteFileAsync);
        RefreshFilesCommand = ReactiveCommand.CreateFromTask(LoadFoldersAndFilesAsync);
        PlayPauseCommand = ReactiveCommand.CreateFromTask(PlayPauseAsync);
        StopCommand = ReactiveCommand.CreateFromTask(StopAsync);
        SkipForwardCommand = ReactiveCommand.CreateFromTask(SkipForwardAsync);
        SkipBackwardCommand = ReactiveCommand.CreateFromTask(SkipBackwardAsync);

        Task.Run(async () => await LoadFoldersAndFilesAsync().ConfigureAwait(false));
    }

    private async Task SkipForwardAsync()
    {
        var newPosition = CurrentPosition + TimeSpan.FromSeconds(10);
        if (newPosition > TotalDuration)
            newPosition = TotalDuration;
        await _player.SeekAsync(newPosition).ConfigureAwait(false);
    }

    private async Task SkipBackwardAsync()
    {
        var newPosition = CurrentPosition - TimeSpan.FromSeconds(10);
        if (newPosition < TimeSpan.Zero)
            newPosition = TimeSpan.Zero;
        await _player.SeekAsync(newPosition).ConfigureAwait(false);
    }

    private void OnPlaybackProgressChanged(object? sender, PlaybackProgressEventArgs e)
    {
        if (!_isSeeking)
        {
            Dispatcher.UIThread.Post(() =>
            {
                CurrentPosition = e.Position;
                TotalDuration = e.Duration;
                _playbackProgress = e.Progress;
                this.RaisePropertyChanged(nameof(PlaybackProgress));
                this.RaisePropertyChanged(nameof(CurrentPositionText));
            });
        }
    }

    public async Task LoadFoldersAndFilesAsync()
    {
        _loadCancellationTokenSource?.CancelAsync();
        _loadCancellationTokenSource?.Dispose();
        _loadCancellationTokenSource = new CancellationTokenSource();

        var cancellationToken = _loadCancellationTokenSource.Token;

        UpdateStatus("Loading files...");

        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            Files.Clear();
            Folders.Clear();
        });

        string basePath = _appPaths.RecordingsDirectory;

        if (!Directory.Exists(basePath))
        {
            try
            {
                Directory.CreateDirectory(basePath);
                UpdateStatus("Created VoiceRecorder directory.");
            }
            catch (Exception ex)
            {
                UpdateStatus($"Error creating directory: {ex.Message}");
                _logger.RecordingsFolderCreateFailed(ex);
            }

            return;
        }

        try
        {
            var (directories, loadedFiles) = await Task.Run(() =>
            {
                try
                {
                    if (cancellationToken.IsCancellationRequested)
                        return (new List<string>(), new List<AudioFileItem>());

                    var dirs = Directory.GetDirectories(basePath, "*", SearchOption.AllDirectories)
                        .Select(d => Path.GetRelativePath(basePath, d))
                        .ToList();

                    if (cancellationToken.IsCancellationRequested)
                        return (dirs, new List<AudioFileItem>());

                    var files = new List<AudioFileItem>();

                    foreach (var extension in SupportedExtensions)
                    {
                        if (cancellationToken.IsCancellationRequested)
                            break;

                        try
                        {
                            var audioFiles = Directory.GetFiles(basePath, extension, SearchOption.AllDirectories);

                            foreach (var file in audioFiles)
                            {
                                if (cancellationToken.IsCancellationRequested)
                                    break;

                                try
                                {
                                    files.Add(new AudioFileItem(file, basePath, ReadDuration(file)));
                                }
                                catch (Exception ex)
                                {
                                    _logger.FileSkipped(ex);
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            _logger.FilesLoadFailed(ex);
                        }
                    }

                    return (dirs, files.OrderByDescending(f => f.DateCreated).ToList());
                }
                catch (Exception ex)
                {
                    _logger.FilesLoadFailed(ex);
                    return (new List<string>(), new List<AudioFileItem>());
                }
            }, cancellationToken).ConfigureAwait(false);

            if (cancellationToken.IsCancellationRequested)
                return;

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                foreach (var directory in directories)
                {
                    Folders.Add(directory);
                }

                foreach (var fileItem in loadedFiles)
                {
                    Files.Add(fileItem);
                }

                UpdateStatus(Files.Count != 0 ? $"{Files.Count} file(s) loaded." : "No audio files found.");
                _logger.FilesLoaded(Files.Count);
            });
        }
        catch (OperationCanceledException)
        {
            UpdateStatus("Loading cancelled.");
        }
        catch (Exception ex)
        {
            UpdateStatus($"Error loading files: {ex.Message}");
            _logger.FilesLoadFailed(ex);
        }
    }

    private async Task DeleteFileAsync(AudioFileItem? fileItem)
    {
        if (fileItem == null) return;

        try
        {
            if (IsPlaying && CurrentPlayingFile == fileItem.Name)
            {
                await StopAsync().ConfigureAwait(false);
            }

            await Task.Run(() =>
            {
                if (!File.Exists(fileItem.FullPath))
                {
                    return false;
                }

                File.Delete(fileItem.FullPath);
                return true;
            }).ConfigureAwait(false);

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                Files.Remove(fileItem);
                UpdateStatus($"File '{fileItem.Name}' deleted.");
            });

            _logger.FileDeleted();
        }
        catch (Exception ex)
        {
            UpdateStatus($"Error deleting file '{fileItem.Name}': {ex.Message}");
            _logger.FileDeleteFailed(ex);
        }
    }

    private async Task PlayPauseAsync()
    {
        if (IsPlaying)
        {
            if (IsActuallyPlaying)
            {
                await _player.PausePlaybackAsync(_playbackCts?.Token ?? default).ConfigureAwait(false);
            }
            else
            {
                await _player.ResumePlaybackAsync(_playbackCts?.Token ?? default).ConfigureAwait(false);
            }
        }
        else if (!string.IsNullOrEmpty(CurrentPlayingFile))
        {
            var fileToPlay = Files.FirstOrDefault(f => f.Name == CurrentPlayingFile);
            if (fileToPlay != null)
            {
                await PlayFileAsync(fileToPlay).ConfigureAwait(false);
            }
        }
    }

    private async Task StopAsync()
    {
        _playbackCts?.CancelAsync();
        await _player.StopFileAsync().ConfigureAwait(false);
    }

    private async Task OpenFileAsync(AudioFileItem? fileItem)
    {
        if (fileItem == null) return;

        if (!File.Exists(fileItem.FullPath))
        {
            UpdateStatus($"File not found: {fileItem.Name}");
            return;
        }

        try
        {
            await Task.Run(() => ShellLauncher.Open(fileItem.FullPath))
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            UpdateStatus($"Error opening file: {ex.Message}");
            _logger.ShellOpenFailed("recording", ex);
        }
    }

    private void OnPlaybackStatusChanged(object? sender, PlaybackStatusEventArgs e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            CurrentPlayingFile = e.FileName;
            IsPlaying = e.State == PlaybackState.Playing || e.State == PlaybackState.Paused;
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
                    if (string.IsNullOrEmpty(e.FileName))
                    {
                        CurrentPlayingFile = string.Empty;
                    }

                    break;
            }

            if (!string.IsNullOrEmpty(e.ErrorMessage))
            {
                PlaybackStatus = $"Error: {e.ErrorMessage}";
                UpdateStatus($"Error: {e.ErrorMessage}");
                _logger.PlaybackError(e.ErrorMessage);
                IsPlaying = false;
                IsActuallyPlaying = false;
            }
        });
    }

    public async Task StopPlaybackAsync()
    {
        if (_player.CurrentPlaybackState == PlaybackState.Playing ||
            _player.CurrentPlaybackState == PlaybackState.Paused)
        {
            await _player.StopFileAsync().ConfigureAwait(false);
        }
    }

    private async Task PlayFileAsync(AudioFileItem? fileItem)
    {
        if (fileItem == null) return;

        if (!File.Exists(fileItem.FullPath))
        {
            UpdateStatus($"File not found: {fileItem.Name}");
            return;
        }

        _playbackCts?.CancelAsync();
        _playbackCts?.Dispose();
        _playbackCts = new CancellationTokenSource();

        string requestedFileName = fileItem.Name;

        try
        {
            if (CurrentPlayingFile == requestedFileName &&
                (_player.CurrentPlaybackState == PlaybackState.Playing ||
                 _player.CurrentPlaybackState == PlaybackState.Paused))
            {
                if (_player.CurrentPlaybackState == PlaybackState.Playing)
                {
                    await _player.PausePlaybackAsync(_playbackCts.Token).ConfigureAwait(false);
                }
                else
                {
                    await _player.ResumePlaybackAsync(_playbackCts.Token).ConfigureAwait(false);
                }
            }
            else
            {
                await _player.PlayFileAsync(fileItem.FullPath, _playbackCts.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            UpdateStatus("Playback cancelled.");
        }
        catch (Exception ex)
        {
            UpdateStatus($"Playback error: {ex.Message}");
            _logger.PlaybackStartFailed(ex);
        }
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

    private void Dispose(bool disposing)
    {
        if (!_disposed)
        {
            if (disposing)
            {
                _loadCancellationTokenSource?.Cancel();
                _loadCancellationTokenSource?.Dispose();
                _loadCancellationTokenSource = null;

                _playbackCts?.Cancel();
                _playbackCts?.Dispose();
                _playbackCts = null;

                _player.PlaybackStatusChanged -= OnPlaybackStatusChanged;
                _player.PlaybackProgressChanged -= OnPlaybackProgressChanged;
            }

            _disposed = true;
        }
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }
}
