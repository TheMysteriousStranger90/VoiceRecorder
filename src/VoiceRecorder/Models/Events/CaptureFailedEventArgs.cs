namespace VoiceRecorder.Models.Events;

/// <summary>Raised when the capture device stops unexpectedly (unplugged, disabled, format changed) or a write fails.</summary>
/// <param name="message">User-facing description of what happened.</param>
/// <param name="recordingSaved">True when a recording was in progress and has been finalized.</param>
internal sealed class CaptureFailedEventArgs(string message, bool recordingSaved) : EventArgs
{
    public string Message { get; } = message;

    public bool RecordingSaved { get; } = recordingSaved;
}
