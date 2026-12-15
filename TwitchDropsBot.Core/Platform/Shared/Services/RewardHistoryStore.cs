using System.Globalization;
using System.Text;
using System.Text.Json;
using TwitchDropsBot.Core.Platform.Shared.Helpers;

namespace TwitchDropsBot.Core.Platform.Shared.Services;

public sealed record RewardHistoryEntry
{
    public DateTime TimestampUtc { get; init; }
    public string Login { get; init; } = string.Empty;
    public string GameName { get; init; } = string.Empty;
    public string CampaignName { get; init; } = string.Empty;
    public string ItemName { get; init; } = string.Empty;
    public string? DropInstanceId { get; init; }
    public string? Code { get; init; }
    public string Source { get; init; } = "drop";
    public string? ImageUrl { get; init; }
}

/// <summary>
/// Local reward claim and reward code history. Persistence is best effort: corrupt files load as
/// empty and write failures never propagate to the bot. All access is thread safe.
/// </summary>
public sealed class RewardHistoryStore
{
    private const string DefaultFileName = "reward-history.json";
    private const string CsvHeader = "TimestampUtc,Login,GameName,CampaignName,ItemName,DropInstanceId,Source,Code";
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly UTF8Encoding Utf8WithBom = new(encoderShouldEmitUTF8Identifier: true);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly object _lock = new();
    private readonly List<RewardHistoryEntry> _entries = new();
    private readonly HashSet<string> _keys = new(StringComparer.Ordinal);

    public string FilePath { get; }

    public RewardHistoryStore(string? filePath = null)
    {
        FilePath = string.IsNullOrWhiteSpace(filePath) ? GetDefaultPath() : filePath;
        Reload();
    }

    public static string GetDefaultPath()
    {
        return Path.Combine(ConfigPathHelper.GetConfigDirectory(), DefaultFileName);
    }

    /// <summary>
    /// Appends a reward claim or reward code entry. Returns false when an identical claim already
    /// exists in the store. The entry is normalized to UTC and persisted atomically when added.
    /// </summary>
    public bool Append(RewardHistoryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        var normalized = Normalize(entry);
        var key = BuildKey(normalized);

        lock (_lock)
        {
            if (!_keys.Add(key))
            {
                return false;
            }

            _entries.Add(normalized);
            TrySaveLocked();
            return true;
        }
    }

    public IReadOnlyList<RewardHistoryEntry> GetAll()
    {
        lock (_lock)
        {
            return _entries
                .OrderBy(entry => entry.TimestampUtc)
                .ToList();
        }
    }

    public IReadOnlyList<RewardHistoryEntry> GetByLogin(string? login)
    {
        if (string.IsNullOrWhiteSpace(login))
        {
            return Array.Empty<RewardHistoryEntry>();
        }

        var trimmed = login.Trim();
        lock (_lock)
        {
            return _entries
                .Where(entry => string.Equals(entry.Login, trimmed, StringComparison.OrdinalIgnoreCase))
                .OrderBy(entry => entry.TimestampUtc)
                .ToList();
        }
    }

