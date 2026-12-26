// HudDraw (hud lane) = scripts/hud_draw.gd (pin 19eeff1), function by function on ICanvas2D. hud_draw.gd: "Drawing
// helpers shared by the in-match HUD, its minimap / panels and the HUD editor. Every helper draws into the
// CanvasItem it is given, so the parts can live on separate canvas items. Icon textures are loaded once and cached
// (res://assets/ui/icons/, white glyphs tinted on draw)." The lobby draws with it too (lobby.gd, lobby_dialogs.gd and
// mode_help.gd draw icons with HudDraw.tex / icon), so it lives in WolfArena.UI, where the ui lane's screens see it.
// Numbers as in GDScript: its floats are doubles, so the helpers take and compute doubles and hand the canvas floats
// (as Godot's engine calls take real_t); Vector2, Color and Rect components are float, as Godot's are. Fonts are
// named by their face kind (HudDraw.Face; the canvas measures and draws them: Canvas2D with HudFonts), so the
// helpers that measure text take the canvas that will draw it.
// Checked against Godot 4.7.2 running hud_draw.gd itself: Goldens/Hud/hud_draw_calls.json (every call of 83 cases,
// laid out on Godot's own font metrics) and hud_draw_helpers.json (the helpers that draw nothing, the constants,
// the icons). Per frame nothing is allocated: the point lists are reused, and time_text and count_badge's digits
// come from caches that fill once per value.
using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;

namespace WolfArena.UI
{
    /// One coloured part of a line of text: hud_draw.gd's [text, Color] pairs (text_parts, parts_width).
    public readonly struct TextPart
    {
        public readonly string Text;
        public readonly Color Color;

        public TextPart(string text, Color color)
        {
            Text = text;
            Color = color;
        }
    }

    public static class HudDraw
    {
        public const string ICON_DIR = "res://assets/ui/icons/";
        /// Where the hud lane copied ICON_DIR's HUD icons (Resources.Load names: Art/Hud/<name>). An icon only the
        /// lobby uses is the ui lane's copy (UiKit.ResourcePathOf: Art/UI/icons/<name>): Godot has one folder for both.
        public const string ICON_RESOURCES = "Art/Hud/";

