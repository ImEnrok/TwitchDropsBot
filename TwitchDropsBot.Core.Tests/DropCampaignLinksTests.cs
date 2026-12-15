using TwitchDropsBot.Core.Platform.Twitch.Models;

namespace TwitchDropsBot.Core.Tests;

public class DropCampaignLinksTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void RequiresAccountLink_EmptyUrl_ReturnsFalse(string? accountLinkUrl)
    {
        var campaign = new DropCampaign { AccountLinkURL = accountLinkUrl };

        Assert.False(campaign.RequiresAccountLink());
    }

    [Theory]
    [InlineData("https://twitch.tv/")]
    [InlineData("https://www.twitch.tv")]
    [InlineData("https://www.twitch.tv/")]
    [InlineData("https://twitch.tv")]
    [InlineData("http://twitch.tv/")]
    [InlineData("HTTPS://WWW.TWITCH.TV/")]
    public void RequiresAccountLink_TwitchRootUrl_ReturnsFalse(string accountLinkUrl)
    {
        var campaign = new DropCampaign { AccountLinkURL = accountLinkUrl };

        Assert.False(campaign.RequiresAccountLink());
    }

    [Theory]
    [InlineData("https://www.twitch.tv/settings/connections")]
    [InlineData("https://twitch.tv/account/connections")]
    [InlineData("https://twitch.tv/settings/connections?tab=links")]
    [InlineData("https://example.com/link")]
    [InlineData("twitch.tv/settings/connections")]
    public void RequiresAccountLink_NonRootOrNonTwitchUrl_ReturnsTrue(string accountLinkUrl)
    {
        var campaign = new DropCampaign { AccountLinkURL = accountLinkUrl };

        Assert.True(campaign.RequiresAccountLink());
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(null, true)]
    [InlineData("", false)]
    [InlineData("https://twitch.tv/", false)]
    [InlineData("https://www.twitch.tv", false)]
    [InlineData("https://twitch.tv/", true)]
    public void CanReceiveRewards_CampaignNeedsNoAccountLink_ReturnsTrue(string? accountLinkUrl, bool connected)
    {
        var campaign = new DropCampaign
        {
            AccountLinkURL = accountLinkUrl,
            Self = new DropCampaignSelfEdge { IsAccountConnected = connected }
        };

        Assert.True(campaign.CanReceiveRewards());
    }

    [Fact]
    public void CanReceiveRewards_CampaignNeedsNoAccountLinkAndHasNoSelf_ReturnsTrue()
    {
        var campaign = new DropCampaign { AccountLinkURL = null, Self = null };

        Assert.True(campaign.CanReceiveRewards());
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void CanReceiveRewards_AccountLinkRequired_DependsOnConnectedState(bool connected, bool expected)
    {
        var campaign = new DropCampaign
        {
            AccountLinkURL = "https://www.twitch.tv/settings/connections",
            Self = new DropCampaignSelfEdge { IsAccountConnected = connected }
        };

        Assert.Equal(expected, campaign.CanReceiveRewards());
    }

    [Fact]
    public void CanReceiveRewards_AccountLinkRequiredAndHasNoSelf_ReturnsFalse()
    {
        var campaign = new DropCampaign
        {
            AccountLinkURL = "https://www.twitch.tv/settings/connections",
            Self = null
        };

        Assert.False(campaign.CanReceiveRewards());
    }
}
