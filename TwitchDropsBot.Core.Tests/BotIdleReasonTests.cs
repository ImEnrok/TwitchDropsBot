using System.ComponentModel;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TwitchDropsBot.Core.Platform.Shared.Bots;
using TwitchDropsBot.Core.Platform.Shared.Services;
using TwitchDropsBot.Core.Platform.Shared.Settings;
using TwitchDropsBot.Core.Platform.Twitch.Bot;

namespace TwitchDropsBot.Core.Tests;

public class BotIdleReasonTests
{
    private sealed class TestBotUser : BotUser
    {
        public TestBotUser(BaseUserSettings settings, IOptionsMonitor<BotSettings> botSettings)
            : base(settings, botSettings, NullLogger.Instance)
        {
        }

        public override Task StartBot() => Task.CompletedTask;

        public override void Close()
        {
        }
    }

    private sealed class TestOptionsMonitor : IOptionsMonitor<BotSettings>
    {
        public TestOptionsMonitor(BotSettings value) => CurrentValue = value;

        public BotSettings CurrentValue { get; set; }

        public BotSettings Get(string? name) => CurrentValue;

        public IDisposable OnChange(Action<BotSettings, string?> listener) => new NullDisposable();

        private sealed class NullDisposable : IDisposable
        {
            public void Dispose()
            {
            }
        }
    }

    [Theory]
    [InlineData(BotIdleReason.None, "")]
    [InlineData(BotIdleReason.CycleFinished, "Cycle finished")]
    [InlineData(BotIdleReason.NothingToWatch, "Nothing to watch")]
    [InlineData(BotIdleReason.StreamOffline, "Stream offline")]
    [InlineData(BotIdleReason.DropSessionChanged, "Drop session changed")]
    [InlineData(BotIdleReason.Switching, "Switching")]
    [InlineData(BotIdleReason.Error, "Error")]
    [InlineData(BotIdleReason.AuthRequired, "Auth required")]
    [InlineData(BotIdleReason.Paused, "Paused")]
    [InlineData(BotIdleReason.OutsideSchedule, "Outside schedule")]
    [InlineData(BotIdleReason.NoLiveChannel, "No live channel")]
    [InlineData(BotIdleReason.NotEnoughTime, "Not enough time")]
    [InlineData(BotIdleReason.InvalidToken, "Invalid token")]
    public void BotIdleReasonText_Describe_ReturnsHumanText(BotIdleReason reason, string expected)
    {
        Assert.Equal(expected, BotIdleReasonText.Describe(reason));
    }

    [Fact]
    public void BotIdleReasonText_FromPauseReason_MapsScheduleAndManualPause()
    {
        Assert.Equal(BotIdleReason.OutsideSchedule, BotIdleReasonText.FromPauseReason(FarmSchedule.OutsideWindowReason));
        Assert.Equal(BotIdleReason.Paused, BotIdleReasonText.FromPauseReason(FarmSchedule.PausedReason));
        Assert.Equal(BotIdleReason.Paused, BotIdleReasonText.FromPauseReason("something else"));
        Assert.Equal(BotIdleReason.Paused, BotIdleReasonText.FromPauseReason(null));
    }

    [Theory]
    [InlineData(CampaignNoteKind.Completed, "Completed", "Bot: Completed")]
    [InlineData(CampaignNoteKind.NoLiveChannel, "No live channel", "Bot skipped: No live channel")]
    [InlineData(CampaignNoteKind.NotEnoughTime, "Not enough time", "Bot skipped: Not enough time")]
    [InlineData(CampaignNoteKind.NoWatchableDrops, "No watchable drops", "Bot skipped: No watchable drops")]
    [InlineData(CampaignNoteKind.NotConnected, "Account not linked", "Bot skipped: Account not linked")]
    [InlineData(CampaignNoteKind.WatchedNotClaimed, "Watched but not claimed", "Bot: Watched but not claimed")]
    [InlineData(CampaignNoteKind.CategoryNotFound, "Category not found", "Bot skipped: Category not found")]
    public void CampaignNoteText_MapsKindToDisplayAndTooltip(CampaignNoteKind kind, string display, string tooltip)
    {
        Assert.Equal(display, CampaignNoteText.Describe(kind));
        Assert.Equal(tooltip, CampaignNoteText.DescribeTooltip(kind));

        var note = new CampaignNote(kind, new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc));
        Assert.Equal(tooltip, note.ToTooltipText());
    }

    [Fact]
    public void BotUser_IdleReasonNextCycleAndLastErrorAt_RaisePropertyChanged()
    {
        var user = new TestBotUser(
            new BaseUserSettings { Login = "tester", Id = "1" },
            new TestOptionsMonitor(new BotSettings()));
        var changed = new List<string?>();
        ((INotifyPropertyChanged)user).PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        var now = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);

        user.IdleReason = BotIdleReason.CycleFinished;
        user.IdleReason = BotIdleReason.CycleFinished;
        user.NextCycleAt = now;
        user.NextCycleAt = now;
        user.LastErrorAt = now;
        user.LastErrorAt = now;

        Assert.Equal(
            new[]
            {
                nameof(BotUser.IdleReason),
                nameof(BotUser.NextCycleAt),
                nameof(BotUser.LastErrorAt),
            },
            changed);
        Assert.Equal(BotIdleReason.CycleFinished, user.IdleReason);
        Assert.Equal(now, user.NextCycleAt);
        Assert.Equal(now, user.LastErrorAt);
    }

    [Fact]
    public void BotIdleReason_ContainsExpectedValues()
    {
        var names = Enum.GetNames<BotIdleReason>();
        foreach (var expected in new[]
                 {
                     "None", "CycleFinished", "NothingToWatch", "StreamOffline", "DropSessionChanged",
                     "Switching", "Error", "AuthRequired", "Paused", "OutsideSchedule", "NoLiveChannel",
                     "NotEnoughTime", "InvalidToken"
                 })
        {
            Assert.Contains(expected, names);
        }
    }

    [Fact]
    public void CampaignNoteKind_ContainsExpectedValues()
    {
        var names = Enum.GetNames<CampaignNoteKind>();
        foreach (var expected in new[]
                 {
                     "Completed", "NoLiveChannel", "NotEnoughTime", "NoWatchableDrops", "NotConnected",
                     "WatchedNotClaimed", "CategoryNotFound"
                 })
        {
            Assert.Contains(expected, names);
        }
    }
}
