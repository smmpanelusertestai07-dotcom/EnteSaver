// The water of the big map by the clock: its steps, the order of the nine, what a wader feels, and that nobody can stay dry for ever.
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace WolfArena.Core.Rules.Bay.Tests
{
    public class BayWaterTests
    {
        static BayMap Map => BayMapTests.Map();

        [Test]
        public void TheRiverRisesInFourStepsAndTheEndTakesEverything()
        {
            Assert.AreEqual(0.75, BayWater.River(0), 1e-6);
            Assert.AreEqual(0.75, BayWater.River(104), 1e-6);
            Assert.AreEqual(3.5, BayWater.River(150), 1e-6);
            Assert.AreEqual(4.7, BayWater.River(195), 1e-6);
            Assert.AreEqual(7.4, BayWater.River(300), 1e-6);
            Assert.AreEqual(9.9, BayWater.River(400), 1e-6);
            Assert.AreEqual(14.0, BayWater.River(599), 1e-6);
            float highest = 0f;
            foreach (GVec3 w in Map.Ways)
                highest = Math.Max(highest, w.y);
            var water = new BayWater(Map, 1);
            for (int f = 0; f < 9; f++)
                Assert.Greater(water.LevelOf(f, 640), highest + BayWater.HIP, "somebody stays dry in place " + f);
            Assert.Greater(water.LevelOf(BayPlaces.CANALS, 640), highest + BayWater.HIP);
        }

        [Test]
        public void TheNineBreakInAnOrderOfTheSeedAndAnyOfThemIsLast()
        {
            var last = new int[9];
            for (ulong seed = 1; seed <= 900; seed++)
            {
                var w = new BayWater(Map, seed);
                Assert.AreEqual(9, new HashSet<int>(w.Order).Count);
                last[w.Order[8]]++;
                int a = w.Order[6], b = w.Order[7], c = w.Order[8];
                bool row = a / 3 == b / 3 && b / 3 == c / 3, column = a % 3 == b % 3 && b % 3 == c % 3;
                Assert.IsTrue(row || column, "the last three are no row and no column");
                Assert.AreEqual(1, Math.Abs(b / 3 - c / 3) + Math.Abs(b % 3 - c % 3), "the last two are no neighbours");
            }
            foreach (int n in last)
                Assert.That(n, Is.InRange(65, 140), string.Join(" ", last));
            Assert.AreEqual(new BayWater(Map, 7).Order, new BayWater(Map, 7).Order);
        }

        [Test]
        public void InAMatchOnThisPhoneTheFarSideGoesFirst()
        {
            int turned = 0;
            for (ulong seed = 1; seed <= 60; seed++)
            {
                int[] drawn = new BayWater(Map, seed).Order, order = BayWater.Fair(Map, seed).Order;
                CollectionAssert.AreEqual(drawn.Skip(6), order.Skip(6), "the last three are the draw's");
                CollectionAssert.AreEquivalent(drawn, order);
                bool row = order[6] / 3 == order[7] / 3;
                int line = row ? order[8] / 3 : order[8] % 3;
                if (line == 1)
                {
                    CollectionAssert.AreEqual(drawn, order);          // (both sides are as near)
                    continue;
                }
                turned++;
                foreach (int f in order.Take(3))
                    Assert.AreEqual(2 - line, row ? f / 3 : f % 3, "place " + f + " is next to the last ones and goes before those far away");
            }
            Assert.Greater(turned, 20);
        }

        [Test]
        public void APlaceIsToldThenBreaksThenFillsAndItsThingsGoOneAfterTheOther()
        {
            var w = new BayWater(Map, 3);
            int first = w.Order[0], later = w.Order[4];
            w.Set(134);
            Assert.IsFalse(w.Told(first));
            Assert.AreEqual(9, w.DryFields);
            w.Set(136);
            Assert.IsTrue(w.Told(first));
            Assert.IsFalse(w.Told(later));
            Assert.AreEqual(BayWater.DRY, w.Level(first));
            w.Set(190);
            Assert.IsTrue(w.Broken(first));
            Assert.AreEqual(3.7f, w.Level(first), 0.01f);
            Assert.AreEqual(7, w.DryFields);
            for (int g = 0; g < Map.Groups.Length; g++)
            {
                BayGroup b = Map.Groups[g];
                if (b.Kind == "none")
                    Assert.AreEqual(double.MaxValue, w.GoneAt(g));
                if (b.A != first && b.B != first)
                    continue;
                Assert.AreEqual(b.Kind == "gate" ? 180.0 : b.Kind == "bank1" ? 200.0 : 220.0, w.GoneAt(g), 1e-6, b.Kind);
                Assert.AreEqual(b.Kind == "gate", w.Gone(g));
            }
        }

        [Test]
        public void OnlyWhatIsToldIsKnown()
        {
            var w = new BayWater(Map, 5);
            int f = w.Order[2];                                                // (breaks at 255)
            Assert.AreEqual(999.0, w.KnownDry(f, 2f, 200));
            Assert.That(w.KnownDry(f, 2f, 215), Is.InRange(40.0, 45.0));
            Assert.Greater(w.KnownDry(f, 7.8f, 215), 60.0, "the keep stands longer than the floor");
            Assert.That(w.KnownDry(BayPlaces.RIVER, 1.35f, 60), Is.InRange(40.0, 60.0));
        }

        [Test]
        public void WhoIsToldTheOrderBitByBitHasTheSameWater()
        {
            var whole = new BayWater(Map, 9);
            var told = new BayWater(Map, new int[0]);
            for (double t = 0; t < 560; t += 5)
            {
                var so = new int[9];
                for (int i = 0; i < 9; i++)
                    so[i] = t >= BayWater.BREAKS[i] - BayWater.WARN ? whole.Order[i] : -1;
                told.Tell(so);
                whole.Set(t);
                told.Set(t);
                for (int r = 0; r < 11; r++)
                    Assert.AreEqual(whole.Level(r), told.Level(r), "region " + r + " at " + t);
                for (int f = 0; f < 9; f++)
                    Assert.AreEqual(whole.Told(f), told.Told(f));
                for (int g = 0; g < Map.Groups.Length; g++)
                    Assert.AreEqual(whole.Gone(g), told.Gone(g), Map.Groups[g].Kind + " at " + t);
            }
        }

        [Test]
        public void EveryPointLiesInOneRegion()
        {
            var w = new BayWater(Map, 1);
            for (int f = 0; f < 9; f++)
            {
                BayPlace p = BayPlaces.Of(Map, f);
                Assert.AreEqual(f, w.Region(p.X, p.Z), p.Name);
                GVec2 g = BayPlaces.Gate(Map, f);
                Assert.AreNotEqual(f, w.Region(g.x + (g.x - p.X) * 0.05f, g.y + (g.y - p.Z) * 0.05f), "outside the gate of " + p.Name);
            }
            foreach (BaySpot l in Map.Landings)
                Assert.AreEqual(BayPlaces.RIVER, w.Region(l.X, l.Z));
            BayPlace a = BayPlaces.Of(Map, 0), b = BayPlaces.Of(Map, 1);
            Assert.AreEqual(BayPlaces.CANALS, w.Region((a.X + b.X) / 2f, (a.Z + b.Z) / 2f));
            foreach (BaySpot l in Map.Landings)
                Assert.AreEqual(0.0, w.Depth(new GVec3(l.X, l.Y, l.Z)), "the boats' beach is wet at the start");
            int wet = 0;
            foreach (GVec3 p in Map.Ways)
                wet += w.Depth(p) > BayWater.HIP ? 1 : 0;
            Assert.AreEqual(0, wet, "way points in deep water at the start");
        }

        [Test]
        public void DeepWaterSlowsAtOnceAndCostsOnlyWhoStays()
        {
            Assert.AreEqual(1.0, BayWater.Wade(0.4, out bool sprint));
            Assert.IsTrue(sprint);
            Assert.AreEqual(0.7, BayWater.Wade(1.2, out sprint));
            Assert.IsFalse(sprint);
            Assert.AreEqual(0.4, BayWater.Wade(2.0, out _));
            double wet = 0, hp = 200, t = 0;
            for (; t < 8 && hp > 0; t += 1 / 60.0)
                hp -= BayWater.Cost(ref wet, 2.0, 1 / 60.0) / 60.0;
            Assert.That(hp, Is.InRange(170, 178), "eight seconds, a canal's width");
            for (; hp > 0; t += 1 / 60.0)
                hp -= BayWater.Cost(ref wet, 2.0, 1 / 60.0) / 60.0;
            Assert.That(t, Is.InRange(18.0, 24.0), "who stays in it is out after");
            for (int i = 0; i < 60; i++)
                BayWater.Cost(ref wet, 0.3, 0.2);
            Assert.AreEqual(0.0, wet);
        }
    }
}
