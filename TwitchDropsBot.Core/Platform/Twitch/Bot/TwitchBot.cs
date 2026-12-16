using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TwitchDropsBot.Core.Platform.Shared.Bots;
using TwitchDropsBot.Core.Platform.Shared.Exceptions;
using TwitchDropsBot.Core.Platform.Shared.Helpers;
using TwitchDropsBot.Core.Platform.Shared.Services;
using TwitchDropsBot.Core.Platform.Shared.Settings;
using TwitchDropsBot.Core.Platform.Twitch.Models;
using TwitchDropsBot.Core.Platform.Twitch.Models.Abstractions;
using TwitchDropsBot.Core.Platform.Twitch.Models.Extensions;
using TwitchDropsBot.Core.Platform.Twitch.Services;
using TwitchDropsBot.Core.Platform.Twitch.Settings;
using TwitchDropsBot.Core.Platform.Twitch.Utils;

namespace TwitchDropsBot.Core.Platform.Twitch.Bot;

public class TwitchBot : BaseBot<TwitchUser>
{
    // Only way for now to get refresh settings for each run
    private TwitchSettings TwitchSettings
    {
        get
        {
            if (_botSettings is null)
            {
                throw new Exception("BotSettings is null");
            }

            return _botSettings.CurrentValue.TwitchSettings;
        }
    }

    private List<AbstractCampaign> finishedCampaigns;
    private IOptionsMonitor<BotSettings> _botSettings;
    private List<string> _gamesToCheck;
    private readonly Dictionary<string, DateTime> _failedRewardCodeModals = new();
    private readonly ClaimConfirmationTracker _unconfirmedDropClaims = new();
    private readonly SemaphoreSlim _inventoryClaimLock = new(1, 1);
    private readonly SemaphoreSlim _inventorySnapshotLock = new(1, 1);
    private readonly RewardHistoryStore _rewardHistoryStore;
    private readonly BotCooldownStore _cooldowns;

    public TwitchBot(
        TwitchUser user,
        ILogger logger,
        NotificationService notificationService,
        IOptionsMonitor<BotSettings> botSettings,
        RewardHistoryStore? historyStore = null,
        BotCooldownStore? cooldownStore = null
    ) : base(user, logger, notificationService, botSettings)
    {
        finishedCampaigns = new List<AbstractCampaign>();

        _botSettings = botSettings;
        _rewardHistoryStore = historyStore ?? new RewardHistoryStore();
        _cooldowns = cooldownStore ?? new BotCooldownStore();

        _gamesToCheck = new List<string>();
        LoadPersistedCooldowns();
    }

    private string CooldownKey(string kind, string value)
        => $"{BotUser.Login ?? "account"}|{kind}|{value.Trim()}";

    private void LoadPersistedCooldowns()
    {
        try
        {
            _cooldowns.PruneExpired(DateTime.UtcNow, TimeSpan.FromDays(7));
            var login = BotUser.Login ?? "account";
            var seedPrefix = $"{login}|seed|";
            foreach (var pair in _cooldowns.GetWithPrefix(seedPrefix))
            {
                _seedFailures[pair.Key[seedPrefix.Length..]] = pair.Value;
            }

            var startPrefix = $"{login}|start|";
            foreach (var pair in _cooldowns.GetWithPrefix(startPrefix))
            {
                _campaignStartFailures[pair.Key[startPrefix.Length..]] = pair.Value;
            }
        }
        catch
        {
            // Cooldown persistence is best-effort; never fail bot construction.
        }
    }

    private void RecordRewardHistory(RewardHistoryEntry entry)
    {
        try
        {
            _rewardHistoryStore.Append(entry);
        }
        catch (Exception e)
        {
            // History persistence must never break claiming; never log reward code values.
            Logger.LogWarning(e, "Failed to record reward history for {ItemName}", entry.ItemName);
        }
    }

    public override List<String> GetUserFavoriteGames()
    {
        var user = GetCurrentUserSettings();
        if (user?.FavouriteGames is { Count: > 0 } userFavourites &&
            userFavourites.Any(game => !string.IsNullOrWhiteSpace(game)))
        {
            return userFavourites;
        }

        return _botSettings.CurrentValue?.FavouriteGames ?? new List<string>();
    }

    private BaseUserSettings? GetCurrentUserSettings()
    {
        var users = _botSettings.CurrentValue?.TwitchSettings?.TwitchUsers;
        if (users is null)
        {
            return null;
        }

        return users.FirstOrDefault(user => user is not null &&
            string.Equals(user.Id, BotUser.Id, StringComparison.Ordinal));
    }

    private List<string> GetUserAvoidGames()
    {
        var user = GetCurrentUserSettings();
        if (user?.AvoidGames is { Count: > 0 } userAvoidGames)
        {
            return userAvoidGames;
        }

        return _botSettings.CurrentValue?.AvoidGames ?? new List<string>();
    }

    private void UpdateAvailableCampaigns(IEnumerable<AbstractCampaign> campaigns)
    {
        BotUser.AvailableCampaigns = campaigns
            .Where(campaign => campaign is not null)
            .ToList();
        BotUser.AvailableCampaignsUpdatedAt = DateTime.UtcNow;
    }

    private void LogDeadlineBudgets(IEnumerable<AbstractCampaign> campaigns, Inventory? inventory, DateTime utcNow)
    {
        try
        {
            var parts = new List<string>();
            foreach (var campaign in campaigns)
            {
                var inProgress = inventory?.DropCampaignsInProgress?
                    .FirstOrDefault(candidate => candidate is not null && candidate.Id == campaign.Id);
                var budget = CampaignScheduling.EvaluateBudget(campaign, inProgress, utcNow);
                if (!budget.HasDeadline)
                {
                    parts.Add($"{campaign.Name}: no deadline, need {budget.RemainingMinutes}m");
                    continue;
                }

                parts.Add(
                    $"{campaign.Name}: ends {budget.EndAtUtc:u}, need {budget.RemainingMinutes}m, left {budget.Capacity.TotalMinutes:F0}m, slack {budget.Slack.TotalMinutes:F0}m{(budget.CanFinish ? string.Empty : " SKIP")}");
            }

            Logger.LogDebug("Deadline budgets: {budgets}", string.Join("; ", parts));
        }
        catch (Exception ex)
        {
            Logger.LogDebug(ex, "Failed to log deadline budgets");
        }
    }

    private void QueueNewCampaignNotification(AbstractCampaign? campaign)
    {
        if (campaign is null)
        {
            return;
        }

        var campaignName = campaign.Name ?? "Unknown Campaign";
        var gameName = campaign.Game?.DisplayName ?? campaign.Game?.Name ?? "Unknown Game";
        var campaignId = campaign.Id;
        var detailsUrl = (campaign as DropCampaign)?.DetailsURL;
        var login = BotUser.Login;

        // Fire-and-forget: notification delivery (up to 15s per channel) must never delay watch start.
        _ = Task.Run(async () =>
        {
            try
            {
                await NotificationService.SendNewCampaignNotification(
                    BotUser,
                    campaignName,
                    gameName,
                    campaignId,
                    detailsUrl).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Logger.LogWarning(
                    "Failed to send new campaign notification for {Login} ({ErrorType}).",
                    login, ex.GetType().Name);
            }
        });
    }

