using TwitchDropsBot.Core.Platform.Shared.Settings;
using TwitchDropsBot.Core.Platform.Twitch.Settings;

namespace TwitchDropsBot.Core.Tests;

public class SettingsEditingTests
{
    private static SettingsDraft ValidDraft() => SettingsDraft.FromSettings(new BotSettings());

    [Fact]
    public void Validate_DefaultDraft_ReturnsNoErrors()
    {
        Assert.Empty(SettingsDraftValidator.Validate(ValidDraft()));
    }

    [Fact]
    public void Validate_NullDraft_ReturnsError()
    {
        Assert.NotEmpty(SettingsDraftValidator.Validate(null));
    }

    [Theory]
    [InlineData(30, true)]
    [InlineData(300, true)]
    [InlineData(3600, true)]
    [InlineData(29.9, false)]
    [InlineData(3600.1, false)]
    [InlineData(double.NaN, false)]
    [InlineData(double.PositiveInfinity, false)]
    public void Validate_WaitingSecondsRange(double value, bool valid)
    {
        var draft = ValidDraft();
        draft.WaitingSeconds = value;

        var errors = SettingsDraftValidator.Validate(draft);

        Assert.Equal(valid, errors.Count == 0);
        if (!valid)
        {
            Assert.Contains(errors, e => e.Field == SettingsFields.WaitingSeconds);
        }
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(5, true)]
    [InlineData(20, true)]
    [InlineData(0, false)]
    [InlineData(21, false)]
    public void Validate_AttemptToWatchRange(int value, bool valid)
    {
        var draft = ValidDraft();
        draft.AttemptToWatch = value;

        var errors = SettingsDraftValidator.Validate(draft);

        Assert.Equal(valid, errors.Count == 0);
        if (!valid)
        {
            Assert.Contains(errors, e => e.Field == SettingsFields.AttemptToWatch);
        }
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(-1, false)]
    [InlineData(3, false)]
    public void Validate_LogLevelRange(int value, bool valid)
    {
        var draft = ValidDraft();
        draft.LogLevel = value;

        var errors = SettingsDraftValidator.Validate(draft);

        Assert.Equal(valid, errors.Count == 0);
        if (!valid)
        {
            Assert.Contains(errors, e => e.Field == SettingsFields.LogLevel);
        }
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("   ", true)]
    [InlineData("https://discord.com/api/webhooks/123/abc", true)]
    [InlineData("http://localhost:8080/hook", true)]
    [InlineData("not a url", false)]
    [InlineData("ftp://example.com/hook", false)]
    [InlineData("http://", false)]
    [InlineData("https://example.com", true)]
    public void Validate_WebhookUrl(string? value, bool valid)
    {
        var draft = ValidDraft();
        draft.WebhookURL = value;

        var errors = SettingsDraftValidator.Validate(draft);

        Assert.Equal(valid, errors.Count == 0);
        if (!valid)
        {
            Assert.Contains(errors, e => e.Field == SettingsFields.WebhookURL);
        }
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("https://example.com/hook", true)]
    [InlineData("ftp://example.com/hook", false)]
    [InlineData("bad url", false)]
    public void Validate_GenericWebhookUrl(string? value, bool valid)
    {
        var draft = ValidDraft();
        draft.GenericWebhookUrl = value;

        var errors = SettingsDraftValidator.Validate(draft);

        Assert.Equal(valid, errors.Count == 0);
        if (!valid)
        {
            Assert.Contains(errors, e => e.Field == SettingsFields.GenericWebhookUrl);
        }
    }

    [Theory]
    [InlineData("00:00", true, "00:00")]
    [InlineData("23:59", true, "23:59")]
    [InlineData("7:05", true, "07:05")]
    [InlineData("07:05", true, "07:05")]
    [InlineData(" 08:30 ", true, "08:30")]
    [InlineData("24:00", false, null)]
    [InlineData("12:60", false, null)]
    [InlineData("12:5", false, null)]
    [InlineData("12:000", false, null)]
    [InlineData("ab:cd", false, null)]
    [InlineData("12:00:00", false, null)]
    [InlineData("", false, null)]
    public void TryNormalizeScheduleTime(string input, bool expectedValid, string? expectedNormalized)
    {
        var valid = SettingsDraftValidator.TryNormalizeScheduleTime(input, out var normalized);

        Assert.Equal(expectedValid, valid);
        if (expectedValid)
        {
            Assert.Equal(expectedNormalized, normalized);
        }
    }

