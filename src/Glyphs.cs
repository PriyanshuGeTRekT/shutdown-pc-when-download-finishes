using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace SleepWhenDone
{
    /// <summary>Small line-art icons, drawn in a box centred on (cx, cy) with half-size r.</summary>
    internal static class Glyphs
    {
        static Pen P(Color c, float w) => new Pen(c, w) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        static PointF Pt(float x, float y) => new PointF(x, y);

        public static void Trigger(Graphics g, TriggerKind k, float cx, float cy, float r, Color c)
        {
            switch (k)
            {
                case TriggerKind.Download: Download(g, cx, cy, r, c); break;
                case TriggerKind.Steam: Gamepad(g, cx, cy, r, c); break;
                case TriggerKind.ProcessExit: WindowClose(g, cx, cy, r, c); break;
                case TriggerKind.ProcessIdle: Chip(g, cx, cy, r, c); break;
                case TriggerKind.Folder: Folder(g, cx, cy, r, c); break;
                default: Clock(g, cx, cy, r, c); break;
            }
        }

        public static void Action(Graphics g, PowerAction a, float cx, float cy, float r, Color c)
        {
            switch (a)
            {
                case PowerAction.Shutdown: Power(g, cx, cy, r, c); break;
                case PowerAction.Restart: Restart(g, cx, cy, r, c); break;
                case PowerAction.Sleep: Moon(g, cx, cy, r, c); break;
                case PowerAction.Hibernate: Snow(g, cx, cy, r, c); break;
                case PowerAction.SignOut: SignOut(g, cx, cy, r, c); break;
                case PowerAction.Lock: Lock(g, cx, cy, r, c); break;
                default: Bell(g, cx, cy, r, c); break;
            }
        }

        public static void Download(Graphics g, float cx, float cy, float r, Color c)
        {
            using (var p = P(c, r * 0.17f))
            {
                g.DrawLine(p, cx, cy - r * 0.85f, cx, cy + r * 0.25f);
                g.DrawLines(p, new[] { Pt(cx - r * 0.42f, cy - r * 0.15f), Pt(cx, cy + r * 0.27f), Pt(cx + r * 0.42f, cy - r * 0.15f) });
                g.DrawLines(p, new[] { Pt(cx - r * 0.78f, cy + r * 0.4f), Pt(cx - r * 0.78f, cy + r * 0.8f), Pt(cx + r * 0.78f, cy + r * 0.8f), Pt(cx + r * 0.78f, cy + r * 0.4f) });
            }
        }

        static void Gamepad(Graphics g, float cx, float cy, float r, Color c)
        {
            using (var p = P(c, r * 0.15f))
            using (var path = new GraphicsPath())
            {
                float w = r * 1.9f, h = r * 1.15f, x = cx - w / 2, y = cy - h / 2;
                path.AddArc(x, y, h, h, 90, 180);
                path.AddArc(x + w - h, y, h, h, 270, 180);
                path.CloseFigure();
                g.DrawPath(p, path);
                g.DrawLine(p, x + h * 0.5f - r * 0.2f, cy, x + h * 0.5f + r * 0.2f, cy);
                g.DrawLine(p, x + h * 0.5f, cy - r * 0.2f, x + h * 0.5f, cy + r * 0.2f);
                using (var b = new SolidBrush(c))
                {
                    float d = r * 0.2f;
                    g.FillEllipse(b, x + w - h * 0.5f - d / 2 + r * 0.14f, cy - d / 2 - r * 0.12f, d, d);
                    g.FillEllipse(b, x + w - h * 0.5f - d / 2 - r * 0.14f, cy - d / 2 + r * 0.12f, d, d);
                }
            }
        }

        static void WindowClose(Graphics g, float cx, float cy, float r, Color c)
        {
            using (var p = P(c, r * 0.15f))
            {
                var rr = new RectangleF(cx - r * 0.9f, cy - r * 0.75f, r * 1.8f, r * 1.5f);
                using (var path = Draw.Round(rr, r * 0.25f)) g.DrawPath(p, path);
                g.DrawLine(p, rr.X, rr.Y + r * 0.42f, rr.Right, rr.Y + r * 0.42f);
                float x0 = cx, y0 = cy + r * 0.22f, k = r * 0.28f;
                g.DrawLine(p, x0 - k, y0 - k, x0 + k, y0 + k);
                g.DrawLine(p, x0 - k, y0 + k, x0 + k, y0 - k);
            }
        }

        static void Chip(Graphics g, float cx, float cy, float r, Color c)
        {
            using (var p = P(c, r * 0.14f))
            {
                var rr = new RectangleF(cx - r * 0.55f, cy - r * 0.55f, r * 1.1f, r * 1.1f);
                using (var path = Draw.Round(rr, r * 0.18f)) g.DrawPath(p, path);
                for (int i = -1; i <= 1; i++)
                {
                    float o = i * r * 0.32f;
                    g.DrawLine(p, cx + o, rr.Y, cx + o, rr.Y - r * 0.3f);
                    g.DrawLine(p, cx + o, rr.Bottom, cx + o, rr.Bottom + r * 0.3f);
                    g.DrawLine(p, rr.X, cy + o, rr.X - r * 0.3f, cy + o);
                    g.DrawLine(p, rr.Right, cy + o, rr.Right + r * 0.3f, cy + o);
                }
                // a small "zz" pulse inside
                g.DrawLines(p, new[] { Pt(cx - r * 0.3f, cy + r * 0.05f), Pt(cx - r * 0.1f, cy + r * 0.05f), Pt(cx, cy - r * 0.2f), Pt(cx + r * 0.12f, cy + r * 0.2f), Pt(cx + r * 0.3f, cy) });
            }
        }

        static void Folder(Graphics g, float cx, float cy, float r, Color c)
        {
            using (var p = P(c, r * 0.15f))
            {
                float x = cx - r * 0.9f, y = cy - r * 0.65f, w = r * 1.8f, h = r * 1.35f;
                g.DrawLines(p, new[] { Pt(x, y + h), Pt(x, y), Pt(x + w * 0.36f, y), Pt(x + w * 0.48f, y + h * 0.18f), Pt(x + w, y + h * 0.18f), Pt(x + w, y + h), Pt(x, y + h) });
                // growth bars
                g.DrawLine(p, cx - r * 0.35f, y + h - r * 0.25f, cx - r * 0.35f, y + h - r * 0.45f);
                g.DrawLine(p, cx, y + h - r * 0.25f, cx, y + h - r * 0.65f);
                g.DrawLine(p, cx + r * 0.35f, y + h - r * 0.25f, cx + r * 0.35f, y + h - r * 0.55f);
            }
        }

        public static void Clock(Graphics g, float cx, float cy, float r, Color c)
        {
            using (var p = P(c, r * 0.15f))
            {
                g.DrawEllipse(p, cx - r * 0.85f, cy - r * 0.8f, r * 1.7f, r * 1.7f);
                g.DrawLines(p, new[] { Pt(cx, cy - r * 0.45f), Pt(cx, cy + r * 0.05f), Pt(cx + r * 0.35f, cy + r * 0.3f) });
            }
        }

        public static void Power(Graphics g, float cx, float cy, float r, Color c)
        {
            using (var p = P(c, r * 0.16f))
            {
                g.DrawArc(p, cx - r * 0.78f, cy - r * 0.7f, r * 1.56f, r * 1.56f, -60, 300);
                g.DrawLine(p, cx, cy - r * 0.95f, cx, cy - r * 0.1f);
            }
        }

        static void Restart(Graphics g, float cx, float cy, float r, Color c)
        {
            using (var p = P(c, r * 0.16f))
            {
                g.DrawArc(p, cx - r * 0.78f, cy - r * 0.78f, r * 1.56f, r * 1.56f, -80, 300);
                float ax = cx + (float)Math.Cos(-80 * Math.PI / 180) * r * 0.78f, ay = cy + (float)Math.Sin(-80 * Math.PI / 180) * r * 0.78f;
                g.DrawLines(p, new[] { Pt(ax - r * 0.38f, ay - r * 0.3f), Pt(ax, ay), Pt(ax - r * 0.3f, ay + r * 0.36f) });
            }
        }

        public static void Moon(Graphics g, float cx, float cy, float r, Color c)
        {
            using (var p = P(c, r * 0.15f))
            using (var path = new GraphicsPath())
            {
                // crescent: outer arc of a circle, inner arc of an offset circle
                float R = r * 0.85f;
                path.AddArc(cx - R, cy - R, R * 2, R * 2, 40, 260);
                float R2 = R * 0.8f, ox = cx + R * 0.45f, oy = cy - R * 0.35f;
                path.AddArc(ox - R2, oy - R2, R2 * 2, R2 * 2, 210, -230);
                path.CloseFigure();
                g.DrawPath(p, path);
            }
        }

        static void Snow(Graphics g, float cx, float cy, float r, Color c)
        {
            using (var p = P(c, r * 0.14f))
            {
                for (int i = 0; i < 3; i++)
                {
                    double a = i * Math.PI / 3 + Math.PI / 2;
                    float dx = (float)Math.Cos(a) * r * 0.9f, dy = (float)Math.Sin(a) * r * 0.9f;
                    g.DrawLine(p, cx - dx, cy - dy, cx + dx, cy + dy);
                    foreach (var s in new[] { 1, -1 })
                    {
                        float ex = cx + s * dx * 0.62f, ey = cy + s * dy * 0.62f;
                        for (int j = -1; j <= 1; j += 2)
                        {
                            double b = a + (s > 0 ? 0 : Math.PI) + j * 0.75;
                            g.DrawLine(p, ex, ey, ex + (float)Math.Cos(b) * r * 0.3f, ey + (float)Math.Sin(b) * r * 0.3f);
                        }
                    }
                }
            }
        }

        static void SignOut(Graphics g, float cx, float cy, float r, Color c)
        {
            using (var p = P(c, r * 0.15f))
            {
                g.DrawLines(p, new[] { Pt(cx - r * 0.05f, cy - r * 0.85f), Pt(cx - r * 0.85f, cy - r * 0.85f), Pt(cx - r * 0.85f, cy + r * 0.85f), Pt(cx - r * 0.05f, cy + r * 0.85f) });
                g.DrawLine(p, cx - r * 0.35f, cy, cx + r * 0.9f, cy);
                g.DrawLines(p, new[] { Pt(cx + r * 0.5f, cy - r * 0.4f), Pt(cx + r * 0.9f, cy), Pt(cx + r * 0.5f, cy + r * 0.4f) });
            }
        }

        static void Lock(Graphics g, float cx, float cy, float r, Color c)
        {
            using (var p = P(c, r * 0.15f))
            {
                var body = new RectangleF(cx - r * 0.7f, cy - r * 0.1f, r * 1.4f, r * 0.95f);
                using (var path = Draw.Round(body, r * 0.18f)) g.DrawPath(p, path);
                g.DrawArc(p, cx - r * 0.42f, cy - r * 0.9f, r * 0.84f, r * 1.1f, 180, 180);
                g.DrawLine(p, cx - r * 0.42f, cy - r * 0.35f, cx - r * 0.42f, cy - r * 0.1f);
                g.DrawLine(p, cx + r * 0.42f, cy - r * 0.35f, cx + r * 0.42f, cy - r * 0.1f);
                g.DrawLine(p, cx, cy + r * 0.25f, cx, cy + r * 0.48f);
            }
        }

        static void Bell(Graphics g, float cx, float cy, float r, Color c)
        {
            using (var p = P(c, r * 0.15f))
            using (var path = new GraphicsPath())
            {
                path.AddLine(cx - r * 0.75f, cy + r * 0.5f, cx - r * 0.55f, cy + r * 0.2f);
                path.AddBezier(Pt(cx - r * 0.55f, cy + r * 0.2f), Pt(cx - r * 0.55f, cy - r * 0.95f), Pt(cx + r * 0.55f, cy - r * 0.95f), Pt(cx + r * 0.55f, cy + r * 0.2f));
                path.AddLine(cx + r * 0.55f, cy + r * 0.2f, cx + r * 0.75f, cy + r * 0.5f);
                path.CloseFigure();
                g.DrawPath(p, path);
                g.DrawArc(p, cx - r * 0.22f, cy + r * 0.45f, r * 0.44f, r * 0.4f, 0, 180);
            }
        }

        public static void Upload(Graphics g, float cx, float cy, float r, Color c)
        {
            using (var p = P(c, r * 0.2f))
            {
                g.DrawLine(p, cx, cy + r * 0.8f, cx, cy - r * 0.6f);
                g.DrawLines(p, new[] { Pt(cx - r * 0.5f, cy - r * 0.1f), Pt(cx, cy - r * 0.65f), Pt(cx + r * 0.5f, cy - r * 0.1f) });
            }
        }

        public static void Arrow(Graphics g, float cx, float cy, float r, Color c, bool down)
        {
            using (var p = P(c, r * 0.22f))
            {
                float s = down ? 1 : -1;
                g.DrawLine(p, cx, cy - s * r * 0.8f, cx, cy + s * r * 0.7f);
                g.DrawLines(p, new[] { Pt(cx - r * 0.5f, cy + s * r * 0.15f), Pt(cx, cy + s * r * 0.72f), Pt(cx + r * 0.5f, cy + s * r * 0.15f) });
            }
        }

        public static void Chevron(Graphics g, float cx, float cy, float r, Color c, bool left)
        {
            using (var p = P(c, 1.8f))
            {
                float s = left ? 1 : -1;
                g.DrawLines(p, new[] { Pt(cx + s * r * 0.35f, cy - r * 0.6f), Pt(cx - s * r * 0.3f, cy), Pt(cx + s * r * 0.35f, cy + r * 0.6f) });
            }
        }
    }
}
