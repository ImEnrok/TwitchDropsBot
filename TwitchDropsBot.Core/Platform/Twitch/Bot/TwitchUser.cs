using System.Collections.Concurrent;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Serilog;
using TwitchDropsBot.Core.Platform.Kick.WatchManager;
using TwitchDropsBot.Core.Platform.Shared.Bots;
using TwitchDropsBot.Core.Platform.Shared.Factories.Bot;
using TwitchDropsBot.Core.Platform.Shared.Serilog;
using TwitchDropsBot.Core.Platform.Shared.Services;
using TwitchDropsBot.Core.Platform.Shared.Settings;
using TwitchDropsBot.Core.Platform.Shared.WatchManager;
using TwitchDropsBot.Core.Platform.Twitch.Factories.WatchManager;
using TwitchDropsBot.Core.Platform.Twitch.Models;
using TwitchDropsBot.Core.Platform.Twitch.Models.Abstractions;
using TwitchDropsBot.Core.Platform.Twitch.Repository;
using TwitchDropsBot.Core.Platform.Twitch.Repository.Factory;
using TwitchDropsBot.Core.Platform.Twitch.Settings;
using TwitchDropsBot.Core.Platform.Twitch.WatchManager;
using ILogger = Microsoft.Extensions.Logging.ILogger;
using WatchBrowser = TwitchDropsBot.Core.Platform.Twitch.WatchManager.WatchBrowser;
using WatchRequest = TwitchDropsBot.Core.Platform.Twitch.WatchManager.WatchRequest;

namespace TwitchDropsBot.Core.Platform.Twitch.Bot;

public class TwitchUser : BotUser
{
    private static readonly TimeSpan RunStopTimeout = TimeSpan.FromSeconds(5);

    private readonly SemaphoreSlim _lifecycleLock = new(1, 1);
    private readonly object _stateLock = new();
    private TwitchBot _baseBot;
    private Task? _runTask;
    private CancellationTokenSource? _pendingRestartCts;

    private InventoryRefreshResult? _refreshInventoryResult;
    public InventoryRefreshResult? RefreshInventoryResult
    {
        get => _refreshInventoryResult;
        private set
        {
            if (_refreshInventoryResult != value)
            {
                _refreshInventoryResult = value;
                OnPropertyChanged();
            }
        }
    }

    public string ClientSecret { get; set; }
    public string UniqueId { get; set; }
    public TwitchGqlRepository TwitchRepository { get; set; }
    private AbstractCampaign? _currentCampaign;
    public AbstractCampaign? CurrentCampaign
    {
        get => _currentCampaign;
        set
        {
            if (_currentCampaign != value)
            {
                _currentCampaign = value;
                OnPropertyChanged();
            }
        }
    }

    private TimeBasedDrop? _currentTimeBasedDrop;
    public TimeBasedDrop? CurrentTimeBasedDrop
    {
        get => _currentTimeBasedDrop;
        set
        {
            if (_currentTimeBasedDrop != value)
            {
                _currentTimeBasedDrop = value;
                OnPropertyChanged();
            }
        }
    }

    private User? _currentBroadcaster;
    public User? CurrentBroadcaster
    {
        get => _currentBroadcaster;
        set
        {
            if (_currentBroadcaster != value)
            {
                _currentBroadcaster = value;
                OnPropertyChanged();
            }
        }
    }

    private int? _currentMinutesWatched;
    public int? CurrentMinutesWatched
    {
        get => _currentMinutesWatched;
        set
        {
            if (_currentMinutesWatched != value)
            {
                _currentMinutesWatched = value;
                OnPropertyChanged();
            }
        }
    }

    private int? _requiredMinutesWatched;
    public int? RequiredMinutesWatched
    {
        get => _requiredMinutesWatched;
        set
        {
            if (_requiredMinutesWatched != value)
            {
                _requiredMinutesWatched = value;
                OnPropertyChanged();
            }
        }
    }
    
    private DropCurrentSession? _currentDropCurrentSession;
    public DropCurrentSession? CurrentDropCurrentSession
    {
        get => _currentDropCurrentSession;
        set
        {
            if (_currentDropCurrentSession != value)
            {
                _currentDropCurrentSession = value;
                OnPropertyChanged();
            }
        }
    }

    private Inventory? _inventory;
    public Inventory? Inventory
    {
        get => _inventory;
        set
        {
            if (_inventory != value)
            {
                _inventory = value;
                OnPropertyChanged();
            }
        }
    }

    private string? _profileImageUrl;
    public string? ProfileImageUrl
    {
        get => _profileImageUrl;
        set
        {
            if (_profileImageUrl != value)
            {
                _profileImageUrl = value;
                OnPropertyChanged();
            }
        }
    }
    
