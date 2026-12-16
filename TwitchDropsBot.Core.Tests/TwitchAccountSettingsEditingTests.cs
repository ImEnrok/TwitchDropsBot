using TwitchDropsBot.Core.Platform.Shared.Settings;
using TwitchDropsBot.Core.Platform.Twitch.Settings;

namespace TwitchDropsBot.Core.Tests;

public class TwitchAccountSettingsEditingTests
{
    private static BotSettings CreateSettings(params TwitchUserSettings[] users)
    {
        var settings = new BotSettings();
        settings.TwitchSettings.TwitchUsers.AddRange(users);
        return settings;
    }

    private static TwitchUserSettings User(string id, string login, bool enabled = true, string secret = "secret")
    {
        return new TwitchUserSettings
        {
            Id = id,
            Login = login,
            Enabled = enabled,
            ClientSecret = secret,
            UniqueId = "unique-" + id
        };
    }

    [Fact]
    public void Upsert_NewAccount_AddsUserAndInitializesLists()
    {
        var settings = CreateSettings();
        var user = new TwitchUserSettings
        {
            Id = "1",
            Login = "alice",
            Enabled = true,
            PreferredChannels = null!,
            ManualChannel = null
        };

        TwitchAccountSettingsEditor.Upsert(settings, user);

        var stored = Assert.Single(settings.TwitchSettings.TwitchUsers);
        Assert.Same(user, stored);
        Assert.NotNull(stored.FavouriteGames);
        Assert.NotNull(stored.AvoidGames);
        Assert.NotNull(stored.PreferredChannels);
        Assert.Equal(string.Empty, stored.ManualChannel);
    }

    [Fact]
    public void Upsert_ExistingId_RemovesOldEntryAndAppendsReplacement()
    {
        var settings = CreateSettings(User("1", "alice", true, "old-secret"), User("2", "bob"));
        var replacement = User("1", "alice_new", true, "new-secret");

        TwitchAccountSettingsEditor.Upsert(settings, replacement);

        Assert.Equal(2, settings.TwitchSettings.TwitchUsers.Count);
        Assert.Equal("2", settings.TwitchSettings.TwitchUsers[0].Id);
        Assert.Same(replacement, settings.TwitchSettings.TwitchUsers[1]);
        Assert.Equal("new-secret", settings.TwitchSettings.TwitchUsers[1].ClientSecret);
        Assert.Single(settings.TwitchSettings.TwitchUsers, u => u.Id == "1");
    }

    [Fact]
    public void Upsert_ExistingIdReplacementDefaults_PreservesPreferencesAndEnabled()
    {
        var existing = User("1", "alice", enabled: false, secret: "old-secret");
        existing.UniqueId = "old-unique";
        existing.FavouriteGames = new List<string> { "Game A", "Game B" };
        existing.AvoidGames = new List<string> { "Game C" };
        existing.PreferredChannels = new List<string> { "channel1" };
        existing.ManualChannel = "manual-channel";
        var settings = CreateSettings(existing, User("2", "bob"));

        var replacement = new TwitchUserSettings
        {
            Id = "1",
            Login = "alice_renamed",
            Enabled = true,
            ClientSecret = "new-secret",
            UniqueId = "new-unique",
            FavouriteGames = new List<string>(),
            AvoidGames = new List<string>(),
            PreferredChannels = new List<string>(),
            ManualChannel = ""
        };

        TwitchAccountSettingsEditor.Upsert(settings, replacement);

        Assert.Equal(2, settings.TwitchSettings.TwitchUsers.Count);
        var stored = Assert.Single(settings.TwitchSettings.TwitchUsers, u => u.Id == "1");
        Assert.Same(replacement, stored);
        Assert.Equal("alice_renamed", stored.Login);
        Assert.Equal("new-secret", stored.ClientSecret);
        Assert.Equal("new-unique", stored.UniqueId);
        Assert.False(stored.Enabled);
        Assert.Equal(new[] { "Game A", "Game B" }, stored.FavouriteGames);
        Assert.Equal(new[] { "Game C" }, stored.AvoidGames);
        Assert.Equal(new[] { "channel1" }, stored.PreferredChannels);
        Assert.Equal("manual-channel", stored.ManualChannel);
    }

