// Data lane: game.gd's small profile rules at the pin 19eeff1 against Goldens/Save/names.json and game_constants.json
// (make_save.gd, Godot 4.7.2): clean_text / clean_name with the FOLD table, _fold_letter, random_name after seed(s),
// level / level_progress, mode_name, team_type / set_team_type, rounds_to_win, is_player_id, team_mate_name and
// avatar_ids; and the friends, blocks and records as game.gd keeps and saves them (add_friend, remove_friend, block,
// unblock, block_lifts, count_match, record_match, _mode_counts) and mark. STEP 1f ports run_tests.gd's and
// menus_unit.gd's own cases on these. RandomName draws from the foundation lane's Pcg32.Global, as random_name
// draws from Godot's global generator.
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules;

namespace WolfArena.Save.Tests
{
    [Category("Golden")]
    public class ProfileRulesTests
    {
        const string Tmp = "user://profile.json.tmp";
        static GoldenObject names;
        static GoldenObject Names => names ??= (GoldenObject)GoldenJson.Load("Save", "names.json");

        [SetUp]
        public void Forget() => CarryOver.ResetForTests();

        [TearDown]
        public void ForgetAgain() => CarryOver.ResetForTests();

        // ------------------------------------------------------------ names (names.json)

        [Test]
        public void CleanTextIsGameGdsForEveryGoldenText()
        {
            var gs = new GameState(new MemoryFiles(), null, null, null);
            var rows = (List<object>)Names["clean_text [text, max_len, result]"];
            Assert.That(rows.Count, Is.EqualTo(59));
            // In every culture: tr-TR's own upper case of "i" is a dotted capital I, Godot's is I.
            InCultures(() =>
            {
                foreach (List<object> row in rows)
                {
                    string text = (string)row[0];
                    int most = (int)(long)row[1];
                    string where = "clean_text(\"" + text + "\", " + most.ToString(CultureInfo.InvariantCulture) + ") in " + CultureInfo.CurrentCulture.Name;
                    Assert.That(gs.CleanText(text, most), Is.EqualTo(row[2]), where);
                    if (most == GameState.NAME_MAX)
                        Assert.That(gs.CleanName(text), Is.EqualTo(row[2]), where + ": clean_name");
                }
            });
            Assert.That(gs.CleanName(null), Is.EqualTo(""));
            Assert.That(gs.CleanText(null, GameState.SIGNATURE_MAX), Is.EqualTo(""));
        }

        [Test]
        public void FoldLetterIsGameGdsForEveryLetterOfTheTableAndOthers()
        {
            var rows = (List<object>)Names["_fold_letter [char, result]"];
            foreach (List<object> row in rows)
                Assert.That(GameState.FoldLetter((string)row[0]), Is.EqualTo(row[1]), "_fold_letter(\"" + row[0] + "\")");
            int letters = 0;
            foreach (KeyValuePair<string, string> e in GameState.FOLD)
                letters += e.Value.Length;
            Assert.That(rows.Count, Is.EqualTo(letters + 9), "every letter of FOLD and nine others");
            Assert.That(GameState.FoldLetter(""), Is.EqualTo(""), "Godot's contains(\"\") is false");
            Assert.That(GameState.FoldLetter(null), Is.EqualTo(""));
        }

        [Test]
        public void RandomNameIsGameGdsAfterTheSameSeed()
        {
            var gs = new GameState(new MemoryFiles(), null, null, null);
            try
            {
                foreach (GoldenObject run in (List<object>)Names["random_name"])
                {
                    long seed = (long)run["seed"];
                    Pcg32.Global.Seed = (ulong)seed;                     // seed(s): the global generator
                    var five = new List<string>();
                    for (int i = 0; i < 5; i++)
                        five.Add(gs.RandomName());
                    Assert.That(five, Is.EqualTo(run["names"]), "seed(" + seed.ToString(CultureInfo.InvariantCulture) + ")");
                    foreach (string n in five)
                        Assert.That(GStr.Length(n) <= GameState.NAME_MAX && gs.CleanName(n) == n, n + " is a clean name");
                }
            }
            finally
            {
                Pcg32.Global.Randomize();               // (no test leaves the game's generator on a known seed)
            }
        }

        [Test]
        public void LevelAndLevelProgressAreGameGds()
        {
            var gs = new GameState(new MemoryFiles(), null, null, null);
            foreach (List<object> row in (List<object>)Names["level [xp, level(), level_progress()]"])
            {
                gs.Profile["xp"] = row[0];
                string where = "xp " + GV.Str(row[0]);
                Assert.That(gs.Level(), Is.EqualTo((int)(long)row[1]), where + ": level()");
                Assert.That(GuardTests.Bits(gs.LevelProgress()), Is.EqualTo(GuardTests.Bits(GuardTests.Num(row[2]))), where + ": level_progress()");
            }
            gs.Profile["xp"] = 2400.9;                   // another number type reads as its int (a load makes it one)
            Assert.That(gs.Level(), Is.EqualTo(5));
            Assert.That(gs.LevelProgress(), Is.EqualTo(0.8));
        }

