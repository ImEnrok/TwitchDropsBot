using System.Text;
using System.Text.Json;
using TwitchDropsBot.Core.Platform.Shared.Helpers;

namespace TwitchDropsBot.Core.Platform.Shared.Services;

/// <summary>
/// Persistent record of recently sent notifications. Keys are recorded with UTC timestamps so
/// duplicate notifications are suppressed even across restarts. Storage is best effort: IO or
/// parse failures never propagate to notification callers.
/// </summary>
public sealed class NotificationDedupeStore
{
    private static readonly TimeSpan EntryRetention = TimeSpan.FromDays(31);
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private readonly object _lock = new();
    private readonly Dictionary<string, DateTime> _entries = new(StringComparer.Ordinal);
    private readonly Func<DateTime> _utcNow;

    public string FilePath { get; }

    public NotificationDedupeStore(string filePath, Func<DateTime>? utcNow = null)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException("A dedupe state file path is required.", nameof(filePath));
        }

        FilePath = filePath;
        _utcNow = utcNow ?? (() => DateTime.UtcNow);
        Load();
    }

    public static string GetDefaultPath()
    {
        return Path.Combine(ConfigPathHelper.GetConfigDirectory(), "notification-state.json");
    }

    /// <summary>
    /// Returns true and records the key when it has not been sent within <paramref name="ttl"/>.
    /// Returns false when a previous send is still inside the TTL window.
    /// </summary>
    public bool ShouldSend(string key, TimeSpan ttl)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return true;
        }

        lock (_lock)
        {
            var now = NormalizeUtc(_utcNow());
            PruneLocked(now);

            if (_entries.TryGetValue(key, out var lastSentUtc))
            {
                if (now < lastSentUtc || now - lastSentUtc < ttl)
                {
                    return false;
                }
            }

            _entries[key] = now;
            TrySaveLocked();
            return true;
        }
    }

    public IReadOnlyDictionary<string, DateTime> Snapshot()
    {
        lock (_lock)
        {
            return new Dictionary<string, DateTime>(_entries, StringComparer.Ordinal);
        }
    }

    public bool HasKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return false;
        }

        lock (_lock)
        {
            PruneLocked(NormalizeUtc(_utcNow()));
            return _entries.ContainsKey(key);
        }
    }

    /// <summary>
    /// Records a key as already seen without going through the send check. Used to silently seed
    /// known campaigns on first run so they are not announced as new.
    /// </summary>
    public void MarkSeen(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return;
        }

        lock (_lock)
        {
            var now = NormalizeUtc(_utcNow());
            PruneLocked(now);
            _entries[key] = now;
            TrySaveLocked();
        }
    }

    private void PruneLocked(DateTime now)
    {
        if (_entries.Count == 0)
        {
            return;
        }

        var cutoff = now - EntryRetention;
        var expiredKeys = _entries
            .Where(pair => pair.Value < cutoff || pair.Value > now.AddDays(1))
            .Select(pair => pair.Key)
            .ToList();
        foreach (var key in expiredKeys)
        {
            _entries.Remove(key);
        }
    }

    private void Load()
    {
        lock (_lock)
        {
            try
            {
                if (!File.Exists(FilePath))
                {
                    return;
                }

                var content = File.ReadAllText(FilePath);
                if (string.IsNullOrWhiteSpace(content))
                {
                    return;
                }

                using var document = JsonDocument.Parse(content);
                if (document.RootElement.ValueKind != JsonValueKind.Object ||
                    !document.RootElement.TryGetProperty("entries", out var entriesElement) ||
                    entriesElement.ValueKind != JsonValueKind.Object)
                {
                    return;
                }

                foreach (var property in entriesElement.EnumerateObject())
                {
                    if (string.IsNullOrWhiteSpace(property.Name) || property.Value.ValueKind != JsonValueKind.String)
                    {
                        continue;
                    }

                    if (DateTime.TryParse(
                            property.Value.GetString(),
                            System.Globalization.CultureInfo.InvariantCulture,
                            System.Globalization.DateTimeStyles.AssumeUniversal |
                            System.Globalization.DateTimeStyles.AdjustToUniversal,
                            out var parsed))
                    {
                        _entries[property.Name] = NormalizeUtc(parsed);
                    }
                }
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
            {
                _entries.Clear();
            }
        }
    }

    private void TrySaveLocked()
    {
        try
        {
            var directory = Path.GetDirectoryName(FilePath);
            if (string.IsNullOrEmpty(directory))
            {
                directory = Directory.GetCurrentDirectory();
            }

            Directory.CreateDirectory(directory);

            var entries = new Dictionary<string, DateTime>(_entries.Count, StringComparer.Ordinal);
            foreach (var pair in _entries)
            {
                entries[pair.Key] = NormalizeUtc(pair.Value);
            }

            var payload = new Dictionary<string, object?>
            {
                ["version"] = 1,
                ["entries"] = entries
            };
            var json = JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true });
            WriteAtomically(FilePath, json);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            // Persistence is best effort; in-memory dedupe still works for this process.
        }
    }

    private static void WriteAtomically(string targetPath, string content)
    {
        var directory = Path.GetDirectoryName(targetPath);
        if (string.IsNullOrEmpty(directory))
        {
            directory = Directory.GetCurrentDirectory();
        }

        var tempPath = Path.Combine(
            directory,
            "." + Path.GetFileName(targetPath) + "." + Guid.NewGuid().ToString("N") + ".tmp");

        try
        {
            var bytes = Utf8NoBom.GetBytes(content);
            using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(flushToDisk: true);
            }

            if (File.Exists(targetPath))
            {
                try
                {
                    File.Replace(tempPath, targetPath, destinationBackupFileName: null, ignoreMetadataErrors: true);
                }
                catch (Exception ex) when (ex is IOException or PlatformNotSupportedException or UnauthorizedAccessException)
                {
                    File.Move(tempPath, targetPath, overwrite: true);
                }
            }
            else
            {
                File.Move(tempPath, targetPath, overwrite: true);
            }
        }
        finally
        {
            try
            {
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Best effort temp cleanup.
            }
        }
    }

    private static DateTime NormalizeUtc(DateTime value)
    {
        return value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
        };
    }
}
