using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace SleepWhenDone
{
    internal static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(16, 18, 31);
        public static readonly Color Card = Color.FromArgb(26, 29, 51);
        public static readonly Color CardHi = Color.FromArgb(33, 37, 64);
        public static readonly Color Inset = Color.FromArgb(20, 23, 41);
        public static readonly Color Border = Color.FromArgb(44, 49, 82);
        public static readonly Color Grid = Color.FromArgb(38, 43, 72);
        public static readonly Color Text = Color.FromArgb(234, 236, 248);
        public static readonly Color Dim = Color.FromArgb(146, 151, 186);
        public static readonly Color Faint = Color.FromArgb(98, 104, 140);
        public static readonly Color Accent = Color.FromArgb(129, 140, 248);
        public static readonly Color Accent2 = Color.FromArgb(34, 211, 238);
        public static readonly Color Good = Color.FromArgb(52, 211, 153);
        public static readonly Color Warn = Color.FromArgb(251, 191, 36);
        public static readonly Color Bad = Color.FromArgb(248, 113, 113);
        public static readonly Color Loss = Color.FromArgb(239, 68, 68);


        public static Color A(Color c, int a) => Color.FromArgb(Math.Max(0, Math.Min(255, a)), c);
        public static Color Mix(Color a, Color b, float t) =>
            Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

        static readonly Dictionary<string, Font> _fonts = new Dictionary<string, Font>();
        /// <summary>Font sized in logical pixels (the view's transform handles DPI).</summary>
        public static Font F(float px, FontStyle st = FontStyle.Regular, string family = "Segoe UI")
        {
            var key = family + px + st;
            if (!_fonts.TryGetValue(key, out var f))
            {
                try { f = new Font(family, px, st, GraphicsUnit.Pixel); }
                catch { f = new Font("Segoe UI", px, st, GraphicsUnit.Pixel); }
                _fonts[key] = f;
            }
            return f;
        }
        public static Font Semi(float px) => F(px, FontStyle.Regular, "Segoe UI Semibold");
        public static Font Bold(float px) => F(px, FontStyle.Bold);
        public static Font Light(float px) => F(px, FontStyle.Regular, "Segoe UI Light");

        static Icon _appIcon;
        public static Icon AppIcon
        {
            get
            {
                if (_appIcon == null)
                {
                    using (var s = typeof(Theme).Assembly.GetManifestResourceStream("SleepWhenDone.ico"))
                        _appIcon = s != null ? new Icon(s) : SystemIcons.Application;
                }
                return _appIcon;
            }
        }
        static readonly Dictionary<int, Bitmap> _iconBmps = new Dictionary<int, Bitmap>();
        public static Bitmap AppIconBitmap(int size)
        {
            if (!_iconBmps.TryGetValue(size, out var b))
            {
                using (var ic = new Icon(AppIcon, size, size)) b = ic.ToBitmap();
                _iconBmps[size] = b;
            }
            return b;
        }
    }

    internal static class Draw
    {
        public static readonly StringFormat Typo = MakeTypo();
        static StringFormat MakeTypo()
        {
            var f = (StringFormat)StringFormat.GenericTypographic.Clone();
            f.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap;
            f.Trimming = StringTrimming.EllipsisCharacter;
            return f;
        }

        public static void Setup(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        }

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            if (rad <= 0.5f) { p.AddRectangle(r); return p; }
            float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void FillRound(Graphics g, RectangleF r, float rad, Color c)
        {
            using (var p = Round(r, rad)) using (var b = new SolidBrush(c)) g.FillPath(b, p);
        }
        public static void StrokeRound(Graphics g, RectangleF r, float rad, Color c, float w = 1)
        {
            using (var p = Round(r, rad)) using (var pen = new Pen(c, w)) g.DrawPath(pen, p);
        }

        public static SizeF Measure(Graphics g, string s, Font f) => g.MeasureString(s ?? "", f, 10000, Typo);

        /// <summary>Draws text with its top-left at (x,y); returns width.</summary>
        public static float Text(Graphics g, string s, Font f, Color c, float x, float y)
        {
            using (var b = new SolidBrush(c)) g.DrawString(s, f, b, x, y, Typo);
            return Measure(g, s, f).Width;
        }
        public static void TextRight(Graphics g, string s, Font f, Color c, float right, float y)
        {
            var w = Measure(g, s, f).Width;
            Text(g, s, f, c, right - w, y);
        }
        public static void TextCenter(Graphics g, string s, Font f, Color c, RectangleF r)
        {
            var sz = Measure(g, s, f);
            Text(g, s, f, c, r.X + (r.Width - sz.Width) / 2, r.Y + (r.Height - sz.Height) / 2);
        }
        public static void TextClip(Graphics g, string s, Font f, Color c, RectangleF r)
        {
            using (var b = new SolidBrush(c)) g.DrawString(s, f, b, r, Typo);
        }
        /// <summary>Multi-line wrapped text inside r.</summary>
        public static void TextWrap(Graphics g, string s, Font f, Color c, RectangleF r)
        {
            using (var b = new SolidBrush(c))
            using (var sf = new StringFormat(StringFormat.GenericTypographic) { Trimming = StringTrimming.EllipsisWord })
                g.DrawString(s, f, b, r, sf);
        }

        public static void Dot(Graphics g, float cx, float cy, float r, Color c, bool glow = false)
        {
            if (glow)
                using (var b = new SolidBrush(Theme.A(c, 50))) g.FillEllipse(b, cx - r * 2, cy - r * 2, r * 4, r * 4);
            using (var b = new SolidBrush(c)) g.FillEllipse(b, cx - r, cy - r, r * 2, r * 2);
        }

        public static void Toggle(Graphics g, RectangleF r, bool on, bool hover)
        {
            var track = on ? Theme.Accent : (hover ? Theme.Border : Theme.Inset);
            FillRound(g, r, r.Height / 2, track);
            if (!on) StrokeRound(g, r, r.Height / 2, Theme.Border);
            float k = r.Height - 6;
            float x = on ? r.Right - 3 - k : r.X + 3;
            using (var b = new SolidBrush(on ? Color.White : Theme.Dim)) g.FillEllipse(b, x, r.Y + 3, k, k);
        }

        public static void Button(Graphics g, RectangleF r, string text, bool primary, bool hover, Font f = null)
        {
            f = f ?? Theme.Semi(13);
            Color bg = primary ? (hover ? Theme.Mix(Theme.Accent, Color.White, 0.15f) : Theme.Accent) : (hover ? Theme.CardHi : Theme.Card);
            FillRound(g, r, 9, bg);
            if (!primary) StrokeRound(g, r, 9, hover ? Theme.Faint : Theme.Border);
            TextCenter(g, text, f, primary ? Color.White : Theme.Text, r);
        }

        public static void Pill(Graphics g, RectangleF r, Color fill, Color border)
        {
            FillRound(g, r, r.Height / 2, fill);
            if (border != Color.Empty) StrokeRound(g, r, r.Height / 2, border);
        }

        // ---- small vector glyphs ----
        public static void Gear(Graphics g, float cx, float cy, float r, Color c)
        {
            using (var pen = new Pen(c, r * 0.32f))
            {
                g.DrawEllipse(pen, cx - r * 0.45f, cy - r * 0.45f, r * 0.9f, r * 0.9f);
                for (int i = 0; i < 8; i++)
                {
                    double a = i * Math.PI / 4;
                    g.DrawLine(pen, cx + (float)Math.Cos(a) * r * 0.62f, cy + (float)Math.Sin(a) * r * 0.62f,
                                    cx + (float)Math.Cos(a) * r * 0.98f, cy + (float)Math.Sin(a) * r * 0.98f);
                }
            }
        }
        public static void Plus(Graphics g, float cx, float cy, float r, Color c, float w = 2)
        {
            using (var pen = new Pen(c, w) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            { g.DrawLine(pen, cx - r, cy, cx + r, cy); g.DrawLine(pen, cx, cy - r, cx, cy + r); }
        }
        public static void Minus(Graphics g, float cx, float cy, float r, Color c, float w = 2)
        {
            using (var pen = new Pen(c, w) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLine(pen, cx - r, cy, cx + r, cy);
        }
        public static void Cross(Graphics g, float cx, float cy, float r, Color c, float w = 1.8f)
        {
            using (var pen = new Pen(c, w) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            { g.DrawLine(pen, cx - r, cy - r, cx + r, cy + r); g.DrawLine(pen, cx - r, cy + r, cx + r, cy - r); }
        }
        public static void Star(Graphics g, float cx, float cy, float r, Color c, bool filled)
        {
            var pts = new PointF[10];
            for (int i = 0; i < 10; i++)
            {
                double a = -Math.PI / 2 + i * Math.PI / 5;
                float rr = i % 2 == 0 ? r : r * 0.45f;
                pts[i] = new PointF(cx + (float)Math.Cos(a) * rr, cy + (float)Math.Sin(a) * rr);
            }
            if (filled) using (var b = new SolidBrush(c)) g.FillPolygon(b, pts);
            else using (var p = new Pen(c, 1.4f) { LineJoin = LineJoin.Round }) g.DrawPolygon(p, pts);
        }
        public static void Monitor(Graphics g, RectangleF r, Color c)
        {
            using (var pen = new Pen(c, 1.6f))
            {
                using (var p = Round(new RectangleF(r.X, r.Y, r.Width, r.Height * 0.72f), 2)) g.DrawPath(pen, p);
                g.DrawLine(pen, r.X + r.Width * 0.5f, r.Y + r.Height * 0.72f, r.X + r.Width * 0.5f, r.Bottom - 1);
                g.DrawLine(pen, r.X + r.Width * 0.25f, r.Bottom - 1, r.X + r.Width * 0.75f, r.Bottom - 1);
            }
        }
    }

    /// <summary>
    /// Base class for every owner-drawn surface. Everything is drawn in logical (96-dpi) units through a scale
    /// transform, so the same Render() serves per-monitor DPI and 2x screenshots.
    /// </summary>
    internal abstract class DrawView : Control
    {
        sealed class Hit { public RectangleF R; public string Id; public Action Click; }
        readonly List<Hit> _hits = new List<Hit>();
        string _hover;
        public float UiScale = 1f;
        protected bool Snapshotting;

        protected DrawView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Theme.Bg;
        }

        public SizeF LogicalSize => new SizeF(ClientSize.Width / UiScale, ClientSize.Height / UiScale);

        protected abstract void Render(Graphics g, SizeF size);

        protected bool Hover(string id) => !Snapshotting && _hover == id;

        protected void AddHit(RectangleF r, string id, Action click) => _hits.Add(new Hit { R = r, Id = id, Click = click });

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            Draw.Setup(g);
            g.ScaleTransform(UiScale, UiScale);
            _hits.Clear();
            Render(g, LogicalSize);
        }

        /// <summary>Renders this view into a bitmap at the given scale (used by --screenshot).</summary>
        public Bitmap Snapshot(SizeF logical, float scale, bool transparentCorners = false)
        {
            var bmp = new Bitmap((int)Math.Ceiling(logical.Width * scale), (int)Math.Ceiling(logical.Height * scale));
            using (var g = Graphics.FromImage(bmp))
            {
                Draw.Setup(g);
                if (!transparentCorners) g.Clear(BackColor);
                g.ScaleTransform(scale, scale);
                Snapshotting = true;
                try { Render(g, logical); } finally { Snapshotting = false; }
            }
            return bmp;
        }

        Hit At(Point p)
        {
            var lp = new PointF(p.X / UiScale, p.Y / UiScale);
            for (int i = _hits.Count - 1; i >= 0; i--) if (_hits[i].R.Contains(lp)) return _hits[i];
            return null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var h = At(e.Location);
            var id = h?.Id;
            Cursor = h?.Click != null ? Cursors.Hand : Cursors.Default;
            if (id != _hover) { _hover = id; Invalidate(); }
        }
        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover != null) { _hover = null; Invalidate(); }
        }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            var h = At(e.Location);
            if (h?.Click != null) { h.Click(); Invalidate(); }
        }
        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            // treat fast repeated clicks on steppers as clicks
            base.OnMouseDoubleClick(e);
            if (e.Button != MouseButtons.Left) return;
            var h = At(e.Location);
            if (h?.Click != null && h.Id != null && h.Id.StartsWith("step")) { h.Click(); Invalidate(); }
        }
        protected bool IsOverHit(Point p) => At(p)?.Click != null;
    }
}
