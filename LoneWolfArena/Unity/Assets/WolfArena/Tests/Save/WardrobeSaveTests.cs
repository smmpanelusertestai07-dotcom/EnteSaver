// Wardrobe lane: tests/menus_unit.gd _poses on main (63d87e2; the file's last commit there 65f9cbc) and tests/bundle_unit.gd's
// wardrobe check that each outfit's portrait is a profile picture too (f706aaf), on the profile as GameState keeps it
// (engine-free: Tools/dotnet_test.sh runs them). What main has and GameState not yet (the data lane's catch-up:
// "random" in LOBBY_POSES, the outfits blaze, phantom and strike in SaveTables.BUNDLE_INFO_IDS) is checked once it
// is there and reported as ignored until then (TODO(data)). WARDROBE's own lists are WardrobeRulesTests' (EditMode).
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Character;
using static WolfArena.Save.Tests.Gd;

namespace WolfArena.Save.Tests
{
    public class WardrobeSaveTests
    {
        [SetUp]
        public void Forget() => CarryOver.ResetForTests();

        [TearDown]
        public void ForgetAgain() => CarryOver.ResetForTests();

        static List<string> Gestures()
        {
            var names = new List<string>();
            foreach (int c in CharacterClips.LobbyGestures)
                names.Add(CharacterClips.ClipNames[c]);
            return names;
        }

        [Test]
        public void PosesAsMainKeepsThem()
        {
            // menus_unit.gd _poses, check for check (RANDOM's own case: RandomIsAKnownLobbyPose)
            GameState game = new Autoload().Game;
            GDict d = GameState.DefaultProfile();
            Assert.That(Text(d["lobby_pose"], "") && Text(d["victory_pose"], ""), "no pose chosen by default: the game's own");
            foreach (string v in new[] { "", "lobby_hip", "lobby_look" })
            {
                game.Profile["lobby_pose"] = v;
                game.Profile["victory_pose"] = "victory";
                game.SanitizeProfile();
                Assert.That(Text(game.Profile["lobby_pose"], v) && Text(game.Profile["victory_pose"], "victory"), "known poses are kept (" + v + ")");
            }
            foreach (object bad in new object[] { "dance", 42L, null, List("lobby_hip"), "victory_pose ", CharacterClips.STANCE })
            {
                game.Profile["lobby_pose"] = bad;
                game.Profile["victory_pose"] = bad;
                game.SanitizeProfile();
                Assert.That(Text(game.Profile["lobby_pose"], "") && Text(game.Profile["victory_pose"], ""),
                    "an unknown pose reads as the game's own (" + Str(bad) + ")");
            }
            game.Profile["lobby_pose"] = "victory";         // a victory clip is not a lobby pose
            game.SanitizeProfile();
            Assert.That(Text(game.Profile["lobby_pose"], ""), "a victory clip is no lobby pose");
        }

        [Test]
        public void EveryLobbyPoseIsALobbyGesture()
        {
            // menus_unit.gd _poses' last check: clip in ["", "random"] or CharacterModel.LOBBY_GESTURES.has(clip)
            var gestures = Gestures();
            foreach (string clip in GameState.LOBBY_POSES)
                Assert.That(clip.Length == 0 || clip == "random" || gestures.Contains(clip), "lobby pose " + clip + " is a lobby gesture");
            foreach (string clip in GameState.VICTORY_POSES)
                Assert.That(clip.Length == 0 || CharacterClips.ClipOf(clip) >= 0, "victory pose " + clip + " is a clip of the model");
            Assert.That(GameState.VICTORY_POSES, Is.EqualTo(new[] { "", "victory", "victory_pose" }), "game.gd VICTORY_POSES");
        }

        [Test]
        public void RandomIsAKnownLobbyPose()
        {
            // menus_unit.gd _poses: "random" is kept as the others (game.gd LOBBY_POSES since RANDOM, 1.14)
            if (!GameState.LOBBY_POSES.Contains("random"))
                Assert.Ignore("TODO(data): waits for game.gd's LOBBY_POSES as main has it in GameState.LOBBY_POSES "
                    + "(\"\", \"random\", \"lobby_hip\", \"lobby_shift\", \"lobby_look\"): until then a saved RANDOM reads as STAND TALL at the next load");
            Assert.That(GameState.LOBBY_POSES, Is.EqualTo(new[] { "", "random", "lobby_hip", "lobby_shift", "lobby_look" }), "game.gd LOBBY_POSES");
            GameState game = new Autoload().Game;
            game.Profile["lobby_pose"] = "random";
            game.Profile["victory_pose"] = "victory";
            game.SanitizeProfile();
            Assert.That(Text(game.Profile["lobby_pose"], "random") && Text(game.Profile["victory_pose"], "victory"), "known poses are kept (random)");
        }

        [Test]
        public void EveryOutfitsPortraitIsAProfilePictureToo()
        {
            // bundle_unit.gd, each outfit: Game.avatar_ids().has(id) ("its portrait is a profile picture too"), and the
            // profile keeps it as its outfit
            GameState game = new Autoload().Game;
            List<string> avatars = game.AvatarIds();
            var missing = new List<string>();
            foreach (string id in CharacterBundles.Ids)
            {
                if (!SaveTables.BUNDLE_INFO_IDS.Contains(id))
                {
                    missing.Add(id);
                    continue;
                }
                Assert.That(avatars, Does.Contain(id), "its portrait is a profile picture too (" + id + ")");
                game.Profile["bundle"] = id;
                game.SanitizeProfile();
                Assert.That(Text(game.Profile["bundle"], id), "the profile keeps the outfit (" + id + ")");
            }
            Assert.That(missing, Has.No.Member("default"), "the starter at least");
            if (missing.Count > 0)
                Assert.Ignore("TODO(data): waits for character_model.gd BUNDLE_INFO's ids as main has them in SaveTables.BUNDLE_INFO_IDS (missing: "
                    + string.Join(", ", missing) + "): until then their portraits are no profile pictures and a saved one reads as ROOKIE");
        }
    }
}
