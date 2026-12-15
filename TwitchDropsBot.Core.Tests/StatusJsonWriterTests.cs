using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TwitchDropsBot.Core.Platform.Shared.Bots;
using TwitchDropsBot.Core.Platform.Shared.Settings;

namespace TwitchDropsBot.Core.Tests;

public class StatusJsonWriterTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _statusPath;

    public StatusJsonWriterTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "tdb-status-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _statusPath = Path.Combine(_tempDir, "status.json");
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch
        {
            // Best effort cleanup.
        }
    }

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

    private static TestBotUser CreateUser(string login = "tester")
    {
        return new TestBotUser(
            new BaseUserSettings { Login = login, Id = "1" },
            new TestOptionsMonitor(new BotSettings()));
    }

    private static async Task WaitUntilAsync(Func<bool> condition, int timeoutMs = 3000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (!condition())
        {
            if (DateTime.UtcNow >= deadline)
                throw new TimeoutException("Condition was not met in time.");
            await Task.Delay(20);
        }
    }

    [Fact]
    public void WriteAtomic_CreatesDirectoryOverwritesAndLeavesNoTempFiles()
    {
        var nested = Path.Combine(_tempDir, "nested", "status.json");

        StatusSnapshotFile.WriteAtomic(nested, "{\"value\":1}");
        Assert.Equal("{\"value\":1}", File.ReadAllText(nested));

        StatusSnapshotFile.WriteAtomic(nested, "{\"value\":2}");
        Assert.Equal("{\"value\":2}", File.ReadAllText(nested));

        var files = Directory.GetFiles(Path.GetDirectoryName(nested)!);
        Assert.Equal(new[] { "status.json" }, files.Select(Path.GetFileName).ToArray());
    }

    [Fact]
    public async Task Writer_WritesInitialSnapshot_AndRewritesOnPropertyChange()
    {
        var user = CreateUser("alice");
        await using var writer = new StatusJsonWriter(
            _statusPath,
            () => new BotUser[] { user },
            NullLogger.Instance,
            TimeSpan.FromSeconds(15));

        writer.Start();

        Assert.True(File.Exists(_statusPath));
        using (var doc = JsonDocument.Parse(File.ReadAllText(_statusPath)))
        {
            var account = doc.RootElement.GetProperty("accounts")[0];
            Assert.Equal("alice", account.GetProperty("login").GetString());
            Assert.Equal("Idle", account.GetProperty("status").GetString());
        }

        user.Status = BotStatus.Watching;

        await WaitUntilAsync(() =>
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(_statusPath));
                return doc.RootElement.GetProperty("accounts")[0].GetProperty("status").GetString() == "Watching";
            }
            catch (IOException)
            {
                return false;
            }
            catch (JsonException)
            {
                return false;
            }
        });
    }

    [Fact]
    public async Task Writer_WritesFinalSnapshotOnDispose()
    {
        var user = CreateUser("bob");
        var writer = new StatusJsonWriter(
            _statusPath,
            () => new BotUser[] { user },
            NullLogger.Instance,
            TimeSpan.FromSeconds(15));

        writer.Start();
        Assert.True(File.Exists(_statusPath));

        user.Status = BotStatus.Error;
        user.IdleReason = BotIdleReason.Error;
        await writer.DisposeAsync();

        using var doc = JsonDocument.Parse(File.ReadAllText(_statusPath));
        var account = doc.RootElement.GetProperty("accounts")[0];
        Assert.Equal("Error", account.GetProperty("status").GetString());
        Assert.Equal("Error", account.GetProperty("idleReason").GetString());
    }

    [Fact]
    public async Task Writer_InvalidPath_LogsAndDoesNotThrow()
    {
        var invalidPath = Path.Combine(_tempDir, "status.json");
        Directory.CreateDirectory(invalidPath); // a directory cannot be replaced by a file

        var user = CreateUser("carol");
        await using var writer = new StatusJsonWriter(
            invalidPath,
            () => new BotUser[] { user },
            NullLogger.Instance,
            TimeSpan.FromMilliseconds(50));

        writer.Start();
        user.Status = BotStatus.Watching;
        await Task.Delay(120);
        await writer.DisposeAsync();

        Assert.True(Directory.Exists(invalidPath));
    }
}
