using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using TwitchDropsBot.Core.Platform.Shared.Settings;

namespace TwitchDropsBot.WinForms
{
    /// <summary>
    /// Modern editor for the global favourite games list. Order is significant: the bot tries
    /// favourite games from top to bottom when auto-seeding campaigns.
    /// </summary>
    internal sealed class PulseFavoritesDialog : Form
    {
        private const int RowHeight = 46;
        private readonly SettingsManager _settingsManager;
        private readonly List<string> _games;
        private readonly TextBox _inputBox;
        private RectangleF _listPanel;
        private RectangleF _listViewport;
        private RectangleF _inputRect;
        private RectangleF _addRect;
        private RectangleF _doneRect;
        private int _scroll;
        private int _maxScroll;
        private string _hoverKey = string.Empty;
        private string _status = string.Empty;

        public PulseFavoritesDialog(SettingsManager settingsManager)
        {
            _settingsManager = settingsManager ?? throw new ArgumentNullException(nameof(settingsManager));
            _games = settingsManager.Read().FavouriteGames?.Where(g => !string.IsNullOrWhiteSpace(g)).Select(g => g.Trim()).ToList() ?? new List<string>();

            Text = PulseText.T("fav.title");
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(640, 630);
            BackColor = PulseTheme.P.Window;
            ForeColor = PulseTheme.P.Text;
            Font = PulseTheme.Body;
            DoubleBuffered = true;
            KeyPreview = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

            _inputBox = new TextBox
            {
                BorderStyle = BorderStyle.None,
                AutoSize = false,
                Height = 24,
                Font = PulseTheme.Text(9.4f),
                ForeColor = PulseTheme.P.Text,
                BackColor = PulseTheme.P.InputBg,
                PlaceholderText = PulseText.T("fav.placeholder")
            };
            _inputBox.KeyDown += (_, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    e.Handled = true;
                    AddGame();
                }
                else if (e.KeyCode == Keys.Escape)
                {
                    Close();
                }
            };
            Controls.Add(_inputBox);
        }

