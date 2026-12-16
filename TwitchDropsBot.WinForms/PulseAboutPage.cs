using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using TwitchDropsBot.Core;

namespace TwitchDropsBot.WinForms
{
    internal sealed class PulseAboutPage : ScrollableControl
    {
        private const string SealResourceName = "TwitchDropsBot.WinForms.images.seal.png";
        private static readonly Lazy<Image?> SealImage = new(LoadSealImage);

        private RectangleF _cardRect;
        private RectangleF _sealRect;
        private RectangleF _sealCaptionRect;
        private RectangleF _checkRect;
        private RectangleF _githubRect;
        private RectangleF _releasesRect;
        private float _contentHeight;
        private string _hoverKey = string.Empty;
        private string _updateStatus = string.Empty;

        public event Action<string>? ActionRequested;

        public PulseAboutPage()
        {
            Dock = DockStyle.Fill;
            AutoScroll = true;
            BackColor = PulseTheme.P.Window;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Font = PulseTheme.Body;
        }

        private static PulsePalette P => PulseTheme.P;

        public void SetUpdateStatus(string? status)
        {
            _updateStatus = status ?? string.Empty;
            Invalidate();
        }

        public void ApplyTheme()
        {
            RebuildLayout();
        }

        private static Image? LoadSealImage()
        {
            try
            {
                using var stream = typeof(PulseAboutPage).Assembly.GetManifestResourceStream(SealResourceName);
                if (stream is null)
                    return null;
                using var temp = Image.FromStream(stream);
                return new Bitmap(temp);
            }
            catch
            {
                return null;
            }
        }

