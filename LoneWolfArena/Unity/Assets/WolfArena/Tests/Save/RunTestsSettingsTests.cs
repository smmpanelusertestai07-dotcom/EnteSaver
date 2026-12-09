// Data lane, STEP 1f: tests/run_tests.gd's cases on the settings and the saves' files (pin 19eeff1; the file's last
// commit there ab0fb96), each a [Test] named as its Godot function in PascalCase and ported check for check with
// Godot's words (the profile's cases: RunTestsProfileTests). A check on another lane's class is that lane's and is
// named where it is left out: HudMinimap and HUD's buttons (hud), SettingsPanel's rows (ui), Player.assist_allowed
// (arena), Effects, PerfGovernor and the AUTO graphics flow (world), crosshair_color() and fps_choices() (the engine
// half: a Color, the screen's refresh rate); the tables game.gd's sanitizers read from Weapons and HUD are
// SaveTables'. Where the port differs from game.gd on purpose (PLAN 2.5b: a file cut short is quarantined, a copy)
// the test says so and checks the port's rule. Game is a GameState as the test run has the autoload (Autoload). The
// settings' sanitizer needs the foundation lane's GMath: Runtime.Need() stands where the first call that needs it
// does, so what comes before runs on every branch and the rest waits (skipped) until GMath is merged.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules;
using static WolfArena.Save.Tests.Gd;

namespace WolfArena.Save.Tests
{
    public class RunTestsSettingsTests
    {
        [SetUp]
        public void Forget() => CarryOver.ResetForTests();

        [TearDown]
        public void ForgetAgain() => CarryOver.ResetForTests();

        [Test]
        public void TestSettingsSanitize()
        {
            // run_tests.gd _test_settings_sanitize, check for check.
            Runtime.Need();
            GameState game = new Autoload(settings: true).Game;
            GDict s = game.Settings;
            s["sens_reddot"] = 5000L;
            s["sens_general"] = -40L;
            s["difficulty"] = 9L;
            s["graphics"] = -1L;
            s["fps"] = 7L;
            s["last_pick"] = "railgun";
            game.SanitizeSettings();
            Assert.That(Int(s["sens_reddot"], 200), "edited red-dot sensitivity is clamped to 200");
            Assert.That(Int(s["sens_general"], 0), "edited sensitivity is clamped to 0..200");
            Assert.That(Int(s["difficulty"], 2) && GameState.DIFFICULTY_NAMES.Count > GV.Int(s["difficulty"]), "difficulty stays a valid index");
            Assert.That(Int(s["graphics"], 0), "graphics level clamped");
            Assert.That(Int(s["fps"], 60), "unknown frame rate falls back to 60");
            Assert.That(Text(s["last_pick"], SaveTables.DEFAULT_PICK), "unknown weapon pick falls back to the default");
        }

        [Test]
        public void TestMinimap_TheSetting()
        {
            // run_tests.gd _test_minimap: its checks on the setting minimap_turns (HudMinimap's view and marks, its
            // turns() and DISPLAY's MINIMAP row are the hud and ui lanes').
            Runtime.NeedProfile();
            GameState game = new Autoload().Game;
            var d = GameState.DEFAULT_SETTINGS;
            Assert.That(Bool(d["minimap_turns"], true) && GameState.BOOL_SETTINGS.Contains("minimap_turns"), "a new install's minimap turns with the view");
            Runtime.Need();
            SetDefaults(game);
            game.ApplySavedSettings(ThroughJson(Dict("settings_version", 6L, "vol_sfx", 40L)));
            Assert.That(Bool(game.Settings["minimap_turns"], true) && Int(game.Settings["vol_sfx"], 40), "a version 6 file gets the turning minimap");
            SetDefaults(game);
            game.ApplySavedSettings(Dict("settings_version", 6L, "minimap_turns", false));
            Assert.That(Bool(game.Settings["minimap_turns"], true),
                "before version 7 the minimap was never a choice: a stray value there gives way to the default");
            SetDefaults(game);
            game.ApplySavedSettings(ThroughJson(Dict("settings_version", 7L, "minimap_turns", false)));
            Assert.That(Bool(game.Settings["minimap_turns"], false), "NORTH UP chosen is kept");
            SetDefaults(game);
            game.ApplySavedSettings(Dict("settings_version", 7L, "minimap_turns", "north"));
            Assert.That(Bool(game.Settings["minimap_turns"], true), "a minimap value that is not true or false falls back to the default");
        }

