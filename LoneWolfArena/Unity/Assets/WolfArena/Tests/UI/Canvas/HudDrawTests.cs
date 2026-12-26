// EditMode tests of HudDraw (hud lane) = scripts/hud_draw.gd (pin 19eeff1), against what Godot 4.7.2 made running
// hud_draw.gd itself (Goldens/Hud/make_hud.gd): every drawing helper's CanvasItem calls, case by case, on a
// RecordingCanvas that measures text with Godot's own font metrics (hud_draw_calls.json's text_metrics), so the port
// must make the very same calls; the helpers that draw nothing, the constants and the faces (hud_draw_helpers.json);
// the HUD icons, Godot's files byte for byte in Resources/Art/Hud, imported as Godot imports them (HudImport);
// HudFonts' light face; and a HUD frame of every helper that allocates nothing.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using WolfArena.Core;

namespace WolfArena.UI.Tests
{
    public class HudDrawTests
    {
        /// GDScript computes in doubles and hands Godot float32s, as the port does; a coordinate near 640 is then at
        /// worst a float step (6.1e-5) from Godot's.
        const float Tolerance = 1e-4f;
        const string IconsFolder = "Assets/WolfArena/Resources/Art/Hud/";
        const string Regenerate = " (after a pin move: make Goldens/Hud again with make_hud.gd)";

        /// The icons the HUD draws through HudDraw.tex, the ones the hud lane copies into Art/Hud: hud.gd's GLYPHS,
        /// GLYPH_FALLBACK, EXTRA_ICONS and OUT_ICONS, and every gun's own icon (Weapons.icons(): weapons.gd DEFS
        /// "icon"), as on main 041233d (hud_panels.gd's v_tick and v_skull are among them). The lobby's own icons are
        /// the ui lane's (Art/UI/icons), where HudDraw.Tex looks next.
        static readonly string[] HudIcons =
        {
            // GLYPHS
            "v_fire", "v_scope", "stance_jump", "stance_crouch", "stance_prone", "stance_sprint", "v_medkit", "v_wall",
            "item_grenade", "v_settings", "v_eye", "v_mag", "v_fist", "v_change_gun",
            // GLYPH_FALLBACK (but PRONE's and RUN's: their own signs are always there, and every match kept the spare ones in its memory)
            "v_chevron",
            // EXTRA_ICONS (v_fist and v_mag are above; OUT_ICONS' v_zone, v_skull and item_grenade too)
            "v_headshot", "v_helmet", "v_vest", "v_zone", "badge_elim", "v_tick", "v_scope_on", "v_skull", "v_splat",
            // Weapons.icons(), in weapons.gd's order
            "weapon_ar", "weapon_smg", "weapon_lever", "weapon_sg", "weapon_pistol", "weapon_sniper", "weapon_ak",
            "weapon_groza", "weapon_bizon", "weapon_m1917", "weapon_sks", "weapon_kar98k", "weapon_sidearm",
        };

        /// hud_draw.gd's drawing helpers (the golden has cases of each).
        static readonly string[] DrawingHelpers =
        {
            "band", "button", "close_button", "corner_brackets", "count_badge", "disk", "fire_frame", "glyph_button", "icon",
            "item_arc", "plate", "ring", "slanted", "slot_rect", "small_disc", "text", "text_parts", "two_tone", "vband",
        };

        UiFonts fonts;
        Dictionary<string, object> calls, helpers;

        [OneTimeSetUp]
        public void Load()
        {
            fonts = new UiFonts();
            // (with the colours that are ours in both what a helper is given and what it draws: OurLook.Hud)
            calls = OurLook.OfHud((Dictionary<string, object>)CanvasGolden.Load("Hud", "hud_draw_calls.json"));
            helpers = (Dictionary<string, object>)CanvasGolden.Load("Hud", "hud_draw_helpers.json");
        }

        [OneTimeTearDown]
        public void FreeFonts()
        {
            fonts.Dispose();
        }

        // --------------------------------------------------------------------------------------------- helpers

        /// Godot's own text metrics (text_metrics: Font.get_string_size(text).x, get_ascent and get_descent of a face,
        /// per kind and size): text measured in a face, at a size or of a text Godot did not measure fails the test.
        sealed class GodotMetrics : ITextMetrics
        {
            readonly Dictionary<string, object> byKind;

            public GodotMetrics(Dictionary<string, object> byKind)
            {
                this.byKind = byKind;
            }

            Dictionary<string, object> At(string kind, int size)
            {
                if (byKind.TryGetValue(kind, out var sizes) && ((Dictionary<string, object>)sizes).TryGetValue(N(size), out var m))
                    return (Dictionary<string, object>)m;
                throw new AssertionException("Godot measured no text in \"" + kind + "\" at " + N(size) + Regenerate);
            }

            public float StringWidth(string fontKind, string text, int fontSize)
            {
                var widths = (Dictionary<string, object>)At(fontKind, fontSize)["widths"];
                if (!widths.TryGetValue(text, out var w))
                    throw new AssertionException("Godot did not measure \"" + text + "\" in \"" + fontKind + "\" at " + N(fontSize) + Regenerate);
                return CanvasGolden.F(w);
            }

            public float Ascent(string fontKind, int fontSize) => CanvasGolden.F(At(fontKind, fontSize)["ascent"]);

            public float Descent(string fontKind, int fontSize) => CanvasGolden.F(At(fontKind, fontSize)["descent"]);
        }

        static string N(int n) => n.ToString(CultureInfo.InvariantCulture);

        static string N(double d) => d.ToString("R", CultureInfo.InvariantCulture);

        static double D(object v) => (double)v;

        static int I(object v) => (int)(double)v;

        static bool B(object v) => (bool)v;

        static string S(object v) => (string)v;

        static Vector2 V(object v) => CanvasGolden.V(v);

        static Color C(object v) => CanvasGolden.C(v);

        static Rect R(object v) => CanvasGolden.R(v);

        /// make_hud.gd writes a texture as {"texture": its icon name}, no texture as null.
        static Texture2D T(object v)
        {
            if (v == null)
                return null;
            string name = (string)((Dictionary<string, object>)v)["texture"];
            return HudDraw.Tex(name) ?? throw new AssertionException("HudDraw.Tex(\"" + name + "\") found no icon");
        }

        /// make_hud.gd's [[text, Color], ...].
        static TextPart[] Parts(object v)
        {
            var list = (List<object>)v;
            var parts = new TextPart[list.Count];
            for (int i = 0; i < parts.Length; i++)
            {
                var p = (List<object>)list[i];
                parts[i] = new TextPart((string)p[0], C(p[1]));
            }
            return parts;
        }

        static string NameOf(Texture t) => t == null ? null : t.name;

        static string GoldenTexture(object v) => v == null ? null : (string)((Dictionary<string, object>)v)["texture"];

        /// The first game's own button disc: a golden case that names no fill was drawn with it, and ours is darker (OurLook.Hud).
        static readonly Color HisDisc = OurLook.Hud["BTN_BG"].his;

