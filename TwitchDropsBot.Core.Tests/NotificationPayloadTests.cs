using System.Text.Json;
using TwitchDropsBot.Core.Platform.Shared.Services;
using TwitchDropsBot.Core.Platform.Shared.Settings;

namespace TwitchDropsBot.Core.Tests;

public class NotificationPayloadTests
{
    [Fact]
    public void BuildTelegramPayload_ContainsChatIdTextAndDisablesPreview()
    {
        var json = NotificationService.BuildTelegramPayload("12345", "Hello world");

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        Assert.Equal("12345", root.GetProperty("chat_id").GetString());
        Assert.Equal("Hello world", root.GetProperty("text").GetString());
        Assert.True(root.GetProperty("disable_web_page_preview").GetBoolean());
        Assert.False(root.TryGetProperty("parse_mode", out _));
    }

    [Fact]
    public void BuildTelegramPayload_EscapesSpecialCharacters()
    {
        var text = "Line 1\n\"quoted\" & <tag> \\ slash";
        var json = NotificationService.BuildTelegramPayload("chat-1", text);

        using var document = JsonDocument.Parse(json);
        Assert.Equal(text, document.RootElement.GetProperty("text").GetString());
        Assert.DoesNotContain("\"text\":Line", json, StringComparison.Ordinal);
    }

    [Fact]
    public void BuildGenericWebhookPayload_ContainsAllRequiredFields()
    {
        var timestamp = new DateTime(2026, 5, 6, 7, 8, 9, DateTimeKind.Utc);

        var json = NotificationService.BuildGenericWebhookPayload(
            "tester",
            "claim",
            "Tester claimed Item",
            "Item was claimed",
            code: "CODE-123",
            url: "https://example.test/details",
            timestampUtc: timestamp);

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        Assert.Equal("tester", root.GetProperty("account").GetString());
        Assert.Equal("claim", root.GetProperty("eventType").GetString());
        Assert.Equal("Tester claimed Item", root.GetProperty("title").GetString());
        Assert.Equal("Item was claimed", root.GetProperty("message").GetString());
        Assert.Equal("CODE-123", root.GetProperty("code").GetString());
        Assert.Equal("https://example.test/details", root.GetProperty("url").GetString());
        Assert.Equal(timestamp, root.GetProperty("timestampUtc").GetDateTime().ToUniversalTime());
    }

    [Fact]
    public void BuildGenericWebhookPayload_NullCodeAndUrl_AreSerializedAsNull()
    {
        var timestamp = new DateTime(2026, 5, 6, 7, 8, 9, DateTimeKind.Utc);

        var json = NotificationService.BuildGenericWebhookPayload(
            "tester", "error", "Title", "Message", timestampUtc: timestamp);

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        Assert.Equal(JsonValueKind.Null, root.GetProperty("code").ValueKind);
        Assert.Equal(JsonValueKind.Null, root.GetProperty("url").ValueKind);
    }

    [Fact]
    public void BuildGenericWebhookPayload_EscapesContentAndDefaultsTimestampToUtcNow()
    {
        var before = DateTime.UtcNow.AddSeconds(-2);
        var json = NotificationService.BuildGenericWebhookPayload(
            "acc", "error", "T\"itle\n", "line1\nline2");
        var after = DateTime.UtcNow.AddSeconds(2);

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        Assert.Equal("T\"itle\n", root.GetProperty("title").GetString());
        Assert.Equal("line1\nline2", root.GetProperty("message").GetString());
        var timestamp = root.GetProperty("timestampUtc").GetDateTime().ToUniversalTime();
        Assert.InRange(timestamp, before, after);
    }

    [Theory]
    [InlineData(NotificationEventType.Claim, true, true, true, true)]
    [InlineData(NotificationEventType.Claim, false, true, true, true)]
    [InlineData(NotificationEventType.NewCampaign, true, true, true, true)]
    [InlineData(NotificationEventType.NewCampaign, true, false, true, true)]
    [InlineData(NotificationEventType.Error, true, true, true, true)]
    [InlineData(NotificationEventType.Error, true, true, false, true)]
    [InlineData(NotificationEventType.Stall, true, true, false, true)]
    [InlineData(NotificationEventType.Auth, true, true, true, true)]
    [InlineData(NotificationEventType.Auth, true, true, true, false)]
    [InlineData(NotificationEventType.General, false, false, false, false)]
    public void ShouldSendEvent_RespectsEventFlags(
        NotificationEventType eventType,
        bool notifyOnClaim,
        bool notifyOnNewCampaign,
        bool notifyOnError,
        bool notifyOnAuth)
    {
        var settings = new BotSettings
        {
            NotifyOnClaim = notifyOnClaim,
            NotifyOnNewCampaign = notifyOnNewCampaign,
            NotifyOnError = notifyOnError,
            NotifyOnAuth = notifyOnAuth,
        };

        var expected = eventType switch
        {
            NotificationEventType.Claim => notifyOnClaim,
            NotificationEventType.NewCampaign => notifyOnNewCampaign,
            NotificationEventType.Error => notifyOnError,
            NotificationEventType.Stall => notifyOnError,
            NotificationEventType.Auth => notifyOnAuth,
            NotificationEventType.General => true,
            _ => false,
        };

        Assert.Equal(expected, NotificationService.ShouldSendEvent(settings, eventType));
    }

    [Fact]
    public void ShouldSendEvent_DefaultSettings_AllowAllEvents()
    {
        var settings = new BotSettings();

        Assert.True(NotificationService.ShouldSendEvent(settings, NotificationEventType.Claim));
        Assert.True(NotificationService.ShouldSendEvent(settings, NotificationEventType.NewCampaign));
        Assert.True(NotificationService.ShouldSendEvent(settings, NotificationEventType.Error));
        Assert.True(NotificationService.ShouldSendEvent(settings, NotificationEventType.Stall));
        Assert.True(NotificationService.ShouldSendEvent(settings, NotificationEventType.Auth));
        Assert.True(NotificationService.ShouldSendEvent(settings, NotificationEventType.General));
    }

