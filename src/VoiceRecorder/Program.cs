using System.Reflection;
using System.Runtime.InteropServices;
using Avalonia;
using ReactiveUI.Avalonia;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using VoiceRecorder.Extensions;
using VoiceRecorder.Logging;
using VoiceRecorder.Models;
using VoiceRecorder.Services;

namespace VoiceRecorder;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // The container (and with it the file logger) lives for the whole process and is disposed last,
        // after the Avalonia loop has ended, so shutdown errors are still logged.
        using var services = new ServiceCollection()
            .AddVoiceRecorder(AppPaths.CreateDefault())
            .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(Program));
        GlobalExceptionHandlers.Register(logger);

        var singleInstance = services.GetRequiredService<WindowsInstanceService>();
        if (!singleInstance.TryStart())
        {
            return 0;
        }

        string version = GetVersion();
        logger.ApplicationStarting(version, RuntimeInformation.OSDescription, RuntimeInformation.FrameworkDescription);

        try
        {
            return BuildAvaloniaApp(services, logger).StartWithClassicDesktopLifetime(args);
        }
        catch (Exception ex)
        {
            logger.ApplicationCrashed(ex);
            return 1;
        }
        finally
        {
            logger.ApplicationStopped();
        }
    }

    /// <summary>Entry point for the Avalonia designer: builds the app without services.</summary>
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace()
            .UseReactiveUI(_ => { });

    private static AppBuilder BuildAvaloniaApp(IServiceProvider services, ILogger logger)
        => AppBuilder.Configure(() => new App { Services = services })
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace()
            .UseReactiveUI(reactiveUi => reactiveUi.WithExceptionHandler(
                GlobalExceptionHandlers.CreateReactiveExceptionHandler(logger)));

    private static string GetVersion()
        => typeof(Program).Assembly
               .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
           ?? "unknown";
}
