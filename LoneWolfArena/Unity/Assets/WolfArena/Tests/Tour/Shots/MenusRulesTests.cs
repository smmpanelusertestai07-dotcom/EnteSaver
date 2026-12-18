// The tours lane (STEP 2): the MENUS tour's engine-free half (MenusRules: tests/shots_menus.gd main 8dca1cd): its PNG
// names in the Godot tour's order, its lines, the results it builds (_sample, the stub scoreboard's rows), the picture
// help's checks, the honour cases, and the texts and numbers its checks compare. NUnit, WolfArena.Core only.
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Tour.Tests
{
    public class MenusRulesTests
    {
        [Test]
        public void TheShotsAreTheGodotToursInItsOrder()
        {
            Assert.That(MenusRules.SHOTS.Count, Is.EqualTo(52));
            Assert.That(MenusRules.SHOTS.Distinct().Count(), Is.EqualTo(MenusRules.SHOTS.Count), "each PNG name once");
            Assert.That(MenusRules.SHOTS.Take(4), Is.EqualTo(new[] { "m01_loading", "m02a_name_prompt", "m02_lobby", "m02b_select_mode" }));
            Assert.That(MenusRules.SHOTS.Skip(4).Take(8), Is.EqualTo(new[]
            {
                "m02h_help_lonewolf_1", "m02h_help_lonewolf_2", "m02h_help_lonewolf_3", "m02h_help_lonewolf_4",
                "m02h_help_training_1", "m02h_help_training_2", "m02h_help_training_3", "m02h_help_training_4",
            }));
            Assert.That(MenusRules.SHOTS[12], Is.EqualTo("m02c_lobby_lone_wolf"));
            Assert.That(MenusRules.SHOTS.IndexOf("m04_how_to_play"), Is.GreaterThan(MenusRules.SHOTS.IndexOf("m11d_settings_delete_ask")));
            Assert.That(MenusRules.SHOTS.IndexOf("m12b_quit_dialog"), Is.LessThan(MenusRules.SHOTS.IndexOf("m13b_match_loading_online")));
            Assert.That(MenusRules.SHOTS.IndexOf("m13c_online_called_off"), Is.LessThan(MenusRules.SHOTS.IndexOf("m13_match_loading")));
            Assert.That(MenusRules.SHOTS.Skip(42), Is.EqualTo(new[]
            {
                "m16_results_victory", "m16b_results_victory_tables", "m16_results_defeat", "m16b_results_defeat_tables",
                "m16_results_draw", "m16b_results_draw_tables", "m16_results_invalid", "m16b_results_invalid_tables",
                "m16_results_online", "m16b_results_online_tables",
            }));
            foreach (string name in MenusRules.SHOTS)
                Assert.That(name, Does.Match("^m[0-9]{2}[a-z]?_[a-z0-9_]+$"), name);
        }

        [Test]
        public void InOrderTakesSavedNamesInTheToursOrderOnly()
        {
            Assert.That(MenusRules.InOrder(Array.Empty<string>()), Is.True);
            Assert.That(MenusRules.InOrder(MenusRules.SHOTS), Is.True);
            Assert.That(MenusRules.InOrder(new[] { "m01_loading", "m02_lobby", "m16b_results_online_tables" }), Is.True, "a run that skips PNGs");
            Assert.That(MenusRules.InOrder(new[] { "m02_lobby", "m01_loading" }), Is.False, "out of order");
            Assert.That(MenusRules.InOrder(new[] { "m02_lobby", "m02_lobby" }), Is.False, "twice");
            Assert.That(MenusRules.InOrder(new[] { "m99_nothing" }), Is.False, "not the tour's");
            Assert.That(MenusRules.InOrder(null), Is.True);
        }

        [Test]
        public void TheLinesAreTheGodotToursAndTheirParsersTakeThemBack()
        {
            Assert.That(MenusRules.CheckLine(true, "boot loading finishes"), Is.EqualTo("ok   boot loading finishes"));
            Assert.That(MenusRules.CheckLine(false, "boot loading finishes"), Is.EqualTo("FAIL boot loading finishes"));
            Assert.That(MenusRules.DoneLine(3), Is.EqualTo("MENUS TOUR DONE fails=3"));
            Assert.That(MenusRules.IsDoneLine("MENUS TOUR DONE fails=12", out long n), Is.True);
            Assert.That(n, Is.EqualTo(12));
            Assert.That(MenusRules.IsDoneLine("MENUS TOUR DONE fails=", out _), Is.False);
            Assert.That(MenusRules.IsDoneLine("MENUS TOUR DONE fails=-1", out _), Is.False);
            Assert.That(MenusRules.IsDoneLine("ok   MENUS TOUR DONE fails=0", out _), Is.False);
            Assert.That(MenusRules.IsDoneLine(null, out _), Is.False);

            string skip = MenusRules.Skipped("lineup", "ADD opens FRIENDS on PLAYERS (the players online)");
            Assert.That(skip, Is.EqualTo("skipped: TODO(lineup) ADD opens FRIENDS on PLAYERS (the players online)"));
            Assert.That(MenusRules.IsSkip(skip, out string lane), Is.True);
            Assert.That(lane, Is.EqualTo("lineup"));
            string shot = MenusRules.SkippedShot("matchmake", "m02d_lone_wolf_start", "the QUICK MATCH search tab");
            Assert.That(shot, Is.EqualTo("skipped: TODO(matchmake) m02d_lone_wolf_start.png: the QUICK MATCH search tab"));
            Assert.That(MenusRules.IsSkip(shot, out lane), Is.True);
            Assert.That(lane, Is.EqualTo("matchmake"));
            Assert.That(MenusRules.IsSkip("skipped: TODO() x", out _), Is.False);
            Assert.That(MenusRules.IsSkip("FAIL skipped: TODO(a) b", out _), Is.False);
            Assert.That(MenusRules.LANES, Is.EquivalentTo(new[] { "lineup", "matchmake", "duelnet" }));

            Assert.That(MenusRules.NO_RENDERER, Does.StartWith(MenusRules.NO_RENDERER_PREFIX));
            Assert.That(MenusRules.NoRenderer("x"), Is.EqualTo("menus: no renderer: not checked: x"));
            Assert.That(MenusRules.Note("x"), Is.EqualTo("menus: x"));
            Assert.That(MenusRules.StrayQuit("the SETTINGS' X"), Does.StartWith(MenusRules.NOTE_PREFIX).And.EndWith("then the SETTINGS' X"));
            foreach (string line in new[] { MenusRules.NO_RENDERER, MenusRules.Note("x"), MenusRules.StrayQuit("y") })
            {
                Assert.That(MenusRules.IsSkip(line, out _), Is.False, line);
                Assert.That(MenusRules.IsDoneLine(line, out _), Is.False, line);
            }
        }

        [Test]
        public void TheTextsTheChecksCompare()
        {
            Assert.That(MenusRules.MatchChips(5), Is.EqualTo("FIRST TO 5|1 VS BOT|BOT: NORMAL"));
            Assert.That(MenusRules.FirstTo(5), Is.EqualTo("FIRST TO 5 ROUNDS"));
            Assert.That(MenusRules.LONG_NAME.Length, Is.EqualTo(MenusRules.NAME_MAX));
            Assert.That(MenusRules.HelpShot("training", 3), Is.EqualTo("m02h_help_training_3"));
            Assert.That(MenusRules.ResultsShot("draw"), Is.EqualTo("m16_results_draw"));
            Assert.That(MenusRules.TablesShot("draw"), Is.EqualTo("m16b_results_draw_tables"));
            Assert.That(MenusRules.Luminance(1.0, 1.0, 1.0), Is.EqualTo(1.0).Within(1e-12));
            Assert.That(MenusRules.Luminance(0.0, 1.0, 0.0), Is.EqualTo(0.7152).Within(1e-12));
            Assert.That(MenusRules.ArrayText(Array.Empty<string>()), Is.EqualTo("[]"));
            Assert.That(MenusRules.ArrayText(new[] { "BOT: NORMAL", "1 VS BOT" }), Is.EqualTo("[\"BOT: NORMAL\", \"1 VS BOT\"]"));
            Assert.That(new[] { MenusRules.PageBy(0), MenusRules.PageBy(1), MenusRules.PageBy(2), MenusRules.PageBy(3), MenusRules.PageBy(7) },
                Is.EqualTo(new[] { "", "a swipe", "its dot", "the arrow", "the arrow" }));
        }

        [Test]
        public void ThePictureHelpsChecksAreTheGodotToursWords()
        {
            // (tests/shots_menus.gd _tour_mode_help, for LONE WOLF's four pages: page 2 by a swipe, 3 by its dot, 4 by
            // the arrow, a PNG after each)
            Assert.That(MenusRules.HelpOpens("lonewolf", 4),
                Is.EqualTo("the ? opens lonewolf's picture help on page 1 of 4 (the mode is not picked)"));
            Assert.That(MenusRules.HelpDots(4), Is.EqualTo("4 page dots; no page before the first"));
            Assert.That(new[] { MenusRules.HelpTurned("lonewolf", 1), MenusRules.HelpTurned("lonewolf", 2), MenusRules.HelpTurned("training", 3) },
                Is.EqualTo(new[] { "lonewolf help: page 2 by a swipe", "lonewolf help: page 3 by its dot", "training help: page 4 by the arrow" }));
            Assert.That(MenusRules.HELP_LAST, Is.EqualTo("no page after the last"));
            Assert.That(MenusRules.HELP_BACK, Is.EqualTo("the back arrow turns back a page"));
            Assert.That(Enumerable.Range(1, MenusRules.HELP_PAGES).Select(p => MenusRules.HelpShot("lonewolf", p)),
                Is.EqualTo(new[] { "m02h_help_lonewolf_1", "m02h_help_lonewolf_2", "m02h_help_lonewolf_3", "m02h_help_lonewolf_4" }));
        }

        [Test]
        public void TheSamplesAreTheResultsTheGodotTourBuilds()
        {
            Func<string, string> names = m => m == "lonewolf" ? "LONE WOLF" : "TRAINING GROUND";
            GDict v = MenusRules.Sample("victory", names, "AR");
            Assert.That(v.Get("won"), Is.EqualTo(true));
            Assert.That(v.Get("kills"), Is.EqualTo(5L));
            Assert.That(v.Get("damage"), Is.EqualTo(1176L));
            Assert.That(v.Get("score_player"), Is.EqualTo(5L));
            Assert.That(v.Get("score_bot"), Is.EqualTo(2L));
            Assert.That(v.Get("hp_left"), Is.EqualTo(112L));
            Assert.That(v.Get("xp"), Is.EqualTo(330L));
            Assert.That(v.Get("taken"), Is.EqualTo(88L));
            Assert.That(v.Get("enemy"), Is.EqualTo("BOT VIPER"));
            Assert.That(v.Get("mode"), Is.EqualTo("TRAINING GROUND"));
            Assert.That(v.Get("mode_id"), Is.EqualTo("training"));
            Assert.That(v.Get("difficulty"), Is.EqualTo("NORMAL"));
            Assert.That(v.Get("enemy_id"), Is.EqualTo(""));
            Assert.That(v.Get("weapon"), Is.EqualTo("AR"));
            Assert.That(v.Get("accuracy"), Is.EqualTo(46.7));
            Assert.That(v.Get("time"), Is.EqualTo(412.0));

            GDict d = MenusRules.Sample("defeat", names, "AR");
            Assert.That(d.Get("won"), Is.EqualTo(false));
            Assert.That(d.Get("hp_left"), Is.EqualTo(0L));
            Assert.That(d.Get("taken"), Is.EqualTo(200L));
            Assert.That(MenusRules.Sample("draw", names, "AR").Get("draw"), Is.EqualTo(true));
            Assert.That(MenusRules.Sample("invalid", names, "AR").Get("invalid"), Is.EqualTo(true));

            GDict o = MenusRules.Sample("online", names, "AR");
            Assert.That(o.Get("won"), Is.EqualTo(true));
            Assert.That(o.Get("enemy"), Is.EqualTo(MenusRules.ONLINE_OPPONENT));
            Assert.That(o.Get("mode"), Is.EqualTo("LONE WOLF"));
            Assert.That(o.Get("mode_id"), Is.EqualTo("lonewolf"));
            Assert.That(o.Get("difficulty"), Is.EqualTo("ONLINE"));
            Assert.That(GV.Str(o.Get("enemy_id")), Does.Match("^[0-9a-f]{32}$"));
            Assert.That(o.Get("enemy_id"), Is.EqualTo(GStr.Left(GStr.Sha256Text("shadowhunter77"), 32)));

            Assert.That(MenusRules.KINDS, Is.EqualTo(new[] { "victory", "defeat", "draw", "invalid", "online" }));
            Assert.Throws<ArgumentException>(() => MenusRules.Sample("tie", names, "AR"));
            Assert.That(MenusRules.Sample("victory", null, "AR").Get("mode"), Is.EqualTo("training"), "no names: the mode's id");
        }

        [Test]
        public void TheStubScoreboardGivesThePlayerThenTheOpponent()
        {
            List<GDict> rows = MenusRules.ScoreRows(MenusRules.Sample("defeat", m => m, "AR"));
            Assert.That(rows.Count, Is.EqualTo(2));
            Assert.That(rows[0].Get("name"), Is.EqualTo("ROOKIE"));
            Assert.That(rows[0].Get("me"), Is.EqualTo(true));
            Assert.That(rows[0].Get("alive"), Is.EqualTo(false), "the defeat leaves the player no HP");
            Assert.That(rows[0].Get("rounds"), Is.EqualTo(2L));
            Assert.That(rows[0].Get("accuracy"), Is.EqualTo(47L));
            Assert.That(rows[1].Get("name"), Is.EqualTo("BOT VIPER"));
            Assert.That(rows[1].Get("me"), Is.EqualTo(false));
            Assert.That(rows[1].Get("alive"), Is.EqualTo(true));
            Assert.That(rows[1].Get("hp"), Is.EqualTo(64L));
            Assert.That(rows[1].Get("kills"), Is.EqualTo(5L));
            Assert.That(rows[1].Get("damage"), Is.EqualTo(1000L));
            Assert.That(rows[1].Get("headshots"), Is.EqualTo(2L));
            Assert.That(rows[1].Get("rounds"), Is.EqualTo(5L));
            Assert.That(rows[1].Get("weapon"), Is.EqualTo("AR"));
            List<GDict> online = MenusRules.ScoreRows(MenusRules.Sample("online", m => m, "AR"));
            Assert.That(online[1].Get("name"), Is.EqualTo(MenusRules.ONLINE_OPPONENT));
            Assert.That(online[1].Get("alive"), Is.EqualTo(false), "the online opponent was beaten");
            Assert.Throws<ArgumentException>(() => MenusRules.ScoreRows(new GDict { { "kind", "tie" } }));
        }

        [Test]
        public void TheHonourCasesAreTheGodotToursFive()
        {
            var cases = MenusRules.HonourCases();
            Assert.That(cases.Select(c => c.honour), Is.EqualTo(new[] { "SHARPSHOOTER", "UNTOUCHABLE", "CLUTCH", "FIGHTER", "FIGHTER" }));
            Assert.That(cases.Select(c => c.what), Is.EqualTo(new[]
            {
                "honour SHARPSHOOTER", "honour UNTOUCHABLE", "honour CLUTCH", "no CLUTCH without a win", "honour FIGHTER",
            }));
            Assert.That(cases[2].result.Get("won"), Is.EqualTo(true));
            Assert.That(cases[3].result.Get("won"), Is.EqualTo(false));
        }
    }
}
