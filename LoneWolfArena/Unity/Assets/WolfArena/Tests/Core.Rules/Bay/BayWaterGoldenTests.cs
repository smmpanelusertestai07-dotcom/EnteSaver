// The big map's water is the same on the phone and on the match server: Goldens/Match/bay_water.json, written by the server.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core.Rules.Tests;

namespace WolfArena.Core.Rules.Bay.Tests
{
    public class BayWaterGoldenTests
    {
        static double N(object o) => Convert.ToDouble(o, System.Globalization.CultureInfo.InvariantCulture);

        [Test]
        public void FortySeedsGiveTheServersOrderBreaksAndLevels()
        {
            var all = (GoldenObject)GoldenJson.Load("Match", "bay_water.json");
            var seeds = (List<object>)all["seeds"];
            var river = (List<object>)all["river"];
            var canals = (List<object>)all["canals"];
            double every = N(all["every"]);
            Assert.AreEqual(40, seeds.Count);
            foreach (GoldenObject row in seeds)
            {
                var w = new BayWater(BayMapTests.Map(), (ulong)N(row["seed"]));
                var order = (List<object>)row["order"];
                var breaks = (List<object>)row["breakAt"];
                for (int f = 0; f < 9; f++)
                    Assert.AreEqual(N(breaks[f]), w.BreakAt(f), "seed " + row["seed"] + " place " + f + " breaks");
                for (int i = 0; i < 9; i++)
                    Assert.AreEqual((int)N(order[i]), w.Order[i], "seed " + row["seed"] + " place " + i);
                var levels = (List<object>)row["level"];
                for (int k = 0; k < levels.Count; k++)
                {
                    w.Set(k * every);
                    Assert.AreEqual(N(river[k]), w.Level(BayPlaces.RIVER), 0.0011, "river at " + w.Time);
                    Assert.AreEqual(N(canals[k]), w.Level(BayPlaces.CANALS), 0.0011, "canals at " + w.Time);
                    var at = (List<object>)levels[k];
                    for (int f = 0; f < 9; f++)
                        if (at[f] == null)
                            Assert.AreEqual(BayWater.DRY, w.Level(f), "seed " + row["seed"] + " place " + f + " at " + w.Time);
                        else
                            Assert.AreEqual(N(at[f]), w.Level(f), 0.0011, "seed " + row["seed"] + " place " + f + " at " + w.Time);
                }
            }
        }
    }
}
