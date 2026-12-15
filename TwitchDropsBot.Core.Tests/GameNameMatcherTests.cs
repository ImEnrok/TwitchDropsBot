using TwitchDropsBot.Core.Platform.Twitch.Models;

namespace TwitchDropsBot.Core.Tests;

public class GameNameMatcherTests
{
    private static Game CreateGame(string? displayName = "Hades II", string? name = "Hades II Name",
        string? slug = "hades-2", string? id = "123456") => new()
    {
        DisplayName = displayName,
        Name = name,
        Slug = slug,
        Id = id
    };

    [Theory]
    [InlineData("  Hades II  ", "hades ii")]
    [InlineData("HADES", "hades")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    [InlineData(null, "")]
    public void Normalize_TrimsAndLowercases(string? input, string expected)
    {
        Assert.Equal(expected, GameNameMatcher.Normalize(input));
    }

    [Fact]
    public void Matches_NullGameOrNullOrEmptyEntries_ReturnsFalse()
    {
        Assert.False(GameNameMatcher.Matches(null, new[] { "Hades II" }));
        Assert.False(GameNameMatcher.Matches(CreateGame(), null));
        Assert.False(GameNameMatcher.Matches(CreateGame(), Array.Empty<string>()));
    }

    [Theory]
    [InlineData("Hades II")]
    [InlineData("hades ii")]
    [InlineData("  HADES II  ")]
    [InlineData("Hades II Name")]
    [InlineData("hades ii name")]
    [InlineData("hades-2")]
    [InlineData("HADES-2")]
    [InlineData("123456")]
    public void Matches_AnyGameField_CaseAndWhitespaceInsensitive_ReturnsTrue(string entry)
    {
        Assert.True(GameNameMatcher.Matches(CreateGame(), new[] { entry }));
    }

    [Fact]
    public void Matches_GameFieldsWithWhitespace_AreTrimmed()
    {
        var game = CreateGame("  Hades II  ", "  Hades II Name ", " hades-2 ", " 123456 ");

        Assert.True(GameNameMatcher.Matches(game, new[] { "hades ii" }));
        Assert.True(GameNameMatcher.Matches(game, new[] { "hades ii name" }));
        Assert.True(GameNameMatcher.Matches(game, new[] { "hades-2" }));
        Assert.True(GameNameMatcher.Matches(game, new[] { "123456" }));
    }

    [Fact]
    public void Matches_AnyEntryInList_ReturnsTrue()
    {
        Assert.True(GameNameMatcher.Matches(CreateGame(), new[] { "Valheim", "Hollow Knight", "  hades ii  " }));
    }

    [Fact]
    public void Matches_DoesNotMatchPartialValues()
    {
        Assert.False(GameNameMatcher.Matches(CreateGame(), new[] { "Hades" }));
        Assert.False(GameNameMatcher.Matches(CreateGame(), new[] { "hades-2-extra" }));
    }

    [Fact]
    public void Matches_IgnoresNullEmptyAndWhitespaceEntries()
    {
        var entries = new List<string?> { null, string.Empty, "   " };

        Assert.False(GameNameMatcher.Matches(CreateGame(), entries!));
        Assert.True(GameNameMatcher.Matches(CreateGame(), new List<string?> { null, "  ", "HADES II" }!));
    }

    [Fact]
    public void Matches_GameWithAllFieldsNull_ReturnsFalse()
    {
        Assert.False(GameNameMatcher.Matches(new Game(), new[] { "Hades II", "" }));
        Assert.False(GameNameMatcher.Matches(new Game { Slug = "hades-2" }, new[] { "Hades II" }));
        Assert.True(GameNameMatcher.Matches(new Game { Slug = "hades-2" }, new[] { "HADES-2" }));
    }

    [Fact]
    public void Matches_BuiltInAlias_Overwatch2AndOverwatch_MatchBothWays()
    {
        var overwatch2 = CreateGame("Overwatch 2", "Overwatch 2", "overwatch-2", "515025");
        var overwatch = CreateGame("Overwatch", "Overwatch", "overwatch", "488552");

        Assert.True(GameNameMatcher.Matches(overwatch2, new[] { "overwatch" }));
        Assert.True(GameNameMatcher.Matches(overwatch2, new[] { "  Overwatch  " }));
        Assert.True(GameNameMatcher.Matches(overwatch, new[] { "Overwatch 2" }));
        Assert.True(GameNameMatcher.Matches(overwatch, new[] { "  overwatch 2 " }));
    }

    [Fact]
    public void ResolveKey_BuiltInAlias_MapsToSameCanonicalKey()
    {
        Assert.Equal("overwatch", GameNameMatcher.ResolveKey("Overwatch 2"));
        Assert.Equal("overwatch", GameNameMatcher.ResolveKey(" overwatch "));
        Assert.Equal("hades ii", GameNameMatcher.ResolveKey("  HADES II "));
        Assert.Equal("", GameNameMatcher.ResolveKey("   "));
    }

    [Fact]
    public void Matches_CustomAliasMap_IsBidirectionalAndCaseInsensitive()
    {
        var aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [" Valorant "] = " ROCKET-LEAGUE "
        };

        Assert.True(GameNameMatcher.Matches(CreateGame("Valorant", null, "valorant", "1"), new[] { "rocket-league" }, aliases));
        Assert.True(GameNameMatcher.Matches(CreateGame("Rocket League", null, "rocket-league", "2"), new[] { "VALORANT" }, aliases));
        Assert.False(GameNameMatcher.Matches(CreateGame("Valorant", null, "valorant", "1"), new[] { "Rocket League" }, aliases));
    }

