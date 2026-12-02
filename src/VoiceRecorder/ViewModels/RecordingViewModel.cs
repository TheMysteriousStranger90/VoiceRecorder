using System.Collections.ObjectModel;
using System.Globalization;
using System.Reactive.Concurrency;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Windows.Input;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using VoiceRecorder.Exceptions;
using VoiceRecorder.Interfaces;
using VoiceRecorder.Logging;
using VoiceRecorder.Models;
using VoiceRecorder.Models.Events;
using VoiceRecorder.Utils;

namespace VoiceRecorder.ViewModels;

/// <summary>
/// Recording page. Registered as a singleton so a running recording survives navigation;
/// the injected services are owned by the DI container, not by this view model.
/// </summary>
internal sealed class RecordingViewModel : ViewModelBase, IDisposable
{
    private readonly ISettingsService _settingsService;
    private readonly IAudioRecorder _recorder;
    private readonly IAudioDevice _deviceService;
    private readonly AppPaths _appPaths;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<RecordingViewModel> _logger;
    private readonly CompositeDisposable _disposables = new();
    private IDisposable? _timerSubscription;
    private string _timerText = "00:00:00";
    private bool _isRecording;
    private bool _isPaused;
    private VoiceFilterViewModel _selectedFilterViewModel;
    private string _selectedDevice = string.Empty;
    private string _statusMessage = "Ready";
    private string _filterTooltip = "Select an audio filter";
    private string _deviceTooltip = "Select a recording device";
    private float[] _audioSamples = [];
    private float _peakLevel;
    private float _averageLevel;
    private string _recordingSize = "0 KB";
    private AudioDeviceInfo? _selectedDeviceInfo;

    public ObservableCollection<VoiceFilterViewModel> AvailableFilters { get; }
    public ObservableCollection<string> AvailableDevices { get; } = [];
    public ObservableCollection<AudioDeviceInfo> AvailableDevicesInfo { get; } = [];

    public ICommand StartRecordingCommand { get; }
    public ICommand StopRecordingCommand { get; }
    public ICommand PauseRecordingCommand { get; }
    public ICommand ResumeRecordingCommand { get; }
    public ICommand OpenFolderCommand { get; }
    public ICommand RefreshDevicesCommand { get; }

    public string StatusMessage
    {
        get => _statusMessage;
        set => this.RaiseAndSetIfChanged(ref _statusMessage, value);
    }

    public bool IsRecording
    {
        get => _isRecording;
        set
        {
            this.RaiseAndSetIfChanged(ref _isRecording, value);
            UpdateTooltips();
        }
    }

    public bool IsPaused
    {
        get => _isPaused;
        set => this.RaiseAndSetIfChanged(ref _isPaused, value);
    }

    public string TimerText
    {
        get => _timerText;
        set => this.RaiseAndSetIfChanged(ref _timerText, value);
    }

    public VoiceFilterViewModel SelectedFilterViewModel
    {
        get => _selectedFilterViewModel;
        set
        {
            this.RaiseAndSetIfChanged(ref _selectedFilterViewModel, value);
            UpdateFilterTooltip();
        }
    }

    public string SelectedDevice
    {
        get => _selectedDevice;
        set => this.RaiseAndSetIfChanged(ref _selectedDevice, value);
    }

    public AudioDeviceInfo? SelectedDeviceInfo
    {
        get => _selectedDeviceInfo;
        set
        {
            this.RaiseAndSetIfChanged(ref _selectedDeviceInfo, value);
            if (value != null)
            {
                SelectedDevice = value.Name;
            }
        }
    }

    public string FilterTooltip
    {
        get => _filterTooltip;
        private set => this.RaiseAndSetIfChanged(ref _filterTooltip, value);
    }

    public string DeviceTooltip
    {
        get => _deviceTooltip;
        private set => this.RaiseAndSetIfChanged(ref _deviceTooltip, value);
    }

    public float[] AudioSamples
    {
        get => _audioSamples;
        private set => this.RaiseAndSetIfChanged(ref _audioSamples, value);
    }

    public float PeakLevel
    {
        get => _peakLevel;
        private set => this.RaiseAndSetIfChanged(ref _peakLevel, value);
    }

    public float AverageLevel
    {
        get => _averageLevel;
        private set => this.RaiseAndSetIfChanged(ref _averageLevel, value);
    }

    public string RecordingSize
    {
        get => _recordingSize;
        private set => this.RaiseAndSetIfChanged(ref _recordingSize, value);
    }

