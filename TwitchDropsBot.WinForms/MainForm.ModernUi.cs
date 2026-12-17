using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Microsoft.Extensions.Logging;
using Serilog.Events;
using TwitchDropsBot.Core;
using TwitchDropsBot.Core.Platform.Shared.Bots;
using TwitchDropsBot.Core.Platform.Shared.Helpers;
using TwitchDropsBot.Core.Platform.Shared.Services;
using TwitchDropsBot.Core.Platform.Shared.Settings;
using TwitchDropsBot.Core.Platform.Twitch.Bot;
using TwitchDropsBot.Core.Platform.Twitch.Models;
using TwitchDropsBot.Core.Platform.Twitch.Settings;

namespace TwitchDropsBot.WinForms
{
    public partial class MainForm
    {
        private PulseTopBar _pulseTopBar = null!;
        private PulseRail _pulseRail = null!;
        private PulseStatusBar _pulseStatusBar = null!;
        private Panel _pulseContentHost = null!;
        private PulseOverviewPage _pulseOverview = null!;
        private PulseInventoryPage _pulseInventory = null!;
        private PulseJournalPage _pulseJournal = null!;
        private PulseRewardsPage _pulseRewards = null!;
        private PulseAccountsPage _pulseAccounts = null!;
        private PulseSettingsPage _pulseSettings = null!;
        private PulseAboutPage _pulseAbout = null!;
        private System.Windows.Forms.Timer? _pulseTimer;
        private System.Windows.Forms.Timer? _pulseInventoryTimer;
        private ContextMenuStrip? _pulsePauseMenu;
        private PulseView _pulseCurrentView = PulseView.Live;
        private RewardHistoryStore? _pulseRewardStore;
        private IReadOnlyList<RewardHistoryEntry> _pulseHistory = Array.Empty<RewardHistoryEntry>();
        private PulseInventorySummary _pulseSummary = new();
        private DateTime _pulseLastInventoryRefreshUtc = DateTime.UtcNow;
        private bool _pulseRefreshing;
        private bool _pulseInitialized;
        private bool _pulseShown;
        private List<string> _pulseConfiguredLogins = new();
        private List<string> _pulseFavouriteGames = new();
        private readonly Dictionary<TwitchUser, Action<string, LogEventLevel>> _pulseLogHandlers = new();
        private UpdateInfo? _pulseUpdateInfo;
        private bool _pulseUpdateBusy;