        [Test]
        public void ModeNameIsGameGds()
        {
            var gs = new GameState(new MemoryFiles(), null, null, null);
            foreach (List<object> row in (List<object>)Names["mode_name [current mode, m, result]"])
            {
                gs.Mode = (string)row[0];
                Assert.That(gs.ModeName((string)row[1]), Is.EqualTo(row[2]), "mode " + row[0] + ": mode_name(\"" + row[1] + "\")");
            }
            gs.Mode = "lonewolf";
            Assert.That(gs.ModeName(), Is.EqualTo("LONE WOLF"));
            Assert.That(gs.ModeName(null), Is.EqualTo("LONE WOLF"));
        }

        [Test]
        public void TeamTypeAndSetTeamTypeAreGameGds()
        {
            var gs = new GameState(new MemoryFiles(), null, null, null);       // SOLO, as a new install's settings
            foreach (GoldenObject step in (List<object>)Names["team_type"])
            {
                string t = (string)step["set_team_type"];
                if (t != "")
                    gs.SetTeamType(t);
                string where = "after set_team_type(\"" + t + "\")";
                Assert.That(gs.TeamSize, Is.EqualTo((int)(long)step["team_size"]), where + ": team_size");
                Assert.That(gs.Duel, Is.EqualTo(step["duel"]), where + ": duel");
                Assert.That(gs.TeamType("lonewolf"), Is.EqualTo(step["team_type(lonewolf)"]), where);
                Assert.That(gs.TeamType("training"), Is.EqualTo(step["team_type(training)"]), where);
            }
            gs.SetTeamType(null);
            gs.Mode = "lonewolf";
            gs.SetTeamType("duel");
            Assert.That(gs.TeamType(), Is.EqualTo("duel"), "the current mode's");
            gs.Mode = "training";
            Assert.That(gs.TeamType(null), Is.EqualTo("solo"), "TRAINING GROUND has no DUEL");
        }

        [Test]
        public void RoundsToWinIsGameGds()
        {
            var gs = new GameState(new MemoryFiles(), null, null, null);
            Assert.That(gs.RoomRules.Count, Is.EqualTo(0), "Game.room_rules starts as {}");
            foreach (GoldenObject row in (List<object>)Names["rounds_to_win"])
            {
                gs.RoomRules = (GDict)GuardDictTests.ToGodot(row["room_rules"]);
                string where = "room_rules " + Json(gs.RoomRules);
                Assert.That(gs.RoundsToWin(false), Is.EqualTo((int)(long)row["offline"]), where + ": offline");
                Assert.That(gs.RoundsToWin(true), Is.EqualTo((int)(long)row["online"]), where + ": online");
            }
            gs.RoomRules = null;
            Assert.That(gs.RoomRules.Count, Is.EqualTo(0), "never null: {}");
            Assert.That(gs.RoundsToWin(true), Is.EqualTo(GameState.ROUNDS_TO_WIN));
        }

        [Test]
        public void LwRoundsToWinCountsOnlyOutsideAnExportedGame()
        {
            // game.gd reads LW_ROUNDS_TO_WIN only when not OS.has_feature("template"): the editor binary's test runs
            // (shorter matches), never an exported game. Here: only when the platform says it is not one; without a
            // platform, as an exported game.
            string kept = Environment.GetEnvironmentVariable("LW_ROUNDS_TO_WIN");
            Services.Reset();
            try
            {
                Environment.SetEnvironmentVariable("LW_ROUNDS_TO_WIN", "2");
                var gs = new GameState(new MemoryFiles(), null, null, null);
                Assert.That(gs.RoundsToWin(), Is.EqualTo(5), "no platform: as an exported game");
                var phone = new FakePlatform();
                Services.Register<IPlatform>(phone);
                Assert.That(gs.RoundsToWin(), Is.EqualTo(2), "not an exported game");
                Environment.SetEnvironmentVariable("LW_ROUNDS_TO_WIN", "0");
                Assert.That(gs.RoundsToWin(), Is.EqualTo(1), "maxi(int(...), 1)");
                Environment.SetEnvironmentVariable("LW_ROUNDS_TO_WIN", "x9");
                Assert.That(gs.RoundsToWin(), Is.EqualTo(9), "int() of a text: to_int()");
                gs.RoomRules = ProfileTests.Dict("rounds", 3L);
                Assert.That(gs.RoundsToWin(true), Is.EqualTo(3), "online, a custom room's rules count");
                Assert.That(gs.RoundsToWin(false), Is.EqualTo(9));
                phone.Features.Add("template");
                Assert.That(gs.RoundsToWin(), Is.EqualTo(5), "an exported game");
            }
            finally
            {
                Environment.SetEnvironmentVariable("LW_ROUNDS_TO_WIN", kept);
                Services.Reset();
            }
        }

