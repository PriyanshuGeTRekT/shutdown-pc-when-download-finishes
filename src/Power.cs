using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace SleepWhenDone
{
    /// <summary>
    /// The only place that can shut down / restart / sleep / hibernate / sign out / lock the PC.
    /// When <see cref="ForceDryRun"/> is set (--dry-run, screenshot mode) nothing is ever executed: the action is only logged.
    /// </summary>
    internal static class PowerActions
    {
        /// <summary>Set once at startup from --dry-run. Overrides every other flag.</summary>
        public static bool ForceDryRun;

        [DllImport("user32.dll")] static extern bool LockWorkStation();
        [DllImport("powrprof.dll")] static extern bool GetPwrCapabilities(out SYSTEM_POWER_CAPABILITIES caps);

        [StructLayout(LayoutKind.Sequential)]
        struct SYSTEM_POWER_CAPABILITIES
        {
            [MarshalAs(UnmanagedType.U1)] public bool PowerButtonPresent, SleepButtonPresent, LidPresent, SystemS1, SystemS2, SystemS3, SystemS4, SystemS5,
                HiberFilePresent, FullWake, VideoDimPresent, ApmPresent, UpsPresent, ThermalControl, ProcessorThrottle;
            public byte ProcessorMinThrottle, ProcessorMaxThrottle;
            [MarshalAs(UnmanagedType.U1)] public bool FastSystemS4;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 3)] public byte[] spare2;
            [MarshalAs(UnmanagedType.U1)] public bool DiskSpinDown;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)] public byte[] spare3;
            [MarshalAs(UnmanagedType.U1)] public bool SystemBatteriesPresent, BatteriesAreShortTerm;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 3)] public BATTERY_REPORTING_SCALE[] BatteryScale;
            public int AcOnLineWake, SoftLidWake, RtcWake, MinDeviceWakeState, DefaultLowLatencyWake;
        }
        [StructLayout(LayoutKind.Sequential)] struct BATTERY_REPORTING_SCALE { public uint Granularity, Capacity; }

        static bool? _sleepOk, _hibOk;
        static void ReadCaps()
        {
            if (_sleepOk != null) return;
            try
            {
                if (GetPwrCapabilities(out var c)) { _sleepOk = c.SystemS1 || c.SystemS2 || c.SystemS3 || IsModernStandby(); _hibOk = c.SystemS4 && c.HiberFilePresent; return; }
            }
            catch { }
            _sleepOk = true; _hibOk = true;
        }
        static bool IsModernStandby()
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Power"))
                    return Convert.ToInt32(k?.GetValue("CsEnabled") ?? 0) == 1;
            }
            catch { return false; }
        }

        public static bool SleepAvailable { get { ReadCaps(); return _sleepOk == true; } }
        public static bool HibernateAvailable { get { ReadCaps(); return _hibOk == true; } }

        public static bool Available(PowerAction a) =>
            a == PowerAction.Sleep ? SleepAvailable : a == PowerAction.Hibernate ? HibernateAvailable : true;

        public static bool IsPowerAction(PowerAction a) => a != PowerAction.Notify;

        /// <summary>Runs the action (or only logs it in dry-run). Returns the history line that was written.</summary>
        public static string Execute(PowerAction a, string reason, bool dryRun, bool forceClose)
        {
            bool dry = ForceDryRun || dryRun;
            string verb = Fmt.ActionVerb(a);
            if (a == PowerAction.Notify)
                return History.Add($"{reason} → notified");
            if (dry)
                return History.Add($"{reason} → DRY RUN: would {verb.ToLowerInvariant()} now (nothing was done)");

            History.Add($"{reason} → {verb}");
            KeepAwake.Set(false);
            try
            {
                string f = forceClose ? " /f" : "";
                switch (a)
                {
                    case PowerAction.Shutdown: Run("shutdown.exe", "/s /t 0" + f); break;
                    case PowerAction.Restart: Run("shutdown.exe", "/r /t 0" + f); break;
                    case PowerAction.SignOut: Run("shutdown.exe", "/l" + f); break;
                    case PowerAction.Sleep: Application.SetSuspendState(PowerState.Suspend, false, false); break;
                    case PowerAction.Hibernate: Application.SetSuspendState(PowerState.Hibernate, false, false); break;
                    case PowerAction.Lock: LockWorkStation(); break;
                }
            }
            catch (Exception ex) { History.Add($"{verb} failed: {ex.Message}"); }
            return null;
        }

        static void Run(string exe, string args)
        {
            var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, exe), args) { UseShellExecute = false, CreateNoWindow = true };
            Process.Start(psi)?.Dispose();
        }
    }

    /// <summary>Keeps Windows from going to sleep on its own idle timer while a job is being watched.</summary>
    internal static class KeepAwake
    {
        [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);
        const uint ES_CONTINUOUS = 0x80000000, ES_SYSTEM_REQUIRED = 0x1;
        static bool _on;
        public static void Set(bool on)
        {
            if (on == _on) return;
            _on = on;
            try { SetThreadExecutionState(on ? ES_CONTINUOUS | ES_SYSTEM_REQUIRED : ES_CONTINUOUS); } catch { }
        }
    }

    /// <summary>Append-only history in %APPDATA%\SleepWhenDone\history.log (kept in memory in screenshot mode).</summary>
    internal static class History
    {
        public static bool Persist = true;
        public static readonly List<string> Recent = new List<string>();
        public static string FilePath => Path.Combine(Settings.Dir, "history.log");

        public static string Add(string text)
        {
            string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + text;
            lock (Recent)
            {
                Recent.Add(line);
                if (Recent.Count > 50) Recent.RemoveAt(0);
            }
            if (Persist)
            {
                try
                {
                    Directory.CreateDirectory(Settings.Dir);
                    File.AppendAllText(FilePath, line + Environment.NewLine, Encoding.UTF8);
                }
                catch { }
            }
            Changed?.Invoke();
            return line;
        }

        public static event Action Changed;

        public static void LoadTail(int n)
        {
            if (!Persist) return;
            try
            {
                if (!File.Exists(FilePath)) return;
                var lines = File.ReadAllLines(FilePath, Encoding.UTF8);
                lock (Recent)
                {
                    Recent.Clear();
                    for (int i = Math.Max(0, lines.Length - n); i < lines.Length; i++) if (lines[i].Trim().Length > 0) Recent.Add(lines[i]);
                }
            }
            catch { }
        }
    }
}
