using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TwitchDropsBot.Core.Platform.Kick.Bot;
using TwitchDropsBot.Core.Platform.Kick.Models;
using TwitchDropsBot.Core.Platform.Shared.Bots;
using TwitchDropsBot.Core.Platform.Shared.Settings;
using TwitchDropsBot.Core.Platform.Twitch.Bot;
using TwitchDropsBot.Core.Platform.Twitch.Models;
using TwitchDropsBot.Core.Platform.Twitch.Models.Abstractions;

namespace TwitchDropsBot.Core.Tests;

public class BotStatusSnapshotTests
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

    private static TestBotUser CreateUser(string login = "tester", string id = "1")
    {
        return new TestBotUser(
            new BaseUserSettings { Login = login, Id = id },
            new TestOptionsMonitor(new BotSettings()));
    }

    [Fact]
    public void Build_IncludesAccountStateAndTimestamps()
    {
        var now = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        var retryAt = now.AddMinutes(2);
        var nextCycleAt = now.AddMinutes(5);
        var user = CreateUser("alice", "42");
        user.Status = BotStatus.Watching;
        user.IdleReason = BotIdleReason.None;
        user.StatusMessage = "Watching Rust";
        user.LastError = "short error";
        user.RetryAtUtc = retryAt;
        user.NextCycleAt = nextCycleAt;

        var snapshot = BotStatusSnapshotBuilder.Build(new BotUser[] { user }, now);

        Assert.Equal(now, snapshot.Timestamp);
        var account = Assert.Single(snapshot.Accounts);
        Assert.Equal("alice", account.Login);
        Assert.Equal("Watching", account.Status);
        Assert.Equal("None", account.IdleReason);
        Assert.Equal("Watching Rust", account.StatusMessage);
        Assert.Equal("short error", account.LastError);
        Assert.Equal(retryAt, account.RetryAt);
        Assert.Equal(nextCycleAt, account.NextCycleAt);
        Assert.False(account.Paused);
    }

    [Fact]
    public void Build_TruncatesLongLastError()
    {
        var user = CreateUser();
        user.LastError = new string('x', 500);

        var snapshot = BotStatusSnapshotBuilder.Build(new BotUser[] { user }, DateTime.UtcNow);

        var lastError = snapshot.Accounts[0].LastError;
        Assert.NotNull(lastError);
        Assert.Equal(BotStatusSnapshotBuilder.MaxLastErrorLength, lastError!.Length);
        Assert.EndsWith("...", lastError);
    }

    [Fact]
    public void Build_MarksPaused_WhenStatusIsPausedOrManuallyPaused()
    {
        var now = DateTime.UtcNow;
        var pausedStatusUser = CreateUser("paused", "1");
        pausedStatusUser.Status = BotStatus.Paused;

        var manualPauseUser = CreateUser("manual", "2");
        manualPauseUser.PauseFor(TimeSpan.FromHours(1));

        var snapshot = BotStatusSnapshotBuilder.Build(new BotUser[] { pausedStatusUser, manualPauseUser }, now);

        Assert.True(snapshot.Accounts[0].Paused);
        Assert.True(snapshot.Accounts[1].Paused);
    }

    [Fact]
    public void Serialize_UsesCamelCaseAndOmitsNullOptionalFields()
    {
        var user = CreateUser();
        var snapshot = BotStatusSnapshotBuilder.Build(new BotUser[] { user }, new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc));

        var json = BotStatusSnapshotBuilder.Serialize(snapshot);

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        Assert.True(root.TryGetProperty("timestamp", out var timestamp));
        Assert.Equal("2026-01-02T03:04:05Z", timestamp.GetString());
        var account = root.GetProperty("accounts")[0];
        Assert.True(account.TryGetProperty("login", out _));
        Assert.True(account.TryGetProperty("status", out _));
        Assert.True(account.TryGetProperty("idleReason", out _));
        Assert.True(account.TryGetProperty("paused", out _));
        Assert.False(account.TryGetProperty("lastError", out _));
        Assert.False(account.TryGetProperty("statusMessage", out _));
        Assert.False(account.TryGetProperty("game", out _));
        Assert.False(account.TryGetProperty("retryAt", out _));
        Assert.False(account.TryGetProperty("nextCycleAt", out _));
    }

    [Fact]
    public void Build_MapsTwitchWatchingProgress()
    {
        var twitch = (TwitchUser)RuntimeHelpers.GetUninitializedObject(typeof(TwitchUser));
        twitch.Login = "twitcher";
        twitch.Status = BotStatus.Watching;
        twitch.CurrentCampaign = new DropCampaign
        {
            Name = "Rust Drops",
            Game = new Game { DisplayName = "Rust", Name = "Rust" }
        };
        twitch.CurrentTimeBasedDrop = new TimeBasedDrop { Name = "Skin Drop" };
        twitch.CurrentMinutesWatched = 12;
        twitch.RequiredMinutesWatched = 60;
        twitch.ClientSecret = "super-secret-twitch-token";

        var snapshot = BotStatusSnapshotBuilder.Build(new BotUser[] { twitch }, DateTime.UtcNow);

        var account = Assert.Single(snapshot.Accounts);
        Assert.Equal("twitch", account.Platform);
        Assert.Equal("Rust", account.Game);
        Assert.Equal("Rust Drops", account.Campaign);
        Assert.Equal("Skin Drop", account.Drop);
        Assert.Equal(12, account.MinutesWatched);
        Assert.Equal(60, account.RequiredMinutesWatched);

        var json = BotStatusSnapshotBuilder.Serialize(snapshot);
        Assert.DoesNotContain("super-secret-twitch-token", json);
    }

    [Fact]
    public void Build_MapsKickWatchingFields()
    {
        var kick = (KickUser)RuntimeHelpers.GetUninitializedObject(typeof(KickUser));
        kick.Login = "kicker";
        kick.Status = BotStatus.Seeking;
        kick.CurrentCampaign = new Campaign
        {
            Name = "Kick Campaign",
            Category = new Category { Name = "Kick Game" }
        };
        kick.CurrentReward = new TwitchDropsBot.Core.Platform.Kick.Models.Reward { Name = "Kick Reward" };

        var snapshot = BotStatusSnapshotBuilder.Build(new BotUser[] { kick }, DateTime.UtcNow);

        var account = Assert.Single(snapshot.Accounts);
        Assert.Equal("kick", account.Platform);
        Assert.Equal("Kick Game", account.Game);
        Assert.Equal("Kick Campaign", account.Campaign);
        Assert.Equal("Kick Reward", account.Drop);
        Assert.Null(account.MinutesWatched);
        Assert.Null(account.RequiredMinutesWatched);
    }
}
