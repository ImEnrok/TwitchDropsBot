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
        private readonly UpdateService _updateService;
        private readonly List<TwitchUser> _twitchUsers = new();
        private readonly Dictionary<TabPage, TwitchUserTab> _twitchUserTabs = new();
        private bool _initializing;
        private bool _exitRequested;
        private bool _suppressInitialShow;
        private bool _trayBalloonShown;
        private bool _notificationSubscribed;
        private bool _startupAborted;
        private bool _accountActionInProgress;
        private bool _hotkeysEnabled;
        private bool _showDebugLogs;
        private int _startupUpdateCheckStarted;
        private int _restoredSelectedTabIndex = -1;
        private System.Windows.Forms.Timer? _statusTimer;
        private string? _transientStatusText;
        private DateTime _transientStatusUntilUtc;
        private TabPage? _placeholderTabPage;
        private Label? _placeholderLabel;
        private ContextMenuStrip? _disabledAccountsMenu;
        private ToolTip? _accountToolTip;

        private Button _buttonSettings = null!;
        private Button _buttonOpenLogs = null!;
        private Button _buttonOpenConfig = null!;
        private Button _buttonToggleAccount = null!;
        private Button _buttonReloginAccount = null!;
        private Button _buttonEnableDisabled = null!;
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
            _updateService = new UpdateService(_logger);

            try
            {
                var initialSettings = _settingsManager.Read();
                LocalizationService.SetLanguage(initialSettings.Language);
                ThemeManager.ApplyTheme(ThemeManager.ParseMode(initialSettings.Theme));
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, "Unable to apply startup preferences");
            }

            InitializeComponent();
            InitializeAdditionalUiControls();
            this.FormClosing += MainForm_FormClosing;
            this.FormClosed += MainForm_FormClosed;
            this.Shown += MainForm_Shown;
            tabControl1.ControlRemoved += TabControl1_ControlRemoved;
            var uiVersion = TwitchDropsBot.Core.VersionHelper.GetUIVersion(Assembly.GetExecutingAssembly());
            var coreVersion = TwitchDropsBot.Core.VersionHelper.GetCoreVersion();
            this.Text = $"TwitchDropsBot - UI: {uiVersion} | Core: {coreVersion}";
            this.SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
            this.UpdateStyles();

            var authDialogShown = false;
            var startupSettings = _settingsManager.Read();
            while ((startupSettings.TwitchSettings?.TwitchUsers?.Count ?? 0) == 0)
            {
                _logger.LogInformation("No users found in the configuration file.");
                _logger.LogInformation("Login process will start.");

                var beforeAuth = SnapshotConfiguredUsers();
                var addedUser = PromptForAccount(beforeAuth);
                authDialogShown = true;
                if (addedUser == null)
                {
                    _startupAborted = true;
                    return;
                }

                startupSettings = _settingsManager.Read();
                if ((startupSettings.TwitchSettings?.TwitchUsers?.Count ?? 0) == 0)
                    break;
            }

            _suppressInitialShow = _launchArguments.StartMinimized && !authDialogShown;

            var configuredUsers = _settingsManager.Read().TwitchSettings?.TwitchUsers ?? new List<TwitchUserSettings>();
            foreach (TwitchUserSettings userSettings in configuredUsers)
            {
                if (userSettings == null)
                    continue;

                if (!userSettings.Enabled)
                {
                    _logger.LogInformation($"User {userSettings.Login} is not enabled, skipping...");
                    continue;
                }

                var twitchUser = _userFactory.CreateTwitchUser(userSettings, true);
                _twitchUsers.Add(twitchUser);
                tabControl1.TabPages.Add(CreateTabPage(twitchUser));
                _ = StartUserBotAsync(twitchUser);
            }

            EnsurePlaceholderTabIfEmpty();
            ReloadSettingsUi();
            RestoreUiState();
            InitializeRuntimeUi();
            ApplyLocalization();

#if DEBUG
            AllocConsole();
