using TwitchDropsBot.Core.Platform.Shared.Exceptions;
using TwitchDropsBot.Core.Platform.Twitch.Models;
using TwitchDropsBot.Core.Platform.Twitch.Repository;

namespace TwitchDropsBot.Core.Tests;

public class RewardCodeValidationTests
{
    [Fact]
    public void ValidateRewardCode_NullReward_ThrowsTwitchGraphQlException()
    {
        var ex = Assert.Throws<TwitchGraphQlException>(() => TwitchGqlRepository.ValidateRewardCode(null));

        Assert.Equal("RewardCodeModal", ex.OperationName);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ValidateRewardCode_MissingValue_ThrowsTwitchGraphQlException(string? value)
    {
        var reward = new RewardCampaignCode { Value = value };

        var ex = Assert.Throws<TwitchGraphQlException>(() => TwitchGqlRepository.ValidateRewardCode(reward));

        Assert.Equal("RewardCodeModal", ex.OperationName);
    }

    [Fact]
    public void ValidateRewardCode_WithValue_ReturnsReward()
    {
        var reward = new RewardCampaignCode { Value = "CODE-123" };

        var result = TwitchGqlRepository.ValidateRewardCode(reward);

        Assert.Same(reward, result);
    }
}
