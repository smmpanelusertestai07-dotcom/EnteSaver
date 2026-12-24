// The LAN duel's opponent, tests only: where it is drawn while its states are late, near something it cannot go through
// (NetPuppet.StopAtWalls: UNITY ONLY, Tools/ported_from/gap_lan_motion.txt, so by hand and against what the fighter
// really did meanwhile, no golden). Its places are to the centimetre, as the session sends them (Cloud.compact_state).
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules.Map;
using WolfArena.Core.Rules.Motion;
using WolfArena.Core.Rules.Net;

namespace WolfArena.Core.Rules.Tests
{
    [Category("Golden")]
    public sealed class LateStateTests
    {
        static readonly int[] Late = { 3, 6, 9 };               // ticks past the newest state: 50, 100 and EXTRAP_MS = 150 ms

        static GVec3 Sent(GVec3 p) =>
            new GVec3((float)GMath.Snapped(p.x, 0.01), (float)GMath.Snapped(p.y, 0.01), (float)GMath.Snapped(p.z, 0.01));

        static string At(GVec3 v) => string.Format(CultureInfo.InvariantCulture, "({0:F3}, {1:F3}, {2:F3})", v.x, v.y, v.z);

        static double InTheMap(MotionWorld world, in FighterMotionState s, GVec3 at)
        {
            var met = new OverlapList();
            FighterBodies.Overlaps(world, s, s.Stance, V3.From(at), s.ProneYaw, V3.From(s.ProneTilt), false, false, met);
            return met.DeepestDepth();
        }

        /// <summary>What a run is told of each carried-on place: the state, how late (ticks), the smoother's, ours, the truth.</summary>
        delegate void Drawn(in FighterMotionState sent, int late, NetPose pose, GVec3 here, GVec3 truth);

        // `ticks` of a fighter run by `steer`: its states, each the newest for a while
        static void Play(MotionWorld world, FighterMotionState s, int ticks, Action<int, FighterMotionState[]> steer, Drawn drawn)
        {
            var was = new FighterMotionState[ticks + Late[2] + 1];
            var one = new[] { s };
            for (int t = 0; t < was.Length; t++)
            {
                steer(t, one);
                was[t] = one[0] = FighterMotion.Step(one[0], world);
            }
            var smooth = new NetSmoother();
            for (int k = 0; 3 * k < ticks; k++)
            {
                smooth.Push(Sent(was[3 * k].Position), 0.0, 0.0, 1000 + 50 * k, 1000 + 50 * k);
                foreach (int late in Late)
                {
                    smooth.Sample(1000 + 50 * k + NetSmoother.DELAY_MS + late * 1000.0 / 60.0, out NetPose pose);
                    if (pose.CarriedOn)
                        drawn(was[3 * k], late, pose, NetPuppet.StopAtWalls(was[3 * k], pose.From, pose.Pos, world), was[3 * k + late].Position);
                }
            }
        }

        // the floor and a wall `turn` round, its face through the origin, the free side toward `free`
        static MotionWorld WithAWall(float turn, out GVec3 free, out GVec3 along)
        {
            var world = new MotionWorld();
            world.AddBox(new GVec3(0f, -0.5f, 0f), new GVec3(40f, 0.5f, 40f), 0f);
            float c = MathF.Cos(turn), n = MathF.Sin(turn);
            along = new GVec3(c, 0f, -n);
            free = new GVec3(n, 0f, c);
            world.AddBox(free * -0.35f + new GVec3(0f, 2f, 0f), new GVec3(30f, 2f, 0.35f), turn);
            return world;
        }

        /// <summary>
        /// A fighter that runs along a wall, its shoulder at it, runs on along it while its states are late: it stopped dead
        /// at its newest state (a state's centimetre is into the wall as often as off it), then leapt after itself.
        /// (Slants at which the player's own step runs on evenly: at one in ten FighterMotion holds him up at the wall for a
        /// moment, at the run of 4.6 m/s as at this one's, and then the two are apart for that; in the Editor 2.1 is one of them.)
        /// </summary>
        [TestCase(0f)]
        [TestCase(0.3f)]
        [TestCase(0.7853982f)]
        [TestCase(2f)]
        [TestCase(-1.2f)]
        public void AlongAWallItRunsOn(float turn)
        {
            MotionWorld world = WithAWall(turn, out GVec3 free, out GVec3 along);
            FighterMotionState s = FighterMotion.Spawn(along * -8f + free * 0.4f, Math.Atan2(-along.x, -along.z), world);
            double worst = 0.0, deepest = 0.0;
            int n = 0;
            Play(world, s, 150, (t, f) => f[0].MoveDir = t < 5 ? default : new GVec2(-0.2f, 0.98f), (in FighterMotionState sent, int late, NetPose pose, GVec3 here, GVec3 truth) =>
            {
                if (sent.Velocity.Length() < 3.78f || sent.Position.DistanceTo(s.Position) < 0.5f)
                    return;                                     // (off, and up to the wall)
                n++;
                worst = Math.Max(worst, here.DistanceTo(truth));
                deepest = Math.Max(deepest, InTheMap(world, sent, here) - InTheMap(world, sent, pose.From));
            });
            TestContext.WriteLine(GStr.Num(n) + " places: at most " + GStr.Num(worst * 1000.0, 1) + " mm off its player's, " + GStr.Num(deepest * 1000.0, 2) + " mm deeper in the wall");
            Assert.That(n, Is.GreaterThan(60));
            Assert.That(worst, Is.LessThan(0.06), "a run's centimetres carried on over 150 ms, no more");
            Assert.That(deepest, Is.LessThan(0.002));
        }

