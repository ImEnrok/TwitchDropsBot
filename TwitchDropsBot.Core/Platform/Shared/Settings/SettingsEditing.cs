using System.Globalization;
using TwitchDropsBot.Core.Platform.Twitch.Settings;

namespace TwitchDropsBot.Core.Platform.Shared.Settings;

public static class SettingsFields
{
    public const string WebhookURL = nameof(WebhookURL);
    public const string TelegramBotToken = nameof(TelegramBotToken);
    public const string TelegramChatId = nameof(TelegramChatId);
    public const string GenericWebhookUrl = nameof(GenericWebhookUrl);
    public const string WaitingSeconds = nameof(WaitingSeconds);
    public const string AttemptToWatch = nameof(AttemptToWatch);
    public const string LogLevel = nameof(LogLevel);
    public const string ScheduleStart = nameof(ScheduleStart);
    public const string ScheduleEnd = nameof(ScheduleEnd);
}

public sealed record SettingsValidationError(string Field, string Message);

public sealed class UserSettingsDraft
{
    public string PreferredChannelsText { get; set; } = string.Empty;
    public string ManualChannel { get; set; } = string.Empty;
}

public sealed class SettingsDraft
{
    public string? WebhookURL { get; set; } = string.Empty;
    public string? TelegramBotToken { get; set; } = string.Empty;
    public string? TelegramChatId { get; set; } = string.Empty;
    public string? GenericWebhookUrl { get; set; } = string.Empty;
    public double WaitingSeconds { get; set; } = 300;
    public int AttemptToWatch { get; set; } = 5;
    public int LogLevel { get; set; } = 0;
    public bool ShowDebugLogs { get; set; }
    public bool CondensedNotifications { get; set; }
    public bool MinimizeInTray { get; set; }
    public bool CloseToTray { get; set; }
    public bool OnlyFavouriteGames { get; set; }
    public bool OnlyConnectedAccounts { get; set; }
    public string Theme { get; set; } = "System";
    public string Language { get; set; } = "en";
    public bool CheckForUpdatesOnStartup { get; set; }
    public bool HotkeysEnabled { get; set; }
    public bool ScheduleEnabled { get; set; }
    public string ScheduleStart { get; set; } = "00:00";
    public string ScheduleEnd { get; set; } = "23:59";
    public List<string> AvoidGames { get; set; } = new();
    public Dictionary<string, UserSettingsDraft> Users { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public static SettingsDraft FromSettings(BotSettings? settings)
    {
        settings ??= new BotSettings();
        settings.TwitchSettings ??= new TwitchSettings();

        var draft = new SettingsDraft
        {
            WebhookURL = settings.WebhookURL ?? string.Empty,
            TelegramBotToken = settings.TelegramBotToken ?? string.Empty,
            TelegramChatId = settings.TelegramChatId ?? string.Empty,
            GenericWebhookUrl = settings.GenericWebhookUrl ?? string.Empty,
            WaitingSeconds = settings.WaitingSeconds,
            AttemptToWatch = settings.AttemptToWatch,
            LogLevel = settings.LogLevel,
            ShowDebugLogs = settings.ShowDebugLogs,
            CondensedNotifications = settings.CondensedNotifications,
            MinimizeInTray = settings.MinimizeInTray,
            CloseToTray = settings.CloseToTray,
            OnlyFavouriteGames = settings.TwitchSettings.OnlyFavouriteGames,
            OnlyConnectedAccounts = settings.TwitchSettings.OnlyConnectedAccounts,
            Theme = SettingsDraftMapper.NormalizeTheme(settings.Theme),
            Language = SettingsDraftMapper.NormalizeLanguage(settings.Language),
            CheckForUpdatesOnStartup = settings.CheckForUpdatesOnStartup,
            HotkeysEnabled = settings.HotkeysEnabled,
            ScheduleEnabled = settings.ScheduleEnabled,
            ScheduleStart = string.IsNullOrWhiteSpace(settings.ScheduleStart) ? "00:00" : settings.ScheduleStart,
            ScheduleEnd = string.IsNullOrWhiteSpace(settings.ScheduleEnd) ? "23:59" : settings.ScheduleEnd,
            AvoidGames = (settings.AvoidGames ?? new List<string>()).ToList(),
            Users = new Dictionary<string, UserSettingsDraft>(StringComparer.OrdinalIgnoreCase)
        };

        foreach (var user in settings.TwitchSettings.TwitchUsers ?? new List<TwitchUserSettings>())
        {
            var key = SettingsDraftMapper.GetUserKey(user);
            if (string.IsNullOrEmpty(key))
                continue;

            draft.Users[key] = new UserSettingsDraft
            {
                PreferredChannelsText = string.Join(Environment.NewLine, user.PreferredChannels ?? new List<string>()),
                ManualChannel = user.ManualChannel ?? string.Empty
            };
        }

        return draft;
    }
}

public static class SettingsDraftValidator
{
    public const double MinWaitingSeconds = 30;
    public const double MaxWaitingSeconds = 3600;
    public const int MinAttemptToWatch = 1;
    public const int MaxAttemptToWatch = 20;
    public const int MinLogLevel = 0;
    public const int MaxLogLevel = 2;

