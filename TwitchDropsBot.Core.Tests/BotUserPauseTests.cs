using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TwitchDropsBot.Core.Platform.Shared.Bots;
using TwitchDropsBot.Core.Platform.Shared.Settings;

namespace TwitchDropsBot.Core.Tests;

public class BotUserPauseTests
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

    private static TestBotUser CreateUser(BotSettings? settings = null, BaseUserSettings? userSettings = null)
    {
        return new TestBotUser(
            userSettings ?? new BaseUserSettings { Login = "tester", Id = "1" },
            new TestOptionsMonitor(settings ?? new BotSettings()));
    }

    [Fact]
    public void NewUser_IsNotPaused()
    {
        var user = CreateUser();
        var now = DateTime.UtcNow;

        Assert.Null(user.PausedUntilUtc);
        Assert.Null(user.PauseReason);
        Assert.False(user.IsManuallyPaused(now));
        Assert.False(user.IsPausedNow(new BotSettings(), DateTime.Now));
        Assert.Null(user.GetPauseReason(new BotSettings(), DateTime.Now));
    }

    [Fact]
    public void PauseFor_SetsFutureUtcAndReason()
    {
        var user = CreateUser();
        var before = DateTime.UtcNow;

        user.PauseFor(TimeSpan.FromHours(1));

        var after = DateTime.UtcNow;
        Assert.NotNull(user.PausedUntilUtc);
        Assert.InRange(user.PausedUntilUtc!.Value, before.AddHours(1).AddSeconds(-5), after.AddHours(1).AddSeconds(5));
        Assert.Equal("Paused", user.PauseReason);
        Assert.True(user.IsManuallyPaused(DateTime.UtcNow));
        Assert.True(user.IsManuallyPaused(user.PausedUntilUtc.Value.AddSeconds(-1)));
        Assert.False(user.IsManuallyPaused(user.PausedUntilUtc.Value));
        Assert.False(user.IsManuallyPaused(user.PausedUntilUtc.Value.AddSeconds(1)));
    }

    [Fact]
    public void PauseUntil_SetsSpecifiedUtc()
    {
        var user = CreateUser();
        var until = new DateTime(2035, 5, 10, 12, 30, 0, DateTimeKind.Utc);

        user.PauseUntil(until);

        Assert.Equal(until, user.PausedUntilUtc);
        Assert.Equal("Paused", user.PauseReason);
        Assert.True(user.IsManuallyPaused(until.AddTicks(-1)));
        Assert.False(user.IsManuallyPaused(until));
    }

    [Fact]
    public void PauseUntil_LocalTime_IsConvertedToUtc()
    {
        var user = CreateUser();
        var local = new DateTime(2035, 5, 10, 12, 30, 0, DateTimeKind.Local);

        user.PauseUntil(local);

        Assert.Equal(local.ToUniversalTime(), user.PausedUntilUtc);
    }

    [Fact]
    public void PauseIndefinitely_SetsYear9999Utc()
    {
        var user = CreateUser();

        user.PauseIndefinitely();

        Assert.NotNull(user.PausedUntilUtc);
        Assert.Equal(9999, user.PausedUntilUtc!.Value.Year);
        Assert.Equal(DateTimeKind.Utc, user.PausedUntilUtc.Value.Kind);
        Assert.Equal("Paused", user.PauseReason);
        Assert.True(user.IsManuallyPaused(DateTime.UtcNow));
        Assert.True(user.IsManuallyPaused(new DateTime(2100, 1, 1, 0, 0, 0, DateTimeKind.Utc)));
    }

    [Fact]
    public void PauseUntil_PastOrNow_ClearsPause()
    {
        var user = CreateUser();
        user.PauseFor(TimeSpan.FromHours(1));

        user.PauseUntil(DateTime.UtcNow.AddMinutes(-1));

        Assert.Null(user.PausedUntilUtc);
        Assert.Null(user.PauseReason);
        Assert.False(user.IsManuallyPaused(DateTime.UtcNow));
    }

    [Fact]
    public void PauseFor_ZeroOrNegative_ClearsPause()
    {
        var user = CreateUser();
        user.PauseFor(TimeSpan.FromHours(1));
        user.PauseFor(TimeSpan.Zero);
        Assert.Null(user.PausedUntilUtc);
        Assert.False(user.IsManuallyPaused(DateTime.UtcNow));

        user.PauseFor(TimeSpan.FromSeconds(-5));
        Assert.Null(user.PausedUntilUtc);
        Assert.False(user.IsManuallyPaused(DateTime.UtcNow));
    }

    [Fact]
    public void Resume_ClearsPauseState()
    {
        var user = CreateUser();
        user.PauseIndefinitely();

        user.Resume();

        Assert.Null(user.PausedUntilUtc);
        Assert.Null(user.PauseReason);
        Assert.False(user.IsManuallyPaused(DateTime.UtcNow));
    }

    [Fact]
    public void PauseAndResume_RaisePropertyChanged()
    {
        var user = CreateUser();
        var changed = new List<string?>();
        user.PropertyChanged += (_, args) => changed.Add(args.PropertyName);

        user.PauseFor(TimeSpan.FromMinutes(10));

        Assert.Contains(nameof(BotUser.PausedUntilUtc), changed);
        Assert.Contains(nameof(BotUser.PauseReason), changed);

        changed.Clear();
        user.Resume();

        Assert.Contains(nameof(BotUser.PausedUntilUtc), changed);
        Assert.Contains(nameof(BotUser.PauseReason), changed);

        changed.Clear();
        user.Resume();

        Assert.DoesNotContain(nameof(BotUser.PausedUntilUtc), changed);
        Assert.DoesNotContain(nameof(BotUser.PauseReason), changed);
    }

    private static BotSettings ScheduleSettings(bool enabled, string start, string end) => new()
    {
        ScheduleEnabled = enabled,
        ScheduleStart = start,
        ScheduleEnd = end
    };

    [Fact]
    public void IsPausedNow_ScheduleDisabled_IsFalse()
    {
        var user = CreateUser();
        var localNow = DateTime.SpecifyKind(new DateTime(2030, 1, 1, 12, 0, 0), DateTimeKind.Local);

        Assert.False(user.IsPausedNow(ScheduleSettings(false, "09:00", "17:00"), localNow));
        Assert.False(user.IsPausedNow(ScheduleSettings(false, "09:00", "17:00"), new DateTime(2030, 1, 1, 20, 0, 0, DateTimeKind.Local)));
    }

    [Fact]
    public void IsPausedNow_ScheduleEnabled_DependsOnWindow()
    {
        var user = CreateUser();
        var settings = ScheduleSettings(true, "09:00", "17:00");

        Assert.False(user.IsPausedNow(settings, new DateTime(2030, 1, 1, 9, 0, 0, DateTimeKind.Local)));
        Assert.False(user.IsPausedNow(settings, new DateTime(2030, 1, 1, 16, 59, 0, DateTimeKind.Local)));
        Assert.True(user.IsPausedNow(settings, new DateTime(2030, 1, 1, 17, 0, 0, DateTimeKind.Local)));
        Assert.True(user.IsPausedNow(settings, new DateTime(2030, 1, 1, 8, 59, 0, DateTimeKind.Local)));
        Assert.Equal("Outside farming window",
            user.GetPauseReason(settings, new DateTime(2030, 1, 1, 20, 0, 0, DateTimeKind.Local)));
    }

    [Fact]
    public void IsPausedNow_ScheduleEnabledOvernight_WorksAcrossMidnight()
    {
        var user = CreateUser();
        var settings = ScheduleSettings(true, "22:00", "08:00");

        Assert.False(user.IsPausedNow(settings, new DateTime(2030, 1, 1, 23, 0, 0, DateTimeKind.Local)));
        Assert.False(user.IsPausedNow(settings, new DateTime(2030, 1, 1, 3, 0, 0, DateTimeKind.Local)));
        Assert.True(user.IsPausedNow(settings, new DateTime(2030, 1, 1, 12, 0, 0, DateTimeKind.Local)));
    }

    [Fact]
    public void IsPausedNow_ScheduleStartEqualsEnd_IsNotPaused()
    {
        var user = CreateUser();
        var settings = ScheduleSettings(true, "08:00", "08:00");

        Assert.False(user.IsPausedNow(settings, new DateTime(2030, 1, 1, 3, 0, 0, DateTimeKind.Local)));
        Assert.False(user.IsPausedNow(settings, new DateTime(2030, 1, 1, 8, 0, 0, DateTimeKind.Local)));
        Assert.False(user.IsPausedNow(settings, new DateTime(2030, 1, 1, 20, 0, 0, DateTimeKind.Local)));
    }

    [Fact]
    public void IsPausedNow_InvalidSchedule_IsTreatedAsDisabled()
    {
        var user = CreateUser();
        var settings = ScheduleSettings(true, "invalid", "17:00");

        Assert.False(user.IsPausedNow(settings, new DateTime(2030, 1, 1, 20, 0, 0, DateTimeKind.Local)));
        Assert.Null(user.GetPauseReason(settings, new DateTime(2030, 1, 1, 20, 0, 0, DateTimeKind.Local)));
    }

    [Fact]
    public void IsPausedNow_CombinesManualPauseAndSchedule()
    {
        var user = CreateUser();
        var localNow = DateTime.SpecifyKind(new DateTime(2030, 1, 1, 12, 0, 0), DateTimeKind.Local);
        var utcNow = localNow.ToUniversalTime();
        var scheduleSettings = ScheduleSettings(true, "09:00", "17:00");
        var disabledSchedule = ScheduleSettings(false, "09:00", "17:00");

        // Manual pause active inside the schedule window.
        user.PauseUntil(utcNow.AddMinutes(30));
        Assert.True(user.IsPausedNow(scheduleSettings, localNow));
        Assert.True(user.IsPausedNow(disabledSchedule, localNow));
        Assert.Equal("Paused", user.GetPauseReason(scheduleSettings, localNow));

        // Manual pause expired inside the schedule window.
        user.PauseUntil(utcNow.AddMinutes(-30));
        Assert.False(user.IsManuallyPaused(utcNow));
        // PauseUntil(past) clears state, so expire by setting the property directly.
        user.PausedUntilUtc = utcNow.AddMinutes(-30);
        Assert.False(user.IsManuallyPaused(utcNow));
        Assert.False(user.IsPausedNow(scheduleSettings, localNow));
        Assert.Null(user.GetPauseReason(scheduleSettings, localNow));

        // Manual pause expired outside the schedule window.
        Assert.True(user.IsPausedNow(ScheduleSettings(true, "22:00", "08:00"), localNow));
        Assert.Equal("Outside farming window",
            user.GetPauseReason(ScheduleSettings(true, "22:00", "08:00"), localNow));

        // Manual pause active outside the schedule window reports manual pause.
        user.PauseUntil(utcNow.AddMinutes(30));
        Assert.Equal("Paused",
            user.GetPauseReason(ScheduleSettings(true, "22:00", "08:00"), localNow));
    }

    [Fact]
    public void Constructor_NullFavouriteAndAvoidLists_FallBackToGlobalSettings()
    {
        var global = new BotSettings
        {
            FavouriteGames = new List<string> { "Overwatch 2" },
            AvoidGames = new List<string> { "Valorant" }
        };
        var userSettings = new BaseUserSettings
        {
            Login = "tester",
            Id = "1",
            FavouriteGames = null!,
            AvoidGames = null!
        };

        var user = CreateUser(global, userSettings);

        Assert.Equal(global.FavouriteGames, user.FavouriteGames);
        Assert.Equal(global.AvoidGames, user.AvoidGames);
    }

    [Fact]
    public void Constructor_EmptyUserLists_UseGlobalSettings()
    {
        var global = new BotSettings
        {
            FavouriteGames = new List<string> { "Overwatch 2" },
            AvoidGames = new List<string> { "Valorant" }
        };
        var userSettings = new BaseUserSettings { Login = "tester", Id = "1" };

        var user = CreateUser(global, userSettings);

        Assert.Equal(global.FavouriteGames, user.FavouriteGames);
        Assert.Equal(global.AvoidGames, user.AvoidGames);
    }

    [Fact]
    public void Constructor_NonEmptyUserLists_TakePrecedence()
    {
        var global = new BotSettings { FavouriteGames = new List<string> { "Global" } };
        var userSettings = new BaseUserSettings
        {
            Login = "tester",
            Id = "1",
            FavouriteGames = new List<string> { "Personal" }
        };

        var user = CreateUser(global, userSettings);

        Assert.Equal(new[] { "Personal" }, user.FavouriteGames);
    }
}
