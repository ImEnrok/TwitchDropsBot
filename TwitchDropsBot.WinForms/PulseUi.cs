using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Windows.Forms;

namespace TwitchDropsBot.WinForms
{
    internal sealed class PulsePalette
    {
        public bool IsDark { get; init; }
        public Color Window { get; init; }
        public Color Panel { get; init; }
        public Color Card { get; init; }
        public Color CardHover { get; init; }
        public Color Popup { get; init; }
        public Color Border { get; init; }
        public Color BorderStrong { get; init; }
        public Color Text { get; init; }
        public Color Text2 { get; init; }
        public Color Muted { get; init; }
        public Color Brand { get; init; }
        public Color BrandText { get; init; }
        public Color Amber { get; init; }
        public Color AmberText { get; init; }
        public Color Success { get; init; }
        public Color Error { get; init; }
        public Color Blue { get; init; }
        public Color BlueText { get; init; }
        public Color Track { get; init; }
        public Color InputBg { get; init; }
        public Color LogBg { get; init; }
        public Color LogText { get; init; }
        public Color NeutralSoft => IsDark ? Color.FromArgb(255, 255, 255, 255) : Color.FromArgb(18, 23, 38, 255);
    }

    internal static class PulseTheme
    {
        private static readonly PulsePalette DarkPalette = new()
        {
            IsDark = true,
            Window = Color.FromArgb(0x0A, 0x0E, 0x17),
            Panel = Color.FromArgb(0x0F, 0x14, 0x22),
            Card = Color.FromArgb(0x15, 0x1B, 0x2B),
            CardHover = Color.FromArgb(0x1B, 0x22, 0x36),
            Popup = Color.FromArgb(0x1F, 0x27, 0x40),
            Border = Color.FromArgb(0x26, 0x2E, 0x45),
            BorderStrong = Color.FromArgb(0x33, 0x3D, 0x59),
            Text = Color.FromArgb(0xEE, 0xF1, 0xF9),
            Text2 = Color.FromArgb(0xA0, 0xA9, 0xC0),
            Muted = Color.FromArgb(0x6E, 0x78, 0x93),
            Brand = Color.FromArgb(0x91, 0x46, 0xFF),
            BrandText = Color.FromArgb(0xB5, 0x8C, 0xFF),
            Amber = Color.FromArgb(0xF6, 0xB2, 0x4A),
            AmberText = Color.FromArgb(0xF6, 0xB2, 0x4A),
            Success = Color.FromArgb(0x3D, 0xDC, 0x97),
            Error = Color.FromArgb(0xFF, 0x6B, 0x7A),
            Blue = Color.FromArgb(0x5F, 0xB5, 0xFF),
            BlueText = Color.FromArgb(0x8C, 0xC8, 0xFF),
            Track = Color.FromArgb(0x2A, 0x32, 0x48),
            InputBg = Color.FromArgb(0x0C, 0x11, 0x1C),
            LogBg = Color.FromArgb(0x09, 0x0D, 0x15),
            LogText = Color.FromArgb(0xC7, 0xCE, 0xDF)
        };

        private static readonly PulsePalette LightPalette = new()
        {
            IsDark = false,
            Window = Color.FromArgb(0xF2, 0xF5, 0xFB),
            Panel = Color.FromArgb(0xFF, 0xFF, 0xFF),
            Card = Color.FromArgb(0xFF, 0xFF, 0xFF),
            CardHover = Color.FromArgb(0xF7, 0xF9, 0xFE),
            Popup = Color.FromArgb(0xFF, 0xFF, 0xFF),
            Border = Color.FromArgb(0xDC, 0xE2, 0xEF),
            BorderStrong = Color.FromArgb(0xC4, 0xCD, 0xE0),
            Text = Color.FromArgb(0x12, 0x17, 0x26),
            Text2 = Color.FromArgb(0x5A, 0x64, 0x79),
            Muted = Color.FromArgb(0x8B, 0x94, 0xA8),
            Brand = Color.FromArgb(0x7B, 0x3F, 0xE4),
            BrandText = Color.FromArgb(0x6B, 0x3B, 0xD6),
            Amber = Color.FromArgb(0xF2, 0xA9, 0x3B),
            AmberText = Color.FromArgb(0xA9, 0x60, 0x0A),
            Success = Color.FromArgb(0x12, 0x86, 0x5C),
            Error = Color.FromArgb(0xCF, 0x35, 0x49),
            Blue = Color.FromArgb(0x20, 0x69, 0xC4),
            BlueText = Color.FromArgb(0x20, 0x69, 0xC4),
            Track = Color.FromArgb(0xE1, 0xE7, 0xF0),
            InputBg = Color.FromArgb(0xF7, 0xF9, 0xFE),
            LogBg = Color.FromArgb(0xFF, 0xFF, 0xFF),
            LogText = Color.FromArgb(0x3A, 0x42, 0x57)
        };

        private const float FontBoostPx = 3.5f;

        private static readonly Dictionary<(string Family, float Size, FontStyle Style), Font> FontCache = new();
        private static readonly string DisplayFamily = ResolveFamily("Segoe UI Variable Display", "Segoe UI");
        private static readonly string TextFamily = ResolveFamily("Segoe UI Variable Text", "Segoe UI");
        private static readonly string MonoFamily = ResolveFamily("Cascadia Mono", "Consolas");

        public static PulsePalette P => ThemeManager.CurrentIsDark ? DarkPalette : LightPalette;
        public static bool IsDark => ThemeManager.CurrentIsDark;
        public static Font Display(float px, FontStyle style = FontStyle.Regular) => GetFont(DisplayFamily, px, style);
        public static Font Text(float px, FontStyle style = FontStyle.Regular) => GetFont(TextFamily, px, style);
        public static Font Mono(float px, FontStyle style = FontStyle.Regular) => GetFont(MonoFamily, px, style);
        public static Font H1 => Display(19f, FontStyle.Bold);
        public static Font H2 => Display(14f, FontStyle.Bold);
        public static Font Number => Display(18f, FontStyle.Bold);
        public static Font Body => Text(10f);
        public static Font BodyBold => Text(10f, FontStyle.Bold);
        public static Font Small => Text(9f);
        public static Font SmallBold => Text(9f, FontStyle.Bold);
        public static Font Micro => Text(7.8f, FontStyle.Bold);
        public static Font MonoSmall => Mono(8.6f);

        private static string ResolveFamily(string preferred, string fallback)
        {
            try
            {
                using var families = new InstalledFontCollection();
                foreach (var family in families.Families)
                {
                    if (string.Equals(family.Name, preferred, StringComparison.OrdinalIgnoreCase))
                        return preferred;
                }
            }
            catch
            {
            }
            return fallback;
        }

        private static Font GetFont(string family, float px, FontStyle style)
        {
            var size = Math.Max(5.5f, (px + FontBoostPx) * 0.75f);
            var key = (family, size, style);
            if (!FontCache.TryGetValue(key, out var font))
            {
                font = new Font(family, size, style, GraphicsUnit.Point);
                FontCache[key] = font;
            }
            return font;
        }

        public static Color Soft(Color color, int alpha)
        {
            alpha = Math.Clamp(alpha, 0, 255);
            return Color.FromArgb(alpha, color);
        }

        public static Color Mix(Color a, Color b, float amount)
        {
            amount = Math.Clamp(amount, 0f, 1f);
            return Color.FromArgb(
                (int)Math.Round(a.A + (b.A - a.A) * amount),
                (int)Math.Round(a.R + (b.R - a.R) * amount),
                (int)Math.Round(a.G + (b.G - a.G) * amount),
                (int)Math.Round(a.B + (b.B - a.B) * amount));
        }
    }

    internal enum PulseIcon
    {
        None, Logo, Grid, Box, Award, List, Users, Gear, Play, Pause, Refresh, Doc, Copy, Folder,
        Download, Plus, Check, Lock, Clock, Sun, Moon, Tray, Close, Chevron, ChevronRight, ChevronUp, Search,
        Alert, Info, Ban, Archive, Bell, Calendar, Shield, Tv
    }