    [Fact]
    public void Validate_InvalidScheduleTimes_ReportErrors()
    {
        var draft = ValidDraft();
        draft.ScheduleEnabled = true;
        draft.ScheduleStart = "25:00";
        draft.ScheduleEnd = "noon";

        var errors = SettingsDraftValidator.Validate(draft);

        Assert.Contains(errors, e => e.Field == SettingsFields.ScheduleStart);
        Assert.Contains(errors, e => e.Field == SettingsFields.ScheduleEnd);
    }

    [Fact]
    public void Validate_BlankScheduleTimes_DisabledIsAllowed_EnabledIsError()
    {
        var draft = ValidDraft();
        draft.ScheduleEnabled = false;
        draft.ScheduleStart = "";
        draft.ScheduleEnd = "  ";
        Assert.Empty(SettingsDraftValidator.Validate(draft));

        draft.ScheduleEnabled = true;
        var errors = SettingsDraftValidator.Validate(draft);
        Assert.Contains(errors, e => e.Field == SettingsFields.ScheduleStart);
        Assert.Contains(errors, e => e.Field == SettingsFields.ScheduleEnd);
    }

    [Theory]
    [InlineData("a,b\r\nc; a  d", new[] { "a", "b", "c", "d" })]
    [InlineData("  chan1 , CHAN2\nchan1 ", new[] { "chan1", "CHAN2" })]
    [InlineData("", new string[0])]
    [InlineData("   \r\n , ", new string[0])]
    public void ParseChannelList_SplitsTrimsAndDeduplicates(string input, string[] expected)
    {
        Assert.Equal(expected, SettingsDraftMapper.ParseChannelList(input));
    }

    [Theory]
    [InlineData("dark", "Dark")]
    [InlineData("LIGHT", "Light")]
    [InlineData("System", "System")]
    [InlineData("unknown", "System")]
    [InlineData(null, "System")]
    public void NormalizeTheme(string? input, string expected)
    {
        Assert.Equal(expected, SettingsDraftMapper.NormalizeTheme(input));
    }

    [Theory]
    [InlineData("ru", "ru")]
    [InlineData("RU", "ru")]
    [InlineData("en", "en")]
    [InlineData("EN", "en")]
    [InlineData("de", "en")]
    [InlineData(null, "en")]
    [InlineData("system", "system")]
    [InlineData("System", "system")]
    [InlineData("auto", "system")]
    public void NormalizeLanguage(string? input, string expected)
    {
        Assert.Equal(expected, SettingsDraftMapper.NormalizeLanguage(input));
    }

    [Fact]
    public void Apply_TrimsUrlsAndValues_NormalizesThemeLanguageTimesAndLists()
    {
        var draft = ValidDraft();
        draft.WebhookURL = "  https://discord.com/api/webhooks/1/token  ";
        draft.TelegramBotToken = "  token  ";
        draft.TelegramChatId = "  12345  ";
        draft.GenericWebhookUrl = "  https://example.com/hook  ";
        draft.Theme = "dark";
        draft.Language = "RU";
        draft.ScheduleStart = "7:05";
        draft.ScheduleEnd = " 23:00 ";
        draft.AvoidGames = new List<string> { " Game A ", "game a", "", " Game B " };
        var settings = new BotSettings();

        SettingsDraftMapper.Apply(draft, settings);

        Assert.Equal("https://discord.com/api/webhooks/1/token", settings.WebhookURL);
        Assert.Equal("token", settings.TelegramBotToken);
        Assert.Equal("12345", settings.TelegramChatId);
        Assert.Equal("https://example.com/hook", settings.GenericWebhookUrl);
        Assert.Equal("Dark", settings.Theme);
        Assert.Equal("ru", settings.Language);
        Assert.Equal("07:05", settings.ScheduleStart);
        Assert.Equal("23:00", settings.ScheduleEnd);
        Assert.Equal(new[] { "Game A", "Game B" }, settings.AvoidGames);
    }

    [Fact]
    public void Apply_WhitespaceSecrets_BecomeEmptyStrings()
    {
        var draft = ValidDraft();
        draft.WebhookURL = "   ";
        draft.TelegramBotToken = "  ";
        draft.TelegramChatId = null;
        draft.GenericWebhookUrl = " ";
        var settings = new BotSettings();

        SettingsDraftMapper.Apply(draft, settings);

        Assert.Equal("", settings.WebhookURL);
        Assert.Equal("", settings.TelegramBotToken);
        Assert.Equal("", settings.TelegramChatId);
        Assert.Equal("", settings.GenericWebhookUrl);
    }

