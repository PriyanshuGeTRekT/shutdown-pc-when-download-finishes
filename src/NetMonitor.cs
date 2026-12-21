using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace SleepWhenDone
{
    internal struct NetSample
    {
        public DateTime T;
        public double Rx, Tx;   // bytes per second, raw (last second)
        public double RxS, TxS; // 3-second moving average (what the graph and the big number show)
    }

    /// <summary>
    /// Measures total download/upload throughput of the internet adapter (or all adapters) once per second using
    /// the adapter byte counters Windows already keeps. No admin rights, no packet capture.
    /// </summary>
    internal sealed class NetMonitor
    {
        public readonly List<NetSample> Samples = new List<NetSample>();
        public string AdapterMode = "auto";
        public string AdapterLabel { get; private set; } = "…";
        public double SessionRxBytes { get; private set; }
        public double PeakRx { get; private set; }
        public DateTime StartedAt { get; } = DateTime.Now;

        List<NetworkInterface> _nics = new List<NetworkInterface>();
        DateTime _nicsAt = DateTime.MinValue;
        long _lastRx = -1, _lastTx = -1;
        DateTime _lastT;
        string _lastKey;
        bool _dirty = true;

        public NetMonitor()
        {
            try { NetworkChange.NetworkAddressChanged += (s, e) => _dirty = true; } catch { }
        }

        public NetSample? Current => Samples.Count == 0 ? (NetSample?)null : Samples[Samples.Count - 1];

        /// <summary>Average download rate over the last n seconds.</summary>
        public double AvgRx(int seconds)
        {
            if (Samples.Count == 0) return 0;
            var from = DateTime.Now.AddSeconds(-seconds - 0.5);
            double sum = 0; int n = 0;
            for (int i = Samples.Count - 1; i >= 0 && Samples[i].T >= from; i--) { sum += Samples[i].Rx; n++; }
            return n == 0 ? 0 : sum / n;
        }

        public static List<NetworkInterface> Candidates()
        {
            try
            {
                return NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.OperationalStatus == OperationalStatus.Up
                             && n.NetworkInterfaceType != NetworkInterfaceType.Loopback
                             && n.NetworkInterfaceType != NetworkInterfaceType.Tunnel)
                    .ToList();
            }
            catch { return new List<NetworkInterface>(); }
        }

        [DllImport("iphlpapi.dll")] static extern int GetBestInterface(uint destAddr, out uint bestIfIndex);

        static int BestIndex()
        {
            try { return GetBestInterface(BitConverter.ToUInt32(IPAddress.Parse("1.1.1.1").GetAddressBytes(), 0), out var idx) == 0 ? (int)idx : -1; }
            catch { return -1; }
        }

        static int IndexOf(NetworkInterface n)
        {
            try { return n.GetIPProperties().GetIPv4Properties()?.Index ?? -1; } catch { return -1; }
        }

        void RefreshNics()
        {
            var all = Candidates();
            List<NetworkInterface> pick;
            if (AdapterMode == "all")
            {
                pick = all;
                AdapterLabel = all.Count == 1 ? all[0].Name : $"All adapters ({all.Count})";
            }
            else if (AdapterMode != "auto" && all.Any(n => n.Id == AdapterMode))
            {
                pick = all.Where(n => n.Id == AdapterMode).ToList();
                AdapterLabel = pick[0].Name;
            }
            else
            {
                int best = BestIndex();
                pick = all.Where(n => IndexOf(n) == best).ToList();
                if (pick.Count == 0) pick = all.Where(n => n.GetIPProperties().GatewayAddresses.Count > 0).Take(1).ToList();
                if (pick.Count == 0) pick = all;
                AdapterLabel = pick.Count == 0 ? "no network" : pick[0].Name + (pick.Count > 1 ? $" +{pick.Count - 1}" : "");
            }
            _nics = pick;
            _nicsAt = DateTime.Now;
            _dirty = false;
            var key = string.Join(",", pick.Select(n => n.Id));
            if (key != _lastKey) { _lastKey = key; _lastRx = -1; }  // adapter changed: restart the counters
        }

        /// <summary>Call once per second.</summary>
        public void Tick()
        {
            var now = DateTime.Now;
            if (_dirty || (now - _nicsAt).TotalSeconds > 30) RefreshNics();
            long rx = 0, tx = 0;
            foreach (var n in _nics)
            {
                try { var st = n.GetIPStatistics(); rx += st.BytesReceived; tx += st.BytesSent; }
                catch { _dirty = true; }
            }
            if (_lastRx >= 0)
            {
                double dt = (now - _lastT).TotalSeconds;
                if (dt > 0.2)
                {
                    double r = Math.Max(0, (rx - _lastRx) / dt), t = Math.Max(0, (tx - _lastTx) / dt);
                    if (rx < _lastRx) r = 0;  // counter reset
                    var smp = new NetSample { T = now, Rx = r, Tx = t };
                    double sr = r, st = t; int n = 1;
                    for (int i = Samples.Count - 1; i >= 0 && n < 3 && (now - Samples[i].T).TotalSeconds < 3.5; i--, n++) { sr += Samples[i].Rx; st += Samples[i].Tx; }
                    smp.RxS = sr / n; smp.TxS = st / n;
                    Samples.Add(smp);
                    SessionRxBytes += r * dt;
                    if (smp.RxS > PeakRx) PeakRx = smp.RxS;
                    if (Samples.Count > 3700) Samples.RemoveRange(0, Samples.Count - 3600);
                }
            }
            _lastRx = rx; _lastTx = tx; _lastT = now;
        }
    }
}
