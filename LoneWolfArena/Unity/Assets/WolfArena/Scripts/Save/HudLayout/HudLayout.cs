// HudLayout (hud lane) = scripts/hud_layout.gd (unchanged on main since the pin 19eeff1), function by function, engine
// free: the default places of the movable HUD widgets, the saved layout's checks (resolve, current, to_save) and the
// helpers that put a widget on any screen. It lives in WolfArena.Save beside GameState.HudLayout, which holds the
// saved layout (game.gd hud_layout); the HUD (WolfArena.UI.Hud), the HUD editor and the settings' HUD picture read it.
// hud_layout.gd: "A widget is x: centre x as a fraction of the 20:9 reference width, y: centre y (fraction of height),
// s: size as a fraction of the screen height (button diameter, minimap side, weapon slot height), o: opacity 0.1 .. 1,
// a: anchor "l" | "c" | "r". The anchor keeps the widget's distance to that screen edge (or to the centre) constant in
// screen heights, so the 20:9 layout keeps its look from 16:9 to 22:9; on screens narrower than 16:9 (tablets) the
// whole HUD shrinks to fit." A widget is a GDict (as in Godot: the HUD editor changes it in place, to_save writes it).
// Numbers as in GDScript: its floats are doubles and a Vector2 / Rect2 holds float32 (GVec2, GRect2), rounded where
// Godot builds one; checked bit for bit against Godot 4.7.2 running hud_layout.gd itself (Goldens/Hud/hud_layout_v5,
// hud_layout_geometry, hud_layout_migrations; Goldens/Save/hud). Per frame nothing is allocated: the HUD reads the
// widgets of a resolved layout (they carry their id) through Center, Radius, TouchRadius, WeaponMain, WeaponSlot.
using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Save
{
    /// hud_layout.gd's ping_box(): the chip beside a left gear (Shown false: Godot's {}, the gear sits in the right half).
    public struct PingChip
    {
        public bool Shown;
        /// The chip's whole box (bars, number, the DIRECT / RELAY tag under it).
        public GRect2 Rect;
        public bool Compact;
        /// The bars' left end and vertical centre.
        public GVec2 Pos;
        /// The bars' height.
        public double H;
    }

    /// HudDraw.text_width(text, font_size, kind) for the engine-free ping chip (the HUD passes the canvas's own).
    public delegate double TextWidthFn(string text, int fontSize, string kind);

    public static class HudLayout
    {
        public const long VERSION = 5;
        public const double REF_ASPECT = 20.0 / 9.0;
        public const double MIN_ASPECT = 16.0 / 9.0;
        /// Editor size range relative to the default (50 .. 200 %).
        public const double SIZE_MIN = 0.5;
        public const double SIZE_MAX = 2.0;
        /// Editor opacity range 10 .. 100 %.
        public const double OPACITY_MIN = 0.1;
        /// Weapon panel width in slot heights (0.19 of a 16:9 frame, the reference's).
        public const double PANEL_W = 3.14;
        /// Main slot (1) + gap + the row of small slots.
        public const double PANEL_H = 2.05;
        /// Zone status strip under the minimap, in minimap sides.
        public const double STRIP_H = 0.17;
        /// Smallest touch radius (screen heights) of a round button (taps count to 1.15 x it: 60 px at 720).
        public const double MIN_TOUCH = 0.036;
        /// CHANGE GUN beside a weapon panel: its centre from the panel's, in slot heights (x: to the left, clear of
        /// the panel; y: level with the main slot's lower edge), as by default.
        public const double REPICK_DX = 2.815;
        public const double REPICK_DY = -0.08;

        /// The screen's sides that a camera cutout covers, in canvas pixels (x left, y right; the HUD and the editor
        /// keep it up to date from the safe area): edge-anchored widgets keep their distance to the safe area's edge,
        /// and nothing is kept on screen under the cutout. (Godot's static var: one for the game, main thread only.)
        public static GVec2 Inset = GVec2.ZERO;

        /// Hit-test order (first wins when two widgets overlap) and editor list.
        public static readonly IReadOnlyList<string> ORDER = new[]
        {
            "settings", "repick", "weapons", "fire_r", "fire_l", "scope", "freelook", "wall", "jump", "crouch", "prone", "sprint",
            "medkit", "grenade", "reload", "swap", "minimap", "joystick",
        };

        /// The network layer's buttons with a place of their own (an online match: HudNet draws them and takes their
        /// touches; TALK, CHAT and MUTE follow SPEAKER and MIC). The HUD editor lists them after ORDER.
        public static readonly IReadOnlyList<string> NET = new[] { "speaker", "mic", "quickchat", "marker" };

        /// Every widget's default {x, y, s, o, a}, in Godot's order. Read only (Godot's const).
        public static readonly GDict DEFAULTS = Table(
            "joystick", W(0.135, 0.75, 0.23, 0.8, "l"),
            "fire_r", W(0.8624, 0.687, 0.17, 0.9, "r"),
            "fire_l", W(0.044, 0.64, 0.13, 0.85, "l"),
            "scope", W(0.964, 0.53, 0.122, 0.85, "r"),
            "freelook", W(0.964, 0.4, 0.09, 0.85, "r"),
            "wall", W(0.7904, 0.757, 0.106, 0.85, "r"),
            "jump", W(0.964, 0.7, 0.115, 0.85, "r"),
            "crouch", W(0.964, 0.9, 0.115, 0.85, "r"),
            "prone", W(0.8952, 0.9, 0.115, 0.85, "r"),
            "sprint", W(0.136, 0.49, 0.115, 0.85, "l"),
            // (ours: right of the stick, where a left thumb at full push does not touch it; the first game had it at 0.1832)
            "medkit", W(0.27, 0.897, 0.108, 0.85, "l"),
            "grenade", W(0.7408, 0.9, 0.106, 0.85, "r"),
            // RELOAD and SWITCH (on by default): up and left of the scope, in FIRE's column above it, never between
            // the crosshair and FIRE; the size of the reference's quick buttons
            "reload", W(0.9, 0.47, 0.086, 0.85, "r"),
            "swap", W(0.848, 0.47, 0.086, 0.85, "r"),
            "settings", W(0.148, 0.04, 0.057, 0.9, "l"),
            "weapons", W(0.9224, 0.1535, 0.108, 0.95, "r"),
            // CHANGE GUN (the target dummy only): a small utility button left of the weapon panel
            "repick", W(0.7856, 0.145, 0.056, 0.95, "r"),
            "minimap", W(0.0625, 0.137, 0.27, 0.95, "l"),
            // Voice (HudNet draws them in an online match only): in the column beside the minimap, under the gear
            "speaker", W(0.148, 0.125, 0.057, 0.9, "l"),
            "mic", W(0.148, 0.21, 0.057, 0.9, "l"),
            // the quick-chat bubble and, in DUO / SQUAD, the map marker, right of the crosshair
            "quickchat", W(0.61, 0.355, 0.057, 0.9, "c"),
            "marker", W(0.66, 0.354, 0.082, 0.9, "c"));

        /// Default places of earlier versions that have moved since: a saved layout that still has the widget exactly
        /// there takes its new default place (size and opacity stay the player's).
        public static readonly GDict MOVED = Table(
            "prone", new List<object> { Table("x", 0.673, "y", 0.073, "a", "c") },
            "swap", new List<object> { Table("x", 0.712, "y", 0.235, "a", "r") },
            "weapons", new List<object> { Table("x", 0.9184, "y", 0.1535, "a", "r") },
            "medkit", new List<object> { Table("x", 0.1832, "y", 0.897, "a", "l") });

        /// The default sizes until the defaults followed the reference's 16:9 layout: a saved layout made with them
        /// keeps its sizes (the size range a saved widget is held to covers both, SizeRange).
        public static readonly GDict OLD_SIZES = Table(
            "joystick", 0.23, "fire_r", 0.26, "fire_l", 0.15, "scope", 0.104, "freelook", 0.09, "wall", 0.11,
            "jump", 0.166, "crouch", 0.166, "prone", 0.104, "sprint", 0.131, "medkit", 0.104, "grenade", 0.13, "reload", 0.1,
            "swap", 0.1, "settings", 0.046, "weapons", 0.152, "minimap", 0.27);

        /// The default sizes of 1.11.0 that the reference's close-up notes changed: a layout saved with them keeps them.
        public static readonly GDict SIZES_1110 = Table(
            "scope", 0.104, "wall", 0.098, "medkit", 0.104, "grenade", 0.1, "reload", 0.09, "swap", 0.09,
            "settings", 0.06, "repick", 0.065, "speaker", 0.066, "mic", 0.066, "quickchat", 0.055, "marker", 0.06);

        public static readonly GDict LABELS = Table(
            "joystick", "MOVE", "fire_r", "FIRE", "fire_l", "LEFT FIRE", "scope", "SCOPE", "jump", "JUMP", "crouch", "CROUCH",
            "prone", "PRONE", "sprint", "SPRINT", "medkit", "MEDKIT", "wall", "WALL", "grenade", "GRENADE", "settings", "SETTINGS",
            "freelook", "FREE LOOK", "weapons", "WEAPONS", "minimap", "MAP", "reload", "RELOAD", "swap", "SWITCH",
            "speaker", "SPEAKER", "mic", "MIC", "repick", "CHANGE GUN", "quickchat", "QUICK CHAT", "marker", "MARKER");

        static readonly string[] XYSO = { "x", "y", "s", "o" };
        static readonly string[] XYA = { "x", "y", "a" };

        /// kind(id): "panel" (the weapon panel), "square" (the minimap), "joy" (the stick) or "button".
        public static string Kind(string id)
        {
            switch (id)
            {
                case "weapons": return "panel";
                case "minimap": return "square";
                case "joystick": return "joy";
            }
            return "button";
        }

        /// resolve(overrides): every widget of DEFAULTS with what `overrides` (a saved layout) sets for it, checked:
        /// positions, sizes and opacities clamped, wrongly typed values ignored, a widget at an old default place moved
        /// to its new one; each widget carries its "id". CHANGE GUN follows a moved weapon panel when `overrides` has
        /// no place of its own for it.
        public static GDict Resolve(GDict overrides)
        {
            overrides = overrides ?? new GDict();
            var output = new GDict();
            foreach (KeyValuePair<string, object> e in DEFAULTS)
            {
                string id = e.Key;
                var def = (GDict)e.Value;
                GDict d = def.Duplicate();
                if (overrides.Get(id) is GDict od)
                {
                    if (AtOldDefault(id, od))
                    {
                        od = od.Duplicate();
                        foreach (string k in XYA)
                            od.Erase(k);
                    }
                    foreach (string k in XYSO)
                    {
                        if (od.TryGetValue(k, out object v) && GV.IsNum(v))
                            d[k] = GV.Float(v);
                    }
                    if (od.Get("a") is string a && (a == "l" || a == "c" || a == "r"))
                        d["a"] = a;
                }
                d["x"] = GMath.Clampf(F(d, "x"), 0.02, 0.98);
                d["y"] = GMath.Clampf(F(d, "y"), 0.04, 0.98);
                GVec2 sr = SizeRange(id);
                d["s"] = GMath.Clampf(F(d, "s"), sr.x, sr.y);
                if (F(d, "o") < OPACITY_MIN)
                    d["o"] = def["o"];           // 0 / garbage: an invisible control is never what the player wants
                d["o"] = GMath.Clampf(F(d, "o"), OPACITY_MIN, 1.0);
                d["id"] = id;
                output[id] = d;
            }
            if (!(overrides.Get("repick") is GDict))
                BesidePanel((GDict)output["repick"], (GDict)output["weapons"]);
            return output;
        }

        /// _beside_panel: puts CHANGE GUN `w` beside the weapon panel `p` when the panel is not at its default place and
        /// size: left of the panel (right of it where the panel sits at the left edge), as far from it and as high as by
        /// default. (Works in screen heights from the panel's own edge, with the panel kept on screen as Center keeps it.)
        static void BesidePanel(GDict w, GDict p)
        {
            var def = (GDict)DEFAULTS["weapons"];
            if (GMath.Absf(F(p, "x") - F(def, "x")) < 0.0006 && GMath.Absf(F(p, "y") - F(def, "y")) < 0.0006
                && GV.Str(p["a"]) == GV.Str(def["a"]) && GMath.Absf(F(p, "s") - F(def, "s")) < 0.0006)
                return;
            double ps = F(p, "s");
            GVec2 half = new GVec2((float)PANEL_W, (float)PANEL_H) * (float)ps * 0.5f;
            double m = 0.003;
            double reach = REPICK_DX * ps;
            double x = F(p, "x");
            switch (GV.Str(p["a"]))
            {
                case "l":
                    double cx = GMath.Maxf(x * REF_ASPECT, (double)half.x + m);
                    bool room = cx - reach >= GMath.Maxf(F(w, "s") * 0.5, MIN_TOUCH) + m;
                    x = (room ? cx - reach : cx + reach) / REF_ASPECT;
                    break;
                case "r":
                    x = 1.0 - (GMath.Maxf((1.0 - x) * REF_ASPECT, (double)half.x + m) + reach) / REF_ASPECT;
                    break;
                default:
                    x -= reach / REF_ASPECT;
                    break;
            }
            w["x"] = GMath.Clampf(x, 0.02, 0.98);
            double hy = half.y;
            w["y"] = GMath.Clampf(GMath.Clampf(F(p, "y"), hy + m, GMath.Maxf(1.0 - hy - m, hy + m)) + REPICK_DY * ps, 0.04, 0.98);
            w["a"] = GV.Str(p["a"]);
        }

        /// The sizes a saved widget `id` may have: SIZE_MIN .. SIZE_MAX of its default (of the older defaults too,
        /// OLD_SIZES and SIZES_1110, so a layout saved before keeps its sizes), at most 0.45 of the screen height. A
        /// Vector2 in Godot: the two ends are float32.
        public static GVec2 SizeRange(string id)
        {
            double lo = GV.Float(((GDict)DEFAULTS[id])["s"]);
            double hi = lo;
            foreach (GDict sizes in new[] { OLD_SIZES, SIZES_1110 })
            {
                if (sizes.TryGetValue(id, out object v))
                {
                    lo = GMath.Minf(lo, GV.Float(v));
                    hi = GMath.Maxf(hi, GV.Float(v));
                }
            }
            return new GVec2((float)(lo * SIZE_MIN), (float)GMath.Minf(hi * SIZE_MAX, 0.45));
        }

        /// _at_old_default: true when a saved widget still sits exactly at a default place it had in an earlier version.
        static bool AtOldDefault(string id, GDict od)
        {
            if (!(MOVED.Get(id) is List<object> olds))
                return false;
            foreach (object o in olds)
            {
                var old = (GDict)o;
                object x = od.Get("x");
                object y = od.Get("y");
                if (GV.IsNum(x) && GV.IsNum(y) && GMath.Absf(GV.Float(x) - F(old, "x")) < 0.0006
                    && GMath.Absf(GV.Float(y) - F(old, "y")) < 0.0006 && GV.Str(od.Get("a", "")) == GV.Str(old["a"]))
                    return true;
            }
            return false;
        }

        /// current(): the saved layout (GameState.HudLayout, game.gd hud_layout) resolved; one from another HUD
        /// version ("_v" not VERSION, or not a number) is ignored.
        public static GDict Current(GDict saved)
        {
            saved = saved ?? new GDict();
            object v = saved.Get("_v", 0L);
            return Resolve(GV.IsNum(v) && GV.Int(v) == VERSION ? saved : new GDict());
        }

        /// to_save(layout): the layout ready for GameState.SaveHudLayout(): "_v" and each known widget's x, y, s
        /// (snapped to 0.0001), o (to 0.01) and a.
        public static GDict ToSave(GDict layout)
        {
            var output = new GDict { ["_v"] = VERSION };
            foreach (KeyValuePair<string, object> e in layout)
            {
                if (!DEFAULTS.Has(e.Key))
                    continue;
                var w = (GDict)e.Value;
                output[e.Key] = Table(
                    "x", GMath.Snapped(F(w, "x"), 0.0001), "y", GMath.Snapped(F(w, "y"), 0.0001),
                    "s", GMath.Snapped(F(w, "s"), 0.0001), "o", GMath.Snapped(F(w, "o"), 0.01), "a", GV.Str(w["a"]));
            }
            return output;
        }

        /// The HUD's size unit: the screen height, or less where the safe width is narrower than 16:9 so it all fits.
        public static double Unit(GVec2 vs) =>
            GMath.Minf(vs.y, GMath.Maxf((double)vs.x - Inset.x - Inset.y, 1.0) / MIN_ASPECT);

        public static double SizePx(GDict w, GVec2 vs) => F(w, "s") * Unit(vs);

        public static double Radius(GDict w, GVec2 vs) => SizePx(w, vs) * 0.5;

        /// Touch radius of a round button: never smaller than MIN_TOUCH (the small corner gear).
        public static double TouchRadius(GDict w, GVec2 vs) => GMath.Maxf(Radius(w, vs), MIN_TOUCH * Unit(vs));

        /// Half size of the widget's box (keeps it on screen, used for hit tests).
        public static GVec2 HalfExtent(GDict w, GVec2 vs)
        {
            double s = SizePx(w, vs);
            if (Kind(GV.Str(w.Get("id", ""))) == "panel")
                return new GVec2((float)PANEL_W, (float)PANEL_H) * (float)s * 0.5f;
            return new GVec2((float)s, (float)s) * 0.5f;
        }

        /// Centre in pixels before it is kept on screen.
        public static GVec2 RawCenter(GDict w, GVec2 vs)
        {
            double refW = REF_ASPECT * Unit(vs);
            double wx = F(w, "x");
            double x = (double)vs.x * 0.5 + (wx - 0.5) * refW;
            switch (GV.Str(w.Get("a", "c")))
            {
                case "l":
                    x = Inset.x + wx * refW;
                    break;
                case "r":
                    x = (double)vs.x - Inset.y - (1.0 - wx) * refW;
                    break;
            }
            return new GVec2((float)x, (float)(F(w, "y") * vs.y));
        }

        public static GVec2 Center(GDict w, GVec2 vs)
        {
            GVec2 he = HalfExtent(w, vs);
            GVec2 c = RawCenter(w, vs);
            double m = 2.0;
            double lo = (double)Inset.x + he.x + m;
            return new GVec2(
                (float)GMath.Clampf(c.x, lo, GMath.Maxf((double)vs.x - Inset.y - he.x - m, lo)),
                (float)GMath.Clampf(c.y, (double)he.y + m, GMath.Maxf((double)vs.y - he.y - m, (double)he.y + m)));
        }

        /// Moves a widget so its centre is at `pos` (pixels), picking the anchor from the screen third.
        public static void Place(GDict w, GVec2 pos, GVec2 vs)
        {
            double refW = REF_ASPECT * Unit(vs);
            string a = "c";
            if (pos.x < (double)vs.x * 0.36)
                a = "l";
            else if (pos.x > (double)vs.x * 0.64)
                a = "r";
            double x = 0.5 + ((double)pos.x - (double)vs.x * 0.5) / refW;
            if (a == "l")
                x = ((double)pos.x - Inset.x) / refW;
            else if (a == "r")
                x = 1.0 - ((double)vs.x - Inset.y - pos.x) / refW;
            w["a"] = a;
            w["x"] = GMath.Clampf(x, 0.02, 0.98);
            w["y"] = GMath.Clampf((double)pos.y / vs.y, 0.04, 0.98);
        }

        /// Main slot of the weapon panel (the round's gun).
        public static GRect2 WeaponMain(GDict w, GVec2 vs)
        {
            double s = SizePx(w, vs);
            GVec2 tl = Center(w, vs) - new GVec2((float)PANEL_W, (float)PANEL_H) * (float)s * 0.5f;
            return new GRect2(tl, new GVec2((float)(PANEL_W * s), (float)s));
        }

        /// The three small slots under the main slot, left to right: the kit in SWITCH's order (Weapons.CYCLE): the
        /// gun, the sidearm, the fists.
        public static GRect2[] WeaponSlots(GDict w, GVec2 vs)
        {
            var output = new GRect2[3];
            for (int i = 0; i < 3; i++)
                output[i] = WeaponSlot(w, vs, i);
            return output;
        }

        /// weapon_slots(w, vs)[i], without the array (per frame).
        public static GRect2 WeaponSlot(GDict w, GVec2 vs, int i)
        {
            double s = SizePx(w, vs);
            GVec2 tl = Center(w, vs) - new GVec2((float)PANEL_W, (float)PANEL_H) * (float)s * 0.5f;
            double gap = s * 0.03;                 // (the reference's tiles: 2 px apart at 720)
            double sw = (PANEL_W * s - gap * 2.0) / 3.0;
            return new GRect2(new GVec2((float)(tl.x + i * (sw + gap)), (float)(tl.y + s * 1.1)), new GVec2((float)sw, (float)(s * 0.95)));
        }

        /// The ping's place (left end, vertical centre) beside the gear `w`: on the gear's inner side, on its row;
        /// null when the gear sits in the right half (the ping then goes in the column beside the weapon panel).
        public static GVec2? PingSpot(GDict w, GVec2 vs)
        {
            GVec2 c = Center(w, vs);
            if (c.x > (double)vs.x * 0.5)
                return null;
            return new GVec2((float)(c.x + 0.12 * Unit(vs)), c.y);
        }

        /// The chip beside a left gear `w` (PingSpot), kept clear of `avoid` (the score bar). On a 16:9 screen with a
        /// camera cutout on the left the gear moves right by the cutout and the chip would run into the score bar: it
        /// moves left (never onto the gear), and where even that is not enough it stacks the number under the bars
        /// (Compact) right beside the gear. textWidth: HudDraw.text_width.
        public static PingChip PingBox(GDict w, GVec2 vs, GRect2 avoid, TextWidthFn textWidth)
        {
            GVec2? spot = PingSpot(w, vs);
            if (spot == null)
                return default;
            double u = Unit(vs);
            GVec2 c = Center(w, vs);
            double h = 0.034 * u;
            double wide = PingWidth(h, 15, false, textWidth);
            double lo = c.x + TouchRadius(w, vs) + 6.0;            // never on the gear's touch area
            double hi = avoid.HasArea() ? avoid.position.x - 8.0 : vs.x;
            double x = GMath.Minf(spot.Value.x, hi - wide);
            if (x >= lo)
                return new PingChip
                {
                    Shown = true, Compact = false, H = h,
                    Rect = new GRect2((float)x, (float)(c.y - h * 0.5), (float)wide, (float)(h + 18.0)),
                    Pos = new GVec2((float)x, c.y),
                };
            double hc = 0.026 * u;
            double narrow = PingWidth(hc, 12, true, textWidth);
            double top = c.y - hc - 4.0;
            return new PingChip
            {
                Shown = true, Compact = true, H = hc,
                Rect = new GRect2((float)lo, (float)top, (float)narrow, (float)(hc + 30.0)),
                Pos = new GVec2((float)lo, (float)(top + hc * 0.5)),
            };
        }

        /// The chip's width: the four bars and "999 ms" beside them, or (compact) the wider of the bars and the number
        /// under them.
        public static double PingWidth(double h, int fontSize, bool compact, TextWidthFn textWidth)
        {
            double bars = 4.0 * h * 0.26 + h * 0.14;
            double num = textWidth("999 ms", fontSize, "bold");
            return compact ? GMath.Maxf(bars, num) : bars + num;
        }

        public static GRect2 MinimapRect(GDict w, GVec2 vs)
        {
            double s = SizePx(w, vs);
            var side = new GVec2((float)s, (float)s);
            return new GRect2(Center(w, vs) - side * 0.5f, side);
        }

        public static GRect2 HitRect(string id, GDict w, GVec2 vs)
        {
            if (!w.Has("id"))
            {
                w = w.Duplicate();
                w["id"] = id;
            }
            GVec2 he = HalfExtent(w, vs);
            return new GRect2(Center(w, vs) - he, he * 2f);
        }

        /// float(w[k]).
        static double F(GDict w, string k) => GV.Float(w[k]);

        static GDict W(double x, double y, double s, double o, string a) => Table("x", x, "y", y, "s", s, "o", o, "a", a);

        static GDict Table(params object[] keysAndValues)
        {
            var d = new GDict();
            for (int i = 0; i < keysAndValues.Length; i += 2)
                d[(string)keysAndValues[i]] = keysAndValues[i + 1];
            return d;
        }
    }
}
