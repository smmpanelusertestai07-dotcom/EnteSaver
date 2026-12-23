// unet lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Match/MatchClockSimTests.cs. MatchClock in whole matches
// against MatchRoomSim's simulated room (the room's side of TIMING as room.js does it, a WebSocket's two ways, a
// phone's frame loop; every message real bytes through MatchCodec). The queue stays near 2 (near 3 and 5 for INPUTs of
// 4 and 8 ticks): 1v1 and a 50-player room, 40 ms of jitter, TCP's lost segments, a phone clock 500 ppm fast or slow,
// and every start. Slow frames (THE FRAME'S SWING): 30 FPS, 12 down to 8 FPS with and without frame jitter, a battle
// royale at 10 and 8, a phone that slows in the match or starts slow, a room that stalls under a slow phone are on
// time with the queue near where the clock steers it; 5 FPS, the limit, comes late, never early. A paused app, a frozen
// line and a reconnect send no catch-up and are on time again within a second; a reconnect keeps D; the round trip
// stepping up and down; a way up that slows a little (THE LATE HOLD: on time again within a second); a room that
// stalls and skips ticks, once and twice; a way up that slows down and drains (and one slow for longer than the line at
// its best is remembered: one burst early, once); a line that stays slower (on time again within seconds, itself again
// at any moment and again and again); the phone's clock passing 2^32 ms; the line's jitter, the contract's limit. An
// honest phone is never near KICK IMPOSSIBLE. Each test prints its numbers (the lane's report quotes them).
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Net.Protocol.Tests.Match
{
    [Category("Golden")]
    public class MatchClockSimTests
    {
        /// What the room saw of the phone in [From, To) of simulated time.
        struct Window
        {
            public double From, To;
            public int Snapshots, InBand, LateBits, EarlyBits, Steps, OnTime, TickErrors, QueueMax;
            public double QueueSum, TickErrorSum, TickErrorMax;

            public double QueueMean => Snapshots == 0 ? double.NaN : QueueSum / Snapshots;
            public double InBandShare => Snapshots == 0 ? double.NaN : InBand / (double)Snapshots;
            public double OnTimeShare => Steps == 0 ? double.NaN : OnTime / (double)Steps;
            public double TickErrorMean => TickErrors == 0 ? double.NaN : TickErrorSum / TickErrors;
        }

        static Window Look(SimMatch m, double from, double to)
        {
            var w = new Window { From = from, To = to };
            SimRoom r = m.Room;
            double low = m.Phone.Clock.QueueTarget - 1, high = m.Phone.Clock.QueueTarget + 1;    // 1 .. 3 for 2 ticks an INPUT
            for (int i = 0; i < r.SnapAt.Count; i++)
            {
                if (r.SnapAt[i] < from || r.SnapAt[i] >= to) continue;
                w.Snapshots++;
                w.QueueSum += r.SnapQueue[i];
                if (r.SnapQueue[i] > w.QueueMax) w.QueueMax = r.SnapQueue[i];
                if (r.SnapQueue[i] >= low && r.SnapQueue[i] <= high) w.InBand++;
                if ((r.SnapBits[i] & QueueFlags.Late) != 0) w.LateBits++;
                if ((r.SnapBits[i] & QueueFlags.Early) != 0) w.EarlyBits++;
            }
            for (int i = 0; i < r.StepAt.Count; i++)
            {
                if (r.StepAt[i] < from || r.StepAt[i] >= to) continue;
                w.Steps++;
                if (r.StepOnTime[i]) w.OnTime++;
            }
            SimPhone p = m.Phone;
            for (int i = 0; i < p.TickErrors.Count; i++)
            {
                if (p.TickErrorAt[i] < from || p.TickErrorAt[i] >= to) continue;
                w.TickErrors++;
                w.TickErrorSum += p.TickErrors[i];
                w.TickErrorMax = Math.Max(w.TickErrorMax, Math.Abs(p.TickErrors[i]));
            }
            return w;
        }

        static string F(double v, string format = "0.000") => v.ToString(format, CultureInfo.InvariantCulture);

        static string S(long v) => v.ToString(CultureInfo.InvariantCulture);

        static void Print(string name, SimMatch m, Window w)
        {
            SimRoom r = m.Room;
            MatchClock c = m.Phone.Clock;
            TestContext.WriteLine(name + " [" + F(w.From / 1000, "0.#") + " s, " + F(w.To / 1000, "0.#") + " s): queue "
                + F(w.QueueMean) + " (" + F(100 * w.InBandShare, "0.0") + " % in its band, at most " + S(w.QueueMax)
                + ", steered to " + F(m.Phone.Clock.QueueTarget, "0.00") + "), on time "
                + F(100 * w.OnTimeShare, "0.00") + " % of " + S(w.Steps) + ", late/early bits " + S(w.LateBits) + "/"
                + S(w.EarlyBits) + ", tick_now error " + F(w.TickErrorMean) + " (at most " + F(w.TickErrorMax) + ")"
                + " | room in all: late " + S(r.Late) + ", early " + S(r.Early) + ", duplicate " + S(r.Duplicate)
                + ", missing " + S(r.Missing) + ", away " + S(r.Away) + ", most bad in 10 s " + S(r.MostBadIn10s)
                + " | clock: runs " + S(c.Runs) + ", stalls " + S(c.Stalls) + ", late jumps " + S(c.LateJumps)
                + ", late holds " + S(c.LateHoldJumps) + ", early rebases " + S(c.EarlyRebases) + ", clock resets "
                + S(c.ClockResets) + ", round trip " + F(c.RttMs, "0.0") + " ms, PINGs " + S(c.PingsSent) + ", PONGs "
                + S(c.Pongs));
        }

        /// What an honest phone never makes: early or duplicate ticks (KICK IMPOSSIBLE counts them), a kick, a D the
        /// room did not give, a PONG it cannot place.
        static void Honest(SimMatch m)
        {
            Assert.That(m.Room.Early, Is.EqualTo(0), "early ticks");
            Assert.That(m.Room.Duplicate, Is.EqualTo(0), "duplicate ticks");
            Assert.That(m.Room.MostBadIn10s, Is.EqualTo(0));
            Assert.That(m.Room.Kicks, Is.EqualTo(0));
            Assert.That(m.Phone.Clock.DMismatches, Is.EqualTo(0));
            Assert.That(m.Phone.Clock.DChanges, Is.EqualTo(0));
            Assert.That(m.Phone.Clock.PongsRefused, Is.EqualTo(0));
        }

        /// The index of the first INPUT the phone sent at or after `at` (sim ms).
        static int FirstSentFrom(SimPhone p, double at)
        {
            for (int i = 0; i < p.SentAt.Count; i++)
                if (p.SentAt[i] >= at) return i;
            return -1;
        }

        // --- the queue near 2 --------------------------------------------------------------------------------------

        [Test]
        public void OneVsOneHoldsTheQueueNearTwo()
        {
            var m = new SimMatch(1, 2, 40, 40, 10);
            m.RunUntil(60000);
            Window w = Look(m, 3000, 60000);
            Print("1v1, 80 ms there and back + up to 20", m, w);
            Assert.That(w.QueueMean, Is.EqualTo(2).Within(0.15));
            Assert.That(w.InBandShare, Is.AtLeast(0.98));
            Assert.That(w.OnTimeShare, Is.AtLeast(0.999));
            Assert.That(m.Room.Late, Is.EqualTo(0));
            Assert.That(Math.Abs(w.TickErrorMean), Is.AtMost(0.6), "tick_now against the room's own clock");
            Assert.That(w.TickErrorMax, Is.AtMost(1.0));
            Honest(m);
            MatchClock c = m.Phone.Clock;
            Assert.That(c.Runs, Is.EqualTo(1));
            Assert.That(c.Stalls, Is.EqualTo(0));
            Assert.That(c.ClockResets, Is.EqualTo(0));
            Assert.That(c.D, Is.EqualTo(m.Room.WelcomeD[0]));
            Assert.That(c.Rate, Is.InRange(0.98, 1.02));
            // PING: 4 in the first second (250 ms apart), then every 2 s, each on the first frame it is due
            var at = m.Phone.PingAt;
            Assert.That(at.Count, Is.InRange(32, 34));
            for (int i = 1; i < at.Count; i++)
                Assert.That(at[i] - at[i - 1], Is.EqualTo(i < MatchClock.QuickPings ? 250 : 2000).Within(18), "PING " + S(i));
        }

        [Test]
        public void ABattleRoyaleRoomHoldsItNearThree()
        {
            // 50 players: 4 ticks an INPUT, a snapshot every 3 ticks. The queue rises by 4 at once and drops by one a
            // tick, so byte 9 is held near 3: each INPUT's first tick then has what a 1v1's has to spare.
            var m = new SimMatch(2, 50, 40, 40, 10);
            m.RunUntil(60000);
            Window w = Look(m, 3000, 60000);
            Print("BR, 80 ms + up to 20", m, w);
            Assert.That(m.Phone.Clock.InputBatch, Is.EqualTo(4));
            Assert.That(m.Phone.Clock.QueueTarget, Is.EqualTo(3));
            Assert.That(w.QueueMean, Is.EqualTo(3).Within(0.15));
            Assert.That(w.OnTimeShare, Is.AtLeast(0.999));
            Honest(m);
        }

        [Test]
        public void ABattleRoyaleRoomOnAJitteryLine()
        {
            // 150 ms there and back + up to 80: where a queue held near 2 made 3 % of the ticks late
            var m = new SimMatch(14, 50, 75, 75, 40);
            m.RunUntil(60000);
            Window w = Look(m, 3000, 60000);
            Print("BR, 150 ms + up to 80", m, w);
            Assert.That(w.QueueMean, Is.EqualTo(3).Within(0.2));
            Assert.That(w.OnTimeShare, Is.AtLeast(0.995));
            Honest(m);
        }

        [Test]
        public void EightTicksAnInput()
        {
            // The most an INPUT holds, which the newer design weighs for big rooms (fewer messages a second): byte 9
            // near 5 (held near 2, a quarter of the ticks came late)
            var m = new SimMatch(15, 50, 40, 40, 10, inputBatch: 8);
            m.RunUntil(60000);
            Window w = Look(m, 3000, 60000);
            Print("BR, 8 ticks an INPUT, 80 ms + up to 20", m, w);
            Assert.That(m.Phone.Clock.InputBatch, Is.EqualTo(8));
            Assert.That(w.QueueMean, Is.EqualTo(5).Within(0.2));
            Assert.That(w.OnTimeShare, Is.AtLeast(0.999));
            Honest(m);
        }

        [Test]
        public void FortyMsOfJitterOnALongLine()
        {
            var m = new SimMatch(3, 2, 75, 75, 40);
            m.RunUntil(60000);
            Window w = Look(m, 3000, 60000);
            Print("1v1, 150 ms + up to 80", m, w);
            Assert.That(w.QueueMean, Is.EqualTo(2).Within(0.2));
            Assert.That(w.OnTimeShare, Is.AtLeast(0.995));
            Honest(m);
        }

        [Test]
        public void TcpsLostSegmentsMakeLateTicksAndNothingWorse()
        {
            // 1 % of the segments lost each way: TCP sends each again after 220 ms, and everything behind waits for it.
            // Those ticks are late (no queue of 2 holds 220 ms); the clock stays where it was.
            var m = new SimMatch(4, 2, 40, 40, 10, 0.01);
            m.RunUntil(60000);
            Window w = Look(m, 3000, 60000);
            Print("1v1, 1 % of segments lost", m, w);
            Assert.That(w.QueueMean, Is.EqualTo(2).Within(0.25));
            Assert.That(w.OnTimeShare, Is.AtLeast(0.9));
            Assert.That(m.Phone.Clock.LateJumps, Is.EqualTo(0), "never behind: just held up");
            Honest(m);
        }

        [Test]
        public void APhoneClock500PpmFastOrSlow()
        {
            foreach (double drift in new[] { 500e-6, -500e-6 })
            {
                var m = new SimMatch(drift > 0 ? 10UL : 11UL, 2, 40, 40, 10);
                m.Phone.Drift = drift;
                m.RunUntil(600000);
                Window w = Look(m, 3000, 600000);
                Print("1v1, the phone's clock " + F(drift * 1e6, "+0;-0") + " ppm, 10 min", m, w);
                Assert.That(w.QueueMean, Is.EqualTo(2).Within(0.1));
                Assert.That(w.InBandShare, Is.AtLeast(0.99));
                Assert.That(w.OnTimeShare, Is.AtLeast(0.999));
                Assert.That(w.TickErrorMax, Is.AtMost(1.5));
                Honest(m);
            }
        }

        // --- slow frames (THE FRAME'S SWING) ------------------------------------------------------------------------

        [Test]
        public void ThirtyFramesASecond()
        {
            // a frame of 2 ticks: the clock samples 0.95 of a tick ahead, and the queue it steers byte 9 to is 2.475
            var m = new SimMatch(12, 2, 40, 40, 10);
            m.Phone.FrameMs = 1000.0 / 30;
            m.Phone.FrameJitterMs = 6;
            m.RunUntil(60000);
            Window w = Look(m, 3000, 60000);
            Print("1v1 at 30 frames a second", m, w);
            MatchClock c = m.Phone.Clock;
            Assert.That(c.Ahead, Is.EqualTo(0.95).Within(0.05));
            Assert.That(c.QueueTarget, Is.EqualTo(2.475).Within(0.03));
            Assert.That(w.QueueMean, Is.EqualTo(c.QueueTarget).Within(0.15));
            Assert.That(w.OnTimeShare, Is.AtLeast(0.999));
            Honest(m);
        }

        static IEnumerable<TestCaseData> SlowFrames()
        {
            foreach (double fps in new[] { 12, 10, 9.5, 9, 8 })
                foreach (double frameJitterMs in new[] { 0.0, 20 })
                    yield return new TestCaseData(fps, frameJitterMs);
        }

        /// Frames more than 100 ms apart (under 10 FPS, where Godot still plays: it steps 6 ticks a frame) were each a
        /// stall: every PONG stale, the input clock never started, 0 % on time (95 % at 12 FPS, 21 % at 10 FPS with
        /// frames +-10 ms). Now they are frames: the clock samples ahead by its long frame, every tick on time, the
        /// queue near where it steers it (4.5 at 10 FPS), never near the room's early mark (12).
        [TestCaseSource(nameof(SlowFrames))]
        public void SlowFramesAreNoStall(double fps, double frameJitterMs)
        {
            var m = new SimMatch(77, 2, 40, 40, 5);
            m.Phone.FrameMs = 1000 / fps;
            m.Phone.FrameJitterMs = frameJitterMs;
            m.RunUntil(23000);
            Window w = Look(m, 3000, 23000);
            Print("1v1 at " + F(fps, "0.#") + " FPS, frames +-" + F(frameJitterMs / 2, "0") + " ms", m, w);
            MatchClock c = m.Phone.Clock;
            Assert.That(c.PongsStale, Is.EqualTo(0));
            Assert.That(c.Runs, Is.EqualTo(1));
            Assert.That(c.LongFrames, Is.EqualTo(0));
            Assert.That(c.Ahead, Is.EqualTo(c.FrameMs * 0.06 - 1.05).Within(0.6));
            Assert.That(w.OnTimeShare, Is.AtLeast(0.999));
            Assert.That(w.QueueMean, Is.EqualTo(c.QueueTarget).Within(0.4));
            Assert.That(w.QueueMax, Is.AtMost(10));
            Honest(m);
        }

        [Test]
        public void ABattleRoyaleAtSlowFrames()
        {
            // 4 ticks an INPUT: the ahead stops at 10 - 5 - the jitter, so at 8 FPS (7.5 ticks a frame) the oldest tick
            // of a frame now and then comes late, never early
            foreach (double fps in new[] { 10.0, 8 })
            {
                var m = new SimMatch(78, 50, 40, 40, 5);
                m.Phone.FrameMs = 1000 / fps;
                m.Phone.FrameJitterMs = 20;
                m.RunUntil(23000);
                Window w = Look(m, 3000, 23000);
                Print("a battle royale at " + F(fps, "0") + " FPS, frames +-10 ms", m, w);
                Assert.That(m.Phone.Clock.PongsStale, Is.EqualTo(0));
                Assert.That(w.OnTimeShare, Is.AtLeast(fps >= 10 ? 0.999 : 0.98));
                Assert.That(w.QueueMax, Is.AtMost(10));
                Honest(m);
            }
        }

        [Test]
        public void APhoneThatSlowsInTheMatch()
        {
            // 60 FPS for 5 s, then 12, 9.5 or 8 (a hot phone, a heavy fight): before, 93 % on time at 12 FPS and 0.5 %
            // under 10. The first slow frame is a stall (nothing tells it from one yet); the frame estimate has them
            // within a second.
            foreach (double fps in new[] { 12.0, 9.5, 8 })
            {
                var m = new SimMatch(77, 2, 40, 40, 5);
                m.RunUntil(5000);
                m.Phone.FrameMs = 1000 / fps;
                m.Phone.FrameJitterMs = 0;
                m.RunUntil(25000);
                Window w = Look(m, 5000, 25000);
                Print("1v1 from 60 to " + F(fps, "0.#") + " FPS at 5 s", m, w);
                MatchClock c = m.Phone.Clock;
                Assert.That(c.PongsStale, Is.AtMost(1));
                Assert.That(c.Stalls, Is.AtMost(1));
                Assert.That(w.OnTimeShare, Is.AtLeast(0.99));
                Assert.That(Look(m, 7000, 25000).OnTimeShare, Is.AtLeast(0.999));
                Assert.That(w.QueueMax, Is.AtMost(10));
                Honest(m);
            }
        }

        [Test]
        public void SlowFramesAtTheStartThenSixty()
        {
            // the match starts on a phone still loading (9.5 FPS for 4 s), then 60: the ahead goes as the frames
            // shorten
            var m = new SimMatch(77, 2, 40, 40, 5);
            m.Phone.FrameMs = 1000 / 9.5;
            m.Phone.FrameJitterMs = 0;
            m.RunUntil(4000);
            m.Phone.FrameMs = 1000.0 / 60;
            m.Phone.FrameJitterMs = 2;
            m.RunUntil(23000);
            Window all = Look(m, 1000, 23000), sixty = Look(m, 6000, 23000);
            Print("1v1 at 9.5 FPS for 4 s, then 60", m, all);
            MatchClock c = m.Phone.Clock;
            Assert.That(c.PongsStale, Is.EqualTo(0));
            Assert.That(c.Runs, Is.EqualTo(1));
            Assert.That(c.Ahead, Is.EqualTo(0));
            Assert.That(all.OnTimeShare, Is.AtLeast(0.999));
            Assert.That(all.QueueMax, Is.AtMost(10));
            Assert.That(sixty.QueueMean, Is.EqualTo(2).Within(0.15));
            Honest(m);
        }

        [Test]
        public void FiveFramesASecondComeLateNeverEarly()
        {
            // The limit: a frame of 12 ticks has more than the window between late and the room's early mark (the ahead
            // stops at 10 - (input_batch + 1) - the jitter), and the oldest ticks of a frame come late, as the room's
            // own rules make them; never one early, never a kick.
            var m = new SimMatch(77, 2, 40, 40, 5);
            m.Phone.FrameMs = 200;
            m.RunUntil(23000);
            Window w = Look(m, 3000, 23000);
            Print("1v1 at 5 FPS", m, w);
            MatchClock c = m.Phone.Clock;
            Assert.That(c.Ahead, Is.EqualTo(c.AheadMost).Within(1e-9));
            Assert.That(w.OnTimeShare, Is.InRange(0.7, 0.95));
            Assert.That(w.QueueMax, Is.AtMost(10));
            Honest(m);
        }

        [Test]
        public void ARoomThatStallsWhileThePhoneIsSlow()
        {
            // as ARoomThatStallsAndSkipsTicksNeverKicksTheHonestPhone, on a phone at 10 and 8 FPS: the early rebase
            // goes on when the snapshot's clock reaches what the room holds, and the clock samples its ahead past that
            // (it went on at once, without the ahead, before: 83 % and 73 % on time in the 5 s after)
            foreach (double fps in new[] { 10.0, 8 })
            {
                var m = new SimMatch(9, 2, 40, 40, 10);
                m.Phone.FrameMs = 1000 / fps;
                m.Phone.FrameJitterMs = 20;
                m.Room.StallFrom = 20000;
                m.Room.StallUntil = 20400;
                m.RunUntil(40000);
                Window w = Look(m, 20000, 25000), after = Look(m, 25000, 40000);
                Print("1v1 at " + F(fps, "0") + " FPS, the room stood still 400 ms", m, w);
                MatchClock c = m.Phone.Clock;
                Assert.That(c.EarlyRebases, Is.AtLeast(1));
                Assert.That(m.Room.MostBadIn10s, Is.AtMost(40), "far from the 240 of KICK IMPOSSIBLE");
                Assert.That(m.Room.Kicks, Is.EqualTo(0));
                Assert.That(w.OnTimeShare, Is.AtLeast(0.98));
                Assert.That(after.OnTimeShare, Is.AtLeast(0.999));
                Assert.That(after.QueueMean, Is.EqualTo(c.QueueTarget).Within(0.4));
                Assert.That(after.QueueMax, Is.AtMost(10));
            }
        }

        [Test]
        public void EveryStartLandsInTheBand()
        {
            // the first PONG starts the run at tick_now + lead - D: on time from its first INPUT, the queue near 2 at
            // once
            int steps = 0, onTime = 0, snapshots = 0;
            long late = 0;
            double queue = 0;
            for (ulong seed = 13; seed < 33; seed++)
            {
                var m = new SimMatch(seed, 2, 40, 40, 10);
                m.RunUntil(4000);
                Window w = Look(m, 1000, 4000);
                steps += w.Steps;
                onTime += w.OnTime;
                Window q = Look(m, 1500, 2500);
                snapshots += q.Snapshots;
                queue += q.QueueSum;
                late += m.Room.Late;
                Honest(m);
            }
            TestContext.WriteLine("20 starts: on time " + F(100.0 * onTime / steps, "0.00") + " % of " + S(steps)
                + " steps from 1 s, late " + S(late) + ", queue " + F(queue / snapshots) + " in their second second");
            Assert.That(onTime, Is.EqualTo(steps));
            Assert.That(late, Is.EqualTo(0));
            Assert.That(queue / snapshots, Is.EqualTo(2).Within(0.3));
        }

        // --- stalls: no catch-up ---------------------------------------------------------------------------------------

        [Test]
        public void APausedAppSendsNoCatchUp()
        {
            var m = new SimMatch(5, 2, 40, 40, 10);
            m.Phone.PauseFrom = 20000;
            m.Phone.PauseUntil = 23000;
            m.RunUntil(30000);
            Print("1v1, the app paused 3 s", m, Look(m, 23000, 24000));
            Print("1v1, the app paused 3 s", m, Look(m, 24000, 30000));
            Assert.That(Look(m, 3000, 20000).OnTimeShare, Is.AtLeast(0.999));
            MatchClock c = m.Phone.Clock;
            Assert.That(c.Stalls, Is.EqualTo(1));
            Assert.That(c.SkippedTicks, Is.AtLeast(150), "3 s of ticks never sent");
            // After the pause: what was waiting to be sent (less than an INPUT; late, but its presses may count), then
            // the room's tick now plus the lead, not the seq after the last sent. No burst: the first frame sends at
            // most those two INPUTs.
            SimPhone p = m.Phone;
            int first = FirstSentFrom(p, 23000);
            long lastBefore = p.SentFirst[first - 1] + p.SentCount[first - 1] - 1;
            int run = first;
            if (p.SentFirst[run] == lastBefore + 1)
            {
                Assert.That(p.SentCount[run], Is.LessThan(c.InputBatch), "only what was waiting");
                run++;
            }
            Assert.That(p.SentFirst[run] - lastBefore, Is.AtLeast(150), "the ticks missed are not sent");
            int ticks = 0;
            for (int i = first; i < p.SentAt.Count && p.SentAt[i] == p.SentAt[first]; i++) ticks += p.SentCount[i];
            Assert.That(ticks, Is.AtMost(2 * c.InputBatch - 1), "the first frame after the pause");
            Assert.That(m.Room.Late, Is.AtMost(c.InputBatch), "only what was waiting before the pause comes late");
            Assert.That(Look(m, 24000, 30000).OnTimeShare, Is.AtLeast(0.999), "on time within a second");
            Assert.That(Look(m, 24000, 30000).QueueMean, Is.EqualTo(2).Within(0.2));
            Honest(m);
        }

        [Test]
        public void AFrozenLineReleasesLateTicksAndTheClockGoesOn()
        {
            var m = new SimMatch(6, 2, 40, 40, 10);
            m.RunUntil(20000);
            foreach (SimWay way in new[] { m.Phone.Socket.Up, m.Phone.Socket.Down })
            {
                way.FreezeFrom = 20000;
                way.FreezeUntil = 20500;
            }
            m.RunUntil(30000);
            Print("1v1, the line frozen 500 ms", m, Look(m, 20000, 21500));
            Window after = Look(m, 21500, 30000);
            Print("1v1, the line frozen 500 ms", m, after);
            Assert.That(after.OnTimeShare, Is.AtLeast(0.999), "on time within a second");
            Assert.That(after.QueueMean, Is.EqualTo(2).Within(0.2));
            Assert.That(m.Room.Late, Is.AtMost(40), "the frozen ticks, late (their presses kept)");
            Assert.That(m.Phone.Clock.LateJumps, Is.EqualTo(0));
            Honest(m);
        }

        [Test]
        public void AReconnectKeepsDAndIsOnTimeWithinASecond()
        {
            var m = new SimMatch(7, 2, 40, 40, 10);
            m.Phone.Drop(20000, 500);
            m.RunUntil(30000);
            Print("1v1, a reconnect after 500 ms", m, Look(m, 20000, 22000));
            Window after = Look(m, 22000, 30000);
            Print("1v1, a reconnect after 500 ms", m, after);
            SimRoom r = m.Room;
            MatchClock c = m.Phone.Clock;
            Assert.That(r.WelcomeD.Count, Is.EqualTo(2));
            Assert.That(r.WelcomeD[1], Is.EqualTo(r.WelcomeD[0]), "the reconnect's WELCOME gives the same D");
            Assert.That(c.D, Is.EqualTo(r.WelcomeD[0]));
            Assert.That(c.Welcomes, Is.EqualTo(2));
            Assert.That(r.Away, Is.GreaterThan(0), "the room stepped the player's seqs while it was away");
            int first = FirstSentFrom(m.Phone, 20000);
            Assert.That(m.Phone.SentFirst[first], Is.AtLeast(r.WelcomeNextSeq[1]), "the new socket starts at its next_seq or past it");
            Assert.That(after.OnTimeShare, Is.AtLeast(0.999));
            Assert.That(after.QueueMean, Is.EqualTo(2).Within(0.2));
            Assert.That(r.Late, Is.EqualTo(0));
            Honest(m);
        }

        [Test]
        public void TheRoundTripSteppingUpAndDown()
        {
            // 60 ms there and back, then 200 from 20 s, then 60 again from 40 s. Up: each tick arrives 4 ticks later
            // than before. The late jump is for a phone the room has passed by, and the 2 % band alone took a few
            // seconds (82 % on time from 21 to 25 s); the late bits with no queue take it on within a second (THE LATE
            // HOLD).
            var m = new SimMatch(8, 2, 30, 30, 10);
            m.RunUntil(20000);
            m.Phone.Socket.Up.BaseMs = m.Phone.Socket.Down.BaseMs = 100;
            m.RunUntil(40000);
            m.Phone.Socket.Up.BaseMs = m.Phone.Socket.Down.BaseMs = 30;
            m.RunUntil(60000);
            Print("1v1, 60 -> 200 ms", m, Look(m, 20000, 25000));
            Window up = Look(m, 25000, 40000);
            Print("1v1, 60 -> 200 ms", m, up);
            Print("1v1, 200 -> 60 ms", m, Look(m, 40000, 45000));
            Window down = Look(m, 45000, 60000);
            Print("1v1, 200 -> 60 ms", m, down);
            Assert.That(Look(m, 21000, 25000).OnTimeShare, Is.AtLeast(0.95), "on time from a second after the step up");
            Assert.That(m.Phone.Clock.LateHoldJumps, Is.InRange(1, 3), "the late hold, not the late jump");
            Assert.That(m.Phone.Clock.LateJumps, Is.EqualTo(0));
            Assert.That(up.OnTimeShare, Is.AtLeast(0.999), "on time 5 s after the step up");
            Assert.That(up.QueueMean, Is.EqualTo(2).Within(0.2));
            Assert.That(Look(m, 40000, 45000).OnTimeShare, Is.AtLeast(0.999), "a step down makes nothing late");
            Assert.That(down.QueueMean, Is.EqualTo(2).Within(0.2), "the queue back near 2 within 5 s");
            Assert.That(m.Phone.Clock.RttMs, Is.InRange(60, 120), "smoothed: a PONG every 2 s moves it 1/8 of the way");
            Honest(m);
        }

        /// The way up alone slows by 70 or 100 ms from 20 s (a radio's queue, a busier cell) and is back at 35 s, at 60
        /// and 30 FPS, seeds 1 to 3 (THE LATE HOLD). The room never steps every seq the phone sent, so the design's
        /// late jump never comes, and the band's 2 % alone left most ticks late for seconds (from 21 to 25 s: 84 % on
        /// time at 70 ms and 60 FPS, 40 % at 100 ms; NOTES finding 9). The late bits with no queue bring them back on
        /// time within a second (100 % at 70 ms, 97 % and more at 100), they stay on time while the way up is slow
        /// (99.8 % and more), none comes early, none twice, and the way back makes nothing late.
        [TestCase(60.0, 70.0, 0.98)]
        [TestCase(60.0, 100.0, 0.95)]
        [TestCase(30.0, 70.0, 0.98)]
        [TestCase(30.0, 100.0, 0.95)]
        public void AWayUpThatSlowsALittleIsOnTimeAgainWithinASecond(double fps, double slowerMs, double least)
        {
            for (ulong seed = 1; seed <= 3; seed++)
            {
                var m = new SimMatch(seed, 2, 40, 40, 10);
                m.Phone.FrameMs = 1000 / fps;
                m.Phone.FrameJitterMs = fps >= 60 ? 2 : 20;
                m.RunUntil(20000);
                m.Phone.BaseUpMs = m.Phone.Socket.Up.BaseMs = 40 + slowerMs;
                m.RunUntil(35000);
                m.Phone.BaseUpMs = m.Phone.Socket.Up.BaseMs = 40;
                m.RunUntil(45000);
                string name = "1v1 at " + F(fps, "0") + " FPS, the way up " + F(slowerMs, "0")
                    + " ms slower from 20 s to 35 s, seed " + S((long)seed);
                Window step = Look(m, 20000, 21000), after = Look(m, 21000, 25000), back = Look(m, 35000, 45000);
                Print(name, m, step);
                Print(name, m, after);
                Print(name, m, back);
                MatchClock c = m.Phone.Clock;
                Assert.That(c.LateHoldJumps, Is.AtLeast(1), name + ": the late hold");
                Assert.That(c.LateJumps, Is.EqualTo(0), name + ": the room never stepped every seq sent");
                Assert.That(after.OnTimeShare, Is.AtLeast(least), name + ": on time from a second after the step");
                Assert.That(Look(m, 25000, 35000).OnTimeShare, Is.AtLeast(0.995),
                    name + ": on time while the way up stays slow");
                Assert.That(back.OnTimeShare, Is.AtLeast(0.999), name + ": the way back makes nothing late");
                Honest(m);
            }
        }

        [Test]
        public void ARoomThatStallsAndSkipsTicksNeverKicksTheHonestPhone()
        {
            // The room stands still 400 ms (a collection, a noisy neighbour): its loop steps 6 ticks and skips the
            // rest, and its clock then runs that much behind. The phone's ticks are early until byte 9 says so, and
            // its tick_now is off until two PONGs agree on the room's new clock.
            var m = new SimMatch(9, 2, 40, 40, 10);
            m.Room.StallFrom = 20000;
            m.Room.StallUntil = 20400;
            m.RunUntil(40000);
            Print("1v1, the room stood still 400 ms", m, Look(m, 20000, 25000));
            Window after = Look(m, 25000, 40000);
            Print("1v1, the room stood still 400 ms", m, after);
            MatchClock c = m.Phone.Clock;
            Assert.That(m.Room.SkippedTicks, Is.AtLeast(15));
            Assert.That(c.EarlyRebases, Is.AtLeast(1));
            Assert.That(c.ClockResets, Is.EqualTo(1), "the room's clock moved once");
            Assert.That(m.Room.MostBadIn10s, Is.AtMost(40), "far from the 240 of KICK IMPOSSIBLE");
            Assert.That(m.Room.Kicks, Is.EqualTo(0));
            Assert.That(Look(m, 20000, 25000).OnTimeShare, Is.AtLeast(0.98));
            Assert.That(after.OnTimeShare, Is.AtLeast(0.999));
            Assert.That(after.QueueMean, Is.EqualTo(2).Within(0.2));
            Assert.That(after.TickErrorMax, Is.AtMost(1.0), "tick_now follows the room's new clock");
        }

        [Test]
        public void ARoomThatStandsStillTwiceIsFollowedAtOnceBothTimes()
        {
            // The second time comes before the room has stepped past the newest tick the phone sent in the first: the
            // early bit tells of this run's ticks, and not only of those of the run the first early rebase replaced
            // (THE LINE AT ITS BEST). 12 matches each: the room stands still 400 to 1700 ms, 100 to 1000 ms apart.
            double[] stands = { 400, 700, 1000, 1700 }, moves = { 100, 300, 1000 };
            foreach ((double wayMs, double fps) in new[] { (40.0, 60.0), (40.0, 12.0), (100.0, 30.0), (200.0, 60.0) })
            {
                string name = "the room stood still twice, " + F(2 * wayMs, "0") + " ms there and back, " + F(fps, "0") + " FPS";
                double sum = 0, worst = 1;
                for (int k = 0; k < 12; k++)
                {
                    var m = new SimMatch((ulong)(300 + k), 2, wayMs, wayMs, 5);
                    m.Phone.FrameMs = 1000 / fps;
                    double at = 12000 + k * 13.7;
                    for (int i = 0; i < 2; i++, at += stands[k % 4] + moves[k % 3])
                    {
                        m.RunUntil(at - 10);
                        m.Room.StallFrom = at;
                        m.Room.StallUntil = at + stands[k % 4];
                    }
                    // from a round trip and three frames after the second standstill's end on
                    double from = at - moves[k % 3] + 2 * wayMs + 3000 / fps + 45;
                    m.RunUntil(from + 1500);
                    double share = Look(m, from, from + 1000).OnTimeShare;
                    sum += share / 12;
                    worst = Math.Min(worst, share);
                    Assert.That(m.Room.Duplicate, Is.EqualTo(0), name + ": no tick twice");
                    Assert.That(m.Room.Kicks, Is.EqualTo(0), name);
                }
                TestContext.WriteLine(name + ": on time in the second after it " + F(100 * sum, "0.0") + " %, at worst " + F(100 * worst, "0.0") + " %");
                Assert.That(sum, Is.AtLeast(0.95), name);
            }
        }

        [Test]
        public void TheLinesJitterIsTheContractsLimit()
        {
            // The design keeps the room's queue near 2 whatever the line, so an INPUT that waits on the way longer than
            // the 2 ticks the lead keeps (and the half tick) comes late. Each way 150 ms + up to 80 (uniform): 97 % on
            // time; + up to 150: 84 %. Recorded, not changed here: a queue that followed the line's jitter would buy
            // those ticks with the player's input delay on every line, the room's and the design's call (matchsrv).
            // Never early, never near KICK IMPOSSIBLE. Nor does the late hold follow the jitter: a run of late bits
            // with no queue in between is rare on it (at most 2 jumps in the minute; THE LATE HOLD).
            foreach ((double jitterMs, double least) in new[] { (80.0, 0.96), (150.0, 0.82) })
            {
                var m = new SimMatch(79, 2, 150, 150, jitterMs);
                m.RunUntil(65000);
                Window w = Look(m, 5000, 65000);
                Print("1v1, each way 150 ms + up to " + F(jitterMs, "0"), m, w);
                Assert.That(w.OnTimeShare, Is.AtLeast(least));
                Assert.That(w.QueueMean, Is.EqualTo(2).Within(0.15));
                Assert.That(m.Phone.Clock.LateHoldJumps, Is.AtMost(2), "the late hold does not follow the jitter");
                Honest(m);
            }
        }

        // --- a line that stalls one way or both ---------------------------------------------------------------------

        /// The ways of the line that stall: up (the phone's INPUTs and PINGs wait), down (the room's snapshots and
        /// PONGs wait), or both; for 0.5, 2, 5, 9.5 and 15 s.
        static IEnumerable<TestCaseData> LineStalls()
        {
            foreach (string way in new[] { "up", "down", "both" })
                foreach (double seconds in new[] { 0.5, 2, 5, 9.5, 15 })
                    yield return new TestCaseData(way, seconds);
        }

        /// The ticks the phone sent in each whole second of [from, to): the fewest and the most.
        static void TicksASecond(SimPhone p, double from, double to, out long least, out long most)
        {
            least = long.MaxValue;
            most = 0;
            for (double t = from; t + 1000 <= to; t += 1000)
            {
                long n = 0;
                for (int i = 0; i < p.SentAt.Count; i++)
                    if (p.SentAt[i] >= t && p.SentAt[i] < t + 1000) n += p.SentCount[i];
                least = Math.Min(least, n);
                most = Math.Max(most, n);
            }
        }

        static void PrintStall(string name, SimMatch m, double until)
        {
            Print(name, m, Look(m, until - 1000, until + 1000));
            Print(name, m, Look(m, until + 1000, until + 12000));
            TicksASecond(m.Phone, until + 1000, until + 12000, out long least, out long most);
            SimPhone p = m.Phone;
            MatchClock c = p.Clock;
            TestContext.WriteLine(name + ": ticks sent a second from 1 s after the line came back " + S(least) + " .. " + S(most)
                + ", sockets the phone cut " + S(p.Cuts) + ", KICK IDLE read " + S(p.KicksRead) + ", WELCOMEs " + S(m.Room.Welcomes)
                + " | clock: PONGs held " + S(c.PongsHeld) + ", holds " + S(c.Holds) + ", lowest round trip " + F(c.RttLowMs, "0.0") + " ms");
        }

        /// The line stalls one way or both from 20 s, then lets everything through at once. The phone goes on at the
        /// room's pace: it sends no tick early, its ticks are on time again within a second of the line coming back,
        /// and it sends them at 60 a second (2 % either way, an INPUT more or less in a second); D stays the room's
        /// through every new socket (the phone cuts a socket the room is silent on for 5 s, and the room closes one it
        /// hears nothing on for 10 s: each time a new one with the same ticket).
        [TestCaseSource(nameof(LineStalls))]
        public void AStalledLineKeepsTheRoomsPace(string way, double seconds)
        {
            const double from = 20000;
            double until = from + seconds * 1000;
            var m = new SimMatch(21, 2, 40, 40, 10);
            m.Phone.Freeze(way != "down", way != "up", from, until);
            m.RunUntil(until + 12000);
            string name = "1v1, the line's way " + way + " stalled " + F(seconds, "0.#") + " s";
            PrintStall(name, m, until);
            Assert.That(m.Room.Early, Is.EqualTo(0), "early ticks");
            Window back = Look(m, until + 1000, until + 12000);
            Assert.That(back.OnTimeShare, Is.AtLeast(0.999), "on time from a second after the line came back");
            TicksASecond(m.Phone, until + 1000, until + 12000, out long least, out long most);
            Assert.That(least, Is.AtLeast(56), "ticks sent a second");
            Assert.That(most, Is.AtMost(64), "ticks sent a second");
            Assert.That(m.Room.WelcomeD, Is.All.EqualTo(m.Room.WelcomeD[0]), "every WELCOME gives the same D");
            Assert.That(Look(m, 3000, from).OnTimeShare, Is.AtLeast(0.999));
            Honest(m);
        }

        /// The line stalls just as the WELCOME was read: the socket's first PONGs wait on it. The run starts with the
        /// first PONG that measures the line, at the room's pace.
        [TestCase("up", 2.0)]
        [TestCase("up", 9.5)]
        [TestCase("down", 2.0)]
        [TestCase("both", 2.0)]
        public void ALineThatStallsAtTheStartKeepsTheRoomsPace(string way, double seconds)
        {
            var m = new SimMatch(22, 2, 40, 40, 10);
            while (m.Phone.Welcomes == 0) m.RunUntil(m.Loop.Now + 1);
            double from = m.Loop.Now, until = from + seconds * 1000;
            m.Phone.Freeze(way != "down", way != "up", from, until);
            m.RunUntil(until + 12000);
            string name = "1v1, the line's way " + way + " stalled " + F(seconds, "0.#") + " s from the WELCOME";
            PrintStall(name, m, until);
            Assert.That(m.Room.Early, Is.EqualTo(0), "early ticks");
            Assert.That(Look(m, until + 1000, until + 12000).OnTimeShare, Is.AtLeast(0.999), "on time from a second after the line came back");
            TicksASecond(m.Phone, until + 1000, until + 12000, out long least, out long most);
            Assert.That(least, Is.AtLeast(56), "ticks sent a second");
            Assert.That(most, Is.AtMost(64), "ticks sent a second");
            Honest(m);
        }

        /// The way up alone holds on an 8 FPS phone, whose newest ticks reach the room near the window's end already
        /// (THE FRAME'S SWING): byte 9 reads an empty queue all through the hold. Found late by its PINGs alone, the
        /// band had run the clock 2 % fast meanwhile, and on these seeds one or two ticks came early as the hold let go;
        /// the snapshots that show none of the run's ticks hold it at the room's pace (A LINE THAT HOLDS).
        [TestCase(118UL, 3.0)]
        [TestCase(169UL, 2.0)]
        [TestCase(186UL, 5.0)]
        public void ASlowPhonesWayUpThatHoldsSendsNothingEarly(ulong seed, double seconds)
        {
            var m = new SimMatch(seed, 2, 40, 40, 10);
            m.Phone.FrameMs = 1000 / 8.0;
            m.Phone.FrameJitterMs = 20;
            double from = 15000 + seed % 17 * 37, until = from + seconds * 1000;
            m.Phone.Freeze(true, false, from, until);
            m.RunUntil(until + 12000);
            PrintStall("1v1 at 8 FPS, the line's way up stalled " + F(seconds, "0.#") + " s", m, until);
            Assert.That(m.Phone.Clock.Holds, Is.AtLeast(1));
            Assert.That(Look(m, until + 1000, until + 12000).OnTimeShare, Is.AtLeast(0.99), "on time from a second after");
            Honest(m);
        }

        /// The way up slows down and then drains (a router's queue filling behind an upload, THE LINE AT ITS BEST): from
        /// 10 s its delay climbs from 40 ms to upMs over 3 s, stays there 5 or 10 s, and comes back to 40 ms within 0,
        /// 1 or 2 s, seeds 1 to 3 each. No tick comes early, none twice, nowhere near KICK IMPOSSIBLE (before, at 600 ms
        /// and 60 FPS: 288 to 365 early, and kicks), and from 5 s after the line is back the ticks are on time again.
        [TestCase(60.0, 450.0)]
        [TestCase(60.0, 600.0, Category = "NotOnThePhone")]   // (repeats: the app's other tests run its code)
        [TestCase(60.0, 1000.0, Category = "NotOnThePhone")]
        [TestCase(30.0, 450.0, Category = "NotOnThePhone")]
        [TestCase(30.0, 600.0, Category = "NotOnThePhone")]
        [TestCase(30.0, 1000.0, Category = "NotOnThePhone")]
        [TestCase(10.0, 450.0, Category = "NotOnThePhone")]
        [TestCase(10.0, 600.0)]
        [TestCase(10.0, 1000.0, Category = "NotOnThePhone")]
        public void AnUplinkThatSlowsAndThenDrainsSendsNothingEarly(double fps, double upMs)
        {
            foreach (double holdS in new[] { 5.0, 10.0 })
            {
                foreach (double drainS in new[] { 0.0, 1.0, 2.0 })
                {
                    for (ulong seed = 1; seed <= 3; seed++)
                    {
                        var m = new SimMatch(seed, 2, 40, 40, 10);
                        m.Phone.FrameMs = 1000 / fps;
                        m.Phone.FrameJitterMs = fps >= 60 ? 2 : 20;
                        double back = SlowUplink(m, upMs, 3000, holdS * 1000, drainS * 1000);
                        m.RunUntil(back + 15000);
                        string name = "1v1 at " + F(fps, "0") + " FPS, the way up " + F(upMs, "0") + " ms for " + F(holdS, "0")
                            + " s, back within " + F(drainS, "0") + " s, seed " + S((long)seed);
                        Window after = Look(m, back + 5000, back + 15000);
                        Print(name, m, after);
                        MatchClock c = m.Phone.Clock;
                        TestContext.WriteLine(name + ": late " + S(m.Room.Late) + ", early rebases " + S(c.EarlyRebases)
                            + ", frames held by the line at its best " + S(c.BestLineHolds) + ", its round trip " + F(c.RttBestMs, "0.0") + " ms");
                        Honest(m);
                        if (fps >= 60) Assert.That(after.OnTimeShare, Is.AtLeast(0.999), name + ": on time from 5 s after the line is back");
                        else if (fps >= 30) Assert.That(after.OnTimeShare, Is.AtLeast(0.98), name + ": on time from 5 s after the line is back");
                    }
                }
            }
        }

        /// The way up slows down for longer than the line at its best is remembered (40 s at 600 or 1000 ms, THE LINE AT
        /// ITS BEST: 16 round trips, about 30 s) and then drains within 0 or 1 s. By then the slow line is the line's own
        /// and the clock goes by it, so the ticks on it as it drains come early, once: one early rebase, after which no
        /// rebase and no tick goes past the room again (before: a burst after every rebase, which went by the slow round
        /// trip, up to 420 ticks early and KICK IMPOSSIBLE). Far from the kick, and at 60 FPS on time again from 5 s after
        /// the line is back.
        [TestCase(60.0)]
        [TestCase(10.0)]
        public void AnUplinkSlowLongerThanItsBestIsRememberedDrainsInOneBurst(double fps)
        {
            foreach (double upMs in new[] { 600.0, 1000.0 })
            {
                foreach (double drainS in new[] { 0.0, 1.0 })
                {
                    for (ulong seed = 1; seed <= 3; seed++)
                    {
                        var m = new SimMatch(seed, 2, 40, 40, 10);
                        m.Phone.FrameMs = 1000 / fps;
                        m.Phone.FrameJitterMs = fps >= 60 ? 2 : 20;
                        double back = SlowUplink(m, upMs, 3000, 40000, drainS * 1000);
                        m.RunUntil(back + 15000);
                        string name = "1v1 at " + F(fps, "0") + " FPS, the way up " + F(upMs, "0") + " ms for 40 s, back within "
                            + F(drainS, "0") + " s, seed " + S((long)seed);
                        Window after = Look(m, back + 5000, back + 15000);
                        Print(name, m, after);
                        MatchClock c = m.Phone.Clock;
                        TestContext.WriteLine(name + ": early " + S(m.Room.Early) + ", twice " + S(m.Room.Duplicate) + ", early rebases "
                            + S(c.EarlyRebases) + ", early bits of the run before " + S(c.EarlyBitsOfTheRunBefore) + ", the line at its best "
                            + F(c.RttBestMs, "0.0") + " ms");
                        Assert.That(c.EarlyRebases, Is.AtMost(2), name + ": one burst, one rebase");
                        Assert.That(m.Room.Early, Is.AtMost(30), name + ": the ticks on the line as it drained");
                        Assert.That(m.Room.Duplicate, Is.AtMost(2), name);
                        Assert.That(m.Room.MostBadIn10s, Is.AtMost(40), name + ": far from KICK IMPOSSIBLE");
                        Assert.That(m.Room.Kicks, Is.EqualTo(0));
                        Assert.That(c.DMismatches, Is.EqualTo(0));
                        Assert.That(c.PongsRefused, Is.EqualTo(0));
                        if (fps >= 60) Assert.That(after.OnTimeShare, Is.AtLeast(0.999), name + ": on time from 5 s after the line is back");
                    }
                }
            }
        }

        /// The line turns slower at 20 s and stays so for 45 s (a busier cell, an upload behind the same router), the way up
        /// alone or both ways, in a 1v1 and in a 50-player room (INPUTs of 4 ticks); then it is itself again at once
        /// (seeds 1 to 3; A LINE THAT STAYS SLOWER). The ticks are in time again within a few seconds and stay so, and
        /// what comes early as the line is itself again is one burst, far from KICK IMPOSSIBLE. (Before, the line at its
        /// best held the clock where no tick came in time for 33 to 45 s: all that while the room moved the player by the
        /// last stick and look that had.)
        [TestCase(2, 60.0, 160.0, 0.0, 3.5)]
        [TestCase(2, 60.0, 200.0, 0.0, 3.5)]
        [TestCase(2, 60.0, 300.0, 0.0, 4.0)]
        [TestCase(2, 60.0, 400.0, 0.0, 17.0)]
        [TestCase(2, 60.0, 200.0, 200.0, 4.0)]
        [TestCase(2, 60.0, 300.0, 300.0, 5.0)]
        [TestCase(2, 30.0, 200.0, 0.0, 3.5)]
        [TestCase(2, 10.0, 200.0, 0.0, 4.5)]
        [TestCase(50, 60.0, 130.0, 0.0, 3.5)]
        [TestCase(50, 60.0, 200.0, 0.0, 3.5)]
        [TestCase(50, 30.0, 200.0, 200.0, 4.5)]
        public void ALineThatStaysSlowerIsOnTimeAgainWithinSeconds(int players, double fps, double upMs, double downMs, double withinS)
        {
            for (ulong seed = 1; seed <= 3; seed++)
            {
                var m = new SimMatch(seed, players, 40, 40, 10);
                m.Phone.FrameMs = 1000 / fps;
                m.Phone.FrameJitterMs = fps >= 60 ? 2 : 20;
                SlowerBy(m, 20000, upMs, downMs);
                SlowerBy(m, 65000, 0, 0);
                m.RunUntil(80000);
                string name = S(players) + " players at " + F(fps, "0") + " FPS, the line " + F(upMs, "0") + "/" + F(downMs, "0")
                    + " ms slower from 20 s to 65 s, seed " + S((long)seed);
                Window slower = Look(m, 20000 + withinS * 1000, 65000), back = Look(m, 67000, 80000);
                Print(name, m, Look(m, 20000, 20000 + withinS * 1000));
                Print(name, m, slower);
                Print(name, m, back);
                MatchClock c = m.Phone.Clock;
                double least = fps >= 30 ? 0.99 : 0.95;
                Assert.That(slower.OnTimeShare, Is.AtLeast(least), name + ": on time again, and on");
                Assert.That(c.SlowerLines, Is.AtLeast(1), name);
                Assert.That(back.OnTimeShare, Is.AtLeast(fps >= 30 ? 0.99 : 0.9), name + ": on time once the line is itself again");
                Assert.That(back.QueueMean, Is.EqualTo(c.QueueTarget).Within(1), name + ": with the queue back near where it is steered");
                Assert.That(m.Room.Early, Is.AtMost(26), name + ": one burst");
                Assert.That(m.Room.MostBadIn10s, Is.AtMost(30), name + ": far from KICK IMPOSSIBLE");
                Assert.That(m.Room.Kicks, Is.EqualTo(0));
                Assert.That(c.DMismatches, Is.EqualTo(0));
                Assert.That(c.PongsRefused, Is.EqualTo(0));
            }
        }

        /// The line is itself again just as the clock goes on to the slower one, or at any moment round it: the way up
        /// slower from 10 s for 2 to 4 s, every 100 ms of it (A LINE THAT STAYS SLOWER). The room's early bit then comes
        /// in snapshots from before the new run's first seq, and is the new run's all the same: taken for the run before's,
        /// it would leave the clock where every tick comes early until the room's clock has come up to it.
        [TestCase(2, 60.0, 300.0)]
        [TestCase(2, 10.0, 200.0)]
        [TestCase(50, 60.0, 300.0)]
        public void ALineItselfAgainAsTheClockGoesOnToTheSlowerOneSendsLittleEarly(int players, double fps, double slowerMs)
        {
            int went = 0;
            long most = 0;
            for (double forMs = 2000; forMs <= 4000; forMs += 100)
            {
                for (ulong seed = 1; seed <= 2; seed++)
                {
                    var m = new SimMatch(seed, players, 40, 40, 10);
                    m.Phone.FrameMs = 1000 / fps;
                    m.Phone.FrameJitterMs = fps >= 60 ? 2 : 20;
                    SlowerBy(m, 10000, slowerMs, 0);
                    SlowerBy(m, 10000 + forMs, 0, 0);
                    m.RunUntil(10000 + forMs + 8000);
                    string name = S(players) + " players at " + F(fps, "0") + " FPS, the way up " + F(slowerMs, "0")
                        + " ms slower for " + F(forMs, "0") + " ms, seed " + S((long)seed);
                    MatchClock c = m.Phone.Clock;
                    if (c.SlowerLines > 0) went++;
                    most = Math.Max(most, m.Room.Early);
                    Assert.That(m.Room.Early, Is.AtMost(24), name);
                    Assert.That(m.Room.MostBadIn10s, Is.AtMost(26), name + ": far from KICK IMPOSSIBLE");
                    Assert.That(Look(m, 10000 + forMs + 3000, 10000 + forMs + 8000).OnTimeShare, Is.AtLeast(fps >= 30 ? 0.99 : 0.9), name + ": on time again");
                }
            }
            TestContext.WriteLine(S(players) + " players at " + F(fps, "0") + " FPS: went on to the slower line in " + S(went) + " of 42 matches, at most " + S(most) + " early");
            Assert.That(went, Is.AtLeast(15), "the clock went on to the slower line in enough of them");
        }

        /// The way up swings between its own 40 ms and 200 or 340, every 3, 5 or 8 s, for a minute and a half: at each slow
        /// phase the clock may go on to the slower line, and each time the line is itself again some ticks come early (A
        /// LINE THAT STAYS SLOWER). Never near KICK IMPOSSIBLE (240 in 10 s; a room may be set to 60), and the longer the
        /// phases the more is in time (5 s and more: 65 % and up; 46 to 60 % before, only the ticks of the fast phases).
        [TestCase(2, 60.0)]
        [TestCase(2, 10.0)]
        [TestCase(50, 60.0)]
        public void ALineThatSwingsIsNeverNearTheKick(int players, double fps)
        {
            foreach (double slowerMs in new[] { 160.0, 300.0 })
            {
                foreach (double everyMs in new[] { 3000.0, 5000.0, 8000.0 })
                {
                    var m = new SimMatch(1, players, 40, 40, 10);
                    m.Phone.FrameMs = 1000 / fps;
                    m.Phone.FrameJitterMs = fps >= 60 ? 2 : 20;
                    int n = 0;
                    for (double at = 10000; at < 90000; at += everyMs) SlowerBy(m, at, n++ % 2 == 0 ? slowerMs : 0, 0);
                    m.RunUntil(90000);
                    string name = S(players) + " players at " + F(fps, "0") + " FPS, the way up " + F(slowerMs, "0")
                        + " ms slower every other " + F(everyMs / 1000, "0") + " s";
                    Window w = Look(m, 10000, 90000);
                    Print(name, m, w);
                    Assert.That(m.Room.MostBadIn10s, Is.AtMost(48), name);
                    Assert.That(m.Room.Kicks, Is.EqualTo(0));
                    if (fps >= 60 && everyMs >= 5000) Assert.That(w.OnTimeShare, Is.AtLeast(0.62), name);
                }
            }
        }

        // From `at` on the line is this much slower than the match's (on the phone's socket and on any it makes).
        static void SlowerBy(SimMatch m, double at, double upMs, double downMs)
        {
            double up = m.Phone.BaseUpMs + upMs, down = m.Phone.BaseDownMs + downMs;
            m.Loop.At(at, () =>
            {
                m.Phone.BaseUpMs = up;
                m.Phone.BaseDownMs = down;
                if (m.Phone.Socket == null) return;
                m.Phone.Socket.Up.BaseMs = up;
                m.Phone.Socket.Down.BaseMs = down;
            });
        }

        // The way up's delay: 40 ms, then from 10 s up to upMs over rampMs, upMs for holdMs, back to 40 within drainMs
        // (on the phone's socket and on any it makes). When it is back.
        static double SlowUplink(SimMatch m, double upMs, double rampMs, double holdMs, double drainMs)
        {
            double t0 = 10000, t1 = t0 + rampMs, t2 = t1 + holdMs, t3 = t2 + drainMs;
            for (double t = t0; t <= t3 + 1; t += 10)
            {
                double v;
                if (t < t1) v = 40 + (upMs - 40) * (t - t0) / rampMs;
                else if (t < t2) v = upMs;
                else if (t3 > t2) v = upMs - (upMs - 40) * Math.Min(1, (t - t2) / (t3 - t2));
                else v = 40;
                m.Loop.At(t, () =>
                {
                    m.Phone.BaseUpMs = v;
                    if (m.Phone.Socket != null) m.Phone.Socket.Up.BaseMs = v;
                });
            }
            return t3;
        }

        [Test]
        public void ThePhonesClockPassing32BitsOfMsChangesNothing()
        {
            // phone_time is the phone's clock kept to 32 bits: here it wraps 10 s into the match
            var wrap = new SimMatch(13, 2, 40, 40, 10, 0, 4294967296.0 - 10000);
            wrap.RunUntil(60000);
            var plain = new SimMatch(13, 2, 40, 40, 10);
            plain.RunUntil(60000);
            Window w = Look(wrap, 3000, 60000), p = Look(plain, 3000, 60000);
            Print("1v1, phone_time wrapping at 10 s", wrap, w);
            Assert.That(wrap.Phone.Clock.PongsRefused, Is.EqualTo(0));
            Assert.That(wrap.Phone.Clock.Pongs, Is.EqualTo(plain.Phone.Clock.Pongs));
            Assert.That(w.OnTimeShare, Is.AtLeast(0.999));
            Assert.That(w.QueueMean, Is.EqualTo(p.QueueMean).Within(0.05));
            Honest(wrap);
        }
    }
}
