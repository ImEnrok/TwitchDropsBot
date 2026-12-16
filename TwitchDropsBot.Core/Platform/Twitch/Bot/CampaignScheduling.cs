using TwitchDropsBot.Core.Platform.Twitch.Models;
using TwitchDropsBot.Core.Platform.Twitch.Models.Abstractions;

namespace TwitchDropsBot.Core.Platform.Twitch.Bot;

public readonly record struct CampaignBudget(
    bool HasData,
    bool HasDeadline,
    DateTime? EndAtUtc,
    int RemainingMinutes,
    TimeSpan Capacity,
    TimeSpan Slack,
    bool CanFinish);

/// <summary>
/// Pure scheduling rules for the Twitch campaign queue and seeding loops.
/// Kept separate from TwitchBot so the ordering/cooldown behavior is testable.
/// </summary>
public static class CampaignScheduling
{
    public static readonly TimeSpan DiscoveryCheckInterval = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan SeedFailureCooldown = TimeSpan.FromMinutes(60);
    public static readonly TimeSpan DefaultPlanningBuffer = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Favourite campaigns come first in the exact order of <paramref name="favouriteGames"/>,
    /// followed by non-favourite campaigns ordered by end date. Safe to call again after
    /// discovery/seeding adds a campaign so newly found favourites are not stuck at the tail.
    /// </summary>
    public static List<AbstractCampaign> OrderByFavorites(
        IEnumerable<AbstractCampaign> campaigns,
        IReadOnlyList<string> favouriteGames,
        IReadOnlyDictionary<string, string>? aliases = null)
    {
        var list = campaigns.Where(campaign => campaign is not null).ToList();
        var favouriteCampaigns = list
            .Where(campaign => campaign.Game?.IsFavorite == true)
            .OrderBy(campaign => GameNameMatcher.FindMatchIndex(campaign.Game, favouriteGames, aliases))
            .ThenBy(campaign => campaign.GetEndDate())
            .ToList();
        var otherCampaigns = list
            .Where(campaign => campaign.Game?.IsFavorite != true)
            .OrderBy(campaign => campaign.GetEndDate())
            .ToList();

        return favouriteCampaigns.Concat(otherCampaigns).ToList();
    }

