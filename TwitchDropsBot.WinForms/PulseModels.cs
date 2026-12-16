using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using TwitchDropsBot.Core.Platform.Shared.Bots;
using TwitchDropsBot.Core.Platform.Twitch.Models;
using Serilog.Events;

namespace TwitchDropsBot.WinForms
{
    internal enum PulseView
    {
        Live = 0,
        Inventory = 1,
        Rewards = 2,
        Journal = 3,
        Accounts = 4,
        Settings = 5
    }

    internal enum PulseTopState
    {
        Live,
        Seeking,
        Paused,
        Attention,
        Idle,
        Empty
    }

    internal sealed class PulseAccountVm
    {
        public string Login { get; init; } = string.Empty;
        public string Id { get; init; } = string.Empty;
        public string? AvatarUrl { get; init; }
        public BotStatus Status { get; init; }
        public BotIdleReason IdleReason { get; init; }
        public string? StatusMessage { get; init; }
        public string? LastError { get; init; }
        public DateTime? PausedUntilUtc { get; init; }
        public string GameName { get; init; } = string.Empty;
        public string CampaignName { get; init; } = string.Empty;
        public string RewardName { get; init; } = string.Empty;
        public string Channel { get; init; } = string.Empty;
        public string? GameImageUrl { get; init; }
        public string? RewardImageUrl { get; init; }
        public int? CurrentMinutes { get; init; }
        public int? RequiredMinutes { get; init; }
    }

    internal sealed class PulseInventoryAccountVm
    {
        public string Login { get; init; } = string.Empty;
        public string? AvatarUrl { get; init; }
        public Inventory? Inventory { get; init; }
        public InventoryRefreshResult? RefreshResult { get; init; }
        public string? Channel { get; init; }
    }

    internal sealed class PulseLogLine
    {
        public DateTime Time { get; init; }
        public string Login { get; init; } = string.Empty;
        public string Level { get; init; } = "INF";
        public string Message { get; init; } = string.Empty;
    }

    internal abstract class PulseControlBase : Control
    {
        protected PulseControlBase()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = PulseTheme.P.Window;
            Font = PulseTheme.Body;
        }

        protected static PulsePalette P => PulseTheme.P;

