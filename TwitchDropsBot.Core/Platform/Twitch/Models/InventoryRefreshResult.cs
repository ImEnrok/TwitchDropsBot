namespace TwitchDropsBot.Core.Platform.Twitch.Models;

public sealed record InventoryRefreshResult(bool Success, string? ErrorMessage)
{
    public static InventoryRefreshResult Ok() => new(true, null);

    public static InventoryRefreshResult Failed(string errorMessage) => new(false, errorMessage);
}
