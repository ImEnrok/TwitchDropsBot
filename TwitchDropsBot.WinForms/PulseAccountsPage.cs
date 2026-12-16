using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using TwitchDropsBot.Core.Platform.Shared.Bots;

namespace TwitchDropsBot.WinForms
{
    internal sealed class PulseAccountsPage : ScrollableControl
    {
        private sealed class Row
        {
            public string Login = string.Empty;
            public string Id = string.Empty;
            public bool Active;
            public PulseAccountVm? Vm;
            public RectangleF Rect;
            public RectangleF JournalButton;
            public RectangleF ReloginButton;
            public RectangleF RemoveButton;
        }

        private List<PulseAccountVm> _active = new();
        private List<string> _configuredLogins = new();
        private List<string> _favouriteGames = new();
        private RectangleF _addRect;
        private RectangleF _editFavRect;
        private RectangleF _listRect;
        private RectangleF _favRect;
        private List<Row> _rows = new();
        private string _hoverKey = string.Empty;
        private float _contentHeight;

        public event Action? AddRequested;
        public event Action<string>? JournalRequested;
        public event Action<string>? ReloginRequested;
        public event Action<string>? RemoveRequested;
        public event Action? EditFavoritesRequested;

        public PulseAccountsPage()
        {
            Dock = DockStyle.Fill;
            AutoScroll = true;
            BackColor = PulseTheme.P.Window;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Font = PulseTheme.Body;
        }

        private static PulsePalette P => PulseTheme.P;

        public void SetData(IReadOnlyList<PulseAccountVm> activeAccounts, IReadOnlyList<string> configuredLogins, IReadOnlyList<string> favouriteGames)
        {
            _active = activeAccounts?.ToList() ?? new List<PulseAccountVm>();
            _configuredLogins = configuredLogins?.Where(l => !string.IsNullOrWhiteSpace(l)).Distinct(StringComparer.OrdinalIgnoreCase).ToList() ?? new List<string>();
            _favouriteGames = favouriteGames?.Where(g => !string.IsNullOrWhiteSpace(g)).ToList() ?? new List<string>();
            RebuildLayout();
        }

        public void ApplyTheme()
        {
            RebuildLayout();
        }

