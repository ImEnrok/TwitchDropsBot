using System.Collections.Concurrent;
using System.ComponentModel;
using System.Drawing;
using System.Text;
using System.Windows.Forms;
using Serilog.Events;
using TwitchDropsBot.Core.Platform.Shared.Bots;
using TwitchDropsBot.Core.Platform.Twitch.Bot;
using TwitchDropsBot.Core.Platform.Twitch.Models;

namespace TwitchDropsBot.WinForms
{
    public partial class TwitchUserTab : UserControl
    {
        private static readonly HttpClient ImageHttpClient = CreateImageHttpClient();

        private const string NoInventoryIconKey = "__no_inventory_icon__";
        private const int LogFlushIntervalMs = 150;
        private const int SearchDebounceIntervalMs = 250;
        private const int LogTrimThresholdLines = 2500;
        private const int LogTrimRemoveLines = 500;
        private const int MaxPendingLogLines = 5000;
        private const int MaxImageCacheEntries = 1024;
        private const int ImageDownloadConcurrency = 6;

        private static readonly TimeSpan CampaignNamesMaxAge = TimeSpan.FromMinutes(5);
        private static readonly InventoryStatusFilter[] FilterOrder =
        {
            InventoryStatusFilter.All,
            InventoryStatusFilter.InProgress,
            InventoryStatusFilter.ReadyToClaim,
            InventoryStatusFilter.Claimed,
            InventoryStatusFilter.Earned
        };

        private readonly TwitchUser twitchUser;
        private readonly int _uiThreadId = Environment.CurrentManagedThreadId;
        private readonly SynchronizationContext? _uiSynchronizationContext;
        private readonly object _inventoryUiStateLock = new object();
        private int _inventoryBusyState;
        private string? _pendingInventoryStatusKey;
        private bool _pendingInventoryStatusIsError;
        private object[] _pendingInventoryStatusArgs = Array.Empty<object>();
        public TabPage TabPage => currentTabPage;
        public TwitchUser User => twitchUser;
        private readonly object imageListLock = new object();
        private readonly object campaignNamesLock = new object();
        private readonly ConcurrentQueue<string> pendingLogLines = new ConcurrentQueue<string>();
        private readonly ConcurrentDictionary<string, Task<bool>> imageLoadTasks = new(StringComparer.Ordinal);
        private readonly ConcurrentDictionary<string, byte> loggedImageFailures = new(StringComparer.Ordinal);
        private readonly SemaphoreSlim imageLoadSemaphore = new(ImageDownloadConcurrency, ImageDownloadConcurrency);
        private readonly CancellationTokenSource _lifetimeCts = new();
        private readonly Dictionary<string, long> _imageLastAccess = new(StringComparer.Ordinal);
        private readonly HashSet<string> referencedImageKeys = new(StringComparer.Ordinal);
        private long imageAccessCounter;

        private System.Windows.Forms.Timer? inventoryRefreshTimer;
        private System.Windows.Forms.Timer? logFlushTimer;
        private System.Windows.Forms.Timer? searchDebounceTimer;
        private Panel? inventoryPanel;
        private Button? inventoryRefreshButton;
        private TreeView? inventoryTreeView;
        private ImageList? inventoryTreeImageList;
        private TextBox? inventorySearchBox;
        private ComboBox? inventoryFilterCombo;
        private Button? expandAllButton;
        private Button? collapseAllButton;
        private Button? inventoryHistoryButton;
        private Label? inventoryStatusLabel;
        private Label? statusLabel;
        private bool _initialized;
        private bool _suppressFilterEvents;
        private int _inventoryRefreshInProgress;
        private int _inventoryLoadGeneration;
        private int _campaignNamesRefreshInProgress;
        private int _disposed;
        private int _cleanupRequested;
        private bool _uiSinkSubscribed;
        private int _logLineCount;
        private bool _inventoryDirty;
        private int _campaignNotesRefreshScheduled;
        private bool _inventoryStatusIsError;
        private string? _inventoryStatusKey;
        private volatile bool _showDebugLogs;
        private object[]? _inventoryStatusArgs;
        private bool _hasRenderedInventory;
        private Inventory? _lastRenderedInventory;
        private IReadOnlyList<InventoryViewItem> _allInventoryItems = Array.Empty<InventoryViewItem>();
        private IReadOnlyList<InventoryViewItem> _displayedItems = Array.Empty<InventoryViewItem>();
        private Dictionary<string, string> _campaignNames = new(StringComparer.OrdinalIgnoreCase);
        private DateTime _campaignNamesUpdatedUtc = DateTime.MinValue;
        private TreeUiState? _lastTreeState;
        private Dictionary<string, List<TreeNode>> _nodesByImageUrl = new(StringComparer.Ordinal);
        private CancellationTokenSource? _imageLoadCts;

        private sealed record TreeUiState(HashSet<string> Expanded, string? Selected, string? Top);

        public TwitchUserTab(TwitchUser twitchUser)
        {
            _uiSynchronizationContext = SynchronizationContext.Current;
            InitializeComponent();
            ApplyLocalization();

            this.twitchUser = twitchUser;

            try
            {
                InitializeListView();
            }
            catch (Exception ex)
            {
                // twitchUser.Logger.Error(ex);
                TryAppendLog(ex.Message);
            }

            twitchUser.PropertyChanged += TwitchUser_PropertyChanged;

            currentTabPage.Text = twitchUser.Login;

            var uiSink = twitchUser.UISink;
            if (uiSink != null)
            {
                uiSink.OnLogReceived += UiSink_OnLogReceived;
                _uiSinkSubscribed = true;
            }

            currentTabPage.VisibleChanged += TwitchUserTab_VisibleChanged;
            currentTabPage.Disposed += CurrentTabPage_Disposed;
            Disposed += TwitchUserTab_Disposed;

            if (inventoryTreeView != null)
            {
                inventoryTreeView.HandleCreated += InventoryTreeView_HandleCreated;
            }

            _initialized = true;
            inventoryRefreshTimer?.Start();
            logFlushTimer?.Start();

            try
            {
                RefreshStatusDisplayOnUi();
            }
            catch (Exception ex)
            {
                TryAppendLog(ex.Message);
            }

            try
            {
                ThemeManager.ApplyControlTree(this);
            }
            catch
            {
            }
        }

        private static string L(string key, params object[] args) => LocalizationService.T(key, args);

        private void ApplyLocalization()
        {
            if (Bot != null && !Bot.IsDisposed)
            {
                Bot.Text = L("tab.group.bot");
            }

            if (ReloadButton != null && !ReloadButton.IsDisposed)
            {
                ReloadButton.Text = L("tab.button.reload");
            }

            if (groupBox2 != null && !groupBox2.IsDisposed)
            {
                groupBox2.Text = L("tab.inventory.group");
            }
        }

        /// <summary>
        /// Re-applies theme colors and the current UI language without reloading inventory data.
        /// </summary>
        public void ApplyAppearance()
        {
            if (IsDisposedOrDisposing())
            {
                return;
            }

            RunOnUiThreadSafe(() =>
            {
                try
                {
                    ThemeManager.ApplyControlTree(this);
                }
                catch
                {
                }

                RefreshLocalizationOnUi();
            });
        }

        public void RefreshLocalization()
        {
            ApplyAppearance();
        }

        private void RefreshLocalizationOnUi()
        {
            if (IsDisposedOrDisposing())
            {
                return;
            }

            try
            {
                RefreshStatusDisplayOnUi();
            }
            catch
            {
            }

            try
            {
                ApplyLocalization();

                if (inventorySearchBox != null && !inventorySearchBox.IsDisposed)
                {
                    inventorySearchBox.PlaceholderText = L("tab.search.placeholder");
                }

                UpdateFilterComboLabels();

                if (inventoryRefreshButton != null && !inventoryRefreshButton.IsDisposed)
                {
                    inventoryRefreshButton.Text = L("tab.button.refresh");
                }

                if (inventoryHistoryButton != null && !inventoryHistoryButton.IsDisposed)
                {
                    inventoryHistoryButton.Text = L("tab.button.history");
                }

                if (expandAllButton != null && !expandAllButton.IsDisposed)
                {
                    expandAllButton.Text = L("tab.button.expandAll");
                }

                if (collapseAllButton != null && !collapseAllButton.IsDisposed)
                {
                    collapseAllButton.Text = L("tab.button.collapseAll");
                }

                if (!_hasRenderedInventory)
                {
                    if (!_inventoryStatusIsError)
                    {
                        SetInventoryStatusLocalizedOnUi("tab.inventory.notLoaded", false);
                    }
                }
                else if (inventoryTreeView != null && !inventoryTreeView.IsDisposed && !inventoryTreeView.Disposing && !inventoryTreeView.InvokeRequired)
                {
                    ApplyInventoryFilterOnUi();
                }

                if (_inventoryStatusKey != null)
                {
                    SetInventoryStatusTextOnUi(
                        L(_inventoryStatusKey, _inventoryStatusArgs ?? Array.Empty<object>()),
                        _inventoryStatusIsError);
                }
            }
            catch (Exception ex)
            {
                TryAppendLog(ex.Message);
            }
        }

        private void UpdateFilterComboLabels()
        {
            var combo = inventoryFilterCombo;
            if (combo == null || combo.IsDisposed || combo.Disposing)
            {
                return;
            }

            var selected = combo.SelectedIndex;
            _suppressFilterEvents = true;
            combo.BeginUpdate();
            try
            {
                combo.Items.Clear();
                combo.Items.AddRange(new object[]
                {
                    L("tab.filter.all"),
                    L("tab.filter.inProgress"),
                    L("tab.filter.readyToClaim"),
                    L("tab.filter.claimed"),
                    L("tab.filter.earned")
                });
                combo.SelectedIndex = selected >= 0 && selected < combo.Items.Count ? selected : 0;
            }
            finally
            {
                combo.EndUpdate();
                _suppressFilterEvents = false;
            }
        }

        private static HttpClient CreateImageHttpClient()
        {
            var client = new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(10)
            };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("TwitchDropsBot/1.0");
            return client;
        }

        private void TwitchUserTab_Disposed(object? sender, EventArgs e)
        {
            Cleanup();
        }

        private void CurrentTabPage_Disposed(object? sender, EventArgs e)
        {
            Cleanup();
        }

