using System.Text.Json;
using System.Text.Json.Serialization;
using TwitchDropsBot.Core.Platform.Kick.Bot;
using TwitchDropsBot.Core.Platform.Twitch.Bot;

namespace TwitchDropsBot.Core.Platform.Shared.Bots;

public sealed class BotStatusSnapshot
{
    public DateTime Timestamp { get; init; }
    public IReadOnlyList<BotAccountStatusSnapshot> Accounts { get; init; } = Array.Empty<BotAccountStatusSnapshot>();
}

public sealed class BotAccountStatusSnapshot
{
    public string Platform { get; init; } = string.Empty;
    public string Login { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public string IdleReason { get; init; } = string.Empty;
    public string? StatusMessage { get; init; }
    public string? Game { get; init; }
    public string? Campaign { get; init; }
    public string? Drop { get; init; }
    public int? MinutesWatched { get; init; }
    public int? RequiredMinutesWatched { get; init; }
    public bool Paused { get; init; }
    public string? LastError { get; init; }
    public DateTime? RetryAt { get; init; }
    public DateTime? NextCycleAt { get; init; }
}

/// <summary>
/// Builds a secret-free status snapshot for headless monitoring. Only public account state is included;
/// tokens, secrets, webhook URLs and other configuration values are never part of the snapshot.
/// </summary>
public static class BotStatusSnapshotBuilder
{
    public const int MaxLastErrorLength = 300;

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true
    };

    public static BotStatusSnapshot Build(IEnumerable<BotUser> users, DateTime utcNow)
    {
        var accounts = new List<BotAccountStatusSnapshot>();

        if (users is not null)
        {
            foreach (var user in users)
            {
                if (user is not null)
                    accounts.Add(BuildAccount(user, utcNow));
            }
        }

        return new BotStatusSnapshot
        {
            Timestamp = utcNow.Kind == DateTimeKind.Utc ? utcNow : utcNow.ToUniversalTime(),
            Accounts = accounts
        };
    }

    public static BotAccountStatusSnapshot BuildAccount(BotUser user, DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(user);

        string? game = null;
        string? campaign = null;
        string? drop = null;
        int? minutesWatched = null;
        int? requiredMinutesWatched = null;

        if (user is TwitchUser twitch)
        {
            var currentCampaign = twitch.CurrentCampaign;
            campaign = currentCampaign?.Name;
            game = currentCampaign?.Game?.DisplayName ?? currentCampaign?.Game?.Name;
            drop = twitch.CurrentTimeBasedDrop?.Name;
            minutesWatched = twitch.CurrentMinutesWatched;
            requiredMinutesWatched = twitch.RequiredMinutesWatched;
        }
        else if (user is KickUser kick)
        {
            var currentCampaign = kick.CurrentCampaign;
            campaign = currentCampaign?.Name;
            game = currentCampaign?.Category?.Name;
            drop = kick.CurrentReward?.Name;
        }

        var utc = utcNow.Kind == DateTimeKind.Utc ? utcNow : utcNow.ToUniversalTime();

        return new BotAccountStatusSnapshot
        {
            Platform = user switch
            {
                TwitchUser => "twitch",
                KickUser => "kick",
                _ => "unknown"
            },
            Login = user.Login ?? string.Empty,
            Status = user.Status.ToString(),
            IdleReason = user.IdleReason.ToString(),
            StatusMessage = user.StatusMessage,
            Game = NullIfNullOrWhiteSpace(game),
            Campaign = NullIfNullOrWhiteSpace(campaign),
            Drop = NullIfNullOrWhiteSpace(drop),
            MinutesWatched = minutesWatched,
            RequiredMinutesWatched = requiredMinutesWatched,
            Paused = user.IsManuallyPaused(utc) || user.Status == BotStatus.Paused,
            LastError = Truncate(user.LastError, MaxLastErrorLength),
            RetryAt = user.RetryAtUtc,
            NextCycleAt = user.NextCycleAt
        };
    }

    public static string Serialize(BotStatusSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return JsonSerializer.Serialize(snapshot, SerializerOptions);
    }

    public static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value) || maxLength <= 0)
            return null;

        if (value.Length <= maxLength)
            return value;

        if (maxLength <= 3)
            return value[..maxLength];

        return value[..(maxLength - 3)] + "...";
    }

    private static string? NullIfNullOrWhiteSpace(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }
}
