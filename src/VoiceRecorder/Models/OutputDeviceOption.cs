namespace VoiceRecorder.Models;

/// <summary>An entry of the output device ComboBox; <see cref="Id"/> <c>null</c> is the Windows default output.</summary>
internal sealed record OutputDeviceOption(string? Id, string Name)
{
    public static OutputDeviceOption SystemDefault { get; } = new(null, "System default output");

    public override string ToString() => Name;
}
