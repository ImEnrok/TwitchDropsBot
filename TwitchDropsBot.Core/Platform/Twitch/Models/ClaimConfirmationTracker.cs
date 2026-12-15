namespace TwitchDropsBot.Core.Platform.Twitch.Models;

/// <summary>
/// Remembers drop instance ids whose claim was not confirmed by the inventory, so they are not
/// retried for a cool-down period (8 hours by default).
/// </summary>
public sealed class ClaimConfirmationTracker
{
    public static readonly TimeSpan DefaultRetryDelay = TimeSpan.FromHours(8);

    private readonly Dictionary<string, DateTime> _unconfirmed = new(StringComparer.Ordinal);
    private readonly Func<DateTime> _utcNow;
    private readonly TimeSpan _retryDelay;

    public ClaimConfirmationTracker(Func<DateTime>? utcNow = null, TimeSpan? retryDelay = null)
    {
        _utcNow = utcNow ?? (() => DateTime.UtcNow);
        _retryDelay = retryDelay ?? DefaultRetryDelay;
        if (_retryDelay <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(retryDelay), "Retry delay must be positive.");
        }
    }

    public int PendingCount => _unconfirmed.Count;

    public bool IsUnconfirmed(string? dropInstanceId)
    {
        if (string.IsNullOrWhiteSpace(dropInstanceId))
        {
            return false;
        }

        if (!_unconfirmed.TryGetValue(dropInstanceId, out var unconfirmedAtUtc))
        {
            return false;
        }

        if (_utcNow() - unconfirmedAtUtc >= _retryDelay)
        {
            _unconfirmed.Remove(dropInstanceId);
            return false;
        }

        return true;
    }

    public void MarkUnconfirmed(string? dropInstanceId)
    {
        if (string.IsNullOrWhiteSpace(dropInstanceId))
        {
            return;
        }

        _unconfirmed[dropInstanceId] = _utcNow();
    }

    public void MarkConfirmed(string? dropInstanceId)
    {
        if (string.IsNullOrWhiteSpace(dropInstanceId))
        {
            return;
        }

        _unconfirmed.Remove(dropInstanceId);
    }
}

public static class ClaimConfirmation
{
    /// <summary>
    /// A claim counts only once the refreshed inventory reports the drop as claimed. A campaign or
    /// drop that disappeared from the inventory is treated as claimed as well.
    /// </summary>
    public static bool IsDropClaimConfirmed(Inventory refreshedInventory, DropCampaign campaign, TimeBasedDrop drop)
    {
        var refreshedCampaign = refreshedInventory.DropCampaignsInProgress?
            .FirstOrDefault(candidate => candidate is not null &&
                string.Equals(candidate.Id, campaign.Id, StringComparison.Ordinal));
        var refreshedDrop = refreshedCampaign?.TimeBasedDrops?
            .FirstOrDefault(candidate => candidate is not null &&
                string.Equals(candidate.Id, drop.Id, StringComparison.Ordinal));

        return refreshedDrop is null || refreshedDrop.Self?.IsClaimed == true;
    }
}
