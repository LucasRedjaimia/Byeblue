using System;
using System.Collections.Generic;
using System.Linq;

namespace WinCrashDoctor
{
    public enum AppLang
    {
        FR = 0,
        EN = 1,
        ES = 2,
        DE = 3,
        IT = 4,
        PT = 5,
        // Saved in settings as numbers: only append new languages, never reorder.
        PL = 6,
        NL = 7,
        TR = 8,
        RU = 9,
        UK = 10,
        ZH = 11,
        JA = 12,
        KO = 13
    }

    public enum AppThemeMode
    {
        SystemAuto = 0,
        Dark = 1,
        Light = 2
    }

    public enum CrashCategory
    {
        BSOD,
        GpuDriver,
        StorageNvme,
        HardwareWhea,
        MemoryExhaustion,
        BrowserGpu,
        AppCrash,
        UnexpectedReboot
    }

    public enum FixGroup
    {
        All,
        Gpu,
        BrowserApps,
        StoragePcie,
        SystemMaint,
        CpuBoard
    }

    public enum FixStatus
    {
        Applied,
        Recommended,
        Optional,
        Info
    }

    public enum HealthLevel
    {
        Good,
        Warning,
        Critical,
        Info
    }

    public enum AiProviderType
    {
        Gemini = 0,
        Claude = 1,
        OllamaLocal = 2
    }

    public class AppSettings
    {
        public int Language { get; set; }
        public int Theme { get; set; }
        public bool TraySentinelEnabled { get; set; }
        /// <summary>Opt-out of the recording of the last minutes, which otherwise runs with the Sentinel.</summary>
        public bool RecorderDisabled { get; set; }
        /// <summary>UTC ticks of the last "your PC crashed" notification: what happened before is not announced again.</summary>
        public long LastCrashAlert { get; set; }
        public int AiProvider { get; set; }
        /// <summary>Plain key, in memory only (never serialized). Persisted encrypted in AiApiKeyProtected.</summary>
        [System.Web.Script.Serialization.ScriptIgnore]
        public string AiApiKey { get; set; }
        /// <summary>AI API key encrypted with DPAPI (current Windows user).</summary>
        public string AiApiKeyProtected { get; set; }
        /// <summary>Claude model id chosen in Settings (default claude-opus-5-5).</summary>
        public string ClaudeModel { get; set; }
        public string OllamaModel { get; set; }
        public bool HasCompletedTour { get; set; }
        /// <summary>Which additions to the welcome screens were shown (see MainWindow.CurrentNews).</summary>
        public int SeenNews { get; set; }
        public bool SidebarCollapsed { get; set; }
        public string SeenTips { get; set; }
        /// <summary>"board|BIOS version" the user confirmed is the latest available: no more old-BIOS warning for it.</summary>
        public string BiosLatestAck { get; set; }
        /// <summary>Opt-out of the launch-time GitHub release check (default: check).</summary>
        public bool UpdateCheckDisabled { get; set; }
        /// <summary>Release version the user chose to skip ("6.1.0"); a newer one is announced again.</summary>
        public string SkippedUpdateVersion { get; set; }
    }

    public class CrashEventItem
    {
        public DateTime Timestamp { get; set; }
        public CrashCategory Category { get; set; }
        public string Source { get; set; }
        public string CodeOrId { get; set; }
        /// <summary>Module Windows names in an application crash ("" when it names none).</summary>
        public string Module { get; set; }
        public string SummaryFr { get; set; }
        public string SummaryEn { get; set; }
        public string DetailsFr { get; set; }
        public string DetailsEn { get; set; }
        /// <summary>Power was lost while entering or leaving sleep (Kernel-Power 41, SleepInProgress).</summary>
        public bool DuringSleep { get; set; }

        public string DisplayTime { get { return Timestamp.ToString("g", Localizer.Culture); } } // follows the app language
    }

    public class RegistryFixItem
    {
        public string Id { get; set; }
        public FixGroup Group { get; set; }
        public string VendorTag { get; set; }
        public string HardwareTarget { get; set; } // "ALL", "AMD_GPU", "NVIDIA_GPU", "INTEL_ARC", "AMD_CPU", "INTEL_CPU"
        public string Title { get; set; }
        public string RegPathDisplay { get; set; }
        public string CurrentValue { get; set; }
        public string Explanation { get; set; }
        public string ApplyBtn { get; set; }
        public string RestoreBtn { get; set; }
        public FixStatus Status { get; set; }
        public bool RequiresAdmin { get; set; }
        public bool CanRestore { get; set; }
        public string RegExportContent { get; set; }

