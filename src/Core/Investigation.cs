using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace WinCrashDoctor
{
    public enum InvestigationPhase
    {
        /// <summary>No crash that repeats: nothing to investigate.</summary>
        None,
        /// <summary>A fix can be tried, none is being tried.</summary>
        Open,
        /// <summary>Applied, but Windows only reads the setting at the next real start.</summary>
        AwaitingRestart,
        Running,
        /// <summary>Quiet for longer than chance would explain (see <see cref="Investigation.CalmByChance"/>).</summary>
        Worked,
        /// <summary>Nothing known left to try.</summary>
        NoLead
    }

    public enum LeadState { Next, Later, AwaitingRestart, Running, Worked, NotEnough, AlreadyActive, Undone }

    /// <summary>One known setting that may help with the crash under investigation.</summary>
    public class InvestigationLead
    {
        public RegistryFixItem Fix { get; set; }
        public LeadState State { get; set; }
        /// <summary>When it was applied, as far as the journal knows.</summary>
        public DateTime? Since { get; set; }
        /// <summary>First crash after it was applied.</summary>
        public DateTime? CrashedAt { get; set; }
        public DateTime? UndoneAt { get; set; }
        /// <summary>Set when it is a change made outside Byeblue, not one of its fixes.</summary>
        public PcChange Change { get; set; }
    }

    /// <summary>One or several fixes under test between two crashes.</summary>
    public class InvestigationTrial
    {
        public List<string> FixIds { get; set; }
        public DateTime AppliedAt { get; set; }
        /// <summary>When the fixes really started to act; null while a restart is missing.</summary>
        public DateTime? Start { get; set; }
        public DateTime? UndoneAt { get; set; }
        public DateTime? CrashedAt { get; set; }
        public bool Open { get { return !UndoneAt.HasValue && !CrashedAt.HasValue; } }
    }

    /// <summary>
    /// Follows one kind of crash over time: how often it comes back, which known settings were tried, and whether the
    /// quiet period since the last one is long enough to mean something. Worked out again at each scan from the Windows
    /// logs and the change journal: nothing else is stored.
    /// </summary>
    public class Investigation
    {
        public const int LookBackDays = 120;
        /// <summary>A quiet period is called a result when chance alone would give it at most once in 20.</summary>
        public const double Doubt = 0.05;
        private const int MaxGoalDays = 60;

        /// <summary>Settings that Windows reads at start-up only.</summary>
        private static readonly HashSet<string> NeedsRestart = new HashSet<string> { "mpo", "tdr", "hags", "amd_ulps", "nvme_hmb", "pagefile_auto" };
        /// <summary>One-off actions: being "applied" says nothing about the past.</summary>
        private static readonly HashSet<string> OneOff = new HashSet<string> { "shader_cache", "sfc_repair" };

        public InvestigationPhase Phase { get; private set; }
        public string Family { get; private set; }
        /// <summary>Most recent crash of this kind.</summary>
        public CrashEntry Latest { get; private set; }
        /// <summary>One date per crash, oldest first (what happens within an hour is the same crash).</summary>
        public List<DateTime> Crashes { get; private set; }
        /// <summary>False when the logs start too late to tell whether older crashes existed.</summary>
        public bool FirstIsKnown { get; private set; }
        /// <summary>Crashes of another kind in the same period.</summary>
        public int OtherCrashes { get; private set; }
        public List<InvestigationTrial> Trials { get; private set; }
        public List<InvestigationLead> Leads { get; private set; }
        public int CalmDays { get; private set; }
        /// <summary>Quiet days still needed for a result; null when there were too few crashes to ever tell.</summary>
        public int? DaysLeft { get; private set; }
        /// <summary>Probability of such a quiet period if the fix changed nothing.</summary>
        public double Chance { get; private set; }
        /// <summary>The crashes had already stopped, with an earlier trial, before the current one: it cannot be the reason.</summary>
        public bool AlreadyCalm { get; private set; }
        private List<PcChange> _changes = new List<PcChange>();

        public DateTime First { get { return Crashes[0]; } }
        /// <summary>The trial being counted. An earlier one that kept its result through a later crash is over.</summary>
        public InvestigationTrial Current { get { return Trials.LastOrDefault(t => t.Open && !(t.Start < Crashes[Crashes.Count - 1])); } }
        /// <summary>A trial still waiting for its result: another setting now would blur it. Once it has one, there is nothing to protect.</summary>
        public bool TrialUnderWay { get { return Phase == InvestigationPhase.AwaitingRestart || Phase == InvestigationPhase.Running; } }
        public InvestigationTrial LastTrial { get { return Trials.LastOrDefault(); } }
        public InvestigationLead Next { get { return Leads.FirstOrDefault(l => l.State == LeadState.Next); } }
        public bool IsLead(string fixId) { return Leads.Any(l => l.Fix.Id == fixId); }

        private Investigation()
        {
            Crashes = new List<DateTime>();
            Trials = new List<InvestigationTrial>();
            Leads = new List<InvestigationLead>();
            Chance = 1;
        }

        // ==================== Statistics ====================

        /// <summary>
        /// Chance of seeing no crash for <paramref name="calm"/> days if the pace of before had not changed. The first
        /// crash only starts the clock, so n crashes leave n-1 of them spread over <paramref name="before"/> days; each had
        /// before / (before + calm) chances of falling before the fix rather than after. Two crashes are never enough.
        /// </summary>
        public static double CalmByChance(int crashes, double before, double calm)
        {
            if (crashes < 2 || calm <= 0) return 1;
            before = Math.Max(1, before);
            return Math.Pow(before / (before + calm), crashes - 1);
        }

        /// <summary>Quiet days needed for a result, null when it would take more than two months.</summary>
        public static int? GoalDays(int crashes, double before)
        {
            if (crashes < 3) return null;
            double days = Math.Max(1, before) * (Math.Pow(1 / Doubt, 1.0 / (crashes - 1)) - 1);
            return days > MaxGoalDays ? (int?)null : Math.Max(3, (int)Math.Ceiling(days));
        }

        // ==================== Kinds of crash ====================

        /// <summary>Crashes that share a cause worth following together; null for what cannot be investigated.</summary>
        internal static string FamilyOf(CrashEntry e)
        {
            switch (e.Category)
            {
                case CrashCategory.BSOD:
                    uint stop = CrashCatalog.StopCode(e);
                    if (CrashCatalog.IsGpuCrash(e)) return "gpu";
                    return stop == 0 ? "stop" : "stop:" + (stop & ~0x10000000u).ToString("X");
                case CrashCategory.GpuDriver: return "gpu";
                case CrashCategory.UnexpectedReboot: return e.Event != null && e.Event.DuringSleep ? "sleep" : "reboot";
                case CrashCategory.StorageNvme: return "storage:" + (e.Event != null ? e.Event.CodeOrId : "");
                case CrashCategory.HardwareWhea:
                    string code = e.Event != null ? e.Event.CodeOrId ?? "" : "";
                    // Corrected errors are not crashes, and a security chip error is another story.
                    if (code.StartsWith("TPM", StringComparison.Ordinal) || code == "WHEA 17" || code == "WHEA 19" || code == "WHEA 47") return null;
                    return code.StartsWith("NDIS", StringComparison.Ordinal) ? "network" : "hardware";
                case CrashCategory.MemoryExhaustion: return "memory";
                default: return null;
            }
        }

        /// <summary>
        /// Windows writes a blue screen or a sudden reboot in its log at the next start: the crash itself was before it.
        /// </summary>
        private static DateTime RealTime(CrashEntry e, List<DateTime> boots)
        {
            if (e.Category != CrashCategory.BSOD && e.Category != CrashCategory.UnexpectedReboot) return e.Time;
            DateTime boot = boots.LastOrDefault(b => b <= e.Time);
            return boot != default(DateTime) && (e.Time - boot).TotalMinutes <= 15 ? boot.AddMinutes(-1) : e.Time;
        }

        private sealed class Case
        {
            public string Family;
            public List<CrashEntry> Entries;
            public List<DateTime> Dates;
            public double Weight;
        }

        // ==================== Build ====================

        /// <param name="entries">Crashes of the look-back period.</param>
        /// <param name="boots">Real starts of Windows (a "fast startup" is not one); empty when unknown.</param>
        /// <param name="logStart">Oldest entry of the System log.</param>
        /// <param name="changes">Changes made outside Byeblue.</param>
        public static Investigation Build(IEnumerable<CrashEntry> entries, IEnumerable<RegistryFixItem> fixes, HardwareSummary hw,
                                          IEnumerable<JournalEntry> journal, IEnumerable<DateTime> boots, DateTime logStart, DateTime now,
                                          IEnumerable<PcChange> changes = null)
        {
            var inv = new Investigation();
            var starts = (boots ?? new DateTime[0]).OrderBy(b => b).ToList();
            // A dump can be older than the log: it still counts, only "nothing before the first crash" depends on the log.
            DateTime since = now.AddDays(-LookBackDays), logged = logStart > since ? logStart : since;

            var cases = (entries ?? new CrashEntry[0])
                .Where(e => e.Time >= since && e.Time <= now.AddMinutes(5))
                .Select(e => new { Entry = e, Family = FamilyOf(e) })
                .Where(x => x.Family != null)
                .GroupBy(x => x.Family)
                .Select(g =>
                {
                    var list = g.Select(x => x.Entry).OrderBy(e => e.Time).ToList();
                    var dates = new List<DateTime>();
                    foreach (DateTime t in list.Select(e => RealTime(e, starts)).OrderBy(t => t))
                        if (dates.Count == 0 || (t - dates[dates.Count - 1]).TotalMinutes > 60) dates.Add(t);
                    return new Case { Family = g.Key, Entries = list, Dates = dates, Weight = dates.Count * list.Max(e => Stability.Penalty(e.Category)) };
                })
                .OrderByDescending(c => c.Weight).ThenByDescending(c => c.Dates[c.Dates.Count - 1])
                .ToList();

            // One isolated driver hiccup is not a case; one blue screen or sudden reboot is.
            Case chosen = cases.FirstOrDefault(c => c.Dates.Count > 1 || c.Entries.Any(e => Stability.IsSevere(e.Category)));
            if (chosen == null) return inv;

            inv.Family = chosen.Family;
            inv.Crashes = chosen.Dates;
            inv.Latest = chosen.Entries[chosen.Entries.Count - 1];
            inv.FirstIsKnown = (inv.First - logged).TotalDays >= 14;
            inv.OtherCrashes = cases.Where(c => c != chosen).Sum(c => c.Dates.Count);

            var ids = new List<string>();
            foreach (var e in Enumerable.Reverse(chosen.Entries))
                foreach (string id in CrashCatalog.RelatedFixIds(e))
                    if (!ids.Contains(id)) ids.Add(id);
            ids.Remove("wu_driver_lock"); // keeps a driver in place: changes nothing by itself, so there is nothing to test
            // Outside AMD, this button switches the setting one way or the other: "applied" does not mean anything for a trial.
            if (hw == null || !hw.HasAmdGpu || hw.HasNvidiaGpu) ids.Remove("hags");
            var known = (fixes ?? new RegistryFixItem[0]).ToList();
            var leads = ids.Select(id => known.FirstOrDefault(f => f.Id == id))
                           .Where(f => f != null && f.IsApplicableTo(hw) && (f.Status != FixStatus.Info || OneOff.Contains(f.Id))).ToList();

            var log = (journal ?? new JournalEntry[0]).Where(j => j.Ok).OrderBy(j => j.Time).ToList();
            inv.AddChanges(changes, leads, log, since, now);
            inv.BuildTrials(log, new HashSet<string>(leads.Select(f => f.Id)), starts, now);
            // Windows (or something else) put the setting back since: the quiet days no longer say anything about it.
            foreach (var t in inv.Trials.Where(t => t.Open && !t.FixIds.Any(id => OneOff.Contains(id) || leads.Any(f => f.Id == id && f.Status == FixStatus.Applied))))
                t.UndoneAt = now;
            inv.Judge(now);
            inv.BuildLeads(leads, log);

            // Quiet for two months and nothing under test: the story is over.
            if (inv.Current == null && (now - inv.Crashes[inv.Crashes.Count - 1]).TotalDays > 60) return new Investigation();
            return inv;
        }

        /// <summary>
        /// Changes made outside Byeblue are followed like its own fixes: same dates, same rules. They come first in the list.
        /// </summary>
        private void AddChanges(IEnumerable<PcChange> changes, List<RegistryFixItem> leads, List<JournalEntry> log, DateTime since, DateTime now)
        {
            // The speed of the PCIe link says nothing about a PC that runs out of memory.
            var all = (changes ?? new PcChange[0]).Where(c => c.Time >= since && c.Time <= now && !(c.Kind == PcChange.Pcie && Family == "memory")).ToList();
            var at = all.ToDictionary(c => c, c => c.Time);
            foreach (var c in all.Where(c => c.DayOnly))
            {
                // Only the day is known: the change most likely answers what happened that day, so it comes after it.
                var before = Crashes.Concat(all.Where(x => !x.DayOnly).Select(x => x.Time)).Where(t => t.Date == c.Time.Date).ToList();
                if (before.Count > 0) at[c] = before.Max().AddMinutes(1);
            }
            var ordered = all.OrderBy(c => at[c]).ToList();
            for (int i = 0; i < ordered.Count; i++)
            {
                var c = ordered[i];
                if (c.OnlyEnds) continue;
                var later = c.Kind == PcChange.Pcie ? ordered.Skip(i + 1).FirstOrDefault(x => x.Kind == PcChange.Pcie) : null;
                if (later != null && at[c] < First) continue; // came and went before the first crash
                leads.Insert(_changes.Count, new RegistryFixItem { Id = c.Id, Title = c.Title, Status = FixStatus.Applied });
                log.Add(new JournalEntry { Id = c.Id, FixId = c.Id, Op = c.Id + "_apply", Ok = true, Time = at[c], RevertedAt = later != null ? at[later] : (DateTime?)null });
                _changes.Add(c);
            }
            log.Sort((a, b) => a.Time.CompareTo(b.Time));
        }

        private void BuildTrials(List<JournalEntry> log, HashSet<string> leadIds, List<DateTime> boots, DateTime now)
        {
            foreach (var j in log)
            {
                if (j.Op == null || !j.Op.EndsWith("_apply", StringComparison.Ordinal) || !leadIds.Contains(j.FixId) || j.Time < First) continue;
                DateTime? undone = UndoneAt(j, log);
                var cur = LastTrial;
                // Applied while another one was still under test: nobody can tell them apart, they are judged together.
                bool together = cur != null && !(cur.UndoneAt < j.Time) && !Crashes.Any(c => c > (cur.Start ?? cur.AppliedAt) && c < j.Time) && !Concluded(cur, j.Time);
                if (together && cur.FixIds.Contains(j.FixId)) continue;
                if (together)
                {
                    cur.FixIds.Add(j.FixId);
                    cur.AppliedAt = j.Time;
                    if (undone.HasValue && !cur.UndoneAt.HasValue) cur.UndoneAt = undone;
                }
                else
                {
                    cur = new InvestigationTrial { FixIds = new List<string> { j.FixId }, AppliedAt = j.Time, UndoneAt = undone };
                    Trials.Add(cur);
                }
                cur.Start = StartOf(cur, boots);
            }
            var failed = Trials.ToDictionary(t => t, t => CrashAgainst(t));
            foreach (var t in Trials)
            {
                DateTime? crash = failed[t];
                if (crash.HasValue && !(t.UndoneAt < crash)) { t.CrashedAt = crash; t.UndoneAt = null; }
            }
        }

        /// <summary>
        /// First crash that speaks against this trial. Once it had a result and another change came after it, a new crash is
        /// blamed on that change. If crashes come back again after yet another change, the quiet period was not its doing.
        /// </summary>
        private DateTime? CrashAgainst(InvestigationTrial t)
        {
            InvestigationTrial blamed = null;
            foreach (DateTime c in Crashes.Where(c => c > t.Start))
            {
                var suspect = Trials.LastOrDefault(x => x.Start < c && !(x.UndoneAt < c)) ?? t;
                if (suspect == t || (blamed != null && suspect != blamed)) return c;
                blamed = suspect;
            }
            return null;
        }

        private static DateTime? StartOf(InvestigationTrial t, List<DateTime> boots)
        {
            if (boots.Count == 0 || !t.FixIds.Any(NeedsRestart.Contains)) return t.AppliedAt;
            DateTime boot = boots.FirstOrDefault(b => b > t.AppliedAt);
            return boot == default(DateTime) ? (DateTime?)null : boot;
        }

        private static DateTime? UndoneAt(JournalEntry j, List<JournalEntry> log)
        {
            var later = log.FirstOrDefault(x => x.Time > j.Time && (x.Op == j.FixId + "_restore" || (x.Op == "restore_snapshot" && !j.FixId.StartsWith("change:", StringComparison.Ordinal))));
            DateTime? restored = later != null ? later.Time : (DateTime?)null;
            if (!j.RevertedAt.HasValue) return restored;
            return restored.HasValue && restored < j.RevertedAt ? restored : j.RevertedAt;
        }

        /// <summary>Had this trial already given a result at that moment?</summary>
        private bool Concluded(InvestigationTrial t, DateTime at)
        {
            if (!t.Start.HasValue) return false;
            int n = Crashes.Count(c => c <= t.Start.Value);
            int? goal = GoalDays(n, (t.Start.Value - First).TotalDays);
            return goal.HasValue && (at - t.Start.Value).TotalDays >= goal.Value;
        }

        private void Judge(DateTime now)
        {
            CalmDays = Math.Max(0, (int)(now - Crashes[Crashes.Count - 1]).TotalDays);
            var t = Current;
            if (t == null) return;
            if (!t.Start.HasValue) { Phase = InvestigationPhase.AwaitingRestart; return; }

            int before = Crashes.Count(c => c <= t.Start.Value);
            double span = (t.Start.Value - First).TotalDays, calm = (now - t.Start.Value).TotalDays;
            CalmDays = Math.Max(0, (int)calm);
            AlreadyCalm = Trials.TakeWhile(p => p != t).Any(p => p.Start.HasValue && !Crashes.Any(c => c > p.Start.Value && c <= t.Start.Value)
                && Concluded(p, p.UndoneAt < t.AppliedAt ? p.UndoneAt.Value : t.AppliedAt));
            if (AlreadyCalm) { Phase = InvestigationPhase.Running; return; }
            Chance = CalmByChance(before, span, calm);
            int? goal = GoalDays(before, span);
            if (goal.HasValue) DaysLeft = Math.Max(0, (int)Math.Ceiling(goal.Value - calm));
            Phase = goal.HasValue && calm >= goal.Value ? InvestigationPhase.Worked : InvestigationPhase.Running;
        }

        private void BuildLeads(List<RegistryFixItem> fixes, List<JournalEntry> log)
        {
            foreach (var f in fixes)
            {
                var lead = new InvestigationLead { Fix = f, Change = _changes.FirstOrDefault(c => c.Id == f.Id) };
                var t = Trials.LastOrDefault(x => x.FixIds.Contains(f.Id));
                if (t != null)
                {
                    lead.Since = t.Start ?? t.AppliedAt;
                    lead.CrashedAt = t.CrashedAt;
                    lead.UndoneAt = t.UndoneAt;
                    lead.State = t.CrashedAt.HasValue ? LeadState.NotEnough : t.UndoneAt.HasValue ? LeadState.Undone
                        : t != Current ? LeadState.Worked // a later trial only starts once this one has its result
                        : Phase == InvestigationPhase.AwaitingRestart ? LeadState.AwaitingRestart
                        : Phase == InvestigationPhase.Worked ? LeadState.Worked : LeadState.Running;
                }
                else if (f.Status == FixStatus.Applied && !OneOff.Contains(f.Id))
                {
                    var j = log.LastOrDefault(x => x.Op == f.Id + "_apply" && !x.RevertedAt.HasValue);
                    lead.State = LeadState.AlreadyActive;
                    lead.Since = j != null ? j.Time : (DateTime?)null;
                }
                else lead.State = LeadState.Later;
                Leads.Add(lead);
            }
            if (Current != null) return;
            var next = Leads.FirstOrDefault(l => l.State == LeadState.Later);
            if (next != null) next.State = LeadState.Next;
            Phase = next != null ? InvestigationPhase.Open : InvestigationPhase.NoLead;
        }

        // ==================== Summary for a forum (English) ====================

        public string ForumLines()
        {
            if (Phase == InvestigationPhase.None) return "";
            var sb = new StringBuilder();
            sb.AppendLine("**What happened over time** _(followed by Byeblue)_");
            sb.AppendLine("- " + Crashes.Count + " crash(es) of this kind: " + string.Join(", ", Crashes.Select(c => c.ToString("yyyy-MM-dd"))));
            foreach (var t in Trials)
            {
                string result = t.CrashedAt.HasValue ? "crashed again on " + t.CrashedAt.Value.ToString("yyyy-MM-dd")
                    : t.UndoneAt.HasValue ? "undone on " + t.UndoneAt.Value.ToString("yyyy-MM-dd")
                    : !t.Start.HasValue ? "waiting for a restart"
                    : t != Current ? "no crash for " + (int)(Trials[Trials.IndexOf(t) + 1].AppliedAt - t.Start.Value).TotalDays + " day(s), until the next change, probably helped"
                    : "no crash since (" + CalmDays + " day(s))" + (Phase == InvestigationPhase.Worked ? ", probably helped" : ", too early to tell");
                sb.AppendLine("- " + t.AppliedAt.ToString("yyyy-MM-dd") + ", tried `" + string.Join("` + `", t.FixIds.Select(id => _changes.Where(c => c.Id == id).Select(c => c.ForumName).FirstOrDefault() ?? id)) + "`: " + result);
            }
            return sb.ToString();
        }
    }
}
