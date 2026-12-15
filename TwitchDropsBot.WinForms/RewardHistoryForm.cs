using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using TwitchDropsBot.Core.Platform.Shared.Services;

namespace TwitchDropsBot.WinForms
{
    public sealed class RewardHistoryForm : Form
    {
        private readonly RewardHistoryStore _historyStore;
        private readonly string? _login;
        private readonly ListView _historyListView;
        private readonly Button _copyCodeButton;
        private readonly Button _exportCsvButton;
        private readonly Button _refreshButton;
        private readonly Button _closeButton;
        private readonly Label _statusLabel;
        private IReadOnlyList<RewardHistoryEntry> _entries = Array.Empty<RewardHistoryEntry>();

        private static string L(string key, params object[] args) => LocalizationService.T(key, args);

        public RewardHistoryForm(string? login = null, RewardHistoryStore? historyStore = null)
        {
            _login = string.IsNullOrWhiteSpace(login) ? null : login.Trim();
            _historyStore = historyStore ?? new RewardHistoryStore();

            Text = _login is null ? L("history.title") : L("history.titleWithLogin", _login);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(880, 480);
            MinimumSize = new Size(640, 340);

            _historyListView = new ListView
            {
                Name = "rewardHistoryListView",
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                MultiSelect = false,
                HideSelection = false,
                GridLines = true
            };
            _historyListView.Columns.Add(L("history.column.time"), 150);
            _historyListView.Columns.Add(L("history.column.game"), 130);
            _historyListView.Columns.Add(L("history.column.campaign"), 160);
            _historyListView.Columns.Add(L("history.column.item"), 160);
            _historyListView.Columns.Add(L("history.column.source"), 95);
            _historyListView.Columns.Add(L("history.column.code"), 150);
            _historyListView.SelectedIndexChanged += (_, _) => UpdateCopyButtonState();

            _statusLabel = new Label
            {
                Name = "rewardHistoryStatusLabel",
                Dock = DockStyle.Bottom,
                Height = 22,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
                UseMnemonic = false,
                Text = string.Empty
            };

            var buttonPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                FlowDirection = FlowDirection.RightToLeft,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(8, 6, 8, 6),
                WrapContents = false
            };

            _closeButton = new Button
            {
                Name = "rewardHistoryCloseButton",
                Text = L("history.button.close"),
                AutoSize = true,
                MinimumSize = new Size(85, 28)
            };
            _refreshButton = new Button
            {
                Name = "rewardHistoryRefreshButton",
                Text = L("history.button.refresh"),
                AutoSize = true,
                MinimumSize = new Size(85, 28)
            };
            _exportCsvButton = new Button
            {
                Name = "rewardHistoryExportCsvButton",
                Text = L("history.button.exportCsv"),
                AutoSize = true,
                MinimumSize = new Size(100, 28),
                Enabled = false
            };
            _copyCodeButton = new Button
            {
                Name = "rewardHistoryCopyCodeButton",
                Text = L("history.button.copyCode"),
                AutoSize = true,
                MinimumSize = new Size(100, 28),
                Enabled = false
            };

            _closeButton.Click += (_, _) => Close();
            _refreshButton.Click += (_, _) => RefreshEntries();
            _exportCsvButton.Click += ExportCsvButton_Click;
            _copyCodeButton.Click += CopyCodeButton_Click;

            buttonPanel.Controls.Add(_closeButton);
            buttonPanel.Controls.Add(_refreshButton);
            buttonPanel.Controls.Add(_exportCsvButton);
            buttonPanel.Controls.Add(_copyCodeButton);

            CancelButton = _closeButton;

            Controls.Add(_historyListView);
            Controls.Add(_statusLabel);
            Controls.Add(buttonPanel);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            ThemeManager.Apply(this);
            RefreshEntries();
        }

