using System.Text.Json.Serialization;
using TwitchDropsBot.Core.Platform.Kick.Settings;
using TwitchDropsBot.Core.Platform.Twitch.Settings;

namespace TwitchDropsBot.Core.Platform.Shared.Settings;

public class BotSettings
{
    public TwitchSettings TwitchSettings { get; set; } = new TwitchSettings();
    public KickSettings KickSettings { get; set; } = new KickSettings();
    public List<string> FavouriteGames { get; set; } = new List<string>();
    public List<string> AvoidGames { get; set; } = new List<string>();
    public bool LaunchOnStartup { get; set; } = false;
    public int LogLevel { get; set; } = 0;
    public bool ShowDebugLogs { get; set; } = false;
    public string? WebhookURL { get; set; } = string.Empty;
    public double WaitingSeconds { get; set; } = TimeSpan.FromMinutes(5).TotalSeconds;
    public int AttemptToWatch { get; set; } = 5;
    public bool WatchBrowserHeadless { get; set; } = true;
    public bool MinimizeInTray { get; set; } = false;
    public bool CondensedNotifications { get; set; } = false;
    public string Theme { get; set; } = "System";
    public string Language { get; set; } = "system";
    public bool ScheduleEnabled { get; set; } = false;
    public string ScheduleStart { get; set; } = "00:00";
    public string ScheduleEnd { get; set; } = "23:59";
    public bool NotifyOnClaim { get; set; } = true;
    public bool NotifyOnNewCampaign { get; set; } = true;
    public bool NotifyOnError { get; set; } = true;
    public bool NotifyOnAuth { get; set; } = true;
    public string? TelegramBotToken { get; set; } = "";
    public string? TelegramChatId { get; set; } = "";
    public string? GenericWebhookUrl { get; set; } = "";
    public bool CloseToTray { get; set; } = false;
    public bool CheckForUpdatesOnStartup { get; set; } = false;
    public bool HotkeysEnabled { get; set; } = false;

    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public Dictionary<string, string> GameAliases { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}