    public RecordingViewModel(
        IAudioRecorder recorder,
        IAudioDevice deviceService,
        ISettingsService settingsService,
        AppPaths appPaths,
        TimeProvider timeProvider,
        ILogger<RecordingViewModel> logger)
    {
        _recorder = recorder;
        _deviceService = deviceService;
        _settingsService = settingsService;
        _appPaths = appPaths;
        _timeProvider = timeProvider;
        _logger = logger;

        _recorder.AudioDataAvailable += OnAudioDataAvailable;
        _recorder.RecordingStarted += OnRecordingStarted;
        _recorder.AudioLevelChanged += OnAudioLevelChanged;
        _recorder.RecordingProgressChanged += OnRecordingProgressChanged;

        _deviceService.DeviceChanged += OnDeviceChanged;
        _deviceService.DeviceRemoved += OnDeviceRemoved;
        _deviceService.DefaultDeviceChanged += OnDefaultDeviceChanged;

        AvailableFilters = new ObservableCollection<VoiceFilterViewModel>(
            VoiceFilterViewModel.GetAvailableFilters());

        _selectedFilterViewModel = AvailableFilters[0];

        var canStartRecording = this.WhenAnyValue(
            x => x.IsRecording,
            x => x.SelectedDevice,
            (isRecording, device) => !isRecording && !string.IsNullOrEmpty(device));

        var canStopRecording = this.WhenAnyValue(x => x.IsRecording);
        var canPauseRecording = this.WhenAnyValue(x => x.IsRecording, x => x.IsPaused, (r, p) => r && !p);
        var canResumeRecording = this.WhenAnyValue(x => x.IsRecording, x => x.IsPaused, (r, p) => r && p);

        StartRecordingCommand = ReactiveCommand.CreateFromTask(StartRecordingAsync, canStartRecording);
        StopRecordingCommand = ReactiveCommand.CreateFromTask(StopRecordingAsync, canStopRecording);
        PauseRecordingCommand = ReactiveCommand.CreateFromTask(PauseRecordingAsync, canPauseRecording);
        ResumeRecordingCommand = ReactiveCommand.CreateFromTask(ResumeRecordingAsync, canResumeRecording);
        OpenFolderCommand = ReactiveCommand.CreateFromTask(OpenFolderAsync);
        RefreshDevicesCommand = ReactiveCommand.CreateFromTask(LoadDevicesAsync);

        this.WhenAnyValue(x => x.SelectedDevice)
            .Where(device => !string.IsNullOrEmpty(device))
            .DistinctUntilChanged()
            .SelectMany(InitializeRecorderWithDeviceAsync)
            .Subscribe()
            .DisposeWith(_disposables);

        RxApp.MainThreadScheduler.Schedule(async () => await LoadDevicesAsync().ConfigureAwait(false));
    }

    private void OnAudioDataAvailable(object? sender, AudioDataEventArgs e)
    {
        Dispatcher.UIThread.Post(() => AudioSamples = e.Samples);
    }

