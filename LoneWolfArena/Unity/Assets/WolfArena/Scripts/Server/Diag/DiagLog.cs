// Not in Godot (Tools/ported_from/unity_only.txt): the crash reporter's engine-free half, which CrashLog (WolfArena.App,
// App/Platform/CrashLog.cs) drives from Unity's log, App's frame loop and the app's pause, resume and quit.
//   THE RING: the last RING_MAX log lines ("+12.3s W text", each cut to LINE_MAX), in memory only, under a lock: Unity's
//     threaded log callback only appends (Add) and notes an exception for the main thread. A line DiagReport.Denied
//     keeps out (the chat, voice and social code's lines: names, ids, what players said) never enters it.
//   EXCEPTIONS: made into reports on the main thread (Process): one report a place (its message and stack trace) a run,
//     its later repeats counted in memory and added to the queued report's count with the marker's next write.
//   THE RUNNING MARKER (MARKER): {run, started, written, ver, code, scene, fg, clean, tail (the ring's last TAIL_MAX
//     lines, scrubbed)}: written at start (fg, not clean), on pause (not fg) and resume (fg), on a scene change, every
//     MARKER_GAP_S in the foreground when the ring changed, and on quit (clean). The minute's one is scrubbed and written
//     beside the picture (FileJobs: a fight may be on); every other is written at once, after one still on its way, since
//     the app may be closed right after it.
//   THE PREVIOUS RUN (Start): its unclean marker and Android's exit reasons (newest first; null where Android cannot say:
//     before Android 11, off Android) make at most one report (PreviousRun).
//   SENDING: FIRST_FLUSH_S after start (at the first frame with a sender after a start crash: the previous run died in
//     its first minute, so a game that dies early every time still sends) and on resume; DiagQueue keeps the caps.
// The settings screens reach it as ICrashReports (Services): the CRASH REPORTS switch and DELETE MY DATA.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using WolfArena.Core;

namespace WolfArena.Server
{
    /// One of Android's ApplicationExitInfo (ExitReasons reads them on a phone; tests make their own).
    public sealed class DiagExit
    {
        public int Reason;                          // getReason: ApplicationExitInfo.REASON_* (DiagReport.REASON_*)
        public int Status;                          // getStatus: the signal of a SIGNALED exit
        public int Importance;                      // getImportance: 100 foreground, 125 foreground service, 200 visible
        public long TimestampMs;                    // getTimestamp
        public string Description;                  // getDescription (null: none)
    }

    /// What the settings screens ask of the crash reporter (CrashLog registers its DiagLog in Services).
    public interface ICrashReports
    {
        /// The CRASH REPORTS switch (crash_prefs.json "on").
        bool On { get; }

        /// Turns crash reports on or off; off deletes the queued reports at once (DiagQueue.SetOn).
        void SetOn(bool on);

        /// DELETE MY DATA, first part (SettingsAccount.ForgetEverything): the ring emptied, the exceptions not yet made
        /// into reports dropped, the queued reports deleted, the marker written again with an empty tail; the switch's
        /// position kept for AfterDeleteMyData.
        void Forget();

        /// DELETE MY DATA, last part (SettingsAccount.EraseAll, once the files went). At the next frame (after the notice
        /// has looked for files left), a player's OFF is written again (a crash_prefs.json with nothing else; ON is a new
        /// install's: no file) and so is this run's marker, with only what was logged since Forget. No file is on its way
        /// beside the picture (FileJobs) once this comes back: EraseAll's last look finds what one wrote after the files went.
        void AfterDeleteMyData();
    }

    /// The running marker (DiagLog.MARKER): what the next start knows of this run.
    public sealed class DiagMarker
    {
        public long Run;                            // 1, 2, 3 ... one a start
        public long Started;                        // the phone's clock at the start, unix ms
        public long Written;                        // the phone's clock at the last write
        public string Ver = "";
        public long Code;
        public string Scene = "";
        public bool Fg;                             // the game was in the foreground
        public bool Clean;                          // the run ended through quit
        public List<string> Tail = new List<string>();   // the ring's last lines, scrubbed

