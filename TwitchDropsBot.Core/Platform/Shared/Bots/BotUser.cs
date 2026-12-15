using System.ComponentModel;
using System.Runtime.CompilerServices;
using Discord;
using Discord.Webhook;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Serilog;
using TwitchDropsBot.Core.Platform.Shared.Serilog;
using TwitchDropsBot.Core.Platform.Shared.Services;
using TwitchDropsBot.Core.Platform.Shared.Settings;
using TwitchDropsBot.Core.Platform.Twitch.Bot;
using ILogger = Microsoft.Extensions.Logging.ILogger;

namespace TwitchDropsBot.Core.Platform.Shared.Bots;

public abstract class BotUser : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string propertyName = null!)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    public UISink UISink { get; set; }
    public string Login { get; set; }
    public string Id { get; set; }
    public List<string> FavouriteGames { get; set; }
    public List<string> AvoidGames { get; set; }
    public bool OnlyFavouriteGames { get; set; }
    public bool OnlyConnectedAccounts { get; set; }

    private BotStatus _status;
    public BotStatus Status
    {
        get => _status;
        set
        {
            if (_status != value)
            {
                _status = value;
                OnPropertyChanged();
            }
        }
    }

    private string? _statusMessage;
    public string? StatusMessage
    {
        get => _statusMessage;
        set
        {
            if (_statusMessage != value)
            {
                _statusMessage = value;
                OnPropertyChanged();
            }
        }
    }

    private string? _lastError;
    public string? LastError
    {
        get => _lastError;
        set
        {
            if (_lastError != value)
            {
                _lastError = value;
                OnPropertyChanged();
            }
        }
    }

    private DateTime? _retryAtUtc;
    public DateTime? RetryAtUtc
    {
        get => _retryAtUtc;
        set
        {
            if (_retryAtUtc != value)
            {
                _retryAtUtc = value;
                OnPropertyChanged();
            }
        }
    }

    private BotIdleReason _idleReason;
    public BotIdleReason IdleReason
    {
        get => _idleReason;
        set
        {
            if (_idleReason != value)
            {
                _idleReason = value;
                OnPropertyChanged();
            }
        }
    }

    private DateTime? _nextCycleAt;
    public DateTime? NextCycleAt
    {
        get => _nextCycleAt;
        set
        {
            if (_nextCycleAt != value)
            {
                _nextCycleAt = value;
                OnPropertyChanged();
            }
        }
    }

    private DateTime? _lastErrorAt;
    public DateTime? LastErrorAt
    {
        get => _lastErrorAt;
        set
        {
            if (_lastErrorAt != value)
            {
                _lastErrorAt = value;
                OnPropertyChanged();
            }
        }
    }

    private DateTime? _pausedUntilUtc;

    /// <summary>UTC instant until which farming is manually paused, or null when not manually paused.</summary>
    public DateTime? PausedUntilUtc
    {
        get => _pausedUntilUtc;
        set
        {
            if (_pausedUntilUtc != value)
            {
                _pausedUntilUtc = value;
                OnPropertyChanged();
            }
        }
    }

    private string? _pauseReason;

    public string? PauseReason
    {
        get => _pauseReason;
        set
        {
            if (_pauseReason != value)
            {
                _pauseReason = value;
                OnPropertyChanged();
            }
        }
    }

    public void PauseFor(TimeSpan duration)
    {
        PauseUntil(DateTime.UtcNow + duration);
    }

    public void PauseUntil(DateTime utc)
    {
        var untilUtc = NormalizeUtc(utc);
        if (untilUtc <= DateTime.UtcNow)
        {
            Resume();
            return;
        }

        PausedUntilUtc = untilUtc;
        PauseReason = FarmSchedule.PausedReason;
    }

    public void PauseIndefinitely()
    {
        PauseUntil(DateTime.SpecifyKind(DateTime.MaxValue, DateTimeKind.Utc));
    }

    public void Resume()
    {
        PausedUntilUtc = null;
        PauseReason = null;
    }

    public bool IsManuallyPaused(DateTime utcNow)
    {
        if (PausedUntilUtc is not { } untilUtc)
        {
            return false;
        }

        return NormalizeUtc(untilUtc) > NormalizeUtc(utcNow);
    }

    /// <summary>
    /// True when farming should currently be paused either manually or because the enabled
    /// daily schedule window is closed. <paramref name="localNow"/> is interpreted as local time.
    /// </summary>
    public bool IsPausedNow(BotSettings settings, DateTime localNow)
    {
        return GetPauseReason(settings, localNow) is not null;
    }

    /// <summary>
    /// Returns "Paused", "Outside farming window", or null when farming is allowed.
    /// </summary>
    public string? GetPauseReason(BotSettings settings, DateTime localNow)
    {
        var local = NormalizeLocal(localNow);
        var manuallyPaused = IsManuallyPaused(local.ToUniversalTime());
        return FarmSchedule.GetPauseReason(
            TimeOnly.FromDateTime(local),
            settings?.ScheduleEnabled == true,
            settings?.ScheduleStart,
            settings?.ScheduleEnd,
            manuallyPaused);
    }

    private static DateTime NormalizeUtc(DateTime value)
    {
        return value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
        };
    }

    private static DateTime NormalizeLocal(DateTime value)
    {
        return value.Kind switch
        {
            DateTimeKind.Local => value,
            DateTimeKind.Utc => value.ToLocalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Local),
        };
    }

    public ILogger Logger { get; }
    
    public CancellationTokenSource CancellationTokenSource { get; set; }
    private DiscordWebhookClient? _discordWebhookClient;

    protected BotUser(
        BaseUserSettings settings,
        IOptionsMonitor<BotSettings> BotSettings,
        ILogger logger,
        UISink? uiSink = null
        )
    {
        Login = settings.Login;
        Id = settings.Id;
        FavouriteGames = settings.FavouriteGames is { Count: > 0 }
            ? settings.FavouriteGames
            : BotSettings.CurrentValue.FavouriteGames ?? new List<string>();

        AvoidGames = settings.AvoidGames is { Count: > 0 }
            ? settings.AvoidGames
            : BotSettings.CurrentValue.AvoidGames ?? new List<string>();

        if (!string.IsNullOrEmpty(BotSettings.CurrentValue.WebhookURL))
        {
            _discordWebhookClient = new DiscordWebhookClient(BotSettings.CurrentValue.WebhookURL);
        }

        Status = BotStatus.Idle;
        OnlyFavouriteGames = BotSettings.CurrentValue.TwitchSettings.OnlyFavouriteGames;
        CancellationTokenSource = new CancellationTokenSource();
        
        Logger = logger;

        if (uiSink != null)
        {
            UISink = uiSink;
            // loggerConfig.WriteTo.Sink(uiSink);
        }
    }

    public async Task SendWebhookAsync(List<Embed> embeds, string? avatarUrl = null)
    {
        if (_discordWebhookClient == null)
        {
            Logger.LogWarning("Discord webhook client not configured");
            return;
        }

        try
        {
            foreach (var embed in embeds)
            {
                avatarUrl ??= embed.Thumbnail?.Url;
                await _discordWebhookClient.SendMessageAsync(
                    embeds: new[] { embed }, 
                    avatarUrl: avatarUrl);
            }
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Error sending Discord webhook");
        }
    }
    
    /// <summary>
    /// Requests cancellation of the current bot run without throwing if the token source was already disposed.
    /// </summary>
    public void RequestStop()
    {
        try
        {
            CancellationTokenSource?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The token source was already disposed during shutdown; there is nothing left to cancel.
        }
    }

    public abstract Task StartBot();

    public abstract void Close();
}