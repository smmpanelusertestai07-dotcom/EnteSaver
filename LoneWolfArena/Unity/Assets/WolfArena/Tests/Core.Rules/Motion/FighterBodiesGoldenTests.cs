using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules.Map;
using WolfArena.Core.Rules.Motion;
using static WolfArena.Core.Rules.Tests.MotionGolden;

namespace WolfArena.Core.Rules.Tests
{
    /// <summary>
    /// fighter.gd's body rules (FighterBodies, FighterMotion with BodiesOn) against Godot's own runs: Goldens/Body,
    /// made by Goldens/Body/make_body.gd with the real fighter.gd of integ/fix-godot at 09a2671 (Godot 4.7.2, GodotPhysics3D).
    /// body_plans.json: stance_plan() and set_stance() asked once with the bodies still (lying beside a wall, a crate and
    /// other fighters, in a corner, a dead end and a crowd, under low roofs, on a slope, a knock): the same answer, the
    /// same feet (to 0.1 mm), the same way it lies and the same lean. body_runs.json: 2 to 4 fighters moving at once
    /// (walking into a standing body, head on, pile-ups of 3 and 4, team mates, a frozen dummy, lying down beside a wall
    /// or a fighter, walking into a lying body, a corner, a jump under a low roof; a fighter that dies, walked over standing
    /// and lying, in a pile-up, and a shield wall put down over a body as it dies and after): the same stance answers,
    /// refusals and stances every tick, and the bodies near Godot's (each run's Parted: the engine's step sweeps a lying
    /// body's pads with its capsule and meets the other fighters' capsules and pads as Godot's move_and_slide does, then
    /// fighter.gd's _keep_apart; a body that died meets the map alone from the end of the tick it died in).
    /// body_corner.json (Goldens/Body/make_corner.gd: the real CARGO CAGE, its barriers up, and one fighter): a crouched
    /// fighter pressed into the corner of spawn A's alcove stands up and jumps, and Godot's move_and_slide holds it in the
    /// air on the walls for 81 ticks: to the bit on Godot's own boxes of the map, near it on MapWorld's (rounded) table.
    /// </summary>
    [Category("Golden")]
    public sealed class FighterBodiesGoldenTests
    {
        const string Pin = "09a2671";
        const double PlanWithin = 0.0001;   // m, rad: a plan's feet, yaw and lean
        const int Settle = 11;              // make_body.gd: SETTLE idle ticks and the one before its "first" row

        static readonly string[] PlanNames =
        {
            "prone_open", "prone_wall_right", "prone_wall_ahead", "prone_crate_behind", "prone_crate_turned",
            "prone_beside_standing", "prone_beside_prone", "prone_across_lying", "prone_corner", "prone_corridor_across",
            "prone_crate_and_fighter", "prone_dead_end", "knock_dead_end", "knock_boxed_in", "prone_boxed_in",
            "stand_under_roof", "stand_plan_under_roof", "crouch_under_low_roof", "stand_beside_fighter",
            "stand_from_prone_by_wall", "prone_body_turned", "prone_slope", "prone_slope_wall", "prone_set_wall_right",
            "prone_in_a_crowd",
        };

        static readonly string[] RunNames =
        {
            "walk_into_standing", "walk_past_standing", "head_on", "pileup_3", "pileup_4", "team_mates_cross",
            "sprint_into_dummy", "prone_crawl_by_wall", "prone_beside_fighter", "walk_into_lying", "corner_push",
            "jump_under_roof", "prone_in_corner", "die_walked_over", "die_lying_walked_over", "die_in_pileup",
            "die_under_wall",
        };

        static GDict plans, runs;
        static GDict Plans => plans ??= LoadBody("body_plans.json");
        static GDict Runs => runs ??= LoadBody("body_runs.json");

