// Tests only: Assets/WolfArena/Tests/Net.Protocol/Match/MatchOwnFighterBetweenTicksTests.cs. The own fighter drawn
// BETWEEN TWO TICKS (MatchOwnFighter.Advance with MatchClock.Fraction): the prediction moves in whole 1/60 s ticks, the
// screen at 30, 45, 60, 90 or 120 Hz, or at 60 with frames of uneven length, and the picture must move by the time that
// passed in every frame: a screen shows its frames evenly, however late in each the phone reads its clock. A running fighter through the client's own clock, packer, prediction and own fighter (in
// MatchClient.Frame's order) against a small honest room (the same movement step at 60 Hz, a snapshot every 2 ticks, a
// steady line): without the blend a 120 Hz screen shows it standing still in half of its frames and jumping 7.7 cm in
// the others. And the blend's rules one by one: from the place before the newest tick to the one after it, never past
// it; an honest snapshot moves nothing, at any moment between two ticks; a push is smoothed from what the screen showed;
// a cut is at once.
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Net.Protocol.Tests.Match
{
    [Category("Golden")]
    public class MatchOwnFighterBetweenTicksTests
    {
        const double TickMs = 1000.0 / 60;

        static MotionWorld Floor()
        {
            var w = new MotionWorld();
            w.AddBox(new GVec3(0f, -0.5f, 0f), new GVec3(6000f, 0.5f, 6000f), 0f);
            return w;
        }

        static MatchWelcome Welcome(uint tick) => new MatchWelcome {
            Proto = 1, Map = MatchProtocol.MapCargoCage, TickHz = 60, SnapEvery = 2, InputBatch = 2, Hp = 200, Speed = 100, Jump = 100,
            Tick = tick, NextSeq = 1,
        };

        static MatchSelf MeOf(in FighterMotionState s) => new MatchSelf {
            X = s.Position.x, Y = s.Position.y, Z = s.Position.z,
            Vx = s.Velocity.x, Vy = s.Velocity.y, Vz = s.Velocity.z,
            FloorNx = s.FloorNormal.x, FloorNy = s.FloorNormal.y, FloorNz = s.FloorNormal.z,
            Stance = MatchStance.Stand,
            Flags = (byte)(MeFlags.Alive | (s.OnFloor ? MeFlags.OnFloor : 0)),
            SinceShotS = double.NaN, Hp = 200, Hand = MatchKit.Gun, GunMag = 30, GunReserve = -1, SideMag = 12, SideReserve = -1,
            Partner = MatchProtocol.None,
        };

        static FighterMotionState Standing()
        {
            WeaponDef ar = Weapons.Def("ar");
            return new FighterMotionState {
                OnFloor = true, FloorNormal = new GVec3(0f, 1f, 0f), Stance = Stance.Stand, Alive = true,
                MoveMult = Weapons.MoveMult(ar), FireMove = ar.FireMove, RuleSpeed = 1, RuleJump = 1,
            };
        }

        sealed class Line : IMatchInputSink
        {
            public bool Went;
            public void SendInput(ReadOnlySpan<byte> message) => Went = true;
        }

        struct Down
        {
            public double At;
            public bool Pong;
            public uint A, B;
            public byte Queue;
            public MatchSelf Me;
        }

        struct Up
        {
            public double At;
            public bool Ping;
            public uint Seq;
            public MatchInputTick Tick;
        }

        // What the screen showed from 5 s on: per frame, how far the fighter moved less how far it runs in a frame's time.
        struct Shown
        {
            public int Frames, Still, Back, Past;
            public double Worst;            // metres
            public override string ToString() => string.Format(CultureInfo.InvariantCulture,
                "{0} frames: at most {1:0.000} cm off an even run, {2} standing still, {3} backwards, {4} past the newest tick",
                Frames, Worst * 100, Still, Back, Past);
        }

        // The stick forward for `seconds` on a screen of `hz` (from 8 s on of `later`), each frame read up to `uneven` ms
        // late, every `leftOut`th one left out, a round trip of 60 ms.
        static Shown Play(double hz, double uneven, bool blend, double seconds = 15, double later = 0, int leftOut = 0)
        {
            var random = new Random(5);
            const double half = 30, room0 = -37.3;
            MotionWorld roomWorld = Floor();
            var clock = new MatchClock();
            var line = new Line();
            var packer = new MatchInputPacker(clock, line);
            var own = new MatchOwnFighter(new MatchPrediction(Floor()));
            uint RoomTick(double t) => (uint)(1000 + (long)Math.Floor((t - room0) / TickMs));
            MatchWelcome w = Welcome(RoomTick(0));
            long d = w.Tick;
            clock.OnWelcome(in w, half, -half);
            own.OnWelcome(in w);
            var down = new Queue<Down>();
            var up = new Queue<Up>();
            var waiting = new List<Up>();
            var held = new Dictionary<uint, MatchInputTick>();
            FighterMotionState st = Standing();
            MatchInputTick last = default;
            uint stepped = 0, done = RoomTick(0);
            var stick = new MatchInputSample { MoveY = 1 };
            double z = double.NaN, then = 0, even = half;
            double speed = FighterMotion.RUN_SPEED * st.MoveMult;
            var shown = new Shown();
            for (int frame = 1; ; frame++)
            {
                even += 1000 / (later > 0 && even > 8000 ? later : hz);
                if (leftOut > 0 && frame % leftOut == 0) continue;
                double now = even + random.NextDouble() * uneven;
                if (now > seconds * 1000) break;
                for (uint t = done + 1; t <= RoomTick(now); t++)
                {
                    double at = room0 + (t - 1000) * TickMs;
                    while (up.Count > 0 && up.Peek().At <= at)
                    {
                        Up m = up.Dequeue();
                        if (m.Ping) down.Enqueue(new Down { At = at + half, Pong = true, A = m.Seq, B = t });
                        else if (m.Seq > stepped) held[m.Seq] = m.Tick;
                    }
                    long seq = t - d;
                    if (seq >= 1)
                    {
                        if (held.TryGetValue((uint)seq, out MatchInputTick it)) last = it;
                        held.Remove((uint)seq);
                        MatchStepInput inp = MatchInputLimits.Read(in last);
                        st.AimYaw = MatchQuant.YawOf16(last.Yaw);
                        st.MoveDir = new GVec2((float)inp.MoveX, (float)inp.MoveY);
                        st = FighterMotion.Step(st, roomWorld);
                        stepped = (uint)seq;
                    }
                    if (t % 2 == 0) down.Enqueue(new Down { At = at + half, A = t, B = stepped, Queue = (byte)held.Count, Me = MeOf(in st) });
                    done = t;
                }
                // the phone's frame, in MatchClient.Frame's order
                while (down.Count > 0 && down.Peek().At <= now)
                {
                    Down m = down.Dequeue();
                    if (m.Pong) clock.OnPong(m.A, m.B, now);
                    else
                    {
                        clock.OnSnapshot(m.A, m.B, m.Queue, now);
                        own.OnSnapshot(in m.Me, m.B, MatchPhase.Fight, now);
                    }
                }
                if (clock.TryPing(now, out uint ping)) up.Enqueue(new Up { At = now + half, Ping = true, Seq = ping });
                for (int due = packer.Begin(now); due > 0; due--)
                {
                    MatchInputTick t = packer.Add(in stick);
                    own.Sent(packer.LastSeq, in t, now);
                    waiting.Add(new Up { At = now + half, Seq = packer.LastSeq, Tick = t });
                    if (!line.Went) continue;
                    line.Went = false;
                    foreach (Up m in waiting) up.Enqueue(m);
                    waiting.Clear();
                }
                if (blend) own.Advance(now, clock.Fraction);
                else own.Advance(now);
                if (now > 5000)
                {
                    if (!double.IsNaN(z))
                    {
                        double moved = z - own.Z;       // (forward is Godot's -Z)
                        shown.Frames++;
                        // (another rate is known after some frames of it)
                        if (later == 0 || even < 8000 || even > 9000)
                            shown.Worst = Math.Max(shown.Worst, Math.Abs(moved - speed * (even - then) / 1000));
                        if (moved < 1e-6) shown.Still++;
                        if (moved < -1e-6) shown.Back++;
                    }
                    if (own.Z < own.TruthZ - 1e-6) shown.Past++;
                    z = own.Z;
                }
                then = even;
            }
            return shown;
        }

        [TestCase(120, 0)]
        [TestCase(90, 0, Category = "NotOnThePhone")]   // (repeats: the app's other tests run its code)
        [TestCase(90, 2, Category = "NotOnThePhone")]
        [TestCase(60, 0)]
        [TestCase(60, 4, Category = "NotOnThePhone")]
        [TestCase(45, 2)]
        [TestCase(30, 2, Category = "NotOnThePhone")]
        public void ARunningFighterMovesByTheTimeThatPassedInEveryFrame(double hz, double uneven)
        {
            Shown whole = Play(hz, uneven, false), between = Play(hz, uneven, true);
            TestContext.WriteLine(hz + " Hz, uneven by " + uneven + " ms: whole ticks: " + whole + "; between them: " + between);
            Assert.That(between.Frames, Is.GreaterThan(290));
            Assert.That(between.Still, Is.EqualTo(0), between.ToString());
            Assert.That(between.Back, Is.EqualTo(0), between.ToString());
            Assert.That(between.Past, Is.EqualTo(0), "never ahead of the newest input tick");
            // (the clock's own trim: 2 % at most of a frame's way; and a tenth of a late reading: MatchClock's SteadyPull)
            Assert.That(between.Worst, Is.LessThan(0.02 * FighterMotion.RUN_SPEED / hz + 0.1 * FighterMotion.RUN_SPEED * uneven / 1000 + 0.001),
                between.ToString());
            if (hz > 60) Assert.That(whole.Still, Is.GreaterThan(whole.Frames / 4), "what the blend is for: " + whole);
        }

        // The screen goes from one rate to another (a warm phone's, the setting), or leaves a frame out now and then: the
        // picture still moves by the time between the frames shown.
        [TestCase(90, 60, 0)]
        [TestCase(60, 90, 0, Category = "NotOnThePhone")]   // (repeats: the app's other tests run its code)
        [TestCase(120, 72, 0, Category = "NotOnThePhone")]
        [TestCase(60, 30, 0, Category = "NotOnThePhone")]
        [TestCase(90, 90, 7)]
        [TestCase(60, 60, 3)]
        public void AScreenOfAnotherRateAndFramesLeftOutAreFollowed(double hz, double later, int leftOut)
        {
            Shown s = Play(hz, 1.5, true, 15, later, leftOut);
            TestContext.WriteLine(hz + " then " + later + " Hz, every " + leftOut + "th left out: " + s);
            Assert.That(s.Still, Is.EqualTo(0), s.ToString());
            Assert.That(s.Back, Is.EqualTo(0), s.ToString());
            Assert.That(s.Past, Is.EqualTo(0), s.ToString());
            // (frames left out: the clock samples up to a sixth of a tick more or less ahead: THE FRAME'S SWING)
            Assert.That(s.Worst, Is.LessThan(0.02 * FighterMotion.RUN_SPEED / Math.Min(hz, later) + (leftOut > 0 ? 0.012 : 0.002)), s.ToString());
        }

        // ------------------------------------------------------------------ the rules

        static MatchInputTick Forward => new MatchInputTick { MoveY = 127, Hand = (byte)MatchKit.Gun };

        // a fighter running forward: YOUR STATE acks tick 10, ticks 11 to `newest` are predicted
        static MatchOwnFighter Running(uint newest, out MatchPrediction p, out MatchSelf from)
        {
            p = new MatchPrediction(Floor());
            var own = new MatchOwnFighter(p);
            MatchWelcome w = Welcome(100);
            own.OnWelcome(in w);
            MatchInputTick t = Forward;
            for (uint seq = 10; seq <= newest; seq++) own.Sent(seq, in t, 0);
            FighterMotionState s = Standing();
            s.Velocity = new GVec3(0f, 0f, -4f);
            from = MeOf(in s);
            own.OnSnapshot(in from, 10, MatchPhase.Fight, 0);
            Assert.That(own.Predicted, Is.True);
            return own;
        }

        [Test]
        public void ThePictureGoesFromThePlaceBeforeTheNewestTickToTheOneAfterIt()
        {
            MatchOwnFighter own = Running(16, out MatchPrediction p, out _);
            Assert.That(own.Z, Is.EqualTo(own.TruthZ), "with no fraction: the truth");
            double before = p.Before.z, after = own.TruthZ;
            Assert.That(before - after, Is.InRange(0.05, 0.09), "a tick's run");
            own.Advance(0, 0);
            Assert.That(own.Z, Is.EqualTo(before).Within(1e-9));
            own.Advance(0, 0.25);
            Assert.That(own.Z, Is.EqualTo(before + (after - before) * 0.25).Within(1e-9));
            own.Advance(0, 1);
            Assert.That(own.Z, Is.EqualTo(after), "to the bit");
            own.Advance(0, 1.7);
            Assert.That(own.Z, Is.EqualTo(after), "never past it");
            double earlier = p.BeforeThat.z;
            Assert.That(earlier - before, Is.InRange(0.05, 0.09), "and the tick before");
            own.Advance(0, -0.25);
            Assert.That(own.Z, Is.EqualTo(before + (earlier - before) * 0.25).Within(1e-9), "a little before that tick");
            own.Advance(0, -3);
            Assert.That(own.Z, Is.EqualTo(earlier).Within(1e-9));
            Assert.That(own.OffsetNow, Is.EqualTo(0), "no correction in it");
            // the next tick: from there on
            MatchInputTick t = Forward;
            own.Sent(17, in t, 16);
            own.Advance(16, 0);
            Assert.That(own.Z, Is.EqualTo(after).Within(1e-9), "the picture goes on from where it was");
        }

        [Test]
        public void AnHonestSnapshotMovesNothingAtAnyMomentBetweenTwoTicks()
        {
            // the room steps the same ticks: YOUR STATE after tick 12, 14, 16 (the newest) is the prediction's own place
            foreach (double fraction in new[] { -0.6, -0.1, 0.0, 0.3, 0.8, 1.0 })
            {
                MatchOwnFighter own = Running(16, out MatchPrediction p, out MatchSelf me);
                var room = new MatchPrediction(Floor());
                MatchWelcome w = Welcome(100);
                room.OnWelcome(in w);
                MatchInputTick t = Forward;
                room.Sent(10, in t);
                Assert.That(room.OnSnapshot(in me, 10, MatchPhase.Fight), Is.True);
                own.Advance(0, fraction);
                double z = own.Z;
                for (uint ack = 11; ack <= 16; ack++)
                {
                    room.Sent(ack, in t);
                    if (ack % 2 != 0) continue;
                    MatchSelf next = MeOf(in room.State);
                    own.OnSnapshot(in next, ack, MatchPhase.Fight, ack);
                    Assert.That(own.Z, Is.EqualTo(z).Within(1e-5), "fraction " + fraction + ", the ack of tick " + ack);
                    Assert.That(own.LargestSmoothed, Is.LessThan(1e-5));
                }
            }
        }

        [Test]
        public void APushIsSmoothedFromWhatTheScreenShowedAndACutIsAtOnce()
        {
            MatchOwnFighter own = Running(16, out _, out MatchSelf me);
            own.Advance(0, 0.5);
            double x = own.X, z = own.Z;
            me.X += 0.3;                        // the room pushed the fighter 30 cm aside
            own.OnSnapshot(in me, 10, MatchPhase.Fight, 0);
            Assert.That(own.X, Is.EqualTo(x).Within(1e-6), "the screen stays");
            Assert.That(own.Z, Is.EqualTo(z).Within(1e-6));
            Assert.That(own.LargestSmoothed, Is.EqualTo(0.3).Within(1e-6), "the push alone, not the tick's way");
            own.Advance(50, 0.5);
            Assert.That(own.X, Is.EqualTo(0.15).Within(1e-6), "half of it after 50 ms");
            own.Advance(100, 0.5);
            Assert.That(own.X, Is.EqualTo(0.3).Within(1e-6));
            int cuts = own.Cuts;
            me.X += 5;
            own.OnSnapshot(in me, 10, MatchPhase.Fight, 100);
            Assert.That(own.Cuts, Is.EqualTo(cuts + 1));
            Assert.That(own.X, Is.EqualTo(5.3).Within(1e-6), "over 2 m: at once");
        }
    }
}