        [Test]
        public void TestSettingsV6()
        {
            // run_tests.gd _test_settings_v6, check for check, but for crosshair_color() (the engine half's: a Color,
            // white) beside crosshair_scale().
            Runtime.NeedProfile();
            GameState game = new Autoload().Game;
            var d = GameState.DEFAULT_SETTINGS;
            Assert.That(GameState.SETTINGS_VERSION == 11 && Int(d["settings_version"], 11), "settings version 11 (version 8: LEFT FIRE while aiming, "
                + "tests/hud_feedback_unit.gd; version 9: the reference's sensitivity scale; version 10: PAID CHALLENGE INVITES, "
                + "tests/server_unit.gd; version 11: HIT FEEDBACK, tests/hit_feedback_unit.gd)");
            Assert.That(Text(d["mode"], "training") && Bool(d["graphics_auto"], true) && Int(d["graphics"], 1) && Int(d["fps"], 60)
                && Int(d["sens_general"], 65) && Int(d["sens_reddot"], 85) && Int(d["sens_2x"], 65) && Int(d["sens_sniper"], 75)
                && Int(d["sens_freelook"], 65) && Int(d["difficulty"], 1) && Int(d["vol_sfx"], 90) && Int(d["vol_music"], 45)
                && Int(d["vol_voice"], 80) && Text(d["last_pick"], "ar"), "the settings kept keep their defaults");
            Assert.That(Bool(d["dynamic_joystick"], true) && Bool(d["freelook_button"], false),
                "the reference's defaults: the joystick follows the thumb, no free look button");
            Assert.That(Int(d["left_fire"], 1) && Bool(d["reload_button"], true) && Bool(d["switch_button"], true),
                "LEFT FIRE while aiming (v8, the reference's), the owner's RELOAD and SWITCH on");
            Assert.That(Bool(d["vibrate_footsteps"], true) && Bool(d["vibrate_damage"], false) && Bool(d["vibrate_shooting"], false)
                && Bool(d["vibration"], true), "vibration as the reference's rows: enemy footsteps on, taking damage and shooting off, out of a match on");
            foreach (string k in new[] { "show_fps", "crosshair_color", "crosshair_size", "sens_fire", "vol_master" })
            {
                Assert.That(!d.ContainsKey(k) && !GameState.SETTING_RANGES.ContainsKey(k) && !GameState.BOOL_SETTINGS.Contains(k),
                    k + " is no longer a setting");
            }
            var f = GameState.FIXED_SETTINGS;
            Assert.That(Bool(f["show_fps"], false) && Int(f["sens_fire"], 100) && !f.ContainsKey("damage_numbers") && !f.ContainsKey("dynamic_crosshair")
                && Bool(d["damage_numbers"], true) && Bool(d["dynamic_crosshair"], true),
                "no FPS counter, FIRE drags at the view's own sensitivity: fixed; damage numbers and the dynamic crosshair are settings (v8, on)");
            Assert.That(game.CrosshairScale(), Is.EqualTo(GameState.CROSSHAIR_SCALE), "the crosshair is white at its standard size");
            Assert.That(Math.Abs(GameState.CROSSHAIR_SCALE - (0.75 + (1.35 - 0.75) * 0.5)), Is.LessThanOrEqualTo(0.001),
                "the crosshair keeps the size the HUD drew before");
            bool everyBuzz = true;
            foreach (string k in GameState.VIBRATE_KEYS.Values)
                everyBuzz &= d.ContainsKey(k) && GameState.BOOL_SETTINGS.Contains(k);
            Assert.That(everyBuzz, "every kind of buzz has its on/off setting");
            // What each kind of buzz needs.
            SetDefaults(game);
            Assert.That(game.VibrationOn("footsteps") && !game.VibrationOn("damage") && !game.VibrationOn("shooting") && game.VibrationOn("lobby")
                && !game.VibrationOn("nope"), "a new install buzzes for footsteps and in the lobby only");
            game.Settings.Merge(Dict("vibrate_damage", true, "vibrate_footsteps", false), true);
            Assert.That(game.VibrationOn("damage") && !game.VibrationOn("footsteps"), "each row turns its own buzz on and off");
            // Ranges and on/off values.
            Runtime.Need();
            SetDefaults(game);
            game.Settings.Merge(Dict("sens_freelook", -3L, "sens_2x", 900L, "vibrate_damage", "yes", "vibration", 0L, "graphics_auto", new List<object>(),
                "dynamic_joystick", false, "mode", "battle", "vol_sfx", 140L), true);
            game.SanitizeSettings();
            GDict s = game.Settings;
            Assert.That(Int(s["sens_freelook"], 0) && Int(s["sens_2x"], 200) && Int(s["vol_sfx"], 100), "free look and 2x stay in 0..200, a volume in 0..100");
            Assert.That(Bool(s["vibrate_damage"], false) && Bool(s["vibration"], true) && Bool(s["graphics_auto"], true) && Bool(s["dynamic_joystick"], false),
                "an on/off setting that is not true or false falls back to its default; a real one is kept");
            Assert.That(Text(s["mode"], "training"), "an unknown mode falls back to TRAINING GROUND");
            s["mode"] = 7L;
            game.SanitizeSettings();
            Assert.That(Text(s["mode"], "training"), "a mode must be a mode's name");
            // A version 4 file (through JSON, as saved): the values that were fixed then have no say, a picked graphics
            // level keeps AUTO off. Its sensitivities were numbers of the old scale: they start again on version 9's
            // defaults (the reference's scale).
            GDict v4 = ThroughJson(Dict("settings_version", 4L, "graphics", 2L, "sens_general", 150L, "sens_reddot", 120L, "sens_sniper", 60L,
                "vibration", false, "show_fps", true, "crosshair_color", 2L, "crosshair_size", 50L, "sens_fire", 30L, "dynamic_joystick", false,
                "difficulty", 2L, "damage_numbers", false, "bogus", 1L));
            SetDefaults(game);
            game.ApplySavedSettings(v4);
            s = game.Settings;
            Assert.That(Int(s["settings_version"], GameState.SETTINGS_VERSION) && Int(s["graphics"], 2) && Int(s["difficulty"], 2),
                "a version 4 file keeps its settings");
            Assert.That(Int(s["sens_general"], 65) && Int(s["sens_reddot"], 85) && Int(s["sens_sniper"], 75) && Int(s["sens_freelook"], 65)
                && Int(s["sens_2x"], 65), "its sensitivities of the old scale start again on the defaults (" + Str(s["sens_general"]) + ", "
                + Str(s["sens_reddot"]) + ", " + Str(s["sens_sniper"]) + ", " + Str(s["sens_freelook"]) + ", " + Str(s["sens_2x"]) + ")");
            Assert.That(Bool(s["vibration"], true) && Bool(s["vibrate_footsteps"], true) && Bool(s["show_fps"], false) && Int(s["sens_fire"], 100)
                && Bool(s["dynamic_joystick"], true) && !s.Has("crosshair_color") && !s.Has("crosshair_size"),
                "a version 4 file's fixed values give way to version 6's");
            Assert.That(Bool(s["graphics_auto"], false), "a player who picked a graphics level keeps it (AUTO off)");
            Assert.That(Text(s["mode"], "training") && Bool(s["damage_numbers"], true) && !s.Has("bogus"), "fixed behaviour wins, unknown keys are dropped");
            Assert.That(s["sens_freelook"] is long && s["graphics"] is long, "numbers read from JSON are whole numbers again");
            SetDefaults(game);
            game.ApplySavedSettings(Dict("settings_version", 4L, "graphics", 1L));
            Assert.That(Bool(game.Settings["graphics_auto"], true) && Int(game.Settings["sens_freelook"], 65), "at the default graphics level AUTO stays on");
            // A version 5 file: what version 6 dropped goes, a master volume turned down goes into the others, the
            // joystick and free look take the reference's defaults, vibration off stays off everywhere.
            GDict v5 = ThroughJson(Dict("settings_version", 5L, "mode", "lonewolf", "graphics_auto", false, "show_fps", true, "vibration", false,
                "crosshair_color", 3L, "crosshair_size", 140L, "sens_fire", 80L, "sens_freelook", 90L, "sens_2x", 110L, "sens_general", 150L,
                "dynamic_joystick", false, "freelook_button", true, "vol_master", 50L, "vol_sfx", 90L, "vol_music", 41L, "vol_voice", 100L,
                "left_fire", 1L, "switch_button", false));
            SetDefaults(game);
            game.ApplySavedSettings(v5);
            s = game.Settings;
            Assert.That(Text(s["mode"], "lonewolf") && Bool(s["graphics_auto"], false) && Int(s["left_fire"], 1) && Bool(s["switch_button"], false),
                "a version 5 file keeps its settings");
            Assert.That(Int(s["sens_freelook"], 65) && Int(s["sens_2x"], 65) && Int(s["sens_general"], 65),
                "a version 5 file's sensitivities start again on the defaults");
            Assert.That(Bool(s["show_fps"], false) && Int(s["sens_fire"], 100) && !s.Has("crosshair_color") && !s.Has("crosshair_size")
                && !s.Has("vol_master"), "a version 5 file loses the FPS counter, crosshair, fire-button drag and master volume");
            Assert.That(Int(s["vol_sfx"], 45) && Int(s["vol_music"], 21) && Int(s["vol_voice"], 50), "a master volume at 50 goes into effects, music and voice ("
                + Str(s["vol_sfx"]) + ", " + Str(s["vol_music"]) + ", " + Str(s["vol_voice"]) + ")");
            Assert.That(Bool(s["dynamic_joystick"], true) && Bool(s["freelook_button"], false),
                "every player gets the reference's joystick and free look default");
            Assert.That(Bool(s["vibration"], false) && Bool(s["vibrate_footsteps"], false) && Bool(s["vibrate_damage"], false)
                && Bool(s["vibrate_shooting"], false), "vibration turned off stays off in every row");
            SetDefaults(game);
            game.ApplySavedSettings(Dict("settings_version", 5L, "vol_master", GameState.OLD_MASTER_DEFAULT, "vol_sfx", 70L, "vibration", true));
            s = game.Settings;
            Assert.That(Int(s["vol_sfx"], 70) && Int(s["vol_music"], 45) && Bool(s["vibration"], true) && Bool(s["vibrate_footsteps"], true)
                && Bool(s["vibrate_damage"], false), "a master volume left at its default changes nothing; vibration on gets the reference's rows");
            // Older files migrate as before: v1's 0-100 sensitivities are dropped.
            SetDefaults(game);
            game.ApplySavedSettings(Dict("settings_version", 1L, "sens_general", 40L, "sens_reddot", 40L, "dynamic_joystick", false, "vol_music", 10L));
            s = game.Settings;
            Assert.That(Int(s["sens_general"], 65) && Int(s["sens_freelook"], 65) && Int(s["sens_2x"], 65) && Bool(s["dynamic_joystick"], true)
                && Int(s["vol_music"], 10), "a version 1 file migrates as before");
            // A version 6 file keeps its choices.
            GDict v6 = ThroughJson(Dict("settings_version", 6L, "dynamic_joystick", false, "freelook_button", true, "vibrate_damage", true,
                "vibrate_footsteps", false, "vibration", false, "vol_sfx", 33L));
            SetDefaults(game);
            game.ApplySavedSettings(v6);
            s = game.Settings;
            Assert.That(Bool(s["dynamic_joystick"], false) && Bool(s["freelook_button"], true) && Bool(s["vibrate_damage"], true)
                && Bool(s["vibrate_footsteps"], false) && Bool(s["vibration"], false) && Int(s["vol_sfx"], 33),
                "a version 6 file keeps the joystick, free look, vibration and volumes chosen");
            // DELETE MY DATA's reset: a new install's settings, AUTO graphics measuring again (automated: AUTO guesses
            // nothing; here the engine half's hook is unset).
            game.Settings.Merge(Dict("graphics_auto", false, "graphics", 3L, "vibrate_damage", true, "mode", "lonewolf"), true);
            game.ResetSettings();
            s = game.Settings;
            Assert.That(Bool(s["graphics_auto"], true) && Bool(s["vibrate_damage"], false) && Text(s["mode"], "training") && Bool(s["show_fps"], false)
                && Int(s["sens_fire"], 100) && Int(s["settings_version"], GameState.SETTINGS_VERSION), "reset_settings: as on a new install");
        }