        private void Cleanup()
        {
            if (Interlocked.Exchange(ref _cleanupRequested, 1) != 0)
            {
                return;
            }

            Interlocked.Exchange(ref _disposed, 1);

            try
            {
                twitchUser.PropertyChanged -= TwitchUser_PropertyChanged;
            }
            catch
            {
            }

            try
            {
                if (_uiSinkSubscribed)
                {
                    var uiSink = twitchUser.UISink;
                    if (uiSink != null)
                    {
                        uiSink.OnLogReceived -= UiSink_OnLogReceived;
                    }
                }
            }
            catch
            {
            }

            _uiSinkSubscribed = false;

            try
            {
                currentTabPage.VisibleChanged -= TwitchUserTab_VisibleChanged;
            }
            catch
            {
            }

            try
            {
                currentTabPage.Disposed -= CurrentTabPage_Disposed;
            }
            catch
            {
            }

            try
            {
                Disposed -= TwitchUserTab_Disposed;
            }
            catch
            {
            }

            try
            {
                if (inventoryTreeView != null)
                {
                    inventoryTreeView.HandleCreated -= InventoryTreeView_HandleCreated;
                }
            }
            catch
            {
            }

            try
            {
                RemoveFromComponents(inventoryRefreshTimer);
                inventoryRefreshTimer?.Stop();
                inventoryRefreshTimer?.Dispose();
            }
            catch
            {
            }

            try
            {
                RemoveFromComponents(logFlushTimer);
                logFlushTimer?.Stop();
                logFlushTimer?.Dispose();
            }
            catch
            {
            }

            try
            {
                RemoveFromComponents(searchDebounceTimer);
                searchDebounceTimer?.Stop();
                searchDebounceTimer?.Dispose();
            }
            catch
            {
            }

            try
            {
                var cts = Interlocked.Exchange(ref _imageLoadCts, null);
                cts?.Cancel();
                cts?.Dispose();
            }
            catch
            {
            }

            try
            {
                _lifetimeCts.Cancel();
            }
            catch
            {
            }

            DisposeInventoryImageList();

            try
            {
                imageLoadSemaphore.Dispose();
            }
            catch
            {
            }

            try
            {
                while (pendingLogLines.TryDequeue(out _))
                {
                }
            }
            catch
            {
            }

            try
            {
                imageLoadTasks.Clear();
                loggedImageFailures.Clear();
            }
            catch
            {
            }

            try
            {
                lock (campaignNamesLock)
                {
                    _campaignNames.Clear();
                }
            }
            catch
            {
            }

            _nodesByImageUrl.Clear();
            _lastTreeState = null;
            _lastRenderedInventory = null;
            _allInventoryItems = Array.Empty<InventoryViewItem>();
            _displayedItems = Array.Empty<InventoryViewItem>();

            try
            {
                _lifetimeCts.Dispose();
            }
            catch
            {
            }
        }

        private void DisposeInventoryImageList()
        {
            var tree = inventoryTreeView;
            if (tree != null && !tree.IsDisposed && !tree.Disposing && tree.IsHandleCreated && tree.InvokeRequired)
            {
                try
                {
                    tree.BeginInvoke(new Action(() => DisposeInventoryImageListCore(tree)));
                    return;
                }
                catch
                {
                }
            }

            DisposeInventoryImageListCore(tree);
        }

        private void DisposeInventoryImageListCore(TreeView? tree)
        {
            if (tree != null)
            {
                try
                {
                    if (!tree.IsDisposed && !tree.Disposing)
                    {
                        tree.ImageList = null;
                    }
                }
                catch
                {
                }
            }

            ImageList? imageList;
            lock (imageListLock)
            {
                imageList = inventoryTreeImageList;
                inventoryTreeImageList = null;
                _imageLastAccess.Clear();
                referencedImageKeys.Clear();
            }

            if (imageList != null)
            {
                RemoveFromComponents(imageList);

                try
                {
                    foreach (Image image in imageList.Images)
                    {
                        image?.Dispose();
                    }

                    imageList.Images.Clear();
                }
                catch
                {
                }

                try
                {
                    imageList.Dispose();
                }
                catch
                {
                }
            }

            inventoryTreeView = null;
        }

        private void RemoveFromComponents(IComponent? component)
        {
            if (component == null)
            {
                return;
            }

            var container = components;
            if (container == null)
            {
                return;
            }

            try
            {
                container.Remove(component);
            }
            catch
            {
            }
        }

        private bool IsDisposedOrDisposing()
        {
            return Volatile.Read(ref _disposed) != 0
                || IsDisposed
                || Disposing
                || currentTabPage.IsDisposed
                || currentTabPage.Disposing;
        }