        /// One golden case on `ci`: the helper given exactly the arguments Godot's case gave it (the rest are the
        /// port's defaults, which must be Godot's); what it returned (null for none).
        static object Run(ICanvas2D ci, string fn, List<object> a)
        {
            switch (fn + "/" + N(a.Count))
            {
                case "ring/4": HudDraw.Ring(ci, V(a[0]), D(a[1]), C(a[2]), D(a[3])); return null;
                case "ring/5": HudDraw.Ring(ci, V(a[0]), D(a[1]), C(a[2]), D(a[3]), D(a[4])); return null;
                case "ring/6": HudDraw.Ring(ci, V(a[0]), D(a[1]), C(a[2]), D(a[3]), D(a[4]), D(a[5])); return null;
                case "disk/3": HudDraw.Disk(ci, V(a[0]), D(a[1]), C(a[2])); return null;
                case "two_tone/3": HudDraw.TwoTone(ci, V(a[0]), D(a[1]), C(a[2])); return null;
                case "button/4": HudDraw.Button(ci, V(a[0]), D(a[1]), T(a[2]), D(a[3]), fill: HisDisc); return null;
                case "button/5": HudDraw.Button(ci, V(a[0]), D(a[1]), T(a[2]), D(a[3]), B(a[4]), fill: HisDisc); return null;
                case "button/6": HudDraw.Button(ci, V(a[0]), D(a[1]), T(a[2]), D(a[3]), B(a[4]), B(a[5]), fill: HisDisc); return null;
                case "button/7": HudDraw.Button(ci, V(a[0]), D(a[1]), T(a[2]), D(a[3]), B(a[4]), B(a[5]), B(a[6]), fill: HisDisc); return null;
                case "button/8": HudDraw.Button(ci, V(a[0]), D(a[1]), T(a[2]), D(a[3]), B(a[4]), B(a[5]), B(a[6]), D(a[7]), fill: HisDisc); return null;
                case "button/9":
                    HudDraw.Button(ci, V(a[0]), D(a[1]), T(a[2]), D(a[3]), B(a[4]), B(a[5]), B(a[6]), D(a[7]), V(a[8]), HisDisc);
                    return null;
                case "button/10":
                    HudDraw.Button(ci, V(a[0]), D(a[1]), T(a[2]), D(a[3]), B(a[4]), B(a[5]), B(a[6]), D(a[7]), V(a[8]), C(a[9]));
                    return null;
                case "small_disc/3": HudDraw.SmallDisc(ci, V(a[0]), D(a[1]), D(a[2])); return null;
                case "small_disc/4": HudDraw.SmallDisc(ci, V(a[0]), D(a[1]), D(a[2]), B(a[3])); return null;
                case "glyph_button/4": HudDraw.GlyphButton(ci, V(a[0]), D(a[1]), T(a[2]), D(a[3])); return null;
                case "glyph_button/5": HudDraw.GlyphButton(ci, V(a[0]), D(a[1]), T(a[2]), D(a[3]), B(a[4])); return null;
                case "glyph_button/6": HudDraw.GlyphButton(ci, V(a[0]), D(a[1]), T(a[2]), D(a[3]), B(a[4]), D(a[5])); return null;
                case "glyph_button/7": HudDraw.GlyphButton(ci, V(a[0]), D(a[1]), T(a[2]), D(a[3]), B(a[4]), D(a[5]), B(a[6])); return null;
                case "item_arc/3": HudDraw.ItemArc(ci, V(a[0]), D(a[1]), D(a[2])); return null;
                case "item_arc/4": HudDraw.ItemArc(ci, V(a[0]), D(a[1]), D(a[2]), B(a[3])); return null;
                case "item_arc/5": HudDraw.ItemArc(ci, V(a[0]), D(a[1]), D(a[2]), B(a[3]), B(a[4])); return null;
                case "fire_frame/3": HudDraw.FireFrame(ci, V(a[0]), D(a[1]), D(a[2])); return null;
                case "fire_frame/4": HudDraw.FireFrame(ci, V(a[0]), D(a[1]), D(a[2]), D(a[3])); return null;
                case "slot_rect/3": HudDraw.SlotRect(ci, R(a[0]), D(a[1]), C(a[2])); return null;
                case "plate/1": HudDraw.Plate(ci, R(a[0])); return null;
                case "plate/2": HudDraw.Plate(ci, R(a[0]), D(a[1])); return null;
                case "count_badge/4": HudDraw.CountBadge(ci, V(a[0]), D(a[1]), (long)D(a[2]), D(a[3])); return null;
                case "slanted/6": HudDraw.Slanted(ci, D(a[0]), D(a[1]), D(a[2]), D(a[3]), D(a[4]), C(a[5])); return null;
                case "corner_brackets/3": HudDraw.CornerBrackets(ci, R(a[0]), D(a[1]), C(a[2])); return null;
                case "corner_brackets/4": HudDraw.CornerBrackets(ci, R(a[0]), D(a[1]), C(a[2]), D(a[3])); return null;
                case "band/3": HudDraw.Band(ci, R(a[0]), C(a[1]), C(a[2])); return null;
                case "vband/3": HudDraw.Vband(ci, R(a[0]), C(a[1]), C(a[2])); return null;
                case "close_button/2": HudDraw.CloseButton(ci, V(a[0]), D(a[1])); return null;
                case "close_button/3": HudDraw.CloseButton(ci, V(a[0]), D(a[1]), D(a[2])); return null;
                case "icon/4": HudDraw.Icon(ci, T(a[0]), V(a[1]), V(a[2]), C(a[3])); return null;
                case "text/4": return HudDraw.Text(ci, S(a[0]), V(a[1]), I(a[2]), C(a[3]));
                case "text/5": return HudDraw.Text(ci, S(a[0]), V(a[1]), I(a[2]), C(a[3]), I(a[4]));
                case "text/6": return HudDraw.Text(ci, S(a[0]), V(a[1]), I(a[2]), C(a[3]), I(a[4]), I(a[5]));
                case "text/7": return HudDraw.Text(ci, S(a[0]), V(a[1]), I(a[2]), C(a[3]), I(a[4]), I(a[5]), S(a[6]));
                case "text/8": return HudDraw.Text(ci, S(a[0]), V(a[1]), I(a[2]), C(a[3]), I(a[4]), I(a[5]), S(a[6]), C(a[7]));
                case "text_parts/3": return HudDraw.TextParts(ci, Parts(a[0]), V(a[1]), I(a[2]));
                case "text_parts/4": return HudDraw.TextParts(ci, Parts(a[0]), V(a[1]), I(a[2]), I(a[3]));
                case "text_parts/5": return HudDraw.TextParts(ci, Parts(a[0]), V(a[1]), I(a[2]), I(a[3]), I(a[4]));
                case "text_parts/6": return HudDraw.TextParts(ci, Parts(a[0]), V(a[1]), I(a[2]), I(a[3]), I(a[4]), S(a[5]));
                case "text_parts/7": return HudDraw.TextParts(ci, Parts(a[0]), V(a[1]), I(a[2]), I(a[3]), I(a[4]), S(a[5]), D(a[6]));
            }
            throw new ArgumentException("no case of HudDraw for " + fn + " with " + N(a.Count) + " arguments");
        }

        /// What FIRE's frame is of Godot's calls (Tools/ported_from/look.txt, THE FIRE SIGN): of the band, the ring, its ticks and the
        /// dotted halo the ring alone, in our teal, solid, HudDraw.FIRE_RING wide, on the inside of the same edge.
        static List<Dictionary<string, object>> OurFire(List<Dictionary<string, object>> godot, double opacity)
        {
            var ring = godot.Find(c => (string)c["op"] == "draw_arc" && ((List<object>)c["color"])[0] is double r && r > 0.5);
            double edge = D(ring["radius"]) + D(ring["width"]) * 0.5, width = Math.Max(2.0, edge * HudDraw.FIRE_RING);
            Color teal = Palette.Accent;
            ring["radius"] = edge - width * 0.5;
            ring["width"] = width;
            ring["color"] = new List<object> { (double)teal.r, (double)teal.g, (double)teal.b, opacity };
            return new List<Dictionary<string, object>> { ring };
        }

