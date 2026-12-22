using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;

namespace WinCrashDoctor
{
    public class TraySentinel : IDisposable
    {
        private NotifyIcon _notifyIcon;
        private EventLogWatcher _watcher, _appWatcher;
        /// <summary>Last notification per program (UI thread only).</summary>
        private readonly Dictionary<string, DateTime> _appAlerts = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private static readonly TimeSpan SameAppPause = TimeSpan.FromHours(1);
        private ToolStripMenuItem _miOpen;
        private ToolStripMenuItem _miScan;
        private ToolStripMenuItem _miExit;
        private readonly Action _onOpenRequested;
        private readonly Action _onRescanRequested;
        private readonly Action _onExitRequested;
        /// <summary>Runs an in-app "nav:" command (brings the window back first); null = just open the window.</summary>
        private readonly Action<string> _onNavigate;
        private ContextMenuStrip _menu;
        private DateTime _lastAlertTime = DateTime.MinValue;
        /// <summary>What a click on the current notification does (falls back to opening the window).</summary>
        private Action _pendingClick;
        private bool _minimizedHintShown;
        private volatile bool _disposed;
        /// <summary>UI thread dispatcher: NotifyIcon must only be touched from the thread that created it.</summary>
        private readonly System.Windows.Threading.Dispatcher _dispatcher;

        public bool IsEnabled { get; private set; }

        /// <summary>Something crashed and the PC keeps running. Called on a thread-pool thread, before any notification.</summary>
        public Action CrashSeen;

        /// <summary>Create on the UI thread (the dispatcher is captured here).</summary>
        public TraySentinel(Action onOpen, Action onRescan, Action onExit, Action<string> onNavigate = null)
        {
            _onOpenRequested = onOpen;
            _onRescanRequested = onRescan;
            _onExitRequested = onExit;
            _onNavigate = onNavigate;
            _dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
        }

        public void SetEnabled(bool enabled)
        {
            if (_disposed || enabled == IsEnabled) return;
            IsEnabled = enabled;

            if (enabled)
            {
                WindowsToast.Register();
                EnsureTrayCreated();
                _notifyIcon.Visible = true;
                StartEventWatcher();
            }
            else
            {
                StopEventWatcher();
                WindowsToast.Unregister();
                if (_notifyIcon != null)
                    _notifyIcon.Visible = false;
            }
        }

        public void RefreshMenuLocalization()
        {
            if (_miOpen == null) return;
            _miOpen.Text = Localizer.S("tray_sentinel.open_dump_finder");
            _miScan.Text = Localizer.S("tray_sentinel.rescan_system");
            _miExit.Text = Localizer.S("tray_sentinel.quit");
            if (_notifyIcon != null)
                _notifyIcon.Text = "Byeblue — " + Localizer.S("tray_sentinel.sentinel_active");
        }

        /// <summary>
        /// A Windows notification, or the balloon of the tray icon when Windows refuses it.
        /// A click runs <paramref name="navCommand"/> (null: just opens the window).
        /// </summary>
        public void Notify(string title, string message, string navCommand)
        {
            if (_disposed || _notifyIcon == null || !_notifyIcon.Visible) return;
            Log.Info("Notification: " + title);
            if (WindowsToast.Show(title, message, navCommand)) return;
            _pendingClick = navCommand == null || _onNavigate == null ? (Action)null : () => _onNavigate(navCommand);
            _notifyIcon.ShowBalloonTip(8000, title, message, ToolTipIcon.Warning);
        }

        public void ShowMinimizedHintOnce()
        {
            if (_disposed || _minimizedHintShown || _notifyIcon == null || !_notifyIcon.Visible) return;
            _minimizedHintShown = true;
            _pendingClick = null;
            _notifyIcon.ShowBalloonTip(
                2800,
                "Byeblue",
                Localizer.S("tray_sentinel.sentinel_active_in_the_background_0"),
                ToolTipIcon.Info);
        }

