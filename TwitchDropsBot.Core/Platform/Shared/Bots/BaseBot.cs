using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TwitchDropsBot.Core.Platform.Shared.Exceptions;
using TwitchDropsBot.Core.Platform.Shared.Services;
using TwitchDropsBot.Core.Platform.Shared.Settings;

namespace TwitchDropsBot.Core.Platform.Shared.Bots;

public abstract class BaseBot<TUser> where TUser : BotUser
{
    private const string AuthRequiredStatusMessage =
        "Account token is invalid or expired. Re-authenticate and press Reload.";

    private static readonly TimeSpan ErrorNotificationCooldown = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan ShortSwitchDelayMin = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ShortSwitchDelayMax = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan TransientDelayMin = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan TransientDelayMax = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan MaxTransientDelay = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan PausedPollInterval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan PausedTickInterval = TimeSpan.FromMinutes(5);

    private readonly Dictionary<string, DateTime> _lastErrorNotificationsUtc = new(StringComparer.Ordinal);
    private readonly object _errorNotificationLock = new();

    public TUser BotUser;
    public IOptionsMonitor<BotSettings> BotSettings;
    protected ILogger Logger;
    protected readonly NotificationService NotificationService;

    /// <summary>
    /// Cancellation token captured when the current run started. Derived bots should use this
    /// instead of reading <see cref="BotUser.CancellationTokenSource"/> on every loop iteration,
    /// so an old run keeps observing its own (cancelled) token while a reload prepares a new one.
    /// </summary>
    protected CancellationToken RunCancellationToken { get; private set; } = CancellationToken.None;

    public BaseBot(TUser user, ILogger logger, NotificationService notificationService, IOptionsMonitor<BotSettings> botSettings)
    {
        BotUser = user;
        BotSettings = botSettings;
        Logger = logger;
        NotificationService = notificationService;
    }

    public abstract List<String> GetUserFavoriteGames();
    
    protected Task Notify(string title, string message, string? image = null)
        => NotificationService.SendNotification(BotUser, title, message, image != null ? new Uri(image) : null!);

    protected Task NotifyError(string title, string message, string? image = null)
        => NotificationService.SendErrorNotification(BotUser, title, message, image);

    private static TimeSpan GetShortSwitchDelay()
    {
        var seconds = ShortSwitchDelayMin.TotalSeconds +
                      Random.Shared.NextDouble() * (ShortSwitchDelayMax - ShortSwitchDelayMin).TotalSeconds;
        return TimeSpan.FromSeconds(seconds);
    }

    private static TimeSpan GetTransientDelay(TimeSpan? retryAfter)
    {
        var seconds = TransientDelayMin.TotalSeconds +
                      Random.Shared.NextDouble() * (TransientDelayMax - TransientDelayMin).TotalSeconds;
        var delay = TimeSpan.FromSeconds(seconds);

        if (retryAfter is { } serverDelay && serverDelay > delay)
        {
            delay = serverDelay > MaxTransientDelay ? MaxTransientDelay : serverDelay;
        }

        return delay;
    }

    private bool TryReserveErrorNotification(string message, DateTime utcNow)
    {
        lock (_errorNotificationLock)
        {
            foreach (var expired in _lastErrorNotificationsUtc
                         .Where(pair => utcNow - pair.Value >= ErrorNotificationCooldown)
                         .Select(pair => pair.Key)
                         .ToList())
            {
                _lastErrorNotificationsUtc.Remove(expired);
            }

            if (_lastErrorNotificationsUtc.TryGetValue(message, out var lastSentUtc) &&
                utcNow - lastSentUtc < ErrorNotificationCooldown)
            {
                return false;
            }

            _lastErrorNotificationsUtc[message] = utcNow;
            return true;
        }
    }

