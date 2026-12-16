using TwitchDropsBot.Core.Platform.Shared.Settings;

namespace TwitchDropsBot.Core.Platform.Kick.Settings;

/// <summary>
/// Pure helpers for adding, replacing and finding Kick accounts in bot settings.
/// </summary>
public static class KickAccountSettingsEditor
{
    public static bool Matches(string? id, string? login, string? otherId, string? otherLogin)
        => AccountSettingsEditorHelpers.Matches(id, login, otherId, otherLogin);

    public static KickUserSettings? Find(BotSettings? settings, string? id, string? login)
        => AccountSettingsEditorHelpers.Find(settings?.KickSettings?.KickUsers, id, login);

    /// <summary>
    /// Finds an existing account by id (falling back to login for legacy entries without ids), preserves its
    /// preferences and enabled flag, then replaces the stored entry with the authenticated account.
    /// </summary>
    public static void Upsert(BotSettings settings, KickUserSettings user)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(user);

        settings.KickSettings ??= new KickSettings();
        var users = settings.KickSettings.KickUsers
            ?? throw new InvalidOperationException("Kick settings do not contain a user list.");

        var existing = AccountSettingsEditorHelpers.Find(users, user.Id, user.Login);
        if (existing != null)
            AccountSettingsEditorHelpers.PreserveExistingDefaults(existing, user);

        users.RemoveAll(existing => existing != null && Matches(existing.Id, existing.Login, user.Id, user.Login));

        user.FavouriteGames ??= new List<string>();
        user.AvoidGames ??= new List<string>();
        user.PreferredChannels ??= new List<string>();
        user.ManualChannel ??= string.Empty;

        users.Add(user);
    }
}
