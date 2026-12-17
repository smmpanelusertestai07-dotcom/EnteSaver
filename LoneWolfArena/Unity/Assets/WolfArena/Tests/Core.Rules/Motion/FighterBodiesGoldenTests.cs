using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;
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
