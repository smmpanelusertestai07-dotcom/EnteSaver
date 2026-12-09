// Data lane, STEP 1f: tests/run_tests.gd's cases on the profile, names, modes, friends, blocks and records (pin
// 19eeff1; the file's last commit there ab0fb96), each a [Test] named as its Godot function in PascalCase and ported
// check for check with Godot's words (the settings' cases: RunTestsSettingsTests; menus_unit.gd's: MenusUnitTests).
// A check on another lane's class is that lane's and is named where it is left out: LobbyProfile's names and texts
// and Loading's match card (ui), Cloud (relay, social), CharacterModel's clips (world, after hero); the tables
// game.gd's sanitizers read from CharacterModel and LobbyProfile are SaveTables'. Where the port differs from
// game.gd on purpose (PLAN 2.5b: a profile that does not verify is kept as it reads, read-only, where game.gd keeps
// only its name) the test says so and checks the port's rule. Game is a GameState as the test run has the autoload
// (Autoload). They need the foundation lane's GDict, GV, GodotJson and GStr (Runtime.NeedProfile).
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules;
using static WolfArena.Save.Tests.Gd;

namespace WolfArena.Save.Tests
{
    public class RunTestsProfileTests
    {
        [SetUp]
        public void Forget() => CarryOver.ResetForTests();

        [TearDown]
        public void ForgetAgain() => CarryOver.ResetForTests();

        [Test]
        public void TestGuard_NamesAndProfile()
        {
            // run_tests.gd _test_guard: its name and profile checks (its speed checks are GuardTests.TestGuard_SpeedCheck,
            // its signed-profile checks GuardDictTests.TestGuard_SignedProfile; its SecureNum checks are SecureNum's, the
            // foundation lane's).
            Runtime.NeedProfile();
            GameState game = new Autoload().Game;
            Assert.That(game.CleanName("  [color=red]hacker[/color]\u0007\u202e"), Is.EqualTo("COLORREDHACKER"),
                "player names keep only A-Z 0-9 space _ - . (14 max)");
            game.Profile.Merge(Dict("name", "", "bundle", "nope", "matches", -5L, "wins", 9L, "kills", -1L, "xp", -40L), true);
            game.SanitizeProfile();
            GDict p = game.Profile;
            Assert.That(Text(p["name"], "ROOKIE") && Text(p["bundle"], "default"), "profile: empty name and unknown outfit fall back");
            Assert.That(Int(p["matches"], 0) && Int(p["wins"], 0) && Int(p["kills"], 0) && Int(p["xp"], 0),
                "profile: counts are never negative and wins never exceed matches");
        }

        [Test]
        public void TestModes()
        {
            // run_tests.gd _test_modes, check for check (it goes on with _test_rounds_to_win and _test_mode_counters,
            // below, and Loading's _test_match_card and _test_start_screens: the ui lane's).
            Runtime.NeedProfile();
            GameState game = new Autoload().Game;
            Assert.That(GameState.MODE_NAMES.Count == 2 && GameState.MODE_NAMES["training"] == "TRAINING GROUND"
                && GameState.MODE_NAMES["lonewolf"] == "LONE WOLF", "two modes: TRAINING GROUND and LONE WOLF");
            SetDefaults(game);
            Assert.That(GameState.DEFAULT_MODE == "training" && Text(GameState.DEFAULT_SETTINGS["mode"], "training") && game.Mode == "training",
                "TRAINING GROUND is the default (START plays a bot match)");
            game.Mode = "lonewolf";
            Assert.That(game.Mode == "lonewolf" && Text(game.Settings["mode"], "lonewolf") && game.ModeName() == "LONE WOLF",
                "the mode is kept as a setting");
            game.Mode = "royale";
            Assert.That(game.Mode == "training" && game.ModeName() == "TRAINING GROUND", "an unknown mode sets TRAINING GROUND");
            Assert.That(game.ModeName("lonewolf") == "LONE WOLF" && game.ModeName("nope") == "TRAINING GROUND", "a given mode's name");
            foreach (string m in GameState.MODE_NAMES.Keys)
            {
                game.Mode = m;
                Assert.That(game.Mode == m && game.ModeName() == GameState.MODE_NAMES[m] && game.ModeName(m) == GameState.MODE_NAMES[m]
                    && game.ModeName().Length > 0, "mode_name() covers " + m);
                Assert.That(D(GameState.DefaultProfile()["modes"]).Has(m), "the profile keeps numbers for " + m);
            }
        }

