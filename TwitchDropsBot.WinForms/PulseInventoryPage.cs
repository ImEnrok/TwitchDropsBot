using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using TwitchDropsBot.Core.Platform.Twitch.Models;

namespace TwitchDropsBot.WinForms
{
    internal sealed class PulseInventoryPage : PulseControlBase
    {
        private sealed class TreeRow
        {
            public string Key = string.Empty;
            public string? ParentKey;
            public int Depth;
            public bool Expandable;
            public bool Collapsed;
            public bool IsReward;
            public InventoryViewItem? Item;
            public string SectionKey = string.Empty;
            public string Title = string.Empty;
            public string? Subtitle;
            public string? GameName;
            public string? CampaignName;
            public string? ImageUrl;
            public int Count;
            public RectangleF Rect;
            public float Height;
        }

        private readonly TextBox _searchBox;
        private readonly List<(string Login, Inventory? Inventory, InventoryRefreshResult? Result)> _accountRefs = new();
        private List<PulseInventoryAccountVm> _accounts = new();
        private readonly Dictionary<string, IReadOnlyList<InventoryViewItem>> _itemsByLogin = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _collapsed = new(StringComparer.Ordinal);
        private readonly List<TreeRow> _rows = new();
        private string _selectedLogin = string.Empty;
        private string _selectedItemId = string.Empty;
        private string _filter = "all";
        private string _search = string.Empty;
        private int _treeScroll;
        private int _maxScroll;
        private bool _refreshing;
        private string _hoverKey = string.Empty;
        private RectangleF _refreshRect;
        private RectangleF _expandAllRect;
        private RectangleF _collapseAllRect;
        private RectangleF _treeRect;
        private RectangleF _detailRect;
        private RectangleF _searchRect;
        private List<(string Key, string Label, RectangleF Rect)> _filterRects = new();
        private List<(string Login, RectangleF Rect)> _accountChips = new();
        private RectangleF _treeViewport;
        private DateTime _lastUpdatedLocal = DateTime.Now;

        public event Action? RefreshRequested;

        public PulseInventoryPage()
        {
            Dock = DockStyle.Fill;
            BackColor = PulseTheme.P.Window;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Font = PulseTheme.Body;
            _searchBox = new TextBox
            {
                BorderStyle = BorderStyle.None,
                AutoSize = false,
                Height = 22,
                PlaceholderText = PulseText.T("inv.search"),
                Font = PulseTheme.Text(9.4f),
                ForeColor = PulseTheme.P.Text,
                BackColor = PulseTheme.P.InputBg
            };
            _searchBox.TextChanged += (_, _) =>
            {
                _search = _searchBox.Text ?? string.Empty;
                _treeScroll = 0;
                RebuildRows();
            };
            _searchBox.KeyDown += (_, e) =>
            {
                if (e.KeyCode == Keys.Escape)
                {
                    if (_searchBox.TextLength > 0) _searchBox.Clear();
                    else e.Handled = true;
                }
            };
            Controls.Add(_searchBox);
            ApplyTheme();
        }

        public string SelectedAccountLogin => _selectedLogin;

        public void ApplyTheme()
        {
            _searchBox.BackColor = PulseTheme.P.InputBg;
            _searchBox.ForeColor = PulseTheme.P.Text;
            _searchBox.PlaceholderText = PulseText.T("inv.search");
            _searchBox.Font = PulseTheme.Text(9.4f);
            RebuildRows();
        }

        public void FocusSearch()
        {
            Focus();
            _searchBox.Focus();
            _searchBox.SelectAll();
        }

