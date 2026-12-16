using System.Text.Json;
using TwitchDropsBot.Core.Platform.Kick.Settings;
using TwitchDropsBot.Core.Platform.Shared.Settings;
using TwitchDropsBot.Core.Platform.Twitch.Settings;

namespace TwitchDropsBot.Core.Tests;

public class ProfileBackupServiceTests
{
    private const string SecretClientSecret = "SECRET-CLIENT-SECRET-9f1b";
    private const string SecretUniqueId = "SECRET-UNIQUE-ID-4c7d";
    private const string SecretWebhook = "https://discord.test/api/webhooks/SECRET-WEBHOOK-77aa";
    private const string SecretTelegramToken = "SECRET-TELEGRAM-TOKEN-123:xyz";
    private const string SecretTelegramChatId = "SECRET-TELEGRAM-CHAT-998877";
    private const string SecretGenericWebhook = "https://generic.test/hook/SECRET-GENERIC-55ee";
    private const string SecretBearer = "SECRET-KICK-BEARER-88ff";

    private static BotSettings CreateRichSettings()
    {
        var settings = new BotSettings
        {
            FavouriteGames = new List<string> { "Game A", "Game B" },
            AvoidGames = new List<string> { "Avoid A" },
            LaunchOnStartup = true,
            LogLevel = 2,
            ShowDebugLogs = true,
            WebhookURL = SecretWebhook,
            WaitingSeconds = 123,
            AttemptToWatch = 7,
            WatchBrowserHeadless = false,
            MinimizeInTray = true,
            CondensedNotifications = true,
            Theme = "Dark",
            Language = "ru",
            ScheduleEnabled = true,
            ScheduleStart = "08:00",
            ScheduleEnd = "22:30",
            NotifyOnClaim = false,
            NotifyOnNewCampaign = false,
            NotifyOnError = false,
            NotifyOnAuth = false,
            TelegramBotToken = SecretTelegramToken,
            TelegramChatId = SecretTelegramChatId,
            GenericWebhookUrl = SecretGenericWebhook,
            CloseToTray = true,
            CheckForUpdatesOnStartup = true,
            HotkeysEnabled = true,
            GameAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["gta"] = "Grand Theft Auto",
                ["cod"] = "Call of Duty"
            },
            TwitchSettings = new TwitchSettings
            {
                AvoidCampaign = new List<string> { "Bad Campaign" },
                OnlyFavouriteGames = true,
                MinimizeInTray = false,
                ForceTryWithTags = true,
                OnlyConnectedAccounts = true,
                TwitchUsers = new List<TwitchUserSettings>
                {
                    new()
                    {
                        Login = "alice",
                        Id = "1001",
                        Enabled = true,
                        ClientSecret = SecretClientSecret,
                        UniqueId = SecretUniqueId,
                        FavouriteGames = new List<string> { "Fav 1", "Fav 2" },
                        AvoidGames = new List<string> { "Avoid User Game" },
                        PreferredChannels = new List<string> { "chan1", "chan2" },
                        ManualChannel = "manual-channel"
                    }
                }
            },
            KickSettings = new KickSettings
            {
                KickUsers = new List<KickUserSettings>
                {
                    new()
                    {
                        Login = "kickuser",
                        Id = "2002",
                        Enabled = true,
                        BearerToken = SecretBearer,
                        FavouriteGames = new List<string> { "Kick Fav" },
                        AvoidGames = new List<string> { "Kick Avoid" },
                        PreferredChannels = new List<string> { "kchan1" },
                        ManualChannel = "kick-manual"
                    }
                }
            }
        };

