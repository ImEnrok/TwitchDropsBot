using TwitchDropsBot.Core.Platform.Kick.Settings;
using TwitchDropsBot.Core.Platform.Shared.Settings;

namespace TwitchDropsBot.Core.Tests;

public class KickAccountSettingsEditingTests
{
    [Fact]
    public void Upsert_ExistingIdReplacementDefaults_PreservesPreferencesAndEnabled()
    {
        var settings = new BotSettings();
        var existing = new KickUserSettings
        {
            Id = "1",
            Login = "alice",
            BearerToken = "old-token",
            Enabled = false,
            FavouriteGames = new List<string> { "Game A" },
            AvoidGames = new List<string> { "Game B" },
            PreferredChannels = new List<string> { "channel1" },
            ManualChannel = "manual"
        };
        settings.KickSettings.KickUsers.Add(existing);

        var replacement = new KickUserSettings
        {
            Id = "1",
            Login = "alice_new",
            BearerToken = "new-token",
            Enabled = true
        };

        KickAccountSettingsEditor.Upsert(settings, replacement);

        var stored = Assert.Single(settings.KickSettings.KickUsers);
        Assert.Same(replacement, stored);
        Assert.Equal("alice_new", stored.Login);
        Assert.Equal("new-token", stored.BearerToken);
        Assert.False(stored.Enabled);
        Assert.Equal(new[] { "Game A" }, stored.FavouriteGames);
        Assert.Equal(new[] { "Game B" }, stored.AvoidGames);
        Assert.Equal(new[] { "channel1" }, stored.PreferredChannels);
        Assert.Equal("manual", stored.ManualChannel);
    }

    [Fact]
    public void Upsert_LoginOnlyLegacyMatch_PreservesPreferences()
    {
        var settings = new BotSettings();
        settings.KickSettings.KickUsers.Add(new KickUserSettings
        {
            Id = "",
            Login = "Alice",
            BearerToken = "old",
            Enabled = true,
            FavouriteGames = new List<string> { "Legacy Game" }
        });

        var replacement = new KickUserSettings
        {
            Id = "42",
            Login = "alice",
            BearerToken = "new",
            Enabled = true
        };

        KickAccountSettingsEditor.Upsert(settings, replacement);

        var stored = Assert.Single(settings.KickSettings.KickUsers);
        Assert.Equal("42", stored.Id);
        Assert.Equal("new", stored.BearerToken);
        Assert.Equal(new[] { "Legacy Game" }, stored.FavouriteGames);
    }
}
