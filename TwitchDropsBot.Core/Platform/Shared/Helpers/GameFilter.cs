using TwitchDropsBot.Core.Platform.Twitch.Models;

namespace TwitchDropsBot.Core.Platform.Shared.Helpers;

public static class GameFilter
{
    public static bool Matches(Game? game, IEnumerable<string>? names)
    {
        if (game is null || names is null)
        {
            return false;
        }

        var candidates = new[] { game.DisplayName, game.Name, game.Slug, game.Id };

        foreach (var rawName in names)
        {
            if (string.IsNullOrWhiteSpace(rawName))
            {
                continue;
            }

            var name = rawName.Trim();

            foreach (var candidate in candidates)
            {
                if (string.IsNullOrWhiteSpace(candidate))
                {
                    continue;
                }

                if (string.Equals(candidate.Trim(), name, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        return false;
    }
}
