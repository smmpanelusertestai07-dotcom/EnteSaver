// Foundation lane: WolfArena.Core.Rules.RoundRules against Goldens/Rules/round_rules.json, which
// Goldens/Rules/make_rules.gd wrote with the Godot game's own scripts/round_rules.gd at the pin 19eeff1 (Godot 4.7.2):
// every function at every boundary of the clock, the zone, the break and the match's end with its two neighbouring
// doubles, at the edges of float64 (NaN, the infinities, -0.0, denormals) and float32 (the zone's centre and the
// map's rect), and at the int64 ends where Godot's sums wrap around; value for value, type for type and bit for
// bit, with what Godot reported while computing them.
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Core.Rules.Tests
{
    [TestFixture]
    [Category("Golden")]
    public sealed class RoundRulesGoldenTests
    {
        const string FILE = "round_rules.json";
        const string SCRIPT = "res://scripts/round_rules.gd";

        static readonly string[] Sections = {
            "consts", "fight_time", "stage_at", "stage_left", "zone_t", "zone_next", "zone_radius_at", "zone_center_at",
            "zone_start_for", "results_at", "match_end_step", "break_step", "break_score", "round_sub", "pick_round_of",
            "pick_span", "cooldown_left", "cooldowns", "first_free", "legal_pick", "picker_rows", "picks_text",
            "picks_from_text", "facts",
        };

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
            // The times, the stages' lengths and the zone's centres the functions take, each of both signs
            // (RulesGolden.ZeroSigns: GDScript would have made the two one constant).
            var arguments = new (string section, int column)[] {
                ("fight_time", 0), ("stage_at", 0), ("stage_left", 0), ("stage_left", 1), ("zone_t", 0), ("zone_t", 1),
                ("zone_next", 0), ("zone_next", 1), ("zone_center_at", 1), ("zone_center_at", 2), ("match_end_step", 0),
                ("break_step", 0),
            };
            foreach (var (section, column) in arguments)
                Assert.That(RulesGolden.ZeroSigns(FILE, section, column), Is.EqualTo("+-"),
                            section + "'s argument " + column.ToString(CultureInfo.InvariantCulture));
        }

        [Test]
        public void ConstantsAreGodots()
        {
            // Every const of round_rules.gd (make_rules.gd lists the script's whole constant map): one Godot adds
            // fails here until the port has it.
            var m = new RulesMismatches(FILE);
            var rows = RulesGolden.Rows(FILE, "consts");
            var ours = new Dictionary<string, object>(StringComparer.Ordinal) {
                { "STAGE1_S", RoundRules.STAGE1_S }, { "STAGE2_S", RoundRules.STAGE2_S },
                { "SQUAD_STAGE2_S", RoundRules.SQUAD_STAGE2_S }, { "ZONE_FINAL_R", RoundRules.ZONE_FINAL_R },
                { "COOLDOWN_ROUNDS", RoundRules.COOLDOWN_ROUNDS }, { "PICK_ROUNDS", RoundRules.PICK_ROUNDS },
                { "BREAK_S", RoundRules.BREAK_S }, { "BREAK_RESULT_AT", RoundRules.BREAK_RESULT_AT },
                { "BREAK_SCORE_AT", RoundRules.BREAK_SCORE_AT }, { "BREAK_TICK_AT", RoundRules.BREAK_TICK_AT },
                { "BREAK_BAND_AT", RoundRules.BREAK_BAND_AT }, { "ZONE_START_DIAG", RoundRules.ZONE_START_DIAG },
                { "MATCH_BAND_AT", RoundRules.MATCH_BAND_AT }, { "VICTORY_WORD_AT", RoundRules.VICTORY_WORD_AT },
                { "VICTORY_WORD_S", RoundRules.VICTORY_WORD_S }, { "VICTORY_TOP_AT", RoundRules.VICTORY_TOP_AT },
                { "RESULTS_WIN_AT", RoundRules.RESULTS_WIN_AT }, { "RESULTS_LOSS_AFTER", RoundRules.RESULTS_LOSS_AFTER },
            };
            foreach (List<object> row in rows)
            {
                string name = (string)row[0];
                Assert.That(ours.ContainsKey(name), Is.True, "a constant the port does not have: " + name);
                if (name == "ZONE_START_DIAG")
                {
                    // (ours starts just beyond the farthest floor: RoundRulesTests.ZoneStart, Tools/ported_from/flood_ring.txt)
                    Assert.That((double)RulesGolden.Value(row[1]), Is.EqualTo(0.58));
                    Assert.That(RoundRules.ZONE_START_DIAG, Is.EqualTo(0.457));
                    continue;
                }
                int mark = Array.IndexOf(BreakMarks, name);
                if (mark >= 0)
                {
                    // (the marks inside the break are the app's own: RoundRules, Tools/ported_from/numbers.txt)
                    Assert.That((double)RulesGolden.Value(row[1]), Is.EqualTo(GodotsBreak[mark + 1]), name);
                    Assert.That((double)ours[name], Is.EqualTo(new[] { 0.9, 2.2, 2.9, 4.2 }[mark]), name);
                    continue;
                }
                m.Value(name, "value", RulesGolden.Value(row[1]), ours[name]);
            }
            Assert.That(rows.Count, Is.EqualTo(ours.Count));
            m.AssertNone(rows.Count, rows.Count);
        }

        [Test]
        public void TheTwoStageClockIsGodots()
        {
            var m = new RulesMismatches(FILE);
            int n = 0, all = 0;
            var rows = RulesGolden.Rows(FILE, "fight_time");
            all += rows.Count;
            foreach (List<object> row in rows)
            {
                double stage2 = (double)RulesGolden.Value(row[0]);
                string label = "fight_time(" + RulesGolden.Show(stage2) + ")";
                m.Value(label, "out", RulesGolden.Value(row[1]), RoundRules.FightTime(stage2));
                m.Log(label, RulesGolden.Log(row[2], SCRIPT), log.Take());
                n++;
            }
            rows = RulesGolden.Rows(FILE, "stage_at");
            all += rows.Count;
            foreach (List<object> row in rows)
            {
                double elapsed = (double)RulesGolden.Value(row[0]);
                string label = "stage_at(" + RulesGolden.Show(elapsed) + ")";
                m.Value(label, "out", RulesGolden.Value(row[1]), RoundRules.StageAt(elapsed));
                m.Log(label, RulesGolden.Log(row[2], SCRIPT), log.Take());
                n++;
            }
            foreach (string fn in new[] { "stage_left", "zone_next" })
            {
                rows = RulesGolden.Rows(FILE, fn);
                all += rows.Count;
                foreach (List<object> row in rows)
                {
                    double elapsed = (double)RulesGolden.Value(row[0]), stage2 = (double)RulesGolden.Value(row[1]);
                    string label = fn + "(" + RulesGolden.Show(elapsed) + ", " + RulesGolden.Show(stage2) + ")";
                    double got = fn == "stage_left" ? RoundRules.StageLeft(elapsed, stage2) : RoundRules.ZoneNext(elapsed, stage2);
                    m.Value(label, "out", RulesGolden.Value(row[2]), got);
                    m.Log(label, RulesGolden.Log(row[3], SCRIPT), log.Take());
                    n++;
                }
            }
            m.AssertNone(n, all);
        }

        [Test]
        public void TheZoneIsGodots()
        {
            var m = new RulesMismatches(FILE);
            int n = 0, all = 0;
            var rows = RulesGolden.Rows(FILE, "zone_t");
            all += rows.Count;
            foreach (List<object> row in rows)
            {
                double elapsed = (double)RulesGolden.Value(row[0]), stage2 = (double)RulesGolden.Value(row[1]);
                string label = "zone_t(" + RulesGolden.Show(elapsed) + ", " + RulesGolden.Show(stage2) + ")";
                m.Value(label, "out", RulesGolden.Value(row[2]), RoundRules.ZoneT(elapsed, stage2));
                m.Log(label, RulesGolden.Log(row[3], SCRIPT), log.Take());
                n++;
            }
            rows = RulesGolden.Rows(FILE, "zone_radius_at");
            all += rows.Count;
            foreach (List<object> row in rows)
            {
                double elapsed = (double)RulesGolden.Value(row[0]), start = (double)RulesGolden.Value(row[1]),
                    stage2 = (double)RulesGolden.Value(row[2]);
                string label = "zone_radius_at(" + RulesGolden.Show(elapsed) + ", " + RulesGolden.Show(start) + ", " +
                               RulesGolden.Show(stage2) + ")";
                m.Value(label, "out", RulesGolden.Value(row[3]), RoundRules.ZoneRadiusAt(elapsed, start, stage2));
                m.Log(label, RulesGolden.Log(row[4], SCRIPT), log.Take());
                n++;
            }
            rows = RulesGolden.Rows(FILE, "zone_center_at");
            all += rows.Count;
            foreach (List<object> row in rows)
            {
                double elapsed = (double)RulesGolden.Value(row[0]), stage2 = (double)RulesGolden.Value(row[3]);
                var from = (GVec3)RulesGolden.Value(row[1]);
                var to = (GVec3)RulesGolden.Value(row[2]);
                string label = "zone_center_at(" + RulesGolden.Show(elapsed) + ", " + RulesGolden.Show(from) + ", " +
                               RulesGolden.Show(to) + ", " + RulesGolden.Show(stage2) + ")";
                m.Value(label, "out", RulesGolden.Value(row[4]), RoundRules.ZoneCenterAt(elapsed, from, to, stage2));
                m.Log(label, RulesGolden.Log(row[5], SCRIPT), log.Take());
                n++;
            }
            rows = RulesGolden.Rows(FILE, "zone_start_for");
            all += rows.Count;
            foreach (List<object> row in rows)
            {
                var mapRect = (GRect2)RulesGolden.Value(row[0]);
                double fallback = (double)RulesGolden.Value(row[1]);
                bool online = (bool)row[2];
                string label = "zone_start_for(" + RulesGolden.Show(mapRect) + ", " + RulesGolden.Show(fallback) + ", " +
                               (online ? "true" : "false") + ")";
                // the share of the diagonal is ours, on purpose (Tools/ported_from/flood_ring.txt): Godot's 0.58 of the very
                // diagonal the port takes, the port 0.457 of it; everything else is Godot's
                bool ours = !online && mapRect.HasArea();
                if (ours)
                    m.Value(label, "Godot's 0.58 x the diagonal", RulesGolden.Value(row[3]), 0.58 * mapRect.size.Length());
                object want = ours ? RoundRules.ZONE_START_DIAG * mapRect.size.Length() : RulesGolden.Value(row[3]);
                m.Value(label, "out", want, RoundRules.ZoneStartFor(mapRect, fallback, online));
                m.Log(label, RulesGolden.Log(row[4], SCRIPT), log.Take());
                if (!online)
                    m.Value(label + " (online left out)", "out", want, RoundRules.ZoneStartFor(mapRect, fallback));
                n++;
            }
            m.AssertNone(n, all);
        }

        [Test]
        public void TheMatchEndIsGodots()
        {
            var m = new RulesMismatches(FILE);
            int n = 0, all = 0;
            var rows = RulesGolden.Rows(FILE, "results_at");
            all += rows.Count;
            foreach (List<object> row in rows)
            {
                bool won = (bool)row[0];
                string label = "results_at(" + (won ? "true" : "false") + ")";
                m.Value(label, "out", RulesGolden.Value(row[1]), RoundRules.ResultsAt(won));
                m.Log(label, RulesGolden.Log(row[2], SCRIPT), log.Take());
                n++;
            }
            rows = RulesGolden.Rows(FILE, "match_end_step");
            all += rows.Count;
            foreach (List<object> row in rows)
            {
                double t = (double)RulesGolden.Value(row[0]);
                bool won = (bool)row[1];
                string label = "match_end_step(" + RulesGolden.Show(t) + ", " + (won ? "true" : "false") + ")";
                m.Value(label, "out", RulesGolden.Text(row[2]), RoundRules.MatchEndStep(t, won));
                m.Log(label, RulesGolden.Log(row[3], SCRIPT), log.Take());
                n++;
            }
            m.AssertNone(n, all);
        }

        static readonly string[] BreakMarks = { "BREAK_RESULT_AT", "BREAK_SCORE_AT", "BREAK_TICK_AT", "BREAK_BAND_AT" };
        static readonly double[] GodotsBreak = { 0.0, 1.2, 2.6, 3.3, 4.7, 6.0 };
        static readonly double[] OursBreak = { 0.0, RoundRules.BREAK_RESULT_AT, RoundRules.BREAK_SCORE_AT, RoundRules.BREAK_TICK_AT,
            RoundRules.BREAK_BAND_AT, RoundRules.BREAK_S };

        /// The moment of our break that is as far between its two marks as `t` is between Godot's: the marks are ours, what happens
        /// between them is Godot's.
        static double InOurs(double t)
        {
            for (int i = 0; i + 1 < GodotsBreak.Length; i++)
                if (t >= GodotsBreak[i] && t < GodotsBreak[i + 1])
                    return Math.Min(OursBreak[i] + (t - GodotsBreak[i]) * (OursBreak[i + 1] - OursBreak[i]) / (GodotsBreak[i + 1] - GodotsBreak[i]),
                                    OursBreak[i + 1] - 1e-12);
            return t;
        }

        [Test]
        public void TheBreakIsGodots()
        {
            var m = new RulesMismatches(FILE);
            int n = 0, all = 0;
            var rows = RulesGolden.Rows(FILE, "break_step");
            all += rows.Count;
            foreach (List<object> row in rows)
            {
                double t = (double)RulesGolden.Value(row[0]);
                string label = "break_step(" + RulesGolden.Show(t) + ")";
                m.Value(label, "out", RulesGolden.Text(row[1]), RoundRules.BreakStep(InOurs(t)));
                m.Log(label, RulesGolden.Log(row[2], SCRIPT), log.Take());
                n++;
            }
            rows = RulesGolden.Rows(FILE, "break_score");
            all += rows.Count;
            foreach (List<object> row in rows)
            {
                double t = (double)RulesGolden.Value(row[0]);
                long before = (long)RulesGolden.Value(row[1]), after = (long)RulesGolden.Value(row[2]);
                string label = "break_score(" + RulesGolden.Show(t) + ", " + RulesGolden.Show(before) + ", " + RulesGolden.Show(after) + ")";
                m.Value(label, "out", RulesGolden.Value(row[3]), RoundRules.BreakScore(InOurs(t), before, after));
                m.Log(label, RulesGolden.Log(row[4], SCRIPT), log.Take());
                n++;
            }
            rows = RulesGolden.Rows(FILE, "round_sub");
            all += rows.Count;
            foreach (List<object> row in rows)
            {
                var a = new long[5];
                for (int i = 0; i < 5; i++)
                    a[i] = (long)RulesGolden.Value(row[i]);
                string label = "round_sub(" + RulesGolden.Show(new List<object> { a[0], a[1], a[2], a[3], a[4] }) + ")";
                m.Value(label, "out", RulesGolden.Text(row[5]), RoundRules.RoundSub(a[0], a[1], a[2], a[3], a[4]));
                m.Log(label, RulesGolden.Log(row[6], SCRIPT), log.Take());
                n++;
            }
            m.AssertNone(n, all);
        }

        [Test]
        public void ThePickRoundsAreGodots()
        {
            var m = new RulesMismatches(FILE);
            int n = 0, all = 0;
            var rows = RulesGolden.Rows(FILE, "pick_round_of");
            all += rows.Count;
            foreach (List<object> row in rows)
            {
                long r = (long)RulesGolden.Value(row[0]);
                string label = "pick_round_of(" + RulesGolden.Show(r) + ")";
                m.Value(label, "out", RulesGolden.Value(row[1]), RoundRules.PickRoundOf(r));
                m.Log(label, RulesGolden.Log(row[2], SCRIPT), log.Take());
                n++;
            }
            rows = RulesGolden.Rows(FILE, "pick_span");
            all += rows.Count;
            foreach (List<object> row in rows)
            {
                long r = (long)RulesGolden.Value(row[0]), last = (long)RulesGolden.Value(row[1]);
                string label = "pick_span(" + RulesGolden.Show(r) + ", " + RulesGolden.Show(last) + ")";
                m.Value(label, "out", RulesGolden.Text(row[2]), RoundRules.PickSpan(r, last));
                m.Log(label, RulesGolden.Log(row[3], SCRIPT), log.Take());
                n++;
            }
            rows = RulesGolden.Rows(FILE, "picker_rows");
            all += rows.Count;
            foreach (List<object> row in rows)
            {
                long last = (long)RulesGolden.Value(row[0]);
                bool first = (bool)row[1];
                string label = "picker_rows(" + RulesGolden.Show(last) + ", " + (first ? "true" : "false") + ")";
                m.Value(label, "out", RulesGolden.Value(row[2]), Boxed(RoundRules.PickerRows(last, first)));
                m.Log(label, RulesGolden.Log(row[3], SCRIPT), log.Take());
                n++;
            }
            m.AssertNone(n, all);
        }

        [Test]
        public void TheWeaponCooldownIsGodots()
        {
            var m = new RulesMismatches(FILE);
            int n = 0, all = 0;
            var rows = RulesGolden.Rows(FILE, "cooldown_left");
            all += rows.Count;
            foreach (List<object> row in rows)
            {
                string gun = RulesGolden.Text(row[0]);
                long r = (long)RulesGolden.Value(row[1]);
                Dictionary<long, string> picks = Picks(row[2]);
                string label = "cooldown_left(" + RulesGolden.Quote(gun) + ", " + RulesGolden.Show(r) + ", " + ShowPicks(picks) + ")";
                m.Value(label, "out", RulesGolden.Value(row[3]), RoundRules.CooldownLeft(gun, r, picks));
                m.Log(label, RulesGolden.Log(row[4], SCRIPT), log.Take());
                n++;
            }
            foreach (string fn in new[] { "cooldowns", "first_free" })
            {
                rows = RulesGolden.Rows(FILE, fn);
                all += rows.Count;
                foreach (List<object> row in rows)
                {
                    List<string> options = Strings(row[0]);
                    long r = (long)RulesGolden.Value(row[1]);
                    Dictionary<long, string> picks = Picks(row[2]);
                    string label = fn + "(" + RulesGolden.Show(Boxed(options)) + ", " + RulesGolden.Show(r) + ", " + ShowPicks(picks) + ")";
                    object got = fn == "cooldowns" ? AsGDict(RoundRules.Cooldowns(options, r, picks)) : RoundRules.FirstFree(options, r, picks);
                    m.Value(label, "out", RulesGolden.Value(row[3]), got);
                    m.Log(label, RulesGolden.Log(row[4], SCRIPT), log.Take());
                    n++;
                }
            }
            rows = RulesGolden.Rows(FILE, "legal_pick");
            all += rows.Count;
            foreach (List<object> row in rows)
            {
                string gun = RulesGolden.Text(row[0]);
                List<string> options = Strings(row[1]);
                long r = (long)RulesGolden.Value(row[2]);
                Dictionary<long, string> picks = Picks(row[3]);
                string label = "legal_pick(" + RulesGolden.Quote(gun) + ", " + RulesGolden.Show(Boxed(options)) + ", " +
                               RulesGolden.Show(r) + ", " + ShowPicks(picks) + ")";
                m.Value(label, "out", RulesGolden.Text(row[4]), RoundRules.LegalPick(gun, options, r, picks));
                m.Log(label, RulesGolden.Log(row[5], SCRIPT), log.Take());
                n++;
            }
            m.AssertNone(n, all);
        }

        [Test]
        public void TheSyncTextIsGodots()
        {
            var m = new RulesMismatches(FILE);
            int n = 0, all = 0;
            var rows = RulesGolden.Rows(FILE, "picks_text");
            all += rows.Count;
            foreach (List<object> row in rows)
            {
                Dictionary<long, string> picks = Picks(row[0]);
                string label = "picks_text(" + ShowPicks(picks) + ")";
                m.Value(label, "out", RulesGolden.Text(row[1]), RoundRules.PicksText(picks));
                m.Log(label, RulesGolden.Log(row[2], SCRIPT), log.Take());
                n++;
            }
            rows = RulesGolden.Rows(FILE, "picks_from_text");
            all += rows.Count;
            foreach (List<object> row in rows)
            {
                string text = RulesGolden.Text(row[0]);
                List<string> options = Strings(row[1]);
                string label = "picks_from_text(" + RulesGolden.Quote(text) + ", " + RulesGolden.Show(Boxed(options)) + ")";
                // (in Godot's order: the order the text gave the rounds in)
                m.Value(label, "out", Pairs(row[2]), Pairs(RoundRules.PicksFromText(text, options)));
                m.Log(label, RulesGolden.Log(row[3], SCRIPT), log.Take());
                n++;
            }
            m.AssertNone(n, all);
        }

        [Test]
        public void TheFactsAreTheOnesTheUnitChecksRead()
        {
            // round_rules.json's facts are what tests/round_rules_unit.gd reads of the game's other scripts
            // (RoundRulesTests reads them): each one once, nothing else.
            var names = new List<string>();
            var rows = RulesGolden.Rows(FILE, "facts");
            foreach (List<object> row in rows)
                names.Add((string)row[0]);
            Assert.That(names, Is.EqualTo(new[] {
                "arena.ROUND_TIME", "arena.PREP_TIME", "arena.PREP_SHORT", "arena.BREAK_TIME", "arena.ZONE_EDGE",
                "map_builder.ZONE_START_R", "map_builder.HX", "map_builder.HZ", "hud_minimap.view_m",
                "hud_draw.time_text", "hud_draw.time_text", "hud_draw.time_text", "hud_draw.time_text", "hud_draw.time_text",
                "hud_draw.time_text",
            }));
        }

        // --- the picks and options of the rows ----------------------------------------------------------------------

        /// A picks dictionary (["dict", [[["int", round], ["str", gun]]...]]) in Godot's order.
        static Dictionary<long, string> Picks(object node)
        {
            var picks = new Dictionary<long, string>();
            foreach (List<object> pair in PairNodes(node))
            {
                long round = (long)RulesGolden.Value(pair[0]);
                Assert.That(picks.ContainsKey(round), Is.False, "a round twice in a golden dictionary");
                picks[round] = (string)RulesGolden.Value(pair[1]);
            }
            return picks;
        }

        /// A picks dictionary as [[round, gun]...] in Godot's order: from the golden, or from the port (its
        /// enumeration order).
        static List<object> Pairs(object node)
        {
            var pairs = new List<object>();
            foreach (List<object> pair in PairNodes(node))
                pairs.Add(new List<object> { RulesGolden.Value(pair[0]), RulesGolden.Value(pair[1]) });
            return pairs;
        }

        static List<object> Pairs(Dictionary<long, string> picks)
        {
            var pairs = new List<object>();
            foreach (KeyValuePair<long, string> kv in picks)
                pairs.Add(new List<object> { kv.Key, kv.Value });
            return pairs;
        }

        static List<object> PairNodes(object node)
        {
            var v = (List<object>)node;
            Assert.That(v[0], Is.EqualTo("dict"), "a golden picks dictionary");
            return (List<object>)v[1];
        }

        static string ShowPicks(Dictionary<long, string> picks) => RulesGolden.Show(Pairs(picks));

        static List<string> Strings(object node)
        {
            var list = new List<string>();
            foreach (object item in (List<object>)RulesGolden.Value(node))
                list.Add((string)item);
            return list;
        }

        /// The cooldowns as a GDict in the port's enumeration order (gun -> rounds left), to compare with Godot's
        /// dictionary key for key and in order.
        static GDict AsGDict(Dictionary<string, long> cooldowns)
        {
            var d = new GDict();
            foreach (KeyValuePair<string, long> kv in cooldowns)
                d[kv.Key] = kv.Value;
            return d;
        }

        static List<object> Boxed<T>(IEnumerable<T> items)
        {
            var list = new List<object>();
            foreach (T item in items)
                list.Add(item);
            return list;
        }
    }
}