        [Test]
        public void TheGoldensComeFromTheGodotBranchWithFightergdsConstants()
        {
            foreach (GDict g in new[] { Plans, Runs })
            {
                Assert.That(S(g["branch"]), Is.EqualTo("integ/fix-godot"));
                Assert.That(S(g["physics_engine"]), Does.EndWith("GodotPhysics3D"));
                var c = Obj(g["constants"]);
                Assert.That(D(c["BODY_RADIUS"]), Is.EqualTo(FighterMotion.StanceRadius(Stance.Stand)));
                Assert.That(D(c["PRONE_RADIUS"]), Is.EqualTo(FighterMotion.PRONE_RADIUS));
                Assert.That(D(c["PRONE_PAD_R"]), Is.EqualTo(FighterBodies.PRONE_PAD_R));
                Assert.That(D(c["PRONE_TURN_RATE"]), Is.EqualTo(FighterBodies.PRONE_TURN_RATE));
                Assert.That(D(c["FIT_SLOP"]), Is.EqualTo(FighterBodies.FIT_SLOP));
                Assert.That(D(c["NUDGE_MAX"]), Is.EqualTo(FighterBodies.NUDGE_MAX));
                Assert.That(D(c["SOFT_PUSH"]), Is.EqualTo(FighterBodies.SOFT_PUSH));
                Assert.That(D(c["NEAR"]), Is.EqualTo(FighterBodies.NEAR));
                Assert.That(D(c["EASE_S"]), Is.EqualTo(FighterBodies.EASE_S));
                Assert.That(D(c["TILT_MIN"]), Is.EqualTo(FighterBodies.TILT_MIN));
                Assert.That(D(c["STAND_HEIGHT"]), Is.EqualTo(FighterMotion.StanceHeight(Stance.Stand)));
                Assert.That(D(c["CROUCH_HEIGHT"]), Is.EqualTo(FighterMotion.StanceHeight(Stance.Crouch)));
                Assert.That(D(c["PRONE_HEIGHT"]), Is.EqualTo(FighterMotion.StanceHeight(Stance.Prone)));
                Assert.That((int)D(c["MASK_ROOM"]), Is.EqualTo(MotionWorld.RoomMask));
                var pads = List(c["PRONE_PADS"]);
                Assert.That(pads.Count, Is.EqualTo(FighterBodies.PronePads.Length));
                for (int i = 0; i < pads.Count; i++)
                    Assert.That(V3.From(Vec(pads[i])).Same(FighterBodies.PronePads[i]), Is.True, "pad " + GStr.Num(i));
                var turns = List(c["PRONE_TURNS"]);
                Assert.That(turns.Count, Is.EqualTo(FighterBodies.ProneTurns.Length));
                for (int i = 0; i < turns.Count; i++)
                    Assert.That(D(turns[i]), Is.EqualTo(FighterBodies.ProneTurns[i]).Within(1e-12));
                var reach = List(c["FORCE_REACH"]);
                Assert.That(reach.Count, Is.EqualTo(FighterBodies.ForceReach.Length));
                for (int i = 0; i < reach.Count; i++)
                    Assert.That(D(reach[i]), Is.EqualTo(FighterBodies.ForceReach[i]));
            }
            Assert.That(Names(Plans["cases"]), Is.EqualTo(PlanNames), "every plan case has its test");
            Assert.That(Names(Runs["runs"]), Is.EqualTo(RunNames), "every run has its test");
        }

        /// <summary>
        /// One plan case: the bodies placed as Godot had them (the asking fighter's state, the others in the roster in
        /// the tree's order), the map's boxes, then FighterBodies.StancePlan or FighterMotion.SetStance: the same answer.
        /// </summary>
        [TestCaseSource(nameof(PlanNames))]
        public void AStancePlanIsFightergds(string name)
        {
            GDict c = Named(Plans["cases"], name);
            MotionWorld world = World(Plans, c);
            var me = Obj(c["me"]);
            FighterMotionState s = FighterMotion.Spawn(Vec(me["feet"]), D(me["aim_yaw"]), world);
            s.BodyId = world.Bodies.Add();
            s.BodiesOn = true;
            foreach (object o in List(c["others"]))
            {
                var other = Obj(o);
                var them = new FighterMotionState
                {
                    Alive = true,
                    BodyId = world.Bodies.Add(),
                    Position = Vec(other["feet"]),
                    Stance = (Stance)(int)D(other["stance"]),
                    ProneYaw = D(other["prone_yaw"]),
                };
                world.Bodies.Publish(them);
            }
            s.Stance = (Stance)(int)D(me["stance"]);
            s.BodyTurn = D(me["body_turn"]);
            s.ProneYaw = D(me["prone_yaw"]);
            s.ProneTilt = Vec(me["tilt"]);
            s.FloorN = Vec(me["floor_n"]);
            world.Bodies.Publish(s);
            var ask = List(c["ask"]);
            var stance = (Stance)(int)D(ask[1]);
            if (S(ask[0]) == "plan")
            {
                var plan = Obj(c["plan"]);
                bool found = FighterBodies.StancePlan(world, s, stance, out GVec3 at, out double yaw, out GVec3 tilt, D(ask[2]));
                Assert.That(found, Is.EqualTo(plan.Has("pos")), name + ": room found");
                if (!found)
                    return;
                AssertNear(at, Vec(plan["pos"]), name + ": the feet");
                Assert.That(GMath.Wrapf(yaw - D(plan["yaw"]), -Math.PI, Math.PI), Is.EqualTo(0.0).Within(PlanWithin), name + ": the way it lies");
                AssertNear(tilt, Vec(plan["tilt"]), name + ": the lean");
            }
            else
            {
                var set = Obj(c["set"]);
                bool ok = FighterMotion.SetStance(ref s, stance, world, (bool)ask[2], (bool)ask[3]);
                Assert.That(ok, Is.EqualTo((bool)set["ok"]), name + ": the answer");
                Assert.That((int)s.Stance, Is.EqualTo((int)D(set["stance"])), name + ": the stance");
                AssertNear(s.Position, Vec(set["feet"]), name + ": the feet");
                Assert.That(GMath.Wrapf(s.ProneYaw - D(set["prone_yaw"]), -Math.PI, Math.PI), Is.EqualTo(0.0).Within(PlanWithin), name + ": the way it lies");
                AssertNear(s.ProneTilt, Vec(set["tilt"]), name + ": the lean");
                AssertNear(s.EaseOff, Vec(set["ease_off"]), name + ": the drawn body's ease");
            }
        }