        [Test]
        public void TestRoundsToWin()
        {
            // run_tests.gd _test_rounds_to_win, check for check. Godot's test run is not an exported game, so
            // LW_ROUNDS_TO_WIN counts there; the port asks the platform (here one that is not an exported game either).
            Runtime.NeedProfile();
            Services.Reset();
            try
            {
                Services.Register<IPlatform>(new FakePlatform());
                GameState game = new Autoload().Game;
                string env = Environment.GetEnvironmentVariable("LW_ROUNDS_TO_WIN") ?? "";
                long first = env != "" ? Math.Max(GStr.ToInt(env), 1) : GameState.ROUNDS_TO_WIN;
                game.RoomRules = new GDict();
                Assert.That(GameState.ROUNDS_TO_WIN == 5 && game.RoundsToWin() == first && game.RoundsToWin(true) == first,
                    "a plain match is first to " + N(first));
                game.RoomRules = Dict("rounds", 3L);
                Assert.That(game.RoundsToWin(true) == 3 && game.RoundsToWin(false) == first, "a custom room's rounds count online only");
                game.RoomRules = Dict("rounds", 99L);
                Assert.That(game.RoundsToWin(true), Is.EqualTo(7), "a room plays first to 7 at most");
                game.RoomRules = Dict("rounds", -2L);
                Assert.That(game.RoundsToWin(true), Is.EqualTo(1), "a room plays first to 1 at least");
            }
            finally
            {
                Services.Reset();
            }
        }

        [Test]
        public void TestModeCounters()
        {
            // run_tests.gd _test_mode_counters, check for check.
            Runtime.NeedProfile();
            GameState game = new Autoload().Game;
            game.Profile = GameState.DefaultProfile();
            game.CountMatch("training");
            game.RecordMatch(Dict("won", true, "kills", 3L, "xp", 200L, "mode_id", "training", "mode", "TRAINING GROUND"));
            game.CountMatch("lonewolf");
            game.RecordMatch(Dict("won", false, "kills", 1L, "xp", 60L, "mode_id", "lonewolf", "mode", "LONE WOLF"));
            game.CountMatch("lonewolf");
            game.RecordMatch(Dict("won", true, "kills", 2L, "xp", 300L, "mode_id", "lonewolf"));
            GDict p = game.Profile;
            Assert.That(GV.Int(p["matches"]) == 3 && GV.Int(p["wins"]) == 2 && GV.Int(p["kills"]) == 6 && GV.Int(p["xp"]) == 560,
                "the totals count every mode");
            Assert.That(Eq(ModeOf(p, "training"), Counts(1, 1, 3)), "TRAINING GROUND counts its own match, win and kills");
            Assert.That(Eq(ModeOf(p, "lonewolf"), Counts(2, 1, 3)), "LONE WOLF counts its own matches, win and kills");
            game.CountMatch("royale");
            game.RecordMatch(Dict("won", true, "kills", 1L, "xp", 10L, "mode_id", "royale"));
            Assert.That(Eq(ModeOf(p, "training"), Counts(2, 2, 4)) && GV.Int(p["matches"]) == 4, "an unknown mode counts as TRAINING GROUND");
            game.SanitizeProfile();
            Assert.That(Eq(ModeOf(game.Profile, "lonewolf"), Counts(2, 1, 3)), "the per-mode numbers survive the save check");
        }

