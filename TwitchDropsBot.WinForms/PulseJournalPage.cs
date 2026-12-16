using System.Collections.Concurrent;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Serilog.Events;

namespace TwitchDropsBot.WinForms
{
    internal sealed class PulseJournalPage : PulseControlBase
    {
        private readonly ConcurrentQueue<PulseLogLine> _pending = new();
        private readonly List<PulseLogLine> _all = new();
        private List<string> _logins = new();
        private string _filterLogin = "all";
        private bool _showDebug;
        private int _scroll;
        private int _maxScroll;
        private bool _autoScroll = true;
        private string _hoverKey = string.Empty;
        private RectangleF _copyRect;
        private RectangleF _folderRect;
        private RectangleF _debugRect;
        private RectangleF _logPanelRect;
        private RectangleF _logViewRect;
        private List<(string Login, string Label, RectangleF Rect)> _accountChips = new();
        private List<PulseLogLine> _visible = new();

        public event Action<string>? StatusRequested;
        public event Action? OpenLogsRequested;
        public event Action<bool>? DebugVisibilityChanged;

        public PulseJournalPage()
        {
            Dock = DockStyle.Fill;
            BackColor = PulseTheme.P.Window;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Font = PulseTheme.Body;
        }

        private static PulsePalette P => PulseTheme.P;

        public void SetLogins(IReadOnlyList<string> logins)
        {
            var list = logins?.Where(l => !string.IsNullOrWhiteSpace(l)).Distinct(StringComparer.OrdinalIgnoreCase).ToList() ?? new List<string>();
            if (list.SequenceEqual(_logins, StringComparer.OrdinalIgnoreCase))
                return;
            _logins = list;
            if (_filterLogin != "all" && !_logins.Contains(_filterLogin, StringComparer.OrdinalIgnoreCase))
                _filterLogin = "all";
            Invalidate();
        }

        public void SelectAccount(string? login)
        {
            if (string.IsNullOrWhiteSpace(login))
            {
                _filterLogin = "all";
            }
            else
            {
                _filterLogin = login;
                if (!_logins.Contains(login, StringComparer.OrdinalIgnoreCase))
                    _logins.Add(login);
            }
            _autoScroll = true;
            Invalidate();
        }

        public void SetShowDebug(bool show)
        {
            if (_showDebug == show) return;
            _showDebug = show;
            Invalidate();
        }

        public bool ShowDebug => _showDebug;

        public void Enqueue(string login, string message, LogEventLevel level, DateTime timeLocal)
        {
            var levelText = level switch
            {
                LogEventLevel.Debug or LogEventLevel.Verbose => "DBG",
                LogEventLevel.Warning => "WRN",
                LogEventLevel.Error or LogEventLevel.Fatal => "ERR",
                _ => "INF"
            };
            var clean = (message ?? string.Empty).Replace("\r", " ").TrimEnd();
            if (clean.Length > 500)
                clean = clean[..500];
            _pending.Enqueue(new PulseLogLine { Time = timeLocal, Login = login ?? "account", Level = levelText, Message = clean });
        }

        public void FlushPending()
        {
            bool added = false;
            while (_pending.TryDequeue(out var line))
            {
                _all.Add(line);
                added = true;
            }
            if (!added)
                return;
            if (_all.Count > 2000)
                _all.RemoveRange(0, _all.Count - 2000);
            if (Visible)
                Invalidate();
        }

        public void Drain()
        {
            FlushPending();
        }

        private List<PulseLogLine> BuildVisible()
        {
            IEnumerable<PulseLogLine> q = _all;
            if (_filterLogin != "all")
                q = q.Where(l => string.Equals(l.Login, _filterLogin, StringComparison.OrdinalIgnoreCase));
            if (!_showDebug)
                q = q.Where(l => !string.Equals(l.Level, "DBG", StringComparison.OrdinalIgnoreCase));
            return q.ToList();
        }

        public void ApplyTheme()
        {
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Invalidate();
        }