        public bool IsApplicableTo(HardwareSummary hw)
        {
            if (hw == null) return true;
            if (!HardwareTargets.Matches(HardwareTarget, hw)) return false;

            // Heuristic check if HardwareTarget wasn't explicitly populated
            if (Id != null && Id.StartsWith("amd_") && !hw.HasAmdGpu) return false;
            if (VendorTag != null && VendorTag.IndexOf("AMD RADEON", StringComparison.OrdinalIgnoreCase) >= 0 && !hw.HasAmdGpu) return false;
            if (VendorTag != null && VendorTag.IndexOf("INTEL ARC", StringComparison.OrdinalIgnoreCase) >= 0 && !hw.HasIntelArcGpu) return false;
            return true;
        }
    }

    public interface IHealthCardData
    {
        string Tag { get; }
        string Title { get; }
        string ValueSummary { get; }
        string Detail { get; }
        HealthLevel Level { get; }

        string InAppFixOp { get; set; }
        string InAppFixLabel { get; set; }
        bool InAppFixApplied { get; set; }
        string GuideTitle { get; set; }
        string GuideSteps { get; set; }
        string QuickActionLabel { get; set; }
        string QuickActionCommand { get; set; }
        string WebSearchQuery { get; set; }
    }

    public class HardwareCheckItem : IHealthCardData
    {
        public string CategoryTag { get; set; }
        public string Title { get; set; }
        public string ValueSummary { get; set; }
        public string Detail { get; set; }
        public HealthLevel Level { get; set; }

        public string InAppFixOp { get; set; }
        public string InAppFixLabel { get; set; }
        public bool InAppFixApplied { get; set; }
        public string GuideTitle { get; set; }
        public string GuideSteps { get; set; }
        public string QuickActionLabel { get; set; }
        public string QuickActionCommand { get; set; }
        public string WebSearchQuery { get; set; }

        string IHealthCardData.Tag { get { return CategoryTag; } }
    }

    public class ConflictCheckItem : IHealthCardData
    {
        public string Tag { get; set; }
        public string Title { get; set; }
        public string StatusText { get; set; }
        public string Explanation { get; set; }
        public HealthLevel Level { get; set; }

        public string InAppFixOp { get; set; }
        public string InAppFixLabel { get; set; }
        public bool InAppFixApplied { get; set; }
        public string GuideTitle { get; set; }
        public string GuideSteps { get; set; }
        public string QuickActionLabel { get; set; }
        public string QuickActionCommand { get; set; }
        public string WebSearchQuery { get; set; }

        string IHealthCardData.ValueSummary { get { return StatusText; } }
        string IHealthCardData.Detail { get { return Explanation; } }
    }

    /// <summary>What the dump really says about the module it names.</summary>
    public enum CulpritCertainty
    {
        /// <summary>The dump does not name a module.</summary>
        Unknown,
        /// <summary>A driver was present in the stack memory: a lead, not a proof.</summary>
        Lead,
        /// <summary>The faulting address (stop parameter or exception address) is inside this module.</summary>
        Proven
    }

    public class MinidumpReportItem
    {
        public string FileName { get; set; }
        public string FullPath { get; set; }
        public DateTime CrashTime { get; set; }
        public string DumpType { get; set; } // "Kernel BSOD (PAGEDU64)" or "App / GPU (MDMP)"
        public string BugCheckOrException { get; set; }
        /// <summary>Module named by the dump, or a mere lead: always read it with <see cref="Certainty"/>. Empty when unknown.</summary>
        public string PrimaryCulpritModule { get; set; }
        public CulpritCertainty Certainty { get; set; }
        /// <summary>The module only when the dump designates it, else "" (a method: not part of the serialized payload).</summary>
        public string ProvenModule() { return Certainty == CulpritCertainty.Proven ? PrimaryCulpritModule ?? "" : ""; }
        public string ProcessName { get; set; }
        public string RelatedModules { get; set; }
        public string HumanExplanationFr { get; set; }
        public string HumanExplanationEn { get; set; }
        public long FileSizeBytes { get; set; }

        // ---- v6.1: structured kernel dump data (triage dumps)
        /// <summary>Raw stop code (0 when unknown / user-mode dump).</summary>
        public uint BugCheckCode { get; set; }
        public string BugCheckName { get; set; }
        /// <summary>The four stop parameters, hex-formatted.</summary>
        public List<string> BugCheckParameters { get; set; }
        public int OsBuild { get; set; }
        /// <summary>How the culprit was identified (parameter / stack / fallback), FR + EN.</summary>
        public string CulpritEvidenceFr { get; set; }
        public string CulpritEvidenceEn { get; set; }
        /// <summary>Driver modules found on the raw kernel stack, top first.</summary>
        public List<string> StackModules { get; set; }
        public int LoadedDriverCount { get; set; }
        /// <summary>True when the structured parser succeeded (vs. the string-scan fallback).</summary>
        public bool StructuredParse { get; set; }
        /// <summary>Readable copy of a protected kernel dump (C:\Windows\Minidump), made by the admin scan.</summary>
        public string LocalCopyPath { get; set; }

