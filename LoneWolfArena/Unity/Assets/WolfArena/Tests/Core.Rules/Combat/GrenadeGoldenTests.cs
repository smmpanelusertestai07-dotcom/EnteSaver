// Combat lane STEP 2: WolfArena.Core.Rules.Combat.GrenadeRules against Goldens/Combat/grenade.json, which
// Goldens/Combat/make_grenade.gd wrote with the Godot game's own grenade.gd, fighter.gd and player.gd on main (041233d,
// Godot 4.7.2): the constants, blast_at and what it takes through the vest, grenade_launch over stances, aims and
// velocities, the bots' aimed throw, grenade_arc's free flight and a real grenade's flight tick by tick (Godot's
// damping, then the gravity: GrenadeRules.DampFactor; its continuous collision detection at the floor:
// GrenadeRules.CcdVelocity) up to its first bounce, and the fuse's 181 ticks. The flight through Unity's physics
// (PhysX, the bounces) is the Game tests' (GrenadeTests).
using System;
using System.Collections.Generic;
using NUnit.Framework;
using NUnit.Framework.Constraints;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using static WolfArena.Core.Rules.Tests.CombatGolden;

namespace WolfArena.Core.Rules.Tests
{
    [TestFixture]
    [Category("Golden")]
    public sealed class GrenadeGoldenTests
    {
        const int GOLDEN_ULPS = 2;
        /// float32 sums of a few products (the launch): an ulp or two of a few metres.
        const double F32 = 2e-6;
        /// A float32 direction from sin and cos (aim_forward: Godot's float sinf, cosf and Basis products).
        const double DIR = 2e-6;
        /// A flight replayed in float32 from slightly different first steps (the arc, the free flight).
        const double FLIGHT = 1e-4;

        static GDict Golden => Load(GrenadeFile);

        static EqualConstraint Gd(object golden) => Is.EqualTo(D(golden)).Within(GOLDEN_ULPS).Ulps;

        static void Near(GVec3 got, GVec3 want, double tol, string what)
        {
            Assert.That(got.x, Is.EqualTo(want.x).Within(tol), what + " x");
            Assert.That(got.y, Is.EqualTo(want.y).Within(tol), what + " y");
            Assert.That(got.z, Is.EqualTo(want.z).Within(tol), what + " z");
        }

        // fighter.gd aim_forward() in Godot space: Basis(UP, yaw) x Basis(RIGHT, pitch), its -Z (FighterBase's formula).
        static GVec3 AimForward(double yaw, double pitch)
        {
            double cp = Math.Cos(pitch);
            return new GVec3((float)(-Math.Sin(yaw) * cp), (float)Math.Sin(pitch), (float)(-Math.Cos(yaw) * cp));
        }

        static GVec3 Right(double yaw) => new GVec3((float)Math.Cos(yaw), 0f, (float)-Math.Sin(yaw));

        [Test]
        public void TheGoldenWasMadeOnMainWithTheGrenadesSources()
        {
            Assert.That(S(Golden["main"]), Is.EqualTo(Main));
            Assert.That(S(Golden["space"]), Does.StartWith("godot"));
            Assert.That(Strings(Golden["sources"]), Does.Contain("scripts/grenade.gd"));
        }

        [Test]
        public void TheConstantsAreGodots()
        {
            GDict c = Obj(Golden["constants"]);
            Assert.That(GrenadeRules.FUSE, Gd(c["FUSE"]));
            Assert.That(GrenadeRules.RADIUS, Gd(c["RADIUS"]));
            Assert.That(GrenadeRules.MAX_DAMAGE, Gd(c["MAX_DAMAGE"]));
            Assert.That(GrenadeRules.MIN_DAMAGE, Gd(c["MIN_DAMAGE"]));
            Assert.That(FighterRules.THROW_RELEASE, Gd(c["THROW_RELEASE"]));
            Assert.That(Weapons.BlastMult(), Gd(c["blast_mult"]));
            Assert.That(GrenadeRules.GRAVITY, Gd(c["gravity"]));
            Assert.That(GrenadeRules.LINEAR_DAMP, Gd(c["linear_damp"]));
            Assert.That(GrenadeRules.ANGULAR_DAMP, Gd(c["angular_damp"]));
            Assert.That(1.0 / FighterMotion.Dt, Is.EqualTo(D(c["physics_ticks"])).Within(1e-9));
        }