        private void RebuildLayout(Graphics g)
        {
            float right = Math.Max(400f, ClientSize.Width - 22f);
            var folderLabel = PulseText.T("journal.folder");
            var copyLabel = PulseText.T("journal.copy");
            float fw = 38f + g.MeasureString(folderLabel, PulseTheme.SmallBold).Width + 20f;
            float cw = 38f + g.MeasureString(copyLabel, PulseTheme.SmallBold).Width + 20f;
            _folderRect = new RectangleF(right - fw, 14f, fw, 38f);
            _copyRect = new RectangleF(_folderRect.X - 10f - cw, 14f, cw, 38f);

            float toolbarY = 72f;
            _accountChips = new List<(string, string, RectangleF)>();
            float x = 20f;
            var allLabel = PulseText.T("journal.all");
            float aw = 24f + g.MeasureString(allLabel, PulseTheme.SmallBold).Width + 10f;
            _accountChips.Add(("all", allLabel, new RectangleF(x, toolbarY, aw, 34f)));
            x += aw + 7f;
            foreach (var login in _logins)
            {
                float lw = 22f + g.MeasureString(login, PulseTheme.SmallBold).Width + 10f;
                _accountChips.Add((login, login, new RectangleF(x, toolbarY, lw, 34f)));
                x += lw + 7f;
            }

            var debugLabel = PulseText.T("journal.debug");
            float debugTextW = g.MeasureString(debugLabel, PulseTheme.Text(8.7f)).Width;
            _debugRect = new RectangleF(right - debugTextW - 56f, toolbarY, debugTextW + 54f, 34f);

            _logPanelRect = new RectangleF(20f, 118f, right - 20f, Math.Max(200f, ClientSize.Height - 118f - 14f));
            _logViewRect = new RectangleF(_logPanelRect.X + 4f, _logPanelRect.Y + 8f, _logPanelRect.Width - 14f, _logPanelRect.Height - 48f);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var p = P;
            var g = e.Graphics;
            PulseDraw.Setup(g);
            using (var bg = new SolidBrush(p.Window))
                g.FillRectangle(bg, ClientRectangle);
            RebuildLayout(g);

            float x = 20f, y = 12f;
            PulseDraw.Text(g, PulseText.T("journal.title"), PulseTheme.H1, p.Text, new RectangleF(x, y, 360, 32), StringAlignment.Near);
            PulseDraw.Text(g, PulseText.T("journal.sub"), PulseTheme.Text(9.2f), p.Text2, new RectangleF(x, y + 27, 800, 22), StringAlignment.Near);

            DrawToolbarButton(g, _copyRect, PulseIcon.Copy, PulseText.T("journal.copy"), "copy");
            DrawToolbarButton(g, _folderRect, PulseIcon.Folder, PulseText.T("journal.folder"), "folder");

            foreach (var (login, label, rect) in _accountChips)
            {
                bool active = string.Equals(login, _filterLogin, StringComparison.OrdinalIgnoreCase);
                bool hover = _hoverKey == "jacc:" + login;
                var bg = active ? PulseTheme.Soft(p.Brand, p.IsDark ? 34 : 22) : (hover ? PulseTheme.Soft(p.Text, p.IsDark ? 14 : 10) : p.Panel);
                var border = active ? PulseTheme.Soft(p.Brand, p.IsDark ? 76 : 56) : (hover ? p.BorderStrong : p.Border);
                var fg = active ? p.BrandText : (hover ? p.Text : p.Text2);
                PulseDraw.FillStrokeRound(g, rect, 10f, bg, border);
                PulseDraw.Text(g, label, PulseTheme.SmallBold, fg, new RectangleF(rect.X + 12, rect.Y, rect.Width - 24, rect.Height), StringAlignment.Center);
            }

            DrawDebugToggle(g);

            _visible = BuildVisible();
            const float lineH = 24f;
            float contentH = _visible.Count * lineH;
            _maxScroll = Math.Max(0, (int)Math.Ceiling(contentH - _logViewRect.Height));
            if (_autoScroll)
                _scroll = _maxScroll;
            _scroll = Math.Clamp(_scroll, 0, _maxScroll);

            PulseDraw.FillStrokeRound(g, _logPanelRect, 14f, p.LogBg, p.Border);

            var clip = g.Save();
            g.SetClip(_logViewRect, CombineMode.Intersect);
            if (_visible.Count == 0)
            {
                PulseDraw.Text(g, PulseText.T("journal.empty"), PulseTheme.Text(9.2f), p.Muted, new RectangleF(_logPanelRect.X + 20, _logPanelRect.Y + 30, _logPanelRect.Width - 40, 40), StringAlignment.Center);
            }
            else
            {
                var mono = PulseTheme.Mono(8.5f);
                var monoBold = PulseTheme.Mono(8.5f, FontStyle.Bold);
                int first = Math.Max(0, (int)(_scroll / lineH));
                int last = Math.Min(_visible.Count - 1, (int)((_scroll + _logViewRect.Height) / lineH) + 1);
                for (int i = first; i <= last; i++)
                {
                    var line = _visible[i];
                    float ly = _logViewRect.Y + i * lineH - _scroll;
                    float lx = _logViewRect.X + 12f;
                    float lw = _logViewRect.Width - 28f;
                    float timeW = 76f, loginW = 116f, levelW = 46f;

                    PulseDraw.Text(g, line.Time.ToString("HH:mm:ss"), mono, p.Muted, new RectangleF(lx, ly, timeW, lineH), StringAlignment.Near);
                    PulseDraw.Text(g, line.Login, mono, p.BrandText, new RectangleF(lx + timeW, ly, loginW, lineH), StringAlignment.Near);
                    var levelColor = line.Level switch
                    {
                        "DBG" => p.BlueText,
                        "WRN" => p.AmberText,
                        "ERR" => p.Error,
                        _ => p.Text2
                    };
                    PulseDraw.Text(g, line.Level, monoBold, levelColor, new RectangleF(lx + timeW + loginW, ly, levelW, lineH), StringAlignment.Near);
                    var msgColor = line.Level == "DBG"
                        ? p.Muted
                        : (line.Message.StartsWith("Claimed", StringComparison.OrdinalIgnoreCase) || line.Message.Contains("Claimed", StringComparison.OrdinalIgnoreCase)
                            ? p.Success
                            : (line.Level == "INF" ? p.LogText : (line.Level == "WRN" ? p.AmberText : p.Error)));
                    float msgX = lx + timeW + loginW + levelW;
                    PulseDraw.Text(g, line.Message, mono, msgColor, new RectangleF(msgX, ly, Math.Max(40, lx + lw - msgX), lineH), StringAlignment.Near);
                }
            }
            g.Restore(clip);

            if (_maxScroll > 0)
            {
                float trackX = _logPanelRect.Right - 10f;
                float trackY = _logPanelRect.Y + 12f;
                float trackH = _logPanelRect.Height - 60f;
                PulseDraw.FillRound(g, new RectangleF(trackX, trackY, 5f, trackH), 2.5f, p.Track);
                float thumbH = Math.Max(30f, trackH * (_logViewRect.Height / Math.Max(1f, contentH)));
                float thumbY = trackY + (trackH - thumbH) * (_maxScroll == 0 ? 0 : _scroll / (float)_maxScroll);
                PulseDraw.FillRound(g, new RectangleF(trackX, thumbY, 5f, thumbH), 2.5f, p.BorderStrong);
            }

            using (var borderPen = new Pen(p.Border))
                g.DrawLine(borderPen, _logPanelRect.X + 1, _logPanelRect.Bottom - 38f, _logPanelRect.Right - 1, _logPanelRect.Bottom - 38f);
            PulseDraw.Text(g, PulseText.T("journal.foot"), PulseTheme.Text(8.1f), p.Muted, new RectangleF(_logPanelRect.X + 16, _logPanelRect.Bottom - 38f, _logPanelRect.Width - 150, 38f), StringAlignment.Near);
            PulseDraw.Text(g, PulseText.T("journal.lines", _visible.Count), PulseTheme.Text(8.1f), p.Muted, new RectangleF(_logPanelRect.Right - 126, _logPanelRect.Bottom - 38f, 110, 38f), StringAlignment.Far);
        }

