namespace TwitchDropsBot.Core.Platform.Shared.Bots;

/// <summary>
/// Computes cumulative randomized startup delays so many accounts do not hit platform APIs at the same instant.
/// </summary>
public static class BotStartupStagger
{
    public const double MaxJitterSeconds = 20.0;

    public static TimeSpan[] CalculateDelays(int accountCount, Random random)
    {
        ArgumentNullException.ThrowIfNull(random);

        if (accountCount <= 0)
            return Array.Empty<TimeSpan>();

        var delays = new TimeSpan[accountCount];
        delays[0] = TimeSpan.Zero;

        for (var i = 1; i < accountCount; i++)
        {
            var jitter = TimeSpan.FromSeconds(random.NextDouble() * MaxJitterSeconds);
            delays[i] = delays[i - 1] + jitter;
        }

        return delays;
    }
}