        return settings;
    }

    [Fact]
    public void ExportProfile_OmitsAllSecretsAndSecretPropertyNames()
    {
        var json = ProfileBackupService.ExportProfile(CreateRichSettings());

        Assert.False(string.IsNullOrWhiteSpace(json));
        foreach (var secret in new[]
                 {
                     SecretClientSecret, SecretUniqueId, SecretWebhook, SecretTelegramToken,
                     SecretTelegramChatId, SecretGenericWebhook, SecretBearer
                 })
        {
            Assert.DoesNotContain(secret, json, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("clientsecret", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("uniqueid", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("webhook", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("telegram", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("bearer", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ExportProfile_IncludesSchemaVersion()
    {
        var json = ProfileBackupService.ExportProfile(new BotSettings());

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var versionProperty = root.EnumerateObject()
            .FirstOrDefault(property => string.Equals(property.Name, "schemaVersion", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(JsonValueKind.Number, versionProperty.Value.ValueKind);
        Assert.Equal(ProfileBackupService.ProfileSchemaVersion, versionProperty.Value.GetInt32());
    }

    [Fact]
    public void ExportProfile_NullSettings_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => ProfileBackupService.ExportProfile(null!));
    }

    [Fact]
    public void ImportProfile_RoundTrip_OverwritesNonSecretsAndPreservesExistingSecrets()
    {
        var source = CreateRichSettings();
        var json = ProfileBackupService.ExportProfile(source);

        var target = new BotSettings
        {
            FavouriteGames = new List<string> { "Old Game" },
            AvoidGames = new List<string> { "Old Avoid" },
            LaunchOnStartup = false,
            LogLevel = 0,
            WebhookURL = "target-discord-webhook",
            WaitingSeconds = 300,
            AttemptToWatch = 5,
            WatchBrowserHeadless = true,
            MinimizeInTray = false,
            CondensedNotifications = false,
            Theme = "Light",
            Language = "en",
            ScheduleEnabled = false,
            ScheduleStart = "00:00",
            ScheduleEnd = "23:59",
            NotifyOnClaim = true,
            NotifyOnNewCampaign = true,
            NotifyOnError = true,
            NotifyOnAuth = true,
            TelegramBotToken = "target-telegram-token",
            TelegramChatId = "target-telegram-chat",
            GenericWebhookUrl = "target-generic-webhook",
            CloseToTray = false,
            CheckForUpdatesOnStartup = false,
            GameAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["old"] = "Old Alias" },
            TwitchSettings = new TwitchSettings
            {
                AvoidCampaign = new List<string> { "Old Campaign" },
                OnlyFavouriteGames = false,
                MinimizeInTray = true,
                ForceTryWithTags = false,
                OnlyConnectedAccounts = false,
                TwitchUsers = new List<TwitchUserSettings>
                {
                    new()
                    {
                        Login = "alice-old",
                        Id = "1001",
                        Enabled = false,
                        ClientSecret = "target-client-secret",
                        UniqueId = "target-unique-id",
                        FavouriteGames = new List<string> { "Old Fav" },
                        PreferredChannels = new List<string> { "old-chan" }
                    }
                }
            },
            KickSettings = new KickSettings
            {
                KickUsers = new List<KickUserSettings>
                {
                    new()
                    {
                        Login = "kickuser",
                        Id = "2002",
                        Enabled = false,
                        BearerToken = "target-bearer-token",
                        PreferredChannels = new List<string> { "old-kchan" }
                    }
                }
            }
        };

        var merged = ProfileBackupService.ImportProfile(target, json);

        // Global secrets are always kept from the current settings.
        Assert.Equal("target-discord-webhook", merged.WebhookURL);
        Assert.Equal("target-telegram-token", merged.TelegramBotToken);
        Assert.Equal("target-telegram-chat", merged.TelegramChatId);
        Assert.Equal("target-generic-webhook", merged.GenericWebhookUrl);

        // Non-secret globals are overwritten from the profile.
        Assert.Equal(new[] { "Game A", "Game B" }, merged.FavouriteGames);
        Assert.Equal(new[] { "Avoid A" }, merged.AvoidGames);
        Assert.True(merged.LaunchOnStartup);
        Assert.Equal(2, merged.LogLevel);
        Assert.True(merged.ShowDebugLogs);
        Assert.Equal(123, merged.WaitingSeconds);
        Assert.Equal(7, merged.AttemptToWatch);
        Assert.False(merged.WatchBrowserHeadless);
        Assert.True(merged.MinimizeInTray);
        Assert.True(merged.CondensedNotifications);
        Assert.Equal("Dark", merged.Theme);
        Assert.Equal("ru", merged.Language);
        Assert.True(merged.ScheduleEnabled);
        Assert.Equal("08:00", merged.ScheduleStart);
        Assert.Equal("22:30", merged.ScheduleEnd);
        Assert.False(merged.NotifyOnClaim);
        Assert.False(merged.NotifyOnNewCampaign);
        Assert.False(merged.NotifyOnError);
        Assert.False(merged.NotifyOnAuth);
        Assert.True(merged.CloseToTray);
        Assert.True(merged.CheckForUpdatesOnStartup);
        Assert.True(merged.HotkeysEnabled);
        Assert.Equal("Grand Theft Auto", merged.GameAliases["gta"]);
        Assert.Equal("Call of Duty", merged.GameAliases["COD"]);
        Assert.False(merged.GameAliases.ContainsKey("old"));

        // Twitch settings and matched account keep secrets, profile wins for preferences.
        Assert.True(merged.TwitchSettings.OnlyFavouriteGames);
        Assert.True(merged.TwitchSettings.OnlyConnectedAccounts);
        Assert.True(merged.TwitchSettings.ForceTryWithTags);
        Assert.False(merged.TwitchSettings.MinimizeInTray);
        Assert.Equal(new[] { "Bad Campaign" }, merged.TwitchSettings.AvoidCampaign);
        var twitchUser = Assert.Single(merged.TwitchSettings.TwitchUsers);
        Assert.Equal("1001", twitchUser.Id);
        Assert.Equal("alice", twitchUser.Login);
        Assert.True(twitchUser.Enabled);
        Assert.Equal("target-client-secret", twitchUser.ClientSecret);
        Assert.Equal("target-unique-id", twitchUser.UniqueId);
        Assert.Equal(new[] { "Fav 1", "Fav 2" }, twitchUser.FavouriteGames);
        Assert.Equal(new[] { "Avoid User Game" }, twitchUser.AvoidGames);
        Assert.Equal(new[] { "chan1", "chan2" }, twitchUser.PreferredChannels);
        Assert.Equal("manual-channel", twitchUser.ManualChannel);

        // Kick matched account keeps the bearer token.
        var kickUser = Assert.Single(merged.KickSettings.KickUsers);
        Assert.Equal("kickuser", kickUser.Login);
        Assert.True(kickUser.Enabled);
        Assert.Equal("target-bearer-token", kickUser.BearerToken);
        Assert.Equal(new[] { "Kick Fav" }, kickUser.FavouriteGames);
        Assert.Equal(new[] { "kchan1" }, kickUser.PreferredChannels);
        Assert.Equal("kick-manual", kickUser.ManualChannel);
    }

    [Fact]
    public void ImportProfile_NewAccounts_AreAddedDisabledWithoutSecrets_AndUnmatchedExistingStay()
    {
        var source = CreateRichSettings();
        source.TwitchSettings.TwitchUsers.Add(new TwitchUserSettings
        {
            Login = "newbie",
            Id = "1002",
            Enabled = true,
            ClientSecret = "source-newbie-secret",
            UniqueId = "source-newbie-unique",
            PreferredChannels = new List<string> { "newbie-chan" }
        });
        source.KickSettings.KickUsers.Add(new KickUserSettings
        {
            Login = "newkick",
            Id = "2003",
            Enabled = true,
            BearerToken = "source-newkick-bearer"
        });
        var json = ProfileBackupService.ExportProfile(source);

        var current = new BotSettings
        {
            TwitchSettings = new TwitchSettings
            {
                TwitchUsers = new List<TwitchUserSettings>
                {
                    new()
                    {
                        Login = "alice",
                        Id = "1001",
                        Enabled = false,
                        ClientSecret = "keep-alice-secret",
                        UniqueId = "keep-alice-unique"
                    },
                    new()
                    {
                        Login = "localonly",
                        Id = "1003",
                        Enabled = true,
                        ClientSecret = "keep-local-secret",
                        UniqueId = "keep-local-unique"
                    }
                }
            },
            KickSettings = new KickSettings
            {
                KickUsers = new List<KickUserSettings>
                {
                    new()
                    {
                        Login = "localkick",
                        Id = "2004",
                        Enabled = true,
                        BearerToken = "keep-local-bearer"
                    }
                }
            }
        };

        var merged = ProfileBackupService.ImportProfile(current, json);

        var users = merged.TwitchSettings.TwitchUsers;
        Assert.Equal(3, users.Count);

        var alice = Assert.Single(users, user => user.Id == "1001");
        Assert.Equal("keep-alice-secret", alice.ClientSecret);
        Assert.Equal("keep-alice-unique", alice.UniqueId);
        Assert.True(alice.Enabled);

        var newbie = Assert.Single(users, user => user.Id == "1002");
        Assert.Equal("newbie", newbie.Login);
        Assert.False(newbie.Enabled);
        Assert.True(string.IsNullOrEmpty(newbie.ClientSecret));
        Assert.True(string.IsNullOrEmpty(newbie.UniqueId));
        Assert.Equal(new[] { "newbie-chan" }, newbie.PreferredChannels);

        var localOnly = Assert.Single(users, user => user.Id == "1003");
        Assert.Equal("keep-local-secret", localOnly.ClientSecret);
        Assert.Equal("keep-local-unique", localOnly.UniqueId);
        Assert.True(localOnly.Enabled);

        var kickUsers = merged.KickSettings.KickUsers;
        Assert.Equal(3, kickUsers.Count);
        var newKick = Assert.Single(kickUsers, user => user.Id == "2003");
        Assert.False(newKick.Enabled);
        Assert.True(string.IsNullOrEmpty(newKick.BearerToken));
        var profileKick = Assert.Single(kickUsers, user => user.Id == "2002");
        Assert.False(profileKick.Enabled);
        Assert.True(string.IsNullOrEmpty(profileKick.BearerToken));
        var localKick = Assert.Single(kickUsers, user => user.Id == "2004");
        Assert.Equal("keep-local-bearer", localKick.BearerToken);
        Assert.True(localKick.Enabled);
    }

    [Fact]
    public void ImportProfile_MatchesByLoginWhenProfileIdIsEmpty()
    {
        var source = new BotSettings
        {
            TwitchSettings = new TwitchSettings
            {
                TwitchUsers = new List<TwitchUserSettings>
                {
                    new()
                    {
                        Login = "Bob",
                        Id = "",
                        Enabled = true,
                        PreferredChannels = new List<string> { "profile-chan" }
                    }
                }
            },
            KickSettings = new KickSettings
            {
                KickUsers = new List<KickUserSettings>
                {
                    new()
                    {
                        Login = "kickbob",
                        Id = "",
                        Enabled = true
                    }
                }
            }
        };
        var json = ProfileBackupService.ExportProfile(source);

        var current = new BotSettings
        {
            TwitchSettings = new TwitchSettings
            {
                TwitchUsers = new List<TwitchUserSettings>
                {
                    new()
                    {
                        Login = "bob",
                        Id = "555",
                        Enabled = false,
                        ClientSecret = "bob-secret",
                        UniqueId = "bob-unique"
                    }
                }
            },
            KickSettings = new KickSettings
            {
                KickUsers = new List<KickUserSettings>
                {
                    new()
                    {
                        Login = "KICKBOB",
                        Id = "777",
                        Enabled = false,
                        BearerToken = "kick-bob-bearer"
                    }
                }
            }
        };

        var merged = ProfileBackupService.ImportProfile(current, json);

        var twitchUser = Assert.Single(merged.TwitchSettings.TwitchUsers);
        Assert.Equal("bob-secret", twitchUser.ClientSecret);
        Assert.Equal("bob-unique", twitchUser.UniqueId);
        Assert.Equal("555", twitchUser.Id);
        Assert.True(twitchUser.Enabled);
        Assert.Equal(new[] { "profile-chan" }, twitchUser.PreferredChannels);

        var kickUser = Assert.Single(merged.KickSettings.KickUsers);
        Assert.Equal("kick-bob-bearer", kickUser.BearerToken);
        Assert.Equal("777", kickUser.Id);
        Assert.True(kickUser.Enabled);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not json at all")]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{\"schemaVersion\":0}")]
    [InlineData("{\"schemaVersion\":99}")]
    [InlineData("{\"schemaVersion\":\"one\"}")]
    [InlineData("{\"schemaVersion\":1,\"favouriteGames\":\"not-an-array\"}")]
    public void ImportProfile_MalformedOrUnsupportedJson_ThrowsDescriptiveError(string json)
    {
        var error = Assert.Throws<InvalidDataException>(() => ProfileBackupService.ImportProfile(new BotSettings(), json));

        Assert.False(string.IsNullOrWhiteSpace(error.Message));
    }

    [Theory]
    [InlineData("\"waitingSeconds\":29")]
    [InlineData("\"waitingSeconds\":3601")]
    [InlineData("\"waitingSeconds\":-5")]
    [InlineData("\"attemptToWatch\":0")]
    [InlineData("\"attemptToWatch\":21")]
    [InlineData("\"logLevel\":-1")]
    [InlineData("\"logLevel\":3")]
    [InlineData("\"scheduleStart\":\"25:00\"")]
    [InlineData("\"scheduleStart\":\"noon\"")]
    [InlineData("\"scheduleEnd\":\"23:60\"")]
    [InlineData("\"scheduleEnd\":\"24:00\"")]
    [InlineData("\"scheduleEnabled\":true,\"scheduleStart\":\"\"")]
    [InlineData("\"scheduleEnabled\":true,\"scheduleEnd\":\"  \"")]
    public void ImportProfile_OutOfRangeOrInvalidSchedule_ThrowsDescriptiveError(string fragment)
    {
        var json = "{\"schemaVersion\":1,\"twitchSettings\":{\"twitchUsers\":[]}," + fragment + "}";

        var error = Assert.Throws<InvalidDataException>(() => ProfileBackupService.ImportProfile(new BotSettings(), json));

        Assert.False(string.IsNullOrWhiteSpace(error.Message));
    }

    [Theory]
    [InlineData(30, 1, 0, "00:00", "23:59")]
    [InlineData(3600, 20, 2, "08:00", "22:30")]
    public void ImportProfile_BoundaryValues_AreAccepted(
        double waitingSeconds,
        int attemptToWatch,
        int logLevel,
        string scheduleStart,
        string scheduleEnd)
    {
        var json = "{\"schemaVersion\":1," +
                   $"\"waitingSeconds\":{waitingSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture)}," +
                   $"\"attemptToWatch\":{attemptToWatch},\"logLevel\":{logLevel}," +
                   $"\"scheduleStart\":\"{scheduleStart}\",\"scheduleEnd\":\"{scheduleEnd}\"}}";

        var merged = ProfileBackupService.ImportProfile(new BotSettings(), json);

        Assert.Equal(waitingSeconds, merged.WaitingSeconds);
        Assert.Equal(attemptToWatch, merged.AttemptToWatch);
        Assert.Equal(logLevel, merged.LogLevel);
        Assert.Equal(scheduleStart, merged.ScheduleStart);
        Assert.Equal(scheduleEnd, merged.ScheduleEnd);
    }

    [Fact]
    public void ImportProfile_NullCurrent_Throws()
    {
        var json = ProfileBackupService.ExportProfile(new BotSettings());

        Assert.Throws<ArgumentNullException>(() => ProfileBackupService.ImportProfile(null!, json));
    }

    [Fact]
    public void ExportFullBackup_RoundTripsAllSettingsIncludingSecrets()
    {
        var source = CreateRichSettings();

        var json = ProfileBackupService.ExportFullBackup(source);

        Assert.Contains(SecretClientSecret, json, StringComparison.Ordinal);
        Assert.Contains(SecretUniqueId, json, StringComparison.Ordinal);
        Assert.Contains(SecretWebhook, json, StringComparison.Ordinal);
        Assert.Contains(SecretTelegramToken, json, StringComparison.Ordinal);
        Assert.Contains(SecretTelegramChatId, json, StringComparison.Ordinal);
        Assert.Contains(SecretGenericWebhook, json, StringComparison.Ordinal);
        Assert.Contains(SecretBearer, json, StringComparison.Ordinal);

        var restored = ProfileBackupService.ImportFullBackup(json);

        Assert.Equal(SecretWebhook, restored.WebhookURL);
        Assert.Equal(SecretTelegramToken, restored.TelegramBotToken);
        Assert.Equal(SecretTelegramChatId, restored.TelegramChatId);
        Assert.Equal(SecretGenericWebhook, restored.GenericWebhookUrl);
        Assert.Equal(source.FavouriteGames, restored.FavouriteGames);
        Assert.Equal(source.AvoidGames, restored.AvoidGames);
        Assert.Equal(source.LaunchOnStartup, restored.LaunchOnStartup);
        Assert.Equal(source.LogLevel, restored.LogLevel);
        Assert.Equal(source.ShowDebugLogs, restored.ShowDebugLogs);
        Assert.Equal(source.WaitingSeconds, restored.WaitingSeconds);
        Assert.Equal(source.AttemptToWatch, restored.AttemptToWatch);
        Assert.Equal(source.WatchBrowserHeadless, restored.WatchBrowserHeadless);
        Assert.Equal(source.MinimizeInTray, restored.MinimizeInTray);
        Assert.Equal(source.CondensedNotifications, restored.CondensedNotifications);
        Assert.Equal(source.Theme, restored.Theme);
        Assert.Equal(source.Language, restored.Language);
        Assert.Equal(source.ScheduleEnabled, restored.ScheduleEnabled);
        Assert.Equal(source.ScheduleStart, restored.ScheduleStart);
        Assert.Equal(source.ScheduleEnd, restored.ScheduleEnd);
        Assert.Equal(source.NotifyOnClaim, restored.NotifyOnClaim);
        Assert.Equal(source.NotifyOnNewCampaign, restored.NotifyOnNewCampaign);
        Assert.Equal(source.NotifyOnError, restored.NotifyOnError);
        Assert.Equal(source.NotifyOnAuth, restored.NotifyOnAuth);
        Assert.Equal(source.CloseToTray, restored.CloseToTray);
        Assert.Equal(source.CheckForUpdatesOnStartup, restored.CheckForUpdatesOnStartup);
        Assert.Equal(source.HotkeysEnabled, restored.HotkeysEnabled);
        Assert.Equal("Grand Theft Auto", restored.GameAliases["gta"]);
        Assert.Equal("Call of Duty", restored.GameAliases["COD"]);

        Assert.Equal(source.TwitchSettings.OnlyFavouriteGames, restored.TwitchSettings.OnlyFavouriteGames);
        Assert.Equal(source.TwitchSettings.OnlyConnectedAccounts, restored.TwitchSettings.OnlyConnectedAccounts);
        Assert.Equal(source.TwitchSettings.ForceTryWithTags, restored.TwitchSettings.ForceTryWithTags);
        Assert.Equal(source.TwitchSettings.AvoidCampaign, restored.TwitchSettings.AvoidCampaign);
        var restoredTwitchUser = Assert.Single(restored.TwitchSettings.TwitchUsers);
        Assert.Equal(SecretClientSecret, restoredTwitchUser.ClientSecret);
        Assert.Equal(SecretUniqueId, restoredTwitchUser.UniqueId);
        Assert.Equal("alice", restoredTwitchUser.Login);
        Assert.Equal("manual-channel", restoredTwitchUser.ManualChannel);

        var restoredKickUser = Assert.Single(restored.KickSettings.KickUsers);
        Assert.Equal(SecretBearer, restoredKickUser.BearerToken);
        Assert.Equal("kick-manual", restoredKickUser.ManualChannel);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not json")]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("[]")]
    public void ImportFullBackup_MalformedJson_ThrowsDescriptiveError(string json)
    {
        var error = Assert.Throws<InvalidDataException>(() => ProfileBackupService.ImportFullBackup(json));

        Assert.False(string.IsNullOrWhiteSpace(error.Message));
    }

    [Fact]
    public void ExportFullBackup_NullSettings_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => ProfileBackupService.ExportFullBackup(null!));
    }
}
