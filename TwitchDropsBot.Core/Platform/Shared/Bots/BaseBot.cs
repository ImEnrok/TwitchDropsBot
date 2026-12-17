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

    private static readonly TimeSpan ShortSwitchDelayMin = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ShortSwitchDelayMax = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan TransientDelayMin = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan TransientDelayMax = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan MaxTransientDelay = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan PausedPollInterval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan PausedTickInterval = TimeSpan.FromMinutes(5);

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
                BotUser.NextCycleAt = null;
                BotUser.IdleReason = BotIdleReason.None;

                try
                {
                    if (BotUser.IsPausedNow(BotSettings.CurrentValue, DateTime.Now))
                    {
                        BotUser.Close();
                        BotUser.RetryAtUtc = null;
                        var pauseReason = BotUser.GetPauseReason(BotSettings.CurrentValue, DateTime.Now)
                                          ?? FarmSchedule.PausedReason;
                        BotUser.StatusMessage = pauseReason;
                        BotUser.IdleReason = BotIdleReasonText.FromPauseReason(pauseReason);
                        BotUser.Status = BotStatus.Paused;
                        Logger.LogDebug("Bot for {Login} is paused ({Reason}).", BotUser.Login, BotUser.StatusMessage);

                        await WaitWhilePausedAsync(token);

                        if (token.IsCancellationRequested)
                        {
                            BotUser.IdleReason = BotIdleReason.None;
                            break;
                        }

                        BotUser.StatusMessage = null;
                        BotUser.IdleReason = BotIdleReason.None;
                        if (BotUser.Status == BotStatus.Paused)
                        {
                            BotUser.Status = BotStatus.Idle;
                        }

                        Logger.LogDebug("Bot for {Login} resumed.", BotUser.Login);
                    }

                    await StartAsync();
                    BotUser.LastError = null;
                    BotUser.LastErrorAt = null;
                    BotUser.IdleReason = BotIdleReason.CycleFinished;
                    waitingTime = TimeSpan.FromSeconds(20);
                }
                catch (NoBroadcasterOrNoCampaignLeft ex)
                {
                    Logger.LogDebug(ex.Message);
                    Logger.LogDebug($"Waiting {BotSettings.CurrentValue.WaitingSeconds} seconds before trying again.");
                    waitingTime = TimeSpan.FromSeconds(BotSettings.CurrentValue.WaitingSeconds);
                    if (BotUser.IdleReason is BotIdleReason.None or BotIdleReason.CycleFinished)
                    {
                        BotUser.IdleReason = BotIdleReason.NothingToWatch;
                    }
                }
                catch (StreamOffline ex)
                {
                    waitingTime = GetShortSwitchDelay();
                    BotUser.IdleReason = BotIdleReason.StreamOffline;
                    Logger.LogDebug(ex.Message);
                    Logger.LogDebug("Waiting {Seconds:F1} seconds before switching...", waitingTime.TotalSeconds);
                }
                catch (WrongCategoryException ex)
                {
                    waitingTime = GetShortSwitchDelay();
                    BotUser.IdleReason = BotIdleReason.Switching;
                    Logger.LogDebug(ex.Message);
                    Logger.LogDebug("Waiting {Seconds:F1} seconds before switching...", waitingTime.TotalSeconds);
                }
                catch (CurrentDropSessionChanged ex)
                {
                    waitingTime = GetShortSwitchDelay();
                    if (BotUser.IsPausedNow(BotSettings.CurrentValue, DateTime.Now))
                    {
                        var pauseReason = BotUser.GetPauseReason(BotSettings.CurrentValue, DateTime.Now)
                                          ?? FarmSchedule.PausedReason;
                        BotUser.IdleReason = BotIdleReasonText.FromPauseReason(pauseReason);
                    }
                    else
                    {
                        BotUser.IdleReason = BotIdleReason.DropSessionChanged;
                    }

                    Logger.LogDebug(ex.Message);
                    Logger.LogDebug("Waiting {Seconds:F1} seconds before switching...", waitingTime.TotalSeconds);
                }
                catch (TwitchTransientException ex)
                {
                    BotUser.Close();
                    closedAfterError = true;

                    waitingTime = GetTransientDelay(ex.RetryAfter);
                    BotUser.LastError = ex.Message;
                    BotUser.LastErrorAt = DateTime.UtcNow;
                    BotUser.StatusMessage =
                        $"Twitch is temporarily unavailable: {ex.Message} Retrying in {(int)Math.Ceiling(waitingTime.TotalSeconds)}s.";
                    BotUser.RetryAtUtc = DateTime.UtcNow + waitingTime;
                    BotUser.IdleReason = BotIdleReason.Error;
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
                    BotUser.LastErrorAt = DateTime.UtcNow;
                    BotUser.RetryAtUtc = null;
                    BotUser.IdleReason = BotIdleReason.AuthRequired;
                    BotUser.StatusMessage = AuthRequiredStatusMessage;
                    BotUser.Status = BotStatus.AuthRequired;

                    if (!authNotificationSent)
                    {
                        authNotificationSent = true;

                        try
                        {
                            await NotificationService.SendAuthNotification(BotUser, AuthRequiredStatusMessage);
                        }
                        catch (Exception notifyEx)
                        {
                            Logger.LogWarning(
                                "Failed to send authentication notification for {Login} ({ErrorType}).",
                                BotUser.Login, notifyEx.GetType().Name);
                        }
                    }

                    return;
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    BotUser.IdleReason = BotIdleReason.None;
                    Logger.LogDebug("Bot loop cancelled for {Login}", BotUser.Login);
                    break;
                }
                catch (System.Exception ex)
                {
                    BotUser.Close();
                    closedAfterError = true;

                    waitingTime = TimeSpan.FromSeconds(BotSettings.CurrentValue.WaitingSeconds);
                    BotUser.LastError = ex.Message;
                    BotUser.LastErrorAt = DateTime.UtcNow;
                    var retryWait = BotErrorText.FormatRetryWait(waitingTime);
                    BotUser.StatusMessage = $"Error: {ex.Message}. Retrying in {retryWait}.";
                    BotUser.RetryAtUtc = DateTime.UtcNow + waitingTime;
                    BotUser.IdleReason = BotIdleReason.Error;
                    BotUser.Status = BotStatus.Error;
                    Logger.LogError(ex, "{Message}. Retrying in {RetryWait}.", ex.Message, retryWait);

                    try
                    {
                        await NotifyError("ERROR", $"{ex.Message}. Retrying in {retryWait}.");
                    }
                    catch (Exception notifyEx)
                    {
                        Logger.LogWarning(
                            "Failed to send error notification for {Login} ({ErrorType}).",
                            BotUser.Login, notifyEx.GetType().Name);
                    }
                }

                if (!closedAfterError)
                {
                    BotUser.Close();
                }

                BotUser.NextCycleAt = DateTime.UtcNow + waitingTime;
                await Task.Delay(waitingTime, token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            BotUser.IdleReason = BotIdleReason.None;
            Logger.LogDebug("Bot loop cancelled for {Login}", BotUser.Login);
        }
        finally
        {
            if (BotUser.Status != BotStatus.AuthRequired)
            {
                BotUser.Close();
                BotUser.Status = BotStatus.Idle;
                BotUser.NextCycleAt = null;
                BotUser.IdleReason = BotIdleReason.None;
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