        /// The file's marker; null when there is none or it does not read (then nothing is known of that run).
        public static DiagMarker Load(IFileStore files)
        {
            string text = files != null && files.Exists(DiagLog.MARKER) ? files.ReadText(DiagLog.MARKER) : null;
            if (text == null || !GodotJson.TryParse(text, out object data, out _, out _) || !(data is GDict d)
                || !(d.Get("fg") is bool fg) || !(d.Get("clean") is bool clean))
                return null;
            var m = new DiagMarker
            {
                Run = DiagPrefs.Whole(d.Get("run")), Started = DiagPrefs.Whole(d.Get("started")),
                Written = DiagPrefs.Whole(d.Get("written")), Ver = d.Get("ver") as string ?? "",
                Code = DiagPrefs.Whole(d.Get("code")), Scene = d.Get("scene") as string ?? "", Fg = fg, Clean = clean,
            };
            if (d.Get("tail") is List<object> tail)
            {
                foreach (object line in tail)
                {
                    if (line is string s)
                        m.Tail.Add(s);
                }
            }
            return m;
        }

        /// The marker as it is now, for one who writes it later.
        internal DiagMarker Copy() => (DiagMarker)MemberwiseClone();

        /// Writes the file (false: not written).
        public bool Save(IFileStore files)
        {
            if (files == null)
                return false;
            var tail = new List<object>(Tail.Count);
            foreach (string line in Tail)
                tail.Add(line);
            return files.WriteText(DiagLog.MARKER, GodotJson.Stringify(new GDict
            {
                ["run"] = Run, ["started"] = Started, ["written"] = Written, ["ver"] = Ver, ["code"] = Code,
                ["scene"] = Scene, ["fg"] = Fg, ["clean"] = Clean, ["tail"] = tail,
            }));
        }
    }

    public sealed class DiagLog : ICrashReports
    {
        public const string MARKER = "user://crash_run.json";
        public const int RING_MAX = 200;
        public const int TAIL_MAX = DiagReport.LOG_MAX;
        public const double MARKER_GAP_S = 60.0;
        public const double FIRST_FLUSH_S = 20.0;
        /// Exceptions noted between two frames (more different ones are not reported; a repeat only counts).
        public const int NOTED_MAX = 16;
        /// Places reported a run (more different ones are not: DiagQueue takes 5 new reports a day anyway).
        public const int PLACES_MAX = 32;

        /// An exception the log callback noted: its message, its stack trace, how often since the last frame.
        struct Noted
        {
            public string Message, Stack;
            public long Repeats;
        }

        /// A place reported this run: its report, the repeats not yet added to the queued report's count.
        sealed class Place
        {
            public DiagReport Report;
            public long Unsaved;
        }

        readonly IFileStore files;
        readonly Func<long> nowMs;
        readonly Func<long> sinceStartMs;
        readonly DiagQueue queue;

        readonly object gate = new object();
        readonly string[] ring = new string[RING_MAX];
        readonly string[] scrubbed = new string[RING_MAX];   // ring[i] as scrubbed with scrubbedNames, or null
        int ringEnd;                                         // the next line's slot
        int ringCount;
        long ringVersion;                                    // one more a line (and a Forget)
        readonly Noted[] noted = new Noted[NOTED_MAX];
        int notedCount;

        readonly Dictionary<string, Place> places = new Dictionary<string, Place>(StringComparer.Ordinal);
        IReadOnlyList<string> scrubbedNames;
        DiagMarker marker;
        long markerVersion = -1;                             // ringVersion when the marker was written
        double markerT;
        double flushIn = -1.0;                               // seconds to the first flush (< 0: it went)
        bool? keptOn;                                        // the switch at Forget
        bool forgetting;                                     // DELETE MY DATA, from Forget to WriteAfterDelete: the files go
        bool afterDelete;                                    // AfterDeleteMyData's writes for the next frame

