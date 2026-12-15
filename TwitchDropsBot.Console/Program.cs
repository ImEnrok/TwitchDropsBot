using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Serilog;
using TwitchDropsBot.Console;
using TwitchDropsBot.Core.Platform.Shared.Factories.User;
using TwitchDropsBot.Core.Platform.Shared.Helpers;
using TwitchDropsBot.Core.Platform.Shared.Services.Extensions;
using TwitchDropsBot.Core.Platform.Shared.Settings;

ConsoleOptions options;
try
{
    options = ConsoleOptions.Parse(args);
}
catch (Exception ex) when (ex is ArgumentException or FormatException)
{
    System.Console.Error.WriteLine(ex.Message);
    System.Console.Error.WriteLine(ConsoleOptions.Usage);
    return 2;
}

if (options.ShowHelp)
{
    System.Console.WriteLine(ConsoleOptions.Usage);
    return 0;
}

Mutex? singleInstance = null;
string? mutexWarning = null;
try
{
    singleInstance = new Mutex(true, "TwitchDropsBot.SingleInstance", out var isNewInstance);
    if (!isNewInstance)
    {
        System.Console.Error.WriteLine("TwitchDropsBot is already running.");
        return 0;
    }
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
{
    // Containers running with an arbitrary UID can fail to create named system mutexes.
    mutexWarning = ex.Message;
}

try
{
    if (options.ListAccounts)
    {
        WriteMutexWarningToStderr(mutexWarning);
        var listConfigPath = ConfigPathHelper.GetConfigFilePath("config.json");
        return ConsoleCommands.ListAccounts(listConfigPath);
    }

    if (options.Doctor)
    {
        WriteMutexWarningToStderr(mutexWarning);
        var configDirectory = ConfigPathHelper.ResolveConfigDirectory(
            Environment.GetEnvironmentVariable(ConfigPathHelper.ConfigDirectoryEnvVar),
            Environment.GetEnvironmentVariable(ConfigPathHelper.InsideDockerEnvVar),
            AppContext.BaseDirectory);
        var doctorConfigPath = Path.Combine(configDirectory, "config.json");
        var doctorLogDirectory = ConfigPathHelper.ResolveLogsDirectory(
            Environment.GetEnvironmentVariable(ConfigPathHelper.LogsDirectoryEnvVar),
            AppContext.BaseDirectory);
        return ConsoleCommands.RunDoctor(doctorConfigPath, doctorLogDirectory);
    }

    var builder = new ConfigurationBuilder()
        .AddJsonFile("appsettings.json", false, true)
        .AddJsonFile("appsettings.Development.json", true, true);

    var configuration = builder.Build();

    var configFilePath = ConfigPathHelper.GetConfigFilePath("config.json"); // bot dynamic config
    var logDirectory = ConfigPathHelper.GetLogsDirectory();
    var systemLogPath = Path.Combine(logDirectory, "system-log.log");

    Log.Logger = new LoggerConfiguration()
        .ReadFrom.Configuration(configuration)
        .WriteTo.File(
            systemLogPath,
            rollingInterval: RollingInterval.Day,
            fileSizeLimitBytes: 10L * 1024 * 1024,
            rollOnFileSizeLimit: true,
            retainedFileCountLimit: 14)
        .CreateLogger();

    try
    {
        if (mutexWarning is not null)
            Log.Warning("Single-instance guard unavailable ({Message}); continuing without it.", mutexWarning);

        var settingsManager = new SettingsManager(configFilePath);
        settingsManager.Read(); // restores config.json from .bak when the main file is unreadable

        var botBuilder = new ConfigurationBuilder()
            .AddJsonFile(configFilePath, optional: false, reloadOnChange: true);

        var botConfiguration = botBuilder.Build();

        var services = new ServiceCollection();

        var uiVersion = TwitchDropsBot.Core.VersionHelper.GetUIVersion(Assembly.GetExecutingAssembly());
        var coreVersion = TwitchDropsBot.Core.VersionHelper.GetCoreVersion();
        var appTitle = $"TwitchDropsBot - Console: {uiVersion} | Core: {coreVersion}";
        Log.Information("Starting {Title}", appTitle);
        try
        {
            System.Console.Title = appTitle;
        }
        catch (Exception ex) when (ex is IOException or PlatformNotSupportedException or UnauthorizedAccessException)
        {
            // Console title is unavailable when stdout is redirected or the app runs headless.
        }

        services.AddLogging(
            loggingBuilder =>
                loggingBuilder.ClearProviders()
                    .AddSerilog(Log.Logger, dispose: true)
        );

        services.AddSingleton<IConfiguration>(configuration);
        services.Configure<BotSettings>(botConfiguration);
        services.AddSingleton<IOptionsChangeTokenSource<BotSettings>>(
            new ConfigurationChangeTokenSource<BotSettings>(Options.DefaultName, botConfiguration));

        services.AddBotService();
        services.AddTwitchService();
        services.AddKickService();

        services.AddSingleton(settingsManager);

        using var shutdownCts = new CancellationTokenSource();

        ConsoleCancelEventHandler cancelKeyHandler = (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            Log.Information("Shutdown requested (Ctrl+C).");
            shutdownCts.Cancel();
        };
        System.Console.CancelKeyPress += cancelKeyHandler;

        var signalRegistrations = new List<PosixSignalRegistration>();
        void RegisterShutdownSignal(PosixSignal signal)
        {
            try
            {
                var registration = PosixSignalRegistration.Create(signal, context =>
                {
                    context.Cancel = true;
                    Log.Information("Shutdown requested ({Signal}).", signal);
                    shutdownCts.Cancel();
                });
                signalRegistrations.Add(registration);
            }
            catch (Exception ex) when (ex is PlatformNotSupportedException or IOException or UnauthorizedAccessException or ArgumentException)
            {
                // Signal is not supported on this platform; Ctrl+C cancellation still works.
            }
        }

        RegisterShutdownSignal(PosixSignal.SIGTERM);
        RegisterShutdownSignal(PosixSignal.SIGINT);

        try
        {
            await using var provider = services.BuildServiceProvider();

            var start = new Start(
                provider.GetRequiredService<IOptionsMonitor<BotSettings>>(),
                provider.GetRequiredService<ILogger<Start>>(),
                provider.GetRequiredService<SettingsManager>(),
                provider.GetRequiredService<UserFactory>(),
                options
            );

            return await start.StartAsync(shutdownCts.Token);
        }
        finally
        {
            System.Console.CancelKeyPress -= cancelKeyHandler;
            foreach (var registration in signalRegistrations)
                registration.Dispose();
        }
    }
    finally
    {
        Log.CloseAndFlush();
    }
}
catch (Exception ex)
{
    try
    {
        Log.Error(ex, "Unhandled fatal error");
    }
    catch
    {
        // Logging must never hide the original error.
    }

    System.Console.Error.WriteLine($"Unhandled fatal error: {ex.Message}");
    Log.CloseAndFlush();
    return 1;
}
finally
{
    singleInstance?.Dispose();
}

static void WriteMutexWarningToStderr(string? warning)
{
    if (warning is not null)
    {
        System.Console.Error.WriteLine(
            $"Warning: single-instance guard unavailable ({warning}); continuing without it.");
    }
}
