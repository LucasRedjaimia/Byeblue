using System;
using System.Collections.Generic;
using System.Linq;

namespace WinCrashDoctor
{
    /// <summary>Checks of the investigation on invented histories (part of --detect-selftest).</summary>
    internal static class InvestigationSelfTest
    {
        private static readonly DateTime Now = new DateTime(2026, 12, 20, 20, 0, 0);

        private static DateTime Day(double daysAgo) { return Now.AddDays(-daysAgo); }

        private static CrashEntry Crash(CrashCategory c, double daysAgo, string code)
        {
            return new CrashEntry { Event = new CrashEventItem { Timestamp = Day(daysAgo), Category = c, Source = "test", CodeOrId = code } };
        }

        private static CrashEntry[] Gpu(params double[] daysAgo) { return daysAgo.Select(d => Crash(CrashCategory.GpuDriver, d, "Event 153")).ToArray(); }

        private static RegistryFixItem Fix(string id, FixStatus s) { return new RegistryFixItem { Id = id, Title = id, Status = s }; }

        private static JournalEntry Applied(string id, double daysAgo, double? undoneDaysAgo = null)
        {
            return new JournalEntry { Id = id, FixId = id, Op = id + "_apply", Ok = true, Time = Day(daysAgo), RevertedAt = undoneDaysAgo.HasValue ? Day(undoneDaysAgo.Value) : (DateTime?)null };
        }

        /// <summary>A crash that repeats, with these settings left to try (interface self-test).</summary>
        internal static Investigation WithLeads(params string[] ids) { return Case(Gpu(40, 36, 33, 30), ids.Select(id => Fix(id, FixStatus.Recommended)).ToArray(), new JournalEntry[0]); }

        private static Investigation Case(CrashEntry[] crashes, RegistryFixItem[] fixes, JournalEntry[] journal, params double[] boots)
        {
            return Investigation.Build(crashes, fixes, null, journal, boots.Select(Day), Day(200), Now);
        }

