using System;
using System.Linq;
using System.Text;

namespace WinCrashDoctor.Detection
{
    /// <summary>--detect-selftest &lt;out.txt&gt;: read-only checks of the detection v2 rules on this PC (never applies a fix).</summary>
    internal static class DetectionSelfTest
    {
        /// <summary>The verdict, the storage events and the event / dump links never say more than what Windows recorded.</summary>
        private static void DiagnosisChecks(Action<string, bool> expect)
        {
            var now = DateTime.Now;
            Func<CrashEventItem[], ScanResult> verdict = evs =>
            {
                var res = new ScanResult { Hardware = new HardwareSummary(), Events = evs.ToList(), Minidumps = new System.Collections.Generic.List<MinidumpReportItem>() };
                res.CountEvents();
                DiagnosticsEngine.BuildSmartDiagnosis(res);
                return res;
            };
            Func<CrashEventItem, string> text = e => Localizer.T(e.SummaryFr, e.SummaryEn) + " " + Localizer.T(e.DetailsFr, e.DetailsEn);
            Func<CrashEventItem, bool> nvmeFix = e => CrashCatalog.RelatedFixIds(new CrashEntry { Event = e }).Contains("nvme_hmb");

            // Storage: the NVMe text and fix are for stornvme 129 only
            var reset = DiagnosticsEngine.StorageEvent(now, "stornvme", 129, "msg");
            expect("stockage : stornvme 129 garde l'explication et le correctif NVMe", text(reset).Contains("NVMe") && nvmeFix(reset));
            var others = new[]
            {
                DiagnosticsEngine.StorageEvent(now, "disk", 7, "msg"), DiagnosticsEngine.StorageEvent(now, "Ntfs", 55, "msg"),
                DiagnosticsEngine.StorageEvent(now, "storahci", 129, "msg"), DiagnosticsEngine.StorageEvent(now, "disk", 153, "msg")
            };
            expect("stockage : secteur défectueux, NTFS, SATA et accès relancé sans texte ni correctif NVMe", others.All(e => !text(e).Contains("NVMe") && !text(e).Contains("HMB") && !nvmeFix(e)));
            expect("stockage : secteur défectueux, sauvegarde conseillée", text(others[0]).IndexOf("sauvegarde", StringComparison.OrdinalIgnoreCase) >= 0);
            string nvmeTitle = Localizer.S("diagnostics_engine.issue_detected_nvme_ssd_controller_reset"), driveTitle = Localizer.S("diagnostics_engine.storage_errors_title");
            expect("verdict : stornvme 129 seul annoncé comme NVMe", verdict(new[] { reset }).DiagnosisTitle == nvmeTitle);
            expect("verdict : secteur défectueux prioritaire sur le NVMe", verdict(new[] { reset, others[0] }).DiagnosisTitle == driveTitle);

            // GPU: a hardware error comes first, and nothing is declared fault-free
            var gpu = new CrashEventItem { Timestamp = now, Category = CrashCategory.GpuDriver, Source = "nvlddmkm (NVIDIA)", CodeOrId = "Event 153" };
            var whea18 = new CrashEventItem { Timestamp = now, Category = CrashCategory.HardwareWhea, Source = DiagnosticsEngine.WheaSource, CodeOrId = "WHEA 18" };
            var whea17 = new CrashEventItem { Timestamp = now, Category = CrashCategory.HardwareWhea, Source = DiagnosticsEngine.WheaSource, CodeOrId = "WHEA 17" };
            string gpuTitle = Localizer.S("diagnostics_engine.issue_detected_graphics_driver_timeout_t"), wheaName = Localizer.CategoryName(CrashCategory.HardwareWhea);
            var v = verdict(new[] { gpu });
            expect("verdict : événement GPU seul, aucune faute matérielle exclue", v.DiagnosisTitle == gpuTitle && !v.DiagnosisBody.Contains("CPU/RAM"));
            v = verdict(new[] { gpu, whea18 });
            expect("verdict : erreur matérielle non corrigée avant le GPU, GPU cité", v.DiagnosisTitle.Contains("WHEA") && v.DiagnosisBody.Contains(Localizer.CategoryName(CrashCategory.GpuDriver)));
            v = verdict(new[] { gpu, whea17 });
            expect("verdict : erreur matérielle corrigée citée après le GPU", v.DiagnosisTitle == gpuTitle && v.DiagnosisBody.Contains(wheaName));

            // "Stable" needs logs that were read, no GPU hang and no kernel dump
            expect("verdict : journaux lus et vides, stable", verdict(new CrashEventItem[0]).IsHealthy);
            var unread = new ScanResult { Hardware = new HardwareSummary(), Events = new System.Collections.Generic.List<CrashEventItem>(), EventLogUnreadable = true };
            DiagnosticsEngine.BuildSmartDiagnosis(unread);
            expect("verdict : journaux illisibles, jamais « stable »", !unread.IsHealthy && unread.DiagnosisTitle == Localizer.S("diagnostics_engine.scan_incomplete_title"));
            var hang = new ScanResult { Hardware = new HardwareSummary(), Events = new System.Collections.Generic.List<CrashEventItem>(), GpuHangCount = 1 };
            DiagnosticsEngine.BuildSmartDiagnosis(hang);
            expect("verdict : blocage GPU seul, pas « stable »", !hang.IsHealthy);
            Func<int, int, int, string> gpuBody = (errors, stops, hangs) =>
            {
                var res = new ScanResult
                {
                    Hardware = new HardwareSummary(), Events = new System.Collections.Generic.List<CrashEventItem>(), FilterStartTime = now.AddDays(-30),
                    GpuTdrCount = errors, GpuBsodCount = stops, GpuHangCount = hangs
                };
                DiagnosticsEngine.BuildSmartDiagnosis(res);
                return res.DiagnosisBody;
            };
            string twice = Localizer.S("diagnostics_engine.gpu_count_twice");
            var savedLang = Localizer.Current;
            bool zeroShown = false, countLost = false;
            foreach (AppLang lang in Enum.GetValues(typeof(AppLang)))
            {
                Localizer.Current = lang;
                string two = gpuBody(0, 3, 4), three = gpuBody(5, 3, 4);
                zeroShown |= two.Replace("30", "").Contains("0") || two.Contains("{") || three.Contains("{");
                countLost |= !two.Contains("3") || !two.Contains("4") || !two.Contains("30") || !three.Contains("5");
            }
            Localizer.Current = savedLang;
            expect("verdict : compteur GPU à zéro jamais affiché, les autres et la période toujours, dans toutes les langues", !zeroShown && !countLost);
            expect("verdict : « peut compter plusieurs fois » seulement quand c'est possible",
                   gpuBody(0, 3, 4).Contains(twice) && gpuBody(2, 0, 0).Contains(twice) && !gpuBody(0, 3, 0).Contains(twice) && !gpuBody(1, 0, 0).Contains(twice));
            Func<string, uint, string, MinidumpReportItem> dump = (path, code, program) => new MinidumpReportItem
            {
                FullPath = path, FileName = path.Substring(path.LastIndexOf((char)92) + 1), CrashTime = now.AddMinutes(-2), ProcessName = program, BugCheckCode = code,
                DumpType = code != 0 ? "Kernel BSOD (Minidump)" : "Application / GPU (MDMP)"
            };
            Func<MinidumpReportItem, bool> stableWith = d =>
            {
                var res = new ScanResult { Hardware = new HardwareSummary(), Events = new System.Collections.Generic.List<CrashEventItem>(), Minidumps = new System.Collections.Generic.List<MinidumpReportItem> { d } };
                DiagnosticsEngine.BuildSmartDiagnosis(res);
                return res.IsHealthy;
            };
            expect("verdict : dump d'écran bleu de ce PC, pas « stable »", !stableWith(dump(MinidumpAnalyzer.KernelDumpFolder + @"\a.dmp", 0x7E, "System")));
            expect("verdict : dump ouvert à la main (autre PC) sans effet", stableWith(dump(@"D:\envoi\a.dmp", 0x7E, "System")));

            // A blue screen known only from its dump weighs like any other, once
            Func<CrashEventItem[], MinidumpReportItem[], ScanResult> scan = (evs, dumps) =>
            {
                var res = new ScanResult { Hardware = new HardwareSummary(), Events = evs.ToList(), Minidumps = dumps.ToList() };
                res.CountEvents();
                DiagnosticsEngine.BuildSmartDiagnosis(res);
                return res;
            };
            Func<ScanResult, int> score = res => Stability.Score(res.EventsAndLoneDumps(), now);
            var ownTdr = dump(MinidumpAnalyzer.KernelDumpFolder + @"\a.dmp", 0x116, "System");
            var tdrEvent = new CrashEventItem { Timestamp = now, Category = CrashCategory.BSOD, Source = "BugCheck", CodeOrId = "0x00000116" };
            var alone = scan(new CrashEventItem[0], new[] { ownTdr });
            expect("score : écran bleu sans événement compté comme les autres", score(alone) < 100 && score(alone) == score(scan(new[] { tdrEvent }, new MinidumpReportItem[0])));
            expect("verdict : 0x116 sans événement annoncé comme graphique", alone.GpuBsodCount == 1 && alone.DiagnosisTitle == gpuTitle);
            expect("score : dump et événement liés, un seul écran bleu", scan(new[] { tdrEvent }, new[] { ownTdr }).BsodAndRebootCount == 1);
            var late = new CrashEventItem { Timestamp = now.AddHours(10), Category = CrashCategory.UnexpectedReboot, Source = "Kernel-Power", CodeOrId = "Event 41" };
            expect("score : redémarrage noté des heures après le dump, un seul crash", scan(new[] { late }, new[] { ownTdr }).BsodAndRebootCount == 1);
            var other = new CrashEventItem { Timestamp = now, Category = CrashCategory.BSOD, Source = "BugCheck", CodeOrId = "0x0000007e" };
            expect("score : deux codes d'arrêt différents, deux écrans bleus", scan(new[] { other }, new[] { ownTdr }).BsodAndRebootCount == 2);
            expect("score : dump d'un autre PC sans effet", score(scan(new CrashEventItem[0], new[] { dump(@"D:\envoi\a.dmp", 0x116, "System") })) == 100);
            var old = dump(MinidumpAnalyzer.KernelDumpFolder + @"\old.dmp", 0x116, "System");
            old.CrashTime = now.AddDays(-60);
            expect("compteurs : dump antérieur à la période ignoré", CrashCatalog.BlueScreensWithoutEvent(new ScanResult { FilterStartTime = now.AddDays(-30), Minidumps = new System.Collections.Generic.List<MinidumpReportItem> { old } }).Count == 0);

            Func<CrashCategory, int, CrashEventItem> at = (c, h) => new CrashEventItem { Category = c, Timestamp = now.Date.AddHours(h) };
            var busy = new StabilityDay { Events = new System.Collections.Generic.List<CrashEventItem> { at(CrashCategory.AppCrash, 23), at(CrashCategory.BSOD, 9), at(CrashCategory.BSOD, 14), at(CrashCategory.GpuDriver, 20) } };
            expect("graphe : un jour ouvre son crash le plus grave, le dernier à gravité égale, rien un jour calme", busy.Main == busy.Events[2] && new StabilityDay().Main == null);

            // Event / dump links: same program, same stop code
            Func<CrashEventItem, MinidumpReportItem, bool> linked = (ev, d) => CrashCatalog.Build(new ScanResult
            {
                Events = new System.Collections.Generic.List<CrashEventItem> { ev }, Minidumps = new System.Collections.Generic.List<MinidumpReportItem> { d }
            }).Any(c => c.Event != null && c.Dump != null);
            var game = new CrashEventItem { Timestamp = now, Category = CrashCategory.AppCrash, Source = "game.exe", CodeOrId = "Crash c0000005" };
            expect("lien : crash d'un jeu, dump de Chrome refusé", !linked(game, dump(@"C:\x\b.dmp", 0, "chrome.exe")));
            expect("lien : même programme accepté", linked(game, dump(@"C:\x\b.dmp", 0, "Game.exe")) && linked(game, dump(@"C:\x\game.exe.4242.dmp", 0, "")));
            var stop = new CrashEventItem { Timestamp = now, Category = CrashCategory.BSOD, CodeOrId = "0x0000007e" };
            expect("lien : écran bleu, code d'arrêt différent refusé", !linked(stop, dump(@"C:\x\c.dmp", 0x124, "System")));
            // Kernel-Power 41 and the error report of the same blue screen are one crash, not two
            expect("écran bleu : rapport 12 min plus tard, même code, un seul crash", DiagnosticsEngine.IsSameBlueScreen(now, 0x7E, now.AddMinutes(12), 0x7E));
            expect("écran bleu : rapport 12 min plus tard, autre code, deux crashs", !DiagnosticsEngine.IsSameBlueScreen(now, 0x7E, now.AddMinutes(12), 0x124));
            expect("écran bleu : rapport d'un démarrage précédent non confondu", !DiagnosticsEngine.IsSameBlueScreen(now, 0x7E, now.AddMinutes(-12), 0x7E));
            expect("coupure sans code : rapport éloigné non confondu", !DiagnosticsEngine.IsSameBlueScreen(now, 0, now.AddMinutes(12), 0));

            // Suggested fixes: only those that can act on what was recorded
            Func<CrashCategory, string, bool, System.Collections.Generic.List<string>> fixes = (cat, code, sleep) =>
                CrashCatalog.RelatedFixIds(new CrashEntry { Event = new CrashEventItem { Timestamp = now, Category = cat, CodeOrId = code, DuringSleep = sleep } });
            expect("correctifs : carte réseau réinitialisée, correctif réseau seul", fixes(CrashCategory.HardwareWhea, "NDIS 10400", false).SequenceEqual(new[] { "nic_powersave" }));
            expect("correctifs : WHEA 18, aucun réglage Windows", fixes(CrashCategory.HardwareWhea, "WHEA 18", false).Count == 0);
            expect("correctifs : WHEA 17, économie d'énergie PCIe", fixes(CrashCategory.HardwareWhea, "WHEA 17", false).SequenceEqual(new[] { "pcie_aspm" }));
            expect("correctifs : arrêt brutal, aucun ; en veille, démarrage rapide", fixes(CrashCategory.UnexpectedReboot, "Event 41", false).Count == 0
                   && fixes(CrashCategory.UnexpectedReboot, "Event 41", true).Contains("fast_startup"));
            expect("correctifs : 0xEF et 0x133 sans correctif NVMe, 0x7A avec", !fixes(CrashCategory.BSOD, "0x000000ef", false).Contains("nvme_hmb")
                   && !fixes(CrashCategory.BSOD, "0x00000133", false).Contains("nvme_hmb") && fixes(CrashCategory.BSOD, "0x0000007a", false).Contains("nvme_hmb"));
            expect("correctifs : 0x1A et 0x50 sans fichier d'échange", !fixes(CrashCategory.BSOD, "0x0000001a", false).Contains("pagefile_auto")
                   && !fixes(CrashCategory.BSOD, "0x00000050", false).Contains("pagefile_auto"));
            var pcie = dump(@"C:\x\w.dmp", 0x124, "System");
            pcie.BugCheckParameters = new[] { "0x4", "0x0", "0x0", "0x0" }.ToList();
            var cpu = dump(@"C:\x\w2.dmp", 0x124, "System");
            cpu.BugCheckParameters = new[] { "0x0", "0x0", "0x0", "0x0" }.ToList();
            expect("correctifs : 0x124, PCIe seulement si l'erreur vient du lien PCIe", CrashCatalog.RelatedFixIds(new CrashEntry { Dump = pcie }).Contains("pcie_aspm")
                   && !CrashCatalog.RelatedFixIds(new CrashEntry { Dump = cpu }).Contains("pcie_aspm"));
            expect("lien : écran bleu, même code accepté", linked(stop, dump(@"C:\x\c.dmp", 0x1000007E, "System")));
        }

