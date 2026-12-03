using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using VoiceRecorder.Interfaces;
using VoiceRecorder.Models;
using VoiceRecorder.Services;
using VoiceRecorder.ViewModels;
using VoiceRecorder.Views;

namespace VoiceRecorder.Extensions;

internal static class ServiceCollectionExtensions
{
    /// <summary>The whole application graph; called once from <see cref="Program"/>.</summary>
    public static IServiceCollection AddVoiceRecorder(this IServiceCollection services, AppPaths paths)
    {
        services.AddSingleton(paths);
        services.AddSingleton(TimeProvider.System);
        services.AddAppLogging(paths);

        return services
            .AddServices()
            .AddViewModels()
            .AddViews();
    }

    private static IServiceCollection AddServices(this IServiceCollection services)
    {
        // One device enumerator and one recorder for the app's lifetime:
        // a recording keeps running while the user switches pages.
        services.AddSingleton<IAudioDevice, AudioDevice>();
        services.AddSingleton<IAudioRecorder, AudioRecorder>();

        // Scoped to a page (see IPageFactory): leaving the Files page stops and releases playback.
        services.AddScoped<IAudioPlayer, AudioPlayer>();

        services.AddSingleton<IAudioExportService, AudioExportService>();
        services.AddSingleton<IRecordingLibrary, RecordingLibrary>();
        services.AddSingleton<IFileDialogService, AvaloniaFileDialogService>();
        services.AddSingleton<IShellService, AvaloniaShellService>();
        services.AddSingleton<IGlobalHotkeyService, GlobalHotkeyService>();

        services.AddSingleton<IThemeService, ThemeService>();
        services.AddSingleton<ISettingsService, SettingsService>();
        services.AddSingleton<WindowsInstanceService>();
        services.AddSingleton<IPageFactory, PageFactory>();

        return services;
    }

    private static IServiceCollection AddViewModels(this IServiceCollection services)
    {
        services.AddSingleton<MainWindowViewModel>();
        services.AddSingleton<RecordingViewModel>();
        services.AddSingleton<TrayViewModel>();

        services.AddScoped<FileExplorerViewModel>();
        services.AddScoped<SettingsViewModel>();

        return services;
    }

    private static IServiceCollection AddViews(this IServiceCollection services)
    {
        // MainWindow keeps a public parameterless constructor for the XAML loader and designer,
        // so the DI constructor is internal and wired explicitly.
        services.AddSingleton(sp => new MainWindow(
            sp.GetRequiredService<MainWindowViewModel>(),
            sp.GetRequiredService<IThemeService>(),
            sp.GetRequiredService<IGlobalHotkeyService>(),
            sp.GetRequiredService<ILogger<MainWindow>>()));

        // The notification-area icon; resolved by App once Avalonia is running.
        services.AddSingleton(sp => new TrayIconHost(
            Avalonia.Application.Current ?? throw new InvalidOperationException("Avalonia is not running."),
            sp.GetRequiredService<TrayViewModel>()));

        return services;
    }
}
