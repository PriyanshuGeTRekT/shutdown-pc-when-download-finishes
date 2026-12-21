using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace SleepWhenDone
{
    /// <summary>A "when X is done" condition, evaluated once per second.</summary>
    internal abstract class Trigger
    {
        public bool Armed;           // the job has been seen running (so "done" means something)
        public bool Fired;
        public double Progress = -1; // 0..1 towards firing, or -1 when not counting yet
        public string Status = "";   // one line, shown big
        public string Detail = "";   // one line, shown small
        public string Tray = "";     // short tray tooltip line
        public abstract string Reason { get; }
        public abstract void Tick(DateTime now);
        public virtual void Stop() { }

        /// <summary>Counts how long a value has stayed below/above a threshold, using wall-clock time.</summary>
        protected sealed class Quiet
        {
            DateTime? _quietSince, _busySince;
            public double QuietSec(DateTime now) => _quietSince == null ? 0 : (now - _quietSince.Value).TotalSeconds;
            public double BusySec(DateTime now) => _busySince == null ? 0 : (now - _busySince.Value).TotalSeconds;
            public void Feed(bool busy, DateTime now)
            {
                if (busy) { _quietSince = null; if (_busySince == null) _busySince = now; }
                else { _busySince = null; if (_quietSince == null) _quietSince = now; }
            }
            public void Reset() { _quietSince = null; _busySince = null; }
        }
    }

    // ------------------------------------------------------------------ download / network idle
    internal sealed class DownloadTrigger : Trigger
    {
        readonly NetMonitor _net;
        readonly double _threshold;   // bytes/s
        readonly int _idleSec;
        readonly Quiet _q = new Quiet();
        const int ArmSec = 8;

        public DownloadTrigger(NetMonitor net, int thresholdKB, int idleSec, bool requireActivity)
        {
            _net = net; _threshold = thresholdKB * 1024.0; _idleSec = idleSec;
            Armed = !requireActivity;
        }

        public override string Reason => $"Download finished (below {Fmt.Kb((int)(_threshold / 1024))} for {Fmt.Dur(_idleSec)})";

        public override void Tick(DateTime now)
        {
            double avg = _net.AvgRx(5);
            bool busy = avg >= _threshold;
            _q.Feed(busy, now);
            string th = Fmt.Kb((int)(_threshold / 1024));
            if (!Armed)
            {
                if (busy && _q.BusySec(now) >= ArmSec) Armed = true;
                else
                {
                    Progress = -1;
                    Status = "Waiting for a download to start";
                    Detail = busy ? $"Traffic detected ({Fmt.Rate(avg)}), confirming it's a download…" : $"Starts counting once download speed stays above {th}";
                    Tray = "Waiting for a download to start";
                    return;
                }
            }
            if (busy)
            {
                Progress = 0;
                Status = $"Downloading at {Fmt.Rate(avg)}";
                Detail = $"Fires after {Fmt.Dur(_idleSec)} below {th}";
                Tray = $"Downloading {Fmt.Rate(avg)}";
            }
            else
            {
                double q = _q.QuietSec(now);
                Progress = Math.Min(1, q / _idleSec);
                Status = $"Download looks finished · quiet for {Fmt.Clock(q)} of {Fmt.Clock(_idleSec)}";
                Detail = $"Speed {Fmt.Rate(avg)} is below {th}. Any new traffic resets the countdown.";
                Tray = $"Quiet {Fmt.Clock(q)} / {Fmt.Clock(_idleSec)}";
                if (q >= _idleSec) Fired = true;
            }
        }
    }

    // ------------------------------------------------------------------ Steam
    internal sealed class SteamApp
    {
        public string Id, Name;
        public long Flags, ToDownload, Downloaded, ToStage, Staged;

        const long UpdateRunning = 256, UpdatePaused = 512, UpdateStarted = 1024, Preallocating = 524288,
                   Downloading = 1048576, Staging = 2097152, Committing = 4194304, Validating = 131072;

        public bool Active => (Flags & (UpdateRunning | UpdateStarted | Preallocating | Downloading | Staging | Committing | Validating)) != 0
                              && (Flags & UpdatePaused) == 0;
        public bool Paused => (Flags & UpdatePaused) != 0;
        public long Left => Math.Max(0, ToDownload - Downloaded);
    }

    internal static class SteamLibrary
    {
        public static string SteamPath()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
                {
                    var p = k?.GetValue("SteamPath") as string;
                    if (!string.IsNullOrEmpty(p) && Directory.Exists(p)) return Path.GetFullPath(p.Replace('/', '\\'));
                }
            }
            catch { }
            var def = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam");
            return Directory.Exists(def) ? def : null;
        }

        static readonly Regex Kv = new Regex("^\\s*\"([^\"]+)\"\\s+\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.Compiled);

        public static List<string> Libraries(string steam)
        {
            var list = new List<string> { Path.Combine(steam, "steamapps") };
            try
            {
                var vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
                if (File.Exists(vdf))
                    foreach (var line in File.ReadAllLines(vdf))
                    {
                        var m = Kv.Match(line);
                        if (m.Success && m.Groups[1].Value.Equals("path", StringComparison.OrdinalIgnoreCase))
                        {
                            var p = Path.Combine(m.Groups[2].Value.Replace("\\\\", "\\"), "steamapps");
                            if (Directory.Exists(p) && !list.Any(x => x.Equals(p, StringComparison.OrdinalIgnoreCase))) list.Add(p);
                        }
                    }
            }
            catch { }
            return list;
        }

        public static List<SteamApp> Apps(string steam)
        {
            var apps = new List<SteamApp>();
            foreach (var lib in Libraries(steam))
            {
                string[] files;
                try { files = Directory.GetFiles(lib, "appmanifest_*.acf"); } catch { continue; }
                foreach (var f in files)
                {
                    try
                    {
                        var a = new SteamApp();
                        int depth = 0;
                        foreach (var line in File.ReadLines(f))
                        {
                            var t = line.Trim();
                            if (t == "{") { depth++; continue; }
                            if (t == "}") { depth--; continue; }
                            if (depth != 1) continue;
                            var m = Kv.Match(line);
                            if (!m.Success) continue;
                            string k = m.Groups[1].Value, v = m.Groups[2].Value;
                            long.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out long n);
                            switch (k.ToLowerInvariant())
                            {
                                case "appid": a.Id = v; break;
                                case "name": a.Name = v; break;
                                case "stateflags": a.Flags = n; break;
                                case "bytestodownload": a.ToDownload = n; break;
                                case "bytesdownloaded": a.Downloaded = n; break;
                                case "bytestostage": a.ToStage = n; break;
                                case "bytesstaged": a.Staged = n; break;
                            }
                        }
                        if (a.Id != null) apps.Add(a);
                    }
                    catch { }
                }
            }
            return apps;
        }
    }

    internal sealed class SteamTrigger : Trigger
    {
        readonly int _graceSec;
        readonly string _steam;
        DateTime _nextScan = DateTime.MinValue;
        DateTime? _idleSince;
        List<SteamApp> _active = new List<SteamApp>();
        int _paused, _total;
        readonly HashSet<string> _seen = new HashSet<string>();

        public SteamTrigger(int graceSec) { _graceSec = graceSec; _steam = SteamLibrary.SteamPath(); }

        public override string Reason => _seen.Count == 1 ? $"Steam finished downloading {_seen.First()}" : $"Steam finished {_seen.Count} downloads";

        public override void Tick(DateTime now)
        {
            if (_steam == null)
            {
                Status = "Steam isn't installed"; Detail = "No Steam folder found in the registry or Program Files (x86)."; Tray = "Steam not found";
                return;
            }
            if (now >= _nextScan)
            {
                var apps = SteamLibrary.Apps(_steam);
                _total = apps.Count;
                _active = apps.Where(a => a.Active).ToList();
                _paused = apps.Count(a => a.Paused);
                foreach (var a in _active) _seen.Add(a.Name ?? a.Id);
                _nextScan = now.AddSeconds(3);
            }
            if (_active.Count > 0)
            {
                Armed = true; _idleSince = null; Progress = 0;
                long left = _active.Sum(a => a.Left);
                string names = _active.Count == 1 ? _active[0].Name : $"{_active.Count} games";
                Status = $"Steam is downloading {names}";
                Detail = (left > 0 ? $"{Fmt.Bytes(left)} left · " : "") + $"fires {Fmt.Dur(_graceSec)} after Steam's queue is empty";
                Tray = $"Steam: {names}" + (left > 0 ? $", {Fmt.Bytes(left)} left" : "");
                return;
            }
            if (!Armed)
            {
                Progress = -1;
                Status = "Waiting for a Steam download to start";
                Detail = $"Watching {_total} installed games in your Steam libraries" + (_paused > 0 ? $" · {_paused} paused" : "");
                Tray = "Waiting for a Steam download";
                return;
            }
            if (_idleSince == null) _idleSince = now;
            double q = (now - _idleSince.Value).TotalSeconds;
            Progress = Math.Min(1, q / _graceSec);
            Status = $"Steam downloads finished · confirming {Fmt.Clock(q)} of {Fmt.Clock(_graceSec)}";
            Detail = "Waits a little in case Steam starts the next game in the queue.";
            Tray = "Steam finished, confirming…";
            if (q >= _graceSec) Fired = true;
        }
    }

    // ------------------------------------------------------------------ program closes
    internal sealed class ProcessExitTrigger : Trigger
    {
        readonly string _name;
        DateTime? _goneSince;
        const int GoneSec = 3;  // ignore a restart of the same program (updaters, launchers)

        public ProcessExitTrigger(string name) { _name = ProcUtil.Clean(name); }

        public override string Reason => $"{_name}.exe closed";

        public override void Tick(DateTime now)
        {
            if (_name.Length == 0) { Status = "Pick a program first"; Detail = ""; Tray = "No program picked"; return; }
            int n = ProcUtil.Count(_name);
            if (n > 0)
            {
                Armed = true; _goneSince = null; Progress = 0;
                Status = $"Waiting for {_name}.exe to close";
                Detail = n == 1 ? "1 process running" : $"{n} processes running · fires when the last one exits";
                Tray = $"Waiting for {_name}.exe to close";
                return;
            }
            if (!Armed)
            {
                Progress = -1;
                Status = $"{_name}.exe isn't running yet";
                Detail = "Starts watching as soon as it starts.";
                Tray = $"Waiting for {_name}.exe to start";
                return;
            }
            if (_goneSince == null) _goneSince = now;
            double q = (now - _goneSince.Value).TotalSeconds;
            Progress = Math.Min(1, q / GoneSec);
            Status = $"{_name}.exe closed";
            Detail = "Making sure it doesn't restart…";
            Tray = Status;
            if (q >= GoneSec) Fired = true;
        }
    }

    // ------------------------------------------------------------------ program goes idle (CPU)
    internal sealed class ProcessIdleTrigger : Trigger
    {
        readonly string _name;
        readonly double _threshold;
        readonly int _idleSec;
        readonly Quiet _q = new Quiet();
        readonly Dictionary<int, TimeSpan> _last = new Dictionary<int, TimeSpan>();
        DateTime _lastT;
        readonly Queue<double> _hist = new Queue<double>();
        public double Cpu { get; private set; } = -1;
        bool _exited;
        const int ArmSec = 5;

        public ProcessIdleTrigger(string name, int thresholdPct, int idleSec)
        { _name = ProcUtil.Clean(name); _threshold = thresholdPct; _idleSec = idleSec; }

        public override string Reason => _exited ? $"{_name}.exe finished and closed" : $"{_name}.exe went idle (CPU below {_threshold:0} % for {Fmt.Dur(_idleSec)})";

        public override void Tick(DateTime now)
        {
            if (_name.Length == 0) { Status = "Pick a program first"; Detail = ""; Tray = "No program picked"; return; }
            var procs = ProcUtil.Get(_name);
            double dt = _lastT == default ? 0 : (now - _lastT).TotalSeconds;
            TimeSpan used = TimeSpan.Zero;
            int readable = 0;
            var alive = new HashSet<int>();
            foreach (var p in procs)
            {
                try
                {
                    var cpu = p.TotalProcessorTime;
                    alive.Add(p.Id);
                    if (_last.TryGetValue(p.Id, out var prev)) used += cpu - prev;
                    _last[p.Id] = cpu;
                    readable++;
                }
                catch { }
                finally { p.Dispose(); }
            }
            foreach (var id in _last.Keys.Where(k => !alive.Contains(k)).ToList()) _last.Remove(id);
            _lastT = now;

            if (procs.Length == 0)
            {
                Cpu = -1;
                if (Armed) { _exited = true; Fired = true; Status = $"{_name}.exe closed"; Progress = 1; return; }
                Progress = -1;
                Status = $"{_name}.exe isn't running yet"; Detail = "Starts watching as soon as it starts."; Tray = $"Waiting for {_name}.exe";
                return;
            }
            if (readable == 0)
            {
                Status = $"Can't read {_name}.exe's CPU usage"; Detail = "It runs as administrator. Run SleepWhenDone as administrator too, or use \"Program closes\".";
                Tray = Status; Progress = -1;
                return;
            }
            if (dt <= 0) { Status = $"Measuring {_name}.exe…"; return; }
            double pct = used.TotalSeconds / dt / Environment.ProcessorCount * 100;
            _hist.Enqueue(pct); while (_hist.Count > 5) _hist.Dequeue();
            Cpu = _hist.Average();
            bool busy = Cpu >= _threshold;
            _q.Feed(busy, now);
            if (!Armed)
            {
                if (busy && _q.BusySec(now) >= ArmSec) Armed = true;
                else
                {
                    Progress = -1;
                    Status = $"Waiting for {_name}.exe to get busy";
                    Detail = $"CPU {Fmt.Pct(Cpu)} · starts counting once it works above {_threshold:0} %";
                    Tray = Status;
                    return;
                }
            }
            if (busy)
            {
                Progress = 0;
                Status = $"{_name}.exe is working · CPU {Fmt.Pct(Cpu)}";
                Detail = $"Fires after {Fmt.Dur(_idleSec)} below {_threshold:0} % CPU, or when it closes";
                Tray = $"{_name}.exe CPU {Fmt.Pct(Cpu)}";
            }
            else
            {
                double q = _q.QuietSec(now);
                Progress = Math.Min(1, q / _idleSec);
                Status = $"{_name}.exe looks done · idle for {Fmt.Clock(q)} of {Fmt.Clock(_idleSec)}";
                Detail = $"CPU {Fmt.Pct(Cpu)} is below {_threshold:0} %";
                Tray = $"{_name}.exe idle {Fmt.Clock(q)} / {Fmt.Clock(_idleSec)}";
                if (q >= _idleSec) Fired = true;
            }
        }
    }

    internal static class ProcUtil
    {
        public static string Clean(string name)
        {
            name = (name ?? "").Trim();
            if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - 4);
            return name;
        }
        public static Process[] Get(string name)
        {
            try { return Process.GetProcessesByName(name); } catch { return new Process[0]; }
        }
        public static int Count(string name)
        {
            var ps = Get(name);
            foreach (var p in ps) p.Dispose();
            return ps.Length;
        }
    }

    // ------------------------------------------------------------------ folder stops growing
    internal sealed class FolderTrigger : Trigger
    {
        readonly string _path;
        readonly int _idleSec;
        Task<(long size, int files, DateTime newest)> _scan;
        DateTime _nextScan = DateTime.MinValue, _lastChange;
        (long size, int files, DateTime newest)? _sig;
        long _firstSize = -1;
        double _ratePerMin;
        DateTime _rateT; long _rateSize = -1;
        TimeSpan _scanTime = TimeSpan.FromSeconds(1);

        public FolderTrigger(string path, int idleSec) { _path = path ?? ""; _idleSec = idleSec; }
        public long Size => _sig?.size ?? -1;

        public override string Reason => $"Folder \"{ShortName}\" stopped growing ({Fmt.Dur(_idleSec)} unchanged)";
        string ShortName => _path.Length == 0 ? "" : Path.GetFileName(_path.TrimEnd('\\')) is string n && n.Length > 0 ? n : _path;

        static (long, int, DateTime) Measure(string root)
        {
            long size = 0; int files = 0; var newest = DateTime.MinValue;
            var stack = new Stack<string>(); stack.Push(root);
            while (stack.Count > 0)
            {
                var dir = stack.Pop();
                try
                {
                    var di = new DirectoryInfo(dir);
                    foreach (var fi in di.EnumerateFiles())
                    {
                        try { size += fi.Length; files++; var w = fi.LastWriteTimeUtc; if (w > newest) newest = w; } catch { }
                    }
                    foreach (var sub in di.EnumerateDirectories())
                        if ((sub.Attributes & FileAttributes.ReparsePoint) == 0) stack.Push(sub.FullName);
                }
                catch { }
            }
            return (size, files, newest);
        }

        public override void Tick(DateTime now)
        {
            if (_path.Length == 0 || !Directory.Exists(_path))
            {
                Status = _path.Length == 0 ? "Pick a folder first" : "Folder not found"; Detail = _path; Tray = Status; Progress = -1;
                return;
            }
            if (_scan != null && _scan.IsCompleted)
            {
                var r = _scan.Result; _scan = null;
                _scanTime = now - _scanStarted;
                if (_sig == null) { _sig = r; _firstSize = r.size; _lastChange = now; _rateT = now; _rateSize = r.size; }
                else if (r.size != _sig.Value.size || r.files != _sig.Value.files || r.newest != _sig.Value.newest)
                {
                    Armed = true; _lastChange = now; _sig = r;
                }
                if ((now - _rateT).TotalSeconds >= 20) { _ratePerMin = (r.size - _rateSize) / (now - _rateT).TotalMinutes; _rateT = now; _rateSize = r.size; }
            }
            if (_scan == null && now >= _nextScan)
            {
                _scanStarted = now;
                var p = _path;
                _scan = Task.Run(() => Measure(p));
                _nextScan = now + TimeSpan.FromSeconds(Math.Max(5, _scanTime.TotalSeconds * 3));
            }
            if (_sig == null) { Status = "Measuring folder…"; Detail = _path; Tray = Status; return; }
            string sz = Fmt.Bytes(_sig.Value.size);
            if (!Armed)
            {
                Progress = -1;
                Status = $"Waiting for \"{ShortName}\" to start growing";
                Detail = $"{sz} in {_sig.Value.files:N0} files · checked every {Math.Max(5, (int)(_scanTime.TotalSeconds * 3))} s";
                Tray = Status;
                return;
            }
            double q = (now - _lastChange).TotalSeconds;
            Progress = Math.Min(1, q / _idleSec);
            string growth = _firstSize >= 0 ? $"+{Fmt.Bytes(Math.Max(0, _sig.Value.size - _firstSize))} since start" : "";
            if (q < 10)
            {
                Status = $"\"{ShortName}\" is growing · {sz}";
                Detail = growth + (_ratePerMin > 0 ? $" · {Fmt.Bytes(_ratePerMin)}/min" : "") + $" · fires after {Fmt.Dur(_idleSec)} unchanged";
            }
            else
            {
                Status = $"\"{ShortName}\" stopped changing · {Fmt.Clock(q)} of {Fmt.Clock(_idleSec)}";
                Detail = $"{sz} · {growth}";
            }
            Tray = $"Folder {sz}, unchanged {Fmt.Clock(q)}";
            if (q >= _idleSec) Fired = true;
        }
        DateTime _scanStarted;
    }

    // ------------------------------------------------------------------ plain timer
    internal sealed class TimerTrigger : Trigger
    {
        readonly DateTime _at;
        readonly int _min;
        public TimerTrigger(int minutes, DateTime start) { _min = minutes; _at = start.AddMinutes(minutes); Armed = true; }
        public override string Reason => $"Timer ({Fmt.Dur(_min * 60)}) ran out";
        public override void Tick(DateTime now)
        {
            double left = (_at - now).TotalSeconds;
            Progress = Math.Max(0, Math.Min(1, 1 - left / (_min * 60.0)));
            Status = $"Timer · {Fmt.Clock(left)} left";
            Detail = $"Fires at {_at:HH:mm}";
            Tray = $"Timer: {Fmt.Clock(left)} left";
            if (left <= 0) Fired = true;
        }
    }
}
