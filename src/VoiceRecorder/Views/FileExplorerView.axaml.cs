using System.Diagnostics.CodeAnalysis;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using VoiceRecorder.Models;
using VoiceRecorder.ViewModels;

namespace VoiceRecorder.Views;

[SuppressMessage("Design", "CA1515:Consider making public types internal",
    Justification = "Window class used across assemblies")]
public partial class FileExplorerView : UserControl
{
    public FileExplorerView()
    {
        InitializeComponent();
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    /// <summary>Enter commits and Escape cancels the inline rename (KeyBinding cannot reach the row's data).</summary>
    private void OnRenameKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not TextBox { DataContext: AudioFileItem item }
            || DataContext is not FileExplorerViewModel viewModel)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Enter:
                viewModel.CommitRenameCommand.Execute(item).Subscribe(_ => { }, IgnoreCommandError);
                e.Handled = true;
                break;
            case Key.Escape:
                viewModel.CancelRenameCommand.Execute(item).Subscribe(_ => { }, IgnoreCommandError);
                e.Handled = true;
                break;
        }
    }

    // Command failures already reach ThrownExceptions and the global ReactiveUI handler, which logs them.
    private static void IgnoreCommandError(Exception exception) => _ = exception;

    /// <summary>Puts the caret in the rename box as soon as it appears, with the name selected.</summary>
    [SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "XAML event handler")]
    private void OnRenameBoxPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == IsVisibleProperty && e.NewValue is true && sender is TextBox box)
        {
            box.Focus();
            box.SelectAll();
        }
    }
}
