// Foundation lane: WolfArena.Core.Rules.BotRules against Goldens/Rules/bot_rules.json, which Goldens/Rules/
// make_rules.gd wrote with a real Bot of the Godot game (scripts/bot.gd at the pin 19eeff1, Godot 4.7.2) in the tree,
// its physics off and its arena a stand-in: every constant and level, configure's clamp at the int64 ends, the range
// band of every gun class and of near misses, _face_point on 317 aims (the point on the eye and around 0.05 m from
// it, straight up and down, across +-PI, no time and a negative time, an aim far past +-PI, NaN and the infinities,
// then random turns at the levels' rates) and _zone_pressure through six scenarios (walking in, a shrinking zone, a
// bot stuck in place with its goal timer zeroed as _check_stuck does, the hold on the last spot, the reroute's turns,
// the edges of every test); value for value, type for type and bit for bit, the bot's generator's state after every
// tick, with what Godot reported while computing them.
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Core.Rules.Tests
{
    [TestFixture]
    [Category("Golden")]
    public sealed class BotRulesGoldenTests
    {
        const string FILE = "bot_rules.json";
        const string SCRIPT = "res://scripts/bot.gd";

        static readonly string[] Sections = { "consts", "configure", "range_band", "face_point", "zone_pressure" };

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
            // A section make_rules.gd adds (a new pin: PLAN 0.1) fails here until a test below checks it.
            Dictionary<string, object> top = RulesGolden.Load(FILE);
            var keys = new List<string>(top.Keys);
            keys.Sort(StringComparer.Ordinal);
            var want = new List<string>(Sections) { "about", "godot", "pin", "maker" };
            want.Sort(StringComparer.Ordinal);
            Assert.That(keys, Is.EqualTo(want));
            Assert.That(top["pin"], Is.EqualTo("19eeff1"));
            Assert.That(top["maker"], Is.EqualTo("Goldens/Rules/make_rules.gd"));
            long rows = 0;
            foreach (string s in Sections)
                rows += RulesGolden.Rows(FILE, s).Count;
            Assert.That(rows, Is.EqualTo(RulesGolden.IndexCount(FILE)), "index.json's count of " + FILE);
        }

        [Test]
        public void TheGoldenHoldsZeroAndMinusZeroApart()
        {
            // The bot's positions and the zone's centres of _zone_pressure, each of both signs (RulesGolden.ZeroSigns:
            // GDScript would have made the two one constant).
            foreach (int column in new[] { 4, 6 })
                Assert.That(RulesGolden.ZeroSigns(FILE, "zone_pressure", column), Is.EqualTo("+-"),
                            "zone_pressure's argument " + column.ToString(CultureInfo.InvariantCulture));
        }

        [Test]
        public void ConstantsAreGodots()
        {
            // Every const of bot.gd (make_rules.gd lists the script's whole constant map, in its order; the enum S as
            // {name: value}): one Godot adds fails here until the port has it.
            var m = new RulesMismatches(FILE);
            var rows = RulesGolden.Rows(FILE, "consts");
            var states = new GDict();
            foreach (BotRules.S s in Enum.GetValues(typeof(BotRules.S)))
                states[Enum.GetName(typeof(BotRules.S), s)] = (long)s;
            var levels = new List<object>();
            foreach (BotLevel level in BotRules.DIFF)
                levels.Add(level.ToDict());
            var ours = new Dictionary<string, object>(StringComparer.Ordinal) {
                { "S", states }, { "DETOUR_S", BotRules.DETOUR_S }, { "ZONE_REROUTE_S", BotRules.ZONE_REROUTE_S },
                { "DIFF", levels }, { "ZONE_MARGIN", BotRules.ZONE_MARGIN }, { "HEAD_CLEAR_M", BotRules.HEAD_CLEAR_M },
                { "ZONE_AHEAD_S", BotRules.ZONE_AHEAD_S }, { "ZONE_HOLD_R", BotRules.ZONE_HOLD_R },
                { "ZONE_STEP_M", BotRules.ZONE_STEP_M }, { "SIDEARM_DRAW_M", BotRules.SIDEARM_DRAW_M },
                { "SIDEARM_KEEP_M", BotRules.SIDEARM_KEEP_M }, { "RETARGET_S", BotRules.RETARGET_S },
                { "REVIVE_QUIET_S", BotRules.REVIVE_QUIET_S }, { "REVIVE_SEEK_M", BotRules.REVIVE_SEEK_M },
                { "FOLLOW_M", BotRules.FOLLOW_M },
            };
            foreach (List<object> row in rows)
            {
                string name = (string)row[0];
                Assert.That(ours.ContainsKey(name), Is.True, "a constant the port does not have: " + name);
                m.Value(name, "value", RulesGolden.Value(row[1]), ours[name]);
            }
            Assert.That(rows.Count, Is.EqualTo(ours.Count));
            m.AssertNone(rows.Count, rows.Count);
        }

        [Test]
        public void TheLevelIsGodots()
        {
            var m = new RulesMismatches(FILE);
            int n = 0;
            var rows = RulesGolden.Rows(FILE, "configure");
            foreach (List<object> row in rows)
            {
                long diff = (long)RulesGolden.Value(row[0]);
                string label = "configure(" + RulesGolden.Show(diff) + ")";
                long got = BotRules.Difficulty(diff);
                m.Value(label, "difficulty", RulesGolden.Value(row[1]), got);
                Assert.That(BotRules.Level(diff), Is.SameAs(BotRules.DIFF[(int)got]), label + ": p is that level's");
                m.Log(label, RulesGolden.Log(row[2], SCRIPT), log.Take());
                n++;
            }
            m.AssertNone(n, rows.Count);
        }

        [Test]
        public void TheRangeBandIsGodots()
        {
            var m = new RulesMismatches(FILE);
            int n = 0;
            var rows = RulesGolden.Rows(FILE, "range_band");
            foreach (List<object> row in rows)
            {
                string gunClass = RulesGolden.Text(row[0]);
                string label = "_range_band() with class " + RulesGolden.Quote(gunClass);
                m.Value(label, "out", RulesGolden.Value(row[1]), BotRules.RangeBand(gunClass));
                m.Log(label, RulesGolden.Log(row[2], SCRIPT), log.Take());
                n++;
            }
            m.AssertNone(n, rows.Count);
        }

        /// One axis of an aim that _face_point turned from `from` by at most `rate` (`turned` false: the point is on the
        /// eye, nothing was asked). An aim that arrived is the C library's atan2 or asin, whose last digit is that
        /// library's own (`differs`: LibraryDigits); one that its rate cut short never saw it, and is exact everywhere.
        internal static void CheckAim(RulesMismatches m, string label, string field, double golden, double got, double from,
                                      double rate, bool turned, bool differs)
        {
            bool cut = RulesGolden.Same(golden, from + rate) || RulesGolden.Same(golden, from - rate);
            m.FromLibrary(label, field, golden, got, differs && turned && !cut);
        }

        [Test]
        public void TheAimTurnsAsGodotsDoes()
        {
            var m = new RulesMismatches(FILE);
            int n = 0;
            var rows = RulesGolden.Rows(FILE, "face_point");
            LibraryDigits library = LibraryDigits.Here;
            foreach (List<object> row in rows)
            {
                var eye = (GVec3)RulesGolden.Value(row[0]);
                var point = (GVec3)RulesGolden.Value(row[1]);
                double turn = (double)RulesGolden.Value(row[2]), speedMult = (double)RulesGolden.Value(row[3]);
                double delta = (double)RulesGolden.Value(row[4]);
                double yaw0 = (double)RulesGolden.Value(row[5]), pitch0 = (double)RulesGolden.Value(row[6]);
                double yaw = yaw0, pitch = pitch0;
                string label = "_face_point(" + RulesGolden.Show(point) + ", " + RulesGolden.Show(delta) + ", " +
                               RulesGolden.Show(speedMult) + ") from " + RulesGolden.Show(eye) + " turn " + RulesGolden.Show(turn) +
                               " aim " + RulesGolden.Show(yaw) + " / " + RulesGolden.Show(pitch);
                bool got = BotRules.FacePoint(eye, point, turn, speedMult, delta, ref yaw, ref pitch);
                m.Value(label, "out", RulesGolden.Value(row[7]), got);
                double rate = GMath.DegToRad(turn * speedMult) * delta;
                bool turned = !((point - eye).Length() < BotRules.FACE_NEAR_M);
                CheckAim(m, label, "aim_yaw", (double)RulesGolden.Value(row[8]), yaw, yaw0, rate, turned, library.Atan2Differs);
                CheckAim(m, label, "aim_pitch", (double)RulesGolden.Value(row[9]), pitch, pitch0, rate, turned, library.AsinDiffers);
                // (a point that is not finite: GVec3.Normalized's warning, as Godot's)
                m.Log(label, RulesGolden.Log(row[10], SCRIPT), log.Take());
                n++;
            }
            m.AssertNone(n, rows.Count);
        }

        [Test]
        public void TheBotHeadsIntoTheZoneAsGodotsDoes()
        {
            var m = new RulesMismatches(FILE);
            int n = 0, scenarios = 0;
            var rows = RulesGolden.Rows(FILE, "zone_pressure");
            string scenario = null;
            BotZone zone = null;
            Pcg32 rng = null;
            foreach (List<object> row in rows)
            {
                string name = (string)row[0];
                long seed = (long)RulesGolden.Value(row[1]);
                if (!string.Equals(name, scenario, StringComparison.Ordinal))
                {
                    // a new scenario: a new bot's zone state, its generator seeded (rng.seed = seed)
                    scenario = name;
                    zone = new BotZone();
                    rng = new Pcg32(unchecked((ulong)seed));
                    scenarios++;
                }
                long step = (long)row[2];
                string op = (string)row[3];
                string label = name + " (seed " + seed.ToString(CultureInfo.InvariantCulture) + ") step " +
                               step.ToString(CultureInfo.InvariantCulture) + " " + op;
                switch (op)
                {
                    case "tick":
                    {
                        var position = (GVec3)RulesGolden.Value(row[4]);
                        double delta = (double)RulesGolden.Value(row[5]);
                        var center = (GVec3)RulesGolden.Value(row[6]);
                        double radius = (double)RulesGolden.Value(row[7]);
                        var shift = (GVec3)RulesGolden.Value(row[8]);
                        label += " at " + RulesGolden.Show(position) + " zone " + RulesGolden.Show(center) + " r " +
                                 RulesGolden.Show(radius) + " delta " + RulesGolden.Show(delta);
                        bool got = BotRules.ZonePressure(zone, position, delta, center, radius, p => p + shift, rng);
                        m.Value(label, "out", RulesGolden.Value(row[9]), got);
                        break;
                    }
                    case "stuck":
                        // _check_stuck: a fresh spot inside the zone
                        zone.GoalTimer = 0.0;
                        break;
                    default:
                        Assert.Fail("an op make_rules.gd does not write: " + op);
                        break;
                }
                m.Value(label, "_zone_goal", RulesGolden.Value(row[10]), zone.Goal);
                m.Value(label, "_zone_hold", RulesGolden.Value(row[11]), zone.Hold);
                m.Value(label, "_zone_best", RulesGolden.Value(row[12]), zone.Best);
                m.Value(label, "_zone_progress_t", RulesGolden.Value(row[13]), zone.ProgressT);
                m.Value(label, "_zone_turn", RulesGolden.Value(row[14]), zone.Turn);
                m.Value(label, "_zone_goal_timer", RulesGolden.Value(row[15]), zone.GoalTimer);
                m.Value(label, "rng.state", RulesGolden.Value(row[16]), unchecked((long)rng.State));
                m.Log(label, RulesGolden.Log(row[17], SCRIPT), log.Take());
                n++;
            }
            Assert.That(scenarios, Is.EqualTo(6), "make_rules.gd's six scenarios, each in one run of rows");
            m.AssertNone(n, rows.Count);
        }
    }
}
