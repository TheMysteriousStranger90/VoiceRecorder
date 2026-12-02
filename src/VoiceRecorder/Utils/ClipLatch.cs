namespace VoiceRecorder.Utils;

/// <summary>
/// Remembers that the input clipped and keeps reporting it for <c>hold</c>, so a single overloaded
/// buffer is still visible to the user instead of flashing for 100 ms.
/// </summary>
internal sealed class ClipLatch(TimeProvider timeProvider, TimeSpan hold)
{
    /// <summary>Peak amplitude treated as clipping (full scale, allowing for float rounding).</summary>
    public const float ClipThreshold = 0.999f;

    private DateTimeOffset? _lastClip;

    public bool IsClipping => _lastClip is { } last && timeProvider.GetUtcNow() - last < hold;

    /// <summary>Feeds the latest peak amplitude and returns whether the clip indicator should be on.</summary>
    public bool Update(float peak)
    {
        if (peak >= ClipThreshold)
        {
            _lastClip = timeProvider.GetUtcNow();
        }

        return IsClipping;
    }

    public void Reset() => _lastClip = null;
}