        // Palette: dark see-through discs, white signs, our side blue, theirs orange; yellow is what is on or counts, light teal what
        // is chosen on a panel and the player's own name in a list, red a warning. The names are hud_draw.gd's (Tools/ported_from/look.txt, THE MATCH SCREEN; the tests: OurLook.Hud).
        // ONE BUTTON LANGUAGE for the whole HUD:
        //   ACTION buttons (button): one flat black disc that lets the ground through, a dark hairline for bright ground and a white
        //     FILLED glyph. No rim, no ring, no plate. ON (what the player is in or has in hand) and under the thumb the GLYPH is
        //     yellow (ON_INK); the disc never changes. Nothing to do now: a paler glyph (the HUD's OFF_GLYPH).
        //   ITEM buttons (item_arc + count_badge): the same disc in a faint ring, its left quarter bright, and the count as small
        //     digits at the lower right INSIDE the disc (red at none).
        //   FIRE (fire_frame): the darkest disc in a thin grey ring with four ticks, a faint dark band and a dotted circle round it;
        //     held, the disc with its ring and glyph grows (HUD.fire_scale), its colours unchanged.
        //   SMALL utility buttons (small_disc / glyph_button): the gear, voice, chat, CHANGE GUN: the same disc, smaller, never a
        //     text label. The speaker and the mic tell by their shape too that they are off (struck through).
        //   WALL and marker (two_discs): a darker disc inside the see-through one, four small marks between the two.
        /// (with a widget's 85 %: the ground behind a button keeps three quarters of its brightness, and a white glyph stands out from
        /// the disc by more than 4.5 : 1 on the hall's palest floor. The match is drawn in linear light: a black cover of the
        /// opacity a leaves (1 - a) ^ (1 / 2.2) of what is seen under it.)
        public static readonly Color BTN_BG = new Color(0f, 0f, 0f, 0.58f);
        /// FIRE's disc: the ground keeps half of its brightness (with the widget's 90 %)
        public static readonly Color FIRE_BG = new Color(0f, 0f, 0f, 0.83f);
        /// FIRE's ring and ticks
        public static readonly Color FIRE_LINE = new Color(0.86f, 0.86f, 0.86f, 0.66f);
        /// two_tone: the darker inner disc's share of the radius
        public const double DISC_INNER = 0.78;
        /// ... and the outer band's opacity as a share of the fill's
        public const double DISC_BAND = 0.75;
        public static readonly Color BTN_EDGE = new Color(0f, 0f, 0f, 0.3f);
        /// (the earlier look's rim: the HUD editor's outlines still use it)
        public static readonly Color BTN_RIM = new Color(1f, 1f, 1f, 0.24f);
        public static readonly Color SMALL_BG = BTN_BG;
        /// two_discs: the inner disc, drawn on the outer one, and its share of the radius
        public static readonly Color INNER_BG = new Color(0f, 0f, 0f, 0.46f);
        public const double INNER = 0.78;
        /// cut-outs drawn over a white glyph
        public static readonly Color INK = new Color(0.06f, 0.06f, 0.07f);
        public static readonly Color GLYPH = new Color(1f, 1f, 1f, 0.96f);
        /// something under way (a ring that fills: healing), the joystick's lock
        public static readonly Color GOLD = new Color(1f, 0.8f, 0.26f);
        /// the glyph of a button that is on or under the thumb; its disc stays as it is
        public static readonly Color ON_INK = new Color(0.996f, 0.886f, 0.475f);
        /// what the eye should find in the fight itself: a number that counts, a clock, a ring that fills (what is chosen on a panel and the
        /// player's own name in a list are the panels' light teal, UiKit.ACCENT_LINE)
        public static readonly Color YELLOW = new Color(1f, 0.82f, 0.22f);
        public static readonly Color BLUE = new Color(0.106f, 0.569f, 0.851f);
        public static readonly Color ORANGE = new Color(0.875f, 0.447f, 0.216f);
        public static readonly Color RED = UiKit.DANGER;
        public static readonly Color KILL_RED = new Color(0.792f, 0.306f, 0.259f);
        /// a body hit's number: warm, so that it is not taken for a part of the cream crosshair and the cream marks of the hit
        public static readonly Color DMG_BODY = new Color32(0xFF, 0xCC, 0x33, 0xFF);
        public static readonly Color DMG_HEAD = UiKit.DANGER;
        /// the verb of an elimination in the feed: marigold, the one warm mark of the match screen (a reward's colour)
        public static readonly Color FEED_ELIM = UiKit.GOLD;
        public static readonly Color FEED_HEAD = UiKit.BAD;
        /// the HP fill
        public static readonly Color HP_WHITE = new Color(0.949f, 0.965f, 0.961f);
        public static readonly Color HEAL_GREEN = new Color(0.36f, 0.86f, 0.42f);
        /// a panel over the match and the cards on it: the menus' ink page and its cards
        public static readonly Color PANEL_BG = UiColor.WithAlpha(UiKit.PAGE_BOTTOM, 0.92f);
        public static readonly Color CARD_BG = UiColor.WithAlpha(UiKit.CARD, 0.92f);
        public static readonly Color SHADOW = new Color(0f, 0f, 0f, 0.7f);
        /// weapon panel slots and the minimap's ground: ink at ~0.7 alpha
        public static readonly Color SLOT_BG = UiKit.PAGE_BOTTOM;
        /// face("light"): the number face's light cut (HudFonts.LIGHT_FILE under Resources/Fonts)
        public const string LIGHT_FONT = "res://assets/fonts/number_light.ttf";
        /// (without that file: the number face, thinner strokes)
        public const double LIGHT_EMBOLDEN = -0.6;
        /// FIRE's dotted circle (its drag area) and the outer edge of the faint band round its disc, x its resting radius; held, its disc
        /// and ring grow to the band's edge
        public const double FIRE_HALO = 1.42;
        public const double FIRE_BAND = 1.22;

        const double PI = Math.PI;
        const double TAU = Math.PI * 2.0;

        /// _tex: icon name -> its picture in UiKit's cache, one for the HUD and the screens (null for no name).
        static readonly Dictionary<string, UiKit.Picture> TexCache = new Dictionary<string, UiKit.Picture>(StringComparer.Ordinal);
        static readonly Vector2[] Three = new Vector2[3];
        static readonly Vector2[] Five = new Vector2[5];
        static readonly Vector2[] Six = new Vector2[6];
        /// Drop's outline for a drop one unit high round (0, 0): the tip, then round the belly from the right to the left.
        static readonly Vector2[] DropShape = MakeDrop();
        static readonly List<Vector2> DropPoints = new List<Vector2>(DROP_POINTS + 4);
        static readonly Vector2[] Four = new Vector2[4];
        /// FIRE's frame: the ticks, and the dots of its dotted circle, two points each
        static readonly List<Vector2> Ticks = new List<Vector2>(8);
        static readonly List<Vector2> Dots = new List<Vector2>(112);
        static readonly Vector2[] BandPoints = new Vector2[4];
        static readonly Color[] BandColors = new Color[4];
        static readonly string[] Counts = new string[256];
        static string[] times;

        // ------------------------------------------------------------------------------------------ icons

