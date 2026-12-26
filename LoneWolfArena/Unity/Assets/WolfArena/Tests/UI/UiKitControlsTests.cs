using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// UiKit part 2 (scripts/ui.gd, pin 19eeff1) against Goldens/UI/ui_kit.json: each kit call's tree as Godot 4.7.2
    /// builds it (classes, stored properties, theme overrides, names, meta, children, tap sounds), the slider grip's
    /// pixels ("knob"), and what the controls do: the segmented group, the sliders and the stepper (Godot's Range and
    /// Slider), the draw signals' shapes, the tooltip's place, the scroll bar's sizes and the touch scroll (Godot's
    /// ScrollContainer, frame by frame).
    /// </summary>
    public partial class UiKitTests
    {
        // ------------------------------------------------------------------ a whole tree

        /// <summary>The Godot class a port element stands for.</summary>
        internal static string GodotClassOf(VisualElement e)
        {
            switch (e)
            {
                case UiLineEdit _: return "LineEdit";
                case UiGrid _: return "GridContainer";
                case UiPanelBox _: return "Panel";
                case UiSlider _: return "HSlider";
                case UiButton _: return "Button";
                case UiRichText _: return "RichTextLabel";
                case Label _: return "Label";
                case UiBox box: return box.Vertical ? "VBoxContainer" : "HBoxContainer";
                case UiPanel _: return "PanelContainer";
                case UiScroll _: return "ScrollContainer";
                case UiScrollBar _: return "VScrollBar";
                case UiTextureRect _: return "TextureRect";
                case UiColorRect _: return "ColorRect";
                case UiBlurShade _: return "ColorRect";
                case Canvas2D _: return "Control";      // a Control that draws in its draw signal
                case UiCenter _: return "CenterContainer";
                case SettingsPanel _: return "Control";
                case HudQuestion _: return "Control";   // hud_question.gd: class_name HudQuestion extends Control
                default: return e.GetType() == typeof(VisualElement) ? "Control" : e.GetType().Name;
            }
        }

        /// <summary>A kit call's tree as Godot built it, node by node; then one tap on each button for its sound,
        /// after the whole tree (as the golden took them: a tap on a toggle changes its group).</summary>
        void AssertNode(VisualElement e, Dictionary<string, object> g, string what)
        {
            var taps = new List<(UiButton button, Dictionary<string, object> golden, string what)>();
            AssertTree(e, g, what, taps);
            foreach (var t in taps) AssertTapSound(t.button, t.golden, t.what);
        }

        void AssertTree(VisualElement e, Dictionary<string, object> g, string what, List<(UiButton, Dictionary<string, object>, string)> taps)
        {
            string cls = (string)g["class"];
            Assert.That(GodotClassOf(e), Is.EqualTo(cls), what + ": the port's " + cls);
            if (cls == "Label")
            {
                AssertLabel(e, g, what);
                return;
            }
            if (cls == "Button")
            {
                AssertButton((UiButton)e, g, what, false);
                taps.Add(((UiButton)e, g, what));
                return;
            }
            if (g.TryGetValue("name", out var nm)) Assert.That(e.name, Is.EqualTo((string)nm), what + " name");
            var props = g.TryGetValue("props", out var p) ? Golden.Obj(p) : new Dictionary<string, object>();
            int boxes = 0, icons = 0;
            bool fullRect = false;
            foreach (var pair in props)
            {
                string at = what + " " + pair.Key;
                if (ControlProp(e, pair.Key, pair.Value, at)) continue;
                const string STYLES = "theme_override_styles/", ICONS = "theme_override_icons/";
                if (pair.Key.StartsWith(STYLES, StringComparison.Ordinal))
                {
                    string name = pair.Key.Substring(STYLES.Length);
                    var box = e is UiSlider s ? s.GetThemeStyleboxOverride(name)
                        : e is UiScrollBar sb ? sb.GetThemeStyleboxOverride(name)
                        : e is UiPanel panel && name == "panel" ? panel.Panel : null;
                    Assert.That(box, Is.Not.Null, at);
                    AssertStyleBox(box, Golden.Obj(pair.Value), at);
                    if (e is UiPanel up) AssertPadding(up, at);
                    boxes++;
                    continue;
                }
                if (pair.Key.StartsWith(ICONS, StringComparison.Ordinal))
                {
                    AssertImageTexture(((UiSlider)e).GetThemeIconOverride(pair.Key.Substring(ICONS.Length)), pair.Value, at);
                    icons++;
                    continue;
                }
                switch (cls + " " + pair.Key)
                {
                    case "HBoxContainer theme_override_constants/separation":
                    case "VBoxContainer theme_override_constants/separation":
                        Assert.That(((UiBox)e).HasSeparationOverride, Is.True, at);
                        Assert.That(((UiBox)e).Separation, Is.EqualTo(Golden.I(pair.Value)), at);
                        break;
                    case "HBoxContainer alignment":
                    case "VBoxContainer alignment":
                        Assert.That(((UiBox)e).Alignment.ToString(), Is.EqualTo((string)pair.Value), at);
                        break;
                    case "HSlider value": Assert.That(((UiSlider)e).Value, Is.EqualTo(Golden.Num(pair.Value)), at); break;
                    case "HSlider min_value": Assert.That(((UiSlider)e).MinValue, Is.EqualTo(Golden.Num(pair.Value)), at); break;
                    case "HSlider max_value": Assert.That(((UiSlider)e).MaxValue, Is.EqualTo(Golden.Num(pair.Value)), at); break;
                    case "HSlider step": Assert.That(((UiSlider)e).Step, Is.EqualTo(Golden.Num(pair.Value)), at); break;
                    case "ColorRect color":
                        Assert.That(e, Is.InstanceOf<UiColorRect>(), at);
                        AssertColor(((UiColorRect)e).Color, pair.Value, at);
                        break;
                    case "ColorRect material": AssertBlurMaterial(e, pair.Value, at); break;
                    case "TextureRect texture": AssertTexture(((UiTextureRect)e).Texture, pair.Value, at); break;
                    case "TextureRect modulate":
                        AssertColor(((UiTextureRect)e).Modulate, pair.Value, at);
                        AssertColor(e.style.unityBackgroundImageTintColor.value, pair.Value, at + " (the tint it is drawn with)");
                        break;
                    case "TextureRect expand_mode":
                        // EXPAND_IGNORE_SIZE: the texture does not size the rect (a background image never does)
                        Assert.That((string)pair.Value, Is.EqualTo("Ignore Size"), at);
                        break;
                    case "TextureRect stretch_mode":
                        Assert.That((string)pair.Value, Is.EqualTo("Keep Aspect Centered"), at);
                        Assert.That(e.style.backgroundSize.value.sizeType, Is.EqualTo(BackgroundSizeType.Contain), at + ": the whole texture, as big as fits");
                        Assert.That(e.style.backgroundPositionX.value.keyword, Is.EqualTo(BackgroundPositionKeyword.Center), at + ": in the middle");
                        Assert.That(e.style.backgroundPositionY.value.keyword, Is.EqualTo(BackgroundPositionKeyword.Center), at + ": in the middle");
                        Assert.That(e.style.backgroundRepeat.value.x, Is.EqualTo(Repeat.NoRepeat), at + ": once");
                        Assert.That(e.style.backgroundRepeat.value.y, Is.EqualTo(Repeat.NoRepeat), at + ": once");
                        break;
                    case "TextureRect texture_filter":
                        // TEXTURE_FILTER_LINEAR_WITH_MIPMAPS: the copy has mipmaps and is filtered between them (UiImport)
                        Assert.That((string)pair.Value, Is.EqualTo("Linear Mipmap"), at);
                        var tex = ((UiTextureRect)e).Texture;
                        Assert.That(tex.mipmapCount, Is.GreaterThan(1), at + ": mipmaps");
                        Assert.That(tex.filterMode, Is.EqualTo(FilterMode.Trilinear), at + ": linear, between mipmaps too");
                        break;
                    case "ScrollContainer scroll_deadzone": Assert.That(((UiScroll)e).ScrollDeadzone, Is.EqualTo(Golden.I(pair.Value)), at); break;
                    case "VScrollBar use_parent_material":
                        // (Godot draws a ScrollContainer's bars with the container's material; the port draws no materials)
                        Assert.That((bool)pair.Value, Is.True, at);
                        break;
                    case "Control anchor_right":
                    case "Control anchor_bottom":
                        Assert.That(Golden.F(pair.Value), Is.EqualTo(1f), at);
                        fullRect = true;
                        break;
                    default: Assert.Fail(at + ": Godot set it, the port does not check it"); break;
                }
            }
            // what the golden does not list is the class's default
            switch (e)
            {
                case UiBox box:
                    if (!props.ContainsKey("theme_override_constants/separation"))
                        Assert.That(box.HasSeparationOverride, Is.False, what + ": the theme's separation (" + UiBox.DEFAULT_SEPARATION + ")");
                    if (!props.ContainsKey("alignment")) Assert.That(box.Alignment, Is.EqualTo(UiBox.AlignmentMode.Begin), what + " alignment");
                    break;
                case UiSlider s:
                    Assert.That(s.StyleboxOverrides.Count, Is.EqualTo(boxes), what + ": the StyleBox overrides Godot has, no more");
                    Assert.That(s.IconOverrides.Count, Is.EqualTo(icons), what + ": the icon overrides Godot has, no more");
                    if (!props.ContainsKey("min_value")) Assert.That(s.MinValue, Is.EqualTo(0.0), what + " min_value");
                    if (!props.ContainsKey("max_value")) Assert.That(s.MaxValue, Is.EqualTo(100.0), what + " max_value");
                    if (!props.ContainsKey("step")) Assert.That(s.Step, Is.EqualTo(1.0), what + " step");
                    if (!props.ContainsKey("value")) Assert.That(s.Value, Is.EqualTo(0.0), what + " value");
                    break;
                case UiScrollBar sb:
                    Assert.That(sb.StyleboxOverrides.Count, Is.EqualTo(boxes), what + ": the StyleBox overrides Godot has, no more");
                    break;
                case UiScroll sc:
                    if (!props.ContainsKey("scroll_deadzone")) Assert.That(sc.ScrollDeadzone, Is.EqualTo(0), what + " scroll_deadzone");
                    break;
                case UiColorRect r:
                    if (!props.ContainsKey("color")) AssertColor(r.Color, Color.white, what + " color");
                    break;
            }
            if (fullRect) AssertFullRect(e, what);
            ControlDefaults(e, cls, props, what);
            // meta: a node of the tree (stepper's "slider")
            var meta = g.TryGetValue("meta", out var m) ? Golden.Obj(m) : new Dictionary<string, object>();
            foreach (var pair in meta)
            {
                var held = UiLayout.GetMeta(e, pair.Key) as VisualElement;
                Assert.That(held, Is.Not.Null, what + " meta " + pair.Key);
                Assert.That(e.Contains(held), Is.True, what + " meta " + pair.Key + ": a node of its tree");
                Assert.That(GodotClassOf(held), Is.EqualTo((string)Golden.Obj(pair.Value)["node"]), what + " meta " + pair.Key);
            }
            // children (a ScrollContainer's: its content; Godot leaves the bars out)
            var kids = g.TryGetValue("children", out var k) ? Golden.List(k) : new List<object>();
            Assert.That(e.childCount, Is.EqualTo(kids.Count), what + " children");
            for (int i = 0; i < kids.Count; i++) AssertTree(e[i], Golden.Obj(kids[i]), what + "/" + i, taps);
        }

        /// <summary>A PanelContainer's children sit inside its StyleBox's content margins.</summary>
        internal static void AssertPadding(UiPanel p, string what)
        {
            AssertLength(p.style.paddingLeft, p.Panel.GetMargin(StyleBox.Side.Left), what + " padding left");
            AssertLength(p.style.paddingTop, p.Panel.GetMargin(StyleBox.Side.Top), what + " padding top");
            AssertLength(p.style.paddingRight, p.Panel.GetMargin(StyleBox.Side.Right), what + " padding right");
            AssertLength(p.style.paddingBottom, p.Panel.GetMargin(StyleBox.Side.Bottom), what + " padding bottom");
        }

        /// <summary>Anchors 0..1, offsets 0: the whole parent.</summary>
        internal static void AssertFullRect(VisualElement e, string what)
        {
            Assert.That(e.style.position.value, Is.EqualTo(Position.Absolute), what + " full rect");
            AssertLength(e.style.left, 0f, what + " left");
            AssertLength(e.style.top, 0f, what + " top");
            AssertLength(e.style.right, 0f, what + " right");
            AssertLength(e.style.bottom, 0f, what + " bottom");
        }

        /// <summary>A texture ui.gd made in code (the slider's grip): its size.</summary>
        internal static void AssertImageTexture(Texture2D actual, object golden, string what)
        {
            var g = Golden.Obj(golden);
            Assert.That((string)g["class"], Is.EqualTo("ImageTexture"), what);
            Assert.That(actual, Is.Not.Null, what);
            var size = Golden.List(g["texture_size"]);
            Assert.That(actual.width, Is.EqualTo(Golden.I(size[0])), what + " width");
            Assert.That(actual.height, Is.EqualTo(Golden.I(size[1])), what + " height");
        }

        /// <summary>blur_shade's ShaderMaterial: the port's UiBlurShade with the shader's `keep` (the rest of the
        /// shader, the blur of the screen under it, is UiBlurShade's snapshot), drawn opaque (COLOR.a = 1).</summary>
        internal static void AssertBlurMaterial(VisualElement e, object golden, string what)
        {
            var g = Golden.Obj(golden);
            Assert.That(e, Is.InstanceOf<UiBlurShade>(), what);
            var shade = (UiBlurShade)e;
            Assert.That(shade.Keep, Is.EqualTo(Golden.F(g["shader_parameter/keep"])).Within(1e-6f), what + " keep");
            Assert.That((string)Golden.Obj(g["shader"])["code"], Does.Contain("COLOR = vec4(c / w * keep, 1.0);"), what + ": the shader Godot ran");
            AssertColor(shade.Color, Color.white, what + ": ColorRect.color");
            AssertColor(shade.FallbackColor, new Color(0f, 0f, 0f, 1f - shade.Keep), what + ": the darkening without the blur");
        }

        // ------------------------------------------------------------------ segmented

        [Test]
        public void SegmentedIsGodots()
        {
            AssertNode(UiKit.Segmented(new[] { "LOW", "MEDIUM", "HIGH" }, 1, null), Kit("segmented([\"LOW\", \"MEDIUM\", \"HIGH\"], 1, f)"),
                "segmented([\"LOW\", \"MEDIUM\", \"HIGH\"], 1, f)");
            AssertNode(UiKit.Segmented(new[] { "OFF", "ON" }, 0, null, 16, 120f), Kit("segmented([\"OFF\", \"ON\"], 0, f, 16, 120.0)"),
                "segmented([\"OFF\", \"ON\"], 0, f, 16, 120.0)");
        }

        [Test]
        public void ASegmentKeepsOnePressedAndReportsItsIndex()
        {
            var chosen = new List<int>();
            var h = UiKit.Segmented(new[] { "LOW", "MEDIUM", "HIGH" }, 1, chosen.Add);
            var b = new List<UiButton>();
            foreach (var c in h.Children()) b.Add((UiButton)c);
            Assert.That(b[0].ButtonGroup, Is.SameAs(b[1].ButtonGroup), "one group");
            Assert.That(b[1].ButtonGroup, Is.SameAs(b[2].ButtonGroup), "one group");
            Assert.That(b[1].ButtonGroup.GetPressedButton(), Is.SameAs(b[1]), "the selected option is pressed");
            audio.Played.Clear();
            b[0].EmitPressed();
            Assert.That(b[0].ButtonPressed, Is.True, "the tapped one is pressed");
            Assert.That(b[1].ButtonPressed, Is.False, "the one before is released");
            Assert.That(b[2].ButtonPressed, Is.False);
            Assert.That(chosen, Is.EqualTo(new[] { 0 }), "on_change(idx)");
            Assert.That(audio.Played.Count, Is.EqualTo(1));
            Assert.That(audio.Played[0], Is.EqualTo(("ui_select", -6.0)));
            b[0].EmitPressed();
            Assert.That(b[0].ButtonPressed, Is.True, "a pressed segment stays pressed (allow_unpress off)");
            Assert.That(chosen, Is.EqualTo(new[] { 0, 0 }), "and reports its index again, as Godot's pressed signal");
            Assert.That(b[0].GetDrawMode(), Is.EqualTo(UiButton.DrawMode.Pressed));
            Assert.That(b[0].StyleBoxFor(b[0].GetDrawMode()), Is.SameAs(b[0].GetThemeStyleboxOverride("pressed")));
            AssertColor(b[0].style.color.value, UiKit.INK, "dark text on the light slab");
            AssertColor(b[1].style.color.value, UiKit.TEXT, "light text on the dark strip");
        }

        // ------------------------------------------------------------------ slider, styled_slider, stepper

        [Test]
        public void SlidersAreGodots()
        {
            AssertNode(UiKit.Slider(50.0, 0.0, 100.0, null), Kit("slider(50.0, 0.0, 100.0, f)"), "slider(50.0, 0.0, 100.0, f)");
            AssertNode(UiKit.StyledSlider(30.0, 0.0, 200.0), Kit("styled_slider(30.0, 0.0, 200.0)"), "styled_slider(30.0, 0.0, 200.0)");
            AssertNode(UiKit.Stepper(5.0, 1.0, 10.0, null), Kit("stepper(5.0, 1.0, 10.0, f)"), "stepper(5.0, 1.0, 10.0, f)");
        }

        [Test]
        public void ASliderValueIsAWholeStepInsideItsRange()
        {
            var s = UiKit.StyledSlider(30.0, 0.0, 200.0);
            var heard = new List<double>();
            s.ValueChanged += heard.Add;
            s.Value = 30.5;
            Assert.That(s.Value, Is.EqualTo(31.0), "rounded to the step, halves away from zero");
            s.Value = 31.2;
            Assert.That(s.Value, Is.EqualTo(31.0));
            s.Value = 500.0;
            Assert.That(s.Value, Is.EqualTo(200.0), "held at max_value");
            s.Value = -3.0;
            Assert.That(s.Value, Is.EqualTo(0.0), "held at min_value");
            s.Value = double.NaN;
            Assert.That(s.Value, Is.EqualTo(0.0), "a value that is no number is not taken");
            Assert.That(heard, Is.EqualTo(new[] { 31.0, 200.0, 0.0 }), "value_changed only when the value changed");
            Assert.That(s.GetAsRatio(), Is.EqualTo(0.0));
            s.Value = 50.0;
            Assert.That(s.GetAsRatio(), Is.EqualTo(0.25));
        }

        [Test]
        public void ASliderIsDrawnAsGodotsSlider()
        {
            var s = UiKit.StyledSlider(100.0, 0.0, 200.0);
            var size = new Vector2(280f, 44f);
            Assert.That(s.GetMinimumSize(), Is.EqualTo(new Vector2(0f, UiKit.KNOB_HEIGHT)), "the track's minimum width; the grip's height");
            Assert.That(s.TrackRect(size), Is.EqualTo(new RectInt(0, 19, 280, 6)), "the track (its 3 + 3 px content margins tall), in the middle");
            Assert.That(s.FillRect(size), Is.EqualTo(new RectInt(0, 19, 140, 6)), "the fill to the grip's middle");
            Assert.That(s.GrabberPosition(size), Is.EqualTo(new Vector2Int(132, 7)), "the grip at the value");
            s.Value = 0.0;
            Assert.That(s.FillRect(size), Is.EqualTo(new RectInt(0, 19, 8, 6)));
            Assert.That(s.GrabberPosition(size), Is.EqualTo(new Vector2Int(0, 7)));
            s.Value = 200.0;
            Assert.That(s.FillRect(size), Is.EqualTo(new RectInt(0, 19, 272, 6)));
            Assert.That(s.GrabberPosition(size), Is.EqualTo(new Vector2Int(264, 7)));
        }

        [Test]
        public void APressPutsTheGripUnderTheFingerAndADragMovesIt()
        {
            var s = UiKit.StyledSlider(30.0, 0.0, 200.0);
            var heard = new List<double>();
            s.ValueChanged += heard.Add;
            // the grip's middle under the finger: (140 - 16 / 2) / (280 - 16) = 0.5 of 0 .. 200
            s.GrabAt(140f, 280f);
            Assert.That(s.Value, Is.EqualTo(100.0));
            Assert.That(heard, Is.EqualTo(new[] { 100.0 }), "value_changed once");
            Assert.That(s.Dragging, Is.True);
            s.GrabAt(140f, 280f);
            Assert.That(heard, Is.EqualTo(new[] { 100.0, 100.0 }), "a press emits value_changed even when the value stays (Godot's)");
            // a drag of 26.4 px: 26.4 / 264 = 0.1 of the range more
            s.DragTo(166.4f, 280f);
            Assert.That(s.Value, Is.EqualTo(120.0));
            s.DragTo(1000f, 280f);
            Assert.That(s.Value, Is.EqualTo(200.0), "held at max_value");
            s.EndGrab();
            Assert.That(s.Dragging, Is.False);
            s.DragTo(140f, 280f);
            Assert.That(s.Value, Is.EqualTo(200.0), "no drag after the finger came up");
        }

        [Test]
        public void TheSliderRowsShowTheValue()
        {
            var got = new List<double>();
            var row = UiKit.Slider(50.0, 0.0, 100.0, got.Add);
            var s = (UiSlider)row[0];
            var v = (Label)row[1];
            s.Value = 75.0;
            Assert.That(v.text, Is.EqualTo("75"));
            Assert.That(got, Is.EqualTo(new[] { 75.0 }));
            var stepper = UiKit.Stepper(5.0, 1.0, 10.0, got.Add);
            var minus = (UiButton)stepper[1];
            var plus = (UiButton)stepper[3];
            var ss = (UiSlider)UiLayout.GetMeta(stepper, "slider");
            Assert.That(ss, Is.SameAs(stepper[2]));
            var shown = (Label)stepper[0];
            audio.Played.Clear();
            minus.EmitPressed();
            Assert.That(ss.Value, Is.EqualTo(4.0));
            Assert.That(shown.text, Is.EqualTo("4"));
            Assert.That(audio.Played[0], Is.EqualTo(("ui_click", -8.0)));
            ss.Value = 10.0;
            got.Clear();
            plus.EmitPressed();
            Assert.That(ss.Value, Is.EqualTo(10.0), "clampf(value + step, min, max)");
            Assert.That(got, Is.Empty, "no change, no value_changed");
            ss.Value = 1.0;
            minus.EmitPressed();
            Assert.That(ss.Value, Is.EqualTo(1.0));
            Assert.That(shown.text, Is.EqualTo("1"));
            var tenths = UiKit.Stepper(2.0, 0.0, 9.0, null, 0.5);
            ((UiButton)tenths[3]).EmitPressed();
            Assert.That(((UiSlider)tenths[2]).Value, Is.EqualTo(3.0), "a half step on a whole-step slider rounds away from zero");
            Assert.That(UiKit.IntText(-2.9), Is.EqualTo("-2"), "str(int(v)): cut toward zero");
        }

        [Test]
        public void TheKnobIsGodotsPixels()
        {
            var knob = Golden.Obj(Golden.Load("ui_kit.json")["knob"]);
            Assert.That(knob.Count, Is.EqualTo(2), "the white grip and the highlighted one");
            foreach (var c in new[] { Color.white, new Color(1f, 0.95f, 0.8f) })
            {
                string key = UiKit.ToHtml(c);
                Assert.That(knob.ContainsKey(key), Is.True, "Color.to_html: " + key);
                var rows = Golden.List(Golden.Obj(knob[key])["rows"]);
                Assert.That(rows.Count, Is.EqualTo(UiKit.KNOB_HEIGHT));
                var image = UiKit.KnobImage(c);
                var tex = UiKit.KnobTexture(c);
                Assert.That(UiKit.KnobTexture(c), Is.SameAs(tex), "made once per colour");
                Assert.That(tex.width, Is.EqualTo(UiKit.KNOB_WIDTH));
                Assert.That(tex.height, Is.EqualTo(UiKit.KNOB_HEIGHT));
                Assert.That(tex.mipmapCount, Is.EqualTo(1));
                Assert.That(tex.filterMode, Is.EqualTo(FilterMode.Bilinear), "Godot's canvas filter: linear");
                Assert.That(tex.wrapMode, Is.EqualTo(TextureWrapMode.Clamp));
                var pixels = tex.GetPixels32();
                for (int y = 0; y < UiKit.KNOB_HEIGHT; y++)
                {
                    var cells = ((string)rows[y]).Split(' ');
                    Assert.That(cells.Length, Is.EqualTo(UiKit.KNOB_WIDTH));
                    for (int x = 0; x < UiKit.KNOB_WIDTH; x++)
                    {
                        string at = key + " (" + x + ", " + y + ")";
                        Assert.That(Hex(image[y * UiKit.KNOB_WIDTH + x]), Is.EqualTo(cells[x]), at);
                        Assert.That(Hex(pixels[(UiKit.KNOB_HEIGHT - 1 - y) * UiKit.KNOB_WIDTH + x]), Is.EqualTo(cells[x]), at + ": the texture's rows go up");
                    }
                }
            }
        }

        static string Hex(Color32 c) => c.r.ToString("x2", CultureInfo.InvariantCulture) + c.g.ToString("x2", CultureInfo.InvariantCulture)
            + c.b.ToString("x2", CultureInfo.InvariantCulture) + c.a.ToString("x2", CultureInfo.InvariantCulture);

        [Test]
        public void ToHtmlIsGodots()
        {
            Assert.That(UiKit.ToHtml(Color.white), Is.EqualTo("ffffffff"));
            Assert.That(UiKit.ToHtml(new Color(1f, 0.95f, 0.8f)), Is.EqualTo("fff2ccff"));
            Assert.That(UiKit.ToHtml(new Color(0f, 0f, 0f, 0.5f)), Is.EqualTo("00000080"), "127.5 rounds up");
            Assert.That(UiKit.ToHtml(new Color(2f, -1f, 0.5f, 1f)), Is.EqualTo("ff0080ff"), "clamped");
        }

        // ------------------------------------------------------------------ row, plate_row, section

        [Test]
        public void RowsAreGodots()
        {
            AssertNode(UiKit.Row("SOUND", new VisualElement()), Kit("row(\"SOUND\", Control.new())"), "row(\"SOUND\", Control.new())");
            AssertNode(UiKit.Row("SOUND", new VisualElement(), 200f), Kit("row(\"SOUND\", Control.new(), 200.0)"), "row(\"SOUND\", Control.new(), 200.0)");
            AssertNode(UiKit.PlateRow("MUSIC", new VisualElement()), Kit("plate_row(\"MUSIC\", Control.new())"), "plate_row(\"MUSIC\", Control.new())");
            AssertNode(UiKit.PlateRow("MUSIC", new VisualElement(), "The lobby's music.", 320f),
                Kit("plate_row(\"MUSIC\", Control.new(), \"The lobby's music.\", 320.0)"), "plate_row(\"MUSIC\", ..., 320.0)");
        }

        [Test]
        public void SectionsAreGodots()
        {
            AssertNode(UiKit.Section("graphics"), Kit("section(\"graphics\")"), "section(\"graphics\")");
            AssertNode(UiKit.Section("Basic", 32), Kit("section(\"Basic\", 32)"), "section(\"Basic\", 32)");
        }

        // ------------------------------------------------------------------ help_button, show_tooltip

        [Test]
        public void TheHelpButtonIsGodots()
        {
            const string CALL = "help_button(\"What this page does.\")";
            var b = UiKit.HelpButton("What this page does.");
            AssertNode(b, Kit(CALL), CALL);
            // the "?" (Godot: HudDraw.text in the draw signal, heavy, 0.6 of the square, TEXT, in its middle)
            var glyph = b.Q<Label>("Glyph");
            Assert.That(glyph, Is.Not.Null);
            Assert.That(glyph.text, Is.EqualTo("?"));
            Assert.That(glyph.style.fontSize.value.value, Is.EqualTo(21f), "int(36 * 0.6)");
            AssertFont(glyph, new Dictionary<string, object> { { "kind", "heavy" } }, "the glyph");
            AssertColor(glyph.style.color.value, UiKit.TEXT, "the glyph");
            Assert.That(glyph.style.unityTextAlign.value, Is.EqualTo(TextAnchor.MiddleCenter));
            Assert.That(glyph.pickingMode, Is.EqualTo(PickingMode.Ignore), "the button takes the tap");
            AssertFullRect(glyph, "the glyph");
        }

        [Test]
        public void TheHelpSquareIsDrawnAsGodots()
        {
            var b = UiKit.HelpButton("x");
            var ci = new PolyCanvas();
            void Check(Color fill, Color border, string what)
            {
                ci.Clear();
                UiKit.DrawHelp(b, ci, new Vector2(56f, 56f), 36f);
                Assert.That(ci.Ops.Count, Is.EqualTo(2), what);
                Assert.That(ci.Ops[0].Kind, Is.EqualTo(PolyCanvas.OpKind.Rect), what + ": the square");
                AssertOpPoints(ci, 0, new[] { new Vector2(10f, 10f), new Vector2(46f, 10f), new Vector2(46f, 46f), new Vector2(10f, 46f) }, what);
                AssertColor(ci.Ops[0].Color, fill, what + " fill");
                Assert.That(ci.Ops[1].Kind, Is.EqualTo(PolyCanvas.OpKind.Polyline), what + ": its border");
                AssertOpPoints(ci, 1, new[] { new Vector2(10f, 10f), new Vector2(46f, 10f), new Vector2(46f, 46f), new Vector2(10f, 46f), new Vector2(10f, 10f) }, what);
                Assert.That(ci.Ops[1].Width, Is.EqualTo(1f), what + " border width");
                AssertColor(ci.Ops[1].Color, border, what + " border");
            }
            Check(UiColor.WithAlpha(UiKit.CARD, 0.95f), new Color(1f, 1f, 1f, 0.3f), "normal");
            b.SetPointerStatus(true, false, false);
            Check(UiColor.WithAlpha(UiColor.Lightened(UiKit.CARD, 0.1f), 0.95f), new Color(1f, 1f, 1f, 0.3f), "under the pointer");
            b.SetPointerStatus(true, true, true);
            Check(UiColor.WithAlpha(UiKit.ACCENT, 0.35f), UiKit.ACCENT_LINE, "held");
        }

        static void AssertOpPoints(PolyCanvas ci, int op, Vector2[] expected, string what)
        {
            var o = ci.Ops[op];
            Assert.That(o.Count, Is.EqualTo(expected.Length), what + " op " + op + ": points");
            for (int i = 0; i < expected.Length; i++)
            {
                Assert.That(ci.Points[o.Start + i].x, Is.EqualTo(expected[i].x).Within(1e-4f), what + " op " + op + " point " + i + " x");
                Assert.That(ci.Points[o.Start + i].y, Is.EqualTo(expected[i].y).Within(1e-4f), what + " op " + op + " point " + i + " y");
            }
        }

        static readonly Regex AT_RECT = new Regex(@"P: \(([-0-9.]+), ([-0-9.]+)\), S: \(([-0-9.]+), ([-0-9.]+)\)");

        static Vector2 Vec(object o)
        {
            var l = Golden.List(o);
            return new Vector2(Golden.F(l[0]), Golden.F(l[1]));
        }

        [Test]
        public void TheTooltipIsGodots()
        {
            var cases = Kit("show_tooltip(at, \"What this page does.\")");
            Assert.That(cases.Count, Is.EqualTo(2), "under a control near the top, over one near the bottom");
            foreach (var pair in cases)
            {
                var g = Golden.Obj(pair.Value);
                string what = "show_tooltip(" + pair.Key + ")";
                // the layer: Godot's CanvasLayer 90, the port's element on the panel's root after every scene's UI
                Assert.That((string)g["class"], Is.EqualTo("CanvasLayer"), what);
                Assert.That(Golden.I(Golden.Obj(g["props"])["layer"]), Is.EqualTo(UiKit.TOOLTIP_LAYER), what);
                var layer = UiKit.ShowTooltip(new VisualElement(), "What this page does.");
                Assert.That(layer.name, Is.EqualTo((string)g["name"]), what);
                Assert.That(layer.pickingMode, Is.EqualTo(PickingMode.Ignore), what + ": the layer itself takes no touch");
                AssertFullRect(layer, what + " layer");
                var layerKids = Golden.List(g["children"]);
                Assert.That(layer.childCount, Is.EqualTo(layerKids.Count), what + " children");
                // the catcher and the tip (its offsets: where show_tooltip put it, checked below)
                var catcher = Golden.Obj(layerKids[0]);
                var tipG = Golden.Obj(Golden.List(catcher["children"])[0]);
                var tipProps = new Dictionary<string, object>(Golden.Obj(tipG["props"]));
                var offsets = new Dictionary<string, float>();
                foreach (var side in new[] { "offset_left", "offset_top", "offset_right", "offset_bottom" })
                {
                    offsets[side] = Golden.F(tipProps[side]);
                    tipProps.Remove(side);
                }
                var tipNoOffsets = new Dictionary<string, object>(tipG) { ["props"] = tipProps };
                var catcherG = new Dictionary<string, object>(catcher) { ["children"] = new List<object> { tipNoOffsets } };
                AssertNode(layer[0], catcherG, what + " catcher");
                var tip = (UiPanel)layer[0][0];
                Assert.That(tip.style.position.value, Is.EqualTo(Position.Absolute), what + ": placed by position");
                Assert.That(tip.style.visibility.value, Is.EqualTo(Visibility.Hidden), what + ": hidden until its size is known and it is placed");
                // the place: under `at`, or over it when it does not fit below, 8 px inside the 1280 x 720 screen
                var r = AT_RECT.Match(pair.Key);
                Assert.That(r.Success, Is.True, pair.Key);
                float F(int i) => (float)double.Parse(r.Groups[i].Value, NumberStyles.Float, CultureInfo.InvariantCulture);
                var at = new Rect(F(1), F(2), F(3), F(4));
                var tipSize = Vec(g["tip_min_size"]);
                var pos = UiKit.TooltipPosition(at, new Vector2(1280f, 720f), tipSize);
                var godot = Vec(g["tip_position"]);
                Assert.That(pos.x, Is.EqualTo(godot.x).Within(1e-4f), what + " x");
                Assert.That(pos.y, Is.EqualTo(godot.y).Within(1e-4f), what + " y");
                Assert.That(offsets["offset_left"], Is.EqualTo(pos.x).Within(1e-4f), what + " offset_left");
                Assert.That(offsets["offset_top"], Is.EqualTo(pos.y).Within(1e-4f), what + " offset_top");
                Assert.That(offsets["offset_right"] - offsets["offset_left"], Is.EqualTo(tipSize.x).Within(1e-4f), what + ": as wide as its minimum");
                Assert.That(offsets["offset_bottom"] - offsets["offset_top"], Is.EqualTo(tipSize.y).Within(1e-4f), what + ": as tall as its minimum");
            }
            // the rule's edges: kept 8 px inside on the left; over the control and 8 px from the top at worst
            Assert.That(UiKit.TooltipPosition(new Rect(2f, 100f, 56f, 56f), new Vector2(1280f, 720f), new Vector2(448f, 40f)).x, Is.EqualTo(8f));
            Assert.That(UiKit.TooltipPosition(new Rect(100f, 20f, 56f, 680f), new Vector2(1280f, 720f), new Vector2(448f, 40f)).y, Is.EqualTo(8f));
        }

        [Test]
        public void AHelpTapOpensTheTooltipOverEverythingAndATapClosesIt()
        {
            var g = Kit("help_button(\"What this page does.\")");
            var host = new GameObject("SceneEntry");
            VisualElement top = null;
            try
            {
                var doc = UiRoot.Create(host.transform, fonts);
                var root = doc.rootVisualElement;
                Assert.That(root.panel, Is.Not.Null, "the document is on its panel");
                top = root.panel.visualTree;
                var b = UiKit.HelpButton("What this page does.");
                root.Add(b);
                audio.Played.Clear();
                b.EmitPressed();
                Assert.That(audio.Played[0], Is.EqualTo(("ui_click", -4.0)), "the click first");
                var tip = top.Q<VisualElement>((string)g["tap_opens"]);
                Assert.That(tip, Is.Not.Null, "a tap opens " + g["tap_opens"]);
                Assert.That(tip.hierarchy.parent, Is.SameAs(top), "on the panel's root");
                Assert.That(top.hierarchy.IndexOf(tip), Is.EqualTo(top.hierarchy.childCount - 1), "after every scene's UI: over everything");
                Assert.That(tip.Q<Label>("HelpTipText").text, Is.EqualTo("What this page does."));
                // a tap anywhere (on the catcher that covers the screen) closes it
                using (var down = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = new Vector2(5f, 5f) }))
                {
                    down.target = tip[0];
                    tip[0].SendEvent(down);
                }
                Assert.That(tip.panel, Is.Null, "a tap closed it");
                // a tooltip goes with the "?" it belongs to (its page closed)
                b.EmitPressed();
                var again = top.Q<VisualElement>("HelpTip");
                Assert.That(again, Is.Not.Null);
                b.RemoveFromHierarchy();
                Assert.That(again.panel, Is.Null, "gone with its button");
                // the phone's back closes it, and says that there was one
                Assert.That(UiKit.CloseTooltip(root.panel), Is.False, "none is open");
                root.Add(b);
                b.EmitPressed();
                var third = top.Q<VisualElement>("HelpTip");
                Assert.That(UiKit.CloseTooltip(root.panel), Is.True);
                Assert.That(third.panel, Is.Null, "closed");
                Assert.That(UiKit.CloseTooltip(root.panel), Is.False);
                Assert.That(UiKit.CloseTooltip(null), Is.False, "a page on no panel");
            }
            finally
            {
                if (top != null)
                    for (var left = top.Q<VisualElement>("HelpTip"); left != null; left = top.Q<VisualElement>("HelpTip"))
                        left.RemoveFromHierarchy();
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        // ------------------------------------------------------------------ style_scroll, drag_scroll

        [Test]
        public void TheStyledScrollBarIsGodots()
        {
            var sc = new UiScroll();
            UiKit.StyleScroll(sc);
            const string CALL = "style_scroll(ScrollContainer.new()): its vertical scroll bar";
            AssertNode(sc.GetVScrollBar(), Kit(CALL), CALL);
            Assert.That(sc.GetVScrollBar().GetCombinedMinimumSize(), Is.EqualTo(new Vector2(8f, 0f)),
                "8 px wide: the custom minimum (the track's 3 + 3 px margins are less), no grip minimum");
        }

        [Test]
        public void TheScrollBarIsGodots()
        {
            var sc = new UiScroll();
            var bar = sc.GetVScrollBar();
            Assert.That(bar.GetCombinedMinimumSize(), Is.EqualTo(new Vector2(8f, 8f)), "Godot's default theme: an 8 px bar, an 8 px grip");
            UiKit.StyleScroll(sc);
            bar.SetRange(1000.0, 300.0);
            bar.Value = 350.0;
            Assert.That(bar.AreaSize(300f), Is.EqualTo(300.0));
            Assert.That(bar.GrabberSize(300f), Is.EqualTo(90.0).Within(1e-9), "page / range of the bar");
            Assert.That(bar.GrabberOffset(300f), Is.EqualTo(105.0).Within(1e-9), "at the value");
            Assert.That(bar.GrabberRect(new Vector2(8f, 300f)), Is.EqualTo(new Rect(0f, 105f, 8f, 90f)));
            Assert.That(bar.GrabberStyleName, Is.EqualTo("grabber"));
            bar.Value = 900.0;
            Assert.That(bar.Value, Is.EqualTo(700.0), "held at max - page");
            bar.Value = 350.0;
            bar.PressAt(10f, 300f);
            Assert.That(bar.Value, Is.EqualTo(50.0), "a press above the grip: a page up");
            bar.PressAt(290f, 300f);
            Assert.That(bar.Value, Is.EqualTo(350.0), "below it: a page down");
            bar.PressAt(150f, 300f);
            Assert.That(bar.Dragging, Is.True, "on the grip: a drag");
            Assert.That(bar.GrabberStyleName, Is.EqualTo("grabber_pressed"));
            bar.DragTo(180f, 300f);
            Assert.That(bar.Value, Is.EqualTo(450.0).Within(1e-9), "30 px of 300: a tenth of the range");
            bar.EndDrag();
            Assert.That(bar.Dragging, Is.False);
            Assert.That(UiLayout.GetSizeFlagsHorizontal(bar), Is.EqualTo(UiLayout.SIZE_SHRINK_BEGIN), "a VScrollBar's own size flags");
        }

        [Test]
        public void DragScrollIsGodots()
        {
            // make_ui.gd: a ScrollContainer, a VBoxContainer in it, and in that a Button, a Label, a PanelContainer
            // (Godot's .new() of each), a kit label and a kit plate row holding a Button
            var dsc = new UiScroll();
            var content = new UiBox(true);
            dsc.Add(content);
            var bare = new Label { enableRichText = false, pickingMode = PickingMode.Ignore };   // Label.new(): IGNORE
            foreach (var c in new VisualElement[] { new UiButton(), bare, new UiPanel(), UiKit.Label("ROW"), UiKit.PlateRow("ROW", new UiButton()) })
                content.Add(c);
            UiKit.DragScroll(dsc, content);
            const string CALL = "drag_scroll(sc, content) over [Button, Label, PanelContainer, label(), plate_row(..., Button)]";
            AssertNode(dsc, Kit(CALL), CALL);
        }

        /// <summary>A page whose rows are built again (SETTINGS: a short page after a long one) shows no bar of the page before, not even in
        /// its first frame, and its rows have the whole width again; a long one after a short one shows its bar at once.</summary>
        [Test]
        public void TheBarComesAndGoesInTheFrameTheRowsChange()
        {
            using var window = new GodotWindow(fonts, 1280, 720);
            var page = window.Show(new VisualElement());
            var sc = new UiScroll();
            UiKit.StyleScroll(sc);
            sc.style.width = 600f;
            sc.style.height = 300f;
            page.Add(sc);
            var rows = new UiBox(true) { Separation = 0 };
            UiLayout.SetSizeFlagsHorizontal(rows, UiLayout.SIZE_EXPAND_FILL);
            sc.Add(rows);
            sc.UpdateScrollbars();
            UiScrollBar bar = sc.GetVScrollBar();
            foreach (int n in new[] { 8, 2, 5, 3 })
            {
                rows.Clear();
                for (int i = 0; i < n; i++)
                {
                    var row = new VisualElement();
                    row.style.height = 100f;
                    rows.AddChild(row);
                }
                window.LayOut();
                bool more = n > 3;
                Assert.That(bar.resolvedStyle.display, Is.EqualTo(more ? DisplayStyle.Flex : DisplayStyle.None), n + " rows of 100 px in 300");
                Assert.That(rows.layout.width, Is.EqualTo(more ? 592f : 600f), n + " rows: beside the bar, or as wide as the page");
                Assert.That(bar.MaxValue, Is.EqualTo(n * 100.0));
                sc.ScrollVertical = 150f;
                Assert.That(sc.ScrollVertical, Is.EqualTo(more ? 150f : 0f), "nothing to scroll where all of it is there");
            }
        }

        [Test]
        public void AFingerScrollsTheListPastTheDeadZoneAndItGlidesOn()
        {
            var sc = new UiScroll();
            UiKit.DragScroll(sc, new UiBox(true));
            var bar = sc.GetVScrollBar();
            bar.SetRange(1000.0, 300.0);
            int started = 0, ended = 0;
            sc.ScrollStarted += () => started++;
            sc.ScrollEnded += () => ended++;
            const float TICK = 1f / 60f;
            sc.Press(1, new Vector2(40f, 500f));
            Assert.That(sc.Dragging, Is.True);
            sc.Move(new Vector2(40f, 495f));
            Assert.That(bar.Value, Is.EqualTo(0.0), "5 px: inside the dead zone, still a tap");
            Assert.That(started, Is.EqualTo(0));
            sc.Move(new Vector2(40f, 487f));
            Assert.That(started, Is.EqualTo(1), "13 px: past SCROLL_DEADZONE, the scroll starts");
            Assert.That(bar.Value, Is.EqualTo(8.0), "from there it follows the finger (the dead zone is not made up)");
            sc.Move(new Vector2(40f, 477f));
            Assert.That(bar.Value, Is.EqualTo(18.0));
            sc.Step(TICK);   // the speed: 18 px in a frame
            sc.Release();
            Assert.That(sc.Dragging, Is.True, "it glides on");
            sc.Step(TICK);
            Assert.That(bar.Value, Is.EqualTo(36.0).Within(1e-3), "at 1080 px/s");
            int ticks = 1;
            while (sc.Dragging && ticks < 1000)
            {
                sc.Step(TICK);
                ticks++;
            }
            Assert.That(ticks, Is.EqualTo(65), "1000 px/s less each second: 1080 px/s stops in the 65th tick");
            Assert.That(bar.Value, Is.EqualTo(610.2222).Within(0.01), "18 + the glide (sum of 1080 - k * 1000 / 60 px/s over the ticks)");
            Assert.That(ended, Is.EqualTo(1), "scroll_ended once");
        }

        [Test]
        public void AGlideStopsAtTheEndAndATouchStopsIt()
        {
            var sc = new UiScroll();
            UiKit.DragScroll(sc, new UiBox(true));
            var bar = sc.GetVScrollBar();
            bar.SetRange(1000.0, 300.0);
            const float TICK = 1f / 60f;
            bar.Value = 690.0;
            sc.Press(1, new Vector2(0f, 500f));
            sc.Move(new Vector2(0f, 470f));
            sc.Step(TICK);
            sc.Release();
            sc.Step(TICK);
            Assert.That(bar.Value, Is.EqualTo(700.0), "held at the end");
            Assert.That(sc.Dragging, Is.False, "the glide stops there");
            // a touch during a glide stops it
            bar.Value = 100.0;
            sc.Press(1, new Vector2(0f, 500f));
            sc.Move(new Vector2(0f, 470f));
            sc.Step(TICK);
            sc.Release();
            sc.Step(TICK);
            double gliding = bar.Value;
            sc.Press(2, new Vector2(0f, 300f));
            sc.Step(TICK);
            Assert.That(bar.Value, Is.EqualTo(gliding), "the new touch holds the list");
            sc.Release();
            Assert.That(sc.Dragging, Is.False, "a touch that did not move: no glide");
        }

        /// <summary>A finger goes down, `px` up in `ms` at an even speed, and comes up: how far the list has come when it
        /// stands still again, for a press 1, 5, 9 and 13 sixteenths of a frame after the frame's start. `godots` is what
        /// Godot 4.7.2's own ScrollContainer (dead zone 12) says to the same fingers: measured in the engine, a touch screen
        /// that gives 120 places a second, handed over before the frame's process (Tools/ported_from/gap_small_ui.txt).
        /// 10 px in 30 ms is a tap with a twitch: it threw the list by 58 px, and Godot's stays or comes 15 px.</summary>
        [TestCase(60, 10f, 30f, new[] { 15, 15, 0, 0 })]
        [TestCase(60, 14f, 40f, new[] { 22, 22, 8, 2 })]
        [TestCase(60, 40f, 60f, new[] { 262, 262, 256, 256 })]
        [TestCase(60, 100f, 100f, new[] { 599, 599, 608, 608 })]
        [TestCase(61, 10f, 30f, new[] { 15, 15, 0, 0 })]
        [TestCase(61, 14f, 40f, new[] { 22, 22, 2, 2 })]
        [TestCase(61, 40f, 60f, new[] { 269, 269, 264, 264 })]
        [TestCase(61, 100f, 100f, new[] { 616, 616, 625, 625 })]
        [TestCase(30, 10f, 30f, new[] { 0, 16, 5, 0 })]
        [TestCase(30, 14f, 40f, new[] { 44, 26, 16, 2 })]
        [TestCase(30, 40f, 60f, new[] { 173, 90, 167, 273 })]
        [TestCase(30, 100f, 100f, new[] { 616, 616, 608, 616 })]
        [TestCase(45, 10f, 30f, new[] { 34, 9, 9, 0 })]
        [TestCase(45, 14f, 40f, new[] { 45, 12, 15, 5 })]
        [TestCase(45, 40f, 60f, new[] { 62, 324, 324, 170 })]
        [TestCase(45, 100f, 100f, new[] { 745, 381, 381, 745 })]
        [TestCase(90, 10f, 30f, new[] { 32, 0, 0, 0 })]
        [TestCase(90, 14f, 40f, new[] { 41, 5, 2, 2 })]
        [TestCase(90, 40f, 60f, new[] { 156, 534, 162, 156 })]
        [TestCase(90, 100f, 100f, new[] { 377, 385, 1225, 377 })]
        [TestCase(120, 10f, 30f, new[] { 0, 0, 0, 0 })]
        [TestCase(120, 14f, 40f, new[] { 5, 2, 2, 2 })]
        [TestCase(120, 40f, 60f, new[] { 253, 253, 253, 253 })]
        [TestCase(120, 100f, 100f, new[] { 595, 595, 595, 595 })]
        public void AFingersSpeedThrowsTheListAsFarAsGodots(int fps, float px, float ms, int[] godots)
        {
            for (int i = 0; i < 4; i++)      // (Godot's scroll_vertical is a whole number, the rest cut off: 600 less a hair is its 599)
                Assert.That(Thrown(fps, px, ms, (4 * i + 1) / 16.0), Is.InRange(godots[i] - 0.01f, godots[i] + 1.01f), (4 * i + 1) + "/16 of a frame");
        }

        static float Thrown(int fps, float px, float ms, double phase)
        {
            const double PLACES = 1000.0 / 120.0;
            var sc = new UiScroll();
            UiKit.DragScroll(sc, new UiBox(true));
            var bar = sc.GetVScrollBar();
            bar.SetRange(4000.0, 500.0);
            bar.Value = 1000.0;
            double frame = 1000.0 / fps, down = phase * frame, up = down + ms;
            bool pressed = false, lifted = false;
            for (int n = 1; n < 2000 && !(lifted && !sc.Dragging); n++)
            {
                double now = n * frame;     // the frame hears of all that was before this
                if (!pressed && down < now)
                {
                    sc.Press(1, new Vector2(300f, 400f));
                    pressed = true;
                }
                if (pressed && !lifted)
                {
                    double at = up < now ? 1.0 : Math.Floor((now - down) / PLACES) * PLACES / ms;
                    sc.Move(new Vector2(300f, 400f - px * (float)at));
                    if (up < now)
                    {
                        sc.Release();
                        lifted = true;
                    }
                }
                sc.Step(1f / fps);
            }
            Assert.That(lifted && !sc.Dragging, Is.True, "it stands still");
            return (float)bar.Value - 1000f;
        }

        // ------------------------------------------------------------------ icon, glyph_button, close_button

        [Test]
        public void IconsAreGodots()
        {
            AssertNode(UiKit.Icon("v_settings"), Kit("icon(\"v_settings\")"), "icon(\"v_settings\")");
            AssertNode(UiKit.Icon("v_settings", 40f, UiKit.ACCENT), Kit("icon(\"v_settings\", 40.0, ACCENT)"), "icon(\"v_settings\", 40.0, ACCENT)");
        }

        [Test]
        public void GlyphButtonsAreGodots()
        {
            AssertNode(UiKit.GlyphButton("v_settings"), Kit("glyph_button(\"v_settings\")"), "glyph_button(\"v_settings\")");
            AssertNode(UiKit.GlyphButton("no_such_icon", 48f, "?"), Kit("glyph_button(\"no_such_icon\", 48.0, \"?\")"), "glyph_button(\"no_such_icon\", 48.0, \"?\")");
        }

        [Test]
        public void AGlyphIsDrawnInTheTileAsGodotsButtonDrawsIt()
        {
            var b = UiKit.GlyphButton("v_settings");
            // content 48 - 6 - 6 by 48 - 3.6 - 3.6, the icon fitted (36 x 36), then held to icon_max_width 29, centred
            var icon = b.IconRect(new Vector2(48f, 48f), UiButton.DrawMode.Normal);
            Assert.That(icon.x, Is.EqualTo(9.5f).Within(1e-4f));
            Assert.That(icon.y, Is.EqualTo(9.5f).Within(1e-4f));
            Assert.That(icon.width, Is.EqualTo(29f).Within(1e-4f));
            Assert.That(icon.height, Is.EqualTo(29f).Within(1e-4f));
            AssertColor(b.IconColorFor(UiButton.DrawMode.Normal), UiKit.TEXT, "icon normal");
            AssertColor(b.IconColorFor(UiButton.DrawMode.Hover), Color.white, "icon hover");
            AssertColor(b.IconColorFor(UiButton.DrawMode.Pressed), UiKit.ACCENT_LINE, "icon pressed");
            AssertColor(b.IconColorFor(UiButton.DrawMode.Disabled), UiButton.DEFAULT_ICON_DISABLED_COLOR, "icon disabled");
        }

        [Test]
        public void CloseButtonsAreGodots()
        {
            AssertNode(UiKit.CloseButton(), Kit("close_button()"), "close_button()");
            AssertNode(UiKit.CloseButton(60f), Kit("close_button(60.0)"), "close_button(60.0)");
            var ci = new PolyCanvas();
            UiKit.DrawCloseX(ci, new Vector2(52f, 52f));
            Assert.That(ci.Ops.Count, Is.EqualTo(2), "the X alone: the plate is the button's own box");
            float r = 52f * 0.22f;
            Assert.That(ci.Ops[0].Kind, Is.EqualTo(PolyCanvas.OpKind.Line));
            AssertOpPoints(ci, 0, new[] { new Vector2(26f - r, 26f - r), new Vector2(26f + r, 26f + r) }, "the X");
            AssertOpPoints(ci, 1, new[] { new Vector2(26f - r, 26f + r), new Vector2(26f + r, 26f - r) }, "the X");
            for (int i = 0; i < 2; i++)
            {
                Assert.That(ci.Ops[i].Width, Is.EqualTo(2.5f));
                Assert.That(ci.Ops[i].Antialiased, Is.True);
                AssertColor(ci.Ops[i].Color, UiKit.TEXT, "the X");
            }
        }

        // ------------------------------------------------------------------ blur_shade

        [Test]
        public void BlurShadesAreGodots()
        {
            var saved = UiKit.GraphicsLevel;
            try
            {
                foreach (int level in new[] { 0, 1, 2 })
                {
                    UiKit.GraphicsLevel = () => level;
                    var plain = UiKit.BlurShade();
                    var half = UiKit.BlurShade(0.5f);
                    AssertNode(plain, Kit("blur_shade() at graphics " + level), "blur_shade() at graphics " + level);
                    AssertNode(half, Kit("blur_shade(0.5) at graphics " + level), "blur_shade(0.5) at graphics " + level);
                    // the golden keeps the first node of a name only (Godot renamed the next ones it added beside it)
                    Assert.That(half.name, Is.EqualTo(level <= 0 ? "Shade" : "BlurShade"), "blur_shade(0.5) at graphics " + level + " name");
                    Assert.That(plain.name, Is.EqualTo(level <= 0 ? "Shade" : "BlurShade"), "blur_shade() at graphics " + level + " name");
                }
                UiKit.GraphicsLevel = () => 1;
                var shade = (UiBlurShade)UiKit.BlurShade(0.1f);
                Assert.That(shade.Keep, Is.EqualTo(0.8f), "keep is at most 0.8");
                shade = (UiBlurShade)UiKit.BlurShade(2f);
                Assert.That(shade.Keep, Is.EqualTo(0.2f), "and at least 0.2");
                Assert.That(shade.Blurred, Is.Null, "no screen to take in EditMode: the darkening alone");
            }
            finally
            {
                UiKit.GraphicsLevel = saved;
            }
            Assert.That(UiKit.GraphicsLevel(), Is.EqualTo(1L), "no game state registered: Godot's default (1, MEDIUM)");
        }

        // ------------------------------------------------------------------ popup_header, popup_body, draw_hazard

        [Test]
        public void PopupsAreGodots()
        {
            AssertNode(UiKit.PopupHeader("SETTINGS"), Kit("popup_header(\"SETTINGS\")"), "popup_header(\"SETTINGS\")");
            AssertNode(UiKit.PopupHeader("Quit match", 22, 48f), Kit("popup_header(\"Quit match\", 22, 48.0)"), "popup_header(\"Quit match\", 22, 48.0)");
            AssertNode(UiKit.PopupBody(), Kit("popup_body()"), "popup_body()");
        }

        /// <summary>The wave line of `op`: its points, `n` of them, inside `band` (the line's own width with them) and from end
        /// to end along it.</summary>
        static void AssertWave(PolyCanvas ci, int op, Rect band, bool upright, Color color, string what)
        {
            var o = ci.Ops[op];
            Assert.That(o.Kind, Is.EqualTo(PolyCanvas.OpKind.Polyline), what);
            AssertColor(o.Color, color, what);
            Assert.That(o.Antialiased, Is.True, what);
            var pts = ci.Points.GetRange(o.Start, o.Count);
            float half = o.Width * 0.5f, top = float.MaxValue, low = float.MinValue;
            Vector2 first = pts[0], last = pts[pts.Count - 1];
            if (upright)
            {
                Assert.That(first.y, Is.EqualTo(band.y).Within(1e-3f), what + ": from one end");
                Assert.That(last.y, Is.EqualTo(band.yMax).Within(1e-3f), what + ": to the other");
            }
            else
            {
                Assert.That(first.x, Is.EqualTo(band.x).Within(1e-3f), what + ": from one end");
                Assert.That(last.x, Is.EqualTo(band.xMax).Within(1e-3f), what + ": to the other");
            }
            foreach (var p in pts)
            {
                float across = upright ? p.x : p.y;
                top = Mathf.Min(top, across);
                low = Mathf.Max(low, across);
            }
            Assert.That(top - half, Is.GreaterThanOrEqualTo((upright ? band.x : band.y) - 1e-3f), what + ": inside its strip");
            Assert.That(low + half, Is.LessThanOrEqualTo((upright ? band.xMax : band.yMax) + 1e-3f), what + ": inside its strip");
            Assert.That(low - top, Is.GreaterThan(1.5f), what + ": it waves");
        }

        /// <summary>The house sign: where a page asks for ui.gd's striped strip (draw_hazard) it gets a thin wave line.</summary>
        [Test]
        public void AStripIsAWaveLineNoStripes()
        {
            var ci = new PolyCanvas();
            var r = new Rect(10f, 20f, 160f, 8f);
            UiKit.DrawHazard(ci, r);
            Assert.That(ci.Ops.Count, Is.EqualTo(2), "the ground and one line");
            Assert.That(ci.Ops[0].Kind, Is.EqualTo(PolyCanvas.OpKind.Rect));
            AssertColor(ci.Ops[0].Color, UiColor.WithAlpha(UiKit.PAGE_BOTTOM, 0.9f), "the ground");
            AssertOpPoints(ci, 0, new[] { new Vector2(10f, 20f), new Vector2(170f, 20f), new Vector2(170f, 28f), new Vector2(10f, 28f) }, "the ground");
            AssertWave(ci, 1, r, false, UiKit.ACCENT_LINE, "a strip");
            Assert.That(ci.Ops[1].Count, Is.EqualTo(4 * 8 + 1), "160 px: four waves of 40 px, eight points each");
            // an upright strip, its colour given and no ground
            ci.Clear();
            var up = new Rect(0f, 0f, 9f, 40f);
            UiKit.DrawHazard(ci, up, 4f, UiKit.INK, Color.clear);
            Assert.That(ci.Ops.Count, Is.EqualTo(1), "a clear ground is not drawn");
            AssertWave(ci, 0, up, true, UiKit.INK, "an upright strip");
            // a page that asks for the accent gets its light tone (the accent itself is too dark for a thin line)
            ci.Clear();
            UiKit.DrawHazard(ci, r, 5f, UiKit.ACCENT, Color.clear);
            AssertWave(ci, 0, r, false, UiKit.ACCENT_LINE, "a strip in the accent");
            // a plate: rows of lines, 12 px apart or a little more
            ci.Clear();
            UiKit.DrawHazard(ci, new Rect(0f, 0f, 96f, 40f), 6f);
            Assert.That(ci.Ops.Count, Is.EqualTo(1 + 3), "40 px high: three rows");
            for (int i = 0; i < 3; i++) AssertWave(ci, 1 + i, new Rect(0f, i * 40f / 3f, 96f, 40f / 3f), false, UiKit.ACCENT_LINE, "row " + i);
            // a strip a mile long does not grow without end
            ci.Clear();
            UiKit.DrawHazard(ci, new Rect(0f, 0f, 5000f, 5f), 5f);
            Assert.That(ci.Ops[1].Count, Is.EqualTo(24 * 8 + 1), "24 waves at most");
        }

        [Test]
        public void TheHudsCanvasGetsTheSameWaveLine()
        {
            var kit = new PolyCanvas();
            var hud = new RecordingCanvas { Size = new Vector2(400f, 80f) };
            var r = new Rect(0f, 40f, 300f, 6f);
            UiKit.DrawHazard(kit, r, 5f);
            UiKit.DrawHazard(hud, r, 5f);
            Assert.That(hud.Calls.Count, Is.EqualTo(kit.Ops.Count));
        }

        [Test]
        public void ThePopupHeaderIsACardOverWater()
        {
            var ci = new PolyCanvas();
            var s = new Vector2(400f, 56f);
            UiKit.DrawPopupStrip(ci, s);
            Assert.That(ci.Ops.Count, Is.EqualTo(3), "the card, the water at its foot, the line between them");
            Assert.That(ci.Ops[0].Kind, Is.EqualTo(PolyCanvas.OpKind.ColoredPolygon));
            AssertOpPoints(ci, 0, new[] { new Vector2(0f, 14f), new Vector2(14f, 0f), new Vector2(400f, 0f), new Vector2(400f, 56f), new Vector2(0f, 56f) }, "the card with the house cut");
            AssertColor(ci.Ops[0].Color, UiKit.CARD, "the card");
            var water = ci.Ops[1];
            Assert.That(water.Kind, Is.EqualTo(PolyCanvas.OpKind.ColoredPolygon));
            AssertColor(water.Color, UiKit.PAGE_TOP, "the body's ink");
            var pts = ci.Points.GetRange(water.Start, water.Count);
            Assert.That(pts[pts.Count - 2], Is.EqualTo(new Vector2(400f, 56f)));
            Assert.That(pts[pts.Count - 1], Is.EqualTo(new Vector2(0f, 56f)));
            foreach (var p in pts) Assert.That(p.y, Is.InRange(44f, 56.001f), "only at the foot: the title stands clear of it");
            AssertWave(ci, 2, new Rect(0f, 44f, 400f, 12f), false, UiKit.ACCENT_LINE, "the line on the water");
            Assert.That(ci.Ops[2].Count, Is.EqualTo(water.Count - 2), "the water's own edge");
            ci.Clear();
            UiKit.DrawPopupClose(ci, new Vector2(60f, 56f));
            Assert.That(ci.Ops.Count, Is.EqualTo(2), "the X alone");
            AssertOpPoints(ci, 0, new[] { new Vector2(18.8f, 16.8f), new Vector2(41.2f, 39.2f) }, "the X");
            AssertOpPoints(ci, 1, new[] { new Vector2(18.8f, 39.2f), new Vector2(41.2f, 16.8f) }, "the X");
            Assert.That(ci.Ops[0].Width, Is.EqualTo(3f));
        }
    }
}