    [Fact]
    public void Apply_BlankScheduleTimesWhenDisabled_UsesDefaults()
    {
        var draft = ValidDraft();
        draft.ScheduleEnabled = false;
        draft.ScheduleStart = " ";
        draft.ScheduleEnd = "";
        var settings = new BotSettings();

        SettingsDraftMapper.Apply(draft, settings);

        Assert.Equal("00:00", settings.ScheduleStart);
        Assert.Equal("23:59", settings.ScheduleEnd);
    }

    [Fact]
    public void Apply_PreservesUnknownAndUneditedFields()
    {
        var settings = new BotSettings
        {
            WebhookURL = "old",
            GameAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["game"] = "alias" },
            NotifyOnClaim = false,
            NotifyOnNewCampaign = false,
            NotifyOnError = false,
            NotifyOnAuth = false,
            TelegramBotToken = "secret-token",
            TelegramChatId = "secret-chat",
            GenericWebhookUrl = "https://old.example/hook",
            ScheduleEnabled = true,
            ScheduleStart = "01:00",
            ScheduleEnd = "05:00",
            FavouriteGames = new List<string> { "Fav" },
            LaunchOnStartup = true
        };
        settings.TwitchSettings.AvoidCampaign.Add("ignored-campaign");
        settings.TwitchSettings.ForceTryWithTags = true;
        settings.TwitchSettings.WatchManager = "custom-manager";
        settings.TwitchSettings.TwitchUsers.Add(new TwitchUserSettings
        {
            Id = "1",
            Login = "alice",
            Enabled = true,
            ClientSecret = "client-secret",
            UniqueId = "unique-id",
            FavouriteGames = new List<string> { "FavUser" },
            AvoidGames = new List<string> { "AvoidUser" },
            PreferredChannels = new List<string> { "chan-a", "chan-b" },
            ManualChannel = "manual-chan"
        });
        settings.TwitchSettings.TwitchUsers.Add(new TwitchUserSettings
        {
            Id = "2",
            Login = "bob",
            Enabled = true,
            ClientSecret = "bob-secret",
            PreferredChannels = new List<string> { "bob-chan" },
            ManualChannel = "bob-manual"
        });

        var draft = SettingsDraft.FromSettings(settings);
        draft.AttemptToWatch = 7;
        draft.CondensedNotifications = true;

        SettingsDraftMapper.Apply(draft, settings);

        Assert.Equal("old", settings.WebhookURL);
        Assert.Equal("secret-token", settings.TelegramBotToken);
        Assert.Equal("secret-chat", settings.TelegramChatId);
        Assert.Equal("https://old.example/hook", settings.GenericWebhookUrl);
        Assert.Equal("alias", settings.GameAliases["game"]);
        Assert.False(settings.NotifyOnClaim);
        Assert.False(settings.NotifyOnNewCampaign);
        Assert.False(settings.NotifyOnError);
        Assert.False(settings.NotifyOnAuth);
        Assert.True(settings.ScheduleEnabled);
        Assert.Equal("01:00", settings.ScheduleStart);
        Assert.Equal("05:00", settings.ScheduleEnd);
        Assert.Equal(new[] { "Fav" }, settings.FavouriteGames);
        Assert.True(settings.LaunchOnStartup);
        Assert.Equal(7, settings.AttemptToWatch);
        Assert.True(settings.CondensedNotifications);
        Assert.Contains("ignored-campaign", settings.TwitchSettings.AvoidCampaign);
        Assert.True(settings.TwitchSettings.ForceTryWithTags);
        Assert.Equal("custom-manager", settings.TwitchSettings.WatchManager);

        var alice = settings.TwitchSettings.TwitchUsers[0];
        Assert.Equal("alice", alice.Login);
        Assert.True(alice.Enabled);
        Assert.Equal("client-secret", alice.ClientSecret);
        Assert.Equal("unique-id", alice.UniqueId);
        Assert.Equal(new[] { "FavUser" }, alice.FavouriteGames);
        Assert.Equal(new[] { "AvoidUser" }, alice.AvoidGames);
        Assert.Equal(new[] { "chan-a", "chan-b" }, alice.PreferredChannels);
        Assert.Equal("manual-chan", alice.ManualChannel);

