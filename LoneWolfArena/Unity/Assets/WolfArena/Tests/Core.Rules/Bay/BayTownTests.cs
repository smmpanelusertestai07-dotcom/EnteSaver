// The match on the big map played by numbers alone: the ways, what lies on the ground, and whole matches of twenty to their end.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using NUnit.Framework;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Core.Rules.Bay.Tests
{
    public class BayTownTests
    {
        static BayMap Map => BayMapTests.Map();

        /// <summary>A body of numbers: HP and things, no scene.</summary>
        sealed class Numbers : IBayBody
        {
            readonly BayTown town;
            public double Rounds;                                                 // magazines left
            public double Water;
            public static readonly List<double> Hits = new List<double>();        // when a man hit a man
            public Numbers(BayTown town) => this.town = town;
            public void Read(BayMan m)
            {
                m.Fed = Rounds > 0.0;
                m.Full = Rounds >= 5.0;
            }
            public void Hurt(BayMan m, double amount, BayMan by, bool head)
            {
                m.Hp -= by != null ? amount * BayLoot.Armour(m, head) : amount;
                if (by == null)
                    Water += amount;
                else if (by.Body is Numbers n)
                {
                    n.Rounds -= 0.045;
                    Hits.Add(town.Clock);
                }
                if (m.Hp <= 0.0)
                    town.Fall(m, by, by == null ? "zone" : "");
            }
            public void Take(BayMan m, int i)
            {
                BayItem t = town.Loot.Things[i];
                town.Loot.Gone(i);
                switch (t.Kind)
                {
                    case BayKind.Gun:
                        Rounds += 2.0;
                        if (m.GunA == "") m.GunA = t.Gun;
                        else if (m.GunB == "") m.GunB = t.Gun;
                        else if (BayLoot.GunWorth(m.GunA) < BayLoot.GunWorth(m.GunB)) m.GunA = t.Gun;
                        else m.GunB = t.Gun;
                        break;
                    case BayKind.Rounds: Rounds += 2.0; break;
                    case BayKind.Medkit: m.Medkits += t.Count; break;
                    case BayKind.Vest: m.Vest = t.Level; break;
                    case BayKind.Helmet: m.Helmet = t.Level; break;
                    case BayKind.Wall: m.Walls += t.Count; break;
                    default: m.Grenades += t.Count; break;
                }
            }
            public void Clip(BayMan m) => Rounds += 1.0;
            public void Heal(BayMan m)
            {
                m.Medkits--;
                m.Hp = Math.Min(200.0, m.Hp + FighterRules.HEAL_AMOUNT);
            }
        }

        internal static IBayBody New(BayTown town) => new Numbers(town);

        internal static BayTown Play(ulong seed, int level, int yours, out double ms, List<string> log = null, MotionWorld walls = null)
        {
            var town = new BayTown(Map, seed, null, walls);
            if (walls != null)
                town.Clear = (a, b) => !walls.RayHits(a, b, MotionWorld.LayerWorld);
            town.Land();
            foreach (BayMan m in town.Men)
            {
                m.Body = new Numbers(town);
                m.Level = m.Index == 0 ? yours : level;
                m.Beginner = m.Index == 0 && level == 0;
            }
            if (log != null)
                town.Out += (m, by, cause) => log.Add(town.Clock.ToString("0") + "s #" + m.Place + " " + m.Index + (by != null ? " by " + by.Index : " " + cause) + " in " + town.Map.PlaceAt(m.At.x, m.At.z));
            var t = Stopwatch.StartNew();
            int n = 0;
            for (; town.Winner == null && n < 60 * 700; n++)
                town.Step(1 / 60.0);
            ms = t.Elapsed.TotalMilliseconds / n;
            return town;
        }

        [Test]
        public void AWayLeadsFromEachLandingToEachPlaceAndRoundWhatIsGone()
        {
            var water = new BayWater(Map, 2);
            var ways = new BayWays(Map, water, Map.NewWorld());
            var path = new int[200];
            int on = 0, most = 0;
            foreach (int g in ways.Stands)
                on += g > 0 ? 1 : 0;
            Assert.Greater(on, 20, "no point stands on a bridge or bank");
            foreach (BaySpot l in Map.Landings)
                for (int f = 0; f < 9; f++)
                {
                    BayPlace p = BayPlaces.Of(Map, f);
                    int a = ways.Nearest(new GVec3(l.X, l.Y, l.Z), water), b = ways.Nearest(new GVec3(p.X, 7.8f, p.Z), water);
                    int n = ways.Find(a, b, water, path);
                    Assert.Greater(n, 3, "no way to " + p.Name);
                    Assert.AreEqual(a, path[0]);
                    Assert.AreEqual(b, path[n - 1]);
                    for (int i = 1; i < n; i++)
                        Assert.IsTrue(ways.Joined(path[i - 1], path[i]), "no way from " + path[i - 1] + " to " + path[i]);
                    most = Math.Max(most, ways.Looked);
                }
            water.Set(300);
            for (int i = 0; i < Map.Ways.Length; i++)
                if (ways.Stands[i] > 0 && water.Gone(ways.Stands[i]))
                    Assert.IsFalse(ways.Open(i, water));
            TestContext.WriteLine("most points looked at " + most + ", points on what goes " + on);
        }

        [Test]
        public void NoWayLeadsOverABridgeThatIsGoneBeforeOneIsThere()
        {
            var rng = new Pcg32();
            var path = new int[200];
            int found = 0, over = 0;
            for (ulong seed = 1; seed <= 5; seed++)
            {
                var water = BayWater.Fair(Map, seed);
                var ways = new BayWays(Map, water, Map.NewWorld());
                rng.Seed = seed;
                for (int t = 130; t < 440; t += 9)
                {
                    water.Set(t);
                    for (int k = 0; k < 6; k++)
                    {
                        int n = ways.Find((int)(rng.Randi() % (uint)Map.Ways.Length), (int)(rng.Randi() % (uint)Map.Ways.Length), water, path);
                        found += n > 0 ? 1 : 0;
                        double far = 0.0;
                        for (int i = 1; i < n; i++)
                        {
                            far += Map.Ways[path[i]].DistanceTo(Map.Ways[path[i - 1]]);
                            int g = ways.Stands[path[i]];
                            if (g == 0)
                                continue;
                            over++;
                            Assert.Greater(water.GoneAt(g), t + Math.Min(far / 4.5, BayWater.WARN), "at " + t + " s a way of " + far.ToString("0") + " m leads over what goes at " + water.GoneAt(g));
                        }
                    }
                }
            }
            Assert.Greater(found, 200);
            Assert.Greater(over, 200);
        }

        [Test]
        public void WhatLiesOnTheGroundIsDrawnBySharesAndTheKeepHasTheBest()
        {
            var water = new BayWater(Map, 2);
            var a = new BayLoot(Map, water, 11);
            var b = new BayLoot(Map, water, 11);
            var count = new int[7];
            int best = 0;
            for (int i = 0; i < a.Count; i++)
            {
                Assert.AreEqual(b.Things[i].Gun, a.Things[i].Gun);
                Assert.AreEqual(b.Things[i].X, a.Things[i].X);
                count[(int)a.Things[i].Kind]++;
                if (a.Things[i].Kind == BayKind.Gun)
                {
                    Assert.IsTrue(Weapons.DEFS.ContainsKey(a.Things[i].Gun));
                    best += BayLoot.GunWorth(a.Things[i].Gun) == 3 ? 1 : 0;
                }
            }
            Assert.That(count[0], Is.InRange(30, 48), "guns");
            Assert.That(count[1], Is.InRange(60, 75), "rounds");
            Assert.AreEqual(30, count[2], "med kits");
            Assert.AreEqual(15, count[3], "walls");
            Assert.AreEqual(15, count[4], "grenades");
            Assert.That(best, Is.InRange(9, 20));
        }

        [Test]
        public void EachTwoNeighboursHangTogetherWhenAllTheOthersAreUnderWater()
        {
            MotionWorld walls = Map.NewWorld();
            for (int a = 0; a < 9; a++)
                for (int b = a + 1; b < 9; b++)
                {
                    if ((a / 3 != b / 3 || b - a != 1) && b - a != 3)
                        continue;
                    var order = new List<int>();
                    for (int f = 0; f < 9; f++)
                        if (f != a && f != b)
                            order.Add(f);
                    order.Add(a);
                    order.Add(b);
                    var water = new BayWater(Map, order.ToArray());
                    var ways = new BayWays(Map, water, walls);
                    water.Set(400.0);                                              // (seven are gone, the last two are not told yet)
                    ways.Spread(water);
                    int all = 0, most = 0;
                    for (int i = 0; i < Map.Ways.Length; i++)
                    {
                        if ((ways.Region[i] != a && ways.Region[i] != b) || !ways.Dry(i))
                            continue;
                        all++;
                        int n = 0;
                        for (int j = 0; all % 40 == 1 && j < Map.Ways.Length; j++)
                            n += (ways.Region[j] == a || ways.Region[j] == b) && ways.Dry(j) && ways.Reaches(i, j) ? 1 : 0;
                        most = Math.Max(most, n);
                    }
                    Assert.Greater(most, all * 0.93, "between " + BayPlaces.Of(Map, a).Name + " and " + BayPlaces.Of(Map, b).Name + " no dry way leads: " + most + " of " + all);
                }
        }

        [Test]
        public void OnEasyAManLikeTheOthersIsAmongTheFirstTenInMostMatches()
        {
            MotionWorld walls = Map.NewWorld();
            int ten = 0, late = 0, places = 0;
            for (ulong seed = 101; seed <= 116; seed++)
            {
                Numbers.Hits.Clear();
                BayTown t = Play(seed, 0, 0, out _, null, walls);
                ten += t.Men[0].Place <= 10 ? 1 : 0;
                places += t.Men[0].Place;
                late += Numbers.Hits.FindAll(h => h > t.Clock - 120.0).Count > 4 ? 1 : 0;
            }
            TestContext.WriteLine("on EASY within ten in " + ten + " of 16, on the average #" + (places / 16.0).ToString("0.0") + ", a fight in the last two minutes in " + late);
            Assert.GreaterOrEqual(ten, 9);
            Assert.AreEqual(16, late);
        }

        [Test]
        public void TwelveWholeMatchesEndInTimeAndNobodyIsLeftStanding()
        {
            MotionWorld walls = Map.NewWorld();
            var table = new StringBuilder("seed level | end | 15 left 10 left 5 left 2 left | by water | walked | you | searches | ms a step | hits and men out by a man in the last 120 s, the last one by, longest quiet after 200 s\n");
            int ten = 0, many = int.TryParse(Environment.GetEnvironmentVariable("WA_BAY_MATCHES"), out int asked) ? asked : 12, byMen = 0, quietEnds = 0;
            for (ulong seed = 1; seed <= (ulong)many; seed++)
            {
                int level = (int)((seed - 1) % 3);
                var log = new List<string>();
                Numbers.Hits.Clear();
                BayTown t = Play(seed, level, 0, out double ms, log, walls);
                Assert.IsNotNull(t.Winner, "nobody has won " + seed + ": " + t.Alive);
                Assert.Less(t.Clock, 620.0);
                double At(int left) => Array.Find(t.Men, m => m.Place == left + 1).OutAt;
                int water = 0, late = 0, hits = 0;
                foreach (double at in Numbers.Hits)
                    hits += at > t.Clock - 120.0 ? 1 : 0;
                double walked = 0, quiet = 0, since = 200;
                BayMan second = Array.Find(t.Men, m => m.Place == 2);
                for (int place = BayTown.MEN; place > 1; place--)
                {
                    BayMan m = Array.Find(t.Men, o => o.Place == place);
                    late += m.OutBy != null && m.OutAt > t.Clock - 120 ? 1 : 0;
                    if (m.OutAt > since)
                    {
                        quiet = Math.Max(quiet, m.OutAt - since);
                        since = m.OutAt;
                    }
                }
                byMen += second.OutBy != null ? 1 : 0;
                quietEnds += hits < 5 ? 1 : 0;
                foreach (BayMan m in t.Men)
                {
                    water += m.OutCause == "zone" ? 1 : 0;
                    walked += m.Walked;
                }
                ten += level == 0 && t.Men[0].Place <= 10 ? 1 : 0;
                table.AppendLine(seed + " " + level + " | " + t.Clock.ToString("0") + " | " + At(15).ToString("0") + " " + At(10).ToString("0") + " " + At(5).ToString("0") + " " + At(2).ToString("0")
                    + " | " + water + " | " + (walked / 20).ToString("0") + " | #" + t.Men[0].Place + " k" + t.Men[0].Kills + " | " + t.Searches + " | " + ms.ToString("0.000")
                    + " | " + hits + " " + late + " " + (second.OutBy != null ? "a man" : second.OutCause) + " " + quiet.ToString("0"));
                if (seed <= 1 && Environment.GetEnvironmentVariable("WA_BAY_LOG") == "1")
                    table.AppendLine(string.Join("\n", log));
            }
            table.AppendLine("the last one put out by a man in " + byMen + " of " + many + ", no fight in the last two minutes in " + quietEnds);
            TestContext.WriteLine(table.ToString());
            Assert.AreEqual(0, quietEnds, "a match without a fight in its last two minutes");
            Assert.GreaterOrEqual(byMen, many * 3 / 4, "too many matches are ended by the water");
        }
    }
}
