using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// UiKit part 1 (scripts/ui.gd, pin 19eeff1) against Goldens/UI/ui_kit.json: the constants, and each kit call
    /// as Godot 4.7.2 builds it ("kit": every stored property that differs from the class default, theme
    /// overrides included; the StyleBoxes; the children; the sound a tap plays).
    /// </summary>
    public class UiKitTests
    {
        UiFonts fonts;
        FakeAudio audio;
        FakeClock clock;

        [SetUp]
        public void RegisterTheServices()
        {
            Services.Reset();
            fonts = new UiFonts();
            audio = new FakeAudio();
            clock = new FakeClock { Ms = 1000 };
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(audio);
            Services.Register<IClock>(clock);
        }

        [TearDown]
        public void DropTheServices()
        {
            Services.Reset();
            fonts.Dispose();
        }

        static Dictionary<string, object> kitGolden;

        static Dictionary<string, object> Kit(string call)
        {
            kitGolden ??= Golden.Load("ui_kit.json");
            var kit = Golden.Obj(kitGolden["kit"]);
            Assert.That(kit.ContainsKey(call), Is.True, "ui_kit.json has no kit call " + call);
            return Golden.Obj(kit[call]);
        }

        static Dictionary<string, object> Constants()
        {
            kitGolden ??= Golden.Load("ui_kit.json");
            return Golden.Obj(kitGolden["constants"]);
        }

        // ------------------------------------------------------------------ comparing with Godot's values

        const float EPS = 1e-6f;

        static Color GodotColor(object o)
        {
            var c = Golden.List(o);
            return new Color(Golden.F(c[0]), Golden.F(c[1]), Golden.F(c[2]), Golden.F(c[3]));
        }

        static void AssertColor(Color actual, object golden, string what)
        {
            var g = GodotColor(golden);
            Assert.That(actual.r, Is.EqualTo(g.r).Within(EPS), what + " r");
            Assert.That(actual.g, Is.EqualTo(g.g).Within(EPS), what + " g");
            Assert.That(actual.b, Is.EqualTo(g.b).Within(EPS), what + " b");
            Assert.That(actual.a, Is.EqualTo(g.a).Within(EPS), what + " a");
        }

        static void AssertColor(Color actual, Color expected, string what)
        {
            Assert.That(actual.r, Is.EqualTo(expected.r).Within(EPS), what + " r");
            Assert.That(actual.g, Is.EqualTo(expected.g).Within(EPS), what + " g");
            Assert.That(actual.b, Is.EqualTo(expected.b).Within(EPS), what + " b");
            Assert.That(actual.a, Is.EqualTo(expected.a).Within(EPS), what + " a");
        }

        static readonly string[] BOX_PROPS =
        {
            "class", "bg_color", "border_color", "border_width_left", "border_width_top", "border_width_right",
            "border_width_bottom", "corner_radius_top_left", "corner_radius_top_right", "corner_radius_bottom_right",
            "corner_radius_bottom_left", "corner_detail", "content_margin_left", "content_margin_top",
            "content_margin_right", "content_margin_bottom", "skew", "anti_aliasing", "draw_center", "border_blend",
        };

        /// <summary>A StyleBox as Godot built it: each property the golden lists, Godot's default for the rest.</summary>
        static void AssertStyleBox(StyleBox box, Dictionary<string, object> g, string what)
        {
            foreach (var key in g.Keys)
                Assert.That(Array.IndexOf(BOX_PROPS, key) >= 0, Is.True, what + ": Godot set " + key + ", which the port does not have");
            if ((string)g["class"] == "StyleBoxEmpty")
            {
                Assert.That(box, Is.InstanceOf<StyleBoxEmpty>(), what);
                return;
            }
            Assert.That((string)g["class"], Is.EqualTo("StyleBoxFlat"), what);
            Assert.That(box, Is.InstanceOf<StyleBoxFlat>(), what);
            var s = (StyleBoxFlat)box;
            AssertColor(s.BgColor, g.TryGetValue("bg_color", out var bg) ? GodotColor(bg) : StyleBoxFlat.DEFAULT_BG_COLOR, what + " bg_color");
            AssertColor(s.BorderColor, g.TryGetValue("border_color", out var bc) ? GodotColor(bc) : StyleBoxFlat.DEFAULT_BORDER_COLOR, what + " border_color");
            int Int(string key, int def) => g.TryGetValue(key, out var v) ? Golden.I(v) : def;
            float Num(string key, float def) => g.TryGetValue(key, out var v) ? Golden.F(v) : def;
            Assert.That(s.BorderWidthLeft, Is.EqualTo(Int("border_width_left", 0)), what + " border_width_left");
            Assert.That(s.BorderWidthTop, Is.EqualTo(Int("border_width_top", 0)), what + " border_width_top");
            Assert.That(s.BorderWidthRight, Is.EqualTo(Int("border_width_right", 0)), what + " border_width_right");
            Assert.That(s.BorderWidthBottom, Is.EqualTo(Int("border_width_bottom", 0)), what + " border_width_bottom");
            Assert.That(s.CornerRadiusTopLeft, Is.EqualTo(Int("corner_radius_top_left", 0)), what + " corner_radius_top_left");
            Assert.That(s.CornerRadiusTopRight, Is.EqualTo(Int("corner_radius_top_right", 0)), what + " corner_radius_top_right");
            Assert.That(s.CornerRadiusBottomRight, Is.EqualTo(Int("corner_radius_bottom_right", 0)), what + " corner_radius_bottom_right");
            Assert.That(s.CornerRadiusBottomLeft, Is.EqualTo(Int("corner_radius_bottom_left", 0)), what + " corner_radius_bottom_left");
            Assert.That(s.CornerDetail, Is.EqualTo(Int("corner_detail", StyleBoxFlat.DEFAULT_CORNER_DETAIL)), what + " corner_detail");
            Assert.That(s.ContentMarginLeft, Is.EqualTo(Num("content_margin_left", -1f)).Within(EPS), what + " content_margin_left");
            Assert.That(s.ContentMarginTop, Is.EqualTo(Num("content_margin_top", -1f)).Within(EPS), what + " content_margin_top");
            Assert.That(s.ContentMarginRight, Is.EqualTo(Num("content_margin_right", -1f)).Within(EPS), what + " content_margin_right");
            Assert.That(s.ContentMarginBottom, Is.EqualTo(Num("content_margin_bottom", -1f)).Within(EPS), what + " content_margin_bottom");
            var skew = g.TryGetValue("skew", out var sk) ? new Vector2(Golden.F(Golden.List(sk)[0]), Golden.F(Golden.List(sk)[1])) : Vector2.zero;
            Assert.That(s.Skew.x, Is.EqualTo(skew.x).Within(EPS), what + " skew");
            Assert.That(s.Skew.y, Is.EqualTo(skew.y).Within(EPS), what + " skew");
            Assert.That(s.AntiAliasing, Is.EqualTo(!g.ContainsKey("anti_aliasing") || (bool)g["anti_aliasing"]), what + " anti_aliasing");
            Assert.That(s.DrawCenter, Is.EqualTo(!g.ContainsKey("draw_center") || (bool)g["draw_center"]), what + " draw_center");
            Assert.That(s.BorderBlend, Is.EqualTo(g.ContainsKey("border_blend") && (bool)g["border_blend"]), what + " border_blend");
        }

        /// <summary>The font kind ui.gd gave a text element: its font asset and the style of a derived kind.</summary>
        void AssertFont(VisualElement e, object golden, string what)
        {
            string kind = (string)Golden.Obj(golden)["kind"];
            Assert.That(e.style.unityFontDefinition.value.fontAsset, Is.SameAs(fonts.FontAsset(kind)), what + ": font of kind " + kind);
            Assert.That(e.style.unityFontStyleAndWeight.value, Is.EqualTo(fonts.Style(kind)), what + ": style of kind " + kind);
        }

        static void AssertLength(StyleLength l, float px, string what)
        {
            Assert.That(l.keyword, Is.EqualTo(StyleKeyword.Undefined), what + " is set");
            Assert.That(l.value.unit, Is.EqualTo(LengthUnit.Pixel), what + " in px");
            Assert.That(l.value.value, Is.EqualTo(px).Within(EPS), what);
        }

        /// <summary>A Label as Godot built it (its stored properties and theme overrides).</summary>
        void AssertLabel(VisualElement e, Dictionary<string, object> g, string what)
        {
            Assert.That((string)g["class"], Is.EqualTo("Label"), what);
            Assert.That(e, Is.InstanceOf<Label>(), what);
            var l = (Label)e;
            if (g.TryGetValue("name", out var nm)) Assert.That(l.name, Is.EqualTo((string)nm), what + " name");
            Assert.That(l.pickingMode, Is.EqualTo(PickingMode.Ignore), what + ": a Label lets touches through (mouse_filter IGNORE)");
            Assert.That(l.enableRichText, Is.False, what + ": the text is shown as it is");
            var props = Golden.Obj(g["props"]);
            bool fullRect = false;
            foreach (var pair in props)
            {
                string at = what + " " + pair.Key;
                switch (pair.Key)
                {
                    case "text": Assert.That(l.text, Is.EqualTo((string)pair.Value), at); break;
                    case "theme_override_colors/font_color": AssertColor(l.style.color.value, pair.Value, at); break;
                    case "theme_override_font_sizes/font_size": Assert.That(l.style.fontSize.value.value, Is.EqualTo(Golden.F(pair.Value)), at); break;
                    case "theme_override_fonts/font": AssertFont(l, pair.Value, at); break;
                    case "theme_override_colors/font_outline_color": AssertColor(l.style.unityTextOutlineColor.value, pair.Value, at); break;
                    case "theme_override_constants/outline_size": Assert.That(l.style.unityTextOutlineWidth.value, Is.EqualTo(Golden.F(pair.Value)), at); break;
                    case "theme_override_colors/font_shadow_color": AssertColor(l.style.textShadow.value.color, pair.Value, at); break;
                    case "theme_override_constants/shadow_offset_x": Assert.That(l.style.textShadow.value.offset.x, Is.EqualTo(Golden.F(pair.Value)), at); break;
                    case "theme_override_constants/shadow_offset_y": Assert.That(l.style.textShadow.value.offset.y, Is.EqualTo(Golden.F(pair.Value)), at); break;
                    case "horizontal_alignment":
                    case "vertical_alignment":
                        Assert.That((string)pair.Value, Is.EqualTo("Center"), at);
                        Assert.That(l.style.unityTextAlign.value, Is.EqualTo(TextAnchor.MiddleCenter), at);
                        break;
                    case "anchor_right":
                    case "anchor_bottom":
                        Assert.That(Golden.F(pair.Value), Is.EqualTo(1f), at);
                        fullRect = true;
                        break;
                    case "offset_right": AssertLength(l.style.right, -Golden.F(pair.Value), at); break;
                    default: Assert.Fail(at + ": Godot set it, the port does not check it"); break;
                }
            }
            if (fullRect)
            {
                Assert.That(l.style.position.value, Is.EqualTo(Position.Absolute), what + " full rect");
                AssertLength(l.style.left, 0f, what + " left");
                AssertLength(l.style.top, 0f, what + " top");
                AssertLength(l.style.bottom, 0f, what + " bottom");
                if (!props.ContainsKey("offset_right")) AssertLength(l.style.right, 0f, what + " right");
            }
        }

        /// <summary>A Button as Godot built it: properties, theme overrides (and nothing else overridden), meta,
        /// children and the sound of a tap.</summary>
        void AssertButton(UiButton b, Dictionary<string, object> g, string what)
        {
            Assert.That((string)g["class"], Is.EqualTo("Button"), what);
            var props = Golden.Obj(g["props"]);
            int colours = 0, boxes = 0;
            foreach (var pair in props)
            {
                string at = what + " " + pair.Key;
                const string COLORS = "theme_override_colors/", STYLES = "theme_override_styles/";
                if (pair.Key.StartsWith(COLORS, StringComparison.Ordinal))
                {
                    string name = pair.Key.Substring(COLORS.Length);
                    Assert.That(b.HasThemeColorOverride(name), Is.True, at);
                    AssertColor(b.GetThemeColorOverride(name), pair.Value, at);
                    colours++;
                    continue;
                }
                if (pair.Key.StartsWith(STYLES, StringComparison.Ordinal))
                {
                    AssertStyleBox(b.GetThemeStyleboxOverride(pair.Key.Substring(STYLES.Length)), Golden.Obj(pair.Value), at);
                    boxes++;
                    continue;
                }
                switch (pair.Key)
                {
                    case "text": Assert.That(b.text, Is.EqualTo((string)pair.Value), at); break;
                    case "focus_mode":
                        Assert.That((string)pair.Value, Is.EqualTo("None"), at);
                        Assert.That(b.focusable, Is.False, at);
                        break;
                    case "custom_minimum_size":
                        var ms = Golden.List(pair.Value);
                        Assert.That(b.CustomMinimumSize, Is.EqualTo(new Vector2(Golden.F(ms[0]), Golden.F(ms[1]))), at);
                        AssertLength(b.style.minWidth, Golden.F(ms[0]), at + " x");
                        AssertLength(b.style.minHeight, Golden.F(ms[1]), at + " y");
                        break;
                    case "theme_override_font_sizes/font_size": Assert.That(b.style.fontSize.value.value, Is.EqualTo(Golden.F(pair.Value)), at); break;
                    case "theme_override_fonts/font":
                        AssertFont(b, pair.Value, at);
                        Assert.That(b.FontKind, Is.EqualTo((string)Golden.Obj(pair.Value)["kind"]), at);
                        break;
                    default: Assert.Fail(at + ": Godot set it, the port does not check it"); break;
                }
            }
            Assert.That(b.ColorOverrides.Count, Is.EqualTo(colours), what + ": the colour overrides Godot has, no more");
            Assert.That(b.StyleboxOverrides.Count, Is.EqualTo(boxes), what + ": the StyleBox overrides Godot has, no more");
            if (!props.ContainsKey("text")) Assert.That(b.text, Is.EqualTo(""), what + " text");
            if (!props.ContainsKey("theme_override_fonts/font")) Assert.That(b.FontKind, Is.Null, what + " font");
            Assert.That(b.enableRichText, Is.False, what + ": the text is shown as it is");
            // meta
            if (g.TryGetValue("meta", out var meta)) Assert.That(b.HeroStyle, Is.EqualTo((string)Golden.Obj(meta)["style"]), what + " meta style");
            else Assert.That(b.HeroStyle, Is.Null, what + " meta");
            // children
            var kids = g.TryGetValue("children", out var k) ? Golden.List(k) : new List<object>();
            Assert.That(b.childCount, Is.EqualTo(kids.Count), what + " children");
            for (int i = 0; i < kids.Count; i++) AssertLabel(b[i], Golden.Obj(kids[i]), what + " child " + i);
            // a tap
            audio.Played.Clear();
            b.EmitPressed();
            var sound = Golden.List(g["tap_sound"]);
            Assert.That(audio.Played.Count, Is.EqualTo(1), what + ": a tap plays one sound");
            Assert.That(audio.Played[0].name, Is.EqualTo((string)sound[0]), what + " tap sound");
            Assert.That(audio.Played[0].volumeDb, Is.EqualTo(Golden.Num(sound[1])), what + " tap volume");
        }

        // ------------------------------------------------------------------ the constants

        [Test]
        public void TheConstantsAreUiGds()
        {
            var g = Constants();
            var colours = new Dictionary<string, Color>
            {
                { "ACCENT", UiKit.ACCENT }, { "ACCENT_EDGE", UiKit.ACCENT_EDGE }, { "GOLD", UiKit.GOLD }, { "AMBER", UiKit.AMBER },
                { "BLUE", UiKit.BLUE }, { "ORANGE", UiKit.ORANGE }, { "INK", UiKit.INK }, { "PANEL", UiKit.PANEL },
                { "ROW", UiKit.ROW }, { "LIGHT", UiKit.LIGHT }, { "TAB_DARK", UiKit.TAB_DARK }, { "PAGE_TOP", UiKit.PAGE_TOP },
                { "PAGE_BOTTOM", UiKit.PAGE_BOTTOM }, { "CHAT_BG", UiKit.CHAT_BG }, { "BUBBLE", UiKit.BUBBLE },
                { "STATUS_ON", UiKit.STATUS_ON }, { "TEXT", UiKit.TEXT }, { "TEXT_DIM", UiKit.TEXT_DIM }, { "BAD", UiKit.BAD },
            };
            foreach (var pair in colours) AssertColor(pair.Value, g[pair.Key], pair.Key);
            Assert.That(UiKit.ART_DIR, Is.EqualTo((string)g["ART_DIR"]));
            Assert.That(UiKit.ICON_DIR, Is.EqualTo((string)g["ICON_DIR"]));
            Assert.That(UiKit.TOUCH_MIN, Is.EqualTo(Golden.F(g["TOUCH_MIN"])));
            Assert.That(UiKit.SCROLL_DEADZONE, Is.EqualTo(Golden.I(g["SCROLL_DEADZONE"])));
            var files = Golden.Obj(g["FONT_FILES"]);
            Assert.That(UiKit.FONT_FILES.Count, Is.EqualTo(files.Count));
            foreach (var pair in files)
            {
                Assert.That(UiKit.FONT_FILES[pair.Key], Is.EqualTo((string)pair.Value), "FONT_FILES " + pair.Key);
                Assert.That("res://assets/fonts/" + UiFonts.FONT_FILES[pair.Key], Is.EqualTo((string)pair.Value), "the file IUiFonts loads for " + pair.Key);
            }
            // every colour constant ui.gd has is checked here
            int names = 0;
            foreach (var key in g.Keys) if (g[key] is List<object> l && l.Count == 4) names++;
            Assert.That(colours.Count, Is.EqualTo(names));
        }

        // ------------------------------------------------------------------ font, texture, icon_texture

        [Test]
        public void FontIsTheRegisteredFonts()
        {
            Assert.That(UiKit.Font(), Is.SameAs(fonts.Font("bold")));
            Assert.That(UiKit.Font("heavy"), Is.SameAs(fonts.Font("title")), "heavy is drawn from the title file");
            Assert.That(UiKit.Font("no such kind"), Is.SameAs(fonts.Font("bold")));
            var l = new Label();
            UiKit.SetFont(l, "italic");
            Assert.That(l.style.unityFontDefinition.value.fontAsset, Is.SameAs(fonts.FontAsset("title")));
            Assert.That(l.style.unityFontStyleAndWeight.value, Is.EqualTo(FontStyle.BoldAndItalic));
        }

        [Test]
        public void TexturesComeFromTheArtFolders()
        {
            // texture(): a path without res:// is under ART_DIR; the files keep their Godot names under Resources.
            Assert.That(UiKit.ResourcePathOf("logo.png"), Is.EqualTo("Art/UI/logo"));
            Assert.That(UiKit.ResourcePathOf("keyart_clean.jpg"), Is.EqualTo("Art/UI/keyart_clean"));
            Assert.That(UiKit.ResourcePathOf("avatars/a3.png"), Is.EqualTo("Art/UI/avatars/a3"));
            Assert.That(UiKit.ResourcePathOf("res://assets/ui/icons/v_settings.png"), Is.EqualTo("Art/UI/icons/v_settings"));
            Assert.That(UiKit.ResourcePathOf("res://assets/textures/glow.png"), Is.EqualTo("Art/Textures/glow"));
            Assert.That(UiKit.ResourcePathOf("res://scripts/ui.gd"), Is.Null, "nothing outside the art folders");
            // the files Godot loaded for texture("logo.png") and icon_texture("v_settings")
            Assert.That((string)Kit("texture(\"logo.png\")")["path"], Is.EqualTo("assets/ui/logo.png"));
            Assert.That((string)Kit("icon_texture(\"v_settings\")")["path"], Is.EqualTo("assets/ui/icons/v_settings.png"));
            Assert.That(UiKit.ResourcePathOf(UiKit.ICON_DIR + "v_settings.png"), Is.EqualTo("Art/UI/icons/v_settings"));
        }

        [Test]
        public void AMissingTextureIsNullAndStaysNull()
        {
            Assert.That(Golden.Load("ui_kit.json")["kit"] is Dictionary<string, object> kit && kit["texture(\"no_such_file.png\")"] == null, Is.True,
                "Godot gives null for a missing file");
            Assert.That(UiKit.Texture("no_such_file.png"), Is.Null);
            Assert.That(UiKit.Texture("no_such_file.png"), Is.Null, "the miss is cached, as ui.gd's _textures");
            Assert.That(UiKit.IconTexture("no_such_icon"), Is.Null);
        }

        // ------------------------------------------------------------------ box, chamfer

        [Test]
        public void BoxesAreGodots()
        {
            AssertStyleBox(UiKit.Box(UiKit.PANEL), Kit("box(PANEL)"), "box(PANEL)");
            AssertStyleBox(UiKit.Box(UiKit.ROW, 8, 2, UiKit.ACCENT, 20f), Kit("box(ROW, 8, 2, ACCENT, 20.0)"), "box(ROW, 8, 2, ACCENT, 20.0)");
            AssertStyleBox(UiKit.Box(new Color(1f, 1f, 1f, 0.16f), 2, 0, Color.clear, 0f),
                Kit("box(Color(1, 1, 1, 0.16), 2, 0, Color.TRANSPARENT, 0.0)"), "box(Color(1, 1, 1, 0.16), 2, 0, Color.TRANSPARENT, 0.0)");
        }

        [Test]
        public void ChamfersAreGodots()
        {
            AssertStyleBox(UiKit.Chamfer(UiKit.PANEL), Kit("chamfer(PANEL)"), "chamfer(PANEL)");
            AssertStyleBox(UiKit.Chamfer(new Color(0f, 0f, 0f, 0.35f), 6, 1, new Color(1f, 1f, 1f, 0.22f), 8f, new string[0]),
                Kit("chamfer(Color(0, 0, 0, 0.35), 6, 1, Color(1, 1, 1, 0.22), 8.0, [])"), "chamfer(..., [])");
            AssertStyleBox(UiKit.Chamfer(UiKit.LIGHT, 6, 1, UiKit.LIGHT, 8f, new[] { "tl", "tr", "br", "bl" }, 0.2f),
                Kit("chamfer(LIGHT, 6, 1, LIGHT, 8.0, [\"tl\", \"tr\", \"br\", \"bl\"], 0.2)"), "chamfer(LIGHT, ..., 0.2)");
        }

        [Test]
        public void ADuplicateIsACopy()
        {
            var a = UiKit.Chamfer(UiKit.PANEL, 8, 1);
            var b = (StyleBoxFlat)a.Duplicate();
            Assert.That(b, Is.Not.SameAs(a));
            b.BgColor = Color.red;
            b.BorderWidthBottom = 3;
            Assert.That(a.BgColor, Is.EqualTo(UiKit.PANEL));
            Assert.That(a.BorderWidthBottom, Is.EqualTo(1));
            Assert.That(b.CornerRadiusBottomRight, Is.EqualTo(8));
        }

        [Test]
        public void MarginsAreTheContentMarginsElseTheBorder()
        {
            var s = UiKit.Box(UiKit.PANEL, 8, 2);
            Assert.That(s.GetMargin(StyleBox.Side.Left), Is.EqualTo(12f));
            Assert.That(s.GetMargin(StyleBox.Side.Top), Is.EqualTo(7.2f).Within(EPS));
            var raw = new StyleBoxFlat { BorderWidthLeft = 3 };
            Assert.That(raw.GetMargin(StyleBox.Side.Left), Is.EqualTo(3f), "get_margin: no content margin, the border width");
            Assert.That(raw.GetMargin(StyleBox.Side.Top), Is.EqualTo(0f));
            Assert.That(new StyleBoxEmpty().GetMargin(StyleBox.Side.Right), Is.EqualTo(0f));
        }

        // ------------------------------------------------------------------ label, outlined, shadowed

        [Test]
        public void LabelsAreGodots()
        {
            AssertLabel(UiKit.Label("HELLO"), Kit("label(\"HELLO\")"), "label(\"HELLO\")");
            AssertLabel(UiKit.Label("MODE", 30, UiKit.ACCENT, "heavy"), Kit("label(\"MODE\", 30, ACCENT, \"heavy\")"), "label(\"MODE\", ...)");
            AssertLabel(UiKit.Outlined(UiKit.Label("WIN", 40)), Kit("outlined(label(\"WIN\", 40))"), "outlined(label(\"WIN\", 40))");
            AssertLabel(UiKit.Outlined(UiKit.Label("WIN", 40), 3, new Color(0f, 0f, 0f, 0.5f)),
                Kit("outlined(label(\"WIN\", 40), 3, Color(0, 0, 0, 0.5))"), "outlined(..., 3, ...)");
            AssertLabel(UiKit.Shadowed(UiKit.Label("TITLE", 48)), Kit("shadowed(label(\"TITLE\", 48))"), "shadowed(label(\"TITLE\", 48))");
            AssertLabel(UiKit.Shadowed(UiKit.Label("TITLE", 48), new Vector2(2f, 4f), new Color(0f, 0f, 0f, 0.8f)),
                Kit("shadowed(label(\"TITLE\", 48), Vector2(2, 4), Color(0, 0, 0, 0.8))"), "shadowed(..., Vector2(2, 4), ...)");
        }

        [Test]
        public void ALabelShowsMarkupAsText()
        {
            // a Godot Label has no markup: a player called "<b>X" is shown so, and cannot blow up a list with <size=500>
            var l = UiKit.Label("<size=500>X</size>");
            Assert.That(l.enableRichText, Is.False);
            Assert.That(l.text, Is.EqualTo("<size=500>X</size>"));
        }

        // ------------------------------------------------------------------ button, hero_button, set_caption

        [TestCase("PLAY", 22, "primary", 0f, 54f, "button(\"PLAY\", 22, \"primary\")")]
        [TestCase("PLAY", 22, "light", 0f, 54f, "button(\"PLAY\", 22, \"light\")")]
        [TestCase("PLAY", 22, "dark", 0f, 54f, "button(\"PLAY\", 22, \"dark\")")]
        [TestCase("PLAY", 22, "ghost", 0f, 54f, "button(\"PLAY\", 22, \"ghost\")")]
        [TestCase("PLAY", 22, "danger", 0f, 54f, "button(\"PLAY\", 22, \"danger\")")]
        [TestCase("PLAY", 22, "other", 0f, 54f, "button(\"PLAY\", 22, \"other\")")]
        [TestCase("OK", 18, "primary", 0f, 30f, "button(\"OK\", 18, \"primary\", Vector2(0, 30))")]
        [TestCase("OK", 18, "primary", 0f, 40f, "button(\"OK\", 18, \"primary\", Vector2(0, 40))")]
        [TestCase("OK", 18, "primary", 0f, 64f, "button(\"OK\", 18, \"primary\", Vector2(0, 64))")]
        [TestCase("OK", 18, "primary", 0f, 80f, "button(\"OK\", 18, \"primary\", Vector2(0, 80))")]
        public void ButtonsAreGodots(string text, int size, string style, float w, float h, string call)
        {
            var b = h == 54f && w == 0f ? UiKit.Button(text, size, style) : UiKit.Button(text, size, style, new Vector2(w, h));
            AssertButton(b, Kit(call), call);
        }

        [Test]
        public void TheDefaultButtonIsDark()
        {
            AssertButton(UiKit.Button("PLAY"), Kit("button(\"PLAY\", 22, \"dark\")"), "button(\"PLAY\")");
        }

        [TestCase("START", 44, 300f, 80f, "primary", "hero_button(\"START\")")]
        [TestCase("PLAY AGAIN", 36, 260f, 70f, "light", "hero_button(\"PLAY AGAIN\", 36, Vector2(260, 70), \"light\")")]
        [TestCase("CANCEL", 30, 220f, 64f, "dark", "hero_button(\"CANCEL\", 30, Vector2(220, 64), \"dark\")")]
        public void HeroButtonsAreGodots(string text, int size, float w, float h, string style, string call)
        {
            var b = call == "hero_button(\"START\")" ? UiKit.HeroButton(text) : UiKit.HeroButton(text, size, new Vector2(w, h), style);
            AssertButton(b, Kit(call), call);
            Assert.That(b.T0, Is.EqualTo(1.0), "t0: made at the clock's 1000 ms");
        }

        [Test]
        public void SetCaptionIsGodots()
        {
            var b = UiKit.Button("PLAY");
            UiKit.SetCaption(b, "STOP");
            AssertButton(b, Kit("set_caption(button(\"PLAY\"), \"STOP\")"), "set_caption(button(\"PLAY\"), \"STOP\")");
            var hero = UiKit.HeroButton("START");
            UiKit.SetCaption(hero, "EQUIP");
            AssertButton(hero, Kit("set_caption(hero_button(\"START\"), \"EQUIP\")"), "set_caption(hero_button(\"START\"), \"EQUIP\")");
        }

        [Test]
        public void AButtonsPaddingIsItsStyleBoxMargins()
        {
            var b = UiKit.Button("PLAY");
            AssertLength(b.style.paddingLeft, 12f, "left");
            AssertLength(b.style.paddingRight, 12f, "right");
            AssertLength(b.style.paddingTop, 7.2f, "top");
            AssertLength(b.style.paddingBottom, 7.2f, "bottom");
            var hero = UiKit.HeroButton("START");
            AssertLength(hero.style.paddingLeft, 0f, "a hero button's StyleBoxes are empty");
            AssertLength(hero.style.paddingTop, 0f, "a hero button's StyleBoxes are empty");
        }

        [Test]
        public void AButtonDrawsItsDrawModesStyleBoxAndColour()
        {
            var b = UiKit.Button("PLAY", 22, "primary");
            Assert.That(b.GetDrawMode(), Is.EqualTo(UiButton.DrawMode.Normal));
            Assert.That(b.StyleBoxFor(b.GetDrawMode()), Is.SameAs(b.GetThemeStyleboxOverride("normal")));
            AssertColor(b.style.color.value, UiKit.INK, "normal text");
            b.SetPointerStatus(true, false, false);
            Assert.That(b.GetDrawMode(), Is.EqualTo(UiButton.DrawMode.Hover));
            Assert.That(b.StyleBoxFor(b.GetDrawMode()), Is.SameAs(b.GetThemeStyleboxOverride("hover")));
            b.SetPointerStatus(true, true, true);
            Assert.That(b.GetDrawMode(), Is.EqualTo(UiButton.DrawMode.Pressed), "held down");
            Assert.That(b.IsPressed(), Is.True);
            Assert.That(b.StyleBoxFor(b.GetDrawMode()), Is.SameAs(b.GetThemeStyleboxOverride("pressed")));
            b.SetPointerStatus(false, true, false);
            Assert.That(b.GetDrawMode(), Is.EqualTo(UiButton.DrawMode.Normal), "held, the finger slid off");
            b.SetPointerStatus(false, false, false);
            b.Disabled = true;
            Assert.That(b.GetDrawMode(), Is.EqualTo(UiButton.DrawMode.Disabled));
            Assert.That(b.enabledSelf, Is.False, "a disabled button takes no tap");
            Assert.That(b.StyleBoxFor(b.GetDrawMode()), Is.SameAs(b.GetThemeStyleboxOverride("disabled")));
            AssertColor(b.style.color.value, UiColor.WithAlpha(UiKit.INK, 0.45f), "disabled text");
            b.Disabled = false;
            Assert.That(b.enabledSelf, Is.True);
            AssertColor(b.style.color.value, UiKit.INK, "enabled again");
            b.ButtonPressed = true;
            b.SetPointerStatus(true, false, false);
            Assert.That(b.GetDrawMode(), Is.EqualTo(UiButton.DrawMode.HoverPressed), "a pressed toggle under the pointer");
            Assert.That(b.StyleBoxFor(b.GetDrawMode()), Is.SameAs(b.GetThemeStyleboxOverride("hover_pressed")));
        }

        [Test]
        public void ATapEmitsPressedOnce()
        {
            var b = UiKit.Button("PLAY");
            int taps = 0;
            b.Pressed += () => taps++;
            b.EmitPressed();
            Assert.That(taps, Is.EqualTo(1));
            Assert.That(audio.Played.Count, Is.EqualTo(1), "the kit's click first, then the screen's own handler");
        }

        [Test]
        public void ASoundWithNoAudioServiceIsSkipped()
        {
            Services.Reset();
            Services.Register<IUiFonts>(fonts);
            var b = UiKit.Button("PLAY");
            Assert.DoesNotThrow(() => b.EmitPressed(), "before the data lane's IAudio is registered the kit is silent");
        }

        // ------------------------------------------------------------------ panel, spacer, full_rect

        [Test]
        public void PanelsAreGodots()
        {
            void Check(UiPanel p, string call)
            {
                var g = Kit(call);
                Assert.That((string)g["class"], Is.EqualTo("PanelContainer"), call);
                var props = Golden.Obj(g["props"]);
                Assert.That(props.Count, Is.EqualTo(1), call + ": only its StyleBox");
                AssertStyleBox(p.Panel, Golden.Obj(props["theme_override_styles/panel"]), call);
                AssertLength(p.style.paddingLeft, p.Panel.GetMargin(StyleBox.Side.Left), call + " padding");
                AssertLength(p.style.paddingTop, p.Panel.GetMargin(StyleBox.Side.Top), call + " padding");
            }
            Check(UiKit.Panel(), "panel()");
            Check(UiKit.Panel(UiKit.PANEL, 40, 1), "panel(PANEL, 40, 1)");
            Check(UiKit.Panel(UiKit.ROW, 2, 0), "panel(ROW, 2, 0)");
        }

        [TestCase(8f, "spacer()")]
        [TestCase(14f, "spacer(14)")]
        public void SpacersAreGodots(float h, string call)
        {
            var g = Kit(call);
            var props = Golden.Obj(g["props"]);
            Assert.That((string)g["class"], Is.EqualTo("Control"));
            Assert.That((string)props["mouse_filter"], Is.EqualTo("Ignore"));
            var size = Golden.List(props["custom_minimum_size"]);
            var c = call == "spacer()" ? UiKit.Spacer() : UiKit.Spacer(h);
            Assert.That(c.pickingMode, Is.EqualTo(PickingMode.Ignore));
            AssertLength(c.style.minWidth, Golden.F(size[0]), call + " x");
            AssertLength(c.style.minHeight, Golden.F(size[1]), call + " y");
        }

        [Test]
        public void FullRectCoversTheParent()
        {
            var props = Golden.Obj(Kit("full_rect(Control.new())")["props"]);
            Assert.That(Golden.F(props["anchor_right"]), Is.EqualTo(1f));
            Assert.That(Golden.F(props["anchor_bottom"]), Is.EqualTo(1f));
            Assert.That(props.Count, Is.EqualTo(2), "anchors 0..1, offsets 0");
            var c = new VisualElement();
            Assert.That(UiKit.FullRect(c), Is.SameAs(c));
            Assert.That(c.style.position.value, Is.EqualTo(Position.Absolute));
            AssertLength(c.style.left, 0f, "left");
            AssertLength(c.style.top, 0f, "top");
            AssertLength(c.style.right, 0f, "right");
            AssertLength(c.style.bottom, 0f, "bottom");
        }
    }
}
