using System.Diagnostics.CodeAnalysis;

namespace VoiceRecorder.Models.Enums;

/// <summary>Whether a recording includes what the computer plays (WASAPI loopback of the default output).</summary>
[SuppressMessage("Design", "CA1515:Consider making public types internal",
    Justification = "Part of the public AudioSettings model")]
public enum SystemAudioMode
{
    /// <summary>Microphone only (default).</summary>
    Off,

    /// <summary>Microphone plus system audio, e.g. both sides of a call.</summary>
    MixWithMicrophone,

    /// <summary>System audio only; the microphone still runs as the recording clock but is muted.</summary>
    SystemOnly
}