        public virtual void ApplyTheme()
        {
            Invalidate();
        }
    }

    internal sealed class PulseTopBar : PulseControlBase
    {
        private int _hover;
        private RectangleF _pauseRect, _themeRect, _trayRect, _closeRect;
        private PulseTopState _state = PulseTopState.Live;
        private string _statusText = string.Empty;

        public bool IsPaused { get; set; }
        public event Action<Rectangle>? PauseMenuRequested;
        public event Action? ResumeRequested;
        public event Action? ThemeClicked;
        public event Action? TrayClicked;
        public event Action? CloseClicked;

        public PulseTopBar()
        {
            Height = 68;
            Dock = DockStyle.Top;
            Cursor = Cursors.Default;
        }

        public void SetStatus(string? text, PulseTopState state)
        {
            _statusText = text ?? string.Empty;
            _state = state;
            Invalidate();
        }

        public void SetPaused(bool paused)
        {
            IsPaused = paused;
            Invalidate();
        }

        private void LayoutRects(Graphics g)
        {
            const float h = 38f;
            float y = (Height - h) / 2f;
            float right = Width - 14f;
            _closeRect = new RectangleF(right - h, y, h, h);
            _trayRect = new RectangleF(_closeRect.X - 6f - h, y, h, h);
            _themeRect = new RectangleF(_trayRect.X - 6f - h, y, h, h);

            var pauseText = PulseText.T(IsPaused ? "resume" : "pause");
            var pauseFont = PulseTheme.SmallBold;
            var pauseMeasure = g.MeasureString(pauseText, pauseFont);
            float pauseW = Math.Max(100f, 28f + 16f + 8f + pauseMeasure.Width + (IsPaused ? 4f : 18f));
            float pauseH = 36f;
            _pauseRect = new RectangleF(_themeRect.X - 10f - pauseW, (Height - pauseH) / 2f, pauseW, pauseH);

            var statusFont = PulseTheme.SmallBold;
            var statusMeasure = g.MeasureString(_statusText, statusFont);
            float statusW = Math.Min(390f, 28f + 8f + statusMeasure.Width + 10f);
            float statusX = _pauseRect.X - 10f - statusW;
            _statusRect = new RectangleF(statusX, (Height - 34f) / 2f, statusW, 34f);
        }

        private RectangleF _statusRect;

        protected override void OnPaint(PaintEventArgs e)
        {
            var p = P;
            var g = e.Graphics;
            PulseDraw.Setup(g);
            using (var bg = new SolidBrush(p.Panel))
                g.FillRectangle(bg, ClientRectangle);
            using (var border = new Pen(p.Border))
                g.DrawLine(border, 0, Height - 1, Width, Height - 1);

            // brand logo
            float logoSize = 40f;
            PulseIcons.Draw(g, PulseIcon.Logo, new RectangleF(16, (Height - logoSize) / 2f, logoSize, logoSize), Color.White);

            float x = 66f;
            var title = "Twitch Drop Bot";
            var titleFont = PulseTheme.Display(16f, FontStyle.Bold);
            var titleSize = g.MeasureString(title, titleFont);
            PulseDraw.Text(g, title, titleFont, p.Text, new RectangleF(x, 0, titleSize.Width + 4, Height), StringAlignment.Near, false, false);
            x += titleSize.Width + 8f;

            var verFont = PulseTheme.Text(8f, FontStyle.Bold);
            var verText = "v1.3.0";
            float verW = g.MeasureString(verText, verFont).Width + 16f;
            var versionRect = new RectangleF(x, (Height - 24) / 2f, verW, 24);
            PulseDraw.FillStrokeRound(g, versionRect, 7f, PulseTheme.Soft(p.Text, p.IsDark ? 14 : 12), p.Border);
            PulseDraw.Text(g, verText, verFont, p.Text2, versionRect, StringAlignment.Center, false, false);
            x += verW + 7f;

            if (Width >= 1120)
            {
                var protoText = PulseText.T("proto").ToUpperInvariant();
                var protoWidth = g.MeasureString(protoText, PulseTheme.Micro).Width + 18f;
                var protoRect = new RectangleF(x, (Height - 24) / 2f, protoWidth, 24);
                PulseDraw.FillStrokeRound(g, protoRect, 7f, PulseTheme.Soft(p.Brand, p.IsDark ? 36 : 22), PulseTheme.Soft(p.Brand, p.IsDark ? 72 : 54));
                PulseDraw.Text(g, protoText, PulseTheme.Micro, p.BrandText, protoRect, StringAlignment.Center, false, false);
            }

            LayoutRects(g);

            // global status pill
            var (stateFg, stateBgBase) = _state switch
            {
                PulseTopState.Paused => (p.AmberText, p.Amber),
                PulseTopState.Attention => (p.Error, p.Error),
                PulseTopState.Seeking => (p.BlueText, p.Blue),
                PulseTopState.Idle => (p.Text2, p.Text2),
                PulseTopState.Empty => (p.Text2, p.Text2),
                _ => (p.BrandText, p.Brand)
            };
            if (_statusRect.Width > 60)
            {
                PulseDraw.FillStrokeRound(g, _statusRect, 11f, PulseTheme.Soft(stateBgBase, p.IsDark ? 30 : 20), PulseTheme.Soft(stateBgBase, p.IsDark ? 62 : 48));
                float dotX = _statusRect.X + 13f;
                float dotY = _statusRect.Y + _statusRect.Height / 2f;
                using (var dot = new SolidBrush(stateFg))
                {
                    g.FillEllipse(dot, dotX, dotY - 3.5f, 7f, 7f);
                    if (_state is PulseTopState.Live or PulseTopState.Seeking)
                    {
                        using var ringPen = new Pen(Color.FromArgb(90, stateFg), 1f);
                        g.DrawEllipse(ringPen, dotX - 3f, dotY - 6.5f, 13f, 13f);
                    }
                }
                PulseDraw.Text(g, _statusText, PulseTheme.SmallBold, stateFg, new RectangleF(_statusRect.X + 27f, _statusRect.Y, _statusRect.Width - 35f, _statusRect.Height), StringAlignment.Near);
            }

            // pause / resume button
            if (IsPaused)
            {
                PulseDraw.FillRound(g, _pauseRect, 11f, p.Amber);
                PulseIcons.Draw(g, PulseIcon.Play, new RectangleF(_pauseRect.X + 12, _pauseRect.Y + 10, 16, 16), Color.FromArgb(0x1A, 0x12, 0x06), 2f);
                PulseDraw.Text(g, PulseText.T("resume"), PulseTheme.SmallBold, Color.FromArgb(0x1A, 0x12, 0x06), new RectangleF(_pauseRect.X + 34, _pauseRect.Y, _pauseRect.Width - 40, _pauseRect.Height), StringAlignment.Near);
            }
            else
            {
                var hovered = _hover == 1;
                PulseDraw.FillStrokeRound(g, _pauseRect, 11f, hovered ? p.CardHover : (p.IsDark ? PulseTheme.Soft(Color.White, 8) : Color.Transparent), hovered ? p.BorderStrong : p.Border);
                PulseIcons.Draw(g, PulseIcon.Pause, new RectangleF(_pauseRect.X + 14, _pauseRect.Y + 10, 16, 16), hovered ? p.Text : p.Text2, 1.9f);
                PulseDraw.Text(g, PulseText.T("pause"), PulseTheme.SmallBold, hovered ? p.Text : p.Text2, new RectangleF(_pauseRect.X + 36, _pauseRect.Y, _pauseRect.Width - 56, _pauseRect.Height), StringAlignment.Near);
                PulseIcons.Draw(g, PulseIcon.Chevron, new RectangleF(_pauseRect.Right - 25, _pauseRect.Y + 12, 13, 13), p.Muted, 1.8f);
            }

            DrawIconButton(g, _themeRect, p.IsDark ? PulseIcon.Sun : PulseIcon.Moon, 2);
            DrawIconButton(g, _trayRect, PulseIcon.Tray, 3);
            DrawIconButton(g, _closeRect, PulseIcon.Close, 4, close: true);
        }

        private void DrawIconButton(Graphics g, RectangleF rect, PulseIcon icon, int index, bool close = false)
        {
            var p = P;
            bool hover = _hover == index;
            var bg = hover ? (close ? PulseTheme.Soft(p.Error, 32) : p.CardHover) : Color.Transparent;
            var border = hover ? (close ? PulseTheme.Soft(p.Error, 80) : p.BorderStrong) : p.Border;
            PulseDraw.FillStrokeRound(g, rect, 11f, bg, border);
            var fg = hover ? (close ? p.Error : p.Text) : p.Text2;
            var iconRect = new RectangleF(rect.X + (rect.Width - 17) / 2f, rect.Y + (rect.Height - 17) / 2f, 17, 17);
            PulseIcons.Draw(g, icon, iconRect, fg, 1.8f);
        }

        private int HitTest(Point pt)
        {
            using var g = CreateGraphics();
            LayoutRects(g);
            if (_pauseRect.Contains(pt)) return 1;
            if (_themeRect.Contains(pt)) return 2;
            if (_trayRect.Contains(pt)) return 3;
            if (_closeRect.Contains(pt)) return 4;
            return 0;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int hit = HitTest(e.Location);
            if (hit != _hover)
            {
                _hover = hit;
                Cursor = hit > 0 ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (_hover != 0)
            {
                _hover = 0;
                Cursor = Cursors.Default;
                Invalidate();
            }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                int hit = HitTest(e.Location);
                if (hit == 1)
                {
                    if (IsPaused) ResumeRequested?.Invoke();
                    else
                    {
                        var screenTopLeft = PointToScreen(new Point((int)_pauseRect.X, (int)_pauseRect.Bottom + 6));
                        PauseMenuRequested?.Invoke(new Rectangle(screenTopLeft, new Size((int)_pauseRect.Width, 0)));
                    }
                    return;
                }
                if (hit == 2) { ThemeClicked?.Invoke(); return; }
                if (hit == 3) { TrayClicked?.Invoke(); return; }
                if (hit == 4) { CloseClicked?.Invoke(); return; }
            }
            base.OnMouseClick(e);
        }
    }

    internal sealed class PulseRail : PulseControlBase
    {
        private readonly List<(PulseView View, PulseIcon Icon, string Key)> _items = new()
        {
            (PulseView.Live, PulseIcon.Grid, "nav.live"),
            (PulseView.Inventory, PulseIcon.Box, "nav.inventory"),
            (PulseView.Rewards, PulseIcon.Award, "nav.rewards"),
            (PulseView.Journal, PulseIcon.List, "nav.journal")
        };
        private readonly List<(PulseView View, PulseIcon Icon, string Key)> _bottom = new()
        {
            (PulseView.Accounts, PulseIcon.Users, "nav.accounts"),
            (PulseView.Settings, PulseIcon.Gear, "nav.settings")
        };
        private RectangleF _hoverRect;
        private PulseView _selected = PulseView.Live;

        public event Action<PulseView>? ViewSelected;

        public PulseRail()
        {
            Width = 88;
            Dock = DockStyle.Left;
            Cursor = Cursors.Default;
        }

        public PulseView SelectedView
        {
            get => _selected;
            set { _selected = value; Invalidate(); }
        }

        private List<(RectangleF Rect, PulseView View)> BuildRects()
        {
            var rects = new List<(RectangleF, PulseView)>();
            const float w = 72f, h = 60f, gap = 8f, x = 8f, top = 14f;
            float y = top;
            foreach (var item in _items)
            {
                rects.Add((new RectangleF(x, y, w, h), item.View));
                y += h + gap;
            }
            y = Height - 14f - _bottom.Count * h - (_bottom.Count - 1) * gap;
            foreach (var item in _bottom)
            {
                rects.Add((new RectangleF(x, y, w, h), item.View));
                y += h + gap;
            }
            return rects;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var p = P;
            var g = e.Graphics;
            PulseDraw.Setup(g);
            using (var bg = new SolidBrush(p.Panel))
                g.FillRectangle(bg, ClientRectangle);
            using (var border = new Pen(p.Border))
                g.DrawLine(border, Width - 1, 0, Width - 1, Height);

            DrawGroup(g, _items, 14f);
            DrawGroup(g, _bottom, Height - 14f - _bottom.Count * 60f - (_bottom.Count - 1) * 8f);
        }

        private void DrawGroup(Graphics g, List<(PulseView View, PulseIcon Icon, string Key)> items, float startY)
        {
            var p = P;
            float y = startY;
            const float w = 72f, h = 60f, gap = 8f, x = 8f;
            foreach (var item in items)
            {
                var rect = new RectangleF(x, y, w, h);
                bool active = item.View == _selected;
                bool hover = !active && _hoverRect.Contains(rect);
                if (active)
                {
                    PulseDraw.FillStrokeRound(g, rect, 14f, PulseTheme.Soft(p.Brand, p.IsDark ? 38 : 24), PulseTheme.Soft(p.Brand, p.IsDark ? 78 : 58));
                }
                else if (hover)
                {
                    PulseDraw.FillRound(g, rect, 14f, PulseTheme.Soft(p.Text, p.IsDark ? 14 : 12));
                }
                var fg = active ? p.BrandText : (hover ? p.Text : p.Text2);
                var iconRect = new RectangleF(rect.X + (rect.Width - 22) / 2f, rect.Y + 8f, 22, 22);
                PulseIcons.Draw(g, item.Icon, iconRect, fg, 1.8f);
                var label = PulseText.T(item.Key);
                PulseDraw.Text(g, label, PulseTheme.Text(7.8f, FontStyle.Regular), fg, new RectangleF(rect.X + 1, rect.Y + 34f, rect.Width - 2, 20f), StringAlignment.Center);
                y += h + gap;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            var rects = BuildRects();
            RectangleF hover = RectangleF.Empty;
            foreach (var (rect, _) in rects)
            {
                if (rect.Contains(e.Location)) { hover = rect; break; }
            }
            if (hover != _hoverRect)
            {
                _hoverRect = hover;
                Cursor = hover.IsEmpty ? Cursors.Default : Cursors.Hand;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (!_hoverRect.IsEmpty)
            {
                _hoverRect = RectangleF.Empty;
                Cursor = Cursors.Default;
                Invalidate();
            }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                foreach (var (rect, view) in BuildRects())
                {
                    if (rect.Contains(e.Location))
                    {
                        ViewSelected?.Invoke(view);
                        return;
                    }
                }
            }
            base.OnMouseClick(e);
        }
    }

    internal sealed class PulseStatusBar : PulseControlBase
    {
        private string _leftText = string.Empty;
        private string _rightText = "Версия 1.3.0 · Core 1.3.0";

        public PulseStatusBar()
        {
            Height = 32;
            Dock = DockStyle.Bottom;
        }

        public void SetText(string left, string? right = null)
        {
            _leftText = left ?? string.Empty;
            if (right != null)
                _rightText = right;
            Invalidate();
        }

        public void SetThemeColors()
        {
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var p = P;
            var g = e.Graphics;
            PulseDraw.Setup(g);
            using (var bg = new SolidBrush(p.Panel))
                g.FillRectangle(bg, ClientRectangle);
            using (var border = new Pen(p.Border))
                g.DrawLine(border, 0, 0, Width, 0);
            var font = PulseTheme.Text(8.4f);
            PulseDraw.Text(g, _leftText, font, p.Muted, new RectangleF(20, 0, Math.Max(80, Width - 300), Height), StringAlignment.Near);
            PulseDraw.Text(g, _rightText, font, p.Muted, new RectangleF(Width - 300, 0, 282, Height), StringAlignment.Far);
        }
    }

    internal static class PulseMenu
    {
        public static ContextMenuStrip Create()
        {
            var p = PulseTheme.P;
            var menu = new ContextMenuStrip
            {
                BackColor = p.Popup,
                ForeColor = p.Text,
                ShowImageMargin = false,
                ShowCheckMargin = false,
                Padding = new Padding(5),
                Renderer = new ToolStripProfessionalRenderer(new PulseMenuColorTable(p))
                {
                    RoundedEdges = false
                }
            };
            return menu;
        }

        public static ToolStripMenuItem Item(string text, Action click)
        {
            var p = PulseTheme.P;
            var item = new ToolStripMenuItem(text)
            {
                ForeColor = p.Text2,
                BackColor = Color.Transparent,
                Padding = new Padding(6, 5, 12, 5),
                Font = PulseTheme.SmallBold
            };
            item.Click += (_, _) => click();
            return item;
        }

        private sealed class PulseMenuColorTable : ProfessionalColorTable
        {
            private readonly PulsePalette _p;
            public PulseMenuColorTable(PulsePalette palette) { _p = palette; UseSystemColors = false; }
            public override Color ToolStripDropDownBackground => _p.Popup;
            public override Color ImageMarginGradientBegin => _p.Popup;
            public override Color ImageMarginGradientMiddle => _p.Popup;
            public override Color ImageMarginGradientEnd => _p.Popup;
            public override Color MenuBorder => _p.BorderStrong;
            public override Color MenuItemBorder => _p.Border;
            public override Color MenuItemSelected => PulseTheme.Soft(_p.Brand, _p.IsDark ? 42 : 26);
            public override Color MenuItemSelectedGradientBegin => PulseTheme.Soft(_p.Brand, _p.IsDark ? 42 : 26);
            public override Color MenuItemSelectedGradientEnd => PulseTheme.Soft(_p.Brand, _p.IsDark ? 42 : 26);
            public override Color MenuItemPressedGradientBegin => _p.CardHover;
            public override Color MenuItemPressedGradientMiddle => _p.CardHover;
            public override Color MenuItemPressedGradientEnd => _p.CardHover;
            public override Color SeparatorDark => _p.Border;
            public override Color SeparatorLight => _p.Border;
        }
    }
}
