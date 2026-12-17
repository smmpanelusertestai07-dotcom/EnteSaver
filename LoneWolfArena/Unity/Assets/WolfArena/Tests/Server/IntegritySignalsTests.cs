// Assembly WolfArena.Server.Tests (engine-free, also under dotnet): the phone's integrity signals (Server/Diag/
// IntegritySignals.cs, the sp-secure lane) with a fake phone: nothing is probed or sent outside a release build, each
// signal's 1, 0 and ? (a failed look is never a 1), the report's fixed words, and the hello and the match ticket asks
// that carry it only when the run probed. App's AndroidIntegrityProbe (the phone's answers): the integration's phone steps.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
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
        public void NothingProbed() => IntegrityReport.SetProbed("");

        [Test]
        public void NothingIsProbedOrSentOutsideAReleaseBuild()
        {
            var phone = new FakePhone();
            Assert.That(IntegritySignals.Probe(phone, false), Is.EqualTo(""));
            Assert.That(phone.Asked, Is.Zero, "the phone is not even asked");
            Assert.That(IntegritySignals.Probe(null, true), Is.EqualTo(""));
            Assert.That(IntegrityReport.Text(), Is.EqualTo(""));
            Assert.That(ServerApi.HelloBodyFor(null, "WOLF").Has("integrity"), Is.False, "the hello stays the Godot game's");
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
        public void TheHelloOfAReleaseCarriesTheReportInFixedWordsOnly()
        {
            IntegrityReport.SetProbed(IntegritySignals.Probe(new FakePhone(), true));
            string text = IntegrityReport.Text();
            Assert.That(text, Does.Match("^v1 sig=(ok|mismatch|unknown) dbg=0 trace=0 su=0 tk=0 hook=0$"));
            GDict body = ServerApi.HelloBodyFor(null, "WOLF");
            Assert.That(GV.Str(body["integrity"]), Is.EqualTo(text));
            Assert.That(GV.Str(body["name"]), Is.EqualTo("WOLF"), "the rest of the hello as before");

            IntegrityReport.SetProbed(IntegritySignals.Probe(new FakePhone { Throw = true }, true));
            Assert.That(IntegrityReport.Text(), Does.Match("^v1 sig=[a-z]+( [a-z]+=[01?])+$"), "words, digits and ? only");
        }

        [Test]
        public void EveryTicketAskOfAReleaseCarriesTheReportAndATestBuildsNone()
        {
            var sent = new List<GDict>();
            var search = new MatchSearch((body, done) => sent.Add(body), () => "q1");
            search.Quick(1, 1, 7);
            Assert.That(sent[0].Has("integrity"), Is.False, "nothing probed: the ask is as before");
            Assert.That(GV.Str(sent[0]["q"]), Is.EqualTo("q1"));

            IntegrityReport.SetProbed(IntegritySignals.Probe(new FakePhone { Debugger = true }, true));
            search.Quick(2, 1, 7);
            Assert.That(GV.Str(sent[1]["integrity"]), Is.EqualTo(IntegrityReport.Text()));
            Assert.That(GV.Str(sent[1]["integrity"]), Does.Contain(" dbg=1 "));
            Assert.That(GV.Int(sent[1]["mode"]), Is.EqualTo(2L), "the rest of the ask as before");

            search.Leave();
            Assert.That(sent[2].Has("leave"), Is.True);
            Assert.That(sent[2].Has("integrity"), Is.False, "a leave asks for no seat");
        }
    }
}
