using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Windows.Forms;

namespace SleepWhenDone
{
    /// <summary>Tray icon: the app icon plus a status dot (cyan = watching, amber = counting down to the action).</summary>
    internal static class TrayIconPainter
    {
        public static Bitmap Paint(int size, Color? dot)
        {
            var bmp = new Bitmap(size, size);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                using (var ic = new Icon(Theme.AppIcon, size, size)) g.DrawIcon(ic, new Rectangle(0, 0, size, size));
                if (dot != null)
                {
                    float d = size * 0.46f, x = size - d, y = size - d;
                    using (var b = new SolidBrush(Theme.Bg)) g.FillEllipse(b, x - size * 0.06f, y - size * 0.06f, d + size * 0.06f, d + size * 0.06f);
                    using (var b = new SolidBrush(dot.Value)) g.FillEllipse(b, x, y, d - size * 0.02f, d - size * 0.02f);
                }
            }
            return bmp;
        }

        public static Color? DotFor(AppCore core)
        {
            switch (core.State)
            {
                case JobState.Watching: return (core.Trigger?.Progress ?? 0) > 0 ? Theme.Warn : Theme.Accent2;
                case JobState.Countdown: return Theme.Bad;
                default: return null;
            }
        }
    }

    /// <summary>The tray application: owns the NotifyIcon, main window, countdown overlay and toasts.</summary>
    internal sealed class TrayApp : ApplicationContext
    {
        readonly AppCore _core;
        readonly NotifyIcon _tray;
        readonly ContextMenuStrip _menu;
        MainForm _main;
        SettingsForm _settings;
        CountdownForm _countdown;
        IntPtr _lastHicon = IntPtr.Zero;
        string _lastIconKey;

        public TrayApp(Settings s, bool startHidden, bool autoStart)
        {
            History.LoadTail(20);
            _core = new AppCore(s);
            _core.OpenSettings = ShowSettings;
            _core.PickProcess = PickProcess;
            _core.PickFolder = PickFolder;

            _menu = new ContextMenuStrip { Renderer = new DarkMenuRenderer(), ShowImageMargin = false, ShowCheckMargin = true };
            _menu.Font = new Font("Segoe UI", 9.5f);
            _menu.Opening += (o, e) => BuildMenu();
            _tray = new NotifyIcon { ContextMenuStrip = _menu, Visible = true };
            _tray.MouseClick += (o, e) => { if (e.Button == MouseButtons.Left) ShowMain(); };
            UpdateTray();

            _core.Updated += UpdateTray;
            _core.SettingsChanged += () => { _settings?.View.Invalidate(); UpdateTray(); };
            _core.CountdownStarted += c =>
            {
                CloseCountdown();
                _countdown = new CountdownForm(_core, c);
                _countdown.Show();
            };
            _core.CountdownEnded += CloseCountdown;
            _core.Notify += (title, text) => ToastForm.ShowToast(title, text, title.StartsWith("Dry") || title.StartsWith("Test"), ShowMain);
            _core.Begin();

            if (autoStart && !_core.StartWatching() && _core.LastError != null) startHidden = false;
            if (!startHidden) ShowMain();
        }

        void CloseCountdown()
        {
            if (_countdown == null) return;
            _countdown.ClosingNow = true;
            _countdown.Close();
            _countdown = null;
        }

        void BuildMenu()
        {
            var s = _core.Settings;
            _menu.Items.Clear();
            _menu.Items.Add(new ToolStripMenuItem("Open SleepWhenDone", null, (a, b) => ShowMain()) { Font = new Font(_menu.Font, FontStyle.Bold) });
            _menu.Items.Add(new ToolStripSeparator());
            string status = _core.State == JobState.Watching ? _core.Trigger?.Tray : _core.State == JobState.Countdown ? $"{Fmt.ActionIng(_core.Countdown.Action)} in {Math.Ceiling(_core.Countdown.Left)} s" : "Not watching";
            _menu.Items.Add(new ToolStripMenuItem(status) { Enabled = false });
            if (_core.State == JobState.Idle)
                _menu.Items.Add(new ToolStripMenuItem($"Start watching: {Fmt.TriggerTitle(s.When).ToLowerInvariant()} → {Fmt.ActionVerb(s.Then).ToLowerInvariant()}", null, (a, b) => { if (!_core.StartWatching()) ShowMain(); }));
            else if (_core.State == JobState.Watching)
                _menu.Items.Add(new ToolStripMenuItem("Stop watching", null, (a, b) => _core.StopWatching()));
            else
                _menu.Items.Add(new ToolStripMenuItem("Cancel countdown", null, (a, b) => _core.CancelCountdown()));

            var then = new ToolStripMenuItem("Then") { Enabled = _core.State == JobState.Idle };
            foreach (PowerAction a in Enum.GetValues(typeof(PowerAction)))
            {
                var aa = a;
                then.DropDownItems.Add(new ToolStripMenuItem(Fmt.ActionVerb(a), null, (x, y) => { s.Then = aa; _core.Changed(); }) { Checked = s.Then == a, Enabled = PowerActions.Available(a) });
            }
            if (then.DropDown is ToolStripDropDownMenu dd) { dd.ShowImageMargin = false; dd.ShowCheckMargin = true; }
            _menu.Items.Add(then);
            _menu.Items.Add(new ToolStripMenuItem("Test (dry run)", null, (a, b) => _core.TestRun()) { Enabled = _core.State != JobState.Countdown });
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(new ToolStripMenuItem("Start with Windows", null, (a, b) => { Settings.StartWithWindows = !Settings.StartWithWindows; _core.Changed(); }) { Checked = Settings.StartWithWindows });
            _menu.Items.Add(new ToolStripMenuItem("Settings…", null, (a, b) => ShowSettings()));
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(new ToolStripMenuItem("Exit", null, (a, b) => ExitApp()));
        }

        void UpdateTray()
        {
            var dot = TrayIconPainter.DotFor(_core);
            string key = dot?.ToArgb().ToString() ?? "none";
            if (key != _lastIconKey)
            {
                _lastIconKey = key;
                using (var bmp = TrayIconPainter.Paint(SystemInformation.SmallIconSize.Width, dot))
                {
                    var h = bmp.GetHicon();
                    var old = _tray.Icon;
                    _tray.Icon = Icon.FromHandle(h);
                    old?.Dispose();
                    if (_lastHicon != IntPtr.Zero) Native.DestroyIcon(_lastHicon);
                    _lastHicon = h;
                }
            }
            SetTooltip(_core.TooltipText());
        }

        /// <summary>NotifyIcon.Text is capped at 63 chars in .NET Framework; the shell allows 127.</summary>
        void SetTooltip(string text)
        {
            try
            {
                if (text.Length > 127) text = text.Substring(0, 127);
                var t = typeof(NotifyIcon);
                const BindingFlags F = BindingFlags.NonPublic | BindingFlags.Instance;
                if ((string)t.GetField("text", F).GetValue(_tray) == text) return;
                t.GetField("text", F).SetValue(_tray, text);
                if ((bool)t.GetField("added", F).GetValue(_tray)) t.GetMethod("UpdateIcon", F).Invoke(_tray, new object[] { true });
            }
            catch { _tray.Text = text.Length > 63 ? text.Substring(0, 63) : text; }
        }

        public void ShowMain()
        {
            if (_main == null || _main.IsDisposed) _main = new MainForm(_core);
            if (!_main.Visible) _main.Show();
            if (_main.WindowState == FormWindowState.Minimized) _main.WindowState = FormWindowState.Normal;
            _main.Activate();
            Native.SetForegroundWindow(_main.Handle);
        }

        void ShowSettings()
        {
            if (_settings == null || _settings.IsDisposed)
            {
                _settings = new SettingsForm(_core);
                _settings.FormClosed += (o, e) => _settings = null;
            }
            _settings.Show();
            _settings.Activate();
        }

        IWin32Window Owner => _main != null && _main.Visible ? _main : null;

        void PickProcess()
        {
            using (var f = new ProcessPickerForm())
            {
                if (f.ShowDialog(Owner) == DialogResult.OK && !string.IsNullOrEmpty(f.Picked))
                {
                    _core.Settings.ProcName = f.Picked;
                    _core.LastError = null;
                    _core.Changed();
                }
            }
        }

        void PickFolder()
        {
            using (var d = new FolderBrowserDialog { Description = "Pick the folder that's being downloaded or written to (e.g. the game's install folder)", ShowNewFolderButton = false })
            {
                if (_core.Settings.FolderPath.Length > 0) d.SelectedPath = _core.Settings.FolderPath;
                if (d.ShowDialog(Owner) == DialogResult.OK)
                {
                    _core.Settings.FolderPath = d.SelectedPath;
                    _core.LastError = null;
                    _core.Changed();
                }
            }
        }

        void ExitApp()
        {
            if (_core.State == JobState.Watching &&
                MessageBox.Show(Owner, "SleepWhenDone is still watching. Exit anyway? Nothing will happen when the job finishes.", "SleepWhenDone",
                                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            if (_core.State == JobState.Countdown) _core.CancelCountdown();
            if (_core.State == JobState.Watching) _core.StopWatching("Stopped: app closed");
            _core.End();
            _core.Settings.Save();
            _tray.Visible = false;
            _tray.Dispose();
            if (_main != null) { _main.AllowClose = true; _main.Close(); }
            _settings?.Close();
            if (_lastHicon != IntPtr.Zero) Native.DestroyIcon(_lastHicon);
            ExitThread();
        }
    }

    internal sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        public DarkMenuRenderer() : base(new DarkColors()) { RoundedEdges = false; }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Theme.Text : Theme.Faint;
            base.OnRenderItemText(e);
        }
        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = e.ImageRectangle;
            using (var p = new Pen(Theme.Accent2, 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(p, new[] { new PointF(r.X + r.Width * 0.2f, r.Y + r.Height * 0.52f), new PointF(r.X + r.Width * 0.42f, r.Y + r.Height * 0.74f), new PointF(r.X + r.Width * 0.82f, r.Y + r.Height * 0.28f) });
        }
        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { e.ArrowColor = Theme.Dim; base.OnRenderArrow(e); }

        sealed class DarkColors : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground => Theme.Card;
            public override Color ImageMarginGradientBegin => Theme.Card;
            public override Color ImageMarginGradientMiddle => Theme.Card;
            public override Color ImageMarginGradientEnd => Theme.Card;
            public override Color MenuBorder => Theme.Border;
            public override Color MenuItemBorder => Theme.CardHi;
            public override Color MenuItemSelected => Theme.CardHi;
            public override Color MenuItemSelectedGradientBegin => Theme.CardHi;
            public override Color MenuItemSelectedGradientEnd => Theme.CardHi;
            public override Color MenuItemPressedGradientBegin => Theme.CardHi;
            public override Color MenuItemPressedGradientEnd => Theme.CardHi;
            public override Color SeparatorDark => Theme.Border;
            public override Color SeparatorLight => Theme.Card;
            public override Color CheckBackground => Theme.Card;
            public override Color CheckSelectedBackground => Theme.CardHi;
            public override Color CheckPressedBackground => Theme.CardHi;
        }
    }
}
