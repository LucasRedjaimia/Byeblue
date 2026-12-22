using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Text;

namespace WinCrashDoctor
{
    /// <summary>
    /// What remains of the Optimise page and the stability test, removed after 7.1.0. Neither can be used any more,
    /// but a change an earlier version recorded in the journal (Windows settings, startup programs, items moved to the
    /// Recycle Bin) must stay undoable, and a test file left by an interrupted SSD test must not fill the drive for ever.
    /// The "engine.opt_*" texts stay in Locales for the same reason: journal entries refer to them by key.
    /// </summary>
    internal static class RetiredFeatures
    {
        private const string Cu = @"HKEY_CURRENT_USER\";
        private const string Lm = @"HKEY_LOCAL_MACHINE\";
        private const string StartupApproved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

        /// <summary>Exactly the keys the Optimise page wrote (settings, then startup approvals): no subkey, no sibling.</summary>
        private static readonly HashSet<string> Keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            Cu + @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager",
            Cu + @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced",
            Cu + @"Software\Microsoft\Windows\CurrentVersion\UserProfileEngagement",
            Cu + @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo",
            Cu + @"Software\Policies\Microsoft\Windows\Explorer",
            Cu + @"Software\Microsoft\Windows\CurrentVersion\Search",
            Cu + @"Software\Policies\Microsoft\Windows\WindowsCopilot",
            Lm + @"SOFTWARE\Policies\Microsoft\Windows\WindowsAI",
            Cu + @"Software\Policies\Microsoft\Windows\WindowsAI",
            Lm + @"SOFTWARE\Policies\Microsoft\Windows\DataCollection",
            Cu + @"Software\Microsoft\Windows\CurrentVersion\Privacy",
            Cu + @"Software\Microsoft\Siuf\Rules",
            Lm + @"SOFTWARE\Policies\Microsoft\Windows\System",
            Cu + @"Software\Microsoft\GameBar",
            Cu + @"Control Panel\Mouse",
            Lm + @"SOFTWARE\Microsoft\PolicyManager\default\NewsAndInterests\AllowNewsAndInterests",
            Lm + @"SOFTWARE\Policies\Microsoft\Dsh",
            Cu + StartupApproved + "Run",
            Cu + StartupApproved + "Run32",
            Cu + StartupApproved + "StartupFolder",
            Lm + StartupApproved + "Run",
            Lm + StartupApproved + "Run32",
            Lm + StartupApproved + "StartupFolder"
        };

        /// <summary>True for a key the journal may restore for a change made by the former Optimise page.</summary>
        public static bool IsRevertableKey(string keyPath) { return keyPath != null && Keys.Contains(keyPath); }

        // ==================== Recycle Bin (former Optimise › Storage) ====================

        /// <summary>
        /// Undo of a "recycle" record: puts the item back where it was. The record comes from a user-writable journal,
        /// so it is checked again: the $I file must be in this account's Recycle Bin on the item's drive, name that very
        /// path, and the place must be free. Null on success, else the reason.
        /// </summary>
        public static string RestoreRecycled(ChangeRecord c)
        {
            if (c == null || string.IsNullOrEmpty(c.FilePath) || string.IsNullOrEmpty(c.BackupPath)) return "incomplete record";
            string target, info;
            try { target = Path.GetFullPath(c.FilePath); info = Path.GetFullPath(c.BackupPath); }
            catch (Exception) { return "invalid path"; }
            string bin = BinFolder(target);
            if (bin == null || !string.Equals(Path.GetDirectoryName(info), bin, StringComparison.OrdinalIgnoreCase)) return "not in this account's Recycle Bin";
            string infoName = Path.GetFileName(info);
            if (!infoName.StartsWith("$I", StringComparison.OrdinalIgnoreCase)) return "not a Recycle Bin entry";
            if (!File.Exists(info)) return Localizer.S("space.no_longer_in_bin");
            if (!string.Equals(ReadInfo(info), target, StringComparison.OrdinalIgnoreCase)) return "Recycle Bin entry does not match";
            string data = Path.Combine(bin, "$R" + infoName.Substring(2));
            bool isDir = Directory.Exists(data);
            if (!isDir && !File.Exists(data)) return Localizer.S("space.no_longer_in_bin");
            if (File.Exists(target) || Directory.Exists(target)) return Localizer.S("space.restore_exists");
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            if (isDir) Directory.Move(data, target); else File.Move(data, target);
            try { File.Delete(info); } catch (Exception ex) { Log.Warn(ex, info); }
            return null;
        }

