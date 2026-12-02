using System.Collections.ObjectModel;
using System.Reactive.Linq;
using System.Windows.Input;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using VoiceRecorder.Interfaces;
using VoiceRecorder.Logging;
using VoiceRecorder.Models;
using VoiceRecorder.Models.Enums;
using VoiceRecorder.Models.Events;
using VoiceRecorder.Services;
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
    private int _mp3Bitrate = AudioFormatRules.DefaultMp3BitrateKbps;
    private int _aacBitrate = AudioFormatRules.DefaultAacBitrateKbps;
    private bool _isCompressedFormat;
    private string _formatHint = string.Empty;
    private bool _keepMicrophoneArmed;
    private int _preRollMilliseconds;
    private bool _enableNoiseReduction;
    private bool _autoGainControl;
    private bool _enableNoiseGate;
    private float _noiseGateThreshold = -40f;

    // Rebuilt for the selected output format (MP3/AAC accept fewer sample rates and only 16-bit).
    public ObservableCollection<int> AvailableSampleRates { get; } = [];
    public ObservableCollection<int> AvailableBitsPerSample { get; } = [];
    public ObservableCollection<int> AvailableChannels { get; } = [];
    public ObservableCollection<int> AvailableBitrates { get; } = [];

    /// <summary>WAV plus the compressed formats whose Media Foundation encoder exists on this machine.</summary>
    public ObservableCollection<OutputFormat> AvailableOutputFormats { get; } =
        [.. new[] { OutputFormat.Wav, OutputFormat.Mp3, OutputFormat.Aac }.Where(AudioEncoders.IsEncoderAvailable)];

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

    /// <summary>Bitrate (kbps) of the selected compressed format; MP3 and AAC keep their own values.</summary>
    public int Bitrate
    {
        get => OutputFormat == OutputFormat.Aac ? _aacBitrate : _mp3Bitrate;
        set
        {
            // The combo box pushes 0 while its item list is being rebuilt; ignore values the format rejects.
            if (!AudioFormatRules.IsBitrateSupported(OutputFormat, value, Channels))
            {
                return;
            }

            if (OutputFormat == OutputFormat.Aac)
            {
                _aacBitrate = value;
            }
            else
            {
                _mp3Bitrate = value;
            }

            this.RaisePropertyChanged();
        }
    }

    public bool IsCompressedFormat
    {
        get => _isCompressedFormat;
        private set => this.RaiseAndSetIfChanged(ref _isCompressedFormat, value);
    }

    /// <summary>What the selected format accepts (shown under the format selector).</summary>
    public string FormatHint
    {
        get => _formatHint;
        private set => this.RaiseAndSetIfChanged(ref _formatHint, value);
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

    public bool EnableNoiseReduction
    {
        get => _enableNoiseReduction;
        set
        {
            this.RaiseAndSetIfChanged(ref _enableNoiseReduction, value);
            this.RaisePropertyChanged(nameof(UsesVoiceQualityProcessing));
        }
    }

    public bool AutoGainControl
    {
        get => _autoGainControl;
        set
        {
            this.RaiseAndSetIfChanged(ref _autoGainControl, value);
            this.RaisePropertyChanged(nameof(UsesVoiceQualityProcessing));
        }
    }

    /// <summary>True when the Voice Capture DSP is on, which limits the recording to voice quality.</summary>
    public bool UsesVoiceQualityProcessing => EnableNoiseReduction || AutoGainControl;

    public bool EnableNoiseGate
    {
        get => _enableNoiseGate;
        set => this.RaiseAndSetIfChanged(ref _enableNoiseGate, value);
    }

    /// <summary>Noise gate threshold in dBFS.</summary>
    public float NoiseGateThreshold
    {
        get => _noiseGateThreshold;
        set
        {
            this.RaiseAndSetIfChanged(ref _noiseGateThreshold,
                Math.Clamp(value, AudioSettings.MinNoiseGateThresholdDb, AudioSettings.MaxNoiseGateThresholdDb));
            this.RaisePropertyChanged(nameof(NoiseGateThresholdText));
        }
    }

    public string NoiseGateThresholdText =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{NoiseGateThreshold:0} dBFS");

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

        this.WhenAnyValue(x => x.OutputFormat)
            .Subscribe(ApplyFormatRules);

        // MP3 offers a different bitrate range for mono and stereo.
        this.WhenAnyValue(x => x.Channels)
            .Where(channels => channels > 0)
            .Subscribe(_ => ApplyBitrateRules());

        Apply(_settingsService.LoadSettings());

        // The theme service is the single source of truth for the theme in effect.
        IsLightTheme = _themeService.CurrentTheme == ThemeVariant.Second;
        UpdateStatus("Settings loaded");
    }

    private void Apply(AudioSettings settings)
    {
        _mp3Bitrate = settings.Mp3Bitrate;
        _aacBitrate = settings.AacBitrate;
        SampleRate = settings.SampleRate;
        BitsPerSample = settings.BitsPerSample;
        Channels = settings.Channels;
        IsLightTheme = settings.Theme == ThemeVariant.Second;
        KeepMicrophoneArmed = settings.KeepMicrophoneArmed;
        PreRollMilliseconds = settings.PreRollMilliseconds;
        EnableNoiseReduction = settings.EnableNoiseReduction;
        AutoGainControl = settings.AutoGainControl;
        EnableNoiseGate = settings.EnableNoiseGate;
        NoiseGateThreshold = settings.NoiseGateThreshold;

        // A format whose encoder is missing on this machine (e.g. settings copied from another PC) falls back to WAV.
        var format = AvailableOutputFormats.Contains(settings.OutputFormat) ? settings.OutputFormat : OutputFormat.Wav;
        if (format == OutputFormat)
        {
            ApplyFormatRules(format);
        }
        else
        {
            OutputFormat = format;
        }
    }

    /// <summary>
    /// Restricts the sample-rate / bit-depth / channel / bitrate choices to what <paramref name="format"/>
    /// accepts and moves the current values to the nearest allowed ones.
    /// </summary>
    private void ApplyFormatRules(OutputFormat format)
    {
        // Compute the coerced values first: rebuilding the lists makes the combo boxes push 0 back.
        int sampleRate = AudioFormatRules.Nearest(AudioFormatRules.SampleRates(format), SampleRate);
        int bits = AudioFormatRules.Nearest(AudioFormatRules.BitsPerSample(format), BitsPerSample);
        int channels = AudioFormatRules.Nearest(AudioFormatRules.Channels(format), Channels);

        Replace(AvailableSampleRates, AudioFormatRules.SampleRates(format));
        Replace(AvailableBitsPerSample, AudioFormatRules.BitsPerSample(format));
        Replace(AvailableChannels, AudioFormatRules.Channels(format));

        SampleRate = sampleRate;
        BitsPerSample = bits;
        Channels = channels;

        ApplyBitrateRules();
        IsCompressedFormat = AudioFormatRules.IsCompressed(format);
        FormatHint = format switch
        {
            OutputFormat.Mp3 => "MP3: 16-bit, 32 / 44.1 / 48 kHz; 48–128 kbps mono, 96–320 kbps stereo (Windows Media Foundation encoder).",
            OutputFormat.Aac => "AAC (.m4a): 16-bit, 44.1 / 48 kHz, 96 / 128 / 160 / 192 kbps only (Windows Media Foundation encoder).",
            _ => "WAV: uncompressed, any sample rate and bit depth."
        };
    }

    /// <summary>Bitrate choices for the current format and channel count; the current value moves to the nearest one.</summary>
    private void ApplyBitrateRules()
    {
        var bitrates = AudioFormatRules.BitratesKbps(OutputFormat, Channels);
        int current = OutputFormat == OutputFormat.Aac ? _aacBitrate : _mp3Bitrate;

        Replace(AvailableBitrates, bitrates);

        if (bitrates.Count > 0)
        {
            Bitrate = AudioFormatRules.Nearest(bitrates, current);
        }

        this.RaisePropertyChanged(nameof(Bitrate));
    }

    private static void Replace(ObservableCollection<int> target, IReadOnlyList<int> values)
    {
        if (target.SequenceEqual(values))
        {
            return;
        }

        target.Clear();
        foreach (int value in values)
        {
            target.Add(value);
        }
    }

    private void SaveSettings()
    {
        // Start from the stored settings so values without UI are preserved.
        var settings = _settingsService.LoadSettings();
        settings.SampleRate = SampleRate;
        settings.BitsPerSample = BitsPerSample;
        settings.Channels = Channels;
        settings.Theme = IsLightTheme ? ThemeVariant.Second : ThemeVariant.Main;
        settings.OutputFormat = OutputFormat;
        settings.Mp3Bitrate = _mp3Bitrate;
        settings.AacBitrate = _aacBitrate;
        settings.KeepMicrophoneArmed = KeepMicrophoneArmed;
        settings.PreRollMilliseconds = PreRollMilliseconds;
        settings.EnableNoiseReduction = EnableNoiseReduction;
        settings.AutoGainControl = AutoGainControl;
        settings.EnableNoiseGate = EnableNoiseGate;
        settings.NoiseGateThreshold = NoiseGateThreshold;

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