    internal static class PulseDraw
    {
        public static void Setup(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        }

        public static GraphicsPath RoundRect(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            if (r.Width <= 0 || r.Height <= 0)
                return path;
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            if (d <= 0.5f)
            {
                path.AddRectangle(r);
                return path;
            }
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void FillRound(Graphics g, RectangleF r, float radius, Color fill)
        {
            using var path = RoundRect(r, radius);
            using var brush = new SolidBrush(fill);
            g.FillPath(brush, path);
        }

        public static void StrokeRound(Graphics g, RectangleF r, float radius, Color color, float width = 1f)
        {
            using var path = RoundRect(r, Math.Max(0, radius - width / 2f));
            using var pen = new Pen(color, width);
            g.DrawPath(pen, path);
        }

        public static void FillStrokeRound(Graphics g, RectangleF r, float radius, Color fill, Color border, float borderWidth = 1f)
        {
            FillRound(g, r, radius, fill);
            StrokeRound(g, r, radius, border, borderWidth);
        }

        public static void Chip(Graphics g, RectangleF rect, string text, Color foreground, Color tintBase, bool dot = false, int dotAlpha = 210)
        {
            var p = PulseTheme.P;
            var bg = PulseTheme.Soft(tintBase, p.IsDark ? 30 : 22);
            var border = PulseTheme.Soft(tintBase, p.IsDark ? 70 : 55);
            FillStrokeRound(g, rect, 7f, bg, border);
            float x = rect.X + 8f;
            if (dot)
            {
                using var dotBrush = new SolidBrush(Color.FromArgb(dotAlpha, foreground));
                g.FillEllipse(dotBrush, x, rect.Y + rect.Height / 2f - 3f, 6f, 6f);
                x += 11f;
            }
            var textRect = new RectangleF(x, rect.Y, Math.Max(0, rect.Right - x - 7f), rect.Height);
            Text(g, text, PulseTheme.SmallBold, foreground, textRect, StringAlignment.Near);
        }

        public static SizeF Measure(Graphics g, string text, Font font)
        {
            return g.MeasureString(text, font, int.MaxValue, StringFormat.GenericTypographic);
        }

        public static float Text(Graphics g, string? text, Font font, Color color, RectangleF rect, StringAlignment align = StringAlignment.Near,
            bool wrap = false, bool ellipsis = true, float lineHeight = 0f)
        {
            if (string.IsNullOrEmpty(text) || rect.Width <= 1 || rect.Height <= 1)
                return 0;
            using var brush = new SolidBrush(color);
            if (wrap)
            {
                using var wrapFormat = new StringFormat(StringFormat.GenericDefault)
                {
                    Alignment = align,
                    LineAlignment = StringAlignment.Near,
                    Trimming = ellipsis ? StringTrimming.EllipsisCharacter : StringTrimming.None,
                    FormatFlags = StringFormatFlags.LineLimit
                };
                var needed = g.MeasureString(text, font, (int)Math.Max(1, rect.Width), wrapFormat).Height;
                var drawRect = new RectangleF(rect.X, rect.Y, rect.Width, Math.Min(rect.Height, Math.Max(needed, font.GetHeight(g))));
                g.DrawString(text, font, brush, drawRect, wrapFormat);
                return needed;
            }
            using var format = new StringFormat(StringFormat.GenericTypographic)
            {
                Alignment = align,
                LineAlignment = StringAlignment.Center,
                Trimming = ellipsis ? StringTrimming.EllipsisCharacter : StringTrimming.None,
                FormatFlags = StringFormatFlags.NoWrap
            };
            var measured = g.MeasureString(text, font, new SizeF(rect.Width, rect.Height), format);
            g.DrawString(text, font, brush, rect, format);
            return measured.Width;
        }

        public static void Bar(Graphics g, RectangleF rect, double fraction, Color fill, Color? track = null)
        {
            var p = PulseTheme.P;
            float h = rect.Height;
            FillRound(g, rect, h / 2f, track ?? p.Track);
            fraction = Math.Clamp(fraction, 0, 1);
            if (fraction <= 0.001)
                return;
            float width = Math.Max(h, (float)(rect.Width * fraction));
            FillRound(g, new RectangleF(rect.X, rect.Y, Math.Min(rect.Width, width), h), h / 2f, fill);
        }

        public static void Tile(Graphics g, RectangleF rect, string initials, Color from, Color to, Color textColor, float radius = 10f)
        {
            using var path = RoundRect(rect, radius);
            using var brush = new LinearGradientBrush(rect, from, to, 45f);
            g.FillPath(brush, path);
            using var pen = new Pen(Color.FromArgb(45, 255, 255, 255), 1f);
            g.DrawPath(pen, path);
            Text(g, initials, PulseTheme.Text(10f, FontStyle.Bold), textColor, rect, StringAlignment.Center, false, false);
        }

        public static void ImageTile(Graphics g, RectangleF rect, string? imageUrl, Control owner, string initials, Color from, Color to, Color textColor, float radius = 10f)
        {
            var p = PulseTheme.P;
            var image = PulseImageCache.Get(imageUrl, owner);
            if (image == null)
            {
                Tile(g, rect, initials, from, to, textColor, radius);
                return;
            }
            var state = g.Save();
            using var path = RoundRect(rect, radius);
            g.SetClip(path);
            using (var bg = new SolidBrush(p.IsDark ? Color.FromArgb(0x1B, 0x22, 0x36) : Color.FromArgb(0xF1, 0xF4, 0xFA)))
                g.FillRectangle(bg, rect);
            float pad = Math.Max(1f, rect.Width * 0.035f);
            float tx = rect.X + pad, ty = rect.Y + pad, tw = rect.Width - pad * 2f, th = rect.Height - pad * 2f;
            if (tw > 1 && th > 1 && image.Width > 0 && image.Height > 0)
            {
                float scale = Math.Min(tw / image.Width, th / image.Height);
                float w = image.Width * scale, h = image.Height * scale;
                var dest = new RectangleF(tx + (tw - w) / 2f, ty + (th - h) / 2f, w, h);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                using var attr = new System.Drawing.Imaging.ImageAttributes();
                attr.SetWrapMode(System.Drawing.Drawing2D.WrapMode.TileFlipXY);
                g.DrawImage(image, Rectangle.Round(dest), 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, attr);
            }
            g.Restore(state);
            StrokeRound(g, rect, radius, PulseTheme.Soft(p.Text, p.IsDark ? 34 : 24), 1f);
        }
    }

