using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace WinCrashDoctor
{
    /// <summary>Sentinel 2.0: start with Windows in the tray, and a "you crashed while away" alert.</summary>
    public partial class MainWindow
    {
        private System.Windows.Controls.Primitives.ToggleButton _btnAutostart;
        private TextBlock _lblSetAutostartTitle, _lblSetAutostartDesc, _lblAutostartBroken;

        /// <summary>Logon start: no window, tray only, then a background check for a crash since last time.</summary>
        public async void StartInTray()
        {
            await Task.Delay(TimeSpan.FromSeconds(40)); // let the desktop settle after logon
            try
            {
                CrashEntry last = await FindCrashSinceLastTime();
                if (last != null && last.Category == CrashCategory.UnexpectedReboot)
                {
                    // Windows may write the blue screen report a little later: look once more before calling it a plain cut.
                    await Task.Delay(TimeSpan.FromSeconds(60));
                    last = await FindCrashSinceLastTime();
                }
                if (last != null) NotifyPcCrash(last);
            }
            catch (Exception ex) { Log.Error(ex, "Tray startup check"); }
        }

        /// <summary>Latest blue screen or unexpected shutdown neither seen in the window nor announced yet; null if none.</summary>
        private async Task<CrashEntry> FindCrashSinceLastTime()
        {
            // The window was opened meanwhile: it shows the results itself.
            if (_scanInProgress || _loadedOnce) return null;
            _scanInProgress = true;
            try
            {
                ScanResult res;
                try { res = await Task.Run(() => DiagnosticsEngine.RunScan(DateTime.Now.AddDays(-Stability.WindowDays))); }
                finally { _scanInProgress = false; }
                _lastResult = res;
                RenderScanResult(res);
                var fresh = History.PeekNewCrashes(_crashEntries.Where(c => (DateTime.Now - c.Time).TotalDays <= Stability.WindowDays).Select(c => c.Key));
                return PcCrashToAnnounce(_crashEntries, fresh, _appSettings == null ? 0 : _appSettings.LastCrashAlert);
            }
            finally { OnScanFinished(); } // a scan / relocalization requested while this one ran
        }

        internal static CrashEntry PcCrashToAnnounce(IEnumerable<CrashEntry> crashes, ICollection<string> unseen, long lastAlertUtcTicks)
        {
            return crashes
                .Where(c => c.Category == CrashCategory.BSOD || c.Category == CrashCategory.UnexpectedReboot)
                .Where(c => unseen.Contains(c.Key) && c.Time.ToUniversalTime().Ticks > lastAlertUtcTicks)
                .OrderByDescending(c => c.Time).FirstOrDefault();
        }

        private void NotifyPcCrash(CrashEntry crash)
        {
            if (_traySentinel == null || !_sentinelEnabled) return;
            DateTime today = DateTime.Now.Date;
            string when = crash.Time.Date == today
                ? Localizer.S("sentinel.today_at") + crash.Time.ToString("HH:mm")
                : crash.Time.Date == today.AddDays(-1)
                    ? Localizer.S("sentinel.yesterday_at") + crash.Time.ToString("HH:mm")
                    : crash.Time.ToString("g", Localizer.Culture);
            bool blue = crash.Category == CrashCategory.BSOD;
            string why = blue ? FirstSentence(CrashCatalog.PlainExplanation(crash), 170) : "";
            string cmd = "nav:crash:" + crash.Key;
            _traySentinel.Notify(
                Localizer.F(blue ? "sentinel.blue_screen_when" : "sentinel.unexpected_shutdown_when", when),
                (why.Length > 0 ? why + "\n" : "") + Localizer.S("sentinel.click_to_see_the_analysis"),
                cmd);
            if (_appSettings != null)
            {
                _appSettings.LastCrashAlert = DateTime.UtcNow.Ticks;
                Localizer.SaveFullSettings(_appSettings);
            }
        }

        /// <summary>First sentence of a text, for a notification (Windows cuts them at 255 characters).</summary>
        internal static string FirstSentence(string text, int max)
        {
            string t = (text ?? "").Trim();
            for (int i = 0; i < t.Length; i++)
            {
                bool end = t[i] == '\n' || t[i] == '。' || (t[i] == '.' && i + 1 < t.Length && char.IsWhiteSpace(t[i + 1]));
                if (end) { t = t.Substring(0, i + 1).Trim(); break; }
            }
            return t.Length <= max ? t : t.Substring(0, max - 1).TrimEnd() + "…";
        }

        // ==================== Settings row ====================
        private UIElement BuildAutostartRow()
        {
            _btnAutostart = CreateSwitch();
            _btnAutostart.Click += (s, e) => ToggleAutostart();
            var row = SettingRow(Glyph.Play, out _lblSetAutostartTitle, out _lblSetAutostartDesc, _btnAutostart, false);
            _lblAutostartBroken = AddStateLine(_lblSetAutostartDesc);
            return row;
        }

        private void ToggleAutostart()
        {
            bool target = !Autostart.IsEnabled;
            if (target && !_sentinelEnabled) ToggleSentinel(); // starting with Windows only makes sense with the Sentinel on
            bool ok = Autostart.IsEnabled == target || Autostart.Set(target);
            RefreshAutostartVisual();
            SetToast(!ok
                    ? Localizer.S("sentinel.could_not_change_automatic_start")
                    : target
                        ? Localizer.S("sentinel.dump_finder_will_start_with_windows")
                        : Localizer.S("sentinel.automatic_start_disabled"),
                ok ? "SuccessFg" : "WarnFg");
        }

        private void RefreshAutostartVisual()
        {
            if (_btnAutostart == null) return;
            bool on = Autostart.IsEnabled;
            _btnAutostart.IsChecked = on;
            _btnAutostart.Content = Localizer.S(on ? "sentinel.on" : "sentinel.off");
            _lblSetAutostartTitle.Text = Localizer.S("sentinel.start_with_windows");
            _lblSetAutostartDesc.Text = Localizer.S("sentinel.starts_the_sentinel_at_sign_in");
            SetStateLine(_lblAutostartBroken, Autostart.TargetMissing ? Localizer.S("sentinel.start_file_missing") : null, "WarnFg");
        }
    }
}
