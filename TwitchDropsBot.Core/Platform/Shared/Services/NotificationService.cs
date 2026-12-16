using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Discord;
using Discord.Webhook;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TwitchDropsBot.Core.Platform.Kick.Bot;
using TwitchDropsBot.Core.Platform.Shared.Bots;
using TwitchDropsBot.Core.Platform.Shared.Settings;
using TwitchDropsBot.Core.Platform.Twitch.Bot;

namespace TwitchDropsBot.Core.Platform.Shared.Services;

public enum NotificationEventType
{
    General,
    Claim,
    NewCampaign,
    Error,
    Stall,
    Auth
}

public sealed record NotificationChannelResult(string Channel, bool Success, string? Error = null);

public sealed class NotificationTestResult
{
    public NotificationTestResult(bool success, string summary, IReadOnlyList<NotificationChannelResult>? channels = null)
    {
        Success = success;
        Summary = summary ?? string.Empty;
        Channels = channels ?? Array.Empty<NotificationChannelResult>();
    }

    public bool Success { get; }
    public string Summary { get; }
    public IReadOnlyList<NotificationChannelResult> Channels { get; }
}

public class NotificationService
{
    private static readonly HttpClient SharedHttpClient = new() { Timeout = TimeSpan.FromSeconds(15) };
    private static readonly TimeSpan HttpRequestTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan ClaimDedupeTtl = TimeSpan.FromDays(30);
    private static readonly TimeSpan NewCampaignDedupeTtl = TimeSpan.FromDays(30);
    private static readonly TimeSpan ErrorDedupeTtl = TimeSpan.FromMinutes(60);
    private static readonly TimeSpan AuthDedupeTtl = TimeSpan.FromHours(24);
    private static readonly TimeSpan StallDedupeTtl = TimeSpan.FromMinutes(30);

    private readonly IOptionsMonitor<BotSettings> _botSettings;
    private readonly NotificationDedupeStore _dedupeStore;
    private readonly ILogger<NotificationService>? _logger;
    private readonly HttpClient _httpClient;
    private readonly SemaphoreSlim _discordGate = new(1, 1);
    private readonly ConcurrentDictionary<string, ulong> _progressMessages = new();

    private DiscordWebhookClient? _discordWebhookClient;
    private string? _discordWebhookUrl;

    public event Action<string, string>? NotificationRaised;

    [ActivatorUtilitiesConstructor]
    public NotificationService(IOptionsMonitor<BotSettings> botSettings, ILogger<NotificationService> logger)
        : this(botSettings, new NotificationDedupeStore(NotificationDedupeStore.GetDefaultPath()), logger, null)
    {
    }

    public NotificationService(IOptionsMonitor<BotSettings> botSettings)
        : this(botSettings, new NotificationDedupeStore(NotificationDedupeStore.GetDefaultPath()), null, null)
    {
    }

    public NotificationService(
        IOptionsMonitor<BotSettings> botSettings,
        NotificationDedupeStore dedupeStore,
        ILogger<NotificationService>? logger = null,
        HttpClient? httpClient = null)
    {
        _botSettings = botSettings ?? throw new ArgumentNullException(nameof(botSettings));
        _dedupeStore = dedupeStore ?? throw new ArgumentNullException(nameof(dedupeStore));
        _logger = logger;
        _httpClient = httpClient ?? SharedHttpClient;
    }

    public static bool ShouldSendEvent(BotSettings? settings, NotificationEventType eventType)
    {
        settings ??= new BotSettings();
        return eventType switch
        {
            NotificationEventType.Claim => settings.NotifyOnClaim,
            NotificationEventType.NewCampaign => settings.NotifyOnNewCampaign,
            NotificationEventType.Error => settings.NotifyOnError,
            NotificationEventType.Stall => settings.NotifyOnError,
            NotificationEventType.Auth => settings.NotifyOnAuth,
            NotificationEventType.General => true,
            _ => false
        };
    }

    public static bool HasConfiguredChannels(BotSettings? settings)
    {
        settings ??= new BotSettings();
        if (IsValidHttpUrl(settings.WebhookURL))
        {
            return true;
        }

        if (!string.IsNullOrWhiteSpace(settings.TelegramBotToken) &&
            !string.IsNullOrWhiteSpace(settings.TelegramChatId))
        {
            return true;
        }

        return IsValidHttpUrl(settings.GenericWebhookUrl);
    }

