using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;

namespace WinCrashDoctor.Detection
{
    /// <summary>
    /// NVMe drives on this PC. The HMB freeze of Windows 11 24H2+ (build 26100) is a firmware fault of a few WD and
    /// SanDisk drives, not of every SSD without DRAM: the known-issues catalogue holds the models and firmware.
    /// </summary>
    public static class NvmeDrives
    {
        /// <summary>First Windows build with the HMB issue (data/detection.json, nvme.hmbIssueBuild).</summary>
        public static int HmbIssueBuild { get { return DetectionData.Current.HmbIssueBuild; } }

        private static List<string> _models;

        /// <summary>Friendly names of the NVMe drives (read once per process).</summary>
        public static IReadOnlyList<string> Models
        {
            get
            {
                if (_models == null) _models = Read();
                return _models;
            }
        }

        /// <summary>One of the models WD named (data/detection.json, nvme.dramLessModels: the key keeps its first name).</summary>
        public static bool IsHmbModel(string model)
        {
            return !string.IsNullOrEmpty(model)
                && DetectionData.Current.DramLessModels.Any(t => model.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        public static bool WindowsHasHmbIssue { get { return WindowsRelease.Current.Build >= HmbIssueBuild; } }

        /// <summary>True when the HMB fix can concern this PC: 24H2+, a model WD named, and not a corrected firmware.</summary>
        public static bool HmbIssueApplies { get { return WindowsHasHmbIssue && KnownIssues.StateOf("wd_hmb_24h2") <= IssueState.ToCheck; } }

        private static List<string> Read()
        {
            var list = new List<string>();
            try
            {
                using (var s = Wmi.Searcher(@"\\.\root\Microsoft\Windows\Storage", "SELECT FriendlyName, BusType FROM MSFT_PhysicalDisk"))
                {
                    foreach (ManagementObject mo in s.Get())
                    {
                        if (Convert.ToUInt16(mo["BusType"] ?? 0) == 17) // 17 = NVMe
                            list.Add(Convert.ToString(mo["FriendlyName"]).Trim());
                    }
                }
            }
            catch (Exception ex) { Log.Warn(ex); }
            return list;
        }
    }
}
