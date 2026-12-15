using System.Text;
using TwitchDropsBot.Core.Platform.Shared.Helpers;
using TwitchDropsBot.Core.Platform.Shared.Services;

namespace TwitchDropsBot.Core.Tests;

public class RewardHistoryStoreTests : IDisposable
{
    private readonly string _tempDir;

    public RewardHistoryStoreTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "tdb-reward-history-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_tempDir, true);
        }
        catch
        {
            // Best effort temp cleanup.
        }
    }

    private string PathFor(string name) => Path.Combine(_tempDir, name);

    private static RewardHistoryEntry DropEntry(
        string login,
        string dropInstanceId,
        DateTime? timestampUtc = null,
        string itemName = "Item",
        string? imageUrl = "https://example.test/image.png")
    {
        return new RewardHistoryEntry
        {
            TimestampUtc = timestampUtc ?? new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
            Login = login,
            GameName = "Game",
            CampaignName = "Campaign",
            ItemName = itemName,
            DropInstanceId = dropInstanceId,
            Code = null,
            Source = "drop",
            ImageUrl = imageUrl
        };
    }

    private static RewardHistoryEntry RewardCodeEntry(
        string login,
        string? code,
        DateTime? timestampUtc = null,
        string itemName = "Code Item")
    {
        return new RewardHistoryEntry
        {
            TimestampUtc = timestampUtc ?? new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
            Login = login,
            GameName = "Game",
            CampaignName = "Campaign",
            ItemName = itemName,
            DropInstanceId = null,
            Code = code,
            Source = "reward_code",
            ImageUrl = "https://example.test/code.png"
        };
    }

    [Fact]
    public void DefaultPath_IsRewardHistoryJsonInConfigDirectory()
    {
        var expected = Path.Combine(ConfigPathHelper.GetConfigDirectory(), "reward-history.json");

        Assert.Equal(expected, RewardHistoryStore.GetDefaultPath());
        Assert.Equal(expected, new RewardHistoryStore().FilePath);
    }

    [Fact]
    public void Append_PersistsAcrossInstances_AndGetAllReturnsTimestampOrderedCopy()
    {
        var path = PathFor("reward-history.json");
        var store = new RewardHistoryStore(path);
        var later = new DateTime(2026, 1, 2, 3, 10, 0, DateTimeKind.Utc);
        var earlier = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);

        Assert.True(store.Append(DropEntry("Alice", "drop-2", later, "Item 2")));
        Assert.True(store.Append(RewardCodeEntry("alice", "CODE-1", earlier)));

        var firstSnapshot = store.GetAll();
        var secondSnapshot = store.GetAll();
        Assert.Equal(2, firstSnapshot.Count);
        Assert.NotSame(firstSnapshot, secondSnapshot);
        Assert.Equal("CODE-1", firstSnapshot[0].Code);
        Assert.Equal("reward_code", firstSnapshot[0].Source);
        Assert.Equal("drop-2", firstSnapshot[1].DropInstanceId);
        Assert.Equal("drop", firstSnapshot[1].Source);

        var reloaded = new RewardHistoryStore(path);
        var reloadedEntries = reloaded.GetAll();
        Assert.Equal(2, reloadedEntries.Count);
        Assert.Equal(firstSnapshot, reloadedEntries);
        Assert.Equal(DateTimeKind.Utc, reloadedEntries[0].TimestampUtc.Kind);
        Assert.Equal(DateTimeKind.Utc, reloadedEntries[1].TimestampUtc.Kind);
    }

    [Fact]
    public void Append_DeduplicatesSameClaim_ButAllowsDistinctClaims()
    {
        var path = PathFor("dedupe.json");
        var store = new RewardHistoryStore(path);

        Assert.True(store.Append(DropEntry("alice", "drop-1")));
        Assert.False(store.Append(DropEntry("ALICE", "drop-1", itemName: "Same drop again")));
        Assert.False(store.Append(DropEntry("alice", "drop-1", itemName: "Same drop again", timestampUtc: DateTime.UtcNow)));

        Assert.True(store.Append(DropEntry("bob", "drop-1")));
        Assert.True(store.Append(DropEntry("alice", "drop-2")));
        Assert.True(store.Append(RewardCodeEntry("alice", "CODE-1")));
        Assert.False(store.Append(RewardCodeEntry("Alice", "CODE-1", itemName: "Duplicate code")));
        Assert.True(store.Append(RewardCodeEntry("alice", "CODE-2")));
        Assert.True(store.Append(RewardCodeEntry("bob", "CODE-1")));
        // Same code with a different source is a different kind of claim.
        Assert.True(store.Append(new RewardHistoryEntry
        {
            TimestampUtc = new DateTime(2026, 1, 2, 4, 0, 0, DateTimeKind.Utc),
            Login = "alice",
            GameName = "Game",
            CampaignName = "Campaign",
            ItemName = "Drop with code",
            DropInstanceId = "drop-1",
            Code = "CODE-1",
            Source = "drop"
        }));

        Assert.Equal(7, store.GetAll().Count);
        Assert.Equal(7, new RewardHistoryStore(path).GetAll().Count);
    }

    [Fact]
    public void Append_EntriesWithoutIdentifiers_AreNotCollapsedWhenItemsDiffer()
    {
        var store = new RewardHistoryStore(PathFor("no-identifiers.json"));
        var first = new RewardHistoryEntry
        {
            TimestampUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            Login = "alice",
            GameName = "Game",
            CampaignName = "Campaign",
            ItemName = "Item A",
            Source = "reward_code"
        };
        var second = new RewardHistoryEntry
        {
            TimestampUtc = new DateTime(2026, 1, 1, 0, 1, 0, DateTimeKind.Utc),
            Login = "alice",
            GameName = "Game",
            CampaignName = "Campaign",
            ItemName = "Item B",
            Source = "reward_code"
        };

        Assert.True(store.Append(first));
        Assert.True(store.Append(second));
        Assert.False(store.Append(first));
        Assert.Equal(2, store.GetAll().Count);
    }

    [Fact]
    public void Append_NormalizesTimestampToUtc()
    {
        var store = new RewardHistoryStore(PathFor("normalize.json"));
        var unspecified = new DateTime(2026, 5, 6, 7, 8, 9, DateTimeKind.Unspecified);

        store.Append(DropEntry("alice", "drop-1", unspecified));

        var entry = Assert.Single(store.GetAll());
        Assert.Equal(DateTimeKind.Utc, entry.TimestampUtc.Kind);
        Assert.Equal(unspecified.Ticks, entry.TimestampUtc.Ticks);
    }

    [Fact]
    public void CorruptFile_LoadsAsEmpty_AndNextAppendRewritesValidFile()
    {
        var path = PathFor("corrupt.json");
        File.WriteAllText(path, "{ this is not valid json [");

        var store = new RewardHistoryStore(path);
        Assert.Empty(store.GetAll());

        Assert.True(store.Append(DropEntry("alice", "drop-1")));
        Assert.Single(store.GetAll());

        var reloaded = new RewardHistoryStore(path);
        Assert.Single(reloaded.GetAll());
        Assert.Contains("drop-1", File.ReadAllText(path));
    }

    [Fact]
    public void CorruptFile_NonNullOrWrongShape_LoadsAsEmpty()
    {
        var path = PathFor("wrong-shape.json");
        File.WriteAllText(path, "\"just a string\"");

        var store = new RewardHistoryStore(path);
        Assert.Empty(store.GetAll());

        File.WriteAllText(path, "{ \"unexpected\": true }");
        var second = new RewardHistoryStore(path);
        Assert.Empty(second.GetAll());
    }

    [Fact]
    public void GetByLogin_FiltersCaseInsensitive_PreservesOrder_AndHandlesBlankInput()
    {
        var store = new RewardHistoryStore(PathFor("by-login.json"));
        var start = new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);
        store.Append(DropEntry("Alice", "a-1", start.AddMinutes(1)));
        store.Append(DropEntry("Bob", "b-1", start.AddMinutes(2)));
        store.Append(RewardCodeEntry("alice", "CODE-A", start.AddMinutes(3)));

        var alice = store.GetByLogin("ALICE");
        Assert.Equal(2, alice.Count);
        Assert.Equal("a-1", alice[0].DropInstanceId);
        Assert.Equal("CODE-A", alice[1].Code);

        var bob = store.GetByLogin("bob");
        Assert.Single(bob);
        Assert.Equal("b-1", bob[0].DropInstanceId);

        Assert.Empty(store.GetByLogin(null));
        Assert.Empty(store.GetByLogin(""));
        Assert.Empty(store.GetByLogin("   "));
        Assert.Empty(store.GetByLogin("missing"));
    }

    [Fact]
    public void Reload_PicksUpEntriesAppendedExternallyWhileOpen()
    {
        var path = PathFor("reload.json");
        var viewer = new RewardHistoryStore(path);
        viewer.Append(DropEntry("alice", "drop-1"));
        Assert.Single(viewer.GetAll());

        var writer = new RewardHistoryStore(path);
        Assert.True(writer.Append(RewardCodeEntry("alice", "CODE-NEW", new DateTime(2026, 1, 2, 4, 0, 0, DateTimeKind.Utc))));
        Assert.Single(viewer.GetAll());

        viewer.Reload();

        var all = viewer.GetAll();
        Assert.Equal(2, all.Count);
        Assert.Contains(all, entry => entry.Code == "CODE-NEW");
        Assert.Equal(2, viewer.GetByLogin("alice").Count);
        // Dedupe keys are rebuilt from the reloaded file.
        Assert.False(viewer.Append(RewardCodeEntry("alice", "CODE-NEW", new DateTime(2026, 1, 2, 4, 0, 0, DateTimeKind.Utc))));
    }

    [Fact]
    public void Reload_WithCorruptFile_PreservesCurrentEntries()
    {
        var path = PathFor("reload-corrupt.json");
        var store = new RewardHistoryStore(path);
        store.Append(DropEntry("alice", "drop-1"));

        File.WriteAllText(path, "{ broken json");
        store.Reload();

        var preserved = Assert.Single(store.GetAll());
        Assert.Equal("drop-1", preserved.DropInstanceId);
        Assert.True(store.Append(DropEntry("alice", "drop-2")));
        Assert.Equal(2, new RewardHistoryStore(path).GetAll().Count);
    }

    [Fact]
    public void ExportCsv_WritesUtf8BomHeaderEscapingAndInvariantIsoTimestamp()
    {
        var csvPath = Path.Combine(_tempDir, "exports", "history.csv");
        var store = new RewardHistoryStore(PathFor("export.json"));
        var entries = new[]
        {
            new RewardHistoryEntry
            {
                TimestampUtc = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
                Login = "user,one",
                GameName = "Game \"X\"",
                CampaignName = "Camp\nLine",
                ItemName = "Item",
                DropInstanceId = null,
                Code = "CODE-123",
                Source = "reward_code"
            },
            new RewardHistoryEntry
            {
                TimestampUtc = new DateTime(2026, 1, 2, 3, 5, 0, DateTimeKind.Utc),
                Login = "plain",
                GameName = "Game",
                CampaignName = "Camp",
                ItemName = "Item 2",
                DropInstanceId = "drop-1",
                Code = null,
                Source = "drop"
            }
        };

        store.ExportCsv(csvPath, entries);

        var bytes = File.ReadAllBytes(csvPath);
        Assert.True(bytes.Length > 3);
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes.Take(3).ToArray());
        var text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        var expected =
            "TimestampUtc,Login,GameName,CampaignName,ItemName,DropInstanceId,Source,Code\r\n" +
            "2026-01-02T03:04:05.0000000Z,\"user,one\",\"Game \"\"X\"\"\",\"Camp\nLine\",Item,,reward_code,CODE-123\r\n" +
            "2026-01-02T03:05:00.0000000Z,plain,Game,Camp,Item 2,drop-1,drop,\r\n";
        Assert.Equal(expected, text);
    }

    [Fact]
    public void ExportCsv_WithoutEntries_ExportsAllStoredEntries()
    {
        var csvPath = Path.Combine(_tempDir, "all.csv");
        var store = new RewardHistoryStore(PathFor("export-all.json"));
        store.Append(DropEntry("alice", "drop-1", new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc)));
        store.Append(RewardCodeEntry("alice", "CODE-9", new DateTime(2026, 2, 2, 0, 0, 0, DateTimeKind.Utc)));

        store.ExportCsv(csvPath);

        var text = File.ReadAllText(csvPath, Encoding.UTF8);
        var lines = text.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(3, lines.Length);
        Assert.Equal("TimestampUtc,Login,GameName,CampaignName,ItemName,DropInstanceId,Source,Code", lines[0]);
        Assert.Contains("drop-1,drop,", lines[1]);
        Assert.Contains("reward_code,CODE-9", lines[2]);
    }

    [Fact]
    public void ExportCsv_EmptyEntries_WritesOnlyHeaderWithBom()
    {
        var csvPath = Path.Combine(_tempDir, "empty.csv");
        var store = new RewardHistoryStore(PathFor("export-empty.json"));

        store.ExportCsv(csvPath, Array.Empty<RewardHistoryEntry>());

        var bytes = File.ReadAllBytes(csvPath);
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes.Take(3).ToArray());
        var text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        Assert.Equal("TimestampUtc,Login,GameName,CampaignName,ItemName,DropInstanceId,Source,Code\r\n", text);
    }

    [Fact]
    public void ExportCsv_BlankPath_Throws()
    {
        var store = new RewardHistoryStore(PathFor("blank-path.json"));

        Assert.ThrowsAny<ArgumentException>(() => store.ExportCsv("   "));
    }

    [Fact]
    public void Append_ConcurrentCalls_PersistUniqueEntriesWithoutCorruption()
    {
        var path = PathFor("concurrent.json");
        var store = new RewardHistoryStore(path);
        var start = new DateTime(2026, 4, 1, 0, 0, 0, DateTimeKind.Utc);

        Parallel.For(0, 40, i =>
        {
            Assert.True(store.Append(DropEntry("alice", $"drop-{i}", start.AddSeconds(i))));
            Assert.False(store.Append(DropEntry("alice", $"drop-{i}", start.AddSeconds(i))));
        });

        Assert.Equal(40, store.GetAll().Count);
        Assert.Equal(40, new RewardHistoryStore(path).GetAll().Count);
    }
}
