using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace WinCrashDoctor
{
    /// <summary>
    /// Reads the state of the PC with what Windows and the graphics drivers already offer: no kernel driver, no
    /// administrator rights. What cannot be read stays NaN, it is never estimated (processor temperature for one).
    /// </summary>
    internal sealed class PcProbe : IDisposable
    {
        private readonly PdhQuery _disk = new PdhQuery(@"\PhysicalDisk(_Total)\% Idle Time", @"\PhysicalDisk(_Total)\Avg. Disk sec/Transfer");
        private readonly GpuProbe _gpu = new GpuProbe();
        private long _idle, _total;

        public RecSample Read()
        {
            var s = new RecSample { Utc = DateTime.UtcNow, App = ForegroundApp(), Cpu = CpuLoad() };
            var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX)) };
            if (GlobalMemoryStatusEx(ref mem) && mem.ullTotalPageFile > 0) s.Commit = (float)(100.0 * (mem.ullTotalPageFile - mem.ullAvailPageFile) / mem.ullTotalPageFile);
            if (_disk.Collect())
            {
                float idle = First(_disk.Values(0)), sec = First(_disk.Values(1));
                s.DiskBusy = float.IsNaN(idle) ? idle : Math.Max(0, Math.Min(100, 100 - idle));
                s.DiskMs = sec * 1000;
            }
            _gpu.Fill(s);
            return s;
        }

        private static float First(List<KeyValuePair<string, double>> v) { return v.Count > 0 ? (float)v[0].Value : float.NaN; }

        private float CpuLoad()
        {
            long idle, kernel, user;
            if (!GetSystemTimes(out idle, out kernel, out user)) return float.NaN;
            long total = kernel + user, dt = total - _total, di = idle - _idle; // kernel time includes idle time
            bool first = _total == 0;
            _total = total; _idle = idle;
            return first || dt <= 0 ? float.NaN : (float)Math.Max(0, Math.Min(100, 100.0 * (dt - di) / dt));
        }

        private static string ForegroundApp()
        {
            uint pid;
            if (GetWindowThreadProcessId(GetForegroundWindow(), out pid) == 0 || pid == 0) return "";
            IntPtr h = OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
            if (h == IntPtr.Zero) return "";
            try
            {
                var path = new StringBuilder(1024);
                int n = path.Capacity;
                return QueryFullProcessImageName(h, 0, path, ref n) ? Path.GetFileName(path.ToString()) : "";
            }
            finally { CloseHandle(h); }
        }

        internal static bool OnBattery
        {
            get { SYSTEM_POWER_STATUS p; return GetSystemPowerStatus(out p) && p.ACLineStatus == 0; }
        }

        public void Dispose() { _gpu.Dispose(); _disk.Dispose(); }

        [StructLayout(LayoutKind.Sequential)]
        private struct MEMORYSTATUSEX
        {
            public uint dwLength, dwMemoryLoad;
            public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct SYSTEM_POWER_STATUS { public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag; public int BatteryLifeTime, BatteryFullLifeTime; }

        [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);
        [DllImport("kernel32.dll")] private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS p);
        [DllImport("kernel32.dll")] private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageName(IntPtr h, uint flags, StringBuilder name, ref int size);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);
    }

    /// <summary>
    /// Graphics card, on its own thread: when a driver hangs, its functions can block for good, and that must not stop the
    /// recording. The silence is itself worth recording.
    /// </summary>
    internal sealed class GpuProbe : IDisposable
    {
        private sealed class Values { public long Tick; public float Load = float.NaN, Temp = float.NaN, Vram = float.NaN, Watts = float.NaN, PState = float.NaN, PcieGen = float.NaN; }

        private readonly ManualResetEvent _stop = new ManualResetEvent(false);
        private volatile Values _last;

        public GpuProbe()
        {
            new Thread(Run) { IsBackground = true, Name = "GPU readings", Priority = ThreadPriority.BelowNormal }.Start();
        }

        private static long NowMs { get { return System.Diagnostics.Stopwatch.GetTimestamp() * 1000 / System.Diagnostics.Stopwatch.Frequency; } }

        public void Fill(RecSample s)
        {
            Values v = _last;
            if (v == null) return;
            if (NowMs - v.Tick > 7000) { s.GpuSilent = true; return; }
            s.Gpu = v.Load; s.GpuTemp = v.Temp; s.Vram = v.Vram;
            s.Watts = v.Watts; s.PState = v.PState; s.PcieGen = v.PcieGen;
        }

        private void Run()
        {
            Nvml nv = null; AmdAdl amd = null; PdhQuery pdh = null;
            try
            {
                nv = Nvml.TryOpen();
                if (nv == null) amd = AmdAdl.TryOpen();
                if (nv == null) pdh = new PdhQuery(@"\GPU Engine(*)\Utilization Percentage", @"\GPU Adapter Memory(*)\Dedicated Usage");
                double vramTotal = nv == null ? LargestVram() : 0;
                do
                {
                    var v = new Values();
                    // On battery, asking a sleeping laptop card for its temperature would wake it up and drain the battery.
                    bool battery = PcProbe.OnBattery;
                    if (nv != null && !battery) { nv.Read(out v.Load, out v.Temp, out v.Vram); nv.ReadPower(out v.Watts, out v.PState, out v.PcieGen); }
                    if (amd != null && !battery) amd.Read(out v.Load, out v.Temp, out v.Watts);
                    if (pdh != null && pdh.Collect())
                    {
                        if (float.IsNaN(v.Load)) v.Load = BusiestEngine(pdh.Values(0));
                        double used = 0;
                        foreach (var m in pdh.Values(1)) used = Math.Max(used, m.Value);
                        if (used > 0 && vramTotal > 0) v.Vram = (float)Math.Min(100, 100 * used / vramTotal);
                    }
                    v.Tick = NowMs;
                    _last = v;
                }
                while (!_stop.WaitOne(CrashRecorder.PeriodMs));
            }
            catch (Exception ex) { Log.Warn(ex, "GPU readings"); _last = null; } // not a silent card: a reading problem of ours
            finally
            {
                if (nv != null) nv.Dispose();
                if (amd != null) amd.Dispose();
                if (pdh != null) pdh.Dispose();
            }
        }

        /// <summary>Instances are per program and per engine: adds the programs up, keeps the busiest 3D engine.</summary>
        internal static float BusiestEngine(List<KeyValuePair<string, double>> instances)
        {
            var sum = new Dictionary<string, double>();
            foreach (var i in instances)
            {
                int at = i.Key.IndexOf("_luid_", StringComparison.OrdinalIgnoreCase);
                if (at < 0 || !i.Key.EndsWith("engtype_3D", StringComparison.OrdinalIgnoreCase)) continue;
                double before;
                string engine = i.Key.Substring(at);
                sum.TryGetValue(engine, out before);
                sum[engine] = before + i.Value;
            }
            float best = float.NaN;
            foreach (double v in sum.Values) if (float.IsNaN(best) || v > best) best = (float)v;
            return float.IsNaN(best) ? best : Math.Min(100, best);
        }

        private static double LargestVram()
        {
            double best = 0;
            try
            {
                using (var cls = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                {
                    if (cls == null) return 0;
                    foreach (string sub in cls.GetSubKeyNames())
                    {
                        int n;
                        if (!int.TryParse(sub, NumberStyles.None, CultureInfo.InvariantCulture, out n)) continue; // "Properties" is protected
                        using (var k = cls.OpenSubKey(sub))
                        {
                            object v = k == null ? null : k.GetValue("HardwareInformation.qwMemorySize");
                            if (v is long) best = Math.Max(best, (long)v);
                        }
                    }
                }
            }
            catch (Exception ex) { Log.Warn(ex, "graphics memory size"); }
            return best;
        }

        public void Dispose() { _stop.Set(); }
    }

    /// <summary>Windows performance counters by their English names, whatever the language of Windows.</summary>
    internal sealed class PdhQuery : IDisposable
    {
        private IntPtr _query;
        private readonly IntPtr[] _counters;

        public PdhQuery(params string[] paths)
        {
            _counters = new IntPtr[paths.Length];
            if (PdhOpenQuery(null, IntPtr.Zero, out _query) != 0) { _query = IntPtr.Zero; return; }
            for (int i = 0; i < paths.Length; i++)
                if (PdhAddEnglishCounter(_query, paths[i], IntPtr.Zero, out _counters[i]) != 0) _counters[i] = IntPtr.Zero;
            PdhCollectQueryData(_query); // rates need two readings
        }

        public bool Collect() { return _query != IntPtr.Zero && PdhCollectQueryData(_query) == 0; }

        public List<KeyValuePair<string, double>> Values(int index)
        {
            var list = new List<KeyValuePair<string, double>>();
            if (_counters[index] == IntPtr.Zero) return list;
            uint size = 0, count;
            const uint format = 0x200 | 0x8000; // double, not capped at 100
            if (PdhGetFormattedCounterArray(_counters[index], format, ref size, out count, IntPtr.Zero) != 0x800007D2 || size == 0) return list; // PDH_MORE_DATA
            IntPtr buffer = Marshal.AllocHGlobal((int)size);
            try
            {
                if (PdhGetFormattedCounterArray(_counters[index], format, ref size, out count, buffer) != 0) return list;
                for (int i = 0; i < count; i++)
                {
                    IntPtr item = buffer + i * 24; // name pointer, status, double (x64)
                    if ((uint)Marshal.ReadInt32(item, 8) > 1) continue; // valid data / new data only
                    list.Add(new KeyValuePair<string, double>(Marshal.PtrToStringUni(Marshal.ReadIntPtr(item)), BitConverter.Int64BitsToDouble(Marshal.ReadInt64(item, 16))));
                }
            }
            finally { Marshal.FreeHGlobal(buffer); }
            return list;
        }

        public void Dispose()
        {
            if (_query != IntPtr.Zero) PdhCloseQuery(_query);
            _query = IntPtr.Zero;
        }

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern uint PdhOpenQuery(string source, IntPtr user, out IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr user, out IntPtr counter);
        [DllImport("pdh.dll")] private static extern uint PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern uint PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint size, out uint count, IntPtr buffer);
        [DllImport("pdh.dll")] private static extern uint PdhCloseQuery(IntPtr query);
    }

    /// <summary>NVIDIA's own library, installed with the driver. Follows the card with the most memory.</summary>
    internal sealed class Nvml : IDisposable
    {
        private IntPtr _device;
        private bool _oldDriver;

        /// <summary>System folder only: a library of that name elsewhere is not NVIDIA's.</summary>
        public static Nvml TryOpen()
        {
            try
            {
                if (!File.Exists(Path.Combine(Environment.SystemDirectory, "nvml.dll")) || nvmlInit_v2() != 0) return null;
                uint n;
                IntPtr best = IntPtr.Zero;
                ulong most = 0;
                if (nvmlDeviceGetCount_v2(out n) == 0)
                    for (uint i = 0; i < n; i++)
                    {
                        IntPtr d;
                        Memory m;
                        if (nvmlDeviceGetHandleByIndex_v2(i, out d) == 0 && nvmlDeviceGetMemoryInfo(d, out m) == 0 && m.Total > most) { best = d; most = m.Total; }
                    }
                if (best != IntPtr.Zero) return new Nvml { _device = best };
                nvmlShutdown();
            }
            catch (Exception ex) { Log.Warn(ex, "NVML"); }
            return null;
        }

        public void Read(out float load, out float temp, out float vram)
        {
            Utilization u;
            uint t;
            load = nvmlDeviceGetUtilizationRates(_device, out u) == 0 ? u.Gpu : float.NaN;
            temp = nvmlDeviceGetTemperature(_device, 0, out t) == 0 ? t : float.NaN;
            vram = MemoryUsed();
        }

        /// <summary>What a card or its driver does not give stays NaN (laptops often hide the power).</summary>
        public void ReadPower(out float watts, out float pstate, out float pcieGen)
        {
            uint v;
            watts = nvmlDeviceGetPowerUsage(_device, out v) == 0 ? v / 1000f : float.NaN;
            pstate = nvmlDeviceGetPerformanceState(_device, out v) == 0 && v <= 15 ? v : float.NaN; // 32: unknown
            pcieGen = nvmlDeviceGetCurrPcieLinkGeneration(_device, out v) == 0 && v > 0 ? v : float.NaN;
        }

        /// <summary>Name of the main card and fastest PCIe generation this PC lets it use, even at rest. 0 when unknown.</summary>
        public static int MaxPcieGen(out string card)
        {
            card = null;
            try
            {
                using (var nvml = TryOpen())
                {
                    uint gen;
                    var name = new byte[96];
                    if (nvml == null || nvmlDeviceGetName(nvml._device, name, (uint)name.Length) != 0
                        || nvmlDeviceGetMaxPcieLinkGeneration(nvml._device, out gen) != 0) return 0;
                    card = System.Text.Encoding.ASCII.GetString(name).Split('\0')[0];
                    return (int)gen;
                }
            }
            catch (Exception ex) { Log.Warn(ex, "NVML"); return 0; }
        }

        /// <summary>
        /// In %, as nvidia-smi shows it. The first version of this call counts what the driver keeps for itself as used
        /// (326 MB on an RTX 5080): it only serves with drivers too old for the second one.
        /// </summary>
        private float MemoryUsed()
        {
            if (!_oldDriver)
                try
                {
                    var m2 = new Memory2 { Version = (uint)Marshal.SizeOf(typeof(Memory2)) | 2u << 24 };
                    if (nvmlDeviceGetMemoryInfo_v2(_device, ref m2) == 0 && m2.Total > 0) return (float)(100.0 * m2.Used / m2.Total);
                }
                catch (EntryPointNotFoundException) { _oldDriver = true; }
            Memory m;
            return nvmlDeviceGetMemoryInfo(_device, out m) == 0 && m.Total > 0 ? (float)(100.0 * m.Used / m.Total) : float.NaN;
        }

        public void Dispose() { nvmlShutdown(); }

        [StructLayout(LayoutKind.Sequential)] private struct Utilization { public uint Gpu, Memory; }
        [StructLayout(LayoutKind.Sequential)] private struct Memory { public ulong Total, Free, Used; }
        [StructLayout(LayoutKind.Sequential)] private struct Memory2 { public uint Version; public ulong Total, Reserved, Free, Used; }

        [DllImport("nvml.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int nvmlInit_v2();
        [DllImport("nvml.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int nvmlShutdown();
        [DllImport("nvml.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int nvmlDeviceGetCount_v2(out uint count);
        [DllImport("nvml.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);
        [DllImport("nvml.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int nvmlDeviceGetUtilizationRates(IntPtr device, out Utilization u);
        [DllImport("nvml.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int nvmlDeviceGetTemperature(IntPtr device, int sensor, out uint temp);
        [DllImport("nvml.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int nvmlDeviceGetMemoryInfo(IntPtr device, out Memory m);
        [DllImport("nvml.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int nvmlDeviceGetPowerUsage(IntPtr device, out uint milliwatts);
        [DllImport("nvml.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int nvmlDeviceGetPerformanceState(IntPtr device, out uint state);
        [DllImport("nvml.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int nvmlDeviceGetCurrPcieLinkGeneration(IntPtr device, out uint generation);
        [DllImport("nvml.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int nvmlDeviceGetMaxPcieLinkGeneration(IntPtr device, out uint generation);
        [DllImport("nvml.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int nvmlDeviceGetName(IntPtr device, byte[] name, uint length);
        [DllImport("nvml.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int nvmlDeviceGetMemoryInfo_v2(IntPtr device, ref Memory2 m);
    }

    /// <summary>AMD's display library, installed with the driver (Radeon RX 6000 and later): load, temperature and power.</summary>
    internal sealed class AmdAdl : IDisposable
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate IntPtr Alloc(int size);
        private static readonly Alloc Malloc = size => Marshal.AllocHGlobal(size);

        [StructLayout(LayoutKind.Sequential)] private struct Sensor { public int Supported, Value; }
        [StructLayout(LayoutKind.Sequential)] private struct Output { public int Size; [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)] public Sensor[] Sensors; }

        private IntPtr _context;
        private int _adapters;

        public static AmdAdl TryOpen()
        {
            try
            {
                if (!File.Exists(Path.Combine(Environment.SystemDirectory, "atiadlxx.dll"))) return null;
                var a = new AmdAdl();
                if (ADL2_Main_Control_Create(Malloc, 1, out a._context) != 0 || a._context == IntPtr.Zero) return null;
                if (ADL2_Adapter_NumberOfAdapters_Get(a._context, out a._adapters) == 0 && a._adapters > 0) return a;
                a.Dispose();
            }
            catch (Exception ex) { Log.Warn(ex, "ADL"); }
            return null;
        }

        public void Read(out float load, out float temp, out float watts)
        {
            load = temp = watts = float.NaN;
            int most = -1;
            for (int i = 0; i < _adapters; i++)
            {
                Output o;
                if (ADL2_New_QueryPMLogData_Get(_context, i, out o) != 0 || o.Sensors == null) continue;
                // ADL_PMLOG_TEMPERATURE_EDGE = 8, INFO_ACTIVITY_GFX = 19, ASIC_POWER = 23 (the card that draws the most is the one in use)
                Func<int, int> get = n => o.Sensors[n].Supported != 0 ? o.Sensors[n].Value : -1;
                if (get(23) <= most) continue;
                most = get(23);
                temp = get(8) > 0 ? get(8) : float.NaN;
                load = get(19) >= 0 ? get(19) : float.NaN;
                watts = most >= 0 ? most : float.NaN;
            }
        }

        public void Dispose()
        {
            if (_context != IntPtr.Zero) ADL2_Main_Control_Destroy(_context);
            _context = IntPtr.Zero;
        }

        [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int ADL2_Main_Control_Create(Alloc callback, int connected, out IntPtr context);
        [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int ADL2_Adapter_NumberOfAdapters_Get(IntPtr context, out int count);
        [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int ADL2_New_QueryPMLogData_Get(IntPtr context, int adapter, out Output data);
        [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int ADL2_Main_Control_Destroy(IntPtr context);
    }
}
