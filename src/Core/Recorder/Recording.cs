using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace WinCrashDoctor
{
    /// <summary>State of the PC at one moment. NaN: not readable on this PC.</summary>
    public class RecSample
    {
        public DateTime Utc { get; set; }
        /// <summary>File name of the program in the foreground ("game.exe"); never its window title.</summary>
        public string App { get; set; }
        public float Cpu { get; set; }
        /// <summary>Memory promised to programs, in % of what Windows can give (RAM + page file).</summary>
        public float Commit { get; set; }
        public float Gpu { get; set; }
        public float GpuTemp { get; set; }
        /// <summary>Graphics memory in use, %.</summary>
        public float Vram { get; set; }
        /// <summary>What the graphics card draws, watts.</summary>
        public float Watts { get; set; }
        /// <summary>NVIDIA power state: 0 at full speed, 8 at rest.</summary>
        public float PState { get; set; }
        /// <summary>Generation of the PCIe link right now: the driver slows it down by itself when the card is at rest.</summary>
        public float PcieGen { get; set; }
        public float DiskBusy { get; set; }
        /// <summary>Average answer time of the drives, milliseconds.</summary>
        public float DiskMs { get; set; }
        /// <summary>The graphics driver answered before and does not any more.</summary>
        public bool GpuSilent { get; set; }

        public RecSample() { Cpu = Commit = Gpu = GpuTemp = Vram = Watts = PState = PcieGen = DiskBusy = DiskMs = float.NaN; }
        public DateTime Time { get { return Utc.ToLocalTime(); } }
    }

    public enum RecordingKind : byte
    {
        /// <summary>Being written.</summary>
        Live = 0,
        /// <summary>Byeblue was closed normally: nothing to keep.</summary>
        Closed = 1,
        /// <summary>The PC stopped while recording.</summary>
        Cut = 2,
        /// <summary>Copied while the PC kept running (application crash, driver timeout).</summary>
        Kept = 3
    }

    /// <summary>The last minutes before a crash, as the Sentinel recorded them.</summary>
    public class Recording
    {
        public RecordingKind Kind { get; set; }
        /// <summary>Oldest first, never empty.</summary>
        public List<RecSample> Samples { get; set; }
        public DateTime Start { get { return Samples[0].Time; } }
        public DateTime End { get { return Samples[Samples.Count - 1].Time; } }
        public string App { get { return Samples.Select(s => s.App).LastOrDefault(a => !string.IsNullOrEmpty(a)) ?? ""; } }

        /// <summary>The same recording, stopped at <paramref name="time"/>: what came after a crash says nothing about it.</summary>
        public Recording Until(DateTime time)
        {
            var kept = Samples.Where(s => s.Time <= time).ToList();
            return kept.Count == 0 ? null : new Recording { Kind = Kind, Samples = kept };
        }

        /// <summary>One average per minute, counted back from the end, to compare with a long use; null when too short.</summary>
        public Recording ByMinute()
        {
            DateTime end = Samples[Samples.Count - 1].Utc;
            var list = Samples.GroupBy(s => (int)((end - s.Utc).TotalSeconds / 60)).Where(g => g.Count() >= 10).OrderByDescending(g => g.Key).Select(g => Average(g.ToList())).ToList();
            return list.Count < 3 ? null : new Recording { Kind = Kind, Samples = list };
        }

        /// <summary>The power state and the PCIe generation are steps, not amounts: they have no average and stay unknown.</summary>
        internal static RecSample Average(List<RecSample> list)
        {
            Func<Func<RecSample, float>, float> avg = f => list.Select(f).Where(v => !float.IsNaN(v)).DefaultIfEmpty(float.NaN).Average();
            var last = list[list.Count - 1];
            return new RecSample
            {
                Utc = last.Utc, App = last.App, Cpu = avg(s => s.Cpu), Commit = avg(s => s.Commit), Gpu = avg(s => s.Gpu),
                GpuTemp = avg(s => s.GpuTemp), Vram = avg(s => s.Vram), Watts = avg(s => s.Watts), DiskBusy = avg(s => s.DiskBusy), DiskMs = avg(s => s.DiskMs)
            };
        }

        // ==================== File ====================
        // 64-byte header, then fixed 128-byte records. The live file is written in a loop: a power cut can only damage the
        // record being written, which its checksum gives away.

        internal const int HeaderSize = 64, RecordSize = 128;
        private const int MaxName = 63;
        private static readonly byte[] Magic = Encoding.ASCII.GetBytes("BYEREC01");

        internal static byte[] Header(RecordingKind kind)
        {
            var b = new byte[HeaderSize];
            Magic.CopyTo(b, 0);
            b[8] = (byte)kind;
            return b;
        }

        internal static byte[] Encode(RecSample s)
        {
            var b = new byte[RecordSize];
            BitConverter.GetBytes(s.Utc.Ticks).CopyTo(b, 0);
            b[8] = (byte)(s.GpuSilent ? 1 : 0);
            int at = 16;
            foreach (float v in new[] { s.Cpu, s.Commit, s.Gpu, s.GpuTemp, s.Vram, s.DiskBusy, s.DiskMs }) { BitConverter.GetBytes(v).CopyTo(b, at); at += 4; }
            // Four bytes that were always zero before: zero means unknown, so older recordings stay readable.
            b[44] = Step(s.PState);
            b[45] = Step(s.PcieGen);
            BitConverter.GetBytes((ushort)(s.Watts >= 0 ? Math.Min(ushort.MaxValue, Math.Round(s.Watts) + 1) : 0)).CopyTo(b, 46);
            byte[] name = Encoding.UTF8.GetBytes(s.App ?? "");
            int n = name.Length;
            if (n > MaxName) for (n = MaxName; n > 0 && (name[n] & 0xC0) == 0x80; n--) { } // never half a character
            b[48] = (byte)n;
            Array.Copy(name, 0, b, 49, n);
            BitConverter.GetBytes(Checksum(b, 0)).CopyTo(b, 12);
            return b;
        }

        private static byte Step(float v) { return (byte)(v >= 0 && v < 255 ? v + 1 : 0); }

        internal static RecSample Decode(byte[] b, int o)
        {
            long ticks = BitConverter.ToInt64(b, o);
            if (ticks <= 0 || ticks > DateTime.MaxValue.Ticks || BitConverter.ToUInt32(b, o + 12) != Checksum(b, o) || b[o + 48] > MaxName) return null;
            Func<int, float> f = i => BitConverter.ToSingle(b, o + 16 + 4 * i);
            Func<int, float> known = v => v == 0 ? float.NaN : v - 1;
            return new RecSample
            {
                Utc = new DateTime(ticks, DateTimeKind.Utc), GpuSilent = b[o + 8] == 1, App = Encoding.UTF8.GetString(b, o + 49, b[o + 48]),
                Cpu = f(0), Commit = f(1), Gpu = f(2), GpuTemp = f(3), Vram = f(4), DiskBusy = f(5), DiskMs = f(6),
                PState = known(b[o + 44]), PcieGen = known(b[o + 45]), Watts = known(BitConverter.ToUInt16(b, o + 46))
            };
        }

        /// <summary>FNV-1a over the record, its own four bytes left out.</summary>
        private static uint Checksum(byte[] b, int o)
        {
            uint h = 2166136261;
            for (int i = 0; i < RecordSize; i++) if (i < 12 || i > 15) h = unchecked((h ^ b[o + i]) * 16777619);
            return h;
        }

        /// <summary>Null when this is not a recording, or when it holds nothing readable.</summary>
        internal static Recording Parse(byte[] b)
        {
            if (b == null || b.Length < HeaderSize || !Magic.SequenceEqual(b.Take(Magic.Length)) || b[8] > (byte)RecordingKind.Kept) return null;
            var list = new List<RecSample>();
            for (int o = HeaderSize; o + RecordSize <= b.Length; o += RecordSize)
            {
                var s = Decode(b, o);
                if (s != null) list.Add(s);
            }
            return list.Count == 0 ? null : new Recording { Kind = (RecordingKind)b[8], Samples = list.OrderBy(s => s.Utc).ToList() };
        }

        internal static byte[] ToBytes(RecordingKind kind, IEnumerable<RecSample> samples)
        {
            using (var ms = new MemoryStream())
            {
                ms.Write(Header(kind), 0, HeaderSize);
                foreach (var s in samples) ms.Write(Encode(s), 0, RecordSize);
                return ms.ToArray();
            }
        }

        // ==================== Which crash? ====================

        /// <summary>
        /// Recording of this crash, stopped at the crash; null when there is none. A blue screen or a sudden reboot ends the
        /// recording by itself; the other crashes happen inside one.
        /// </summary>
        /// <param name="boots">Real starts of Windows, used when only the event written after the restart is known.</param>
        public static Recording For(CrashEntry c, IEnumerable<Recording> all, IEnumerable<DateTime> boots)
        {
            var list = (all ?? new Recording[0]).ToList();
            if (c == null || list.Count == 0) return null;
            if (c.Category != CrashCategory.BSOD && c.Category != CrashCategory.UnexpectedReboot)
            {
                // The event can be written a little after the last measurement kept.
                var around = list.Where(r => r.Start <= c.Time && c.Time <= r.End.AddSeconds(90)).OrderBy(r => Math.Abs((r.End - c.Time).TotalSeconds)).FirstOrDefault();
                return around == null ? null : around.Until(c.Time.AddSeconds(2));
            }

            var cuts = list.Where(r => r.Kind == RecordingKind.Cut).OrderByDescending(r => r.End).ToList();
            if (c.Dump != null) return cuts.FirstOrDefault(r => Math.Abs((c.Dump.CrashTime - r.End).TotalMinutes) <= 2);
            // Windows wrote this event after the restart: the recording must be from the session just before, not an older one.
            var starts = (boots ?? new DateTime[0]).OrderBy(b => b).ToList();
            DateTime boot = starts.LastOrDefault(b => b <= c.Time.AddMinutes(1));
            var last = cuts.FirstOrDefault(r => r.End <= c.Time);
            if (last == null) return null;
            if (boot == default(DateTime)) return (c.Time - last.End).TotalMinutes <= 15 ? last : null;
            return last.End <= boot && !starts.Any(b => b > last.End && b < boot) ? last : null;
        }
    }

    public enum RecFactKind { VramFull, MemoryFull, GpuHot, GpuJump, GpuRest, DiskStuck, GpuSilent }

    /// <summary>Something out of the ordinary in the last seconds of a recording. An observation, never a cause.</summary>
    public class RecFact
    {
        public RecFactKind Kind { get; set; }
        public double Value { get; set; }

        public string Text
        {
            get
            {
                string key;
                switch (Kind)
                {
                    case RecFactKind.VramFull: key = "recorder.fact_vramfull"; break;
                    case RecFactKind.MemoryFull: key = "recorder.fact_memoryfull"; break;
                    case RecFactKind.GpuHot: key = "recorder.fact_gpuhot"; break;
                    case RecFactKind.GpuJump: key = "recorder.fact_gpujump"; break;
                    case RecFactKind.GpuRest: key = "recorder.fact_gpurest"; break;
                    case RecFactKind.DiskStuck: key = "recorder.fact_diskstuck"; break;
                    default: key = "recorder.fact_gpusilent"; break;
                }
                return Localizer.F(key, Math.Round(Value));
            }
        }

        public static List<RecFact> Of(Recording r)
        {
            var facts = new List<RecFact>();
            if (r == null || r.Samples.Count < 3) return facts;
            DateTime end = r.Samples[r.Samples.Count - 1].Utc;
            var tail = r.Samples.Where(s => (end - s.Utc).TotalSeconds <= 30).ToList();
            Func<Func<RecSample, float>, double> max = f => tail.Select(f).Where(v => !float.IsNaN(v)).Select(v => (double)v).DefaultIfEmpty(double.NaN).Max();
            Action<RecFactKind, double, bool> add = (k, v, yes) => { if (yes) facts.Add(new RecFact { Kind = k, Value = v }); };

            var quiet = tail.Where(s => s.GpuSilent).ToList();
            add(RecFactKind.GpuSilent, quiet.Count > 0 ? (end - quiet[0].Utc).TotalSeconds : 0, quiet.Count >= 3 && r.Samples.Any(s => !s.GpuSilent && !float.IsNaN(s.Gpu)));
            double vram = max(s => s.Vram), commit = max(s => s.Commit), temp = max(s => s.GpuTemp);
            add(RecFactKind.VramFull, Math.Floor(vram), vram >= 97);
            add(RecFactKind.MemoryFull, Math.Floor(commit), commit >= 95);
            add(RecFactKind.GpuHot, temp, temp >= 90);
            add(RecFactKind.DiskStuck, max(s => s.DiskMs) / 1000, tail.Count(s => s.DiskMs >= 1000) >= 3);

            // From almost idle to full load in a few seconds: where an unstable undervolt or a weak power supply gives up.
            var before = r.Samples.Where(s => (end - s.Utc).TotalSeconds > 12 && (end - s.Utc).TotalSeconds <= 40 && !float.IsNaN(s.Gpu)).ToList();
            double peak = tail.Where(s => (end - s.Utc).TotalSeconds <= 12 && !float.IsNaN(s.Gpu)).Select(s => (double)s.Gpu).DefaultIfEmpty(0).Max();
            add(RecFactKind.GpuJump, peak, before.Count >= 5 && before.Average(s => s.Gpu) < 40 && peak >= 90);
            double rest = SecondsAtRest(r.Samples);
            add(RecFactKind.GpuRest, rest, !double.IsNaN(rest));
            return facts;
        }

        /// <summary>
        /// The opposite of the jump: the card worked, then went back to rest less than a minute before the end (a game was
        /// closed for example). Some cards stop answering at that very moment, when the driver lowers their voltage and slows
        /// the PCIe link down. Seconds between the end of the work and the last answer of the card, NaN when it is not that.
        /// </summary>
        private static double SecondsAtRest(List<RecSample> all)
        {
            const float working = 40, resting = 20;
            var known = all.Where(s => !float.IsNaN(s.Gpu)).ToList();
            int at = known.FindLastIndex(s => s.Gpu >= working);
            if (at < 0 || known.Count - 1 - at < 2) return double.NaN;
            DateTime stop = known[at].Utc;
            if ((all[all.Count - 1].Utc - stop).TotalSeconds > 60) return double.NaN;
            var work = known.Where(s => s.Utc <= stop && (stop - s.Utc).TotalSeconds <= 30).ToList();
            var rest = known.Skip(at + 1).ToList();
            if (work.Count < 10 || work.Average(s => s.Gpu) < working || rest.Average(s => s.Gpu) >= resting) return double.NaN;
            // The load alone can mislead, it is a share of the current speed: what the card draws must have dropped as well.
            float drawn = work.Select(s => s.Watts).Where(v => !float.IsNaN(v)).DefaultIfEmpty(float.NaN).Average(), last = rest[rest.Count - 1].Watts;
            if (!float.IsNaN(drawn) && !float.IsNaN(last) && last > drawn / 2) return double.NaN;
            return (rest[rest.Count - 1].Utc - stop).TotalSeconds;
        }
    }
}
