namespace TwitchDropsBot.Core.Platform.Twitch.Models;

public enum InventoryStatusFilter
{
    All,
    InProgress,
    ReadyToClaim,
    Claimed,
    Earned
}

public static class InventoryViewFilter
{
    public static IReadOnlyList<InventoryViewItem> Apply(
        IEnumerable<InventoryViewItem>? items,
        string? search,
        InventoryStatusFilter filter)
    {
        if (items is null)
        {
            return Array.Empty<InventoryViewItem>();
        }

        var trimmedSearch = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
        var result = new List<InventoryViewItem>();
        foreach (var item in items)
        {
            if (item is null)
            {
                continue;
            }

            if (!MatchesFilter(item, filter))
            {
                continue;
            }

            if (trimmedSearch is not null && !MatchesSearch(item, trimmedSearch))
            {
                continue;
            }

            result.Add(item);
        }

        return result;
    }

    public static bool IsReadyToClaim(InventoryViewItem? item)
    {
        if (item is null || item.IsClaimed || item.Section == InventoryViewSection.GameEvents)
        {
            return false;
        }

        return string.Equals(item.StatusText, "Ready to claim", StringComparison.OrdinalIgnoreCase)
            || (item.RequiredMinutes > 0 && item.CurrentMinutes >= item.RequiredMinutes);
    }

    public static bool IsInProgress(InventoryViewItem? item)
    {
        return item is not null
            && item.Section == InventoryViewSection.InProgress
            && !item.IsClaimed
            && !IsReadyToClaim(item);
    }

    public static bool IsEarnedOrClaimed(InventoryViewItem? item)
    {
        return item is not null
            && item.Section != InventoryViewSection.GameEvents
            && !IsReadyToClaim(item)
            && (item.Section == InventoryViewSection.Earned || item.IsClaimed);
    }

    private static bool MatchesFilter(InventoryViewItem item, InventoryStatusFilter filter)
    {
        return filter switch
        {
            InventoryStatusFilter.InProgress => IsInProgress(item),
            InventoryStatusFilter.ReadyToClaim => IsReadyToClaim(item),
            InventoryStatusFilter.Claimed => item.IsClaimed,
            InventoryStatusFilter.Earned => item.Section == InventoryViewSection.Earned,
            _ => true
        };
    }

    private static bool MatchesSearch(InventoryViewItem item, string search)
    {
        return ContainsIgnoreCase(item.Name, search)
            || ContainsIgnoreCase(item.GameName, search)
            || ContainsIgnoreCase(item.CampaignName, search);
    }

    private static bool ContainsIgnoreCase(string? value, string search)
    {
        return !string.IsNullOrEmpty(value)
            && value.Contains(search, StringComparison.OrdinalIgnoreCase);
    }
}