        [Test]
        public void TestProfileKeys()
        {
            // run_tests.gd _test_profile_keys, check for check, but for LobbyProfile.avatar_name(), BANNER_NAMES and
            // banner_name() (the profile page's words: the ui lane's); CharacterModel.BUNDLE_INFO and bundle_info() and
            // LobbyProfile.AVATAR_NAMES are SaveTables'. Its last check moves the clock between the two saves, so
            // "later ones keep it" cannot pass by the same second.
            Runtime.NeedProfile();
            var godot = new Autoload();
            GameState game = godot.Game;
            GDict d = GameState.DefaultProfile();
            var missing = new List<object>();
            foreach (string k in new[] { "profile_version", "guest_ok", "created", "avatar", "banner", "signature", "deaths", "headshots",
                "damage", "shots", "hits", "rounds_won", "rounds_lost", "time_played", "modes", "recent", "blocked", "friend_in",
                "friend_out", "withdrawn" })
            {
                if (!d.Has(k))
                    missing.Add(k);
            }
            Assert.That(missing.Count == 0, "the profile has the new keys (missing " + Str(missing) + ")");
            Assert.That(Int(d["profile_version"], GameState.PROFILE_VERSION) && Bool(d["guest_ok"], false) && Int(d["created"], 0)
                && Text(d["avatar"], "emblem") && Text(d["banner"], "default") && Text(d["signature"], "") && A(d["recent"]).Count == 0
                && A(d["blocked"]).Count == 0 && D(d["friend_in"]).Count == 0 && D(d["friend_out"]).Count == 0
                && A(d["withdrawn"]).Count == 0, "the new profile keys start empty");
            bool zero = true;
            foreach (string k in GameState.PROFILE_COUNTERS)
                zero &= Int(d[k], 0);
            foreach (string m in GameState.RECORD_MODES.Keys)
                zero &= Eq(ModeOf(d, m), Counts(0, 0, 0));
            Assert.That(zero, "every counter starts at 0, per mode too");
            List<string> avatars = game.AvatarIds();
            bool listed = avatars.Contains("emblem") && avatars[0] == "emblem";
            foreach (string b in SaveTables.BUNDLE_INFO_IDS)
                listed &= avatars.Contains(b);
            foreach (string a in GameState.AVATAR_ART)
                listed &= avatars.Contains(a);
            Assert.That(listed, "avatars: the emblem first, the drawn pictures and every outfit's portrait");
            var seen = new HashSet<string>(avatars, StringComparer.Ordinal);
            bool drawnOk = GameState.AVATAR_ART.Count >= 8;
            foreach (string a in GameState.AVATAR_ART)
                drawnOk &= SaveTables.BundleInfoId(a) != a && SaveTables.AVATAR_NAMES.ContainsKey(a);
            Assert.That(seen.Count == avatars.Count && drawnOk, "every picture id is used once, a drawn picture is no outfit's id and has its name");
            var bannerIds = new HashSet<string>(GameState.BANNERS, StringComparer.Ordinal);
            Assert.That(bannerIds.Count == GameState.BANNERS.Count && GameState.BANNERS.Count >= 12 && GameState.BANNERS[0] == "default",
                "every name card id is used once, the default first, each with its name");
            var ids = new List<object>();
            for (int i = 0; i < 70; i++)
                ids.Add(Id("player" + N(i)));
            Assert.That(game.IsPlayerId(ids[0]) && !game.IsPlayerId(GStr.Left((string)ids[0], 31)) && !game.IsPlayerId(new string('z', 32))
                && !game.IsPlayerId(42L), "player ids are 32 hex characters");
            Assert.That(game.CleanText("  Hi, [b]you[/b]!  ", 30) == "HI BYOUB" && game.CleanText("abcdefgh", 5) == "ABCDE",
                "typed text keeps the name characters, up to a length");

            // Out-of-range and malformed values (an edited save, a bug) are repaired.
            var recent = new List<object> { Dict("id", "not-an-id", "name", "X", "t", 1L) };
            for (int i = 0; i < 25; i++)
                recent.Add(Dict("id", ids[i], "name", "  foe " + N(i) + "!", "t", 1700000000L + i));
            recent.Insert(2, Dict("id", ids[0], "name", "AGAIN", "t", 5L));     // the same player again: only the newer entry stays
            recent.Add("junk");
            var reqs = Dict("bad", Dict("name", "X", "t", 1L), (string)ids[65], "not a dict");
            for (int i = 0; i < 60; i++)
                reqs[(string)ids[i]] = Dict("name", "asker " + N(i), "t", i == 0 ? -5L : 1700000000L);
            var pals = new GDict();
            for (int i = 0; i < 55; i++)
                pals[(string)ids[i]] = Dict("name", "pal " + N(i));
            var blocked = ids.GetRange(0, 60);
            blocked.AddRange(List(ids[0], "zz", 42L));
            var withdrawn = List(ids[3], 7L, "zz", ids[3]);
            withdrawn.AddRange(ids.GetRange(4, 56));
            game.Profile = GameState.DefaultProfile();
            game.Profile.Merge(Dict("guest_ok", "yes", "created", -9L, "avatar", "dragon", "banner", "gold",
                "signature", "  [b]Hello[/b] world: the very best player of all time!! ", "deaths", -1L, "damage", 3.7,
                "shots", 10L, "hits", 25L, "headshots", 40L, "time_played", -60L, "rounds_won", 4.0, "rounds_lost", 2L,
                "modes", Dict("training", Dict("matches", 3L, "wins", 9L, "kills", -2L), "battle", Dict("matches", 5L)),
                "recent", recent, "blocked", blocked, "friend_in", reqs, "friend_out", reqs.Duplicate(true),
                "friends", pals, "withdrawn", withdrawn), true);
            game.SanitizeProfile();
            GDict p = game.Profile;
            Assert.That(Bool(p["guest_ok"], false) && Int(p["created"], 0) && Text(p["avatar"], "emblem") && Text(p["banner"], "default"),
                "profile: a wrong flag, time, avatar or banner falls back");
            Assert.That(Text(p["signature"], "BHELLOB WORLD THE VERY BEST PL"),
                "profile: the signature keeps name characters, 30 at most (" + Str(p["signature"]) + ")");
            Assert.That(Int(p["deaths"], 0) && Int(p["damage"], 3) && Int(p["time_played"], 0) && Int(p["rounds_won"], 4)
                && Int(p["rounds_lost"], 2), "profile: counters are whole numbers, never negative");
            Assert.That(Int(p["hits"], 10) && Int(p["headshots"], 10), "profile: hits never exceed shots, headshots never exceed hits");
            Assert.That(Eq(D(p["modes"]).Keys(), new List<string>(GameState.RECORD_MODES.Keys)) && Eq(ModeOf(p, "training"), Counts(3, 3, 0))
                && Eq(ModeOf(p, "lonewolf"), Counts(0, 0, 0)), "profile: one set of numbers per mode, wins never above matches");
            List<object> r0 = A(p["recent"]);
            Assert.That(r0.Count == GameState.MAX_RECENT && Eq(r0[0], Dict("id", ids[0], "name", "FOE 0", "t", 1700000000L))
                && Eq(D(r0[1])["id"], ids[1]) && Eq(D(r0[19])["id"], ids[19]), "profile: 20 recent players at most, newest first, each once");
            List<object> b0 = A(p["blocked"]);
            Assert.That(b0.Count == GameState.MAX_BLOCKED && Eq(b0.ConvertAll(e => D(e)["id"]), ids.GetRange(0, 50))
                && Eq(b0[0], Dict("id", ids[0], "name", "", "t", 0L)),
                "profile: 50 blocks at most, valid ids each once; a bare id is a block without a name");
            Assert.That(Eq(p["withdrawn"], ids.GetRange(3, 50)),
                "profile: 50 requests to delete at most, valid ids each once (" + N(A(p["withdrawn"]).Count) + ")");
            foreach (string k in new[] { "friend_in", "friend_out" })
            {
                GDict r = D(p[k]);
                Assert.That(r.Count == GameState.MAX_REQUESTS && r.Has((string)ids[0]) && !r.Has("bad") && !r.Has((string)ids[65])
                    && !r.Has((string)ids[50]) && Eq(r[(string)ids[0]], Dict("name", "ASKER 0", "t", 0L))
                    && Int(D(r[(string)ids[1]])["t"], 1700000000), "profile: " + k + " keeps 50 valid requests");
            }
            Assert.That(D(p["friends"]).Count == GameState.MAX_FRIENDS && Eq(D(p["friends"])[(string)ids[0]], Dict("name", "PAL 0")),
                "profile: 50 friends at most");
            game.Profile["blocked"] = List(Dict("id", ids[1], "name", "  rude guy! ", "t", 1700000000L), Dict("id", ids[1], "name", "AGAIN"),
                Dict("id", "zz"), Dict("name", "X"), ids[2], 42L, Dict("id", ids[3], "name", 5L, "t", -4L));
            game.SanitizeProfile();
            Assert.That(Eq(game.Profile["blocked"], List(Dict("id", ids[1], "name", "RUDE GUY", "t", 1700000000L),
                Dict("id", ids[2], "name", "", "t", 0L), Dict("id", ids[3], "name", "", "t", 0L))),
                "profile: a block keeps a cleaned name and its time (" + Str(game.Profile["blocked"]) + ")");
            game.Profile["avatar"] = "royal";
            game.SanitizeProfile();
            Assert.That(game.Profile["avatar"], Is.EqualTo("royal"), "an outfit's portrait is a valid avatar");
            bool kept = true;
            foreach (string a in GameState.AVATAR_ART)
            {
                game.Profile["avatar"] = a;
                game.SanitizeProfile();
                kept &= Text(game.Profile["avatar"], a);
            }
            foreach (string b in GameState.BANNERS)
            {
                game.Profile["banner"] = b;
                game.SanitizeProfile();
                kept &= Text(game.Profile["banner"], b);
            }
            Assert.That(kept, "every drawn picture and every banner is kept when a saved profile loads");

            // The signature covers the new keys too.
            game.Profile = GameState.DefaultProfile();
            game.Profile.Merge(Dict("guest_ok", true, "recent", List(Dict("id", ids[1], "name", "RIVAL", "t", 1700000000L)),
                "blocked", List(ids[2])), true);
            ModeOf(game.Profile, "training")["wins"] = 1L;
            ModeOf(game.Profile, "training")["matches"] = 2L;
            var parsed = (GDict)GodotJson.ParseString(GodotJson.Stringify(godot.Guard.SignDict(game.Profile), "\t"));
            Assert.That(godot.Guard.VerifyDict(parsed)["ok"], Is.EqualTo(true), "a profile with the new keys verifies after a JSON round trip");
            var edits = new List<KeyValuePair<string, Action<GDict>>> {
                Edit("per-mode wins", x => ModeOf(x, "training")["wins"] = 2L),
                Edit("recent players", x => D(A(x["recent"])[0])["name"] = "FAKE"),
                Edit("blocks", x => A(x["blocked"]).Clear()),
                Edit("requests to delete", x => A(x["withdrawn"]).Add(ids[4])),
                Edit("friend requests", x => D(x["friend_in"])[(string)ids[3]] = Dict("name", "X", "t", 1L)),
                Edit("guest login", x => x["guest_ok"] = false),
            };
            foreach (KeyValuePair<string, Action<GDict>> edit in edits)
            {
                GDict copy = parsed.Duplicate(true);
                edit.Value(copy);
                Assert.That(godot.Guard.VerifyDict(copy)["ok"], Is.EqualTo(false), "the signature covers the " + edit.Key);
            }
            // The first save stamps the creation time, later ones keep it.
            game.SaveProfile();
            long created = GV.Int(game.Profile["created"]);
            godot.Clock.Advance(60.0, 60.0);
            game.SaveProfile();
            Assert.That(created > 1600000000 && GV.Int(game.Profile["created"]) == created, "the first save stamps \"created\", later ones keep it");
        }