    public static DateTime? GetEndAtUtc(AbstractCampaign campaign)
    {
        var end = campaign.EndAt ?? campaign.EndsAt;
        if (end is null)
        {
            return null;
        }

        var value = end.Value;
        return value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
        };
    }

    /// <summary>
    /// Evaluates the remaining watch time and deadline budget for one campaign.
    /// Twitch time-based drops are cumulative tiers, so the remaining time is the highest
    /// pending threshold minus the current progress, not the sum of all tiers.
    /// </summary>
    public static CampaignBudget EvaluateBudget(
        AbstractCampaign campaign,
        DropCampaign? inProgress,
        DateTime utcNow,
        Func<DateTime, DateTime, TimeSpan>? farmableTime = null)
    {
        var states = new Dictionary<string, DropState>(StringComparer.Ordinal);
        var unnamedIndex = 0;
        AddDrops(states, campaign.TimeBasedDrops, ref unnamedIndex);
        AddDrops(states, inProgress?.TimeBasedDrops, ref unnamedIndex);

        var eligible = states.Values
            .Where(drop => drop.RequiredSubs == 0 && drop.RequiredMinutesWatched > 0)
            .ToList();

        var hasData = eligible.Count > 0;
        var remainingMinutes = 0;
        if (hasData)
        {
            var progress = Math.Max(
                eligible.Where(drop => drop.Claimed).Select(drop => drop.RequiredMinutesWatched).DefaultIfEmpty(0).Max(),
                eligible.Max(drop => Math.Max(0, drop.CurrentMinutesWatched)));
            var pending = eligible
                .Where(drop => !drop.Claimed && drop.CurrentMinutesWatched < drop.RequiredMinutesWatched)
                .ToList();
            if (pending.Count > 0)
            {
                remainingMinutes = Math.Max(0, pending.Max(drop => drop.RequiredMinutesWatched) - progress);
            }
        }

        var endUtc = GetEndAtUtc(campaign);
        if (endUtc is null)
        {
            return new CampaignBudget(
                hasData,
                HasDeadline: false,
                EndAtUtc: null,
                RemainingMinutes: remainingMinutes,
                Capacity: TimeSpan.MaxValue,
                Slack: TimeSpan.MaxValue,
                CanFinish: true);
        }

        var capacity = farmableTime is not null
            ? farmableTime(utcNow, endUtc.Value)
            : endUtc.Value - utcNow;
        if (capacity < TimeSpan.Zero)
        {
            capacity = TimeSpan.Zero;
        }

        var slack = capacity - TimeSpan.FromMinutes(remainingMinutes);
        var canFinish = !hasData || remainingMinutes <= 0 || slack >= TimeSpan.Zero;
        return new CampaignBudget(
            hasData,
            HasDeadline: true,
            EndAtUtc: endUtc,
            RemainingMinutes: remainingMinutes,
            Capacity: capacity,
            Slack: slack,
            CanFinish: canFinish);
    }

    /// <summary>
    /// Orders campaigns by favourite priority while promoting campaigns whose deadline
    /// cannot be met if they wait behind earlier campaigns. Unfinishable campaigns are
    /// placed at the tail and optionally reported through <paramref name="skipped"/>.
    /// </summary>
    public static List<AbstractCampaign> OrderByPriority(
        IEnumerable<AbstractCampaign> campaigns,
        IReadOnlyList<string> favouriteGames,
        IReadOnlyDictionary<string, string>? aliases,
        Inventory? inventory,
        DateTime utcNow,
        Func<DateTime, DateTime, TimeSpan>? farmableTime = null,
        ICollection<AbstractCampaign>? skipped = null,
        TimeSpan? planningBuffer = null)
    {
        var buffer = planningBuffer ?? DefaultPlanningBuffer;
        var baseOrder = OrderByFavorites(campaigns, favouriteGames, aliases);
        var items = new List<PriorityItem>();
        var unfinishable = new List<AbstractCampaign>();

        for (var index = 0; index < baseOrder.Count; index++)
        {
            var campaign = baseOrder[index];
            var inProgress = inventory?.DropCampaignsInProgress?
                .FirstOrDefault(candidate => candidate is not null &&
                    !string.IsNullOrEmpty(candidate.Id) &&
                    string.Equals(candidate.Id, campaign.Id, StringComparison.Ordinal));
            var budget = EvaluateBudget(campaign, inProgress, utcNow, farmableTime);
            if (budget.HasDeadline && budget.HasData && budget.RemainingMinutes > 0 && !budget.CanFinish)
            {
                unfinishable.Add(campaign);
                skipped?.Add(campaign);
                continue;
            }

            items.Add(new PriorityItem(campaign, index, budget));
        }

        var workBefore = TimeSpan.Zero;
        var urgent = new List<PriorityItem>();
        var normal = new List<PriorityItem>();
        foreach (var item in items)
        {
            var atRisk = item.Budget.HasDeadline &&
                         item.Budget.HasData &&
                         item.Budget.RemainingMinutes > 0 &&
                         item.Budget.Slack < workBefore + buffer;
            if (atRisk)
            {
                urgent.Add(item);
            }
            else
            {
                normal.Add(item);
            }

            workBefore += TimeSpan.FromMinutes(item.Budget.RemainingMinutes);
        }

        return urgent
            .OrderBy(item => item.Budget.EndAtUtc)
            .ThenBy(item => item.Budget.Slack)
            .ThenBy(item => item.Index)
            .Select(item => item.Campaign)
            .Concat(normal.Select(item => item.Campaign))
            .Concat(unfinishable)
            .ToList();
    }

    private sealed record PriorityItem(AbstractCampaign Campaign, int Index, CampaignBudget Budget);

    private sealed class DropState
    {
        public int RequiredMinutesWatched;
        public int RequiredSubs;
        public int CurrentMinutesWatched;
        public bool Claimed;
    }

    private static void AddDrops(Dictionary<string, DropState> states, IEnumerable<TimeBasedDrop?>? drops, ref int unnamedIndex)
    {
        if (drops is null)
        {
            return;
        }

        foreach (var drop in drops)
        {
            if (drop is null)
            {
                continue;
            }

            var key = !string.IsNullOrEmpty(drop.Id)
                ? drop.Id
                : !string.IsNullOrEmpty(drop.Name)
                    ? "name:" + drop.Name
                    : "unnamed:" + unnamedIndex++;
            if (!states.TryGetValue(key, out var state))
            {
                state = new DropState();
                states[key] = state;
            }

            state.RequiredMinutesWatched = Math.Max(state.RequiredMinutesWatched, drop.RequiredMinutesWatched);
            state.RequiredSubs = Math.Max(state.RequiredSubs, drop.RequiredSubs);
            state.CurrentMinutesWatched = Math.Max(state.CurrentMinutesWatched, drop.Self?.CurrentMinutesWatched ?? 0);
            state.Claimed |= drop.Self?.IsClaimed ?? false;
        }
    }

    /// <summary>
    /// Favourite games that are missing from the queue and are due for a seeding check.
    /// Order follows the favourite list, not the time of the previous check.
    /// </summary>
    public static List<string> SelectDiscoveryGames(
        IReadOnlyList<string> favouriteGames,
        IEnumerable<AbstractCampaign> queuedCampaigns,
        IReadOnlyDictionary<string, string>? aliases,
        IReadOnlyDictionary<string, DateTime> discoveryChecks,
        IReadOnlyDictionary<string, DateTime> seedFailures,
        DateTime utcNow,
        IReadOnlySet<string>? activeCampaignIds = null)
    {
        var queue = queuedCampaigns.Where(campaign => campaign is not null).ToList();
        var result = new List<string>();

        // Do not probe lower-priority missing games before farming a higher-priority
        // favourite campaign that is already active for this account.
        var priorityLimit = int.MaxValue;
        if (activeCampaignIds is not null)
        {
            foreach (var campaign in queue)
            {
                if (campaign.Game?.IsFavorite != true ||
                    string.IsNullOrEmpty(campaign.Id) ||
                    !activeCampaignIds.Contains(campaign.Id))
                {
                    continue;
                }

                var index = GameNameMatcher.FindMatchIndex(campaign.Game, favouriteGames, aliases);
                if (index >= 0 && index < priorityLimit)
                {
                    priorityLimit = index;
                }
            }
        }

        for (var index = 0; index < favouriteGames.Count; index++)
        {
            var gameName = favouriteGames[index];
            if (string.IsNullOrWhiteSpace(gameName))
            {
                continue;
            }

            if (activeCampaignIds is not null && index >= priorityLimit)
            {
                continue;
            }

            var key = gameName.Trim();

            var queued = queue.Any(campaign =>
                campaign.Game is not null &&
                GameNameMatcher.Matches(campaign.Game, new[] { key }, aliases));
            if (queued)
            {
                continue;
            }

            if (IsWithin(discoveryChecks, key, utcNow, DiscoveryCheckInterval))
            {
                continue;
            }

            if (IsWithin(seedFailures, key, utcNow, SeedFailureCooldown))
            {
                continue;
            }

            result.Add(key);
        }

        return result.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// Favourite games that may be tried by the fallback seeding loop (empty queue).
    /// Failed seeds are not retried until their cooldown expires.
    /// </summary>
    public static List<string> SelectFallbackSeedingGames(
        IReadOnlyList<string> favouriteGames,
        IReadOnlyDictionary<string, DateTime> seedFailures,
        DateTime utcNow)
    {
        var result = new List<string>();
        foreach (var gameName in favouriteGames)
        {
            if (string.IsNullOrWhiteSpace(gameName))
            {
                continue;
            }

            var key = gameName.Trim();
            if (IsWithin(seedFailures, key, utcNow, SeedFailureCooldown))
            {
                continue;
            }

            result.Add(key);
        }

        return result.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static bool HasWatchedProgress(Inventory? inventory, string? campaignId)
    {
        if (inventory is null || string.IsNullOrWhiteSpace(campaignId))
        {
            return false;
        }

        var campaign = inventory.DropCampaignsInProgress?
            .FirstOrDefault(candidate => candidate is not null && candidate.Id == campaignId);
        return campaign?.TimeBasedDrops?.Any(drop =>
            drop is not null &&
            drop.RequiredSubs == 0 &&
            (drop.Self?.CurrentMinutesWatched ?? 0) > 0 &&
            (drop.Self?.CurrentMinutesWatched ?? 0) < drop.RequiredMinutesWatched) == true;
    }

    /// <summary>
    /// True when a channel's offered campaign still has a non-subscription reward
    /// that is unclaimed and not already completed by watch time.
    /// </summary>
    public static bool HasWatchableReward(DropsCampaign? campaign)
    {
        var groups = campaign?.RewardGroups;
        if (groups is null || groups.Count == 0)
        {
            return false;
        }

        return groups.Any(group =>
        {
            if (group is null)
            {
                return false;
            }

            var requirementType = group.ProgressCriteria?.RequirementType;
            if (string.Equals(requirementType, "SUBS", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (string.Equals(group.Self?.Status, "CLAIMED", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var required = group.ProgressCriteria?.Requirements?.MinutesWatched ?? 0;
            var current = group.Self?.CurrentMinutesWatched ?? 0;
            if (required > 0 && current >= required)
            {
                return false;
            }

            return true;
        });
    }

    private static bool IsWithin(
        IReadOnlyDictionary<string, DateTime> timestamps,
        string key,
        DateTime utcNow,
        TimeSpan window)
    {
        return timestamps.TryGetValue(key, out var last) && utcNow - last < window;
    }
}
