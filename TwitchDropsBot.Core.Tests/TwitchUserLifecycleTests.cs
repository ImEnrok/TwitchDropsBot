using System.Reflection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TwitchDropsBot.Core.Platform.Shared.Factories.Bot;
using TwitchDropsBot.Core.Platform.Shared.Services;
using TwitchDropsBot.Core.Platform.Shared.Settings;
using TwitchDropsBot.Core.Platform.Twitch.Bot;
using TwitchDropsBot.Core.Platform.Twitch.Factories.WatchManager;
using TwitchDropsBot.Core.Platform.Twitch.Models;
using TwitchDropsBot.Core.Platform.Twitch.Repository;
using TwitchDropsBot.Core.Platform.Twitch.Repository.Factory;
using TwitchDropsBot.Core.Platform.Twitch.Settings;
using TwitchDropsBot.Core.Platform.Twitch.WatchManager;

namespace TwitchDropsBot.Core.Tests;

public class TwitchUserLifecycleTests
{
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

    private sealed class StubRepositoryFactory : ITwitchRepositoryFactory
    {
        public TwitchGqlRepository Create(TwitchUser user, ILogger logger) => null!;
    }

    private sealed class StubWatchManager : ITwitchWatchManager
    {
        public TwitchUser BotUser { get; set; } = null!;

        public Task WatchStreamAsync(User broadcaster, Game game) => Task.CompletedTask;

        public Task<DropCurrentSession?> FakeWatchAsync(User broadcaster, Game game, int tryCount = 3)
            => Task.FromResult<DropCurrentSession?>(null);

        public void Close()
        {
        }
    }

    private sealed class StubWatchManagerFactory : ITwitchWatchManagerFactory
    {
        public ITwitchWatchManager Create(TwitchUser user) => new StubWatchManager { BotUser = user };
    }

    private sealed class BlockingTwitchBot : TwitchBot
    {
        private readonly TaskCompletionSource _firstStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _secondStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _releaseFirst = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _startCount;

        public List<CancellationToken> ObservedTokens { get; } = new();

        public BlockingTwitchBot(
            TwitchUser user,
            ILogger logger,
            IOptionsMonitor<BotSettings> settings,
            RewardHistoryStore historyStore)
            : base(user, logger, null!, settings, historyStore)
        {
        }

        public Task FirstStarted => _firstStarted.Task;

        public Task SecondStarted => _secondStarted.Task;

        public void ReleaseFirst() => _releaseFirst.TrySetResult();

        protected override async Task StartAsync()
        {
            var count = Interlocked.Increment(ref _startCount);
            var token = BotUser.CancellationTokenSource.Token;
            lock (ObservedTokens)
            {
                ObservedTokens.Add(token);
            }

            if (count == 1)
            {
                _firstStarted.TrySetResult();
                // Simulate an in-flight operation that takes longer than ReloadAsync's stop timeout
                // and ignores cancellation until it finishes.
                await _releaseFirst.Task.ConfigureAwait(false);
                return;
            }

            _secondStarted.TrySetResult();
            await Task.Delay(Timeout.Infinite, RunCancellationToken).ConfigureAwait(false);
        }
    }

