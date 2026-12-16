namespace TwitchDropsBot.Core.Platform.Shared.Settings;

/// <summary>
/// Shared account matching and preference-preservation rules used when re-authenticating an account.
/// </summary>
public static class AccountSettingsEditorHelpers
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

    public static T? Find<T>(IEnumerable<T>? users, string? id, string? login) where T : BaseUserSettings
    {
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
    /// Carries local per-account preferences and the enabled flag from a matched existing account onto
    /// a freshly authenticated replacement when the replacement only contains defaults.
    /// Login, Id, tokens and UniqueId on the replacement are never overwritten.
    /// </summary>
    public static void PreserveExistingDefaults(BaseUserSettings existing, BaseUserSettings replacement)
    {
        ArgumentNullException.ThrowIfNull(existing);
        ArgumentNullException.ThrowIfNull(replacement);

        replacement.Enabled = existing.Enabled;

        if (replacement.FavouriteGames == null || replacement.FavouriteGames.Count == 0)
        {
            replacement.FavouriteGames = existing.FavouriteGames is { Count: > 0 }
                ? new List<string>(existing.FavouriteGames)
                : new List<string>();
        }

        if (replacement.AvoidGames == null || replacement.AvoidGames.Count == 0)
        {
            replacement.AvoidGames = existing.AvoidGames is { Count: > 0 }
                ? new List<string>(existing.AvoidGames)
                : new List<string>();
        }

        if (replacement.PreferredChannels == null || replacement.PreferredChannels.Count == 0)
        {
            replacement.PreferredChannels = existing.PreferredChannels is { Count: > 0 }
                ? new List<string>(existing.PreferredChannels)
                : new List<string>();
        }

        if (string.IsNullOrWhiteSpace(replacement.ManualChannel) && !string.IsNullOrWhiteSpace(existing.ManualChannel))
            replacement.ManualChannel = existing.ManualChannel;
    }
}
