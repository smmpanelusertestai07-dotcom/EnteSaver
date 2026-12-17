// App lane tests (WolfArena.App.Tests, PlayMode): Android's exit reasons (App/Platform/ExitReasons.cs) off a phone, and the
// previous run's check CrashLog.Start makes with them over fake lists, as ExitReasons.Read gives them on Android 11 and
// later (newest first): the newest exit after the last one seen decides (DiagReport.KindOf), an exit seen at an earlier
// start is not reported again, an empty list reports nothing (Android lists no crash), a first run reports nothing, and
// without a list (before Android 11) a run that died in the foreground is "killed" and one in the background nothing.
// Every reason's case is DiagLogTests' (engine-free).
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.App.Tests
{
    public class ExitReasonsTests
    {
        const int USER_REQUESTED = 10;               // ApplicationExitInfo.REASON_USER_REQUESTED
        const int IMPORTANCE_CACHED = 400;           // RunningAppProcessInfo.IMPORTANCE_CACHED: in the background

        string dir;
        StillClock clock;
        FileStore files;

        [SetUp]
        public void MakeFolder()
        {
            CrashLog.Stop();
            Pump.ResetForTests();
            Services.Reset();
            dir = PlatformTestKit.NewFolder();
            clock = new StillClock { UnixTime = 1781500000.0 };
            files = new FileStore(dir, new TestLines());
        }

        [TearDown]
        public void RemoveFolder()
        {
            CrashLog.Stop();
            Pump.ResetForTests();
            Services.Reset();
            PlatformTestKit.RemoveFolder(dir);
        }

        /// The previous run as its marker left it: in the foreground (`fg`) or not, not ended, last written at `written`.
        void PreviousRun(bool fg, long written)
        {
            var marker = new DiagMarker
            {
                Run = 7, Started = written - 300000, Written = written, Ver = "1.14.0", Code = 31, Scene = "Arena", Fg = fg,
                Clean = false, Tail = new List<string> { "+290.0s I WolfArena: round 3" },
            };
            Assert.That(marker.Save(files), Is.True);
        }

        static DiagExit Exit(int reason, long ts, int status = 0, int importance = 100, string description = null) =>
            new DiagExit { Reason = reason, Status = status, Importance = importance, TimestampMs = ts, Description = description };

        DiagReport Queued(int n) =>
            DiagReport.Parse(files.ReadText("user://crash_q_" + n.ToString(CultureInfo.InvariantCulture) + ".json"));

        [Test]
        public void OffAPhoneAndroidCannotSay()
        {
            var said = new TestLines();
            Assert.That(ExitReasons.Read(said), Is.Null, "the Editor: no exit reasons");
            Assert.That(ExitReasons.Read(null), Is.Null);
            Assert.That(said.Lines, Is.Empty, "and nothing said");
            Assert.That(ExitReasons.API_MIN, Is.EqualTo(30), "Android 11");
        }

        /// The previous run crashed: Android's newest exit (an older one listed too) is the report, with the marker's
        /// version, scene and tail, at Android's time; the newest exit's time is kept (crash_prefs.json last_exit_ts).
        [Test]
        public void TheNewestExitDecides()
        {
            long t = clock.UnixMs - 3600000;
            PreviousRun(true, t);
            DiagLog diag = CrashLog.Start(files, clock, new List<DiagExit>
            {
                Exit(DiagReport.REASON_CRASH, t + 2000, description: "crash"),
                Exit(DiagReport.REASON_LOW_MEMORY, t - 86400000),
            });
            Assert.That(diag.PreviousAdded, Is.EqualTo(DiagQueue.QUEUED));
            Assert.That(diag.Queue.Files(), Has.Count.EqualTo(1));
            DiagReport r = Queued(1);
            Assert.That(r.Kind, Is.EqualTo("crash"));
            Assert.That(r.At, Is.EqualTo(t + 2000), "when Android says it ended");
            Assert.That(r.Ver, Is.EqualTo("1.14.0"), "the version of the run that ended");
            Assert.That(r.Code, Is.EqualTo(31));
            Assert.That(r.Scene, Is.EqualTo("Arena"));
            Assert.That(r.Reason, Is.EqualTo("crash"), "Android's words");
            Assert.That(r.Log, Is.EqualTo(new[] { "+290.0s I WolfArena: round 3" }), "the marker's tail");
            Assert.That(DiagPrefs.Load(files).LastExitTs, Is.EqualTo(t + 2000), "the newest exit seen");
        }

        [TestCase(DiagReport.REASON_ANR, 0, 100, true, "anr")]
        [TestCase(DiagReport.REASON_CRASH_NATIVE, 0, 100, false, "native")]
        [TestCase(DiagReport.REASON_INITIALIZATION_FAILURE, 0, 100, true, "start_fail")]
        [TestCase(DiagReport.REASON_LOW_MEMORY, 0, 100, true, "oom")]
        [TestCase(DiagReport.REASON_SIGNALED, DiagReport.SIGKILL, 100, true, "killed")]
        [TestCase(DiagReport.REASON_SIGNALED, DiagReport.SIGKILL, IMPORTANCE_CACHED, false, null)]
        [TestCase(USER_REQUESTED, 0, 100, true, null)]
        [TestCase(DiagReport.REASON_UNKNOWN, 0, 100, true, "killed")]
        [TestCase(DiagReport.REASON_UNKNOWN, 0, 100, false, null)]
        public void AnExitIsAReportOfItsKindOrNone(int reason, int status, int importance, bool fg, string kind)
        {
            long t = clock.UnixMs - 3600000;
            PreviousRun(fg, t);
            DiagLog diag = CrashLog.Start(files, clock, new List<DiagExit> { Exit(reason, t + 1000, status, importance) });
            if (kind == null)
            {
                Assert.That(diag.PreviousAdded, Is.Empty, "not a crash: no report");
                Assert.That(diag.Queue.Files(), Is.Empty);
                return;
            }
            Assert.That(diag.PreviousAdded, Is.EqualTo(DiagQueue.QUEUED));
            Assert.That(Queued(1).Kind, Is.EqualTo(kind));
        }

        /// An exit an earlier start saw is not reported again: a later run that died with nothing newer in Android's
        /// list (a kill it does not list) is no report; the next exit is.
        [Test]
        public void AnExitSeenAtAnEarlierStartIsNotReportedAgain()
        {
            long t = clock.UnixMs - 3600000;
            PreviousRun(true, t);
            var exits = new List<DiagExit> { Exit(DiagReport.REASON_CRASH, t + 1000) };
            Assert.That(CrashLog.Start(files, clock, exits).PreviousAdded, Is.EqualTo(DiagQueue.QUEUED));
            CrashLog.Current.SceneChanged("Lobby");

            clock.UnixTime += 60.0;
            Assert.That(CrashLog.Start(files, clock, exits).PreviousAdded, Is.Empty, "the same list: seen");
            CrashLog.Current.SceneChanged("Lobby");

            exits.Insert(0, Exit(DiagReport.REASON_ANR, clock.UnixMs + 1000));
            clock.UnixTime += 60.0;
            Assert.That(CrashLog.Start(files, clock, exits).PreviousAdded, Is.EqualTo(DiagQueue.QUEUED), "a newer exit");
            Assert.That(Queued(2).Kind, Is.EqualTo("anr"));
            Assert.That(Queued(2).Scene, Is.EqualTo("Lobby"));
        }

        /// No marker (a new install, or DELETE MY DATA): nothing is known of a run before, whatever Android lists. An empty
        /// list: Android lists no end of the run, so no crash. No list (before Android 11): the marker alone, "killed" in
        /// the foreground, nothing in the background (Android closing a game in the background is normal).
        [Test]
        public void AFirstRunAnEmptyListAndNoListBeforeAndroid11()
        {
            long t = clock.UnixMs - 3600000;
            Assert.That(CrashLog.Start(files, clock, new List<DiagExit> { Exit(DiagReport.REASON_CRASH, t) }).PreviousAdded,
                Is.Empty, "a first run");
            CrashLog.Stop();
            files.Remove(DiagLog.MARKER);

            PreviousRun(true, t);
            Assert.That(CrashLog.Start(files, clock, new List<DiagExit>()).PreviousAdded, Is.Empty, "an empty list");

            PreviousRun(true, t);
            Assert.That(CrashLog.Start(files, clock, null).PreviousAdded, Is.EqualTo(DiagQueue.QUEUED), "no list: the marker");
            DiagReport r = Queued(1);
            Assert.That(r.Kind, Is.EqualTo("killed"));
            Assert.That(r.At, Is.EqualTo(t), "when the marker was last written");

            PreviousRun(false, t);
            Assert.That(CrashLog.Start(files, clock, null).PreviousAdded, Is.Empty, "in the background");
            Assert.That(CrashLog.Current.Queue.Files(), Has.Count.EqualTo(1));
        }
    }
}