        private void DrawToolbarButton(Graphics g, RectangleF rect, PulseIcon icon, string label, string key)
        {
            var p = P;
            bool hover = _hoverKey == key;
            PulseDraw.FillStrokeRound(g, rect, 11f, hover ? p.CardHover : (p.IsDark ? PulseTheme.Soft(Color.White, 8) : p.Panel), hover ? p.BorderStrong : p.Border);
            var fg = hover ? p.Text : p.Text2;
            PulseIcons.Draw(g, icon, new RectangleF(rect.X + 14, rect.Y + 11, 16, 16), fg, 1.7f);
            PulseDraw.Text(g, label, PulseTheme.SmallBold, fg, new RectangleF(rect.X + 37, rect.Y, rect.Width - 44, rect.Height), StringAlignment.Near);
        }

        private void DrawDebugToggle(Graphics g)
        {
            var p = P;
            var r = _debugRect;
            bool hover = _hoverKey == "debug";
            var switchRect = new RectangleF(r.Right - 42f, r.Y + (r.Height - 22f) / 2f, 42f, 22f);
            float labelX = r.X;
            PulseDraw.Text(g, PulseText.T("journal.debug"), PulseTheme.Text(8.7f), hover ? p.Text : p.Text2, new RectangleF(labelX, r.Y, switchRect.X - labelX - 8f, r.Height), StringAlignment.Far);
            PulseDraw.FillStrokeRound(g, switchRect, 11f, _showDebug ? PulseTheme.Soft(p.Brand, p.IsDark ? 46 : 26) : p.Track, _showDebug ? PulseTheme.Soft(p.Brand, p.IsDark ? 90 : 66) : p.Border);
            float knob = 16f;
            float kx = _showDebug ? switchRect.Right - knob - 3f : switchRect.X + 3f;
            using var knobBrush = new SolidBrush(_showDebug ? p.BrandText : p.Text2);
            g.FillEllipse(knobBrush, kx, switchRect.Y + 3f, knob, knob);
        }

