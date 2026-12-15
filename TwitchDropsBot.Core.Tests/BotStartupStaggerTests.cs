using TwitchDropsBot.Core.Platform.Shared.Bots;

namespace TwitchDropsBot.Core.Tests;

public class BotStartupStaggerTests
{
    [Fact]
    public void CalculateDelays_EmptyOrSingleAccount_HasNoDelay()
    {
        Assert.Empty(BotStartupStagger.CalculateDelays(0, new Random(1)));
        Assert.Empty(BotStartupStagger.CalculateDelays(-1, new Random(1)));
        Assert.Equal(new[] { TimeSpan.Zero }, BotStartupStagger.CalculateDelays(1, new Random(1)));
    }

    [Fact]
    public void CalculateDelays_FirstIsImmediateAndDelaysAreCumulativeWithinJitterBounds()
    {
        var delays = BotStartupStagger.CalculateDelays(5, new Random(12345));

        Assert.Equal(5, delays.Length);
        Assert.Equal(TimeSpan.Zero, delays[0]);
        for (var i = 1; i < delays.Length; i++)
        {
            var delta = delays[i] - delays[i - 1];
            Assert.InRange(delta.TotalSeconds, 0, BotStartupStagger.MaxJitterSeconds);
            Assert.True(delays[i] >= delays[i - 1]);
        }
    }

    [Fact]
    public void CalculateDelays_SameSeed_IsDeterministic()
    {
        var first = BotStartupStagger.CalculateDelays(4, new Random(42));
        var second = BotStartupStagger.CalculateDelays(4, new Random(42));

        Assert.Equal(first, second);
    }

    [Fact]
    public void CalculateDelays_TotalDoesNotExceedCountTimesMaxJitter()
    {
        var delays = BotStartupStagger.CalculateDelays(10, new Random(7));

        Assert.True(delays[^1].TotalSeconds <= 9 * BotStartupStagger.MaxJitterSeconds);
    }
}