        var bob = settings.TwitchSettings.TwitchUsers[1];
        Assert.Equal("bob-secret", bob.ClientSecret);
        Assert.Equal(new[] { "bob-chan" }, bob.PreferredChannels);
        Assert.Equal("bob-manual", bob.ManualChannel);
    }

    [Fact]
    public void Apply_UpdatesPerAccountPreferredChannelsAndManualChannel()
    {
        var settings = new BotSettings();
        settings.TwitchSettings.TwitchUsers.Add(new TwitchUserSettings
        {
            Id = "1",
            Login = "alice",
            PreferredChannels = new List<string> { "old" },
            ManualChannel = "old-manual"
        });
        settings.TwitchSettings.TwitchUsers.Add(new TwitchUserSettings
        {
            Id = "2",
            Login = "bob",
            PreferredChannels = new List<string> { "bob-chan" },
            ManualChannel = "bob-manual"
        });
        var draft = SettingsDraft.FromSettings(settings);
        draft.Users["1"].PreferredChannelsText = " Alpha, beta\nALPHA ; gamma ";
        draft.Users["1"].ManualChannel = "  streamer  ";

        SettingsDraftMapper.Apply(draft, settings);

        var alice = settings.TwitchSettings.TwitchUsers[0];
        Assert.Equal(new[] { "Alpha", "beta", "gamma" }, alice.PreferredChannels);
        Assert.Equal("streamer", alice.ManualChannel);
        var bob = settings.TwitchSettings.TwitchUsers[1];
        Assert.Equal(new[] { "bob-chan" }, bob.PreferredChannels);
        Assert.Equal("bob-manual", bob.ManualChannel);
    }

    [Fact]
    public void Apply_EmptyManualChannelBecomesEmptyString()
    {
        var settings = new BotSettings();
        settings.TwitchSettings.TwitchUsers.Add(new TwitchUserSettings { Id = "1", Login = "alice", ManualChannel = "old" });
        var draft = SettingsDraft.FromSettings(settings);
        draft.Users["1"].ManualChannel = "   ";

        SettingsDraftMapper.Apply(draft, settings);

        Assert.Equal("", settings.TwitchSettings.TwitchUsers[0].ManualChannel);
    }

    [Fact]
    public void Apply_UserMissingFromDraft_IsLeftUntouched()
    {
        var settings = new BotSettings();
        settings.TwitchSettings.TwitchUsers.Add(new TwitchUserSettings
        {
            Id = "2",
            Login = "bob",
            PreferredChannels = new List<string> { "bob-chan" },
            ManualChannel = "bob-manual"
        });
        var draft = SettingsDraft.FromSettings(new BotSettings());

        SettingsDraftMapper.Apply(draft, settings);

        var bob = settings.TwitchSettings.TwitchUsers[0];
        Assert.Equal(new[] { "bob-chan" }, bob.PreferredChannels);
        Assert.Equal("bob-manual", bob.ManualChannel);
    }

    [Fact]
    public void Apply_MatchesUserByLoginWhenIdMissing()
    {
        var settings = new BotSettings();
        settings.TwitchSettings.TwitchUsers.Add(new TwitchUserSettings
        {
            Id = "",
            Login = "Alice",
            PreferredChannels = new List<string> { "old" }
        });
        var draft = SettingsDraft.FromSettings(settings);
        draft.Users["Alice"].PreferredChannelsText = "new-chan";

        SettingsDraftMapper.Apply(draft, settings);

        Assert.Equal(new[] { "new-chan" }, settings.TwitchSettings.TwitchUsers[0].PreferredChannels);
    }

    [Fact]
    public void FromSettings_MapsAllFieldsAndUserDrafts()
    {
        var settings = new BotSettings
        {
            WebhookURL = "https://discord.com/api/webhooks/1/token",
            TelegramBotToken = "tok",
            TelegramChatId = "chat",
            GenericWebhookUrl = "https://example.com/hook",
            WaitingSeconds = 45,
            AttemptToWatch = 3,
            LogLevel = 2,
            ShowDebugLogs = true,
            CondensedNotifications = true,
            MinimizeInTray = true,
            CloseToTray = true,
            Theme = "Dark",
            Language = "ru",
            CheckForUpdatesOnStartup = true,
            HotkeysEnabled = true,
            ScheduleEnabled = true,
            ScheduleStart = "08:00",
            ScheduleEnd = "20:00",
            AvoidGames = new List<string> { "Avoid 1", "Avoid 2" },
            LaunchOnStartup = true
        };
        settings.TwitchSettings.OnlyFavouriteGames = true;
        settings.TwitchSettings.OnlyConnectedAccounts = true;
        settings.TwitchSettings.TwitchUsers.Add(new TwitchUserSettings
        {
            Id = "42",
            Login = "alice",
            PreferredChannels = new List<string> { "chan1", "chan2" },
            ManualChannel = "manual"
        });
        settings.TwitchSettings.TwitchUsers.Add(new TwitchUserSettings
        {
            Id = "",
            Login = "bob",
            PreferredChannels = new List<string>(),
            ManualChannel = null
        });

        var draft = SettingsDraft.FromSettings(settings);

        Assert.Equal(settings.WebhookURL, draft.WebhookURL);
        Assert.Equal(settings.TelegramBotToken, draft.TelegramBotToken);
        Assert.Equal(settings.TelegramChatId, draft.TelegramChatId);
        Assert.Equal(settings.GenericWebhookUrl, draft.GenericWebhookUrl);
        Assert.Equal(45, draft.WaitingSeconds);
        Assert.Equal(3, draft.AttemptToWatch);
        Assert.Equal(2, draft.LogLevel);
        Assert.True(draft.ShowDebugLogs);
        Assert.True(draft.CondensedNotifications);
        Assert.True(draft.MinimizeInTray);
        Assert.True(draft.CloseToTray);
        Assert.True(draft.OnlyFavouriteGames);
        Assert.True(draft.OnlyConnectedAccounts);
        Assert.Equal("Dark", draft.Theme);
        Assert.Equal("ru", draft.Language);
        Assert.True(draft.CheckForUpdatesOnStartup);
        Assert.True(draft.HotkeysEnabled);
        Assert.True(draft.ScheduleEnabled);
        Assert.Equal("08:00", draft.ScheduleStart);
        Assert.Equal("20:00", draft.ScheduleEnd);
        Assert.Equal(new[] { "Avoid 1", "Avoid 2" }, draft.AvoidGames);
        Assert.Equal($"chan1{Environment.NewLine}chan2", draft.Users["42"].PreferredChannelsText);
        Assert.Equal("manual", draft.Users["42"].ManualChannel);
        Assert.True(draft.Users.ContainsKey("bob"));
        Assert.Equal("", draft.Users["bob"].ManualChannel);
        Assert.Equal("", draft.Users["bob"].PreferredChannelsText);
    }

    [Fact]
    public void Apply_PreservesAllNewEditableFields()
    {
        var settings = new BotSettings();
        var draft = ValidDraft();
        draft.WaitingSeconds = 120;
        draft.AttemptToWatch = 9;
        draft.LogLevel = 1;
        draft.ShowDebugLogs = true;
        draft.CondensedNotifications = true;
        draft.MinimizeInTray = false;
        draft.CloseToTray = true;
        draft.OnlyFavouriteGames = true;
        draft.OnlyConnectedAccounts = true;
        draft.Theme = "Dark";
        draft.Language = "ru";
        draft.CheckForUpdatesOnStartup = true;
        draft.HotkeysEnabled = true;
        draft.ScheduleEnabled = true;
        draft.ScheduleStart = "09:15";
        draft.ScheduleEnd = "18:45";

        SettingsDraftMapper.Apply(draft, settings);

        Assert.Equal(120, settings.WaitingSeconds);
        Assert.Equal(9, settings.AttemptToWatch);
        Assert.Equal(1, settings.LogLevel);
        Assert.True(settings.ShowDebugLogs);
        Assert.True(settings.CondensedNotifications);
        Assert.False(settings.MinimizeInTray);
        Assert.True(settings.CloseToTray);
        Assert.True(settings.TwitchSettings.OnlyFavouriteGames);
        Assert.True(settings.TwitchSettings.OnlyConnectedAccounts);
        Assert.Equal("Dark", settings.Theme);
        Assert.Equal("ru", settings.Language);
        Assert.True(settings.CheckForUpdatesOnStartup);
        Assert.True(settings.HotkeysEnabled);
        Assert.True(settings.ScheduleEnabled);
        Assert.Equal("09:15", settings.ScheduleStart);
        Assert.Equal("18:45", settings.ScheduleEnd);
        Assert.Equal("system", new BotSettings().Language);
        Assert.False(new BotSettings().HotkeysEnabled);
        Assert.False(new BotSettings().ShowDebugLogs);
    }
}