        /// The first game's own disc of a pressed button; ours is the cream of the texts (Tools/ported_from/cross.txt).
        static readonly Color HisPress = new Color(0.3f, 0.31f, 0.33f, 0.66f);

        static bool Pressed(string fn, List<object> a) =>
            (fn == "button" || fn == "glyph_button") && a.Count > 4 && B(a[4]) || fn == "small_disc" && a.Count > 3 && B(a[3]);

        /// What a pressed button is of Godot's calls: one cream disc in place of his grey ones, the same dark hairline, our ring outside
        /// it, and the glyph where and as large as his, in ink.
        static List<Dictionary<string, object>> OurPress(List<Dictionary<string, object>> godot, double r, double opacity)
        {
            List<object> Paint(Color c, double alpha) => new List<object> { (double)c.r, (double)c.g, (double)c.b, alpha };
            var ours = new List<Dictionary<string, object>>();
            var disc = new Dictionary<string, object>(godot[0]) { ["color"] = Paint(UiKit.TEXT, 0.8 * opacity) };
            ours.Add(disc);
            foreach (var c in godot)
            {
                if ((string)c["op"] == "draw_circle")
                    continue;
                if ((string)c["op"] == "draw_texture_rect")
                    ours.Add(new Dictionary<string, object>(c) { ["modulate"] = Paint(UiKit.INK, D(((List<object>)c["modulate"])[3])) });
                else
                {
                    ours.Add(c);
                    ours.Add(new Dictionary<string, object>(c)
                    {
                        ["color"] = Paint(UiKit.TEXT, opacity), ["width"] = HudDraw.PRESS_RING, ["radius"] = r + HudDraw.PRESS_GAP + HudDraw.PRESS_RING * 0.5,
                    });
                }
            }
            return ours;
        }

        // ------------------------------------------------------------------------------------- next to Godot

        /// Every case of every drawing helper makes Godot's calls, in Godot's order, with Godot's arguments (numbers
        /// within a float step), and returns what Godot's returned: on Godot's text metrics, the text is laid out as
        /// Godot laid it out (aligned on its width, centred on the face's ascent and descent).
        [Test]
        public void EveryHelperDrawsWhatGodotDrew()
        {
            var metrics = new GodotMetrics((Dictionary<string, object>)calls["text_metrics"]);
            var cases = CanvasGolden.Cases(calls);
            var failures = new List<string>();
            var run = new SortedSet<string>(StringComparer.Ordinal);
            int drawn = 0;
            for (int i = 0; i < cases.Count; i++)
            {
                var c = cases[i];
                string fn = (string)c["fn"];
                var args = (List<object>)c["args"];
                string at = "case " + N(i) + " " + fn + " (" + N(args.Count) + " arguments): ";
                var rec = new RecordingCanvas(metrics);
                object ret;
                try
                {
                    ret = Run(rec, fn, args);
                }
                catch (Exception e)
                {
                    failures.Add(at + e.GetType().Name + ": " + e.Message);
                    continue;
                }
                run.Add(fn);
                var want = CanvasGolden.Calls(c);
                if (fn == "fire_frame")
                    want = OurFire(want, D(args[2]));
                else if (Pressed(fn, args))
                    want = OurPress(want, D(args[1]), D(args[fn == "small_disc" ? 2 : 3]));
                if (rec.Calls.Count != want.Count)
                    failures.Add(at + N(rec.Calls.Count) + " calls, Godot made " + N(want.Count) + ": " + string.Join("; ", rec.Calls));
                else
                {
                    for (int k = 0; k < want.Count; k++)
                    {
                        string why = CanvasGolden.Mismatch(rec.Calls[k], want[k], Tolerance);
                        if (why != null)
                            failures.Add(at + "call " + N(k) + ": " + why);
                    }
                }
                object godot = c["ret"];
                bool same = godot == null ? ret == null : ret is double r && r == (double)godot;
                if (!same)
                    failures.Add(at + "returned " + (ret is double mine ? N(mine) : "nothing") + ", Godot's "
                        + (godot is double theirs ? N(theirs) : "nothing"));
                drawn += want.Count;
            }
            Assert.That(failures, Is.Empty, string.Join("\n", failures));
            Assert.That(cases.Count, Is.EqualTo(83), "hud_draw_calls.json's cases" + Regenerate);
            Assert.That(run, Is.EquivalentTo(DrawingHelpers), "every drawing helper of hud_draw.gd");
            TestContext.Out.WriteLine("hud_draw.gd: " + N(cases.Count) + " cases, " + N(drawn) + " calls, as Godot's");
        }

        /// time_text: "MM:SS" of whole seconds rounded up, minutes past 99 as they come; each answer made once.
        [Test]
        public void TimeTextIsGodots()
        {
            var cases = (List<object>)helpers["time_text"];
            Assert.That(cases.Count, Is.EqualTo(33));
            foreach (List<object> c in cases)
            {
                double s = D(c[0]);
                string text = HudDraw.TimeText(s);
                Assert.That(text, Is.EqualTo((string)c[1]), "time_text(" + N(s) + ")");
                if (s <= 5999.0)
                    Assert.That(HudDraw.TimeText(s), Is.SameAs(text), "time_text(" + N(s) + ") again: made once");
            }
            Assert.That(HudDraw.TimeText(double.NaN), Is.EqualTo("00:00"), "maxf(NAN, 0.0) is 0.0 in Godot");
        }

        /// tests/round_rules_unit.gd _stage_clock, its time_text half: the round's top clock at the stage times, the
        /// time left worked out in doubles as round_rules.gd's stage_left works it out (STAGE1_S 20 s, STAGE2_S 90 s,
        /// SQUAD_STAGE2_S 120 s at the pin). Its RoundRules half (the stages, stage_at, fight_time) is the foundation
        /// lane's (Core.Rules.Tests, PLAN 3.4).
        [Test]
        public void StageClock()
        {
            const double STAGE1_S = 20.0, STAGE2_S = 90.0, SQUAD_STAGE2_S = 120.0;
            static double StageLeft(double elapsed, double stage2) =>
                elapsed < STAGE1_S ? STAGE1_S - elapsed : Math.Max(STAGE1_S + stage2 - elapsed, 0.0);
            Assert.That(HudDraw.TimeText(StageLeft(0.0, STAGE2_S)), Is.EqualTo("00:20"), "stage 1 counts 00:20 down");
            Assert.That(HudDraw.TimeText(StageLeft(19.99, STAGE2_S)), Is.EqualTo("00:01"), "stage 1, 0.01 s left");
            Assert.That(HudDraw.TimeText(StageLeft(20.0, STAGE2_S)), Is.EqualTo("01:30"), "stage 2 counts 01:30 down");
            Assert.That(HudDraw.TimeText(StageLeft(109.99, STAGE2_S)), Is.EqualTo("00:01"), "stage 2, 0.01 s left");
            Assert.That(HudDraw.TimeText(StageLeft(115.0, STAGE2_S)), Is.EqualTo("00:00"), "stage 2 over: 00:00");
            Assert.That(HudDraw.TimeText(StageLeft(20.0, SQUAD_STAGE2_S)), Is.EqualTo("02:00"), "a SQUAD's stage 2 counts 02:00 down");
        }

