using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Management;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace WinCrashDoctor
{
    /// <summary>Something installed or updated on this PC.</summary>
    public class SystemChange
    {
        public DateTime Date { get; set; }
        public string Name { get; set; }
    }

    /// <summary>
    /// What was installed or updated on the PC, read from the Windows reliability records (updates, drivers, programs)
    /// and from the list of installed programs. Read-only, best effort: Windows does not record everything.
    /// </summary>
    public static class SystemChanges
    {
        /// <summary>Changes of the period, closest to its end first.</summary>
        public static List<SystemChange> Between(DateTime from, DateTime to)
        {
            var all = new List<SystemChange>();
            try { all.AddRange(FromReliability(from, to)); } catch (Exception ex) { Log.Warn(ex, "Win32_ReliabilityRecords"); }
            try { all.AddRange(FromUninstallList()); } catch (Exception ex) { Log.Warn(ex, "installed programs"); }
            return Pick(all, from, to);
        }

        internal static List<SystemChange> Pick(IEnumerable<SystemChange> all, DateTime from, DateTime to)
        {
            // The list of programs only gives a day: compare days, and keep the entry with a time when both exist.
            return all.Where(c => c.Date.Date >= from.Date && c.Date <= to && !IsNoise(c.Name))
                      .GroupBy(c => c.Date.Date.ToString("yyyyMMdd") + "|" + c.Name.Trim().ToLowerInvariant())
                      .Select(g => g.OrderByDescending(c => c.Date).First())
                      .OrderByDescending(c => c.Date).ToList();
        }

        /// <summary>Daily antivirus definitions, Store apps and shared runtimes would bury what matters.</summary>
        internal static bool IsNoise(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return true;
            return Regex.IsMatch(name, @"KB2267602|KB4052623|KB890830|KB5007651|^9[A-Z0-9]{11}-|Visual C\+\+|Security Intelligence|Microsoft Edge|WebView2|\.NET (Runtime|Host|Desktop|Core)|Windows Desktop Runtime", RegexOptions.IgnoreCase);
        }

        private static IEnumerable<SystemChange> FromReliability(DateTime from, DateTime to)
        {
            var list = new List<SystemChange>();
            string query = "SELECT TimeGenerated, SourceName, EventIdentifier, ProductName FROM Win32_ReliabilityRecords WHERE TimeGenerated >= '"
                + ManagementDateTimeConverter.ToDmtfDateTime(from.Date) + "' AND TimeGenerated <= '" + ManagementDateTimeConverter.ToDmtfDateTime(to) + "'";
            using (var searcher = Wmi.Searcher(new ManagementScope(@"root\cimv2"), new ObjectQuery(query)))
            using (var col = searcher.Get())
                foreach (ManagementObject mo in col)
                    using (mo)
                    {
                        string source = mo["SourceName"] as string ?? "", name = mo["ProductName"] as string;
                        long id = mo["EventIdentifier"] != null ? Convert.ToInt64(mo["EventIdentifier"], CultureInfo.InvariantCulture) & 0xFFFF : 0;
                        bool install = (source == "MsiInstaller" && (id == 1033 || id == 11707))
                                       || (source == "Microsoft-Windows-WindowsUpdateClient" && id == 19)
                                       || (source == "Microsoft-Windows-UserPnp" && (id == 20001 || id == 20003));
                        if (install && !string.IsNullOrWhiteSpace(name) && mo["TimeGenerated"] != null)
                            list.Add(new SystemChange { Date = ManagementDateTimeConverter.ToDateTime(mo["TimeGenerated"].ToString()), Name = name.Trim() });
                    }
            return list;
        }

        private static IEnumerable<SystemChange> FromUninstallList()
        {
            const string path = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
            var list = new List<SystemChange>();
            foreach (var root in new[] { new { Hive = RegistryHive.LocalMachine, View = RegistryView.Registry64 }, new { Hive = RegistryHive.LocalMachine, View = RegistryView.Registry32 }, new { Hive = RegistryHive.CurrentUser, View = RegistryView.Default } })
                using (var hive = RegistryKey.OpenBaseKey(root.Hive, root.View))
                using (var key = hive.OpenSubKey(path))
                {
                    if (key == null) continue;
                    foreach (string sub in key.GetSubKeyNames())
                        using (var k = key.OpenSubKey(sub))
                        {
                            if (k == null || Convert.ToString(k.GetValue("SystemComponent"), CultureInfo.InvariantCulture) == "1") continue;
                            string name = k.GetValue("DisplayName") as string;
                            DateTime day;
                            if (!string.IsNullOrWhiteSpace(name) && DateTime.TryParseExact(k.GetValue("InstallDate") as string, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day))
                                list.Add(new SystemChange { Date = day, Name = name.Trim() });
                        }
                }
            return list;
        }
    }
}