        [Test]
        public void TestFpsOptions()
        {
            // run_tests.gd _test_fps_options, check for check, but for fps_choices() (the engine half's: this
            // screen's refresh rate through the platform).
            Runtime.NeedProfile();
            Assert.That(Eq(GameState.FPS_OPTIONS, List(30L, 60L, 90L, 120L)), "the frame-rate setting holds 30, 60, 90 or 120");
            Assert.That(Eq(GameState.FpsOptionsFor(60.0), List(30L, 60L)) && Eq(GameState.FpsOptionsFor(59.94), List(30L, 60L))
                && Eq(GameState.FpsOptionsFor(50.0), List(30L, 60L)), "a 60 Hz (or slower) screen offers 30 and 60");
            Assert.That(Eq(GameState.FpsOptionsFor(90.0), List(30L, 60L, 90L)) && Eq(GameState.FpsOptionsFor(89.0), List(30L, 60L, 90L)),
                "a 90 Hz screen adds 90");
            Assert.That(Eq(GameState.FpsOptionsFor(120.0), List(30L, 60L, 90L, 120L)) && Eq(GameState.FpsOptionsFor(119.88), List(30L, 60L, 90L, 120L))
                && Eq(GameState.FpsOptionsFor(144.0), List(30L, 60L, 90L, 120L)), "a 120 Hz (or faster) screen offers all four");
            Assert.That(Eq(GameState.FpsOptionsFor(double.NaN), List(30L, 60L)) && Eq(GameState.FpsOptionsFor(-1.0), List(30L, 60L))
                && Eq(GameState.FpsOptionsFor(0.0), List(30L, 60L)), "an unknown refresh rate offers 30 and 60");
            Runtime.Need();
            GameState game = new Autoload(settings: true).Game;
            game.Settings["fps"] = 120L;
            game.SanitizeSettings();
            Assert.That(Int(game.Settings["fps"], 120), "120 FPS is a valid setting");
            game.Settings["fps"] = 75L;
            game.SanitizeSettings();
            Assert.That(Int(game.Settings["fps"], 60), "a frame rate outside the options falls back to 60");
        }

