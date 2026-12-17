using TwitchDropsBot.Core.Platform.Twitch.Models;

namespace TwitchDropsBot.Core.Tests;

public class InventoryViewFilterTests
{
    private static InventoryViewItem Item(
        string id,
        InventoryViewSection section = InventoryViewSection.InProgress,
        string name = "Reward",
        string gameName = "Game",
        string campaignName = "Campaign",
        int currentMinutes = 0,
        int requiredMinutes = 0,
        bool isClaimed = false,
        bool isCampaignLevel = false,
        string statusText = "") => new()
    {
        Id = id,
        Section = section,
        Name = name,
        GameName = gameName,
        CampaignName = campaignName,
        CurrentMinutes = currentMinutes,
        RequiredMinutes = requiredMinutes,
        IsClaimed = isClaimed,
        IsCampaignLevel = isCampaignLevel,
        StatusText = statusText
    };

    [Fact]
    public void Apply_FilterAll_ReturnsAllItemsInOriginalOrder()
    {
        var items = new[]
        {
            Item("in-progress"),
            Item("claimed", isClaimed: true),
            Item("earned", section: InventoryViewSection.Earned),
            Item("campaign-level", isCampaignLevel: true)
        };

        var result = InventoryViewFilter.Apply(items, null, InventoryStatusFilter.All);

        Assert.Equal(new[] { "in-progress", "claimed", "earned", "campaign-level" }, result.Select(item => item.Id));
    }

    [Fact]
    public void Apply_DefaultFilter_BehavesLikeAll()
    {
        var items = new[]
        {
            Item("in-progress"),
            Item("earned", section: InventoryViewSection.Earned)
        };

        var result = InventoryViewFilter.Apply(items, "   ", default);

        Assert.Equal(new[] { "in-progress", "earned" }, result.Select(item => item.Id));
    }

    [Fact]
    public void Apply_FilterInProgress_ReturnsOnlyUnclaimedInProgressItems()
    {
        var items = new[]
        {
            Item("in-progress-unclaimed"),
            Item("in-progress-claimed", isClaimed: true),
            Item("earned-unclaimed", section: InventoryViewSection.Earned),
            Item("campaign-level", isCampaignLevel: true)
        };

        var result = InventoryViewFilter.Apply(items, null, InventoryStatusFilter.InProgress);

        Assert.Equal(new[] { "in-progress-unclaimed", "campaign-level" }, result.Select(item => item.Id));
    }

    [Fact]
    public void Apply_FilterInProgress_ExcludesReadyToClaimItems()
    {
        var items = new[]
        {
            Item("partial", currentMinutes: 10, requiredMinutes: 30),
            Item("ready-by-minutes", currentMinutes: 30, requiredMinutes: 30),
            Item("ready-by-status", statusText: "Ready to claim"),
            Item("claimed", currentMinutes: 30, requiredMinutes: 30, isClaimed: true)
        };

        var result = InventoryViewFilter.Apply(items, null, InventoryStatusFilter.InProgress);

        Assert.Equal(new[] { "partial" }, result.Select(item => item.Id));
    }

    [Fact]
    public void Apply_FilterReadyToClaim_IncludesEarnedSectionUnclaimedItem()
    {
        var items = new[]
        {
            Item("in-progress-ready", currentMinutes: 30, requiredMinutes: 30),
            Item("earned-ready", section: InventoryViewSection.Earned, statusText: "Ready to claim"),
            Item("earned-claimed", section: InventoryViewSection.Earned, isClaimed: true, statusText: "Claimed")
        };

        var result = InventoryViewFilter.Apply(items, null, InventoryStatusFilter.ReadyToClaim);

        Assert.Equal(new[] { "in-progress-ready", "earned-ready" }, result.Select(item => item.Id));
    }

    [Fact]
    public void Helpers_ClassifyReadyInProgressAndEarnedItems()
    {
        var partial = Item("partial", currentMinutes: 10, requiredMinutes: 30);
        var readyByMinutes = Item("ready-minutes", currentMinutes: 30, requiredMinutes: 30);
        var readyByStatus = Item("ready-status", section: InventoryViewSection.Earned, statusText: "Ready to claim");
        var claimedInProgress = Item("claimed-progress", currentMinutes: 30, requiredMinutes: 30, isClaimed: true, statusText: "Claimed");
        var earnedClaimed = Item("earned-claimed", section: InventoryViewSection.Earned, isClaimed: true, statusText: "Claimed");
        var gameEvent = Item("event", section: InventoryViewSection.GameEvents, statusText: "Connected");

        Assert.True(InventoryViewFilter.IsInProgress(partial));
        Assert.False(InventoryViewFilter.IsInProgress(readyByMinutes));
        Assert.False(InventoryViewFilter.IsInProgress(readyByStatus));
        Assert.False(InventoryViewFilter.IsInProgress(claimedInProgress));

        Assert.True(InventoryViewFilter.IsReadyToClaim(readyByMinutes));
        Assert.True(InventoryViewFilter.IsReadyToClaim(readyByStatus));
        Assert.False(InventoryViewFilter.IsReadyToClaim(partial));
        Assert.False(InventoryViewFilter.IsReadyToClaim(claimedInProgress));
        Assert.False(InventoryViewFilter.IsReadyToClaim(gameEvent));

        Assert.True(InventoryViewFilter.IsEarnedOrClaimed(claimedInProgress));
        Assert.True(InventoryViewFilter.IsEarnedOrClaimed(earnedClaimed));
        Assert.False(InventoryViewFilter.IsEarnedOrClaimed(readyByStatus));
        Assert.False(InventoryViewFilter.IsEarnedOrClaimed(partial));
        Assert.False(InventoryViewFilter.IsEarnedOrClaimed(gameEvent));
    }