        internal static void Checks(Action<string, bool> expect)
        {
            // ---- Statistics
            expect("enquête : deux crashs ou un seul, jamais de résultat", Investigation.GoalDays(1, 10) == null && Investigation.GoalDays(2, 10) == null);
            int? goal = Investigation.GoalDays(5, 20);
            expect("enquête : l'objectif est le premier jour sous 1 chance sur 20", goal.HasValue
                && Investigation.CalmByChance(5, 20, goal.Value) <= Investigation.Doubt && Investigation.CalmByChance(5, 20, goal.Value - 1) > Investigation.Doubt);
            expect("enquête : plus de deux mois d'attente, pas d'objectif", Investigation.GoalDays(3, 60) == null);
            expect("enquête : aucun jour calme, aucune conclusion", Investigation.CalmByChance(8, 20, 0) == 1);

            // ---- What opens a case
            var fixes = new[] { Fix("mpo", FixStatus.Recommended), Fix("shader_cache", FixStatus.Info), Fix("wu_driver_lock", FixStatus.Optional) };
            expect("enquête : rien sans crash", Case(new CrashEntry[0], fixes, null).Phase == InvestigationPhase.None);
            expect("enquête : un incident GPU isolé ne suffit pas", Case(Gpu(5), fixes, null).Phase == InvestigationPhase.None);
            expect("enquête : un seul écran bleu suffit", Case(new[] { Crash(CrashCategory.BSOD, 3, "0x00000116") }, fixes, null).Family == "gpu");
            expect("enquête : une application qui plante n'ouvre rien", Case(new[] { Crash(CrashCategory.AppCrash, 3, "x"), Crash(CrashCategory.AppCrash, 2, "x") }, fixes, null).Phase == InvestigationPhase.None);
            expect("enquête : erreurs matérielles corrigées ignorées", Case(new[] { Crash(CrashCategory.HardwareWhea, 3, "WHEA 17"), Crash(CrashCategory.HardwareWhea, 2, "WHEA 17") }, fixes, null).Phase == InvestigationPhase.None);

            var inv = Case(Gpu(30, 29.99, 20, 10).Concat(new[] { Crash(CrashCategory.UnexpectedReboot, 5, "Event 41") }).ToArray(), fixes, null);
            expect("enquête : même famille suivie, deux événements dans l'heure = un crash", inv.Family == "gpu" && inv.Crashes.Count == 3 && inv.OtherCrashes == 1);
            expect("enquête : première piste proposée, le verrou de pilote n'est pas un essai", inv.Phase == InvestigationPhase.Open && inv.Next.Fix.Id == "mpo" && inv.Leads.Count == 2);
            var withHags = new[] { Fix("hags", FixStatus.Applied) };
            expect("enquête : HAGS, piste sur AMD seulement", Investigation.Build(Gpu(20, 10), withHags, new HardwareSummary { HasNvidiaGpu = true }, null, null, Day(200), Now).Leads.Count == 0
                && Investigation.Build(Gpu(20, 10), withHags, new HardwareSummary { HasAmdGpu = true }, null, null, Day(200), Now).Leads.Count == 1);
            expect("enquête : journal assez ancien, premier crash connu", inv.FirstIsKnown);
            expect("enquête : journal trop court, premier crash incertain", !Investigation.Build(Gpu(30, 20, 10), fixes, null, null, null, Day(31), Now).FirstIsKnown);
            expect("enquête : dump plus ancien que le journal, compté", Investigation.Build(Gpu(30, 20, 10), fixes, null, null, null, Day(15), Now).Crashes.Count == 3);
            expect("enquête : pas de réglage connu, aucune piste", Case(new[] { Crash(CrashCategory.UnexpectedReboot, 5, "Event 41") }, fixes, null).Phase == InvestigationPhase.NoLead);
            expect("enquête : deux mois sans crash ni essai, terminée", Case(Gpu(100, 90, 80), fixes, null).Phase == InvestigationPhase.None);

            // ---- A trial
            var on = new[] { Fix("mpo", FixStatus.Applied), Fix("shader_cache", FixStatus.Info) };
            var crashes = Gpu(40, 36, 33, 30, 26, 22);
            inv = Case(crashes, on, new[] { Applied("mpo", 20) }, 60, 21);
            expect("enquête : pas de redémarrage depuis, l'essai attend", inv.Phase == InvestigationPhase.AwaitingRestart && inv.Leads[0].State == LeadState.AwaitingRestart);
            inv = Case(crashes, on, new[] { Applied("mpo", 20) }, 60, 21, 3);
            expect("enquête : l'essai part du redémarrage, pas du clic", inv.Phase == InvestigationPhase.Running && inv.CalmDays == 3 && inv.DaysLeft > 0);
            inv = Case(crashes, on, new[] { Applied("mpo", 20) }, 60, 21, 19);
            expect("enquête : calme assez long, « a probablement marché »", inv.Phase == InvestigationPhase.Worked && !inv.TrialUnderWay && inv.Chance <= Investigation.Doubt && inv.Leads[0].State == LeadState.Worked);
            inv = Case(Gpu(24, 22), on, new[] { Applied("mpo", 20) }, 60, 21, 19);
            expect("enquête : deux crashs seulement, jamais de verdict", inv.Phase == InvestigationPhase.Running && inv.DaysLeft == null);

            inv = Case(crashes.Concat(Gpu(8)).ToArray(), on, new[] { Applied("mpo", 20) }, 60, 21, 19);
            expect("enquête : nouveau crash pendant l'essai, piste suivante", inv.Phase == InvestigationPhase.Open && inv.Leads[0].State == LeadState.NotEnough && inv.Next.Fix.Id == "shader_cache");

            // A blue screen is logged after the restart that follows it: with the fix waiting for that very restart, it came before.
            var blue = new[] { Crash(CrashCategory.BSOD, 40, "0x00000116"), Crash(CrashCategory.BSOD, 30, "0x00000116"), Crash(CrashCategory.BSOD, 10 - 2.0 / 1440, "0x00000116") };
            inv = Case(blue, on, new[] { Applied("mpo", 11) }, 60, 10);
            expect("enquête : écran bleu noté après le redémarrage, compté avant l'essai", inv.Phase == InvestigationPhase.Running && inv.Leads[0].State == LeadState.Running);

            inv = Case(crashes, new[] { Fix("mpo", FixStatus.Recommended), on[1] }, new[] { Applied("mpo", 20, 15) }, 60, 21, 19);
            expect("enquête : essai annulé, plus rien en test", inv.Current == null && inv.Leads[0].State == LeadState.Undone);
            inv = Case(crashes, new[] { Fix("mpo", FixStatus.Recommended), on[1] }, new[] { Applied("mpo", 20) }, 60, 21, 19);
            expect("enquête : réglage remis par Windows, aucun résultat annoncé", inv.Phase != InvestigationPhase.Worked && inv.Leads[0].State == LeadState.Undone);
            inv = Case(crashes, on, new[] { Applied("mpo", 5), Applied("shader_cache", 4) }, 60, 3);
            expect("enquête : deux correctifs sans crash entre eux, un seul essai", inv.Trials.Count == 1 && inv.Current.FixIds.Count == 2);
            inv = Case(crashes, on, new[] { Applied("mpo", 50) }, 60);
            expect("enquête : réglage posé avant le premier crash, déjà actif", inv.Trials.Count == 0 && inv.Leads[0].State == LeadState.AlreadyActive);

            string forum = Case(crashes.Concat(Gpu(8)).ToArray(), on, new[] { Applied("mpo", 20) }, 60, 21, 19).ForumLines();
            expect("enquête : résumé pour forum avec dates et essai", forum.Contains("7 crash(es)") && forum.Contains("`mpo`") && forum.Contains("crashed again"));

            ChangeChecks(expect);

            // ---- What changed before
            Func<string, double, SystemChange> change = (n, d) => new SystemChange { Name = n, Date = Day(d) };
            var picked = SystemChanges.Pick(new[]
            {
                change("NVIDIA Graphics Driver 581.57", 31), change("nvidia graphics driver 581.57 ", 31.05), change("9NBLGGH4NNS1-Microsoft.App", 32),
                change("Security Intelligence Update KB2267602", 32), change("Microsoft Visual C++ 2022", 33), change("2026-11 Cumulative Update KB5070000", 35), change("Too old", 70), change("After", 5)
            }, Day(60), Day(30));
            expect("enquête : changements filtrés, sans doublon, le plus proche d'abord", picked.Count == 2 && picked[0].Name.StartsWith("NVIDIA") && picked[1].Name.Contains("KB5070000"));
        }

