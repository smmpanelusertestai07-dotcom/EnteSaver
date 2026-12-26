// Hud lane: HudLayout (scripts/hud_layout.gd) against Godot 4.7.2 running hud_layout.gd itself (Goldens/Hud by
// make_hud.gd: its tables, the default layout, every default widget's pixels on 16 screens with and without a camera
// cutout, place() at 360 positions, what current() and to_save() make of 40 saved files), bit for bit; and the
// checks of the Godot game's own tests (tests/run_tests.gd _test_hud_layout, _test_hud_look, _test_hud_touch_areas)
// that hold the layout itself: the defaults fit, never overlap, keep their edge distance, follow a camera cutout.
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Save.Tests
{
    /// The first game's place for the one widget that stands elsewhere in ours: the medkit, right of the stick
    /// (Tools/ported_from/look.txt). While this is open the table has it at his, so that everything he measured, saved and
    /// moved is held to the bit; our own place has its own tests (TheMedkitKeepsClearOfTheStick, AMedkitAtItsOldPlaceTakesTheNewOne).
    internal sealed class HisPlaces : IDisposable
    {
        readonly GDict medkit = (GDict)HudLayout.DEFAULTS["medkit"];
        readonly object ours, moved = HudLayout.MOVED["medkit"];

        public HisPlaces()
        {
            ours = medkit["x"];
            medkit["x"] = 0.1832;
            HudLayout.MOVED.Erase("medkit");
        }

        public void Dispose()
        {
            medkit["x"] = ours;
            HudLayout.MOVED["medkit"] = moved;
        }
    }

    [Category("Golden")]
    public class HudLayoutTests
    {
        static GoldenObject v5, geometry, migrations;
        static GoldenObject V5 => v5 ??= (GoldenObject)GoldenJson.Load("Hud", "hud_layout_v5.json");
        static GoldenObject Geometry => geometry ??= (GoldenObject)GoldenJson.Load("Hud", "hud_layout_geometry.json");
        internal static GoldenObject Migrations => migrations ??= (GoldenObject)GoldenJson.Load("Hud", "hud_layout_migrations.json");

        [SetUp]
        public void NoCutout()
        {
            HudLayout.Inset = GVec2.ZERO;
            CarryOver.ResetForTests();
        }

        [TearDown]
        public void NoCutoutAgain()
        {
            HudLayout.Inset = GVec2.ZERO;
            CarryOver.ResetForTests();
        }

        // ------------------------------------------------------------ the goldens (Godot 4.7.2, make_hud.gd)

        [Test]
        public void TheTablesAreHudLayoutGds()
        {
            using var his = new HisPlaces();
            GoldenObject g = V5;
            Assert.That(HudLayout.VERSION, Is.EqualTo((long)g["VERSION"]));
            foreach (KeyValuePair<string, double> c in new Dictionary<string, double>
            {
                ["REF_ASPECT"] = HudLayout.REF_ASPECT, ["MIN_ASPECT"] = HudLayout.MIN_ASPECT, ["SIZE_MIN"] = HudLayout.SIZE_MIN,
                ["SIZE_MAX"] = HudLayout.SIZE_MAX, ["OPACITY_MIN"] = HudLayout.OPACITY_MIN, ["PANEL_W"] = HudLayout.PANEL_W,
                ["PANEL_H"] = HudLayout.PANEL_H, ["STRIP_H"] = HudLayout.STRIP_H, ["MIN_TOUCH"] = HudLayout.MIN_TOUCH,
                ["REPICK_DX"] = HudLayout.REPICK_DX, ["REPICK_DY"] = HudLayout.REPICK_DY,
            })
                Num(c.Value, g[c.Key], c.Key);
            Assert.That(HudLayout.ORDER, Is.EqualTo(Strings(g["ORDER"])));
            Assert.That(HudLayout.NET, Is.EqualTo(Strings(g["NET"])));
            Assert.That(HudLayout.DEFAULTS.Keys(), Is.EqualTo(Strings(g["DEFAULTS_ORDER"])), "DEFAULTS in Godot's order");
            foreach (string id in HudLayout.DEFAULTS.Keys())
                Assert.That(((GDict)HudLayout.DEFAULTS[id]).Keys(), Is.EqualTo(new[] { "x", "y", "s", "o", "a" }), id);
            Same(HudLayout.DEFAULTS, g["DEFAULTS"], "DEFAULTS");
            Same(HudLayout.MOVED, g["MOVED"], "MOVED");
            Same(HudLayout.OLD_SIZES, g["OLD_SIZES"], "OLD_SIZES");
            Same(HudLayout.SIZES_1110, g["SIZES_1110"], "SIZES_1110");
            Same(HudLayout.LABELS, g["LABELS"], "LABELS");
            var kinds = (GoldenObject)g["kind"];
            Assert.That(kinds.Keys, Does.Contain("").And.Contain("bogus"));
            foreach (string id in kinds.Keys)
                Assert.That(HudLayout.Kind(id), Is.EqualTo(kinds[id]), "kind(" + id + ")");
            var ranges = (GoldenObject)g["size_range"];
            Assert.That(ranges.Keys, Is.EquivalentTo(HudLayout.DEFAULTS.Keys()));
            foreach (string id in ranges.Keys)
                Vec(HudLayout.SizeRange(id), ranges[id], "size_range(" + id + ")");
        }

        [Test]
        public void TheDefaultLayoutAndItsSaveAreGodots()
        {
            using var his = new HisPlaces();
            GDict def = HudLayout.Resolve(new GDict());
            Assert.That(def.Keys(), Is.EqualTo(HudLayout.DEFAULTS.Keys()));
            foreach (string id in def.Keys())
                Assert.That(((GDict)def[id]).Keys(), Is.EqualTo(new[] { "x", "y", "s", "o", "a", "id" }), id + ": resolve's keys in Godot's order");
            Same(def, V5["resolve_empty"], "resolve({})");
            Same(HudLayout.ToSave(def), V5["to_save_default"], "to_save(resolve({}))");
            Assert.That(HudLayout.Resolve(null).Keys(), Is.EqualTo(def.Keys()), "no layout at all: the defaults");
        }

        [Test]
        public void EveryDefaultWidgetsPixelsAreGodotsOnEveryScreenAndCutout()
        {
            using var his = new HisPlaces();
            GDict def = HudLayout.Resolve(new GDict());
            var screens = (List<object>)Geometry["screens"];
            Assert.That(screens.Count, Is.EqualTo(16));
            int checkedWidgets = 0;
            foreach (GoldenObject s in screens)
            {
                GVec2 vs = V2(s["vs"]);
                HudLayout.Inset = V2(s["inset"]);
                string at = "on " + Text(vs) + " inset " + Text(HudLayout.Inset);
                Num(HudLayout.Unit(vs), s["unit"], "unit " + at);
                GRect2 score = R2(s["score_bar"]);
                var widgets = (GoldenObject)s["widgets"];
                Assert.That(widgets.Keys, Is.EquivalentTo(def.Keys()), at);
                foreach (string id in widgets.Keys)
                {
                    var g = (GoldenObject)widgets[id];
                    var w = (GDict)def[id];
                    string where = id + " " + at;
                    Vec(HudLayout.RawCenter(w, vs), g["raw_center"], where + " raw_center");
                    Vec(HudLayout.Center(w, vs), g["center"], where + " center");
                    Num(HudLayout.SizePx(w, vs), g["size_px"], where + " size_px");
                    Num(HudLayout.Radius(w, vs), g["radius"], where + " radius");
                    Num(HudLayout.TouchRadius(w, vs), g["touch_radius"], where + " touch_radius");
                    Vec(HudLayout.HalfExtent(w, vs), g["half_extent"], where + " half_extent");
                    Rect(HudLayout.HitRect(id, w, vs), g["hit_rect"], where + " hit_rect");
                    var bare = (GDict)HudLayout.DEFAULTS[id];
                    Rect(HudLayout.HitRect(id, bare, vs), g["hit_rect"], where + " hit_rect of a widget without its id");
                    Assert.That(bare.Has("id"), Is.False, "hit_rect leaves the widget it is given as it was");
                    if (g.Has("weapon_main"))
                    {
                        Rect(HudLayout.WeaponMain(w, vs), g["weapon_main"], where + " weapon_main");
                        var slots = (List<object>)g["weapon_slots"];
                        GRect2[] mine = HudLayout.WeaponSlots(w, vs);
                        Assert.That(mine.Length, Is.EqualTo(slots.Count), where);
                        for (int i = 0; i < slots.Count; i++)
                        {
                            Rect(mine[i], slots[i], where + " weapon_slots[" + I(i) + "]");
                            Rect(HudLayout.WeaponSlot(w, vs, i), slots[i], where + " weapon_slot(" + I(i) + ")");
                        }
                    }
                    if (g.Has("minimap_rect"))
                        Rect(HudLayout.MinimapRect(w, vs), g["minimap_rect"], where + " minimap_rect");
                    if (g.Has("ping_spot"))
                    {
                        GVec2? spot = HudLayout.PingSpot(w, vs);
                        if (g["ping_spot"] == null)
                            Assert.That(spot, Is.Null, where + " ping_spot");
                        else
                            Vec(spot.Value, g["ping_spot"], where + " ping_spot");
                        Chip(HudLayout.PingBox(w, vs, score, TextWidth), g["ping_box_score_bar"], where + " ping_box(score bar)");
                        Chip(HudLayout.PingBox(w, vs, new GRect2(), TextWidth), g["ping_box_no_avoid"], where + " ping_box(Rect2())");
                    }
                    checkedWidgets++;
                }
            }
            Assert.That(checkedWidgets, Is.EqualTo(16 * 22));

            HudLayout.Inset = GVec2.ZERO;
            var right = (GoldenObject)Geometry["right_gear"];
            GDict gear = ToGDict(right["widget"]);
            GVec2 rvs = V2(right["vs"]);
            Assert.That(right["ping_spot"], Is.Null);
            Assert.That(HudLayout.PingSpot(gear, rvs), Is.Null, "a gear in the right half has no ping beside it");
            Assert.That(HudLayout.PingBox(gear, rvs, new GRect2(), TextWidth).Shown, Is.False, "ping_box: {}");
        }

        [Test]
        public void PlacePicksTheAnchorAndPlaceAsGodot()
        {
            var cases = (List<object>)Geometry["place"];
            Assert.That(cases.Count, Is.EqualTo(360));
            foreach (GoldenObject c in cases)
            {
                GVec2 vs = V2(c["vs"]);
                HudLayout.Inset = V2(c["inset"]);
                GVec2 pos = V2(c["pos"]);
                var w = new GDict { ["x"] = 0.5, ["y"] = 0.5, ["s"] = 0.1, ["o"] = 0.9, ["a"] = "c", ["id"] = "jump" };
                HudLayout.Place(w, pos, vs);
                string where = "place at " + Text(pos) + " on " + Text(vs) + " inset " + Text(HudLayout.Inset);
                Assert.That(w["a"], Is.EqualTo(c["a"]), where);
                Num(GV.Float(w["x"]), c["x"], where + " x");
                Num(GV.Float(w["y"]), c["y"], where + " y");
            }
        }

        [Test]
        public void EverySavedLayoutResolvesAndSavesAsGodot()
        {
            using var his = new HisPlaces();
            var cases = (List<object>)Migrations["cases"];
            Assert.That(cases.Count, Is.EqualTo(42));
            foreach (GoldenObject c in cases)
            {
                string name = (string)c["name"];
                object text = (string)c["read_from"] == "file" ? c["file"] : (string)c["read_from"] == "bak" ? c["bak"] : null;
                GDict saved = text == null ? new GDict() : (GDict)GodotJson.ParseString((string)text);
                GDict current = HudLayout.Current(saved);
                Same(current, c["current"], name + ": current()");
                Same(HudLayout.ToSave(current), c["to_save"], name + ": to_save(current())");
                Assert.That(HudLayout.Resolve(HudLayout.ToSave(current)).Keys(), Is.EqualTo(current.Keys()), name);
            }
            Same(HudLayout.ToSave(ToGDict(Migrations["custom_layout"])), Migrations["custom_to_save"], "the player's own layout saved");
        }

        // ------------------------------------------------------------ the Godot game's own checks (tests/run_tests.gd)

        [Test]
        public void ASavedLayoutIsCheckedAsTheGodotGameChecksIt()
        {
            // _test_hud_layout
            GDict lay = HudLayout.Resolve(Json("{\"fire_r\": {\"x\": 2.0, \"y\": -1.0, \"s\": 9.0, \"o\": 3.0}, \"jump\": {\"o\": 0.12}, "
                + "\"crouch\": {\"o\": 0.0}, \"scope\": {\"x\": \"left\", \"a\": \"up\"}, \"bogus\": {}}"));
            Assert.That(lay.Has("fire_r") && !lay.Has("bogus"), "layout keeps only known widgets");
            Assert.That(D(lay, "fire_r", "x"), Is.EqualTo(0.98));
            Assert.That(D(lay, "fire_r", "y"), Is.EqualTo(0.04), "layout clamps position");
            Assert.That(D(lay, "fire_r", "s"), Is.EqualTo((double)HudLayout.SizeRange("fire_r").y), "layout clamps size");
            GDict big = HudLayout.Resolve(Json("{\"fire_r\": {\"s\": 0.5}, \"jump\": {\"s\": 0.3}, \"weapons\": {\"s\": 0.2}}"));
            Assert.That(D(big, "fire_r", "s"), Is.EqualTo(0.45).Within(1e-5));
            Assert.That(D(big, "jump", "s"), Is.EqualTo(0.3).Within(1e-5));
            Assert.That(D(big, "weapons", "s"), Is.EqualTo(0.2).Within(1e-5), "sizes saved with the older (bigger) defaults stay");
            Assert.That(D(lay, "fire_r", "o"), Is.EqualTo(1.0));
            Assert.That(D(lay, "jump", "o"), Is.EqualTo(0.12).Within(1e-5), "layout clamps opacity to 10..100 %");
            Assert.That(D(lay, "crouch", "o"), Is.EqualTo(D(HudLayout.DEFAULTS, "crouch", "o")), "an invisible control falls back to the default");
            Assert.That(D(lay, "scope", "x"), Is.EqualTo(D(HudLayout.DEFAULTS, "scope", "x")));
            Assert.That(((GDict)lay["scope"])["a"], Is.EqualTo("r"), "wrongly typed values are ignored");
            GDict saved = HudLayout.ToSave(lay);
            GDict back = HudLayout.Resolve(saved);
            Assert.That(saved["_v"], Is.EqualTo(HudLayout.VERSION));
            Assert.That(D(back, "jump", "o"), Is.EqualTo(D(lay, "jump", "o")).Within(1e-5));
            Assert.That(D(back, "fire_r", "x"), Is.EqualTo(D(lay, "fire_r", "x")).Within(1e-5), "saved layout loads back the same");
            Assert.That(D(HudLayout.Current(Json("{\"fire_r\": {\"x\": 0.3}}")), "fire_r", "x"), Is.EqualTo(D(HudLayout.DEFAULTS, "fire_r", "x")),
                "a layout from an older HUD version is ignored");
            Assert.That(D(HudLayout.Current(Json("{\"_v\": [], \"fire_r\": {\"x\": 0.3}}")), "fire_r", "x"),
                Is.EqualTo(D(HudLayout.DEFAULTS, "fire_r", "x")), "a layout with a wrongly typed version is ignored");
            Assert.That(D(HudLayout.Current(Json("{\"_v\": 5, \"fire_r\": {\"x\": 0.3}}")), "fire_r", "x"), Is.EqualTo(0.3), "this version's is taken");

            GDict def = HudLayout.Resolve(new GDict());
            var phone = new GVec2(2400, 1080);
            foreach (GVec2 vs in new[] { new GVec2(1280, 720), phone, new GVec2(1560, 720) })
            {
                var offScreen = new List<string>();
                var drift = new List<string>();
                var unanchored = new List<string>();
                foreach (string id in HudLayout.DEFAULTS.Keys())
                {
                    var w = (GDict)def[id];
                    GVec2 c = HudLayout.Center(w, vs);
                    GDict moved = w.Duplicate();
                    HudLayout.Place(moved, c, vs);
                    if (!HudLayout.Center(moved, vs).IsEqualApprox(c))
                        drift.Add(id);
                    if (id != "joystick" && !Encloses(new GRect2(GVec2.ZERO, vs), HudLayout.HitRect(id, w, vs)))
                        offScreen.Add(id);
                    string a = (string)w["a"];
                    if (a != "c" && id != "joystick")
                    {
                        GVec2 reference = HudLayout.Center(w, phone);
                        double edge = a == "l" ? c.x : (double)vs.x - c.x;
                        double refEdge = a == "l" ? reference.x : (double)phone.x - reference.x;
                        if (Math.Abs(edge / vs.y - refEdge / phone.y) > 0.002)
                            unanchored.Add(id);
                    }
                }
                Assert.That(offScreen, Is.Empty, "default widgets fit on a " + Text(vs) + " screen");
                Assert.That(drift, Is.Empty, "place() then center() gives the same spot on " + Text(vs));
                Assert.That(unanchored, Is.Empty, "edge-anchored widgets keep their edge distance on " + Text(vs));
                GRect2 main = HudLayout.WeaponMain((GDict)def["weapons"], vs);
                GRect2[] slots = HudLayout.WeaponSlots((GDict)def["weapons"], vs);
                Assert.That(End(slots[0]).x < slots[1].position.x && End(slots[1]).x < slots[2].position.x, "three non-overlapping weapon slots");
                Assert.That(End(main).y <= slots[0].position.y && Encloses(new GRect2(GVec2.ZERO, vs), Merge(main, slots[2])),
                    "weapon panel: main slot above the small ones, on screen (" + Text(vs) + ")");
            }
            Assert.That(HudLayout.Center((GDict)def["fire_r"], new GVec2(1560, 720)).x, Is.GreaterThan(1200f), "layout scales to wide (19.5:9) screens");
        }

        [Test]
        public void TheWeaponPanelAndChangeGunSitAsTheGodotGameChecks()
        {
            // _test_hud_look (the layout's part)
            GDict def = HudLayout.Resolve(new GDict());
            var pic = new GVec2(1280, 720);
            GRect2 main = HudLayout.WeaponMain((GDict)def["weapons"], pic);
            double centreX = ((double)main.position.x + main.size.x * 0.5) / pic.x;
            Assert.That(Math.Abs(main.size.x / pic.x - 0.19) < 0.004 && pic.x - End(main).x < 4.0 && Math.Abs(centreX - 0.91) <= 0.01,
                "the weapon panel is 0.19 of a 16:9 frame wide, in the corner");
            GDict old = HudLayout.Resolve(Json("{\"weapons\": {\"x\": 0.9184, \"y\": 0.1535, \"s\": 0.13, \"o\": 0.5, \"a\": \"r\"}}"));
            Assert.That(D(old, "weapons", "x"), Is.EqualTo(D(HudLayout.DEFAULTS, "weapons", "x")));
            Assert.That(D(old, "weapons", "s"), Is.EqualTo(0.13).Within(1e-5));
            Assert.That(D(old, "weapons", "o"), Is.EqualTo(0.5).Within(1e-5), "a weapon panel at its earlier default place follows the new one");
            GDict kept = HudLayout.Resolve(Json("{\"weapons\": {\"x\": 0.7, \"y\": 0.3, \"a\": \"r\"}}"));
            Assert.That(D(kept, "weapons", "x"), Is.EqualTo(0.7).Within(1e-5));
            Assert.That(D(kept, "weapons", "y"), Is.EqualTo(0.3).Within(1e-5), "a weapon panel the player moved stays where it was put");
            var rw = (GDict)def["repick"];
            foreach (GVec2 vs in new[] { new GVec2(1280, 800), pic, new GVec2(1560, 720), new GVec2(1760, 720), new GVec2(2400, 1080) })
            {
                GVec2 c = HudLayout.Center(rw, vs);
                GRect2[] row = HudLayout.WeaponSlots((GDict)def["weapons"], vs);
                GRect2 slot1 = HudLayout.WeaponMain((GDict)def["weapons"], vs);
                double reach = HudLayout.TouchRadius(rw, vs) * 1.15;
                double leftEdge = Math.Min(slot1.position.x, row[0].position.x);
                Assert.That(HudLayout.Kind("repick") == "button" && Contains(HudLayout.ORDER, "repick")
                    && c.x + reach < leftEdge - 4.0 && c.y > slot1.position.y && c.y < End(slot1).y + 0.012 * vs.y
                    && leftEdge - c.x < 0.15 * HudLayout.Unit(vs) && reach * 2.0 >= TouchMin
                    && HudLayout.Radius(rw, vs) * 2.0 < 0.07 * HudLayout.Unit(vs) + 0.5,
                    "CHANGE GUN: a small button left of the weapon panel, a full touch target on " + Text(vs));
            }
            GVec2 at = HudLayout.Center(rw, pic);
            Assert.That(Math.Abs(at.x / pic.x - 0.732) < 0.01 && Math.Abs(at.y / pic.y - 0.145) < 0.01, "CHANGE GUN at the frame's (0.732, 0.145)");
            string[] movedPanels =
            {
                "{\"x\": 0.09, \"y\": 0.5, \"a\": \"l\"}", "{\"x\": 0.5, \"y\": 0.6, \"a\": \"c\"}", "{\"x\": 0.7, \"y\": 0.3, \"a\": \"r\"}",
                "{\"x\": 0.9224, \"y\": 0.1535, \"s\": 0.2, \"a\": \"r\"}", "{\"x\": 0.98, \"y\": 0.04, \"s\": 0.15, \"a\": \"r\"}",
                "{\"x\": 0.3, \"y\": 0.96, \"s\": 0.2, \"a\": \"l\"}",
            };
            foreach (string mp in movedPanels)
            {
                GDict panelSaved = Json(mp);
                GDict lay = HudLayout.Resolve(new GDict { ["weapons"] = panelSaved });
                foreach (GVec2 vs in new[] { pic, new GVec2(1560, 720) })
                {
                    GVec2 c = HudLayout.Center((GDict)lay["repick"], vs);
                    double reach = HudLayout.TouchRadius((GDict)lay["repick"], vs) * 1.15;
                    GRect2[] row = HudLayout.WeaponSlots((GDict)lay["weapons"], vs);
                    GRect2 panel = Merge(HudLayout.WeaponMain((GDict)lay["weapons"], vs), row[2]).Grow(4);
                    var near = new GVec2((float)GMath.Clampf(c.x, panel.position.x, End(panel).x), (float)GMath.Clampf(c.y, panel.position.y, End(panel).y));
                    bool level = c.y > panel.position.y && c.y < End(panel).y;
                    bool leftEnd = (string)panelSaved["a"] == "l" && GV.Float(panelSaved["x"]) < 0.2;
                    string where = mp + " on " + Text(vs);
                    Assert.That(near.DistanceTo(c), Is.GreaterThanOrEqualTo(reach), where + ": clear of the panel");
                    Assert.That(near.DistanceTo(c), Is.LessThanOrEqualTo(1.3 * D(lay, "weapons", "s") * HudLayout.Unit(vs)), where + ": within 1.3 slot heights");
                    Assert.That(level, where + ": level with it");
                    Assert.That(c.x > End(panel).x, Is.EqualTo(leftEnd), where + ": on its inner side");
                    Assert.That(new GRect2(GVec2.ZERO, vs).HasPoint(c), where + ": on screen");
                }
            }
            GDict own = HudLayout.Resolve(Json("{\"weapons\": {\"x\": 0.09, \"y\": 0.5, \"a\": \"l\"}, \"repick\": {\"x\": 0.5, \"y\": 0.5, \"s\": 0.065, \"o\": 0.9, \"a\": \"c\"}}"));
            Assert.That(D(own, "repick", "x"), Is.EqualTo(0.5));
            Assert.That(D(own, "repick", "y"), Is.EqualTo(0.5));
            Assert.That(((GDict)own["repick"])["a"], Is.EqualTo("c"));
            Assert.That(D(HudLayout.Resolve(HudLayout.ToSave(own)), "repick", "x"), Is.EqualTo(D(own, "repick", "x")), "a CHANGE GUN the player placed stays");
            Assert.That(HudLayout.LABELS["repick"], Is.EqualTo("CHANGE GUN"));
        }

        [Test]
        public void NoTwoDefaultTouchAreasOverlapAndACutoutMovesTheEdgeWidgetsIn()
        {
            // _test_hud_touch_areas
            GDict def = HudLayout.Resolve(new GDict());
            foreach (GVec2 vs in new[] { new GVec2(1280, 800), new GVec2(1280, 720), new GVec2(1440, 720), new GVec2(1560, 720), new GVec2(1600, 720), new GVec2(1760, 720) })
            {
                double u = HudLayout.Unit(vs);
                var areas = new Dictionary<string, List<object>>();
                var ids = new List<string>();
                foreach (string id in HudLayout.DEFAULTS.Keys())
                {
                    var w = (GDict)def[id];
                    switch (HudLayout.Kind(id))
                    {
                        case "button":
                            GVec2 c = HudLayout.Center(w, vs);
                            areas[id] = new List<object> { new Circle(c.x, c.y, HudLayout.TouchRadius(w, vs) * 1.15) };
                            break;
                        case "panel":
                            GRect2[] slots = HudLayout.WeaponSlots(w, vs);
                            areas[id] = new List<object> { HudLayout.WeaponMain(w, vs).Grow(4), slots[0].Grow(4), slots[1].Grow(4), slots[2].Grow(4) };
                            break;
                        case "square":
                            areas[id] = new List<object> { HudLayout.MinimapRect(w, vs) };
                            break;
                        default:
                            continue;
                    }
                    ids.Add(id);
                }
                var score = new GRect2(new GVec2((float)(vs.x * 0.5 - 0.33 * u), 0f), new GVec2((float)(0.66 * u), (float)(0.09 * u)));
                var overlaps = new List<string>();
                for (int i = 0; i < ids.Count; i++)
                {
                    for (int j = i + 1; j < ids.Count; j++)
                    {
                        if ((ids[i] == "settings" && ids[j] == "weapons") || (ids[i] == "weapons" && ids[j] == "settings"))
                            continue;
                        if (AreasMeet(areas[ids[i]], areas[ids[j]]))
                            overlaps.Add(ids[i] + "+" + ids[j]);
                    }
                    if (HudLayout.Kind(ids[i]) == "button" && AreasMeet(areas[ids[i]], new List<object> { score }))
                        overlaps.Add(ids[i] + "+score bar");
                }
                Assert.That(overlaps, Is.Empty, "no two default touch areas overlap on " + Text(vs));
            }
            GDict old = HudLayout.Resolve(Json("{\"prone\": {\"x\": 0.673, \"y\": 0.073, \"s\": 0.12, \"o\": 0.5, \"a\": \"c\"}, \"jump\": {\"x\": 0.5, \"y\": 0.5, \"a\": \"c\"}}"));
            Assert.That(D(old, "prone", "x"), Is.EqualTo(D(HudLayout.DEFAULTS, "prone", "x")));
            Assert.That(((GDict)old["prone"])["a"], Is.EqualTo("r"));
            Assert.That(D(old, "prone", "s"), Is.EqualTo(0.12).Within(1e-5));
            Assert.That(D(old, "prone", "o"), Is.EqualTo(0.5).Within(1e-5));
            Assert.That(D(old, "jump", "x"), Is.EqualTo(0.5), "a saved PRONE at its old place moves to the new one, keeping its size");

            var wide = new GVec2(1560, 720);
            HudLayout.Inset = new GVec2(64, 0);
            double shifted = HudLayout.Center((GDict)def["medkit"], wide).x - 64.0;
            HudLayout.Inset = GVec2.ZERO;
            double plain = HudLayout.Center((GDict)def["medkit"], wide).x;
            HudLayout.Inset = new GVec2(64, 30);
            foreach (string id in HudLayout.DEFAULTS.Keys())
            {
                var w = (GDict)def[id];
                GRect2 r = HudLayout.HitRect(id, w, wide);
                GDict moved = w.Duplicate();
                HudLayout.Place(moved, HudLayout.Center(w, wide), wide);
                Assert.That(r.position.x >= 64.0 && End(r).x <= wide.x - 30.0, id + ": nothing stays under the cutout");
                Assert.That(HudLayout.Center(moved, wide).IsEqualApprox(HudLayout.Center(w, wide)), id + ": place() keeps the spot with a cutout");
            }
            HudLayout.Inset = GVec2.ZERO;
            Assert.That(GMath.IsEqualApprox(shifted, plain), "a camera cutout moves the edge-anchored widgets in by its width");
        }

        /// A thumb at full push stands on the stick's ring: the medkit keeps 40 pixels of 960 clear of it, with all the room
        /// round its disc that counts as a tap, and it stays left of the health line's block on every screen.
        [Test]
        public void TheMedkitKeepsClearOfTheStick()
        {
            GDict def = HudLayout.Resolve(new GDict());
            foreach (double aspect in new[] { 16.0 / 9.0, 18.0 / 9.0, 20.0 / 9.0, 22.0 / 9.0 })
            {
                var vs = new GVec2((float)Math.Round(960.0 * aspect), 960);
                GDict stick = (GDict)def["joystick"], kit = (GDict)def["medkit"];
                double apart = (HudLayout.Center(stick, vs) - HudLayout.Center(kit, vs)).Length();
                Assert.That(apart - HudLayout.Radius(stick, vs) - HudLayout.TouchRadius(kit, vs) * 1.15, Is.GreaterThanOrEqualTo(40.0), "at " + Text(vs));
                Assert.That(HudLayout.Center(kit, vs).x + HudLayout.Radius(kit, vs), Is.LessThan(vs.x * 0.39), "left of the health line, at " + Text(vs));
            }
        }

        /// A saved layout whose medkit was never moved gets the new place, with the size and the opacity the player gave it; one
        /// that was moved, by as little as the editor allows, stays.
        [Test]
        public void AMedkitAtItsOldPlaceTakesTheNewOne()
        {
            GDict old = HudLayout.Current(Json("{\"_v\": 5, \"medkit\": {\"x\": 0.1832, \"y\": 0.897, \"s\": 0.12, \"o\": 0.5, \"a\": \"l\"}}"));
            Assert.That(D(old, "medkit", "x"), Is.EqualTo(D(HudLayout.DEFAULTS, "medkit", "x")));
            Assert.That(D(old, "medkit", "s"), Is.EqualTo(0.12).Within(1e-5));
            Assert.That(D(old, "medkit", "o"), Is.EqualTo(0.5).Within(1e-5));
            foreach (string place in new[] { "\"x\": 0.1842, \"y\": 0.897, \"a\": \"l\"", "\"x\": 0.1832, \"y\": 0.89, \"a\": \"l\"" })
            {
                GDict own = HudLayout.Current(Json("{\"_v\": 5, \"medkit\": {" + place + "}}"));
                Assert.That(D(own, "medkit", "x"), Is.LessThan(0.19), "the player's own place: " + place);
            }
        }

        // ------------------------------------------------------------ helpers

        /// HudDraw.text_width as Godot measured the ping chip's number (hud_draw_helpers.json text_width).
        static double TextWidth(string text, int size, string kind)
        {
            foreach (List<object> row in (List<object>)HudDrawHelpers["text_width"])
            {
                if ((string)row[0] == text && (long)row[1] == size && (string)row[2] == kind)
                    return Convert.ToDouble(row[3], CultureInfo.InvariantCulture);
            }
            throw new InvalidOperationException("no golden width for " + text + " " + I(size) + " " + kind);
        }

        /// UI.TOUCH_MIN (scripts/ui.gd): the smallest touch target, px at 720.
        const double TouchMin = 56.0;

        static GoldenObject drawHelpers;
        static GoldenObject HudDrawHelpers => drawHelpers ??= (GoldenObject)GoldenJson.Load("Hud", "hud_draw_helpers.json");

        sealed class Circle
        {
            public readonly double X, Y, R;
            public Circle(double x, double y, double r) { X = x; Y = y; R = r; }
        }

        /// run_tests.gd _areas_meet: circles (x, y, r) and rects.
        static bool AreasMeet(List<object> a, List<object> b)
        {
            foreach (object p in a)
            {
                foreach (object q in b)
                {
                    if (p is Circle cp && q is Circle cq)
                    {
                        if (new GVec2((float)cp.X, (float)cp.Y).DistanceTo(new GVec2((float)cq.X, (float)cq.Y)) < cp.R + cq.R)
                            return true;
                    }
                    else if (p is GRect2 rp && q is GRect2 rq)
                    {
                        if (Intersects(rp, rq))
                            return true;
                    }
                    else
                    {
                        Circle c = p as Circle ?? (Circle)q;
                        GRect2 r = p is GRect2 pr ? pr : (GRect2)q;
                        var near = new GVec2((float)GMath.Clampf(c.X, r.position.x, End(r).x), (float)GMath.Clampf(c.Y, r.position.y, End(r).y));
                        if (near.DistanceTo(new GVec2((float)c.X, (float)c.Y)) < c.R)
                            return true;
                    }
                }
            }
            return false;
        }

        internal static GVec2 End(GRect2 r) => r.position + r.size;

        /// Rect2.intersects (no touching edges).
        static bool Intersects(GRect2 a, GRect2 b) =>
            a.position.x < End(b).x && End(a).x > b.position.x && a.position.y < End(b).y && End(a).y > b.position.y;

        /// Rect2.encloses.
        static bool Encloses(GRect2 outer, GRect2 inner) =>
            inner.position.x >= outer.position.x && inner.position.y >= outer.position.y
            && End(inner).x <= End(outer).x && End(inner).y <= End(outer).y;

        /// Rect2.merge.
        static GRect2 Merge(GRect2 a, GRect2 b)
        {
            var p = new GVec2(Math.Min(a.position.x, b.position.x), Math.Min(a.position.y, b.position.y));
            var e = new GVec2(Math.Max(End(a).x, End(b).x), Math.Max(End(a).y, End(b).y));
            return new GRect2(p, e - p);
        }

        static bool Contains(IReadOnlyList<string> list, string id)
        {
            foreach (string s in list)
            {
                if (s == id)
                    return true;
            }
            return false;
        }

        static GDict Json(string text) => (GDict)GodotJson.ParseString(text);

        static double D(GDict layout, string id, string key) => GV.Float(((GDict)layout[id])[key]);

        static List<string> Strings(object golden) => ((List<object>)golden).ConvertAll(o => (string)o);

        internal static GVec2 V2(object golden)
        {
            var l = (List<object>)golden;
            return new GVec2((float)Convert.ToDouble(l[0], CultureInfo.InvariantCulture), (float)Convert.ToDouble(l[1], CultureInfo.InvariantCulture));
        }

        static GRect2 R2(object golden)
        {
            var l = (List<object>)golden;
            return new GRect2((float)G(l[0]), (float)G(l[1]), (float)G(l[2]), (float)G(l[3]));
        }

        static double G(object n) => Convert.ToDouble(n, CultureInfo.InvariantCulture);

        static string I(long i) => i.ToString(CultureInfo.InvariantCulture);

        static string Text(GVec2 v) => "(" + G(v.x).ToString("R", CultureInfo.InvariantCulture) + ", " + G(v.y).ToString("R", CultureInfo.InvariantCulture) + ")";

        /// A golden number (an int's or a float's spelling) is this double, bit for bit.
        internal static void Num(double actual, object golden, string where)
        {
            Assert.That(golden, Is.TypeOf<double>().Or.TypeOf<long>(), where + ": a number in the golden");
            Assert.That(BitConverter.DoubleToInt64Bits(actual), Is.EqualTo(BitConverter.DoubleToInt64Bits(G(golden))),
                where + ": " + actual.ToString("R", CultureInfo.InvariantCulture) + " is not Godot's " + G(golden).ToString("R", CultureInfo.InvariantCulture));
        }

        /// A golden Vector2 [x, y] (float32 values) is this GVec2.
        static void Vec(GVec2 actual, object golden, string where)
        {
            var l = (List<object>)golden;
            Assert.That(l.Count, Is.EqualTo(2), where);
            Num(actual.x, l[0], where + ".x");
            Num(actual.y, l[1], where + ".y");
        }

        /// A golden Rect2 [x, y, w, h] is this GRect2.
        static void Rect(GRect2 actual, object golden, string where)
        {
            var l = (List<object>)golden;
            Assert.That(l.Count, Is.EqualTo(4), where);
            Num(actual.position.x, l[0], where + ".position.x");
            Num(actual.position.y, l[1], where + ".position.y");
            Num(actual.size.x, l[2], where + ".size.x");
            Num(actual.size.y, l[3], where + ".size.y");
        }

        static void Chip(PingChip actual, object golden, string where)
        {
            var g = (GoldenObject)golden;
            if (g.Keys.Count == 0)
            {
                Assert.That(actual.Shown, Is.False, where + ": {}");
                return;
            }
            Assert.That(actual.Shown, where);
            Assert.That(actual.Compact, Is.EqualTo(g["compact"]), where + " compact");
            Num(actual.H, g["h"], where + " h");
            Vec(actual.Pos, g["pos"], where + " pos");
            Rect(actual.Rect, g["rect"], where + " rect");
        }

        /// A GDict (or list, or value) is the golden's: the same keys (in any order: the goldens' dictionaries were
        /// written with sorted keys), strings and bools equal, numbers of the same spelling (an int a long, a float a
        /// double) bit for bit.
        internal static void Same(object actual, object golden, string where)
        {
            switch (golden)
            {
                case GoldenObject g:
                    Assert.That(actual, Is.TypeOf<GDict>(), where);
                    var d = (GDict)actual;
                    Assert.That(d.Keys(), Is.EquivalentTo(g.Keys), where + ": the keys");
                    foreach (string k in g.Keys)
                        Same(d[k], g[k], where + "." + k);
                    return;
                case List<object> l:
                    Assert.That(actual, Is.InstanceOf<List<object>>(), where);
                    var a = (List<object>)actual;
                    Assert.That(a.Count, Is.EqualTo(l.Count), where + ": the size");
                    for (int i = 0; i < l.Count; i++)
                        Same(a[i], l[i], where + "[" + I(i) + "]");
                    return;
                case long n:
                    Assert.That(actual, Is.TypeOf<long>().And.EqualTo(n), where);
                    return;
                case double _:
                    Assert.That(actual, Is.TypeOf<double>(), where);
                    Num((double)actual, golden, where);
                    return;
                default:
                    Assert.That(actual, Is.EqualTo(golden), where);
                    return;
            }
        }

        /// A golden dictionary as the game holds one (numbers as spelled: long or double).
        internal static GDict ToGDict(object golden)
        {
            var g = (GoldenObject)golden;
            var d = new GDict();
            foreach (string k in g.Keys)
                d[k] = g[k] is GoldenObject inner ? ToGDict(inner) : g[k] is List<object> l ? l.ConvertAll(ToValue) : g[k];
            return d;
        }

        static object ToValue(object v) => v is GoldenObject g ? ToGDict(g) : v is List<object> l ? l.ConvertAll(ToValue) : v;
    }
}
