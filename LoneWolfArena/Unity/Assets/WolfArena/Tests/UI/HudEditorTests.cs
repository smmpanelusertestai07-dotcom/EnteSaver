// HudEditorTests (smallui lane, STEP 3): the custom HUD editor (Screens/HudEditor/HudEditor.cs: scripts/hud_editor.gd)
// and the editor over a match (Screens/Pause/PauseMenu.HudEditor.cs: hud_editor_overlay.gd, pause_menu.gd's
// _open_hud_editor, _hide_match_hud and _restore_match_hud) against Goldens/UI/hud_editor.json: Godot 4.7.2 running the
// game's own hud_editor.gd and hud_editor_overlay.gd at main b2353d6 (Goldens/UI/make_hud_editor.gd). The widgets'
// places are main's HudLayout (hud_layout.gd).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    public sealed class HudEditorTests
    {
        static readonly Vector2 VIEW = new Vector2(1280f, 720f);
        const string REGENERATE = " (after a move of the base: make Goldens/UI/hud_editor.json again with make_hud_editor.gd)";
        /// <summary>Godot keeps the panel's place as offsets from its centre-top anchor (float32): its x comes back an
        /// ulp or so off the one _place_panel computed; the port places the panel's left edge with it.</summary>
        const float PLACE_EPS = 1e-4f;
        /// <summary>UI Toolkit lays the panel out on its own (it may put it on the pixel grid): its size and the rect the
        /// HUD is told are compared within this (Host's panel: Godot's window, a grid of one pixel).</summary>
        const float LAYOUT_EPS = 0.5f;
        /// <summary>A widget's x, y, s and o (fractions of the screen): GDScript's doubles, the same sums here.</summary>
        const double WIDGET_EPS = 1e-9;

        static Dictionary<string, object> golden;

        SmalluiServices services;
        GodotLetters his;               // (the panel is as wide as his words make it)
        FakeSceneFlow flow;
        GameObject host;
        HudEditor hosted;
        PanelSettings godotWindow;
        RenderTexture godotScreen;
        Func<Transform, IHud> newHudWas;
        Func<IHud, bool> hudShownWas;
        Action<IHud, bool> showHudWas;
        GVec2 insetWas;
        object medkitWas, medkitMovedWas;

        static Dictionary<string, object> G()
        {
            if (golden == null)
            {
                golden = OurLook.Of((Dictionary<string, object>)CanvasGolden.Load("UI", "hud_editor.json"));
                Assert.That((string)golden["pin"], Is.EqualTo(SmalluiGolden.PIN), "hud_editor.json is main " + SmalluiGolden.PIN + "'s" + REGENERATE);
            }
            return golden;
        }

        [SetUp]
        public void RegisterTheServices()
        {
            services = new SmalluiServices();
            his = GodotLetters.InPlace();
            flow = new FakeSceneFlow();
            Services.Register<ISceneFlow>(flow);
            Services.Register<IPlatform>(new FakePlatform { RefreshRate = 60f });
            newHudWas = HudEditor.NewHud;
            hudShownWas = PauseMenu.HudShown;
            showHudWas = PauseMenu.ShowHud;
            insetWas = HudLayout.Inset;
            HudEditor.NewHud = null;            // no game HUD: a test gives its own
            PauseMenu.HudShown = null;
            PauseMenu.ShowHud = null;
            HudLayout.Inset = GVec2.ZERO;       // (the golden's: no cutout)
            var medkit = (GDict)HudLayout.DEFAULTS["medkit"];       // (... and the medkit close to the stick, where the first game has it)
            medkitWas = medkit["x"];
            medkitMovedWas = HudLayout.MOVED["medkit"];
            medkit["x"] = 0.1832;
            HudLayout.MOVED.Erase("medkit");
        }

        [TearDown]
        public void DropTheServices()
        {
            // the hosted editor leaves its screen first, its HUD's objects with it (queue_free, as at its scene's end), then
            // the entry's objects: an EditMode DestroyImmediate cannot take those in the middle of their parent's deactivation
            hosted?.Free();
            hosted = null;
            if (host != null)
                UnityEngine.Object.DestroyImmediate(host);
            host = null;
            if (godotWindow != null)
                UnityEngine.Object.DestroyImmediate(godotWindow);
            godotWindow = null;
            if (godotScreen != null)
            {
                godotScreen.Release();
                UnityEngine.Object.DestroyImmediate(godotScreen);
            }
            godotScreen = null;
            HudEditor.NewHud = newHudWas;
            PauseMenu.HudShown = hudShownWas;
            PauseMenu.ShowHud = showHudWas;
            HudLayout.Inset = insetWas;
            ((GDict)HudLayout.DEFAULTS["medkit"])["x"] = medkitWas;
            HudLayout.MOVED["medkit"] = medkitMovedWas;
            LobbyHooks.ResetForTests();
            his.Dispose();
            services.Dispose();
        }

        // ------------------------------------------------------------------ what needs no layout

        [Test]
        public void TheConstantsAndTheLinesAreGodots()
        {
            var c = Golden.Obj(G()["constants"]);
            Assert.That((double)HudEditor.NUDGE_PX, Is.EqualTo(Golden.Num(c["NUDGE_PX"])), "NUDGE_PX");
            Assert.That(HudLayout.SIZE_MIN, Is.EqualTo(Golden.Num(c["SIZE_MIN"])), "the size slider's 50 %");
            Assert.That(HudLayout.SIZE_MAX, Is.EqualTo(Golden.Num(c["SIZE_MAX"])), "and 200 %");
            Assert.That(HudLayout.OPACITY_MIN, Is.EqualTo(Golden.Num(c["OPACITY_MIN"])), "the opacity slider's 10 %");
            Assert.That(HudLayout.MIN_TOUCH, Is.EqualTo(Golden.Num(c["MIN_TOUCH"])), "a round button's least touch radius");
            var lines = new HashSet<string>(StringComparer.Ordinal);
            foreach (var s in Golden.List(G()["steps"]))
            {
                var st = Golden.Obj(s);
                if (st.TryGetValue("after", out var a))
                    lines.Add((string)Golden.Obj(a)["text"]);
            }
            Assert.That(lines, Does.Contain(HudEditor.SAVED), "SAVE's line");
            Assert.That(lines, Does.Contain(HudEditor.UNSAVED), "the first BACK's line");
            Assert.That(lines, Does.Contain(HudEditor.RESTORED), "RESET's line");
            Assert.That(HudEditor.HINT, Is.EqualTo("TAP A CONTROL TO SELECT IT, DRAG TO MOVE IT"), "_build_panel's first line");
        }

        /// <summary>The backdrop's grid (19 columns, 8 rows, the middle brighter) and the arrows' chevrons, call by call.</summary>
        [Test]
        public void TheGridAndTheArrowsAreDrawnAsInGodot()
        {
            foreach (var o in Golden.List(G()["grid_draw"]))
            {
                var gd = Golden.Obj(o);
                var rec = new RecordingCanvas { Size = CanvasGolden.V(gd["size"]) };
                HudEditor.DrawGrid(rec);
                SmalluiGolden.AssertCalls(rec.Calls, gd["calls"], "the grid on " + rec.Size);
            }
            int arrows = 0;
            foreach (var o in Golden.List(G()["arrow_draw"]))
            {
                var ad = Golden.Obj(o);
                var rec = new RecordingCanvas { Size = CanvasGolden.V(ad["size"]) };
                var d = CanvasGolden.V(ad["dir"]);
                HudEditor.DrawArrow(rec, new GVec2(d.x, d.y), new Vector2[3]);
                SmalluiGolden.AssertCalls(rec.Calls, ad["calls"], "the arrow " + d + " on " + rec.Size);
                arrows++;
            }
            Assert.That(arrows, Is.GreaterThanOrEqualTo(4), "LEFT, UP, DOWN and RIGHT");
        }

        /// <summary>_hide_match_hud and _restore_match_hud: the match's HUD hidden while the menu is open and shown again
        /// as it closes, a HUD that was hidden before staying hidden; without the hooks the menu leaves it alone.</summary>
        [Test]
        public void TheMatchsHudHidesUnderTheMenu()
        {
            var hud = new EditorHud();
            bool visible = true;
            var shown = new List<bool>();
            PauseMenu.HudShown = h => ReferenceEquals(h, hud) && visible;
            PauseMenu.ShowHud = (h, on) =>
            {
                Assert.That(h, Is.SameAs(hud), "the scene's HUD");
                visible = on;
                shown.Add(on);
            };
            var menu = OpenMenu(hud);
            Assert.That(visible, Is.False, "hidden while the menu is open");
            Assert.That(menu.MatchHud, Is.SameAs(hud));
            menu.Close();
            Assert.That(visible, Is.True, "shown again as the menu closes");
            Assert.That(shown, Is.EqualTo(new[] { false, true }));
            menu.Close();
            Assert.That(shown.Count, Is.EqualTo(2), "once");

            visible = false;                         // the HUD hidden before the menu opened (a result screen's)
            shown.Clear();
            menu = OpenMenu(hud);
            menu.Close();
            Assert.That(visible, Is.False, "it stays hidden");
            Assert.That(shown, Is.EqualTo(new[] { false }));

            PauseMenu.HudShown = null;
            PauseMenu.ShowHud = null;
            visible = true;
            menu = OpenMenu(hud);
            menu.Close();
            Assert.That(visible, Is.True, "no hooks: the menu leaves the HUD as it is");
            menu = OpenMenu(null);
            menu.Close();
        }

        // ------------------------------------------------------------------ with the HUD lane's HudLayout

        /// <summary>_widget_at on a 16 px grid of each screen (the letters: the golden's ids in order, "." for none),
        /// each widget at its place and picked at its centre, and where _place_panel puts the panel at the start.</summary>
        [Test]
        public void TheWidgetUnderAFingerIsGodots()
        {
            var ids = Ids();
            var mine = new List<string>(HudLayout.ORDER);
            mine.AddRange(HudLayout.NET);
            Assert.That(mine, Is.EqualTo(ids), "HudLayout.ORDER, then HudLayout.NET");
            foreach (var o in Golden.List(G()["screens"]))
            {
                var sc = Golden.Obj(o);
                var canvas = CanvasGolden.V(sc["canvas"]);
                var vs = new GVec2(canvas.x, canvas.y);
                var inset = CanvasGolden.V(sc["inset"]);
                HudLayout.Inset = new GVec2(inset.x, inset.y);
                string at = "the " + canvas.x.ToString(CultureInfo.InvariantCulture) + " x " + canvas.y.ToString(CultureInfo.InvariantCulture) + " screen";
                var layout = HudLayout.Current(new GDict());
                foreach (var pair in Golden.Obj(sc["places"]))
                {
                    var p = Golden.Obj(pair.Value);
                    var w = layout.Get(pair.Key) as GDict;
                    AssertWidget(w, p["widget"], at + ": " + pair.Key);
                    var center = HudLayout.Center(w, vs);
                    AssertVec(center, CanvasGolden.V(p["center"]), at + ": " + pair.Key + "'s centre");
                    var hit = HudLayout.HitRect(pair.Key, w, vs);
                    var gh = CanvasGolden.R(p["hit_rect"]);
                    AssertVec(hit.position, gh.position, at + ": " + pair.Key + "'s hit rect");
                    AssertVec(hit.size, gh.size, at + ": " + pair.Key + "'s hit rect size");
                    Assert.That(HudEditor.WidgetAt(layout, center, vs), Is.EqualTo((string)p["picked"]), at + ": a finger on " + pair.Key + "'s centre");
                }
                var wa = Golden.Obj(sc["widget_at"]);
                double first = Golden.Num(wa["first"]), step = Golden.Num(wa["step"]);
                var rows = Golden.List(wa["rows"]);
                var wrong = new List<string>();
                for (int r = 0; r < rows.Count; r++)
                {
                    string row = (string)rows[r];
                    for (int c = 0; c < row.Length; c++)
                    {
                        var p = new GVec2((float)(first + c * step), (float)(first + r * step));
                        string id = HudEditor.WidgetAt(layout, p, vs);
                        char letter = id.Length == 0 ? '.' : (char)('a' + ids.IndexOf(id));
                        if (letter != row[c] && wrong.Count < 8)
                            wrong.Add("(" + p.x.ToString(CultureInfo.InvariantCulture) + ", " + p.y.ToString(CultureInfo.InvariantCulture)
                                + "): " + (id.Length == 0 ? "nothing" : id) + ", Godot " + row[c]);
                    }
                }
                Assert.That(wrong, Is.Empty, at + ": the widget under the finger");
                var pr = CanvasGolden.R(sc["panel_rect"]);
                var place = HudEditor.PanelPosition(layout, vs, new GVec2(pr.width, pr.height));
                Assert.That(place.x, Is.EqualTo(pr.x).Within(PLACE_EPS), at + ": the panel's x");
                Assert.That(place.y, Is.EqualTo(pr.y), at + ": the panel's y");

                var ed = new HudEditor();                // opened on that screen (not laid out: at its least size)
                ed.Ready(canvas);
                AssertOpen(ed, sc, at);
                Assert.That(ed.Panel.style.left.value.value, Is.EqualTo(pr.x).Within(PLACE_EPS), at + ": the panel placed");
                Assert.That(ed.Panel.style.top.value.value, Is.EqualTo(pr.y), at + ": the panel placed");
            }
        }

        /// <summary>_place_panel against moved widgets: CHANGE GUN up in the gap or low, the minimap right of the middle,
        /// the weapon panel left of it.</summary>
        [Test]
        public void ThePanelKeepsToTheGapAsInGodot()
        {
            int n = 0;
            foreach (var o in Golden.List(G()["place_panel"]))
            {
                var c = Golden.Obj(o);
                var layout = HudLayout.Resolve(new GDict());
                foreach (var w in Golden.Obj(c["widgets"]))
                    layout[w.Key] = ToGDict(w.Value);
                var vs = CanvasGolden.V(c["vs"]);
                var ps = CanvasGolden.V(c["panel_size"]);
                var place = HudEditor.PanelPosition(layout, new GVec2(vs.x, vs.y), new GVec2(ps.x, ps.y));
                var g = CanvasGolden.V(c["position"]);
                Assert.That(place.x, Is.EqualTo(g.x).Within(PLACE_EPS), (string)c["case"]);
                Assert.That(place.y, Is.EqualTo(g.y), (string)c["case"]);
                n++;
            }
            Assert.That(n, Is.EqualTo(7), "the golden's cases");
        }

        /// <summary>_select of every widget: the line ("SELECTED: " and its name, where it shows when not in every
        /// match) and the sliders (its size as % of its default, its opacity); a key that is no widget changes nothing.</summary>
        [Test]
        public void SelectingSaysWhatItIs()
        {
            var ed = new HudEditor();
            ed.Ready(VIEW);
            var sel = Golden.Obj(G()["select"]);
            foreach (string id in Ids())
            {
                var g = Golden.Obj(sel[id]);
                ed.Select(id);
                Assert.That(ed.SelectedId, Is.EqualTo(id));
                Assert.That(ed.SelectionLabel.text, Is.EqualTo((string)g["text"]), id);
                Assert.That(HudEditor.SelectedText(id), Is.EqualTo((string)g["text"]), id);
                Assert.That(ed.SizeSlider.Value, Is.EqualTo(Golden.Num(g["size_value"])), id + ": SIZE %");
                Assert.That(ed.AlphaSlider.Value, Is.EqualTo(Golden.Num(g["alpha_value"])), id + ": OPACITY %");
            }
            ed.Select("(not a widget)");
            Assert.That(ed.SelectedId, Is.EqualTo((string)Golden.Obj(sel["(not a widget)"])["selected"]), "a key that is no widget");
            Assert.That(ed.Dirty, Is.False, "selecting changes nothing");
        }

        /// <summary>_build_panel as Godot built it: the panel's box and least width, its place (Godot's centre-top
        /// anchors: 640 + offset_left; the port places its left edge), its size laid out, and every node under it.</summary>
        [Test]
        public void ThePanelIsGodots()
        {
            var ed = Host(VIEW);
            var tree = Golden.Obj(G()["tree"]);
            var props = Golden.Obj(tree["props"]);
            Assert.That(UiKitTests.GodotClassOf(ed.Panel), Is.EqualTo((string)tree["class"]), "_panel");
            UiKitTests.AssertStyleBox(ed.Panel.Panel, Golden.Obj(props["theme_override_styles/panel"]), "_panel's box");
            UiKitTests.AssertPadding(ed.Panel, "_panel");
            Assert.That(UiKitTests.ControlProp(ed.Panel, "custom_minimum_size", props["custom_minimum_size"], "_panel custom_minimum_size"), Is.True);
            float left = VIEW.x * Golden.F(props["anchor_left"]) + Golden.F(props["offset_left"]);
            Assert.That(ed.Panel.style.position.value, Is.EqualTo(Position.Absolute), "_panel placed");
            Assert.That(ed.Panel.style.left.value.value, Is.EqualTo(left).Within(PLACE_EPS), "_panel's x");
            Assert.That(ed.Panel.style.top.value.value, Is.EqualTo(Golden.F(props["offset_top"])), "_panel's y");
            var size = ed.Panel.layout.size;
            Assert.That(size.x, Is.EqualTo(Golden.F(props["offset_right"]) - Golden.F(props["offset_left"])).Within(LAYOUT_EPS), "_panel's width");
            Assert.That(size.y, Is.EqualTo(Golden.F(props["offset_bottom"]) - Golden.F(props["offset_top"])).Within(LAYOUT_EPS), "_panel's height");
            var kids = Golden.List(tree["children"]);
            Assert.That(ed.Panel.childCount, Is.EqualTo(kids.Count), "_panel's children");
            // the column: the top row (BACK, CUSTOM HUD, RESET, SAVE), the selection's row (its line, HIDE) and the body
            // (SIZE %, OPACITY %, FINE MOVE); ScreenTree takes the rows without a slider, the slider rows go below
            var column = Golden.Obj(kids[0]);
            var v = ed.Panel[0];
            AssertBox(v, column, "the column");
            var vk = Golden.List(column["children"]);
            Assert.That(v.childCount, Is.EqualTo(vk.Count), "the column's rows");
            Assert.That(UiLayout.GetMouseFilter(ed.PanelHead), Is.EqualTo(UiLayout.MOUSE_FILTER_STOP), "the title takes the finger that moves the panel");
            UiLayout.SetMouseFilter(ed.PanelHead, UiLayout.MOUSE_FILTER_IGNORE);     // (Godot's panel stood still)
            ScreenTree.AssertNode(v[0], Golden.Obj(vk[0]), "the top row");
            ScreenTree.AssertNode(v[1], Golden.Obj(vk[1]), "the selection's row");
            Assert.That(v[2], Is.SameAs(ed.Body), "_body");
            var body = Golden.Obj(vk[2]);
            AssertBox(ed.Body, body, "_body");
            var bk = Golden.List(body["children"]);
            Assert.That(ed.Body.childCount, Is.EqualTo(bk.Count), "_body's rows");
            AssertSliderRow(ed.Body[0], Golden.Obj(bk[0]), ed.SizeSlider, "SIZE %");
            AssertSliderRow(ed.Body[1], Golden.Obj(bk[1]), ed.AlphaSlider, "OPACITY %");
            ScreenTree.AssertNode(ed.Body[2], Golden.Obj(bk[2]), "FINE MOVE");
            Assert.That(ed.Arrows.Count, Is.EqualTo(4), "LEFT, UP, DOWN, RIGHT");
            Assert.That(ed.Panel.parent, Is.SameAs(ed), "no HUD of its own: the panel is the editor's child");
            Assert.That(ed.Panel, Is.SameAs(ed[ed.childCount - 1]), "over the backdrop");
        }

        /// <summary>
        /// The editor through a session, as tests/shots_hud.gd drives it, step by step against Godot's: SIZE % and
        /// OPACITY % (clamped, whole steps, an unchanged value changing nothing), the arrows, JUMP dragged by finger 3
        /// (another finger moving nothing), the gear, a press on the panel and one on nothing, the weapon panel and the
        /// minimap picked by their rect and dragged, BACK asking about the unsaved changes, SAVE (the saved layout and
        /// its sound), RESET, HIDE (QUICK CHAT under the panel picked up) and SHOW; then the second BACK leaves for the
        /// lobby. The HUD is a test's (no Unity component: the panel stays the editor's child); it shares the layout.
        /// </summary>
        [Test]
        public void TheEditorAnswersAsGodotDid()
        {
            var hud = new EditorHud();
            Transform madeUnder = null;
            HudEditor.NewHud = parent =>
            {
                madeUnder = parent;
                return hud;
            };
            var ed = Host(VIEW);
            Assert.That(ed.Hud, Is.SameAs(hud), "NewHud's HUD");
            Assert.That(madeUnder, Is.Not.Null, "its objects under the editor's");
            Assert.That(madeUnder.parent, Is.SameAs(host.transform), "which are the entry's");
            Assert.That(hud.EditorMode, Is.True, "the HUD in its editor mode");
            Assert.That(ed.Layout, Is.SameAs(hud.Layout), "hud.layout = layout: one dictionary for both");
            Assert.That(ed.PanelDocument, Is.Null, "a HUD that is no Unity component: no document of its own for the panel");
            var steps = Golden.List(G()["steps"]);
            Assert.That(steps.Count, Is.EqualTo(55), "the golden's steps");
            for (int i = 0; i < steps.Count; i++)
            {
                var st = Golden.Obj(steps[i]);
                string kind = (string)st["do"];
                string what = "step " + i.ToString(CultureInfo.InvariantCulture) + " (" + kind + ")";
                bool? handled = null;
                int sounds = services.Audio.Played.Count;
                switch (kind)
                {
                    case "open":
                        break;
                    case "size":
                        ed.SizeSlider.Value = Golden.Num(st["value"]);
                        break;
                    case "alpha":
                        ed.AlphaSlider.Value = Golden.Num(st["value"]);
                        break;
                    case "nudge":
                        var d = CanvasGolden.V(st["dir"]);
                        ed.Nudge(new GVec2(d.x, d.y));
                        break;
                    case "touch":
                        handled = ed.Touch(Golden.I(st["index"]), (bool)st["pressed"], CanvasGolden.V(st["pos"]));
                        break;
                    case "drag":
                        ed.Drag(Golden.I(st["index"]), CanvasGolden.V(st["pos"]));
                        handled = false;            // (a drag is never set_input_as_handled)
                        break;
                    case "select":
                        ed.Select((string)st["id"]);
                        break;
                    case "back":
                        ed.BackButton.EmitPressed();
                        break;
                    case "save":
                        ed.SaveButton.EmitPressed();
                        break;
                    case "reset":
                        ed.ResetButton.EmitPressed();
                        LayOut(ed);
                        break;
                    case "hide":
                    case "show":
                        ed.HideButton.EmitPressed();
                        LayOut(ed);                 // (Godot: reset_size, then _place_panel deferred)
                        break;
                    case "end":
                        var all = Golden.Obj(st["layout"]);
                        Assert.That(ed.Layout.Count, Is.EqualTo(all.Count), what + ": the widgets");
                        foreach (var pair in all)
                            AssertWidget(ed.Layout.Get(pair.Key) as GDict, pair.Value, what + ": " + pair.Key);
                        continue;
                    default:
                        Assert.Fail(what + ": a step the test does not know" + REGENERATE);
                        break;
                }
                var a = Golden.Obj(st["after"]);
                if (st.TryGetValue("handled", out var gh))
                    Assert.That(handled, Is.EqualTo((bool)gh), what + ": set_input_as_handled");
                Assert.That(ed.SelectedId, Is.EqualTo((string)a["selected"]), what + ": the selected widget");
                Assert.That(hud.SelectedId, Is.EqualTo((string)a["selected"]), what + ": hud.selected_id");
                Assert.That(ed.SelectionLabel.text, Is.EqualTo((string)a["text"]), what + ": the line");
                Assert.That(ed.SizeSlider.Value, Is.EqualTo(Golden.Num(a["size_value"])), what + ": SIZE %");
                Assert.That(ed.AlphaSlider.Value, Is.EqualTo(Golden.Num(a["alpha_value"])), what + ": OPACITY %");
                Assert.That(Number(ed.SizeSlider), Is.EqualTo((string)a["size_text"]), what + ": SIZE %'s number");
                Assert.That(Number(ed.AlphaSlider), Is.EqualTo((string)a["alpha_text"]), what + ": OPACITY %'s number");
                Assert.That(ed.DragIndex, Is.EqualTo(Golden.I(a["drag_index"])), what + ": the dragging finger");
                Assert.That(ed.Dirty, Is.EqualTo((bool)a["dirty"]), what + ": unsaved changes");
                Assert.That(ed.BackArmed, Is.EqualTo((bool)a["back_armed"]), what + ": BACK asked");
                Assert.That(UiLayout.IsVisible(ed.Body), Is.EqualTo((bool)a["body_visible"]), what + ": the sliders and arrows shown");
                Assert.That(ed.HideButton.text, Is.EqualTo((string)a["hide_text"]), what + ": HIDE / SHOW");
                var pr = CanvasGolden.R(a["panel_rect"]);
                Assert.That(ed.Panel.style.left.value.value, Is.EqualTo(pr.x).Within(PLACE_EPS), what + ": the panel's x");
                Assert.That(ed.Panel.style.top.value.value, Is.EqualTo(pr.y), what + ": the panel's y");
                AssertRect(ed.Panel.layout, pr, what + ": the panel laid out");
                AssertRect(hud.EditorPanel, CanvasGolden.R(a["editor_panel"]), what + ": hud.editor_panel");
                if (a.TryGetValue("widget", out var gw))
                    AssertWidget(ed.Layout.Get(ed.SelectedId) as GDict, gw, what + ": the selected widget");
                if (st.TryGetValue("saved", out var gs))
                {
                    AssertSaved(services.Game.HudLayout, gs, what);
                    // the golden called _on_save itself; this presses SAVE, so the kit button's own click comes
                    // first (ui.gd button: ui_click at -4 dB, connected before hud_editor.gd's _on_save)
                    Assert.That(services.Audio.Played.Count, Is.EqualTo(sounds + 2), what + ": the click and SAVE's sound");
                    Assert.That(services.Audio.Played[sounds].name, Is.EqualTo("ui_click"), what + ": the button's click");
                    Assert.That(services.Audio.Played[sounds].volumeDb, Is.EqualTo(-4.0), what + ": the click at -4 dB");
                    Assert.That(services.Audio.Played[sounds + 1].name, Is.EqualTo("ui_select"), what + ": SAVE's sound");
                    Assert.That(services.Audio.Played[sounds + 1].volumeDb, Is.EqualTo(-4.0), what + ": at -4 dB");
                }
            }
            Assert.That(flow.Calls, Is.Empty, "no BACK of the session left for the lobby");
            ed.GoBack();                                 // Android back, asked already: the changes are discarded
            Assert.That(flow.Calls, Is.EqualTo(new[] { "goto_lobby" }), "the second BACK: the lobby");
        }

        /// <summary>_on_back of an editor without changes: the lobby at once; after SAVE too.</summary>
        [Test]
        public void BackWithoutChangesGoesToTheLobbyAtOnce()
        {
            var ed = new HudEditor();
            ed.Ready(VIEW);
            ed.GoBack();
            Assert.That(flow.Calls, Is.EqualTo(new[] { "goto_lobby" }), "nothing changed: no question");
            Assert.That(ed.SelectionLabel.text, Is.EqualTo("SELECTED: FIRE"));
            flow.Calls.Clear();
            ed.Nudge(GVec2.RIGHT);
            ed.SaveButton.EmitPressed();
            Assert.That(ed.Dirty, Is.False);
            ed.BackButton.EmitPressed();
            Assert.That(flow.Calls, Is.EqualTo(new[] { "goto_lobby" }), "saved: no question");
        }

        /// <summary>The editor is opened on SETTINGS' page HUD, and its BACK leads there: the next lobby stands with SETTINGS open on that
        /// page, only that one; a BACK that asks about unsaved changes leads nowhere yet.</summary>
        [Test]
        public void BackLeadsToThePageOfTheSettingsItWasOpenedFrom()
        {
            var ed = new HudEditor();
            ed.Ready(VIEW);
            ed.Nudge(GVec2.RIGHT);
            ed.GoBack();
            Assert.That(LobbyHooks.SettingsNext, Is.False, "asked first");
            ed.GoBack();
            var first = new Lobby();
            first.Ready(VIEW);
            Assert.That(first.FindSettings(), Is.Not.Null, "SETTINGS over the lobby");
            Assert.That(SettingsPanel.TABS[first.FindSettings().Current], Is.EqualTo("HUD"));
            first.GoBack();
            Assert.That(first.FindSettings(), Is.Null, "and back again: the lobby");
            var second = new Lobby();
            second.Ready(VIEW);
            Assert.That(second.FindSettings(), Is.Null, "only the lobby after the editor");
        }

        /// <summary>The touches reach the editor as Godot's _input sees them, before the GUI: a press on a widget is the
        /// editor's (nothing under it sees it) and the mouse drags it as finger 0; a press on nothing goes on.</summary>
        [Test]
        public void APressOnAWidgetIsTheEditors()
        {
            var ed = Host(VIEW);
            int reached = 0;
            ed.RegisterCallback<PointerDownEvent>(_ => reached++);
            var vs = new GVec2(VIEW.x, VIEW.y);
            var jump = HudLayout.Center(ed.Layout.Get("jump") as GDict, vs);
            var at = new Vector2(jump.x, jump.y);
            Press.Down(ed, at, false);
            Assert.That(ed.SelectedId, Is.EqualTo("jump"), "the press picked JUMP up");
            Assert.That(ed.DragIndex, Is.EqualTo(0), "the mouse is Godot's emulated finger 0");
            Assert.That(reached, Is.EqualTo(0), "set_input_as_handled: nothing under it sees the press");
            var to = at + new Vector2(-40f, -30f);
            using (var move = PointerMoveEvent.GetPooled(new Event { type = EventType.MouseDrag, mousePosition = to, button = 0 }))
                ed.panel.visualTree.SendEvent(move);
            var now = HudLayout.Center(ed.Layout.Get("jump") as GDict, vs);
            Assert.That(now.x, Is.EqualTo(to.x).Within(0.01f), "JUMP followed the mouse");
            Assert.That(now.y, Is.EqualTo(to.y).Within(0.01f), "JUMP followed the mouse");
            Assert.That(ed.Dirty, Is.True);
            Press.Up(ed, to, false);
            Assert.That(ed.DragIndex, Is.EqualTo(-1), "let go");
            var nothing = EmptySpot(ed, vs);
            Press.Down(ed, nothing, false);
            Assert.That(reached, Is.EqualTo(1), "a press on nothing goes on to the GUI");
            Assert.That(ed.SelectedId, Is.EqualTo("jump"), "the selection stays");
            Assert.That(ed.DragIndex, Is.EqualTo(-1));
            Press.Up(ed, nothing, false);
            var screen = ed.parent;
            ed.Free();
            Assert.That(ed.parent, Is.Null, "queue_free");
            Press.Down(screen, at, false);
            Assert.That(ed.SelectedId, Is.EqualTo("jump"), "a freed editor takes no more touches");
        }

        /// <summary>The panel is away while a control is dragged: what lies under it is seen and a second finger presses none of its
        /// buttons. A tap only selects: the panel stays.</summary>
        [Test]
        public void ThePanelFoldsAwayWhileAControlIsDragged()
        {
            var ed = Host(VIEW);
            var jump = HudLayout.Center(ed.Layout.Get("jump") as GDict, new GVec2(VIEW.x, VIEW.y));
            var at = new Vector2(jump.x, jump.y);
            Assert.That(ed.Touch(3, true, at), Is.True);
            ed.Drag(3, at + new Vector2(HudEditor.FOLD_PX * 0.5f, 0f));
            Assert.That(ed.PanelFolded, Is.False, "a finger that only taps");
            ed.Drag(3, at + new Vector2(-40f, 0f));
            Assert.That(ed.PanelFolded, Is.True, "a finger that drags");
            Assert.That(ed.Panel.style.opacity.value, Is.EqualTo(0f));
            Vector2 save = ed.SaveButton.worldBound.center;
            Assert.That(ed.Touch(5, true, save), Is.True, "where SAVE was a second finger presses nothing");
            ed.Touch(5, false, save);
            Assert.That(ed.DragIndex, Is.EqualTo(3), "the first one still drags");
            Assert.That(ed.PanelFolded, Is.True);
            ed.Drag(3, save);
            ed.Touch(3, false, save);
            var now = HudLayout.Center(ed.Layout.Get("jump") as GDict, new GVec2(VIEW.x, VIEW.y));
            Assert.That(now.x, Is.EqualTo(save.x).Within(0.01f), "JUMP put where the panel was");
            Assert.That(ed.PanelFolded, Is.False, "let go");
            Assert.That(ed.Panel.style.opacity.value, Is.EqualTo(1f));
            Assert.That(ed.Touch(5, true, save), Is.False, "SAVE takes its finger again");
        }

        /// <summary>A finger on the panel's title takes the panel along, off the small buttons under it; it stays where it was put,
        /// folded together or not, and never leaves the screen.</summary>
        [Test]
        public void ThePanelGoesWithTheFingerOnItsTitle()
        {
            var hud = new EditorHud();
            HudEditor.NewHud = _ => hud;
            var ed = Host(VIEW);
            var vs = new GVec2(VIEW.x, VIEW.y);
            Rect was = ed.Panel.worldBound;
            Assert.That(Under(ed, vs), Is.Not.Empty, "the panel's first place hides small buttons");
            Vector2 head = ed.PanelHead.worldBound.center;
            Press.Down(ed, head, false);
            Slide(ed, head + new Vector2(-60f, 220f));
            Assert.That(ed.Panel.worldBound.x, Is.EqualTo(was.x - 60f).Within(0.01f));
            Assert.That(ed.Panel.worldBound.y, Is.EqualTo(was.y + 220f).Within(0.01f));
            Assert.That(ed.Panel.worldBound.size, Is.EqualTo(was.size));
            Assert.That(hud.EditorPanel.position, Is.EqualTo(ed.Panel.worldBound.position), "the names keep off it there");
            Assert.That(Under(ed, vs), Is.Empty, "every button is seen");
            Assert.That(ed.PanelFolded, Is.False);
            Assert.That(ed.DragIndex, Is.EqualTo(-1), "no control is dragged");
            Press.Up(ed, head + new Vector2(-60f, 220f), false);
            Slide(ed, head);
            Assert.That(ed.Panel.worldBound.y, Is.EqualTo(was.y + 220f).Within(0.01f), "let go: it stays");
            ed.HideButton.EmitPressed();
            LayOut(ed);
            Assert.That(ed.Panel.worldBound.y, Is.EqualTo(was.y + 220f).Within(0.01f), "HIDE leaves it there");
            ed.HideButton.EmitPressed();
            LayOut(ed);
            Assert.That(ed.Panel.worldBound.y, Is.EqualTo(was.y + 220f).Within(0.01f), "SHOW too");
            head = ed.PanelHead.worldBound.center;
            Press.Down(ed, head, false);
            Slide(ed, new Vector2(-300f, 3000f));
            Assert.That(ed.Panel.worldBound.x, Is.EqualTo(HudEditor.PANEL_EDGE).Within(0.01f), "the screen's left edge");
            Assert.That(ed.Panel.worldBound.yMax, Is.EqualTo(VIEW.y - HudEditor.PANEL_EDGE).Within(0.01f), "its foot");
            Press.Up(ed, new Vector2(-300f, 3000f), false);
            Assert.That(ed.Dirty, Is.False, "no control has moved");
        }

        static void Slide(HudEditor ed, Vector2 to)
        {
            using (var move = PointerMoveEvent.GetPooled(new Event { type = EventType.MouseDrag, mousePosition = to, button = 0 }))
                ed.panel.visualTree.SendEvent(move);
            ScreenTree.LayOut(ed);
        }

        // the round buttons under the panel
        static List<string> Under(HudEditor ed, GVec2 vs)
        {
            var under = new List<string>();
            Rect panel = ed.Panel.worldBound;
            foreach (string id in new List<string>(HudLayout.ORDER.Concat(HudLayout.NET)))
            {
                GRect2 r = HudLayout.HitRect(id, ed.Layout.Get(id) as GDict, vs);
                if (HudLayout.Kind(id) == "button" && panel.Overlaps(new Rect(r.position.x, r.position.y, r.size.x, r.size.y)))
                    under.Add(id);
            }
            return under;
        }

        /// <summary>Godot's mouse drags only with its button down (a bare motion is no InputEventScreenDrag): when the
        /// release never reached the panel (let go outside the window), the mouse moving on drags nothing and the drag
        /// is over; a finger's drag goes on under a mouse that only moves.</summary>
        [Test]
        public void AMouseWithNoButtonDownDragsNothing()
        {
            var ed = Host(VIEW);
            var vs = new GVec2(VIEW.x, VIEW.y);
            var jump = HudLayout.Center(ed.Layout.Get("jump") as GDict, vs);
            var at = new Vector2(jump.x, jump.y);
            Press.Down(ed, at, false);
            Assert.That(ed.DragIndex, Is.EqualTo(PointerId.mousePointerId), "the mouse picked JUMP up");
            // The release outside the window: the pointer's state lets go (GetPooled records it), the panel never sees it.
            PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, mousePosition = at, button = 0 }).Dispose();
            var to = at + new Vector2(-40f, -30f);
            using (var move = PointerMoveEvent.GetPooled(new Event { type = EventType.MouseMove, mousePosition = to }))
            {
                Assert.That(move.pressedButtons, Is.Zero, "no button down");
                ed.panel.visualTree.SendEvent(move);
            }
            var now = HudLayout.Center(ed.Layout.Get("jump") as GDict, vs);
            Assert.That(now.x, Is.EqualTo(at.x).Within(0.01f), "JUMP stayed where it was");
            Assert.That(now.y, Is.EqualTo(at.y).Within(0.01f), "JUMP stayed where it was");
            Assert.That(ed.DragIndex, Is.EqualTo(-1), "the drag is over");
            Assert.That(ed.Dirty, Is.False, "nothing moved");
            Press.Down(ed, at, true);
            int finger = ed.DragIndex;
            Assert.That(finger, Is.Not.EqualTo(-1).And.Not.EqualTo(PointerId.mousePointerId), "a finger picked JUMP up");
            using (var hover = PointerMoveEvent.GetPooled(new Event { type = EventType.MouseMove, mousePosition = to }))
                ed.panel.visualTree.SendEvent(hover);
            Assert.That(ed.DragIndex, Is.EqualTo(finger), "the finger still drags");
            Press.Up(ed, at, true);
            Assert.That(ed.DragIndex, Is.EqualTo(-1), "let go");
        }

        /// <summary>
        /// hud_editor_overlay.gd in the in-match menu: CUSTOM (SettingsPanel.EditHud) opens the editor over the menu
        /// (one at a time), Android back goes to it (the settings are covered), BACK without changes closes it at once,
        /// with changes it asks first (as Godot's overlay: the line, armed, still open), closing it reloads the match
        /// HUD's layout (a SAVE there counts at once) and leaves the menu open; the menu's own back then closes it.
        /// </summary>
        [Test]
        public void CustomInAMatchOpensTheEditorOverTheMenu()
        {
            var overlay = Golden.Obj(G()["overlay"]);
            var hud = new EditorHud();
            bool visible = true;
            PauseMenu.HudShown = h => visible;
            PauseMenu.ShowHud = (h, on) => visible = on;
            var menu = OpenMenu(hud);
            Assert.That(menu.Editor, Is.Null);
            Assert.That(menu.Settings.EditHud, Is.Not.Null, "the menu set EditHud before the settings were built");
            foreach (string kind in new[] { "clean", "dirty" })
            {
                var g = Golden.Obj(overlay[kind]);
                menu.Settings.EditHud();
                var ed = menu.Editor;
                Assert.That(ed, Is.Not.Null, kind + ": CUSTOM opened the editor");
                Assert.That(ed.name, Is.EqualTo((string)g["name"]), kind + ": its name");
                Assert.That(ed.parent, Is.SameAs(menu), kind + ": over the menu");
                Assert.That(menu.Settings.Covered(), Is.True, kind + ": the settings are covered");
                Assert.That(ed.CanvasSize, Is.EqualTo(CanvasGolden.V(g["size"])), kind + ": the menu's canvas");
                Assert.That(ed.SelectionLabel.text, Is.EqualTo((string)g["first_text"]), kind + ": FIRE selected");
                menu.Settings.EditHud();
                Assert.That(menu.Editor, Is.SameAs(ed), kind + ": one editor at a time");
                int closed = 0;
                ed.Closed += () => closed++;
                if (kind == "dirty")
                    ed.Nudge(GVec2.LEFT);
                int reloads = hud.Reloads;
                foreach (var b in Golden.List(g["backs"]))
                {
                    var gb = Golden.Obj(b);
                    menu.GoBack();
                    string at = kind + ": back " + closed.ToString(CultureInfo.InvariantCulture);
                    Assert.That(ed.SelectionLabel.text, Is.EqualTo((string)gb["text"]), at + ": the line");
                    Assert.That(closed, Is.EqualTo(Golden.I(gb["closed"])), at + ": closed");
                    Assert.That(ed.parent == null, Is.EqualTo((bool)gb["queued"]), at + ": queue_free");
                    Assert.That(ed.BackArmed, Is.EqualTo((bool)gb["back_armed"]), at + ": asked");
                }
                Assert.That(menu.Editor, Is.Null, kind + ": the editor is gone");
                Assert.That(hud.Reloads, Is.EqualTo(reloads + 1), kind + ": the match's HUD reloads its layout");
                Assert.That(menu.IsClosing, Is.False, kind + ": back closed the editor, not the menu");
                Assert.That(menu.Settings, Is.Not.Null, kind + ": back to the settings");
                Assert.That(menu.Settings.Covered(), Is.False, kind + ": uncovered");
                Assert.That(visible, Is.False, kind + ": the HUD stays hidden under the menu");
            }
            menu.Settings.EditHud();
            var saved = menu.Editor;
            saved.Nudge(GVec2.UP);
            saved.SaveButton.EmitPressed();
            Assert.That(services.Game.HudLayout.Has("_v"), Is.True, "SAVE in the match saves the layout");
            menu.GoBack();
            Assert.That(menu.Editor, Is.Null, "saved: BACK closes at once");
            menu.GoBack();
            Assert.That(menu.IsClosing, Is.True, "the settings' back closes the menu");
            Assert.That(visible, Is.True, "and the HUD shows again");
        }

        // ------------------------------------------------------------------ helpers

        static List<string> Ids()
        {
            var ids = new List<string>();
            foreach (var o in Golden.List(G()["ids"]))
                ids.Add((string)o);
            return ids;
        }

        /// <summary>The editor in a scene's UI document (as the HudEditor scene's entry puts it), on a screen of
        /// `canvas`, laid out, on the golden's screen. Godot ran the editor in a window of that size, one canvas pixel per
        /// screen pixel, and keeps a Control's place and size as they are; UI Toolkit puts every element on its panel's
        /// pixel grid, and the app's panel follows the screen it runs on (the batch run's small screen laid the panel's
        /// 343.04 out at 344: a grid of 2 canvas pixels, which no rect of Godot's at x.04 or x.6 meets within LAYOUT_EPS).
        /// So the document goes onto the app's own panel settings drawing into a texture of Godot's window (a panel takes
        /// its texture's size as its screen's): the same canvas, one screen pixel per canvas pixel, a grid of 1.</summary>
        HudEditor Host(Vector2 canvas)
        {
            host = new GameObject("HudEditorTests");
            var doc = UiRoot.Create(host.transform, his);
            godotScreen = UiCompositor.MakeTarget((int)canvas.x, (int)canvas.y);
            Assert.That(godotScreen, Is.Not.Null,
                "UiCompositor.MakeTarget made no " + canvas.x + " x " + canvas.y + " texture for Godot's window (RenderTexture.Create failed)");
            godotWindow = UiRoot.MakePanelSettings();
            godotWindow.targetTexture = godotScreen;
            doc.panelSettings = godotWindow;
            var root = doc.rootVisualElement;
            var screen = new VisualElement { name = "Screen" };
            screen.style.position = Position.Absolute;
            screen.style.left = 0f;
            screen.style.top = 0f;
            screen.style.width = canvas.x;
            screen.style.height = canvas.y;
            root.Add(screen);
            var ed = new HudEditor();
            hosted = ed;
            screen.Add(ed);
            ed.Ready(canvas, host.transform);
            LayOut(ed);
            Assert.That(ed.scaledPixelsPerPoint, Is.EqualTo(1f), "one screen pixel per canvas pixel, as in Godot's window");
            Assert.That(root.layout.size, Is.EqualTo(canvas), "the panel is Godot's canvas");
            return ed;
        }

        /// <summary>A frame's layout, then _place_panel at the panel's new size (Godot's call_deferred), laid out again.</summary>
        static void LayOut(HudEditor ed)
        {
            ScreenTree.LayOut(ed);
            ed.PlacePanel();
            ScreenTree.LayOut(ed);
        }

        PauseMenu OpenMenu(IHud hud)
        {
            var screen = new VisualElement { name = "Match" };
            var menu = new PauseMenu { MatchHud = hud };
            screen.Add(menu);
            menu.Ready(VIEW, () => new PauseMenu.QuitState("training", false, true, false), () => { }, () => { });
            return menu;
        }

        /// <summary>UI.slider's number beside the slider (the row's second child).</summary>
        static string Number(UiSlider s) => ((Label)s.parent[1]).text;

        /// <summary>A point where _widget_at finds nothing, off the panel (as make_hud_editor.gd scans for one).</summary>
        static Vector2 EmptySpot(HudEditor ed, GVec2 vs)
        {
            var panel = ed.Panel.worldBound;
            for (float y = vs.y * 0.5f; y < vs.y; y += 10f)
                for (float x = vs.x * 0.5f; x < vs.x; x += 10f)
                {
                    var p = new Vector2(x, y);
                    if (HudEditor.WidgetAt(ed.Layout, new GVec2(x, y), vs).Length == 0 && !panel.Contains(p))
                        return p;
                }
            Assert.Fail("no empty spot");
            return Vector2.zero;
        }

        static GDict ToGDict(object golden)
        {
            var d = new GDict();
            foreach (var pair in Golden.Obj(golden))
                d[pair.Key] = pair.Value;            // (numbers as doubles, as GDScript's floats)
            return d;
        }

        /// <summary>A widget's dictionary is Godot's: the same keys, the same strings, the numbers within WIDGET_EPS.</summary>
        static void AssertWidget(GDict mine, object godot, string what)
        {
            var g = Golden.Obj(godot);
            Assert.That(mine, Is.Not.Null, what);
            foreach (var pair in g)
            {
                Assert.That(mine.Has(pair.Key), Is.True, what + " has " + pair.Key);
                object v = mine.Get(pair.Key);
                if (pair.Value is string s)
                {
                    Assert.That(v, Is.EqualTo(s), what + " " + pair.Key);
                    continue;
                }
                Assert.That(GV.IsNum(v), Is.True, what + " " + pair.Key + " is a number");
                Assert.That(GV.Float(v), Is.EqualTo(Golden.Num(pair.Value)).Within(WIDGET_EPS), what + " " + pair.Key);
            }
            Assert.That(mine.Count, Is.EqualTo(g.Count), what + ": its keys");
        }

        /// <summary>Game.save_hud_layout's dictionary: "_v" and each widget's x, y, s, o and a.</summary>
        static void AssertSaved(GDict saved, object godot, string what)
        {
            var g = Golden.Obj(godot);
            Assert.That(saved, Is.Not.Null, what + ": saved");
            Assert.That(saved.Count, Is.EqualTo(g.Count), what + ": the saved keys");
            foreach (var pair in g)
            {
                if (pair.Key == "_v")
                {
                    Assert.That(GV.Int(saved.Get("_v")), Is.EqualTo((long)Golden.Num(pair.Value)), what + ": _v");
                    continue;
                }
                AssertWidget(saved.Get(pair.Key) as GDict, pair.Value, what + ": saved " + pair.Key);
            }
        }

        /// <summary>The editor as it opened on a screen: FIRE selected, its size and opacity, nothing changed.</summary>
        static void AssertOpen(HudEditor ed, Dictionary<string, object> g, string what)
        {
            Assert.That(ed.SelectedId, Is.EqualTo((string)g["selected"]), what + ": selected");
            Assert.That(ed.SelectionLabel.text, Is.EqualTo((string)g["text"]), what + ": the line");
            Assert.That(ed.SizeSlider.Value, Is.EqualTo(Golden.Num(g["size_value"])), what + ": SIZE %");
            Assert.That(ed.AlphaSlider.Value, Is.EqualTo(Golden.Num(g["alpha_value"])), what + ": OPACITY %");
            Assert.That(Number(ed.SizeSlider), Is.EqualTo((string)g["size_text"]), what + ": SIZE %'s number");
            Assert.That(Number(ed.AlphaSlider), Is.EqualTo((string)g["alpha_text"]), what + ": OPACITY %'s number");
            Assert.That(ed.DragIndex, Is.EqualTo(Golden.I(g["drag_index"])), what + ": no finger");
            Assert.That(ed.Dirty, Is.EqualTo((bool)g["dirty"]), what + ": unchanged");
            Assert.That(ed.BackArmed, Is.EqualTo((bool)g["back_armed"]), what + ": BACK not asked");
            Assert.That(UiLayout.IsVisible(ed.Body), Is.EqualTo((bool)g["body_visible"]), what + ": the sliders shown");
            Assert.That(ed.HideButton.text, Is.EqualTo((string)g["hide_text"]), what + ": HIDE");
            Assert.That(ed.CanvasSize, Is.EqualTo(CanvasGolden.V(g["canvas"])), what + ": the editor's size");
        }

        /// <summary>A box container as Godot's: its class and its separation (the theme's when Godot sets none).</summary>
        static void AssertBox(VisualElement e, Dictionary<string, object> g, string what)
        {
            Assert.That(UiKitTests.GodotClassOf(e), Is.EqualTo((string)g["class"]), what);
            var box = (UiBox)e;
            var props = g.TryGetValue("props", out var p) ? Golden.Obj(p) : new Dictionary<string, object>();
            if (props.TryGetValue("theme_override_constants/separation", out var sep))
            {
                Assert.That(box.HasSeparationOverride, Is.True, what + " separation");
                Assert.That(box.Separation, Is.EqualTo(Golden.I(sep)), what + " separation");
            }
            else
            {
                Assert.That(box.HasSeparationOverride, Is.False, what + ": the theme's separation");
            }
            foreach (var pair in props)
                if (pair.Key != "theme_override_constants/separation")
                    Assert.That(UiKitTests.ControlProp(e, pair.Key, pair.Value, what + " " + pair.Key), Is.True, what + " " + pair.Key + ": checked");
        }

        /// <summary>ui.gd row(title, slider(...)): the title, then the slider and its number (ScreenTree has no HSlider:
        /// its range and value here, its look is the kit's, UiKitTests').</summary>
        static void AssertSliderRow(VisualElement row, Dictionary<string, object> g, UiSlider slider, string what)
        {
            AssertBox(row, g, what);
            var rk = Golden.List(g["children"]);
            Assert.That(row.childCount, Is.EqualTo(rk.Count), what + ": the row's children");
            ScreenTree.AssertNode(row[0], Golden.Obj(rk[0]), what + ": the title");
            var inner = row[1];
            var ig = Golden.Obj(rk[1]);
            AssertBox(inner, ig, what + ": the slider's box");
            var ik = Golden.List(ig["children"]);
            Assert.That(inner.childCount, Is.EqualTo(ik.Count), what + ": the slider and its number");
            Assert.That(inner[0], Is.SameAs(slider), what + ": the slider");
            var sg = Golden.Obj(ik[0]);
            Assert.That(UiKitTests.GodotClassOf(slider), Is.EqualTo((string)sg["class"]), what);
            var sp = Golden.Obj(sg["props"]);
            foreach (var pair in sp)
            {
                string at = what + " " + pair.Key;
                switch (pair.Key)
                {
                    case "min_value": Assert.That(slider.MinValue, Is.EqualTo(Golden.Num(pair.Value)), at); break;
                    case "max_value": Assert.That(slider.MaxValue, Is.EqualTo(Golden.Num(pair.Value)), at); break;
                    case "value": Assert.That(slider.Value, Is.EqualTo(Golden.Num(pair.Value)), at); break;
                    case "step": Assert.That(slider.Step, Is.EqualTo(Golden.Num(pair.Value)), at); break;
                    default:
                        if (!pair.Key.StartsWith("theme_override_", StringComparison.Ordinal))
                            Assert.That(UiKitTests.ControlProp(slider, pair.Key, pair.Value, at), Is.True, at + ": checked");
                        break;
                }
            }
            if (!sp.ContainsKey("max_value")) Assert.That(slider.MaxValue, Is.EqualTo(100.0), what + " max_value");
            if (!sp.ContainsKey("step")) Assert.That(slider.Step, Is.EqualTo(1.0), what + " step");
            ScreenTree.AssertNode(inner[1], Golden.Obj(ik[1]), what + ": the number");
        }

        static void AssertVec(GVec2 mine, Vector2 godot, string what)
        {
            Assert.That(mine.x, Is.EqualTo(godot.x).Within(SmalluiGolden.TOLERANCE), what + " x");
            Assert.That(mine.y, Is.EqualTo(godot.y).Within(SmalluiGolden.TOLERANCE), what + " y");
        }

        static void AssertRect(Rect mine, Rect godot, string what)
        {
            Assert.That(mine.x, Is.EqualTo(godot.x).Within(LAYOUT_EPS), what + " x");
            Assert.That(mine.y, Is.EqualTo(godot.y).Within(LAYOUT_EPS), what + " y");
            Assert.That(mine.width, Is.EqualTo(godot.width).Within(LAYOUT_EPS), what + " width");
            Assert.That(mine.height, Is.EqualTo(godot.height).Within(LAYOUT_EPS), what + " height");
        }

        /// <summary>The match's HUD as the editor and the menu use it (IHud): the layout it shows, the selected widget,
        /// the panel's rect, the reloads, how often the controls let go; the rest does nothing.</summary>
        internal sealed class EditorHud : IHud
        {
            public int Reloads, Releases;
            readonly GDict layout = new GDict();

            public event Action PausePressed { add { } remove { } }
            public void Bind(IPlayerControls player, IArenaView arena) { }
            public void ReloadLayout() => Reloads++;
            public void ReleaseAll() => Releases++;
            public bool ControlsShown() => true;
            public void ShowCenter(string text, float seconds, Color? color = null, int fsize = 96, string sub = "") { }
            public void ShowRoundBanner(int roundIndex, string area, string sub = "") { }
            public void SkipRoundBanner() { }
            public void ShowBreak(string title, int mine, int theirs, int won, int nextRound, string area, string sub = "") { }
            public string BreakStep() => "";
            public int BreakScore(bool mine) => 0;
            public void ShowResult(string title, string sub = "", float delay = -1f) { }
            public string ResultTitle() => "";
            public bool ResultWon() => false;

            public void OpenWeaponPick(IReadOnlyList<string> options, string preselect, float seconds, Action<string> onPick,
                IReadOnlyDictionary<string, int> cooldown = null) { }

            public void WatchWeaponPick(IReadOnlyList<string> options, float seconds, string picker) { }

            public void CloseWeaponPick() { }
            public string WeaponPicking() => "";
            public void AddKillFeed(string killer, string victim, string weaponName, string weaponIcon, bool headshot, bool mine, string verb = "") { }

            public void AddTeamFeed(string killer, bool killerAlly, string victim, bool victimAlly, string weaponName, string weaponIcon,
                bool headshot, bool mine, string verb = "") { }

            public void KnockBanner(string victimName) { }
            public void KillBanner(string victimName, bool headshot) { }
            public void OutBanner(string victimName, string cause) { }
            public string BannerKind() => "";
            public void ConfirmKill(Vector3 pos) { }
            public void Reveal(IFighterView f, float seconds = 2.5f) { }
            public void ShotHeard(IFighterView f) { }
            public void GunAlert(IFighterView f) { }
            public void Footstep(IFighterView f) { }
            public bool OnScreen(Vector3 p) => true;
            public void AddDamageDir(Vector3 fromPos, float amount, IFighterView attacker) { }
            public float ButtonDistance(Vector2 pos) => float.PositiveInfinity;
            public float FireScale() => 1f;
            public string HitKind() => "";
            public Rect ScoreRect() => new Rect(0f, 0f, 0f, 0f);
            public string SpectateFriendState(IFighterView who) => "";
            public bool SpectateAddFriend() => false;
            public bool MatchOver { get; set; }
            public float TipsTime { get; set; }
            public int FeedLines { get; set; }
            public bool EditorMode { get; set; }
            public string SelectedId { get; set; } = "";
            public GDict Layout => layout;
            public Rect EditorPanel { get; set; }
        }
    }
}
