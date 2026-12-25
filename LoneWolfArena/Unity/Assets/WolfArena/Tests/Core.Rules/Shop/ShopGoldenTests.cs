// GUN COUNTER's rules in the app (Core.Rules/Shop) against Goldens/Shop/gun_counter.json, which the match server's own
// shop.js wrote (server/match/test/make_shop_golden.mjs): whole matches of random orders at the counter, every answer and
// the state after each; the prices; what a bot buys.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Shop;

namespace WolfArena.Core.Rules.Tests.Shop
{
    [TestFixture]
    [Category("Golden")]
    public sealed class ShopGoldenTests
    {
        static GDict golden;

        static GDict Golden()
        {
            if (golden != null)
                return golden;
            string path = Path.Combine(Path.GetDirectoryName(RulesGolden.Folder), "Shop", "gun_counter.json");
            golden = GodotJson.ParseString(File.ReadAllText(path)) as GDict;
            Assert.That(golden, Is.Not.Null, path);
            return golden;
        }

        static List<object> List(object o) => (List<object>)o;
        static int Int(object o) => (int)GV.Int(o);

        static string StateOf(ShopCounter c)
        {
            var b = new StringBuilder();
            for (int s = 0; s < c.Slots; s++)
            {
                if (s > 0)
                    b.Append(';');
                ShopMan m = c.Man(s);
                if (m == null)
                    b.Append('-');
                else
                    b.Append(string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3},{4}{5}{6}{7}{8}{9},{10},{11}", m.Points,
                        m.Gun, m.Vest, Bit(m.Helmet), Bit(m.Bags), Bit(m.Frag), Bit(m.Kits), Bit(m.Laid), Bit(m.Ready),
                        Bit(m.Left), m.GotRound, m.GotKills));
            }
            return b.Append('|').Append(c.LostInARow(0)).Append(',').Append(c.LostInARow(1)).ToString();
        }

        static int Bit(bool b) => b ? 1 : 0;

        static long Hash(string text)
        {
            uint h = 0x811c9dc5;
            for (int i = 0; i < text.Length; i++)
                h = unchecked((h ^ text[i]) * 0x01000193);
            return h;
        }

        [Test]
        public void TheAmountsAndThePricesAreTheServers()
        {
            var a = new List<double>();
            foreach (object o in List(Golden()["amounts"]))
                a.Add(GV.Float(o));
            Assert.That(a, Is.EqualTo(new[] { ShopRules.START, ShopRules.WIN, ShopRules.LOSS, ShopRules.LOSS_STEP,
                ShopRules.LOSS_MOST, ShopRules.KILL, ShopRules.MOST, ShopRules.BUY_S, ShopRules.ROUNDS }));
            List<object> guns = List(Golden()["guns"]);
            Assert.That(guns.Count, Is.EqualTo(Weapons.PICKABLE.Count));
            for (int g = 0; g < guns.Count; g++)
            {
                Assert.That(Weapons.PICKABLE[g], Is.EqualTo(List(guns[g])[0]));
                Assert.That(ShopRules.GunPrice(g), Is.EqualTo(Int(List(guns[g])[1])), Weapons.PICKABLE[g]);
            }
            foreach (object o in List(Golden()["items"]))
                Assert.That(ShopRules.ItemPrice(Int(List(o)[0])), Is.EqualTo(Int(List(o)[1])));
            List<object> losses = List(Golden()["losses"]);
            for (int k = 0; k < losses.Count; k++)
                Assert.That(ShopRules.LossPoints(k + 1), Is.EqualTo(Int(losses[k])));
            List<object> stops = List(Golden()["stops"]);
            Assert.That(new[] { ShopRules.VestStops(0), ShopRules.VestStops(1), ShopRules.VestStops(2),
                ShopRules.HelmetStops(false), ShopRules.HelmetStops(true) },
                Is.EqualTo(new[] { GV.Float(stops[0]), GV.Float(stops[1]), GV.Float(stops[2]), GV.Float(stops[3]), GV.Float(stops[4]) }));
        }

        [Test]
        public void EveryOrderOfEveryMatchIsAnsweredAsOnTheServer()
        {
            int steps = 0;
            foreach (object o in List(Golden()["matches"]))
            {
                var match = (GDict)o;
                int goal = Int(match["goal"]);
                var teams = new List<int>();
                foreach (object t in List(match["teams"]))
                    teams.Add(Int(t));
                var c = new ShopCounter(teams);
                var standing = new bool[teams.Count];
                foreach (object row in List(match["steps"]))
                {
                    List<object> x = List(row);
                    string at = "step " + steps++.ToString(CultureInfo.InvariantCulture) + " " + GV.Str(x);
                    switch (GV.Str(x[0]))
                    {
                        case "b":
                            c.Begin(Int(x[1]), Int(x[2]), Int(x[3]), goal);
                            Assert.That(Bit(c.Full), Is.EqualTo(Int(x[5])), at);
                            break;
                        case "o":
                            Assert.That(Bit(c.Order(Int(x[1]), Int(x[2]))), Is.EqualTo(Int(x[3])), at);
                            break;
                        case "c":
                            c.Close();
                            Assert.That(Bit(c.AllReady()), Is.EqualTo(Int(x[1])), at);
                            break;
                        case "k":
                            c.Kill(Int(x[1]));
                            break;
                        case "l":
                            c.Leave(Int(x[1]));
                            break;
                        case "x":
                            for (int s = 0; s < standing.Length; s++)
                                standing[s] = (Int(x[2]) & (1 << s)) != 0;
                            c.Over(Int(x[1]), standing);
                            break;
                        case "s":
                            Assert.That(StateOf(c), Is.EqualTo(GV.Str(x[1])), at);
                            continue;
                    }
                    Assert.That(Hash(StateOf(c)), Is.EqualTo(GV.Int(x[x.Count - 1])), at + " -> " + StateOf(c));
                }
            }
            Assert.That(steps, Is.GreaterThan(2000));
        }

        [Test]
        public void ABotBuysWhatTheServersPlansSay()
        {
            var list = new List<int>();
            foreach (object o in List(Golden()["buys"]))
            {
                List<object> x = List(o);
                var m = new ShopMan { Points = Int(x[0]), Gun = Int(x[1]), Vest = Int(x[2]), Helmet = Int(x[3]) == 1 };
                ShopPlans.Shopping(m, Int(x[4]), Int(x[5]), list);
                Assert.That(string.Join(" ", list), Is.EqualTo(GV.Str(x[6])), GV.Str(x));
            }
            foreach (object o in List(Golden()["plans"]))
            {
                List<object> x = List(o);
                var points = new List<int>();
                foreach (object p in List(x[0]))
                    points.Add(Int(p));
                Assert.That(ShopPlans.TeamPlan(points, Int(x[1]), Int(x[2]) == 1), Is.EqualTo(Int(x[3])), GV.Str(x));
            }
        }

        [Test]
        [Category("NotOnThePhone")]
        public void ARoundAtTheCounterAllocatesNothing()
        {
            var c = new ShopCounter(new[] { 0, 0, 0, 0, 1, 1, 1, 1 });
            var standing = new bool[8];
            var list = new List<int>(16);
            void Round()
            {
                c.Begin(2, 1, 0, 4);
                for (int s = 0; s < 8; s++)
                {
                    ShopPlans.Shopping(c.Man(s), ShopPlans.FULL, 100 + s, list);
                    for (int i = 0; i < list.Count; i++)
                        c.Order(s, list[i]);
                    c.Order(s, ShopRules.READY);
                }
                c.Close();
                c.Kill(1);
                c.Over(0, standing);
            }
            Allocations.AssertNone("a round at the counter", Round);
        }
    }
}
