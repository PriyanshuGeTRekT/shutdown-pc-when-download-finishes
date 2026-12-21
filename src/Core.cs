using System;
using System.IO;
using System.Media;

namespace SleepWhenDone
{
    internal enum JobState { Idle, Watching, Countdown }

    internal sealed class Countdown
    {
        public PowerAction Action;
        public string Reason;
        public int Seconds;
        public bool Dry;       // final action is only logged
        public bool Test;      // started from the "Test (dry run)" button
        public DateTime Start = DateTime.Now;
        public DateTime? FixedNow;   // screenshot mode
        public double Left => Math.Max(0, Seconds - ((FixedNow ?? DateTime.Now) - Start).TotalSeconds);
    }

    /// <summary>Shared state: settings, network monitor, the running job. Used by the tray app and by screenshot mode.</summary>
    internal sealed class AppCore
    {
        public const int CountdownSeconds = 60;   // mandatory, not configurable
        public const int TestSeconds = 10;

        public Settings Settings;
        public readonly NetMonitor Net = new NetMonitor();
        public JobState State { get; private set; } = JobState.Idle;
        public Trigger Trigger { get; private set; }
        public TriggerKind RunningKind { get; private set; }
        public PowerAction RunningAction { get; private set; }
        public DateTime WatchStarted { get; private set; }
        public Countdown Countdown { get; private set; }
        public string LastError;
        public string LastResult;       // last history line produced by a finished job

        public event Action Updated;              // every second
        public event Action SettingsChanged;
        public event Action<Countdown> CountdownStarted;
        public event Action CountdownEnded;
        public event Action<string, string> Notify;   // title, text

        // UI hooks (wired by TrayApp; no-ops in screenshot mode)
        public Action OpenSettings = () => { }, PickProcess = () => { }, PickFolder = () => { };

        readonly System.Windows.Forms.Timer _timer = new System.Windows.Forms.Timer { Interval = 1000 };

        public AppCore(Settings s)
        {
            Settings = s;
            Net.AdapterMode = s.Adapter;
            _timer.Tick += (o, e) => Tick();
        }

        public void Begin() { Net.Tick(); _timer.Start(); }
        public void End() { _timer.Stop(); KeepAwake.Set(false); }

        public bool DryRun => PowerActions.ForceDryRun;

        public void Changed()
        {
            Net.AdapterMode = Settings.Adapter;
            Settings.Save();
            SettingsChanged?.Invoke();
        }

        void Tick()
        {
            var now = DateTime.Now;
            Net.Tick();
            if (State == JobState.Watching && Trigger != null)
            {
                try { Trigger.Tick(now); }
                catch (Exception ex) { Trigger.Status = "Error: " + ex.Message; }
                if (Trigger.Fired) Fire();
            }
            else if (State == JobState.Countdown && Countdown != null && Countdown.Left <= 0)
                FinishCountdown(false);
            Updated?.Invoke();
        }

        /// <summary>Returns an error message, or null when the job could start.</summary>
        public string Validate()
        {
            var s = Settings;
            if ((s.When == TriggerKind.ProcessExit || s.When == TriggerKind.ProcessIdle) && ProcUtil.Clean(s.ProcName).Length == 0)
                return "Pick a program first.";
            if (s.When == TriggerKind.Folder && (s.FolderPath.Length == 0 || !Directory.Exists(s.FolderPath)))
                return "Pick a folder first.";
            if (s.When == TriggerKind.Steam && SteamLibrary.SteamPath() == null)
                return "Steam isn't installed on this PC.";
            if (!PowerActions.Available(s.Then))
                return $"{Fmt.ActionVerb(s.Then)} isn't available on this PC (check powercfg /a).";
            return null;
        }

        public bool StartWatching()
        {
            if (State != JobState.Idle) return false;
            LastError = Validate();
            if (LastError != null) { SettingsChanged?.Invoke(); return false; }
            var s = Settings;
            WatchStarted = DateTime.Now;
            RunningKind = s.When;
            RunningAction = s.Then;
            switch (s.When)
            {
                case TriggerKind.Download: Trigger = new DownloadTrigger(Net, s.NetThresholdKB, s.NetIdleSec, s.NetRequireActivity); break;
                case TriggerKind.Steam: Trigger = new SteamTrigger(s.SteamGraceSec); break;
                case TriggerKind.ProcessExit: Trigger = new ProcessExitTrigger(s.ProcName); break;
                case TriggerKind.ProcessIdle: Trigger = new ProcessIdleTrigger(s.ProcName, s.CpuThreshold, s.CpuIdleSec); break;
                case TriggerKind.Folder: Trigger = new FolderTrigger(s.FolderPath, s.FolderIdleSec); break;
                default: Trigger = new TimerTrigger(s.TimerMin, WatchStarted); break;
            }
            State = JobState.Watching;
            Trigger.Tick(WatchStarted);
            if (s.KeepAwake) KeepAwake.Set(true);
            History.Add($"Started watching: when {Describe()} → {Fmt.ActionVerb(s.Then).ToLowerInvariant()}" + (DryRun ? " [dry run]" : ""));
            Updated?.Invoke();
            return true;
        }