    protected override async Task OnPausedTickAsync()
    {
        try
        {
            await RefreshInventoryAsync(claimRewards: true);
        }
        catch (OperationCanceledException) when (RunCancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (TwitchAuthExpiredException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Failed to refresh inventory while paused for {Login}", BotUser.Login);
        }
    }

    protected override async Task StartAsync()
    {
        var isTokenValid = await TwitchAuthService.ValidateTokenAsync(BotUser.ClientSecret, RunCancellationToken);
        if (!isTokenValid)
        {
            throw new TwitchAuthExpiredException(
                "Twitch token is invalid or expired. Re-authenticate and press Reload.");
        }

        try
        {
            var profileImageUrl = await BotUser.TwitchRepository.FetchCurrentUserProfileImageUrlAsync();
            if (!string.IsNullOrWhiteSpace(profileImageUrl))
            {
                BotUser.ProfileImageUrl = profileImageUrl;
            }
        }
        catch (OperationCanceledException) when (RunCancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (TwitchAuthExpiredException)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Avatar is cosmetic: never fail the bot cycle because of it.
            Logger.LogDebug(ex, "Unable to fetch profile image for {Login}", BotUser.Login);
        }

        // New cycle starts: clear notes from the previous cycle now that selection is beginning.
        BotUser.BeginCycle();

        // Refresh data from the current settings so edits apply without restart.
        _gamesToCheck = GetUserFavoriteGames()
            .Where(game => !string.IsNullOrWhiteSpace(game))
            .Select(game => game.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        BotUser.FavouriteGames = _gamesToCheck;
        BotUser.AvoidGames = GetUserAvoidGames();

        BotUser.OnlyFavouriteGames = TwitchSettings.OnlyFavouriteGames;
        BotUser.OnlyConnectedAccounts = TwitchSettings.OnlyConnectedAccounts;

        // Get campaigns
        var thingsToWatch = await BotUser.TwitchRepository.FetchDropsAsync();
        var inventory = await BotUser.TwitchRepository.FetchInventoryDropsAsync();
        DateTime now = DateTime.Now;

        // Fallback for accounts where Twitch returns an empty drops dashboard
        // (ViewerDropsDashboard can be empty while Inventory still lists in-progress campaigns).
        if (inventory?.DropCampaignsInProgress is { Count: > 0 })
        {
            var existingCampaignIds = new HashSet<string>(thingsToWatch.Select(c => c.Id));
            var gameAliases = _botSettings.CurrentValue?.GameAliases;

            foreach (var inProgressCampaign in inventory.DropCampaignsInProgress)
            {
                if (inProgressCampaign is null ||
                    inProgressCampaign.Status != "ACTIVE" ||
                    existingCampaignIds.Contains(inProgressCampaign.Id))
                {
                    continue;
                }

                if (inProgressCampaign.Game is not null &&
                    GameNameMatcher.Matches(inProgressCampaign.Game, _gamesToCheck, gameAliases))
                {
                    inProgressCampaign.Game.IsFavorite = true;
                }

                thingsToWatch.Add(inProgressCampaign);
            }
        }

        // Campaigns without game information cannot be matched or watched safely.
        var nullGameCampaignList = thingsToWatch.Where(campaign => campaign is null || campaign.Game is null).ToList();
        var nullGameCampaigns = thingsToWatch.RemoveAll(campaign => campaign is null || campaign.Game is null);
        foreach (var nullGameCampaign in nullGameCampaignList)
        {
            if (nullGameCampaign is not null)
            {
                BotUser.NoteCampaign(nullGameCampaign, CampaignNoteKind.CategoryNotFound);
            }
        }

        if (nullGameCampaigns > 0)
        {
            Logger.LogInformation("Removing {count} campaign(s) with no game information...", nullGameCampaigns);
        }

        // First run after upgrade seeds currently known campaigns silently; later runs notify only
        // campaigns whose IDs have not been seen before (existing keys block repeats for 30 days).
        var knownCampaignIds = thingsToWatch
            .Where(campaign => campaign is not null && !string.IsNullOrWhiteSpace(campaign.Id))
            .Select(campaign => campaign.Id)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        NotificationService.EnsureExistingCampaignsSeeded(BotUser, knownCampaignIds);

        // Skip campaigns for games the user asked to avoid.
        if (BotUser.AvoidGames is { Count: > 0 } avoidGames)
        {
            var gameAliases = _botSettings.CurrentValue?.GameAliases;
            var avoidedCampaigns = thingsToWatch.RemoveAll(campaign =>
                GameNameMatcher.Matches(campaign?.Game, avoidGames, gameAliases));
            if (avoidedCampaigns > 0)
            {
                Logger.LogInformation("Removing {count} campaign(s) matching avoided games...", avoidedCampaigns);
                if (thingsToWatch.Count == 0)
                {
                    BotUser.IdleReason = BotIdleReason.NothingToWatch;
                }
            }
        }

        finishedCampaigns.RemoveAll(campaign =>
            campaign.EndAt.HasValue && campaign.EndAt.Value.ToLocalTime().AddHours(1) < now);

        Logger.LogInformation($"Removing {finishedCampaigns.Count} finished campaigns...");
        var finishedCampaignList = thingsToWatch
            .Where(campaign => finishedCampaigns.Any(finished => finished.Id == campaign.Id))
            .ToList();
        foreach (var finishedCampaign in finishedCampaignList)
        {
            BotUser.NoteCampaign(finishedCampaign, CampaignNoteKind.Completed);
        }

        thingsToWatch.RemoveAll(campaign => finishedCampaigns.Any(finished => finished.Id == campaign.Id));

        BotUser.Inventory = inventory;
        BotUser.Status = BotStatus.Seeking;
        BotUser.IdleReason = BotIdleReason.None;

        await CheckForClaim(inventory);
        await RefreshInventoryAsync(claimRewards: false);

        var seedAttempted = false;
        UpdateAvailableCampaigns(thingsToWatch);

        if (thingsToWatch.Count == 0)
        {
            seedAttempted = true;
            var seededCampaign = await TrySeedNewCampaignAsync();

            if (seededCampaign is not null)
            {
                thingsToWatch.Add(seededCampaign);
                UpdateAvailableCampaigns(thingsToWatch);
            }
            else
            {
                throw new NoBroadcasterOrNoCampaignLeft();
            }
        }

        if (BotUser.OnlyConnectedAccounts)
        {
            foreach (var dropCampaign in thingsToWatch.OfType<DropCampaign>())
            {
                if (!dropCampaign.CanReceiveRewards())
                {
                    BotUser.NoteCampaign(dropCampaign, CampaignNoteKind.NotConnected);
                }
            }

            thingsToWatch.RemoveAll(x =>
                x is DropCampaign dropCampaign && !dropCampaign.CanReceiveRewards());
        }

        if (BotUser.OnlyFavouriteGames)
        {
            thingsToWatch.RemoveAll(x => !x.Game?.IsFavorite ?? false);
        }

        // Assuming you have a list of favorite game names
        var favoriteGameNames = _gamesToCheck;
        var favouriteAliases = _botSettings.CurrentValue?.GameAliases;
        var nowUtc = DateTime.UtcNow;

        thingsToWatch = CampaignScheduling.OrderByPriority(
            thingsToWatch, favoriteGameNames, favouriteAliases, inventory, nowUtc);

        Logger.LogDebug("Priority queue: {names}",
            string.Join("; ", thingsToWatch.Select(c => $"{c.Name} [{(c.Game?.DisplayName ?? c.Game?.Name)}]")));
        LogDeadlineBudgets(thingsToWatch, inventory, nowUtc);

        var activeCampaignIds = inventory?.DropCampaignsInProgress?
            .Where(campaign => campaign is not null && !string.IsNullOrEmpty(campaign.Id))
            .Select(campaign => campaign.Id)
            .ToHashSet(StringComparer.Ordinal)
            ?? new HashSet<string>(StringComparer.Ordinal);

        var skipDiscoveryForDeadline = thingsToWatch.Any(campaign =>
        {
            var inProgress = inventory?.DropCampaignsInProgress?
                .FirstOrDefault(candidate => candidate is not null && candidate.Id == campaign.Id);
            var budget = CampaignScheduling.EvaluateBudget(campaign, inProgress, nowUtc);
            return budget.HasDeadline &&
                   budget.HasData &&
                   budget.RemainingMinutes > 0 &&
                   budget.CanFinish &&
                   budget.Slack < TimeSpan.FromMinutes(4);
        });

        if (skipDiscoveryForDeadline)
        {
            Logger.LogDebug("Skipping discovery/seeding before a campaign with a tight deadline.");
        }
        else
        {
            // Proactively look for new campaigns of favourite games that are not in the list yet.
            await TryDiscoverNewCampaignsAsync(thingsToWatch, activeCampaignIds);
        }

        // Discovery may append a newly seeded campaign; re-apply priority so it
        // is not stuck at the tail behind lower-priority campaigns.
        var afterDiscoveryUtc = DateTime.UtcNow;
        thingsToWatch = CampaignScheduling.OrderByPriority(
            thingsToWatch, favoriteGameNames, favouriteAliases, inventory, afterDiscoveryUtc);
        Logger.LogDebug("Priority queue after discovery: {names}",
            string.Join("; ", thingsToWatch.Select(c => $"{c.Name} [{(c.Game?.DisplayName ?? c.Game?.Name)}]")));
        LogDeadlineBudgets(thingsToWatch, inventory, afterDiscoveryUtc);

        UpdateAvailableCampaigns(thingsToWatch);
        foreach (var availableCampaign in thingsToWatch)
        {
            if (availableCampaign is not null)
            {
                QueueNewCampaignNotification(availableCampaign);
            }
        }

        TimeBasedDrop? timeBasedDrop = null;
        DropCurrentSession? dropCurrentSession = null;
        DropsRewardGroup? dropCurrentRewardGroup = null;
        User? broadcaster = null;
        AbstractCampaign? campaign = null;
        var startedCampaigns = 0;
        var selectionAttempts = 0;
        const int maxSelectionAttempts = 500;

        do
        {
            RunCancellationToken.ThrowIfCancellationRequested();
            selectionAttempts++;
            if (selectionAttempts > maxSelectionAttempts)
            {
                Logger.LogWarning("Stopped campaign selection after {Attempts} attempts to avoid an endless loop.",
                    maxSelectionAttempts);
                throw new NoBroadcasterOrNoCampaignLeft();
            }

            if (thingsToWatch.Count == 0)
            {
                if (seedAttempted)
                {
                    throw new NoBroadcasterOrNoCampaignLeft();
                }

                seedAttempted = true;
                var seededCampaign = await TrySeedNewCampaignAsync();

                if (seededCampaign is not null)
                {
                    thingsToWatch.Add(seededCampaign);
                    UpdateAvailableCampaigns(thingsToWatch);
                    QueueNewCampaignNotification(seededCampaign);
                }
                else
                {
                    throw new NoBroadcasterOrNoCampaignLeft();
                }
            }

            (campaign, broadcaster) = await SelectBroadcasterAsync(thingsToWatch, inventory);

            if (campaign is null)
            {
                Logger.LogInformation("No campaign found.");
                throw new NoBroadcasterOrNoCampaignLeft();
            }

            if (broadcaster is null)
            {
                Logger.LogInformation("No broadcaster found for this campaign.");
                thingsToWatch.Remove(campaign);
                continue;
            }


            /*
                dropCurrentSession = await CheckDropCurrentSession(broadcaster, campaign);

                if (dropCurrentSession is null)
                {
                    thingsToWatch.Remove(campaign);
                    continue;
                }

                if (dropCurrentSession.CurrentMinutesWatched > dropCurrentSession.RequiredMinutesWatched)
                {
                    Logger.LogInformation("CurrentMinutesWatched > requiredMinutesWatched, skipping");
                    thingsToWatch.Remove(campaign);
                    continue;
                }

                if (string.IsNullOrEmpty(dropCurrentSession.DropId))
                {
                    Logger.LogInformation("DropId is null or empty, skipping");
                    thingsToWatch.Remove(campaign);
                    continue;
                }

                if (dropCurrentSession.Channel.Id != broadcaster.Id)
                {
                    Logger.LogInformation(
                        $"DropCurrentSession found but not the right channel ({dropCurrentSession.Channel.Name} instead of {broadcaster.Login}), changing...");
                    dropCurrentSession = await BotUser.TwitchRepository.FetchCurrentSessionContextAsync(broadcaster);
                    if (dropCurrentSession is null)
                    {
                        Logger.LogInformation("Can't fetch new current drop session");
                        thingsToWatch.Remove(campaign);
                        continue;
                    }
                }

                timeBasedDrop = campaign.FindTimeBasedDrop(dropCurrentSession.DropId);
            */

            dropCurrentRewardGroup = await CheckDropProgress(broadcaster, campaign);

            if (dropCurrentRewardGroup is null)
            {
                // No progress on this campaign yet: it was never started on this account.
                // Start it by watching the broadcaster for a couple of minutes, then re-check.
                // If another queued campaign already has watch progress, prefer it first
                // instead of spending minutes on unregistered/completed campaigns.
                var anotherCampaignHasProgress = thingsToWatch.Any(other =>
                    other is not null &&
                    other.Id != campaign.Id &&
                    CampaignScheduling.HasWatchedProgress(inventory, other.Id));
                if (campaign is DropCampaign dropCampaign &&
                    dropCampaign.Self?.IsAccountConnected != false &&
                    startedCampaigns < 2 &&
                    !anotherCampaignHasProgress &&
                    !(_campaignStartFailures.TryGetValue(campaign.Id, out var lastStartFailure) &&
                      (DateTime.UtcNow - lastStartFailure).TotalMinutes < 60))
                {
                    startedCampaigns++;
                    dropCurrentRewardGroup = await TryStartCampaignAsync(broadcaster, campaign);
                }
            }

            if (dropCurrentRewardGroup is null)
            {
                var startFailedAt = DateTime.UtcNow;
                _campaignStartFailures[campaign.Id] = startFailedAt;
                _cooldowns.Set(CooldownKey("start", campaign.Id), startFailedAt);
                thingsToWatch.Remove(campaign);
                continue;
            }

            if (dropCurrentRewardGroup.Self?.CurrentMinutesWatched is int currentWatched &&
                dropCurrentRewardGroup.ProgressCriteria?.Requirements?.MinutesWatched is int requiredWatched &&
                currentWatched > requiredWatched)
            {
                Logger.LogInformation("CurrentMinutesWatched > requiredMinutesWatched, skipping");
                thingsToWatch.Remove(campaign);
                continue;
            }

            if (string.IsNullOrEmpty(dropCurrentRewardGroup.Id))
            {
                Logger.LogInformation("DropId is null or empty, skipping");
                thingsToWatch.Remove(campaign);
                continue;
            }

            timeBasedDrop = campaign.FindTimeBasedDrop(dropCurrentRewardGroup.Id);

            if (timeBasedDrop is null)
            {
                Logger.LogInformation("Time based drop not found, skipping");
                thingsToWatch.Remove(campaign);
                continue;
            }

            Logger.LogInformation($"Time based drops : {timeBasedDrop.Name}");
            // } while (timeBasedDrop is null || dropCurrentSession is null || broadcaster is null || campaign is null);
        } while (timeBasedDrop is null || dropCurrentRewardGroup is null || broadcaster is null || campaign is null);


        BotUser.CurrentTimeBasedDrop = timeBasedDrop;
        BotUser.CurrentCampaign = campaign;
        BotUser.CurrentBroadcaster = broadcaster;
        BotUser.CurrentDropCurrentSession = dropCurrentSession;
        BotUser.CheckingCampaign = null;
        BotUser.IdleReason = BotIdleReason.None;

        BotUser.Status = BotStatus.Watching;
        Logger.LogInformation(
            $"Current drop campaign: {campaign.Name} ({campaign.Game?.DisplayName}), watching {broadcaster.Login} | {broadcaster.Id}");
        try
        {
            await WatchStreamAsync(broadcaster, dropCurrentRewardGroup, campaign);
        }
        finally
        {
            await RefreshInventoryAsync(claimRewards: true);
        }

        Logger.LogDebug("Loop ended");
    }

    public async Task<InventoryRefreshResult> RefreshInventoryAsync(bool claimRewards = false)
    {
        var refreshLock = claimRewards ? _inventoryClaimLock : _inventorySnapshotLock;

        await refreshLock.WaitAsync();
        try
        {
            var inventory = await BotUser.TwitchRepository.FetchInventoryDropsAsync();
            if (inventory is null)
            {
                Logger.LogWarning("Inventory refresh returned null for {login}", BotUser.Login);
                return InventoryRefreshResult.Failed("Inventory refresh returned no data");
            }

            if (claimRewards)
            {
                await CheckForClaim(inventory);
                inventory = await BotUser.TwitchRepository.FetchInventoryDropsAsync() ?? inventory;
            }

            BotUser.Inventory = inventory;
            Logger.LogDebug("Inventory refreshed: {campaigns} campaigns, {drops} drops, {earned} earned",
                inventory.DropCampaignsInProgress?.Count ?? 0,
                inventory.DropCampaignsInProgress?.Where(c => c is not null).Sum(c => c.TimeBasedDrops?.Count ?? 0) ?? 0,
                inventory.EarnedDropRewards?.Edges?.Count ?? 0);
            return InventoryRefreshResult.Ok();
        }
        catch (OperationCanceledException) when (RunCancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (TwitchAuthExpiredException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Failed to refresh inventory");
            return InventoryRefreshResult.Failed(ex.Message);
        }
        finally
        {
            refreshLock.Release();
        }
    }

    // Seed a single campaign for the given favourite game: find a live stream with drops
    // enabled and watch it for a couple of minutes, so the campaign appears in the
    // Inventory and can be farmed normally afterwards.
    private async Task<AbstractCampaign?> TrySeedCampaignForGameAsync(string gameName)
    {
        RunCancellationToken.ThrowIfCancellationRequested();
        var normalizedGameName = gameName?.Trim() ?? string.Empty;

        if (string.IsNullOrEmpty(normalizedGameName))
        {
            return null;
        }

        try
        {
            var game = await BotUser.TwitchRepository.FetchGameByNameAsync(normalizedGameName);

            if (game is null || string.IsNullOrEmpty(game.Slug))
            {
                return null;
            }

            // Live streams with drops enabled for this game
            var directoryGame = await BotUser.TwitchRepository.FetchDirectoryPageGameAsync(game.Slug, true);

            var edges = directoryGame?.Streams?.Edges;

            if (edges is null || edges.Count == 0)
            {
                return null;
            }

            var topBroadcasters = edges
                .OrderByDescending(x => x.Node.ViewersCount)
                .Select(x => x.Node.Broadcaster)
                .Where(x => x is not null)
                .Take(3)
                .ToList();

            foreach (var broadcaster in topBroadcasters)
            {
                RunCancellationToken.ThrowIfCancellationRequested();

                try
                {
                    // Only seed channels that actually offer a watchable drop campaign
                    // to this account. DropChannelCampaignsProgress is per-viewer and
                    // includes campaigns that the channel highlight query omits.
                    var offeredCampaigns = await BotUser.TwitchRepository.FetchDropCampaignsProgressAsync(broadcaster);

                    if (offeredCampaigns is null ||
                        !offeredCampaigns.Any(CampaignScheduling.HasWatchableReward))
                    {
                        Logger.LogDebug(
                            "No seedable drop campaign on {broadcaster} ({gameName}), skipping channel",
                            broadcaster.Login, gameName);
                        continue;
                    }

                    Logger.LogInformation(
                        "Seeding a new campaign: watching {broadcaster} ({gameName})...",
                        broadcaster.Login, gameName);

                    for (var i = 0; i < 3; i++)
                    {
                        RunCancellationToken.ThrowIfCancellationRequested();
                        await WatchStreamWithRetryAsync(broadcaster, game);
                        await Task.Delay(TimeSpan.FromSeconds(35), RunCancellationToken);
                    }

                    RunCancellationToken.ThrowIfCancellationRequested();
                    BotUser.WatchManager.Close();
                    await Task.Delay(TimeSpan.FromSeconds(10), RunCancellationToken);

                    var inventory = await BotUser.TwitchRepository.FetchInventoryDropsAsync();

                    var seededAliases = _botSettings.CurrentValue?.GameAliases;
                    var seededCampaign = inventory?.DropCampaignsInProgress?.FirstOrDefault(campaign =>
                        campaign is not null &&
                        campaign.Status == "ACTIVE" &&
                        campaign.Game is not null &&
                        (string.Equals(campaign.Game.Slug, game.Slug, StringComparison.OrdinalIgnoreCase) ||
                         GameNameMatcher.Matches(campaign.Game, new[] { normalizedGameName }, seededAliases)));

                    if (seededCampaign is not null)
                    {
                        seededCampaign.Game!.IsFavorite = true;
                        Logger.LogInformation("New campaign seeded: {name} ({gameName})", seededCampaign.Name, normalizedGameName);
                        return seededCampaign;
                    }

                    // Watched this channel, but Twitch hasn't registered the campaign yet -
                    // it should show up in the Inventory within a few minutes.
                    var seedFailedAt = DateTime.UtcNow;
                    _seedFailures[normalizedGameName] = seedFailedAt;
                    _cooldowns.Set(CooldownKey("seed", normalizedGameName), seedFailedAt);
                    return null;
                }
                catch (StreamOffline)
                {
                    BotUser.WatchManager.Close();
                }
                catch (WrongCategoryException)
                {
                    BotUser.WatchManager.Close();
                }
            }
        }
        catch (OperationCanceledException) when (RunCancellationToken.IsCancellationRequested)
        {
            BotUser.WatchManager.Close();
            throw;
        }
        catch (TwitchAuthExpiredException)
        {
            BotUser.WatchManager.Close();
            throw;
        }
        catch (TwitchTransientException)
        {
            BotUser.WatchManager.Close();
            throw;
        }
        catch (Exception ex)
        {
            BotUser.WatchManager.Close();
            Logger.LogError(ex, "Failed to seed a campaign for {gameName}", normalizedGameName);
        }

        return null;
    }

    // When there is nothing to watch, try to seed campaigns for favourite games.
    private async Task<AbstractCampaign?> TrySeedNewCampaignAsync()
    {
        var seedingStartedAt = DateTime.UtcNow;
        var gamesToTry = CampaignScheduling.SelectFallbackSeedingGames(
            _gamesToCheck, _seedFailures, seedingStartedAt);

        foreach (var gameName in gamesToTry)
        {
            RunCancellationToken.ThrowIfCancellationRequested();

            if ((DateTime.UtcNow - seedingStartedAt).TotalMinutes > 6)
            {
                break;
            }

            var seededCampaign = await TrySeedCampaignForGameAsync(gameName);

            if (seededCampaign is not null)
            {
                return seededCampaign;
            }
        }

        return null;
    }

    private readonly Dictionary<string, DateTime> _discoveryGameChecks = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTime> _seedFailures = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTime> _campaignStartFailures = new();

    // Proactively look for new campaigns of favourite games that are not in the current
    // watch list yet (e.g. brand new campaigns never watched on this account). Checks at
    // most one game per 15 minutes and caps the time spent per call.
    private async Task TryDiscoverNewCampaignsAsync(
        List<AbstractCampaign> thingsToWatch,
        IReadOnlySet<string> activeCampaignIds)
    {
        var discoveryAliases = _botSettings.CurrentValue?.GameAliases;
        var now = DateTime.UtcNow;
        var missingGames = CampaignScheduling.SelectDiscoveryGames(
            _gamesToCheck, thingsToWatch, discoveryAliases, _discoveryGameChecks, _seedFailures, now, activeCampaignIds);

        var discoveryStartedAt = DateTime.UtcNow;

        foreach (var gameName in missingGames)
        {
            RunCancellationToken.ThrowIfCancellationRequested();
            var gameKey = gameName.Trim();

            if ((DateTime.UtcNow - discoveryStartedAt).TotalMinutes > 4)
            {
                break;
            }

            _discoveryGameChecks[gameKey] = DateTime.UtcNow;

            var seededCampaign = await TrySeedCampaignForGameAsync(gameName);

            if (seededCampaign is not null)
            {
                if (thingsToWatch.All(campaign => campaign.Id != seededCampaign.Id))
                {
                    thingsToWatch.Add(seededCampaign);
                }

                // Start watching the newly seeded campaign now instead of spending more
                // minutes probing other missing favourites first.
                break;
            }
        }
    }

    private async Task<DropCurrentSession?> CheckDropCurrentSession(User broadcaster,
        AbstractCampaign campaign)
    {
        var dropCurrentSession = await BotUser.TwitchRepository.FetchCurrentSessionContextAsync(broadcaster);

        if (dropCurrentSession is null)
        {
            Logger.LogInformation("No drop current session found, skipping");
            return null;
        }

        if (string.IsNullOrEmpty(dropCurrentSession.DropId) ||
            dropCurrentSession.CurrentMinutesWatched == dropCurrentSession.RequiredMinutesWatched)
        {
            await BotUser.WatchManager.FakeWatchAsync(broadcaster, campaign.Game,
                BotSettings.CurrentValue.AttemptToWatch);
            dropCurrentSession = await BotUser.TwitchRepository.FetchCurrentSessionContextAsync(broadcaster);
        }

        return dropCurrentSession;
    }

    private async Task<DropsCampaign?> FetchCampaignProgress(User broadcaster, AbstractCampaign campaign)
    {
        RunCancellationToken.ThrowIfCancellationRequested();

        try
        {
            var campaignsProgress = await BotUser.TwitchRepository.FetchDropCampaignsProgressAsync(broadcaster);
            return campaignsProgress?.FirstOrDefault(x => x is not null && x.Id == campaign.Id);
        }
        catch (OperationCanceledException) when (RunCancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (TwitchAuthExpiredException)
        {
            throw;
        }
        catch (TwitchTransientException)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Do not mask transport/GraphQL failures as "campaign has no progress"; treat them as transient
            // so the bot retries quickly instead of starting the campaign watch loop again.
            Logger.LogWarning("Failed to fetch campaign progress for {CampaignName} ({ErrorType}).",
                campaign.Name, ex.GetType().Name);
            throw new TwitchTransientException(
                $"Failed to fetch progress for campaign '{campaign.Name}': {ex.Message}", null, ex);
        }
    }

    private async Task<List<DropProgressInfo>> GetTwitchProgressListAsync(User broadcaster, AbstractCampaign campaign, DropsRewardGroup dropCurrentRewardGroup)
    {
        var list = new List<DropProgressInfo>();
        try
        {
            var campaignProgress = await FetchCampaignProgress(broadcaster, campaign);
            if (campaignProgress?.RewardGroups != null)
            {
                foreach (var group in campaignProgress.RewardGroups)
                {
                    if (group is null)
                    {
                        continue;
                    }

                    list.Add(new DropProgressInfo
                    {
                        Name = group.Name,
                        CurrentProgress = group.Self?.CurrentMinutesWatched ?? 0,
                        RequiredProgress = group.ProgressCriteria?.Requirements?.MinutesWatched ?? 0,
                        IsClaimed = group.Self?.Status == "CLAIMED",
                        IsActive = group.Id == dropCurrentRewardGroup.Id,
                        ImageUrl = group.Rewards?.FirstOrDefault()?.ThumbnailURL
                    });
                }
            }
        }
        catch (OperationCanceledException) when (RunCancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (TwitchAuthExpiredException)
        {
            throw;
        }
        catch (TwitchTransientException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Error getting Twitch progress list");
        }

        if (list.Count == 0)
        {
            list.Add(new DropProgressInfo
            {
                Name = dropCurrentRewardGroup.Name,
                CurrentProgress = dropCurrentRewardGroup.Self?.CurrentMinutesWatched ?? 0,
                RequiredProgress = dropCurrentRewardGroup.ProgressCriteria?.Requirements?.MinutesWatched ?? 0,
                IsClaimed = dropCurrentRewardGroup.Self?.Status == "CLAIMED",
                IsActive = true,
                ImageUrl = dropCurrentRewardGroup.Rewards?.FirstOrDefault()?.ThumbnailURL
            });
        }
        return list;
    }

    private async Task<DropsRewardGroup?> CheckDropProgress(User broadcaster, AbstractCampaign campaign)
    {
        var campaignProgress = await FetchCampaignProgress(broadcaster, campaign);
        if (campaignProgress?.RewardGroups is null) return null;

        //Remove every drop where
        var filteredCampaignProgress = campaignProgress.RewardGroups
            .Where(x => x is not null &&
                        x.Self is not null &&
                        x.ProgressCriteria?.Requirements?.MinutesWatched is int requiredMinutes &&
                        (x.Self.CurrentMinutesWatched ?? 0) < requiredMinutes)
            .OrderBy(x => x.ProgressCriteria!.Requirements!.MinutesWatched).ToList();

        return filteredCampaignProgress.FirstOrDefault();
    }

    // Start a campaign that has no progress on this account yet: watch the broadcaster
    // briefly so Twitch registers the campaign, then re-check its progress.
    private async Task<DropsRewardGroup?> TryStartCampaignAsync(User broadcaster, AbstractCampaign campaign)
    {
        RunCancellationToken.ThrowIfCancellationRequested();

        try
        {
            Logger.LogInformation(
                "Campaign {campaignName} has no progress yet - starting it by watching {broadcaster}...",
                campaign.Name, broadcaster.Login);

            for (var i = 0; i < 3; i++)
            {
                RunCancellationToken.ThrowIfCancellationRequested();
                await WatchStreamWithRetryAsync(broadcaster, campaign.Game);
                await Task.Delay(TimeSpan.FromSeconds(35), RunCancellationToken);
            }

            RunCancellationToken.ThrowIfCancellationRequested();
            BotUser.WatchManager.Close();
            await Task.Delay(TimeSpan.FromSeconds(10), RunCancellationToken);

            var rewardGroup = await CheckDropProgress(broadcaster, campaign);

            if (rewardGroup is null)
            {
                Logger.LogInformation(
                    "Campaign {campaignName} is still not registered on this account; will retry later",
                    campaign.Name);
            }

            return rewardGroup;
        }
        catch (OperationCanceledException) when (RunCancellationToken.IsCancellationRequested)
        {
            BotUser.WatchManager.Close();
            throw;
        }
        catch (TwitchAuthExpiredException)
        {
            BotUser.WatchManager.Close();
            throw;
        }
        catch (TwitchTransientException)
        {
            BotUser.WatchManager.Close();
            throw;
        }
        catch (StreamOffline ex)
        {
            BotUser.WatchManager.Close();
            Logger.LogInformation("Campaign {campaignName} could not be started: {Message}", campaign.Name, ex.Message);
            return null;
        }
        catch (WrongCategoryException ex)
        {
            BotUser.WatchManager.Close();
            Logger.LogInformation("Campaign {campaignName} could not be started: {Message}", campaign.Name, ex.Message);
            return null;
        }
        catch (CurrentDropSessionChanged)
        {
            BotUser.WatchManager.Close();
            Logger.LogInformation("Campaign {campaignName} session changed while starting", campaign.Name);
            return null;
        }
        catch (System.Exception ex)
        {
            BotUser.WatchManager.Close();
            Logger.LogError(ex, "Failed to start campaign {campaignName}", campaign.Name);
            return null;
        }
    }


    private async Task WatchStreamAsync(User broadcaster, DropCurrentSession dropCurrentSession,
        AbstractCampaign campaign,
        int? minutes = null)
    {
        var canary = new WatchStallCanary();
        var previousMinuteWatched = 0;
        var minuteWatched = dropCurrentSession.CurrentMinutesWatched;
        var requiredMinutesToWatch = dropCurrentSession.RequiredMinutesWatched;

        BotUser.CurrentMinutesWatched = minuteWatched;
        BotUser.RequiredMinutesWatched = requiredMinutesToWatch;
        canary.RecordProgress(minuteWatched, DateTime.UtcNow, dropCurrentSession.DropId);

        try
        {
            while (minuteWatched <
                   (minutes ?? requiredMinutesToWatch) ||
                   dropCurrentSession.RequiredMinutesWatched == 0) // While all the drops are not claimed
            {
                RunCancellationToken.ThrowIfCancellationRequested();
                ThrowIfPaused();

                await WatchStreamWithRetryAsync(broadcaster, campaign.Game);

                var newDropCurrentSession =
                    await BotUser.TwitchRepository.FetchCurrentSessionContextAsync(broadcaster);

                if (newDropCurrentSession is null)
                {
                    Logger.LogInformation("Can't fetch new current drop session");
                }
                else
                {
                    dropCurrentSession = newDropCurrentSession;
                }

                BotUser.CurrentDropCurrentSession = dropCurrentSession;
                BotUser.CurrentMinutesWatched = dropCurrentSession.CurrentMinutesWatched;
                BotUser.RequiredMinutesWatched = dropCurrentSession.RequiredMinutesWatched;

                minuteWatched = dropCurrentSession.CurrentMinutesWatched;
                requiredMinutesToWatch = dropCurrentSession.RequiredMinutesWatched;

                var now = DateTime.UtcNow;
                canary.RecordProgress(minuteWatched, now, dropCurrentSession.DropId);
                var stallAction = canary.Evaluate(now);

                if (stallAction == WatchStallAction.ResetSession)
                {
                    await HandleWatchStallResetAsync(broadcaster, campaign, canary);

                    var refreshedSession =
                        await BotUser.TwitchRepository.FetchCurrentSessionContextAsync(broadcaster);
                    if (refreshedSession is null)
                    {
                        Logger.LogInformation("Can't fetch new current drop session after resetting watch session");
                    }
                    else
                    {
                        dropCurrentSession = refreshedSession;
                        BotUser.CurrentDropCurrentSession = dropCurrentSession;
                        minuteWatched = dropCurrentSession.CurrentMinutesWatched;
                        requiredMinutesToWatch = dropCurrentSession.RequiredMinutesWatched;
                        BotUser.CurrentMinutesWatched = minuteWatched;
                        BotUser.RequiredMinutesWatched = requiredMinutesToWatch;
                        canary.RecordProgress(minuteWatched, DateTime.UtcNow, dropCurrentSession.DropId);
                    }

                    await RefreshInventoryAsync(claimRewards: false);
                    await WatchStreamWithRetryAsync(broadcaster, campaign.Game);
                }
                else if (stallAction == WatchStallAction.SwitchChannel)
                {
                    Logger.LogWarning(
                        "No drop progress for {Minutes} minute(s) while watching {Broadcaster}; switching to another campaign/channel.",
                        (int)canary.SwitchThreshold.TotalMinutes, broadcaster.Login);
                    BotUser.WatchManager.Close();
                    throw new CurrentDropSessionChanged();
                }

                if (string.IsNullOrEmpty(dropCurrentSession.DropId))
                {
                    if (requiredMinutesToWatch - previousMinuteWatched <= 2)
                    {
                        break;
                    }

                    Logger.LogInformation("No drop current session found");
                    // Check if the stream is still alive.

                    var broadcasterData = await BotUser.TwitchRepository.FetchStreamInformationAsync(broadcaster.Login);

                    if (broadcasterData is null)
                    {
                        Logger.LogWarning("No broadcaster data found for {Broadcaster}; switching session.",
                            broadcaster.Login);
                        BotUser.WatchManager.Close();
                        throw new CurrentDropSessionChanged();
                    }

                    if (!broadcasterData.IsLive())
                    {
                        BotUser.WatchManager.Close();
                        throw new StreamOffline();
                    }

                    BotUser.WatchManager.Close();
                    throw new CurrentDropSessionChanged();
                }

                previousMinuteWatched = minuteWatched;

                Logger.LogInformation(
                    $"Waiting 20 seconds... {minuteWatched}/{requiredMinutesToWatch} minutes watched.");

                await Task.Delay(TimeSpan.FromSeconds(20), RunCancellationToken);
            }
        }
        finally
        {
            BotUser.WatchManager.Close();
        }
    }

    private async Task WatchStreamAsync(User broadcaster, DropsRewardGroup dropCurrentRewardGroup,
        AbstractCampaign campaign,
        int? minutes = null)
    {
        var canary = new WatchStallCanary();
        var previousMinuteWatched = 0;
        var minuteWatched = dropCurrentRewardGroup.Self?.CurrentMinutesWatched;
        var requiredMinutesToWatch = dropCurrentRewardGroup.ProgressCriteria?.Requirements?.MinutesWatched;

        BotUser.CurrentMinutesWatched = minuteWatched;
        BotUser.RequiredMinutesWatched = requiredMinutesToWatch;

        if (minuteWatched.HasValue && requiredMinutesToWatch.HasValue)
        {
            var uniqueKey = $"twitch-{BotUser.Login}-{campaign.Id}";
            var itemImage = dropCurrentRewardGroup.Rewards?.FirstOrDefault()?.ThumbnailURL ?? campaign.Game?.BoxArtUrl ?? string.Empty;
            var dropsProgress = await GetTwitchProgressListAsync(broadcaster, campaign, dropCurrentRewardGroup);
            BotUser.CurrentDropsProgress = dropsProgress;
            await NotificationService.SendOrUpdateProgressNotification(
                BotUser,
                campaign.Game?.DisplayName ?? campaign.Game?.Name ?? "Unknown Game",
                campaign.Name ?? "Unknown Campaign",
                itemImage,
                dropsProgress,
                uniqueKey
            );
        }

        canary.RecordProgress(minuteWatched ?? 0, DateTime.UtcNow, dropCurrentRewardGroup.Id);

        try
        {
            while (minuteWatched <= requiredMinutesToWatch)
            {
                RunCancellationToken.ThrowIfCancellationRequested();
                ThrowIfPaused();

                await WatchStreamWithRetryAsync(broadcaster, campaign.Game);

                var newDropCurrentRewardGroup = await CheckDropProgress(broadcaster, campaign);

                if (newDropCurrentRewardGroup is null)
                {
                    Logger.LogInformation("No more campaign progress found");
                    break;
                }

                dropCurrentRewardGroup = newDropCurrentRewardGroup;
                minuteWatched = dropCurrentRewardGroup.Self?.CurrentMinutesWatched;
                requiredMinutesToWatch = dropCurrentRewardGroup.ProgressCriteria?.Requirements?.MinutesWatched ?? requiredMinutesToWatch;

                BotUser.CurrentMinutesWatched = minuteWatched;
                BotUser.RequiredMinutesWatched = requiredMinutesToWatch;

                var now = DateTime.UtcNow;
                canary.RecordProgress(minuteWatched ?? 0, now, dropCurrentRewardGroup.Id);
                var stallAction = canary.Evaluate(now);

                if (stallAction == WatchStallAction.ResetSession)
                {
                    await HandleWatchStallResetAsync(broadcaster, campaign, canary);

                    var refreshedProgress = await CheckDropProgress(broadcaster, campaign);
                    if (refreshedProgress is null)
                    {
                        Logger.LogInformation("No more campaign progress found after resetting the watch session");
                    }
                    else
                    {
                        dropCurrentRewardGroup = refreshedProgress;
                        minuteWatched = dropCurrentRewardGroup.Self?.CurrentMinutesWatched;
                        requiredMinutesToWatch = dropCurrentRewardGroup.ProgressCriteria?.Requirements?.MinutesWatched ?? requiredMinutesToWatch;
                        BotUser.CurrentMinutesWatched = minuteWatched;
                        BotUser.RequiredMinutesWatched = requiredMinutesToWatch;
                        canary.RecordProgress(minuteWatched ?? 0, DateTime.UtcNow, dropCurrentRewardGroup.Id);
                    }

                    await RefreshInventoryAsync(claimRewards: false);
                    await WatchStreamWithRetryAsync(broadcaster, campaign.Game);
                }
                else if (stallAction == WatchStallAction.SwitchChannel)
                {
                    Logger.LogWarning(
                        "No drop progress for {Minutes} minute(s) while watching {Broadcaster}; switching to another campaign/channel.",
                        (int)canary.SwitchThreshold.TotalMinutes, broadcaster.Login);
                    BotUser.WatchManager.Close();
                    throw new CurrentDropSessionChanged();
                }

                if (string.IsNullOrEmpty(dropCurrentRewardGroup.Id))
                {
                    if (requiredMinutesToWatch - previousMinuteWatched <= 2)
                    {
                        break;
                    }

                    Logger.LogInformation("No drop current session found");
                    // Check if the stream is still alive.

                    var broadcasterData = await BotUser.TwitchRepository.FetchStreamInformationAsync(broadcaster.Login);

                    if (broadcasterData is null)
                    {
                        Logger.LogWarning("No broadcaster data found for {Broadcaster}; switching session.",
                            broadcaster.Login);
                        BotUser.WatchManager.Close();
                        throw new CurrentDropSessionChanged();
                    }

                    if (!broadcasterData.IsLive())
                    {
                        BotUser.WatchManager.Close();
                        throw new StreamOffline();
                    }

                    BotUser.WatchManager.Close();
                    throw new CurrentDropSessionChanged();
                }

                if (minuteWatched is null)
                {
                    Logger.LogError("Minute watched is null");
                    BotUser.WatchManager.Close();
                    throw new InvalidOperationException("Minute watched is null");
                }

                previousMinuteWatched = minuteWatched.Value;

                Logger.LogInformation(
                    $"Waiting 60 seconds... {minuteWatched}/{requiredMinutesToWatch} minutes watched.");

                if (requiredMinutesToWatch.HasValue)
                {
                    var uniqueKey = $"twitch-{BotUser.Login}-{campaign.Id}";
                    var itemImage = dropCurrentRewardGroup.Rewards?.FirstOrDefault()?.ThumbnailURL ?? campaign.Game?.BoxArtUrl ?? string.Empty;
                    var dropsProgress = await GetTwitchProgressListAsync(broadcaster, campaign, dropCurrentRewardGroup);
                    BotUser.CurrentDropsProgress = dropsProgress;
                    await NotificationService.SendOrUpdateProgressNotification(
                        BotUser,
                        campaign.Game?.DisplayName ?? campaign.Game?.Name ?? "Unknown Game",
                        campaign.Name ?? "Unknown Campaign",
                        itemImage,
                        dropsProgress,
                        uniqueKey
                    );
                }

                await Task.Delay(TimeSpan.FromSeconds(60), RunCancellationToken);
            }
        }
        finally
        {
            BotUser.WatchManager.Close();
        }
    }

    private void ThrowIfPaused()
    {
        if (BotUser.IsPausedNow(BotSettings.CurrentValue, DateTime.Now))
        {
            BotUser.WatchManager.Close();
            throw new CurrentDropSessionChanged("Farming is paused; watch session closed.");
        }
    }

    private const int MaxWatchTransientAttempts = 4;

    private static readonly TimeSpan[] WatchTransientRetryDelays =
    {
        TimeSpan.FromSeconds(5),
        TimeSpan.FromSeconds(10),
        TimeSpan.FromSeconds(20),
    };

    private static bool IsTransientWatchException(Exception ex)
    {
        return ex is TwitchTransientException or HttpRequestException or TimeoutException or OperationCanceledException;
    }

    private static string DescribeWatchException(Exception ex)
    {
        return ex switch
        {
            TwitchTransientException transient => $"TwitchTransientException: {transient.Message}",
            HttpRequestException http when http.StatusCode is { } status => $"HttpRequestException HTTP {(int)status}",
            HttpRequestException => "HttpRequestException",
            OperationCanceledException => "OperationCanceledException (timeout)",
            _ => ex.GetType().Name,
        };
    }

    private async Task WatchStreamWithRetryAsync(User broadcaster, Game game)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await BotUser.WatchManager.WatchStreamAsync(broadcaster, game);
                return;
            }
            catch (OperationCanceledException) when (RunCancellationToken.IsCancellationRequested)
            {
                BotUser.WatchManager.Close();
                throw;
            }
            catch (TwitchAuthExpiredException)
            {
                BotUser.WatchManager.Close();
                throw;
            }
            catch (StreamOffline)
            {
                BotUser.WatchManager.Close();
                throw;
            }
            catch (WrongCategoryException)
            {
                BotUser.WatchManager.Close();
                throw;
            }
            catch (CurrentDropSessionChanged)
            {
                BotUser.WatchManager.Close();
                throw;
            }
            catch (Exception ex) when (IsTransientWatchException(ex))
            {
                BotUser.WatchManager.Close();

                if (attempt >= MaxWatchTransientAttempts)
                {
                    Logger.LogWarning(
                        "Watch request for {Broadcaster} failed transiently after {Attempts} attempt(s) ({Error}); giving up this watch cycle.",
                        broadcaster.Login, attempt, DescribeWatchException(ex));
                    throw new TwitchTransientException(
                        $"Watch request for {broadcaster.Login} failed after {attempt} attempts: {DescribeWatchException(ex)}",
                        retryAfter: (ex as TwitchTransientException)?.RetryAfter,
                        inner: ex);
                }

                var delay = WatchTransientRetryDelays[Math.Min(attempt - 1, WatchTransientRetryDelays.Length - 1)];
                Logger.LogWarning(
                    "Watch request for {Broadcaster} failed transiently (attempt {Attempt}/{MaxAttempts}, {Error}); retrying in {DelaySeconds:F0}s.",
                    broadcaster.Login, attempt, MaxWatchTransientAttempts, DescribeWatchException(ex), delay.TotalSeconds);
                await Task.Delay(delay, RunCancellationToken);
            }
            catch (Exception ex)
            {
                BotUser.WatchManager.Close();
                Logger.LogError("Watch request for {Broadcaster} failed unexpectedly ({ErrorType}).",
                    broadcaster.Login, ex.GetType().Name);
                throw;
            }
        }
    }

    private async Task HandleWatchStallResetAsync(User broadcaster, AbstractCampaign campaign, WatchStallCanary canary)
    {
        var stallMinutes = (int)Math.Round(canary.StallThreshold.TotalMinutes);
        Logger.LogWarning(
            "No drop progress for {Minutes} minute(s) while watching {Broadcaster} ({Campaign}); restarting the watch session.",
            stallMinutes, broadcaster.Login, campaign.Name);
        BotUser.WatchManager.Close();

        if (!canary.NotifyOnce())
        {
            return;
        }

        try
        {
            await NotificationService.SendStallNotification(
                BotUser,
                campaign.Id,
                campaign.Name ?? "Unknown Campaign",
                $"No progress for {stallMinutes} minutes while watching {broadcaster.Login} ({campaign.Name}). Restarting the watch session.");
        }
        catch (Exception ex)
        {
            Logger.LogWarning("Failed to send watch stall notification for {Login} ({ErrorType}).",
                BotUser.Login, ex.GetType().Name);
        }
    }

    private async Task<User?> ResolveValidatedChannelAsync(AbstractCampaign campaign, string? channelLogin)
    {
        RunCancellationToken.ThrowIfCancellationRequested();

        var login = channelLogin?.Trim();
        if (string.IsNullOrEmpty(login))
        {
            return null;
        }

        var broadcaster = await BotUser.TwitchRepository.FetchStreamInformationAsync(login);
        if (broadcaster is null || !broadcaster.IsLive() || !IsRightGameForCampaign(broadcaster, campaign))
        {
            return null;
        }

        if (!await ChannelOffersCampaignAsync(broadcaster, campaign))
        {
            return null;
        }

        return broadcaster;
    }

    private async Task<bool> ChannelOffersCampaignAsync(User broadcaster, AbstractCampaign campaign)
    {
        if (campaign is not DropCampaign)
        {
            return true;
        }

        var offeredCampaigns = await BotUser.TwitchRepository.FetchDropCampaignsProgressAsync(broadcaster);
        return offeredCampaigns is not null &&
               offeredCampaigns.Any(offered => offered is not null &&
                   string.Equals(offered.Id, campaign.Id, StringComparison.Ordinal));
    }

    private bool IsRightGameForCampaign(User broadcaster, AbstractCampaign campaign)
    {
        var campaignGame = campaign.Game;
        if (campaignGame is null)
        {
            return false;
        }

        var streamGame = broadcaster.BroadcastSettings?.Game;
        if (streamGame is null || string.IsNullOrWhiteSpace(streamGame.Id))
        {
            return false;
        }

        if (string.Equals(campaignGame.DisplayName?.Trim(), "Special Events", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (string.Equals(streamGame.Id, campaignGame.Id, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var streamGameNames = new[] { streamGame.DisplayName, streamGame.Name, streamGame.Slug }
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name!)
            .ToArray();
        return GameNameMatcher.Matches(campaignGame, streamGameNames, _botSettings.CurrentValue?.GameAliases);
    }

    private static List<string> CollectPreferredLogins(string manualChannel, IEnumerable<string>? preferredChannels)
    {
        var logins = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddLogin(string? rawLogin)
        {
            var login = rawLogin?.Trim();
            if (!string.IsNullOrEmpty(login) && seen.Add(login))
            {
                logins.Add(login);
            }
        }

        AddLogin(manualChannel);
        if (preferredChannels is not null)
        {
            foreach (var preferredChannel in preferredChannels)
            {
                AddLogin(preferredChannel);
            }
        }

        return logins;
    }

    private static List<string> OrderChannelNamesByPreference(IEnumerable<string?> channelNames,
        IEnumerable<string>? priorityLogins)
    {
        var names = new List<string>();
        var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var rawName in channelNames)
        {
            var name = rawName?.Trim();
            if (!string.IsNullOrEmpty(name) && seenNames.Add(name))
            {
                names.Add(name);
            }
        }

        if (names.Count == 0 || priorityLogins is null)
        {
            return names;
        }

        var ordered = new List<string>(names.Count);
        var added = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var rawPriority in priorityLogins)
        {
            var priority = rawPriority?.Trim();
            if (string.IsNullOrEmpty(priority))
            {
                continue;
            }

            foreach (var name in names)
            {
                if (string.Equals(name, priority, StringComparison.OrdinalIgnoreCase) && added.Add(name))
                {
                    ordered.Add(name);
                }
            }
        }

        foreach (var name in names)
        {
            if (added.Add(name))
            {
                ordered.Add(name);
            }
        }

        return ordered;
    }

    private async Task<(AbstractCampaign? campaign, User? broadcaster)> SelectBroadcasterAsync(
        List<AbstractCampaign> campaigns, Inventory inventory)
    {
        User? broadcaster = null;

        if (TwitchSettings.AvoidCampaign.Count > 0)
        {
            /*campaigns.RemoveAll(x =>
                TwitchSettings.AvoidCampaign.Contains(x.Game?.DisplayName ?? x.Game?.Name,
                    StringComparer.OrdinalIgnoreCase));
            */
            campaigns.RemoveAll(x =>
                TwitchSettings.AvoidCampaign.Contains(x.Name,
                    StringComparer.OrdinalIgnoreCase));
        }

        if (campaigns.Count == 0)
        {
            BotUser.CheckingCampaign = null;
            BotUser.IdleReason = BotIdleReason.NothingToWatch;
        }

        foreach (var campaign in campaigns.ToList())
        {
            RunCancellationToken.ThrowIfCancellationRequested();

            if (campaign is null)
            {
                campaigns.Remove(campaign!);
                continue;
            }

            BotUser.CheckingCampaign = campaign.Name;

            if (campaign.Game is null)
            {
                Logger.LogInformation("Removing campaign {campaignName} because game is null.", campaign.Name);
                BotUser.NoteCampaign(campaign, CampaignNoteKind.CategoryNotFound);
                campaigns.Remove(campaign);
                continue;
            }

            Logger.LogInformation("Checking {campaignGameDisplayName} ({campaignName})...",
                campaign.Game.DisplayName ?? campaign.Game.Name, campaign.Name);

            if (finishedCampaigns.Contains(campaign))
            {
                Logger.LogInformation("Campaign {campaignName} already completed from local list, skipping",
                    campaign.Name);
                BotUser.NoteCampaign(campaign, CampaignNoteKind.Completed);
                campaigns.Remove(campaign);
                continue;
            }

            var tempDropCampaign = await BotUser.TwitchRepository.FetchTimeBasedDropsAsync(campaign.Id);

            if (tempDropCampaign is not null)
            {
                campaign.TimeBasedDrops = tempDropCampaign.TimeBasedDrops ?? new List<TimeBasedDrop>();
                campaign.Game = tempDropCampaign.Game ?? campaign.Game;
                campaign.Allow = tempDropCampaign.Allow;
            }

            if (campaign.Game is null)
            {
                Logger.LogInformation("Removing campaign {campaignName} because game is null.", campaign.Name);
                BotUser.NoteCampaign(campaign, CampaignNoteKind.CategoryNotFound);
                campaigns.Remove(campaign);
                continue;
            }

            if (string.IsNullOrWhiteSpace(campaign.Game.Slug))
            {
                var gameName = campaign.Game.DisplayName ?? campaign.Game.Name;
                if (!string.IsNullOrWhiteSpace(gameName))
                {
                    var resolvedGame = await BotUser.TwitchRepository.FetchGameByNameAsync(gameName);
                    if (resolvedGame is not null && !string.IsNullOrWhiteSpace(resolvedGame.Slug))
                    {
                        campaign.Game.Slug = resolvedGame.Slug;
                        campaign.Game.Id ??= resolvedGame.Id;
                        if (string.IsNullOrWhiteSpace(campaign.Game.DisplayName))
                            campaign.Game.DisplayName = resolvedGame.DisplayName ?? campaign.Game.Name;
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(campaign.Game.Slug))
            {
                Logger.LogInformation("Removing campaign {campaignName} because game slug is missing.", campaign.Name);
                BotUser.NoteCampaign(campaign, CampaignNoteKind.CategoryNotFound);
                campaigns.Remove(campaign);
                continue;
            }

            if (campaign.TimeBasedDrops is null || campaign.TimeBasedDrops.Count == 0)
            {
                Logger.LogInformation("No time based drops available for this campaign ({campaignName}), skipping",
                    campaign.Name);
                BotUser.NoteCampaign(campaign, CampaignNoteKind.NoWatchableDrops);
                campaigns.Remove(campaign);
                continue;
            }

            try
            {
                var isCompleted = await campaign.IsCompleted(inventory, BotUser.TwitchRepository);
                if (isCompleted)
                {
                    Logger.LogInformation("Campaign {campaignName} already completed, skipping", campaign.Name);
                    BotUser.NoteCampaign(campaign, CampaignNoteKind.Completed);
                    finishedCampaigns.Add(campaign);
                    campaigns.Remove(campaign);
                    continue;
                }
            }
            catch (OperationCanceledException) when (RunCancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (TwitchAuthExpiredException)
            {
                throw;
            }
            catch (TwitchTransientException)
            {
                throw;
            }
            catch (System.Exception e)
            {
                Logger.LogError(e, e.Message);
            }

            var inProgressCampaign = inventory?.DropCampaignsInProgress?
                .FirstOrDefault(candidate => candidate is not null && candidate.Id == campaign.Id);
            var deadlineBudget = CampaignScheduling.EvaluateBudget(
                campaign, inProgressCampaign, DateTime.UtcNow);
            if (deadlineBudget.HasDeadline &&
                deadlineBudget.HasData &&
                deadlineBudget.RemainingMinutes > 0 &&
                !deadlineBudget.CanFinish)
            {
                Logger.LogInformation(
                    "Not enough time to watch this campaign ({campaign.Name}): needs {RemainingMinutes} min, {CapacityMinutes:F0} min left, skipping",
                    campaign.Name, deadlineBudget.RemainingMinutes, deadlineBudget.Capacity.TotalMinutes);
                BotUser.NoteCampaign(campaign, CampaignNoteKind.NotEnoughTime);
                BotUser.IdleReason = BotIdleReason.NotEnoughTime;
                // Do not persist as "finished" permanently: if the schedule or availability changes
                // while the campaign is still active, it may become feasible on a later cycle.
                campaigns.Remove(campaign);
                continue;
            }

            if (campaign is DropCampaign dropCampaign)
            {
                if (!dropCampaign.TimeBasedDrops.Any())
                {
                    Logger.LogInformation(
                        "No time based drops found for this campaign ({dropCampaign.Name}), skipping.",
                        dropCampaign.Name);
                    BotUser.NoteCampaign(dropCampaign, CampaignNoteKind.NoWatchableDrops);
                    campaigns.Remove(campaign);
                    continue;
                }
            }

            var userSettings = GetCurrentUserSettings();
            var manualChannel = userSettings?.ManualChannel?.Trim() ?? string.Empty;
            var preferredChannels = userSettings?.PreferredChannels ?? new List<string>();

            var channels = campaign.Allow?.Channels;
            var hasAllowlist = channels is { Count: > 0 } && channels.Count < 250;

            // An explicit manual channel wins when it is usable for this campaign.
            if (!string.IsNullOrEmpty(manualChannel))
            {
                if (hasAllowlist && !channels!.Any(channel => channel is not null &&
                        string.Equals(channel.Name?.Trim(), manualChannel, StringComparison.OrdinalIgnoreCase)))
                {
                    Logger.LogWarning(
                        "Manual channel {Channel} is not in the allowlist for campaign {Campaign}; falling back to automatic channel selection.",
                        manualChannel, campaign.Name);
                }
                else
                {
                    var manualBroadcaster = await ResolveValidatedChannelAsync(campaign, manualChannel);
                    if (manualBroadcaster is not null)
                    {
                        Logger.LogInformation("Using manual channel {Channel} for campaign {Campaign}",
                            manualBroadcaster.Login, campaign.Name);
                        return (campaign, manualBroadcaster);
                    }

                    Logger.LogWarning(
                        "Manual channel {Channel} is not available for campaign {Campaign} (offline, wrong game, or campaign not offered); falling back to automatic channel selection.",
                        manualChannel, campaign.Name);
                }
            }

            if (hasAllowlist)
            {
                var priorityLogins = new List<string>();
                if (!string.IsNullOrEmpty(manualChannel))
                {
                    priorityLogins.Add(manualChannel);
                }

                priorityLogins.AddRange(preferredChannels);

                var orderedChannelNames = OrderChannelNamesByPreference(
                    channels!.Select(channel => channel?.Name), priorityLogins);
                var channelGroups = orderedChannelNames.Chunk(10).ToList();

                for (var groupIndex = 0; groupIndex < channelGroups.Count; groupIndex++)
                {
                    RunCancellationToken.ThrowIfCancellationRequested();

                    var channelGroup = channelGroups[groupIndex];
                    var tempBroadcasters = await BotUser.TwitchRepository.FetchStreamInformationAsync(channelGroup);

                    if (tempBroadcasters is null)
                    {
                        continue;
                    }

                    var broadcastersByLogin = tempBroadcasters
                        .Where(tempBroadcaster => tempBroadcaster is not null &&
                                                  !string.IsNullOrWhiteSpace(tempBroadcaster.Login))
                        .GroupBy(tempBroadcaster => tempBroadcaster.Login!.Trim(), StringComparer.OrdinalIgnoreCase)
                        .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

                    // Pick the first channel in priority order that is live, has the right game
                    // and (for DropCampaigns) actually offers this campaign to the account.
                    User? tempBroadcaster = null;
                    foreach (var channelName in channelGroup)
                    {
                        RunCancellationToken.ThrowIfCancellationRequested();

                        if (!broadcastersByLogin.TryGetValue(channelName, out var candidate) ||
                            !candidate.IsLive() ||
                            !IsRightGameForCampaign(candidate, campaign))
                        {
                            continue;
                        }

                        if (!await ChannelOffersCampaignAsync(candidate, campaign))
                        {
                            continue;
                        }

                        tempBroadcaster = candidate;
                        break;
                    }

                    if (tempBroadcaster is null)
                    {
                        if (groupIndex == channelGroups.Count - 1)
                        {
                            if (_botSettings.CurrentValue.TwitchSettings.ForceTryWithTags)
                            {
                                Logger.LogInformation(
                                    "No live broadcaster found in this group of channels. Forcing with stream tags");
                            }
                            else
                            {
                                Logger.LogInformation(
                                    "No live broadcaster found in this group of channels. ({currentGroup}/{channelGroups.Count})",
                                    groupIndex + 1, channelGroups.Count);
                                BotUser.NoteCampaign(campaign, CampaignNoteKind.NoLiveChannel);
                                BotUser.IdleReason = BotIdleReason.NoLiveChannel;
                                return (campaign, tempBroadcaster);
                            }
                        }
                        else
                        {
                            Logger.LogInformation(
                                "No live broadcaster found in this group of channels. trying next group... ({currentGroup}/{channelGroups.Count})",
                                groupIndex + 1, channelGroups.Count);
                            await Task.Delay(TimeSpan.FromSeconds(2), RunCancellationToken);
                        }

                        continue;
                    }

                    broadcaster = tempBroadcaster;
                    return (campaign, broadcaster);
                }
            }
            else
            {
                // Campaigns without an allowlist: preferred channels are checked before the
                // directory because the directory list is not account-specific and may not
                // contain them. Manual was already tried above.
                var preferredLogins = CollectPreferredLogins(manualChannel, preferredChannels);
                foreach (var preferredLogin in preferredLogins)
                {
                    if (string.Equals(preferredLogin, manualChannel, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    var preferredBroadcaster = await ResolveValidatedChannelAsync(campaign, preferredLogin);
                    if (preferredBroadcaster is not null)
                    {
                        Logger.LogInformation("Using preferred channel {Channel} for campaign {Campaign}",
                            preferredBroadcaster.Login, campaign.Name);
                        return (campaign, preferredBroadcaster);
                    }

                    Logger.LogDebug(
                        "Preferred channel {Channel} is not available for campaign {Campaign}; trying other channels.",
                        preferredLogin, campaign.Name);
                }
            }

            // Search for channel that potentially have the drops
            var game = await BotUser.TwitchRepository.FetchDirectoryPageGameAsync(campaign.Game.Slug,
                campaign is DropCampaign);

            if (game is null)
            {
                Logger.LogInformation("No game found for slug {slug}; removing campaign {campaignName} from this cycle.",
                    campaign.Game.Slug, campaign.Name);
                BotUser.NoteCampaign(campaign, CampaignNoteKind.CategoryNotFound);
                campaigns.Remove(campaign);
                continue;
            }

            var directoryEdges = game.Streams?.Edges;
            if (directoryEdges is null)
            {
                Logger.LogInformation("No streams found for slug {slug}; removing campaign {campaignName} from this cycle.",
                    campaign.Game.Slug, campaign.Name);
                BotUser.NoteCampaign(campaign, CampaignNoteKind.NoLiveChannel);
                BotUser.IdleReason = BotIdleReason.NoLiveChannel;
                campaigns.Remove(campaign);
                continue;
            }

            // Order manual (if present) > preferred channels > viewer count.
            var directoryPreferredLogins = CollectPreferredLogins(manualChannel, preferredChannels);
            var loginRanks = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var priorityLogin in directoryPreferredLogins)
            {
                if (!loginRanks.ContainsKey(priorityLogin))
                {
                    loginRanks[priorityLogin] = loginRanks.Count;
                }
            }

            directoryEdges = directoryEdges
                .Where(x => x?.Node is not null)
                .OrderBy(x =>
                {
                    var login = x.Node!.Broadcaster?.Login?.Trim();
                    return login is not null && loginRanks.TryGetValue(login, out var rank)
                        ? rank
                        : int.MaxValue;
                })
                .ThenByDescending(x => x.Node!.ViewersCount)
                .ToList();
            game.Streams!.Edges = directoryEdges;

            // The directory's DROPS_ENABLED filter is not campaign-specific, so make sure
            // the chosen streamer actually offers this campaign to the account.
            if (campaign is DropCampaign)
            {
                foreach (var candidate in directoryEdges)
                {
                    RunCancellationToken.ThrowIfCancellationRequested();

                    var candidateBroadcaster = candidate.Node?.Broadcaster;

                    if (candidateBroadcaster is null)
                    {
                        continue;
                    }

                    if (await ChannelOffersCampaignAsync(candidateBroadcaster, campaign))
                    {
                        return (campaign, candidateBroadcaster);
                    }
                }

                Logger.LogInformation(
                    "No streamer currently offers campaign {campaignName}, skipping",
                    campaign.Name);

                BotUser.NoteCampaign(campaign, CampaignNoteKind.NoLiveChannel);
                BotUser.IdleReason = BotIdleReason.NoLiveChannel;
                return (campaign, null);
            }

            var edge = directoryEdges.FirstOrDefault();
            if (edge?.Node?.Broadcaster is not null)
            {
                broadcaster = edge.Node.Broadcaster;
            }
            else
            {
                BotUser.NoteCampaign(campaign, CampaignNoteKind.NoLiveChannel);
                BotUser.IdleReason = BotIdleReason.NoLiveChannel;
            }

            return (campaign, broadcaster);
        }

        BotUser.CheckingCampaign = null;
        return (null, null);
    }

    private sealed record DropClaimAttempt(DropCampaign Campaign, TimeBasedDrop Drop, ClaimDropRewardsPayload? Payload);

    private async Task CheckForClaim(Inventory? inventory)
    {
        var plan = InventoryClaimPlanner.Create(inventory);

        if (plan.SkippedDropCount > 0)
        {
            Logger.LogWarning(
                "Skipped {count} time based drop(s) with missing claim state while checking claims",
                plan.SkippedDropCount);
        }

        var claimAttempts = new List<DropClaimAttempt>();

        // For every timebased drop, check if it is claimed
        foreach (var claimableDrop in plan.Drops)
        {
            RunCancellationToken.ThrowIfCancellationRequested();

            var dropCampaignInProgress = claimableDrop.Campaign;
            var timeBasedDrop = claimableDrop.Drop;
            var dropSelf = timeBasedDrop.Self;

            if (dropSelf is null)
            {
                continue;
            }

            // Twitch refuses claims for unlinked games; campaigns that need no link are claimed as usual.
            if (!dropCampaignInProgress.CanReceiveRewards())
            {
                BotUser.NoteCampaign(dropCampaignInProgress, CampaignNoteKind.NotConnected);
                continue;
            }

            var dropInstanceId = dropSelf.DropInstanceID;
            if (string.IsNullOrWhiteSpace(dropInstanceId))
            {
                continue;
            }

            if (_unconfirmedDropClaims.IsUnconfirmed(dropInstanceId))
            {
                continue;
            }

            var benefit = timeBasedDrop.BenefitEdges?.FirstOrDefault()?.Benefit;
            var itemName = benefit?.Name ?? timeBasedDrop.Name ?? "Unknown item";
            var itemImage = benefit?.ImageAssetURL ?? dropCampaignInProgress.Game?.BoxArtUrl ?? string.Empty;

            try
            {
                var payload = await BotUser.TwitchRepository.ClaimDropAsync(dropInstanceId);
                claimAttempts.Add(new DropClaimAttempt(dropCampaignInProgress, timeBasedDrop, payload));
            }
            catch (OperationCanceledException) when (RunCancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (TwitchAuthExpiredException)
            {
                throw;
            }
            catch (Exception e)
            {
                Logger.LogError(e, $"Failed to claim drop {itemName} for campaign {dropCampaignInProgress.Name}.");
                var message = $"Can't claim {itemName} for the campaign {dropCampaignInProgress.Name}. Twitch API error or account not linked.";
                await NotifyError("CLAIM ERROR", message, itemImage);
            }
            finally
            {
                await Task.Delay(TimeSpan.FromSeconds(20), RunCancellationToken);
            }
        }

        if (claimAttempts.Count > 0)
        {
            await ConfirmDropClaimsAsync(claimAttempts);
        }

        foreach (var earnedDropReward in plan.EarnedRewards)
        {
            RunCancellationToken.ThrowIfCancellationRequested();

            var rewardId = earnedDropReward.Id;
            var item = earnedDropReward.Item;
            var campaign = earnedDropReward.Campaign;

            if (string.IsNullOrEmpty(rewardId) || item is null || campaign is null)
            {
                Logger.LogDebug("Skipping earned reward with missing id, item or campaign");
                continue;
            }

            if (_failedRewardCodeModals.TryGetValue(rewardId, out var failedTime))
            {
                if (DateTime.UtcNow - failedTime < TimeSpan.FromHours(8))
                {
                    continue;
                }
                _failedRewardCodeModals.Remove(rewardId);
            }

            if (item.DistributionType != DistributionType.CODE)
            {
                continue;
            }

            try
            {
                var rewardCampaignCode = await BotUser.TwitchRepository.RewardCodeModal(campaign.Id, rewardId);
                var rewardCode = rewardCampaignCode?.Value;
                if (string.IsNullOrWhiteSpace(rewardCode))
                {
                    throw new TwitchGraphQlException("RewardCodeModal",
                        new[] { "Reward code was empty in the response." });
                }

                Logger.LogInformation("Code rewarded for {ItemName}", item.Name);

                var gameName = campaign.Game?.DisplayName ?? campaign.Game?.Name ?? "Unknown Game";
                var itemName = item.Name ?? "Unknown Item";
                var itemImage = item.ThumbnailURL ?? campaign.Game?.BoxArtUrl ?? string.Empty;
                var campaignName = campaign.Name ?? "Unknown Campaign";
                var uniqueKey = $"twitch-{BotUser.Login}-{campaign.Id}";
                RecordRewardHistory(new RewardHistoryEntry
                {
                    TimestampUtc = DateTime.UtcNow,
                    Login = BotUser.Login ?? string.Empty,
                    GameName = gameName,
                    CampaignName = campaignName,
                    ItemName = itemName,
                    DropInstanceId = null,
                    Code = rewardCode,
                    Source = "reward_code",
                    ImageUrl = itemImage
                });
                await NotificationService.SendClaimNotification(BotUser, gameName, campaignName, itemName, itemImage, uniqueKey, rewardCode);
            }
            catch (OperationCanceledException) when (RunCancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (TwitchAuthExpiredException)
            {
                throw;
            }
            catch (TwitchTransientException)
            {
                throw;
            }
            catch (Exception e)
            {
                _failedRewardCodeModals[rewardId] = DateTime.UtcNow;
                var itemName = item.Name ?? "Unknown Item";
                var itemImage = item.ThumbnailURL ?? campaign.Game?.BoxArtUrl ?? string.Empty;
                Logger.LogError(e, $"Failed to fetch reward code for {itemName}. Skipping for 8 hours.");
                var message = $"Can't fetch reward code for {itemName}. Twitch API error. Claim skipped for 8 hours.";
                await NotifyError("CLAIM ERROR", message, itemImage);
            }
            finally
            {
                await Task.Delay(TimeSpan.FromSeconds(5), RunCancellationToken);
            }
        }
    }

    // Twitch can answer a claim without error and still not claim the drop (e.g. account not linked),
    // so a claim only counts once the inventory shows the drop claimed, or gone with its fully claimed campaign.
    private async Task ConfirmDropClaimsAsync(IReadOnlyList<DropClaimAttempt> claimAttempts)
    {
        RunCancellationToken.ThrowIfCancellationRequested();

        Inventory? refreshedInventory = null;
        try
        {
            refreshedInventory = await BotUser.TwitchRepository.FetchInventoryDropsAsync();
        }
        catch (OperationCanceledException) when (RunCancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (TwitchAuthExpiredException)
        {
            throw;
        }
        catch (Exception e)
        {
            Logger.LogError(e, "Failed to re-read inventory to confirm drop claims");
        }

        if (refreshedInventory is null)
        {
            Logger.LogWarning(
                "Can't re-read the inventory, {ClaimCount} drop claim(s) will be retried next cycle",
                claimAttempts.Count);
            return;
        }

        foreach (var attempt in claimAttempts)
        {
            RunCancellationToken.ThrowIfCancellationRequested();

            var dropCampaignInProgress = attempt.Campaign;
            var timeBasedDrop = attempt.Drop;
            var dropSelf = timeBasedDrop.Self;
            if (dropSelf is null)
            {
                continue;
            }

            var benefit = timeBasedDrop.BenefitEdges?.FirstOrDefault()?.Benefit;
            var itemName = benefit?.Name ?? timeBasedDrop.Name ?? "Unknown item";
            var itemImage = benefit?.ImageAssetURL ?? dropCampaignInProgress.Game?.BoxArtUrl ?? string.Empty;
            var dropInstanceId = dropSelf.DropInstanceID;

            if (!ClaimConfirmation.IsDropClaimConfirmed(refreshedInventory, dropCampaignInProgress, timeBasedDrop))
            {
                _unconfirmedDropClaims.MarkUnconfirmed(dropInstanceId);
                BotUser.NoteCampaign(dropCampaignInProgress, CampaignNoteKind.WatchedNotClaimed);
                Logger.LogWarning(
                    "Claim of {ItemName} for {CampaignName} was not confirmed (status {Status}, isUserAccountConnected {IsUserAccountConnected}). Skipping it for 8 hours.",
                    itemName, dropCampaignInProgress.Name, attempt.Payload?.Status, attempt.Payload?.IsUserAccountConnected);
                continue;
            }

            _unconfirmedDropClaims.MarkConfirmed(dropInstanceId);
            dropSelf.IsClaimed = true;
            var isLastDrop = dropCampaignInProgress.TimeBasedDrops
                ?.Where(d => d is not null)
                .All(d => d!.Self?.IsClaimed == true) ?? false;
            var gameName = dropCampaignInProgress.Game?.DisplayName ?? dropCampaignInProgress.Game?.Name ?? "Unknown Game";
            var uniqueKey = $"twitch-{BotUser.Login}-{dropCampaignInProgress.Id}";
            RecordRewardHistory(new RewardHistoryEntry
            {
                TimestampUtc = DateTime.UtcNow,
                Login = BotUser.Login ?? string.Empty,
                GameName = gameName,
                CampaignName = dropCampaignInProgress.Name ?? "Unknown Campaign",
                ItemName = itemName,
                DropInstanceId = dropInstanceId,
                Code = null,
                Source = "drop",
                ImageUrl = itemImage
            });
            Logger.LogInformation("Claimed {ItemName} for {CampaignName}", itemName, dropCampaignInProgress.Name);
            await NotificationService.SendClaimNotification(BotUser, gameName, dropCampaignInProgress.Name, itemName, itemImage, uniqueKey, isLastDrop: isLastDrop, dropInstanceId: dropInstanceId);
        }
    }
}