    /// <summary>
    /// First-run seeding for new campaign notifications: when a login has never been seeded,
    /// records its currently known campaign IDs as seen without sending anything. Later runs only
    /// refresh the seed marker, so newly appearing campaigns stay eligible for notification.
    /// </summary>
    public void EnsureExistingCampaignsSeeded(BotUser user, IEnumerable<string>? campaignIds)
    {
        if (user is null)
        {
            return;
        }

        var login = NormalizeLogin(user.Login);
        if (string.IsNullOrEmpty(login))
        {
            return;
        }

        var markerKey = $"newcampaign-seed:{login}";
        var alreadySeeded = _dedupeStore.HasKey(markerKey);
        if (!alreadySeeded)
        {
            foreach (var campaignId in campaignIds ?? Enumerable.Empty<string>())
            {
                var normalizedId = NormalizePart(campaignId);
                if (string.IsNullOrEmpty(normalizedId))
                {
                    continue;
                }

                _dedupeStore.MarkSeen(BuildNewCampaignDedupeKey(login, normalizedId));
            }
        }

        // Refresh the marker timestamp each cycle so entry pruning never drops it.
        _dedupeStore.MarkSeen(markerKey);
    }

    public static string BuildTelegramPayload(string chatId, string text)
    {
        var payload = new Dictionary<string, object?>
        {
            ["chat_id"] = chatId ?? string.Empty,
            ["text"] = text ?? string.Empty,
            ["disable_web_page_preview"] = true
        };
        return JsonSerializer.Serialize(payload);
    }

    public static string BuildGenericWebhookPayload(
        string account,
        string eventType,
        string title,
        string message,
        string? code = null,
        string? url = null,
        DateTime? timestampUtc = null)
    {
        var timestamp = timestampUtc.HasValue ? NormalizeUtc(timestampUtc.Value) : DateTime.UtcNow;
        var payload = new Dictionary<string, object?>
        {
            ["account"] = account ?? string.Empty,
            ["eventType"] = eventType ?? string.Empty,
            ["title"] = title ?? string.Empty,
            ["message"] = message ?? string.Empty,
            ["code"] = code,
            ["url"] = url,
            ["timestampUtc"] = timestamp
        };
        return JsonSerializer.Serialize(payload);
    }

    public static string BuildErrorDedupeKey(string login, string title, string message)
    {
        return $"error:{NormalizeLogin(login)}:{NormalizePart(title)}:{HashMessage(message)}";
    }

    public static string BuildClaimDedupeKey(
        string login,
        string uniqueKey,
        string itemName,
        string? code = null,
        string? dropInstanceId = null)
    {
        var key = $"claim:{NormalizeLogin(login)}:{NormalizePart(uniqueKey)}:{NormalizePart(itemName)}:{NormalizePart(code)}";
        return string.IsNullOrWhiteSpace(dropInstanceId)
            ? key
            : $"{key}:{NormalizePart(dropInstanceId)}";
    }

    public static string BuildNewCampaignDedupeKey(string login, string campaignId)
    {
        return $"newcampaign:{NormalizeLogin(login)}:{NormalizePart(campaignId)}";
    }

    public static string BuildAuthDedupeKey(string login)
    {
        return $"auth:{NormalizeLogin(login)}";
    }

    public static string BuildStallDedupeKey(string login, string campaignId)
    {
        return $"stall:{NormalizeLogin(login)}:{NormalizePart(campaignId)}";
    }

