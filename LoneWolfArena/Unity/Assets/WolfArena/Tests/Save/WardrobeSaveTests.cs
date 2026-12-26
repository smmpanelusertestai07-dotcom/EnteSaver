// Wardrobe lane: tests/menus_unit.gd _poses on main (63d87e2; the file's last commit there 65f9cbc) and tests/bundle_unit.gd's
// wardrobe check that each outfit's portrait is a profile picture too (f706aaf), on the profile as GameState keeps it
// (engine-free: Tools/dotnet_test.sh runs them). WARDROBE's own lists are WardrobeRulesTests' (EditMode).
// sp-fixnow (R6-2, the wardrobe save bug): "random" in GameState.LOBBY_POSES and the outfits blaze, phantom and strike in
// SaveTables.BUNDLE_INFO_IDS, so a saved RANDOM or BLAZE RUNNER, VOID PHANTOM or GOLD STRIKE is kept at the next start.
// The golden half (Category Golden) reads Goldens/Save/wardrobe_save.json and wardrobe/ (make_wardrobe_save.gd, Godot
// 4.7.2, at the commit whose wardrobe the port keeps): the tables, _sanitize_profile on each choice and the profiles
// Godot saved wearing them, loaded and written back byte for byte.
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Character;
using static WolfArena.Save.Tests.Gd;

namespace WolfArena.Save.Tests
{
    [Category("Golden")]
    public class WardrobeSaveTests
    {
        const string ProfilePath = "user://profile.json";

        static GoldenObject golden;

        /// Goldens/Save/wardrobe_save.json: the Godot game's wardrobe as the port keeps it (its "pin" is later than
        /// manifest.json's).
        static GoldenObject Golden => golden ??= (GoldenObject)GoldenJson.Load("Save", "wardrobe_save.json");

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

        static List<string> Strings(object list) => ((List<object>)list).ConvertAll(x => (string)x);

        /// mine is a typed golden's list of Strings ({"value", "types"}: make_save.gd _typed), in its order.
        static void AssertStrings(IReadOnlyList<string> mine, GoldenObject typed, string where)
        {
            Assert.That(mine, Is.EqualTo(Strings(typed["value"])), where);
            Assert.That((List<object>)typed["types"], Has.All.EqualTo("String"), where + ": Godot's types");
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
            foreach (object bad in new object[] { "dance", 42L, null, List("lobby_hip"), "victory_pose ", CharacterClips.EASY })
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
                Assert.That(clip.Length == 0 || clip == "random" || clip == CharacterClips.STANCE || gestures.Contains(clip),
                    "lobby pose " + clip + " is a lobby gesture (or STAND TALL, which has an id of its own here)");
            foreach (string clip in GameState.VICTORY_POSES)
                Assert.That(clip.Length == 0 || CharacterClips.ClipOf(clip) >= 0, "victory pose " + clip + " is a clip of the model");
            Assert.That(GameState.VICTORY_POSES, Is.EqualTo(new[] { "", "victory", "victory_pose" }), "game.gd VICTORY_POSES");
        }

        [Test]
        public void RandomIsAKnownLobbyPose()
        {
            // menus_unit.gd _poses: "random" is kept as the others (game.gd LOBBY_POSES since RANDOM, 1.14)
            Assert.That(GameState.LOBBY_POSES, Is.EqualTo(new[] { "", "random", "lobby_hip", "lobby_shift", "lobby_look", CharacterClips.STANCE }), "game.gd LOBBY_POSES, and STAND TALL by its own id");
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
            Assert.That(SaveTables.BUNDLE_INFO_IDS, Is.EqualTo(CharacterBundles.Ids), "the profile keeps every outfit the model has");
            foreach (string id in CharacterBundles.Ids)
            {
                Assert.That(avatars, Does.Contain(id), "its portrait is a profile picture too (" + id + ")");
                game.Profile["bundle"] = id;
                game.Profile["avatar"] = id;
                game.SanitizeProfile();
                Assert.That(Text(game.Profile["bundle"], id), "the profile keeps the outfit (" + id + ")");
                Assert.That(Text(game.Profile["avatar"], id), "the profile keeps its portrait (" + id + ")");
            }
        }

