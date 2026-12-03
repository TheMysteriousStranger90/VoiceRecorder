using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using VoiceRecorder.Interfaces;

namespace VoiceRecorder.Services;

/// <summary><see cref="IShellService"/> over the Avalonia desktop lifetime. UI thread only.</summary>
internal sealed class AvaloniaShellService : IShellService
{
    private static IClassicDesktopStyleApplicationLifetime? Desktop =>
        Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;

    public void ShowMainWindow()
    {
        if (Desktop?.MainWindow is not { } window)
        {
            return;
        }

        window.Show();
        if (window.WindowState == WindowState.Minimized)
        {
            window.WindowState = WindowState.Normal;
        }

        window.Activate();
    }

    public void Shutdown() => Desktop?.Shutdown();
}