    [Fact]
    public void Upsert_LoginOnlyLegacyMatch_PreservesPreferencesAndEnabled()
    {
        var legacy = User("", "Alice", enabled: false, secret: "old");
        legacy.FavouriteGames = new List<string> { "Legacy Game" };
        legacy.PreferredChannels = new List<string> { "legacy-channel" };
        legacy.ManualChannel = "legacy-manual";
        var settings = CreateSettings(legacy);

        var replacement = new TwitchUserSettings
        {
            Id = "12345",
            Login = "alice",
            Enabled = true,
            ClientSecret = "new",
            UniqueId = "new-unique"
        };

        TwitchAccountSettingsEditor.Upsert(settings, replacement);

        var stored = Assert.Single(settings.TwitchSettings.TwitchUsers);
        Assert.Same(replacement, stored);
        Assert.Equal("12345", stored.Id);
        Assert.Equal("alice", stored.Login);
        Assert.Equal("new", stored.ClientSecret);
        Assert.False(stored.Enabled);
        Assert.Equal(new[] { "Legacy Game" }, stored.FavouriteGames);
        Assert.Equal(new[] { "legacy-channel" }, stored.PreferredChannels);
        Assert.Equal("legacy-manual", stored.ManualChannel);
    }

    [Fact]
    public void Upsert_ExplicitReplacementPreferences_AreKept()
    {
        var existing = User("1", "alice");
        existing.FavouriteGames = new List<string> { "Old Game" };
        existing.ManualChannel = "old-channel";
        var settings = CreateSettings(existing);

        var replacement = User("1", "alice");
        replacement.FavouriteGames = new List<string> { "New Game" };
        replacement.ManualChannel = "new-channel";

        TwitchAccountSettingsEditor.Upsert(settings, replacement);

        var stored = Assert.Single(settings.TwitchSettings.TwitchUsers);
        Assert.Equal(new[] { "New Game" }, stored.FavouriteGames);
        Assert.Equal("new-channel", stored.ManualChannel);
    }

    [Fact]
    public void Upsert_NullTwitchSettings_CreatesContainers()
    {
        var settings = new BotSettings { TwitchSettings = null! };

        TwitchAccountSettingsEditor.Upsert(settings, User("1", "alice"));

        Assert.NotNull(settings.TwitchSettings);
        Assert.Single(settings.TwitchSettings.TwitchUsers);
    }

    [Fact]
    public void Upsert_EmptyId_FallsBackToLoginMatch()
    {
        var settings = CreateSettings(User("", "alice", true, "old"));

        TwitchAccountSettingsEditor.Upsert(settings, User("", "ALICE", true, "new"));

        var stored = Assert.Single(settings.TwitchSettings.TwitchUsers);
        Assert.Equal("new", stored.ClientSecret);
    }

    [Fact]
    public void Find_MatchesByIdPreferentially()
    {
        var settings = CreateSettings(User("1", "alice"), User("2", "bob"));
        settings.TwitchSettings.TwitchUsers[0].Login = "renamed";

        var found = TwitchAccountSettingsEditor.Find(settings, "1", "alice");

        Assert.NotNull(found);
        Assert.Equal("renamed", found!.Login);
    }

    [Fact]
    public void Find_WhenIdsDiffer_DoesNotFallBackToLogin()
    {
        var settings = CreateSettings(User("1", "alice"));

        Assert.Null(TwitchAccountSettingsEditor.Find(settings, "2", "alice"));
    }

    [Fact]
    public void Find_WhenIdMissing_FallsBackToLoginCaseInsensitive()
    {
        var settings = CreateSettings(User("1", "alice"));

        var found = TwitchAccountSettingsEditor.Find(settings, "", "Alice");

        Assert.NotNull(found);
        Assert.Equal("1", found!.Id);
    }

    [Fact]
    public void Find_EmptyIdentifiers_ReturnsNull()
    {
        var settings = CreateSettings(User("1", "alice"));

        Assert.Null(TwitchAccountSettingsEditor.Find(settings, null, null));
        Assert.Null(TwitchAccountSettingsEditor.Find(settings, "", ""));
        Assert.Null(TwitchAccountSettingsEditor.Find(null, "1", "alice"));
    }