#endif
        }

        private static string L(string key, params object[] args) => LocalizationService.T(key, args);

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            ApplyThemeFromSettings();
            ApplyLocalizationFromSettings();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (_startupAborted)
                return;

            try
            {
                BeginInvoke(new Action(() =>
                {
                    if (IsDisposed || Disposing || _startupAborted || _exitRequested)
                        return;
                    StartStartupUpdateCheck();
                }));
            }
            catch (InvalidOperationException)
            {
            }
        }

        /// <summary>
        /// Re-reads the theme setting and restyles the main window, open tabs and tray menu.
        /// </summary>
        public void ApplyThemeFromSettings()
        {
            try
            {
                var settings = _settingsManager.Read();
                ThemeManager.ApplyTheme(ThemeManager.ParseMode(settings.Theme));
                ThemeManager.Apply(this);
                ThemeManager.ApplyToolStrip(contextMenuStrip1);
                if (_statusErrorLabel != null && !_statusErrorLabel.IsDisposed)
                {
                    _statusErrorLabel.ForeColor = ThemeManager.ErrorColor;
                }

                foreach (var tab in _twitchUserTabs.Values.ToList())
                {
                    if (tab != null && !tab.IsDisposed && !tab.Disposing)
                    {
                        tab.ApplyAppearance();
                    }
                }

                RebuildTrayMenu();
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, "Unable to apply theme");
            }
        }

        /// <summary>
        /// Re-reads the language setting and updates the main window, open tabs and tray menu.
        /// </summary>
        public void ApplyLocalizationFromSettings()
        {
            try
            {
                var settings = _settingsManager.Read();
                LocalizationService.SetLanguage(settings.Language);
                ApplyLocalization();
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, "Unable to apply localization");
            }
        }

        private void ApplyLocalization()
        {
            try
            {
                groupBox1.Text = L("main.group.settings");
                checkBoxFavourite.Text = L("main.check.onlyFavourite");
                checkBoxStartup.Text = L("main.check.startup");
                checkBoxMinimizeInTray.Text = L("main.check.minimizeInTray");
                checkBoxConnectedAccounts.Text = L("main.check.onlyConnected");
                buttonUp.Text = L("main.button.up");
                buttonDown.Text = L("main.button.down");
                buttonAdd.Text = L("main.button.add");
                buttonDelete.Text = L("main.button.delete");
                buttonAddNewAccount.Text = L("main.button.addNewAccount");
                buttonPutInTray.Text = L("main.button.putInTray");

                _buttonSettings.Text = L("main.button.settings");
                _buttonOpenLogs.Text = L("main.button.openLogs");
                _buttonOpenConfig.Text = L("main.button.openConfig");
                _buttonReloginAccount.Text = L("main.button.relogin");
                _buttonEnableDisabled.Text = L("main.button.enable");

                if (_accountToolTip != null)
                {
                    _accountToolTip.SetToolTip(_buttonToggleAccount, L("main.tooltip.toggleAccount"));
                    _accountToolTip.SetToolTip(_buttonReloginAccount, L("main.tooltip.relogin"));
                    _accountToolTip.SetToolTip(_buttonEnableDisabled, L("main.tooltip.enableDisabled"));
                }

                if (notifyIcon1 != null)
                {
                    notifyIcon1.BalloonTipTitle = L("app.title");
                    notifyIcon1.BalloonTipText = L("main.tray.balloonText");
                }

                if (_placeholderTabPage != null && !_placeholderTabPage.IsDisposed)
                {
                    _placeholderTabPage.Text = L("main.placeholder.tab");
                    if (_placeholderLabel != null && !_placeholderLabel.IsDisposed)
                    {
                        _placeholderLabel.Text = L("main.placeholder.text");
                    }
                }

                UpdateAccountControlsState();
                UpdateAggregateStatus();
                foreach (var tab in _twitchUserTabs.Values.ToList())
                {
                    if (tab != null && !tab.IsDisposed && !tab.Disposing)
                    {
                        tab.RefreshLocalization();
                    }
                }

                RebuildTrayMenu();
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, "Unable to localize main window");
            }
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
                Text = L("main.button.settings"),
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
                Text = L("main.button.openLogs"),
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
                Text = L("main.button.openConfig"),
                UseVisualStyleBackColor = true
            };
            _buttonOpenConfig.Click += buttonOpenConfig_Click;

            _buttonToggleAccount = new Button
            {
                Anchor = AnchorStyles.Top | AnchorStyles.Left,
                Location = new Point(6, 214),
                Name = "buttonToggleAccount",
                Size = new Size(189, 23),
                TabIndex = 18,
                Text = L("main.button.toggleAccount"),
                UseVisualStyleBackColor = true
            };
            _buttonToggleAccount.Click += buttonToggleAccount_Click;

            _buttonReloginAccount = new Button
            {
                Anchor = AnchorStyles.Top | AnchorStyles.Left,
                Location = new Point(6, 240),
                Name = "buttonReloginAccount",
                Size = new Size(189, 23),
                TabIndex = 19,
                Text = L("main.button.relogin"),
                UseVisualStyleBackColor = true
            };
            _buttonReloginAccount.Click += buttonReloginAccount_Click;

            _buttonEnableDisabled = new Button
            {
                Anchor = AnchorStyles.Top | AnchorStyles.Left,
                Location = new Point(6, 266),
                Name = "buttonEnableDisabled",
                Size = new Size(189, 23),
                TabIndex = 20,
                Text = L("main.button.enable"),
                UseVisualStyleBackColor = true
            };
            _buttonEnableDisabled.Click += buttonEnableDisabled_Click;

            _accountToolTip = new ToolTip(components);
            _accountToolTip.SetToolTip(_buttonToggleAccount, L("main.tooltip.toggleAccount"));
            _accountToolTip.SetToolTip(_buttonReloginAccount, L("main.tooltip.relogin"));
            _accountToolTip.SetToolTip(_buttonEnableDisabled, L("main.tooltip.enableDisabled"));

            groupBox1.Controls.Add(_buttonSettings);
            groupBox1.Controls.Add(_buttonOpenLogs);
            groupBox1.Controls.Add(_buttonOpenConfig);
            groupBox1.Controls.Add(_buttonToggleAccount);
            groupBox1.Controls.Add(_buttonReloginAccount);
            groupBox1.Controls.Add(_buttonEnableDisabled);
            tabControl1.SelectedIndexChanged += TabControl1_SelectedIndexChanged;

            _statusSummaryLabel = new ToolStripStatusLabel
            {
                Name = "statusSummaryLabel",
                Text = L("main.status.noAccounts"),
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
            notifyIcon1.BalloonTipTitle = L("app.title");
            notifyIcon1.BalloonTipText = L("main.tray.balloonText");
            notifyIcon1.BalloonTipClicked += notifyIcon1_BalloonTipClicked;
            notifyIcon1.MouseDoubleClick += notifyIcon1_MouseDoubleClick;
            notifyIcon1.Visible = true;

            contextMenuStrip1.Opening += contextMenuStrip1_Opening;

            SubscribeNotificationEvents();

            _statusTimer = new System.Windows.Forms.Timer(components) { Interval = StatusTimerIntervalMs };
            _statusTimer.Tick += StatusTimer_Tick;
            _statusTimer.Start();

            UpdateAggregateStatus();
            UpdateAccountControlsState();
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
                _hotkeysEnabled = settings.HotkeysEnabled;
                _showDebugLogs = settings.ShowDebugLogs;
                FillFavouriteGamesList(settings.FavouriteGames);
            }
            finally
            {
                _initializing = wasInitializing;
            }

            ApplyShowDebugLogsToTabs();
            UpdateAccountControlsState();
        }

        private void ApplyShowDebugLogsToTabs()
        {
            foreach (var tab in _twitchUserTabs.Values.ToList())
            {
                if (tab != null && !tab.IsDisposed && !tab.Disposing)
                {
                    tab.SetShowDebugLogs(_showDebugLogs);
                }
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
                if (!_hotkeysEnabled)
                    return base.ProcessCmdKey(ref msg, keyData);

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
                        ? L("main.status.noAccounts")
                        : LocalizationService.FormatStatusCounts(statuses);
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
                    var tooltip = LocalizationService.FormatTrayTooltip(statuses);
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
                return LocalizationService.FormatLastError(activeUser.Login, activeUser.LastError);

            var candidate = users
                .Where(user => !string.IsNullOrWhiteSpace(user.LastError))
                .OrderByDescending(user => user.LastErrorAt ?? DateTime.MinValue)
                .FirstOrDefault();
            return candidate == null
                ? string.Empty
                : LocalizationService.FormatLastError(candidate.Login, candidate.LastError);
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

            var openItem = new ToolStripMenuItem(L("main.tray.open"));
            openItem.Click += (_, _) => ShowFromTray();
            contextMenuStrip1.Items.Add(openItem);

            var users = _twitchUsers.ToList();
            if (users.Count == 0)
            {
                contextMenuStrip1.Items.Add(new ToolStripMenuItem(L("main.tray.noAccounts")) { Enabled = false });
            }
            else
            {
                contextMenuStrip1.Items.Add(new ToolStripSeparator());
                foreach (var user in users)
                {
                    var game = user.CurrentCampaign?.Game?.DisplayName ?? user.CurrentCampaign?.Game?.Name;
                    var line = LocalizationService.FormatAccountLine(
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

            var pauseTenMinutes = new ToolStripMenuItem(L("main.tray.pause10"));
            pauseTenMinutes.Click += (_, _) => PauseAll(TimeSpan.FromMinutes(10));
            contextMenuStrip1.Items.Add(pauseTenMinutes);

            var pauseOneHour = new ToolStripMenuItem(L("main.tray.pause1h"));
            pauseOneHour.Click += (_, _) => PauseAll(TimeSpan.FromHours(1));
            contextMenuStrip1.Items.Add(pauseOneHour);

            var pauseEightHours = new ToolStripMenuItem(L("main.tray.pause8h"));
            pauseEightHours.Click += (_, _) => PauseAll(TimeSpan.FromHours(8));
            contextMenuStrip1.Items.Add(pauseEightHours);

            var resumeAll = new ToolStripMenuItem(L("main.tray.resumeAll"));
            resumeAll.Click += (_, _) => ResumeAll();
            contextMenuStrip1.Items.Add(resumeAll);

            contextMenuStrip1.Items.Add(new ToolStripSeparator());

            var refreshCurrent = new ToolStripMenuItem(L("main.tray.refreshCurrent"))
            {
                Enabled = GetActiveUserTab() != null
            };
            refreshCurrent.Click += (_, _) => RefreshActiveTabInventory();
            contextMenuStrip1.Items.Add(refreshCurrent);

            var refreshAll = new ToolStripMenuItem(L("main.tray.refreshAll"))
            {
                Enabled = _twitchUserTabs.Values.Any(tab => tab != null && !tab.IsDisposed && !tab.Disposing)
            };
            refreshAll.Click += (_, _) => RefreshAllInventories();
            contextMenuStrip1.Items.Add(refreshAll);

            contextMenuStrip1.Items.Add(new ToolStripSeparator());

            var exitItem = new ToolStripMenuItem(L("main.tray.exit"));
            exitItem.Click += (_, _) => ExitFromTray();
            contextMenuStrip1.Items.Add(exitItem);

            ThemeManager.ApplyToolStrip(contextMenuStrip1);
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
                var safeTitle = string.IsNullOrWhiteSpace(title) ? L("app.title") : title.Trim();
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
                    notifyIcon1.BalloonTipTitle = L("app.title");
                    notifyIcon1.BalloonTipText = L("main.tray.balloonText");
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
            userTab.SetShowDebugLogs(_showDebugLogs);
            var tabPage = userTab.TabPage;
            _twitchUserTabs[tabPage] = userTab;
            tabPage.Disposed += TabPage_Disposed;

            try
            {
                ThemeManager.ApplyControlTree(tabPage);
                userTab.RefreshLocalization();
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, "Unable to apply appearance to user tab");
            }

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
                _disabledAccountsMenu?.Dispose();
                _disabledAccountsMenu = null;
            }
            catch
            {
            }

            try
            {
                _accountToolTip?.Dispose();
                _accountToolTip = null;
            }
            catch
            {
            }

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

        private void MainForm_Shown(object? sender, EventArgs e)
        {
            if (_startupAborted)
            {
                _exitRequested = true;
                Close();
                return;
            }

            StartStartupUpdateCheck();
        }

        private void StartStartupUpdateCheck()
        {
            if (Interlocked.Exchange(ref _startupUpdateCheckStarted, 1) == 1)
                return;

            if (_startupAborted || _exitRequested)
                return;

            bool checkEnabled;
            try
            {
                checkEnabled = _settingsManager.Read().CheckForUpdatesOnStartup;
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, "Unable to read update check preference");
                return;
            }

            if (!checkEnabled)
                return;

            _ = Task.Run(async () =>
            {
                try
                {
                    var info = await _updateService.CheckAsync().ConfigureAwait(false);
                    if (info is null || !info.IsNewer)
                        return;
                    if (IsDisposed || Disposing || !IsHandleCreated)
                        return;

                    void ShowUpdateNotification()
                    {
                        if (IsDisposed || Disposing)
                            return;

                        var version = info.LatestVersion;
                        var text = $"{version.Major}.{version.Minor}.{version.Build}";
                        if (version.Revision > 0)
                            text += "." + version.Revision;
                        var message = string.Format(L("app.update.available"), "v" + text);
                        ShowNotificationBalloon(L("app.update.title"), message);
                        SetTransientStatus(message, 10);
                    }

                    if (InvokeRequired)
                        BeginInvoke(new Action(ShowUpdateNotification));
                    else
                        ShowUpdateNotification();
                }
                catch (Exception ex)
                {
                    _logger?.LogDebug(ex, "Startup update check failed");
                }
            });
        }

        private void MainForm_FormClosing(object? sender, FormClosingEventArgs e)
        {
            if (_startupAborted)
            {
                _exitRequested = true;
                return;
            }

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
                using var form = new SettingsForm(
                    _settingsManager,
                    _notificationService,
                    _logger,
                    RemoveAccountFromSettingsAsync);
                var result = form.ShowDialog(this);
                ReloadSettingsUi();
                if (result == DialogResult.OK)
                {
                    ApplyThemeFromSettings();
                    ApplyLocalizationFromSettings();
                    SetTransientStatus(L("main.status.settingsSaved"));
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unable to open settings dialog");
                MessageBox.Show(this, L("main.dialog.settingsError"), L("app.title"), MessageBoxButtons.OK, MessageBoxIcon.Error);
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
                MessageBox.Show(this, L("main.dialog.openFolderError", path), L("app.title"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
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

        private async void buttonAddNewAccount_Click(object? sender, EventArgs e)
        {
            await AddOrReloginAccountAsync();
        }

        private async void buttonReloginAccount_Click(object? sender, EventArgs e)
        {
            await AddOrReloginAccountAsync();
        }

        private async void buttonToggleAccount_Click(object? sender, EventArgs e)
        {
            await RunAccountActionAsync(ToggleSelectedAccountAsync);
        }

        private void buttonEnableDisabled_Click(object? sender, EventArgs e)
        {
            if (_accountActionInProgress)
                return;

            try
            {
                _disabledAccountsMenu?.Dispose();
                _disabledAccountsMenu = null;

                var menu = new ContextMenuStrip();
                var disabledAccounts = TwitchAccountSettingsEditor.GetDisabled(_settingsManager.Read());
                if (disabledAccounts.Count == 0)
                {
                    menu.Items.Add(new ToolStripMenuItem(L("main.menu.noDisabledAccounts")) { Enabled = false });
                }
                else
                {
                    foreach (var account in disabledAccounts)
                    {
                        var login = string.IsNullOrWhiteSpace(account.Login) ? account.Id : account.Login;
                        var item = new ToolStripMenuItem(L("main.menu.enableAccount", login));
                        var target = account;
                        item.Click += async (_, _) => await RunAccountActionAsync(() => EnableAccountAsync(target));
                        menu.Items.Add(item);
                    }
                }

                ThemeManager.ApplyToolStrip(menu);
                _disabledAccountsMenu = menu;
                menu.Show(_buttonEnableDisabled, new Point(0, _buttonEnableDisabled.Height));
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Unable to build disabled accounts menu");
            }
        }

        private void TabControl1_SelectedIndexChanged(object? sender, EventArgs e)
        {
            UpdateAccountControlsState();
        }

        private TwitchUserSettings? PromptForAccount(IReadOnlyList<TwitchUserSettings> beforeAuth)
        {
            using var authDevice = new AuthDevice(_botSettings, _logger, _settingsManager);
            var result = authDevice.ShowDialog(IsHandleCreated ? this : null);
            if (result != DialogResult.OK)
            {
                // Cancel or Abort must not create or modify tabs.
                return null;
            }

            if (authDevice.AddedUser != null)
                return authDevice.AddedUser;

            var afterAuth = SnapshotConfiguredUsers();
            return TwitchAccountSettingsEditor.ResolveAuthenticatedUser(null, beforeAuth, afterAuth);
        }

        private async Task AddOrReloginAccountAsync()
        {
            if (_accountActionInProgress)
                return;

            var beforeAuth = SnapshotConfiguredUsers();
            var addedUser = PromptForAccount(beforeAuth);
            if (addedUser == null)
            {
                _logger.LogWarning("Authentication dialog closed without a resolved account");
                return;
            }

            if (string.IsNullOrWhiteSpace(addedUser.Id) && string.IsNullOrWhiteSpace(addedUser.Login))
            {
                _logger.LogWarning("Authentication completed without account identifiers");
                SetTransientStatus(L("main.status.unableDetermineAccount"));
                return;
            }

            await RunAccountActionAsync(() => ApplyAuthenticatedUserAsync(addedUser));
        }

        private async Task ApplyAuthenticatedUserAsync(TwitchUserSettings authenticated)
        {
            var activeUser = FindActiveUser(authenticated.Id, authenticated.Login);
            if (activeUser != null)
            {
                await StopUserAsync(activeUser);
                RemoveUserTabAndFromList(activeUser);
            }

            var stored = FindConfiguredUser(authenticated.Id, authenticated.Login);
            if (stored == null || !stored.Enabled)
            {
                _settingsManager.Update(settings =>
                {
                    var existing = TwitchAccountSettingsEditor.Find(settings, authenticated.Id, authenticated.Login);
                    if (existing != null)
                        existing.Enabled = true;
                    else
                        TwitchAccountSettingsEditor.Upsert(settings, authenticated);
                });
                stored = FindConfiguredUser(authenticated.Id, authenticated.Login) ?? authenticated;
                stored.Enabled = true;
            }

            CreateUserSession(stored);
            SetTransientStatus(L("main.status.signedInAs", stored.Login));
        }

        private async Task ToggleSelectedAccountAsync()
        {
            var activeTab = GetActiveUserTab();
            if (activeTab == null)
                return;

            var user = activeTab.User;
            var settings = FindConfiguredUser(user.Id, user.Login);
            if (settings == null)
            {
                SetTransientStatus(L("main.status.accountNotFound"));
                return;
            }

            if (settings.Enabled)
                await DisableAccountAsync(user);
            else
                await EnableAccountAsync(settings);
        }

        private async Task DisableAccountAsync(TwitchUser user)
        {
            var updated = false;
            _settingsManager.Update(settings =>
            {
                updated = TwitchAccountSettingsEditor.SetEnabled(settings, user.Id, user.Login, false);
            });

            if (!updated)
            {
                SetTransientStatus(L("main.status.accountNotFound"));
                return;
            }

            await StopUserAsync(user);
            RemoveUserTabAndFromList(user);
            EnsurePlaceholderTabIfEmpty();
            SetTransientStatus(L("main.status.accountDisabled", user.Login));
        }

        private Task EnableAccountAsync(TwitchUserSettings target)
        {
            var updated = false;
            _settingsManager.Update(settings =>
            {
                updated = TwitchAccountSettingsEditor.SetEnabled(settings, target.Id, target.Login, true);
            });

            if (!updated)
            {
                SetTransientStatus(L("main.status.accountNotFound"));
                return Task.CompletedTask;
            }

            var fresh = FindConfiguredUser(target.Id, target.Login);
            if (fresh == null || !fresh.Enabled)
            {
                SetTransientStatus(L("main.status.unableEnableAccount"));
                return Task.CompletedTask;
            }

            if (FindActiveUser(fresh.Id, fresh.Login) != null)
            {
                SetTransientStatus(L("main.status.accountAlreadyActive", fresh.Login));
                return Task.CompletedTask;
            }

            CreateUserSession(fresh);
            SetTransientStatus(L("main.status.accountEnabled", fresh.Login));
            return Task.CompletedTask;
        }

        private async Task<bool> RemoveAccountFromSettingsAsync(string id, string login, IWin32Window owner)
        {
            try
            {
                var settings = _settingsManager.Read();
                var configured = TwitchAccountSettingsEditor.Find(settings, id, login);
                if (configured == null)
                    return false;

                var removed = false;
                _settingsManager.Update(current =>
                {
                    removed = TwitchAccountSettingsEditor.Remove(current, configured.Id, configured.Login);
                });
                if (!removed)
                    return false;

                var active = _twitchUsers.FirstOrDefault(user =>
                    TwitchAccountSettingsEditor.Matches(user.Id, user.Login, configured.Id, configured.Login) ||
                    TwitchAccountSettingsEditor.Matches(user.Id, user.Login, id, login));
                if (active != null)
                {
                    await StopUserAsync(active);
                    RemoveUserTabAndFromList(active);
                    EnsurePlaceholderTabIfEmpty();
                }

                var display = string.IsNullOrWhiteSpace(configured.Login)
                    ? (string.IsNullOrWhiteSpace(configured.Id) ? login : configured.Id)
                    : configured.Login;
                SetTransientStatus(L("main.status.accountRemoved", display));
                return true;
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Unable to remove account from configuration");
                MessageBox.Show(owner ?? this, L("main.remove.failed"), L("app.title"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
        }

        private async Task RunAccountActionAsync(Func<Task> action)
        {
            if (_accountActionInProgress)
                return;

            _accountActionInProgress = true;
            UpdateAccountControlsState();
            try
            {
                await action();
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Account action failed");
                SetTransientStatus(L("main.status.accountActionFailed"));
            }
            finally
            {
                _accountActionInProgress = false;
                UpdateAccountControlsState();
                UpdateAggregateStatus();
            }
        }

        private TwitchUser CreateUserSession(TwitchUserSettings userSettings)
        {
            var twitchUser = _userFactory.CreateTwitchUser(userSettings, true);
            var tabPage = CreateTabPage(twitchUser);
            _twitchUsers.Add(twitchUser);
            AddUserTabPage(tabPage);
            _ = StartUserBotAsync(twitchUser);
            return twitchUser;
        }

        private void AddUserTabPage(TabPage tabPage)
        {
            RemovePlaceholderTab();
            tabControl1.TabPages.Add(tabPage);
            try
            {
                tabControl1.SelectedTab = tabPage;
            }
            catch
            {
            }
        }

        private void RemoveTabPage(TabPage page)
        {
            try
            {
                if (tabControl1.TabPages.Contains(page))
                    tabControl1.TabPages.Remove(page);
                else
                    DisposeTwitchUserTabForPage(page);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Unable to remove user tab");
            }

            try
            {
                if (!page.IsDisposed)
                    page.Dispose();
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, "Unable to dispose tab page");
            }
        }

        private void RemoveUserTabAndFromList(TwitchUser user)
        {
            var match = _twitchUserTabs.FirstOrDefault(pair => ReferenceEquals(pair.Value.User, user));
            if (match.Value != null)
                RemoveTabPage(match.Key);

            _twitchUsers.Remove(user);
        }

        private async Task StopUserAsync(TwitchUser user)
        {
            try
            {
                await user.StopAsync();
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Error stopping bot for {Login}", user.Login);
            }

            try
            {
                user.Close();
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Error closing bot resources for {Login}", user.Login);
            }
        }

        private async Task StartUserBotAsync(TwitchUser twitchUser)
        {
            try
            {
                await twitchUser.StartBot();
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Bot loop failed for {Login}", twitchUser.Login);
            }
        }

        private void EnsurePlaceholderTabIfEmpty()
        {
            if (IsDisposed || Disposing)
                return;
            if (_twitchUserTabs.Count > 0)
                return;

            if (_placeholderTabPage != null && !_placeholderTabPage.IsDisposed)
            {
                if (!tabControl1.TabPages.Contains(_placeholderTabPage))
                    tabControl1.TabPages.Add(_placeholderTabPage);
                return;
            }

            var page = new TabPage(L("main.placeholder.tab"));
            var label = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                Text = L("main.placeholder.text")
            };
            page.Controls.Add(label);
            _placeholderTabPage = page;
            _placeholderLabel = label;
            tabControl1.TabPages.Add(page);
            ThemeManager.ApplyControlTree(page);
        }

        private void RemovePlaceholderTab()
        {
            if (_placeholderTabPage == null)
                return;

            var page = _placeholderTabPage;
            _placeholderTabPage = null;
            _placeholderLabel = null;
            try
            {
                if (tabControl1.TabPages.Contains(page))
                    tabControl1.TabPages.Remove(page);
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, "Unable to remove placeholder tab");
            }

            try
            {
                if (!page.IsDisposed)
                    page.Dispose();
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, "Unable to dispose placeholder tab");
            }
        }

        private void UpdateAccountControlsState()
        {
            if (IsDisposed || Disposing)
                return;

            try
            {
                var activeTab = GetActiveUserTab();
                var busy = _accountActionInProgress;
                if (activeTab == null)
                {
                    SetAccountButton(_buttonToggleAccount, false, L("main.button.toggleAccount"));
                    SetAccountButton(_buttonReloginAccount, false, L("main.button.relogin"));
                }
                else
                {
                    var settings = FindConfiguredUser(activeTab.User.Id, activeTab.User.Login);
                    var enabled = settings?.Enabled ?? true;
                    SetAccountButton(_buttonToggleAccount, !busy, enabled ? L("main.button.toggleAccount") : L("main.button.enableAccount"));
                    SetAccountButton(_buttonReloginAccount, !busy, L("main.button.relogin"));
                }

                var hasDisabledAccounts = TwitchAccountSettingsEditor.GetDisabled(_settingsManager.Read()).Count > 0;
                SetAccountButton(_buttonEnableDisabled, !busy && hasDisabledAccounts, L("main.button.enable"));
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, "Unable to update account controls");
            }
        }

        private static void SetAccountButton(Button? button, bool enabled, string text)
        {
            if (button == null || button.IsDisposed || button.Disposing)
                return;

            if (button.Enabled != enabled)
                button.Enabled = enabled;
            if (!string.Equals(button.Text, text, StringComparison.Ordinal))
                button.Text = text;
        }

        private TwitchUser? FindActiveUser(string? id, string? login)
        {
            return _twitchUsers.FirstOrDefault(user => TwitchAccountSettingsEditor.Matches(user.Id, user.Login, id, login));
        }

        private TwitchUserSettings? FindConfiguredUser(string? id, string? login)
        {
            try
            {
                return TwitchAccountSettingsEditor.Find(_settingsManager.Read(), id, login);
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, "Unable to look up account settings");
                return null;
            }
        }

        private List<TwitchUserSettings> SnapshotConfiguredUsers()
        {
            try
            {
                return _settingsManager.Read().TwitchSettings?.TwitchUsers?
                    .Where(user => user != null)
                    .ToList() ?? new List<TwitchUserSettings>();
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, "Unable to snapshot account settings");
                return new List<TwitchUserSettings>();
            }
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