        /// What reports say of the phone and the game now (CrashLog: BuildInfo, SystemInfo, the scene on screen).
        public DiagDevice Device = new DiagDevice();

        /// The names a report and the marker's tail must not carry (CrashLog: DiagReport.NamesOf the GameState); null or
        /// giving null: none known yet.
        public Func<IReadOnlyList<string>> Names;

        /// Where reports go (CrashLog: the registered ServerApi); null or giving null: nowhere yet.
        public Func<IDiagSender> Sender;

        /// `nowMs` the phone's clock (unix ms: the marker's times, the reports' "at", DiagQueue's pauses); `sinceStartMs`
        /// the time since the app started, read on any thread (the ring's "+12.3s"); `dayMs` the server's clock when
        /// known (DiagQueue's IST days; null: the phone's).
        public DiagLog(IFileStore files, Func<long> nowMs, Func<long> sinceStartMs, Func<long> dayMs = null)
        {
            this.files = files;
            this.nowMs = nowMs ?? (() => 0L);
            this.sinceStartMs = sinceStartMs ?? (() => 0L);
            queue = new DiagQueue(files, this.nowMs, dayMs);
        }

        public DiagQueue Queue => queue;

        /// This run's marker (null before Start). Its lines are only in the file.
        public DiagMarker Marker => marker;

        /// The previous run died in its first minute (its marker unclean and last written less than MARKER_GAP_S after
        /// its start): the first flush does not wait FIRST_FLUSH_S.
        public bool StartCrash { get; private set; }

        /// What the queue said to the previous run's report at Start ("": none made).
        public string PreviousAdded { get; private set; } = "";

        // ------------------------------------------------------------------ the start

        /// The app's start (CrashLog.Start, on the main thread): the previous run's report if it ended badly
        /// (PreviousRun: its marker, `exits` Android's exit reasons, null where Android cannot say), the newest exit's
        /// time kept (crash_prefs.json last_exit_ts: a later start reads only newer ones), then this run's marker.
        public void Start(IList<DiagExit> exits)
        {
            FileJobs.Wait();
            DiagMarker prev = DiagMarker.Load(files);
            DiagPrefs prefs = DiagPrefs.Load(files);
            DiagReport report = PreviousRun(prev, exits, prefs.LastExitTs, Device, NamesNow());
            PreviousAdded = report != null ? queue.Add(report) : "";
            long newest = NewestExit(exits);
            if (newest > prefs.LastExitTs)
            {
                prefs = DiagPrefs.Load(files);              // (Add wrote its counters)
                prefs.LastExitTs = newest;
                prefs.Save(files);
            }
            StartCrash = prev != null && !prev.Clean && prev.Written - prev.Started < (long)(MARKER_GAP_S * 1000.0);
            flushIn = StartCrash ? 0.0 : FIRST_FLUSH_S;
            marker = new DiagMarker
            {
                Run = (prev?.Run ?? 0) + 1, Started = nowMs(), Ver = Device.Ver ?? "", Code = Device.Code,
                Scene = Device.Scene ?? "", Fg = true, Clean = false,
            };
            WriteMarker();
        }

        /// The previous run's report, or null: nothing is known of it (no marker), it ended well (its marker clean) or
        /// not as a crash. With Android's exit reasons (`exits` not null: Android 11 and later) the newest one after
        /// `lastExitTs` decides (DiagReport.KindOf; the marker's fg for an UNKNOWN reason); without them a marker of a
        /// run in the foreground is "killed" and one in the background nothing (Android closing a game in the background
        /// is normal). The report has the marker's version, scene and tail and this phone's other fields (`device`).
        public static DiagReport PreviousRun(DiagMarker prev, IList<DiagExit> exits, long lastExitTs, DiagDevice device,
            IReadOnlyList<string> names)
        {
            if (prev == null || prev.Clean)
                return null;
            DiagDevice d = DeviceOf(device, prev);
            if (exits == null)
                return prev.Fg ? DiagReport.ForExit("killed", "", null, prev.Tail, d, prev.Written, names) : null;
            DiagExit last = null;
            foreach (DiagExit e in exits)
            {
                if (e != null && e.TimestampMs > lastExitTs && (last == null || e.TimestampMs > last.TimestampMs))
                    last = e;
            }
            if (last == null)
                return null;
            string kind = DiagReport.KindOf(last.Reason, last.Status, last.Importance, prev.Fg);
            return kind == null ? null : DiagReport.ForExit(kind, last.Reason.ToString(CultureInfo.InvariantCulture),
                last.Description, prev.Tail, d, last.TimestampMs, names);
        }

