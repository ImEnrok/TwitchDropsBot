using System.Text.Json;
using TwitchDropsBot.Core.Platform.Kick.Settings;
using TwitchDropsBot.Core.Platform.Twitch.Settings;

namespace TwitchDropsBot.Core.Platform.Shared.Settings;

/// <summary>
/// Safe profile export/import (no tokens, secrets or webhook URLs) plus full backup serialization.
/// </summary>
public static class ProfileBackupService
{
    public const int ProfileSchemaVersion = 1;

    private static readonly JsonSerializerOptions ProfileJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    private static readonly JsonSerializerOptions FullBackupJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    public static string ExportProfile(BotSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var document = ProfileDocument.FromSettings(settings);
        return JsonSerializer.Serialize(document, ProfileJsonOptions);
    }

    /// <summary>
    /// Merges a safe profile into <paramref name="current"/>. Global secrets and secrets of matching
    /// accounts are preserved, new accounts are added disabled without secrets, and non-secret fields
    /// are overwritten from the profile. Local accounts absent from the profile are kept untouched.
    /// </summary>
    public static BotSettings ImportProfile(BotSettings current, string json)
    {
        ArgumentNullException.ThrowIfNull(current);

        var document = ParseProfile(json);
        ApplyProfile(document, current);
        return current;
    }

    public static string ExportFullBackup(BotSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return JsonSerializer.Serialize(settings, FullBackupJsonOptions);
    }

    public static BotSettings ImportFullBackup(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new InvalidDataException("Backup file is empty.");
        }

        BotSettings? settings;
        try
        {
            settings = JsonSerializer.Deserialize<BotSettings>(json, FullBackupJsonOptions);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("Backup file is not valid settings JSON.", ex);
        }

        if (settings is null)
        {
            throw new InvalidDataException("Backup file does not contain settings.");
        }

