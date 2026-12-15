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