        // ---- WinDbg result, applied over Byeblue's own reading by DeepAnalyzer.Apply
        /// <summary>The module (or its absence) comes from WinDbg !analyze, which takes precedence.</summary>
        public bool FromWinDbg { get; set; }
        /// <summary>Byeblue had named another module.</summary>
        public bool WinDbgDisagrees { get; set; }
    }

    public class DiskSmartInfo
    {
        public string DeviceId { get; set; }
        public int TemperatureC { get; set; }
        public int WearPct { get; set; }
        public long UncorrectedErrors { get; set; }
        public long PowerOnHours { get; set; }
    }

    public class AdminDeepScanPayload
    {
        public List<MinidumpReportItem> KernelDumps { get; set; }
        public List<DiskSmartInfo> SmartCounters { get; set; }
    }

    public class KnowledgeEntry
    {
        public string Tag { get; set; }
        public string HardwareTarget { get; set; } // "ALL", "AMD_GPU", "NVIDIA_GPU", "INTEL_ARC", "AMD_CPU", "INTEL_CPU"
        public string Title { get; set; }
        public string Symptoms { get; set; }
        public string Cause { get; set; }
        public string Solution { get; set; }

        public bool IsApplicableTo(HardwareSummary hw)
        {
            return HardwareTargets.Matches(HardwareTarget, hw);
        }
    }

    /// <summary>Shared vendor filter for fixes and knowledge entries.</summary>
    public static class HardwareTargets
    {
        public static bool Matches(string target, HardwareSummary hw)
        {
            if (hw == null) return true;
            switch (target)
            {
                case "AMD_GPU": return hw.HasAmdGpu;
                case "NVIDIA_GPU": return hw.HasNvidiaGpu;
                case "INTEL_ARC": return hw.HasIntelArcGpu;
                case "AMD_CPU": return hw.HasAmdCpu;
                case "INTEL_CPU": return hw.HasIntelCpu;
                default: return true;
            }
        }
    }

    public class HardwareSummary
    {
        public string CpuName { get; set; }
        public string GpuName { get; set; }
        public string GpuDriver { get; set; }
        public bool HasAmdCpu { get; set; }
        public bool HasIntelCpu { get; set; }
        public bool HasAmdGpu { get; set; }
        public bool HasNvidiaGpu { get; set; }
        public bool HasIntelArcGpu { get; set; }
        public bool IsIntel13Or14Gen { get; set; }
        public string BoardName { get; set; }
        public string OsVersion { get; set; }
        public DateTime LastBoot { get; set; }
        public bool IsAdmin { get; set; }

        public string GetCpuVendorDisplay()
        {
            if (HasAmdCpu) return "AMD";
            if (HasIntelCpu) return "Intel";
            return "CPU";
        }

        public string GetGpuVendorDisplay()
        {
            if (HasNvidiaGpu) return "NVIDIA";
            if (HasAmdGpu) return "AMD";
            if (HasIntelArcGpu) return "Intel Arc";
            return "GPU";
        }

        public string GetProfileBadge()
        {
            return string.Format("{0} + {1}", GetCpuVendorDisplay(), GetGpuVendorDisplay());
        }
    }

    public class ScanResult
    {
        public HardwareSummary Hardware { get; set; }
        public DateTime? FilterStartTime { get; set; }
        public List<CrashEventItem> Events { get; set; }
        /// <summary>System events older than the scanned period, for the investigation only: never counted in the score or the lists.</summary>
        public List<CrashEventItem> OlderEvents { get; set; }
        /// <summary>Real starts of Windows, and how far back the System log goes.</summary>
        public List<DateTime> Boots { get; set; }
        public DateTime LogStart { get; set; }
        /// <summary>What the Sentinel recorded before crashes, and one line per minute of the programs that crashed.</summary>
        public List<Recording> Recordings { get; set; }
        public List<RecSample> Usage { get; set; }
        public List<RegistryFixItem> Fixes { get; set; }
        /// <summary>Documented problems of precise hardware, compared with this PC.</summary>
        public List<Detection.IssueResult> KnownIssues { get; set; }
        public List<HardwareCheckItem> HardwareChecks { get; set; }
        public List<ConflictCheckItem> ConflictChecks { get; set; }
        public List<MinidumpReportItem> Minidumps { get; set; }
        public bool MinidumpFolderNeedsAdmin { get; set; }
        public int BsodAndRebootCount { get; set; }
        /// <summary>Blue screens with a graphics stop code (0x116...): already part of <see cref="BsodAndRebootCount"/>.</summary>
        public int GpuBsodCount { get; set; }
        /// <summary>Graphics driver events in the System log; blue screens are not in this number.</summary>
        public int GpuTdrCount { get; set; }
        /// <summary>Distinct GPU hang reports (LiveKernelEvent 141/117/193). A hang that ends in a blue screen is in both numbers.</summary>
        public int GpuHangCount { get; set; }
        public int StorageNvmeCount { get; set; }
        /// <summary>Hardware errors reported by the WHEA-Logger only.</summary>
        public int WheaCount { get; set; }
        /// <summary>Network adapter resets and TPM errors: same category as WHEA in the list, not the same finding.</summary>
        public int NicAndTpmCount { get; set; }
        /// <summary>Windows ran out of virtual memory (event 2004): a software symptom, not a RAM error.</summary>
        public int MemoryExhaustionCount { get; set; }
        public int BrowserAndAppCount { get; set; }
        public string DiagnosisTitle { get; set; }
        public string DiagnosisBody { get; set; }
        public bool IsHealthy { get; set; }
        /// <summary>A Windows event log could not be read: having found no crash proves nothing.</summary>
        public bool EventLogUnreadable { get; set; }
        /// <summary>Windows Reliability Monitor index per day (may be empty).</summary>
        public List<ReliabilityPoint> Reliability { get; set; }
        /// <summary>Third-party driver inventory (may be empty).</summary>
        public List<DriverInfo> Drivers { get; set; }

