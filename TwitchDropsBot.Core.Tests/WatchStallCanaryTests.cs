using TwitchDropsBot.Core.Platform.Twitch.Bot;

namespace TwitchDropsBot.Core.Tests;

public class WatchStallCanaryTests
{
    private static readonly DateTime T0 = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void DefaultThresholds_Are12And18Minutes()
    {
        var canary = new WatchStallCanary();

        Assert.Equal(TimeSpan.FromMinutes(12), canary.StallThreshold);
        Assert.Equal(TimeSpan.FromMinutes(18), canary.SwitchThreshold);
    }

    [Fact]
    public void NoProgress_FiresResetOnceAtStallThreshold_ThenSwitchAtSwitchThreshold()
    {
        var canary = new WatchStallCanary();
        canary.RecordProgress(0, T0);

        Assert.Equal(WatchStallAction.None, canary.Evaluate(T0.AddMinutes(11).AddSeconds(59)));
        Assert.Equal(WatchStallAction.ResetSession, canary.Evaluate(T0.AddMinutes(12)));
        Assert.Equal(WatchStallAction.None, canary.Evaluate(T0.AddMinutes(12).AddSeconds(1)));
        Assert.Equal(WatchStallAction.None, canary.Evaluate(T0.AddMinutes(17).AddSeconds(59)));
        Assert.Equal(WatchStallAction.SwitchChannel, canary.Evaluate(T0.AddMinutes(18)));
    }

    [Fact]
    public void SwitchChannel_ResetsEpisode()
    {
        var canary = new WatchStallCanary();
        canary.RecordProgress(0, T0);
        var switchTime = T0.AddMinutes(18);

        Assert.Equal(WatchStallAction.SwitchChannel, canary.Evaluate(switchTime));
        Assert.Equal(WatchStallAction.None, canary.Evaluate(switchTime));
        Assert.Equal(WatchStallAction.None, canary.Evaluate(switchTime.AddMinutes(11).AddSeconds(59)));
        Assert.Equal(WatchStallAction.ResetSession, canary.Evaluate(switchTime.AddMinutes(12)));
    }

    [Fact]
    public void ProgressIncrease_ResetsStallTimer()
    {
        var canary = new WatchStallCanary();
        canary.RecordProgress(0, T0);

        Assert.Equal(WatchStallAction.None, canary.Evaluate(T0.AddMinutes(11)));
        canary.RecordProgress(1, T0.AddMinutes(11));

        Assert.Equal(WatchStallAction.None, canary.Evaluate(T0.AddMinutes(22).AddSeconds(59)));
        Assert.Equal(WatchStallAction.ResetSession, canary.Evaluate(T0.AddMinutes(23)));
    }

    [Fact]
    public void SameProgress_DoesNotResetTimer()
    {
        var canary = new WatchStallCanary();
        canary.RecordProgress(5, T0);
        canary.RecordProgress(5, T0.AddMinutes(6));

        Assert.Equal(WatchStallAction.None, canary.Evaluate(T0.AddMinutes(11).AddSeconds(59)));
        Assert.Equal(WatchStallAction.ResetSession, canary.Evaluate(T0.AddMinutes(12)));
    }

    [Fact]
    public void ProgressIncrease_AfterReset_AllowsNextResetEpisode()
    {
        var canary = new WatchStallCanary();
        canary.RecordProgress(0, T0);

        Assert.Equal(WatchStallAction.ResetSession, canary.Evaluate(T0.AddMinutes(12)));
        Assert.Equal(WatchStallAction.None, canary.Evaluate(T0.AddMinutes(13)));

        canary.RecordProgress(1, T0.AddMinutes(13));

        Assert.Equal(WatchStallAction.None, canary.Evaluate(T0.AddMinutes(24).AddSeconds(59)));
        Assert.Equal(WatchStallAction.ResetSession, canary.Evaluate(T0.AddMinutes(25)));
    }

    [Fact]
    public void NotifyOnce_ReturnsTrueOnlyOncePerEpisode_AndResetsAfterProgress()
    {
        var canary = new WatchStallCanary();
        canary.RecordProgress(0, T0);

        Assert.Equal(WatchStallAction.ResetSession, canary.Evaluate(T0.AddMinutes(12)));
        Assert.True(canary.NotifyOnce());
        Assert.False(canary.NotifyOnce());

        canary.RecordProgress(1, T0.AddMinutes(13));
        Assert.Equal(WatchStallAction.ResetSession, canary.Evaluate(T0.AddMinutes(25)));
        Assert.True(canary.NotifyOnce());
        Assert.False(canary.NotifyOnce());
    }

    [Fact]
    public void NotifyOnce_ResetsAfterSwitchChannel()
    {
        var canary = new WatchStallCanary();
        canary.RecordProgress(0, T0);

        Assert.Equal(WatchStallAction.ResetSession, canary.Evaluate(T0.AddMinutes(12)));
        Assert.True(canary.NotifyOnce());
        Assert.False(canary.NotifyOnce());

        Assert.Equal(WatchStallAction.SwitchChannel, canary.Evaluate(T0.AddMinutes(18)));
        Assert.True(canary.NotifyOnce());
        Assert.False(canary.NotifyOnce());
    }

    [Fact]
    public void JumpingStraightPastSwitchThreshold_ReturnsSwitchChannel()
    {
        var canary = new WatchStallCanary();
        canary.RecordProgress(0, T0);

        Assert.Equal(WatchStallAction.SwitchChannel, canary.Evaluate(T0.AddMinutes(19)));
    }

    [Fact]
    public void Evaluate_BeforeAnyProgress_ReturnsNone()
    {
        var canary = new WatchStallCanary();

        Assert.Equal(WatchStallAction.None, canary.Evaluate(T0.AddHours(1)));
    }

    [Fact]
    public void DropSwitch_WithLowerMinutes_DoesNotFireStallOnRealProgress()
    {
        var canary = new WatchStallCanary();
        canary.RecordProgress(20, T0, "drop-a");

        // The active drop changes: the new drop starts at 0, then progresses every minute.
        canary.RecordProgress(0, T0, "drop-b");

        for (var minute = 1; minute <= 18; minute++)
        {
            var now = T0.AddMinutes(minute);
            canary.RecordProgress(minute, now, "drop-b");
            Assert.Equal(WatchStallAction.None, canary.Evaluate(now));
        }
    }

    [Fact]
    public void DropSwitch_ResetsStallTimer_EvenWithoutProgressIncrease()
    {
        var canary = new WatchStallCanary();
        canary.RecordProgress(10, T0, "drop-a");
        var switchTime = T0.AddMinutes(11);

        canary.RecordProgress(0, switchTime, "drop-b");

        Assert.Equal(WatchStallAction.None, canary.Evaluate(switchTime.AddMinutes(11).AddSeconds(59)));
        Assert.Equal(WatchStallAction.ResetSession, canary.Evaluate(switchTime.AddMinutes(12)));
    }

    [Fact]
    public void CustomThresholds_AreUsed()
    {
        var canary = new WatchStallCanary(TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(3));
        canary.RecordProgress(0, T0);

        Assert.Equal(WatchStallAction.None, canary.Evaluate(T0.AddMinutes(1).AddSeconds(59)));
        Assert.Equal(WatchStallAction.ResetSession, canary.Evaluate(T0.AddMinutes(2)));
        Assert.Equal(WatchStallAction.SwitchChannel, canary.Evaluate(T0.AddMinutes(3)));
    }

    [Fact]
    public void InvalidThresholds_Throw()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new WatchStallCanary(TimeSpan.Zero));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new WatchStallCanary(TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(5)));
    }
}
