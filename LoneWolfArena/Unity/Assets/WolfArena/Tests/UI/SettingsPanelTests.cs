using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game.World;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// STEP 2, settings_panel.gd part 1 of 3 (pin 19eeff1): the panel (its column, header, sub-tab bar, RESET and its
    /// question, the hint, the questions, the pages over it, back, closing, the save timer) and its DISPLAY and
    /// VIBRATION pages, against Goldens/UI/settings_panel.json (make_ui.gd's _settings: Godot 4.7.2 built them in an
    /// automated run, over the default settings with the fixed ones, the player "NEO WOLF 7", on a 1280 x 720 screen
    /// whose refresh rate it does not know) and the cases of run_tests.gd's _test_settings_panel these pages have
    /// (the others come with their pages; menus_unit.gd has no settings case at the pin).
    /// </summary>
    public sealed class SettingsPanelTests
    {
        static readonly Vector2 VIEW = new Vector2(1280f, 720f);
        static readonly string[] TIMED = { "SettingsPanel" };     // its SaveSoon Timer: the port counts down in Process

        UiFonts fonts;
        FakeAudio audio;
        FakeLog log;
        FakeClock clock;
        FakeFiles files;
        FakePlatform platform;
        GameState game;
        AutoGraphics auto;
        int changes;

        static Dictionary<string, object> golden;

        static Dictionary<string, object> G() => golden ??= Golden.Load("settings_panel.json");
        static Dictionary<string, object> Constants() => Golden.Obj(G()["constants"]);
        static Dictionary<string, object> Context() => Golden.Obj(G()["context"]);

        [SetUp]
        public void RegisterTheServices()
        {
            Services.Reset();
            CarryOver.ResetForTests();          // no save this run could not read (another test's lines would add a line)
            fonts = new UiFonts();
            audio = new FakeAudio();
            log = new FakeLog();
            clock = new FakeClock { Ms = 1000 };
            files = new FakeFiles();
            platform = new FakePlatform { RefreshRate = Golden.F(Context()["screen_get_refresh_rate"]) };
            game = new GameState(files, clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            game.AfterDeleteMyData();
            FreshSettings(game);
            var profile = GameState.DefaultProfile();
            profile["name"] = "NEO WOLF 7";
            profile["name_set"] = true;
            game.Profile = profile;
            // an automated run: AUTO keeps the level it has (Game.autotest "unit"); its pick is saved as the game's
            // (GameState.SaveSettings: written, applied, SettingsChanged)
            auto = new AutoGraphics(game, null, () => 1) { Autotest = "unit" };
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(audio);
            Services.Register<ILog>(log);
            Services.Register<IClock>(clock);
            Services.Register<GameState>(game);
            Services.Register<IPlatform>(platform);
            Services.Register<AutoGraphics>(auto);
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
            changes = 0;
            game.SettingsChanged += Count;
        }

        [TearDown]
        public void DropTheServices()
        {
            game.SettingsChanged -= Count;
            CarryOver.ResetForTests();
            Services.Reset();
            fonts.Dispose();
        }

        void Count() => changes++;

        /// <summary>make_ui.gd's settings: Game.DEFAULT_SETTINGS with FIXED_SETTINGS over them.</summary>
        static void FreshSettings(GameState g)
        {
            foreach (var pair in GameState.DEFAULT_SETTINGS) g.Settings[pair.Key] = pair.Value;
            foreach (var pair in GameState.FIXED_SETTINGS) g.Settings[pair.Key] = pair.Value;
        }

        /// <summary>The panel as the lobby opens it (on a root, as under the lobby's screen).</summary>
        static SettingsPanel Open(bool inMatch = false)
        {
            var root = new VisualElement { name = "Lobby" };
            var p = new SettingsPanel();
            p.Ready(VIEW, inMatch);
            root.Add(p);
            return p;
        }

        static UiButton Button(VisualElement under, string name) => (UiButton)under.Q(name);

        static UiButton Seg(VisualElement row, int i) => (UiButton)row[i];

        // ------------------------------------------------------------------ the constants

        static void AssertStrings(IReadOnlyList<string> port, object gold, string what)
        {
            var g = Golden.List(gold);
            Assert.That(port.Count, Is.EqualTo(g.Count), what + ": how many");
            for (int i = 0; i < g.Count; i++)
                Assert.That(port[i], Is.EqualTo((string)g[i]), what + " " + i);
        }

        static void AssertInts(IReadOnlyList<int> port, object gold, string what)
        {
            var g = Golden.List(gold);
            Assert.That(port.Count, Is.EqualTo(g.Count), what + ": how many");
            for (int i = 0; i < g.Count; i++)
                Assert.That(port[i], Is.EqualTo(Golden.I(g[i])), what + " " + i);
        }

        static void AssertRows(IReadOnlyList<(string title, string key, string note)> port, object gold, string what)
        {
            var g = Golden.List(gold);
            Assert.That(port.Count, Is.EqualTo(g.Count), what + ": how many");
            for (int i = 0; i < g.Count; i++)
                AssertStrings(new[] { port[i].title, port[i].key, port[i].note }, g[i], what + " " + i);
        }

        [Test]
        public void TheConstantsAreGodots()
        {
            var c = Constants();
            Assert.That(c.Keys, Is.EquivalentTo(new[]
            {
                "COLUMN_BG", "FREELOOK_NOTES", "FREELOOK_OFF_NOTE", "GRAPHICS_CHOICES", "GRAPHICS_NOTES", "INFO_PIC", "JOYSTICK_NAMES",
                "JOYSTICK_NOTES", "LEFT_FIRE_NAMES", "LEFT_FIRE_NOTES", "LEFT_FIRE_VALUES", "LIVE_HITS", "LIVE_LOOP", "LOBBY_ONLY", "MENU",
                "MENU_W", "MINIMAP_NAMES", "MINIMAP_NOTES", "NOT_SHOWN", "PIC_DIR", "PRECISION_NAMES", "PRECISION_NOTES", "PRESET_NAMES",
                "PREVIEW_TABS", "ROW_BG", "RUN_MODE_NAMES", "RUN_MODE_NOTES", "SAVE_DELAY_S", "SCENE_KEYS", "SEG_OFF", "SENS_PRESETS",
                "SENS_ROWS", "SPOTS", "SUBBAR_BG", "SUBTAB_ON", "TABS", "TAB_KEYS", "VIBRATION_ROWS",
            }), "every constant the golden has is checked here");
            Assert.That(SettingsPanel.SAVE_DELAY_S, Is.EqualTo(Golden.Num(c["SAVE_DELAY_S"])));
            AssertStrings(SettingsPanel.GRAPHICS_NOTES, c["GRAPHICS_NOTES"], "GRAPHICS_NOTES");
            AssertStrings(SettingsPanel.TABS, c["TABS"], "TABS");
            var menu = Golden.List(c["MENU"]);
            Assert.That(SettingsPanel.MENU.Count, Is.EqualTo(menu.Count), "MENU");
            for (int m = 0; m < menu.Count; m++)
            {
                var entry = Golden.List(menu[m]);
                Assert.That(SettingsPanel.MENU[m].caption, Is.EqualTo((string)entry[0]), "MENU " + m);
                AssertInts(SettingsPanel.MENU[m].pages, entry[1], "MENU " + m + " pages");
            }
            AssertStrings(SettingsPanel.LOBBY_ONLY, c["LOBBY_ONLY"], "LOBBY_ONLY");
            var tabKeys = Golden.List(c["TAB_KEYS"]);
            Assert.That(SettingsPanel.TAB_KEYS.Count, Is.EqualTo(tabKeys.Count), "TAB_KEYS");
            for (int t = 0; t < tabKeys.Count; t++)
                AssertStrings(SettingsPanel.TAB_KEYS[t], tabKeys[t], "TAB_KEYS " + t);
            AssertInts(SettingsPanel.PREVIEW_TABS, c["PREVIEW_TABS"], "PREVIEW_TABS");
            AssertStrings(SettingsPanel.SCENE_KEYS, c["SCENE_KEYS"], "SCENE_KEYS");
            AssertStrings(SettingsPanel.NOT_SHOWN, c["NOT_SHOWN"], "NOT_SHOWN");
            var info = Golden.Obj(c["INFO_PIC"]);
            Assert.That(SettingsPanel.INFO_PIC.Count, Is.EqualTo(info.Count), "INFO_PIC");
            foreach (var pair in info)
                Assert.That(SettingsPanel.INFO_PIC[pair.Key], Is.EqualTo((string)pair.Value), "INFO_PIC " + pair.Key);
            AssertStrings(SettingsPanel.GRAPHICS_CHOICES, c["GRAPHICS_CHOICES"], "GRAPHICS_CHOICES");
            AssertStrings(SettingsPanel.MINIMAP_NAMES, c["MINIMAP_NAMES"], "MINIMAP_NAMES");
            AssertStrings(SettingsPanel.MINIMAP_NOTES, c["MINIMAP_NOTES"], "MINIMAP_NOTES");
            AssertStrings(SettingsPanel.JOYSTICK_NAMES, c["JOYSTICK_NAMES"], "JOYSTICK_NAMES");
            AssertStrings(SettingsPanel.JOYSTICK_NOTES, c["JOYSTICK_NOTES"], "JOYSTICK_NOTES");
            AssertRows(SettingsPanel.VIBRATION_ROWS, c["VIBRATION_ROWS"], "VIBRATION_ROWS");
            AssertStrings(SettingsPanel.PRECISION_NAMES, c["PRECISION_NAMES"], "PRECISION_NAMES");
            AssertStrings(SettingsPanel.PRECISION_NOTES, c["PRECISION_NOTES"], "PRECISION_NOTES");
            AssertStrings(SettingsPanel.LEFT_FIRE_NAMES, c["LEFT_FIRE_NAMES"], "LEFT_FIRE_NAMES");
            AssertStrings(SettingsPanel.LEFT_FIRE_NOTES, c["LEFT_FIRE_NOTES"], "LEFT_FIRE_NOTES");
            AssertStrings(SettingsPanel.RUN_MODE_NAMES, c["RUN_MODE_NAMES"], "RUN_MODE_NAMES");
            AssertStrings(SettingsPanel.RUN_MODE_NOTES, c["RUN_MODE_NOTES"], "RUN_MODE_NOTES");
            AssertStrings(SettingsPanel.FREELOOK_NOTES, c["FREELOOK_NOTES"], "FREELOOK_NOTES");
            var lf = Golden.List(c["LEFT_FIRE_VALUES"]);
            Assert.That(SettingsPanel.LEFT_FIRE_VALUES.Count, Is.EqualTo(lf.Count), "LEFT_FIRE_VALUES");
            for (int i = 0; i < lf.Count; i++)
                Assert.That(SettingsPanel.LEFT_FIRE_VALUES[i], Is.EqualTo((long)Golden.I(lf[i])), "LEFT_FIRE_VALUES " + i);
            Assert.That(SettingsPanel.FREELOOK_OFF_NOTE, Is.EqualTo((string)c["FREELOOK_OFF_NOTE"]));
            AssertRows(SettingsPanel.SENS_ROWS, c["SENS_ROWS"], "SENS_ROWS");
            AssertStrings(SettingsPanel.PRESET_NAMES, c["PRESET_NAMES"], "PRESET_NAMES");
            var presets = Golden.Obj(c["SENS_PRESETS"]);
            Assert.That(SettingsPanel.SENS_PRESETS.Count, Is.EqualTo(presets.Count), "SENS_PRESETS");
            foreach (var pair in presets)
            {
                var values = Golden.Obj(pair.Value);
                Assert.That(SettingsPanel.SENS_PRESETS[pair.Key].Count, Is.EqualTo(values.Count), "SENS_PRESETS " + pair.Key);
                foreach (var v in values)
                    Assert.That(SettingsPanel.SENS_PRESETS[pair.Key][v.Key], Is.EqualTo((long)Golden.I(v.Value)), "SENS_PRESETS " + pair.Key + " " + v.Key);
            }
            Assert.That(SettingsPanel.MENU_W, Is.EqualTo(Golden.F(c["MENU_W"])));
            Assert.That(SettingsPanel.PIC_DIR, Is.EqualTo((string)c["PIC_DIR"]));
            var spots = Golden.Obj(c["SPOTS"]);
            Assert.That(SettingsPanel.SPOTS.Count, Is.EqualTo(spots.Count), "SPOTS");
            foreach (var pair in spots)
            {
                var s = Golden.Obj(pair.Value);
                var port = SettingsPanel.SPOTS[pair.Key];
                Assert.That(port.x, Is.EqualTo(Golden.Num(s["x"])).Within(1e-9), "SPOTS " + pair.Key + " x");
                Assert.That(port.y, Is.EqualTo(Golden.Num(s["y"])).Within(1e-9), "SPOTS " + pair.Key + " y");
                Assert.That(port.r, Is.EqualTo(Golden.Num(s["r"])).Within(1e-9), "SPOTS " + pair.Key + " r");
            }
            UiKitTests.AssertColor(SettingsPanel.COLUMN_BG, c["COLUMN_BG"], "COLUMN_BG");
            UiKitTests.AssertColor(SettingsPanel.ROW_BG, c["ROW_BG"], "ROW_BG");
            UiKitTests.AssertColor(SettingsPanel.SEG_OFF, c["SEG_OFF"], "SEG_OFF");
            UiKitTests.AssertColor(SettingsPanel.SUBBAR_BG, c["SUBBAR_BG"], "SUBBAR_BG");
            UiKitTests.AssertColor(SettingsPanel.SUBTAB_ON, c["SUBTAB_ON"], "SUBTAB_ON");
            Assert.That(SettingsPanel.LIVE_LOOP, Is.EqualTo(Golden.Num(c["LIVE_LOOP"])));
            var hits = Golden.List(c["LIVE_HITS"]);
            Assert.That(SettingsPanel.LIVE_HITS.Count, Is.EqualTo(hits.Count), "LIVE_HITS");
            for (int i = 0; i < hits.Count; i++)
            {
                var h = Golden.List(hits[i]);
                Assert.That(SettingsPanel.LIVE_HITS[i].at, Is.EqualTo(Golden.Num(h[0])), "LIVE_HITS " + i + " at");
                Assert.That(SettingsPanel.LIVE_HITS[i].amount, Is.EqualTo(Golden.Num(h[1])), "LIVE_HITS " + i + " amount");
                Assert.That(SettingsPanel.LIVE_HITS[i].head, Is.EqualTo((bool)h[2]), "LIVE_HITS " + i + " head");
            }
        }

        /// <summary>The game's settings the panel is built over are the ones make_ui.gd read from Godot.</summary>
        [Test]
        public void TheSettingsItIsBuiltOverAreGodots()
        {
            var ctx = Context();
            var defaults = Golden.Obj(ctx["DEFAULT_SETTINGS"]);
            Assert.That(GameState.DEFAULT_SETTINGS.Keys, Is.EquivalentTo(defaults.Keys), "DEFAULT_SETTINGS' keys");
            AssertStrings(GameState.GRAPHICS_NAMES, ctx["GRAPHICS_NAMES"], "GRAPHICS_NAMES");
            var fps = Golden.List(ctx["FPS_OPTIONS"]);
            Assert.That(GameState.FPS_OPTIONS.Count, Is.EqualTo(fps.Count), "FPS_OPTIONS");
            for (int i = 0; i < fps.Count; i++) Assert.That(GameState.FPS_OPTIONS[i], Is.EqualTo((long)Golden.I(fps[i])), "FPS_OPTIONS " + i);
            var vib = Golden.Obj(ctx["VIBRATE_KEYS"]);
            Assert.That(GameState.VIBRATE_KEYS.Count, Is.EqualTo(vib.Count), "VIBRATE_KEYS");
            foreach (var pair in vib) Assert.That(GameState.VIBRATE_KEYS[pair.Key], Is.EqualTo((string)pair.Value), "VIBRATE_KEYS " + pair.Key);
            // Game.fps_choices() on a screen whose refresh rate is not known: 30 and 60
            var choices = Golden.List(ctx["fps_choices"]);
            var port = SettingsPanel.FpsChoices();
            Assert.That(port.Count, Is.EqualTo(choices.Count), "fps_choices");
            for (int i = 0; i < choices.Count; i++) Assert.That(port[i], Is.EqualTo((long)Golden.I(choices[i])), "fps_choices " + i);
        }

        /// <summary>run_tests.gd _test_settings_panel: the tabs, their settings and the rows' names.</summary>
        [Test]
        public void EverySettingIsOnOneTabOrDeliberatelyNotShown()
        {
            var shown = new HashSet<string>(StringComparer.Ordinal);
            var twice = new List<string>();
            foreach (var keys in SettingsPanel.TAB_KEYS)
                foreach (var k in keys)
                    if (!shown.Add(k)) twice.Add(k);
            var missing = new List<string>();
            foreach (var k in GameState.DEFAULT_SETTINGS.Keys)
                if (!shown.Contains(k) && !SettingsPanel.NOT_SHOWN.Contains(k)) missing.Add(k);
            Assert.That(missing, Is.Empty, "every setting is in one tab or deliberately not shown");
            Assert.That(twice, Is.Empty, "no setting is in two tabs");
            foreach (var k in shown) Assert.That(GameState.DEFAULT_SETTINGS.ContainsKey(k), Is.True, "the tabs name real settings: " + k);
            foreach (var k in SettingsPanel.NOT_SHOWN)
                Assert.That(GameState.DEFAULT_SETTINGS.ContainsKey(k) && !shown.Contains(k), Is.True, "the not-shown list names real settings: " + k);
            Assert.That(SettingsPanel.TABS, Is.EqualTo(new[] { "DISPLAY", "SENSITIVITY", "CONTROLS", "SOUND", "ONLINE", "ACCOUNT", "HUD", "VIBRATION", "INFORMATION", "HIT FEEDBACK" }));
            var captions = new List<string>();
            var pages = new List<int>();
            foreach (var m in SettingsPanel.MENU)
            {
                captions.Add(m.caption);
                pages.AddRange(m.pages);
            }
            Assert.That(captions, Is.EqualTo(new[] { "IN-MATCH", "DISPLAY", "SOUND", "ONLINE", "ACCOUNT" }));
            Assert.That(SettingsPanel.MENU[0].pages, Is.EqualTo(new[] { 6, 2, 8, 9, 1, 7 }), "IN-MATCH: HUD, CONTROLS, INFORMATION, HIT FEEDBACK, SENSITIVITY, VIBRATION");
            Assert.That(SettingsPanel.LOBBY_ONLY, Is.EqualTo(new[] { "ONLINE", "ACCOUNT" }), "in a match the column leaves out ONLINE and ACCOUNT");
            pages.Sort();
            Assert.That(pages, Is.EqualTo(new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9 }), "every page is in the tab column once");
            Assert.That(SettingsPanel.TAB_KEYS[0], Is.EqualTo(new[] { "graphics_auto", "graphics", "fps", "visual_effects", "minimap_turns" }),
                "DISPLAY: graphics (AUTO), frame rate, visual effects, the minimap's turning");
            foreach (var k in new[] { "dynamic_joystick", "aim_precision", "left_fire", "freelook_button" })
                Assert.That(SettingsPanel.TAB_KEYS[2], Does.Contain(k), "CONTROLS: " + k);
            Assert.That(SettingsPanel.TAB_KEYS[3], Is.EqualTo(new[] { "vol_sfx", "vol_music", "vol_voice", "push_to_talk" }), "SOUND");
            Assert.That(SettingsPanel.TAB_KEYS[4], Does.Contain("vibration"), "ONLINE: the lobby's vibration");
            Assert.That(SettingsPanel.TAB_KEYS[5], Is.Empty, "ACCOUNT: no setting");
            Assert.That(SettingsPanel.TAB_KEYS[6], Is.Empty, "HUD: no setting");
            var vibKeys = new List<string>();
            foreach (var r in SettingsPanel.VIBRATION_ROWS) vibKeys.Add(r.key);
            Assert.That(vibKeys, Is.EqualTo(new[] { "vibrate_footsteps", "vibrate_damage", "vibrate_shooting" }), "VIBRATION: enemy footsteps, taking damage, shooting");
            Assert.That(SettingsPanel.TAB_KEYS[7], Is.EqualTo(vibKeys), "VIBRATION's RESET puts back its rows");
            var sens = SettingsPanel.TAB_KEYS[1];
            var sensKeys = new List<string>();
            foreach (var r in SettingsPanel.SENS_ROWS) sensKeys.Add(r.key);
            Assert.That(sens, Is.EqualTo(sensKeys), "SENSITIVITY shows its five rows in order");
            Assert.That(sens.Count == 5 && !sens.Contains("sens_fire"), Is.True, "no fire-button drag");
            Assert.That(SettingsPanel.PRESET_NAMES, Is.EqualTo(new[] { "DEFAULT", "HIGH" }));
            Assert.That(SettingsPanel.SENS_PRESETS.Count, Is.EqualTo(2), "two presets: DEFAULT and HIGH");
            var dp = SettingsPanel.SENS_PRESETS["DEFAULT"];
            var hp = SettingsPanel.SENS_PRESETS["HIGH"];
            Assert.That(dp.Count, Is.EqualTo(5));
            Assert.That(hp.Count, Is.EqualTo(5));
            foreach (var k in sens)
            {
                Assert.That(dp[k], Is.EqualTo(GV.Int(GameState.DEFAULT_SETTINGS[k])), "the DEFAULT preset is the defaults: " + k);
                var lim = GameState.SETTING_RANGES[k];
                Assert.That(lim[0] == 0 && lim[1] == 200, Is.True, k + " is 0-200");
                Assert.That(hp[k], Is.InRange(lim[0], lim[1]), "the HIGH preset is within range: " + k);
            }
            var defaultsOrder = new List<long>();
            foreach (var k in sens) defaultsOrder.Add(GV.Int(GameState.DEFAULT_SETTINGS[k]));
            Assert.That(defaultsOrder, Is.EqualTo(new long[] { 65, 85, 65, 75, 65 }), "the defaults at 65 / 85 / 65 / 75 / 65");
            Assert.That(hp["sens_general"], Is.GreaterThan(dp["sens_general"]), "HIGH is faster");
            Assert.That(SettingsPanel.PRECISION_NAMES.Count, Is.EqualTo((int)GameState.SETTING_RANGES["aim_precision"][1] + 1), "every aim precision has a choice");
            Assert.That(SettingsPanel.PRECISION_NOTES.Count, Is.EqualTo(SettingsPanel.PRECISION_NAMES.Count), "and a note");
            Assert.That(SettingsPanel.LEFT_FIRE_NAMES.Count, Is.EqualTo((int)GameState.SETTING_RANGES["left_fire"][1] + 1), "every left fire value has a choice");
            Assert.That(SettingsPanel.GRAPHICS_NOTES.Count, Is.EqualTo(GameState.GRAPHICS_NAMES.Count), "each graphics level has its own note");
            Assert.That(SettingsPanel.GRAPHICS_NOTES[1], Does.StartWith("Medium: shadows"), "shadows and glow from MEDIUM");
        }

        // ------------------------------------------------------------------ the trees

        [Test]
        public void TheDisplayPageIsGodots()
        {
            var p = Open();
            p.ShowTab(0);
            ScreenTree.AssertNode(p, Golden.Obj(Golden.Obj(G()["trees"])["display 1280x720"]), "settings DISPLAY", TIMED);
        }

        [Test]
        public void TheVibrationPageIsGodots()
        {
            var p = Open();
            p.ShowTab(7);
            ScreenTree.AssertNode(p, Golden.Obj(Golden.Obj(G()["trees"])["vibration 1280x720"]), "settings VIBRATION", TIMED);
        }

        [Test]
        public void TheQuestionsAndTheDocumentAreGodots()
        {
            var p = Open();
            p.ShowTab(0);
            var confirm = Golden.Obj(G()["confirm"]);
            p.AskReset();
            ScreenTree.AssertNode(p.Question, Golden.Obj(confirm["reset DISPLAY"]), "RESET's question");
            p.CloseAsk();
            p.OnGraphics(4);
            ScreenTree.AssertNode(p.Question, Golden.Obj(confirm["EXTREME"]), "EXTREME's question");
            p.CloseAsk();
            p.OpenDoc("PRIVACY NOTICE", Login.PrivacySections());
            ScreenTree.AssertNode(p.Sheet, Golden.Obj(G()["sheet"]), "the Privacy Notice over the panel");
        }

        // ------------------------------------------------------------------ the drawing

        static List<Vector2> Points(object o)
        {
            var list = new List<Vector2>();
            foreach (var p in Golden.List(o))
            {
                var xy = Golden.List(p);
                list.Add(new Vector2(Golden.F(xy[0]), Golden.F(xy[1])));
            }
            return list;
        }

        static Color ColorOf(object o)
        {
            var c = Golden.List(o);
            return new Color(Golden.F(c[0]), Golden.F(c[1]), Golden.F(c[2]), Golden.F(c[3]));
        }

        static void AssertOps(PolyCanvas ci, List<object> ops, string what)
        {
            Assert.That(ci.Ops.Count, Is.EqualTo(ops.Count), what + ": draw calls");
            for (int i = 0; i < ops.Count; i++)
            {
                var g = Golden.List(ops[i]);
                var op = ci.Ops[i];
                string at = what + " call " + i + " (" + (string)g[0] + ")";
                switch ((string)g[0])
                {
                    case "polygon":
                    case "colored_polygon":
                    case "line":
                        Assert.That(op.Kind, Is.EqualTo((string)g[0] == "polygon" ? PolyCanvas.OpKind.Polygon
                            : (string)g[0] == "line" ? PolyCanvas.OpKind.Line : PolyCanvas.OpKind.ColoredPolygon), at);
                        var pts = (string)g[0] == "line" ? Points(new List<object> { g[1], g[2] }) : Points(g[1]);
                        var got = new List<Vector2>();
                        for (int k = 0; k < op.Count; k++) got.Add(ci.Points[op.Start + k]);
                        if ((string)g[0] == "colored_polygon")
                        {
                            // a hazard stripe comes out of Godot's polygon clipping, which may start it at another corner
                            UiKitDrawTests.AssertSamePolygon(got, pts, at);
                        }
                        else
                        {
                            Assert.That(got.Count, Is.EqualTo(pts.Count), at + ": points");
                            for (int k = 0; k < pts.Count; k++)
                            {
                                Assert.That(got[k].x, Is.EqualTo(pts[k].x).Within(1e-4f), at + " point " + k + " x");
                                Assert.That(got[k].y, Is.EqualTo(pts[k].y).Within(1e-4f), at + " point " + k + " y");
                            }
                        }
                        if ((string)g[0] == "polygon")
                        {
                            var cols = Golden.List(g[2]);
                            for (int k = 0; k < cols.Count; k++) UiKitTests.AssertColor(ci.PointColors[op.Start + k], cols[k], at + " colour " + k);
                        }
                        else if ((string)g[0] == "line")
                        {
                            UiKitTests.AssertColor(op.Color, g[3], at);
                            Assert.That(op.Width, Is.EqualTo(Golden.F(g[4])), at + " width");
                            Assert.That(op.Antialiased, Is.EqualTo((bool)g[5]), at + " antialiased");
                        }
                        else UiKitTests.AssertColor(op.Color, g[2], at);
                        break;
                    case "texture_rect":
                        // draw_texture_rect(texture, rect, tile false, modulate, transpose false): all of it over rect
                        Assert.That(op.Kind, Is.EqualTo(PolyCanvas.OpKind.Texture), at);
                        var r = Golden.List(g[2]);
                        Assert.That(op.Rect, Is.EqualTo(new Rect(Golden.F(r[0]), Golden.F(r[1]), Golden.F(r[2]), Golden.F(r[3]))), at + " rect");
                        Assert.That((bool)g[3], Is.False, at + ": not tiled");
                        Assert.That(op.Part, Is.EqualTo(new Rect(0f, 0f, 1f, 1f)), at + ": the whole texture");
                        UiKitTests.AssertColor(op.Color, g[4], at + " modulate");
                        Assert.That((bool)g[5], Is.False, at + ": not transposed");
                        break;
                    default:
                        Assert.Fail(at + ": a draw call the port does not make");
                        break;
                }
            }
        }

        [Test]
        public void ThePageBackdropAndTheOpenTabAreDrawnAsGodotDrawsThem()
        {
            var draws = Golden.Obj(G()["draw"]);
            Assert.That(draws.Count, Is.EqualTo(2), "every drawing the golden has is a test case");
            var ci = new PolyCanvas();
            UiKit.DrawPageBg(ci, VIEW);
            var ops = Golden.List(draws["draw_page_bg 1280x720"]);
            AssertOps(ci, ops, "draw_page_bg");
            // the glow: ui.gd radial_glow(PAGE_GLOW), as Godot made it
            var glow = UiKit.RadialGlow(UiKit.PAGE_GLOW);
            Assert.That(ci.Ops[1].Texture, Is.SameAs(glow.Texture), "the page's glow");
            var tex = Golden.Obj(Golden.List(ops[1])[1]);
            Assert.That((string)tex["fill"], Is.EqualTo("Radial"));
            Assert.That(glow.Radial, Is.True, "FILL_RADIAL");
            var from = Golden.List(tex["fill_from"]);
            var to = Golden.List(tex["fill_to"]);
            Assert.That(glow.FillFrom, Is.EqualTo(new Vector2(Golden.F(from[0]), Golden.F(from[1]))), "fill_from");
            Assert.That(glow.FillTo, Is.EqualTo(new Vector2(Golden.F(to[0]), Golden.F(to[1]))), "fill_to");
            Assert.That(glow.Width, Is.EqualTo(Golden.I(tex["width"])), "width");
            Assert.That(glow.Height, Is.EqualTo(Golden.I(tex["height"])), "height");
            var gradient = Golden.Obj(tex["gradient"]);
            var offsets = Golden.List(gradient["offsets"]);
            var colors = Golden.List(gradient["colors"]);
            Assert.That(glow.Offsets.Length, Is.EqualTo(offsets.Count), "offsets");
            for (int i = 0; i < offsets.Count; i++)
            {
                Assert.That(glow.Offsets[i], Is.EqualTo(Golden.F(offsets[i])).Within(1e-6f), "offset " + i);
                UiKitTests.AssertColor(glow.Colors[i], colors[i], "colour " + i);
            }
            ci = new PolyCanvas();
            UiKit.DrawTabSelected(ci, new Vector2(194f, 58f));
            AssertOps(ci, Golden.List(draws["draw_tab_selected 194x58"]), "draw_tab_selected");
        }

        /// <summary>The glow's pixels are the bytes Godot 4.7.2's GradientTexture2D made (FILL_RADIAL).</summary>
        [Test]
        public void TheGlowIsGodotsImage()
        {
            var g = Golden.Obj(G()["radial_glow"]);
            var glow = UiKit.RadialGlow(UiKit.PAGE_GLOW);
            var size = Golden.List(g["size"]);
            Assert.That(glow.Width, Is.EqualTo(Golden.I(size[0])));
            Assert.That(glow.Height, Is.EqualTo(Golden.I(size[1])));
            Assert.That(Golden.I(g["format"]), Is.EqualTo(5), "Image.FORMAT_RGBA8");
            var px = glow.Pixels();
            var bytes = new byte[px.Length * 4];
            for (int i = 0; i < px.Length; i++)
            {
                bytes[i * 4] = px[i].r;
                bytes[i * 4 + 1] = px[i].g;
                bytes[i * 4 + 2] = px[i].b;
                bytes[i * 4 + 3] = px[i].a;
            }
            foreach (var s in Golden.List(g["pixels"]))
            {
                var xy = Golden.List(s);
                var c = px[Golden.I(xy[1]) * glow.Width + Golden.I(xy[0])];
                string html = c.r.ToString("x2", CultureInfo.InvariantCulture) + c.g.ToString("x2", CultureInfo.InvariantCulture)
                    + c.b.ToString("x2", CultureInfo.InvariantCulture) + c.a.ToString("x2", CultureInfo.InvariantCulture);
                Assert.That(html, Is.EqualTo((string)xy[2]), "pixel " + Golden.I(xy[0]) + ", " + Golden.I(xy[1]));
            }
            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(bytes);
                var b = new StringBuilder(64);
                foreach (var x in hash) b.Append(x.ToString("x2", CultureInfo.InvariantCulture));
                Assert.That(b.ToString(), Is.EqualTo((string)g["sha256"]), "every byte of the image");
            }
        }

        // ------------------------------------------------------------------ DISPLAY

        [Test]
        public void TheFrameRateNoteNamesWhatTheScreenCannotShow()
        {
            var notes = Golden.Obj(G()["fps_note"]);
            Assert.That(notes.Count, Is.EqualTo(3));
            foreach (var pair in notes)
            {
                var rates = new List<long>();
                foreach (var part in pair.Key.Trim('[', ']').Split(','))
                    rates.Add(long.Parse(part, CultureInfo.InvariantCulture));
                Assert.That(SettingsPanel.FpsNote(rates), Is.EqualTo((string)pair.Value), pair.Key);
            }
        }

        [Test]
        public void TheGraphicsRowShowsTheSettings()
        {
            var rows = Golden.Obj(G()["graphics_row"]);
            Assert.That(rows.Count, Is.EqualTo(6), "AUTO measuring, AUTO done, each level");
            var p = Open();
            p.ShowTab(0);
            foreach (var pair in rows)
            {
                var g = Golden.Obj(pair.Value);
                game.Settings["graphics_auto"] = (bool)g["graphics_auto"];
                game.Settings["graphics"] = (long)Golden.I(g["graphics"]);
                auto.AutoGraphicsPending = (bool)g["auto_graphics_pending"];
                game.EmitSettingsChanged();      // the panel follows Game.settings_changed
                Assert.That(p.GraphicsNote.text, Is.EqualTo((string)g["note"]), pair.Key + " note");
                var pressed = Golden.List(g["pressed"]);
                var cols = Golden.List(g["font_color"]);
                for (int i = 0; i < pressed.Count; i++)
                {
                    Assert.That(Seg(p.GraphicsChoice, i).ButtonPressed, Is.EqualTo((bool)pressed[i]), pair.Key + " segment " + i);
                    UiKitTests.AssertColor(Seg(p.GraphicsChoice, i).GetThemeColor("font_color"), cols[i], pair.Key + " segment " + i + " font_color");
                    UiKitTests.AssertColor(Seg(p.GraphicsChoice, i).GetThemeColor("font_hover_color"), cols[i], pair.Key + " segment " + i + " font_hover_color");
                }
                var tiles = Golden.List(g["tiles_pressed"]);
                for (int i = 0; i < tiles.Count; i++)
                    Assert.That(Seg(p.GraphicsTiles, i).ButtonPressed, Is.EqualTo((bool)tiles[i]), pair.Key + " tile " + i);
            }
        }

        /// <summary>run_tests.gd: DISPLAY's rows, picking a level, EXTREME's question, AUTO, the tiles.</summary>
        [Test]
        public void GraphicsArePickedAsGodotPicksThem()
        {
            var p = Open();
            p.ShowTab(0);
            var gseg = p.GraphicsChoice;
            var gtiles = p.GraphicsTiles;
            Assert.That(gseg.childCount, Is.EqualTo(5), "graphics: AUTO and the four levels");
            Assert.That(gtiles.childCount, Is.EqualTo(4), "a picture tile for each level");
            Assert.That(UiLayout.IsVisible(p.SubTabs), Is.False, "DISPLAY has no sub-tabs");
            Assert.That(p.Q("Toggle_show_fps"), Is.Null, "no FPS counter row");
            Assert.That(p.Q("Toggle_vibration"), Is.Null, "no vibration row");
            Assert.That(p.Q("ClearCache"), Is.Null, "no cache row");
            for (int i = 0; i < GameState.GRAPHICS_NAMES.Count; i++)
                Assert.That(UiKit.Texture(SettingsPanel.PIC_DIR + "gfx_" + i + ".png"), Is.Not.Null, "the picture of " + GameState.GRAPHICS_NAMES[i]);
            foreach (var pic in new[] { "map_turn.png", "map_north.png" })
                Assert.That(UiKit.Texture(SettingsPanel.PIC_DIR + pic), Is.Not.Null, "the settings picture " + pic);
            p.OnGraphics(3);
            Assert.That(GV.Int(game.Settings["graphics"]), Is.EqualTo(2));
            Assert.That(GV.Truthy(game.Settings["graphics_auto"]), Is.False, "picking HIGH turns AUTO off");
            Assert.That(p.GraphicsNote.text, Does.StartWith("High:"), "the note tells what HIGH does");
            Assert.That(changes, Is.EqualTo(1), "the arena / lobby re-apply graphics at once");
            p.OnGraphics(4);
            Assert.That(p.Question, Is.Not.Null, "EXTREME asks first (it can heat the phone)");
            Assert.That(GV.Int(game.Settings["graphics"]), Is.EqualTo(2), "nothing changes yet");
            Assert.That(Seg(gseg, 3).ButtonPressed && !Seg(gseg, 4).ButtonPressed, Is.True, "the row keeps HIGH meanwhile");
            Button(p.Question, "ConfirmOk").EmitPressed();
            Assert.That(p.Question, Is.Null);
            Assert.That(GV.Int(game.Settings["graphics"]), Is.EqualTo(3), "confirmed: EXTREME");
            Assert.That(Seg(gseg, 4).ButtonPressed && Seg(gtiles, 3).ButtonPressed, Is.True, "its segment and its picture framed");
            p.OnGraphics(4);
            Assert.That(p.Question, Is.Null, "EXTREME picked by hand already: no question");
            p.OnGraphics(0);
            Assert.That(GV.Truthy(game.Settings["graphics_auto"]), Is.True);
            Assert.That(p.GraphicsNote.text, Is.EqualTo("AUTO picked EXTREME for this phone"), "AUTO names the level it picked");
            Seg(gtiles, 1).EmitPressed();
            Assert.That(GV.Int(game.Settings["graphics"]), Is.EqualTo(1), "a picture tile picks its level (MEDIUM)");
            Assert.That(GV.Truthy(game.Settings["graphics_auto"]), Is.False, "AUTO off");
            Assert.That(Seg(gseg, 2).ButtonPressed, Is.True);
            Assert.That(audio.Played, Does.Contain(("ui_select", -6.0)), "a tile's tap");
            Assert.That(p.SaveLeft, Is.EqualTo(SettingsPanel.SAVE_DELAY_S), "saved a moment later");
        }

        [Test]
        public void TheFrameRateRowOffersThisScreensRates()
        {
            var p = Open();
            p.ShowTab(0);
            var fseg = p.Q("FpsChoice");
            Assert.That(fseg.childCount, Is.EqualTo(SettingsPanel.FpsChoices().Count), "the frame-rate row offers this screen's rates");
            platform.RefreshRate = 120f;
            game.Settings["fps"] = 120L;
            p.ShowTab(0);
            fseg = p.Q("FpsChoice");
            Assert.That(fseg.childCount, Is.EqualTo(4), "a 120 Hz screen: 30, 60, 90 and 120");
            Assert.That(Seg(fseg, 3).ButtonPressed, Is.True, "120 FPS picked");
            Seg(fseg, 3).EmitPressed();
            Assert.That(changes, Is.EqualTo(0), "the same rate again: nothing to do");
            game.Settings["graphics_auto"] = false;
            Seg(fseg, 0).EmitPressed();
            Assert.That(GV.Int(game.Settings["fps"]), Is.EqualTo(30));
            Assert.That(changes, Is.EqualTo(0), "AUTO off: the scene reads the rate live");
            game.Settings["graphics_auto"] = true;
            game.Settings["graphics_auto_done"] = true;
            Seg(fseg, 1).EmitPressed();
            Assert.That(GV.Int(game.Settings["fps"]), Is.EqualTo(60));
            Assert.That(GV.Truthy(game.Settings["graphics_auto_done"]), Is.False, "AUTO picks again for the new frame rate");
            Assert.That(changes, Is.EqualTo(1));
            // a saved rate this screen cannot show: the fastest it can
            platform.RefreshRate = 60f;
            game.Settings["fps"] = 120L;
            p.ShowTab(0);
            fseg = p.Q("FpsChoice");
            Assert.That(fseg.childCount, Is.EqualTo(2));
            Assert.That(Seg(fseg, 1).ButtonPressed, Is.True, "60 FPS shown picked");
        }

        [Test]
        public void TheMinimapTilesPickTheMinimap()
        {
            var p = Open();
            p.ShowTab(0);
            var mm = p.Q("Toggle_minimap_turns");
            Assert.That(Seg(mm, 0).ButtonPressed, Is.True, "TURNS WITH VIEW by default");
            Seg(mm, 1).EmitPressed();
            Assert.That(GV.Truthy(game.Settings["minimap_turns"]), Is.False, "NORTH UP");
            Assert.That(p.MinimapNote.text, Is.EqualTo(SettingsPanel.MINIMAP_NOTES[1]));
            Assert.That(changes, Is.EqualTo(0), "the HUD's minimap reads it live");
        }

        /// <summary>The tile's caption shrinks (not below 11) until it fits the tile.</summary>
        [Test]
        public void ATilesCaptionShrinksToFit()
        {
            Assert.That(SettingsPanel.TileCaptionSize("LOW", 144f), Is.EqualTo(16));
            int fs = SettingsPanel.TileCaptionSize("TURNS WITH VIEW", 40f);
            Assert.That(fs, Is.EqualTo(11), "no smaller than 11");
            int fit = SettingsPanel.TileCaptionSize("TURNS WITH VIEW", UiKit.StringWidth("semi", "TURNS WITH VIEW", 14));
            Assert.That(fit, Is.EqualTo(14), "the largest size that fits");
        }

        // ------------------------------------------------------------------ changes, RESET, VIBRATION

        [Test]
        public void ChangesApplyAtOnceAndAreSavedAMomentLater()
        {
            var p = Open();
            p.ShowTab(0);
            int applied = 0;
            game.ApplySettingsHook = () => applied++;
            p.Apply("visual_effects", false);
            Assert.That(GV.Truthy(game.Settings["visual_effects"]), Is.False);
            Assert.That(applied, Is.EqualTo(1), "applied at once");
            Assert.That(changes, Is.EqualTo(1), "visual effects apply at once (the arena re-applies its effects)");
            p.Apply("vibrate_shooting", true);
            Assert.That(changes, Is.EqualTo(1), "a setting the game reads live does not re-apply the scene");
            Assert.That(game.VibrationOn("shooting"), Is.True);
            Assert.That(platform.Buzzes, Is.Empty, "no buzz off a phone");
            platform.Mobile = true;
            p.Apply("vibrate_shooting", false);
            Assert.That(platform.Buzzes, Is.Empty, "turned off: no buzz");
            p.Apply("vibrate_shooting", true);
            Assert.That(platform.Buzzes, Is.EqualTo(new[] { SettingsPanel.BUZZ_MS }), "turned on, on a phone: one short buzz");
            // the save: SAVE_DELAY_S after the last change, as Godot's one-shot Timer (fires once its time left is below 0)
            files.Files.Remove(GameState.SETTINGS_PATH);
            Assert.That(p.SaveLeft, Is.EqualTo(SettingsPanel.SAVE_DELAY_S));
            p.Process(0.3);
            p.Apply("visual_effects", true);       // the timer starts again
            p.Process(0.3);
            p.Process(0.2);
            Assert.That(files.Exists(GameState.SETTINGS_PATH), Is.False, "not yet: exactly 0.5 s");
            p.Process(0.01);
            Assert.That(files.Exists(GameState.SETTINGS_PATH), Is.True, "written");
            Assert.That(p.SaveLeft, Is.LessThan(0.0), "once");
            files.Files.Remove(GameState.SETTINGS_PATH);
            p.Process(1.0);
            Assert.That(files.Exists(GameState.SETTINGS_PATH), Is.False, "one write for one change");
            p.AppPaused();
            Assert.That(files.Exists(GameState.SETTINGS_PATH), Is.True, "the app went to the background: written");
        }

        [Test]
        public void ResetAsksFirstThenPutsTheTabBack()
        {
            var p = Open();
            p.ShowTab(7);
            Assert.That(UiLayout.IsVisible(p.SubTabs) && !UiLayout.IsVisible(p.Pane), Is.True, "VIBRATION: under the IN-MATCH sub-tabs, no picture");
            foreach (var r in SettingsPanel.VIBRATION_ROWS)
                Assert.That(p.Q("Toggle_" + r.key), Is.Not.Null, "VIBRATION's row " + r.title);
            Assert.That(p.Hint.text, Is.EqualTo(SettingsPanel.VIBRATION_HINT));
            foreach (var r in SettingsPanel.VIBRATION_ROWS) game.Settings[r.key] = true;
            p.AskReset();
            Assert.That(p.Question, Is.Not.Null, "RESET asks first");
            Assert.That(GV.Truthy(game.Settings["vibrate_damage"]), Is.True, "and changes nothing yet");
            Button(p.Question, "ConfirmCancel").EmitPressed();
            Assert.That(p.Question, Is.Null);
            Assert.That(GV.Truthy(game.Settings["vibrate_damage"]), Is.True, "CANCEL keeps the settings");
            p.AskReset();
            Button(p.Question, "ConfirmOk").EmitPressed();
            Assert.That(p.Question, Is.Null);
            foreach (var r in SettingsPanel.VIBRATION_ROWS)
                Assert.That(game.Settings[r.key], Is.EqualTo(GameState.DEFAULT_SETTINGS[r.key]), "RESET on VIBRATION: " + r.key);
            Assert.That(GV.Truthy(game.Settings["vibrate_damage"]), Is.False);
            Assert.That(changes, Is.EqualTo(0), "VIBRATION's rows are read live");
            p.ShowTab(0);
            game.Settings["fps"] = 30L;
            game.Settings["graphics_auto"] = false;
            game.Settings["graphics"] = 3L;
            game.Settings["visual_effects"] = false;
            p.AskReset();
            Button(p.Question, "ConfirmOk").EmitPressed();
            Assert.That(GV.Int(game.Settings["fps"]), Is.EqualTo(60), "RESET on DISPLAY: 60 FPS");
            Assert.That(GV.Truthy(game.Settings["graphics_auto"]), Is.True, "AUTO graphics");
            Assert.That(GV.Truthy(game.Settings["visual_effects"]), Is.True, "effects on");
            Assert.That(changes, Is.EqualTo(1), "the scene re-applies graphics and effects");
            Assert.That(GV.Int(game.Settings["graphics"]), Is.EqualTo(1), "the default level: an automated run's AUTO keeps it");
            Assert.That(p.GraphicsNote.text, Is.EqualTo("AUTO picked MEDIUM for this phone"), "the page shows it again");
            p.ShowTab(6);
            Assert.That(UiLayout.IsVisible(p.ResetButton), Is.False, "HUD: no RESET");
        }

        // ------------------------------------------------------------------ the column, the sub-tabs, back, closing

        [Test]
        public void TheTabsOpenTheirPages()
        {
            var p = Open();
            Assert.That(p.Current, Is.EqualTo(6), "it opens on HUD (IN-MATCH)");
            Assert.That(p.MenuButtons.Count, Is.EqualTo(5));
            Assert.That(UiLayout.GetMeta(p.MenuButtons[0], "on"), Is.EqualTo(true), "IN-MATCH open");
            Button(p, "Menu_DISPLAY").EmitPressed();
            Assert.That(p.Current, Is.EqualTo(0));
            Assert.That(UiLayout.GetMeta(p.MenuButtons[1], "on"), Is.EqualTo(true), "DISPLAY open");
            Assert.That(UiLayout.GetMeta(p.MenuButtons[0], "on"), Is.EqualTo(false), "IN-MATCH closed");
            Assert.That(UiLayout.IsVisible(p.SubTabs), Is.False);
            Button(p, "Menu_IN-MATCH").EmitPressed();
            Assert.That(p.Current, Is.EqualTo(6), "IN-MATCH opens its first sub-tab");
            Assert.That(p.SubTabs.childCount, Is.EqualTo(6), "HUD, CONTROLS, INFORMATION, HIT FEEDBACK, SENSITIVITY, VIBRATION");
            Button(p.SubTabs, "Sub_VIBRATION").EmitPressed();
            Assert.That(p.Current, Is.EqualTo(7));
            Assert.That(Button(p.SubTabs, "Sub_VIBRATION").ButtonPressed, Is.True, "the sub-tab open");
            Assert.That(Button(p.SubTabs, "Sub_HUD").ButtonPressed, Is.False);
            Button(p, "Menu_IN-MATCH").EmitPressed();
            Assert.That(p.Current, Is.EqualTo(7), "IN-MATCH again keeps its open sub-tab");
            Assert.That(audio.Played, Does.Contain(("ui_select", -6.0)));
            var help = Button(p, "HowToPlay");
            help.EmitPressed();
            Assert.That(p.Sheet, Is.Not.Null, "HOW TO PLAY opens as a page over the settings");
            Assert.That(((Label)p.Sheet.Q("Title")).text, Is.EqualTo("HOW TO PLAY"));
        }

        /// <summary>PLAN 2.5b, the port's own (Godot starts fresh over a save it cannot read; the port keeps it
        /// read-only): while a save of the Godot game could not be read, the panel says so in its header,
        /// CarryOver.NOTICE with the files, in the kit's error colour, between the column and SETTINGS and clear of the
        /// X and the sub-tabs, taking no touch; what the panel changes meanwhile is not written over the kept file.
        /// With every save read: no line.</summary>
        [Test]
        public void ASaveThatCouldNotBeReadIsSaidInTheHeader()
        {
            Assert.That(Open().CarryOverNote, Is.Null, "every save read: no line");
            byte[] cut = Encoding.UTF8.GetBytes("{\"settings_version\": 12, \"fps\": 6");      // cut short: no JSON object
            files.Files[GameState.SETTINGS_PATH] = cut;
            game.LoadAll();
            Assert.That(game.SettingsReadOnly, Is.True, "the data lane's guard keeps it read-only");
            Assert.That(CarryOverNotice.FileNames(game.Unreadable), Is.EqualTo(new[] { "settings.json" }));
            var host = new GameObject("SettingsHost");
            try
            {
                var screen = new VisualElement { name = "Screen" };         // the 1280 x 720 canvas, whatever this window's size
                screen.style.position = Position.Absolute;
                screen.style.left = 0f;
                screen.style.top = 0f;
                screen.style.width = VIEW.x;
                screen.style.height = VIEW.y;
                UiRoot.Create(host.transform, fonts).rootVisualElement.Add(screen);
                var p = new SettingsPanel();
                p.Ready(VIEW);
                screen.Add(p);
                ScreenTree.LayOut(p);
                var note = p.CarryOverNote;
                Assert.That(note, Is.Not.Null, "a line");
                Assert.That(p.Q<Label>("CarryOverNote"), Is.SameAs(note));
                Assert.That(note.text, Is.EqualTo(CarryOver.NOTICE + " (settings.json)"));
                Assert.That(note.style.color.value, Is.EqualTo(UiKit.BAD), "the kit's error colour");
                Assert.That(UiLayout.GetMouseFilter(note), Is.EqualTo(UiLayout.MOUSE_FILTER_IGNORE), "a touch goes through it");
                var r = note.layout;
                Assert.That(r.width > 0f && r.height > 0f, Is.True, "laid out: " + r);
                Assert.That(r.xMin, Is.GreaterThanOrEqualTo(SettingsPanel.MENU_W), "right of the column");
                var title = p.Query<Label>().Where(l => l.text == "SETTINGS").First();
                foreach (var other in new[] { title, p.Q("Close"), p.SubTabs })
                {
                    Assert.That(other, Is.Not.Null);
                    Assert.That(r.Overlaps(other.layout), Is.False, "clear of " + (string.IsNullOrEmpty(other.name) ? "SETTINGS" : other.name)
                        + ": " + r + " / " + other.layout);
                }
                p.Apply("visual_effects", false);
                p.Process(1.0);
                p.AppPaused();
                Assert.That(files.ReadBytes(GameState.SETTINGS_PATH), Is.EqualTo(cut), "nothing was changed: the file is as it was");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
            Assert.That(SettingsPanel.CarryOverText(new[] { "settings.json: not JSON", "profile.json: not signed", "settings.json: again" }),
                Is.EqualTo(CarryOver.NOTICE + " (settings.json, profile.json)"), "each file once, in their order");
        }

        [Test]
        public void InAMatchTheColumnLeavesOutOnlineAndAccount()
        {
            var p = Open(inMatch: true);
            Assert.That(p.InMatch, Is.True);
            Assert.That(p.MenuButtons.Keys, Is.EquivalentTo(new[] { 0, 1, 2 }), "IN-MATCH, DISPLAY, SOUND");
            Assert.That(p.Q("Menu_ONLINE"), Is.Null);
            Assert.That(p.Q("Menu_ACCOUNT"), Is.Null);
        }

        [Test]
        public void BackAnswersTheQuestionThenThePageThenClosesThePanel()
        {
            var p = Open();
            var lobby = p.hierarchy.parent;
            int closed = 0;
            p.Closed += () => closed++;
            p.ShowTab(0);
            p.OpenDoc("PRIVACY NOTICE", Login.PrivacySections());
            Assert.That(p.Sheet.Q("DocScroll"), Is.Not.Null);
            p.AskReset();
            Assert.That(p.Question.parent.IndexOf(p.Question), Is.GreaterThan(p.Question.parent.IndexOf(p.Sheet)), "a question stays on top");
            p.GoBack();
            Assert.That(p.Question, Is.Null, "back closes the question first");
            Assert.That(p.Sheet, Is.Not.Null);
            p.GoBack();
            Assert.That(p.Sheet, Is.Null, "then the page");
            Assert.That(p.hierarchy.parent, Is.SameAs(lobby), "not the settings");
            p.OpenDoc("TERMS OF USE", Login.TermsSections());
            Button(p.Sheet, "SheetOk").EmitPressed();
            Assert.That(p.Sheet, Is.Null, "OK closes the page");
            p.OpenHelp();
            Button(p.Sheet, "Close").EmitPressed();
            Assert.That(p.Sheet, Is.Null, "its X too");
            // something put over the panel (a challenge popup in the lobby) takes back
            var popup = new VisualElement { name = "Challenge" };
            lobby.Add(popup);
            Assert.That(p.Covered(), Is.True);
            p.GoBack();
            Assert.That(p.hierarchy.parent, Is.SameAs(lobby), "covered: back is the popup's");
            UiLayout.SetVisible(popup, false);
            Assert.That(p.Covered(), Is.False, "a hidden one does not cover it");
            popup.RemoveFromHierarchy();
            // a task that must not be left halfway (DELETE MY DATA)
            p.Busy = true;
            p.GoBack();
            Button(p, "Close").EmitPressed();
            p.ClosePanel();
            Assert.That(p.hierarchy.parent, Is.SameAs(lobby), "while a task runs back and the X leave the settings open");
            Assert.That(closed, Is.EqualTo(0));
            p.Busy = false;
            files.Files.Remove(GameState.SETTINGS_PATH);
            p.Apply("visual_effects", false);
            changes = 0;
            p.GoBack();
            Assert.That(p.hierarchy.parent, Is.Null, "back closes the settings");
            Assert.That(closed, Is.EqualTo(1), "closed once");
            Assert.That(files.Exists(GameState.SETTINGS_PATH), Is.True, "saved as it closes");
            Assert.That(changes, Is.EqualTo(1), "Game.save_settings(): applied and announced");
            p.Process(1.0);
            game.EmitSettingsChanged();
            p.GoBack();
            Assert.That(closed, Is.EqualTo(1), "gone: nothing more");
        }

        [Test]
        public void AutosPickArrivingWhileTheDisplayPageIsOpenShows()
        {
            var p = Open();
            p.ShowTab(0);
            auto.Autotest = "";
            game.Settings["graphics_auto"] = true;
            auto.AutoGraphicsPending = true;
            game.Settings["graphics"] = 1L;
            game.EmitSettingsChanged();
            Assert.That(p.GraphicsNote.text, Is.EqualTo("AUTO: MEDIUM for now, checking this phone"));
            auto.FinishAutoGraphics(2);
            Assert.That(p.GraphicsNote.text, Is.EqualTo("AUTO picked HIGH for this phone"), "the measurement's pick, at once");
            Assert.That(Seg(p.GraphicsChoice, 0).ButtonPressed, Is.True, "AUTO stays picked");
            UiKitTests.AssertColor(Seg(p.GraphicsChoice, 3).GetThemeColor("font_color"), UiKit.ACCENT, "AUTO's pick marked");
        }
    }
}
