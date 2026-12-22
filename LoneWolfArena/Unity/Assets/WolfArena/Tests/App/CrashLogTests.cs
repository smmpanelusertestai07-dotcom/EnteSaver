// App lane tests (WolfArena.App.Tests, PlayMode): the crash reports' engine half, CrashLog (App/Platform/CrashLog.cs),
// over a files folder of the test's own: an exception thrown in a test becomes one queued file at the app's next frame
// (scrubbed, at most 8 KB, the hash of its type and frames as Unity's log gave them); the chat, voice and social code's
// lines reach neither a report nor the running marker; the 6th report of a day is not queued; OFF deletes the queue and
// queues nothing; the running marker follows the app (start, pause, resume, a scene, quit: CrashLogEvents and
// SceneManager) and the next start reads it; Start is once a run over the registered files and Stop unhooks it all; a
// report says the installed version's name and code and what SystemInfo says (DeviceNow, OsOf, Letter). Android's exit
// reasons (fake lists) are
// ExitReasonsTests'; the engine-free half (Server/Diag/DiagLog.cs) is Tests/Server/DiagLogTests.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.App.Tests
{
    public class CrashLogTests
    {
        const string Q1 = "user://crash_q_1.json";

        string dir;
        TestLines log;
        StillClock clock;
        FileStore files;

        [SetUp]
        public void MakeFolder()
        {
            CrashLog.Stop();
            Pump.ResetForTests();
            Services.Reset();
            dir = PlatformTestKit.NewFolder();
            log = new TestLines();
            clock = new StillClock { UnixTime = 1781500000.0 };
            files = new FileStore(dir, log);
        }

        [TearDown]
        public void RemoveFolder()
        {
            CrashLog.Stop();
            Pump.ResetForTests();
            Services.Reset();
            PlatformTestKit.RemoveFolder(dir);
        }

        /// Throws `e` from a frame of its own (Thrower) and logs it as Unity logs an exception nobody caught; the test's
        /// log expects it.
        static void ThrowAndLog(Exception e)
        {
            LogAssert.Expect(LogType.Exception, new Regex("^" + Regex.Escape(e.GetType().Name + ": " + e.Message) + "$"));
            try
            {
                Thrower(e);
            }
            catch (Exception thrown)
            {
                Debug.LogException(thrown);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Thrower(Exception e) => throw e;

        CrashLogEvents Events() => CrashLog.HostForTests.GetComponent<CrashLogEvents>();

        // ------------------------------------------------------------------ reports

        /// An exception thrown in a test (Unity's log, the main thread) is one queued file at the app's next frame:
        /// scrubbed (a name the report must not carry, an e-mail), at most 8 KB, its hash the one of its type and top
        /// frames, the lines logged before it as its log.
        [Test]
        public void AnExceptionThrownInATestBecomesOneQueuedFile()
        {
            DiagLog diag = CrashLog.Start(files, clock, null);
            diag.Names = () => new[] { "Rahul" };
            string condition = null, stack = null;
            Application.LogCallback heard = (c, s, type) =>
            {
                if (type == LogType.Exception)
                {
                    condition = c;
                    stack = s;
                }
            };
            Application.logMessageReceivedThreaded += heard;
            try
            {
                Debug.Log("WolfArena: lobby joined by Rahul, mail k.r@example.com");
                ThrowAndLog(new InvalidOperationException("the round had no fighters"));
            }
            finally
            {
                Application.logMessageReceivedThreaded -= heard;
            }
            Assert.That(diag.Queue.Files(), Is.Empty, "Unity's log callback writes no file");

            Pump.StepForTests(0.016);

            Assert.That(diag.Queue.Files(), Is.EqualTo(new[] { Q1 }), "one queued file");
            Assert.That(diag.LastAdded, Is.EqualTo(DiagQueue.QUEUED));
            Assert.That(files.ReadBytes(Q1).Length, Is.LessThanOrEqualTo(DiagReport.MAX_BYTES));
            string text = files.ReadText(Q1);
            DiagReport r = DiagReport.Parse(text);
            Assert.That(r, Is.Not.Null);
            Assert.That(r.Kind, Is.EqualTo("exception"));
            Assert.That(r.Type, Is.EqualTo("InvalidOperationException"));
            Assert.That(r.Frames, Is.Not.Empty);
            Assert.That(r.Frames[0], Is.EqualTo("WolfArena.App.Tests.CrashLogTests.Thrower"), "the top frame: where it was thrown");
            Assert.That(condition, Is.EqualTo("InvalidOperationException: the round had no fighters"));
            Assert.That(r.Hash, Is.EqualTo(DiagReport.ForException(condition, stack, null, null, 0, null).Hash),
                "the hash of its type and frames, as Unity's log gave them");
            Assert.That(r.Count, Is.EqualTo(1));
            Assert.That(r.Ver, Is.EqualTo(DiagReport.VerOf(Application.version)), "the installed version's numbers");
            Assert.That(r.Code, Is.EqualTo(FileStore.InstalledVersionCode()), "and its code");
            Assert.That(r.At, Is.EqualTo(clock.UnixMs));
            Assert.That(r.Log, Has.Some.Match(@"^\+\d+\.\ds I WolfArena: lobby joined by <name>, mail <email>$"),
                "the line before it, scrubbed");
            Assert.That(r.Log, Has.Some.Match(@"^\+\d+\.\ds X InvalidOperationException: the round had no fighters$"));
            Assert.That(text, Does.Not.Contain("Rahul").And.Not.Contain("example.com"));
        }

        /// What DiagReport.Denied keeps out of the ring (the chat's, voice's and social code's lines, the relay's topics)
        /// is in no report and in no marker.
        [Test]
        public void TheChatVoiceAndSocialCodesLinesReachNoReportAndNoMarker()
        {
            CrashLog.Start(files, clock, null);
            Debug.Log("[LoneWolf] chat not saved: meet me at the bridge");
            Debug.Log("VOICE ch=grp_4411 in=2");
            Debug.LogWarning("WolfArena: friend request from WOLF#4411");
            Debug.Log("Cloud: not a topic the relay takes: lw/p/4411");
            Debug.Log("WolfArena: arena loaded");
            ThrowAndLog(new InvalidOperationException("after the chat"));
            Pump.StepForTests(0.016);
            Events().OnApplicationPause(true);   // the marker, with its tail

            string report = string.Join("\n", DiagReport.Parse(files.ReadText(Q1)).Log);
            string marker = string.Join("\n", DiagMarker.Load(files).Tail);
            foreach (string kept in new[] { report, marker })
            {
                Assert.That(kept, Does.Contain("I WolfArena: arena loaded"));
                Assert.That(kept, Does.Contain("X InvalidOperationException: after the chat"));
                Assert.That(kept, Does.Not.Contain("bridge").And.Not.Contain("4411"));
            }
        }

        /// Five new reports a day (DiagQueue.MADE_DAY_MAX): a sixth place's exception is not queued.
        [Test]
        public void TheSixthReportOfADayIsNotQueued()
        {
            DiagLog diag = CrashLog.Start(files, clock, null);
            ThrowAndLog(new InvalidOperationException("one"));
            ThrowAndLog(new ArgumentException("two"));
            ThrowAndLog(new NotSupportedException("three"));
            ThrowAndLog(new FormatException("four"));
            ThrowAndLog(new TimeoutException("five"));
            ThrowAndLog(new KeyNotFoundException("six"));
            Pump.StepForTests(0.016);
            Assert.That(diag.Queue.Files(), Has.Count.EqualTo(DiagQueue.MADE_DAY_MAX), "five new reports");
            Assert.That(diag.LastAdded, Is.EqualTo(DiagQueue.DAY_FULL), "the sixth: not queued");
        }

        /// The settings' ICrashReports is this run's crash log: ON as a new install's, OFF deletes the queued files at once
        /// and queues nothing more, ON again queues again.
        [Test]
        public void OffDeletesTheQueueAndQueuesNothing()
        {
            DiagLog diag = CrashLog.Start(files, clock, null);
            ICrashReports crash = Services.Get<ICrashReports>();
            Assert.That(crash, Is.SameAs(diag));
            Assert.That(crash.On, Is.True, "a new install's: on");
            ThrowAndLog(new InvalidOperationException("first"));
            Pump.StepForTests(0.016);
            Assert.That(diag.Queue.Files(), Is.EqualTo(new[] { Q1 }));

            crash.SetOn(false);
            Assert.That(crash.On, Is.False);
            Assert.That(diag.Queue.Files(), Is.Empty, "OFF deletes the queue");
            ThrowAndLog(new ArgumentException("second"));
            Pump.StepForTests(0.016);
            Assert.That(diag.Queue.Files(), Is.Empty, "and queues nothing");
            Assert.That(diag.LastAdded, Is.EqualTo(DiagQueue.OFF));

            crash.SetOn(true);
            ThrowAndLog(new NotSupportedException("third"));
            Pump.StepForTests(0.016);
            Assert.That(diag.Queue.Files(), Has.Count.EqualTo(1), "ON again: queued");
        }

        // ------------------------------------------------------------------ the running marker

        /// Written at start (in the foreground, not ended), on pause and resume (CrashLogEvents), when another scene is the
        /// active one (SceneManager) and on quit (ended): the next start reports nothing of a run that quit.
        [UnityTest]
        public IEnumerator TheRunningMarkerFollowsTheApp()
        {
            DiagLog diag = CrashLog.Start(files, clock, null);
            DiagMarker m = DiagMarker.Load(files);
            Assert.That(m, Is.Not.Null, "written at start");
            Assert.That(m.Run, Is.EqualTo(1));
            Assert.That(m.Started, Is.EqualTo(clock.UnixMs));
            Assert.That(m.Fg, Is.True, "in the foreground");
            Assert.That(m.Clean, Is.False, "not ended");
            Assert.That(m.Ver, Is.EqualTo(Application.version), "the installed version: what the next start's exit report says");
            Assert.That(m.Code, Is.EqualTo(FileStore.InstalledVersionCode()));
            Assert.That(diag.PreviousAdded, Is.Empty, "a first run: nothing known of one before");

            Debug.Log("WolfArena: before the pause");
            clock.UnixTime += 30.0;
            Events().OnApplicationPause(true);
            m = DiagMarker.Load(files);
            Assert.That(m.Fg, Is.False, "the pause");
            Assert.That(m.Written, Is.EqualTo(clock.UnixMs));
            Assert.That(m.Tail, Has.Some.EndsWith("I WolfArena: before the pause"));
            clock.UnixTime += 600.0;
            Events().OnApplicationPause(false);
            Assert.That(DiagMarker.Load(files).Fg, Is.True, "the resume");

            Scene was = SceneManager.GetActiveScene();
            Scene other = SceneManager.CreateScene("CrashLogTestsScene");
            try
            {
                SceneManager.SetActiveScene(other);
                yield return null;
                Assert.That(DiagMarker.Load(files).Scene, Is.EqualTo("CrashLogTestsScene"), "another scene: the marker names it");
                Assert.That(diag.Device.Scene, Is.EqualTo("CrashLogTestsScene"), "and so does the next report");
            }
            finally
            {
                SceneManager.SetActiveScene(was);
            }
            yield return SceneManager.UnloadSceneAsync(other);

            Events().OnApplicationQuit();
            Assert.That(DiagMarker.Load(files).Clean, Is.True, "quit: ended well");
            DiagLog next = CrashLog.Start(files, clock, null);
            Assert.That(next.PreviousAdded, Is.Empty, "nothing to report of a run that quit");
            Assert.That(next.Queue.Files(), Is.Empty);
            Assert.That(DiagMarker.Load(files).Run, Is.EqualTo(2));
        }

        /// A run that ended in the foreground without quitting (killed, or Unity's own crash) is the next start's
        /// "killed" report where Android cannot say more (null: before Android 11), with the marker's scene and tail.
        [Test]
        public void ARunThatDiedIsTheNextStartsReport()
        {
            CrashLog.Start(files, clock, null);
            Debug.Log("WolfArena: round 2 started");
            clock.UnixTime += 90.0;
            CrashLog.Current.SceneChanged("Arena");
            long died = clock.UnixMs;
            CrashLog.Stop();                     // no quit, no pause: the game is gone

            clock.UnixTime += 600.0;
            DiagLog next = CrashLog.Start(files, clock, null);
            Assert.That(next.PreviousAdded, Is.EqualTo(DiagQueue.QUEUED));
            Assert.That(next.StartCrash, Is.False, "it ran longer than a minute");
            DiagReport r = DiagReport.Parse(files.ReadText(Q1));
            Assert.That(r.Kind, Is.EqualTo("killed"));
            Assert.That(r.Ver, Is.EqualTo(DiagReport.VerOf(Application.version)), "the version that was installed then");
            Assert.That(r.Code, Is.EqualTo(FileStore.InstalledVersionCode()));
            Assert.That(r.Scene, Is.EqualTo("Arena"));
            Assert.That(r.At, Is.EqualTo(died), "the marker's last write");
            Assert.That(r.Log, Has.Some.EndsWith("I WolfArena: round 2 started"));
        }

        // ------------------------------------------------------------------ the hooks

        /// AppRoot's CrashLog.Start: none without a files folder registered; once a run over the registered one (the
        /// running marker written, ICrashReports registered, the object with CrashLogEvents made, nothing said off a
        /// phone); Stop unhooks Unity's log and App's frame loop and its object goes.
        [UnityTest]
        public IEnumerator StartIsOnceARunOverTheRegisteredFilesAndStopUnhooksIt()
        {
            CrashLog.Start();
            Assert.That(CrashLog.Current, Is.Null, "no files folder registered: no crash log, no file");
            var said = new TestLines();
            Services.Register<IFileStore>(files);
            Services.Register<IClock>(clock);
            Services.Register<ILog>(said);
            CrashLog.Start();
            DiagLog first = CrashLog.Current;
            Assert.That(first, Is.Not.Null);
            Assert.That(Services.Get<ICrashReports>(), Is.SameAs(first), "the settings screens' ICrashReports");
            Assert.That(files.Exists(DiagLog.MARKER), Is.True, "the running marker");
            Assert.That(said.Lines, Is.Empty, "off a phone Android's exit reasons are not asked for, and nothing is said");
            GameObject host = CrashLog.HostForTests;
            Assert.That(host, Is.Not.Null);
            Assert.That(host.name, Is.EqualTo(CrashLog.HostName));
            Assert.That(host.GetComponent<CrashLogEvents>(), Is.Not.Null);
            CrashLog.Start();
            Assert.That(CrashLog.Current, Is.SameAs(first), "once a run over the same files");
            Assert.That(CrashLog.HostForTests, Is.SameAs(host));

            CrashLog.Stop();
            Assert.That(CrashLog.Current, Is.Null);
            Assert.That(CrashLog.HostForTests, Is.Null);
            ThrowAndLog(new InvalidOperationException("after the stop"));
            Pump.StepForTests(0.016);
            Assert.That(first.Queue.Files(), Is.Empty, "Unity's log and the app's frame loop reach it no more");
            yield return null;
            Assert.That(host == null, Is.True, "its object went");
        }

        // ------------------------------------------------------------------ what a report says of the phone

        /// The installed app's version, not the one the game tells its servers (BuildInfo.Version / VersionCode: 1.14.1 and
        /// 32 in every build): wa-diag opens a crash marked FIXED again only when a version from its fixed_in on reports it,
        /// so with the fixed 32 no crash of a later release would ever have come back.
        [Test]
        public void AReportSaysTheInstalledVersionsNameAndCode()
        {
            DiagDevice d = CrashLog.DeviceNow();
            Assert.That(d.Ver, Is.EqualTo(Application.version));
            Assert.That(d.Code, Is.EqualTo(FileStore.InstalledVersionCode()));
            Assert.That(d.Code, Is.Not.EqualTo(BuildInfo.VersionCode), "not the number the game's servers are told");
            Assert.That(DiagReport.VerOf(d.Ver), Is.EqualTo(BuildInfo.Version), "a test build's name begins with the game's version");
        }

        [Test]
        public void AReportSaysWhatSystemInfoSays()
        {
            if (Application.platform == RuntimePlatform.Android)
                Assert.Ignore("off a phone: a phone's OS is OsOf's (OsOfReadsAndroidsLine)");
            DiagDevice d = CrashLog.DeviceNow();
            Assert.That(d.Os, Is.EqualTo(SystemInfo.operatingSystemFamily.ToString()), "off a phone: the OS family");
            Assert.That(d.Api, Is.EqualTo(0L));
            Assert.That(d.Model, Is.EqualTo(SystemInfo.deviceModel ?? ""));
            Assert.That(d.Gfx, Is.EqualTo(SystemInfo.graphicsDeviceType.ToString()));
            Assert.That(d.Mem, Is.EqualTo((long)Math.Max(0, SystemInfo.systemMemorySize)));
            Assert.That(d.Scene, Is.EqualTo(SceneManager.GetActiveScene().name ?? ""));
        }

        [TestCase("Android OS 13 / API-33 (TP1A.220624.014/A145FXXU1AWA1)", true, "Other", "Android 13", 33L)]
        [TestCase("Android OS 11 / API-30 (RP1A.200720.012/G988BXXU5CTKG)", true, "Other", "Android 11", 30L)]
        [TestCase("Android OS 14 / API-34", true, "Other", "Android 14", 34L)]
        [TestCase("Android OS  / API-35 (AP3A)", true, "Other", "Android", 35L)]
        [TestCase("Android 13", true, "Other", "Android", 0L)]
        [TestCase(null, true, null, "Android", 0L)]
        [TestCase("Ubuntu 22.04.4 LTS 64bit", false, "Linux", "Linux", 0L)]
        [TestCase("Windows 11  (10.0.22631) 64bit", false, "Windows", "Windows", 0L)]
        [TestCase("Mac OS X 14.4.1", false, null, "", 0L)]
        public void OsOfReadsAndroidsLine(string operatingSystem, bool android, string family, string os, long api)
        {
            CrashLog.OsOf(operatingSystem, android, family, out string gotOs, out long gotApi);
            Assert.That(gotOs, Is.EqualTo(os));
            Assert.That(gotApi, Is.EqualTo(api));
        }

        [Test]
        public void TheRingsLetterOfEachLogType()
        {
            Assert.That(CrashLog.Letter(LogType.Log), Is.EqualTo('I'));
            Assert.That(CrashLog.Letter(LogType.Warning), Is.EqualTo('W'));
            Assert.That(CrashLog.Letter(LogType.Error), Is.EqualTo('E'));
            Assert.That(CrashLog.Letter(LogType.Assert), Is.EqualTo('A'));
            Assert.That(CrashLog.Letter(LogType.Exception), Is.EqualTo('X'));
        }
    }
}
