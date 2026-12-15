using System.Text.Json;
using TwitchDropsBot.Core.Platform.Shared.Services;

namespace TwitchDropsBot.Core.Tests;

public class NotificationDedupeTests : IDisposable
{
    private readonly string _tempDirectory;
    private readonly string _filePath;

    public NotificationDedupeTests()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), "tdb-dedupe-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDirectory);
        _filePath = Path.Combine(_tempDirectory, "notification-state.json");
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDirectory))
            {
                Directory.Delete(_tempDirectory, recursive: true);
            }
        }
        catch
        {
            // Best effort cleanup.
        }
    }

    [Fact]
    public void ShouldSend_FirstTime_ReturnsTrue_AndRecords()
    {
        var now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var store = new NotificationDedupeStore(_filePath, () => now);

        Assert.True(store.ShouldSend("error:a:title:hash", TimeSpan.FromMinutes(60)));
        Assert.False(store.ShouldSend("error:a:title:hash", TimeSpan.FromMinutes(60)));
        Assert.True(File.Exists(_filePath));
    }

    [Fact]
    public void ShouldSend_WithinTtl_ReturnsFalse()
    {
        var now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var store = new NotificationDedupeStore(_filePath, () => now);

        Assert.True(store.ShouldSend("key", TimeSpan.FromMinutes(60)));
        now = now.AddMinutes(59).AddSeconds(59);
        Assert.False(store.ShouldSend("key", TimeSpan.FromMinutes(60)));
    }

    [Fact]
    public void ShouldSend_AtExactTtl_ReturnsTrue()
    {
        var now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var store = new NotificationDedupeStore(_filePath, () => now);
        var ttl = TimeSpan.FromMinutes(60);

        Assert.True(store.ShouldSend("key", ttl));
        now = now.Add(ttl);
        Assert.True(store.ShouldSend("key", ttl));
    }

    [Fact]
    public void ShouldSend_ExpiredEntry_ReturnsTrue()
    {
        var now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var store = new NotificationDedupeStore(_filePath, () => now);

        Assert.True(store.ShouldSend("key", TimeSpan.FromMinutes(30)));
        now = now.AddMinutes(31);
        Assert.True(store.ShouldSend("key", TimeSpan.FromMinutes(30)));
        Assert.False(store.ShouldSend("key", TimeSpan.FromMinutes(30)));
    }

    [Fact]
    public void ShouldSend_DifferentKeys_AreIndependent()
    {
        var now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var store = new NotificationDedupeStore(_filePath, () => now);

        Assert.True(store.ShouldSend("key-a", TimeSpan.FromHours(1)));
        Assert.True(store.ShouldSend("key-b", TimeSpan.FromHours(1)));
        Assert.False(store.ShouldSend("key-a", TimeSpan.FromHours(1)));
        Assert.False(store.ShouldSend("key-b", TimeSpan.FromHours(1)));
    }

    [Fact]
    public void ShouldSend_PersistsAcrossInstances()
    {
        var now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var first = new NotificationDedupeStore(_filePath, () => now);
        Assert.True(first.ShouldSend("newcampaign:a:c1", TimeSpan.FromDays(30)));

        var restarted = new NotificationDedupeStore(_filePath, () => now);
        Assert.False(restarted.ShouldSend("newcampaign:a:c1", TimeSpan.FromDays(30)));

        now = now.AddDays(30);
        Assert.True(restarted.ShouldSend("newcampaign:a:c1", TimeSpan.FromDays(30)));
    }

    [Fact]
    public void ShouldSend_MissingFile_StartsEmptyAndCreatesDirectory()
    {
        var nestedPath = Path.Combine(_tempDirectory, "nested", "deeper", "notification-state.json");
        var store = new NotificationDedupeStore(nestedPath);

        Assert.True(store.ShouldSend("key", TimeSpan.FromMinutes(5)));
        Assert.True(File.Exists(nestedPath));
    }

    [Fact]
    public void ShouldSend_CorruptFile_IsToleratedAndOverwritten()
    {
        File.WriteAllText(_filePath, "{ this is not valid json !!!");
        var now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var store = new NotificationDedupeStore(_filePath, () => now);

        Assert.True(store.ShouldSend("key", TimeSpan.FromHours(1)));
        Assert.False(store.ShouldSend("key", TimeSpan.FromHours(1)));

        using var document = JsonDocument.Parse(File.ReadAllText(_filePath));
        Assert.True(document.RootElement.TryGetProperty("entries", out var entries));
        Assert.True(entries.TryGetProperty("key", out _));
    }

    [Fact]
    public void Load_PartialInvalidEntries_KeepsValidEntries()
    {
        var now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var json = """
        {
          "version": 1,
          "entries": {
            "valid-key": "2026-01-01T11:30:00Z",
            "invalid-key": "not-a-date",
            "null-key": null
          }
        }
        """;
        File.WriteAllText(_filePath, json);

        var store = new NotificationDedupeStore(_filePath, () => now);

        Assert.False(store.ShouldSend("valid-key", TimeSpan.FromHours(1)));
        Assert.True(store.ShouldSend("invalid-key", TimeSpan.FromHours(1)));
        Assert.True(store.ShouldSend("null-key", TimeSpan.FromHours(1)));
    }

    [Fact]
    public void ShouldSend_AtomicSave_LeavesValidJsonAndNoTempFiles()
    {
        var now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var store = new NotificationDedupeStore(_filePath, () => now);

        store.ShouldSend("key-1", TimeSpan.FromHours(1));
        store.ShouldSend("key-2", TimeSpan.FromHours(1));

        var files = Directory.GetFiles(_tempDirectory);
        Assert.Single(files);
        Assert.Equal(_filePath, files[0]);

        var content = File.ReadAllText(_filePath);
        using var document = JsonDocument.Parse(content);
        var entries = document.RootElement.GetProperty("entries");
        Assert.Equal(2, entries.EnumerateObject().Count());
        Assert.True(entries.TryGetProperty("key-1", out var firstTimestamp));
        Assert.Equal(now, firstTimestamp.GetDateTime().ToUniversalTime());
    }

    [Fact]
    public async Task ShouldSend_ConcurrentSameKey_OnlyOneCallerWins()
    {
        var now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var store = new NotificationDedupeStore(_filePath, () => now);

        var results = await Task.WhenAll(
            Enumerable.Range(0, 16).Select(_ => Task.Run(() => store.ShouldSend("shared-key", TimeSpan.FromMinutes(30)))));

        Assert.Equal(1, results.Count(result => result));
        Assert.False(store.ShouldSend("shared-key", TimeSpan.FromMinutes(30)));
        using var document = JsonDocument.Parse(File.ReadAllText(_filePath));
        Assert.True(document.RootElement.GetProperty("entries").TryGetProperty("shared-key", out _));
    }

    [Fact]
    public void ShouldSend_PrunesEntriesOlderThanRetentionWindow()
    {
        var now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var store = new NotificationDedupeStore(_filePath, () => now);
        Assert.True(store.ShouldSend("old-key", TimeSpan.FromDays(30)));
        Assert.False(store.ShouldSend("old-key", TimeSpan.FromDays(30)));

        now = now.AddDays(40);
        Assert.True(store.ShouldSend("fresh-key", TimeSpan.FromDays(30)));

        using var document = JsonDocument.Parse(File.ReadAllText(_filePath));
        var entries = document.RootElement.GetProperty("entries");
        Assert.False(entries.TryGetProperty("old-key", out _));
        Assert.True(entries.TryGetProperty("fresh-key", out _));
    }

    [Fact]
    public void DefaultPath_EndsWithNotificationStateJson()
    {
        Assert.EndsWith("notification-state.json", NotificationDedupeStore.GetDefaultPath(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void HasKey_AndMarkSeen_RecordWithoutSuppressingSends()
    {
        var now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var store = new NotificationDedupeStore(_filePath, () => now);

        Assert.False(store.HasKey("key"));

        store.MarkSeen("key");

        Assert.True(store.HasKey("key"));
        Assert.True(File.Exists(_filePath));

        var reloaded = new NotificationDedupeStore(_filePath, () => now);
        Assert.True(reloaded.HasKey("key"));

        // Seeded keys block ShouldSend while inside the TTL, matching the recorded timestamp.
        Assert.False(reloaded.ShouldSend("key", TimeSpan.FromDays(30)));
        now = now.AddDays(30);
        Assert.True(reloaded.ShouldSend("key", TimeSpan.FromDays(30)));
    }

    [Fact]
    public void MarkSeen_BlankKey_IsIgnored()
    {
        var store = new NotificationDedupeStore(_filePath);

        store.MarkSeen(" ");
        store.MarkSeen(string.Empty);

        Assert.False(store.HasKey(" "));
        Assert.False(File.Exists(_filePath));
    }
}
