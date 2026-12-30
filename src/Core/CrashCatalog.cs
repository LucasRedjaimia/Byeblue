using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace WinCrashDoctor
{
    /// <summary>
    /// One crash as the user sees it: a Windows event, the .dmp file written for it, or both.
    /// </summary>
    public class CrashEntry
    {
        public CrashEventItem Event { get; set; }
        public MinidumpReportItem Dump { get; set; }

        public DateTime Time
        {
            get { return Event != null ? Event.Timestamp : (Dump != null ? Dump.CrashTime : DateTime.MinValue); }
        }

        public CrashCategory Category
        {
            get
            {
                if (Event != null) return Event.Category;
                if (Dump != null && Dump.DumpType != null && Dump.DumpType.IndexOf("Kernel", StringComparison.OrdinalIgnoreCase) >= 0)
                    return CrashCategory.BSOD;
                return CrashCategory.AppCrash;
            }
        }

        public string Title
        {
            get
            {
                // The Windows event names a module too: WinDbg's answer replaces it here as everywhere else.
                if (Event != null && Event.Category == CrashCategory.AppCrash && Dump != null && Dump.FromWinDbg && Dump.ProvenModule().Length > 0)
                    return Localizer.F("engine.diagnostics_engine.app_crash_title", Event.Source, Dump.ProvenModule());
                if (Event != null) return Localizer.T(Event.SummaryFr, Event.SummaryEn);
                if (Dump == null) return "";
                if (CrashCatalog.IsKernel(Dump)) return Localizer.CategoryName(CrashCategory.BSOD); // "System" says nothing to the reader
                string who = !string.IsNullOrEmpty(Dump.ProcessName) ? Dump.ProcessName : Dump.FileName;
                return Localizer.S("crash_catalog.crash_dump") + who;
            }
        }

        /// <summary>Short technical line: code · module designated by the dump (never a mere lead).</summary>
        public string TechLine
        {
            get
            {
                var parts = new List<string>();
                if (Event != null && !string.IsNullOrEmpty(Event.CodeOrId)) parts.Add(Event.CodeOrId);
                else if (Dump != null && !string.IsNullOrEmpty(Dump.BugCheckOrException)) parts.Add(Dump.BugCheckOrException);
                if (Dump != null && Dump.ProvenModule().Length > 0) parts.Add(Dump.ProvenModule());
                else if (Event != null && !string.IsNullOrEmpty(Event.Source)) parts.Add(Event.Source);
                return string.Join(" · ", parts);
            }
        }

        internal const string HangCode = "Hang 1002";

        /// <summary>Title that reads at a glance: the program's name for an application crash, else <see cref="Title"/>.</summary>
        public string ShortTitle
        {
            get
            {
                if (Category != CrashCategory.AppCrash) return Title;
                if (Event != null && !string.IsNullOrEmpty(Event.Source)) return Event.Source;
                if (Dump == null) return Title;
                return !string.IsNullOrEmpty(Dump.ProcessName) ? Dump.ProcessName : Dump.FileName;
            }
        }

        /// <summary>What goes under <see cref="ShortTitle"/>: module · code, or "stopped responding" for a freeze.</summary>
        public string ShortDetail
        {
            get
            {
                if (Category != CrashCategory.AppCrash) return TechLine;
                if (Event != null && Event.CodeOrId == HangCode) return Localizer.S("crashes.stopped_responding");
                var parts = new List<string>();
                string module = Dump != null && Dump.ProvenModule().Length > 0 ? Dump.ProvenModule() : Event != null ? Event.Module : "";
                if (!string.IsNullOrEmpty(module)) parts.Add(module);
                string code = Event != null ? ExceptionCode(Event.CodeOrId) : Dump != null ? Dump.BugCheckOrException : "";
                if (!string.IsNullOrEmpty(code)) parts.Add(code);
                return string.Join(" · ", parts);
            }
        }

        /// <summary>"Crash c0000005" (Windows event) → "0xC0000005", as the dump analysis writes it.</summary>
        private static string ExceptionCode(string codeOrId)
        {
            string s = (codeOrId ?? "").Replace("Crash ", "").Trim();
            if (s == "1000") return ""; // the event's own number: Windows gave no exception code
            if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) s = s.Substring(2);
            uint n;
            return uint.TryParse(s, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out n) ? "0x" + n.ToString("X8") : s;
        }

        /// <summary>The same for crashes that read the same: the list shows them as one row with a count.</summary>
        public string GroupKey
        {
            get { return (Category + "|" + ShortTitle + "|" + ShortDetail).ToLowerInvariant(); }
        }

        public string Key
        {
            get
            {
                // UTC: a time zone or daylight-saving change must not turn every known crash into a "new" one.
                // History migrates the former local-time keys ("ev|…") when it reads the seen list.
                if (Event != null) return "evu|" + Event.Timestamp.ToUniversalTime().Ticks + "|" + Event.CodeOrId;
                return "dmp|" + (Dump != null ? Dump.FullPath : "");
            }
        }
    }

    public static class CrashCatalog
    {
        /// <summary>
        /// Merges events and dump files. A dump is linked to an event when the event text names the
        /// file (Event 1001 does), otherwise when it was written shortly before the event was logged AND it is about
        /// the same thing: same stop code for a blue screen, same program for an application crash.
        /// Dumps without an event become entries of their own.
        /// </summary>
        public static List<CrashEntry> Build(ScanResult res)
        {
            var entries = new List<CrashEntry>();
            if (res == null) return entries;

            var dumps = res.Minidumps != null ? res.Minidumps.ToList() : new List<MinidumpReportItem>();
            var used = new HashSet<MinidumpReportItem>();

            foreach (var ev in res.Events ?? new List<CrashEventItem>())
            {
                var entry = new CrashEntry { Event = ev };
                string text = Localizer.RenderEn(ev.DetailsEn ?? ev.DetailsFr ?? "");

                MinidumpReportItem match = dumps.FirstOrDefault(d => !used.Contains(d)
                    && !string.IsNullOrEmpty(d.FileName)
                    && text.IndexOf(d.FileName, StringComparison.OrdinalIgnoreCase) >= 0);

                // (Browser events are made from the dump file itself and always name it.)
                if (match == null && (ev.Category == CrashCategory.BSOD || ev.Category == CrashCategory.AppCrash))
                {
                    bool kernel = ev.Category == CrashCategory.BSOD;
                    match = dumps
                        .Where(d => !used.Contains(d) && IsKernel(d) == kernel && (kernel ? SameStop(ev, d) : SameProgram(ev, d)))
                        .Where(d => (ev.Timestamp - d.CrashTime).TotalMinutes >= -5 && (ev.Timestamp - d.CrashTime).TotalMinutes <= 45)
                        .OrderBy(d => Math.Abs((ev.Timestamp - d.CrashTime).TotalMinutes))
                        .FirstOrDefault();
                }

                if (match != null)
                {
                    entry.Dump = match;
                    used.Add(match);
                }
                entries.Add(entry);
            }

            foreach (var d in dumps.Where(d => !used.Contains(d)))
                entries.Add(new CrashEntry { Dump = d });

            return entries.OrderByDescending(e => e.Time).ToList();
        }

        /// <summary>Blue screen dump written by this PC (a .dmp opened by hand may come from another one) in the scanned period.</summary>
        public static bool IsOwnBlueScreen(MinidumpReportItem d, DateTime? since)
        {
            return IsKernel(d)
                   && (d.FullPath ?? "").StartsWith(MinidumpAnalyzer.KernelDumpFolder + "\\", StringComparison.OrdinalIgnoreCase)
                   && (!since.HasValue || d.CrashTime >= since.Value);
        }

        /// <summary>
        /// One item per blue screen known only from its dump. Windows logs a blue screen at the next start, which can be
        /// hours later: an event left without a dump that follows within a day is taken as the same crash, not a second one.
        /// </summary>
        public static List<CrashEventItem> BlueScreensWithoutEvent(ScanResult res)
        {
            var entries = Build(res);
            var free = entries.Where(e => e.Event != null && e.Dump == null
                && (e.Category == CrashCategory.BSOD || e.Category == CrashCategory.UnexpectedReboot)).Select(e => e.Event).ToList();
            var list = new List<CrashEventItem>();
            foreach (var d in entries.Where(e => e.Event == null && IsOwnBlueScreen(e.Dump, res.FilterStartTime)).Select(e => e.Dump).OrderBy(d => d.CrashTime))
            {
                var same = free.Where(ev => SameStop(ev, d) && ev.Timestamp >= d.CrashTime.AddMinutes(-5) && ev.Timestamp <= d.CrashTime.AddDays(1))
                               .OrderBy(ev => ev.Timestamp).FirstOrDefault();
                if (same != null) { free.Remove(same); continue; }
                string code = !string.IsNullOrEmpty(d.BugCheckOrException) ? d.BugCheckOrException : "0x" + d.BugCheckCode.ToString("X8");
                list.Add(new CrashEventItem
                {
                    Timestamp = d.CrashTime, Category = CrashCategory.BSOD, Source = d.FileName, CodeOrId = code,
                    SummaryFr = code, SummaryEn = code, DetailsFr = "", DetailsEn = ""
                });
            }
            return list;
        }

        private static bool SameStop(CrashEventItem ev, MinidumpReportItem d)
        {
            uint a = StopCode(ev) & ~0x10000000u, b = d.BugCheckCode & ~0x10000000u;
            return a == 0 || b == 0 || a == b;
        }

        /// <summary>The event's source is the program's file name; a WER dump is named "program.exe.PID.dmp".</summary>
        private static bool SameProgram(CrashEventItem ev, MinidumpReportItem d)
        {
            string app = Path.GetFileName((ev.Source ?? "").Trim());
            if (app.Length == 0) return false;
            return string.Equals(app, d.ProcessName, StringComparison.OrdinalIgnoreCase)
                   || (d.FileName ?? "").StartsWith(app + ".", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Label of the module line: "Faulting module" only when the dump designates it.</summary>
        public static string ModuleLabel(MinidumpReportItem d)
        {
            return Localizer.S(d.Certainty == CulpritCertainty.Lead ? "crash_catalog.possible_lead" : "crashes.faulting_module");
        }

        public static string ModuleValue(MinidumpReportItem d)
        {
            return string.IsNullOrEmpty(d.PrimaryCulpritModule) ? Localizer.S("crash_catalog.not_identified") : d.PrimaryCulpritModule;
        }

        /// <summary>English one-liner for forums and AI clients: the certainty travels with the name.</summary>
        public static string ModuleLineEn(MinidumpReportItem d)
        {
            if (d.FromWinDbg)
            {
                string line = d.ProvenModule().Length > 0 ? "Faulting module (named by WinDbg !analyze): " + d.PrimaryCulpritModule : "Faulting module: WinDbg !analyze names no driver";
                return line + (d.WinDbgDisagrees ? " (Byeblue's own reading was different)" : "");
            }
            switch (string.IsNullOrEmpty(d.PrimaryCulpritModule) ? CulpritCertainty.Unknown : d.Certainty)
            {
                case CulpritCertainty.Proven: return "Faulting module (the faulting address is inside it): " + d.PrimaryCulpritModule;
                case CulpritCertainty.Lead: return "Possible lead, NOT proven: " + d.PrimaryCulpritModule;
                default: return "Faulting module: not identified by the dump";
            }
        }

        public static bool IsKernel(MinidumpReportItem d)
        {
            return d != null && d.DumpType != null && d.DumpType.IndexOf("Kernel", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>Stop code of the crash, from the decoded dump or the event's code (0 when unknown).</summary>
        public static uint StopCode(CrashEntry e)
        {
            if (e.Dump != null && e.Dump.BugCheckCode != 0) return e.Dump.BugCheckCode;
            return StopCode(e.Event);
        }

        internal static uint StopCode(CrashEventItem ev)
        {
            return ev == null || ev.Category != CrashCategory.BSOD ? 0 : ParseStopCode(ev.CodeOrId);
        }

        /// <summary>First 0x… number of a text, 0 when there is none.</summary>
        internal static uint ParseStopCode(string text)
        {
            var m = System.Text.RegularExpressions.Regex.Match(text ?? "", @"0x([0-9A-Fa-f]{1,8})");
            uint code;
            return m.Success && uint.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.HexNumber, null, out code) ? code : 0;
        }

        /// <summary>VIDEO_TDR_FAILURE, VIDEO_TDR_TIMEOUT_DETECTED, VIDEO_DXGKRNL_FATAL_ERROR, VIDEO_ENGINE_TIMEOUT_DETECTED.</summary>
        private static readonly HashSet<uint> GpuStopCodes = new HashSet<uint> { 0x116, 0x117, 0x113, 0x119, 0x141 };
        /// <summary>Blue screen whose stop code comes from the graphics card or its driver.</summary>
        public static bool IsGpuBlueScreen(CrashEventItem ev) { return GpuStopCodes.Contains(StopCode(ev)); }
        /// <summary>KERNEL_DATA_INPAGE_ERROR, KERNEL_STACK_INPAGE_ERROR, CRITICAL_OBJECT_TERMINATION, UNEXPECTED_STORE_EXCEPTION.</summary>
        private static readonly HashSet<uint> StorageStopCodes = new HashSet<uint> { 0x7A, 0x77, 0xF4, 0x154 };

        /// <summary>Network drivers whose power saving the "nic_powersave" fix controls.</summary>
        private static bool IsNetworkDriver(string module)
        {
            return new[] { "rt25cx", "rtcx21", "rt640", "rt68cx", "rtwlan", "rtwlane", "mtkwl", "netwtw", "e2f", "e1d", "e2k", "ndis.sys", "netadapter" }.Any(module.StartsWith);
        }

        /// <summary>stornvme event 129: Windows reset an NVMe drive that had stopped answering.</summary>
        public static bool IsNvmeReset(CrashEventItem ev)
        {
            return ev != null && string.Equals(ev.CodeOrId, "stornvme 129", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsGraphicsDriver(string module)
        {
            return new[] { "nvlddmkm", "amdkmdag", "atikmdag", "igdkmd", "dxgkrnl" }.Any(module.Contains);
        }

        /// <summary>Blue screen that comes from the graphics card or its driver: stop code, or module named by the dump.</summary>
        public static bool IsGpuCrash(CrashEntry e)
        {
            return GpuStopCodes.Contains(StopCode(e) & ~0x10000000u) || (e.Dump != null && IsGraphicsDriver(e.Dump.ProvenModule().ToLowerInvariant()));
        }

        /// <summary>Fix ids most likely to address this crash, best first.</summary>
        public static List<string> RelatedFixIds(CrashEntry e)
        {
            var ids = new List<string>();
            var bc = BugCheckCatalog.Get(StopCode(e));
            if (bc != null) ids.AddRange(bc.FixIds);
            // Compare the numeric stop code, not substrings of its text: "0x000000ef" never contained "0xef",
            // and "50" / "1a" also matched unrelated codes such as 0x150 or 0x11A.
            uint stop = StopCode(e);
            string module = (e.Dump != null ? e.Dump.ProvenModule() : "").ToLowerInvariant();
            bool gpuCode = GpuStopCodes.Contains(stop) || IsGraphicsDriver(module);
            bool storageCode = StorageStopCodes.Contains(stop) || module.Contains("stornvme") || module.Contains("storport");

            switch (e.Category)
            {
                case CrashCategory.GpuDriver:
                    ids.AddRange(new[] { "mpo", "tdr", "wu_driver_lock", "amd_ulps", "hags", "shader_cache" });
                    break;
                case CrashCategory.BSOD:
                    if (gpuCode) ids.AddRange(new[] { "mpo", "tdr", "wu_driver_lock", "amd_ulps", "hags" });
                    else if (storageCode) ids.AddRange(new[] { "nvme_hmb", "pcie_aspm" });
                    else if (IsNetworkDriver(module)) ids.Insert(0, "nic_powersave");
                    // PCIe link power saving can only matter when the hardware error comes from that link (parameter 1 = 4).
                    if (stop == 0x124 && e.Dump != null && e.Dump.BugCheckParameters != null && e.Dump.BugCheckParameters.FirstOrDefault() == "0x4")
                        ids.Add("pcie_aspm");
                    break;
                case CrashCategory.UnexpectedReboot:
                    // A power cut or a held button says nothing about Windows settings; a failed sleep does.
                    if (e.Event != null && e.Event.DuringSleep) ids.AddRange(new[] { "fast_startup", "pcie_aspm", "usb_suspend" });
                    break;
                case CrashCategory.StorageNvme:
                    // These two only concern an NVMe drive that stops answering, not a bad sector or a damaged file system.
                    if (IsNvmeReset(e.Event)) ids.AddRange(new[] { "nvme_hmb", "pcie_aspm" });
                    break;
                case CrashCategory.HardwareWhea:
                    // Same category, different findings: no Windows setting repairs a processor, memory or TPM error.
                    string code = e.Event != null ? e.Event.CodeOrId : "";
                    if (code == "NDIS 10400") ids.Add("nic_powersave");
                    else if (code == "WHEA 17") ids.Add("pcie_aspm");
                    break;
                case CrashCategory.MemoryExhaustion:
                    ids.AddRange(new[] { "pagefile_auto" });
                    break;
                case CrashCategory.BrowserGpu:
                    ids.AddRange(new[] { "chrome_graphite", "edge_graphite", "mpo", "discord_hwaccel" });
                    break;
                case CrashCategory.AppCrash:
                    if (gpuCode) ids.AddRange(new[] { "mpo", "tdr" });
                    break;
            }
            return ids.Distinct().ToList();
        }

        /// <summary>Plain-language explanation: the dump decoder's text when present, else the event details.</summary>
        public static string PlainExplanation(CrashEntry e)
        {
            if (e.Dump != null)
            {
                string s = Localizer.T(e.Dump.HumanExplanationFr, e.Dump.HumanExplanationEn);
                if (!string.IsNullOrWhiteSpace(s)) return s.Trim();
            }
            var bc = BugCheckCatalog.Get(StopCode(e));
            if (bc != null && bc.ExplanationFr != null) return Localizer.T(bc.ExplanationFr, bc.ExplanationEn);
            if (e.Event != null)
            {
                string d = Localizer.T(e.Event.DetailsFr, e.Event.DetailsEn) ?? "";
                // Event details often append the raw Windows message after a blank line: keep the human part.
                int cut = d.IndexOf("\n\n", StringComparison.Ordinal);
                if (cut < 0) cut = d.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                return (cut > 40 ? d.Substring(0, cut) : d).Trim();
            }
            return "";
        }

        /// <summary>Markdown summary ready to paste on Reddit / vendor forums.</summary>
        public static string ForumMarkdown(CrashEntry e, ScanResult res)
        {
            var sb = new StringBuilder();
            sb.AppendLine("**" + e.Title + "**");
            sb.AppendLine();
            sb.AppendLine("- When: " + e.Time.ToString("yyyy-MM-dd HH:mm"));
            if (e.Event != null) sb.AppendLine("- Event: `" + e.Event.Source + " / " + e.Event.CodeOrId + "`");
            if (e.Dump != null)
            {
                sb.AppendLine("- Dump: `" + e.Dump.FileName + "` (" + e.Dump.DumpType + ")");
                if (!string.IsNullOrEmpty(e.Dump.BugCheckOrException)) sb.AppendLine("- Bugcheck / exception: `" + e.Dump.BugCheckOrException + "`");
                sb.AppendLine("- " + ModuleLineEn(e.Dump));
                if (e.Dump.BugCheckParameters != null) sb.AppendLine("- Parameters: `" + string.Join(", ", e.Dump.BugCheckParameters) + "`");
                if (e.Dump.StackModules != null && e.Dump.StackModules.Count > 0) sb.AppendLine("- Drivers on stack: `" + string.Join(" -> ", e.Dump.StackModules) + "`");
                var deepF = DeepAnalyzer.Cached(e.Dump);
                if (deepF != null && deepF.Ok)
                {
                    sb.AppendLine("- WinDbg bucket: `" + deepF.BucketId + "`");
                    if (deepF.StackFrames != null && deepF.StackFrames.Count > 0)
                    {
                        sb.AppendLine();
                        sb.AppendLine("```");
                        foreach (var fr in deepF.StackFrames.Take(10)) sb.AppendLine(fr);
                        sb.AppendLine("```");
                    }
                }
            }
            if (res != null && res.Hardware != null)
            {
                var hw = res.Hardware;
                sb.AppendLine();
                sb.AppendLine("**System**");
                sb.AppendLine("- CPU: " + hw.CpuName);
                sb.AppendLine("- GPU: " + hw.GpuName + " (driver " + hw.GpuDriver + ")");
                if (!string.IsNullOrEmpty(hw.BoardName)) sb.AppendLine("- Board: " + hw.BoardName);
                if (!string.IsNullOrEmpty(hw.OsVersion)) sb.AppendLine("- OS: " + hw.OsVersion);
            }
            if (res != null && res.Events != null)
            {
                int same = res.Events.Count(x => e.Event != null && x.CodeOrId == e.Event.CodeOrId);
                if (same > 1) sb.AppendLine("- Same error seen " + same + " times in the scanned period");
            }
            // A dump alone can mislead: leave room for the context that helpers always ask for.
            sb.AppendLine();
            sb.AppendLine("**What I was doing when it crashed:** _(gaming, idle, waking from sleep, after an update or a hardware change…)_");
            if (e.Dump != null) sb.AppendLine("**Dump file:** _(attach `" + e.Dump.FileName + "` here)_");
            sb.AppendLine();
            sb.AppendLine("_Generated by Byeblue_");
            return sb.ToString();
        }

        /// <summary>Question appended to the structured system prompt to focus the AI on one crash.</summary>
        public static string AiFocusQuestion(CrashEntry e)
        {
            var sb = new StringBuilder();
            sb.Append(Localizer.S("crash_catalog.focus_on_this_specific_crash_explain"));
            sb.Append("Crash: ").Append(e.Title).Append(" @ ").Append(e.Time.ToString("yyyy-MM-dd HH:mm")).Append(". ");
            if (e.Event != null) sb.Append("Event ").Append(e.Event.Source).Append(" / ").Append(e.Event.CodeOrId).Append(". ").Append(Localizer.RenderEn(e.Event.DetailsEn)).Append(" ");
            if (e.Dump != null)
            {
                sb.Append("Dump ").Append(e.Dump.FileName).Append(" (").Append(e.Dump.DumpType).Append("), code ")
                  .Append(e.Dump.BugCheckOrException).Append(". ").Append(ModuleLineEn(e.Dump))
                  .Append(". Other modules present: ").Append(e.Dump.RelatedModules).Append(".");
                if (e.Dump.StackModules != null && e.Dump.StackModules.Count > 0)
                    sb.Append(" Drivers on the raw stack: ").Append(string.Join(" -> ", e.Dump.StackModules)).Append(".");
                if (e.Dump.BugCheckParameters != null) sb.Append(" Parameters: ").Append(string.Join(", ", e.Dump.BugCheckParameters)).Append(".");
                var deep = DeepAnalyzer.Cached(e.Dump);
                if (deep != null && deep.Ok)
                    sb.Append(" WinDbg !analyze: bucket ").Append(deep.BucketId).Append(", symbol ").Append(deep.SymbolName)
                      .Append(", stack: ").Append(string.Join(" | ", deep.StackFrames ?? new List<string>())).Append(".");
            }
            // Sent to an online AI provider: no account name in paths, no full web addresses.
            return Privacy.Redact(sb.ToString());
        }

        public static string FormatSize(long bytes)
        {
            if (bytes <= 0) return "—";
            bool fr = Localizer.Current == AppLang.FR;
            if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0") + (fr ? " Ko" : " KB");
            return (bytes / (1024.0 * 1024.0)).ToString("0.0", Localizer.Culture) + (fr ? " Mo" : " MB");
        }
    }
}
