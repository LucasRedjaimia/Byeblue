using System;
using System.Linq;
using System.Text;

namespace WinCrashDoctor.Detection
{
    /// <summary>--detect-selftest &lt;out.txt&gt;: read-only checks of the detection v2 rules on this PC (never applies a fix).</summary>
    internal static class DetectionSelfTest
    {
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

            // Bad-version rules on a fake RTX 5080
            var fake = new HardwareSummary { HasNvidiaGpu = true, GpuName = "NVIDIA GeForce RTX 5080" };
            fake.GpuDriver = "32.0.15.9559";
            expect("595.59 signalée", DetectionChecks.GpuDriverVersion(fake).Level == HealthLevel.Warning);
            fake.GpuDriver = "32.0.16.2101";
            expect("621.01 signalée", DetectionChecks.GpuDriverVersion(fake).Level == HealthLevel.Warning);
            fake.GpuDriver = "31.0.15.7270";
            expect("572.70 sur RTX 50 signalée", DetectionChecks.GpuDriverVersion(fake).Level == HealthLevel.Warning);
            fake.GpuDriver = "32.0.16.2114";
            expect("621.14 non signalée", DetectionChecks.GpuDriverVersion(fake).Level == HealthLevel.Good);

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
            sb.AppendLine("SSD NVMe : " + (NvmeDrives.Models.Count == 0 ? "aucun" : string.Join(", ", NvmeDrives.Models.Select(m => m + (NvmeDrives.IsDramLess(m) ? " (sans DRAM)" : "")))));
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

            sb.AppendLine();
            sb.AppendLine(bad == 0 ? "TOUT EST CONFORME" : bad + " ÉCART(S)");
            System.IO.File.WriteAllText(outPath, sb.ToString(), new UTF8Encoding(false));
            return bad;
        }
    }
}