    private void OnAudioLevelChanged(object? sender, AudioLevelEventArgs e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            PeakLevel = e.PeakLevel;
            AverageLevel = e.AverageLevel;
        });
    }

    private void OnRecordingProgressChanged(object? sender, RecordingProgressEventArgs e)
    {
        Dispatcher.UIThread.Post(() => { RecordingSize = e.FormattedSize; });
    }

    private void OnDeviceChanged(object? sender, AudioDeviceChangedEventArgs e)
    {
        Dispatcher.UIThread.Post(async () => await LoadDevicesAsync().ConfigureAwait(false));
    }

    private void OnDeviceRemoved(object? sender, AudioDeviceChangedEventArgs e)
    {
        Dispatcher.UIThread.Post(async () =>
        {
            // Stay on the UI thread: StatusMessage is bound.
            await LoadDevicesAsync().ConfigureAwait(true);

            if (IsRecording)
            {
                var isAvailable = await _deviceService.IsDeviceAvailableAsync(SelectedDevice).ConfigureAwait(true);
                if (!isAvailable)
                {
                    _logger.RecordingDeviceLost();
                    StatusMessage = "Recording device disconnected!";
                    await StopRecordingAsync().ConfigureAwait(true);
                }
            }
        });
    }

    private void OnDefaultDeviceChanged(object? sender, AudioDeviceChangedEventArgs e)
    {
        Dispatcher.UIThread.Post(async () => await LoadDevicesAsync().ConfigureAwait(false));
    }

    private async Task LoadDevicesAsync()
    {
        try
        {
            var devicesInfo = await _deviceService.GetAvailableDevicesWithInfoAsync().ConfigureAwait(false);

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                AvailableDevices.Clear();
                AvailableDevicesInfo.Clear();

                foreach (var device in devicesInfo)
                {
                    AvailableDevices.Add(device.Name);
                    AvailableDevicesInfo.Add(device);
                }

                var defaultDevice = devicesInfo.FirstOrDefault(d => d.IsDefault);
                if (defaultDevice != null)
                {
                    SelectedDeviceInfo = defaultDevice;
                }
                else if (devicesInfo.Count > 0)
                {
                    SelectedDeviceInfo = devicesInfo[0];
                }
            });
        }
        catch (Exception ex)
        {
            _logger.DeviceLoadFailed(ex);
            await Dispatcher.UIThread.InvokeAsync(() => StatusMessage = "Failed to load audio devices");
        }
    }

    private async Task<System.Reactive.Unit> InitializeRecorderWithDeviceAsync(string deviceName)
    {
        try
        {
            await Dispatcher.UIThread.InvokeAsync(() => StatusMessage = "Selecting microphone...");

            var device = await _deviceService.SelectDeviceAsync(deviceName).ConfigureAwait(false);
            await _recorder.SetDeviceAsync(device).ConfigureAwait(false);

            await Dispatcher.UIThread.InvokeAsync(() => StatusMessage = "Ready to record");
        }
        catch (AudioDeviceException ex)
        {
            await Dispatcher.UIThread.InvokeAsync(() => StatusMessage = ex.Message);
            _logger.AudioDeviceError(ex.ErrorType.ToString(), ex);
        }
        catch (Exception ex)
        {
            await Dispatcher.UIThread.InvokeAsync(() => StatusMessage = $"Failed to select microphone: {ex.Message}");
            _logger.DeviceSelectFailed(ex);
        }

        return System.Reactive.Unit.Default;
    }

    private async Task StartRecordingAsync()
    {
        try
        {
            var settings = _settingsService.LoadSettings();

            string filePath = AudioFilePathHelper.BuildRecordingPath(
                _appPaths.RecordingsDirectory,
                SelectedDevice,
                settings.OutputFormat,
                _timeProvider.GetLocalNow());

            string? directory = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            await _recorder.StartRecordingAsync(
                filePath,
                SelectedFilterViewModel?.FilterStrategy,
                settings).ConfigureAwait(false);

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                IsRecording = true;
                IsPaused = false;
                RecordingSize = "0 KB";

                var filterInfo = SelectedFilterViewModel?.FilterStrategy != null
                    ? $" with {SelectedFilterViewModel.DisplayName}"
                    : string.Empty;

                StatusMessage =
                    $"Recording: {Path.GetFileName(filePath)}{filterInfo} [{settings.SampleRate}Hz, {settings.BitsPerSample}bit, {settings.Channels}ch]";
            });
        }
        catch (AudioDeviceException ex)
        {
            _logger.AudioDeviceError(ex.ErrorType.ToString(), ex);
            await HandleRecordingErrorAsync(ex.Message);
        }
        catch (NotSupportedException ex)
        {
            _logger.RecordingStartFailed(ex);
            await HandleRecordingErrorAsync($"Format not supported: {ex.Message}");
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.RecordingStartFailed(ex);
            await HandleRecordingErrorAsync(
                "Microphone access denied! Please allow microphone access in Windows Privacy Settings.");
        }
        catch (InvalidOperationException ex)
        {
            _logger.RecordingStartFailed(ex);
            await HandleRecordingErrorAsync(ex.Message);
        }
        catch (Exception ex)
        {
            await HandleRecordingErrorAsync($"Recording error: {ex.Message}");
            _logger.RecordingStartFailed(ex);
        }
    }

    private async Task PauseRecordingAsync()
    {
        try
        {
            await _recorder.PauseRecordingAsync().ConfigureAwait(false);

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                IsPaused = true;
                StatusMessage = "Recording paused";
            });
        }
        catch (Exception ex)
        {
            _logger.RecordingOperationFailed("pause", ex);
            await Dispatcher.UIThread.InvokeAsync(() => StatusMessage = $"Failed to pause: {ex.Message}");
        }
    }

    private async Task ResumeRecordingAsync()
    {
        try
        {
            await _recorder.ResumeRecordingAsync().ConfigureAwait(false);

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                IsPaused = false;
                StatusMessage = "Recording resumed";
            });
        }
        catch (Exception ex)
        {
            _logger.RecordingOperationFailed("resume", ex);
            await Dispatcher.UIThread.InvokeAsync(() => StatusMessage = $"Failed to resume: {ex.Message}");
        }
    }

    private async Task HandleRecordingErrorAsync(string message)
    {
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            StatusMessage = message;
            IsRecording = false;
            IsPaused = false;
            StopTimerSubscription();
        });
    }

    private async Task StopRecordingAsync()
    {
        try
        {
            var finalDuration = TimerText;
            var finalSize = RecordingSize;

            await _recorder.StopRecordingAsync().ConfigureAwait(false);

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                StopTimerSubscription();
                IsRecording = false;
                IsPaused = false;
                PeakLevel = 0;
                AverageLevel = 0;
                StatusMessage = $"Saved. Duration: {finalDuration}, Size: {finalSize}";
            });
        }
        catch (OperationCanceledException)
        {
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                IsRecording = false;
                IsPaused = false;
                StopTimerSubscription();
                StatusMessage = "Recording stopped";
            });
        }
        catch (Exception ex)
        {
            _logger.RecordingOperationFailed("stop", ex);

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                IsRecording = false;
                IsPaused = false;
                StopTimerSubscription();
                StatusMessage = $"Error saving recording: {ex.Message}";
            });
        }
    }

    private async Task OpenFolderAsync()
    {
        string folderPath = _appPaths.RecordingsDirectory;

        try
        {
            await Task.Run(() => ShellLauncher.OpenFolder(folderPath)).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.ShellOpenFailed("recordings folder", ex);
            await Dispatcher.UIThread.InvokeAsync(() =>
                StatusMessage = $"Cannot open folder: {ex.Message}");
        }
    }

    private void UpdateTooltips()
    {
        if (_isRecording)
        {
            FilterTooltip = "Cannot change filter during recording";
            DeviceTooltip = "Cannot change device during recording";
        }
        else
        {
            UpdateFilterTooltip();
            DeviceTooltip = "Select a recording device";
        }
    }

    private void UpdateFilterTooltip()
    {
        if (_isRecording)
        {
            FilterTooltip = "Cannot change filter during recording";
        }
        else if (_selectedFilterViewModel?.FilterStrategy != null)
        {
            FilterTooltip = $"{_selectedFilterViewModel.DisplayName}: {_selectedFilterViewModel.Description}";
        }
        else
        {
            FilterTooltip = "No audio effect applied";
        }
    }

    private void OnRecordingStarted(object? sender, EventArgs e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            TimerText = "00:00:00";
            StartTimerSubscription();
        });
    }

    private void StartTimerSubscription()
    {
        StopTimerSubscription();

        _timerSubscription = Observable
            .Interval(TimeSpan.FromMilliseconds(100))
            .ObserveOn(RxApp.MainThreadScheduler)
            .Subscribe(_ => UpdateTimerFromRecorder());
    }

    private void StopTimerSubscription()
    {
        _timerSubscription?.Dispose();
        _timerSubscription = null;
    }

    private void UpdateTimerFromRecorder()
    {
        if (!IsRecording || IsPaused)
        {
            return;
        }

        var elapsed = _recorder.RecordingDuration;
        var text = elapsed.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture);

        if (TimerText != text)
        {
            TimerText = text;
        }
    }

    /// <summary>Stops the recording, if any, so the output file is finalized (used on window close).</summary>
    public async Task StopRecordingIfActiveAsync()
    {
        if (_recorder.IsRecording)
        {
            await StopRecordingAsync().ConfigureAwait(true);
        }
    }

    /// <summary>Detaches from the shared services; the services themselves are disposed by the container.</summary>
    public void Dispose()
    {
        _recorder.AudioDataAvailable -= OnAudioDataAvailable;
        _recorder.RecordingStarted -= OnRecordingStarted;
        _recorder.AudioLevelChanged -= OnAudioLevelChanged;
        _recorder.RecordingProgressChanged -= OnRecordingProgressChanged;

        _deviceService.DeviceChanged -= OnDeviceChanged;
        _deviceService.DeviceRemoved -= OnDeviceRemoved;
        _deviceService.DefaultDeviceChanged -= OnDefaultDeviceChanged;

        StopTimerSubscription();
        _disposables.Dispose();
    }
}
