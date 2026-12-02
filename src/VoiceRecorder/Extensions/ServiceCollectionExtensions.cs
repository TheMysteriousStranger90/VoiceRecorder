using Microsoft.Extensions.DependencyInjection;
using VoiceRecorder.Interfaces;
using VoiceRecorder.Models;
using VoiceRecorder.Services;
using VoiceRecorder.ViewModels;
using VoiceRecorder.Views;

namespace VoiceRecorder.Extensions;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddServices(this IServiceCollection services)
    {
        services.AddTransient<IAudioDevice, AudioDevice>();
        services.AddTransient<IAudioRecorder, AudioRecorder>();
        services.AddTransient<IAudioPlayer, AudioPlayer>();

        services.AddSingleton(AppPaths.CreateDefault());
        services.AddSingleton(TimeProvider.System);

        services.AddSingleton<IThemeService, ThemeService>();
        services.AddSingleton<ISettingsService, SettingsService>();

        if (Program.SingleInstance != null)
        {
            services.AddSingleton(Program.SingleInstance);
        }

        return services;
    }

    public static IServiceCollection AddViewModels(this IServiceCollection services)
    {
        services.AddTransient<MainWindowViewModel>();
        services.AddTransient<RecordingViewModel>();
        services.AddTransient<FileExplorerViewModel>();
        services.AddTransient<SettingsViewModel>();

        return services;
    }

    public static IServiceCollection AddViews(this IServiceCollection services)
    {
        services.AddSingleton<MainWindow>();

        return services;
    }
}
