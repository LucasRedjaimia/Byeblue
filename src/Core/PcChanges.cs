using System;
using System.Collections.Generic;
using System.Linq;
using System.Web.Script.Serialization;

namespace WinCrashDoctor
{
    /// <summary>Something changed outside Byeblue (BIOS setting, part): noticed at a scan, or dated by the user.</summary>
    public class PcChange
    {
        public const string Pcie = "pcie";
        /// <summary>What the user can pick.</summary>
        public static readonly string[] Kinds = { Pcie, "ram", "cpu", "gpu", "bios", "part" };

        public static string KindName(string kind)
        {
            switch (kind)
            {
                case Pcie: return Localizer.S("investigation.change_pcie");
                case "ram": return Localizer.S("investigation.change_ram");
                case "cpu": return Localizer.S("investigation.change_cpu");
                case "gpu": return Localizer.S("investigation.change_gpu");
                case "bios": return Localizer.S("investigation.change_bios");
                default: return Localizer.S("investigation.change_part");
            }
        }

        public string Id { get; set; }
        public string Kind { get; set; }
        public DateTime Time { get; set; }
        /// <summary>Dated by the user: only the day is known.</summary>
        public bool DayOnly { get; set; }
        /// <summary>PCIe generations, 0 when unknown.</summary>
        public int From { get; set; }
        public int To { get; set; }
        /// <summary>Written by the user ("CO -20, 105 W"), null when empty.</summary>
        public string Note { get; set; }

        public const int MaxNote = 80;

        /// <summary>One line, no extra spaces, null when there is nothing left.</summary>
        public static string CleanNote(string text)
        {
            string s = string.Join(" ", (text ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
            if (s.Length > MaxNote) s = s.Substring(0, char.IsHighSurrogate(s[MaxNote - 1]) ? MaxNote - 1 : MaxNote).TrimEnd();
            return s.Length == 0 ? null : s;
        }

        /// <summary>Back to a faster link: ends the trial of the slower one, is not a fix to try by itself.</summary>
        [ScriptIgnore]
        public bool OnlyEnds { get { return Kind == Pcie && From > 0 && To > From; } }

        [ScriptIgnore]
        public string Title
        {
            get
            {
                if (Kind == Pcie && To > 0)
                    return From > 0 ? Localizer.F("investigation.change_pcie_from_to", From, To) : Localizer.F("investigation.change_pcie_to", To);
                return KindName(Kind);
            }
        }

        /// <summary>For a forum, in English, with the user's note as written (it goes inside backticks).</summary>
        [ScriptIgnore]
        public string ForumName { get { return ForumKind + (string.IsNullOrEmpty(Note) ? "" : ": " + Note.Replace('`', '\'')); } }

        private string ForumKind
        {
            get
            {
                switch (Kind)
                {
                    case Pcie: return "PCIe speed" + (From > 0 ? " Gen " + From : "") + (To > 0 ? " -> Gen " + To : " changed");
                    case "ram": return "RAM speed changed (EXPO/XMP)";
                    case "cpu": return "CPU tuning changed";
                    case "gpu": return "GPU tuning changed";
                    case "bios": return "BIOS update";
                    default: return "part or cable replaced";
                }
            }
        }
    }

    /// <summary>These changes, and the PCIe limit seen at the last scan.</summary>
    public class PcChangeLog
    {
        private const int MaxChanges = 100;

        public string Gpu { get; set; }
        public int PcieMax { get; set; }
        public List<PcChange> Changes { get; set; }

        public PcChangeLog() { Changes = new List<PcChange>(); }

        private PcChange LastPcie { get { return Changes.Where(c => c.Kind == PcChange.Pcie).OrderBy(c => c.Time).LastOrDefault(); } }

        /// <summary>
        /// Compares the fastest PCIe generation the card may use with the last scan. A BIOS setting only changes with a
        /// restart: the last one is the only date certain to have the new value. True when there is something to save.
        /// </summary>
        public bool SeePcie(string gpu, int max, IEnumerable<DateTime> boots, DateTime now)
        {
            if (max <= 0 || string.IsNullOrEmpty(gpu) || (gpu == Gpu && max == PcieMax)) return false;
            if (gpu == Gpu && PcieMax > 0)
            {
                DateTime boot = (boots ?? new DateTime[0]).Where(b => b <= now).DefaultIfEmpty(now).Max();
                Add(new PcChange { Kind = PcChange.Pcie, Time = boot, From = PcieMax, To = max });
            }
            Gpu = gpu; // another card has its own limit: nothing to compare with
            PcieMax = max;
            return true;
        }

        /// <summary>Dated by the user. A PCIe change already noticed only gets its real date, and the note if there is one.</summary>
        public void AddByHand(string kind, DateTime day, string note = null)
        {
            note = PcChange.CleanNote(note);
            var last = kind == PcChange.Pcie ? LastPcie : null;
            if (last != null && last.To == PcieMax)
            {
                last.Time = day.Date;
                last.DayOnly = true;
                last.Note = note ?? last.Note;
            }
            else Add(new PcChange { Kind = kind, Time = day.Date, DayOnly = true, To = kind == PcChange.Pcie ? PcieMax : 0, Note = note });
        }

        private void Add(PcChange c)
        {
            c.Id = "change:" + Guid.NewGuid().ToString("N");
            Changes.Add(c);
            if (Changes.Count > MaxChanges) Changes = Changes.OrderByDescending(x => x.Time).Take(MaxChanges).ToList();
        }
    }
}
