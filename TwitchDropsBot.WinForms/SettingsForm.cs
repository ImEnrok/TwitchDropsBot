using System.ComponentModel;
using Microsoft.Extensions.Logging;
using TwitchDropsBot.Core.Platform.Shared.Services;
using TwitchDropsBot.Core.Platform.Shared.Settings;
using TwitchDropsBot.Core.Platform.Twitch.Settings;

namespace TwitchDropsBot.WinForms
{
    public sealed class SettingsForm : Form
    {
        private readonly SettingsManager _settingsManager;
        private readonly NotificationService _notificationService;
        private readonly ILogger? _logger;
        private readonly BotSettings _settings;
        private readonly SettingsDraft _draft;
        private readonly Container _components = new();
        private readonly ErrorProvider _errorProvider;

        private Panel _contentPanel = null!;
        private TableLayoutPanel _contentLayout = null!;
        private Button _saveButton = null!;
        private Button _cancelButton = null!;

        private TextBox _webhookTextBox = null!;
        private TextBox _telegramTokenTextBox = null!;
        private TextBox _telegramChatIdTextBox = null!;
        private TextBox _genericWebhookUrlTextBox = null!;
        private CheckBox _condensedNotificationsCheckBox = null!;
        private Button _testNotificationsButton = null!;

        private NumericUpDown _waitingSecondsNumeric = null!;
        private NumericUpDown _attemptToWatchNumeric = null!;
        private NumericUpDown _logLevelNumeric = null!;
        private CheckBox _showDebugLogsCheckBox = null!;
        private CheckBox _minimizeInTrayCheckBox = null!;
        private CheckBox _closeToTrayCheckBox = null!;
        private CheckBox _onlyFavouriteGamesCheckBox = null!;
        private CheckBox _onlyConnectedAccountsCheckBox = null!;
        private CheckBox _checkForUpdatesCheckBox = null!;
        private ComboBox _themeCombo = null!;
        private ComboBox _languageCombo = null!;

        private CheckBox _scheduleEnabledCheckBox = null!;
        private TextBox _scheduleStartTextBox = null!;
        private TextBox _scheduleEndTextBox = null!;

        private ListBox _avoidGamesListBox = null!;
        private TextBox _avoidGameTextBox = null!;
        private Button _addAvoidGameButton = null!;
        private Button _removeAvoidGameButton = null!;

        private ComboBox _accountsCombo = null!;
        private TextBox _preferredChannelsTextBox = null!;
        private TextBox _manualChannelTextBox = null!;
        private Label _noAccountsLabel = null!;
        private Button _removeAccountButton = null!;

        private Label _hotkeysStatusLabel = null!;
        private Button _hotkeysToggleButton = null!;
        private readonly Func<string, string, IWin32Window, Task<bool>>? _removeAccountAsync;

        private Button _exportProfileButton = null!;
        private Button _importProfileButton = null!;
        private Button _fullBackupButton = null!;
        private Button _restoreFullBackupButton = null!;

        private readonly UpdateService _updateService;
        private Label _updateCurrentVersionLabel = null!;
        private Label _updateStatusLabel = null!;
        private Label _updateNotesLabel = null!;
        private Button _checkForUpdatesButton = null!;
        private Button _installUpdateButton = null!;
        private Button _openReleasePageButton = null!;
        private UpdateInfo? _availableUpdate;
        private bool _updateCheckInProgress;
        private bool _updateInstallInProgress;

        private readonly List<AccountItem> _accounts = new();
        private string? _currentAccountKey;
        private bool _suppressAccountEvents;
        private bool _suppressPreferenceEvents;
        private bool _testInProgress;
        private ThemeMode _originalThemeMode;

        private static string L(string key, params object[] args) => LocalizationService.T(key, args);

        public SettingsForm(
            SettingsManager settingsManager,
            NotificationService notificationService,
            ILogger? logger = null,
            Func<string, string, IWin32Window, Task<bool>>? removeAccountAsync = null)
        {
            _settingsManager = settingsManager ?? throw new ArgumentNullException(nameof(settingsManager));
            _notificationService = notificationService ?? throw new ArgumentNullException(nameof(notificationService));
            _logger = logger;
            _removeAccountAsync = removeAccountAsync;

            _settings = _settingsManager.Read();
            _settings.TwitchSettings ??= new TwitchSettings();
            _settings.TwitchSettings.TwitchUsers ??= new List<TwitchUserSettings>();
            _draft = SettingsDraft.FromSettings(_settings);
            _originalThemeMode = ThemeManager.ParseMode(_settings.Theme);
            _updateService = new UpdateService(_logger);

            _errorProvider = new ErrorProvider(_components)
            {
                BlinkStyle = ErrorBlinkStyle.NeverBlink
            };

            InitializeLayout();
            _errorProvider.ContainerControl = this;
            LoadDraftIntoUi();
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            ThemeManager.Apply(this);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            if (DialogResult != DialogResult.OK)
            {
                try
                {
                    ThemeManager.ApplyToOpenForms(_originalThemeMode);
                }
                catch
                {
                }
            }
        }

        private void InitializeLayout()
        {
            Text = L("settings.title");
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(780, 700);
            MinimumSize = new Size(660, 520);

            _contentPanel = new Panel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true
            };

            _contentLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1,
                Padding = new Padding(12, 12, 12, 12)
            };
            _contentLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            _contentPanel.Controls.Add(_contentLayout);

