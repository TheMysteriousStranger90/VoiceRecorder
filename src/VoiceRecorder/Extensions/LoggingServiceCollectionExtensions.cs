using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Events;
using VoiceRecorder.Models;

namespace VoiceRecorder.Extensions;

internal static class LoggingServiceCollectionExtensions
{
    /// <summary>
    /// Lets testers raise the log level of a Release build without a rebuild,
    /// e.g. <c>AZIOVOICERECORDER_LOG_LEVEL=Debug</c>.
    /// </summary>
    public const string LogLevelEnvironmentVariable = "AZIOVOICERECORDER_LOG_LEVEL";

    private const string OutputTemplate =
        "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}";

    /// <summary>
    /// Wires <see cref="ILogger{TCategoryName}"/> to the Debug output and a daily rolling file in
    /// <see cref="AppPaths.LogsDirectory"/> (7 files kept). Application code only depends on ILogger.
    /// </summary>
    public static IServiceCollection AddAppLogging(this IServiceCollection services, AppPaths paths)
    {
        var minimumLevel = ResolveMinimumLevel();

        var fileLogger = new LoggerConfiguration()
            .MinimumLevel.Is(minimumLevel)
            .WriteTo.File(
                Path.Combine(paths.LogsDirectory, "AzioVoiceRecorder-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 7,
                fileSizeLimitBytes: 10 * 1024 * 1024,
                rollOnFileSizeLimit: true,
                // A second instance logs its hand-off to the running one into the same file.
                shared: true,
                outputTemplate: OutputTemplate,
                formatProvider: System.Globalization.CultureInfo.InvariantCulture)
            .CreateLogger();

        return services.AddLogging(builder => builder
            .ClearProviders()
            .SetMinimumLevel(ToMicrosoftLevel(minimumLevel))
            .AddDebug()
            .AddSerilog(fileLogger, dispose: true));
    }

    private static LogEventLevel ResolveMinimumLevel()
    {
        var configured = Environment.GetEnvironmentVariable(LogLevelEnvironmentVariable);
        if (Enum.TryParse<LogEventLevel>(configured, ignoreCase: true, out var level))
        {
            return level;
        }

#if DEBUG
        return LogEventLevel.Debug;
#else
        return LogEventLevel.Information;
#endif
    }

    private static LogLevel ToMicrosoftLevel(LogEventLevel level) => level switch
    {
        LogEventLevel.Verbose => LogLevel.Trace,
        LogEventLevel.Debug => LogLevel.Debug,
        LogEventLevel.Information => LogLevel.Information,
        LogEventLevel.Warning => LogLevel.Warning,
        LogEventLevel.Error => LogLevel.Error,
        _ => LogLevel.Critical
    };
}