        /// Cached icon texture by name ("v_fire", "weapon_ar", ...); `fallback` is used when missing.
        public static Texture2D Tex(string iconName, string fallback = "")
        {
            iconName ??= "";
            fallback ??= "";
            if (!TexCache.TryGetValue(iconName, out var p))
                TexCache[iconName] = p = iconName.Length != 0 ? UiKit.PictureOf(ICON_DIR + iconName + ".png") : null;
            Texture2D t = p?.Get();
            return t == null && fallback.Length != 0 ? Tex(fallback) : t;
        }

        /// Loads every listed icon now (avoids a hitch the first time a widget shows up mid-match).
        public static void PreloadIcons(IEnumerable<string> names)
        {
            foreach (var n in names)
                Tex(n);
        }

        /// Icon name of a weapon definition.
        public static string WeaponIconName(GDict def) => GV.Str(def.Get("icon", "weapon_ar"));

        /// Weapon silhouette for a weapon definition (every gun has its own; a missing one shows the AR). (main's
        /// hud_draw.gd: the pin's pump gun fallback for weapon_sg_lever is gone.)
        public static Texture2D WeaponTex(GDict def) => Tex(WeaponIconName(def), "weapon_ar");

        // ------------------------------------------------------------------------------------------- text

        /// The HUD's faces: UI.font's kinds plus "light", the number face's light cut for the clock: a light
        /// condensed face. Godot returns the Font; here a face is named by its kind (the canvas's fonts make
        /// it: HudFonts), and a kind UI.font does not know is "bold", as UI.font draws it.
        public static string Face(string kind)
        {
            if (HudFonts.IsLight(kind))
                return HudFonts.LIGHT;
            if (kind != null && (UiFonts.FONT_FILES.ContainsKey(kind) || UiFonts.VARIATIONS.ContainsKey(kind)))
                return kind;
            return "bold";
        }

        /// Draws `t` with its vertical centre at pos.y; align: 0 left, 1 centre, 2 right (of pos.x).
        /// Returns the text width. outlineCol: SHADOW when not given.
        public static double Text(ICanvas2D ci, string t, Vector2 pos, int size, Color col, int align = 1,
            int outline = 0, string kind = "bold", Color? outlineCol = null)
        {
            if (string.IsNullOrEmpty(t) || col.a <= 0.003)
                return 0.0;
            string f = Face(kind);
            size = Math.Max(size, 6);
            double w = ci.StringWidth(f, t, size);
            double x = pos.x;
            if (align == 1)
                x -= w * 0.5;
            else if (align == 2)
                x -= w;
            var b = new Vector2((float)x, (float)(pos.y + ((double)ci.FontAscent(f, size) - ci.FontDescent(f, size)) * 0.5));
            if (outline > 0)
            {
                Color oc = outlineCol ?? SHADOW;
                ci.DrawStringOutline(f, b, t, HAlign.Left, -1f, size, outline, Alpha(oc, (double)oc.a * col.a));
            }
            ci.DrawString(f, b, t, HAlign.Left, -1f, size, col);
            return w;
        }

        /// text() grown `pop` times about `pos` (a pop-in or a pulse): the glyphs stay at `size` and the drawing scales
        /// (main's hud_draw.gd text_popped: a size that followed the pop would make a new set of glyphs at almost every
        /// frame). Ends with the canvas transform back at identity. Returns the width as drawn (x pop).
        public static double TextPopped(ICanvas2D ci, string t, Vector2 pos, int size, double pop, Color col, int align = 1,
            int outline = 0, string kind = "bold", Color? outlineCol = null)
        {
            if (GMath.IsEqualApprox(pop, 1.0))
                return Text(ci, t, pos, size, col, align, outline, kind, outlineCol);
            ci.DrawSetTransform(pos, 0f, new Vector2((float)pop, (float)pop));
            double w = Text(ci, t, Vector2.zero, size, col, align, outline, kind, outlineCol);
            ci.DrawSetTransform(Vector2.zero);
            return w * pop;
        }

        /// The width of `t` (the canvas measures it, as it will draw it).
        public static double TextWidth(ICanvas2D ci, string t, int size, string kind = "bold")
            => ci.StringWidth(Face(kind), t, Math.Max(size, 6));

        /// Width of text made of coloured parts on one line.
        public static double PartsWidth(ICanvas2D ci, IReadOnlyList<TextPart> parts, int size, string kind = "bold")
        {
            double total = 0.0;
            for (int i = 0; i < parts.Count; i++)
                total += TextWidth(ci, parts[i].Text, size, kind);
            return total;
        }

