using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace WinCrashDoctor.Detection
{
    public enum IssueState
    {
        /// <summary>This hardware, with a BIOS / firmware / driver version that has the problem.</summary>
        Affected,
        /// <summary>This hardware, but the version could not be compared, or nothing on the PC tells whether the fix is in place.</summary>
        ToCheck,
        /// <summary>This hardware, with a version that contains the fix.</summary>
        Fixed,
        /// <summary>Other hardware.</summary>
        NotConcerned
    }

    /// <summary>
    /// One documented problem of a precise part (processor, board, graphics card, SSD, network chip) and its published
    /// fix. Texts are the Locales keys known_issues.&lt;id&gt;.title / .what (and .fix); everything else is data.
    /// </summary>
    public sealed class KnownIssue
    {
        public string id { get; set; }
        /// <summary>cpu, board, gpu, storage, network or windows.</summary>
        public string part { get; set; }
        /// <summary>Hardware concerned, as product names (not translated).</summary>
        public string scope { get; set; }
        /// <summary>bios, firmware, driver, setting, replacement or software.</summary>
        public string action { get; set; }
        /// <summary>Version that contains the fix, as shown to the user (not translated). A case may give its own.</summary>
        public string fixedIn { get; set; }
        /// <summary>vendor (the maker or Microsoft published it) or community (reproduced by many, never confirmed).</summary>
        public string evidence { get; set; }
        public string url { get; set; }
        /// <summary>True when the issue has its own .fix text.</summary>
        public bool ownFix { get; set; }
        public string[] sources { get; set; }
        /// <summary>Alternatives: the PC is concerned as soon as one of them matches.</summary>
        public IssueCase[] cases { get; set; }

        private string Key(string field) { return "known_issues." + id + "." + field; }
        public string Title { get { return Localizer.S(Key("title")); } }
        public string What { get { return Localizer.S(Key("what")); } }
        /// <summary>Most fixes are "install that version": a common sentence then, own text only when there is more to say.</summary>
        public string Fix { get { string key = ownFix ? Key("fix") : "known_issues.fix_" + action; return Localizer.S(key); } }

        public FixGroup Group
        {
            get
            {
                switch (part)
                {
                    case "cpu": case "board": return FixGroup.CpuBoard;
                    case "gpu": return FixGroup.Gpu;
                    case "storage": case "network": return FixGroup.StoragePcie;
                    default: return FixGroup.SystemMaint;
                }
            }
        }
    }

    /// <summary>
    /// Which hardware (all the fields given must match; a list matches when one of its values does), then which versions
    /// are bad. With no version test at all the answer is "to check": the app never guesses.
    /// </summary>
    public sealed class IssueCase
    {
        // ---- hardware
        /// <summary>Regular expressions on the processor name.</summary>
        public string[] cpuName { get; set; }
        /// <summary>"family-model" or "family-model-stepping", decimal, as Windows gives them.</summary>
        public string[] cpuId { get; set; }
        /// <summary>Regular expressions on "Manufacturer Product" of the motherboard.</summary>
        public string[] board { get; set; }
        /// <summary>Regular expressions on "Manufacturer Model Version" of the PC.</summary>
        public string[] system { get; set; }
        /// <summary>PCI identifiers "VVVV:DDDD" (or "VVVV" for any device of that vendor).</summary>
        public string[] device { get; set; }
        /// <summary>Regular expressions on the device name; with <see cref="device"/>, both apply to the same device.</summary>
        public string[] deviceName { get; set; }
        /// <summary>Another graphics adapter that must also be there (same format as <see cref="device"/>): "1002" beside a Radeon card.</summary>
        public string[] otherDisplay { get; set; }
        /// <summary>Only graphics adapters.</summary>
        public bool display { get; set; }
        /// <summary>Regular expressions on the drive model.</summary>
        public string[] disk { get; set; }
        /// <summary>A kernel driver installed on the PC ("sprotect.sys").</summary>
        public string driverFile { get; set; }
        /// <summary>Regular expression on the name of an installed program.</summary>
        public string program { get; set; }
        /// <summary>Regular expression on the BIOS version: the family of an HP ("^S79 ") or Lenovo ("^N34") BIOS.</summary>
        public string bios { get; set; }
        /// <summary>At least this many memory sticks.</summary>
        public int memorySticks { get; set; }
        /// <summary>Memory running faster than this, in MT/s.</summary>
        public int memoryAbove { get; set; }
        /// <summary>Desktop memory sticks with different part numbers.</summary>
        public bool memoryMixed { get; set; }
        public int minBuild { get; set; }
        public int maxBuild { get; set; }
        /// <summary>Windows itself has the fix from this revision of the build on (26100.10248 → 10248).</summary>
        public int revisionBelow { get; set; }
        /// <summary>The Windows update that brought the problem has this revision.</summary>
        public int revisionFrom { get; set; }

        // ---- recorded crashes (last MachineFacts.CrashDays days)
        /// <summary>Stop codes ("0x116") of the problem: one of them makes the PC affected, none leaves it "to check".</summary>
        public string[] crash { get; set; }
        /// <summary>Regular expression on the program that crashed. Without such a crash the PC is not concerned.</summary>
        public string crashApp { get; set; }

        // ---- shown instead of the values of the issue (one issue, many models)
        public string fixedIn { get; set; }
        public string url { get; set; }

        // ---- versions with the problem
        public string microcodeBelow { get; set; }
        /// <summary>A BIOS older than this date cannot contain the fix.</summary>
        public string biosBefore { get; set; }
        /// <summary>A BIOS from this date on contains it. Between the two dates: to check.</summary>
        public string biosFixedFrom { get; set; }
        public string biosBelow { get; set; }
        public string[] biosIn { get; set; }
        /// <summary>NVIDIA numbers ("572.83") are compared with the NVIDIA number, others with the Windows version.</summary>
        public string driverFrom { get; set; }
        public string driverBelow { get; set; }
        public string[] driverIn { get; set; }
        /// <summary>VBIOS of the graphics card, as its maker writes it ("98.06.34.00.DD"): with the problem, then with the fix.</summary>
        public string[] vbiosIn { get; set; }
        public string[] vbiosFixed { get; set; }
        public string[] firmwareIn { get; set; }
        /// <summary>Firmware revisions known to contain the fix; any other revision is "to check".</summary>
        public string[] firmwareFixed { get; set; }
        public string fileFrom { get; set; }
        public string fileBelow { get; set; }
        public string[] fileIn { get; set; }
        public string[] programIn { get; set; }
        /// <summary>The problem is in every version: having the part is enough.</summary>
        public bool always { get; set; }
        /// <summary>The published fix is not proven to be enough: a version that has it is "to check", not "fixed".</summary>
        public bool fixUnproven { get; set; }
        /// <summary>The first version with the fix is not known: a version that may have the problem is "to check".</summary>
        public bool affectedUnsure { get; set; }
    }

    public sealed class IssueResult
    {
        public KnownIssue Issue;
        public IssueState State;
        /// <summary>What was read on this PC ("BIOS F31 · 2023-03-01"), empty for other hardware.</summary>
        public string Found = "";
        /// <summary>The case that matched; null for other hardware.</summary>
        public IssueCase Case;
        public string FixedIn { get { return Case != null && Case.fixedIn != null ? Case.fixedIn : Issue.fixedIn; } }
        public string Url { get { return Case != null && Case.url != null ? Case.url : Issue.url; } }
    }

    /// <summary>The catalogue (data/known-issues.json, built into the exe) compared with this PC.</summary>
    public static class KnownIssues
    {
        private sealed class Root { public int schema { get; set; } public string updated { get; set; } public KnownIssue[] issues { get; set; } }

        private static KnownIssue[] _all;
        public static IReadOnlyList<KnownIssue> All
        {
            get
            {
                if (_all == null)
                {
                    try { _all = Parse(ReadEmbedded()); }
                    catch (Exception ex) { Log.Warn(ex, "known-issues.json"); _all = new KnownIssue[0]; }
                }
                return _all;
            }
        }

        internal static string ReadEmbedded()
        {
            using (Stream s = typeof(KnownIssues).Assembly.GetManifestResourceStream("Data.known-issues.json"))
            using (var r = new StreamReader(s, Encoding.UTF8)) return r.ReadToEnd();
        }

        internal static KnownIssue[] Parse(string json)
        {
            return new JavaScriptSerializer { MaxJsonLength = 1 << 20 }.Deserialize<Root>(json).issues;
        }

        /// <summary>Every issue of the catalogue, those this PC has first.</summary>
        public static List<IssueResult> Evaluate(MachineFacts pc)
        {
            return All.Select(i => Evaluate(i, pc)).OrderBy(r => r.State).ToList(); // stable: file order within a state
        }

        /// <summary>State of one issue on this PC, for the one-click fixes that depend on it.</summary>
        public static IssueState StateOf(string id)
        {
            KnownIssue issue = All.FirstOrDefault(i => i.id == id);
            return issue == null ? IssueState.NotConcerned : Evaluate(issue, MachineFacts.Current).State;
        }

        /// <summary>The issues of this PC's hardware that are not known to be fixed, for the AI report and the MCP server.</summary>
        public static string ReportText(IEnumerable<IssueResult> results)
        {
            var sb = new StringBuilder();
            foreach (IssueResult r in (results ?? new IssueResult[0]).Where(r => r.State == IssueState.Affected || r.State == IssueState.ToCheck))
            {
                sb.AppendLine("- [" + (r.State == IssueState.Affected ? "AFFECTED: VERSION OR RECENT CRASH MATCHES" : "SAME HARDWARE, VERSION TO CHECK BY HAND") + "] " + r.Issue.Title
                    + (r.Found.Length > 0 ? " (found: " + r.Found + ")" : "") + (string.IsNullOrEmpty(r.FixedIn) ? "" : " (fixed in: " + r.FixedIn + ")"));
                sb.AppendLine("  " + r.Issue.Fix.Replace("\n", " ") + " Source: " + r.Url);
            }
            return sb.ToString();
        }

        internal static IssueResult Evaluate(KnownIssue issue, MachineFacts pc)
        {
            var best = new IssueResult { Issue = issue, State = IssueState.NotConcerned };
            foreach (IssueCase c in issue.cases)
            {
                IssueResult r;
                try { r = Evaluate(issue, c, pc); }
                catch (Exception ex) { Log.Warn(ex, issue.id); continue; }
                if (r.State < best.State) best = r;
            }
            return best;
        }

        private static bool Any(string[] patterns, string text)
        {
            return patterns == null || patterns.Any(p => Regex.IsMatch(text ?? "", p, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));
        }

        private static bool HasId(string[] ids, DeviceFact d)
        {
            return ids == null || ids.Any(id => (d.Id + ":").StartsWith(id + ":", StringComparison.OrdinalIgnoreCase));
        }

        private static IssueResult Evaluate(KnownIssue issue, IssueCase c, MachineFacts pc)
        {
            var none = new IssueResult { Issue = issue, State = IssueState.NotConcerned };
            if (c.minBuild > 0 && pc.WindowsBuild < c.minBuild) return none;
            if (c.maxBuild > 0 && pc.WindowsBuild > c.maxBuild) return none;
            if (c.revisionBelow > 0 && pc.WindowsRevision >= c.revisionBelow) return none;
            if (c.revisionFrom > 0 && pc.WindowsRevision < c.revisionFrom) return none;
            if (c.bios != null && !Any(new[] { c.bios }, pc.BiosVersion)) return none;
            if (!Any(c.cpuName, pc.CpuName) || !Any(c.board, pc.Board) || !Any(c.system, pc.SystemModel)) return none;
            if (c.cpuId != null && !c.cpuId.Any(id => (pc.CpuSignature + "-").StartsWith(id + "-", StringComparison.Ordinal))) return none;

            if (pc.Memory.Count < c.memorySticks) return none;
            if (c.memoryAbove > 0 && !pc.Memory.Any(m => m.Speed > c.memoryAbove)) return none;
            if (c.memoryMixed && !pc.HasMixedMemory) return none;
            CrashFact app = c.crashApp == null ? null : pc.Crashes.FirstOrDefault(x => x.App != null && Any(new[] { c.crashApp }, x.App));
            if (c.crashApp != null && app == null) return none;

            // Several graphics cards or drives: the worst one speaks.
            List<DeviceFact> devices = null;
            if (c.device != null || c.deviceName != null || c.display)
            {
                devices = pc.Devices.Where(d => (!c.display || d.IsDisplay) && Any(c.deviceName, d.Name)
                    && HasId(c.device, d)
                    && (c.otherDisplay == null || pc.Devices.Any(o => o != d && o.IsDisplay && HasId(c.otherDisplay, o)))).ToList();
                if (devices.Count == 0) return none;
            }
            List<DiskFact> disks = null;
            if (c.disk != null)
            {
                disks = pc.Disks.Where(d => Any(c.disk, d.Model)).ToList();
                if (disks.Count == 0) return none;
            }
            string file = null;
            if (c.driverFile != null && !pc.DriverFiles.TryGetValue(c.driverFile, out file)) return none;

            List<KeyValuePair<string, string>> programs = null;
            if (c.program != null)
            {
                programs = pc.Programs.Where(p => Any(new[] { c.program }, p.Key)).ToList();
                if (programs.Count == 0) return none;
            }

            // One answer per version test: true = bad, false = contains the fix, null = unknown.
            var tests = new List<KeyValuePair<bool?, string>>();
            Action<bool?, string> test = (bad, found) => tests.Add(new KeyValuePair<bool?, string>(bad, found));

            if (c.microcodeBelow != null)
                test(pc.Microcode.HasValue ? pc.Microcode.Value < Hex(c.microcodeBelow) : (bool?)null,
                     pc.Microcode.HasValue ? "microcode 0x" + pc.Microcode.Value.ToString("X", CultureInfo.InvariantCulture) : "");
            string bios = ("BIOS " + pc.BiosVersion + (pc.BiosDate.HasValue ? " (" + pc.BiosDate.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ")" : "")).Trim();
            if (c.biosBefore != null || c.biosFixedFrom != null)
            {
                bool? bad = null;
                if (pc.BiosDate.HasValue && c.biosBefore != null && pc.BiosDate.Value < Day(c.biosBefore)) bad = true;
                else if (pc.BiosDate.HasValue && c.biosFixedFrom != null && pc.BiosDate.Value >= Day(c.biosFixedFrom)) bad = false;
                test(bad, bios);
            }
            if (c.biosBelow != null) { int? cmp = CompareBios(pc.BiosVersion, c.biosBelow); test(cmp.HasValue ? cmp.Value < 0 : (bool?)null, bios); }
            if (c.biosIn != null) test(c.biosIn.Contains(pc.BiosVersion ?? "", StringComparer.OrdinalIgnoreCase), bios);
            if (devices != null)
                foreach (DeviceFact d in devices)
                {
                    string v = DriverNumber(d);
                    string found = d.Name + (v != null ? " · " + v : "");
                    if (c.vbiosIn != null || c.vbiosFixed != null)
                    {
                        bool? old = null;
                        if (d.Vbios != null && c.vbiosIn != null && c.vbiosIn.Contains(d.Vbios, StringComparer.OrdinalIgnoreCase)) old = true;
                        else if (d.Vbios != null && c.vbiosFixed != null && c.vbiosFixed.Contains(d.Vbios, StringComparer.OrdinalIgnoreCase)) old = false;
                        test(old, d.Name + (d.Vbios != null ? " · VBIOS " + d.Vbios : ""));
                        continue;
                    }
                    if (c.driverBelow == null && c.driverIn == null && c.driverFrom == null) { test(null, found); continue; }
                    bool? bad = null;
                    if (v != null)
                    {
                        bad = c.driverIn != null && c.driverIn.Contains(v, StringComparer.OrdinalIgnoreCase);
                        if (bad == false && (c.driverBelow != null || c.driverFrom != null))
                            bad = (c.driverBelow == null || CompareVersions(v, c.driverBelow) < 0) && (c.driverFrom == null || CompareVersions(v, c.driverFrom) >= 0);
                    }
                    test(bad, found);
                }
            if (disks != null)
                foreach (DiskFact d in disks)
                {
                    string found = d.Model + (string.IsNullOrEmpty(d.Firmware) ? "" : " · " + d.Firmware);
                    bool? bad = null;
                    if (!string.IsNullOrEmpty(d.Firmware))
                    {
                        if (c.firmwareIn != null && c.firmwareIn.Contains(d.Firmware, StringComparer.OrdinalIgnoreCase)) bad = true;
                        else if (c.firmwareFixed != null && c.firmwareFixed.Contains(d.Firmware, StringComparer.OrdinalIgnoreCase)) bad = false;
                        else if (c.firmwareIn != null && c.firmwareFixed == null) bad = false; // the maker gave the list of bad revisions
                    }
                    test(bad, found);
                }
            if (c.driverFile != null)
            {
                string v = pc.FileVersionOf(file);
                bool? bad = null;
                if (v != null && (c.fileIn != null || c.fileBelow != null))
                    bad = c.fileIn != null && c.fileIn.Contains(v)
                       || c.fileBelow != null && CompareVersions(v, c.fileBelow) < 0 && (c.fileFrom == null || CompareVersions(v, c.fileFrom) >= 0);
                test(bad, c.driverFile + (v != null ? " " + v : ""));
            }
            if (programs != null)
                foreach (KeyValuePair<string, string> p in programs)
                    test(c.programIn == null ? (bool?)null : c.programIn.Contains(p.Value), (p.Key + " " + p.Value).Trim());
            if (c.memorySticks > 0 || c.memoryAbove > 0 || c.memoryMixed) test(null, pc.MemoryText);
            if (c.crash != null)
            {
                CrashFact stop = pc.Crashes.FirstOrDefault(x => x.Code != 0 && c.crash.Any(code => Hex(code) == x.Code));
                if (stop != null) test(true, "0x" + stop.Code.ToString("X", CultureInfo.InvariantCulture) + " · " + stop.Day);
            }
            if (app != null) test(null, app.App + " · " + app.Day);
            if (tests.Count == 0) test(null, "");

            // A condition on the BIOS or the microcode decides alone when the part itself carries no version test.
            var known = tests.Where(t => t.Key.HasValue).ToList();
            IssueState state = c.always || known.Any(t => t.Key == true) ? IssueState.Affected
                             : known.Count > 0 ? IssueState.Fixed : IssueState.ToCheck;
            if (state == IssueState.Fixed && c.fixUnproven || state == IssueState.Affected && c.affectedUnsure) state = IssueState.ToCheck;
            // With a crash to match, the parts are shown beside it.
            var shown = state == IssueState.ToCheck || c.always || c.crash != null ? tests : known.Where(t => t.Key == (state == IssueState.Affected)).ToList();
            return new IssueResult { Issue = issue, Case = c, State = state, Found = string.Join(" ; ", shown.Select(t => t.Value).Where(s => s.Length > 0).Distinct()) };
        }

        /// <summary>The number the maker uses: "595.59" for NVIDIA graphics, the Windows version otherwise.</summary>
        internal static string DriverNumber(DeviceFact d)
        {
            if (string.IsNullOrEmpty(d.DriverVersion)) return null;
            return d.IsDisplay && d.Id.StartsWith("10DE:", StringComparison.OrdinalIgnoreCase) ? DetectionChecks.NvidiaVersion(d.DriverVersion) : d.DriverVersion;
        }

        private static uint Hex(string s) { return uint.Parse(s.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture); }
        private static DateTime Day(string s) { return DateTime.ParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture); }

        /// <summary>Dotted numbers, field by field ("32.0.15.9559", "572.83").</summary>
        internal static int CompareVersions(string a, string b)
        {
            long[] x = Numbers(a), y = Numbers(b);
            for (int i = 0; i < Math.Max(x.Length, y.Length); i++)
            {
                int c = (i < x.Length ? x[i] : 0).CompareTo(i < y.Length ? y[i] : 0);
                if (c != 0) return c;
            }
            return 0;
        }

        private static long[] Numbers(string s) { return Regex.Matches(s, @"\d+").Cast<Match>().Select(m => long.Parse(m.Value, CultureInfo.InvariantCulture)).ToArray(); }

        /// <summary>
        /// BIOS versions of one maker ("F31", "1654", "3.25"). HP writes "S79 Ver. 01.17.00" and Lenovo "N34ET43W (1.43 )":
        /// only the number counts, the family being chosen by <see cref="IssueCase.bios"/>. Null when the two are not
        /// written the same way (beta suffix, other numbering): no conclusion is better than a wrong one.
        /// </summary>
        internal static int? CompareBios(string mine, string wanted)
        {
            Match m = Regex.Match(mine ?? "", @"^[A-Z]\d\d Ver\. ([\d.]+)\s*$|^[A-Z0-9]{8} \(\s*([\d.]+)\s*\)$");
            if (m.Success) mine = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
            Func<string, string> shape = s => Regex.Replace((s ?? "").Trim().ToUpperInvariant(), @"\d+", "0");
            if (string.IsNullOrWhiteSpace(mine) || shape(mine) != shape(wanted)) return null;
            return CompareVersions(mine, wanted);
        }
    }
}
