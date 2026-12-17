using TwitchDropsBot.Core.Platform.Shared.Bots;

namespace TwitchDropsBot.Core.Tests;

public class BotErrorTextTests
{
    [Theory]
    [InlineData(120, "2 min")]
    [InlineData(90, "2 min")]
    [InlineData(60, "1 min")]
    [InlineData(45, "45 s")]
    [InlineData(1, "1 s")]
    public void FormatRetryWait_UsesWholeMinutesOrSeconds(int seconds, string expected)
    {
        Assert.Equal(expected, BotErrorText.FormatRetryWait(TimeSpan.FromSeconds(seconds)));
    }

    [Fact]
    public void FormatRetryWait_ZeroOrNegative_IsAtLeastOneSecond()
    {
        Assert.Equal("1 s", BotErrorText.FormatRetryWait(TimeSpan.Zero));
        Assert.Equal("1 s", BotErrorText.FormatRetryWait(TimeSpan.FromSeconds(-5)));
    }
}
