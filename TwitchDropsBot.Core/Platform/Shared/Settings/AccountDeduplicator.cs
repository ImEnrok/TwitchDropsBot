using TwitchDropsBot.Core.Platform.Kick.Settings;
using TwitchDropsBot.Core.Platform.Twitch.Settings;

namespace TwitchDropsBot.Core.Platform.Shared.Settings;

public sealed record AccountIdentity(string Platform, string? Login, string? Id, bool Enabled);

public static class AccountDeduplicator
{
    public static string NormalizeLogin(string? login)
    {
        return login?.Trim().ToLowerInvariant() ?? string.Empty;
    }

    public static string NormalizeId(string? id)
    {
        return id?.Trim() ?? string.Empty;
    }

    public static string NormalizePlatform(string? platform)
    {
        var normalized = platform?.Trim().ToLowerInvariant();
        return string.IsNullOrEmpty(normalized) ? "unknown" : normalized;
    }

    public static IReadOnlyList<AccountIdentity> Flatten(BotSettings? settings)
    {
        var accounts = new List<AccountIdentity>();
        if (settings is null)
            return accounts;

        foreach (var user in settings.TwitchSettings?.TwitchUsers ?? new List<TwitchUserSettings>())
            accounts.Add(new AccountIdentity("twitch", user.Login, user.Id, user.Enabled));

        foreach (var user in settings.KickSettings?.KickUsers ?? new List<KickUserSettings>())
            accounts.Add(new AccountIdentity("kick", user.Login, user.Id, user.Enabled));

        return accounts;
    }

    public static IReadOnlyList<string> FindDuplicates(IEnumerable<AccountIdentity> accounts)
    {
        var duplicates = new List<string>();
        if (accounts is null)
            return duplicates;

        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenLogins = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var account in accounts)
        {
            if (account is null)
                continue;

            var platform = NormalizePlatform(account.Platform);
            var id = NormalizeId(account.Id);
            var login = NormalizeLogin(account.Login);

            var duplicateById = id.Length > 0 && seenIds.Contains($"{platform}|{id}");
            var duplicateByLogin = login.Length > 0 && seenLogins.Contains($"{platform}|{login}");

            if (duplicateById || duplicateByLogin)
            {
                var reason = duplicateById ? "id" : "login";
                duplicates.Add(
                    $"Duplicate {platform} account '{account.Login ?? string.Empty}' (id '{account.Id ?? string.Empty}') by {reason}.");
            }

            if (id.Length > 0)
                seenIds.Add($"{platform}|{id}");
            if (login.Length > 0)
                seenLogins.Add($"{platform}|{login}");
        }

        return duplicates;
    }

    public static List<T> SelectUnique<T>(
        IEnumerable<T> accounts,
        string platform,
        Func<T, BaseUserSettings> settingsSelector,
        Action<string>? onDuplicate = null) where T : class
    {
        if (accounts is null)
            return new List<T>();
        ArgumentNullException.ThrowIfNull(settingsSelector);

        var result = new List<T>();
        var normalizedPlatform = NormalizePlatform(platform);
        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenLogins = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var account in accounts)
        {
            if (account is null)
                continue;

            var settings = settingsSelector(account);
            var id = NormalizeId(settings?.Id);
            var login = NormalizeLogin(settings?.Login);

            if ((id.Length > 0 && seenIds.Contains(id)) || (login.Length > 0 && seenLogins.Contains(login)))
            {
                onDuplicate?.Invoke(
                    $"Skipping duplicate {normalizedPlatform} account '{settings?.Login ?? string.Empty}' (id '{settings?.Id ?? string.Empty}').");
                continue;
            }

            if (id.Length > 0)
                seenIds.Add(id);
            if (login.Length > 0)
                seenLogins.Add(login);
            result.Add(account);
        }

        return result;
    }
}
