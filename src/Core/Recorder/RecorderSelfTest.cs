using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace WinCrashDoctor
{
    /// <summary>Checks of the crash recorder (part of --detect-selftest): file format, which crash, what is unusual.</summary>
    internal static class RecorderSelfTest
    {
        private static readonly DateTime End = new DateTime(2026, 12, 20, 21, 14, 0, DateTimeKind.Local);

        /// <summary>One sample every two seconds, the last one at <paramref name="end"/>; <paramref name="set"/> gets the seconds left.</summary>
        internal static List<RecSample> Minutes(DateTime end, int minutes, Action<RecSample, double> set = null, string app = "jeu.exe")
        {
            var list = new List<RecSample>();
            for (int left = minutes * 60 - 2; left >= 0; left -= 2)
            {
                var s = new RecSample { Utc = end.ToUniversalTime().AddSeconds(-left), App = app, Cpu = 40, Commit = 55, Gpu = 95, GpuTemp = 70, Vram = 70, DiskBusy = 5, DiskMs = 1 };
                if (set != null) set(s, left);
                list.Add(s);
            }
            return list;
        }

        private static Recording Rec(RecordingKind kind, DateTime end, Action<RecSample, double> set = null) { return new Recording { Kind = kind, Samples = Minutes(end, 10, set) }; }

        private static CrashEntry Event(CrashCategory c, DateTime t) { return new CrashEntry { Event = new CrashEventItem { Category = c, Timestamp = t, Source = "test", CodeOrId = "1" } }; }

        private static string Facts(Action<RecSample, double> set) { return string.Join(",", RecFact.Of(Rec(RecordingKind.Cut, End, set)).Select(f => f.Kind)); }

        internal static void Checks(Action<string, bool> expect)
        {
            // ---- File
            var one = new RecSample { Utc = End.ToUniversalTime(), App = "Jeu été.exe", Gpu = 97.5f, DiskMs = 3, GpuSilent = true };
            var back = Recording.Decode(Recording.Encode(one), 0);
            expect("enregistreur : une mesure relue à l'identique, l'inconnu reste inconnu", back != null && back.Utc == one.Utc && back.App == one.App && back.Gpu == 97.5f && back.DiskMs == 3 && back.GpuSilent && float.IsNaN(back.GpuTemp));
            one.Watts = 21.4f; one.PState = 8; one.PcieGen = 1;
            back = Recording.Decode(Recording.Encode(one), 0);
            expect("enregistreur : watts, état d'énergie et lien PCIe relus", back.Watts == 21 && back.PState == 8 && back.PcieGen == 1 && back.App == one.App && back.DiskMs == 3);
            one.Watts = 0; one.PState = 0; one.PcieGen = float.NaN;
            back = Recording.Decode(Recording.Encode(one), 0);
            expect("enregistreur : 0 W et P0 ne sont pas pris pour l'inconnu", back.Watts == 0 && back.PState == 0 && float.IsNaN(back.PcieGen));
            byte[] older = Recording.Encode(new RecSample { Utc = one.Utc, App = "jeu.exe", Gpu = 50 });
            back = Recording.Decode(older, 0);
            expect("enregistreur : fichier d'une version précédente lisible, sans valeur inventée", older.Skip(44).Take(4).All(v => v == 0) && back.Gpu == 50 && float.IsNaN(back.Watts) && float.IsNaN(back.PState) && float.IsNaN(back.PcieGen));
            string longName = Recording.Decode(Recording.Encode(new RecSample { Utc = one.Utc, App = new string('é', 60) }), 0).App;
            expect("enregistreur : nom trop long coupé sans demi-caractère", longName.Length == 31 && longName.All(ch => ch == 'é'));
            var bytes = Recording.ToBytes(RecordingKind.Cut, Minutes(End, 1));
            bytes[Recording.HeaderSize + 20] ^= 0xFF;
            var parsed = Recording.Parse(bytes);
            expect("enregistreur : une mesure abîmée est écartée, les autres restent", parsed != null && parsed.Samples.Count == 29);
            expect("enregistreur : autre fichier refusé", Recording.Parse(new byte[4096]) == null && Recording.Parse(new byte[3]) == null && Recording.Parse(null) == null);

            DateTime t = End.ToUniversalTime();
            expect("enregistreur : arrêt du PC reconnu au redémarrage de Windows, gardé si l'horloge a reculé",
                CrashRecorder.PcStoppedAfter(t, t.AddSeconds(20), t.AddMinutes(1)) && !CrashRecorder.PcStoppedAfter(t, t.AddHours(-3), t.AddMinutes(1)) && CrashRecorder.PcStoppedAfter(t, t.AddYears(-6), t.AddYears(-6).AddMinutes(1)));

            // ---- Is it really recording?
            int ago;
            expect("enregistreur : dernière mesure récente, il enregistre", CrashRecorder.HealthOf(t.AddSeconds(-2), t.AddHours(-1), t, out ago) == RecorderHealth.Recording && ago == 2);
            expect("enregistreur : plus de mesure depuis une minute, signalé", CrashRecorder.HealthOf(t.AddMinutes(-1), t.AddHours(-1), t, out ago) == RecorderHealth.Stopped);
            expect("enregistreur : vient de démarrer, puis jamais de mesure (fichier pris par un autre Byeblue)", CrashRecorder.HealthOf(null, t.AddSeconds(-3), t, out ago) == RecorderHealth.Starting
                && CrashRecorder.HealthOf(null, t.AddMinutes(-1), t, out ago) == RecorderHealth.Stopped);

            // ---- Which crash
            var cut = Rec(RecordingKind.Cut, End);
            DateTime boot = End.AddMinutes(1);
            var reboot = Event(CrashCategory.UnexpectedReboot, boot.AddSeconds(5));
            expect("enregistreur : arrêt brutal relié à la session d'avant", Recording.For(reboot, new[] { cut }, new[] { boot }) == cut);
            expect("enregistreur : PC rallumé le lendemain, toujours relié", Recording.For(Event(CrashCategory.UnexpectedReboot, End.AddHours(14)), new[] { cut }, new[] { End.AddHours(14) }) == cut);
            expect("enregistreur : un démarrage entre les deux, pas relié", Recording.For(reboot, new[] { cut }, new[] { End.AddSeconds(20), boot }) == null);
            expect("enregistreur : pas de démarrage connu, seulement si c'est proche", Recording.For(reboot, new[] { cut }, null) == cut && Recording.For(Event(CrashCategory.UnexpectedReboot, End.AddHours(2)), new[] { cut }, null) == null);
            var dump = new CrashEntry { Event = Event(CrashCategory.BSOD, boot).Event, Dump = new MinidumpReportItem { CrashTime = End.AddSeconds(1) } };
            expect("enregistreur : dump daté du crash", Recording.For(dump, new[] { cut }, null) == cut);
            dump.Dump.CrashTime = End.AddMinutes(-30);
            expect("enregistreur : dump d'un autre moment, pas relié", Recording.For(dump, new[] { cut }, new[] { boot }) == null);
            var app = Recording.For(Event(CrashCategory.AppCrash, End.AddMinutes(-3)), new[] { Rec(RecordingKind.Kept, End) }, null);
            expect("enregistreur : application qui plante, arrêté au crash", app != null && Math.Abs((app.End - End.AddMinutes(-3)).TotalSeconds) <= 2);
            expect("enregistreur : crash en dehors, pas relié", Recording.For(Event(CrashCategory.AppCrash, End.AddMinutes(-30)), new[] { Rec(RecordingKind.Kept, End) }, null) == null);

            // ---- What is unusual
            expect("enregistreur : rien d'inhabituel en jeu", Facts(null) == "");
            expect("enregistreur : mémoire graphique pleine à la fin", Facts((s, left) => { if (left < 20) s.Vram = 99; }) == "VramFull");
            expect("enregistreur : pleine deux minutes avant seulement, pas signalé", Facts((s, left) => { if (left > 120) s.Vram = 99; }) == "");
            expect("enregistreur : saut de charge", Facts((s, left) => { s.Gpu = left > 6 ? 8 : 99; }) == "GpuJump");
            expect("enregistreur : carte muette avant l'arrêt", Facts((s, left) => { if (left < 12) { s.GpuSilent = true; s.Gpu = s.GpuTemp = s.Vram = float.NaN; } }) == "GpuSilent");
            expect("enregistreur : disque bloqué, une seule mesure ne suffit pas", Facts((s, left) => { if (left < 8) s.DiskMs = 2500; }) == "DiskStuck" && Facts((s, left) => { if (left < 1) s.DiskMs = 2500; }) == "");
            expect("enregistreur : aucune mesure de carte graphique, aucune conclusion", Facts((s, left) => { s.Gpu = s.GpuTemp = s.Vram = float.NaN; }) == "");

            // Game closed 20 seconds before the end: 150 W, then 21 W.
            Action<RecSample, double> closed = (s, left) => { bool game = left > 20; s.Gpu = game ? 62 : 4; s.Watts = game ? 150 : 21; s.PState = game ? 0 : 8; s.PcieGen = game ? 4 : 1; };
            expect("enregistreur : retour au repos juste après un jeu", Facts(closed) == "GpuRest");
            expect("enregistreur : retour au repos, durée comptée", Math.Abs(RecFact.Of(Rec(RecordingKind.Cut, End, closed)).Single().Value - 22) < 0.01);
            expect("enregistreur : retour au repos puis carte muette, les deux", Facts((s, left) => { closed(s, left); if (left < 10) { s.GpuSilent = true; s.Gpu = s.GpuTemp = s.Vram = s.Watts = s.PState = s.PcieGen = float.NaN; } }) == "GpuSilent,GpuRest");
            expect("enregistreur : retour au repos sans les watts (autres cartes)", Facts((s, left) => { s.Gpu = left > 20 ? 62 : 4; }) == "GpuRest");
            expect("enregistreur : jeu fermé depuis plus d'une minute, pas signalé", Facts((s, left) => { s.Gpu = left > 80 ? 62 : 4; }) == "");
            expect("enregistreur : PC au repos tout du long, pas signalé", Facts((s, left) => { s.Gpu = 4; s.Watts = 21; }) == "");
            expect("enregistreur : bref pic sur le bureau, pas signalé", Facts((s, left) => { s.Gpu = left > 20 && left < 26 ? 70 : 4; }) == "");
            expect("enregistreur : charge en baisse mais carte toujours à pleine puissance, pas signalé", Facts((s, left) => { s.Gpu = left > 20 ? 62 : 15; s.Watts = 150; }) == "");
            var mean = Recording.Average(Minutes(End, 1, closed));
            expect("enregistreur : watts en moyenne, pas l'état d'énergie ni le lien", mean.Watts > 21 && mean.Watts < 150 && float.IsNaN(mean.PState) && float.IsNaN(mean.PcieGen));

            // ---- Before / since
            var usage = Enumerable.Range(0, 40).Select(i => new RecSample { Utc = End.ToUniversalTime().AddDays(1).AddMinutes(i), App = "JEU.exe", Gpu = i < 20 ? 60 : 96 }).ToList();
            var since = CrashRecorder.Comparable(usage, "jeu.exe", End);
            expect("enregistreur : depuis l'essai, les dix minutes les plus chargées", since != null && since.Samples.Count == 10 && since.Samples.All(s => s.Gpu == 96));
            expect("enregistreur : moins de dix minutes de suite, pas de comparaison", CrashRecorder.Comparable(usage.Where((s, i) => i % 4 != 0), "jeu.exe", End) == null && CrashRecorder.Comparable(usage, "autre.exe", End) == null);
            expect("enregistreur : dix minutes ramenées à dix moyennes", cut.ByMinute().Samples.Count == 10 && Math.Abs(cut.ByMinute().Samples[0].Gpu - 95) < 0.01);

            Files(expect);
        }

        // ==================== On this PC ====================

        /// <summary>
        /// --recorder-selftest: another process records this PC for 20 seconds, then is killed without warning. Reports what
        /// could be read, what it cost, and whether the recording survived.
        /// </summary>
        internal static int Run(string report)
        {
            var sb = new System.Text.StringBuilder();
            int bad = 0;
            Action<string, bool> expect = (label, ok) => { if (!ok) bad++; sb.AppendLine((ok ? "[OK]   " : "[FAIL] ") + label); };
            string dir = Path.Combine(Path.GetTempPath(), "byeblue-rec-" + Guid.NewGuid().ToString("N"));
            try
            {
                using (var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Elevation.ExePath, "--recorder-selftest-child \"" + dir + "\"") { UseShellExecute = false }))
                {
                    System.Threading.Thread.Sleep(6000); // start-up is not the cost of recording
                    p.Refresh();
                    double before = p.TotalProcessorTime.TotalMilliseconds;
                    System.Threading.Thread.Sleep(14000);
                    p.Refresh();
                    double percent = (p.TotalProcessorTime.TotalMilliseconds - before) / 140;
                    sb.AppendLine("Processor: " + percent.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " % of one core, memory " + p.PrivateMemorySize64 / 1048576 + " MB (Byeblue alone, without its window)");
                    expect("less than 2 % of one core", percent < 2);
                    p.Kill();
                    p.WaitForExit(5000);
                }
                CrashRecorder.Dir = dir;
                using (var r = new CrashRecorder()) r.Open(DateTime.UtcNow); // as if Windows had just restarted
                var cut = CrashRecorder.All().FirstOrDefault(x => x.Kind == RecordingKind.Cut);
                expect("recording saved after a sudden stop, one sample every two seconds", cut != null && cut.Samples.Count >= 6 && cut.Samples.Count <= 11);
                if (cut != null)
                {
                    foreach (var s in cut.Samples)
                        sb.AppendLine(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:HH:mm:ss}  cpu {1:0}  commit {2:0}  gpu {3:0}  temp {4:0}  vram {5:0}  disk {6:0}  answer {7:0.0} ms  {8:0} W  P{9:0}  PCIe gen {10:0}  {11}{12}",
                            s.Time, s.Cpu, s.Commit, s.Gpu, s.GpuTemp, s.Vram, s.DiskBusy, s.DiskMs, s.Watts, s.PState, s.PcieGen, s.App, s.GpuSilent ? "  GPU SILENT" : ""));
                    expect("processor, memory and drives readable", cut.Samples.Any(s => !float.IsNaN(s.Cpu)) && cut.Samples.Any(s => !float.IsNaN(s.Commit)) && cut.Samples.Any(s => !float.IsNaN(s.DiskBusy)));
                }
            }
            catch (Exception ex) { bad++; sb.AppendLine("[FAIL] " + ex); }
            finally
            {
                CrashRecorder.Dir = null;
                try { Directory.Delete(dir, true); } catch (Exception ex) { Log.Warn(ex, dir); }
            }
            File.WriteAllText(report, sb.ToString(), System.Text.Encoding.UTF8);
            return bad == 0 ? 0 : 1;
        }

        internal static int Record(string dir)
        {
            CrashRecorder.Dir = dir;
            var r = CrashRecorder.Start();
            System.Threading.Thread.Sleep(60000); // killed long before; never left behind if it is not
            r.Dispose();
            return 0;
        }

        /// <summary>Real files, in a temporary folder.</summary>
        private static void Files(Action<string, bool> expect)
        {
            string dir = Path.Combine(Path.GetTempPath(), "byeblue-rec-" + Guid.NewGuid().ToString("N"));
            CrashRecorder.Dir = dir;
            try
            {
                DateTime now = DateTime.Now;
                using (var r = new CrashRecorder())
                {
                    r.Open();
                    int ago;
                    bool before = r.Health(DateTime.UtcNow, out ago) == RecorderHealth.Starting;
                    foreach (var s in Minutes(now, 12)) r.Add(s);
                    expect("enregistreur : l'état suit la dernière mesure écrite", before && r.Health(now.ToUniversalTime().AddSeconds(3), out ago) == RecorderHealth.Recording
                        && r.Health(now.ToUniversalTime().AddMinutes(5), out ago) == RecorderHealth.Stopped);
                    expect("enregistreur : taille fixe", new FileInfo(Path.Combine(dir, "live.rec")).Length == Recording.HeaderSize + CrashRecorder.Slots * Recording.RecordSize);
                    File.Copy(Path.Combine(dir, "live.rec"), Path.Combine(dir, "copy")); // the file as a power cut would leave it
                    r.Keep();
                    r.Add(Minutes(DateTime.Now.AddSeconds(2), 1).Last());
                }
                var all = CrashRecorder.All();
                expect("enregistreur : crash d'une application, copie gardée", all.Count == 1 && all[0].Kind == RecordingKind.Kept && all[0].Samples.Count == CrashRecorder.Slots);
                using (var r = new CrashRecorder()) r.Open();
                expect("enregistreur : fermeture normale, rien de plus", CrashRecorder.All().Count == 1);

                File.Copy(Path.Combine(dir, "copy"), Path.Combine(dir, "live.rec"), true);
                using (var r = new CrashRecorder()) r.Open();
                expect("enregistreur : Byeblue fermé de force sans redémarrage de Windows, pas un crash", CrashRecorder.All().Count == 1);

                File.Copy(Path.Combine(dir, "copy"), Path.Combine(dir, "live.rec"), true);
                using (var r = new CrashRecorder())
                {
                    r.Open(DateTime.UtcNow);
                    var cut = CrashRecorder.All().FirstOrDefault(x => x.Kind == RecordingKind.Cut);
                    expect("enregistreur : arrêt brutal, les dix dernières minutes sauvées dans l'ordre", cut != null && cut.Samples.Count == CrashRecorder.Slots
                        && Math.Abs((cut.End - now).TotalSeconds) < 1 && Math.Abs((cut.Start - now).TotalSeconds + 598) < 1);
                    foreach (var s in Minutes(now.AddMinutes(20), 3)) r.Add(s);
                    foreach (var s in Minutes(now.AddMinutes(30), 3, null, "navigateur.exe")) r.Add(s);
                }
                var usage = CrashRecorder.Usage();
                expect("enregistreur : seuls les programmes déjà vus dans un crash sont suivis", usage.Count >= 2 && usage.All(s => s.App == "jeu.exe"));
            }
            finally
            {
                CrashRecorder.Dir = null;
                try { Directory.Delete(dir, true); } catch (IOException ex) { Log.Warn(ex, dir); }
            }
        }
    }
}
