using System;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace WinCrashDoctor.Detection
{
    /// <summary>Part of --detect-selftest: the matching rules on invented PCs, then the shape of the shipped catalogue.</summary>
    internal static class KnownIssuesSelfTest
    {
        private static KnownIssue Rule(IssueCase c) { return new KnownIssue { id = "test", part = "cpu", cases = new[] { c } }; }

        private static MachineFacts Pc()
        {
            var pc = new MachineFacts
            {
                CpuName = "Intel(R) Core(TM) i7-14700K", CpuFamily = 6, CpuModel = 183, CpuStepping = 1, Microcode = 0x123,
                Board = "Example Z790", BiosVersion = "F9", BiosDate = new DateTime(2024, 3, 1), WindowsBuild = 26100
            };
            pc.Devices.Add(new DeviceFact { Id = "10DE:2684", Name = "NVIDIA GeForce RTX 4090", DriverVersion = "32.0.15.7270", IsDisplay = true });
            pc.Disks.Add(new DiskFact { Model = "Example SSD 1TB", Firmware = "AAA1" });
            pc.DriverFiles["example.sys"] = "x";
            pc.FileVersionOf = p => "10.29.0.5152";
            return pc;
        }

        /// <summary>Invented PCs of several makers against the shipped entries: "id=State" for each expected answer.</summary>
        private static void RealEntries(Action<string, bool> expect)
        {
            Action<string, Action<MachineFacts>, string[]> pc = (label, fill, wanted) =>
            {
                var facts = new MachineFacts { WindowsBuild = 26200, FileVersionOf = p => p };
                fill(facts);
                foreach (string w in wanted)
                {
                    string[] p = w.Split('=');
                    KnownIssue issue = KnownIssues.All.FirstOrDefault(i => i.id == p[0]);
                    IssueResult r = issue != null ? KnownIssues.Evaluate(issue, facts) : null;
                    expect("PC simulé, " + label + " : " + w + (r != null && r.State.ToString() != p[1] ? " (obtenu " + r.State + ")" : ""), r != null && r.State.ToString() == p[1]);
                }
            };
            Action<MachineFacts, string> cpu = (f, id) => { int[] n = id.Split('-').Select(int.Parse).ToArray(); f.CpuFamily = n[0]; f.CpuModel = n[1]; f.CpuStepping = n[2]; };
            Action<MachineFacts, string, string, string> gpu = (f, id, name, ver) => f.Devices.Add(new DeviceFact { Id = id, Name = name, DriverVersion = ver, IsDisplay = true });
            Action<MachineFacts, string, string, string> dev = (f, id, name, ver) => f.Devices.Add(new DeviceFact { Id = id, Name = name, DriverVersion = ver });

            pc("Core i7-14700K, vieux microcode", f => { cpu(f, "6-183-1"); f.CpuName = "Intel(R) Core(TM) i7-14700K"; f.Microcode = 0x123; }, new[] { "intel_vmin_shift=Affected", "intel_12_14_idle_freeze=ToCheck", "amd_am5_soc_voltage=NotConcerned" });
            pc("Core i7-14700K, microcode 0x12F", f => { cpu(f, "6-183-1"); f.CpuName = "Intel(R) Core(TM) i7-14700K"; f.Microcode = 0x12F; }, new[] { "intel_vmin_shift=Fixed" });
            pc("portable i9-14900HX", f => { cpu(f, "6-183-1"); f.CpuName = "Intel(R) Core(TM) i9-14900HX"; f.Microcode = 0x123; }, new[] { "intel_vmin_shift=NotConcerned" });
            pc("Core i7-6700K", f => { cpu(f, "6-94-3"); f.Microcode = 0x74; }, new[] { "intel_6th_7th_hyperthreading=Affected" });
            pc("Core Ultra 9 285K", f => { cpu(f, "6-198-2"); f.CpuName = "Intel(R) Core(TM) Ultra 9 285K"; }, new[] { "intel_arrow_lake_hangs=ToCheck", "intel_vmin_shift=NotConcerned", "intel_meteor_lake_hangs=NotConcerned" });
            pc("Core i9-11900K", f => cpu(f, "6-167-1"), new[] { "intel_rocket_lake_idle=ToCheck", "intel_tiger_lake_hangs=NotConcerned" });
            pc("portable i7-1165G7, pilote de 2021", f => { cpu(f, "6-140-1"); gpu(f, "8086:9A49", "Intel(R) Iris(R) Xe Graphics", "27.20.100.9466"); }, new[] { "intel_xe_async_compute=Affected", "intel_tiger_lake_hangs=ToCheck", "intel_rocket_lake_idle=NotConcerned" });
            pc("portable i7-1165G7 à jour", f => { cpu(f, "6-140-1"); gpu(f, "8086:9A49", "Intel(R) Iris(R) Xe Graphics", "32.0.101.7085"); }, new[] { "intel_xe_async_compute=Fixed" });
            pc("portable i5-1035G1", f => cpu(f, "6-126-5"), new[] { "intel_ice_lake_hangs=ToCheck", "intel_xe_async_compute=NotConcerned" });
            pc("Core i7-9700K", f => cpu(f, "6-158-12"), new[] { "intel_rocket_lake_idle=NotConcerned", "intel_ice_lake_hangs=NotConcerned", "intel_6th_7th_hyperthreading=NotConcerned" });
            pc("Dell Pro Micro, 8500G", f => { f.SystemModel = "Dell Inc. Dell Pro Micro QCM1255"; f.CpuName = "AMD Ryzen 5 PRO 8500G w/ Radeon 740M Graphics"; f.BiosVersion = "1.5.0"; }, new[] { "dell_pro_8500g=Affected" });
            pc("Dell Pro Micro, 8500G à jour", f => { f.SystemModel = "Dell Inc. Dell Pro Micro QCM1255"; f.CpuName = "AMD Ryzen 5 8500G w/ Radeon 740M Graphics"; f.BiosVersion = "1.6.2"; }, new[] { "dell_pro_8500g=Fixed" });
            pc("ThinkPad T480", f => f.SystemModel = "LENOVO 20L50000US ThinkPad T480", new[] { "thinkpad_thunderbolt=ToCheck" });
            pc("ThinkPad T14 AMD", f => f.SystemModel = "LENOVO 20UD0000US ThinkPad T14 Gen 1", new[] { "thinkpad_thunderbolt=NotConcerned" });
            pc("Ryzen 5600X, B550 de 2020", f => { cpu(f, "25-33-0"); f.Board = "Micro-Star International Co., Ltd. MAG B550 TOMAHAWK (MS-7C91)"; f.BiosDate = new DateTime(2020, 11, 1); },
                new[] { "amd_am4_ftpm_stutter=Affected", "amd_am4_usb_dropouts=Affected", "amd_am5_soc_voltage=NotConcerned" });
            pc("Ryzen 5600X, B550 de 2024", f => { cpu(f, "25-33-0"); f.Board = "Micro-Star International Co., Ltd. MAG B550 TOMAHAWK (MS-7C91)"; f.BiosDate = new DateTime(2024, 5, 1); }, new[] { "amd_am4_ftpm_stutter=Fixed", "amd_am4_usb_dropouts=Fixed" });
            pc("9800X3D sur ASRock 3.20", f => { cpu(f, "26-68-0"); f.Board = "ASRock B650M Pro RS WiFi"; f.BiosVersion = "3.20"; }, new[] { "asrock_ryzen_9000=Affected", "asus_ryzen_9000_boot=NotConcerned" });
            pc("9800X3D sur ASUS, BIOS de 2025", f => { cpu(f, "26-68-0"); f.Board = "ASUSTeK COMPUTER INC. TUF GAMING B850-PLUS WIFI"; f.BiosDate = new DateTime(2025, 6, 1); }, new[] { "asus_ryzen_9000_boot=Affected", "asrock_ryzen_9000=NotConcerned" });
            pc("Ryzen 1700", f => { cpu(f, "23-1-1"); f.CpuName = "AMD Ryzen 7 1700 Eight-Core Processor"; f.BiosDate = new DateTime(2019, 1, 1); }, new[] { "ryzen_idle_freeze=ToCheck", "ryzen_1000_fma3=Fixed" });

            pc("ThinkPad Z13 en 1.50", f => { f.SystemModel = "LENOVO 21D2CTO1WW ThinkPad Z13 Gen 1"; f.BiosVersion = "N3GET50W (1.50 )"; }, new[] { "lenovo_thinkpad_bios=Affected", "hp_bios=NotConcerned" });
            pc("ThinkPad Z13 en 1.74", f => { f.SystemModel = "LENOVO 21D2CTO1WW ThinkPad Z13 Gen 1"; f.BiosVersion = "N3GET74W (1.74 )"; }, new[] { "lenovo_thinkpad_bios=Fixed" });
            pc("HP ProBook 445 G7", f => { f.SystemModel = "HP HP ProBook 445 G7"; f.BiosVersion = "S79 Ver. 01.17.00"; }, new[] { "hp_bios=Affected", "hp_elitebook_g7_loop=NotConcerned" });
            pc("HP ProBook 445 G7 à jour", f => { f.SystemModel = "HP HP ProBook 445 G7"; f.BiosVersion = "S79 Ver. 01.20.00"; }, new[] { "hp_bios=Fixed" });
            pc("Dell Latitude 5450", f => { f.SystemModel = "Dell Inc. Latitude 5450"; f.BiosVersion = "1.14.0"; f.Programs["Dell SupportAssist Remediation"] = "5.5.16.0"; }, new[] { "dell_latitude_boot_loop=Affected", "dell_supportassist=Affected" });

            pc("RX 7800 XT, 26.10.1", f => gpu(f, "1002:747E", "AMD Radeon RX 7800 XT", "32.0.32015.7029"), new[] { "radeon_ssd_writes=Affected", "radeon_rx7000_hags_video=Affected", "radeon_rx9000_framegen=NotConcerned", "nvidia_595_59_fans=NotConcerned" });
            pc("RX 7800 XT, 26.12.1", f => gpu(f, "1002:747E", "AMD Radeon RX 7800 XT", "32.0.32031.5009"), new[] { "radeon_ssd_writes=Fixed", "radeon_system_crash=Fixed", "radeon_26_12_1_video_loop=Affected" });
            pc("RX 6700 XT, 26.12.1", f => gpu(f, "1002:73DF", "AMD Radeon RX 6700 XT", "32.0.21045.35002"), new[] { "radeon_memory_leak=Fixed", "radeon_hdmi21_standby=Fixed", "radeon_ssd_writes=NotConcerned" });
            pc("RX 580 à jour", f => gpu(f, "1002:67DF", "Radeon RX 580 Series", "31.0.21927.6001"), new[] { "radeon_ssd_writes=Fixed", "radeon_code_31=NotConcerned" });
            pc("Arc B580", f => gpu(f, "8086:E20B", "Intel(R) Arc(TM) B580 Graphics", "32.0.101.6325"), new[] { "arc_b580_davinci=Affected", "arc_battlefield_6=NotConcerned", "arc_platform=ToCheck" });
            pc("RTX 5080, 621.24", f => gpu(f, "10DE:2C02", "NVIDIA GeForce RTX 5080", "32.0.16.2124"), new[] { "nvidia_621_ssd_writes=Affected", "nvidia_621_01_video=Fixed", "nvidia_rtx50_black_screens=Fixed" });
            pc("GTX 1080, 582.78", f => gpu(f, "10DE:1B80", "NVIDIA GeForce GTX 1080", "32.0.15.8278"), new[] { "nvidia_rtx50_black_screens=NotConcerned", "nvidia_displayport_14=ToCheck", "nvidia_old_drivers=Fixed" });

            pc("SN770 2 To d'origine", f => f.Disks.Add(new DiskFact { Model = "WD_BLACK SN770 2TB", Firmware = "731100WD" }), new[] { "wd_hmb_24h2=ToCheck" });
            pc("SN770 2 To à jour", f => f.Disks.Add(new DiskFact { Model = "WD_BLACK SN770 2TB", Firmware = "731130WD" }), new[] { "wd_hmb_24h2=Fixed" });
            pc("SN770 1 To", f => f.Disks.Add(new DiskFact { Model = "WD_BLACK SN770 1TB", Firmware = "731100WD" }), new[] { "wd_hmb_24h2=NotConcerned" });
            pc("990 PRO ancien, 980 PRO à jour", f => { f.Disks.Add(new DiskFact { Model = "Samsung SSD 990 PRO 2TB", Firmware = "4B2QJXD7" }); f.Disks.Add(new DiskFact { Model = "Samsung SSD 980 PRO 1TB", Firmware = "5B2QGXA7" }); }, new[] { "samsung_990_pro=Affected", "samsung_980_pro=Fixed" });
            pc("réseau Intel et Wi-Fi Realtek", f => { dev(f, "8086:15F3", "Intel(R) Ethernet Controller (3) I225-V", "2.1.4.3"); dev(f, "8086:125C", "Intel(R) Ethernet Controller I226-V", "2.1.2.3"); dev(f, "10EC:B852", "Realtek RTL8852BE WiFi 6", "6001.15.120.0"); },
                new[] { "intel_i225v=ToCheck", "intel_i226v=Affected", "realtek_wifi=Affected", "mediatek_wifi=NotConcerned" });
            pc("anciens pilotes, Intel 11e génération", f => { f.CpuName = "11th Gen Intel(R) Core(TM) i7-1165G7 @ 2.80GHz"; f.DriverFiles["IntcAudioBus.sys"] = "10.29.0.5152"; f.DriverFiles["PxHlpa64.sys"] = "3.0.90.0"; f.DriverFiles["chdrt64.sys"] = "8.66.50.0"; f.WindowsRevision = 9900; }, new[] { "intel_smart_sound=Affected", "pxhlpa64=Affected", "conexant_audio=Affected", "amd_chipset_2022=NotConcerned" });
            pc("Windows de décembre 2026", f => { f.DriverFiles["PxHlpa64.sys"] = "3.0.90.0"; f.WindowsRevision = 10248; }, new[] { "pxhlpa64=NotConcerned" });
            pc("même pilote audio, Intel 12e génération", f => { f.CpuName = "12th Gen Intel(R) Core(TM) i7-1260P"; f.DriverFiles["IntcAudioBus.sys"] = "10.29.0.5152"; }, new[] { "intel_smart_sound=NotConcerned" });

            // Combinations of parts, and recorded crashes
            Action<MachineFacts, uint> stop = (f, code) => f.Crashes.Add(new CrashFact { Code = code, Time = new DateTime(2026, 12, 1) });
            Action<MachineFacts, int, int, string> ram = (f, count, speed, part) => { for (int i = 0; i < count; i++) f.Memory.Add(new MemoryFact { Part = part, Speed = speed, Desktop = true }); };
            Action<MachineFacts, string> vbios = (f, v) => f.Devices.Add(new DeviceFact { Id = "10DE:2D59", Name = "NVIDIA GeForce RTX 5060 Laptop GPU", DriverVersion = "32.0.16.2124", IsDisplay = true, Vbios = v });
            pc("9700X et RTX 5080 avec un 0x116", f => { cpu(f, "26-68-0"); f.Board = "Gigabyte Technology Co., Ltd. B650I AX"; gpu(f, "10DE:2C02", "NVIDIA GeForce RTX 5080", "32.0.16.2124"); ram(f, 2, 6000, "F5-6000J3038F16G"); stop(f, 0x116); },
                new[] { "nvidia_rtx50_0x116=Affected", "nvidia_dell_rtx50=NotConcerned", "nvidia_legion_rtx50_vbios=NotConcerned", "amd_am5_four_sticks=NotConcerned", "memory_mixed=NotConcerned" });
            pc("RTX 5080 avec un autre écran bleu", f => { gpu(f, "10DE:2C02", "NVIDIA GeForce RTX 5080", "32.0.16.2124"); stop(f, 0x1A); }, new[] { "nvidia_rtx50_0x116=ToCheck" });
            pc("RTX 4090 avec un 0x116", f => { gpu(f, "10DE:2684", "NVIDIA GeForce RTX 4090", "32.0.16.2124"); stop(f, 0x116); }, new[] { "nvidia_rtx50_0x116=NotConcerned" });
            pc("Alienware 16 Area-51, 591.44", f => { f.SystemModel = "Alienware Alienware 16 Area-51 AA16250"; gpu(f, "10DE:2C59", "NVIDIA GeForce RTX 5080 Laptop GPU", "32.0.15.9144"); }, new[] { "nvidia_dell_rtx50=Affected", "nvidia_rtx50_0x116=NotConcerned" });
            pc("Alienware 16 Area-51, 595.79", f => { f.SystemModel = "Alienware Alienware 16 Area-51 AA16250"; gpu(f, "10DE:2C59", "NVIDIA GeForce RTX 5080 Laptop GPU", "32.0.15.9579"); }, new[] { "nvidia_dell_rtx50=Affected" });
            pc("Alienware 16 Area-51 à jour", f => { f.SystemModel = "Alienware Alienware 16 Area-51 AA16250"; gpu(f, "10DE:2C59", "NVIDIA GeForce RTX 5080 Laptop GPU", "32.0.15.9202"); }, new[] { "nvidia_dell_rtx50=Fixed" });
            pc("Legion Pro 5, ancien VBIOS", f => { f.SystemModel = "LENOVO 83LT0001US Legion Pro 5 16ADR10"; vbios(f, "98.06.34.00.DD"); }, new[] { "nvidia_legion_rtx50_vbios=Affected" });
            pc("Legion Pro 5, nouveau VBIOS", f => { f.SystemModel = "LENOVO 83LT0001US Legion Pro 5 16ADR10"; vbios(f, "98.06.34.40.AB"); }, new[] { "nvidia_legion_rtx50_vbios=Fixed" });
            pc("Legion Pro 5, VBIOS illisible", f => { f.SystemModel = "LENOVO 83LT0001US Legion Pro 5 16ADR10"; vbios(f, null); }, new[] { "nvidia_legion_rtx50_vbios=ToCheck" });
            pc("Ryzen 7 7800X3D, quatre barrettes à 6000", f => { cpu(f, "25-97-2"); f.Board = "ASUSTeK COMPUTER INC. TUF GAMING B650-PLUS"; f.BiosDate = new DateTime(2025, 6, 1); ram(f, 4, 6000, "F5-6000J3038F16G"); }, new[] { "amd_am5_four_sticks=ToCheck", "memory_mixed=NotConcerned" });
            pc("Ryzen 7 7800X3D, quatre barrettes à 3600", f => { cpu(f, "25-97-2"); f.Board = "ASUSTeK COMPUTER INC. TUF GAMING B650-PLUS"; ram(f, 4, 3600, "F5-6000J3038F16G"); }, new[] { "amd_am5_four_sticks=NotConcerned" });
            pc("deux modèles de barrettes", f => { ram(f, 2, 3200, "CMK16GX4M2B3200C16"); ram(f, 2, 3200, "F4-3200C16-8GVKB"); }, new[] { "memory_mixed=ToCheck" });
            pc("portable, RAM soudée et module", f => { ram(f, 2, 3200, "CMK16GX4M2B3200C16"); f.Memory[0].Part = "SOUDEE"; f.Memory[0].Desktop = false; }, new[] { "memory_mixed=NotConcerned" });
            pc("i9-13900K, jeu Unreal planté", f => { cpu(f, "6-183-1"); f.CpuName = "13th Gen Intel(R) Core(TM) i9-13900K"; f.Microcode = 0x12F; f.Crashes.Add(new CrashFact { App = "Game-Win64-Shipping.exe", Time = new DateTime(2026, 12, 1) }); }, new[] { "intel_unreal_worn=ToCheck", "intel_vmin_shift=Fixed" });
            pc("i9-13900K, autre programme planté", f => { cpu(f, "6-183-1"); f.CpuName = "13th Gen Intel(R) Core(TM) i9-13900K"; f.Crashes.Add(new CrashFact { App = "explorer.exe", Time = new DateTime(2026, 12, 1) }); }, new[] { "intel_unreal_worn=NotConcerned" });
            pc("Ryzen 7 5700G et Arc B580", f => { f.CpuName = "AMD Ryzen 7 5700G with Radeon Graphics"; gpu(f, "8086:E20B", "Intel(R) Arc(TM) B580 Graphics", "32.0.101.9261"); }, new[] { "arc_b_ryzen_restart=ToCheck", "arc_b580_lock_screen=ToCheck" });
            pc("Ryzen 7 7800X3D et Arc B580", f => { f.CpuName = "AMD Ryzen 7 7800X3D 8-Core Processor"; gpu(f, "8086:E20B", "Intel(R) Arc(TM) B580 Graphics", "32.0.101.8826"); }, new[] { "arc_b_ryzen_restart=NotConcerned", "arc_b580_lock_screen=Fixed" });
            pc("RX 7800 XT et Radeon intégrée, ancien pilote", f => { gpu(f, "1002:747E", "AMD Radeon RX 7800 XT", "32.0.23033.1002"); gpu(f, "1002:164E", "AMD Radeon(TM) Graphics", "32.0.23033.1002"); }, new[] { "radeon_two_adapters=Affected" });
            pc("RX 7800 XT et Radeon intégrée, 26.8.1", f => { gpu(f, "1002:747E", "AMD Radeon RX 7800 XT", "32.0.31041.1004"); gpu(f, "1002:164E", "AMD Radeon(TM) Graphics", "32.0.31041.1004"); }, new[] { "radeon_two_adapters=Fixed" });
            pc("RX 7800 XT seule, ancien pilote", f => gpu(f, "1002:747E", "AMD Radeon RX 7800 XT", "32.0.23033.1002"), new[] { "radeon_two_adapters=NotConcerned" });
            pc("ThinkPad, SSD à jour", f => { f.SystemModel = "LENOVO 21HD0000US ThinkPad T14 Gen 4"; f.Disks.Add(new DiskFact { Model = "WD PC SN740 SDDQNQD-512G-1201", Firmware = "73117101" }); }, new[] { "lenovo_ssd_firmware=Fixed" });
            pc("ThinkPad, SSD ancien", f => { f.SystemModel = "LENOVO 21HD0000US ThinkPad T14 Gen 4"; f.Disks.Add(new DiskFact { Model = "SAMSUNG MZVL21T0HDLU-00BLL", Firmware = "3L2QGXD7" }); }, new[] { "lenovo_ssd_firmware=ToCheck" });
            pc("Dell, même SSD", f => { f.SystemModel = "Dell Inc. Latitude 5450"; f.Disks.Add(new DiskFact { Model = "WD PC SN740 SDDQNQD-512G-1001", Firmware = "73110000" }); }, new[] { "lenovo_ssd_firmware=NotConcerned" });
            pc("Windows 26200.8524 avec un 0x20001", f => { f.WindowsRevision = 8524; stop(f, 0x20001); }, new[] { "windows_kb5089573=Affected" });
            pc("Windows 26200.8524 sans écran bleu", f => f.WindowsRevision = 8524, new[] { "windows_kb5089573=ToCheck" });
            pc("Windows 26200.8655", f => { f.WindowsRevision = 8655; stop(f, 0x20001); }, new[] { "windows_kb5089573=NotConcerned" });
            pc("9800X3D sur ASRock 4.10", f => { cpu(f, "26-68-0"); f.Board = "ASRock B650M Pro RS WiFi"; f.BiosVersion = "4.10"; }, new[] { "asrock_ryzen_9000=ToCheck" });
        }

        public static void Checks(Action<string, bool> expect, StringBuilder sb)
        {
            Func<IssueCase, IssueState> on = c => KnownIssues.Evaluate(Rule(c), Pc()).State;

            expect("problèmes connus : microcode plus ancien = concerné", on(new IssueCase { cpuId = new[] { "6-183-1" }, microcodeBelow = "0x12B" }) == IssueState.Affected);
            expect("problèmes connus : microcode égal = corrigé", on(new IssueCase { cpuId = new[] { "6-183" }, microcodeBelow = "0x123" }) == IssueState.Fixed);
            expect("problèmes connus : modèle 18 n'est pas 183", on(new IssueCase { cpuId = new[] { "6-18" }, always = true }) == IssueState.NotConcerned);
            var blind = Pc();
            blind.Microcode = null;
            expect("problèmes connus : microcode illisible = à vérifier", KnownIssues.Evaluate(Rule(new IssueCase { microcodeBelow = "0x12B" }), blind).State == IssueState.ToCheck);
            var bios = new IssueCase { biosBefore = "2024-08-01", biosFixedFrom = "2024-12-01" };
            expect("problèmes connus : BIOS antérieur au correctif = concerné", on(bios) == IssueState.Affected);
            var pc = Pc();
            pc.BiosDate = new DateTime(2024, 10, 1);
            expect("problèmes connus : BIOS entre les deux dates = à vérifier", KnownIssues.Evaluate(Rule(bios), pc).State == IssueState.ToCheck);
            expect("problèmes connus : F9 < F10, suffixe bêta non comparé", KnownIssues.CompareBios("F9", "F10") < 0 && KnownIssues.CompareBios("F9a", "F10") == null);
            expect("problèmes connus : numéro NVIDIA comparé", on(new IssueCase { device = new[] { "10DE" }, display = true, driverBelow = "572.83" }) == IssueState.Affected
                && on(new IssueCase { device = new[] { "10DE:2684" }, driverIn = new[] { "572.16" } }) == IssueState.Fixed);
            expect("problèmes connus : autre carte graphique = pas concerné", on(new IssueCase { device = new[] { "1002" }, display = true, always = true }) == IssueState.NotConcerned);
            expect("problèmes connus : firmware inconnu = à vérifier", on(new IssueCase { disk = new[] { "Example" }, firmwareFixed = new[] { "BBB2" } }) == IssueState.ToCheck);
            expect("problèmes connus : version d'un fichier pilote", on(new IssueCase { driverFile = "example.sys", fileBelow = "10.29.0.5714" }) == IssueState.Affected
                && on(new IssueCase { driverFile = "absent.sys", always = true }) == IssueState.NotConcerned);

            // NVIDIA's registry value, as text or in binary
            expect("problèmes connus : VBIOS lu et mis en forme", MachineFacts.VbiosOf("Version98.6.34.0.dd") == "98.06.34.00.DD"
                && MachineFacts.VbiosOf(Encoding.Unicode.GetBytes("Version98.06.34.40.AB\0")) == "98.06.34.40.AB" && MachineFacts.VbiosOf("113-D7120100-102") == null && MachineFacts.VbiosOf(null) == null);

            // Crashes of a scan: recent ones only, events and applications
            DateTime now = new DateTime(2026, 12, 30);
            Func<CrashCategory, string, string, int, CrashEventItem> ev = (cat, code, source, days) => new CrashEventItem { Category = cat, CodeOrId = code, Source = source, Timestamp = now.AddDays(-days) };
            var scan = new ScanResult
            {
                Events = new System.Collections.Generic.List<CrashEventItem> { ev(CrashCategory.BSOD, "0x00000116", "BugCheck", 3), ev(CrashCategory.AppCrash, "Crash c0000005", "Game-Win64-Shipping.exe", 2) },
                OlderEvents = new System.Collections.Generic.List<CrashEventItem> { ev(CrashCategory.BSOD, "0x1000007E", "BugCheck", 20), ev(CrashCategory.BSOD, "0x0000001A", "BugCheck", 45) }
            };
            var found = MachineFacts.CrashesOf(scan, now);
            expect("problèmes connus : crashs des " + MachineFacts.CrashDays + " derniers jours", found.Count == 3 && found[0].App == "Game-Win64-Shipping.exe" && found[1].Code == 0x116 && found[2].Code == 0x7E);

            // The shipped catalogue
            string[] parts = { "cpu", "board", "gpu", "storage", "network", "windows" }, actions = { "bios", "firmware", "driver", "setting", "replacement", "software" };
            var all = KnownIssues.All;
            expect("catalogue : lisible et non vide (" + all.Count + ")", all.Count > 0);
            expect("catalogue : identifiants uniques", all.Select(i => i.id).Distinct().Count() == all.Count);
            foreach (KnownIssue i in all)
            {
                bool texts = new[] { "title", "what", "fix" }.All(f => Localizer.Table("en").ContainsKey("known_issues." + i.id + "." + f) == (f != "fix" || i.ownFix));
                bool web = i.url != null && i.url.StartsWith("https://", StringComparison.Ordinal) && i.sources != null && i.sources.Length > 0 && i.sources.All(u => u.StartsWith("https://", StringComparison.Ordinal));
                bool rules = i.cases != null && i.cases.Length > 0 && i.cases.All(c =>
                    c.cpuName != null || c.cpuId != null || c.board != null || c.system != null || c.device != null || c.deviceName != null || c.disk != null || c.driverFile != null || c.program != null || c.bios != null
                    || c.memorySticks > 0 || c.memoryMixed || c.minBuild > 0 && c.revisionFrom > 0);
                bool regex = true;
                try
                {
                    foreach (IssueCase c in i.cases ?? new IssueCase[0])
                        foreach (string p in new[] { c.cpuName, c.board, c.system, c.deviceName, c.disk, new[] { c.program ?? "", c.bios ?? "", c.crashApp ?? "" } }.Where(a => a != null).SelectMany(a => a)) Regex.IsMatch("", p);
                }
                catch (ArgumentException) { regex = false; }
                if (!(texts && web && rules && regex && parts.Contains(i.part) && actions.Contains(i.action) && (i.evidence == "vendor" || i.evidence == "community") && (i.ownFix || (i.action != "setting" && i.action != "replacement" && i.action != "software")) && !string.IsNullOrEmpty(i.scope)))
                    expect("catalogue : entrée " + i.id + " complète (textes " + texts + ", sources " + web + ", matériel " + rules + ", expressions " + regex + ")", false);
            }

            RealEntries(expect);

            sb.AppendLine();
            sb.AppendLine("=== Problèmes connus sur ce PC ===");
            MachineFacts me = MachineFacts.Current;
            sb.AppendLine("CPU " + me.CpuSignature + " · microcode " + (me.Microcode.HasValue ? "0x" + me.Microcode.Value.ToString("X") : "?") + " · " + me.Board + " · BIOS " + me.BiosVersion
                + " · " + me.Devices.Count + " périphériques, " + me.Disks.Count + " disques, " + me.DriverFiles.Count + " pilotes noyau");
            foreach (DeviceFact d in me.Devices.Where(d => d.IsDisplay)) sb.AppendLine("GPU " + d.Id + " " + d.Name + " " + KnownIssues.DriverNumber(d));
            foreach (IssueResult r in KnownIssues.Evaluate(me).Where(r => r.State != IssueState.NotConcerned)) sb.AppendLine("[" + r.State + "] " + r.Issue.id + " · " + r.Found);
        }
    }
}