        [Test]
        public void IsPlayerIdIsGameGds()
        {
            var gs = new GameState(new MemoryFiles(), null, null, null);
            var rows = (List<object>)Names["is_player_id"];
            Assert.That(rows.Count, Is.EqualTo(9));
            foreach (GoldenObject row in rows)
            {
                object v = GuardDictTests.ToGodot(((GoldenObject)row["input"])["value"]);
                Assert.That(gs.IsPlayerId(v), Is.EqualTo(row["is_player_id"]), "is_player_id(" + GV.Str(v) + ")");
            }
        }

        [Test]
        public void TeamMateNameIsGameGds()
        {
            var gs = new GameState(new MemoryFiles(), null, null, null);
            foreach (GoldenObject row in (List<object>)Names["team_mate_name"])
            {
                var tm = (GDict)GuardDictTests.ToGodot(row["team_match"]);
                Assert.That(gs.TeamMateName(tm), Is.EqualTo(row["team_mate_name"]), Json(tm));
            }
            Assert.That(gs.TeamMateName(null), Is.EqualTo(""));
            Assert.That(gs.TeamMatch.Count, Is.EqualTo(0), "Game.team_match starts as {}");
        }

        [Test]
        public void AvatarIdsAreTheEmblemTheDrawnOnesAndEveryOutfit()
        {
            // The pin's (game_constants.json) and then the outfits' portraits the Godot game added after it (BLAZE RUNNER,
            // VOID PHANTOM, GOLD STRIKE): all of them as Goldens/Save/wardrobe_save.json has them (make_wardrobe_save.gd); then
            // the portraits of this game's own looks (Core.Rules/Character/Looks.cs).
            var pin = (List<object>)((GoldenObject)((GoldenObject)GoldenJson.Load("Save", "game_constants.json"))["avatar_ids()"])["value"];
            var golden = (List<object>)((GoldenObject)GoldenJson.Load("Save", "wardrobe_save.json"))["Game.avatar_ids()"];
            var gs = new GameState(new MemoryFiles(), null, null, null);
            List<string> ids = gs.AvatarIds(), all = gs.AvatarIds();
            Assert.That(ids.GetRange(0, golden.Count), Is.EqualTo(golden));
            Assert.That(ids.GetRange(0, pin.Count), Is.EqualTo(pin), "the pin's first");
            Assert.That(ids.GetRange(pin.Count, ids.Count - pin.Count), Is.EqualTo(new[] { "blaze", "phantom", "strike", "w_jugnu", "w_koel", "m_garaj", "m_cheel" }));
            ids.Clear();
            Assert.That(gs.AvatarIds(), Is.EqualTo(all), "a new list each call: a caller's change stays its own");
            Assert.That(gs.AvatarIds()[0], Is.EqualTo(GameState.DEFAULT_PROFILE["avatar"]));
            Assert.That(gs.AvatarIds().GetRange(1, GameState.AVATAR_ART.Count), Is.EqualTo(GameState.AVATAR_ART));
            Assert.That(gs.AvatarIds().GetRange(1 + GameState.AVATAR_ART.Count, SaveTables.BUNDLE_INFO_IDS.Count),
                Is.EqualTo(SaveTables.BUNDLE_INFO_IDS));
        }

        // ------------------------------------------------------------ the profile in memory

        [Test]
        public void TheProfileIsANewInstallsUntilLoadedAndNeverNull()
        {
            var gs = new GameState(new MemoryFiles(), null, null, null);
            Assert.That(GV.Equal(gs.Profile, GameState.DefaultProfile()));
            Assert.That(gs.Profile, Is.SameAs(gs.Profile));
            gs.Profile = null;
            Assert.That(GV.Equal(gs.Profile, GameState.DefaultProfile()));
            GDict changed = GameState.DefaultProfile();
            ((GDict)((GDict)changed["modes"])["training"])["wins"] = 7L;
            ((List<object>)changed["history"]).Add(1L);
            Assert.That(GV.Equal(GameState.DefaultProfile(), changed), Is.False, "each call a new deep copy");
            Assert.That(gs.LastResult.Count + gs.TeamMatch.Count + gs.RoomRules.Count, Is.EqualTo(0), "{} until set");
            gs.LastResult = null;
            gs.TeamMatch = null;
            Assert.That(gs.LastResult.Count + gs.TeamMatch.Count, Is.EqualTo(0), "never null");
        }