        /// weapon_icon_name, weapon_tex and tex with their fallbacks (a name that failed is remembered: its fallback
        /// is asked each time), in Godot's order.
        [Test]
        public void IconsAreFoundAsGodotFindsThem()
        {
            foreach (List<object> c in (List<object>)helpers["weapon_icon_name"])
            {
                var def = new GDict();
                foreach (var kv in (Dictionary<string, object>)c[0])
                    def[kv.Key] = kv.Value;
                Assert.That(HudDraw.WeaponIconName(def), Is.EqualTo((string)c[1]), "weapon_icon_name(" + GV.Str(def) + ")");
            }
            foreach (List<object> c in (List<object>)helpers["weapon_tex"])
            {
                var def = new GDict { { "icon", (string)c[0] } };
                Assert.That(NameOf(HudDraw.WeaponTex(def)), Is.EqualTo(GoldenTexture(c[1])), "weapon_tex(" + GV.Str(def) + ")");
            }
            foreach (List<object> c in (List<object>)helpers["tex"])
                Assert.That(NameOf(HudDraw.Tex((string)c[0], (string)c[1])), Is.EqualTo(GoldenTexture(c[2])),
                    "tex(\"" + c[0] + "\", \"" + c[1] + "\")");
            HudDraw.PreloadIcons(HudIcons);
            foreach (var name in HudIcons)
                Assert.That(HudDraw.Tex(name), Is.SameAs(Resources.Load<Texture2D>(HudDraw.ICON_RESOURCES + name)), name + ": the Art/Hud copy");
            Assert.That(HudDraw.Tex("no_such_icon", "v_skull"), Is.SameAs(HudDraw.Tex("v_skull")));
        }

        /// two_tone_alphas to the bit: Godot's doubles, made float32 by its Vector2.
        [Test]
        public void TwoToneAlphasAreGodotsToTheBit()
        {
            var cases = (List<object>)helpers["two_tone_alphas"];
            Assert.That(cases.Count, Is.EqualTo(19));
            foreach (List<object> c in cases)
            {
                Vector2 mine = HudDraw.TwoToneAlphas(D(c[0]));
                var godot = (List<object>)c[1];
                Assert.That(mine.x, Is.EqualTo((float)D(godot[0])), "two_tone_alphas(" + N(D(c[0])) + ").x");
                Assert.That(mine.y, Is.EqualTo((float)D(godot[1])), "two_tone_alphas(" + N(D(c[0])) + ").y");
            }
        }

        /// text_width and parts_width on Godot's metrics: the face of the kind at maxi(size, 6), as Godot measures.
        [Test]
        public void TextIsMeasuredAsGodotMeasuresIt()
        {
            var ci = new RecordingCanvas(new GodotMetrics((Dictionary<string, object>)calls["text_metrics"]));
            foreach (List<object> c in (List<object>)helpers["text_width"])
                Assert.That(HudDraw.TextWidth(ci, (string)c[0], I(c[1]), (string)c[2]), Is.EqualTo(D(c[3])),
                    "text_width(\"" + c[0] + "\", " + N(I(c[1])) + ", \"" + c[2] + "\")");
            foreach (List<object> c in (List<object>)helpers["parts_width"])
                Assert.That(HudDraw.PartsWidth(ci, Parts(c[0]), I(c[1]), (string)c[2]), Is.EqualTo(D(c[3])),
                    "parts_width(" + N(((List<object>)c[0]).Count) + " parts, " + N(I(c[1])) + ", \"" + c[2] + "\")");
            Assert.That(ci.Calls, Is.Empty, "measuring draws nothing");
        }

        /// face(kind): ui.gd's font of the kind (a file, or a variation of one: the ui lane's VARIATIONS hold Godot's
        /// numbers), "light" the number face's light cut, any other kind the bold file.
        [Test]
        public void TheFacesAreGodots()
        {
            var hud = new HudFonts(fonts);
            var faces = (Dictionary<string, object>)helpers["face"];
            Assert.That(faces.Count, Is.EqualTo(9));
            foreach (var kv in faces)
            {
                string face = HudDraw.Face(kv.Key);
                var info = (Dictionary<string, object>)kv.Value;
                string at = "face(\"" + kv.Key + "\") = \"" + face + "\"";
                if (info.TryGetValue("file", out var file))
                {
                    Assert.That(hud.Font(face).name, Is.EqualTo(Path.GetFileNameWithoutExtension((string)file)), at + ": its file");
                    Assert.That(UiFonts.VARIATIONS.ContainsKey(face), Is.False, at + ": the file as it is");
                    Assert.That(hud.Style(face), Is.EqualTo(FontStyle.Normal), at + ": the file as it is");
                }
                else
                {
                    Assert.That(hud.Font(face).name, Is.EqualTo(Path.GetFileNameWithoutExtension((string)info["variation_of"])), at + ": its file");
                    var v = UiFonts.VARIATIONS[face];
                    var t = (List<object>)info["transform"];
                    Assert.That(v.Embolden, Is.EqualTo((float)D(info["embolden"])), at + ": variation_embolden");
                    Assert.That(v.Slant, Is.EqualTo((float)D(t[1])), at + ": the slant (variation_transform's x.y)");
                    Assert.That(new[] { D(t[0]), D(t[2]), D(t[3]), D(t[4]), D(t[5]) }, Is.EqualTo(new[] { 1.0, 0.0, 1.0, 0.0, 0.0 }),
                        at + ": a slant and nothing else");
                    Assert.That(hud.Style(face), Is.EqualTo(UiFonts.StyleOf(face)), at);
                }
            }
            Assert.That(HudDraw.Face("unknown_kind"), Is.EqualTo("bold"));
            Assert.That(HudDraw.Face(""), Is.EqualTo("bold"));
            Assert.That(HudDraw.Face(null), Is.EqualTo("bold"));
            Assert.That(HudDraw.Face("Light"), Is.EqualTo("bold"), "kinds are exact");
        }