        [Test]
        public void ASavedBlazeRunnerWithRandomIsStillWornAtTheNextStart()
        {
            // The bug the audit found (R6-2): chosen and saved, and the next start's load gave ROOKIE and STAND TALL.
            var first = new Autoload();
            first.Game.Profile["bundle"] = "blaze";
            first.Game.Profile["avatar"] = "phantom";
            first.Game.Profile["lobby_pose"] = "random";
            first.Game.Profile["victory_pose"] = "victory_pose";
            first.Game.SaveProfile();
            Assert.That(first.Files.Files.ContainsKey(ProfilePath), "saved");

            var files = new MemoryFiles();
            files.Files[ProfilePath] = first.Files.Files[ProfilePath];
            var log = new RecordingLog();
            GameState next = ProfileTests.Loaded(files, ProfileTests.TestGuard(log), log);
            Assert.That(Text(next.Profile["bundle"], "blaze") && Text(next.Profile["avatar"], "phantom"), "the outfit and the picture");
            Assert.That(Text(next.Profile["lobby_pose"], "random") && Text(next.Profile["victory_pose"], "victory_pose"), "the poses");
            Assert.That(next.ProfileReadOnly, Is.False);
            Assert.That(log.Lines, Is.Empty);
        }

        /// A look only a newer game has (its id begins with w_ or m_): a player who opens an older copy of the game once does not
        /// lose it, nor its portrait as the profile picture; both are saved again as they are.
        [Test]
        public void ANewerGamesLookAndPictureStayInTheSave()
        {
            foreach ((string look, string picture) in new[] { ("w_later", "m_later"), ("m_later", "w_later"), ("w_" + new string('a', 22), "wolf") })
            {
                var files = new MemoryFiles();
                var first = new Autoload();
                first.Game.Profile["bundle"] = look;
                first.Game.Profile["avatar"] = picture;
                first.Game.SaveProfile();
                files.Files[ProfilePath] = first.Files.Files[ProfilePath];
                for (int start = 1; start <= 3; start++)
                {
                    var log = new RecordingLog();
                    GameState next = ProfileTests.Loaded(files, ProfileTests.TestGuard(log), log);
                    Assert.That(next.Profile["bundle"], Is.EqualTo(look), "start " + start);
                    Assert.That(next.Profile["avatar"], Is.EqualTo(picture), "start " + start);
                    Assert.That(next.ProfileToShare()["bundle"], Is.EqualTo(look), "what the others hear");
                    Assert.That(next.ProfileToShare()["avatar"], Is.EqualTo(picture));
                    Assert.That(next.ProfileReadOnly, Is.False);
                    Assert.That(log.Lines, Is.Empty);
                    next.Profile["xp"] = (long)next.Profile["xp"] + 10L;
                    next.SaveProfile();
                }
            }
        }

        [Test]
        public void AnIdThatNamesNoLookReadsAsTheStartersAndTheEmblem()
        {
            GameState game = new Autoload().Game;
            foreach (object id in new object[] { "xyz", "", null, 42L, new string('a', 200), "w_" + new string('a', 200), "W_LATER", "w_\u00e9", "w_a|b", "w_<b>", "m_", List("w_later") })
            {
                game.Profile["bundle"] = id;
                game.Profile["avatar"] = id;
                game.SanitizeProfile();
                Assert.That(Text(game.Profile["bundle"], "default"), Str(id));
                Assert.That(Text(game.Profile["avatar"], "emblem"), Str(id));
                Assert.That(GameState.ShownAvatar(id as string), Is.EqualTo("emblem"), Str(id));
            }
        }

        [Test]
        public void TheShownPictureOfANewerLookIsThePortraitOfTheLookShownForIt()
        {
            foreach (string id in new[] { "w_later", "m_later" })
            {
                Assert.That(GameState.KeepAvatar(id), Is.EqualTo(id));
                Assert.That(GameState.ShownAvatar(id), Is.EqualTo(Looks.Of(id).Id));
                Assert.That(new Autoload().Game.AvatarIds(), Does.Contain(GameState.ShownAvatar(id)), "a picture this game has");
            }
            foreach (string id in new Autoload().Game.AvatarIds())
            {
                Assert.That(GameState.KeepAvatar(id), Is.EqualTo(id));
                Assert.That(GameState.ShownAvatar(id), Is.EqualTo(id));
            }
        }

        // ------------------------------------------------------------------ against the Godot game (wardrobe_save.json)