        /// Text made of coloured parts laid out on one line. (As in Godot, a part text() draws nothing of, empty or
        /// nearly clear, still counts in the width but does not move the next part: the line comes out shifted.)
        public static double TextParts(ICanvas2D ci, IReadOnlyList<TextPart> parts, Vector2 pos, int size, int align = 1,
            int outline = 0, string kind = "bold", double alpha = 1.0)
        {
            double total = PartsWidth(ci, parts, size, kind);
            double x = pos.x;
            if (align == 1)
                x -= total * 0.5;
            else if (align == 2)
                x -= total;
            for (int i = 0; i < parts.Count; i++)
            {
                Color c = parts[i].Color;
                c.a = (float)(c.a * alpha);
                x += Text(ci, parts[i].Text, new Vector2((float)x, pos.y), size, c, 0, outline, kind);
            }
            return total;
        }

        // ------------------------------------------------------------------------------------ discs and rings

        /// Icon texture fitted into `box` (keeping its aspect) around `center`, tinted by `col`.
        public static void Icon(ICanvas2D ci, Texture t, Vector2 center, Vector2 box, Color col)
        {
            if (t == null || col.a <= 0.003)
                return;
            var ts = new Vector2(t.width, t.height);
            float k = (float)Minf((double)box.x / ts.x, (double)box.y / ts.y);
            Vector2 sz = ts * k;
            ci.DrawTextureRect(t, new Rect(center - sz * 0.5f, sz), col);
        }

        public static void Ring(ICanvas2D ci, Vector2 c, double r, Color col, double width, double frac = 1.0, double start = -PI * 0.5)
        {
            if (col.a <= 0.003 || frac <= 0.0)
                return;
            ci.DrawArc(c, (float)r, (float)start, (float)(start + TAU * Clampf(frac, 0.0, 1.0)), Math.Max(12, (int)(72 * frac)), col,
                (float)width, true);
        }

        public static void Disk(ICanvas2D ci, Vector2 c, double r, Color col)
        {
            if (col.a > 0.003)
                ci.DrawCircle(c, (float)r, col, true, -1f, true);
        }

        /// A button's two-tone disc: a thin outer band lighter (more see-through)
        /// than the inner disc of DISC_INNER x the radius; on average as dark as `col` alone (the ground behind a
        /// button keeps the light it was tuned to).
        public static void TwoTone(ICanvas2D ci, Vector2 c, double r, Color col)
        {
            Vector2 a = TwoToneAlphas(col.a);
            Disk(ci, c, r, Alpha(col, a.x));
            Disk(ci, c, r * DISC_INNER, Alpha(col, a.y));
        }

        /// The two layers' opacities for a fill of opacity `alpha`: x the band's (the whole disc), y the inner disc's
        /// drawn over it, so that the inner part is a little darker and the area-weighted mean of the two parts is
        /// `alpha`. A nearly opaque fill keeps a denser band, so that the inner part never has to be more than opaque.
        public static Vector2 TwoToneAlphas(double alpha)
        {
            double k = DISC_INNER * DISC_INNER;
            double outer = Maxf(alpha * DISC_BAND, (alpha - k) / (1.0 - k));
            double inner = Clampf((alpha - (1.0 - k) * outer) / k, outer, 1.0);
            return new Vector2((float)outer, (float)(1.0 - (1.0 - inner) / Maxf(1.0 - outer, 0.001)));
        }

        /// Round HUD button (the ACTION button of the HUD's button language, see the palette): a dark see-through disc
        /// without a bright rim, the glyph inside (moved by `glyphOffset`); `active` = a toggle that is on.
        /// fill: BTN_BG when not given.
        public static void Button(ICanvas2D ci, Vector2 c, double r, Texture glyph, double opacity, bool pressed = false,
            bool active = false, bool enabled = true, double glyphScale = 0.62, Vector2 glyphOffset = default, Color? fill = null)
        {
            Ground(ci, c, r, fill ?? BTN_BG, opacity);
            Sign(ci, c + glyphOffset, r * 2.0 * glyphScale, glyph, active || pressed ? ON_INK : enabled ? GLYPH : new Color(1f, 1f, 1f, 0.38f), opacity);
        }

        /// What a round button's glyph stands on: its disc and its dark hairline. Nothing on it changes under a thumb.
        public static void Ground(ICanvas2D ci, Vector2 c, double r, Color fill, double opacity, double edge = 1.2)
        {
            Disk(ci, c, r, Alpha(fill, fill.a * opacity));
            Ring(ci, c, r - 0.5, Alpha(BTN_EDGE, BTN_EDGE.a * opacity), edge);
        }

        /// The colour of what stands on it: `col`, and yellow while it is pressed.
        public static Color Under(Color col, bool pressed) => pressed ? UiColor.WithAlpha(ON_INK, col.a) : col;

        /// The glyph on it, `side` wide.
        public static void Sign(ICanvas2D ci, Vector2 c, double side, Texture glyph, Color col, double opacity) =>
            Icon(ci, glyph, c, new Vector2((float)side, (float)side), Alpha(col, col.a * opacity));