        public static int Run(string outPath)
        {
            Localizer.ReadOnlySettings = true;
            Localizer.Current = AppLang.FR;
            var sb = new StringBuilder();
            int bad = 0;
            Action<string, bool> expect = (label, ok) => { if (!ok) bad++; sb.AppendLine((ok ? "[OK]   " : "[FAIL] ") + label); };

            // Detection tables (data/detection.json): the embedded copy, or a newer validated cache
            DetectionData data = DetectionData.Current;
            expect("tables de détection : version " + data.Version + " (" + data.Source + ", intégrée " + DetectionData.Embedded.Version + ")",
                   DetectionData.Embedded.Version >= 1 && DetectionData.Embedded.RiskyDrivers.Count > 0 && data.Version >= DetectionData.Embedded.Version);

            // Version mapping (Windows → NVIDIA numbering)
            expect("32.0.15.9559 → 595.59", DetectionChecks.NvidiaVersion("32.0.15.9559") == "595.59");
            expect("32.0.16.2114 → 621.14", DetectionChecks.NvidiaVersion("32.0.16.2114") == "621.14");
            expect("31.0.15.7283 → 572.83", DetectionChecks.NvidiaVersion("31.0.15.7283") == "572.83");

            // Browser graphics engine: position of the option in the flags list
            expect("Skia Graphite : 5 = désactivé, 2 = forcé, 0 ou absent = défaut", DiagnosticsEngine.ChromiumSkiaGraphiteState("[\"skia-graphite@5\"]") == "disabled"
                && DiagnosticsEngine.ChromiumSkiaGraphiteState("[\"skia-graphite@2\"]") == "forced_on" && DiagnosticsEngine.ChromiumSkiaGraphiteState("[\"skia-graphite@0\"]") == "default"
                && DiagnosticsEngine.ChromiumSkiaGraphiteState("{}") == "default");
            var seen = DiagnosticsEngine.FixesWithEvidence(new[] { new CrashEventItem { Category = CrashCategory.BrowserGpu, Source = "Microsoft Edge" } });
            expect("crash d'Edge : correctif d'Edge recommandé, pas celui de Chrome", seen.Contains("edge_graphite") && !seen.Contains("chrome_graphite"));
            expect("aucun crash : aucun correctif recommandé par défaut", DiagnosticsEngine.FixesWithEvidence(new CrashEventItem[0]).Count == 0);

            // Bad-version rules on a fake RTX 5080
            var fake = new HardwareSummary { HasNvidiaGpu = true, GpuName = "NVIDIA GeForce RTX 5080" };
            fake.GpuDriver = "32.0.15.9559";
            expect("595.59 signalée", DetectionChecks.GpuDriverVersion(fake).Level == HealthLevel.Warning);
            fake.GpuDriver = "32.0.16.2101";
            expect("621.01 signalée", DetectionChecks.GpuDriverVersion(fake).Level == HealthLevel.Warning);
            expect("621.01 : seulement sur RTX 50", DetectionChecks.GpuDriverVersion(new HardwareSummary { HasNvidiaGpu = true, GpuName = "NVIDIA GeForce RTX 4070", GpuDriver = "32.0.16.2101" }).Level == HealthLevel.Good);
            fake.GpuDriver = "32.0.16.2124";
            expect("621.24 signalée", DetectionChecks.GpuDriverVersion(fake).Level == HealthLevel.Warning);
            fake.GpuDriver = "31.0.15.7270";
            expect("572.70 sur RTX 50 signalée", DetectionChecks.GpuDriverVersion(fake).Level == HealthLevel.Warning);
            fake.GpuDriver = "32.0.16.2147";
            expect("621.47 non signalée", DetectionChecks.GpuDriverVersion(fake).Level == HealthLevel.Good);

            // Safety: an op string can only target a catalog driver
            string fr, en;
            expect("op sur un service hors catalogue refusée (Tcpip)", !RiskyDrivers.Execute("drv_Tcpip_apply", out fr, out en));
            expect("annulation hors catalogue refusée (Tcpip)", !RiskyDrivers.IsRevertableKey(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\Tcpip"));
            expect("sous-clé refusée", !RiskyDrivers.IsRevertableKey(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\inpoutx64\Parameters"));

            // Report counters: a virtual memory alert or a NIC reset is never shown as a WHEA hardware error
            var counted = new ScanResult
            {
                Events = new System.Collections.Generic.List<CrashEventItem>
                {
                    new CrashEventItem { Category = CrashCategory.MemoryExhaustion, Source = "Virtual Memory OOM" },
                    new CrashEventItem { Category = CrashCategory.HardwareWhea, Source = "NDIS Network Reset" }
                }
            };
            counted.CountEvents();
            expect("compteurs : mémoire virtuelle et carte réseau hors WHEA", counted.WheaCount == 0 && counted.NicAndTpmCount == 1 && counted.MemoryExhaustionCount == 1
                   && counted.CountersText().Contains("WHEA hardware errors: 0 |"));
            counted.Events.Add(new CrashEventItem { Category = CrashCategory.HardwareWhea, Source = DiagnosticsEngine.WheaSource });
            counted.CountEvents();
            expect("compteurs : erreur WHEA-Logger comptée", counted.WheaCount == 1 && counted.NicAndTpmCount == 1);

            // A 0x116 blue screen is a GPU failure even without any graphics driver event in the System log
            counted.Events.Clear();
            counted.Events.Add(new CrashEventItem { Category = CrashCategory.BSOD, CodeOrId = "0x00000116" });
            counted.Events.Add(new CrashEventItem { Category = CrashCategory.BSOD, CodeOrId = "0x000000ef" });
            counted.CountEvents();
            expect("compteurs : 0x116 compté comme écran bleu GPU, pas 0xEF", counted.BsodAndRebootCount == 2 && counted.GpuBsodCount == 1 && counted.GpuTdrCount == 0);

            // GPU hang reports: code, date of the dump (not of the log entry)
            Func<string, string, System.Collections.Generic.List<string>> wer = (name, code) => new System.Collections.Generic.List<string>
                { "", "0", name, "", "0", code, "\n\\\\?\\C:\\WINDOWS\\LiveKernelReports\\WATCHDOG\\WATCHDOG-20261216-0021.dmp\n\\\\?\\C:\\WINDOWS\\SystemTemp\\WER-1-0.sysdata.xml" };
            expect("blocage GPU 141 reconnu", DiagnosticsEngine.GpuHangDump(wer("LiveKernelEvent", "141"), new DateTime(2026, 12, 16)) == "WATCHDOG-20261216-0021.dmp");
            expect("blocage GPU antérieur à la période ignoré", DiagnosticsEngine.GpuHangDump(wer("LiveKernelEvent", "141"), new DateTime(2026, 12, 17)) == null);
            expect("autres rapports ignorés (1b8, BlueScreen)", DiagnosticsEngine.GpuHangDump(wer("LiveKernelEvent", "1b8"), null) == null && DiagnosticsEngine.GpuHangDump(wer("BlueScreen", "141"), null) == null);

            // Diagnosis title: a network adapter reset alone is not announced as a WHEA CPU / PCIe fault
            var nic = new ScanResult { Hardware = new HardwareSummary(), Events = new System.Collections.Generic.List<CrashEventItem>
                { new CrashEventItem { Category = CrashCategory.HardwareWhea, Source = "NDIS Network Reset", CodeOrId = "NDIS 10400" } } };
            nic.CountEvents();
            DiagnosticsEngine.BuildSmartDiagnosis(nic);
            expect("diagnostic : carte réseau seule non annoncée comme WHEA", !nic.IsHealthy && !nic.DiagnosisTitle.Contains("WHEA"));

            DiagnosisChecks(expect);
            InvestigationSelfTest.Checks(expect);
            RecorderSelfTest.Checks(expect);
            KnownIssuesSelfTest.Checks(expect, sb);

            // This PC
            sb.AppendLine();
            sb.AppendLine("=== Ce PC ===");
            var w = WindowsRelease.Current;
            sb.AppendLine("Windows : " + w.Label + " · fin de support : " + (w.EndOfServicing.HasValue ? w.EndOfServicing.Value.ToString("yyyy-MM-dd") : "non annoncée"));
            foreach (var f in RiskyDrivers.Scan())
            {
                sb.AppendLine("Pilote à risque : " + f.File + " (service " + f.Service + ", Start=" + f.Start + ", " + (f.Running ? "chargé" : "non chargé") + ")");
                expect("annulation autorisée pour " + f.Service, RiskyDrivers.IsRevertableKey(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\" + f.Service));
            }
            foreach (var item in RiskyDrivers.FixItems())
                sb.AppendLine("Correctif : " + item.Id + " · " + item.Status + " · " + item.CurrentValue);

            HardwareSummary hw = DiagnosticsEngine.GetHardwareSummary();
            foreach (var c in DetectionChecks.All(hw))
            {
                sb.AppendLine();
                sb.AppendLine("[" + c.Level + "] " + c.Title);
                sb.AppendLine("   " + c.StatusText);
                sb.AppendLine("   " + c.Explanation);
                if (c.InAppFixOp != null) sb.AppendLine("   correctif proposé : " + c.InAppFixOp);
            }
            sb.AppendLine();
            Localizer.LoadSettings(); // the BIOS check reads the saved confirmation
            sb.AppendLine("Correctif Alt+Tab présent : " + DiagnosticsEngine.InspectAllFixes().Any(f => f.Id == "dwm_alt_tab") + " (build " + w.Build + ")");
            // HMB fix: shown only on Windows 11 24H2+ with an NVMe drive (or when already applied, to keep it undoable)
            var fixes = DiagnosticsEngine.InspectAllFixes();
            var hmb = fixes.FirstOrDefault(f => f.Id == "nvme_hmb");
            sb.AppendLine("SSD NVMe : " + (NvmeDrives.Models.Count == 0 ? "aucun" : string.Join(", ", NvmeDrives.Models.Select(m => m + (NvmeDrives.IsHmbModel(m) ? " (HMB, firmware à vérifier)" : "")))));
            expect("correctif HMB " + (hmb != null ? "présent" : "masqué") + " (build " + w.Build + ", NVMe : " + NvmeDrives.Models.Count + ")",
                   (hmb != null) == (NvmeDrives.HmbIssueApplies || (hmb != null && hmb.Status == FixStatus.Applied)));
            expect("règle HMB : Windows 10 / 11 23H2 exclus", NvmeDrives.HmbIssueBuild == 26100 && (w.Build >= 26100) == NvmeDrives.WindowsHasHmbIssue);

            // BIOS: an old BIOS offers "already the latest"; once confirmed, the card is no longer a warning
            var bios = SystemHealthScanner.ScanHardwareHealth(hw, null).FirstOrDefault(c => c.CategoryTag != null && c.CategoryTag.StartsWith("BIOS"));
            expect("carte BIOS présente", bios != null);
            if (bios != null && bios.Level == HealthLevel.Good)
            {
                sb.AppendLine("BIOS réel : " + bios.ValueSummary + " · " + bios.Level + " (simulation d'un BIOS de 3 ans)");
                expect("BIOS récent : pas de bouton", bios.InAppFixOp == null);
                SystemHealthScanner.TestBiosDate = DateTime.Now.AddYears(-3);
                bios = SystemHealthScanner.ScanHardwareHealth(hw, null).First(c => c.CategoryTag.StartsWith("BIOS"));
                expect("BIOS de 3 ans signalé", bios.Level == HealthLevel.Warning);
            }
            if (bios != null)
            {
                sb.AppendLine("BIOS : " + bios.ValueSummary + " · " + bios.Level);
                if (bios.Level == HealthLevel.Warning)
                {
                    expect("bouton « déjà la dernière version » proposé", bios.InAppFixOp != null && bios.InAppFixOp.StartsWith(SystemHealthScanner.BiosAckOp));
                    string saved = Localizer.CachedSettings.BiosLatestAck;
                    Localizer.CachedSettings.BiosLatestAck = bios.InAppFixOp.Substring(SystemHealthScanner.BiosAckOp.Length); // in memory only (read-only settings)
                    var acked = SystemHealthScanner.ScanHardwareHealth(hw, null).First(c => c.CategoryTag.StartsWith("BIOS"));
                    expect("après confirmation : plus d'alerte (" + acked.Level + ")", acked.Level == HealthLevel.Good && acked.InAppFixOp == null);
                    Localizer.CachedSettings.BiosLatestAck = saved;
                    sb.AppendLine("   texte : " + bios.Detail);
                }
                else expect("BIOS récent : pas de bouton", bios.InAppFixOp == null);
            }
            SystemHealthScanner.TestBiosDate = null;
            sb.AppendLine("Entrées de la base de connaissances : " + KnowledgeBase.GetEntries().Count);
            sb.AppendLine("0x18B expliqué : " + (BugCheckCatalog.Get(0x18B) != null && BugCheckCatalog.Get(0x18B).ExplanationFr != null));

            // Report JSON: an escaped backslash before a closing quote must not break the indentation.
            var ser = new System.Web.Script.Serialization.JavaScriptSerializer();
            var sample = new System.Collections.Generic.Dictionary<string, object>
            {
                { "path", @"C:\" }, { "quote", "a\"b\\" }, { "list", new[] { "x\\", "y" } }, { "n", 1 }
            };
            string compact = ser.Serialize(sample);
            string pretty = ReportBuilder.PrettyJson(compact);
            var back = ser.Deserialize<System.Collections.Generic.Dictionary<string, object>>(pretty);
            expect("JSON indenté relisible avec des \\ en fin de chaîne", back != null && (string)back["path"] == @"C:\" && (string)back["quote"] == "a\"b\\" && pretty.Contains("\n  \"n\": 1"));

            // Crash keys: UTC, and the former local-time keys are recognised (no wave of "new" crashes).
            var t = new DateTime(2026, 3, 29, 1, 30, 0, DateTimeKind.Local);
            string legacy = "ev|" + t.Ticks + "|Event 41";
            expect("ancienne clé de crash convertie en UTC", History.MigrateCrashKey(legacy) == "evu|" + t.ToUniversalTime().Ticks + "|Event 41");
            expect("clé invalide ignorée", History.MigrateCrashKey("ev|abc|x") == null && History.MigrateCrashKey("dmp|C:\\x.dmp") == null);

            // ReBAR: only the graphics card's own memory ranges count.
            long bar = SystemHealthScanner.DetectGpuBar1Mib(DiagnosticsEngine.GetHardwareSummary().GpuName);
            sb.AppendLine("Fenêtre BAR du GPU : " + bar + " Mo");
            expect("fenêtre BAR lue ou inconnue (≥ 512 Mo, ou -1 sans nvidia-smi), jamais une fausse valeur", bar >= 512 || bar == -1);
            foreach (string old in new[] { "NVIDIA GeForce RTX 2080", "NVIDIA GeForce RTX 2070 SUPER", "NVIDIA GeForce RTX 2060", "NVIDIA GeForce RTX 2080 Ti",
                                           "NVIDIA GeForce GTX 1660 Ti", "NVIDIA GeForce GTX 1080", "NVIDIA GeForce GT 1030", "NVIDIA GeForce MX450", "NVIDIA GeForce 940MX", "NVIDIA TITAN RTX", "Quadro RTX 4000",
                                           "Radeon RX 580 Series", "Radeon (TM) RX 480 Graphics", "AMD Radeon RX 590 GME", "AMD Radeon RX 550X", "AMD Radeon RX 640", "Radeon RX Vega", "AMD Radeon(TM) Vega 8 Graphics", "AMD Radeon VII",
                                           "AMD Radeon R9 200 Series", "AMD Radeon HD 7900 Series", "Radeon Pro WX 7100 Graphics" })
                expect("ReBAR : pas de carte sur " + old, !SystemHealthScanner.ShowRebarCheck(old, 256) && !SystemHealthScanner.ShowRebarCheck(old, -1));
            foreach (string recent in new[] { "NVIDIA GeForce RTX 3060", "NVIDIA GeForce RTX 3080 Ti", "NVIDIA GeForce RTX 4070", "NVIDIA GeForce RTX 5080", "NVIDIA GeForce RTX 2050",
                                              "NVIDIA GeForce MX570", "NVIDIA RTX A2000", "AMD Radeon RX 5500 XT", "AMD Radeon RX 5700 XT", "AMD Radeon RX 6400", "AMD Radeon RX 6800 XT", "AMD Radeon RX 7800 XT",
                                              "AMD Radeon RX 9070 XT", "AMD Radeon PRO W5700", "Intel(R) Arc(TM) A770 Graphics", "", null })
                expect("ReBAR : carte affichée sur " + (string.IsNullOrEmpty(recent) ? "GPU inconnu" : recent), SystemHealthScanner.ShowRebarCheck(recent, 256));
            expect("ReBAR : affiché sur RTX 2080 s'il est vraiment actif", SystemHealthScanner.ShowRebarCheck("NVIDIA GeForce RTX 2080", 8192));

            sb.AppendLine();
            sb.AppendLine(bad == 0 ? "TOUT EST CONFORME" : bad + " ÉCART(S)");
            System.IO.File.WriteAllText(outPath, sb.ToString(), new UTF8Encoding(false));
            return bad;
        }
    }
}
