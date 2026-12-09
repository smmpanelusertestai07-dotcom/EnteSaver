// Foundation lane: WolfArena.Core.Rules.TeamReferee against Goldens/Rules/team_referee.json, which
// Goldens/Rules/make_rules.gd wrote with the Godot game's own scripts/team_referee.gd at the pin 19eeff1 (Godot
// 4.7.2): random rounds of six roster shapes (1 vs 1 to SQUAD, uneven teams, slots out of order) and the corners
// they may miss, replayed step by step: every answer, the state after every step that changed it, and what Godot
// reported.
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Core.Rules.Tests
{
    [TestFixture]
    [Category("Golden")]
    public sealed class TeamRefereeGoldenTests
    {
        const string FILE = "team_referee.json";
        const string SCRIPT = "res://scripts/team_referee.gd";

        RulesLog log;

        [SetUp]
        public void SetUp()
        {
            log = new RulesLog();
            Services.Reset();
            Services.Register<ILog>(log);
        }

        [TearDown]
        public void TearDown() => Services.Reset();

        [Test]
        public void EveryRowOfTheGoldenIsATestCase()
        {
            Dictionary<string, object> top = RulesGolden.Load(FILE);
            var keys = new List<string>(top.Keys);
            keys.Sort(StringComparer.Ordinal);
            Assert.That(keys, Is.EqualTo(new[] { "about", "consts", "godot", "maker", "ops", "pin" }));
            Assert.That(top["pin"], Is.EqualTo("19eeff1"));
            long rows = RulesGolden.Rows(FILE, "consts").Count + RulesGolden.Rows(FILE, "ops").Count;
            Assert.That(rows, Is.EqualTo(RulesGolden.IndexCount(FILE)), "index.json's count of " + FILE);
        }

        [Test]
        public void ConstantsAreGodots()
        {
            var ours = new Dictionary<string, long>(StringComparer.Ordinal) {
                { "UP", TeamReferee.UP }, { "KNOCKED", TeamReferee.KNOCKED }, { "OUT", TeamReferee.OUT },
            };
            var rows = RulesGolden.Rows(FILE, "consts");
            Assert.That(rows.Count, Is.EqualTo(ours.Count));
            foreach (List<object> row in rows)
                Assert.That(ours[(string)row[0]], Is.EqualTo((long)row[1]), (string)row[0]);
        }

        [Test]
        public void EveryStepIsGodots()
        {
            var m = new RulesMismatches(FILE);
            var rows = RulesGolden.Rows(FILE, "ops");
            TeamReferee r = null;
            long scenario = -1;
            int n = 0;
            foreach (List<object> row in rows)
            {
                long sc = (long)row[0];
                string op = (string)row[2];
                var args = (List<object>)row[3];
                string label = "scenario " + sc.ToString(CultureInfo.InvariantCulture) + " step " +
                               ((long)row[1]).ToString(CultureInfo.InvariantCulture) + " " + op + RulesGolden.Show(args);
                if (op == "new")
                {
                    r = new TeamReferee();
                    scenario = sc;
                }
                Assert.That(sc, Is.EqualTo(scenario), label + ": a scenario starts with \"new\"");
                object result = null;
                switch (op)
                {
                    case "new":
                        break;
                    case "setup":
                        var pairs = new List<KeyValuePair<long, long>>();
                        foreach (List<object> p in args)
                            pairs.Add(new KeyValuePair<long, long>((long)p[0], (long)p[1]));
                        r.Setup(pairs);
                        break;
                    case "reset_round":
                        r.ResetRound();
                        break;
                    case "down":
                        result = Shown(r.Down((long)args[0], (long)args[1], (bool)args[2], (string)args[3], (bool)args[4]));
                        break;
                    case "revive":
                        result = r.Revive((long)args[0], (long)args[1]);
                        break;
                    case "leave":
                        result = Shown(r.Leave((long)args[0]));
                        break;
                    case "up_count":
                        result = r.UpCount((long)args[0]);
                        break;
                    case "winner":
                        result = r.Winner();
                        break;
                    case "timeout_winner":
                        // hp: slot -> HP (ints and floats in Godot: float(hp[s]) reads either)
                        var hp = new Dictionary<long, double>();
                        foreach (List<object> p in args)
                            hp[(long)p[0]] = GV.Float(RulesGolden.Value(p[1]));
                        result = r.TimeoutWinner(hp);
                        break;
                    case "_wipe":
                        result = Shown(r.Wipe((long)args[0]));
                        break;
                    case "set_status":
                        r.Status[(long)args[0]] = (long)args[1];
                        break;
                    case "set_knocker":
                        r.Knocker[(long)args[0]] = (long)args[1];
                        break;
                    case "set_left":
                        r.Left.Add((long)args[0]);
                        break;
                    default:
                        Assert.Fail(label + ": an op the test does not know");
                        break;
                }
                m.Value(label, "result", Expected(row[4]), result);
                if (row[5] != null)
                    CompareState(m, label, (Dictionary<string, object>)row[5], r);
                m.Log(label, RulesGolden.Log(row[6], SCRIPT), log.Take());
                n++;
            }
            m.AssertNone(n, rows.Count);
        }

        /// The golden's result as the port's values: decisions [kind, slot, killer, headshot, cause] (the cause a
        /// text), a bool or an int as they are, null for an op that returns nothing.
        static object Expected(object node)
        {
            if (!(node is List<object> list))
                return node;
            var decisions = new List<object>();
            foreach (List<object> d in list)
                decisions.Add(new List<object> { (string)d[0], (long)d[1], (long)d[2], (bool)d[3], RulesGolden.Text(d[4]) });
            return decisions;
        }

        static List<object> Shown(List<TeamReferee.Decision> decisions)
        {
            var list = new List<object>();
            foreach (TeamReferee.Decision d in decisions)
                list.Add(new List<object> { d.Kind, d.Slot, d.Killer, d.Headshot, d.Cause });
            return list;
        }

        /// The state after the step: team in Godot's order (every loop over the roster takes it); status, knocker
        /// and knock_cause slot by slot and left as a set of slots (nothing in the game reads their order).
        static void CompareState(RulesMismatches m, string label, Dictionary<string, object> st, TeamReferee r)
        {
            var team = new List<object>();
            foreach (long s in r.Slots)
                team.Add(new List<object> { s, r.Team[s] });
            var wantTeam = new List<object>();
            foreach (List<object> p in (List<object>)st["team"])
                wantTeam.Add(new List<object> { (long)p[0], (long)p[1] });
            m.Value(label, "team", wantTeam, team);
            Assert.That(r.Team.Count, Is.EqualTo(r.Slots.Count), label + ": Team and Slots");
            m.Value(label, "status", SortedPairs((List<object>)st["status"], false), SortedPairs(r.Status));
            m.Value(label, "knocker", SortedPairs((List<object>)st["knocker"], false), SortedPairs(r.Knocker));
            m.Value(label, "knock_cause", SortedPairs((List<object>)st["knock_cause"], true), SortedPairs(r.KnockCause));
            var wantLeft = new List<long>();
            foreach (object s in (List<object>)st["left"])
                wantLeft.Add((long)s);
            wantLeft.Sort();
            var left = new List<long>(r.Left);
            left.Sort();
            m.Value(label, "left", Boxed(wantLeft), Boxed(left));
        }

        static List<object> SortedPairs(List<object> pairs, bool texts)
        {
            var sorted = new SortedDictionary<long, object>();
            foreach (List<object> p in pairs)
                sorted[(long)p[0]] = texts ? RulesGolden.Text(p[1]) : p[1];
            return Flat(sorted);
        }

        static List<object> SortedPairs<T>(Dictionary<long, T> d)
        {
            var sorted = new SortedDictionary<long, object>();
            foreach (KeyValuePair<long, T> kv in d)
                sorted[kv.Key] = kv.Value;
            return Flat(sorted);
        }

        static List<object> Flat(SortedDictionary<long, object> sorted)
        {
            var list = new List<object>();
            foreach (KeyValuePair<long, object> kv in sorted)
                list.Add(new List<object> { kv.Key, kv.Value });
            return list;
        }

        static List<object> Boxed(List<long> items)
        {
            var list = new List<object>();
            foreach (long item in items)
                list.Add(item);
            return list;
        }
    }
}