        [Test]
        public void TestControlsSettings()
        {
            // run_tests.gd _test_controls_settings: its checks on the settings, check for check. Player.assist_allowed
            // (arena), HUD._button_visible (hud), SettingsPanel's names and notes (ui) and Effects.configure (world) are
            // other lanes'; of a check that mixes them, the settings' half is here.
            Runtime.NeedProfile();
            var d = GameState.DEFAULT_SETTINGS;
            Assert.That(Int(d["aim_precision"], 0) && Int(d["left_fire"], 1) && Bool(d["visual_effects"], true),
                "aim assist and the effects start as before, the left fire button while aiming (v8)");
            Runtime.Need();
            GameState game = new Autoload(settings: true).Game;
            game.Settings.Merge(Dict("aim_precision", 7L, "left_fire", -2L, "visual_effects", "no"), true);
            game.SanitizeSettings();
            Assert.That(Int(game.Settings["aim_precision"], 2) && Int(game.Settings["left_fire"], 0) && Bool(game.Settings["visual_effects"], true),
                "aim precision and the left fire button are clamped, effects fall back to on");
            Assert.That(Bool(d["reload_button"], true) && Bool(d["switch_button"], true) && Bool(d["reload_on_crosshair"], true)
                && Bool(d["hold_fire_scope"], true) && !GameState.FIXED_SETTINGS.ContainsKey("reload_on_crosshair")
                && !GameState.FIXED_SETTINGS.ContainsKey("hold_fire_scope"),
                "RELOAD, SWITCH, the reload ring and hold fire to scope start on, and they are settings now");
            GDict v5 = ThroughJson(Dict("settings_version", 5L, "left_fire", 1L, "reload_on_crosshair", true));
            SetDefaults(game);
            game.ApplySavedSettings(v5);
            Assert.That(Int(game.Settings["left_fire"], 1) && Bool(game.Settings["reload_button"], true) && Bool(game.Settings["switch_button"], true),
                "a version 5 file keeps WHEN AIMING and gets the new buttons on");
            game.Settings.Merge(Dict("reload_button", "no", "left_fire", 5L, "run_mode", -1L, "freelook_button", 3L), true);
            game.SanitizeSettings();
            Assert.That(Bool(game.Settings["reload_button"], true) && Int(game.Settings["left_fire"], 2) && Int(game.Settings["run_mode"], 0)
                && Bool(game.Settings["freelook_button"], false), "on/off, left fire and run mode values are checked");
            Assert.That(Int(d["run_mode"], 2) && Bool(d["freelook_button"], false) && GameState.SETTING_RANGES["run_mode"][1] == 2,
                "run mode TAP / DRAG / MIXED (MIXED as before), the free look button off (the reference's default)");
            Assert.That(Bool(d["dynamic_joystick"], true), "the joystick DYNAMIC (the default, as the reference's) or FIXED");
        }

