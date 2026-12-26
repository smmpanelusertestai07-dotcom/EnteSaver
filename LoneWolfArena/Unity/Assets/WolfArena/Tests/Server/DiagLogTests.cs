// Assembly WolfArena.Server.Tests (engine-free, also under dotnet): the crash log's engine-free half (Server/Diag/
// DiagLog.cs), which CrashLog (WolfArena.App) drives: the ring and what never enters it, an exception made into one
// queued report (scrubbed, at most 8 KB, its hash) and its repeats counted, the running marker's cycle (start, pause,
// resume, a scene, every minute, quit), the previous run's check with and without Android's exit reasons (fake lists),
// the first flush (20 s, or at once after a start crash) and the one on resume, OFF, and DELETE MY DATA (Forget, then
// AfterDeleteMyData): no line from before it in any crash_* file, a player's OFF kept. The minute's marker is written
// beside the picture (FileJobs), every other one at once and after it.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    [Category("Golden")]
    public sealed class DiagLogTests
    {
        const string NRE = "NullReferenceException: Object reference not set to an instance of an object";
        const string STACK = "WolfArena.Game.Arena.NextRound () (at Assets/WolfArena/Scripts/Game/Arena.cs:10)\n"
            + "WolfArena.App.Pump.Update () (at Assets/WolfArena/Scripts/App/Pump.cs:60)";

        /// A crash server that answers each POST with Code at once.
        sealed class Sender : IDiagSender
        {
            public bool Ready = true;
            public long Code = 200;
            public readonly List<string> Sent = new List<string>();

            public bool DiagReady => Ready;

            public void SendDiag(string json, Action<long, long> done)
            {
                Sent.Add(json);
                done(Code, 0);
            }
        }

        MemoryFiles files;
        long now;
        long since;
        List<string> names;
        Sender sender;
        bool senderThere;

        static long Utc(int y, int mo, int d, int h, int mi, int s = 0) =>
            new DateTimeOffset(y, mo, d, h, mi, s, TimeSpan.Zero).ToUnixTimeMilliseconds();

        static DiagDevice Device() => new DiagDevice
        {
            Ver = "1.15.0", Code = 33, Os = "Android 13", Api = 33, Model = "SM-A145F", Gfx = "Vulkan", Mem = 3800, Scene = "Lobby",
        };

        [SetUp]
        public void SetUp()
        {
            files = new MemoryFiles();
            now = Utc(2026, 12, 15, 6, 0);
            since = 0;
            names = null;
            sender = new Sender();
            senderThere = false;
            FileJobs.AtOnce = true;                         // (the tests of the worker take it back)
        }

        [TearDown]
        public void NoFileOnItsWay()
        {
            FileJobs.Wait();
            FileJobs.AtOnce = false;
        }

        DiagLog NewLog(IFileStore store = null) => new DiagLog(store ?? files, () => now, () => since)
        {
            Device = Device(), Names = () => names, Sender = () => senderThere ? sender : null,
        };

        DiagLog Started(IList<DiagExit> exits = null)
        {
            DiagLog log = NewLog();
            log.Start(exits);
            return log;
        }

        static string Q(int n) => "user://crash_q_" + n.ToString(CultureInfo.InvariantCulture) + ".json";

        DiagReport Queued(int n) => DiagReport.Parse(files.Text(Q(n)));

        DiagMarker MarkerFile() => DiagMarker.Load(files);

        /// Every crash_* file's text, joined.
        string CrashFiles()
        {
            var all = new List<string>();
            foreach (KeyValuePair<string, byte[]> f in files.Files)
            {
                if (f.Key.StartsWith("user://crash_", StringComparison.Ordinal))
                    all.Add(f.Key + ": " + files.Text(f.Key));
            }
            return string.Join("\n", all);
        }

        /// A marker as a run left it.
        void PutMarker(bool fg, bool clean, long started, long written, params string[] tail)
        {
            var m = new DiagMarker
            {
                Run = 4, Started = started, Written = written, Ver = "1.14.0", Code = 31, Scene = "Arena", Fg = fg, Clean = clean,
            };
            m.Tail.AddRange(tail);
            Assert.That(m.Save(files), Is.True);
        }

        // ------------------------------------------------------------------ the ring

        [Test]
        public void TheRingKeepsTheLast200LinesEachCut()
        {
            DiagLog log = Started();
            since = 12345;
            log.Add('W', "low fps", "", false);
            Assert.That(log.Lines(1), Is.EqualTo(new[] { "+12.3s W low fps" }));
            since = 3000;
            for (int i = 0; i < 250; i++)
                log.Add('I', "line " + i.ToString(CultureInfo.InvariantCulture), "", false);
            List<string> lines = log.Lines(1000);
            Assert.That(lines.Count, Is.EqualTo(DiagLog.RING_MAX));
            Assert.That(lines[0], Is.EqualTo("+3.0s I line 50"));
            Assert.That(lines[199], Is.EqualTo("+3.0s I line 249"));
            log.Add('E', new string('x', 300), "", false);
            Assert.That(DiagReport.CodePoints(log.Lines(1)[0]), Is.EqualTo(DiagReport.LINE_MAX));
            Assert.That(log.Lines(0), Is.Empty);
        }

        /// The chat, voice and social code's lines (names, ids, what players said) never enter the ring, so no report
        /// and no marker carries them; an exception they would name is not noted either.
        [Test]
        public void LinesFromTheChatVoiceAndSocialCodeNeverEnterTheRing()
        {
            DiagLog log = Started();
            string[] denied =
            {
                "[LoneWolf] chat not saved: the disk is full", "VOICE ch=3 from Rahul", "voice: no input",
                "Cloud: not a topic the relay takes: lw/dm/abc", "Cloud: no more than 8 subscriptions on the relay: lw/x is not listened to",
                "friend request from Rahul", "WolfArena: invite from Rahul", "[LoneWolf] group code 1234 joined", "talk: hi there",
            };
            foreach (string line in denied)
                log.Add('I', line, "", false);
            log.Add('X', "chat: Rahul said hi", STACK, true);
            log.Add('I', "round 2 starts", "", false);
            Assert.That(log.Lines(100), Is.EqualTo(new[] { "+0.0s I round 2 starts" }));
            log.Process(0.016);
            Assert.That(log.Queue.Files(), Is.Empty, "no report of a line kept out");
        }

        // ------------------------------------------------------------------ exceptions

        /// An exception becomes one queued file: scrubbed (names, e-mails), at most 8 KB, its hash the type's and the
        /// normalised frames'; the ring's lines up to it are its log.
        [Test]
        public void AnExceptionBecomesOneQueuedReport()
        {
            names = new List<string> { "Rahul" };
            DiagLog log = Started();
            since = 4200;
            log.Add('I', "lobby joined by Rahul, mail k.r@example.com", "", false);
            log.Add('X', NRE, STACK, true);
            Assert.That(log.Queue.Files(), Is.Empty, "the log callback writes no file");
            log.Process(0.016);
            Assert.That(log.LastAdded, Is.EqualTo(DiagQueue.QUEUED));
            Assert.That(log.Queue.Files(), Is.EqualTo(new[] { Q(1) }));
            string text = files.Text(Q(1));
            Assert.That(GStr.Utf8(text).Length, Is.LessThanOrEqualTo(DiagReport.MAX_BYTES));
            DiagReport r = Queued(1);
            Assert.That(r.Kind, Is.EqualTo("exception"));
            Assert.That(r.Type, Is.EqualTo("NullReferenceException"));
            Assert.That(r.Frames, Is.EqualTo(new[] { "WolfArena.Game.Arena.NextRound", "WolfArena.App.Pump.Update" }));
            DiagReport same = DiagReport.ForException(NRE, STACK, null, Device(), now, null);
            Assert.That(r.Hash, Is.EqualTo(same.Hash), "the hash of the type and the frames");
            Assert.That(r.Count, Is.EqualTo(1));
            Assert.That(r.At, Is.EqualTo(now));
            Assert.That(r.Scene, Is.EqualTo("Lobby"));
            Assert.That(r.Log.Count, Is.EqualTo(2));
            Assert.That(r.Log[0], Is.EqualTo("+4.2s I lobby joined by <name>, mail <email>"));
            Assert.That(r.Log[1], Does.StartWith("+4.2s X NullReferenceException"));
            Assert.That(text, Does.Not.Contain("Rahul").And.Not.Contain("example.com"));
        }

        /// A place's repeats only count: those before the frame go with the report, later ones are added to its count
        /// every minute in the foreground and when the app pauses; another message of the same type and frames raises the
        /// same queued report.
        [Test]
        public void RepeatsOfAnExceptionOnlyCount()
        {
            DiagLog log = Started();
            for (int i = 0; i < 3; i++)
                log.Add('X', NRE, STACK, true);
            log.Process(0.016);
            Assert.That(log.Queue.Files(), Is.EqualTo(new[] { Q(1) }));
            Assert.That(Queued(1).Count, Is.EqualTo(3));
            for (int i = 0; i < 10; i++)
            {
                log.Add('X', NRE, STACK, true);
                log.Process(1.0);
            }
            Assert.That(Queued(1).Count, Is.EqualTo(3), "counted in memory, not written each frame");
            log.Process(DiagLog.MARKER_GAP_S);
            Assert.That(Queued(1).Count, Is.EqualTo(13), "written with the marker's minute");
            log.Add('X', NRE, STACK, true);
            log.Process(0.016);
            log.Pause(true);
            Assert.That(Queued(1).Count, Is.EqualTo(14), "and when the app pauses");
            log.Pause(false);
            log.Add('X', "NullReferenceException: another object", STACK, true);
            log.Process(0.016);
            Assert.That(log.LastAdded, Is.EqualTo(DiagQueue.COUNTED));
            Assert.That(log.Queue.Files(), Is.EqualTo(new[] { Q(1) }));
            Assert.That(Queued(1).Count, Is.EqualTo(15));
        }

        // ------------------------------------------------------------------ the running marker

        [Test]
        public void TheMarkersCycle()
        {
            names = new List<string> { "Rahul" };
            DiagLog log = Started();
            DiagMarker m = MarkerFile();
            Assert.That(m.Run, Is.EqualTo(1));
            Assert.That(m.Started, Is.EqualTo(now));
            Assert.That(m.Written, Is.EqualTo(now));
            Assert.That(m.Fg && !m.Clean, Is.True, "written at start: in the foreground, not clean");
            Assert.That(m.Ver + " " + m.Code.ToString(CultureInfo.InvariantCulture) + " " + m.Scene, Is.EqualTo("1.15.0 33 Lobby"));
            Assert.That(m.Tail, Is.Empty);
            long start = now;
            log.Add('I', "Rahul joined", "", false);
            now += 59000;
            log.Process(59.0);
            Assert.That(MarkerFile().Written, Is.EqualTo(start), "not before a minute");
            now += 1000;
            log.Process(1.0);
            Assert.That(MarkerFile().Written, Is.EqualTo(now), "every minute in the foreground");
            Assert.That(MarkerFile().Tail, Is.EqualTo(new[] { "+0.0s I <name> joined" }), "the tail scrubbed");
            long written = now;
            now += 60000;
            log.Process(60.0);
            Assert.That(MarkerFile().Written, Is.EqualTo(written), "the ring did not change: not written");
            log.SceneChanged("Arena");
            Assert.That(MarkerFile().Scene, Is.EqualTo("Arena"));
            Assert.That(log.Device.Scene, Is.EqualTo("Arena"));
            log.Pause(true);
            Assert.That(MarkerFile().Fg, Is.False, "on pause: in the background");
            long paused = MarkerFile().Written;
            now += 5000;
            log.Pause(true);
            log.Process(120.0);
            Assert.That(MarkerFile().Written, Is.EqualTo(paused), "nothing more while paused");
            log.Pause(false);
            Assert.That(MarkerFile().Fg, Is.True, "on resume");
            log.Quit();
            Assert.That(MarkerFile().Clean, Is.True, "on quit");
            DiagLog next = Started();
            Assert.That(next.Marker.Run, Is.EqualTo(2));
            Assert.That(next.PreviousAdded, Is.EqualTo(""), "a clean run: nothing to report");
            Assert.That(next.Queue.Files(), Is.Empty);
        }

        /// The tail is the ring's last 50 lines, scrubbed with the names known when it is written: names that came later
        /// scrub the lines again.
        [Test]
        public void TheTailIsTheLast50LinesScrubbed()
        {
            DiagLog log = Started();
            log.Add('I', "Priya joined", "", false);
            log.Pause(true);
            Assert.That(MarkerFile().Tail, Is.EqualTo(new[] { "+0.0s I Priya joined" }));
            names = new List<string> { "Priya" };
            log.Pause(false);
            Assert.That(MarkerFile().Tail, Is.EqualTo(new[] { "+0.0s I <name> joined" }), "the new names scrub the old lines");
            for (int i = 0; i < 60; i++)
                log.Add('I', "shot " + i.ToString(CultureInfo.InvariantCulture) + " by a@b.co", "", false);
            log.Pause(true);
            List<string> tail = MarkerFile().Tail;
            Assert.That(tail.Count, Is.EqualTo(DiagLog.TAIL_MAX));
            Assert.That(tail[0], Is.EqualTo("+0.0s I shot 10 by <email>"));
            Assert.That(tail[49], Is.EqualTo("+0.0s I shot 59 by <email>"));
        }

        // ------------------------------------------------------------------ the previous run

        /// Without Android's exit reasons (before Android 11, the Editor): an unclean marker of a run in the foreground
        /// is "killed", with the marker's version, scene and tail; in the background, clean, or no marker: nothing.
        [Test]
        public void WithoutExitReasonsAnUncleanForegroundRunIsKilled()
        {
            long started = now - 600000, written = now - 480000;
            PutMarker(true, false, started, written, "+100.0s I round 3", "+101.0s W low fps");
            DiagLog log = Started();
            Assert.That(log.PreviousAdded, Is.EqualTo(DiagQueue.QUEUED));
            DiagReport r = Queued(1);
            Assert.That(r.Kind, Is.EqualTo("killed"));
            Assert.That(r.Ver + " " + r.Code.ToString(CultureInfo.InvariantCulture) + " " + r.Scene, Is.EqualTo("1.14.0 31 Arena"));
            Assert.That(r.Log, Is.EqualTo(new[] { "+100.0s I round 3", "+101.0s W low fps" }));
            Assert.That(r.At, Is.EqualTo(written));
            Assert.That(r.Model, Is.EqualTo("SM-A145F"), "this phone's other fields");
            var tail = new List<string> { "+100.0s I round 3", "+101.0s W low fps" };
            DiagDevice d = Device();
            d.Ver = "1.14.0";
            d.Code = 31;
            d.Scene = "Arena";
            Assert.That(r.Hash, Is.EqualTo(DiagReport.ForExit("killed", "", null, tail, d, written, null).Hash));
            Assert.That(log.Marker.Run, Is.EqualTo(5));
            Assert.That(log.StartCrash, Is.False, "it ran ten minutes");

            foreach (bool[] fgClean in new[] { new[] { false, false }, new[] { true, true }, new[] { false, true } })
            {
                SetUp();
                PutMarker(fgClean[0], fgClean[1], started, written, "x");
                Assert.That(Started().Queue.Files(), Is.Empty, "fg " + fgClean[0] + ", clean " + fgClean[1]);
            }
            SetUp();
            Assert.That(Started().Queue.Files(), Is.Empty, "no marker: a first run");
            SetUp();
            files.Put(DiagLog.MARKER, "{\"fg\":true,\"clean\":");
            Assert.That(Started().Queue.Files(), Is.Empty, "a marker that does not read");
        }

        /// With Android's exit reasons (Android 11 and later) the newest one decides (DiagReport.KindOf): crashes, ANRs and
        /// start failures always; low memory and kills only while the game could be seen; an UNKNOWN reason only with a
        /// marker in the foreground; the reason's number is in the hash, its words scrubbed in "reason".
        [Test]
        public void WithExitReasonsTheNewestOneDecides()
        {
            // reason, status, importance, the marker's fg -> kind ("": no report)
            object[][] cases =
            {
                new object[] { 4, 0, 400, false, "crash" }, new object[] { 5, 0, 400, false, "native" },
                new object[] { 6, 0, 100, true, "anr" }, new object[] { 7, 0, 100, true, "start_fail" },
                new object[] { 3, 0, 100, true, "oom" }, new object[] { 3, 0, 400, true, "" },
                new object[] { 2, 9, 125, true, "killed" }, new object[] { 2, 9, 300, false, "" }, new object[] { 2, 15, 100, true, "" },
                new object[] { 9, 0, 200, true, "killed" }, new object[] { 1, 0, 100, true, "" }, new object[] { 10, 0, 100, true, "" },
                new object[] { 16, 0, 100, true, "" }, new object[] { 0, 0, 100, true, "killed" }, new object[] { 0, 0, 100, false, "" },
            };
            foreach (object[] c in cases)
            {
                SetUp();
                names = new List<string> { "Rahul" };
                PutMarker((bool)c[3], false, now - 600000, now - 300000, "+1.0s I go");
                var exits = new List<DiagExit>
                {
                    new DiagExit { Reason = (int)c[0], Status = (int)c[1], Importance = (int)c[2], TimestampMs = now - 200000,
                        Description = "died near Rahul at a@b.co" },
                    new DiagExit { Reason = 4, Importance = 100, TimestampMs = now - 900000 },
                };
                DiagLog log = Started(exits);
                string kind = (string)c[4];
                string what = "reason " + c[0] + " status " + c[1] + " importance " + c[2] + " fg " + c[3];
                if (kind == "")
                {
                    Assert.That(log.Queue.Files(), Is.Empty, what);
                }
                else
                {
                    DiagReport r = Queued(1);
                    Assert.That(r.Kind, Is.EqualTo(kind), what);
                    Assert.That(r.At, Is.EqualTo(now - 200000), what);
                    Assert.That(r.Reason, Is.EqualTo("died near <name> at <email>"), what);
                    Assert.That(r.Log, Is.EqualTo(new[] { "+1.0s I go" }), what);
                    Assert.That(r.Hash, Is.EqualTo(DiagReport.ForExit(kind, ((int)c[0]).ToString(CultureInfo.InvariantCulture), null,
                        null, new DiagDevice { Ver = "1.14.0", Code = 31, Scene = "Arena" }, 0, null).Hash), what);
                }
                Assert.That(DiagPrefs.Load(files).LastExitTs, Is.EqualTo(now - 200000), "the newest exit kept: " + what);
            }
        }

        /// Only exits newer than the newest one an earlier start saw count, and the newest is kept: a first run (no
        /// marker) reports none of the exits before it (the Godot game's, under the same package), an exit seen once is
        /// never reported again, and an empty list reports nothing (Android says the run did not end badly).
        [Test]
        public void OnlyExitsNotSeenBeforeCount()
        {
            var crash = new DiagExit { Reason = 4, Importance = 100, TimestampMs = now - 50000 };
            Started(new List<DiagExit> { crash });
            Assert.That(files.Files.ContainsKey(Q(1)), Is.False, "a first run: nothing known of the run before");
            Assert.That(DiagPrefs.Load(files).LastExitTs, Is.EqualTo(now - 50000));
            PutMarker(true, false, now - 40000, now - 30000);
            Started(new List<DiagExit> { crash });
            Assert.That(files.Files.ContainsKey(Q(1)), Is.False, "an exit seen before");
            PutMarker(true, false, now - 40000, now - 30000);
            Started(new List<DiagExit>
            {
                new DiagExit { Reason = 10, Importance = 100, TimestampMs = now - 10000 },
                new DiagExit { Reason = 4, Importance = 100, TimestampMs = now - 20000 },
            });
            Assert.That(files.Files.ContainsKey(Q(1)), Is.False, "the newest (USER_REQUESTED) decides");
            Assert.That(DiagPrefs.Load(files).LastExitTs, Is.EqualTo(now - 10000));
            PutMarker(true, false, now - 40000, now - 30000);
            Started(new List<DiagExit>());
            Assert.That(files.Files.ContainsKey(Q(1)), Is.False, "Android knows no exit: no report");
        }

        // ------------------------------------------------------------------ sending

        /// The first flush waits FIRST_FLUSH_S and a sender; after a start crash (the run before died in its first
        /// minute) it goes at the first frame with a sender. A resume flushes too, once the first flush went (DiagQueue
        /// keeps its one flush an hour).
        [Test]
        public void TheFirstFlushAndAStartCrash()
        {
            PutMarker(true, false, now - 600000, now - 480000, "x");
            DiagLog log = Started();
            senderThere = true;
            Assert.That(log.StartCrash, Is.False);
            log.Process(19.9);
            Assert.That(sender.Sent, Is.Empty, "not before 20 s");
            log.Process(0.2);
            Assert.That(sender.Sent.Count, Is.EqualTo(1), "20 s after start");
            Assert.That(log.Queue.Files(), Is.Empty, "200: the file deleted");

            SetUp();
            PutMarker(true, false, now - 30000, now - 25000, "+3.0s E start failed");
            log = Started();
            Assert.That(log.StartCrash, Is.True, "the run before died in its first minute");
            log.Process(0.016);
            Assert.That(sender.Sent, Is.Empty, "no sender yet");
            senderThere = true;
            log.Process(0.016);
            Assert.That(sender.Sent.Count, Is.EqualTo(1), "at once, not 20 s later");
            Assert.That(DiagReport.Parse(sender.Sent[0]).Log, Is.EqualTo(new[] { "+3.0s E start failed" }));

            log.Add('X', NRE, STACK, true);
            log.Process(0.016);
            log.Pause(true);
            log.Pause(false);
            Assert.That(sender.Sent.Count, Is.EqualTo(1), "a resume within the hour: DiagQueue's one flush an hour");
            now += 3600000;
            log.Pause(true);
            log.Pause(false);
            Assert.That(sender.Sent.Count, Is.EqualTo(2), "a resume an hour later flushes");
        }

        /// A resume before the first flush does not flush early (Unity's resume at start included).
        [Test]
        public void AResumeBeforeTheFirstFlushWaits()
        {
            PutMarker(true, false, now - 600000, now - 480000, "x");
            DiagLog log = Started();
            senderThere = true;
            log.Pause(false);
            log.Pause(true);
            log.Pause(false);
            Assert.That(sender.Sent, Is.Empty);
            log.Process(20.0);
            Assert.That(sender.Sent.Count, Is.EqualTo(1));
        }

        // ------------------------------------------------------------------ the settings

        [Test]
        public void OffQueuesNothingAndDeletesTheQueue()
        {
            DiagLog log = Started();
            log.Add('X', NRE, STACK, true);
            log.Process(0.016);
            Assert.That(log.Queue.Files().Count, Is.EqualTo(1));
            Assert.That(log.On, Is.True);
            log.Add('X', "InvalidOperationException: x", STACK, true);
            log.SetOn(false);
            Assert.That(log.On, Is.False);
            Assert.That(log.Queue.Files(), Is.Empty, "OFF deletes the queue");
            log.Process(0.016);
            log.Add('X', "ArgumentException: y", STACK, true);
            log.Process(0.016);
            Assert.That(log.Queue.Files(), Is.Empty, "nothing new is queued");
            Assert.That(files.Files.ContainsKey(DiagLog.MARKER), Is.True, "the marker stays on the phone");
            log.SetOn(true);
            log.Add('X', "FormatException: z", STACK, true);
            log.Process(0.016);
            Assert.That(log.Queue.Files().Count, Is.EqualTo(1));
        }

        /// DELETE MY DATA: after Forget no crash_* file holds a line logged before it, not after the files are erased,
        /// the next frame's writes, a minute's marker or a pause either; a player's OFF stays OFF, ON is a new install's.
        [Test]
        public void DeleteMyDataLeavesNoLineFromBeforeIt()
        {
            foreach (bool on in new[] { true, false })
            {
                SetUp();
                DiagLog log = Started();
                log.Add('I', "SECRET-LINE", "", false);
                log.Add('X', "InvalidOperationException: SECRET-LINE", STACK, true);
                log.Process(0.016);
                log.Process(DiagLog.MARKER_GAP_S);
                if (!on)
                {
                    log.SetOn(false);
                    log.Add('X', "FormatException: SECRET-LINE", STACK, true);
                }
                Assert.That(CrashFiles(), Does.Contain("SECRET-LINE"), "before: in the marker (and the queue when on)");

                log.Forget();
                Assert.That(CrashFiles(), Does.Not.Contain("SECRET-LINE"), "after Forget");
                Assert.That(log.Lines(500), Is.Empty, "the ring emptied");
                Assert.That(log.Queue.Files(), Is.Empty);
                log.Add('I', "deleting", "", false);
                log.Process(0.5);
                files.EraseAsDeleteMyData();
                log.AfterDeleteMyData();
                Assert.That(CrashFiles(), Is.Empty, "EraseAll writes nothing back: the notice finds nothing left");
                log.Process(0.016);
                Assert.That(files.Files.ContainsKey(DiagLog.MARKER), Is.True, "the next frame: this run's marker again");
                Assert.That(MarkerFile().Tail, Is.EqualTo(new[] { "+0.0s I deleting" }), "only what came after Forget");
                Assert.That(files.Files.ContainsKey(DiagPrefs.PATH), Is.EqualTo(!on), "OFF is written again; ON is a new install's");
                Assert.That(DiagPrefs.Load(files).On, Is.EqualTo(on), on ? "ON stays ON" : "OFF stays OFF");
                if (!on)
                    Assert.That(files.Text(DiagPrefs.PATH), Is.EqualTo(GodotJson.Stringify(new GDict
                    {
                        ["on"] = false, ["day"] = "", ["made_today"] = 0, ["hashes_today"] = new List<object>(), ["last_exit_ts"] = 0,
                        ["sent_day"] = "", ["sent_n"] = 0, ["pause_until"] = 0, ["pause_h"] = 0, ["flush_at"] = 0, ["tries"] = new GDict(),
                    })), "nothing but the switch");
                log.Process(DiagLog.MARKER_GAP_S);
                log.Pause(true);
                log.Quit();
                Assert.That(CrashFiles(), Does.Not.Contain("SECRET-LINE"), "a minute, a pause, a quit later");
            }
        }

        // ------------------------------------------------------------------ the marker beside the picture (FileJobs)

        // a run on a phone whose storage takes its time, one line logged, the minute's marker due at the next Process
        DiagLog SlowRun(SlowFiles slow, string line)
        {
            FileJobs.AtOnce = false;
            DiagLog log = NewLog(slow);
            log.Start(null);
            log.Add('I', line, "", false);
            now += 60000;
            return log;
        }

        /// The game plays on while a slow phone writes the minute's marker; the file is whole after, with the time and the
        /// lines as they were when it was due, and what was logged since is in the next one.
        [Test]
        public void TheMinutesMarkerIsWrittenBesideThePicture()
        {
            var slow = new SlowFiles();
            names = new List<string> { "Rahul" };
            DiagLog log = SlowRun(slow, "Rahul joined");
            int before = slow.Written;
            long due = now;
            slow.Hold();
            log.Process(DiagLog.MARKER_GAP_S);
            Assert.That(slow.Written, Is.EqualTo(before), "back before the phone has written anything");
            now += 700;
            names = new List<string> { "Priya" };
            log.Add('I', "Priya joined", "", false);
            slow.LetGo();
            FileJobs.Wait();
            Assert.That(slow.Written, Is.EqualTo(before + 1));
            DiagMarker m = DiagMarker.Load(slow);
            Assert.That(m, Is.Not.Null, "whole");
            Assert.That((m.Run, m.Written, m.Scene, m.Fg, m.Clean), Is.EqualTo((1L, due, "Lobby", true, false)));
            Assert.That(m.Tail, Is.EqualTo(new[] { "+0.0s I <name> joined" }), "scrubbed with the names of then");
            now += 60000;
            log.Process(DiagLog.MARKER_GAP_S);
            FileJobs.Wait();
            Assert.That(DiagMarker.Load(slow).Tail, Is.EqualTo(new[] { "+0.0s I Rahul joined", "+0.0s I <name> joined" }),
                "the next minute's, with the names of now");
            before = slow.Written;
            log.Process(DiagLog.MARKER_GAP_S);
            FileJobs.Wait();
            Assert.That(slow.Written, Is.EqualTo(before), "nothing logged: nothing written");
            Assert.That(slow.Most, Is.EqualTo(1));
        }

        /// Another scene, a pause and the end are written before the game goes on (Android may close the app right after), and
        /// after a minute's marker that is still on its way: never under it.
        [TestCase("scene")]
        [TestCase("pause")]
        [TestCase("quit")]
        public void AScenesAPausesAndTheEndsMarkerIsTheLastWord(string what)
        {
            var slow = new SlowFiles { WriteMs = 40 };
            DiagLog log = SlowRun(slow, "round 3");
            slow.During(1, () => log.Process(DiagLog.MARKER_GAP_S));
            now += 100;
            if (what == "scene")
                log.SceneChanged("Arena");
            else if (what == "pause")
                log.Pause(true);
            else
                log.Quit();
            for (int i = 0; i < 2; i++)
            {
                DiagMarker m = DiagMarker.Load(slow);
                Assert.That(m, Is.Not.Null);
                Assert.That((m.Written, m.Scene, m.Fg, m.Clean),
                    Is.EqualTo((now, what == "scene" ? "Arena" : "Lobby", what != "pause", what == "quit")), i == 0 ? "at once" : "and it stays");
                Assert.That(m.Tail, Is.EqualTo(new[] { "+0.0s I round 3" }));
                FileJobs.Wait();
            }
            Assert.That(slow.Most, Is.EqualTo(1), "never two at the file at once");
        }

        /// A run that starts reads the marker of the run before whole, one still on its way with it (runs that follow each other
        /// in one program: the Editor's).
        [Test]
        public void AStartWaitsForTheMarkerOfTheRunBefore()
        {
            var slow = new SlowFiles { WriteMs = 40 };
            DiagLog before = SlowRun(slow, "round 3");
            slow.During(1, () => before.Process(DiagLog.MARKER_GAP_S));
            DiagLog log = NewLog(slow);
            log.Start(null);
            Assert.That(log.Marker.Run, Is.EqualTo(2));
            Assert.That(log.PreviousAdded, Is.EqualTo(DiagQueue.QUEUED), "it did not end through quit");
            Assert.That(DiagReport.Parse(slow.ReadText(Q(1)))?.Log, Is.EqualTo(new[] { "+0.0s I round 3" }), "its last marker's lines");
            Assert.That(slow.Most, Is.EqualTo(1), "never two at the file at once");
        }

        /// DELETE MY DATA with a marker on its way: Forget waits for it; until the files are gone a minute's marker is written at
        /// once, so none comes back after them; a deletion alone finds one that was on its way in its last look (AfterDeleteMyData
        /// waits); the frame after writes this run's marker again, and the minutes' go beside the picture as before.
        [Test]
        public void DeleteMyDataWaitsForAMarkerOnItsWay()
        {
            var slow = new SlowFiles { WriteMs = 40 };
            DiagLog log = SlowRun(slow, "SECRET-LINE");
            slow.During(1, () => log.Process(DiagLog.MARKER_GAP_S));
            log.Forget();
            Assert.That(DiagMarker.Load(slow)?.Tail, Is.Empty, "Forget's own marker is the last word");
            log.Add('I', "deleting", "", false);
            log.Process(DiagLog.MARKER_GAP_S);
            Erase(slow);
            FileJobs.Wait();
            Assert.That(slow.List("user://"), Is.Empty, "no marker comes after the files are gone");
            log.AfterDeleteMyData();
            Assert.That(slow.List("user://"), Is.Empty);
            log.Process(0.016);
            Assert.That(DiagMarker.Load(slow)?.Tail, Is.EqualTo(new[] { "+0.0s I deleting" }), "the next frame: this run's marker again");
            Assert.That(slow.Most, Is.EqualTo(1), "never two at the files at once");

            log.Add('I', "played on", "", false);
            int before = slow.Written;
            slow.Hold();
            log.Process(DiagLog.MARKER_GAP_S);
            Assert.That(slow.Written, Is.EqualTo(before), "beside the picture again");
            slow.LetGo();
            Erase(slow);
            log.AfterDeleteMyData();
            Assert.That(slow.Written, Is.EqualTo(before + 1), "the one on its way is there for the last look ...");
            Erase(slow);
            FileJobs.Wait();
            Assert.That(slow.List("user://"), Is.Empty, "... and none comes after it");
        }

        static void Erase(SlowFiles slow)
        {
            foreach (string name in slow.List("user://"))
                slow.Remove("user://" + name);
        }

        // ------------------------------------------------------------------ threads and frames

        /// Unity's threaded log callback may run on several threads at once: the ring stays whole and every place is
        /// reported once.
        [Test]
        public void ManyThreadsLogAtOnce()
        {
            DiagLog log = Started();
            var threads = new List<Thread>();
            for (int t = 0; t < 4; t++)
            {
                int me = t;
                threads.Add(new Thread(() =>
                {
                    for (int i = 0; i < 2000; i++)
                    {
                        log.Add('I', "thread " + me.ToString(CultureInfo.InvariantCulture) + " line " + i.ToString(CultureInfo.InvariantCulture), "", false);
                        if (i % 100 == 0)
                            log.Add('X', "Exception" + me.ToString(CultureInfo.InvariantCulture) + "Exception: x", STACK, true);
                    }
                }));
            }
            foreach (Thread t in threads)
                t.Start();
            for (int i = 0; i < 50; i++)
                log.Process(0.001);
            foreach (Thread t in threads)
                t.Join();
            log.Process(0.001);
            Assert.That(log.Lines(1000).Count, Is.EqualTo(DiagLog.RING_MAX));
            Assert.That(log.Queue.Files().Count, Is.EqualTo(4), "one report a place");
        }

        static object sink;

        static long Allocated(Action body, int times)
        {
            body();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < times; i++)
                body();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        /// App's frame loop runs Process every frame: a frame with nothing to do allocates nothing (before a sender is
        /// there, and after the first flush).
        [Test, Category("NotOnThePhone")]   // (IL2CPP counts no thread's allocations)
        public void AQuietFrameAllocatesNothing()
        {
            DiagLog log = Started();
            long probe = Allocated(() => sink = new byte[1024], 4);
            if (probe < 4 * 1024)
                Assert.Ignore("GC.GetAllocatedBytesForCurrentThread counts no bytes on this runtime");
            Assert.That(Allocated(() => log.Process(0.001), 10000), Is.EqualTo(0), "no sender yet: 10 s of frames");
            senderThere = true;
            log.Process(20.0);
            Assert.That(Allocated(() => log.Process(0.001), 10000), Is.EqualTo(0), "after the first flush: 10 s of frames");
        }
    }
}
