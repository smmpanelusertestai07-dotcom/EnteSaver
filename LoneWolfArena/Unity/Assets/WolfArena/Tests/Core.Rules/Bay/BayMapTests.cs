// The big map's file, its boxes by cells and a body's step in it.
using System;
using System.Diagnostics;
using System.IO;
using NUnit.Framework;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Core.Rules.Bay.Tests
{
    public class BayMapTests
    {
        static BayMap map;

        internal static BayMap Map()
        {
            if (map != null)
                return map;
            string dir = Directory.GetCurrentDirectory();
            while (dir != null && !Directory.Exists(Path.Combine(dir, "Goldens")))
                dir = Path.GetDirectoryName(dir);
            return map = new BayMap(File.ReadAllBytes(Path.Combine(dir, "Assets/WolfArena/Resources/Art/map/bay/bay.bytes")));
        }

        static FighterMotionState Run(MotionWorld world, float x, float y, float z, double yaw, int ticks)
        {
            var s = FighterMotion.Spawn(new GVec3(x, y, z), yaw, world);
            for (int i = 0; i < ticks; i++)
            {
                s.MoveDir = new GVec2(0f, 1f);
                FighterMotion.SetSprint(ref s, true, false);
                s = FighterMotion.Step(s, world);
            }
            return s;
        }

        [Test]
        public void TheFileHoldsNinePlacesTwentyLandingsAndHousesToEnter()
        {
            BayMap m = Map();
            Assert.AreEqual(9, Array.FindAll(m.Places, p => p.Field >= 0).Length);
            Assert.AreEqual(8, Array.FindAll(m.Places, p => p.Field < 0).Length);
            Assert.AreEqual(20, m.Landings.Length);
            Assert.GreaterOrEqual(m.Houses.Length, 80);
            Assert.GreaterOrEqual(m.Loot.Length, 200);
            foreach (BayPlace p in m.Places)
                Assert.AreEqual(p.Name, m.PlaceAt(p.X, p.Z));
            Assert.AreEqual("", m.PlaceAt(56f, -58f), "the crossing of two canals");
        }

        [Test]
        public void EachPlaceIsAFourSidedGroundOfItsOwnAndKnowsWhatLiesInIt()
        {
            BayMap m = Map();
            foreach (BayPlace p in m.Places)
            {
                if (p.Field < 0)
                {
                    Assert.AreEqual(0, p.Corners.Length);
                    Assert.AreEqual(-1, m.FieldAt(p.X, p.Z), p.Name);
                    continue;
                }
                Assert.AreEqual(4, p.Corners.Length);
                double area = 0, round = 0;
                for (int i = 0; i < 4; i++)
                {
                    GVec2 a = p.Corners[(i + 3) & 3], b = p.Corners[i], c = p.Corners[(i + 1) & 3];
                    double ax = a.x - b.x, ay = a.y - b.y, cx = c.x - b.x, cy = c.y - b.y, la = Math.Sqrt(ax * ax + ay * ay), lc = Math.Sqrt(cx * cx + cy * cy);
                    double angle = Math.Acos((ax * cx + ay * cy) / (la * lc)) * 180.0 / Math.PI;
                    Assert.That(angle, Is.InRange(69.5, 112.0), p.Name + ", corner " + i);
                    Assert.Greater(ay * cx - ax * cy, 0.0, "the corners run with the clock");
                    area += (b.x * c.y - c.x * b.y) / 2.0;
                    round += lc;
                }
                Assert.That(area - 12.2 * round + 4.0 * 12.2 * 12.2, Is.InRange(2900.0, 4400.0), "the floor of " + p.Name);
                Assert.AreEqual(p.Field, m.FieldAt(p.X, p.Z), p.Name);
                float ox = MathF.Sin(p.GateYaw), oz = MathF.Cos(p.GateYaw);
                Assert.AreEqual(p.Field, m.FieldAt(p.GateX - ox, p.GateZ - oz), p.Name + ", inside its gate");
                Assert.AreEqual(-1, m.FieldAt(p.GateX + ox, p.GateZ + oz), p.Name + ", outside its gate");
            }
            foreach (BaySpot l in m.Landings)
                Assert.AreEqual(-1, m.FieldAt(l.X, l.Z));
        }

        [Test]
        public void NoCanalRunsStraightThroughTheTown()
        {
            BayPlace[] p = Array.FindAll(Map().Places, q => q.Field >= 0);
            for (int row = 0; row < 2; row++)                                  // the foot of a place and of its neighbour, on both sides of the middle
                for (int side = 0; side < 2; side++)
                {
                    float outer = p[row * 3 + side * 2].Corners[side == 0 ? 2 : 3].y, middle = p[row * 3 + 1].Corners[side == 0 ? 3 : 2].y;
                    Assert.Greater(Math.Abs(outer - middle), 11f, p[row * 3 + 1].Name + (side == 0 ? ", west" : ", east"));
                }
            for (int i = 0; i < 9; i++)
            {
                GVec2 a = p[i].Corners[0], b = p[i].Corners[1], c = p[i].Corners[3];
                Assert.Greater(Math.Abs(b.y - a.y) + Math.Abs(c.x - a.x), 8f, p[i].Name + " lies straight on the grid");
            }
        }

        [Test]
        public void FromEveryLandingOneIsOnTheNearestHillInAboutTwentySeconds()
        {
            BayMap m = Map();
            var line = new System.Text.StringBuilder();
            int odd = 0;
            foreach (BaySpot l in m.Landings)
            {
                var way = new double[m.Ways.Length];
                Array.Fill(way, double.MaxValue);
                int start = 0;
                double D(GVec3 a, float x, float y, float z) => Math.Sqrt((a.x - x) * (a.x - x) + (a.y - y) * (a.y - y) + (a.z - z) * (a.z - z));
                for (int i = 0; i < m.Ways.Length; i++)
                    if (D(m.Ways[i], l.X, l.Y, l.Z) < D(m.Ways[start], l.X, l.Y, l.Z))
                        start = i;
                Assert.Less(D(m.Ways[start], l.X, l.Y, l.Z), 1.5);
                var open = new System.Collections.Generic.SortedSet<(double, int)> { (0.0, start) };
                way[start] = 0;
                double best = double.MaxValue;
                while (open.Count > 0 && best == double.MaxValue)
                {
                    (double d, int i) = open.Min;
                    open.Remove((d, i));
                    if (Math.Abs(m.Ways[i].y - 7.8f) < .06f && m.FieldAt(m.Ways[i].x, m.Ways[i].z) >= 0)
                        best = d;
                    for (int k = m.WayFrom[i]; k < m.WayFrom[i + 1]; k++)
                    {
                        int j = m.WayTo[k];
                        double e = d + D(m.Ways[i], m.Ways[j].x, m.Ways[j].y, m.Ways[j].z);
                        if (e < way[j])
                        {
                            open.Remove((way[j], j));
                            open.Add((way[j] = e, j));
                        }
                    }
                }
                double seconds = best / FighterMotion.SPRINT_SPEED;
                line.Append((int)l.X).Append('/').Append((int)l.Z).Append(": ").Append(seconds.ToString("0.0")).Append("  ");
                if (seconds < 14.0 || seconds > 25.0)
                    odd++;
            }
            TestContext.WriteLine("seconds from the boats to the nearest hill: " + line);
            Assert.AreEqual(0, odd, line.ToString());
        }

        [Test]
        public void EveryHillHasTheSameRoomOnItsTop()
        {
            BayMap m = Map();
            var room = new double[9];
            for (float x = -160f; x < 160f; x += .5f)
                for (float z = -160f; z < 160f; z += .5f)
                {
                    int f = m.FieldAt(x, z);
                    if (f >= 0 && Math.Abs(Ground(m, x, z) - 7.8f) < .04f)
                        room[f] += .25;
                }
            TestContext.WriteLine("m2 on the hills: " + string.Join(" ", Array.ConvertAll(room, r => r.ToString("0"))));
            for (int i = 0; i < 9; i++)
                Assert.That(room[i], Is.InRange(236.0, 275.0), "place " + i);
        }

        static BayShape[] ground;

        /// <summary>The height of the bare ground (no house, wall or crate) at a point.</summary>
        static float Ground(BayMap m, float x, float z)
        {
            ground ??= Array.FindAll(m.Shapes, s => (s.Flags & BayShape.GROUND) != 0 && s.Pitch == 0f && s.Cy + s.Hy > 7f);
            float top = 0f;
            foreach (BayShape s in ground)
            {
                float dx = x - s.Cx, dz = z - s.Cz, c = MathF.Cos(s.Yaw), n = MathF.Sin(s.Yaw);
                if (Math.Abs(dx * c - dz * n) < s.Hx && Math.Abs(dx * n + dz * c) < s.Hz)
                    top = Math.Max(top, s.Cy + s.Hy);
            }
            return top;
        }

        /// <summary>The shore is many pieces of land side by side, and between two of them there is no slit: nowhere does the ground fall by more
        /// than a metre and stand as high as before two steps farther.</summary>
        [Test]
        public void TheShoreIsOnePieceOfLand()
        {
            const float CELL = 0.2f, SHORE = 150f;
            const int N = (int)(2f * BayMap.HALF / CELL), ACROSS = 4;
            var top = new float[N * N];
            Array.Fill(top, -9f);
            foreach (BayShape g in Map().Shapes)
            {
                if ((g.Flags & (BayShape.GROUND | BayShape.SOLID)) != (BayShape.GROUND | BayShape.SOLID))
                    continue;
                float cos = MathF.Cos(g.Yaw), sin = MathF.Sin(g.Yaw), lean = MathF.Cos(g.Pitch), rise = MathF.Tan(g.Pitch), r = g.Hx * lean * Math.Abs(cos) + g.Hz * Math.Abs(sin),
                    s = g.Hx * lean * Math.Abs(sin) + g.Hz * Math.Abs(cos);
                if (Math.Abs(g.Cx) + r < SHORE && Math.Abs(g.Cz) + s < SHORE)
                    continue;
                int x0 = Cell(g.Cx - r), x1 = Cell(g.Cx + r), z1 = Cell(g.Cz + s);
                for (int j = Cell(g.Cz - s); j <= z1; j++)
                    for (int i = x0; i <= x1; i++)
                    {
                        float dx = (i + 0.5f) * CELL - BayMap.HALF - g.Cx, dz = (j + 0.5f) * CELL - BayMap.HALF - g.Cz, u = dx * cos - dz * sin, v = dx * sin + dz * cos;
                        if (Math.Abs(u) <= g.Hx * lean && Math.Abs(v) <= g.Hz)
                            top[j * N + i] = Math.Max(top[j * N + i], g.Cy + g.Hy * lean + u * rise);
                    }
            }
            for (int j = ACROSS; j < N - ACROSS; j++)
                for (int i = ACROSS; i < N - ACROSS; i++)
                {
                    float x = (i + 0.5f) * CELL - BayMap.HALF, z = (j + 0.5f) * CELL - BayMap.HALF, y = top[j * N + i];
                    if (y > 3.6f || Math.Max(Math.Abs(x), Math.Abs(z)) < SHORE)
                        continue;
                    foreach (int step in new[] { 1, N, N + 1, N - 1 })
                        for (int k = 1; k <= ACROSS; k++)
                        {
                            float a = top[j * N + i - k * step], b = top[j * N + i + k * step];
                            Assert.IsFalse(Math.Min(a, b) > 4.6f && Math.Min(a, b) < 4.9f && Math.Max(a, b) < 5.5f, "a slit in the shore at " + x + ", " + z + ": " + y + " between " + a + " and " + b);
                        }
                }

            static int Cell(float at) => Math.Clamp((int)((at + BayMap.HALF) / CELL), 0, N - 1);
        }

        [Test]
        public void EveryPointOfTheWaysIsReachedFromTheFirst()
        {
            BayMap m = Map();
            var seen = new bool[m.Ways.Length];
            var todo = new System.Collections.Generic.Stack<int>();
            todo.Push(0);
            seen[0] = true;
            int n = 1;
            while (todo.Count > 0)
            {
                int i = todo.Pop();
                for (int k = m.WayFrom[i]; k < m.WayFrom[i + 1]; k++)
                    if (!seen[m.WayTo[k]])
                    {
                        seen[m.WayTo[k]] = true;
                        n++;
                        todo.Push(m.WayTo[k]);
                    }
            }
            Assert.AreEqual(m.Ways.Length, n);
        }

        [Test]
        public void NobodyStandsInsideAThingHeSees()
        {
            BayMap m = Map();
            var at = new System.Collections.Generic.List<GVec3>(m.Ways);
            foreach (BaySpot l in m.Landings)
                at.Add(new GVec3(l.X, l.Y, l.Z));
            foreach (BaySpot l in m.Loot)
                at.Add(new GVec3(l.X, l.Y, l.Z));
            foreach (BayHouse h in m.Houses)
                at.Add(new GVec3(h.X, h.Y, h.Z));
            int inside = 0;
            string first = "";
            foreach (BayShape b in m.Shapes)
            {
                if (b.Solid || b.Form != BayForm.Box || (b.Flags & (BayShape.LEAF | BayShape.HIDDEN)) != 0)
                    continue;                                                 // (a solid one keeps him out, leaves he walks through)
                b.Axes(out GVec3 x, out GVec3 y, out GVec3 z);
                foreach (GVec3 p in at)
                {
                    float dx = p.x - b.Cx, dy = p.y + .25f - b.Cy, dz = p.z - b.Cz;      // his shin
                    if (Math.Abs(dx * x.x + dy * x.y + dz * x.z) >= b.Hx || Math.Abs(dx * y.x + dy * y.y + dz * y.z) >= b.Hy
                        || Math.Abs(dx * z.x + dy * z.y + dz * z.z) >= b.Hz)
                        continue;
                    if (inside++ == 0)
                        first = "at " + p.x + ", " + p.y + ", " + p.z + " in a box of " + 2f * b.Hx + " x " + 2f * b.Hy + " x " + 2f * b.Hz + " m";
                    break;
                }
            }
            Assert.AreEqual(0, inside, "things one wades through, the first " + first);
        }

        [Test]
        public void TheCellsGiveTheSameStepsAsAskingEveryBox()
        {
            BayMap m = Map();
            MotionWorld with = m.NewWorld(), without = m.NewWorld(null, false);
            for (int i = 0; i < 40; i++)
            {
                BaySpot l = i < 20 ? m.Landings[i] : m.Loot[(i - 20) * 11];
                var a = Run(with, l.X, l.Y + .05f, l.Z, i * .7, 90);
                var b = Run(without, l.X, l.Y + .05f, l.Z, i * .7, 90);
                Assert.AreEqual(b.Position, a.Position, "way " + i);
                Assert.Greater(a.Position.y, -.1f, "fell through at " + i);
            }
        }

        [Test]
        public void ARunLeadsFromALandingUpToTheRingRoadAndDownIntoAPlace()
        {
            BayMap m = Map();
            MotionWorld w = m.NewWorld();
            System.Text.StringBuilder blocked = new(), line = new();
            foreach (BaySpot l in m.Landings)                                 // straight on from the boat: the stairs, the road, the wall, and down behind it
            {
                var s = Run(w, l.X, l.Y + .05f, l.Z, l.Yaw + Math.PI, 1);
                float high = 0f;
                int i = 0;
                for (; i < 60 * 16 && !(high > 9.8f && s.Position.y < 7f && m.FieldAt(s.Position.x, s.Position.z) >= 0); i++)
                {
                    s = FighterMotion.Step(s, w);
                    high = Math.Max(high, s.Position.y);
                }
                line.Append(m.PlaceAt(s.Position.x, s.Position.z)).Append(' ').Append((i / 60f).ToString("0.0")).Append(" s, ");
                if (i == 60 * 16)
                    blocked.Append(l.X).Append(", ").Append(l.Z).Append(" ends at ").Append(s.Position.x).Append(", ").Append(s.Position.y).Append(", ").Append(s.Position.z).Append(", at most ").Append(high).Append(" high; ");
            }
            TestContext.WriteLine(line);
            Assert.AreEqual("", blocked.ToString(), "the straight ways from the boats");
            var over = Run(w, KILN_ROAD.x, 8.05f, KILN_ROAD.y, KILN_YAW, 60 * 5);     // over the wall into BRICK FIELD
            Assert.AreEqual("BRICK FIELD", m.PlaceAt(over.Position.x, over.Position.z));
            Assert.AreEqual(2f, over.Position.y, .3f, "the way into the place is blocked at " + over.Position.x + ", " + over.Position.z);
        }

        [Test]
        public void WhereTheRiverStopsHimAManSeesWhy()
        {
            BayMap m = Map();
            MotionWorld w = m.NewWorld();
            foreach (BaySpot l in m.Landings)                                 // from the boat out into the river, until he goes no farther
            {
                var s = Run(w, l.X, l.Y + .05f, l.Z, l.Yaw, 1);
                float End() => Math.Max(Math.Abs(s.Position.x), Math.Abs(s.Position.z));
                for (int i = 0; i < 60 * 9 && End() < BayMap.HALF - 1.2f; i++)
                    s = FighterMotion.Step(s, w);
                float x = s.Position.x, z = s.Position.z;
                Assert.GreaterOrEqual(End(), BayMap.HALF - 1.2f, "something else stops him at " + x + ", " + z);
                Assert.IsTrue(Array.Exists(m.Shapes, q => q.Form == BayForm.Sign && q.Cy > 2f && Math.Abs(q.Cx - x) + Math.Abs(q.Cz - z) < 9f), "no board tells why at " + x + ", " + z);
                GVec3 was = s.Position;
                for (int i = 0; i < 60; i++)
                {
                    was = s.Position;
                    s = FighterMotion.Step(s, w);
                }
                float dx = s.Position.x - was.x, dz = s.Position.z - was.z;
                double goes = MathF.Sqrt(dx * dx + dz * dz) / FighterMotion.Dt, shown = MathF.Sqrt(s.Velocity.x * s.Velocity.x + s.Velocity.z * s.Velocity.z);
                Assert.Less(shown - goes, 0.2, "his legs run on the spot at " + s.Position.x + ", " + s.Position.z);
            }
            for (float a = -BayMap.HALF + 1f; a < BayMap.HALF; a += 1f)        // and all along the edge stand stakes with ropes
                foreach (var (x, z) in new[] { (a, -BayMap.HALF), (a, BayMap.HALF), (-BayMap.HALF, a), (BayMap.HALF, a) })
                    Assert.IsTrue(Array.Exists(m.Shapes, q => q.Form == BayForm.Post && (q.Flags & BayShape.SOLID) == 0 && Math.Abs(q.Cx - x) + Math.Abs(q.Cz - z) < 4.6f), "nothing to see at the edge at " + x + ", " + z);
        }

        [Test]
        public void EachPlaceIsLitHasBirdsOverItAndTellsHowHighTheWaterStood()
        {
            BayMap m = Map();
            for (int n = 0; n < 9; n++)
            {
                BayPlace p = m.Places[n];
                int lamps = 0, birds = 0;
                foreach (BayShape s in m.Shapes)
                    if (m.FieldAt(s.Cx, s.Cz) == p.Field)
                    {
                        lamps += (s.Flags & BayShape.LAMP) != 0 ? 1 : 0;
                        birds += s.Form == BayForm.Birds ? 1 : 0;
                    }
                TestContext.WriteLine(p.Name + ": " + lamps + " lamps");
                Assert.GreaterOrEqual(lamps, 12, p.Name + " lies in the dark");
                Assert.AreEqual(1, birds, p.Name);
            }
            int smoke = 0;
            foreach (BayShape s in m.Shapes)
            {
                smoke += s.Form == BayForm.Smoke ? 1 : 0;
                if (s.Form >= BayForm.Smoke || (s.Flags & BayShape.LAMP) != 0)
                    Assert.AreEqual(0, s.Flags & BayShape.SOLID, "a lamp, a bird and smoke stop nobody");
            }
            Assert.GreaterOrEqual(smoke, 5);
        }

        [Test]
        public void FromEveryLandingTheStairsAndWhatRisesBehindThemStayInSight()
        {
            BayMap m = Map();
            foreach (BaySpot l in m.Landings)
            {
                double sx = Math.Sin(l.Yaw), sz = Math.Cos(l.Yaw);
                foreach (BayShape s in m.Shapes)
                    if (s.Form == BayForm.Tree || s.Form == BayForm.Palm)
                    {
                        double x = s.Cx - l.X, z = s.Cz - l.Z, far = x * sx + z * sz, aside = Math.Abs(x * sz - z * sx);
                        Assert.IsFalse(far > 0.0 && far < 60.0 && aside < 2.3 + far * .07, "a tree stands before the stairs of the landing at " + l.X + ", " + l.Z);
                    }
            }
        }

        [Test]
        public void TheCanalWallsKnowTheirWaterAndTheHousesWallsTheirRoof()
        {
            BayMap m = Map();
            int slime = 0, under = 0;
            foreach (BayShape s in m.Shapes)
            {
                if ((s.Flags & BayShape.SLIME) != 0)
                {
                    slime++;
                    Assert.IsTrue((s.Flags & BayShape.GROUND) != 0 && s.Cy - s.Hy < 5f && s.Cy + s.Hy > 5f, "only the ground's walls stand in a canal");
                }
                if ((s.Flags & BayShape.EAVE) == 0)
                    continue;
                under++;
                Assert.IsTrue(s.Solid && s.Form == BayForm.Box);
                Assert.IsTrue(Array.Exists(m.Houses, h => Math.Abs(h.X - s.Cx) < 12f && Math.Abs(h.Z - s.Cz) < 12f), "a wall without a house at " + s.Cx + ", " + s.Cz);
            }
            Assert.GreaterOrEqual(slime, 40);
            Assert.GreaterOrEqual(under, m.Houses.Length * 4);
        }

        [Test]
        public void ASideThatIsNotDrawnStandsInsideOrAgainstAnotherBox()
        {
            BayMap m = Map();
            var boxes = Array.FindAll(m.Shapes, s => s.Form == BayForm.Box && (s.Flags & BayShape.HIDDEN) == 0);
            int left = 0;
            foreach (BayShape s in boxes)
            {
                if (s.Hides == 0)
                    continue;
                s.Axes(out var x, out var y, out var z);
                for (int side = 0; side < 6; side++)
                {
                    if ((s.Hides >> side & 1) == 0)
                        continue;
                    left++;
                    GVec3 way = side < 2 ? z : side < 4 ? x : y;
                    float far = (side < 2 ? s.Hz : side < 4 ? s.Hx : s.Hy) + 0.015f, sign = side == 1 || side == 3 || side == 4 ? 1f : -1f;
                    var at = new GVec3(s.Cx + way.x * far * sign, s.Cy + way.y * far * sign, s.Cz + way.z * far * sign);
                    Assert.IsTrue(Array.Exists(boxes, o => Holds(o, at)), "a side one can see is not drawn: " + at.x + ", " + at.y + ", " + at.z);
                }
            }
            TestContext.WriteLine(left + " sides of " + 6 * boxes.Length + " are not drawn");
            Assert.Greater(left, 6000);
        }

        static bool Holds(in BayShape s, GVec3 at)
        {
            float dx = at.x - s.Cx, dy = at.y - s.Cy, dz = at.z - s.Cz;
            if (dx * dx + dy * dy + dz * dz > s.Hx * s.Hx + s.Hy * s.Hy + s.Hz * s.Hz + 0.1f)
                return false;
            s.Axes(out var x, out var y, out var z);
            return Math.Abs(dx * x.x + dy * x.y + dz * x.z) < s.Hx + 0.003f && Math.Abs(dx * y.x + dy * y.y + dz * y.z) < s.Hy + 0.003f && Math.Abs(dx * z.x + dy * z.y + dz * z.z) < s.Hz + 0.003f;
        }

        const int STAIRS = 16;                                   // the grain of stone stairs

        [Test]
        public void StoneStairsLieOpenAndLeadOutOfEveryCanal()
        {
            BayMap m = Map();
            MotionWorld w = m.NewWorld();
            var solid = Array.FindAll(m.Shapes, s => s.Form == BayForm.Box && (s.Flags & (BayShape.SOLID | BayShape.HIDDEN)) == BayShape.SOLID);
            var wrong = new System.Text.StringBuilder();
            int river = 0, canal = 0;
            foreach (BayShape s in solid)
            {
                if (s.Layer != STAIRS)
                    continue;
                s.Axes(out var x, out var y, out var z);
                if (Math.Abs(s.Hz - 1.6f) < 0.01f)                 // up from a pier, up to the ring road: no earth and no grass of the bank lies on them
                {
                    river++;
                    for (float a = -0.8f; a < 0.96f; a += 0.25f)
                        for (float b = -0.9f; b < 1f; b += 0.45f)
                        {
                            var at = new GVec3(s.Cx + x.x * s.Hx * a + y.x * s.Hy + z.x * s.Hz * b, s.Cy + x.y * s.Hx * a + y.y * s.Hy + 0.012f, s.Cz + x.z * s.Hx * a + y.z * s.Hy + z.z * s.Hz * b);
                            bool foot = at.y < 1.75f || at.y > 4.4f && at.y < 5.05f;       // (its first step comes out of the ground)
                            if (!foot && Array.Exists(solid, o => (o.Layer == 6 || o.Layer == 7) && Holds(o, at)))
                                wrong.Append("under the ground at ").Append(at.x).Append(", ").Append(at.z).Append("; ");
                        }
                }
                else if (Math.Abs(s.Hz - 1f) < 0.01f)              // out of a canal: whoever stands in the water walks up to the path
                {
                    canal++;
                    float up = x.y > 0f ? 1f : -1f, dx = x.x * up, dz = x.z * up, far = s.Hx + 0.8f;
                    var man = Run(w, s.Cx - dx * far, 4.45f, s.Cz - dz * far, Math.Atan2(-dx, -dz), 30);
                    for (int i = 0; i < 150 && man.Position.y < 7.9f; i++)
                        man = FighterMotion.Step(man, w);
                    if (man.Position.y < 7.9f)
                        wrong.Append("nobody gets out at ").Append(s.Cx).Append(", ").Append(s.Cz).Append(" (").Append(man.Position.y).Append("); ");
                }
            }
            Assert.AreEqual("", wrong.ToString());
            Assert.GreaterOrEqual(river, 40);
            Assert.GreaterOrEqual(canal, 22, "two a canal, and at most two sides without room for one");
        }

        static readonly GVec2 KILN_ROAD = new GVec2(125.58f, -144.05f);        // on the ring road before the eastern of the two ways into BRICK FIELD
        const double KILN_YAW = Math.PI - 0.2526;

        [Test]
        public void AStepInTheBayCostsNoMoreThanTwiceTheHalls()
        {
            double Time(MotionWorld w, float x, float y, float z)
            {
                double best = double.MaxValue;
                for (int k = 0; k < 7; k++)
                {
                    var t = Stopwatch.StartNew();
                    Run(w, x, y, z, .3 + k, 400);
                    best = Math.Min(best, t.Elapsed.TotalMilliseconds);
                }
                return best;
            }
            MotionWorld hall = MapWorld.Build(), bay = Map().NewWorld();
            Time(hall, 0f, .1f, 0f);
            Time(bay, 30f, 2.05f, -14f);
            double h = Time(hall, 0f, .1f, 0f), b = Math.Max(Time(bay, 30f, 2.05f, -14f), Time(bay, 156f, 8.05f, 6f));
            TestContext.WriteLine("400 steps: hall " + h.ToString("0.00") + " ms, bay " + b.ToString("0.00") + " ms");
            Assert.Less(b, h * 2.0 + .5);
        }
    }
}
