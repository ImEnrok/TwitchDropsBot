using TwitchDropsBot.Core;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Policy;
using System.Diagnostics;
using Microsoft.Win32;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TwitchDropsBot.Core.Platform.Shared.Bots;
using TwitchDropsBot.Core.Platform.Shared.Factories.User;
using TwitchDropsBot.Core.Platform.Shared.Helpers;
using TwitchDropsBot.Core.Platform.Shared.Services;
using TwitchDropsBot.Core.Platform.Shared.Settings;
using TwitchDropsBot.Core.Platform.Twitch;
using TwitchDropsBot.Core.Platform.Twitch.Bot;
using TwitchDropsBot.Core.Platform.Twitch.Settings;

namespace TwitchDropsBot.WinForms
{
    public partial class MainForm : Form
    {
        private const int StatusStripHeight = 24;
        private const int StatusTimerIntervalMs = 1500;
        private const int TransientStatusSeconds = 5;

        private IOptionsMonitor<BotSettings> _botSettings;
        private ILogger<MainForm> _logger;
        private UserFactory _userFactory;
        private SettingsManager _settingsManager;
        private NotificationService _notificationService;
        private LaunchArguments _launchArguments;
        private UiStateStore _uiStateStore;
        private readonly List<TwitchUser> _twitchUsers = new();
        private readonly Dictionary<TabPage, TwitchUserTab> _twitchUserTabs = new();
        private bool _initializing;
        private bool _exitRequested;
        private bool _suppressInitialShow;
        private bool _trayBalloonShown;
        private bool _notificationSubscribed;
        private int _restoredSelectedTabIndex = -1;
        private System.Windows.Forms.Timer? _statusTimer;
        private string? _transientStatusText;
        private DateTime _transientStatusUntilUtc;

        private Button _buttonSettings = null!;
        private Button _buttonOpenLogs = null!;
        private Button _buttonOpenConfig = null!;
        private StatusStrip _statusStrip = null!;
        private ToolStripStatusLabel _statusSummaryLabel = null!;
        private ToolStripStatusLabel _statusMessageLabel = null!;
        private ToolStripStatusLabel _statusErrorLabel = null!;

        public MainForm(
            IOptionsMonitor<BotSettings> botSettings,
            ILogger<MainForm> logger,
            UserFactory userFactory,
            SettingsManager settingsManager,
            NotificationService notificationService,
            LaunchArguments launchArguments)
        {
            _botSettings = botSettings;
            _logger = logger;
            _userFactory = userFactory;
            _settingsManager = settingsManager;
            _notificationService = notificationService;
            _launchArguments = launchArguments ?? new LaunchArguments(false);
            _uiStateStore = new UiStateStore(ConfigPathHelper.GetUiStateFilePath());

            InitializeComponent();
            InitializeAdditionalUiControls();
            this.FormClosing += MainForm_FormClosing;
            this.FormClosed += MainForm_FormClosed;
            tabControl1.ControlRemoved += TabControl1_ControlRemoved;
            var uiVersion = TwitchDropsBot.Core.VersionHelper.GetUIVersion(Assembly.GetExecutingAssembly());
            var coreVersion = TwitchDropsBot.Core.VersionHelper.GetCoreVersion();
            this.Text = $"TwitchDropsBot - UI: {uiVersion} | Core: {coreVersion}";
            this.SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
            this.UpdateStyles();

            var authDialogShown = false;
            while (_botSettings.CurrentValue.TwitchSettings.TwitchUsers.Count == 0)
            {
                _logger.LogInformation("No users found in the configuration file.");
                _logger.LogInformation("Login process will start.");

                using AuthDevice authDevice = new AuthDevice(_botSettings, _logger, _settingsManager);
                authDialogShown = true;
                authDevice.ShowDialog();

                if (authDevice.DialogResult == DialogResult.Cancel)
                {
                    Environment.Exit(1);
                }
            }

            _suppressInitialShow = _launchArguments.StartMinimized && !authDialogShown;

            foreach (TwitchUserSettings userSettings in _botSettings.CurrentValue.TwitchSettings.TwitchUsers)
            {
                if (!userSettings.Enabled)
                {
                    _logger.LogInformation($"User {userSettings.Login} is not enabled, skipping...");
                    continue;
                }

                var twitchUser = _userFactory.CreateTwitchUser(userSettings, true);
                _twitchUsers.Add(twitchUser);
                _ = twitchUser.StartBot();

                tabControl1.TabPages.Add(CreateTabPage(twitchUser));
            }

            ReloadSettingsUi();
            RestoreUiState();
            InitializeRuntimeUi();

#if DEBUG
            AllocConsole();
#endif
        }

