namespace TwitchDropsBot.Core.Platform.Shared.Settings;

public class BaseUserSettings
{
    public string Login { get; set; }
    public string Id { get; set; }
    public bool Enabled { get; set; }
    public List<string> FavouriteGames { get; set; } = new List<string>();
    public List<string> AvoidGames { get; set; } = new List<string>();
    public List<string> PreferredChannels { get; set; } = new List<string>();
    public string? ManualChannel { get; set; } = "";
}