    internal static class PulseIcons
    {
        public static void Draw(Graphics g, PulseIcon icon, RectangleF rect, Color color, float stroke = 1.8f)
        {
            if (icon == PulseIcon.None || rect.Width <= 0 || rect.Height <= 0)
                return;
            if (icon == PulseIcon.Logo)
            {
                DrawLogo(g, rect, color);
                return;
            }
            var state = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float scale = Math.Min(rect.Width, rect.Height) / 24f;
            g.TranslateTransform(rect.X + (rect.Width - 24f * scale) / 2f, rect.Y + (rect.Height - 24f * scale) / 2f);
            g.ScaleTransform(scale, scale);
            using var pen = new Pen(color, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            using var brush = new SolidBrush(color);
            switch (icon)
            {
                case PulseIcon.Grid:
                    RRect(g, pen, 3, 3, 7, 7, 1.5f); RRect(g, pen, 14, 3, 7, 7, 1.5f);
                    RRect(g, pen, 14, 14, 7, 7, 1.5f); RRect(g, pen, 3, 14, 7, 7, 1.5f);
                    break;
                case PulseIcon.Box:
                    PolyClosed(g, pen, 12, 2.5f, 21, 7.5f, 21, 16.5f, 12, 21.5f, 3, 16.5f, 3, 7.5f);
                    L(g, pen, 3.3f, 7, 12, 12, 20.7f, 7); L(g, pen, 12, 12, 12, 21.3f);
                    break;
                case PulseIcon.Award:
                    g.DrawEllipse(pen, 5.5f, 2.5f, 13, 13); L(g, pen, 12, 6, 12, 10); L(g, pen, 10, 8, 14, 8);
                    PolyOpen(g, pen, 8.5f, 14, 7, 22, 12, 19.5f, 17, 22, 15.5f, 14);
                    break;
                case PulseIcon.List:
                    L(g, pen, 8, 6, 21, 6); L(g, pen, 8, 12, 21, 12); L(g, pen, 8, 18, 21, 18);
                    g.FillEllipse(brush, 3.2f, 5, 2.2f, 2.2f); g.FillEllipse(brush, 3.2f, 11, 2.2f, 2.2f); g.FillEllipse(brush, 3.2f, 17, 2.2f, 2.2f);
                    break;
                case PulseIcon.Users:
                    g.DrawEllipse(pen, 5, 3, 6.5f, 6.5f); g.DrawArc(pen, 2.5f, 11, 11.5f, 10, 190, 160);
                    g.DrawEllipse(pen, 14, 4, 4.8f, 4.8f); g.DrawArc(pen, 15, 10, 7, 8, 270, 110);
                    break;
                case PulseIcon.Gear:
                    g.DrawEllipse(pen, 8.2f, 8.2f, 7.6f, 7.6f);
                    for (int i = 0; i < 8; i++)
                    {
                        double a = i * Math.PI / 4;
                        float x1 = 12 + (float)Math.Cos(a) * 7.0f, y1 = 12 + (float)Math.Sin(a) * 7.0f;
                        float x2 = 12 + (float)Math.Cos(a) * 10.0f, y2 = 12 + (float)Math.Sin(a) * 10.0f;
                        L(g, pen, x1, y1, x2, y2);
                    }
                    break;
                case PulseIcon.Play:
                    PolyClosed(g, pen, 8, 5, 19, 12, 8, 19);
                    break;
                case PulseIcon.Pause:
                    L(g, pen, 9, 5, 9, 19); L(g, pen, 15, 5, 15, 19);
                    break;
                case PulseIcon.Refresh:
                    g.DrawArc(pen, 4, 4, 16, 16, -50, 285); L(g, pen, 19, 3, 19, 8, 14, 8);
                    break;
                case PulseIcon.Doc:
                    PolyClosed(g, pen, 6, 2.5f, 14, 2.5f, 19, 8, 19, 21.5f, 5, 21.5f);
                    PolyOpen(g, pen, 14, 2.5f, 14, 8, 19, 8); L(g, pen, 8.5f, 13, 16, 13); L(g, pen, 8.5f, 17, 14.5f, 17);
                    break;
                case PulseIcon.Copy:
                    RRect(g, pen, 8, 8, 12, 12, 2); PolyOpen(g, pen, 16, 8, 16, 6, 14, 4, 6, 4, 4, 6, 4, 14, 6, 16, 8, 16);
                    break;
                case PulseIcon.Folder:
                    PolyClosed(g, pen, 3, 7, 3, 19, 21, 19, 21, 8, 12, 8, 10, 6, 4, 6, 3, 7);
                    break;
                case PulseIcon.Download:
                    L(g, pen, 12, 3, 12, 15); L(g, pen, 7, 10, 12, 15, 17, 10); L(g, pen, 4, 21, 20, 21);
                    break;
                case PulseIcon.Plus:
                    L(g, pen, 12, 5, 12, 19); L(g, pen, 5, 12, 19, 12);
                    break;
                case PulseIcon.Check:
                    PolyOpen(g, pen, 4.5f, 12.5f, 9.5f, 17.5f, 19.5f, 6.5f);
                    break;
                case PulseIcon.Lock:
                    RRect(g, pen, 5, 11, 14, 10, 2); g.DrawArc(pen, 8, 4, 8, 12, 180, 180);
                    break;
                case PulseIcon.Clock:
                    g.DrawEllipse(pen, 3, 3, 18, 18); L(g, pen, 12, 7, 12, 12, 15.5f, 14.5f);
                    break;
                case PulseIcon.Sun:
                    g.DrawEllipse(pen, 8, 8, 8, 8);
                    for (int i = 0; i < 8; i++)
                    {
                        double a = i * Math.PI / 4;
                        L(g, pen, 12 + (float)Math.Cos(a) * 6.5f, 12 + (float)Math.Sin(a) * 6.5f,
                            12 + (float)Math.Cos(a) * 9.5f, 12 + (float)Math.Sin(a) * 9.5f);
                    }
                    break;
                case PulseIcon.Moon:
                    g.DrawArc(pen, 4, 3, 17, 18, 50, 280); g.DrawArc(pen, 8, 1, 13, 14, 110, 150);
                    break;
                case PulseIcon.Tray:
                    RRect(g, pen, 4, 14, 16, 6, 1.5f); L(g, pen, 12, 4, 12, 10); PolyOpen(g, pen, 8, 7, 12, 11, 16, 7);
                    break;
                case PulseIcon.Close:
                    L(g, pen, 6, 6, 18, 18); L(g, pen, 18, 6, 6, 18);
                    break;
                case PulseIcon.Chevron:
                    PolyOpen(g, pen, 6, 9, 12, 15, 18, 9);
                    break;
                case PulseIcon.ChevronUp:
                    PolyOpen(g, pen, 6, 15, 12, 9, 18, 15);
                    break;
                case PulseIcon.ChevronRight:
                    PolyOpen(g, pen, 9, 6, 15, 12, 9, 18);
                    break;
                case PulseIcon.Search:
                    g.DrawEllipse(pen, 4, 4, 12.5f, 12.5f); L(g, pen, 15.5f, 15.5f, 20.5f, 20.5f);
                    break;
                case PulseIcon.Alert:
                    PolyClosed(g, pen, 12, 3, 22, 21, 2, 21); L(g, pen, 12, 9, 12, 14); g.FillEllipse(brush, 11.1f, 16.5f, 1.8f, 1.8f);
                    break;
                case PulseIcon.Info:
                    g.DrawEllipse(pen, 3, 3, 18, 18); L(g, pen, 12, 11, 12, 16); g.FillEllipse(brush, 11.1f, 7.2f, 1.8f, 1.8f);
                    break;
                case PulseIcon.Ban:
                    g.DrawEllipse(pen, 3, 3, 18, 18); L(g, pen, 6, 6, 18, 18);
                    break;
                case PulseIcon.Archive:
                    RRect(g, pen, 3, 4, 18, 5, 1.5f); PolyClosed(g, pen, 5, 9, 5, 20, 19, 20, 19, 9); L(g, pen, 10, 14, 14, 14);
                    break;
                case PulseIcon.Bell:
                    PolyOpen(g, pen, 6, 17, 6, 10, 8, 5, 12, 3.5f, 16, 5, 18, 10, 18, 17);
                    L(g, pen, 4, 17, 20, 17); g.DrawArc(pen, 10, 17.5f, 4, 4, 0, 180);
                    break;
                case PulseIcon.Calendar:
                    RRect(g, pen, 3, 5, 18, 16, 2); L(g, pen, 8, 3, 8, 7); L(g, pen, 16, 3, 16, 7); L(g, pen, 3, 10.5f, 21, 10.5f);
                    break;
                case PulseIcon.Shield:
                    PolyClosed(g, pen, 12, 2.5f, 4.5f, 6, 4.5f, 12, 7, 18, 12, 21, 17, 18, 19.5f, 12, 19.5f, 6, 12, 2.5f);
                    PolyOpen(g, pen, 8.5f, 12, 11, 14.5f, 15.5f, 9.5f);
                    break;
                case PulseIcon.Tv:
                    RRect(g, pen, 2.5f, 4, 19, 13.5f, 2); PolyClosed(g, pen, 10, 7.5f, 15, 10.8f, 10, 14);
                    break;
            }
            g.Restore(state);
        }

        private static void DrawLogo(Graphics g, RectangleF rect, Color _)
        {
            var state = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var path = PulseDraw.RoundRect(rect, rect.Width * 0.28f);
            using var brush = new LinearGradientBrush(rect, Color.FromArgb(0xB5, 0x8C, 0xFF), Color.FromArgb(0x6B, 0x3B, 0xD6), 45f);
            g.FillPath(brush, path);
            float cx = rect.X + rect.Width / 2f;
            float cy = rect.Y + rect.Height / 2f;
            float s = rect.Width / 34f;
            using var whiteBrush = new SolidBrush(Color.White);
            using var pathDrop = new GraphicsPath();
            pathDrop.AddBezier(cx, cy - 9f * s, cx + 3f * s, cy - 4f * s, cx + 6.5f * s, cy + 0.5f * s, cx + 6.5f * s, cy + 3.5f * s);
            pathDrop.AddArc(cx - 6.5f * s, cy - 2.5f * s, 13f * s, 13f * s, 0, 180);
            pathDrop.AddBezier(cx - 6.5f * s, cy + 3.5f * s, cx - 6.5f * s, cy + 0.5f * s, cx - 3f * s, cy - 5f * s, cx, cy - 9f * s);
            pathDrop.CloseFigure();
            g.FillPath(whiteBrush, pathDrop);
            using var cutBrush = new SolidBrush(Color.FromArgb(0x7B, 0x3F, 0xE4));
            var tri = new PointF[] { new(cx - 2f * s, cy + 1.2f * s), new(cx + 3.2f * s, cy + 4f * s), new(cx - 2f * s, cy + 6.8f * s) };
            g.FillPolygon(cutBrush, tri);
            g.Restore(state);
        }

        private static void L(Graphics g, Pen pen, float x1, float y1, float x2, float y2)
        {
            g.DrawLine(pen, x1, y1, x2, y2);
        }

        private static void L(Graphics g, Pen pen, float x1, float y1, float x2, float y2, float x3, float y3)
        {
            g.DrawLines(pen, new[] { new PointF(x1, y1), new PointF(x2, y2), new PointF(x3, y3) });
        }

        private static void PolyClosed(Graphics g, Pen pen, params float[] xy)
        {
            var pts = ToPoints(xy);
            if (pts.Length >= 3)
                g.DrawPolygon(pen, pts);
        }

        private static void PolyOpen(Graphics g, Pen pen, params float[] xy)
        {
            var pts = ToPoints(xy);
            if (pts.Length >= 2)
                g.DrawLines(pen, pts);
        }

        private static PointF[] ToPoints(float[] xy)
        {
            var count = xy.Length / 2;
            var pts = new PointF[count];
            for (int i = 0; i < count; i++)
                pts[i] = new PointF(xy[i * 2], xy[i * 2 + 1]);
            return pts;
        }

        private static void RRect(Graphics g, Pen pen, float x, float y, float w, float h, float r)
        {
            using var path = PulseDraw.RoundRect(new RectangleF(x, y, w, h), r);
            g.DrawPath(pen, path);
        }
    }