        [Test]
        public void TheConstantsAreGodots()
        {
            var godot = (Dictionary<string, object>)helpers["constants"];
            var ours = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                { "ICON_DIR", HudDraw.ICON_DIR }, { "BTN_BG", HudDraw.BTN_BG }, { "FIRE_BG", HudDraw.FIRE_BG },
                { "BTN_BG_PRESSED", HudDraw.BTN_BG_PRESSED }, { "DISC_INNER", HudDraw.DISC_INNER }, { "DISC_BAND", HudDraw.DISC_BAND },
                { "BTN_EDGE", HudDraw.BTN_EDGE }, { "BTN_RIM", HudDraw.BTN_RIM }, { "SMALL_BG", HudDraw.SMALL_BG },
                { "INK", HudDraw.INK }, { "GLYPH", HudDraw.GLYPH }, { "GOLD", HudDraw.GOLD }, { "ON_INK", HudDraw.ON_INK },
                { "YELLOW", HudDraw.YELLOW }, { "BLUE", HudDraw.BLUE }, { "ORANGE", HudDraw.ORANGE }, { "RED", HudDraw.RED },
                { "KILL_RED", HudDraw.KILL_RED }, { "DMG_BODY", HudDraw.DMG_BODY }, { "DMG_HEAD", HudDraw.DMG_HEAD },
                { "FEED_ELIM", HudDraw.FEED_ELIM }, { "FEED_HEAD", HudDraw.FEED_HEAD }, { "HP_WHITE", HudDraw.HP_WHITE },
                { "HEAL_GREEN", HudDraw.HEAL_GREEN }, { "PANEL_BG", HudDraw.PANEL_BG }, { "CARD_BG", HudDraw.CARD_BG },
                { "SHADOW", HudDraw.SHADOW }, { "SLOT_BG", HudDraw.SLOT_BG }, { "LIGHT_FONT", HudDraw.LIGHT_FONT },
                { "LIGHT_EMBOLDEN", HudDraw.LIGHT_EMBOLDEN }, { "FIRE_HALO", HudDraw.FIRE_HALO }, { "FIRE_BAND", HudDraw.FIRE_BAND },
            };
            Assert.That(ours.Keys, Is.EquivalentTo(godot.Keys), "hud_draw.gd's constants" + Regenerate);
            Assert.That(OurLook.Hud.Keys, Is.SubsetOf(godot.Keys), "the ones that are ours");
            foreach (var kv in godot)
            {
                switch (ours[kv.Key])
                {
                    case Color c when kv.Key == "BTN_BG_PRESSED":
                        Assert.That(C(kv.Value), Is.EqualTo(HisPress), kv.Key + ": Godot's");
                        Assert.That(c, Is.EqualTo(UiColor.WithAlpha(UiKit.TEXT, 0.8f)), kv.Key + ": ours");
                        break;
                    case Color c when OurLook.Hud.TryGetValue(kv.Key, out var pair):
                        Assert.That(C(kv.Value), Is.EqualTo(pair.his), kv.Key + ": Godot's");
                        Assert.That(new[] { c.r, c.g, c.b, c.a }, Is.EqualTo(new[] { pair.ours.r, pair.ours.g, pair.ours.b, pair.ours.a }).Within(0.003f),
                            kv.Key + ": ours");
                        break;
                    case Color c:
                        var g = (List<object>)kv.Value;
                        Assert.That(new[] { c.r, c.g, c.b, c.a }, Is.EqualTo(new[] { (float)D(g[0]), (float)D(g[1]), (float)D(g[2]), (float)D(g[3]) }),
                            kv.Key);
                        break;
                    case double d:
                        Assert.That(d, Is.EqualTo(D(kv.Value)), kv.Key);
                        break;
                    default:
                        Assert.That(ours[kv.Key], Is.EqualTo(kv.Value), kv.Key);
                        break;
                }
            }
            Assert.That(HudDraw.LIGHT_FONT, Does.EndWith("/" + HudFonts.LIGHT_FILE + ".ttf"), "HudFonts loads LIGHT_FONT's file");
        }

        // ----------------------------------------------------------------------------------------------- FIRE

        /// The FIRE button is told from every other one by its ring: one solid teal line round an ink disc, the white flash in it.
        /// Held, the ring grows with its disc; nothing else is drawn round it.
        [Test]
        public void TheFireSignIsOneSolidTealRing()
        {
            var at = new Vector2(640f, 360f);
            foreach (double grow in new[] { 1.0, 1.1, HudDraw.FIRE_BAND })
            {
                var ci = new RecordingCanvas();
                HudDraw.FireFrame(ci, at, 60.0, 0.85, grow);
                Assert.That(ci.Calls.Count, Is.EqualTo(1), "the ring and nothing else, x " + N(grow));
                CanvasCall ring = ci.Calls[0];
                Assert.That(ring.Op, Is.EqualTo("draw_arc"));
                var teal = (Color)ring["color"];
                Assert.That(new[] { teal.r, teal.g, teal.b }, Is.EqualTo(new[] { Palette.Accent.r, Palette.Accent.g, Palette.Accent.b }), "the game's teal");
                Assert.That(teal.a, Is.EqualTo(0.85f), "as strong as the button is");
                Assert.That((float)ring["radius"] + (float)ring["width"] * 0.5f, Is.EqualTo((float)(60.0 * grow)).Within(1e-3f), "its outer edge is the disc's");
                Assert.That((float)ring["width"], Is.InRange((float)(4.0 * grow), (float)(6.0 * grow)), "wide enough to see beside the thumb");
                Assert.That((float)ring["end_angle"] - (float)ring["start_angle"], Is.EqualTo(Mathf.PI * 2f).Within(1e-4f), "closed");
            }
            Color disc = UiColor.WithAlpha(HudDraw.FIRE_BG, 1f);
            Assert.That(PaletteTests.Contrast(HudDraw.FIRE_LINE, disc), Is.GreaterThanOrEqualTo(3.0), "the ring on its disc");
            Assert.That(PaletteTests.Contrast(Color.white, disc), Is.GreaterThanOrEqualTo(12.0), "the flash on its disc");
        }

        /// The flash in it has six points (ours: Tools/look/make_look.py, fire): a circle through them meets it six times.
        [Test]
        public void TheFireSignIsAFlashOfSixPoints()
        {
            var t = new Texture2D(2, 2);
            try
            {
                Assert.That(t.LoadImage(File.ReadAllBytes(IconsFolder + "v_fire.png")), Is.True);
                Assert.That((t.width, t.height), Is.EqualTo((192, 192)));
                foreach (float r in new[] { 60f, 66f })
                {
                    int points = 0;
                    bool was = On(t, r, 359f);
                    for (int a = 0; a < 360; a++)
                    {
                        bool on = On(t, r, a);
                        if (on && !was)
                            points++;
                        was = on;
                    }
                    Assert.That(points, Is.EqualTo(6), "points at " + r + " px from the middle");
                }
                Assert.That(t.GetPixel(96, 96).a, Is.EqualTo(1f), "a bright core");
                foreach (Color32 p in t.GetPixels32())
                    Assert.That((p.r, p.g, p.b), Is.EqualTo(((byte)255, (byte)255, (byte)255)), "white, tinted by the HUD");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(t);
            }
        }

        static bool On(Texture2D t, float r, float deg)
        {
            float a = deg * Mathf.Deg2Rad;
            return t.GetPixel(Mathf.RoundToInt(95.5f + Mathf.Sin(a) * r), Mathf.RoundToInt(95.5f + Mathf.Cos(a) * r)).a > 0.5f;
        }

        // ----------------------------------------------------------------------------------------------- the marks

