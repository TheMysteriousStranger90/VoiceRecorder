using VoiceRecorder.Models.Enums;

namespace VoiceRecorder.Utils;

/// <summary>
/// What each output format accepts. Compressed formats follow the Media Foundation encoder documentation:
/// <list type="bullet">
/// <item>MP3 (learn.microsoft.com/windows/win32/medfound/mp3-audio-encoder): 16-bit PCM input only,
/// MPEG-1 sample rates 32 / 44.1 / 48 kHz, 32–320 kbps, mono or stereo.</item>
/// <item>AAC (learn.microsoft.com/windows/win32/medfound/aac-encoder): 16-bit, 44.1 / 48 kHz only,
/// 96 / 128 / 160 / 192 kbps only, LC profile.</item>
/// </list>
/// </summary>
internal static class AudioFormatRules
{
    private static readonly int[] WavSampleRates = [8000, 11025, 16000, 22050, 44100, 48000, 96000, 192000];
    private static readonly int[] Mp3SampleRates = [32000, 44100, 48000];
    private static readonly int[] AacSampleRates = [44100, 48000];

    private static readonly int[] WavBitsPerSample = [8, 16, 24, 32];
    private static readonly int[] CompressedBitsPerSample = [16];

    private static readonly int[] StandardChannels = [1, 2];

    // The documentation lists every MPEG-1 bitrate (32–320), but measuring the Windows MP3 encoder
    // (via CSCore) at 32 / 44.1 / 48 kHz shows it honours only 48–128 kbps for mono and 96–320 kbps
    // for stereo; other requests are silently clamped. Offer only what is actually produced.
    private static readonly int[] Mp3MonoBitratesKbps = [48, 56, 64, 80, 96, 112, 128];
    private static readonly int[] Mp3StereoBitratesKbps = [96, 112, 128, 160, 192, 224, 256, 320];
    private static readonly int[] Mp3AnyBitratesKbps = [48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320];
    private static readonly int[] AacBitratesKbps = [96, 128, 160, 192];

    public const int DefaultMp3BitrateKbps = 192;
    public const int DefaultAacBitrateKbps = 160;

    public static bool IsCompressed(OutputFormat format) => format is OutputFormat.Mp3 or OutputFormat.Aac;

    public static IReadOnlyList<int> SampleRates(OutputFormat format) => format switch
    {
        OutputFormat.Mp3 => Mp3SampleRates,
        OutputFormat.Aac => AacSampleRates,
        _ => WavSampleRates
    };

    public static IReadOnlyList<int> BitsPerSample(OutputFormat format) =>
        IsCompressed(format) ? CompressedBitsPerSample : WavBitsPerSample;

    public static IReadOnlyList<int> Channels(OutputFormat format) => StandardChannels;

    /// <summary>Allowed bitrates in kbps for any channel count; empty for uncompressed formats.</summary>
    public static IReadOnlyList<int> BitratesKbps(OutputFormat format) => format switch
    {
        OutputFormat.Mp3 => Mp3AnyBitratesKbps,
        OutputFormat.Aac => AacBitratesKbps,
        _ => []
    };

    /// <summary>Allowed bitrates in kbps for <paramref name="channels"/>; empty for uncompressed formats.</summary>
    public static IReadOnlyList<int> BitratesKbps(OutputFormat format, int channels) => format switch
    {
        OutputFormat.Mp3 => channels == 1 ? Mp3MonoBitratesKbps : Mp3StereoBitratesKbps,
        OutputFormat.Aac => AacBitratesKbps,
        _ => []
    };

    public static bool IsSupported(OutputFormat format, int sampleRate, int bitsPerSample, int channels) =>
        SampleRates(format).Contains(sampleRate)
        && BitsPerSample(format).Contains(bitsPerSample)
        && Channels(format).Contains(channels);

    /// <summary>Whether the bitrate is valid for the format with any channel count (used to validate stored values).</summary>
    public static bool IsBitrateSupported(OutputFormat format, int bitrateKbps) =>
        BitratesKbps(format).Contains(bitrateKbps);

    public static bool IsBitrateSupported(OutputFormat format, int bitrateKbps, int channels) =>
        BitratesKbps(format, channels).Contains(bitrateKbps);

    /// <summary>The allowed value closest to <paramref name="value"/> (ties go to the higher value).</summary>
    public static int Nearest(IReadOnlyList<int> allowed, int value)
    {
        ArgumentNullException.ThrowIfNull(allowed);
        if (allowed.Count == 0)
        {
            throw new ArgumentException("At least one allowed value is required.", nameof(allowed));
        }

        int best = allowed[0];
        foreach (int candidate in allowed)
        {
            int distance = Math.Abs(candidate - value);
            int bestDistance = Math.Abs(best - value);
            if (distance < bestDistance || (distance == bestDistance && candidate > best))
            {
                best = candidate;
            }
        }

        return best;
    }
}