        /// <summary>Changes made outside Byeblue: PCIe speed noticed at a scan, dates given by the user.</summary>
        private static void ChangeChecks(Action<string, bool> expect)
        {
            const string card = "RTX 5080";
            var boots = new[] { Day(60), Day(20), Day(9) };
            var log = new PcChangeLog();
            expect("changements : première lecture PCIe retenue, rien d'annoncé", log.SeePcie(card, 4, boots, Day(30)) && log.Changes.Count == 0);
            expect("changements : même vitesse PCIe ou lecture ratée, rien à noter", !log.SeePcie(card, 4, boots, Day(29)) && !log.SeePcie(null, 0, boots, Day(29)) && log.PcieMax == 4);
            expect("changements : Gen 4 à Gen 3 noté, daté du dernier démarrage", log.SeePcie(card, 3, boots, Day(19)) && log.Changes.Count == 1
                && log.Changes[0].From == 4 && log.Changes[0].To == 3 && log.Changes[0].Time == Day(20));
            log.AddByHand(PcChange.Pcie, Day(21));
            expect("changements : PCIe déjà vu, la date donnée remplace la date estimée", log.Changes.Count == 1 && log.Changes[0].From == 4 && log.Changes[0].Time == Day(21).Date);
            log.AddByHand(PcChange.Pcie, Day(21), "  riser\r\n gardé ");
            log.AddByHand(PcChange.Pcie, Day(21));
            expect("changements : autre carte graphique, limite non comparée", log.SeePcie("RTX 6090", 5, boots, Now) && log.Changes.Count == 1);
            log.AddByHand("cpu", Day(3), "CO -20, 105 W");
            log.AddByHand("ram", Day(3), " \n ");
            expect("changements : note sur une ligne, gardée si on ne redonne que la date, vide = aucune", log.Changes.Count == 3 && log.Changes[0].Note == "riser gardé"
                && log.Changes[1].Note == "CO -20, 105 W" && log.Changes[2].Note == null);
            expect("changements : note trop longue coupée, sans couper un emoji en deux", PcChange.CleanNote(new string('a', 200)).Length == PcChange.MaxNote
                && PcChange.CleanNote(new string('a', PcChange.MaxNote - 1) + "\U0001F600") == new string('a', PcChange.MaxNote - 1));
            var back = new System.Web.Script.Serialization.JavaScriptSerializer();
            expect("changements : fichier d'avant les notes toujours lisible", back.Deserialize<PcChangeLog>("{\"PcieMax\":3,\"Changes\":[{\"Id\":\"change:1\",\"Kind\":\"cpu\"}]}").Changes[0].Note == null);
            var read = back.Deserialize<PcChangeLog>(back.Serialize(log));
            expect("changements : fichier relu à l'identique", read.PcieMax == 5 && read.Changes[0].Id == log.Changes[0].Id && read.Changes[1].Note == "CO -20, 105 W" && read.Changes[0].DayOnly && History.Local(read.Changes[0].Time) == log.Changes[0].Time);

            var fixes = new[] { Fix("mpo", FixStatus.Recommended) };
            var crashes = Gpu(40, 36, 33, 30, 26, 22, 14.5);
            Func<CrashEntry[], PcChange[], Investigation> with = (c, ch) => Investigation.Build(c, fixes, null, null, new[] { Day(60) }, Day(200), Now, ch);
            Func<string, double, PcChange> byHand = (kind, d) => new PcChange { Id = "change:" + kind + d, Kind = kind, Time = Day(d).Date, DayOnly = true, To = kind == PcChange.Pcie ? 3 : 0 };
            Func<int, int, double, PcChange> seen = (from, to, d) => new PcChange { Id = "change:seen" + d, Kind = PcChange.Pcie, Time = Day(d), From = from, To = to };

            var inv = with(crashes, new[] { byHand(PcChange.Pcie, 14.5) });
            expect("changements : crash du même jour compté avant, essai en cours", inv.Phase == InvestigationPhase.Running && inv.CalmDays == 14 && inv.Leads[0].Change != null
                && inv.Leads[0].State == LeadState.Running && inv.Leads[1].State == LeadState.Later && inv.Next == null);
            inv = with(crashes.Concat(Gpu(5)).ToArray(), new[] { seen(4, 3, 14) });
            expect("changements : nouveau crash après, « n'a pas suffi », piste suivante", inv.Leads[0].State == LeadState.NotEnough && inv.Next.Fix.Id == "mpo");
            inv = with(crashes.Take(6).ToArray(), new[] { seen(4, 3, 21) });
            expect("changements : assez de jours calmes, a probablement marché", inv.Phase == InvestigationPhase.Worked && inv.Leads[0].State == LeadState.Worked);
            inv = with(crashes, new[] { seen(4, 3, 14), seen(3, 4, 10) });
            expect("changements : retour en Gen 4, l'essai Gen 3 se termine sans en ouvrir un autre", inv.Current == null && inv.Trials.Count == 1 && inv.Leads[0].State == LeadState.Undone
                && inv.Leads[0].UndoneAt == Day(10) && inv.Leads.Count == 2);
            inv = with(crashes, new[] { seen(4, 3, 14), seen(3, 4, 10), byHand("part", 10) });
            expect("changements : pièce changée le jour du retour en Gen 4, essai séparé", inv.Trials.Count == 2 && inv.Current != null && inv.Current.FixIds.Single() == "change:part10");
            inv = with(crashes.Take(6).ToArray(), new[] { seen(4, 3, 21), byHand("cpu", 3) });
            expect("changements : crashs déjà arrêtés avant, aucun mérite donné au suivant", inv.AlreadyCalm && inv.Phase == InvestigationPhase.Running && inv.DaysLeft == null && inv.Trials.Count == 2);
            expect("changements : résultat déjà obtenu gardé quand un autre changement commence", inv.Leads[0].State == LeadState.Worked && inv.Leads[1].State == LeadState.Running
                && inv.ForumLines().Contains("17 day(s), until the next change, probably helped"));
            inv = with(crashes.Take(6).Concat(Gpu(1)).ToArray(), new[] { seen(4, 3, 21), byHand("cpu", 3) });
            expect("changements : nouveau crash attribué au dernier changement, pas à celui d'avant", inv.Leads[0].State == LeadState.Worked && inv.Leads[1].State == LeadState.NotEnough
                && inv.Current == null && inv.Phase == InvestigationPhase.Open && inv.Next.Fix.Id == "mpo");
            inv = with(crashes.Take(6).Concat(Gpu(3, 1)).ToArray(), new[] { seen(4, 3, 21), byHand("cpu", 4), byHand("cpu", 2) });
            expect("changements : les crashs reviennent après encore un changement, le premier résultat tombe", inv.Trials.Count == 3 && inv.Leads[0].State == LeadState.NotEnough && inv.Leads[0].CrashedAt == Day(1)
                && inv.Leads[1].CrashedAt == Day(3) && inv.Leads[2].CrashedAt == Day(1));
            inv = with(Gpu(80, 76, 73, 70, 66, 62, 2), new[] { seen(4, 3, 60), byHand("cpu", 40), byHand("gpu", 5) });
            expect("changements : deux résultats gardés, seul le troisième changement est mis en cause", inv.Trials.Count == 3 && inv.Leads[0].State == LeadState.Worked && inv.Leads[1].State == LeadState.Worked
                && inv.Leads[2].State == LeadState.NotEnough);
            inv = with(crashes, new[] { byHand("bios", 50), byHand("ram", 150) });
            expect("changements : avant le premier crash, montré mais pas testé ; trop vieux, ignoré", inv.Trials.Count == 0 && inv.Leads.Count == 2 && inv.Leads[0].State == LeadState.AlreadyActive && inv.Leads[0].Since.HasValue);
            var memory = new[] { Crash(CrashCategory.MemoryExhaustion, 20, "Event 2004"), Crash(CrashCategory.MemoryExhaustion, 15, "Event 2004") };
            expect("changements : PCIe sans rapport avec un manque de mémoire", with(memory, new[] { seen(4, 3, 10) }).Trials.Count == 0);
            inv = Investigation.Build(crashes, new[] { Fix("mpo", FixStatus.Applied) }, null, new[] { new JournalEntry { Op = "restore_snapshot", Ok = true, Time = Day(5) } }, new[] { Day(60) }, Day(200), Now, new[] { seen(4, 3, 14) });
            expect("changements : restaurer le Registre n'annule pas un réglage du BIOS", inv.Current != null && inv.Leads[0].State == LeadState.Running);
            string forum = with(crashes, new[] { seen(4, 3, 14) }).ForumLines();
            expect("changements : résumé pour forum lisible, en anglais", forum.Contains("PCIe speed Gen 4 -> Gen 3") && !forum.Contains("change:"));
            var noted = byHand("cpu", 14);
            noted.Note = "CO `-20`";
            expect("changements : note reprise dans le résumé pour forum, sans casser la mise en forme", with(crashes, new[] { noted }).ForumLines().Contains("tried `CPU tuning changed: CO '-20'`:"));
        }
    }
}
