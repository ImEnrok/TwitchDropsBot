using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using TwitchDropsBot.Core.Platform.Shared.Bots;
using TwitchDropsBot.Core.Platform.Shared.Services;

namespace TwitchDropsBot.WinForms
{
    internal sealed class PulseInventorySummary
    {
        public int Campaigns { get; init; }
        public int Drops { get; init; }
        public int Rewards { get; init; }
    }

    internal sealed class PulseOverviewPage : ScrollableControl
    {
        private sealed class CardLayout
        {
            public PulseAccountVm Vm = null!;
            public RectangleF Rect;
            public RectangleF JournalButton;
            public RectangleF PauseButton;
        }

        private sealed class Layout
        {
            public float Left, Right, Top;
            public RectangleF CheckButton;
            public List<(string Key, string Label, int Count, RectangleF Rect)> Filters = new();
            public RectangleF BannerRect = RectangleF.Empty;
            public List<CardLayout> Cards = new();
            public RectangleF EventsPanel = RectangleF.Empty;
            public RectangleF InventoryPanel = RectangleF.Empty;
            public RectangleF InventoryOpenButton = RectangleF.Empty;
            public RectangleF FavoritesPanel = RectangleF.Empty;
            public RectangleF EditFavoritesButton = RectangleF.Empty;
            public List<(string Game, RectangleF Rect)> FavoriteChips = new();
            public RectangleF EmptyPanel = RectangleF.Empty;
            public RectangleF EmptyAddButton = RectangleF.Empty;
            public RectangleF EmptySettingsButton = RectangleF.Empty;
            public RectangleF EmptyFilterRect = RectangleF.Empty;
            public float ContentHeight;
            public bool ShowBanner;
            public bool ShowEmptyState;
            public bool ShowFilterEmpty;
        }

        private List<PulseAccountVm> _accounts = new();
        private List<string> _favouriteGames = new();
        private IReadOnlyList<RewardHistoryEntry> _history = Array.Empty<RewardHistoryEntry>();
        private PulseInventorySummary _summary = new();
        private bool _paused;
        private string? _pausedUntilText;
        private DateTime _lastRefreshUtc = DateTime.UtcNow;
        private bool _checking;
        private string _filter = "all";
        private Layout _layout = new();
        private string? _hoverKey;
        private int _hoverCard = -1;

        public event Action? CheckRequested;
        public event Action<string>? JournalRequested;
        public event Action<string>? TogglePauseAccountRequested;
        public event Action? AddAccountRequested;
        public event Action? SettingsRequested;
        public event Action? OpenInventoryRequested;
        public event Action? EditFavoritesRequested;

        public PulseOverviewPage()
        {
            AutoScroll = true;
            Dock = DockStyle.Fill;
            BackColor = PulseTheme.P.Window;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Font = PulseTheme.Body;
        }

        private static PulsePalette P => PulseTheme.P;

        public void SetData(IReadOnlyList<PulseAccountVm> accounts, IReadOnlyList<RewardHistoryEntry> history, PulseInventorySummary summary,
            bool paused, string? pausedUntilText, DateTime lastRefreshUtc, IReadOnlyList<string>? favouriteGames = null)
        {
            _accounts = accounts?.ToList() ?? new List<PulseAccountVm>();
            _favouriteGames = favouriteGames?.Where(g => !string.IsNullOrWhiteSpace(g)).ToList() ?? new List<string>();
            _history = history ?? Array.Empty<RewardHistoryEntry>();
            _summary = summary ?? new PulseInventorySummary();
            _paused = paused;
            _pausedUntilText = pausedUntilText;
            _lastRefreshUtc = lastRefreshUtc;
            RebuildLayout();
        }

        public void SetChecking(bool checking)
        {
            _checking = checking;
            Invalidate();
        }

        public void ApplyTheme()
        {
            RebuildLayout();
        }

        private void RebuildLayout()
        {
            if (IsDisposed || Disposing || Width <= 0 || Height <= 0)
                return;
            try
            {
                using var g = CreateGraphics();
                _layout = BuildLayout(g);
                var min = new Size(0, (int)Math.Ceiling(_layout.ContentHeight));
                if (AutoScrollMinSize != min)
                    AutoScrollMinSize = min;
                Invalidate();
            }
            catch
            {
            }
        }

