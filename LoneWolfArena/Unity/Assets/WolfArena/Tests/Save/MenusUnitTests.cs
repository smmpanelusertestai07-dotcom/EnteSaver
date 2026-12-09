// Data lane, STEP 1f: tests/menus_unit.gd's cases on the profile (pin 19eeff1; the file's last commit there 723a866),
// each a [Test] named as its Godot function in PascalCase and ported check for check with Godot's words: HISTORY's
// OPPONENT LEFT flag through a save and a load, and WARDROBE's poses. Its other cases (PUBLIC rooms, CREATE) are the
// relay, social and ui lanes'; _poses' last check, that every LOBBY_POSES clip is one of CharacterModel's
// LOBBY_GESTURES, is the world lane's (character_model.gd is deferred until the pin passes the hero merge, PLAN 0.2).
// Game is a GameState as the test run has the autoload (Autoload). They need the foundation lane's GDict, GV,
// GodotJson and GStr (Runtime.NeedProfile).
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using static WolfArena.Save.Tests.Gd;

namespace WolfArena.Save.Tests
{
    public class MenusUnitTests
    {
        [SetUp]
        public void Forget() => CarryOver.ResetForTests();

        [TearDown]
        public void ForgetAgain() => CarryOver.ResetForTests();

        [Test]
        public void HistoryLeftByThem()
        {
            // menus_unit.gd _history_left_by_them, check for check.
            Runtime.NeedProfile();
            var godot = new Autoload();
            GameState game = godot.Game;
            game.Profile = GameState.DefaultProfile();
            string rival = Id("rival-left");
            game.RecordMatch(Dict("won", true, "opponent_left", true, "kills", 0L, "mode_id", "lonewolf", "enemy", "RIVAL",
                "score_player", 0L, "score_bot", 2L, "enemy_id", rival));
            game.RecordMatch(Dict("won", false, "opponent_left", true, "kills", 1L, "mode_id", "lonewolf", "enemy", "RIVAL",
                "score_player", 1L, "score_bot", 2L, "enemy_id", rival));
            game.RecordMatch(Dict("won", true, "kills", 3L, "mode_id", "lonewolf", "enemy", "RIVAL", "score_player", 2L, "enemy_id", rival));
            List<object> h = A(game.Profile["history"]);
            Assert.That(h.Count == 3 && Bool(D(h[2]).Get("left_by_them", false), true) && !D(h[1]).Has("left_by_them")
                && !D(h[0]).Has("left_by_them") && D(h[0]).Count == 10, "HISTORY: only a win because the opponent left is flagged (" + Str(h) + ")");
            // through the saved file's path: signed, verified, migrated, sanitised
            GDict raw = ThroughJson(godot.Guard.SignDict(game.Profile));
            game.Profile = GameState.DefaultProfile();
            bool ok = game.ApplySavedProfile(raw);
            h = A(game.Profile["history"]);
            Assert.That(ok && h.Count == 3 && Bool(D(h[2]).Get("left_by_them", false), true) && !D(h[0]).Has("left_by_them"),
                "the OPPONENT LEFT flag survives a save and a load");
            // an old entry (1.9.1 and before) has no flag: false; a wrong value is dropped
            game.Profile["history"] = List(Dict("result", "won", "mode", "lonewolf", "enemy", "OLD", "score", 0L, "enemy_score", 2L),
                Dict("result", "won", "mode", "lonewolf", "enemy", "ODD", "left_by_them", "yes"));
            game.SanitizeProfile();
            h = A(game.Profile["history"]);
            Assert.That(h.Count == 2 && Bool(D(h[0]).Get("left_by_them", false), false) && !D(h[1]).Has("left_by_them"),
                "old HISTORY entries read as not left; a wrong flag is dropped");
        }

        [Test]
        public void Poses()
        {
            // menus_unit.gd _poses, check for check, but for its last (CharacterModel.LOBBY_GESTURES: the world lane's).
            Runtime.NeedProfile();
            GameState game = new Autoload().Game;
            GDict d = GameState.DefaultProfile();
            Assert.That(Text(d["lobby_pose"], "") && Text(d["victory_pose"], ""), "no pose chosen by default (random)");
            GDict p = game.Profile;
            p["lobby_pose"] = "lobby_hip";
            p["victory_pose"] = "victory";
            game.SanitizeProfile();
            Assert.That(Text(game.Profile["lobby_pose"], "lobby_hip") && Text(game.Profile["victory_pose"], "victory"), "known poses are kept");
            foreach (object bad in new object[] { "dance", 42L, null, List("lobby_hip"), "victory_pose " })
            {
                game.Profile["lobby_pose"] = bad;
                game.Profile["victory_pose"] = bad;
                game.SanitizeProfile();
                Assert.That(Text(game.Profile["lobby_pose"], "") && Text(game.Profile["victory_pose"], ""),
                    "an unknown pose reads as random (" + Str(bad) + ")");
            }
            game.Profile["lobby_pose"] = "victory";         // a victory clip is not a lobby pose
            game.SanitizeProfile();
            Assert.That(Text(game.Profile["lobby_pose"], ""), "a victory clip is no lobby pose");
        }
    }
}
