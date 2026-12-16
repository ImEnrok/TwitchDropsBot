using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using TwitchDropsBot.Core.Platform.Shared.Services;

namespace TwitchDropsBot.WinForms
{
    internal sealed class PulseRewardsPage : ScrollableControl
    {
        private List<RewardHistoryEntry> _entries = new();
        private int _inventoryCount;
        private RectangleF _exportRect;
        private RectangleF _infoRect;
        private RectangleF _tableRect;
        private float _contentHeight;
        private string _hoverKey = string.Empty;

        public event Action? ExportRequested;

        public PulseRewardsPage()
        {
            Dock = DockStyle.Fill;
            AutoScroll = true;
            BackColor = PulseTheme.P.Window;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Font = PulseTheme.Body;
        }

        private static PulsePalette P => PulseTheme.P;

        public void SetData(IReadOnlyList<RewardHistoryEntry> entries, int inventoryCount)
        {
            _entries = entries?.OrderByDescending(e => e.TimestampUtc).ToList() ?? new List<RewardHistoryEntry>();
            _inventoryCount = inventoryCount;
            RebuildLayout();
        }

        public void ApplyTheme()
        {
            RebuildLayout();
        }

        private static (float XDate, float XAcc, float XGame, float XReward, float XCode, float XStatus, float RewardW) Columns(float left, float right)
        {
            float w = right - left;
            float rewardW = Math.Max(170f, w - 172f - 142f - 152f - 110f - 110f - 32f);
            float xDate = left + 16f;
            float xAcc = xDate + 172f;
            float xGame = xAcc + 142f;
            float xReward = xGame + 152f;
            float xCode = xReward + rewardW + 8f;
            float xStatus = right - 16f - 110f;
            return (xDate, xAcc, xGame, xReward, xCode, xStatus, rewardW);
        }

