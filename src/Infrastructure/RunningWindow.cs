using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace WinCrashDoctor
{
    /// <summary>
    /// The Sentinel keeps Byeblue running in the notification area: opening the same exe again brings that window
    /// back instead of starting a second copy, which would show every notification twice.
    /// Another version, another file or the administrator copy is not concerned.
    /// </summary>
    internal static class RunningWindow
    {
        [DllImport("user32.dll")]
        private static extern bool AllowSetForegroundWindow(int processId);

        // Kept for the life of the process: the names disappear with it.
        private static EventWaitHandle _show, _shown;

        private static string Name(string kind)
        {
            string id = Elevation.ExePath.ToLowerInvariant() + "|" + UpdateChecker.CurrentVersionText + "|" + Elevation.IsAdministrator();
            using (var sha = SHA256.Create())
                return "Local\\Byeblue." + kind + "." + BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(id)), 0, 8).Replace("-", "");
        }

        private static string CommandFile
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DumpFinder", "open.txt"); }
        }

        /// <summary>True when this very copy already runs in the session.</summary>
        public static bool Exists()
        {
            try
            {
                EventWaitHandle h;
                if (!EventWaitHandle.TryOpenExisting(Name("Show"), out h)) return false;
                h.Dispose();
                return true;
            }
            catch (Exception ex) { Log.Warn(ex); return false; }
        }

        /// <summary>Asks the running copy to show its window, on a page if <paramref name="navCommand"/> is given. False when there is none, or when it does not answer.</summary>
        public static bool ShowExisting(string navCommand)
        {
            try
            {
                EventWaitHandle show, shown;
                if (!EventWaitHandle.TryOpenExisting(Name("Show"), out show)) return false;
                using (show)
                {
                    if (!EventWaitHandle.TryOpenExisting(Name("Shown"), out shown)) return false;
                    using (shown)
                    {
                        AllowSetForegroundWindow(-1); // the user just clicked here: pass that right on
                        shown.Reset();
                        if (navCommand != null) File.WriteAllText(CommandFile, navCommand, Encoding.UTF8);
                        show.Set();
                        return shown.WaitOne(5000);
                    }
                }
            }
            catch (Exception ex) { Log.Warn(ex); return false; }
        }

        /// <summary>Answers the later copies. <paramref name="show"/> must return once the window is up.</summary>
        public static void Listen(Action<string> show)
        {
            try
            {
                _shown = new EventWaitHandle(false, EventResetMode.AutoReset, Name("Shown"));
                _show = new EventWaitHandle(false, EventResetMode.AutoReset, Name("Show"));
                ThreadPool.RegisterWaitForSingleObject(_show, (state, timedOut) =>
                {
                    try
                    {
                        string cmd = null;
                        if (File.Exists(CommandFile))
                        {
                            cmd = File.ReadAllText(CommandFile, Encoding.UTF8);
                            File.Delete(CommandFile);
                        }
                        show(cmd);
                        _shown.Set();
                    }
                    catch (Exception ex) { Log.Warn(ex); }
                }, null, Timeout.Infinite, false);
            }
            catch (Exception ex) { Log.Warn(ex); }
        }
    }
}