        /// The newest exit's time (0: none).
        static long NewestExit(IList<DiagExit> exits)
        {
            long newest = 0;
            if (exits != null)
            {
                foreach (DiagExit e in exits)
                {
                    if (e != null && e.TimestampMs > newest)
                        newest = e.TimestampMs;
                }
            }
            return newest;
        }

        /// This phone's fields with the marker's version and scene (the run the report is about).
        static DiagDevice DeviceOf(DiagDevice now, DiagMarker prev)
        {
            DiagDevice d = now ?? new DiagDevice();
            return new DiagDevice
            {
                Ver = prev.Ver, Code = prev.Code, Os = d.Os, Api = d.Api, Model = d.Model, Gfx = d.Gfx, Mem = d.Mem,
                Scene = prev.Scene,
            };
        }

        // ------------------------------------------------------------------ the log (any thread)

        /// Unity's log, on any thread (CrashLog's logMessageReceivedThreaded): the line into the ring ("+12.3s W text":
        /// `type` I, W, E, A or X, cut to LINE_MAX) unless DiagReport.Denied keeps it out; an exception (`exception`:
        /// `text` its message, `stackTrace` its frames) noted for Process. No file, no scrub here.
        public void Add(char type, string text, string stackTrace, bool exception)
        {
            string message = text ?? "";
            if (DiagReport.Denied(message))
                return;
            long ms = Math.Max(0L, sinceStartMs());
            string line = DiagReport.Cut("+" + (ms / 1000).ToString(CultureInfo.InvariantCulture) + "."
                + (ms / 100 % 10).ToString(CultureInfo.InvariantCulture) + "s " + type + " " + message, DiagReport.LINE_MAX);
            lock (gate)
            {
                ring[ringEnd] = line;
                scrubbed[ringEnd] = null;
                ringEnd = (ringEnd + 1) % RING_MAX;
                if (ringCount < RING_MAX)
                    ringCount++;
                ringVersion++;
                if (exception)
                    Note(message, stackTrace ?? "");
            }
        }

        /// (under the lock) An exception for Process: a repeat of one noted since the last frame only counts.
        void Note(string message, string stack)
        {
            for (int i = 0; i < notedCount; i++)
            {
                if (string.Equals(noted[i].Message, message, StringComparison.Ordinal)
                    && string.Equals(noted[i].Stack, stack, StringComparison.Ordinal))
                {
                    noted[i].Repeats++;
                    return;
                }
            }
            if (notedCount < NOTED_MAX)
                noted[notedCount++] = new Noted { Message = message, Stack = stack, Repeats = 1 };
        }

        /// The ring's last `max` lines as they came, oldest first.
        public List<string> Lines(int max)
        {
            lock (gate)
            {
                int n = Math.Min(ringCount, Math.Max(0, max));
                var lines = new List<string>(n);
                for (int i = 0; i < n; i++)
                    lines.Add(ring[(ringEnd - n + i + RING_MAX) % RING_MAX]);
                return lines;
            }
        }

        // ------------------------------------------------------------------ the frame loop and the app's moments

