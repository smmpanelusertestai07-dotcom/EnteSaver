// Data lane, STEP 3b (PLAN 2.5g, 3.5): THE REVERSE GOLDEN of the save files. The Godot fallback build (PLAN 10.5) must
// be able to take over a phone the Unity build has used: Godot 4.7.2, with the game's own code at the pin (09a26717,
// the game at 1.14.1 and later: settings v12, which this build writes since sp-release ported it; make_save.gd's pin
// 19eeff1 before), reads the settings, profile and HUD layout files this port wrote and holds what the Unity game held.
// Goldens/Save/from_unity/<phone>/ holds seven phones as this build leaves them (FromUnity.Phones: GameState on a
// MemoryFiles, its Guard keyed for make_save.gd's test device, "test-device-0001" with the secret "dev", the clock at
// its CLOCK_UNIX; the HUD layout written by GameState.WriteJson, the writer of game.gd's save_hud_layout, from layouts
// in the HUD editor's form: the hud lane's HudLayout, which makes that form, gets its own reverse golden in
// Goldens/Hud). Goldens/Save/read_from_unity.gd (its header says how to run it) puts each phone into a user:// of its
// own and runs game.gd _ready's loads on it: _apply_saved_settings(_load_json(SETTINGS_PATH)); _load_profile, which
// verifies with guard.gd's verify_dict keyed for the same test device and saves over a profile whose signature fails;
// _load_json(HUD_PATH), which hud_layout.gd's current() takes. Then it saves what it holds as the game saves it
// (persist_settings, save_profile, the HUD editor's save) and writes everything into from_unity/read_by_godot.json.
// These tests hold that to what this build held when it wrote each phone (every setting; the whole profile, verified,
// nothing flagged, nothing saved over; the layout taken, each widget where it was put) and to what this build reads
// from the same files; and Godot's own save of what it read must be the file it read, byte for byte, but where the
// file holds keys of a later version (this build keeps them, Godot drops them), this game's own (the muted players, more
// blocks than the 50 of the Godot game: ProfileTests.AsGodotKeepsIt) or a layout as read ("_v": 5.0, which the editor's
// save writes as 5). [Category("Golden")]: they read Goldens/Save and write nothing but MemoryFiles, so
// core's IL2CPP golden runner runs them on the phone, in de-DE.
// To make the phones again (a change to what this build writes, a new phone): WA_MAKE_GOLDENS=save with the explicit
// FromUnityGoldenMaker (Tools/dotnet_test.sh "FullyQualifiedName~FromUnityGoldenMaker"), then read_from_unity.gd;
// review both diffs and commit both.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Save.Tests
{
    /// The reverse golden's phones: the user:// files this build leaves on each, and what the game held when it wrote
    /// them.
    internal static class FromUnity
    {
        internal const string Pin = "09a26717";
        internal const string Folder = "from_unity";
        internal const string ReadByGodot = "read_by_godot.json";
        /// FromUnityGoldenMaker writes the phones only with WA_MAKE_GOLDENS=save in the environment.
        internal const string MakeSwitch = "WA_MAKE_GOLDENS";
        internal const string MakeValue = "save";
        internal const string SettingsFile = "settings.json", ProfileFile = "profile.json", HudFile = "hud_layout.json";
        /// What read_from_unity.gd runs on each phone (read_by_godot.json "loaders").
        internal const string Loaders = "autoload/game.gd _ready: _apply_saved_settings(_load_json(SETTINGS_PATH)), "
            + "_load_profile() (autoload/guard.gd verify_dict), hud_layout = _load_json(HUD_PATH) and scripts/hud_layout.gd "
            + "current(); then persist_settings(), save_profile(), save_hud_layout(HudLayout.to_save(HudLayout.current()))";

        /// The phones (Goldens/Save/from_unity/<name>/), in the folder's order.
        internal static readonly string[] Names = { "corners", "cut_short", "later_keys", "migrated", "muted", "new", "played" };

        /// The files a phone may hold: the three saves and write_json's companions.
        internal static readonly string[] UserFiles =
        {
            "hud_layout.json", "hud_layout.json.bak", "hud_layout.json.tmp", "profile.json", "profile.json.bak",
            "profile.json.tmp", "settings.json", "settings.json.bak", "settings.json.tmp",
        };

        /// One phone as this build left it.
        internal sealed class Phone
        {
            public string About;
            /// Its files: user:// name -> bytes.
            public readonly SortedDictionary<string, byte[]> Files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
            /// For each save, the file game.gd's read_json takes (the save, else its .bak; "" when there is neither)
            /// and what the game held when it wrote that file (null: none).
            public string SettingsFrom = "", ProfileFrom = "", HudFrom = "";
            public GDict SettingsHeld, ProfileHeld, HudHeld;
            /// The file holds keys of a later version, which this build keeps and writes back and Godot drops.
            public bool SettingsLater, ProfileLater;
            /// The profile holds what only this game keeps (ProfileTests.AsGodotKeepsIt): Godot's own save is without it.
            public bool ProfileOwn;
            /// The layout is in the HUD editor's form (HudLayout.to_save: "_v" an int, places and sizes at 0.0001,
            /// the opacity at 0.01), which the editor's next save writes again byte for byte; else it is a layout as
            /// read_json read it (every number a float, "_v": 5.0), as save_hud_layout(hud_layout) writes it.
            public bool HudEditorForm;
        }

        /// Every phone, made now (the same bytes each time, in any culture).
        internal static SortedDictionary<string, Phone> Phones()
        {
            var phones = new SortedDictionary<string, Phone>(StringComparer.Ordinal)
            {
                ["corners"] = Corners(),
                ["cut_short"] = CutShort(),
                ["later_keys"] = LaterKeys(),
                ["migrated"] = Migrated(),
                ["muted"] = Muted(),
                ["new"] = New(),
                ["played"] = Played(),
            };
            CarryOver.ResetForTests();
            return phones;
        }

        // ------------------------------------------------------------ the phones

        static Phone New()
        {
            var p = new Phone { About = "new: a new install's first saves (the settings as they are, the profile's first save stamps \"created\")" };
            Begin(out MemoryFiles files, out FakeClock clock, out RecordingLog log);
            GameState gs = Start(files, clock, log, p);
            gs.PersistSettings();
            gs.SaveProfile();
            Held(p, gs);
            return Done(p, files, gs, log);
        }

        static Phone Played()
        {
            var p = new Phone
            {
                About = "played: the Unity game played on a new install: every setting changed, a profile in use (a name typed with "
                    + "accented letters, the name card and wardrobe, friends, requests, blocks, matches of every mode and result), "
                    + "the HUD edited; each save written more than once, so each has its .bak",
            };
            Begin(out MemoryFiles files, out FakeClock clock, out RecordingLog log);
            GameState gs = Start(files, clock, log, p);
            GDict profile = gs.Profile;
            // The login: a made-up name typed with accented letters (clean_name folds them), past the guest prompt.
            profile["name"] = gs.CleanName("  W\u00f6lf\u00e9 \u00d8rn-\u00d1\u00e5x ");
            profile["name_set"] = true;
            profile["guest_ok"] = true;
            gs.SaveProfile();
            // SETTINGS: every setting as the golden phone "changed" has it (each key off its default), then the lobby's
            // choices.
            var changed = (GoldenObject)((GoldenObject)((GoldenObject)((GoldenObject)SettingsTests.Expected["cases"])["changed"])["loaded"])["value"];
            foreach (string k in changed.Keys)
                if (k != "settings_version")
                    gs.Settings[k] = Plain(changed[k]);
            gs.PersistSettings();
            gs.Mode = "training";
            gs.SetTeamType("duo");
            gs.Practice = false;
            gs.SaveSettings();
            // The NAME CARD and the WARDROBE.
            clock.Advance(60, 60);
            profile["bundle"] = "royal";
            profile["avatar"] = "frostbite";
            profile["banner"] = "aurora";
            profile["signature"] = gs.CleanText("F\u00fcr den Sieg! 100%", GameState.SIGNATURE_MAX);
            profile["lobby_pose"] = "lobby_shift";
            profile["victory_pose"] = "victory";
            gs.SaveProfile();
            // Friends, the requests the relay's messages leave (cloud.gd: {"name", "t"}), a request taken back
            // offline, blocks (a friend blocked is a friend no more).
            gs.AddFriend(ProfileTests.Id("friend-a"), "Alpha One");
            gs.AddFriend(ProfileTests.Id("friend-b"), "Zo\u00eb");
            gs.AddFriend(ProfileTests.Id("friend-c"), "Bravo-2");
            ((GDict)profile["friend_in"])[ProfileTests.Id("asker-a")] = ProfileTests.Dict("name", "ASKER", "t", 1780000100L);
            ((GDict)profile["friend_out"])[ProfileTests.Id("asked-a")] = ProfileTests.Dict("name", "ASKED", "t", 1780000200L);
            ((List<object>)profile["withdrawn"]).Add(ProfileTests.Id("gone-a"));
            gs.SaveProfile();
            clock.Advance(60, 60);
            gs.Block(ProfileTests.Id("rude-a"), "Rude Guy");
            gs.Block(ProfileTests.Id("friend-c"));
            // Matches: counted when they start, recorded when they end (the arena and ResultsScreen).
            foreach (GDict result in Matches())
            {
                clock.Advance(30, 30);
                gs.CountMatch((string)result["mode_id"]);
                clock.Advance(300, 300);
                gs.RecordMatch(result);
            }
            // The HUD editor's saves: the layout once as it is, then as the player put it.
            GDict layout = EditorLayout();
            Assert.That(GameState.WriteJson(files, GameState.HUD_PATH, layout), Is.True);
            GDict edited = layout.Duplicate(true);
            Put(edited, "joystick", 0.1875, 0.7215, 0.2875, 0.65, "l");
            Put(edited, "fire_r", 0.8432, 0.6612, 0.1985, 0.95, "r");
            Put(edited, "scope", 0.5517, 0.3333, 0.13, 0.5, "c");
            Put(edited, "medkit", 0.1832, 0.897, 0.108, 0.1, "l");
            Put(edited, "minimap", 0.08, 0.16, 0.3, 1.0, "l");
            Put(edited, "weapons", 0.8705, 0.2013, 0.12, 0.9, "r");
            Put(edited, "repick", 0.75, 0.3, 0.056, 0.95, "r");
            Assert.That(GameState.WriteJson(files, GameState.HUD_PATH, edited), Is.True);
            Held(p, gs);
            p.HudFrom = HudFile;
            p.HudHeld = edited;
            p.HudEditorForm = true;
            return Done(p, files, gs, log);
        }

        /// Matches of every mode and result, as ResultsScreen hands them to RecordMatch.
        static GDict[] Matches() => new[]
        {
            // TRAINING GROUND against a bot: won.
            ProfileTests.Dict("mode_id", "training", "won", true, "kills", 5L, "xp", 150L, "deaths", 1L, "headshots", 2L,
                "damage", 820L, "shots", 64L, "hits", 31L, "score_player", 5L, "score_bot", 2L, "time", 312L, "enemy", "BOT REX",
                "enemy_id", ""),
            // LONE WOLF online: lost to a player, who joins RECENT.
            ProfileTests.Dict("mode_id", "lonewolf", "won", false, "kills", 3L, "xp", 60L, "deaths", 5L, "headshots", 1L,
                "damage", 610L, "shots", 80L, "hits", 22L, "score_player", 3L, "score_bot", 5L, "time", 420L, "enemy", "RIVAL",
                "enemy_id", ProfileTests.Id("rival-a")),
            // LONE WOLF on the local network: a draw with a friend.
            ProfileTests.Dict("mode_id", "lonewolf", "draw", true, "kills", 4L, "xp", 80L, "deaths", 4L, "headshots", 0L,
                "damage", 700L, "shots", 50L, "hits", 25L, "score_player", 4L, "score_bot", 4L, "time", 500L, "enemy", "ALPHA ONE",
                "enemy_id", ProfileTests.Id("friend-a"), "local", true),
            // DUO with a friend and a bot, quit (QUIT MATCH: LEFT, no win whatever "won" says).
            ProfileTests.Dict("mode_id", "duo", "won", true, "left", true, "team", true, "team_size", 2L, "bots", 1L, "with", "ZOE",
                "kills", 2L, "xp", 20L, "deaths", 2L, "headshots", 1L, "damage", 300L, "shots", 30L, "hits", 9L, "score_player", 1L,
                "score_bot", 3L, "time", 200L, "enemy", "PLAYER", "enemy_id", ""),
            // SQUAD that its host ended (ENDED, no win).
            ProfileTests.Dict("mode_id", "squad", "ended", true, "team", true, "team_size", 4L, "bots", 6L, "with", "", "kills", 1L,
                "xp", 10L, "deaths", 1L, "headshots", 0L, "damage", 120L, "shots", 12L, "hits", 4L, "score_player", 0L, "score_bot", 0L,
                "time", 90L, "enemy", "PLAYER", "enemy_id", ""),
            // LONE WOLF won when the other player left.
            ProfileTests.Dict("mode_id", "lonewolf", "won", true, "opponent_left", true, "kills", 6L, "xp", 200L, "deaths", 0L,
                "headshots", 4L, "damage", 1300L, "shots", 40L, "hits", 30L, "score_player", 5L, "score_bot", 1L, "time", 250L,
                "enemy", "RIVAL TWO", "enemy_id", ProfileTests.Id("rival-b")),
        };

        static Phone LaterKeys()
        {
            var p = new Phone
            {
                About = "later_keys: a later Godot version's files carried over (settings v11 and a profile v3 signed by Godot, each "
                    + "with keys this version does not know: Goldens/Save/settings/unknown_key.json and profile/unknown_key.json, "
                    + "make_save.gd); this build keeps those keys and writes them back, the profile signed with them",
            };
            Begin(out MemoryFiles files, out FakeClock clock, out RecordingLog log);
            files.Files[GameState.SETTINGS_PATH] = GoldenBytes("settings/unknown_key.json");
            files.Files[GameState.PROFILE_PATH] = GoldenBytes("profile/unknown_key.json");
            GameState gs = Start(files, clock, log, p);
            gs.Settings["fps"] = 90L;
            gs.SaveSettings();
            gs.AddFriend(ProfileTests.Id("friend-z"), "Zulu");
            Held(p, gs);
            p.SettingsLater = p.ProfileLater = true;
            return Done(p, files, gs, log);
        }

        /// Keys of a later version holding JSON's corners: text with quotes, a backslash, a slash, other scripts, an
        /// emoji, U+2028 and control characters; numbers Godot spells or signs in other forms (a tenth, a third, 1e20, a
        /// tiny one, whole ones, one near a whole number, 1e15); lists and maps, nested and empty; and map keys whose
        /// order differs between code points (Godot's sort) and UTF-16 (U+FF5E and an emoji). Every number a double, as
        /// a phone's JSON reader gives them.
        static GDict LaterCorners() => ProfileTests.Dict("zz_later", ProfileTests.Dict(
            "text", "\u00e9 \"q\" \\ / \u20ac \ud83d\ude00 \u2028 tab\t nl\n cr\r bs\b ff\f ctl\u0001 end",
            "empty", "",
            "ratio", 0.1, "third", 1.0 / 3.0, "big", 1e20, "tiny", -2.5e-7, "whole", 12345.0, "neg", -42.0,
            "near", 123456.789, "huge", 1e15,
            "list", new List<object> { 1.0, 2.5, true, false, null, "x", new List<object>(), new GDict() },
            "keys", ProfileTests.Dict("z", 1.0, "\u00e9", 2.0, "\uff5e", 3.0, "\ud83d\ude00", 4.0, "A", 5.0, "", 6.0)));

        static Phone Corners()
        {
            var p = new Phone
            {
                About = "corners: files of a later version whose unknown keys hold JSON's corners (LaterCorners), carried over "
                    + "and saved by this build: Godot must verify the profile this build signed over them",
            };
            Begin(out MemoryFiles files, out FakeClock clock, out RecordingLog log);
            // The later version's files: this version's settings and profile with those keys, the profile signed with
            // them, written as write_json writes (a stand-in for that version's own save, made here).
            GameState later = Start(files, clock, log, p);
            GDict settings = later.Settings.Duplicate(true);
            settings.Merge(LaterCorners(), false);
            Assert.That(GameState.WriteJson(files, GameState.SETTINGS_PATH, settings), Is.True);
            GDict profile = later.Profile.Duplicate(true);
            profile["name"] = "LATER PLAYER";
            profile["name_set"] = true;
            profile["created"] = 1779000000L;
            profile.Merge(LaterCorners(), false);
            Assert.That(GameState.WriteJson(files, GameState.PROFILE_PATH, ProfileTests.TestGuard(null).SignDict(profile)), Is.True);
            // The Unity game's run on them.
            CarryOver.ResetForTests();
            GameState gs = Start(files, clock, log, p);
            gs.Settings["vol_music"] = 40L;
            gs.PersistSettings();
            gs.AddFriend(ProfileTests.Id("friend-y"), "Yankee");
            Held(p, gs);
            p.SettingsLater = p.ProfileLater = true;
            return Done(p, files, gs, log);
        }

        static Phone Migrated()
        {
            var p = new Phone
            {
                About = "migrated: a player of an early Godot version carried over (Goldens/Save/settings/v1.json, profile/v1.json "
                    + "signed by Godot, hud/edited.json: make_save.gd): this build migrated the settings and the profile and saved "
                    + "them (the files it read are the .bak), and saved the HUD layout back as it read it (every number a float)",
            };
            Begin(out MemoryFiles files, out FakeClock clock, out RecordingLog log);
            files.Files[GameState.SETTINGS_PATH] = GoldenBytes("settings/v1.json");
            files.Files[GameState.PROFILE_PATH] = GoldenBytes("profile/v1.json");
            files.Files[GameState.HUD_PATH] = GoldenBytes("hud/edited.json");
            GameState gs = Start(files, clock, log, p);
            gs.PersistSettings();
            gs.SaveProfile();
            GDict asRead = CarryOver.ReadJson(files, clock, log, GameState.HUD_PATH, out bool unreadable, out string from);
            Assert.That(unreadable, Is.False, p.About);
            Assert.That(from, Is.EqualTo(GameState.HUD_PATH), p.About);
            Assert.That(GameState.WriteJson(files, GameState.HUD_PATH, asRead), Is.True);
            Held(p, gs);
            p.HudFrom = HudFile;
            p.HudHeld = asRead;
            return Done(p, files, gs, log);
        }

        static Phone Muted()
        {
            var p = new Phone
            {
                About = "muted: this game's own lists: a player who muted three others (the key \"muted\", which the Godot game never "
                    + "had) and blocked 60 (the Godot game keeps 50)",
            };
            Begin(out MemoryFiles files, out FakeClock clock, out RecordingLog log);
            GameState gs = Start(files, clock, log, p);
            gs.PersistSettings();
            gs.Profile["name"] = "QUIET ONE";
            gs.Profile["name_set"] = true;
            gs.Profile["guest_ok"] = true;
            gs.AddFriend(ProfileTests.Id("friend-a"), "Alpha One");
            for (int i = 0; i < 60; i++)
            {
                string n = i.ToString(CultureInfo.InvariantCulture);
                clock.Advance(60, 60);
                gs.Block(ProfileTests.Id("rude-" + n), i % 2 == 0 ? "RUDE " + n : "");
            }
            gs.Mute(ProfileTests.Id("friend-a"), "Alpha One");
            clock.Advance(60, 60);
            gs.Mute(ProfileTests.Id("loud-a"), "Zo\u00eb");
            gs.Mute(ProfileTests.Id("rude-0"));
            files.Files.Remove(GameState.PROFILE_PATH + ".bak");     // (as on the phone "new": the save alone says it all)
            Held(p, gs);
            p.ProfileOwn = true;
            return Done(p, files, gs, log);
        }

        static Phone CutShort()
        {
            var p = new Phone
            {
                About = "cut_short: each save written once, then a second save of each cut short between write_json's renames "
                    + "(the app killed): the first save is the .bak, the second one's .tmp is left, the save itself is gone; "
                    + "read_json takes the .bak",
            };
            Begin(out MemoryFiles files, out FakeClock clock, out RecordingLog log);
            GameState gs = Start(files, clock, log, p);
            gs.Settings["fps"] = 30L;
            gs.PersistSettings();
            gs.Profile["name"] = "FIRST SAVE";
            gs.Profile["name_set"] = true;
            gs.SaveProfile();
            GDict layout = EditorLayout();
            Assert.That(GameState.WriteJson(files, GameState.HUD_PATH, layout), Is.True);
            Held(p, gs);
            p.HudHeld = layout;
            p.HudEditorForm = true;
            foreach (string save in new[] { SettingsFile, ProfileFile, HudFile })
                files.FailRename.Add("user://" + save + ".tmp");
            clock.Advance(60, 60);
            gs.Settings["fps"] = 90L;
            gs.PersistSettings();
            gs.Profile["name"] = "SECOND SAVE";
            gs.SaveProfile();
            GDict second = layout.Duplicate(true);
            Put(second, "joystick", 0.2, 0.7, 0.3, 0.6, "l");
            Assert.That(GameState.WriteJson(files, GameState.HUD_PATH, second), Is.False);
            foreach (string save in new[] { SettingsFile, ProfileFile, HudFile })
            {
                Assert.That(files.Files.ContainsKey("user://" + save), Is.False, p.About + ": " + save + " is gone");
                Assert.That(files.Files.ContainsKey("user://" + save + ".tmp"), Is.True, p.About + ": " + save + ".tmp is left");
            }
            p.SettingsFrom = SettingsFile + ".bak";
            p.ProfileFrom = ProfileFile + ".bak";
            p.HudFrom = HudFile + ".bak";
            return Done(p, files, gs, log);
        }

        // ------------------------------------------------------------ helpers

        static void Begin(out MemoryFiles files, out FakeClock clock, out RecordingLog log)
        {
            CarryOver.ResetForTests();
            files = new MemoryFiles();
            clock = ProfileTests.Clock();      // make_save.gd CLOCK_UNIX (and a half)
            log = new RecordingLog();
        }

        /// The game's GameState on the phone, loaded as the app's start loads it (game.gd _ready): every save there
        /// reads whole, so both are writable.
        static GameState Start(MemoryFiles files, FakeClock clock, RecordingLog log, Phone p)
        {
            var gs = new GameState(files, clock, ProfileTests.TestGuard(log), log);
            gs.LoadAll();
            Assert.That(gs.SettingsReadOnly, Is.False, p.About + ": the settings read whole");
            Assert.That(gs.ProfileReadOnly, Is.False, p.About + ": the profile read whole");
            return gs;
        }

        /// The settings and the profile were last written as the game holds them now.
        static void Held(Phone p, GameState gs)
        {
            p.SettingsFrom = SettingsFile;
            p.SettingsHeld = gs.Settings.Duplicate(true);
            p.ProfileFrom = ProfileFile;
            p.ProfileHeld = gs.Profile.Duplicate(true);
        }

        /// The phone's files, once nothing was quarantined or said and no other file is there.
        static Phone Done(Phone p, MemoryFiles files, GameState gs, RecordingLog log)
        {
            Assert.That(gs.Unreadable, Is.Empty, p.About);
            Assert.That(CarryOver.Lines(), Is.Empty, p.About + ": nothing quarantined");
            Assert.That(log.Lines, Is.Empty, p.About + ": nothing to say");
            Assert.That(gs.ProfileVerified, Is.True, p.About);
            foreach (KeyValuePair<string, byte[]> f in files.Files)
            {
                string name = CarryOver.Name(f.Key);
                Assert.That(UserFiles, Does.Contain(name), p.About + ": " + f.Key + " is a save or its companion");
                p.Files[name] = (byte[])f.Value.Clone();
            }
            return p;
        }

        /// The default layout as the HUD editor saves it, HudLayout.to_save(HudLayout.current()) with nothing moved:
        /// Godot's own Goldens/Save/hud/default.json, each number as its text spells it ("_v" an int, the rest floats).
        static GDict EditorLayout() => (GDict)Plain(GoldenJson.Load("Save", "hud/default.json"));

        /// A widget as the HUD editor puts it: its centre, size and opacity (to_save's steps: 0.0001, 0.01) and its
        /// anchor; all inside hud_layout.gd resolve's ranges and off the old default places it moves (MOVED).
        static void Put(GDict layout, string id, double x, double y, double s, double o, string a)
        {
            var w = (GDict)layout[id];
            w["x"] = x;
            w["y"] = y;
            w["s"] = s;
            w["o"] = o;
            w["a"] = a;
        }

        /// A golden's JSON as the game holds it: GDict, List<object>, long (an int's spelling), double, string, bool.
        internal static object Plain(object golden)
        {
            if (golden is GoldenObject o)
            {
                var d = new GDict();
                foreach (string k in o.Keys)
                    d[k] = Plain(o[k]);
                return d;
            }
            if (golden is List<object> list)
                return list.ConvertAll(Plain);
            return golden;
        }

        internal static byte[] GoldenBytes(string file) => File.ReadAllBytes(Path.Combine(GoldenJson.Dir("Save"), file));

        /// Goldens/Save/from_unity.
        internal static string Dir() => Path.Combine(GoldenJson.Dir("Save"), Folder);

        /// The names in a folder (its files, or its folders), in ordinal order.
        internal static List<string> NamesIn(string[] paths)
        {
            var names = new List<string>();
            foreach (string path in paths)
                names.Add(Path.GetFileName(path));
            names.Sort(StringComparer.Ordinal);
            return names;
        }

        internal static string Sha256(byte[] bytes)
        {
            using (SHA256 sha = SHA256.Create())
                return GuardTests.Hex(sha.ComputeHash(bytes));
        }
    }

    [Category("Golden")]
    public class FromUnityTests
    {
        static SortedDictionary<string, FromUnity.Phone> made;
        static GoldenObject read;

        /// This build's phones, made once a run (FromUnity.Phones: the same bytes each time).
        static SortedDictionary<string, FromUnity.Phone> Made => made ??= FromUnity.Phones();

        /// from_unity/read_by_godot.json: what read_from_unity.gd read on each phone.
        static GoldenObject Read => read ??= (GoldenObject)GoldenJson.Load("Save", FromUnity.Folder + "/" + FromUnity.ReadByGodot);

        static GoldenObject Godot(string phone, string part) =>
            (GoldenObject)((GoldenObject)((GoldenObject)Read["phones"])[phone])[part];

        static IEnumerable<string> Phones() => FromUnity.Names;

        [SetUp]
        [TearDown]
        public void Forget() => CarryOver.ResetForTests();      // (CarryOver.Lines: this run's, static)

        [Test]
        public void TheFolderHoldsThePhonesThisBuildWritesByteForByte()
        {
            string dir = FromUnity.Dir();
            Assert.That(Directory.Exists(dir), Is.True, "Goldens/Save/from_unity: FromUnityGoldenMaker makes it, read_from_unity.gd reads it");
            Assert.That(FromUnity.NamesIn(Directory.GetDirectories(dir)), Is.EqualTo(FromUnity.Names), "from_unity holds this build's phones");
            Assert.That(FromUnity.NamesIn(Directory.GetFiles(dir)), Is.EqualTo(new[] { FromUnity.ReadByGodot }), "and what Godot read of them");
            GuardTests.InEachCulture(() =>
            {
                SortedDictionary<string, FromUnity.Phone> phones = FromUnity.Phones();
                Assert.That(phones.Keys, Is.EqualTo(FromUnity.Names));
                foreach (KeyValuePair<string, FromUnity.Phone> e in phones)
                {
                    string phoneDir = Path.Combine(dir, e.Key);
                    Assert.That(Directory.GetDirectories(phoneDir), Is.Empty, e.Key);
                    Assert.That(FromUnity.NamesIn(Directory.GetFiles(phoneDir)), Is.EqualTo(e.Value.Files.Keys), e.Key + ": its files");
                    foreach (KeyValuePair<string, byte[]> f in e.Value.Files)
                    {
                        // (the phones were made at version 12 of the settings: SettingsV13)
                        bool settings = f.Key.StartsWith(FromUnity.SettingsFile, StringComparison.Ordinal);
                        Assert.That(File.ReadAllBytes(Path.Combine(phoneDir, f.Key)), Is.EqualTo(settings ? SettingsV13.TextAsV12(f.Value) : f.Value),
                            e.Key + "/" + f.Key + ": this build writes it as it is there (else make the phones again, then let Godot read them)");
                    }
                }
            });
        }

        [Test]
        public void GodotReadEveryPhoneAtThePinWithTheGamesOwnLoadersAndWroteNothing()
        {
            Assert.That(Read["pin"], Is.EqualTo(FromUnity.Pin), "read at the pin (read them again when the pin moves)");
            Assert.That((string)Read["godot"], Does.StartWith("4.7.2-stable"));
            Assert.That(Read["test_unique_id"], Is.EqualTo(GuardTests.TestId), "Guard keyed for make_save.gd's test device");
            Assert.That(Read["test_secret"], Is.EqualTo("dev"));
            Assert.That(Read["loaders"], Is.EqualTo(FromUnity.Loaders));
            var phones = (GoldenObject)Read["phones"];
            Assert.That(phones.Keys, Is.EqualTo(FromUnity.Names), "Godot read every phone");
            foreach (string phone in FromUnity.Names)
            {
                var given = (GoldenObject)((GoldenObject)phones[phone])["given"];
                string phoneDir = Path.Combine(FromUnity.Dir(), phone);
                List<string> there = FromUnity.NamesIn(Directory.GetFiles(phoneDir));
                Assert.That(given.Keys, Is.EqualTo(there), phone + ": Godot was given the phone's files");
                foreach (string f in there)
                {
                    byte[] bytes = File.ReadAllBytes(Path.Combine(phoneDir, f));
                    var g = (GoldenObject)given[f];
                    Assert.That(g["bytes"], Is.EqualTo((long)bytes.Length), phone + "/" + f);
                    Assert.That(g["sha256"], Is.EqualTo(FromUnity.Sha256(bytes)), phone + "/" + f + ": Godot read these bytes");
                }
                Assert.That(((GoldenObject)phones[phone])["unchanged"], Is.EqualTo(true),
                    phone + ": Godot's loads wrote nothing (game.gd saves over a profile whose signature fails)");
            }
        }

        [TestCaseSource(nameof(Phones))]
        public void GodotHoldsEverySettingTheUnityGameSaved(string phone)
        {
            FromUnity.Phone p = Made[phone];
            GoldenObject g = Godot(phone, "settings");
            Assert.That(g["read_from"], Is.EqualTo(p.SettingsFrom), phone + ": the file read_json takes");
            if (p.SettingsHeld == null)
            {
                Assert.That(g.Has("loaded"), Is.False, phone);
                return;
            }
            var loaded = (GoldenObject)g["loaded"];
            AssertHolds(SettingsV13.AsV12(p.SettingsHeld, phone), loaded["value"], loaded["types"], phone + " settings: what Godot holds is what the Unity game held");
            Assert.That(g["saved_back_same"], Is.EqualTo(!p.SettingsLater), phone + (p.SettingsLater
                ? ": Godot's persist_settings drops the later version's keys this build kept"
                : ": Godot's persist_settings writes the file it read, byte for byte"));
        }

        [TestCaseSource(nameof(Phones))]
        public void GodotVerifiesTheProfileTheUnityGameSignedAndHoldsItWhole(string phone)
        {
            FromUnity.Phone p = Made[phone];
            GoldenObject g = Godot(phone, "profile");
            Assert.That(g["read_from"], Is.EqualTo(p.ProfileFrom), phone + ": the file read_json takes");
            if (p.ProfileHeld == null)
            {
                Assert.That(g.Has("loaded"), Is.False, phone);
                return;
            }
            Assert.That(g["verified"], Is.EqualTo(true),
                phone + ": guard.gd verifies the signature this build made (else game.gd keeps only the name and saves over the file)");
            Assert.That((List<object>)g["flags"], Is.Empty, phone + ": Guard flags nothing");
            // The text both games sign: Godot's canonical form of the file is this build's of the same bytes.
            byte[] file = File.ReadAllBytes(Path.Combine(FromUnity.Dir(), phone, p.ProfileFrom));
            var parsed = (GDict)GodotJson.ParseString(new UTF8Encoding(false).GetString(file));
            GDict check = ProfileTests.TestGuard(null).VerifyDict(parsed);
            Assert.That(check["ok"], Is.EqualTo(true), phone);
            Assert.That(g["signed_text"], Is.EqualTo(GodotJson.Stringify(check["data"], "", true)), phone + ": the canonical text both games sign");
            // The profile as the Unity game held it, in the form it signed (Guard's canonical: a whole float is an int).
            var loaded = (GoldenObject)g["loaded"];
            AssertHolds(Guard.Canonical(ProfileTests.AsGodotKeepsIt(p.ProfileHeld)), loaded["value"], loaded["types"],
                phone + " profile: what Godot holds is what the Unity game held");
            Assert.That(g["saved_back_same"], Is.EqualTo(!p.ProfileLater && !p.ProfileOwn), phone + (p.ProfileLater || p.ProfileOwn
                ? ": Godot's save_profile drops the later version's keys this build kept, and what only this game keeps"
                : ": Godot's save_profile writes the file it read, byte for byte (the same signature)"));
        }

        [TestCaseSource(nameof(Phones))]
        public void GodotTakesTheHudLayoutTheUnityGameSaved(string phone)
        {
            FromUnity.Phone p = Made[phone];
            GoldenObject g = Godot(phone, "hud_layout");
            Assert.That(g["read_from"], Is.EqualTo(p.HudFrom), phone + ": the file read_json takes");
            if (p.HudHeld == null)
            {
                Assert.That(g.Has("loaded"), Is.False, phone);
                return;
            }
            // What Godot holds (Game.hud_layout) is what this build reads from the phone (every number a float) ...
            var files = new MemoryFiles();
            foreach (KeyValuePair<string, byte[]> f in p.Files)
                files.Files["user://" + f.Key] = f.Value;
            GDict mine = CarryOver.ReadJson(files, ProfileTests.Clock(), null, GameState.HUD_PATH, out bool unreadable, out string from);
            Assert.That(unreadable, Is.False, phone);
            Assert.That(from, Is.EqualTo("user://" + p.HudFrom), phone);
            var loaded = (GoldenObject)g["loaded"];
            GuardDictTests.AssertTyped(mine, loaded["value"], loaded["types"], phone + " HUD layout: what Godot holds is what this build reads");
            // ... which is the layout the Unity game saved, every number the same.
            Assert.That(Numbers(mine), Is.EqualTo(Numbers(p.HudHeld)), phone + ": the layout the Unity game saved");
            Assert.That(g["uses_saved"], Is.EqualTo(true), phone + ": hud_layout.gd's current() takes it (\"_v\" is its VERSION)");
            // Every widget where the Unity game put it.
            var current = (GoldenObject)((GoldenObject)g["current"])["value"];
            var ids = new List<string>(p.HudHeld.Keys());
            ids.Remove("_v");
            Assert.That(current.Keys, Is.EquivalentTo(ids), phone + ": every widget of hud_layout.gd's DEFAULTS is in the layout");
            foreach (string id in ids)
            {
                var w = (GDict)p.HudHeld[id];
                var c = (GoldenObject)current[id];
                foreach (string k in new[] { "x", "y", "s", "o" })
                    Assert.That(GuardTests.Num(c[k]), Is.EqualTo(GuardTests.Num(w[k])), phone + ": " + id + "." + k);
                Assert.That(c["a"], Is.EqualTo(w["a"]), phone + ": " + id + ".a");
            }
            Assert.That(g["saved_back_same"], Is.EqualTo(p.HudEditorForm), phone + (p.HudEditorForm
                ? ": the HUD editor's save in Godot writes the file it read, byte for byte"
                : ": the HUD editor's save in Godot writes \"_v\" as an int where the layout as read has 5.0"));
        }

        [TestCaseSource(nameof(Phones))]
        public void ThisBuildReadsThePhoneAsGodotReadIt(string phone)
        {
            // Both games read the same phone the same way: the files Godot read, read by this build's start.
            var files = new MemoryFiles();
            string phoneDir = Path.Combine(FromUnity.Dir(), phone);
            foreach (string f in FromUnity.NamesIn(Directory.GetFiles(phoneDir)))
                files.Files["user://" + f] = File.ReadAllBytes(Path.Combine(phoneDir, f));
            var log = new RecordingLog();
            var gs = new GameState(files, ProfileTests.Clock(), ProfileTests.TestGuard(log), log);
            gs.LoadAll();
            Assert.That(gs.Unreadable, Is.Empty, phone);
            Assert.That(log.Lines, Is.Empty, phone + ": nothing to say");
            Assert.That(gs.SettingsReadOnly || gs.ProfileReadOnly, Is.False, phone + ": both writable");
            Assert.That(gs.ProfileVerified, Is.True, phone);
            GoldenObject settings = Godot(phone, "settings"), profile = Godot(phone, "profile");
            if (settings.Has("loaded"))
            {
                var loaded = (GoldenObject)settings["loaded"];
                GuardDictTests.AssertTyped(SettingsV13.AsV12(gs.Settings, phone), loaded["value"], loaded["types"], phone + " settings: this build reads what Godot read");
            }
            if (profile.Has("loaded"))
            {
                var loaded = (GoldenObject)profile["loaded"];
                GuardDictTests.AssertTyped(ProfileTests.AsGodotKeepsIt(gs.Profile), loaded["value"], loaded["types"],
                    phone + " profile: this build reads what Godot read");
                Assert.That(GodotJson.Stringify(gs.Profile, "", true), Is.EqualTo(GodotJson.Stringify(Made[phone].ProfileHeld, "", true)),
                    phone + " profile: this build reads all it wrote, what only it keeps too");
            }
        }

        /// held is Godot's value of the golden with Godot's type for each part (GuardDictTests.AssertTyped), a
        /// dictionary's keys in any order: what Godot's load makes of a saved map (friends, requests, the modes'
        /// numbers) is in the file's order, its keys sorted, where the game that saved it holds them as they came.
        /// ThisBuildReadsThePhoneAsGodotReadIt holds the order: this build's load of the file gives Godot's.
        static void AssertHolds(object held, object value, object types, string where)
        {
            if (types is GoldenObject keys)
            {
                Assert.That(held, Is.TypeOf<GDict>(), where);
                var d = (GDict)held;
                List<string> names = keys.Keys.ConvertAll(k =>
                    k.StartsWith(StringNameKey, StringComparison.Ordinal) ? k.Substring(StringNameKey.Length) : k);
                Assert.That(d.Keys(), Is.EquivalentTo(names), where + ": the keys");
                for (int i = 0; i < names.Count; i++)
                    AssertHolds(d[names[i]], ((GoldenObject)value)[names[i]], keys[keys.Keys[i]], where + "." + names[i]);
                return;
            }
            if (types is List<object> items)
            {
                Assert.That(held, Is.TypeOf<List<object>>(), where);
                var a = (List<object>)held;
                Assert.That(a.Count, Is.EqualTo(items.Count), where + ": the size");
                for (int i = 0; i < items.Count; i++)
                    AssertHolds(a[i], ((List<object>)value)[i], items[i], where + "[" + i.ToString(CultureInfo.InvariantCulture) + "]");
                return;
            }
            GuardDictTests.AssertTyped(held, value, types, where);
        }

        /// A StringName key in Godot's types (GDScript's d.t = v), a String key here (GuardDictTests.AssertTyped).
        const string StringNameKey = "(StringName)";

        /// A JSON value with every number as a double (an int's spelling and a float's alike): to compare values.
        static object Numbers(object v)
        {
            switch (v)
            {
                case long l:
                    return (double)l;
                case GDict d:
                    var sorted = new SortedDictionary<string, object>(StringComparer.Ordinal);
                    foreach (KeyValuePair<string, object> e in d)
                        sorted[e.Key] = Numbers(e.Value);
                    return sorted;
                case List<object> list:
                    return list.ConvertAll(Numbers);
            }
            return v;
        }
    }

    /// Makes Goldens/Save/from_unity/<phone>/ (the reverse golden's phones, FromUnity.Phones), only when asked for by
    /// name with WA_MAKE_GOLDENS=save; every phone folder there is made anew (a phone this build no longer makes goes),
    /// read_by_godot.json stays until read_from_unity.gd (Godot) reads the phones again and FromUnityTests compares. It
    /// writes into the Goldens folder: not a golden suite, never run on the phone.
    public class FromUnityGoldenMaker
    {
        [Test, Explicit("writes Goldens/Save/from_unity (WA_MAKE_GOLDENS=save)")]
        public void MakeThePhonesForGodotToRead()
        {
            if (Environment.GetEnvironmentVariable(FromUnity.MakeSwitch) != FromUnity.MakeValue)
                Assert.Ignore(FromUnity.MakeSwitch + "=" + FromUnity.MakeValue + " makes the reverse golden's phones");
            try
            {
                SortedDictionary<string, FromUnity.Phone> phones = FromUnity.Phones();
                string dir = FromUnity.Dir();
                Directory.CreateDirectory(dir);
                foreach (string old in Directory.GetDirectories(dir))
                    Directory.Delete(old, true);
                foreach (KeyValuePair<string, FromUnity.Phone> e in phones)
                {
                    string phoneDir = Path.Combine(dir, e.Key);
                    Directory.CreateDirectory(phoneDir);
                    foreach (KeyValuePair<string, byte[]> f in e.Value.Files)
                        File.WriteAllBytes(Path.Combine(phoneDir, f.Key), f.Value);
                    TestContext.WriteLine("from_unity/" + e.Key + ": " + string.Join(", ", e.Value.Files.Keys));
                }
                TestContext.WriteLine("wrote " + phones.Count.ToString(CultureInfo.InvariantCulture)
                    + " phones into Goldens/Save/from_unity; now run read_from_unity.gd on them");
            }
            finally
            {
                CarryOver.ResetForTests();
            }
        }
    }
}
