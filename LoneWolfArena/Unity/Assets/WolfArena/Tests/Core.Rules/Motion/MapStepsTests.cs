using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules.Map;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Core.Rules.Tests
{
    /// <summary>
    /// THE LOW STEPS ROUND THE MAP'S PALLETS ARE THE MATCH SERVER'S (MapSteps against Goldens/Match/map_steps.json, made by
    /// map_steps.mjs from server/match/src/core/steps.js and motion.js): the same boxes, and the server's runs over the pallets,
    /// run here, lead to the same places. A step on one side alone would pull a fighter back at every pallet of an
    /// online match. And they are under a fighter's feet alone. Engine-free: dotnet and the Editor alike.
    /// </summary>
    [Category("Golden")]
    public sealed class MapStepsTests
    {
        const double Near = 0.01;        // m: an edge taken in single and in double precision (MotionGolden's edge runs)
        const double Mostly = 0.001;     // and most runs
        const int Settle = 40;           // map_steps.mjs SETTLE
        const float Slow = 0.5f;         // and SLOW

        static GDict golden;

        static GDict Golden()
        {
            if (golden != null)
                return golden;
            string path = Find(Directory.GetCurrentDirectory()) ?? Find(TestContext.CurrentContext.TestDirectory);
            Assert.That(path, Is.Not.Null, "Goldens/Match/map_steps.json above " + Directory.GetCurrentDirectory());
            Assert.That(GodotJson.TryParse(File.ReadAllText(path, Encoding.UTF8), out object data, out int line, out string error), Is.True,
                "map_steps.json: not JSON at line " + line + ": " + error);
            golden = (GDict)data;
            return golden;
        }

        static string Find(string start)
        {
            for (string dir = start; dir != null; dir = Path.GetDirectoryName(dir))
            {
                string path = Path.Combine(dir, "Goldens", "Match", "map_steps.json");
                if (File.Exists(path))
                    return path;
            }
            return null;
        }

        static List<object> Arr(object o) => (List<object>)o;
        static double D(object o) => (double)o;

        [Test]
        public void TheStepsAreTheMatchServers()
        {
            List<object> rows = Arr(Golden()["boxes"]);
            ReadOnlySpan<MapBox> steps = MapSteps.Boxes;
            Assert.That(steps.Length, Is.EqualTo(rows.Count));
            Assert.That(steps.Length, Is.EqualTo(10), "one round a pallet, two round a pair of them");
            MotionWorld world = MapWorld.Build();
            Assert.That(world.Count, Is.EqualTo(MapColliders.COUNT + steps.Length));
            for (int i = 0; i < steps.Length; i++)
            {
                Assert.That(steps[i].Index, Is.EqualTo(MapColliders.COUNT + i), "after the map's own, in the server's order");
                world.GetBox(steps[i].Index, out GVec3 c, out GVec3 h, out GVec3 x, out GVec3 y, out GVec3 z, out int layer);
                List<object> r = Arr(rows[i]);
                float[] mine = { c.x, c.y, c.z, h.x, h.y, h.z, x.x, x.y, x.z, y.x, y.y, y.z, z.x, z.y, z.z };
                // (as the pallet's own on both sides: the two tables of the map are a last place apart here and there)
                for (int k = 0; k < mine.Length; k++)
                    Assert.That((double)mine[k], Is.EqualTo((double)(float)D(r[k])).Within(1e-6), "step " + i + ", number " + k);
                Assert.That(layer, Is.EqualTo(MotionWorld.LayerStep));
                Assert.That(world.IsSolid(steps[i].Index), Is.True);
            }
        }

        [Test]
        public void TheServersRunsOverThePalletsAreThePhones()
        {
            List<object> runs = Arr(Golden()["runs"]);
            Assert.That(runs.Count, Is.GreaterThan(150));
            MotionWorld world = MapWorld.Build(), without = MapWorld.Build(false, false);
            double most = 0;
            int held = 0, near = 0;
            foreach (object o in runs)
            {
                var run = (GDict)o;
                string what = string.Format(CultureInfo.InvariantCulture, "{0} at ({1}, {2}) from {3}, {4} aside", run["how"],
                    Arr(run["thing"])[0], Arr(run["thing"])[1], run["yaw"], run["side"]);
                int ticks = (int)D(run["ticks"]), free = (int)D(run["free"]);
                Assert.That(ticks, Is.LessThanOrEqualTo(free * 1.15), what + ": it goes over it at its pace");
                List<object> at = Arr(run["at"]);
                FighterMotionState s = Set(run, world);
                double mine = 0;
                for (int t = 1; t <= ticks; t++)
                {
                    s = Tick(s, run, world);
                    if (t % 10 != 0)
                        continue;
                    List<object> p = Arr(at[t / 10 - 1]);
                    double off = Math.Max(Math.Abs(s.Position.x - D(p[0])), Math.Max(Math.Abs(s.Position.y - D(p[1])), Math.Abs(s.Position.z - D(p[2]))));
                    mine = Math.Max(mine, off);
                    Assert.That(off, Is.LessThan(Near), what + ", tick " + t);
                }
                most = Math.Max(most, mine);
                if (mine < Mostly)
                    near++;
                FighterMotionState raw = Set(run, without);
                for (int t = 1; t <= ticks; t++)
                    raw = Tick(raw, run, without);
                if (GVec3Distance(raw.Position, s.Position) > 0.5)
                    held++;
            }
            TestContext.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0} runs, {3} within a millimetre, the others at most {1:0.0000} m off; without the steps {2} of them are left behind",
                runs.Count, most, held, near));
            Assert.That(near, Is.GreaterThan(runs.Count * 3 / 4));
            Assert.That(held, Is.GreaterThan(runs.Count / 5), "what the steps are for");
        }

        [Test]
        public void NoShotNoViewAndNoLyingBodyMeetsAStep()
        {
            MotionWorld world = MapWorld.Build(), without = MapWorld.Build(false, false);
            int places = 0;
            foreach (MapBox b in MapSteps.Boxes)
                for (int side = -1; side <= 1; side += 2)
                {
                    // just inside the step's edge: beyond the pallet and the higher step
                    double u = b.Hx * 0.97 * side;
                    var on = new GVec3((float)(b.Cx + b.Xx * u), (float)(b.Hy * 2.0 + 0.5), (float)(b.Cz + b.Xz * u));
                    var under = new GVec3(on.x, (float)b.Cy, on.z);
                    Assert.That(world.RayHits(on, under, MotionWorld.LayerStep), Is.True, "a step is there");
                    if (without.RayHits(on, under, MotionWorld.RoomMask))
                        continue;       // (something of the map stands on it there)
                    places++;
                    Assert.That(world.RayHits(on, under, MotionWorld.RoomMask), Is.False, "nothing but feet meets it");
                    Assert.That(world.RayHits(on, under, MotionWorld.BodyMask), Is.False);
                }
            Assert.That(places, Is.GreaterThanOrEqualTo(12));

            foreach (MapBox b in MapSteps.Boxes)
            {
                var from = new GVec3((float)(b.Cx + b.Xx * 2.6 + b.Zx * 0.7), 0f, (float)(b.Cz + b.Xz * 2.6 + b.Zz * 0.7));
                double yaw = Math.Atan2(b.Xx, b.Xz);
                FighterMotionState a = FighterMotion.Spawn(from, yaw, world), c = FighterMotion.Spawn(from, yaw, without);
                FighterMotion.SetStance(ref a, Stance.Prone, world, true, true);
                FighterMotion.SetStance(ref c, Stance.Prone, without, true, true);
                a.MoveDir = c.MoveDir = new GVec2(0f, 1f);
                for (int t = 0; t < 240; t++)
                {
                    a = FighterMotion.Step(a, world);
                    c = FighterMotion.Step(c, without);
                    Assert.That(a.Position, Is.EqualTo(c.Position), "the same crawl, step " + b.Index + ", tick " + t);
                }
            }
        }

        static FighterMotionState Set(GDict run, MotionWorld world)
        {
            List<object> from = Arr(run["from"]);
            FighterMotionState s = FighterMotion.Spawn(new GVec3((float)D(from[0]), (float)D(from[1]), (float)D(from[2])), D(run["yaw"]), world);
            if ((string)run["how"] == "crouch")
                FighterMotion.SetStance(ref s, Stance.Crouch, world, true);
            for (int i = 0; i < Settle; i++)
                s = FighterMotion.Step(s, world);
            return s;
        }

        static FighterMotionState Tick(FighterMotionState s, GDict run, MotionWorld world)
        {
            s.MoveDir = new GVec2(0f, (string)run["how"] == "slow" ? Slow : 1f);
            if ((string)run["how"] == "sprint")
                FighterMotion.SetSprint(ref s, true, false);
            return FighterMotion.Step(s, world);
        }

        static double GVec3Distance(GVec3 a, GVec3 b)
        {
            double x = a.x - b.x, y = a.y - b.y, z = a.z - b.z;
            return Math.Sqrt(x * x + y * y + z * z);
        }
    }
}
