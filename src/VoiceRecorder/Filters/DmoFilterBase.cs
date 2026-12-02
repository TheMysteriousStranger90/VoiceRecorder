using System.Diagnostics.CodeAnalysis;
using CSCore;
using VoiceRecorder.Filters.Interfaces;

namespace VoiceRecorder.Filters;

[SuppressMessage("Design", "CA1515:Consider making public types internal",
    Justification = "Filter used across assemblies")]
public abstract class DmoFilterBase : IAudioFilter
{
    public abstract string Name { get; }
    public abstract string Description { get; }

    /// <summary>
    /// Wraps <paramref name="source"/> in the DMO effect, converting it to 16-bit stereo first when needed.
    /// Exceptions propagate: the caller decides whether to continue without the effect.
    /// </summary>
    public IWaveSource ApplyFilter(IWaveSource source)
    {
        ArgumentNullException.ThrowIfNull(source);

        var format = source.WaveFormat;
        IWaveSource compatibleSource = source;

        if (format.BitsPerSample != 16 && format.BitsPerSample != 32)
        {
            compatibleSource = source.ToSampleSource().ToWaveSource(16);
        }

        if (format.Channels == 1)
        {
            compatibleSource = compatibleSource.ToStereo();
        }

        return ApplyDmoEffect(compatibleSource);
    }

    protected abstract IWaveSource ApplyDmoEffect(IWaveSource source);
}
