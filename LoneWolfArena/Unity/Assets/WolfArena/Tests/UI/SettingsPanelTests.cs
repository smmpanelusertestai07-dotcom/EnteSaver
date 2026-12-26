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
using NetVoice = WolfArena.Net.Protocol.NetVoice;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// STEP 2, settings_panel.gd parts 1 and 2 of 3 (pin 19eeff1): the panel (its column, header, sub-tab bar, RESET
    /// and its question, the hint, the questions, the pages over it, back, closing, the save timer) and its pages
    /// DISPLAY, VIBRATION, SENSITIVITY, CONTROLS, SOUND (with the MIC TEST), HUD and INFORMATION, against
    /// Goldens/UI/settings_panel.json (make_ui.gd's _settings and _settings_pages: Godot 4.7.2 built them in an
    /// automated run, over the default settings with the fixed ones, the player "NEO WOLF 7", on a 1280 x 720 screen
    /// whose refresh rate it does not know) and the cases of run_tests.gd's _test_settings_panel these pages have
    /// (ACCOUNT's come with its page; menus_unit.gd has no settings case at the pin). Part 3 of 3 so far: ONLINE
    /// (settings_online.gd, which main has as the pin), against Godot's own nodes of the golden's SOUND page with ONLINE's
    /// rows typed from the .gd in their place (the pin's golden has no ONLINE tree), and net_feature_check.gd _settings'
    /// case of the panel. The golden is the
    /// pin's, which has HIT FEEDBACK: the owner's decision of 4 Dec removes that page (Godot 1.14, settings v12) and
    /// gives INFORMATION a Damage numbers row. Where the golden has that page, the tests take it out of what they
    /// expect, each change named ("the owner's decision of 4 Dec" below), and test the new row on its own.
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

        static Dictionary<string, object> G() => golden ??= OurLook.Of(AtMain(Golden.Load("settings_panel.json")),
            (new Color(0.906f, 0.906f, 0.906f), UiKit.LIGHT));      // the open sub-tab

        /// <summary>Godot's main past the pin, 8b77165 ("Run mode TAP / DRAG: a swipe while sprinting turns only the
        /// camera"): the run mode's three notes and the free look's OFF note say more (settings_panel.gd RUN_MODE_NOTES,
        /// FREELOOK_NOTES); nothing else the golden holds changed in the panel. The golden is the pin's (Golden.Load holds
        /// every UI golden to it), so the tests expect main's words where it has the pin's: [the pin's, main's].</summary>
        static readonly (string pin, string main)[] MAIN_NOTES =
        {
            ("Tap the sprint button to run until you stop",
                "Tap the sprint button to run until you stop; sprinting or jumping, a drag turns only the camera"),
            ("Push the stick past its ring to sprint (no sprint button)",
                "Push the stick past its ring to sprint (no sprint button); sprinting or jumping, a drag turns only the camera"),
            ("The sprint button, or the stick pushed past its ring",
                "The sprint button, or the stick pushed past its ring; sprinting too, a drag turns the run"),
            ("No eye button. Standing still, a drag turns the camera round you; running, a drag turns the run",
                "No eye button. Standing still, a drag turns the camera round you; running, a drag turns the run (see Run mode)"),
        };

        /// <summary>What the graphics levels' notes say otherwise in this game on purpose (Tools/ported_from/ui.txt): a level
        /// draws a most of lines here, no fixed share of the screen, and a shot's lights are EXTREME's alone: [the pin's, this
        /// game's].</summary>
        static readonly (string pin, string ours)[] OUR_NOTES =
        {
            ("Low: 70 % resolution, no shadows or glow; runs best on older phones",
                "Low: the smallest 3D picture, no shadows or glow; runs best on older phones"),
            ("Medium: shadows and glow, 85 % resolution", "Medium: shadows and glow, a smaller 3D picture"),
            ("High: full resolution, smooth edges, lights on shots and blasts", "High: a sharp 3D picture and smooth edges"),
            ("Extreme: as High, with finer shadows",
                "Extreme: as High, sharper still, with lights on shots and blasts; for strong phones"),
            ("All the sparks, and lights on shots and blasts from High graphics; off helps weak phones",
                "All the sparks, and lights on shots and blasts from Extreme graphics; off helps weak phones"),
        };

        /// <summary>The pin's golden with main's notes (MAIN_NOTES) in every text that has the pin's: the constants and
        /// the CONTROLS rows' texts (16 of them; a golden made again at a later pin has none). And with this game's own
        /// (OUR_NOTES) for the four levels, the constants and the graphics row on each level, and for VISUAL EFFECTS.</summary>
        static Dictionary<string, object> AtMain(Dictionary<string, object> gold)
        {
            int changed = 0, own = 0;
            object Walk(object o)
            {
                switch (o)
                {
                    case string s:
                        foreach (var (pin, main) in MAIN_NOTES)
                        {
                            if (s.Contains(pin) && !s.Contains(main))
                            {
                                s = s.Replace(pin, main);
                                changed++;
                            }
                        }
                        foreach (var (pin, ours) in OUR_NOTES)
                        {
                            if (string.Equals(s, pin, StringComparison.Ordinal))
                            {
                                s = ours;
                                own++;
                            }
                        }
                        return s;
                    case Dictionary<string, object> d:
                        foreach (var k in new List<string>(d.Keys))
                            d[k] = Walk(d[k]);
                        // the page's title: as large as every other page's (his 26)
                        if (d.TryGetValue("text", out var word) && word as string == "SETTINGS" && d.ContainsKey("theme_override_font_sizes/font_size"))
                            d["theme_override_font_sizes/font_size"] = (double)UiKit.PAGE_TITLE;
                        return d;
                    case List<object> list:
                        for (int i = 0; i < list.Count; i++)
                            list[i] = Walk(list[i]);
                        return list;
                    default:
                        return o;
                }
            }
            Walk(gold);
            Assert.That(changed, Is.EqualTo(16), "the pin's golden holds the pin's notes 16 times");
            Assert.That(own, Is.EqualTo(9), "and each graphics level's twice, the visual effects' once");
            return gold;
        }
        /// <summary>How a value starts under the picture: in the accent.</summary>
        static readonly string MARKED = "[color=#" + ColorUtility.ToHtmlStringRGB(UiKit.ACCENT).ToLowerInvariant() + "]";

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
            CoinsPage.PaidCustomShown = () => true;     // [sp-coins] the paid rooms shown (W03): ONLINE's rows as Godot's
            changes = 0;
            game.SettingsChanged += Count;
        }

        [TearDown]
        public void DropTheServices()
        {
            game.SettingsChanged -= Count;
            CoinsPage.PaidCustomShown = null;           // [sp-coins]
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

        // ------------------------------------------------------------------ the owner's decision of 4 Dec

        /// <summary>The pin's tenth page, which the owner's decision of 4 Dec removes (settings_panel.gd 1.14).</summary>
        const string HIT_FEEDBACK = "HIT FEEDBACK";
        const int HIT_FEEDBACK_PAGE = 9;

        /// <summary>game.gd 1.14 REMOVED_V12: the hit settings of v11 that no page shows any more (the hit look is fixed).
        /// GameState's settings v12 dropped them too (GameState.REMOVED_V12) [sp-release].</summary>
        static readonly string[] REMOVED_V12 =
        {
            "hit_ring", "outline_color", "hit_marker", "hit_marker_color", "headshot_color", "hit_sound",
            "damage_color", "damage_style", "damage_direction",
        };

        /// <summary>A golden list less the values `drop` (each one the golden has).</summary>
        static List<object> Without(object gold, params object[] drop)
        {
            var list = new List<object>();
            foreach (var v in Golden.List(gold))
                if (Array.IndexOf(drop, v) < 0)
                    list.Add(v);
            Assert.That(list.Count, Is.EqualTo(Golden.List(gold).Count - drop.Length), "the golden has each value the decision drops");
            return list;
        }

        /// <summary>A golden tree's deep copy (its maps and lists), to change as the decision changes the page.</summary>
        static object Copy(object o)
        {
            if (o is Dictionary<string, object> d)
            {
                var c = new Dictionary<string, object>(d.Count, StringComparer.Ordinal);
                foreach (var pair in d)
                    c[pair.Key] = Copy(pair.Value);
                return c;
            }
            if (o is List<object> l)
            {
                var c = new List<object>(l.Count);
                foreach (var v in l)
                    c.Add(Copy(v));
                return c;
            }
            return o;
        }

        /// <summary>The nodes of a golden tree, depth first.</summary>
        static IEnumerable<Dictionary<string, object>> Nodes(Dictionary<string, object> node)
        {
            yield return node;
            if (!node.TryGetValue("children", out var kids))
                yield break;
            foreach (var k in Golden.List(kids))
                foreach (var n in Nodes(Golden.Obj(k)))
                    yield return n;
        }

        static string NameOf(Dictionary<string, object> node) => node.TryGetValue("name", out var n) ? (string)n : "";

        /// <summary>Takes the one node named `name` out of a golden tree.</summary>
        static void DropNode(Dictionary<string, object> tree, string name)
        {
            int found = 0;
            foreach (var n in new List<Dictionary<string, object>>(Nodes(tree)))
            {
                if (!n.TryGetValue("children", out var kids))
                    continue;
                found += Golden.List(kids).RemoveAll(k => NameOf(Golden.Obj(k)) == name);
            }
            Assert.That(found, Is.EqualTo(1), "the golden has one " + name);
        }

        /// <summary>The one node of a golden tree whose "text" is `from` gets `to`.</summary>
        static void SetText(Dictionary<string, object> tree, string from, string to)
        {
            int found = 0;
            foreach (var n in Nodes(tree))
            {
                if (!n.TryGetValue("props", out var props) || !Golden.Obj(props).TryGetValue("text", out var t) || (string)t != from)
                    continue;
                Golden.Obj(props)["text"] = to;
                found++;
            }
            Assert.That(found, Is.EqualTo(1), "the golden has one \"" + from + "\"");
        }

        /// <summary>The one node of a golden tree named `from` is named `to`.</summary>
        static void Rename(Dictionary<string, object> tree, string from, string to)
        {
            int found = 0;
            foreach (var n in Nodes(tree))
            {
                if (NameOf(n) != from)
                    continue;
                n["name"] = to;
                found++;
            }
            Assert.That(found, Is.EqualTo(1), "the golden has one " + from);
        }

        /// <summary>The rows of a golden page (its ScrollContainer's box).</summary>
        static List<object> RowsOf(Dictionary<string, object> tree)
        {
            foreach (var n in Nodes(tree))
                if ((string)n["class"] == "ScrollContainer")
                    return Golden.List(Golden.Obj(Golden.List(n["children"])[0])["children"]);
            throw new AssertionException("the golden has no page");
        }

        /// <summary>The row of a golden page in which the node `name` stands.</summary>
        static int At(List<object> rows, string name)
        {
            for (int i = 0; i < rows.Count; i++)
                foreach (var n in Nodes(Golden.Obj(rows[i])))
                    if (NameOf(n) == name)
                        return i;
            throw new AssertionException("no row of the golden has " + name);
        }

        /// <summary>The choice `at` of the switch `name` is the one pressed.</summary>
        static void SetPressed(Dictionary<string, object> tree, string name, int at)
        {
            foreach (var n in Nodes(tree))
            {
                if (NameOf(n) != name)
                    continue;
                var choices = Golden.List(n["children"]);
                for (int i = 0; i < choices.Count; i++)
                {
                    var props = Golden.Obj(Golden.Obj(choices[i])["props"]);
                    props.Remove("button_pressed");
                    if (i == at)
                        props["button_pressed"] = true;
                }
            }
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
            }), "every constant the golden has is checked here (LIVE_LOOP and LIVE_HITS: gone with HIT FEEDBACK; PIC_DIR, SPOTS and INFO_PIC: with the photographs)");
            Assert.That(SettingsPanel.SAVE_DELAY_S, Is.EqualTo(Golden.Num(c["SAVE_DELAY_S"])));
            AssertStrings(SettingsPanel.GRAPHICS_NOTES, c["GRAPHICS_NOTES"], "GRAPHICS_NOTES");
            // the owner's decision of 4 Dec: the pin's pages less HIT FEEDBACK, the last (settings_panel.gd 1.14)
            Assert.That(Golden.List(c["TABS"]).IndexOf(HIT_FEEDBACK), Is.EqualTo(HIT_FEEDBACK_PAGE), "the pin's HIT FEEDBACK");
            AssertStrings(SettingsPanel.TABS, Without(c["TABS"], HIT_FEEDBACK), "TABS");
            var menu = Golden.List(c["MENU"]);
            Assert.That(SettingsPanel.MENU.Count, Is.EqualTo(menu.Count), "MENU");
            for (int m = 0; m < menu.Count; m++)
            {
                var entry = Golden.List(menu[m]);
                Assert.That(SettingsPanel.MENU[m].caption, Is.EqualTo((string)entry[0]), "MENU " + m);
                // IN-MATCH's sub-tabs less HIT FEEDBACK (the owner's decision of 4 Dec)
                AssertInts(SettingsPanel.MENU[m].pages, m == 0 ? Without(entry[1], (double)HIT_FEEDBACK_PAGE) : entry[1], "MENU " + m + " pages");
            }
            AssertStrings(SettingsPanel.LOBBY_ONLY, c["LOBBY_ONLY"], "LOBBY_ONLY");
            var tabKeys = Golden.List(c["TAB_KEYS"]);
            Assert.That(SettingsPanel.TAB_KEYS.Count, Is.EqualTo(tabKeys.Count - 1), "TAB_KEYS: HIT FEEDBACK's gone");
            for (int t = 0; t < SettingsPanel.TAB_KEYS.Count; t++)
            {
                // INFORMATION's start with damage_numbers, HIT FEEDBACK's one setting a page still shows
                var expected = t == 8 ? new List<object> { "damage_numbers" } : new List<object>();
                expected.AddRange(Golden.List(tabKeys[t]));
                if (t == 7)         // (version 13 of the settings: this game's own rows)
                    expected.Insert(1, "vibrate_enemy_shots");
                if (t == 8)
                {
                    expected.Insert(2, "enemy_outline");
                    expected.AddRange(new[] { "team_names", "auto_calls", "kill_feed_full", "scoreboard_hold" });
                }
                AssertStrings(SettingsPanel.TAB_KEYS[t], expected, "TAB_KEYS " + t);
            }
            var hitKeys = new List<string>();
            foreach (var k in Golden.List(tabKeys[HIT_FEEDBACK_PAGE]))
                if ((string)k != "damage_numbers" && (string)k != "enemy_outline")
                    hitKeys.Add((string)k);
            Assert.That(hitKeys, Is.EquivalentTo(REMOVED_V12), "HIT FEEDBACK's settings: damage_numbers and the enemy outline's switch are INFORMATION's, the rest go");
            AssertInts(SettingsPanel.PREVIEW_TABS, Without(c["PREVIEW_TABS"], (double)HIT_FEEDBACK_PAGE), "PREVIEW_TABS");
            AssertStrings(SettingsPanel.SCENE_KEYS, Without(c["SCENE_KEYS"], "enemy_outline", "outline_color"), "SCENE_KEYS");
            // (and one that only this game has: the big map's landing chosen last, which its own page asks for)
            AssertStrings(SettingsPanel.NOT_SHOWN, new List<object>(Golden.List(c["NOT_SHOWN"])) { "bay_landing" }, "NOT_SHOWN");
            AssertStrings(SettingsPanel.GRAPHICS_CHOICES, c["GRAPHICS_CHOICES"], "GRAPHICS_CHOICES");
            AssertStrings(SettingsPanel.MINIMAP_NAMES, c["MINIMAP_NAMES"], "MINIMAP_NAMES");
            AssertStrings(SettingsPanel.MINIMAP_NOTES, c["MINIMAP_NOTES"], "MINIMAP_NOTES");
            AssertStrings(SettingsPanel.JOYSTICK_NAMES, c["JOYSTICK_NAMES"], "JOYSTICK_NAMES");
            AssertStrings(SettingsPanel.JOYSTICK_NOTES, c["JOYSTICK_NOTES"], "JOYSTICK_NOTES");
            var buzzes = new List<(string title, string key, string note)>(SettingsPanel.VIBRATION_ROWS);
            Assert.That(buzzes[1].key, Is.EqualTo("vibrate_enemy_shots"), "this game's own row, the second under ENEMIES");
            buzzes.RemoveAt(1);
            AssertRows(buzzes, c["VIBRATION_ROWS"], "VIBRATION_ROWS");
            AssertStrings(SettingsPanel.PRECISION_NAMES, Golden.List(c["PRECISION_NAMES"]).ConvertAll(n => (object)Ours((string)n)), "PRECISION_NAMES");
            AssertStrings(SettingsPanel.PRECISION_NOTES, Golden.List(c["PRECISION_NOTES"]).ConvertAll(n => (object)Ours((string)n)), "PRECISION_NOTES");
            AssertStrings(SettingsPanel.LEFT_FIRE_NAMES, Golden.List(c["LEFT_FIRE_NAMES"]).ConvertAll(n => (object)Ours((string)n)), "LEFT_FIRE_NAMES");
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
            UiKitTests.AssertColor(SettingsPanel.COLUMN_BG, c["COLUMN_BG"], "COLUMN_BG");
            UiKitTests.AssertColor(SettingsPanel.ROW_BG, c["ROW_BG"], "ROW_BG");
            UiKitTests.AssertColor(SettingsPanel.SEG_OFF, c["SEG_OFF"], "SEG_OFF");
            UiKitTests.AssertColor(SettingsPanel.SUBBAR_BG, c["SUBBAR_BG"], "SUBBAR_BG");
            UiKitTests.AssertColor(SettingsPanel.SUBTAB_ON, c["SUBTAB_ON"], "SUBTAB_ON");
        }

        /// <summary>The game's settings the panel is built over are the ones make_ui.gd read from Godot.</summary>
        [Test]
        public void TheSettingsItIsBuiltOverAreGodots()
        {
            var ctx = Context();
            var defaults = Golden.Obj(ctx["DEFAULT_SETTINGS"]);
            // (the golden's are v11's: settings v12 has them without the fixed hit look's ten, REMOVED_V12; the whole of
            // v12's DEFAULT_SETTINGS is game.gd 1.14's: SettingsConstantsTests) [sp-release]
            var v12Keys = new List<string>();
            foreach (string k in defaults.Keys)
                if (Array.IndexOf(REMOVED_V12, k) < 0)
                    v12Keys.Add(k);
            v12Keys.AddRange(new[] { "team_names", "auto_calls", "kill_feed_full", "scoreboard_hold", "bay_landing", "vibrate_enemy_shots" });    // (this game's own: v13)
            Assert.That(GameState.REMOVED_V12, Is.EquivalentTo(REMOVED_V12), "GameState.REMOVED_V12 is game.gd 1.14's");
            Assert.That(GameState.DEFAULT_SETTINGS.Keys, Is.EquivalentTo(v12Keys), "DEFAULT_SETTINGS' keys (v11's without REMOVED_V12)");
            AssertStrings(GameState.GRAPHICS_NAMES, ctx["GRAPHICS_NAMES"], "GRAPHICS_NAMES");
            var fps = Golden.List(ctx["FPS_OPTIONS"]);
            Assert.That(GameState.FPS_OPTIONS.Count, Is.EqualTo(fps.Count), "FPS_OPTIONS");
            for (int i = 0; i < fps.Count; i++) Assert.That(GameState.FPS_OPTIONS[i], Is.EqualTo((long)Golden.I(fps[i])), "FPS_OPTIONS " + i);
            var vib = Golden.Obj(ctx["VIBRATE_KEYS"]);
            Assert.That(GameState.VIBRATE_KEYS.Count, Is.EqualTo(vib.Count + 1), "VIBRATE_KEYS and this game's own, enemy_shots");
            foreach (var pair in vib) Assert.That(GameState.VIBRATE_KEYS[pair.Key], Is.EqualTo((string)pair.Value), "VIBRATE_KEYS " + pair.Key);
            // Game.fps_choices() on a screen whose refresh rate is not known: 30 and 60
            var choices = Golden.List(ctx["fps_choices"]);
            var port = SettingsPanel.FpsChoices();
            Assert.That(port.Count, Is.EqualTo(choices.Count), "fps_choices");
            for (int i = 0; i < choices.Count; i++) Assert.That(port[i], Is.EqualTo((long)Golden.I(choices[i])), "fps_choices " + i);
        }

        /// <summary>run_tests.gd _test_settings_panel: the tabs, their settings and the rows' names; with the owner's
        /// decision of 4 Dec (settings_panel.gd 1.14, run_tests.gd and hit_feedback_unit.gd 1.14): no HIT FEEDBACK
        /// page, INFORMATION holds Damage numbers, and the v11 hit settings GameState still has are on no page.</summary>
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
                if (!shown.Contains(k) && !SettingsPanel.NOT_SHOWN.Contains(k) && Array.IndexOf(REMOVED_V12, k) < 0) missing.Add(k);
            Assert.That(missing, Is.Empty, "every setting is in one tab or deliberately not shown (or a removed hit setting)");
            foreach (var k in REMOVED_V12)
                Assert.That(shown.Contains(k) || SettingsPanel.NOT_SHOWN.Contains(k), Is.False, "the fixed hit look: no page shows " + k);
            Assert.That(twice, Is.Empty, "no setting is in two tabs");
            foreach (var k in shown) Assert.That(GameState.DEFAULT_SETTINGS.ContainsKey(k), Is.True, "the tabs name real settings: " + k);
            foreach (var k in SettingsPanel.NOT_SHOWN)
                Assert.That(GameState.DEFAULT_SETTINGS.ContainsKey(k) && !shown.Contains(k), Is.True, "the not-shown list names real settings: " + k);
            Assert.That(SettingsPanel.TABS, Is.EqualTo(new[] { "DISPLAY", "SENSITIVITY", "CONTROLS", "SOUND", "ONLINE", "ACCOUNT", "HUD", "VIBRATION", "INFORMATION" }),
                "no HIT FEEDBACK tab");
            Assert.That(SettingsPanel.TAB_KEYS.Count, Is.EqualTo(SettingsPanel.TABS.Count), "a list of settings for each page");
            var captions = new List<string>();
            var pages = new List<int>();
            foreach (var m in SettingsPanel.MENU)
            {
                captions.Add(m.caption);
                pages.AddRange(m.pages);
            }
            Assert.That(captions, Is.EqualTo(new[] { "IN-MATCH", "DISPLAY", "SOUND", "ONLINE", "ACCOUNT" }));
            Assert.That(SettingsPanel.MENU[0].pages, Is.EqualTo(new[] { 6, 2, 8, 1, 7 }), "IN-MATCH: HUD, CONTROLS, INFORMATION, SENSITIVITY, VIBRATION");
            Assert.That(SettingsPanel.LOBBY_ONLY, Is.EqualTo(new[] { "ONLINE", "ACCOUNT" }), "in a match the column leaves out ONLINE and ACCOUNT");
            pages.Sort();
            Assert.That(pages, Is.EqualTo(new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8 }), "every page is in the tab column once");
            Assert.That(SettingsPanel.TAB_KEYS[8], Is.EqualTo(new[] { "damage_numbers", "dynamic_crosshair", "enemy_outline", "gunshot_alerts", "kill_badges",
                "team_names", "auto_calls", "kill_feed_full", "scoreboard_hold" }),
                "INFORMATION holds Damage numbers, then the crosshair, what shows enemies, and the messages");
            Assert.That(SettingsPanel.PREVIEW_TABS, Is.EqualTo(new[] { 1, 2, 8 }), "the preview pages: SENSITIVITY, CONTROLS, INFORMATION");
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
            Assert.That(vibKeys, Is.EqualTo(new[] { "vibrate_footsteps", "vibrate_enemy_shots", "vibrate_damage", "vibrate_shooting" }), "VIBRATION: enemies' steps and shots, taking damage, shooting");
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
            var expected = Golden.Obj(Copy(Golden.Obj(G()["trees"])["display 1280x720"]));
            // no photographs of Godot's hall: the row of the levels' pictures is gone, the minimap's choice is a switch of two words
            var rows = RowsOf(expected);
            rows.RemoveAt(At(rows, "GraphicsTiles"));
            var words = Golden.Obj(Copy(rows[At(rows, "Toggle_visual_effects")]));
            var minimap = Golden.Obj(rows[At(rows, "Toggle_minimap_turns")]);
            Golden.List(Golden.Obj(Golden.List(minimap["children"])[0])["children"])[1] =
                Golden.List(Golden.Obj(Golden.List(words["children"])[0])["children"])[1];
            Rename(minimap, "Toggle_visual_effects", "Toggle_minimap_turns");
            SetText(minimap, "OFF", SettingsPanel.MINIMAP_NAMES[0]);
            SetText(minimap, "ON", SettingsPanel.MINIMAP_NAMES[1]);
            SetPressed(minimap, "Toggle_minimap_turns", 0);
            ScreenTree.AssertNode(p, ReadableTree(expected), "settings DISPLAY", TIMED);
        }

        [Test]
        public void TheVibrationPageIsGodots()
        {
            var p = Open();
            p.ShowTab(7);
            var expected = Golden.Obj(Copy(Golden.Obj(G()["trees"])["vibration 1280x720"]));
            DropNode(expected, "Sub_HIT FEEDBACK");          // the owner's decision of 4 Dec: no HIT FEEDBACK sub-tab
            var rows = RowsOf(expected);
            int steps = At(rows, "Toggle_vibrate_footsteps");
            var shots = Golden.Obj(Copy(rows[steps]));       // this game's own row, after Enemy footsteps
            Rename(shots, "Toggle_vibrate_footsteps", "Toggle_vibrate_enemy_shots");
            SetText(shots, "Enemy footsteps", "Enemy gun shots");
            SetText(shots, SettingsPanel.VIBRATION_ROWS[0].note, SettingsPanel.VIBRATION_ROWS[1].note);
            SetPressed(shots, "Toggle_vibrate_enemy_shots", 0);
            rows.Insert(steps + 1, shots);
            ScreenTree.AssertNode(p, ReadableTree(expected), "settings VIBRATION", TIMED);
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
            p.OpenDoc("PRIVACY POLICY", Login.PrivacySections());
            // Godot's sheet with the port's Privacy Policy in it (LoginTests.WithThePortsText)
            ScreenTree.AssertNode(p.Sheet, LoginTests.WithThePortsText(Golden.Obj(G()["sheet"]), Login.PrivacySections(), "the Privacy Policy over the panel"),
                "the Privacy Policy over the panel");
        }

        /// <summary>make_ui.gd's page_trees: what a page builds (_page_parts: the rows' scroll box, the preview pane,
        /// the hint and RESET), on the panel as it opens (HUD), then on each page in turn.</summary>
        static Dictionary<string, object> PageTree(string name) => Readable(Golden.Obj(Golden.Obj(G()["page_trees"])[name]));

        /// <summary>The words this game says otherwise than Godot's pages (shorter, so that they fit in larger letters; its
        /// crosshair is no ring), in the order they are looked for.</summary>
        static readonly (string godots, string ours)[] WORDS =
        {
            ("ASSISTED", "ON"), ("MANUAL IN SCOPE", "OFF IN SCOPE"), ("FULL MANUAL", "OFF"), ("WHEN AIMING", "IN SCOPE"), ("Aim precision", "Aim help"),
            ("Hold fire to scope", "Hold fire to scope (snipers)"),
            ("The ring widens while you move, jump or spray", "Opens while you move, jump or spray"), ("The ring keeps one size", "Keeps one size"),
            ("The aim sticks to an enemy and holds the head or body you drag to",
                "Crosshair red? Press FIRE: the aim goes to the enemy. Sniper rifles aim by hand."),
        };

        /// <summary>The preview pane is as high as a screen of 16 : 9 over its text needs (Godot's cropped a taller picture).</summary>
        static void ShortPane(Dictionary<string, object> pane, Dictionary<string, object> props)
        {
            double w = Golden.Num(props["offset_right"]) - Golden.Num(props["offset_left"]), h = (w - 8.0) * 9.0 / 16.0 + 98.0;
            props["offset_bottom"] = Golden.Num(props["offset_top"]) + h;
            var text = Golden.Obj(Golden.Obj(Golden.List(pane["children"])[0])["props"]);
            text["offset_top"] = h - 82.0;
            text["offset_bottom"] = h - 4.0;
        }

        static string Ours(string godots)
        {
            foreach (var w in WORDS)
                godots = godots.Replace(w.godots, w.ours);
            return godots;
        }

        /// <summary>A golden page as this game writes it: its words (WORDS), CHOICE_LETTERS in every switch, each field at least as
        /// wide as its word, no letters under 17 on MIC TEST's START, and HELP_LETTERS in the grey help lines (Godot's: 14 to 17 and 15).</summary>
        static Dictionary<string, object> Readable(Dictionary<string, object> golden)
        {
            const string Size = "theme_override_font_sizes/font_size";
            var page = Golden.Obj(Copy(golden));
            foreach (object part in page.Values)
                foreach (var n in Nodes(Golden.Obj(part)))
                {
                    if (!n.TryGetValue("props", out var o))
                        continue;
                    var props = Golden.Obj(o);
                    if (props.TryGetValue("text", out var text))
                        props["text"] = Ours((string)text);
                    if (props.ContainsKey("button_group"))
                    {
                        props[Size] = (double)SettingsPanel.CHOICE_LETTERS;
                        double word = UiKit.StringWidth("bold", (string)props["text"], SettingsPanel.CHOICE_LETTERS) + 22f;
                        props["custom_minimum_size"] = new List<object> { Math.Max(96.0, word), (double)UiKit.TOUCH_MIN };
                    }
                    else if (n.TryGetValue("name", out var button) && (string)button == "MicTestButton")
                        props[Size] = (double)SmalluiGolden.LEAST;
                    else if (n.TryGetValue("name", out var who) && (string)who == "Preview" && props.ContainsKey("offset_right"))
                        ShortPane(n, props);
                    else if (props.ContainsKey("autowrap_mode") && props.TryGetValue(Size, out var small) && Golden.I(small) == 15)
                        props[Size] = (double)SettingsPanel.HELP_LETTERS;
                }
            return page;
        }

        static Dictionary<string, object> ReadableTree(Dictionary<string, object> golden) =>
            Golden.Obj(Readable(new Dictionary<string, object> { { "page", golden } })["page"]);

        static void AssertPage(SettingsPanel p, Dictionary<string, object> page, string what)
        {
            Assert.That(page.Keys, Is.EquivalentTo(new[] { "scroll", "pane", "hint", "reset" }), what + ": the parts");
            ScreenTree.AssertNode(p.Scroll, Golden.Obj(page["scroll"]), what + " rows");
            ScreenTree.AssertNode(p.Pane, Golden.Obj(page["pane"]), what + " picture");
            ScreenTree.AssertNode(p.Hint, Golden.Obj(page["hint"]), what + " hint");
            ScreenTree.AssertNode(p.ResetButton, Golden.Obj(page["reset"]), what + " RESET");
        }

        [Test]
        public void TheSensitivityPageIsGodots()
        {
            var p = Open();
            p.ShowTab(1);
            AssertPage(p, PageTree("sensitivity 1280x720"), "settings SENSITIVITY");
        }

        // ------------------------------------------------------------------ the preview pages' picture and text

        /// <summary>make_ui.gd PREVIEW_ROW_KEYS: the setting of a preview row named otherwise.</summary>
        static readonly Dictionary<string, string> PREVIEW_ROW_KEYS = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "aim", "aim_precision" }, { "joystick", "dynamic_joystick" },
        };

        /// <summary>A golden setting's value as the game keeps it (a JSON number: an int setting's long).</summary>
        static object SettingValue(object v) => v is double d ? (object)(long)d : v;

        /// <summary>preview_info()'s dictionary: each field Godot's has, and none it has not.</summary>
        static void AssertInfo(SettingsPanel.PreviewInfo inf, Dictionary<string, object> g, string what)
        {
            Assert.That(inf, Is.Not.Null, what + ": a row is selected");
            var port = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                { "spot", inf.Spot }, { "value", inf.Value }, { "text", inf.Text },
            };
            foreach (var k in g.Keys)       // (Godot's photographs and the yellow words on them are gone: the screen is drawn)
                Assert.That(k == "pic" || k == "callout" || port.ContainsKey(k), Is.True, what + ": Godot's " + k + " is a field of the port's");
            foreach (var pair in port)
            {
                if (g.TryGetValue(pair.Key, out var v))
                    Assert.That(pair.Value, Is.EqualTo(Ours((string)v)), what + " " + pair.Key);
                else
                    Assert.That(pair.Value, Is.Null, what + ": Godot's has no " + pair.Key);
            }
        }

        /// <summary>The opacity a row is drawn with (its modulate.a).</summary>
        static float Alpha(VisualElement e) => e.style.opacity.keyword == StyleKeyword.Undefined ? e.style.opacity.value : 1f;

        /// <summary>make_ui.gd's preview cases of `page` (a fresh panel, the page opened over the settings a new
        /// install has): its rows in order, the one selected, each row's alpha, and for each value of each row's
        /// setting (the row selected, as a tap on it does) the picture's info and the text under it. `order`: the page's
        /// rows when it has some the golden has not (INFORMATION's Damage numbers, the owner's decision of 4 Dec, and Enemy
        /// outline); their cases are their own tests'.</summary>
        void AssertPreviews(int page, params string[] order)
        {
            var gold = Golden.Obj(Golden.Obj(G()["preview"])[SettingsPanel.TABS[page]]);
            string what = SettingsPanel.TABS[page];
            var p = Open();
            p.ShowTab(page);
            var golden = new List<string>();
            foreach (object row in Golden.List(gold["rows"]))
                golden.Add((string)row);
            if (order.Length > 0)
                Assert.That(p.PreviewRows, Is.EqualTo(order), what + " rows");
            var added = new List<string>(p.PreviewRows);
            added.RemoveAll(golden.Contains);
            var shared = new List<string>(p.PreviewRows);
            shared.RemoveAll(added.Contains);
            Assert.That(shared, Is.EqualTo(golden), what + ": Godot's rows in Godot's order");
            Assert.That(added.Count, Is.EqualTo(Math.Max(order.Length - golden.Count, 0)), what + ": the port's own rows");
            Assert.That(p.Selected, Is.EqualTo(order.Length > 0 ? order[0] : (string)gold["selected"]), what + ": the first row selected");
            var alpha = Golden.Obj(gold["row_alpha"]);
            Assert.That(alpha.Count, Is.EqualTo(golden.Count), what + " row_alpha");
            foreach (var pair in alpha)
                Assert.That(Alpha(p.PreviewRow(pair.Key)), Is.EqualTo(Golden.F(pair.Value)).Within(1e-6f), what + " " + pair.Key + "'s alpha");
            foreach (string own in added)
                Assert.That(Alpha(p.PreviewRow(own)), Is.EqualTo(1f), what + " " + own + "'s alpha");
            var cases = Golden.Obj(gold["cases"]);
            Assert.That(cases.Keys, Is.EquivalentTo(golden), what + ": a case for each row");
            foreach (var pair in cases)
            {
                string id = pair.Key;
                string key = PREVIEW_ROW_KEYS.TryGetValue(id, out var k) ? k : id;
                object fresh = game.Settings[key];
                foreach (var c in Golden.List(pair.Value))
                {
                    var cg = Golden.Obj(c);
                    game.Settings[key] = SettingValue(cg["value"]);
                    p.Select(id);
                    string at = what + " " + id + " = " + cg["value"];
                    Assert.That(p.Selected, Is.EqualTo(id), at);
                    AssertInfo(p.Info(), Golden.Obj(cg["info"]), at);
                    Assert.That(p.PreviewText.Text, Is.EqualTo(Ours((string)cg["desc"])), at + ": the text under the picture");
                    Assert.That(cg["outline_view"], Is.Null, at + ": no 3D view");
                }
                game.Settings[key] = fresh;
            }
        }

        /// <summary>The recorded calls are the golden ones, call for call (CanvasGolden.Mismatch: numbers within
        /// `tolerance` px).</summary>
        static void AssertCalls(IReadOnlyList<CanvasCall> calls, IReadOnlyList<Dictionary<string, object>> gold, string what, float tolerance = 2e-3f)
        {
            int n = Math.Min(calls.Count, gold.Count);
            for (int i = 0; i < n; i++)
            {
                string why = CanvasGolden.Mismatch(calls[i], gold[i], tolerance);
                Assert.That(why, Is.Null, what + " call " + i + ": " + why);
            }
            Assert.That(calls.Count, Is.EqualTo(gold.Count), what + ": the draw calls");
        }

        static string Json(object settings)
        {
            var parts = new List<string>();
            foreach (var pair in Golden.Obj(settings))
                parts.Add(pair.Key + ": " + Convert.ToString(pair.Value, CultureInfo.InvariantCulture));
            return "{" + string.Join(", ", parts) + "}";
        }

        // ------------------------------------------------------------------ SENSITIVITY

        [Test]
        public void TheSensitivityRowsPicturesAreGodots()
        {
            AssertPreviews(1);
            // Free Look with the free look button on: not dimmed, its own picture and note
            var g = Golden.Obj(Golden.Obj(G()["preview"])["SENSITIVITY with the free look button on"]);
            game.Settings["freelook_button"] = true;
            var p = Open();
            p.ShowTab(1);
            p.Select((string)g["row"]);
            Assert.That(Alpha(p.PreviewRow("sens_freelook")), Is.EqualTo(Golden.F(g["row_alpha"])), "the button on: Free Look not dimmed");
            AssertInfo(p.Info(), Golden.Obj(g["info"]), "Free Look with the button");
            Assert.That(p.PreviewText.Text, Is.EqualTo((string)g["desc"]));
        }

        /// <summary>guns_with_sight and the pickable guns' names and sights it reads (pages_context): 2x Scope's
        /// note names GROZA and SKS.</summary>
        [Test]
        public void TheGunsWithASightAreGodots()
        {
            var ctx = Golden.Obj(G()["pages_context"]);
            var guns = Golden.List(ctx["guns"]);
            Assert.That(guns.Count, Is.EqualTo(WolfArena.Core.Rules.SaveTables.PICKABLE.Count), "every pickable gun");
            Assert.That(SettingsPanel.GUNS.Count, Is.EqualTo(guns.Count), "the port's table: the pickable guns");
            for (int i = 0; i < guns.Count; i++)
            {
                var gun = Golden.List(guns[i]);
                string id = (string)gun[0];
                Assert.That(WolfArena.Core.Rules.SaveTables.PICKABLE[i], Is.EqualTo(id), "Weapons.PICKABLE " + i);
                Assert.That(SettingsPanel.GUNS[id].name, Is.EqualTo((string)gun[1]), id + "'s name");
                Assert.That(SettingsPanel.GUNS[id].sight, Is.EqualTo((string)gun[2]), id + "'s sight");
            }
            var with = Golden.Obj(ctx["guns_with_sight"]);
            Assert.That(with.Keys, Is.EquivalentTo(new[] { "2x", "none", "reddot", "sniper" }));
            foreach (var pair in with)
                AssertStrings(SettingsPanel.GunsWithSight(pair.Key), pair.Value, "guns_with_sight " + pair.Key);
            Assert.That(SettingsPanel.GunsWithSight("8x"), Is.Empty, "no gun aims through a sight it does not have");
        }

        /// <summary>run_tests.gd _test_settings_panel on SENSITIVITY: RESET asks first; the presets; a slider moved off
        /// a preset applies at once, selects its row and is saved a moment later; Free Look dimmed while the free
        /// look button is off; the sliders stepped back to HIGH's numbers light HIGH.</summary>
        [Test]
        public void SensitivityAppliesPresetsAndSliders()
        {
            var sens = SettingsPanel.TAB_KEYS[1];
            var high = SettingsPanel.SENS_PRESETS["HIGH"];
            var p = Open();
            p.ShowTab(1);
            Assert.That(p.Hint.text, Is.EqualTo(SettingsPanel.SENSITIVITY_HINT));
            Assert.That(UiLayout.IsVisible(p.Pane) && UiLayout.IsVisible(p.ResetButton) && UiLayout.IsVisible(p.SubTabs), Is.True,
                "SENSITIVITY: the picture, RESET, the IN-MATCH sub-tabs");
            var preset = p.Q("SensPreset");
            Assert.That(Seg(preset, 0).ButtonPressed && !Seg(preset, 1).ButtonPressed, Is.True, "the defaults are DEFAULT");
            Assert.That(SettingsPanel.PresetIndex(), Is.EqualTo(0));
            foreach (var k in sens) game.Settings[k] = 37L;
            p.AskReset();
            Assert.That(p.Question, Is.Not.Null, "RESET asks first");
            Assert.That(GV.Int(game.Settings["sens_general"]), Is.EqualTo(37), "and changes nothing yet");
            Button(p.Question, "ConfirmCancel").EmitPressed();
            Assert.That(p.Question, Is.Null);
            Assert.That(GV.Int(game.Settings["sens_general"]), Is.EqualTo(37), "CANCEL keeps the settings");
            p.AskReset();
            Button(p.Question, "ConfirmOk").EmitPressed();
            Assert.That(p.Question, Is.Null);
            foreach (var k in sens)
                Assert.That(game.Settings[k], Is.EqualTo(GameState.DEFAULT_SETTINGS[k]), "a confirmed RESET on SENSITIVITY restores " + k);
            Assert.That(changes, Is.EqualTo(0), "the sensitivities are read live");
            p.ApplyPreset(1);
            Assert.That(SettingsPanel.PresetIndex(), Is.EqualTo(1), "the HIGH preset applies all five");
            foreach (var k in sens)
                Assert.That(GV.Int(game.Settings[k]), Is.EqualTo(high[k]), "HIGH's " + k);
            var preset2 = p.Q("SensPreset");
            Assert.That(!Seg(preset2, 0).ButtonPressed && Seg(preset2, 1).ButtonPressed, Is.True, "HIGH lit");
            var row = p.Q("Sens_sens_freelook");
            var slider = (UiSlider)UiLayout.GetMeta(row, "slider");
            Assert.That((long)slider.Value, Is.EqualTo(high["sens_freelook"]), "the preset moves the sliders");
            Assert.That(((Label)row[0]).text, Is.EqualTo(high["sens_freelook"].ToString(CultureInfo.InvariantCulture)), "and their numbers");
            Assert.That(slider.MinValue == 0.0 && slider.MaxValue == 200.0, Is.True, "0-200");
            p.SaveSoon();
            p.Process(1.0);                    // (written)
            slider.Value = 50;
            Assert.That(GV.Int(game.Settings["sens_freelook"]), Is.EqualTo(50), "a slider moved off the preset applies at once");
            Assert.That(game.Settings["sens_freelook"], Is.TypeOf<long>(), "an int setting");
            Assert.That(SettingsPanel.PresetIndex(), Is.EqualTo(-1));
            Assert.That(!Seg(preset2, 0).ButtonPressed && !Seg(preset2, 1).ButtonPressed, Is.True, "no preset lit");
            Assert.That(((Label)row[0]).text, Is.EqualTo("50"), "the row shows the number");
            Assert.That(p.SaveLeft, Is.EqualTo(SettingsPanel.SAVE_DELAY_S), "a change starts the short save timer");
            Assert.That(GV.Truthy(game.Settings["freelook_button"]), Is.False);
            Assert.That(Alpha(p.PreviewRow("sens_freelook")), Is.LessThan(0.9f), "Free Look is dimmed while the free look button is off");
            Assert.That(p.Selected, Is.EqualTo("sens_freelook"), "moving a slider selects its row (the preview follows)");
            Assert.That(UiLayout.IsVisible(p.Pane), Is.True);
            Assert.That(p.PreviewText.Text, Is.EqualTo(SettingsPanel.FREELOOK_OFF_NOTE), "its note under the picture");
            // Stepped back to the preset's numbers, the sliders are that preset again.
            foreach (var k in sens)
            {
                var sl = (UiSlider)UiLayout.GetMeta(p.Q("Sens_" + k), "slider");
                sl.Value = high[k] - 1;
                sl.Value = high[k];
            }
            Assert.That(SettingsPanel.PresetIndex(), Is.EqualTo(1), "sliders stepped back to HIGH's numbers light HIGH");
            foreach (var k in sens)
                Assert.That(GV.Int(game.Settings[k]), Is.EqualTo(high[k]), "and store its values: " + k);
            Assert.That(Seg(preset2, 1).ButtonPressed, Is.True);
            // the steppers' buttons: one step, within 0-200
            var general = p.Q("Sens_sens_general");
            ((UiButton)general[3]).EmitPressed();
            Assert.That(GV.Int(game.Settings["sens_general"]), Is.EqualTo(high["sens_general"] + 1), "+ adds one");
            Assert.That(p.Selected, Is.EqualTo("sens_general"), "a stepper's button selects its row");
            game.Settings["sens_general"] = 0L;
            p.ShowTab(1);
            ((UiButton)p.Q("Sens_sens_general")[1]).EmitPressed();
            Assert.That(GV.Int(game.Settings["sens_general"]), Is.EqualTo(0), "- stops at 0");
            // DEFAULT pressed: the defaults again
            Seg(p.Q("SensPreset"), 0).EmitPressed();
            foreach (var k in sens)
                Assert.That(game.Settings[k], Is.EqualTo(GameState.DEFAULT_SETTINGS[k]), "DEFAULT: " + k);
            Assert.That(audio.Played, Does.Contain(("ui_select", -6.0)), "a preset's tap");
            Assert.That(audio.Played, Does.Contain(("ui_click", -8.0)), "a step's tap");
            p.Process(SettingsPanel.SAVE_DELAY_S + 0.01);
            var saved = SavedSettings();
            foreach (var k in sens)
                Assert.That(saved[k], Is.EqualTo(GameState.DEFAULT_SETTINGS[k]), "saved: " + k);
            game.Settings["sens_2x"] = 150L;
            p.ShowTab(1);
            ((UiButton)p.Q("Sens_sens_2x")[3]).EmitPressed();
            p.Process(SettingsPanel.SAVE_DELAY_S + 0.01);
            Assert.That(SavedSettings()["sens_2x"], Is.EqualTo(151L), "a step is saved a moment later");
        }

        /// <summary>The settings as the game reads them back from the settings file when it starts again.</summary>
        GDict SavedSettings()
        {
            var back = new GameState(files, clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            back.LoadAll();
            Assert.That(back.SettingsReadOnly, Is.False, "the settings file was read");
            return back.Settings;
        }

        /// <summary>run_tests.gd's tap on a row (gui_input): a mouse press and the touch the engine doubles it with at
        /// `from`, both lifted at `to`, sent to `row` on a live panel.</summary>
        static void RowTap(VisualElement row, Vector2 from, Vector2 to)
        {
            foreach (bool down in new[] { true, false })
            {
                var at = down ? from : to;
                var mouse = new Event { type = down ? EventType.MouseDown : EventType.MouseUp, button = 0, mousePosition = at };
                var finger = new Touch
                {
                    fingerId = 0, position = at, phase = down ? TouchPhase.Began : TouchPhase.Ended, tapCount = 1, pressure = 1f,
                    maximumPossiblePressure = 1f,
                };
                if (down)
                {
                    SendTo(row, PointerDownEvent.GetPooled(mouse));
                    SendTo(row, PointerDownEvent.GetPooled(finger, EventModifiers.None));
                }
                else
                {
                    SendTo(row, PointerUpEvent.GetPooled(mouse));
                    SendTo(row, PointerUpEvent.GetPooled(finger, EventModifiers.None));
                }
            }
        }

        static void SendTo(VisualElement target, EventBase e)
        {
            using (e)
            {
                e.target = target;
                target.SendEvent(e);
            }
        }

        // ------------------------------------------------------------------ CONTROLS

        [Test]
        public void TheControlsPageIsGodots()
        {
            var p = Open();
            p.ShowTab(1);              // make_ui.gd's order: the panel opened, SENSITIVITY, then CONTROLS
            p.ShowTab(2);
            AssertPage(p, PageTree("controls 1280x720"), "settings CONTROLS");
        }

        [Test]
        public void TheControlsRowsPicturesAreGodots() => AssertPreviews(2);

        /// <summary>run_tests.gd _test_settings_panel on CONTROLS, on a live panel: a finger dragged across a row (the
        /// list scrolls) leaves the selection, a tap selects the row; the picture and the IN-MATCH sub-tabs; aim
        /// precision, a switch and the joystick apply at once, select their rows and explain themselves under the
        /// picture; no vibration or crosshair rows; RESET puts back CONTROLS' settings only. The port's own: every
        /// row's control applies its setting and the page's changes are saved a moment later.</summary>
        [Test]
        public void ControlsApplyAndExplainThemselves()
        {
            var host = new GameObject("SettingsHost");
            try
            {
                var p = new SettingsPanel();
                p.Ready(VIEW);
                UiRoot.Create(host.transform, fonts).rootVisualElement.Add(p);
                p.ShowTab(2);
                Assert.That(p.Hint.text, Is.Empty, "CONTROLS has no hint");
                Assert.That(UiLayout.IsVisible(p.ResetButton), Is.True);
                Assert.That(p.Selected, Is.EqualTo("aim"), "the first row selected");
                var joyRow = p.PreviewRow("joystick");
                Assert.That(joyRow, Is.SameAs(p.Q("Row_joystick")));
                Assert.That(joyRow.panel, Is.Not.Null, "the row is on the document's panel");
                RowTap(joyRow, new Vector2(40f, 30f), new Vector2(40f, 30f + UiKit.SCROLL_DEADZONE * 3));
                Assert.That(p.Selected, Is.EqualTo("aim"), "a drag across a row scrolls: the selected row and its picture stay");
                RowTap(joyRow, new Vector2(40f, 30f), new Vector2(43f, 32f));
                Assert.That(p.Selected, Is.EqualTo("joystick"), "a tap on a row selects it");
                p.Select("aim");
                Assert.That(p.Selected == "aim" && UiLayout.IsVisible(p.Pane) && UiLayout.IsVisible(p.SubTabs), Is.True,
                    "CONTROLS: the preview picture and the IN-MATCH sub-tabs");
                Seg(p.Q("AimPrecision"), 2).EmitPressed();
                Assert.That(game.Settings["aim_precision"], Is.EqualTo(2L), "aim precision applies (an int setting)");
                Assert.That(p.PreviewText.Text, Does.Contain(SettingsPanel.PRECISION_NOTES[2]), "and explains itself under the picture");
                Assert.That(p.Info().Spot, Is.EqualTo("fire_r"));
                Assert.That(p.SaveLeft, Is.EqualTo(SettingsPanel.SAVE_DELAY_S), "a change starts the short save timer");
                Seg(p.Q("Toggle_reload_button"), 0).EmitPressed();
                Assert.That(p.Selected, Is.EqualTo("reload_button"), "a row's control selects the row");
                Assert.That(game.Settings["reload_button"], Is.EqualTo(false));
                Assert.That(p.Info().Spot, Is.EqualTo("reload"), "the picture rings its button");
                Assert.That(p.Info().Value, Is.EqualTo("OFF"), "the text follows the value");
                game.Settings["reload_button"] = true;
                var joy = p.Q("Toggle_dynamic_joystick");
                Assert.That(Seg(joy, 0).text == "DYNAMIC" && Seg(joy, 0).ButtonPressed, Is.True,
                    "MOVEMENT: the joystick reads DYNAMIC first, picked by default");
                Seg(joy, 1).EmitPressed();
                Assert.That(game.Settings["dynamic_joystick"], Is.EqualTo(false));
                Assert.That(p.PreviewText.Text, Does.Contain(SettingsPanel.JOYSTICK_NOTES[1]), "FIXED keeps the stick in its place");
                foreach (var r in SettingsPanel.VIBRATION_ROWS)
                    Assert.That(p.Q("Toggle_" + r.key), Is.Null, "the vibration row " + r.title + " is not on CONTROLS");
                foreach (var n in new[] { "CrosshairColor", "CrosshairSize", "CrosshairPreview" })
                    Assert.That(p.Q(n), Is.Null, "CONTROLS: no " + n);
                Assert.That(p.Q("AimPrecision") != null && p.Q("LeftFire") != null, Is.True, "CONTROLS: aim precision and the left fire button");
                // the other rows' controls (the port's own): each applies its setting, as the game keeps it
                Seg(p.Q("LeftFire"), 1).EmitPressed();
                Assert.That(game.Settings["left_fire"], Is.EqualTo(0L), "ALWAYS is the setting's 0 (LEFT_FIRE_VALUES)");
                Assert.That(p.Selected, Is.EqualTo("left_fire"));
                Assert.That(p.Info().Value, Is.EqualTo("ALWAYS"));
                Seg(p.Q("RunMode"), 1).EmitPressed();
                Assert.That(game.Settings["run_mode"], Is.EqualTo(1L));
                Assert.That(p.Info().Spot, Is.EqualTo("joystick"), "DRAG rings the stick");
                Seg(p.Q("Toggle_freelook_button"), 1).EmitPressed();
                Assert.That(game.Settings["freelook_button"], Is.EqualTo(true));
                Assert.That(p.Info().Spot, Is.EqualTo("freelook"), "the free look button on: the eye button ringed");
                foreach (var k in new[] { "hold_fire_scope", "switch_button", "reload_on_crosshair", "wall_quick" })
                {
                    Seg(p.Q("Toggle_" + k), 0).EmitPressed();
                    Assert.That(game.Settings[k], Is.EqualTo(false), k + " OFF");
                    Assert.That(p.Selected, Is.EqualTo(k), k + "'s row selected");
                    Assert.That(p.Info().Value, Is.EqualTo("OFF"), k + "'s value under the picture");
                }
                Assert.That(changes, Is.EqualTo(0), "CONTROLS' settings are read live");
                p.Process(SettingsPanel.SAVE_DELAY_S + 0.01);
                var saved = SavedSettings();
                Assert.That(saved["aim_precision"], Is.EqualTo(2L), "saved: aim precision");
                Assert.That(saved["left_fire"], Is.EqualTo(0L), "saved: the left fire button");
                Assert.That(saved["run_mode"], Is.EqualTo(1L), "saved: the run mode");
                Assert.That(saved["dynamic_joystick"], Is.EqualTo(false), "saved: the joystick");
                Assert.That(saved["freelook_button"], Is.EqualTo(true), "saved: the free look button");
                Assert.That(saved["reload_button"], Is.EqualTo(true), "saved: the reload button (set back above)");
                foreach (var k in new[] { "hold_fire_scope", "switch_button", "reload_on_crosshair", "wall_quick" })
                    Assert.That(saved[k], Is.EqualTo(false), "saved: " + k);
                // RESET on CONTROLS: its settings back, not VIBRATION's
                game.Settings["dynamic_joystick"] = false;
                game.Settings["left_fire"] = 0L;
                game.Settings["vibrate_damage"] = true;
                game.Settings["freelook_button"] = true;
                p.AskReset();
                Button(p.Question, "ConfirmOk").EmitPressed();
                Assert.That(game.Settings["dynamic_joystick"], Is.EqualTo(true), "RESET on CONTROLS: the joystick");
                Assert.That(game.Settings["aim_precision"], Is.EqualTo(0L), "aim precision");
                Assert.That(game.Settings["left_fire"], Is.EqualTo(1L), "left fire");
                Assert.That(game.Settings["freelook_button"], Is.EqualTo(false), "free look");
                Assert.That(game.Settings["vibrate_damage"], Is.EqualTo(true), "not VIBRATION's rows");
                foreach (var k in SettingsPanel.TAB_KEYS[2])
                    Assert.That(game.Settings[k], Is.EqualTo(GameState.DEFAULT_SETTINGS[k]), "RESET on CONTROLS: " + k);
                var aim = p.Q("AimPrecision");
                Assert.That(Seg(aim, 0).ButtonPressed && !Seg(aim, 2).ButtonPressed, Is.True, "the page shows the defaults again");
                Assert.That(audio.Played, Does.Contain(("ui_select", -6.0)), "a choice's tap");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        // ------------------------------------------------------------------ INFORMATION

        /// <summary>make_ui.gd's "information 1280x720" with the owner's decision of 4 Dec (settings_panel.gd 1.14): the
        /// section HITS first with its one row, Damage numbers, and a spacer (built as the page's other section, OFF / ON
        /// row and spacer: CROSSHAIR's, Gunshot alerts', the one before ENEMIES).</summary>
        static Dictionary<string, object> InformationTree()
        {
            var page = Golden.Obj(Copy(PageTree("information 1280x720")));
            var rows = Golden.List(Golden.Obj(Golden.List(Golden.Obj(page["scroll"])["children"])[0])["children"]);
            var names = new List<string>();
            foreach (var r in rows)
                names.Add(NameOf(Golden.Obj(r)));
            Assert.That(names, Is.EqualTo(new[] { "", "Row_dynamic_crosshair", "", "", "Row_gunshot_alerts", "Row_kill_badges" }), "the pin's INFORMATION");
            var section = Golden.Obj(Copy(rows[0]));
            SetText(section, "CROSSHAIR", "HITS");
            var row = Golden.Obj(Copy(rows[4]));
            Rename(row, "Row_gunshot_alerts", "Row_damage_numbers");
            Rename(row, "Toggle_gunshot_alerts", "Toggle_damage_numbers");
            SetText(row, "Gunshot alerts", "Damage numbers");
            var line = Golden.Obj(Copy(rows[4]));           // ENEMIES: Enemy outline first (this game's own, settings version 13)
            Rename(line, "Row_gunshot_alerts", "Row_enemy_outline");
            Rename(line, "Toggle_gunshot_alerts", "Toggle_enemy_outline");
            SetText(line, "Gunshot alerts", "Enemy outline");
            rows.Insert(4, line);
            rows.InsertRange(0, new[] { section, row, Copy(rows[2]) });
            // MESSAGES, the last section: this game's own (settings version 13)
            var messages = Golden.Obj(Copy(rows[0]));
            SetText(messages, "HITS", "MESSAGES");
            rows.Add(Copy(rows[2]));
            rows.Add(messages);
            var kept = rows.Find(r => NameOf(Golden.Obj(r)) == "Row_gunshot_alerts");
            foreach (var (key, title, first, second, pressed) in new[] { ("team_names", "Team-mate names", "HIDE", "SHOW", 1),
                ("auto_calls", "Auto calls", "OFF", "ON", 1), ("kill_feed_full", "Kill messages", "FULL", "SHORT", 0), ("scoreboard_hold", "Scoreboard", "TAP", "HOLD", 0) })
            {
                var own = Golden.Obj(Copy(kept));
                Rename(own, "Row_gunshot_alerts", "Row_" + key);
                Rename(own, "Toggle_gunshot_alerts", "Toggle_" + key);
                SetText(own, "Gunshot alerts", title);
                SetText(own, "OFF", first);
                SetText(own, "ON", second);
                SetPressed(own, "Toggle_" + key, pressed);
                rows.Add(own);
            }
            return page;
        }

        [Test]
        public void TheInformationPageIsGodots()
        {
            var p = Open();
            p.ShowTab(1);              // make_ui.gd's order: the panel opened, SENSITIVITY, CONTROLS, SOUND, then INFORMATION
            p.ShowTab(2);
            p.ShowTab(3);
            p.ShowTab(8);
            Assert.That(p.Selected, Is.EqualTo("damage_numbers"), "the first row selected: Damage numbers");
            p.Select("dynamic_crosshair");            // the golden's first row, selected as the page opened
            AssertPage(p, InformationTree(), "settings INFORMATION");
        }

        [Test]
        public void TheInformationRowsPicturesAreGodots() => AssertPreviews(8,
            "damage_numbers", "dynamic_crosshair", "enemy_outline", "gunshot_alerts", "kill_badges",
            "team_names", "auto_calls", "kill_feed_full", "scoreboard_hold");

        /// <summary>The owner's decision of 4 Dec: Damage numbers is INFORMATION's one OFF / ON row of hits (HITS, first),
        /// with its line for each value (settings_panel.gd 1.14's, word for word: the ON line names the numbers' colours, the fixed look's).</summary>
        [Test]
        public void DamageNumbersIsOneOnOffRow()
        {
            var p = Open();
            p.ShowTab(8);
            var row = p.PreviewRow("damage_numbers");
            Assert.That(row, Is.SameAs(p.Q("Row_damage_numbers")));
            var title = row.Query<Label>().ToList().Find(l => l.text == "Damage numbers");
            Assert.That(title, Is.Not.Null, "titled Damage numbers");
            var t = p.Q("Toggle_damage_numbers");
            Assert.That(t.parent.parent, Is.SameAs(row), "its OFF / ON in the row");
            Assert.That(t.childCount, Is.EqualTo(2));
            Assert.That(Seg(t, 0).text == "OFF" && Seg(t, 1).text == "ON", Is.True);
            Assert.That(Seg(t, 1).ButtonPressed && !Seg(t, 0).ButtonPressed, Is.True, "ON by default");
            foreach (bool on in new[] { true, false })
            {
                game.Settings["damage_numbers"] = on;
                p.Select("damage_numbers");
                var inf = p.Info();
                string what = "damage_numbers = " + on;
                Assert.That(inf.Spot, Is.EqualTo("center"), what + ": the crosshair ringed");
                Assert.That(inf.Value, Is.EqualTo(on ? "ON" : "OFF"), what);
                Assert.That(inf.Text, Is.EqualTo(on
                    ? "The damage you deal rises in numbers from where you hit: yellow for the body, red and larger for the head"
                    : "No damage numbers"), what);
                Assert.That(p.PreviewText.Text, Is.EqualTo(MARKED + inf.Value + "[/color]  " + inf.Text), what + ": the text under the picture");
            }
        }

        /// <summary>The crosshair's row shows today's crosshair, large in the middle of an empty hall: the one of the gun in hand,
        /// opened for DYNAMIC. Nothing else is drawn over it, and without its painter (a scene without a HUD) the hall is there.</summary>
        [Test]
        public void TheCrosshairsPictureIsTheOneOfTheGunInHand()
        {
            var (paint, layout) = (SettingsPanel.PaintCross, SettingsPanel.DrawLayout);
            var asked = new List<(Vector2 at, double u, string gun, bool widens)>();
            try
            {
                SettingsPanel.PaintCross = (ci, at, u, gun, widens) => asked.Add((at, u, gun, widens));
                SettingsPanel.DrawLayout = (ci, r) => Assert.Fail("no buttons round the crosshair");
                var p = Open();
                p.ShowTab(8);
                p.Select("dynamic_crosshair");
                foreach ((string gun, bool widens) in new[] { ("ar", true), ("sg", true), ("sg", false) })
                {
                    game.Settings["last_pick"] = gun;
                    game.Settings["dynamic_crosshair"] = widens;
                    asked.Clear();
                    var rec = new RecordingCanvas(new HalfWidths()) { Size = new Vector2(378f, 306f) };
                    p.DrawPreview(rec);
                    Assert.That(asked, Has.Count.EqualTo(1), gun);
                    Assert.That((asked[0].gun, asked[0].widens), Is.EqualTo((gun, widens)));
                    Assert.That(asked[0].at.x, Is.EqualTo(189f).Within(0.01f), "the middle of the picture");
                    Assert.That(asked[0].u, Is.GreaterThan(400.0), "larger than on a screen of the picture's size");
                    Assert.That(rec.Calls.TrueForAll(c => c.Op == "draw_rect"), Is.True, "the plate and the hall");
                }
                SettingsPanel.PaintCross = null;
                Assert.DoesNotThrow(() => p.DrawPreview(new RecordingCanvas(new HalfWidths()) { Size = new Vector2(378f, 306f) }));
            }
            finally
            {
                (SettingsPanel.PaintCross, SettingsPanel.DrawLayout) = (paint, layout);
            }
        }

        /// <summary>The outline's row shows a man in sight: with the line round him while it is ON, the same man without it while it is OFF.</summary>
        [Test]
        public void TheOutlinesPictureIsAManWithTheLineOnlyWhenItIsOn()
        {
            var p = Open();
            p.ShowTab(8);
            p.Select("enemy_outline");
            var men = new List<int>();
            foreach (bool on in new[] { true, false })
            {
                Seg(p.Q("Toggle_enemy_outline"), on ? 1 : 0).EmitPressed();
                var rec = new RecordingCanvas(new HalfWidths()) { Size = new Vector2(378f, 306f) };
                p.DrawPreview(rec);
                int line = rec.Calls.FindAll(c => c.Op != "draw_arc" && c["color"].Equals(SettingsPanel.MAN_LINE)).Count;
                Assert.That(line > 0, Is.EqualTo(on), on ? "the line round him" : "no line");
                men.Add(rec.Calls.Count - line);
            }
            Assert.That(men[0], Is.EqualTo(men[1]), "the same man");
        }

        /// <summary>The preview's picture is the player's own screen, 16 : 9, with the HUD as they have it; the row's button is ringed
        /// where their layout has it, also after they moved it; a row that turns the view draws a drag; no words on any.</summary>
        [Test]
        public void ThePictureIsThePlayersScreenWithTheRowsButtonRinged()
        {
            var layout = SettingsPanel.DrawLayout;
            var screens = new List<Rect>();
            try
            {
                SettingsPanel.DrawLayout = (ci, r) => screens.Add(r);
                var p = Open();
                foreach (int tab in SettingsPanel.PREVIEW_TABS)
                {
                    p.ShowTab(tab);
                    var pane = new Vector2(p.Pane.style.width.value.value, p.Pane.style.height.value.value);
                    foreach (string row in new List<string>(p.PreviewRows))
                    {
                        p.Select(row);
                        string what = SettingsPanel.TABS[tab] + " " + row, spot = p.Info().Spot;
                        screens.Clear();
                        var rec = new RecordingCanvas(new HalfWidths()) { Size = pane };
                        p.DrawPreview(rec);
                        Assert.That(rec.Calls.Exists(c => c.Op == "draw_string"), Is.False, what + ": no words on the picture");
                        Assert.That(p.PreviewText.Text, Is.Not.Empty, what + ": the line under it");
                        if (p.Info().Cross.HasValue || p.Info().Line.HasValue)
                            continue;
                        Assert.That(screens, Has.Count.EqualTo(1), what);
                        Assert.That(screens[0].width / screens[0].height, Is.EqualTo(16f / 9f).Within(0.01f), what + ": a phone's screen");
                        if (spot == "swipe")
                            continue;
                        var ring = rec.Calls.FindAll(c => c.Op == "draw_arc");
                        Assert.That(ring, Has.Count.EqualTo(18), what + ": its ring");
                        Assert.That(screens[0].Contains(SettingsPanel.SpotOn(screens[0], spot).at), Is.True, what + ": on the screen");
                    }
                }
                var screen = new Rect(4f, 4f, 1280f, 720f);
                Vector2 before = SettingsPanel.SpotOn(screen, "reload").at;
                GDict moved = HudLayout.Current(game.HudLayout);
                HudLayout.Place((GDict)moved["reload"], new GVec2(before.x - 4f - 200f, before.y - 4f), new GVec2(1280f, 720f));
                game.SaveHudLayout(HudLayout.ToSave(moved));
                Assert.That(SettingsPanel.SpotOn(screen, "reload").at.x, Is.EqualTo(before.x - 200f).Within(1f), "where the player put it");
            }
            finally
            {
                SettingsPanel.DrawLayout = layout;
            }
        }

        /// <summary>Every page at the phones' widths, in the lobby and in a match: the letters of a switch are 20 and each word is
        /// whole, no title reaches its switch, no line is cut, and nothing stands beyond its row.</summary>
        [TestCase(1280, 720), TestCase(1600, 720), TestCase(1606, 720)]
        public void EveryWordIsWholeAtEveryWidth(int w, int h)
        {
            var wrong = new List<string>();
            foreach (bool inMatch in new[] { false, true })
            {
                using var window = new GodotWindow(fonts, w, h);
                var root = new VisualElement { name = inMatch ? "Match" : "Lobby" };
                var p = new SettingsPanel { EditHud = () => { } };
                p.Ready(new Vector2(w, h), inMatch);
                root.Add(p);
                window.Show(root);
                foreach (var entry in SettingsPanel.MENU)
                    foreach (int tab in entry.pages)
                    {
                        if (inMatch && SettingsPanel.LOBBY_ONLY.Contains(SettingsPanel.TABS[tab]))
                            continue;
                        p.ShowTab(tab);
                        window.LayOut();
                        string page = (inMatch ? "match " : "lobby ") + SettingsPanel.TABS[tab] + ": ";
                        foreach (var b in p.Body.Query<UiButton>().ToList())
                        {
                            if (b.ButtonGroup == null || string.IsNullOrEmpty(b.text))
                                continue;
                            float words = b.MeasureTextSize(b.text, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined).x;
                            if (b.resolvedStyle.fontSize < 18f)
                                wrong.Add(page + b.text + " in letters of " + b.resolvedStyle.fontSize);
                            if (words > b.contentRect.width + 0.5f)
                                wrong.Add(page + b.text + ": " + words + " wide in " + b.contentRect.width);
                        }
                        foreach (var l in p.Body.Query<Label>().ToList())
                        {
                            if (string.IsNullOrEmpty(l.text) || !l.visible || l.resolvedStyle.display == DisplayStyle.None)
                                continue;
                            bool wraps = l.resolvedStyle.whiteSpace == WhiteSpace.Normal;
                            Vector2 need = l.MeasureTextSize(l.text, l.contentRect.width, wraps ? VisualElement.MeasureMode.Exactly : VisualElement.MeasureMode.Undefined,
                                0f, VisualElement.MeasureMode.Undefined);
                            if (!wraps && need.x > l.contentRect.width + 0.5f || need.y > l.contentRect.height + 1f)
                                wrong.Add(page + "\"" + l.text + "\" needs " + need + " in " + l.contentRect.size);
                            if (l.worldBound.xMax > p.Body.worldBound.xMax + 0.5f)
                                wrong.Add(page + "\"" + l.text + "\" runs off its page");
                        }
                        foreach (var row in p.Body.Children())
                        {
                            if (!(row is UiPanel) || row.childCount == 0 || row[0].childCount < 2)
                                continue;
                            VisualElement title = row[0][0], control = row[0][1];
                            float end = 0f;
                            foreach (var l in title.Children())
                                end = Mathf.Max(end, l.worldBound.xMax);
                            if (end > control.worldBound.xMin + 0.5f)
                                wrong.Add(page + ((Label)title[0]).text + " reaches its switch by " + (end - control.worldBound.xMin));
                            if (control.worldBound.xMax > row.worldBound.xMax + 0.5f)
                                wrong.Add(page + ((Label)title[0]).text + "'s switch stands " + (control.worldBound.xMax - row.worldBound.xMax) + " beyond its row");
                        }
                        if (tab == 0 && inMatch)
                        {
                            float over = p.Body.worldBound.yMax - p.Scroll.worldBound.yMax;
                            if (over > 0.5f)
                                wrong.Add(page + over + " px of it stand below the page");
                        }
                    }
            }
            Assert.That(wrong, Is.Empty, w + " x " + h + "\n" + string.Join("\n", wrong));
        }

        /// <summary>INFORMATION's rows apply at once, select their rows and explain themselves; no row of the removed
        /// hit settings (the look is fixed); the page's changes are saved a moment later; RESET puts back its four and
        /// leaves the removed settings as they are.</summary>
        [Test]
        public void InformationAppliesAndExplainsItself()
        {
            var p = Open();
            p.ShowTab(8);
            Assert.That(UiLayout.IsVisible(p.Pane) && UiLayout.IsVisible(p.SubTabs) && UiLayout.IsVisible(p.ResetButton), Is.True,
                "INFORMATION: the preview picture, the IN-MATCH sub-tabs, RESET");
            Assert.That(p.Hint.text, Is.Empty, "no hint");
            Assert.That(p.PreviewRows, Is.EqualTo(new[] { "damage_numbers", "dynamic_crosshair", "enemy_outline", "gunshot_alerts", "kill_badges",
                "team_names", "auto_calls", "kill_feed_full", "scoreboard_hold" }));
            Seg(p.Q("Toggle_damage_numbers"), 0).EmitPressed();
            Assert.That(game.Settings["damage_numbers"], Is.EqualTo(false), "Damage numbers OFF");
            Assert.That(p.Info().Value, Is.EqualTo("OFF"));
            Assert.That(p.PreviewText.Text, Does.EndWith("No damage numbers"));
            var cross = p.Q("Toggle_dynamic_crosshair");
            Assert.That(Seg(cross, 0).text == "DYNAMIC" && Seg(cross, 1).text == "FIXED" && Seg(cross, 0).ButtonPressed, Is.True,
                "the crosshair: DYNAMIC first, picked by default");
            Seg(cross, 1).EmitPressed();
            Assert.That(game.Settings["dynamic_crosshair"], Is.EqualTo(false), "FIXED");
            Assert.That(p.Selected, Is.EqualTo("dynamic_crosshair"), "a row's control selects the row");
            Assert.That(p.PreviewText.Text, Is.EqualTo(MARKED + "FIXED[/color]  Keeps one size"));
            foreach (var k in new[] { "enemy_outline", "gunshot_alerts", "kill_badges" })
            {
                Seg(p.Q("Toggle_" + k), 0).EmitPressed();
                Assert.That(game.Settings[k], Is.EqualTo(false), k + " OFF");
                Assert.That(p.Selected, Is.EqualTo(k), k + "'s row selected");
                Assert.That(p.Info().Value, Is.EqualTo("OFF"), k + "'s value under the picture");
            }
            foreach (var (k, second, value, word) in new[] { ("team_names", 0, false, "HIDE"), ("auto_calls", 0, false, "OFF"), ("kill_feed_full", 1, false, "SHORT"), ("scoreboard_hold", 1, true, "HOLD") })
            {
                Seg(p.Q("Toggle_" + k), second).EmitPressed();
                Assert.That(game.Settings[k], Is.EqualTo(value), k + " " + word);
                Assert.That((p.Selected, p.Info().Value), Is.EqualTo((k, word)), word + " under the picture");
            }
            foreach (var k in REMOVED_V12)
                foreach (var prefix in new[] { "Row_", "Toggle_", "Colors_", "Choice_" })
                    Assert.That(p.Q(prefix + k), Is.Null, "the fixed hit look: no " + prefix + k);
            Assert.That(changes, Is.EqualTo(0), "INFORMATION's settings are read live");
            Assert.That(audio.Played, Has.No.Member(("hit_head", -4.0)), "no hit sound to try");
            Assert.That(p.SaveLeft, Is.EqualTo(SettingsPanel.SAVE_DELAY_S));
            p.Process(SettingsPanel.SAVE_DELAY_S + 0.01);
            var saved = SavedSettings();
            foreach (var k in SettingsPanel.TAB_KEYS[8])
                Assert.That(saved[k], Is.EqualTo(k == "scoreboard_hold"), "saved: " + k);
            // RESET on INFORMATION: its own back, not the removed settings a 1.13 file still has
            game.Settings["hit_marker"] = false;
            game.Settings["outline_color"] = 3L;
            p.AskReset();
            Button(p.Question, "ConfirmOk").EmitPressed();
            foreach (var k in SettingsPanel.TAB_KEYS[8])
                Assert.That(game.Settings[k], Is.EqualTo(GameState.DEFAULT_SETTINGS[k]), "RESET on INFORMATION: " + k);
            Assert.That(game.Settings["hit_marker"], Is.EqualTo(false), "RESET leaves the removed settings alone");
            Assert.That(game.Settings["outline_color"], Is.EqualTo(3L));
            Assert.That(Seg(p.Q("Toggle_damage_numbers"), 1).ButtonPressed, Is.True, "the page shows the defaults again");
        }

        /// <summary>The owner's decision of 4 Dec: a settings file of 1.13 (v11) with its hit settings turned from their
        /// defaults (hit_feedback_unit.gd 1.14's file) still loads: read (not kept read-only, no line for the error the
        /// UI shows, no error or warning logged), its Damage numbers OFF shown on INFORMATION, every page opening over
        /// it; what the panel saves keeps the removed settings as the file had them.</summary>
        [Test]
        public void ASettingsFileWithTheOldHitSettingsStillLoads()
        {
            var v11 = new GDict();
            foreach (var pair in GameState.DEFAULT_SETTINGS)
                v11[pair.Key] = pair.Value;
            v11["settings_version"] = 11L;
            var old = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                { "hit_ring", true }, { "outline_color", 3L }, { "hit_marker", false }, { "headshot_color", 2L }, { "damage_style", 1L },
                { "hit_sound", false }, { "damage_direction", false }, { "enemy_outline", false }, { "damage_numbers", false },
            };
            foreach (var pair in old)
                v11[pair.Key] = pair.Value;
            Assert.That(GameState.WriteJson(files, GameState.SETTINGS_PATH, v11), Is.True);
            int logged = log.Lines.Count;
            var loaded = SavedSettings();
            Assert.That(game.Unreadable, Is.Empty, "no save the game could not read");
            for (int i = logged; i < log.Lines.Count; i++)
                Assert.That(log.Lines[i].StartsWith("ERROR", StringComparison.Ordinal) || log.Lines[i].StartsWith("WARNING", StringComparison.Ordinal),
                    Is.False, "loading logged no error: " + log.Lines[i]);
            Assert.That(loaded["damage_numbers"], Is.EqualTo(false), "its Damage numbers OFF kept");
            foreach (var pair in loaded)
                game.Settings[pair.Key] = pair.Value;
            var p = Open();
            for (int i = 0; i < SettingsPanel.TABS.Count; i++)
            {
                p.ShowTab(i);
                Assert.That(p.Current, Is.EqualTo(i), "page " + SettingsPanel.TABS[i] + " opens");
            }
            p.ShowTab(8);
            Assert.That(Seg(p.Q("Toggle_damage_numbers"), 0).ButtonPressed, Is.True, "INFORMATION shows Damage numbers OFF");
            Seg(p.Q("Toggle_kill_badges"), 0).EmitPressed();
            p.Process(SettingsPanel.SAVE_DELAY_S + 0.01);
            var saved = SavedSettings();
            Assert.That(saved["kill_badges"], Is.EqualTo(false), "the change saved");
            // The file the panel wrote, read as it is (the settings read back hold every key of the defaults whatever the
            // file has): settings v11 (GameState.SETTINGS_VERSION) still knows the removed settings, so the file keeps each
            // as the old file had it; the data lane's v12 drops them all (game.gd 1.14 _migrate_settings erases REMOVED_V12).
            var file = CarryOver.ReadJson(files, clock, log, GameState.SETTINGS_PATH, out bool unreadable, out string readFrom);
            Assert.That(!unreadable && readFrom == GameState.SETTINGS_PATH, Is.True, "the panel's settings file reads");
            int version = GameState.SETTINGS_VERSION;       // (a variable: neither branch is dead code to the compiler)
            int removed = 0;
            foreach (var pair in old)
            {
                if (Array.IndexOf(REMOVED_V12, pair.Key) < 0)
                    continue;
                removed++;
                if (version < 12)
                {
                    Assert.That(file.Has(pair.Key), Is.True, "settings v11: the file keeps " + pair.Key);
                    Assert.That(file[pair.Key], Is.EqualTo(pair.Value), "the panel leaves " + pair.Key + " as the file had it");
                    Assert.That(saved[pair.Key], Is.EqualTo(pair.Value), pair.Key + " read back as the file had it");
                }
                else
                {
                    Assert.That(file.Has(pair.Key) || saved.Has(pair.Key), Is.False, "settings v12 drops " + pair.Key);
                }
            }
            Assert.That(removed, Is.EqualTo(old.Count - 2), "the file's hit settings but damage_numbers and the enemy outline's switch are removed ones");
            Assert.That(saved["enemy_outline"], Is.EqualTo(false), "the old choice of ENEMY OUTLINE counts");
        }

        // ------------------------------------------------------------------ SOUND

        [Test]
        public void TheSoundPageIsGodots()
        {
            var p = Open();
            p.ShowTab(1);              // make_ui.gd's order: the panel opened, SENSITIVITY, CONTROLS, then SOUND
            p.ShowTab(2);
            p.ShowTab(3);
            Assert.That(p.Q("MicTalk"), Is.Not.Null, "MIC TEST's speaking indicator (new in Unity: TalkIndicatorTests)");
            LeaveOutNewInUnityParts(p);
            AssertPage(p, PageTree("sound 1280x720"), "settings SOUND");
        }

        /// <summary>[sp-voice] The parts new in Unity inside Godot's rows, each marked MyReports.NEW_IN_UNITY (MIC TEST's
        /// speaking indicator: TalkIndicatorTests), taken out of the page so that its rows can be held to Godot's.</summary>
        static void LeaveOutNewInUnityParts(SettingsPanel p)
        {
            foreach (var e in p.Scroll.Query<VisualElement>().Where(x => x != p.Scroll && UiLayout.HasMeta(x, MyReports.NEW_IN_UNITY)).ToList())
                e.RemoveFromHierarchy();
        }

        /// <summary>SOUND's rows: music, sound effects and the voice 0-100 in steps of 5 (a drag on the slider in
        /// ones), push to talk; each change applies at once and is saved a moment later; RESET puts the page back.</summary>
        [Test]
        public void SoundChangesTheChannelsAndPushToTalk()
        {
            var p = Open();
            p.ShowTab(3);
            Assert.That(p.Hint.text, Is.EqualTo(SettingsPanel.SOUND_HINT));
            Assert.That(UiLayout.IsVisible(p.ResetButton), Is.True, "RESET");
            Assert.That(UiLayout.IsVisible(p.Pane) || UiLayout.IsVisible(p.SubTabs), Is.False, "SOUND: no picture, no sub-tabs");
            Assert.That(p.Current, Is.EqualTo(3));
            Assert.That(UiLayout.GetMeta(p.MenuButtons[2], "on"), Is.EqualTo(true), "the column's SOUND open");
            foreach (var k in new[] { "vol_music", "vol_sfx", "vol_voice" })
            {
                var st = p.Q("Stepper_" + k);
                var slider = (UiSlider)UiLayout.GetMeta(st, "slider");
                Assert.That(slider.MinValue == 0.0 && slider.MaxValue == 100.0, Is.True, k + ": 0-100");
                Assert.That(slider.Value, Is.EqualTo((double)GV.Int(GameState.DEFAULT_SETTINGS[k])), k + ": the setting");
                Assert.That(((Label)st[0]).text, Is.EqualTo(GV.Int(GameState.DEFAULT_SETTINGS[k]).ToString(CultureInfo.InvariantCulture)));
                long was = GV.Int(game.Settings[k]);
                ((UiButton)st[3]).EmitPressed();
                Assert.That(game.Settings[k], Is.EqualTo(Math.Min(was + 5, 100L)), k + ": + is a step of 5 (an int setting)");
                ((UiButton)st[1]).EmitPressed();
                ((UiButton)st[1]).EmitPressed();
                Assert.That(game.Settings[k], Is.EqualTo(was - 5), k + ": - steps back");
                Assert.That(((Label)st[0]).text, Is.EqualTo((was - 5).ToString(CultureInfo.InvariantCulture)), k + ": the row shows the number");
                Assert.That(p.SaveLeft, Is.EqualTo(SettingsPanel.SAVE_DELAY_S), "a change starts the short save timer");
            }
            var music = p.Q("Stepper_vol_music");
            var ms = (UiSlider)UiLayout.GetMeta(music, "slider");
            ms.Value = 3;
            Assert.That(game.Settings["vol_music"], Is.EqualTo(3L), "a drag on the slider moves in ones");
            ((UiButton)music[1]).EmitPressed();
            Assert.That(game.Settings["vol_music"], Is.EqualTo(0L), "- stops at 0 (a channel muted)");
            ((UiButton)music[1]).EmitPressed();
            Assert.That(game.Settings["vol_music"], Is.EqualTo(0L));
            ms.Value = 98;
            ((UiButton)music[3]).EmitPressed();
            Assert.That(game.Settings["vol_music"], Is.EqualTo(100L), "+ stops at 100");
            var ptt = p.Q("Toggle_push_to_talk");
            Assert.That(Seg(ptt, 0).ButtonPressed && !Seg(ptt, 1).ButtonPressed, Is.True, "push to talk: OFF by default");
            Seg(ptt, 1).EmitPressed();
            Assert.That(game.Settings["push_to_talk"], Is.EqualTo(true));
            Assert.That(changes, Is.EqualTo(0), "the volumes and push to talk are read live");
            Assert.That(audio.Played, Does.Contain(("ui_click", -8.0)), "a step's tap");
            p.Process(SettingsPanel.SAVE_DELAY_S + 0.01);
            var saved = SavedSettings();
            Assert.That(saved["vol_music"], Is.EqualTo(100L), "saved: music");
            Assert.That(saved["vol_sfx"], Is.EqualTo(GV.Int(GameState.DEFAULT_SETTINGS["vol_sfx"]) - 5), "saved: sound effects");
            Assert.That(saved["vol_voice"], Is.EqualTo(GV.Int(GameState.DEFAULT_SETTINGS["vol_voice"]) - 5), "saved: the voice");
            Assert.That(saved["push_to_talk"], Is.EqualTo(true), "saved: push to talk");
            p.AskReset();
            Button(p.Question, "ConfirmOk").EmitPressed();
            foreach (var k in SettingsPanel.TAB_KEYS[3])
                Assert.That(game.Settings[k], Is.EqualTo(GameState.DEFAULT_SETTINGS[k]), "RESET on SOUND: " + k);
            Assert.That(((Label)p.Q("Stepper_vol_music")[0]).text, Is.EqualTo(GV.Int(GameState.DEFAULT_SETTINGS["vol_music"]).ToString(CultureInfo.InvariantCulture)),
                "the page shows the defaults again");
        }

        /// <summary>voice_buttons.gd's MIC TEST on SOUND: START asks for the microphone and loops the voice back here
        /// (STOP ends it), a refused microphone says so under the meter, and leaving the page, building it again or
        /// closing the panel ends the test. Without the app's NetVoice START does nothing.</summary>
        [Test]
        public void TheMicTestLoopsTheVoiceBackUntilThePageGoes()
        {
            var hubWas = NetVoice.Hub;
            bool toneWas = NetVoice.ToneSource;
            try
            {
                NetVoice.ToneSource = false;
                var hub = new NetVoice(game, null, clock, log, null);
                NetVoice.Hub = hub;
                var p = Open();
                p.ShowTab(3);
                Assert.That(p.MicLevel, Is.SameAs(p.Q("MicLevel")), "the meter");
                var b = Button(p, "MicTestButton");
                Assert.That(b.text, Is.EqualTo("START"));
                b.EmitPressed();
                Assert.That(hub.TestLoop, Is.True, "START: the microphone (allowed off Android) loops back here");
                Assert.That(b.text, Is.EqualTo("STOP"));
                b.EmitPressed();
                Assert.That(hub.TestLoop, Is.False, "STOP ends it");
                Assert.That(b.text, Is.EqualTo("START"));
                Assert.That(p.MicNote, Is.Empty, "no note: the microphone is allowed");
                b.EmitPressed();
                Assert.That(hub.TestLoop, Is.True);
                p.ShowTab(0);
                Assert.That(hub.TestLoop, Is.False, "leaving the page ends the test");
                Assert.That(p.MicLevel, Is.Null);
                p.ShowTab(3);
                Button(p, "MicTestButton").EmitPressed();
                Assert.That(hub.TestLoop, Is.True);
                p.AskReset();
                Button(p.Question, "ConfirmOk").EmitPressed();
                Assert.That(hub.TestLoop, Is.False, "RESET builds the page again: its meter goes, and the test with it");
                Assert.That(Button(p, "MicTestButton").text, Is.EqualTo("START"));
                Button(p, "MicTestButton").EmitPressed();
                Assert.That(hub.TestLoop, Is.True);
                p.ClosePanel();
                Assert.That(hub.TestLoop, Is.False, "closing the panel ends the test");
                // Android without the microphone's permission: START asks, the test does not start, the meter says so
                hub.OnAndroid = true;
                hub.OsGranted = () => false;
                hub.OsRequest = () => false;
                var q = Open();
                q.ShowTab(3);
                Button(q, "MicTestButton").EmitPressed();
                Assert.That(hub.TestLoop, Is.False, "no microphone: no test");
                Assert.That(hub.PermState, Is.EqualTo(NetVoice.PERM_WAITING), "the system was asked");
                Assert.That(q.MicNote, Is.EqualTo("ALLOW THE MICROPHONE FIRST"));
                Assert.That(Button(q, "MicTestButton").text, Is.EqualTo("START"));
                // no NetVoice (the app's Net step makes it): nothing happens
                NetVoice.Hub = null;
                var r = Open();
                r.ShowTab(3);
                Button(r, "MicTestButton").EmitPressed();
                Assert.That(Button(r, "MicTestButton").text, Is.EqualTo("START"));
                r.ShowTab(0);
            }
            finally
            {
                NetVoice.Hub = hubWas;
                NetVoice.ToneSource = toneWas;
            }
        }

        /// <summary>The MIC TEST's hidden switch (voice_buttons.gd): START held TONE_HOLD_MS swaps the microphone for
        /// the test tone and back and says so under the meter; a shorter press switches nothing. Real presses in the
        /// middle of the button on a laid-out live panel, a finger's and the mouse's: Godot 4.7.2 ends a press with
        /// `pressed`, then `button_up` (measured headless: button_down, pressed, button_up for both), so a long press let
        /// go on the button is a press of START (or STOP) first, then the switch; on Android without the microphone the
        /// long press asks for it, as on the Godot phone.</summary>
        [TestCase(true)]
        [TestCase(false)]
        public void HoldingStartSwitchesTheTestTone(bool touch)
        {
            var hubWas = NetVoice.Hub;
            bool toneWas = NetVoice.ToneSource;
            var host = new GameObject("SettingsHost");
            try
            {
                NetVoice.ToneSource = false;
                var hub = new NetVoice(game, null, clock, log, null);
                NetVoice.Hub = hub;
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
                p.ShowTab(3);
                var b = Button(p, "MicTestButton");
                void Hold(long ms)            // down in the middle of the button, held `ms`, up there
                {
                    ScreenTree.LayOut(p);
                    Press.TapOn(b, touch, () => clock.Ms += ms);
                }
                Hold(SettingsPanel.TONE_HOLD_MS);
                Assert.That(hub.TestLoop, Is.True, "held 3 s and let go on START: the press first, the test runs");
                Assert.That(b.text, Is.EqualTo("STOP"));
                Assert.That(NetVoice.ToneSource, Is.True, "then button_up's switch: the test tone instead of the microphone");
                Assert.That(p.MicNote, Is.EqualTo("TEST TONE ON"), "the meter's note (drawn once the test stops)");
                Hold(SettingsPanel.TONE_HOLD_MS + 500);
                Assert.That(hub.TestLoop, Is.False, "held on STOP: the test stops");
                Assert.That(b.text, Is.EqualTo("START"));
                Assert.That(NetVoice.ToneSource, Is.False, "and the microphone is back");
                Assert.That(p.MicNote, Is.EqualTo("TEST TONE OFF"));
                Hold(SettingsPanel.TONE_HOLD_MS - 1);
                Assert.That(hub.TestLoop, Is.True, "a shorter press is START");
                Assert.That(b.text, Is.EqualTo("STOP"));
                Assert.That(NetVoice.ToneSource, Is.False, "and switches nothing");
                Assert.That(p.MicNote, Is.EqualTo("TEST TONE OFF"));
                Hold(0);
                Assert.That(hub.TestLoop, Is.False, "a tap on STOP ends the test");
                Assert.That(b.text, Is.EqualTo("START"));
                // Android without the microphone's permission: the long press asks for it (START), then switches
                hub.OnAndroid = true;
                hub.OsGranted = () => false;
                hub.OsRequest = () => false;
                Hold(SettingsPanel.TONE_HOLD_MS);
                Assert.That(hub.PermState, Is.EqualTo(NetVoice.PERM_WAITING), "START asked the system for the microphone");
                Assert.That(hub.TestLoop, Is.False, "no microphone yet: no test");
                Assert.That(b.text, Is.EqualTo("START"));
                Assert.That(NetVoice.ToneSource, Is.True, "then the switch: the test tone");
                Assert.That(p.MicNote, Is.EqualTo("TEST TONE ON"), "the switch's note over START's ALLOW THE MICROPHONE FIRST");
                p.ShowTab(0);
                Assert.That(hub.TestLoop, Is.False);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
                NetVoice.Hub = hubWas;
                NetVoice.ToneSource = toneWas;
            }
        }

        /// <summary>Text measured as the tests choose (the meter's notes): half the font size a character.</summary>
        sealed class HalfWidths : ITextMetrics
        {
            public float StringWidth(string fontKind, string text, int fontSize) => text.Length * fontSize * 0.5f;
            public float Ascent(string fontKind, int fontSize) => fontSize * 0.75f;
            public float Descent(string fontKind, int fontSize) => fontSize * 0.25f;
        }

        /// <summary>LevelMeter._draw: the dark plate, the level green to yellow while the test runs (NetVoice.level,
        /// full at 0.25), the open microphone's gate as a line, and the note or NO MIC INPUT under the meter.</summary>
        [Test]
        public void TheMicMeterDrawsTheLevelTheGateAndItsNote()
        {
            var size = new Vector2(150f, 18f);
            List<CanvasCall> Draw(NetVoice hub, string note)
            {
                var rec = new RecordingCanvas(new HalfWidths()) { Size = size };
                SettingsPanel.DrawMicLevel(rec, hub, note);
                return rec.Calls;
            }
            float gate = (float)(0.02 / 0.25 * (150.0 - 4.0) + 2.0);
            void AssertMeter(List<CanvasCall> calls, double k, string what)
            {
                Assert.That(calls[0].Op, Is.EqualTo("draw_rect"), what);
                Assert.That(calls[0]["rect"], Is.EqualTo(new Rect(Vector2.zero, size)), what + ": the plate");
                Assert.That(calls[0]["color"], Is.EqualTo(new Color(0f, 0f, 0f, 0.5f)), what);
                Assert.That(calls[1].Op, Is.EqualTo("draw_rect"), what);
                Assert.That(calls[1]["rect"], Is.EqualTo(new Rect(2f, 2f, (float)(146.0 * k), 14f)), what + ": the level");
                Assert.That(calls[1]["color"], Is.EqualTo(UiColor.Lerp(SettingsPanel.METER_LOW, UiKit.ACCENT, (float)k)), what + ": its colour");
                Assert.That(calls[2].Op, Is.EqualTo("draw_line"), what);
                Assert.That(calls[2]["from"], Is.EqualTo(new Vector2(gate, 0f)), what + ": the gate");
                Assert.That(calls[2]["to"], Is.EqualTo(new Vector2(gate, 18f)), what);
                Assert.That(calls[2]["color"], Is.EqualTo(new Color(1f, 1f, 1f, 0.6f)), what);
                Assert.That(calls[2]["width"], Is.EqualTo(1.5f), what);
            }
            void AssertNote(List<CanvasCall> calls, string text, string what)
            {
                Assert.That(calls.Count, Is.EqualTo(5), what + ": the meter, then the note's outline and text");
                Assert.That(calls[3].Op, Is.EqualTo("draw_string_outline"), what);
                Assert.That(calls[4].Op, Is.EqualTo("draw_string"), what);
                Assert.That(calls[4]["text"], Is.EqualTo(text), what);
                Assert.That(calls[4]["font_size"], Is.EqualTo(17), what);
                Assert.That(calls[4]["modulate"], Is.EqualTo(UiKit.BAD), what + ": in the error colour");
                Assert.That(calls[4]["pos"], Is.EqualTo(new Vector2(0f, 18f + 12f + 17f * (0.75f - 0.25f) * 0.5f)), what + ": left, under the meter");
                Assert.That(calls[3]["size"], Is.EqualTo(2), what + ": outlined");
            }
            var none = Draw(null, "");
            Assert.That(none.Count, Is.EqualTo(3), "no NetVoice: the empty meter");
            AssertMeter(none, 0.0, "no NetVoice");
            var hub = new NetVoice(game, null, clock, log, null);
            AssertMeter(Draw(hub, ""), 0.0, "the test off: no level");
            hub.Level = 0.5;
            AssertMeter(Draw(hub, ""), 0.0, "the test off: no level, whatever the microphone hears");
            hub.TestLoop = true;
            hub.Level = 0.125;
            var half = Draw(hub, "");
            Assert.That(half.Count, Is.EqualTo(3));
            AssertMeter(half, 0.5, "half the full level");
            hub.Level = 0.9;
            var full = Draw(hub, "ALLOW THE MICROPHONE FIRST");
            AssertMeter(full, 1.0, "full at 0.25 and over");
            Assert.That(full.Count, Is.EqualTo(3), "the note waits while the test runs");
            hub.NoInput = true;
            var silent = Draw(hub, "");
            AssertMeter(silent, 1.0, "no input");
            AssertNote(silent, NetVoice.NO_INPUT_NOTE, "the microphone gives nothing");
            hub.TestLoop = false;
            var refused = Draw(hub, "ALLOW THE MICROPHONE FIRST");
            AssertMeter(refused, 0.0, "refused");
            AssertNote(refused, "ALLOW THE MICROPHONE FIRST", "the note while the test is off");
        }

        // ------------------------------------------------------------------ ONLINE

        /// <summary>settings_online.gd's page top to bottom (build; typed from the .gd: the pin's golden has no ONLINE
        /// tree): a section's title (key null), or a row's title, setting, choices left to right, the one the default
        /// picks, the choices' font size and width, and its note. Not _build_direct's CONNECTION and DIRECT CONNECTION:
        /// the owner's rule leaves them out of the port (no direct path: online matches go through the match server;
        /// SettingsOnline).</summary>
        static readonly (string title, string key, string[] choices, int picked, int font, float width, string note)[] ONLINE_ROWS =
        {
            ("CHAT", null, null, 0, 0, 0f, null),
            ("Chat in matches", "chat", new[] { "OFF", "ON" }, 1, 17, 104f, "Quick messages and text with your team, encrypted"),
            ("Friends chat", "friend_chat", new[] { "OFF", "FRIENDS ONLY" }, 1, 16, 150f, "Messages from your friends only; blocked players never reach you"),
            ("PROFILE", null, null, 0, 0, 0f, null),
            ("Show my career", "show_career", new[] { "OFF", "ON" }, 1, 17, 104f,
                "Other players see your matches, wins, kills, K/D and headshot rate on your player card"),
            ("WHO CAN REACH YOU", null, null, 0, 0, 0f, null),
            ("Duel challenges from", "challenges_from", new[] { "EVERYONE", "FRIENDS ONLY", "NOBODY" }, 0, 16, 128f,
                "Anyone else is declined at once; nothing pops up for you"),
            ("Friend requests", "friend_requests", new[] { "OFF", "ON" }, 1, 17, 104f, "Off: new friend requests are ignored and never shown"),
            ("Paid challenge invites", "paid_invites", new[] { "OFF", "ON" }, 1, 17, 104f,
                "Hosts of paid custom rooms can invite every player online; off: their invites never pop up"),
            ("Vibration out of a match", "vibration", new[] { "OFF", "ON" }, 1, 17, 104f,
                "A buzz when a duel challenge or a friend request comes in while you are in the lobby"),
        };

        /// <summary>Not in Godot (Tools/ported_from/unity_only.txt, OWNER CHANGE 15 Dec): the rows the Unity game's ONLINE
        /// page has after Godot's (ONLINE_ROWS), as those are given: CRASH REPORTS (SettingsCrash; its switch is the crash
        /// reporter's, not a setting: ON as a new install's, with no crash log or files registered here). Its row is a
        /// Toggle_&lt;key&gt; as Godot's are; the key is not a settings key.</summary>
        static readonly (string title, string key, string[] choices, int picked, int font, float width, string note)[] ONLINE_UNITY_ROWS =
        {
            (SettingsCrash.SECTION, null, null, 0, 0, 0f, null),
            (SettingsCrash.TITLE, "crash_reports", new[] { "OFF", "ON" }, 1, 17, 104f, SettingsCrash.NOTE),
        };

        /// <summary>The Unity game's ONLINE page top to bottom: Godot's rows, then the port's own.</summary>
        static IEnumerable<(string title, string key, string[] choices, int picked, int font, float width, string note)> OnlinePageRows()
        {
            foreach (var r in ONLINE_ROWS)
                yield return r;
            foreach (var r in ONLINE_UNITY_ROWS)
                yield return r;
        }

        const string ONLINE_HINT = "Chat and voice leave your phone encrypted; our servers pass them on.";

        /// <summary>game.gd's DEFAULT_SETTINGS for ONLINE's eight (main's, as the pin's).</summary>
        static readonly Dictionary<string, object> ONLINE_DEFAULTS = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            { "chat", true }, { "friend_chat", true }, { "show_career", true }, { "challenges_from", 0L }, { "friend_requests", true },
            { "paid_invites", true }, { "vibration", true }, { "direct_connect", true },
        };

        /// <summary>The one node of a golden tree named `name`.</summary>
        static Dictionary<string, object> NodeNamed(Dictionary<string, object> tree, string name)
        {
            Dictionary<string, object> found = null;
            foreach (var n in Nodes(tree))
            {
                if (NameOf(n) != name)
                    continue;
                Assert.That(found, Is.Null, "the golden has one " + name);
                found = n;
            }
            Assert.That(found, Is.Not.Null, "the golden has one " + name);
            return found;
        }

        /// <summary>The ONLINE page as Godot builds it, from Godot's own nodes: make_ui.gd's "sound 1280x720" (the page opened
        /// after the same pages; its section GAME AUDIO, its OFF / ON row with a note, Push to talk, its hint and RESET) with
        /// ONLINE's sections and rows in their place (ONLINE_ROWS, then the port's own ONLINE_UNITY_ROWS: each row Push to
        /// talk's, its titles, setting and choices changed, a middle choice as CONTROLS' Run mode has it, DRAG) and ONLINE's
        /// hint.</summary>
        static Dictionary<string, object> OnlineTree()
        {
            var page = Golden.Obj(Copy(PageTree("sound 1280x720")));
            var rows = Golden.List(Golden.Obj(Golden.List(Golden.Obj(page["scroll"])["children"])[0])["children"]);
            Assert.That(rows.Count, Is.EqualTo(8), "the pin's SOUND: GAME AUDIO, Music, Sound effects, a spacer, VOICE CHAT, Push to talk, Voice, Mic test");
            var section = Golden.Obj(rows[0]);
            var toggleRow = Golden.Obj(rows[5]);
            Assert.That(Golden.Obj(Golden.Obj(Golden.List(section["children"])[1])["props"])["text"], Is.EqualTo("GAME AUDIO"));
            var runMode = NodeNamed(Golden.Obj(PageTree("controls 1280x720")["scroll"]), "RunMode");
            var middle = Golden.Obj(Golden.List(runMode["children"])[1]);
            Assert.That(Golden.Obj(middle["props"])["text"], Is.EqualTo("DRAG"), "a choice between two others: Run mode's DRAG");
            rows.Clear();
            foreach (var r in OnlinePageRows())
            {
                if (r.key == null)
                {
                    var sec = Golden.Obj(Copy(section));
                    SetText(sec, "GAME AUDIO", r.title);
                    rows.Add(sec);
                    continue;
                }
                var row = Golden.Obj(Copy(toggleRow));
                SetText(row, "Push to talk", r.title);
                SetText(row, "On: your mic sends only while you hold TALK. Off: it sends while you speak (MIC under your character, or in a match)", r.note);
                Rename(row, "Toggle_push_to_talk", "Toggle_" + r.key);
                var seg = NodeNamed(row, "Toggle_" + r.key);
                var two = Golden.List(seg["children"]);
                var first = two[0];
                var last = two[1];
                var buttons = new List<object>();
                for (int i = 0; i < r.choices.Length; i++)
                {
                    var b = Golden.Obj(Copy(i == 0 ? first : i == r.choices.Length - 1 ? last : middle));
                    var props = Golden.Obj(b["props"]);
                    props["text"] = r.choices[i];
                    props["custom_minimum_size"] = new List<object> { (double)r.width, (double)UiKit.TOUCH_MIN };
                    props["theme_override_font_sizes/font_size"] = (double)r.font;
                    if (i == r.picked)
                        props["button_pressed"] = true;
                    else
                        props.Remove("button_pressed");
                    buttons.Add(b);
                }
                seg["children"] = buttons;
                rows.Add(row);
            }
            SetText(Golden.Obj(page["hint"]), SettingsPanel.SOUND_HINT, ONLINE_HINT);
            return page;
        }

        /// <summary>The ONLINE rows new in Unity (no Godot source: OWNER CHANGE 15 Dec), after Godot's, each marked
        /// MyReports.NEW_IN_UNITY (REPORTS and My reports: MyReportsTests), taken out of the page so that the rest can be
        /// held to Godot's.</summary>
        static void LeaveOutNewInUnity(SettingsPanel p)
        {
            for (int i = p.Body.childCount - 1; i >= 0; i--)
                if (UiLayout.HasMeta(p.Body[i], MyReports.NEW_IN_UNITY))
                    p.Body.RemoveAt(i);
            p.Body.Sort();
        }

        /// <summary>settings_online.gd's page: CHAT, PROFILE and WHO CAN REACH YOU with their rows in Godot's order (no
        /// CONNECTION: the owner's rule), then the port's own CRASH REPORTS (ONLINE_UNITY_ROWS),
        /// texts and widths, over the default settings; its hint; RESET; no picture, no sub-tabs (make_ui.gd's order before
        /// it: the panel opened, SENSITIVITY, CONTROLS, SOUND). The rows new in Unity are left out (LeaveOutNewInUnity).</summary>
        [Test]
        public void TheOnlinePageIsGodots()
        {
            var p = Open();
            p.ShowTab(1);
            p.ShowTab(2);
            p.ShowTab(3);
            p.ShowTab(4);
            LeaveOutNewInUnity(p);
            AssertPage(p, Readable(OnlineTree()), "settings ONLINE");
        }

        /// <summary>net_feature_check.gd _settings (the panel's half): ONLINE shows its settings, in TAB_KEYS' order, each
        /// row's control named Toggle_&lt;setting&gt;, and no VOICE CHAT (the voice is under the character, in a match and
        /// in SOUND); the sections and the titles top to bottom; the column's ONLINE opens it, without sub-tabs or picture,
        /// with RESET and the hint. All of TAB_KEYS[4] but direct_connect: no DIRECT CONNECTION row (the owner's rule:
        /// the port has no direct path). After them the port's own CRASH REPORTS (ONLINE_UNITY_ROWS: Toggle_crash_reports,
        /// not a setting); the rows new in Unity come after those (MyReports.NEW_IN_UNITY).</summary>
        [Test]
        public void TheOnlineRowsAreInGodotsOrder()
        {
            var p = Open();
            Button(p, "Menu_ONLINE").EmitPressed();
            Assert.That(p.Current, Is.EqualTo(4), "the column's ONLINE opens page 4");
            Assert.That(SettingsPanel.TABS[4], Is.EqualTo("ONLINE"));
            Assert.That(UiLayout.GetMeta(p.MenuButtons[3], "on"), Is.EqualTo(true), "the column's ONLINE open");
            Assert.That(UiLayout.IsVisible(p.SubTabs) || UiLayout.IsVisible(p.Pane), Is.False, "ONLINE: no sub-tabs, no picture");
            Assert.That(UiLayout.IsVisible(p.ResetButton), Is.True, "RESET: the page has settings");
            Assert.That(UiLayout.IsVisible(p.Hint) && p.Hint.text == ONLINE_HINT, Is.True, "the hint: " + p.Hint.text);
            Assert.That(SettingsOnline.HINT, Is.EqualTo(ONLINE_HINT));
            var seen = new List<string>();
            var controls = new List<string>();
            bool newInUnity = false;
            for (int i = 0; i < p.Body.childCount; i++)
            {
                var c = p.Body[i];
                if (UiLayout.HasMeta(c, MyReports.NEW_IN_UNITY))
                {
                    newInUnity = true;
                    continue;
                }
                Assert.That(newInUnity, Is.False, "row " + i + ": Godot's rows come before the ones new in Unity");
                var labels = c.Query<Label>().ToList();
                Assert.That(labels.Count, Is.GreaterThan(0), "row " + i + " has a title");
                seen.Add(labels[0].text);
                var named = c.Query<UiBox>().Where(b => b.name != null && b.name.StartsWith("Toggle_", StringComparison.Ordinal)).ToList();
                if (named.Count > 0)
                    controls.Add(named[0].name);
            }
            var titles = new List<string>();
            foreach (var r in OnlinePageRows())
                titles.Add(r.title);
            Assert.That(seen, Is.EqualTo(titles), "the sections and rows top to bottom");
            var keys = new List<string>();
            foreach (var k in SettingsPanel.TAB_KEYS[4])
                if (k != "direct_connect")
                    keys.Add("Toggle_" + k);
            keys.Add("Toggle_crash_reports");
            Assert.That(controls, Is.EqualTo(keys), "a row a setting, in TAB_KEYS' order (no direct_connect), then CRASH REPORTS");
            Assert.That(SettingsPanel.TAB_KEYS[4], Has.No.Member("crash_reports"), "CRASH REPORTS is not a setting");
            Assert.That(p.Q("Toggle_direct_connect"), Is.Null, "no DIRECT CONNECTION row");
            Assert.That(SettingsPanel.TAB_KEYS[4], Is.EqualTo(new[]
            {
                "chat", "friend_chat", "show_career", "challenges_from", "friend_requests", "paid_invites", "vibration", "direct_connect",
            }), "the ONLINE tab: chat, friends chat, SHOW MY CAREER, challenges, requests, paid invites, vibration out of a match, direct connection");
            Assert.That(p.Q("Toggle_voice_chat"), Is.Null, "no VOICE CHAT on ONLINE");
            foreach (var r in OnlinePageRows())
            {
                if (r.key == null)
                    continue;
                var seg = p.Q("Toggle_" + r.key);
                Assert.That(seg.childCount, Is.EqualTo(r.choices.Length), r.key + ": its choices");
                for (int i = 0; i < r.choices.Length; i++)
                    Assert.That(Seg(seg, i).text, Is.EqualTo(r.choices[i]), r.key + " choice " + i);
            }
        }

        /// <summary>game.gd: ONLINE's settings by default (net_feature_check.gd _settings and _reach: chat, friends chat and
        /// the public career on, challenges from everyone, friend requests on; the paid invites, the lobby's vibration and
        /// the direct connection on), the golden's DEFAULT_SETTINGS as Godot read them, and the page over them;
        /// SettingsOnline.CHALLENGE_CHOICES by Game.CHALLENGES_* value.</summary>
        [Test]
        public void TheOnlineDefaultsAreGodots()
        {
            var gold = Golden.Obj(Context()["DEFAULT_SETTINGS"]);
            Assert.That(ONLINE_DEFAULTS.Keys, Is.EquivalentTo(SettingsPanel.TAB_KEYS[4]));
            foreach (var pair in ONLINE_DEFAULTS)
            {
                Assert.That(GameState.DEFAULT_SETTINGS[pair.Key], Is.EqualTo(pair.Value), "game.gd's default: " + pair.Key);
                Assert.That(GameState.DEFAULT_SETTINGS[pair.Key], Is.EqualTo(SettingValue(gold[pair.Key])), "as Godot read it: " + pair.Key);
            }
            Assert.That(SettingsOnline.CHALLENGE_CHOICES, Is.EqualTo(new[] { "EVERYONE", "FRIENDS ONLY", "NOBODY" }));
            Assert.That(SettingsOnline.CHALLENGE_CHOICES[(int)GameState.CHALLENGES_EVERYONE], Is.EqualTo("EVERYONE"));
            Assert.That(SettingsOnline.CHALLENGE_CHOICES[(int)GameState.CHALLENGES_FRIENDS], Is.EqualTo("FRIENDS ONLY"));
            Assert.That(SettingsOnline.CHALLENGE_CHOICES[(int)GameState.CHALLENGES_NOBODY], Is.EqualTo("NOBODY"));
            var p = Open();
            p.ShowTab(4);
            foreach (var r in ONLINE_ROWS)
            {
                if (r.key == null)
                    continue;
                var seg = p.Q("Toggle_" + r.key);
                for (int i = 0; i < r.choices.Length; i++)
                    Assert.That(Seg(seg, i).ButtonPressed, Is.EqualTo(i == r.picked), r.key + ": " + r.choices[r.picked] + " by default");
            }
            // the page shows the settings as they are: the other choices picked
            foreach (var k in SettingsPanel.TAB_KEYS[4])
                game.Settings[k] = k == "challenges_from" ? (object)GameState.CHALLENGES_FRIENDS : false;
            p.ShowTab(4);
            foreach (var r in ONLINE_ROWS)
            {
                if (r.key == null)
                    continue;
                int at = r.key == "challenges_from" ? 1 : 0;
                for (int i = 0; i < r.choices.Length; i++)
                    Assert.That(Seg(p.Q("Toggle_" + r.key), i).ButtonPressed, Is.EqualTo(i == at), r.key + ": " + r.choices[at] + " shown");
            }
        }

        /// <summary>Each ONLINE row applies its setting at once (read live: the scene re-applies nothing), as a bool, and
        /// challenges_from as Game.CHALLENGES_*'s int (net_feature_check.gd: "DUEL CHALLENGES FROM's third choice is
        /// NOBODY"); the lobby's vibration turned on buzzes once on a phone (VIBRATE_KEYS' "lobby"); the page's changes are
        /// written to settings.json a moment later.</summary>
        [Test]
        public void OnlineChangesApplyAtOnceAndAreSavedAMomentLater()
        {
            var p = Open();
            p.ShowTab(4);
            int applied = 0;
            game.ApplySettingsHook = () => applied++;
            platform.Mobile = true;
            var toggles = new[] { "chat", "show_career", "friend_requests", "paid_invites", "vibration" };
            foreach (var k in toggles)
            {
                Seg(p.Q("Toggle_" + k), 0).EmitPressed();
                Assert.That(game.Settings[k], Is.EqualTo(false), k + " OFF");
            }
            Seg(p.Q("Toggle_friend_chat"), 0).EmitPressed();
            Assert.That(game.Settings["friend_chat"], Is.EqualTo(false), "FRIENDS CHAT OFF");
            var duel = p.Q("Toggle_challenges_from");
            Seg(duel, 2).EmitPressed();
            Assert.That(game.Settings["challenges_from"], Is.EqualTo(GameState.CHALLENGES_NOBODY), "DUEL CHALLENGES FROM's third choice is NOBODY");
            Assert.That(Seg(duel, 2).ButtonPressed && !Seg(duel, 0).ButtonPressed, Is.True, "NOBODY picked");
            Assert.That(applied, Is.EqualTo(7), "each change applied at once");
            Assert.That(changes, Is.EqualTo(0), "ONLINE's settings are read live");
            Assert.That(platform.Buzzes, Is.Empty, "turned off: no buzz");
            Assert.That(audio.Played, Does.Contain(("ui_select", -6.0)), "a choice clicks");
            Assert.That(p.SaveLeft, Is.EqualTo(SettingsPanel.SAVE_DELAY_S), "written a moment later");
            p.Process(SettingsPanel.SAVE_DELAY_S + 0.01);
            var saved = SavedSettings();
            foreach (var k in toggles)
                Assert.That(saved[k], Is.EqualTo(false), "saved: " + k);
            Assert.That(saved["friend_chat"], Is.EqualTo(false), "saved: friend_chat");
            Assert.That(saved["challenges_from"], Is.EqualTo(GameState.CHALLENGES_NOBODY), "saved: challenges_from");
            Seg(p.Q("Toggle_vibration"), 1).EmitPressed();
            Assert.That(game.Settings["vibration"], Is.EqualTo(true));
            Assert.That(platform.Buzzes, Is.EqualTo(new[] { SettingsPanel.BUZZ_MS }), "the lobby's vibration turned on: one short buzz");
            Seg(p.Q("Toggle_friend_chat"), 1).EmitPressed();
            Assert.That(game.Settings["friend_chat"], Is.EqualTo(true), "FRIENDS ONLY");
            Seg(duel, 1).EmitPressed();
            Assert.That(game.Settings["challenges_from"], Is.EqualTo(GameState.CHALLENGES_FRIENDS), "FRIENDS ONLY");
            Assert.That(platform.Buzzes.Count, Is.EqualTo(1), "only the lobby's vibration buzzes");
            p.Process(SettingsPanel.SAVE_DELAY_S + 0.01);
            saved = SavedSettings();
            Assert.That(saved["vibration"], Is.EqualTo(true));
            Assert.That(saved["friend_chat"], Is.EqualTo(true));
            Assert.That(saved["challenges_from"], Is.EqualTo(GameState.CHALLENGES_FRIENDS));
            Assert.That(saved["direct_connect"], Is.EqualTo(true), "direct_connect saved as it was (no row changes it)");
            Assert.That(saved["chat"], Is.EqualTo(false), "the rest as they were");
        }

        /// <summary>The owner's rule (unity/integrate): the port has no direct path (online matches go through the match
        /// server), so ONLINE has no CONNECTION section and no DIRECT CONNECTION row; direct_connect stays a setting, an
        /// old save's choice read and saved again as it was (nothing reads it).</summary>
        [Test]
        public void TheDirectConnectionRowIsLeftOutAndItsSettingKept()
        {
            game.Settings["direct_connect"] = false;           // an old save's choice
            var p = Open();
            p.ShowTab(4);
            var titles = new List<string>();
            foreach (var l in p.Body.Query<Label>().ToList())
                titles.Add(l.text);
            Assert.That(titles, Has.No.Member("CONNECTION"), "no CONNECTION section");
            Assert.That(titles, Has.No.Member("Direct connection"), "no DIRECT CONNECTION row");
            Assert.That(p.Q("Toggle_direct_connect"), Is.Null);
            Assert.That(SettingsPanel.TAB_KEYS[4], Does.Contain("direct_connect"), "still one of ONLINE's settings (RESET)");
            Seg(p.Q("Toggle_chat"), 0).EmitPressed();          // another change: the settings are written
            p.Process(SettingsPanel.SAVE_DELAY_S + 0.01);
            Assert.That(SavedSettings()["direct_connect"], Is.EqualTo(false), "kept as it was");
            Assert.That(game.Settings["direct_connect"], Is.EqualTo(false));
        }

        /// <summary>[sp-coins] Not as Godot (the owner's rule W03: a money part switched off is hidden, not greyed): ONLINE's
        /// "Paid challenge invites" row (settings_online.gd's paid_invites) shows only while the paid rooms do
        /// (CoinsPopups.PaidInvitesShown: CoinsPage.PaidCustomShown, which App's RoomsIntegration sets); hidden, the rows
        /// around it keep Godot's order, and paid_invites stays a setting that ONLINE's RESET puts back.</summary>
        [Test]
        public void ThePaidInvitesRowShowsOnlyWhileThePaidRoomsDo()
        {
            foreach (System.Func<bool> sw in new System.Func<bool>[] { null, () => false })
            {
                CoinsPage.PaidCustomShown = sw;
                var p = Open();
                Button(p, "Menu_ONLINE").EmitPressed();
                Assert.That(p.Q("Toggle_paid_invites"), Is.Null, "hidden while the paid rooms are (switch " + (sw == null ? "unset" : "off") + ")");
                var titles = new List<string>();
                for (int i = 0; i < p.Body.childCount; i++)
                {
                    var labels = p.Body[i].Query<Label>().ToList();
                    if (labels.Count > 0)
                        titles.Add(labels[0].text);
                }
                Assert.That(titles, Has.No.Member("Paid challenge invites"));
                int requests = titles.IndexOf("Friend requests");
                Assert.That(requests, Is.GreaterThan(0));
                Assert.That(titles[requests + 1], Is.EqualTo("Vibration out of a match"), "the next row moves up");
                game.Settings["paid_invites"] = false;
                p.AskReset();
                Button(p.Question, "ConfirmOk").EmitPressed();
                Assert.That(game.Settings["paid_invites"], Is.EqualTo(true), "RESET still puts the hidden setting back");
            }
            CoinsPage.PaidCustomShown = () => true;
            var shown = Open();
            Button(shown, "Menu_ONLINE").EmitPressed();
            Assert.That(shown.Q("Toggle_paid_invites"), Is.Not.Null, "the paid rooms show: the row as Godot's");
        }

        /// <summary>ONLINE's RESET (settings_panel.gd TAB_KEYS[4]): asks first, then puts its eight settings back to their
        /// defaults and no other setting; the page shows them again; the settings are written a moment later.</summary>
        [Test]
        public void OnlineResetPutsItsEightSettingsBack()
        {
            var p = Open();
            foreach (var k in SettingsPanel.TAB_KEYS[4])
                game.Settings[k] = k == "challenges_from" ? (object)GameState.CHALLENGES_NOBODY : false;
            game.Settings["push_to_talk"] = true;          // SOUND's
            game.Settings["vol_voice"] = 10L;
            p.ShowTab(4);
            Assert.That(Seg(p.Q("Toggle_challenges_from"), 2).ButtonPressed, Is.True, "NOBODY shown");
            p.AskReset();
            Assert.That(p.Question, Is.Not.Null, "RESET asks first");
            var words = new List<string>();
            foreach (var l in p.Question.Query<Label>().ToList())
                words.Add(l.text);
            Assert.That(words, Does.Contain("RESET ONLINE"), "its title");
            Assert.That(words, Does.Contain("Put every ONLINE setting back to its default?"), "its question");
            Assert.That(game.Settings["chat"], Is.EqualTo(false), "nothing changed yet");
            Button(p.Question, "ConfirmOk").EmitPressed();
            Assert.That(p.Question, Is.Null);
            foreach (var k in SettingsPanel.TAB_KEYS[4])
                Assert.That(game.Settings[k], Is.EqualTo(GameState.DEFAULT_SETTINGS[k]), "RESET on ONLINE: " + k);
            Assert.That(game.Settings["push_to_talk"], Is.EqualTo(true), "another page's settings stay");
            Assert.That(game.Settings["vol_voice"], Is.EqualTo(10L));
            Assert.That(changes, Is.EqualTo(0), "ONLINE's settings are read live");
            Assert.That(p.Current, Is.EqualTo(4), "the page built again");
            Assert.That(Seg(p.Q("Toggle_challenges_from"), 0).ButtonPressed && !Seg(p.Q("Toggle_challenges_from"), 2).ButtonPressed, Is.True,
                "EVERYONE shown again");
            Assert.That(Seg(p.Q("Toggle_chat"), 1).ButtonPressed && Seg(p.Q("Toggle_friend_chat"), 1).ButtonPressed, Is.True, "ON, FRIENDS ONLY");
            Assert.That(p.SaveLeft, Is.EqualTo(SettingsPanel.SAVE_DELAY_S));
            p.Process(SettingsPanel.SAVE_DELAY_S + 0.01);
            var saved = SavedSettings();
            foreach (var k in SettingsPanel.TAB_KEYS[4])
                Assert.That(saved[k], Is.EqualTo(GameState.DEFAULT_SETTINGS[k]), "saved: " + k);
            Assert.That(saved["push_to_talk"], Is.EqualTo(true));
        }

        /// <summary>LOBBY_ONLY: in a match the column has no ONLINE (nor ACCOUNT), so no tab or sub-tab opens the ONLINE page
        /// (its switches act from the next match on).</summary>
        [Test]
        public void InAMatchNoTabOpensTheOnlinePage()
        {
            var p = Open(inMatch: true);
            Assert.That(p.Q("Menu_ONLINE"), Is.Null, "no ONLINE in the column");
            void NoOnline(string what)
            {
                Assert.That(p.Current, Is.Not.EqualTo(4), what + ": not ONLINE");
                foreach (var k in SettingsPanel.TAB_KEYS[4])
                    Assert.That(p.Q("Toggle_" + k), Is.Null, what + ": no " + k);
                Assert.That(p.Hint.text, Is.Not.EqualTo(ONLINE_HINT), what + ": not its hint");
            }
            NoOnline("as it opens");
            foreach (int m in new List<int>(p.MenuButtons.Keys))
            {
                p.MenuButtons[m].EmitPressed();
                NoOnline(SettingsPanel.MENU[m].caption);
                for (int i = 0; i < p.SubTabs.childCount; i++)
                {
                    var sub = (UiButton)p.SubTabs[i];
                    string name = sub.name;
                    sub.EmitPressed();
                    NoOnline(name);
                }
            }
        }

        // ------------------------------------------------------------------ HUD

        [Test]
        public void TheHudPageIsGodots()
        {
            var p = Open();
            Assert.That(p.Current, Is.EqualTo(6), "the panel opens on HUD");
            AssertPage(p, PageTree("hud 1280x720"), "settings HUD");
        }

        /// <summary>make_ui.gd's "hud in a match": the whole panel a match opens without the in-match menu's editor
        /// (CUSTOM is a note there: the lobby's editor would end the match; the hint says so).</summary>
        [Test]
        public void InAMatchWithoutItsEditorTheHudPageSaysWhy()
        {
            var p = Open(inMatch: true);
            var expected = Golden.Obj(Copy(Golden.Obj(G()["page_trees"])["hud in a match 1280x720"]));
            DropNode(expected, "Sub_HIT FEEDBACK");          // the owner's decision of 4 Dec: no HIT FEEDBACK sub-tab
            ScreenTree.AssertNode(p, ReadableTree(expected), "settings in a match", TIMED);
            Assert.That(p.Q("EditHud"), Is.Null, "no CUSTOM");
            Assert.That(p.Q<Label>("EditHudNote").text, Is.EqualTo("CUSTOM HUD: IN THE LOBBY"));
            Assert.That(p.Hint.text, Is.EqualTo(SettingsPanel.HUD_IN_MATCH_HINT));
            p.ShowTab(2);
            Assert.That(p.Hint.text, Is.Not.EqualTo(SettingsPanel.HUD_IN_MATCH_HINT), "the hint is HUD's");
            Assert.That(p.HudTile, Is.Null, "the picture goes with its page");
            p.ShowTab(6);
            Assert.That(p.Hint.text, Is.EqualTo(SettingsPanel.HUD_IN_MATCH_HINT), "back on HUD");
        }

        /// <summary>make_ui.gd's "hud in a match with its editor": the in-match menu sets edit_hud before the panel is
        /// ready; CUSTOM saves the settings, then opens that editor over the match.</summary>
        [Test]
        public void InAMatchCustomOpensTheMenusEditor()
        {
            int opened = 0;
            var root = new VisualElement { name = "Match" };
            var p = new SettingsPanel { EditHud = () => opened++ };
            p.Ready(VIEW, true);
            root.Add(p);
            var flow = new FakeSceneFlow();
            Services.Register<ISceneFlow>(flow);
            AssertPage(p, PageTree("hud in a match with its editor 1280x720"), "settings HUD in a match with its editor");
            game.Settings["vol_music"] = 35L;
            Button(p, "EditHud").EmitPressed();
            Assert.That(opened, Is.EqualTo(1), "the in-match menu's editor");
            Assert.That(flow.Calls, Is.Empty, "not the lobby's (it would end the match)");
            Assert.That(GV.Int(SavedSettings()["vol_music"]), Is.EqualTo(35L), "the settings saved first");
            Assert.That(changes, Is.EqualTo(1), "and applied (save_settings)");
            Assert.That(audio.Played, Does.Contain(("ui_click", -4.0)));
        }

        /// <summary>run_tests.gd's HUD case ("our HUD's picture with CUSTOM on it, no RESET") and CUSTOM in the lobby:
        /// the settings saved, then the HUD editor's scene (Game.goto_hud_editor).</summary>
        [Test]
        public void CustomSavesTheSettingsThenOpensTheEditor()
        {
            var p = Open();
            p.ShowTab(7);
            p.ShowTab(6);
            Assert.That(p.Q("EditHud"), Is.Not.Null);
            Assert.That(p.Q("HudTile"), Is.SameAs(p.HudTile));
            Assert.That(p.HudTile.parent.parent, Is.SameAs(p.Body), "the picture in the page's rows");
            Assert.That(p.Q("EditHud").parent.parent, Is.SameAs(p.HudTile), "CUSTOM on it");
            Assert.That(UiLayout.IsVisible(p.ResetButton), Is.False, "no RESET");
            Assert.That(UiLayout.IsVisible(p.Pane), Is.False, "no preview");
            Assert.That(p.Hint.text, Is.Empty);
            Assert.That(SettingsPanel.TAB_KEYS[6], Is.Empty, "the page has no setting");
            game.Settings["sens_general"] = 140L;
            Assert.That(files.Files.ContainsKey(GameState.SETTINGS_PATH), Is.False);
            Button(p, "EditHud").EmitPressed();         // no scene flow (a test, a scene on its own): only the save
            Assert.That(GV.Int(SavedSettings()["sens_general"]), Is.EqualTo(140L), "the settings saved");
            Assert.That(changes, Is.EqualTo(1), "and applied (save_settings)");
            var flow = new FakeSceneFlow();
            Services.Register<ISceneFlow>(flow);
            game.Settings["sens_general"] = 60L;
            Button(p, "EditHud").EmitPressed();
            Assert.That(flow.Calls, Is.EqualTo(new[] { "goto_hud_editor" }), "the HUD editor's scene");
            Assert.That(GV.Int(SavedSettings()["sens_general"]), Is.EqualTo(60L), "the settings saved first");
            Assert.That(changes, Is.EqualTo(2));
        }

        /// <summary>The two buttons with an icon as the panel opens, before a finger is on them: as wide as Godot's, their
        /// words whole beside the icon.</summary>
        [TestCase("HowToPlay", 174f)]
        [TestCase("EditHud", 230f)]
        public void AButtonWithAnIconIsAsWideAsGodotsFromTheStart(string name, float width)
        {
            using var window = new GodotWindow(fonts);
            var p = Open();
            window.Show(p.parent);
            var b = Button(p, name);
            Assert.That(b.layout.width, Is.EqualTo(width));
            float words = b.MeasureTextSize(b.text, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined).x;
            Assert.That(b.contentRect.width, Is.GreaterThanOrEqualTo(words), "the words fit right of the icon");
            Assert.That(b.contentRect.xMin, Is.GreaterThanOrEqualTo(b.IconRect(b.layout.size, UiButton.DrawMode.Normal).xMax), "beside the icon");
        }

        /// <summary>The HUD page in a match: its texts keep to the room right of the picture (Godot's 356 px at
        /// 1280 x 720), the longer SAVE line of a match on two lines: nothing runs off the screen.</summary>
        [Test]
        public void InAMatchTheHudPagesTextsWrapRightOfThePicture()
        {
            using var window = new GodotWindow(fonts);
            var root = new VisualElement { name = "Match" };
            var p = new SettingsPanel { EditHud = () => { } };
            p.Ready(VIEW, true);
            root.Add(p);
            window.Show(root);
            VisualElement side = p.HudTile.parent[1];
            Assert.That(p.HudTile.layout.width, Is.EqualTo(618f).Within(1f), "the picture");
            Assert.That(side.layout.x, Is.EqualTo(640f).Within(1f));
            Assert.That(side.layout.width, Is.EqualTo(356f).Within(1f));
            Assert.That(side.childCount, Is.EqualTo(4), "CUSTOM HUD and the three texts");
            for (int i = 1; i < 4; i++)
                Assert.That(side[i].worldBound.xMax, Is.LessThanOrEqualTo(p.Body.worldBound.xMax + 0.5f), ((Label)side[i]).text);
            Assert.That(((Label)side[3]).text, Does.EndWith("and in this one at once."));
            Assert.That(side[3].layout.height, Is.EqualTo(2f * side[1].layout.height + 3f).Within(2f), "on two lines, 3 px (Label's line_spacing) between them");
        }

        /// <summary>settings_panel.gd _process: "The HUD page's picture follows a layout saved while it shows (the editor
        /// over a match)": a Game.hud_layout that is not the one it was drawn with (is_same: the HUD editor's save, DELETE
        /// MY DATA's {}) draws it again, once; with no picture nothing is drawn.</summary>
        [Test]
        public void TheHudPictureFollowsALayoutSavedWhileItShows()
        {
            var p = Open();
            p.ShowTab(6);
            Assert.That(p.HudTile, Is.Not.Null);
            p.Process(0.016);
            Assert.That(p.HudTileRedraws, Is.EqualTo(0), "drawn with the layout it has");
            game.SaveHudLayout(HudLayout.ToSave(HudLayout.Current(new GDict())));
            p.Process(0.016);
            Assert.That(p.HudTileRedraws, Is.EqualTo(1), "a save: drawn again");
            p.Process(0.016);
            Assert.That(p.HudTileRedraws, Is.EqualTo(1), "once");
            game.HudLayout = new GDict();
            p.Process(0.016);
            Assert.That(p.HudTileRedraws, Is.EqualTo(2), "DELETE MY DATA's");
            p.ShowTab(0);
            game.HudLayout = new GDict();
            p.Process(0.016);
            Assert.That(p.HudTileRedraws, Is.EqualTo(2), "no picture: nothing to draw");
        }

        /// <summary>make_ui.gd's hud_tile_draw: the HUD page's tile drawn at its size (the page opened on a 1280 x 720
        /// screen): the arena picture under the tab, draw_layout into it, the yellow frame, the MY HUD tab.</summary>
        [Test]
        public void TheHudTileIsDrawnAsGodotDrawsIt()
        {
            var gold = Golden.Obj(G()["hud_tile_draw"]);
            var calls = CanvasGolden.Calls(gold);
            var gs = Golden.List(gold["size"]);
            var size = new Vector2(Golden.F(gs[0]), Golden.F(gs[1]));
            Assert.That((string)calls[1]["op"], Is.EqualTo("draw_layout"));
            var gr = Golden.List(Golden.List(calls[1]["args"])[0]);
            var layoutRect = new Rect(Golden.F(gr[0]), Golden.F(gr[1]), Golden.F(gr[2]), Golden.F(gr[3]));
            calls.RemoveAt(1);
            var p = Open();
            var tile = p.HudTile;
            Assert.That(tile, Is.Not.Null);
            var seen = new List<(ICanvas2D ci, Rect r, int before)>();
            var rec = new RecordingCanvas { Size = size };
            try
            {
                SettingsPanel.DrawLayout = (ci, r) => seen.Add((ci, r, rec.Calls.Count));
                SettingsPanel.DrawHudTile(rec);
                int hall = rec.Calls.FindIndex(c => c.Op != "draw_rect" || rec.Calls.IndexOf(c) >= 3);
                Assert.That(hall, Is.EqualTo(3), "an empty hall: its wall, its floor, the line between them");
                calls.RemoveAt(0);          // (Godot's: a picture of its arena)
                AssertCalls(rec.Calls.GetRange(hall, rec.Calls.Count - hall), calls, "the HUD tile");
                Assert.That(seen.Count, Is.EqualTo(1), "draw_layout once");
                Assert.That(seen[0].ci, Is.SameAs(rec), "on the tile's canvas");
                Assert.That(seen[0].before, Is.EqualTo(3), "over the hall, under the frame");
                AssertRect(seen[0].r, layoutRect, "draw_layout's rect");
                // the tile's own drawing (its Draw): the same, at the size the layout gives it
                seen.Clear();
                tile.Size = size;
                tile.Rebuild();
                Assert.That(seen.Count, Is.EqualTo(1), "the tile draws the layout");
                Assert.That(seen[0].ci, Is.SameAs(tile));
                AssertRect(seen[0].r, layoutRect, "the tile's draw_layout rect");
                Assert.That(tile.Errors, Is.EqualTo(0));
            }
            finally
            {
                SettingsPanel.DrawLayout = null;
            }
            // without the hud lane's drawing: the empty hall under the frame
            var bare = new RecordingCanvas { Size = size };
            SettingsPanel.DrawHudTile(bare);
            Assert.That(bare.Calls.Count, Is.EqualTo(6));
            var wall = (Rect)bare.Calls[0]["rect"];
            var floor = (Rect)bare.Calls[1]["rect"];
            AssertRect(new Rect(wall.x, wall.y, wall.width, wall.height + floor.height), layoutRect, "the hall's wall and floor");
            Assert.That(floor.y, Is.EqualTo(wall.yMax).Within(1e-3f), "the floor under the wall");
            AssertCalls(bare.Calls.GetRange(3, 3), calls, "the frame and the tab");
        }

        static void AssertRect(Rect port, Rect gold, string what)
        {
            Assert.That(port.x, Is.EqualTo(gold.x).Within(1e-3f), what + " x");
            Assert.That(port.y, Is.EqualTo(gold.y).Within(1e-3f), what + " y");
            Assert.That(port.width, Is.EqualTo(gold.width).Within(1e-3f), what + " width");
            Assert.That(port.height, Is.EqualTo(gold.height).Within(1e-3f), what + " height");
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

        /// <summary>The first game's glow behind a page: a warm light; ours is a breath of cream (UiKit.PAGE_GLOW).</summary>
        static readonly Color WARM_GLOW = new Color(0.85f, 0.45f, 0.25f, 0.14f);

        [Test]
        public void ThePageBackdropIsDrawnAsGodotDrawsItInOurColours()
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
                // (as strong at each stop as his, of its own strength)
                var his = ColorOf(colors[i]);
                Assert.That((his.r, his.g, his.b), Is.EqualTo((WARM_GLOW.r, WARM_GLOW.g, WARM_GLOW.b)), "the golden's glow");
                var ours = UiColor.WithAlpha(UiKit.PAGE_GLOW, UiKit.PAGE_GLOW.a * his.a / WARM_GLOW.a);
                Assert.That(Mathf.Abs(glow.Colors[i].a - ours.a), Is.LessThan(1e-5f), "colour " + i + ": how strong");
                Assert.That((glow.Colors[i].r, glow.Colors[i].g, glow.Colors[i].b), Is.EqualTo((ours.r, ours.g, ours.b)), "colour " + i);
            }
        }

        /// <summary>The chosen row of the mode page's list: a teal bar 4 px wide at its left, under the plate's cut corner.</summary>
        [Test]
        public void TheChosenRowHasATealBarAtItsLeft()
        {
            var ci = new RecordingCanvas();
            UiKit.DrawTabSelected(ci, new Vector2(194f, 58f));
            Assert.That(ci.Calls.Count, Is.EqualTo(1), "one bar");
            var bar = ci.Calls[0];
            Assert.That(bar.Op, Is.EqualTo("draw_colored_polygon"));
            UiKitTests.AssertColor((Color)bar["color"], UiKit.ACCENT, "the bar");
            var pts = (Vector2[])bar["points"];
            foreach (var p in pts)
            {
                Assert.That(p.x, Is.InRange(0f, UiKit.TAB_BAR), "4 px wide");
                Assert.That(p.x + p.y, Is.GreaterThanOrEqualTo(10f - 1e-3f), "inside the plate's cut corner");
            }
            Assert.That(pts, Does.Contain(new Vector2(0f, 58f)), "down to the foot");
            Assert.That(pts, Does.Contain(new Vector2(4f, 58f)));
        }

        /// <summary>The glow's pixels are the bytes Godot 4.7.2's GradientTexture2D made (FILL_RADIAL).</summary>
        [Test]
        public void TheGlowIsGodotsImage()
        {
            var g = Golden.Obj(G()["radial_glow"]);
            var glow = UiKit.RadialGlow(WARM_GLOW);      // (the colour the image was made with)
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

        /// <summary>The row of a test build's speed test (App sets SettingsPanel.SpeedTest): the first of the graphics, seen
        /// without scrolling, not in a match, and in a release build not at all; it says why the test cannot start.</summary>
        [Test]
        public void ATestBuildsSpeedTestIsTheFirstRowOfTheGraphics()
        {
            Assert.That(SettingsPanel.SpeedTest, Is.Null, "nobody has set it: a release build");
            var p = Open();
            p.ShowTab(0);
            Assert.That(p.Q("SpeedTest"), Is.Null);
            int started = 0;
            string why = "";
            SettingsPanel.SpeedTest = () =>
            {
                started++;
                return why;
            };
            try
            {
                p = Open(true);
                p.ShowTab(0);
                Assert.That(p.Q("SpeedTest"), Is.Null, "not in a match");
                p = Open();
                p.ShowTab(0);
                UiButton b = Button(p, "SpeedTest");
                Assert.That(b, Is.Not.Null);
                Assert.That(b.text, Is.EqualTo("SPEED TEST (4 MINUTES)"));
                Assert.That(p.Scroll.Query<UiButton>().First(), Is.SameAs(b), "the first button of the page");
                var texts = p.Scroll.Query<Label>().ToList().ConvertAll(l => l.text);
                Assert.That(texts, Has.Member("Finds what is slow on this phone"));
                why = "Finish the paid match first.";
                b.EmitPressed();
                Assert.That(started, Is.EqualTo(1));
                texts = p.Scroll.Query<Label>().ToList().ConvertAll(l => l.text);
                Assert.That(texts, Has.Member(why), "it says why not");
                why = "";
                b.EmitPressed();
                Assert.That(started, Is.EqualTo(2));
                texts = p.Scroll.Query<Label>().ToList().ConvertAll(l => l.text);
                Assert.That(texts, Has.Member("The hall opens now ..."));
            }
            finally
            {
                SettingsPanel.SpeedTest = null;
            }
        }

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
            }
        }

        /// <summary>run_tests.gd: DISPLAY's rows, picking a level, EXTREME's question, AUTO, the tiles.</summary>
        [Test]
        public void GraphicsArePickedAsGodotPicksThem()
        {
            var p = Open();
            p.ShowTab(0);
            var gseg = p.GraphicsChoice;
            Assert.That(gseg.childCount, Is.EqualTo(5), "graphics: AUTO and the four levels");
            Assert.That(UiLayout.IsVisible(p.SubTabs), Is.False, "DISPLAY has no sub-tabs");
            Assert.That(p.Q("Toggle_show_fps"), Is.Null, "no FPS counter row");
            Assert.That(p.Q("Toggle_vibration"), Is.Null, "no vibration row");
            Assert.That(p.Q("ClearCache"), Is.Null, "no cache row");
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
            Assert.That(Seg(gseg, 4).ButtonPressed, Is.True, "its segment");
            p.OnGraphics(4);
            Assert.That(p.Question, Is.Null, "EXTREME picked by hand already: no question");
            p.OnGraphics(0);
            Assert.That(GV.Truthy(game.Settings["graphics_auto"]), Is.True);
            Assert.That(p.GraphicsNote.text, Is.EqualTo("AUTO picked EXTREME for this phone"), "AUTO names the level it picked");
            Seg(gseg, 2).EmitPressed();
            Assert.That(GV.Int(game.Settings["graphics"]), Is.EqualTo(1), "a level's own button picks it (MEDIUM)");
            Assert.That(GV.Truthy(game.Settings["graphics_auto"]), Is.False, "AUTO off");
            Assert.That(Seg(gseg, 2).ButtonPressed, Is.True);
            Assert.That(audio.Played, Does.Contain(("ui_select", -6.0)), "its tap");
            Assert.That(p.SaveLeft, Is.EqualTo(SettingsPanel.SAVE_DELAY_S), "saved a moment later");
        }

        /// <summary>Unity's own (Tools/ported_from/ui.txt): the note under the graphics levels says when the level picked by hand
        /// is more than this phone can hold and what AUTO would take, and when a match went down from the player's pick.</summary>
        [Test]
        public void TheGraphicsNoteSaysWhenALevelIsTooMuchForThisPhone()
        {
            ThisPhone.Mobile = () => true;
            ThisPhone.MemoryMb = () => 3700;
            ThisPhone.Gpu = () => "Mali-G57 MC2";
            ThisPhone.Cores = () => 8;
            try
            {
                var p = Open();
                p.ShowTab(0);
                foreach ((int choice, string note) in new[]
                {
                    (1, SettingsPanel.GRAPHICS_NOTES[0]), (2, SettingsPanel.GRAPHICS_NOTES[1]),
                    (3, "TOO HEAVY FOR THIS PHONE. AUTO WOULD TAKE MEDIUM."),
                })
                {
                    p.OnGraphics(choice);
                    Assert.That(p.GraphicsNote.text, Is.EqualTo(note), "choice " + choice);
                    Assert.That(GV.Int(game.Settings["graphics"]), Is.EqualTo(choice - 1), "and it is taken all the same");
                }
                p.OnGraphics(4);
                Button(p.Question, "ConfirmOk").EmitPressed();
                Assert.That(p.GraphicsNote.text, Is.EqualTo("THIS PHONE DRAWS EXTREME AS HIGH."));
                Assert.That(GV.Int(game.Settings["graphics"]), Is.EqualTo(3), "the pick stays the player's");
                ThisPhone.MemoryMb = () => 7400;
                ThisPhone.Gpu = () => "Adreno (TM) 740";
                p.OnGraphics(4);
                Assert.That(p.GraphicsNote.text, Is.EqualTo(SettingsPanel.GRAPHICS_NOTES[3]), "a phone that holds it");
                ThisPhone.Gpu = () => "PowerVR Rogue GE8320";
                p.OnGraphics(2);
                Assert.That(p.GraphicsNote.text, Is.EqualTo("TOO HEAVY FOR THIS PHONE. AUTO WOULD TAKE LOW."), "a weak chip");
                game.GraphicsPick = 3;
                game.GraphicsPickFailed = 1;
                game.EmitSettingsChanged();
                Assert.That(p.GraphicsNote.text, Is.EqualTo("EXTREME WAS TOO SLOW ON THIS PHONE. TRIED AGAIN AT THE NEXT START."));
                game.GraphicsPickFailed = 2;
                game.EmitSettingsChanged();
                Assert.That(p.GraphicsNote.text, Is.EqualTo("EXTREME WAS TOO SLOW ON THIS PHONE."));
                p.OnGraphics(1);
                Assert.That(p.GraphicsNote.text, Is.EqualTo(SettingsPanel.GRAPHICS_NOTES[0]), "a new pick");
            }
            finally
            {
                ThisPhone.AskTheDevice();
            }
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
        public void TheMinimapSwitchPicksTheMinimap()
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

        /// <summary>Godot's rule (_show_tab): RESET where the page has settings (TAB_KEYS): on every page but HUD and ACCOUNT,
        /// so on ONLINE with its rows.</summary>
        [Test]
        public void ResetIsOnEveryPageWithSettings()
        {
            var p = Open();
            for (int i = 0; i < SettingsPanel.TABS.Count; i++)
            {
                p.ShowTab(i);
                Assert.That(UiLayout.IsVisible(p.ResetButton), Is.EqualTo(SettingsPanel.TAB_KEYS[i].Count > 0),
                    SettingsPanel.TABS[i] + ": RESET where the page has settings");
            }
            p.ShowTab(4);
            Assert.That(p.Body.childCount, Is.GreaterThan(0), "ONLINE has its rows");
            Assert.That(UiLayout.IsVisible(p.ResetButton), Is.True, "and its RESET");
            p.ShowTab(5);
            Assert.That(UiLayout.IsVisible(p.ResetButton), Is.False, "ACCOUNT: no setting, no RESET");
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
            Assert.That(p.SubTabs.childCount, Is.EqualTo(5), "HUD, CONTROLS, INFORMATION, SENSITIVITY, VIBRATION");
            Assert.That(p.SubTabs.Q("Sub_HIT FEEDBACK"), Is.Null, "no HIT FEEDBACK (the owner's decision of 4 Dec)");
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
            p.OpenDoc("PRIVACY POLICY", Login.PrivacySections());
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
            // a Godot CanvasLayer kept as a later child (the lobby's SearchLayer) is no Control on top of it
            var layer = new VisualElement { name = "SearchLayer" };
            UiLayout.MarkCanvasLayer(layer);
            lobby.Add(layer);
            Assert.That(UiLayout.IsCanvasLayer(layer) && !UiLayout.IsCanvasLayer(popup), Is.True);
            Assert.That(p.Covered(), Is.False, "a canvas layer covers no panel");
            UiLayout.SetVisible(popup, true);
            lobby.Add(popup);
            Assert.That(p.Covered(), Is.True, "a popup still does, the layer before or after it");
            popup.RemoveFromHierarchy();
            layer.RemoveFromHierarchy();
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
