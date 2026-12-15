using System.Text.Json;
using TwitchDropsBot.Core.Platform.Twitch.Models;

namespace TwitchDropsBot.Core.Tests;

public class DistributionTypeTests
{
    [Theory]
    [InlineData("DIRECT_ENTITLEMENT", DistributionType.DIRECT_ENTITLEMENT)]
    [InlineData("BADGE", DistributionType.BADGE)]
    [InlineData("EMOTE", DistributionType.EMOTE)]
    [InlineData("CODE", DistributionType.CODE)]
    [InlineData("badge", DistributionType.BADGE)]
    [InlineData(" Code ", DistributionType.CODE)]
    public void DropsReward_Deserialize_KnownDistributionType(string value, DistributionType expected)
    {
        var json = $"{{\"id\":\"reward-1\",\"distributionType\":\"{value}\"}}";

        var reward = JsonSerializer.Deserialize<DropsReward>(json);

        Assert.NotNull(reward);
        Assert.Equal(expected, reward!.DistributionType);
    }

    [Theory]
    [InlineData("\"MYSTERY_GIFT\"")]
    [InlineData("\"UNKNOWN\"")]
    [InlineData("\"\"")]
    [InlineData("\"   \"")]
    [InlineData("null")]
    [InlineData("5")]
    [InlineData("\"5\"")]
    public void DropsReward_Deserialize_UnknownOrEmptyDistributionType_MapsToUnknown(string jsonValue)
    {
        var json = $"{{\"id\":\"reward-1\",\"distributionType\":{jsonValue}}}";

        var reward = JsonSerializer.Deserialize<DropsReward>(json);

        Assert.NotNull(reward);
        Assert.Equal(DistributionType.UNKNOWN, reward!.DistributionType);
    }

    [Fact]
    public void DropsReward_Deserialize_MissingDistributionType_MapsToUnknown()
    {
        var reward = JsonSerializer.Deserialize<DropsReward>("{\"id\":\"reward-1\"}");

        Assert.NotNull(reward);
        Assert.Equal(DistributionType.UNKNOWN, reward!.DistributionType);
    }

    [Theory]
    [InlineData(DistributionType.DIRECT_ENTITLEMENT, "\"DIRECT_ENTITLEMENT\"")]
    [InlineData(DistributionType.BADGE, "\"BADGE\"")]
    [InlineData(DistributionType.EMOTE, "\"EMOTE\"")]
    [InlineData(DistributionType.CODE, "\"CODE\"")]
    [InlineData(DistributionType.UNKNOWN, "\"UNKNOWN\"")]
    public void DistributionType_Serialize_WritesKnownName(DistributionType value, string expectedJson)
    {
        Assert.Equal(expectedJson, JsonSerializer.Serialize(value, new JsonSerializerOptions
        {
            Converters = { new DistributionTypeJsonConverter() }
        }));
    }

    [Fact]
    public void DropsReward_Serialize_UsesConverterAttribute()
    {
        var reward = new DropsReward { Id = "reward-1", DistributionType = DistributionType.UNKNOWN };

        var json = JsonSerializer.Serialize(reward);

        Assert.Contains("\"distributionType\":\"UNKNOWN\"", json);
    }
}