        /// The disc of a SMALL utility button (gear, voice, chat, CHANGE GUN): the caller draws its glyph
        /// inside (white; ON_INK while the button is on or pressed: the disc itself never changes for that). No rim, no label.
        public static void SmallDisc(ICanvas2D ci, Vector2 c, double r, double opacity) => Ground(ci, c, r, SMALL_BG, opacity, 1.0);

        /// A SMALL utility button with an icon texture (the settings gear, CHANGE GUN).
        public static void GlyphButton(ICanvas2D ci, Vector2 c, double r, Texture glyph, double opacity, bool pressed = false,
            double glyphScale = 0.64, bool on = false)
        {
            SmallDisc(ci, c, r, opacity);
            Sign(ci, c, r * 2.0 * glyphScale, glyph, on || pressed ? ON_INK : GLYPH, opacity);
        }

        /// The ground of a button with something round its glyph (the wall, the marker): a darker disc inside the see-through one, and
        /// between the two a small mark at the top, the right, the foot and the left, pointing outwards.
        public static void TwoDiscs(ICanvas2D ci, Vector2 c, double r, double opacity)
        {
            Ground(ci, c, r, BTN_BG, opacity);
            Disk(ci, c, r * INNER, Alpha(INNER_BG, INNER_BG.a * opacity));
            var mark = new Color(1f, 1f, 1f, (float)(0.6 * opacity));
            double at = r * (1.0 + INNER) * 0.5, h = r * (1.0 - INNER) * 0.22;
            for (int k = 0; k < 4; k++)
            {
                Vector2 d = FromAngle(TAU * k / 4.0), side = new Vector2(-d.y, d.x) * (float)(h * 1.3);
                Three[0] = c + d * (float)(at + h);
                Three[1] = c + d * (float)(at - h) + side;
                Three[2] = c + d * (float)(at - h) - side;
                ci.DrawColoredPolygon(Three, mark);
            }
        }

        /// An ITEM button's ring (medkit, grenade): faint, and bright along the left quarter. The count sits at its lower right
        /// (count_badge).
        public static void ItemArc(ICanvas2D ci, Vector2 c, double r, double opacity)
        {
            Ring(ci, c, r - 0.75, new Color(1f, 1f, 1f, (float)(0.28 * opacity)), 1.5);
            ci.DrawArc(c, (float)(r - 1.5), (float)DegToRad(139.0), (float)DegToRad(221.0), 20, new Color(1f, 1f, 1f, (float)(0.95 * opacity)), 3f, true);
        }

        /// FIRE's frame: a thin grey ring along the disc's edge, thicker in the upper left and the lower right quarter, small ticks
        /// inward at 12, 3, 6 and 9 o'clock, a faint dark band round the disc out to FIRE_BAND x its resting radius `r`, and a dotted
        /// circle (the drag area) at FIRE_HALO x `r`. Its colours never change; held, the caller draws the disc `grow` x
        /// larger (HUD.fire_scale) and the ring and ticks go with its edge, over the band (the grown disc covers it),
        /// while the dots stay where they are. (The ticks and the dots are one draw command each.)
        public static void FireFrame(ICanvas2D ci, Vector2 c, double r, double opacity, double grow = 1.0)
        {
            double rd = r * grow;
            if (FIRE_BAND > grow + 0.01)
                ci.DrawArc(c, (float)(r * (grow + FIRE_BAND) * 0.5), 0f, (float)TAU, 72, new Color(0f, 0f, 0f, (float)(0.43 * opacity)),
                    (float)(r * (FIRE_BAND - grow)), true);
            Color line = Alpha(FIRE_LINE, FIRE_LINE.a * opacity);
            double lw = Maxf(1.5, rd * 0.02), thick = Maxf(2.5, rd * 0.045);
            ci.DrawArc(c, (float)(rd - lw * 0.5), 0f, (float)TAU, 96, line, (float)lw, true);
            for (int k = 0; k < 2; k++)
                ci.DrawArc(c, (float)(rd - thick * 0.5), (float)(PI * k), (float)(PI * (k + 0.5)), 24, line, (float)thick, true);
            Ticks.Clear();
            for (int k = 0; k < 4; k++)
            {
                Vector2 d = FromAngle(TAU * k / 4.0);
                Ticks.Add(c + d * (float)(rd - rd * 0.09));
                Ticks.Add(c + d * (float)(rd - lw * 0.5));
            }
            ci.DrawMultiline(Ticks, line, (float)(lw * 1.15), true);
            Dots.Clear();
            const int n = 56;
            for (int i = 0; i < n; i++)
            {
                double a = TAU * i / n;
                Vector2 p = c + FromAngle(a) * (float)r * (float)FIRE_HALO;
                Vector2 t = FromAngle(a + PI * 0.5) * (float)Maxf(0.8, r * 0.012);
                Dots.Add(p - t);
                Dots.Add(p + t);
            }
            ci.DrawMultiline(Dots, new Color(1f, 1f, 1f, (float)(0.24 * opacity)), (float)Maxf(1.6, r * 0.026), true);
        }

