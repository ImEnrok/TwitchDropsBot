using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TwitchDropsBot.Console.Platform;
using TwitchDropsBot.Console.Utils;
using TwitchDropsBot.Core.Platform.Kick.Bot;
using TwitchDropsBot.Core.Platform.Shared.Bots;
using TwitchDropsBot.Core.Platform.Shared.Factories.User;
using TwitchDropsBot.Core.Platform.Shared.Settings;
using TwitchDropsBot.Core.Platform.Twitch.Bot;

namespace TwitchDropsBot.Console;

public class Start
{
    private static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(15);

    private readonly IOptionsMonitor<BotSettings> _botSettings;
    private readonly ILogger<Start> logger;
    private readonly SettingsManager settingsManager;
    private readonly UserFactory _userFactory;
    private readonly ConsoleOptions options;
    private readonly List<BotUser> _trackedUsers = new();

    public Start(IOptionsMonitor<BotSettings> botSettings,
        ILogger<Start> logger,
        SettingsManager settingsManager,
        UserFactory userFactory,
        ConsoleOptions options)
    {
        _botSettings = botSettings;
        this.logger = logger;
        this.settingsManager = settingsManager;
        _userFactory = userFactory;
        this.options = options;
    }

    public async Task<int> StartAsync(CancellationToken shutdownToken = default)
    {
        if (ShouldAddAccount())
        {
            var addAccountExitCode = await HandleAccountAdditionAsync(shutdownToken);
            if (addAccountExitCode.HasValue)
                return addAccountExitCode.Value;
        }

        if (!await EnsureUsersExistAsync(shutdownToken))
        {
            WriteStatusSnapshotIfRequested();
            return 0;
        }

        return await StartBotsAsync(shutdownToken);
    }