        [Test]
        public void TheBlastFallsFromTheCentreToItsEdgeAndTheVestTakesItsShare()
        {
            List<object> rows = List(Obj(Golden["blast"])["rows"]);
            Assert.That(rows.Count, Is.EqualTo(36));
            foreach (object o in rows)
            {
                List<object> r = List(o);
                double d = D(r[0]);
                string at = "d " + GStr.Num(d);
                double blast = GrenadeRules.BlastAt(d);
                Assert.That(blast, Gd(r[1]), at + ": blast_at");
                double points = FighterRules.HitPoints(blast, "body", FighterRules.ArmorMult("body"));
                Assert.That(points, Gd(r[2]), at + ": hit_points through the vest");
                Assert.That(Math.Min(points, FighterRules.MAX_HP), Gd(r[3]), at + ": take_damage at full HP");
                Assert.That(FighterRules.MAX_HP - Math.Min(points, FighterRules.MAX_HP), Gd(r[4]), at + ": the HP after");
                Assert.That(S(r[5]), Is.EqualTo("frag"));
            }
            Assert.That(GrenadeRules.BlastAt(0.0), Is.EqualTo(150.0).Within(1e-9), "130 x 0.75 / 0.65 at the centre: 98 through the vest");
            Assert.That(GrenadeRules.BlastAt(6.0), Is.EqualTo(60.0 * 0.75 / 0.65).Within(1e-9), "60 x 0.75 / 0.65 up to the edge");
            Assert.That(GrenadeRules.BlastAt(6.001), Is.Zero, "past RADIUS");
        }

        [Test]
        public void TheLaunchLeavesFromBesideTheEyesAlongTheAim()
        {
            List<object> rows = List(Golden["launch"]);
            Assert.That(rows.Count, Is.EqualTo(30), "3 stances x 5 aims x 2 velocities");
            foreach (object o in rows)
            {
                GDict r = Obj(o);
                double yaw = D(r["aim_yaw"]), pitch = D(r["aim_pitch"]);
                var stance = (Stance)I(r["stance"]);
                string at = "stance " + GStr.Num((int)stance) + ", aim " + GStr.Num(yaw) + " / " + GStr.Num(pitch);
                GVec3 position = V3(r["position"]);
                GVec3 eye = V3(r["eye"]);
                Assert.That(eye.y - position.y, Is.EqualTo((float)FighterMotion.EyeHeight(stance)).Within(1e-6), at + ": eye_height");
                Near(Right(yaw), V3(r["right"]), DIR, at + ": global_basis.x");
                Near(AimForward(yaw, pitch), V3(r["forward"]), DIR, at + ": aim_forward()");
                // from Godot's own eye, right and forward: the launch to the float32
                GrenadeRules.Launch(eye, V3(r["forward"]), V3(r["right"]), V3(r["velocity"]), out GVec3 pos, out GVec3 vel);
                Near(pos, V3(r["pos"]), F32, at + ": the launch's place");
                Near(vel, V3(r["vel"]), F32, at + ": the launch's velocity");
            }
        }

        [Test]
        public void TheBotsThrowLandsAtItsTarget()
        {
            List<object> rows = List(Golden["aimed"]);
            Assert.That(rows.Count, Is.EqualTo(5));
            foreach (object o in rows)
            {
                GDict r = Obj(o);
                GVec3 v = GrenadeRules.AimedVelocity(V3(r["launch_pos"]), V3(r["target"]), GrenadeRules.GRAVITY, D(r["gravity_scale"]));
                Near(v, V3(r["vel"]), F32 * 10.0, "the throw at " + V3(r["target"]).ToString());
                Assert.That(v.Length(), Is.LessThanOrEqualTo(GrenadeRules.AIM_MAX_SPEED + 1e-4f));
            }
        }

        [Test]
        public void TheArcIsTheFreeFlightInStepsOfAThirtiethUntilTheFloor()
        {
            List<object> rows = List(Golden["arc"]);
            Assert.That(rows.Count, Is.EqualTo(5));
            var eye = new GVec3(0f, (float)FighterMotion.EyeHeight(Stance.Stand), 0f);
            foreach (object o in rows)
            {
                GDict r = Obj(o);
                double yaw = D(r["aim_yaw"]), pitch = D(r["aim_pitch"]);
                string at = "aim " + GStr.Num(yaw) + " / " + GStr.Num(pitch);
                List<object> points = List(r["points"]);
                GrenadeRules.Launch(eye, AimForward(yaw, pitch), Right(yaw), GVec3.ZERO, out GVec3 p, out GVec3 v);
                Near(p, V3(points[0]), FLIGHT, at + ": the arc starts at the launch");
                int last = points.Count - 1;
                Assert.That(last, Is.LessThanOrEqualTo(GrenadeRules.ARC_STEPS + 1));
                for (int k = 1; k <= last; k++)
                {
                    v = GrenadeRules.ArcStep(v, GrenadeRules.ARC_DT);
                    GVec3 step = v * (float)GrenadeRules.ARC_DT;
                    GVec3 q = p + step;
                    if (k == last && V3(points[k]).y == 0f)
                    {
                        // where that step's line meets the floor's top (y 0)
                        Assert.That(q.y, Is.LessThanOrEqualTo(0f), at + ": the last step reaches the floor");
                        double t = p.y / (double)(p.y - q.y);
                        var hit = new GVec3((float)(p.x + (q.x - p.x) * t), 0f, (float)(p.z + (q.z - p.z) * t));
                        Near(hit, V3(points[k]), FLIGHT, at + ": where it lands");
                        break;
                    }
                    Assert.That(q.y, Is.GreaterThan(0f), at + ": still over the floor at step " + GStr.Num(k));
                    p = q;
                    Near(p, V3(points[k]), FLIGHT, at + ": step " + GStr.Num(k));
                }
                Near(V3(r["normal"]), GVec3.UP, 0.0, at + ": the floor's normal");
            }
        }

