using System.Reactive;
using System.Reactive.Concurrency;
using System.Reactive.Disposables;
using System.Reactive.Disposables.Fluent;
using System.Reactive.Linq;
using System.Windows.Input;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using VoiceRecorder.Interfaces;
using VoiceRecorder.Logging;
using VoiceRecorder.Models;
using VoiceRecorder.Models.Enums;
using VoiceRecorder.Models.Events;

namespace VoiceRecorder.ViewModels;

/// <summary>
/// Notification-area icon and global hotkeys: both control the (singleton) recording page, so a recording
/// can be started, paused and stopped while the window is hidden or another app has the focus.
/// </summary>
internal sealed class TrayViewModel : ViewModelBase, IDisposable
{
    public const string AppTitle = "AzioVoice Recorder";

    private readonly RecordingViewModel _recording;
    private readonly IGlobalHotkeyService _hotkeys;
    private readonly ISettingsService _settings;
    private readonly IShellService _shell;
    private readonly ILogger<TrayViewModel> _logger;
    private readonly CompositeDisposable _disposables = [];

    private string _toolTipText = AppTitle;
    private bool _isRecording;
    private bool _isPaused;

    public TrayViewModel(
        RecordingViewModel recording,
        IGlobalHotkeyService hotkeys,
        ISettingsService settings,
        IShellService shell,
        ILogger<TrayViewModel> logger)
    {
        _recording = recording;
        _hotkeys = hotkeys;
        _settings = settings;
        _shell = shell;
        _logger = logger;

        ShowWindowCommand = ReactiveCommand.Create(_shell.ShowMainWindow);
        StartStopCommand = ReactiveCommand.Create(StartOrStop);
        PauseResumeCommand = ReactiveCommand.Create(PauseOrResume, this.WhenAnyValue(vm => vm.IsRecording));
        ExitCommand = ReactiveCommand.CreateFromTask(ExitAsync);

        _recording.WhenAnyValue(r => r.IsRecording, r => r.IsPaused, r => r.TimerText)
            .Subscribe(state => Update(state.Item1, state.Item2, state.Item3))
            .DisposeWith(_disposables);

        _hotkeys.HotkeyPressed += OnHotkeyPressed;
        _settings.SettingsSaved += OnSettingsSaved;
    }

    public string ToolTipText
    {
        get => _toolTipText;
        private set => this.RaiseAndSetIfChanged(ref _toolTipText, value);
    }

    public bool IsRecording
    {
        get => _isRecording;
        private set
        {
            this.RaiseAndSetIfChanged(ref _isRecording, value);
            this.RaisePropertyChanged(nameof(StartStopHeader));
        }
    }

    public bool IsPaused
    {
        get => _isPaused;
        private set
        {
            this.RaiseAndSetIfChanged(ref _isPaused, value);
            this.RaisePropertyChanged(nameof(PauseResumeHeader));
        }
    }

    public string StartStopHeader => IsRecording ? "Stop recording" : "Start recording";

    public string PauseResumeHeader => IsPaused ? "Resume recording" : "Pause recording";

    public ReactiveCommand<Unit, Unit> ShowWindowCommand { get; }
    public ReactiveCommand<Unit, Unit> StartStopCommand { get; }
    public ReactiveCommand<Unit, Unit> PauseResumeCommand { get; }
    public ReactiveCommand<Unit, Unit> ExitCommand { get; }

    /// <summary>Whether the close button should hide the window instead of exiting.</summary>
    public bool MinimizeToTrayOnClose => _settings.LoadSettings().MinimizeToTrayOnClose;

    /// <summary>Registers the hotkeys from the settings; reports combinations that another app already owns.</summary>
    public void ApplyHotkeys()
    {
        var settings = _settings.LoadSettings();
        var hotkeys = new Dictionary<HotkeyAction, HotkeyGesture>();

        if (settings.EnableGlobalHotkeys)
        {
            Add(HotkeyAction.StartStopRecording, settings.StartStopHotkey);
            Add(HotkeyAction.PauseResumeRecording, settings.PauseResumeHotkey);
        }

        ReportFailures(_hotkeys.Apply(hotkeys), hotkeys);

        void Add(HotkeyAction action, string text)
        {
            if (HotkeyGesture.TryParse(text, out var gesture) && !hotkeys.ContainsValue(gesture!))
            {
                hotkeys[action] = gesture!;
            }
        }
    }

    private void ReportFailures(IReadOnlyList<HotkeyAction> failed, Dictionary<HotkeyAction, HotkeyGesture> hotkeys)
    {
        if (failed.Count == 0)
        {
            return;
        }

        string list = string.Join(", ", failed.Select(a => hotkeys.TryGetValue(a, out var g) ? g.ToString() : a.ToString()));
        _recording.StatusMessage = $"Hotkey {list} is used by another app. Choose another one in Settings.";
    }

    private void Update(bool isRecording, bool isPaused, string timerText)
    {
        IsRecording = isRecording;
        IsPaused = isPaused;
        ToolTipText = isRecording
            ? $"{AppTitle} — {(isPaused ? "Paused" : "Recording")} {timerText}"
            : AppTitle;
    }

    private void OnHotkeyPressed(object? sender, HotkeyPressedEventArgs e)
    {
        switch (e.Action)
        {
            case HotkeyAction.StartStopRecording:
                StartOrStop();
                break;
            case HotkeyAction.PauseResumeRecording:
                PauseOrResume();
                break;
        }
    }

    private void StartOrStop() =>
        Run(_recording.IsRecording ? _recording.StopRecordingCommand : _recording.StartRecordingCommand);

    private void PauseOrResume()
    {
        if (!_recording.IsRecording)
        {
            return;
        }

        Run(_recording.IsPaused ? _recording.ResumeRecordingCommand : _recording.PauseRecordingCommand);
    }

    private static void Run(ICommand command)
    {
        if (command.CanExecute(null))
        {
            command.Execute(null);
        }
    }

    private async Task ExitAsync()
    {
        _logger.TrayExitRequested();
        try
        {
            await _recording.StopRecordingIfActiveAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            // The window's closing logic tries again; exiting must not be blocked by a failed stop.
            _logger.TrayCommandFailed("exit", ex);
        }

        _shell.Shutdown();
    }

    /// <summary>The hotkeys may have changed; re-register them on the UI thread.</summary>
    private void OnSettingsSaved(object? sender, EventArgs e)
    {
        RxSchedulers.MainThreadScheduler.Schedule(ApplyHotkeys);
    }

    public void Dispose()
    {
        _hotkeys.HotkeyPressed -= OnHotkeyPressed;
        _settings.SettingsSaved -= OnSettingsSaved;
        _disposables.Dispose();
    }
}