        [Test]
        public void TestAutoGraphics_TheSettingsFile()
        {
            // run_tests.gd _test_auto_graphics: its check on the settings file. PerfGovernor's guesses and
            // measurements and the AUTO flow (start, finish and stop_auto_graphics, auto_graphics_pending) are the
            // world lane's; GameState starts the flow through StartAutoGraphicsHook.
            Runtime.Need();
            GameState game = new Autoload(settings: true).Game;
            GDict file = ThroughJson(Dict("settings_version", 5L, "graphics", 2L, "graphics_auto", true, "graphics_auto_done", true));
            SetDefaults(game);
            game.ApplySavedSettings(file);
            Assert.That(Int(game.Settings["graphics"], 2) && Bool(game.Settings["graphics_auto_done"], true), "AUTO's measured level is kept in the settings file");
        }

        [Test]
        public void TestPracticeKept()
        {
            // run_tests.gd _test_practice_kept, check for check.
            Runtime.Need();
            GameState game = new Autoload(settings: true).Game;
            game.Practice = true;
            Assert.That(Bool(game.Settings.Get("practice"), true) && game.Practice, "the DUMMY choice is a setting (kept over a restart, as the bot's level is)");
            game.Settings["practice"] = "yes";
            game.SanitizeSettings();
            Assert.That(!game.Practice && Bool(game.Settings["practice"], false), "a broken value of it is the default: a bot");
            game.Practice = false;
            Assert.That(Bool(GameState.DEFAULT_SETTINGS["practice"], false), "a new player starts against a bot");
        }

