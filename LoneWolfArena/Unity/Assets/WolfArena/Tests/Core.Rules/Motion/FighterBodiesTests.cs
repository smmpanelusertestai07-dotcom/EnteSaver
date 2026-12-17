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
            MotionWorld world = Floor();
            FighterMotionState dead = Fighter(world, 0f, 0f);
            dead.Alive = false;
            world.Bodies.Publish(dead);
            FighterMotionState walker = Fighter(world, 0f, 1.5f);
            for (int t = 0; t < 90; t++)
            {
                walker.MoveDir = new GVec2(0f, 1f);
                walker = FighterMotion.Step(walker, world);
            }
            Assert.That(walker.Position.z, Is.LessThan(-0.5f), "it walks over where the body lies (fighter.gd die(): off LAYER_BODY)");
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
        public void AKnockInATightSpotFallsOutAsFarAsItMust()
        {
            // a wall ahead and one to the right: the lying body fits only moved out of the corner (FORCE_REACH)
            MotionWorld world = Floor();
            world.AddBox(new GVec3(0f, 1.5f, -1.2f), new GVec3(3f, 1.5f, 0.5f), 0f);   // z = -0.7 face
            world.AddBox(new GVec3(1.2f, 1.5f, 0f), new GVec3(0.5f, 1.5f, 3f), 0f);    // x = 0.7 face
            world.AddBox(new GVec3(0f, 1.5f, 1.6f), new GVec3(3f, 1.5f, 0.5f), 0f);    // z = 1.1 face: no room behind
            world.AddBox(new GVec3(-1.6f, 1.5f, 0f), new GVec3(0.5f, 1.5f, 3f), 0f);   // x = -1.1 face
            FighterMotionState s = Fighter(world, 0f, 0f);
            bool fits = FighterMotion.SetStance(ref s, Stance.Prone, world, true, true);
            Assert.That(fits, Is.True);
            Assert.That(s.Stance, Is.EqualTo(Stance.Prone));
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