            var buttonPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                FlowDirection = FlowDirection.RightToLeft,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(10, 8, 10, 8),
                WrapContents = false
            };

            _cancelButton = new Button
            {
                Text = L("settings.button.cancel"),
                AutoSize = true,
                MinimumSize = new Size(90, 28)
            };
            _saveButton = new Button
            {
                Text = L("settings.button.save"),
                AutoSize = true,
                MinimumSize = new Size(90, 28)
            };
            _cancelButton.Click += CancelButton_Click;
            _saveButton.Click += SaveButton_Click;
            ThemeManager.SetAccent(_saveButton);

            buttonPanel.Controls.Add(_cancelButton);
            buttonPanel.Controls.Add(_saveButton);

            AcceptButton = _saveButton;
            CancelButton = _cancelButton;

            AddSection(BuildNotificationsSection());
            AddSection(BuildGeneralSection());
            AddSection(BuildHotkeysSection());
            AddSection(BuildScheduleSection());
            AddSection(BuildAvoidGamesSection());
            AddSection(BuildAccountsSection());
            AddSection(BuildBackupSection());
            AddSection(BuildUpdatesSection());
            // Additional sections can be appended with AddSection(...).

            Controls.Add(_contentPanel);
            Controls.Add(buttonPanel);
        }

        private void AddSection(Control section)
        {
            var row = _contentLayout.RowCount;
            _contentLayout.RowCount = row + 1;
            _contentLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _contentLayout.Controls.Add(section, 0, row);
        }

        private static TableLayoutPanel CreateRowsLayout()
        {
            var layout = new TableLayoutPanel
            {
                ColumnCount = 2,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Top,
                Padding = new Padding(8)
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            return layout;
        }

        private static GroupBox CreateSectionGroup(string title, Control content)
        {
            var group = new GroupBox
            {
                Text = title,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, 0, 10)
            };
            content.Dock = DockStyle.Top;
            group.Controls.Add(content);
            return group;
        }

        private static void AddRow(TableLayoutPanel layout, string labelText, Control control, bool stretch = true)
        {
            var row = layout.RowCount;
            layout.RowCount = row + 1;
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var label = new Label
            {
                Text = labelText,
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Margin = new Padding(3, 6, 10, 3)
            };
            layout.Controls.Add(label, 0, row);

            if (stretch)
                control.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            layout.Controls.Add(control, 1, row);
        }

        private static void AddSpanRow(TableLayoutPanel layout, Control control, bool stretch = false)
        {
            var row = layout.RowCount;
            layout.RowCount = row + 1;
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            control.Anchor = stretch ? (AnchorStyles.Left | AnchorStyles.Right) : AnchorStyles.Left;
            layout.Controls.Add(control, 0, row);
            layout.SetColumnSpan(control, 2);
        }

        private static void AddCheckBoxRow(TableLayoutPanel layout, CheckBox checkBox)
        {
            checkBox.AutoSize = true;
            AddSpanRow(layout, checkBox);
        }

        private static NumericUpDown CreateNumeric(decimal minimum, decimal maximum)
        {
            return new NumericUpDown
            {
                Minimum = minimum,
                Maximum = maximum,
                DecimalPlaces = 0,
                Increment = 1,
                Width = 120,
                Anchor = AnchorStyles.Left
            };
        }

        private GroupBox BuildNotificationsSection()
        {
            var layout = CreateRowsLayout();

            _webhookTextBox = new TextBox { Name = "webhookTextBox" };
            AddRow(layout, L("settings.label.webhook"), _webhookTextBox);

            _telegramTokenTextBox = new TextBox { Name = "telegramTokenTextBox" };
            AddRow(layout, L("settings.label.telegramToken"), _telegramTokenTextBox);

            _telegramChatIdTextBox = new TextBox { Name = "telegramChatIdTextBox" };
            AddRow(layout, L("settings.label.telegramChatId"), _telegramChatIdTextBox);

            _genericWebhookUrlTextBox = new TextBox { Name = "genericWebhookUrlTextBox" };
            AddRow(layout, L("settings.label.genericWebhook"), _genericWebhookUrlTextBox);

            _condensedNotificationsCheckBox = new CheckBox { Text = L("settings.check.condensed") };
            AddCheckBoxRow(layout, _condensedNotificationsCheckBox);

            _testNotificationsButton = new Button
            {
                Text = L("settings.button.testNotifications"),
                AutoSize = true
            };
            _testNotificationsButton.Click += TestNotificationsButton_Click;
            AddSpanRow(layout, _testNotificationsButton);

            return CreateSectionGroup(L("settings.section.notifications"), layout);
        }

        private GroupBox BuildGeneralSection()
        {
            var layout = CreateRowsLayout();

            _waitingSecondsNumeric = CreateNumeric(
                (decimal)SettingsDraftValidator.MinWaitingSeconds,
                (decimal)SettingsDraftValidator.MaxWaitingSeconds);
            AddRow(layout, L("settings.label.waitingSeconds"), _waitingSecondsNumeric, stretch: false);

            _attemptToWatchNumeric = CreateNumeric(
                SettingsDraftValidator.MinAttemptToWatch,
                SettingsDraftValidator.MaxAttemptToWatch);
            AddRow(layout, L("settings.label.attemptToWatch"), _attemptToWatchNumeric, stretch: false);

            _logLevelNumeric = CreateNumeric(
                SettingsDraftValidator.MinLogLevel,
                SettingsDraftValidator.MaxLogLevel);
            AddRow(layout, L("settings.label.logLevel"), _logLevelNumeric, stretch: false);

            _showDebugLogsCheckBox = new CheckBox { Text = L("settings.check.showDebugLogs") };
            AddCheckBoxRow(layout, _showDebugLogsCheckBox);
            var debugLogsHint = new Label
            {
                Text = L("settings.hint.showDebugLogs"),
                AutoSize = true,
                MaximumSize = new Size(700, 0),
                ForeColor = SystemColors.GrayText
            };
            AddSpanRow(layout, debugLogsHint);

            _themeCombo = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 160,
                Anchor = AnchorStyles.Left
            };
            _themeCombo.Items.AddRange(new object[]
            {
                L("settings.theme.system"),
                L("settings.theme.light"),
                L("settings.theme.dark")
            });
            _themeCombo.SelectedIndexChanged += ThemeCombo_SelectedIndexChanged;
            AddRow(layout, L("settings.label.theme"), _themeCombo, stretch: false);

            _languageCombo = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 160,
                Anchor = AnchorStyles.Left
            };
            _languageCombo.Items.AddRange(new object[]
            {
                L("settings.language.english"),
                L("settings.language.russian")
            });
            AddRow(layout, L("settings.label.language"), _languageCombo, stretch: false);

            _minimizeInTrayCheckBox = new CheckBox { Text = L("settings.check.minimizeInTray") };
            AddCheckBoxRow(layout, _minimizeInTrayCheckBox);

            _closeToTrayCheckBox = new CheckBox { Text = L("settings.check.closeToTray") };
            AddCheckBoxRow(layout, _closeToTrayCheckBox);

            _onlyFavouriteGamesCheckBox = new CheckBox { Text = L("settings.check.onlyFavourite") };
            AddCheckBoxRow(layout, _onlyFavouriteGamesCheckBox);

            _onlyConnectedAccountsCheckBox = new CheckBox { Text = L("settings.check.onlyConnected") };
            AddCheckBoxRow(layout, _onlyConnectedAccountsCheckBox);

            _checkForUpdatesCheckBox = new CheckBox { Text = L("settings.check.checkForUpdates") };
            AddCheckBoxRow(layout, _checkForUpdatesCheckBox);

            return CreateSectionGroup(L("settings.section.general"), layout);
        }

        private void ThemeCombo_SelectedIndexChanged(object? sender, EventArgs e)
        {
            if (_suppressPreferenceEvents)
            {
                return;
            }

            try
            {
                var mode = ThemeModeForIndex(_themeCombo.SelectedIndex);
                ThemeManager.ApplyToOpenForms(mode);
                ThemeManager.Apply(this);
            }
            catch
            {
            }
        }

        private static ThemeMode ThemeModeForIndex(int index)
        {
            return index switch
            {
                1 => ThemeMode.Light,
                2 => ThemeMode.Dark,
                _ => ThemeMode.System
            };
        }

        private static int IndexForThemeMode(string? value)
        {
            return SettingsDraftMapper.NormalizeTheme(value) switch
            {
                "Light" => 1,
                "Dark" => 2,
                _ => 0
            };
        }

        private GroupBox BuildHotkeysSection()
        {
            var layout = CreateRowsLayout();

            var hint = new Label
            {
                Text = L("settings.hint.hotkeys"),
                AutoSize = true,
                MaximumSize = new Size(700, 0),
                ForeColor = SystemColors.GrayText
            };
            AddSpanRow(layout, hint);

            AddHotkeyRow(layout, "F5", L("settings.hotkeys.refresh"));
            AddHotkeyRow(layout, "Ctrl+F", L("settings.hotkeys.search"));
            AddHotkeyRow(layout, "Ctrl+1 ... Ctrl+9", L("settings.hotkeys.tabs"));
            AddHotkeyRow(layout, "Esc", L("settings.hotkeys.minimize"));

            _hotkeysStatusLabel = new Label
            {
                Name = "hotkeysStatusLabel",
                AutoSize = true,
                MaximumSize = new Size(700, 0)
            };
            AddSpanRow(layout, _hotkeysStatusLabel);

            _hotkeysToggleButton = new Button
            {
                Name = "hotkeysToggleButton",
                AutoSize = true
            };
            _hotkeysToggleButton.Click += HotkeysToggleButton_Click;
            AddSpanRow(layout, _hotkeysToggleButton);

            return CreateSectionGroup(L("settings.section.hotkeys"), layout);
        }

        private static void AddHotkeyRow(TableLayoutPanel layout, string keys, string description)
        {
            var descriptionLabel = new Label
            {
                Text = description,
                AutoSize = true
            };
            AddRow(layout, keys, descriptionLabel);
        }

        private void UpdateHotkeysUi()
        {
            if (_hotkeysToggleButton == null || _hotkeysToggleButton.IsDisposed)
                return;

            _hotkeysToggleButton.Text = _draft.HotkeysEnabled
                ? L("settings.button.deactivateHotkeys")
                : L("settings.button.activateHotkeys");
            if (_hotkeysStatusLabel != null && !_hotkeysStatusLabel.IsDisposed)
            {
                _hotkeysStatusLabel.Text = _draft.HotkeysEnabled
                    ? L("settings.hotkeys.status.active")
                    : L("settings.hotkeys.status.inactive");
            }
        }

        private void HotkeysToggleButton_Click(object? sender, EventArgs e)
        {
            try
            {
                var enabled = !_draft.HotkeysEnabled;
                _settingsManager.Update(settings => settings.HotkeysEnabled = enabled);
                _draft.HotkeysEnabled = enabled;
                UpdateHotkeysUi();
                _logger?.LogInformation("Hotkeys {State} from settings dialog", enabled ? "enabled" : "disabled");
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Unable to save hotkey preference");
                MessageBox.Show(
                    this,
                    L("settings.save.error"),
                    L("settings.title"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private GroupBox BuildScheduleSection()
        {
            var layout = CreateRowsLayout();

            _scheduleEnabledCheckBox = new CheckBox { Text = L("settings.check.scheduleEnabled") };
            AddCheckBoxRow(layout, _scheduleEnabledCheckBox);

            _scheduleStartTextBox = new TextBox
            {
                Name = "scheduleStartTextBox",
                Width = 100,
                MaxLength = 5,
                PlaceholderText = "HH:mm",
                Anchor = AnchorStyles.Left
            };
            AddRow(layout, L("settings.label.startTime"), _scheduleStartTextBox, stretch: false);

            _scheduleEndTextBox = new TextBox
            {
                Name = "scheduleEndTextBox",
                Width = 100,
                MaxLength = 5,
                PlaceholderText = "HH:mm",
                Anchor = AnchorStyles.Left
            };
            AddRow(layout, L("settings.label.endTime"), _scheduleEndTextBox, stretch: false);

            var hint = new Label
            {
                Text = L("settings.hint.schedule"),
                AutoSize = true,
                ForeColor = SystemColors.GrayText
            };
            AddSpanRow(layout, hint);

            return CreateSectionGroup(L("settings.section.schedule"), layout);
        }

        private GroupBox BuildAvoidGamesSection()
        {
            var layout = CreateRowsLayout();

            _avoidGamesListBox = new ListBox
            {
                Name = "avoidGamesListBox",
                Height = 110,
                IntegralHeight = false,
                SelectionMode = SelectionMode.One
            };
            AddSpanRow(layout, _avoidGamesListBox, stretch: true);

            _avoidGameTextBox = new TextBox
            {
                Name = "avoidGameTextBox",
                Dock = DockStyle.Fill
            };
            _avoidGameTextBox.KeyDown += AvoidGameTextBox_KeyDown;

            _addAvoidGameButton = new Button
            {
                Text = L("settings.button.add"),
                AutoSize = true
            };
            _addAvoidGameButton.Click += AddAvoidGameButton_Click;

            var inputLayout = new TableLayoutPanel
            {
                ColumnCount = 2,
                RowCount = 1,
                Dock = DockStyle.Top,
                Height = 30,
                Margin = new Padding(3)
            };
            inputLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            inputLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            inputLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            _addAvoidGameButton.Dock = DockStyle.Fill;
            inputLayout.Controls.Add(_avoidGameTextBox, 0, 0);
            inputLayout.Controls.Add(_addAvoidGameButton, 1, 0);
            AddSpanRow(layout, inputLayout, stretch: true);

            _removeAvoidGameButton = new Button
            {
                Text = L("settings.button.removeSelected"),
                AutoSize = true
            };
            _removeAvoidGameButton.Click += RemoveAvoidGameButton_Click;
            AddSpanRow(layout, _removeAvoidGameButton);

            var hint = new Label
            {
                Text = L("settings.hint.avoidedGames"),
                AutoSize = true,
                ForeColor = SystemColors.GrayText
            };
            AddSpanRow(layout, hint);

            return CreateSectionGroup(L("settings.section.avoidedGames"), layout);
        }

        private GroupBox BuildAccountsSection()
        {
            var layout = CreateRowsLayout();

            _accountsCombo = new ComboBox
            {
                Name = "accountsCombo",
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 220,
                Anchor = AnchorStyles.Left
            };
            _accountsCombo.DisplayMember = nameof(AccountItem.Display);
            _accountsCombo.SelectedIndexChanged += AccountsCombo_SelectedIndexChanged;
            AddRow(layout, L("settings.label.account"), _accountsCombo, stretch: false);

            _noAccountsLabel = new Label
            {
                Text = L("settings.label.noAccounts"),
                AutoSize = true,
                ForeColor = SystemColors.GrayText
            };
            AddSpanRow(layout, _noAccountsLabel);

            _preferredChannelsTextBox = new TextBox
            {
                Name = "preferredChannelsTextBox",
                Multiline = true,
                AcceptsReturn = true,
                ScrollBars = ScrollBars.Vertical,
                Height = 90
            };
            AddRow(layout, L("settings.label.preferredChannels"), _preferredChannelsTextBox);

            _manualChannelTextBox = new TextBox
            {
                Name = "manualChannelTextBox"
            };
            AddRow(layout, L("settings.label.manualChannel"), _manualChannelTextBox);

            var hint = new Label
            {
                Text = L("settings.hint.accounts"),
                AutoSize = true,
                MaximumSize = new Size(700, 0),
                ForeColor = SystemColors.GrayText
            };
            AddSpanRow(layout, hint);

            _removeAccountButton = new Button
            {
                Name = "removeAccountButton",
                Text = L("settings.button.removeAccount"),
                AutoSize = true,
                Margin = new Padding(3, 12, 3, 3)
            };
            _removeAccountButton.Click += RemoveAccountButton_Click;
            ThemeManager.SetDanger(_removeAccountButton);
            AddSpanRow(layout, _removeAccountButton);

            var removeHint = new Label
            {
                Text = L("settings.hint.removeAccount"),
                AutoSize = true,
                MaximumSize = new Size(700, 0),
                ForeColor = SystemColors.GrayText
            };
            AddSpanRow(layout, removeHint);

            return CreateSectionGroup(L("settings.section.accounts"), layout);
        }

        private void UpdateRemoveAccountButtonState()
        {
            if (_removeAccountButton == null || _removeAccountButton.IsDisposed)
                return;

            _removeAccountButton.Enabled = _removeAccountAsync != null && _accounts.Count > 0;
        }

        private async void RemoveAccountButton_Click(object? sender, EventArgs e)
        {
            if (_removeAccountAsync == null || _accountsCombo.SelectedItem is not AccountItem item)
                return;

            var confirmation = MessageBox.Show(
                this,
                L("main.remove.confirm.text", item.Display),
                L("main.remove.confirm.title"),
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);
            if (confirmation != DialogResult.Yes)
                return;

            _removeAccountButton.Enabled = false;
            try
            {
                var removed = await _removeAccountAsync(item.Id, item.Login, this);
                if (!removed || IsDisposed || Disposing)
                    return;

                _settings.TwitchSettings?.TwitchUsers.RemoveAll(user =>
                    user != null && TwitchAccountSettingsEditor.Matches(user.Id, user.Login, item.Id, item.Login));
                _draft.Users.Remove(item.Key);
                _accounts.Remove(item);

                _suppressAccountEvents = true;
                try
                {
                    _accountsCombo.Items.Remove(item);
                    _currentAccountKey = null;
                    if (_accountsCombo.Items.Count > 0)
                        _accountsCombo.SelectedIndex = 0;
                    _noAccountsLabel.Visible = _accounts.Count == 0;
                    _accountsCombo.Enabled = _accounts.Count > 0;
                    LoadAccountIntoUi();
                }
                finally
                {
                    _suppressAccountEvents = false;
                }
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Unable to remove account from settings dialog");
                if (!IsDisposed && !Disposing)
                {
                    MessageBox.Show(
                        this,
                        L("main.remove.failed"),
                        L("app.title"),
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                }
            }
            finally
            {
                if (!IsDisposed && !Disposing)
                    UpdateRemoveAccountButtonState();
            }
        }

        private GroupBox BuildBackupSection()
        {
            var layout = CreateRowsLayout();

            var buttonPanel = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Fill,
                WrapContents = true,
                Margin = new Padding(3)
            };

            _exportProfileButton = new Button
            {
                Name = "exportProfileButton",
                Text = L("settings.button.exportProfile"),
                AutoSize = true
            };
            _exportProfileButton.Click += ExportProfileButton_Click;

            _importProfileButton = new Button
            {
                Name = "importProfileButton",
                Text = L("settings.button.importProfile"),
                AutoSize = true
            };
            _importProfileButton.Click += ImportProfileButton_Click;

            _fullBackupButton = new Button
            {
                Name = "fullBackupButton",
                Text = L("settings.button.fullBackup"),
                AutoSize = true
            };
            _fullBackupButton.Click += FullBackupButton_Click;

            _restoreFullBackupButton = new Button
            {
                Name = "restoreFullBackupButton",
                Text = L("settings.button.restoreFullBackup"),
                AutoSize = true
            };
            _restoreFullBackupButton.Click += RestoreFullBackupButton_Click;

            buttonPanel.Controls.Add(_exportProfileButton);
            buttonPanel.Controls.Add(_importProfileButton);
            buttonPanel.Controls.Add(_fullBackupButton);
            buttonPanel.Controls.Add(_restoreFullBackupButton);
            AddSpanRow(layout, buttonPanel, stretch: true);

            var hint = new Label
            {
                Text = L("settings.hint.backup"),
                AutoSize = true,
                MaximumSize = new Size(700, 0),
                ForeColor = SystemColors.GrayText
            };
            AddSpanRow(layout, hint);

            return CreateSectionGroup(L("settings.section.backup"), layout);
        }

        private GroupBox BuildUpdatesSection()
        {
            var layout = CreateRowsLayout();

            _updateCurrentVersionLabel = new Label
            {
                Name = "updateCurrentVersionLabel",
                Text = L("settings.update.currentVersion", _updateService.CurrentVersionText),
                AutoSize = true
            };
            AddSpanRow(layout, _updateCurrentVersionLabel);

            var buttonPanel = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Fill,
                WrapContents = true,
                Margin = new Padding(3)
            };

            _checkForUpdatesButton = new Button
            {
                Name = "checkForUpdatesButton",
                Text = L("settings.update.check"),
                AutoSize = true
            };
            _checkForUpdatesButton.Click += CheckForUpdatesButton_Click;

            _installUpdateButton = new Button
            {
                Name = "installUpdateButton",
                Text = L("settings.update.downloadAndInstall"),
                AutoSize = true,
                Visible = false
            };
            _installUpdateButton.Click += InstallUpdateButton_Click;
            ThemeManager.SetAccent(_installUpdateButton);

            _openReleasePageButton = new Button
            {
                Name = "openReleasePageButton",
                Text = L("settings.update.openReleasePage"),
                AutoSize = true
            };
            _openReleasePageButton.Click += OpenReleasePageButton_Click;

            buttonPanel.Controls.Add(_checkForUpdatesButton);
            buttonPanel.Controls.Add(_installUpdateButton);
            buttonPanel.Controls.Add(_openReleasePageButton);
            AddSpanRow(layout, buttonPanel, stretch: true);

            _updateStatusLabel = new Label
            {
                Name = "updateStatusLabel",
                Text = string.Empty,
                AutoSize = true,
                MaximumSize = new Size(700, 0)
            };
            AddSpanRow(layout, _updateStatusLabel);

            _updateNotesLabel = new Label
            {
                Name = "updateNotesLabel",
                Text = string.Empty,
                AutoSize = true,
                MaximumSize = new Size(700, 140),
                Visible = false
            };
            AddSpanRow(layout, _updateNotesLabel);

            return CreateSectionGroup(L("settings.section.updates"), layout);
        }

        private async void CheckForUpdatesButton_Click(object? sender, EventArgs e)
        {
            if (_updateCheckInProgress || _updateInstallInProgress)
                return;

            await RunUpdateCheckAsync(userInitiated: true);
        }

        private async Task RunUpdateCheckAsync(bool userInitiated)
        {
            if (_updateCheckInProgress)
                return;

            _updateCheckInProgress = true;
            _availableUpdate = null;
            _checkForUpdatesButton.Enabled = false;
            _installUpdateButton.Visible = false;
            _installUpdateButton.Enabled = false;
            _updateNotesLabel.Visible = false;
            _updateNotesLabel.Text = string.Empty;
            _updateStatusLabel.Text = userInitiated ? L("settings.update.checking") : string.Empty;

            try
            {
                var info = await _updateService.CheckAsync();
                if (IsDisposed || Disposing)
                    return;

                if (info is not null && info.IsNewer)
                {
                    _availableUpdate = info;
                    _updateStatusLabel.Text = L("settings.update.available", FormatUpdateVersion(info));

                    var hasValidAsset = !string.IsNullOrWhiteSpace(info.DownloadUrl) &&
                                        UpdateUrlSafety.IsAllowedDownloadUrl(info.DownloadUrl);
                    _installUpdateButton.Enabled = hasValidAsset;
                    _installUpdateButton.Visible = true;
                    if (!hasValidAsset)
                        _updateStatusLabel.Text += " " + L("settings.update.noAsset");

                    var snippet = BuildNotesSnippet(info.Notes);
                    if (!string.IsNullOrEmpty(snippet))
                    {
                        _updateNotesLabel.Text = L("settings.update.notes") + " " + snippet;
                        _updateNotesLabel.Visible = true;
                    }
                }
                else
                {
                    _updateStatusLabel.Text = L("settings.update.upToDate");
                }
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Update check failed");
                if (IsDisposed || Disposing)
                    return;

                _updateStatusLabel.Text = L("settings.update.checkFailed");
                if (userInitiated)
                {
                    MessageBox.Show(
                        this,
                        L("settings.update.checkFailed"),
                        L("settings.section.updates"),
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                }
            }
            finally
            {
                _updateCheckInProgress = false;
                if (!IsDisposed && !Disposing)
                    _checkForUpdatesButton.Enabled = !_updateInstallInProgress;
            }
        }

        private async void InstallUpdateButton_Click(object? sender, EventArgs e)
        {
            if (_updateInstallInProgress || _updateCheckInProgress)
                return;

            var info = _availableUpdate;
            if (info is null || !info.IsNewer)
                return;

            if (string.IsNullOrWhiteSpace(info.DownloadUrl) || !UpdateUrlSafety.IsAllowedDownloadUrl(info.DownloadUrl))
            {
                _updateStatusLabel.Text = L("settings.update.noAsset");
                return;
            }

            var confirm = MessageBox.Show(
                this,
                L("settings.update.confirmText"),
                L("settings.update.confirmTitle"),
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2);
            if (confirm != DialogResult.Yes)
                return;

            _updateInstallInProgress = true;
            _checkForUpdatesButton.Enabled = false;
            _installUpdateButton.Enabled = false;
            _openReleasePageButton.Enabled = false;
            _updateStatusLabel.Text = L("settings.update.downloading");
            var previousCursor = Cursor;
            Cursor = Cursors.WaitCursor;

            try
            {
                var plan = await Task.Run(() => _updateService.DownloadAndPrepareAsync(info));
                if (IsDisposed || Disposing)
                    return;

                if (!string.IsNullOrEmpty(plan.ChecksumWarning))
                {
                    var proceed = MessageBox.Show(
                        this,
                        L("settings.update.checksumWarning"),
                        L("settings.update.checksumWarningTitle"),
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Warning,
                        MessageBoxDefaultButton.Button2);
                    if (proceed != DialogResult.Yes)
                    {
                        _updateService.DiscardPreparedUpdate(plan);
                        _logger?.LogInformation("Update {Tag} cancelled because the release has no checksum.", info.Tag);
                        _updateStatusLabel.Text = L("settings.update.cancelled");
                        return;
                    }
                }

                _updateStatusLabel.Text = L("settings.update.starting");
                _updateService.LaunchInstaller(plan);
                _logger?.LogInformation("Starting update {Tag} and exiting application.", info.Tag);
                Application.Exit();
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Update installation preparation failed");
                if (IsDisposed || Disposing)
                    return;

                _updateStatusLabel.Text = L("settings.update.installFailed");
                MessageBox.Show(
                    this,
                    L("settings.update.installFailed"),
                    L("settings.section.updates"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
            finally
            {
                Cursor = previousCursor;
                _updateInstallInProgress = false;
                if (!IsDisposed && !Disposing)
                {
                    _checkForUpdatesButton.Enabled = true;
                    _openReleasePageButton.Enabled = true;
                    if (_availableUpdate is not null)
                        _installUpdateButton.Enabled = true;
                }
            }
        }

        private void OpenReleasePageButton_Click(object? sender, EventArgs e)
        {
            if (!_updateService.TryOpenReleasePage(_availableUpdate?.ReleaseUrl))
            {
                MessageBox.Show(
                    this,
                    L("settings.update.openFailed"),
                    L("settings.section.updates"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }

        private static string FormatUpdateVersion(UpdateInfo info)
        {
            var version = info.LatestVersion;
            var text = $"{version.Major}.{version.Minor}.{version.Build}";
            if (version.Revision > 0)
                text += "." + version.Revision;
            return "v" + text;
        }

        private static string BuildNotesSnippet(string? notes)
        {
            if (string.IsNullOrWhiteSpace(notes))
                return string.Empty;

            var normalized = notes.Replace("\r\n", "\n").Replace('\r', '\n').Trim();
            var lines = normalized
                .Split('\n')
                .Select(line => line.Trim())
                .Where(line => line.Length > 0)
                .Take(6);
            var snippet = string.Join(Environment.NewLine, lines);
            if (snippet.Length > 360)
                snippet = snippet[..357] + "...";
            return snippet;
        }

        private void ExportProfileButton_Click(object? sender, EventArgs e)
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
                MessageBox.Show(
                    this,
                    L("settings.dialog.exportProfileDone"),
                    L("settings.dialog.exportProfile"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                ShowBackupError(L("settings.dialog.exportProfile"), ex);
            }
        }

        private void ImportProfileButton_Click(object? sender, EventArgs e)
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

                var confirm = MessageBox.Show(
                    this,
                    L("settings.dialog.importProfileConfirm"),
                    L("settings.dialog.importProfile"),
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                if (confirm != DialogResult.Yes)
                    return;

                var json = File.ReadAllText(dialog.FileName);
                var current = _settingsManager.Read();
                var merged = ProfileBackupService.ImportProfile(current, json);
                _settingsManager.Save(merged);

                var twitchCount = merged.TwitchSettings?.TwitchUsers?.Count ?? 0;
                var kickCount = merged.KickSettings?.KickUsers?.Count ?? 0;
                MessageBox.Show(
                    this,
                    L("settings.dialog.importProfileDone", twitchCount, kickCount),
                    L("settings.dialog.importProfile"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);

                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                ShowBackupError(L("settings.dialog.importProfile"), ex);
            }
        }

        private void FullBackupButton_Click(object? sender, EventArgs e)
        {
            try
            {
                var warning = MessageBox.Show(
                    this,
                    L("settings.dialog.fullBackupWarning"),
                    L("settings.dialog.fullBackup"),
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning);
                if (warning != DialogResult.Yes)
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
                MessageBox.Show(
                    this,
                    L("settings.dialog.fullBackupDone"),
                    L("settings.dialog.fullBackup"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                ShowBackupError(L("settings.dialog.fullBackup"), ex);
            }
        }

        private void RestoreFullBackupButton_Click(object? sender, EventArgs e)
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

                var confirm = MessageBox.Show(
                    this,
                    L("settings.dialog.restoreFullBackupConfirm"),
                    L("settings.dialog.restoreFullBackup"),
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning);
                if (confirm != DialogResult.Yes)
                    return;

                var json = File.ReadAllText(dialog.FileName);
                var restored = ProfileBackupService.ImportFullBackup(json);
                _settingsManager.Save(restored);

                MessageBox.Show(
                    this,
                    L("settings.dialog.restoreFullBackupDone"),
                    L("settings.dialog.restoreFullBackup"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);

                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                ShowBackupError(L("settings.dialog.restoreFullBackup"), ex);
            }
        }

        private void ShowBackupError(string title, Exception ex)
        {
            // Never log or display secret values; validation messages from the backup service are safe.
            _logger?.LogError("Backup operation failed ({Operation}, {ErrorType}).", title, ex.GetType().Name);
            var message = ex is InvalidDataException
                ? ex.Message
                : L("settings.dialog.backupFailed");
            MessageBox.Show(
                this,
                message,
                title,
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }

        private void LoadDraftIntoUi()
        {
            _webhookTextBox.Text = _draft.WebhookURL ?? string.Empty;
            _telegramTokenTextBox.Text = _draft.TelegramBotToken ?? string.Empty;
            _telegramChatIdTextBox.Text = _draft.TelegramChatId ?? string.Empty;
            _genericWebhookUrlTextBox.Text = _draft.GenericWebhookUrl ?? string.Empty;
            _condensedNotificationsCheckBox.Checked = _draft.CondensedNotifications;

            _waitingSecondsNumeric.Value = ToNumericValue(
                _draft.WaitingSeconds,
                SettingsDraftValidator.MinWaitingSeconds,
                SettingsDraftValidator.MaxWaitingSeconds,
                300);
            _attemptToWatchNumeric.Value = Math.Clamp(_draft.AttemptToWatch, 1, 20);
            _logLevelNumeric.Value = Math.Clamp(_draft.LogLevel, 0, 2);
            _showDebugLogsCheckBox.Checked = _draft.ShowDebugLogs;

            _suppressPreferenceEvents = true;
            try
            {
                var themeIndex = IndexForThemeMode(_draft.Theme);
                _themeCombo.SelectedIndex = themeIndex >= 0 && themeIndex < _themeCombo.Items.Count ? themeIndex : 0;
                var languageIndex = string.Equals(SettingsDraftMapper.NormalizeLanguage(_draft.Language), "ru", StringComparison.Ordinal) ? 1 : 0;
                _languageCombo.SelectedIndex = languageIndex < _languageCombo.Items.Count ? languageIndex : 0;
            }
            finally
            {
                _suppressPreferenceEvents = false;
            }

            _minimizeInTrayCheckBox.Checked = _draft.MinimizeInTray;
            _closeToTrayCheckBox.Checked = _draft.CloseToTray;
            _onlyFavouriteGamesCheckBox.Checked = _draft.OnlyFavouriteGames;
            _onlyConnectedAccountsCheckBox.Checked = _draft.OnlyConnectedAccounts;
            _checkForUpdatesCheckBox.Checked = _draft.CheckForUpdatesOnStartup;
            UpdateHotkeysUi();

            _scheduleEnabledCheckBox.Checked = _draft.ScheduleEnabled;
            _scheduleStartTextBox.Text = _draft.ScheduleStart ?? string.Empty;
            _scheduleEndTextBox.Text = _draft.ScheduleEnd ?? string.Empty;

            _avoidGamesListBox.Items.Clear();
            foreach (var game in _draft.AvoidGames)
                _avoidGamesListBox.Items.Add(game);

            _suppressAccountEvents = true;
            try
            {
                _accounts.Clear();
                _accountsCombo.Items.Clear();
                foreach (var user in _settings.TwitchSettings.TwitchUsers)
                {
                    if (user is null)
                        continue;
                    var key = SettingsDraftMapper.GetUserKey(user);
                    if (string.IsNullOrEmpty(key))
                        continue;
                    if (_accounts.Any(a => string.Equals(a.Key, key, StringComparison.OrdinalIgnoreCase)))
                        continue;
                    var display = string.IsNullOrWhiteSpace(user.Login) ? key : user.Login;
                    var item = new AccountItem(key, display, user.Id ?? string.Empty, user.Login ?? string.Empty);
                    _accounts.Add(item);
                    _accountsCombo.Items.Add(item);
                }

                _noAccountsLabel.Visible = _accounts.Count == 0;
                _accountsCombo.Enabled = _accounts.Count > 0;
                if (_accounts.Count > 0)
                    _accountsCombo.SelectedIndex = 0;

                LoadAccountIntoUi();
                UpdateRemoveAccountButtonState();
            }
            finally
            {
                _suppressAccountEvents = false;
            }
        }

        private static decimal ToNumericValue(double value, double min, double max, decimal fallback)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
                return fallback;
            var rounded = Math.Round(value, MidpointRounding.AwayFromZero);
            var clamped = Math.Clamp(rounded, min, max);
            return (decimal)clamped;
        }

        private void AccountsCombo_SelectedIndexChanged(object? sender, EventArgs e)
        {
            if (_suppressAccountEvents)
                return;

            CommitCurrentAccountIntoDraft();
            LoadAccountIntoUi();
        }

        private void LoadAccountIntoUi()
        {
            if (_accountsCombo.SelectedItem is AccountItem item &&
                _draft.Users.TryGetValue(item.Key, out var userDraft) &&
                userDraft is not null)
            {
                _currentAccountKey = item.Key;
                _preferredChannelsTextBox.Text = userDraft.PreferredChannelsText ?? string.Empty;
                _manualChannelTextBox.Text = userDraft.ManualChannel ?? string.Empty;
                _preferredChannelsTextBox.Enabled = true;
                _manualChannelTextBox.Enabled = true;
            }
            else
            {
                _currentAccountKey = null;
                _preferredChannelsTextBox.Text = string.Empty;
                _manualChannelTextBox.Text = string.Empty;
                _preferredChannelsTextBox.Enabled = false;
                _manualChannelTextBox.Enabled = false;
            }
        }

        private void CommitCurrentAccountIntoDraft()
        {
            if (string.IsNullOrEmpty(_currentAccountKey))
                return;

            if (_draft.Users.TryGetValue(_currentAccountKey, out var userDraft) && userDraft is not null)
            {
                userDraft.PreferredChannelsText = _preferredChannelsTextBox.Text;
                userDraft.ManualChannel = _manualChannelTextBox.Text;
            }
        }

        private void AddAvoidGameFromInput()
        {
            var value = _avoidGameTextBox.Text.Trim();
            if (value.Length == 0)
                return;

            var existing = _avoidGamesListBox.Items.Cast<object>()
                .Select(item => item?.ToString() ?? string.Empty)
                .FirstOrDefault(item => string.Equals(item, value, StringComparison.OrdinalIgnoreCase));

            if (existing != null)
            {
                _avoidGamesListBox.SelectedItem = existing;
            }
            else
            {
                _avoidGamesListBox.Items.Add(value);
                _avoidGamesListBox.SelectedItem = value;
            }

            _avoidGameTextBox.Text = string.Empty;
        }

        private void AddAvoidGameButton_Click(object? sender, EventArgs e)
        {
            AddAvoidGameFromInput();
            _avoidGameTextBox.Focus();
        }

        private void RemoveAvoidGameButton_Click(object? sender, EventArgs e)
        {
            var index = _avoidGamesListBox.SelectedIndex;
            if (index >= 0 && index < _avoidGamesListBox.Items.Count)
                _avoidGamesListBox.Items.RemoveAt(index);
        }

        private void AvoidGameTextBox_KeyDown(object? sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                e.Handled = true;
                AddAvoidGameFromInput();
            }
        }

        private SettingsDraft BuildDraftFromUi()
        {
            CommitCurrentAccountIntoDraft();

            return new SettingsDraft
            {
                WebhookURL = _webhookTextBox.Text,
                TelegramBotToken = _telegramTokenTextBox.Text,
                TelegramChatId = _telegramChatIdTextBox.Text,
                GenericWebhookUrl = _genericWebhookUrlTextBox.Text,
                WaitingSeconds = (double)_waitingSecondsNumeric.Value,
                AttemptToWatch = (int)_attemptToWatchNumeric.Value,
                LogLevel = (int)_logLevelNumeric.Value,
                ShowDebugLogs = _showDebugLogsCheckBox.Checked,
                CondensedNotifications = _condensedNotificationsCheckBox.Checked,
                MinimizeInTray = _minimizeInTrayCheckBox.Checked,
                CloseToTray = _closeToTrayCheckBox.Checked,
                OnlyFavouriteGames = _onlyFavouriteGamesCheckBox.Checked,
                OnlyConnectedAccounts = _onlyConnectedAccountsCheckBox.Checked,
                Theme = _themeCombo.SelectedIndex switch
                {
                    1 => "Light",
                    2 => "Dark",
                    _ => "System"
                },
                Language = _languageCombo.SelectedIndex == 1 ? "ru" : "en",
                CheckForUpdatesOnStartup = _checkForUpdatesCheckBox.Checked,
                HotkeysEnabled = _draft.HotkeysEnabled,
                ScheduleEnabled = _scheduleEnabledCheckBox.Checked,
                ScheduleStart = _scheduleStartTextBox.Text,
                ScheduleEnd = _scheduleEndTextBox.Text,
                AvoidGames = _avoidGamesListBox.Items.Cast<object>()
                    .Select(item => item?.ToString() ?? string.Empty)
                    .Where(item => !string.IsNullOrWhiteSpace(item))
                    .ToList(),
                Users = _draft.Users
            };
        }

        private bool ValidateAndShowErrors(SettingsDraft draft)
        {
            _errorProvider.Clear();
            var errors = SettingsDraftValidator.Validate(draft);
            if (errors.Count == 0)
                return true;

            Control? firstControl = null;
            foreach (var error in errors)
            {
                var message = LocalizationService.ValidationMessage(error);
                var control = GetControlForField(error.Field);
                if (control == null)
                    continue;
                _errorProvider.SetIconPadding(control, 3);
                _errorProvider.SetError(control, message);
                firstControl ??= control;
            }

            var messageText = string.Join(Environment.NewLine, errors.Select(error => "- " + LocalizationService.ValidationMessage(error)));
            MessageBox.Show(this, messageText, L("settings.validation.title"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            firstControl?.Focus();
            return false;
        }

        private Control? GetControlForField(string field)
        {
            return field switch
            {
                SettingsFields.WebhookURL => _webhookTextBox,
                SettingsFields.GenericWebhookUrl => _genericWebhookUrlTextBox,
                SettingsFields.WaitingSeconds => _waitingSecondsNumeric,
                SettingsFields.AttemptToWatch => _attemptToWatchNumeric,
                SettingsFields.LogLevel => _logLevelNumeric,
                SettingsFields.ScheduleStart => _scheduleStartTextBox,
                SettingsFields.ScheduleEnd => _scheduleEndTextBox,
                _ => null
            };
        }

        private void SaveButton_Click(object? sender, EventArgs e)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(_avoidGameTextBox.Text))
                    AddAvoidGameFromInput();

                var draft = BuildDraftFromUi();
                if (!ValidateAndShowErrors(draft))
                    return;

                var fresh = _settingsManager.Read();
                SettingsDraftMapper.Apply(draft, fresh);
                _settingsManager.Save(fresh);

                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Unable to save settings");
                MessageBox.Show(
                    this,
                    L("settings.save.error"),
                    L("settings.title"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private void CancelButton_Click(object? sender, EventArgs e)
        {
            DialogResult = DialogResult.Cancel;
            Close();
        }

        private async void TestNotificationsButton_Click(object? sender, EventArgs e)
        {
            if (_testInProgress)
                return;

            try
            {
                var draft = BuildDraftFromUi();
                if (!ValidateAndShowErrors(draft))
                    return;

                var candidate = _settingsManager.Read();
                SettingsDraftMapper.Apply(draft, candidate);

                _testInProgress = true;
                _testNotificationsButton.Enabled = false;
                var previousCursor = Cursor;
                Cursor = Cursors.WaitCursor;
                try
                {
                    var result = await _notificationService.SendTestAsync(candidate);
                    if (IsDisposed || Disposing)
                        return;

                    var lines = new List<string>();
                    var summary = result.Summary;
                    if (LocalizationService.IsRussian)
                    {
                        if (result.Channels.Count == 0)
                        {
                            summary = L("settings.test.noChannels");
                        }
                        else if (result.Success)
                        {
                            summary = L("settings.test.sent", string.Join(", ", result.Channels.Select(channel => channel.Channel)));
                        }
                        else
                        {
                            var failedChannels = result.Channels.Where(channel => !channel.Success).Select(channel => channel.Channel).ToList();
                            summary = L("settings.test.failed", string.Join(", ", failedChannels));
                        }
                    }

                    if (!string.IsNullOrWhiteSpace(summary))
                    {
                        lines.Add(summary);
                    }

                    foreach (var channel in result.Channels)
                    {
                        lines.Add(channel.Success
                            ? L("settings.test.channelOk", channel.Channel)
                            : L("settings.test.channelFailed", channel.Channel, channel.Error ?? string.Empty));
                    }

                    MessageBox.Show(
                        this,
                        string.Join(Environment.NewLine, lines),
                        result.Success ? L("settings.test.title") : L("settings.test.titleFailed"),
                        MessageBoxButtons.OK,
                        result.Success ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                }
                finally
                {
                    if (!IsDisposed && !Disposing)
                    {
                        Cursor = previousCursor;
                        _testNotificationsButton.Enabled = true;
                    }
                    _testInProgress = false;
                }
            }
            catch (Exception ex)
            {
                _logger?.LogError("Unable to send test notification ({ErrorType}).", ex.GetType().Name);
                _testInProgress = false;
                if (!IsDisposed && !Disposing)
                {
                    _testNotificationsButton.Enabled = true;
                    MessageBox.Show(
                        this,
                        L("settings.test.error"),
                        L("settings.test.title"),
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _components.Dispose();
            }
            base.Dispose(disposing);
        }

        private sealed class AccountItem
        {
            public AccountItem(string key, string display, string? id = null, string? login = null)
            {
                Key = key;
                Display = display;
                Id = id ?? string.Empty;
                Login = login ?? string.Empty;
            }

            public string Key { get; }
            public string Display { get; }
            public string Id { get; }
            public string Login { get; }

            public override string ToString() => Display;
        }
    }
}
