// sp-net lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Match/MatchOwnFighterPredictionTests.cs. MatchOwnFighter
// with its prediction (STEP 2a: MatchPrediction, design/MATCH_SERVER.txt PREDICTION AND RECONCILIATION), on a flat floor
// of the test's own: before a YOUR STATE nothing is predicted; from one, the fighter is YOUR STATE stepped through the
// input ticks sent after its ack_seq (motion.js stepMove's port, FighterMotion, as the room steps it) and on through each
// tick sent, shown at once (no smoothing of its own moves); a snapshot of an honest phone leaves the truth where it was;
// a push of the room's is smoothed over 100 ms, over 2 m or moved by the room a cut; a seq given again or one skipped
// starts again from YOUR STATE (a skipped one as the room repeats it: the held buttons only); nothing is predicted dead,
// in the lobby, without the ack's own tick or on another map, and the readouts are YOUR STATE's then; a jump and a
// crouch show at once; lying, the step's lying body is the prediction's own, with FighterMotion's body rules off and
// their state neutral, a replay YOUR STATE's alone; against the loopback room the client keeps the prediction on its
// newest tick, and after a lost line and the way back on the same client (RECONNECT) predicts again from the new
// socket's own ticks; of the snapshots one frame reads (a line that stood still) only the last is replayed, but for a
// round's place; a shield wall stops the fighter where the room's own stops it, from the room's WALL to its WALL_GONE, and
// a lying one's head too, also when it has the boxes' places of one that is gone; another fighter stands in its way where
// the last snapshot saw him, and no longer than that; nothing allocated.
// Where the prediction and the room's own code agree is MatchPredictionGoldenTests' and MatchPredictionBodiesGoldenTests'.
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
    public class MatchOwnFighterPredictionTests
    {
        const double FrameMs = 1000.0 / 60;
        const sbyte Full = 127;

        static object sink;

        // a floor 120 m square, its top at y = 0 (the world's layer)
        static MotionWorld Floor()
        {
            var w = new MotionWorld();
            w.AddBox(new GVec3(0f, -0.5f, 0f), new GVec3(60f, 0.5f, 60f), 0f);
            return w;
        }

        static MatchWelcome Welcome(byte map = MatchProtocol.MapCargoCage) => new MatchWelcome {
            Proto = 1, Map = map, TickHz = 60, SnapEvery = 2, InputBatch = 2, Hp = 200, Speed = 100, Jump = 100,
        };

        // YOUR STATE: standing still on the floor at (x, 0, z), the ar in hand (weapon 0), nothing pressed long ago
        static MatchSelf Me(double x, double z, byte flags = MeFlags.Alive | MeFlags.OnFloor, bool moved = false) => new MatchSelf {
            X = x, Y = 0, Z = z,
            FloorNy = (flags & MeFlags.OnFloor) != 0 ? 1 : 0,
            Stance = MatchStance.Stand,
            Flags = flags,
            SinceShotS = double.NaN,
            Hp = 200,
            Hand = MatchKit.Gun,
            Gun = 0,
            GunMag = 30,
            GunReserve = -1,
            SideMag = 12,
            SideReserve = -1,
            Medkits = 2,
            Partner = MatchProtocol.None,
            Extra = moved ? MeFlags.ExtraMovedByRoom : (byte)0,
        };

        // the room's YOUR STATE of a fighter in state `s` (an honest room: its own step's numbers, as the wire carries them)
        static MatchSelf MeOf(in FighterMotionState s)
        {
            MatchSelf me = Me(s.Position.x, s.Position.z, (byte)(MeFlags.Alive | (s.OnFloor ? MeFlags.OnFloor : 0)));
            me.Y = s.Position.y;
            me.Vx = s.Velocity.x;
            me.Vy = s.Velocity.y;
            me.Vz = s.Velocity.z;
            me.FloorNx = s.FloorNormal.x;
            me.FloorNy = s.FloorNormal.y;
            me.FloorNz = s.FloorNormal.z;
            return me;
        }

        static MatchInputTick Tick(sbyte mx, sbyte my, ushort buttons = 0, MatchStance stance = MatchStance.Stand, double yaw = 0) =>
            new MatchInputTick {
                MoveX = mx, MoveY = my, Yaw = MatchQuant.Yaw16(yaw), Buttons = buttons, Hand = (byte)MatchKit.Gun, Stance = (byte)stance,
            };

        // the room's step for a standing fighter with the ar in hand and nothing pressed (rules.js _fighterStep: the look,
        // the stick, motion.js stepMove), from YOUR STATE: the test's own count of what the prediction must give
        static FighterMotionState From(in MatchSelf me)
        {
            WeaponDef ar = Weapons.Def("ar");
            return new FighterMotionState {
                Position = new GVec3((float)me.X, (float)me.Y, (float)me.Z),
                Velocity = new GVec3((float)me.Vx, (float)me.Vy, (float)me.Vz),
                FloorNormal = new GVec3((float)me.FloorNx, (float)me.FloorNy, (float)me.FloorNz),
                OnFloor = me.OnFloor,
                Stance = Stance.Stand,
                Alive = true,
                MoveMult = Weapons.MoveMult(ar),
                FireMove = ar.FireMove,
                RuleSpeed = 1,
                RuleJump = 1,
            };
        }

        static void StepOn(ref FighterMotionState s, MotionWorld w, in MatchInputTick t)
        {
            MatchStepInput inp = MatchInputLimits.Read(in t);
            s.AimYaw = MatchQuant.YawOf16(t.Yaw);
            s.MoveDir = new GVec2((float)inp.MoveX, (float)inp.MoveY);
            s = FighterMotion.Step(s, w);
        }

        static void Same(in GVec3 a, in GVec3 b, string what)
        {
            Assert.That(a.x, Is.EqualTo(b.x), what + ": x");
            Assert.That(a.y, Is.EqualTo(b.y), what + ": y");
            Assert.That(a.z, Is.EqualTo(b.z), what + ": z");
        }

        static string F(double v) => v.ToString("0.0000", CultureInfo.InvariantCulture);

        // a fighter predicted on the floor: ticks 0 .. 9 sent standing still, then YOUR STATE at (0, 0, 0) acked at 5
        static MatchOwnFighter Predicting(MotionWorld w, out MatchPrediction p, double now = 0)
        {
            p = new MatchPrediction(w);
            var own = new MatchOwnFighter(p);
            own.OnWelcome(Welcome());
            for (uint seq = 0; seq < 10; seq++) own.Sent(seq, Tick(0, 0), now);
            Assert.That(own.Has, Is.False);
            Assert.That(own.Predicted, Is.False, "nothing before a YOUR STATE");
            own.OnSnapshot(Me(0, 0), 5, MatchPhase.Fight, now);
            Assert.That(own.Predicted, Is.True);
            Assert.That(p.Predicting, Is.True);
            Assert.That(p.Seq, Is.EqualTo(9u), "stepped through 6 .. 9, the ticks the room had not");
            return own;
        }

        [Test]
        public void TheFighterRunsAheadOfYourStateThroughTheTicksSentAndIsShownThereAtOnce()
        {
            MotionWorld w = Floor();
            MatchOwnFighter own = Predicting(w, out MatchPrediction p);
            Assert.That(own.Cuts, Is.EqualTo(1), "the first YOUR STATE: a cut");
            Assert.That(own.TruthX, Is.EqualTo(0.0));
            Assert.That(own.TruthZ, Is.EqualTo(0.0), "standing still: where YOUR STATE is");
            FighterMotionState want = From(Me(0, 0));
            for (uint seq = 6; seq < 10; seq++) StepOn(ref want, w, Tick(0, 0));
            double now = 0;
            for (uint seq = 10; seq < 40; seq++)
            {
                now += FrameMs;
                MatchInputTick t = Tick(0, Full);
                own.Sent(seq, in t, now);
                StepOn(ref want, w, in t);
                Same(p.State.Position, want.Position, "tick " + seq + ": the room's step");
                Same(p.State.Velocity, want.Velocity, "tick " + seq + ": its velocity");
                Assert.That(own.TruthX, Is.EqualTo((double)want.Position.x));
                Assert.That(own.TruthZ, Is.EqualTo((double)want.Position.z));
                Assert.That(own.X, Is.EqualTo(own.TruthX), "shown at once: the fighter's own move is no correction");
                Assert.That(own.Z, Is.EqualTo(own.TruthZ));
            }
            TestContext.WriteLine("30 ticks of the stick: " + F(-own.Z) + " m along -Z, " + F(-p.State.Velocity.z) + " m/s");
            Assert.That(own.Z, Is.LessThan(-1.0), "yaw 0 faces -Z: the run took it there");
            Assert.That(own.X, Is.EqualTo(0.0).Within(1e-6));
            Assert.That(own.Corrections + own.Cuts, Is.EqualTo(1), "only the first YOUR STATE's cut");
            Assert.That(own.Vz, Is.EqualTo((double)p.State.Velocity.z), "the velocity drawn is the prediction's");
            Assert.That(own.OnFloor, Is.True);
            Assert.That(p.Replays, Is.EqualTo(1));
            Assert.That(p.Steps, Is.EqualTo(4 + 30));
            Assert.That(p.WallSteps, Is.EqualTo(0), "nothing but the floor");
        }

        [Test]
        public void AnHonestPhonesSnapshotLeavesTheTruthWhereItWas()
        {
            MotionWorld w = Floor();
            MatchOwnFighter own = Predicting(w, out MatchPrediction p);
            FighterMotionState room = From(Me(0, 0));
            for (uint seq = 6; seq < 10; seq++) StepOn(ref room, w, Tick(0, 0));
            double now = 0;
            uint acked = 9;
            for (uint seq = 10; seq < 70; seq++)
            {
                now += FrameMs;
                MatchInputTick t = Tick(seq % 20 < 10 ? Full : (sbyte)-40, Full, 0, MatchStance.Stand, 0.01 * seq);
                own.Sent(seq, in t, now);
                if (seq % 2 == 1 && seq >= 15)
                {
                    // the room steps up to 5 ticks behind the phone and sends its YOUR STATE with its ack
                    while (acked < seq - 5)
                    {
                        acked++;
                        StepOn(ref room, w, Tick(acked % 20 < 10 ? Full : (sbyte)-40, Full, 0, MatchStance.Stand, 0.01 * acked));
                    }
                    double tx = own.TruthX, tz = own.TruthZ;
                    own.OnSnapshot(MeOf(in room), acked, MatchPhase.Fight, now);
                    Assert.That(own.TruthX, Is.EqualTo(tx), "ack " + acked + ": the truth where it was");
                    Assert.That(own.TruthZ, Is.EqualTo(tz));
                }
            }
            Assert.That(own.Corrections, Is.EqualTo(0), "never a correction");
            Assert.That(own.Cuts, Is.EqualTo(1), "the first YOUR STATE's only");
            Assert.That(own.OffsetNow, Is.EqualTo(0.0));
            Assert.That(own.X, Is.EqualTo(own.TruthX));
            Assert.That(p.Replays, Is.EqualTo(1 + 28), "one for each snapshot");
        }

        // fighter.gd _ease_off (EASE_S) and player.gd _nudged: lying down right beside cover the rules move the fighter a few
        // centimetres to where it fits. It is there on that tick; the drawing, body and camera, starts from where it was and
        // eases over within a quarter of a second, and no snapshot starts it again.
        [Test]
        public void ANudgeForRoomIsDrawnOverAQuarterOfASecond([Values(true, false)] bool snapshots)
        {
            MotionWorld w = Floor();
            w.AddBox(new GVec3(1.46f, 1.5f, 0f), new GVec3(1f, 1.5f, 6f), 0f);     // a wall to its right, 0.46 m from its middle
            MatchOwnFighter own = Predicting(w, out MatchPrediction p);
            MatchInputTick lie = Tick(0, 0, 0, MatchStance.Prone);
            MatchSelf me = Me(0, 0);
            double t0 = 1000, by = 0;
            for (uint i = 0; i < 24; i++)
            {
                uint seq = 10 + i;
                double now = t0 + i * FrameMs, was = own.X;
                own.Sent(seq, in lie, now);
                own.Advance(now, 0);
                if (i == 0)
                {
                    by = own.TruthX;
                    TestContext.WriteLine("moved by " + F(by) + " m");
                    Assert.That(p.State.Stance, Is.EqualTo(Stance.Prone));
                    Assert.That(-by, Is.InRange(0.04, 0.09), "NUDGE_MAX: moved off the wall, no farther");
                    Assert.That(own.X, Is.EqualTo(0).Within(1e-6), "drawn where it was");
                    own.Sent(seq, in lie, now);         // (the clock gives a tick again)
                    own.Advance(now, 0);
                    Assert.That(own.X, Is.EqualTo(0).Within(1e-6), "no second ease");
                }
                Assert.That(own.TruthX, Is.EqualTo(by), "moved once");
                // smoothstep's steepest, 1.5 / EASE_S, in a frame
                Assert.That(Math.Abs(own.X - was), Is.LessThan(-by * 1.5 * FrameMs / 250 + 1e-6), "frame " + i);
                double t = Math.Min((now - t0) / 250, 1), left = 1 - t * t * (3 - 2 * t);
                Assert.That(own.X, Is.EqualTo(by - by * left).Within(1e-6), "frame " + i + ": _draw_offsets' smoothstep");
                Assert.That(own.Z, Is.EqualTo(0).Within(1e-6));
                if (snapshots && i % 2 == 1)
                {
                    // an honest room, 6 ticks behind the phone: before the nudge's tick, then after it
                    if (seq - 6 >= 10)
                    {
                        me.X = by;
                        me.Stance = MatchStance.Prone;
                        me.StanceLockS = Math.Max(FighterMotion.StanceTime(Stance.Prone) - (seq - 6 - 10) * FighterMotion.Dt, 0);
                    }
                    double x = own.X;
                    own.OnSnapshot(in me, seq - 6, MatchPhase.Fight, now);
                    Assert.That(own.X, Is.EqualTo(x).Within(1e-6), "frame " + i + ": the snapshot moves nothing");
                }
            }
            Assert.That(own.X, Is.EqualTo(own.TruthX), "there, to the bit");
            Assert.That(own.Corrections, Is.EqualTo(0));

            // moved by the room while it eases: a cut, the ease with it
            own.Sent(34, Tick(0, 0), 2000);
            own.Sent(35, in lie, 2016);
            own.OnSnapshot(Me(-20, 5, moved: true), 35, MatchPhase.Fight, 2020);
            Assert.That(own.X, Is.EqualTo(-20));
            Assert.That(own.Z, Is.EqualTo(5));
        }

        [Test]
        public void ThePushOfTheRoomIsSmoothedOver100MsAndOverTwoMetresOrMovedByTheRoomACut()
        {
            MotionWorld w = Floor();
            MatchOwnFighter own = Predicting(w, out MatchPrediction p);
            double now = 0;
            for (uint seq = 10; seq < 20; seq++) own.Sent(seq, Tick(0, Full), now += FrameMs);
            double shownX = own.X, truthZ = own.TruthZ;

            // the room had it 0.3 m to the side at ack 9 (its body rules pushed it): the run goes on from there
            own.OnSnapshot(Me(0.3, 0), 9, MatchPhase.Fight, now);
            Assert.That(own.Corrections, Is.EqualTo(1));
            Assert.That(own.TruthX, Is.EqualTo(0.3).Within(1e-6), "the truth: from where the room had it");
            Assert.That(own.TruthZ, Is.EqualTo(truthZ).Within(1e-5), "the same run");
            Assert.That(own.X, Is.EqualTo(shownX).Within(1e-9), "the screen stays where it was");
            own.Advance(now + MatchOwnFighter.SmoothMs / 2);
            Assert.That(own.OffsetNow, Is.EqualTo(0.15).Within(1e-5), "half of it after 50 ms");
            own.Advance(now + MatchOwnFighter.SmoothMs + 1);
            Assert.That(own.X, Is.EqualTo(own.TruthX), "on the truth after 100 ms");

            // 5 m away: a cut
            own.OnSnapshot(Me(5.3, 0), 9, MatchPhase.Fight, now += 200);
            Assert.That(own.Cuts, Is.EqualTo(2), "over 2 m");
            Assert.That(own.X, Is.EqualTo(own.TruthX), "at once");
            Assert.That(own.TruthX, Is.EqualTo(5.3).Within(1e-6));

            // a new round's spawn (moved by the room), every tick acked: the fighter is where the room put it
            own.OnSnapshot(Me(-23, 0, moved: true), 19, MatchPhase.Prep, now += 200);
            Assert.That(own.Cuts, Is.EqualTo(3), "moved by the room");
            Assert.That(own.MovedByRoom, Is.EqualTo(1));
            Assert.That(own.Predicted, Is.True, "still predicted");
            Assert.That(own.TruthX, Is.EqualTo(-23.0));
            Assert.That(own.TruthZ, Is.EqualTo(0.0));
            Assert.That(own.X, Is.EqualTo(-23.0));
        }

        // is there anything at the height of a chest between 2 m before and 2 m behind (x, z), along z
        static bool Stands(MotionWorld w, double x, double z) =>
            w.RayHits(new GVec3((float)x, 1f, (float)z + 2f), new GVec3((float)x, 1f, (float)z - 2f), MotionWorld.RoomMask);

        [Test]
        public void AShieldWallStopsTheFighterWhereTheRoomsOwnStopsIt()
        {
            // the room's wall where it is, the phone's where the wire says (1/64 m)
            const double X = 0.1234, Z = -2.3456, Yaw = 0.21;
            MotionWorld w = Floor(), rooms = Floor();
            ShieldWallBoxes.Add(rooms, new GVec3((float)X, 0f, (float)Z), new GVec3((float)-Math.Sin(Yaw), 0f, (float)-Math.Cos(Yaw)));
            MatchOwnFighter own = Predicting(w, out MatchPrediction p);
            void Up() => p.WallUp(9, MatchQuant.PosOf16(MatchQuant.Pos16(X)), 0, MatchQuant.PosOf16(MatchQuant.Pos16(Z)),
                MatchQuant.YawOf16(MatchQuant.Yaw16(Yaw)));
            Up();
            FighterMotionState room = From(Me(0, 0));
            for (uint seq = 6; seq < 10; seq++) StepOn(ref room, rooms, Tick(0, 0));
            double now = 0, past = 0;
            uint acked = 9;
            void Run(uint from, uint to)
            {
                for (uint seq = from; seq < to; seq++)
                {
                    now += FrameMs;
                    own.Sent(seq, Tick(0, Full), now);
                    if (seq % 2 == 0) continue;
                    // the room is 7 ticks behind the phone (a round trip of 100 ms and its queue)
                    while (acked + 7 < seq) { acked++; StepOn(ref room, rooms, Tick(0, Full)); }
                    own.OnSnapshot(MeOf(in room), acked, MatchPhase.Fight, now);
                    past = room.Position.z - own.Z;
                }
            }
            Run(10, 130);
            TestContext.WriteLine("2 s of the stick against the wall: the room has the fighter at z " + F(room.Position.z)
                + ", the phone shows it " + F(past * 100) + " cm past that");
            Assert.That(room.Position.z, Is.GreaterThan(Z + 0.3), "the room's wall holds it");
            Assert.That(past, Is.EqualTo(0).Within(0.02), "and the phone shows it there: not in the wall, nor behind it");

            // the wall is gone in the room and here: the run goes on
            p.WallGone(9);
            Assert.That(Stands(w, X, Z), Is.False);
            rooms = w;
            Run(130, 250);
            Assert.That(room.Position.z, Is.LessThan(Z - 2), "past where it stood");
            Assert.That(past, Is.GreaterThan(0.3), "and the phone's own fighter ahead of the room's again");

            // the same id again stands once; a new match has none
            Up();
            Up();
            Assert.That(Stands(w, X, Z), Is.True);
            p.WallGone(9);
            Assert.That(Stands(w, X, Z), Is.False);
            p.WallGone(9);
            Up();
            own.Reset();
            Assert.That(Stands(w, X, Z), Is.False, "a new match");
        }

        // A wall that is gone leaves its boxes' places in the world to the next one (MotionWorld.RemoveBox). The body rules keep the
        // boxes in numbers of their own: they must see the new wall there, and the old one no longer.
        [Test]
        public void AWallPutUpAfterOneThatIsGoneHoldsALyingBodyAsTheFirstWould()
        {
            // what the room tells, a step after each, then a crawl toward -Z for as long as the phone steps ahead: where its feet are then
            double Crawl(params Action<MatchPrediction>[] told)
            {
                MatchOwnFighter own = Predicting(Floor(), out MatchPrediction p);
                uint seq = 10;
                for (int i = 0; i < 3; i++)
                {
                    if (i < told.Length) told[i](p);
                    own.Sent(seq++, Tick(0, 0, 0, MatchStance.Prone), 1);
                }
                while (seq < 90) own.Sent(seq++, Tick(0, Full, 0, MatchStance.Prone), 1);
                Assert.That(p.State.Stance, Is.EqualTo(Stance.Prone));
                return own.TruthZ;
            }
            const double Ahead = -1.1;
            Action<MatchPrediction> ahead = p => p.WallUp(3, 0, 0, Ahead, 0), far = p => p.WallUp(3, 6, 0, 6, 0), gone = p => p.WallGone(3);
            Action<MatchPrediction> nextAhead = p => p.WallUp(4, 0, 0, Ahead, 0), nextFar = p => p.WallUp(4, 6, 0, 6, 0);
            double free = Crawl(), held = Crawl(ahead);
            TestContext.WriteLine("feet at z " + F(free) + " with no wall, " + F(held) + " with one ahead");
            // lying, the head is 0.65 m before the feet (the foremost pad: 0.37 and its radius 0.28), the capsule only its own radius
            Assert.That(held, Is.GreaterThan(Ahead + 0.65), "its head stops at the wall, not its middle");
            Assert.That(free, Is.LessThan(held - 0.2), "(it would have come farther)");
            Assert.That(Crawl(far, gone, nextAhead), Is.EqualTo(held), "one ahead that has the boxes of one that is gone");
            Assert.That(Crawl(ahead, gone), Is.EqualTo(free), "the one ahead gone");
            Assert.That(Crawl(ahead, gone, nextFar), Is.EqualTo(free), "gone, and another far off");
        }

        [Test]
        public void TheWallsTheRoomTellsStandInThePredictionsWorldTillTheyAreGone()
        {
            var net = new LoopbackNet();
            var room = new LoopbackRoom(net) { StartOnReady = true };
            MotionWorld w = Floor();
            var c = new MatchClient(net, new MatchPrediction(w)) { AllowLocalWs = true };
            Assert.That(c.Begin(LoopbackRoom.Url, LoopbackRoom.Ticket, 0), Is.EqualTo(MatchConnect.Ok));
            c.Ready(true);
            double now = 0;
            void Run(double ms)
            {
                for (double until = now + ms; now < until; now += FrameMs)
                {
                    room.Pump(now);
                    c.Frame(now);
                }
            }
            MatchEvent Wall(byte id, double x, double z) => new MatchEvent {
                Kind = (byte)MatchEventKind.Wall, Id = id, X = MatchQuant.Pos16(x), Z = MatchQuant.Pos16(z), Hp = 600,
            };
            Run(1000);
            Assert.That(c.View.HasRound && c.View.Phase != MatchPhase.Lobby, Is.True);
            room.Events.Add(Wall(1, 10, 0));
            room.Events.Add(Wall(2, -10, 5));
            Run(100);
            Assert.That(c.View.WallCount, Is.EqualTo(2));
            Assert.That(Stands(w, 10, 0) && Stands(w, -10, 5), Is.True, "both walls");
            room.Events.Add(new MatchEvent { Kind = (byte)MatchEventKind.WallGone, Id = 1 });
            Run(100);
            Assert.That(Stands(w, 10, 0), Is.False, "WALL_GONE");
            Assert.That(Stands(w, -10, 5), Is.True, "the other one stands");
            // the next round: the room takes every wall down and says nothing
            room.StartRound();
            Run(100);
            Assert.That(c.View.WallCount, Is.EqualTo(0));
            Assert.That(Stands(w, -10, 5), Is.False, "a new round");
            room.Events.Add(Wall(3, 10, 0));
            Run(100);
            Assert.That(Stands(w, 10, 0), Is.True);
            Assert.That(c.Begin(LoopbackRoom.Url, LoopbackRoom.Ticket, now), Is.EqualTo(MatchConnect.Ok));
            Assert.That(Stands(w, 10, 0), Is.False, "a new match");
        }

        static MatchOther Other(double x, double z, MatchStance stance = MatchStance.Stand, ushort flags = 0) => new MatchOther {
            Slot = 1, X = MatchQuant.Pos16(x), Z = MatchQuant.Pos16(z), Flags = (ushort)(OtherFlags.Seen | OtherFlags.OnFloor | flags | (int)stance), Hp = 200,
        };

        [Test]
        public void AnotherStandsInTheWayWhereTheLastSnapshotSawHimAndNoLonger()
        {
            // 40 ticks of a run toward -Z, from 2 m short of where he stands
            double Run(MatchOwnFighter own)
            {
                for (uint seq = 10; seq < 50; seq++) own.Sent(seq, Tick(0, Full), 1);
                return own.TruthZ;
            }
            double sides = 2 * FighterMotion.StanceRadius(Stance.Stand);        // two standing bodies side by side
            MatchOther[] him = { Other(0, -2) }, eliminated = { Other(0, -2, flags: OtherFlags.Dead) };
            MatchOwnFighter one = Predicting(Floor(), out MatchPrediction p);
            p.See(him, 1);
            Assert.That(Run(one), Is.EqualTo(-2 + sides).Within(0.02), "up to him and no further");
            Assert.That(p.Pushes, Is.GreaterThan(0));

            one = Predicting(Floor(), out p);
            p.See(him, 1);
            p.See(eliminated, 1);
            Assert.That(Run(one), Is.LessThan(-2.4), "nobody stands there any more");
            Assert.That(p.Pushes, Is.Zero);

            one = Predicting(Floor(), out p);
            p.See(him, 1);
            p.See(him, 0);
            Assert.That(Run(one), Is.LessThan(-2.4), "gone out of sight: the room says nothing of him, nor does the phone guess");

            // a new match knows nobody
            one = Predicting(Floor(), out p);
            p.See(him, 1);
            one.OnWelcome(Welcome());
            for (uint seq = 0; seq < 10; seq++) one.Sent(seq, Tick(0, 0), 0);
            one.OnSnapshot(Me(0, 0), 5, MatchPhase.Fight, 0);
            Assert.That(Run(one), Is.LessThan(-2.4));
        }

        [Test]
        public void TheClientHandsTheOthersOfEachSnapshotToThePrediction([Values] bool shown)
        {
            // (the loopback room's other walks up and down before (8, 0, -4), and the fighter is put 3 m short of him)
            var net = new LoopbackNet();
            var room = new LoopbackRoom(net) { StartOnReady = true, SpawnX = 3, SpawnZ = -4, OtherShown = shown };
            var p = new MatchPrediction(Floor());
            var c = new MatchClient(net, p) { AllowLocalWs = true };
            Assert.That(c.Begin(LoopbackRoom.Url, LoopbackRoom.Ticket, 0), Is.EqualTo(MatchConnect.Ok));
            c.Ready(true);
            for (double now = 0; now < 3000; now += FrameMs)
            {
                room.Pump(now);
                c.TakeRoundReset(out _);
                c.Input.MoveY = 1;
                c.Frame(now);
            }
            Assert.That(c.Own.Predicted, Is.True);
            Assert.That(c.Own.TruthX, Is.GreaterThan(10), "it ran on (the loopback room knows no bodies)");
            TestContext.WriteLine("pushed " + p.Pushes + " times on the way past him");
            if (shown) Assert.That(p.Pushes, Is.GreaterThan(5));
            else Assert.That(p.Pushes, Is.Zero);
        }

        [Test]
        public void ASeqGivenAgainOrOneSkippedStartsAgainFromYourStateAndASkippedOneHoldsOnlyTheHeldButtons()
        {
            MotionWorld w = Floor();
            MatchOwnFighter own = Predicting(w, out MatchPrediction p);
            MatchOwnFighter other = Predicting(w, out MatchPrediction q);
            MatchInputTick jump = Tick(0, Full, (ushort)(MatchButtons.Sprint | MatchButtons.Jump));
            MatchInputTick held = jump;
            held.Buttons &= MatchButtons.Held;
            own.Sent(10, in jump, 1);
            other.Sent(10, in jump, 1);
            Assert.That(p.Replays, Is.EqualTo(1));

            // 11 never given: the room steps 10's held buttons again (the sprint, not the jump's press)
            own.Sent(12, Tick(0, Full), 2);
            Assert.That(p.Replays, Is.EqualTo(2), "from YOUR STATE again");
            Assert.That(p.Seq, Is.EqualTo(12u));
            other.Sent(11, in held, 2);
            other.Sent(12, Tick(0, Full), 2);
            Assert.That(q.Replays, Is.EqualTo(1), "stepped on");
            Same(p.State.Position, q.State.Position, "a skipped tick: the held buttons again");
            Same(p.State.Velocity, q.State.Velocity, "and its velocity");

            // 11 given again (the packer's early rebase): from YOUR STATE through 10 and the new 11
            MatchInputTick left = Tick(-Full, 0);
            own.Sent(11, in left, 3);
            Assert.That(p.Replays, Is.EqualTo(3));
            Assert.That(p.Seq, Is.EqualTo(11u));
            Assert.That(p.NewestSeq, Is.EqualTo(11u));
            MatchOwnFighter third = Predicting(w, out MatchPrediction r);
            third.Sent(10, in jump, 1);
            third.Sent(11, in left, 3);
            Same(p.State.Position, r.State.Position, "a seq given again");
            Assert.That(own.TruthX, Is.EqualTo((double)r.State.Position.x));
        }

        [Test]
        public void NothingIsPredictedDeadInTheLobbyWithoutTheAcksTickOrOnAnotherMapAndTheReadoutsAreYourStates()
        {
            MotionWorld w = Floor();
            MatchOwnFighter own = Predicting(w, out MatchPrediction p);
            own.Sent(10, Tick(0, Full), 1);
            Assert.That(own.Predicted, Is.True);

            // out: YOUR STATE as it is, and the ticks sent do not move it
            MatchSelf dead = Me(2, 3, MeFlags.OnFloor);
            dead.Stance = MatchStance.Prone;
            dead.Vx = 1.5;
            own.OnSnapshot(in dead, 10, MatchPhase.Fight, 2);
            Assert.That(own.Predicted, Is.False);
            Assert.That(p.Predicting, Is.False);
            Assert.That(own.TruthX, Is.EqualTo(2.0));
            Assert.That(own.TruthZ, Is.EqualTo(3.0));
            own.Sent(11, Tick(0, Full), 3);
            Assert.That(own.TruthZ, Is.EqualTo(3.0), "not stepped");
            Assert.That(own.Stance, Is.EqualTo(MatchStance.Prone), "YOUR STATE's stance");
            Assert.That(own.Vx, Is.EqualTo(1.5), "and velocity");

            // the lobby; no ack; an ack this phone never sent (a socket's before)
            own.OnSnapshot(Me(0, 0), 11, MatchPhase.Lobby, 4);
            Assert.That(own.Predicted, Is.False, "the lobby");
            own.OnSnapshot(Me(0, 0), MatchProtocol.NoSeq, MatchPhase.Fight, 5);
            Assert.That(own.Predicted, Is.False, "no ack");
            own.OnSnapshot(Me(0, 0), 5000, MatchPhase.Fight, 6);
            Assert.That(own.Predicted, Is.False, "an ack past the newest tick");
            own.OnSnapshot(Me(0, 0), 11, MatchPhase.Prep, 7);
            Assert.That(own.Predicted, Is.True, "the PREP: the fighters move");

            // a room that stops stepping: the phone runs on no further than MostAhead ticks, then shows YOUR STATE
            uint seq = 12;
            for (; seq <= 11 + MatchPrediction.MostAhead; seq++) own.Sent(seq, Tick(0, Full), 7);
            Assert.That(own.Predicted, Is.True, MatchPrediction.MostAhead + " ticks ahead");
            Assert.That(own.TruthZ, Is.LessThan(-1.0), "run on");
            own.Sent(seq, Tick(0, Full), 7);
            Assert.That(own.Predicted, Is.False, "one more: not predicted");
            Assert.That(p.Predicting, Is.False);
            Assert.That(own.TruthZ, Is.EqualTo(0.0), "the fighter where YOUR STATE says");
            own.OnSnapshot(Me(0, 0), seq - 3, MatchPhase.Prep, 8);
            Assert.That(own.Predicted, Is.True, "a snapshot of a room that stepped on: predicted again");

            // a new socket forgets the ticks: its first YOUR STATE is not predicted until a tick of its own is acked
            own.OnWelcome(Welcome());
            own.OnSnapshot(Me(0, 0), seq, MatchPhase.Fight, 9);
            Assert.That(own.Predicted, Is.False, "the ticks of the socket before");
            own.Sent(seq + 1, Tick(0, Full), 9);
            own.Sent(seq + 2, Tick(0, Full), 9);
            own.OnSnapshot(Me(0, 0), seq + 1, MatchPhase.Fight, 10);
            Assert.That(own.Predicted, Is.True);

            // CARGO CAGE's world on a map this game has not got
            MatchPrediction cargo = MatchPrediction.OnMap();
            var there = new MatchOwnFighter(cargo);
            there.OnWelcome(Welcome(99));
            Assert.That(cargo.OnTheMap, Is.False);
            there.Sent(0, Tick(0, 0), 0);
            there.Sent(1, Tick(0, 0), 0);
            there.OnSnapshot(Me(-23, 0), 0, MatchPhase.Fight, 0);
            Assert.That(there.Predicted, Is.False, "not the map its world is");
            there.OnWelcome(Welcome());
            Assert.That(cargo.OnTheMap, Is.True);
        }

        /// FIRE held while he crouches and gets up again: a shot on every tick it would have had standing, each looking along
        /// the line from the eye's height of its own tick; and the room's word for that height, whole mm, moves nothing.
        [Test]
        public void FireHeldThroughACrouchLosesNoShotAndEachLeavesFromTheEyesHeight()
        {
            List<uint> At(bool crouches)
            {
                MatchOwnFighter own = Predicting(Floor(), out MatchPrediction p);
                var at = new List<uint>();
                double last = FighterMotion.EYE_HEIGHT;
                for (uint seq = 10; seq < 70; seq++)
                {
                    bool low = crouches && seq >= 20 && seq < 45;
                    own.Sent(seq, Tick(0, 0, MatchButtons.Fire, low ? MatchStance.Crouch : MatchStance.Stand), seq);
                    last += (FighterMotion.EyeHeight(low ? Stance.Crouch : Stance.Stand) - last) * (1.0 - Math.Exp(-22.0 / 60.0));
                    Assert.That(p.Eye, Is.EqualTo(last).Within(1e-9), "tick " + seq);
                    if (!p.ShotAt(seq, out MatchShotLine line)) continue;
                    at.Add(seq);
                    Assert.That(line.Eye, Is.EqualTo(last).Within(1e-9), "the shot of tick " + seq);
                }
                return at;
            }
            List<uint> stood = At(false), crouched = At(true);
            Assert.That(stood.Count, Is.GreaterThan(4));
            Assert.That(crouched, Is.EqualTo(stood));
        }

        [Test]
        public void TheEyeAsTheRoomTellsItGoesOnSmoothlyAndACorrectionIsNoJump()
        {
            MatchOwnFighter own = Predicting(Floor(), out MatchPrediction p);
            for (uint seq = 10; seq < 16; seq++) own.Sent(seq, Tick(0, 0, 0, MatchStance.Crouch), 100 + seq * 16);
            double shown = own.Eye, exact = p.Eye;
            Assert.That(shown, Is.InRange(1.13, 1.25));
            // the room refused the crouch: from the height the screen shows, back up over a tenth of a second
            MatchSelf me = Me(0, 0);
            me.EyeM = FighterMotion.EYE_HEIGHT;
            double now = 100 + 15 * 16;
            own.OnSnapshot(in me, 15, MatchPhase.Fight, now);
            Assert.That(own.Eye, Is.EqualTo(shown).Within(1e-6), "the picture does not jump");
            double was = own.Eye;
            for (int i = 1; i <= 12; i++)
            {
                own.Advance(now + i * 10);
                Assert.That(own.Eye, Is.InRange(was - 1e-9, was + 0.06), "up smoothly");
                was = own.Eye;
            }
            Assert.That(own.Eye, Is.GreaterThan(1.55));
        }

        [Test]
        public void AJumpAndACrouchShowAtOnceAndAFrozenFighterHoldsStill()
        {
            MotionWorld w = Floor();
            MatchOwnFighter own = Predicting(w, out _);
            own.Sent(10, Tick(0, 0, MatchButtons.Jump), 1);
            Assert.That(own.OnFloor, Is.False, "off the floor at once");
            Assert.That(own.Vy, Is.GreaterThan(0.0), "going up");
            Assert.That(own.Me.OnFloor, Is.True, "while YOUR STATE has it on the floor");

            MatchOwnFighter low = Predicting(w, out MatchPrediction p);
            low.Sent(10, Tick(0, 0, 0, MatchStance.Crouch), 1);
            Assert.That(low.Stance, Is.EqualTo(MatchStance.Crouch), "crouched at once");
            Assert.That(p.State.StanceLock, Is.EqualTo(0.0), "a crouch holds up no shot");
            Assert.That(low.Me.Stance, Is.EqualTo(MatchStance.Stand));
            Assert.That(low.Eye, Is.EqualTo(p.Eye).And.LessThan(FighterMotion.EYE_HEIGHT), "the eye is on its way down at once");
            double high = low.Eye;
            for (uint seq = 11; seq < 40; seq++)
            {
                low.Sent(seq, Tick(0, 0, 0, MatchStance.Crouch), 1);
                Assert.That(low.Eye, Is.InRange(FighterMotion.CROUCH_EYE, high), "down, never back up");
                high = low.Eye;
            }
            Assert.That(low.Eye, Is.EqualTo(FighterMotion.CROUCH_EYE).Within(0.001));

            // frozen (the prep's countdown, a match's end): the stick does nothing
            var still = new MatchOwnFighter(new MatchPrediction(w));
            still.OnWelcome(Welcome());
            for (uint seq = 0; seq < 10; seq++) still.Sent(seq, Tick(0, Full), 0);
            still.OnSnapshot(Me(1, 1, MeFlags.Alive | MeFlags.OnFloor | MeFlags.Frozen), 5, MatchPhase.Prep, 0);
            for (uint seq = 10; seq < 20; seq++) still.Sent(seq, Tick(0, Full), 0);
            Assert.That(still.Predicted, Is.True);
            Assert.That(still.TruthX, Is.EqualTo(1.0));
            Assert.That(still.TruthZ, Is.EqualTo(1.0), "held still");
        }

        [Test]
        public void ALyingPhonesStepLiesTheWayThePredictionTurnsItsBodyWithTheBodyRulesOff()
        {
            // the lying body is the prediction's own (BodyYaw: bodies.js turnProne's first try, toward the aim at
            // PRONE_TURN_RATE) and the step's state says the same every tick and after every replay: FighterMotion steps
            // without its body rules (motion.js stepMove, which leaves the lying body as it lies), their state at
            // FighterMotion.Spawn's neutral values, and a replay is YOUR STATE's and its ticks' alone
            MotionWorld w = Floor();
            MatchOwnFighter own = Predicting(w, out MatchPrediction p);
            double aim = MatchQuant.YawOf16(MatchQuant.Yaw16(1.0));
            double back = MatchQuant.YawOf16(MatchQuant.Yaw16(-0.5));
            uint seq = 10;
            own.Sent(seq++, Tick(0, 0, 0, MatchStance.Prone, 1.0), 1);
            Assert.That(p.State.Stance, Is.EqualTo(Stance.Prone), "lying at once");
            Assert.That(p.BodyYaw, Is.EqualTo(aim), "along the aim");
            for (; seq < 70; seq++)
            {
                own.Sent(seq, Tick(0, 0, 0, MatchStance.Prone, 1.0), 1);
                Assert.That(p.State.ProneYaw, Is.EqualTo(p.BodyYaw), "tick " + seq + ": the step's lying body is the prediction's");
            }
            Assert.That(p.BodyYaw, Is.EqualTo(aim), "the aim held: it lies as it lay down");
            own.Sent(seq++, Tick(0, 0, 0, MatchStance.Prone, -0.5), 2);
            Assert.That(p.BodyYaw, Is.EqualTo(aim - MatchPrediction.ProneTurnRate / 60.0).Within(1e-9), "PRONE_TURN_RATE a tick");
            for (int k = 0; k < 40; k++, seq++)
            {
                own.Sent(seq, Tick(0, 0, 0, MatchStance.Prone, -0.5), 2);
                Assert.That(p.State.ProneYaw, Is.EqualTo(p.BodyYaw), "tick " + seq);
            }
            Assert.That(p.BodyYaw, Is.EqualTo(MatchPrediction.WrapAngle(back)).Within(1e-9), "turned to the aim (bodies.js wrapAngle: -PI to PI)");

            // YOUR STATE lying, acked 5 ticks back: replayed from it
            MatchSelf lying = Me(0, 0);
            lying.Stance = MatchStance.Prone;
            int replays = p.Replays;
            own.OnSnapshot(in lying, seq - 6, MatchPhase.Fight, 3);
            Assert.That(p.Replays, Is.EqualTo(replays + 1));
            ref readonly FighterMotionState s = ref p.State;
            Assert.That(s.Stance, Is.EqualTo(Stance.Prone));
            Assert.That(s.ProneYaw, Is.EqualTo(p.BodyYaw), "the replay's lying body is the prediction's");
            Assert.That(s.BodiesOn, Is.False, "no body rules");
            Assert.That(s.BodyId, Is.EqualTo(0), "no body among the world's");
            Assert.That(double.IsNaN(s.ProneGoalYaw), Is.True, "turning toward the aim (NaN), as FighterMotion.Spawn's");
            Assert.That(s.ProneTilt, Is.EqualTo(default(GVec3)), "level");
            Assert.That(s.FloorN.y, Is.EqualTo(1f).Within(1e-6f), "on a flat floor");
            Assert.That(s.FloorN.x, Is.EqualTo(0f).Within(1e-6f));
            Assert.That(s.FloorN.z, Is.EqualTo(0f).Within(1e-6f));
            Assert.That(s.EaseT, Is.EqualTo(1.0), "the drawn body on the feet");
            Assert.That(s.EaseOff, Is.EqualTo(default(GVec3)));

            // the same YOUR STATE and ticks on a phone that predicted nothing before: the same step
            var fresh = new MatchPrediction(w);
            fresh.OnWelcome(Welcome());
            for (uint k = 0; k < seq; k++)
                fresh.Sent(k, Tick(0, 0, 0, k < 10 ? MatchStance.Stand : MatchStance.Prone, k < 10 ? 0.0 : k < 70 ? 1.0 : -0.5));
            Assert.That(fresh.OnSnapshot(in lying, seq - 6, MatchPhase.Fight), Is.True);
            Assert.That(fresh.Seq, Is.EqualTo(p.Seq));
            Same(fresh.State.Position, s.Position, "the replay's place");
            Same(fresh.State.Velocity, s.Velocity, "its velocity");
            Assert.That(fresh.State.BasisYaw, Is.EqualTo(s.BasisYaw), "the body's basis: its last turn's");
            Assert.That(fresh.State.BasisSx, Is.EqualTo(s.BasisSx), "and its scale, the replay's own");
            Assert.That(fresh.State.BasisSz, Is.EqualTo(s.BasisSz));
            Assert.That(fresh.State.ProneYaw, Is.EqualTo(fresh.BodyYaw));
        }

        [Test]
        public void AgainstTheLoopbackRoomTheClientKeepsThePredictionOnItsNewestTick()
        {
            var net = new LoopbackNet();
            var room = new LoopbackRoom(net) { StartOnReady = true };
            var p = new MatchPrediction(Floor());
            var c = new MatchClient(net, p) { AllowLocalWs = true };
            Assert.That(c.Own.Prediction, Is.SameAs(p));
            Assert.That(c.Begin(LoopbackRoom.Url, LoopbackRoom.Ticket, 0), Is.EqualTo(MatchConnect.Ok));
            double now = 0;
            for (; now < 1000; now += FrameMs)
            {
                room.Pump(now);
                c.Frame(now);
            }
            Assert.That(c.View.Phase, Is.EqualTo(MatchPhase.Lobby));
            Assert.That(c.Own.Predicted, Is.False, "not in the lobby");
            c.Ready(true);
            int frames = 0, predicted = 0, ahead = 0;
            var input = new MatchInputSample { MoveY = 1 };
            for (double until = now + 1500; now < until; now += FrameMs)
            {
                room.Pump(now);
                if (c.TakeRoundReset(out double yaw))
                {
                    MatchClient.ResetForRound(ref input, yaw);
                    input.MoveY = 1;
                }
                c.Input = input;
                c.Frame(now);
                if (c.View.Phase != MatchPhase.Prep && c.View.Phase != MatchPhase.Fight) continue;
                frames++;
                if (!c.Own.Predicted) continue;
                predicted++;
                Assert.That(p.Seq, Is.EqualTo(c.Packer.LastSeq), "on the newest tick sent");
                if (c.Own.TruthX > c.Own.Me.X) ahead++;
            }
            TestContext.WriteLine(frames + " frames of the round: " + predicted + " predicted, " + ahead + " ahead of YOUR STATE; "
                + p.Replays + " replays, " + p.Steps + " steps");
            Assert.That(frames, Is.GreaterThan(60));
            Assert.That(predicted, Is.GreaterThan(frames - 10), "predicted from the round's first snapshots on");
            Assert.That(ahead, Is.GreaterThan(predicted / 2), "the run in front of YOUR STATE (spawn_a faces +X)");
            Assert.That(p.Replays, Is.GreaterThan(30), "a replay for each snapshot");
            Assert.That(room.Kicks, Is.Empty);
            Assert.That(room.Early + room.Duplicates + room.Dropped, Is.EqualTo(0));
        }

        [Test]
        public void ALostLineAndTheWayBackOnTheSameClientPredictAgainFromTheNewSocketsOwnTicks()
        {
            // RECONNECT as OnlineMatch.Reconnect.cs takes it: the line dies in the fight (a phone gone from Wi-Fi to mobile
            // data: nothing either way), the socket hears nothing for SilentMs and ends Dropped, a new socket on the same
            // client with the seat's ticket takes the slot back (WELCOME again, next_seq on), and the run goes on
            var net = new LoopbackNet();
            var room = new LoopbackRoom(net) { StartOnReady = true };
            var p = new MatchPrediction(Floor());
            var c = new MatchClient(net, p) { AllowLocalWs = true };
            Assert.That(c.Begin(LoopbackRoom.Url, LoopbackRoom.Ticket, 0), Is.EqualTo(MatchConnect.Ok));
            c.Ready(true);
            double now = 0;
            void Run(double ms)
            {
                for (double until = now + ms; now < until; now += FrameMs)
                {
                    room.Pump(now);
                    if (c.TakeRoundReset(out _)) { }
                    c.Input.MoveY = 1;
                    c.Frame(now);
                }
            }
            Run(1500);
            Assert.That(c.Own.Predicted, Is.True, "predicted in the round");
            uint before = c.Packer.LastSeq;

            net.Last.Dead = true;
            Run(MatchSocket.SilentMs + 500);
            Assert.That(c.Socket.End, Is.EqualTo(MatchSocketEnd.Dropped), "the silence: the line is lost");
            Assert.That(c.Own.Has, Is.True, "the fighter is still drawn");
            Assert.That(c.Own.Predicted, Is.False, "no further than MostAhead in front of the room: where YOUR STATE was");
            Assert.That(c.Own.TruthX, Is.EqualTo(c.Own.Me.X));
            int cuts = c.Own.Cuts, replays = p.Replays;

            Assert.That(c.Socket.Connect(LoopbackRoom.Url, LoopbackRoom.Ticket, now), Is.EqualTo(MatchConnect.Ok), "the way back");
            Run(1500);
            TestContext.WriteLine("back: WELCOMEs " + room.Welcomes + ", seq " + before + " before the loss, " + c.Packer.LastSeq
                + " now; cuts " + c.Own.Cuts + ", replays " + p.Replays);
            Assert.That(room.Welcomes, Is.EqualTo(2), "the slot taken back");
            Assert.That(c.Socket.State, Is.EqualTo(MatchSocketState.Open));
            Assert.That(c.Own.Cuts, Is.EqualTo(cuts + 1), "the new socket's first YOUR STATE: a cut (the room played the ticks missed)");
            Assert.That(c.Own.Predicted, Is.True, "predicted again from the new socket's own ticks");
            Assert.That(p.Seq, Is.EqualTo(c.Packer.LastSeq), "on its newest tick");
            Assert.That(p.Replays, Is.GreaterThan(replays + 20));
            Assert.That(c.Packer.LastSeq, Is.GreaterThan(before), "the seqs go on from the WELCOME's next_seq");
            Assert.That(room.Early + room.Duplicates + room.Dropped, Is.EqualTo(0), "no tick early or twice on the way back");
            Assert.That(room.Kicks, Is.EqualTo(new[] { MatchKick.Replaced }), "the dead socket's only (it never reached the phone)");
            Assert.That(c.Socket.End, Is.EqualTo(MatchSocketEnd.None), "the new socket plays on");
        }

        [Test]
        public void OfTheSnapshotsAFrameReadsOnlyTheLastIsReplayedAndTheOneThatMovedTheFighter()
        {
            // a line to the phone that stood still for a second gives 30 snapshots at once, every one of them with the
            // ticks the phone sent meanwhile in flight behind it; the screen shows the last one's fighter
            var net = new LoopbackNet();
            var room = new LoopbackRoom(net) { StartOnReady = true };
            var p = new MatchPrediction(Floor());
            var c = new MatchClient(net, p) { AllowLocalWs = true };
            Assert.That(c.Begin(LoopbackRoom.Url, LoopbackRoom.Ticket, 0), Is.EqualTo(MatchConnect.Ok));
            c.Ready(true);
            double now = 0;
            void Frames(int n)
            {
                for (; n > 0; n--, now += FrameMs)
                {
                    room.Pump(now);
                    c.TakeRoundReset(out _);
                    c.Input.MoveY = 1;
                    c.Frame(now);
                }
            }
            Frames(90);
            Assert.That(c.Own.Predicted, Is.True, "predicted in the round");

            net.Last.Stands = true;
            Frames(60);
            Assert.That(c.Own.Predicted, Is.True, "the fighter runs on meanwhile");
            net.Last.Stands = false;
            long read = c.MessagesRead, steps = p.Steps;
            int replays = p.Replays;
            uint ack = c.Own.AckSeq;
            Frames(1);
            TestContext.WriteLine("the line goes on: " + (c.MessagesRead - read) + " messages in one frame, " + (p.Replays - replays) + " replays, "
                + (p.Steps - steps) + " ticks stepped");
            Assert.That(c.MessagesRead - read, Is.GreaterThan(25), "a second's snapshots in one frame");
            Assert.That(p.Replays - replays, Is.EqualTo(1), "one replay");
            Assert.That(p.Steps - steps, Is.LessThan(20), "through the ticks in flight now");
            Assert.That(c.Own.AckSeq, Is.GreaterThan(ack + 50), "from the last of them");
            Assert.That(c.Own.Me.Tick, Is.EqualTo(c.View.Me.Tick));
            Assert.That(p.Seq, Is.EqualTo(c.Packer.LastSeq), "on the newest tick");

            // a round's place among them is no smoothing, whatever was read after it
            net.Last.Stands = true;
            Frames(20);
            room.StartRound();
            Frames(20);
            net.Last.Stands = false;
            int moved = c.Own.MovedByRoom, resets = c.RoundResets;
            Frames(1);
            Assert.That(c.Own.MovedByRoom, Is.EqualTo(moved + 1), "moved by the room");
            Assert.That(c.RoundResets, Is.EqualTo(resets + 1), "and the round's input with it");
            Assert.That(c.Own.Me.MovedByRoom, Is.False, "though the last one read says nothing of it");
            Assert.That(c.Own.TruthX - room.SpawnX, Is.InRange(0, 3), "at the round's place and on from there");
            Assert.That(room.Early + room.Duplicates + room.Dropped, Is.EqualTo(0));
        }

        static long Allocated(Action body, int times)
        {
            body();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < times; i++) body();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        [Test, Category("NotOnThePhone")]   // (IL2CPP counts no thread's allocations)
        public void NothingIsAllocated()
        {
            MotionWorld w = Floor();
            MatchOwnFighter own = Predicting(w, out MatchPrediction p);
            // (the last three thousand frames beside another and at a shield wall, lying down, crouching and standing up)
            MatchOther[] beside = { Other(0.6, 0.3, MatchStance.Prone), Other(-0.8, 0.1) };
            uint seq = 10;
            double now = 0;
            MatchSelf me = Me(0, 0);
            Action one = () =>
            {
                // a frame: an input tick with a turn and the stick, a snapshot every other one acking 6 ticks behind
                now += FrameMs;
                bool close = seq > 7000;
                MatchStance stance = close ? (MatchStance)(seq / 40 % 3) : MatchStance.Stand;
                own.Sent(seq, Tick((sbyte)(seq % 50), close ? (sbyte)40 : Full, 0, stance, 0.001 * (seq % 600)), now);
                if (seq % 2 == 0)
                {
                    me.X = close ? 0 : (seq % 1000) * 0.01;
                    me.Stance = close ? (MatchStance)((seq - 6) / 40 % 3) : MatchStance.Stand;
                    if (seq % 500 == 0) p.WallUp(3, 0.3, 0, -0.9, 0.2);
                    if (seq % 500 == 250) p.WallGone(3);
                    p.See(beside, close ? 2 : 0);
                    own.OnSnapshot(in me, seq - 6, MatchPhase.Fight, now);
                }
                own.Advance(now);
                seq++;
            };
            long probe = Allocated(() => sink = new byte[1024], 4);
            if (probe >= 4 * 1024)
            {
                Assert.That(Allocated(one, 10000), Is.EqualTo(0), "bytes allocated by 10000 frames");
            }
            else
            {
#if UNITY_5_3_OR_NEWER
                // Unity's Mono counts no thread's bytes: the Test Framework's GC.Alloc recorder does (MatchOthersTests).
                TestContext.WriteLine("GC.GetAllocatedBytesForCurrentThread counted " + probe.ToString(CultureInfo.InvariantCulture)
                    + " of 4096 bytes: Unity's GC.Alloc recorder measures instead");
                one();
                Assert.That(() => { for (int i = 0; i < 10000; i++) one(); },
                    UnityEngine.TestTools.Constraints.ConstraintExtensions.AllocatingGCMemory(Is.Not), "10000 frames");
#else
                Assert.Fail("GC.GetAllocatedBytesForCurrentThread counted " + probe.ToString(CultureInfo.InvariantCulture)
                    + " of 4096 bytes on this runtime");
#endif
            }
        }
    }
}