        /// <summary>
        /// One run: the fighters spawned in the tree's order (the order fighter.gd's _physics_process runs them), settled,
        /// then each tick its inputs and every fighter's FighterMotion.Step: every stance change answered as Godot's, the
        /// same refusals (stance_refused) and stances every tick; the bodies within the run's Parted of Godot's, and never
        /// deeper into each other than Godot's deepest plus OverlapWithin.
        /// </summary>
        [TestCaseSource(nameof(RunNames))]
        public void ARunOfBodiesKeepsFightergdsStancesAndStaysNearItsBodies(string name)
        {
            GDict run = Named(Runs["runs"], name);
            var report = new StringBuilder(Replay(run, out double worst, out double deepest, out double godotDeepest));
            TestContext.WriteLine(name + ": parted " + Mm(worst) + ", deepest overlap " + Mm(deepest) + " (Godot " + Mm(godotDeepest) + ")");
            if (worst > Parted(name))
                report.Append("the bodies parted from Godot's by " + Mm(worst) + ", more than " + Mm(Parted(name)) + "\n");
            if (deepest > godotDeepest + OverlapWithin)
                report.Append("two bodies went " + Mm(deepest) + " into each other, Godot's " + Mm(godotDeepest) + "\n");
            Assert.That(report.ToString(), Is.Empty, name);
        }

        const double OverlapWithin = 0.001;    // m: how much deeper two bodies may go into each other than Godot's ever did

        // How far (m) this port's bodies part from Godot's in each run, as measured under .NET and in the Unity Editor and
        // rounded up: the motion goldens' 1 mm where the engine's step is Godot's (walking into and past a standing body,
        // head on, a sprint into a dummy, a jump under a roof, lying down in a corner, crawling by a wall, lying down
        // beside a fighter, walking into a lying one: under .NET to the bit; the Editor's Mono rounds some float steps
        // otherwise, and a long touch grows that to a millimetre: team_mates_cross 0.94 mm, so 2). The known parts:
        // - pileup_3, pileup_4: the order the engine meets the other bodies in. Godot's broadphase (a BVH of up to 128
        //   items a leaf) hands them to test_body_motion in its leaf's order, which its incremental optimize shuffles a
        //   step at a time (each physics step one item is taken out, the leaf's last fills its slot, and it goes back
        //   in last); this step meets them in the roster's order. With three or more bodies touching, the recovery's
        //   sum and the sweep's carried fraction differ in the last bits and grow to 2 mm (pileup_3's tick 36 is
        //   Godot's to the bit with the others in the other order).
        // - corner_push: Godot's to the bit through tick 23 (the Editor parts a tick sooner). In tick 24 the body pushed
        //   into the corner rests on the floor and against the wall: Godot's broadphase hands the wall's box to the
        //   rest phase before the floor's (its leaf's order, as above), so the floor's shallow rest contact is kept and
        //   the step does not snap; this world culls the floor first, the wall's second contact takes the floor's
        //   place (_rest_cbk_result), and the snap moves the body. The push carries that to 16 mm (22 mm in the Editor).
        // - die_in_pileup: pileup_3's three bodies elsewhere on the floor, the same order (0.831 mm), then one dies and
        //   the other two walk on over it.
        static double Parted(string run)
        {
            switch (run)
            {
                case "team_mates_cross": return 0.002;
                case "pileup_3": return 0.0025;
                case "pileup_4": return 0.0025;
                case "die_in_pileup": return 0.0025;
                case "corner_push": return 0.022;
                default: return 0.001;
            }
        }

        // ------------------------------------------------------------------ the replay