    public static string HashMessage(string? message)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes((message ?? string.Empty).Trim()));
        return Convert.ToHexString(hash)[..16].ToLowerInvariant();
    }

    public async Task SendNotification(BotUser user, string gameName, string itemName, string itemImage, string? code = null)
    {
        var (color, platformName) = GetPlatformData(user);
        var normalizedImage = NormalizeImageUrl(itemImage, platformName);
        var title = $"{user.Login} received a new item for **{gameName}**!";
        var message = $"**{itemName}** has been claimed{(code != null ? $" - Code: `{code}`" : string.Empty)}";

        try
        {
            var embedBuilder = new EmbedBuilder()
                .WithAuthor("TwitchDropsBot")
                .WithTitle(title)
                .WithDescription(message)
                .WithColor(color)
                .WithFooter(platformName);

            if (!string.IsNullOrEmpty(normalizedImage))
            {
                embedBuilder.WithThumbnailUrl(normalizedImage);
            }

            await SendDiscordEmbedAsync(embedBuilder.Build(), normalizedImage);
        }
        catch (Exception ex)
        {
            LogSanitized("Discord", ex, null);
        }

        var plainTitle = $"{user.Login} received a new item for {gameName}!";
        var plainMessage = $"{itemName} has been claimed{(code != null ? $" - Code: {code}" : string.Empty)}";
        await SendExternalChannelsAsync(user, "item", plainTitle, plainMessage, code, null);
    }

    public async Task SendNotification(BotUser user, string message, string itemImage, Uri actionUrl)
    {
        var (color, platformName) = GetPlatformData(user);
        var normalizedImage = NormalizeImageUrl(itemImage, platformName);
        var title = $"{user.Login} received a new item!";

        try
        {
            var embedBuilder = new EmbedBuilder()
                .WithAuthor("TwitchDropsBot")
                .WithTitle(title)
                .WithDescription(message)
                .WithColor(color)
                .WithFooter(platformName);

            if (actionUrl is not null)
            {
                embedBuilder.WithUrl(actionUrl.ToString());
            }

            if (!string.IsNullOrEmpty(normalizedImage))
            {
                embedBuilder.WithThumbnailUrl(normalizedImage);
            }

            await SendDiscordEmbedAsync(embedBuilder.Build(), normalizedImage);
        }
        catch (Exception ex)
        {
            LogSanitized("Discord", ex, null);
        }

        await SendExternalChannelsAsync(user, "item", title, message, null, actionUrl?.ToString());
    }

    public async Task SendErrorNotification(BotUser user, string title, string message, string? itemImage = null)
    {
        var settings = _botSettings.CurrentValue;
        if (!ShouldSendEvent(settings, NotificationEventType.Error))
        {
            return;
        }

        var dedupeKey = BuildErrorDedupeKey(user.Login, title, message);
        if (!_dedupeStore.ShouldSend(dedupeKey, ErrorDedupeTtl))
        {
            return;
        }

        var (color, platformName) = GetPlatformData(user);
        var normalizedImage = NormalizeImageUrl(itemImage, platformName);

        try
        {
            var embedBuilder = new EmbedBuilder()
                .WithAuthor("TwitchDropsBot")
                .WithTitle($"{user.Login} {title}")
                .WithDescription(message)
                .WithColor(color)
                .WithFooter(platformName);

            if (!string.IsNullOrEmpty(normalizedImage))
            {
                embedBuilder.WithThumbnailUrl(normalizedImage);
            }

            await SendDiscordEmbedAsync(embedBuilder.Build(), normalizedImage);
        }
        catch (Exception ex)
        {
            LogSanitized("Discord", ex, null);
        }

        await SendExternalChannelsAsync(user, "error", title, message, null, null, $"{user.Login} {title}");
        RaiseNotification($"{user.Login} {title}", message);
    }

    public async Task SendClaimNotification(
        BotUser user,
        string gameName,
        string campaignName,
        string itemName,
        string itemImage,
        string uniqueKey,
        string? code = null,
        bool isLastDrop = false,
        string? dropInstanceId = null)
    {
        var settings = _botSettings.CurrentValue;
        if (!ShouldSendEvent(settings, NotificationEventType.Claim))
        {
            return;
        }

        var dedupeKey = BuildClaimDedupeKey(user.Login, uniqueKey, itemName, code, dropInstanceId);
        if (!_dedupeStore.ShouldSend(dedupeKey, ClaimDedupeTtl))
        {
            return;
        }

        var (color, platformName) = GetPlatformData(user);
        var normalizedImage = NormalizeImageUrl(itemImage, platformName);
        var isCodeReward = code != null;
        // Reward codes are always delivered, even in condensed mode, because the user must receive the code.
        var useCondensedNotifications = settings.CondensedNotifications && !isCodeReward;

        await _discordGate.WaitAsync();
        try
        {
            var discordClient = GetDiscordClientLocked();
            if (discordClient is not null)
            {
                var claimEmbedBuilder = new EmbedBuilder()
                    .WithAuthor("TwitchDropsBot")
                    .WithTitle($"🎉 {user.Login} claimed an item for **{gameName}**!")
                    .WithDescription($"**{itemName}** has been claimed!{(code != null ? $" - Code: `{code}`" : string.Empty)}")
                    .WithColor(color)
                    .WithFooter($"{platformName} • Campaign: {campaignName}")
                    .WithCurrentTimestamp();

                if (!string.IsNullOrEmpty(normalizedImage))
                {
                    claimEmbedBuilder.WithThumbnailUrl(normalizedImage);
                }

                // If condensed notifications is true, we ONLY want to update the progress list later.
                // We DO NOT send a new claim message.
                // If it's the last drop, we modify the progress list to be the claim embed (since the campaign is finished).
                // Code rewards bypass condensed mode so the normal claim embed (with the code) is always delivered.
                if (useCondensedNotifications)
                {
                    if (isLastDrop && _progressMessages.TryGetValue(uniqueKey, out var prevMsgId))
                    {
                        try
                        {
                            var condensedEmbed = new EmbedBuilder()
                                .WithTitle($"🎉 {user.Login} - {gameName} ✅ Completed")
                                .WithDescription($"The campaign **{campaignName}** is fully claimed!")
                                .WithColor(color)
                                .WithThumbnailUrl(normalizedImage)
                                .WithAuthor("TwitchDropsBot")
                                .WithCurrentTimestamp()
                                .Build();

                            await discordClient.ModifyMessageAsync(prevMsgId, x =>
                            {
                                x.Embeds = new[] { condensedEmbed };
                            });
                            _progressMessages.TryRemove(uniqueKey, out _);
                        }
                        catch (Exception ex)
                        {
                            LogSanitized("Discord", ex, null);
                        }
                    }
                }
                else
                {
                    var claimEmbed = claimEmbedBuilder.Build();

                    // 1. Send a NEW message to trigger mobile push notification on Discord
                    ulong newMsgId = 0;
                    try
                    {
                        newMsgId = await discordClient.SendMessageAsync(
                            embeds: new[] { claimEmbed },
                            avatarUrl: !string.IsNullOrEmpty(normalizedImage) ? normalizedImage : null);
                    }
                    catch (Exception ex)
                    {
                        LogSanitized("Discord", ex, null);
                    }

                    // 2. Modify or Delete previous progress message for this campaign (if exists)
                    if (_progressMessages.TryGetValue(uniqueKey, out var previousMessageId))
                    {
                        try
                        {
                            if (isLastDrop)
                            {
                                await discordClient.DeleteMessageAsync(previousMessageId);
                                _progressMessages.TryRemove(uniqueKey, out _);
                            }
                            else
                            {
                                await discordClient.ModifyMessageAsync(previousMessageId, x =>
                                {
                                    x.Embeds = new[] { claimEmbed };
                                });
                            }
                        }
                        catch (Exception ex)
                        {
                            LogSanitized("Discord", ex, null);
                        }
                    }

                    // 3. Set newly created message as active tracking message for this campaign
                    if (newMsgId != 0 && !isLastDrop)
                    {
                        _progressMessages[uniqueKey] = newMsgId;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            LogSanitized("Discord", ex, null);
        }
        finally
        {
            _discordGate.Release();
        }

        // Condensed mode only reports the final drop of a campaign; intermediate claims stay
        // Discord-progress-only and do not fan out to external channels or local tray events.
        // Code rewards are always notifiable and bypass this suppression.
        if (useCondensedNotifications && !isLastDrop)
        {
            return;
        }

        var title = $"{user.Login} claimed {itemName}";
        var message = code != null
            ? $"{itemName} claimed for {campaignName} ({gameName}). Code: {code}"
            : $"{itemName} claimed for {campaignName} ({gameName})";
        await SendExternalChannelsAsync(user, "claim", title, message, code, null, $"🎉 {user.Login} claimed {itemName}");
        RaiseNotification(title, message);
    }

    public async Task SendNewCampaignNotification(
        BotUser user,
        string campaignName,
        string gameName,
        string? campaignId = null,
        string? campaignUrl = null)
    {
        var settings = _botSettings.CurrentValue;
        if (!ShouldSendEvent(settings, NotificationEventType.NewCampaign))
        {
            return;
        }

        // Do not record the campaign as sent when there is nowhere to deliver it; once a channel
        // is configured later the campaign can still be announced.
        if (!HasConfiguredChannels(settings))
        {
            return;
        }

        var campaignKey = string.IsNullOrWhiteSpace(campaignId) ? campaignName : campaignId;
        var dedupeKey = BuildNewCampaignDedupeKey(user.Login, campaignKey);
        if (!_dedupeStore.ShouldSend(dedupeKey, NewCampaignDedupeTtl))
        {
            return;
        }

        var (color, platformName) = GetPlatformData(user);
        var discordTitle = $"{user.Login} - New campaign: {campaignName}";
        var genericTitle = $"New campaign: {campaignName}";
        var message = $"New campaign available for {gameName}: {campaignName}";

        try
        {
            var embedBuilder = new EmbedBuilder()
                .WithAuthor("TwitchDropsBot")
                .WithTitle(discordTitle)
                .WithDescription($"A new campaign is available for **{gameName}**!")
                .WithColor(color)
                .WithFooter(platformName)
                .WithCurrentTimestamp();

            if (IsValidHttpUrl(campaignUrl))
            {
                embedBuilder.WithUrl(campaignUrl);
            }

            await SendDiscordEmbedAsync(embedBuilder.Build(), null);
        }
        catch (Exception ex)
        {
            LogSanitized("Discord", ex, null);
        }

        await SendExternalChannelsAsync(user, "new_campaign", genericTitle, message, null, campaignUrl);
        RaiseNotification(genericTitle, message);
    }

    public async Task SendAuthNotification(BotUser user, string message)
    {
        var settings = _botSettings.CurrentValue;
        if (!ShouldSendEvent(settings, NotificationEventType.Auth))
        {
            return;
        }

        var dedupeKey = BuildAuthDedupeKey(user.Login);
        if (!_dedupeStore.ShouldSend(dedupeKey, AuthDedupeTtl))
        {
            return;
        }

        var (color, platformName) = GetPlatformData(user);
        var title = $"{user.Login} AUTH REQUIRED";

        try
        {
            var embed = new EmbedBuilder()
                .WithAuthor("TwitchDropsBot")
                .WithTitle(title)
                .WithDescription(message)
                .WithColor(color)
                .WithFooter(platformName)
                .Build();
            await SendDiscordEmbedAsync(embed, null);
        }
        catch (Exception ex)
        {
            LogSanitized("Discord", ex, null);
        }

        await SendExternalChannelsAsync(user, "auth", "AUTH REQUIRED", message, null, null, title);
        RaiseNotification(title, message);
    }

    public async Task SendStallNotification(BotUser user, string campaignId, string campaignName, string message)
    {
        var settings = _botSettings.CurrentValue;
        if (!ShouldSendEvent(settings, NotificationEventType.Stall))
        {
            return;
        }

        var campaignKey = string.IsNullOrWhiteSpace(campaignId) ? campaignName : campaignId;
        var dedupeKey = BuildStallDedupeKey(user.Login, campaignKey);
        if (!_dedupeStore.ShouldSend(dedupeKey, StallDedupeTtl))
        {
            return;
        }

        var (color, platformName) = GetPlatformData(user);
        var discordTitle = $"{user.Login} WATCH STALLED";
        var genericTitle = $"WATCH STALLED: {campaignName}";

        try
        {
            var embed = new EmbedBuilder()
                .WithAuthor("TwitchDropsBot")
                .WithTitle(discordTitle)
                .WithDescription(message)
                .WithColor(color)
                .WithFooter($"{platformName} • {campaignName}")
                .Build();
            await SendDiscordEmbedAsync(embed, null);
        }
        catch (Exception ex)
        {
            LogSanitized("Discord", ex, null);
        }

        await SendExternalChannelsAsync(user, "stall", genericTitle, message, null, null, discordTitle);
        RaiseNotification(genericTitle, message);
    }

    public async Task SendOrUpdateProgressNotification(
        BotUser user,
        string gameName,
        string campaignName,
        string itemImage,
        List<DropProgressInfo> drops,
        string uniqueKey)
    {
        var settings = _botSettings.CurrentValue;
        var descriptionBuilder = new StringBuilder();
        descriptionBuilder.AppendLine($"**Campaign**: {campaignName}\n");

        foreach (var drop in drops)
        {
            if (drop.RequiredProgress <= 0 && !drop.IsClaimed)
            {
                descriptionBuilder.AppendLine($"**{drop.Name}** (🔒 Not watchable)");
                descriptionBuilder.AppendLine($"░░░░░░░░░░\n");
                continue;
            }

            var percentage = drop.RequiredProgress > 0 ? (drop.CurrentProgress / drop.RequiredProgress) : (drop.IsClaimed ? 1.0 : 0.0);
            var filledCount = Math.Clamp((int)Math.Round(percentage * 10), 0, 10);
            var progressBar = string.Concat(Enumerable.Repeat("█", filledCount)) +
                              string.Concat(Enumerable.Repeat("░", 10 - filledCount));

            var statusStr = drop.IsClaimed
                ? "✅ Claimed"
                : (drop.IsActive ? $"⚡ In progress (`{percentage:P0}`)" : "⏳ Waiting");

            var displayProgress = Math.Min(drop.CurrentProgress, drop.RequiredProgress);
            descriptionBuilder.AppendLine($"**{drop.Name}** ({statusStr})");
            descriptionBuilder.AppendLine($"{progressBar} `{displayProgress:F0}/{(drop.RequiredProgress > 0 ? drop.RequiredProgress.ToString("F0") : "0")} min`\n");
        }

        var isCompleted = drops.Count > 0 && drops.All(d => d.IsClaimed);
        var title = isCompleted ? $"{user.Login} - {gameName} ✅ Completed" : $"{user.Login} - watching {gameName}";

        var (color, platformName) = GetPlatformData(user);
        var embedBuilder = new EmbedBuilder()
            .WithTitle(title)
            .WithDescription(descriptionBuilder.ToString())
            .WithColor(color)
            .WithAuthor("TwitchDropsBot")
            .WithCurrentTimestamp();

        // Use the image of the drop currently being farmed if available
        var activeDrop = drops.FirstOrDefault(d => d.IsActive);
        var activeDropImage = !string.IsNullOrEmpty(activeDrop?.ImageUrl) ? activeDrop.ImageUrl : itemImage;
        var normalizedImage = NormalizeImageUrl(activeDropImage, platformName);

        if (!string.IsNullOrEmpty(normalizedImage))
        {
            embedBuilder.WithThumbnailUrl(normalizedImage);
        }

        var embed = embedBuilder.Build();

        await _discordGate.WaitAsync();
        try
        {
            var discordClient = GetDiscordClientLocked();
            if (discordClient is null)
            {
                return;
            }

            if (_progressMessages.TryGetValue(uniqueKey, out var messageId))
            {
                try
                {
                    await discordClient.ModifyMessageAsync(messageId, x =>
                    {
                        x.Embeds = new[] { embed };
                    });
                    return;
                }
                catch (Exception ex)
                {
                    LogSanitized("Discord", ex, null);
                    _progressMessages.TryRemove(uniqueKey, out _);
                }
            }

            try
            {
                var newId = await discordClient.SendMessageAsync(
                    embeds: new[] { embed },
                    avatarUrl: !string.IsNullOrEmpty(normalizedImage) ? normalizedImage : null);

                _progressMessages[uniqueKey] = newId;
            }
            catch (Exception ex)
            {
                LogSanitized("Discord", ex, null);
            }
        }
        finally
        {
            _discordGate.Release();
        }
    }

    public async Task<NotificationTestResult> SendTestAsync(BotSettings? settings = null, CancellationToken cancellationToken = default)
    {
        var effective = settings ?? _botSettings.CurrentValue ?? new BotSettings();
        var channels = new List<NotificationChannelResult>();
        const string title = "TwitchDropsBot test notification";
        const string message = "Test notification from TwitchDropsBot. If you see this, notifications are configured correctly.";

        var discordUrl = effective.WebhookURL?.Trim();
        if (!string.IsNullOrEmpty(discordUrl))
        {
            if (!IsValidHttpUrl(discordUrl))
            {
                channels.Add(new NotificationChannelResult("Discord", false, "Invalid Discord webhook URL."));
            }
            else
            {
                DiscordWebhookClient? client = null;
                try
                {
                    client = new DiscordWebhookClient(discordUrl);
                    var embed = new EmbedBuilder()
                        .WithAuthor("TwitchDropsBot")
                        .WithTitle(title)
                        .WithDescription(message)
                        .WithColor(new Color(0xA970FF))
                        .WithCurrentTimestamp()
                        .Build();
                    await client.SendMessageAsync(embeds: new[] { embed });
                    channels.Add(new NotificationChannelResult("Discord", true));
                }
                catch (Exception ex)
                {
                    LogSanitized("Discord", ex, null);
                    channels.Add(new NotificationChannelResult("Discord", false, DescribeSanitizedError(ex)));
                }
                finally
                {
                    try
                    {
                        client?.Dispose();
                    }
                    catch
                    {
                        // Best effort cleanup.
                    }
                }
            }
        }

        var telegramToken = effective.TelegramBotToken?.Trim();
        var telegramChatId = effective.TelegramChatId?.Trim();
        if (!string.IsNullOrEmpty(telegramToken) || !string.IsNullOrEmpty(telegramChatId))
        {
            if (string.IsNullOrEmpty(telegramToken))
            {
                channels.Add(new NotificationChannelResult("Telegram", false, "Telegram bot token is missing."));
            }
            else if (string.IsNullOrEmpty(telegramChatId))
            {
                channels.Add(new NotificationChannelResult("Telegram", false, "Telegram chat ID is missing."));
            }
            else
            {
                var (success, error) = await TrySendTelegramAsync(
                    effective,
                    BuildTelegramText(title, message),
                    cancellationToken);
                channels.Add(new NotificationChannelResult("Telegram", success, error));
            }
        }

        var genericUrl = effective.GenericWebhookUrl?.Trim();
        if (!string.IsNullOrEmpty(genericUrl))
        {
            var (success, error) = await TrySendGenericWebhookAsync(
                effective,
                "test",
                "test",
                title,
                message,
                null,
                null,
                cancellationToken);
            channels.Add(new NotificationChannelResult("Generic", success, error));
        }

        if (channels.Count == 0)
        {
            return new NotificationTestResult(false, "No notification channels configured.", channels);
        }

        var failed = channels.Where(channel => !channel.Success).ToList();
        if (failed.Count == 0)
        {
            return new NotificationTestResult(
                true,
                $"Test notification sent to: {string.Join(", ", channels.Select(channel => channel.Channel))}.",
                channels);
        }

        return new NotificationTestResult(
            false,
            $"Test notification failed for: {string.Join(", ", failed.Select(channel => channel.Channel))}.",
            channels);
    }

    private async Task SendExternalChannelsAsync(
        BotUser user,
        string eventType,
        string genericTitle,
        string message,
        string? code,
        string? url,
        string? telegramTitle = null)
    {
        var settings = _botSettings.CurrentValue;
        var telegramToken = settings.TelegramBotToken?.Trim();
        var telegramChatId = settings.TelegramChatId?.Trim();
        if (!string.IsNullOrEmpty(telegramToken) && !string.IsNullOrEmpty(telegramChatId))
        {
            await TrySendTelegramAsync(
                settings,
                BuildTelegramText(telegramTitle ?? genericTitle, message),
                CancellationToken.None);
        }

        if (!string.IsNullOrWhiteSpace(settings.GenericWebhookUrl))
        {
            await TrySendGenericWebhookAsync(
                settings,
                NormalizeLogin(user.Login),
                eventType,
                genericTitle,
                message,
                code,
                url,
                CancellationToken.None);
        }
    }

    private async Task<(bool Success, string? Error)> TrySendTelegramAsync(
        BotSettings settings,
        string text,
        CancellationToken cancellationToken)
    {
        var token = settings.TelegramBotToken?.Trim();
        var chatId = settings.TelegramChatId?.Trim();
        if (string.IsNullOrEmpty(token) || string.IsNullOrEmpty(chatId))
        {
            return (false, "Telegram is not configured.");
        }

        try
        {
            var url = $"https://api.telegram.org/bot{token}/sendMessage";
            using var request = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(BuildTelegramPayload(chatId, text), Encoding.UTF8, "application/json")
            };
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(HttpRequestTimeout);
            using var response = await _httpClient.SendAsync(request, timeoutCts.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                LogSanitized("Telegram", null, response.StatusCode);
                return (false, $"HTTP {(int)response.StatusCode}");
            }

            return (true, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            LogSanitized("Telegram", ex, null);
            return (false, DescribeSanitizedError(ex));
        }
    }

    private async Task<(bool Success, string? Error)> TrySendGenericWebhookAsync(
        BotSettings settings,
        string account,
        string eventType,
        string title,
        string message,
        string? code,
        string? url,
        CancellationToken cancellationToken)
    {
        var rawUrl = settings.GenericWebhookUrl?.Trim();
        if (string.IsNullOrEmpty(rawUrl))
        {
            return (false, "Webhook URL is not configured.");
        }

        if (!IsValidHttpUrl(rawUrl))
        {
            _logger?.LogWarning("Generic notification failed: invalid webhook URL.");
            return (false, "Invalid webhook URL.");
        }

        try
        {
            var payload = BuildGenericWebhookPayload(account, eventType, title, message, code, url);
            using var request = new HttpRequestMessage(HttpMethod.Post, rawUrl)
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            };
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(HttpRequestTimeout);
            using var response = await _httpClient.SendAsync(request, timeoutCts.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                LogSanitized("Generic", null, response.StatusCode);
                return (false, $"HTTP {(int)response.StatusCode}");
            }

            return (true, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            LogSanitized("Generic", ex, null);
            return (false, DescribeSanitizedError(ex));
        }
    }

    private async Task SendDiscordEmbedAsync(Embed embed, string? avatar)
    {
        await _discordGate.WaitAsync();
        try
        {
            var client = GetDiscordClientLocked();
            if (client is null)
            {
                return;
            }

            try
            {
                await client.SendMessageAsync(
                    embeds: new[] { embed },
                    avatarUrl: !string.IsNullOrEmpty(avatar) ? avatar : null);
            }
            catch (Exception ex)
            {
                LogSanitized("Discord", ex, null);
            }
        }
        finally
        {
            _discordGate.Release();
        }
    }

    private DiscordWebhookClient? GetDiscordClientLocked()
    {
        var url = _botSettings.CurrentValue.WebhookURL?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(url))
        {
            DisposeDiscordClientLocked();
            return null;
        }

        if (_discordWebhookClient is not null &&
            string.Equals(_discordWebhookUrl, url, StringComparison.Ordinal))
        {
            return _discordWebhookClient;
        }

        DisposeDiscordClientLocked();
        try
        {
            _discordWebhookClient = new DiscordWebhookClient(url);
            _discordWebhookUrl = url;
            _progressMessages.Clear();
            return _discordWebhookClient;
        }
        catch (Exception ex)
        {
            LogSanitized("Discord", ex, null);
            _discordWebhookClient = null;
            _discordWebhookUrl = null;
            return null;
        }
    }

    private void DisposeDiscordClientLocked()
    {
        var client = _discordWebhookClient;
        _discordWebhookClient = null;
        _discordWebhookUrl = null;
        _progressMessages.Clear();

        if (client is null)
        {
            return;
        }

        try
        {
            client.Dispose();
        }
        catch (Exception ex)
        {
            LogSanitized("Discord", ex, null);
        }
    }

    private void RaiseNotification(string title, string message)
    {
        var handlers = NotificationRaised;
        if (handlers is null)
        {
            return;
        }

        foreach (var handler in handlers.GetInvocationList())
        {
            try
            {
                ((Action<string, string>)handler)(title, message);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning("NotificationRaised subscriber failed ({ErrorType}).", ex.GetType().Name);
            }
        }
    }

    private void LogSanitized(string channel, Exception? exception, HttpStatusCode? statusCode)
    {
        if (_logger is null)
        {
            return;
        }

        if (statusCode.HasValue)
        {
            _logger.LogWarning("{Channel} notification failed with HTTP {StatusCode}.", channel, (int)statusCode.Value);
            return;
        }

        _logger.LogWarning(
            "{Channel} notification failed ({ErrorType}).",
            channel,
            exception?.GetType().Name ?? "Unknown");
    }

    private static string DescribeSanitizedError(Exception exception)
    {
        return $"Request failed ({exception.GetType().Name})";
    }

    private static string BuildTelegramText(string title, string message)
    {
        var trimmedTitle = title?.Trim() ?? string.Empty;
        var trimmedMessage = message?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(trimmedTitle))
        {
            return trimmedMessage;
        }

        if (string.IsNullOrEmpty(trimmedMessage) ||
            string.Equals(trimmedTitle, trimmedMessage, StringComparison.Ordinal))
        {
            return trimmedTitle;
        }

        return $"{trimmedTitle}\n{trimmedMessage}";
    }

    private static bool IsValidHttpUrl(string? value)
    {
        return !string.IsNullOrWhiteSpace(value) &&
               Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri) &&
               (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
    }

    private string NormalizeImageUrl(string? url, string platformName)
    {
        if (string.IsNullOrWhiteSpace(url)) return string.Empty;

        // If it already has a protocol, return as is
        if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            return url;
        }

        if (platformName == "Kick")
        {
            var trimmedUrl = url.TrimStart('/');
            return $"https://ext.cdn.kick.com/{trimmedUrl}";
        }

        // Try parsing as absolute, if not it's invalid
        if (!Uri.IsWellFormedUriString(url, UriKind.Absolute))
        {
            return string.Empty;
        }

        return url;
    }

    private (Color, string) GetPlatformData(BotUser user) => user switch
    {
        TwitchUser => (new Color(0xA970FF), "Twitch"),
        KickUser => (new Color(0x53FC18), "Kick"),
        _ => (new Color(0xFFFFFF), "Unknown")
    };

    private static string NormalizeLogin(string? login)
    {
        return (login ?? string.Empty).Trim().ToLowerInvariant();
    }

    private static string NormalizePart(string? value)
    {
        return (value ?? string.Empty).Trim();
    }

    private static DateTime NormalizeUtc(DateTime value)
    {
        return value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
        };
    }
}

public class DropProgressInfo
{
    public string Name { get; set; } = string.Empty;
    public double CurrentProgress { get; set; }
    public double RequiredProgress { get; set; }
    public bool IsClaimed { get; set; }
    public bool IsActive { get; set; }
    public string? ImageUrl { get; set; }
}
