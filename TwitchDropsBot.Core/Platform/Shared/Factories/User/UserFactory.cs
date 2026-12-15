using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Core;
using TwitchDropsBot.Core.Platform.Kick.Bot;
using TwitchDropsBot.Core.Platform.Kick.Settings;
using TwitchDropsBot.Core.Platform.Shared.Serilog;
using TwitchDropsBot.Core.Platform.Shared.Settings;
using TwitchDropsBot.Core.Platform.Twitch.Bot;
using TwitchDropsBot.Core.Platform.Twitch.Settings;

namespace TwitchDropsBot.Core.Platform.Shared.Factories.User;

public class UserFactory
{
    private readonly IServiceProvider _serviceProvider;


    public UserFactory(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    private Microsoft.Extensions.Logging.ILogger CreateLogger(string platform, BaseUserSettings settings, UISink? uiSink = null)
    {
        var logDirectory = Path.Combine(AppContext.BaseDirectory, "logs");
        Directory.CreateDirectory(logDirectory);

        var safeLogin = SanitizeFileName(settings.Login);
        var logFilePath = Path.Combine(logDirectory, $"logs-{platform}-{safeLogin}.log");

        var serilogLogger = new LoggerConfiguration()
            .ReadFrom.Configuration(_serviceProvider.GetRequiredService<IConfiguration>())
            .WriteTo.File(
                logFilePath,
                rollingInterval: RollingInterval.Day,
                fileSizeLimitBytes: 10L * 1024 * 1024,
                rollOnFileSizeLimit: true,
                retainedFileCountLimit: 14)
            .Enrich.WithProperty("User", settings.Login)
            .Enrich.WithProperty("UserType", platform);

        if (uiSink is not null)
        {
            serilogLogger.WriteTo.Sink(uiSink);
        }
        
        var buildLogger = serilogLogger.CreateLogger();
        
        var loggerFactory = LoggerFactory.Create(builder =>
        {
            builder.ClearProviders();
            builder.AddSerilog(buildLogger, dispose: true);
        });
        
        return loggerFactory.CreateLogger($"{platform}-{settings.Login}");
    }

    internal static string SanitizeFileName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "unknown";
        }

        var invalidChars = Path.GetInvalidFileNameChars();
        var builder = new System.Text.StringBuilder(value.Length);

        foreach (var character in value)
        {
            builder.Append(Array.IndexOf(invalidChars, character) >= 0 ? '_' : character);
        }

        var sanitized = builder.ToString().Trim();
        if (string.IsNullOrEmpty(sanitized) || sanitized is "." or "..")
        {
            return "unknown";
        }

        return sanitized;
    }

    public TwitchUser CreateTwitchUser(TwitchUserSettings settings, bool addSink = false)
    {
        if (addSink)
        {
            UISink sink = new UISink();    
            var loggersink = CreateLogger(typeof(TwitchUser).Name, settings, sink);
            return ActivatorUtilities.CreateInstance<TwitchUser>(_serviceProvider, settings, loggersink, sink);

        }

        var logger = CreateLogger(typeof(TwitchUser).Name, settings);
        return ActivatorUtilities.CreateInstance<TwitchUser>(_serviceProvider, settings, logger);
    }

    public KickUser CreateKickUser(KickUserSettings settings)
    {
        var logger = CreateLogger(typeof(KickUser).Name, settings);
        return ActivatorUtilities.CreateInstance<KickUser>(_serviceProvider, settings, logger);
    }
}