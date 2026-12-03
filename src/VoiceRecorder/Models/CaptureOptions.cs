namespace VoiceRecorder.Models;

/// <summary>How the recorder holds the capture device.</summary>
/// <param name="KeepArmed">Open the microphone as soon as it is selected and keep it open between recordings.</param>
/// <param name="PreRollMilliseconds">Audio kept from before "Start" and prepended to the recording.</param>
internal sealed record CaptureOptions(bool KeepArmed, int PreRollMilliseconds)
{
    public static CaptureOptions FromSettings(AudioSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return new CaptureOptions(settings.KeepMicrophoneArmed, settings.PreRollMilliseconds);
    }
}
