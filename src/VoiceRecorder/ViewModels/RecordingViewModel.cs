using System.Collections.ObjectModel;
using System.Globalization;
using System.Reactive;
using System.Reactive.Disposables;
using System.Reactive.Disposables.Fluent;
using System.Reactive.Linq;
using System.Reactive.Subjects;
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
/// <remarks>
/// All state changes happen on the UI thread: async work resumes on it (<c>ConfigureAwait(true)</c>)
/// and recorder/device events are posted to it.
/// </remarks>
internal sealed class RecordingViewModel : ViewModelBase, IDisposable
{
    private static readonly TimeSpan DeviceChangeThrottle = TimeSpan.FromMilliseconds(400);

    private readonly ISettingsService _settingsService;
    private readonly IAudioRecorder _recorder;
    private readonly IAudioDevice _deviceService;
    private readonly AppPaths _appPaths;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<RecordingViewModel> _logger;
    private readonly ClipLatch _clipLatch;
    private readonly CompositeDisposable _disposables = [];
    private readonly Subject<string> _deviceRequests = new();
    private readonly Subject<Unit> _deviceListChanges = new();

    private IDisposable? _timerSubscription;
    private string? _activeDeviceId;
    private CaptureOptions? _appliedCaptureOptions;
    private bool _isUpdatingDeviceList;

    private string _timerText = "00:00:00";
    private bool _isRecording;
    private bool _isPaused;
    private bool _isMicrophoneLive;
    private VoiceFilterViewModel _selectedFilterViewModel;
    private AudioDeviceInfo? _selectedDeviceInfo;
    private string _statusMessage = "Ready";
    private string _filterTooltip = "Select an audio filter";
    private string _deviceTooltip = "Select a recording device";
    private float[] _audioSamples = [];
    private float _peakLevel;
    private float _averageLevel;
    private bool _isClipping;
    private string _peakDbText = string.Empty;
    private string _recordingSize = "0 KB";