    internal static class PulseText
    {
        private static readonly Dictionary<string, string> En = new(StringComparer.Ordinal)
        {
            ["nav.live"] = "Live", ["nav.inventory"] = "Inventory", ["nav.rewards"] = "Rewards", ["nav.journal"] = "Journal",
            ["nav.accounts"] = "Accounts", ["nav.settings"] = "Settings", ["nav.about"] = "About", ["proto"] = "prototype",
            ["about.title"] = "About", ["about.sub"] = "Application information and author",
            ["about.appName"] = "Twitch Drops Bot",
            ["about.tagline"] = "Automatic Twitch Drops farming for Windows, headless and Linux. Built with care and .NET 8.",
            ["about.authorLabel"] = "Author", ["about.versionLabel"] = "Version", ["about.coreLabel"] = "Core",
            ["about.releaseLabel"] = "Release date", ["about.checkUpdates"] = "Check for updates",
            ["about.github"] = "GitHub repository", ["about.releases"] = "Releases",
            ["about.sealCaption"] = "Official stream-watching seal",
            ["about.updatesIdle"] = "Press “Check for updates” to see if a new version is available.",
            ["about.openFailed"] = "Unable to open the link in the browser",
            ["pause"] = "Pause", ["resume"] = "Resume", ["pause.menu.title"] = "PAUSE ALL ACCOUNTS",
            ["pause.10"] = "Pause for 10 minutes", ["pause.60"] = "Pause for 1 hour", ["pause.480"] = "Pause for 8 hours",
            ["theme.tip"] = "Switch light / dark theme", ["tray.tip"] = "Minimize to tray", ["close.tip"] = "Close application",
            ["top.running"] = "Running · {0} of {1} watching", ["top.seeking"] = "Running · looking for campaigns",
            ["top.paused"] = "Paused · accounts are not watching", ["top.attention"] = "Needs attention · {0}",
            ["top.idle"] = "Idle · {0} of {1} accounts", ["top.noads"] = "No accounts yet",
            ["live.title"] = "Live", ["live.sub.watching"] = "The bot is running: {0} of {1} accounts are watching streams",
            ["live.sub.paused"] = "Bot is paused: accounts are not watching streams, progress is on hold",
            ["live.sub.attention"] = "Needs your attention: {0} account(s). Everything else keeps running.",
            ["live.sub.seeking"] = "The bot is running and looking for suitable campaigns",
            ["live.sub.empty"] = "Add a Twitch account to start farming drops",
            ["live.banner.paused"] = "Bot is paused{0}. Accounts are not watching streams, progress is on hold. Press “Resume” to continue.",
            ["live.check"] = "Check campaigns", ["live.checking"] = "Checking…",
            ["filter.all"] = "All", ["filter.watching"] = "Watching", ["filter.seeking"] = "Seeking", ["filter.paused"] = "Paused", ["filter.error"] = "Error",
            ["live.meta"] = "Checked {0} · next check in ~{1} min", ["justnow"] = "just now", ["minago"] = "{0} min ago",
            ["live.empty.filter"] = "No accounts in this state. Choose “All” to see every account.",
            ["live.empty.title"] = "Welcome!", ["live.empty.desc"] = "Add a Twitch account, pick favourite games and the bot will start watching streams. It finds new campaigns and claims rewards automatically.",
            ["live.empty.add"] = "Add account", ["live.empty.settings"] = "Open settings",
            ["status.watching"] = "Watching", ["status.seeking"] = "Seeking", ["status.paused"] = "Paused", ["status.idle"] = "Idle",
            ["status.error"] = "Error", ["status.auth"] = "Sign in needed",
            ["card.journal"] = "Journal", ["card.pause.tip"] = "Pause this account", ["card.resume.tip"] = "Resume this account",
            ["card.watch.channel"] = "Watching channel", ["card.no.channel"] = "No channel yet", ["card.no.campaign"] = "Campaign is not selected yet",
            ["card.no.reward"] = "Reward is not selected yet", ["card.seeking"] = "Looking for a suitable stream and campaign…",
            ["card.idle"] = "Idle: {0}", ["card.paused.until"] = "Paused until {0}", ["card.seeking.detail"] = "Checking campaigns and favourite games in the background",
            ["card.error"] = "Error: {0}", ["card.error.retry"] = "Retrying in {1} · Error: {0}", ["retry.min"] = "~{0} min", ["retry.sec"] = "~{0} s", ["retry.soon"] = "soon", ["card.auth"] = "Session expired. Sign in again to continue farming.",
            ["unit.min"] = "min", ["card.percent.remaining"] = "{0}% · ~{1} min left", ["card.less.min"] = "<1 min left", ["card.percent"] = "{0}%",
            ["events.title"] = "Recent events", ["events.today"] = "today", ["events.empty"] = "Rewards and important events will appear here as soon as the bot gets them.",
            ["events.claimed"] = "Reward received: {0}", ["events.code"] = "Reward code received: {0}",
            ["inventory.title"] = "Inventory", ["inventory.open"] = "Open", ["inventory.campaigns"] = "campaigns", ["inventory.drops"] = "drops", ["inventory.rewards"] = "rewards",
            ["inventory.note"] = "Data from the Twitch inventory. The bot looks for new campaigns of favourite games by itself every ~15 minutes.",
            ["inv.sub"] = "Campaigns and rewards from your account · updated {0}", ["inv.refresh"] = "Refresh", ["inv.refreshing"] = "Refreshing…",
            ["inv.search"] = "Search games and rewards…", ["inv.filter.all"] = "All", ["inv.filter.progress"] = "In progress", ["inv.filter.ready"] = "Ready to claim", ["inv.filter.earned"] = "Earned",
            ["inv.updated.auto"] = "Auto refresh every 5 minutes", ["inv.section.progress"] = "In progress", ["inv.section.ready"] = "Ready to claim", ["inv.section.earned"] = "Earned", ["inv.section.events"] = "Game events",
            ["inv.empty"] = "Nothing found. Change the search or filter, or refresh the inventory.", ["inv.update"] = "updated {0}",
            ["inv.detail.empty"] = "Select a reward in the tree to see details.", ["inv.detail.account"] = "Account", ["inv.detail.channel"] = "Channel",
            ["inv.detail.autoclaim"] = "Auto claim", ["inv.detail.updated"] = "Updated", ["inv.detail.on"] = "enabled", ["inv.detail.off"] = "disabled", ["inv.detail.claimed"] = "already claimed",
            ["inv.note.autoclaim"] = "The reward is claimed automatically once the required watch time is reached.",
            ["inv.note.claimed"] = "The reward is already in your Twitch inventory. The reward code is never written to the log.",
            ["inv.chip.progress"] = "In progress", ["inv.chip.claimed"] = "Claimed", ["inv.chip.ready"] = "Ready to claim", ["inv.chip.skipped"] = "Skipped",
            ["inv.chip.subonly"] = "Sub-only", ["inv.subonly.detail"] = "Only for subscribers: the bot skips this reward and does not waste time on it.",
            ["inv.campaign.progress"] = "{0} / {1}", ["inv.reward.progress"] = "{0} / {1} {2} · {3}%", ["inv.expires"] = "until {0}", ["inv.received"] = "received {0}",
            ["inv.claim.empty"] = "Select a campaign or reward to see details.",
            ["journal.title"] = "Journal", ["journal.sub"] = "Account events · debug lines are hidden by default", ["journal.copy"] = "Copy", ["journal.folder"] = "Logs folder",
            ["journal.debug"] = "Show debug lines", ["journal.all"] = "All", ["journal.lines"] = "{0} lines", ["journal.empty"] = "No log lines yet.",
            ["journal.foot"] = "File logs always contain debug · DBG lines are hidden in this window", ["journal.copied"] = "Journal copied to clipboard",
            ["rewards.title"] = "Rewards", ["rewards.sub"] = "History of rewards and codes on this device", ["rewards.export"] = "Export to CSV",
            ["rewards.stat.local"] = "On this device", ["rewards.stat.codes"] = "Reward codes", ["rewards.stat.inventory"] = "In Twitch inventory",
            ["rewards.info"] = "Why the history is short. Twitch only returns rewards from the inventory and dashboard, there is no full history through the API. This is the local history stored on this computer; reward codes are not written to the log.",
            ["rewards.col.date"] = "Date", ["rewards.col.account"] = "Account", ["rewards.col.game"] = "Game", ["rewards.col.reward"] = "Reward", ["rewards.col.code"] = "Code", ["rewards.col.status"] = "Status",
            ["rewards.no.code"] = "no code", ["rewards.claimed"] = "Received", ["rewards.empty"] = "No rewards on this device yet. When the bot claims a reward, it will appear here.",
            ["rewards.export.ok"] = "History exported", ["rewards.export.fail"] = "Unable to export history", ["rewards.export.empty"] = "Nothing to export yet.",
            ["accounts.title"] = "Accounts", ["accounts.sub"] = "{0} accounts · {1} active · tokens are stored locally",
            ["accounts.add"] = "Add account", ["accounts.session.active"] = "Session active", ["accounts.session.unknown"] = "Not started",
            ["accounts.action.journal"] = "Journal", ["accounts.action.relogin"] = "Sign in again", ["accounts.action.remove"] = "Remove",
            ["accounts.fav.title"] = "Favourite games", ["accounts.fav.sub"] = "Auto-seed and proactive search check these games every ~15 minutes and start new campaigns by themselves.",
            ["accounts.fav.change"] = "Edit", ["accounts.fav.empty"] = "No favourite games selected yet. Add them in settings.",
            ["accounts.remove.confirm"] = "Remove account {0} from the bot? Its tokens will be deleted from config.json. This cannot be undone.",
            ["accounts.remove.title"] = "Remove account", ["accounts.status.watching"] = "Watching {0} · {1} · {2} / {3} min",
            ["accounts.status.other"] = "Status: {0}", ["accounts.added.hint"] = "The device code flow window will open. Enter the code on twitch.tv/activate.",
            ["settings.title"] = "Settings", ["settings.sub"] = "Changes are saved automatically", ["settings.saved"] = "Saved",
            ["settings.nav.general"] = "General", ["settings.nav.notifications"] = "Notifications", ["settings.nav.schedule"] = "Schedule",
            ["settings.nav.avoid"] = "Avoided games", ["settings.nav.backup"] = "Backups", ["settings.nav.updates"] = "Updates",
            ["settings.section.main"] = "GENERAL", ["settings.lang"] = "Interface language", ["settings.lang.desc"] = "Switches on the fly · System = Russian on Russian Windows, otherwise English",
            ["settings.lang.system"] = "System",
            ["settings.section.launch"] = "LAUNCH", ["settings.startup"] = "Launch on Windows startup", ["settings.startup.desc"] = "The bot starts together with the system",
            ["settings.minimize"] = "Minimize to tray", ["settings.minimize.desc"] = "Hiding the window keeps the bot running in the tray",
            ["settings.closetotray"] = "Close window to tray", ["settings.closetotray.desc"] = "The X button hides the window, the bot keeps working",
            ["settings.section.farm"] = "FARMING", ["settings.favourites"] = "Only favourite games", ["settings.favourites.desc"] = "Ignore campaigns of games outside the favourite list",
            ["settings.choosegames"] = "Choose games", ["settings.updates.startup"] = "Check for updates on startup", ["settings.updates.startup.desc"] = "Requests the latest release from GitHub when the bot starts",
            ["settings.section.extra"] = "ADVANCED", ["settings.hotkeys"] = "Hotkeys", ["settings.hotkeys.desc"] = "Disabled by default, enable them here manually",
            ["settings.debug"] = "Show debug messages in the journal", ["settings.debug.desc"] = "DBG lines in the journal window; file logs always receive them",
            ["settings.foot"] = "Settings are saved automatically to config.json", ["settings.all"] = "All settings…",
            ["settings.proto.section"] = "Section “{0}” opens in the full settings window. The prototype shows the General section.",
            ["settings.lang.en"] = "English", ["settings.lang.ru"] = "Русский",
            ["status.updated"] = "Inventory updated {0} · auto refresh every 5 min", ["status.busy"] = "Refreshing inventory…",
            ["status.checked"] = "Campaigns checked, no errors", ["status.refreshed"] = "Inventory refreshed",
            ["inv.expandAll"] = "Expand all", ["inv.collapseAll"] = "Collapse all",
            ["fav.title"] = "Favourite games", ["fav.sub"] = "Games the bot should watch. Order matters: it checks the list top to bottom.",
            ["fav.count"] = "{0} games", ["fav.empty"] = "The list is empty. Add the games the bot should watch.",
            ["fav.placeholder"] = "For example, Marvel Rivals", ["fav.add"] = "Add", ["fav.done"] = "Done",
            ["fav.hint"] = "Enter adds a game. Use the arrows to change priority.", ["fav.exists"] = "This game is already in the list",
            ["fav.added"] = "Added", ["fav.removed"] = "Removed", ["fav.saveFailed"] = "Unable to save the list.",
            ["fav.overview.empty"] = "No favourite games yet. Add the games the bot should watch.",
            ["settings.notif.intro"] = "Notifications are sent to Discord, Telegram and/or a generic webhook. Empty fields are disabled.",
            ["settings.notif.webhook"] = "Discord webhook URL", ["settings.notif.webhook.desc"] = "Webhook URL of a Discord channel",
            ["settings.notif.tgToken"] = "Telegram bot token", ["settings.notif.tgToken.desc"] = "Token issued by @BotFather",
            ["settings.notif.tgChat"] = "Telegram chat ID", ["settings.notif.tgChat.desc"] = "Where the bot should send messages",
            ["settings.notif.generic"] = "Generic webhook URL", ["settings.notif.generic.desc"] = "POST JSON to your own server",
            ["settings.notif.condensed"] = "Condensed notifications", ["settings.notif.condensed.desc"] = "Combine several events into one message",
            ["settings.notif.test"] = "Test notifications", ["settings.notif.test.desc"] = "Send a test message to the configured channels",
            ["settings.sched.enable"] = "Enable daily schedule", ["settings.sched.enable.desc"] = "Outside the window the bot does not watch streams",
            ["settings.sched.start"] = "Start time", ["settings.sched.start.desc"] = "24-hour format, HH:mm",
            ["settings.sched.end"] = "End time", ["settings.sched.end.desc"] = "For example 23:00",
            ["settings.sched.note"] = "Outside the schedule window accounts are paused. If the start is later than the end, the window crosses midnight.",
            ["settings.avoid.note"] = "Games in this list are skipped when choosing drops.",
            ["settings.avoid.placeholder"] = "Game name", ["settings.avoid.add"] = "Add", ["settings.avoid.remove"] = "Remove",
            ["settings.avoid.empty"] = "The list is empty. Add games to avoid.",
            ["settings.backup.note"] = "Profile export contains preferences only, no tokens. A full backup contains all settings including secrets, so keep it private.",
            ["settings.backup.exportProfile"] = "Export profile (no secrets)", ["settings.backup.exportProfile.desc"] = "Preferences, games and language without tokens or webhook URLs",
            ["settings.backup.importProfile"] = "Import profile", ["settings.backup.importProfile.desc"] = "Apply preferences while keeping existing tokens",
            ["settings.backup.full"] = "Full backup (includes tokens)", ["settings.backup.full.desc"] = "All settings including accounts and secrets",
            ["settings.backup.restore"] = "Restore full backup", ["settings.backup.restore.desc"] = "Replace all settings from a backup file",
            ["settings.backup.openFolder"] = "Open data folder", ["settings.backup.openFolder.desc"] = "config.json, logs and backups",
            ["settings.updates.current"] = "Current version", ["settings.updates.currentValue"] = "1.3.0 · Core 1.3.0",
            ["settings.updates.check"] = "Check for updates", ["settings.updates.check.desc"] = "Request the latest release from GitHub",
            ["settings.updates.openRelease"] = "Open releases page", ["settings.updates.openRelease.desc"] = "Open GitHub releases in the browser",
            ["settings.updates.idle"] = "Press “Check for updates” to see if a new version is available.",
            ["settings.updates.checking"] = "Checking for updates…", ["settings.updates.uptodate"] = "You have the latest version.",
            ["settings.updates.available"] = "Version {0} is available.", ["settings.updates.failed"] = "Unable to check for updates. Details are in the log.",
            ["settings.updates.notes"] = "What's new:", ["settings.saveFailed"] = "Unable to save the setting.",
            ["settings.validation.url"] = "Enter a valid http:// or https:// URL.", ["settings.validation.time"] = "Use HH:mm format (00:00–23:59).",
            ["dialog.ok"] = "OK", ["dialog.cancel"] = "Cancel"
        };

