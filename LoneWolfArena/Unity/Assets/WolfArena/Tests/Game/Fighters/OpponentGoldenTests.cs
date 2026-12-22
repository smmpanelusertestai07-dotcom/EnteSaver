// The other phone's player in PLAY WITHOUT INTERNET (EditMode): the real RemoteFighter fed the states of the Godot
// game's own runs (Goldens/Duel, made by remote_fighter.gd itself: make_opponent.gd) must do what Godot's did, tick for
// tick and frame for frame. push.json: beside a fighter run here (FighterMotion), both bodies after every tick.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Motion;
using WolfArena.Core.Rules.Net;
using static WolfArena.Game.Tests.Golden;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    [Category("Golden")]
    public sealed class OpponentGoldenTests
    {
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
            // (this phone's clock in the goldens is in whole ms; a quarter more, so none is lost on the way through seconds)
            FighterBase.Clock = () => (clockMs + 0.25) / 1000.0;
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

        // the rows' numbers: a float32's bits (8 hex digits), a double's (16)
        static float F32(string bits) =>
            BitConverter.Int32BitsToSingle(unchecked((int)uint.Parse(bits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture)));

        static double F64(string bits) =>
            BitConverter.Int64BitsToDouble(unchecked((long)ulong.Parse(bits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture)));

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

        static string N(double v) => GStr.Num(v, 5);
    }
}