    [Fact]
    public void Apply_FilterReadyToClaim_ReturnsOnlyUnclaimedItemsMeetingRequirement()
    {
        var items = new[]
        {
            Item("exact", currentMinutes: 30, requiredMinutes: 30),
            Item("exceeded", currentMinutes: 45, requiredMinutes: 30),
            Item("partial", currentMinutes: 29, requiredMinutes: 30),
            Item("claimed", currentMinutes: 30, requiredMinutes: 30, isClaimed: true),
            Item("no-requirement", currentMinutes: 10, requiredMinutes: 0),
            Item("no-progress-data", currentMinutes: 0, requiredMinutes: 0)
        };

        var result = InventoryViewFilter.Apply(items, null, InventoryStatusFilter.ReadyToClaim);

        Assert.Equal(new[] { "exact", "exceeded" }, result.Select(item => item.Id));
    }

    [Fact]
    public void Apply_FilterClaimed_ReturnsClaimedItemsFromAnySection()
    {
        var items = new[]
        {
            Item("in-progress-claimed", isClaimed: true),
            Item("earned-claimed", section: InventoryViewSection.Earned, isClaimed: true),
            Item("in-progress-unclaimed"),
            Item("earned-unclaimed", section: InventoryViewSection.Earned)
        };

        var result = InventoryViewFilter.Apply(items, null, InventoryStatusFilter.Claimed);

        Assert.Equal(new[] { "in-progress-claimed", "earned-claimed" }, result.Select(item => item.Id));
    }

    [Fact]
    public void Apply_FilterEarned_ReturnsEarnedSectionItemsRegardlessOfClaimState()
    {
        var items = new[]
        {
            Item("in-progress-unclaimed"),
            Item("in-progress-claimed", isClaimed: true),
            Item("earned-claimed", section: InventoryViewSection.Earned, isClaimed: true),
            Item("earned-unclaimed", section: InventoryViewSection.Earned)
        };

        var result = InventoryViewFilter.Apply(items, null, InventoryStatusFilter.Earned);

        Assert.Equal(new[] { "earned-claimed", "earned-unclaimed" }, result.Select(item => item.Id));
    }

    [Fact]
    public void Apply_Search_MatchesNameGameNameAndCampaignNameCaseInsensitively()
    {
        var items = new[]
        {
            Item("by-name", name: "Relic Chest", gameName: "Other", campaignName: "Other"),
            Item("by-game", name: "Other", gameName: "Hades Game", campaignName: "Other"),
            Item("by-campaign", name: "Other", gameName: "Other", campaignName: "Winter Campaign")
        };

        Assert.Equal(new[] { "by-name" }, InventoryViewFilter.Apply(items, "RELIC", InventoryStatusFilter.All).Select(item => item.Id));
        Assert.Equal(new[] { "by-game" }, InventoryViewFilter.Apply(items, "hades", InventoryStatusFilter.All).Select(item => item.Id));
        Assert.Equal(new[] { "by-campaign" }, InventoryViewFilter.Apply(items, "CAMPAIGN", InventoryStatusFilter.All).Select(item => item.Id));
    }

    [Fact]
    public void Apply_Search_TrimsWhitespaceAndTreatsBlankAsNoSearch()
    {
        var items = new[]
        {
            Item("relic", name: "Relic Chest"),
            Item("other", name: "Other Reward")
        };

        Assert.Equal(new[] { "relic" }, InventoryViewFilter.Apply(items, "  relic  ", InventoryStatusFilter.All).Select(item => item.Id));
        Assert.Equal(new[] { "relic", "other" }, InventoryViewFilter.Apply(items, "   ", InventoryStatusFilter.All).Select(item => item.Id));
        Assert.Equal(new[] { "relic", "other" }, InventoryViewFilter.Apply(items, "", InventoryStatusFilter.All).Select(item => item.Id));
        Assert.Equal(new[] { "relic", "other" }, InventoryViewFilter.Apply(items, null, InventoryStatusFilter.All).Select(item => item.Id));
    }

