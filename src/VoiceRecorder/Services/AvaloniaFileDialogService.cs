using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using VoiceRecorder.Interfaces;
using VoiceRecorder.Models.Enums;
using VoiceRecorder.Utils;

namespace VoiceRecorder.Services;

/// <summary>Save dialogs through the main window's <see cref="IStorageProvider"/>. Call on the UI thread.</summary>
internal sealed class AvaloniaFileDialogService : IFileDialogService
{
    public async Task<string?> PickSaveFileAsync(string suggestedFileName, string? startDirectory, OutputFormat format)
    {
        var window = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if (window is null)
        {
            return null;
        }

        var provider = window.StorageProvider;
        string extension = AudioFilePathHelper.GetExtensionForFormat(format);

        IStorageFolder? startFolder = startDirectory is null
            ? null
            : await provider.TryGetFolderFromPathAsync(startDirectory).ConfigureAwait(true);

        var file = await provider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export recording",
            SuggestedFileName = suggestedFileName,
            SuggestedStartLocation = startFolder,
            DefaultExtension = extension.TrimStart('.'),
            ShowOverwritePrompt = true,
            FileTypeChoices =
            [
                new FilePickerFileType($"{format.ToString().ToUpperInvariant()} audio") { Patterns = [$"*{extension}"] }
            ]
        }).ConfigureAwait(true);

        return file?.TryGetLocalPath();
    }
}