        private Layout BuildLayout(Graphics g)
        {
            var p = P;
            var l = new Layout { Left = 20f, Right = Math.Max(280f, ClientSize.Width - 22f), Top = 12f };
            float w = l.Right - l.Left;
            float y = l.Top;

            // Page header
            var checkLabel = PulseText.T(_checking ? "live.checking" : "live.check");
            var checkSize = g.MeasureString(checkLabel, PulseTheme.SmallBold);
            float checkW = Math.Max(188f, 16f + 16f + 8f + checkSize.Width + 26f);
            l.CheckButton = new RectangleF(l.Right - checkW, y + 4f, checkW, 38f);
            y += 58f;

            // Filter chips
            int watching = _accounts.Count(a => a.Status == BotStatus.Watching);
            int seeking = _accounts.Count(a => a.Status == BotStatus.Seeking);
            int pausedCount = _accounts.Count(a => a.Status == BotStatus.Paused);
            int errors = _accounts.Count(a => a.Status is BotStatus.Error or BotStatus.AuthRequired);
            var chips = new (string Key, string Label, int Count)[]
            {
                ("all", PulseText.T("filter.all"), _accounts.Count),
                ("watching", PulseText.T("filter.watching"), watching),
                ("seeking", PulseText.T("filter.seeking"), seeking),
                ("paused", PulseText.T("filter.paused"), pausedCount),
                ("error", PulseText.T("filter.error"), errors)
            };
            float cx = l.Left;
            foreach (var chip in chips)
            {
                float width = 14f + g.MeasureString(chip.Label, PulseTheme.SmallBold).Width + 8f + g.MeasureString(chip.Count.ToString(), PulseTheme.SmallBold).Width + 12f;
                l.Filters.Add((chip.Key, chip.Label, chip.Count, new RectangleF(cx, y, width, 34f)));
                cx += width + 7f;
            }
            y += 46f;

            if (_paused)
            {
                l.BannerRect = new RectangleF(l.Left, y, w, 44f);
                l.ShowBanner = true;
                y += 54f;
            }

            if (_accounts.Count == 0)
            {
                l.ShowEmptyState = true;
                l.EmptyPanel = new RectangleF(l.Left, y + 10f, w, 316f);
                l.ContentHeight = l.EmptyPanel.Bottom + 16f;
                return l;
            }

            var visible = FilterAccounts();
            if (visible.Count == 0)
            {
                l.ShowFilterEmpty = true;
                l.EmptyFilterRect = new RectangleF(l.Left, y, w, 100f);
                y += 110f;
            }
            else
            {
                foreach (var vm in visible)
                {
                    var card = new CardLayout { Vm = vm, Rect = new RectangleF(l.Left, y, w, 168f) };
                    var journalLabel = PulseText.T("card.journal");
                    float jw = Math.Max(92f, 15f + 15f + 7f + g.MeasureString(journalLabel, PulseTheme.Text(8.4f, FontStyle.Bold)).Width + 16f);
                    card.JournalButton = new RectangleF(card.Rect.Right - 16f - 32f - 8f - jw, card.Rect.Y + 16f, jw, 32f);
                    card.PauseButton = new RectangleF(card.Rect.Right - 16f - 32f, card.Rect.Y + 16f, 32f, 32f);
                    l.Cards.Add(card);
                    y += 168f + 12f;
                }
                y -= 12f;
            }

            y += 12f;
            bool twoCols = w >= 820f;
            float panelH = 158f;
            if (twoCols)
            {
                float leftW = (float)Math.Floor((w - 10f) * 0.64f);
                l.EventsPanel = new RectangleF(l.Left, y, leftW, panelH);
                l.InventoryPanel = new RectangleF(l.Left + leftW + 10f, y, w - leftW - 10f, panelH);
            }
            else
            {
                l.EventsPanel = new RectangleF(l.Left, y, w, panelH);
                l.InventoryPanel = new RectangleF(l.Left, y + panelH + 10f, w, panelH);
                y += panelH + 10f;
            }
            l.InventoryOpenButton = new RectangleF(l.InventoryPanel.Right - 130f, l.InventoryPanel.Y + 6f, 114f, 34f);

            float panelsBottom = y + panelH;
            float favTop = panelsBottom + 12f;
            l.FavoriteChips = new List<(string Game, RectangleF Rect)>();
            float chipX = l.Left + 16f;
            float chipY = favTop + 50f;
            float maxRight = l.Right - 16f;
            int rows = 0;
            foreach (var game in _favouriteGames)
            {
                float cw = g.MeasureString(game, PulseTheme.SmallBold).Width + 26f;
                if (chipX + cw > maxRight && chipX > l.Left + 16f)
                {
                    chipX = l.Left + 16f;
                    chipY += 34f;
                    rows++;
                }
                l.FavoriteChips.Add((game, new RectangleF(chipX, chipY, cw, 28f)));
                chipX += cw + 7f;
            }
            if (_favouriteGames.Count > 0) rows++;
            float favHeight = 50f + (rows > 0 ? rows * 34f : 26f) + 8f;
            l.FavoritesPanel = new RectangleF(l.Left, favTop, w, favHeight);
            var editLabel = PulseText.T("accounts.fav.change");
            float ew = Math.Max(116f, g.MeasureString(editLabel, PulseTheme.SmallBold).Width + 32f);
            l.EditFavoritesButton = new RectangleF(l.Right - 16f - ew, favTop + 10f, ew, 36f);
            l.ContentHeight = l.FavoritesPanel.Bottom + 18f;
            return l;
        }

        private List<PulseAccountVm> FilterAccounts()
        {
            return _filter switch
            {
                "watching" => _accounts.Where(a => a.Status == BotStatus.Watching).ToList(),
                "seeking" => _accounts.Where(a => a.Status == BotStatus.Seeking).ToList(),
                "paused" => _accounts.Where(a => a.Status == BotStatus.Paused).ToList(),
                "error" => _accounts.Where(a => a.Status is BotStatus.Error or BotStatus.AuthRequired).ToList(),
                _ => _accounts
            };
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            RebuildLayout();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var p = P;
            var g = e.Graphics;
            PulseDraw.Setup(g);
            using (var bg = new SolidBrush(p.Window))
                g.FillRectangle(bg, ClientRectangle);

            if (_layout.ContentHeight <= 0)
                RebuildLayout();

            var state = g.Save();
            g.TranslateTransform(0, AutoScrollPosition.Y);
            g.SetClip(new RectangleF(0, -AutoScrollPosition.Y, ClientSize.Width, ClientSize.Height), CombineMode.Replace);

            DrawHeader(g);
            DrawFilters(g);
            if (_layout.ShowBanner)
                DrawBanner(g);
            if (_layout.ShowEmptyState)
                DrawEmptyState(g);
            else
            {
                if (_layout.ShowFilterEmpty)
                    DrawFilterEmpty(g);
                for (int i = 0; i < _layout.Cards.Count; i++)
                    DrawAccountCard(g, i, _layout.Cards[i]);
                if (_layout.EventsPanel.Width > 0)
                    DrawEvents(g);
                if (_layout.InventoryPanel.Width > 0)
                    DrawInventorySummary(g);
                if (_layout.FavoritesPanel.Width > 0)
                    DrawFavoritesPanel(g);
            }
            g.Restore(state);
        }