        [Test]
        public void TestProfileMigration()
        {
            // run_tests.gd _test_profile_migration, check for check, but for its last: game.gd keeps only the name of a
            // profile whose signature fails (and then saves over the file); in the migration window the port keeps it
            // as it reads, read-only, so nothing is saved over it (PLAN 2.5b). Both flag the edit.
            Runtime.NeedProfile();
            var godot = new Autoload();
            GameState game = godot.Game;
            string friendId = Id("friend");
            GDict old = Dict("name", "Old Timer", "bundle", "neon", "matches", 12L, "wins", 5L, "kills", 30L, "xp", 2400L, "name_set", true,
                "friends", Dict(friendId, Dict("name", "BUDDY")));
            game.Profile = GameState.DefaultProfile();
            bool ok = game.ApplySavedProfile(godot.AsSaved(old));
            GDict p = game.Profile;
            Assert.That(ok && Bool(p["guest_ok"], true) && Bool(p["name_set"], true), "an old profile whose player chose a name skips the guest login");
            Assert.That(Text(p["name"], "OLD TIMER") && Text(p["bundle"], "neon") && Int(p["matches"], 12) && Int(p["wins"], 5)
                && Int(p["kills"], 30) && Int(p["xp"], 2400) && Eq(p["friends"], Dict(friendId, Dict("name", "BUDDY"))),
                "an old profile keeps its progress, outfit and friends");
            Assert.That(Eq(ModeOf(p, "training"), Counts(12, 5, 30)) && Eq(ModeOf(p, "lonewolf"), Counts(0, 0, 0)),
                "an old profile's totals become TRAINING GROUND's numbers");
            Assert.That(Int(p["profile_version"], GameState.PROFILE_VERSION) && Text(p["avatar"], "emblem") && Text(p["signature"], "")
                && A(p["recent"]).Count == 0 && D(p["friend_in"]).Count == 0 && Int(p["created"], 0) && Int(p["deaths"], 0),
                "an old profile gets the new keys' defaults");
            Assert.That(p["matches"] is long && ModeOf(p, "training")["wins"] is long, "numbers read from JSON are whole numbers again");
            game.Profile = GameState.DefaultProfile();
            game.ApplySavedProfile(godot.AsSaved(Dict("name", "ROOKIE", "matches", 1L, "name_set", false)));
            Assert.That(Bool(game.Profile["guest_ok"], false) && Int(ModeOf(game.Profile, "training")["matches"], 1),
                "an old profile without a chosen name still gets the guest login");

            // A version 2 profile (from before HISTORY) keeps every key and starts with an empty HISTORY.
            GDict v2 = GameState.DefaultProfile();
            v2.Merge(Dict("name", "NEW ONE", "name_set", true, "guest_ok", false, "created", 1780000000L, "avatar", "royal", "signature", "GG",
                "matches", 9L, "wins", 4L, "kills", 11L, "xp", 900L, "deaths", 7L, "headshots", 3L, "damage", 1800L, "shots", 120L, "hits", 40L,
                "rounds_won", 20L, "rounds_lost", 15L, "time_played", 3600L,
                "modes", Dict("training", Counts(6, 3, 8), "lonewolf", Counts(3, 1, 2)),
                "recent", List(Dict("id", Id("r"), "name", "RIVAL", "t", 1780000100L)), "blocked", List(Id("b")),
                "friend_in", Dict(Id("i"), Dict("name", "ASKER", "t", 1780000200L)),
                "friend_out", Dict(Id("o"), Dict("name", "ASKED", "t", 1780000300L)), "friends", Dict(friendId, Dict("name", "BUDDY"))), true);
            v2["profile_version"] = 2L;
            v2.Erase("history");
            GDict v3 = v2.Duplicate(true);
            v3["profile_version"] = 3L;
            v3["history"] = new List<object>();
            // (a profile from before DUO / SQUAD loads their numbers as zeros: Game.RECORD_MODES)
            D(v3["modes"]).Merge(Dict("duo", Counts(0, 0, 0), "squad", Counts(0, 0, 0)));
            v3["blocked"] = List(Dict("id", Id("b"), "name", "", "t", 0L));     // a bare id is a block without a name
            Assert.That(GameState.PROFILE_VERSION == 3 && Eq(GameState.DefaultProfile()["history"], new List<object>()),
                "version 3: a new profile has an empty HISTORY");
            game.Profile = GameState.DefaultProfile();
            ok = game.ApplySavedProfile(godot.AsSaved(v2));
            Assert.That(ok && Eq(game.Profile, v3), "a version 2 profile keeps every key and gets an empty HISTORY");
            GDict odd = v2.Duplicate(true);
            odd["history"] = List(Dict("result", "won", "mode", "training", "enemy", "BOT REX", "id", "", "score", 5L, "enemy_score", 0L,
                "kills", 5L, "damage", 900L, "headshots", 2L, "t", 1780000400L));
            game.Profile = GameState.DefaultProfile();
            ok = game.ApplySavedProfile(godot.AsSaved(odd));
            Assert.That(ok && A(game.Profile["history"]).Count == 0, "the migration to version 3 starts HISTORY empty, whatever the old save holds");
            // A version 3 profile loads back exactly, its HISTORY included.
            v3["history"] = GV.Deep(odd["history"]);
            A(v3["history"]).Add(Dict("result", "draw", "mode", "lonewolf", "enemy", "RIVAL", "id", Id("r"), "score", 4L,
                "enemy_score", 4L, "kills", 4L, "damage", 912L, "headshots", 1L, "t", 1780000300L));
            game.Profile = GameState.DefaultProfile();
            ok = game.ApplySavedProfile(godot.AsSaved(v3));
            Assert.That(ok && Eq(game.Profile, v3), "a version 3 profile loads back exactly (HISTORY kept, no second migration)");
            Assert.That(game.ProfileReadOnly, Is.False, "every save so far verified");
            // An edited save is still rejected, and the edit is flagged (Godot: "only its name is kept"). The port keeps
            // what it reads, read-only: nothing is reset, and nothing is ever saved over the file.
            GDict edited = godot.AsSaved(v2);
            edited["xp"] = 999999L;
            game.Profile = GameState.DefaultProfile();
            ok = game.ApplySavedProfile(edited);
            Assert.That(!ok && Text(game.Profile["name"], "NEW ONE") && Bool(game.Profile["guest_ok"], false) && godot.Guard.Flags.Contains("save"),
                "an edited profile is rejected and flagged");
            Assert.That(game.ProfileReadOnly && Int(game.Profile["xp"], 999999) && Int(ModeOf(game.Profile, "lonewolf")["matches"], 3),
                "PLAN 2.5b: the port keeps what the edited profile holds, read-only");
            game.SaveProfile();
            Assert.That(godot.Files.Ops, Is.Empty, "nothing is saved over it");
        }

