// unet lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Match/MatchInputSimTests.cs. STEP 1e in whole matches: the
// phone's MatchClock and MatchInputPacker, run as the session will run them, against the simulated room of MatchRoomSim
// (room.js's TIMING and its _take, lane/matchsrv at 6991dec), a player pressing a button about every 300 ms. On a good
// line every press is stepped exactly once, on the tick it was sampled on, at 30, 60 and 120 FPS and 2, 4 or 8 ticks an
// INPUT, and at 12 down to 8 FPS with frames +-10 ms. On a bad one (jitter, lost segments, a frozen line, a paused app,
// a room that stalls, a reconnect) every press is accounted for: stepped once, or lost only where the room's rules lose
// it (a tick more than 30 late, an early tick, two of one button in one late burst, a socket that went with its queue),
// never twice. For every seq the room has on time it steps the tick the phone packed for it: the stick, the look
// wrapped as the design says, the pitch kept to its limits, the held buttons; it never counts a tick as impossible.
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Net.Protocol.Tests.Match
{
    [Category("Golden")]
    public class MatchInputSimTests
    {
        const double PressEveryMs = 300;
        const double YawStep = 2 * Math.PI / 65536;
        const double PitchStep = Math.PI / 2 / 32767;

        static string S(long v) => v.ToString(CultureInfo.InvariantCulture);

        static string F(double v, string format = "0.0") => v.ToString(format, CultureInfo.InvariantCulture);

        /// The player presses about every `pressEveryMs` from 2 s until 3 s before the end; `at20s` happens at 20 s (a
        /// fault on the socket open then). Played to `ms`.
        static SimMatch Play(SimMatch m, double ms = 40000, Action<SimMatch> at20s = null, double pressEveryMs = PressEveryMs)
        {
            m.Phone.PressEveryMs = pressEveryMs;
            m.Phone.PressFrom = 2000;
            m.Phone.PressUntil = ms - 3000;
            if (at20s != null)
            {
                m.RunUntil(20000);
                at20s(m);
            }
            m.RunUntil(ms);
            return m;
        }

        /// Presses made from `from` until `to` (sim ms): the most a fault then may lose.
        static int MadeBetween(SimMatch m, double from, double to)
        {
            int n = 0;
            foreach (double t in m.Phone.PressAt)
                if (t >= from && t < to) n++;
            return n;
        }

        /// The share of the room's steps from `from` on whose input was there on time.
        static double OnTimeFrom(SimMatch m, double from)
        {
            SimRoom r = m.Room;
            int steps = 0, onTime = 0;
            for (int i = 0; i < r.StepAt.Count; i++)
            {
                if (r.StepAt[i] < from) continue;
                steps++;
                if (r.StepOnTime[i]) onTime++;
            }
            return onTime / (double)steps;
        }

        static int WaitingPresses(MatchInputPacker k)
        {
            int n = k.TapWaiting ? 1 : 0;
            foreach (ushort b in SimPhone.PressKinds) n += k.PressesWaiting(b);
            return n;
        }

        /// Where every press went, each in exactly one place: the phone's (sent, dropped while no input clock ran or
        /// with a socket's waiting ticks, too many of one button at once), the way's (its socket went), the room's
        /// (stepped, merged, lost by its rules). No more steps with a button than presses of it. Gives the presses
        /// made and the ones stepped.
        static (long made, long stepped) Account(string name, SimMatch m)
        {
            SimPhone p = m.Phone;
            MatchInputPacker k = p.Packer;
            SimRoom r = m.Room;
            long made = p.PressesMadeInAll;
            Assert.That(k.PressesMade, Is.EqualTo(made), name + ": the packer heard of every press");
            Assert.That(k.TapsMerged, Is.EqualTo(0), name + ": no FIRE taps here");
            Assert.That(k.PressesSent + k.PressesDropped + k.PressesOverflow + WaitingPresses(k) + k.PressesOnWaitingTicks,
                Is.EqualTo(made), name + ": the phone's presses");
            Assert.That(p.PressesSent, Is.EqualTo(k.PressesSent), name + ": the presses on the INPUTs that went");
            Assert.That(r.PressesIn + r.PressesClosed, Is.EqualTo(p.PressesSent), name + ": every INPUT came, or its socket went");
            long stepped = r.PressesOwn + r.PressesFromLate;
            Assert.That(stepped + r.PressesMerged + r.PressesLateLost + r.PressesEarly + r.PressesDuplicate + r.PressesGone
                + r.PressesQueued + r.PressesPending, Is.EqualTo(r.PressesIn), name + ": the room's presses");
            long byKind = 0;
            foreach (ushort b in SimPhone.PressKinds)
            {
                long made1 = p.PressesMade[SimRoom.BitOf(b)];
                Assert.That(r.PressesStepped(b), Is.LessThanOrEqualTo(made1), name + ": button " + S(b) + " stepped no more often than pressed");
                byKind += r.PressesStepped(b);
            }
            Assert.That(byKind, Is.EqualTo(stepped));
            Assert.That(r.Impossible, Is.EqualTo(0), name + ": no tick the room counts as impossible");
            Assert.That(r.Kicks, Is.EqualTo(0));
            TestContext.WriteLine(name + ": " + S(made) + " presses: " + S(r.PressesOwn) + " stepped on their tick, "
                + S(r.PressesFromLate) + " from a late one | lost: phone " + S(k.PressesDropped) + " dropped, " + S(k.PressesOverflow)
                + " too many; on the way " + S(r.PressesClosed) + "; room " + S(r.PressesMerged) + " merged, " + S(r.PressesLateLost)
                + " too late, " + S(r.PressesEarly) + " early, " + S(r.PressesDuplicate) + " duplicate, " + S(r.PressesGone)
                + " gone with the socket; carried to a later tick " + S(k.PressesCarried) + " | ticks: " + S(k.TicksSent) + " sent in " + S(k.InputsSent) + " INPUTs (" + S(k.ShortInputs)
                + " short), " + S(k.TicksDropped) + " dropped, " + S(k.TicksMissed) + " missed, " + S(k.TicksCleaned)
                + " cleaned, " + S(p.PackedAgain) + " packed again | room: late " + S(r.Late) + ", early " + S(r.Early)
                + ", duplicate " + S(r.Duplicate) + ", missing " + S(r.Missing));
            return (made, stepped);
        }

        /// For every seq the room had on time: the tick it took is the one the phone packed for that seq (its presses
        /// too unless the seq was packed again), its look within half a step of the sample's, wrapped, its pitch the
        /// sample's kept to its limits, its stick the sample's, its held buttons stepped as sampled. Gives the steps
        /// looked at.
        static int SameTicks(string name, SimMatch m)
        {
            SimRoom r = m.Room;
            SimPhone p = m.Phone;
            int n = 0, bad = 0;
            string first = null;
            void Bad(string what)
            {
                bad++;
                if (first == null) first = what;
            }

            for (int i = 0; i < r.StepSeq.Count; i++)
            {
                if (!r.StepOnTime[i]) continue;
                long seq = r.StepSeq[i];
                n++;
                if (!p.Packed.TryGetValue(seq, out MatchInputTick packed))
                {
                    Bad("seq " + S(seq) + " stepped, never packed");
                    continue;
                }
                MatchInputTick got = r.StepTick[i];
                MatchInputSample s = p.Sampled[seq];
                MatchInputTick a = got, b = packed;
                a.Buttons &= unchecked((ushort)~MatchButtons.Presses);
                b.Buttons &= unchecked((ushort)~MatchButtons.Presses);
                if (!a.Equals(b)) Bad("seq " + S(seq) + ": stepped " + got + ", packed " + packed);
                MatchStepInput read = MatchInputLimits.Read(got);
                double pitch = s.Pitch < MatchProtocol.PitchMin ? MatchProtocol.PitchMin : s.Pitch > MatchProtocol.PitchMax ? MatchProtocol.PitchMax : s.Pitch;
                if (read.Impossible) Bad("seq " + S(seq) + ": impossible");
                if (Math.Abs(Math.IEEERemainder(read.Yaw - s.Yaw, 2 * Math.PI)) > YawStep / 2 + 1e-9) Bad("seq " + S(seq) + ": the yaw");
                if (Math.Abs(read.Pitch - pitch) > PitchStep / 2 + 1e-9) Bad("seq " + S(seq) + ": the pitch");
                if (Math.Abs(read.MoveX - s.MoveX) > 0.5 / 127 + 1e-9 || Math.Abs(read.MoveY - s.MoveY) > 0.5 / 127 + 1e-9) Bad("seq " + S(seq) + ": the stick");
                if ((r.StepButtons[i] & MatchButtons.Held) != (s.Held & MatchButtons.Held)) Bad("seq " + S(seq) + ": the held buttons");
                if (p.PackedAgain == 0 && got.Buttons != packed.Buttons) Bad("seq " + S(seq) + ": the presses");
            }
            Assert.That(bad, Is.EqualTo(0), name + ": " + first);
            return n;
        }

        // --- a good line: every press stepped once, on its own tick ----------------------------------------------------

        static IEnumerable<TestCaseData> GoodLines()
        {
            yield return new TestCaseData("1v1, 60 FPS", 21UL, 2, 0, 1000.0 / 60, 2.0);
            yield return new TestCaseData("1v1, 30 FPS", 22UL, 2, 0, 1000.0 / 30, 2.0);
            yield return new TestCaseData("1v1, 120 FPS", 23UL, 2, 0, 1000.0 / 120, 2.0);
            yield return new TestCaseData("a battle royale, 4 ticks an INPUT", 24UL, 50, 0, 1000.0 / 60, 2.0);
            yield return new TestCaseData("a battle royale at 30 FPS", 25UL, 50, 0, 1000.0 / 30, 2.0);
            yield return new TestCaseData("8 ticks an INPUT", 26UL, 50, 8, 1000.0 / 60, 2.0);
            // slow frames, +-10 ms (THE FRAME'S SWING: under 10 FPS the clock never started, at 12 a tick in 20 came late)
            yield return new TestCaseData("1v1, 12 FPS", 27UL, 2, 0, 1000.0 / 12, 20.0);
            yield return new TestCaseData("1v1, 10 FPS", 28UL, 2, 0, 1000.0 / 10, 20.0);
            yield return new TestCaseData("1v1, 9.5 FPS", 29UL, 2, 0, 1000.0 / 9.5, 20.0);
            yield return new TestCaseData("1v1, 8 FPS", 30UL, 2, 0, 1000.0 / 8, 20.0);
            yield return new TestCaseData("a battle royale at 10 FPS", 31UL, 50, 0, 1000.0 / 10, 20.0);
        }

        [TestCaseSource(nameof(GoodLines))]
        public void OnAGoodLineEveryPressIsSteppedOnceOnTheTickItWasSampledOn(string name, ulong seed, int players, int batch, double frameMs, double frameJitterMs)
        {
            var m = new SimMatch(seed, players, 40, 40, 10, inputBatch: batch);
            m.Phone.FrameMs = frameMs;
            m.Phone.FrameJitterMs = frameJitterMs;
            Play(m);
            (long made, long stepped) = Account(name, m);
            SimRoom r = m.Room;
            MatchInputPacker k = m.Phone.Packer;
            Assert.That(made, Is.GreaterThan(80));
            Assert.That(stepped, Is.EqualTo(made), "every press stepped");
            Assert.That(r.PressesOwn, Is.EqualTo(made), "each on the tick it was sampled on");
            foreach (ushort b in SimPhone.PressKinds)
                Assert.That(r.PressesStepped(b), Is.EqualTo(m.Phone.PressesMade[SimRoom.BitOf(b)]), "button " + S(b));
            Assert.That(k.PressesDropped + k.PressesOverflow + r.PressesMerged + r.PressesLateLost + r.PressesEarly
                + r.PressesDuplicate + r.PressesGone + r.PressesClosed, Is.EqualTo(0), "none lost");
            Assert.That(k.InputBatch, Is.EqualTo(batch > 0 ? batch : MatchProtocol.InputBatch(players)));
            Assert.That(k.ShortInputs + k.TicksDropped + k.TicksMissed + m.Phone.PackedAgain, Is.EqualTo(0), "one run, each seq packed once");
            Assert.That(k.TicksCleaned, Is.GreaterThan(0), "the pitch past its limits at the ends of its swing, kept there");
            Assert.That(r.Early + r.Duplicate, Is.EqualTo(0));
            Assert.That(OnTimeFrom(m, 3000), Is.AtLeast(0.999), "(the clock's: at 30 FPS a tick now and then comes late)");
            int looked = SameTicks(name, m);
            Assert.That(looked, Is.GreaterThan(2000));
        }

        // --- a bad line: every press stepped once or lost by the room's rules, never twice ------------------------------

        [Test]
        public void FortyMsOfJitterOnALongLine()
        {
            SimMatch m = Play(new SimMatch(31, 2, 75, 75, 40));
            (long made, long stepped) = Account("1v1, 40 ms of jitter", m);
            SimRoom r = m.Room;
            Assert.That(r.PressesLateLost + r.PressesEarly + r.PressesDuplicate + r.PressesGone + r.PressesClosed, Is.EqualTo(0));
            Assert.That(stepped + r.PressesMerged, Is.EqualTo(made), "stepped, or merged into the same press of a late burst");
            Assert.That(r.PressesMerged, Is.AtMost(2));
            SameTicks("1v1, 40 ms of jitter", m);
        }

        [Test]
        public void LostSegments()
        {
            SimMatch m = Play(new SimMatch(32, 2, 40, 40, 10, 0.01));
            (long made, long stepped) = Account("1v1, 1 % of segments lost", m);
            SimRoom r = m.Room;
            Assert.That(r.Late, Is.GreaterThan(0), "TCP's lost segments make late ticks");
            Assert.That(r.PressesLateLost + r.PressesEarly + r.PressesDuplicate + r.PressesGone + r.PressesClosed, Is.EqualTo(0),
                "a lost segment comes again in 220 ms: its ticks come less than 30 late, their presses kept");
            Assert.That(stepped + r.PressesMerged, Is.EqualTo(made));
            Assert.That(r.PressesMerged, Is.AtMost(3));
            SameTicks("1v1, 1 % of segments lost", m);
        }

        // (from here a press every 100 ms or so, so that the fault finds some: none lost outside its second)

        [Test]
        public void AFrozenLine()
        {
            SimMatch m = Play(new SimMatch(33, 2, 40, 40, 10), at20s: x =>
            {
                foreach (SimWay way in new[] { x.Phone.Socket.Up, x.Phone.Socket.Down })
                {
                    way.FreezeFrom = 20000;
                    way.FreezeUntil = 20500;
                }
            }, pressEveryMs: 100);
            (long made, long stepped) = Account("1v1, the line frozen 500 ms", m);
            SimRoom r = m.Room;
            Assert.That(r.Late, Is.GreaterThan(10));
            Assert.That(r.PressesEarly + r.PressesDuplicate + r.PressesGone + r.PressesClosed, Is.EqualTo(0));
            // what was sent in the first part of the freeze comes more than 30 ticks late, and a late burst merges two
            // presses of one button: the room's rules
            long lost = r.PressesMerged + r.PressesLateLost;
            Assert.That(stepped + lost, Is.EqualTo(made));
            Assert.That(lost, Is.AtMost(MadeBetween(m, 19500, 21000)), "only presses of the frozen half second");
            SameTicks("1v1, the line frozen 500 ms", m);
        }

        /// Just after the first frame from 20 s on that leaves a tick waiting for the rest of its INPUT with a press on
        /// it, in the match of `seed` that APausedApp plays: found on a twin played without the pause (the two are the
        /// same until it), so that the case does not hang on where the seed's frames and presses fall.
        static double JustAfterATickWaitsWithAPress(ulong seed)
        {
            double at = double.NaN;
            Play(new SimMatch(seed, 2, 40, 40, 10), at20s: x =>
            {
                MatchInputPacker k = x.Phone.Packer;
                while (k.Waiting == 0 || k.PressesOnWaitingTicks == 0)
                {
                    if (x.Loop.Now > 30000) throw new InvalidOperationException("no tick waited with a press in 10 s");
                    x.RunUntil(x.Loop.Now + 1);
                }
                // that frame ran in the last millisecond; the next comes a frame (16.7 +- 1 ms) after it
                at = x.Loop.Now + 0.5;
            }, pressEveryMs: 100);
            return at;
        }

        [Test]
        public void APausedApp()
        {
            // the app stops for 3 s with a tick waiting for its INPUT, and a press on it
            double from = JustAfterATickWaitsWithAPress(59);
            SimMatch m = new SimMatch(59, 2, 40, 40, 10);
            m.Phone.PauseFrom = from;
            m.Phone.PauseUntil = from + 3000;
            Play(m, pressEveryMs: 100);
            (long made, long stepped) = Account("1v1, the app paused 3 s", m);
            SimRoom r = m.Room;
            MatchInputPacker k = m.Phone.Packer;
            Assert.That(k.Runs, Is.EqualTo(m.Phone.Clock.Runs), "the clock's new run after the pause is the packer's");
            Assert.That(k.ShortInputs, Is.EqualTo(1), "what waited before the pause, on its own");
            Assert.That(k.TicksDropped + k.TicksMissed, Is.EqualTo(0));
            Assert.That(r.Late, Is.EqualTo(1), "it comes 3 s late");
            Assert.That(r.PressesEarly + r.PressesDuplicate + r.PressesGone + r.PressesClosed + r.PressesMerged, Is.EqualTo(0));
            // the room keeps no press that late
            Assert.That(r.PressesLateLost, Is.EqualTo(1));
            Assert.That(stepped + r.PressesLateLost, Is.EqualTo(made));
            Assert.That(MadeBetween(m, from - 100, from), Is.AtLeast(1), "it was pressed just before the pause");
            SameTicks("1v1, the app paused 3 s", m);
        }

        [Test]
        public void ARoomThatStandsStill()
        {
            // its clock runs behind after it: the phone's ticks come early until byte 9 says so, and the clock goes
            // back over seqs it gave (the early rebase): the packer drops what waited of those, their presses go again
            // (seed 44: a press on a tick that waited when the early rebase came, and presses on ticks dropped as early)
            SimMatch m = new SimMatch(44, 2, 40, 40, 10);
            m.Room.StallFrom = 20000;
            m.Room.StallUntil = 20400;
            Play(m, pressEveryMs: 100);
            (long made, long stepped) = Account("1v1, the room stood still 400 ms", m);
            SimRoom r = m.Room;
            MatchInputPacker k = m.Phone.Packer;
            Assert.That(m.Phone.Clock.EarlyRebases, Is.AtLeast(1));
            Assert.That(m.Phone.PackedAgain, Is.GreaterThan(0), "seqs given again");
            Assert.That(k.TicksDropped, Is.GreaterThan(0), "what waited of those seqs, dropped");
            Assert.That(k.PressesCarried, Is.GreaterThan(0), "its presses on the next tick, once");
            Assert.That(r.PressesEarly, Is.GreaterThan(0), "a tick the room drops as early loses its presses");
            Assert.That(r.PressesGone + r.PressesClosed, Is.EqualTo(0));
            long lost = r.PressesMerged + r.PressesLateLost + r.PressesEarly + r.PressesDuplicate;
            Assert.That(stepped + lost, Is.EqualTo(made));
            Assert.That(lost, Is.AtMost(MadeBetween(m, 19500, 21500)), "only presses on ticks the room dropped as early (or late, or saw twice)");
            SameTicks("1v1, the room stood still 400 ms", m);
        }

        [Test]
        public void AReconnect()
        {
            // (seed 48: an INPUT with presses on its way when the line dropped)
            SimMatch m = new SimMatch(48, 2, 40, 40, 10);
            m.Phone.Drop(20000, 500);
            Play(m, pressEveryMs: 100);
            (long made, long stepped) = Account("1v1, a reconnect after 500 ms", m);
            SimRoom r = m.Room;
            MatchInputPacker k = m.Phone.Packer;
            Assert.That(m.Phone.Clock.Welcomes, Is.EqualTo(2));
            Assert.That(r.PressesLateLost + r.PressesEarly + r.PressesDuplicate + r.PressesMerged, Is.EqualTo(0));
            // a press with no input clock (from the drop to the new socket's first PONG), or on a tick waiting for the
            // old socket, or on the old socket's way or in its queue: gone; the others stepped once
            long lost = k.PressesDropped + r.PressesClosed + r.PressesGone;
            Assert.That(stepped + lost, Is.EqualTo(made));
            Assert.That(k.PressesDropped, Is.GreaterThan(0), "pressed with no input clock: dropped, not held for the new socket");
            Assert.That(r.PressesClosed, Is.GreaterThan(0), "on the old socket's way");
            Assert.That(lost, Is.AtMost(MadeBetween(m, 19500, 21500)), "only presses of the second without a socket");
            Assert.That(k.TicksDropped, Is.EqualTo(1), "what waited for the old socket");
            SameTicks("1v1, a reconnect after 500 ms", m);
        }
    }
}
