using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace SleepWhenDone
{
    internal enum TriggerKind { Download, Steam, ProcessExit, ProcessIdle, Folder, Timer }
    internal enum PowerAction { Shutdown, Restart, Sleep, Hibernate, SignOut, Lock, Notify }

    /// <summary>Plain INI settings in %APPDATA%\SleepWhenDone\settings.ini.</summary>
    internal sealed class Settings
    {
        public static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SleepWhenDone");
        public static string FilePath => Path.Combine(Dir, "settings.ini");

        public TriggerKind When = TriggerKind.Download;
        public PowerAction Then = PowerAction.Shutdown;

        // download / network idle
        public int NetThresholdKB = 100;
        public int NetIdleSec = 180;
        public bool NetRequireActivity = true;
        public string Adapter = "auto";          // "auto", "all" or a NetworkInterface.Id

        // Steam
        public int SteamGraceSec = 60;

        // program (exit / CPU idle)
        public string ProcName = "";             // without .exe
        public int CpuThreshold = 5;             // % of the whole CPU (Task Manager style)
        public int CpuIdleSec = 120;

        // folder stopped growing
        public string FolderPath = "";
        public int FolderIdleSec = 180;

        // plain timer
        public int TimerMin = 60;

        // general
        public bool ForceClose = false;
        public bool KeepAwake = true;
        public bool PlaySound = true;
        public int GraphMinutes = 5;

        public int WinX = int.MinValue, WinY = int.MinValue;

        /// <summary>When false (screenshot mode) nothing is written to disk.</summary>
        public bool Persist = true;

        public static Settings Load()
        {
            var s = new Settings();
            try
            {
                if (!File.Exists(FilePath)) return s;
                var kv = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var raw in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    var line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith(";") || line.StartsWith("#") || line.StartsWith("[")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    kv[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                }
                if (kv.TryGetValue("When", out var w) && Enum.TryParse(w, true, out TriggerKind tk)) s.When = tk;
                if (kv.TryGetValue("Then", out var t) && Enum.TryParse(t, true, out PowerAction pa)) s.Then = pa;
                s.NetThresholdKB = Clamp(Int(kv, "NetThresholdKB", s.NetThresholdKB), 10, 100000);
                s.NetIdleSec = Clamp(Int(kv, "NetIdleSec", s.NetIdleSec), 10, 7200);
                s.NetRequireActivity = Bool(kv, "NetRequireActivity", s.NetRequireActivity);
                s.Adapter = Str(kv, "Adapter", s.Adapter);
                s.SteamGraceSec = Clamp(Int(kv, "SteamGraceSec", s.SteamGraceSec), 10, 3600);
                s.ProcName = Str(kv, "ProcName", s.ProcName);
                s.CpuThreshold = Clamp(Int(kv, "CpuThreshold", s.CpuThreshold), 1, 90);
                s.CpuIdleSec = Clamp(Int(kv, "CpuIdleSec", s.CpuIdleSec), 10, 7200);
                s.FolderPath = Str(kv, "FolderPath", s.FolderPath);
                s.FolderIdleSec = Clamp(Int(kv, "FolderIdleSec", s.FolderIdleSec), 10, 7200);
                s.TimerMin = Clamp(Int(kv, "TimerMin", s.TimerMin), 1, 24 * 60);
                s.ForceClose = Bool(kv, "ForceClose", s.ForceClose);
                s.KeepAwake = Bool(kv, "KeepAwake", s.KeepAwake);
                s.PlaySound = Bool(kv, "PlaySound", s.PlaySound);
                s.GraphMinutes = Clamp(Int(kv, "GraphMinutes", s.GraphMinutes), 1, 30);
                s.WinX = Int(kv, "WinX", s.WinX); s.WinY = Int(kv, "WinY", s.WinY);
            }
            catch { }
            return s;
        }

        public void Save()
        {
            if (!Persist) return;
            try
            {
                Directory.CreateDirectory(Dir);
                var sb = new StringBuilder();
                sb.AppendLine("; SleepWhenDone settings - edited by the app, safe to delete");
                sb.AppendLine("[SleepWhenDone]");
                void W(string k, object v) => sb.AppendLine(k + "=" + Convert.ToString(v, CultureInfo.InvariantCulture));
                W("When", When); W("Then", Then);
                W("NetThresholdKB", NetThresholdKB); W("NetIdleSec", NetIdleSec); W("NetRequireActivity", NetRequireActivity); W("Adapter", Adapter);
                W("SteamGraceSec", SteamGraceSec);
                W("ProcName", ProcName); W("CpuThreshold", CpuThreshold); W("CpuIdleSec", CpuIdleSec);
                W("FolderPath", FolderPath); W("FolderIdleSec", FolderIdleSec);
                W("TimerMin", TimerMin);
                W("ForceClose", ForceClose); W("KeepAwake", KeepAwake); W("PlaySound", PlaySound); W("GraphMinutes", GraphMinutes);
                W("WinX", WinX); W("WinY", WinY);
                var tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, sb.ToString(), Encoding.UTF8);
                if (File.Exists(FilePath)) File.Delete(FilePath);
                File.Move(tmp, FilePath);
            }
            catch { }
        }

        static string Str(Dictionary<string, string> d, string k, string def) => d.TryGetValue(k, out var v) ? v : def;
        static int Int(Dictionary<string, string> d, string k, int def) => d.TryGetValue(k, out var v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) ? i : def;
        static bool Bool(Dictionary<string, string> d, string k, bool def) => d.TryGetValue(k, out var v) && bool.TryParse(v, out var b) ? b : def;
        static int Clamp(int v, int lo, int hi) => v < lo ? lo : v > hi ? hi : v;

        // ---- Start with Windows (HKCU Run) ----
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName = "SleepWhenDone";

        public static bool StartWithWindows
        {
            get
            {
                try { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k?.GetValue(RunName) != null; }
                catch { return false; }
            }
            set
            {
                try
                {
                    using (var k = Registry.CurrentUser.OpenSubKey(RunKey, true))
                    {
                        if (k == null) return;
                        if (value) k.SetValue(RunName, "\"" + System.Windows.Forms.Application.ExecutablePath + "\" --tray");
                        else if (k.GetValue(RunName) != null) k.DeleteValue(RunName, false);
                    }
                }
                catch { }
            }
        }
    }

    internal static class Fmt
    {
        static readonly CultureInfo C = CultureInfo.InvariantCulture;

        public static string Rate(double bytesPerSec)
        {
            if (bytesPerSec < 1024) return "0 KB/s";
            double kb = bytesPerSec / 1024;
            if (kb < 1000) return kb.ToString(kb < 10 ? "0.0" : "0", C) + " KB/s";
            double mb = kb / 1024;
            return mb.ToString(mb < 100 ? "0.0" : "0", C) + " MB/s";
        }

        /// <summary>Splits a rate into number + unit for big displays.</summary>
        public static (string num, string unit) RateParts(double bytesPerSec)
        {
            var s = Rate(bytesPerSec);
            int sp = s.LastIndexOf(' ');
            return (s.Substring(0, sp), s.Substring(sp + 1));
        }

        public static string Bytes(double b)
        {
            if (b < 1024 * 1024) return (b / 1024).ToString("0", C) + " KB";
            if (b < 1024.0 * 1024 * 1024) return (b / 1024 / 1024).ToString(b < 100.0 * 1024 * 1024 ? "0.0" : "0", C) + " MB";
            return (b / 1024 / 1024 / 1024).ToString("0.00", C) + " GB";
        }

        public static string Kb(int kb) => kb >= 1024 ? (kb / 1024.0).ToString("0.#", C) + " MB/s" : kb + " KB/s";

        /// <summary>"0:42", "3:00", "1:05:00".</summary>
        public static string Clock(double seconds)
        {
            var t = TimeSpan.FromSeconds(Math.Max(0, Math.Round(seconds)));
            return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
        }

        /// <summary>"30 s", "3 min", "1 h 30 min".</summary>
        public static string Dur(int seconds)
        {
            if (seconds < 60) return seconds + " s";
            if (seconds < 3600) return (seconds % 60 == 0 ? (seconds / 60).ToString() : (seconds / 60.0).ToString("0.#", C)) + " min";
            int h = seconds / 3600, m = seconds % 3600 / 60;
            return m == 0 ? h + " h" : $"{h} h {m} min";
        }

        public static string Pct(double p) => p.ToString(p < 10 ? "0.0" : "0", C) + " %";

        public static string ActionVerb(PowerAction a)
        {
            switch (a)
            {
                case PowerAction.Shutdown: return "Shut down";
                case PowerAction.Restart: return "Restart";
                case PowerAction.Sleep: return "Sleep";
                case PowerAction.Hibernate: return "Hibernate";
                case PowerAction.SignOut: return "Sign out";
                case PowerAction.Lock: return "Lock";
                default: return "Just notify me";
            }
        }

        public static string ActionIng(PowerAction a)
        {
            switch (a)
            {
                case PowerAction.Shutdown: return "Shutting down";
                case PowerAction.Restart: return "Restarting";
                case PowerAction.Sleep: return "Going to sleep";
                case PowerAction.Hibernate: return "Hibernating";
                case PowerAction.SignOut: return "Signing out";
                case PowerAction.Lock: return "Locking";
                default: return "Notifying";
            }
        }

        public static string TriggerTitle(TriggerKind k)
        {
            switch (k)
            {
                case TriggerKind.Download: return "Download finishes";
                case TriggerKind.Steam: return "Steam finishes";
                case TriggerKind.ProcessExit: return "Program closes";
                case TriggerKind.ProcessIdle: return "Program goes idle";
                case TriggerKind.Folder: return "Folder stops growing";
                default: return "Timer";
            }
        }
    }
}
