namespace TwitchDropsBot.Core.Platform.Twitch.Models;

/// <summary>
/// Canonical, alias-aware matching for Twitch games against user-entered names/keys.
/// Values are trimmed and lowercased with the invariant culture. Built-in aliases:
/// "overwatch 2" &lt;-&gt; "overwatch". Aliases from <c>BotSettings.GameAliases</c> are merged
/// with the built-in pairs, treated bidirectionally and resolved chain-safely (cycles are allowed).
/// </summary>
public static class GameNameMatcher
{
    private static readonly (string Key, string Value)[] BuiltInAliasPairs =
    {
        ("overwatch 2", "overwatch"),
    };

    public static string Normalize(string? value)
    {
        return value?.Trim().ToLowerInvariant() ?? string.Empty;
    }

    public static bool Matches(Game? game, IEnumerable<string>? entries,
        IReadOnlyDictionary<string, string>? aliases = null)
    {
        if (game is null || entries is null)
        {
            return false;
        }

        var resolver = new AliasResolver(aliases);
        var gameKeys = BuildGameKeys(game, resolver);
        if (gameKeys.Count == 0)
        {
            return false;
        }

        foreach (var entry in entries)
        {
            var entryKey = resolver.ResolveKey(entry);
            if (entryKey.Length > 0 && gameKeys.Contains(entryKey))
            {
                return true;
            }
        }

        return false;
    }

    public static string ResolveKey(string? value, IReadOnlyDictionary<string, string>? aliases = null)
    {
        return new AliasResolver(aliases).ResolveKey(value);
    }

    public static int FindMatchIndex(Game? game, IReadOnlyList<string>? entries,
        IReadOnlyDictionary<string, string>? aliases = null)
    {
        if (game is null || entries is null)
        {
            return -1;
        }

        var resolver = new AliasResolver(aliases);
        var gameKeys = BuildGameKeys(game, resolver);
        if (gameKeys.Count == 0)
        {
            return -1;
        }

        for (var i = 0; i < entries.Count; i++)
        {
            var entryKey = resolver.ResolveKey(entries[i]);
            if (entryKey.Length > 0 && gameKeys.Contains(entryKey))
            {
                return i;
            }
        }

        return -1;
    }

    private static HashSet<string> BuildGameKeys(Game game, AliasResolver resolver)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        AddKey(keys, resolver, game.DisplayName);
        AddKey(keys, resolver, game.Name);
        AddKey(keys, resolver, game.Slug);
        AddKey(keys, resolver, game.Id);
        return keys;
    }

    private static void AddKey(HashSet<string> keys, AliasResolver resolver, string? value)
    {
        var key = resolver.ResolveKey(value);
        if (key.Length > 0)
        {
            keys.Add(key);
        }
    }

    private sealed class AliasResolver
    {
        private readonly Dictionary<string, List<string>> _edges = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _canonicalCache = new(StringComparer.Ordinal);

        public AliasResolver(IReadOnlyDictionary<string, string>? aliases)
        {
            foreach (var (key, value) in BuiltInAliasPairs)
            {
                AddEdge(Normalize(key), Normalize(value));
            }

            if (aliases is null)
            {
                return;
            }

            foreach (var alias in aliases)
            {
                AddEdge(Normalize(alias.Key), Normalize(alias.Value));
            }
        }

        public string ResolveKey(string? value)
        {
            var normalized = Normalize(value);
            if (normalized.Length == 0 || !_edges.ContainsKey(normalized))
            {
                return normalized;
            }

            if (_canonicalCache.TryGetValue(normalized, out var cached))
            {
                return cached;
            }

            var visited = new HashSet<string>(StringComparer.Ordinal);
            var queue = new Queue<string>();
            visited.Add(normalized);
            queue.Enqueue(normalized);
            var canonical = normalized;

            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                if (string.CompareOrdinal(current, canonical) < 0)
                {
                    canonical = current;
                }

                if (!_edges.TryGetValue(current, out var neighbors))
                {
                    continue;
                }

                foreach (var neighbor in neighbors)
                {
                    if (visited.Add(neighbor))
                    {
                        queue.Enqueue(neighbor);
                    }
                }
            }

            foreach (var node in visited)
            {
                _canonicalCache[node] = canonical;
            }

            return canonical;
        }

        private void AddEdge(string key, string value)
        {
            if (key.Length == 0 || value.Length == 0 || string.Equals(key, value, StringComparison.Ordinal))
            {
                return;
            }

            AddNeighbor(key, value);
            AddNeighbor(value, key);
        }

        private void AddNeighbor(string from, string to)
        {
            if (!_edges.TryGetValue(from, out var neighbors))
            {
                neighbors = new List<string>();
                _edges[from] = neighbors;
            }

            if (!neighbors.Contains(to, StringComparer.Ordinal))
            {
                neighbors.Add(to);
            }
        }
    }
}
