namespace TwitchDropsBot.Core.Platform.Twitch.Bot;

public enum CampaignNoteKind
{
    Completed,
    NoLiveChannel,
    NotEnoughTime,
    NoWatchableDrops,
    NotConnected,
    WatchedNotClaimed,
    CategoryNotFound
}

public sealed record CampaignNote(CampaignNoteKind Kind, DateTime NotedAtUtc, string? Detail = null)
{
    public string ToDisplayText() => CampaignNoteText.Describe(Kind);

    public string ToTooltipText() => CampaignNoteText.DescribeTooltip(Kind);
}

public static class CampaignNoteText
{
    public static string Describe(CampaignNoteKind kind) => kind switch
    {
        CampaignNoteKind.Completed => "Completed",
        CampaignNoteKind.NoLiveChannel => "No live channel",
        CampaignNoteKind.NotEnoughTime => "Not enough time",
        CampaignNoteKind.NoWatchableDrops => "No watchable drops",
        CampaignNoteKind.NotConnected => "Account not linked",
        CampaignNoteKind.WatchedNotClaimed => "Watched but not claimed",
        CampaignNoteKind.CategoryNotFound => "Category not found",
        _ => kind.ToString()
    };

    public static string DescribeTooltip(CampaignNoteKind kind) => kind switch
    {
        CampaignNoteKind.Completed => "Bot: Completed",
        CampaignNoteKind.NoLiveChannel => "Bot skipped: No live channel",
        CampaignNoteKind.NotEnoughTime => "Bot skipped: Not enough time",
        CampaignNoteKind.NoWatchableDrops => "Bot skipped: No watchable drops",
        CampaignNoteKind.NotConnected => "Bot skipped: Account not linked",
        CampaignNoteKind.WatchedNotClaimed => "Bot: Watched but not claimed",
        CampaignNoteKind.CategoryNotFound => "Bot skipped: Category not found",
        _ => $"Bot: {kind}"
    };
}
