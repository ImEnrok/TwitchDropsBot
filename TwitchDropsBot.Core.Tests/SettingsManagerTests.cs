using System.Text.Json;
using TwitchDropsBot.Core.Platform.Shared.Bots;
using TwitchDropsBot.Core.Platform.Shared.Exceptions;
using TwitchDropsBot.Core.Platform.Shared.Settings;
using TwitchDropsBot.Core.Platform.Twitch.Settings;

namespace TwitchDropsBot.Core.Tests;

public class SettingsManagerTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _configPath;

    public SettingsManagerTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "tdb-settings-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _configPath = Path.Combine(_tempDir, "config.json");
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch
        {
            // Best effort cleanup of temp test directory.
        }
    }

    private string BackupPath => _configPath + ".bak";

    [Fact]
    public void Constructor_FileMissing_CreatesDefaultSettingsFile()
    {
        Assert.False(File.Exists(_configPath));

        _ = new SettingsManager(_configPath);

        Assert.True(File.Exists(_configPath));
        using var doc = JsonDocument.Parse(File.ReadAllText(_configPath));
        Assert.Equal(JsonValueKind.Object, doc.RootElement.ValueKind);
    }

    [Fact]
    public void Constructor_FileMissing_CreatesMissingParentDirectory()
    {
        var nested = Path.Combine(_tempDir, "nested", "dir", "config.json");

        _ = new SettingsManager(nested);

        Assert.True(File.Exists(nested));
    }

    [Fact]
    public void NewSettings_DefaultsMatchSpecification()
    {
        var settings = new BotSettings();

        Assert.Equal("System", settings.Theme);
        Assert.Equal("system", settings.Language);
        Assert.False(settings.ScheduleEnabled);
        Assert.Equal("00:00", settings.ScheduleStart);
        Assert.Equal("23:59", settings.ScheduleEnd);
        Assert.True(settings.NotifyOnClaim);
        Assert.True(settings.NotifyOnNewCampaign);
        Assert.True(settings.NotifyOnError);
        Assert.True(settings.NotifyOnAuth);
        Assert.Equal("", settings.TelegramBotToken);
        Assert.Equal("", settings.TelegramChatId);
        Assert.Equal("", settings.GenericWebhookUrl);
        Assert.False(settings.CloseToTray);
        Assert.False(settings.CheckForUpdatesOnStartup);
        Assert.NotNull(settings.GameAliases);
        Assert.Empty(settings.GameAliases);

        var user = new BaseUserSettings();
        Assert.NotNull(user.PreferredChannels);
        Assert.Empty(user.PreferredChannels);
        Assert.Equal("", user.ManualChannel);

        // Existing fields remain unchanged.
        Assert.NotNull(settings.TwitchSettings);
        Assert.Equal(0, settings.LogLevel);
        Assert.True(settings.WatchBrowserHeadless);
    }

    [Fact]
    public void GameAliases_DefaultDictionary_IsCaseInsensitive()
    {
        var settings = new BotSettings();
        settings.GameAliases["Valorant"] = "valorant";

        Assert.True(settings.GameAliases.ContainsKey("VALORANT"));
        Assert.Equal("valorant", settings.GameAliases["valorant"]);
    }

    [Fact]
    public void SaveThenRead_RoundTripsNewSettings()
    {
        var manager = new SettingsManager(_configPath);
        var settings = new BotSettings
        {
            Theme = "Dark",
            Language = "de",
            ScheduleEnabled = true,
            ScheduleStart = "08:30",
            ScheduleEnd = "22:15",
            NotifyOnClaim = false,
            NotifyOnNewCampaign = false,
            NotifyOnError = false,
            NotifyOnAuth = false,
            TelegramBotToken = "token-value",
            TelegramChatId = "12345",
            GenericWebhookUrl = "https://example.test/hook",
            CloseToTray = true,
            CheckForUpdatesOnStartup = true,
            GameAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Valorant"] = "valorant",
                ["Rocket League"] = "rocket-league"
            },
            TwitchSettings = new TwitchSettings
            {
                TwitchUsers = new List<TwitchUserSettings>
                {
                    new()
                    {
                        Login = "user1",
                        Id = "1",
                        Enabled = true,
                        PreferredChannels = new List<string> { "channelA", "channelB" },
                        ManualChannel = "manualChannel",
                        ClientSecret = "secret",
                        UniqueId = "uid"
                    }
                }
            }
        };

        manager.Save(settings);
        var loaded = manager.Read();

        Assert.Equal("Dark", loaded.Theme);
        Assert.Equal("de", loaded.Language);
        Assert.True(loaded.ScheduleEnabled);
        Assert.Equal("08:30", loaded.ScheduleStart);
        Assert.Equal("22:15", loaded.ScheduleEnd);
        Assert.False(loaded.NotifyOnClaim);
        Assert.False(loaded.NotifyOnNewCampaign);
        Assert.False(loaded.NotifyOnError);
        Assert.False(loaded.NotifyOnAuth);
        Assert.Equal("token-value", loaded.TelegramBotToken);
        Assert.Equal("12345", loaded.TelegramChatId);
        Assert.Equal("https://example.test/hook", loaded.GenericWebhookUrl);
        Assert.True(loaded.CloseToTray);
        Assert.True(loaded.CheckForUpdatesOnStartup);
        Assert.Equal("valorant", loaded.GameAliases["VALORANT"]);
        Assert.Equal("rocket-league", loaded.GameAliases["rocket league"]);

        var user = Assert.Single(loaded.TwitchSettings.TwitchUsers);
        Assert.Equal("user1", user.Login);
        Assert.Equal(new[] { "channelA", "channelB" }, user.PreferredChannels);
        Assert.Equal("manualChannel", user.ManualChannel);
        Assert.Equal("secret", user.ClientSecret);
        Assert.Equal("uid", user.UniqueId);
    }

    [Fact]
    public void Save_WritesIndentedJson()
    {
        var manager = new SettingsManager(_configPath);
        manager.Save(new BotSettings { Theme = "Light" });

        var json = File.ReadAllText(_configPath);

        Assert.Contains("\n", json);
        Assert.Contains("  ", json);
    }

    [Fact]
    public void Save_SecondSave_CreatesBakWithPreviousContent()
    {
        var manager = new SettingsManager(_configPath);
        manager.Save(new BotSettings { Theme = "First" });
        var firstContent = File.ReadAllText(_configPath);

        manager.Save(new BotSettings { Theme = "Second" });

        Assert.True(File.Exists(BackupPath));
        Assert.Equal(firstContent, File.ReadAllText(BackupPath));
        Assert.Equal("Second", manager.Read().Theme);
    }

    [Fact]
    public void Save_LeavesNoTemporaryFiles()
    {
        var manager = new SettingsManager(_configPath);
        manager.Save(new BotSettings { Theme = "First" });
        manager.Save(new BotSettings { Theme = "Second" });

        var files = Directory.GetFiles(_tempDir).Select(Path.GetFileName).OrderBy(n => n).ToArray();

        Assert.Equal(new[] { "config.json", "config.json.bak" }, files);
    }

    [Fact]
    public void Read_LegacyConfigWithoutNewFields_ReturnsDefaults()
    {
        const string legacyJson = """
        {
          "TwitchSettings": { "TwitchUsers": [] },
          "LogLevel": 2,
          "WaitingSeconds": 300
        }
        """;
        File.WriteAllText(_configPath, legacyJson);

        var manager = new SettingsManager(_configPath);
        var settings = manager.Read();

        Assert.Equal(2, settings.LogLevel);
        Assert.Equal("System", settings.Theme);
        Assert.Equal("system", settings.Language);
        Assert.False(settings.ScheduleEnabled);
        Assert.Equal("00:00", settings.ScheduleStart);
        Assert.Equal("23:59", settings.ScheduleEnd);
        Assert.True(settings.NotifyOnClaim);
        Assert.NotNull(settings.GameAliases);
        Assert.NotNull(settings.TwitchSettings);
    }

    [Fact]
    public void Read_IsCaseInsensitive()
    {
        const string json = """
        {
          "theme": "Dark",
          "language": "fr",
          "scheduleenabled": true,
          "notifyonclaim": false
        }
        """;
        File.WriteAllText(_configPath, json);

        var manager = new SettingsManager(_configPath);
        var settings = manager.Read();

        Assert.Equal("Dark", settings.Theme);
        Assert.Equal("fr", settings.Language);
        Assert.True(settings.ScheduleEnabled);
        Assert.False(settings.NotifyOnClaim);
    }

    [Fact]
    public void Read_CorruptMainWithValidBak_RecoversAndRestoresMain()
    {
        var manager = new SettingsManager(_configPath);
        manager.Save(new BotSettings { Theme = "Good" });
        manager.Save(new BotSettings { Theme = "Newer" });
        var backupContent = File.ReadAllText(BackupPath);

        // Corrupt the main file while leaving the backup intact.
        File.WriteAllText(_configPath, "{ this is not valid json");

        var recovered = manager.Read();

        Assert.Equal("Good", recovered.Theme);
        Assert.Equal(backupContent, File.ReadAllText(_configPath));
        using var doc = JsonDocument.Parse(File.ReadAllText(_configPath));
        Assert.Equal(JsonValueKind.Object, doc.RootElement.ValueKind);
    }

    [Fact]
    public void Read_EmptyMainWithValidBak_RecoversFromBak()
    {
        var manager = new SettingsManager(_configPath);
        manager.Save(new BotSettings { Theme = "Good" });
        manager.Save(new BotSettings { Theme = "Newer" });

        File.WriteAllText(_configPath, "");

        var recovered = manager.Read();

        Assert.Equal("Good", recovered.Theme);
    }

    [Fact]
    public void Read_MissingFile_ReturnsDefaults()
    {
        var manager = new SettingsManager(_configPath);
        File.Delete(_configPath);

        var settings = manager.Read();

        Assert.Equal("System", settings.Theme);
        Assert.Equal("system", settings.Language);
    }

    [Fact]
    public void Read_MissingMainWithValidBak_ReturnsDefaults()
    {
        var manager = new SettingsManager(_configPath);
        manager.Save(new BotSettings { Theme = "Good" });
        manager.Save(new BotSettings { Theme = "Newer" });
        File.Delete(_configPath);

        var settings = manager.Read();

        Assert.Equal("System", settings.Theme);
        Assert.False(File.Exists(_configPath));
    }

    [Fact]
    public void Read_CorruptMainWithoutBak_ReturnsDefaults()
    {
        var manager = new SettingsManager(_configPath);
        File.WriteAllText(_configPath, "{ corrupt");
        if (File.Exists(BackupPath))
            File.Delete(BackupPath);

        var settings = manager.Read();

        Assert.Equal("System", settings.Theme);
        Assert.Equal("system", settings.Language);
    }

    [Fact]
    public void Read_CorruptMainAndCorruptBak_ReturnsDefaultsAndDoesNotThrow()
    {
        var manager = new SettingsManager(_configPath);
        File.WriteAllText(_configPath, "{ corrupt");
        File.WriteAllText(BackupPath, "{ also corrupt");

        var settings = manager.Read();

        Assert.Equal("System", settings.Theme);
    }

    [Fact]
    public async Task ConcurrentSaveAndRead_NeverObservesPartialOrInconsistentJson()
    {
        var manager = new SettingsManager(_configPath);
        manager.Save(new BotSettings { Theme = "gen0", TelegramChatId = "gen0", WaitingSeconds = 0 });

        using var cts = new CancellationTokenSource();
        var failures = new List<string>();
        var saveCount = 100;

        var reader = Task.Run(() =>
        {
            while (!cts.IsCancellationRequested)
            {
                try
                {
                    var s = manager.Read();
                    var themeIsGen = s.Theme != null && s.Theme.StartsWith("gen");
                    var chatIsGen = s.TelegramChatId != null && s.TelegramChatId.StartsWith("gen");
                    if (themeIsGen && chatIsGen)
                    {
                        if (s.Theme != s.TelegramChatId)
                            failures.Add($"Torn read: Theme={s.Theme}, TelegramChatId={s.TelegramChatId}");
                    }
                }
                catch (Exception ex)
                {
                    failures.Add($"Read threw: {ex.GetType().Name}: {ex.Message}");
                }

                if (cts.IsCancellationRequested)
                    break;
            }
        });

        var writer = Task.Run(() =>
        {
            for (var i = 1; i <= saveCount; i++)
            {
                manager.Save(new BotSettings
                {
                    Theme = $"gen{i}",
                    TelegramChatId = $"gen{i}",
                    WaitingSeconds = i
                });
            }
            cts.Cancel();
        });

        await Task.WhenAll(reader, writer);

        Assert.Empty(failures);
        var final = manager.Read();
        Assert.Equal("gen100", final.Theme);
        Assert.Equal("gen100", final.TelegramChatId);
        Assert.Equal(100, final.WaitingSeconds);
    }

    [Fact]
    public void BotStatus_AppendsPausedAndAuthRequiredAfterExistingValues()
    {
        Assert.Equal(0, (int)BotStatus.Idle);
        Assert.Equal(1, (int)BotStatus.Seeking);
        Assert.Equal(2, (int)BotStatus.Watching);
        Assert.Equal(3, (int)BotStatus.Error);
        Assert.Equal(4, (int)BotStatus.Paused);
        Assert.Equal(5, (int)BotStatus.AuthRequired);
        Assert.True(Enum.IsDefined(typeof(BotStatus), BotStatus.Paused));
        Assert.True(Enum.IsDefined(typeof(BotStatus), BotStatus.AuthRequired));
    }

    [Fact]
    public void TwitchAuthExpiredException_CarriesMessage()
    {
        var ex = new TwitchAuthExpiredException("expired");

        Assert.IsAssignableFrom<Exception>(ex);
        Assert.Equal("expired", ex.Message);
    }

    [Fact]
    public void WrongCategoryException_CarriesMessage()
    {
        var ex = new WrongCategoryException("wrong category");

        Assert.IsAssignableFrom<Exception>(ex);
        Assert.Equal("wrong category", ex.Message);
    }

    [Fact]
    public void TwitchTransientException_CarriesMessageRetryAfterAndInner()
    {
        var inner = new InvalidOperationException("inner");
        var ex = new TwitchTransientException("transient", TimeSpan.FromSeconds(5), inner);

        Assert.IsAssignableFrom<Exception>(ex);
        Assert.Equal("transient", ex.Message);
        Assert.Equal(TimeSpan.FromSeconds(5), ex.RetryAfter);
        Assert.Same(inner, ex.InnerException);

        var simple = new TwitchTransientException("simple");
        Assert.Null(simple.RetryAfter);
        Assert.Null(simple.InnerException);
    }

    [Fact]
    public void TwitchGraphQlException_CarriesOperationErrorsAndPersistedQueryFlag()
    {
        var errors = new[] { "PersistedQueryNotFound", "other" };
        var ex = new TwitchGraphQlException("PlaybackAccessToken", errors, persistedQueryNotFound: true);

        Assert.IsAssignableFrom<Exception>(ex);
        Assert.Equal("PlaybackAccessToken", ex.OperationName);
        Assert.Equal(errors, ex.Errors);
        Assert.True(ex.PersistedQueryNotFound);

        var defaultFlag = new TwitchGraphQlException("Op", new[] { "err" });
        Assert.False(defaultFlag.PersistedQueryNotFound);
    }

    [Fact]
    public void Update_ReadsMutatesAndPersistsUnderLock()
    {
        var manager = new SettingsManager(_configPath);
        manager.Save(new BotSettings { WaitingSeconds = 100 });

        var result = manager.Update(settings =>
        {
            settings.WaitingSeconds = 250;
        });

        Assert.Equal(250, result.WaitingSeconds);
        Assert.Equal(250, manager.Read().WaitingSeconds);
    }

    [Fact]
    public void Update_MutationThrows_DoesNotPersistPartialChanges()
    {
        var manager = new SettingsManager(_configPath);
        manager.Save(new BotSettings { WaitingSeconds = 100 });

        Assert.Throws<InvalidOperationException>(() => manager.Update(settings =>
        {
            settings.WaitingSeconds = 999;
            throw new InvalidOperationException("boom");
        }));

        Assert.Equal(100, manager.Read().WaitingSeconds);
    }

    [Fact]
    public async Task Update_ConcurrentUpdates_DoNotLoseAccounts()
    {
        var manager = new SettingsManager(_configPath);
        var tasks = Enumerable.Range(0, 12).Select(i => Task.Run(() => manager.Update(settings =>
        {
            settings.TwitchSettings.TwitchUsers.Add(new TwitchUserSettings
            {
                Id = i.ToString(),
                Login = "user" + i,
                Enabled = true
            });
        })));

        await Task.WhenAll(tasks);

        var users = manager.Read().TwitchSettings.TwitchUsers;
        Assert.Equal(12, users.Count);
        Assert.Equal(12, users.Select(u => u.Id).Distinct().Count());
    }
}