        private void InitializeAdditionalUiControls()
        {
            _buttonSettings = new Button
            {
                Anchor = AnchorStyles.Top | AnchorStyles.Left,
                Location = new Point(6, 132),
                Name = "buttonSettings",
                Size = new Size(189, 23),
                TabIndex = 15,
                Text = "Settings...",
                UseVisualStyleBackColor = true
            };
            _buttonSettings.Click += buttonSettings_Click;

            _buttonOpenLogs = new Button
            {
                Anchor = AnchorStyles.Top | AnchorStyles.Left,
                Location = new Point(6, 160),
                Name = "buttonOpenLogs",
                Size = new Size(189, 23),
                TabIndex = 16,
                Text = "Open logs folder",
                UseVisualStyleBackColor = true
            };
            _buttonOpenLogs.Click += buttonOpenLogs_Click;

            _buttonOpenConfig = new Button
            {
                Anchor = AnchorStyles.Top | AnchorStyles.Left,
                Location = new Point(6, 188),
                Name = "buttonOpenConfig",
                Size = new Size(189, 23),
                TabIndex = 17,
                Text = "Open config folder",
                UseVisualStyleBackColor = true
            };
            _buttonOpenConfig.Click += buttonOpenConfig_Click;

            groupBox1.Controls.Add(_buttonSettings);
            groupBox1.Controls.Add(_buttonOpenLogs);
            groupBox1.Controls.Add(_buttonOpenConfig);

            _statusSummaryLabel = new ToolStripStatusLabel
            {
                Name = "statusSummaryLabel",
                Text = "No accounts",
                AutoSize = true
            };
            _statusMessageLabel = new ToolStripStatusLabel
            {
                Name = "statusMessageLabel",
                Text = string.Empty,
                Spring = true,
                TextAlign = ContentAlignment.MiddleLeft,
                BorderSides = ToolStripStatusLabelBorderSides.Left
            };
            _statusErrorLabel = new ToolStripStatusLabel
            {
                Name = "statusErrorLabel",
                Text = string.Empty,
                AutoSize = true,
                BorderSides = ToolStripStatusLabelBorderSides.Left,
                ForeColor = Color.Firebrick
            };
            _statusStrip = new StatusStrip
            {
                Name = "statusStrip1",
                Dock = DockStyle.Bottom,
                AutoSize = false,
                Height = StatusStripHeight,
                SizingGrip = false
            };
            _statusStrip.Items.AddRange(new ToolStripItem[]
            {
                _statusSummaryLabel,
                _statusMessageLabel,
                _statusErrorLabel
            });

            // Dock order leaves the sidebar and tab area the same size as before the status strip was added.
            Controls.Remove(tabControl1);
            Controls.Remove(groupBox1);
            tabControl1.Dock = DockStyle.Fill;
            Controls.Add(tabControl1);
            Controls.Add(groupBox1);
            Controls.Add(_statusStrip);
            ClientSize = new Size(ClientSize.Width, ClientSize.Height + StatusStripHeight);
            MinimumSize = new Size(MinimumSize.Width, MinimumSize.Height + StatusStripHeight);
            KeyPreview = true;
        }

        private void InitializeRuntimeUi()
        {
            notifyIcon1.BalloonTipTitle = "TwitchDropsBot";
            notifyIcon1.BalloonTipText = "The application has been put in the tray";
            notifyIcon1.BalloonTipClicked += notifyIcon1_BalloonTipClicked;
            notifyIcon1.MouseDoubleClick += notifyIcon1_MouseDoubleClick;
            notifyIcon1.Visible = true;

            contextMenuStrip1.Opening += contextMenuStrip1_Opening;

            SubscribeNotificationEvents();

            _statusTimer = new System.Windows.Forms.Timer(components) { Interval = StatusTimerIntervalMs };
            _statusTimer.Tick += StatusTimer_Tick;
            _statusTimer.Start();

            UpdateAggregateStatus();
        }

        private void SubscribeNotificationEvents()
        {
            if (_notificationSubscribed || _notificationService == null)
                return;

            _notificationService.NotificationRaised += NotificationService_NotificationRaised;
            _notificationSubscribed = true;
        }

        private void UnsubscribeNotificationEvents()
        {
            if (!_notificationSubscribed)
                return;

            try
            {
                if (_notificationService != null)
                    _notificationService.NotificationRaised -= NotificationService_NotificationRaised;
            }
            catch
            {
            }

            _notificationSubscribed = false;
        }