    [Fact]
    public void ShouldSendEvent_NullSettings_UsesDefaults()
    {
        Assert.True(NotificationService.ShouldSendEvent(null, NotificationEventType.Claim));
        Assert.True(NotificationService.ShouldSendEvent(null, NotificationEventType.NewCampaign));
        Assert.True(NotificationService.ShouldSendEvent(null, NotificationEventType.Error));
        Assert.True(NotificationService.ShouldSendEvent(null, NotificationEventType.Stall));
        Assert.True(NotificationService.ShouldSendEvent(null, NotificationEventType.Auth));
    }

    [Fact]
    public void BuildErrorDedupeKey_IsStableAndHashesMessage()
    {
        var first = NotificationService.BuildErrorDedupeKey("Tester", "ERROR", "boom secret details");
        var second = NotificationService.BuildErrorDedupeKey(" tester ", "ERROR", "boom secret details");

        Assert.Equal(first, second);
        Assert.StartsWith("error:tester:ERROR:", first);
        Assert.DoesNotContain("boom secret details", first, StringComparison.Ordinal);
        Assert.NotEqual(first, NotificationService.BuildErrorDedupeKey("tester", "ERROR", "different message"));
        Assert.NotEqual(first, NotificationService.BuildErrorDedupeKey("tester", "CLAIM ERROR", "boom secret details"));
        Assert.NotEqual(first, NotificationService.BuildErrorDedupeKey("other", "ERROR", "boom secret details"));
    }

    [Fact]
    public void BuildClaimDedupeKey_IncludesAccountCampaignItemAndCode()
    {
        var first = NotificationService.BuildClaimDedupeKey("Tester", "twitch-tester-c1", "Cool Item", "CODE");
        var same = NotificationService.BuildClaimDedupeKey(" tester ", "twitch-tester-c1", "Cool Item", "CODE");

        Assert.Equal(first, same);
        Assert.StartsWith("claim:tester:twitch-tester-c1:Cool Item:CODE", first);
        Assert.NotEqual(first, NotificationService.BuildClaimDedupeKey("tester", "twitch-tester-c1", "Cool Item", "OTHER"));
        Assert.NotEqual(first, NotificationService.BuildClaimDedupeKey("tester", "twitch-tester-c1", "Other Item", "CODE"));
        Assert.NotEqual(first, NotificationService.BuildClaimDedupeKey("tester", "twitch-tester-c2", "Cool Item", "CODE"));
        Assert.NotEqual(first, NotificationService.BuildClaimDedupeKey("other", "twitch-tester-c1", "Cool Item", "CODE"));
    }

    [Fact]
    public void BuildClaimDedupeKey_NullAndEmptyCodeAreEquivalent_AndDropInstanceIdDifferentiates()
    {
        var withoutCode = NotificationService.BuildClaimDedupeKey("tester", "twitch-tester-c1", "Cool Item", null);
        var emptyCode = NotificationService.BuildClaimDedupeKey("tester", "twitch-tester-c1", "Cool Item", "");

        Assert.Equal(withoutCode, emptyCode);
        Assert.EndsWith("Cool Item:", withoutCode);

        var withDrop = NotificationService.BuildClaimDedupeKey("tester", "twitch-tester-c1", "Cool Item", null, "drop-1");
        var withOtherDrop = NotificationService.BuildClaimDedupeKey("tester", "twitch-tester-c1", "Cool Item", null, "drop-2");
        Assert.NotEqual(withoutCode, withDrop);
        Assert.NotEqual(withDrop, withOtherDrop);
        Assert.Contains("drop-1", withDrop, StringComparison.Ordinal);
    }

    [Fact]
    public void BuildNewCampaignAuthAndStallKeys_UseExpectedFormat()
    {
        Assert.Equal("newcampaign:tester:campaign-1",
            NotificationService.BuildNewCampaignDedupeKey(" Tester ", "campaign-1"));
        Assert.Equal("auth:tester",
            NotificationService.BuildAuthDedupeKey("Tester"));
        Assert.Equal("stall:tester:campaign-1",
            NotificationService.BuildStallDedupeKey("Tester", "campaign-1"));
    }

    [Theory]
    [InlineData("", "", "", "", false)]
    [InlineData("", "", "", "https://hook.test/x", true)]
    [InlineData("", "", "", "not a url", false)]
    [InlineData("", "", "chat", "https://hook.test/x", true)]
    [InlineData("", "token", "", "https://hook.test/x", true)]
    [InlineData("token", "", "", "https://hook.test/x", true)]
    [InlineData("", "token", "chat", "", true)]
    [InlineData("", "token", "", "", false)]
    [InlineData("", "", "chat", "", false)]
    [InlineData("https://discord.test/api/webhooks/1/x", "", "", "", true)]
    public void HasConfiguredChannels_DetectsUsableChannels(
        string webhookUrl,
        string telegramToken,
        string telegramChatId,
        string genericWebhookUrl,
        bool expected)
    {
        var settings = new BotSettings
        {
            WebhookURL = webhookUrl,
            TelegramBotToken = telegramToken,
            TelegramChatId = telegramChatId,
            GenericWebhookUrl = genericWebhookUrl
        };

        Assert.Equal(expected, NotificationService.HasConfiguredChannels(settings));
    }

    [Fact]
    public void HasConfiguredChannels_NullSettings_UsesDefaults()
    {
        Assert.False(NotificationService.HasConfiguredChannels(null));
    }
}