    public static bool IsValidHttpUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return false;

        var trimmed = value.Trim();
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
            return false;

        return (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) &&
               !string.IsNullOrEmpty(uri.Host);
    }

    public static bool TryNormalizeScheduleTime(string? input, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(input))
            return false;

        var trimmed = input.Trim();
        var parts = trimmed.Split(':');
        if (parts.Length != 2)
            return false;

        var hourPart = parts[0];
        var minutePart = parts[1];
        if (hourPart.Length is < 1 or > 2 || minutePart.Length != 2)
            return false;

        if (!int.TryParse(hourPart, NumberStyles.None, CultureInfo.InvariantCulture, out var hours) ||
            !int.TryParse(minutePart, NumberStyles.None, CultureInfo.InvariantCulture, out var minutes))
            return false;

        if (hours is < 0 or > 23 || minutes is < 0 or > 59)
            return false;

        normalized = $"{hours:00}:{minutes:00}";
        return true;
    }

    public static IReadOnlyList<SettingsValidationError> Validate(SettingsDraft? draft)
    {
        var errors = new List<SettingsValidationError>();
        if (draft is null)
        {
            errors.Add(new SettingsValidationError(string.Empty, "Settings are missing."));
            return errors;
        }

        if (!string.IsNullOrWhiteSpace(draft.WebhookURL) && !IsValidHttpUrl(draft.WebhookURL))
            errors.Add(new SettingsValidationError(SettingsFields.WebhookURL, "Discord webhook URL must be a valid http:// or https:// URL."));

        if (!string.IsNullOrWhiteSpace(draft.GenericWebhookUrl) && !IsValidHttpUrl(draft.GenericWebhookUrl))
            errors.Add(new SettingsValidationError(SettingsFields.GenericWebhookUrl, "Generic webhook URL must be a valid http:// or https:// URL."));

        if (double.IsNaN(draft.WaitingSeconds) || double.IsInfinity(draft.WaitingSeconds) ||
            draft.WaitingSeconds < MinWaitingSeconds || draft.WaitingSeconds > MaxWaitingSeconds)
            errors.Add(new SettingsValidationError(SettingsFields.WaitingSeconds, "Waiting time must be between 30 and 3600 seconds."));

        if (draft.AttemptToWatch < MinAttemptToWatch || draft.AttemptToWatch > MaxAttemptToWatch)
            errors.Add(new SettingsValidationError(SettingsFields.AttemptToWatch, "Attempt to watch must be between 1 and 20."));

        if (draft.LogLevel < MinLogLevel || draft.LogLevel > MaxLogLevel)
            errors.Add(new SettingsValidationError(SettingsFields.LogLevel, "Log level must be between 0 and 2."));

        var startIsBlank = string.IsNullOrWhiteSpace(draft.ScheduleStart);
        if ((!startIsBlank || draft.ScheduleEnabled) && !TryNormalizeScheduleTime(draft.ScheduleStart, out _))
            errors.Add(new SettingsValidationError(SettingsFields.ScheduleStart, "Schedule start must use HH:mm format (00:00-23:59)."));

        var endIsBlank = string.IsNullOrWhiteSpace(draft.ScheduleEnd);
        if ((!endIsBlank || draft.ScheduleEnabled) && !TryNormalizeScheduleTime(draft.ScheduleEnd, out _))
            errors.Add(new SettingsValidationError(SettingsFields.ScheduleEnd, "Schedule end must use HH:mm format (00:00-23:59)."));

        return errors;
    }
}