        private void RebuildLayout()
        {
            if (IsDisposed || Disposing || Width <= 0 || Height <= 0) return;
            try
            {
                using var g = CreateGraphics();
                float left = 20f, right = Math.Max(460f, ClientSize.Width - 22f), w = right - left;
                float cardTop = 68f;
                float cardWidth = Math.Min(w, 900f);
                float cardX = left + Math.Max(0f, (w - cardWidth) / 2f);
                _cardRect = new RectangleF(cardX, cardTop, cardWidth, 318f);

                float sealW = Math.Min(280f, Math.Max(180f, _cardRect.Width * 0.34f));
                float sealH = sealW * 475f / 640f;
                float sealX = _cardRect.Right - sealW - 28f;
                float sealY = _cardRect.Top + 42f;
                _sealRect = new RectangleF(sealX, sealY, sealW, sealH);
                _sealCaptionRect = new RectangleF(sealX - 12f, sealY + sealH + 10f, sealW + 24f, 38f);

                float buttonsY = _cardRect.Bottom + 18f;
                float x = _cardRect.X;
                var checkLabel = PulseText.T("about.checkUpdates");
                float checkW = Math.Max(210f, 18f + 16f + 8f + g.MeasureString(checkLabel, PulseTheme.SmallBold).Width + 30f);
                _checkRect = new RectangleF(x, buttonsY, checkW, 42f);
                x += checkW + 10f;
                var githubLabel = PulseText.T("about.github");
                float githubW = Math.Max(154f, 16f + g.MeasureString(githubLabel, PulseTheme.SmallBold).Width + 32f);
                _githubRect = new RectangleF(x, buttonsY, githubW, 42f);
                x += githubW + 10f;
                var releasesLabel = PulseText.T("about.releases");
                float releasesW = Math.Max(120f, 16f + g.MeasureString(releasesLabel, PulseTheme.SmallBold).Width + 32f);
                _releasesRect = new RectangleF(x, buttonsY, releasesW, 42f);

                _contentHeight = Math.Max(Height - 4f, buttonsY + 114f);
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

            float left = 20f;
            PulseDraw.Text(g, PulseText.T("about.title"), PulseTheme.H1, p.Text, new RectangleF(left, 12, 360, 32), StringAlignment.Near);
            PulseDraw.Text(g, PulseText.T("about.sub"), PulseTheme.Text(9.2f), p.Text2, new RectangleF(left, 39, 760, 22), StringAlignment.Near);

            DrawCard(g);

            DrawButton(g, _checkRect, PulseText.T("about.checkUpdates"), PulseIcon.Refresh, "check", primary: true);
            DrawButton(g, _githubRect, PulseText.T("about.github"), PulseIcon.Doc, "github", primary: false);
            DrawButton(g, _releasesRect, PulseText.T("about.releases"), PulseIcon.Download, "releases", primary: false);

            var status = string.IsNullOrWhiteSpace(_updateStatus) ? PulseText.T("about.updatesIdle") : _updateStatus;
            PulseDraw.Text(g, status, PulseTheme.Text(9f), p.Text2,
                new RectangleF(_cardRect.X, _checkRect.Bottom + 16, _cardRect.Width, 54), StringAlignment.Near, wrap: true);

            g.Restore(state);
        }

        private void DrawCard(Graphics g)
        {
            var p = P;
            PulseDraw.FillStrokeRound(g, _cardRect, 18f, p.Card, p.Border);

            // Soft glow behind the seal.
            if (!_sealRect.IsEmpty)
            {
                using var glow = new SolidBrush(PulseTheme.Soft(p.Brand, p.IsDark ? 20 : 14));
                g.FillEllipse(glow, _sealRect.X - 24f, _sealRect.Y + 12f, _sealRect.Width + 48f, _sealRect.Height + 10f);
            }

            float x = _cardRect.X + 28f;
            float y = _cardRect.Y + 26f;
            PulseDraw.Text(g, PulseText.T("about.appName"), PulseTheme.Display(17f, FontStyle.Bold), p.Text,
                new RectangleF(x, y, Math.Max(220f, _sealRect.X - x - 20f), 36), StringAlignment.Near);
            y += 42f;
            PulseDraw.Text(g, PulseText.T("about.tagline"), PulseTheme.Text(9.2f), p.Text2,
                new RectangleF(x, y, Math.Max(220f, _sealRect.X - x - 24f), 48), StringAlignment.Near, wrap: true);

            y += 62f;
            var rows = new (string LabelKey, string Value)[]
            {
                ("about.authorLabel", AboutInfo.Author),
                ("about.versionLabel", VersionHelper.GetUIVersion(typeof(MainForm).Assembly)),
                ("about.coreLabel", VersionHelper.GetCoreVersion()),
                ("about.releaseLabel", AboutInfo.ReleaseDate)
            };
            float rowWidth = Math.Max(220f, _sealRect.X - x - 24f);
            foreach (var (labelKey, value) in rows)
            {
                using var separator = new Pen(p.Border);
                g.DrawLine(separator, x, y, x + rowWidth, y);
                PulseDraw.Text(g, PulseText.T(labelKey), PulseTheme.SmallBold, p.Muted,
                    new RectangleF(x, y + 8, 132, 24), StringAlignment.Near);
                PulseDraw.Text(g, value, PulseTheme.Text(10.5f, FontStyle.Bold), p.Text,
                    new RectangleF(x + 136, y + 8, Math.Max(80, rowWidth - 136), 24), StringAlignment.Far);
                y += 40f;
            }

            var seal = SealImage.Value;
            if (seal is not null && !_sealRect.IsEmpty)
            {
                var oldInterp = g.InterpolationMode;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(seal, _sealRect);
                g.InterpolationMode = oldInterp;
                PulseDraw.Text(g, PulseText.T("about.sealCaption"), PulseTheme.Text(8.2f, FontStyle.Italic), p.Muted,
                    _sealCaptionRect, StringAlignment.Center, wrap: true);
            }
        }

        private void DrawButton(Graphics g, RectangleF rect, string label, PulseIcon icon, string key, bool primary)
        {
            var p = P;
            bool hover = _hoverKey == key;
            if (primary)
            {
                var fill = hover ? PulseTheme.Mix(p.Amber, Color.White, p.IsDark ? 0.08f : 0.05f) : p.Amber;
                PulseDraw.FillRound(g, rect, 11f, fill);
                var fg = Color.FromArgb(0x1A, 0x12, 0x06);
                PulseIcons.Draw(g, icon, new RectangleF(rect.X + 16, rect.Y + 12, 17, 17), fg, 2f);
                PulseDraw.Text(g, label, PulseTheme.SmallBold, fg,
                    new RectangleF(rect.X + 40, rect.Y, rect.Width - 46, rect.Height), StringAlignment.Near);
            }
            else
            {
                var bg = hover ? p.CardHover : (p.IsDark ? PulseTheme.Soft(Color.White, 8) : Color.Transparent);
                var border = hover ? p.BorderStrong : p.Border;
                PulseDraw.FillStrokeRound(g, rect, 11f, bg, border);
                var fg = hover ? p.Text : p.Text2;
                PulseIcons.Draw(g, icon, new RectangleF(rect.X + 12, rect.Y + 12, 17, 17), fg, 1.8f);
                PulseDraw.Text(g, label, PulseTheme.SmallBold, fg,
                    new RectangleF(rect.X + 35, rect.Y, rect.Width - 40, rect.Height), StringAlignment.Near);
            }
        }

        private string HitTest(Point location)
        {
            if (_checkRect.Contains(location)) return "check";
            if (_githubRect.Contains(location)) return "github";
            if (_releasesRect.Contains(location)) return "releases";
            return string.Empty;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var pt = new PointF(e.X, e.Y - AutoScrollPosition.Y);
            var hit = HitTest(Point.Round(pt));
            if (hit != _hoverKey)
            {
                _hoverKey = hit;
                Cursor = string.IsNullOrEmpty(hit) ? Cursors.Default : Cursors.Hand;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (!string.IsNullOrEmpty(_hoverKey))
            {
                _hoverKey = string.Empty;
                Cursor = Cursors.Default;
                Invalidate();
            }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            var pt = new PointF(e.X, e.Y - AutoScrollPosition.Y);
            var hit = HitTest(Point.Round(pt));
            if (!string.IsNullOrEmpty(hit))
                ActionRequested?.Invoke(hit);
        }
    }
}
