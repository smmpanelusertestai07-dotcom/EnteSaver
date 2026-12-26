// The other phone's player in PLAY WITHOUT INTERNET (EditMode): the real RemoteFighter fed the states of the Godot
// game's own runs (Goldens/Duel, made by remote_fighter.gd itself: make_opponent.gd) must do what Godot's did, tick for
// tick and frame for frame. push.json: beside a fighter run here (FighterMotion), both bodies after every tick.
// stream.json: states late, bunched, doubled and lost, after every frame at 30, 60, 90 and 120 frames a second.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Core.Rules.Motion;
using WolfArena.Core.Rules.Net;
using static WolfArena.Game.Tests.Golden;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    [Category("Golden")]
    public sealed class OpponentGoldenTests
    {
        // (recorded at the speeds of that day: these runs are played at them; the game's own: FighterSpeedsTests)
        IDisposable speeds;

        [OneTimeSetUp]
        public void AtTheSpeedsOfTheRecording() => speeds = FighterMotion.Speeds(4.6, 5.5, 1.6, 0.7, 0.7);

        [OneTimeTearDown]
        public void BackToTheGamesSpeeds() => speeds.Dispose();

        const string Main = "a404eb58";
        const double Same = 2e-5;               // m, rad: float32 places read back from the engine's numbers

        static readonly string[] PushNames =
        {
            "walk_into_it", "sprint_past_it", "it_walks_up", "it_runs_through", "head_on", "head_on_late", "pass_by",
            "round_its_head_lying", "into_its_legs_lying", "it_walks_over_me_lying", "drop_on_it", "it_jumps_past", "corner",
            "lie_down_beside_it", "it_lies_down_on_me", "it_dies", "it_goes_away",
        };

        static readonly Dictionary<string, GDict> files = new Dictionary<string, GDict>(StringComparer.Ordinal);

        GameObject parent;
        Func<double> keepClock;
        double clockMs;

        [SetUp]
        public void HoldTheClock()
        {
            Services.Reset();
            parent = new GameObject("OpponentGoldenTests");
            keepClock = FighterBase.Clock;
            FighterBase.Clock = () => Seconds(clockMs);
        }

        // this phone's clock in the goldens is in whole ms, _now() that / 1000.0: the same double here, or the next one
        // where the way back to whole ms (FighterBase.Clock is in seconds) would lose one
        static double Seconds(double ms)
        {
            double s = ms / 1000.0;
            return (long)(s * 1000.0) < (long)ms ? BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(s) + 1) : s;
        }

        [TearDown]
        public void LetTheClockGo()
        {
            FighterBase.Clock = keepClock;
            foreach (Renderer r in parent.GetComponentsInChildren<Renderer>(true))
                if (r.sharedMaterial != null)
                    Object.DestroyImmediate(r.sharedMaterial);
            Object.DestroyImmediate(parent);
            Physics.SyncTransforms();
            Services.Reset();
        }

        static GDict File(string name)
        {
            if (files.TryGetValue(name, out GDict g))
                return g;
            string dir = Directory.GetCurrentDirectory();
            while (dir != null && !Directory.Exists(Path.Combine(dir, "Goldens")))
                dir = Path.GetDirectoryName(dir);
            Assert.That(dir, Is.Not.Null, "no folder with Goldens/ above the project");
            string text = System.IO.File.ReadAllText(Path.Combine(dir, "Goldens", "Duel", name), Encoding.UTF8);
            Assert.That(GodotJson.TryParse(text, out object data, out int line, out string error), Is.True, name + " line " + line + ": " + error);
            g = Obj(data);
            Assert.That(g["main"], Is.EqualTo(Main), name + " was made at main's " + Main);
            files[name] = g;
            return g;
        }

        // the rows' numbers: a float32's bits (8 hex digits), a double's (16, a "_" between their halves)
        static float F32(string bits) =>
            BitConverter.Int32BitsToSingle(unchecked((int)uint.Parse(bits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture)));

        static double F64(string bits) =>
            BitConverter.Int64BitsToDouble(unchecked((long)ulong.Parse(bits.Replace("_", ""), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture)));

        static double Bits(object o) => F64((string)o);

        static GVec3 Vec(string[] row, int at) => new GVec3(F32(row[at]), F32(row[at + 1]), F32(row[at + 2]));

        static float[] State(string bits)
        {
            string[] parts = bits.Split(' ');
            var s = new float[parts.Length];
            for (int i = 0; i < s.Length; i++)
                s[i] = F32(parts[i]);
            return s;
        }

        static double Off(double a, double b) => Math.Abs(GMath.Wrapf(a - b, -Math.PI, Math.PI));

        // ------------------------------------------------------------------ push.json

        /// <summary>
        /// The other phone's fighter fed a run's states, and the fighter run here beside it: after every tick it stands,
        /// lies and is carried on (AheadMotion) as Godot's did, and the one run here is kept out of it, pushed aside and
        /// held back as Godot's was.
        /// </summary>
        [TestCaseSource(nameof(PushNames))]
        public void BothBodiesDoAsGodots(string name)
        {
            GDict run = null;
            foreach (object r in List(File("push.json")["runs"]))
                if (S(Obj(r)["name"]) == name)
                    run = Obj(r);
            Assert.That(run, Is.Not.Null, "no run " + name);
            var world = new MotionWorld();
            foreach (object o in List(run["boxes"]))
            {
                List<object> b = List(o);
                world.AddBox(new GVec3((float)Bits(b[0]), (float)Bits(b[1]), (float)Bits(b[2])),
                    new GVec3((float)Bits(b[3]) * 0.5f, (float)Bits(b[4]) * 0.5f, (float)Bits(b[5]) * 0.5f), (float)Bits(b[6]),
                    MotionWorld.LayerWorld);
            }
            List<object> meAt = List(run["me"]), itAt = List(run["it"]);
            FighterMotionState me = FighterMotion.Spawn(new GVec3((float)Bits(meAt[0]), (float)Bits(meAt[1]), (float)Bits(meAt[2])),
                Bits(meAt[3]), world);
            me.BodyId = world.Bodies.Add();
            me.BodiesOn = true;
            world.Bodies.Publish(me);
            RemoteFighter it = RemoteFighter.Create(parent.transform, world);
            it.TripMs = Bits(run["trip"]);
            it.ResetForRound(GodotSpace.ToUnity(new GVec3((float)Bits(itAt[0]), (float)Bits(itAt[1]), (float)Bits(itAt[2]))), Bits(itAt[3]));
            if ((int)D(itAt[4]) != 0)
            {
                // (the maker sets its stance as its states say it from the start)
                var s = new float[RemotePack.STATE_SIZE];
                RemotePack.Pack(s, it.Motion.Position, it.AimYaw, 0.0, (int)D(itAt[4]), RemotePack.ON_FLOOR, 0, 200.0, 1);
                it.ApplyState(s);
                it.SetAway(true, true);         // (that state forgotten: only its stance stays)
                it.SetAway(false, false);
            }
            double start = Bits(run["clock"]);
            clockMs = start + Math.Floor(-1000.0 / 60.0);
            int frame = 0;
            for (int i = 0; i < (int)D(run["settle"]); i++)
            {
                world.Bodies.PhysicsFrame(frame++);
                me = FighterMotion.Step(me, world);
            }
            var report = new StringBuilder();
            double meWorst = 0.0, itWorst = 0.0, aheadWorst = 0.0;
            List<object> rows = List(run["rows"]), states = List(run["states"]), inputs = List(run["inputs"]);
            for (int t = 0; t < rows.Count && report.Length < 1000; t++)
            {
                world.Bodies.PhysicsFrame(frame++);
                foreach (object o in states)
                {
                    List<object> s = List(o);
                    if ((int)D(s[0]) == t)
                        it.ApplyState(State(S(s[2])), (long)D(s[1]));
                }
                foreach (object o in inputs)
                {
                    List<object> e = List(o);
                    if ((int)D(e[0]) != t)
                        continue;
                    switch (S(e[1]))
                    {
                        case "move": me.MoveDir = new GVec2(F(e[2]), F(e[3])); break;
                        case "sprint": me.Sprinting = true; break;
                        case "stance":
                            FighterMotion.SetStance(ref me, S(e[2]) == "PRONE" ? Stance.Prone : S(e[2]) == "CROUCH" ? Stance.Crouch : Stance.Stand, world);
                            break;
                        case "away": it.SetAway(true, true); break;
                        case "it_dies": it.Die(null); break;
                        default: throw new InvalidOperationException("unknown input " + S(e[1]));
                    }
                }
                clockMs = start + Math.Floor(t * 1000.0 / 60.0);
                me = FighterMotion.Step(me, world);
                it.NetTick(FighterMotion.Dt);

                string when = "tick " + GStr.Num(t) + ": ";
                string[] parts = S(rows[t]).Split(new[] { " | " }, StringSplitOptions.None);
                string[] m = parts[0].Split(' '), n = parts[1].Split(' ');
                FighterMotionState i2 = it.Motion;
                meWorst = Math.Max(meWorst, me.Position.DistanceTo(Vec(m, 0)));
                if ((int)me.Stance != int.Parse(m[7]) || me.OnFloor != (m[6] == "1"))
                    report.Append(when + "the fighter run here: stance " + (int)me.Stance + ", on the floor " + me.OnFloor + ", Godot " + m[7] + ", " + m[6] + "\n");
                itWorst = Math.Max(itWorst, i2.Position.DistanceTo(Vec(n, 0)));
                if ((int)i2.Stance != int.Parse(n[3]) || i2.Alive != (n[4] == "1"))
                    report.Append(when + "the other phone's: stance " + (int)i2.Stance + ", alive " + i2.Alive + ", Godot " + n[3] + ", " + n[4] + "\n");
                if (i2.Alive && Off(i2.ProneYaw, F64(n[5])) > Same)
                    report.Append(when + "it lies " + N(Off(i2.ProneYaw, F64(n[5]))) + " rad off Godot's\n");
                if (i2.ProneTilt.DistanceTo(new GVec3(F32(n[6]), 0f, F32(n[7]))) > Same)
                    report.Append(when + "it leans otherwise than Godot's\n");
                bool on = it.AheadMotion(out NetAhead ahead);
                if (on != (parts[2] != "-"))
                {
                    report.Append(when + "where its phone has it now: " + on + ", Godot " + parts[2] + "\n");
                }
                else if (on)
                {
                    string[] a = parts[2].Split(' ');
                    aheadWorst = Math.Max(aheadWorst, Math.Max(ahead.Pos.DistanceTo(Vec(a, 0)),
                        Math.Max(ahead.Vel.DistanceTo(Vec(a, 3)), Math.Abs(ahead.Age - F64(a[6])))));
                }
            }
            TestContext.WriteLine(name + ": the fighter run here parted " + N(meWorst * 1000.0) + " mm, the other phone's "
                + N(itWorst * 1000.0) + " mm, where its phone has it " + N(aheadWorst * 1000.0));
            if (meWorst > (name == "corner" || name == "drop_on_it" ? 0.003 : 0.001))      // (PuppetGoldenTests.Parted: the Editor's Mono)
                report.Append("the fighter run here parted from Godot's by " + N(meWorst * 1000.0) + " mm\n");
            if (itWorst > Same || aheadWorst > Same)
                report.Append("the other phone's parted from Godot's by " + N(itWorst * 1000.0) + " mm, ahead by " + N(aheadWorst * 1000.0) + "\n");
            Assert.That(report.ToString(), Is.Empty, name);
        }

        // ------------------------------------------------------------------ stream.json

        /// <summary>
        /// 6.4 s of the other phone's player as its states come here late, bunched, doubled and lost: it stands, runs with
        /// its body turned, sprints, jumps, walks aiming, crouches, changes its weapon, heals, lies turning on a slope, is
        /// put elsewhere, shoots. At 30, 60, 90 and 120 frames a second (60 physics ticks a second) its place, speed,
        /// stance, aim, body turn, lean (as it lies and as it is drawn) and where its phone has it now are Godot's after
        /// every frame; at 60 its character was told the same too (its run, its stance's blends, its jump, its heal, its aim).
        /// </summary>
        [TestCase(30)]
        [TestCase(60)]
        [TestCase(90)]
        [TestCase(120)]
        public void EveryFrameItIsWhereGodotsIs(int fps)
        {
            GDict g = File("stream.json"), pass = null;
            foreach (object p in List(g["fps"]))
                if ((int)D(Obj(p)["fps"]) == fps)
                    pass = Obj(p);
            Assert.That(pass, Is.Not.Null, "no pass at " + fps);
            var world = new MotionWorld();
            StreamBox(world, List(g["floor"]), 0.0);
            StreamBox(world, List(g["ramp"]), Bits(List(g["ramp"])[6]));
            Physics.SyncTransforms();
            RemoteFighter it = RemoteFighter.Create(parent.transform, world);
            Assert.That(it.Model, Is.Not.Null, "drawn as the character model");
            // (the clips are driven as Godot's: that his legs' cycles go by the hips, which turn toward the way he runs, and
            // that a jump takes off more softly, are this app's own rules on top of it; their tests are CharacterWeightTests,
            // WeightTests and JumpTests)
            it.Model.Locomotion.Weight.Off = true;
            List<object> start = List(g["start"]), states = List(g["states"]), shots = List(g["shots"]), rows = List(pass["rows"]);
            double t0 = Bits(g["clock"]);
            clockMs = t0;
            it.TripMs = Bits(g["trip"]);
            it.ResetForRound(GodotSpace.ToUnity(new GVec3((float)Bits(start[0]), (float)Bits(start[1]), (float)Bits(start[2]))), Bits(start[3]));
            bool healing = false;
            int jumps = 0, landed = 0;
            it.ModelHealing += on => healing = on;
            it.ModelJumped += () => jumps++;
            var report = new StringBuilder();
            var worst = new double[Columns.Length];
            string row = "";
            int ticks = 0, next = 0, shot = 0;
            bool air = false;
            double lies = 0.0, godotLies = 0.0, sits = 0.0, godotSits = 0.0;
            for (int k = 0; k < rows.Count && report.Length < 1500; k++)
            {
                clockMs = Math.Floor(t0 + k * 1000.0 / fps);
                int due = (int)Math.Floor(k * 60.0 / fps + 1e-9) + 1;
                for (; ticks < due; ticks++)
                {
                    it.NetTick(FighterMotion.Dt);
                    // (he lies down in PRONE_TIME, in step with the view, and crouches in CROUCH_TIME; Godot's took 1 / 2.6 s
                    // and 1 / 5 s: each its own time, from the same moments on)
                    double down = it.Motion.Stance == Stance.Prone ? 1.0 : 0.0, low = it.Motion.Stance == Stance.Crouch ? 1.0 : 0.0;
                    sits = GMath.MoveToward(sits, low, FighterMotion.Dt / CharacterGait.CROUCH_TIME);
                    godotSits = GMath.MoveToward(godotSits, low, FighterMotion.Dt * 5.0);
                    lies = GMath.MoveToward(lies, down, FighterMotion.Dt / CharacterGait.PRONE_TIME);
                    godotLies = GMath.MoveToward(godotLies, down, FighterMotion.Dt * 2.6);
                }
                for (; next < states.Count && D(List(states[next])[0]) <= clockMs; next++)
                    it.ApplyState(State(S(List(states[next])[2])), (long)D(List(states[next])[1]));
                for (; shot < shots.Count && D(List(shots[shot])[0]) <= clockMs; shot++)
                {
                    float[] s = State(S(List(shots[shot])[1]));
                    it.RemoteShot(new GVec3(s[0], s[1], s[2]), new GVec3(s[3], s[4], s[5]));
                }
                it.DrawBody(1f / fps);
                if (S(rows[k]) != "=")
                    row = S(rows[k]);
                string[] parts = row.Split(new[] { " | " }, StringSplitOptions.None);
                string[] a = parts[0].Split(' '), b = parts[1].Split(' '), c = parts[2].Split(' '), d = parts[3].Split(' ');
                FighterMotionState m = it.Motion;
                string say = ticks + " " + (int)m.Stance + " " + (m.Sprinting ? 1 : 0) + " " + (m.Ads ? 1 : 0) + " " + a[4] + " " + (healing ? 1 : 0) + " " + it.Current;
                if (say != parts[0])
                    report.Append("frame " + k + ": " + say + ", Godot " + parts[0] + "\n");
                if (air && a[4] == "1")
                    landed++;
                air = a[4] == "0";
                Far(worst, 0, m.Position.DistanceTo(Vec(b, 0)));
                Far(worst, 1, m.Velocity.DistanceTo(Vec(b, 3)));
                Far(worst, 2, Math.Max(Off(it.AimYaw, F32(c[0])), Math.Abs(it.AimPitch - F32(c[1]))));
                Far(worst, 3, Math.Max(Off(it.BodyTurn, F32(c[2])), Off(m.ProneYaw, F32(c[3]))));
                Far(worst, 4, m.ProneTilt.DistanceTo(new GVec3(F32(d[0]), 0f, F32(d[1]))));
                Far(worst, 5, Apart(it.Body.localRotation, Quaternion.Euler(-F32(d[2]) * Mathf.Rad2Deg, GodotSpace.YawToUnityDeg(F32(c[2])), F32(d[3]) * Mathf.Rad2Deg)));
                bool on = it.AheadMotion(out NetAhead ahead);
                if (on != (parts[4] != "-"))
                    report.Append("frame " + k + ": where its phone has it now: " + on + ", Godot " + parts[4] + "\n");
                else if (on)
                    Far(worst, 6, AheadOff(ahead, parts[4].Split(' ')));
                if (parts.Length > 5)
                {
                    string[] told = parts[5].Split(' ');
                    ModelTold(it.Model, told, worst, "frame " + k, report);
                    Far(worst, 8, Math.Max(Math.Abs(it.Model.Locomotion.ProneAmount - lies), Math.Abs(godotLies - F32(told[6]))));
                    Far(worst, 8, Math.Max(Math.Abs(it.Model.Locomotion.CrouchAmount - sits), Math.Abs(godotSits - F32(told[5]))));
                }
            }
            var line = new StringBuilder("at " + fps + ": " + ticks + " ticks; off Godot's by at most");
            for (int i = 0; i < worst.Length; i++)
            {
                line.Append((i == 0 ? " " : ", ") + Columns[i] + " " + GStr.Num(worst[i], 7));
                if (worst[i] > Most[i])
                    report.Append(Columns[i] + " off Godot's by " + GStr.Num(worst[i], 7) + "\n");
            }
            TestContext.WriteLine(line.ToString());
            Assert.That(report.ToString(), Is.Empty);
            Assert.That(next, Is.GreaterThanOrEqualTo(states.Count - 2), "the states read (the last ones come after the last frame)");
            Assert.That(shot, Is.EqualTo(shots.Count), "every shot shown");
            Assert.That(jumps, Is.EqualTo(landed).And.GreaterThan(0), "its jump: one take-off for each landing");
        }

        // what a frame is held to, and how far off it may be (m, m/s, rad, s: the engine keeps places, turns and normals in
        // single precision; a speed is a place's difference over a tick)
        static readonly string[] Columns = { "place", "speed", "aim", "body turn", "lean", "drawn lean", "ahead", "run", "blends", "model's aim" };
        static readonly double[] Most = { 2e-5, 2e-3, 1e-5, 1e-5, 2e-5, 2e-5, 2e-5, 2e-3, 1e-5, 2e-5 };

        static void Far(double[] worst, int column, double off) => worst[column] = Math.Max(worst[column], double.IsNaN(off) ? 1e9 : off);

        static double AheadOff(in NetAhead ahead, string[] row) => Math.Max(Math.Abs(ahead.Age - F32(row[2])),
            Math.Max(Math.Abs(ahead.Vel.x - F32(row[0])), Math.Max(Math.Abs(ahead.Vel.z - F32(row[1])), Math.Abs(ahead.Vel.y))));

        // how far two turns are apart (the difference of their quaternions, about half the angle between them)
        static double Apart(Quaternion a, Quaternion b)
        {
            float sign = Quaternion.Dot(a, b) < 0f ? -1f : 1f;
            return new Vector4(a.x - sign * b.x, a.y - sign * b.y, a.z - sign * b.z, a.w - sign * b.w).magnitude;
        }

        // what its model was told: sprint, aiming, _speed, _loco x y, _crouch_amt, _air, _heal_amt, the aim's pitch, twist and
        // direction (_prone_amt, in his own time here, is held to by the run itself)
        static void ModelTold(CharacterModel m, string[] row, double[] worst, string when, StringBuilder report)
        {
            var l = m.Locomotion;
            if ((l.Sprint ? "1" : "0") != row[0] || (l.Aiming ? "1" : "0") != row[1])
                report.Append(when + ": its model's sprint " + l.Sprint + ", aiming " + l.Aiming + ", Godot " + row[0] + ", " + row[1] + "\n");
            Far(worst, 7, Math.Max(Math.Abs(l.Speed - F32(row[2])), Math.Max(Math.Abs(l.Tree.LocoPosition.x - F32(row[3])), Math.Abs(l.Tree.LocoPosition.y - F32(row[4])))));
            Far(worst, 8, Math.Max(Math.Abs((double)Air.GetValue(l) - F32(row[7])), Math.Abs(l.HealAmount - F32(row[8]))));
            var dir = GodotSpace.ToGodot((Vector3)AimDir.GetValue(m));
            Far(worst, 9, Math.Max(Math.Max(Math.Abs(m.AimPitch - F32(row[9])), Math.Abs(m.Twist - F32(row[10]))), dir.DistanceTo(Vec(row, 11))));
        }

        // (_aim_dir, the way the model's gun points, and _air, which a take-off sets before the tree is told: their own alone)
        const System.Reflection.BindingFlags Own = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        static readonly System.Reflection.FieldInfo AimDir = typeof(CharacterModel).GetField("aimDir", Own);
        static readonly System.Reflection.FieldInfo Air = typeof(CharacterLocomotion).GetField("air", Own);

        // a box [centre, size] turned `up` radians about +X, for the bodies (MotionWorld) and for the rays (Layers.World)
        void StreamBox(MotionWorld world, List<object> b, double up)
        {
            var centre = new GVec3((float)Bits(b[0]), (float)Bits(b[1]), (float)Bits(b[2]));
            var size = new GVec3((float)Bits(b[3]), (float)Bits(b[4]), (float)Bits(b[5]));
            float c = (float)Math.Cos(up), s = (float)Math.Sin(up);
            world.AddBox(centre, size * 0.5f, new GVec3(1f, 0f, 0f), new GVec3(0f, c, s), new GVec3(0f, -s, c), MotionWorld.LayerWorld);
            var box = new GameObject("box", typeof(BoxCollider)) { layer = Layers.World };
            box.transform.SetParent(parent.transform, false);
            box.transform.localPosition = GodotSpace.ToUnity(centre);
            box.transform.localRotation = Quaternion.Euler(-(float)up * Mathf.Rad2Deg, 0f, 0f);
            box.GetComponent<BoxCollider>().size = new Vector3(size.x, size.y, size.z);
        }

        static string N(double v) => GStr.Num(v, 5);
    }
}