        private void RebuildLayout()
        {
            if (IsDisposed || Disposing || Width <= 0 || Height <= 0) return;
            try
            {
                using var g = CreateGraphics();
                float left = 20f, right = Math.Max(400f, ClientSize.Width - 22f), w = right - left;
                var exportLabel = PulseText.T("rewards.export");
                float ew = Math.Max(190f, 16f + 16f + 8f + g.MeasureString(exportLabel, PulseTheme.SmallBold).Width + 26f);
                _exportRect = new RectangleF(right - ew, 14f, ew, 38f);
                _infoRect = new RectangleF(left, 150f, w, 76f);
                float tableY = 240f;
                float tableH = Math.Max(130f, _entries.Count == 0 ? 130f : _entries.Count * 54f + 44f);
                _tableRect = new RectangleF(left, tableY, w, tableH);
                _contentHeight = Math.Max(Height - 4f, _tableRect.Bottom + 20f);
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

            PulseDraw.Text(g, PulseText.T("rewards.title"), PulseTheme.H1, p.Text, new RectangleF(left, 12, 360, 32), StringAlignment.Near);
            PulseDraw.Text(g, PulseText.T("rewards.sub"), PulseTheme.Text(9.2f), p.Text2, new RectangleF(left, 39, 650, 22), StringAlignment.Near);

            bool hover = _hoverKey == "export";
            PulseDraw.FillRound(g, _exportRect, 11f, hover ? PulseTheme.Mix(p.Amber, Color.White, p.IsDark ? 0.08f : 0.05f) : p.Amber);
            PulseIcons.Draw(g, PulseIcon.Download, new RectangleF(_exportRect.X + 16, _exportRect.Y + 11, 16, 16), Color.FromArgb(0x1A, 0x12, 0x06), 1.9f);
            PulseDraw.Text(g, PulseText.T("rewards.export"), PulseTheme.SmallBold, Color.FromArgb(0x1A, 0x12, 0x06), new RectangleF(_exportRect.X + 41, _exportRect.Y, _exportRect.Width - 48, _exportRect.Height), StringAlignment.Near);

            // stats
            int codes = _entries.Count(e => !string.IsNullOrWhiteSpace(e.Code));
            var stats = new (string Label, int Value)[]
            {
                (PulseText.T("rewards.stat.local"), _entries.Count),
                (PulseText.T("rewards.stat.codes"), codes),
                (PulseText.T("rewards.stat.inventory"), _inventoryCount)
            };
            float gap = 12f;
            float cw = (w - gap * 2) / 3f;
            for (int i = 0; i < 3; i++)
            {
                var r = new RectangleF(left + i * (cw + gap), 66f, cw, 74f);
                PulseDraw.FillStrokeRound(g, r, 14f, p.Card, p.Border);
                PulseDraw.Text(g, stats[i].Label.ToUpperInvariant(), PulseTheme.Micro, p.Muted, new RectangleF(r.X + 16, r.Y + 11, r.Width - 32, 18), StringAlignment.Near);
                PulseDraw.Text(g, stats[i].Value.ToString(), PulseTheme.Display(16f, FontStyle.Bold), p.Text, new RectangleF(r.X + 16, r.Y + 32, r.Width - 32, 30), StringAlignment.Near);
            }

            // info note
            _infoRect = new RectangleF(left, 152f, w, 76f);
            PulseDraw.FillStrokeRound(g, _infoRect, 12f, p.IsDark ? PulseTheme.Soft(Color.White, 8) : PulseTheme.Soft(p.Blue, 10), p.Border);
            PulseIcons.Draw(g, PulseIcon.Info, new RectangleF(_infoRect.X + 14, _infoRect.Y + 16, 16, 16), p.BrandText, 1.7f);
            PulseDraw.Text(g, PulseText.T("rewards.info"), PulseTheme.Text(8.6f), p.Text2, new RectangleF(_infoRect.X + 40, _infoRect.Y + 10, _infoRect.Width - 56, _infoRect.Height - 20), StringAlignment.Near, wrap: true);

            // table
            float tableY = 242f;
            float tableH = Math.Max(130f, _entries.Count == 0 ? 130f : _entries.Count * 54f + 44f);
            _tableRect = new RectangleF(left, tableY, w, tableH);
            PulseDraw.FillStrokeRound(g, _tableRect, 14f, p.Card, p.Border);

            var cols = Columns(left, right);
            var headFont = PulseTheme.Text(7.8f, FontStyle.Bold);
            var headColor = p.Muted;
            PulseDraw.Text(g, PulseText.T("rewards.col.date").ToUpperInvariant(), headFont, headColor, new RectangleF(cols.XDate, tableY + 10, 170, 26), StringAlignment.Near);
            PulseDraw.Text(g, PulseText.T("rewards.col.account").ToUpperInvariant(), headFont, headColor, new RectangleF(cols.XAcc, tableY + 10, 140, 26), StringAlignment.Near);
            PulseDraw.Text(g, PulseText.T("rewards.col.game").ToUpperInvariant(), headFont, headColor, new RectangleF(cols.XGame, tableY + 10, 150, 26), StringAlignment.Near);
            PulseDraw.Text(g, PulseText.T("rewards.col.reward").ToUpperInvariant(), headFont, headColor, new RectangleF(cols.XReward, tableY + 10, 220, 26), StringAlignment.Near);
            PulseDraw.Text(g, PulseText.T("rewards.col.code").ToUpperInvariant(), headFont, headColor, new RectangleF(cols.XCode, tableY + 10, 104, 26), StringAlignment.Near);
            PulseDraw.Text(g, PulseText.T("rewards.col.status").ToUpperInvariant(), headFont, headColor, new RectangleF(cols.XStatus, tableY + 10, 100, 26), StringAlignment.Near);
            using (var sep = new Pen(p.Border))
                g.DrawLine(sep, left + 1, tableY + 42, right - 1, tableY + 42);

            if (_entries.Count == 0)
            {
                PulseDraw.Text(g, PulseText.T("rewards.empty"), PulseTheme.Text(9.2f), p.Muted, new RectangleF(left + 20, tableY + 56, w - 40, 52), StringAlignment.Center, wrap: true);
            }
            else
            {
                float y = tableY + 44f;
                for (int idx = 0; idx < _entries.Count; idx++)
                {
                    var entry = _entries[idx];
                    var row = new RectangleF(left + 1, y, w - 2, 54f);
                    var date = entry.TimestampUtc.ToLocalTime().ToString("dd.MM.yyyy · HH:mm");
                    PulseDraw.Text(g, date, PulseTheme.Text(8.8f), p.Text2, new RectangleF(cols.XDate, row.Y, 168, row.Height), StringAlignment.Near);
                    PulseDraw.Text(g, entry.Login, PulseTheme.SmallBold, p.Text, new RectangleF(cols.XAcc, row.Y, 138, row.Height), StringAlignment.Near);
                    PulseDraw.Text(g, entry.GameName, PulseTheme.Text(8.8f), p.Text2, new RectangleF(cols.XGame, row.Y, 148, row.Height), StringAlignment.Near);

                    var thumb = new RectangleF(cols.XReward, row.Y + 13, 28, 28);
                    PulseDraw.ImageTile(g, thumb, entry.ImageUrl, this, "★", p.Brand, p.Brand, Color.White, 7f);
                    PulseDraw.Text(g, entry.ItemName, PulseTheme.SmallBold, p.Text, new RectangleF(cols.XReward + 36, row.Y, Math.Max(60, cols.RewardW - 42), row.Height), StringAlignment.Near);

                    var code = string.IsNullOrWhiteSpace(entry.Code) ? PulseText.T("rewards.no.code") : entry.Code;
                    PulseDraw.Text(g, code, PulseTheme.Mono(8.3f), string.IsNullOrWhiteSpace(entry.Code) ? p.Muted : p.BrandText, new RectangleF(cols.XCode, row.Y, 104, row.Height), StringAlignment.Near);
                    var chipRect = new RectangleF(cols.XStatus, row.Y + 14, 96, 26);
                    PulseDraw.Chip(g, chipRect, PulseText.T("rewards.claimed"), p.Success, p.Success, false);
                    using (var sep = new Pen(p.Border))
                    {
                        if (idx < _entries.Count - 1)
                            g.DrawLine(sep, left + 1, row.Bottom, right - 1, row.Bottom);
                    }
                    y += 54f;
                }
            }
            g.Restore(state);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            var pt = new Point(e.X - AutoScrollPosition.X, e.Y - AutoScrollPosition.Y);
            string key = _exportRect.Contains(pt) ? "export" : string.Empty;
            if (!string.Equals(key, _hoverKey, StringComparison.Ordinal))
            {
                _hoverKey = key;
                Cursor = key == "export" ? Cursors.Hand : Cursors.Default;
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
                if (_exportRect.Contains(pt))
                {
                    ExportRequested?.Invoke();
                    return;
                }
            }
            base.OnMouseClick(e);
        }
    }
}
