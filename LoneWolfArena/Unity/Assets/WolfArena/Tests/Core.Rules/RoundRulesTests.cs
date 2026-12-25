// Foundation lane: tests/round_rules_unit.gd (the Godot game at the pin 19eeff1, its last commit there cffc694), its
// checks of RoundRules (scripts/round_rules.gd), one [Test] per Godot function, each _check an assertion with
// Godot's own words. What they read of the game's other scripts (arena.gd's and map_builder.gd's constants,
// HudMinimap.view_m, HudDraw.time_text: other lanes' ports) comes from Goldens/Rules/round_rules.json's "facts",
// which Godot worked out with the game's own code (Facts below; so the suite is [Category("Golden")], as RulesGolden says).
// Not here, with the lanes that port what they check: _stage_clock's "the pick prep is 15 s, the round after it
// 5 s" (arena.gd's PREP_TIME and PREP_SHORT alone: arena); _cooldown's last three checks (an arena.gd instance:
// legal_pick, preselected_pick, the bot's choice, practice: arena); _pick_panel's pick_header and pick panel checks
// (hud_panels.gd: hud, after the guns lane's merge); _kit (fighter.gd: after the guns lane's merge).
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Core.Rules.Tests
{
    [TestFixture]
    [Category("Golden")]
    public sealed class RoundRulesTests
    {
        /// The Rect2 of _zone_start: Rect2(-27.6, -15.6, 55.2, 31.2), each double narrowed to float32 as Godot's
        /// constructor narrows it.
        static GRect2 ZoneStartRect() => new GRect2((float)-27.6, (float)-15.6, (float)55.2, (float)31.2);

        /// round_rules_unit.gd _stage_clock: the two-stage clock.
        [Test]
        public void StageClock()
        {
            double s2 = RoundRules.STAGE2_S;
            Assert.That(RoundRules.STAGE1_S == 20.0 && s2 == 90.0 && RoundRules.SQUAD_STAGE2_S == 120.0, Is.True,
                "stages: 20 s, then 90 s (SQUAD 120 s)");
            Assert.That(RoundRules.FightTime(s2) == 110.0 && Facts.Float("arena.ROUND_TIME") == RoundRules.FightTime(s2), Is.True,
                "a 1 vs 1 fight lasts both stages (110 s)");
            Assert.That(RoundRules.StageAt(0.0) == 1 && RoundRules.StageAt(19.9) == 1 && RoundRules.StageAt(20.0) == 2, Is.True,
                "stage 2 begins at 20 s");
            Assert.That(Facts.TimeText(RoundRules.StageLeft(0.0, s2)) == "00:20" && Facts.TimeText(RoundRules.StageLeft(19.99, s2)) == "00:01",
                Is.True, "stage 1 counts 00:20 down");
            Assert.That(Facts.TimeText(RoundRules.StageLeft(20.0, s2)) == "01:30" && Facts.TimeText(RoundRules.StageLeft(109.99, s2)) == "00:01"
                && RoundRules.StageLeft(115.0, s2) == 0.0, Is.True, "stage 2 counts 01:30 down to 00:00");
            Assert.That(Facts.TimeText(RoundRules.StageLeft(20.0, RoundRules.SQUAD_STAGE2_S)) == "02:00", Is.True,
                "a SQUAD's stage 2 counts 02:00 down");
        }

        /// round_rules_unit.gd _zone_over_time: the zone over the whole hall and still through stage 1, closing
        /// evenly in stage 2 to 0.5 m exactly at its end, its centre sliding to the final spot; nested circles.
        [Test]
        public void ZoneOverTime()
        {
            double s2 = RoundRules.STAGE2_S;
            double start = Facts.Float("map_builder.ZONE_START_R");
            var from = new GVec3(0f, 0f, 0f);
            var to = new GVec3(14.0f, 0f, -9.0f);
            bool still = true;
            for (int i = 0; i < 21; i++)
            {
                double e = i * 0.99;
                still = still && RoundRules.ZoneRadiusAt(e, start, s2) == start && RoundRules.ZoneCenterAt(e, from, to, s2) == from;
            }
            Assert.That(still, Is.True, "through stage 1 the zone covers the whole hall and does not move");
            Assert.That(GMath.IsEqualApprox(RoundRules.ZoneRadiusAt(110.0, start, s2), 0.5) && RoundRules.ZoneRadiusAt(200.0, start, s2) == 0.5,
                Is.True, "the zone is 0.5 m when stage 2 ends");
            Assert.That(RoundRules.ZoneCenterAt(110.0, from, to, s2).IsEqualApprox(to), Is.True, "its centre reaches the round's final spot");
            double mid = RoundRules.ZoneRadiusAt(65.0, start, s2);
            Assert.That(GMath.IsEqualApprox(mid, (start + 0.5) * 0.5), Is.True,
                GStr.Format("it closes evenly (half way at the middle of stage 2: %.2f m)", mid));
            Assert.That(RoundRules.ZoneRadiusAt(20.5, start, s2) < start, Is.True, "it starts closing in the first second of stage 2");
            // The farthest final spot (zone_final_for) moves less than the radius shrinks: nested circles.
            double hx = Facts.Float("map_builder.HX"), hz = Facts.Float("map_builder.HZ"), edge = Facts.Float("arena.ZONE_EDGE");
            var far = new GVec3((float)(hx - edge - 1.0), 0f, (float)(hz - edge - 1.0));
            bool nested = true;
            for (int i = 0; i < 90; i++)
            {
                double e = 20.0 + i;
                GVec3 c0 = RoundRules.ZoneCenterAt(e, from, far, s2);
                GVec3 c1 = RoundRules.ZoneCenterAt(e + 1.0, from, far, s2);
                nested = nested && c0.DistanceTo(c1) <= RoundRules.ZoneRadiusAt(e, start, s2) - RoundRules.ZoneRadiusAt(e + 1.0, start, s2);
            }
            Assert.That(nested, Is.True, "each later circle lies inside the earlier ones");
            // Stage 2 starts wide (a tuning from an estimate): about 1.1-1.15 x the hall's long side, so a fighter
            // standing at its spawn end stays inside until roughly the last 35-45 s (the final spot in the middle;
            // nearer or farther spots move that by some seconds).
            double longSide = hx * 2.0;
            Assert.That(start >= 1.1 * longSide && start <= 1.15 * longSide, Is.True,
                GStr.Format("stage 2 starts at %.1f m, %.2f x the hall's long side", start, start / longSide));
            var spawn = new GVec3((float)(-hx - 2.0), 0f, 0f);
            double outAt = -1.0;
            for (int i = 0; i < 1100; i++)
            {
                double e = i * 0.1;
                if (outAt < 0.0 && spawn.DistanceTo(RoundRules.ZoneCenterAt(e, from, from, s2)) > RoundRules.ZoneRadiusAt(e, start, s2))
                    outAt = e;
            }
            double left = RoundRules.FightTime(s2) - outAt;
            Assert.That(outAt > 0.0 && left >= 35.0 && left <= 45.0, Is.True,
                GStr.Format("the spawn end leaves the zone with %.0f s of stage 2 left", left));
            double r40 = RoundRules.ZoneRadiusAt(RoundRules.STAGE1_S + 41.0, start, s2);
            Assert.That(r40 > 0.5 * longSide && r40 < 0.7 * longSide, Is.True,
                GStr.Format("41 s into stage 2 the circle is still %.2f of the hall wide", r40 / longSide));
            Assert.That(GMath.IsEqualApprox(RoundRules.ZoneNext(5.0, s2), 15.0) && GMath.IsEqualApprox(RoundRules.ZoneNext(30.0, s2), 80.0),
                Is.True, "zone_next: to the closing in stage 1, to its end in stage 2");
        }

        /// round_rules_unit.gd _zone_start (round 8): the zone starts outside the walls (0.58 x the map's diagonal)
        /// and comes onto the whole-arena minimap (its view: the long side + 5 %) a while into stage 2, not at its
        /// first second.
        [Test]
        public void ZoneStart()
        {
            // (Godot: 0.58 x the diagonal, its circle in the hall half a minute after the horn; here a few seconds after it:
            // Tools/ported_from/flood_ring.txt)
            GRect2 mr = ZoneStartRect();
            double r0 = RoundRules.ZoneStartFor(mr, 47.0);
            Assert.That(GMath.IsEqualApprox(r0, RoundRules.ZONE_START_DIAG * mr.size.Length()), Is.True,
                GStr.Format("the zone starts at 0.457 x the map's diagonal (%.1f m)", r0));
            Assert.That(r0, Is.EqualTo(29.0).Within(0.05), "m, in CARGO CAGE");
            Assert.That(RoundRules.ZoneStartFor(mr, 47.0, false, 20.0), Is.EqualTo(r0), "a nearer farthest floor changes nothing");
            Assert.That(RoundRules.ZoneStartFor(mr, 47.0, false, 30.0), Is.EqualTo(30.0 + RoundRules.ZONE_BEYOND), "a farther one does");
            double halfView = Facts.ViewM(mr) * 0.5;
            double enter = -1.0;
            for (int i = 0; i < 900; i++)
            {
                double el = RoundRules.STAGE1_S + i * 0.1;
                if (RoundRules.ZoneRadiusAt(el, r0, RoundRules.STAGE2_S) < halfView)
                {
                    enter = i * 0.1;
                    break;
                }
            }
            Assert.That(enter >= 0.0 && enter <= 10.0, Is.True, GStr.Format("the circle reaches the minimap's sides %.0f s into stage 2", enter));
            Assert.That(RoundRules.ZoneStartFor(new GRect2(), 47.0) == 47.0, Is.True, "a map without a rect keeps its own start");
            Assert.That(RoundRules.ZoneStartFor(new GRect2(), 47.0, false, 60.0), Is.EqualTo(47.0));
            double own = Facts.Float("map_builder.ZONE_START_R");
            Assert.That(RoundRules.ZoneStartFor(mr, own, true) == own, Is.True,
                "from phone to phone the zone starts at the map's own radius: both draw the same circle");
            Assert.That(RoundRules.ZoneStartFor(mr, own, true, 60.0), Is.EqualTo(own));
        }

        /// round_rules_unit.gd _match_end (round 8): the match's end in steps; a win's VICTORY! sequence before the
        /// results, a loss's results 1-2 s after its band.
        [Test]
        public void MatchEnd()
        {
            var seq = new List<string>();
            for (int i = 0; i < 80; i++)
            {
                string st = RoundRules.MatchEndStep(i * 0.1, true);
                if (seq.Count == 0 || seq[seq.Count - 1] != st)
                    seq.Add(st);
            }
            Assert.That(seq, Is.EqualTo(new[] { "beat", "band", "word", "top", "results" }),
                "a win: beat, band, VICTORY!, band at the top, results (" + string.Join(", ", seq) + ")");
            Assert.That(GMath.IsEqualApprox(RoundRules.VICTORY_WORD_S, 1.5) && RoundRules.RESULTS_WIN_AT > RoundRules.VICTORY_TOP_AT, Is.True,
                "the big word stays 1.5 s, then the band at the top");
            var lost = new List<string>();
            for (int i = 0; i < 80; i++)
            {
                string st = RoundRules.MatchEndStep(i * 0.1, false);
                if (lost.Count == 0 || lost[lost.Count - 1] != st)
                    lost.Add(st);
            }
            Assert.That(lost, Is.EqualTo(new[] { "beat", "band", "results" }),
                "a loss: beat, the DEFEAT band, results (" + string.Join(", ", lost) + ")");
            double after = RoundRules.ResultsAt(false) - RoundRules.MATCH_BAND_AT;
            Assert.That(after >= 1.0 && after <= 2.0, Is.True, "a loss's results come 1-2 s after its band");
        }

        /// round_rules_unit.gd _break_steps: the break between rounds, its steps in order and 6 s, so a
        /// round without a pick starts about 11 s after the kill; the band's FINAL ROUND / MATCH POINT! line.
        [Test]
        public void BreakSteps()
        {
            var order = new List<string>();
            double at = 0.0;
            while (at < 12.0)
            {
                string st = RoundRules.BreakStep(at);
                if (order.Count == 0 || order[order.Count - 1] != st)
                    order.Add(st);
                at += 0.05;
            }
            Assert.That(order, Is.EqualTo(new[] { "beat", "result", "score", "band", "done" }),
                "the break: a beat, the result, the score plates, the round band (" + string.Join(", ", order) + ")");
            Assert.That(RoundRules.BREAK_RESULT_AT >= 1.0 && RoundRules.BREAK_RESULT_AT <= 3.0, Is.True, "the result band comes after a short beat");
            Assert.That(RoundRules.BREAK_S >= 5.5 && RoundRules.BREAK_S <= 6.5 && Facts.Float("arena.BREAK_TIME") == RoundRules.BREAK_S, Is.True,
                "the break lasts 6 s, the arena's break too");
            Assert.That(RoundRules.BREAK_SCORE_AT - RoundRules.BREAK_RESULT_AT, Is.GreaterThanOrEqualTo(1.3), "time to read the result");
            Assert.That(RoundRules.BREAK_BAND_AT - RoundRules.BREAK_SCORE_AT, Is.GreaterThanOrEqualTo(2.0), "time to read the scores");
            Assert.That(RoundRules.BREAK_BAND_AT - RoundRules.BREAK_TICK_AT, Is.GreaterThanOrEqualTo(1.3), "and the new one");
            Assert.That(RoundRules.BREAK_S - RoundRules.BREAK_BAND_AT, Is.GreaterThanOrEqualTo(1.3 - 1e-9), "time to read the next round's band");
            double toGo = RoundRules.BREAK_S + Facts.Float("arena.PREP_SHORT");
            Assert.That(toGo >= 10.5 && toGo <= 11.5, Is.True, GStr.Format("a round without a pick starts about 11 s after the kill (%.1f s)", toGo));
            Assert.That(RoundRules.BreakStep(RoundRules.BREAK_S - 0.01) == "band" && RoundRules.BreakStep(RoundRules.BREAK_BAND_AT - 0.01) == "score",
                Is.True, "the next round's band closes the break, before the prep");
            Assert.That(RoundRules.BreakScore(RoundRules.BREAK_SCORE_AT + 0.1, 2, 3) == 2 && RoundRules.BreakScore(RoundRules.BREAK_TICK_AT, 2, 3) == 3
                && RoundRules.BREAK_TICK_AT > RoundRules.BREAK_SCORE_AT && RoundRules.BREAK_TICK_AT < RoundRules.BREAK_BAND_AT, Is.True,
                "the winner's number counts up on the plates, from the old score");
            Assert.That(RoundRules.RoundSub(9, 9, 4, 4, 5) == "FINAL ROUND" && RoundRules.RoundSub(6, 9, 4, 1, 5) == "MATCH POINT!"
                && RoundRules.RoundSub(3, 9, 1, 1, 5) == "" && RoundRules.RoundSub(2, 1, 0, 0, 1) == "", Is.True,
                "the band's FINAL ROUND / MATCH POINT! line");
        }

        /// round_rules_unit.gd _cooldown, its RoundRules checks: a gun picked for a pair of rounds rests for the next
        /// 4 rounds (4 ROUNDS, then 2), whoever picked it; both phones replace a pick that breaks it alike, and a
        /// phone back from being away gets the same cooldowns from the "sync" text.
        [Test]
        public void Cooldown()
        {
            var guns = new List<string> { "ar", "smg", "lever", "sg" };
            var picks = new Dictionary<long, string> { { 1, "ar" } };
            Assert.That(RoundRules.PickRoundOf(1) == 1 && RoundRules.PickRoundOf(2) == 1 && RoundRules.PickRoundOf(4) == 3, Is.True,
                "a pick holds for a pair of rounds");
            Assert.That(RoundRules.CooldownLeft("ar", 3, picks) == 4 && RoundRules.CooldownLeft("ar", 5, picks) == 2
                && RoundRules.CooldownLeft("ar", 7, picks) == 0, Is.True, "a gun picked for rounds 1-2 rests 4 rounds, then 2, then is free");
            Assert.That(RoundRules.CooldownLeft("smg", 3, picks) == 0 && RoundRules.CooldownLeft("ar", 1, picks) == 0, Is.True,
                "other guns are free, and a pick does not block its own round");
            picks[3] = "smg";
            Dictionary<string, long> cd = RoundRules.Cooldowns(guns, 5, picks);
            Assert.That(cd, Is.EquivalentTo(new Dictionary<string, long> { { "ar", 2 }, { "smg", 4 } }),
                "both sides' picks rest, whoever picked (" + Show(cd) + ")");
            Assert.That(RoundRules.LegalPick("ar", guns, 5, picks) == "lever" && RoundRules.LegalPick("sg", guns, 5, picks) == "sg", Is.True,
                "a pick that breaks the cooldown becomes the first free gun");
            Assert.That(RoundRules.LegalPick("nuke", guns, 5, picks) == "lever", Is.True, "an unknown gun becomes the first free gun");
            // Both phones: the same picks give the same answer, and the "sync" text carries them over.
            Dictionary<long, string> other = RoundRules.PicksFromText(RoundRules.PicksText(picks), guns);
            Assert.That(other, Is.EquivalentTo(picks), "the other phone works the cooldowns out alike (" + RoundRules.PicksText(picks) + ")");
            Assert.That(RoundRules.Cooldowns(guns, 5, other), Is.EquivalentTo(cd),
                "the other phone works the cooldowns out alike (" + RoundRules.PicksText(picks) + ")");
            Assert.That(RoundRules.PicksFromText("1:ar,x:smg,3:nuke,200:sg", guns), Is.EquivalentTo(new Dictionary<long, string> { { 1, "ar" } }),
                "a sync text keeps only real rounds and guns");
            Assert.That(RoundRules.PickerRows(9, true), Is.EqualTo(new[] { true, true, false, false, true, true, false, false, true }),
                "the ROUNDS strip: the picks alternate by pair");
            Assert.That(RoundRules.PickerRows(4, false), Is.EqualTo(new[] { false, false, true, true }),
                "the ROUNDS strip: the picks alternate by pair");
        }

        /// round_rules_unit.gd _pick_panel, its RoundRules check: the pick panel's header names the pair of rounds
        /// the pick holds for.
        [Test]
        public void PickPanel()
        {
            Assert.That(RoundRules.PickSpan(1, 9) == "ROUNDS 1-2" && RoundRules.PickSpan(4, 9) == "ROUNDS 3-4"
                && RoundRules.PickSpan(9, 9) == "ROUND 9" && RoundRules.PickSpan(1, 1) == "ROUND 1", Is.True,
                "the pick covers a pair of rounds (the last one alone)");
        }

        // --- beyond round_rules_unit.gd: what the C# API adds ---------------------------------------------------------

        /// The picks a phone gets back from a sync text keep the text's order, as Godot's dictionary does, and a round
        /// the text names twice keeps its first place with the later gun; Cooldowns lists the guns in the options'
        /// order. (The golden checks every order; this names the rule.)
        [Test]
        public void ResultsKeepGodotsOrder()
        {
            var guns = new List<string> { "ar", "smg", "lever", "sg" };
            Dictionary<long, string> back = RoundRules.PicksFromText("5:sg,1:ar,3:smg,1:lever", guns);
            Assert.That(new List<long>(back.Keys), Is.EqualTo(new[] { 5L, 1L, 3L }));
            Assert.That(back[1], Is.EqualTo("lever"));
            Assert.That(RoundRules.PicksText(back), Is.EqualTo("1:lever,3:smg,5:sg"), "the sync text sorts the rounds");
            var picks = new Dictionary<long, string> { { 1, "sg" }, { 3, "ar" } };
            Dictionary<string, long> cd = RoundRules.Cooldowns(new List<string> { "ar", "smg", "sg" }, 5, picks);
            Assert.That(new List<string>(cd.Keys), Is.EqualTo(new[] { "ar", "sg" }));
        }

        /// ZoneStartFor's `online` is false when left out, as round_rules.gd's default.
        [Test]
        public void OnlineIsOffUnlessGiven()
        {
            GRect2 mr = ZoneStartRect();
            Assert.That(RoundRules.ZoneStartFor(mr, 47.0), Is.EqualTo(RoundRules.ZoneStartFor(mr, 47.0, false)));
            Assert.That(RoundRules.ZoneStartFor(mr, 47.0), Is.Not.EqualTo(47.0));
        }

        static string Show(Dictionary<string, long> d)
        {
            var parts = new List<string>();
            foreach (KeyValuePair<string, long> kv in d)
                parts.Add(kv.Key + ": " + kv.Value.ToString(CultureInfo.InvariantCulture));
            return "{" + string.Join(", ", parts) + "}";
        }

        /// round_rules.json's facts: what round_rules_unit.gd reads of the game's other scripts, as Godot worked it
        /// out with the game's own code at the pin.
        static class Facts
        {
            const string FILE = "round_rules.json";

            /// A constant of arena.gd or map_builder.gd ("arena.ROUND_TIME").
            public static double Float(string name)
            {
                foreach (List<object> row in RulesGolden.Rows(FILE, "facts"))
                {
                    if ((string)row[0] == name)
                        return (double)RulesGolden.Value(row[2]);
                }
                throw new KeyNotFoundException("round_rules.json has no fact " + name);
            }

            /// HudMinimap.view_m(mr) for the rect Godot worked it out for (round_rules_unit.gd _zone_start's).
            public static double ViewM(GRect2 mr)
            {
                foreach (List<object> row in RulesGolden.Rows(FILE, "facts"))
                {
                    if ((string)row[0] == "hud_minimap.view_m" && RulesGolden.Same(RulesGolden.Value(row[1]), mr))
                        return (double)RulesGolden.Value(row[2]);
                }
                throw new KeyNotFoundException("round_rules.json has no view_m for " + RulesGolden.Show(mr));
            }

            /// HudDraw.time_text(seconds) as Godot gave it for these very seconds: the stage clock values
            /// _stage_clock shows, which Godot's stage_left worked out. A port whose StageLeft gives other seconds
            /// finds no text here, and its check fails.
            public static string TimeText(double seconds)
            {
                foreach (List<object> row in RulesGolden.Rows(FILE, "facts"))
                {
                    if ((string)row[0] == "hud_draw.time_text" && RulesGolden.Same(RulesGolden.Value(row[1]), seconds))
                        return (string)RulesGolden.Value(row[2]);
                }
                return "(Godot's stage_left never gave " + RulesGolden.Show(seconds) + ")";
            }
        }
    }
}