        [Test]
        public void TestHistory()
        {
            // run_tests.gd _test_history, check for check.
            Runtime.NeedProfile();
            var godot = new Autoload();
            GameState game = godot.Game;
            game.Profile = GameState.DefaultProfile();
            string rival = Id("rival");
            game.RecordMatch(Dict("won", true, "kills", 5L, "damage", 1176L, "headshots", 3L, "xp", 330L, "mode_id", "training",
                "enemy", "BOT VIPER", "score_player", 5L, "score_bot", 2L, "time", 412.5, "shots", 60L, "hits", 28L, "deaths", 2L, "enemy_id", ""));
            game.RecordMatch(Dict("won", false, "draw", true, "kills", 4L, "damage", 912L, "headshots", 1L, "xp", 150L, "mode_id", "lonewolf",
                "enemy", "night fox!", "score_player", 4L, "score_bot", 4L, "time", 380.0, "shots", 50L, "hits", 20L, "deaths", 4L, "enemy_id", rival));
            List<object> h = A(game.Profile["history"]);
            GDict h0 = D(h[0]), h1 = D(h[1]);
            Assert.That(h.Count == 2 && Text(h0["result"], "draw") && Text(h0["mode"], "lonewolf") && Text(h0["enemy"], "NIGHT FOX")
                && Text(h0["id"], rival) && Int(h0["score"], 4) && Int(h0["enemy_score"], 4) && Int(h0["kills"], 4) && Int(h0["damage"], 912)
                && Int(h0["headshots"], 1) && Text(h1["result"], "won") && Text(h1["mode"], "training") && Text(h1["enemy"], "BOT VIPER")
                && Text(h1["id"], "") && Int(h1["score"], 5) && Int(h1["enemy_score"], 2), "HISTORY keeps each match, newest first (" + Str(h) + ")");
            Assert.That(h0.Count == 10 && GV.Int(h0["t"]) > 1600000000, "a HISTORY entry: the ten keys, the time it ended");
            GDict p = game.Profile;
            Assert.That(Int(p["deaths"], 6) && Int(p["headshots"], 4) && Int(p["damage"], 2088) && Int(p["shots"], 110) && Int(p["hits"], 48)
                && Int(p["rounds_won"], 9) && Int(p["rounds_lost"], 6) && Int(p["time_played"], 792) && Int(p["wins"], 1) && Int(p["kills"], 9),
                "record_match counts the CAREER numbers");
            List<object> recent = A(p["recent"]);
            Assert.That(recent.Count == 1 && Text(D(recent[0])["id"], rival) && Text(D(recent[0])["name"], "NIGHT FOX"),
                "an online opponent becomes a recent player");
            // QUIT MATCH (Arena.record_left): HISTORY says LEFT, never a win; what was played counts.
            game.Profile = GameState.DefaultProfile();
            game.RecordMatch(Dict("won", true, "left", true, "kills", 1L, "damage", 240L, "xp", 0L, "mode_id", "training", "enemy", "BOT ONYX",
                "score_player", 1L, "score_bot", 0L, "time", 95.0, "shots", 12L, "hits", 6L, "deaths", 0L, "enemy_id", ""));
            h = A(game.Profile["history"]);
            p = game.Profile;
            Assert.That(h.Count == 1 && Text(D(h[0])["result"], "left") && Int(D(h[0])["score"], 1) && Int(D(h[0])["kills"], 1)
                && Int(p["wins"], 0) && Int(ModeOf(p, "training")["wins"], 0) && Int(p["kills"], 1) && Int(p["rounds_won"], 1)
                && Int(p["time_played"], 95), "a match left with QUIT MATCH: HISTORY says LEFT, no win, what was played counts");
            game.Profile["history"] = List(Dict("result", "left", "mode", "lonewolf", "enemy", "RIVAL"));
            game.SanitizeProfile();
            h = A(game.Profile["history"]);
            Assert.That(h.Count == 1 && Text(D(h[0])["result"], "left"), "a saved LEFT entry is kept");
            game.Profile = GameState.DefaultProfile();
            game.RecordMatch(Dict("won", false, "kills", 0L, "mode_id", "training", "enemy", "BOT KAI", "shots", 5L, "hits", 9L, "headshots", 30L));
            p = game.Profile;
            Assert.That(Int(p["shots"], 5) && Int(p["hits"], 5) && Int(p["headshots"], 5), "hits never above shots, headshots never above hits");
            for (int i = 0; i < 25; i++)
                game.RecordMatch(Dict("won", i % 2 == 0, "kills", (long)(i % 3), "mode_id", "training", "enemy", "BOT " + N(i), "score_player", 1L));
            h = A(game.Profile["history"]);
            Assert.That(h.Count == GameState.MAX_HISTORY && Text(D(h[0])["enemy"], "BOT 24") && Text(D(h[19])["enemy"], "BOT 5")
                && Text(D(h[0])["result"], "won") && Text(D(h[1])["result"], "lost"), "HISTORY keeps the last " + N(GameState.MAX_HISTORY) + " matches, newest first");
            // Saved entries are checked one by one: wrong ones are dropped, values clamped, names cleaned.
            GDict good = Dict("result", "lost", "mode", "lonewolf", "enemy", "RIVAL", "id", rival, "score", 2L, "enemy_score", 5L, "kills", 2L,
                "damage", 537L, "headshots", 1L, "t", 1780000000L);
            List<object> saved = List("not a match", Dict("result", "champion"), Dict("mode", "training"), 42L, good,
                Dict("result", "won", "mode", "royale", "enemy", "  [b]x[/b]  ", "id", "zz", "score", -3L, "enemy_score", 500L, "kills", 2.7,
                    "damage", "a lot", "headshots", 1e9, "t", -5L, "extra", "dropped"),
                Dict("result", "draw", "enemy", 42L));
            for (int i = 0; i < 30; i++)
                saved.Add(good.Duplicate());
            game.Profile["history"] = saved;
            game.SanitizeProfile();
            h = A(game.Profile["history"]);
            Assert.That(h.Count == GameState.MAX_HISTORY && Eq(h[0], good), "saved HISTORY: unknown results dropped, " + N(GameState.MAX_HISTORY) + " entries at most");
            Assert.That(Eq(h[1], Dict("result", "won", "mode", "training", "enemy", "BXB", "id", "", "score", 0L, "enemy_score", 99L, "kills", 2L,
                "damage", 0L, "headshots", 9999L, "t", 0L)), "saved HISTORY: a bad mode, name, id or number is repaired (" + Str(h[1]) + ")");
            Assert.That(Eq(h[2], Dict("result", "draw", "mode", "training", "enemy", "PLAYER", "id", "", "score", 0L, "enemy_score", 0L, "kills", 0L,
                "damage", 0L, "headshots", 0L, "t", 0L)), "saved HISTORY: missing values are filled in");
            game.Profile["history"] = "nothing";
            game.SanitizeProfile();
            Assert.That(Eq(game.Profile["history"], new List<object>()), "saved HISTORY that is not a list is emptied");
            // The signature covers HISTORY.
            game.Profile["history"] = List(good.Duplicate());
            GDict parsed = godot.AsSaved(game.Profile);
            Assert.That(godot.Guard.VerifyDict(parsed)["ok"], Is.EqualTo(true), "a profile with HISTORY verifies after a JSON round trip");
            GDict editedProfile = parsed.Duplicate(true);
            D(A(editedProfile["history"])[0])["kills"] = 40L;
            Assert.That(godot.Guard.VerifyDict(editedProfile)["ok"], Is.EqualTo(false), "the signature covers HISTORY");
        }