        private static PulsePalette P => PulseTheme.P;

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            try
            {
                ThemeManager.Apply(this);
            }
            catch
            {
            }
            BackColor = PulseTheme.P.Window;
            ForeColor = PulseTheme.P.Text;
            _inputBox.BorderStyle = BorderStyle.None;
            _inputBox.BackColor = PulseTheme.P.InputBg;
            _inputBox.ForeColor = PulseTheme.P.Text;
            _inputBox.Font = PulseTheme.Text(9.4f);
            _inputBox.PlaceholderText = PulseText.T("fav.placeholder");
            PositionInput();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _inputBox.Focus();
        }

        private void PositionInput()
        {
            var w = Math.Max(100, (int)_inputRect.Width - 20);
            _inputBox.SetBounds((int)_inputRect.X + 10, (int)_inputRect.Y + 8, w, 24);
        }

        private void BuildLayout(Graphics g)
        {
            float left = 22f, right = ClientSize.Width - 22f, w = right - left;
            _listPanel = new RectangleF(left, 94f, w, 396f);
            _listViewport = new RectangleF(_listPanel.X + 4f, _listPanel.Y + 6f, _listPanel.Width - 10f, _listPanel.Height - 12f);
            _inputRect = new RectangleF(left, 506f, w - 176f, 40f);
            _addRect = new RectangleF(_inputRect.Right + 10f, 506f, 166f, 40f);
            _doneRect = new RectangleF(right - 116f, 566f, 116f, 38f);
            float contentH = _games.Count * RowHeight;
            _maxScroll = Math.Max(0, (int)Math.Ceiling(contentH - _listViewport.Height));
            _scroll = Math.Clamp(_scroll, 0, _maxScroll);
            PositionInput();
        }

        private void AddGame()
        {
            var text = _inputBox.Text?.Trim() ?? string.Empty;
            if (text.Length == 0)
                return;
            if (_games.Any(g => string.Equals(g, text, StringComparison.OrdinalIgnoreCase)))
            {
                _status = PulseText.T("fav.exists");
                Invalidate();
                _inputBox.SelectAll();
                return;
            }
            _games.Add(text);
            Persist();
            _inputBox.Clear();
            _scroll = _maxScroll = 0; // will be recomputed on next paint
            _scroll = 999999; // clamp to bottom in Paint/Layout
            _status = PulseText.T("fav.added");
            Invalidate();
        }

        private void Persist()
        {
            try
            {
                _settingsManager.Update(settings =>
                {
                    settings.FavouriteGames = new List<string>(_games);
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, PulseText.T("fav.saveFailed") + " " + ex.Message, PulseText.T("fav.title"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void MoveGame(int index, int delta)
        {
            int target = index + delta;
            if (index < 0 || index >= _games.Count || target < 0 || target >= _games.Count)
                return;
            (_games[index], _games[target]) = (_games[target], _games[index]);
            Persist();
            _status = string.Empty;
            Invalidate();
        }

        private void RemoveGame(int index)
        {
            if (index < 0 || index >= _games.Count)
                return;
            _games.RemoveAt(index);
            Persist();
            _status = PulseText.T("fav.removed");
            Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            using var bg = new SolidBrush(PursuitBg());
            e.Graphics.FillRectangle(bg, ClientRectangle);
        }

        private static Color PursuitBg() => PulseTheme.P.Window;

        protected override void OnPaint(PaintEventArgs e)
        {
            var p = P;
            var g = e.Graphics;
            PulseDraw.Setup(g);
            using (var bg = new SolidBrush(p.Window))
                g.FillRectangle(bg, ClientRectangle);
            BuildLayout(g);

            PulseDraw.Text(g, PulseText.T("fav.title"), PulseTheme.H1, p.Text, new RectangleF(22, 16, 420, 34), StringAlignment.Near);
            PulseDraw.Text(g, PulseText.T("fav.sub"), PulseTheme.Text(9.2f), p.Text2, new RectangleF(22, 51, 596, 22), StringAlignment.Near);
            var countText = PulseText.T("fav.count", _games.Count);
            var countW = g.MeasureString(countText, PulseTheme.SmallBold).Width + 30f;
            PulseDraw.Chip(g, new RectangleF(ClientSize.Width - 22 - countW, 20, countW, 28), countText, p.BrandText, p.Brand, false);

            // list
            PulseDraw.FillStrokeRound(g, _listPanel, 16f, p.Card, p.Border);
            if (_games.Count == 0)
            {
                PulseDraw.Text(g, PulseText.T("fav.empty"), PulseTheme.Text(9.2f), p.Muted,
                    new RectangleF(_listPanel.X + 24, _listPanel.Y + 120, _listPanel.Width - 48, 80), StringAlignment.Center, wrap: true);
            }
            else
            {
                var clip = g.Save();
                g.SetClip(_listViewport, CombineMode.Intersect);
                for (int i = 0; i < _games.Count; i++)
                {
                    float rowY = _listViewport.Y + i * RowHeight - _scroll;
                    var row = new RectangleF(_listViewport.X + 4, rowY, _listViewport.Width - 8, RowHeight - 4);
                    if (row.Bottom < _listViewport.Top || row.Top > _listViewport.Bottom)
                        continue;
                    if (_hoverKey.StartsWith("row:" + i + ":", StringComparison.Ordinal) || _hoverKey == "row:" + i)
                        PulseDraw.FillRound(g, row, 10f, PulseTheme.Soft(p.Text, p.IsDark ? 12 : 8));
                    PulseDraw.Text(g, (i + 1).ToString("00"), PulseTheme.Mono(8.4f), p.Muted, new RectangleF(row.X + 12, row.Y, 34, row.Height), StringAlignment.Near);
                    PulseDraw.Text(g, _games[i], PulseTheme.Text(9.6f, FontStyle.Bold), p.Text, new RectangleF(row.X + 46, row.Y, row.Width - 46 - 126, row.Height), StringAlignment.Near);

                    float bx = row.Right - 8f;
                    var delRect = new RectangleF(bx - 30, row.Y + 4, 30, 30);
                    bx = delRect.X - 5f;
                    var downRect = new RectangleF(bx - 30, row.Y + 4, 30, 30);
                    bx = downRect.X - 5f;
                    var upRect = new RectangleF(bx - 30, row.Y + 4, 30, 30);

                    bool upAvailable = i > 0;
                    bool downAvailable = i < _games.Count - 1;
                    DrawMiniButton(g, upRect, PulseIcon.ChevronUp, _hoverKey == "up:" + i, upAvailable, false);
                    DrawMiniButton(g, downRect, PulseIcon.Chevron, _hoverKey == "down:" + i, downAvailable, false);
                    DrawMiniButton(g, delRect, PulseIcon.Close, _hoverKey == "del:" + i, true, true);
                    if (i < _games.Count - 1)
                    {
                        using var sep = new Pen(p.Border);
                        g.DrawLine(sep, row.X + 12, row.Bottom + 2, row.Right - 12, row.Bottom + 2);
                    }
                }
                g.Restore(clip);

                if (_maxScroll > 0)
                {
                    float trackX = _listPanel.Right - 9f;
                    float trackY = _listPanel.Y + 10f;
                    float trackH = _listPanel.Height - 20f;
                    PulseDraw.FillRound(g, new RectangleF(trackX, trackY, 4f, trackH), 2f, p.Track);
                    float thumbH = Math.Max(30f, trackH * (_listViewport.Height / Math.Max(1f, _games.Count * RowHeight)));
                    float thumbY = trackY + (trackH - thumbH) * (_maxScroll == 0 ? 0 : _scroll / (float)_maxScroll);
                    PulseDraw.FillRound(g, new RectangleF(trackX, thumbY, 4f, thumbH), 2f, p.BorderStrong);
                }
            }

            // input row
            PulseDraw.FillStrokeRound(g, _inputRect, 11f, p.InputBg, p.Border);
            bool addHover = _hoverKey == "add";
            PulseDraw.FillRound(g, _addRect, 11f, addHover ? PulseTheme.Mix(p.Amber, Color.White, p.IsDark ? 0.08f : 0.05f) : p.Amber);
            PulseIcons.Draw(g, PulseIcon.Plus, new RectangleF(_addRect.X + 24, _addRect.Y + 12, 16, 16), Color.FromArgb(0x1A, 0x12, 0x06), 2f);
            PulseDraw.Text(g, PulseText.T("fav.add"), PulseTheme.SmallBold, Color.FromArgb(0x1A, 0x12, 0x06),
                new RectangleF(_addRect.X + 48, _addRect.Y, _addRect.Width - 60, _addRect.Height), StringAlignment.Near);

            PulseDraw.Text(g, PulseText.T("fav.hint"), PulseTheme.Text(8.4f), p.Muted, new RectangleF(22, 560, 460, 36), StringAlignment.Near);
            if (!string.IsNullOrWhiteSpace(_status))
                PulseDraw.Text(g, _status, PulseTheme.SmallBold, p.BrandText, new RectangleF(22, 594, 460, 24), StringAlignment.Near);

            bool doneHover = _hoverKey == "done";
            PulseDraw.FillStrokeRound(g, _doneRect, 11f, doneHover ? p.CardHover : (p.IsDark ? PulseTheme.Soft(Color.White, 8) : p.Panel), doneHover ? p.BorderStrong : p.Border);
            PulseDraw.Text(g, PulseText.T("fav.done"), PulseTheme.SmallBold, doneHover ? p.Text : p.Text2, _doneRect, StringAlignment.Center);
        }

        private void DrawMiniButton(Graphics g, RectangleF rect, PulseIcon icon, bool hover, bool enabled, bool danger)
        {
            var p = P;
            var bg = hover && enabled ? (danger ? PulseTheme.Soft(p.Error, 34) : p.CardHover) : (p.IsDark ? PulseTheme.Soft(Color.White, 8) : Color.Transparent);
            var border = hover && enabled ? (danger ? PulseTheme.Soft(p.Error, 80) : p.BorderStrong) : p.Border;
            PulseDraw.FillStrokeRound(g, rect, 9f, bg, border);
            var fg = !enabled ? PulseTheme.Soft(p.Text2, 80) : (hover ? (danger ? p.Error : p.Text) : p.Text2);
            PulseIcons.Draw(g, icon, new RectangleF(rect.X + 8, rect.Y + 8, 14, 14), fg, 1.7f);
        }

        private string? HitTest(Point pt)
        {
            if (_addRect.Contains(pt)) return "add";
            if (_doneRect.Contains(pt)) return "done";
            if (_listViewport.Contains(pt))
            {
                for (int i = 0; i < _games.Count; i++)
                {
                    float rowY = _listViewport.Y + i * RowHeight - _scroll;
                    var row = new RectangleF(_listViewport.X + 4, rowY, _listViewport.Width - 8, RowHeight - 4);
                    if (!row.Contains(pt)) continue;
                    float bx = row.Right - 8f;
                    var delRect = new RectangleF(bx - 30, row.Y + 4, 30, 30);
                    bx = delRect.X - 5f;
                    var downRect = new RectangleF(bx - 30, row.Y + 4, 30, 30);
                    bx = downRect.X - 5f;
                    var upRect = new RectangleF(bx - 30, row.Y + 4, 30, 30);
                    if (delRect.Contains(pt)) return "del:" + i;
                    if (downRect.Contains(pt) && i < _games.Count - 1) return "down:" + i;
                    if (upRect.Contains(pt) && i > 0) return "up:" + i;
                    return "row:" + i;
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
                var hit = HitTest(e.Location);
                if (hit == "add")
                {
                    AddGame();
                    _inputBox.Focus();
                    return;
                }
                if (hit == "done")
                {
                    Close();
                    return;
                }
                if (hit != null && hit.Contains(':'))
                {
                    var parts = hit.Split(':');
                    if (parts.Length == 2 && int.TryParse(parts[1], out var idx))
                    {
                        if (parts[0] == "up") MoveGame(idx, -1);
                        else if (parts[0] == "down") MoveGame(idx, 1);
                        else if (parts[0] == "del") RemoveGame(idx);
                        return;
                    }
                }
                if (hit != null && hit.StartsWith("row:", StringComparison.Ordinal))
                {
                    _inputBox.Focus();
                    return;
                }
            }
            base.OnMouseClick(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (_listPanel.Contains(e.Location) && _maxScroll > 0)
            {
                _scroll = Math.Clamp(_scroll - e.Delta * 2 / 3, 0, _maxScroll);
                Invalidate();
                return;
            }
            base.OnMouseWheel(e);
        }
    }
}
