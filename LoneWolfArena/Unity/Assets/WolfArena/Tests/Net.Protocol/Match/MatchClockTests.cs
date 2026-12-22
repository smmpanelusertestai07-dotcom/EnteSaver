// unet lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Match/MatchClockTests.cs. MatchClock call by call, at
// times the test sets (design/MATCH_SERVER.txt TIMING at c59ec9c): D from WELCOME and from a reconnect's; tick_now from
// PONG (its tick, half a tick in, plus half the round trip, smoothed); the PONGs it refuses or does not believe, and
// one that waited on the line (A LINE THAT HOLDS); the room's clock moving; phone_time's 32 bits wrapping; the lead; no
// tick before the first PONG, then the run's first INPUT as the target reaches its seq, from where an INPUT's first
// tick is the first after a snapshot; the queue's band (moved up for a longer INPUT), 61.2 ticks a second at 2 %
// faster, its trim inside the band learned as the room's pace; the late jump only when the room has stepped every seq
// sent; the late hold after 8 late bits with no queue between them, never past the line at its very best nor while the
// line holds; the PONGs that then say whether the line stays slower, and when it is itself again (A LINE THAT STAYS
// SLOWER); the early rebase, on when the snapshot's clock reaches what the room holds, moved on by a newer snapshot
// of the same frame; snapshots from before a run; the way up holding as the snapshots show none of the run's ticks; a
// stall sends no catch-up; a reconnect starts again from its own round trip; PING 4 times in the first second, then
// every 2 s; the phone's frames (THE FRAME'S SWING): a slow phone's frames are no stall and its first PONG starts the
// clock, the clock samples ahead by its long frame and steers the queue up with it, never so far that a tick could come
// early, a frame longer than a frame gives skips its oldest ticks; and nothing allocated per tick. MatchClockSimTests
// plays whole matches against a simulated room.
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Net.Protocol.Tests.Match
{
    [Category("Golden")]
    public class MatchClockTests
    {
        const double Eps = 1e-9;
        static byte[] sink;

        static string S(long v) => v.ToString(CultureInfo.InvariantCulture);

        static MatchWelcome Welcome(uint tick, uint nextSeq, byte batch = 2, byte snapEvery = 2,
            byte tickHz = MatchProtocol.TickHz) => new MatchWelcome {
                Proto = MatchProtocol.Proto, Numbers = MatchProtocol.Numbers, Mode = (byte)MatchMode.Solo,
                Map = MatchProtocol.MapCargoCage, TickHz = tickHz, SnapEvery = snapEvery, InputBatch = batch,
                MaxPlayers = 2, Tick = tick, NextSeq = nextSeq, Rounds = 5, Hp = 200, Speed = 100, Jump = 100,
                Gun = MatchProtocol.None,
            };

        /// The phone's frames after `from` up to `to` (every frameMs, and `to` itself): Advance in each, as the
        /// session does. The ticks they were given.
        static long Frames(MatchClock c, double from, double to, double frameMs = 16)
        {
            long n = 0;
            for (double t = from + frameMs; t < to; t += frameMs) n += c.Advance(t);
            return n + c.Advance(to);
        }

        /// Frames every 16 ms from `from` (the first at `from`) until one gives ticks: the first seq it gives, at `at`.
        static long FirstTicks(MatchClock c, double from, out double at)
        {
            for (at = from; at < from + 1000; at += 16)
                if (c.Advance(at) > 0) return c.FirstSeq;
            return -1;
        }

        /// A PING that must be due at `at`: its phone_time.
        static uint Ping(MatchClock c, double at)
        {
            Assert.That(c.TryPing(at, out uint t), Is.True, "a PING due at " + at.ToString(CultureInfo.InvariantCulture));
            return t;
        }

        /// Frames from `from` until a PING is due (it is sent then): its time.
        static double NextPing(MatchClock c, double from, out uint phoneTime)
        {
            for (double t = from + 16; t < from + 10000; t += 16)
            {
                c.Advance(t);
                if (c.TryPing(t, out phoneTime)) return t;
            }
            throw new InvalidOperationException("no PING within 10 s");
        }

        /// A clock welcomed at 1000 ms (WELCOME tick 99, next_seq 0: D = 100) whose first PING, sent at 1000, has its
        /// PONG at 1000 + rtt with the room at `tick`; frames every 16 ms in between.
        static MatchClock Started(double rtt = 80, uint tick = 104, byte batch = 2)
        {
            var c = new MatchClock();
            Assert.That(c.OnWelcome(Welcome(99, 0, batch), 1000), Is.True);
            uint t = Ping(c, 1000);
            Assert.That(t, Is.EqualTo(1000u));
            Assert.That(Frames(c, 1000, 1000 + rtt), Is.EqualTo(0), "no tick is due before the first PONG");
            Assert.That(c.Syncing, Is.True);
            Assert.That(c.OnPong(t, tick, 1000 + rtt), Is.True);
            return c;
        }

        // --- D -----------------------------------------------------------------------------------------------------

        [Test]
        public void DComesFromTheWelcomeAndAReconnectsWelcomeKeepsIt()
        {
            var c = new MatchClock();
            Assert.That(c.Welcomed, Is.False);
            Assert.That(double.IsNaN(c.TickNow(0)), Is.True, "no WELCOME: no room clock");
            Assert.That(c.Advance(0), Is.EqualTo(0));
            Assert.That(c.TryPing(0, out _), Is.False, "no PING before a WELCOME");

            Assert.That(c.OnWelcome(Welcome(99, 0), 1000), Is.True);
            Assert.That(c.D, Is.EqualTo(100), "D = WELCOME.tick + 1 - WELCOME.next_seq");
            Assert.That(c.Welcomed && c.Syncing && !c.Running, Is.True);
            Assert.That(c.TickNow(1000), Is.EqualTo(99.5).Within(Eps), "before a round trip: WELCOME's tick, half a tick in");
            Assert.That(c.TickHz, Is.EqualTo(60));
            Assert.That(c.SnapEvery, Is.EqualTo(2));
            Assert.That(c.InputBatch, Is.EqualTo(2));
            Assert.That(c.NextSeq, Is.EqualTo(0));

            // the socket drops; a reconnect's WELCOME 8.5 s later: the room stepped on, and the player's seqs with it
            c.OnClosed(1010);
            Assert.That(c.TryPing(1020, out _), Is.False, "no PING on a closed socket");
            Assert.That(c.Advance(1020), Is.EqualTo(0));
            Assert.That(c.OnWelcome(Welcome(580, 481), 9500), Is.True);
            Assert.That(c.D, Is.EqualTo(100));
            Assert.That(c.DChanges, Is.EqualTo(0));
            Assert.That(c.Welcomes, Is.EqualTo(2));
            Assert.That(c.NextSeq, Is.EqualTo(481), "this socket's ticks start at its WELCOME's next_seq");
            Assert.That(c.TickNow(9500), Is.EqualTo(580.5).Within(Eps), "still no round trip: the later WELCOME's guess");

            // a room that says another D (the design says it never does): the room's word decides, and it is counted
            Assert.That(c.OnWelcome(Welcome(580, 470), 9600), Is.True);
            Assert.That(c.D, Is.EqualTo(111));
            Assert.That(c.DChanges, Is.EqualTo(1));
        }

        [Test]
        public void AWelcomeTheClockCannotRunIsRefused()
        {
            var c = new MatchClock();
            Assert.That(c.OnWelcome(Welcome(99, 0, batch: 0), 1000), Is.False, "no ticks an INPUT");
            Assert.That(c.OnWelcome(Welcome(99, 0, batch: 9), 1000), Is.False, "more than 8 ticks an INPUT");
            Assert.That(c.OnWelcome(Welcome(99, 0, snapEvery: 0), 1000), Is.False, "snap_every 0");
            Assert.That(c.OnWelcome(Welcome(99, 0, tickHz: 0), 1000), Is.False, "tick_hz 0");
            Assert.That(c.Welcomed, Is.False);
            Assert.That(c.TryPing(1000, out _), Is.False);
            Assert.That(c.OnWelcome(Welcome(99, 0, batch: 8), 1000), Is.True, "8 ticks an INPUT is the most");
            Assert.That(c.InputBatch, Is.EqualTo(8));
        }

        [Test]
        public void ASnapshotWhoseAckIsNotItsTickLessDIsCounted()
        {
            MatchClock c = Started(80, 104);
            c.OnSnapshot(130, 30, 2, 1090);
            Assert.That(c.DMismatches, Is.EqualTo(0));
            Assert.That(c.QueueAverage, Is.EqualTo(2).Within(Eps), "the run's first reading is taken as it is");
            c.OnSnapshot(131, 20, 2, 1100);
            Assert.That(c.DMismatches, Is.EqualTo(1));
            // no seq stepped yet (ack_seq 0xFFFFFFFF): nothing in it to read
            c.OnSnapshot(132, MatchProtocol.NoSeq, QueueFlags.Late, 1110);
            Assert.That(c.LateJumps, Is.EqualTo(0));
            Assert.That(c.DMismatches, Is.EqualTo(1));
            // the decoded snapshot gives the same three fields
            c.OnSnapshot(new MatchSnapshot { Tick = 140, AckSeq = 40, Queue = 3 }, 1120);
            Assert.That(c.QueueAverage, Is.EqualTo(2 + 1.0 / 8).Within(Eps), "then 1/8 of the way");
        }

        // --- tick_now ------------------------------------------------------------------------------------------------

        [Test]
        public void TickNowIsThePongsTickHalfATickInPlusHalfTheRoundTrip()
        {
            MatchClock c = Started(80, 104);
            // 104 + 0.5 + 80 ms / 2 at 60 ticks a second (2.4) at 1080 ms; then on with the phone's clock
            Assert.That(c.TickNow(1080), Is.EqualTo(106.9).Within(Eps));
            Assert.That(c.TickNow(1180), Is.EqualTo(112.9).Within(Eps));
            Assert.That(c.TickKnown, Is.True);
            Assert.That(c.RttMs, Is.EqualTo(80).Within(Eps));
            Assert.That(c.LeadTicks, Is.EqualTo(4.4).Within(Eps), "lead = half the round trip + 2 ticks");
            Assert.That(c.TargetSeq(1080), Is.EqualTo(11.3).Within(Eps), "tick_now + lead - D");
            Assert.That(c.Pongs, Is.EqualTo(1));
            Assert.That(c.ClockResets, Is.EqualTo(0), "the first PONG replaces WELCOME's guess: no reset");
        }

        [Test]
        public void TheRoundTripAndTheRoomsClockAreSmoothed()
        {
            MatchClock c = Started(80, 104);
            Frames(c, 1080, 1250);
            uint p = Ping(c, 1250);
            Frames(c, 1250, 1350);
            // this PONG says 120 + 0.5 + 100 ms / 2 (3) = 123.5 at 1350; the first said 123.1 by then: the first
            // samples are averaged
            Assert.That(c.OnPong(p, 120, 1350), Is.True);
            Assert.That(c.RttMs, Is.EqualTo(90).Within(Eps));
            Assert.That(c.TickNow(1350), Is.EqualTo(123.3).Within(Eps));

            // more PONGs from the same room, 90 ms there and back, until 8 have been averaged ...
            double now = 1350;
            for (int i = 0; i < 6; i++)
            {
                now = NextPing(c, now, out uint q);
                Frames(c, now, now + 90);
                Assert.That(c.OnPong(q, (uint)Math.Floor(c.TickNow(now + 45)), now + 90), Is.True);
                now += 90;
            }
            Assert.That(c.Pongs, Is.EqualTo(8));
            // ... then each moves the estimate 1/8 of the way to what it says
            now = NextPing(c, now, out uint r);
            Frames(c, now, now + 90);
            double before = c.TickNow(now + 90);
            uint tick = (uint)Math.Floor(c.TickNow(now + 45)) + 1;
            double says = tick + MatchClock.HalfTick + 90 * 0.06 / 2;
            Assert.That(c.OnPong(r, tick, now + 90), Is.True);
            Assert.That(c.TickNow(now + 90) - before, Is.EqualTo((says - before) / 8).Within(1e-9));
            Assert.That(c.ClockResets, Is.EqualTo(0));
        }

        [Test]
        public void ASlowAnswerMovesTheRoundTripButNotTheClock()
        {
            MatchClock c = Started(80, 104);
            double now = NextPing(c, 1080, out uint p);
            Frames(c, now, now + 300);
            double before = c.TickNow(now + 300);
            // 300 ms, more than twice the 80 the line takes: a queue on one way, nobody knows which (but no later than
            // the line takes, which a PONG that waited on it is: A LINE THAT HOLDS)
            Assert.That(c.HeldAfterMs, Is.GreaterThan(300));
            Assert.That(c.OnPong(p, (uint)Math.Floor(c.TickNow(now + 150)), now + 300), Is.True);
            Assert.That(c.RttMs, Is.EqualTo(190).Within(Eps), "the second sample of the round trip");
            Assert.That(c.TickNow(now + 300), Is.EqualTo(before).Within(Eps));
            Assert.That(c.Pongs, Is.EqualTo(2));
            Assert.That(c.PongsHeld, Is.EqualTo(0));
        }

        [Test]
        public void APongLaterThanTheLineTakesMovesNeitherTheRoundTripNorTheClock()
        {
            // A LINE THAT HOLDS: 400 ms where the line takes 80 is past HeldAfterMs (its lowest round trip + 250 ms +
            // the phone's long frame): the PONG waited on the line, and measures the wait, not the line
            MatchClock c = Started(80, 104);
            double now = NextPing(c, 1080, out uint p);
            Frames(c, now, now + 400);
            double before = c.TickNow(now + 400);
            Assert.That(c.HeldAfterMs, Is.LessThan(400));
            Assert.That(c.OnPong(p, (uint)Math.Floor(c.TickNow(now + 200)), now + 400), Is.True);
            Assert.That(c.PongsHeld, Is.EqualTo(1));
            Assert.That(c.Pongs, Is.EqualTo(1), "no measure of the line");
            Assert.That(c.RttMs, Is.EqualTo(80).Within(Eps), "the round trip as it was");
            Assert.That(c.TickNow(now + 400), Is.EqualTo(before).Within(Eps));
        }

        [Test]
        public void OneFarOffPongIsDoubtedAndAMovedRoomClockIsTakenWhenTheNextAgrees()
        {
            MatchClock c = Started(80, 104);
            double now = 1080;
            // a PONG 20 ticks off, far past what its round trip allows: one is doubted ...
            now = NextPing(c, now, out uint p1);
            Frames(c, now, now + 80);
            double before = c.TickNow(now + 80);
            Assert.That(c.OnPong(p1, (uint)Math.Floor(c.TickNow(now + 40)) - 20, now + 80), Is.True);
            Assert.That(c.TickNow(now + 80), Is.EqualTo(before).Within(Eps), "one far-off PONG moves nothing");
            now += 80;
            // ... and forgotten when the next agrees with the clock
            now = NextPing(c, now, out uint p2);
            Frames(c, now, now + 80);
            Assert.That(c.OnPong(p2, (uint)Math.Floor(c.TickNow(now + 40)), now + 80), Is.True);
            now += 80;
            now = NextPing(c, now, out uint p3);
            Frames(c, now, now + 80);
            before = c.TickNow(now + 80);
            Assert.That(c.OnPong(p3, (uint)Math.Floor(c.TickNow(now + 40)) - 20, now + 80), Is.True);
            Assert.That(c.TickNow(now + 80), Is.EqualTo(before).Within(Eps));
            Assert.That(c.ClockResets, Is.EqualTo(0));
            now += 80;
            // two in a row 20 ticks behind (the room's loop skipped a stall of 20 ticks): the room's clock moved
            now = NextPing(c, now, out uint p4);
            Frames(c, now, now + 80);
            uint tick = (uint)Math.Floor(c.TickNow(now + 40)) - 20;
            Assert.That(c.OnPong(p4, tick, now + 80), Is.True);
            Assert.That(c.ClockResets, Is.EqualTo(1));
            Assert.That(c.TickNow(now + 80), Is.EqualTo(tick + 0.5 + 2.4).Within(1e-6), "taken as the second one says");
        }

        [Test]
        public void APongThatAnswersNoPingOfThisSocketIsRefused()
        {
            var c = new MatchClock();
            Assert.That(c.OnPong(1000, 5, 1000), Is.False, "before any WELCOME");
            c = Started(80, 104);
            Assert.That(c.OnPong(1000, 104, 1090), Is.False, "the same PONG again");
            Assert.That(c.OnPong(777, 104, 1090), Is.False, "a phone_time no PING had");
            Assert.That(c.PongsRefused, Is.EqualTo(2));
            Assert.That(c.Pongs, Is.EqualTo(1));
            // a PONG after more than 30 s
            double now = NextPing(c, 1090, out uint late);
            Frames(c, now, now + 30016);
            Assert.That(c.OnPong(late, 2000, now + 30016), Is.False, "30 s after its PING");
            now += 30016;
            // a PING of the socket before, answered after a reconnect
            now = NextPing(c, now, out uint old);
            c.OnClosed(now + 10);
            Assert.That(c.OnWelcome(Welcome(2000, 1901), now + 20), Is.True);
            Assert.That(c.OnPong(old, 2000, now + 30), Is.False, "a PING of the socket before");
            Assert.That(c.PongsRefused, Is.EqualTo(4));
            Assert.That(c.Pongs, Is.EqualTo(1));
        }

        [Test]
        public void APongWithTheAppsStallInItIsNoMeasureOfTheLine()
        {
            var c = new MatchClock();
            c.OnWelcome(Welcome(99, 0), 1000);
            uint p = Ping(c, 1000);
            // the app stood still for half a second: the PONG came at 1080, read at 1500
            Assert.That(c.OnPong(p, 104, 1500), Is.True);
            Assert.That(c.Stalls, Is.EqualTo(1));
            Assert.That(c.PongsStale, Is.EqualTo(1));
            Assert.That(c.Pongs, Is.EqualTo(0));
            Assert.That(c.Running, Is.False, "the start waits for a PONG that measures the line");
            // the PING the frame that found the stall sends does
            uint q = Ping(c, 1500);
            Frames(c, 1500, 1580);
            Assert.That(c.OnPong(q, 129, 1580), Is.True);
            Assert.That(c.Pongs, Is.EqualTo(1));
            Assert.That(c.Running, Is.True);
            Assert.That(c.RttMs, Is.EqualTo(80).Within(Eps));
        }

        [Test]
        public void PhoneTimeKeeps32BitsAndTheRoundTripDoesNotMind()
        {
            Assert.That(MatchClock.PhoneTime(1234.9), Is.EqualTo(1234u));
            Assert.That(MatchClock.PhoneTime(4294967295.9), Is.EqualTo(4294967295u));
            Assert.That(MatchClock.PhoneTime(4294967296.0 + 5.7), Is.EqualTo(5u));
            // 49.7 days after the phone's clock started: its PINGs' times wrap in the quick start
            const double t0 = 4294967296.0 - 300;
            var c = new MatchClock();
            c.OnWelcome(Welcome(99, 0), t0);
            var said = new List<uint>();
            double at = t0;
            foreach (double next in new[] { 250.0, 500, 750, 2750 })
            {
                uint p = Ping(c, at);
                said.Add(p);
                Frames(c, at, at + 80);
                uint tick = c.Pongs == 0 ? 104 : (uint)Math.Floor(c.TickNow(at + 40));
                Assert.That(c.OnPong(p, tick, at + 80), Is.True);
                Frames(c, at + 80, t0 + next);
                at = t0 + next;
            }
            Assert.That(said, Is.EqualTo(new uint[] { 4294966996, 4294967246, 200, 450 }));
            Assert.That(c.Pongs, Is.EqualTo(4));
            Assert.That(c.PongsRefused, Is.EqualTo(0));
            Assert.That(c.RttMs, Is.EqualTo(80).Within(1e-6));
            Assert.That(c.Running, Is.True);
        }

        // --- the input clock -------------------------------------------------------------------------------------------

        [Test]
        public void NoTickBeforeTheFirstPongThenTheFirstInputLeavesAsTheTargetReachesItsSeq()
        {
            MatchClock c = Started(80, 104);                   // the target at 1080: 11.3
            Assert.That(c.Running, Is.True);
            Assert.That(c.Syncing, Is.False);
            Assert.That(c.Runs, Is.EqualTo(1));
            // 12, and on to 13: an INPUT starts where its first tick (113) is the first the room steps after a snapshot
            // (WHERE AN INPUT STARTS); it still leaves as the target reaches its seq
            Assert.That(c.NextSeq, Is.EqualTo(13));
            Assert.That(c.RunStart, Is.EqualTo(13));
            Assert.That(c.NewestSent, Is.EqualTo(12));
            Assert.That(c.SkippedTicks, Is.EqualTo(13), "0 .. 12: stepped before an INPUT can reach the room");
            // the clock samples input_batch - 1 ticks ahead of the target: 13 as the target reaches 12 (and 14, with
            // which the INPUT 13 .. 14 leaves, as it reaches 13)
            Assert.That(c.Advance(1080), Is.EqualTo(0));
            Assert.That(c.Advance(1091), Is.EqualTo(0));
            Assert.That(c.Advance(1092), Is.EqualTo(1), "11.3 + 12 ms x 0.06 reaches 12");
            Assert.That(c.FirstSeq, Is.EqualTo(13u));
            Assert.That(c.NewRun, Is.True);
            Assert.That(Frames(c, 1092, 2092), Is.EqualTo(60), "then 60 a second");
            Assert.That(c.NewRun, Is.False);
            Assert.That(c.TicksGiven, Is.EqualTo(61));

            // 4 ticks an INPUT: 13 and 14 now, 15 as the target reaches 12, 16 as it reaches 13, and that INPUT
            // (13 .. 16) leaves
            MatchClock b = Started(80, 104, batch: 4);
            Assert.That(b.Advance(1080), Is.EqualTo(2));
            Assert.That(b.FirstSeq, Is.EqualTo(13u));
            Assert.That(b.Advance(1092), Is.EqualTo(1));
            Assert.That(b.FirstSeq, Is.EqualTo(15u));
            Assert.That(b.Advance(1109), Is.EqualTo(1));
            Assert.That(b.FirstSeq, Is.EqualTo(16u));

            // a target on a whole seq where an INPUT starts: the whole first INPUT at once
            MatchClock w = Started(25, 105);                   // 105 + 0.5 + 0.75 + 0.75 + 2 - 100 = 9
            Assert.That(w.TargetSeq(1025), Is.EqualTo(9).Within(1e-9));
            Assert.That(w.Advance(1025), Is.EqualTo(2));
            Assert.That(w.FirstSeq, Is.EqualTo(9u));
        }

        [Test]
        public void ARunStartsWhereItsInputsFirstTickIsTheFirstAfterASnapshot()
        {
            // D = 100, a snapshot after every even tick: an INPUT of 2 ticks from an odd seq has its first tick the
            // first the room steps after a snapshot, and byte 9 counts whole INPUTs (WHERE AN INPUT STARTS)
            foreach ((uint tick, long first) in new[] { (104u, 13L), (105u, 13L), (106u, 15L) })
                Assert.That(Started(80, tick).RunStart, Is.EqualTo(first), "the target at " + S(tick - 93) + ".3");
            // a snapshot every 3 ticks and INPUTs of 2: no seq starts every INPUT that way, the run starts at the target
            var c = new MatchClock();
            Assert.That(c.OnWelcome(Welcome(99, 0, 2, 3), 1000), Is.True);
            uint t = Ping(c, 1000);
            Frames(c, 1000, 1080);
            Assert.That(c.OnPong(t, 104, 1080), Is.True);
            Assert.That(c.RunStart, Is.EqualTo(12));
            // the same for a stall's run and a long frame's skip: 13 .. 67, then a second's stall to the target 126.5
            MatchClock s = Started(80, 104);
            Frames(s, 1080, 2000);
            Assert.That(s.Advance(3000), Is.EqualTo(1));
            Assert.That(s.FirstSeq, Is.EqualTo(127u));
            MatchClock r = Started(80, 105);                   // the target 12.3: the run from 13
            Frames(r, 1080, 2000);                             // 13 .. 68
            Assert.That(r.Advance(3000), Is.EqualTo(0), "the target 127.5: 128, on to 129, due as the target reaches 128");
            Assert.That(r.Stalls, Is.EqualTo(1));
            Assert.That(r.Advance(3009), Is.EqualTo(1));
            Assert.That(r.FirstSeq, Is.EqualTo(129u));
            Assert.That(r.NewRun, Is.True);
        }

        [Test]
        public void TheQueuesBandSteersTheClock()
        {
            Assert.That(MatchClock.RateFor(0), Is.EqualTo(1.02).Within(Eps));
            Assert.That(MatchClock.RateFor(1), Is.EqualTo(1.02).Within(Eps), "all of the 2 % at 1 ...");
            Assert.That(MatchClock.RateFor(1.5), Is.EqualTo(1.01).Within(Eps));
            Assert.That(MatchClock.RateFor(2), Is.EqualTo(1.0).Within(Eps), "60 Hz at 2");
            Assert.That(MatchClock.RateFor(2.5), Is.EqualTo(0.99).Within(Eps));
            Assert.That(MatchClock.RateFor(3), Is.EqualTo(0.98).Within(Eps), "... and at 3");
            Assert.That(MatchClock.RateFor(31), Is.EqualTo(0.98).Within(Eps), "never more than 2 %");
        }

        [Test]
        public void ALongerInputMovesTheBandUpByItsSwing()
        {
            // 4 ticks an INPUT: the queue rises by 4 at once and drops by one a tick, a tick more on average than
            // with 2, so the band is 2 .. 4 around 3
            Assert.That(Started(80, 104).QueueTarget, Is.EqualTo(2).Within(Eps), "2 ticks an INPUT: the design's 2");
            Assert.That(Started(80, 104, batch: 8).QueueTarget, Is.EqualTo(5).Within(Eps));
            foreach ((byte queue, double rate) in new[] { ((byte)3, 1.0), ((byte)2, 1.02), ((byte)4, 0.98), ((byte)0, 1.02) })
            {
                MatchClock c = Started(80, 104, batch: 4);
                Assert.That(c.QueueTarget, Is.EqualTo(3).Within(Eps));
                c.OnSnapshot(130, 30, queue, 1090);
                Assert.That(c.Rate, Is.EqualTo(rate).Within(Eps), "4 ticks an INPUT, queue " + S(queue));
            }
        }

        [Test]
        public void AnEmptyQueueRunsTheClock2PercentFasterAndALongOne2PercentSlower()
        {
            foreach ((int queue, double perSecond) in new[] { (0, 61.2), (2, 60.0), (5, 58.8) })
            {
                MatchClock c = Started(80, 104);
                const double tickMs = 1000.0 / 60;
                long given = 0;
                for (int k = 1; k <= 660; k++)
                {
                    double t = 1080 + k * tickMs;
                    // a snapshot every 2 ticks, the room 8 seqs past the run's start
                    if (k % 2 == 0) c.OnSnapshot((uint)(120 + k), (uint)(20 + k), (byte)queue, t);
                    int n = c.Advance(t);
                    if (k > 60) given += n;
                }
                Assert.That(c.Rate, Is.EqualTo(perSecond / 60).Within(Eps), "queue " + S(queue));
                Assert.That(given, Is.EqualTo(perSecond * 10).Within(1.0), "ticks in 10 s at queue " + S(queue));
            }
        }

        // The room's ack goes on whether a tick came or not, so only a snapshot that holds later ticks of the run and saw
        // none come late says that the ticks up to its ack came in time (one line, in order).
        [Test]
        public void ATickIsSurelyTakenOnlyWhenLaterOnesWaitInTheRoomAndNoneCameLate()
        {
            MatchClock c = Started();
            Assert.That(c.TookSeq, Is.EqualTo(-1), "nothing given yet");
            long first = FirstTicks(c, 1096, out double at);
            c.NoteSent((uint)(c.NextSeq - 1));
            void Snap(long ack, byte queue) => c.OnSnapshot((uint)(ack + c.D), (uint)ack, queue, at);
            Snap(first - 1, 2);
            Assert.That(c.TookSeq, Is.EqualTo(-1), "made before the run");
            Snap(first + 1, 0);
            Assert.That(c.TookSeq, Is.EqualTo(-1), "none waits: the tick may still be on the line");
            Frames(c, at, at + 160);
            at += 160;
            c.NoteSent((uint)(c.NextSeq - 1));
            Snap(first + 3, (byte)(2 | QueueFlags.Late));
            Assert.That(c.TookSeq, Is.EqualTo(-1), "one came late: it may be this one");
            Snap(first + 5, 1);
            Assert.That(c.TookSeq, Is.EqualTo(first + 5));
            Snap(first + 7, 0);
            Assert.That(c.TookSeq, Is.EqualTo(first + 5), "what was taken stays taken");

            // a stall: the seqs it goes past were never sent, so the room stepped them with the last input
            long before = c.NextSeq;
            Assert.That(FirstTicks(c, at + 1000, out at), Is.GreaterThan(before + 20));
            c.NoteSent((uint)(c.NextSeq - 1));
            Snap(c.FirstSeq - 2, 2);
            Assert.That(c.TookSeq, Is.EqualTo(first + 5), "a seq in the gap");
            Snap(c.FirstSeq, 1);
            Assert.That(c.TookSeq, Is.EqualTo(c.FirstSeq));

            c.Reset();
            Assert.That(c.TookSeq, Is.EqualTo(-1), "a new match");
        }

        // A room that restarted goes on from its save, up to 5 s before: it steps seqs again that the room before had stepped.
        // What was taken then says nothing of the ticks the new socket sends for them.
        [Test]
        public void WhatTheRoomTookOnTheSocketBeforeIsNotTakenOnTheNextOne()
        {
            MatchClock c = Started();
            long first = FirstTicks(c, 1096, out double at);
            Frames(c, at, at + 3000);
            at += 3000;
            c.NoteSent((uint)(c.NextSeq - 1));
            void Snap(long ack, byte queue) => c.OnSnapshot((uint)(ack + c.D), (uint)ack, queue, at);
            Snap(first + 170, 2);
            Assert.That(c.TookSeq, Is.EqualTo(first + 170));

            long save = first + 20, d = c.D;
            c.OnClosed(at);
            Assert.That(c.OnWelcome(Welcome((uint)(save + d - 1), (uint)save), at), Is.True, "the room restarted: 150 ticks back");
            Assert.That(c.D, Is.EqualTo(d));
            Assert.That(c.NextSeq, Is.EqualTo(save));
            Assert.That(c.TookSeq, Is.EqualTo(-1), "it has none of this socket's ticks yet");
            uint ping = Ping(c, at);
            Frames(c, at, at + 80);
            at += 80;
            Assert.That(c.OnPong(ping, (uint)(save + d + 2), at), Is.True);
            long again = FirstTicks(c, at, out at);
            Assert.That(again, Is.InRange(save, save + 20), "the seqs the room steps again");
            Frames(c, at, at + 100);
            at += 100;
            c.NoteSent((uint)(c.NextSeq - 1));
            Snap(again + 1, 2);
            Assert.That(c.TookSeq, Is.EqualTo(again + 1), "and what it surely has is this socket's");
        }

        [Test]
        public void TheLateJumpComesOnlyWhenTheRoomSteppedEverySeqSent()
        {
            MatchClock c = Started(80, 104);                   // the round trip: 80 ms, 4.8 ticks
            Frames(c, 1080, 1580);                             // 13 .. 42 given
            Assert.That(c.NextSeq, Is.EqualTo(43));
            c.NoteSent(41);
            c.NoteSent(39);
            Assert.That(c.NewestSent, Is.EqualTo(41));
            long skipped = c.SkippedTicks;
            // late ticks, but the room has not yet stepped all the phone sent: the band speeds the clock, no jump
            c.OnSnapshot(130, 30, QueueFlags.Late, 1590);
            Assert.That(c.LateJumps, Is.EqualTo(0));
            Assert.That(c.Rate, Is.EqualTo(1.02).Within(Eps));
            Assert.That(c.NextSeq, Is.EqualTo(43));
            // the room stepped seq 45, past the newest sent: behind. On from 45 + 1 + 4.8 + 2
            c.OnSnapshot(145, 45, QueueFlags.Late, 1600);
            Assert.That(c.LateJumps, Is.EqualTo(1));
            Assert.That(c.NextSeq, Is.EqualTo(53));
            Assert.That(c.RunStart, Is.EqualTo(53));
            Assert.That(c.SkippedTicks - skipped, Is.EqualTo(10), "43 .. 52 are never sent");
            Assert.That(c.Rate, Is.EqualTo(1).Within(Eps), "at the room's pace again");
            Assert.That(c.Advance(1600), Is.EqualTo(1));
            Assert.That(c.NewRun, Is.True);
            Assert.That(c.FirstSeq, Is.EqualTo(53u));
            // a snapshot from before the room has the new run's first INPUT: about the run before, ignored
            c.OnSnapshot(147, 47, QueueFlags.Late, 1610);
            Assert.That(c.StaleSnapshots, Is.EqualTo(1));
            Assert.That(c.LateJumps, Is.EqualTo(1));
        }

        [Test]
        public void TheLateHoldJumpsWhenTheRunsTicksComeLateWithNoQueue()
        {
            MatchClock c = Started(80, 104);                   // the round trip: 80 ms, 4.8 ticks; D = 100
            Frames(c, 1080, 1580);                             // 13 .. 42 given: the clock at 42.3
            c.NoteSent(41);
            long skipped = c.SkippedTicks;
            // late bits with no queue while the room has not stepped all the phone sent: no late jump. Seven: the band
            for (int i = 0; i < 7; i++)
                c.OnSnapshot((uint)(126 + 2 * i), (uint)(26 + 2 * i), QueueFlags.Late, 1590 + 10 * i);
            Assert.That(c.LateHoldJumps, Is.EqualTo(0));
            Assert.That(c.LateJumps, Is.EqualTo(0));
            Assert.That(c.Rate, Is.EqualTo(1.02).Within(Eps));
            Assert.That(c.NextSeq, Is.EqualTo(43));
            // the eighth: behind. On from where the clock is now (42.3 + 80 ms x 0.06 x 1.02 = 47.196) by 3 (past where
            // a late jump's run would start, 40 + 1 + 4.8 + 2 = 47.8 for its first tick), under the line at its very
            // best (the room as the snapshot shows it, 40, + 1 + 4.8 + 9 = 54.8): the run's first tick at 49.196, seq
            // 51 (the first after a snapshot from 50)
            c.OnSnapshot(140, 40, QueueFlags.Late, 1660);
            Assert.That(c.LateHoldJumps, Is.EqualTo(1));
            Assert.That(c.LateJumps, Is.EqualTo(0));
            Assert.That(c.LowestLineMost(1660), Is.EqualTo(54.8).Within(Eps));
            Assert.That(c.NextSeq, Is.EqualTo(51));
            Assert.That(c.RunStart, Is.EqualTo(51));
            Assert.That(c.SkippedTicks - skipped, Is.EqualTo(8), "43 .. 50 are never sent");
            Assert.That(c.Rate, Is.EqualTo(1).Within(Eps), "at the room's pace again");
            Assert.That(FirstTicks(c, 1660, out double at), Is.EqualTo(51), "the new run's first tick");
            Assert.That(c.NewRun, Is.True);
            Frames(c, at, 2300);
            uint sent = (uint)(c.NextSeq - 1);
            Assert.That(sent, Is.GreaterThan(86u));
            c.NoteSent(sent);

            // a snapshot from before the room has the new run's first INPUT: about the run before, ignored
            c.OnSnapshot(150, 50, QueueFlags.Late, 2305);
            Assert.That(c.StaleSnapshots, Is.EqualTo(1));
            // a queue between the late bits starts the count again; a snapshot with no queue and no late bit does not
            for (int i = 0; i < 7; i++)
                c.OnSnapshot((uint)(152 + 2 * i), (uint)(52 + 2 * i), QueueFlags.Late, 2310 + 5 * i);
            c.OnSnapshot(166, 66, 1, 2345);
            for (int i = 0; i < 5; i++)
                c.OnSnapshot((uint)(168 + 2 * i), (uint)(68 + 2 * i), QueueFlags.Late, 2350 + 5 * i);
            c.OnSnapshot(178, 78, 0, 2375);
            c.OnSnapshot(180, 80, QueueFlags.Late, 2380);
            c.OnSnapshot(182, 82, QueueFlags.Late, 2385);
            Assert.That(c.LateHoldJumps, Is.EqualTo(1), "seven late bits since the queue");
            Assert.That(c.NextSeq, Is.EqualTo(sent + 1));
            c.OnSnapshot(184, 84, QueueFlags.Late, 2390);
            Assert.That(c.LateHoldJumps, Is.EqualTo(2), "the eighth");
            Assert.That(c.NextSeq, Is.GreaterThan(sent + 1));
            Assert.That(c.LateJumps, Is.EqualTo(0));
        }

        [Test]
        public void TheLateHoldNeverGoesPastTheLineAtItsVeryBestNorWhileTheLineHolds()
        {
            MatchClock c = Started(80, 104);
            Frames(c, 1080, 1580);                             // 13 .. 42 given: the clock at 42.3
            c.NoteSent(41);
            // eight late bits with no queue, but the room as they show it is at 32: the line at its very best (32 + 1 +
            // 4.8 + 9 = 46.8) is short of where the clock is now (42.3 + 80 ms x 0.06 x 1.02 = 47.196): no jump, the
            // band goes on
            for (int i = 0; i < 8; i++)
                c.OnSnapshot((uint)(118 + 2 * i), (uint)(18 + 2 * i), QueueFlags.Late, 1590 + 10 * i);
            Assert.That(c.LowestLineMost(1660), Is.EqualTo(46.8).Within(Eps));
            Assert.That(c.LateHoldJumps, Is.EqualTo(0));
            Assert.That(c.NextSeq, Is.EqualTo(43));
            Assert.That(c.Rate, Is.EqualTo(1.02).Within(Eps));

            // a PING that waits longer than the line takes (80 + 250 + a frame of 16 ms): the line holds, and its late
            // bits are the hold's: no jump
            c = Started(80, 104);
            Frames(c, 1080, 1580);
            uint ping = Ping(c, 1580);
            Assert.That(ping, Is.EqualTo(1580u));
            Frames(c, 1580, 1950);                             // 43 .. 64 given
            c.NoteSent(64);
            for (int i = 0; i < 12; i++)
                c.OnSnapshot((uint)(140 + 2 * i), (uint)(40 + 2 * i), QueueFlags.Late, 1955 + 5 * i);
            Assert.That(c.Holding, Is.True);
            Assert.That(c.LateHoldJumps, Is.EqualTo(0));
            Assert.That(c.NextSeq, Is.EqualTo(65));
        }

        // A run whose ticks have come late in `n` snapshots (every 30 ms from `at`, the room 7 ticks behind the newest seq
        // sent), each with its frame; the time after the last.
        static double Late(MatchClock c, double at, int n)
        {
            for (int i = 0; i < n; i++, at += 30)
            {
                c.Advance(at);
                c.NoteSent((uint)(c.NextSeq - 1));
                long ack = Math.Max(c.RunStart, c.NextSeq - 8);
                c.OnSnapshot((uint)(ack + c.D), (uint)ack, QueueFlags.Late, at);
            }
            return at;
        }

        [Test]
        public void WhileTheTicksComeLateThePongsSayWhetherTheLineStaysSlower()
        {
            MatchClock c = Started(80, 104);                   // the round trip: 80 ms; D = 100
            double at = 1080;
            for (int i = 0; i < 4; i++)                         // the PINGs of the first seconds, answered in 80 ms
            {
                at = NextPing(c, at, out uint p);
                Frames(c, at, at + 80);
                at += 80;
                c.OnPong(p, (uint)(at * 0.06 + 40), at);
            }
            double lastPing = at - 80;
            Assert.That(c.RttMs, Is.EqualTo(80).Within(Eps));
            Assert.That(c.TryPing(at + 100, out _), Is.False, "the next PING is 2 s after the last");

            // seven snapshots with the late bit say nothing yet; the eighth: PING at once
            at = Late(c, at + 100, 7);
            Assert.That(c.TryPing(at - 30, out _), Is.False);
            at = Late(c, at, 1);
            Assert.That(at - lastPing, Is.LessThan(1000));
            double first = at - 30;
            uint t = Ping(c, first);

            // each PONG says 280 ms, 200 over the line's best; the next PING goes half a second after the one before
            double sent = first;
            for (int i = 0; i < 3; i++)
            {
                at = Late(c, sent + 30, 8);
                Assert.That(c.OnPong(t, (uint)(at * 0.06 + 40), sent + 280), Is.True);
                Assert.That(c.SlowerLines, Is.EqualTo(0), "1.5 s of them are needed");
                Assert.That(c.RttMs, Is.EqualTo(80).Within(Eps), "they say only that");
                Assert.That(c.TryPing(sent + 499, out _), Is.False);
                at = Late(c, sent + 290, 7);
                sent += 500;
                t = Ping(c, sent);
            }
            long before = c.NextSeq;
            double most = c.LowestLineMost(sent);
            at = Late(c, sent + 30, 8);
            Assert.That(c.OnPong(t, (uint)(at * 0.06 + 40), sent + 280), Is.True);
            Assert.That(c.SlowerLines, Is.EqualTo(1), "the line stays slower");
            Assert.That(c.RttMs, Is.EqualTo(280).Within(Eps), "and this is its round trip");
            Assert.That(c.RttBestMs, Is.EqualTo(280).Within(Eps));
            Assert.That(c.RttLowestMs, Is.EqualTo(80).Within(Eps), "what it was at its very best stays known");
            Assert.That(c.LowestLineMost(sent) - most, Is.EqualTo(12).Within(1), "the clock may go 200 ms further");
            Assert.That(c.NextSeq, Is.GreaterThan(before), "and does at once");

            // a PONG that is fast again: the line is itself again, and the slower one's round trips are forgotten
            at = NextPing(c, sent + 280, out t);
            Assert.That(at - sent, Is.GreaterThan(1900), "every 2 s again");
            Frames(c, at, at + 90);
            Assert.That(c.OnPong(t, (uint)((at + 90) * 0.06 + 40), at + 90), Is.True);
            Assert.That(c.RttMs, Is.EqualTo(90).Within(Eps));
            Assert.That(c.RttBestMs, Is.EqualTo(90).Within(Eps));
        }

        [Test]
        public void TheEarlyRebaseGoesOnAfterWhatTheRoomHoldsWhenTheSnapshotsClockReachesIt()
        {
            MatchClock c = Started(80, 104);
            Frames(c, 1080, 1580);                             // 13 .. 42 given
            c.NoteSent(41);
            // the room stepped 20 and holds 12 more; it dropped the rest as early: on from 33 at the room's pace, its
            // first INPUT leaving when the room's clock as the snapshot shows it reaches 33 (where a late jump goes: 20
            // + 1 + 80 ms x 0.06 + 2 = 27.8 now), as the 12 it holds run down to what the lead keeps
            c.OnSnapshot(120, 20, (byte)(QueueFlags.Early | 12), 1590);
            Assert.That(c.EarlyRebases, Is.EqualTo(1));
            Assert.That(c.NextSeq, Is.EqualTo(33));
            Assert.That(c.Rate, Is.EqualTo(1).Within(Eps));
            Assert.That(double.IsNaN(c.QueueAverage), Is.True, "the queue it steered by was the run before's");
            Assert.That(Frames(c, 1590, 1654), Is.EqualTo(0), "27.8 + 64 ms x 0.06 = 31.6: the room still holds 33's turn");
            Assert.That(c.Advance(1670), Is.EqualTo(1), "33, back over what the room dropped");
            Assert.That(c.NewRun, Is.True);
            Assert.That(c.FirstSeq, Is.EqualTo(33u));
            Assert.That(c.Advance(1686), Is.EqualTo(1), "34: the run's first INPUT leaves as 27.8 + 96 ms x 0.06 passes 33");
            Assert.That(c.NewRun, Is.False);
            // snapshots made before the room stepped 33 tell of the run before: ignored
            c.OnSnapshot(126, 26, (byte)(QueueFlags.Early | 12), 1690);
            Assert.That(c.StaleSnapshots, Is.EqualTo(1));
            Assert.That(c.EarlyRebases, Is.EqualTo(1));
            Assert.That(c.NextSeq, Is.EqualTo(35));
            // once it has, they are read again
            c.OnSnapshot(133, 33, 2, 1740);
            Assert.That(c.QueueAverage, Is.EqualTo(2).Within(Eps));
        }

        [Test]
        public void AnEarlyRebaseWithLittleQueuedGoesOnAtOnce()
        {
            MatchClock c = Started(80, 104);
            Frames(c, 1080, 1580);                             // 13 .. 42 given
            c.NoteSent(41);
            // the room stood still and skipped ticks (its clock is behind the phone's estimate): it holds only 2 past
            // 20, and the snapshot's clock (27.8) is past 23 already: 23 .. 28 at once, 6 behind what was given
            c.OnSnapshot(120, 20, (byte)(QueueFlags.Early | 2), 1590);
            Assert.That(c.NextSeq, Is.EqualTo(23));
            Assert.That(c.Advance(1590), Is.EqualTo(6));
            Assert.That(c.NewRun, Is.True);
            Assert.That(c.FirstSeq, Is.EqualTo(23u));
            Assert.That(c.Advance(1606), Is.EqualTo(1), "29: then one a tick");
        }

        [Test]
        public void AnEarlyRebaseGoesByTheNewestSnapshotReadInItsFrame()
        {
            MatchClock c = Started(80, 104);
            Frames(c, 1080, 1580);                             // 13 .. 42 given
            c.NoteSent(41);
            // a slow phone's frame reads two snapshots at once. The first has the early bit: the room stepped 20 and
            // holds 12 more, on from 33 as the room's clock it shows (27.8 now) reaches it. The second was made 2
            // ticks later: the room's clock as it shows it is 29.8 now, and the room holds no more than up to 32
            c.OnSnapshot(120, 20, (byte)(QueueFlags.Early | 12), 1590);
            c.OnSnapshot(122, 22, 10, 1590);
            Assert.That(c.EarlyRebases, Is.EqualTo(1));
            Assert.That(c.RebasesMoved, Is.EqualTo(1));
            Assert.That(c.StaleSnapshots, Is.EqualTo(0));
            Assert.That(c.NextSeq, Is.EqualTo(33));
            Assert.That(Frames(c, 1590, 1622), Is.EqualTo(0), "29.8 + 32 ms x 0.06 = 31.7");
            Assert.That(c.Advance(1627), Is.EqualTo(1), "33 as 29.8 + 37 ms x 0.06 passes 32: 33 ms before the first alone");
            Assert.That(c.FirstSeq, Is.EqualTo(33u));
            Assert.That(c.NewRun, Is.True);

            // one that shows the room holding more than the first did (an INPUT that came in between) moves the run
            // past it too
            MatchClock h = Started(80, 104);
            Frames(h, 1080, 1580);
            h.NoteSent(41);
            h.OnSnapshot(120, 20, (byte)(QueueFlags.Early | 12), 1590);
            long skipped = h.SkippedTicks;
            h.OnSnapshot(122, 22, 12, 1590);
            Assert.That(h.NextSeq, Is.EqualTo(35));
            Assert.That(h.RunStart, Is.EqualTo(35));
            Assert.That(h.SkippedTicks - skipped, Is.EqualTo(2), "33 and 34: the room has them");

            // a snapshot of a later frame moves nothing: made before the room stepped 33, it tells of the run before
            MatchClock l = Started(80, 104);
            Frames(l, 1080, 1580);
            l.NoteSent(41);
            l.OnSnapshot(120, 20, (byte)(QueueFlags.Early | 12), 1590);
            Assert.That(l.Advance(1590), Is.EqualTo(0));
            l.OnSnapshot(122, 22, 10, 1606);
            Assert.That(l.RebasesMoved, Is.EqualTo(0));
            Assert.That(l.StaleSnapshots, Is.EqualTo(1));
            Assert.That(Frames(l, 1606, 1654), Is.EqualTo(0), "by the first: 27.8 + 64 ms x 0.06 = 31.6");
        }

        [Test]
        public void InsideTheBandItsTrimBecomesTheRoomsPace()
        {
            // THE PHONE'S OWN CLOCK: byte 9 at 1 and 2 by turns, 1.5 on the whole, inside the band. The band runs the
            // clock 1 % fast, and each snapshot (a 30th of a second) puts its share of 2 minutes of that into the
            // room's pace: about 0.05 % in 6 s (the queue's average took its first half second to come down to 1.5)
            MatchClock c = Started(80, 104);
            const double tickMs = 1000.0 / 60;
            void Play(int from, int to, Func<int, byte> queue)
            {
                for (int k = from; k <= to; k++)
                {
                    double t = 1080 + k * tickMs;
                    if (k % 2 == 0) c.OnSnapshot((uint)(120 + k), (uint)(20 + k), queue(k), t);
                    c.Advance(t);
                }
            }
            Play(1, 360, k => (byte)(k % 4 == 0 ? 1 : 2));
            Assert.That(c.RoomPace, Is.EqualTo(1.00048).Within(0.00001));
            Assert.That(c.Rate, Is.EqualTo(c.RoomPace + 0.02 * (2 - c.QueueAverage)).Within(Eps));
            // never more than 0.1 % (a phone's clock that far off is broken, not slow)
            Play(361, 1800, k => (byte)(k % 4 == 0 ? 1 : 2));
            Assert.That(c.RoomPace, Is.EqualTo(1 + MatchClock.PaceMost).Within(Eps));
            // outside the band, its trim is all of the 2 % (never more, the pace counted) and it learns nothing
            Play(1801, 2400, k => 0);
            Assert.That(c.RoomPace, Is.EqualTo(1 + MatchClock.PaceMost).Within(Eps));
            Assert.That(c.Rate, Is.EqualTo(1.02).Within(Eps));
            // a new run starts at the room's pace (a late jump here: the room stepped all the phone sent)
            c.OnSnapshot(2500, 2400, QueueFlags.Late, 1080 + 2401 * tickMs);
            Assert.That(c.LateJumps, Is.EqualTo(1));
            Assert.That(c.Rate, Is.EqualTo(c.RoomPace).Within(Eps));
        }

        /// Frames every 16 ms after `t` up to `until`, each reading a snapshot of the room one seq on (byte 9 as
        /// given) and, when `send`, sending what it gave. The time of the last frame.
        static double SnapshotFrames(MatchClock c, double t, ref uint ack, double until, byte queue, bool send = true)
        {
            while (t + 16 <= until)
            {
                t += 16;
                ack++;
                c.OnSnapshot(ack + 100, ack, queue, t);
                c.Advance(t);
                if (send && c.NextSeq > c.RunStart) c.NoteSent((uint)(c.NextSeq - 1));
            }
            return t;
        }

        [Test]
        public void SnapshotsThatShowNoneOfTheRunsTicksSayTheWayUpHolds()
        {
            // A LINE THAT HOLDS, the way up only: the snapshots still come, and byte 9 reads an empty queue (the
            // phone's ticks wait on the line). Once none has shown the run's ticks for longer than the line takes, the
            // clock keeps the room's pace; the next that shows them ends the hold and the queue's average starts afresh
            MatchClock c = Started(80, 104);
            Frames(c, 1080, 1580);                             // 13 .. 42 given
            c.NoteSent(41);                                    // its first INPUTs went
            uint ack = 20;
            double t = SnapshotFrames(c, 1580, ref ack, 1644, 2);
            double heard = t, after = c.HeldAfterMs;           // 80 + 250 + the phone's long frame
            Assert.That(after, Is.EqualTo(346).Within(2));
            t = SnapshotFrames(c, t, ref ack, heard + after, 0);
            Assert.That(c.Holding, Is.False);
            Assert.That(c.Holds, Is.EqualTo(0));
            t = SnapshotFrames(c, t, ref ack, heard + after + 16, 0);
            Assert.That(c.Holding, Is.True);
            Assert.That(c.Holds, Is.EqualTo(1));
            Assert.That(c.Rate, Is.EqualTo(c.RoomPace).Within(Eps));
            t = SnapshotFrames(c, t, ref ack, t + 160, 0);
            Assert.That(c.Holding, Is.True);
            Assert.That(c.Holds, Is.EqualTo(1));
            Assert.That(c.Rate, Is.EqualTo(c.RoomPace).Within(Eps));
            SnapshotFrames(c, t, ref ack, t + 16, 4);
            Assert.That(c.Holding, Is.False);
            Assert.That(c.QueueAverage, Is.EqualTo(4).Within(Eps), "afresh");

            // a late tick shows the run too
            MatchClock l = Started(80, 104);
            Frames(l, 1080, 1580);
            l.NoteSent(41);
            ack = 20;
            SnapshotFrames(l, 1580, ref ack, 1580 + 2 * after, QueueFlags.Late);
            Assert.That(l.Holding, Is.False);
            Assert.That(l.LateJumps, Is.EqualTo(0));
            // and a run that has sent nothing yet holds nothing this way
            MatchClock n = Started(80, 104);
            Frames(n, 1080, 1580);
            ack = 20;
            SnapshotFrames(n, 1580, ref ack, 1580 + 2 * after, 0, send: false);
            Assert.That(n.Holding, Is.False);
            Assert.That(n.Holds, Is.EqualTo(0));
        }

        [Test]
        public void AfterAStallTheTicksMissedAreNotSent()
        {
            MatchClock c = Started(80, 104);
            Assert.That(Frames(c, 1080, 2000), Is.EqualTo(55));   // 13 .. 67
            Assert.That(c.NextSeq, Is.EqualTo(68));
            long skipped = c.SkippedTicks;
            // the app stood still for a second; tick_now + lead - D is now 106.9 + 115.2 + 4.4 - 100 = 126.5
            Assert.That(c.Advance(3000), Is.EqualTo(1));
            Assert.That(c.Stalls, Is.EqualTo(1));
            Assert.That(c.NewRun, Is.True);
            Assert.That(c.FirstSeq, Is.EqualTo(127u));
            Assert.That(c.SkippedTicks - skipped, Is.EqualTo(59), "68 .. 126 are never sent");
            Assert.That(c.TicksGiven, Is.EqualTo(56));
            // a frame of 96 ms is no stall: its ticks come, 6 at once, and one more: the long frame moved the frame
            // estimate (from 15 ms, 1 of mean deviation, to 25.1 and 11: 1/8 of the way), and the clock samples 1.53
            // ticks ahead (THE FRAME'S SWING; the half second's gap was no frame)
            Assert.That(c.Advance(3096), Is.EqualTo(7));
            Assert.That(c.Stalls, Is.EqualTo(1));
            Assert.That(c.NewRun, Is.False);
            Assert.That(c.FrameMs, Is.EqualTo(15 + 81 / 8.0).Within(Eps));
            Assert.That(c.FrameDeviationMs, Is.EqualTo(1 + 80 / 8.0).Within(Eps));
            Assert.That(c.Ahead, Is.EqualTo(25.125 * 0.06 - 0.05 - 1 + (2 * 11 * 0.06 - 0.25)).Within(Eps));
        }

        [Test]
        public void AStallWhileAheadOfTheTargetMakesNoTimeUp()
        {
            MatchClock c = Started(80, 104);
            Frames(c, 1080, 1580);                             // 13 .. 42
            // the room says it holds 12 ticks up to 112: on from 113 when the snapshot's clock (107.8) reaches it, far
            // past the target (41.3)
            c.OnSnapshot(200, 100, (byte)(QueueFlags.Early | 12), 1580);
            Assert.That(Frames(c, 1580, 1660), Is.EqualTo(1)); // 113 at 1660: 108.8 + 80 ms x 0.06 = 113.6
            Assert.That(c.Advance(1676), Is.EqualTo(1));       // 114
            // the app stands still half a second: still ahead of the target (77.1), and the time is not made up
            Assert.That(c.Advance(2176), Is.EqualTo(0));
            Assert.That(c.Stalls, Is.EqualTo(1));
            Assert.That(c.Advance(2192), Is.EqualTo(1));       // 114.56 + 16 ms x 0.06
            Assert.That(c.FirstSeq, Is.EqualTo(115u));
            Assert.That(c.NewRun, Is.False);
        }

        [Test]
        public void AReconnectStartsAgainFromItsOwnRoundTripAndItsNextSeq()
        {
            MatchClock c = Started(80, 104);
            Frames(c, 1080, 2000);
            c.OnClosed(2000);
            Assert.That(c.Running, Is.False);
            Assert.That(Frames(c, 2000, 2500), Is.EqualTo(0), "nothing is due on a closed socket");
            // the new socket is on another network (200 ms); D, the room's clock and the counts stay
            Assert.That(c.OnWelcome(Welcome(215, 116), 3000), Is.True);
            Assert.That(c.Syncing, Is.True);
            Assert.That(c.Advance(3000), Is.EqualTo(0));
            Assert.That(c.TickNow(3000), Is.EqualTo(222.1).Within(1e-6), "the PONGs' clock, not WELCOME's guess");
            uint p = Ping(c, 3000);
            Assert.That(Frames(c, 3000, 3200), Is.EqualTo(0), "no tick before this socket's first PONG");
            Assert.That(c.OnPong(p, 228, 3200), Is.True);      // 228 + 0.5 + 6 says 234.5; the clock said 234.1
            Assert.That(c.RttMs, Is.EqualTo(200).Within(Eps), "this socket's own round trip");
            Assert.That(c.LeadTicks, Is.EqualTo(8).Within(Eps));
            Assert.That(c.TickNow(3200), Is.EqualTo(234.3).Within(1e-6));
            Assert.That(c.NextSeq, Is.EqualTo(143), "234.3 + 8 - 100 = 142.3");
            Assert.That(c.Advance(3200), Is.EqualTo(1));
            Assert.That(c.NewRun, Is.True);
            Assert.That(c.FirstSeq, Is.EqualTo(143u));
            Assert.That(c.Runs, Is.EqualTo(2));
            Assert.That(c.D, Is.EqualTo(100));
        }

        // --- PING --------------------------------------------------------------------------------------------------------

        static double[] PingTimes(MatchClock c, double from, double to, double frameMs)
        {
            var at = new List<double>();
            for (double t = from; t <= to; t += frameMs)
            {
                c.Advance(t);
                if (c.TryPing(t, out _)) at.Add(t);
            }
            return at.ToArray();
        }

        [Test]
        public void PingFourTimesInTheFirstSecondThenEveryTwoSeconds()
        {
            var c = new MatchClock();
            Assert.That(PingTimes(c, 0, 1000, 10), Is.Empty, "no WELCOME, no PING");
            c.OnWelcome(Welcome(99, 0), 1000);
            Assert.That(PingTimes(c, 1000, 9000, 10), Is.EqualTo(new[] { 1000.0, 1250, 1500, 1750, 3750, 5750, 7750 }));

            // frames 90 ms apart: each PING on the first frame it is due, the next on the schedule all the same
            c = new MatchClock();
            c.OnWelcome(Welcome(99, 0), 1000);
            Assert.That(PingTimes(c, 1000, 6000, 90), Is.EqualTo(new[] { 1000.0, 1270, 1540, 1810, 3790, 5770 }));
            // the app stood still from 5950 to 9000: one PING (never two at once), then on the schedule
            Assert.That(PingTimes(c, 9000, 13000, 10), Is.EqualTo(new[] { 9000.0, 9750, 11750 }));
            // none while the socket is closed; a reconnect's WELCOME starts the quick start again
            c.OnClosed(13000);
            Assert.That(PingTimes(c, 13000, 14000, 10), Is.Empty);
            c.OnWelcome(Welcome(880, 781), 14000);
            Assert.That(PingTimes(c, 14000, 17000, 10), Is.EqualTo(new[] { 14000.0, 14250, 14500, 14750, 16750 }));
            Assert.That(c.PingsSent, Is.EqualTo(14));
        }

        // --- garbage -----------------------------------------------------------------------------------------------------

        /// The bytes this thread allocates running body `times` times, after one run to warm it up (the JIT, the
        /// statics).
        // --- the phone's frames (THE FRAME'S SWING) ----------------------------------------------------------------

        /// A clock whose phone made `frames` frames `frameMs` apart up to 1000 ms (the session calls Advance from
        /// before the WELCOME), then welcomed at 1000 (WELCOME tick 99, next_seq 0: D = 100) with its first PING at
        /// once.
        static MatchClock FramedAndWelcomed(double frameMs, out uint ping, byte batch = 2, int frames = 20)
        {
            var c = new MatchClock();
            for (int i = frames; i > 0; i--) Assert.That(c.Advance(1000 - i * frameMs), Is.EqualTo(0));
            Assert.That(c.OnWelcome(Welcome(99, 0, batch), 1000), Is.True);
            ping = Ping(c, 1000);
            Assert.That(c.Advance(1000), Is.EqualTo(0));
            return c;
        }

        [Test]
        public void ASlowPhonesFramesAreNoStallAndItsFirstPongStartsTheClock()
        {
            // A 9 FPS phone, a frame every 111 ms: before, every frame was a stall (more than 100 ms), every PONG stale
            // (its PING went out before the last stall), and the clock never started.
            MatchClock c = FramedAndWelcomed(111, out uint ping);
            int stalls = c.Stalls;                             // (its second frame, before it knew its frames)
            Assert.That(c.FrameMs, Is.EqualTo(111).Within(Eps));
            Assert.That(c.FrameDeviationMs, Is.EqualTo(0).Within(Eps));
            Assert.That(c.StallMs, Is.EqualTo(333).Within(Eps), "3 of its frames");
            // the PONG came at 1080, read by the next frame: a round trip of 111 ms
            Assert.That(c.OnPong(ping, 104, 1111), Is.True);
            Assert.That(c.PongsStale, Is.EqualTo(0));
            Assert.That(c.Pongs, Is.EqualTo(1));
            Assert.That(c.Running, Is.True);
            // tick_now + lead - D = 104 + 0.5 + 3.33 + 3.33 + 2 - 100 = 13.16: the run from 14 (on to 15, where an INPUT
            // starts), the clock at 14.16; and it samples ahead by its frame (6.66 ticks) less a twentieth and the tick
            // a frame always has: 5.61
            Assert.That(c.Ahead, Is.EqualTo(6.66 - 0.05 - 1).Within(Eps));
            Assert.That(c.QueueTarget, Is.EqualTo(2 + 5.61 - 5.61 / 2).Within(Eps));
            Assert.That(c.Advance(1111), Is.EqualTo(5), "15 .. 19: 14.16 + 5.61");
            Assert.That(c.FirstSeq, Is.EqualTo(15u));
            Assert.That(c.NewRun, Is.True);
            long given = 5;
            double t = 1111;
            for (int f = 0; f < 16; f++)
            {
                t += 111;
                given += c.Advance(t);
                Assert.That(c.NewRun, Is.False);
            }
            // 16 frames more: up to 14.16 + 16 x 6.66 + 5.61 = 126.33, a frame's 6.66 ticks each, none skipped
            Assert.That(given, Is.EqualTo(126 - 15 + 1));
            Assert.That(c.Stalls, Is.EqualTo(stalls), "a slow frame is no stall");
            Assert.That(c.Runs, Is.EqualTo(1));
            Assert.That(c.LongFrames, Is.EqualTo(0));
            // a stall is still one: more than 3 of its frames. The run goes on from the target (119.72 + 334 ms x 0.06
            // = 139.76: from 141, where an INPUT starts), and the gap (no more than 400 ms: a frame, maybe the phone's
            // new pace) moved the frame estimate: the ahead at its most, 141 .. 147
            Assert.That(c.Advance(t + 334), Is.EqualTo(7));
            Assert.That(c.Stalls, Is.EqualTo(stalls + 1));
            Assert.That(c.NewRun, Is.True);
            Assert.That(c.FirstSeq, Is.EqualTo(141u));
            Assert.That(c.Ahead, Is.EqualTo(c.AheadMost));
        }

        [Test]
        public void TheClockSamplesAheadByItsLongFrameAndSteersTheQueueUpWithIt()
        {
            // a steady 60 FPS phone is the design's: no ahead, the queue near 2
            MatchClock c = FramedAndWelcomed(1000.0 / 60, out _);
            Assert.That(c.Ahead, Is.EqualTo(0));
            Assert.That(c.QueueTarget, Is.EqualTo(2).Within(Eps));
            Assert.That(c.StallMs, Is.EqualTo(100).Within(Eps), "6 ticks, as before");
            // 30 FPS: a frame of 2 ticks, 0.95 ahead (a twentieth of a tick less: a steady phone's frames are a little
            // over or under), the queue near 2 + 0.95 - 0.95 / 2
            c = FramedAndWelcomed(1000.0 / 30, out _);
            Assert.That(c.Ahead, Is.EqualTo(0.95).Within(Eps));
            Assert.That(c.QueueTarget, Is.EqualTo(2.475).Within(Eps));
            // 10 FPS, and with 4 ticks an INPUT (1 more: THE QUEUE'S BAND)
            c = FramedAndWelcomed(100, out _);
            Assert.That(c.Ahead, Is.EqualTo(4.95).Within(Eps));
            Assert.That(c.QueueTarget, Is.EqualTo(4.475).Within(Eps));
            Assert.That(c.StallMs, Is.EqualTo(300).Within(Eps));
            c = FramedAndWelcomed(100, out _, 4);
            Assert.That(c.QueueTarget, Is.EqualTo(5.475).Within(Eps));
            // frames that wobble: two mean deviations past a quarter of a tick add to the ahead; a 60 FPS phone's
            // ordinary wobble (frames 15 and 18.3 ms) adds nothing
            c = new MatchClock();
            double t = 0;
            for (int i = 0; i < 40; i++) c.Advance(t += i % 2 == 0 ? 15 : 18.3);
            Assert.That(c.FrameDeviationMs, Is.EqualTo(1.65).Within(0.25));
            Assert.That(c.Ahead, Is.EqualTo(0));
            c = new MatchClock();
            t = 0;
            for (int i = 0; i < 40; i++) c.Advance(t += i % 2 == 0 ? 60 : 90);
            Assert.That(c.FrameMs, Is.EqualTo(75).Within(1.5));
            Assert.That(c.FrameDeviationMs, Is.EqualTo(15).Within(1.5));
            Assert.That(c.Ahead, Is.LessThan(c.AheadMost));
            Assert.That(c.Ahead, Is.EqualTo(c.FrameMs * 0.06 - 1.05 + 2 * c.FrameDeviationMs * 0.06 - 0.25).Within(Eps));
            Assert.That(c.StallMs, Is.EqualTo(3 * (c.FrameMs + 2 * c.FrameDeviationMs)).Within(Eps));
            // a gap of more than 400 ms is no frame (a pause, a load): the estimate leaves it out
            double mean = c.FrameMs;
            c.Advance(t + 401);
            Assert.That(c.FrameMs, Is.EqualTo(mean));
        }

        [Test]
        public void TheAheadStopsWhereATickCouldComeEarly()
        {
            // 5 FPS, a frame of 12 ticks: the newest tick of a frame may reach the room at most 10 ticks before its
            // step (the room drops one 12 ahead as EARLY): 10 - (input_batch + 1) - the line's jitter
            MatchClock c = FramedAndWelcomed(200, out uint ping);
            Assert.That(c.OnPong(ping, 104, 1080), Is.True);
            Assert.That(c.JitterTicks, Is.EqualTo(0), "one round trip: no jitter known");
            Assert.That(c.AheadMost, Is.EqualTo(7).Within(Eps));
            Assert.That(c.Ahead, Is.EqualTo(7).Within(Eps), "not 12 - 0.05 - 1");
            Assert.That(FramedAndWelcomed(200, out _, 4).AheadMost, Is.EqualTo(5).Within(Eps), "4 ticks an INPUT");
            // a second round trip of 280 ms: smoothed 180, the lowest 80: an INPUT may come (180 - 80) / 2 ms = 3 ticks
            // sooner than the smoothed round trip says
            double at = NextPing(c, 1080, out uint second);
            Assert.That(c.OnPong(second, 120, at + 280), Is.True);
            Assert.That(c.RttMs, Is.EqualTo(180).Within(Eps));
            Assert.That(c.JitterTicks, Is.EqualTo(3).Within(Eps));
            Assert.That(c.AheadMost, Is.EqualTo(4).Within(Eps));
            Assert.That(c.Ahead, Is.EqualTo(4).Within(Eps));
        }

        [Test]
        public void AFrameLongerThanAFrameGivesSkipsItsOldestTicks()
        {
            // 10 FPS: a stall is more than 300 ms; a frame of 290 ms is none, but owes 17.4 ticks and the ahead: a
            // frame gives at most 6 (a stall's) + input_batch + the ahead; the oldest would come late anyway, and are
            // skipped
            MatchClock c = FramedAndWelcomed(100, out uint ping);
            Assert.That(c.OnPong(ping, 104, 1100), Is.True);
            double t = 1100;
            for (int f = 0; f < 10; f++) c.Advance(t += 100);
            long next = c.NextSeq, skipped = c.SkippedTicks;
            int n = c.Advance(t += 290);
            double ahead = c.Ahead;
            Assert.That(c.Stalls, Is.EqualTo(0));
            Assert.That(c.LongFrames, Is.EqualTo(1));
            Assert.That(n, Is.EqualTo(6 + 2 + (int)Math.Ceiling(ahead)));
            Assert.That(c.FirstSeq, Is.EqualTo((uint)(next + c.SkippedTicks - skipped)));
            Assert.That(c.SkippedTicks - skipped, Is.InRange(1, 6));
            Assert.That(c.NewRun, Is.True, "a run that skipped seqs");
        }

        static long Allocated(Action body, int times)
        {
            body();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < times; i++) body();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        [Test, Category("NotOnThePhone")]   // (IL2CPP counts no thread's allocations)
        public void NothingIsAllocatedPerTick()
        {
            // A frame of the session: PING when due, the room's PONGs 80 ms later, a snapshot every other frame (now
            // and then one that makes a late jump or an early rebase), Advance, NoteSent; and every 500th frame a
            // stall.
            MatchClock c = Started(80, 104);
            var waitingTime = new uint[16];
            var waitingAt = new double[16];
            int sent = 0, answered = 0, k = 0;
            double now = 1080;
            long given = 0;
            Action frame = () =>
            {
                k++;
                now += k % 500 == 0 ? 400 : 16;
                double roomTick = 42.1 + now * 0.06 - 0.5;
                if (c.TryPing(now, out uint p))
                {
                    waitingTime[sent % 16] = p;
                    waitingAt[sent % 16] = now + 80;
                    sent++;
                }
                while (answered < sent && waitingAt[answered % 16] <= now)
                {
                    c.OnPong(waitingTime[answered % 16], (uint)Math.Floor(roomTick - 2.4), now);
                    answered++;
                }
                if (k % 2 == 0)
                {
                    long ack = (long)Math.Floor(roomTick) - c.D;
                    byte q = (byte)(k % 4);
                    if (k % 98 == 0)
                    {
                        q |= QueueFlags.Late;
                        ack = c.NewestSent + 1;
                    }
                    if (k % 131 == 0) q = QueueFlags.Early | 12;
                    c.OnSnapshot((uint)(ack + c.D), (uint)ack, q, now);
                }
                int n = c.Advance(now);
                given += n;
                if (n > 0) c.NoteSent(c.FirstSeq + (uint)n - 1);
            };
            long probe = Allocated(() => sink = new byte[1024], 4);
            if (probe >= 4 * 1024)
            {
                Assert.That(Allocated(frame, 10000), Is.EqualTo(0), "bytes allocated by 10000 frames");
            }
            else
            {
#if UNITY_5_3_OR_NEWER
                // Unity's Mono (its Boehm collector) counts no thread's bytes: the Test Framework's GC.Alloc recorder
                // does, if the profiler records here at all (it must see the 1 KB array first, else its "nothing"
                // below would prove nothing). (Unity's Is and its extension method are named in full: a `using` of
                // their namespace would make every Is in this file ambiguous.)
                TestContext.WriteLine("GC.GetAllocatedBytesForCurrentThread counted " + S(probe) + " of 4096 bytes: Unity's GC.Alloc recorder measures instead");
                Assert.That(() => { sink = new byte[1024]; }, UnityEngine.TestTools.Constraints.Is.AllocatingGCMemory(), "Unity's GC.Alloc recorder, given a 1 KB array");
                frame();
                Assert.That(() => { for (int i = 0; i < 10000; i++) frame(); }, UnityEngine.TestTools.Constraints.ConstraintExtensions.AllocatingGCMemory(Is.Not), "10000 frames");
#else
                Assert.Fail("GC.GetAllocatedBytesForCurrentThread counted " + S(probe) + " of 4096 bytes on this runtime");
#endif
            }
            // (and the frames did what a session's do)
            Assert.That(given, Is.GreaterThan(9000));
            Assert.That(c.Stalls, Is.GreaterThan(10));
            Assert.That(c.LateJumps, Is.GreaterThan(10));
            Assert.That(c.EarlyRebases, Is.GreaterThan(10));
            Assert.That(c.Pongs, Is.GreaterThan(50));
        }

        [Test]
        public void ResetForgetsTheMatch()
        {
            MatchClock c = Started(80, 104);
            Frames(c, 1080, 1500);
            c.Reset();
            Assert.That(c.Welcomed || c.Running || c.Syncing || c.TickKnown, Is.False);
            Assert.That(double.IsNaN(c.TickNow(1500)), Is.True);
            Assert.That(c.Welcomes + c.PingsSent + c.Pongs + c.Runs, Is.EqualTo(0));
            Assert.That(c.TicksGiven, Is.EqualTo(0));
            Assert.That(c.RttMs, Is.EqualTo(0));
            Assert.That(c.TryPing(1500, out _), Is.False);
            Assert.That(c.Advance(1500), Is.EqualTo(0));
            // and a new match runs as the first did
            Assert.That(c.OnWelcome(Welcome(99, 0), 1000), Is.True);
            Assert.That(c.D, Is.EqualTo(100));
        }
    }
}
