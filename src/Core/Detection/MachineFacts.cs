using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace WinCrashDoctor.Detection
{
    /// <summary>A PCI or HD Audio device present in the PC, with the driver Windows uses for it.</summary>
    public sealed class DeviceFact
    {
        /// <summary>"10DE:2684", upper case.</summary>
        public string Id;
        public string Name;
        public string DriverVersion;
        public bool IsDisplay;
    }

    public sealed class DiskFact
    {
        public string Model;
        public string Firmware;
    }

    /// <summary>
    /// Exact identity of this PC's parts (processor signature and microcode, board and BIOS, PCI identifiers and driver
    /// versions, SSD firmware) for <see cref="KnownIssues"/>. Read-only, no administrator rights needed. What could not
    /// be read stays null: a rule that needs it then answers "to check", never "affected".
    /// </summary>
    public sealed class MachineFacts
    {
        public string CpuName = "";
        public int CpuFamily, CpuModel, CpuStepping;
        public uint? Microcode;
        /// <summary>"Manufacturer Product" of the motherboard.</summary>
        public string Board = "";
        /// <summary>"Manufacturer Model" of the PC (laptops and brand-name PCs).</summary>
        public string SystemModel = "";
        public string BiosVersion;
        public DateTime? BiosDate;
        public int WindowsBuild, WindowsRevision;
        public List<DeviceFact> Devices = new List<DeviceFact>();
        public List<DiskFact> Disks = new List<DiskFact>();
        /// <summary>Installed kernel drivers: file name → path.</summary>
        public Dictionary<string, string> DriverFiles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Installed programs: name → version.</summary>
        public Dictionary<string, string> Programs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Version of a driver file; replaced by the self-test.</summary>
        public Func<string, string> FileVersionOf = ReadFileVersion;

        public string CpuSignature { get { return CpuFamily + "-" + CpuModel + "-" + CpuStepping; } }

        private static MachineFacts _current;

        /// <summary>This PC, read again at each scan (<see cref="Refresh"/>): a driver may have been updated meanwhile.</summary>
        public static MachineFacts Current { get { return _current ?? (_current = Read()); } }
        public static void Refresh() { _current = null; }

        private static MachineFacts Read()
        {
            var f = new MachineFacts();
            Try(f.ReadCpu);
            Try(f.ReadBoard);
            Try(f.ReadWindows);
            Try(() => f.ReadDevices("PCI"));
            Try(() => f.ReadDevices("HDAUDIO"));
            Try(f.ReadDisks);
            Try(f.ReadDriverFiles);
            Try(() => f.ReadPrograms(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"));
            Try(() => f.ReadPrograms(@"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"));
            return f;
        }

        private static void Try(Action a) { try { a(); } catch (Exception ex) { Log.Warn(ex, "MachineFacts"); } }

        private static RegistryKey Open(string path)
        {
            using (var bk = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64)) return bk.OpenSubKey(path, false);
        }

        private static string Text(RegistryKey k, string name) { return (Convert.ToString(k.GetValue(name) ?? "", CultureInfo.InvariantCulture) ?? "").Trim(); }

        private void ReadCpu()
        {
            using (RegistryKey k = Open(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
            {
                if (k == null) return;
                CpuName = Text(k, "ProcessorNameString");
                Match m = Regex.Match(Text(k, "Identifier"), @"Family (\d+) Model (\d+) Stepping (\d+)");
                if (m.Success)
                {
                    CpuFamily = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                    CpuModel = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                    CpuStepping = int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
                }
                Microcode = MicrocodeOf(k.GetValue("Update Revision") as byte[]);
            }
        }

        /// <summary>The revision is in the high half on Intel, in the low half on AMD.</summary>
        internal static uint? MicrocodeOf(byte[] rev)
        {
            if (rev == null || rev.Length < 4) return null;
            uint v = rev.Length >= 8 ? BitConverter.ToUInt32(rev, 4) : 0;
            if (v == 0) v = BitConverter.ToUInt32(rev, 0);
            return v == 0 ? (uint?)null : v;
        }

        private void ReadBoard()
        {
            using (RegistryKey k = Open(@"HARDWARE\DESCRIPTION\System\BIOS"))
            {
                if (k == null) return;
                Board = (Text(k, "BaseBoardManufacturer") + " " + Text(k, "BaseBoardProduct")).Trim();
                SystemModel = (Text(k, "SystemManufacturer") + " " + Text(k, "SystemProductName") + " " + Text(k, "SystemVersion")).Trim();
                BiosVersion = Text(k, "BIOSVersion");
                DateTime d;
                if (DateTime.TryParseExact(Text(k, "BIOSReleaseDate"), new[] { "MM/dd/yyyy", "MM/dd/yy" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out d))
                    BiosDate = d;
            }
        }

        private void ReadWindows()
        {
            WindowsBuild = WindowsRelease.Current.Build;
            using (RegistryKey k = Open(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
            {
                object ubr = k != null ? k.GetValue("UBR") : null;
                if (ubr is int) WindowsRevision = (int)ubr;
            }
        }

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        private static extern int CM_Locate_DevNodeW(out uint devInst, string deviceId, uint flags);

        private const string DisplayClass = "{4d36e968-e325-11ce-bfc1-08002be10318}";

        /// <summary>Devices of one bus from the registry (no slow WMI query); those no longer plugged in are left out.</summary>
        private void ReadDevices(string bus)
        {
            using (RegistryKey root = Open(@"SYSTEM\CurrentControlSet\Enum\" + bus))
            {
                if (root == null) return;
                foreach (string hw in root.GetSubKeyNames())
                {
                    Match m = Regex.Match(hw, @"VEN_([0-9A-F]{4})&DEV_([0-9A-F]{4})", RegexOptions.IgnoreCase);
                    if (!m.Success) continue;
                    using (RegistryKey hk = root.OpenSubKey(hw, false))
                    {
                        if (hk == null) continue;
                        foreach (string inst in hk.GetSubKeyNames())
                        {
                            uint node;
                            if (CM_Locate_DevNodeW(out node, bus + "\\" + hw + "\\" + inst, 0) != 0) continue;
                            using (RegistryKey ik = hk.OpenSubKey(inst, false))
                            {
                                if (ik == null) continue;
                                string driver = Text(ik, "Driver"), name = Text(ik, "FriendlyName"), version = null;
                                if (name.Length == 0) name = Text(ik, "DeviceDesc");
                                if (driver.Length > 0)
                                    using (RegistryKey dk = Open(@"SYSTEM\CurrentControlSet\Control\Class\" + driver))
                                        if (dk != null) version = Text(dk, "DriverVersion");
                                Devices.Add(new DeviceFact
                                {
                                    Id = (m.Groups[1].Value + ":" + m.Groups[2].Value).ToUpperInvariant(),
                                    Name = name.Substring(name.LastIndexOf(';') + 1).Trim(), // "@oem12.inf,%x%;Name"
                                    DriverVersion = string.IsNullOrEmpty(version) ? null : version,
                                    IsDisplay = driver.StartsWith(DisplayClass, StringComparison.OrdinalIgnoreCase)
                                });
                            }
                        }
                    }
                }
            }
        }

        private void ReadDisks()
        {
            using (var s = Wmi.Searcher(@"\\.\root\Microsoft\Windows\Storage", "SELECT FriendlyName, FirmwareVersion FROM MSFT_PhysicalDisk"))
                foreach (ManagementObject mo in s.Get())
                    using (mo)
                        Disks.Add(new DiskFact { Model = Convert.ToString(mo["FriendlyName"]).Trim(), Firmware = Convert.ToString(mo["FirmwareVersion"]).Trim() });
        }

        private void ReadDriverFiles()
        {
            string windir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            using (RegistryKey root = Open(@"SYSTEM\CurrentControlSet\Services"))
            {
                if (root == null) return;
                foreach (string name in root.GetSubKeyNames())
                {
                    using (RegistryKey k = root.OpenSubKey(name, false))
                    {
                        string p = k != null ? Text(k, "ImagePath").Trim('"') : "";
                        if (!p.EndsWith(".sys", StringComparison.OrdinalIgnoreCase)) continue;
                        if (p.StartsWith(@"\??\", StringComparison.Ordinal)) p = p.Substring(4);
                        if (p.StartsWith(@"\SystemRoot\", StringComparison.OrdinalIgnoreCase)) p = Path.Combine(windir, p.Substring(12));
                        else if (p.StartsWith(@"System32\", StringComparison.OrdinalIgnoreCase)) p = Path.Combine(windir, p);
                        try { DriverFiles[Path.GetFileName(p)] = p; } catch (ArgumentException) { }
                    }
                }
            }
        }

        private void ReadPrograms(string path)
        {
            using (RegistryKey root = Open(path))
            {
                if (root == null) return;
                foreach (string id in root.GetSubKeyNames())
                    using (RegistryKey k = root.OpenSubKey(id, false))
                    {
                        string name = k != null ? Text(k, "DisplayName") : "";
                        if (name.Length > 0) Programs[name] = Text(k, "DisplayVersion");
                    }
            }
        }

        private static string ReadFileVersion(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                FileVersionInfo v = FileVersionInfo.GetVersionInfo(path);
                return v.FileMajorPart + "." + v.FileMinorPart + "." + v.FileBuildPart + "." + v.FilePrivatePart;
            }
            catch (Exception ex) { Log.Warn(ex, path); return null; }
        }
    }
}