        private void InitializeModernUi()
        {
            Controls.Clear();
            BackColor = PulseTheme.P.Window;
            ForeColor = PulseTheme.P.Text;
            Font = PulseTheme.Body;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            ClientSize = new Size(1240, 840);
            MinimumSize = new Size(1060, 720);
            StartPosition = FormStartPosition.CenterScreen;
            DoubleBuffered = true;

            _pulseRewardStore = new RewardHistoryStore();
            ReloadPulseHistory();

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                BackColor = PulseTheme.P.Window,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 68f));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 32f));

            _pulseTopBar = new PulseTopBar { Dock = DockStyle.Fill };
            root.Controls.Add(_pulseTopBar, 0, 0);

            var workspace = new Panel { Dock = DockStyle.Fill, BackColor = PulseTheme.P.Window, Margin = new Padding(0) };
            _pulseContentHost = new Panel { Dock = DockStyle.Fill, BackColor = PulseTheme.P.Window, Margin = new Padding(0) };
            _pulseRail = new PulseRail { Dock = DockStyle.Left };
            workspace.Controls.Add(_pulseContentHost);
            workspace.Controls.Add(_pulseRail);
            root.Controls.Add(workspace, 0, 1);

            _pulseStatusBar = new PulseStatusBar { Dock = DockStyle.Fill };
            root.Controls.Add(_pulseStatusBar, 0, 2);

            _pulseOverview = new PulseOverviewPage();
            _pulseInventory = new PulseInventoryPage();
            _pulseJournal = new PulseJournalPage();
            _pulseRewards = new PulseRewardsPage();
            _pulseAccounts = new PulseAccountsPage();
            _pulseSettings = new PulseSettingsPage();
            _pulseAbout = new PulseAboutPage();
            foreach (var page in new Control[] { _pulseOverview, _pulseInventory, _pulseJournal, _pulseRewards, _pulseAccounts, _pulseSettings, _pulseAbout })
            {
                page.Visible = false;
                _pulseContentHost.Controls.Add(page);
            }

            Controls.Add(root);

            // events
            _pulseTopBar.PauseMenuRequested += ShowPulsePauseMenu;
            _pulseTopBar.ResumeRequested += () => { ResumeAll(); SetTransientStatus(PulseText.T("resume")); };
            _pulseTopBar.ThemeClicked += TogglePulseTheme;
            _pulseTopBar.TrayClicked += putInTray;
            _pulseTopBar.CloseClicked += Close;
            _pulseRail.ViewSelected += view => ShowPulseView(view);

            _pulseOverview.CheckRequested += () => _ = RefreshPulseInventoriesAsync("campaigns", true);
            _pulseOverview.JournalRequested += OpenPulseJournal;
            _pulseOverview.TogglePauseAccountRequested += TogglePulseAccountPause;
            _pulseOverview.AddAccountRequested += () => _ = AddOrReloginAccountAsync();
            _pulseOverview.SettingsRequested += () => ShowPulseView(PulseView.Settings);
            _pulseOverview.OpenInventoryRequested += () => ShowPulseView(PulseView.Inventory);
            _pulseOverview.EditFavoritesRequested += OpenPulseFavoritesDialog;

            _pulseInventory.RefreshRequested += () => _ = RefreshPulseInventoriesAsync("inventory", true);

            _pulseJournal.StatusRequested += message => SetTransientStatus(message, 4);
            _pulseJournal.OpenLogsRequested += () => OpenFolder(ConfigPathHelper.GetLogsDirectory());
            _pulseJournal.DebugVisibilityChanged += show => UpdatePulseSetting("debug", show, fromJournal: true);

            _pulseRewards.ExportRequested += ExportPulseRewards;

            _pulseAccounts.AddRequested += () => _ = AddOrReloginAccountAsync();
            _pulseAccounts.JournalRequested += OpenPulseJournal;
            _pulseAccounts.ReloginRequested += login => { _ = AddOrReloginAccountAsync(); };
            _pulseAccounts.RemoveRequested += login => _ = RemovePulseAccountAsync(login);
            _pulseAccounts.EditFavoritesRequested += OpenPulseFavoritesDialog;

            _pulseSettings.ToggleRequested += (key, value) => UpdatePulseSetting(key, value);
            _pulseSettings.LanguageChanged += lang => UpdatePulseSetting("language", lang);
            _pulseSettings.TextSettingChanged += HandlePulseTextSettingChanged;
            _pulseSettings.ActionRequested += HandlePulseSettingsAction;

            _pulseAbout.ActionRequested += HandlePulseAboutAction;

            _pulseTimer = new System.Windows.Forms.Timer { Interval = 700 };
            _pulseTimer.Tick += (_, _) =>
            {
                _pulseJournal.FlushPending();
                RefreshPulseUi();
            };
            _pulseTimer.Start();

            _pulseInventoryTimer = new System.Windows.Forms.Timer { Interval = 300_000 };
            _pulseInventoryTimer.Tick += (_, _) => _ = RefreshPulseInventoriesAsync("auto", false);
            _pulseInventoryTimer.Start();

            _pulseInitialized = true;
            ShowPulseView(PulseView.Live, refresh: false);
        }

        private static string PulseL(string key, params object[] args) => PulseText.T(key, args);

        private void ReloadPulseHistory()
        {
            try
            {
                _pulseRewardStore ??= new RewardHistoryStore();
                _pulseRewardStore.Reload();
                _pulseHistory = _pulseRewardStore.GetAll();
            }
            catch
            {
                _pulseHistory = Array.Empty<RewardHistoryEntry>();
            }
        }

        private void AttachPulseUser(TwitchUser user)
        {
            try
            {
                if (!_pulseLogHandlers.ContainsKey(user) && user.UISink != null)
                {
                    var login = string.IsNullOrWhiteSpace(user.Login) ? "account" : user.Login;
                    Action<string, LogEventLevel> handler = (message, level) =>
                    {
                        try { _pulseJournal?.Enqueue(login, message, level, DateTime.Now); } catch { }
                    };
                    user.UISink.OnLogReceived += handler;
                    _pulseLogHandlers[user] = handler;
                }
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, "Unable to subscribe to user UI log");
            }
            RefreshPulseUi(force: true);
        }

        private void DetachPulseUser(TwitchUser user)
        {
            try
            {
                if (_pulseLogHandlers.Remove(user, out var handler) && user.UISink != null)
                    user.UISink.OnLogReceived -= handler;
            }
            catch
            {
            }
        }

        private void DetachAllPulseUsers()
        {
            foreach (var pair in _pulseLogHandlers.ToList())
            {
                try
                {
                    if (pair.Key.UISink != null)
                        pair.Key.UISink.OnLogReceived -= pair.Value;
                }
                catch
                {
                }
            }
            _pulseLogHandlers.Clear();
        }

        private void CleanupPulseUi()
        {
            try { _pulseTimer?.Stop(); _pulseTimer?.Dispose(); _pulseTimer = null; } catch { }
            try { _pulseInventoryTimer?.Stop(); _pulseInventoryTimer?.Dispose(); _pulseInventoryTimer = null; } catch { }
            try { _pulsePauseMenu?.Dispose(); _pulsePauseMenu = null; } catch { }
            DetachAllPulseUsers();
        }

        private PulseAccountVm BuildPulseAccountVm(TwitchUser user)
        {
            var now = DateTime.UtcNow;
            var status = user.Status;
            bool manualPause = user.IsManuallyPaused(now) && status is not (BotStatus.Error or BotStatus.AuthRequired);
            if (manualPause)
                status = BotStatus.Paused;
            // Only an active watch session (or a paused one) owns the campaign card context.
            // While seeking, seeding, idle or in error, stale campaign data from a finished cycle must not be shown.
            bool showCampaign = status is BotStatus.Watching or BotStatus.Paused;
            var campaign = showCampaign ? user.CurrentCampaign : null;
            var game = campaign?.Game?.DisplayName ?? campaign?.Game?.Name ?? string.Empty;
            var broadcaster = showCampaign ? user.CurrentBroadcaster : null;
            var channel = broadcaster?.Login ?? broadcaster?.DisplayName ?? string.Empty;
            int? current = showCampaign ? (user.CurrentMinutesWatched ?? user.CurrentDropCurrentSession?.CurrentMinutesWatched) : null;
            int? required = showCampaign ? (user.RequiredMinutesWatched ?? user.CurrentDropCurrentSession?.RequiredMinutesWatched) : null;
            string? rewardImage = null;
            try
            {
                var drop = showCampaign ? user.CurrentTimeBasedDrop : null;
                rewardImage = drop?.BenefitEdges?.FirstOrDefault()?.Benefit?.ImageAssetURL;
                if (string.IsNullOrWhiteSpace(rewardImage) && user.Inventory?.DropCampaignsInProgress != null)
                {
                    var dropName = drop?.Name;
                    foreach (var invCampaign in user.Inventory.DropCampaignsInProgress)
                    {
                        var drops = invCampaign?.TimeBasedDrops;
                        if (drops == null) continue;
                        var match = drops.FirstOrDefault(d => d != null && (d.Id == drop?.Id || (!string.IsNullOrWhiteSpace(dropName) && string.Equals(d.Name ?? d.BenefitEdges?.FirstOrDefault()?.Benefit?.Name, dropName, StringComparison.OrdinalIgnoreCase))));
                        var img = match?.BenefitEdges?.FirstOrDefault()?.Benefit?.ImageAssetURL;
                        if (!string.IsNullOrWhiteSpace(img)) { rewardImage = img; break; }
                    }
                }
            }
            catch
            {
            }
            string? gameImage = campaign?.Game?.BoxArtUrl;
            if (string.IsNullOrWhiteSpace(gameImage) && showCampaign)
            {
                try { gameImage = user.CurrentTimeBasedDrop?.GetGameImageUrl(144); } catch { }
            }
            return new PulseAccountVm
            {
                Login = user.Login ?? "account",
                Id = user.Id ?? string.Empty,
                AvatarUrl = user.ProfileImageUrl,
                Status = status,
                IdleReason = user.IdleReason,
                StatusMessage = user.StatusMessage,
                LastError = user.LastError,
                RetryAtUtc = user.RetryAtUtc,
                PausedUntilUtc = user.PausedUntilUtc,
                GameName = game,
                CampaignName = campaign?.Name ?? string.Empty,
                RewardName = showCampaign ? user.CurrentTimeBasedDrop?.Name ?? string.Empty : string.Empty,
                Channel = channel,
                GameImageUrl = gameImage,
                RewardImageUrl = rewardImage,
                CurrentMinutes = current,
                RequiredMinutes = required
            };
        }

        private PulseInventorySummary ComputePulseInventorySummary()
        {
            int campaigns = 0, drops = 0, rewards = 0;
            foreach (var user in _twitchUsers)
            {
                try
                {
                    if (user.Inventory == null) continue;
                    var items = InventoryViewBuilder.Build(user.Inventory);
                    campaigns += InventoryViewBuilder.CountCampaigns(items, InventoryViewSection.InProgress);
                    drops += InventoryViewBuilder.CountDrops(items, InventoryViewSection.InProgress);
                    rewards += items.Count(i => i.Section == InventoryViewSection.Earned);
                    if (rewards == 0)
                        rewards += items.Count(i => i.IsClaimed);
                }
                catch
                {
                }
            }
            return new PulseInventorySummary { Campaigns = campaigns, Drops = drops, Rewards = rewards };
        }

        private void RefreshPulseUi(bool force = false)
        {
            if (!_pulseInitialized || IsDisposed || Disposing)
                return;
            try
            {
                var users = _twitchUsers.ToList();
                var vms = users.Select(BuildPulseAccountVm).ToList();
                bool globallyPaused = users.Count > 0 && users.All(u => u.Status == BotStatus.Paused || u.IsManuallyPaused(DateTime.UtcNow));
                string? pausedUntilText = null;
                if (globallyPaused)
                {
                    var until = users.Where(u => u.PausedUntilUtc.HasValue).Select(u => u.PausedUntilUtc!.Value).DefaultIfEmpty().Max();
                    if (until != default)
                        pausedUntilText = until.ToLocalTime().ToString("HH:mm");
                }

                // top bar + status bar
                int watching = vms.Count(v => v.Status == BotStatus.Watching);
                int seeking = vms.Count(v => v.Status == BotStatus.Seeking);
                int attention = vms.Count(v => v.Status is BotStatus.Error or BotStatus.AuthRequired);
                PulseTopState state;
                string topText;
                if (vms.Count == 0) { state = PulseTopState.Empty; topText = PulseText.T("top.noads"); }
                else if (globallyPaused) { state = PulseTopState.Paused; topText = PulseText.T("top.paused"); }
                else if (attention > 0) { state = PulseTopState.Attention; topText = PulseText.T("top.attention", attention); }
                else if (watching > 0) { state = PulseTopState.Live; topText = PulseText.T("top.running", watching, vms.Count); }
                else if (seeking > 0) { state = PulseTopState.Seeking; topText = PulseText.T("top.seeking"); }
                else { state = PulseTopState.Idle; topText = PulseText.T("top.idle", watching, vms.Count); }
                _pulseTopBar.SetStatus(topText, state);
                _pulseTopBar.SetPaused(globallyPaused);

                _pulseSummary = ComputePulseInventorySummary();
                _pulseOverview.SetData(vms, _pulseHistory, _pulseSummary, globallyPaused, pausedUntilText, _pulseLastInventoryRefreshUtc, _pulseFavouriteGames);

                var invAccounts = users.Select(u => new PulseInventoryAccountVm
                {
                    Login = u.Login ?? "account",
                    AvatarUrl = u.ProfileImageUrl,
                    Inventory = u.Inventory,
                    RefreshResult = u.RefreshInventoryResult,
                    Channel = u.CurrentBroadcaster?.Login ?? u.CurrentBroadcaster?.DisplayName
                }).ToList();
                _pulseInventory.SetData(invAccounts, _pulseLastInventoryRefreshUtc.ToLocalTime(), force);
                _pulseJournal.SetLogins(users.Select(u => u.Login ?? string.Empty).Where(l => l.Length > 0).ToList());
                _pulseRewards.SetData(_pulseHistory, _pulseSummary.Rewards);
                UpdatePulseAccountsPage(vms);
                UpdatePulseStatusBar();
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, "Pulse UI refresh failed");
            }
        }

        private void UpdatePulseAccountsPage(IReadOnlyList<PulseAccountVm> vms)
        {
            var configured = _pulseConfiguredLogins;
            if (configured.Count == 0 && vms.Count > 0)
                configured = vms.Select(v => v.Login).ToList();
            _pulseAccounts.SetData(vms, configured, _pulseFavouriteGames);
        }

        private void UpdatePulseStatusBar()
        {
            if (!_pulseInitialized) return;
            string left;
            if (!string.IsNullOrEmpty(_transientStatusText) && DateTime.UtcNow < _transientStatusUntilUtc)
            {
                left = _transientStatusText!;
            }
            else if (_pulseRefreshing)
            {
                left = PulseText.T("status.busy");
            }
            else
            {
                int mins = Math.Max(0, (int)(DateTime.UtcNow - _pulseLastInventoryRefreshUtc).TotalMinutes);
                var ago = mins <= 0 ? PulseText.T("justnow") : PulseText.T("minago", mins);
                left = PulseText.T("status.updated", ago);
            }
            var right = LocalizationService.IsRussian
                ? $"Версия {VersionHelper.GetUIVersion(typeof(MainForm).Assembly)} · Core {VersionHelper.GetCoreVersion()}"
                : $"Version {VersionHelper.GetUIVersion(typeof(MainForm).Assembly)} · Core {VersionHelper.GetCoreVersion()}";
            _pulseStatusBar.SetText(left, right);
        }

        private void RefreshPulseSettingsFromStore()
        {
            try
            {
                var settings = _settingsManager.Read();
                _pulseConfiguredLogins = settings.TwitchSettings?.TwitchUsers?
                    .Where(u => u != null)
                    .Select(u => !string.IsNullOrWhiteSpace(u.Login) ? u.Login! : u.Id ?? string.Empty)
                    .Where(s => !string.IsNullOrWhiteSpace(s))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList() ?? new List<string>();
                var favs = new List<string>();
                if (settings.FavouriteGames != null)
                    favs.AddRange(settings.FavouriteGames.Where(g => !string.IsNullOrWhiteSpace(g)));
                if (settings.TwitchSettings?.TwitchUsers != null)
                {
                    foreach (var u in settings.TwitchSettings.TwitchUsers)
                    {
                        if (u?.FavouriteGames == null) continue;
                        foreach (var g in u.FavouriteGames)
                            if (!string.IsNullOrWhiteSpace(g)) favs.Add(g);
                    }
                }
                _pulseFavouriteGames = favs.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            }
            catch
            {
            }
            if (!_pulseInitialized) return;
            try
            {
                var settings = _settingsManager.Read();
                _pulseSettings.SetData(new PulseSettingsData
                {
                    Language = string.IsNullOrWhiteSpace(settings.Language) ? "system" : settings.Language,
                    LaunchOnStartup = settings.LaunchOnStartup,
                    MinimizeInTray = settings.MinimizeInTray,
                    CloseToTray = settings.CloseToTray,
                    OnlyFavouriteGames = settings.TwitchSettings?.OnlyFavouriteGames ?? false,
                    CheckForUpdatesOnStartup = settings.CheckForUpdatesOnStartup,
                    HotkeysEnabled = settings.HotkeysEnabled,
                    ShowDebugLogs = settings.ShowDebugLogs,
                    WebhookUrl = settings.WebhookURL ?? string.Empty,
                    TelegramBotToken = settings.TelegramBotToken ?? string.Empty,
                    TelegramChatId = settings.TelegramChatId ?? string.Empty,
                    GenericWebhookUrl = settings.GenericWebhookUrl ?? string.Empty,
                    CondensedNotifications = settings.CondensedNotifications,
                    ScheduleEnabled = settings.ScheduleEnabled,
                    ScheduleStart = string.IsNullOrWhiteSpace(settings.ScheduleStart) ? "00:00" : settings.ScheduleStart,
                    ScheduleEnd = string.IsNullOrWhiteSpace(settings.ScheduleEnd) ? "23:59" : settings.ScheduleEnd,
                    AvoidGames = settings.AvoidGames?.Where(g => !string.IsNullOrWhiteSpace(g)).ToList() ?? new List<string>()
                });
            }
            catch
            {
            }
            _pulseJournal.SetShowDebug(_showDebugLogs);
        }

        private void ApplyPulseLocalization()
        {
            if (!_pulseInitialized || IsDisposed || Disposing) return;
            _pulseOverview.ApplyTheme();
            _pulseInventory.ApplyTheme();
            _pulseJournal.ApplyTheme();
            _pulseRewards.ApplyTheme();
            _pulseAccounts.ApplyTheme();
            _pulseSettings.ApplyTheme();
            _pulseAbout.ApplyTheme();
            _pulseTopBar.Invalidate();
            _pulseRail.Invalidate();
            _pulseStatusBar.Invalidate();
            RefreshPulseUi(force: true);
        }

        private void ApplyPulseTheme()
        {
            if (!_pulseInitialized || IsDisposed || Disposing) return;
            var p = PulseTheme.P;
            BackColor = p.Window;
            ForeColor = p.Text;
            _pulseContentHost.BackColor = p.Window;
            _pulseTopBar.ApplyTheme();
            _pulseRail.ApplyTheme();
            _pulseStatusBar.ApplyTheme();
            _pulseOverview.ApplyTheme();
            _pulseInventory.ApplyTheme();
            _pulseJournal.ApplyTheme();
            _pulseRewards.ApplyTheme();
            _pulseAccounts.ApplyTheme();
            _pulseSettings.ApplyTheme();
            _pulseAbout.ApplyTheme();
            RefreshPulseUi(force: true);
        }

        private void ShowPulseView(PulseView view, bool refresh = true)
        {
            if (!_pulseInitialized) return;
            _pulseCurrentView = view;
            _pulseRail.SelectedView = view;
            foreach (var page in new Control[] { _pulseOverview, _pulseInventory, _pulseJournal, _pulseRewards, _pulseAccounts, _pulseSettings, _pulseAbout })
                page.Visible = false;
            Control? active = view switch
            {
                PulseView.Inventory => _pulseInventory,
                PulseView.Rewards => _pulseRewards,
                PulseView.Journal => _pulseJournal,
                PulseView.Accounts => _pulseAccounts,
                PulseView.Settings => _pulseSettings,
                PulseView.About => _pulseAbout,
                _ => _pulseOverview
            };
            if (active != null)
            {
                active.Visible = true;
                active.BringToFront();
            }
            if (view == PulseView.Journal)
                _pulseJournal.FlushPending();
            if (view == PulseView.Rewards)
                ReloadPulseHistory();
            if (refresh)
                RefreshPulseUi(force: view == PulseView.Inventory);
        }

        private void OpenPulseJournal(string login)
        {
            ShowPulseView(PulseView.Journal, refresh: false);
            _pulseJournal.SetLogins(_twitchUsers.Select(u => u.Login ?? string.Empty).Where(l => l.Length > 0).ToList());
            _pulseJournal.SelectAccount(login);
            _pulseJournal.FlushPending();
            _pulseJournal.Invalidate();
        }

        private void TogglePulseAccountPause(string login)
        {
            var user = _twitchUsers.FirstOrDefault(u => string.Equals(u.Login, login, StringComparison.OrdinalIgnoreCase));
            if (user == null) return;
            var now = DateTime.UtcNow;
            if (user.IsManuallyPaused(now) || user.Status == BotStatus.Paused)
                user.Resume();
            else
                user.PauseFor(TimeSpan.FromHours(8));
            RefreshPulseUi(force: true);
        }

        private async Task RefreshPulseInventoriesAsync(string source, bool userInitiated)
        {
            if (_pulseRefreshing) return;
            _pulseRefreshing = true;
            if (_pulseInitialized)
            {
                _pulseInventory.SetRefreshing(true);
                if (source == "campaigns") _pulseOverview.SetChecking(true);
                UpdatePulseStatusBar();
            }
            try
            {
                var users = _twitchUsers.ToList();
                var tasks = users.Select(async user =>
                {
                    try
                    {
                        await user.RefreshInventoryAsync(false);
                    }
                    catch (Exception ex)
                    {
                        _logger?.LogWarning(ex, "Inventory refresh failed for {Login}", user.Login);
                    }
                }).ToList();
                if (tasks.Count > 0)
                    await Task.WhenAll(tasks);
                _pulseLastInventoryRefreshUtc = DateTime.UtcNow;
                ReloadPulseHistory();
                _pulseSummary = ComputePulseInventorySummary();
                if (userInitiated)
                    SetTransientStatus(PulseText.T(source == "campaigns" ? "status.checked" : "status.refreshed"));
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Pulse inventory refresh failed ({Source})", source);
            }
            finally
            {
                _pulseRefreshing = false;
                if (_pulseInitialized && !IsDisposed)
                {
                    _pulseInventory.SetRefreshing(false);
                    _pulseOverview.SetChecking(false);
                    RefreshPulseUi(force: true);
                }
            }
        }

        private async Task InitialPulseRefreshAsync()
        {
            try
            {
                await Task.Delay(1400);
                if (!IsDisposed && !Disposing)
                    await RefreshPulseInventoriesAsync("startup", false);
            }
            catch
            {
            }
        }

        private void ShowPulsePauseMenu(Rectangle screenAnchor)
        {
            try { _pulsePauseMenu?.Dispose(); } catch { }
            var menu = PulseMenu.Create();
            _pulsePauseMenu = menu;
            var p = PulseTheme.P;
            var header = new ToolStripMenuItem(PulseText.T("pause.menu.title"))
            {
                Enabled = false,
                ForeColor = p.Muted,
                BackColor = Color.Transparent,
                Font = PulseTheme.Micro,
                Padding = new Padding(6, 4, 12, 4)
            };
            menu.Items.Add(header);
            menu.Items.Add(PulseMenu.Item(PulseText.T("pause.10"), () => { PauseAll(TimeSpan.FromMinutes(10)); SetTransientStatus(PulseText.T("pause.10")); }));
            menu.Items.Add(PulseMenu.Item(PulseText.T("pause.60"), () => { PauseAll(TimeSpan.FromHours(1)); SetTransientStatus(PulseText.T("pause.60")); }));
            menu.Items.Add(PulseMenu.Item(PulseText.T("pause.480"), () => { PauseAll(TimeSpan.FromHours(8)); SetTransientStatus(PulseText.T("pause.480")); }));
            menu.Show(new Point(screenAnchor.X, screenAnchor.Y));
        }

        private void TogglePulseTheme()
        {
            try
            {
                var next = ThemeManager.CurrentIsDark ? "Light" : "Dark";
                _settingsManager.Update(settings => settings.Theme = next);
                ApplyThemeFromSettings();
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, "Unable to toggle theme");
            }
        }

        private void UpdatePulseSetting(string key, bool value, bool fromJournal = false)
        {
            try
            {
                if (key == "startup" && !SetStartup(value))
                {
                    RefreshPulseSettingsFromStore();
                    return;
                }
                _settingsManager.Update(settings =>
                {
                    switch (key)
                    {
                        case "startup": settings.LaunchOnStartup = value; break;
                        case "minimize": settings.MinimizeInTray = value; break;
                        case "closetotray": settings.CloseToTray = value; break;
                        case "favourites":
                            settings.TwitchSettings ??= new TwitchSettings();
                            settings.TwitchSettings.OnlyFavouriteGames = value;
                            break;
                        case "updates": settings.CheckForUpdatesOnStartup = value; break;
                        case "hotkeys": settings.HotkeysEnabled = value; _hotkeysEnabled = value; break;
                        case "debug": settings.ShowDebugLogs = value; _showDebugLogs = value; break;
                        case "condensed": settings.CondensedNotifications = value; break;
                        case "schedule": settings.ScheduleEnabled = value; break;
                    }
                });
                if (key == "debug")
                {
                    _pulseJournal.SetShowDebug(value);
                    ApplyShowDebugLogsToTabs();
                }
                ReloadSettingsUi();
                RefreshPulseSettingsFromStore();
                RefreshPulseUi(force: true);
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, "Unable to change setting {Key}", key);
                RefreshPulseSettingsFromStore();
            }
        }

        private void UpdatePulseSetting(string key, string value)
        {
            if (key != "language") return;
            try
            {
                var currentRaw = _settingsManager.Read().Language;
                if (!string.Equals(value, currentRaw, StringComparison.OrdinalIgnoreCase))
                {
                    _settingsManager.Update(settings => settings.Language = value);
                    ApplyLocalizationFromSettings();
                }
                ReloadSettingsUi();
                RefreshPulseSettingsFromStore();
                RefreshPulseUi(force: true);
                SetTransientStatus(PulseText.T("settings.saved"), 3);
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, "Unable to change language");
            }
        }

        private void OpenPulseFavoritesDialog()
        {
            if (IsDisposed || Disposing) return;
            using var dialog = new PulseFavoritesDialog(_settingsManager);
            dialog.ShowDialog(this);
            ReloadSettingsUi();
            RefreshPulseSettingsFromStore();
            RefreshPulseUi(force: true);
        }

        private void HandlePulseAboutAction(string action)
        {
            try
            {
                switch (action)
                {
                    case "check":
                        _ = CheckPulseUpdatesAsync();
                        break;
                    case "github":
                        OpenExternalUrl(AboutInfo.RepositoryUrl);
                        break;
                    case "releases":
                        OpenExternalUrl(AboutInfo.ReleasesUrl);
                        break;
                }
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Pulse about action failed ({Action})", action);
            }
        }

        private void OpenExternalUrl(string url)
        {
            try
            {
                Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Unable to open URL");
                SetTransientStatus(PulseText.T("about.openFailed"), 4);
            }
        }

        private void HandlePulseSettingsAction(string action, string? value)
        {
            try
            {
                switch (action)
                {
                    case "favorites:edit":
                        OpenPulseFavoritesDialog();
                        break;
                    case "testNotifications":
                        _ = SendPulseTestNotificationAsync();
                        break;
                    case "avoid:add":
                        AddPulseAvoidGame(value);
                        break;
                    case "avoid:remove":
                        RemovePulseAvoidGame(value);
                        break;
                    case "backup:exportProfile":
                        ExportPulseProfile();
                        break;
                    case "backup:importProfile":
                        ImportPulseProfile();
                        break;
                    case "backup:full":
                        FullPulseBackup();
                        break;
                    case "backup:restoreFull":
                        RestorePulseFullBackup();
                        break;
                    case "backup:openFolder":
                        OpenFolder(ConfigPathHelper.GetConfigDirectory());
                        break;
                    case "updates:check":
                        _ = CheckPulseUpdatesAsync();
                        break;
                    case "updates:openRelease":
                        if (!_updateService.TryOpenReleasePage(_pulseUpdateInfo?.ReleaseUrl))
                            SetTransientStatus(PulseText.T("settings.updates.failed"));
                        break;
                }
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Pulse settings action failed ({Action})", action);
            }
        }

        private void HandlePulseTextSettingChanged(string key, string value)
        {
            try
            {
                var text = (value ?? string.Empty).Trim();
                if (key is "webhook" or "genericWebhook" && text.Length > 0 && !SettingsDraftValidator.IsValidHttpUrl(text))
                {
                    ShowPulseValidation(PulseText.T("settings.validation.url"));
                    RefreshPulseSettingsFromStore();
                    return;
                }
                if (key is "scheduleStart" or "scheduleEnd")
                {
                    if (!SettingsDraftValidator.TryNormalizeScheduleTime(text, out var normalized))
                    {
                        ShowPulseValidation(PulseText.T("settings.validation.time"));
                        RefreshPulseSettingsFromStore();
                        return;
                    }
                    text = normalized;
                }

                _settingsManager.Update(settings =>
                {
                    switch (key)
                    {
                        case "webhook": settings.WebhookURL = text; break;
                        case "telegramToken": settings.TelegramBotToken = text; break;
                        case "telegramChatId": settings.TelegramChatId = text; break;
                        case "genericWebhook": settings.GenericWebhookUrl = text; break;
                        case "scheduleStart": settings.ScheduleStart = text; break;
                        case "scheduleEnd": settings.ScheduleEnd = text; break;
                    }
                });
                RefreshPulseSettingsFromStore();
                SetTransientStatus(PulseText.T("settings.saved"), 3);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Unable to save pulse setting ({Key})", key);
                RefreshPulseSettingsFromStore();
            }
        }

        private void ShowPulseValidation(string message)
        {
            MessageBox.Show(this, message, L("settings.validation.title"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private void AddPulseAvoidGame(string? value)
        {
            var game = (value ?? string.Empty).Trim();
            if (game.Length == 0) return;
            _settingsManager.Update(settings =>
            {
                settings.AvoidGames ??= new List<string>();
                if (!settings.AvoidGames.Any(g => string.Equals((g ?? string.Empty).Trim(), game, StringComparison.OrdinalIgnoreCase)))
                    settings.AvoidGames.Add(game);
            });
            RefreshPulseSettingsFromStore();
            SetTransientStatus(PulseText.T("fav.added"), 3);
        }

        private void RemovePulseAvoidGame(string? value)
        {
            var game = (value ?? string.Empty).Trim();
            if (game.Length == 0) return;
            _settingsManager.Update(settings =>
            {
                settings.AvoidGames ??= new List<string>();
                settings.AvoidGames.RemoveAll(g => string.Equals((g ?? string.Empty).Trim(), game, StringComparison.OrdinalIgnoreCase));
            });
            RefreshPulseSettingsFromStore();
            SetTransientStatus(PulseText.T("fav.removed"), 3);
        }

        private async Task SendPulseTestNotificationAsync()
        {
            try
            {
                var candidate = _settingsManager.Read();
                Cursor = Cursors.WaitCursor;
                NotificationTestResult result;
                try
                {
                    result = await _notificationService.SendTestAsync(candidate);
                }
                finally
                {
                    if (!IsDisposed && !Disposing)
                        Cursor = Cursors.Default;
                }
                if (IsDisposed || Disposing) return;

                var summary = result.Summary;
                if (LocalizationService.IsRussian)
                {
                    if (result.Channels.Count == 0)
                        summary = L("settings.test.noChannels");
                    else if (result.Success)
                        summary = L("settings.test.sent", string.Join(", ", result.Channels.Select(c => c.Channel)));
                    else
                        summary = L("settings.test.failed", string.Join(", ", result.Channels.Where(c => !c.Success).Select(c => c.Channel)));
                }
                var lines = new List<string>();
                if (!string.IsNullOrWhiteSpace(summary))
                    lines.Add(summary);
                foreach (var channel in result.Channels)
                {
                    lines.Add(channel.Success
                        ? L("settings.test.channelOk", channel.Channel)
                        : L("settings.test.channelFailed", channel.Channel, channel.Error ?? string.Empty));
                }
                MessageBox.Show(this, string.Join(Environment.NewLine, lines),
                    result.Success ? L("settings.test.title") : L("settings.test.titleFailed"),
                    MessageBoxButtons.OK, result.Success ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            }
            catch (Exception ex)
            {
                _logger?.LogError("Unable to send test notification ({ErrorType}).", ex.GetType().Name);
                if (!IsDisposed && !Disposing)
                    MessageBox.Show(this, L("settings.test.error"), L("settings.test.title"), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ExportPulseProfile()
        {
            try
            {
                using var dialog = new SaveFileDialog
                {
                    Title = L("settings.dialog.exportProfile"),
                    Filter = "JSON files (*.json)|*.json|All files (*.*)|*.*",
                    DefaultExt = "json",
                    AddExtension = true,
                    OverwritePrompt = true,
                    RestoreDirectory = true,
                    FileName = "twitch-drops-profile.json"
                };
                if (dialog.ShowDialog(this) != DialogResult.OK)
                    return;
                var json = ProfileBackupService.ExportProfile(_settingsManager.Read());
                File.WriteAllText(dialog.FileName, json);
                MessageBox.Show(this, L("settings.dialog.exportProfileDone"), L("settings.dialog.exportProfile"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                ShowPulseBackupError(L("settings.dialog.exportProfile"), ex);
            }
        }

        private void ImportPulseProfile()
        {
            try
            {
                using var dialog = new OpenFileDialog
                {
                    Title = L("settings.dialog.importProfile"),
                    Filter = "JSON files (*.json)|*.json|All files (*.*)|*.*",
                    CheckFileExists = true,
                    Multiselect = false,
                    RestoreDirectory = true
                };
                if (dialog.ShowDialog(this) != DialogResult.OK)
                    return;
                if (MessageBox.Show(this, L("settings.dialog.importProfileConfirm"), L("settings.dialog.importProfile"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                    return;
                var json = File.ReadAllText(dialog.FileName);
                var merged = ProfileBackupService.ImportProfile(_settingsManager.Read(), json);
                _settingsManager.Save(merged);
                MessageBox.Show(this, L("settings.dialog.importProfileDone", merged.TwitchSettings?.TwitchUsers?.Count ?? 0, merged.KickSettings?.KickUsers?.Count ?? 0),
                    L("settings.dialog.importProfile"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                ApplyPulseProfileReload();
            }
            catch (Exception ex)
            {
                ShowPulseBackupError(L("settings.dialog.importProfile"), ex);
            }
        }

        private void FullPulseBackup()
        {
            try
            {
                if (MessageBox.Show(this, L("settings.dialog.fullBackupWarning"), L("settings.dialog.fullBackup"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                    return;
                using var dialog = new SaveFileDialog
                {
                    Title = L("settings.dialog.fullBackup"),
                    Filter = "JSON files (*.json)|*.json|All files (*.*)|*.*",
                    DefaultExt = "json",
                    AddExtension = true,
                    OverwritePrompt = true,
                    RestoreDirectory = true,
                    FileName = "twitch-drops-full-backup.json"
                };
                if (dialog.ShowDialog(this) != DialogResult.OK)
                    return;
                var json = ProfileBackupService.ExportFullBackup(_settingsManager.Read());
                File.WriteAllText(dialog.FileName, json);
                MessageBox.Show(this, L("settings.dialog.fullBackupDone"), L("settings.dialog.fullBackup"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                ShowPulseBackupError(L("settings.dialog.fullBackup"), ex);
            }
        }

        private void RestorePulseFullBackup()
        {
            try
            {
                using var dialog = new OpenFileDialog
                {
                    Title = L("settings.dialog.restoreFullBackup"),
                    Filter = "JSON files (*.json)|*.json|All files (*.*)|*.*",
                    CheckFileExists = true,
                    Multiselect = false,
                    RestoreDirectory = true
                };
                if (dialog.ShowDialog(this) != DialogResult.OK)
                    return;
                if (MessageBox.Show(this, L("settings.dialog.restoreFullBackupConfirm"), L("settings.dialog.restoreFullBackup"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                    return;
                var json = File.ReadAllText(dialog.FileName);
                var restored = ProfileBackupService.ImportFullBackup(json);
                _settingsManager.Save(restored);
                MessageBox.Show(this, L("settings.dialog.restoreFullBackupDone"), L("settings.dialog.restoreFullBackup"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                ApplyPulseProfileReload();
            }
            catch (Exception ex)
            {
                ShowPulseBackupError(L("settings.dialog.restoreFullBackup"), ex);
            }
        }

        private void ApplyPulseProfileReload()
        {
            try
            {
                _settingsManager.Read();
                ThemeManager.ApplyTheme(ThemeManager.ParseMode(_settingsManager.Read().Theme));
                LocalizationService.SetLanguage(_settingsManager.Read().Language);
                ApplyThemeFromSettings();
                ApplyLocalizationFromSettings();
                ReloadSettingsUi();
                RefreshPulseSettingsFromStore();
                RefreshPulseUi(force: true);
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, "Unable to reload UI after profile operation");
            }
        }

        private void ShowPulseBackupError(string operation, Exception ex)
        {
            _logger?.LogError("Backup operation failed ({Operation}, {ErrorType}).", operation, ex.GetType().Name);
            var message = ex is InvalidDataException ? ex.Message : L("settings.dialog.backupFailed");
            MessageBox.Show(this, message, operation, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        private async Task CheckPulseUpdatesAsync()
        {
            if (_pulseUpdateBusy) return;
            _pulseUpdateBusy = true;
            _pulseSettings.SetUpdateStatus(PulseText.T("settings.updates.checking"));
            _pulseAbout.SetUpdateStatus(PulseText.T("settings.updates.checking"));
            try
            {
                var info = await _updateService.CheckAsync();
                if (IsDisposed || Disposing) return;
                _pulseUpdateInfo = info;
                if (info != null && info.IsNewer)
                {
                    var v = info.LatestVersion;
                    var ver = $"{v.Major}.{v.Minor}.{v.Build}" + (v.Revision > 0 ? "." + v.Revision : string.Empty);
                    var available = PulseText.T("settings.updates.available", ver);
                    _pulseSettings.SetUpdateStatus(available, BuildPulseUpdateNotes(info.Notes));
                    _pulseAbout.SetUpdateStatus(available);
                }
                else
                {
                    var upToDate = PulseText.T("settings.updates.uptodate");
                    _pulseSettings.SetUpdateStatus(upToDate);
                    _pulseAbout.SetUpdateStatus(upToDate);
                }
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Update check failed");
                var failed = PulseText.T("settings.updates.failed");
                _pulseSettings.SetUpdateStatus(failed);
                _pulseAbout.SetUpdateStatus(failed);
            }
            finally
            {
                _pulseUpdateBusy = false;
            }
        }

        private static string? BuildPulseUpdateNotes(string? notes)
        {
            if (string.IsNullOrWhiteSpace(notes)) return null;
            var clean = notes.Replace("\r", " ").Replace("\n", " ").Trim();
            while (clean.Contains("  ", StringComparison.Ordinal))
                clean = clean.Replace("  ", " ", StringComparison.Ordinal);
            return clean.Length > 300 ? clean[..297] + "…" : clean;
        }

        private void ExportPulseRewards()
        {
            try
            {
                _pulseRewardStore ??= new RewardHistoryStore();
                _pulseRewardStore.Reload();
                var entries = _pulseRewardStore.GetAll();
                if (entries.Count == 0)
                {
                    SetTransientStatus(PulseText.T("rewards.export.empty"));
                    return;
                }
                using var dialog = new SaveFileDialog
                {
                    Filter = "CSV (*.csv)|*.csv|All files (*.*)|*.*",
                    DefaultExt = "csv",
                    AddExtension = true,
                    OverwritePrompt = true,
                    RestoreDirectory = true,
                    FileName = "twitch-drops-rewards.csv"
                };
                if (dialog.ShowDialog(this) != DialogResult.OK)
                    return;
                _pulseRewardStore.ExportCsv(dialog.FileName, entries);
                SetTransientStatus(PulseText.T("rewards.export.ok"), 5);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Unable to export reward history");
                MessageBox.Show(this, PulseText.T("rewards.export.fail"), LocalizationService.T("app.title"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private async Task RemovePulseAccountAsync(string login)
        {
            try
            {
                var settings = _settingsManager.Read();
                var configured = TwitchAccountSettingsEditor.Find(settings, null, login);
                if (configured == null && settings.TwitchSettings?.TwitchUsers != null)
                    configured = settings.TwitchSettings.TwitchUsers.FirstOrDefault(u => u != null && string.Equals(u.Login, login, StringComparison.OrdinalIgnoreCase));
                if (configured == null)
                    return;
                var display = string.IsNullOrWhiteSpace(configured.Login) ? (configured.Id ?? login) : configured.Login;
                var confirm = MessageBox.Show(this, PulseText.T("accounts.remove.confirm", display), PulseText.T("accounts.remove.title"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                if (confirm != DialogResult.Yes)
                    return;
                await RemoveAccountFromSettingsAsync(configured.Id, configured.Login, this);
                ReloadPulseHistory();
                RefreshPulseSettingsFromStore();
                RefreshPulseUi(force: true);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Unable to remove account {Login}", login);
            }
        }
    }
}