        private void RestoreUiState()
        {
            try
            {
                var screens = Screen.AllScreens
                    .OrderByDescending(screen => screen.Primary)
                    .Select(screen => new ScreenRect(
                        screen.WorkingArea.Left,
                        screen.WorkingArea.Top,
                        screen.WorkingArea.Width,
                        screen.WorkingArea.Height))
                    .ToList();
                var stored = _uiStateStore.Read();
                var normalized = UiStateValidator.Normalize(stored, screens);
                if (normalized == null)
                    return;

                StartPosition = FormStartPosition.Manual;
                WindowState = FormWindowState.Normal;
                Bounds = new Rectangle(normalized.Left, normalized.Top, normalized.Width, normalized.Height);
                if (string.Equals(normalized.WindowState, UiStateValidator.MaximizedState, StringComparison.OrdinalIgnoreCase))
                    WindowState = FormWindowState.Maximized;

                _restoredSelectedTabIndex = normalized.SelectedTabIndex;
                if (tabControl1.TabPages.Count > 0)
                    tabControl1.SelectedIndex = Math.Clamp(_restoredSelectedTabIndex, 0, tabControl1.TabPages.Count - 1);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Unable to restore window state");
            }
        }

        private void SaveUiState()
        {
            var bounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            if (bounds.Width <= 0 || bounds.Height <= 0)
                bounds = Bounds;

            var state = new UiState
            {
                Left = bounds.Left,
                Top = bounds.Top,
                Width = bounds.Width,
                Height = bounds.Height,
                WindowState = WindowState == FormWindowState.Maximized
                    ? UiStateValidator.MaximizedState
                    : UiStateValidator.NormalState,
                SelectedTabIndex = Math.Max(0, tabControl1.SelectedIndex)
            };

            if (!_uiStateStore.Save(state))
                _logger.LogWarning("Unable to save window state");
        }

        private void ReloadSettingsUi()
        {
            var settings = _settingsManager.Read();
            var wasInitializing = _initializing;
            _initializing = true;
            try
            {
                checkBoxFavourite.Checked = settings.TwitchSettings?.OnlyFavouriteGames ?? false;
                checkBoxStartup.Checked = settings.LaunchOnStartup;
                checkBoxMinimizeInTray.Checked = settings.MinimizeInTray;
                checkBoxConnectedAccounts.Checked = settings.TwitchSettings?.OnlyConnectedAccounts ?? false;
                FillFavouriteGamesList(settings.FavouriteGames);
            }
            finally
            {
                _initializing = wasInitializing;
            }
        }

        private void RefreshFavouriteGamesList(IEnumerable<string>? games)
        {
            var wasInitializing = _initializing;
            _initializing = true;
            try
            {
                FillFavouriteGamesList(games);
            }
            finally
            {
                _initializing = wasInitializing;
            }
        }

        private void FillFavouriteGamesList(IEnumerable<string>? games)
        {
            FavGameListBox.BeginUpdate();
            try
            {
                FavGameListBox.Items.Clear();
                if (games != null)
                {
                    foreach (var game in games)
                        FavGameListBox.Items.Add(game);
                }
            }
            finally
            {
                FavGameListBox.EndUpdate();
            }
        }

#if DEBUG

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool AllocConsole();
#endif

