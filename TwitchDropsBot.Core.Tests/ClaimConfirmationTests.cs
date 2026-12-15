using System.Text.Json;
using TwitchDropsBot.Core.Platform.Twitch.Models;

namespace TwitchDropsBot.Core.Tests;

public class ClaimConfirmationTests
{
    private static readonly DateTime StartUtc = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Tracker_UnknownOrEmptyDropInstanceId_IsNotUnconfirmed()
    {
        var tracker = new ClaimConfirmationTracker(() => StartUtc);

        Assert.False(tracker.IsUnconfirmed(null));
        Assert.False(tracker.IsUnconfirmed(""));
        Assert.False(tracker.IsUnconfirmed("   "));
        Assert.False(tracker.IsUnconfirmed("unknown"));
    }

    [Fact]
    public void Tracker_MarkUnconfirmed_SkipsUntilEightHoursHavePassed()
    {
        var now = StartUtc;
        var tracker = new ClaimConfirmationTracker(() => now);

        tracker.MarkUnconfirmed("instance-1");

        Assert.True(tracker.IsUnconfirmed("instance-1"));
        Assert.Equal(1, tracker.PendingCount);

        now = StartUtc.AddHours(7).AddMinutes(59).AddSeconds(59);
        Assert.True(tracker.IsUnconfirmed("instance-1"));

        now = StartUtc.AddHours(8);
        Assert.False(tracker.IsUnconfirmed("instance-1"));
        Assert.Equal(0, tracker.PendingCount);
    }

    [Fact]
    public void Tracker_ExpiredEntryCanBeMarkedUnconfirmedAgain()
    {
        var now = StartUtc;
        var tracker = new ClaimConfirmationTracker(() => now);

        tracker.MarkUnconfirmed("instance-1");
        now = StartUtc.AddHours(8);
        Assert.False(tracker.IsUnconfirmed("instance-1"));

        tracker.MarkUnconfirmed("instance-1");
        now = StartUtc.AddHours(9);
        Assert.True(tracker.IsUnconfirmed("instance-1"));

        now = StartUtc.AddHours(16);
        Assert.False(tracker.IsUnconfirmed("instance-1"));
    }

    [Fact]
    public void Tracker_MarkConfirmed_RemovesEntry()
    {
        var tracker = new ClaimConfirmationTracker(() => StartUtc);

        tracker.MarkUnconfirmed("instance-1");
        tracker.MarkConfirmed("instance-1");

        Assert.False(tracker.IsUnconfirmed("instance-1"));
        Assert.Equal(0, tracker.PendingCount);
    }

    [Fact]
    public void Tracker_DifferentDropInstanceIds_AreIndependent()
    {
        var tracker = new ClaimConfirmationTracker(() => StartUtc);

        tracker.MarkUnconfirmed("instance-1");
        tracker.MarkUnconfirmed("instance-2");
        tracker.MarkConfirmed("instance-2");

        Assert.True(tracker.IsUnconfirmed("instance-1"));
        Assert.False(tracker.IsUnconfirmed("instance-2"));
    }

    [Fact]
    public void Tracker_BlankIds_AreIgnoredWhenMarking()
    {
        var tracker = new ClaimConfirmationTracker(() => StartUtc);

        tracker.MarkUnconfirmed(null);
        tracker.MarkUnconfirmed("");
        tracker.MarkConfirmed(null);

        Assert.Equal(0, tracker.PendingCount);
    }

    [Fact]
    public void Confirmation_RefreshedDropIsClaimed_ReturnsTrue()
    {
        var campaign = CreateCampaign("campaign-1", CreateDrop("drop-1", isClaimed: true));
        var refreshed = CreateInventory(campaign);

        Assert.True(ClaimConfirmation.IsDropClaimConfirmed(
            refreshed, CreateCampaign("campaign-1"), CreateDrop("drop-1", isClaimed: false)));
    }

    [Fact]
    public void Confirmation_RefreshedDropStillUnclaimed_ReturnsFalse()
    {
        var campaign = CreateCampaign("campaign-1", CreateDrop("drop-1", isClaimed: false));
        var refreshed = CreateInventory(campaign);

        Assert.False(ClaimConfirmation.IsDropClaimConfirmed(
            refreshed, CreateCampaign("campaign-1"), CreateDrop("drop-1", isClaimed: false)));
    }

    [Fact]
    public void Confirmation_RefreshedDropHasNoSelf_ReturnsFalse()
    {
        var drop = CreateDrop("drop-1", isClaimed: false);
        drop.Self = null;
        var refreshed = CreateInventory(CreateCampaign("campaign-1", drop));

        Assert.False(ClaimConfirmation.IsDropClaimConfirmed(
            refreshed, CreateCampaign("campaign-1"), CreateDrop("drop-1", isClaimed: false)));
    }

    [Fact]
    public void Confirmation_CampaignDisappearedFromInventory_ReturnsTrue()
    {
        var refreshed = CreateInventory(CreateCampaign("other-campaign", CreateDrop("drop-1", isClaimed: false)));

        Assert.True(ClaimConfirmation.IsDropClaimConfirmed(
            refreshed, CreateCampaign("campaign-1"), CreateDrop("drop-1", isClaimed: false)));
    }

    [Fact]
    public void Confirmation_DropDisappearedFromCampaign_ReturnsTrue()
    {
        var refreshed = CreateInventory(CreateCampaign("campaign-1", CreateDrop("other-drop", isClaimed: false)));

        Assert.True(ClaimConfirmation.IsDropClaimConfirmed(
            refreshed, CreateCampaign("campaign-1"), CreateDrop("drop-1", isClaimed: false)));
    }

    [Fact]
    public void ClaimDropRewardsPayload_DeserializesFromGraphQlData()
    {
        var data = JsonSerializer.Deserialize<Data>(
            "{\"claimDropRewards\":{\"status\":\"UNCLAIMED\",\"isUserAccountConnected\":false}}");

        var payload = Assert.IsType<ClaimDropRewardsPayload>(data?.ClaimDropRewards);
        Assert.Equal("UNCLAIMED", payload.Status);
        Assert.False(payload.IsUserAccountConnected);
    }

    [Fact]
    public void ClaimDropRewardsPayload_MissingFields_StayNull()
    {
        var data = JsonSerializer.Deserialize<Data>("{\"claimDropRewards\":{}}");

        var payload = Assert.IsType<ClaimDropRewardsPayload>(data?.ClaimDropRewards);
        Assert.Null(payload.Status);
        Assert.Null(payload.IsUserAccountConnected);
    }


    private static Inventory CreateInventory(params DropCampaign[] campaigns)
    {
        return new Inventory
        {
            DropCampaignsInProgress = campaigns.ToList()
        };
    }

    private static DropCampaign CreateCampaign(string id, params TimeBasedDrop[] drops)
    {
        return new DropCampaign
        {
            Id = id,
            Name = id,
            TimeBasedDrops = drops.ToList()
        };
    }

    private static TimeBasedDrop CreateDrop(string id, bool isClaimed)
    {
        return new TimeBasedDrop
        {
            Id = id,
            Name = id,
            Self = new TimeBasedDropSelfEdge
            {
                IsClaimed = isClaimed,
                DropInstanceID = $"instance-{id}"
            }
        };
    }
}
