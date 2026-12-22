// unet lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Match/MatchOthersTests.cs. MatchOthers call by call, at
// times the test sets (design/MATCH_SERVER.txt SNAPSHOT's others and frags, INTEREST, LAG COMPENSATION; lane/matchsrv at
// 3fd816a): nothing drawn before the first snapshot; the drawing settles interp_ticks behind the newest snapshot (30 and
// 20 a second) and stays between two snapshots on a line whose delay varies; between two snapshots a fighter is
// interpolated (the yaw the short way round, the flags of the snapshot before); moved by the room and a gap in the line
// are cuts, not slides; past the newest snapshot the last movement goes on for at most the limit, capped at 15 m/s and
// never below the lower height, then stops; an enemy the room stops sending is gone when the drawing reaches that
// snapshot and is never guessed, before or after; frags by their ids; one flash per shot; one late burst leaves the
// clock alone, a room whose clock fell behind is followed at once, a slower line within 5 % of the phone's clock; old,
// repeated and own-slot others are dropped; a reconnect keeps the buffer, a restarted room starts it again; the render
// time is the INPUT's view; nothing allocated per snapshot or frame. MatchOthersSimTests plays whole matches.
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Net.Protocol.Tests.Match
{
    [Category("Golden")]
    public class MatchOthersTests
    {
        const double TickMs = 1000.0 / 60;
        const double Eps = 1e-9;
        static byte[] sink;

        static string S(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

        static MatchWelcome Welcome(uint tick, byte snapEvery = 2, byte you = 0) => new MatchWelcome {
            Proto = MatchProtocol.Proto, Numbers = MatchProtocol.Numbers, You = you, Team = 0,
            Mode = (byte)(snapEvery == 2 ? MatchMode.Squad : MatchMode.Br), Map = MatchProtocol.MapCargoCage,
            TickHz = MatchProtocol.TickHz, SnapEvery = snapEvery, InputBatch = (byte)(snapEvery == 2 ? 2 : 4),
            MaxPlayers = (byte)(snapEvery == 2 ? 8 : 50), Tick = tick, NextSeq = 0, Rounds = 5, Hp = 200, Speed = 100,
            Jump = 100, Gun = MatchProtocol.None,
        };

        static MatchOther O(int slot, double x, double y, double z, double yawDeg = 0, double pitchDeg = 0,
            ushort flags = OtherFlags.Seen | OtherFlags.OnFloor, int weapon = 0, int hp = 200) => new MatchOther {
                Slot = (byte)slot, X = MatchQuant.Pos16(x), Y = MatchQuant.Pos16(y), Z = MatchQuant.Pos16(z),
                Yaw = MatchQuant.Yaw16(yawDeg * Math.PI / 180), Pitch = MatchQuant.Pitch8(pitchDeg * Math.PI / 180),
                Flags = flags, Weapon = (byte)weapon, Hp = (byte)hp,
            };

        static MatchFrag G(int id, double x, double y, double z) => new MatchFrag {
            Id = (byte)id, X = MatchQuant.Pos16(x), Y = MatchQuant.Pos16(y), Z = MatchQuant.Pos16(z) };

        readonly MatchSnapshot snap = new MatchSnapshot();

        MatchSnapshot Snap(uint tick, MatchOther[] others, MatchFrag[] frags = null)
        {
            snap.Clear();
            snap.Tick = tick;
            snap.Phase = (byte)MatchPhase.Fight;
            snap.OtherCount = others.Length;
            for (int i = 0; i < others.Length; i++) snap.Others[i] = others[i];
            snap.FragCount = frags?.Length ?? 0;
            for (int i = 0; i < snap.FragCount; i++) snap.Frags[i] = frags[i];
            return snap;
        }

        /// A MatchOthers welcomed at the room's tick 0, whose first snapshot (tick first) arrives at t0: the drawing starts
        /// at first - interp_ticks then, and runs at 60 ticks a second as long as the next snapshots come on time.
        MatchOthers Started(uint first, MatchOther[] others, double t0 = 1000, byte snapEvery = 2, MatchFrag[] frags = null)
        {
            var m = new MatchOthers();
            Assert.That(m.OnWelcome(Welcome(0, snapEvery), t0 - 100), Is.True);
            Assert.That(m.OnSnapshot(Snap(first, others, frags), t0), Is.True);
            return m;
        }

        /// interp_ticks at 30 snapshots a second (snap_every 2): the drawing starts this far behind the first snapshot.
        static readonly int Interp = MatchProtocol.InterpTicks(2);

        /// The phone's time at which a drawing started by Started(first, .., t0) is at render time rt (60 ticks a second).
        static double When(double rt, uint first, double t0 = 1000) => t0 + (rt - (first - Interp)) * TickMs;

        /// The phone's time at which the snapshot of `tick` arrives on time for that drawing: interp_ticks before the
        /// drawing reaches it.
        static double OnTime(uint tick, uint first = 100) => When(tick - Interp, first);

        static MatchShownFighter Get(MatchOthers m, int slot)
        {
            Assert.That(m.TryGet(slot, out MatchShownFighter f), Is.True, "slot " + slot + " is drawn at " + S(m.RenderTick));
            return f;
        }

        static double Deg(double rad) => rad * 180 / Math.PI;

        // --- before anything -------------------------------------------------------------------------------------------

        [Test]
        public void NothingIsDrawnBeforeTheFirstSnapshotAndASnapshotBeforeAWelcomeIsRefused()
        {
            var m = new MatchOthers();
            m.Advance(100);
            Assert.That(m.Count, Is.EqualTo(0));
            Assert.That(double.IsNaN(m.RenderTick), Is.True, "no view before the first snapshot: the packer sends the room's tick");
            Assert.That(m.OnSnapshot(Snap(10, new[] { O(1, 1, 0, 1) }), 200), Is.False);
            Assert.That(m.Refused, Is.EqualTo(1));
            m.Advance(250);
            Assert.That(m.Count, Is.EqualTo(0));
            // a WELCOME no drawing can run on
            Assert.That(m.OnWelcome(Welcome(0, 0), 300), Is.False);
            Assert.That(m.Welcomed, Is.False);

            Assert.That(m.OnWelcome(Welcome(1000), 400), Is.True);
            Assert.That(m.InterpTicks, Is.EqualTo(Interp));
            Assert.That(m.OnSnapshot(Snap(1002, new[] { O(1, 1, 0, -2), O(3, 4, 0.5, 6) }), 500), Is.True);
            m.Advance(500);
            Assert.That(m.RenderTick, Is.EqualTo(1002 - Interp).Within(Eps), "the first snapshot starts the drawing interp_ticks behind it");
            Assert.That(m.Lag, Is.EqualTo(Interp).Within(Eps));
            Assert.That(m.Count, Is.EqualTo(2));
            Assert.That(m[0].Slot, Is.EqualTo(1));
            Assert.That(m[1].Slot, Is.EqualTo(3));
            MatchShownFighter f = Get(m, 3);
            Assert.That(f.How, Is.EqualTo(MatchShownHow.Held), "the first snapshot is held until the second comes");
            Assert.That(f.X, Is.EqualTo(4));
            Assert.That(f.Y, Is.EqualTo(0.5));
            Assert.That(f.Z, Is.EqualTo(6));
            Assert.That(m.TryGet(2, out _), Is.False);
            Assert.That(m.TryGet(-1, out _) || m.TryGet(300, out _), Is.False);
        }

        // --- the render clock ------------------------------------------------------------------------------------------

        /// The room makes a snapshot every snap_every ticks (tick n leaves at sent(n) ms of the phone's clock), each
        /// arrives delay(n) ms later and never before the one before it (TCP); the phone's frames, every frameMs, read
        /// what has arrived (stamped with the frame's time, as a session without the transport's stamps does) and
        /// Advance. Each frame: look(now, read), read being the newest tick read in it (0 for none).
        static void Play(MatchOthers m, int snapEvery, uint first, double untilMs, Func<uint, double> sent, Func<uint, double> delay,
            Func<uint, MatchSnapshot> make, Action<double, uint> look, double frameMs = 1000.0 / 60, double frameAt = 5)
        {
            uint n = first;
            double arrival = double.NegativeInfinity;
            double nextArrival = Math.Max(sent(n) + delay(n), arrival);
            for (double now = frameAt; now < untilMs; now += frameMs)
            {
                uint read = 0;
                while (nextArrival <= now)
                {
                    m.OnSnapshot(make(n), now);
                    read = n;
                    arrival = nextArrival;
                    n += (uint)snapEvery;
                    nextArrival = Math.Max(sent(n) + delay(n), arrival);
                }
                m.Advance(now);
                look(now, read);
            }
        }

        // One fighter running along +x at 6 m/s (0.1 m a tick) from x = 0 at tick 0.
        MatchSnapshot Runner(uint n) => Snap(n, new[] { O(1, n * 0.1, 0, 0, 90) });

        [TestCase(2)]
        [TestCase(3)]
        public void TheDrawingSettlesInterpTicksBehindTheNewestSnapshot(int snapEvery)
        {
            // A steady 40 ms line, a 60 FPS phone; the first snapshot (at 1 s) comes 20 ms late, so the drawing starts
            // off its place and has to settle. From 3.5 s on: as each snapshot is read the drawing is interp_ticks behind it (the
            // design's words), it is always between two snapshots, never past the newest, and it runs at the phone's rate.
            var m = new MatchOthers();
            m.OnWelcome(Welcome(0, (byte)snapEvery), 0);
            double interp = MatchProtocol.InterpTicks(snapEvery);
            double prevR = double.NaN, prevNow = 0, worstAtRead = 0, worstStep = 0, lagLow = double.PositiveInfinity, lagHigh = 0;
            int reads = 0;
            long pastBefore = 0;
            Play(m, snapEvery, 60, 10000, n => n * TickMs, n => n == 60 ? 60 : 40, Runner, (now, read) =>
            {
                if (now < 3500)
                {
                    pastBefore = m.FramesPastNewest;
                    prevR = m.RenderTick;
                    prevNow = now;
                    return;
                }
                if (read != 0)
                {
                    reads++;
                    worstAtRead = Math.Max(worstAtRead, Math.Abs(m.RenderTick - (read - interp)));
                }
                double step = (m.RenderTick - prevR) / ((now - prevNow) / TickMs);
                worstStep = Math.Max(worstStep, Math.Abs(step - 1));
                lagLow = Math.Min(lagLow, m.Lag);
                lagHigh = Math.Max(lagHigh, m.Lag);
                prevR = m.RenderTick;
                prevNow = now;
                Assert.That(m.Count, Is.EqualTo(1));
                Assert.That(m[0].How, Is.EqualTo(MatchShownHow.Interpolated), "at " + S(now));
                // where the room had it at the render time (to the 1/64 m of pos16)
                Assert.That(m[0].X, Is.EqualTo(m.RenderTick * 0.1).Within(1.0 / 64), "at " + S(now));
            });
            TestContext.WriteLine("snap_every " + snapEvery + ": at each snapshot read the drawing is within " + S(worstAtRead)
                + " tick of interp_ticks behind it; its rate within " + S(worstStep * 100) + " % of 60 ticks a second; behind the newest "
                + S(lagLow) + " .. " + S(lagHigh) + " ticks; cuts " + m.Cuts);
            Assert.That(reads, Is.GreaterThanOrEqualTo((int)(6.4 * 60 / snapEvery)), "every snapshot from 3.5 s to 10 s was read");
            Assert.That(worstAtRead, Is.LessThan(0.1));
            Assert.That(worstStep, Is.LessThan(0.01));
            Assert.That(m.FramesPastNewest, Is.EqualTo(pastBefore), "never past the newest snapshot once settled");
            Assert.That(lagLow, Is.GreaterThan(interp - snapEvery - 0.6));
            Assert.That(lagHigh, Is.LessThan(interp + 0.4));
            Assert.That(m.Cuts, Is.EqualTo(0));
        }

        [TestCase(2, 30.0)]
        [TestCase(3, 50.0)]
        public void ALineWhoseDelayVariesIsStillDrawnBetweenTwoSnapshots(int snapEvery, double jitterMs)
        {
            // Each snapshot 40 ms plus up to jitterMs late (TCP keeps their order), frames at 60 FPS: the drawing settles
            // on the snapshots' average and a snapshot later than its fellows by up to an interval still finds it between
            // two.
            var m = new MatchOthers();
            m.OnWelcome(Welcome(0, (byte)snapEvery), 0);
            var rnd = new SimRandom(77);
            long past = -1;
            double worstX = 0;
            Play(m, snapEvery, 60, 20000, n => n * TickMs, n => 40 + rnd.Next() * jitterMs, Runner, (now, read) =>
            {
                if (now < 3000) return;
                if (past < 0) past = m.FramesPastNewest;
                Assert.That(m[0].How, Is.EqualTo(MatchShownHow.Interpolated), "at " + S(now) + ", " + S(m.Lag) + " behind");
                worstX = Math.Max(worstX, Math.Abs(m[0].X - m.RenderTick * 0.1));
            });
            TestContext.WriteLine("snap_every " + snapEvery + ", " + S(jitterMs) + " ms of jitter: past the newest " + (m.FramesPastNewest - past)
                + " frames after 3 s, worst place " + S(worstX * 100) + " cm, rate " + S(m.Rate) + ", cuts " + m.Cuts);
            Assert.That(m.FramesPastNewest, Is.EqualTo(past));
            Assert.That(worstX, Is.LessThan(1.0 / 64));
            Assert.That(m.Cuts, Is.EqualTo(0));
        }

        // --- between two snapshots -------------------------------------------------------------------------------------

        [Test]
        public void BetweenTwoSnapshotsAFighterIsInterpolatedItsLookTheShortWayRound()
        {
            const ushort crouch = OtherFlags.Seen | OtherFlags.OnFloor | (ushort)MatchStance.Crouch;
            const ushort stand = OtherFlags.Seen | OtherFlags.OnFloor | OtherFlags.Ads;
            MatchOthers m = Started(100, new[] { O(2, 1, 0, -2, 350, 10, crouch, 3, 90) });
            Assert.That(m.OnSnapshot(Snap(102, new[] { O(2, 2, 0.5, -3, 10, -10, stand, 4, 80) }), OnTime(102)), Is.True);
            // a quarter of the way: the yaw is 355 degrees, in 0 .. 2 pi
            m.Advance(When(100.5, 100));
            MatchShownFighter f = Get(m, 2);
            Assert.That(Deg(f.Yaw), Is.EqualTo(355).Within(0.02));
            Assert.That(f.X, Is.EqualTo(1.25).Within(1e-6));
            // half way
            m.Advance(When(101, 100));
            Assert.That(m.RenderTick, Is.EqualTo(101).Within(1e-6));
            f = Get(m, 2);
            Assert.That(f.How, Is.EqualTo(MatchShownHow.Interpolated));
            Assert.That(f.X, Is.EqualTo(1.5).Within(1e-6));
            Assert.That(f.Y, Is.EqualTo(0.25).Within(1e-6));
            Assert.That(f.Z, Is.EqualTo(-2.5).Within(1e-6));
            Assert.That(f.Yaw, Is.EqualTo(0).Within(1e-9), "350 to 10 degrees passes through 0, not 180");
            Assert.That(f.Pitch, Is.EqualTo(0).Within(1e-9));
            // what is not a place is the snapshot's before the render time until it reaches the next
            Assert.That(f.Flags, Is.EqualTo(crouch));
            Assert.That(f.Stance, Is.EqualTo(MatchStance.Crouch));
            Assert.That(f.Weapon, Is.EqualTo(3));
            Assert.That(f.Hp, Is.EqualTo(90));
            Assert.That(f.Seen, Is.True);

            // the rest of the way the drawn yaw stays within the short arc and in [0, 2 pi)
            for (double rt = 101.01; rt < 102; rt += 0.05)
            {
                m.Advance(When(rt, 100));
                f = Get(m, 2);
                Assert.That(f.Yaw, Is.GreaterThanOrEqualTo(0).And.LessThan(2 * Math.PI));
                double fromA = Math.Abs(Math.IEEERemainder(f.Yaw - 350 * Math.PI / 180, 2 * Math.PI));
                Assert.That(Deg(fromA), Is.LessThanOrEqualTo(20.01), "at " + S(rt));
            }
            // past the second snapshot: its own state (and its movement carried on a hundredth of a tick)
            m.Advance(When(102.01, 100));
            f = Get(m, 2);
            Assert.That(f.X, Is.EqualTo(2).Within(0.01));
            Assert.That(f.Flags, Is.EqualTo(stand));
            Assert.That(f.Weapon, Is.EqualTo(4));
            Assert.That(f.Hp, Is.EqualTo(80));
        }

        [Test]
        public void MovedByTheRoomIsACutNotASlide()
        {
            const ushort moved = OtherFlags.Seen | OtherFlags.OnFloor | OtherFlags.MovedByRoom;
            MatchOthers m = Started(100, new[] { O(1, 0, 0, 0), O(2, 5, 0, 5) });
            m.OnSnapshot(Snap(102, new[] { O(1, 20, 0, -30, 0, 0, moved), O(2, 5.5, 0, 5) }), OnTime(102));
            m.OnSnapshot(Snap(104, new[] { O(1, 20.25, 0, -30), O(2, 6, 0, 5) }), OnTime(104));
            m.Advance(When(101, 100));
            MatchShownFighter f = Get(m, 1);
            Assert.That(f.How, Is.EqualTo(MatchShownHow.Held), "where the snapshot before put it, until the one that moved it");
            Assert.That(f.X, Is.EqualTo(0));
            Assert.That(Get(m, 2).How, Is.EqualTo(MatchShownHow.Interpolated), "the others are not moved");
            m.Advance(When(102.01, 100));
            Assert.That(Get(m, 1).X, Is.EqualTo(20).Within(0.01));
            Assert.That(Get(m, 1).Z, Is.EqualTo(-30));
            m.Advance(When(103, 100));
            f = Get(m, 1);
            Assert.That(f.How, Is.EqualTo(MatchShownHow.Interpolated), "after the move it is drawn between snapshots again");
            Assert.That(f.X, Is.EqualTo(20.125).Within(1e-6));

            // past a newest snapshot that moved it, nothing is carried on from across the move
            MatchOthers n = Started(200, new[] { O(1, 0, 0, 0) });
            n.OnSnapshot(Snap(202, new[] { O(1, 20, 0, 0, 0, 0, moved) }), OnTime(202, 200));
            n.Advance(When(204, 200));
            f = Get(n, 1);
            Assert.That(f.How, Is.EqualTo(MatchShownHow.Held));
            Assert.That(f.X, Is.EqualTo(20));
        }

        [Test]
        public void TwoSnapshotsFurtherApartThanInterpTicksAreNotSlidAcross()
        {
            // a line that dropped: the next snapshot is 10 ticks on (one comes every 2 on a socket), at the time 104 was due
            MatchOthers m = Started(100, new[] { O(1, 0, 0, 0) });
            m.OnSnapshot(Snap(102, new[] { O(1, 0.25, 0, 0) }), OnTime(102));
            m.OnSnapshot(Snap(112, new[] { O(1, 10, 0, 0) }), OnTime(104));
            m.Advance(When(103, 100));
            MatchShownFighter f = Get(m, 1);
            Assert.That(f.How, Is.EqualTo(MatchShownHow.Extrapolated), "drawn as past 102: its movement carried on");
            Assert.That(f.X, Is.EqualTo(0.375).Within(1e-6));
            m.Advance(When(102 + m.LimitTicks + 1, 100));
            Assert.That(m.Cuts, Is.EqualTo(0));
            f = Get(m, 1);
            Assert.That(f.How, Is.EqualTo(MatchShownHow.Stopped), "never more than the limit past 102");
            Assert.That(f.X, Is.EqualTo(0.25 + 0.125 * m.LimitTicks).Within(1e-6));
            // and past 112, nothing is carried on from 102
            m.Advance(When(114, 100));
            f = Get(m, 1);
            Assert.That(f.How, Is.EqualTo(MatchShownHow.Held));
            Assert.That(f.X, Is.EqualTo(10));
        }

        // --- past the newest snapshot ----------------------------------------------------------------------------------

        [Test]
        public void PastTheNewestTheLastMovementGoesOnForAtMostTheLimitThenStops()
        {
            // slot 1 runs +x at 7.5 m/s; slot 2 flies 2 m a tick (a pos16 step or a teleport the room did not flag): carried
            // on at 15 m/s at most; slot 3 falls (from y 1 to 0.75): never drawn below 0.75; slot 4 is in the newest
            // snapshot only: held. The look is held. Then the line stops.
            MatchOthers m = Started(100, new[] { O(1, 0, 0, 0, 30, 5), O(2, 0, 0, 0), O(3, 0, 1, 0) },
                frags: new[] { G(7, 0, 2, 0) });
            m.OnSnapshot(Snap(102, new[] { O(1, 0.25, 0, 0, 40, 6), O(2, 4, 0, 0), O(3, 0, 0.75, 0), O(4, 9, 0, 9) },
                new[] { G(7, 1, 2.25, 0) }), OnTime(102));
            m.Advance(When(101.99, 100));
            Assert.That(m.FramesPastNewest, Is.EqualTo(0));
            Assert.That(Get(m, 1).How, Is.EqualTo(MatchShownHow.Interpolated));

            m.Advance(When(103, 100));
            Assert.That(m.FramesPastNewest, Is.EqualTo(1));
            MatchShownFighter f = Get(m, 1);
            Assert.That(f.How, Is.EqualTo(MatchShownHow.Extrapolated));
            Assert.That(f.X, Is.EqualTo(0.375).Within(1e-6));
            Assert.That(Deg(f.Yaw), Is.EqualTo(40).Within(0.01), "the look is held");
            Assert.That(Deg(f.Pitch), Is.EqualTo(6).Within(0.4));
            double perTick = MatchOthers.MaxSpeed / 60;
            Assert.That(Get(m, 2).X, Is.EqualTo(4 + perTick).Within(1e-6), "15 m/s at most");
            Assert.That(Get(m, 3).Y, Is.EqualTo(0.75).Within(1e-6), "never below the lower of the last two heights");
            Assert.That(Get(m, 4).How, Is.EqualTo(MatchShownHow.Held), "no movement known: held");
            Assert.That(Get(m, 4).X, Is.EqualTo(9));
            Assert.That(m.FragCount, Is.EqualTo(1));
            Assert.That(m.Frag(0).How, Is.EqualTo(MatchShownHow.Extrapolated));
            Assert.That(m.Frag(0).X, Is.EqualTo(1.5).Within(1e-6));
            Assert.That(m.Frag(0).Y, Is.EqualTo(2.25 + 0.125).Within(1e-6), "a frag rising goes on rising");

            // up to the limit: interp_ticks past the newest
            double limit = m.LimitTicks;
            m.Advance(When(102 + limit - 0.01, 100));
            f = Get(m, 1);
            Assert.That(f.How, Is.EqualTo(MatchShownHow.Extrapolated));
            Assert.That(f.X, Is.EqualTo(0.25 + 0.125 * (limit - 0.01)).Within(1e-6));
            Assert.That(Get(m, 2).X, Is.EqualTo(4 + (limit - 0.01) * perTick).Within(1e-6));
            Assert.That(m.FramesPastLimit, Is.EqualTo(0));
            for (double rt = 102 + limit + 0.5; rt < 160; rt += 3.7)
            {
                m.Advance(When(rt, 100));
                f = Get(m, 1);
                Assert.That(f.How, Is.EqualTo(MatchShownHow.Stopped), "at " + S(rt));
                Assert.That(f.X, Is.EqualTo(0.25 + 0.125 * limit).Within(1e-6), "where the limit left it, at " + S(rt));
                Assert.That(Get(m, 4).How, Is.EqualTo(MatchShownHow.Stopped));
                Assert.That(Get(m, 4).X, Is.EqualTo(9));
                Assert.That(m.Frag(0).X, Is.EqualTo(1 + 0.5 * limit).Within(1e-6));
                Assert.That(m.Rate, Is.EqualTo(1), "nothing new to steer by");
            }
            Assert.That(m.FramesPastLimit, Is.GreaterThan(10));
            Assert.That(m.ShownStopped, Is.GreaterThan(30));
        }

        // --- INTEREST: never guessed -----------------------------------------------------------------------------------

        [Test]
        public void AnEnemyTheRoomStopsSendingIsGoneWhenTheDrawingReachesThatSnapshotAndIsNeverGuessed()
        {
            // Slot 3 (an enemy) runs +x at 7.5 m/s; the room sends it at 100 and 102, not at 104 and 106 (out of sight),
            // and again from 108, far from where it went out of sight. Slot 1 (a teammate) is in every snapshot. Each
            // snapshot comes on time (interp_ticks before the drawing reaches it); the drawing sweeps 100 .. 112.
            MatchOthers m = Started(100, new[] { O(1, 0, 0, 0), O(3, 0, 0, 5) });
            uint next = 102;
            int interpolated = 0, carried = 0, gone = 0, again = 0;
            for (double rt = 100.1; rt < 112; rt += 0.25)
            {
                for (; next - Interp <= rt; next += 2)
                {
                    MatchOther[] others = next < 104 ? new[] { O(1, 0, 0, 0), O(3, 0.25, 0, 5) }
                        : next < 108 ? new[] { O(1, 0, 0, 0) }
                        : new[] { O(1, 0, 0, 0), O(3, 7 + (next - 108) * 0.125, 0, -4) };
                    Assert.That(m.OnSnapshot(Snap(next, others), OnTime(next)), Is.True);
                }
                m.Advance(When(rt, 100));
                string at = "at " + S(rt);
                Assert.That(m.TryGet(1, out _), Is.True, "a teammate is always drawn, " + at);
                bool drawn = m.TryGet(3, out MatchShownFighter f);
                if (rt < 102)
                {
                    interpolated++;
                    Assert.That(drawn && f.How == MatchShownHow.Interpolated, Is.True, at);
                    Assert.That(f.X, Is.EqualTo(0.125 * (rt - 100)).Within(1e-6), at);
                }
                else if (rt < 104)
                {
                    // past 102, the last snapshot that carried it, until the drawing reaches 104, which does not
                    carried++;
                    Assert.That(drawn && f.How == MatchShownHow.Extrapolated, Is.True, at);
                    Assert.That(f.X, Is.EqualTo(0.25 + 0.125 * (rt - 102)).Within(1e-6), at);
                }
                else if (rt < 108)
                {
                    gone++;
                    Assert.That(drawn, Is.False, "not carried on past the snapshot that dropped it, nor drawn before the one that carries it again, " + at);
                }
                else
                {
                    // where 108 puts it, not slid there from where it was last seen
                    again++;
                    Assert.That(drawn && f.How == MatchShownHow.Interpolated, Is.True, at);
                    Assert.That(f.X, Is.EqualTo(7 + 0.125 * (rt - 108)).Within(1e-6), at);
                    Assert.That(f.Z, Is.EqualTo(-4), at);
                }
            }
            Assert.That(new[] { interpolated, carried, gone, again }, Is.EqualTo(new[] { 8, 8, 16, 16 }));
            Assert.That(m.Cuts, Is.EqualTo(0));
            Assert.That(m.FramesPastNewest, Is.EqualTo(0));
        }

        [Test]
        public void FragsAreDrawnByTheirIdsAndComeAndGoAtTheirSnapshotsTicks()
        {
            MatchOthers m = Started(100, new MatchOther[0], frags: new[] { G(7, 0, 1, 0) });
            m.OnSnapshot(Snap(102, new MatchOther[0], new[] { G(9, 5, 1, 5), G(7, 0.5, 1.25, 0) }), OnTime(102));
            m.OnSnapshot(Snap(104, new MatchOther[0], new[] { G(9, 5.5, 1, 5) }), OnTime(104));
            m.Advance(When(101, 100));
            Assert.That(m.FragCount, Is.EqualTo(1), "9 is not in the air yet at 101");
            Assert.That(m.Frag(0).Id, Is.EqualTo(7));
            Assert.That(m.Frag(0).How, Is.EqualTo(MatchShownHow.Interpolated));
            Assert.That(m.Frag(0).X, Is.EqualTo(0.25).Within(1e-6));
            Assert.That(m.Frag(0).Y, Is.EqualTo(1.125).Within(1e-6));
            m.Advance(When(103, 100));
            Assert.That(m.FragCount, Is.EqualTo(2));
            Assert.That(m.Frag(0).Id, Is.EqualTo(9));
            Assert.That(m.Frag(0).X, Is.EqualTo(5.25).Within(1e-6));
            Assert.That(m.Frag(1).Id, Is.EqualTo(7));
            Assert.That(m.Frag(1).How, Is.EqualTo(MatchShownHow.Extrapolated), "7 went off before 104: drawn as past 102 until then");
            Assert.That(m.Frag(1).X, Is.EqualTo(0.75).Within(1e-6));
            Assert.That(m.Frag(1).Y, Is.EqualTo(1.375).Within(1e-6));
            m.Advance(When(104.5, 100));
            Assert.That(m.FragCount, Is.EqualTo(1));
            Assert.That(m.Frag(0).Id, Is.EqualTo(9));
        }

        [Test]
        public void FiredIsOneFlashWhenTheDrawingPassesTheSnapshotThatSaysIt()
        {
            const ushort fired = OtherFlags.Seen | OtherFlags.OnFloor | OtherFlags.Fired;
            MatchOthers m = Started(100, new[] { O(1, 0, 0, 0), O(2, 1, 0, 0) });
            m.OnSnapshot(Snap(102, new[] { O(1, 0, 0, 0, 0, 0, fired), O(2, 1, 0, 0) }), OnTime(102));
            m.OnSnapshot(Snap(104, new[] { O(1, 0, 0, 0), O(2, 1, 0, 0, 0, 0, fired) }), OnTime(104));
            var flashes = new List<string>();
            for (double rt = 98.1; rt < 108; rt += 0.25)
            {
                m.Advance(When(rt, 100));
                for (int i = 0; i < m.Count; i++)
                    if (m[i].Fired) flashes.Add(m[i].Slot + "@" + S(rt));
            }
            Assert.That(flashes, Is.EqualTo(new[] { "1@102.1", "2@104.1" }));
        }

        // --- how the clock follows the line ----------------------------------------------------------------------------

        [Test]
        public void OneLateBurstLeavesTheClockAloneARoomWhoseClockFellBehindIsFollowedAtOnce()
        {
            // A steady 40 ms line. At 3 s a segment is lost: it and all after it come 220 ms late, together (TCP). Then,
            // at 6 s, the room stands still for 400 ms: it steps 6 ticks at once and skips the rest, so its clock runs 18
            // ticks behind the time from then on.
            var m = new MatchOthers();
            m.OnWelcome(Welcome(0), 0);
            double LostAt = 180 * TickMs;
            Func<uint, double> sent = n => n <= 360 ? n * TickMs : n <= 366 ? 6400 : (n + 18) * TickMs;
            double burstLagMax = 0;
            int cutsAfterBurst = -1;
            double settledAfterBurst = double.NaN, cutAt = double.NaN;
            Play(m, 2, 60, 9000, sent, n => sent(n) >= LostAt && sent(n) < LostAt + 220 ? LostAt + 220 + 40 - sent(n) : 40, Runner, (now, read) =>
            {
                if (now > LostAt && now < 4500) burstLagMax = Math.Max(burstLagMax, -m.Lag);
                if (now >= 4500 && cutsAfterBurst < 0)
                {
                    cutsAfterBurst = m.Cuts;
                    settledAfterBurst = m.Drift;
                }
                if (double.IsNaN(cutAt) && m.Cuts > 0) cutAt = now;
                if (now > 7500)
                {
                    Assert.That(m[0].How, Is.EqualTo(MatchShownHow.Interpolated), "at " + S(now));
                    Assert.That(m[0].X, Is.EqualTo(m.RenderTick * 0.1).Within(1.0 / 64));
                }
            });
            TestContext.WriteLine("the burst: past the newest by up to " + S(burstLagMax) + " ticks, drift " + S(settledAfterBurst)
                + " 1.2 s later; the room's stall: cut at " + S(cutAt) + " ms; past the limit " + m.FramesPastLimit + " frames in all");
            Assert.That(cutsAfterBurst, Is.EqualTo(0), "a late burst is no new timeline");
            Assert.That(burstLagMax, Is.GreaterThan(m.LimitTicks), "the burst stopped the drawing past the limit for a while");
            Assert.That(Math.Abs(settledAfterBurst), Is.LessThan(0.5));
            Assert.That(m.Cuts, Is.EqualTo(1));
            Assert.That(cutAt, Is.GreaterThan(6400).And.LessThan(6400 + 120), "cut on the second frame with a snapshot after the stall");
        }

        [TestCase(40.0, 90.0)]
        [TestCase(90.0, 40.0)]
        public void ALineThatGetsSlowerOrFasterIsFollowedWithoutACut(double beforeMs, double afterMs)
        {
            var m = new MatchOthers();
            m.OnWelcome(Welcome(0), 0);
            double low = 2, high = 0, at6 = double.NaN;
            long pastBefore = -1;
            Play(m, 2, 60, 9000, n => n * TickMs, n => n * TickMs < 3000 ? beforeMs : afterMs, Runner, (now, read) =>
            {
                if (now < 2500) return;
                if (pastBefore < 0) pastBefore = m.FramesPastNewest;
                low = Math.Min(low, m.Rate);
                high = Math.Max(high, m.Rate);
                if (now >= 6000 && double.IsNaN(at6)) at6 = m.Drift;
                if (now > 6000) Assert.That(m[0].How, Is.EqualTo(MatchShownHow.Interpolated), "at " + S(now));
            });
            TestContext.WriteLine(S(beforeMs) + " -> " + S(afterMs) + " ms: rate " + S(low) + " .. " + S(high) + ", drift at 6 s " + S(at6)
                + ", frames past the newest " + (m.FramesPastNewest - pastBefore));
            Assert.That(m.Cuts, Is.EqualTo(0));
            Assert.That(low, Is.GreaterThanOrEqualTo(1 - MatchOthers.MaxTrim - Eps));
            Assert.That(high, Is.LessThanOrEqualTo(1 + MatchOthers.MaxTrim + Eps));
            Assert.That(Math.Abs(at6), Is.LessThan(0.25), "settled within 3 s");
        }

        // --- what is not kept ------------------------------------------------------------------------------------------

        [Test]
        public void OldAndRepeatedSnapshotsAndYourOwnSlotAreDropped()
        {
            var m = new MatchOthers();
            m.OnWelcome(Welcome(0, 2, you: 4), 0);
            Assert.That(m.OnSnapshot(Snap(100, new[] { O(1, 0, 0, 0), O(4, 3, 0, 3), O(1, 9, 9, 9), O(2, 1, 0, 0) }), 1000), Is.True);
            Assert.That(m.Dropped, Is.EqualTo(2), "your own slot is never another, and a slot listed twice keeps its first");
            Assert.That(m.OnSnapshot(Snap(100, new[] { O(1, 5, 0, 0) }), 1010), Is.False, "a repeated tick (a reconnect's first)");
            Assert.That(m.OnSnapshot(Snap(98, new[] { O(1, 5, 0, 0) }), 1020), Is.False);
            Assert.That(m.Stale, Is.EqualTo(2));
            Assert.That(m.Snapshots, Is.EqualTo(1));
            m.Advance(1030);
            Assert.That(m.Count, Is.EqualTo(2));
            Assert.That(Get(m, 1).X, Is.EqualTo(0));
            Assert.That(m.TryGet(4, out _), Is.False);
        }

        [Test]
        public void AReconnectKeepsTheBufferARestartedRoomsWelcomeStartsItAgain()
        {
            MatchOthers m = Started(100, new[] { O(1, 0, 0, 0) });
            m.OnSnapshot(Snap(102, new[] { O(1, 0.25, 0, 0) }), OnTime(102));
            m.Advance(When(101, 100));
            // a reconnect: the room's tick went on
            Assert.That(m.OnWelcome(Welcome(160), When(110, 100)), Is.True);
            Assert.That(m.KeptCount, Is.EqualTo(2));
            Assert.That(m.Restarts, Is.EqualTo(0));
            m.Advance(When(111, 100));
            MatchShownFighter f = Get(m, 1);
            Assert.That(f.How, Is.EqualTo(MatchShownHow.Stopped));
            Assert.That(f.X, Is.EqualTo(0.25 + 0.125 * m.LimitTicks).Within(1e-6), "the limit past 102");
            m.OnSnapshot(Snap(160, new[] { O(1, 6, 0, 0) }), When(112, 100));
            m.Advance(When(112.5, 100));
            Assert.That(m.Cuts, Is.EqualTo(0), "one frame far off is no cut");
            Assert.That(Get(m, 1).X, Is.EqualTo(0.25 + 0.125 * m.LimitTicks).Within(1e-6), "still stopped: nothing slides toward 160, a gap away");
            double cutAt = When(114, 100);
            m.OnSnapshot(Snap(162, new[] { O(1, 6.25, 0, 0) }), cutAt);
            m.Advance(cutAt);
            Assert.That(m.Cuts, Is.EqualTo(1), "two frames in a row far off: the drawing goes to the new snapshots");
            Assert.That(m.RenderTick, Is.EqualTo(162 - Interp).Within(1e-6));
            f = Get(m, 1);
            Assert.That(f.How, Is.EqualTo(MatchShownHow.Stopped), "between 102 and 160, a gap apart: nothing is known between");
            Assert.That(f.X, Is.EqualTo(0.25 + 0.125 * m.LimitTicks).Within(1e-6));
            m.Advance(cutAt + (160.01 - (162 - Interp)) * TickMs);
            f = Get(m, 1);
            Assert.That(f.How, Is.EqualTo(MatchShownHow.Interpolated), "past 160: between the new snapshots");
            Assert.That(f.X, Is.EqualTo(6.00125).Within(1e-6));

            // a restarted room: its tick went on from its save, behind what was kept
            Assert.That(m.OnWelcome(Welcome(140), When(120, 100)), Is.True);
            Assert.That(m.Restarts, Is.EqualTo(1));
            Assert.That(m.KeptCount, Is.EqualTo(0));
            m.Advance(When(121, 100));
            Assert.That(m.Count, Is.EqualTo(0));
            Assert.That(double.IsNaN(m.RenderTick), Is.True);
            Assert.That(m.OnSnapshot(Snap(141, new[] { O(1, -3, 0, 0) }), When(122, 100)), Is.True, "older than before: a new timeline");
            m.Advance(When(122, 100));
            Assert.That(m.RenderTick, Is.EqualTo(141 - Interp).Within(1e-6));
            Assert.That(Get(m, 1).X, Is.EqualTo(-3));
        }

        // --- the view the INPUT carries --------------------------------------------------------------------------------

        [Test]
        public void TheRenderTimeIsTheViewTheInputCarries()
        {
            // the drawing at 101.3 (between 100 and 102): the INPUT says 101 and 77/256 (the packer takes it from
            // MatchInputSample.ViewTick; MatchOthersSimTests checks that the room hears it)
            MatchOthers m = Started(100, new[] { O(1, 0, 0, 0) });
            m.OnSnapshot(Snap(102, new[] { O(1, 0.25, 0, 0) }), OnTime(102));
            m.Advance(When(101.3, 100));
            MatchInputLimits.View(m.RenderTick, out uint tick, out byte frac);
            Assert.That(tick, Is.EqualTo(101));
            Assert.That(frac, Is.EqualTo(77));
            Assert.That(Get(m, 1).X, Is.EqualTo(0.1625).Within(1e-6), "what the player sees at that view");
        }

        // --- no garbage ------------------------------------------------------------------------------------------------

        static long Allocated(Action body, int times)
        {
            body();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < times; i++) body();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        [Test, Category("NotOnThePhone")]   // (IL2CPP counts no thread's allocations)
        public void NothingIsAllocatedPerSnapshotOrFrame()
        {
            // A squad's frame: a snapshot every other frame with 7 others (one hidden now and then, one moved by the room
            // now and then, some firing) and 2 frags, Advance every frame; every 300th frame the line stops for 40 frames
            // (carry-on, then stopped), every 1000th the room's clock falls 20 ticks behind (a cut).
            var m = new MatchOthers();
            m.OnWelcome(Welcome(0, 2, you: 0), 0);
            var s = new MatchSnapshot();
            int k = 0;
            uint tick = 100, behind = 0;
            double now = 0;
            Action frame = () =>
            {
                k++;
                now += TickMs;
                bool frozen = k % 300 >= 260;
                if (k % 1000 == 0) behind += 20;
                if (k % 2 == 0 && !frozen)
                {
                    tick = (uint)(now / TickMs) + 100 - behind;
                    s.Clear();
                    s.Tick = tick;
                    for (int i = 0; i < 7; i++)
                    {
                        if (i == 3 && k % 60 < 20) continue;
                        ref MatchOther o = ref s.Others[s.OtherCount++];
                        o.Slot = (byte)(i + 1);
                        o.X = (short)(tick * 6 + i * 100);
                        o.Z = (short)(i * 50);
                        o.Yaw = (ushort)(tick * 300);
                        o.Flags = (ushort)(OtherFlags.Seen | (k % 7 == i ? OtherFlags.Fired : 0) | (k % 500 == 0 ? OtherFlags.MovedByRoom : 0));
                    }
                    s.FragCount = 2;
                    s.Frags[0] = new MatchFrag { Id = 5, X = (short)tick, Y = 64 };
                    s.Frags[1] = new MatchFrag { Id = (byte)(k / 200), X = 0, Y = (short)(tick % 128) };
                    m.OnSnapshot(s, now);
                }
                m.Advance(now);
                for (int i = 0; i < m.Count; i++) if (m[i].X > 1e9) throw new InvalidOperationException();
                if (m.TryGet(2, out MatchShownFighter f) && f.Z > 1e9) throw new InvalidOperationException();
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
            // (and the frames did what a match's do)
            Assert.That(m.Snapshots, Is.GreaterThan(4000));
            Assert.That(m.ShownInterpolated, Is.GreaterThan(30000));
            Assert.That(m.ShownExtrapolated, Is.GreaterThan(100));
            Assert.That(m.ShownStopped, Is.GreaterThan(100));
            Assert.That(m.Cuts, Is.GreaterThan(5));
        }

        [Test]
        public void ResetForgetsTheMatch()
        {
            MatchOthers m = Started(100, new[] { O(1, 0, 0, 0) });
            m.OnSnapshot(Snap(102, new[] { O(1, 0.25, 0, 0) }), OnTime(102));
            m.Advance(When(101, 100));
            m.Reset();
            Assert.That(m.Welcomed, Is.False);
            Assert.That(m.KeptCount + m.Count + m.FragCount + m.Snapshots, Is.EqualTo(0));
            Assert.That(m.Frames + m.ShownInterpolated + m.ShownHeld, Is.EqualTo(0));
            Assert.That(double.IsNaN(m.RenderTick), Is.True);
            m.Advance(When(102, 100));
            Assert.That(m.Count, Is.EqualTo(0));
            Assert.That(m.OnSnapshot(Snap(104, new[] { O(1, 0, 0, 0) }), When(103, 100)), Is.False, "no WELCOME of the new match yet");
            // and a new match runs as the first did
            Assert.That(m.OnWelcome(Welcome(5, 3), 0), Is.True);
            Assert.That(m.InterpTicks, Is.EqualTo(MatchProtocol.InterpTicks(3)));
            Assert.That(m.OnSnapshot(Snap(9, new[] { O(2, 1, 0, 1) }), 50), Is.True);
            m.Advance(50);
            Assert.That(m.RenderTick, Is.EqualTo(9 - MatchProtocol.InterpTicks(3)).Within(Eps));
            Assert.That(Get(m, 2).X, Is.EqualTo(1));
        }
    }
}
