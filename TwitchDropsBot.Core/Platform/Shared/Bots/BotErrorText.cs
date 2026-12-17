namespace TwitchDropsBot.Core.Platform.Shared.Bots;

/// <summary>
/// Human-friendly text helpers for bot error messages.
/// </summary>
public static class BotErrorText
{
    public static string FormatRetryWait(TimeSpan wait)
    {
        var totalSeconds = Math.Ceiling(Math.Max(0, wait.TotalSeconds));
        if (totalSeconds >= 60)
        {
            return $"{Math.Max(1, (int)Math.Ceiling(totalSeconds / 60.0))} min";
        }

        return $"{Math.Max(1, (int)totalSeconds)} s";
    }
}