    public ConcurrentDictionary<string, CampaignNote> CampaignNotes { get; } = new(StringComparer.Ordinal);

    private IReadOnlyList<AbstractCampaign> _availableCampaigns = Array.Empty<AbstractCampaign>();
    public IReadOnlyList<AbstractCampaign> AvailableCampaigns
    {
        get => _availableCampaigns;
        set
        {
            if (!ReferenceEquals(_availableCampaigns, value))
            {
                _availableCampaigns = value ?? Array.Empty<AbstractCampaign>();
                OnPropertyChanged();
            }
        }
    }

    private DateTime? _availableCampaignsUpdatedAt;
    public DateTime? AvailableCampaignsUpdatedAt
    {
        get => _availableCampaignsUpdatedAt;
        set
        {
            if (_availableCampaignsUpdatedAt != value)
            {
                _availableCampaignsUpdatedAt = value;
                OnPropertyChanged();
            }
        }
    }

    private string? _checkingCampaign;
    public string? CheckingCampaign
    {
        get => _checkingCampaign;
        set
        {
            if (_checkingCampaign != value)
            {
                _checkingCampaign = value;
                OnPropertyChanged();
            }
        }
    }

    private IReadOnlyList<DropProgressInfo> _currentDropsProgress = Array.Empty<DropProgressInfo>();
    public IReadOnlyList<DropProgressInfo> CurrentDropsProgress
    {
        get => _currentDropsProgress;
        set
        {
            if (!ReferenceEquals(_currentDropsProgress, value))
            {
                _currentDropsProgress = value ?? Array.Empty<DropProgressInfo>();
                OnPropertyChanged();
            }
        }
    }

    public void NoteCampaign(AbstractCampaign? campaign, CampaignNoteKind kind, string? detail = null)
    {
        if (campaign is null)
        {
            return;
        }

        var key = !string.IsNullOrWhiteSpace(campaign.Id)
            ? campaign.Id.Trim()
            : (campaign.Name ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(key))
        {
            return;
        }

        CampaignNotes[key] = new CampaignNote(kind, DateTime.UtcNow, detail);
        OnPropertyChanged(nameof(CampaignNotes));
    }

    public CampaignNote? GetCampaignNote(string? campaignId)
    {
        if (string.IsNullOrWhiteSpace(campaignId))
        {
            return null;
        }

        return CampaignNotes.TryGetValue(campaignId.Trim(), out var note) ? note : null;
    }

    private void ClearCampaignState(bool clearNotes)
    {
        if (clearNotes && !CampaignNotes.IsEmpty)
        {
            CampaignNotes.Clear();
            OnPropertyChanged(nameof(CampaignNotes));
        }

        CheckingCampaign = null;
        CurrentDropsProgress = Array.Empty<DropProgressInfo>();
        AvailableCampaigns = Array.Empty<AbstractCampaign>();
        AvailableCampaignsUpdatedAt = null;
    }

    /// <summary>
    /// Resets per-cycle campaign selection state and notes when a new bot cycle starts.
    /// Notes from the previous cycle stay visible while the bot is idle between cycles.
    /// </summary>
    public void BeginCycle()
    {
        ClearCampaignState(clearNotes: true);
    }

    public ITwitchWatchManager WatchManager { get; }

    public TwitchUser(
        TwitchUserSettings settings,
        IOptionsMonitor<BotSettings> BotSettings,
        ILogger logger,
        ITwitchRepositoryFactory repositoryFactory,
        ITwitchWatchManagerFactory factory,
        BotFactory botFactory,
        UISink? uiSink = null
        ) : base(settings, BotSettings, logger, uiSink)
    {
        ClientSecret = settings.ClientSecret;
        UniqueId = settings.UniqueId;
        OnlyConnectedAccounts = BotSettings.CurrentValue.TwitchSettings.OnlyConnectedAccounts;

        TwitchRepository = repositoryFactory.Create(this, logger);
        WatchManager = factory.Create(this);
        
        Logger.LogInformation($"WatchManager set to: {WatchManager.GetType().Name}");

        _baseBot = botFactory.CreateTwitchBot(this, logger);
    }

    public override async Task StartBot()
    {
        Task runTask;

        await _lifecycleLock.WaitAsync();
        try
        {
            lock (_stateLock)
            {
                if (_runTask is { IsCompleted: false })
                {
                    runTask = _runTask;
                }
                else
                {
                    if (CancellationTokenSource is null || CancellationTokenSource.IsCancellationRequested)
                    {
                        CancellationTokenSource = new CancellationTokenSource();
                    }

                    _runTask = RunBotLoopAsync();
                    runTask = _runTask;
                }
            }
        }
        finally
        {
            _lifecycleLock.Release();
        }

        await runTask;
    }