        public string Describe()
        {
            var s = Settings;
            switch (s.When)
            {
                case TriggerKind.Download: return $"download speed stays below {Fmt.Kb(s.NetThresholdKB)} for {Fmt.Dur(s.NetIdleSec)}";
                case TriggerKind.Steam: return "Steam finishes downloading";
                case TriggerKind.ProcessExit: return $"{ProcUtil.Clean(s.ProcName)}.exe closes";
                case TriggerKind.ProcessIdle: return $"{ProcUtil.Clean(s.ProcName)}.exe CPU stays below {s.CpuThreshold} % for {Fmt.Dur(s.CpuIdleSec)}";
                case TriggerKind.Folder: return $"folder {s.FolderPath} is unchanged for {Fmt.Dur(s.FolderIdleSec)}";
                default: return $"the {Fmt.Dur(s.TimerMin * 60)} timer runs out";
            }
        }

        public void StopWatching(string why = "Stopped by you")
        {
            if (State == JobState.Watching)
            {
                Trigger?.Stop();
                History.Add(why);
            }
            State = JobState.Idle;
            KeepAwake.Set(false);
            Updated?.Invoke();
        }

        void Fire()
        {
            var reason = Trigger.Reason;
            Trigger.Stop();
            if (RunningAction == PowerAction.Notify)
            {
                LastResult = PowerActions.Execute(PowerAction.Notify, reason, true, false);
                State = JobState.Idle;
                KeepAwake.Set(false);
                if (Settings.PlaySound) PlayDone();
                Notify?.Invoke("Done!", reason);
                return;
            }
            StartCountdown(new Countdown { Action = RunningAction, Reason = reason, Seconds = CountdownSeconds, Dry = DryRun });
        }

        void StartCountdown(Countdown c)
        {
            Countdown = c;
            State = JobState.Countdown;
            if (Settings.PlaySound) PlayDone();
            CountdownStarted?.Invoke(c);
        }

        /// <summary>"Test (dry run)": runs the countdown + action flow with the selected action, but only logs it.</summary>
        public void TestRun()
        {
            if (State == JobState.Countdown) return;
            if (State == JobState.Watching) StopWatching("Stopped for a test run");
            RunningAction = Settings.Then;
            var c = new Countdown { Action = Settings.Then, Reason = "Test run", Seconds = TestSeconds, Dry = true, Test = true };
            if (Settings.Then == PowerAction.Notify)
            {
                LastResult = History.Add("Test run → notified");
                if (Settings.PlaySound) PlayDone();
                Notify?.Invoke("Test notification", "This is what you'll see when the job is done.");
                return;
            }
            StartCountdown(c);
        }

        public void CancelCountdown()
        {
            if (State != JobState.Countdown) return;
            var c = Countdown;
            History.Add($"{c.Reason} → {Fmt.ActionVerb(c.Action).ToLowerInvariant()} cancelled with {Math.Ceiling(c.Left)} s left");
            Countdown = null;
            State = JobState.Idle;
            KeepAwake.Set(false);
            CountdownEnded?.Invoke();
            Updated?.Invoke();
        }

        /// <summary>Countdown reached zero (or "do it now" was clicked).</summary>
        public void FinishCountdown(bool now)
        {
            if (State != JobState.Countdown) return;
            var c = Countdown;
            Countdown = null;
            State = JobState.Idle;
            CountdownEnded?.Invoke();
            LastResult = PowerActions.Execute(c.Action, c.Reason + (now ? " (confirmed early)" : ""), c.Dry, Settings.ForceClose);
            KeepAwake.Set(false);
            if (c.Dry || DryRun)
                Notify?.Invoke("Dry run finished", $"Would have {Past(c.Action)} now. Nothing was done.");
            Updated?.Invoke();
        }

        static string Past(PowerAction a)
        {
            switch (a)
            {
                case PowerAction.Shutdown: return "shut down the PC";
                case PowerAction.Restart: return "restarted the PC";
                case PowerAction.Sleep: return "put the PC to sleep";
                case PowerAction.Hibernate: return "hibernated the PC";
                case PowerAction.SignOut: return "signed you out";
                case PowerAction.Lock: return "locked the PC";
                default: return "notified you";
            }
        }

        public static bool Mute;   // screenshot mode

        public static void PlayDone()
        {
            if (Mute) return;
            try
            {
                var wav = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Media", "Windows Notify System Generic.wav");
                if (File.Exists(wav)) using (var p = new SoundPlayer(wav)) p.Play();
                else SystemSounds.Asterisk.Play();
            }
            catch { }
        }

        public string TooltipText()
        {
            string head = "SleepWhenDone" + (DryRun ? " (dry run)" : "");
            switch (State)
            {
                case JobState.Watching: return $"{head}\n{Trigger?.Tray}\nThen: {Fmt.ActionVerb(RunningAction)}";
                case JobState.Countdown: return $"{head}\n{Fmt.ActionIng(Countdown.Action)} in {Math.Ceiling(Countdown.Left)} s";
                default:
                    var c = Net.Current;
                    return $"{head}\nIdle · ↓ {Fmt.Rate(c?.RxS ?? 0)}";
            }
        }
    }
}
