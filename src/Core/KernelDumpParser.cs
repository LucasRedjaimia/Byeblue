using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace WinCrashDoctor
{
    /// <summary>A driver from the dump's loaded-module list.</summary>
    public class DumpModule
    {
        public string Name;
        public ulong Base;
        public uint Size;
        public uint TimeDateStamp;

        public bool Contains(ulong addr) { return addr >= Base && addr < Base + Size; }
    }

    public class KernelDumpInfo
    {
        public uint BugCheckCode;
        public ulong[] Parameters = new ulong[4];
        public int OsBuild;
        public uint DumpType;
        public DateTime? CrashTimeUtc;
        public List<DumpModule> Modules = new List<DumpModule>();
        public List<string> StackModules = new List<string>();
        public string Culprit = "";
        public CulpritCertainty Certainty;
        public string EvidenceFr;
        public string EvidenceEn;
        public bool Structured;
    }

    /// <summary>
    /// Parses 64-bit Windows kernel crash dumps ("PAGEDU64").
    /// Small/triage dumps (C:\Windows\Minidump, DumpType 4) carry a TRIAGE_DUMP64 block at 0x2000 with the
    /// loaded driver list (DUMP_DRIVER_ENTRY64 + string pool) and the raw stack of the crashing thread.
    /// A driver is designated only when the stop-code parameter that holds a code address points inside it.
    /// Otherwise the first non-Microsoft driver found in the raw stack memory is reported as a lead: without symbols,
    /// that memory also holds leftovers of earlier calls.
    /// Layout validated against Windows 11 24H2 (build 26100) dumps.
    /// </summary>
    public static class KernelDumpParser
    {
        private const int HeaderSize64 = 0x2000;
        private const int OffBugCheck = 0x38;
        private const int OffParams = 0x40;
        private const int OffMinor = 0x0C;
        private const int OffDumpType = 0xF98;
        private const int OffSystemTime = 0xFA8;
        private const uint DumpTypeTriage = 4;

        // DUMP_DRIVER_ENTRY64: ULONG DriverNameOffset; (pad) ; KLDR_DATA_TABLE_ENTRY LdrEntry (starts at +8)
        private const int DrvDllBase = 0x08 + 0x30;
        private const int DrvSizeOfImage = 0x08 + 0x40;
        private const int DrvTimeDateStamp = 0x88;
        private const int DefaultDriverStride = 0x90;

        /// <summary>Core kernel images that host the crash mechanics rather than cause it.</summary>
        private static readonly HashSet<string> CoreImages = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ntoskrnl.exe", "ntkrnlmp.exe", "hal.dll", "kdcom.dll", "mcupdate_authenticamd.dll", "mcupdate_genuineintel.dll"
        };

        public static KernelDumpInfo Parse(byte[] buf)
        {
            if (buf == null || buf.Length < HeaderSize64 + 0x80) return null;
            if (Encoding.ASCII.GetString(buf, 0, 8) != "PAGEDU64") return null;

            var info = new KernelDumpInfo
            {
                BugCheckCode = U32(buf, OffBugCheck),
                OsBuild = (int)U32(buf, OffMinor),
                DumpType = U32(buf, OffDumpType)
            };
            for (int i = 0; i < 4; i++) info.Parameters[i] = U64(buf, OffParams + 8 * i);

            long ft = (long)U64(buf, OffSystemTime);
            if (ft > 0)
            {
                try { info.CrashTimeUtc = DateTime.FromFileTimeUtc(ft); }
                catch (ArgumentOutOfRangeException) { }
            }

            if (info.DumpType == DumpTypeTriage)
                ParseTriage(buf, info);

            PickCulprit(info);
            return info;
        }

        private static void ParseTriage(byte[] buf, KernelDumpInfo info)
        {
            int t = HeaderSize64;
            uint callStackOff = U32(buf, t + 0x28);
            uint callStackSize = U32(buf, t + 0x2C);
            uint driverListOff = U32(buf, t + 0x30);
            uint driverCount = U32(buf, t + 0x34);
            uint stringPoolOff = U32(buf, t + 0x38);
            uint stringPoolSize = U32(buf, t + 0x3C);

            if (driverCount == 0 || driverCount > 4096 || driverListOff == 0 || driverListOff >= buf.Length) return;

            int stride = DefaultDriverStride;
            if (stringPoolOff > driverListOff)
            {
                long s = (stringPoolOff - driverListOff) / driverCount;
                if (s >= 0x80 && s <= 0x100 && (stringPoolOff - driverListOff) % driverCount == 0) stride = (int)s;
            }

            long poolEnd = Math.Min(buf.Length, (long)stringPoolOff + stringPoolSize);
            for (int i = 0; i < driverCount; i++)
            {
                long e = driverListOff + (long)i * stride;
                if (e + stride > buf.Length) break;
                uint nameOff = U32(buf, (int)e);
                string name = ReadDumpString(buf, nameOff, stringPoolOff, poolEnd);
                ulong dllBase = U64(buf, (int)e + DrvDllBase);
                uint size = U32(buf, (int)e + DrvSizeOfImage);
                if (string.IsNullOrEmpty(name) || (dllBase >> 48) != 0xFFFF || size == 0 || size > 0x40000000) continue;
                info.Modules.Add(new DumpModule { Name = name, Base = dllBase, Size = size, TimeDateStamp = U32(buf, (int)e + DrvTimeDateStamp) });
            }
            info.Structured = info.Modules.Count > 0;

            // Raw stack of the crashing thread: collect driver images that appear as return addresses.
            if (callStackOff > 0 && callStackSize > 0 && callStackOff + callStackSize <= buf.Length && info.Modules.Count > 0)
            {
                for (long p = callStackOff; p + 8 <= callStackOff + callStackSize; p += 8)
                {
                    ulong v = U64(buf, (int)p);
                    if ((v >> 48) != 0xFFFF) continue;
                    var m = FindModule(info.Modules, v);
                    if (m != null && !info.StackModules.Contains(m.Name, StringComparer.OrdinalIgnoreCase))
                        info.StackModules.Add(m.Name);
                }
            }
        }

        private static void PickCulprit(KernelDumpInfo info)
        {
            var bc = BugCheckCatalog.Get(info.BugCheckCode);

            // 1. The stop code tells us which parameter is a code address.
            if (bc != null && bc.AddressParam >= 1 && bc.AddressParam <= 4 && info.Modules.Count > 0)
            {
                ulong addr = info.Parameters[bc.AddressParam - 1];
                var m = FindModule(info.Modules, addr);
                if (m != null && !CoreImages.Contains(m.Name))
                {
                    info.Culprit = m.Name;
                    info.Certainty = CulpritCertainty.Proven;
                    info.EvidenceFr = Localizer.Ref("engine.kernel_dump_parser.stop_parameter_points_inside", bc.AddressParam, addr.ToString("X"), m.Name);
                    info.EvidenceEn = info.EvidenceFr;
                    return;
                }
            }

            // 2. Hardware errors, forced power-offs and power watchdogs: the thread that was running is a bystander.
            if (StackIsUnrelated(info.BugCheckCode))
            {
                Unknown(info, "engine.kernel_dump_parser.stack_not_related");
                return;
            }

            // 3. First driver of the raw stack memory that is not from Microsoft: a lead only.
            foreach (string n in info.StackModules)
            {
                if (CoreImages.Contains(n)) continue;
                bool? microsoft = IsMicrosoftDriver(n);
                if (microsoft == true) continue;
                info.Culprit = n;
                info.Certainty = CulpritCertainty.Lead;
                info.EvidenceFr = Localizer.Ref(microsoft.HasValue
                    ? "engine.kernel_dump_parser.first_non_microsoft_driver_on_the"
                    : "engine.kernel_dump_parser.driver_of_unknown_origin");
                info.EvidenceEn = info.EvidenceFr;
                return;
            }

            // 4. Nothing but Windows itself.
            Unknown(info, info.StackModules.Any(n => !CoreImages.Contains(n))
                ? "engine.kernel_dump_parser.highest_windows_driver_on_the_call"
                : "engine.kernel_dump_parser.no_identifiable_driver_the_kernel_itself");
        }

        /// <summary>The kernel or the HAL: naming them designates nobody.</summary>
        internal static bool IsCoreImage(string name) { return CoreImages.Contains(name); }

        private static void Unknown(KernelDumpInfo info, string evidenceKey)
        {
            info.Culprit = "";
            info.Certainty = CulpritCertainty.Unknown;
            info.EvidenceFr = Localizer.Ref(evidenceKey);
            info.EvidenceEn = info.EvidenceFr;
        }

        /// <summary>DRIVER_POWER_STATE_FAILURE (raised by a timer), DATA_BUS_ERROR, NMI_HARDWARE_FAILURE, MANUALLY_INITIATED_CRASH, MANUALLY_INITIATED_POWER_BUTTON_HOLD.</summary>
        private static readonly HashSet<uint> UnrelatedStackCodes = new HashSet<uint> { 0x9F, 0x2E, 0x80, 0xE2, 0x1C8 };

        private static bool StackIsUnrelated(uint code)
        {
            var bc = BugCheckCatalog.Get(code);
            return (bc != null && bc.LikelyHardware) || UnrelatedStackCodes.Contains(code & ~0x10000000u);
        }

        public static DumpModule FindModule(List<DumpModule> modules, ulong addr)
        {
            for (int i = 0; i < modules.Count; i++)
                if (modules[i].Contains(addr)) return modules[i];
            return null;
        }

        private static readonly Dictionary<string, bool?> MsCache = new Dictionary<string, bool?>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Windows drivers that are not in System32\drivers itself, or that a dump from another PC can name.</summary>
        private static readonly HashSet<string> KnownMicrosoft = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "wdfilter.sys", "wdnisdrv.sys", "wdboot.sys", "wdiwifi.sys", "wficlass.sys", "nwifi.sys", "vwififlt.sys",
            "stornvme.sys", "storahci.sys", "spaceport.sys", "disk.sys", "fvevol.sys", "iorate.sys", "volume.sys", "rdyboost.sys",
            "usbxhci.sys", "usbhub3.sys", "ucx01000.sys", "usbccgp.sys", "usbport.sys", "usbhub.sys", "usbstor.sys", "uaspstor.sys",
            "hidclass.sys", "hidparse.sys", "hidusb.sys", "mouclass.sys", "mouhid.sys", "kbdclass.sys", "kbdhid.sys", "i8042prt.sys",
            "bthport.sys", "bthusb.sys", "bthenum.sys", "portcls.sys", "ks.sys", "ksthunk.sys", "hdaudbus.sys", "hdaudio.sys", "usbaudio.sys", "usbaudio2.sys",
            "afd.sys", "tdx.sys", "http.sys", "srv2.sys", "srvnet.sys", "mrxsmb.sys", "mrxsmb20.sys", "rdbss.sys", "mup.sys", "npfs.sys", "msfs.sys",
            "fileinfo.sys", "wof.sys", "cldflt.sys", "bindflt.sys", "wcifs.sys", "luafv.sys", "filecrypt.sys", "applockerfltr.sys", "bfs.sys",
            "intelppm.sys", "amdppm.sys", "processr.sys", "cdd.dll", "ci.dll", "win32k.sys", "win32ksgd.sys", "pshed.dll", "bootvid.dll", "pdc.sys", "cea.sys",
            "vdrvroot.sys", "umbus.sys", "swenum.sys", "monitor.sys", "ntosext.sys", "werkernel.sys", "securekernel.exe", "vmbus.sys", "hvsocket.sys", "winhvr.sys"
        };

        /// <summary>
        /// True / false from the driver file's company name on this PC (cached); null when the file is not on this PC
        /// (driver removed since, or dump of another computer): "not found" must never read as "not Microsoft".
        /// </summary>
        public static bool? IsMicrosoftDriver(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            // Crash-time copy of a storage driver: dump_stornvme.sys is stornvme.sys, dump_iaStorAC.sys is Intel's.
            if (name.StartsWith("dump_", StringComparison.OrdinalIgnoreCase) && !MinidumpAnalyzer.GenericWindowsModules.Contains(name))
                return IsMicrosoftDriver(name.Substring(5));
            if (KnownMicrosoft.Contains(name) || MinidumpAnalyzer.GenericWindowsModules.Contains(name)) return true;
            lock (MsCache)
            {
                bool? r;
                if (MsCache.TryGetValue(name, out r)) return r;
                r = null;
                try
                {
                    string file = FindDriverFile(name);
                    if (file != null)
                    {
                        string company = FileVersionInfo.GetVersionInfo(file).CompanyName ?? "";
                        if (company.Trim().Length > 0) r = company.IndexOf("Microsoft", StringComparison.OrdinalIgnoreCase) >= 0;
                    }
                }
                catch (Exception ex) { Log.Warn(ex, name); }
                MsCache[name] = r;
                return r;
            }
        }

        private static string FindDriverFile(string name)
        {
            string sys = Environment.GetFolderPath(Environment.SpecialFolder.System);
            foreach (string c in new[] { Path.Combine(sys, "drivers", name), Path.Combine(sys, name), Path.Combine(sys, @"drivers\wd", name) })
                if (File.Exists(c)) return c;
            // Graphics, audio… drivers are loaded straight from their package folder.
            string store = Path.Combine(sys, @"DriverStore\FileRepository");
            if (!Directory.Exists(store)) return null;
            foreach (string package in Directory.EnumerateDirectories(store))
            {
                string c = Path.Combine(package, name);
                if (File.Exists(c)) return c;
            }
            return null;
        }

        private static string ReadDumpString(byte[] buf, uint off, uint poolStart, long poolEnd)
        {
            if (off < poolStart || off + 4 > poolEnd) return null;
            uint len = U32(buf, (int)off);
            if (len == 0 || len > 260 || off + 4 + len * 2 > poolEnd) return null;
            return Encoding.Unicode.GetString(buf, (int)off + 4, (int)len * 2);
        }

        private static uint U32(byte[] b, int o) { return o >= 0 && o + 4 <= b.Length ? BitConverter.ToUInt32(b, o) : 0; }
        private static ulong U64(byte[] b, int o) { return o >= 0 && o + 8 <= b.Length ? BitConverter.ToUInt64(b, o) : 0; }
    }
}
