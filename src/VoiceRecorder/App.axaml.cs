using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using VoiceRecorder.Interfaces;
using VoiceRecorder.Services;
using VoiceRecorder.Views;

namespace VoiceRecorder;

internal sealed class App : Application
{
    /// <summary>Set by <see cref="Program"/>; <c>null</c> when the XAML designer creates the app.</summary>
    public IServiceProvider? Services { get; init; }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (Services is not null && ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            GlobalExceptionHandlers.RegisterUiThread(Services.GetRequiredService<ILogger<App>>());
            desktop.MainWindow = Services.GetRequiredService<MainWindow>();

            // Created here (it needs the running Application); the container disposes it on exit.
            Services.GetRequiredService<TrayIconHost>();

            // A second start of the app shows this window, also when it is hidden in the tray.
            var shell = Services.GetRequiredService<IShellService>();
            var instance = Services.GetRequiredService<WindowsInstanceService>();
            instance.ShowRequested += (_, _) => Dispatcher.UIThread.Post(shell.ShowMainWindow);
            instance.ListenForShowRequests();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
