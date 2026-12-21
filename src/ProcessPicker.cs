using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace SleepWhenDone
{
    internal sealed class ProcEntry
    {
        public string Name;          // without .exe
        public int Count;
        public double Cpu;           // % of whole CPU
        public long MemBytes;
        public string Title = "";
        public Bitmap Icon;
        public bool HasWindow;
    }

    /// <summary>Snapshots running programs (current session), grouped by exe name, with CPU % between two snapshots.</summary>
    internal sealed class ProcScanner
    {
        readonly Dictionary<int, TimeSpan> _cpu = new Dictionary<int, TimeSpan>();
        readonly Dictionary<int, string> _paths = new Dictionary<int, string>();
        static readonly Dictionary<string, Bitmap> _icons = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        DateTime _last;
        static readonly HashSet<string> Skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "Idle", "System", "Registry", "smss", "csrss", "wininit", "winlogon", "services", "lsass", "svchost", "fontdrvhost", "dwm", "Memory Compression",
          "conhost", "RuntimeBroker", "sihost", "ctfmon", "dllhost", "taskhostw", "SearchHost", "StartMenuExperienceHost", "ShellExperienceHost",
          "TextInputHost", "SecurityHealthSystray", "WmiPrvSE", "audiodg", "smartscreen", "SearchIndexer", "spoolsv", "WUDFHost", "LsaIso", "SleepWhenDone" };

        public List<ProcEntry> Scan()
        {
            var now = DateTime.Now;
            double dt = _last == default ? 0 : (now - _last).TotalSeconds;
            _last = now;
            int session = Process.GetCurrentProcess().SessionId;
            var groups = new Dictionary<string, ProcEntry>(StringComparer.OrdinalIgnoreCase);
            var alive = new HashSet<int>();
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (p.SessionId != session || Skip.Contains(p.ProcessName)) continue;
                    alive.Add(p.Id);
                    if (!_paths.TryGetValue(p.Id, out var path))
                    {
                        try { path = p.MainModule?.FileName; } catch { path = null; }
                        _paths[p.Id] = path;
                    }
                    if (path == null) continue;   // not ours to read (elevated / protected)
                    if (!groups.TryGetValue(p.ProcessName, out var e))
                        groups[p.ProcessName] = e = new ProcEntry { Name = p.ProcessName, Icon = IconFor(path) };
                    e.Count++;
                    try { e.MemBytes += p.WorkingSet64; } catch { }
                    try
                    {
                        var t = p.TotalProcessorTime;
                        if (dt > 0 && _cpu.TryGetValue(p.Id, out var prev)) e.Cpu += (t - prev).TotalSeconds / dt / Environment.ProcessorCount * 100;
                        _cpu[p.Id] = t;
                    }
                    catch { }
                    try
                    {
                        if (p.MainWindowHandle != IntPtr.Zero) { e.HasWindow = true; if (e.Title.Length == 0) e.Title = p.MainWindowTitle ?? ""; }
                    }
                    catch { }
                }
                catch { }
                finally { p.Dispose(); }
            }
            foreach (var id in _cpu.Keys.Where(k => !alive.Contains(k)).ToList()) _cpu.Remove(id);
            foreach (var id in _paths.Keys.Where(k => !alive.Contains(k)).ToList()) _paths.Remove(id);
            return groups.Values.OrderByDescending(e => e.Cpu >= 0.5 ? e.Cpu : 0).ThenByDescending(e => e.HasWindow).ThenByDescending(e => e.Cpu)
                                .ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        static Bitmap IconFor(string path)
        {
            if (_icons.TryGetValue(path, out var b)) return b;
            try { using (var ic = Icon.ExtractAssociatedIcon(path)) b = ic?.ToBitmap(); } catch { b = null; }
            _icons[path] = b;
            return b;
        }
    }

    internal sealed class PickerView : DrawView
    {
        public List<ProcEntry> Items = new List<ProcEntry>();
        public string Filter = "";
        public bool HideTitles;
        public Action<string> OnPick = _ => { };
        public Action OnCancel = () => { };
        public const float W = 620, H = 600, RowH = 46, ListTop = 112, ListBottomPad = 76;
        float _scroll;

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            _scroll -= e.Delta / 120f * RowH * 1.5f;
            Invalidate();
        }

        List<ProcEntry> Shown() => Items.Where(i => Filter.Length == 0 || i.Name.IndexOf(Filter.Trim().Replace(".exe", ""), StringComparison.OrdinalIgnoreCase) >= 0 || (!HideTitles && i.Title.IndexOf(Filter, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();

        protected override void Render(Graphics g, SizeF size)
        {
            float pad = 24;
            Draw.Text(g, "Choose a program", Theme.Semi(21), Theme.Text, pad, 16);
            Draw.Text(g, "Pick what you're waiting for. Busy programs are listed first.", Theme.F(12.5f), Theme.Dim, pad + 1, 46);
            // search box frame (the TextBox sits inside it)
            var sr = new RectangleF(pad, 70, size.Width - pad * 2, 34);
            Draw.FillRound(g, sr, 9, Theme.Inset);
            Draw.StrokeRound(g, sr, 9, Theme.Border);
            if (Filter.Length == 0) Draw.Text(g, "Search, or type an exe name like HandBrake.exe", Theme.F(13), Theme.Faint, sr.X + 12, sr.Y + 8);

            var list = Shown();
            float top = ListTop + 6, bottom = size.Height - ListBottomPad;
            float contentH = list.Count * RowH;
            _scroll = Math.Max(0, Math.Min(_scroll, Math.Max(0, contentH - (bottom - top))));
            // column headers
            Draw.Text(g, "PROGRAM", Theme.Semi(10.5f), Theme.Faint, pad + 46, ListTop - 2 + 4);
            Draw.TextRight(g, "CPU", Theme.Semi(10.5f), Theme.Faint, size.Width - pad - 96, ListTop + 2);
            Draw.TextRight(g, "MEMORY", Theme.Semi(10.5f), Theme.Faint, size.Width - pad - 12, ListTop + 2);
            top += 16;
            var st = g.Save();
            g.SetClip(new RectangleF(0, top, size.Width, bottom - top));
            float y = top - _scroll;
            for (int i = 0; i < list.Count; i++, y += RowH)
            {
                if (y + RowH < top || y > bottom) continue;
                var e = list[i];
                var rr = new RectangleF(pad, y + 2, size.Width - pad * 2, RowH - 4);
                string id = "p:" + e.Name;
                if (Hover(id)) Draw.FillRound(g, rr, 9, Theme.CardHi);
                if (e.Icon != null) g.DrawImage(e.Icon, rr.X + 10, rr.Y + 9, 24, 24);
                else Draw.FillRound(g, new RectangleF(rr.X + 10, rr.Y + 9, 24, 24), 5, Theme.Border);
                string nm = e.Name + ".exe" + (e.Count > 1 ? $"  ×{e.Count}" : "");
                bool hasTitle = !HideTitles && e.Title.Length > 0;
                Draw.TextClip(g, nm, Theme.Semi(13.5f), Theme.Text, new RectangleF(rr.X + 46, rr.Y + (hasTitle ? 4 : 11), rr.Width - 230, 20));
                if (hasTitle) Draw.TextClip(g, e.Title, Theme.F(11.5f), Theme.Faint, new RectangleF(rr.X + 46, rr.Y + 22, rr.Width - 230, 18));
                Color cc = e.Cpu >= 20 ? Theme.Warn : e.Cpu >= 1 ? Theme.Accent2 : Theme.Dim;
                Draw.TextRight(g, Fmt.Pct(e.Cpu), Theme.Semi(13), cc, rr.Right - 96 + pad - pad, rr.Y + 11);
                Draw.TextRight(g, Fmt.Bytes(e.MemBytes), Theme.F(13), Theme.Dim, rr.Right - 12, rr.Y + 11);
                var hit = rr; hit.Intersect(new RectangleF(0, top, size.Width, bottom - top));
                var name = e.Name;
                if (!Snapshotting) AddHit(hit, id, () => OnPick(name));
            }
            if (list.Count == 0)
                Draw.Text(g, Items.Count == 0 ? "Reading running programs…" : "No running program matches. You can still use the name you typed.", Theme.F(12.5f), Theme.Dim, pad + 12, top + 10);
            g.Restore(st);

            // footer
            using (var p = new Pen(Theme.Border)) g.DrawLine(p, 0, bottom + 8, size.Width, bottom + 8);
            float by = size.Height - 56;
            var cancel = new RectangleF(size.Width - pad - 110, by, 110, 38);
            Draw.Button(g, cancel, "Cancel", false, Hover("cancel"));
            AddHit(cancel, "cancel", () => OnCancel());
            string typed = ProcUtil.Clean(Filter);
            if (typed.Length > 0 && typed.IndexOfAny(new[] { '\\', '/', ':', '*', '?', '"', '<', '>', '|' }) < 0)
            {
                var use = new RectangleF(cancel.X - 12 - 230, by, 230, 38);
                Draw.Button(g, use, "", true, Hover("use"));
                Draw.TextClip(g, $"Use \"{typed}.exe\"", Theme.Semi(13), Color.White, new RectangleF(use.X + 14, use.Y + 10, use.Width - 28, 20));
                AddHit(use, "use", () => OnPick(typed));
            }
            Draw.Text(g, $"{list.Count} programs", Theme.F(12), Theme.Faint, pad, by + 11);
        }
    }

    internal sealed class ProcessPickerForm : Form
    {
        readonly PickerView _v;
        readonly TextBox _search;
        readonly Timer _refresh = new Timer { Interval = 1500 };
        readonly ProcScanner _scanner = new ProcScanner();
        public string Picked;

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        public ProcessPickerForm()
        {
            Text = "SleepWhenDone — choose a program";
            Icon = Theme.AppIcon;
            BackColor = Theme.Bg;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false; MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            ShowInTaskbar = false;
            KeyPreview = true;
            _v = new PickerView { Dock = DockStyle.Fill };
            _search = new TextBox { BorderStyle = BorderStyle.None, BackColor = Theme.Inset, ForeColor = Theme.Text };
            _v.Controls.Add(_search);
            Controls.Add(_v);
            _search.TextChanged += (s, e) => { _v.Filter = _search.Text; _v.Invalidate(); };
            _v.OnPick = name => { Picked = name; DialogResult = DialogResult.OK; Close(); };
            _v.OnCancel = () => { DialogResult = DialogResult.Cancel; Close(); };
            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
                if (e.KeyCode == Keys.Enter && ProcUtil.Clean(_search.Text).Length > 0) { Picked = ProcUtil.Clean(_search.Text); DialogResult = DialogResult.OK; Close(); e.SuppressKeyPress = true; }
            };
            _refresh.Tick += (s, e) => { _v.Items = _scanner.Scan(); _v.Invalidate(); };
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.DarkTitleBar(Handle, Theme.Bg);
            float k = Native.DpiOf(Handle) / 96f;
            _v.UiScale = k;
            ClientSize = new Size((int)(PickerView.W * k), (int)(PickerView.H * k));
            _search.Font = new Font("Segoe UI", 13 * k, GraphicsUnit.Pixel);
            _search.Bounds = new Rectangle((int)(36 * k), (int)(78 * k), (int)((PickerView.W - 72) * k), (int)(20 * k));
            try { SendMessage(_search.Handle, 0x1501, (IntPtr)1, "Search, or type an exe name like HandBrake.exe"); } catch { }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _v.Items = _scanner.Scan();
            _v.Invalidate();
            _refresh.Start();
            _search.Focus();
        }

        protected override void OnFormClosed(FormClosedEventArgs e) { _refresh.Stop(); base.OnFormClosed(e); }
    }
}