        /// Gold belongs to a reward alone (coins, a level, a win), so the match screen has one mark of it: an elimination's verb in
        /// the feed, in the house's marigold itself. The number of one's own hit is warm too, and paler. Every other colour keeps clear
        /// of it, and what is on, chosen or gone wrong reads on the grounds it stands on (ours: Tools/ported_from/look.txt).
        [Test]
        public void TheMatchScreensMarksKeepClearOfGoldAndRead()
        {
            int colours = 0;
            foreach (FieldInfo f in typeof(HudDraw).GetFields(BindingFlags.Public | BindingFlags.Static))
                if (f.FieldType == typeof(Color))
                {
                    var c = (Color)f.GetValue(null);
                    if (f.Name == nameof(HudDraw.FEED_ELIM))
                    {
                        Assert.That(c, Is.EqualTo(UiKit.GOLD), "an elimination's verb");
                        continue;
                    }
                    if (f.Name == nameof(HudDraw.DMG_BODY))
                    {
                        Assert.That(c, Is.EqualTo((Color)new Color32(0xFF, 0xCC, 0x33, 0xFF)), "the number of one's own hit: warm, not the crosshair's cream");
                        Assert.That(PaletteTests.Contrast(c, UiKit.GOLD), Is.GreaterThan(1.3), "and paler than the gold of a reward");
                        continue;
                    }
                    Color.RGBToHSV(c, out float hue, out float sat, out float val);
                    Assert.That(sat > 0.35f && val > 0.5f && hue * 360f > 28f && hue * 360f < 70f, Is.False, f.Name + " is a gold: " + c);
                    colours++;
                }
            Assert.That(colours, Is.GreaterThan(20), "the palette was read");
            foreach (Color picture in new[] { Color.white, Color.black })
            {
                Color panel = PaletteTests.Over(HudDraw.PANEL_BG, picture), card = PaletteTests.Over(HudDraw.CARD_BG, panel);
                Color chosen = PaletteTests.Over(UiColor.WithAlpha(UiKit.ACCENT, 0.22f), card);
                foreach (Color ground in new[] { panel, card, chosen })
                {
                    Assert.That(PaletteTests.Contrast(HudDraw.YELLOW, ground), Is.GreaterThanOrEqualTo(4.5), "a mark on " + ground);
                    Assert.That(PaletteTests.Contrast(new Color(0.72f, 0.76f, 0.82f), ground), Is.GreaterThanOrEqualTo(4.5), "small words on " + ground);
                }
                Assert.That(PaletteTests.Contrast(HudDraw.RED, PaletteTests.Over(new Color(0f, 0f, 0f, 0.5f), panel)), Is.GreaterThanOrEqualTo(4.5),
                    "the last seconds of a countdown");
            }
            var hall = new Color(0.45f, 0.45f, 0.45f);
            foreach (Color disc in new[] { HudDraw.BTN_BG, HudDraw.SMALL_BG })
                Assert.That(PaletteTests.Contrast(HudDraw.ON_INK, PaletteTests.Over(disc, hall)), Is.GreaterThanOrEqualTo(4.5), "a glyph that is on, on its disc");
        }