        /// <summary>
        /// Reloads history entries for this form's account (or all accounts when opened without login).
        /// Safe to call from any thread.
        /// </summary>
        public void RefreshEntries()
        {
            if (IsDisposed || Disposing)
            {
                return;
            }

            if (InvokeRequired)
            {
                try
                {
                    BeginInvoke(new Action(RefreshEntries));
                }
                catch (ObjectDisposedException)
                {
                }
                catch (InvalidOperationException)
                {
                }

                return;
            }

            try
            {
                _historyStore.Reload();
                _entries = _login is null
                    ? _historyStore.GetAll()
                    : _historyStore.GetByLogin(_login);

                _historyListView.BeginUpdate();
                try
                {
                    _historyListView.Items.Clear();
                    for (var i = _entries.Count - 1; i >= 0; i--)
                    {
                        var entry = _entries[i];
                        var item = new ListViewItem(FormatLocalTime(entry.TimestampUtc));
                        item.SubItems.Add(entry.GameName ?? string.Empty);
                        item.SubItems.Add(entry.CampaignName ?? string.Empty);
                        item.SubItems.Add(entry.ItemName ?? string.Empty);
                        item.SubItems.Add(entry.Source ?? string.Empty);
                        item.SubItems.Add(entry.Code ?? string.Empty);
                        item.Tag = entry;
                        _historyListView.Items.Add(item);
                    }
                }
                finally
                {
                    _historyListView.EndUpdate();
                }

                var count = _entries.Count;
                _statusLabel.Text = count == 0
                    ? L("history.empty")
                    : L(count == 1 ? "history.count.one" : "history.count.other", count);
                _exportCsvButton.Enabled = count > 0;
                UpdateCopyButtonState();
            }
            catch (Exception)
            {
                _entries = Array.Empty<RewardHistoryEntry>();
                _historyListView.Items.Clear();
                _statusLabel.Text = L("history.loadFailed");
                _exportCsvButton.Enabled = false;
                UpdateCopyButtonState();
            }
        }

        private static string FormatLocalTime(DateTime timestamp)
        {
            var utc = timestamp.Kind switch
            {
                DateTimeKind.Utc => timestamp,
                DateTimeKind.Local => timestamp.ToUniversalTime(),
                _ => DateTime.SpecifyKind(timestamp, DateTimeKind.Utc)
            };
            return utc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.CurrentCulture);
        }

        private string? GetSelectedCode()
        {
            if (_historyListView.SelectedItems.Count == 0)
            {
                return null;
            }

            return _historyListView.SelectedItems[0].Tag is RewardHistoryEntry entry &&
                   !string.IsNullOrWhiteSpace(entry.Code)
                ? entry.Code
                : null;
        }

        private void UpdateCopyButtonState()
        {
            _copyCodeButton.Enabled = GetSelectedCode() is not null;
        }

        private void CopyCodeButton_Click(object? sender, EventArgs e)
        {
            var code = GetSelectedCode();
            if (code is null)
            {
                return;
            }

            try
            {
                Clipboard.SetText(code);
                _statusLabel.Text = L("history.copied");
            }
            catch (Exception)
            {
                MessageBox.Show(
                    this,
                    L("history.copyFailed"),
                    L("history.title"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }

        private void ExportCsvButton_Click(object? sender, EventArgs e)
        {
            try
            {
                using var dialog = new SaveFileDialog
                {
                    Title = L("history.export.title"),
                    Filter = "CSV files (*.csv)|*.csv|All files (*.*)|*.*",
                    DefaultExt = "csv",
                    AddExtension = true,
                    OverwritePrompt = true,
                    RestoreDirectory = true,
                    FileName = _login is null
                        ? "reward-history.csv"
                        : $"reward-history-{SanitizeFileName(_login)}.csv"
                };

                if (dialog.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                _historyStore.ExportCsv(dialog.FileName, _entries);
                var count = _entries.Count;
                _statusLabel.Text = L(count == 1 ? "history.exported.one" : "history.exported.other", count);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    this,
                    L("history.exportFailed", ex.Message),
                    L("history.title"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private static string SanitizeFileName(string value)
        {
            foreach (var invalid in Path.GetInvalidFileNameChars())
            {
                value = value.Replace(invalid, '_');
            }

            return string.IsNullOrWhiteSpace(value) ? "account" : value;
        }
    }
}