        static string Replay(GDict run, out double worst, out double deepest, out double godotDeepest)
        {
            MotionWorld world = World(Runs, run);
            var fighters = List(run["fighters"]);
            int n = fighters.Count;
            var s = new FighterMotionState[n];
            for (int i = 0; i < n; i++)
            {
                var f = Obj(fighters[i]);
                s[i] = FighterMotion.Spawn(Vec(f["start"]), D(f["yaw"]), world);
                // make_body.gd's fighters are a pool used run after run, and reset_for_round keeps a body's floor
                // contact: each run starts on the floor the run before ended on (every run ends on it), so the first
                // idle tick does not fall
                s[i].OnFloor = true;
                s[i].FloorNormal = new GVec3(0f, 1f, 0f);
                s[i].BodyId = world.Bodies.Add();
                s[i].BodiesOn = true;
                s[i].Frozen = (bool)f["frozen"];
                world.Bodies.Publish(s[i]);
            }
            int frame = 0;
            for (int k = 0; k < Settle; k++)
                Tick(s, world, ref frame);
            var report = new StringBuilder();
            worst = 0.0;
            deepest = 0.0;
            godotDeepest = 0.0;
            var first = List(run["first"]);
            for (int i = 0; i < n; i++)
                worst = Math.Max(worst, Check(s[i], List(first[i]), "first", i, report));
            var inputs = List(run["inputs"]);
            var rows = List(run["rows"]);
            var answers = List(run["answers"]);
            var refused = List(run["refused"]);
            int answered = 0;
            var down = new bool[n];         // (put down by a "die" input: its body no solid, in Godot's rows too)
            for (int t = 0; t < rows.Count; t++)
            {
                // (the tick begins before its inputs: make_body.gd applies them at the physics frame's start, so a death
                // there is that tick's: BodyRoster.PhysicsFrame)
                world.Bodies.PhysicsFrame(frame);
                foreach (object o in inputs)
                {
                    var e = List(o);
                    if ((int)D(e[0]) != t)
                        continue;
                    int who = (int)D(e[1]);
                    switch (S(e[2]))
                    {
                        case "move": s[who].MoveDir = new GVec2(F(e[3]), F(e[4])); break;
                        case "yaw": s[who].AimYaw = D(e[3]); break;
                        case "jump": s[who].WantJump = true; break;
                        case "sprint": s[who].Sprinting = true; break;
                        case "die":
                            Die(ref s[who], world);
                            down[who] = true;
                            break;
                        case "wall":
                            // a box on LAYER_SHIELD put down there (world coordinates, its size), as a shield wall's
                            world.AddBox(new GVec3(F(e[3]), F(e[4]), F(e[5])), new GVec3(F(e[6]) * 0.5f, F(e[7]) * 0.5f, F(e[8]) * 0.5f),
                                F(e[9]), MotionWorld.LayerShield);
                            break;
                        case "stance":
                            bool ok = FighterMotion.SetStance(ref s[who], StanceNamed(S(e[3])), world);
                            var a = List(answers[answered++]);
                            if ((int)D(a[0]) != t || (int)D(a[1]) != who || (bool)a[2] != ok)
                                report.Append("tick " + GStr.Num(t) + ": fighter " + GStr.Num(who) + " answered " + ok + ", Godot " + (bool)a[2] + "\n");
                            break;
                        default: throw new InvalidOperationException("unknown input " + S(e[2]));
                    }
                }
                var refusedNow = new bool[n];
                for (int i = 0; i < n; i++)
                {
                    s[i] = FighterMotion.Step(s[i], world);
                    refusedNow[i] = s[i].StanceRefused;
                }
                frame++;
                foreach (object o in refused)
                {
                    var r = List(o);
                    if ((int)D(r[0]) == t)
                    {
                        int who = (int)D(r[1]);
                        if (!refusedNow[who])
                            report.Append("tick " + GStr.Num(t) + ": fighter " + GStr.Num(who) + " was not refused, Godot's was\n");
                        refusedNow[who] = false;
                    }
                }
                for (int i = 0; i < n; i++)
                {
                    if (refusedNow[i])
                        report.Append("tick " + GStr.Num(t) + ": fighter " + GStr.Num(i) + " was refused, Godot's was not\n");
                }
                var row = List(rows[t]);
                double was = worst;
                for (int i = 0; i < n; i++)
                    worst = Math.Max(worst, Check(s[i], List(row[i]), "tick " + GStr.Num(t), i, report));
                if (was <= 0.001 && worst > 0.001)
                {
                    for (int i = 0; i < n; i++)
                    {
                        var g = List(row[i]);
                        TestContext.WriteLine("  parts at tick " + GStr.Num(t) + ": fighter " + GStr.Num(i) + " at (" + GStr.Num(s[i].Position.x, 4) + ", "
                            + GStr.Num(s[i].Position.z, 4) + ") v (" + GStr.Num(s[i].Velocity.x, 3) + ", " + GStr.Num(s[i].Velocity.z, 3) + "), Godot's ("
                            + GStr.Num(D(g[0]), 4) + ", " + GStr.Num(D(g[2]), 4) + ") v (" + GStr.Num(D(g[3]), 3) + ", " + GStr.Num(D(g[5]), 3) + ")");
                    }
                }
                deepest = Math.Max(deepest, Overlap(s, n, down));
                godotDeepest = Math.Max(godotDeepest, GodotOverlap(row, n, down));
            }
            if (answered != answers.Count)
                report.Append("answered " + GStr.Num(answered) + " stance changes, Godot " + GStr.Num(answers.Count) + "\n");
            var last = List(rows[rows.Count - 1]);
            for (int i = 0; i < n; i++)
            {
                var g = List(last[i]);
                TestContext.WriteLine("  fighter " + GStr.Num(i) + " ends at (" + GStr.Num(s[i].Position.x, 3) + ", " + GStr.Num(s[i].Position.z, 3)
                    + ") moving (" + GStr.Num(s[i].Velocity.x, 2) + ", " + GStr.Num(s[i].Velocity.z, 2) + "), Godot's at (" + GStr.Num(D(g[0]), 3) + ", "
                    + GStr.Num(D(g[2]), 3) + ") moving (" + GStr.Num(D(g[3]), 2) + ", " + GStr.Num(D(g[5]), 2) + ")");
            }
            return report.ToString();
        }

        static void Tick(FighterMotionState[] s, MotionWorld world, ref int frame)
        {
            world.Bodies.PhysicsFrame(frame);
            for (int i = 0; i < s.Length; i++)
                s[i] = FighterMotion.Step(s[i], world);
            frame++;
        }

        // die(null) as FighterBase.Die puts a fighter down (its body part): alive false, no heal, no sight, no sprint, not
        // knocked, the fall's velocity only; published (off the fighters' layer at the end of this tick)
        static void Die(ref FighterMotionState s, MotionWorld world)
        {
            s.Alive = false;
            s.Healing = false;
            s.Ads = false;
            s.Sprinting = false;
            s.Velocity = new GVec3(0f, Math.Min(s.Velocity.y, 0f), 0f);
            s.Knocked = false;
            world.Bodies.Publish(s);
        }