    [Fact]
    public void Matches_CustomAliasMap_ChainsAndCyclesAreSafe()
    {
        var chain = new Dictionary<string, string>
        {
            ["a"] = "b",
            ["b"] = "c"
        };
        var cycle = new Dictionary<string, string>
        {
            ["x"] = "y",
            ["y"] = "x"
        };

        Assert.True(GameNameMatcher.Matches(CreateGame("A", null, null, null), new[] { "C" }, chain));
        Assert.True(GameNameMatcher.Matches(CreateGame("C", null, null, null), new[] { "A" }, chain));
        Assert.True(GameNameMatcher.Matches(CreateGame("B", null, null, null), new[] { "C" }, chain));
        Assert.True(GameNameMatcher.Matches(CreateGame("X", null, null, null), new[] { "Y" }, cycle));
        Assert.False(GameNameMatcher.Matches(CreateGame("X", null, null, null), new[] { "Z" }, cycle));
    }

    [Fact]
    public void Matches_CustomAliasMap_ConnectsWithBuiltInAlias()
    {
        var aliases = new Dictionary<string, string>
        {
            ["overwatch"] = "ow"
        };
        var overwatch2 = CreateGame("Overwatch 2", "Overwatch 2", "overwatch-2", "515025");

        Assert.True(GameNameMatcher.Matches(overwatch2, new[] { "OW" }, aliases));
    }

    [Fact]
    public void Matches_CustomAliasMap_IgnoresNullEmptyKeysAndValues()
    {
        var source = new Dictionary<string, string?>
        {
            [""] = "valorant",
            ["foo"] = "",
            ["  "] = "   ",
            ["baz"] = null
        };
        var aliases = source.ToDictionary(pair => pair.Key, pair => pair.Value ?? string.Empty);

        Assert.True(GameNameMatcher.Matches(CreateGame("Hades II", null, "hades-2", "1"), new[] { "hades ii" }, aliases));
        Assert.False(GameNameMatcher.Matches(CreateGame("Hades II", null, "hades-2", "1"), new[] { "valorant" }, aliases));
    }

    [Fact]
    public void Matches_NullAliasMap_FallsBackToBuiltInAliases()
    {
        var overwatch2 = CreateGame("Overwatch 2", null, "overwatch-2", "515025");

        Assert.True(GameNameMatcher.Matches(overwatch2, new[] { "Overwatch" }, null));
    }

    [Fact]
    public void FindMatchIndex_ReturnsFirstMatchingEntryOrMinusOne()
    {
        var entries = new[] { "Hades II", "Overwatch 2", "Overwatch" };
        var overwatch = CreateGame("Overwatch", "Overwatch", "overwatch", "488552");

        Assert.Equal(0, GameNameMatcher.FindMatchIndex(CreateGame(), entries));
        Assert.Equal(1, GameNameMatcher.FindMatchIndex(overwatch, entries));
        Assert.Equal(-1, GameNameMatcher.FindMatchIndex(CreateGame("Valheim", null, "valheim", "9"), entries));
        Assert.Equal(-1, GameNameMatcher.FindMatchIndex(null, entries));
        Assert.Equal(-1, GameNameMatcher.FindMatchIndex(overwatch, null));
    }
}
