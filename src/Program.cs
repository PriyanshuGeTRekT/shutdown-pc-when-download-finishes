using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace SleepWhenDone
{
    internal static class Program
    {
        const string MutexName = @"Local\SleepWhenDone_SingleInstance_4b1e";
        const string ShowEventName = @"Local\SleepWhenDone_ShowWindow_4b1e";

        public const string Usage =
@"SleepWhenDone.exe [options]

  --when download            download speed stays below --below KB/s for --for
  --when steam               Steam finishes downloading
  --when exit:NAME           program NAME.exe closes
  --when cpu:NAME            NAME.exe CPU stays below --below % for --for
  --when folder:PATH         folder stops changing for --for
  --when timer:30m           after a set time
  --then shutdown|restart|sleep|hibernate|signout|lock|notify
  --below N                  KB/s (download) or % (cpu)
  --for 30s|3m|1h            how long it must stay idle
  --dry-run                  never shut down etc.: the action is only logged
  --tray                     start hidden in the tray
  --screenshot FOLDER        render README screenshots (implies --dry-run)

With --when the job starts right away.";

        [STAThread]
        static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += (s, e) => LogCrash(e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => LogCrash(e.ExceptionObject as Exception);

            bool Has(string f) => args.Any(a => a.Equals(f, StringComparison.OrdinalIgnoreCase));
            string Val(string f)
            {
                int i = Array.FindIndex(args, a => a.Equals(f, StringComparison.OrdinalIgnoreCase));
                return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
            }

            if (Has("--help") || Has("-h") || Has("/?"))
            {
                MessageBox.Show(Usage, "SleepWhenDone", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return 0;
            }

            // Safety switch: decided once, here, before anything else runs.
            PowerActions.ForceDryRun = Has("--dry-run") || Has("--screenshot");

            if (Has("--screenshot"))
            {
                var v = Val("--screenshot");
                string folder = v != null && !v.StartsWith("--") ? v : "docs";
                int wait = 420;
                if (int.TryParse(Val("--wait"), out var w)) wait = Math.Max(30, w);
                Application.Run(new ScreenshotRunner(Path.GetFullPath(folder), wait));
                return 0;
            }

            var settings = Settings.Load();
            bool autoStart = false;
            var when = Val("--when");
            if (when != null)
            {
                var err = ApplyCli(settings, when, Val("--then"), Val("--below"), Val("--for"));
                if (err != null) { MessageBox.Show(err + "\n\n" + Usage, "SleepWhenDone", MessageBoxButtons.OK, MessageBoxIcon.Warning); return 2; }
                autoStart = true;
            }
            else if (Val("--then") != null && TryAction(Val("--then"), out var a0)) settings.Then = a0;

            bool startHidden = Has("--tray");
            using (var mutex = new Mutex(true, MutexName, out bool first))
            {
                if (!first)
                {
                    try { using (var ev = EventWaitHandle.OpenExisting(ShowEventName)) ev.Set(); } catch { }
                    return 0;
                }
                if (autoStart) settings.Save();
                using (var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName))
                {
                    var app = new TrayApp(settings, startHidden, autoStart);
                    var sync = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
                    ThreadPool.RegisterWaitForSingleObject(showEvent, (st, to) => sync.Post(_ => app.ShowMain(), null), null, -1, false);
                    Application.Run(app);
                }
                GC.KeepAlive(mutex);
            }
            return 0;
        }

        static bool TryAction(string s, out PowerAction a)
        {
            s = (s ?? "").Replace("-", "").Replace(" ", "").ToLowerInvariant();
            switch (s)
            {
                case "shutdown": case "off": a = PowerAction.Shutdown; return true;
                case "restart": case "reboot": a = PowerAction.Restart; return true;
                case "sleep": case "suspend": a = PowerAction.Sleep; return true;
                case "hibernate": a = PowerAction.Hibernate; return true;
                case "signout": case "logoff": case "logout": a = PowerAction.SignOut; return true;
                case "lock": a = PowerAction.Lock; return true;
                case "notify": case "none": a = PowerAction.Notify; return true;
            }
            a = PowerAction.Notify; return false;
        }

        /// <summary>"90", "90s", "3m", "1h", "1.5h" → seconds.</summary>
        static int? ParseDur(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            s = s.Trim().ToLowerInvariant();
            double mul = 1;
            if (s.EndsWith("min")) { mul = 60; s = s.Substring(0, s.Length - 3); }
            else if (s.EndsWith("s")) s = s.Substring(0, s.Length - 1);
            else if (s.EndsWith("m")) { mul = 60; s = s.Substring(0, s.Length - 1); }
            else if (s.EndsWith("h")) { mul = 3600; s = s.Substring(0, s.Length - 1); }
            return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v > 0 ? (int?)Math.Round(v * mul) : null;
        }

        static string ApplyCli(Settings s, string when, string then, string below, string dur)
        {
            if (then != null)
            {
                if (!TryAction(then, out var a)) return $"Unknown --then value \"{then}\".";
                s.Then = a;
            }
            int? secs = ParseDur(dur);
            int.TryParse(below, NumberStyles.Integer, CultureInfo.InvariantCulture, out int bl);
            int colon = when.IndexOf(':');
            string kind = (colon > 0 ? when.Substring(0, colon) : when).ToLowerInvariant();
            string arg = colon > 0 ? when.Substring(colon + 1).Trim('"') : "";
            switch (kind)
            {
                case "download": case "network":
                    s.When = TriggerKind.Download;
                    if (bl > 0) s.NetThresholdKB = bl;
                    if (secs != null) s.NetIdleSec = Math.Max(10, secs.Value);
                    break;
                case "steam":
                    s.When = TriggerKind.Steam;
                    if (secs != null) s.SteamGraceSec = Math.Max(10, secs.Value);
                    break;
                case "exit": case "process":
                    if (arg.Length == 0) return "--when exit:NAME needs a program name.";
                    s.When = TriggerKind.ProcessExit; s.ProcName = ProcUtil.Clean(arg);
                    break;
                case "cpu": case "idle":
                    if (arg.Length == 0) return "--when cpu:NAME needs a program name.";
                    s.When = TriggerKind.ProcessIdle; s.ProcName = ProcUtil.Clean(arg);
                    if (bl > 0) s.CpuThreshold = Math.Min(90, bl);
                    if (secs != null) s.CpuIdleSec = Math.Max(10, secs.Value);
                    break;
                case "folder":
                    if (arg.Length == 0) return "--when folder:PATH needs a folder.";
                    s.When = TriggerKind.Folder; s.FolderPath = Path.GetFullPath(arg);
                    if (secs != null) s.FolderIdleSec = Math.Max(10, secs.Value);
                    break;
                case "timer":
                    var t = ParseDur(arg.Length > 0 ? (arg.Any(char.IsLetter) ? arg : arg + "m") : dur);
                    if (t == null) return "--when timer:30m needs a duration.";
                    s.When = TriggerKind.Timer; s.TimerMin = Math.Max(1, (int)Math.Round(t.Value / 60.0));
                    break;
                default: return $"Unknown --when value \"{when}\".";
            }
            return null;
        }

        static void LogCrash(Exception ex)
        {
            if (ex == null) return;
            try
            {
                Directory.CreateDirectory(Settings.Dir);
                File.AppendAllText(Path.Combine(Settings.Dir, "error.log"), DateTime.Now.ToString("s") + "  " + ex + Environment.NewLine + Environment.NewLine);
            }
            catch { }
        }
    }
}