        // the feet's flat distance from Godot's row (the stance and the floor contact must be the same)
        static double Check(in FighterMotionState s, List<object> row, string when, int who, StringBuilder report)
        {
            double dx = s.Position.x - D(row[0]), dy = s.Position.y - D(row[1]), dz = s.Position.z - D(row[2]);
            double off = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            if ((int)s.Stance != (int)D(row[7]))
                report.Append(when + ": fighter " + GStr.Num(who) + " stance " + GStr.Num((int)s.Stance) + ", Godot " + GStr.Num((int)D(row[7])) + "\n");
            return off;
        }

        // the deepest two standing/crouching/lying capsules (axes only, flat) are into each other
        // how deep two living bodies went into each other (the dead are no solids: walked over)
        static double Overlap(FighterMotionState[] s, int n, bool[] down)
        {
            double deepest = 0.0;
            for (int i = 0; i < n; i++)
            {
                for (int j = i + 1; j < n; j++)
                {
                    if (down[i] || down[j])
                        continue;
                    double dx = s[i].Position.x - s[j].Position.x, dz = s[i].Position.z - s[j].Position.z;
                    double reach = FighterMotion.StanceRadius(s[i].Stance) + FighterMotion.StanceRadius(s[j].Stance);
                    deepest = Math.Max(deepest, reach - Math.Sqrt(dx * dx + dz * dz));
                }
            }
            return deepest;
        }

        static double GodotOverlap(List<object> row, int n, bool[] down)
        {
            double deepest = 0.0;
            for (int i = 0; i < n; i++)
            {
                for (int j = i + 1; j < n; j++)
                {
                    if (down[i] || down[j])
                        continue;
                    var a = List(row[i]);
                    var b = List(row[j]);
                    double dx = D(a[0]) - D(b[0]), dz = D(a[2]) - D(b[2]);
                    double reach = FighterMotion.StanceRadius((Stance)(int)D(a[7])) + FighterMotion.StanceRadius((Stance)(int)D(b[7]));
                    deepest = Math.Max(deepest, reach - Math.Sqrt(dx * dx + dz * dz));
                }
            }
            return deepest;
        }

        // ------------------------------------------------------------------ the spawn room's corner (body_corner.json)

        static readonly string[] CornerRunNames = { "plain", "bodies" };
        const double CornerWithin = 0.000001;  // m: the map's table (MapColliders) against Godot's own boxes (rounded to 1e-6)
        const double CornerParted = 0.000001;  // m: the feet against Godot's, every tick of a corner run on Godot's boxes
        const double CornerRest = 0.005;       // m: under Mono, the feet at rest at a run's end against Godot's

        // The hang is a knife edge of single-precision float steps: Godot's engine (and this port under .NET) meets the
        // walls in the jump's tick where a step computed a hair otherwise does not (the match server's motion.js, in
        // double precision, jumps free). The Editor's Mono rounds some float steps otherwise (see Parted): there the
        // walk into the corner is Godot's to the bit, the jump slips (on Godot's boxes it then hangs 1.06 m up through the
        // same tick; on the table it jumps free, as motion.js), and the body comes to rest in the corner as Godot's does.
        // So under Mono a corner run is held to Godot's through the tick before the jump, and at its end.
        static readonly bool UnderMono = Type.GetType("Mono.Runtime") != null;

        static GDict corner;
        static GDict Corner => corner ??= LoadBody("body_corner.json");

