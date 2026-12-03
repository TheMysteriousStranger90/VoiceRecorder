using System.Diagnostics.CodeAnalysis;
using VoiceRecorder.Models.Enums;
using VoiceRecorder.Utils;

namespace VoiceRecorder.Models;

[SuppressMessage("Design", "CA1515:Consider making public types internal",
    Justification = "Model used across assemblies")]
public sealed class AudioSettings
{
    public const int MaxPreRollMilliseconds = 3000;

    public int SampleRate { get; set; } = 44100;
    public int BitsPerSample { get; set; } = 16;
    public int Channels { get; set; } = 2;
    public ThemeVariant Theme { get; set; } = ThemeVariant.Main;
    public OutputFormat OutputFormat { get; set; } = OutputFormat.Wav;

    /// <summary>MP3 bitrate in kbps (see <see cref="AudioFormatRules.BitratesKbps"/>).</summary>
    public int Mp3Bitrate { get; set; } = AudioFormatRules.DefaultMp3BitrateKbps;

    /// <summary>AAC bitrate in kbps: the Media Foundation AAC encoder accepts only 96, 128, 160 or 192.</summary>
    public int AacBitrate { get; set; } = AudioFormatRules.DefaultAacBitrateKbps;

    public const float MinNoiseGateThresholdDb = -80f;
    public const float MaxNoiseGateThresholdDb = -10f;

    /// <summary>
    /// Noise suppression by the Windows Voice Capture DSP. Like <see cref="AutoGainControl"/>, it turns the
    /// signal into voice quality (mono, 22.05 kHz) before the output format is applied.
    /// </summary>
    public bool EnableNoiseReduction { get; set; }

    /// <summary>Automatic gain control by the Windows Voice Capture DSP (see <see cref="EnableNoiseReduction"/>).</summary>
    public bool AutoGainControl { get; set; }

    /// <summary>Silence the recording while the input stays below <see cref="NoiseGateThreshold"/>.</summary>
    public bool EnableNoiseGate { get; set; }

    /// <summary>Noise gate threshold in dBFS.</summary>
    public float NoiseGateThreshold { get; set; } = -40f;

    public bool UsesVoiceCaptureDsp => EnableNoiseReduction || AutoGainControl;

    /// <summary>
    /// Keep the microphone open while the app runs, so recording starts instantly.
    /// Avoids losing the first seconds on Bluetooth headsets (which switch to the hands-free profile
    /// when the microphone opens), at the cost of the Windows "microphone in use" indicator staying on.
    /// </summary>
    public bool KeepMicrophoneArmed { get; set; } = true;

    /// <summary>Audio captured before "Start" that is prepended to the recording (armed mode only).</summary>
    public int PreRollMilliseconds { get; set; } = 1000;

    public const double MinPlaybackSpeed = 0.5;
    public const double MaxPlaybackSpeed = 2.0;

    /// <summary>Core Audio ID of the playback device, or <c>null</c> for the Windows default output.</summary>
    public string? PlaybackDeviceId { get; set; }

    /// <summary>Playback speed of the Files page (pitch is preserved).</summary>
    public double PlaybackSpeed { get; set; } = 1.0;

    /// <summary>Record what the computer plays (loopback of the default output) with or instead of the microphone. Off by default.</summary>
    public SystemAudioMode SystemAudioMode { get; set; } = SystemAudioMode.Off;

    /// <summary>The window's close button hides the app to the notification area instead of exiting.</summary>
    public bool MinimizeToTrayOnClose { get; set; } = true;

    /// <summary>System-wide hotkeys that work while another app is focused or the window is hidden.</summary>
    public bool EnableGlobalHotkeys { get; set; } = true;

    /// <summary>Start/stop recording hotkey, e.g. "Ctrl+Alt+R"; empty for none (see <see cref="HotkeyGesture"/>).</summary>
    public string StartStopHotkey { get; set; } = HotkeyGesture.DefaultStartStop.ToString();

    /// <summary>Pause/resume recording hotkey; empty for none.</summary>
    public string PauseResumeHotkey { get; set; } = HotkeyGesture.DefaultPauseResume.ToString();

    /// <summary>Bitrate (kbps) for the selected compressed format, or 0 for WAV.</summary>
    public int BitrateKbpsForOutput => OutputFormat switch
    {
        OutputFormat.Mp3 => Mp3Bitrate,
        OutputFormat.Aac => AacBitrate,
        _ => 0
    };

    public bool IsValid()
    {
        bool basicRanges = SampleRate >= 1000 && SampleRate <= 200000 &&
                           (BitsPerSample == 8 || BitsPerSample == 16 || BitsPerSample == 24 || BitsPerSample == 32) &&
                           (Channels == 1 || Channels == 2) &&
                           AudioFormatRules.IsBitrateSupported(OutputFormat.Mp3, Mp3Bitrate) &&
                           AudioFormatRules.IsBitrateSupported(OutputFormat.Aac, AacBitrate) &&
                           PreRollMilliseconds >= 0 && PreRollMilliseconds <= MaxPreRollMilliseconds &&
                           NoiseGateThreshold >= MinNoiseGateThresholdDb && NoiseGateThreshold <= MaxNoiseGateThresholdDb &&
                           PlaybackSpeed >= MinPlaybackSpeed && PlaybackSpeed <= MaxPlaybackSpeed &&
                           HotkeyGesture.Validate(StartStopHotkey) is null &&
                           HotkeyGesture.Validate(PauseResumeHotkey) is null &&
                           Enum.IsDefined(SystemAudioMode);

        // Compressed formats are limited to what the Media Foundation encoders accept
        // (for MP3 the usable bitrate range also depends on mono/stereo).
        return basicRanges &&
               (!AudioFormatRules.IsCompressed(OutputFormat) ||
                (AudioFormatRules.IsSupported(OutputFormat, SampleRate, BitsPerSample, Channels) &&
                 AudioFormatRules.IsBitrateSupported(OutputFormat, BitrateKbpsForOutput, Channels)));
    }
}