        // ------------------------------------------------------------------------------------ the water drop

        /// A drop's width as a share of its height, and the points round its belly.
        public const double DROP_W = 0.72;
        const int DROP_POINTS = 17;

        /// The belly is a circle DROP_W wide at the drop's foot; the sides run from the tip along its tangents (so the
        /// whole outline is convex).
        static Vector2[] MakeDrop()
        {
            double r = DROP_W * 0.5, cy = 0.5 - r;
            double from = Math.Acos(r / (cy + 0.5));                // (the angle from straight up to where a side meets the belly)
            var pts = new Vector2[DROP_POINTS + 1];
            pts[0] = new Vector2(0f, -0.5f);
            for (int i = 0; i < DROP_POINTS; i++)
            {
                double a = from + (TAU - from * 2.0) * i / (DROP_POINTS - 1);
                pts[i + 1] = new Vector2((float)(Math.Sin(a) * r), (float)(cy - Math.Cos(a) * r));
            }
            return pts;
        }

        /// Half the drop's width at `y` (-0.5 the tip, 0.5 the foot), of a drop one unit high.
        static double DropHalf(double y)
        {
            double r = DROP_W * 0.5, cy = 0.5 - r;
            Vector2 side = DropShape[1];
            return y <= side.y ? side.x * (y + 0.5) / (side.y + 0.5) : Math.Sqrt(Math.Max(r * r - (y - cy) * (y - cy), 0.0));
        }

        /// A water drop with its tip up, `h` high round `c`: `level` (0 to 1) of its height full of `water`, its edge a line
        /// `width` wide in `line`. A full one takes one polygon and its edge; nothing is allocated.
        public static void Drop(ICanvas2D ci, Vector2 c, double h, double level, Color water, Color line, double width)
        {
            float k = (float)h;
            if (level >= 1.0)
            {
                DropPoints.Clear();
                foreach (Vector2 p in DropShape)
                    DropPoints.Add(c + p * k);
                ci.DrawColoredPolygon(DropPoints, water);
            }
            else if (level > 0.02)
            {
                double top = 0.5 - level;
                double half = DropHalf(top);
                DropPoints.Clear();
                DropPoints.Add(c + new Vector2((float)(-half * h), (float)(top * h)));
                DropPoints.Add(c + new Vector2((float)(half * h), (float)(top * h)));
                for (int i = 1; i < DropShape.Length; i++)
                    if (DropShape[i].y > top + 0.01)
                        DropPoints.Add(c + DropShape[i] * k);
                ci.DrawColoredPolygon(DropPoints, water);
            }
            DropPoints.Clear();
            foreach (Vector2 p in DropShape)
                DropPoints.Add(c + p * k);
            DropPoints.Add(c + DropShape[0] * k);
            ci.DrawPolyline(DropPoints, line, (float)width, true);
        }

        /// A picture of a match's score strip in `r`, for the pages that explain it: the dark house plate, `clock` in its middle,
        /// beside it each side's rounds won (`ours`, `theirs`) as a number on a tab of its colour, outside it a drop for every round
        /// that wins (`rounds`), full from the clock outwards.
        public static void StripPicture(ICanvas2D ci, Rect r, string clock, int ours, int theirs, int rounds)
        {
            double cut = r.height * 0.16, h = StripDropHeight(r, rounds), wide = Maxf(1.2, h * 0.045);
            CutPlate(ci, r, cut, UiKit.INK);
            CutEdge(ci, r, cut, Alpha(UiKit.TEXT, 0.25), 1.5);
            Text(ci, clock, r.center, (int)(r.height * 0.42), UiKit.TEXT, 1, 0, "semi");
            for (int side = -1; side <= 1; side += 2)
            {
                double w = r.height * STRIP_TAB, tall = r.height * 0.7, x = r.center.x + side * r.height * STRIP_CLOCK;
                var tab = new Rect((float)(side < 0 ? x - w : x), (float)(r.center.y - tall * 0.5), (float)w, (float)tall);
                Color col = side < 0 ? BLUE : ORANGE;
                CutPlate(ci, tab, tall * 0.16, new Color(col.r * 0.8f, col.g * 0.8f, col.b * 0.8f));
                Text(ci, GV.Str(side < 0 ? ours : theirs), tab.center, (int)(r.height * 0.6), UiKit.TEXT, 1, 2, "number", UiKit.INK);
            }
            for (int i = 0; i < rounds; i++)
            {
                Drop(ci, StripDrop(r, -1, i, rounds), h, i < ours ? 1.0 : 0.0, BLUE, Alpha(UiKit.TEXT, 0.7), wide);
                Drop(ci, StripDrop(r, 1, i, rounds), h, i < theirs ? 1.0 : 0.0, ORANGE, Alpha(UiKit.TEXT, 0.7), wide);
            }
        }