    public ObservableCollection<VoiceFilterViewModel> AvailableFilters { get; }
    public ObservableCollection<AudioDeviceInfo> AvailableDevices { get; } = [];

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
        private set
        {
            this.RaiseAndSetIfChanged(ref _isRecording, value);
            UpdateTooltips();
        }
    }

    public bool IsPaused
    {
        get => _isPaused;
        private set => this.RaiseAndSetIfChanged(ref _isPaused, value);
    }

    /// <summary>True while the microphone delivers audio (armed or recording); drives the visualizer.</summary>
    public bool IsMicrophoneLive
    {
        get => _isMicrophoneLive;
        private set => this.RaiseAndSetIfChanged(ref _isMicrophoneLive, value);
    }

    public string TimerText
    {
        get => _timerText;
        private set => this.RaiseAndSetIfChanged(ref _timerText, value);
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

    public AudioDeviceInfo? SelectedDeviceInfo
    {
        get => _selectedDeviceInfo;
        set
        {
            this.RaiseAndSetIfChanged(ref _selectedDeviceInfo, value);

            // The list box pushes null while the device list is rebuilt; ignore that and our own updates.
            if (!_isUpdatingDeviceList && value != null && value.Id != _activeDeviceId)
            {
                RequestDevice(value.Id);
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

    /// <summary>True for two seconds after the input reached full scale: lower the microphone gain.</summary>
    public bool IsClipping
    {
        get => _isClipping;
        private set => this.RaiseAndSetIfChanged(ref _isClipping, value);
    }

    /// <summary>Peak level as text, e.g. "-12.5 dB".</summary>
    public string PeakDbText
    {
        get => _peakDbText;
        private set => this.RaiseAndSetIfChanged(ref _peakDbText, value);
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
        _clipLatch = new ClipLatch(timeProvider, TimeSpan.FromSeconds(2));

        _recorder.AudioDataAvailable += OnAudioDataAvailable;
        _recorder.RecordingStarted += OnRecordingStarted;
        _recorder.AudioLevelChanged += OnAudioLevelChanged;
        _recorder.RecordingProgressChanged += OnRecordingProgressChanged;
        _recorder.CaptureFailed += OnCaptureFailed;

        _deviceService.DeviceChanged += OnDeviceListChanged;
        _deviceService.DeviceRemoved += OnDeviceListChanged;
        _deviceService.DefaultDeviceChanged += OnDeviceListChanged;

        _settingsService.SettingsSaved += OnSettingsSaved;

        AvailableFilters = new ObservableCollection<VoiceFilterViewModel>(VoiceFilterViewModel.GetAvailableFilters());
        _selectedFilterViewModel = AvailableFilters[0];

        var canStartRecording = this.WhenAnyValue(
            x => x.IsRecording,
            x => x.SelectedDeviceInfo,
            (isRecording, device) => !isRecording && device != null);
        var canStopRecording = this.WhenAnyValue(x => x.IsRecording);
        var canPauseRecording = this.WhenAnyValue(x => x.IsRecording, x => x.IsPaused, (r, p) => r && !p);
        var canResumeRecording = this.WhenAnyValue(x => x.IsRecording, x => x.IsPaused, (r, p) => r && p);

        StartRecordingCommand = ReactiveCommand.CreateFromTask(StartRecordingAsync, canStartRecording);
        StopRecordingCommand = ReactiveCommand.CreateFromTask(StopRecordingAsync, canStopRecording);
        PauseRecordingCommand = ReactiveCommand.CreateFromTask(PauseRecordingAsync, canPauseRecording);
        ResumeRecordingCommand = ReactiveCommand.CreateFromTask(ResumeRecordingAsync, canResumeRecording);
        OpenFolderCommand = ReactiveCommand.CreateFromTask(OpenFolderAsync);
        RefreshDevicesCommand = ReactiveCommand.CreateFromTask(LoadDevicesAsync);

        // Device switches run one at a time, in request order.
        _deviceRequests
            .Select(deviceId => Observable.FromAsync(() => ApplyDeviceAsync(deviceId), RxSchedulers.MainThreadScheduler))
            .Concat()
            .Subscribe()
            .DisposeWith(_disposables);

        // Plugging a headset raises several notifications at once (added, state, default); reload once.
        _deviceListChanges
            .Throttle(DeviceChangeThrottle, RxSchedulers.TaskpoolScheduler)
            .ObserveOn(RxSchedulers.MainThreadScheduler)
            .Select(_ => Observable.FromAsync(LoadDevicesAsync, RxSchedulers.MainThreadScheduler))
            .Concat()
            .Subscribe()
            .DisposeWith(_disposables);
    }

    /// <summary>Loads the devices and arms the selected microphone. Called once the main window is shown.</summary>
    public Task InitializeAsync() => LoadDevicesAsync();

    /// <summary>Stops the recording, if any, so the output file is finalized (used on window close).</summary>
    public async Task StopRecordingIfActiveAsync()
    {
        if (_recorder.IsRecording)
        {
            await StopRecordingAsync().ConfigureAwait(true);
        }
    }

    private void RequestDevice(string deviceId)
    {
        if (IsRecording)
        {
            return;
        }

        _deviceRequests.OnNext(deviceId);
    }

    private async Task LoadDevicesAsync()
    {
        IReadOnlyList<AudioDeviceInfo> devices;
        try
        {
            devices = await _deviceService.GetAvailableDevicesWithInfoAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _logger.DeviceLoadFailed(ex);
            StatusMessage = "Failed to load audio devices";
            return;
        }

        string? previousId = SelectedDeviceInfo?.Id ?? _activeDeviceId;

        _isUpdatingDeviceList = true;
        try
        {
            AvailableDevices.Clear();
            foreach (var device in devices)
            {
                AvailableDevices.Add(device);
            }

            // Keep the user's choice while it is still connected; otherwise fall back to the default device.
            SelectedDeviceInfo = devices.FirstOrDefault(d => d.Id == previousId)
                                 ?? devices.FirstOrDefault(d => d.IsDefault)
                                 ?? (devices.Count > 0 ? devices[0] : null);
        }
        finally
        {
            _isUpdatingDeviceList = false;
        }

        if (SelectedDeviceInfo is null)
        {
            _logger.NoCaptureDevices();
            StatusMessage = "No microphone found. Connect a microphone to start recording.";
            IsMicrophoneLive = false;
            return;
        }

        if (SelectedDeviceInfo.Id != _activeDeviceId)
        {
            RequestDevice(SelectedDeviceInfo.Id);
        }
    }

    private async Task ApplyDeviceAsync(string deviceId)
    {
        if (IsRecording)
        {
            return;
        }

        StatusMessage = "Opening microphone...";
        _activeDeviceId = null;
        IsMicrophoneLive = false;

        try
        {
            var options = CaptureOptions.FromSettings(_settingsService.LoadSettings());
            var device = await _deviceService.SelectDeviceAsync(deviceId).ConfigureAwait(true);
            await _recorder.SetDeviceAsync(device, options).ConfigureAwait(true);

            _activeDeviceId = deviceId;
            _appliedCaptureOptions = options;
            IsMicrophoneLive = _recorder.IsArmed;
            StatusMessage = _recorder.IsArmed ? "Microphone ready" : "Ready to record";
        }
        catch (AudioDeviceException ex)
        {
            _logger.AudioDeviceError(ex.ErrorType.ToString(), ex);
            StatusMessage = ex.Message;
        }
        catch (Exception ex)
        {
            _logger.DeviceSelectFailed(ex);
            StatusMessage = $"Failed to select microphone: {ex.Message}";
        }
    }

    private async Task StartRecordingAsync()
    {
        var device = SelectedDeviceInfo;
        if (device is null)
        {
            return;
        }

        try
        {
            var settings = _settingsService.LoadSettings();

            string filePath = AudioFilePathHelper.MakeUnique(
                AudioFilePathHelper.BuildRecordingPath(
                    _appPaths.RecordingsDirectory, device.Name, settings.OutputFormat, _timeProvider.GetLocalNow()),
                File.Exists);

            string? directory = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            await _recorder.StartRecordingAsync(filePath, SelectedFilterViewModel?.FilterStrategy, settings)
                .ConfigureAwait(true);

            IsRecording = true;
            IsPaused = false;
            IsMicrophoneLive = true;
            RecordingSize = "0 KB";

            var filterInfo = SelectedFilterViewModel?.FilterStrategy != null
                ? $" with {SelectedFilterViewModel.DisplayName}"
                : string.Empty;

            StatusMessage =
                $"Recording: {Path.GetFileName(filePath)}{filterInfo} [{settings.SampleRate}Hz, {settings.BitsPerSample}bit, {settings.Channels}ch]";
        }
        catch (AudioDeviceException ex)
        {
            _logger.AudioDeviceError(ex.ErrorType.ToString(), ex);
            HandleRecordingError(ex.Message);
        }
        catch (NotSupportedException ex)
        {
            _logger.RecordingStartFailed(ex);
            HandleRecordingError($"Format not supported: {ex.Message}");
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.RecordingStartFailed(ex);
            HandleRecordingError("Microphone access denied! Please allow microphone access in Windows Privacy Settings.");
        }
        catch (Exception ex)
        {
            _logger.RecordingStartFailed(ex);
            HandleRecordingError($"Recording error: {ex.Message}");
        }
    }

    private async Task StopRecordingAsync()
    {
        var finalDuration = TimerText;
        var finalSize = RecordingSize;

        try
        {
            await _recorder.StopRecordingAsync().ConfigureAwait(true);
            StatusMessage = $"Saved. Duration: {finalDuration}, Size: {finalSize}";
        }
        catch (Exception ex)
        {
            _logger.RecordingOperationFailed("stop", ex);
            StatusMessage = $"Error saving recording: {ex.Message}";
        }
        finally
        {
            ResetRecordingState();
        }
    }

    private async Task PauseRecordingAsync()
    {
        try
        {
            await _recorder.PauseRecordingAsync().ConfigureAwait(true);
            IsPaused = true;
            StatusMessage = "Recording paused";
        }
        catch (Exception ex)
        {
            _logger.RecordingOperationFailed("pause", ex);
            StatusMessage = $"Failed to pause: {ex.Message}";
        }
    }

    private async Task ResumeRecordingAsync()
    {
        try
        {
            await _recorder.ResumeRecordingAsync().ConfigureAwait(true);
            IsPaused = false;
            StatusMessage = "Recording resumed";
        }
        catch (Exception ex)
        {
            _logger.RecordingOperationFailed("resume", ex);
            StatusMessage = $"Failed to resume: {ex.Message}";
        }
    }

    private void HandleRecordingError(string message)
    {
        StatusMessage = message;
        ResetRecordingState();
    }

    private void ResetRecordingState()
    {
        StopTimerSubscription();
        IsRecording = false;
        IsPaused = false;
        IsMicrophoneLive = _recorder.IsArmed;
        PeakLevel = 0;
        AverageLevel = 0;
    }

    private async Task OpenFolderAsync()
    {
        string folderPath = _appPaths.RecordingsDirectory;

        try
        {
            await Task.Run(() => ShellLauncher.OpenFolder(folderPath)).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _logger.ShellOpenFailed("recordings folder", ex);
            StatusMessage = $"Cannot open folder: {ex.Message}";
        }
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
            IsClipping = _clipLatch.Update(e.PeakLevel);
            PeakDbText = string.Create(CultureInfo.InvariantCulture, $"{LevelMeterMath.ToDbfs(e.PeakLevel):0.0} dB");
        });
    }

    private void OnRecordingProgressChanged(object? sender, RecordingProgressEventArgs e)
    {
        Dispatcher.UIThread.Post(() => RecordingSize = e.FormattedSize);
    }

    private void OnRecordingStarted(object? sender, EventArgs e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            TimerText = "00:00:00";
            StartTimerSubscription();
        });
    }

    /// <summary>The microphone vanished or failed; the recorder already saved any recording and released the device.</summary>
    private void OnCaptureFailed(object? sender, CaptureFailedEventArgs e)
    {
        _logger.CaptureFailed(e.Message, e.RecordingSaved);

        Dispatcher.UIThread.Post(() =>
        {
            ResetRecordingState();
            IsMicrophoneLive = false;
            _clipLatch.Reset();
            IsClipping = false;
            PeakDbText = string.Empty;
            _activeDeviceId = null;
            StatusMessage = e.Message;

            // Re-arm: the same device if it is back, otherwise the default one.
            _deviceListChanges.OnNext(Unit.Default);
        });
    }

    private void OnDeviceListChanged(object? sender, AudioDeviceChangedEventArgs e)
    {
        _deviceListChanges.OnNext(Unit.Default);
    }

    /// <summary>
    /// "Keep microphone ready" or the pre-roll length may have changed: re-open the device. Saves that
    /// leave the capture options alone (playback speed, output device, theme) keep the microphone as it is.
    /// </summary>
    private void OnSettingsSaved(object? sender, EventArgs e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (_activeDeviceId is not null
                && CaptureOptions.FromSettings(_settingsService.LoadSettings()) == _appliedCaptureOptions)
            {
                return;
            }

            if (SelectedDeviceInfo is { } device)
            {
                _activeDeviceId = null;
                RequestDevice(device.Id);
            }
        });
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

    private void StartTimerSubscription()
    {
        StopTimerSubscription();

        _timerSubscription = Observable
            .Interval(TimeSpan.FromMilliseconds(100))
            .ObserveOn(RxSchedulers.MainThreadScheduler)
            .Subscribe(_ => UpdateTimerFromRecorder());
    }

    private void StopTimerSubscription()
    {
        _timerSubscription?.Dispose();
        _timerSubscription = null;
    }

    private void UpdateTimerFromRecorder()
    {
        if (!IsRecording)
        {
            return;
        }

        var text = _recorder.RecordingDuration.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture);
        if (TimerText != text)
        {
            TimerText = text;
        }
    }

    /// <summary>Detaches from the shared services; the services themselves are disposed by the container.</summary>
    public void Dispose()
    {
        _recorder.AudioDataAvailable -= OnAudioDataAvailable;
        _recorder.RecordingStarted -= OnRecordingStarted;
        _recorder.AudioLevelChanged -= OnAudioLevelChanged;
        _recorder.RecordingProgressChanged -= OnRecordingProgressChanged;
        _recorder.CaptureFailed -= OnCaptureFailed;

        _deviceService.DeviceChanged -= OnDeviceListChanged;
        _deviceService.DeviceRemoved -= OnDeviceListChanged;
        _deviceService.DefaultDeviceChanged -= OnDeviceListChanged;

        _settingsService.SettingsSaved -= OnSettingsSaved;

        StopTimerSubscription();
        _disposables.Dispose();
        _deviceRequests.Dispose();
        _deviceListChanges.Dispose();
    }
}