        settings.TwitchSettings ??= new TwitchSettings();
        settings.KickSettings ??= new KickSettings();
        settings.FavouriteGames ??= new List<string>();
        settings.AvoidGames ??= new List<string>();
        settings.GameAliases ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        settings.TwitchSettings.TwitchUsers ??= new List<TwitchUserSettings>();
        return settings;
    }

    private static ProfileDocument ParseProfile(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new InvalidDataException("Profile file is empty.");
        }

        ProfileDocument? document;
        try
        {
            document = JsonSerializer.Deserialize<ProfileDocument>(json, ProfileJsonOptions);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("Profile file is not valid JSON.", ex);
        }

        if (document is null)
        {
            throw new InvalidDataException("Profile file does not contain a profile.");
        }

        if (document.SchemaVersion < 1 || document.SchemaVersion > ProfileSchemaVersion)
        {
            throw new InvalidDataException(
                $"Unsupported profile schema version {document.SchemaVersion}. Supported version is {ProfileSchemaVersion}.");
        }

        if (double.IsNaN(document.WaitingSeconds) || double.IsInfinity(document.WaitingSeconds) ||
            document.WaitingSeconds < SettingsDraftValidator.MinWaitingSeconds ||
            document.WaitingSeconds > SettingsDraftValidator.MaxWaitingSeconds)
        {
            throw new InvalidDataException(
                $"Waiting time must be between {SettingsDraftValidator.MinWaitingSeconds:0} and {SettingsDraftValidator.MaxWaitingSeconds:0} seconds.");
        }

        if (document.AttemptToWatch < SettingsDraftValidator.MinAttemptToWatch ||
            document.AttemptToWatch > SettingsDraftValidator.MaxAttemptToWatch)
        {
            throw new InvalidDataException(
                $"Attempt to watch must be between {SettingsDraftValidator.MinAttemptToWatch} and {SettingsDraftValidator.MaxAttemptToWatch}.");
        }

        if (document.LogLevel < SettingsDraftValidator.MinLogLevel ||
            document.LogLevel > SettingsDraftValidator.MaxLogLevel)
        {
            throw new InvalidDataException(
                $"Log level must be between {SettingsDraftValidator.MinLogLevel} and {SettingsDraftValidator.MaxLogLevel}.");
        }

        var startIsBlank = string.IsNullOrWhiteSpace(document.ScheduleStart);
        if ((!startIsBlank || document.ScheduleEnabled) &&
            !SettingsDraftValidator.TryNormalizeScheduleTime(document.ScheduleStart, out _))
        {
            throw new InvalidDataException("Schedule start must use HH:mm format (00:00-23:59).");
        }

        var endIsBlank = string.IsNullOrWhiteSpace(document.ScheduleEnd);
        if ((!endIsBlank || document.ScheduleEnabled) &&
            !SettingsDraftValidator.TryNormalizeScheduleTime(document.ScheduleEnd, out _))
        {
            throw new InvalidDataException("Schedule end must use HH:mm format (00:00-23:59).");
        }

        return document;
    }

    private static void ApplyProfile(ProfileDocument document, BotSettings current)
    {
        current.FavouriteGames = CopyStrings(document.FavouriteGames);
        current.AvoidGames = CopyStrings(document.AvoidGames);
        current.LaunchOnStartup = document.LaunchOnStartup;
        current.LogLevel = document.LogLevel;
        current.ShowDebugLogs = document.ShowDebugLogs;
        current.WaitingSeconds = document.WaitingSeconds;
        current.AttemptToWatch = document.AttemptToWatch;
        current.WatchBrowserHeadless = document.WatchBrowserHeadless;
        current.MinimizeInTray = document.MinimizeInTray;
        current.CondensedNotifications = document.CondensedNotifications;
        current.Theme = string.IsNullOrWhiteSpace(document.Theme) ? "System" : document.Theme;
        current.Language = string.IsNullOrWhiteSpace(document.Language) ? "en" : document.Language;
        current.ScheduleEnabled = document.ScheduleEnabled;
        current.ScheduleStart = SettingsDraftValidator.TryNormalizeScheduleTime(document.ScheduleStart, out var scheduleStart)
            ? scheduleStart
            : "00:00";
        current.ScheduleEnd = SettingsDraftValidator.TryNormalizeScheduleTime(document.ScheduleEnd, out var scheduleEnd)
            ? scheduleEnd
            : "23:59";
        current.NotifyOnClaim = document.NotifyOnClaim;
        current.NotifyOnNewCampaign = document.NotifyOnNewCampaign;
        current.NotifyOnError = document.NotifyOnError;
        current.NotifyOnAuth = document.NotifyOnAuth;
        current.CloseToTray = document.CloseToTray;
        current.CheckForUpdatesOnStartup = document.CheckForUpdatesOnStartup;
        current.HotkeysEnabled = document.HotkeysEnabled;
        // Global secrets (WebhookURL, TelegramBotToken, TelegramChatId, GenericWebhookUrl) stay as-is.

        var aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (document.GameAliases is not null)
        {
            foreach (var pair in document.GameAliases)
            {
                if (!string.IsNullOrWhiteSpace(pair.Key))
                {
                    aliases[pair.Key.Trim()] = pair.Value ?? string.Empty;
                }
            }
        }
        current.GameAliases = aliases;

        ApplyTwitchProfile(document.TwitchSettings ?? new TwitchProfileSettings(), current);
        ApplyKickProfile(document.KickSettings ?? new KickProfileSettings(), current);
    }

    private static void ApplyTwitchProfile(TwitchProfileSettings profile, BotSettings current)
    {
        current.TwitchSettings ??= new TwitchSettings();
        var target = current.TwitchSettings;
        target.OnlyFavouriteGames = profile.OnlyFavouriteGames;
        target.OnlyConnectedAccounts = profile.OnlyConnectedAccounts;
        target.MinimizeInTray = profile.MinimizeInTray;
        target.ForceTryWithTags = profile.ForceTryWithTags;
        target.AvoidCampaign = CopyStrings(profile.AvoidCampaign);
        if (!string.IsNullOrWhiteSpace(profile.WatchManager))
        {
            target.WatchManager = profile.WatchManager;
        }

        var existing = (target.TwitchUsers ?? new List<TwitchUserSettings>())
            .Where(user => user is not null)
            .ToList();
        var used = new HashSet<TwitchUserSettings>();
        var merged = new List<TwitchUserSettings>();

        foreach (var profileUser in profile.TwitchUsers ?? new List<TwitchProfileUser>())
        {
            if (profileUser is null || (string.IsNullOrWhiteSpace(profileUser.Login) && string.IsNullOrWhiteSpace(profileUser.Id)))
            {
                continue;
            }

            var match = FindExistingTwitchUser(existing, used, profileUser);
            if (match is not null)
            {
                used.Add(match);
                // ClientSecret and UniqueId are preserved from the current settings.
                match.Login = !string.IsNullOrWhiteSpace(profileUser.Login) ? profileUser.Login : match.Login;
                match.Id = !string.IsNullOrWhiteSpace(profileUser.Id) ? profileUser.Id : match.Id;
                match.Enabled = profileUser.Enabled;
                match.FavouriteGames = CopyStrings(profileUser.FavouriteGames);
                match.AvoidGames = CopyStrings(profileUser.AvoidGames);
                match.PreferredChannels = CopyStrings(profileUser.PreferredChannels);
                match.ManualChannel = profileUser.ManualChannel ?? string.Empty;
                merged.Add(match);
            }
            else
            {
                merged.Add(new TwitchUserSettings
                {
                    Login = profileUser.Login ?? string.Empty,
                    Id = profileUser.Id ?? string.Empty,
                    Enabled = false,
                    ClientSecret = string.Empty,
                    UniqueId = string.Empty,
                    FavouriteGames = CopyStrings(profileUser.FavouriteGames),
                    AvoidGames = CopyStrings(profileUser.AvoidGames),
                    PreferredChannels = CopyStrings(profileUser.PreferredChannels),
                    ManualChannel = profileUser.ManualChannel ?? string.Empty
                });
            }
        }

        foreach (var user in existing)
        {
            if (!used.Contains(user))
            {
                merged.Add(user);
            }
        }

        target.TwitchUsers = merged;
    }

    private static void ApplyKickProfile(KickProfileSettings profile, BotSettings current)
    {
        current.KickSettings ??= new KickSettings();
        var target = current.KickSettings;
        if (!string.IsNullOrWhiteSpace(profile.WatchManager))
        {
            target.WatchManager = profile.WatchManager;
        }

        if (target.KickUsers is null)
        {
            return;
        }

        var existing = target.KickUsers
            .Where(user => user is not null)
            .ToList();
        var used = new HashSet<KickUserSettings>();
        var merged = new List<KickUserSettings>();

        foreach (var profileUser in profile.KickUsers ?? new List<KickProfileUser>())
        {
            if (profileUser is null || (string.IsNullOrWhiteSpace(profileUser.Login) && string.IsNullOrWhiteSpace(profileUser.Id)))
            {
                continue;
            }

            var match = FindExistingKickUser(existing, used, profileUser);
            if (match is not null)
            {
                used.Add(match);
                // BearerToken is preserved from the current settings.
                match.Login = !string.IsNullOrWhiteSpace(profileUser.Login) ? profileUser.Login : match.Login;
                match.Id = !string.IsNullOrWhiteSpace(profileUser.Id) ? profileUser.Id : match.Id;
                match.Enabled = profileUser.Enabled;
                match.FavouriteGames = CopyStrings(profileUser.FavouriteGames);
                match.AvoidGames = CopyStrings(profileUser.AvoidGames);
                match.PreferredChannels = CopyStrings(profileUser.PreferredChannels);
                match.ManualChannel = profileUser.ManualChannel ?? string.Empty;
                merged.Add(match);
            }
            else
            {
                merged.Add(new KickUserSettings
                {
                    Login = profileUser.Login ?? string.Empty,
                    Id = profileUser.Id ?? string.Empty,
                    Enabled = false,
                    BearerToken = string.Empty,
                    FavouriteGames = CopyStrings(profileUser.FavouriteGames),
                    AvoidGames = CopyStrings(profileUser.AvoidGames),
                    PreferredChannels = CopyStrings(profileUser.PreferredChannels),
                    ManualChannel = profileUser.ManualChannel ?? string.Empty
                });
            }
        }

        foreach (var user in existing)
        {
            if (!used.Contains(user))
            {
                merged.Add(user);
            }
        }

        target.KickUsers.Clear();
        target.KickUsers.AddRange(merged);
    }

    private static TwitchUserSettings? FindExistingTwitchUser(
        IReadOnlyList<TwitchUserSettings> existing,
        HashSet<TwitchUserSettings> used,
        TwitchProfileUser profileUser)
    {
        if (!string.IsNullOrWhiteSpace(profileUser.Id))
        {
            return existing.FirstOrDefault(user =>
                !used.Contains(user) &&
                string.Equals((user.Id ?? string.Empty).Trim(), profileUser.Id.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(profileUser.Login))
        {
            return existing.FirstOrDefault(user =>
                !used.Contains(user) &&
                string.Equals((user.Login ?? string.Empty).Trim(), profileUser.Login.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        return null;
    }

    private static KickUserSettings? FindExistingKickUser(
        IReadOnlyList<KickUserSettings> existing,
        HashSet<KickUserSettings> used,
        KickProfileUser profileUser)
    {
        if (!string.IsNullOrWhiteSpace(profileUser.Id))
        {
            return existing.FirstOrDefault(user =>
                !used.Contains(user) &&
                string.Equals((user.Id ?? string.Empty).Trim(), profileUser.Id.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(profileUser.Login))
        {
            return existing.FirstOrDefault(user =>
                !used.Contains(user) &&
                string.Equals((user.Login ?? string.Empty).Trim(), profileUser.Login.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        return null;
    }

    private static List<string> CopyStrings(IEnumerable<string>? values)
    {
        var result = new List<string>();
        if (values is null)
        {
            return result;
        }

        foreach (var value in values)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                result.Add(value);
            }
        }

        return result;
    }

    private sealed class ProfileDocument
    {
        public int SchemaVersion { get; set; }
        public DateTime ExportedAtUtc { get; set; }
        public List<string> FavouriteGames { get; set; } = new();
        public List<string> AvoidGames { get; set; } = new();
        public bool LaunchOnStartup { get; set; }
        public int LogLevel { get; set; }
        public bool ShowDebugLogs { get; set; }
        public double WaitingSeconds { get; set; } = TimeSpan.FromMinutes(5).TotalSeconds;
        public int AttemptToWatch { get; set; } = 5;
        public bool WatchBrowserHeadless { get; set; } = true;
        public bool MinimizeInTray { get; set; }
        public bool CondensedNotifications { get; set; }
        public string Theme { get; set; } = "System";
        public string Language { get; set; } = "en";
        public bool ScheduleEnabled { get; set; }
        public string ScheduleStart { get; set; } = "00:00";
        public string ScheduleEnd { get; set; } = "23:59";
        public bool NotifyOnClaim { get; set; } = true;
        public bool NotifyOnNewCampaign { get; set; } = true;
        public bool NotifyOnError { get; set; } = true;
        public bool NotifyOnAuth { get; set; } = true;
        public bool CloseToTray { get; set; }
        public bool CheckForUpdatesOnStartup { get; set; }
        public bool HotkeysEnabled { get; set; }
        public Dictionary<string, string> GameAliases { get; set; } = new();
        public TwitchProfileSettings TwitchSettings { get; set; } = new();
        public KickProfileSettings KickSettings { get; set; } = new();

        public static ProfileDocument FromSettings(BotSettings settings)
        {
            var twitch = settings.TwitchSettings ?? new TwitchSettings();
            var kick = settings.KickSettings ?? new KickSettings();
            return new ProfileDocument
            {
                SchemaVersion = ProfileSchemaVersion,
                ExportedAtUtc = DateTime.UtcNow,
                FavouriteGames = CopyStrings(settings.FavouriteGames),
                AvoidGames = CopyStrings(settings.AvoidGames),
                LaunchOnStartup = settings.LaunchOnStartup,
                LogLevel = settings.LogLevel,
                ShowDebugLogs = settings.ShowDebugLogs,
                WaitingSeconds = settings.WaitingSeconds,
                AttemptToWatch = settings.AttemptToWatch,
                WatchBrowserHeadless = settings.WatchBrowserHeadless,
                MinimizeInTray = settings.MinimizeInTray,
                CondensedNotifications = settings.CondensedNotifications,
                Theme = settings.Theme,
                Language = settings.Language,
                ScheduleEnabled = settings.ScheduleEnabled,
                ScheduleStart = settings.ScheduleStart,
                ScheduleEnd = settings.ScheduleEnd,
                NotifyOnClaim = settings.NotifyOnClaim,
                NotifyOnNewCampaign = settings.NotifyOnNewCampaign,
                NotifyOnError = settings.NotifyOnError,
                NotifyOnAuth = settings.NotifyOnAuth,
                CloseToTray = settings.CloseToTray,
                CheckForUpdatesOnStartup = settings.CheckForUpdatesOnStartup,
                HotkeysEnabled = settings.HotkeysEnabled,
                GameAliases = new Dictionary<string, string>(
                    settings.GameAliases ?? new Dictionary<string, string>(),
                    StringComparer.OrdinalIgnoreCase),
                TwitchSettings = new TwitchProfileSettings
                {
                    AvoidCampaign = CopyStrings(twitch.AvoidCampaign),
                    OnlyFavouriteGames = twitch.OnlyFavouriteGames,
                    MinimizeInTray = twitch.MinimizeInTray,
                    ForceTryWithTags = twitch.ForceTryWithTags,
                    OnlyConnectedAccounts = twitch.OnlyConnectedAccounts,
                    WatchManager = twitch.WatchManager,
                    TwitchUsers = (twitch.TwitchUsers ?? new List<TwitchUserSettings>())
                        .Where(user => user is not null)
                        .Select(user => new TwitchProfileUser
                        {
                            Login = user.Login,
                            Id = user.Id,
                            Enabled = user.Enabled,
                            FavouriteGames = CopyStrings(user.FavouriteGames),
                            AvoidGames = CopyStrings(user.AvoidGames),
                            PreferredChannels = CopyStrings(user.PreferredChannels),
                            ManualChannel = user.ManualChannel
                        })
                        .ToList()
                },
                KickSettings = new KickProfileSettings
                {
                    WatchManager = kick.WatchManager,
                    KickUsers = (kick.KickUsers ?? new List<KickUserSettings>())
                        .Where(user => user is not null)
                        .Select(user => new KickProfileUser
                        {
                            Login = user.Login,
                            Id = user.Id,
                            Enabled = user.Enabled,
                            FavouriteGames = CopyStrings(user.FavouriteGames),
                            AvoidGames = CopyStrings(user.AvoidGames),
                            PreferredChannels = CopyStrings(user.PreferredChannels),
                            ManualChannel = user.ManualChannel
                        })
                        .ToList()
                }
            };
        }
    }

    private sealed class TwitchProfileSettings
    {
        public List<TwitchProfileUser> TwitchUsers { get; set; } = new();
        public List<string> AvoidCampaign { get; set; } = new();
        public bool OnlyFavouriteGames { get; set; }
        public bool MinimizeInTray { get; set; } = true;
        public bool ForceTryWithTags { get; set; }
        public bool OnlyConnectedAccounts { get; set; }
        public string WatchManager { get; set; } = string.Empty;
    }

    private sealed class TwitchProfileUser
    {
        public string Login { get; set; } = string.Empty;
        public string Id { get; set; } = string.Empty;
        public bool Enabled { get; set; }
        public List<string> FavouriteGames { get; set; } = new();
        public List<string> AvoidGames { get; set; } = new();
        public List<string> PreferredChannels { get; set; } = new();
        public string? ManualChannel { get; set; } = string.Empty;
    }

    private sealed class KickProfileSettings
    {
        public List<KickProfileUser> KickUsers { get; set; } = new();
        public string WatchManager { get; set; } = string.Empty;
    }

    private sealed class KickProfileUser
    {
        public string Login { get; set; } = string.Empty;
        public string Id { get; set; } = string.Empty;
        public bool Enabled { get; set; }
        public List<string> FavouriteGames { get; set; } = new();
        public List<string> AvoidGames { get; set; } = new();
        public List<string> PreferredChannels { get; set; } = new();
        public string? ManualChannel { get; set; } = string.Empty;
    }
}
