using System;
using System.Collections.Generic;
using UnityEngine;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// The wanted differences from the first game's look (Tools/ported_from/look.txt), in one place. The goldens under
    /// Goldens/UI and Goldens/Hud were written by the first game and stay as they are: a test that reads a colour or a cut corner from one asks
    /// here what became of it. The table knows the first game's colour tokens, the kit's own colours and the shades both kits make
    /// of them (hovered, pressed, disabled); a colour that is not in it is the same in both games.
    /// </summary>
    static class OurLook
    {
        const float EPS = 2e-5f;

        readonly struct Pair
        {
            public readonly Color His, Ours;
            public readonly bool Exact;         // with its alpha (else ours takes the golden's alpha)

            public Pair(Color his, Color ours, bool exact)
            {
                His = his;
                Ours = ours;
                Exact = exact;
            }
        }

        static readonly Pair[] Table = Make();

        static Pair[] Make()
        {
            // the lighter and darker shades the kit makes (UiKit.Button, DrawHero ...)
            float[] lighter = { 0.08f, 0.1f, 0.12f, 0.15f, 0.2f, 0.25f, 0.3f }, darker = { 0.06f, 0.08f, 0.1f, 0.12f, 0.16f, 0.2f, 0.25f, 0.3f, 0.35f, 0.4f };
            var t = new List<Pair>();
            // the kit's dark button first: the panels' colour at its own alpha
            var dark = new Color(0.067f, 0.059f, 0.071f, 0.88f);
            var card = UiColor.WithAlpha(Palette.Card, 0.92f);
            t.Add(new Pair(dark, card, true));
            t.Add(new Pair(UiColor.Lightened(dark, 0.08f), UiColor.Lightened(card, 0.08f), true));
            t.Add(new Pair(UiColor.Darkened(dark, 0.16f), UiColor.Darkened(card, 0.16f), true));
            t.Add(new Pair(UiColor.WithAlpha(UiColor.Darkened(dark, 0.35f), (float)(dark.a * 0.6)),
                UiColor.WithAlpha(UiColor.Darkened(card, 0.35f), (float)(card.a * 0.6)), true));
            void Token(Color his, Color ours)
            {
                t.Add(new Pair(his, ours, false));
                foreach (float k in lighter) t.Add(new Pair(UiColor.Lightened(his, k), UiColor.Lightened(ours, k), false));
                foreach (float k in darker) t.Add(new Pair(UiColor.Darkened(his, k), UiColor.Darkened(ours, k), false));
            }
            // ui.gd's tokens -> Palette (a teal plate gets less dark while it is held: ink has to read on it)
            t.Add(new Pair(UiColor.Darkened(new Color(0.976f, 0.749f, 0.024f), 0.16f), UiColor.Darkened(Palette.Accent, UiKit.TEAL_PRESSED), false));
            Token(new Color(0.976f, 0.749f, 0.024f), Palette.Accent);
            Token(new Color(0.737f, 0.51f, 0f), Palette.AccentEdge);
            Token(new Color(0.965f, 0.71f, 0f), Palette.Gold);
            Token(new Color(0.89f, 0.667f, 0.16f), Palette.Amber);
            Token(new Color(0.07f, 0.065f, 0.05f), Palette.Ink);
            Token(new Color(0.067f, 0.059f, 0.071f), Palette.Panel);
            Token(new Color(0.13f, 0.094f, 0.114f), Palette.Row);
            Token(new Color(0.847f, 0.847f, 0.847f), Palette.Light);
            Token(new Color(0.059f, 0.031f, 0.063f), Palette.TabDark);
            Token(new Color(0.122f, 0.094f, 0.125f), Palette.PageTop);
            Token(new Color(0.2f, 0.15f, 0.27f), Palette.PageBottom);
            Token(new Color(0.086f, 0.055f, 0.098f), Palette.ChatBg);
            Token(new Color(0.078f, 0.071f, 0.082f), Palette.Bubble);
            Token(new Color(1f, 0.71f, 0.13f), Palette.StatusOn);
            Token(new Color(0.97f, 0.97f, 0.96f), Palette.Text);
            Token(new Color(0.64f, 0.64f, 0.66f), Palette.TextDim);
            Token(new Color(0.95f, 0.3f, 0.24f), Palette.Bad);
            // the kit's own colours (UiKit.Button, UiKit.Controls, UiKit.Page)
            Token(new Color(0.8f, 0.22f, 0.17f), Palette.DangerFill);                             // a danger button
            Token(new Color(0.88f, 0.88f, 0.87f), Palette.Light);                                 // a stepper's buttons
            Token(new Color(0.16f, 0.15f, 0.17f), Palette.Card);                                  // "?" and X under the pointer
            Token(new Color(0.22f, 0.21f, 0.23f), UiColor.Lightened(Palette.Card, 0.1f));
            Token(new Color(0.05f, 0.045f, 0.055f), Palette.PageBottom);                          // a tooltip
            Token(new Color(0.05f, 0.04f, 0.055f), Palette.PageBottom);                           // the X
            Token(new Color(0.17f, 0.17f, 0.17f), Palette.Text);                                  // a popup's title
            Token(new Color(0.09f, 0.08f, 0.1f), Palette.PageBottom);                             // the tile of its X
            Token(new Color(0.18f, 0.17f, 0.16f), UiColor.Lightened(Palette.Card, 0.08f));
            Token(new Color(0.094f, 0.082f, 0.11f), Palette.PageTop);                             // a popup's body
            Token(new Color(0.05f, 0.05f, 0.05f), Palette.PageBottom);                            // the ground of a strip
            Token(new Color(0.114f, 0.1f, 0.075f), Palette.PageTop);                              // the band of a question in a match
            Token(new Color(0.06f, 0.05f, 0.065f), Palette.PageTop);                              // the line above the phone's keyboard
            // a full page is one ramp from PageTop to PageBottom: its two side corners are 0.4 and 0.6 of the way (DrawPageBg)
            foreach (float k in new[] { 0.4f, 0.6f })
                t.Add(new Pair(UiColor.Lerp(new Color(0.122f, 0.094f, 0.125f), new Color(0.2f, 0.15f, 0.27f), k),
                    UiColor.Lerp(Palette.PageTop, Palette.PageBottom, k), false));
            return t.ToArray();
        }

        /// <summary>What the first game's colour is in ours; a colour that is not in the table stays.</summary>
        public static Color Of(Color his)
        {
            foreach (var p in Table)
            {
                if (Mathf.Abs(his.r - p.His.r) > EPS || Mathf.Abs(his.g - p.His.g) > EPS || Mathf.Abs(his.b - p.His.b) > EPS) continue;
                if (p.Exact && Mathf.Abs(his.a - p.His.a) > EPS) continue;
                return p.Exact ? p.Ours : UiColor.WithAlpha(p.Ours, his.a);
            }
            return his;
        }

        /// <summary>The same for a colour that a thin line or small words are drawn in on dark: the accent there is its light
        /// tone.</summary>
        public static Color Word(Color his)
        {
            var ours = Of(his);
            return ours.r == Palette.Accent.r && ours.g == Palette.Accent.g && ours.b == Palette.Accent.b ? UiColor.WithAlpha(Palette.AccentLine, ours.a) : ours;
        }

        /// <summary>
        /// A golden document as the game's own look has it: every colour in it (a list of four numbers) as Of says, or as `more`
        /// says for the colours only one page has; every StyleBox's cut corners as the house cut (UiKit.Cut: one corner or the two
        /// opposite ones that were cut by default are the upper left one now); a row of choices as one plate; a big button's caption
        /// in the middle of its plate; a side tab and a disabled button in our look; a slider's number in the light tone; a marked word in our accent;
        /// the few sentences that say something else here (Said).
        /// Changes and returns `golden` (each test class loads its own copy).
        /// </summary>
        public static Dictionary<string, object> Of(Dictionary<string, object> golden, params (Color his, Color ours)[] more)
        {
            Walk(golden, more);
            return golden;
        }

        /// <summary>The match screen's colours (HudDraw) that are ours, by hud_draw.gd's names: his, and what the game's palette
        /// gives in its place.</summary>
        public static readonly Dictionary<string, (Color his, Color ours)> Hud = new Dictionary<string, (Color, Color)>(StringComparer.Ordinal)
        {
            { "FIRE_BG", (new Color(0.09f, 0.071f, 0.051f, 0.92f), UiColor.WithAlpha(Palette.PageBottom, 0.92f)) },
            // a round button's disc: the same grey, denser
            { "BTN_BG", (new Color(0.075f, 0.08f, 0.09f, 0.44f), new Color(0.075f, 0.08f, 0.09f, 0.68f)) },
            // what is on, chosen or worth a look
            { "ON_INK", (new Color(0.996f, 0.886f, 0.475f), Palette.AccentLine) },
            { "GOLD", (new Color(1f, 0.8f, 0.26f), Palette.AccentLine) },
            { "YELLOW", (new Color(1f, 0.82f, 0.22f), Palette.AccentLine) },
            // danger and warnings
            { "RED", (new Color(0.93f, 0.2f, 0.18f), Palette.Danger) },
            { "DMG_HEAD", (new Color(0.898f, 0.224f, 0.208f), Palette.Danger) },
            { "FEED_HEAD", (new Color(1f, 0.6f, 0.18f), Palette.Bad) },
            // plain words, numbers and the health line
            { "DMG_BODY", (new Color(0.93f, 0.86f, 0.36f), new Color32(0xFF, 0xCC, 0x33, 0xFF)) },
            { "FEED_ELIM", (new Color(0.85f, 0.78f, 0.32f), Palette.Gold) },
            { "HP_WHITE", (new Color(0.933f, 0.886f, 0.851f), new Color(0.949f, 0.965f, 0.961f)) },
            // the grounds over the match
            { "PANEL_BG", (new Color(0.035f, 0.04f, 0.05f, 0.9f), UiColor.WithAlpha(Palette.PageBottom, 0.92f)) },
            { "SLOT_BG", (new Color(0.035f, 0.04f, 0.05f), Palette.PageBottom) },
            { "CARD_BG", (new Color(0.11f, 0.12f, 0.14f, 0.92f), UiColor.WithAlpha(Palette.Card, 0.92f)) },
        };

        /// <summary>... and one that has no name there: a panel's X.</summary>
        static readonly (Color his, Color ours) CloseMark = (new Color(1f, 0.45f, 0.2f), Palette.Text);

        /// <summary>A golden document of the match screen with those colours in it (a colour's alpha stays the golden's): what a
        /// helper is given and what it draws alike. Changes and returns `golden`.</summary>
        public static Dictionary<string, object> OfHud(Dictionary<string, object> golden)
        {
            WalkHud(golden);
            return golden;
        }

        /// <summary>The round buttons of a golden picture (drawn with HudDraw.Button's own fill at full opacity) on today's darker
        /// disc: both layers of the first game's BTN_BG (HudDraw.TwoToneAlphas) become those of ours. Changes `golden`.</summary>
        public static void Discs(object golden)
        {
            if (golden is Dictionary<string, object> d)
                foreach (var v in d.Values) Discs(v);
            else if (golden is List<object> l)
            {
                (Color his, Color ours) = Hud["BTN_BG"];
                if (l.Count == 4 && l[0] is double r && l[1] is double g && l[2] is double b && l[3] is double a)
                {
                    if (Mathf.Abs((float)r - his.r) > EPS || Mathf.Abs((float)g - his.g) > EPS || Mathf.Abs((float)b - his.b) > EPS)
                        return;
                    Vector2 was = HudDraw.TwoToneAlphas(his.a), now = HudDraw.TwoToneAlphas(ours.a);
                    if (Mathf.Abs((float)a - was.x) < 0.002f) Set(l, UiColor.WithAlpha(ours, now.x));
                    else if (Mathf.Abs((float)a - was.y) < 0.002f) Set(l, UiColor.WithAlpha(ours, now.y));
                }
                else
                    foreach (var v in l) Discs(v);
            }
        }

        static void WalkHud(object o)
        {
            if (o is Dictionary<string, object> d)
                foreach (var v in d.Values) WalkHud(v);
            else if (o is List<object> l)
            {
                if (l.Count == 4 && l[0] is double r && l[1] is double g && l[2] is double b && l[3] is double a)
                {
                    bool Is(Color c) => Mathf.Abs((float)r - c.r) <= EPS && Mathf.Abs((float)g - c.g) <= EPS && Mathf.Abs((float)b - c.b) <= EPS;
                    if (Is(CloseMark.his)) Set(l, UiColor.WithAlpha(CloseMark.ours, (float)a));
                    else
                        foreach (var pair in Hud.Values)
                            if (Is(pair.his))
                            {
                                Set(l, UiColor.WithAlpha(pair.ours, (float)a));
                                break;
                            }
                    return;
                }
                foreach (var v in l) WalkHud(v);
            }
        }

        static void Walk(object o, (Color his, Color ours)[] more)
        {
            if (o is Dictionary<string, object> d)
            {
                if (d.TryGetValue("class", out var cls) && cls as string == "StyleBoxFlat") Cut(d);
                CloseTile(d);
                Disabled(d);
                List<object> kids = d.TryGetValue("children", out var ch) ? ch as List<object> : null;
                if (kids != null && kids.Count > 0)
                {
                    Caption(d, kids[0] as Dictionary<string, object>);
                    if (kids.Count == 2 && ClassOf(kids[1]) == "TextureRect") Wider(kids[0] as Dictionary<string, object>, kids[1] as Dictionary<string, object>);
                    if (kids.Count > 1 && CornersOf(kids[0]) == "tl" && CornersOf(kids[kids.Count - 1]) == "br") Straight(kids[kids.Count - 1]);
                }
                foreach (string key in new List<string>(d.Keys))
                {
                    if (d[key] is string text) d[key] = Marked(text);
                    else Walk(d[key], more);
                    string said = Words(key);
                    if (said == key) continue;
                    object value = d[key];
                    d.Remove(key);
                    d[said] = value;
                }
                if (kids != null)
                    for (int i = 1; i < kids.Count; i++)
                        if (ClassOf(kids[i - 1]) == "HSlider" && ClassOf(kids[i]) == "Label")
                            Put(kids[i], "props/theme_override_colors:font_color", Palette.AccentLine);     // a slider's number: small, on dark
                SideTab(d);
                return;
            }
            if (!(o is List<object> l)) return;
            if (l.Count == 4 && l[0] is double r && l[1] is double g && l[2] is double b && l[3] is double a)
            {
                var his = new Color((float)r, (float)g, (float)b, (float)a);
                foreach (var pair in more)
                    if (Mathf.Abs(his.r - pair.his.r) <= EPS && Mathf.Abs(his.g - pair.his.g) <= EPS && Mathf.Abs(his.b - pair.his.b) <= EPS)
                    {
                        Set(l, UiColor.WithAlpha(pair.ours, his.a));
                        return;
                    }
                var ours = Of(his);
                if (!ours.Equals(his)) Set(l, ours);        // (four numbers of another kind stay the golden's to the last digit)
                return;
            }
            for (int i = 0; i < l.Count; i++)
                if (l[i] is string text) l[i] = Marked(text);
                else Walk(l[i], more);
        }

        static string ClassOf(object node) =>
            node is Dictionary<string, object> d && d.TryGetValue("class", out var c) ? c as string : null;

        /// <summary>The sentences that say something else here (Tools/ported_from/look.txt, WORDS AND SIGNS): his, and ours.</summary>
        static readonly Dictionary<string, string> Said = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Tap it, then FIRE: frozen-foam cover that soaks 600 damage for 45 seconds."] =
                "One tap puts a wall of sand bags in front of you: it takes 600 damage and stands for 45 seconds.",
            ["Hold the big button to shoot; keep holding and drag to aim while firing."] =
                "Red crosshair: press FIRE. Flick up while firing for one headshot.",

            // friends who play together are a TEAM on every page (Tools/ported_from/growth.txt)
            ["A DUEL IS FOR A GROUP OF TWO"] = "DUEL IS FOR TWO",
            ["SOLO PLAYS WITHOUT A GROUP"] = "LEAVE TEAM FOR SOLO",
            ["SOLO: a random player. DUEL: 1 VS 1 with the friend in your group. DUO and SQUAD: your group against real players. Pick one on the mode card's team icon."] =
                "SOLO: a random player. DUEL: 1 VS 1 with the friend in your team. DUO and SQUAD: your team against real players. Pick one on the mode card's team icon.",

            // the closing zone is a flood here (Tools/ported_from/flood_ring.txt)
            ["THE CLOSING ZONE"] = "THE FLOOD",
            ["Where the round is fought"] = "Dry ground is safe, water hurts",
            ["The first 20 seconds the zone covers the hall; then it closes until the clock runs out. Stay inside."] =
                "The first 20 seconds the hall is dry; then the flood closes in until the clock runs out. Stay on dry ground.",
            ["THE FIRST 20 SECONDS THE ZONE COVERS THE HALL; THEN IT CLOSES UNTIL THE CLOCK RUNS OUT. STAY INSIDE."] =
                "THE FIRST 20 SECONDS THE HALL IS DRY; THEN THE FLOOD CLOSES IN UNTIL THE CLOCK RUNS OUT. STAY ON DRY GROUND.",
            ["Win the duel before the zone closes in."] = "Win the duel before the flood closes in.",
            ["NO ZONE"] = "NO FLOOD",
            ["RULES: FIRST TO 4  ·  GUN: M4A1  ·  NO WALLS OR FRAGS  ·  NO ZONE"] = "RULES: FIRST TO 4  ·  GUN: M4A1  ·  NO WALLS OR FRAGS  ·  NO FLOOD",
            ["SAFE ZONE"] = "THE FLOOD",
            ["A round has two stages on the clock: 20 s with the zone over the whole hall, then 90 s (SQUAD 120 s) while it closes to a spot. Outside it you lose HP; at time-out more HP wins."] =
                "A round has two stages on the clock: the first 20 s the hall is dry, then the flood closes in for 90 s (SQUAD 120 s). Stay on dry ground: in the water you lose HP; at time-out more HP wins.",
            ["TWO STAGES, ONE ZONE"] = "TWO STAGES, ONE FLOOD",
            ["TWO STAGES, ONE ZONE   3 / 4"] = "TWO STAGES, ONE FLOOD   3 / 4",
            ["A round runs 20 s, then 90 s more (2 minutes in SQUAD) while the safe zone closes in. Outside it you lose HP, faster the longer you stay; at time-out the higher HP wins."] =
                "A round runs 20 s, then 90 s more (2 minutes in SQUAD) while the flood closes in. Stay on dry ground: in the water you lose HP, faster the longer you stay; at time-out the higher HP wins.",
        };

        /// <summary>A text in our words: Said's, and the target dummy's page, whose rounds are filled in, has no flood.</summary>
        public static string Words(string text) =>
            Said.TryGetValue(text, out var ours) ? ours : text.Replace("no zone, no clock", "no flood, no clock", StringComparison.Ordinal);

        /// <summary>A text in our words, its words marked in our accent ("[color=#...]").</summary>
        static string Marked(string text) =>
            Words(text).Replace("[color=#f9bf06]", "[color=#" + ColorUtility.ToHtmlStringRGB(Palette.Accent).ToLowerInvariant() + "]", StringComparison.Ordinal);

        /// <summary>A tab at a page's side (a Button with the meta "on"): the open one is a teal plate on its darker foot with a word in
        /// ink, the others are quieter boxes without an edge (UiKit.StyleSideTab); each has its own box under the finger.</summary>
        static void SideTab(Dictionary<string, object> d)
        {
            if (!d.TryGetValue("meta", out var m) || !(m is Dictionary<string, object> meta) || !meta.TryGetValue("on", out var on)) return;
            bool open = (bool)on;
            foreach (string state in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color" })
                Put(d, "props/theme_override_colors:" + state, open ? Palette.Ink : UiColor.WithAlpha(Palette.Text, UiKit.TAB_WORD));
            var props = (Dictionary<string, object>)d["props"];
            if (props.TryGetValue("theme_override_fonts/font", out var letters))
                ((Dictionary<string, object>)letters)["kind"] = UiKit.TAB_FONT;        // (the one letter of a page's title and its tabs)
            void Box(string state, Color bg)
            {
                var box = (Dictionary<string, object>)props["theme_override_styles/" + state];
                Put(box, "bg_color", bg);
                foreach (string side in new[] { "left", "top", "right", "bottom" }) box.Remove("border_width_" + side);
                box.Remove("border_color");
                if (!open) return;
                box["border_width_bottom"] = 3.0;
                box["border_color"] = Four(Palette.AccentEdge);
            }
            foreach (string state in new[] { "normal", "disabled" }) Box(state, open ? Palette.Accent : UiColor.WithAlpha(Palette.TabDark, UiKit.TAB_OFF));
            foreach (string state in new[] { "pressed", "hover_pressed" })
                Box(state, open ? UiColor.Darkened(Palette.Accent, UiKit.TEAL_PRESSED) : UiColor.WithAlpha(Palette.Card, UiKit.TAB_HELD));
            Box("hover", open ? UiColor.Lightened(Palette.Accent, 0.08f) : UiColor.WithAlpha(Palette.Card, 0.7f));
        }

        /// <summary>One of the kit's buttons (its word at 45 % while it is disabled): ours has one quiet plate with a thin edge and one
        /// quiet word for every kind (UiKit.Button).</summary>
        static void Disabled(Dictionary<string, object> d)
        {
            const string WORD = "theme_override_colors/font_disabled_color", BOX = "theme_override_styles/disabled";
            if (!d.TryGetValue(WORD, out var w) || !(w is List<object> word) || Mathf.Abs((float)(double)word[3] - 0.45f) > 1e-4f) return;
            if (!d.TryGetValue(BOX, out var b) || !(b is Dictionary<string, object> box) || box["class"] as string != "StyleBoxFlat") return;
            Set(word, Palette.TextDim);
            d["theme_override_colors/icon_disabled_color"] = Four(Palette.TextDim);
            box["bg_color"] = Four(Palette.Off);
            foreach (string side in new[] { "left", "top", "right", "bottom" }) box["border_width_" + side] = 1.0;
            box["border_color"] = Four(UiColor.WithAlpha(Palette.Text, UiKit.OFF_EDGE));
        }

        /// <summary>A button whose glyph and caption stand in its middle as one: our caps keep more room between their letters
        /// (UiFonts.CAPS_SPACING, his 0.5 / 64 em), so both start half of that further left (to a quarter of a pixel).</summary>
        static void Wider(Dictionary<string, object> caption, Dictionary<string, object> glyph)
        {
            var props = caption?["props"] as Dictionary<string, object>;
            if (props == null || !props.TryGetValue("theme_override_fonts/font", out var f) || (f as Dictionary<string, object>)?["kind"] as string != "heavy") return;
            double more = ((string)props["text"]).Length * (UiFonts.CAPS_SPACING - 0.5 * 100.0 / 64.0) / 100.0 * System.Convert.ToDouble(props["theme_override_font_sizes/font_size"]);
            double left = System.Math.Round(more * 0.5 * 4.0) / 4.0;
            props["offset_left"] = System.Convert.ToDouble(props["offset_left"]) - left;
            var at = (Dictionary<string, object>)glyph["props"];
            foreach (string side in new[] { "offset_left", "offset_right" }) at[side] = System.Convert.ToDouble(at[side]) - left;
        }

        static List<object> Four(Color c)
        {
            var l = new List<object> { 0.0, 0.0, 0.0, 0.0 };
            Set(l, c);
            return l;
        }

        /// <summary>The first game's big button kept room for arrows at the right of its caption; ours has water at its foot: the
        /// caption stands in the middle of the plate above it (UiKit.HeroButton).</summary>
        static void Caption(Dictionary<string, object> button, Dictionary<string, object> first)
        {
            if (first == null || !first.TryGetValue("name", out var name) || name as string != "Caption") return;
            var props = (Dictionary<string, object>)first["props"];
            if (!props.Remove("offset_right")) return;
            var size = (List<object>)((Dictionary<string, object>)button["props"])["custom_minimum_size"];
            props["offset_bottom"] = -(double)size[1] * UiKit.HERO_WATER * 0.5;
        }

        /// <summary>Which corners of a golden button's normal plate are cut ("" none, "?" no such plate).</summary>
        static string CornersOf(object node)
        {
            if (!(node is Dictionary<string, object> d) || !d.TryGetValue("props", out var p) || !(p is Dictionary<string, object> props)
                || !props.TryGetValue("theme_override_styles/normal", out var s) || !(s is Dictionary<string, object> box)
                || !box.TryGetValue("corner_detail", out var detail) || !(detail is double n) || n != 1.0) return "?";
            string cut = "";
            foreach (string key in new[] { TL, TR, BR, BL })
                if (box.TryGetValue(key, out var v) && (double)v > 0.0) cut += key == TL ? "tl" : key == TR ? "tr" : key == BR ? "br" : "bl";
            return cut;
        }

        /// <summary>Golden draw calls ({"op": "draw_..."}) with each run of stripes (ui.gd draw_hazard: many small polygons of one
        /// colour in one narrow strip) as a single call {"op": "wave"}: the strip's rect and the line's colour. Where a page asks
        /// for the striped strip it gets our wave line (UiKit.DrawHazard).</summary>
        public static List<object> Waves(List<object> calls)
        {
            var result = new List<object>();
            for (int i = 0; i < calls.Count;)
            {
                int end = i;
                float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
                Color color = default;
                while (end < calls.Count && calls[end] is Dictionary<string, object> c && c["op"] as string == "draw_colored_polygon")
                {
                    var own = CanvasGolden.C(c["color"]);
                    if (end > i && own != color) break;
                    color = own;
                    foreach (var p in CanvasGolden.Vs(c["points"]))
                    {
                        x0 = Mathf.Min(x0, p.x);
                        y0 = Mathf.Min(y0, p.y);
                        x1 = Mathf.Max(x1, p.x);
                        y1 = Mathf.Max(y1, p.y);
                    }
                    end++;
                }
                if (end - i >= 6 && Mathf.Min(x1 - x0, y1 - y0) <= 12f)
                {
                    var word = Word(color);
                    result.Add(new Dictionary<string, object>
                    {
                        ["op"] = "wave",
                        ["rect"] = new List<object> { (double)x0, (double)y0, (double)(x1 - x0), (double)(y1 - y0) },
                        ["color"] = new List<object> { (double)word.r, (double)word.g, (double)word.b, (double)word.a },
                    });
                    i = end;
                    continue;
                }
                result.Add(calls[i++]);
            }
            return result;
        }

        /// <summary>Why a recorded call is not the wave line `golden` (Waves) asks for, or null when it is: one line in the strip's
        /// colour, from end to end of the strip and inside it.</summary>
        public static string WaveMismatch(CanvasCall call, Dictionary<string, object> golden)
        {
            if (!string.Equals(call.Op, "draw_polyline", StringComparison.Ordinal)) return "a " + call.Op + ", no wave line";
            var r = CanvasGolden.R(golden["rect"]);
            var pts = (Vector2[])call["points"];
            var want = CanvasGolden.C(golden["color"]);
            var got = (Color)call["color"];
            if (Mathf.Abs(want.r - got.r) > 1e-4f || Mathf.Abs(want.g - got.g) > 1e-4f || Mathf.Abs(want.b - got.b) > 1e-4f || Mathf.Abs(want.a - got.a) > 1e-4f)
                return "the wave line is " + got + ", not " + want;
            bool upright = r.height > r.width;
            float from = upright ? pts[0].y - r.y : pts[0].x - r.x, to = upright ? r.yMax - pts[pts.Length - 1].y : r.xMax - pts[pts.Length - 1].x;
            if (Mathf.Abs(from) > 0.01f || Mathf.Abs(to) > 0.01f) return "the wave line does not go from end to end of " + r;
            foreach (var p in pts)
                if (p.x < r.x - 0.01f || p.x > r.xMax + 0.01f || p.y < r.y - 0.01f || p.y > r.yMax + 0.01f) return "the wave line leaves " + r + " at " + p;
            return null;
        }

        /// <summary>The coins in a golden's draw calls in marigold: a coin is drawn from its dark edge up, and what follows that edge in
        /// the accent (its disc, its ring, its mark) is the coin's. Changes and returns `golden`, which Of has been through.</summary>
        public static Dictionary<string, object> Coins(Dictionary<string, object> golden)
        {
            WalkCoins(golden);
            return golden;
        }

        static readonly Color COIN_DARK = new Color(0.45f, 0.28f, 0f);

        static void WalkCoins(object o)
        {
            if (o is Dictionary<string, object> d)
                foreach (var v in d.Values) WalkCoins(v);
            if (!(o is List<object> l)) return;
            bool coin = false;
            foreach (var v in l)
            {
                if (!(v is Dictionary<string, object> call) || !call.ContainsKey("op") || !call.TryGetValue("color", out var col))
                {
                    coin = false;
                    WalkCoins(v);
                    continue;
                }
                var c = CanvasGolden.C(col);
                bool Is(Color kit) => Mathf.Abs(c.r - kit.r) + Mathf.Abs(c.g - kit.g) + Mathf.Abs(c.b - kit.b) < 3f * EPS;
                bool disc = Is(Palette.Accent), rim = Is(Palette.AccentEdge);
                if (coin && (disc || rim)) Set((List<object>)col, UiColor.WithAlpha(disc ? Palette.Gold : Palette.GoldEdge, c.a));
                else coin = call["op"] as string == "draw_circle" && Is(COIN_DARK);
            }
        }

        static void Set(List<object> l, Color c)
        {
            l[0] = (double)c.r;
            l[1] = (double)c.g;
            l[2] = (double)c.b;
            l[3] = (double)c.a;
        }

        const string TL = "corner_radius_top_left", TR = "corner_radius_top_right", BR = "corner_radius_bottom_right", BL = "corner_radius_bottom_left";

        /// <summary>Golden draw calls of a page that draws its plate itself (a polygon and the line round it), with the plate's cut
        /// where ours has it: a plate cut at its lower right only is cut at its upper left (UiKit.Cut). Changes and returns
        /// `calls`.</summary>
        public static List<object> Plates(List<object> calls)
        {
            foreach (var o in calls)
            {
                var c = (Dictionary<string, object>)o;
                if (c["op"] as string != "draw_colored_polygon" && c["op"] as string != "draw_polyline") continue;
                var pts = (List<object>)c["points"];
                Vector2[] p = CanvasGolden.Vs(pts).ToArray();
                bool line = p.Length == 6 && p[5] == p[0];
                if (p.Length != 5 && !line) continue;
                float cut = p[1].x - p[3].x;                            // (tl, tr, the cut's two points, bl)
                if (cut <= 0f || p[0].y != p[1].y || p[1].x != p[2].x || p[3].y - p[2].y != cut || p[4] != new Vector2(p[0].x, p[3].y)) continue;
                var ours = new[] { new Vector2(p[0].x, p[0].y + cut), new Vector2(p[0].x + cut, p[0].y), p[1], new Vector2(p[1].x, p[3].y), p[4] };
                for (int i = 0; i < pts.Count; i++)
                {
                    var xy = (List<object>)pts[i];
                    xy[0] = (double)ours[i % 5].x;
                    xy[1] = (double)ours[i % 5].y;
                }
            }
            return calls;
        }

        static void Cut(Dictionary<string, object> box)
        {
            if (!box.TryGetValue("corner_detail", out var detail) || (double)detail != 1.0) return;     // (a round corner is no cut)
            double Of(string key) => box.TryGetValue(key, out var v) ? (double)v : 0.0;
            double cut = Of(BR);
            if (cut <= 0.0 || Of(TR) > 0.0 || Of(BL) > 0.0) return;
            box[TL] = cut;
            box.Remove(BR);
        }

        /// <summary>A page's X (UiKit.CloseButton), known by the colour of its plate: a square tile there, one with the house cut
        /// here.</summary>
        static void CloseTile(Dictionary<string, object> node)
        {
            if (!node.TryGetValue("props", out var p) || !(p is Dictionary<string, object> props)
                || !props.TryGetValue("theme_override_styles/normal", out var s) || !(s is Dictionary<string, object> box)
                || !box.TryGetValue("bg_color", out var bg)) return;
            Color his = CanvasGolden.C(bg);
            if (Mathf.Abs(his.r - 0.05f) <= EPS && Mathf.Abs(his.g - 0.04f) <= EPS && Mathf.Abs(his.b - 0.055f) <= EPS && Mathf.Abs(his.a - 0.82f) <= EPS)
                CutTo(props, 10.0);
        }

        /// <summary>Every box of a golden node with the house cut of `px` (it was a square one).</summary>
        public static void CutTo(object node, double px)
        {
            if (node is Dictionary<string, object> d)
            {
                if (d.TryGetValue("class", out var cls) && cls as string == "StyleBoxFlat")
                {
                    d["corner_detail"] = 1.0;
                    d[TL] = px;
                }
                foreach (var v in new List<object>(d.Values)) CutTo(v, px);
            }
            else if (node is List<object> l)
                foreach (var v in l) CutTo(v, px);
        }

        /// <summary>Every box of a golden node with no cut corner at all (a plate that stands to the right of another).</summary>
        public static void Straight(object node)
        {
            if (node is Dictionary<string, object> d)
            {
                if (d.TryGetValue("class", out var cls) && cls as string == "StyleBoxFlat")
                    foreach (string key in new[] { TL, TR, BR, BL }) d.Remove(key);
                foreach (var v in d.Values) Straight(v);
            }
            else if (node is List<object> l)
                foreach (var v in l) Straight(v);
        }

        /// <summary>The value at `path` ("children/1/props/...") in a golden document, a colour, becomes `ours`: for the few
        /// places where a part has another role in our look.</summary>
        public static void Put(object node, string path, Color ours)
        {
            object at = node;
            foreach (string step in path.Split('/'))
                at = at is List<object> l ? l[int.Parse(step, System.Globalization.CultureInfo.InvariantCulture)] : ((Dictionary<string, object>)at)[Slash(step)];
            Set((List<object>)at, ours);
        }

        // (a property's own name holds a slash: "theme_override_colors:font_color" in a path)
        static string Slash(string step) => step.Replace(':', '/');
    }
}
