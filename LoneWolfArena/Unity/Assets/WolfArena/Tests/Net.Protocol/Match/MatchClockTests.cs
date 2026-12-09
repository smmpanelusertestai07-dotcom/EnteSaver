// unet lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Match/MatchClockTests.cs. MatchClock call by call, at
// times the test sets (design/MATCH_SERVER.txt TIMING at c59ec9c): D from WELCOME and from a reconnect's; tick_now
// from PONG (its tick, half a tick in, plus half the round trip, smoothed); the PONGs it refuses or does not believe;
// the room's clock moving; phone_time's 32 bits wrapping; the lead; no tick before the first PONG, then the run's
// first INPUT as the target reaches its seq; the queue's band (moved up for a longer INPUT), 61.2 ticks a second at
// 2 % faster; the late jump only
// when the room has stepped every seq sent; the early rebase; snapshots from before a run; a stall sends no
// catch-up; a reconnect starts again from its own round trip; PING 4 times in the first second, then every 2 s; and
// nothing allocated per tick. MatchClockSimTests plays whole matches against a simulated room.
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Net.Protocol.Tests.Match
{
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
            Frames(c, now, now + 400);
            double before = c.TickNow(now + 400);
            // 400 ms, more than twice the 80 the line takes: a queue on one way, nobody knows which
            Assert.That(c.OnPong(p, (uint)Math.Floor(c.TickNow(now + 200)), now + 400), Is.True);
            Assert.That(c.RttMs, Is.EqualTo(240).Within(Eps), "the second sample of the round trip");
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
            Assert.That(c.NextSeq, Is.EqualTo(12));
            Assert.That(c.RunStart, Is.EqualTo(12));
            Assert.That(c.NewestSent, Is.EqualTo(11));
            Assert.That(c.SkippedTicks, Is.EqualTo(12), "0 .. 11: stepped before an INPUT can reach the room");
            // the clock samples input_batch - 1 ticks ahead of the target: 12 now, 13 as the target reaches 12
            Assert.That(c.Advance(1080), Is.EqualTo(1));
            Assert.That(c.FirstSeq, Is.EqualTo(12u));
            Assert.That(c.NewRun, Is.True);
            Assert.That(c.Advance(1091), Is.EqualTo(0));
            Assert.That(c.Advance(1092), Is.EqualTo(1), "11.3 + 12 ms x 0.06 reaches 12");
            Assert.That(c.FirstSeq, Is.EqualTo(13u));
            Assert.That(c.NewRun, Is.False);
            Assert.That(Frames(c, 1092, 2092), Is.EqualTo(60), "then 60 a second");
            Assert.That(c.TicksGiven, Is.EqualTo(62));

            // 4 ticks an INPUT: 12, 13 and 14 now, 15 as the target reaches 12, and that INPUT (12 .. 15) leaves
            MatchClock b = Started(80, 104, batch: 4);
            Assert.That(b.Advance(1080), Is.EqualTo(3));
            Assert.That(b.FirstSeq, Is.EqualTo(12u));
            Assert.That(b.Advance(1092), Is.EqualTo(1));
            Assert.That(b.FirstSeq, Is.EqualTo(15u));

            // a target on a whole seq: the whole first INPUT at once
            MatchClock w = Started(25, 104);                   // 104 + 0.5 + 0.75 + 0.75 + 2 - 100 = 8
            Assert.That(w.TargetSeq(1025), Is.EqualTo(8).Within(1e-9));
            Assert.That(w.Advance(1025), Is.EqualTo(2));
            Assert.That(w.FirstSeq, Is.EqualTo(8u));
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

        [Test]
        public void TheLateJumpComesOnlyWhenTheRoomSteppedEverySeqSent()
        {
            MatchClock c = Started(80, 104);                   // the round trip: 80 ms, 4.8 ticks
            Frames(c, 1080, 1580);                             // 12 .. 42 given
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
        public void TheEarlyRebaseGoesOnAfterWhatTheRoomHolds()
        {
            MatchClock c = Started(80, 104);
            Frames(c, 1080, 1580);                             // 12 .. 42 given
            c.NoteSent(41);
            // the room stepped 20 and holds 12 more; it dropped the rest as early: on from 33 at the room's pace
            c.OnSnapshot(120, 20, (byte)(QueueFlags.Early | 12), 1590);
            Assert.That(c.EarlyRebases, Is.EqualTo(1));
            Assert.That(c.NextSeq, Is.EqualTo(33));
            Assert.That(c.Rate, Is.EqualTo(1).Within(Eps));
            Assert.That(double.IsNaN(c.QueueAverage), Is.True, "the queue it steered by was the run before's");
            Assert.That(c.Advance(1590), Is.EqualTo(2), "33 and 34, back over what the room dropped");
            Assert.That(c.NewRun, Is.True);
            Assert.That(c.FirstSeq, Is.EqualTo(33u));
            // snapshots made before the room stepped 33 tell of the run before: ignored
            c.OnSnapshot(126, 26, (byte)(QueueFlags.Early | 12), 1600);
            Assert.That(c.StaleSnapshots, Is.EqualTo(1));
            Assert.That(c.EarlyRebases, Is.EqualTo(1));
            Assert.That(c.NextSeq, Is.EqualTo(35));
            // once it has, they are read again
            c.OnSnapshot(133, 33, 2, 1650);
            Assert.That(c.QueueAverage, Is.EqualTo(2).Within(Eps));
        }

        [Test]
        public void AfterAStallTheTicksMissedAreNotSent()
        {
            MatchClock c = Started(80, 104);
            Assert.That(Frames(c, 1080, 2000), Is.EqualTo(56));   // 12 .. 67
            Assert.That(c.NextSeq, Is.EqualTo(68));
            long skipped = c.SkippedTicks;
            // the app stood still for a second; tick_now + lead - D is now 106.9 + 115.2 + 4.4 - 100 = 126.5
            Assert.That(c.Advance(3000), Is.EqualTo(1));
            Assert.That(c.Stalls, Is.EqualTo(1));
            Assert.That(c.NewRun, Is.True);
            Assert.That(c.FirstSeq, Is.EqualTo(127u));
            Assert.That(c.SkippedTicks - skipped, Is.EqualTo(59), "68 .. 126 are never sent");
            Assert.That(c.TicksGiven, Is.EqualTo(57));
            // a frame of 96 ms is no stall: its ticks come, 6 at once
            Assert.That(c.Advance(3096), Is.EqualTo(6));
            Assert.That(c.Stalls, Is.EqualTo(1));
            Assert.That(c.NewRun, Is.False);
        }

        [Test]
        public void AStallWhileAheadOfTheTargetMakesNoTimeUp()
        {
            MatchClock c = Started(80, 104);
            Frames(c, 1080, 1580);                             // 12 .. 42
            // the room says it holds 12 ticks up to 112: on from 113, far past the target (41.3)
            c.OnSnapshot(200, 100, (byte)(QueueFlags.Early | 12), 1580);
            Assert.That(c.Advance(1580), Is.EqualTo(2));       // 113, 114
            // the app stands still half a second: still ahead of the target (71.3), and the time is not made up
            Assert.That(c.Advance(2080), Is.EqualTo(0));
            Assert.That(c.Stalls, Is.EqualTo(1));
            Assert.That(c.Advance(2096), Is.EqualTo(0));
            Assert.That(c.Advance(2112), Is.EqualTo(1));       // 114 + 32 ms x 0.06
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
        static long Allocated(Action body, int times)
        {
            body();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < times; i++) body();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        [Test]
        public void NothingIsAllocatedPerTick()
        {
            // A frame of the session: PING when due, the room's PONGs 80 ms later, a snapshot every other frame (now and
            // then one that makes a late jump or an early rebase), Advance, NoteSent; and every 500th frame a stall.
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