        [Test]
        public void TheWardrobesTablesAreTheGodotGames()
        {
            Assert.That(Golden["pin"], Is.TypeOf<string>().And.Not.Empty);
            List<string> theirs = Strings(Golden["CharacterModel.BUNDLE_INFO.id"]), looks = new List<string>(SaveTables.BUNDLE_INFO_IDS);
            Assert.That(looks.GetRange(0, theirs.Count), Is.EqualTo(theirs), "CharacterModel.BUNDLE_INFO's ids");
            List<string> own = looks.GetRange(theirs.Count, looks.Count - theirs.Count);
            Assert.That(own, Has.All.Match("^[wm]_[a-z0-9_]+$"), "then this game's own looks");
            var cases = (List<object>)Golden["CharacterModel.bundle_info(id).id"];
            Assert.That(cases.Count, Is.EqualTo(17));
            foreach (List<object> c in cases)
                Assert.That(SaveTables.BundleInfoId((string)c[0]), Is.EqualTo((string)c[1]), "bundle_info(\"" + c[0] + "\").id");
            AssertStrings(new List<string>(GameState.LOBBY_POSES).GetRange(0, 5), (GoldenObject)Golden["Game.LOBBY_POSES"], "LOBBY_POSES (Godot's; the sixth is ours)");
            AssertStrings(GameState.VICTORY_POSES, (GoldenObject)Golden["Game.VICTORY_POSES"], "VICTORY_POSES");
            List<string> pictures = Strings(Golden["Game.avatar_ids()"]);
            pictures.AddRange(own);
            Assert.That(new Autoload().Game.AvatarIds(), Is.EqualTo(pictures), "Game.avatar_ids(), then the portraits of this game's own looks");
            Assert.That(CharacterClips.STANCE, Is.EqualTo(Golden["CharacterModel.STANCE"]));
        }

        [Test]
        public void TheProfileKeepsEachWardrobeChoiceAsGodotsDoes()
        {
            var rows = (List<object>)Golden["_sanitize_profile"];
            Assert.That(rows.Count, Is.EqualTo(25), "each outfit with its portrait, each pose, eight wrong ones");
            GameState game = new Autoload().Game;
            foreach (GoldenObject row in rows)
            {
                var set = (GoldenObject)row["set"];
                var kept = (GoldenObject)row["kept"];
                game.Profile = GameState.DefaultProfile();
                foreach (string k in set.Keys)
                    game.Profile[k] = set[k];
                game.SanitizeProfile();
                string what = string.Join(", ", set.Keys.ConvertAll(k => k + "=" + Str(set[k])));
                // (not as Godot, whose "" is STAND TALL: here "" is AT EASE, so STAND TALL is kept by its clip's name)
                bool tall = set.Keys.Contains("lobby_pose") && Equals(set["lobby_pose"], CharacterClips.STANCE);
                foreach (string k in kept.Keys)
                    Assert.That(game.Profile[k], Is.EqualTo(tall && k == "lobby_pose" ? CharacterClips.STANCE : kept[k]), what + ": " + k);
            }
        }

        [Test]
        public void EveryProfileGodotSavedInTheWardrobesChoicesLoadsAsGodotsAndIsWrittenBackByteForByte()
        {
            var cases = (GoldenObject)Golden["cases"];
            Assert.That(cases.Keys, Is.EqualTo(new[] { "blaze_random", "phantom_hip", "strike_look", "wolf_random_blaze_face" }));
            GuardTests.InEachCulture(() =>
            {
                foreach (string name in cases.Keys)
                {
                    CarryOver.ResetForTests();
                    var c = (GoldenObject)cases[name];
                    MemoryFiles files = SettingsTests.Phone(c);
                    var log = new RecordingLog();
                    Guard guard = ProfileTests.TestGuard(log);
                    GameState gs = ProfileTests.Loaded(files, guard, log);
                    var loaded = (GoldenObject)c["loaded"];
                    Assert.That(c["verified"], Is.EqualTo(true), name);
                    GuardDictTests.AssertTyped(gs.Profile, loaded["value"], loaded["types"], name);     // keys in Godot's order
                    Assert.That(guard.Flags, Is.EqualTo(c["flags"]), name + ": Guard.flags as Godot's");
                    Assert.That(gs.ProfileReadOnly, Is.False, name);
                    Assert.That(files.Ops, Is.Empty, name + ": a load writes nothing");
                    Assert.That(log.Lines, Is.Empty, name);

                    gs.SaveProfile();
                    Assert.That(files.Files[ProfilePath], Is.EqualTo(GoldenBytes((string)c["saved"])), name + ": the text Godot writes");
                }
            });
        }

        static byte[] GoldenBytes(string file) => File.ReadAllBytes(Path.Combine(GoldenJson.Dir("Save"), file));
    }
}
