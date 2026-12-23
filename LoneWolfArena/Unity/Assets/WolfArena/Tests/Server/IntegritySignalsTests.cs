// Assembly WolfArena.Server.Tests (engine-free, also under dotnet): the phone's integrity signals (Server/Diag/
// IntegritySignals.cs, the sp-secure lane) with a fake phone: nothing is probed or sent outside a release build or while
// the report's switch is off (SEND_SIGNALS, off until the owner approves the Privacy Notice's words for it), each
// signal's 1, 0 and ? (a failed look is never a 1), the report's fixed words, the match ticket asks that carry it only
// when the run probed and sends, the hello that never does, and the notice's words: one phrase for each signal, shown
// exactly while the report is sent (Tests/UI/LoginTests.cs holds the notice's section to them). App's
// AndroidIntegrityProbe (the phone's answers): the integration's phone steps.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    [Category("Golden")]
    public sealed class IntegritySignalsTests
    {
        const string CleanStatus = "Name:\tcom.lonewolf.arena\nState:\tR (running)\nTracerPid:\t0\nUid:\t10234\n";
        const string CleanMaps = "7a1c000000-7a1c021000 r-xp 00000000 fd:05 1234 /data/app/~~x/com.lonewolf.arena-1/lib/arm64/libil2cpp.so\n"
                                 + "7a1d000000-7a1d001000 rw-p 00000000 00:00 0 [anon:libc_malloc]\n";

        sealed class FakePhone : IIntegrityProbe
        {
            public bool Debugger;
            public string Status = CleanStatus, Maps = CleanMaps, Tags = "release-keys";
            public readonly HashSet<string> Present = new HashSet<string>(StringComparer.Ordinal);
            public bool Throw;
            public int Asked;

            public bool JavaDebuggerConnected()
            {
                Asked++;
                if (Throw)
                    throw new InvalidOperationException("no Java");
                return Debugger;
            }

            public string ProcStatus() => Throw ? throw new UnauthorizedAccessException("status") : Status;
            public string ProcMaps() => Throw ? throw new UnauthorizedAccessException("maps") : Maps;

            public bool AnyExists(IReadOnlyList<string> paths)
            {
                if (Throw)
                    throw new UnauthorizedAccessException("paths");
                foreach (string path in paths)
                {
                    if (Present.Contains(path))
                        return true;
                }
                return false;
            }

            public string BuildTags() => Throw ? throw new InvalidOperationException("no Java") : Tags;
        }

        [TearDown]
        public void NothingProbedOrSent()
        {
            IntegrityReport.SetProbed("");
            IntegrityReport.SendAsked = false;
        }

        /// <summary>The probe of a release build with the report sent (the switch for this test only), as App's
        /// IntegrityStart makes it.</summary>
        static void ProbedAndSent(FakePhone phone)
        {
            IntegrityReport.SendAsked = true;
            IntegrityReport.ProbeAtStart(phone, true);
        }

        [Test]
        public void NothingIsProbedOrSentOutsideAReleaseBuild()
        {
            var phone = new FakePhone();
            Assert.That(IntegritySignals.Probe(phone, false), Is.EqualTo(""));
            Assert.That(phone.Asked, Is.Zero, "the phone is not even asked");
            Assert.That(IntegritySignals.Probe(null, true), Is.EqualTo(""));
            IntegrityReport.SendAsked = true;
            IntegrityReport.ProbeAtStart(phone, false);
            Assert.That(phone.Asked, Is.Zero, "a test build does not ask the phone, even with the report sent");
            Assert.That(IntegrityReport.Text(), Is.EqualTo(""));
            IntegrityReport.ProbeAtStart(null, true);
            Assert.That(IntegrityReport.Text(), Is.EqualTo(""), "no phone to ask: nothing to send");
        }

        [Test]
        public void WhileTheSwitchIsOffNoBuildProbesOrSendsAndTheNoticeSaysNothingOfIt()
        {
            Assert.That(IntegrityReport.SEND_SIGNALS, Is.False, "off until the owner approves the Privacy Notice's words for the report");
            Assert.That(IntegrityReport.SendingOn(), Is.False);
            var phone = new FakePhone();
            IntegrityReport.ProbeAtStart(phone, true);
            Assert.That(phone.Asked, Is.Zero, "a release build does not even ask the phone");
            Assert.That(IntegrityReport.Text(), Is.EqualTo(""));
            Assert.That(IntegrityReport.NoticeWords(), Is.EqualTo(""), "the notice says nothing of a report no ask carries");

            IntegrityReport.SetProbed(IntegritySignals.Probe(phone, true));
            Assert.That(IntegrityReport.Text(), Is.EqualTo(""), "even a report probed by hand is not sent");
            var sent = new List<GDict>();
            new MatchSearch((body, done) => sent.Add(body), () => "q1").Quick(1, 1, 7);
            Assert.That(sent[0].Has("integrity"), Is.False, "no ticket ask carries it");
        }

        [Test]
        public void TheHelloNeverCarriesTheReport()
        {
            ProbedAndSent(new FakePhone { Debugger = true });
            Assert.That(IntegrityReport.Text(), Is.Not.Empty, "the report is sent: with the ticket asks");
            var hello = ServerApi.HelloBodyFor(null, "WOLF").Keys();
            hello.Sort(StringComparer.Ordinal);
            Assert.That(hello, Is.EqualTo(new[] { "name", "pk", "ver" }), "the hello stays the Godot game's in every build");
        }

        [Test]
        public void ACleanPhoneShowsNothing()
        {
            Assert.That(IntegritySignals.Probe(new FakePhone(), true), Is.EqualTo("dbg=0 trace=0 su=0 tk=0 hook=0"));
        }

        [Test]
        public void ARootedHookedDebuggedPhoneShowsEachSignal()
        {
            var phone = new FakePhone
            {
                Debugger = true,
                Status = CleanStatus.Replace("TracerPid:\t0", "TracerPid:\t4711"),
                Maps = CleanMaps + "7b00000000-7b00100000 r-xp 00000000 fd:05 99 /data/local/tmp/re.frida.server/frida-agent-64.so\n",
                Tags = "test-keys",
            };
            phone.Present.Add("/data/adb/magisk");
            Assert.That(IntegritySignals.Probe(phone, true), Is.EqualTo("dbg=1 trace=1 su=1 tk=1 hook=1"));

            Assert.That(IntegritySignals.Hooked("1-2 r-xp 0 0 0 /system/framework/XposedBridge.jar\n"), Is.True, "whatever the letter case");
            Assert.That(IntegritySignals.Hooked("1-2 r-xp 0 0 0 /system/lib64/libhwui.so\n"), Is.False, "a library without a mark");
            Assert.That(IntegritySignals.Hooked("1-2 rw-p 0 0 0 [anon:frida]\n"), Is.False, "only a mapped file's name counts");
        }

        [Test]
        public void ALookThatFailsIsUnknownNeverSeen()
        {
            Assert.That(IntegritySignals.Probe(new FakePhone { Throw = true }, true), Is.EqualTo("dbg=? trace=? su=? tk=? hook=?"));
            Assert.That(IntegritySignals.Probe(new FakePhone { Status = null, Maps = null, Tags = null }, true),
                Is.EqualTo("dbg=0 trace=? su=0 tk=? hook=?"));
            Assert.That(IntegritySignals.Traced("Name:\tx\n"), Is.Null, "no TracerPid line");
            Assert.That(IntegritySignals.Traced("TracerPid:\tabc\n"), Is.Null);
            Assert.That(IntegritySignals.Traced("TracerPid:\t-1\n"), Is.Null, "not a pid");
            Assert.That(IntegritySignals.Traced("TracerPid:\t0\r\n"), Is.False);
        }

        [Test]
        public void TheCertificatesWordIsGuardsState()
        {
            Assert.That(IntegritySignals.SignatureWord("ok"), Is.EqualTo("ok"));
            Assert.That(IntegritySignals.SignatureWord("mismatch"), Is.EqualTo("mismatch"));
            Assert.That(IntegritySignals.SignatureWord("mismatch (no signer list)"), Is.EqualTo("mismatch"));
            Assert.That(IntegritySignals.SignatureWord("unknown (no signer list)"), Is.EqualTo("unknown"));
            Assert.That(IntegritySignals.SignatureWord("not android"), Is.EqualTo("unknown"));
            Assert.That(IntegritySignals.SignatureWord("unchecked"), Is.EqualTo("unknown"));
            Assert.That(IntegritySignals.SignatureWord(null), Is.EqualTo("unknown"));
        }

        [Test]
        public void TheReportIsFixedWordsOnly()
        {
            ProbedAndSent(new FakePhone());
            Assert.That(IntegrityReport.Text(), Does.Match("^v1 sig=(ok|mismatch|unknown) dbg=0 trace=0 su=0 tk=0 hook=0$"));

            ProbedAndSent(new FakePhone { Throw = true });
            Assert.That(IntegrityReport.Text(), Does.Match("^v1 sig=[a-z]+( [a-z]+=[01?])+$"), "words, digits and ? only");
        }

        [Test]
        public void EveryTicketAskOfAReleaseCarriesTheReportAndATestBuildsNone()
        {
            var sent = new List<GDict>();
            var search = new MatchSearch((body, done) => sent.Add(body), () => "q1");
            IntegrityReport.SendAsked = true;
            search.Quick(1, 1, 7);
            Assert.That(sent[0].Has("integrity"), Is.False, "nothing probed (a test build): the ask is as before");
            Assert.That(GV.Str(sent[0]["q"]), Is.EqualTo("q1"));

            ProbedAndSent(new FakePhone { Debugger = true });
            search.Quick(2, 1, 7);
            Assert.That(GV.Str(sent[1]["integrity"]), Is.EqualTo(IntegrityReport.Text()));
            Assert.That(GV.Str(sent[1]["integrity"]), Does.Contain(" dbg=1 "));
            Assert.That(GV.Int(sent[1]["mode"]), Is.EqualTo(2L), "the rest of the ask as before");

            search.Leave();
            Assert.That(sent[2].Has("leave"), Is.True);
            Assert.That(sent[2].Has("integrity"), Is.False, "a leave asks for no seat");
        }

        /// <summary>What the Privacy Notice says of each signal of the report (IntegrityReport.NOTICE): the report's every
        /// word has its phrase, so a signal added to the report without the notice's words fails here.</summary>
        static readonly Dictionary<string, string> NoticeOf = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "sig", "whether the app is signed with the game's own certificate" },
            { "dbg", "whether a debugger" },
            { "trace", "or another program is attached to the game" },
            { "su", "whether the phone is rooted" },
            { "tk", "runs a test build of Android" },
            { "hook", "whether a known cheating tool is loaded into the game" },
        };

        [Test]
        public void TheNoticesWordsNameEverySignalAndShowExactlyWhileTheReportIsSent()
        {
            ProbedAndSent(new FakePhone());
            var words = new List<string>();
            foreach (string part in IntegrityReport.Text().Split(' '))
            {
                int eq = part.IndexOf('=');
                if (eq > 0)
                    words.Add(part.Substring(0, eq));
            }
            Assert.That(words, Is.EqualTo(new[] { "sig", "dbg", "trace", "su", "tk", "hook" }), "the report's words");
            foreach (string word in words)
            {
                Assert.That(NoticeOf.ContainsKey(word), Is.True, "the notice has words for \"" + word + "\"");
                Assert.That(IntegrityReport.NOTICE, Does.Contain(NoticeOf[word]), "the notice's words for \"" + word + "\"");
            }
            Assert.That(IntegrityReport.NOTICE, Does.Contain("They say nothing about you or your files"));
            Assert.That(IntegrityReport.NOTICE, Does.Contain("the server uses them only for that match: it does not keep them"));
            Assert.That(IntegrityReport.NoticeWords(), Is.EqualTo(" " + IntegrityReport.NOTICE), "shown while the report is sent");

            IntegrityReport.SendAsked = false;
            Assert.That(IntegrityReport.NoticeWords(), Is.EqualTo(""), "and only then");
        }
    }
}
