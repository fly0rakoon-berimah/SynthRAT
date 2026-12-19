// SynthRAT/windows/shared/SystemState.cs
using System;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace SynthRAT
{
    /// <summary>
    /// Keeps a live snapshot of performance counters. A background thread
    /// samples every 2 seconds — CPU %, RAM %, disk I/O, network I/O, and
    /// per-core CPU %. The INFO command reads from this snapshot instead of
    /// blocking on slow counter samples.
    /// </summary>
    public sealed class SystemState
    {
        private static readonly Lazy<SystemState> _instance = new(() => new SystemState());
        public static SystemState Instance => _instance.Value;

        // ── Latest values ─────────────────────────────────────────────────
        public double CpuPercent { get; private set; }
        public double[] PerCorePercent { get; private set; } = Array.Empty<double>();
        public double RamUsedPercent { get; private set; }
        public long RamTotalBytes { get; private set; }
        public long RamUsedBytes { get; private set; }
        public long RamAvailableBytes { get; private set; }
        public long DiskReadBps { get; private set; }
        public long DiskWriteBps { get; private set; }
        public long NetSentBps { get; private set; }
        public long NetRecvBps { get; private set; }
        public double CpuFrequencyMhz { get; private set; }
        public long NetworkLatencyMs { get; private set; }

        private PerformanceCounter? _cpuTotal;
        private PerformanceCounter[] _cpuCores = Array.Empty<PerformanceCounter>();
        private PerformanceCounter? _diskRead;
        private PerformanceCounter? _diskWrite;
        private PerformanceCounter? _netSent;
        private PerformanceCounter? _netRecv;
        private PerformanceCounter? _cpuFreq;

        private CancellationTokenSource? _cts;
        private Task? _task;

        private SystemState()
        {
            InitializeCounters();
        }

        private void InitializeCounters()
        {
            try
            {
                _cpuTotal = new PerformanceCounter("Processor", "% Processor Time", "_Total", true);
                int coreCount = Environment.ProcessorCount;
                _cpuCores = new PerformanceCounter[coreCount];
                for (int i = 0; i < coreCount; i++)
                {
                    try
                    {
                        _cpuCores[i] = new PerformanceCounter("Processor", "% Processor Time", i.ToString(), true);
                    }
                    catch { }
                }
            }
            catch { }

            try
            {
                _diskRead = new PerformanceCounter("PhysicalDisk", "Disk Read Bytes/sec", "_Total", true);
                _diskWrite = new PerformanceCounter("PhysicalDisk", "Disk Write Bytes/sec", "_Total", true);
            }
            catch { }

            try
            {
                _netSent = new PerformanceCounter("Network Interface", "Bytes Sent/sec", GetFirstNetworkAdapterName(), true);
                _netRecv = new PerformanceCounter("Network Interface", "Bytes Received/sec", GetFirstNetworkAdapterName(), true);
            }
            catch { }

            try
            {
                _cpuFreq = new PerformanceCounter("Processor Information", "% Processor Performance", "_Total", true);
            }
            catch { }
        }

        private static string GetFirstNetworkAdapterName()
        {
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus == OperationalStatus.Up &&
                        ni.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                    {
                        return ni.Description;
                    }
                }
            }
            catch { }
            return "";
        }

        public void Start()
        {
            if (_cts != null) return;
            _cts = new CancellationTokenSource();
            _task = Task.Run(() => SampleLoop(_cts.Token));
        }

        public void Stop()
        {
            _cts?.Cancel();
            _task?.Wait(2000);
            _cts = null;
        }

        private async Task SampleLoop(CancellationToken ct)
        {
            // Prime the counters — first sample is always 0
            try
            {
                _cpuTotal?.NextValue();
                foreach (var c in _cpuCores) c?.NextValue();
                _diskRead?.NextValue();
                _diskWrite?.NextValue();
                _netSent?.NextValue();
                _netRecv?.NextValue();
                _cpuFreq?.NextValue();
            }
            catch { }

            while (!ct.IsCancellationRequested)
            {
                try { await Task.Delay(2000, ct); }
                catch { break; }

                try
                {
                    if (_cpuTotal != null)
                        CpuPercent = Math.Round(_cpuTotal.NextValue(), 2);

                    // Per-core
                    var cores = new double[_cpuCores.Length];
                    for (int i = 0; i < _cpuCores.Length; i++)
                    {
                        try { cores[i] = Math.Round(_cpuCores[i]?.NextValue() ?? 0, 2); }
                        catch { cores[i] = 0; }
                    }
                    PerCorePercent = cores;

                    if (_diskRead != null) DiskReadBps = (long)_diskRead.NextValue();
                    if (_diskWrite != null) DiskWriteBps = (long)_diskWrite.NextValue();
                    if (_netSent != null) NetSentBps = (long)_netSent.NextValue();
                    if (_netRecv != null) NetRecvBps = (long)_netRecv.NextValue();

                    if (_cpuFreq != null)
                    {
                        var perf = _cpuFreq.NextValue();
                        // Multiply by base clock — approximate
                        CpuFrequencyMhz = Math.Round(perf * 100, 0);
                    }

                    // RAM via Win32_OperatingSystem
                    RefreshRam();
                }
                catch { }
            }
        }

        private void RefreshRam()
        {
            try
            {
                using var s = new ManagementObjectSearcher(
                    "SELECT TotalVisibleMemorySize, FreePhysicalMemory FROM Win32_OperatingSystem");
                foreach (var o in s.Get())
                {
                    var total = Convert.ToInt64(o["TotalVisibleMemorySize"]) * 1024;
                    var free = Convert.ToInt64(o["FreePhysicalMemory"]) * 1024;
                    RamTotalBytes = total;
                    RamAvailableBytes = free;
                    RamUsedBytes = total - free;
                    RamUsedPercent = total > 0 ? Math.Round((double)RamUsedBytes / total * 100, 2) : 0;
                    break;
                }
            }
            catch { }
        }

        public void PingGateway()
        {
            try
            {
                var ping = new Ping();
                // Ping the default gateway or 8.8.8.8
                var reply = ping.Send("8.8.8.8", 1000);
                NetworkLatencyMs = reply.Status == IPStatus.Success ? reply.RoundtripTime : 0;
            }
            catch { NetworkLatencyMs = 0; }
        }
    }
}