    [Fact]
    public async Task ReloadAsync_DoesNotExposeFreshTokenWhilePreviousRunStillActive()
    {
        var options = new TestOptionsMonitor(new BotSettings());
        var logger = NullLogger.Instance;
        var userSettings = new TwitchUserSettings
        {
            Id = "1",
            Login = "alice",
            ClientSecret = "secret",
            UniqueId = "unique",
            Enabled = true
        };
        var botFactory = new BotFactory(null!, options);
        var user = new TwitchUser(
            userSettings,
            options,
            logger,
            new StubRepositoryFactory(),
            new StubWatchManagerFactory(),
            botFactory);
        var historyPath = Path.Combine(Path.GetTempPath(), "tdb-lifecycle-" + Guid.NewGuid().ToString("N") + ".json");
        var fakeBot = new BlockingTwitchBot(user, logger, options, new RewardHistoryStore(historyPath));
        var baseBotField = typeof(TwitchUser).GetField("_baseBot", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(baseBotField);
        baseBotField!.SetValue(user, fakeBot);

        var oldCts = user.CancellationTokenSource;
        var oldToken = oldCts.Token;
        var startTask = user.StartBot();
        await fakeBot.FirstStarted.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Same(oldCts, user.CancellationTokenSource);
        Assert.Equal(oldToken, Assert.Single(fakeBot.ObservedTokens));

        await user.ReloadAsync().WaitAsync(TimeSpan.FromSeconds(10));

        Assert.True(oldToken.IsCancellationRequested);
        Assert.Same(oldCts, user.CancellationTokenSource);
        Assert.True(user.CancellationTokenSource.Token.IsCancellationRequested);
        Assert.Single(fakeBot.ObservedTokens);

        fakeBot.ReleaseFirst();
        await fakeBot.SecondStarted.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(2, fakeBot.ObservedTokens.Count);
        Assert.NotEqual(oldToken, fakeBot.ObservedTokens[1]);
        Assert.False(fakeBot.ObservedTokens[1].IsCancellationRequested);
        Assert.Equal(fakeBot.ObservedTokens[1], user.CancellationTokenSource.Token);
        Assert.NotSame(oldCts, user.CancellationTokenSource);

        await user.StopAsync();
        await startTask.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(fakeBot.ObservedTokens[1].IsCancellationRequested);
    }

    [Fact]
    public void ProfileImageUrl_Set_NotifiesOnlyWhenChanged()
    {
        var options = new TestOptionsMonitor(new BotSettings());
        var logger = NullLogger.Instance;
        var userSettings = new TwitchUserSettings
        {
            Id = "1",
            Login = "alice",
            ClientSecret = "secret",
            UniqueId = "unique",
            Enabled = true
        };
        var botFactory = new BotFactory(null!, options);
        var user = new TwitchUser(
            userSettings,
            options,
            logger,
            new StubRepositoryFactory(),
            new StubWatchManagerFactory(),
            botFactory);

        var changed = new List<string?>();
        user.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        user.ProfileImageUrl = "https://static-cdn.jtvnw.net/user-default-pictures/avatar.png";
        user.ProfileImageUrl = "https://static-cdn.jtvnw.net/user-default-pictures/avatar.png";
        user.ProfileImageUrl = "https://static-cdn.jtvnw.net/user-default-pictures/avatar2.png";

        Assert.Equal(new[] { nameof(TwitchUser.ProfileImageUrl), nameof(TwitchUser.ProfileImageUrl) }, changed);
        Assert.EndsWith("avatar2.png", user.ProfileImageUrl);
    }

    [Fact]
    public void Close_ClearsActiveCampaignAndProgressState()
    {
        var options = new TestOptionsMonitor(new BotSettings());
        var logger = NullLogger.Instance;
        var userSettings = new TwitchUserSettings
        {
            Id = "1",
            Login = "alice",
            ClientSecret = "secret",
            UniqueId = "unique",
            Enabled = true
        };
        var botFactory = new BotFactory(null!, options);
        var user = new TwitchUser(
            userSettings,
            options,
            logger,
            new StubRepositoryFactory(),
            new StubWatchManagerFactory(),
            botFactory)
        {
            CurrentCampaign = new DropCampaign { Id = "campaign-1", Name = "Completed campaign" },
            CurrentTimeBasedDrop = new TimeBasedDrop { Id = "drop-1", Name = "Completed drop" },
            CurrentBroadcaster = new User { Id = "streamer-1", Login = "streamer" },
            CurrentDropCurrentSession = new DropCurrentSession(),
            CurrentMinutesWatched = 60,
            RequiredMinutesWatched = 60
        };

        user.Close();

        Assert.Null(user.CurrentCampaign);
        Assert.Null(user.CurrentTimeBasedDrop);
        Assert.Null(user.CurrentBroadcaster);
        Assert.Null(user.CurrentDropCurrentSession);
        Assert.Null(user.CurrentMinutesWatched);
        Assert.Null(user.RequiredMinutesWatched);
    }
}
