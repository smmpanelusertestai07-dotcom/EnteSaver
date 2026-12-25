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
            Assert.AreEqual("MAIN MARKET", m.PlaceAt(3f, -20f));
            Assert.AreEqual("BOAT STEPS", m.PlaceAt(178f, 5f));
            Assert.AreEqual("", m.PlaceAt(50f, 50f));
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
                Assert.Greater(a.Position.y, .9f, "fell through at " + i);
            }
        }

        [Test]
        public void ARunLeadsFromALandingUpToTheRingRoadAndDownIntoAPlace()
        {
            MotionWorld w = Map().NewWorld();
            var s = Run(w, 0f, 1.4f, 193f, 0.0, 60 * 9);                      // north, from the southern boats
            Assert.Less(s.Position.z, 155f, "the way up from the boats is blocked at " + s.Position);
            Assert.AreEqual(8f, s.Position.y, .3f);
            s = Run(w, 84f, 8.05f, -148f, Math.PI, 60 * 5);                   // south, over the wall into BRICK FIELD
            Assert.Greater(s.Position.z, -124f, "the way into the place is blocked at " + s.Position);
            Assert.AreEqual(2f, s.Position.y, .3f);
        }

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
            Time(bay, 17.6f, 2.05f, 17.6f);
            double h = Time(hall, 0f, .1f, 0f), b = Math.Max(Time(bay, 17.6f, 2.05f, 17.6f), Time(bay, 100f, 8.05f, 148f));
            TestContext.WriteLine("400 steps: hall " + h.ToString("0.00") + " ms, bay " + b.ToString("0.00") + " ms");
            Assert.Less(b, h * 2.0 + .5);
        }
    }
}
