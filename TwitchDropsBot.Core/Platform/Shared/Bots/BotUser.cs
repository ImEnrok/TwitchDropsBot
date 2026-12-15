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
        FavouriteGames = settings.FavouriteGames.Count > 0 
            ? settings.FavouriteGames 
            : BotSettings.CurrentValue.FavouriteGames;

        AvoidGames = settings.AvoidGames.Count > 0 
            ? settings.AvoidGames 
            : BotSettings.CurrentValue.AvoidGames;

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