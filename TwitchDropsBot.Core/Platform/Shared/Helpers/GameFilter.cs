using TwitchDropsBot.Core.Platform.Twitch.Models;

namespace TwitchDropsBot.Core.Platform.Shared.Helpers;

public static class GameFilter
{
    public static bool Matches(Game? game, IEnumerable<string>? names)
    {
        return GameNameMatcher.Matches(game, names);
    }
}
