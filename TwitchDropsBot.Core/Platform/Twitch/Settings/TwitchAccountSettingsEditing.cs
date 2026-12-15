using TwitchDropsBot.Core.Platform.Shared.Settings;

namespace TwitchDropsBot.Core.Platform.Twitch.Settings;

/// <summary>
/// Pure helpers for adding, replacing, enabling, disabling and removing Twitch accounts in bot settings.
/// </summary>
public static class TwitchAccountSettingsEditor
{
    public static bool Matches(string? id, string? login, string? otherId, string? otherLogin)
    {
        var firstId = id?.Trim();
        var secondId = otherId?.Trim();
        if (!string.IsNullOrEmpty(firstId) && !string.IsNullOrEmpty(secondId))
            return string.Equals(firstId, secondId, StringComparison.OrdinalIgnoreCase);

        var firstLogin = login?.Trim();
        var secondLogin = otherLogin?.Trim();
        return !string.IsNullOrEmpty(firstLogin) &&
               string.Equals(firstLogin, secondLogin, StringComparison.OrdinalIgnoreCase);
    }

    public static TwitchUserSettings? Find(BotSettings? settings, string? id, string? login)
    {
        var users = settings?.TwitchSettings?.TwitchUsers;
        if (users == null)
            return null;

        foreach (var user in users)
        {
            if (user != null && Matches(user.Id, user.Login, id, login))
                return user;
        }

        return null;
    }

    /// <summary>
    /// Removes an existing account with the same id (or login when ids are missing) and appends the replacement.
    /// </summary>
    public static void Upsert(BotSettings settings, TwitchUserSettings user)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(user);

        settings.TwitchSettings ??= new TwitchSettings();
        settings.TwitchSettings.TwitchUsers ??= new List<TwitchUserSettings>();

        var users = settings.TwitchSettings.TwitchUsers;
        users.RemoveAll(existing => existing != null && Matches(existing.Id, existing.Login, user.Id, user.Login));

        user.FavouriteGames ??= new List<string>();
        user.AvoidGames ??= new List<string>();
        user.PreferredChannels ??= new List<string>();
        user.ManualChannel ??= string.Empty;

        users.Add(user);
    }

    public static bool SetEnabled(BotSettings settings, string? id, string? login, bool enabled)
    {
        var target = Find(settings, id, login);
        if (target == null)
            return false;

        target.Enabled = enabled;
        return true;
    }

    public static bool Remove(BotSettings settings, string? id, string? login)
    {
        var users = settings?.TwitchSettings?.TwitchUsers;
        if (users == null)
            return false;

        return users.RemoveAll(user => user != null && Matches(user.Id, user.Login, id, login)) > 0;
    }

    public static IReadOnlyList<TwitchUserSettings> GetDisabled(BotSettings? settings)
    {
        var users = settings?.TwitchSettings?.TwitchUsers;
        if (users == null)
            return Array.Empty<TwitchUserSettings>();

        return users.Where(user => user != null && !user.Enabled).ToList();
    }

    /// <summary>
    /// Resolves the account produced by an authentication dialog. Uses the reported user when available and
    /// otherwise detects a single new or token-replaced account between snapshots, returning null when ambiguous.
    /// </summary>
    public static TwitchUserSettings? ResolveAuthenticatedUser(
        TwitchUserSettings? reportedUser,
        IReadOnlyList<TwitchUserSettings>? before,
        IEnumerable<TwitchUserSettings>? after)
    {
        if (reportedUser != null)
            return reportedUser;
        if (after == null)
            return null;

        TwitchUserSettings? match = null;
        foreach (var candidate in after)
        {
            if (candidate == null)
                continue;

            TwitchUserSettings? prior = null;
            if (before != null)
            {
                foreach (var existing in before)
                {
                    if (existing != null && Matches(existing.Id, existing.Login, candidate.Id, candidate.Login))
                    {
                        prior = existing;
                        break;
                    }
                }
            }

            var isNew = prior == null;
            var tokenChanged = prior != null &&
                               !string.Equals(prior.ClientSecret ?? string.Empty, candidate.ClientSecret ?? string.Empty, StringComparison.Ordinal);
            if (!isNew && !tokenChanged)
                continue;

            if (match != null)
                return null;

            match = candidate;
        }

        return match;
    }
}
