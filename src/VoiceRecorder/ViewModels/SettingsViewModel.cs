using System.Collections.ObjectModel;
using System.Windows.Input;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using VoiceRecorder.Interfaces;
using VoiceRecorder.Logging;
using VoiceRecorder.Models;
using VoiceRecorder.Models.Enums;
using VoiceRecorder.Models.Events;
using VoiceRecorder.Utils;

namespace VoiceRecorder.ViewModels;

/// <summary>Settings page. Page-scoped; edits apply only on "Save".</summary>
internal sealed class SettingsViewModel : ViewModelBase
{
    private readonly ISettingsService _settingsService;
    private readonly IThemeService _themeService;
    private readonly AppPaths _appPaths;
    private readonly ILogger<SettingsViewModel> _logger;
    private int _sampleRate;
    private int _bitsPerSample;
    private int _channels;
    private bool _isLightTheme;
    private string _statusMessage = string.Empty;
    private OutputFormat _outputFormat;
    private int _mp3Bitrate;
    private bool _keepMicrophoneArmed;
    private int _preRollMilliseconds;

    public ObservableCollection<int> AvailableSampleRates { get; } = [8000, 11025, 16000, 22050, 44100, 48000, 96000, 192000];
    public ObservableCollection<int> AvailableBitsPerSample { get; } = [8, 16, 24, 32];
    public ObservableCollection<int> AvailableChannels { get; } = [1, 2];

    // MP3/AAC stay hidden until the encoder path (and the bitrate setting) is wired end to end.
    public ObservableCollection<OutputFormat> AvailableOutputFormats { get; } = [OutputFormat.Wav];
    public ObservableCollection<int> AvailableMp3Bitrates { get; } = [64, 96, 128, 160, 192, 224, 256, 320];
    public ObservableCollection<int> AvailablePreRollMilliseconds { get; } = [0, 250, 500, 1000, 2000, AudioSettings.MaxPreRollMilliseconds];

    public int SampleRate
    {
        get => _sampleRate;
        set => this.RaiseAndSetIfChanged(ref _sampleRate, value);
    }

    public int BitsPerSample
    {
        get => _bitsPerSample;
        set => this.RaiseAndSetIfChanged(ref _bitsPerSample, value);
    }

    public int Channels
    {
        get => _channels;
        set => this.RaiseAndSetIfChanged(ref _channels, value);
    }

    public bool IsLightTheme
    {
        get => _isLightTheme;
        set => this.RaiseAndSetIfChanged(ref _isLightTheme, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        set => this.RaiseAndSetIfChanged(ref _statusMessage, value);
    }

    public OutputFormat OutputFormat
    {
        get => _outputFormat;
        set => this.RaiseAndSetIfChanged(ref _outputFormat, value);
    }

    public int Mp3Bitrate
    {
        get => _mp3Bitrate;
        set => this.RaiseAndSetIfChanged(ref _mp3Bitrate, value);
    }

    /// <summary>Keep the microphone open between recordings (instant start, no lost first seconds on Bluetooth).</summary>
    public bool KeepMicrophoneArmed
    {
        get => _keepMicrophoneArmed;
        set => this.RaiseAndSetIfChanged(ref _keepMicrophoneArmed, value);
    }

    public int PreRollMilliseconds
    {
        get => _preRollMilliseconds;
        set => this.RaiseAndSetIfChanged(ref _preRollMilliseconds, value);
    }

    public ICommand SaveSettingsCommand { get; }
    public ICommand ResetSettingsCommand { get; }
    public ICommand OpenLogsFolderCommand { get; }

    public event EventHandler<StatusChangedEventArgs>? StatusChanged;

    public SettingsViewModel(
        ISettingsService settingsService,
        IThemeService themeService,
        AppPaths appPaths,
        ILogger<SettingsViewModel> logger)
    {
        _settingsService = settingsService;
        _themeService = themeService;
        _appPaths = appPaths;
        _logger = logger;

        SaveSettingsCommand = ReactiveCommand.Create(SaveSettings);
        ResetSettingsCommand = ReactiveCommand.Create(ResetSettings);
        OpenLogsFolderCommand = ReactiveCommand.CreateFromTask(OpenLogsFolderAsync);

        Apply(_settingsService.LoadSettings());

        // The theme service is the single source of truth for the theme in effect.
        IsLightTheme = _themeService.CurrentTheme == ThemeVariant.Second;
        UpdateStatus("Settings loaded");
    }

    private void Apply(AudioSettings settings)
    {
        SampleRate = settings.SampleRate;
        BitsPerSample = settings.BitsPerSample;
        Channels = settings.Channels;
        IsLightTheme = settings.Theme == ThemeVariant.Second;
        OutputFormat = settings.OutputFormat;
        Mp3Bitrate = settings.Mp3Bitrate;
        KeepMicrophoneArmed = settings.KeepMicrophoneArmed;
        PreRollMilliseconds = settings.PreRollMilliseconds;
    }

    private void SaveSettings()
    {
        // Start from the stored settings so fields without UI (noise reduction, ...) are preserved.
        var settings = _settingsService.LoadSettings();
        settings.SampleRate = SampleRate;
        settings.BitsPerSample = BitsPerSample;
        settings.Channels = Channels;
        settings.Theme = IsLightTheme ? ThemeVariant.Second : ThemeVariant.Main;
        settings.OutputFormat = OutputFormat;
        settings.Mp3Bitrate = Mp3Bitrate;
        settings.KeepMicrophoneArmed = KeepMicrophoneArmed;
        settings.PreRollMilliseconds = PreRollMilliseconds;

        if (!settings.IsValid())
        {
            UpdateStatus("Invalid settings values");
            return;
        }

        if (!_settingsService.SaveSettings(settings))
        {
            UpdateStatus("Failed to save settings. See the log for details.");
            return;
        }

        _themeService.SetTheme(settings.Theme);
        UpdateStatus("Settings saved successfully");
    }

    private void ResetSettings()
    {
        Apply(new AudioSettings());
        UpdateStatus("Settings reset to default (not saved yet)");
    }

    private async Task OpenLogsFolderAsync()
    {
        try
        {
            await Task.Run(() => ShellLauncher.OpenFolder(_appPaths.LogsDirectory)).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _logger.ShellOpenFailed("logs folder", ex);
            UpdateStatus($"Cannot open logs folder: {ex.Message}");
        }
    }

    private void UpdateStatus(string message)
    {
        StatusMessage = message;
        StatusChanged?.Invoke(this, new StatusChangedEventArgs(message));
    }
}
