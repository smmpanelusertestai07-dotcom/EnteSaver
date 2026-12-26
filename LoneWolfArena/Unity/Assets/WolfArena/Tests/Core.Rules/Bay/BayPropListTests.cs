// The finished things of the big map: all are there, light enough for a cheap phone, whole, and as big as they should be.
using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Core.Rules.Bay.Tests
{
    public class BayPropListTests
    {
        static readonly string[] Landmarks = { "cinema", "chimney", "tank", "signal", "clock", "bus", "stand", "pump", "teashed", "rack", "chilli", "banyan" };
        static BayPropList list;

        internal static byte[] Bytes(string name)
        {
            string dir = Directory.GetCurrentDirectory();
            while (dir != null && !Directory.Exists(Path.Combine(dir, "Goldens")))
                dir = Path.GetDirectoryName(dir);
            return File.ReadAllBytes(Path.Combine(dir, "Assets/WolfArena/Resources/Art/map/bay/props", name));
        }

        internal static BayPropList List() => list ??= new BayPropList(Bytes("things.bytes"));

        [Test]
        public void TheTwelveLargeThingsAreThereNearAndFar()
        {
            foreach (string name in Landmarks)
            {
                int i = List().Find(name);
                Assert.GreaterOrEqual(i, 0, name);
                BayThing t = List().Things[i];
                Assert.IsFalse(t.Plant, name);
                Assert.That(t.Near.Triangles, Is.InRange(200, 3000), name + " near");
                Assert.That(t.Far.Triangles, Is.InRange(30, 600), name + " far: a fifth of what the near form may have");
            }
            Assert.AreEqual(-1, List().Find("nothing"));
        }

        /// What stands by the hundred has one light form near and far: the app draws it by fields and only near by. With two forms its
        /// far one would be drawn over the whole map, from everywhere.
        [Test]
        public void WhatIsAsSmallAsGrassHasOneForm()
        {
            var stands = Stands().All.GroupBy(s => s.Thing).ToDictionary(g => g.Key, g => g.Count());
            for (int i = 0; i < List().Things.Length; i++)
            {
                BayThing t = List().Things[i];
                bool one = t.Near.Triangles == t.Far.Triangles, little = t.Name == "reeds" || t.Name == "rice" || t.Name == "grass" || t.Name == "flowers" || t.Name == "lotus" || t.Name == "stone";
                Assert.AreEqual(little, one, t.Name);
                if (one)
                    Assert.LessOrEqual(t.Near.Triangles, 24, t.Name);
                else if (stands.TryGetValue(i, out int n))
                    Assert.LessOrEqual(n * (t.Afar.Triangles > 0 ? t.Afar.Triangles : t.Far.Triangles), 6000, t.Name + ": what is seen from everywhere");
            }
        }

        [Test]
        public void EveryThingIsLightAndWhole()
        {
            foreach (BayThing t in List().Things)
            {
                Assert.LessOrEqual(t.Near.Triangles, t.Plant ? 220 : 5000, t.Name);
                Assert.LessOrEqual(t.Far.Triangles, t.Plant ? 60 : 1650, t.Name);
                Assert.LessOrEqual(t.Afar.Triangles, 10, t.Name);
                if (t.Far.Triangles > 170 && !Landmarks.Contains(t.Name))
                    Assert.Greater(t.Afar.Triangles, 0, t.Name + ": a small thing needs its cards");
                foreach (BayThingForm f in t.Afar.Triangles == 0 ? new[] { t.Near, t.Far } : new[] { t.Near, t.Far, t.Afar })
                {
                    Assert.LessOrEqual(f.End, List().Data.Length, t.Name);
                    int most = 0;
                    for (int i = 0; i < f.Triangles * 3; i++)
                        most = Math.Max(most, List().Index(f, i));
                    Assert.Less(most, f.Corners, t.Name);
                    float light = 0f, low = 0f, high = 0f;
                    for (int i = 0; i < f.Corners; i++)
                    {
                        List().Corner(f, i, out GVec3 p, out GVec3 n, out _, out _, out _);
                        light = Math.Max(light, MathF.Abs(MathF.Sqrt(n.x * n.x + n.y * n.y + n.z * n.z) - 1f));
                        low = Math.Min(low, p.y);
                        high = Math.Max(high, p.y);
                    }
                    Assert.Less(light, .02f, t.Name + " light");
                    Assert.Greater(low, -.4f, t.Name);
                    Assert.Less(high, 24f, t.Name);
                }
                Assert.AreEqual(List().Data.Length, List().Things.Last().Afar.End, "nothing behind the last thing");
            }
        }

        [TestCase("chimney", 21f, 24f, 4.6f)]
        [TestCase("tank", 13f, 14.5f, 5.4f)]
        [TestCase("signal", 11f, 15f, 4f)]
        [TestCase("clock", 15f, 18f, 3.4f)]
        [TestCase("cinema", 15f, 17.5f, 13f)]
        [TestCase("bus", 3f, 3.8f, 8.8f)]
        [TestCase("stand", 4f, 5.3f, 12f)]
        public void ItIsAsBigAsItShouldBe(string name, float low, float high, float wide)
        {
            BayThing t = List().Things[List().Find(name)];
            Assert.That(t.MaxY, Is.InRange(low, high));
            Assert.That(t.MaxX - t.MinX, Is.InRange(wide - .1f, wide + 2.6f));
        }

        [Test]
        public void SolidBoxesLieInsideTheThing()
        {
            foreach (BayThing t in List().Things)
                foreach (BayThingBox b in t.Boxes)
                {
                    Assert.That(b.X - b.SizeX / 2, Is.GreaterThanOrEqualTo(t.MinX - .15f), t.Name);
                    Assert.That(b.X + b.SizeX / 2, Is.LessThanOrEqualTo(t.MaxX + .15f), t.Name);
                    Assert.That(b.Z - b.SizeZ / 2, Is.GreaterThanOrEqualTo(t.MinZ - .15f), t.Name);
                    Assert.That(b.Z + b.SizeZ / 2, Is.LessThanOrEqualTo(t.MaxZ + .15f), t.Name);
                    Assert.That(b.Y + b.SizeY / 2, Is.LessThanOrEqualTo(t.MaxY + .15f), t.Name);
                }
        }

        [Test]
        public void PlantsStandStillAtTheFootAndMoveAtTheTop()
        {
            int plants = 0;
            foreach (BayThing t in List().Things.Where(t => t.Plant))
            {
                plants++;
                int low = 255, high = 0;
                for (int i = 0; i < t.Near.Corners; i++)
                {
                    List().Corner(t.Near, i, out GVec3 p, out _, out byte sway, out _, out _);
                    if (p.y < .06f && t.Name != "lotus")
                        Assert.LessOrEqual(sway, 13, t.Name + " foot");
                    low = Math.Min(low, sway);
                    high = Math.Max(high, sway);
                }
                Assert.Less(low, 80, t.Name);
                Assert.Greater(high, 20, t.Name);
            }
            Assert.GreaterOrEqual(plants, 8);
        }

        // ------------------------------------------------------------------ what stands where

        const string AGAIN = ": run LoneWolfArena/tools/map/bay/props/place.py again";
        static readonly string[] Faces = { "teashed", "signal", "chimney", "rack", "market_stall", "chilli", "cinema", "pump", "clock" };      // what each place is known by, in the map's order
        static BayStands stands;

        static BayStands Stands() => stands ??= new BayStands(Bytes("stands.bytes"));

        [Test]
        public void TheListWasMadeForThisMap()
        {
            Assert.AreEqual(BayStands.Key(BayMapTests.Map()), Stands().MapKey, "the map has changed" + AGAIN);
            Assert.AreEqual(List().Data.Length, List().Things.Last().Plant ? List().Things.Last().Far.End : List().Things.Last().Afar.End);
        }

        [Test]
        public void EveryPlaceHasItsOwnFace()
        {
            BayMap map = BayMapTests.Map();
            var kinds = new System.Collections.Generic.List<string>[map.Places.Length];
            for (int p = 0; p < kinds.Length; p++)
            {
                kinds[p] = Stands().All.Where(s => s.Place == p).Select(s => List().Things[s.Thing].Name).Distinct().ToList();
                string all = map.Places[p].Name + ": " + string.Join(", ", kinds[p]);
                Assert.GreaterOrEqual(kinds[p].Count(k => !List().Things[List().Find(k)].Plant), p < Faces.Length ? 6 : 2, all);
                Assert.GreaterOrEqual(kinds[p].Count, 6, all);
                if (p < Faces.Length)
                    CollectionAssert.Contains(kinds[p], Faces[p], all);
            }
            for (int p = 0; p < Faces.Length; p++)
                for (int q = p + 1; q < Faces.Length; q++)
                    Assert.Less(kinds[p].Intersect(kinds[q]).Count(), Math.Max(kinds[p].Count, kinds[q].Count), "two places alike");
        }

        [Test]
        public void EveryThingStandsOnTheMapAndNoneIsHugeOrTiny()
        {
            foreach (BayStand s in Stands().All)
            {
                string name = List().Things[s.Thing].Name + " at " + s.X + ", " + s.Z;
                Assert.Less(MathF.Abs(s.X), BayMap.HALF, name);
                Assert.Less(MathF.Abs(s.Z), BayMap.HALF, name);
                Assert.That(s.Y, Is.InRange(-.5f, 26f), name);
                Assert.That(s.SizeX, Is.InRange(.3f, 2.6f), name);
                Assert.That(s.SizeY, Is.InRange(.3f, 2.6f), name);
                Assert.That(s.SizeZ, Is.InRange(.3f, 2.6f), name);
            }
        }

        /// the top of the ground at a spot (flat, or leaning along its own x), below 0 where there is none
        static float Ground(BayMap map, float x, float z)
        {
            float top = -9f;
            foreach (BayShape g in map.Shapes)
            {
                if ((g.Flags & (BayShape.GROUND | BayShape.SOLID)) != (BayShape.GROUND | BayShape.SOLID) || MathF.Abs(x - g.Cx) + MathF.Abs(z - g.Cz) > (g.Hx + g.Hz) * 1.5f)
                    continue;
                float cos = MathF.Cos(g.Yaw), sin = MathF.Sin(g.Yaw), dx = x - g.Cx, dz = z - g.Cz, u = dx * cos - dz * sin, v = dx * sin + dz * cos, lean = MathF.Cos(g.Pitch);
                if (MathF.Abs(u) <= g.Hx * lean && MathF.Abs(v) <= g.Hz)
                    top = MathF.Max(top, g.Cy + g.Hy * lean + u * MathF.Tan(g.Pitch));
            }
            return top;
        }

        [Test]
        public void NoPlantHangsOverTheGroundOrGrowsThroughAThing()
        {
            BayMap map = BayMapTests.Map();
            string[] plants = { "palm", "palm_tall", "tree", "banana_plant", "bamboo", "grass", "flowers" }, soft = { "banana_plant", "bamboo", "grass", "flowers", "reeds", "rice", "lotus" };
            BayStand[] things = Stands().All.Where(s => !List().Things[s.Thing].Plant && !List().Things[s.Thing].Name.StartsWith("banyan")).ToArray();
            int seen = 0;
            foreach (BayStand p in Stands().All)
            {
                string name = List().Things[p.Thing].Name, where = name + " at " + p.X + ", " + p.Z + AGAIN;
                if (plants.Contains(name))
                {
                    seen++;
                    Assert.Less(p.Y - Ground(map, p.X, p.Z), .15f, where);
                }
                if (!soft.Contains(name))
                    continue;
                foreach (BayStand t in things)
                {
                    float dx = p.X - t.X, dz = p.Z - t.Z;
                    if (MathF.Abs(dx) + MathF.Abs(dz) > 24f || MathF.Abs(p.Y - t.Y) > 1f || (t.Flags & BayStand.NEW_FORM) != 0)
                        continue;
                    BayThing b = List().Things[t.Thing];
                    float cos = MathF.Cos(t.Yaw), sin = MathF.Sin(t.Yaw), u = dx * cos - dz * sin, v = -(dx * sin + dz * cos);        // (a thing's z goes to its back)
                    Assert.IsFalse(u > b.MinX * t.SizeX && u < b.MaxX * t.SizeX && v > b.MinZ * t.SizeZ && v < b.MaxZ * t.SizeZ, where + ", in a " + b.Name);
                }
            }
            Assert.Greater(seen, 300);
        }

        [Test]
        public void ATakenShapeIsNeverGroundNorPartOfWhatTheFloodTakesAway()
        {
            BayMap map = BayMapTests.Map();
            bool[] taken = Stands().Taken(map);
            Assert.AreEqual(Stands().TakenCount, taken.Count(t => t), "each of them is one of the map's shapes");
            for (int i = 0; i < taken.Length; i++)
                if (taken[i])
                {
                    Assert.AreEqual(0, map.Shapes[i].Flags & (BayShape.GROUND | BayShape.HIDDEN), "shape " + i);
                    Assert.AreEqual(0, map.Shapes[i].Group, "shape " + i);
                }
        }

        [Test]
        public void TheBodyOfAThingIsOnNoWayNoLandingAndNoLoot()
        {
            BayMap map = BayMapTests.Map();
            int bodies = 0;
            foreach (BayShape b in map.Shapes)
            {
                if (!BayStands.IsBody(b))
                    continue;
                bodies++;
                string where = "body at " + b.Cx + ", " + b.Cz + AGAIN;
                float cos = MathF.Cos(b.Yaw), sin = MathF.Sin(b.Yaw), foot = b.Cy - b.Hy;
                float Off(float x, float z)
                {
                    float dx = x - b.Cx, dz = z - b.Cz, u = MathF.Max(MathF.Abs(dx * cos - dz * sin) - b.Hx, 0f), v = MathF.Max(MathF.Abs(dx * sin + dz * cos) - b.Hz, 0f);
                    return MathF.Sqrt(u * u + v * v);
                }
                foreach (BaySpot l in map.Landings)
                    Assert.Greater(Off(l.X, l.Z), 2.2f, where);
                foreach (BaySpot l in map.Loot)
                    if (MathF.Abs(l.Y - foot) < 2.4f)
                        Assert.Greater(Off(l.X, l.Z), .3f, where);
                for (int i = 0; i < map.Ways.Length; i++)
                    for (int k = map.WayFrom[i]; k < map.WayFrom[i + 1]; k++)
                    {
                        GVec3 p = map.Ways[i], q = map.Ways[map.WayTo[k]];
                        if (map.WayTo[k] < i || MathF.Min(MathF.Abs(p.x - b.Cx), MathF.Abs(q.x - b.Cx)) > 24f || MathF.Min(MathF.Abs(p.z - b.Cz), MathF.Abs(q.z - b.Cz)) > 24f)
                            continue;
                        int n = 1 + (int)(MathF.Max(MathF.Abs(q.x - p.x), MathF.Abs(q.z - p.z)) / .4f);
                        for (int e = 0; e <= n; e++)
                        {
                            float f = e / (float)n, y = p.y + (q.y - p.y) * f;
                            if (y > foot - 1.6f && y < b.Cy + b.Hy - .2f && Off(p.x + (q.x - p.x) * f, p.z + (q.z - p.z) * f) < .38f)
                                Assert.Fail(where + ", a way at height " + y);
                        }
                    }
            }
            Debug(bodies + " bodies");
        }

        /// The great pipes at the pumps are only drawn: what a player walks on and a bullet hits are the map's own four sloping boxes.
        [Test]
        public void ThePipesOverTheWallLieInTheirBodies()
        {
            BayMap map = BayMapTests.Map();
            BayShape[] boxes = map.Shapes.Where(b => b.Form == BayForm.Box && b.Solid && (b.Flags & BayShape.GROUND) == 0 && b.Hx > 4f && MathF.Abs(b.Pitch) > .25f
                && MathF.Abs(b.Hy - .65f) < .01f && MathF.Abs(b.Hz - .65f) < .01f).ToArray();
            Assert.AreEqual(4, boxes.Length);
            var lengths = new int[boxes.Length];
            foreach (BayStand s in Stands().All)
            {
                BayThing t = List().Things[s.Thing];
                if (!t.Name.StartsWith("pipe_"))
                    continue;
                float middle = s.Y + (t.Name == "pipe_low" ? 3.9f : 4.3f) * s.SizeY;       // (how long its legs are: LIFT in tools/map/bay/props/bay.py)
                Assert.Less(s.Y, Ground(map, s.X, s.Z) + .1f, t.Name + " at " + s.X + ", " + s.Z + ": its legs reach the ground" + AGAIN);
                float best = float.MaxValue;
                int at = -1;
                for (int i = 0; i < boxes.Length; i++)
                {
                    boxes[i].Axes(out GVec3 along, out _, out _);
                    float dx = s.X - boxes[i].Cx, dy = middle - boxes[i].Cy, dz = s.Z - boxes[i].Cz, u = dx * along.x + dy * along.y + dz * along.z;
                    dx -= along.x * u; dy -= along.y * u; dz -= along.z * u;
                    float off = MathF.Sqrt(dx * dx + dy * dy + dz * dz);
                    if (off < best && MathF.Abs(u) < boxes[i].Hx) { best = off; at = i; }
                }
                Assert.Less(best, .05f, t.Name + " at " + s.X + ", " + s.Z + AGAIN);
                lengths[at]++;
            }
            Assert.That(lengths, Is.All.GreaterThanOrEqualTo(2), "each of the four is a pipe");
        }

        static void Debug(string line) => TestContext.WriteLine(line);
    }
}
