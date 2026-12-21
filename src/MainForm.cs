using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SleepWhenDone
{
    internal static class Steps
    {
        public static readonly int[] ThresholdKB = { 20, 50, 100, 200, 300, 500, 1024, 2048, 5120 };
        public static readonly int[] IdleSec = { 15, 30, 60, 120, 180, 300, 600, 900, 1800, 3600 };
        public static readonly int[] CpuPct = { 1, 2, 3, 5, 10, 15, 20, 30, 50 };
        public static readonly int[] GraceSec = { 15, 30, 60, 120, 300, 600 };
        public static readonly int[] TimerMin = { 1, 5, 10, 15, 20, 30, 45, 60, 90, 120, 180, 240, 300, 360, 480, 600, 720, 1440 };

        public static int Next(int[] list, int cur, int dir)
        {
            int i = Array.FindIndex(list, v => v >= cur);
            if (i < 0) i = list.Length - 1;
            if (list[i] != cur && dir > 0) return list[i];
            return list[Math.Max(0, Math.Min(list.Length - 1, i + dir))];
        }
    }

    /// <summary>Owner-drawn download/upload speed graph.</summary>
    internal static class SpeedGraph
    {
        static readonly double[] Nice = BuildNice();
        static double[] BuildNice()
        {
            var l = new List<double>();
            foreach (var m in new[] { 1024.0, 1024.0 * 1024, 1024.0 * 1024 * 1024 })
                foreach (var k in new[] { 1, 2, 5, 10, 20, 50, 100, 200, 500 }) l.Add(k * m);
            return l.ToArray();
        }

        public static void Paint(Graphics g, RectangleF r, NetMonitor net, int seconds, DateTime now, double thresholdBps, DateTime? started, bool showTx = true)
        {
            var from = now.AddSeconds(-seconds);
            var s = net.Samples;
            int start = s.Count;
            while (start > 0 && s[start - 1].T >= from.AddSeconds(-2)) start--;
            double max = 0;
            for (int i = start; i < s.Count; i++) max = Math.Max(max, Math.Max(s[i].RxS, showTx ? s[i].TxS : 0));
            if (thresholdBps > 0) max = Math.Max(max, thresholdBps * 1.6);
            double yMax = Nice.FirstOrDefault(v => v >= max * 1.12);
            if (yMax == 0) yMax = Nice[Nice.Length - 1];

            float X(DateTime t) => r.Right - (float)((now - t).TotalSeconds / seconds) * r.Width;
            float Y(double v) => r.Bottom - (float)(Math.Min(v, yMax) / yMax) * (r.Height - 4) - 1;

            using (var gp = new Pen(Theme.Grid, 1))
            {
                for (int k = 1; k <= 3; k++) { float y = r.Bottom - r.Height * k / 4f; g.DrawLine(gp, r.X, y, r.Right, y); }
                g.DrawLine(gp, r.X, r.Bottom, r.Right, r.Bottom);
            }
            var lf = Theme.F(10.5f);
            Draw.TextRight(g, Fmt.Rate(yMax).Replace(".0 ", " "), lf, Theme.Faint, r.Right - 4, r.Y + 2);
            Draw.TextRight(g, Fmt.Rate(yMax / 2).Replace(".0 ", " "), lf, Theme.Faint, r.Right - 4, r.Bottom - r.Height / 2 + 2);
            Draw.Text(g, seconds >= 120 ? $"−{seconds / 60} min" : $"−{seconds} s", lf, Theme.Faint, r.X + 2, r.Bottom + 6);
            Draw.TextRight(g, "now", lf, Theme.Faint, r.Right, r.Bottom + 6);

            var state = g.Save();
            g.SetClip(new RectangleF(r.X, r.Y - 3, r.Width, r.Height + 6));

            if (started != null && started.Value > from)
            {
                float sx = X(started.Value);
                using (var dp = new Pen(Theme.A(Theme.Accent, 150), 1) { DashStyle = DashStyle.Dash }) g.DrawLine(dp, sx, r.Y + 16, sx, r.Bottom);
                Draw.Text(g, "watching", Theme.Semi(10.5f), Theme.Accent, sx + 5, r.Y + 14);
            }

            // download: filled area + line
            var pts = new List<PointF>();
            void Flush(Pen pen, Brush fill)
            {
                if (pts.Count >= 2)
                {
                    using (var path = new GraphicsPath())
                    {
                        path.AddLines(pts.ToArray());
                        if (fill != null)
                            using (var area = (GraphicsPath)path.Clone())
                            {
                                area.AddLine(pts[pts.Count - 1], new PointF(pts[pts.Count - 1].X, r.Bottom));
                                area.AddLine(new PointF(pts[pts.Count - 1].X, r.Bottom), new PointF(pts[0].X, r.Bottom));
                                area.CloseFigure();
                                g.FillPath(fill, area);
                            }
                        g.DrawPath(pen, path);
                    }
                }
                pts.Clear();
            }
            using (var fill = new LinearGradientBrush(new PointF(0, r.Y - 1), new PointF(0, r.Bottom + 1), Theme.A(Theme.Accent2, 120), Theme.A(Theme.Accent2, 10)))
            using (var pen = new Pen(Theme.Accent2, 2.2f) { LineJoin = LineJoin.Round })
            {
                for (int i = start; i < s.Count; i++)
                {
                    if (i > start && (s[i].T - s[i - 1].T).TotalSeconds > 4) Flush(pen, fill);
                    pts.Add(new PointF(X(s[i].T), Y(s[i].RxS)));
                }
                Flush(pen, fill);
            }
            if (showTx)
                using (var pen = new Pen(Theme.A(Theme.Accent, 200), 1.4f) { LineJoin = LineJoin.Round })
                {
                    for (int i = start; i < s.Count; i++)
                    {
                        if (i > start && (s[i].T - s[i - 1].T).TotalSeconds > 4) Flush(pen, null);
                        pts.Add(new PointF(X(s[i].T), Y(s[i].TxS)));
                    }
                    Flush(pen, null);
                }

            if (thresholdBps > 0 && thresholdBps < yMax)
            {
                float ty = Y(thresholdBps);
                using (var dp = new Pen(Theme.A(Theme.Warn, 190), 1.2f) { DashStyle = DashStyle.Dash }) g.DrawLine(dp, r.X, ty, r.Right, ty);
                string lbl = $"idle below {Fmt.Rate(thresholdBps).Replace(".0 ", " ")}";
                var lw = Draw.Measure(g, lbl, Theme.Semi(10.5f)).Width;
                Draw.FillRound(g, new RectangleF(r.X + 6, ty - 19, lw + 12, 17), 5, Theme.A(Theme.Inset, 230));
                Draw.Text(g, lbl, Theme.Semi(10.5f), Theme.Warn, r.X + 12, ty - 18);
            }
            g.Restore(state);
        }
    }

    internal sealed class MainView : DrawView
    {
        readonly AppCore _core;
        public DateTime? FixedNow;    // screenshot mode freezes time
        public const float W = 1000, H = 724, Pad = 24;

        public MainView(AppCore core) { _core = core; }

        bool Locked => _core.State != JobState.Idle;

        protected override void Render(Graphics g, SizeF size)
        {
            var now = FixedNow ?? DateTime.Now;
            var s = _core.Settings;
            float w = size.Width;

            // ---------- header ----------
            g.DrawImage(Theme.AppIconBitmap(64), Pad, 20, 40, 40);
            float tw = Draw.Text(g, "SleepWhenDone", Theme.Semi(23), Theme.Text, Pad + 52, 17);
            if (_core.DryRun)
            {
                var br = new RectangleF(Pad + 52 + tw + 10, 24, 74, 22);
                Draw.Pill(g, br, Theme.A(Theme.Warn, 40), Theme.A(Theme.Warn, 150));
                Draw.TextCenter(g, "DRY RUN", Theme.Semi(10.5f), Theme.Warn, br);
            }
            Draw.Text(g, "Shut down, sleep or restart your PC when a download, game update or long job finishes", Theme.F(12.5f), Theme.Dim, Pad + 53, 48);

            var stR = new RectangleF(w - Pad - 112, 24, 112, 36);
            Draw.Button(g, stR, "", false, Hover("set"));
            Draw.Gear(g, stR.X + 22, stR.Y + 18, 7.5f, Theme.Dim);
            Draw.Text(g, "Settings", Theme.Semi(13), Theme.Text, stR.X + 37, stR.Y + 9);
            AddHit(stR, "set", () => _core.OpenSettings());

            SpeedCard(g, new RectangleF(Pad, 82, w - Pad * 2, 204), now);
            float cy = 300, ch = 298;
            float lw = 590;
            TriggerCard(g, new RectangleF(Pad, cy, lw, ch), now);
            ActionCard(g, new RectangleF(Pad + lw + 16, cy, w - Pad * 2 - lw - 16, ch));
            StatusCard(g, new RectangleF(Pad, cy + ch + 14, w - Pad * 2, 98), now);
        }

        // ------------------------------------------------------------ speed
        void SpeedCard(Graphics g, RectangleF r, DateTime now)
        {
            Draw.FillRound(g, r, 16, Theme.Card);
            Draw.StrokeRound(g, r, 16, Theme.Border);
            var net = _core.Net;
            var cur = net.Current;
            double rx = cur?.RxS ?? 0;
            float x = r.X + 24, y = r.Y + 20;
            Glyphs.Arrow(g, x + 7, y + 7, 7, Theme.Accent2, true);
            Draw.Text(g, "DOWNLOAD SPEED", Theme.Semi(10.5f), Theme.Faint, x + 20, y);
            var (num, unit) = Fmt.RateParts(cur == null ? 0 : rx);
            float nw = Draw.Text(g, cur == null ? "…" : num, Theme.Light(52), Theme.Text, x - 3, y + 14);
            Draw.Text(g, unit, Theme.Semi(17), Theme.Accent2, x + nw + 4, y + 44);

            float sy = r.Bottom - 62;
            Stat(g, x, sy, "UPLOAD", Fmt.Rate(cur?.TxS ?? 0), Theme.Accent);
            Stat(g, x + 100, sy, "PEAK", Fmt.Rate(net.PeakRx), Theme.Text);
            Stat(g, x + 196, sy, "RECEIVED", Fmt.Bytes(net.SessionRxBytes), Theme.Text);
            Draw.TextClip(g, $"Adapter: {net.AdapterLabel}" + (_core.Settings.Adapter == "auto" ? " (auto)" : ""), Theme.F(11.5f), Theme.Faint, new RectangleF(x, r.Bottom - 22, 290, 18));

            float gx = r.X + 330, gw = r.Right - 24 - gx;
            int secs = _core.Settings.GraphMinutes * 60;
            Draw.Text(g, $"LAST {_core.Settings.GraphMinutes} MIN", Theme.Semi(10.5f), Theme.Faint, gx, r.Y + 18);
            // legend
            float lx = r.Right - 24;
            lx = Legend(g, lx, r.Y + 17, "upload", Theme.Accent);
            Legend(g, lx - 16, r.Y + 17, "download", Theme.Accent2);
            var gr = new RectangleF(gx, r.Y + 44, gw, r.Height - 44 - 34);
            Draw.FillRound(g, new RectangleF(gr.X - 8, gr.Y - 8, gr.Width + 16, gr.Height + 16), 10, Theme.Inset);
            bool dl = (_core.State == JobState.Idle ? _core.Settings.When : _core.RunningKind) == TriggerKind.Download;
            double th = dl ? _core.Settings.NetThresholdKB * 1024.0 : 0;
            DateTime? started = _core.State != JobState.Idle ? _core.WatchStarted : (DateTime?)null;
            SpeedGraph.Paint(g, gr, net, secs, now, th, started);
        }

        static float Legend(Graphics g, float right, float y, string text, Color c)
        {
            var f = Theme.F(11.5f);
            float tw = Draw.Measure(g, text, f).Width;
            Draw.Text(g, text, f, Theme.Dim, right - tw, y);
            using (var p = new Pen(c, 2.4f)) g.DrawLine(p, right - tw - 22, y + 8, right - tw - 8, y + 8);
            return right - tw - 22;
        }

        static void Stat(Graphics g, float x, float y, string label, string value, Color c)
        {
            Draw.Text(g, label, Theme.Semi(10.5f), Theme.Faint, x, y);
            Draw.Text(g, value, Theme.Semi(15), c, x, y + 15);
        }

        // ------------------------------------------------------------ trigger
        static readonly TriggerKind[] Kinds = { TriggerKind.Download, TriggerKind.Steam, TriggerKind.ProcessExit, TriggerKind.ProcessIdle, TriggerKind.Folder, TriggerKind.Timer };
        static string Sub(TriggerKind k)
        {
            switch (k)
            {
                case TriggerKind.Download: return "any app or browser";
                case TriggerKind.Steam: return "reads Steam's queue";
                case TriggerKind.ProcessExit: return "installer, HandBrake…";
                case TriggerKind.ProcessIdle: return "render, encode, AI";
                case TriggerKind.Folder: return "Epic, EA, Xbox apps";
                default: return "after a set time";
            }
        }

        void CardHeader(Graphics g, RectangleF r, string step, string title)
        {
            var nr = new RectangleF(r.X + 20, r.Y + 18, 24, 24);
            Draw.FillRound(g, nr, 12, Theme.A(Theme.Accent, 60));
            Draw.TextCenter(g, step, Theme.Semi(12.5f), Theme.Text, nr);
            Draw.Text(g, title, Theme.Semi(15.5f), Theme.Text, r.X + 54, r.Y + 19);
            if (Locked) Draw.TextRight(g, "locked while watching", Theme.F(11.5f), Theme.Faint, r.Right - 20, r.Y + 23);
        }

        void TriggerCard(Graphics g, RectangleF r, DateTime now)
        {
            var s = _core.Settings;
            Draw.FillRound(g, r, 16, Theme.Card);
            Draw.StrokeRound(g, r, 16, Theme.Border);
            CardHeader(g, r, "1", "When this is done…");
            var sel = Locked ? _core.RunningKind : s.When;
            float tx = r.X + 20, ty = r.Y + 56, tgap = 10;
            float tw = (r.Width - 40 - tgap * 2) / 3, th = 60;
            for (int i = 0; i < Kinds.Length; i++)
            {
                var k = Kinds[i];
                var tr = new RectangleF(tx + (i % 3) * (tw + tgap), ty + (i / 3) * (th + tgap), tw, th);
                bool on = k == sel, hov = !Locked && Hover("t" + i);
                Tile(g, tr, on, hov, Locked && !on);
                Color gc = on ? Theme.Accent2 : (Locked ? Theme.Faint : Theme.Dim);
                Glyphs.Trigger(g, k, tr.X + 22, tr.Y + th / 2, 10.5f, gc);
                Draw.TextClip(g, Fmt.TriggerTitle(k), Theme.Semi(13), on ? Theme.Text : (Locked ? Theme.Faint : Theme.Text), new RectangleF(tr.X + 41, tr.Y + 12, tr.Width - 44, 20));
                Draw.TextClip(g, Sub(k), Theme.F(11.5f), Theme.Faint, new RectangleF(tr.X + 41, tr.Y + 32, tr.Width - 44, 18));
                if (!Locked) { var kk = k; AddHit(tr, "t" + i, () => { s.When = kk; _core.LastError = null; _core.Changed(); }); }
            }

            // parameters for the selected trigger
            float py = ty + 2 * (th + tgap) + 6;
            using (var p = new Pen(Theme.Border)) g.DrawLine(p, r.X + 20, py, r.Right - 20, py);
            float row1 = py + 14, row2 = py + 58;
            float x = r.X + 20;
            switch (sel)
            {
                case TriggerKind.Download:
                    {
                        float nx = Label(g, x, row1, "Speed below");
                        nx = Stepper(g, nx, row1, Fmt.Kb(s.NetThresholdKB), "thr", d => s.NetThresholdKB = Steps.Next(Steps.ThresholdKB, s.NetThresholdKB, d), 118);
                        nx = Label(g, nx + 12, row1, "for");
                        Stepper(g, nx, row1, Fmt.Dur(s.NetIdleSec), "idle", d => s.NetIdleSec = Steps.Next(Steps.IdleSec, s.NetIdleSec, d), 96);
                        ToggleRow(g, x, row2, "Only after a real download was seen", "so it won't fire while nothing is downloading yet", s.NetRequireActivity, "req", () => s.NetRequireActivity = !s.NetRequireActivity);
                        break;
                    }
                case TriggerKind.Steam:
                    {
                        var path = SteamLibrary.SteamPath();
                        string info = path == null ? "Steam isn't installed on this PC" : SteamInfo(path);
                        Draw.Dot(g, x + 6, row1 + 17, 4.5f, path == null ? Theme.Bad : Theme.Good, path != null);
                        Draw.TextClip(g, info, Theme.F(12.5f), Theme.Dim, new RectangleF(x + 18, row1 + 8, r.Width - 60, 20));
                        float nx = Label(g, x, row2, "Then confirm the queue stays empty for");
                        Stepper(g, nx, row2, Fmt.Dur(s.SteamGraceSec), "grace", d => s.SteamGraceSec = Steps.Next(Steps.GraceSec, s.SteamGraceSec, d), 96);
                        break;
                    }
                case TriggerKind.ProcessExit:
                case TriggerKind.ProcessIdle:
                    {
                        string name = ProcUtil.Clean(s.ProcName);
                        PickBox(g, x, row1, r.Width - 40, "Program", name.Length == 0 ? "None picked yet" : name + ".exe", name.Length == 0, "Choose…", "pickp", () => _core.PickProcess());
                        if (sel == TriggerKind.ProcessIdle)
                        {
                            float nx = Label(g, x, row2, "CPU below");
                            nx = Stepper(g, nx, row2, s.CpuThreshold + " %", "cpu", d => s.CpuThreshold = Steps.Next(Steps.CpuPct, s.CpuThreshold, d), 84);
                            nx = Label(g, nx + 12, row2, "for");
                            Stepper(g, nx, row2, Fmt.Dur(s.CpuIdleSec), "cidle", d => s.CpuIdleSec = Steps.Next(Steps.IdleSec, s.CpuIdleSec, d), 96);
                        }
                        else
                        {
                            int n = name.Length == 0 ? 0 : RunningCount(name, now);
                            string t = name.Length == 0 ? "Fires when the program you pick exits (all its processes)." :
                                       n > 0 ? $"Running now: {n} process{(n == 1 ? "" : "es")}. Fires when the last one exits." : "Not running right now. Waits for it to start, then for it to close.";
                            Draw.TextClip(g, t, Theme.F(12.5f), Theme.Dim, new RectangleF(x, row2 + 8, r.Width - 40, 20));
                        }
                        break;
                    }
                case TriggerKind.Folder:
                    {
                        string fp = s.FolderPath;
                        PickBox(g, x, row1, r.Width - 40, "Folder", fp.Length == 0 ? "None picked yet" : fp, fp.Length == 0, "Browse…", "pickf", () => _core.PickFolder());
                        float nx = Label(g, x, row2, "Unchanged for");
                        Stepper(g, nx, row2, Fmt.Dur(s.FolderIdleSec), "fidle", d => s.FolderIdleSec = Steps.Next(Steps.IdleSec, s.FolderIdleSec, d), 96);
                        break;
                    }
                default:
                    {
                        float nx = Label(g, x, row1, "After");
                        Stepper(g, nx, row1, Fmt.Dur(s.TimerMin * 60), "timer", d => s.TimerMin = Steps.Next(Steps.TimerMin, s.TimerMin, d), 110);
                        string t = Locked ? $"Started at {_core.WatchStarted:HH:mm}" : $"If you start now, fires at {now.AddMinutes(s.TimerMin):HH:mm}";
                        Draw.TextClip(g, t, Theme.F(12.5f), Theme.Dim, new RectangleF(x, row2 + 8, r.Width - 40, 20));
                        break;
                    }
            }
        }

        string _steamInfo; DateTime _steamInfoAt;
        string SteamInfo(string path)
        {
            if (_steamInfo == null || (DateTime.Now - _steamInfoAt).TotalSeconds > 10)
            {
                var apps = SteamLibrary.Apps(path);
                int libs = SteamLibrary.Libraries(path).Count;
                int act = apps.Count(a => a.Active);
                _steamInfo = $"Steam found · {apps.Count} games in {libs} librar{(libs == 1 ? "y" : "ies")} · " + (act > 0 ? $"{act} downloading now" : "nothing downloading right now");
                _steamInfoAt = DateTime.Now;
            }
            return _steamInfo;
        }

        int _runCount; string _runName; DateTime _runAt;
        int RunningCount(string name, DateTime now)
        {
            if (name != _runName || (DateTime.Now - _runAt).TotalSeconds > 2) { _runName = name; _runCount = ProcUtil.Count(name); _runAt = DateTime.Now; }
            return _runCount;
        }

        void Tile(Graphics g, RectangleF r, bool on, bool hover, bool dim)
        {
            Draw.FillRound(g, r, 12, on ? Theme.A(Theme.Accent, 46) : hover ? Theme.CardHi : Theme.Inset);
            Draw.StrokeRound(g, r, 12, on ? Theme.Accent : hover ? Theme.Faint : Theme.Border, on ? 1.6f : 1);
        }

        float Label(Graphics g, float x, float y, string text)
        {
            return x + Draw.Text(g, text, Theme.F(13), Theme.Dim, x, y + 8) + 10;
        }

        float Stepper(Graphics g, float x, float y, string value, string id, Action<int> step, float width)
        {
            var r = new RectangleF(x, y, width, 34);
            Draw.FillRound(g, r, 9, Theme.Inset);
            Draw.StrokeRound(g, r, 9, Theme.Border);
            var lr = new RectangleF(r.X, r.Y, 26, r.Height);
            var rr = new RectangleF(r.Right - 26, r.Y, 26, r.Height);
            bool en = !Locked;
            Glyphs.Chevron(g, lr.X + 14, lr.Y + 17, 9, en && Hover(id + "-") ? Theme.Text : Theme.Faint, true);
            Glyphs.Chevron(g, rr.X + 12, rr.Y + 17, 9, en && Hover(id + "+") ? Theme.Text : Theme.Faint, false);
            Draw.TextCenter(g, value, Theme.Semi(13), en ? Theme.Text : Theme.Dim, new RectangleF(r.X + 22, r.Y, r.Width - 44, r.Height));
            if (en)
            {
                AddHit(lr, "step" + id + "-", () => { step(-1); _core.Changed(); });
                AddHit(rr, "step" + id + "+", () => { step(1); _core.Changed(); });
            }
            return r.Right;
        }

        new bool Hover(string id) => base.Hover(id) || base.Hover("step" + id);

        void PickBox(Graphics g, float x, float y, float w, string label, string value, bool empty, string button, string id, Action click)
        {
            float lx = Label(g, x, y, label);
            var r = new RectangleF(lx, y, x + w - lx, 34);
            Draw.FillRound(g, r, 9, Theme.Inset);
            Draw.StrokeRound(g, r, 9, Theme.Border);
            Draw.TextClip(g, value, empty ? Theme.F(13) : Theme.Semi(13), empty ? Theme.Faint : Theme.Text, new RectangleF(r.X + 12, r.Y + 8, r.Width - 120, 20));
            var br = new RectangleF(r.Right - 98, r.Y + 3, 95, 28);
            if (!Locked)
            {
                Draw.FillRound(g, br, 7, Hover(id) ? Theme.Mix(Theme.Accent, Color.White, 0.12f) : Theme.A(Theme.Accent, 80));
                Draw.TextCenter(g, button, Theme.Semi(12.5f), Theme.Text, br);
                AddHit(r, id, click);
            }
        }

        void ToggleRow(Graphics g, float x, float y, string title, string sub, bool on, string id, Action toggle)
        {
            var tr = new RectangleF(x, y + 7, 40, 22);
            Draw.Toggle(g, tr, on, !Locked && Hover(id));
            Draw.Text(g, title, Theme.F(13), Locked ? Theme.Dim : Theme.Text, x + 52, y + 1);
            Draw.Text(g, sub, Theme.F(11.5f), Theme.Faint, x + 52, y + 19);
            if (!Locked) AddHit(new RectangleF(x, y, 420, 36), id, () => { toggle(); _core.Changed(); });
        }

        // ------------------------------------------------------------ action
        static readonly PowerAction[] Actions = { PowerAction.Shutdown, PowerAction.Sleep, PowerAction.Restart, PowerAction.Hibernate, PowerAction.SignOut, PowerAction.Lock, PowerAction.Notify };

        void ActionCard(Graphics g, RectangleF r)
        {
            var s = _core.Settings;
            Draw.FillRound(g, r, 16, Theme.Card);
            Draw.StrokeRound(g, r, 16, Theme.Border);
            CardHeader(g, r, "2", "…then");
            var sel = Locked ? _core.RunningAction : s.Then;
            float x0 = r.X + 20, y0 = r.Y + 56, gap = 10;
            float tw = (r.Width - 40 - gap) / 2, th = 44;
            for (int i = 0; i < Actions.Length; i++)
            {
                var a = Actions[i];
                bool wide = i == Actions.Length - 1 && Actions.Length % 2 == 1;
                var tr = new RectangleF(x0 + (i % 2) * (tw + gap), y0 + (i / 2) * (th + gap), wide ? r.Width - 40 : tw, th);
                bool avail = PowerActions.Available(a);
                bool on = a == sel, hov = !Locked && avail && Hover("a" + i);
                Tile(g, tr, on, hov, false);
                Color gc = !avail ? Theme.Faint : on ? Theme.Accent2 : (Locked ? Theme.Faint : Theme.Dim);
                Glyphs.Action(g, a, tr.X + 22, tr.Y + th / 2, 9.5f, gc);
                string t = Fmt.ActionVerb(a);
                Draw.Text(g, t, Theme.Semi(13), avail ? (on || !Locked ? Theme.Text : Theme.Dim) : Theme.Faint, tr.X + 42, tr.Y + 12);
                if (!avail) Draw.TextRight(g, "not available", Theme.F(11), Theme.Faint, tr.Right - 10, tr.Y + 14);
                else if (a == PowerAction.Notify) Draw.TextRight(g, "PC stays on", Theme.F(11.5f), Theme.Faint, tr.Right - 12, tr.Y + 14);
                if (!Locked && avail) { var aa = a; AddHit(tr, "a" + i, () => { s.Then = aa; _core.LastError = null; _core.Changed(); }); }
            }
            float ny = y0 + 4 * (th + gap) - 2;
            Glyphs.Clock(g, r.X + 28, ny + 9, 7, Theme.Faint);
            Draw.TextClip(g, $"Always a {AppCore.CountdownSeconds} s countdown you can cancel", Theme.F(11.5f), Theme.Faint, new RectangleF(r.X + 42, ny + 1, r.Width - 56, 18));
        }

        // ------------------------------------------------------------ status
        void StatusCard(Graphics g, RectangleF r, DateTime now)
        {
            var s = _core.Settings;
            var st = _core.State;
            Color sc = st == JobState.Watching ? Theme.Accent2 : st == JobState.Countdown ? Theme.Warn : Theme.Faint;
            Draw.FillRound(g, r, 16, Theme.Card);
            if (st != JobState.Idle)
                using (var p = Draw.Round(r, 16))
                using (var b = new LinearGradientBrush(r, Theme.A(sc, 34), Theme.A(sc, 0), 0f)) g.FillPath(b, p);
            Draw.StrokeRound(g, r, 16, st == JobState.Idle ? Theme.Border : Theme.A(sc, 120));

            // buttons (right)
            float bh = 46, by = r.Y + (r.Height - bh) / 2;
            var mainR = new RectangleF(r.Right - 20 - 190, by, 190, bh);
            var testR = new RectangleF(mainR.X - 12 - 150, by, 150, bh);
            string mainText = st == JobState.Idle ? "Start watching" : st == JobState.Watching ? "Stop watching" : "Cancel";
            if (st == JobState.Idle)
            {
                Draw.Button(g, mainR, "", true, Hover("go"));
                Glyphs.Power(g, mainR.X + 30, mainR.Y + bh / 2, 8, Color.White);
                Draw.Text(g, mainText, Theme.Semi(15), Color.White, mainR.X + 48, mainR.Y + 12);
                AddHit(mainR, "go", () => _core.StartWatching());
            }
            else
            {
                Draw.FillRound(g, mainR, 9, Hover("go") ? Theme.Mix(Theme.Bad, Color.White, 0.15f) : Theme.A(Theme.Bad, 200));
                Draw.TextCenter(g, mainText, Theme.Semi(15), Color.White, mainR);
                AddHit(mainR, "go", () => { if (_core.State == JobState.Countdown) _core.CancelCountdown(); else _core.StopWatching(); });
            }
            if (st != JobState.Countdown)
            {
                Draw.Button(g, testR, "Test (dry run)", false, Hover("test"), Theme.Semi(13.5f));
                AddHit(testR, "test", () => _core.TestRun());
            }

            // text (left)
            float x = r.X + 24, tw = testR.X - 20 - x;
            Draw.Dot(g, x + 6, r.Y + 30, 6, sc, st != JobState.Idle);
            string title, detail;
            Color dc = Theme.Dim;
            if (st == JobState.Watching && _core.Trigger != null)
            {
                title = _core.Trigger.Status;
                detail = _core.Trigger.Detail;
            }
            else if (st == JobState.Countdown)
            {
                var c = _core.Countdown;
                title = $"{Fmt.ActionIng(c.Action)} in {Math.Ceiling(c.Left)} s" + (c.Dry ? " (dry run)" : "");
                detail = c.Reason;
            }
            else
            {
                title = "Ready";
                detail = $"When {_core.Describe()} → {Fmt.ActionVerb(s.Then).ToLowerInvariant()}";
                if (_core.LastError != null) { title = "Can't start yet"; detail = _core.LastError; dc = Theme.Bad; }
                else if (_core.LastResult != null) { detail = "Last run, " + (_core.LastResult.Length > 21 ? _core.LastResult.Substring(11, 5) + ": " + _core.LastResult.Substring(21) : _core.LastResult); }
            }
            Draw.TextClip(g, title, Theme.Semi(16.5f), Theme.Text, new RectangleF(x + 22, r.Y + 17, tw - 22, 26));
            Draw.TextClip(g, detail, Theme.F(12.5f), dc, new RectangleF(x + 22, r.Y + 44, tw - 22, 20));

            // progress
            double prog = st == JobState.Watching ? (_core.Trigger?.Progress ?? -1) : st == JobState.Countdown ? 1 - _core.Countdown.Left / _core.Countdown.Seconds : -1;
            var pr = new RectangleF(x + 22, r.Bottom - 22, tw - 22, 6);
            Draw.FillRound(g, pr, 3, Theme.Inset);
            if (prog >= 0)
            {
                float pw = Math.Max(6, (float)(pr.Width * Math.Min(1, prog)));
                Draw.FillRound(g, new RectangleF(pr.X, pr.Y, pw, pr.Height), 3, st == JobState.Countdown ? Theme.Warn : prog > 0 ? Theme.Warn : Theme.Accent2);
            }
            else if (st == JobState.Watching)
            {
                // indeterminate shimmer
                float t = (float)((now - _core.WatchStarted).TotalSeconds % 2.4 / 2.4);
                float sw = pr.Width * 0.22f, sx = pr.X + (pr.Width - sw) * t;
                Draw.FillRound(g, new RectangleF(sx, pr.Y, sw, pr.Height), 3, Theme.A(Theme.Accent2, 160));
            }
        }
    }

    internal sealed class MainForm : Form
    {
        public readonly MainView View;
        readonly AppCore _core;
        readonly Timer _anim = new Timer { Interval = 100 };
        public bool AllowClose;
        float _scale = 1;

        public MainForm(AppCore core)
        {
            _core = core;
            Text = "SleepWhenDone" + (core.DryRun ? " — dry run" : "");
            Icon = Theme.AppIcon;
            BackColor = Theme.Bg;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            View = new MainView(core) { Dock = DockStyle.Fill };
            Controls.Add(View);
            _anim.Tick += (s, e) => { if (Visible && WindowState != FormWindowState.Minimized && _core.State == JobState.Watching) View.Invalidate(); };
            core.Updated += () => { if (!IsDisposed && Visible) View.Invalidate(); };
            core.SettingsChanged += () => { if (!IsDisposed) View.Invalidate(); };
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.DarkTitleBar(Handle, Theme.Bg);
            ApplyScale(Native.DpiOf(Handle) / 96f);
            var s = _core.Settings;
            var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            if (s.WinX != int.MinValue && Screen.AllScreens.Any(sc => sc.WorkingArea.Contains(new Point(s.WinX + 40, s.WinY + 20))))
                Location = new Point(s.WinX, s.WinY);
            else
                Location = new Point(wa.X + (wa.Width - Width) / 2, wa.Y + Math.Max(0, (wa.Height - Height) / 2));
        }

        void ApplyScale(float k)
        {
            // shrink to fit small screens at high scaling (e.g. 1080p laptop at 150 %)
            try
            {
                var wa = IsHandleCreated ? Screen.FromHandle(Handle).WorkingArea : Screen.PrimaryScreen.WorkingArea;
                float chrome = 48 * k;
                float fit = Math.Min((wa.Height - chrome) / MainView.H, (wa.Width - 16 * k) / MainView.W);
                if (fit > 0.5f && fit < k) k = fit;
            }
            catch { }
            _scale = k;
            View.UiScale = k;
            ClientSize = new Size((int)Math.Ceiling(MainView.W * k), (int)Math.Ceiling(MainView.H * k));
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            _anim.Enabled = Visible;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_DPICHANGED)
            {
                var rc = Marshal.PtrToStructure<RECT>(m.LParam);
                Location = new Point(rc.Left, rc.Top);
                ApplyScale((m.WParam.ToInt32() & 0xFFFF) / 96f);
                View.Invalidate();
                return;
            }
            base.WndProc(ref m);
        }

        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (WindowState == FormWindowState.Normal)
            {
                _core.Settings.WinX = Left; _core.Settings.WinY = Top;
                _core.Settings.Save();
            }
            if (!AllowClose && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); return; }
            _anim.Stop();
            base.OnFormClosing(e);
        }
    }
}