        private void DrawHeader(Graphics g)
        {
            var p = P;
            float x = _layout.Left;
            float y = _layout.Top;
            PulseDraw.Text(g, PulseText.T("live.title"), PulseTheme.H1, p.Text, new RectangleF(x, y, 360, 32), StringAlignment.Near);
            var sub = BuildSubtitle();
            PulseDraw.Text(g, sub, PulseTheme.Text(9.2f), p.Text2, new RectangleF(x, y + 27, _layout.Right - _layout.Left - 220, 22), StringAlignment.Near);

            var rect = _layout.CheckButton;
            bool hover = _hoverKey == "check";
            bool disabled = _checking;
            PulseDraw.FillStrokeRound(g, rect, 11f, hover && !disabled ? p.CardHover : (p.IsDark ? PulseTheme.Soft(Color.White, 8) : p.Panel), hover && !disabled ? p.BorderStrong : p.Border);
            var fg = disabled ? p.Muted : (hover ? p.Text : p.Text2);
            PulseIcons.Draw(g, PulseIcon.Refresh, new RectangleF(rect.X + 15, rect.Y + 10, 16, 16), fg, 1.8f);
            PulseDraw.Text(g, PulseText.T(_checking ? "live.checking" : "live.check"), PulseTheme.SmallBold, fg, new RectangleF(rect.X + 39, rect.Y, rect.Width - 48, rect.Height), StringAlignment.Near);
        }

        private string BuildSubtitle()
        {
            if (_accounts.Count == 0)
                return PulseText.T("live.sub.empty");
            if (_paused)
                return PulseText.T("live.sub.paused");
            int attention = _accounts.Count(a => a.Status is BotStatus.Error or BotStatus.AuthRequired);
            if (attention > 0)
                return PulseText.T("live.sub.attention", attention);
            int watching = _accounts.Count(a => a.Status == BotStatus.Watching);
            if (watching > 0)
                return PulseText.T("live.sub.watching", watching, _accounts.Count);
            if (_accounts.Any(a => a.Status == BotStatus.Seeking))
                return PulseText.T("live.sub.seeking");
            return PulseText.T("live.sub.seeking");
        }

        private void DrawFilters(Graphics g)
        {
            var p = P;
            foreach (var (key, label, count, rect) in _layout.Filters)
            {
                bool active = _filter == key;
                bool hover = _hoverKey == "filter:" + key;
                var bg = active ? PulseTheme.Soft(p.Brand, p.IsDark ? 34 : 22) : (hover ? PulseTheme.Soft(p.Text, p.IsDark ? 14 : 10) : Color.Transparent);
                var border = active ? PulseTheme.Soft(p.Brand, p.IsDark ? 76 : 56) : (hover ? p.BorderStrong : p.Border);
                var fg = active ? p.BrandText : (hover ? p.Text : p.Text2);
                PulseDraw.FillStrokeRound(g, rect, 10f, bg, border);
                using var fmt = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
                using var brush = new SolidBrush(fg);
                using var brushCount = new SolidBrush(active ? p.BrandText : p.Text);
                var labelSize = g.MeasureString(label, PulseTheme.SmallBold);
                var countSize = g.MeasureString(count.ToString(), PulseTheme.SmallBold);
                float total = labelSize.Width + 7f + countSize.Width;
                float start = rect.X + (rect.Width - total) / 2f;
                g.DrawString(label, PulseTheme.SmallBold, brush, new RectangleF(start, rect.Y, labelSize.Width + 2, rect.Height), fmt);
                g.DrawString(count.ToString(), PulseTheme.SmallBold, brushCount, new RectangleF(start + labelSize.Width + 7f, rect.Y, countSize.Width + 2, rect.Height), fmt);
            }

            int minutes = Math.Max(0, (int)(DateTime.UtcNow - _lastRefreshUtc).TotalMinutes);
            int next = Math.Max(0, 5 - minutes);
            var checkedText = minutes <= 0 ? PulseText.T("justnow") : PulseText.T("minago", minutes);
            var meta = PulseText.T("live.meta", checkedText, next);
            float filtersY = _layout.Filters.Count > 0 ? _layout.Filters[0].Rect.Y : _layout.Top + 58f;
            float metaLeft = _layout.Filters.Count > 0 ? _layout.Filters[^1].Rect.Right + 14f : _layout.Left;
            PulseDraw.Text(g, meta, PulseTheme.Text(8.3f), p.Muted, new RectangleF(metaLeft, filtersY, Math.Max(80, _layout.Right - metaLeft), 34f), StringAlignment.Far);
        }

        private void DrawBanner(Graphics g)
        {
            var p = P;
            var rect = _layout.BannerRect;
            PulseDraw.FillStrokeRound(g, rect, 12f, PulseTheme.Soft(p.Amber, p.IsDark ? 30 : 24), PulseTheme.Soft(p.Amber, p.IsDark ? 72 : 62));
            PulseIcons.Draw(g, PulseIcon.Pause, new RectangleF(rect.X + 14, rect.Y + 13, 16, 16), p.AmberText, 1.9f);
            var suffix = string.IsNullOrWhiteSpace(_pausedUntilText) ? string.Empty : (LocalizationService.IsRussian ? " до " + _pausedUntilText : " until " + _pausedUntilText);
            var text = PulseText.T("live.banner.paused", suffix);
            PulseDraw.Text(g, text, PulseTheme.Text(9f, FontStyle.Bold), p.AmberText, new RectangleF(rect.X + 40, rect.Y, rect.Width - 54, rect.Height), StringAlignment.Near);
        }