        private static readonly Dictionary<string, string> Ru = new(StringComparer.Ordinal)
        {
            ["nav.live"] = "Эфир", ["nav.inventory"] = "Инвентарь", ["nav.rewards"] = "Награды", ["nav.journal"] = "Журнал",
            ["nav.accounts"] = "Аккаунты", ["nav.settings"] = "Настройки", ["nav.about"] = "О программе", ["proto"] = "прототип",
            ["about.title"] = "О программе", ["about.sub"] = "Сведения о приложении и авторе",
            ["about.appName"] = "Twitch Drops Bot",
            ["about.tagline"] = "Автоматический фарм Twitch Drops для Windows, консоли и Linux. Сделано с заботой и на .NET 8.",
            ["about.authorLabel"] = "Автор", ["about.versionLabel"] = "Версия", ["about.coreLabel"] = "Core",
            ["about.releaseLabel"] = "Дата релиза", ["about.checkUpdates"] = "Проверить обновления",
            ["about.github"] = "Репозиторий GitHub", ["about.releases"] = "Релизы",
            ["about.sealCaption"] = "Официальный тюлень-смотритель эфира",
            ["about.updatesIdle"] = "Нажмите «Проверить обновления», чтобы узнать, есть ли новая версия.",
            ["about.openFailed"] = "Не удалось открыть ссылку в браузере",
            ["pause"] = "Пауза", ["resume"] = "Возобновить", ["pause.menu.title"] = "ПРИОСТАНОВИТЬ ВСЕ АККАУНТЫ",
            ["pause.10"] = "Пауза на 10 минут", ["pause.60"] = "Пауза на 1 час", ["pause.480"] = "Пауза на 8 часов",
            ["theme.tip"] = "Переключить светлую / тёмную тему", ["tray.tip"] = "Свернуть в трей", ["close.tip"] = "Закрыть приложение",
            ["top.running"] = "Работает · {0} из {1} смотрят", ["top.seeking"] = "Работает · ищем кампании",
            ["top.paused"] = "Пауза · аккаунты не смотрят", ["top.attention"] = "Требует внимания · {0}",
            ["top.idle"] = "Простой · {0} из {1} аккаунтов", ["top.noads"] = "Аккаунтов пока нет",
            ["live.title"] = "Эфир", ["live.sub.watching"] = "Бот работает: {0} из {1} аккаунтов смотрят стримы",
            ["live.sub.paused"] = "Бот на паузе: аккаунты не смотрят стримы, прогресс остановлен",
            ["live.sub.attention"] = "Нужно внимание: {0} аккаунт(ов). Остальные продолжают работать.",
            ["live.sub.seeking"] = "Бот работает и ищет подходящие кампании",
            ["live.sub.empty"] = "Добавьте Twitch-аккаунт, чтобы начать получать дропы",
            ["live.banner.paused"] = "Бот на паузе{0}. Аккаунты не смотрят стримы, прогресс остановлен. Нажмите «Возобновить», чтобы продолжить.",
            ["live.check"] = "Проверить кампании", ["live.checking"] = "Проверяем…",
            ["filter.all"] = "Все", ["filter.watching"] = "Смотрят", ["filter.seeking"] = "Ищут", ["filter.paused"] = "Пауза", ["filter.error"] = "Ошибка",
            ["live.meta"] = "Проверено {0} · следующая через ~{1} мин", ["justnow"] = "только что", ["minago"] = "{0} мин назад",
            ["live.empty.filter"] = "Нет аккаунтов в этом статусе. Выберите «Все», чтобы увидеть оба аккаунта.",
            ["live.empty.title"] = "Добро пожаловать!", ["live.empty.desc"] = "Добавьте Twitch-аккаунт, выберите любимые игры, и бот начнёт смотреть стримы. Новые кампании он находит сам и забирает награды автоматически.",
            ["live.empty.add"] = "Добавить аккаунт", ["live.empty.settings"] = "Открыть настройки",
            ["status.watching"] = "Смотрит", ["status.seeking"] = "Ищет", ["status.paused"] = "Пауза", ["status.idle"] = "Простой",
            ["status.error"] = "Ошибка", ["status.auth"] = "Нужно войти",
            ["card.journal"] = "Журнал", ["card.pause.tip"] = "Пауза для этого аккаунта", ["card.resume.tip"] = "Возобновить аккаунт",
            ["card.watch.channel"] = "Смотрит канал", ["card.no.channel"] = "Канал не выбран", ["card.no.campaign"] = "Кампания пока не выбрана",
            ["card.no.reward"] = "Награда пока не выбрана", ["card.seeking"] = "Ищет подходящий стрим и кампанию…",
            ["card.idle"] = "Простой: {0}", ["card.paused.until"] = "Пауза до {0}", ["card.seeking.detail"] = "Проверяет кампании и любимые игры в фоне",
            ["card.error"] = "Ошибка: {0}", ["card.error.retry"] = "Повторю попытку через {1} · Ошибка: {0}", ["retry.min"] = "~{0} мин", ["retry.sec"] = "~{0} сек", ["retry.soon"] = "скоро", ["card.auth"] = "Сессия истекла. Войдите в аккаунт заново, чтобы продолжить фарм.",
            ["unit.min"] = "мин", ["card.percent.remaining"] = "{0}% · ещё ~{1} мин", ["card.less.min"] = "<1 мин", ["card.percent"] = "{0}%",
            ["events.title"] = "Последние события", ["events.today"] = "сегодня", ["events.empty"] = "Здесь появятся награды и важные события, как только бот их получит.",
            ["events.claimed"] = "Награда получена: {0}", ["events.code"] = "Получен код награды: {0}",
            ["inventory.title"] = "Инвентарь", ["inventory.open"] = "Открыть", ["inventory.campaigns"] = "кампаний", ["inventory.drops"] = "дропа", ["inventory.rewards"] = "наград",
            ["inventory.note"] = "Данные из инвентаря Twitch. Новые кампании любимых игр бот ищет сам раз в ~15 минут.",
            ["inv.sub"] = "Кампании и награды из вашего аккаунта · обновлено {0}", ["inv.refresh"] = "Обновить", ["inv.refreshing"] = "Обновляем…",
            ["inv.search"] = "Поиск по играм и наградам…", ["inv.filter.all"] = "Все", ["inv.filter.progress"] = "В процессе", ["inv.filter.ready"] = "Готово к получению", ["inv.filter.earned"] = "Получено",
            ["inv.updated.auto"] = "Автообновление раз в 5 минут", ["inv.section.progress"] = "В процессе", ["inv.section.ready"] = "Готово к получению", ["inv.section.earned"] = "Получено", ["inv.section.events"] = "Game events",
            ["inv.empty"] = "Ничего не найдено. Измените поиск или фильтр либо обновите инвентарь.", ["inv.update"] = "обновлено {0}",
            ["inv.detail.empty"] = "Выберите награду в дереве, чтобы увидеть подробности.", ["inv.detail.account"] = "Аккаунт", ["inv.detail.channel"] = "Канал",
            ["inv.detail.autoclaim"] = "Автоклейм", ["inv.detail.updated"] = "Обновлено", ["inv.detail.on"] = "включён", ["inv.detail.off"] = "выключен", ["inv.detail.claimed"] = "уже забрано",
            ["inv.note.autoclaim"] = "Награда заберётся автоматически после достижения нужного времени просмотра.",
            ["inv.note.claimed"] = "Награда уже в инвентаре Twitch. Код награды не пишется в журнал.",
            ["inv.chip.progress"] = "В процессе", ["inv.chip.claimed"] = "Получено", ["inv.chip.ready"] = "Готово к получению", ["inv.chip.skipped"] = "Пропущено",
            ["inv.chip.subonly"] = "Только подписка", ["inv.subonly.detail"] = "Награда только для подписчиков: бот пропускает её и не тратит на неё время.",
            ["inv.campaign.progress"] = "{0} / {1}", ["inv.reward.progress"] = "{0} / {1} {2} · {3}%", ["inv.expires"] = "до {0}", ["inv.received"] = "забрано {0}",
            ["inv.claim.empty"] = "Выберите кампанию или награду, чтобы увидеть подробности.",
            ["journal.title"] = "Журнал", ["journal.sub"] = "События аккаунтов · отладочные строки скрыты по умолчанию", ["journal.copy"] = "Копировать", ["journal.folder"] = "Папка логов",
            ["journal.debug"] = "Показывать отладочные строки", ["journal.all"] = "Все", ["journal.lines"] = "{0} строк", ["journal.empty"] = "Записей в журнале пока нет.",
            ["journal.foot"] = "Файловые логи пишут debug всегда · в этом окне строки DBG скрыты", ["journal.copied"] = "Журнал скопирован в буфер обмена",
            ["rewards.title"] = "Награды", ["rewards.sub"] = "История наград и кодов на этом устройстве", ["rewards.export"] = "Экспорт в CSV",
            ["rewards.stat.local"] = "На этом устройстве", ["rewards.stat.codes"] = "Кодов наград", ["rewards.stat.inventory"] = "В инвентаре Twitch",
            ["rewards.info"] = "Почему история небольшая. Twitch отдаёт только награды из инвентаря и дашборда, полной истории через API нет. Здесь хранится локальная история на этом компьютере; коды наград в журнал не пишутся.",
            ["rewards.col.date"] = "Дата", ["rewards.col.account"] = "Аккаунт", ["rewards.col.game"] = "Игра", ["rewards.col.reward"] = "Награда", ["rewards.col.code"] = "Код", ["rewards.col.status"] = "Статус",
            ["rewards.no.code"] = "нет кода", ["rewards.claimed"] = "Получено", ["rewards.empty"] = "Наград на этом устройстве пока нет. Когда бот заберёт награду, она появится здесь.",
            ["rewards.export.ok"] = "История экспортирована", ["rewards.export.fail"] = "Не удалось экспортировать историю", ["rewards.export.empty"] = "Пока нечего экспортировать.",
            ["accounts.title"] = "Аккаунты", ["accounts.sub"] = "{0} аккаунта · {1} активны · токены хранятся локально",
            ["accounts.add"] = "Добавить аккаунт", ["accounts.session.active"] = "Сессия активна", ["accounts.session.unknown"] = "Не запущен",
            ["accounts.action.journal"] = "Журнал", ["accounts.action.relogin"] = "Переавторизовать", ["accounts.action.remove"] = "Удалить",
            ["accounts.fav.title"] = "Любимые игры", ["accounts.fav.sub"] = "Автозасев и проактивный поиск проверяют эти игры раз в ~15 минут и сами запускают новые кампании.",
            ["accounts.fav.change"] = "Изменить", ["accounts.fav.empty"] = "Любимые игры пока не выбраны. Добавьте их в настройках.",
            ["accounts.remove.confirm"] = "Удалить аккаунт {0} из бота? Его токены будут удалены из config.json. Это действие нельзя отменить.",
            ["accounts.remove.title"] = "Удаление аккаунта", ["accounts.status.watching"] = "Смотрит {0} · {1} · {2} / {3} мин",
            ["accounts.status.other"] = "Статус: {0}", ["accounts.added.hint"] = "Откроется окно Device Flow. Введите код на twitch.tv/activate.",
            ["settings.title"] = "Настройки", ["settings.sub"] = "Изменения сохраняются автоматически", ["settings.saved"] = "Сохранено",
            ["settings.nav.general"] = "Общие", ["settings.nav.notifications"] = "Уведомления", ["settings.nav.schedule"] = "Расписание",
            ["settings.nav.avoid"] = "Избегаемые игры", ["settings.nav.backup"] = "Резервные копии", ["settings.nav.updates"] = "Обновления",
            ["settings.section.main"] = "ОСНОВНОЕ", ["settings.lang"] = "Язык интерфейса", ["settings.lang.desc"] = "Переключается на лету · Системный = русский для русской Windows, иначе English",
            ["settings.lang.system"] = "Системный",
            ["settings.section.launch"] = "ЗАПУСК", ["settings.startup"] = "Автозапуск с Windows", ["settings.startup.desc"] = "Бот стартует вместе с системой",
            ["settings.minimize"] = "Сворачивать в трей", ["settings.minimize.desc"] = "Свёрнутое окно не мешает, бот продолжает работать",
            ["settings.closetotray"] = "Закрывать окно в трей", ["settings.closetotray.desc"] = "Крестик прячет окно, бот продолжает работать",
            ["settings.section.farm"] = "ФАРМ", ["settings.favourites"] = "Только любимые игры", ["settings.favourites.desc"] = "Игнорировать кампании игр вне списка избранных",
            ["settings.choosegames"] = "Выбрать игры", ["settings.updates.startup"] = "Проверять обновления при запуске", ["settings.updates.startup.desc"] = "Запрашивает последний релиз с GitHub при запуске бота",
            ["settings.section.extra"] = "ДОПОЛНИТЕЛЬНО", ["settings.hotkeys"] = "Горячие клавиши", ["settings.hotkeys.desc"] = "Выключены по умолчанию, включаются здесь вручную",
            ["settings.debug"] = "Показывать отладочные сообщения в журнале", ["settings.debug.desc"] = "Строки DBG в окне журнала; в файлы логов они пишутся всегда",
            ["settings.foot"] = "Настройки сохраняются автоматически в config.json", ["settings.all"] = "Все настройки…",
            ["settings.proto.section"] = "Раздел «{0}» открывается в полном окне настроек. В прототипе показан раздел «Общие».",
            ["settings.lang.en"] = "English", ["settings.lang.ru"] = "Русский",
            ["status.updated"] = "Инвентарь обновлён {0} · автообновление раз в 5 мин", ["status.busy"] = "Обновляем инвентарь…",
            ["status.checked"] = "Кампании проверены, ошибок нет", ["status.refreshed"] = "Инвентарь обновлён",
            ["inv.expandAll"] = "Развернуть все", ["inv.collapseAll"] = "Свернуть все",
            ["fav.title"] = "Любимые игры", ["fav.sub"] = "Игры, которые бот должен смотреть. Порядок важен: проверка идёт сверху вниз.",
            ["fav.count"] = "{0} игр", ["fav.empty"] = "Список пуст. Добавьте игры, которые бот должен смотреть.",
            ["fav.placeholder"] = "Например, Marvel Rivals", ["fav.add"] = "Добавить", ["fav.done"] = "Готово",
            ["fav.hint"] = "Enter добавляет игру. Стрелками меняйте приоритет.", ["fav.exists"] = "Эта игра уже в списке",
            ["fav.added"] = "Добавлено", ["fav.removed"] = "Удалено", ["fav.saveFailed"] = "Не удалось сохранить список.",
            ["fav.overview.empty"] = "Любимые игры пока не выбраны. Добавьте игры, которые бот должен просматривать.",
            ["settings.notif.intro"] = "Уведомления приходят в Discord, Telegram и/или универсальный webhook. Пустые поля отключены.",
            ["settings.notif.webhook"] = "Discord webhook URL", ["settings.notif.webhook.desc"] = "Ссылка на webhook канала Discord",
            ["settings.notif.tgToken"] = "Токен бота Telegram", ["settings.notif.tgToken.desc"] = "Токен, который выдаёт @BotFather",
            ["settings.notif.tgChat"] = "ID чата Telegram", ["settings.notif.tgChat.desc"] = "Куда бот будет присылать сообщения",
            ["settings.notif.generic"] = "Универсальный webhook URL", ["settings.notif.generic.desc"] = "POST JSON на ваш сервер",
            ["settings.notif.condensed"] = "Короткие уведомления", ["settings.notif.condensed.desc"] = "Сжимать несколько событий в одно сообщение",
            ["settings.notif.test"] = "Проверить уведомления", ["settings.notif.test.desc"] = "Отправить тестовое сообщение по настроенным каналам",
            ["settings.sched.enable"] = "Расписание включено", ["settings.sched.enable.desc"] = "Вне окна бот не смотрит стримы",
            ["settings.sched.start"] = "Время начала", ["settings.sched.start.desc"] = "Формат 24 часа, ЧЧ:ММ",
            ["settings.sched.end"] = "Время окончания", ["settings.sched.end.desc"] = "Например 23:00",
            ["settings.sched.note"] = "Вне окна расписания аккаунты находятся на паузе. Если начало позже окончания, окно переходит через полночь.",
            ["settings.avoid.note"] = "Игры из этого списка бот пропускает при выборе дропов.",
            ["settings.avoid.placeholder"] = "Название игры", ["settings.avoid.add"] = "Добавить", ["settings.avoid.remove"] = "Удалить",
            ["settings.avoid.empty"] = "Список пуст. Добавьте игры, которые нужно избегать.",
            ["settings.backup.note"] = "Экспорт профиля содержит только настройки без токенов. Полный бэкап содержит все данные, включая секреты, поэтому храните его приватно.",
            ["settings.backup.exportProfile"] = "Экспорт профиля (без секретов)", ["settings.backup.exportProfile.desc"] = "Настройки, игры и язык без токенов и webhook URL",
            ["settings.backup.importProfile"] = "Импорт профиля", ["settings.backup.importProfile.desc"] = "Применить настройки, сохранив существующие токены",
            ["settings.backup.full"] = "Полный бэкап (с токенами)", ["settings.backup.full.desc"] = "Все настройки, включая аккаунты и секреты",
            ["settings.backup.restore"] = "Восстановить полный бэкап", ["settings.backup.restore.desc"] = "Заменить все настройки данными из файла",
            ["settings.backup.openFolder"] = "Открыть папку данных", ["settings.backup.openFolder.desc"] = "config.json, логи и резервные копии",
            ["settings.updates.current"] = "Текущая версия", ["settings.updates.currentValue"] = "1.3.0 · Core 1.3.0",
            ["settings.updates.check"] = "Проверить обновления", ["settings.updates.check.desc"] = "Запросить последний релиз с GitHub",
            ["settings.updates.openRelease"] = "Открыть страницу релизов", ["settings.updates.openRelease.desc"] = "Открыть релизы GitHub в браузере",
            ["settings.updates.idle"] = "Нажмите «Проверить обновления», чтобы узнать, есть ли новая версия.",
            ["settings.updates.checking"] = "Проверяем обновления…", ["settings.updates.uptodate"] = "У вас последняя версия.",
            ["settings.updates.available"] = "Доступна версия {0}.", ["settings.updates.failed"] = "Не удалось проверить обновления. Подробности в журнале.",
            ["settings.updates.notes"] = "Что нового:", ["settings.saveFailed"] = "Не удалось сохранить настройку.",
            ["settings.validation.url"] = "Нужен корректный http:// или https:// URL.", ["settings.validation.time"] = "Время в формате ЧЧ:ММ (00:00–23:59).",
            ["dialog.ok"] = "ОК", ["dialog.cancel"] = "Отмена"
        };

        public static string T(string key, params object[] args)
        {
            var dictionary = LocalizationService.IsRussian ? Ru : En;
            if (!dictionary.TryGetValue(key, out var template) && !En.TryGetValue(key, out template))
                template = key;
            if (args is null || args.Length == 0)
                return template;
            try
            {
                return string.Format(CultureInfo.CurrentCulture, template, args);
            }
            catch
            {
                return template;
            }
        }
    }
}