    public async Task StartBot()
    {
        var token = BotUser.CancellationTokenSource?.Token ?? CancellationToken.None;
        RunCancellationToken = token;
        TimeSpan waitingTime = TimeSpan.FromSeconds(BotSettings.CurrentValue.WaitingSeconds);
        var authNotificationSent = false;

        try
        {
            while (!token.IsCancellationRequested)
            {
                var closedAfterError = false;

                try
                {
                    if (BotUser.IsPausedNow(BotSettings.CurrentValue, DateTime.Now))
                    {
                        BotUser.Close();
                        BotUser.RetryAtUtc = null;
                        BotUser.StatusMessage = BotUser.GetPauseReason(BotSettings.CurrentValue, DateTime.Now)
                                                ?? FarmSchedule.PausedReason;
                        BotUser.Status = BotStatus.Paused;
                        Logger.LogDebug("Bot for {Login} is paused ({Reason}).", BotUser.Login, BotUser.StatusMessage);

                        await WaitWhilePausedAsync(token);

                        if (token.IsCancellationRequested)
                        {
                            break;
                        }

                        BotUser.StatusMessage = null;
                        if (BotUser.Status == BotStatus.Paused)
                        {
                            BotUser.Status = BotStatus.Idle;
                        }

                        Logger.LogDebug("Bot for {Login} resumed.", BotUser.Login);
                    }

                    await StartAsync();
                    waitingTime = TimeSpan.FromSeconds(20);
                }
                catch (NoBroadcasterOrNoCampaignLeft ex)
                {
                    Logger.LogDebug(ex.Message);
                    Logger.LogDebug($"Waiting {BotSettings.CurrentValue.WaitingSeconds} seconds before trying again.");
                    waitingTime = TimeSpan.FromSeconds(BotSettings.CurrentValue.WaitingSeconds);
                }
                catch (StreamOffline ex)
                {
                    waitingTime = GetShortSwitchDelay();
                    Logger.LogDebug(ex.Message);
                    Logger.LogDebug("Waiting {Seconds:F1} seconds before switching...", waitingTime.TotalSeconds);
                }
                catch (WrongCategoryException ex)
                {
                    waitingTime = GetShortSwitchDelay();
                    Logger.LogDebug(ex.Message);
                    Logger.LogDebug("Waiting {Seconds:F1} seconds before switching...", waitingTime.TotalSeconds);
                }
                catch (CurrentDropSessionChanged ex)
                {
                    waitingTime = GetShortSwitchDelay();
                    Logger.LogDebug(ex.Message);
                    Logger.LogDebug("Waiting {Seconds:F1} seconds before switching...", waitingTime.TotalSeconds);
                }
                catch (TwitchTransientException ex)
                {
                    BotUser.Close();
                    closedAfterError = true;

                    waitingTime = GetTransientDelay(ex.RetryAfter);
                    BotUser.LastError = ex.Message;
                    BotUser.StatusMessage =
                        $"Twitch is temporarily unavailable: {ex.Message} Retrying in {(int)Math.Ceiling(waitingTime.TotalSeconds)}s.";
                    BotUser.RetryAtUtc = DateTime.UtcNow + waitingTime;
                    BotUser.Status = BotStatus.Error;
                    Logger.LogWarning("Twitch transient error for {Login}: {Message} Retrying in {Seconds:F1}s.",
                        BotUser.Login, ex.Message, waitingTime.TotalSeconds);
                }
                catch (TwitchAuthExpiredException ex)
                {
                    Logger.LogError(ex, "Twitch authentication failed for {Login}", BotUser.Login);

                    // Close the watch session and clear progress before marking the final AuthRequired state.
                    BotUser.Close();
                    BotUser.LastError = ex.Message;
                    BotUser.RetryAtUtc = null;
                    BotUser.StatusMessage = AuthRequiredStatusMessage;
                    BotUser.Status = BotStatus.AuthRequired;

                    if (!authNotificationSent)
                    {
                        authNotificationSent = true;

                        if (BotSettings.CurrentValue.NotifyOnAuth)
                        {
                            try
                            {
                                await NotifyError("AUTH REQUIRED", AuthRequiredStatusMessage);
                            }
                            catch (Exception notifyEx)
                            {
                                Logger.LogWarning(notifyEx,
                                    "Failed to send authentication notification for {Login}", BotUser.Login);
                            }
                        }
                    }

                    return;
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    Logger.LogDebug("Bot loop cancelled for {Login}", BotUser.Login);
                    break;
                }
                catch (System.Exception ex)
                {
                    BotUser.Close();
                    closedAfterError = true;

                    waitingTime = TimeSpan.FromSeconds(BotSettings.CurrentValue.WaitingSeconds);
                    BotUser.LastError = ex.Message;
                    BotUser.StatusMessage = $"Error: {ex.Message}";
                    BotUser.RetryAtUtc = DateTime.UtcNow + waitingTime;
                    BotUser.Status = BotStatus.Error;
                    Logger.LogError(ex, ex.Message);

                    if (BotSettings.CurrentValue.NotifyOnError &&
                        TryReserveErrorNotification(ex.Message, DateTime.UtcNow))
                    {
                        try
                        {
                            await NotifyError("ERROR", ex.Message);
                        }
                        catch (Exception notifyEx)
                        {
                            Logger.LogWarning(notifyEx, "Failed to send error notification for {Login}", BotUser.Login);
                        }
                    }
                }

                if (!closedAfterError)
                {
                    BotUser.Close();
                }

                await Task.Delay(waitingTime, token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            Logger.LogDebug("Bot loop cancelled for {Login}", BotUser.Login);
        }
        finally
        {
            if (BotUser.Status != BotStatus.AuthRequired)
            {
                BotUser.Close();
                BotUser.Status = BotStatus.Idle;
            }
        }
    }

    /// <summary>
    /// Called periodically while the bot is paused (for example to claim already earned drops).
    /// </summary>
    protected virtual Task OnPausedTickAsync() => Task.CompletedTask;

    private async Task WaitWhilePausedAsync(CancellationToken token)
    {
        var elapsedSinceTick = TimeSpan.Zero;

        while (!token.IsCancellationRequested && BotUser.IsPausedNow(BotSettings.CurrentValue, DateTime.Now))
        {
            var untilTick = PausedTickInterval - elapsedSinceTick;
            var delay = untilTick < PausedPollInterval ? untilTick : PausedPollInterval;

            if (delay > TimeSpan.Zero)
            {
                await Task.Delay(delay, token);
                elapsedSinceTick += delay;
            }

            if (elapsedSinceTick < PausedTickInterval || token.IsCancellationRequested)
            {
                continue;
            }

            elapsedSinceTick = TimeSpan.Zero;

            try
            {
                await OnPausedTickAsync();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch (TwitchAuthExpiredException)
            {
                throw;
            }
            catch (Exception ex)
            {
                Logger.LogWarning(ex, "Paused tick failed for {Login}", BotUser.Login);
            }
        }
    }

    protected abstract Task StartAsync();
}