        /// <summary>
        /// The map FighterMotion steps on (MapWorld: MapColliders, the world lane's table of Godot's own build of
        /// map_builder.gd, rounded to 1e-6) is CARGO CAGE as fighter.gd meets it in Godot at integ/fix-godot
        /// (Goldens/Body/make_corner.gd: every box collider on LAYER_WORLD as the physics server holds it): the same boxes
        /// in the same order, the barriers among them, each within a micrometre (a turned box's basis there carries
        /// cos(-PI/2) = -4.4e-8 where the table has 0).
        /// </summary>
        [Test]
        public void TheMapsBoxesAreTheOnesGodotsFightersMeet()
        {
            Assert.That(S(Corner["branch"]), Is.EqualTo("integ/fix-godot"));
            Assert.That(S(Corner["physics_engine"]), Does.EndWith("GodotPhysics3D"));
            var c = Obj(Corner["constants"]);
            Assert.That(D(c["BODY_RADIUS"]), Is.EqualTo(FighterMotion.StanceRadius(Stance.Stand)));
            Assert.That(D(c["STAND_HEIGHT"]), Is.EqualTo(FighterMotion.StanceHeight(Stance.Stand)));
            Assert.That(D(c["CROUCH_HEIGHT"]), Is.EqualTo(FighterMotion.StanceHeight(Stance.Crouch)));
            Assert.That(D(c["JUMP_V"]), Is.EqualTo(FighterMotion.JUMP_V));
            Assert.That(D(c["GRAVITY"]), Is.EqualTo(FighterMotion.GRAVITY));
            var map = Obj(Corner["map"]);
            Assert.That(S(map["name"]), Is.EqualTo(MapColliders.MAP_NAME));
            var boxes = List(map["boxes"]);
            ReadOnlySpan<MapBox> table = MapColliders.Boxes;
            Assert.That(table.Length, Is.EqualTo(boxes.Count), "the map's boxes on LAYER_WORLD");
            double worst = 0.0;
            int barriers = 0;
            for (int k = 0; k < boxes.Count; k++)
            {
                var b = List(boxes[k]);
                MapBox m = table[k];
                worst = Math.Max(worst, Off(b[0], m.Cx, m.Cy, m.Cz));
                worst = Math.Max(worst, Off(b[1], m.Hx, m.Hy, m.Hz));
                worst = Math.Max(worst, Off(b[2], m.Xx, m.Xy, m.Xz));
                worst = Math.Max(worst, Off(b[3], m.Yx, m.Yy, m.Yz));
                worst = Math.Max(worst, Off(b[4], m.Zx, m.Zy, m.Zz));
                Assert.That(m.Barrier, Is.EqualTo((bool)b[5]), "box " + GStr.Num(k) + " is a barrier in one and not the other");
                if (m.Barrier)
                    barriers++;
            }
            Assert.That(barriers, Is.EqualTo(MapColliders.BARRIER_COUNT));
            Assert.That(worst, Is.LessThanOrEqualTo(CornerWithin), "the table's boxes against Godot's");
            Assert.That(Names(Corner["runs"]), Is.EqualTo(CornerRunNames), "every corner run has its test");
        }

        /// <summary>
        /// Pressed into the corner of spawn A's alcove (its side wall and the pillar beside it, which stands out of the wall
        /// about as far as a body's radius), a crouched fighter stands up and jumps in one tick (the match's input asks for
        /// both: the stance STAND and JUMP). Godot's own move_and_slide lifts the body 72 mm and holds it there, in the air,
        /// for 81 ticks while its speed says it falls (each slide meets a wall's face inside the safe margin with no travel
        /// left), until its push into the corner has run out with the stick let go; then it drops. FighterMotion on
        /// Godot's own boxes of the map does the same to the bit: with the engine's capsule step alone ("plain",
        /// bodies_on false: the match server's step, which the phone predicts) and with fighter.gd's body rules after each
        /// move ("bodies"): the same stance answers, every tick the same floor and wall contact and stance, the same hang.
        /// Under Mono (the Editor), the walk into the corner and the rest at the end (see UnderMono).
        /// </summary>
        [TestCaseSource(nameof(CornerRunNames))]
        public void ACorneredFighterThatStandsAndJumpsHangsOnTheWallsAsGodotsDoes(string name)
        {
            GDict run = Named(Corner["runs"], name);
            var world = new MotionWorld();
            foreach (object o in List(Obj(Corner["map"])["boxes"]))
            {
                var b = List(o);
                world.AddBox(Vec(b[0]), Vec(b[1]), Vec(b[2]), Vec(b[3]), Vec(b[4]), MotionWorld.LayerWorld);
            }
            var report = new StringBuilder();
            CornerRun c = CornerReplay(run, world, report, true);
            TestContext.WriteLine(name + " on Godot's boxes: " + c);
            Assert.That(c.GodotHeld - c.JumpTick, Is.GreaterThanOrEqualTo(60), "the golden shows the hang");
            if (c.Walked > CornerParted)
                report.Append("the walk into the corner parted from Godot's by " + Mm(c.Walked) + ", more than " + Mm(CornerParted) + "\n");
            if (UnderMono)
                c.CheckRest(report);
            else
            {
                if (c.Held != c.GodotHeld)
                    report.Append("held in the air through tick " + Whole(c.Held) + ", Godot's through " + Whole(c.GodotHeld) + "\n");
                if (c.Worst > CornerParted)
                    report.Append("the feet parted from Godot's by " + Mm(c.Worst) + ", more than " + Mm(CornerParted) + "\n");
            }
            Assert.That(report.ToString(), Is.Empty, name);
        }

        /// <summary>
        /// The same runs on the game's own world of the map (MapWorld.Build: MapColliders, rounded to 1e-6, where a turned
        /// box's basis loses its -4.4e-8): the corner is a knife edge, and the micrometre moves it. The walk into the corner
        /// is Godot's to the bit; the jump tick's slide keeps the speed along the pillar's face in Godot's and not here, so
        /// the body hangs 76 mm up instead of 72 mm, as long (through the same tick), and drops at the same tick (then
        /// floats 1.4 mm for three ticks before it is on the floor again): within MapCornerParted of Godot's feet. Under
        /// Mono (the Editor), the walk into the corner and the rest at the end (see UnderMono).
        /// </summary>
        [TestCaseSource(nameof(CornerRunNames))]
        public void OnTheMapsTableACorneredFighterHangsAsLongAndNearGodotsBody(string name)
        {
            GDict run = Named(Corner["runs"], name);
            var report = new StringBuilder();
            CornerRun c = CornerReplay(run, MapWorld.Build(true), report, false);
            TestContext.WriteLine(name + " on MapWorld: " + c);
            Assert.That(c.Walked, Is.LessThanOrEqualTo(CornerParted), "the walk into the corner against Godot's");
            if (UnderMono)
            {
                c.CheckRest(report);
                Assert.That(report.ToString(), Is.Empty, name);
                return;
            }
            Assert.That(c.Held, Is.EqualTo(c.GodotHeld), "held in the air through the same tick");
            Assert.That(c.Worst, Is.LessThanOrEqualTo(MapCornerParted), "the feet against Godot's");
        }

