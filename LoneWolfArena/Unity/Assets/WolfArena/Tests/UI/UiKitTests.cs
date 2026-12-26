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
    /// overrides included; the StyleBoxes; the children; the sound a tap plays). Part 2: UiKitControlsTests.cs.
    /// </summary>
    public partial class UiKitTests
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

        /// <summary>The kit's golden in the game's own look: OurLook's table, then the few parts that have another role or form
        /// there (Tools/ported_from/look.txt).</summary>
        static Dictionary<string, object> OurKit()
        {
            var g = OurLook.Of(Golden.Load("ui_kit.json"));
            foreach (var pair in Golden.Obj(g["kit"]))
            {
                string call = pair.Key;
                if (call.StartsWith("glyph_button(", StringComparison.Ordinal))
                    OurLook.Put(pair.Value, "props/theme_override_colors:icon_pressed_color", UiKit.ACCENT_LINE);
                if (call.StartsWith("plate_row(", StringComparison.Ordinal))                   // the grey line under a row's title: 18, his 15
                    foreach (object n in Golden.List(Golden.Obj(Golden.List(Golden.Obj(Golden.List(Golden.Obj(pair.Value)["children"])[0])["children"])[0])["children"]))
                        if (Golden.Obj(Golden.Obj(n)["props"]).TryGetValue("theme_override_font_sizes/font_size", out var size) && Golden.I(size) == 15)
                            Golden.Obj(Golden.Obj(n)["props"])["theme_override_font_sizes/font_size"] = 18.0;
            }
            return g;
        }

        static Dictionary<string, object> Kit(string call)
        {
            kitGolden ??= OurKit();
            var kit = Golden.Obj(kitGolden["kit"]);
            Assert.That(kit.ContainsKey(call), Is.True, "ui_kit.json has no kit call " + call);
            return Golden.Obj(kit[call]);
        }

        static Dictionary<string, object> Constants()
        {
            kitGolden ??= OurKit();
            return Golden.Obj(kitGolden["constants"]);
        }

        /// <summary>Godot's default theme for Button, as a Button in the game's tree gets it.</summary>
        static Dictionary<string, object> ButtonTheme()
        {
            kitGolden ??= OurKit();
            return Golden.Obj(kitGolden["button_theme"]);
        }

        // ------------------------------------------------------------------ comparing with Godot's values

        const float EPS = 1e-6f;

        static Color GodotColor(object o)
        {
            var c = Golden.List(o);
            return new Color(Golden.F(c[0]), Golden.F(c[1]), Golden.F(c[2]), Golden.F(c[3]));
        }

        internal static void AssertColor(Color actual, object golden, string what)
        {
            var g = GodotColor(golden);
            Assert.That(actual.r, Is.EqualTo(g.r).Within(EPS), what + " r");
            Assert.That(actual.g, Is.EqualTo(g.g).Within(EPS), what + " g");
            Assert.That(actual.b, Is.EqualTo(g.b).Within(EPS), what + " b");
            Assert.That(actual.a, Is.EqualTo(g.a).Within(EPS), what + " a");
        }

        internal static void AssertColor(Color actual, Color expected, string what)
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
        internal static void AssertStyleBox(StyleBox box, Dictionary<string, object> g, string what)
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
        internal static void AssertFont(VisualElement e, object golden, string what)
        {
            string kind = (string)Golden.Obj(golden)["kind"];
            var fonts = UiKit.Fonts;
            Assert.That(e.style.unityFontDefinition.value.fontAsset, Is.SameAs(fonts.FontAsset(kind)), what + ": font of kind " + kind);
            Assert.That(e.style.unityFontStyleAndWeight.value, Is.EqualTo(fonts.Style(kind)), what + ": style of kind " + kind);
        }

        internal static void AssertLength(StyleLength l, float px, string what)
        {
            Assert.That(l.keyword, Is.EqualTo(StyleKeyword.Undefined), what + " is set");
            Assert.That(l.value.unit, Is.EqualTo(LengthUnit.Pixel), what + " in px");
            Assert.That(l.value.value, Is.EqualTo(px).Within(EPS), what);
        }

        // ------------------------------------------------------------------ Control's own properties

        /// <summary>Control.mouse_filter as the golden names it.</summary>
        internal static int MouseFilterOf(string godot, string what)
        {
            switch (godot)
            {
                case "Stop": return UiLayout.MOUSE_FILTER_STOP;
                case "Pass (Propagate Up)": return UiLayout.MOUSE_FILTER_PASS;
                case "Ignore": return UiLayout.MOUSE_FILTER_IGNORE;
            }
            Assert.Fail(what + ": a mouse_filter the port does not have: " + godot);
            return -1;
        }

        /// <summary>Godot 4.7.2's mouse_filter of a new node of a class (probed): a Label ignores a touch, the box
        /// and scroll containers and a TextureRect pass it on, every other control stops it.</summary>
        static int DefaultMouseFilter(string cls)
        {
            switch (cls)
            {
                case "Label": return UiLayout.MOUSE_FILTER_IGNORE;
                case "HBoxContainer":
                case "VBoxContainer":
                case "GridContainer":
                case "CenterContainer":
                case "ScrollContainer":
                case "TextureRect": return UiLayout.MOUSE_FILTER_PASS;
                default: return UiLayout.MOUSE_FILTER_STOP;
            }
        }

        /// <summary>Godot's size flags of a new node of a class (probed): FILL, but a Label's vertical SHRINK_CENTER,
        /// an HSlider's vertical and a VScrollBar's horizontal SHRINK_BEGIN.</summary>
        static int DefaultVerticalFlags(string cls)
        {
            return cls == "Label" ? UiLayout.SIZE_SHRINK_CENTER : cls == "HSlider" ? UiLayout.SIZE_SHRINK_BEGIN : UiLayout.SIZE_FILL;
        }

        static int DefaultHorizontalFlags(string cls) => cls == "VScrollBar" ? UiLayout.SIZE_SHRINK_BEGIN : UiLayout.SIZE_FILL;

        /// <summary>The properties every Control has (size flags, mouse filter, focus mode, custom minimum size):
        /// true when `key` is one of them (and it was checked).</summary>
        internal static bool ControlProp(VisualElement e, string key, object value, string at)
        {
            switch (key)
            {
                case "size_flags_horizontal":
                    Assert.That(UiLayout.GetSizeFlagsHorizontal(e), Is.EqualTo(Golden.I(value)), at);
                    return true;
                case "size_flags_vertical":
                    Assert.That(UiLayout.GetSizeFlagsVertical(e), Is.EqualTo(Golden.I(value)), at);
                    return true;
                case "mouse_filter":
                    Assert.That(UiLayout.GetMouseFilter(e), Is.EqualTo(MouseFilterOf((string)value, at)), at);
                    return true;
                case "focus_mode":
                    Assert.That((string)value, Is.EqualTo("None"), at);
                    Assert.That(e.focusable, Is.False, at);
                    return true;
                case "visible":
                    Assert.That(UiLayout.IsVisible(e), Is.EqualTo((bool)value), at + " (display none when hidden)");
                    return true;
                case "custom_minimum_size":
                    var ms = Golden.List(value);
                    var size = new Vector2(Golden.F(ms[0]), Golden.F(ms[1]));
                    switch (e)
                    {
                        case UiButton b:
                            Assert.That(b.CustomMinimumSize, Is.EqualTo(size), at);
                            AssertLength(b.style.minWidth, size.x, at + " x");
                            AssertLength(b.style.minHeight, size.y, at + " y");
                            break;
                        case UiSlider s: Assert.That(s.CustomMinimumSize, Is.EqualTo(size), at); break;
                        case UiScrollBar sb: Assert.That(sb.CustomMinimumSize, Is.EqualTo(size), at); break;
                        default:
                            AssertLength(e.style.minWidth, size.x, at + " x");
                            AssertLength(e.style.minHeight, size.y, at + " y");
                            break;
                    }
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>The Control properties the golden does not list are the class's defaults.</summary>
        internal static void ControlDefaults(VisualElement e, string cls, Dictionary<string, object> props, string what)
        {
            if (!props.ContainsKey("size_flags_horizontal"))
                Assert.That(UiLayout.GetSizeFlagsHorizontal(e), Is.EqualTo(DefaultHorizontalFlags(cls)), what + ": size_flags_horizontal is the default");
            if (!props.ContainsKey("size_flags_vertical"))
                Assert.That(UiLayout.GetSizeFlagsVertical(e), Is.EqualTo(DefaultVerticalFlags(cls)), what + ": size_flags_vertical is the default");
            if (!props.ContainsKey("mouse_filter"))
                Assert.That(UiLayout.GetMouseFilter(e), Is.EqualTo(DefaultMouseFilter(cls)), what + ": mouse_filter is the default");
            if (props.ContainsKey("custom_minimum_size")) return;
            switch (e)
            {
                case UiGrid _: break;   // its minimum size is its columns' and rows' (GridContainer.get_minimum_size), set by its Sort
                case UiButton b: Assert.That(b.CustomMinimumSize, Is.EqualTo(Vector2.zero), what + ": no custom_minimum_size"); break;
                case UiSlider s: Assert.That(s.CustomMinimumSize, Is.EqualTo(Vector2.zero), what + ": no custom_minimum_size"); break;
                case UiScrollBar sb: Assert.That(sb.CustomMinimumSize, Is.EqualTo(Vector2.zero), what + ": no custom_minimum_size"); break;
                default:
                    Assert.That(e.style.minWidth.keyword == StyleKeyword.Null || UiLayoutIs(e.style.minWidth, 0f), Is.True, what + ": no custom_minimum_size (x)");
                    Assert.That(e.style.minHeight.keyword == StyleKeyword.Null || UiLayoutIs(e.style.minHeight, 0f), Is.True, what + ": no custom_minimum_size (y)");
                    break;
            }
        }

        static bool UiLayoutIs(StyleLength l, float px) => l.keyword == StyleKeyword.Undefined && l.value.unit == LengthUnit.Pixel && l.value.value == px;

        /// <summary>A texture Godot loaded from the game's files: the port's copy of the same file, as big.</summary>
        internal static void AssertTexture(Texture actual, object golden, string what)
        {
            var g = Golden.Obj(golden);
            if ((string)g["class"] == "ImageTexture")
            {
                // a texture made by code (login.gd's die): as big; its pixels are its maker's test's
                var made = Golden.List(g["texture_size"]);
                Assert.That(actual, Is.Not.Null, what);
                Assert.That(actual.width, Is.EqualTo(Golden.I(made[0])), what + " width");
                Assert.That(actual.height, Is.EqualTo(Golden.I(made[1])), what + " height");
                return;
            }
            Assert.That((string)g["class"], Is.EqualTo("CompressedTexture2D"), what);
            Assert.That(actual, Is.Not.Null, what);
            Assert.That(actual, Is.SameAs(UiKit.Texture("res://" + (string)g["path"])), what + ": the copy of " + g["path"]);
            var size = Golden.List(g["texture_size"]);
            Assert.That(actual.width, Is.EqualTo(Golden.I(size[0])), what + " width");
            Assert.That(actual.height, Is.EqualTo(Golden.I(size[1])), what + " height");
        }

        static readonly string[] H_ALIGN = { "Left", "Center", "Right" }, V_ALIGN = { "Top", "Center", "Bottom" };
        static readonly TextAnchor[] ANCHORS =
        {
            TextAnchor.UpperLeft, TextAnchor.UpperCenter, TextAnchor.UpperRight,
            TextAnchor.MiddleLeft, TextAnchor.MiddleCenter, TextAnchor.MiddleRight,
            TextAnchor.LowerLeft, TextAnchor.LowerCenter, TextAnchor.LowerRight,
        };

        /// <summary>The TextAnchor of a Label's horizontal_alignment and vertical_alignment (Left and Top, Godot's
        /// defaults, when the golden does not list one).</summary>
        internal static TextAnchor AnchorOf(Dictionary<string, object> props, string what)
        {
            string h = props.TryGetValue("horizontal_alignment", out var hv) ? (string)hv : "Left";
            string v = props.TryGetValue("vertical_alignment", out var vv) ? (string)vv : "Top";
            int x = Array.IndexOf(H_ALIGN, h), y = Array.IndexOf(V_ALIGN, v);
            Assert.That(x >= 0 && y >= 0, Is.True, what + ": an alignment the port has (" + h + ", " + v + ")");
            return ANCHORS[y * 3 + x];
        }

        /// <summary>A Label as Godot built it (its stored properties and theme overrides).</summary>
        void AssertLabel(VisualElement e, Dictionary<string, object> g, string what)
        {
            Assert.That((string)g["class"], Is.EqualTo("Label"), what);
            Assert.That(e, Is.InstanceOf<Label>(), what);
            var l = (Label)e;
            if (g.TryGetValue("name", out var nm)) Assert.That(l.name, Is.EqualTo((string)nm), what + " name");
            Assert.That(l.enableRichText, Is.False, what + ": the text is shown as it is");
            var props = g.TryGetValue("props", out var p) ? Golden.Obj(p) : new Dictionary<string, object>();
            bool fullRect = false;
            foreach (var pair in props)
            {
                string at = what + " " + pair.Key;
                if (ControlProp(l, pair.Key, pair.Value, at)) continue;
                switch (pair.Key)
                {
                    case "text": Assert.That(l.text, Is.EqualTo((string)pair.Value), at); break;
                    case "theme_override_colors/font_color": AssertColor(l.style.color.value, pair.Value, at); break;
                    case "theme_override_font_sizes/font_size": Assert.That(l.style.fontSize.value.value, Is.EqualTo(Golden.F(pair.Value)), at); break;
                    case "theme_override_fonts/font": AssertFont(l, pair.Value, at); break;
                    case "theme_override_colors/font_outline_color": AssertColor(l.style.unityTextOutlineColor.value, pair.Value, at); break;
                    case "theme_override_constants/outline_size": Assert.That(l.style.unityTextOutlineWidth.value, Is.EqualTo(Golden.F(pair.Value) * UiKit.OUTLINE_SCALE), at); break;
                    case "theme_override_colors/font_shadow_color": AssertColor(l.style.textShadow.value.color, pair.Value, at); break;
                    case "theme_override_constants/shadow_offset_x": Assert.That(l.style.textShadow.value.offset.x, Is.EqualTo(Golden.F(pair.Value)), at); break;
                    case "theme_override_constants/shadow_offset_y": Assert.That(l.style.textShadow.value.offset.y, Is.EqualTo(Golden.F(pair.Value)), at); break;
                    case "horizontal_alignment":
                    case "vertical_alignment":
                        Assert.That(l.style.unityTextAlign.value, Is.EqualTo(AnchorOf(props, at)), at);
                        break;
                    case "autowrap_mode":
                        Assert.That((string)pair.Value, Is.EqualTo("Word (Smart)"), at);
                        Assert.That(l.style.whiteSpace.value, Is.EqualTo(WhiteSpace.Normal), at + ": it wraps between words");
                        break;
                    case "anchor_right":
                    case "anchor_bottom":
                        Assert.That(Golden.F(pair.Value), Is.EqualTo(1f), at);
                        fullRect = true;
                        break;
                    case "offset_left": AssertLength(l.style.left, Golden.F(pair.Value), at); break;
                    case "offset_top": AssertLength(l.style.top, Golden.F(pair.Value), at); break;
                    case "offset_right": AssertLength(l.style.right, -Golden.F(pair.Value), at); break;
                    case "offset_bottom": AssertLength(l.style.bottom, -Golden.F(pair.Value), at); break;
                    default: Assert.Fail(at + ": Godot set it, the port does not check it"); break;
                }
            }
            if (!props.ContainsKey("horizontal_alignment") && !props.ContainsKey("vertical_alignment"))
                Assert.That(l.style.unityTextAlign.keyword == StyleKeyword.Null || l.style.unityTextAlign.value == TextAnchor.UpperLeft, Is.True,
                    what + ": Godot's Left and Top (the root's UpperLeft)");
            if (props.ContainsKey("autowrap_mode"))
            {
                if (props.TryGetValue("custom_minimum_size", out var wrapAt))
                    AssertLength(l.style.width, Golden.F(Golden.List(wrapAt)[0]), what + ": a wrapped Label is as wide as its minimum");
            }
            else
            {
                Assert.That(l.style.whiteSpace.keyword == StyleKeyword.Null || l.style.whiteSpace.value == WhiteSpace.NoWrap, Is.True, what + ": one line");
            }
            if (fullRect)
            {
                Assert.That(l.style.position.value, Is.EqualTo(Position.Absolute), what + " full rect");
                if (!props.ContainsKey("offset_left")) AssertLength(l.style.left, 0f, what + " left");
                if (!props.ContainsKey("offset_top")) AssertLength(l.style.top, 0f, what + " top");
                if (!props.ContainsKey("offset_right")) AssertLength(l.style.right, 0f, what + " right");
                if (!props.ContainsKey("offset_bottom")) AssertLength(l.style.bottom, 0f, what + " bottom");
            }
            ControlDefaults(l, "Label", props, what);
        }

        /// <summary>A Button as Godot built it: properties, theme overrides (and nothing else overridden), meta,
        /// children and (unless `tap` is false: the caller taps it later) the sound of a tap.</summary>
        void AssertButton(UiButton b, Dictionary<string, object> g, string what, bool tap = true)
        {
            AssertButtonOwn(b, g, what);
            var meta = g.TryGetValue("meta", out var m) ? Golden.Obj(m) : new Dictionary<string, object>();
            // children (help_button's "?" is the port's child Label "Glyph": Godot draws it in the draw signal)
            var kids = g.TryGetValue("children", out var k) ? Golden.List(k) : new List<object>();
            int i = 0;
            foreach (var child in b.Children())
            {
                if (child.name == "Glyph" && meta.ContainsKey("help")) continue;
                Assert.That(i, Is.LessThan(kids.Count), what + ": a child Godot does not have (" + child.name + ")");
                AssertLabel(child, Golden.Obj(kids[i]), what + " child " + i);
                i++;
            }
            Assert.That(i, Is.EqualTo(kids.Count), what + " children");
            if (tap) AssertTapSound(b, g, what);
        }

        /// <summary>A Button's HorizontalAlignment (Godot's names) as the port's text anchor: its line in the middle.</summary>
        static TextAnchor AlignmentOf(string alignment, string at)
        {
            switch (alignment)
            {
                case "Left": return TextAnchor.MiddleLeft;
                case "Center": return TextAnchor.MiddleCenter;
                case "Right": return TextAnchor.MiddleRight;
                default: Assert.Fail(at + ": alignment " + alignment); return TextAnchor.MiddleCenter;
            }
        }

        /// <summary>A Button's own part as Godot built it: properties, theme overrides (and nothing else
        /// overridden) and meta; not its children.</summary>
        internal static void AssertButtonOwn(UiButton b, Dictionary<string, object> g, string what)
        {
            Assert.That((string)g["class"], Is.EqualTo("Button"), what);
            if (g.TryGetValue("name", out var nm)) Assert.That(b.name, Is.EqualTo((string)nm), what + " name");
            var props = Golden.Obj(g["props"]);
            int colours = 0, boxes = 0, constants = 0;
            foreach (var pair in props)
            {
                string at = what + " " + pair.Key;
                const string COLORS = "theme_override_colors/", STYLES = "theme_override_styles/", CONSTANTS = "theme_override_constants/";
                if (ControlProp(b, pair.Key, pair.Value, at)) continue;
                if (pair.Key.StartsWith(CONSTANTS, StringComparison.Ordinal))
                {
                    string name = pair.Key.Substring(CONSTANTS.Length);
                    Assert.That(b.HasThemeConstantOverride(name), Is.True, at);
                    Assert.That(b.GetThemeConstantOverride(name), Is.EqualTo(Golden.I(pair.Value)), at);
                    constants++;
                    continue;
                }
                if (pair.Key.StartsWith(COLORS, StringComparison.Ordinal))
                {
                    string name = pair.Key.Substring(COLORS.Length);
                    Assert.That(b.HasThemeColorOverride(name), Is.True, at);
                    AssertColor(b.GetThemeColor(name), pair.Value, at);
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
                    case "theme_override_font_sizes/font_size": Assert.That(b.style.fontSize.value.value, Is.EqualTo(Golden.F(pair.Value)), at); break;
                    case "theme_override_fonts/font":
                        AssertFont(b, pair.Value, at);
                        Assert.That(b.FontKind, Is.EqualTo((string)Golden.Obj(pair.Value)["kind"]), at);
                        break;
                    case "toggle_mode": Assert.That(b.ToggleMode, Is.EqualTo((bool)pair.Value), at); break;
                    case "button_group":
                        Assert.That((string)Golden.Obj(pair.Value)["class"], Is.EqualTo("ButtonGroup"), at);
                        Assert.That(b.ButtonGroup, Is.Not.Null, at);
                        Assert.That(b.ButtonGroup.Buttons, Does.Contain(b), at);
                        break;
                    case "button_pressed": Assert.That(b.ButtonPressed, Is.EqualTo((bool)pair.Value), at); break;
                    case "clip_text":
                        Assert.That(b.ClipText, Is.EqualTo((bool)pair.Value), at);
                        Assert.That(b.style.overflow.value, Is.EqualTo(Overflow.Hidden), at + ": the text is cut at the edge");
                        break;
                    case "icon": AssertTexture(b.Icon, pair.Value, at); break;
                    case "texture_filter":
                        // TEXTURE_FILTER_LINEAR_WITH_MIPMAPS for what the button draws itself (login.gd's tiles): the
                        // port draws a texture with its own filter, and UiImport gives the UI art mipmaps
                        Assert.That((string)pair.Value, Is.EqualTo("Linear Mipmap"), at);
                        break;
                    case "expand_icon": Assert.That(b.ExpandIcon, Is.EqualTo((bool)pair.Value), at); break;
                    case "icon_alignment": Assert.That(b.IconAlignment.ToString(), Is.EqualTo((string)pair.Value), at); break;
                    case "alignment":
                        // the text's HorizontalAlignment, its line in the middle
                        Assert.That(b.style.unityTextAlign.value, Is.EqualTo(AlignmentOf((string)pair.Value, at)), at);
                        break;
                    case "autowrap_mode":
                        Assert.That((string)pair.Value, Is.EqualTo("Word (Smart)"), at);
                        Assert.That(b.style.whiteSpace.value, Is.EqualTo(WhiteSpace.Normal), at + ": it wraps between words");
                        break;
                    case "tooltip_text": Assert.That(b.tooltip, Is.EqualTo((string)pair.Value), at); break;
                    default: Assert.Fail(at + ": Godot set it, the port does not check it"); break;
                }
            }
            Assert.That(b.ColorOverrides.Count, Is.EqualTo(colours), what + ": the colour overrides Godot has, no more");
            Assert.That(b.StyleboxOverrides.Count, Is.EqualTo(boxes), what + ": the StyleBox overrides Godot has, no more");
            Assert.That(b.ConstantOverrides.Count, Is.EqualTo(constants), what + ": the constant overrides Godot has, no more");
            if (!props.ContainsKey("text")) Assert.That(b.text, Is.EqualTo(""), what + " text");
            if (!props.ContainsKey("theme_override_fonts/font")) Assert.That(b.FontKind, Is.Null, what + " font");
            if (!props.ContainsKey("toggle_mode")) Assert.That(b.ToggleMode, Is.False, what + " toggle_mode");
            if (!props.ContainsKey("button_group")) Assert.That(b.ButtonGroup, Is.Null, what + " button_group");
            if (!props.ContainsKey("button_pressed")) Assert.That(b.ButtonPressed, Is.False, what + " button_pressed");
            if (!props.ContainsKey("clip_text")) Assert.That(b.ClipText, Is.False, what + " clip_text");
            if (!props.ContainsKey("icon")) Assert.That(b.Icon, Is.Null, what + " icon");
            if (!props.ContainsKey("expand_icon")) Assert.That(b.ExpandIcon, Is.False, what + " expand_icon");
            if (!props.ContainsKey("icon_alignment")) Assert.That(b.IconAlignment, Is.EqualTo(UiButton.HorizontalAlignment.Left), what + " icon_alignment");
            if (!props.ContainsKey("alignment")) Assert.That(b.style.unityTextAlign.value, Is.EqualTo(TextAnchor.MiddleCenter), what + " alignment");
            if (!props.ContainsKey("autowrap_mode"))
                Assert.That(b.style.whiteSpace.keyword == StyleKeyword.Undefined && b.style.whiteSpace.value == WhiteSpace.Normal, Is.False, what + ": no autowrap");
            if (!props.ContainsKey("tooltip_text")) Assert.That(string.IsNullOrEmpty(b.tooltip), Is.True, what + " tooltip_text");
            Assert.That(b.enableRichText, Is.False, what + ": the text is shown as it is");
            ControlDefaults(b, "Button", props, what);
            // meta
            var meta = g.TryGetValue("meta", out var m) ? Golden.Obj(m) : new Dictionary<string, object>();
            foreach (var pair in meta)
            {
                if (pair.Key == "style") Assert.That(b.HeroStyle, Is.EqualTo((string)pair.Value), what + " meta style");
                else Assert.That(UiLayout.GetMeta(b, pair.Key), Is.EqualTo(pair.Value), what + " meta " + pair.Key);
            }
            if (!meta.ContainsKey("style")) Assert.That(b.HeroStyle, Is.Null, what + " meta style");
        }

        /// <summary>One tap on `b` plays the golden's sound (none when it is null).</summary>
        void AssertTapSound(UiButton b, Dictionary<string, object> g, string what)
        {
            audio.Played.Clear();
            b.EmitPressed();
            if (g["tap_sound"] == null)
            {
                Assert.That(audio.Played.Count, Is.EqualTo(0), what + ": a tap plays no sound");
                return;
            }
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
            Assert.That(UiKit.ResourcePathOf(UiKit.LOOK_DIR + "duel.jpg"), Is.EqualTo("Art/Look/duel"), "a picture that only this game has");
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
            Assert.That(b.CornerRadiusTopLeft, Is.EqualTo(8), "the house cut");
            Assert.That(b.CornerRadiusBottomRight, Is.EqualTo(0));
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

        /// <summary>The room a left icon takes from the text (Button's NOTIFICATION_DRAW) is right as soon as the button is
        /// built, whichever of its settings comes last: not only after the first touch's refresh.</summary>
        [Test]
        public void AnIconsRoomFollowsEverySettingOfTheIcon()
        {
            var picture = new Texture2D(128, 128);
            var b = UiKit.Button("HOW TO PLAY", 17, "ghost");
            AssertLength(b.style.paddingLeft, 12f, "no icon");
            b.Icon = picture;
            AssertLength(b.style.paddingLeft, 12f + 128f + UiButton.DEFAULT_H_SEPARATION, "the picture's own size");
            b.AddThemeConstantOverride("icon_max_width", 22);
            AssertLength(b.style.paddingLeft, 12f + 22f + UiButton.DEFAULT_H_SEPARATION, "held to icon_max_width");
            b.AddThemeConstantOverride("h_separation", 10);
            AssertLength(b.style.paddingLeft, 12f + 22f + 10f, "h_separation");
            b.IconAlignment = UiButton.HorizontalAlignment.Center;
            AssertLength(b.style.paddingLeft, 12f, "a centred icon takes no room");
            b.IconAlignment = UiButton.HorizontalAlignment.Left;
            AssertLength(b.style.paddingLeft, 12f + 22f + 10f, "left again");
            var held = UiKit.Button("CUSTOM", 22, "primary");
            held.AddThemeConstantOverride("icon_max_width", 26);
            held.Icon = picture;
            held.ExpandIcon = true;
            float asBuilt = held.style.paddingLeft.value.value;
            held.SetPointerStatus(false, false, false);     // (what the first touch did: a refresh)
            Assert.That(asBuilt, Is.EqualTo(held.style.paddingLeft.value.value), "expand_icon");
            UnityEngine.Object.DestroyImmediate(picture);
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
            AssertColor(b.style.color.value, UiKit.TEXT_DIM, "disabled text");
            b.Disabled = false;
            Assert.That(b.enabledSelf, Is.True);
            AssertColor(b.style.color.value, UiKit.INK, "enabled again");
            b.ButtonPressed = true;
            b.SetPointerStatus(true, false, false);
            Assert.That(b.GetDrawMode(), Is.EqualTo(UiButton.DrawMode.HoverPressed), "a pressed toggle under the pointer");
            Assert.That(b.StyleBoxFor(b.GetDrawMode()), Is.SameAs(b.GetThemeStyleboxOverride("hover_pressed")));
        }

        [Test]
        public void AButtonDrawsGodotsDefaultThemeWhereItHasNoOverride()
        {
            var g = ButtonTheme();
            var colors = Golden.Obj(g["colors"]);
            Assert.That(UiButton.DEFAULT_COLORS.Count, Is.EqualTo(colors.Count), "the theme's Button colours, no more");
            foreach (var pair in colors) AssertColor(UiButton.DEFAULT_COLORS[pair.Key], pair.Value, "theme " + pair.Key);
            var styles = Golden.Obj(g["styles"]);
            int boxes = 0;
            foreach (var pair in styles)
            {
                if (pair.Key == "focus") continue;   // not drawn: ui.gd's buttons take no focus
                if (pair.Value == null)
                {
                    Assert.That(UiButton.DEFAULT_STYLES.ContainsKey(pair.Key), Is.False, "the theme has no " + pair.Key + " box");
                    continue;
                }
                AssertStyleBox(UiButton.DEFAULT_STYLES[pair.Key], Golden.Obj(pair.Value), "theme " + pair.Key);
                boxes++;
            }
            Assert.That(UiButton.DEFAULT_STYLES.Count, Is.EqualTo(boxes), "the theme's Button boxes, no more");
            var constants = Golden.Obj(g["constants"]);
            Assert.That(Golden.I(constants["align_to_largest_stylebox"]), Is.EqualTo(0), "a button is sized by its current box (UiButton's padding)");
            Assert.That(new UiButton().GetThemeConstantOverride("icon_max_width"), Is.EqualTo(Golden.I(constants["icon_max_width"])), "icon_max_width");

            // a button with no override: the theme's look in each draw mode
            var b = new UiButton { ToggleMode = true };
            void Look(UiButton.DrawMode mode, string font, string box, string icon)
            {
                Assert.That(b.GetDrawMode(), Is.EqualTo(mode));
                AssertColor(b.style.color.value, colors[font], mode + " text: the theme's " + font);
                Assert.That(b.StyleBoxFor(mode), Is.SameAs(UiButton.DEFAULT_STYLES[box]), mode + ": the theme's " + box + " box");
                AssertColor(b.IconColorFor(mode), colors[icon], mode + " icon: the theme's " + icon);
            }
            Look(UiButton.DrawMode.Normal, "font_color", "normal", "icon_normal_color");
            b.SetPointerStatus(true, false, false);
            Look(UiButton.DrawMode.Hover, "font_hover_color", "hover", "icon_hover_color");
            b.ButtonPressed = true;
            Look(UiButton.DrawMode.HoverPressed, "font_hover_pressed_color", "pressed", "icon_hover_pressed_color");
            b.SetPointerStatus(false, false, false);
            Look(UiButton.DrawMode.Pressed, "font_pressed_color", "pressed", "icon_pressed_color");
            b.ButtonPressed = false;
            b.Disabled = true;
            Look(UiButton.DrawMode.Disabled, "font_disabled_color", "disabled", "icon_disabled_color");

            // an override of one item leaves the others to the theme: no fall back to the button's font_color or
            // normal box (glyph_button, close_button and the step buttons set no disabled box or font colour)
            var c = new UiButton { ToggleMode = true };
            var normal = new StyleBoxFlat();
            c.AddThemeStyleboxOverride("normal", normal);
            c.AddThemeColorOverride("font_color", Color.red);
            c.AddThemeColorOverride("icon_pressed_color", Color.green);
            AssertColor(c.style.color.value, Color.red, "the override");
            Assert.That(c.StyleBoxFor(UiButton.DrawMode.Normal), Is.SameAs(normal));
            c.Disabled = true;
            AssertColor(c.style.color.value, colors["font_disabled_color"], "disabled: the theme's font_disabled_color, not font_color");
            Assert.That(c.StyleBoxFor(UiButton.DrawMode.Disabled), Is.SameAs(UiButton.DEFAULT_STYLES["disabled"]), "disabled: the theme's box, not normal");
            c.Disabled = false;
            c.ButtonPressed = true;
            c.SetPointerStatus(true, false, false);
            AssertColor(c.IconColorFor(UiButton.DrawMode.HoverPressed), colors["icon_hover_pressed_color"], "hover_pressed: the theme's icon colour, not icon_pressed_color");
            AssertColor(c.style.color.value, colors["font_hover_pressed_color"], "hover_pressed: the theme's font colour, not font_color");
        }

        [Test]
        public void AButtonIsPaddedByItsDrawModesBox()
        {
            // Godot's minimum size of a toggle Button with no text and these overrides, in each draw mode: the
            // content margins of the mode's box (the theme's where the button has none), as UiButton's padding
            var g = ButtonTheme();
            var overrides = Golden.Obj(g["min_size_overrides"]);
            var sizes = Golden.Obj(g["min_size"]);
            var b = new UiButton { ToggleMode = true };
            foreach (var pair in overrides)
            {
                var m = Golden.List(pair.Value);
                b.AddThemeStyleboxOverride(pair.Key, new StyleBoxFlat
                {
                    ContentMarginLeft = Golden.F(m[0]), ContentMarginTop = Golden.F(m[1]),
                    ContentMarginRight = Golden.F(m[2]), ContentMarginBottom = Golden.F(m[3]),
                });
            }
            b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            int checkedModes = 0;
            void Size(UiButton.DrawMode mode, string name)
            {
                Assert.That(b.GetDrawMode(), Is.EqualTo(mode), name);
                var size = Golden.List(sizes[name]);
                Assert.That(b.style.paddingLeft.value.value + b.style.paddingRight.value.value, Is.EqualTo(Golden.F(size[0])).Within(EPS), name + " across");
                Assert.That(b.style.paddingTop.value.value + b.style.paddingBottom.value.value, Is.EqualTo(Golden.F(size[1])).Within(EPS), name + " down");
                checkedModes++;
            }
            Size(UiButton.DrawMode.Normal, "normal");
            b.SetPointerStatus(true, false, false);
            Size(UiButton.DrawMode.Hover, "hover");
            b.ButtonPressed = true;
            Size(UiButton.DrawMode.HoverPressed, "hover_pressed");
            b.SetPointerStatus(false, false, false);
            Size(UiButton.DrawMode.Pressed, "pressed");
            b.ButtonPressed = false;
            b.Disabled = true;
            Size(UiButton.DrawMode.Disabled, "disabled");
            Assert.That(checkedModes, Is.EqualTo(sizes.Count), "every draw mode the golden has");
        }

        [Test]
        public void AFlatButtonDrawsNoBoxButIsPaddedByIt()
        {
            // Button.flat (voice_buttons.gd's mode items, room_page.gd's RoomStartWhy): the draw mode's box, the
            // default theme's too, is not drawn; its content margins still pad the button
            var b = new UiButton();
            Assert.That(b.DrawnStyleBox(UiButton.DrawMode.Normal), Is.SameAs(UiButton.DEFAULT_STYLES["normal"]), "not flat: the theme's box is drawn");
            b.Flat = true;
            foreach (UiButton.DrawMode mode in Enum.GetValues(typeof(UiButton.DrawMode)))
            {
                Assert.That(b.DrawnStyleBox(mode), Is.Null, mode + ": a flat button draws no box");
                Assert.That(b.StyleBoxFor(mode), Is.Not.Null, mode + ": it still has one");
            }
            Assert.That(b.style.paddingLeft.value.value + b.style.paddingRight.value.value, Is.EqualTo(8f).Within(EPS), "padded by the theme's normal box");
            b.Disabled = true;
            Assert.That(b.DrawnStyleBox(UiButton.DrawMode.Disabled), Is.Null, "disabled and flat: no box");
            Assert.That(b.style.paddingTop.value.value + b.style.paddingBottom.value.value, Is.EqualTo(8f).Within(EPS), "padded by the theme's disabled box");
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

        /// <summary>A StyleBox that is neither flat nor empty (Godot's base StyleBox: it draws nothing).</summary>
        sealed class BareBox : StyleBox { }

        [Test]
        public void ALabelTakesAnyStyleBoxAndNeverThrows()
        {
            // ui.gd chamfer as a room's rule tag gets it (slot_panel.gd rules_strip): a cut corner, drawn under the text
            var tag = UiKit.Label("FIRST TO 5", 17, UiKit.INK, "heavy");
            StyleBoxFlat cut = UiKit.Chamfer(UiKit.ACCENT, 5, 0, Color.clear, 12f);
            Assert.That(UiKit.IsPlainBox(cut), Is.False);
            Assert.DoesNotThrow(() => UiKit.SetLabelStyle(tag, cut));
            Assert.That(UiKit.LabelStyle(tag), Is.SameAs(cut));
            Assert.That(tag.style.backgroundColor.value, Is.EqualTo(Color.clear), "the box is drawn, not the background");
            Assert.That(UiKit.DrawsLabelBox(tag), Is.True);
            Assert.That(tag.style.paddingLeft.value.value, Is.EqualTo(cut.GetMargin(StyleBox.Side.Left)));
            // a border, round corners, a skew and no centre: drawn as well
            StyleBoxFlat ring = UiKit.Box(UiKit.BLUE, 8, 2, Color.white, 6f);
            ring.Skew = new Vector2(0.2f, 0f);
            ring.DrawCenter = false;
            Assert.DoesNotThrow(() => UiKit.SetLabelStyle(tag, ring));
            Assert.That(UiKit.LabelStyle(tag), Is.SameAs(ring));
            Assert.That(UiKit.DrawsLabelBox(tag), Is.True);
            // a plain box again: the background colour, nothing drawn
            StyleBoxFlat plain = UiKit.Box(new Color(0f, 0f, 0f, 0.5f), 0, 0, Color.clear, 8f);
            Assert.That(UiKit.IsPlainBox(plain), Is.True);
            UiKit.SetLabelStyle(tag, plain);
            Assert.That(tag.style.backgroundColor.value, Is.EqualTo(new Color(0f, 0f, 0f, 0.5f)));
            Assert.That(UiKit.DrawsLabelBox(tag), Is.False);
            // neither flat nor empty: nothing drawn, its margins kept
            var bare = new BareBox { ContentMarginLeft = 3f };
            Assert.DoesNotThrow(() => UiKit.SetLabelStyle(tag, bare));
            Assert.That(tag.style.backgroundColor.value, Is.EqualTo(Color.clear));
            Assert.That(tag.style.paddingLeft.value.value, Is.EqualTo(3f));
            Assert.That(UiKit.DrawsLabelBox(tag), Is.False);
            // null changes nothing (Godot's ERR_FAIL_COND), and no label is no work
            Assert.DoesNotThrow(() => UiKit.SetLabelStyle(tag, null));
            Assert.That(UiKit.LabelStyle(tag), Is.SameAs(bare));
            Assert.DoesNotThrow(() => UiKit.SetLabelStyle(null, cut));
        }

        [Test]
        public void TheRoomsRuleTagsDrawTheirCutBoxes()
        {
            VisualElement strip = null;
            Assert.DoesNotThrow(() => strip = SlotPanel.RulesStrip(new GDict { { "name", "FRIDAY CUP" } }, false));
            var first = strip.Q<Label>("RuleTag_0");
            Assert.That(first, Is.Not.Null);
            Assert.That(first.text, Is.EqualTo("FIRST TO 5"));
            Assert.That(UiKit.DrawsLabelBox(first), Is.True, "its chamfer under the text");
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