        protected override void SetVisibleCore(bool value)
        {
            if (value && _suppressInitialShow)
            {
                _suppressInitialShow = false;
                if (!IsHandleCreated)
                    CreateHandle();
                base.SetVisibleCore(false);
                return;
            }

            base.SetVisibleCore(value);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            try
            {
                if (keyData == Keys.F5)
                {
                    RefreshActiveTabInventory();
                    return true;
                }

                if (keyData == (Keys.Control | Keys.F))
                {
                    var activeTab = GetActiveUserTab();
                    if (activeTab != null)
                    {
                        activeTab.FocusSearch();
                        return true;
                    }
                    return base.ProcessCmdKey(ref msg, keyData);
                }

                if ((keyData & Keys.Control) == Keys.Control && (keyData & (Keys.Alt | Keys.Shift)) == 0)
                {
                    var keyCode = keyData & Keys.KeyCode;
                    var index = keyCode switch
                    {
                        >= Keys.D1 and <= Keys.D9 => keyCode - Keys.D1,
                        >= Keys.NumPad1 and <= Keys.NumPad9 => keyCode - Keys.NumPad1,
                        _ => -1
                    };

                    if (index >= 0)
                    {
                        if (index < tabControl1.TabPages.Count)
                        {
                            tabControl1.SelectedIndex = index;
                        }
                        return true;
                    }
                }

                if (keyData == Keys.Escape && !IsTextInputFocused())
                {
                    putInTray();
                    return true;
                }
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Hotkey handling failed");
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetFocus();

        private bool IsTextInputFocused()
        {
            Control? focused = null;
            try
            {
                var handle = GetFocus();
                if (handle != IntPtr.Zero)
                    focused = Control.FromHandle(handle);
            }
            catch
            {
            }

            focused ??= FindActiveControl(this);
            for (var control = focused; control != null; control = control.Parent)
            {
                if (control is TextBoxBase or ComboBox or UpDownBase)
                    return true;
            }

            return false;
        }

        private static Control? FindActiveControl(Control? container)
        {
            while (container is ContainerControl containerControl && containerControl.ActiveControl != null)
                container = containerControl.ActiveControl;
            return container;
        }

        private TwitchUserTab? GetActiveUserTab()
        {
            try
            {
                var page = tabControl1.SelectedTab;
                if (page == null)
                    return null;
                if (_twitchUserTabs.TryGetValue(page, out var tab) && tab != null && !tab.IsDisposed && !tab.Disposing)
                    return tab;
            }
            catch
            {
            }

            return null;
        }

        private void RefreshActiveTabInventory()
        {
            var tab = GetActiveUserTab();
            if (tab == null)
                return;
            _ = RefreshTabInventorySafeAsync(tab, "active");
        }

        private void RefreshAllInventories()
        {
            foreach (var tab in _twitchUserTabs.Values.ToList())
            {
                if (tab == null || tab.IsDisposed || tab.Disposing)
                    continue;
                _ = RefreshTabInventorySafeAsync(tab, "all");
            }
        }

        private async Task RefreshTabInventorySafeAsync(TwitchUserTab tab, string source)
        {
            try
            {
                await tab.RefreshInventoryNowAsync();
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Inventory refresh failed ({Source})", source);
            }
        }

        private void StatusTimer_Tick(object? sender, EventArgs e)
        {
            UpdateAggregateStatus();
        }

        private void UpdateAggregateStatus()
        {
            if (IsDisposed || Disposing)
                return;

            try
            {
                var users = _twitchUsers.ToList();
                var statuses = users.Select(user => user.Status).ToList();

                if (_statusSummaryLabel != null && !_statusSummaryLabel.IsDisposed)
                {
                    _statusSummaryLabel.Text = users.Count == 0
                        ? "No accounts"
                        : UiStatusFormatter.FormatCounts(statuses);
                }

                if (_statusMessageLabel != null && !_statusMessageLabel.IsDisposed)
                {
                    if (!string.IsNullOrEmpty(_transientStatusText))
                    {
                        if (DateTime.UtcNow < _transientStatusUntilUtc)
                        {
                            _statusMessageLabel.Text = _transientStatusText;
                        }
                        else
                        {
                            _transientStatusText = null;
                            _statusMessageLabel.Text = string.Empty;
                        }
                    }
                    else
                    {
                        _statusMessageLabel.Text = string.Empty;
                    }
                }

                if (_statusErrorLabel != null && !_statusErrorLabel.IsDisposed)
                {
                    var errorText = BuildLastErrorText(users);
                    _statusErrorLabel.ToolTipText = errorText;
                    _statusErrorLabel.Text = errorText.Length > 140 ? errorText[..137] + "..." : errorText;
                    _statusErrorLabel.Visible = errorText.Length > 0;
                }

                if (notifyIcon1 != null)
                {
                    var tooltip = UiStatusFormatter.FormatTrayTooltip(statuses);
                    if (!string.Equals(notifyIcon1.Text, tooltip, StringComparison.Ordinal))
                        notifyIcon1.Text = tooltip;
                }
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, "Unable to update aggregate status");
            }
        }

        private string BuildLastErrorText(List<TwitchUser> users)
        {
            var activeUser = GetActiveUserTab()?.User;
            if (activeUser != null && !string.IsNullOrWhiteSpace(activeUser.LastError))
                return UiStatusFormatter.FormatLastError(activeUser.Login, activeUser.LastError);

            var candidate = users
                .Where(user => !string.IsNullOrWhiteSpace(user.LastError))
                .OrderByDescending(user => user.LastErrorAt ?? DateTime.MinValue)
                .FirstOrDefault();
            return candidate == null
                ? string.Empty
                : UiStatusFormatter.FormatLastError(candidate.Login, candidate.LastError);
        }

        private void SetTransientStatus(string? message, int seconds = TransientStatusSeconds)
        {
            _transientStatusText = message;
            _transientStatusUntilUtc = DateTime.UtcNow.AddSeconds(seconds);
            UpdateAggregateStatus();
        }

        private void contextMenuStrip1_Opening(object? sender, CancelEventArgs e)
        {
            RebuildTrayMenu();
        }

        private void ClearTrayMenuItems()
        {
            if (contextMenuStrip1 == null || contextMenuStrip1.IsDisposed)
                return;

            var items = contextMenuStrip1.Items.Cast<ToolStripItem>().ToArray();
            contextMenuStrip1.Items.Clear();
            foreach (var item in items)
            {
                try
                {
                    item.Dispose();
                }
                catch
                {
                }
            }
        }

        private void RebuildTrayMenu()
        {
            ClearTrayMenuItems();

            var openItem = new ToolStripMenuItem("Open");
            openItem.Click += (_, _) => ShowFromTray();
            contextMenuStrip1.Items.Add(openItem);

            var users = _twitchUsers.ToList();
            if (users.Count == 0)
            {
                contextMenuStrip1.Items.Add(new ToolStripMenuItem("No accounts") { Enabled = false });
            }
            else
            {
                contextMenuStrip1.Items.Add(new ToolStripSeparator());
                foreach (var user in users)
                {
                    var game = user.CurrentCampaign?.Game?.DisplayName ?? user.CurrentCampaign?.Game?.Name;
                    var line = UiStatusFormatter.FormatAccountLine(
                        user.Login,
                        user.Status,
                        game,
                        user.CurrentTimeBasedDrop?.Name,
                        user.StatusMessage,
                        user.IdleReason,
                        user.LastError);
                    contextMenuStrip1.Items.Add(new ToolStripMenuItem(line) { Enabled = false });
                }
            }

            contextMenuStrip1.Items.Add(new ToolStripSeparator());

            var pauseTenMinutes = new ToolStripMenuItem("Pause 10 minutes");
            pauseTenMinutes.Click += (_, _) => PauseAll(TimeSpan.FromMinutes(10));
            contextMenuStrip1.Items.Add(pauseTenMinutes);

            var pauseOneHour = new ToolStripMenuItem("Pause 1 hour");
            pauseOneHour.Click += (_, _) => PauseAll(TimeSpan.FromHours(1));
            contextMenuStrip1.Items.Add(pauseOneHour);

            var pauseEightHours = new ToolStripMenuItem("Pause 8 hours");
            pauseEightHours.Click += (_, _) => PauseAll(TimeSpan.FromHours(8));
            contextMenuStrip1.Items.Add(pauseEightHours);

            var resumeAll = new ToolStripMenuItem("Resume all");
            resumeAll.Click += (_, _) => ResumeAll();
            contextMenuStrip1.Items.Add(resumeAll);

            contextMenuStrip1.Items.Add(new ToolStripSeparator());

            var refreshCurrent = new ToolStripMenuItem("Refresh current inventory")
            {
                Enabled = GetActiveUserTab() != null
            };
            refreshCurrent.Click += (_, _) => RefreshActiveTabInventory();
            contextMenuStrip1.Items.Add(refreshCurrent);

            var refreshAll = new ToolStripMenuItem("Refresh all inventories")
            {
                Enabled = _twitchUserTabs.Values.Any(tab => tab != null && !tab.IsDisposed && !tab.Disposing)
            };
            refreshAll.Click += (_, _) => RefreshAllInventories();
            contextMenuStrip1.Items.Add(refreshAll);

            contextMenuStrip1.Items.Add(new ToolStripSeparator());

            var exitItem = new ToolStripMenuItem("Exit");
            exitItem.Click += (_, _) => ExitFromTray();
            contextMenuStrip1.Items.Add(exitItem);
        }

        private void PauseAll(TimeSpan duration)
        {
            foreach (var user in _twitchUsers.ToList())
            {
                try
                {
                    user.PauseFor(duration);
                }
                catch (Exception ex)
                {
                    _logger?.LogWarning(ex, "Unable to pause bot for {Login}", user.Login);
                }
            }

            UpdateAggregateStatus();
        }

        private void ResumeAll()
        {
            foreach (var user in _twitchUsers.ToList())
            {
                try
                {
                    user.Resume();
                }
                catch (Exception ex)
                {
                    _logger?.LogWarning(ex, "Unable to resume bot for {Login}", user.Login);
                }
            }

            UpdateAggregateStatus();
        }

        private void ExitFromTray()
        {
            _exitRequested = true;
            try
            {
                Close();
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Unable to close main form");
                Application.Exit();
            }
        }

        private void NotificationService_NotificationRaised(string title, string message)
        {
            if (IsDisposed || Disposing)
                return;

            try
            {
                if (InvokeRequired)
                {
                    if (!IsHandleCreated)
                        return;
                    BeginInvoke(new Action(() => ShowNotificationBalloon(title, message)));
                    return;
                }

                ShowNotificationBalloon(title, message);
            }
            catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException)
            {
            }
        }