    /// <summary>
    /// Writes UTF-8 CSV with BOM. When <paramref name="entries"/> is null all stored entries are exported.
    /// </summary>
    public void ExportCsv(string path, IEnumerable<RewardHistoryEntry>? entries = null)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("A CSV export path is required.", nameof(path));
        }

        var snapshot = entries is null
            ? GetAll()
            : entries
                .Where(entry => entry is not null)
                .Select(Normalize)
                .ToList();

        var builder = new StringBuilder();
        builder.Append(CsvHeader).Append("\r\n");
        foreach (var entry in snapshot)
        {
            var fields = new[]
            {
                NormalizeUtc(entry.TimestampUtc).ToString("O", CultureInfo.InvariantCulture),
                entry.Login ?? string.Empty,
                entry.GameName ?? string.Empty,
                entry.CampaignName ?? string.Empty,
                entry.ItemName ?? string.Empty,
                entry.DropInstanceId ?? string.Empty,
                entry.Source ?? string.Empty,
                entry.Code ?? string.Empty
            };

            builder.Append(string.Join(",", fields.Select(EscapeCsvField))).Append("\r\n");
        }

        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(path, builder.ToString(), Utf8WithBom);
    }

    private static string EscapeCsvField(string? value)
    {
        var text = value ?? string.Empty;
        if (text.IndexOfAny(new[] { ',', '"', '\r', '\n' }) < 0)
        {
            return text;
        }

        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }

    private static RewardHistoryEntry Normalize(RewardHistoryEntry entry)
    {
        return entry with
        {
            TimestampUtc = NormalizeUtc(entry.TimestampUtc),
            Login = entry.Login ?? string.Empty,
            GameName = entry.GameName ?? string.Empty,
            CampaignName = entry.CampaignName ?? string.Empty,
            ItemName = entry.ItemName ?? string.Empty,
            Source = string.IsNullOrWhiteSpace(entry.Source) ? "drop" : entry.Source,
            DropInstanceId = string.IsNullOrEmpty(entry.DropInstanceId) ? null : entry.DropInstanceId,
            Code = string.IsNullOrEmpty(entry.Code) ? null : entry.Code,
            ImageUrl = string.IsNullOrEmpty(entry.ImageUrl) ? null : entry.ImageUrl
        };
    }

    private static string BuildKey(RewardHistoryEntry entry)
    {
        var login = (entry.Login ?? string.Empty).Trim().ToLowerInvariant();
        var source = entry.Source ?? string.Empty;
        var dropInstanceId = entry.DropInstanceId ?? string.Empty;
        var code = entry.Code ?? string.Empty;

        if (dropInstanceId.Length == 0 && code.Length == 0)
        {
            return string.Join(
                '\u001F',
                "fallback",
                login,
                source,
                entry.GameName ?? string.Empty,
                entry.CampaignName ?? string.Empty,
                entry.ItemName ?? string.Empty);
        }

        return string.Join('\u001F', login, source, dropInstanceId, code);
    }

    /// <summary>
    /// Re-reads the history file so long-lived readers (for example an open history dialog) pick up
    /// entries appended by another store instance. Missing or empty files clear the in-memory list;
    /// unreadable or corrupt files leave the current in-memory entries untouched.
    /// </summary>
    public void Reload()
    {
        lock (_lock)
        {
            try
            {
                if (!File.Exists(FilePath))
                {
                    ReplaceLocked(new List<RewardHistoryEntry>(), new HashSet<string>(StringComparer.Ordinal));
                    return;
                }

                var content = File.ReadAllText(FilePath);
                if (string.IsNullOrWhiteSpace(content))
                {
                    ReplaceLocked(new List<RewardHistoryEntry>(), new HashSet<string>(StringComparer.Ordinal));
                    return;
                }

                using var document = JsonDocument.Parse(content);
                var root = document.RootElement;
                if (root.ValueKind == JsonValueKind.Object &&
                    root.TryGetProperty("entries", out var wrapped) &&
                    wrapped.ValueKind == JsonValueKind.Array)
                {
                    root = wrapped;
                }

                if (root.ValueKind != JsonValueKind.Array)
                {
                    return;
                }

                var loadedEntries = new List<RewardHistoryEntry>();
                var loadedKeys = new HashSet<string>(StringComparer.Ordinal);
                foreach (var element in root.EnumerateArray())
                {
                    if (element.ValueKind != JsonValueKind.Object)
                    {
                        continue;
                    }

                    RewardHistoryEntry? entry;
                    try
                    {
                        entry = element.Deserialize<RewardHistoryEntry>(JsonOptions);
                    }
                    catch (JsonException)
                    {
                        continue;
                    }

                    if (entry is null)
                    {
                        continue;
                    }

                    var normalized = Normalize(entry);
                    var key = BuildKey(normalized);
                    if (loadedKeys.Add(key))
                    {
                        loadedEntries.Add(normalized);
                    }
                }

                ReplaceLocked(loadedEntries, loadedKeys);
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
            {
                // Keep the current entries when the file cannot be read or parsed.
            }
        }
    }

    private void ReplaceLocked(List<RewardHistoryEntry> entries, HashSet<string> keys)
    {
        _entries.Clear();
        _entries.AddRange(entries);
        _keys.Clear();
        foreach (var key in keys)
        {
            _keys.Add(key);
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

            var json = JsonSerializer.Serialize(_entries, JsonOptions);
            WriteAtomically(FilePath, json);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            // Persistence is best effort; in-memory history still works for this process.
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
