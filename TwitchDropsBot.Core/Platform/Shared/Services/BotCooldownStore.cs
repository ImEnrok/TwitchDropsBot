using System.Text.Json;
using TwitchDropsBot.Core.Platform.Shared.Helpers;

namespace TwitchDropsBot.Core.Platform.Shared.Services;

/// <summary>
/// Persists bot cooldowns (failed seed attempts, failed campaign starts) so a restart
/// does not repeatedly spend minutes on the same dead campaign/game.
/// </summary>
public sealed class BotCooldownStore
{
    private static readonly object Sync = new();
    private readonly string _path;
    private readonly Dictionary<string, DateTime> _entries = new(StringComparer.OrdinalIgnoreCase);

    public BotCooldownStore(string? path = null)
    {
        _path = string.IsNullOrWhiteSpace(path)
            ? Path.Combine(ConfigPathHelper.GetConfigDirectory(), "bot-cooldowns.json")
            : path;
        LoadFromDisk();
    }

    public bool TryGet(string key, out DateTime timestamp)
    {
        lock (Sync)
        {
            if (_entries.TryGetValue(key, out timestamp))
            {
                return true;
            }
        }

        timestamp = default;
        return false;
    }

    public IReadOnlyDictionary<string, DateTime> GetWithPrefix(string prefix)
    {
        lock (Sync)
        {
            return _entries
                .Where(pair => pair.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase);
        }
    }

    public void Set(string key, DateTime timestampUtc)
    {
        var normalized = timestampUtc.Kind == DateTimeKind.Utc
            ? timestampUtc
            : timestampUtc.ToUniversalTime();
        lock (Sync)
        {
            LoadFromDisk();
            _entries[key] = normalized;
            SaveToDisk();
        }
    }

    public void PruneExpired(DateTime utcNow, TimeSpan maxAge)
    {
        lock (Sync)
        {
            LoadFromDisk();
            var cutoff = utcNow - maxAge;
            var expiredKeys = _entries
                .Where(pair => pair.Value < cutoff)
                .Select(pair => pair.Key)
                .ToList();
            foreach (var key in expiredKeys)
            {
                _entries.Remove(key);
            }

            if (expiredKeys.Count > 0)
            {
                SaveToDisk();
            }
        }
    }

    private void LoadFromDisk()
    {
        try
        {
            if (!File.Exists(_path))
            {
                return;
            }

            var json = File.ReadAllText(_path);
            var loaded = JsonSerializer.Deserialize<Dictionary<string, DateTime>>(json);
            if (loaded is null)
            {
                return;
            }

            foreach (var pair in loaded)
            {
                if (string.IsNullOrWhiteSpace(pair.Key))
                {
                    continue;
                }

                _entries[pair.Key] = pair.Value.Kind == DateTimeKind.Utc
                    ? pair.Value
                    : pair.Value.ToUniversalTime();
            }
        }
        catch
        {
            // A corrupt cooldown file must never break bot startup; treat it as empty.
        }
    }

    private void SaveToDisk()
    {
        try
        {
            var directory = Path.GetDirectoryName(_path);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var json = JsonSerializer.Serialize(_entries);
            File.WriteAllText(_path, json);
        }
        catch
        {
            // Cooldown persistence is best-effort.
        }
    }
}
