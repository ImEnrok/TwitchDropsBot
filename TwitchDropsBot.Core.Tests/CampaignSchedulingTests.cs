using TwitchDropsBot.Core.Platform.Twitch.Bot;
using TwitchDropsBot.Core.Platform.Twitch.Models;
using TwitchDropsBot.Core.Platform.Twitch.Models.Abstractions;

namespace TwitchDropsBot.Core.Tests;

public class CampaignSchedulingTests
{
    private static DropCampaign Campaign(string id, string game, bool favorite = true, DateTime? end = null)
        => new()
        {
            Id = id,
            Name = id,
            Game = new Game { DisplayName = game, Name = game, Slug = game.ToLowerInvariant().Replace(' ', '-'), IsFavorite = favorite },
            EndAt = end
        };

    private static TimeBasedDrop Drop(int requiredMinutes, int currentMinutes, bool claimed = false, int requiredSubs = 0, string? id = null)
        => new()
        {
            Id = id ?? $"d-{requiredMinutes}-{requiredSubs}-{claimed}",
            RequiredMinutesWatched = requiredMinutes,
            RequiredSubs = requiredSubs,
            Self = new TimeBasedDropSelfEdge
            {
                CurrentMinutesWatched = currentMinutes,
                IsClaimed = claimed
            }
        };

    private static DropCampaign CampaignWithDrops(string id, string game, DateTime? end, params TimeBasedDrop[] drops)
    {
        var campaign = Campaign(id, game, favorite: true, end: end);
        campaign.TimeBasedDrops = drops.ToList();
        return campaign;
    }

    [Fact]
    public void OrderByFavorites_PutsNewlySeededHigherPriorityFavoriteBeforeLowerPriorityCampaign()
    {
        var favorites = new[] { "For Honor", "Dead By Daylight", "Marvel Rivals" };
        var campaigns = new List<AbstractCampaign>
        {
            Campaign("marvel", "Marvel Rivals"),
            Campaign("dbd", "Dead By Daylight")
        };

        var ordered = CampaignScheduling.OrderByFavorites(campaigns, favorites);

        Assert.Equal(new[] { "dbd", "marvel" }, ordered.Select(c => c.Id));
    }

    [Fact]
    public void OrderByFavorites_KeepsConfigurationOrderAndSortsNonFavoritesByEndDate()
    {
        var favorites = new[] { "B", "A" };
        var campaigns = new List<AbstractCampaign>
        {
            Campaign("other-late", "X", favorite: false, end: new DateTime(2027, 2, 1)),
            Campaign("a", "A"),
            Campaign("other-early", "Y", favorite: false, end: new DateTime(2027, 1, 1)),
            Campaign("b", "B")
        };

        var ordered = CampaignScheduling.OrderByFavorites(campaigns, favorites);

        Assert.Equal(new[] { "b", "a", "other-early", "other-late" }, ordered.Select(c => c.Id));
    }

