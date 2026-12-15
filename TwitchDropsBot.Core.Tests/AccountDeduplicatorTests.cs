using TwitchDropsBot.Core.Platform.Shared.Settings;
using TwitchDropsBot.Core.Platform.Twitch.Settings;

namespace TwitchDropsBot.Core.Tests;

public class AccountDeduplicatorTests
{
    private sealed record Account(string Login, string Id);

    private static BaseUserSettings ToSettings(Account account) => new() { Login = account.Login, Id = account.Id };

    [Fact]
    public void SelectUnique_SkipsDuplicateIdWithinPlatform()
    {
        var accounts = new[]
        {
            new Account("alice", "1"),
            new Account("alice-alt", "1"),
            new Account("bob", "2")
        };
        var skipped = new List<string>();

        var unique = AccountDeduplicator.SelectUnique(accounts, "twitch", ToSettings, skipped.Add);

        Assert.Equal(new[] { "alice", "bob" }, unique.Select(a => a.Login));
        Assert.Single(skipped);
        Assert.Contains("alice-alt", skipped[0]);
    }

    [Fact]
    public void SelectUnique_SkipsDuplicateLoginCaseInsensitive()
    {
        var accounts = new[]
        {
            new Account("Alice", "1"),
            new Account("alice", "2")
        };
        var skipped = new List<string>();

        var unique = AccountDeduplicator.SelectUnique(accounts, "twitch", ToSettings, skipped.Add);

        Assert.Equal(new[] { "Alice" }, unique.Select(a => a.Login));
        Assert.Single(skipped);
    }

    [Fact]
    public void SelectUnique_AllowsSameIdAndLoginOnDifferentPlatforms()
    {
        var twitch = new[] { new Account("shared", "1") };
        var kick = new[] { new Account("shared", "1") };

        var uniqueTwitch = AccountDeduplicator.SelectUnique(twitch, "twitch", ToSettings);
        var uniqueKick = AccountDeduplicator.SelectUnique(kick, "kick", ToSettings);

        Assert.Single(uniqueTwitch);
        Assert.Single(uniqueKick);
    }

    [Fact]
    public void SelectUnique_DoesNotRegisterIdentifiersOfSkippedDuplicates()
    {
        var accounts = new[]
        {
            new Account("alice", "1"),
            new Account("bob", "1"), // duplicate by id, login "bob" is not registered
            new Account("bob", "2")  // valid because skipped duplicate did not claim login "bob"
        };
        var skipped = new List<string>();

        var unique = AccountDeduplicator.SelectUnique(accounts, "twitch", ToSettings, skipped.Add);

        Assert.Equal(new[] { "alice", "bob" }, unique.Select(a => a.Login));
        Assert.Single(skipped);
    }

    [Fact]
    public void SelectUnique_IgnoresBlankIdentifiers()
    {
        var accounts = new[]
        {
            new Account("", ""),
            new Account("", "")
        };

        var unique = AccountDeduplicator.SelectUnique(accounts, "twitch", ToSettings);

        Assert.Equal(2, unique.Count);
    }

    [Fact]
    public void FindDuplicates_ReportsDuplicatesPerPlatform()
    {
        var identities = new[]
        {
            new AccountIdentity("twitch", "alice", "1", true),
            new AccountIdentity("twitch", "alice2", "1", true),
            new AccountIdentity("kick", "alice", "1", true),
            new AccountIdentity("twitch", "ALICE", "2", false)
        };

        var duplicates = AccountDeduplicator.FindDuplicates(identities);

        Assert.Equal(2, duplicates.Count);
        Assert.Contains(duplicates, d => d.Contains("alice2"));
        Assert.Contains(duplicates, d => d.Contains("ALICE", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(duplicates, d => d.Contains("kick"));
    }

    [Fact]
    public void Flatten_ReturnsTwitchThenKickAccounts()
    {
        var settings = new BotSettings();
        settings.TwitchSettings.TwitchUsers.Add(new TwitchUserSettings { Login = "t1", Id = "1", Enabled = true });
        settings.KickSettings.KickUsers.Add(new TwitchDropsBot.Core.Platform.Kick.Settings.KickUserSettings
        {
            Login = "k1",
            Id = "2",
            Enabled = false,
            BearerToken = "not-a-real-token"
        });

        var accounts = AccountDeduplicator.Flatten(settings);

        Assert.Equal(2, accounts.Count);
        Assert.Equal("twitch", accounts[0].Platform);
        Assert.True(accounts[0].Enabled);
        Assert.Equal("kick", accounts[1].Platform);
        Assert.False(accounts[1].Enabled);
    }
}
