using System.Diagnostics.CodeAnalysis;
using VoiceRecorder.Models.Enums;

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
    public int Mp3Bitrate { get; set; } = 192;

    // Not wired to the recorder yet; kept so existing settings.json files round-trip unchanged.
    public bool EnableNoiseReduction { get; set; }
    public bool AutoGainControl { get; set; }
    public float NoiseGateThreshold { get; set; } = -40f;

    /// <summary>
    /// Keep the microphone open while the app runs, so recording starts instantly.
    /// Avoids losing the first seconds on Bluetooth headsets (which switch to the hands-free profile
    /// when the microphone opens), at the cost of the Windows "microphone in use" indicator staying on.
    /// </summary>
    public bool KeepMicrophoneArmed { get; set; } = true;

    /// <summary>Audio captured before "Start" that is prepended to the recording (armed mode only).</summary>
    public int PreRollMilliseconds { get; set; } = 1000;

    public bool IsValid()
    {
        return SampleRate >= 1000 && SampleRate <= 200000 &&
               (BitsPerSample == 8 || BitsPerSample == 16 || BitsPerSample == 24 || BitsPerSample == 32) &&
               (Channels == 1 || Channels == 2) &&
               Mp3Bitrate >= 64 && Mp3Bitrate <= 320 &&
               PreRollMilliseconds >= 0 && PreRollMilliseconds <= MaxPreRollMilliseconds;
    }
}