        /// App's frame loop (main thread): the exceptions noted since the last frame made into reports; every
        /// MARKER_GAP_S in the foreground the repeats counted meanwhile and, when the ring changed, the marker, beside the
        /// picture (at once while DELETE MY DATA's files go: none may come after them); the first flush once its time came
        /// and a sender is there. Allocates nothing on a frame without these.
        public void Process(double delta)
        {
            if (afterDelete)
                WriteAfterDelete();
            if (Volatile.Read(ref notedCount) > 0)
                TakeNoted();
            if (marker != null && marker.Fg)
            {
                markerT += delta;
                if (markerT >= MARKER_GAP_S)
                {
                    markerT = 0.0;
                    SaveRepeats();
                    if (Volatile.Read(ref ringVersion) != markerVersion)
                    {
                        if (forgetting)
                            WriteMarker();
                        else
                            FileJobs.Add(MarkerJob());
                    }
                }
            }
            if (flushIn >= 0.0)
            {
                flushIn = Math.Max(0.0, flushIn - delta);
                if (flushIn <= 0.0)
                {
                    IDiagSender sender = Sender?.Invoke();
                    if (sender != null)
                    {
                        flushIn = -1.0;
                        queue.Flush(sender);
                    }
                }
            }
        }

        /// The app paused (true: to the background; the marker says so, with the repeats counted so far) or resumed (the
        /// marker says so; the queue flushes, unless the first flush is still to come). A call that changes nothing (the
        /// resume Unity gives at start) does nothing.
        public void Pause(bool paused)
        {
            if (marker == null || marker.Fg == !paused)
                return;
            marker.Fg = !paused;
            markerT = 0.0;
            SaveRepeats();
            WriteMarker();
            if (!paused && flushIn < 0.0)
            {
                IDiagSender sender = Sender?.Invoke();
                if (sender != null)
                    queue.Flush(sender);
            }
        }

        /// The app quits: the repeats counted so far, and a clean marker (the next start reports nothing of this run).
        public void Quit()
        {
            if (marker == null)
                return;
            SaveRepeats();
            marker.Clean = true;
            WriteMarker();
        }

        /// Another scene on screen: reports and the marker name it.
        public void SceneChanged(string scene)
        {
            Device.Scene = scene ?? "";
            if (marker != null)
                WriteMarker();
        }

        /// The exceptions noted made into reports: a place's first one this run is queued (with its repeats so far), a
        /// later one only counts.
        void TakeNoted()
        {
            Noted[] taken;
            lock (gate)
            {
                taken = new Noted[notedCount];
                Array.Copy(noted, taken, notedCount);
                Array.Clear(noted, 0, notedCount);
                notedCount = 0;
            }
            foreach (Noted n in taken)
            {
                string key = n.Message + "\n" + n.Stack;
                if (places.TryGetValue(key, out Place place))
                {
                    place.Unsaved += n.Repeats;
                    continue;
                }
                if (places.Count >= PLACES_MAX)
                    continue;
                DiagReport report = DiagReport.ForException(n.Message, n.Stack, Lines(TAIL_MAX), Device, nowMs(), NamesNow());
                report.Count = n.Repeats;
                places[key] = new Place { Report = report };
                LastAdded = queue.Add(report);
            }
        }

        /// What the queue said to the last exception made into a report (tests).
        public string LastAdded { get; private set; } = "";

        /// The repeats counted since the last time added to their queued reports' counts (DiagQueue.Add).
        void SaveRepeats()
        {
            foreach (Place place in places.Values)
            {
                if (place.Unsaved <= 0)
                    continue;
                place.Report.Count = place.Unsaved;
                place.Unsaved = 0;
                queue.Add(place.Report);
            }
        }

        /// Writes this run's marker with the ring's last TAIL_MAX lines, scrubbed: at once, after one still on its way.
        void WriteMarker()
        {
            if (marker == null)
                return;
            FileJobs.Wait();
            MarkerJob()();
        }

        /// The marker's write as a job (FileJobs): what the game changes meanwhile is taken here, on the main thread (the
        /// time, the scene, the names, the ring's last lines as they came); the job scrubs the lines and writes the file.
        Func<bool> MarkerJob()
        {
            markerVersion = Volatile.Read(ref ringVersion);
            marker.Written = nowMs();
            marker.Scene = Device.Scene ?? "";
            DiagMarker now = marker.Copy();
            TailLines lines = TakeTail(NamesNow());
            return () =>
            {
                now.Tail = Scrubbed(lines);
                return now.Save(files);
            };
        }