        private void EnsureTrayCreated()
        {
            if (_notifyIcon != null) return;

            Icon appIcon = SystemIcons.Shield;
            try
            {
                string exe = Assembly.GetExecutingAssembly().Location;
                Icon extracted = Icon.ExtractAssociatedIcon(exe);
                if (extracted != null) appIcon = extracted;
            }
            catch (Exception ex) { Log.Warn(ex); }

            ContextMenuStrip menu = new ContextMenuStrip();
            _menu = menu;
            _miOpen = new ToolStripMenuItem();
            _miOpen.Font = new Font(_miOpen.Font, FontStyle.Bold);
            _miOpen.Click += (s, e) => { if (_onOpenRequested != null) _onOpenRequested(); };

            _miScan = new ToolStripMenuItem();
            _miScan.Click += (s, e) => { if (_onRescanRequested != null) _onRescanRequested(); };

            _miExit = new ToolStripMenuItem();
            _miExit.Click += (s, e) => { if (_onExitRequested != null) _onExitRequested(); };

            menu.Items.Add(_miOpen);
            menu.Items.Add(_miScan);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(_miExit);

            _notifyIcon = new NotifyIcon
            {
                Icon = appIcon,
                ContextMenuStrip = menu,
                Visible = false
            };
            _notifyIcon.DoubleClick += (s, e) => { if (_onOpenRequested != null) _onOpenRequested(); };
            _notifyIcon.BalloonTipClicked += (s, e) =>
            {
                // Kept after the banner is gone: the notification can still be clicked in the notification centre.
                var a = _pendingClick ?? _onOpenRequested;
                _pendingClick = null;
                if (a != null) a();
            };

            RefreshMenuLocalization();
        }

        /// <summary>Live System-log events the sentinel alerts on.</summary>
        public enum LiveAlert { None, Gpu, Whea, Nvme, Commit }

        /// <summary>Which alert a watched System event raises (None = no alert).</summary>
        internal static LiveAlert Classify(string provider, int id)
        {
            string prov = provider ?? "";
            if (prov.IndexOf("nvlddmkm", StringComparison.OrdinalIgnoreCase) >= 0 ||
                prov.IndexOf("amdwddmg", StringComparison.OrdinalIgnoreCase) >= 0 ||
                prov.IndexOf("amdkmdag", StringComparison.OrdinalIgnoreCase) >= 0 ||
                (prov.Equals("Display", StringComparison.OrdinalIgnoreCase) && id == 4101))
                return LiveAlert.Gpu;
            if (prov.IndexOf("WHEA", StringComparison.OrdinalIgnoreCase) >= 0) return LiveAlert.Whea;
            if (prov.IndexOf("stornvme", StringComparison.OrdinalIgnoreCase) >= 0) return LiveAlert.Nvme;
            if (id == 2004) return LiveAlert.Commit;
            return LiveAlert.None;
        }

        /// <summary>Where a click on the alert leads; the alert texts promise exactly this.</summary>
        internal static string NavCommandFor(LiveAlert kind)
        {
            switch (kind)
            {
                case LiveAlert.Gpu: return "nav:fixes:mpo";              // display driver timeout -> multiplane overlay
                case LiveAlert.Nvme:                                     // controller reset -> HMB on the SSDs it concerns, else link power
                    return Detection.NvmeDrives.HmbIssueApplies ? "nav:fixes:nvme_hmb" : "nav:fixes:pcie_aspm";
                case LiveAlert.Commit: return "nav:fixes:pagefile_auto"; // commit exhaustion -> pagefile fix
                case LiveAlert.Whea: return "nav:hardware";              // hardware error -> Hardware page
                default: return null;
            }
        }

        /// <summary>Click action of a live alert (null: the click just opens the window).</summary>
        internal Action ClickActionFor(LiveAlert kind)
        {
            string cmd = NavCommandFor(kind);
            if (cmd == null || _onNavigate == null) return null;
            return () => _onNavigate(cmd);
        }

        private void StartEventWatcher()
        {
            StopEventWatcher();
            try
            {
                string xpath = "*[System[(EventID=4101 or EventID=153 or EventID=14 or EventID=13 or EventID=17 or EventID=18 or EventID=19 or EventID=129 or EventID=2004)]]";
                EventLogQuery q = new EventLogQuery("System", PathType.LogName, xpath);
                _watcher = new EventLogWatcher(q);
                _watcher.EventRecordWritten += OnSystemEventWritten;
                _watcher.Enabled = true;
            }
            catch (Exception ex) { Log.Warn(ex); }
            try
            {
                _appWatcher = new EventLogWatcher(new EventLogQuery("Application", PathType.LogName, DiagnosticsEngine.AppCrashQuery));
                _appWatcher.EventRecordWritten += OnAppCrashWritten;
                _appWatcher.Enabled = true;
            }
            catch (Exception ex) { Log.Warn(ex, "Application log watch"); }
        }

        private void StopEventWatcher()
        {
            foreach (EventLogWatcher w in new[] { _watcher, _appWatcher })
            {
                if (w == null) continue;
                try
                {
                    w.Enabled = false;
                    w.Dispose();
                }
                catch (Exception ex) { Log.Warn(ex); }
            }
            _watcher = _appWatcher = null;
        }