        private string? HitTest(Point pt)
        {
            if (_copyRect.Contains(pt)) return "copy";
            if (_folderRect.Contains(pt)) return "folder";
            if (_debugRect.Contains(pt)) return "debug";
            foreach (var (login, _, rect) in _accountChips)
                if (rect.Contains(pt)) return "jacc:" + login;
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
                if (hit == "copy")
                {
                    FlushPending();
                    _visible = BuildVisible();
                    var text = string.Join(Environment.NewLine, _visible.Select(l => $"{l.Time:HH:mm:ss} {l.Login} {l.Level} {l.Message}"));
                    try
                    {
                        Clipboard.SetText(text);
                        StatusRequested?.Invoke(PulseText.T("journal.copied"));
                    }
                    catch
                    {
                    }
                    return;
                }
                if (hit == "folder")
                {
                    OpenLogsRequested?.Invoke();
                    return;
                }
                if (hit == "debug")
                {
                    _showDebug = !_showDebug;
                    _autoScroll = true;
                    Invalidate();
                    DebugVisibilityChanged?.Invoke(_showDebug);
                    return;
                }
                if (hit != null && hit.StartsWith("jacc:", StringComparison.Ordinal))
                {
                    _filterLogin = hit[5..];
                    _autoScroll = true;
                    Invalidate();
                    return;
                }
            }
            base.OnMouseClick(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (_logPanelRect.Contains(e.Location) && _maxScroll > 0)
            {
                _scroll = Math.Clamp(_scroll - e.Delta, 0, _maxScroll);
                _autoScroll = _scroll >= _maxScroll - 2;
                Invalidate();
                return;
            }
            base.OnMouseWheel(e);
        }
    }
}