        /// The ring's last lines for a marker: as they came, and as scrubbed for an earlier one with the same names (null:
        /// not yet).
        sealed class TailLines
        {
            public IReadOnlyList<string> Names;
            public int Count;
            public readonly string[] Raw = new string[TAIL_MAX], Done = new string[TAIL_MAX];
            public readonly int[] Slots = new int[TAIL_MAX];
        }

        TailLines TakeTail(IReadOnlyList<string> names)
        {
            var t = new TailLines { Names = names };
            lock (gate)
            {
                if (!SameNames(names, scrubbedNames))
                    Array.Clear(scrubbed, 0, RING_MAX);
                scrubbedNames = names;
                t.Count = Math.Min(ringCount, TAIL_MAX);
                for (int i = 0; i < t.Count; i++)
                {
                    t.Slots[i] = (ringEnd - t.Count + i + RING_MAX) % RING_MAX;
                    t.Raw[i] = ring[t.Slots[i]];
                    t.Done[i] = scrubbed[t.Slots[i]];
                }
            }
            return t;
        }

        /// (any thread) The lines scrubbed (DiagReport.Scrub with their names) and cut; a line scrubbed for an earlier marker
        /// with the same names is not scrubbed again.
        List<string> Scrubbed(TailLines t)
        {
            var tail = new List<string>(t.Count);
            for (int i = 0; i < t.Count; i++)
            {
                if (t.Done[i] == null)
                    t.Done[i] = DiagReport.Cut(DiagReport.Scrub(t.Raw[i], t.Names), DiagReport.LINE_MAX);
                tail.Add(t.Done[i]);
            }
            lock (gate)
            {
                for (int i = 0; i < t.Count; i++)
                {
                    if (ReferenceEquals(ring[t.Slots[i]], t.Raw[i]) && ReferenceEquals(scrubbedNames, t.Names))
                        scrubbed[t.Slots[i]] = t.Done[i];
                }
            }
            return tail;
        }

        static bool SameNames(IReadOnlyList<string> a, IReadOnlyList<string> b)
        {
            if (ReferenceEquals(a, b))
                return true;
            int na = a?.Count ?? 0, nb = b?.Count ?? 0;
            if (na != nb)
                return false;
            for (int i = 0; i < na; i++)
            {
                if (!string.Equals(a[i], b[i], StringComparison.Ordinal))
                    return false;
            }
            return true;
        }

        IReadOnlyList<string> NamesNow() => Names?.Invoke();

        // ------------------------------------------------------------------ the settings (ICrashReports)

        public bool On => queue.On;

        public void SetOn(bool on)
        {
            queue.SetOn(on);
            if (!on)
            {
                lock (gate)
                {
                    Array.Clear(noted, 0, notedCount);
                    notedCount = 0;
                }
            }
        }

        public void Forget()
        {
            FileJobs.Wait();
            forgetting = true;
            keptOn = DiagPrefs.Load(files).On;
            lock (gate)
            {
                Array.Clear(ring, 0, RING_MAX);
                Array.Clear(scrubbed, 0, RING_MAX);
                ringEnd = 0;
                ringCount = 0;
                ringVersion++;
                Array.Clear(noted, 0, notedCount);
                notedCount = 0;
            }
            places.Clear();
            queue.DeleteAll();
            WriteMarker();
        }

        public void AfterDeleteMyData()
        {
            FileJobs.Wait();
            afterDelete = true;
        }

        /// AfterDeleteMyData's writes: a player's OFF (DiagPrefs.Fresh(false): no counters, no tries, no hashes) and this
        /// run's marker.
        void WriteAfterDelete()
        {
            afterDelete = false;
            forgetting = false;
            if (keptOn == false)
                DiagPrefs.Fresh(false).Save(files);
            keptOn = null;
            WriteMarker();
        }
    }
}
