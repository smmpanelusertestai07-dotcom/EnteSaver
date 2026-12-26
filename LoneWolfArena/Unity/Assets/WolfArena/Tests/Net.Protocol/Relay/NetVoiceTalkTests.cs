// sp-voice lane (UNITY ONLY): NetVoice.TalkLevel and TalkHeld, the level the speaking indicator (Core.Rules' TalkPulse)
// shows for a player. This phone's own: the microphone's last frame while the voice goes out or the MIC TEST runs.
// Another player's: the frame of theirs the speaker plays now, so the indicator moves with what is heard (a frame pushed
// behind others plays after them). A muted player shows nothing; asking allocates nothing (every frame asks). Godot has
// no level per talker (scripts/net_voice.gd speaking(): heard within SPEAKING_MS); what it does is unchanged
// (NetVoiceTests). And a mute, which Godot forgets at its end, is in the save: it holds after a restart until it is lifted.
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.Relay
{
    [Category("Golden")]
    public class NetVoiceTalkTests
    {
        FakeClock clock;
        static object sink;

        [SetUp]
        public void Fresh()
        {
            NetVoice.ResetForTests();
            Services.Reset();
            CarryOver.ResetForTests();
        }

        [TearDown]
        public void Forget()
        {
            NetVoice.ResetForTests();
            Services.Reset();
            CarryOver.ResetForTests();
        }

        /// A NetVoice in the tree with the fake microphone and players, its own clock at 100 s (as NetVoiceTests.Voice);
        /// `files`: the phone's, null: a new phone's.
        NetVoice Voice(out FakeVoiceIo io, out GameState g, MemoryFileStore files = null)
        {
            clock = new FakeClock { TicksUs = 100_000_000 };
            var log = new RecordingLog();
            g = new GameState(files ?? new MemoryFileStore(), clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            io = new FakeVoiceIo();
            var v = new NetVoice(g, null, clock, log, io);
            v.Ready();
            return v;
        }

        void Advance(long ms) => clock.TicksUs += ms * 1000;

        static byte[] Tone(double amp, double hz = 300.0, int phase = 0)
        {
            var s = new float[NetVoice.FRAME_SAMPLES];
            for (int i = 0; i < s.Length; i++)
                s[i] = (float)(amp * Math.Sin(Math.PI * 2.0 * hz * (i + phase) / NetVoice.RATE));
            return NetVoice.Encode(s);
        }

        /// The level a frame plays at: the RMS of what the generator gets (decode's samples).
        static double Rms(byte[] frame) => NetVoice.RmsOf(NetVoice.Decode(frame));

        [Test]
        public void MyLevelShowsOnlyWhileMyVoiceGoesOutOrTheMicTestRuns()
        {
            NetVoice v = Voice(out _, out _);
            v.Level = 0.2;
            Assert.That(v.TalkLevel(NetVoice.ME), Is.EqualTo(0.0), "the microphone off: nothing");
            v.Capturing = true;
            Assert.That(v.TalkLevel(NetVoice.ME), Is.EqualTo(0.0), "the open microphone's gate closed: nothing goes out");
            v.Sending = true;
            Assert.That(v.TalkLevel(NetVoice.ME), Is.EqualTo(0.2), "the voice goes out: the microphone's level");
            v.Sending = false;
            v.TestLoop = true;
            Assert.That(v.TalkLevel(NetVoice.ME), Is.EqualTo(0.2), "the MIC TEST: the meter's level, sent or not");
            v.Capturing = false;
            Assert.That(v.TalkLevel(NetVoice.ME), Is.EqualTo(0.0));
            Assert.That(v.TalkLevel(null), Is.EqualTo(0.0), "no id: nothing");
            Assert.That(v.TalkLevel("nobody"), Is.EqualTo(0.0), "a player never heard: nothing");
        }

        [Test]
        public void PushToTalksTalkHeldShowsWhileTheMicrophoneRuns()
        {
            NetVoice v = Voice(out _, out GameState g);
            v.Capturing = true;
            v.PttHeld = true;
            Assert.That(v.TalkHeld, Is.False, "TALK held means nothing without PUSH TO TALK");
            g.Settings["push_to_talk"] = true;
            Assert.That(v.TalkHeld, Is.True, "PUSH TO TALK, TALK held, the microphone on");
            v.TestLoop = true;
            Assert.That(v.TalkHeld, Is.False, "not in the MIC TEST (the meter shows the level there)");
            v.TestLoop = false;
            v.Capturing = false;
            Assert.That(v.TalkHeld, Is.False, "the microphone off (no permission yet, or in the background)");
            v.Capturing = true;
            v.PttHeld = false;
            Assert.That(v.TalkHeld, Is.False, "TALK let go");
        }

        [Test]
        public void AnotherPlayersLevelIsTheFrameThatPlaysNow()
        {
            NetVoice v = Voice(out FakeVoiceIo io, out _);
            string id = new string('a', 32);
            byte[] quiet = Tone(0.1), loud = Tone(0.4, 300.0, 800);
            v.QueueFrame(id, quiet);
            v.Process(1.0 / 60.0);
            Assert.That(v.TalkLevel(id), Is.EqualTo(0.0), "a frame in the jitter buffer is not heard yet");
            v.QueueFrame(id, loud);
            v.Process(1.0 / 60.0);
            Assert.That(io.Players[1].Pushes, Is.EqualTo(2), "both frames went into the generator");
            Assert.That(v.TalkLevel(id), Is.EqualTo(Rms(quiet)).Within(1e-12), "the first frame plays first");
            Assert.That(v.TalkLevel(id), Is.GreaterThan(0.06).And.LessThan(0.08), "(a sine of 0.1: RMS about 0.07)");
            Advance(NetVoice.FRAME_MS - 1);
            Assert.That(v.TalkLevel(id), Is.EqualTo(Rms(quiet)).Within(1e-12), "for its 100 ms");
            Advance(1);
            Assert.That(v.TalkLevel(id), Is.EqualTo(Rms(loud)).Within(1e-12), "then the second one");
            Advance(NetVoice.FRAME_MS);
            Assert.That(v.TalkLevel(id), Is.EqualTo(0.0), "the sound ran dry: silence");
            Assert.That(NetVoice.Speaking(id), Is.False, "(no hub: Godot's speaking mark is the hub's)");
        }

        [Test]
        public void AFrameThatCameWhileOthersPlayShowsAfterThem()
        {
            NetVoice v = Voice(out FakeVoiceIo io, out _);
            string id = new string('b', 32);
            byte[] f1 = Tone(0.1), f2 = Tone(0.2, 300.0, 800), f3 = Tone(0.4, 300.0, 1600);
            v.QueueFrame(id, f1);
            v.QueueFrame(id, f2);
            v.Process(1.0 / 60.0);
            Advance(50);
            io.Players[1].Mix(NetVoice.FRAME_SAMPLES / 2);    // the mixer took 50 ms of it
            v.QueueFrame(id, f3);
            v.Process(1.0 / 60.0);
            Assert.That(io.Players[1].Pushes, Is.EqualTo(3));
            Assert.That(v.TalkLevel(id), Is.EqualTo(Rms(f1)).Within(1e-12), "the first frame still plays");
            Advance(100);
            Assert.That(v.TalkLevel(id), Is.EqualTo(Rms(f2)).Within(1e-12), "then the second");
            Advance(100);
            Assert.That(v.TalkLevel(id), Is.EqualTo(Rms(f3)).Within(1e-12), "the third after the 150 ms buffered before it");
            Advance(100);
            Assert.That(v.TalkLevel(id), Is.EqualTo(0.0));
        }

        [Test]
        public void AMutedPlayerShowsNoLevel()
        {
            NetVoice v = Voice(out _, out _);
            string id = new string('c', 32);
            v.QueueFrame(id, Tone(0.3));
            v.QueueFrame(id, Tone(0.3, 300.0, 800));
            v.Process(1.0 / 60.0);
            Assert.That(v.TalkLevel(id), Is.GreaterThan(0.1));
            NetVoice.SetMuted(id, true);                      // (no hub: the talker stays, the mute alone says no)
            Assert.That(v.TalkLevel(id), Is.EqualTo(0.0), "muted for this session: nothing, at once");
            Assert.That(NetVoice.MutedThisSession(id), Is.True, "(what the HUD's indicators ask every frame)");
            Assert.That(NetVoice.MutedThisSession(null), Is.False);
            NetVoice.SetMuted(id, false);
            Assert.That(NetVoice.MutedThisSession(id), Is.False);
            Assert.That(v.TalkLevel(id), Is.GreaterThan(0.1), "unmuted: what plays shows again");
            NetVoice.Hub = v;
            NetVoice.SetMuted(id, true);
            Assert.That(v.TalkerOf(id), Is.Null, "with the hub the mute drops its player too");
            Assert.That(v.TalkLevel(id), Is.EqualTo(0.0));
        }

        /// The app started again on the phone whose files are `files`: its hub, and the game as its saves have it.
        NetVoice Started(MemoryFileStore files, out GameState g)
        {
            NetVoice.ResetForTests();
            NetVoice v = Voice(out _, out g, files);
            g.LoadAll();
            NetVoice.Hub = v;
            return v;
        }

        [Test]
        public void AMuteHoldsAfterARestartUntilItIsLifted()
        {
            var files = new MemoryFileStore();
            string loud = new string('c', 32), quiet = new string('d', 32);
            NetVoice v = Started(files, out GameState g);
            v.OnVoice(Tone(0.3), loud, true);
            NetVoice.SetMuted(loud, true);
            Assert.That(NetVoice.IsMuted(loud, g) && v.TalkerOf(loud) == null, Is.True, "muted");

            v = Started(files, out g);
            Assert.That(NetVoice.IsMuted(loud, g) && v.IsMuted(loud), Is.True, "muted still, once the app has started again");
            Assert.That(NetVoice.MutedThisSession(loud), Is.True, "(what the speaking indicators ask)");
            Assert.That(NetVoice.IsMuted(quiet, g) || NetVoice.MutedThisSession(quiet), Is.False);
            v.OnVoice(Tone(0.3), loud, true);
            v.OnVoice(Tone(0.3), quiet, true);
            Assert.That(v.TalkerOf(loud), Is.Null, "never played");
            Assert.That(v.TalkerOf(quiet), Is.Not.Null);
            NetVoice.SetMuted(loud, false);
            v.OnVoice(Tone(0.3), loud, true);
            Assert.That(v.TalkerOf(loud), Is.Not.Null, "UNMUTE: heard again");

            Started(files, out g);
            Assert.That(NetVoice.IsMuted(loud, g), Is.False, "and that holds too");
        }

        /// Before there is a hub (or for an id the save has no place for) a mute works all the same.
        [Test]
        public void AMuteNeedsNoHub()
        {
            Voice(out _, out GameState g);
            g.LoadAll();
            string loud = new string('c', 32);
            NetVoice.SetMuted("a test's id", true);
            Assert.That(NetVoice.IsMuted("a test's id", g), Is.True);
            NetVoice.SetMuted("a test's id", false);
            Assert.That(NetVoice.IsMuted("a test's id", g), Is.False);
            Services.Register(g);
            NetVoice.SetMuted(loud, true);
            Assert.That(g.IsMuted(loud) && NetVoice.MutedThisSession(loud), Is.True, "the app's own game keeps it");
            NetVoice.SetMuted(loud, false);
            Assert.That(g.IsMuted(loud) || NetVoice.MutedThisSession(loud), Is.False);
        }

        [Test]
        public void TheLevelRingKeepsTheNewestFramesOnly()
        {
            NetVoice v = Voice(out FakeVoiceIo io, out _);
            string id = new string('d', 32);
            for (int i = 0; i < 30; i++)
            {
                v.QueueFrame(id, Tone(0.05 + 0.01 * (i % 5), 300.0, 800 * i));
                v.Process(1.0 / 60.0);
                Advance(NetVoice.FRAME_MS);
                io.Players[1].Mix(NetVoice.FRAME_SAMPLES);
            }
            NetVoice.Talker t = v.TalkerOf(id);
            Assert.That(t.PlaysN, Is.EqualTo(NetVoice.PLAYS), "a ring: it never grows");
            Assert.That(t.PlaysAt.Length, Is.EqualTo(NetVoice.PLAYS));
        }

        // --- nothing allocated: every indicator asks every frame --------------------------------------------------------

        static long Allocated(Action body, int times)
        {
            body();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < times; i++)
                body();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        [Test, Category("NotOnThePhone")]   // (IL2CPP counts no thread's allocations)
        public void AskingTheLevelAllocatesNothing()
        {
            NetVoice v = Voice(out _, out GameState g);
            string a = new string('e', 32), b = new string('f', 32);
            v.QueueFrame(a, Tone(0.3));
            v.QueueFrame(a, Tone(0.3, 300.0, 800));
            v.QueueFrame(b, Tone(0.2));
            v.QueueFrame(b, Tone(0.2, 300.0, 800));
            v.Process(1.0 / 60.0);
            NetVoice.SetMuted("someone", true);
            v.Capturing = true;
            v.Sending = true;
            v.Level = 0.1;
            g.Settings["push_to_talk"] = true;
            v.PttHeld = true;                                 // (TALK held: TalkHeld reads the setting every frame)
            double sum = 0.0;
            Action frame = () =>
            {
                sum += v.TalkLevel(NetVoice.ME) + v.TalkLevel(a) + v.TalkLevel(b) + v.TalkLevel("someone") + v.TalkLevel("nobody");
                sum += v.TalkHeld ? 1.0 : 0.0;
                sum += NetVoice.MutedThisSession("someone") ? 1.0 : 0.0;
            };
            long probe = Allocated(() => sink = new byte[1024], 4);
            if (probe >= 4 * 1024)
            {
                Assert.That(Allocated(frame, 10000), Is.EqualTo(0), "bytes allocated by 10000 frames of five indicators");
            }
            else
            {
#if UNITY_5_3_OR_NEWER
                // Unity's Mono counts no thread's bytes: the Test Framework's GC.Alloc recorder does (it must see the 1 KB
                // array first, else its "nothing" below would prove nothing). (Named in full: see MatchViewTests.)
                TestContext.WriteLine("GC.GetAllocatedBytesForCurrentThread counted " + probe.ToString(CultureInfo.InvariantCulture)
                                      + " of 4096 bytes: Unity's GC.Alloc recorder measures instead");
                Assert.That(() => { sink = new byte[1024]; }, UnityEngine.TestTools.Constraints.Is.AllocatingGCMemory(), "Unity's GC.Alloc recorder, given a 1 KB array");
                frame();
                Assert.That(() => { for (int i = 0; i < 10000; i++) frame(); }, UnityEngine.TestTools.Constraints.ConstraintExtensions.AllocatingGCMemory(Is.Not), "10000 frames");
#else
                Assert.Fail("GC.GetAllocatedBytesForCurrentThread counted " + probe.ToString(CultureInfo.InvariantCulture) + " of 4096 bytes on this runtime");
#endif
            }
            Assert.That(sum, Is.GreaterThan(0.0), "(the frames asked something)");
        }
    }
}