        private void RebuildLayout()
        {
            if (IsDisposed || Disposing || Width <= 0 || Height <= 0) return;
            try
            {
                using var g = CreateGraphics();
                float left = 20f, right = Math.Max(360f, ClientSize.Width - 22f), w = right - left;
                var addLabel = PulseText.T("accounts.add");
                float aw = Math.Max(200f, 16f + 16f + 8f + g.MeasureString(addLabel, PulseTheme.SmallBold).Width + 26f);
                _addRect = new RectangleF(right - aw, 14f, aw, 38f);

                _rows.Clear();
                var logins = _configuredLogins.Concat(_active.Select(a => a.Login)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                float y = 68f;
                _listRect = new RectangleF(left, y, w, Math.Max(78f, logins.Count * 78f + 2f));
                float ry = y + 1f;
                foreach (var login in logins)
                {
                    var vm = _active.FirstOrDefault(a => string.Equals(a.Login, login, StringComparison.OrdinalIgnoreCase));
                    var row = new Row
                    {
                        Login = login,
                        Id = vm?.Id ?? string.Empty,
                        Active = vm != null,
                        Vm = vm,
                        Rect = new RectangleF(left + 1, ry, w - 2, 78f)
                    };
                    float bx = row.Rect.Right - 16f;
                    var removeLabel = PulseText.T("accounts.action.remove");
                    float removeW = g.MeasureString(removeLabel, PulseTheme.Text(8.4f, FontStyle.Bold)).Width + 20f;
                    row.RemoveButton = new RectangleF(bx - removeW, ry + 22f, removeW, 34f);
                    bx = row.RemoveButton.X - 8f;
                    var reloginLabel = PulseText.T("accounts.action.relogin");
                    float reloginW = g.MeasureString(reloginLabel, PulseTheme.Text(8.4f, FontStyle.Bold)).Width + 40f;
                    row.ReloginButton = new RectangleF(bx - reloginW, ry + 22f, reloginW, 34f);
                    bx = row.ReloginButton.X - 8f;
                    var journalLabel = PulseText.T("accounts.action.journal");
                    float journalW = 38f + g.MeasureString(journalLabel, PulseTheme.Text(8.4f, FontStyle.Bold)).Width + 16f;
                    row.JournalButton = new RectangleF(bx - journalW, ry + 22f, journalW, 34f);
                    _rows.Add(row);
                    ry += 78f;
                }

                float favTop = _listRect.Bottom + 12f;
                float favH = 176f;
                _favRect = new RectangleF(left, favTop, w, favH);
                var editLabel = PulseText.T("accounts.fav.change");
                float ew = Math.Max(108f, g.MeasureString(editLabel, PulseTheme.SmallBold).Width + 28f);
                _editFavRect = new RectangleF(right - 16f - ew, favTop + 14f, ew, 36f);
                _contentHeight = Math.Max(Height - 4f, _favRect.Bottom + 18f);
                var min = new Size(0, (int)Math.Ceiling(_contentHeight));
                if (AutoScrollMinSize != min)
                    AutoScrollMinSize = min;
                Invalidate();
            }
            catch
            {
            }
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
            if (_contentHeight <= 0) RebuildLayout();
            var state = g.Save();
            g.TranslateTransform(0, AutoScrollPosition.Y);
            g.SetClip(new RectangleF(0, -AutoScrollPosition.Y, ClientSize.Width, ClientSize.Height), CombineMode.Replace);

            float left = 20f, right = Math.Max(400f, ClientSize.Width - 22f), w = right - left;
            PulseDraw.Text(g, PulseText.T("accounts.title"), PulseTheme.H1, p.Text, new RectangleF(left, 12, 360, 32), StringAlignment.Near);
            int activeCount = _rows.Count(r => r.Active);
            PulseDraw.Text(g, PulseText.T("accounts.sub", _rows.Count, activeCount), PulseTheme.Text(9.2f), p.Text2, new RectangleF(left, 39, 760, 22), StringAlignment.Near);

            bool addHover = _hoverKey == "add";
            PulseDraw.FillRound(g, _addRect, 11f, addHover ? PulseTheme.Mix(p.Amber, Color.White, p.IsDark ? 0.08f : 0.05f) : p.Amber);
            PulseIcons.Draw(g, PulseIcon.Plus, new RectangleF(_addRect.X + 15, _addRect.Y + 11, 16, 16), Color.FromArgb(0x1A, 0x12, 0x06), 2f);
            PulseDraw.Text(g, PulseText.T("accounts.add"), PulseTheme.SmallBold, Color.FromArgb(0x1A, 0x12, 0x06), new RectangleF(_addRect.X + 39, _addRect.Y, _addRect.Width - 46, _addRect.Height), StringAlignment.Near);

            PulseDraw.FillStrokeRound(g, _listRect, 14f, p.Card, p.Border);
            foreach (var row in _rows)
            {
                bool rowHover = _hoverKey.StartsWith("acct-row:" + row.Login + ":", StringComparison.Ordinal);
                if (rowHover)
                    PulseDraw.FillRound(g, RectangleF.Inflate(row.Rect, -2, -1), 10f, PulseTheme.Soft(p.Text, p.IsDark ? 10 : 6));

                var av = new RectangleF(row.Rect.X + 16f, row.Rect.Y + 17f, 44f, 44f);
                bool alt = _rows.IndexOf(row) % 2 == 1;
                if (alt)
                    PulseDraw.ImageTile(g, av, row.Vm?.AvatarUrl, this, Initials(row.Login), Color.FromArgb(0xF6, 0xB2, 0x4A), Color.FromArgb(0x9A, 0x5A, 0x12), Color.FromArgb(0x20, 0x14, 0x05), 12f);
                else
                    PulseDraw.ImageTile(g, av, row.Vm?.AvatarUrl, this, Initials(row.Login), Color.FromArgb(0x8B, 0x6C, 0xF0), Color.FromArgb(0x4D, 0x2E, 0x9B), Color.White, 12f);

                float tx = av.Right + 14f;
                var loginFont = PulseTheme.Display(10.5f, FontStyle.Bold);
                var loginSize = g.MeasureString(row.Login, loginFont);
                PulseDraw.Text(g, row.Login, loginFont, p.Text, new RectangleF(tx, row.Rect.Y + 16, loginSize.Width + 4, 24), StringAlignment.Near);
                if (row.Active)
                {
                    var chipLabel = PulseText.T("accounts.session.active");
                    float cw = g.MeasureString(chipLabel, PulseTheme.SmallBold).Width + 24f;
                    PulseDraw.Chip(g, new RectangleF(tx + loginSize.Width + 10, row.Rect.Y + 16, cw, 24), chipLabel, p.Success, p.Success, false);
                }
                else
                {
                    var chipLabel = PulseText.T("accounts.session.unknown");
                    float cw = g.MeasureString(chipLabel, PulseTheme.SmallBold).Width + 24f;
                    PulseDraw.Chip(g, new RectangleF(tx + loginSize.Width + 10, row.Rect.Y + 16, cw, 24), chipLabel, p.Muted, p.Text2, false);
                }
                var sub = BuildRowSubtitle(row);
                PulseDraw.Text(g, sub, PulseTheme.Text(8.8f), p.Text2, new RectangleF(tx, row.Rect.Y + 44, Math.Max(80, row.JournalButton.X - tx - 10), 20), StringAlignment.Near);

                DrawRowButton(g, row.JournalButton, PulseText.T("accounts.action.journal"), PulseIcon.Doc, row.Active ? p.Text2 : p.Muted, "acct-row:" + row.Login + ":journal");
                DrawRowButton(g, row.ReloginButton, PulseText.T("accounts.action.relogin"), PulseIcon.None, p.Text2, "acct-row:" + row.Login + ":relogin");
                bool removeHover = _hoverKey == "acct-row:" + row.Login + ":remove";
                PulseDraw.FillStrokeRound(g, row.RemoveButton, 9f, removeHover ? PulseTheme.Soft(p.Error, p.IsDark ? 32 : 22) : Color.Transparent, removeHover ? PulseTheme.Soft(p.Error, 74) : Color.Transparent);
                PulseDraw.Text(g, PulseText.T("accounts.action.remove"), PulseTheme.Text(8.4f, FontStyle.Bold), removeHover ? p.Error : p.Error, row.RemoveButton, StringAlignment.Center);

                if (!ReferenceEquals(row, _rows[^1]))
                {
                    using var sep = new Pen(p.Border);
                    g.DrawLine(sep, row.Rect.X + 1, row.Rect.Bottom, row.Rect.Right - 1, row.Rect.Bottom);
                }
            }

            // favourite games panel
            PulseDraw.FillStrokeRound(g, _favRect, 14f, p.Card, p.Border);
            PulseDraw.Text(g, PulseText.T("accounts.fav.title"), PulseTheme.SmallBold, p.Text, new RectangleF(_favRect.X + 16, _favRect.Y + 14, _favRect.Width - 160, 24), StringAlignment.Near);
            PulseDraw.Text(g, PulseText.T("accounts.fav.sub"), PulseTheme.Text(8.6f), p.Text2, new RectangleF(_favRect.X + 16, _favRect.Y + 39, _favRect.Width - 32, 36), StringAlignment.Near, wrap: true);
            bool editHover = _hoverKey == "editFav";
            PulseDraw.FillStrokeRound(g, _editFavRect, 10f, editHover ? p.CardHover : (p.IsDark ? PulseTheme.Soft(Color.White, 8) : Color.Transparent), editHover ? p.BorderStrong : p.Border);
            PulseDraw.Text(g, PulseText.T("accounts.fav.change"), PulseTheme.SmallBold, p.Text2, _editFavRect, StringAlignment.Center);

            float chipX = _favRect.X + 16f;
            float chipY = _favRect.Y + 86f;
            if (_favouriteGames.Count == 0)
            {
                PulseDraw.Text(g, PulseText.T("accounts.fav.empty"), PulseTheme.Text(8.8f), p.Muted, new RectangleF(chipX, chipY, _favRect.Width - 32, 26), StringAlignment.Near);
            }
            else
            {
                foreach (var game in _favouriteGames)
                {
                    float cw = g.MeasureString(game, PulseTheme.SmallBold).Width + 26f;
                    if (chipX + cw > _favRect.Right - 16f)
                    {
                        chipX = _favRect.X + 16f;
                        chipY += 34f;
                    }
                    if (chipY + 28 > _favRect.Bottom)
                        break;
                    var chipRect = new RectangleF(chipX, chipY, cw, 28f);
                    PulseDraw.Chip(g, chipRect, game, p.BrandText, p.Brand, false);
                    chipX += cw + 7f;
                }
            }
            g.Restore(state);
        }

        private void DrawRowButton(Graphics g, RectangleF rect, string label, PulseIcon? icon, Color fg, string key)
        {
            var p = P;
            bool hover = _hoverKey == key;
            PulseDraw.FillStrokeRound(g, rect, 10f, hover ? p.CardHover : (p.IsDark ? PulseTheme.Soft(Color.White, 8) : Color.Transparent), hover ? p.BorderStrong : p.Border);
            var color = hover ? p.Text : fg;
            if (icon.HasValue)
            {
                PulseIcons.Draw(g, icon.Value, new RectangleF(rect.X + 12, rect.Y + 10, 14, 14), color, 1.7f);
                PulseDraw.Text(g, label, PulseTheme.Text(8.4f, FontStyle.Bold), color, new RectangleF(rect.X + 32, rect.Y, rect.Width - 38, rect.Height), StringAlignment.Near);
            }
            else
            {
                PulseDraw.Text(g, label, PulseTheme.Text(8.4f, FontStyle.Bold), color, rect, StringAlignment.Center);
            }
        }

        private string BuildRowSubtitle(Row row)
        {
            if (!row.Active || row.Vm == null)
                return PulseText.T("accounts.status.other", PulseText.T("accounts.session.unknown"));
            var vm = row.Vm;
            if (vm.Status == BotStatus.Watching && vm.CurrentMinutes.HasValue && vm.RequiredMinutes.HasValue && vm.RequiredMinutes.Value > 0)
                return PulseText.T("accounts.status.watching", vm.GameName, string.IsNullOrWhiteSpace(vm.CampaignName) ? vm.DropNameOrGame() : vm.CampaignName, vm.CurrentMinutes.Value, vm.RequiredMinutes.Value);
            var status = vm.Status switch
            {
                BotStatus.Seeking => PulseText.T("status.seeking"),
                BotStatus.Paused => PulseText.T("status.paused"),
                BotStatus.Error => PulseText.T("status.error"),
                BotStatus.AuthRequired => PulseText.T("status.auth"),
                BotStatus.Idle => PulseText.T("status.idle"),
                _ => PulseText.T("status.watching")
            };
            return PulseText.T("accounts.status.other", status);
        }

        private static string Initials(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "?";
            var clean = text.Trim();
            if (clean.StartsWith("im_", StringComparison.OrdinalIgnoreCase) && clean.Length > 3) clean = clean[3..];
            if (clean.Length >= 2) return char.ToUpperInvariant(clean[0]).ToString() + char.ToUpperInvariant(clean[1]);
            return char.ToUpperInvariant(clean[0]).ToString();
        }

        private string? HitTest(Point pt)
        {
            if (_addRect.Contains(pt)) return "add";
            if (_editFavRect.Contains(pt)) return "editFav";
            foreach (var row in _rows)
            {
                if (row.JournalButton.Contains(pt)) return "acct-row:" + row.Login + ":journal";
                if (row.ReloginButton.Contains(pt)) return "acct-row:" + row.Login + ":relogin";
                if (row.RemoveButton.Contains(pt)) return "acct-row:" + row.Login + ":remove";
            }
            return null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            var pt = new Point(e.X - AutoScrollPosition.X, e.Y - AutoScrollPosition.Y);
            var hit = HitTest(pt);
            if (!string.Equals(hit, _hoverKey, StringComparison.Ordinal))
            {
                _hoverKey = hit ?? string.Empty;
                Cursor = hit != null ? Cursors.Hand : Cursors.Default;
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
                var pt = new Point(e.X - AutoScrollPosition.X, e.Y - AutoScrollPosition.Y);
                var hit = HitTest(pt);
                if (hit == "add") { AddRequested?.Invoke(); return; }
                if (hit == "editFav") { EditFavoritesRequested?.Invoke(); return; }
                if (hit != null && hit.StartsWith("acct-row:", StringComparison.Ordinal))
                {
                    var rest = hit[9..];
                    int idx = rest.LastIndexOf(':');
                    if (idx > 0)
                    {
                        var login = rest[..idx];
                        var action = rest[(idx + 1)..];
                        if (action == "journal") JournalRequested?.Invoke(login);
                        else if (action == "relogin") ReloginRequested?.Invoke(login);
                        else if (action == "remove") RemoveRequested?.Invoke(login);
                        return;
                    }
                }
            }
            base.OnMouseClick(e);
        }
    }

    internal static class PulseAccountVmExtensions
    {
        public static string DropNameOrGame(this PulseAccountVm vm)
        {
            return string.IsNullOrWhiteSpace(vm.GameName) ? vm.RewardName : vm.GameName;
        }
    }
}
