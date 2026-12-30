using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace WinCrashDoctor
{
    public enum RecorderHealth { Starting, Recording, Stopped }

    /// <summary>
    /// The Sentinel's recorder: every two seconds it writes the state of the PC over the oldest record of a small file, so
    /// the last ten minutes are on the drive when the PC stops. Nothing is kept unless there is a crash, and nothing leaves
    /// the PC. For a program that was in front during a crash, it also notes one line per minute of heavy use, to compare
    /// before and after a fix.
    /// </summary>
    public sealed class CrashRecorder : IDisposable
    {
        public const int PeriodMs = 2000;
        internal const int Slots = 300; // ten minutes
        private const int MaxCut = 30, MaxKept = 20, UsageDays = 90;
        private const float BusyGpu = 20;

        private static string _dir;
        public static string Dir
        {
            get { return _dir ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DumpFinder", "recorder"); }
            internal set { _dir = value; } // self-tests
        }
        private static string LiveFile { get { return Path.Combine(Dir, "live.rec"); } }
        private static string UsageFile { get { return Path.Combine(Dir, "usage.rec"); } }

        private readonly ManualResetEvent _stop = new ManualResetEvent(false);
        private readonly object _lock = new object();
        private FileStream _live;
        private long _keepAt, _lastKept;
        private int _next;
        private HashSet<string> _followed;
        private readonly List<RecSample> _minute = new List<RecSample>();

        private readonly DateTime _startedUtc = DateTime.UtcNow;
        private long _written;

        /// <summary>Is it really recording? Time of the last measurement written, not just the setting.</summary>
        public RecorderHealth Health(DateTime nowUtc, out int secondsAgo)
        {
            long t = Interlocked.Read(ref _written);
            return HealthOf(t == 0 ? (DateTime?)null : new DateTime(t, DateTimeKind.Utc), _startedUtc, nowUtc, out secondsAgo);
        }

        /// <summary>A few missed measurements are normal (busy PC, wake from sleep).</summary>
        internal static RecorderHealth HealthOf(DateTime? lastUtc, DateTime startedUtc, DateTime nowUtc, out int secondsAgo)
        {
            const int patience = 15;
            secondsAgo = lastUtc.HasValue ? Math.Max(0, (int)Math.Round((nowUtc - lastUtc.Value).TotalSeconds)) : 0;
            if (lastUtc.HasValue) return secondsAgo <= patience ? RecorderHealth.Recording : RecorderHealth.Stopped;
            return (nowUtc - startedUtc).TotalSeconds <= patience ? RecorderHealth.Starting : RecorderHealth.Stopped;
        }

        /// <summary>Saves what an interrupted session left, then starts recording.</summary>
        public static CrashRecorder Start()
        {
            if (Localizer.ReadOnlySettings) return null; // screenshot harness never writes
            var r = new CrashRecorder();
            bool open = r.TryOpen(); // here, not on the thread: the first scan must already find the saved recording
            new Thread(() => r.Run(open)) { IsBackground = true, Name = "Crash recorder" }.Start();
            return r;
        }

        /// <summary>False when another copy of Byeblue is recording (its file is locked) or the folder is not writable.</summary>
        private bool TryOpen()
        {
            lock (_lock)
            {
                if (_stop.WaitOne(0)) return false;
                try { Open(); return true; }
                catch (IOException ex) { Log.Info("Recorder waiting: " + ex.Message); }
                catch (Exception ex) { Log.Warn(ex, "recorder"); }
                if (_live != null) _live.Dispose();
                _live = null;
                return false;
            }
        }

        [DllImport("kernel32.dll")] private static extern ulong GetTickCount64();

        /// <summary>
        /// Did the PC itself stop after this measurement? Not when Windows has been running since before it: then only
        /// Byeblue was ended (task manager, update, its own crash), and that is not a crash of the PC. A measurement from the
        /// future means the clock changed: nobody can tell, so the recording is kept.
        /// </summary>
        internal static bool PcStoppedAfter(DateTime lastUtc, DateTime bootUtc, DateTime nowUtc) { return lastUtc <= bootUtc || lastUtc > nowUtc; }

        /// <param name="bootUtc">Start of Windows; only the self-tests give one.</param>
        internal void Open(DateTime? bootUtc = null)
        {
            DateTime now = DateTime.UtcNow, boot = bootUtc ?? now.AddMilliseconds(-(double)GetTickCount64());
            Directory.CreateDirectory(Dir);
            // Written through the Windows cache: a blue screen throws away what is still in memory.
            _live = new FileStream(LiveFile, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read, 4096, FileOptions.WriteThrough);
            var old = new byte[Math.Min(_live.Length, Recording.HeaderSize + Slots * Recording.RecordSize)];
            for (int n = 0, got; n < old.Length && (got = _live.Read(old, n, old.Length - n)) > 0; n += got) { }
            var last = Recording.Parse(old);
            if (last != null && last.Kind == RecordingKind.Live && last.Samples.Count >= 3 && PcStoppedAfter(last.Samples[last.Samples.Count - 1].Utc, boot, now)) Store(RecordingKind.Cut, last.Samples);

            // Full size from the start: later writes only replace data, the file itself never changes.
            byte[] empty = new byte[Recording.HeaderSize + Slots * Recording.RecordSize];
            Recording.Header(RecordingKind.Live).CopyTo(empty, 0);
            _live.Position = 0;
            _live.Write(empty, 0, empty.Length);
            _live.SetLength(empty.Length);
            _live.Flush(true);
            _next = 0;
            _followed = new HashSet<string>(All().Select(x => x.App).Where(a => a.Length > 0), StringComparer.OrdinalIgnoreCase);
            TrimUsage();
        }

        private void Run(bool open)
        {
            try
            {
                while (!open)
                {
                    if (_stop.WaitOne(60000)) return;
                    open = TryOpen();
                }
                using (var probe = new PcProbe())
                    while (!_stop.WaitOne(PeriodMs)) Add(probe.Read());
            }
            catch (Exception ex) { Log.Warn(ex, "recorder"); }
        }

        internal void Add(RecSample s)
        {
            lock (_lock)
            {
                if (_live == null) return;
                _live.Position = Recording.HeaderSize + (_next++ % Slots) * Recording.RecordSize;
                _live.Write(Recording.Encode(s), 0, Recording.RecordSize);
                _live.Flush();
                Interlocked.Exchange(ref _written, s.Utc.Ticks);
                if (_keepAt != 0 && s.Utc.Ticks >= _keepAt)
                {
                    _keepAt = 0;
                    _lastKept = s.Utc.Ticks;
                    var now = ReadLive();
                    if (now != null) { Store(RecordingKind.Kept, now.Samples); if (now.App.Length > 0) _followed.Add(now.App); }
                }
                Follow(s);
            }
        }

        /// <summary>Something crashed while the PC keeps running: the last minutes are copied with the next measurement (at most every five minutes: the copy taken then still holds what came in between).</summary>
        public void Keep()
        {
            lock (_lock)
                if (_keepAt == 0) _keepAt = Math.Max(DateTime.UtcNow.Ticks, _lastKept + 5 * TimeSpan.TicksPerMinute);
        }

        private Recording ReadLive()
        {
            var b = new byte[_live.Length];
            _live.Position = 0;
            for (int n = 0, got; n < b.Length && (got = _live.Read(b, n, b.Length - n)) > 0; n += got) { }
            return Recording.Parse(b);
        }

        private static void Store(RecordingKind kind, List<RecSample> samples)
        {
            string prefix = kind == RecordingKind.Cut ? "cut-" : "kept-";
            File.WriteAllBytes(Path.Combine(Dir, prefix + samples[samples.Count - 1].Utc.ToString("yyyyMMdd-HHmmss") + ".rec"), Recording.ToBytes(kind, samples));
            foreach (string f in Directory.GetFiles(Dir, prefix + "*.rec").OrderByDescending(f => f, StringComparer.Ordinal).Skip(kind == RecordingKind.Cut ? MaxCut : MaxKept)) File.Delete(f);
        }

        /// <summary>Recordings of crashes, any order.</summary>
        public static List<Recording> All()
        {
            var list = new List<Recording>();
            try
            {
                if (!Directory.Exists(Dir)) return list;
                foreach (string f in Directory.GetFiles(Dir, "cut-*.rec").Concat(Directory.GetFiles(Dir, "kept-*.rec")))
                    try
                    {
                        var r = Recording.Parse(File.ReadAllBytes(f));
                        if (r != null) list.Add(r);
                    }
                    catch (IOException ex) { Log.Warn(ex, f); }
            }
            catch (Exception ex) { Log.Warn(ex, "recordings"); }
            return list;
        }

        // ==================== Use of the programs that crashed ====================

        private void Follow(RecSample s)
        {
            if (_minute.Count > 0 && (s.Utc - _minute[0].Utc).TotalSeconds >= 60)
            {
                var m = Average(_minute);
                _minute.Clear();
                if (m != null && _followed.Contains(m.App) && m.Gpu >= BusyGpu)
                    try { using (var f = new FileStream(UsageFile, FileMode.Append, FileAccess.Write, FileShare.Read)) f.Write(Recording.Encode(m), 0, Recording.RecordSize); }
                    catch (Exception ex) { Log.Warn(ex, "usage"); }
            }
            _minute.Add(s);
        }

        /// <summary>One minute as one sample; null when the program in front changed.</summary>
        internal static RecSample Average(List<RecSample> list)
        {
            if (list.Count < 10 || list.Any(s => s.App != list[0].App)) return null;
            return Recording.Average(list);
        }

        /// <summary>Minutes of heavy use of the programs that were in front during a crash, oldest first.</summary>
        public static List<RecSample> Usage()
        {
            var list = new List<RecSample>();
            try
            {
                if (!File.Exists(UsageFile)) return list;
                byte[] b;
                using (var f = new FileStream(UsageFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var ms = new MemoryStream()) { f.CopyTo(ms); b = ms.ToArray(); }
                for (int o = 0; o + Recording.RecordSize <= b.Length; o += Recording.RecordSize)
                {
                    var s = Recording.Decode(b, o);
                    if (s != null) list.Add(s);
                }
            }
            catch (Exception ex) { Log.Warn(ex, "usage"); }
            return list.OrderBy(s => s.Utc).ToList();
        }

        private static void TrimUsage()
        {
            var all = Usage();
            var kept = all.Where(s => (DateTime.UtcNow - s.Utc).TotalDays <= UsageDays).ToList();
            if (kept.Count < all.Count) File.WriteAllBytes(UsageFile, kept.SelectMany(Recording.Encode).ToArray());
        }

        /// <summary>
        /// Ten minutes in a row of the same program after <paramref name="since"/>, where the graphics card worked the most:
        /// the fairest "after" to put next to the minutes before a crash. Null when there is none yet.
        /// </summary>
        public static Recording Comparable(IEnumerable<RecSample> usage, string app, DateTime since)
        {
            var list = usage.Where(s => s.Time > since && string.Equals(s.App, app, StringComparison.OrdinalIgnoreCase)).ToList();
            const int minutes = 10;
            List<RecSample> best = null;
            double most = -1;
            for (int i = 0; i + minutes <= list.Count; i++)
            {
                var w = list.GetRange(i, minutes);
                if ((w[minutes - 1].Utc - w[0].Utc).TotalMinutes > minutes + 1) continue;
                double load = w.Average(s => s.Gpu);
                if (load > most) { most = load; best = w; }
            }
            return best == null ? null : new Recording { Kind = RecordingKind.Kept, Samples = best };
        }

        public void Dispose()
        {
            _stop.Set();
            lock (_lock)
            {
                if (_live == null) return;
                try
                {
                    // Closed on purpose: the next start has nothing to save.
                    _live.Position = 0;
                    _live.Write(Recording.Header(RecordingKind.Closed), 0, Recording.HeaderSize);
                    _live.Flush(true);
                    _live.Dispose();
                }
                catch (Exception ex) { Log.Warn(ex, "recorder"); }
                _live = null;
            }
        }
    }
}