        [Test]
        public void AGrenadesFreeFlightIsGodotsDampingThenGravityEachTickAndItsCcdAtTheFloor()
        {
            GDict flight = Obj(Golden["flight"]);
            GDict start = Obj(flight["start"]);
            Assert.That(D(start["linear_damp"]), Is.Zero, "the body's own: the world's default (0.1) applies");
            Assert.That(D(start["mass"]), Is.EqualTo(GrenadeRules.MASS).Within(1e-7));
            Assert.That(D(start["fuse"]), Is.EqualTo(GrenadeRules.FUSE));
            GVec3 p = V3(start["position"]);
            GVec3 v = V3(start["linear_velocity"]);
            float damp = (float)GrenadeRules.DampFactor(FighterMotion.Dt, GrenadeRules.LINEAR_DAMP);
            var g = new GVec3(0f, (float)-GrenadeRules.GRAVITY, 0f);
            float dt = (float)FighterMotion.Dt;
            List<object> rows = List(flight["rows"]);
            int checkedRows = 0;
            var ccdTicks = new List<int>();
            foreach (object o in rows)
            {
                List<object> r = List(o);
                if (B(r[7]))
                    break;                              // (the first bounce: PhysX's contact, the Game tests')
                int tick = I(r[0]);
                v = v * damp + g * dt;
                // the CCD against the floor (the golden's: its top at y 0, the ball not on it yet)
                GVec3 motion = v * dt;
                double length = motion.Length();
                if (GrenadeRules.CcdFast(length) && p.y > GrenadeRules.BALL_RADIUS)
                {
                    GVec3 dir = motion / (float)length;
                    GVec3 lead = p + dir * GrenadeRules.BALL_RADIUS;
                    GVec3 from = lead - motion * (float)GrenadeRules.CCD_BACK;
                    GVec3 to = lead + motion;
                    if (from.y > 0f && to.y <= 0f)
                    {
                        double t = from.y / (double)(from.y - to.y);
                        var hit = new GVec3((float)(from.x + (to.x - from.x) * t), 0f, (float)(from.z + (to.z - from.z) * t));
                        v = GrenadeRules.CcdVelocity(dir, (hit - lead).Length(), FighterMotion.Dt);
                        ccdTicks.Add(tick);
                    }
                }
                p = p + v * dt;
                string at = "tick " + GStr.Num(tick);
                Near(p, new GVec3(F(r[1]), F(r[2]), F(r[3])), FLIGHT, at + ": place");
                Near(v, new GVec3(F(r[4]), F(r[5]), F(r[6])), FLIGHT, at + ": velocity");
                checkedRows++;
            }
            Assert.That(checkedRows, Is.EqualTo(109), "the flight up to the tick before the first bounce (tick 110)");
            Assert.That(ccdTicks, Is.EqualTo(new[] { 109 }), "the CCD stops it at the floor on the tick before the bounce");
            Assert.That(GrenadeRules.CcdFast(0.042), Is.False, "0.3 of the ball's 0.14 m");
            Assert.That(GrenadeRules.CcdFast(0.0421), Is.True);
        }

        [Test]
        public void TheFuseRunsOutOnTheTick181()
        {
            GDict flight = Obj(Golden["flight"]);
            List<object> rows = List(flight["rows"]);
            double fuse = GrenadeRules.FUSE;
            int tick = 0;
            while (true)
            {
                fuse -= FighterMotion.Dt;
                tick++;
                if (fuse <= 0.0)
                    break;
                Assert.That(fuse, Is.EqualTo(D(List(rows[tick - 1])[8])).Within(1e-12), "the fuse after tick " + GStr.Num(tick));
            }
            Assert.That(tick, Is.EqualTo(I(flight["gone_at_tick"])), "_explode on the tick the fuse reaches 0");
            Assert.That(rows.Count, Is.EqualTo(tick - 1));
        }
    }
}
