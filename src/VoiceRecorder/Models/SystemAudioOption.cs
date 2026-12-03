using VoiceRecorder.Models.Enums;

namespace VoiceRecorder.Models;

/// <summary>An entry of the system audio ComboBox.</summary>
internal sealed record SystemAudioOption(SystemAudioMode Mode, string Label)
{
    public static IReadOnlyList<SystemAudioOption> All { get; } =
    [
        new(SystemAudioMode.Off, "Off (microphone only)"),
        new(SystemAudioMode.MixWithMicrophone, "Microphone + system audio"),
        new(SystemAudioMode.SystemOnly, "System audio only")
    ];

    public static SystemAudioOption For(SystemAudioMode mode) => All.FirstOrDefault(o => o.Mode == mode) ?? All[0];

    public override string ToString() => Label;
}