    /// <summary>
    /// Stops the current run and starts a fresh one with a new cancellation token.
    /// Never lets two bot loops run at the same time, and does not expose the fresh token
    /// until the previous run has fully completed so in-flight repository calls keep observing cancellation.
    /// </summary>
    public async Task ReloadAsync()
    {
        await _lifecycleLock.WaitAsync();
        try
        {
            Task? previousRun;
            lock (_stateLock)
            {
                previousRun = _runTask;
                CancelTokenSource(CancellationTokenSource);
                var pending = _pendingRestartCts;
                _pendingRestartCts = null;
                CancelTokenSource(pending);
            }

            if (previousRun is { IsCompleted: false })
            {
                await Task.WhenAny(previousRun, Task.Delay(RunStopTimeout));
            }

            lock (_stateLock)
            {
                var freshCts = new CancellationTokenSource();
                if (previousRun is { IsCompleted: false })
                {
                    // Keep BotUser.CancellationTokenSource bound to the old cancelled token until the
                    // previous run exits; RestartAfterPreviousAsync then exposes freshCts for the new loop.
                    _pendingRestartCts = freshCts;
                    _runTask = RestartAfterPreviousAsync(previousRun, freshCts);
                }
                else
                {
                    CancellationTokenSource = freshCts;
                    ClearCurrentState();
                    _runTask = RunBotLoopAsync();
                }
            }
        }
        finally
        {
            _lifecycleLock.Release();
        }
    }

    /// <summary>
    /// Cancels the current run (and any pending deferred restart) and waits a bounded amount of time for it to finish.
    /// </summary>
    public async Task StopAsync()
    {
        await _lifecycleLock.WaitAsync();
        try
        {
            Task? runTask;
            lock (_stateLock)
            {
                CancelTokenSource(CancellationTokenSource);
                var pending = _pendingRestartCts;
                _pendingRestartCts = null;
                CancelTokenSource(pending);
                runTask = _runTask;
            }

            if (runTask is { IsCompleted: false })
            {
                await Task.WhenAny(runTask, Task.Delay(RunStopTimeout));
            }

            lock (_stateLock)
            {
                if (_runTask is null || _runTask.IsCompleted)
                {
                    Status = BotStatus.Idle;
                }
            }
        }
        finally
        {
            _lifecycleLock.Release();
        }
    }

    private static void CancelTokenSource(CancellationTokenSource? cts)
    {
        if (cts is null)
        {
            return;
        }

        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Already disposed during shutdown; nothing to cancel.
        }
    }

    private void ClearCurrentState()
    {
        Status = BotStatus.Idle;
        StatusMessage = null;
        LastError = null;
        LastErrorAt = null;
        IdleReason = BotIdleReason.None;
        NextCycleAt = null;
        RetryAtUtc = null;
        CurrentCampaign = null;
        CurrentTimeBasedDrop = null;
        CurrentBroadcaster = null;
        CurrentDropCurrentSession = null;
        CurrentMinutesWatched = null;
        RequiredMinutesWatched = null;
        ClearCampaignState(clearNotes: true);
    }

    private async Task RunBotLoopAsync()
    {
        try
        {
            await _baseBot.StartBot();
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Twitch bot loop terminated unexpectedly for {Login}", Login);
        }
    }

    private async Task RestartAfterPreviousAsync(Task previousRun, CancellationTokenSource freshCts)
    {
        try
        {
            await previousRun.ConfigureAwait(false);
        }
        catch
        {
            // The previous loop logs its own errors.
        }

        Task newRun;
        lock (_stateLock)
        {
            if (freshCts.IsCancellationRequested || !ReferenceEquals(_pendingRestartCts, freshCts))
            {
                return;
            }

            _pendingRestartCts = null;
            CancellationTokenSource = freshCts;
            ClearCurrentState();
            newRun = RunBotLoopAsync();
            _runTask = newRun;
        }

        await newRun.ConfigureAwait(false);
    }

    public async Task<InventoryRefreshResult> RefreshInventoryAsync(bool claimRewards = false)
    {
        var result = await _baseBot.RefreshInventoryAsync(claimRewards);
        RefreshInventoryResult = result;
        return result;
    }

    public override void Close()
    {
        WatchManager.Close();
        Status = BotStatus.Idle;
        CurrentCampaign = null;
        CurrentTimeBasedDrop = null;
        CurrentBroadcaster = null;
        CurrentDropCurrentSession = null;
        CurrentMinutesWatched = null;
        RequiredMinutesWatched = null;
        // Keep the last cycle's campaign notes so skipped-campaign reasons remain visible while idle;
        // they are cleared by BeginCycle when the next cycle starts or by Reload/ClearCurrentState.
        ClearCampaignState(clearNotes: false);
    }
}