        /// <summary>A jump up a wall it stands against goes on up (it hung at its newest state).</summary>
        [TestCase(0f)]
        [TestCase(1.1f)]
        public void BesideAWallItsJumpGoesOn(float turn)
        {
            MotionWorld world = WithAWall(turn, out GVec3 free, out GVec3 along);
            // (a corner: a second wall across the first)
            world.AddBox(along * 1.35f + new GVec3(0f, 2f, 0f), new GVec3(0.35f, 2f, 6f), turn);
            FighterMotionState s = FighterMotion.Spawn(along * 0.55f + free * 0.45f, Math.Atan2(-along.x, -along.z), world);
            int up = 0;
            Play(world, s, 90, (t, f) =>
            {
                f[0].MoveDir = new GVec2(-0.5f, 0.8f);          // into the corner
                f[0].WantJump = t == 30;
            }, (in FighterMotionState sent, int late, NetPose pose, GVec3 here, GVec3 truth) =>
            {
                if (pose.Pos.y < pose.From.y + 0.1f)
                    return;
                up++;
                string what = "from " + At(pose.From) + " to " + At(pose.Pos) + ": " + At(here) + ", truly " + At(truth);
                Assert.That(here.y, Is.EqualTo(pose.Pos.y).Within(0.002f), what);
                Assert.That(new GVec2(here.x - truth.x, here.z - truth.z).Length(), Is.LessThan(0.02f), what);
            });
            Assert.That(up, Is.GreaterThan(10));
        }

        /// <summary>A wall it runs up to stops it, and one it meets at a slant turns it along; however fast it is told to go, it is never through.</summary>
        [TestCase(0f, 6.5f)]
        [TestCase(0.6f, 6.5f)]
        [TestCase(1.2f, 6.5f)]
        [TestCase(0f, 15f)]
        [TestCase(0.6f, 15f)]
        public void AWallItComesToIsNeverPassed(float slant, float speed)
        {
            MotionWorld world = WithAWall(0f, out _, out _);
            ShieldWallBoxes.Add(world, new GVec3(0f, 0f, 12f), new GVec3(0f, 0f, -1f));
            var s = new FighterMotionState { Stance = Stance.Stand, Alive = true };
            float radius = (float)FighterMotion.StanceRadius(Stance.Stand);
            for (int k = 0; k < 40; k++)
            {
                // to the wall at z = 0, and from the same side to the shield wall
                var way = new GVec3(MathF.Sin(slant), 0f, -MathF.Cos(slant)) * (speed * 0.15f);
                var from = new GVec3(0f, 0f, radius + 0.01f + 0.05f * k);
                GVec3 here = NetPuppet.StopAtWalls(s, from, from + way, world), straight = from + way;
                string what = At(from) + " to " + At(straight) + ": " + At(here);
                Assert.That(here.z, Is.GreaterThan(radius - 0.002f), what + ": in the wall");
                Assert.That(here.x, Is.EqualTo(straight.x).Within(0.002f), what + ": along it as before");
                if (straight.z > radius + 0.001f)
                    Assert.That(here, Is.EqualTo(straight), what + ": nothing in its way");
                else
                    Assert.That(here.z, Is.LessThan(radius + 0.002f), what + ": up to it");

                from.z += 12.2f;
                here = NetPuppet.StopAtWalls(s, from, from + way, world);
                what = At(from) + " to " + At(from + way) + ": " + At(here);
                Assert.That(InTheMap(world, s, here), Is.LessThan(0.002), what + ": in the shield wall");
                if (Math.Abs(here.x) < 1.6f)
                    Assert.That(here.z, Is.GreaterThan(12f), what + ": through it");
            }
        }

