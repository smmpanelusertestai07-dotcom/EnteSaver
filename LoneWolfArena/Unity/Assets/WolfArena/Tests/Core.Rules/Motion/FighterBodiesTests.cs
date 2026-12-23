using System;
using NUnit.Framework;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Core.Rules.Tests
{
    /// <summary>
    /// fighter.gd's body rules (integ/fix-godot 09a26717) in FighterMotion and FighterBodies: fighters never pass through
    /// or stay inside each other (_keep_apart), never inside the map or a wall (_keep_out_of_room), and a stance change
    /// needs room for the new body (stance_plan: a nudge of at most NUDGE_MAX, a lying body turned off its facing, else
    /// refused; a knock lies down as near as it can, out to FORCE_REACH), so a fighter standing still who goes prone
    /// never ends up inside a wall, a crate or another fighter (the owner's two rules). Unit tests: the numbers are
    /// fighter.gd's rules worked out by hand; the Godot goldens of the same cases come with Goldens/Body.
    /// </summary>
    [Category("Golden")]
    public sealed class FighterBodiesTests
    {
        const double Reach = 0.72;          // two standing capsules' radii (0.36 + 0.36)
        const double Slop = 0.003;          // FIT_SLOP and the engine's safe margin

        static MotionWorld Floor()
        {
            var world = new MotionWorld();
            world.AddBox(new GVec3(0f, -0.5f, 0f), new GVec3(20f, 0.5f, 20f), 0f);
            return world;
        }

        static FighterMotionState Fighter(MotionWorld world, float x, float z, double yaw = 0.0, bool bodies = true)
        {
            FighterMotionState s = FighterMotion.Spawn(new GVec3(x, 0f, z), yaw, world);
            s.BodyId = world.Bodies.Add();
            s.BodiesOn = bodies;
            world.Bodies.Publish(s);
            for (int i = 0; i < 10; i++)
                s = FighterMotion.Step(s, world);   // settles onto the floor
            return s;
        }

        // a fighter with a body put down where it spawns, not stepped yet (its first steps settle it onto the floor)
        static FighterMotionState Placed(MotionWorld world, float x, float z, double yaw = 0.0)
        {
            FighterMotionState s = FighterMotion.Spawn(new GVec3(x, 0f, z), yaw, world);
            s.BodyId = world.Bodies.Add();
            s.BodiesOn = true;
            world.Bodies.Publish(s);
            return s;
        }

        static double FlatDistance(in FighterMotionState a, in FighterMotionState b)
        {
            double dx = a.Position.x - b.Position.x, dz = a.Position.z - b.Position.z;
            return Math.Sqrt(dx * dx + dz * dz);
        }

        static double Depth(MotionWorld world, in FighterMotionState s) =>
            FighterBodies.RoomDepth(world, s, s.Stance, V3.From(s.Position), s.ProneYaw, V3.From(s.ProneTilt));

        [Test]
        public void TheClosestPointsOfTwoSegmentsAreFightergds()
        {
            FighterBodies.ClosestPoints(new V3(0f, 0f, 0f), new V3(0f, 2f, 0f), new V3(1f, 1f, 0f), new V3(1f, 3f, 0f), out V3 a, out V3 b);
            Assert.That((a - b).Length(), Is.EqualTo(1.0).Within(1e-6), "two upright capsules side by side: their flat distance");
            FighterBodies.ClosestPoints(new V3(0f, 0f, 0f), new V3(0f, 0f, 0f), new V3(-1f, 0.5f, 2f), new V3(1f, 0.5f, 2f), out a, out b);
            Assert.That(b.x, Is.EqualTo(0f).Within(1e-6f), "a point against a segment: the foot of the perpendicular");
            Assert.That(b.z, Is.EqualTo(2f).Within(1e-6f));
            FighterBodies.ClosestPoints(new V3(0f, 0f, 0f), new V3(0f, 0f, 0f), new V3(3f, 0f, 0f), new V3(3f, 0f, 0f), out a, out b);
            Assert.That(b.x, Is.EqualTo(3f), "two points: themselves");
        }

        [Test]
        public void AFighterWalkingIntoAStandingOneStopsAtItsSide()
        {
            MotionWorld world = Floor();
            FighterMotionState still = Fighter(world, 0f, 0f);
            FighterMotionState walker = Fighter(world, 0f, 3f);   // yaw 0 faces -Z: straight at the other
            for (int t = 0; t < 120; t++)
            {
                walker.MoveDir = new GVec2(0f, 1f);
                walker = FighterMotion.Step(walker, world);
                still = FighterMotion.Step(still, world);
                Assert.That(FlatDistance(walker, still), Is.GreaterThanOrEqualTo(Reach - Slop), "tick " + t + ": never inside the other");
            }
            Assert.That(walker.Position.z, Is.GreaterThan(0.6f), "it never walks through");
            Assert.That(FlatDistance(walker, still), Is.LessThan(Reach + 0.05), "it walked up to the other's side");
            Assert.That(Math.Abs(still.Position.x), Is.LessThan(0.05), "the one standing is not shoved far");
        }

        [TestCase(0f, true)]
        [TestCase(0.05f, false)]
        public void TwoFightersRunningAtEachOtherNeverPassThrough(float off, bool headOn)
        {
            // head on they stop face to face; a little off they slide round each other (a body is a wall, flat: it
            // slides along, never through)
            MotionWorld world = Floor();
            FighterMotionState a = Fighter(world, off, 2f, 0.0);              // faces -Z
            FighterMotionState b = Fighter(world, -off, -2f, Math.PI);        // faces +Z
            for (int t = 0; t < 150; t++)
            {
                a.MoveDir = new GVec2(0f, 1f);
                b.MoveDir = new GVec2(0f, 1f);
                a = FighterMotion.Step(a, world);
                b = FighterMotion.Step(b, world);
                Assert.That(FlatDistance(a, b), Is.GreaterThanOrEqualTo(Reach - Slop), "tick " + t);
            }
            if (headOn)
                Assert.That(a.Position.z, Is.GreaterThan(b.Position.z), "each stays on its own side");
        }

        [Test]
        public void APileUpOfFourKeepsEveryBodyOutOfTheOthers()
        {
            MotionWorld world = Floor();
            var f = new FighterMotionState[4];
            f[0] = Fighter(world, 3f, 0.1f, -Math.PI / 2.0);   // faces -X: runs to the middle
            f[1] = Fighter(world, -3f, -0.1f, Math.PI / 2.0);  // faces +X
            f[2] = Fighter(world, 0.1f, 3f, 0.0);              // faces -Z
            f[3] = Fighter(world, -0.1f, -3f, Math.PI);        // faces +Z
            for (int t = 0; t < 240; t++)
            {
                for (int i = 0; i < f.Length; i++)
                {
                    f[i].MoveDir = new GVec2(0f, 1f);
                    f[i] = FighterMotion.Step(f[i], world);
                }
                for (int i = 0; i < f.Length; i++)
                {
                    for (int j = i + 1; j < f.Length; j++)
                        Assert.That(FlatDistance(f[i], f[j]), Is.GreaterThanOrEqualTo(Reach - 0.01), "tick " + t + ": " + i + " and " + j);
                }
            }
        }

        [Test]
        public void ATeamMateOrTheDummyIsAsSolidAsAnEnemy()
        {
            // fighter.gd _other_bodies: every living fighter, whatever its team (bullets pass team mates, bodies do not)
            MotionWorld world = Floor();
            FighterMotionState dummy = Fighter(world, 0f, 0f);
            dummy.Frozen = true;
            FighterMotionState mate = Fighter(world, 0f, 2f);
            for (int t = 0; t < 90; t++)
            {
                mate.MoveDir = new GVec2(0f, 1f);
                mate = FighterMotion.Step(mate, world);
                dummy = FighterMotion.Step(dummy, world);
            }
            Assert.That(FlatDistance(mate, dummy), Is.GreaterThanOrEqualTo(Reach - Slop));
        }

        [Test]
        public void TheDeadAreNoSolids()
        {
            // fighter.gd die(): collision_layer 0 and collision_mask LAYER_WORLD. A walker passes over where the body lies,
            // and the body, stepped every tick as the arena steps its fighters (Bot.Tick, Player.Tick), is never shoved.
            MotionWorld world = Floor();
            FighterMotionState dead = Fighter(world, 0f, 0f);
            dead.Alive = false;
            world.Bodies.Publish(dead);
            GVec3 fell = dead.Position;
            FighterMotionState walker = Fighter(world, 0.2f, 3f);
            for (int t = 0; t < 90; t++)
            {
                walker.MoveDir = new GVec2(0f, 1f);
                walker = FighterMotion.Step(walker, world);
                dead = FighterMotion.Step(dead, world);
                Assert.That(dead.Position, Is.EqualTo(fell), "tick " + t + ": the body lies where it fell");
            }
            Assert.That(walker.Position.z, Is.LessThan(-1f), "it walks over where the body lies (off LAYER_BODY)");
            Assert.That(walker.Position.x, Is.EqualTo(0.2f).Within(1e-4f), "straight over: nothing turned it aside");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ADeadBodyMeetsTheMapAloneNeverAWallPutDownOverIt(bool alive)
        {
            // die()'s collision_mask = LAYER_WORLD: a shield wall may be put down over a body (FighterBodies.WallClearOfBodies:
            // the dead are no bodies) and never shoves it out; a living body there is taken out of the wall
            MotionWorld world = Floor();
            FighterMotionState s = Fighter(world, 0f, 0f);
            if (!alive)
            {
                s.Alive = false;
                world.Bodies.Publish(s);
            }
            world.AddBox(new GVec3(0.25f, 1f, 0f), new GVec3(0.06f, 1f, 1.5f), 0f, MotionWorld.LayerShield);
            GVec3 before = s.Position;
            for (int t = 0; t < 60; t++)
                s = FighterMotion.Step(s, world);
            if (alive)
                Assert.That(s.Position.x, Is.LessThan(-0.15f), "a living body is taken out of the wall");
            else
                Assert.That(s.Position, Is.EqualTo(before), "the body lies where it fell");
        }

        [Test]
        public void ABodyThatDiesIsMetUntilTheEndOfThePhysicsTickItDiedIn()
        {
            // die() takes the body off LAYER_BODY with set_deferred: Godot applies it after every node's _physics_process
            // of that tick, so a fighter stepping after the death in the same tick is still held by the body; the next
            // tick it walks on into where the body lies. Each tick the victim steps first, then the walker (a body that
            // steps again begins the roster's next tick).
            MotionWorld world = Floor();
            FighterMotionState victim = Placed(world, 0f, 0f);
            FighterMotionState walker = Placed(world, 0f, 2f);   // faces -Z: straight at the victim
            for (int t = 0; t < 70; t++)
            {
                victim = FighterMotion.Step(victim, world);
                walker.MoveDir = new GVec2(0f, 1f);
                walker = FighterMotion.Step(walker, world);
            }
            Assert.That(FlatDistance(walker, victim), Is.EqualTo(Reach).Within(0.01), "held at the victim's side");
            victim = FighterMotion.Step(victim, world);
            victim.Alive = false;                   // (killed after its own step this tick, as FighterBase.Die publishes it)
            world.Bodies.Publish(victim);
            walker = FighterMotion.Step(walker, world);
            Assert.That(FlatDistance(walker, victim), Is.GreaterThanOrEqualTo(Reach - Slop), "the tick it died in: still met");
            victim = FighterMotion.Step(victim, world);
            walker = FighterMotion.Step(walker, world);
            Assert.That(FlatDistance(walker, victim), Is.LessThan(Reach - 0.005), "the next tick: off the fighters' layer");
        }

        [Test]
        public void ADeathAtATicksStartCountsForThatTick()
        {
            // a fighter put down before any fighter steps in the tick (the arena's zone; the fighters tell the roster the
            // physics frame first: BodyRoster.PhysicsFrame) is that tick's death: Godot's set_deferred lands at its end,
            // so the walker is still held that tick and walks on the next. The frame also sets the standoffs' clock.
            MotionWorld world = Floor();
            FighterMotionState victim = Placed(world, 0f, 0f);
            FighterMotionState walker = Placed(world, 0f, 2f);
            long frame = 100;
            for (int t = 0; t < 70; t++)
            {
                world.Bodies.PhysicsFrame(frame++);
                walker.MoveDir = new GVec2(0f, 1f);
                walker = FighterMotion.Step(walker, world);
                victim = FighterMotion.Step(victim, world);
            }
            Assert.That(FlatDistance(walker, victim), Is.EqualTo(Reach).Within(0.01), "held at the victim's side");
            world.Bodies.PhysicsFrame(frame++);
            victim.Alive = false;                   // (put down before any step of this tick)
            world.Bodies.Publish(victim);
            walker = FighterMotion.Step(walker, world);
            victim = FighterMotion.Step(victim, world);
            Assert.That(FlatDistance(walker, victim), Is.GreaterThanOrEqualTo(Reach - Slop), "the tick it died in: still met");
            world.Bodies.PhysicsFrame(frame);
            world.Bodies.PhysicsFrame(frame++);     // (told again in the same frame: still the one tick)
            walker = FighterMotion.Step(walker, world);
            victim = FighterMotion.Step(victim, world);
            Assert.That(FlatDistance(walker, victim), Is.LessThan(Reach - 0.005), "the next tick: off the fighters' layer");
            Assert.That(world.Bodies.Now, Is.EqualTo((frame - 1) / 60.0), "fighter.gd _tick_s(): the frames over 60");
        }

        [Test]
        public void ABodyThatDiesMeetsTheWallsWithItsOwnStepUntilTheEndOfThatTick()
        {
            // die()'s collision_mask = LAYER_WORLD is deferred too: a body killed before its own step in a tick still meets
            // the walls in that step (a wall put down over it then shoves it out), and from the next tick the map alone
            MotionWorld world = Floor();
            FighterMotionState victim = Fighter(world, 0f, 0f);
            FighterMotionState other = Fighter(world, 4f, 0f);
            world.AddBox(new GVec3(0.25f, 1f, 0f), new GVec3(0.06f, 1f, 1.5f), 0f, MotionWorld.LayerShield);
            other = FighterMotion.Step(other, world);   // (a new tick: the other one steps first, then kills the victim)
            victim.Alive = false;
            world.Bodies.Publish(victim);
            GVec3 before = victim.Position;
            victim = FighterMotion.Step(victim, world);
            Assert.That(victim.Position.x, Is.LessThan(before.x - 0.05f), "its step in the tick it died in meets the wall");
            GVec3 after = victim.Position;
            for (int t = 0; t < 30; t++)
            {
                other = FighterMotion.Step(other, world);
                victim = FighterMotion.Step(victim, world);
            }
            Assert.That(victim.Position, Is.EqualTo(after), "then the map alone: it lies where it is");
        }

        [Test]
        public void WithoutTheBodyRulesTheStepIsTheCapsulesAlone()
        {
            // bodies_on false: the engine's capsule step alone (the match server's motion.js): fighters pass
            MotionWorld world = Floor();
            Fighter(world, 0f, 0f, 0.0, false);
            FighterMotionState walker = Fighter(world, 0f, 2f, 0.0, false);
            for (int t = 0; t < 90; t++)
            {
                walker.MoveDir = new GVec2(0f, 1f);
                walker = FighterMotion.Step(walker, world);
            }
            Assert.That(walker.Position.z, Is.LessThan(-1f));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void WithoutTheBodyRulesTheStepLeavesALyingBodyAsItLies(bool bodies)
        {
            // bodies_on false is the match server's motion.js stepMove, which neither turns nor leans the lying body (the
            // room's bodies.js does that around the step, the phone's prediction its own turn): on a 10 degree slope with
            // the aim turned a radian away, a body lying with the rules turns to the aim and leans with the slope as far
            // as it fits; one without them lies as it lay down, level, and makes no room query for it. The floor under it
            // is smoothed either way.
            const float slope = 10f * MathF.PI / 180f;
            float c = MathF.Cos(slope), sn = MathF.Sin(slope);
            var world = new MotionWorld();
            // a floor rising toward -Z, its top through the origin (its normal (0, cos, sin))
            world.AddBox(new GVec3(0f, -0.5f * c, -0.5f * sn), new GVec3(20f, 0.5f, 20f),
                new GVec3(1f, 0f, 0f), new GVec3(0f, c, sn), new GVec3(0f, -sn, c));
            FighterMotionState s = Fighter(world, 0f, 0f, 0.0, bodies);
            for (int t = 0; t < 30; t++)
                s = FighterMotion.Step(s, world);   // the smoothed floor comes to the slope's
            Assert.That(s.OnFloor, Is.True);
            Assert.That(FighterMotion.SetStance(ref s, Stance.Prone, world, true), Is.True);
            Assert.That(s.ProneYaw, Is.EqualTo(0.0).Within(1e-9), "lying the way it faced");
            GVec3 lean = s.ProneTilt;
            s.AimYaw = 1.0;
            for (int t = 0; t < 60; t++)
                s = FighterMotion.Step(s, world);
            Assert.That(s.OnFloor, Is.True);
            Assert.That(s.FloorN.y, Is.EqualTo(c).Within(1e-4), "the floor under it, smoothed");
            Assert.That(s.FloorN.z, Is.EqualTo(sn).Within(1e-4));
            if (bodies)
            {
                Assert.That(s.ProneYaw, Is.EqualTo(1.0).Within(1e-6), "turned to the aim");
                Assert.That(s.ProneTilt, Is.Not.EqualTo(default(GVec3)), "leaning with the slope");
                Assert.That(s.ProneTilt, Is.Not.EqualTo(lean), "as it lies now");
            }
            else
            {
                Assert.That(s.ProneYaw, Is.EqualTo(0.0), "lying as it lay down");
                Assert.That(s.ProneTilt, Is.EqualTo(default(GVec3)), "level");
            }
        }

        [Test]
        public void ABodyLeftInsideAWallIsTakenOut()
        {
            MotionWorld world = Floor();
            world.AddBox(new GVec3(1f, 1.5f, 0f), new GVec3(0.5f, 1.5f, 2f), 0f);   // a wall's face at x = 0.5
            FighterMotionState s = Fighter(world, 0f, 0f);
            s.Position = new GVec3(0.2f, s.Position.y, 0f);                         // 0.06 m into it
            world.Bodies.Publish(s);
            int fixes = FighterBodies.RoomFixes;
            FighterBodies.KeepOutOfRoom(ref s, world);
            Assert.That(FighterBodies.RoomFixes, Is.EqualTo(fixes + 1));
            Assert.That(s.Position.x, Is.EqualTo(0.14f).Within(0.0005f), "out along its way out, all of it at once");
            Assert.That(Depth(world, s), Is.LessThanOrEqualTo(FighterBodies.FIT_SLOP));
        }

        [Test]
        public void GoingProneFacingAWallTheBodyLiesWhereItFits()
        {
            // the glitch: standing still with the face at a wall, PRONE laid the body's head and arms into the wall
            MotionWorld world = Floor();
            world.AddBox(new GVec3(0f, 1.5f, -1f), new GVec3(3f, 1.5f, 0.5f), 0f);   // a wall's face at z = -0.5
            FighterMotionState s = Fighter(world, 0f, 0f, 0.0);                       // faces the wall, 0.14 m off it
            Assert.That(s.Position.z, Is.EqualTo(0f).Within(0.01f));
            GVec3 before = s.Position;
            Assert.That(FighterMotion.ToggleProne(ref s, world), Is.True);
            Assert.That(s.Stance, Is.EqualTo(Stance.Prone));
            Assert.That(Depth(world, s), Is.LessThanOrEqualTo(FighterBodies.FIT_SLOP), "no part of the lying body is in the wall");
            double moved = Math.Sqrt(Math.Pow(s.Position.x - before.x, 2) + Math.Pow(s.Position.z - before.z, 2));
            Assert.That(moved, Is.LessThanOrEqualTo(FighterBodies.NUDGE_MAX + 1e-6), "a nudge of at most NUDGE_MAX");
            for (int t = 0; t < 60; t++)
                s = FighterMotion.Step(s, world);
            Assert.That(Depth(world, s), Is.LessThanOrEqualTo(FighterBodies.FIT_SLOP), "and it stays out lying there");
        }

        [Test]
        public void GoingProneBesideAStandingFighterNeverLiesInsideIt()
        {
            MotionWorld world = Floor();
            FighterMotionState other = Fighter(world, 0f, -0.9f);                     // just ahead of its face
            FighterMotionState s = Fighter(world, 0f, 0f, 0.0);
            Assert.That(FighterMotion.ToggleProne(ref s, world), Is.True);
            Assert.That(Depth(world, s), Is.LessThanOrEqualTo(FighterBodies.FIT_SLOP), "its pads are out of the other's body");
            Assert.That(FlatDistance(s, other), Is.GreaterThan(0.6));
        }

        [Test]
        public void ACornerTooTightToLieInRefusesProneAndSaysSo()
        {
            // a closet 1.0 x 1.0 m: no turn of the lying body (1.24 m behind the feet, 0.72 ahead) fits
            MotionWorld world = Floor();
            world.AddBox(new GVec3(-1f, 1.5f, 0f), new GVec3(0.5f, 1.5f, 1.5f), 0f);   // x = -0.5 face
            world.AddBox(new GVec3(1f, 1.5f, 0f), new GVec3(0.5f, 1.5f, 1.5f), 0f);    // x = 0.5 face
            world.AddBox(new GVec3(0f, 1.5f, -1f), new GVec3(1.5f, 1.5f, 0.5f), 0f);   // z = -0.5 face
            world.AddBox(new GVec3(0f, 1.5f, 1f), new GVec3(1.5f, 1.5f, 0.5f), 0f);    // z = 0.5 face
            FighterMotionState s = Fighter(world, 0f, 0f);
            GVec3 before = s.Position;
            Assert.That(FighterMotion.ToggleProne(ref s, world), Is.False, "NO ROOM");
            Assert.That(s.Stance, Is.EqualTo(Stance.Stand));
            Assert.That(s.Position, Is.EqualTo(before), "it stays as it was");
            // a knock lies down anyway (set_stance(PRONE, true, true)): where it fits within FORCE_REACH, else where it is
            Assert.That(FighterMotion.SetStance(ref s, Stance.Prone, world, true, true), Is.True);
            Assert.That(s.Stance, Is.EqualTo(Stance.Prone));
        }

        [Test]
        public void AKnockInACornerLiesTurnedWhereItFits()
        {
            // a wall ahead and one to the right: the lying body fits turned off its facing, with a nudge (stance_plan)
            MotionWorld world = Floor();
            world.AddBox(new GVec3(0f, 1.5f, -1.2f), new GVec3(3f, 1.5f, 0.5f), 0f);   // z = -0.7 face
            world.AddBox(new GVec3(1.2f, 1.5f, 0f), new GVec3(0.5f, 1.5f, 3f), 0f);    // x = 0.7 face
            world.AddBox(new GVec3(0f, 1.5f, 1.6f), new GVec3(3f, 1.5f, 0.5f), 0f);    // z = 1.1 face: no room behind
            world.AddBox(new GVec3(-1.6f, 1.5f, 0f), new GVec3(0.5f, 1.5f, 3f), 0f);   // x = -1.1 face
            FighterMotionState s = Fighter(world, 0f, 0f);
            GVec3 before = s.Position;
            Assert.That(FighterMotion.SetStance(ref s, Stance.Prone, world, true, true), Is.True);
            Assert.That(s.Stance, Is.EqualTo(Stance.Prone));
            Assert.That(Depth(world, s), Is.LessThanOrEqualTo(FighterBodies.FIT_SLOP), "no part of it in a wall");
            double moved = Math.Sqrt(Math.Pow(s.Position.x - before.x, 2) + Math.Pow(s.Position.z - before.z, 2));
            Assert.That(moved, Is.LessThanOrEqualTo(FighterBodies.NUDGE_MAX + 1e-6), "an ordinary nudge");
            Assert.That(Math.Abs(s.ProneYaw), Is.EqualTo(Math.PI / 4.0).Within(1e-6), "lying turned 45 degrees off its facing");
        }

        [Test]
        public void AKnockInADeadEndFallsOutAsFarAsItMust()
        {
            // a dead end 1 m wide (Goldens/Body knock_dead_end): no turn of the lying body fits within NUDGE_MAX (lying
            // along it the legs are 0.71 m into the end wall, turned round the head 0.15 m), so PRONE is refused; a knock
            // lies down all the same, moved out along a clear way as far as it must (FORCE_REACH: within 0.25 m)
            MotionWorld world = Floor();
            world.AddBox(new GVec3(-1f, 1.5f, 0f), new GVec3(0.5f, 1.5f, 1.5f), 0f);   // x = -0.5 face
            world.AddBox(new GVec3(1f, 1.5f, 0f), new GVec3(0.5f, 1.5f, 1.5f), 0f);    // x = 0.5 face
            world.AddBox(new GVec3(0f, 1.5f, 1f), new GVec3(1.5f, 1.5f, 0.5f), 0f);    // the end: z = 0.5 face
            FighterMotionState s = Fighter(world, 0f, 0f, 0.0);                       // faces the open way (-Z)
            GVec3 before = s.Position;
            Assert.That(FighterMotion.ToggleProne(ref s, world), Is.False, "NO ROOM within NUDGE_MAX");
            Assert.That(s.Stance, Is.EqualTo(Stance.Stand));
            Assert.That(s.Position, Is.EqualTo(before), "nothing moved");
            for (int i = 0; i < FighterBodies.ProneTurns.Length; i++)
            {
                double yaw = GMath.Wrapf(FighterBodies.ProneTurns[i], -Math.PI, Math.PI);
                Assert.That(FighterBodies.RoomDepth(world, s, Stance.Prone, V3.From(before), yaw, V3.Zero), Is.GreaterThan(FighterBodies.NUDGE_MAX),
                    "lying " + yaw + " rad where it stands: deeper in a wall than a nudge takes it out");
            }
            Assert.That(FighterMotion.SetStance(ref s, Stance.Prone, world, true, true), Is.True, "a knock");
            Assert.That(s.Stance, Is.EqualTo(Stance.Prone));
            Assert.That(Depth(world, s), Is.LessThanOrEqualTo(FighterBodies.FIT_SLOP), "where it fits: no part of it in a wall");
            double moved = Math.Sqrt(Math.Pow(s.Position.x - before.x, 2) + Math.Pow(s.Position.z - before.z, 2));
            Assert.That(moved, Is.GreaterThan(FighterBodies.NUDGE_MAX), "farther than a nudge: FORCE_REACH");
            Assert.That(moved, Is.LessThanOrEqualTo(FighterBodies.ForceReach[0] + 1e-6), "as near as it can: the first reach");
            Assert.That(s.Position.z, Is.LessThan(before.z), "out of the end, toward the open way");
            Assert.That(Math.Abs(s.ProneYaw), Is.EqualTo(Math.PI).Within(1e-6), "turned round: its legs to the open way");
            Assert.That(FighterBodies.WayClear(world, V3.From(before), V3.From(s.Position), Stance.Stand, Stance.Prone), Is.True,
                "nothing of the map in between");
            Assert.That(s.EaseOff.x, Is.EqualTo(before.x - s.Position.x).Within(1e-6f), "the drawn body eases over");
            Assert.That(s.EaseOff.z, Is.EqualTo(before.z - s.Position.z).Within(1e-6f));
        }

        [Test]
        public void AKnockBoxedInOnEverySideLiesWhereItIs()
        {
            MotionWorld world = Floor();
            world.AddBox(new GVec3(-1f, 1.5f, 0f), new GVec3(0.5f, 1.5f, 1.5f), 0f);
            world.AddBox(new GVec3(1f, 1.5f, 0f), new GVec3(0.5f, 1.5f, 1.5f), 0f);
            world.AddBox(new GVec3(0f, 1.5f, 1f), new GVec3(1.5f, 1.5f, 0.5f), 0f);
            world.AddBox(new GVec3(0f, 1.5f, -1f), new GVec3(1.5f, 1.5f, 0.5f), 0f);
            FighterMotionState s = Fighter(world, 0f, 0f, 0.0);
            GVec3 before = s.Position;
            Assert.That(FighterMotion.SetStance(ref s, Stance.Prone, world, true, true), Is.True, "a knock lies down anyway");
            Assert.That(s.Stance, Is.EqualTo(Stance.Prone));
            Assert.That(s.Position, Is.EqualTo(before), "no room within FORCE_REACH: where it is, as it faced");
            Assert.That(s.ProneYaw, Is.EqualTo(0.0));
        }

        [Test]
        public void UnderALowRoofTheBodyCannotStandAndAJumpSaysNoRoom()
        {
            MotionWorld world = Floor();
            world.AddBox(new GVec3(0f, 1.05f, 0f), new GVec3(3f, 0.1f, 3f), 0f);       // a roof's underside at 0.95 m
            FighterMotionState s = FighterMotion.Spawn(new GVec3(0f, 0f, 0f), 0.0, world);
            s.BodyId = world.Bodies.Add();
            s.BodiesOn = true;
            Assert.That(FighterMotion.SetStance(ref s, Stance.Prone, world, true, true), Is.True);
            for (int i = 0; i < 10; i++)
                s = FighterMotion.Step(s, world);
            Assert.That(FighterMotion.ToggleProne(ref s, world), Is.False, "no head room to stand");
            Assert.That(FighterMotion.ToggleCrouch(ref s, world), Is.False, "nor to crouch");
            FighterMotion.DoJump(ref s);
            s = FighterMotion.Step(s, world);
            Assert.That(s.StanceRefused, Is.True, "the jump's stand-up is refused: the HUD says NO ROOM");
            Assert.That(s.Stance, Is.EqualTo(Stance.Prone));
            s = FighterMotion.Step(s, world);
            Assert.That(s.StanceRefused, Is.False, "for that tick only");
        }

        [Test]
        public void KnockedOrDeadTheRefusalIsNotTold()
        {
            MotionWorld world = Floor();
            FighterMotionState s = Fighter(world, 0f, 0f);
            s.Knocked = true;
            Assert.That(FighterMotion.ToggleCrouch(ref s, world), Is.True, "player.gd _stance_or_no_room: or knocked");
            Assert.That(s.Stance, Is.EqualTo(Stance.Stand));
        }

        [Test]
        public void TheLyingBodyTurnsToTheAimOnlyAsFarAsItFits()
        {
            MotionWorld world = Floor();
            FighterMotionState s = Fighter(world, 0f, 0f, 0.0);
            Assert.That(FighterMotion.SetStance(ref s, Stance.Prone, world, true), Is.True);
            Assert.That(s.ProneYaw, Is.EqualTo(0.0).Within(1e-9));
            s.AimYaw = 1.0;
            s = FighterMotion.Step(s, world);
            Assert.That(s.ProneYaw, Is.EqualTo(FighterBodies.PRONE_TURN_RATE / 60.0).Within(1e-6), "PRONE_TURN_RATE a tick");
            for (int t = 0; t < 30; t++)
                s = FighterMotion.Step(s, world);
            Assert.That(s.ProneYaw, Is.EqualTo(1.0).Within(1e-6), "it gets there");
            // a wall where its legs would swing: it stops short
            world.AddBox(new GVec3(-1.2f, 1.5f, 0f), new GVec3(0.5f, 1.5f, 3f), 0f);    // x = -0.7 face
            world.Bodies.Publish(s);
            s.AimYaw = -1.4;
            for (int t = 0; t < 60; t++)
                s = FighterMotion.Step(s, world);
            Assert.That(Depth(world, s), Is.LessThanOrEqualTo(FighterBodies.FIT_SLOP), "never turned into the wall");
            Assert.That(s.ProneYaw, Is.GreaterThan(-1.4), "it stopped short of the aim");
        }

        [Test]
        public void LyingTheShotGoesOnlyOnceTheBodyFacesTheAim()
        {
            var s = new FighterMotionState { Stance = Stance.Prone, ProneYaw = 0.0, AimYaw = 0.5 };
            Assert.That(FighterBodies.ProneFacesAim(s), Is.True);
            s.AimYaw = 0.7;
            Assert.That(FighterBodies.ProneFacesAim(s), Is.False, "PRONE_FIRE_CONE 0.6 rad");
            s.Stance = Stance.Crouch;
            Assert.That(FighterBodies.ProneFacesAim(s), Is.True, "on its feet: always");
        }

        [Test]
        public void ALyingBodyLeansWithASlopeOnlyPastTiltMin()
        {
            Assert.That(FighterBodies.TiltFor(0.0, new GVec3(0f, 1f, 0f)), Is.EqualTo(default(GVec3)), "flat: level");
            float a = 0.06f;                                                            // under TILT_MIN
            Assert.That(FighterBodies.TiltFor(0.0, new GVec3(MathF.Sin(a), MathF.Cos(a), 0f)), Is.EqualTo(default(GVec3)));
            float b = 0.2f;                                                             // a slope down to the right
            GVec3 tilt = FighterBodies.TiltFor(0.0, new GVec3(MathF.Sin(b), MathF.Cos(b), 0f));
            Assert.That(tilt.x, Is.EqualTo(0f).Within(1e-6f));
            Assert.That(tilt.z, Is.EqualTo(-0.2f).Within(1e-5f), "it rolls with the slope");
        }

        [Test]
        public void ANudgeEasesTheDrawnBodyOver()
        {
            var s = new FighterMotionState { EaseFrom = new GVec3(0.08f, 0f, 0f), EaseOff = new GVec3(0.08f, 0f, 0f), EaseT = 0.0 };
            FighterBodies.DrawOffsets(ref s, 0.125);
            Assert.That(s.EaseOff.x, Is.EqualTo(0.04f).Within(1e-6f), "halfway at half EASE_S (smoothstep)");
            FighterBodies.DrawOffsets(ref s, 0.2);
            Assert.That(s.EaseOff.x, Is.EqualTo(0f), "eased out");
            Assert.That(s.EaseT, Is.EqualTo(1.0));
        }

        [Test]
        public void ANudgeForRoomMovesTheFeetAndTheDrawnBodyStaysWhereItWas()
        {
            // a wall's face 0.6 m ahead (+X): lying there the head pad (0.37 + 0.28 m ahead) would be 0.05 m in it
            MotionWorld world = Floor();
            world.AddBox(new GVec3(1.1f, 1.5f, 0f), new GVec3(0.5f, 1.5f, 2f), 0f);
            FighterMotionState s = Fighter(world, 0f, 0f, -Math.PI / 2.0);            // faces +X
            GVec3 feet = s.Position;
            Assert.That(FighterMotion.ToggleProne(ref s, world), Is.True);
            Assert.That(s.ProneYaw, Is.EqualTo(-Math.PI / 2.0).Within(1e-9), "lying the way it faced: a nudge, no turn");
            Assert.That(s.Position.x - feet.x, Is.EqualTo(-0.051f).Within(0.0015f), "back off the wall by the depth + FIT_SLOP / 2");
            Assert.That(s.Nudged.x, Is.EqualTo(s.Position.x - feet.x), "_nudged(by): its owner's drawn tick goes with it");
            Assert.That(s.EaseOff.x, Is.EqualTo(feet.x - s.Position.x).Within(1e-6f), "drawn where it was (_ease_off)");
            Assert.That(s.EaseT, Is.EqualTo(0.0));
            Assert.That(Depth(world, s), Is.LessThanOrEqualTo(FighterBodies.FIT_SLOP));
            s = FighterMotion.Step(s, world);
            Assert.That(s.Nudged, Is.EqualTo(default(GVec3)), "a tick's nudges are that tick's own");
            Assert.That(s.EaseOff.x, Is.Not.EqualTo(0f), "the drawn offset eases out in the frames (DrawOffsets), not the tick");
        }

        [Test]
        public void ABotsTickTurnsItsDrawnBodyTheWayItLies()
        {
            MotionWorld world = Floor();
            FighterMotionState bot = Fighter(world, 0f, 0f);
            bot.BodyFacesLie = true;
            Assert.That(FighterMotion.ToggleProne(ref bot, world), Is.True);
            bot.AimYaw = 1.0;
            bot = FighterMotion.Step(bot, world);
            Assert.That(bot.ProneYaw, Is.EqualTo(FighterBodies.PRONE_TURN_RATE * FighterMotion.Dt).Within(1e-9), "turning over at its pace");
            Assert.That(bot.BodyTurn, Is.EqualTo(GMath.Wrapf(bot.ProneYaw - bot.AimYaw, -Math.PI, Math.PI)), "drawn the way it lies");
            FighterMotionState player = Fighter(world, 3f, 0f);
            Assert.That(FighterMotion.ToggleProne(ref player, world), Is.True);
            player.BodyTurn = 0.25;
            player.AimYaw = 1.0;
            player = FighterMotion.Step(player, world);
            Assert.That(player.BodyTurn, Is.EqualTo(0.25), "the player's body_turn is its frames' (player.gd _update_body_turn)");
            Assert.That(FighterMotion.ToggleProne(ref bot, world), Is.True);
            bot = FighterMotion.Step(bot, world);
            Assert.That(bot.BodyTurn, Is.EqualTo(0.0), "on its feet a bot's body faces its aim");
        }

        [Test]
        public void ALyingBodyCrawlingAtAWallStopsWhereItsHeadAndArmsMeetIt()
        {
            // fighter.gd: the prone pads are shapes of the body, so move_and_slide sweeps them with the capsule: the move
            // itself stops a body crawling head first at a wall where the head and arms pad meets it (the capsule 0.32
            // short of it), and nothing is left to take out of the wall afterwards
            MotionWorld world = Floor();
            world.AddBox(new GVec3(0f, 1.5f, -2f), new GVec3(3f, 1.5f, 0.5f), 0f);   // a wall's face at z = -1.5
            FighterMotionState s = Lying(world, 0f, 0f, 0.0);                        // lies facing -Z, at the wall
            int fixes = FighterBodies.RoomFixes;
            double firstWall = double.NaN;
            for (int t = 0; t < 150; t++)
            {
                s.MoveDir = new GVec2(0f, 1f);
                s = FighterMotion.Step(s, world);
                if (s.OnWall && double.IsNaN(firstWall))
                    firstWall = s.Position.z;
                Assert.That(Depth(world, s), Is.LessThanOrEqualTo(FighterBodies.FIT_SLOP), "tick " + t + ": no part of it in the wall");
            }
            // the head and arms pad: 0.37 ahead of the feet, PRONE_PAD_R 0.28 (move_and_slide on the floor cancels a step
            // into a wall shorter than 20 mm: the first touch may stop it a tick's crawl short)
            const double atWall = -1.5 + 0.37 + 0.28;
            Assert.That(firstWall, Is.InRange(atWall, atWall + FighterMotion.PRONE_SPEED / 60.0 + 0.001), "its move met the wall with the pad");
            Assert.That(s.Position.z, Is.EqualTo(atWall).Within(0.002), "it lies with the pad at the wall");
            Assert.That(FighterBodies.RoomFixes, Is.EqualTo(fixes), "nothing to take out of the wall after the moves");
        }

        [Test]
        public void AWalkerMeetsALyingBodysLegsInItsOwnMove()
        {
            // the other way round: the lying body's pads are shapes the other fighters' moves meet (LAYER_BODY)
            MotionWorld world = Floor();
            FighterMotionState lying = Lying(world, 0f, 0f, 0.0);                    // faces -Z: its legs toward +Z
            FighterMotionState walker = Fighter(world, 0.03f, 3f);                   // behind it, walking at the legs
            double firstWall = double.NaN;
            for (int t = 0; t < 120; t++)
            {
                walker.MoveDir = new GVec2(0f, 1f);
                walker = FighterMotion.Step(walker, world);
                lying = FighterMotion.Step(lying, world);
                if (walker.OnWall && double.IsNaN(firstWall))
                    firstWall = walker.Position.z;
            }
            // the legs pad 0.93 behind the lying feet (PRONE_PAD_R 0.28), the walker's capsule 0.36: well short of the
            // lying capsule (0.32 + 0.36 from its feet)
            Assert.That(firstWall, Is.EqualTo(0.93 + 0.28 + 0.36).Within(0.01), "its move stopped at the legs");
            Assert.That(walker.Position.z, Is.EqualTo(0.93 + 0.28 + 0.36).Within(0.01), "it stands at the legs");
            Assert.That(lying.Position.z, Is.EqualTo(0f).Within(0.001), "the lying body is not shoved");
        }

        // ------------------------------------------------------------------ what others ask of the bodies

        static FighterMotionState Lying(MotionWorld world, float x, float z, double yaw)
        {
            FighterMotionState s = Fighter(world, x, z, yaw);
            Assert.That(FighterMotion.SetStance(ref s, Stance.Prone, world, true), Is.True);
            return s;
        }

        static GVec3 Along(double yaw) => new GVec3((float)-Math.Sin(yaw), 0f, (float)-Math.Cos(yaw));

        [Test]
        public void AQuickWallStandsPastTheThrowersOwnLyingLegs()
        {
            // fighter.gd shield_spot (96693997): lying along yaw 0 with the aim back over the legs, the wall stands past
            // the legs' pad (0.93 m behind the feet, r 0.28: its middle (THICK + 0.06) / 2 + 0.28 + 0.05 m clear of it)
            MotionWorld world = Floor();
            FighterMotionState s = Fighter(world, 0f, 0f, 0.0);
            Assert.That(FighterBodies.WallLeast(world, s, Along(Math.PI)), Is.EqualTo(0.9), "on its feet: 0.9 m (its capsule is at its feet)");
            world.Bodies.Remove(s.BodyId);                                          // (the same fighter, lying where it stood)
            s = Lying(world, 0f, 0f, 0.0);
            double reach = (ShieldWallBoxes.THICK + 0.06) * 0.5 + FighterBodies.PRONE_PAD_R + 0.05;
            double bend = ShieldWallBoxes.BEND * (1.0 - Math.Cos(0.03 / ShieldWallBoxes.BEND));      // the legs 0.03 m to the side
            Assert.That(FighterBodies.WallLeast(world, s, Along(Math.PI)), Is.EqualTo(0.93 + bend + reach).Within(1e-6),
                "straight back over the legs: 1.44 m");
            Assert.That(FighterBodies.WallLeast(world, s, Along(0.0)), Is.EqualTo(0.9), "ahead, over the head: 0.9 m");
            double least = FighterBodies.WallLeast(world, s, Along(Math.PI * 0.75));
            Assert.That(least, Is.GreaterThan(1.1).And.LessThan(1.44), "back at a slant: past the legs' pad as it lies across the way");
            double dist = 1.2;
            Assert.That(FighterBodies.WallClearOfBodies(world, s, Along(Math.PI), 1.44, ref dist), Is.True, "nobody else about");
            Assert.That(dist, Is.EqualTo(1.2));
        }

        [Test]
        public void AQuickWallIsNeverPutInsideAnotherFighter()
        {
            // fighter.gd shield_spot (214088be): nearer, in front of a fighter in the way (any team); none so close that the
            // wall would stand in their body
            MotionWorld world = Floor();
            FighterMotionState me = Fighter(world, 0f, 0f, 0.0);
            FighterMotionState other = Fighter(world, 0f, -1.8f);                     // 1.8 m ahead (-Z)
            double reach = (ShieldWallBoxes.THICK + 0.06) * 0.5 + FighterMotion.STAND_RADIUS + 0.05;
            double dist = 2.2;
            Assert.That(FighterBodies.WallClearOfBodies(world, me, Along(0.0), 0.9, ref dist), Is.True);
            Assert.That(dist, Is.EqualTo(1.8 - reach).Within(1e-5), "its middle in front of the other's body");
            dist = 1.0;
            Assert.That(FighterBodies.WallClearOfBodies(world, me, Along(0.0), 0.9, ref dist), Is.True);
            Assert.That(dist, Is.EqualTo(1.0), "already short of it: as it was");
            other.Position = new GVec3(0f, 0f, -1.2f);
            world.Bodies.Publish(other);
            dist = 2.2;
            Assert.That(FighterBodies.WallClearOfBodies(world, me, Along(0.0), 0.9, ref dist), Is.False, "1.2 m ahead: no room for a wall");
            other.Position = new GVec3(2.5f, 0f, -1.2f);                              // off past the wall's end
            world.Bodies.Publish(other);
            dist = 2.2;
            Assert.That(FighterBodies.WallClearOfBodies(world, me, Along(0.0), 0.9, ref dist), Is.True);
            Assert.That(dist, Is.EqualTo(2.2), "off to the side of the wall");
            other.Position = new GVec3(0f, 2.6f, -1.5f);                              // on a ledge above the wall's top
            world.Bodies.Publish(other);
            dist = 2.2;
            Assert.That(FighterBodies.WallClearOfBodies(world, me, Along(0.0), 0.9, ref dist), Is.True);
            Assert.That(dist, Is.EqualTo(2.2), "above the wall: no matter");
            other.Position = new GVec3(0f, 0f, -1.5f);
            other.Alive = false;
            world.Bodies.Publish(other);
            Assert.That(FighterBodies.WallClearOfBodies(world, me, Along(0.0), 0.9, ref dist), Is.True, "the dead are no bodies");
            Assert.That(dist, Is.EqualTo(2.2));
        }

        [Test]
        public void ABotsWayIsBlockedByAnotherFightersBodyNotItsOwn()
        {
            // bot.gd _blocked (214088be): LAYER_BODY | LAYER_PUPPET, its own body left out; a 1.3 m ray 0.6 m up
            MotionWorld world = Floor();
            FighterMotionState bot = Fighter(world, 0f, 0f);
            FighterMotionState other = Fighter(world, 0f, -1.5f);
            var from = new GVec3(0f, 0.6f, 0f);
            Assert.That(FighterBodies.SegmentMeetsBodies(world, bot.BodyId, from, from + new GVec3(0f, 0f, -1.3f)), Is.True,
                "the other's capsule 1.14 m off");
            Assert.That(FighterBodies.SegmentMeetsBodies(world, bot.BodyId, from, from + new GVec3(0f, 0f, 1.3f)), Is.False,
                "nothing that way: its own body left out");
            var back = new GVec3(0f, 0.6f, -1.5f);
            Assert.That(FighterBodies.SegmentMeetsBodies(world, other.BodyId, back, back + new GVec3(0f, 0f, 1.3f)), Is.True,
                "the other's way to the bot: the bot's body (a team mate's too)");
            other.Position = new GVec3(0f, 0f, -1.7f);
            world.Bodies.Publish(other);
            Assert.That(FighterBodies.SegmentMeetsBodies(world, bot.BodyId, from, from + new GVec3(0f, 0f, -1.3f)), Is.False,
                "1.34 m off: past the reach");
            world.Bodies.Remove(other.BodyId);
            other = Lying(world, 0f, -2.3f, 0.0);                                    // its legs toward the bot
            Assert.That(FighterBodies.SegmentMeetsBodies(world, bot.BodyId, from, from + new GVec3(0f, 0f, -1.3f)), Is.False,
                "the lying legs' pads (0.3 m up, r 0.28) are under the ray");
        }

        [Test]
        public void ABotsRayMeetsABodyThatDiedUntilTheEndOfThePhysicsTickItDiedIn()
        {
            // bot.gd _blocked's ray (intersect_ray, LAYER_BODY in its mask) meets the bodies on the fighters' layer: die()
            // takes a body off it with set_deferred, at the end of the physics frame it died in, so a bot thinking later in
            // that tick still finds its way blocked by the one that just fell; from the next tick on the way is clear
            MotionWorld world = Floor();
            FighterMotionState bot = Fighter(world, 0f, 0f);
            FighterMotionState other = Fighter(world, 0f, -1.5f);
            var from = new GVec3(0f, 0.6f, 0f);
            var to = from + new GVec3(0f, 0f, -1.3f);
            world.Bodies.PhysicsFrame(100);
            Assert.That(FighterBodies.SegmentMeetsBodies(world, bot.BodyId, from, to), Is.True, "the living body 1.14 m off");
            other.Alive = false;                                                       // dies at the tick's start
            world.Bodies.Publish(other);
            Assert.That(FighterBodies.SegmentMeetsBodies(world, bot.BodyId, from, to), Is.True,
                "still on LAYER_BODY to the end of the physics frame it died in");
            world.Bodies.PhysicsFrame(100);
            Assert.That(FighterBodies.SegmentMeetsBodies(world, bot.BodyId, from, to), Is.True, "the same frame told again");
            world.Bodies.PhysicsFrame(101);
            Assert.That(FighterBodies.SegmentMeetsBodies(world, bot.BodyId, from, to), Is.False, "the next tick: off the layer");
            bot = FighterMotion.Step(bot, world);
            other = FighterMotion.Step(other, world);
            world.Bodies.PhysicsFrame(102);
            Assert.That(FighterBodies.SegmentMeetsBodies(world, bot.BodyId, from, to), Is.False, "and never again");
            other.Alive = true;                                                        // reset_for_round: on it at once
            world.Bodies.Publish(other);
            Assert.That(FighterBodies.SegmentMeetsBodies(world, bot.BodyId, from, to), Is.True, "back for the next round");
        }

        [Test]
        public void ABotStopsToReviveNearEnoughOnTheFloorAndWithinRange()
        {
            // bot.gd _team_errand (b5f1a20c): flat within REVIVE_RANGE - 0.3, 3-D within REVIVE_RANGE
            var down = new GVec3(0f, 0f, 0f);
            Assert.That(FighterBodies.NearEnoughToRevive(new GVec3(1.65f, 0f, 0f), down), Is.True, "1.65 m on the flat");
            Assert.That(FighterBodies.NearEnoughToRevive(new GVec3(1.75f, 0f, 0f), down), Is.False, "1.75 m on the flat");
            Assert.That(FighterBodies.NearEnoughToRevive(new GVec3(1.6f, -0.6f, 0f), down), Is.True, "1.6 m on the floor, 1.71 m in 3-D");
            Assert.That(FighterBodies.NearEnoughToRevive(new GVec3(1.5f, -1.4f, 0f), down), Is.False, "1.5 m on the floor, 2.05 m in 3-D");
        }

        [TestCase(15.0)]
        [TestCase(20.0)]
        public void ABotComingUpASlopeIsHeldOffByAKnockedMatesLegsWithinReach(double degrees)
        {
            // tests/collide_check.gd "revive" (b5f1a20c): a mate knocked down on a slope, lying up it (its legs down the
            // slope), and a bot below walking straight at it. The legs hold the bot off farther than REVIVE_RANGE - 0.4 in
            // 3-D (the old stop, which it never reached); it stops to revive once near enough on the floor and in range.
            MotionWorld world = Floor();
            double a = degrees * Math.PI / 180.0;
            float c = (float)Math.Cos(a), sn = (float)Math.Sin(a);
            // a slope rising toward -z from about z = -1 (0.777 m up at z = -3.9), as the check's
            world.AddBox(new GVec3(0f, (float)(0.777 - 0.2 * c), (float)(-3.9 - 0.2 * sn)), new GVec3(1.5f, 0.2f, 3.2f),
                new GVec3(1f, 0f, 0f), new GVec3(0f, c, sn), new GVec3(0f, -sn, c));
            FighterMotionState mate = FighterMotion.Spawn(new GVec3(0f, 0.85f, -3.4f), 0.0, world);
            mate.BodyId = world.Bodies.Add();
            mate.BodiesOn = true;
            world.Bodies.Publish(mate);
            FighterMotionState bot = Fighter(world, 0f, 0.5f, 0.0);
            for (int t = 0; t < 20; t++)
                mate = FighterMotion.Step(mate, world);
            Assert.That(FighterMotion.SetStance(ref mate, Stance.Prone, world, true, true), Is.True, "knocked: down where it is");
            mate.Knocked = true;
            for (int t = 0; t < 30; t++)
                mate = FighterMotion.Step(mate, world);
            int still = 0;
            double nearest = double.PositiveInfinity;
            for (int t = 0; t < 240; t++)
            {
                bool stop = FighterBodies.NearEnoughToRevive(bot.Position, mate.Position);
                GVec3 to = mate.Position - bot.Position;
                bot.AimYaw = Math.Atan2(-to.x, -to.z);
                bot.MoveDir = stop ? GVec2.ZERO : new GVec2(0f, 1f);
                still = stop ? still + 1 : 0;
                bot = FighterMotion.Step(bot, world);
                mate = FighterMotion.Step(mate, world);
                nearest = Math.Min(nearest, bot.Position.DistanceTo(mate.Position));
                Assert.That(Depth(world, bot), Is.LessThanOrEqualTo(0.01), "tick " + t + ": the bot never in the mate's body");
            }
            Assert.That(still, Is.GreaterThanOrEqualTo(30), "it stands still to revive");
            Assert.That(bot.Position.DistanceTo(mate.Position), Is.LessThanOrEqualTo(Core.Rules.Combat.FighterRules.REVIVE_RANGE));

            // walking on regardless (the old stop, 3-D within REVIVE_RANGE - 0.4): the legs hold it off short of that
            for (int t = 0; t < 240; t++)
            {
                GVec3 to = mate.Position - bot.Position;
                bot.AimYaw = Math.Atan2(-to.x, -to.z);
                bot.MoveDir = new GVec2(0f, 1f);
                bot = FighterMotion.Step(bot, world);
                mate = FighterMotion.Step(mate, world);
                nearest = Math.Min(nearest, bot.Position.DistanceTo(mate.Position));
            }
            Assert.That(nearest, Is.GreaterThan(Core.Rules.Combat.FighterRules.REVIVE_RANGE - 0.4),
                "held off by the legs farther than the old stop in 3-D");
            Assert.That(FighterBodies.NearEnoughToRevive(bot.Position, mate.Position), Is.True, "where it is held: near enough");
        }

        [Test]
        public void TheRosterGivesIdsAgainOnlyOnceFreed()
        {
            var roster = new BodyRoster();
            int a = roster.Add(), b = roster.Add();
            Assert.That(a, Is.EqualTo(1));
            Assert.That(b, Is.EqualTo(2));
            roster.Remove(a);
            Assert.That(roster.Has(a), Is.False);
            Assert.That(roster.Add(), Is.EqualTo(1));
            Assert.That(roster.Has(0), Is.False, "0 is no body");
        }
    }
}