        /// <summary>
        /// Everything that weighs on the stability score and the verdict: the Windows events, plus this PC's blue screen
        /// dumps that no event reports (cleared log, error report never written).
        /// </summary>
        public List<CrashEventItem> EventsAndLoneDumps()
        {
            return (Events ?? new List<CrashEventItem>()).Concat(CrashCatalog.BlueScreensWithoutEvent(this)).ToList();
        }

        /// <summary>Crashes of the last <see cref="Investigation.LookBackDays"/> days, whatever period the scan was asked for.</summary>
        public List<CrashEntry> EntriesForInvestigation(DateTime now)
        {
            var all = new ScanResult
            {
                Events = (Events ?? new List<CrashEventItem>()).Concat(OlderEvents ?? new List<CrashEventItem>()).ToList(),
                Minidumps = Minidumps,
                FilterStartTime = now.AddDays(-Investigation.LookBackDays)
            };
            var lone = new HashSet<DateTime>(CrashCatalog.BlueScreensWithoutEvent(all).Select(e => e.Timestamp));
            return CrashCatalog.Build(all).Where(e => e.Event != null || (CrashCatalog.IsOwnBlueScreen(e.Dump, all.FilterStartTime) && lone.Contains(e.Dump.CrashTime))).ToList();
        }

        /// <summary>Fills the counters from <see cref="EventsAndLoneDumps"/> (all but <see cref="GpuHangCount"/>, which has no event in the list).</summary>
        public void CountEvents()
        {
            var Events = EventsAndLoneDumps();
            BsodAndRebootCount = Events.Count(e => e.Category == CrashCategory.BSOD || e.Category == CrashCategory.UnexpectedReboot);
            GpuBsodCount = Events.Count(CrashCatalog.IsGpuBlueScreen);
            GpuTdrCount = Events.Count(e => e.Category == CrashCategory.GpuDriver);
            StorageNvmeCount = Events.Count(e => e.Category == CrashCategory.StorageNvme);
            WheaCount = Events.Count(e => e.Category == CrashCategory.HardwareWhea && e.Source == DiagnosticsEngine.WheaSource);
            NicAndTpmCount = Events.Count(e => e.Category == CrashCategory.HardwareWhea && e.Source != DiagnosticsEngine.WheaSource);
            MemoryExhaustionCount = Events.Count(e => e.Category == CrashCategory.MemoryExhaustion);
            BrowserAndAppCount = Events.Count(e => e.Category == CrashCategory.BrowserGpu || e.Category == CrashCategory.AppCrash);
        }

        /// <summary>
        /// Counters line of the AI report and the MCP summary. Each kind of finding has its own number: an AI reads
        /// a shared "WHEA/RAM" figure as a hardware error.
        /// </summary>
        public string CountersText()
        {
            return string.Format("BSOD/Reboots: {0} (with a GPU stop code such as 0x116: {1}) | GPU hang reports (LiveKernelEvent 141/117/193, may be the same incidents as the BSODs): {2} | GPU driver events in the System log: {3} | Storage/NVMe: {4} | WHEA hardware errors: {5} | Network adapter/TPM errors: {6} | Virtual memory exhausted (event 2004): {7} | Apps/Browsers: {8}",
                BsodAndRebootCount, GpuBsodCount, GpuHangCount, GpuTdrCount, StorageNvmeCount, WheaCount, NicAndTpmCount, MemoryExhaustionCount, BrowserAndAppCount);
        }
    }

}