        const double MapCornerParted = 0.005;  // m: on MapWorld's rounded boxes (measured 4.053 mm under .NET)

        // What a corner run did against Godot's: Walked, the feet's farthest from Godot's in the ticks before the jump; Worst,
        // in every tick; Held / GodotHeld, the last tick of the hang from the jump's tick on; Rest, the feet at the run's end
        // (Landed: on the floor there, as Godot's).
        sealed class CornerRun
        {
            public double Walked, Worst, Rest;
            public int JumpTick = -1, Held, GodotHeld;
            public bool Landed;

            // under Mono (see UnderMono): the body at rest on the floor at the end, within CornerRest of Godot's
            public void CheckRest(StringBuilder report)
            {
                if (!Landed)
                    report.Append("not on the floor at the run's end, as Godot's\n");
                if (Rest > CornerRest)
                    report.Append("at the run's end the feet parted from Godot's by " + Mm(Rest) + ", more than " + Mm(CornerRest) + "\n");
            }

            public override string ToString() => "the walk parted " + Mm(Walked) + ", the run " + Mm(Worst) + ", the end " + Mm(Rest)
                + (Landed ? " (on the floor)" : " (not on the floor)") + "; the body hangs from tick " + Whole(JumpTick) + " through "
                + Whole(Held) + ", Godot's through " + Whole(GodotHeld) + (UnderMono ? " (under Mono)" : "");
        }

        // A corner run replayed on `world`: the fighter spawned and settled as make_corner.gd's, then its inputs and a step a
        // tick; `flags`: the floor and wall contact and the stance must be Godot's every tick (under Mono: every tick before
        // the jump), else only the feet count.
        static CornerRun CornerReplay(GDict run, MotionWorld world, StringBuilder report, bool flags)
        {
            var c = new CornerRun();
            FighterMotionState s = FighterMotion.Spawn(Vec(run["start"]), D(Corner["yaw"]), world);
            // make_corner.gd's fighter stood on the spawn's floor two physics frames before its reset_for_round (which
            // keeps the floor contact), so the first idle tick does not fall
            s.OnFloor = true;
            s.FloorNormal = new GVec3(0f, 1f, 0f);
            s.BodiesOn = (bool)run["bodies_on"];
            if (s.BodiesOn)
            {
                s.BodyId = world.Bodies.Add();
                world.Bodies.Publish(s);
            }
            var one = new[] { s };
            int frame = 0;
            for (int k = 0; k < Settle; k++)
                Tick(one, world, ref frame);
            s = one[0];
            c.Walked = CornerCheck(s, List(run["first"]), "first", flags ? report : null);
            var inputs = List(run["inputs"]);
            var rows = List(run["rows"]);
            var answers = List(run["answers"]);
            int answered = 0;
            var y = new double[rows.Count];
            var air = new bool[rows.Count];
            var godotY = new double[rows.Count];
            var godotAir = new bool[rows.Count];
            for (int t = 0; t < rows.Count; t++)
            {
                world.Bodies.PhysicsFrame(frame);
                foreach (object o in inputs)
                {
                    var e = List(o);
                    if ((int)D(e[0]) != t)
                        continue;
                    switch (S(e[1]))
                    {
                        case "move": s.MoveDir = new GVec2(F(e[2]), F(e[3])); break;
                        case "jump":
                            s.WantJump = true;
                            if (c.JumpTick < 0)
                                c.JumpTick = t;
                            break;
                        case "stance":
                            bool ok = FighterMotion.SetStance(ref s, StanceNamed(S(e[2])), world);
                            var a = List(answers[answered++]);
                            if ((int)D(a[0]) != t || (bool)a[1] != ok)
                                report.Append("tick " + Whole(t) + ": answered " + ok + ", Godot " + (bool)a[1] + "\n");
                            break;
                        default: throw new InvalidOperationException("unknown input " + S(e[1]));
                    }
                }
                s = FighterMotion.Step(s, world);
                frame++;
                var row = List(rows[t]);
                bool walking = c.JumpTick < 0;
                double off = CornerCheck(s, row, "tick " + Whole(t), flags && (walking || !UnderMono) ? report : null);
                if (walking)
                    c.Walked = Math.Max(c.Walked, off);
                c.Worst = Math.Max(c.Worst, off);
                c.Rest = off;
                c.Landed = s.OnFloor && (int)D(row[6]) == 1;
                y[t] = s.Position.y;
                air[t] = !s.OnFloor;
                godotY[t] = D(row[1]);
                godotAir[t] = (int)D(row[6]) == 0;
            }
            if (answered != answers.Count)
                report.Append("answered " + Whole(answered) + " stance changes, Godot " + Whole(answers.Count) + "\n");
            Assert.That(c.JumpTick, Is.GreaterThanOrEqualTo(0), "the run jumps");
            c.Worst = Math.Max(c.Worst, c.Walked);
            // the hang: from the jump's tick (its jump starts it), in the air at the height the tick after it left the body
            c.Held = HeldThrough(y, air, c.JumpTick + 1);
            c.GodotHeld = HeldThrough(godotY, godotAir, c.JumpTick + 1);
            return c;
        }