    [Fact]
    public void SetEnabled_ExistingUser_UpdatesFlag()
    {
        var settings = CreateSettings(User("1", "alice", true), User("2", "bob", true));

        var updated = TwitchAccountSettingsEditor.SetEnabled(settings, "1", "alice", false);

        Assert.True(updated);
        Assert.False(settings.TwitchSettings.TwitchUsers[0].Enabled);
        Assert.True(settings.TwitchSettings.TwitchUsers[1].Enabled);
    }

    [Fact]
    public void SetEnabled_MissingUser_ReturnsFalse()
    {
        var settings = CreateSettings(User("1", "alice"));

        Assert.False(TwitchAccountSettingsEditor.SetEnabled(settings, "9", "zed", false));
    }

    [Fact]
    public void Remove_ById_RemovesOnlyMatchingAccount()
    {
        var settings = CreateSettings(User("1", "alice"), User("2", "bob"));

        var removed = TwitchAccountSettingsEditor.Remove(settings, "1", "alice");

        Assert.True(removed);
        var remaining = Assert.Single(settings.TwitchSettings.TwitchUsers);
        Assert.Equal("2", remaining.Id);
    }

    [Fact]
    public void Remove_EmptyIdentifiers_DoesNotRemoveAnything()
    {
        var settings = CreateSettings(User("1", "alice"));

        Assert.False(TwitchAccountSettingsEditor.Remove(settings, null, null));
        Assert.Single(settings.TwitchSettings.TwitchUsers);
    }

    [Fact]
    public void GetDisabled_ReturnsOnlyDisabledAccounts()
    {
        var settings = CreateSettings(User("1", "alice", true), User("2", "bob", false), User("3", "carol", false));

        var disabled = TwitchAccountSettingsEditor.GetDisabled(settings);

        Assert.Equal(2, disabled.Count);
        Assert.Equal(new[] { "2", "3" }, disabled.Select(u => u.Id).ToArray());
    }

    [Fact]
    public void GetDisabled_NullSettings_ReturnsEmpty()
    {
        Assert.Empty(TwitchAccountSettingsEditor.GetDisabled(null));
    }

    [Fact]
    public void ResolveAuthenticatedUser_UsesReportedUserWhenPresent()
    {
        var reported = User("1", "alice");
        var before = new[] { User("1", "alice", true, "old") };
        var after = new[] { User("1", "alice", true, "new") };

        var resolved = TwitchAccountSettingsEditor.ResolveAuthenticatedUser(reported, before, after);

        Assert.Same(reported, resolved);
    }

    [Fact]
    public void ResolveAuthenticatedUser_NullReported_FindsNewAccount()
    {
        var before = new[] { User("1", "alice", true, "same") };
        var bob = User("2", "bob", true, "bob-secret");
        var after = new[] { User("1", "alice", true, "same"), bob };

        var resolved = TwitchAccountSettingsEditor.ResolveAuthenticatedUser(null, before, after);

        Assert.Same(bob, resolved);
    }

    [Fact]
    public void ResolveAuthenticatedUser_NullReported_FindsReplacedSecretForSameId()
    {
        var before = new[] { User("1", "alice", true, "old"), User("2", "bob", true, "bob") };
        var after = new[] { User("1", "alice", true, "new"), User("2", "bob", true, "bob") };

        var resolved = TwitchAccountSettingsEditor.ResolveAuthenticatedUser(null, before, after);

        Assert.NotNull(resolved);
        Assert.Equal("1", resolved!.Id);
        Assert.Equal("new", resolved.ClientSecret);
    }

    [Fact]
    public void ResolveAuthenticatedUser_NullReported_AmbiguousChanges_ReturnsNullInsteadOfGuessing()
    {
        var before = new[] { User("1", "alice", true, "a") };
        var after = new[] { User("1", "alice", true, "b"), User("2", "bob", true, "c") };

        var resolved = TwitchAccountSettingsEditor.ResolveAuthenticatedUser(null, before, after);

        Assert.Null(resolved);
    }

    [Fact]
    public void ResolveAuthenticatedUser_NullReported_NoChanges_ReturnsNull()
    {
        var before = new[] { User("1", "alice", true, "same") };
        var after = new[] { User("1", "alice", true, "same") };

        var resolved = TwitchAccountSettingsEditor.ResolveAuthenticatedUser(null, before, after);

        Assert.Null(resolved);
    }
}