    private bool ShouldAddAccount()
    {
        if (options.AddAccount)
            return true;

        var addAccountEnv = Environment.GetEnvironmentVariable("ADD_ACCOUNT");
        return string.Equals(addAccountEnv?.Trim(), "true", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsInteractive()
    {
        return !System.Console.IsInputRedirected;
    }

    /// <summary>
    /// Returns an exit code when the account addition flow should end the process,
    /// or null to continue with starting bots (interactive --add-account flow).
    /// </summary>
    private async Task<int?> HandleAccountAdditionAsync(CancellationToken ct)
    {
        if (options.Platform is not null)
        {
            var success = await AuthenticatePlatformAsync(options.Platform, ct);
            if (ct.IsCancellationRequested)
                return 0;
            return success ? 0 : 1;
        }

        if (!IsInteractive())
        {
            logger.LogError("Cannot ask for the account platform because stdin is redirected. Pass --platform twitch or --platform kick.");
            return 1;
        }

        while (!ct.IsCancellationRequested)
        {
            var response = await StartAuthInteractiveAsync(ct);
            if (response == -1 || ct.IsCancellationRequested)
                return 0;

            logger.LogInformation("Do you want to add another account? (Y/N)");

            try
            {
                var answer = UserInput.ReadInput(["y", "n"]);
                if (answer == "n")
                    break;
            }
            catch (Exception)
            {
                logger.LogInformation("No confirmation received; finishing account setup.");
                break;
            }
        }

        return ct.IsCancellationRequested ? 0 : null;
    }

    private async Task<bool> EnsureUsersExistAsync(CancellationToken ct)
    {
        while (HasNoUsers(_botSettings.CurrentValue))
        {
            if (!IsInteractive())
            {
                logger.LogWarning("No accounts configured. Add one with --add-account --platform twitch|kick or enable an account in config.json.");
                return false;
            }

            logger.LogInformation("No users found in the configuration file.");
            logger.LogInformation("Login process will start.");

            var response = await StartAuthInteractiveAsync(ct);
            if (response == -1 || ct.IsCancellationRequested)
                return false;
        }

        return true;
    }

    private async Task<int> StartBotsAsync(CancellationToken shutdownToken)
    {
        var currentSettings = _botSettings.CurrentValue;

        var uniqueTwitchUsers = AccountDeduplicator.SelectUnique(
            currentSettings.TwitchSettings.TwitchUsers.Where(u => u.Enabled),
            "twitch",
            u => u,
            message => logger.LogWarning("{Message}", message));

        var uniqueKickUsers = AccountDeduplicator.SelectUnique(
            currentSettings.KickSettings.KickUsers.Where(u => u.Enabled),
            "kick",
            u => u,
            message => logger.LogWarning("{Message}", message));

        _trackedUsers.Clear();

        foreach (var twitchUserSetting in uniqueTwitchUsers)
        {
            try
            {
                var user = _userFactory.CreateTwitchUser(twitchUserSetting);
                _trackedUsers.Add(user);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to create Twitch bot for account {Login}", twitchUserSetting.Login);
            }
        }

        foreach (var kickUserSettings in uniqueKickUsers)
        {
            try
            {
                var user = _userFactory.CreateKickUser(kickUserSettings);
                _trackedUsers.Add(user);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to create Kick bot for account {Login}", kickUserSettings.Login);
            }
        }

        if (_trackedUsers.Count == 0)
        {
            logger.LogWarning("No enabled accounts found. Add an account with --add-account or enable one in config.json.");
            WriteStatusSnapshotIfRequested();
            return 0;
        }

        StatusJsonWriter? statusWriter = null;
        if (!string.IsNullOrWhiteSpace(options.StatusJsonPath))
        {
            try
            {
                var statusPath = Path.GetFullPath(options.StatusJsonPath);
                statusWriter = new StatusJsonWriter(
                    statusPath,
                    () => _trackedUsers.ToList(),
                    logger,
                    StatusJsonWriter.DefaultInterval);
                statusWriter.Start();
                logger.LogInformation("Writing status JSON to {StatusPath}", statusPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                logger.LogWarning(ex, "Failed to start status JSON writer for {StatusPath}", options.StatusJsonPath);
                if (statusWriter is not null)
                {
                    await statusWriter.DisposeAsync();
                    statusWriter = null;
                }
            }
        }

        var delays = BotStartupStagger.CalculateDelays(_trackedUsers.Count, Random.Shared);
        var botTasks = new List<Task>(_trackedUsers.Count);

        try
        {
            for (var i = 0; i < _trackedUsers.Count; i++)
            {
                botTasks.Add(RunAccountAsync(_trackedUsers[i], delays[i], shutdownToken));
            }

            var allBots = Task.WhenAll(botTasks);
            if (!shutdownToken.CanBeCanceled)
            {
                await allBots;
                return 0;
            }

            var shutdownSignal = Task.Delay(Timeout.InfiniteTimeSpan, shutdownToken);
            await Task.WhenAny(allBots, shutdownSignal);

            if (!allBots.IsCompleted)
            {
                logger.LogInformation("Shutdown requested. Stopping {Count} account(s)...", _trackedUsers.Count);
                RequestStopAll();

                var completed = await Task.WhenAny(allBots, Task.Delay(ShutdownTimeout));
                if (completed != allBots)
                    logger.LogWarning("Timed out after {Seconds} seconds while waiting for accounts to stop.", ShutdownTimeout.TotalSeconds);
            }
            else
            {
                await allBots;
            }
        }
        catch (OperationCanceledException) when (shutdownToken.IsCancellationRequested)
        {
            RequestStopAll();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Bot runtime failed unexpectedly.");
            return 1;
        }
        finally
        {
            RequestStopAll();
            if (statusWriter is not null)
            {
                await statusWriter.DisposeAsync();
            }
        }

        return 0;
    }

    private async Task RunAccountAsync(BotUser user, TimeSpan delay, CancellationToken shutdownToken)
    {
        var platform = GetPlatform(user);
        try
        {
            if (delay > TimeSpan.Zero)
                await Task.Delay(delay, shutdownToken);

            shutdownToken.ThrowIfCancellationRequested();
            await user.StartBot();
        }
        catch (OperationCanceledException) when (shutdownToken.IsCancellationRequested)
        {
            logger.LogDebug("Startup cancelled for {Platform} account {Login}", platform, user.Login);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Bot task for {Platform} account {Login} stopped unexpectedly", platform, user.Login);
        }
    }

    private void RequestStopAll()
    {
        foreach (var user in _trackedUsers)
        {
            try
            {
                user.RequestStop();
            }
            catch (Exception ex)
            {
                logger.LogDebug(ex, "Failed to request stop for account {Login}", user.Login);
            }
        }
    }

    private void WriteStatusSnapshotIfRequested()
    {
        if (string.IsNullOrWhiteSpace(options.StatusJsonPath))
            return;

        try
        {
            var path = Path.GetFullPath(options.StatusJsonPath);
            var snapshot = BotStatusSnapshotBuilder.Build(Array.Empty<BotUser>(), DateTime.UtcNow);
            StatusSnapshotFile.WriteAtomic(path, BotStatusSnapshotBuilder.Serialize(snapshot));
            logger.LogInformation("Writing status JSON to {StatusPath}", path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            logger.LogWarning(ex, "Failed to write status JSON to {StatusPath}", options.StatusJsonPath);
        }
    }

    private static string GetPlatform(BotUser user)
    {
        return user switch
        {
            TwitchUser => "twitch",
            KickUser => "kick",
            _ => "unknown"
        };
    }

    private static bool HasNoUsers(BotSettings settings)
    {
        return settings.KickSettings.KickUsers.Count == 0 &&
               settings.TwitchSettings.TwitchUsers.Count == 0;
    }

    private async Task<int> StartAuthInteractiveAsync(CancellationToken ct)
    {
        logger.LogInformation("Which platform");
        logger.LogInformation("1. Twitch");
        logger.LogInformation("2. Kick");
        logger.LogInformation("3. Exit");

        try
        {
            var input = UserInput.ReadInput(["1", "2", "3"]);

            return input switch
            {
                "1" => await AuthenticatePlatformAsync("twitch", ct) ? 1 : 0,
                "2" => await AuthenticatePlatformAsync("kick", ct) ? 1 : 0,
                "3" => -1,
                _ => 0
            };
        }
        catch (OperationCanceledException)
        {
            return -1;
        }
        catch (Exception e)
        {
            logger.LogError(e, e.Message);
            return 0;
        }
    }

    private async Task<bool> AuthenticatePlatformAsync(string platform, CancellationToken ct)
    {
        try
        {
            return platform switch
            {
                "twitch" => await Twitch.AuthTwitchDeviceAsync(settingsManager, logger, ct),
                "kick" => await Kick.AuthKickDeviceAsync(logger, settingsManager, ct),
                _ => LogUnsupportedPlatform(platform)
            };
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            logger.LogInformation("Authentication cancelled.");
            return false;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Authentication failed for platform {Platform}.", platform);
            return false;
        }
    }

    private bool LogUnsupportedPlatform(string platform)
    {
        logger.LogError("Unsupported platform '{Platform}'. Use 'twitch' or 'kick'.", platform);
        return false;
    }
}