        static string Whole(int n) => n.ToString(CultureInfo.InvariantCulture);
        static string Whole(double n) => ((long)n).ToString(CultureInfo.InvariantCulture);

        // the last tick from `from` on through which the body stays in the air at the height tick `from` left it
        static int HeldThrough(double[] y, bool[] air, int from)
        {
            int t = from;
            while (t + 1 < y.Length && air[t + 1] && y[t + 1] == y[from])
                t++;
            return t;
        }

        // the feet's distance from Godot's row; the floor and wall contact and the stance must be Godot's (when a report is
        // given)
        static double CornerCheck(in FighterMotionState s, List<object> row, string when, StringBuilder report)
        {
            double dx = s.Position.x - D(row[0]), dy = s.Position.y - D(row[1]), dz = s.Position.z - D(row[2]);
            if (report != null && ((s.OnFloor ? 1 : 0) != (int)D(row[6]) || (s.OnWall ? 1 : 0) != (int)D(row[7])
                || (int)s.Stance != (int)D(row[8])))
            {
                report.Append(when + ": floor " + s.OnFloor + " wall " + s.OnWall + " stance " + Whole((int)s.Stance) + ", Godot's "
                    + Whole((int)D(row[6])) + " " + Whole((int)D(row[7])) + " " + Whole((int)D(row[8])) + "\n");
            }
            return Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        // the largest difference of a golden vector from three of the table's numbers
        static double Off(object golden, double x, double y, double z)
        {
            var g = List(golden);
            return Math.Max(Math.Abs(D(g[0]) - x), Math.Max(Math.Abs(D(g[1]) - y), Math.Abs(D(g[2]) - z)));
        }

        // ------------------------------------------------------------------ the goldens

        static GDict LoadBody(string fileName)
        {
            string path = Find(Directory.GetCurrentDirectory(), fileName) ?? Find(TestContext.CurrentContext.TestDirectory, fileName);
            if (path == null)
                throw new FileNotFoundException("no Goldens/Body/" + fileName + " above " + Directory.GetCurrentDirectory());
            bool parsed = GodotJson.TryParse(File.ReadAllText(path, Encoding.UTF8), out object data, out int line, out string error);
            Assert.That(parsed, Is.True, fileName + ": not JSON at line " + GStr.Num(line) + ": " + error);
            var golden = Obj(data);
            Assert.That(golden["pin"], Is.EqualTo(Pin), fileName + " was made at the pin");
            return golden;
        }

        static string Find(string start, string fileName)
        {
            for (string dir = start; dir != null; dir = Path.GetDirectoryName(dir))
            {
                string path = Path.Combine(dir, "Goldens", "Body", fileName);
                if (File.Exists(path))
                    return path;
            }
            return null;
        }

        static string[] Names(object list)
        {
            var l = List(list);
            var names = new string[l.Count];
            for (int i = 0; i < l.Count; i++)
                names[i] = S(Obj(l[i])["name"]);
            return names;
        }

        static GDict Named(object list, string name)
        {
            foreach (object o in List(list))
            {
                var d = Obj(o);
                if (S(d["name"]) == name)
                    return d;
            }
            throw new ArgumentException("no case " + name);
        }

        // the golden's floor and the case's boxes (turned about Y), on LAYER_WORLD
        static MotionWorld World(GDict golden, GDict c)
        {
            var world = new MotionWorld();
            AddBox(world, Obj(golden["floor"]));
            foreach (object o in List(c["boxes"]))
                AddBox(world, Obj(o));
            return world;
        }

        static void AddBox(MotionWorld world, GDict box)
        {
            GVec3 size = Vec(box["size"]);
            world.AddBox(Vec(box["center"]), new GVec3(size.x * 0.5f, size.y * 0.5f, size.z * 0.5f), F(box["yaw"]));
        }

        static GVec3 Vec(object o)
        {
            var l = List(o);
            return new GVec3(F(l[0]), F(l[1]), F(l[2]));
        }

        static Stance StanceNamed(string name) =>
            name == "PRONE" ? Stance.Prone : name == "CROUCH" ? Stance.Crouch : Stance.Stand;

        static void AssertNear(GVec3 got, GVec3 want, string what)
        {
            double dx = got.x - want.x, dy = got.y - want.y, dz = got.z - want.z;
            Assert.That(Math.Sqrt(dx * dx + dy * dy + dz * dz), Is.LessThanOrEqualTo(PlanWithin),
                what + ": (" + GStr.Num(got.x) + ", " + GStr.Num(got.y) + ", " + GStr.Num(got.z) + "), Godot ("
                + GStr.Num(want.x) + ", " + GStr.Num(want.y) + ", " + GStr.Num(want.z) + ")");
        }

        static string Mm(double m) => (m * 1000.0).ToString("0.###", CultureInfo.InvariantCulture) + " mm";
    }
}