        [Test]
        public void TestSafeSaves()
        {
            // run_tests.gd _test_safe_saves, check for check, on the in-memory user folder (GameCode.write_json and
            // read_json: GameState.WriteJson and CarryOver.ReadJson). A file cut short also gets the port's
            // quarantine copy (PLAN 2.5b), checked after Godot's check. Godot's folder that does not exist is a
            // store that cannot write there.
            Runtime.NeedJson();
            var files = new MemoryFiles();
            FakeClock clock = ProfileTests.Clock();
            var log = new RecordingLog();
            const string path = "user://save_check.json";
            bool first = GameState.WriteJson(files, path, Dict("n", 1L, "name", "ROOKIE"));
            Assert.That(first && GV.Int(Read(files, clock, log, path).Get("n", 0L)) == 1 && !files.Files.ContainsKey(path + ".tmp"),
                "a save is written whole and no temporary file is left");
            GameState.WriteJson(files, path, Dict("n", 2L));
            Assert.That(GV.Int(Read(files, clock, log, path).Get("n", 0L)) == 2 && GV.Int(Read(files, clock, log, path + ".bak").Get("n", 0L)) == 1,
                "the save before stays as .bak");
            const string cutShort = "{\"n\": 3, \"name\": \"ROO";       // what a full phone left of a write
            files.WriteText(path, cutShort);
            Assert.That(GV.Int(CarryOver.ReadJson(files, clock, log, path, out bool unreadable, out string readFrom).Get("n", 0L)) == 1,
                "a save cut short reads as the one before it");
            Assert.That(unreadable && readFrom == path + ".bak" && files.Text(path) == cutShort
                && files.Text("user://save_check.json.unreadable-1780000000500") == cutShort,
                "PLAN 2.5b: the file cut short is kept as it is, with a quarantine copy, and the .bak is read");
            const string nowhere = "user://no_such_folder/x/save.json";
            files.FailWrite.Add(nowhere + ".tmp");
            Assert.That(!GameState.WriteJson(files, nowhere, Dict("n", 4L)), "a save that cannot be written says so");
            Assert.That(!files.Files.ContainsKey(nowhere) && !files.Files.ContainsKey(nowhere + ".tmp"), "and leaves nothing behind");
            foreach (string p in new[] { path, path + ".bak" })
                files.Remove(p);
            Assert.That(Read(files, clock, log, path).Count, Is.EqualTo(0), "no save reads as nothing");
        }

        static GDict Read(MemoryFiles files, FakeClock clock, ILog log, string path) =>
            CarryOver.ReadJson(files, clock, log, path, out _, out _);
    }
}
