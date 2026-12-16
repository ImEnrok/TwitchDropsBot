using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TwitchDropsBot.Core.Platform.Shared.Bots;
using TwitchDropsBot.Core.Platform.Shared.Services;
using TwitchDropsBot.Core.Platform.Shared.Settings;

namespace TwitchDropsBot.Core.Tests;

public class NotificationServiceTests : IDisposable
{
    private readonly string _tempDirectory;
    private readonly string _storePath;

    public NotificationServiceTests()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), "tdb-notification-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDirectory);
        _storePath = Path.Combine(_tempDirectory, "notification-state.json");
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDirectory))
            {
                Directory.Delete(_tempDirectory, recursive: true);
            }
        }
        catch
        {
            // Best effort cleanup.
        }
    }

    private sealed class TestOptionsMonitor : IOptionsMonitor<BotSettings>
    {
        public TestOptionsMonitor(BotSettings value) => CurrentValue = value;

        public BotSettings CurrentValue { get; set; }

        public BotSettings Get(string? name) => CurrentValue;

        public IDisposable OnChange(Action<BotSettings, string?> listener) => new NullDisposable();

        private sealed class NullDisposable : IDisposable
        {
            public void Dispose()
            {
            }
        }
    }

    private sealed class TestBotUser : BotUser
    {
        public TestBotUser(string login)
            : base(
                new BaseUserSettings { Login = login, Id = login },
                new TestOptionsMonitor(new BotSettings { WebhookURL = string.Empty }),
                NullLogger.Instance)
        {
        }

        public override Task StartBot() => Task.CompletedTask;

        public override void Close()
        {
        }
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<RecordedRequest> Requests { get; } = new();

        public Func<HttpRequestMessage, string?, HttpResponseMessage> Responder { get; set; } =
            (_, _) => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"ok\":true}") };

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            lock (Requests)
            {
                Requests.Add(new RecordedRequest(request.Method.Method, request.RequestUri?.ToString() ?? string.Empty, body));
            }

            return Responder(request, body);
        }
    }

    private sealed record RecordedRequest(string Method, string Url, string? Body);

    private sealed class CapturingLogger : ILogger<NotificationService>
    {
        public List<string> Messages { get; } = new();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (Messages)
            {
                Messages.Add(formatter(state, exception) + (exception is null ? string.Empty : " " + exception));
            }
        }
    }

    private static BotSettings WebhookSettings(Action<BotSettings>? configure = null)
    {
        var settings = new BotSettings
        {
            WebhookURL = string.Empty,
            GenericWebhookUrl = "https://hook.test/notify"
        };
        configure?.Invoke(settings);
        return settings;
    }

    private NotificationService CreateService(
        Func<BotSettings> settingsProvider,
        RecordingHandler handler,
        ILogger<NotificationService>? logger = null,
        Func<DateTime>? clock = null)
    {
        var monitor = new TestOptionsMonitor(settingsProvider());
        var store = new NotificationDedupeStore(_storePath, clock);
        return new NotificationService(monitor, store, logger ?? NullLogger<NotificationService>.Instance, new HttpClient(handler));
    }

    private static NotificationService CreateService(
        BotSettings settings,
        RecordingHandler handler,
        ILogger<NotificationService>? logger = null,
        Func<DateTime>? clock = null,
        string? storePath = null)
    {
        var monitor = new TestOptionsMonitor(settings);
        var store = new NotificationDedupeStore(
            storePath ?? Path.Combine(Path.GetTempPath(), "tdb-service-" + Guid.NewGuid().ToString("N") + ".json"),
            clock);
        return new NotificationService(monitor, store, logger ?? NullLogger<NotificationService>.Instance, new HttpClient(handler));
    }

    private static List<(string Title, string Message)> RecordNotifications(NotificationService service)
    {
        var raised = new List<(string Title, string Message)>();
        service.NotificationRaised += (title, message) => raised.Add((title, message));
        return raised;
    }

    [Fact]
    public async Task SendClaimNotification_RespectsNotifyOnClaim_AndRaisesEventOnce_WithDedupe()
    {
        var handler = new RecordingHandler();
        var logger = new CapturingLogger();
        var service = CreateService(WebhookSettings(), handler, logger);
        var raised = RecordNotifications(service);
        var user = new TestBotUser("Tester");

        await service.SendClaimNotification(user, "Game", "Campaign", "Cool Item", "https://img.test/a.png",
            "twitch-tester-c1", "CODE-1");

        var request = Assert.Single(handler.Requests);
        Assert.Equal("POST", request.Method);
        Assert.Equal("https://hook.test/notify", request.Url);
        using (var document = JsonDocument.Parse(request.Body!))
        {
            var root = document.RootElement;
            Assert.Equal("tester", root.GetProperty("account").GetString());
            Assert.Equal("claim", root.GetProperty("eventType").GetString());
            Assert.Equal("CODE-1", root.GetProperty("code").GetString());
            Assert.Contains("Cool Item", root.GetProperty("title").GetString());
            Assert.Contains("Cool Item", root.GetProperty("message").GetString());
        }

        var notification = Assert.Single(raised);
        Assert.Contains("Cool Item", notification.Title);
        Assert.Contains("Cool Item", notification.Message);
        Assert.DoesNotContain(logger.Messages, message => message.Contains("CODE-1", StringComparison.Ordinal));

        await service.SendClaimNotification(user, "Game", "Campaign", "Cool Item", "https://img.test/a.png",
            "twitch-tester-c1", "CODE-1");
        Assert.Single(handler.Requests);
        Assert.Single(raised);

        await service.SendClaimNotification(user, "Game", "Campaign", "Cool Item", "https://img.test/a.png",
            "twitch-tester-c1", "CODE-2");
        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal(2, raised.Count);
    }

    [Fact]
    public async Task SendClaimNotification_WhenNotifyOnClaimDisabled_DoesNotSendRecordOrRaise()
    {
        var settings = WebhookSettings(s => s.NotifyOnClaim = false);
        var monitor = new TestOptionsMonitor(settings);
        var handler = new RecordingHandler();
        var service = new NotificationService(
            monitor,
            new NotificationDedupeStore(_storePath),
            NullLogger<NotificationService>.Instance,
            new HttpClient(handler));
        var raised = RecordNotifications(service);
        var user = new TestBotUser("Tester");

        await service.SendClaimNotification(user, "Game", "Campaign", "Item", "img", "twitch-tester-c1", "CODE-1");
        Assert.Empty(handler.Requests);
        Assert.Empty(raised);

        monitor.CurrentValue = WebhookSettings();
        await service.SendClaimNotification(user, "Game", "Campaign", "Item", "img", "twitch-tester-c1", "CODE-1");
        Assert.Single(handler.Requests);
        Assert.Single(raised);
    }

    [Fact]
    public async Task SendClaimNotification_DropInstanceIdDifferentiatesDedupeKey()
    {
        var handler = new RecordingHandler();
        var service = CreateService(WebhookSettings(), handler);
        var user = new TestBotUser("tester");

        await service.SendClaimNotification(user, "Game", "Campaign", "Item", "img", "twitch-tester-c1", null, false, "drop-1");
        await service.SendClaimNotification(user, "Game", "Campaign", "Item", "img", "twitch-tester-c1", null, false, "drop-1");
        await service.SendClaimNotification(user, "Game", "Campaign", "Item", "img", "twitch-tester-c1", null, false, "drop-2");

        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task SendErrorNotification_RespectsFlagAndDedupesPerAccountTitleAndMessage()
    {
        var handler = new RecordingHandler();
        var monitor = new TestOptionsMonitor(WebhookSettings());
        var service = new NotificationService(
            monitor,
            new NotificationDedupeStore(_storePath),
            NullLogger<NotificationService>.Instance,
            new HttpClient(handler));
        var raised = RecordNotifications(service);
        var tester = new TestBotUser("Tester");
        var other = new TestBotUser("Other");

        await service.SendErrorNotification(tester, "ERROR", "boom");
        await service.SendErrorNotification(tester, "ERROR", "boom");
        Assert.Single(handler.Requests);
        Assert.Single(raised);

        using (var document = JsonDocument.Parse(handler.Requests[0].Body!))
        {
            Assert.Equal("error", document.RootElement.GetProperty("eventType").GetString());
            Assert.Equal("ERROR", document.RootElement.GetProperty("title").GetString());
            Assert.Equal("boom", document.RootElement.GetProperty("message").GetString());
        }

        await service.SendErrorNotification(tester, "ERROR", "different");
        await service.SendErrorNotification(tester, "CLAIM ERROR", "boom");
        await service.SendErrorNotification(other, "ERROR", "boom");
        Assert.Equal(4, handler.Requests.Count);
        Assert.Equal(4, raised.Count);

        monitor.CurrentValue = WebhookSettings(s => s.NotifyOnError = false);
        await service.SendErrorNotification(tester, "ERROR", "fresh message");
        Assert.Equal(4, handler.Requests.Count);
        Assert.Equal(4, raised.Count);
    }

    [Fact]
    public async Task SendErrorNotification_AfterSixtyMinutes_Resends()
    {
        var now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var handler = new RecordingHandler();
        var service = CreateService(WebhookSettings(), handler, clock: () => now);
        var user = new TestBotUser("tester");

        await service.SendErrorNotification(user, "ERROR", "boom");
        now = now.AddMinutes(59);
        await service.SendErrorNotification(user, "ERROR", "boom");
        Assert.Single(handler.Requests);

        now = now.AddMinutes(2);
        await service.SendErrorNotification(user, "ERROR", "boom");
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task SendNewCampaignNotification_RespectsFlagAndDedupesByCampaignId()
    {
        var now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var monitor = new TestOptionsMonitor(WebhookSettings());
        var handler = new RecordingHandler();
        var service = new NotificationService(
            monitor,
            new NotificationDedupeStore(_storePath, () => now),
            NullLogger<NotificationService>.Instance,
            new HttpClient(handler));
        var raised = RecordNotifications(service);
        var user = new TestBotUser("Tester");

        await service.SendNewCampaignNotification(user, "Campaign One", "Game One", "c1", "https://details.test/c1");
        await service.SendNewCampaignNotification(user, "Campaign One", "Game One", "c1", "https://details.test/c1");
        Assert.Single(handler.Requests);
        Assert.Single(raised);

        using (var document = JsonDocument.Parse(handler.Requests[0].Body!))
        {
            Assert.Equal("new_campaign", document.RootElement.GetProperty("eventType").GetString());
            Assert.Equal("https://details.test/c1", document.RootElement.GetProperty("url").GetString());
        }

        await service.SendNewCampaignNotification(user, "Campaign Two", "Game Two", "c2");
        Assert.Equal(2, handler.Requests.Count);

        now = now.AddDays(30).AddMinutes(1);
        await service.SendNewCampaignNotification(user, "Campaign One", "Game One", "c1");
        Assert.Equal(3, handler.Requests.Count);
        Assert.Equal(3, raised.Count);

        monitor.CurrentValue = WebhookSettings(s => s.NotifyOnNewCampaign = false);
        await service.SendNewCampaignNotification(user, "Campaign Three", "Game Three", "c3");
        Assert.Equal(3, handler.Requests.Count);
        Assert.Equal(3, raised.Count);
    }

    [Fact]
    public async Task SendAuthNotification_RespectsFlagAndDedupesPerLoginFor24Hours()
    {
        var now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var monitor = new TestOptionsMonitor(WebhookSettings());
        var handler = new RecordingHandler();
        var service = new NotificationService(
            monitor,
            new NotificationDedupeStore(_storePath, () => now),
            NullLogger<NotificationService>.Instance,
            new HttpClient(handler));
        var raised = RecordNotifications(service);
        var user = new TestBotUser("Tester");
        var other = new TestBotUser("Other");

        await service.SendAuthNotification(user, "token expired");
        await service.SendAuthNotification(user, "token expired");
        Assert.Single(handler.Requests);
        Assert.Single(raised);
        using (var document = JsonDocument.Parse(handler.Requests[0].Body!))
        {
            Assert.Equal("auth", document.RootElement.GetProperty("eventType").GetString());
        }

        await service.SendAuthNotification(other, "token expired");
        Assert.Equal(2, handler.Requests.Count);

        now = now.AddHours(24).AddMinutes(1);
        await service.SendAuthNotification(user, "token expired");
        Assert.Equal(3, handler.Requests.Count);
        Assert.Equal(3, raised.Count);

        monitor.CurrentValue = WebhookSettings(s => s.NotifyOnAuth = false);
        await service.SendAuthNotification(new TestBotUser("third"), "token expired");
        Assert.Equal(3, handler.Requests.Count);
    }

    [Fact]
    public async Task SendStallNotification_RespectsNotifyOnErrorAndDedupesPerCampaignFor30Minutes()
    {
        var now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var monitor = new TestOptionsMonitor(WebhookSettings());
        var handler = new RecordingHandler();
        var service = new NotificationService(
            monitor,
            new NotificationDedupeStore(_storePath, () => now),
            NullLogger<NotificationService>.Instance,
            new HttpClient(handler));
        var raised = RecordNotifications(service);
        var user = new TestBotUser("Tester");

        await service.SendStallNotification(user, "c1", "Campaign One", "No progress for c1");
        await service.SendStallNotification(user, "c1", "Campaign One", "No progress for c1");
        Assert.Single(handler.Requests);
        Assert.Single(raised);
        using (var document = JsonDocument.Parse(handler.Requests[0].Body!))
        {
            Assert.Equal("stall", document.RootElement.GetProperty("eventType").GetString());
            Assert.Equal("No progress for c1", document.RootElement.GetProperty("message").GetString());
            Assert.Contains("Campaign One", document.RootElement.GetProperty("title").GetString());
        }

        await service.SendStallNotification(user, "c2", "Campaign Two", "No progress for c2");
        Assert.Equal(2, handler.Requests.Count);

        now = now.AddMinutes(30);
        await service.SendStallNotification(user, "c1", "Campaign One", "No progress for c1");
        Assert.Equal(3, handler.Requests.Count);

        monitor.CurrentValue = WebhookSettings(s => s.NotifyOnError = false);
        await service.SendStallNotification(user, "c3", "Campaign Three", "No progress for c3");
        Assert.Equal(3, handler.Requests.Count);
        Assert.Equal(3, raised.Count);
    }

    [Fact]
    public async Task TelegramConfigured_SendsChatIdAndTextToTelegramApi()
    {
        var settings = WebhookSettings(s =>
        {
            s.GenericWebhookUrl = string.Empty;
            s.TelegramBotToken = "secret-token-xyz";
            s.TelegramChatId = "4242";
        });
        var handler = new RecordingHandler();
        var service = CreateService(settings, handler);
        var raised = RecordNotifications(service);
        var user = new TestBotUser("tester");

        await service.SendErrorNotification(user, "ERROR", "boom");

        var request = Assert.Single(handler.Requests);
        Assert.Equal("https://api.telegram.org/botsecret-token-xyz/sendMessage", request.Url);
        using var document = JsonDocument.Parse(request.Body!);
        Assert.Equal("4242", document.RootElement.GetProperty("chat_id").GetString());
        Assert.Contains("boom", document.RootElement.GetProperty("text").GetString());
        Assert.Single(raised);
    }

    [Fact]
    public async Task TelegramFailure_DoesNotThrowOrLeakTokenInLogs()
    {
        var settings = WebhookSettings(s =>
        {
            s.GenericWebhookUrl = string.Empty;
            s.TelegramBotToken = "secret-token-xyz";
            s.TelegramChatId = "4242";
        });
        var handler = new RecordingHandler
        {
            Responder = (_, _) => new HttpResponseMessage(HttpStatusCode.InternalServerError)
        };
        var logger = new CapturingLogger();
        var service = CreateService(settings, handler, logger);
        var raised = RecordNotifications(service);
        var user = new TestBotUser("tester");

        await service.SendErrorNotification(user, "ERROR", "boom");

        Assert.Single(handler.Requests);
        Assert.Single(raised);
        var combinedLogs = string.Join("\n", logger.Messages);
        Assert.DoesNotContain("secret-token-xyz", combinedLogs, StringComparison.Ordinal);
        Assert.DoesNotContain("api.telegram.org", combinedLogs, StringComparison.Ordinal);
        Assert.Contains(logger.Messages, message => message.Contains("Telegram", StringComparison.Ordinal));
    }

    [Fact]
    public async Task GenericWebhookFailure_DoesNotThrowOrLeakUrlOrTokenInLogs()
    {
        var settings = WebhookSettings(s => s.GenericWebhookUrl = "https://hook.test/secret-path?token=abc123");
        var handler = new RecordingHandler
        {
            Responder = (_, _) => throw new HttpRequestException(
                "failed posting to https://hook.test/secret-path?token=abc123")
        };
        var logger = new CapturingLogger();
        var service = CreateService(settings, handler, logger);
        var raised = RecordNotifications(service);
        var user = new TestBotUser("tester");

        await service.SendErrorNotification(user, "ERROR", "boom");

        Assert.Single(handler.Requests);
        Assert.Single(raised);
        var combinedLogs = string.Join("\n", logger.Messages);
        Assert.DoesNotContain("hook.test", combinedLogs, StringComparison.Ordinal);
        Assert.DoesNotContain("abc123", combinedLogs, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SettingsAreReadDynamicallyPerCall()
    {
        var monitor = new TestOptionsMonitor(WebhookSettings(s => s.GenericWebhookUrl = string.Empty));
        var handler = new RecordingHandler();
        var service = new NotificationService(
            monitor,
            new NotificationDedupeStore(_storePath),
            NullLogger<NotificationService>.Instance,
            new HttpClient(handler));
        var raised = RecordNotifications(service);
        var user = new TestBotUser("tester");

        await service.SendErrorNotification(user, "ERROR", "first");
        Assert.Empty(handler.Requests);

        monitor.CurrentValue = WebhookSettings(s => s.GenericWebhookUrl = "https://hook.test/v2");
        await service.SendErrorNotification(user, "ERROR", "second");
        var request = Assert.Single(handler.Requests);
        Assert.Equal("https://hook.test/v2", request.Url);

        monitor.CurrentValue = WebhookSettings(s =>
        {
            s.GenericWebhookUrl = "https://hook.test/v2";
            s.NotifyOnError = false;
        });
        await service.SendErrorNotification(user, "ERROR", "third");
        Assert.Single(handler.Requests);
        Assert.Equal(2, raised.Count);
    }

    [Fact]
    public async Task NotificationRaised_ThrowingSubscriber_DoesNotBreakDeliveryOrOtherSubscribers()
    {
        var handler = new RecordingHandler();
        var service = CreateService(WebhookSettings(), handler);
        var secondCalled = false;
        service.NotificationRaised += (_, _) => throw new InvalidOperationException("bad subscriber");
        service.NotificationRaised += (_, _) => secondCalled = true;

        await service.SendErrorNotification(new TestBotUser("tester"), "ERROR", "boom");

        Assert.Single(handler.Requests);
        Assert.True(secondCalled);
    }

    [Fact]
    public async Task SendTestAsync_NoChannelsConfigured_ReturnsFailureSummaryWithoutRequests()
    {
        var settings = new BotSettings
        {
            WebhookURL = string.Empty,
            TelegramBotToken = string.Empty,
            TelegramChatId = string.Empty,
            GenericWebhookUrl = string.Empty
        };
        var handler = new RecordingHandler();
        var service = CreateService(settings, handler);
        var raised = RecordNotifications(service);

        var result = await service.SendTestAsync();

        Assert.False(result.Success);
        Assert.Empty(handler.Requests);
        Assert.Empty(result.Channels);
        Assert.Contains("No notification channels", result.Summary, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(raised);
    }

    [Fact]
    public async Task SendTestAsync_GenericAndTelegramConfigured_SendsToBothAndReportsSuccess()
    {
        var settings = new BotSettings
        {
            WebhookURL = string.Empty,
            TelegramBotToken = "secret-token-xyz",
            TelegramChatId = "4242",
            GenericWebhookUrl = "https://hook.test/notify"
        };
        var handler = new RecordingHandler();
        var service = CreateService(settings, handler);

        var result = await service.SendTestAsync();

        Assert.True(result.Success);
        Assert.Equal(2, handler.Requests.Count);
        Assert.Contains(result.Channels, channel => channel.Channel == "Telegram" && channel.Success);
        Assert.Contains(result.Channels, channel => channel.Channel == "Generic" && channel.Success);
        Assert.Contains("Telegram", result.Summary, StringComparison.Ordinal);
        Assert.Contains("Generic", result.Summary, StringComparison.Ordinal);

        var genericRequest = Assert.Single(handler.Requests, request => request.Url == "https://hook.test/notify");
        using var document = JsonDocument.Parse(genericRequest.Body!);
        Assert.Equal("test", document.RootElement.GetProperty("eventType").GetString());
        Assert.StartsWith("test", document.RootElement.GetProperty("account").GetString()!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SendTestAsync_GenericFailure_ReportsSanitizedFailure()
    {
        var settings = new BotSettings
        {
            WebhookURL = string.Empty,
            GenericWebhookUrl = "https://hook.test/secret-path?token=abc123"
        };
        var handler = new RecordingHandler
        {
            Responder = (_, _) => new HttpResponseMessage(HttpStatusCode.InternalServerError)
        };
        var service = CreateService(settings, handler);

        var result = await service.SendTestAsync();

        Assert.False(result.Success);
        var generic = Assert.Single(result.Channels, channel => channel.Channel == "Generic");
        Assert.False(generic.Success);
        var combined = result.Summary + "\n" + generic.Error;
        Assert.DoesNotContain("abc123", combined, StringComparison.Ordinal);
        Assert.DoesNotContain("hook.test", combined, StringComparison.Ordinal);
        Assert.Contains("500", generic.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SendTestAsync_TelegramMissingChatId_ReportsFailureWithoutLeakingToken()
    {
        var settings = new BotSettings
        {
            WebhookURL = string.Empty,
            TelegramBotToken = "secret-token-xyz",
            TelegramChatId = string.Empty,
            GenericWebhookUrl = string.Empty
        };
        var handler = new RecordingHandler();
        var service = CreateService(settings, handler);

        var result = await service.SendTestAsync();

        Assert.False(result.Success);
        Assert.Empty(handler.Requests);
        var telegram = Assert.Single(result.Channels, channel => channel.Channel == "Telegram");
        Assert.False(telegram.Success);
        var combined = result.Summary + "\n" + telegram.Error;
        Assert.DoesNotContain("secret-token-xyz", combined, StringComparison.Ordinal);
        Assert.Contains("chat", telegram.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SendTestAsync_InvalidGenericUrl_ReportsFailureWithoutEchoingValue()
    {
        var settings = new BotSettings
        {
            WebhookURL = string.Empty,
            GenericWebhookUrl = "not a url secret-value"
        };
        var handler = new RecordingHandler();
        var service = CreateService(settings, handler);

        var result = await service.SendTestAsync();

        Assert.False(result.Success);
        Assert.Empty(handler.Requests);
        var generic = Assert.Single(result.Channels, channel => channel.Channel == "Generic");
        Assert.False(generic.Success);
        Assert.DoesNotContain("secret-value", result.Summary + "\n" + generic.Error, StringComparison.Ordinal);
        Assert.Contains("URL", generic.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SendTestAsync_HandlerException_ReportsExceptionTypeOnlyWithoutSecrets()
    {
        var settings = new BotSettings
        {
            WebhookURL = string.Empty,
            TelegramBotToken = "secret-token-xyz",
            TelegramChatId = "4242",
            GenericWebhookUrl = "https://hook.test/notify"
        };
        var handler = new RecordingHandler
        {
            Responder = (_, _) => throw new HttpRequestException("failed https://hook.test/notify secret-token-xyz")
        };
        var service = CreateService(settings, handler);

        var result = await service.SendTestAsync();

        Assert.False(result.Success);
        Assert.Equal(2, result.Channels.Count);
        var combined = result.Summary + "\n" + string.Join("\n", result.Channels.Select(channel => channel.Error));
        Assert.DoesNotContain("secret-token-xyz", combined, StringComparison.Ordinal);
        Assert.DoesNotContain("hook.test", combined, StringComparison.Ordinal);
        Assert.DoesNotContain("api.telegram.org", combined, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SendOrUpdateProgressNotification_WithoutDiscordConfigured_IsNoOp()
    {
        var settings = WebhookSettings(s =>
        {
            s.WebhookURL = string.Empty;
            s.GenericWebhookUrl = string.Empty;
        });
        var handler = new RecordingHandler();
        var service = CreateService(settings, handler);
        var raised = RecordNotifications(service);

        await service.SendOrUpdateProgressNotification(
            new TestBotUser("tester"),
            "Game",
            "Campaign",
            "img",
            new List<DropProgressInfo> { new() { Name = "Drop", RequiredProgress = 60, CurrentProgress = 10, IsActive = true } },
            "twitch-tester-c1");

        Assert.Empty(handler.Requests);
        Assert.Empty(raised);
    }

    [Fact]
    public async Task SendClaimNotification_Condensed_NonLastDropSuppressesExternalAndEvent_LastDropNotifies()
    {
        var settings = WebhookSettings(s =>
        {
            s.CondensedNotifications = true;
            s.WebhookURL = string.Empty;
            s.TelegramBotToken = "secret-token-xyz";
            s.TelegramChatId = "4242";
        });
        var handler = new RecordingHandler();
        var service = CreateService(settings, handler);
        var raised = RecordNotifications(service);
        var user = new TestBotUser("tester");

        await service.SendClaimNotification(user, "Game", "Campaign", "Item A", "img",
            "twitch-tester-c1", null, isLastDrop: false);

        Assert.Empty(handler.Requests);
        Assert.Empty(raised);

        await service.SendClaimNotification(user, "Game", "Campaign", "Item B", "img",
            "twitch-tester-c1", "CODE-B", isLastDrop: true);

        Assert.Equal(2, handler.Requests.Count);
        Assert.Contains(handler.Requests, request => request.Url == "https://hook.test/notify");
        Assert.Contains(handler.Requests, request => request.Url.StartsWith("https://api.telegram.org/", StringComparison.Ordinal));
        var notification = Assert.Single(raised);
        Assert.Contains("Item B", notification.Title);
    }

    [Fact]
    public async Task SendClaimNotification_Condensed_CodeRewardNonLastDropAlwaysNotifiesAndDedupes()
    {
        var settings = WebhookSettings(s =>
        {
            s.CondensedNotifications = true;
            s.WebhookURL = string.Empty;
        });
        var handler = new RecordingHandler();
        var service = CreateService(settings, handler);
        var raised = RecordNotifications(service);
        var user = new TestBotUser("tester");

        await service.SendClaimNotification(user, "Game", "Campaign", "Code Item", "img",
            "twitch-tester-c1", "CODE-ONLY", isLastDrop: false);

        var request = Assert.Single(handler.Requests);
        using (var document = JsonDocument.Parse(request.Body!))
        {
            Assert.Equal("claim", document.RootElement.GetProperty("eventType").GetString());
            Assert.Equal("CODE-ONLY", document.RootElement.GetProperty("code").GetString());
        }

        var notification = Assert.Single(raised);
        Assert.Contains("Code Item", notification.Title);
        Assert.Contains("CODE-ONLY", notification.Message);

        await service.SendClaimNotification(user, "Game", "Campaign", "Code Item", "img",
            "twitch-tester-c1", "CODE-ONLY", isLastDrop: false);

        Assert.Single(handler.Requests);
        Assert.Single(raised);
    }

    [Fact]
    public async Task SendNewCampaignNotification_NoChannelsConfigured_DoesNotRecordKey_AndSendsOnceConfigured()
    {
        var settings = new BotSettings
        {
            WebhookURL = string.Empty,
            TelegramBotToken = string.Empty,
            TelegramChatId = string.Empty,
            GenericWebhookUrl = string.Empty
        };
        var monitor = new TestOptionsMonitor(settings);
        var store = new NotificationDedupeStore(_storePath);
        var handler = new RecordingHandler();
        var service = new NotificationService(
            monitor,
            store,
            NullLogger<NotificationService>.Instance,
            new HttpClient(handler));
        var raised = RecordNotifications(service);
        var user = new TestBotUser("tester");

        await service.SendNewCampaignNotification(user, "Campaign One", "Game One", "c1");

        Assert.Empty(handler.Requests);
        Assert.Empty(raised);
        Assert.False(store.HasKey(NotificationService.BuildNewCampaignDedupeKey("tester", "c1")));

        monitor.CurrentValue = WebhookSettings();
        await service.SendNewCampaignNotification(user, "Campaign One", "Game One", "c1");

        Assert.Single(handler.Requests);
        Assert.Single(raised);

        await service.SendNewCampaignNotification(user, "Campaign One", "Game One", "c1");
        Assert.Single(handler.Requests);
        Assert.Single(raised);
    }

    [Fact]
    public async Task EnsureExistingCampaignsSeeded_FirstRunSeedsKnownSilently_ThenUnknownCampaignsNotify()
    {
        var handler = new RecordingHandler();
        var store = new NotificationDedupeStore(_storePath);
        var service = new NotificationService(
            new TestOptionsMonitor(WebhookSettings()),
            store,
            NullLogger<NotificationService>.Instance,
            new HttpClient(handler));
        var raised = RecordNotifications(service);
        var user = new TestBotUser("Tester");

        service.EnsureExistingCampaignsSeeded(user, new[] { "c1", "c2" });

        Assert.Empty(handler.Requests);
        Assert.Empty(raised);
        Assert.True(store.HasKey(NotificationService.BuildNewCampaignDedupeKey("Tester", "c1")));
        Assert.True(store.HasKey(NotificationService.BuildNewCampaignDedupeKey("Tester", "c2")));

        await service.SendNewCampaignNotification(user, "Campaign One", "Game One", "c1");
        await service.SendNewCampaignNotification(user, "Campaign Two", "Game Two", "c2");
        Assert.Empty(handler.Requests);
        Assert.Empty(raised);

        await service.SendNewCampaignNotification(user, "Campaign Three", "Game Three", "c3");
        Assert.Single(handler.Requests);
        Assert.Single(raised);

        // Subsequent runs only seed the marker; they must not mark newly seen campaigns as known.
        service.EnsureExistingCampaignsSeeded(user, new[] { "c1", "c2", "c3", "c4" });
        await service.SendNewCampaignNotification(user, "Campaign Four", "Game Four", "c4");
        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal(2, raised.Count);
    }

    [Fact]
    public async Task EnsureExistingCampaignsSeeded_SeedsKnownOnFirstRunWithoutChannels_ThenEnabledChannelGetsOnlyNewCampaigns()
    {
        var monitor = new TestOptionsMonitor(new BotSettings
        {
            WebhookURL = string.Empty,
            TelegramBotToken = string.Empty,
            TelegramChatId = string.Empty,
            GenericWebhookUrl = string.Empty
        });
        var store = new NotificationDedupeStore(_storePath);
        var handler = new RecordingHandler();
        var service = new NotificationService(
            monitor,
            store,
            NullLogger<NotificationService>.Instance,
            new HttpClient(handler));
        var raised = RecordNotifications(service);
        var user = new TestBotUser("tester");

        service.EnsureExistingCampaignsSeeded(user, new[] { "c1" });
        await service.SendNewCampaignNotification(user, "Campaign One", "Game One", "c1");
        Assert.Empty(handler.Requests);
        Assert.Empty(raised);

        monitor.CurrentValue = WebhookSettings();
        await service.SendNewCampaignNotification(user, "Campaign One", "Game One", "c1");
        Assert.Empty(handler.Requests);

        await service.SendNewCampaignNotification(user, "Campaign Two", "Game Two", "c2");
        Assert.Single(handler.Requests);
        Assert.Single(raised);
    }

    [Fact]
    public async Task EnsureExistingCampaignsSeeded_PersistsAcrossRestart()
    {
        var handler = new RecordingHandler();
        var user = new TestBotUser("tester");
        var firstStore = new NotificationDedupeStore(_storePath);
        var first = new NotificationService(
            new TestOptionsMonitor(WebhookSettings()),
            firstStore,
            NullLogger<NotificationService>.Instance,
            new HttpClient(handler));
        first.EnsureExistingCampaignsSeeded(user, new[] { "c1" });

        var secondStore = new NotificationDedupeStore(_storePath);
        var second = new NotificationService(
            new TestOptionsMonitor(WebhookSettings()),
            secondStore,
            NullLogger<NotificationService>.Instance,
            new HttpClient(handler));
        var raised = RecordNotifications(second);

        second.EnsureExistingCampaignsSeeded(user, new[] { "c1", "c2" });
        await second.SendNewCampaignNotification(user, "Campaign Two", "Game Two", "c2");

        Assert.Single(handler.Requests);
        Assert.Single(raised);
    }
}