        private void ShowNotificationBalloon(string? title, string? message)
        {
            if (IsDisposed || Disposing || notifyIcon1 == null)
                return;

            try
            {
                var safeTitle = string.IsNullOrWhiteSpace(title) ? "TwitchDropsBot" : title.Trim();
                if (safeTitle.Length > 63)
                    safeTitle = safeTitle[..63];

                var safeMessage = (message ?? string.Empty).Trim();
                if (safeMessage.Length > 250)
                    safeMessage = safeMessage[..247] + "...";

                notifyIcon1.Visible = true;
                notifyIcon1.ShowBalloonTip(3000, safeTitle, safeMessage, ToolTipIcon.Info);
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, "Unable to show tray notification");
            }
        }

        private bool IsCloseToTrayEnabled()
        {
            try
            {
                return _settingsManager.Read().CloseToTray;
            }
            catch
            {
                return false;
            }
        }

        private void notifyIcon1_BalloonTipClicked(object? sender, EventArgs e)
        {
            ShowFromTray();
        }

        private void notifyIcon1_MouseClick(object? sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                ShowFromTray();
            }
        }

        private void notifyIcon1_MouseDoubleClick(object? sender, MouseEventArgs e)
        {
            ShowFromTray();
        }

        private void ShowFromTray()
        {
            if (IsDisposed || Disposing)
                return;

            try
            {
                if (!Visible)
                    Show();
                if (WindowState == FormWindowState.Minimized)
                    WindowState = FormWindowState.Normal;
                notifyIcon1.Visible = true;
                Activate();
                BringToFront();
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Unable to restore window from tray");
            }
        }

        private void Form1_Resize(object sender, EventArgs e)
        {
            if (WindowState == FormWindowState.Minimized && checkBoxMinimizeInTray.Checked)
            {
                putInTray();
            }
        }

        private void putInTray()
        {
            if (IsDisposed || Disposing)
                return;

            try
            {
                Hide();
                notifyIcon1.Visible = true;
                if (!_trayBalloonShown)
                {
                    _trayBalloonShown = true;
                    notifyIcon1.BalloonTipTitle = "TwitchDropsBot";
                    notifyIcon1.BalloonTipText = "The application has been put in the tray";
                    notifyIcon1.ShowBalloonTip(1000);
                }
                UpdateAggregateStatus();
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Unable to hide window to tray");
            }
        }

        private TabPage CreateTabPage(TwitchUser twitchUser)
        {
            var userTab = new TwitchUserTab(twitchUser);
            var tabPage = userTab.TabPage;
            _twitchUserTabs[tabPage] = userTab;
            tabPage.Disposed += TabPage_Disposed;

            return tabPage;
        }

        private void TabPage_Disposed(object? sender, EventArgs e)
        {
            if (sender is TabPage tabPage)
            {
                DisposeTwitchUserTabForPage(tabPage);
            }
        }

        private void TabControl1_ControlRemoved(object? sender, ControlEventArgs e)
        {
            if (e.Control is TabPage tabPage)
            {
                DisposeTwitchUserTabForPage(tabPage);
            }
        }

        private void DisposeTwitchUserTabForPage(TabPage tabPage)
        {
            if (!_twitchUserTabs.Remove(tabPage, out var userTab))
            {
                return;
            }

            try
            {
                tabPage.Disposed -= TabPage_Disposed;
            }
            catch
            {
            }

            try
            {
                userTab.Dispose();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error disposing user tab");
            }
        }

        private void StopRuntimeUi()
        {
            UnsubscribeNotificationEvents();

            try
            {
                if (_statusTimer != null)
                {
                    _statusTimer.Stop();
                    _statusTimer.Tick -= StatusTimer_Tick;
                    _statusTimer.Dispose();
                    _statusTimer = null;
                }
            }
            catch
            {
            }

            try
            {
                if (contextMenuStrip1 != null && !contextMenuStrip1.IsDisposed)
                {
                    contextMenuStrip1.Opening -= contextMenuStrip1_Opening;
                    ClearTrayMenuItems();
                }
            }
            catch
            {
            }

            try
            {
                if (notifyIcon1 != null)
                {
                    notifyIcon1.Visible = false;
                    notifyIcon1.BalloonTipClicked -= notifyIcon1_BalloonTipClicked;
                    notifyIcon1.MouseDoubleClick -= notifyIcon1_MouseDoubleClick;
                    notifyIcon1.MouseClick -= notifyIcon1_MouseClick;
                }
            }
            catch
            {
            }
        }

        private void MainForm_FormClosed(object? sender, FormClosedEventArgs e)
        {
            StopRuntimeUi();

            try
            {
                tabControl1.ControlRemoved -= TabControl1_ControlRemoved;
            }
            catch
            {
            }

            var entries = _twitchUserTabs.ToList();
            _twitchUserTabs.Clear();
            foreach (var entry in entries)
            {
                try
                {
                    entry.Key.Disposed -= TabPage_Disposed;
                }
                catch
                {
                }

                try
                {
                    entry.Value.Dispose();
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error disposing user tab");
                }
            }
        }

        private void MainForm_FormClosing(object? sender, FormClosingEventArgs e)
        {
            try
            {
                SaveUiState();
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Unable to save window state");
            }

            if (!_exitRequested && e.CloseReason == CloseReason.UserClosing && IsCloseToTrayEnabled())
            {
                e.Cancel = true;
                putInTray();
                return;
            }

            UnsubscribeNotificationEvents();

            foreach (var twitchUser in _twitchUsers)
            {
                try
                {
                    twitchUser.RequestStop();
                }
                catch (Exception ex)
                {
                    _logger?.LogError(ex, "Error stopping bot for {Login}", twitchUser.Login);
                }
            }
        }

        private void buttonSettings_Click(object? sender, EventArgs e)
        {
            try
            {
                using var form = new SettingsForm(_settingsManager, _notificationService, _logger);
                if (form.ShowDialog(this) == DialogResult.OK)
                {
                    ReloadSettingsUi();
                    SetTransientStatus("Settings saved");
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unable to open settings dialog");
                MessageBox.Show(this, "Unable to open settings.", "TwitchDropsBot", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void buttonOpenLogs_Click(object? sender, EventArgs e)
        {
            OpenFolder(ConfigPathHelper.GetLogsDirectory());
        }

        private void buttonOpenConfig_Click(object? sender, EventArgs e)
        {
            OpenFolder(ConfigPathHelper.GetConfigDirectory());
        }

        private void OpenFolder(string path)
        {
            try
            {
                Directory.CreateDirectory(path);
                Process.Start(new ProcessStartInfo
                {
                    FileName = path,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Unable to open folder");
                MessageBox.Show(this, $"Unable to open folder: {path}", "TwitchDropsBot", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void checkBoxStartup_CheckedChanged(object sender, EventArgs e)
        {
            if (_initializing)
            {
                return;
            }

            var new_botSettings = _settingsManager.Read();

            new_botSettings.LaunchOnStartup = checkBoxStartup.Checked;
            if (!SetStartup(new_botSettings.LaunchOnStartup))
            {
                var wasInitializing = _initializing;
                _initializing = true;
                try
                {
                    checkBoxStartup.Checked = !checkBoxStartup.Checked;
                }
                finally
                {
                    _initializing = wasInitializing;
                }
                return;
            }

            _settingsManager.Save(new_botSettings);
        }

        private bool SetStartup(bool enable)
        {
            try
            {
                using var rk = Registry.CurrentUser.OpenSubKey(
                    "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Run", writable: true);
                if (rk == null)
                {
                    _logger?.LogWarning("Unable to open startup registry key");
                    return false;
                }

                if (enable)
                {
                    rk.SetValue(StartupRegistration.RegistryValueName, StartupRegistration.BuildCommand(Application.ExecutablePath));
                }
                else
                {
                    rk.DeleteValue(StartupRegistration.RegistryValueName, throwOnMissingValue: false);
                }

                return true;
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Unable to update startup registration");
                return false;
            }
        }

        private void checkBoxFavourite_CheckedChanged(object sender, EventArgs e)
        {
            if (_initializing)
            {
                return;
            }

            var new_botSettings = _settingsManager.Read();
            new_botSettings.TwitchSettings ??= new TwitchSettings();

            new_botSettings.TwitchSettings.OnlyFavouriteGames = checkBoxFavourite.Checked;

            _settingsManager.Save(new_botSettings);
        }

        private void buttonAdd_Click(object sender, EventArgs e)
        {
            string gameName = textBoxNameOfGame.Text.Trim();

            if (string.IsNullOrEmpty(gameName))
                return;

            var settings = _settingsManager.Read();
            if (settings.FavouriteGames.Contains(gameName))
            {
                RefreshFavouriteGamesList(settings.FavouriteGames);
                FavGameListBox.SelectedItem = gameName;
                return;
            }

            settings.FavouriteGames.Add(gameName);
            _settingsManager.Save(settings);

            RefreshFavouriteGamesList(settings.FavouriteGames);
            FavGameListBox.SelectedItem = gameName;
        }

        private void buttonDelete_Click(object sender, EventArgs e)
        {
            if (FavGameListBox.SelectedItem == null)
                return;

            string gameName = FavGameListBox.SelectedItem.ToString() ?? string.Empty;
            var settings = _settingsManager.Read();
            if (settings.FavouriteGames.Remove(gameName))
            {
                _settingsManager.Save(settings);
            }

            RefreshFavouriteGamesList(settings.FavouriteGames);
        }

        private void buttonUp_Click(object sender, EventArgs e)
        {
            if (FavGameListBox.SelectedItem == null)
                return;

            string gameName = FavGameListBox.SelectedItem.ToString() ?? string.Empty;
            var settings = _settingsManager.Read();
            int index = settings.FavouriteGames.IndexOf(gameName);
            if (index <= 0)
            {
                RefreshFavouriteGamesList(settings.FavouriteGames);
                return;
            }

            settings.FavouriteGames.RemoveAt(index);
            settings.FavouriteGames.Insert(index - 1, gameName);
            _settingsManager.Save(settings);

            RefreshFavouriteGamesList(settings.FavouriteGames);
            if (index - 1 < FavGameListBox.Items.Count)
                FavGameListBox.SelectedIndex = index - 1;
        }

        private void buttonDown_Click(object sender, EventArgs e)
        {
            if (FavGameListBox.SelectedItem == null)
                return;

            string gameName = FavGameListBox.SelectedItem.ToString() ?? string.Empty;
            var settings = _settingsManager.Read();
            int index = settings.FavouriteGames.IndexOf(gameName);
            if (index < 0 || index >= settings.FavouriteGames.Count - 1)
            {
                RefreshFavouriteGamesList(settings.FavouriteGames);
                return;
            }

            settings.FavouriteGames.RemoveAt(index);
            settings.FavouriteGames.Insert(index + 1, gameName);
            _settingsManager.Save(settings);

            RefreshFavouriteGamesList(settings.FavouriteGames);
            if (index + 1 < FavGameListBox.Items.Count)
                FavGameListBox.SelectedIndex = index + 1;
        }

        private void buttonAddNewAccount_Click(object sender, EventArgs e)
        {
            // Open auth device popup
            AuthDevice authDevice = new AuthDevice(_botSettings, _logger, _settingsManager);
            authDevice.ShowDialog();

            if (authDevice.DialogResult == DialogResult.Cancel || authDevice.DialogResult == DialogResult.Abort)
            {
                authDevice.Dispose();
                return;
            }

            // Create a bot for the new user
            var userSettings = _botSettings.CurrentValue.TwitchSettings.TwitchUsers.Last();
            var twitchUser = _userFactory.CreateTwitchUser(userSettings, true);
            _twitchUsers.Add(twitchUser);
            _ = twitchUser.StartBot();

            tabControl1.TabPages.Add(CreateTabPage(twitchUser));
        }

        private void buttonPutInTray_Click(object sender, EventArgs e)
        {
            putInTray();
        }

        private void CheckBoxMinimizeInTrayCheckedChanged(object sender, EventArgs e)
        {
            if (_initializing)
            {
                return;
            }

            var new_botSettings = _settingsManager.Read();
            new_botSettings.MinimizeInTray = checkBoxMinimizeInTray.Checked;
            _settingsManager.Save(new_botSettings);
        }

        private void checkBoxConnectedAccounts_CheckedChanged(object sender, EventArgs e)
        {
            if (_initializing)
            {
                return;
            }

            var new_botSettings = _settingsManager.Read();
            new_botSettings.TwitchSettings ??= new TwitchSettings();
            new_botSettings.TwitchSettings.OnlyConnectedAccounts = checkBoxConnectedAccounts.Checked;
            _settingsManager.Save(new_botSettings);
        }
    }
}
