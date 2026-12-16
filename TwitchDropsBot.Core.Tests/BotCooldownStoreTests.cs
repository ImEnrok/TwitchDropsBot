using TwitchDropsBot.Core.Platform.Shared.Services;

namespace TwitchDropsBot.Core.Tests;

public class BotCooldownStoreTests
{
    [Fact]
    public void Set_PersistsAcrossInstances()
    {
        var path = Path.Combine(Path.GetTempPath(), "tdb-cooldown-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var timestamp = new DateTime(2026, 12, 16, 19, 0, 0, DateTimeKind.Utc);
            var store = new BotCooldownStore(path);
            store.Set("im_ace_man|seed|Hunt: Showdown 1896", timestamp);

            var reloaded = new BotCooldownStore(path);

            Assert.True(reloaded.TryGet("im_ace_man|seed|Hunt: Showdown 1896", out var actual));
            Assert.Equal(timestamp, actual);
            Assert.False(reloaded.TryGet("im_ace_man|seed|Other", out _));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void CorruptFile_IsIgnoredAndDoesNotThrow()
    {
        var path = Path.Combine(Path.GetTempPath(), "tdb-cooldown-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(path, "not json");
            var store = new BotCooldownStore(path);

            Assert.False(store.TryGet("any", out _));
            store.Set("any", DateTime.UtcNow);
            Assert.True(store.TryGet("any", out _));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void PruneExpired_RemovesOnlyOldEntries()
    {
        var path = Path.Combine(Path.GetTempPath(), "tdb-cooldown-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var now = new DateTime(2026, 12, 16, 19, 0, 0, DateTimeKind.Utc);
            var store = new BotCooldownStore(path);
            store.Set("old", now.AddDays(-8));
            store.Set("fresh", now.AddHours(-1));

            store.PruneExpired(now, TimeSpan.FromDays(7));

            Assert.False(store.TryGet("old", out _));
            Assert.True(store.TryGet("fresh", out _));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