        /// <summary>This account's Recycle Bin folder on the drive of <paramref name="path"/>.</summary>
        internal static string BinFolder(string path)
        {
            try
            {
                string root = Path.GetPathRoot(Path.GetFullPath(path));
                string sid = WindowsIdentity.GetCurrent().User?.Value;
                if (string.IsNullOrEmpty(root) || sid == null) return null;
                return Path.Combine(root, "$Recycle.Bin", sid);
            }
            catch (Exception) { return null; }
        }

        /// <summary>The original path stored in a Recycle Bin $I file (Windows Vista+ formats 1 and 2), null when unreadable.</summary>
        internal static string ReadInfo(string infoFile)
        {
            try
            {
                byte[] b = File.ReadAllBytes(infoFile);
                if (b.Length < 24) return null;
                long version = BitConverter.ToInt64(b, 0);
                string s;
                if (version == 2 && b.Length >= 28)
                {
                    int chars = BitConverter.ToInt32(b, 24);
                    if (chars <= 0 || 28 + chars * 2 > b.Length) return null;
                    s = Encoding.Unicode.GetString(b, 28, chars * 2);
                }
                else if (version == 1 && b.Length >= 24 + 520) s = Encoding.Unicode.GetString(b, 24, 520);
                else return null;
                int nul = s.IndexOf('\0');
                return nul >= 0 ? s.Substring(0, nul) : s;
            }
            catch (Exception) { return null; }
        }

        // ==================== Leftovers of the former SSD test ====================

        private const string TestFilePrefix = "dumpfinder_stress_";
        private const string TestFolder = "DumpFinderTest";

        /// <summary>
        /// Deletes the test files (several GB) of an SSD test cut by a blue screen or a power loss:
        /// dumpfinder_stress_&lt;pid&gt;.bin in %TEMP%, or in X:\DumpFinderTest on another drive. Never throws.
        /// </summary>
        public static void SweepTestFiles()
        {
            SweepIn(Path.GetTempPath());
            try
            {
                foreach (DriveInfo d in DriveInfo.GetDrives())
                {
                    try
                    {
                        if (d.DriveType != DriveType.Fixed || !d.IsReady) continue;
                        string dir = Path.Combine(d.Name, TestFolder);
                        if (!Directory.Exists(dir)) continue;
                        SweepIn(dir);
                        if (!Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir);
                    }
                    catch (Exception ex) { Log.Warn(ex, d.Name); }
                }
            }
            catch (Exception ex) { Log.Warn(ex); }
        }

        private static void SweepIn(string dir)
        {
            try
            {
                foreach (string f in Directory.GetFiles(dir, TestFilePrefix + "*.bin"))
                {
                    try
                    {
                        // "*.bin" also matches ".bin?" (8.3 quirk): only touch exactly our file names.
                        string name = Path.GetFileName(f);
                        if (!name.StartsWith(TestFilePrefix, StringComparison.OrdinalIgnoreCase) || !name.EndsWith(".bin", StringComparison.OrdinalIgnoreCase)) continue;
                        int pid;
                        if (!int.TryParse(name.Substring(TestFilePrefix.Length, name.Length - TestFilePrefix.Length - 4), out pid)) continue;
                        File.Delete(f);
                        Log.Info("Removed leftover stress test file " + name);
                    }
                    catch (IOException) { }                 // in use by an older version still running a test
                    catch (UnauthorizedAccessException) { }
                    catch (Exception ex) { Log.Warn(ex); }
                }
            }
            catch (Exception ex) { Log.Warn(ex); }
        }
    }
}