        /// Half the clock's room, a tab's width and where the drops begin in such a picture (of its height).
        const double STRIP_CLOCK = 0.72, STRIP_TAB = 0.62, STRIP_DROPS = 1.44;

        /// The middle of drop `i` (0: beside the tab) of such a picture, on our side (`side` -1) or on theirs (1), and its height.
        public static Vector2 StripDrop(Rect r, int side, int i, int rounds)
            => r.center + new Vector2((float)(side * (r.height * STRIP_DROPS + StripPitch(r, rounds) * (i + 0.5))), 0f);

        public static double StripDropHeight(Rect r, int rounds) => Minf(r.height * 0.52, StripPitch(r, rounds) * 1.15);

        static double StripPitch(Rect r, int rounds) => Minf(r.height * 0.45, (r.width * 0.5 - r.height * (STRIP_DROPS + 0.2)) / rounds);

        // ------------------------------------------------------------------------------- plates and bands

        /// The house plate: a straight plate with its upper left corner cut off.
        public static void CutPlate(ICanvas2D ci, Rect r, double cut, Color col)
        {
            float c = (float)Minf(cut, Minf(r.width, r.height) * 0.5);
            Five[0] = new Vector2(r.x, r.y + c);
            Five[1] = new Vector2(r.x + c, r.y);
            Five[2] = new Vector2(r.xMax, r.y);
            Five[3] = new Vector2(r.xMax, r.yMax);
            Five[4] = new Vector2(r.x, r.yMax);
            ci.DrawColoredPolygon(Five, col);
        }

        /// The thin line along that plate's edge.
        public static void CutEdge(ICanvas2D ci, Rect r, double cut, Color col, double width)
        {
            float c = (float)Minf(cut, Minf(r.width, r.height) * 0.5);
            Six[0] = Six[5] = new Vector2(r.x, r.y + c);
            Six[1] = new Vector2(r.x + c, r.y);
            Six[2] = new Vector2(r.xMax, r.y);
            Six[3] = new Vector2(r.xMax, r.yMax);
            Six[4] = new Vector2(r.x, r.yMax);
            ci.DrawPolyline(Six, col, (float)width, true);
        }

        /// Weapon slot background with its top-right corner cut off; with `foot` its lower left one (the match's panel).
        public static void SlotRect(ICanvas2D ci, Rect r, double chamfer, Color col, bool foot = false)
        {
            if (col.a <= 0.003)
                return;
            double c = Minf(chamfer, Minf(r.width, r.height) * 0.5);
            Five[0] = r.position;
            Five[1] = new Vector2((float)(foot ? r.xMax : r.xMax - c), r.y);
            Five[2] = new Vector2(r.xMax, (float)(foot ? r.yMax : r.y + c));
            Five[3] = new Vector2((float)(foot ? r.x + c : r.xMax), r.yMax);
            Five[4] = new Vector2(r.x, (float)(foot ? r.yMax - c : r.yMax));
            ci.DrawColoredPolygon(Five, col);
        }

        /// Dark name plate: a horizontal band fading out to both ends (kill badge, prep match-up).
        public static void Plate(ICanvas2D ci, Rect r, double alpha = 0.7)
        {
            var half = new Rect(r.position, new Vector2((float)(r.width * 0.5), r.height));
            Band(ci, half, new Color(0f, 0f, 0f, 0f), new Color(0f, 0f, 0f, (float)alpha));
            Band(ci, new Rect(half.position + new Vector2(half.width, 0f), half.size), new Color(0f, 0f, 0f, (float)alpha), new Color(0f, 0f, 0f, 0f));
        }

        /// Small count at the lower right inside an item button ("2" medkits): plain digits, no plate.
        public static void CountBadge(ICanvas2D ci, Vector2 c, double r, long n, double opacity)
        {
            Color col = n > 0 ? new Color(1f, 1f, 1f, (float)(0.95 * opacity)) : new Color(1f, 0.45f, 0.4f, (float)(0.95 * opacity));
            Text(ci, Count(n), c + new Vector2((float)(r * 0.6), (float)(r * 0.5)), Math.Max((int)(r * 0.5), 12), col, 1, 2, "number");
        }

        /// Parallelogram from its top edge [x0, x1] at y0 to the bottom edge shifted by `slant`.
        public static void Slanted(ICanvas2D ci, double x0, double x1, double y0, double h, double slant, Color col)
        {
            if (col.a <= 0.003)
                return;
            Four[0] = new Vector2((float)x0, (float)y0);
            Four[1] = new Vector2((float)x1, (float)y0);
            Four[2] = new Vector2((float)(x1 + slant), (float)(y0 + h));
            Four[3] = new Vector2((float)(x0 + slant), (float)(y0 + h));
            ci.DrawColoredPolygon(Four, col);
        }