        [Test]
        public void TheDefaultProfileIsWhatItsOwnSanitizerKeeps()
        {
            // Every default lies inside its limits and tables (SaveTables' outfits, AvatarIds, BANNERS, the poses), so
            // a new install's profile loads back as it was saved.
            var gs = new GameState(new MemoryFiles(), null, null, null);
            gs.SanitizeProfile();
            Assert.That(Json(gs.Profile), Is.EqualTo(Json(GameState.DefaultProfile())));
            Assert.That(SaveTables.BUNDLE_INFO_IDS[0], Is.EqualTo(GameState.DEFAULT_PROFILE["bundle"]));
            Assert.That(GameState.BANNERS[0], Is.EqualTo(GameState.DEFAULT_PROFILE["banner"]));
            Assert.That(GameState.LOBBY_POSES[0] == "" && GameState.VICTORY_POSES[0] == "", "no pose chosen: the game's own");
            foreach (string k in GameState.PROFILE_COUNTERS)
                Assert.That(GameState.DEFAULT_PROFILE[k], Is.EqualTo(0L), k);
            Assert.That(GameState.UNIX_MAX, Is.EqualTo(new DateTimeOffset(2100, 1, 1, 0, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds()),
                "UNIX_MAX is 2100-01-01");
        }

        // ------------------------------------------------------------ friends and blocks

        [Test]
        public void FriendsAreValidIdsFiftyAtMostAndEachChangeIsSavedAtOnce()
        {
            GameState gs = Fresh(out MemoryFiles files);
            string a = ProfileTests.Id("a");
            gs.AddFriend("not an id", "X");
            gs.AddFriend(a.ToUpperInvariant(), "X");           // capitals are no id (relay topics)
            gs.AddFriend(null, "X");
            Assert.That(Friends(gs).Count, Is.EqualTo(0));
            Assert.That(Saves(files), Is.EqualTo(0), "nothing to save");

            gs.AddFriend(a, "  [b]Buddy[/b] ");
            Assert.That(Json(Friends(gs)), Is.EqualTo("{\"" + a + "\":{\"name\":\"BBUDDYB\"}}"));
            Assert.That(gs.IsFriend(a), Is.True);
            Assert.That(gs.IsFriend(ProfileTests.Id("b")), Is.False);
            Assert.That(gs.IsFriend(null), Is.False);
            Assert.That(Saves(files), Is.EqualTo(1), "saved at once");

            for (int i = 1; i < GameState.MAX_FRIENDS; i++)
                gs.AddFriend(ProfileTests.Id("f" + i.ToString(CultureInfo.InvariantCulture)), "F");
            Assert.That(Friends(gs).Count, Is.EqualTo(GameState.MAX_FRIENDS));
            int saves = Saves(files);
            gs.AddFriend(ProfileTests.Id("one too many"), "X");
            Assert.That(Friends(gs).Has(ProfileTests.Id("one too many")), Is.False, "MAX_FRIENDS at most");
            Assert.That(Saves(files), Is.EqualTo(saves));
            gs.AddFriend(a, "new name");
            Assert.That(((GDict)Friends(gs)[a])["name"], Is.EqualTo("NEW NAME"), "a friend kept gets the new name, even when full");
            Assert.That(Friends(gs).Keys()[0], Is.EqualTo(a), "in its place");

            gs.RemoveFriend(a);
            Assert.That(gs.IsFriend(a), Is.False);
            saves = Saves(files);
            gs.RemoveFriend(a);
            gs.RemoveFriend(null);
            Assert.That(Saves(files), Is.EqualTo(saves), "nothing removed, nothing saved");
            Assert.That(files.Text("user://profile.json"), Does.Not.Contain(a), "the saved profile has no such friend");
        }

        [Test]
        public void BlocksKeepTheNameAndTimeTwoHundredAtMostTheOldestLiftedFirst()
        {
            Assert.That(GameState.MAX_BLOCKED, Is.EqualTo(200), "(game.gd: 50)");
            GameState gs = Fresh(out MemoryFiles files);
            string foe = ProfileTests.Id("foe");
            gs.AddFriend(foe, "FOE");
            ((GDict)gs.Profile["friend_in"])[foe] = ProfileTests.Dict("name", "FOE", "t", 5L);
            ((GDict)gs.Profile["friend_out"])[foe] = ProfileTests.Dict("name", "FOE", "t", 6L);
            int saves = Saves(files);
            gs.Block("not an id", "X");
            gs.Block(null);
            Assert.That(Blocked(gs).Count, Is.EqualTo(0));
            Assert.That(Saves(files), Is.EqualTo(saves));
            Assert.That(gs.BlockLifts().Count, Is.EqualTo(0), "nothing to lift");

            gs.Block(foe, "  the foe ");
            Assert.That(Json(Blocked(gs)), Is.EqualTo("[{\"id\":\"" + foe + "\",\"name\":\"THE FOE\",\"t\":1780000000}]"));
            Assert.That(gs.IsBlocked(foe) && !gs.IsFriend(foe), "blocked, and a friend no more");
            Assert.That(((GDict)gs.Profile["friend_in"]).Has(foe) || ((GDict)gs.Profile["friend_out"]).Has(foe), Is.False,
                "requests either way dropped");
            Assert.That(Saves(files), Is.EqualTo(saves + 1));
            Assert.That(Json(gs.BlockedIds()), Is.EqualTo("{\"" + foe + "\":true}"));
            gs.Block(foe, "again");
            Assert.That(Blocked(gs).Count, Is.EqualTo(1));
            Assert.That(Saves(files), Is.EqualTo(saves + 1), "blocked already: nothing changes");

            for (int i = 1; i < GameState.MAX_BLOCKED; i++)
                gs.Block(ProfileTests.Id("b" + i.ToString(CultureInfo.InvariantCulture)));
            Assert.That(Blocked(gs).Count, Is.EqualTo(GameState.MAX_BLOCKED));
            Assert.That(gs.BlockLifts(), Is.SameAs(Blocked(gs)[0]), "full: the next block lifts the oldest");
            Assert.That(gs.BlockLifts()["id"], Is.EqualTo(foe));
            gs.Block(ProfileTests.Id("one more"), "LAST");
            Assert.That(Blocked(gs).Count, Is.EqualTo(GameState.MAX_BLOCKED));
            Assert.That(gs.IsBlocked(foe), Is.False, "the oldest block lifted");
            Assert.That(((GDict)Blocked(gs)[GameState.MAX_BLOCKED - 1])["name"], Is.EqualTo("LAST"), "the newest last");
            Assert.That(((GDict)Blocked(gs)[0])["name"], Is.EqualTo(""), "a block without a name");

            saves = Saves(files);
            gs.Unblock(ProfileTests.Id("b1"));
            Assert.That(gs.IsBlocked(ProfileTests.Id("b1")), Is.False);
            Assert.That(Saves(files), Is.EqualTo(saves + 1));
            gs.Unblock(ProfileTests.Id("b1"));
            gs.Unblock(null);
            Assert.That(Saves(files), Is.EqualTo(saves + 1), "nothing unblocked, nothing saved");
            Assert.That(gs.IsBlocked(null), Is.False);
        }

        [Test]
        public void MutesKeepTheNameAndTheDayTwoHundredAtMostTheOldestGoesFirst()
        {
            Assert.That(GameState.MAX_MUTED, Is.EqualTo(200));
            GameState gs = Fresh(out MemoryFiles files);
            string loud = ProfileTests.Id("loud");
            gs.AddFriend(loud, "LOUD");
            Assert.That(gs.Profile.Has("muted"), Is.False, "nobody muted: the profile is the one it always was");
            int saves = Saves(files);
            gs.Mute("not an id", "X");
            gs.Mute(null);
            gs.Unmute(loud);
            gs.Unmute(null);
            Assert.That(gs.Profile.Has("muted"), Is.False);
            Assert.That(Saves(files), Is.EqualTo(saves), "nothing muted, nothing saved");
            Assert.That(gs.IsMuted(loud) || gs.IsMuted(null), Is.False);
            Assert.That(gs.MutedIds().Count, Is.EqualTo(0));

            gs.Mute(loud, "  the loud one ");
            Assert.That(Json(gs.Profile["muted"]), Is.EqualTo("[{\"id\":\"" + loud + "\",\"name\":\"THE LOUD ONE\",\"t\":1780000000}]"));
            Assert.That(gs.IsMuted(loud), Is.True);
            Assert.That(gs.IsFriend(loud) && !gs.IsBlocked(loud), Is.True, "a mute is no block: the friend stays one");
            Assert.That(Json(gs.MutedIds()), Is.EqualTo("{\"" + loud + "\":true}"));
            Assert.That(Saves(files), Is.EqualTo(saves + 1));
            gs.Mute(loud, "again");
            Assert.That(Muted(gs).Count, Is.EqualTo(1));
            Assert.That(Saves(files), Is.EqualTo(saves + 1), "muted already: nothing changes");

            for (int i = 1; i < GameState.MAX_MUTED; i++)
                gs.Mute(ProfileTests.Id("m" + i.ToString(CultureInfo.InvariantCulture)));
            Assert.That(Muted(gs).Count, Is.EqualTo(GameState.MAX_MUTED));
            Assert.That(gs.IsMuted(loud), Is.True, "the list is full, nobody has gone yet");
            gs.Mute(ProfileTests.Id("one more"), "LAST");
            Assert.That(Muted(gs).Count, Is.EqualTo(GameState.MAX_MUTED));
            Assert.That(gs.IsMuted(loud), Is.False, "one more: the oldest mute goes");
            Assert.That(gs.IsMuted(ProfileTests.Id("m1")) && gs.IsMuted(ProfileTests.Id("one more")), Is.True);
            Assert.That(((GDict)Muted(gs)[GameState.MAX_MUTED - 1])["name"], Is.EqualTo("LAST"), "the newest last");
            Assert.That(((GDict)Muted(gs)[0])["name"], Is.EqualTo(""), "a mute without a name");

            // A player may be muted and blocked at once; each list is its own.
            gs.Block(ProfileTests.Id("m1"), "BOTH");
            Assert.That(gs.IsMuted(ProfileTests.Id("m1")) && gs.IsBlocked(ProfileTests.Id("m1")), Is.True);
            gs.Unblock(ProfileTests.Id("m1"));
            Assert.That(gs.IsMuted(ProfileTests.Id("m1")), Is.True, "UNBLOCK lifts the block alone");

            saves = Saves(files);
            gs.Unmute(ProfileTests.Id("m1"));
            Assert.That(gs.IsMuted(ProfileTests.Id("m1")), Is.False);
            Assert.That(Saves(files), Is.EqualTo(saves + 1));
            gs.Unmute(ProfileTests.Id("m1"));
            Assert.That(Saves(files), Is.EqualTo(saves + 1), "nothing unmuted, nothing saved");
            foreach (string id in gs.MutedIds().Keys())
                gs.Unmute(id);
            Assert.That(gs.Profile.Has("muted"), Is.False, "the last one unmuted: the key goes with it");
            Assert.That(files.Text("user://profile.json"), Does.Not.Contain("muted"));
        }

        [Test]
        public void IsMutedAnswersForTheListAsItIsNow()
        {
            // (The speaking indicators ask it every frame: it may not walk the list each time, and it may never be late.)
            GameState gs = Fresh(out _);
            string a = ProfileTests.Id("a"), b = ProfileTests.Id("b");
            gs.Mute(a, "A");
            Assert.That(gs.IsMuted(a) && !gs.IsMuted(b), Is.True);
            gs.Unmute(a);
            gs.Mute(b, "B");
            Assert.That(!gs.IsMuted(a) && gs.IsMuted(b), Is.True, "one gone and one come: as many as before");
            gs.Profile["muted"] = new List<object> { ProfileTests.Dict("id", a, "name", "A", "t", 1L) };
            Assert.That(gs.IsMuted(a) && !gs.IsMuted(b), Is.True, "another list");
            gs.Profile = GameState.DefaultProfile();            // DELETE MY DATA
            Assert.That(gs.IsMuted(a) || gs.IsMuted(b), Is.False, "a new install has nobody muted");
        }

        // ------------------------------------------------------------ records

        [Test]
        public void CountMatchCountsInTheTotalsAndTheModesNumbers()
        {
            GameState gs = Fresh(out MemoryFiles files);
            gs.CountMatch();
            gs.CountMatch("lonewolf");
            gs.CountMatch("duo");
            gs.CountMatch("battle");                     // an unknown mode counts as TRAINING GROUND
            Assert.That(gs.Profile["matches"], Is.EqualTo(4L));
            Assert.That(Json(gs.Profile["modes"]), Is.EqualTo(
                "{\"training\":{\"matches\":2,\"wins\":0,\"kills\":0},\"lonewolf\":{\"matches\":1,\"wins\":0,\"kills\":0},"
                + "\"duo\":{\"matches\":1,\"wins\":0,\"kills\":0},\"squad\":{\"matches\":0,\"wins\":0,\"kills\":0}}"));
            Assert.That(Saves(files), Is.EqualTo(4), "each saved at once (leaving mid-fight still counts it)");

            gs.Profile["modes"] = new GDict();           // (a profile set without the modes' numbers: game.gd adds them)
            gs.CountMatch("squad");
            Assert.That(Json(gs.Profile["modes"]), Is.EqualTo(
                "{\"training\":{\"matches\":0,\"wins\":0,\"kills\":0},\"squad\":{\"matches\":1,\"wins\":0,\"kills\":0}}"));
        }

        [Test]
        public void RecordMatchKeepsTheCareerTheHistoryAndTheRecentOpponents()
        {
            GameState gs = Fresh(out MemoryFiles files);
            string rival = ProfileTests.Id("rival");
            gs.CountMatch("lonewolf");
            GDict win = ProfileTests.Dict("won", true, "kills", 3L, "xp", 120L, "mode_id", "lonewolf", "enemy", "  rival one ",
                "enemy_id", rival, "score_player", 5L, "score_bot", 2L, "damage", 812L, "headshots", 2L, "deaths", 2L,
                "shots", 40L, "hits", 12L, "time", 300.7);
            gs.RecordMatch(win);
            Assert.That(gs.LastResult, Is.SameAs(win));
            GDict p = gs.Profile;
            Assert.That(Numbers(p), Is.EqualTo("matches 1, wins 1, kills 3, xp 120, deaths 2, headshots 2, damage 812, shots 40, "
                + "hits 12, rounds_won 5, rounds_lost 2, time_played 300"));
            Assert.That(Json(((GDict)p["modes"])["lonewolf"]), Is.EqualTo("{\"matches\":1,\"wins\":1,\"kills\":3}"));
            Assert.That(Json(p["history"]), Is.EqualTo("[{\"result\":\"won\",\"mode\":\"lonewolf\",\"enemy\":\"RIVAL ONE\",\"id\":\"" + rival
                + "\",\"score\":5,\"enemy_score\":2,\"kills\":3,\"damage\":812,\"headshots\":2,\"t\":1780000000}]"));
            Assert.That(Json(p["recent"]), Is.EqualTo("[{\"id\":\"" + rival + "\",\"name\":\"RIVAL ONE\",\"t\":1780000000}]"));
            Assert.That(Saves(files), Is.EqualTo(2), "saved at once");

            // A team match quit with QUIT MATCH: LEFT, no win whatever "won" says; its size, its bots and the friend on
            // this player's team (from Game.team_match); no online opponent, so the recent players stay.
            gs.TeamMatch = ProfileTests.Dict("size", 2L, "my_slot", 0L, "roster", new List<object> {
                ProfileTests.Dict("slot", 0L, "team", 0L, "bot", false, "name", "ME"),
                ProfileTests.Dict("slot", 1L, "team", 0L, "bot", false, "name", "buddy") });
            gs.RecordMatch(ProfileTests.Dict("won", true, "left", true, "kills", 1L, "mode_id", "duo", "team", true, "bots", 2L,
                "enemy", "BOTS", "score_player", 1L, "score_bot", 3L));
            Assert.That(Json(((List<object>)p["history"])[0]), Is.EqualTo("{\"result\":\"left\",\"mode\":\"duo\",\"enemy\":\"BOTS\","
                + "\"id\":\"\",\"score\":1,\"enemy_score\":3,\"kills\":1,\"damage\":0,\"headshots\":0,\"t\":1780000000,\"size\":2,"
                + "\"bots\":2,\"with\":\"BUDDY\"}"));
            Assert.That(p["wins"], Is.EqualTo(1L));
            Assert.That(Json(((GDict)p["modes"])["duo"]), Is.EqualTo("{\"matches\":0,\"wins\":0,\"kills\":1}"));
            Assert.That(((List<object>)p["recent"]).Count, Is.EqualTo(1));

            // ENDED (a team match the host left): no win; a draw played without internet, of an unknown mode (counted
            // as TRAINING GROUND) against an unnamed enemy (PLAYER); a win because the opponent left.
            gs.RecordMatch(ProfileTests.Dict("won", true, "ended", true, "mode_id", "squad"));
            gs.RecordMatch(ProfileTests.Dict("draw", true, "mode_id", "battle", "local", true));
            gs.RecordMatch(ProfileTests.Dict("won", true, "opponent_left", true, "mode_id", "lonewolf", "enemy", "RIVAL", "enemy_id", rival));
            var h = (List<object>)p["history"];
            Assert.That(Json(h[2]), Is.EqualTo("{\"result\":\"ended\",\"mode\":\"squad\",\"enemy\":\"PLAYER\",\"id\":\"\",\"score\":0,"
                + "\"enemy_score\":0,\"kills\":0,\"damage\":0,\"headshots\":0,\"t\":1780000000}"));
            Assert.That(Json(h[1]), Is.EqualTo("{\"result\":\"draw\",\"mode\":\"training\",\"enemy\":\"PLAYER\",\"id\":\"\",\"score\":0,"
                + "\"enemy_score\":0,\"kills\":0,\"damage\":0,\"headshots\":0,\"t\":1780000000,\"local\":true}"));
            Assert.That(Json(h[0]), Is.EqualTo("{\"result\":\"won\",\"mode\":\"lonewolf\",\"enemy\":\"RIVAL\",\"id\":\"" + rival
                + "\",\"score\":0,\"enemy_score\":0,\"kills\":0,\"damage\":0,\"headshots\":0,\"t\":1780000000,\"left_by_them\":true}"));
            Assert.That(p["wins"], Is.EqualTo(2L));
            Assert.That(Json(p["recent"]), Is.EqualTo("[{\"id\":\"" + rival + "\",\"name\":\"RIVAL\",\"t\":1780000000}]"),
                "each opponent once, newest first");

            // The career numbers stop at COUNTER_MAX; hits never above shots, headshots never above hits.
            p["damage"] = GameState.COUNTER_MAX - 10;
            gs.RecordMatch(ProfileTests.Dict("damage", 100L, "shots", 5L, "hits", 90L, "headshots", 500L, "mode_id", "training"));
            Assert.That(p["damage"], Is.EqualTo(GameState.COUNTER_MAX));
            Assert.That(p["shots"], Is.EqualTo(45L));
            Assert.That(p["hits"], Is.EqualTo(45L));
            Assert.That(p["headshots"], Is.EqualTo(45L));
            Assert.That(Saves(files), Is.EqualTo(7));
        }

        [Test]
        public void AMatchWithoutInternetStaysInHistoryItsOpponentIsNoRecentPlayer()
        {
            // main's game.gd record_match, tests/lan_unit_check.gd _recent: RECENT lists online players, whom a tap can
            // challenge or add as a friend online; a phone met on a Wi-Fi may never be online
            GameState gs = Fresh(out MemoryFiles _);
            string rival = ProfileTests.Id("rival"), them = ProfileTests.Id("wifi");
            gs.RecordMatch(ProfileTests.Dict("won", true, "mode_id", "lonewolf", "enemy", "RIVAL ONE", "enemy_id", rival));
            string before = Json(gs.Profile["recent"]);
            gs.RecordMatch(ProfileTests.Dict("mode_id", "lonewolf", "enemy", "WIFI WOLF", "enemy_id", them, "won", true, "local", true,
                "score_player", 2L, "score_bot", 1L));
            var last = (GDict)((List<object>)gs.Profile["history"])[0];
            Assert.That(last.Get("local"), Is.EqualTo(true));
            Assert.That(last.Get("id"), Is.EqualTo(them), "HISTORY keeps who it was");
            Assert.That(gs.Profile["wins"], Is.EqualTo(2L), "it counts as any other match");
            Assert.That(Json(gs.Profile["recent"]), Is.EqualTo(before), "not in RECENT");
            gs.RecordMatch(ProfileTests.Dict("mode_id", "lonewolf", "enemy", "NET WOLF", "enemy_id", them, "won", false,
                "score_player", 0L, "score_bot", 2L));
            var recent = (List<object>)gs.Profile["recent"];
            Assert.That(recent.Count, Is.EqualTo(2), "an online match puts the opponent in RECENT");
            Assert.That(((GDict)recent[0])["id"], Is.EqualTo(them));
            Assert.That(((GDict)recent[0])["name"], Is.EqualTo("NET WOLF"));
        }

        [Test]
        public void HistoryKeepsTheLastTwentyMatchesAndRecentTheLastTwentyOpponents()
        {
            GameState gs = Fresh(out MemoryFiles _);
            for (int i = 0; i < 25; i++)
            {
                string n = i.ToString(CultureInfo.InvariantCulture);
                gs.RecordMatch(ProfileTests.Dict("won", true, "kills", (long)i, "mode_id", "lonewolf", "enemy", "P" + n,
                    "enemy_id", ProfileTests.Id("p" + n)));
            }
            var h = (List<object>)gs.Profile["history"];
            var r = (List<object>)gs.Profile["recent"];
            Assert.That(h.Count, Is.EqualTo(GameState.MAX_HISTORY));
            Assert.That(r.Count, Is.EqualTo(GameState.MAX_RECENT));
            Assert.That(((GDict)h[0])["enemy"], Is.EqualTo("P24"), "newest first");
            Assert.That(((GDict)h[GameState.MAX_HISTORY - 1])["enemy"], Is.EqualTo("P5"));
            Assert.That(((GDict)r[GameState.MAX_RECENT - 1])["name"], Is.EqualTo("P5"));
            Assert.That(gs.Profile["kills"], Is.EqualTo(300L), "0 + 1 + ... + 24");
            Assert.That(gs.Profile["wins"], Is.EqualTo(25L));
        }

        [Test]
        public void MarkLogsEachMarkOncePerRun()
        {
            var log = new RecordingLog();
            var gs = new GameState(new MemoryFiles(), null, null, log);
            gs.Mark("lobby");
            gs.Mark("lobby");
            gs.Mark("match");
            Assert.That(log.Lines, Is.EqualTo(new[] { "print: [LoneWolf] lobby", "print: [LoneWolf] match" }));
            new GameState(new MemoryFiles(), null, null, log).Mark("lobby");     // the next run
            Assert.That(log.Lines.Count, Is.EqualTo(3));
        }

        [Test]
        public void AReleaseBuildMarksNothing()
        {
            // game.gd mark: only where Guard.logs_marks (a debug or QA build); a quiet mark is not remembered either.
            var log = new RecordingLog();
            var guard = new Guard(GuardTests.TestId, "dev", null, null, log) { LogsMarks = false };
            var gs = new GameState(new MemoryFiles(), null, guard, log);
            gs.Mark("lobby");
            Assert.That(log.Lines, Is.Empty);
            guard.LogsMarks = true;
            gs.Mark("lobby");
            Assert.That(log.Lines, Is.EqualTo(new[] { "print: [LoneWolf] lobby" }));
        }

        // ------------------------------------------------------------ helpers

        /// A first start's GameState (no files): its profile writable, each save going to files.
        static GameState Fresh(out MemoryFiles files)
        {
            files = new MemoryFiles();
            return ProfileTests.Loaded(files, ProfileTests.TestGuard(null), null);
        }

        static int Saves(MemoryFiles files) => files.Ops.FindAll(o => o == "write " + Tmp).Count;

        static GDict Friends(GameState gs) => (GDict)gs.Profile["friends"];

        static List<object> Blocked(GameState gs) => (List<object>)gs.Profile["blocked"];

        static List<object> Muted(GameState gs) => (List<object>)gs.Profile["muted"];

        static string Json(object v) => GodotJson.Stringify(v, "", false);

        static string Numbers(GDict p)
        {
            var parts = new List<string>();
            foreach (string k in GameState.PROFILE_COUNTERS)
                parts.Add(k + " " + GV.Str(p[k]));
            return string.Join(", ", parts);
        }

        /// Runs check in the invariant culture, de-DE and tr-TR (whose letter cases are not Godot's).
        static void InCultures(Action check)
        {
            CultureInfo culture = CultureInfo.CurrentCulture, ui = CultureInfo.CurrentUICulture;
            try
            {
                foreach (string name in new[] { "", "de-DE", "tr-TR" })
                {
                    CultureInfo.CurrentCulture = new CultureInfo(name);
                    CultureInfo.CurrentUICulture = new CultureInfo(name);
                    check();
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = culture;
                CultureInfo.CurrentUICulture = ui;
            }
        }
    }
}