        private void DrawFilterEmpty(Graphics g)
        {
            var p = P;
            var rect = _layout.EmptyFilterRect;
            using var dash = new Pen(p.Border, 1f) { DashStyle = DashStyle.Dash };
            using var path = PulseDraw.RoundRect(rect, 16f);
            g.DrawPath(dash, path);
            PulseDraw.Text(g, PulseText.T("live.empty.filter"), PulseTheme.Text(9.2f), p.Muted, rect, StringAlignment.Center);
        }

        private void DrawEmptyState(Graphics g)
        {
            var p = P;
            var rect = _layout.EmptyPanel;
            PulseDraw.FillStrokeRound(g, rect, 18f, p.Card, p.Border);
            float cx = rect.X + rect.Width / 2f;
            var titleRect = new RectangleF(rect.X + 20, rect.Y + 34, rect.Width - 40, 34);
            PulseDraw.Text(g, PulseText.T("live.empty.title"), PulseTheme.Display(17f, FontStyle.Bold), p.Text, titleRect, StringAlignment.Center);
            var descRect = new RectangleF(rect.X + 40, rect.Y + 76, rect.Width - 80, 64);
            PulseDraw.Text(g, PulseText.T("live.empty.desc"), PulseTheme.Text(9.4f), p.Text2, descRect, StringAlignment.Center, wrap: true);
            var addLabel = PulseText.T("live.empty.add");
            var addWidth = Math.Max(190f, g.MeasureString(addLabel, PulseTheme.SmallBold).Width + 58f);
            _layout.EmptyAddButton = new RectangleF(cx - addWidth / 2f, rect.Y + 160, addWidth, 44f);
            PulseDraw.FillRound(g, _layout.EmptyAddButton, 11f, p.Amber);
            PulseIcons.Draw(g, PulseIcon.Plus, new RectangleF(_layout.EmptyAddButton.X + 17, _layout.EmptyAddButton.Y + 14, 16, 16), Color.FromArgb(0x1A, 0x12, 0x06), 2f);
            PulseDraw.Text(g, addLabel, PulseTheme.SmallBold, Color.FromArgb(0x1A, 0x12, 0x06), new RectangleF(_layout.EmptyAddButton.X + 42, _layout.EmptyAddButton.Y, _layout.EmptyAddButton.Width - 48, _layout.EmptyAddButton.Height), StringAlignment.Near);
            var sLabel = PulseText.T("live.empty.settings");
            var sw = g.MeasureString(sLabel, PulseTheme.SmallBold).Width + 30f;
            _layout.EmptySettingsButton = new RectangleF(cx - sw / 2f, rect.Y + 218, sw, 36f);
            PulseDraw.Text(g, sLabel, PulseTheme.SmallBold, p.BrandText, _layout.EmptySettingsButton, StringAlignment.Center);
        }

