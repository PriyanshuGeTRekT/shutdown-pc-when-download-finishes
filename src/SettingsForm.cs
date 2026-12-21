using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace SleepWhenDone
{
    internal sealed class SettingsView : DrawView
    {
        readonly AppCore _core;
        public bool? StartWithWindowsOverride;   // screenshot mode shows the real value without touching it
        public const float W = 900, H = 560;
        public const string RepoUrl = "https://github.com/PriyanshuGeTRekT/shutdown-pc-when-download-finishes";

        public SettingsView(AppCore core) { _core = core; }

        float _y;
        RectangleF _sec;

        protected override void Render(Graphics g, SizeF size)
        {
            var s = _core.Settings;
            float pad = 24;
            Draw.Text(g, "Settings", Theme.Semi(23), Theme.Text, pad, 18);
            Draw.Text(g, "Changes apply instantly and are saved to %APPDATA%\\SleepWhenDone\\settings.ini", Theme.F(12.5f), Theme.Dim, pad + 1, 50);

            float colW = 410, lx = pad, rx = pad + colW + 18, top = 84;
            Section(g, lx, top, colW, 6, "General", null);
            bool sww = StartWithWindowsOverride ?? Settings.StartWithWindows;
            Toggle(g, "Start with Windows", "starts hidden in the tray", sww, "sww", () => Settings.StartWithWindows = !Settings.StartWithWindows);
            Toggle(g, "Keep the PC awake while watching", "so Windows' own sleep timer can't interrupt a download", s.KeepAwake, "awake", () => s.KeepAwake = !s.KeepAwake);
            Toggle(g, "Play a sound when done", "also when the countdown starts", s.PlaySound, "snd", () => s.PlaySound = !s.PlaySound);
            Toggle(g, "Force apps to close", "shut down / restart / sign out even if an app asks to save", s.ForceClose, "force", () => s.ForceClose = !s.ForceClose, s.ForceClose ? Theme.Warn : (Color?)null);
            var nics = NetMonitor.Candidates();
            string adapterName = s.Adapter == "auto" ? $"Auto ({_core.Net.AdapterLabel})" : s.Adapter == "all" ? "All adapters" : nics.FirstOrDefault(n => n.Id == s.Adapter)?.Name ?? "Auto";
            Selector(g, "Network adapter", "for the download speed", adapterName, "nic", d =>
            {
                var ids = new[] { "auto", "all" }.Concat(nics.Select(n => n.Id)).ToList();
                int i = ids.IndexOf(s.Adapter); if (i < 0) i = 0;
                s.Adapter = ids[(i + d + ids.Count) % ids.Count];
            });
            Selector(g, "Graph length", null, s.GraphMinutes + " min", "graph", d => s.GraphMinutes = Steps.Next(new[] { 1, 2, 5, 10, 15, 30 }, s.GraphMinutes, d));

            // ---- right: history ----
            var hr = new RectangleF(rx, top, size.Width - pad - rx, 6 * 52 + 56);
            Draw.FillRound(g, hr, 14, Theme.Card);
            Draw.StrokeRound(g, hr, 14, Theme.Border);
            Draw.Text(g, "History", Theme.Semi(15), Theme.Text, hr.X + 18, hr.Y + 14);
            Draw.Text(g, "every start, trigger, countdown and action", Theme.F(11.5f), Theme.Faint, hr.X + 86, hr.Y + 17);
            string[] lines;
            lock (History.Recent) lines = History.Recent.ToArray();
            float y = hr.Y + 48;
            var recent = lines.Reverse().Take(8).ToList();
            if (recent.Count == 0) Draw.Text(g, "Nothing yet.", Theme.F(12.5f), Theme.Dim, hr.X + 18, y);
            foreach (var l in recent)
            {
                string time = l.Length > 21 ? l.Substring(11, 8) : "";
                string text = l.Length > 21 ? l.Substring(21) : l;
                bool dry = text.Contains("DRY RUN"), cancel = text.Contains("cancelled");
                Draw.Dot(g, hr.X + 22, y + 15, 3.5f, dry ? Theme.Warn : cancel ? Theme.Faint : text.StartsWith("Started") ? Theme.Accent2 : Theme.Good);
                Draw.Text(g, time, Theme.F(11.5f), Theme.Faint, hr.X + 32, y + 7);
                Draw.TextWrap(g, text, Theme.F(12), dry ? Theme.Mix(Theme.Warn, Theme.Text, 0.45f) : Theme.Text, new RectangleF(hr.X + 92, y + 6, hr.Width - 110, 36));
                y += 42;
            }
            if (!Snapshotting)
            {
                var ob = new RectangleF(hr.Right - 18 - 130, hr.Y + 10, 130, 28);
                Draw.Button(g, ob, "Open history.log", false, Hover("log"), Theme.Semi(12));
                AddHit(ob, "log", () => { try { if (File.Exists(History.FilePath)) Process.Start("notepad.exe", "\"" + History.FilePath + "\""); } catch { } });
            }

            // ---- about ----
            float ay = size.Height - 58;
            using (var p = new Pen(Theme.Border)) g.DrawLine(p, pad, ay - 12, size.Width - pad, ay - 12);
            g.DrawImage(Theme.AppIconBitmap(32), pad, ay, 26, 26);
            var ver = typeof(SettingsView).Assembly.GetName().Version;
            Draw.Text(g, $"SleepWhenDone {ver.Major}.{ver.Minor}.{ver.Build}  ·  free and open source (MIT)  ·  no telemetry, no admin rights", Theme.F(12.5f), Theme.Dim, pad + 36, ay + 4);
            var gh = new RectangleF(size.Width - pad - 140, ay - 3, 140, 32);
            Draw.Button(g, gh, "GitHub page", false, Hover("gh"), Theme.Semi(12.5f));
            AddHit(gh, "gh", () => { try { Process.Start(RepoUrl); } catch { } });
        }

        void Section(Graphics g, float x, float y, float w, int rows, string title, string sub)
        {
            _sec = new RectangleF(x, y, w, 50 + rows * 52 + 6);
            Draw.FillRound(g, _sec, 14, Theme.Card);
            Draw.StrokeRound(g, _sec, 14, Theme.Border);
            Draw.Text(g, title, Theme.Semi(15), Theme.Text, x + 18, y + 14);
            if (sub != null) Draw.Text(g, sub, Theme.F(11.5f), Theme.Faint, x + 18 + Draw.Measure(g, title, Theme.Semi(15)).Width + 10, y + 17);
            _y = y + 48;
        }

        void RowText(Graphics g, string title, string sub, Color? subColor = null)
        {
            float x = _sec.X + 18;
            if (sub == null) Draw.Text(g, title, Theme.F(13.5f), Theme.Text, x, _y + 14);
            else
            {
                Draw.Text(g, title, Theme.F(13.5f), Theme.Text, x, _y + 5);
                Draw.TextClip(g, sub, Theme.F(11.5f), subColor ?? Theme.Faint, new RectangleF(x, _y + 25, _sec.Width - 110, 18));
            }
        }

        void Toggle(Graphics g, string title, string sub, bool on, string id, Action toggle, Color? subColor = null)
        {
            RowText(g, title, sub, subColor);
            var tr = new RectangleF(_sec.Right - 18 - 44, _y + 12, 44, 24);
            Draw.Toggle(g, tr, on, Hover(id));
            AddHit(new RectangleF(_sec.X + 8, _y, _sec.Width - 16, 48), id, () => { toggle(); _core.Changed(); });
            _y += 52;
        }

        void Selector(Graphics g, string title, string sub, string value, string id, Action<int> step)
        {
            RowText(g, title, sub);
            float bw = 190;
            var r = new RectangleF(_sec.Right - 18 - bw, _y + 8, bw, 32);
            Draw.FillRound(g, r, 8, Theme.Inset);
            Draw.StrokeRound(g, r, 8, Theme.Border);
            Glyphs.Chevron(g, r.X + 14, r.Y + 16, 9, Hover("step" + id + "-") ? Theme.Text : Theme.Faint, true);
            Glyphs.Chevron(g, r.Right - 14, r.Y + 16, 9, Hover("step" + id + "+") ? Theme.Text : Theme.Faint, false);
            Draw.TextClip(g, value, Theme.Semi(12.5f), Theme.Text, new RectangleF(r.X + 28, r.Y + 7, r.Width - 56, 20));
            AddHit(new RectangleF(r.X, r.Y, 28, r.Height), "step" + id + "-", () => { step(-1); _core.Changed(); });
            AddHit(new RectangleF(r.Right - 28, r.Y, 28, r.Height), "step" + id + "+", () => { step(1); _core.Changed(); });
            _y += 52;
        }
    }

    internal sealed class SettingsForm : Form
    {
        public readonly SettingsView View;

        public SettingsForm(AppCore core)
        {
            Text = "SleepWhenDone — Settings";
            Icon = Theme.AppIcon;
            BackColor = Theme.Bg;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            View = new SettingsView(core) { Dock = DockStyle.Fill };
            Controls.Add(View);
            Action inv = () => { if (!IsDisposed) View.Invalidate(); };
            core.SettingsChanged += inv;
            Action hist = () => { if (!IsDisposed && IsHandleCreated) BeginInvoke(inv); };
            History.Changed += hist;
            FormClosed += (s, e) => { core.SettingsChanged -= inv; History.Changed -= hist; };
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.DarkTitleBar(Handle, Theme.Bg);
            float k = Native.DpiOf(Handle) / 96f;
            View.UiScale = k;
            ClientSize = new Size((int)(SettingsView.W * k), (int)(SettingsView.H * k));
        }
    }
}