public static class SettingsDraftMapper
{
    public static string GetUserKey(BaseUserSettings? user)
    {
        if (user is null)
            return string.Empty;
        if (!string.IsNullOrWhiteSpace(user.Id))
            return user.Id.Trim();
        return (user.Login ?? string.Empty).Trim();
    }

    public static string NormalizeTheme(string? value)
    {
        return (value ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "light" => "Light",
            "dark" => "Dark",
            _ => "System"
        };
    }

    public static string NormalizeLanguage(string? value)
    {
        var raw = (value ?? string.Empty).Trim().ToLowerInvariant();
        if (raw is "system" or "auto" or "os")
            return "system";
        return raw == "ru" ? "ru" : "en";
    }

    public static List<string> ParseChannelList(string? text)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(text))
            return result;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in text.Split(new[] { ',', ';', '\r', '\n', '\t', ' ' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var item = raw.Trim();
            if (item.Length > 0 && seen.Add(item))
                result.Add(item);
        }

        return result;
    }

    public static void Apply(SettingsDraft draft, BotSettings settings)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(settings);

        settings.WebhookURL = CleanOptional(draft.WebhookURL);
        settings.TelegramBotToken = CleanOptional(draft.TelegramBotToken);
        settings.TelegramChatId = CleanOptional(draft.TelegramChatId);
        settings.GenericWebhookUrl = CleanOptional(draft.GenericWebhookUrl);
        settings.WaitingSeconds = draft.WaitingSeconds;
        settings.AttemptToWatch = draft.AttemptToWatch;
        settings.LogLevel = draft.LogLevel;
        settings.ShowDebugLogs = draft.ShowDebugLogs;
        settings.CondensedNotifications = draft.CondensedNotifications;
        settings.MinimizeInTray = draft.MinimizeInTray;
        settings.CloseToTray = draft.CloseToTray;
        settings.Theme = NormalizeTheme(draft.Theme);
        settings.Language = NormalizeLanguage(draft.Language);
        settings.CheckForUpdatesOnStartup = draft.CheckForUpdatesOnStartup;
        settings.HotkeysEnabled = draft.HotkeysEnabled;
        settings.ScheduleEnabled = draft.ScheduleEnabled;
        settings.ScheduleStart = NormalizeScheduleTimeOrDefault(draft.ScheduleStart, "00:00");
        settings.ScheduleEnd = NormalizeScheduleTimeOrDefault(draft.ScheduleEnd, "23:59");
        settings.AvoidGames = NormalizeGameList(draft.AvoidGames);

        settings.TwitchSettings ??= new TwitchSettings();
        settings.TwitchSettings.OnlyFavouriteGames = draft.OnlyFavouriteGames;
        settings.TwitchSettings.OnlyConnectedAccounts = draft.OnlyConnectedAccounts;
        settings.TwitchSettings.TwitchUsers ??= new List<TwitchUserSettings>();

        foreach (var user in settings.TwitchSettings.TwitchUsers)
        {
            if (user is null)
                continue;

            var key = GetUserKey(user);
            if (string.IsNullOrEmpty(key) || !draft.Users.TryGetValue(key, out var userDraft) || userDraft is null)
                continue;

            user.PreferredChannels = ParseChannelList(userDraft.PreferredChannelsText);
            user.ManualChannel = (userDraft.ManualChannel ?? string.Empty).Trim();
        }
    }

    private static string CleanOptional(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim();
    }

    private static string NormalizeScheduleTimeOrDefault(string? value, string fallback)
    {
        return SettingsDraftValidator.TryNormalizeScheduleTime(value, out var normalized)
            ? normalized
            : fallback;
    }

    private static List<string> NormalizeGameList(IEnumerable<string>? games)
    {
        var result = new List<string>();
        if (games is null)
            return result;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in games)
        {
            var item = raw?.Trim();
            if (!string.IsNullOrEmpty(item) && seen.Add(item))
                result.Add(item);
        }

        return result;
    }
}