    [Fact]
    public void SelectDiscoveryGames_SkipsQueuedGamesRecentChecksAndRecentSeedFailures()
    {
        var now = new DateTime(2026, 12, 16, 18, 0, 0, DateTimeKind.Utc);
        var favorites = new[] { "Dead By Daylight", "Hunt: Showdown 1896", "Path of Exile", "The Witcher 3: Wild Hunt" };
        var queued = new List<AbstractCampaign> { Campaign("dbd", "Dead By Daylight") };
        var discoveryChecks = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase)
        {
            ["The Witcher 3: Wild Hunt"] = now.AddMinutes(-5)
        };
        var seedFailures = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase)
        {
            ["Hunt: Showdown 1896"] = now.AddMinutes(-30)
        };

        var selected = CampaignScheduling.SelectDiscoveryGames(
            favorites, queued, null, discoveryChecks, seedFailures, now);

        Assert.Equal(new[] { "Path of Exile" }, selected);
    }

    [Fact]
    public void SelectDiscoveryGames_FollowsFavoritePriorityInsteadOfOldestCheck()
    {
        var now = new DateTime(2026, 12, 16, 18, 0, 0, DateTimeKind.Utc);
        var favorites = new[] { "A", "B", "C", "D" };
        var queued = new List<AbstractCampaign> { Campaign("a", "A") };
        var discoveryChecks = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase)
        {
            ["B"] = now.AddMinutes(-20),
            ["C"] = now.AddMinutes(-30),
            ["D"] = now.AddMinutes(-60)
        };

        var selected = CampaignScheduling.SelectDiscoveryGames(
            favorites, queued, null, discoveryChecks, new Dictionary<string, DateTime>(), now);

        Assert.Equal(new[] { "B", "C", "D" }, selected);
    }

    [Fact]
    public void SelectDiscoveryGames_WithActiveQueuedFavorite_SkipsLowerPriorityMissingGames()
    {
        var now = new DateTime(2026, 12, 16, 18, 0, 0, DateTimeKind.Utc);
        var favorites = new[] { "Dark and Darker", "Dead By Daylight", "Hunt: Showdown 1896" };
        var queued = new List<AbstractCampaign> { Campaign("dbd", "Dead By Daylight") };
        var active = new HashSet<string>(StringComparer.Ordinal) { "dbd" };

        var selected = CampaignScheduling.SelectDiscoveryGames(
            favorites, queued, null, new Dictionary<string, DateTime>(), new Dictionary<string, DateTime>(), now, active);

        Assert.Equal(new[] { "Dark and Darker" }, selected);
    }

    [Fact]
    public void SelectFallbackSeedingGames_SkipsRecentSeedFailuresAndKeepsPriorityOrder()
    {
        var now = new DateTime(2026, 12, 16, 18, 0, 0, DateTimeKind.Utc);
        var favorites = new[] { "Hunt", "Witcher", "DBD" };
        var seedFailures = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase)
        {
            ["Hunt"] = now.AddMinutes(-30),
            ["Witcher"] = now.AddMinutes(-61)
        };

        var selected = CampaignScheduling.SelectFallbackSeedingGames(favorites, seedFailures, now);

        Assert.Equal(new[] { "Witcher", "DBD" }, selected);
    }

    [Fact]
    public void HasWatchableReward_FalseForSubOnlyClaimedOrFinishedCampaigns()
    {
        Assert.False(CampaignScheduling.HasWatchableReward(null));
        Assert.False(CampaignScheduling.HasWatchableReward(new DropsCampaign { RewardGroups = new List<DropsRewardGroup>() }));
        Assert.False(CampaignScheduling.HasWatchableReward(CampaignWithGroup("SUBS", "IN_PROGRESS", 0, 0)));
        Assert.False(CampaignScheduling.HasWatchableReward(CampaignWithGroup(null, "CLAIMED", 0, 60)));
        Assert.False(CampaignScheduling.HasWatchableReward(CampaignWithGroup(null, "IN_PROGRESS", 60, 60)));
    }

    [Fact]
    public void HasWatchableReward_TrueForUnclaimedNonSubscriptionRewardWithTimeLeft()
    {
        Assert.True(CampaignScheduling.HasWatchableReward(CampaignWithGroup(null, "IN_PROGRESS", 10, 60)));
        Assert.True(CampaignScheduling.HasWatchableReward(CampaignWithGroup("TIME_BASED", null, 0, 0)));
    }

    [Fact]
    public void EvaluateBudget_TierDropsUseMaxRequiredNotSum()
    {
        var now = new DateTime(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc);
        var campaign = CampaignWithDrops("c", "Game",
            new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc),
            Drop(30, 20), Drop(60, 20), Drop(120, 20));

        var budget = CampaignScheduling.EvaluateBudget(campaign, null, now);

        Assert.True(budget.HasDeadline);
        Assert.True(budget.HasData);
        Assert.Equal(100, budget.RemainingMinutes);
        Assert.True(budget.CanFinish);
    }

    [Fact]
    public void EvaluateBudget_UnfinishableCampaign_HasNegativeSlack()
    {
        var now = new DateTime(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc);
        var campaign = CampaignWithDrops("c", "Game",
            now.AddMinutes(30),
            Drop(60, 0));

        var budget = CampaignScheduling.EvaluateBudget(campaign, null, now);

        Assert.True(budget.HasDeadline);
        Assert.False(budget.CanFinish);
        Assert.True(budget.Slack < TimeSpan.Zero);
    }

    [Fact]
    public void EvaluateBudget_NoDeadline_IsNotUrgentAndCanFinish()
    {
        var now = new DateTime(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc);
        var campaign = CampaignWithDrops("c", "Game", null, Drop(120, 0));

        var budget = CampaignScheduling.EvaluateBudget(campaign, null, now);

        Assert.False(budget.HasDeadline);
        Assert.True(budget.CanFinish);
        Assert.True(budget.HasData);
    }

    [Fact]
    public void EvaluateBudget_MergesFreshInventoryProgress()
    {
        var now = new DateTime(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc);
        var campaign = CampaignWithDrops("c", "Game",
            now.AddMinutes(30),
            Drop(120, 0));
        var inProgress = CampaignWithDrops("c", "Game",
            now.AddMinutes(30),
            Drop(120, 119));

        var budget = CampaignScheduling.EvaluateBudget(campaign, inProgress, now);

        Assert.Equal(1, budget.RemainingMinutes);
        Assert.True(budget.CanFinish);
    }

    [Fact]
    public void EvaluateBudget_ClaimedOrCompletedDropsDoNotRequireTime()
    {
        var now = new DateTime(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc);
        var campaign = CampaignWithDrops("c", "Game",
            now.AddMinutes(10),
            Drop(60, 60, claimed: true),
            Drop(120, 120),
            Drop(240, 0, requiredSubs: 1));

        var budget = CampaignScheduling.EvaluateBudget(campaign, null, now);

        Assert.Equal(0, budget.RemainingMinutes);
        Assert.True(budget.CanFinish);
    }

    [Fact]
    public void EvaluateBudget_UnspecifiedEndAtIsTreatedAsUtc()
    {
        var now = new DateTime(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc);
        var campaign = CampaignWithDrops("c", "Game",
            new DateTime(2026, 12, 16, 14, 0, 0, DateTimeKind.Unspecified),
            Drop(60, 0));

        var budget = CampaignScheduling.EvaluateBudget(campaign, null, now);

        Assert.True(budget.HasDeadline);
        Assert.Equal(TimeSpan.FromHours(2), budget.Capacity);
        Assert.True(budget.CanFinish);
    }

    [Fact]
    public void OrderByPriority_UrgentLaterFavoritePromotedAheadOfNonUrgentFavorite()
    {
        var now = new DateTime(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc);
        var favorites = new[] { "Slow", "Urgent" };
        var slow = CampaignWithDrops("slow", "Slow", now.AddDays(7), Drop(900, 0));
        var urgent = CampaignWithDrops("urgent", "Urgent", now.AddHours(10), Drop(540, 0));
        var campaigns = new List<AbstractCampaign> { slow, urgent };

        var ordered = CampaignScheduling.OrderByPriority(campaigns, favorites, null, null, now);

        Assert.Equal(new[] { "urgent", "slow" }, ordered.Select(c => c.Id));
    }

    [Fact]
    public void OrderByPriority_NoDeadlines_MatchesOrderByFavorites()
    {
        var now = new DateTime(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc);
        var favorites = new[] { "A", "B" };
        var a = Campaign("a", "A");
        var b = Campaign("b", "B");
        var campaigns = new List<AbstractCampaign> { b, a };

        Assert.Equal(
            CampaignScheduling.OrderByFavorites(campaigns, favorites).Select(c => c.Id),
            CampaignScheduling.OrderByPriority(campaigns, favorites, null, null, now).Select(c => c.Id));
    }

    [Fact]
    public void OrderByPriority_UnfinishableCampaignGoesToTailAndIsReportedSkipped()
    {
        var now = new DateTime(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc);
        var favorites = new[] { "Hopeless", "Normal" };
        var hopeless = CampaignWithDrops("hopeless", "Hopeless", now.AddMinutes(30), Drop(60, 0));
        var normal = CampaignWithDrops("normal", "Normal", now.AddDays(7), Drop(30, 0));
        var campaigns = new List<AbstractCampaign> { hopeless, normal };
        var skipped = new List<AbstractCampaign>();

        var ordered = CampaignScheduling.OrderByPriority(campaigns, favorites, null, null, now, skipped: skipped);

        Assert.Equal(new[] { "normal", "hopeless" }, ordered.Select(c => c.Id));
        Assert.Equal(new[] { "hopeless" }, skipped.Select(c => c.Id));
    }

    [Fact]
    public void OrderByPriority_SeveralUrgent_SortedByDeadlineThenSlackThenOriginalOrder()
    {
        var now = new DateTime(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc);
        var favorites = new[] { "A", "B", "C", "D" };
        var a = CampaignWithDrops("a", "A", now.AddDays(7), Drop(600, 0));
        var b = CampaignWithDrops("b", "B", now.AddHours(10), Drop(540, 0)); // urgent slack 60
        var c = CampaignWithDrops("c", "C", now.AddHours(8), Drop(400, 0)); // urgent earlier end
        var d = CampaignWithDrops("d", "D", now.AddHours(10), Drop(540, 0)); // same as b, later index
        var campaigns = new List<AbstractCampaign> { a, b, c, d };

        var ordered = CampaignScheduling.OrderByPriority(campaigns, favorites, null, null, now);

        Assert.Equal(new[] { "c", "b", "d", "a" }, ordered.Select(c => c.Id));
    }

    [Fact]
    public void EvaluateBudget_WithFarmableTimeCallback_ReducesCapacity()
    {
        var now = new DateTime(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc);
        var campaign = CampaignWithDrops("c", "Game", now.AddHours(2), Drop(120, 0));

        var budget = CampaignScheduling.EvaluateBudget(
            campaign,
            null,
            now,
            (_, _) => TimeSpan.FromMinutes(30));

        Assert.False(budget.CanFinish);
        Assert.Equal(TimeSpan.FromMinutes(30), budget.Capacity);
    }

    [Fact]
    public void HasWatchedProgress_RequiresStartedUnclaimedTimeDrop()
    {
        var inventory = new Inventory
        {
            DropCampaignsInProgress = new List<DropCampaign>
            {
                CampaignWithDrops("c", "Game", null,
                    new TimeBasedDrop { Id = "sub", RequiredSubs = 1, RequiredMinutesWatched = 10, Self = new TimeBasedDropSelfEdge { CurrentMinutesWatched = 5 } },
                    new TimeBasedDrop { Id = "started", RequiredMinutesWatched = 60, Self = new TimeBasedDropSelfEdge { CurrentMinutesWatched = 10 } })
            }
        };

        Assert.True(CampaignScheduling.HasWatchedProgress(inventory, "c"));
        Assert.False(CampaignScheduling.HasWatchedProgress(inventory, "missing"));

        inventory.DropCampaignsInProgress[0].TimeBasedDrops[1].Self!.CurrentMinutesWatched = 0;
        Assert.False(CampaignScheduling.HasWatchedProgress(inventory, "c"));

        inventory.DropCampaignsInProgress[0].TimeBasedDrops[1].Self!.CurrentMinutesWatched = 60;
        Assert.False(CampaignScheduling.HasWatchedProgress(inventory, "c"));
    }

    private static DropsCampaign CampaignWithGroup(string? requirementType, string? status, int current, int required)
        => new()
        {
            Id = "c",
            Name = "c",
            RewardGroups = new List<DropsRewardGroup>
            {
                new()
                {
                    Id = "g",
                    Name = "g",
                    ProgressCriteria = new DropsProgressCriteria
                    {
                        RequirementType = requirementType!,
                        Requirements = new DropsUnlockRequirement { MinutesWatched = required }
                    },
                    Self = new DropsRewardGroupSelfEdge
                    {
                        Status = status!,
                        CurrentMinutesWatched = current
                    }
                }
            }
        };
}