    [Fact]
    public void Apply_Search_UnicodeCyrillicIsCaseInsensitive()
    {
        var items = new[]
        {
            Item("cyr-1", name: "Ёжик в тумане", gameName: "Игра", campaignName: "Зима"),
            Item("cyr-2", name: "Приключение", gameName: "Другое", campaignName: "Лето")
        };

        Assert.Equal(new[] { "cyr-1" }, InventoryViewFilter.Apply(items, "ёжик", InventoryStatusFilter.All).Select(item => item.Id));
        Assert.Equal(new[] { "cyr-1" }, InventoryViewFilter.Apply(items, "  ТУМАНЕ ", InventoryStatusFilter.All).Select(item => item.Id));
        Assert.Equal(new[] { "cyr-1" }, InventoryViewFilter.Apply(items, "игра", InventoryStatusFilter.All).Select(item => item.Id));
        Assert.Equal(new[] { "cyr-2" }, InventoryViewFilter.Apply(items, "ЛЕТО", InventoryStatusFilter.All).Select(item => item.Id));
    }

    [Fact]
    public void Apply_SearchAndFilter_CombinesBothConditions()
    {
        var items = new[]
        {
            Item("matching-ready", name: "Relic", gameName: "Hades", currentMinutes: 60, requiredMinutes: 60),
            Item("matching-partial", name: "Relic", gameName: "Hades", currentMinutes: 10, requiredMinutes: 60),
            Item("matching-claimed", name: "Relic", gameName: "Hades", currentMinutes: 60, requiredMinutes: 60, isClaimed: true),
            Item("other-game-ready", name: "Relic", gameName: "Other", currentMinutes: 60, requiredMinutes: 60)
        };

        var result = InventoryViewFilter.Apply(items, " hades ", InventoryStatusFilter.ReadyToClaim);

        Assert.Equal(new[] { "matching-ready" }, result.Select(item => item.Id));
    }

    [Fact]
    public void Apply_NullEmptyOrNullElements_ReturnsEmpty()
    {
        Assert.Empty(InventoryViewFilter.Apply(null!, null, InventoryStatusFilter.All));
        Assert.Empty(InventoryViewFilter.Apply(Array.Empty<InventoryViewItem>(), "relic", InventoryStatusFilter.ReadyToClaim));
        Assert.Empty(InventoryViewFilter.Apply(new InventoryViewItem[] { null! }, null, InventoryStatusFilter.All));
        Assert.Empty(InventoryViewFilter.Apply(new InventoryViewItem[] { null! }, null, InventoryStatusFilter.Claimed));
    }

    [Fact]
    public void Apply_FilterEarned_ExcludesGameEventsSection()
    {
        var items = new[]
        {
            Item("earned", section: InventoryViewSection.Earned),
            Item("event", section: InventoryViewSection.GameEvents, gameName: "Game events", campaignName: "Game event drops")
        };

        Assert.Equal(new[] { "earned" }, InventoryViewFilter.Apply(items, null, InventoryStatusFilter.Earned).Select(item => item.Id));
        Assert.Equal(new[] { "earned", "event" }, InventoryViewFilter.Apply(items, null, InventoryStatusFilter.All).Select(item => item.Id));
        Assert.Empty(InventoryViewFilter.Apply(items, null, InventoryStatusFilter.InProgress).Where(item => item.Id == "event"));
        Assert.Empty(InventoryViewFilter.Apply(items, null, InventoryStatusFilter.ReadyToClaim).Where(item => item.Id == "event"));
        Assert.Empty(InventoryViewFilter.Apply(items, null, InventoryStatusFilter.Claimed).Where(item => item.Id == "event"));
    }

    [Fact]
    public void Apply_Search_MatchesGameEventsByGameOrCampaignName()
    {
        var items = new[]
        {
            Item("event", section: InventoryViewSection.GameEvents, name: "Event Drop", gameName: "Game events", campaignName: "Game event drops"),
            Item("other", name: "Other")
        };

        Assert.Equal(new[] { "event" }, InventoryViewFilter.Apply(items, "game events", InventoryStatusFilter.All).Select(item => item.Id));
        Assert.Equal(new[] { "event" }, InventoryViewFilter.Apply(items, "GAME EVENT DROPS", InventoryStatusFilter.All).Select(item => item.Id));
        Assert.Equal(new[] { "event" }, InventoryViewFilter.Apply(items, "event drop", InventoryStatusFilter.All).Select(item => item.Id));
    }

    [Fact]
    public void Apply_SearchWithNoMatch_ReturnsEmpty()
    {
        var items = new[] { Item("relic", name: "Relic Chest") };

        Assert.Empty(InventoryViewFilter.Apply(items, "missing", InventoryStatusFilter.All));
    }
}
