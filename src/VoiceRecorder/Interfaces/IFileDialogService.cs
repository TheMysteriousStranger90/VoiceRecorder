using VoiceRecorder.Models.Enums;

namespace VoiceRecorder.Interfaces;

/// <summary>Native file dialogs (UI boundary).</summary>
internal interface IFileDialogService
{
    /// <summary>Asks where to save a file of <paramref name="format"/>; returns the chosen local path or <c>null</c> when cancelled.</summary>
    Task<string?> PickSaveFileAsync(string suggestedFileName, string? startDirectory, OutputFormat format);
}