        private void TwitchUser_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            try
            {
                if (Volatile.Read(ref _disposed) != 0)
                {
                    return;
                }

                var propertyName = e.PropertyName;
                if (propertyName == nameof(TwitchUser.Status) ||
                    propertyName == nameof(TwitchUser.StatusMessage) ||
                    propertyName == nameof(TwitchUser.LastError) ||
                    propertyName == nameof(TwitchUser.LastErrorAt) ||
                    propertyName == nameof(TwitchUser.IdleReason) ||
                    propertyName == nameof(TwitchUser.NextCycleAt) ||
                    propertyName == nameof(TwitchUser.CheckingCampaign) ||
                    propertyName == nameof(TwitchUser.CurrentCampaign) ||
                    propertyName == nameof(TwitchUser.CurrentTimeBasedDrop))
                {
                    RunOnUiThreadSafe(RefreshStatusDisplayOnUi);
                    return;
                }

                if (propertyName == nameof(TwitchUser.CurrentDropCurrentSession) ||
                    propertyName == nameof(TwitchUser.CurrentMinutesWatched) ||
                    propertyName == nameof(TwitchUser.RequiredMinutesWatched))
                {
                    RunOnUiThreadSafe(UpdateProgressOnUi);
                    return;
                }

                if (propertyName == nameof(TwitchUser.RefreshInventoryResult))
                {
                    RunOnUiThreadSafe(HandleRefreshResultChangedOnUi);
                    return;
                }

                if (propertyName == nameof(TwitchUser.CampaignNotes))
                {
                    ScheduleCampaignNotesRefresh();
                    return;
                }

                if (propertyName == nameof(TwitchUser.Inventory))
                {
                    RunOnUiThreadSafe(HandleInventoryChangedOnUi);
                }
            }
            catch (Exception ex)
            {
                TryAppendLog(ex.Message);
            }
        }

        private void HandleRefreshResultChangedOnUi()
        {
            if (IsDisposedOrDisposing() || Volatile.Read(ref _inventoryRefreshInProgress) != 0)
            {
                return;
            }

            var result = twitchUser.RefreshInventoryResult;
            if (result == null)
            {
                return;
            }

            if (!result.Success)
            {
                SetInventoryStatusLocalizedOnUi("tab.inventory.refreshFailed", true, ShortenText(result.ErrorMessage, 120));
            }
            else if (_hasRenderedInventory)
            {
                SetInventoryStatusLocalizedOnUi("tab.inventory.updated", false, DateTime.Now.ToString("HH:mm"));
            }
        }

        private void ScheduleCampaignNotesRefresh()
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                return;
            }

            if (Interlocked.Exchange(ref _campaignNotesRefreshScheduled, 1) == 1)
            {
                return;
            }

            if (!RunOnUiThreadSafe(HandleCampaignNotesChangedOnUi))
            {
                Interlocked.Exchange(ref _campaignNotesRefreshScheduled, 0);
            }
        }

        private void HandleCampaignNotesChangedOnUi()
        {
            Interlocked.Exchange(ref _campaignNotesRefreshScheduled, 0);
            if (IsDisposedOrDisposing())
            {
                return;
            }

            if (!IsInventoryTabVisible())
            {
                _inventoryDirty = true;
                return;
            }

            if (!_hasRenderedInventory || twitchUser.Inventory is null)
            {
                return;
            }

            RenderInventoryFromCache(updateStatusTimestamp: false);
        }

        private void HandleInventoryChangedOnUi()
        {
            if (IsDisposedOrDisposing())
            {
                return;
            }

            if (!IsInventoryTabVisible())
            {
                _inventoryDirty = true;
                return;
            }

            if (!_inventoryDirty &&
                _hasRenderedInventory &&
                ReferenceEquals(_lastRenderedInventory, twitchUser.Inventory))
            {
                return;
            }

            _inventoryDirty = false;
            RenderInventoryFromCache(updateStatusTimestamp: true);
        }

        private Control? FindUiMarshalAnchor()
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                return null;
            }

            Control?[] candidates = { labelGame, inventoryTreeView, inventoryStatusLabel, currentTabPage };
            foreach (var candidate in candidates)
            {
                if (candidate != null &&
                    !candidate.IsDisposed &&
                    !candidate.Disposing &&
                    candidate.IsHandleCreated)
                {
                    return candidate;
                }
            }

            // Tabs that were never selected may not have child handles yet; the owner form
            // (or tab control) still provides a valid UI marshaling anchor.
            var parent = currentTabPage?.Parent;
            while (parent != null)
            {
                if (!parent.IsDisposed && !parent.Disposing && parent.IsHandleCreated)
                {
                    return parent;
                }

                parent = parent.Parent;
            }

            return null;
        }

        private bool RunOnUiThreadSafe(Action action)
        {
            if (Volatile.Read(ref _disposed) != 0 || IsDisposedOrDisposing())
            {
                return false;
            }

            if (Environment.CurrentManagedThreadId == _uiThreadId)
            {
                try
                {
                    action();
                    return true;
                }
                catch (Exception ex)
                {
                    TryAppendLog($"UI update failed: {ex.Message}");
                    return false;
                }
            }

            var anchor = FindUiMarshalAnchor();
            if (anchor != null)
            {
                try
                {
                    anchor.BeginInvoke(new Action(() =>
                    {
                        if (Volatile.Read(ref _disposed) != 0 || anchor.IsDisposed || anchor.Disposing)
                        {
                            return;
                        }

                        try
                        {
                            action();
                        }
                        catch (Exception ex)
                        {
                            TryAppendLog($"UI update failed: {ex.Message}");
                        }
                    }));
                    return true;
                }
                catch (ObjectDisposedException)
                {
                }
                catch (InvalidOperationException)
                {
                }
                catch (InvalidAsynchronousStateException)
                {
                }
            }

            var context = _uiSynchronizationContext;
            if (context != null)
            {
                try
                {
                    context.Post(_ =>
                    {
                        if (Volatile.Read(ref _disposed) != 0)
                        {
                            return;
                        }

                        try
                        {
                            action();
                        }
                        catch (Exception ex)
                        {
                            TryAppendLog($"UI update failed: {ex.Message}");
                        }
                    }, null);
                    return true;
                }
                catch (ObjectDisposedException)
                {
                }
                catch (InvalidOperationException)
                {
                }
                catch (InvalidAsynchronousStateException)
                {
                }
            }

            return false;
        }

        private Task<bool> RunOnUiThreadBoolAsync(Func<bool> func)
        {
            if (Volatile.Read(ref _disposed) != 0 || IsDisposedOrDisposing())
            {
                return Task.FromResult(false);
            }

            if (Environment.CurrentManagedThreadId == _uiThreadId)
            {
                try
                {
                    return Task.FromResult(func());
                }
                catch (Exception ex)
                {
                    return Task.FromException<bool>(ex);
                }
            }

            var anchor = FindUiMarshalAnchor();
            if (anchor != null)
            {
                try
                {
                    var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    anchor.BeginInvoke(new Action(() =>
                    {
                        try
                        {
                            if (Volatile.Read(ref _disposed) != 0 || anchor.IsDisposed || anchor.Disposing)
                            {
                                tcs.TrySetResult(false);
                                return;
                            }

                            tcs.TrySetResult(func());
                        }
                        catch (Exception ex)
                        {
                            tcs.TrySetException(ex);
                        }
                    }));

                    return tcs.Task;
                }
                catch (ObjectDisposedException)
                {
                    return Task.FromResult(false);
                }
                catch (InvalidOperationException)
                {
                    return Task.FromResult(false);
                }
                catch (InvalidAsynchronousStateException)
                {
                    return Task.FromResult(false);
                }
            }

            var context = _uiSynchronizationContext;
            if (context != null)
            {
                var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                try
                {
                    context.Post(_ =>
                    {
                        if (Volatile.Read(ref _disposed) != 0)
                        {
                            tcs.TrySetResult(false);
                            return;
                        }

                        try
                        {
                            tcs.TrySetResult(func());
                        }
                        catch (Exception ex)
                        {
                            tcs.TrySetException(ex);
                        }
                    }, null);
                    return tcs.Task;
                }
                catch (ObjectDisposedException)
                {
                    return Task.FromResult(false);
                }
                catch (InvalidOperationException)
                {
                    return Task.FromResult(false);
                }
                catch (InvalidAsynchronousStateException)
                {
                    return Task.FromResult(false);
                }
            }

            return Task.FromResult(false);
        }

        public Task UpdateUI(BotStatus status)
        {
            RunOnUiThreadSafe(RefreshStatusDisplayOnUi);
            return Task.CompletedTask;
        }

        private void ApplyStatusLabelsOnUi()
        {
            var status = twitchUser.Status;
            switch (status)
            {
                case BotStatus.Idle:
                case BotStatus.Seeking:
                case BotStatus.Error:
                case BotStatus.AuthRequired:
                    labelGame.Text = L("tab.game", L("tab.na"));
                    labelDrop.Text = L("tab.drop", L("tab.na"));
                    break;
                default:
                    var gameName = twitchUser.CurrentCampaign?.Game?.DisplayName
                                   ?? twitchUser.CurrentCampaign?.Game?.Name
                                   ?? L("tab.na");
                    labelGame.Text = L("tab.game", gameName);
                    labelDrop.Text = L("tab.drop", twitchUser.CurrentTimeBasedDrop?.Name ?? L("tab.na"));
                    break;
            }
        }

        private void RefreshStatusDisplayOnUi()
        {
            if (IsDisposedOrDisposing())
            {
                return;
            }

            ApplyStatusLabelsOnUi();
            UpdateProgressOnUi();
            UpdateStatusCardOnUi();
        }

        private void ResetProgressDisplay()
        {
            progressBar.Value = 0;
            labelPercentage.Text = L("tab.na");
            labelMinRemaining.Text = L("tab.minutesRemaining", L("tab.na"));
        }

        private void UpdateProgressOnUi()
        {
            if (IsDisposedOrDisposing())
            {
                return;
            }

            if (twitchUser.Status is BotStatus.Idle or BotStatus.Seeking or BotStatus.Error or BotStatus.AuthRequired)
            {
                ResetProgressDisplay();
                return;
            }

            int? currentMinutes = twitchUser.CurrentMinutesWatched;
            int? requiredMinutes = twitchUser.RequiredMinutesWatched;

            if ((currentMinutes is null || requiredMinutes is null) &&
                twitchUser.CurrentDropCurrentSession is { } session)
            {
                currentMinutes ??= session.CurrentMinutesWatched;
                requiredMinutes ??= session.RequiredMinutesWatched;
            }

            if (currentMinutes is null || requiredMinutes is null || requiredMinutes.Value <= 0)
            {
                ResetProgressDisplay();
                return;
            }

            var percentage = (int)Math.Clamp(
                currentMinutes.Value / (double)requiredMinutes.Value * 100,
                0,
                100);
            var remainingMinutes = Math.Max(0, requiredMinutes.Value - currentMinutes.Value);

            progressBar.Value = percentage;
            labelPercentage.Text = $"{percentage}%";
            labelMinRemaining.Text = L("tab.minutesRemaining", remainingMinutes);
        }

        private (string Text, Color Color) BuildStatusDisplay()
        {
            var status = twitchUser.Status;
            var message = twitchUser.StatusMessage?.Trim();
            var error = twitchUser.LastError?.Trim();

            switch (status)
            {
                case BotStatus.Watching:
                    var game = twitchUser.CurrentCampaign?.Game?.DisplayName
                               ?? twitchUser.CurrentCampaign?.Game?.Name
                               ?? L("tab.na");
                    var drop = twitchUser.CurrentTimeBasedDrop?.Name ?? L("tab.na");
                    return (L("tab.status.watching", game, drop), ThemeManager.SuccessColor);
                case BotStatus.Seeking:
                    if (!string.IsNullOrWhiteSpace(message))
                    {
                        return (L("tab.status.seeking", message), ThemeManager.TextColor);
                    }

                    var checking = twitchUser.CheckingCampaign?.Trim();
                    return (string.IsNullOrWhiteSpace(checking)
                        ? L("tab.status.seekingDrop")
                        : L("tab.status.seekingChecking", checking), ThemeManager.TextColor);
                case BotStatus.Paused:
                    return (string.IsNullOrWhiteSpace(message) ? L("tab.status.paused") : L("tab.status.pausedWith", message), ThemeManager.WarningColor);
                case BotStatus.AuthRequired:
                    return (string.IsNullOrWhiteSpace(message) ? L("tab.status.authRequired") : L("tab.status.authRequiredWith", message), ThemeManager.ErrorColor);
                case BotStatus.Error:
                    var errorText = !string.IsNullOrWhiteSpace(error) ? error : message;
                    return (string.IsNullOrWhiteSpace(errorText) ? L("tab.status.error") : L("tab.status.errorWith", errorText), ThemeManager.ErrorColor);
                default:
                    var idleText = L("tab.status.idle");
                    var reasonText = LocalizationService.IdleReason(twitchUser.IdleReason);
                    if (!string.IsNullOrWhiteSpace(reasonText))
                    {
                        if (twitchUser.IdleReason == BotIdleReason.Error && !string.IsNullOrWhiteSpace(error))
                        {
                            idleText = L("status.idle.withDetail", error);
                        }
                        else
                        {
                            idleText = L("status.idle.withDetail", reasonText);
                        }
                    }
                    else
                    {
                        var detail = !string.IsNullOrWhiteSpace(error) ? error : message;
                        if (!string.IsNullOrWhiteSpace(detail))
                        {
                            idleText = L("status.idle.withDetail", detail);
                        }
                    }

                    return (idleText, ThemeManager.TextColor);
            }
        }

        private string BuildTabTitle()
        {
            var login = twitchUser.Login ?? string.Empty;
            var suffix = twitchUser.Status switch
            {
                BotStatus.Watching => L("tab.tabTitle.watching"),
                BotStatus.Seeking => L("tab.tabTitle.seeking"),
                BotStatus.Paused => L("tab.tabTitle.paused"),
                BotStatus.Error => L("tab.tabTitle.error"),
                BotStatus.AuthRequired => L("tab.tabTitle.auth"),
                _ => string.Empty
            };

            return login + suffix;
        }

        private void UpdateStatusCardOnUi()
        {
            var (text, color) = BuildStatusDisplay();

            if (statusLabel != null && !statusLabel.IsDisposed && !statusLabel.Disposing)
            {
                statusLabel.Text = text;
                statusLabel.ForeColor = color;
            }

            if (currentTabPage != null && !currentTabPage.IsDisposed && !currentTabPage.Disposing)
            {
                currentTabPage.Text = BuildTabTitle();
                var tooltip = text;
                var message = twitchUser.StatusMessage?.Trim();
                if (!string.IsNullOrWhiteSpace(message) && !text.Contains(message, StringComparison.Ordinal))
                {
                    tooltip += Environment.NewLine + message;
                }

                var lastError = twitchUser.LastError?.Trim();
                if (!string.IsNullOrWhiteSpace(lastError) &&
                    !tooltip.Contains(lastError, StringComparison.Ordinal))
                {
                    var errorLine = twitchUser.LastErrorAt.HasValue
                        ? L("tab.tooltip.lastErrorAt", FormatInventoryDateTime(twitchUser.LastErrorAt.Value), lastError)
                        : L("tab.tooltip.lastError", lastError);
                    tooltip += Environment.NewLine + errorLine;
                }

                if (twitchUser.NextCycleAt.HasValue)
                {
                    tooltip += Environment.NewLine +
                               L("tab.tooltip.nextCycle", twitchUser.NextCycleAt.Value.ToLocalTime().ToString("HH:mm:ss"));
                }

                currentTabPage.ToolTipText = tooltip;
            }
        }

        private void EnqueueLogLine(string message)
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                return;
            }

            try
            {
                pendingLogLines.Enqueue($"[{DateTime.Now}] {message}");
                while (pendingLogLines.Count > MaxPendingLogLines && pendingLogLines.TryDequeue(out _))
                {
                }
            }
            catch
            {
                // Logging must never break the caller.
            }
        }

        public void SetShowDebugLogs(bool enabled)
        {
            _showDebugLogs = enabled;
        }

        private void UiSink_OnLogReceived(string message, LogEventLevel level)
        {
            try
            {
                if (level < LogEventLevel.Information && !_showDebugLogs)
                {
                    return;
                }

                var prefix = level.ToString().ToUpperInvariant();
                EnqueueLogLine($"{prefix}: {message}");
            }
            catch
            {
            }
        }

        private void LogFlushTimer_Tick(object? sender, EventArgs e)
        {
            try
            {
                FlushPendingLogs();
            }
            catch
            {
            }
        }

        private void FlushPendingLogs()
        {
            if (pendingLogLines.IsEmpty)
            {
                return;
            }

            var textBox = twitchLoggerTextBox;
            if (textBox == null || textBox.IsDisposed || textBox.Disposing)
            {
                return;
            }

            try
            {
                if (textBox.InvokeRequired)
                {
                    if (!textBox.IsHandleCreated)
                    {
                        return;
                    }

                    textBox.BeginInvoke(new Action(FlushPendingLogsOnUi));
                }
                else if (textBox.IsHandleCreated)
                {
                    FlushPendingLogsOnUi();
                }
                else
                {
                    // Safe before the handle exists: the timer runs on the UI thread.
                    FlushPendingLogsOnUi();
                }
            }
            catch (ObjectDisposedException)
            {
            }
            catch (InvalidOperationException)
            {
            }
            catch (InvalidAsynchronousStateException)
            {
            }
        }

        private void FlushPendingLogsOnUi()
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                return;
            }

            var textBox = twitchLoggerTextBox;
            if (textBox == null || textBox.IsDisposed || textBox.Disposing)
            {
                return;
            }

            var builder = new StringBuilder();
            var dequeued = 0;
            while (dequeued < 1000 && pendingLogLines.TryDequeue(out var line))
            {
                builder.Append(line).Append(Environment.NewLine);
                dequeued++;
            }

            if (dequeued == 0)
            {
                return;
            }

            var batch = builder.ToString();
            var linesAdded = 0;
            foreach (var ch in batch)
            {
                if (ch == '\n')
                {
                    linesAdded++;
                }
            }

            if (linesAdded == 0)
            {
                linesAdded = 1;
            }

            textBox.AppendText(batch);
            _logLineCount += linesAdded;
            TrimLogIfNeeded(textBox);
        }

        private void TrimLogIfNeeded(TextBox textBox)
        {
            if (_logLineCount <= LogTrimThresholdLines)
            {
                return;
            }

            while (_logLineCount > LogTrimThresholdLines)
            {
                var index = textBox.GetFirstCharIndexFromLine(LogTrimRemoveLines);
                if (index <= 0)
                {
                    break;
                }

                textBox.Select(0, index);
                textBox.SelectedText = string.Empty;
                _logLineCount -= LogTrimRemoveLines;
            }

            try
            {
                textBox.SelectionStart = textBox.TextLength;
                textBox.SelectionLength = 0;
                textBox.ScrollToCaret();
            }
            catch
            {
            }
        }

        private void InitializeListView()
        {
            // Keep the legacy ListView in the Designer for compatibility, but the
            // inventory is rendered by the tree below.
            inventoryListView.Visible = false;
            twitchLoggerTextBox.MaxLength = 0;

            statusLabel = new Label
            {
                Name = "labelStatus",
                AutoEllipsis = true,
                Location = new Point(6, 15),
                Size = new Size(twitchLoggerTextBox.Width, 22),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                TextAlign = ContentAlignment.MiddleLeft,
                UseMnemonic = false,
                RightToLeft = RightToLeft.No,
                Text = L("tab.status.idle")
            };
            Bot.Controls.Add(statusLabel);
            statusLabel.BringToFront();

            var loggerTop = statusLabel.Bottom + 2;
            var loggerBottom = twitchLoggerTextBox.Bottom;
            twitchLoggerTextBox.Location = new Point(twitchLoggerTextBox.Location.X, loggerTop);
            twitchLoggerTextBox.Height = Math.Max(60, loggerBottom - loggerTop);

            inventoryTreeImageList = new ImageList(components)
            {
                ImageSize = new Size(24, 24),
                ColorDepth = ColorDepth.Depth32Bit,
                TransparentColor = Color.Transparent
            };
            inventoryTreeImageList.Images.Add(NoInventoryIconKey, new Bitmap(24, 24));

            inventoryTreeView = new TreeView
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None,
                FullRowSelect = true,
                HideSelection = false,
                ShowNodeToolTips = true,
                ItemHeight = 28,
                ImageList = inventoryTreeImageList,
                RightToLeft = RightToLeft.No,
                TabIndex = 3
            };

            inventorySearchBox = new TextBox
            {
                Name = "inventorySearchBox",
                PlaceholderText = L("tab.search.placeholder"),
                Dock = DockStyle.Fill,
                Margin = new Padding(3),
                RightToLeft = RightToLeft.No,
                TabIndex = 0
            };
            inventorySearchBox.TextChanged += InventorySearchBox_TextChanged;

            inventoryFilterCombo = new ComboBox
            {
                Name = "inventoryFilterCombo",
                DropDownStyle = ComboBoxStyle.DropDownList,
                Dock = DockStyle.Fill,
                Margin = new Padding(3),
                RightToLeft = RightToLeft.No,
                TabIndex = 1
            };
            inventoryFilterCombo.Items.AddRange(new object[]
            {
                L("tab.filter.all"),
                L("tab.filter.inProgress"),
                L("tab.filter.readyToClaim"),
                L("tab.filter.claimed"),
                L("tab.filter.earned")
            });
            inventoryFilterCombo.SelectedIndex = 0;
            inventoryFilterCombo.SelectedIndexChanged += InventoryFilterCombo_SelectedIndexChanged;

            expandAllButton = new Button
            {
                Name = "inventoryExpandAllButton",
                Text = L("tab.button.expandAll"),
                Dock = DockStyle.Fill,
                AutoSize = true,
                UseVisualStyleBackColor = true,
                RightToLeft = RightToLeft.No,
                TabStop = false
            };
            expandAllButton.Click += ExpandAllButton_Click;

            collapseAllButton = new Button
            {
                Name = "inventoryCollapseAllButton",
                Text = L("tab.button.collapseAll"),
                Dock = DockStyle.Fill,
                AutoSize = true,
                UseVisualStyleBackColor = true,
                RightToLeft = RightToLeft.No,
                TabStop = false
            };
            collapseAllButton.Click += CollapseAllButton_Click;

            inventoryStatusLabel = new Label
            {
                Name = "inventoryStatusLabel",
                AutoEllipsis = true,
                AutoSize = false,
                Dock = DockStyle.Fill,
                Height = 20,
                TextAlign = ContentAlignment.MiddleLeft,
                UseMnemonic = false,
                RightToLeft = RightToLeft.No,
                Text = L("tab.inventory.notLoaded"),
                ForeColor = ThemeManager.TextColor
            };

            inventoryRefreshButton = new Button
            {
                Text = L("tab.button.refresh"),
                Dock = DockStyle.Fill,
                Height = 28,
                UseVisualStyleBackColor = true,
                RightToLeft = RightToLeft.No,
                TabIndex = 2
            };
            inventoryRefreshButton.Click += InventoryRefreshButton_Click;

            inventoryHistoryButton = new Button
            {
                Name = "inventoryHistoryButton",
                Text = L("tab.button.history"),
                Dock = DockStyle.Fill,
                Height = 28,
                UseVisualStyleBackColor = true,
                RightToLeft = RightToLeft.No,
                TabIndex = 4
            };
            inventoryHistoryButton.Click += InventoryHistoryButton_Click;

            var header = new TableLayoutPanel
            {
                Name = "inventoryHeaderPanel",
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 2,
                RowCount = 6,
                RightToLeft = RightToLeft.No,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            for (var i = 0; i < 6; i++)
            {
                header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            }

            header.RowStyles[3] = new RowStyle(SizeType.Absolute, 22F);

            header.Controls.Add(inventorySearchBox, 0, 0);
            header.SetColumnSpan(inventorySearchBox, 2);
            header.Controls.Add(inventoryFilterCombo, 0, 1);
            header.SetColumnSpan(inventoryFilterCombo, 2);
            header.Controls.Add(expandAllButton, 0, 2);
            header.Controls.Add(collapseAllButton, 1, 2);
            header.Controls.Add(inventoryStatusLabel, 0, 3);
            header.SetColumnSpan(inventoryStatusLabel, 2);
            header.Controls.Add(inventoryRefreshButton, 0, 4);
            header.SetColumnSpan(inventoryRefreshButton, 2);
            header.Controls.Add(inventoryHistoryButton, 0, 5);
            header.SetColumnSpan(inventoryHistoryButton, 2);

            inventoryPanel = new Panel
            {
                Dock = DockStyle.Fill,
                RightToLeft = RightToLeft.No
            };
            inventoryPanel.Controls.Add(inventoryTreeView);
            inventoryPanel.Controls.Add(header);

            groupBox2.Controls.Add(inventoryPanel);
            inventoryPanel.BringToFront();

            var split = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Vertical,
                SplitterWidth = 6,
                IsSplitterFixed = false
            };

            currentTabPage.Controls.Add(split);
            split.Panel1.Controls.Add(Bot);
            split.Panel2.Controls.Add(groupBox2);
            Bot.Dock = DockStyle.Fill;
            groupBox2.Dock = DockStyle.Fill;
            split.BringToFront();

            var splitInitialized = false;
            void InitializeSplitter()
            {
                if (splitInitialized || split.IsDisposed || split.Width < 600) return;
                split.Panel1MinSize = 350;
                split.Panel2MinSize = 220;
                split.SplitterDistance = Math.Max(split.Panel1MinSize, split.Width - 300);
                splitInitialized = true;
            }

            split.SizeChanged += (_, _) => InitializeSplitter();
            // The tab page already has a real size during construction, so the
            // SizeChanged event may not fire again before the user resizes.
            InitializeSplitter();

            inventoryRefreshTimer = new System.Windows.Forms.Timer(components)
            {
                Interval = 300_000
            };
            inventoryRefreshTimer.Tick += InventoryRefreshTimer_Tick;

            logFlushTimer = new System.Windows.Forms.Timer(components)
            {
                Interval = LogFlushIntervalMs
            };
            logFlushTimer.Tick += LogFlushTimer_Tick;

            searchDebounceTimer = new System.Windows.Forms.Timer(components)
            {
                Interval = SearchDebounceIntervalMs
            };
            searchDebounceTimer.Tick += SearchDebounceTimer_Tick;
        }

        private void InventoryTreeView_HandleCreated(object? sender, EventArgs e)
        {
            try
            {
                ApplyPendingInventoryUiStateOnUi();
                LoadVisibleInventoryIfNeeded();
            }
            catch (Exception ex)
            {
                TryAppendLog(ex.Message);
            }
        }

        private async void InventoryRefreshTimer_Tick(object? sender, EventArgs e)
        {
            try
            {
                if (!IsInventoryTabVisible())
                {
                    return;
                }

                await RefreshInventoryAsync();
            }
            catch (Exception ex)
            {
                TryAppendLog($"Inventory refresh failed: {ex.Message}");
            }
        }

        private void TwitchUserTab_VisibleChanged(object? sender, EventArgs e)
        {
            try
            {
                if (!IsInventoryTabVisible())
                {
                    return;
                }

                FlushPendingLogs();
                RefreshStatusDisplayOnUi();
                ApplyPendingInventoryUiStateOnUi();
                LoadVisibleInventoryIfNeeded();
            }
            catch (Exception ex)
            {
                TryAppendLog(ex.Message);
            }
        }

        private void LoadVisibleInventoryIfNeeded()
        {
            if (!_initialized || IsDisposedOrDisposing() || !IsInventoryTabVisible())
            {
                return;
            }

            var inventory = twitchUser.Inventory;
            if (_inventoryDirty ||
                !_hasRenderedInventory ||
                !ReferenceEquals(_lastRenderedInventory, inventory))
            {
                _inventoryDirty = false;
                RenderInventoryFromCache(updateStatusTimestamp: true);
            }

            KickCampaignNamesRefreshIfNeeded();
        }

        private bool IsCampaignNamesCacheStale()
        {
            lock (campaignNamesLock)
            {
                return _campaignNamesUpdatedUtc == DateTime.MinValue ||
                    DateTime.UtcNow - _campaignNamesUpdatedUtc >= CampaignNamesMaxAge;
            }
        }

        private void KickCampaignNamesRefreshIfNeeded()
        {
            if (!_initialized || IsDisposedOrDisposing() || !IsInventoryTabVisible())
            {
                return;
            }

            if (!IsCampaignNamesCacheStale())
            {
                return;
            }

            _ = RefreshCampaignNamesForVisibleTabAsync();
        }

        private async Task RefreshCampaignNamesForVisibleTabAsync()
        {
            try
            {
                var updated = await RefreshCampaignNamesIfStaleAsync().ConfigureAwait(false);
                if (!updated || IsDisposedOrDisposing())
                {
                    return;
                }

                await RunOnUiThreadBoolAsync(() =>
                {
                    if (IsDisposedOrDisposing())
                    {
                        return false;
                    }

                    if (!IsInventoryTabVisible())
                    {
                        _inventoryDirty = true;
                        return false;
                    }

                    if (!_hasRenderedInventory && twitchUser.Inventory == null)
                    {
                        return false;
                    }

                    RenderInventoryFromCache(updateStatusTimestamp: false);
                    return true;
                }).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                TryAppendLog($"Campaign name lookup failed: {ex.Message}");
            }
        }

        private bool IsInventoryTabVisible()
        {
            return _initialized
                && !IsDisposedOrDisposing()
                && currentTabPage.Visible;
        }

        private async void InventoryRefreshButton_Click(object? sender, EventArgs e)
        {
            try
            {
                await RefreshInventoryAsync();
            }
            catch (Exception ex)
            {
                TryAppendLog($"Inventory refresh failed: {ex.Message}");
            }
        }

        private void InventoryHistoryButton_Click(object? sender, EventArgs e)
        {
            try
            {
                ShowRewardHistory();
            }
            catch (Exception ex)
            {
                TryAppendLog($"Unable to open reward history: {ex.Message}");
            }
        }

        public void ShowRewardHistory()
        {
            if (IsDisposedOrDisposing())
            {
                return;
            }

            using var form = new RewardHistoryForm(twitchUser?.Login);
            var owner = FindForm();
            if (owner is not null && !owner.IsDisposed && !owner.Disposing)
            {
                form.ShowDialog(owner);
            }
            else
            {
                form.ShowDialog();
            }
        }

        public Task RefreshInventoryAsyncPublic()
        {
            return RefreshInventoryAsync();
        }

        public Task RefreshInventoryNowAsync()
        {
            return RefreshInventoryAsync();
        }

        public void RefreshInventory()
        {
            try
            {
                _ = RefreshInventoryAsync();
            }
            catch (Exception ex)
            {
                TryAppendLog($"Inventory refresh failed: {ex.Message}");
            }
        }

        public void FocusSearch()
        {
            try
            {
                if (Volatile.Read(ref _disposed) != 0)
                {
                    return;
                }

                var box = inventorySearchBox;
                if (box == null || box.IsDisposed || box.Disposing || !box.IsHandleCreated)
                {
                    return;
                }

                if (box.InvokeRequired)
                {
                    box.BeginInvoke(new Action(() =>
                    {
                        try
                        {
                            if (!box.IsDisposed && !box.Disposing)
                            {
                                box.Focus();
                                box.SelectAll();
                            }
                        }
                        catch
                        {
                        }
                    }));
                    return;
                }

                box.Focus();
                box.SelectAll();
            }
            catch
            {
            }
        }

        public void FocusInventorySearch()
        {
            FocusSearch();
        }

        public async Task RefreshInventoryAsync()
        {
            if (!_initialized || IsDisposedOrDisposing())
            {
                return;
            }

            if (Interlocked.Exchange(ref _inventoryRefreshInProgress, 1) == 1)
            {
                return;
            }

            try
            {
                Volatile.Write(ref _inventoryBusyState, 1);
                RecordPendingInventoryStatus("tab.inventory.refreshing", false);
                try
                {
                    await RunOnUiThreadBoolAsync(() =>
                    {
                        ApplyPendingInventoryUiStateOnUi();
                        return true;
                    }).ConfigureAwait(false);
                }
                catch
                {
                }

                var namesUpdated = false;
                try
                {
                    namesUpdated = await RefreshCampaignNamesIfStaleAsync().ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    TryAppendLog($"Campaign name lookup failed: {ex.Message}");
                }

                string? failure = null;
                try
                {
                    var result = await twitchUser.RefreshInventoryAsync().ConfigureAwait(false);
                    if (result is { Success: false })
                    {
                        failure = string.IsNullOrWhiteSpace(result.ErrorMessage)
                            ? "Unknown error"
                            : result.ErrorMessage;
                    }
                }
                catch (Exception ex)
                {
                    failure = string.IsNullOrWhiteSpace(ex.Message) ? ex.GetType().Name : ex.Message;
                }

                if (failure != null)
                {
                    TryAppendLog($"Inventory refresh failed: {failure}");
                }

                var failed = failure;
                var updatedNames = namesUpdated;
                var failedResult = failed != null;
                var statusKey = failedResult ? "tab.inventory.refreshFailed" : "tab.inventory.updated";
                var statusArg = failedResult
                    ? (object)ShortenText(failed!, 120)
                    : DateTime.Now.ToString("HH:mm");
                RecordPendingInventoryStatus(statusKey, failedResult, statusArg);
                try
                {
                    await RunOnUiThreadBoolAsync(() =>
                    {
                        if (IsDisposedOrDisposing())
                        {
                            return false;
                        }

                        try
                        {
                            if (!IsInventoryTabVisible())
                            {
                                _inventoryDirty = true;
                                SetInventoryStatusLocalizedOnUi(statusKey, failedResult, statusArg);
                                ClearPendingInventoryStatus();
                                return true;
                            }

                            var shouldRender = !_hasRenderedInventory
                                || _inventoryDirty
                                || !ReferenceEquals(_lastRenderedInventory, twitchUser.Inventory)
                                || (updatedNames && !failedResult);

                            if (shouldRender)
                            {
                                RenderInventoryFromCache(updateStatusTimestamp: false);
                                if (_inventoryStatusIsError)
                                {
                                    ClearPendingInventoryStatus();
                                    return true;
                                }
                            }
                            else if (_hasRenderedInventory)
                            {
                                // Keep the existing tree (including its expansion state) on unchanged or failed refreshes.
                                _inventoryDirty = false;
                            }

                            SetInventoryStatusLocalizedOnUi(statusKey, failedResult, statusArg);
                            ClearPendingInventoryStatus();
                        }
                        catch (Exception ex)
                        {
                            TryAppendLog($"Inventory display failed: {ex.Message}");
                            SetInventoryStatusLocalizedOnUi("tab.inventory.refreshFailed", true, ShortenText(ex.Message, 120));
                            ClearPendingInventoryStatus();
                        }

                        return true;
                    }).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    TryAppendLog($"Inventory display failed: {ex.Message}");
                }
            }
            catch (Exception ex)
            {
                TryAppendLog($"Inventory refresh failed: {ex.Message}");
            }
            finally
            {
                Volatile.Write(ref _inventoryBusyState, 0);
                try
                {
                    await RunOnUiThreadBoolAsync(() =>
                    {
                        ApplyPendingInventoryUiStateOnUi();
                        return true;
                    }).ConfigureAwait(false);
                }
                catch
                {
                }

                Interlocked.Exchange(ref _inventoryRefreshInProgress, 0);
            }
        }

        private async Task<bool> RefreshCampaignNamesIfStaleAsync()
        {
            if (!IsCampaignNamesCacheStale())
            {
                return false;
            }

            if (Interlocked.Exchange(ref _campaignNamesRefreshInProgress, 1) == 1)
            {
                return false;
            }

            try
            {
                var campaigns = await twitchUser.TwitchRepository.FetchDropsAsync().ConfigureAwait(false);
                var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                if (campaigns != null)
                {
                    foreach (var campaign in campaigns)
                    {
                        if (campaign == null)
                        {
                            continue;
                        }

                        if (!string.IsNullOrWhiteSpace(campaign.Id) && !string.IsNullOrWhiteSpace(campaign.Name))
                        {
                            names[campaign.Id] = campaign.Name;
                        }
                    }
                }

                lock (campaignNamesLock)
                {
                    _campaignNames = names;
                    _campaignNamesUpdatedUtc = DateTime.UtcNow;
                }

                return true;
            }
            catch (Exception ex)
            {
                TryAppendLog($"Campaign name lookup failed: {ex.Message}");
                return false;
            }
            finally
            {
                Interlocked.Exchange(ref _campaignNamesRefreshInProgress, 0);
            }
        }

        private Dictionary<string, string> GetCampaignNamesSnapshot()
        {
            lock (campaignNamesLock)
            {
                return new Dictionary<string, string>(_campaignNames, StringComparer.OrdinalIgnoreCase);
            }
        }

        private void RecordPendingInventoryStatus(string key, bool isError, params object[] args)
        {
            lock (_inventoryUiStateLock)
            {
                _pendingInventoryStatusKey = key;
                _pendingInventoryStatusIsError = isError;
                _pendingInventoryStatusArgs = args ?? Array.Empty<object>();
            }
        }

        private void ClearPendingInventoryStatus()
        {
            lock (_inventoryUiStateLock)
            {
                _pendingInventoryStatusKey = null;
                _pendingInventoryStatusArgs = Array.Empty<object>();
            }
        }

        private void ApplyPendingInventoryUiStateOnUi()
        {
            if (IsDisposedOrDisposing())
            {
                return;
            }

            var button = inventoryRefreshButton;
            if (button != null && !button.IsDisposed && !button.Disposing)
            {
                button.Enabled = Volatile.Read(ref _inventoryBusyState) == 0;
            }

            string? key;
            bool isError;
            object[] args;
            lock (_inventoryUiStateLock)
            {
                key = _pendingInventoryStatusKey;
                isError = _pendingInventoryStatusIsError;
                args = _pendingInventoryStatusArgs;
                _pendingInventoryStatusKey = null;
                _pendingInventoryStatusArgs = Array.Empty<object>();
            }

            if (key != null)
            {
                SetInventoryStatusLocalizedOnUi(key, isError, args);
            }
        }

        private void SetInventoryStatusLocalizedOnUi(string key, bool isError, params object[] args)
        {
            _inventoryStatusKey = key;
            _inventoryStatusArgs = args;
            SetInventoryStatusTextOnUi(L(key, args), isError);
        }

        private void SetInventoryStatusTextOnUi(string text, bool isError)
        {
            var label = inventoryStatusLabel;
            if (label == null || label.IsDisposed || label.Disposing)
            {
                return;
            }

            label.Text = text;
            label.ForeColor = isError ? ThemeManager.ErrorColor : ThemeManager.TextColor;
            label.Tag = text;
            _inventoryStatusIsError = isError;
        }

        private void RenderInventoryFromCache(bool updateStatusTimestamp)
        {
            if (IsDisposedOrDisposing())
            {
                return;
            }

            var tree = inventoryTreeView;
            if (tree == null || tree.IsDisposed || tree.Disposing || tree.InvokeRequired)
            {
                return;
            }

            var generation = Interlocked.Increment(ref _inventoryLoadGeneration);
            _lastRenderedInventory = twitchUser.Inventory;
            _inventoryDirty = false;

            IReadOnlyList<InventoryViewItem> built;
            try
            {
                built = InventoryViewBuilder.Build(twitchUser.Inventory, GetCampaignNamesSnapshot());
            }
            catch (Exception ex)
            {
                TryAppendLog($"Inventory display failed: {ex.Message}");
                built = Array.Empty<InventoryViewItem>();
            }

            _allInventoryItems = built;
            _hasRenderedInventory = true;
            RenderFilteredInventoryOnUi(generation, saveState: true, updateStatusTimestamp: updateStatusTimestamp);
        }

        private void ApplyInventoryFilterOnUi()
        {
            if (IsDisposedOrDisposing() || !_initialized)
            {
                return;
            }

            var tree = inventoryTreeView;
            if (tree == null || tree.IsDisposed || tree.Disposing || tree.InvokeRequired)
            {
                return;
            }

            if (!_hasRenderedInventory)
            {
                if (twitchUser.Inventory != null)
                {
                    RenderInventoryFromCache(updateStatusTimestamp: true);
                }
                else
                {
                    ShowInventoryMessageOnUi(L("tab.inventory.noItemsYet"));
                }

                return;
            }

            var generation = Interlocked.Increment(ref _inventoryLoadGeneration);
            RenderFilteredInventoryOnUi(generation, saveState: true, updateStatusTimestamp: false);
        }

        private void RenderFilteredInventoryOnUi(int generation, bool saveState, bool updateStatusTimestamp)
        {
            if (IsDisposedOrDisposing())
            {
                return;
            }

            IReadOnlyList<InventoryViewItem> displayItems;
            try
            {
                var filter = GetSelectedStatusFilter();
                var search = inventorySearchBox != null && !inventorySearchBox.IsDisposed && !inventorySearchBox.Disposing
                    ? inventorySearchBox.Text
                    : string.Empty;
                displayItems = InventoryViewFilter.Apply(_allInventoryItems, search, filter);
            }
            catch (Exception ex)
            {
                TryAppendLog($"Inventory filter failed: {ex.Message}");
                displayItems = _allInventoryItems;
            }

            _displayedItems = displayItems;

            if (displayItems.Count == 0)
            {
                var message = _allInventoryItems.Count == 0
                    ? L("tab.inventory.noItemsYet")
                    : L("tab.inventory.noMatches");
                ShowInventoryMessageOnUi(message);
                UpdateReferencedImageKeys(Array.Empty<InventoryViewItem>());
                _nodesByImageUrl = new Dictionary<string, List<TreeNode>>(StringComparer.Ordinal);
                if (updateStatusTimestamp && !_inventoryStatusIsError)
                {
                    SetInventoryStatusLocalizedOnUi("tab.inventory.updated", false, DateTime.Now.ToString("HH:mm"));
                }

                return;
            }

            UpdateInventoryTree(displayItems, generation, saveState, updateStatusTimestamp);
        }

        private InventoryStatusFilter GetSelectedStatusFilter()
        {
            var combo = inventoryFilterCombo;
            if (combo == null || combo.IsDisposed || combo.Disposing)
            {
                return InventoryStatusFilter.All;
            }

            var index = combo.SelectedIndex;
            if (index < 0 || index >= FilterOrder.Length)
            {
                return InventoryStatusFilter.All;
            }

            return FilterOrder[index];
        }

        private void UpdateInventoryTree(
            IReadOnlyList<InventoryViewItem> displayItems,
            int generation,
            bool saveState,
            bool updateStatusTimestamp)
        {
            var tree = inventoryTreeView;
            if (tree == null || tree.IsDisposed || tree.Disposing || tree.InvokeRequired || Volatile.Read(ref _disposed) != 0)
            {
                return;
            }

            try
            {
                if (saveState)
                {
                    var captured = CaptureTreeState();
                    if (captured != null)
                    {
                        _lastTreeState = captured;
                    }
                }

                UpdateReferencedImageKeys(displayItems);

                var inProgress = displayItems
                    .Where(item => item.Section == InventoryViewSection.InProgress)
                    .ToList();
                var earned = displayItems
                    .Where(item => item.Section == InventoryViewSection.Earned)
                    .ToList();
                var gameEvents = displayItems
                    .Where(item => item.Section == InventoryViewSection.GameEvents)
                    .ToList();

                var inProgressTitle = BuildSectionTitle(L("tab.section.inProgress"), inProgress, InventoryViewSection.InProgress);
                var earnedTitle = BuildSectionTitle(L("tab.section.earned"), earned, InventoryViewSection.Earned);

                var state = _lastTreeState;
                Dictionary<string, TreeNode>? nodesByName = null;

                tree.BeginUpdate();
                try
                {
                    tree.Nodes.Clear();

                    var inProgressNode = BuildSectionNode("section:InProgress", inProgressTitle, inProgress);
                    var earnedNode = BuildSectionNode("section:Earned", earnedTitle, earned);
                    tree.Nodes.Add(inProgressNode);
                    tree.Nodes.Add(earnedNode);

                    if (gameEvents.Count > 0)
                    {
                        var gameEventsTitle = BuildSectionTitle(L("tab.section.gameEvents"), gameEvents, InventoryViewSection.GameEvents);
                        var gameEventsNode = BuildSectionNode("section:GameEvents", gameEventsTitle, gameEvents);
                        tree.Nodes.Add(gameEventsNode);
                    }

                    nodesByName = CollectNodesByName(tree.Nodes);
                    if (state != null)
                    {
                        RestoreExpansion(nodesByName, state);
                    }

                    _nodesByImageUrl = BuildNodesByImageUrl(tree.Nodes);
                }
                finally
                {
                    tree.EndUpdate();
                }

                if (state != null && nodesByName != null)
                {
                    RestoreSelectionAndTop(tree, nodesByName, state);
                }

                if (updateStatusTimestamp && !_inventoryStatusIsError)
                {
                    SetInventoryStatusLocalizedOnUi("tab.inventory.updated", false, DateTime.Now.ToString("HH:mm"));
                }

                StartInventoryImageLoading(displayItems, generation);
            }
            catch (Exception ex)
            {
                TryAppendLog($"Inventory display failed: {ex.Message}");
                ShowInventoryMessageOnUi(L("tab.inventory.unavailable"));
                SetInventoryStatusLocalizedOnUi("tab.inventory.unavailable", true);
            }
        }

        private static string BuildSectionTitle(string label, IReadOnlyList<InventoryViewItem> items, InventoryViewSection section)
        {
            var campaigns = InventoryViewBuilder.CountCampaigns(items, section);
            var drops = InventoryViewBuilder.CountDrops(items, section);
            return L("tab.section.title", label, $"{LocalizationService.CampaignCount(campaigns)}, {LocalizationService.DropCount(drops)}");
        }

        private TreeNode BuildSectionNode(string sectionName, string title, IReadOnlyList<InventoryViewItem> items)
        {
            var sectionNode = new TreeNode(title)
            {
                Name = sectionName
            };
            ApplyImageKey(sectionNode, null);

            var gameGroups = items
                .GroupBy(
                    item => string.IsNullOrWhiteSpace(item.GameName) ? L("tab.node.unknownGame") : item.GameName,
                    StringComparer.OrdinalIgnoreCase)
                .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase);

            foreach (var gameGroup in gameGroups)
            {
                var gameItems = gameGroup.ToList();
                var gameImageUrl = gameItems
                    .Select(item => item.GameImageUrl)
                    .FirstOrDefault(url => !string.IsNullOrWhiteSpace(url));
                var gameNode = new TreeNode(gameGroup.Key)
                {
                    Name = $"game:{NormalizeNodeKeyPart(gameGroup.Key, lowerCase: true)}"
                };
                if (!string.IsNullOrWhiteSpace(gameImageUrl))
                {
                    gameNode.Tag = gameImageUrl;
                }

                ApplyImageKey(gameNode, GetInventoryImageKey(gameImageUrl));

                var campaignGroups = gameItems
                    .GroupBy(
                        item => string.IsNullOrWhiteSpace(item.CampaignId)
                            ? $"name:{item.CampaignName}"
                            : $"id:{item.CampaignId}",
                        StringComparer.OrdinalIgnoreCase)
                    .OrderBy(group => group.First().CampaignName, StringComparer.OrdinalIgnoreCase);

                foreach (var campaignGroup in campaignGroups)
                {
                    var campaignItems = campaignGroup.ToList();
                    var campaignLevelItem = campaignItems.FirstOrDefault(item => item.IsCampaignLevel);
                    var campaignName = string.IsNullOrWhiteSpace(campaignItems[0].CampaignName)
                        ? L("tab.node.unknownCampaign")
                        : campaignItems[0].CampaignName;
                    var campaignId = campaignItems
                        .Select(item => item.CampaignId)
                        .FirstOrDefault(id => !string.IsNullOrWhiteSpace(id));
                    var endsAt = campaignItems
                        .Select(item => item.EndsAt)
                        .FirstOrDefault(value => value.HasValue);

                    var campaignText = campaignName;
                    if (endsAt.HasValue)
                    {
                        campaignText = L("tab.campaign.ends", campaignText, FormatInventoryDate(endsAt.Value));
                    }

                    if (campaignLevelItem != null && !string.IsNullOrWhiteSpace(campaignLevelItem.StatusText))
                    {
                        campaignText += $"  {LocalizationService.InventoryStatus(campaignLevelItem.StatusText)}";
                    }

                    var campaignImageUrl = FirstNonEmpty(campaignLevelItem?.ImageUrl, gameImageUrl);
                    var campaignNode = new TreeNode(campaignText)
                    {
                        Name = $"campaign:{NormalizeNodeKeyPart(FirstNonEmpty(campaignId, campaignName))}",
                        ToolTipText = BuildCampaignToolTip(campaignItems, campaignLevelItem, endsAt)
                    };
                    if (!string.IsNullOrWhiteSpace(campaignImageUrl))
                    {
                        campaignNode.Tag = campaignImageUrl;
                    }

                    ApplyImageKey(campaignNode, GetInventoryImageKey(campaignImageUrl));

                    var dropItems = campaignItems
                        .Where(item => !item.IsCampaignLevel)
                        .OrderBy(item => item.RequiredMinutes)
                        .ThenBy(item => item.Name, StringComparer.OrdinalIgnoreCase);

                    foreach (var drop in dropItems)
                    {
                        var localizedDropStatus = LocalizationService.InventoryStatus(drop.StatusText);
                        var dropText = string.IsNullOrWhiteSpace(localizedDropStatus)
                            ? drop.Name
                            : $"{drop.Name}  {localizedDropStatus}";
                        var dropNode = new TreeNode(dropText)
                        {
                            Name = $"drop:{NormalizeNodeKeyPart(FirstNonEmpty(drop.Id, drop.Name))}",
                            ToolTipText = BuildDropToolTip(drop)
                        };
                        if (!string.IsNullOrWhiteSpace(drop.ImageUrl))
                        {
                            dropNode.Tag = drop.ImageUrl;
                        }

                        ApplyImageKey(dropNode, GetInventoryImageKey(drop.ImageUrl));
                        campaignNode.Nodes.Add(dropNode);
                    }

                    gameNode.Nodes.Add(campaignNode);
                }

                sectionNode.Nodes.Add(gameNode);
            }

            return sectionNode;
        }

        private static string NormalizeNodeKeyPart(string? value, bool lowerCase = false)
        {
            var trimmed = (value ?? string.Empty).Trim();
            if (trimmed.Length == 0)
            {
                trimmed = "unknown";
            }

            return lowerCase ? trimmed.ToLowerInvariant() : trimmed;
        }

        private static string? FirstNonEmpty(params string?[] values)
        {
            foreach (var value in values)
            {
                if (!string.IsNullOrWhiteSpace(value))
                {
                    return value;
                }
            }

            return null;
        }

        private static string ShortenText(string? text, int maxLength)
        {
            var value = string.IsNullOrWhiteSpace(text) ? L("tab.inventory.unknownError") : text.Trim();
            return value.Length <= maxLength ? value : value[..maxLength] + "...";
        }

        private void AppendCampaignNoteLine(List<string> lines, string? campaignId)
        {
            var note = twitchUser.GetCampaignNote(campaignId);
            if (note is not null)
            {
                lines.Add(note.ToTooltipText());
            }
        }

        private string BuildCampaignToolTip(
            IReadOnlyList<InventoryViewItem> campaignItems,
            InventoryViewItem? campaignLevelItem,
            DateTime? endsAt)
        {
            var first = campaignItems[0];
            var lines = new List<string>
            {
                L("tab.tooltip.game", first.GameName),
                L("tab.tooltip.campaign", first.CampaignName)
            };

            if (endsAt.HasValue)
            {
                lines.Add(L("tab.tooltip.ends", FormatInventoryDateTime(endsAt.Value)));
            }

            if (campaignLevelItem != null)
            {
                lines.Add(L("tab.tooltip.progress", BuildProgressText(campaignLevelItem)));
                lines.Add(L("tab.tooltip.status", LocalizationService.InventoryStatus(campaignLevelItem.StatusText)));
            }
            else
            {
                lines.Add(L("tab.tooltip.drops", campaignItems.Count(item => !item.IsCampaignLevel)));
            }

            AppendAccountAndDetailsLines(lines, campaignLevelItem ?? first);

            var noteCampaignId = campaignItems
                .Select(item => item.CampaignId)
                .FirstOrDefault(id => !string.IsNullOrWhiteSpace(id));
            AppendCampaignNoteLine(lines, noteCampaignId);

            return string.Join(Environment.NewLine, lines);
        }

        private string BuildDropToolTip(InventoryViewItem item)
        {
            var lines = new List<string>
            {
                L("tab.tooltip.game", item.GameName),
                L("tab.tooltip.campaign", item.CampaignName)
            };

            if (item.EndsAt.HasValue)
            {
                lines.Add(L("tab.tooltip.ends", FormatInventoryDateTime(item.EndsAt.Value)));
            }

            lines.Add(L("tab.tooltip.progress", BuildProgressText(item)));
            lines.Add(L("tab.tooltip.status", LocalizationService.InventoryStatus(item.StatusText)));

            AppendAccountAndDetailsLines(lines, item);
            AppendCampaignNoteLine(lines, item.CampaignId);

            if (item.LastAwardedAt.HasValue)
            {
                lines.Add(L("tab.tooltip.lastAwarded", FormatInventoryDateTime(item.LastAwardedAt.Value)));
            }

            return string.Join(Environment.NewLine, lines);
        }

        private static void AppendAccountAndDetailsLines(List<string> lines, InventoryViewItem item)
        {
            if (item.IsAccountConnected.HasValue || item.NeedsAccountLink)
            {
                var linkState = item.IsAccountConnected == true ? L("tab.tooltip.linked") : L("tab.tooltip.notLinked");
                lines.Add(L("tab.tooltip.account", linkState));
                if (item.NeedsAccountLink)
                {
                    lines.Add(string.IsNullOrWhiteSpace(item.AccountLinkURL)
                        ? L("tab.tooltip.linkRequired")
                        : L("tab.tooltip.linkAccount", item.AccountLinkURL));
                }
            }

            if (!string.IsNullOrWhiteSpace(item.DetailsURL))
            {
                lines.Add(L("tab.tooltip.details", item.DetailsURL));
            }
        }

        private static string BuildProgressText(InventoryViewItem item)
        {
            if (item.RequiredMinutes > 0)
            {
                return L("tab.progress.minutes", item.CurrentMinutes, item.RequiredMinutes);
            }

            return item.CurrentMinutes > 0 ? L("tab.progress.minutesOnly", item.CurrentMinutes) : L("tab.progress.na");
        }

        private static string FormatInventoryDate(DateTime value)
        {
            if (value == DateTime.MinValue)
            {
                return L("tab.date.unknown");
            }

            return value.ToLocalTime().ToString("yyyy-MM-dd");
        }

        private static string FormatInventoryDateTime(DateTime value)
        {
            if (value == DateTime.MinValue)
            {
                return L("tab.date.unknown");
            }

            return value.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
        }

        private static void ApplyImageKey(TreeNode node, string? imageKey)
        {
            if (string.IsNullOrEmpty(imageKey))
            {
                node.ImageKey = NoInventoryIconKey;
                node.SelectedImageKey = NoInventoryIconKey;
                node.ImageIndex = -1;
                node.SelectedImageIndex = -1;
                return;
            }

            node.ImageKey = imageKey;
            node.SelectedImageKey = imageKey;
        }

        private TreeUiState? CaptureTreeState()
        {
            var tree = inventoryTreeView;
            if (tree == null || tree.IsDisposed || tree.Disposing)
            {
                return null;
            }

            var expanded = new HashSet<string>(StringComparer.Ordinal);
            var hasNamedNodes = false;
            void Walk(TreeNodeCollection nodes)
            {
                foreach (TreeNode node in nodes)
                {
                    if (!string.IsNullOrEmpty(node.Name))
                    {
                        hasNamedNodes = true;
                        if (node.IsExpanded)
                        {
                            expanded.Add(node.Name);
                        }
                    }

                    Walk(node.Nodes);
                }
            }

            Walk(tree.Nodes);
            if (!hasNamedNodes)
            {
                return null;
            }

            var selected = tree.SelectedNode?.Name;
            var top = tree.TopNode?.Name;
            return new TreeUiState(
                expanded,
                string.IsNullOrEmpty(selected) ? null : selected,
                string.IsNullOrEmpty(top) ? null : top);
        }

        private static Dictionary<string, TreeNode> CollectNodesByName(TreeNodeCollection nodes)
        {
            var map = new Dictionary<string, TreeNode>(StringComparer.Ordinal);
            void Walk(TreeNodeCollection collection)
            {
                foreach (TreeNode node in collection)
                {
                    if (!string.IsNullOrEmpty(node.Name))
                    {
                        map.TryAdd(node.Name, node);
                    }

                    Walk(node.Nodes);
                }
            }

            Walk(nodes);
            return map;
        }

        private static void RestoreExpansion(Dictionary<string, TreeNode> nodesByName, TreeUiState state)
        {
            foreach (var name in state.Expanded)
            {
                if (nodesByName.TryGetValue(name, out var node))
                {
                    node.Expand();
                }
            }
        }

        private static void RestoreSelectionAndTop(TreeView tree, Dictionary<string, TreeNode> nodesByName, TreeUiState state)
        {
            if (state.Selected != null && nodesByName.TryGetValue(state.Selected, out var selected))
            {
                try
                {
                    tree.SelectedNode = selected;
                }
                catch
                {
                }
            }

            if (state.Top != null && nodesByName.TryGetValue(state.Top, out var top))
            {
                try
                {
                    tree.TopNode = top;
                }
                catch
                {
                }
            }
        }

        private static Dictionary<string, List<TreeNode>> BuildNodesByImageUrl(TreeNodeCollection nodes)
        {
            var map = new Dictionary<string, List<TreeNode>>(StringComparer.Ordinal);
            void Walk(TreeNodeCollection collection)
            {
                foreach (TreeNode node in collection)
                {
                    if (node.Tag is string url && !string.IsNullOrWhiteSpace(url))
                    {
                        if (!map.TryGetValue(url, out var list))
                        {
                            list = new List<TreeNode>();
                            map[url] = list;
                        }

                        list.Add(node);
                    }

                    Walk(node.Nodes);
                }
            }

            Walk(nodes);
            return map;
        }

        private void UpdateReferencedImageKeys(IReadOnlyList<InventoryViewItem> items)
        {
            var urls = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in items)
            {
                if (!string.IsNullOrWhiteSpace(item.GameImageUrl))
                {
                    urls.Add(item.GameImageUrl);
                }

                if (!string.IsNullOrWhiteSpace(item.ImageUrl))
                {
                    urls.Add(item.ImageUrl);
                }
            }

            lock (imageListLock)
            {
                referencedImageKeys.Clear();
                foreach (var url in urls)
                {
                    referencedImageKeys.Add(url);
                }
            }
        }

        private void StartInventoryImageLoading(IReadOnlyList<InventoryViewItem> items, int generation)
        {
            var urls = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in items)
            {
                if (!string.IsNullOrWhiteSpace(item.GameImageUrl))
                {
                    urls.Add(item.GameImageUrl);
                }

                if (!string.IsNullOrWhiteSpace(item.ImageUrl))
                {
                    urls.Add(item.ImageUrl);
                }
            }

            var cts = new CancellationTokenSource();
            var previous = Interlocked.Exchange(ref _imageLoadCts, cts);
            try
            {
                previous?.Cancel();
                previous?.Dispose();
            }
            catch
            {
            }

            if (urls.Count == 0)
            {
                return;
            }

            var token = cts.Token;
            var urlList = urls.ToList();
            _ = Task.Run(() => LoadInventoryImagesAsync(urlList, generation, token));
        }

        private async Task LoadInventoryImagesAsync(IReadOnlyList<string> urls, int generation, CancellationToken token)
        {
            try
            {
                var queue = new ConcurrentQueue<string>(urls);
                var workerCount = Math.Min(ImageDownloadConcurrency, urls.Count);
                var workers = new List<Task>(workerCount);
                for (var i = 0; i < workerCount; i++)
                {
                    workers.Add(ProcessInventoryImageQueueAsync(queue, generation, token));
                }

                await Task.WhenAll(workers).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                TryAppendLog($"Inventory image load failed: {ex.Message}");
            }
        }

        private async Task ProcessInventoryImageQueueAsync(
            ConcurrentQueue<string> queue,
            int generation,
            CancellationToken token)
        {
            while (queue.TryDequeue(out var url))
            {
                if (token.IsCancellationRequested ||
                    generation != Volatile.Read(ref _inventoryLoadGeneration) ||
                    Volatile.Read(ref _disposed) != 0)
                {
                    return;
                }

                try
                {
                    await ProcessInventoryImageUrlAsync(url, generation, token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception ex)
                {
                    LogImageFailureOnce(url, ex.Message);
                }
            }
        }

        private async Task ProcessInventoryImageUrlAsync(string url, int generation, CancellationToken token)
        {
            if (token.IsCancellationRequested ||
                generation != Volatile.Read(ref _inventoryLoadGeneration) ||
                Volatile.Read(ref _disposed) != 0)
            {
                return;
            }

            var loaded = false;
            if (IsImageCached(url))
            {
                loaded = true;
            }
            else
            {
                Task<bool>? loadTask = null;
                try
                {
                    loadTask = imageLoadTasks.GetOrAdd(url, u => LoadInventoryImageCoreAsync(u));
                    loaded = await loadTask.ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    LogImageFailureOnce(url, ex.Message);
                    loaded = false;
                }
                finally
                {
                    if (loadTask != null)
                    {
                        ((ICollection<KeyValuePair<string, Task<bool>>>)imageLoadTasks)
                            .Remove(new KeyValuePair<string, Task<bool>>(url, loadTask));
                    }
                }
            }

            if (!loaded ||
                token.IsCancellationRequested ||
                generation != Volatile.Read(ref _inventoryLoadGeneration) ||
                Volatile.Read(ref _disposed) != 0)
            {
                return;
            }

            try
            {
                await ApplyLoadedImageToNodesAsync(url, generation).ConfigureAwait(false);
            }
            catch
            {
            }
        }

        private async Task<bool> LoadInventoryImageCoreAsync(string url)
        {
            if (IsImageCached(url))
            {
                return true;
            }

            if (Volatile.Read(ref _disposed) != 0)
            {
                return false;
            }

            try
            {
                await imageLoadSemaphore.WaitAsync(_lifetimeCts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return false;
            }
            catch (ObjectDisposedException)
            {
                return false;
            }

            try
            {
                if (Volatile.Read(ref _disposed) != 0)
                {
                    return false;
                }

                if (IsImageCached(url))
                {
                    return true;
                }

                var bytes = await ImageHttpClient.GetByteArrayAsync(url).ConfigureAwait(false);
                if (bytes.Length == 0)
                {
                    LogImageFailureOnce(url, "empty response");
                    return false;
                }

                using var stream = new MemoryStream(bytes);
                using var source = new Bitmap(stream);
                using var image = new Bitmap(source, new Size(24, 24));

                var added = await RunOnUiThreadBoolAsync(() =>
                {
                    if (Volatile.Read(ref _disposed) != 0)
                    {
                        return false;
                    }

                    var imageList = inventoryTreeImageList;
                    if (imageList == null)
                    {
                        return false;
                    }

                    lock (imageListLock)
                    {
                        if (!imageList.Images.ContainsKey(url))
                        {
                            imageList.Images.Add(url, new Bitmap(image));
                            _imageLastAccess[url] = ++imageAccessCounter;
                            EvictImagesIfNeededLocked(imageList);
                        }
                        else
                        {
                            MarkImageAccessLocked(url);
                        }
                    }

                    return true;
                }).ConfigureAwait(false);

                if (!added)
                {
                    return false;
                }

                MarkImageAccess(url);
                return IsImageCached(url);
            }
            catch (Exception ex)
            {
                if (Volatile.Read(ref _disposed) == 0)
                {
                    LogImageFailureOnce(url, ex.Message);
                }

                return false;
            }
            finally
            {
                try
                {
                    imageLoadSemaphore.Release();
                }
                catch (ObjectDisposedException)
                {
                }
                catch (SemaphoreFullException)
                {
                }
            }
        }

        private Task<bool> ApplyLoadedImageToNodesAsync(string url, int generation)
        {
            return RunOnUiThreadBoolAsync(() =>
            {
                if (generation != Volatile.Read(ref _inventoryLoadGeneration) || IsDisposedOrDisposing())
                {
                    return false;
                }

                var tree = inventoryTreeView;
                var imageList = inventoryTreeImageList;
                if (tree == null || imageList == null || tree.IsDisposed || tree.Disposing)
                {
                    return false;
                }

                lock (imageListLock)
                {
                    if (!imageList.Images.ContainsKey(url))
                    {
                        return false;
                    }

                    MarkImageAccessLocked(url);
                }

                if (_nodesByImageUrl.TryGetValue(url, out var nodes) && nodes.Count > 0)
                {
                    tree.BeginUpdate();
                    try
                    {
                        foreach (var node in nodes)
                        {
                            if (ReferenceEquals(node.TreeView, tree))
                            {
                                ApplyImageKey(node, url);
                            }
                        }
                    }
                    finally
                    {
                        tree.EndUpdate();
                    }
                }

                return true;
            });
        }

        private bool IsImageCached(string url)
        {
            var imageList = inventoryTreeImageList;
            if (imageList == null)
            {
                return false;
            }

            lock (imageListLock)
            {
                return imageList.Images.ContainsKey(url);
            }
        }

        private void MarkImageAccess(string url)
        {
            lock (imageListLock)
            {
                MarkImageAccessLocked(url);
            }
        }

        private void MarkImageAccessLocked(string url)
        {
            _imageLastAccess[url] = ++imageAccessCounter;
        }

        private void EvictImagesIfNeededLocked(ImageList imageList)
        {
            if (imageList.Images.Count <= MaxImageCacheEntries)
            {
                return;
            }

            var candidates = new List<string>();
            foreach (var rawKey in imageList.Images.Keys)
            {
                var key = rawKey as string;
                if (string.IsNullOrEmpty(key))
                {
                    continue;
                }

                if (string.Equals(key, NoInventoryIconKey, StringComparison.Ordinal) ||
                    referencedImageKeys.Contains(key))
                {
                    continue;
                }

                candidates.Add(key);
            }

            candidates.Sort((left, right) =>
            {
                var leftAccess = _imageLastAccess.TryGetValue(left, out var leftValue) ? leftValue : 0;
                var rightAccess = _imageLastAccess.TryGetValue(right, out var rightValue) ? rightValue : 0;
                return leftAccess.CompareTo(rightAccess);
            });

            foreach (var key in candidates)
            {
                if (imageList.Images.Count <= MaxImageCacheEntries)
                {
                    break;
                }

                imageList.Images.RemoveByKey(key);
                _imageLastAccess.Remove(key);
            }
        }

        private void LogImageFailureOnce(string url, string reason)
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                return;
            }

            if (loggedImageFailures.TryAdd(url, 0))
            {
                TryAppendLog($"Inventory image failed ({url}): {reason}");
            }
        }

        private string? GetInventoryImageKey(string? url)
        {
            if (string.IsNullOrWhiteSpace(url))
            {
                return null;
            }

            var imageList = inventoryTreeImageList;
            if (imageList == null)
            {
                return null;
            }

            lock (imageListLock)
            {
                if (!imageList.Images.ContainsKey(url))
                {
                    return null;
                }

                MarkImageAccessLocked(url);
                return url;
            }
        }

        private void ShowInventoryMessageOnUi(string message)
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                return;
            }

            var tree = inventoryTreeView;
            if (tree == null || tree.IsDisposed || tree.Disposing || tree.InvokeRequired)
            {
                return;
            }

            try
            {
                tree.BeginUpdate();
                try
                {
                    tree.Nodes.Clear();
                    var node = new TreeNode(message);
                    ApplyImageKey(node, null);
                    tree.Nodes.Add(node);
                }
                finally
                {
                    tree.EndUpdate();
                }
            }
            catch
            {
                // The control may already be disposed.
            }
        }

        private void InventorySearchBox_TextChanged(object? sender, EventArgs e)
        {
            try
            {
                if (!_initialized || IsDisposedOrDisposing())
                {
                    return;
                }

                var timer = searchDebounceTimer;
                if (timer == null)
                {
                    ApplyInventoryFilterOnUi();
                    return;
                }

                timer.Stop();
                timer.Start();
            }
            catch (Exception ex)
            {
                TryAppendLog(ex.Message);
            }
        }

        private void SearchDebounceTimer_Tick(object? sender, EventArgs e)
        {
            try
            {
                searchDebounceTimer?.Stop();
                ApplyInventoryFilterOnUi();
            }
            catch (Exception ex)
            {
                TryAppendLog(ex.Message);
            }
        }

        private void InventoryFilterCombo_SelectedIndexChanged(object? sender, EventArgs e)
        {
            try
            {
                if (!_initialized || IsDisposedOrDisposing() || _suppressFilterEvents)
                {
                    return;
                }

                ApplyInventoryFilterOnUi();
            }
            catch (Exception ex)
            {
                TryAppendLog(ex.Message);
            }
        }

        private void ExpandAllButton_Click(object? sender, EventArgs e)
        {
            try
            {
                var tree = inventoryTreeView;
                if (tree != null && !tree.IsDisposed && !tree.Disposing)
                {
                    tree.ExpandAll();
                }
            }
            catch (Exception ex)
            {
                TryAppendLog(ex.Message);
            }
        }

        private void CollapseAllButton_Click(object? sender, EventArgs e)
        {
            try
            {
                var tree = inventoryTreeView;
                if (tree != null && !tree.IsDisposed && !tree.Disposing)
                {
                    tree.CollapseAll();
                }
            }
            catch (Exception ex)
            {
                TryAppendLog(ex.Message);
            }
        }

        private void TryAppendLog(string message)
        {
            try
            {
                EnqueueLogLine(message);
            }
            catch
            {
                // Logging must never break inventory refresh.
            }
        }

        private async void ReloadButton_Click(object sender, EventArgs e)
        {
            try
            {
                TryAppendLog("Reload requested");
                await twitchUser.ReloadAsync();
            }
            catch (Exception ex)
            {
                TryAppendLog($"Reload failed: {ex.Message}");
            }
        }
    }
}