        /// Thin L-shaped brackets at the four corners of a rect (panel / card decoration).
        public static void CornerBrackets(ICanvas2D ci, Rect r, double arm, Color col, double width = 1.5)
        {
            Vector2 p = r.position;
            var e = new Vector2(r.xMax, r.yMax);
            Bracket(ci, p, 1f, 1f, arm, col, width);
            Bracket(ci, new Vector2(e.x, p.y), -1f, 1f, arm, col, width);
            Bracket(ci, new Vector2(p.x, e.y), 1f, -1f, arm, col, width);
            Bracket(ci, e, -1f, -1f, arm, col, width);
        }

        static void Bracket(ICanvas2D ci, Vector2 o, float dx, float dy, double arm, Color col, double width)
        {
            ci.DrawLine(o, o + new Vector2((float)(dx * arm), 0f), col, (float)width);
            ci.DrawLine(o, o + new Vector2(0f, (float)(dy * arm)), col, (float)width);
        }

        /// Horizontal gradient band (left colour -> right colour) with vertical edges.
        public static void Band(ICanvas2D ci, Rect r, Color left, Color right)
        {
            Corners(r);
            BandColors[0] = left;
            BandColors[1] = right;
            BandColors[2] = right;
            BandColors[3] = left;
            ci.DrawPolygon(BandPoints, BandColors);
        }

        /// Vertical gradient (top colour -> bottom colour).
        public static void Vband(ICanvas2D ci, Rect r, Color top, Color bottom)
        {
            Corners(r);
            BandColors[0] = top;
            BandColors[1] = top;
            BandColors[2] = bottom;
            BandColors[3] = bottom;
            ci.DrawPolygon(BandPoints, BandColors);
        }

        static void Corners(Rect r)
        {
            BandPoints[0] = r.position;
            BandPoints[1] = new Vector2(r.xMax, r.y);
            BandPoints[2] = new Vector2(r.xMax, r.yMax);
            BandPoints[3] = new Vector2(r.x, r.yMax);
        }

        /// Close mark of a panel: a bare cream X (no disc), `r` = half its touch square.
        public static void CloseButton(ICanvas2D ci, Vector2 c, double r, double alpha = 1.0)
        {
            double k = r * 0.46;
            Color col = Alpha(UiKit.TEXT, alpha);
            double w = Maxf(2.5, r * 0.17);
            var shade = new Color(0f, 0f, 0f, (float)(0.5 * alpha));
            Vector2 a = c + new Vector2((float)-k, (float)-k), b = c + new Vector2((float)k, (float)k);
            Vector2 a2 = c + new Vector2((float)k, (float)-k), b2 = c + new Vector2((float)-k, (float)k);
            ci.DrawLine(a, b, shade, (float)(w + 2.0), true);
            ci.DrawLine(a2, b2, shade, (float)(w + 2.0), true);
            ci.DrawLine(a, b, col, (float)w, true);
            ci.DrawLine(a2, b2, col, (float)w, true);
        }

        /// "MM:SS" of a count-down, whole seconds rounded up ("100:00" from 100 minutes on).
        public static string TimeText(double seconds)
        {
            long s = Math.Max((long)Math.Ceiling(Maxf(seconds, 0.0) - 0.001), 0L);
            if (s >= 6000)
                return GStr.Format("%02d:%02d", s / 60, s % 60);
            times ??= new string[6000];
            return times[s] ??= GStr.Format("%02d:%02d", s / 60, s % 60);
        }

        // --------------------------------------------------------------------------- Godot's maths, exactly

        /// str(n), the small counts made once.
        static string Count(long n) => n >= 0 && n < Counts.Length ? Counts[n] ??= GV.Str(n) : GV.Str(n);

        /// Color(c, alpha): the colour at another opacity (alpha in GDScript's double, kept as Godot keeps it: float).
        static Color Alpha(Color c, double alpha) => new Color(c.r, c.g, c.b, (float)alpha);

        /// Color == Color in Godot: every component equal (Unity's == is approximate).
        /// Vector2.from_angle (real_t: the angle as a float, its cosine and sine in float).
        static Vector2 FromAngle(double angle)
        {
            float a = (float)angle;
            return new Vector2(MathF.Cos(a), MathF.Sin(a));
        }

        static double DegToRad(double deg) => deg * (PI / 180.0);

        /// Godot's maxf / minf / clampf (MAX, MIN, CLAMP: a clamp below its min gives min even when min > max).
        static double Maxf(double a, double b) => a > b ? a : b;

        static double Minf(double a, double b) => a < b ? a : b;

        static double Clampf(double x, double min, double max) => x < min ? min : (x > max ? max : x);
    }
}
