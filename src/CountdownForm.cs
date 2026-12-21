using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SleepWhenDone
{
    /// <summary>The full-screen "Shutting down in 60 s" overlay. Cancel is the big default button; Esc cancels too.</summary>
    internal sealed class CountdownView : DrawView
    {
        public Countdown Countdown;
        public Action OnCancel = () => { }, OnNow = () => { };
        public const float CardW = 620, CardH = 384;

        protected override void Render(Graphics g, SizeF size)
        {
            var c = Countdown;
            if (c == null) return;
            // subtle radial glow behind the card
            var card = new RectangleF((size.Width - CardW) / 2, (size.Height - CardH) / 2, CardW, CardH);
            using (var path = new GraphicsPath())
            {
                var glow = RectangleF.Inflate(card, 260, 200);
                path.AddEllipse(glow);
                using (var b = new PathGradientBrush(path) { CenterColor = Theme.A(Theme.Warn, 34), SurroundColors = new[] { Theme.A(Theme.Warn, 0) } })
                    g.FillPath(b, path);
            }
            Draw.FillRound(g, card, 22, Theme.Card);
            Draw.StrokeRound(g, card, 22, Theme.A(Theme.Warn, 120), 1.5f);

            // header line
            g.DrawImage(Theme.AppIconBitmap(32), card.X + 24, card.Y + 22, 22, 22);
            Draw.Text(g, "SleepWhenDone", Theme.Semi(13), Theme.Dim, card.X + 54, card.Y + 23);
            if (c.Dry)
            {
                string t = c.Test ? "TEST · DRY RUN" : "DRY RUN";
                float tw = Draw.Measure(g, t, Theme.Semi(10.5f)).Width + 20;
                var br = new RectangleF(card.Right - 24 - tw, card.Y + 22, tw, 22);
                Draw.Pill(g, br, Theme.A(Theme.Warn, 40), Theme.A(Theme.Warn, 150));
                Draw.TextCenter(g, t, Theme.Semi(10.5f), Theme.Warn, br);
            }

            // ring
            double left = c.Left;
            float cx = card.X + 130, cy = card.Y + 170, R = 76;
            using (var p = new Pen(Theme.Inset, 12)) g.DrawEllipse(p, cx - R, cy - R, R * 2, R * 2);
            float sweep = (float)(360 * left / c.Seconds);
            if (sweep > 0.5f)
                using (var p = new Pen(Theme.Warn, 12) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawArc(p, cx - R, cy - R, R * 2, R * 2, -90, sweep);
            string secs = Math.Ceiling(left).ToString();
            var nf = Theme.Light(58);
            var ns = Draw.Measure(g, secs, nf);
            Draw.Text(g, secs, nf, Theme.Text, cx - ns.Width / 2, cy - ns.Height / 2 - 10);
            var sf = Theme.Semi(11.5f);
            Draw.Text(g, "SECONDS", sf, Theme.Faint, cx - Draw.Measure(g, "SECONDS", sf).Width / 2, cy + 26);

            // text
            float tx = card.X + 246, tW = card.Right - 28 - tx;
            Glyphs.Action(g, c.Action, tx + 13, card.Y + 104, 12, Theme.Warn);
            Draw.TextClip(g, Fmt.ActionIng(c.Action) + "…", Theme.Semi(25), Theme.Text, new RectangleF(tx + 34, card.Y + 88, tW - 34, 36));
            Draw.TextWrap(g, c.Reason, Theme.F(14), Theme.Dim, new RectangleF(tx, card.Y + 136, tW, 44));
            string note = c.Dry ? "Dry run: when this reaches zero, SleepWhenDone only writes it to the history. Your PC stays on."
                                : "Save your work or cancel now. Apps with unsaved changes may ask before closing.";
            Draw.TextWrap(g, note, Theme.F(12.5f), c.Dry ? Theme.Warn : Theme.Faint, new RectangleF(tx, card.Y + 190, tW, 40));

            // buttons
            float by = card.Bottom - 96;
            var cancel = new RectangleF(card.X + 28, by, CardW - 56 - 190 - 14, 56);
            var now = new RectangleF(cancel.Right + 14, by, 190, 56);
            Draw.FillRound(g, cancel, 12, Hover("cancel") ? Theme.Mix(Theme.Accent, Color.White, 0.15f) : Theme.Accent);
            Draw.TextCenter(g, "Cancel", Theme.Semi(18), Color.White, cancel);
            AddHit(cancel, "cancel", () => OnCancel());
            Draw.Button(g, now, Fmt.ActionVerb(c.Action) + " now", false, Hover("now"), Theme.Semi(14));
            AddHit(now, "now", () => OnNow());
            Draw.Text(g, "Press Esc to cancel", Theme.F(12), Theme.Faint, card.X + 28, card.Bottom - 30);
        }
    }

    internal sealed class CountdownForm : Form
    {
        readonly CountdownView _view;
        readonly Timer _t = new Timer { Interval = 100 };
        public bool ClosingNow;

        public CountdownForm(AppCore core, Countdown c)
        {
            Text = $"SleepWhenDone: {Fmt.ActionIng(c.Action)} in {c.Seconds} s";
            Icon = Theme.AppIcon;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            TopMost = true;
            ShowInTaskbar = true;
            BackColor = Theme.Bg;
            Opacity = 0.97;
            KeyPreview = true;
            var scr = Screen.FromPoint(Cursor.Position);
            Bounds = scr.Bounds;
            _view = new CountdownView { Countdown = c, Dock = DockStyle.Fill, BackColor = Theme.Bg };
            _view.OnCancel = () => core.CancelCountdown();
            _view.OnNow = () => core.FinishCountdown(true);
            Controls.Add(_view);
            _t.Tick += (s, e) =>
            {
                _view.Invalidate();
                // keep it on top of games / other topmost windows
                if (!ClosingNow && Form.ActiveForm != this && c.Left > 1 && (DateTime.Now - c.Start).TotalSeconds < 2) Activate();
            };
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) core.CancelCountdown(); };
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            _view.UiScale = Native.DpiOf(Handle) / 96f;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _t.Start();
            Activate();
            Native.SetForegroundWindow(Handle);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _t.Stop();
            base.OnFormClosed(e);
        }
    }

    // ------------------------------------------------------------------ toast
    internal sealed class ToastView : DrawView
    {
        public string Title = "", Body = "";
        public bool Dry;
        public const float W = 420, H = 88;
        public Action OnClose = () => { };

        protected override void Render(Graphics g, SizeF size)
        {
            var r = new RectangleF(0.5f, 0.5f, size.Width - 1, size.Height - 1);
            Draw.FillRound(g, r, 12, Theme.Card);
            using (var p = Draw.Round(r, 12))
            using (var b = new LinearGradientBrush(r, Theme.A(Dry ? Theme.Warn : Theme.Good, 34), Theme.A(Theme.Card, 0), 0f)) g.FillPath(b, p);
            Draw.StrokeRound(g, r, 12, Theme.A(Dry ? Theme.Warn : Theme.Good, 140));
            g.DrawImage(Theme.AppIconBitmap(64), 18, 22, 40, 40);
            Draw.TextClip(g, Title, Theme.Semi(15), Theme.Text, new RectangleF(72, 16, size.Width - 110, 24));
            Draw.TextWrap(g, Body, Theme.F(12.5f), Theme.Dim, new RectangleF(72, 42, size.Width - 92, 38));
            if (!Snapshotting)
            {
                Draw.Cross(g, size.Width - 22, 22, 4.5f, Hover("x") ? Theme.Text : Theme.Faint);
                AddHit(new RectangleF(size.Width - 38, 6, 32, 32), "x", () => OnClose());
            }
        }
    }

    internal sealed class ToastForm : Form
    {
        static ToastForm _current;
        readonly ToastView _v;
        readonly Timer _life = new Timer();

        public static void ShowToast(string title, string body, bool dry, Action open)
        {
            try { _current?.Close(); } catch { }
            _current = new ToastForm(title, body, dry, open);
            _current.Show();
        }

        ToastForm(string title, string body, bool dry, Action open)
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true;
            StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None; BackColor = Theme.Card;
            Text = "SleepWhenDone";
            _v = new ToastView { Title = title, Body = body, Dry = dry, Dock = DockStyle.Fill, BackColor = Theme.Card };
            _v.OnClose = Close;
            _v.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left && !(e.X > _v.Width - 40 * _v.UiScale && e.Y < 40 * _v.UiScale)) { open(); Close(); } };
            Controls.Add(_v);
            _life.Interval = 20000;
            _life.Tick += (s, e) => Close();
        }

        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= Native.WS_EX_TOOLWINDOW | Native.WS_EX_TOPMOST; return cp; }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            float k = Native.DpiOf(Handle) / 96f;
            _v.UiScale = k;
            var wa = Screen.PrimaryScreen.WorkingArea;
            int w = (int)(ToastView.W * k), h = (int)(ToastView.H * k);
            Bounds = new Rectangle(wa.Right - w - (int)(16 * k), wa.Bottom - h - (int)(16 * k), w, h);
            Native.RoundCorners(Handle);
            _life.Start();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _life.Stop();
            if (_current == this) _current = null;
            base.OnFormClosed(e);
        }
    }
}