        /// <summary>A program crashed or froze (thread-pool thread).</summary>
        private void OnAppCrashWritten(object sender, EventRecordWrittenEventArgs e)
        {
            try
            {
                if (_disposed || e.EventRecord == null) return;
                CrashEventItem crash;
                using (e.EventRecord) crash = DiagnosticsEngine.ReadAppCrash(e.EventRecord, false);
                if (crash == null) return;
                if (CrashSeen != null) CrashSeen();
                _dispatcher.BeginInvoke(new Action(() => ShowAppCrash(crash)));
            }
            catch (Exception ex) { Log.Warn(ex); }
        }

        /// <summary>UI thread. A click opens that crash.</summary>
        private void ShowAppCrash(CrashEventItem crash)
        {
            if (_disposed || !IsEnabled || !TakeAppTurn(_appAlerts, crash.Source, DateTime.UtcNow)) return;
            string cmd = "nav:crash:" + new CrashEntry { Event = crash }.Key;
            Notify(
                Localizer.F(crash.CodeOrId.StartsWith("Hang", StringComparison.Ordinal) ? "sentinel.app_froze" : "sentinel.app_crashed", crash.Source),
                Localizer.S("sentinel.click_to_see_the_analysis"),
                cmd);
        }

        /// <summary>One notification per program and per hour: a program that crashes in a loop must not flood the user.</summary>
        internal static bool TakeAppTurn(Dictionary<string, DateTime> last, string app, DateTime nowUtc)
        {
            DateTime before;
            if (last.TryGetValue(app ?? "", out before) && nowUtc - before < SameAppPause) return false;
            last[app ?? ""] = nowUtc;
            return true;
        }

        private void OnSystemEventWritten(object sender, EventRecordWrittenEventArgs e)
        {
            // Runs on an EventLogWatcher thread-pool thread: only read the record here, then
            // marshal the NotifyIcon work to the UI dispatcher.
            try
            {
                if (_disposed || e.EventRecord == null) return;

                string prov = e.EventRecord.ProviderName ?? "";
                int id = e.EventRecord.Id;

                string title = "";
                string msg = "";
                LiveAlert kind = Classify(prov, id);
                if (kind != LiveAlert.None && kind != LiveAlert.Whea && CrashSeen != null) CrashSeen(); // corrected hardware errors can come by the hundreds

                switch (kind)
                {
                    case LiveAlert.Gpu:
                        title = Localizer.F("tray_sentinel.gpu_fault_detected", prov);
                        msg = Localizer.F("tray_sentinel.your_graphics_driver_just_experienced_a", id);
                        break;
                    case LiveAlert.Whea:
                        title = Localizer.F("tray_sentinel.whea_hardware_error_id", id);
                        msg = Localizer.S("tray_sentinel.live_cpu_or_pcie_hardware_error");
                        break;
                    case LiveAlert.Nvme:
                        title = Localizer.F("tray_sentinel.nvme_ssd_timeout_stornvme", id);
                        msg = Localizer.S("tray_sentinel.your_nvme_ssd_controller_just_reset");
                        break;
                    case LiveAlert.Commit:
                        title = Localizer.S("tray_sentinel.virtual_memory_exhaustion");
                        msg = Localizer.S("tray_sentinel.windows_ran_low_on_commit_memory");
                        break;
                }

                if (!string.IsNullOrEmpty(title))
                {
                    string t = title, m = msg;
                    _dispatcher.BeginInvoke(new Action(() => ShowAlert(t, m, kind)));
                }
            }
            catch (Exception ex) { Log.Warn(ex); }
        }

        /// <summary>UI thread: throttled live alert balloon; a click runs that alert's navigation.</summary>
        private void ShowAlert(string title, string msg, LiveAlert kind)
        {
            try
            {
                if (_disposed || _notifyIcon == null || !_notifyIcon.Visible) return;
                if ((DateTime.Now - _lastAlertTime).TotalSeconds < 6) return;
                _lastAlertTime = DateTime.Now;
                Notify(title, msg, NavCommandFor(kind));
            }
            catch (Exception ex) { Log.Warn(ex); }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            StopEventWatcher();
            _pendingClick = null;
            if (_notifyIcon != null)
            {
                try
                {
                    _notifyIcon.Visible = false;
                    _notifyIcon.ContextMenuStrip = null;
                    _notifyIcon.Dispose();
                }
                catch (Exception ex) { Log.Warn(ex); }
                _notifyIcon = null;
            }
            if (_menu != null)
            {
                try { _menu.Dispose(); }
                catch (Exception ex) { Log.Warn(ex); }
                _menu = null;
            }
        }
    }
}