        private static string Initials(string? text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return "?";
            var clean = text.Trim();
            if (clean.StartsWith("im_", StringComparison.OrdinalIgnoreCase) && clean.Length > 3)
                clean = clean[3..];
            var parts = clean.Split(new[] { ' ', '_', '-', '·', ':' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2)
                return (char.ToUpperInvariant(parts[0][0]).ToString() + char.ToUpperInvariant(parts[1][0]));
            if (clean.Length >= 2)
                return (char.ToUpperInvariant(clean[0]).ToString() + char.ToUpperInvariant(clean[1]));
            return char.ToUpperInvariant(clean[0]).ToString();
        }

        private void DrawAccountCard(Graphics g, int index, CardLayout card)
        {
            var p = P;
            var vm = card.Vm;
            var r = card.Rect;
            bool hover = _hoverCard == index || (_hoverKey != null && _hoverKey.StartsWith("card:" + vm.Login + ":", StringComparison.Ordinal));
            PulseDraw.FillStrokeRound(g, r, 16f, hover ? p.CardHover : p.Card, hover ? p.BorderStrong : p.Border);

            var (statusLabel, statusFg, statusBase, accentColor, hasDot) = StatusVisual(vm.Status);
            using (var accent = new SolidBrush(accentColor))
            {
                using var accentPath = PulseDraw.RoundRect(new RectangleF(r.X, r.Y + 14, 4f, r.Height - 28), 2f);
                g.FillPath(accent, accentPath);
            }

            // head
            float hx = r.X + 20f;
            float hy = r.Y + 16f;
            bool alt = index % 2 == 1;
            var avFrom = alt ? Color.FromArgb(0xF6, 0xB2, 0x4A) : Color.FromArgb(0x8B, 0x6C, 0xF0);
            var avTo = alt ? Color.FromArgb(0x9A, 0x5A, 0x12) : Color.FromArgb(0x4D, 0x2E, 0x9B);
            var avText = alt ? Color.FromArgb(0x20, 0x14, 0x05) : Color.White;
            PulseDraw.ImageTile(g, new RectangleF(hx, hy, 40, 40), vm.AvatarUrl, this, Initials(vm.Login), avFrom, avTo, avText, 11f);
            float tx = hx + 40f + 12f;
            var nameFont = PulseTheme.Display(11f, FontStyle.Bold);
            var nameSize = g.MeasureString(vm.Login, nameFont);
            PulseDraw.Text(g, vm.Login, nameFont, p.Text, new RectangleF(tx, hy + 8, Math.Min(nameSize.Width + 4, 220), 24), StringAlignment.Near);
            float chipX = tx + Math.Min(nameSize.Width, 220) + 10f;
            float chipW = g.MeasureString(statusLabel, PulseTheme.SmallBold).Width + (hasDot ? 38f : 24f);
            var chipRect = new RectangleF(chipX, hy + 7, chipW, 26f);
            PulseDraw.Chip(g, chipRect, statusLabel, statusFg, statusBase, hasDot);

            // actions
            bool jHover = _hoverKey == "card:" + vm.Login + ":journal";
            PulseDraw.FillStrokeRound(g, card.JournalButton, 10f, jHover ? PulseTheme.Soft(p.Brand, p.IsDark ? 32 : 22) : (p.IsDark ? PulseTheme.Soft(Color.White, 8) : Color.Transparent), jHover ? PulseTheme.Soft(p.Brand, 72) : p.Border);
            PulseIcons.Draw(g, PulseIcon.Doc, new RectangleF(card.JournalButton.X + 12, card.JournalButton.Y + 9, 14, 14), jHover ? p.BrandText : p.Text2, 1.7f);
            PulseDraw.Text(g, PulseText.T("card.journal"), PulseTheme.Text(8.4f, FontStyle.Bold), jHover ? p.BrandText : p.Text2, new RectangleF(card.JournalButton.X + 31, card.JournalButton.Y, card.JournalButton.Width - 37, card.JournalButton.Height), StringAlignment.Near);

            bool pausedAccount = vm.Status == BotStatus.Paused;
            bool pHover = _hoverKey == "card:" + vm.Login + ":pause";
            PulseDraw.FillStrokeRound(g, card.PauseButton, 10f, pHover ? p.CardHover : (p.IsDark ? PulseTheme.Soft(Color.White, 8) : Color.Transparent), pHover ? p.BorderStrong : p.Border);
            PulseIcons.Draw(g, pausedAccount ? PulseIcon.Play : PulseIcon.Pause, new RectangleF(card.PauseButton.X + 9, card.PauseButton.Y + 9, 14, 14), pHover ? p.Text : p.Text2, 1.8f);

            // main context row
            float my = r.Y + 68f;
            float ctxX = hx + 44f + 12f;
            var detailText = BuildCardDetail(vm);
            bool hasProgress = vm.CurrentMinutes is int && vm.RequiredMinutes is int reqCheck && reqCheck > 0;
            bool hasContext = vm.Status == BotStatus.Watching || hasProgress || !string.IsNullOrWhiteSpace(vm.GameName) || !string.IsNullOrWhiteSpace(vm.RewardName);
            float ctxRight = hasProgress ? r.Right - 18f - 208f : (hasContext ? r.Right - 18f : card.JournalButton.X - 4f);

            if (!hasContext)
            {
                // status-only card: no campaign selected yet
                var (chipLabel, chipFg, chipBase, _, _) = StatusVisual(vm.Status);
                var tileRect = new RectangleF(hx, my + 2, 44, 44);
                PulseDraw.FillStrokeRound(g, tileRect, 11f, PulseTheme.Soft(chipBase, p.IsDark ? 30 : 20), PulseTheme.Soft(chipBase, p.IsDark ? 62 : 46));
                var icon = vm.Status switch
                {
                    BotStatus.Seeking => PulseIcon.Search,
                    BotStatus.Paused => PulseIcon.Pause,
                    BotStatus.Error or BotStatus.AuthRequired => PulseIcon.Alert,
                    BotStatus.Idle => PulseIcon.Clock,
                    _ => PulseIcon.Tv
                };
                PulseIcons.Draw(g, icon, new RectangleF(tileRect.X + 11, tileRect.Y + 11, 22, 22), chipFg, 1.8f);
                var headline = string.IsNullOrWhiteSpace(detailText) ? chipLabel : detailText;
                var headlineColor = vm.Status is BotStatus.Error or BotStatus.AuthRequired ? p.Error : (vm.Status == BotStatus.Paused ? p.AmberText : p.Text);
                PulseDraw.Text(g, headline, PulseTheme.Display(10.5f, FontStyle.Bold), headlineColor, new RectangleF(ctxX, my + 2, Math.Max(80, ctxRight - ctxX), 24), StringAlignment.Near);
                var sub = vm.Status == BotStatus.Seeking ? PulseText.T("card.seeking.detail") : string.Empty;
                if (!string.IsNullOrWhiteSpace(sub) && !string.Equals(sub, headline, StringComparison.Ordinal))
                    PulseDraw.Text(g, sub, PulseTheme.Small, p.Muted, new RectangleF(ctxX, my + 27, Math.Max(80, ctxRight - ctxX), 20), StringAlignment.Near);
            }
            else
            {
                var gameInitials = Initials(!string.IsNullOrWhiteSpace(vm.GameName) ? vm.GameName : vm.RewardName);
                var imageUrl = !string.IsNullOrWhiteSpace(vm.RewardImageUrl) ? vm.RewardImageUrl : vm.GameImageUrl;
                PulseDraw.ImageTile(g, new RectangleF(hx, my + 2, 44, 44), imageUrl, this, gameInitials, Color.FromArgb(0x9A, 0x5E, 0xE8), Color.FromArgb(0x3D, 0x29, 0x77), Color.White, 11f);
                var gameName = string.IsNullOrWhiteSpace(vm.GameName) ? PulseText.T("card.no.campaign") : vm.GameName;
                var campaign = vm.CampaignName ?? string.Empty;

                var line1Y = my;
                var gameFont = PulseTheme.SmallBold;
                float gw = PulseDraw.Text(g, gameName, gameFont, p.Text, new RectangleF(ctxX, line1Y, Math.Max(40, ctxRight - ctxX), 18), StringAlignment.Near);
                if (!string.IsNullOrWhiteSpace(campaign) && gw + 24 < ctxRight - ctxX)
                {
                    PulseDraw.Text(g, "·", gameFont, p.Muted, new RectangleF(ctxX + gw + 5, line1Y, 12, 18), StringAlignment.Near);
                    PulseDraw.Text(g, campaign, PulseTheme.Small, p.Text2, new RectangleF(ctxX + gw + 17, line1Y, Math.Max(20, ctxRight - (ctxX + gw + 17)), 18), StringAlignment.Near);
                }

                var rewardText = string.IsNullOrWhiteSpace(vm.RewardName) ? PulseText.T("card.no.reward") : vm.RewardName;
                var rewardFont = PulseTheme.Display(10.5f, FontStyle.Bold);
                var rewardColor = string.IsNullOrWhiteSpace(vm.RewardName) ? p.Muted : p.Text;
                PulseDraw.Text(g, rewardText, rewardFont, rewardColor, new RectangleF(ctxX, line1Y + 19, Math.Max(40, ctxRight - ctxX), 23), StringAlignment.Near);

                var detailColor = vm.Status switch
                {
                    BotStatus.Error or BotStatus.AuthRequired => p.Error,
                    BotStatus.Paused => p.AmberText,
                    BotStatus.Seeking => p.BlueText,
                    BotStatus.Watching => p.Muted,
                    _ => p.Muted
                };
                var line3Rect = new RectangleF(ctxX, line1Y + 44, Math.Max(40, ctxRight - ctxX), 18);
                if (vm.Status == BotStatus.Watching)
                {
                    PulseIcons.Draw(g, PulseIcon.Tv, new RectangleF(ctxX, line1Y + 46, 13, 13), p.Text2, 1.5f);
                    float detailStart = ctxX + 18f;
                    var prefix = PulseText.T("card.watch.channel");
                    float prefixW = PulseDraw.Text(g, prefix, PulseTheme.Small, p.Muted, new RectangleF(detailStart, line1Y + 44, Math.Max(30, ctxRight - detailStart), 18), StringAlignment.Near);
                    PulseDraw.Text(g, string.IsNullOrWhiteSpace(vm.Channel) ? PulseText.T("card.no.channel") : vm.Channel, PulseTheme.SmallBold, string.IsNullOrWhiteSpace(vm.Channel) ? p.Muted : p.Text2,
                        new RectangleF(detailStart + prefixW + 6, line1Y + 44, Math.Max(20, ctxRight - detailStart - prefixW - 8), 18), StringAlignment.Near);
                }
                else if (!string.IsNullOrWhiteSpace(detailText))
                {
                    PulseDraw.Text(g, detailText, PulseTheme.Small, detailColor, line3Rect, StringAlignment.Near);
                }

                if (vm.CurrentMinutes is int current && vm.RequiredMinutes is int required && required > 0)
                {
                    double fraction = Math.Clamp(current / (double)required, 0, 1);
                    int pct = (int)Math.Round(fraction * 100);
                    int remain = Math.Max(0, required - current);
                    var numFont = PulseTheme.Display(16.5f, FontStyle.Bold);
                    var unitFont = PulseTheme.Text(8.4f, FontStyle.Bold);
                    float numRight = r.Right - 20f;
                    var unitText = PulseText.T("unit.min");
                    float unitW = g.MeasureString(unitText, unitFont).Width;
                    string numbers = current + " / " + required;
                    float numberW = g.MeasureString(numbers, numFont).Width;
                    float blockX = Math.Max(ctxRight, numRight - Math.Max(170f, numberW + unitW + 10f));
                    PulseDraw.Text(g, numbers, numFont, p.Text, new RectangleF(blockX, my + 2, numRight - unitW - 5 - blockX, 30), StringAlignment.Far);
                    PulseDraw.Text(g, unitText, unitFont, p.Text2, new RectangleF(numRight - unitW, my + 13, unitW + 1, 18), StringAlignment.Far);
                    var remainText = remain <= 0 ? PulseText.T("card.percent", pct) : PulseText.T("card.percent.remaining", pct, remain);
                    PulseDraw.Text(g, remainText, PulseTheme.Text(8.4f, FontStyle.Bold), vm.Status == BotStatus.Watching ? p.AmberText : p.Text2, new RectangleF(Math.Max(ctxX, numRight - 208), my + 32, 208, 18), StringAlignment.Far);

                    var barTrack = new RectangleF(r.X + 20f, r.Bottom - 22f, r.Width - 40f, 8f);
                    var fill = vm.Status switch
                    {
                        BotStatus.Watching => p.Amber,
                        BotStatus.Paused => PulseTheme.Mix(p.Amber, p.Track, 0.35f),
                        BotStatus.Error or BotStatus.AuthRequired => p.Error,
                        _ => p.Blue
                    };
                    PulseDraw.Bar(g, barTrack, fraction, fill);
                }
            }
        }

        private static (string Label, Color Fg, Color Base, Color Accent, bool Dot) StatusVisual(BotStatus status)
        {
            var p = P;
            return status switch
            {
                BotStatus.Watching => (PulseText.T("status.watching"), p.BrandText, p.Brand, p.Brand, true),
                BotStatus.Seeking => (PulseText.T("status.seeking"), p.BlueText, p.Blue, p.Blue, true),
                BotStatus.Paused => (PulseText.T("status.paused"), p.AmberText, p.Amber, p.Amber, true),
                BotStatus.Error => (PulseText.T("status.error"), p.Error, p.Error, p.Error, true),
                BotStatus.AuthRequired => (PulseText.T("status.auth"), p.Error, p.Error, p.Error, true),
                _ => (PulseText.T("status.idle"), p.Text2, p.Text2, p.Text2, true)
            };
        }

        private static string BuildCardDetail(PulseAccountVm vm)
        {
            switch (vm.Status)
            {
                case BotStatus.Seeking:
                    return string.IsNullOrWhiteSpace(vm.StatusMessage) ? PulseText.T("card.seeking") : vm.StatusMessage!;
                case BotStatus.Paused:
                    if (vm.PausedUntilUtc.HasValue)
                        return PulseText.T("card.paused.until", vm.PausedUntilUtc.Value.ToLocalTime().ToString("HH:mm"));
                    return PulseText.T("status.paused");
                case BotStatus.AuthRequired:
                    return PulseText.T("card.auth");
                case BotStatus.Error:
                    var err = string.IsNullOrWhiteSpace(vm.LastError) ? vm.StatusMessage : vm.LastError;
                    var retryHint = FormatRetryHint(vm.RetryAtUtc);
                    return string.IsNullOrWhiteSpace(retryHint)
                        ? PulseText.T("card.error", Truncate(err, 90))
                        : PulseText.T("card.error.retry", Truncate(err, 72), retryHint);
                case BotStatus.Idle:
                    var reason = LocalizationService.IdleReason(vm.IdleReason);
                    if (string.IsNullOrWhiteSpace(reason))
                        reason = string.IsNullOrWhiteSpace(vm.StatusMessage) ? PulseText.T("status.idle") : vm.StatusMessage!;
                    return PulseText.T("card.idle", Truncate(reason, 90));
                default:
                    return string.Empty;
            }
        }

        private static string FormatRetryHint(DateTime? retryAtUtc)
        {
            if (!retryAtUtc.HasValue)
                return string.Empty;
            var remaining = retryAtUtc.Value - DateTime.UtcNow;
            if (remaining <= TimeSpan.Zero)
                return PulseText.T("retry.soon");
            if (remaining.TotalMinutes >= 1)
                return PulseText.T("retry.min", Math.Max(1, (int)Math.Ceiling(remaining.TotalMinutes)));
            return PulseText.T("retry.sec", Math.Max(1, (int)Math.Ceiling(remaining.TotalSeconds)));
        }

        private static string Truncate(string? value, int max)
        {
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;
            var clean = value.Trim().Replace("\r", " ").Replace("\n", " ");
            return clean.Length <= max ? clean : clean[..(max - 1)] + "…";
        }

        private void DrawEvents(Graphics g)
        {
            var p = P;
            var rect = _layout.EventsPanel;
            PulseDraw.FillStrokeRound(g, rect, 16f, p.Card, p.Border);
            PulseDraw.Text(g, PulseText.T("events.title"), PulseTheme.SmallBold, p.Text, new RectangleF(rect.X + 16, rect.Y + 9, rect.Width - 120, 24), StringAlignment.Near);
            PulseDraw.Text(g, PulseText.T("events.today"), PulseTheme.Text(8.2f), p.Muted, new RectangleF(rect.Right - 116, rect.Y + 9, 100, 24), StringAlignment.Far);
            float y = rect.Y + 40f;
            var entries = _history.OrderByDescending(h => h.TimestampUtc).Take(3).ToList();
            if (entries.Count == 0)
            {
                PulseDraw.Text(g, PulseText.T("events.empty"), PulseTheme.Text(8.8f), p.Muted, new RectangleF(rect.X + 16, y + 8, rect.Width - 32, 50), StringAlignment.Near, wrap: true);
                return;
            }
            foreach (var entry in entries)
            {
                var row = new RectangleF(rect.X + 12, y, rect.Width - 24, 34f);
                var icoRect = new RectangleF(row.X + 2, row.Y + 5, 24, 24);
                if (!string.IsNullOrWhiteSpace(entry.ImageUrl))
                {
                    PulseDraw.ImageTile(g, icoRect, entry.ImageUrl, this, "★", p.Success, p.Success, Color.White, 7f);
                }
                else
                {
                    PulseDraw.FillRound(g, icoRect, 8f, PulseTheme.Soft(p.Success, p.IsDark ? 30 : 20));
                    PulseIcons.Draw(g, PulseIcon.Check, new RectangleF(icoRect.X + 5, icoRect.Y + 5, 14, 14), p.Success, 2f);
                }
                var title = PulseText.T("events.claimed", entry.ItemName) + (string.IsNullOrWhiteSpace(entry.Login) ? "" : " · " + entry.Login);
                PulseDraw.Text(g, title, PulseTheme.Text(9.0f, FontStyle.Bold), p.Text, new RectangleF(row.X + 34, row.Y, row.Width - 34 - 60, 34), StringAlignment.Near);
                var time = entry.TimestampUtc.ToLocalTime().ToString("HH:mm");
                PulseDraw.Text(g, time, PulseTheme.Text(8.4f), p.Muted, new RectangleF(row.Right - 54, row.Y, 54, 34), StringAlignment.Far);
                y += 35f;
            }
        }

        private void DrawInventorySummary(Graphics g)
        {
            var p = P;
            var rect = _layout.InventoryPanel;
            PulseDraw.FillStrokeRound(g, rect, 16f, p.Card, p.Border);
            PulseDraw.Text(g, PulseText.T("inventory.title"), PulseTheme.SmallBold, p.Text, new RectangleF(rect.X + 16, rect.Y + 9, rect.Width - 140, 24), StringAlignment.Near);
            bool hover = _hoverKey == "openInventory";
            var openText = PulseText.T("inventory.open") + " ›";
            PulseDraw.Text(g, openText, PulseTheme.SmallBold, hover ? p.Brand : p.BrandText, _layout.InventoryOpenButton, StringAlignment.Far);

            if (rect.Width < 280)
                return;
            float statsY = rect.Y + 46f;
            float sx = rect.X + 16f;
            var stats = new (string Value, string Label)[]
            {
                (_summary.Campaigns.ToString(), PulseText.T("inventory.campaigns")),
                (_summary.Drops.ToString(), PulseText.T("inventory.drops")),
                (_summary.Rewards.ToString(), PulseText.T("inventory.rewards"))
            };
            float colW = Math.Max(64f, (rect.Width - 32f) / 3f);
            foreach (var stat in stats)
            {
                PulseDraw.Text(g, stat.Value, PulseTheme.Display(16f, FontStyle.Bold), p.Text, new RectangleF(sx, statsY, colW, 28), StringAlignment.Near);
                PulseDraw.Text(g, stat.Label, PulseTheme.Text(8.1f), p.Muted, new RectangleF(sx, statsY + 28, colW, 18), StringAlignment.Near);
                sx += colW;
            }
            PulseDraw.Text(g, PulseText.T("inventory.note"), PulseTheme.Text(8.4f), p.Muted, new RectangleF(rect.X + 16, rect.Y + 104f, rect.Width - 32, rect.Height - 114), StringAlignment.Near, wrap: true);
        }

        private void DrawFavoritesPanel(Graphics g)
        {
            var p = P;
            var rect = _layout.FavoritesPanel;
            PulseDraw.FillStrokeRound(g, rect, 16f, p.Card, p.Border);
            PulseDraw.Text(g, PulseText.T("fav.title"), PulseTheme.SmallBold, p.Text, new RectangleF(rect.X + 16f, rect.Y + 11f, rect.Width - 170f, 24f), StringAlignment.Near);
            bool hover = _hoverKey == "editFavorites";
            var btn = _layout.EditFavoritesButton;
            PulseDraw.FillStrokeRound(g, btn, 10f, hover ? p.CardHover : (p.IsDark ? PulseTheme.Soft(Color.White, 8) : Color.Transparent), hover ? p.BorderStrong : p.Border);
            PulseDraw.Text(g, PulseText.T("accounts.fav.change"), PulseTheme.SmallBold, hover ? p.Text : p.Text2, btn, StringAlignment.Center);
            if (_layout.FavoriteChips.Count == 0)
            {
                PulseDraw.Text(g, PulseText.T("fav.overview.empty"), PulseTheme.Text(8.8f), p.Muted, new RectangleF(rect.X + 16f, rect.Y + 48f, rect.Width - 32f, 26f), StringAlignment.Near, wrap: true);
                return;
            }
            foreach (var (game, chipRect) in _layout.FavoriteChips)
            {
                PulseDraw.Chip(g, chipRect, game, p.BrandText, p.Brand, false);
            }
        }

        private string? HitTest(Point pt)
        {
            if (_layout.ShowEmptyState)
            {
                if (_layout.EmptyAddButton.Contains(pt)) return "empty:add";
                if (_layout.EmptySettingsButton.Contains(pt)) return "empty:settings";
                return null;
            }
            if (_layout.CheckButton.Contains(pt)) return "check";
            foreach (var f in _layout.Filters)
                if (f.Rect.Contains(pt)) return "filter:" + f.Key;
            if (!_layout.InventoryOpenButton.IsEmpty && _layout.InventoryOpenButton.Contains(pt)) return "openInventory";
            if (!_layout.EditFavoritesButton.IsEmpty && _layout.EditFavoritesButton.Contains(pt)) return "editFavorites";
            foreach (var card in _layout.Cards)
            {
                if (card.JournalButton.Contains(pt)) return "card:" + card.Vm.Login + ":journal";
                if (card.PauseButton.Contains(pt)) return "card:" + card.Vm.Login + ":pause";
            }
            return null;
        }

        private static Point ToContentPoint(ScrollableControl c, Point client)
        {
            return new Point(client.X - c.AutoScrollPosition.X, client.Y - c.AutoScrollPosition.Y);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            var pt = ToContentPoint(this, e.Location);
            var key = HitTest(pt);
            int hoverCard = -1;
            if (key == null)
            {
                for (int i = 0; i < _layout.Cards.Count; i++)
                {
                    if (_layout.Cards[i].Rect.Contains(pt)) { hoverCard = i; break; }
                }
            }
            if (key != _hoverKey || hoverCard != _hoverCard)
            {
                _hoverKey = key;
                _hoverCard = hoverCard;
                Cursor = key != null ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (_hoverKey != null || _hoverCard != -1)
            {
                _hoverKey = null;
                _hoverCard = -1;
                Cursor = Cursors.Default;
                Invalidate();
            }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                var key = HitTest(ToContentPoint(this, e.Location));
                if (key == "check" && !_checking)
                {
                    CheckRequested?.Invoke();
                    return;
                }
                if (key == "openInventory")
                {
                    OpenInventoryRequested?.Invoke();
                    return;
                }
                if (key == "editFavorites")
                {
                    EditFavoritesRequested?.Invoke();
                    return;
                }
                if (key == "empty:add")
                {
                    AddAccountRequested?.Invoke();
                    return;
                }
                if (key == "empty:settings")
                {
                    SettingsRequested?.Invoke();
                    return;
                }
                if (key != null && key.StartsWith("filter:", StringComparison.Ordinal))
                {
                    _filter = key[7..];
                    RebuildLayout();
                    return;
                }
                if (key != null && key.StartsWith("card:", StringComparison.Ordinal))
                {
                    var rest = key[5..];
                    var split = rest.LastIndexOf(':');
                    if (split > 0)
                    {
                        var login = rest[..split];
                        var action = rest[(split + 1)..];
                        if (action == "journal") JournalRequested?.Invoke(login);
                        else if (action == "pause") TogglePauseAccountRequested?.Invoke(login);
                        return;
                    }
                }
            }
            base.OnMouseClick(e);
        }
    }
}