        static double Lin(double v) => v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);

        /// How bright `c` is on a ground of the brightness `under`, mixed in linear light as the match draws it.
        static double LinearOver(Color c, double alpha, double under) =>
            (0.2126 * Lin(c.r) + 0.7152 * Lin(c.g) + 0.0722 * Lin(c.b)) * alpha + under * (1.0 - alpha);

        /// A round button's white glyph reads on its disc over the hall's palest floor, at the opacity the buttons have by
        /// default, and the ground still shows through the disc.
        [Test]
        public void ARoundButtonReadsOnThePalestFloor()
        {
            double floor = LinearOver(new Color(155f / 255f, 146f / 255f, 131f / 255f), 1.0, 0.0);
            double disc = LinearOver(HudDraw.BTN_BG, HudDraw.BTN_BG.a * 0.85, floor);
            double glyph = LinearOver(HudDraw.GLYPH, HudDraw.GLYPH.a * 0.85, disc);
            Assert.That((glyph + 0.05) / (disc + 0.05), Is.GreaterThanOrEqualTo(4.5), "white on the disc");
            Assert.That(disc / floor, Is.InRange(0.35, 0.6), "what is under the button is still seen");
        }

        // ----------------------------------------------------------------------------------------------- the drop

        static CanvasCall[] Drop(double level)
        {
            var ci = new RecordingCanvas();
            HudDraw.Drop(ci, new Vector2(100f, 50f), 40.0, level, HudDraw.BLUE, Color.white, 2.0);
            return ci.Calls.ToArray();
        }

        /// The water drop (ours: no Godot call draws it): its tip up in the middle, a round belly at its foot, convex, as wide as
        /// DROP_W says; the water stands level from its foot up.
        [Test]
        public void ADropStandsOnItsBellyAndItsWaterStandsLevel()
        {
            CanvasCall[] full = Drop(1.0);
            Assert.That(full.Length, Is.EqualTo(2), "the water and the edge");
            Assert.That(full[0].Op, Is.EqualTo("draw_colored_polygon"));
            Assert.That(full[1].Op, Is.EqualTo("draw_polyline"));
            var line = (Vector2[])full[1]["points"];
            Assert.That(line[0], Is.EqualTo(new Vector2(100f, 30f)), "the tip");
            Assert.That(line[line.Length - 1], Is.EqualTo(line[0]), "closed");
            Assert.That((bool)full[1]["antialiased"], Is.True, "a smooth edge");
            float left = float.MaxValue, right = float.MinValue, foot = float.MinValue;
            foreach (Vector2 p in line)
            {
                left = Math.Min(left, p.x);
                right = Math.Max(right, p.x);
                foot = Math.Max(foot, p.y);
            }
            Assert.That(foot, Is.EqualTo(70f).Within(0.01f));
            Assert.That(right - left, Is.EqualTo(40.0 * HudDraw.DROP_W).Within(0.4));
            Assert.That((left + right) * 0.5f, Is.EqualTo(100f).Within(0.01f), "even on both sides");
            for (int i = 0; i + 2 < line.Length; i++)
            {
                Vector2 a = line[i + 1] - line[i], b = line[i + 2] - line[i + 1];
                Assert.That(a.x * b.y - a.y * b.x, Is.GreaterThan(-1e-3f), "convex at point " + (i + 1));
            }
            Assert.That(Drop(0.0).Length, Is.EqualTo(1), "an empty one is its edge alone");
            foreach (double level in new[] { 0.1, 0.35, 0.6, 0.8, 0.95 })
            {
                var water = (Vector2[])Drop(level)[0]["points"];
                float top = float.MaxValue;
                foreach (Vector2 p in water)
                    top = Math.Min(top, p.y);
                Assert.That(70f - top, Is.EqualTo(40.0 * level).Within(0.01), "water to " + level);
                int atTop = 0;
                foreach (Vector2 p in water)
                    if (Math.Abs(p.y - top) < 1e-3f)
                        atTop++;
                Assert.That(atTop, Is.EqualTo(2), "a level surface at " + level);
            }
        }

        // ----------------------------------------------------------------------------------------------- art

        /// The icons that are ours (Tools/look/make_look.py, and the kill badge: Tools/look/make_pictures.py; what the body does:
        /// Tools/look/make_stances.py).
        static readonly string[] OurIcons = { "v_fire", "badge_elim", "v_zone", "stance_sprint", "stance_jump", "stance_crouch", "stance_prone" };

        /// The pictures of the emotes on their wheel: only this game has them (tools/character/emotes_look.py), OWN_SIZE wide and high.
        static readonly string[] EmoteIcons =
        {
            "emote_wave", "emote_come", "emote_clap", "emote_laugh", "emote_salute", "emote_dhol", "emote_rain", "emote_champion",
            "emote_sixer", "emote_kick", "emote_thok", "emote_swag",
        };
        /// Our own glyph of a page, made as the emotes' pictures are (tools/guns/make_icon.py): the lobby's way to GUNS, GLYPH_SIZE
        /// wide and high: it is drawn at a third of that.
        static readonly string[] OwnGlyphs = { "v_guns" };
        const float OWN_SIZE = 192f, GLYPH_SIZE = 96f;

        /// Resources/Art/Hud holds the HUD's icons, each Godot's file byte for byte (hud_draw_helpers.json's SHA-256; but
        /// OurIcons) at Godot's size, imported as its Godot .import says (HudImport: lossless, mipmapped, sampled between
        /// mipmaps, clamped, never shrunk) and loaded by HudDraw.Tex. The EmoteIcons beside them are imported in the same way.
        [Test]
        public void TheIconsAreGodotsFilesImportedAsGodotImportsThem()
        {
            var sha = (Dictionary<string, object>)helpers["icon_sha256"];
            var sizes = (Dictionary<string, object>)helpers["icons"];
            var copied = new List<string>();
            foreach (var path in Directory.GetFiles(IconsFolder, "*.png"))
                copied.Add(Path.GetFileNameWithoutExtension(path));
            var all = new List<string>(HudIcons);
            all.AddRange(EmoteIcons);
            all.AddRange(OwnGlyphs);
            Assert.That(copied, Is.EquivalentTo(all), "Resources/Art/Hud holds the HUD's icons, the emotes', our glyphs and nothing else");
            var emotes = new List<string>();
            for (int e = 0; e < WolfArena.Core.Rules.Character.Emotes.Count; e++)
                emotes.Add("emote_" + WolfArena.Core.Rules.Character.Emotes.Id(e));
            Assert.That(EmoteIcons, Is.EqualTo(emotes), "one picture for each emote");
            using var hash = SHA256.Create();
            foreach (var name in all)
            {
                string path = IconsFolder + name + ".png";
                bool own = Array.IndexOf(EmoteIcons, name) >= 0 || Array.IndexOf(OwnGlyphs, name) >= 0;
                Assert.That(sha.ContainsKey(name), Is.EqualTo(!own), name + ": one of Godot's icons (assets/ui/icons), or an emote's");
                string file = Hex(hash.ComputeHash(File.ReadAllBytes(path)));
                if (own)
                    Assert.That(sha.ContainsValue(file), Is.False, path + ": none of Godot's files under another name");
                else if (Array.IndexOf(OurIcons, name) >= 0 || name == "v_wall")        // (the shield wall is sand bags here: make_look.py, part "bags")
                    Assert.That(file, Is.Not.EqualTo((string)sha[name]), path + ": our own file");
                else
                    Assert.That(file, Is.EqualTo((string)sha[name]), path + ": Godot's file" + Regenerate);
                var ti = AssetImporter.GetAtPath(path) as TextureImporter;
                Assert.That(ti, Is.Not.Null, path + ": imported as a texture");
                string at = path + ": ";
                Assert.That(ti.textureShape, Is.EqualTo(TextureImporterShape.Texture2D), at + "a 2D texture");
                Assert.That(ti.textureType, Is.EqualTo(TextureImporterType.Default), at + "a plain texture");
                Assert.That(ti.sRGBTexture, Is.True, at + "colour, as Godot's 2D textures");
                Assert.That(ti.textureCompression, Is.EqualTo(TextureImporterCompression.Uncompressed), at + "compress/mode=0, lossless");
                Assert.That(ti.mipmapEnabled, Is.True, at + "mipmaps/generate=true");
                Assert.That(ti.mipmapFilter, Is.EqualTo(TextureImporterMipFilter.BoxFilter), at + "mipmaps averaged, as Godot's");
                Assert.That(ti.streamingMipmaps, Is.False, at + "every mipmap there at once");
                Assert.That(ti.ignoreMipmapLimit, Is.True, at + "never shrunk by a quality level");
                Assert.That(ti.filterMode, Is.EqualTo(FilterMode.Trilinear), at + "TEXTURE_FILTER_LINEAR_WITH_MIPMAPS");
                Assert.That(ti.anisoLevel, Is.EqualTo(1), at + "no anisotropy (a flat 2D canvas)");
                Assert.That(ti.wrapMode, Is.EqualTo(TextureWrapMode.Clamp), at + "a canvas item does not repeat");
                Assert.That(ti.alphaSource, Is.EqualTo(TextureImporterAlphaSource.FromInput), at + "the PNG's alpha");
                Assert.That(ti.alphaIsTransparency, Is.True, at + "process/fix_alpha_border=true");
                Assert.That(ti.npotScale, Is.EqualTo(TextureImporterNPOTScale.None), at + "process/size_limit=0: its own size");
                Assert.That(ti.isReadable, Is.False, at + "GPU only");
                bool packed = name.StartsWith("weapon_", StringComparison.Ordinal) || name == "badge_elim";   // (HudPacked: UiArtTests.TheGunsPicturesArePackedAndLookTheSame)
                Assert.That(ti.GetPlatformTextureSettings("Android").overridden, Is.EqualTo(packed), at + "the phone takes these settings");
                if (!packed)
                    Assert.That(ti.GetAutomaticFormat("Android"), Is.EqualTo(TextureImporterFormat.RGBA32), at + "lossless on the phone too");
                var t = Resources.Load<Texture2D>(HudDraw.ICON_RESOURCES + name);
                Assert.That(t, Is.Not.Null, at + "loads by name");
                double side = Array.IndexOf(OwnGlyphs, name) >= 0 ? GLYPH_SIZE : OWN_SIZE;
                var size = own ? new List<object> { side, side } : (List<object>)sizes[name];
                Assert.That(new Vector2(t.width, t.height), Is.EqualTo(new Vector2((float)D(size[0]), (float)D(size[1]))), at + (own ? "the emotes' size" : "Godot's size"));
                Assert.That(t.mipmapCount, Is.GreaterThan(1), at + "mipmapped");
                if (!packed)
                    Assert.That(t.format, Is.EqualTo(TextureFormat.RGBA32), at + "the PNG's own texels");
                Assert.That(HudDraw.Tex(name), Is.SameAs(t), at + "HudDraw.Tex");
            }
        }

        static string Hex(byte[] bytes)
        {
            var sb = new System.Text.StringBuilder(bytes.Length * 2);
            foreach (byte b in bytes)
                sb.Append(b.ToString("x2", CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        // ----------------------------------------------------------------------------------------------- fonts

        /// HudFonts: the ui lane's fonts as they are, plus "light" (LIGHT_FONT's own file, made into a font asset once
        /// and kept, as hud_draw.gd's static _light).
        [Test]
        public void HudFontsAddTheLightFaceToTheUiFonts()
        {
            // the file Godot's face("light") is (hud_draw_helpers.json: LIGHT_FONT, copied by core into Resources/Fonts)
            var godotLight = (Dictionary<string, object>)((Dictionary<string, object>)helpers["face"])[HudFonts.LIGHT];
            string file = Path.GetFileNameWithoutExtension((string)godotLight["file"]);
            Assert.That(file, Is.EqualTo("number_light"));
            var hud = new HudFonts(fonts);
            Assert.That(hud.Inner, Is.SameAs(fonts));
            Assert.That(hud.Font(HudFonts.LIGHT).name, Is.EqualTo(file), "Resources/Fonts/" + file);
            var light = hud.FontAsset(HudFonts.LIGHT);
            Assert.That(light, Is.Not.Null);
            Assert.That(light.name, Is.EqualTo(file));
            Assert.That(light, Is.Not.SameAs(fonts.FontAsset("number")), "its own file, not the number face");
            Assert.That(new HudFonts(fonts).FontAsset(HudFonts.LIGHT), Is.SameAs(light), "made once");
            Assert.That(hud.Style(HudFonts.LIGHT), Is.EqualTo(FontStyle.Normal), "drawn as it is");
            foreach (var kind in new[] { "bold", "semi", "title", "number", "heavy", "italic", "number_italic", "unknown_kind" })
            {
                Assert.That(hud.Font(kind), Is.SameAs(fonts.Font(kind)), kind);
                Assert.That(hud.FontAsset(kind), Is.SameAs(fonts.FontAsset(kind)), kind);
                Assert.That(hud.Style(kind), Is.EqualTo(fonts.Style(kind)), kind);
            }
            Assert.That(HudFonts.Of(null), Is.Null);
            Assert.That(HudFonts.Of(hud), Is.SameAs(hud));
            Assert.That(HudFonts.Of(fonts), Is.InstanceOf<HudFonts>());
            Assert.That(((HudFonts)HudFonts.Of(fonts)).Inner, Is.SameAs(fonts));
            Assert.That(HudFonts.IsLight("light"), Is.True);
            Assert.That(HudFonts.IsLight("Light") || HudFonts.IsLight(null) || HudFonts.IsLight(""), Is.False);
            Assert.Throws<ArgumentNullException>(() => new HudFonts(null));
        }

        // ----------------------------------------------------------------------------------------------- speed

        static readonly TextPart[] Feed =
        {
            new TextPart("Wolf", HudDraw.BLUE), new TextPart(" eliminated ", Color.white), new TextPart("Bot 2", HudDraw.ORANGE),
        };
        static readonly GDict Sniper = new GDict { { "icon", "weapon_sniper" } };
        static double measured;

        /// A HUD frame: every drawing helper, the icons by name, the text helpers in every face.
        static void HudFrame(ICanvas2D ci)
        {
            var c = new Vector2(640.5f, 360.25f);
            Texture2D fire = HudDraw.Tex("v_fire"), gear = HudDraw.Tex("v_settings"), medkit = HudDraw.Tex("v_medkit");
            HudDraw.Button(ci, c, 48.0, fire, 0.9, true, false, true, 0.62, Vector2.zero, HudDraw.FIRE_BG);
            HudDraw.FireFrame(ci, c, 61.2, 0.9, 1.15);
            HudDraw.FireFrame(ci, c, 61.2, 0.9);
            HudDraw.Button(ci, new Vector2(900f, 500f), 40.0, medkit, 0.85, false, true);
            HudDraw.ItemArc(ci, new Vector2(900f, 500f), 40.0, 0.85, true);
            HudDraw.CountBadge(ci, new Vector2(900f, 500f), 40.0, 2, 0.85);
            HudDraw.CountBadge(ci, new Vector2(900f, 500f), 40.0, 0, 0.85);
            HudDraw.Ground(ci, new Vector2(800f, 500f), 40.0, HudDraw.FIRE_BG, 0.85, 0.5, true, false);
            HudDraw.OnRing(ci, new Vector2(800f, 500f), 40.0, 0.85);
            HudDraw.NoneLeft(ci, new Vector2(800f, 500f), 40.0, 0.85);
            HudDraw.SmallDisc(ci, new Vector2(1200f, 60f), 20.0, 0.9);
            HudDraw.GlyphButton(ci, new Vector2(1200f, 60f), 20.0, gear, 0.9, false, 0.56, true);
            HudDraw.Ring(ci, c, 50.0, Color.white, 3.0, 0.25);
            HudDraw.Disk(ci, c, 20.0, new Color(0f, 0f, 0f, 0.5f));
            HudDraw.TwoTone(ci, c, 40.0, HudDraw.BTN_BG);
            HudDraw.Icon(ci, HudDraw.WeaponTex(Sniper), new Vector2(1100f, 650f), new Vector2(200f, 40f), Color.white);
            HudDraw.SlotRect(ci, new Rect(1000f, 40f, 180f, 60f), 12.0, new Color(HudDraw.SLOT_BG.r, HudDraw.SLOT_BG.g, HudDraw.SLOT_BG.b, 0.7f));
            HudDraw.Plate(ci, new Rect(400f, 200f, 480f, 40f));
            HudDraw.Slanted(ci, 100.0, 300.0, 50.0, 24.0, 8.0, HudDraw.YELLOW);
            HudDraw.CornerBrackets(ci, new Rect(100f, 100f, 200f, 120f), 14.0, HudDraw.GOLD);
            HudDraw.Band(ci, new Rect(10f, 20f, 300f, 30f), Color.clear, HudDraw.SHADOW);
            HudDraw.Vband(ci, new Rect(10f, 60f, 300f, 30f), HudDraw.PANEL_BG, Color.clear);
            HudDraw.CloseButton(ci, new Vector2(1240f, 40f), 28.0);
            HudDraw.CutPlate(ci, new Rect(480f, 8f, 320f, 43f), 10.0, HudDraw.PANEL_BG);
            HudDraw.Drop(ci, new Vector2(560f, 28f), 21.0, 1.0, HudDraw.BLUE, HudDraw.BLUE, 1.5);
            HudDraw.Drop(ci, new Vector2(540f, 28f), 21.0, 0.4, HudDraw.BLUE, Color.white, 1.5);
            HudDraw.Drop(ci, new Vector2(520f, 28f), 21.0, 0.0, HudDraw.BLUE, Color.white, 1.5);
            HudDraw.Text(ci, HudDraw.TimeText(125.4), new Vector2(640f, 30f), 30, Color.white, 1, 0, "light");
            HudDraw.Text(ci, "999 ms", new Vector2(100.5f, 50.25f), 15, Color.white, 1, 2);
            HudDraw.Text(ci, "x2", new Vector2(640f, 300f), 24, HudDraw.YELLOW, 1, 2, "heavy", HudDraw.SHADOW);
            HudDraw.Text(ci, "Eliminated", new Vector2(100f, 400f), 18, HudDraw.FEED_ELIM, 0, 3, "semi");
            HudDraw.TextParts(ci, Feed, new Vector2(640f, 100f), 18, 1, 2, "bold", 0.5);
            measured = HudDraw.TextWidth(ci, "FIRE", 20) + HudDraw.PartsWidth(ci, Feed, 18, "number")
                + HudDraw.TwoToneAlphas(0.44).y;
        }

        /// Per frame HudDraw allocates nothing (its point lists are reused; time_text and count_badge's digits come
        /// from caches that fill once per value), drawn on Canvas2D with the game's fonts.
        [Test]
        public void AHudFrameAllocatesNothing()
        {
            var c = new Canvas2D(fonts) { Size = new Vector2(1280f, 720f), PixelsPerPoint = 2.625f };
            c.Draw += HudFrame;
            c.Rebuild();
            int commands = c.Geometry.Commands.Count, texts = c.Geometry.Texts.Count;
            Assert.That(c.Errors, Is.EqualTo(0));
            Assert.That(texts, Is.EqualTo(3 * 2 + 1 + 2 + 2 + 2 + 3 * 2), "every text drawn, its outline first");
            QuietFrame.AllocatesNothing(c.Rebuild, "a frame of the HUD");
            Assert.That(c.Geometry.Commands.Count, Is.EqualTo(commands));
            Assert.That(c.Geometry.Texts.Count, Is.EqualTo(texts));
            Assert.That(measured, Is.GreaterThan(0.0));
        }
    }
}