        /// <summary>
        /// A wall that stands in it here alone (each phone keeps a shield wall clear of its own player: ShieldWallBoxes.ClearSpot)
        /// does not hold it: it goes on as its phone says.
        /// </summary>
        [Test]
        public void AWallThatStandsInItHereAloneDoesNotHoldIt()
        {
            MotionWorld world = WithAWall(0f, out _, out _);
            ShieldWallBoxes.Add(world, new GVec3(0f, 0f, 6f), new GVec3(0f, 0f, 1f));
            var s = new FighterMotionState { Stance = Stance.Stand, Alive = true };
            var from = new GVec3(0.4f, 0f, 6f);
            Assert.That(InTheMap(world, s, from), Is.GreaterThan(0.2));
            foreach (var way in new[] { new GVec3(0.7f, 0f, 0f), new GVec3(-0.7f, 0f, 0.1f), new GVec3(0f, 0f, 0.9f) })
                Assert.That(NetPuppet.StopAtWalls(s, from, from + way, world), Is.EqualTo(from + way));
        }

        /// <summary>
        /// A player anywhere on the real map (ramps, crates, containers, corners; running, jumping, crouching, lying): its
        /// late states' places are never much farther from where it really was than the Godot game's, never deeper in the map
        /// than its own state had it, and nearer the truth all in all.
        /// </summary>
        [Test]
        public void AnywhereOnTheMapItIsNearerWhereItsPlayerIs()
        {
            MotionWorld world = MapWorld.Build();
            double godots = 0.0, ours = 0.0, worse = 0.0, deepest = 0.0;
            string worst = "", deep = "";
            int n = 0, turned = 0;
            for (int seed = 1; seed <= 12; seed++)
            {
                var r = new Random(seed);
                FighterMotionState s = FighterMotion.Spawn(new GVec3((float)(r.NextDouble() * 40.0 - 20.0), 4.2f, (float)(r.NextDouble() * 28.0 - 14.0)), r.NextDouble() * 6.28, world);
                double turn = 0.0;
                Play(world, s, 600, (t, f) =>
                {
                    ref FighterMotionState p = ref f[0];
                    if (r.Next(25) == 0)
                        turn = (r.NextDouble() - 0.5) * 6.0;
                    if (r.Next(12) == 0)
                        turn = 0.0;
                    p.AimYaw += turn / 60.0;
                    if (t == 60 || r.Next(40) == 0)
                        p.MoveDir = r.Next(3) == 0 ? new GVec2((float)(r.NextDouble() * 2.0 - 1.0), (float)(r.NextDouble() * 2.0 - 1.0)) : new GVec2(0f, 1f);
                    p.Sprinting |= r.Next(60) == 0;
                    p.WantJump |= r.Next(50) == 0;
                    if (r.Next(150) == 0)
                        FighterMotion.SetStance(ref p, (Stance)r.Next(3), world);
                }, (in FighterMotionState sent, int late, NetPose pose, GVec3 here, GVec3 truth) =>
                {
                    n++;
                    double g = pose.Pos.DistanceTo(truth), o = here.DistanceTo(truth), had = InTheMap(world, sent, pose.From);
                    godots += g;
                    ours += o;
                    if (!here.Equals(pose.Pos))
                        turned++;
                    if (o - g > worse)
                    {
                        worse = o - g;
                        worst = "seed " + GStr.Num(seed) + ", " + sent.Stance + ": " + At(pose.From) + " to " + At(pose.Pos) + ": " + At(here) + ", truly " + At(truth);
                    }
                    double into = had > 0.02 ? 0.0 : InTheMap(world, sent, here) - had;
                    if (into > deepest)
                    {
                        deepest = into;
                        deep = "seed " + GStr.Num(seed) + ", " + sent.Stance + ": " + At(pose.From) + " to " + At(pose.Pos) + ": " + At(here);
                    }
                });
            }
            TestContext.WriteLine(GStr.Num(n) + " places, " + GStr.Num(turned) + " turned aside; off the truth by " + GStr.Num(ours / n * 1000.0, 1) + " mm (the Godot game's " + GStr.Num(godots / n * 1000.0, 1)
                + "); at most " + GStr.Num(worse * 1000.0, 1) + " mm farther: " + worst + "; at most " + GStr.Num(deepest * 1000.0, 1) + " mm deeper in the map: " + deep);
            Assert.That(turned, Is.GreaterThan(200));
            Assert.That(worse, Is.LessThan(0.15), worst);
            Assert.That(deepest, Is.LessThan(0.021), deep);     // (a wedge's: what a state's own centimetre may be in it)
            Assert.That(ours, Is.LessThan(godots));
        }

        [Test, Category("NotOnThePhone")]   // (IL2CPP counts no thread's allocations)
        public void ItAllocatesNothing()
        {
            MotionWorld world = WithAWall(0.3f, out GVec3 free, out GVec3 along);
            var s = new FighterMotionState { Stance = Stance.Prone, Alive = true, ProneYaw = 0.4 };
            Allocations.AssertNone("NetPuppet.StopAtWalls", () =>
            {
                for (int i = 0; i < 20; i++)
                    NetPuppet.StopAtWalls(s, free * 0.4f, free * (0.4f - 0.03f * i) + along * 0.9f, world);
            });
        }
    }
}
