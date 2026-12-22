// lan21 (UNITY ONLY; MI-1, VC-RISK-01): PLAY WITHOUT INTERNET's mic check and a LOCAL match's MIC tap (NetVoice's
// StartMicCheck, MicHeld, InLocalMatch, MicNote; Net.Protocol's LanMicCheck, which the page steps). On HOST or JOIN, with
// MIC not OFF, the microphone runs NetVoice.MIC_CHECK_MS before any pairing, so Android's questions about it come on that
// page and not while the LAN match loads: nothing is sent, no NO MIC INPUT restart; exact zeros (the Quick Settings switch
// off) hold the mic OFF for that LAN match, with MIC_OFF_NOTE, until the player picks a MIC MODE or the match ends; away
// from the app the check waits. In a LOCAL match a MIC tap without the permission asks nothing: LOBBY_FIRST_NOTE. Godot
// has no such check; what it does is unchanged (NetVoiceTests).
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.Relay
{
    [Category("Golden")]
    public class NetVoiceMicCheckTests
    {
        FakeClock clock;
        RecordingLog log;
        MemoryFileStore files;
        GameState game;
        bool granted;
        int asked, refusals;
        readonly List<string> notes = new List<string>();
        bool savedTone;

        [SetUp]
        public void Fresh()
        {
            savedTone = NetVoice.ToneSource;
            NetVoice.ToneSource = false;
            NetVoice.ResetForTests();
            Services.Reset();
            CarryOver.ResetForTests();
            granted = true;
            asked = 0;
            refusals = 0;
            notes.Clear();
        }

        [TearDown]
        public void Forget()
        {
            NetVoice.ToneSource = savedTone;
            NetVoice.ResetForTests();
            Services.Reset();
            CarryOver.ResetForTests();
        }

        /// The game's hub on Android (the OS seam the test's: `granted`; a question counts `asked`), in the tree, with
        /// the settings of a new install and MIC MODE `mic`, its own clock at 100 s and a microphone at 8 kHz; its notes go
        /// to `notes`, its refusals to `refusals`.
        NetVoice Voice(out FakeVoiceIo io, long mic = NetVoice.ALL)
        {
            clock = new FakeClock { TicksUs = 100_000_000 };
            log = new RecordingLog();
            files = new MemoryFileStore();
            game = new GameState(files, clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            game.LoadAll();
            game.Settings["mic_mode"] = mic;
            io = new FakeVoiceIo { SourceRate = 8000.0 };
            var v = new NetVoice(game, null, clock, log, io);
            v.OnAndroid = true;
            v.OsGranted = () => granted;
            v.OsRequest = () =>
            {
                asked += 1;
                return granted;
            };
            v.MicNote += t => notes.Add(t);
            v.MicRefused += () => refusals += 1;
            v.Ready();
            NetVoice.Hub = v;
            log.Lines.Clear();
            return v;
        }

        /// PLAY WITHOUT INTERNET's match (Game.session, as App's LanHooks sets it): a 1 vs 1 in its session.
        Cloud LanMatch()
        {
            var c = new Cloud(null, clock, files, game, null, log) { MyId = "me" };
            c.Opponent = new GDict { ["id"] = "op", ["name"] = "Rex" };
            c.InSession = true;
            NetVoice.GameSession = () => c;
            return c;
        }

        /// `ms` of the microphone giving `value`, in 100 ms steps (the clock and the hub's Process with each).
        void Feed(NetVoice v, FakeVoiceIo io, long ms, float value = 0f)
        {
            for (long t = 0; t < ms; t += 100)
            {
                for (int i = 0; i < NetVoice.FRAME_SAMPLES; i++)
                    io.Mic.Add(value);
                clock.TicksUs += 100_000;
                v.Process(0.1);
            }
        }

        [Test]
        public void ZerosOnThePageHoldTheMicOffForTheLanMatchUntilAMicTap()
        {
            NetVoice v = Voice(out FakeVoiceIo io);
            Assert.That(v.StartMicCheck(), Is.True, "HOST or JOIN with MIC ALL: the check starts");
            Assert.That(asked, Is.EqualTo(0), "the permission is there: nothing asked");
            Assert.That(v.StartMicCheck(), Is.False, "one at a time");
            v.Process(0.016);
            Assert.That(v.Capturing && io.Plays == 1, Is.True, "no channel on the page, yet the microphone runs for the check");
            Feed(v, io, NetVoice.MIC_CHECK_MS - 100);
            Assert.That(v.Checking && !v.MicHeld, Is.True, "still listening");
            Feed(v, io, 100);
            Assert.That(v.Checking, Is.False);
            Assert.That(v.MicHeld, Is.True, "only exact zeros: the Quick Settings switch is off");
            Assert.That(notes, Is.EqualTo(new[] { NetVoice.MIC_OFF_NOTE }));
            Assert.That(v.CheckNote, Is.EqualTo("MIC ACCESS IS OFF IN QUICK SETTINGS"), "the page's line");
            Assert.That(log.Lines, Is.EqualTo(new[] { "print: voice: mic check: only silence" }));
            Assert.That(v.NoInput || v.Restarts > 0, Is.False, "no NO MIC INPUT restart during the check (no second dialog)");
            Assert.That(v.FramesSent, Is.EqualTo(0), "the check sends nothing");
            v.Process(0.016);
            Assert.That(v.Capturing || io.Stops != 1, Is.False, "the check's microphone stops");
            Assert.That(NetVoice.MicMode(game), Is.EqualTo(NetVoice.ALL), "out of a LAN match the hold changes nothing");
            // the pairing: the LAN match's MIC is OFF, its buttons say so, and the microphone never starts
            LanMatch();
            Assert.That(v.MicMode() == NetVoice.OFF && NetVoice.MicMode(game) == NetVoice.OFF, Is.True, "held OFF in the LAN match");
            Assert.That(NetVoice.SavedMicMode(game), Is.EqualTo(NetVoice.ALL), "the player's MIC MODE stays saved");
            Assert.That(v.Channel(), Is.EqualTo("match"));
            Feed(v, io, 3000);
            Assert.That(v.Capturing, Is.False, "no microphone while the match loads: no system dialog there");
            Assert.That(io.Plays, Is.EqualTo(1));
            // the player taps MIC and picks ALL: the hold ends, the microphone runs
            v.SetMicMode(NetVoice.ALL);
            Assert.That(v.MicHeld || v.CheckNote != "", Is.False, "a MIC MODE pick ends the hold");
            v.Process(0.016);
            Assert.That(v.Capturing, Is.True, "MIC ALL in the LAN match again");
            Assert.That(asked, Is.EqualTo(0));
        }

        [Test]
        public void TheMicHeardEndsTheCheckAndHoldsNothing()
        {
            NetVoice v = Voice(out FakeVoiceIo io);
            v.StartMicCheck();
            v.Process(0.016);
            Feed(v, io, 300);
            Feed(v, io, 100, 0.001f);
            Assert.That(v.Checking || v.MicHeld, Is.False, "a sample that is not silence: the microphone works");
            Assert.That(notes, Is.Empty);
            Assert.That(v.Level, Is.EqualTo(0.0), "nothing shown: the meter's level stays 0");
            v.Process(0.016);
            Assert.That(v.Capturing, Is.False, "the check's microphone stops");
            LanMatch();
            Assert.That(v.MicMode(), Is.EqualTo(NetVoice.ALL), "MIC ALL in the LAN match");
            v.Process(0.016);
            Assert.That(v.Capturing, Is.True);
        }

        [Test]
        public void NoCheckWithTheMicOffOffAndroidWithTheToneOrInALocalMatch()
        {
            NetVoice v = Voice(out _, NetVoice.OFF);
            Assert.That(v.StartMicCheck(), Is.False, "MIC OFF: nothing to check");
            game.Settings["mic_mode"] = (long)NetVoice.GROUP;
            v.OnAndroid = false;
            Assert.That(v.StartMicCheck(), Is.False, "not Android: no such switch");
            v.OnAndroid = true;
            NetVoice.ToneSource = true;
            Assert.That(v.StartMicCheck(), Is.False, "the test tone has no microphone");
            NetVoice.ToneSource = false;
            LanMatch();
            Assert.That(v.StartMicCheck(), Is.False, "paired already: the check is the lobby's");
            Assert.That(v.Checking || asked > 0, Is.False);
        }

        [Test]
        public void AwayFromTheAppTheCheckWaitsThenStartsItsTimeAgain()
        {
            NetVoice v = Voice(out FakeVoiceIo io);
            v.StartMicCheck();
            v.Process(0.016);
            Feed(v, io, 1500);
            // Android's "unblock the microphone?" dialog over the game: the focus goes, then the game pauses
            v.Notification(NetVoice.AppEvent.FocusOut);
            v.Process(0.016);
            Assert.That(v.Capturing, Is.False, "away: the check's microphone stops");
            clock.TicksUs += 10_000_000;
            v.Process(0.1);
            v.Notification(NetVoice.AppEvent.Paused);
            clock.TicksUs += 10_000_000;
            v.Process(0.1);
            Assert.That(v.Checking && !v.MicHeld, Is.True, "away: the check waits");
            v.Notification(NetVoice.AppEvent.Resumed);
            v.Notification(NetVoice.AppEvent.FocusIn);
            v.Process(0.016);
            Assert.That(v.Capturing, Is.True, "back: the microphone again");
            Feed(v, io, NetVoice.MIC_CHECK_MS - 100);
            Assert.That(v.Checking, Is.True, "its time starts again once the app is back");
            Feed(v, io, 100);
            Assert.That(v.MicHeld, Is.True, "CANCEL on the dialog: still zeros, so held OFF");
            // a pause alone (a call) stops the microphone and the time with it
            v.SetMicMode(NetVoice.ALL);
            v.StartMicCheck();
            v.Process(0.016);
            Feed(v, io, 1000);
            v.Notification(NetVoice.AppEvent.Paused);
            clock.TicksUs += 30_000_000;
            v.Process(0.1);
            Assert.That(v.Checking && !v.Capturing, Is.True);
            v.Notification(NetVoice.AppEvent.Resumed);
            v.Process(0.016);
            Feed(v, io, 1500);
            Assert.That(v.Checking, Is.True, "the time counts only while the microphone runs");
            Feed(v, io, 500, 0.002f);
            Assert.That(v.Checking || v.MicHeld, Is.False, "UNBLOCK on the dialog: heard, no hold");
        }

        [Test]
        public void TheLanMatchsEndOrANewCheckLetsTheHoldGo()
        {
            NetVoice v = Voice(out FakeVoiceIo io);
            v.StartMicCheck();
            v.Process(0.016);
            Feed(v, io, NetVoice.MIC_CHECK_MS);
            Cloud c = LanMatch();
            v.Process(0.016);
            Assert.That(v.MicMode(), Is.EqualTo(NetVoice.OFF));
            c.InSession = false;
            v.Process(0.016);
            Assert.That(v.MicHeld || v.CheckNote != "", Is.False, "the match is over: so is its hold");
            Assert.That(v.MicMode(), Is.EqualTo(NetVoice.ALL));
            v.StartMicCheck();
            v.Process(0.016);
            Feed(v, io, NetVoice.MIC_CHECK_MS);
            Assert.That(v.MicHeld, Is.True);
            Assert.That(v.StartMicCheck(), Is.True, "HOST or JOIN again: a new check");
            Assert.That(v.MicHeld, Is.False, "... which starts without the old hold");
            // the player sets MIC OFF while it listens: the check ends with no hold
            v.Process(0.016);
            v.SetMicMode(NetVoice.OFF);
            Feed(v, io, NetVoice.MIC_CHECK_MS);
            Assert.That(v.Checking || v.MicHeld || v.Capturing, Is.False);
        }

        [Test]
        public void HeldOffTheSavedModeIsStillCheckedAsGodotsIs()
        {
            // check_saved_mode reads the saved MIC MODE (Godot's mic_mode()), not the hold: the permission taken away in
            // the phone's settings during a held LAN match sets it OFF on the way back, as anywhere else
            NetVoice v = Voice(out FakeVoiceIo io);
            v.StartMicCheck();
            v.Process(0.016);
            Feed(v, io, NetVoice.MIC_CHECK_MS);
            Cloud c = LanMatch();
            Assert.That(v.MicHeld && v.MicMode() == NetVoice.OFF, Is.True, "held OFF in the LAN match");
            granted = false;
            v.Notification(NetVoice.AppEvent.Paused);
            v.Notification(NetVoice.AppEvent.Resumed);
            Assert.That(NetVoice.SavedMicMode(game), Is.EqualTo(NetVoice.OFF), "no permission: the saved MIC MODE is OFF");
            c.InSession = false;
            v.Process(0.016);
            Assert.That(v.MicMode() == NetVoice.OFF && !v.Capturing, Is.True, "after the match too: OFF, no microphone");
        }

        [Test]
        public void APairingDuringTheCheckLetsItsEndDecideWithNoRestart()
        {
            // the other phone pairs 1 s into the check (it waited while Android's dialog was up): the LAN match's MIC ALL
            // keeps the microphone on, yet the check's end decides, not NO MIC INPUT, whose restart 2 s after the start
            // would open the microphone again in the LAN match (a second dialog: Android waits only 2 s after CANCEL)
            NetVoice v = Voice(out FakeVoiceIo io);
            Assert.That(v.StartMicCheck(), Is.True);
            v.Process(0.016);
            Feed(v, io, 1000);
            LanMatch();
            Feed(v, io, NetVoice.MIC_CHECK_MS);
            Assert.That(v.Checking, Is.False);
            Assert.That(v.MicHeld && v.MicMode() == NetVoice.OFF, Is.True, "only zeros: held OFF for the LAN match");
            Assert.That(v.Restarts == 0 && !v.NoInput, Is.True, "no NO MIC INPUT restart while the check runs");
            Assert.That(notes, Is.EqualTo(new[] { NetVoice.MIC_OFF_NOTE }));
            Assert.That(v.FramesSent, Is.EqualTo(0), "only zeros: nothing went out");
            v.Process(0.016);
            Assert.That(v.Capturing, Is.False, "held OFF: the microphone stops");
            Assert.That(io.Plays == 1 && io.Stops == 1, Is.True, "started once, stopped once: never again in the LAN match");
        }

        [Test]
        public void TheCheckAsksForAMissingPermissionOnThePage()
        {
            granted = false;
            NetVoice v = Voice(out FakeVoiceIo io, NetVoice.OFF);
            game.Settings["mic_mode"] = (long)NetVoice.ALL;   // (the system's question was open when the app last closed)
            Assert.That(v.StartMicCheck(), Is.True);
            Assert.That(asked == 1 && v.PermState == NetVoice.PERM_WAITING, Is.True, "the question comes on the page");
            v.Process(0.016);
            Assert.That(v.Capturing, Is.False, "no microphone before the answer");
            granted = true;
            v.OnPermission(NetVoice.MIC_PERMISSION, true);
            v.Process(0.016);
            Assert.That(v.Capturing, Is.True);
            Feed(v, io, NetVoice.MIC_CHECK_MS);
            Assert.That(v.MicHeld, Is.True, "allowed, but zeros: held OFF");
            // refused on the page: MIC OFF (mic_refused's note), the check ends with no hold
            granted = false;
            v.PermState = NetVoice.PERM_NOT_ASKED;
            v.Denials = 0;
            game.Settings["mic_mode"] = (long)NetVoice.ALL;
            Assert.That(v.StartMicCheck(), Is.True);
            clock.TicksUs += 1_000_000;
            v.Notification(NetVoice.AppEvent.FocusOut);
            v.OnPermission(NetVoice.MIC_PERMISSION, false);
            v.Notification(NetVoice.AppEvent.FocusIn);
            v.Process(0.016);
            Assert.That(refusals, Is.EqualTo(1));
            Assert.That(v.Checking || v.MicHeld, Is.False, "refused: MIC is OFF anyway");
            Assert.That(NetVoice.SavedMicMode(game), Is.EqualTo(NetVoice.OFF));
        }

        [Test]
        public void ALocalMatchsMicTapWithoutThePermissionAsksNothing()
        {
            granted = false;
            NetVoice v = Voice(out _, NetVoice.OFF);
            Cloud c = LanMatch();
            v.SetMicMode(NetVoice.ALL);
            Assert.That(asked, Is.EqualTo(0), "no question in a LOCAL match: it would pause the match");
            Assert.That(notes, Is.EqualTo(new[] { "ALLOW THE MIC IN THE LOBBY FIRST" }));
            Assert.That(NetVoice.SavedMicMode(game), Is.EqualTo(NetVoice.OFF), "the mic OFF again");
            Assert.That(refusals, Is.EqualTo(0), "not a refusal");
            Assert.That(v.PermState, Is.EqualTo(NetVoice.PERM_NOT_ASKED), "the permission's state stays");
            Assert.That(v.AskMic(), Is.False, "TALK or the MIC TEST: the same");
            Assert.That(asked == 0 && notes.Count == 2, Is.True);
            // in the lobby the tap asks Android
            c.InSession = false;
            v.SetMicMode(NetVoice.ALL);
            Assert.That(asked == 1 && v.PermState == NetVoice.PERM_WAITING, Is.True);
            // with the permission a LOCAL match's tap needs no question and says nothing
            granted = true;
            v.OnPermission(NetVoice.MIC_PERMISSION, true);
            c.InSession = true;
            v.SetMicMode(NetVoice.GROUP);
            Assert.That(NetVoice.SavedMicMode(game), Is.EqualTo(NetVoice.GROUP));
            Assert.That(asked == 1 && notes.Count == 2, Is.True);
        }

        [Test]
        public void DeniedForGoodALocalMatchsTapStillSaysWhereToAllowIt()
        {
            granted = false;
            NetVoice v = Voice(out _, NetVoice.OFF);
            LanMatch();
            v.PermState = NetVoice.PERM_DENIED_FOREVER;
            v.SetMicMode(NetVoice.ALL);
            Assert.That(refusals == 1 && notes.Count == 0 && asked == 0, Is.True,
                "Android asks no more: mic_refused's note (the phone's settings), as out of a match");
        }

        [Test]
        public void ThePageStartsTheCheckOnHostOrJoinAndShowsItsNote()
        {
            NetVoice v = Voice(out FakeVoiceIo io);
            var lan = new Lan(null, clock, files, game, null, log, null);
            var check = new LanMicCheck();
            check.Step(null, v);
            check.Step(lan, v);
            Assert.That(v.Checking, Is.False, "HOST and JOIN on the page: no check yet");
            lan.Want = "host";
            check.Step(lan, v);
            Assert.That(v.Checking, Is.True, "HOST (getting ready): the check, before any pairing");
            v.Process(0.016);
            Feed(v, io, NetVoice.MIC_CHECK_MS);
            lan.Want = "";
            lan.Role = "host";
            check.Step(lan, v);
            Assert.That(v.Checking, Is.False, "still hosting: no second check");
            Assert.That(LanMicCheck.Status("WAITING FOR THE OTHER PHONE...", v),
                Is.EqualTo("WAITING FOR THE OTHER PHONE...\nMIC ACCESS IS OFF IN QUICK SETTINGS"));
            Assert.That(LanMicCheck.Status("", v), Is.EqualTo("MIC ACCESS IS OFF IN QUICK SETTINGS"));
            Assert.That(LanMicCheck.Status("PLAY WITHOUT INTERNET", null), Is.EqualTo("PLAY WITHOUT INTERNET"), "no hub");
            lan.Role = "";
            check.Step(lan, v);
            lan.Role = "join";
            check.Step(lan, v);
            Assert.That(v.Checking, Is.True, "CANCEL, then JOIN: a new check");
            Assert.That(LanMicCheck.Status("LOOKING FOR GAMES...", v), Is.EqualTo("LOOKING FOR GAMES..."), "no hold while it listens");
            check.Step(lan, null);
            Assert.That(() => new LanMicCheck().Step(lan, null), Throws.Nothing, "no hub: nothing");
        }
    }
}