        [Test]
        public void TestBlocking()
        {
            // run_tests.gd _test_blocking: its checks on Game (block, unblock, is_blocked, is_friend, block_lifts and the
            // requests a block drops), check for check. LobbyProfile.known_name, who_label and block_question (BLOCKED's
            // and the BLOCK question's words) are the ui lane's; what Cloud ignores from a blocked player, drop_player
            // and the requests taken back are the relay and social lanes'.
            Runtime.NeedProfile();
            GameState game = new Autoload().Game;
            game.Profile = GameState.DefaultProfile();
            GDict p = game.Profile;
            string x = Id("blocked-x");     // the id the "public key" "blocked-x" makes
            string y = Id("player-y");
            D(p["friends"])[x] = Dict("name", "XENA");
            D(p["friend_in"])[x] = Dict("name", "XENA", "t", 1L);
            D(p["friend_out"])[x] = Dict("name", "XENA", "t", 1L);
            D(p["friends"])[y] = Dict("name", "YURI");
            game.Block(x);
            Assert.That(game.IsBlocked(x) && !game.IsBlocked(y) && !game.IsFriend(x) && !D(p["friend_in"]).Has(x) && !D(p["friend_out"]).Has(x)
                && game.IsFriend(y), "a block drops the friend and the requests either way, nobody else's");
            game.Block(x);
            game.Block("not-an-id");
            Assert.That(A(p["blocked"]).Count, Is.EqualTo(1), "a player is blocked once, a junk id never");
            game.Unblock(x);
            Assert.That(!game.IsBlocked(x) && A(p["blocked"]).Count == 0, "UNBLOCK lifts the block");
            game.Block(x, " xena! ");
            List<object> blocked = A(p["blocked"]);
            Assert.That(blocked.Count == 1 && Text(D(blocked[0])["id"], x) && Text(D(blocked[0])["name"], "XENA")
                && GV.Int(D(blocked[0])["t"]) > 1600000000, "a block keeps the name and the time: BLOCKED names the player after a restart");
            game.Unblock(x);
            var many = new List<string>();
            for (int i = 0; i < GameState.MAX_BLOCKED; i++)
            {
                many.Add(Id("pest" + N(i)));
                game.Block(many[i], i == 0 ? "PEST " + N(i) : "");
            }
            Assert.That(game.BlockLifts().Get("id"), Is.EqualTo(many[0]), "with BLOCKED full the BLOCK question names the block it lifts");
            many.Add(Id("pest" + N(GameState.MAX_BLOCKED)));
            game.Block(many[GameState.MAX_BLOCKED]);
            Assert.That(A(p["blocked"]).Count == GameState.MAX_BLOCKED && !game.IsBlocked(many[0]) && game.IsBlocked(many[1])
                && game.IsBlocked(many[GameState.MAX_BLOCKED]), "at most " + N(GameState.MAX_BLOCKED) + " blocks: one more lifts the oldest");
            A(p["blocked"]).Clear();
            Assert.That(game.BlockLifts().Count, Is.EqualTo(0), "with room in BLOCKED the question lifts nothing");
        }

        [Test]
        public void TestLobbyUiRules_AccentedNames()
        {
            // run_tests.gd _test_lobby_ui_rules: its check on Game.clean_name (the rest is Cloud's, the relay and social
            // lanes', and SettingsPanel's, the ui lane's).
            Runtime.NeedProfile();
            GameState game = new Autoload().Game;
            Assert.That(game.CleanName("Jos\u00e9 M\u00fcller") == "JOSE MULLER" && game.CleanName("Stra\u00dfe") == "STRASSE"
                && game.CleanName("\u0418\u0432\u0430\u043d") == "" && game.CleanName("\u0141ukasz-7") == "LUKASZ-7",
                "accented letters become plain letters, other scripts are left out (" + game.CleanName("Jos\u00e9 M\u00fcller") + ")");
        }

        static KeyValuePair<string, Action<GDict>> Edit(string what, Action<GDict> edit) =>
            new KeyValuePair<string, Action<GDict>>(what, edit);
    }
}
