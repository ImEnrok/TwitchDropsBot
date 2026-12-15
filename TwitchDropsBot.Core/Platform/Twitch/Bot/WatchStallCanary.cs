namespace TwitchDropsBot.Core.Platform.Twitch.Bot;

public enum WatchStallAction
{
    None,
    ResetSession,
    SwitchChannel,
}

/// <summary>
/// Pure time-based stall detector for a watch session. Progress means the watched drop
/// minutes increased; elapsed time alone never resets the stall timer.
/// </summary>
public sealed class WatchStallCanary
{
    public static readonly TimeSpan DefaultStallThreshold = TimeSpan.FromMinutes(12);
    public static readonly TimeSpan DefaultSwitchThreshold = TimeSpan.FromMinutes(18);

    private int? _lastMinutes;
    private DateTime _lastProgressUtc;
    private bool _resetFired;
    private bool _notified;

    public TimeSpan StallThreshold { get; }
    public TimeSpan SwitchThreshold { get; }

    public WatchStallCanary(TimeSpan? stallThreshold = null, TimeSpan? switchThreshold = null)
    {
        StallThreshold = stallThreshold ?? DefaultStallThreshold;
        SwitchThreshold = switchThreshold ?? DefaultSwitchThreshold;

        if (StallThreshold <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(stallThreshold), StallThreshold,
                "Stall threshold must be positive.");
        }

        if (SwitchThreshold < StallThreshold)
        {
            throw new ArgumentOutOfRangeException(nameof(switchThreshold), SwitchThreshold,
                "Switch threshold must not be shorter than the stall threshold.");
        }
    }

    /// <summary>
    /// Records the currently observed watched minutes. Increasing minutes reset the stall
    /// episode and notification state; unchanged or lower values leave the timer running.
    /// </summary>
    public void RecordProgress(int minutes, DateTime utcNow)
    {
        if (_lastMinutes is null || minutes > _lastMinutes.Value)
        {
            _lastMinutes = minutes;
            _lastProgressUtc = utcNow;
            _resetFired = false;
            _notified = false;
        }
    }

    /// <summary>
    /// Returns what the caller should do for the current stall state:
    /// ResetSession once at the stall threshold, SwitchChannel at the switch threshold.
    /// </summary>
    public WatchStallAction Evaluate(DateTime utcNow)
    {
        if (_lastMinutes is null)
        {
            return WatchStallAction.None;
        }

        var elapsed = utcNow - _lastProgressUtc;

        if (elapsed >= SwitchThreshold)
        {
            ResetEpisode(utcNow);
            return WatchStallAction.SwitchChannel;
        }

        if (elapsed >= StallThreshold && !_resetFired)
        {
            _resetFired = true;
            return WatchStallAction.ResetSession;
        }

        return WatchStallAction.None;
    }

    /// <summary>
    /// Returns true exactly once per stall episode so the caller can send a single notice.
    /// Resets after progress increases or after a channel switch.
    /// </summary>
    public bool NotifyOnce()
    {
        if (_notified)
        {
            return false;
        }

        _notified = true;
        return true;
    }

    private void ResetEpisode(DateTime utcNow)
    {
        _lastProgressUtc = utcNow;
        _resetFired = false;
        _notified = false;
    }
}
