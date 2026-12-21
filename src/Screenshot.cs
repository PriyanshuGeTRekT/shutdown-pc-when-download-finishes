using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace SleepWhenDone
{
    /// <summary>
    /// --screenshot &lt;folder&gt; [--wait seconds]: runs a real "download finishes → shut down" job in dry-run mode on this
    /// PC's live network traffic (start a download yourself while it runs), and renders each stage at 2x:
    /// main.png (download done, quiet timer running), countdown.png, toast.png (the dry-run result), settings.png
    /// (real history) and picker.png (real running programs, no window titles). Never writes settings, logs or the registry.
    /// </summary>
    internal sealed class ScreenshotRunner : ApplicationContext
    {
        const float S = 2f;
        readonly string _folder;
        readonly int _wait;
        readonly AppCore _core;
        readonly ProgressForm _progress;
        readonly DateTime _start = DateTime.Now;
        readonly ProcScanner _scanner = new ProcScanner();
        bool _mainDone, _countdownDone, _finished;
        DateTime? _countdownAt;
        string _toastTitle, _toastBody;
        string _phase = "Waiting for a download to start…";

        public ScreenshotRunner(string folder, int wait)
        {
            _folder = folder; _wait = wait;
            Directory.CreateDirectory(_folder);
            History.Persist = false;
            AppCore.Mute = true;
            var s = new Settings
            {
                Persist = false, When = TriggerKind.Download, Then = PowerAction.Shutdown,
                NetThresholdKB = 100, NetIdleSec = 60, GraphMinutes = 2,
            };
            _core = new AppCore(s);
            _core.Notify += (t, b) => { _toastTitle = t; _toastBody = b; };
            _core.CountdownStarted += c => _countdownAt = DateTime.Now;
            _core.Updated += OnTick;
            _core.Begin();
            _scanner.Scan();
            _core.StartWatching();

            _progress = new ProgressForm(() => $"{_phase}  ({Math.Max(0, _wait - (int)(DateTime.Now - _start).TotalSeconds)} s left)");
            _progress.Show();
        }

        void OnTick()
        {
            if (_finished || _progress == null) return;
            _progress.Invalidate(true);
            var now = DateTime.Now;
            try
            {
                var t = _core.Trigger;
                if (_core.State == JobState.Watching && t != null)
                    _phase = !t.Armed ? "Waiting for a download to start…" : t.Progress > 0 ? "Download finished, waiting for quiet…" : "Download running…";
                // main window: download finished and the quiet timer is half way
                if (!_mainDone && _core.State == JobState.Watching && t != null && t.Armed && t.Progress >= 0.5)
                {
                    RenderMain(now);
                    _mainDone = true;
                }
                if (_core.State == JobState.Countdown)
                {
                    _phase = "Countdown (dry run)…";
                    if (!_countdownDone && _countdownAt != null && (now - _countdownAt.Value).TotalSeconds >= 17)
                    {
                        var c = _core.Countdown;
                        var v = new CountdownView { Countdown = new Countdown { Action = c.Action, Reason = c.Reason, Seconds = c.Seconds, Dry = c.Dry, Start = c.Start, FixedNow = now } };
                        using (var bmp = v.Snapshot(new SizeF(1280, 720), S))
                            bmp.Save(Path.Combine(_folder, "countdown.png"), ImageFormat.Png);
                        _countdownDone = true;
                    }
                }
                if (_toastTitle != null && _core.State == JobState.Idle)
                {
                    RenderRest();
                    Finish();
                    return;
                }
                if ((now - _start).TotalSeconds >= _wait)
                {
                    if (!_mainDone) RenderMain(now);
                    File.WriteAllText(Path.Combine(_folder, "screenshot-note.txt"), "Timed out before the dry-run job finished. Start a download (e.g. curl) right after launching --screenshot.");
                    RenderRest();
                    Finish();
                }
            }
            catch (Exception ex)
            {
                File.WriteAllText(Path.Combine(_folder, "screenshot-error.txt"), ex.ToString());
                Finish();
            }
        }

        void Finish()
        {
            _finished = true;
            _core.End();
            _progress.Close();
            ExitThread();
        }

        void RenderMain(DateTime now)
        {
            var main = new MainView(_core) { FixedNow = now };
            using (var content = main.Snapshot(new SizeF(MainView.W, MainView.H), S))
            using (var framed = Frame(content, "SleepWhenDone — dry run"))
                framed.Save(Path.Combine(_folder, "main.png"), ImageFormat.Png);
        }

        void RenderRest()
        {
            if (_toastTitle != null)
            {
                var tv = new ToastView { Title = _toastTitle, Body = _toastBody, Dry = true, BackColor = Theme.Card };
                using (var bmp = tv.Snapshot(new SizeF(ToastView.W, ToastView.H), S, transparentCorners: true))
                    bmp.Save(Path.Combine(_folder, "toast.png"), ImageFormat.Png);
            }

            // settings window (real Start-with-Windows state + the real history of this run, never changes anything)
            var sv = new SettingsView(_core) { StartWithWindowsOverride = Settings.StartWithWindows };
            using (var content = sv.Snapshot(new SizeF(SettingsView.W, SettingsView.H), S))
            using (var framed = Frame(content, "SleepWhenDone — Settings"))
                framed.Save(Path.Combine(_folder, "settings.png"), ImageFormat.Png);

            // program picker: real running programs, names only (window titles hidden for privacy)
            var pv = new PickerView { Items = _scanner.Scan(), HideTitles = true };
            using (var content = pv.Snapshot(new SizeF(PickerView.W, PickerView.H), S))
            using (var framed = Frame(content, "SleepWhenDone — choose a program"))
                framed.Save(Path.Combine(_folder, "picker.png"), ImageFormat.Png);
        }

        /// <summary>Wraps a rendered view in a Windows 11 style dark window frame.</summary>
        static Bitmap Frame(Bitmap content, string title)
        {
            int cap = (int)(34 * S), w = content.Width, h = content.Height + cap;
            var bmp = new Bitmap(w, h);
            using (var g = Graphics.FromImage(bmp))
            {
                Draw.Setup(g);
                var r = new RectangleF(0, 0, w - 1, h - 1);
                using (var path = Draw.Round(r, 8 * S))
                {
                    g.SetClip(path);
                    g.Clear(Theme.Bg);
                    g.DrawImage(content, 0, cap, content.Width, content.Height);
                    g.ResetClip();
                    g.DrawImage(Theme.AppIconBitmap(32), 12 * S, 9 * S, 16 * S, 16 * S);
                    using (var f = new Font("Segoe UI", 12 * S, GraphicsUnit.Pixel))
                    using (var b = new SolidBrush(Theme.Dim)) g.DrawString(title, f, b, 36 * S, 8.5f * S, Draw.Typo);
                    using (var pen = new Pen(Theme.Dim, 1 * S))
                    {
                        float cy = cap / 2f, x = w - 23 * S;
                        g.DrawLine(pen, x - 5 * S, cy - 5 * S, x + 5 * S, cy + 5 * S); g.DrawLine(pen, x - 5 * S, cy + 5 * S, x + 5 * S, cy - 5 * S);
                        x -= 46 * S; g.DrawLine(pen, x - 5 * S, cy, x + 5 * S, cy);
                    }
                    using (var pen = new Pen(Theme.Border, 1 * S)) g.DrawPath(pen, path);
                }
            }
            return bmp;
        }

        sealed class ProgressForm : Form
        {
            sealed class V : DrawView
            {
                public Func<string> Text2;
                protected override void Render(Graphics g, SizeF size)
                {
                    Draw.FillRound(g, new RectangleF(0.5f, 0.5f, size.Width - 1, size.Height - 1), 10, Theme.Card);
                    g.DrawImage(Theme.AppIconBitmap(32), 14, 14, 26, 26);
                    Draw.Text(g, "SleepWhenDone screenshot mode (dry run)", Theme.Semi(13), Theme.Text, 50, 10);
                    Draw.Text(g, Text2(), Theme.F(12), Theme.Dim, 50, 29);
                }
            }
            public ProgressForm(Func<string> text)
            {
                FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = true; TopMost = true; Text = "SleepWhenDone screenshot mode";
                StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None; BackColor = Theme.Bg;
                var v = new V { Text2 = text, Dock = DockStyle.Fill };
                Controls.Add(v);
                HandleCreated += (s, e) =>
                {
                    float k = Native.DpiOf(Handle) / 96f; v.UiScale = k;
                    var wa = Screen.PrimaryScreen.WorkingArea;
                    Bounds = new Rectangle(wa.Left + (int)(20 * k), wa.Bottom - (int)(74 * k), (int)(400 * k), (int)(54 * k));
                };
            }
            protected override bool ShowWithoutActivation => true;
        }
    }
}