        public void SetData(IReadOnlyList<PulseInventoryAccountVm> accounts, DateTime lastUpdatedLocal, bool force = false)
        {
            var list = accounts?.ToList() ?? new List<PulseInventoryAccountVm>();
            bool changed = force || list.Count != _accounts.Count;
            if (!changed)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    if (!string.Equals(list[i].Login, _accounts[i].Login, StringComparison.OrdinalIgnoreCase))
                    {
                        changed = true;
                        break;
                    }
                    if (!ReferenceEquals(list[i].Inventory, _accounts[i].Inventory) || !ReferenceEquals(list[i].RefreshResult, _accounts[i].RefreshResult))
                    {
                        changed = true;
                        break;
                    }
                }
            }
            _lastUpdatedLocal = lastUpdatedLocal;
            _accounts = list;
            if (string.IsNullOrEmpty(_selectedLogin) || _accounts.All(a => !string.Equals(a.Login, _selectedLogin, StringComparison.OrdinalIgnoreCase)))
                _selectedLogin = _accounts.FirstOrDefault()?.Login ?? string.Empty;
            if (changed || force)
                RebuildItems();
            RebuildRows();
        }

        public void SetRefreshing(bool busy)
        {
            _refreshing = busy;
            Invalidate();
        }

        private void RebuildItems()
        {
            _itemsByLogin.Clear();
            foreach (var account in _accounts)
            {
                IReadOnlyList<InventoryViewItem> items;
                try
                {
                    items = account.Inventory == null
                        ? Array.Empty<InventoryViewItem>()
                        : InventoryViewBuilder.Build(account.Inventory);
                }
                catch
                {
                    items = Array.Empty<InventoryViewItem>();
                }
                _itemsByLogin[account.Login] = items;
            }
            _accountRefs.Clear();
            _accountRefs.AddRange(_accounts.Select(a => (a.Login, a.Inventory, a.RefreshResult)));
        }

        private void RebuildRows()
        {
            _rows.Clear();
            if (string.IsNullOrEmpty(_selectedLogin) || !_itemsByLogin.TryGetValue(_selectedLogin, out var allItems))
            {
                Invalidate();
                return;
            }

            var items = allItems.Where(MatchesFilter).ToList();
            if (!string.IsNullOrWhiteSpace(_search))
            {
                var q = _search.Trim();
                items = items.Where(i =>
                    (i.Name?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false) ||
                    (i.GameName?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false) ||
                    (i.CampaignName?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false)).ToList();
            }
            bool forceExpanded = !string.IsNullOrWhiteSpace(_search);

            var groups = new (string Key, string TitleKey, Func<InventoryViewItem, bool> Match)[]
            {
                ("progress", "inv.section.progress", InventoryViewFilter.IsInProgress),
                ("ready", "inv.section.ready", InventoryViewFilter.IsReadyToClaim),
                ("earned", "inv.section.earned", InventoryViewFilter.IsEarnedOrClaimed),
                ("events", "inv.section.events", i => i.Section == InventoryViewSection.GameEvents)
            };

            foreach (var group in groups)
            {
                var sectionItems = items.Where(group.Match).ToList();
                if (sectionItems.Count == 0)
                    continue;
                var sectionKey = "sec:" + group.Key;
                bool sectionCollapsed = !forceExpanded && _collapsed.Contains(sectionKey);
                AddRow(new TreeRow
                {
                    Key = sectionKey,
                    Depth = 0,
                    Expandable = true,
                    Collapsed = sectionCollapsed,
                    SectionKey = group.Key,
                    Title = PulseText.T(group.TitleKey),
                    Count = sectionItems.Count,
                    Height = 40f
                });
                if (sectionCollapsed)
                    continue;

                foreach (var game in sectionItems.GroupBy(i => string.IsNullOrWhiteSpace(i.GameName) ? "—" : i.GameName).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
                {
                    var gameKey = sectionKey + ":game:" + game.Key;
                    bool gameCollapsed = !forceExpanded && _collapsed.Contains(gameKey);
                    var gameItems = game.ToList();
                    AddRow(new TreeRow
                    {
                        Key = gameKey,
                        ParentKey = sectionKey,
                        Depth = 1,
                        Expandable = true,
                        Collapsed = gameCollapsed,
                        SectionKey = group.Key,
                        GameName = game.Key,
                        ImageUrl = gameItems.Select(i => i.GameImageUrl).FirstOrDefault(u => !string.IsNullOrWhiteSpace(u)),
                        Title = game.Key,
                        Count = gameItems.Count,
                        Height = 40f
                    });
                    if (gameCollapsed)
                        continue;

                    foreach (var campaign in gameItems.GroupBy(i => string.IsNullOrWhiteSpace(i.CampaignName) ? "—" : i.CampaignName).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
                    {
                        var campaignKey = gameKey + ":camp:" + campaign.Key;
                        bool campaignCollapsed = !forceExpanded && _collapsed.Contains(campaignKey);
                        var campaignItems = campaign.ToList();
                        AddRow(new TreeRow
                        {
                            Key = campaignKey,
                            ParentKey = gameKey,
                            Depth = 2,
                            Expandable = true,
                            Collapsed = campaignCollapsed,
                            SectionKey = group.Key,
                            GameName = game.Key,
                            CampaignName = campaign.Key,
                            Title = campaign.Key,
                            Count = campaignItems.Count,
                            Height = 36f
                        });
                        if (campaignCollapsed)
                            continue;

                        foreach (var item in campaignItems)
                        {
                            AddRow(new TreeRow
                            {
                                Key = "item:" + item.Id + ":" + group.Key,
                                ParentKey = campaignKey,
                                Depth = 3,
                                IsReward = true,
                                Item = item,
                                SectionKey = group.Key,
                                Title = item.Name,
                                ImageUrl = item.ImageUrl ?? item.GameImageUrl,
                                Height = 64f
                            });
                        }
                    }
                }
            }

            if (string.IsNullOrEmpty(_selectedItemId) || _rows.All(r => !r.IsReward || r.Item?.Id != _selectedItemId))
            {
                var firstReward = _rows.FirstOrDefault(r => r.IsReward);
                _selectedItemId = firstReward?.Item?.Id ?? string.Empty;
            }
            Invalidate();
        }

        private void AddRow(TreeRow row)
        {
            _rows.Add(row);
        }

        private bool MatchesFilter(InventoryViewItem item)
        {
            return _filter switch
            {
                "progress" => InventoryViewFilter.IsInProgress(item),
                "ready" => InventoryViewFilter.IsReadyToClaim(item),
                "earned" => InventoryViewFilter.IsEarnedOrClaimed(item),
                _ => true
            };
        }

        private InventoryViewItem? SelectedItem()
        {
            if (string.IsNullOrEmpty(_selectedItemId))
                return null;
            return _rows.FirstOrDefault(r => r.IsReward && r.Item != null && r.Item.Id == _selectedItemId)?.Item;
        }

        private void RebuildLayout(Graphics g)
        {
            var p = P;
            float left = 20f, right = Math.Max(360f, ClientSize.Width - 22f), w = right - left;
            var refreshLabel = PulseText.T(_refreshing ? "inv.refreshing" : "inv.refresh");
            float rw = Math.Max(138f, 16f + 16f + 8f + g.MeasureString(refreshLabel, PulseTheme.SmallBold).Width + 24f);
            _refreshRect = new RectangleF(right - rw, 14f, rw, 38f);
            var collapseLabel = PulseText.T("inv.collapseAll");
            float caw = Math.Max(154f, 16f + 16f + 8f + g.MeasureString(collapseLabel, PulseTheme.SmallBold).Width + 24f);
            _collapseAllRect = new RectangleF(_refreshRect.X - 10f - caw, 14f, caw, 38f);
            var expandLabel = PulseText.T("inv.expandAll");
            float eaw = Math.Max(164f, 16f + 16f + 8f + g.MeasureString(expandLabel, PulseTheme.SmallBold).Width + 24f);
            _expandAllRect = new RectangleF(_collapseAllRect.X - 8f - eaw, 14f, eaw, 38f);

            float toolbarY = 68f;
            _searchRect = new RectangleF(left, toolbarY, 278f, 38f);
            _searchBox.SetBounds((int)_searchRect.X + 34, (int)_searchRect.Y + 8, (int)_searchRect.Width - 42, 24);

            _filterRects = new List<(string, string, RectangleF)>();
            float fx = _searchRect.Right + 10f;
            foreach (var (key, keyText, count) in new[]
            {
                ("all", "inv.filter.all", _itemsByLogin.TryGetValue(_selectedLogin, out var all) ? all.Count : 0),
                ("progress", "inv.filter.progress", _itemsByLogin.TryGetValue(_selectedLogin, out var all2) ? all2.Count(InventoryViewFilter.IsInProgress) : 0),
                ("ready", "inv.filter.ready", _itemsByLogin.TryGetValue(_selectedLogin, out var all4) ? all4.Count(InventoryViewFilter.IsReadyToClaim) : 0),
                ("earned", "inv.filter.earned", _itemsByLogin.TryGetValue(_selectedLogin, out var all3) ? all3.Count(InventoryViewFilter.IsEarnedOrClaimed) : 0)
            })
            {
                var label = PulseText.T(keyText);
                float cw = 24f + g.MeasureString(label, PulseTheme.SmallBold).Width + g.MeasureString(count.ToString(), PulseTheme.SmallBold).Width + 8f;
                _filterRects.Add((key, label, new RectangleF(fx, toolbarY, cw, 34f)));
                fx += cw + 8f;
            }

            _accountChips = new List<(string, RectangleF)>();
            float ax = right;
            for (int i = _accounts.Count - 1; i >= 0; i--)
            {
                var login = _accounts[i].Login;
                float aw = 44f + g.MeasureString(login, PulseTheme.SmallBold).Width + 10f;
                ax -= aw;
                _accountChips.Insert(0, (login, new RectangleF(ax, toolbarY, aw, 34f)));
                ax -= 8f;
            }

            float contentTop = 118f;
            float detailW = w >= 900f ? 350f : 300f;
            float availH = Math.Max(220f, ClientSize.Height - contentTop - 14f);
            _treeRect = new RectangleF(left, contentTop, Math.Max(300f, w - detailW - 12f), availH);
            _detailRect = new RectangleF(_treeRect.Right + 12f, contentTop, detailW, availH);
            _treeViewport = new RectangleF(_treeRect.X + 6, _treeRect.Y + 6, _treeRect.Width - 12, _treeRect.Height - 12);

            float y = _treeRect.Y + 6f;
            foreach (var row in _rows)
            {
                row.Rect = new RectangleF(_treeRect.X + 6f, y, _treeRect.Width - 12f, row.Height - 2f);
                y += row.Height;
            }
            _maxScroll = Math.Max(0, (int)Math.Ceiling(y - (_treeRect.Bottom - 6f)));
            if (_treeScroll > _maxScroll) _treeScroll = _maxScroll;
            if (_treeScroll < 0) _treeScroll = 0;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var p = P;
            var g = e.Graphics;
            PulseDraw.Setup(g);
            using (var bg = new SolidBrush(p.Window))
                g.FillRectangle(bg, ClientRectangle);
            RebuildLayout(g);

            DrawHeader(g);
            DrawToolbar(g);
            DrawTree(g);
            DrawDetail(g);
        }

        private void DrawHeader(Graphics g)
        {
            var p = P;
            float x = 20f, y = 12f;
            PulseDraw.Text(g, PulseText.T("inventory.title"), PulseTheme.H1, p.Text, new RectangleF(x, y, 360, 32), StringAlignment.Near);
            var updated = _lastUpdatedLocal.ToString("HH:mm");
            PulseDraw.Text(g, PulseText.T("inv.sub", updated), PulseTheme.Text(9.2f), p.Text2, new RectangleF(x, y + 28, 720, 22), StringAlignment.Near);

            DrawHeaderButton(g, _expandAllRect, PulseIcon.Chevron, PulseText.T("inv.expandAll"), "expandAll");
            DrawHeaderButton(g, _collapseAllRect, PulseIcon.ChevronRight, PulseText.T("inv.collapseAll"), "collapseAll");
            bool hover = _hoverKey == "refresh";
            PulseDraw.FillStrokeRound(g, _refreshRect, 11f, hover && !_refreshing ? p.CardHover : (p.IsDark ? PulseTheme.Soft(Color.White, 8) : p.Panel), hover && !_refreshing ? p.BorderStrong : p.Border);
            var fg = _refreshing ? p.Muted : (hover ? p.Text : p.Text2);
            PulseIcons.Draw(g, PulseIcon.Refresh, new RectangleF(_refreshRect.X + 15, _refreshRect.Y + 10, 16, 16), fg, 1.8f);
            PulseDraw.Text(g, PulseText.T(_refreshing ? "inv.refreshing" : "inv.refresh"), PulseTheme.SmallBold, fg, new RectangleF(_refreshRect.X + 39, _refreshRect.Y, _refreshRect.Width - 48, _refreshRect.Height), StringAlignment.Near);
        }

        private void DrawHeaderButton(Graphics g, RectangleF rect, PulseIcon icon, string label, string key)
        {
            var p = P;
            bool hover = _hoverKey == key;
            PulseDraw.FillStrokeRound(g, rect, 11f, hover ? p.CardHover : (p.IsDark ? PulseTheme.Soft(Color.White, 8) : p.Panel), hover ? p.BorderStrong : p.Border);
            var fg = hover ? p.Text : p.Text2;
            PulseIcons.Draw(g, icon, new RectangleF(rect.X + 14, rect.Y + 11, 16, 16), fg, 1.8f);
            PulseDraw.Text(g, label, PulseTheme.SmallBold, fg, new RectangleF(rect.X + 38, rect.Y, rect.Width - 46, rect.Height), StringAlignment.Near);
        }

        private void DrawToolbar(Graphics g)
        {
            var p = P;
            // search field background
            PulseDraw.FillStrokeRound(g, _searchRect, 11f, p.InputBg, p.Border);
            PulseIcons.Draw(g, PulseIcon.Search, new RectangleF(_searchRect.X + 12, _searchRect.Y + 11, 16, 16), p.Muted, 1.8f);

            foreach (var (key, label, rect) in _filterRects)
            {
                bool active = _filter == key;
                bool hover = _hoverKey == "invfilter:" + key;
                var bg = active ? PulseTheme.Soft(p.Brand, p.IsDark ? 34 : 22) : (hover ? PulseTheme.Soft(p.Text, p.IsDark ? 14 : 10) : Color.Transparent);
                var border = active ? PulseTheme.Soft(p.Brand, p.IsDark ? 76 : 56) : (hover ? p.BorderStrong : p.Border);
                var fg = active ? p.BrandText : (hover ? p.Text : p.Text2);
                PulseDraw.FillStrokeRound(g, rect, 10f, bg, border);
                PulseDraw.Text(g, label, PulseTheme.SmallBold, fg, new RectangleF(rect.X + 12, rect.Y, rect.Width - 24, rect.Height), StringAlignment.Near);
            }

            foreach (var (login, rect) in _accountChips)
            {
                bool active = string.Equals(login, _selectedLogin, StringComparison.OrdinalIgnoreCase);
                bool hover = _hoverKey == "invacc:" + login;
                var bg = active ? PulseTheme.Soft(p.Brand, p.IsDark ? 34 : 22) : (hover ? PulseTheme.Soft(p.Text, p.IsDark ? 14 : 10) : p.Panel);
                var border = active ? PulseTheme.Soft(p.Brand, p.IsDark ? 76 : 56) : (hover ? p.BorderStrong : p.Border);
                var fg = active ? p.BrandText : p.Text2;
                PulseDraw.FillStrokeRound(g, rect, 10f, bg, border);
                var account = _accounts.FirstOrDefault(a => string.Equals(a.Login, login, StringComparison.OrdinalIgnoreCase));
                PulseDraw.ImageTile(g, new RectangleF(rect.X + 7, rect.Y + 7, 20, 20), account?.AvatarUrl, this, Initials(login),
                    Color.FromArgb(0x8B, 0x6C, 0xF0), Color.FromArgb(0x4D, 0x2E, 0x9B), Color.White, 6f);
                PulseDraw.Text(g, login, PulseTheme.SmallBold, fg, new RectangleF(rect.X + 30, rect.Y, rect.Width - 34, rect.Height), StringAlignment.Near);
            }
        }

        private void DrawTree(Graphics g)
        {
            var p = P;
            PulseDraw.FillStrokeRound(g, _treeRect, 16f, p.Card, p.Border);

            if (_rows.Count == 0)
            {
                var hasInv = _selectedLogin.Length > 0 && _itemsByLogin.TryGetValue(_selectedLogin, out var all) && all.Count > 0;
                var msg = hasInv ? PulseText.T("inv.empty") : PulseText.T("inv.empty");
                PulseDraw.Text(g, msg, PulseTheme.Text(9.2f), p.Muted, new RectangleF(_treeRect.X + 24, _treeRect.Y + 30, _treeRect.Width - 48, 60), StringAlignment.Center, wrap: true);
                return;
            }

            var clipState = g.Save();
            g.SetClip(_treeViewport, CombineMode.Intersect);
            foreach (var row in _rows)
            {
                row.Rect.Y -= _treeScroll;
                if (row.Rect.Bottom < _treeViewport.Top || row.Rect.Top > _treeViewport.Bottom)
                {
                    row.Rect.Y += _treeScroll;
                    continue;
                }
                bool selected = row.IsReward && row.Item != null && row.Item.Id == _selectedItemId;
                bool hover = row.IsReward && _hoverKey == "row:" + row.Key;
                if (selected)
                    PulseDraw.FillStrokeRound(g, RectangleF.Inflate(row.Rect, -2, 0), 9f, PulseTheme.Soft(p.Brand, p.IsDark ? 34 : 20), PulseTheme.Soft(p.Brand, p.IsDark ? 78 : 58));
                else if (hover)
                    PulseDraw.FillRound(g, RectangleF.Inflate(row.Rect, -2, 0), 9f, PulseTheme.Soft(p.Text, p.IsDark ? 12 : 8));

                float x = row.Rect.X + 10f + row.Depth * 17f;
                float midY = row.Rect.Y + row.Rect.Height / 2f;
                if (row.Expandable)
                {
                    var chevRect = new RectangleF(x, midY - 7, 14, 14);
                    if (row.Collapsed)
                        PulseIcons.Draw(g, PulseIcon.ChevronRight, chevRect, p.Muted, 1.7f);
                    else
                        PulseIcons.Draw(g, PulseIcon.Chevron, chevRect, p.Muted, 1.7f);
                    x += 20f;
                }
                else if (row.IsReward)
                {
                    x += 1f;
                }

                if (row.Depth == 0)
                {
                    PulseDraw.Text(g, row.Title, PulseTheme.Display(9.8f, FontStyle.Bold), p.Text, new RectangleF(x, row.Rect.Y, row.Rect.Width - (x - row.Rect.X) - 48, row.Rect.Height), StringAlignment.Near);
                    PulseDraw.Text(g, row.Count.ToString(), PulseTheme.Text(8.3f, FontStyle.Bold), p.Text2, new RectangleF(row.Rect.Right - 48, row.Rect.Y, 34, row.Rect.Height), StringAlignment.Far);
                }
                else if (row.Depth == 1)
                {
                    var badge = new RectangleF(x, midY - 13, 26, 26);
                    PulseDraw.ImageTile(g, badge, row.ImageUrl, this, Initials(row.GameName ?? row.Title), Color.FromArgb(0x9A, 0x5E, 0xE8), Color.FromArgb(0x3D, 0x29, 0x77), Color.White, 7f);
                    PulseDraw.Text(g, row.Title, PulseTheme.SmallBold, p.Text, new RectangleF(badge.Right + 9, row.Rect.Y, row.Rect.Width - (badge.Right - row.Rect.X) - 54, row.Rect.Height), StringAlignment.Near);
                    PulseDraw.Text(g, row.Count.ToString(), PulseTheme.Text(8.2f, FontStyle.Bold), p.Muted, new RectangleF(row.Rect.Right - 46, row.Rect.Y, 34, row.Rect.Height), StringAlignment.Far);
                }
                else if (row.Depth == 2)
                {
                    PulseDraw.Text(g, row.Title, PulseTheme.Small, p.Text2, new RectangleF(x, row.Rect.Y, row.Rect.Width - (x - row.Rect.X) - 48, row.Rect.Height), StringAlignment.Near);
                    PulseDraw.Text(g, row.Count.ToString(), PulseTheme.Text(8.2f), p.Muted, new RectangleF(row.Rect.Right - 46, row.Rect.Y, 34, row.Rect.Height), StringAlignment.Far);
                }
                else if (row.Item is { } item)
                {
                    var tile = new RectangleF(x + 1, midY - 17, 34, 34);
                    bool earned = item.Section == InventoryViewSection.Earned || item.IsClaimed;
                    if (earned)
                        PulseDraw.ImageTile(g, tile, item.ImageUrl ?? item.GameImageUrl, this, Initials(item.Name), Color.FromArgb(0xC4, 0xB5, 0xFD), Color.FromArgb(0x7C, 0x5C, 0xFC), Color.FromArgb(0x17, 0x0B, 0x36), 9f);
                    else if (item.Section == InventoryViewSection.GameEvents)
                        PulseDraw.ImageTile(g, tile, item.ImageUrl ?? item.GameImageUrl, this, Initials(item.Name), Color.FromArgb(0x8C, 0xC8, 0xFF), Color.FromArgb(0x20, 0x69, 0xC4), Color.White, 9f);
                    else
                        PulseDraw.ImageTile(g, tile, item.ImageUrl ?? item.GameImageUrl, this, Initials(item.Name), Color.FromArgb(0xFF, 0xD2, 0x7A), Color.FromArgb(0xE6, 0x9A, 0x2E), Color.FromArgb(0x1A, 0x12, 0x06), 9f);
                    float tx = tile.Right + 10f;
                    var chip = StatusOf(item);
                    float chipW = g.MeasureString(chip.Label, PulseTheme.SmallBold).Width + 22f;
                    var chipRect = new RectangleF(row.Rect.Right - 10f - chipW, midY - 12, chipW, 24);
                    float textRight = chipRect.X - 8f;
                    PulseDraw.Text(g, item.Name, PulseTheme.SmallBold, p.Text, new RectangleF(tx, row.Rect.Y + 8, Math.Max(40, textRight - tx), 20), StringAlignment.Near);
                    var sub = RewardSubtitle(item);
                    PulseDraw.Text(g, sub, PulseTheme.Text(8.4f), p.Muted, new RectangleF(tx, row.Rect.Y + 30, Math.Max(40, textRight - tx), 18), StringAlignment.Near);
                    PulseDraw.Chip(g, chipRect, chip.Label, chip.Fg, chip.Base, false);
                }
                row.Rect.Y += _treeScroll;
            }
            g.Restore(clipState);

            if (_maxScroll > 0)
            {
                float trackX = _treeRect.Right - 9f;
                float trackY = _treeRect.Y + 10f;
                float trackH = _treeRect.Height - 20f;
                PulseDraw.FillRound(g, new RectangleF(trackX, trackY, 4f, trackH), 2f, p.Track);
                float thumbH = Math.Max(30f, trackH * (_treeViewport.Height / Math.Max(_treeViewport.Height, _rows.Sum(r => r.Height))));
                float thumbY = trackY + (trackH - thumbH) * (_maxScroll == 0 ? 0 : _treeScroll / (float)_maxScroll);
                PulseDraw.FillRound(g, new RectangleF(trackX, thumbY, 4f, thumbH), 2f, p.BorderStrong);
            }
        }

        private void DrawDetail(Graphics g)
        {
            var p = P;
            var rect = _detailRect;
            PulseDraw.FillStrokeRound(g, rect, 16f, p.Card, p.Border);
            var item = SelectedItem();
            if (item == null)
            {
                PulseDraw.Text(g, PulseText.T("inv.detail.empty"), PulseTheme.Text(9.2f), p.Muted, new RectangleF(rect.X + 18, rect.Y + 24, rect.Width - 36, 70), StringAlignment.Center, wrap: true);
                return;
            }

            var x = rect.X + 16f;
            var y = rect.Y + 16f;
            bool earned = item.Section == InventoryViewSection.Earned || item.IsClaimed;
            var thumb = new RectangleF(x, y, 60, 60);
            if (earned)
                PulseDraw.ImageTile(g, thumb, item.ImageUrl ?? item.GameImageUrl, this, Initials(item.Name), Color.FromArgb(0xC4, 0xB5, 0xFD), Color.FromArgb(0x7C, 0x5C, 0xFC), Color.FromArgb(0x17, 0x0B, 0x36), 13f);
            else
                PulseDraw.ImageTile(g, thumb, item.ImageUrl ?? item.GameImageUrl, this, Initials(item.Name), Color.FromArgb(0xFF, 0xD2, 0x7A), Color.FromArgb(0xE6, 0x9A, 0x2E), Color.FromArgb(0x1A, 0x12, 0x06), 13f);

            float tx = thumb.Right + 12f;
            float titleW = Math.Max(60, rect.Right - tx - 14);
            PulseDraw.Text(g, item.Name, PulseTheme.Display(10.5f, FontStyle.Bold), p.Text, new RectangleF(tx, y - 3, titleW, 42), StringAlignment.Near, wrap: true);
            PulseDraw.Text(g, (string.IsNullOrWhiteSpace(item.GameName) ? "—" : item.GameName) + " · " + (string.IsNullOrWhiteSpace(item.CampaignName) ? "—" : item.CampaignName),
                PulseTheme.Text(8.4f), p.Text2, new RectangleF(tx, y + 44, titleW, 18), StringAlignment.Near);

            var chip = StatusOf(item);
            var chipRect = new RectangleF(x, y + 72, g.MeasureString(chip.Label, PulseTheme.SmallBold).Width + 28f, 26f);
            PulseDraw.Chip(g, chipRect, chip.Label, chip.Fg, chip.Base, false);

            float cy = y + 110f;
            if (item.RequiredMinutes > 0 && item.Section == InventoryViewSection.InProgress)
            {
                var box = new RectangleF(x, cy, rect.Width - 32, 100f);
                PulseDraw.FillStrokeRound(g, box, 13f, p.InputBg, p.Border);
                double frac = Math.Clamp(item.CurrentMinutes / (double)item.RequiredMinutes, 0, 1);
                int pct = (int)Math.Round(frac * 100);
                int remain = Math.Max(0, item.RequiredMinutes - item.CurrentMinutes);
                var num = $"{item.CurrentMinutes} / {item.RequiredMinutes}";
                PulseDraw.Text(g, num, PulseTheme.Number, p.Text, new RectangleF(box.X + 14, box.Y + 9, box.Width - 70, 30), StringAlignment.Near);
                PulseDraw.Text(g, PulseText.T("unit.min"), PulseTheme.SmallBold, p.Text2, new RectangleF(box.Right - 58, box.Y + 16, 44, 20), StringAlignment.Far);
                var eta = remain <= 0 ? PulseText.T("card.percent", pct) : PulseText.T("card.percent.remaining", pct, remain);
                PulseDraw.Text(g, eta, PulseTheme.SmallBold, p.AmberText, new RectangleF(box.X + 14, box.Y + 44, box.Width - 28, 20), StringAlignment.Near);
                PulseDraw.Bar(g, new RectangleF(box.X + 14, box.Y + 78, box.Width - 28, 8), frac, p.Amber);
                cy += 112f;
            }
            else if (InventoryViewFilter.IsReadyToClaim(item))
            {
                var box = new RectangleF(x, cy, rect.Width - 32, 58f);
                PulseDraw.FillStrokeRound(g, box, 13f, p.InputBg, p.Border);
                PulseDraw.Text(g, PulseText.T("inv.chip.ready"), PulseTheme.Display(10.5f, FontStyle.Bold), p.Success, new RectangleF(box.X + 14, box.Y + 14, box.Width - 28, 26), StringAlignment.Near);
                cy += 70f;
            }
            else if (item.IsClaimed || item.Section == InventoryViewSection.Earned)
            {
                var box = new RectangleF(x, cy, rect.Width - 32, 74f);
                PulseDraw.FillStrokeRound(g, box, 13f, p.InputBg, p.Border);
                var statusLine = PulseText.T("inv.chip.claimed");
                if (item.LastAwardedAt.HasValue)
                    statusLine = PulseText.T("inv.received", item.LastAwardedAt.Value.ToLocalTime().ToString("HH:mm"));
                PulseDraw.Text(g, statusLine, PulseTheme.Display(10.5f, FontStyle.Bold), p.Success, new RectangleF(box.X + 14, box.Y + 10, box.Width - 28, 24), StringAlignment.Near);
                PulseDraw.Text(g, item.StatusText, PulseTheme.Text(8.4f), p.Text2, new RectangleF(box.X + 14, box.Y + 38, box.Width - 28, 20), StringAlignment.Near);
                cy += 86f;
            }

            var details = new (string Label, string Value)[]
            {
                (PulseText.T("inv.detail.account"), _selectedLogin),
                (PulseText.T("inv.detail.channel"), _accounts.FirstOrDefault(a => string.Equals(a.Login, _selectedLogin, StringComparison.OrdinalIgnoreCase))?.Channel ?? PulseText.T("card.no.channel")),
                (PulseText.T("inv.detail.updated"), _lastUpdatedLocal.ToString("HH:mm"))
            };
            float ly = cy + 4f;
            foreach (var (label, value) in details)
            {
                PulseDraw.Text(g, label, PulseTheme.Text(8.8f), p.Muted, new RectangleF(x, ly, 130, 26), StringAlignment.Near);
                PulseDraw.Text(g, string.IsNullOrWhiteSpace(value) ? "—" : value, PulseTheme.Text(8.8f, FontStyle.Bold), p.Text2, new RectangleF(x + 110, ly, rect.Width - 32 - 110, 26), StringAlignment.Far);
                ly += 29f;
            }

            var noteY = Math.Max(ly + 6f, rect.Bottom - 104f);
            if (noteY + 66 <= rect.Bottom)
            {
                var note = new RectangleF(x, noteY, rect.Width - 32, Math.Min(90f, rect.Bottom - noteY - 14f));
                PulseDraw.FillStrokeRound(g, note, 12f, p.IsDark ? PulseTheme.Soft(Color.White, 8) : PulseTheme.Soft(p.Brand, 10), p.Border);
                PulseIcons.Draw(g, PulseIcon.Info, new RectangleF(note.X + 11, note.Y + 14, 15, 15), p.BrandText, 1.7f);
                var noteClaimed = item.IsClaimed || (item.Section == InventoryViewSection.Earned && !InventoryViewFilter.IsReadyToClaim(item));
                var text = noteClaimed ? PulseText.T("inv.note.claimed") : PulseText.T("inv.note.autoclaim");
                PulseDraw.Text(g, text, PulseTheme.Text(8.1f), p.Text2, new RectangleF(note.X + 34, note.Y + 10, note.Width - 46, note.Height - 20), StringAlignment.Near, wrap: true);
            }
        }

        private static (string Label, Color Fg, Color Base) StatusOf(InventoryViewItem item)
        {
            var p = P;
            if (item.IsClaimed)
                return (PulseText.T("inv.chip.claimed"), p.Success, p.Success);
            if (InventoryViewFilter.IsReadyToClaim(item))
                return (PulseText.T("inv.chip.ready"), p.Success, p.Success);
            if (item.Section == InventoryViewSection.Earned)
                return (PulseText.T("inv.chip.claimed"), p.Success, p.Success);
            if (item.Section == InventoryViewSection.GameEvents)
                return (item.StatusText, p.BlueText, p.Blue);
            if (item.IsCampaignLevel)
                return (PulseText.T("inv.chip.progress"), p.AmberText, p.Amber);
            return (PulseText.T("inv.chip.progress"), p.AmberText, p.Amber);
        }

        private static string RewardSubtitle(InventoryViewItem item)
        {
            if (item.RequiredMinutes > 0)
            {
                int pct = (int)Math.Round(Math.Clamp(item.CurrentMinutes / (double)item.RequiredMinutes, 0, 1) * 100);
                return PulseText.T("inv.reward.progress", item.CurrentMinutes, item.RequiredMinutes, PulseText.T("unit.min"), pct);
            }
            if (item.LastAwardedAt.HasValue)
                return PulseText.T("inv.received", item.LastAwardedAt.Value.ToLocalTime().ToString("HH:mm"));
            if (item.IsClaimed)
                return PulseText.T("inv.chip.claimed");
            return string.IsNullOrWhiteSpace(item.StatusText) ? PulseText.T("inv.chip.progress") : item.StatusText;
        }

        private static string Initials(string? text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return "?";
            var clean = text.Trim();
            var parts = clean.Split(new[] { ' ', '_', '-', '·', ':' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2)
                return char.ToUpperInvariant(parts[0][0]).ToString() + char.ToUpperInvariant(parts[1][0]);
            if (clean.Length >= 2)
                return char.ToUpperInvariant(clean[0]).ToString() + char.ToUpperInvariant(clean[1]);
            return char.ToUpperInvariant(clean[0]).ToString();
        }

        private string? HitTest(Point pt)
        {
            if (_refreshRect.Contains(pt)) return "refresh";
            if (_expandAllRect.Contains(pt)) return "expandAll";
            if (_collapseAllRect.Contains(pt)) return "collapseAll";
            if (_searchRect.Contains(pt)) return "search";
            foreach (var (key, _, rect) in _filterRects)
                if (rect.Contains(pt)) return "invfilter:" + key;
            foreach (var (login, rect) in _accountChips)
                if (rect.Contains(pt)) return "invacc:" + login;
            if (_treeRect.Contains(pt) && _rows.Count > 0)
            {
                foreach (var row in _rows)
                {
                    var r = row.Rect;
                    r.Y -= _treeScroll;
                    if (!r.Contains(pt)) continue;
                    if (row.IsReward && row.Item != null) return "row:" + row.Key;
                    if (row.Expandable) return "toggle:" + row.Key;
                }
            }
            return null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            var hit = HitTest(e.Location);
            if (!string.Equals(hit, _hoverKey, StringComparison.Ordinal))
            {
                _hoverKey = hit ?? string.Empty;
                Cursor = !string.IsNullOrEmpty(hit) && !hit.StartsWith("search", StringComparison.Ordinal) ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (_hoverKey.Length > 0)
            {
                _hoverKey = string.Empty;
                Cursor = Cursors.Default;
                Invalidate();
            }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                var hit = HitTest(e.Location);
                if (hit == "refresh")
                {
                    if (!_refreshing) RefreshRequested?.Invoke();
                    return;
                }
                if (hit == "expandAll")
                {
                    _collapsed.Clear();
                    _treeScroll = 0;
                    RebuildRows();
                    return;
                }
                if (hit == "collapseAll")
                {
                    _collapsed.Clear();
                    _collapsed.Add("sec:progress");
                    _collapsed.Add("sec:ready");
                    _collapsed.Add("sec:earned");
                    _collapsed.Add("sec:events");
                    _treeScroll = 0;
                    RebuildRows();
                    return;
                }
                if (hit == "search")
                {
                    _searchBox.Focus();
                    return;
                }
                if (hit != null && hit.StartsWith("invfilter:", StringComparison.Ordinal))
                {
                    _filter = hit[10..];
                    _treeScroll = 0;
                    RebuildRows();
                    return;
                }
                if (hit != null && hit.StartsWith("invacc:", StringComparison.Ordinal))
                {
                    _selectedLogin = hit[7..];
                    _selectedItemId = string.Empty;
                    _treeScroll = 0;
                    RebuildRows();
                    return;
                }
                if (hit != null && hit.StartsWith("toggle:", StringComparison.Ordinal))
                {
                    var key = hit[7..];
                    if (!_collapsed.Remove(key)) _collapsed.Add(key);
                    RebuildRows();
                    return;
                }
                if (hit != null && hit.StartsWith("row:", StringComparison.Ordinal))
                {
                    var rowKey = hit[4..];
                    var row = _rows.FirstOrDefault(r => r.Key == rowKey);
                    if (row?.Item != null)
                    {
                        _selectedItemId = row.Item.Id;
                        Invalidate();
                    }
                    return;
                }
            }
            base.OnMouseClick(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (_treeRect.Contains(e.Location) && _maxScroll > 0)
            {
                _treeScroll = Math.Clamp(_treeScroll - e.Delta * 2 / 3, 0, _maxScroll);
                Invalidate();
                return;
            }
            base.OnMouseWheel(e);
        }
    }
}
