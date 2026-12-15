using TwitchDropsBot.Core.Platform.Shared.Helpers;
using TwitchDropsBot.Core.Platform.Twitch.Models;

namespace TwitchDropsBot.Core.Tests;

public class GameFilterTests
{
    private static Game CreateGame() => new()
    {
        DisplayName = "Hades II",
        Name = "Hades II Name",
        Slug = "hades-2",
        Id = "123456"
    };

    [Fact]
    public void Matches_NullGame_ReturnsFalse()
    {
        Assert.False(GameFilter.Matches(null, new[] { "Hades II" }));
    }

    [Fact]
    public void Matches_NullNames_ReturnsFalse()
    {
        Assert.False(GameFilter.Matches(CreateGame(), null));
    }

    [Fact]
    public void Matches_EmptyNames_ReturnsFalse()
    {
        Assert.False(GameFilter.Matches(CreateGame(), Array.Empty<string>()));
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
    public void Matches_AnyGameField_TrimmedCaseInsensitive_ReturnsTrue(string name)
    {
        Assert.True(GameFilter.Matches(CreateGame(), new[] { name }));
    }

    [Fact]
    public void Matches_TrimsNameEntriesAndGameFields()
    {
        var game = new Game
        {
            DisplayName = "  Hades II  ",
            Name = "  Hades II Name ",
            Slug = " hades-2 ",
            Id = " 123456 "
        };

        Assert.True(GameFilter.Matches(game, new[] { "hades ii" }));
        Assert.True(GameFilter.Matches(game, new[] { "hades ii name" }));
        Assert.True(GameFilter.Matches(game, new[] { "hades-2" }));
        Assert.True(GameFilter.Matches(game, new[] { "123456" }));
    }

    [Fact]
    public void Matches_AnyNameInList_ReturnsTrue()
    {
        var names = new[] { "Valheim", "Hollow Knight", "  hades ii  " };

        Assert.True(GameFilter.Matches(CreateGame(), names));
    }

    [Fact]
    public void Matches_NoMatchingName_ReturnsFalse()
    {
        Assert.False(GameFilter.Matches(CreateGame(), new[] { "Hades", "Hollow Knight" }));
    }

    [Fact]
    public void Matches_DoesNotMatchPartialValues()
    {
        Assert.False(GameFilter.Matches(CreateGame(), new[] { "Hades" }));
        Assert.False(GameFilter.Matches(CreateGame(), new[] { "hades-2-extra" }));
    }

    [Fact]
    public void Matches_IgnoresNullEmptyAndWhitespaceNames()
    {
        var names = new List<string?> { null, string.Empty, "   " };

        Assert.False(GameFilter.Matches(CreateGame(), names!));
        Assert.True(GameFilter.Matches(CreateGame(), new List<string?> { null, "  ", "HADES II" }!));
    }

    [Fact]
    public void Matches_GameWithAllFieldsNull_ReturnsFalse()
    {
        Assert.False(GameFilter.Matches(new Game(), new[] { "Hades II", "" }));
    }

    [Fact]
    public void Matches_OnlyMatchingFieldAmongNullFields_ReturnsTrue()
    {
        var game = new Game { Slug = "hades-2" };

        Assert.True(GameFilter.Matches(game, new[] { "HADES-2" }));
        Assert.False(GameFilter.Matches(game, new[] { "Hades II" }));
    }
}
