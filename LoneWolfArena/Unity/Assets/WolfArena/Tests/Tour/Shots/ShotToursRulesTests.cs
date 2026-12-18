// sp-fixnow R6-2: the engine-free halves of the RESULTS tour (ResultsTourRules: tests/shots_results.gd) and the SETTINGS
// tour (SettingsTourRules: tests/shots_settings.gd), both at pin 524c5cd: their PNG names in the Godot tours' order,
// their lines and verdicts, the results the results tour builds (_sample, the stub scoreboard's rows), the settings
// tour's pages and the HUD layout it saves. Values typed from the Godot tours (unit tests). NUnit, WolfArena.Core only
// (dotnet runs them too: Dotnet/WolfArena.Tour.Tests).
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Tour.Tests
{
    public class ShotToursRulesTests
    {
        static string ModeName(string m) => m == "lonewolf" ? "LONE WOLF" : m == "training" ? "TRAINING GROUND" : m;

        static GDict Sample(string kind) => ResultsTourRules.Sample(kind, ModeName, "ASSAULT RIFLE");

        // ------------------------------------------------------------------ the RESULTS tour

        [Test]
        public void TheResultsShotsAreBothPagesOfEachKindInTheToursOrder()
        {
            Assert.That(ResultsTourRules.SCRIPT, Is.EqualTo("res://tests/shots_results.gd"));
            Assert.That(ResultsTourRules.KINDS, Is.EqualTo(new[] { "victory", "defeat", "draw", "squad", "online", "left" }));
            Assert.That(ResultsTourRules.SHOTS, Is.EqualTo(new[]
            {
                "res_victory_1", "res_victory_2", "res_defeat_1", "res_defeat_2", "res_draw_1", "res_draw_2",
                "res_squad_1", "res_squad_2", "res_online_1", "res_online_2", "res_left_1", "res_left_2",
            }));
            Assert.That(ResultsTourRules.PageShot("draw", 2), Is.EqualTo("res_draw_2"));
        }

        [Test]
        public void TheResultsLinesAndVerdictAreTheGodotToursWords()
        {
            Assert.That(ResultsTourRules.CheckLine(true, "x"), Is.EqualTo("ok   x"));
            Assert.That(ResultsTourRules.CheckLine(false, "x"), Is.EqualTo("FAIL x"));
            Assert.That(ResultsTourRules.DoneLine(0), Is.EqualTo("RESULTS TOUR DONE fails=0"));
            Assert.That(ResultsTourRules.DoneLine(4), Does.StartWith(ResultsTourRules.DONE_PREFIX));
            Assert.That(ResultsTourRules.Verdict(0), Is.EqualTo(0));
            Assert.That(ResultsTourRules.Verdict(1), Is.EqualTo(1));
            Assert.That(ResultsTourRules.Verdict(5), Is.EqualTo(1), "shots_results.gd returns 1 or 0, not the count");
            Assert.That(ResultsTourRules.OnPage1("victory"), Is.EqualTo("victory: the results open on page 1"));
            Assert.That(ResultsTourRules.HeroAndPlate("squad"), Is.EqualTo("squad: page 1 has the character and its plate"));
            Assert.That(ResultsTourRules.ContinueNoLobby("draw"), Is.EqualTo("draw: CONTINUE, no LOBBY on page 1"));
            Assert.That(ResultsTourRules.ContinueOpens("left"), Is.EqualTo("left: CONTINUE opens page 2 with LOBBY"));
            Assert.That(ResultsTourRules.TwoSides("online", "WOLVES", "HAWKS"), Is.EqualTo("online: two side names (WOLVES / HAWKS)"));
            Assert.That(ResultsTourRules.BackToPage1("defeat"), Is.EqualTo("defeat: back on page 2 goes back to page 1"));
        }

        [Test]
        public void EachSampleIsTheGodotToursResultWithItsKeysInOrder()
        {
            var keys = new[]
            {
                "kind", "won", "draw", "invalid", "kills", "damage", "headshots", "accuracy", "time", "xp", "deaths", "enemy",
                "mode", "mode_id", "map", "weapon", "score_player", "score_bot", "hp_left", "difficulty", "taken", "enemy_id",
                "opponent_left",
            };
            // [your rounds, theirs, your kills, damage, headshots, HP left, XP]
            var numbers = new Dictionary<string, long[]>
            {
                { "victory", new long[] { 5, 2, 5, 1176, 3, 112, 330 } },
                { "defeat", new long[] { 2, 5, 2, 537, 1, 0, 74 } },
                { "draw", new long[] { 4, 4, 4, 912, 1, 84, 150 } },
                { "squad", new long[] { 4, 2, 6, 1420, 2, 96, 420 } },
                { "online", new long[] { 5, 3, 5, 1214, 3, 96, 330 } },
                { "left", new long[] { 2, 1, 2, 400, 0, 160, 220 } },
            };
            foreach (string kind in ResultsTourRules.KINDS)
            {
                GDict r = Sample(kind);
                bool online = kind == "online" || kind == "left";
                bool won = kind != "defeat" && kind != "draw";
                long[] n = numbers[kind];
                if (kind != "squad")
                    Assert.That(r.Keys(), Is.EqualTo(keys), kind);
                Assert.That(r["kind"], Is.EqualTo(kind));
                Assert.That(r["won"], Is.EqualTo(won), kind);
                Assert.That(r["draw"], Is.EqualTo(kind == "draw"), kind);
                Assert.That(r["invalid"], Is.EqualTo(false), kind);
                Assert.That(new[] { r["score_player"], r["score_bot"], r["kills"], r["damage"], r["headshots"], r["hp_left"], r["xp"] },
                    Is.EqualTo(n.Cast<object>().ToArray()), kind);
                Assert.That(r["accuracy"], Is.EqualTo(46.7), kind);
                Assert.That(r["time"], Is.EqualTo(412.0), kind);
                Assert.That(r["deaths"], Is.EqualTo(won ? 2L : 5L), kind);
                Assert.That(r["taken"], Is.EqualTo(won ? 88L : 200L), kind);
                Assert.That(r["map"], Is.EqualTo("CARGO CAGE"), kind);
                Assert.That(r["weapon"], Is.EqualTo("ASSAULT RIFLE"), kind);
                Assert.That(r["difficulty"], Is.EqualTo(online ? "ONLINE" : "NORMAL"), kind);
                Assert.That(r["opponent_left"], Is.EqualTo(kind == "left"), kind);
                if (kind == "squad")
                    continue;
                Assert.That(r["enemy"], Is.EqualTo(online ? "SHADOWHUNTER77" : "BOT VIPER"), kind);
                Assert.That(r["mode_id"], Is.EqualTo(online ? "lonewolf" : "training"), kind);
                Assert.That(r["mode"], Is.EqualTo(online ? "LONE WOLF" : "TRAINING GROUND"), kind);
                Assert.That(r["enemy_id"], Is.EqualTo(online ? GStr.Left(GStr.Sha256Text("shadowhunter77"), 32) : ""), kind);
            }
            Assert.That(((string)Sample("online")["enemy_id"]).Length, Is.EqualTo(32));
            Assert.Throws<ArgumentException>(() => Sample("invalid"), "shots_results.gd has no INVALID result");
            Assert.Throws<ArgumentException>(() => Sample(null));
        }

        [Test]
        public void TheSquadSampleMergesItsTeamOverTheWinAsGodotsMergeDoes()
        {
            GDict r = Sample("squad");
            Assert.That(r.Keys().Take(23).ToArray(), Is.EqualTo(new[]
            {
                "kind", "won", "draw", "invalid", "kills", "damage", "headshots", "accuracy", "time", "xp", "deaths", "enemy",
                "mode", "mode_id", "map", "weapon", "score_player", "score_bot", "hp_left", "difficulty", "taken", "enemy_id",
                "opponent_left",
            }), "the replaced keys stay where they were");
            Assert.That(r.Keys().Skip(23).ToArray(), Is.EqualTo(new[] { "team", "team_size", "rows", "knocks", "revives", "bots", "online" }));
            Assert.That(r["mode"], Is.EqualTo("SQUAD"));
            Assert.That(r["mode_id"], Is.EqualTo("squad"));
            Assert.That(r["enemy"], Is.EqualTo("ORANGE TEAM"));
            Assert.That(r["enemy_id"], Is.EqualTo(""), "the sample's online flag is the LONE WOLF results' only");
            Assert.That(r["team"], Is.EqualTo(true));
            Assert.That(r["team_size"], Is.EqualTo(4L));
            Assert.That(r["knocks"], Is.EqualTo(5L));
            Assert.That(r["revives"], Is.EqualTo(1L));
            Assert.That(r["bots"], Is.EqualTo(7L));
            Assert.That(r["online"], Is.EqualTo(false));
            var rows = (List<object>)r["rows"];
            Assert.That(rows.Count, Is.EqualTo(8));
            var names = new[] { "ROOKIE", "KAI", "NOVA", "REX", "ONYX", "TITAN", "ZED", "BLAZE" };
            long[] kills = { 6, 3, 2, 1, 2, 1, 1, 0 };
            long[] deaths = { 1, 2, 2, 3, 4, 4, 4, 4 };
            long[] knocks = { 5, 2, 2, 1, 2, 1, 1, 0 };
            long[] revives = { 1, 2, 0, 1, 0, 1, 0, 0 };
            long[] damage = { 1420, 860, 702, 455, 690, 540, 320, 110 };
            long[] heads = { 2, 1, 0, 0, 1, 0, 0, 0 };
            for (int i = 0; i < 8; i++)
            {
                var row = (GDict)rows[i];
                Assert.That(row.Keys(), Is.EqualTo(new[]
                {
                    "name", "me", "ally", "team", "slot", "status", "bot", "kills", "deaths", "knocks", "revives", "damage",
                    "headshots", "accuracy", "hp", "alive",
                }), "row " + i);
                Assert.That(row["name"], Is.EqualTo(names[i]));
                Assert.That(row["me"], Is.EqualTo(i == 0));
                Assert.That(row["ally"], Is.EqualTo(i < 4));
                Assert.That(row["team"], Is.EqualTo(i < 4 ? 0L : 1L));
                Assert.That(row["slot"], Is.EqualTo((long)i));
                Assert.That(row["status"], Is.EqualTo(i < 6 ? "up" : "down"));
                Assert.That(row["bot"], Is.EqualTo(i > 0));
                Assert.That(new[] { row["kills"], row["deaths"], row["knocks"], row["revives"], row["damage"], row["headshots"] },
                    Is.EqualTo(new object[] { kills[i], deaths[i], knocks[i], revives[i], damage[i], heads[i] }), "row " + i);
                Assert.That(row["accuracy"], Is.EqualTo(38L));
                Assert.That(row["hp"], Is.EqualTo(96L));
                Assert.That(row["alive"], Is.EqualTo(i < 6));
            }
        }

        [Test]
        public void TheStubScoreboardGivesThePlayerThenTheBeatenOrWinningOpponent()
        {
            List<GDict> won = ResultsTourRules.ScoreRows(Sample("victory"));
            Assert.That(won.Count, Is.EqualTo(2));
            Assert.That(won[0].Keys(), Is.EqualTo(new[] { "name", "me", "hp", "kills", "damage", "headshots", "accuracy", "deaths" }));
            Assert.That(won[1].Keys(), Is.EqualTo(won[0].Keys()));
            Assert.That(new[] { won[0]["name"], won[0]["me"], won[0]["hp"], won[0]["kills"], won[0]["damage"], won[0]["headshots"],
                won[0]["accuracy"], won[0]["deaths"] }, Is.EqualTo(new object[] { "ROOKIE", true, 112L, 5L, 1176L, 3L, 47L, 2L }));
            Assert.That(new[] { won[1]["name"], won[1]["me"], won[1]["hp"], won[1]["kills"], won[1]["damage"], won[1]["headshots"],
                won[1]["accuracy"], won[1]["deaths"] }, Is.EqualTo(new object[] { "BOT VIPER", false, 0L, 2L, 652L, 1L, 31L, 5L }));
            List<GDict> lost = ResultsTourRules.ScoreRows(Sample("defeat"));
            Assert.That(lost[0]["deaths"], Is.EqualTo(5L));
            Assert.That(lost[1]["hp"], Is.EqualTo(64L), "the opponent who won keeps 64 HP");
            Assert.That(lost[1]["kills"], Is.EqualTo(5L));
            Assert.That(lost[1]["deaths"], Is.EqualTo(2L));
            Assert.That(ResultsTourRules.ScoreRows(Sample("left"))[1]["name"], Is.EqualTo("SHADOWHUNTER77"));
            Assert.That(ResultsTourRules.ScoreRows(Sample("squad"))[1]["name"], Is.EqualTo("ORANGE TEAM"));
            Assert.Throws<ArgumentNullException>(() => ResultsTourRules.ScoreRows(null));
        }

        // ------------------------------------------------------------------ the SETTINGS tour

        [Test]
        public void TheSettingsShotsAreEveryPageInTheToursOrder()
        {
            Assert.That(SettingsTourRules.SCRIPT, Is.EqualTo("res://tests/shots_settings.gd"));
            Assert.That(SettingsTourRules.PAGES, Is.EqualTo(new[] { 6, 2, 1, 7, 8, 0, 3, 4, 5 }));
            Assert.That(SettingsTourRules.PAGES.OrderBy(p => p), Is.EqualTo(Enumerable.Range(0, SettingsTourRules.TABS.Count)), "every page once");
            Assert.That(SettingsTourRules.LONG_PAGES, Is.EqualTo(new[] { 2, 0, 4 }));
            Assert.That(SettingsTourRules.SHOTS, Is.EqualTo(new[]
            {
                "set_6_hud", "set_2_controls", "set_2_controls_more", "set_1_sensitivity", "set_7_vibration", "set_8_information",
                "set_0_display", "set_0_display_more", "set_3_sound", "set_4_online", "set_4_online_more", "set_5_account",
                "set_6_hud_moved", "set_2_controls_joystick",
            }));
            Assert.That(SettingsTourRules.PageShot(8, "INFORMATION"), Is.EqualTo("set_8_information"));
            Assert.That(SettingsTourRules.MoreShot(0, "DISPLAY"), Is.EqualTo("set_0_display_more"));
        }

        [Test]
        public void TheSettingsLinesAreTheGodotToursWords()
        {
            Assert.That(SettingsTourRules.CheckLine(true, SettingsTourRules.OPENS), Is.EqualTo("ok   the settings open"));
            Assert.That(SettingsTourRules.DoneLine(2), Is.EqualTo("SETTINGS TOUR fails=2"));
            Assert.That(SettingsTourRules.NothingPastTheEdge("SOUND"), Is.EqualTo("sound: nothing runs past the right edge"));
            Assert.That(SettingsTourRules.PictureOfTheRow("CONTROLS"), Is.EqualTo("controls: the picture of the selected row"));
            Assert.That(SettingsTourRules.HUD_FOLLOWS, Is.EqualTo("hud: the picture follows the saved layout"));
            Assert.That(SettingsTourRules.Checks, Is.EqualTo(14), "the opening, nine pages, three pictures, the HUD layout");
        }

        [Test]
        public void APageIsWideWhenAControlEndsMoreThanAPixelPastTheScreen()
        {
            Assert.That(SettingsTourRules.Wide(new[] { 100.0, 1280.0, 1281.0 }, 1280.0), Is.False, "a pixel is allowed");
            Assert.That(SettingsTourRules.Wide(new[] { 100.0, 1281.5 }, 1280.0), Is.True);
            Assert.That(SettingsTourRules.Wide(Array.Empty<double>(), 1280.0), Is.False);
            Assert.That(SettingsTourRules.Wide(null, 1280.0), Is.False);
        }

        [Test]
        public void TheSavedLayoutMovesFireToTheBottomMiddleAndTurnsTheLeftFireOff()
        {
            Assert.That(SettingsTourRules.MOVED_WIDGET, Is.EqualTo("fire_r"));
            Assert.That(new[] { SettingsTourRules.MOVED_X, SettingsTourRules.MOVED_Y, SettingsTourRules.MOVED_S }, Is.EqualTo(new[] { 0.5, 0.82, 0.18 }));
            Assert.That(SettingsTourRules.MOVED_ANCHOR, Is.EqualTo("c"));
            Assert.That(SettingsTourRules.LEFT_FIRE_OFF, Is.EqualTo(2L));
            Assert.That(SettingsTourRules.MORE_ROW, Is.EqualTo("freelook_button"));
            Assert.That(SettingsTourRules.LAST_ROW, Is.EqualTo("joystick"));
        }
    }
}
