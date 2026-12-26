using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// A screen's element tree against the tree Godot 4.7.2 built (make_ui.gd's _node dumps: each node's class, name,
    /// stored properties that differ from the class default, meta and children), node by node: the kit's own checks
    /// for buttons, style boxes, fonts and Control properties (UiKitTests), and a screen's placement, which the kit
    /// calls do not have: anchors, offsets and grow directions as the port places an element (UiKit.FullRect,
    /// UiKit.Anchor, an edge left to the content's size where Godot's offsets give the node no size of its own on an
    /// axis), modulate (an element's opacity before its fade), scale and pivot_offset, clip_contents, visible, a
    /// Label's StyleBox (UiKit.SetLabelStyle) and its ellipsis (UiKit.Ellipsis), any TextureRect
    /// (LoadingTests.AssertTextureRect), ScrollContainer, GridContainer (UiGrid: it places its children itself),
    /// Panel (UiPanelBox), LineEdit (UiLineEdit) and HSlider (UiSlider). Every property the golden lists is checked: one
    /// the checker does not know fails.
    /// </summary>
    internal static class ScreenTree
    {
        const float EPS = 1e-4f;

        /// <summary>`e` is the golden node `g`, its subtree too. A Godot Timer child (keep_clear_of_cutout's, the
        /// settings' SaveSoon) is allowed only under an element named in `timed` (the port times it without a node:
        /// it follows the cutout, it counts the save down in its Process).</summary>
        internal static void AssertNode(VisualElement e, Dictionary<string, object> g, string what, ICollection<string> timed = null)
        {
            Assert.That(e, Is.Not.Null, what);
            string cls = (string)g["class"];
            Assert.That(UiKitTests.GodotClassOf(e), Is.EqualTo(cls), what + ": the port's " + cls);
            if (g.TryGetValue("name", out var nm))
                Assert.That(e.name, Is.EqualTo((string)nm), what + " name");
            what += " (" + cls + (nm != null ? " " + nm : "") + ")";
            var props = g.TryGetValue("props", out var p) ? Golden.Obj(p) : new Dictionary<string, object>();
            AssertPlace(e, props, what);
            switch (e)
            {
                case UiButton b:
                    UiKitTests.AssertButtonOwn(b, StripPlace(g), what);
                    break;
                case UiRichText rt:
                    AssertRichText(rt, props, what);
                    break;
                case Label l:
                    AssertLabel(l, props, what);
                    break;
                case UiLineEdit le:
                    AssertLineEdit(le, props, what);
                    break;
                case UiSlider s:
                    AssertSlider(s, props, what);
                    break;
                default:
                    AssertControl(e, cls, props, what);
                    break;
            }
            var kids = new List<Dictionary<string, object>>();
            if (g.TryGetValue("children", out var ch))
            {
                foreach (var c in Golden.List(ch))
                {
                    var cg = Golden.Obj(c);
                    if ((string)cg["class"] == "Timer")
                    {
                        Assert.That(timed != null && timed.Contains(e.name), Is.True,
                            what + ": a Timer only where the port times it without a node");
                        continue;
                    }
                    kids.Add(cg);
                }
            }
            // (a LineEdit draws its text itself: the port's text input in it is no node of Godot's)
            Assert.That(e is UiLineEdit ? 0 : e.childCount, Is.EqualTo(kids.Count), what + ": the children");
            for (int i = 0; i < kids.Count; i++)
                AssertNode(e[i], kids[i], what + " > " + i, timed);
        }

        // ------------------------------------------------------------------ laid out

        static readonly string[] LAYOUT_CALLS = { "UpdateWithoutRepaint", "UpdateLayout", "ValidateLayout" };

        /// <summary>
        /// Lays out `e`'s panel now, as the player loop does before a frame is drawn (an EditMode test runs no player
        /// loop, so a runtime panel is never laid out by itself): the panel's update without its repaint, Unity's
        /// internal BaseVisualElementPanel.UpdateWithoutRepaint (styles, layout, transforms), found by name. Fails
        /// where this Unity has none of the names (then find how it lays a panel out now).
        /// </summary>
        internal static void LayOut(VisualElement e)
        {
            var panel = e.panel;
            Assert.That(panel, Is.Not.Null, e.name + " is on a panel");
            foreach (var call in LAYOUT_CALLS)
            {
                var m = panel.GetType().GetMethod(call, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public
                    | System.Reflection.BindingFlags.NonPublic, null, Type.EmptyTypes, null);
                if (m == null)
                    continue;
                m.Invoke(panel, null);
                return;
            }
            Assert.Fail("this Unity's " + panel.GetType().FullName + " has none of " + string.Join(", ", LAYOUT_CALLS));
        }

        /// <summary>A ScrollContainer's child: in a UiScroll's viewport (its content container).</summary>
        static bool InScroll(VisualElement e)
        {
            var viewport = e.hierarchy.parent;
            return viewport != null && viewport.hierarchy.parent is UiScroll sc && sc.contentContainer == viewport;
        }

        static bool IsPlace(string key)
        {
            return key.StartsWith("anchor_", StringComparison.Ordinal) || key.StartsWith("offset_", StringComparison.Ordinal)
                || key == "grow_horizontal" || key == "grow_vertical";
        }

        /// <summary>The golden node without its placement (AssertPlace checks it): for the kit's own checks.</summary>
        static Dictionary<string, object> StripPlace(Dictionary<string, object> g)
        {
            var copy = new Dictionary<string, object>(g, StringComparer.Ordinal);
            var props = new Dictionary<string, object>(StringComparer.Ordinal);
            if (g.TryGetValue("props", out var p))
                foreach (var pair in Golden.Obj(p))
                    if (!IsPlace(pair.Key))
                        props[pair.Key] = pair.Value;
            copy["props"] = props;
            return copy;
        }

        // ------------------------------------------------------------------ placement

        /// <summary>
        /// Godot's anchors, offsets and grow directions as the port places the element. An axis whose anchors are
        /// apart has both edges set: each its anchor's share of the parent (a percent; a 0 px edge where the share
        /// is 0) moved by its offset (the edge's own pixels and its margin together; the right and bottom ones count
        /// inwards). An axis whose anchors are the same and whose offsets are not gives the node a size of its own:
        /// the start edge set as above and the size (UiKit.Anchor), the end edge free (it grows to the end past its
        /// minimum size: a node that would grow the other way never does). An axis where they give it none (both
        /// anchors and both offsets the same) is the content's size: one edge set (the start one; the end one for
        /// grow BEGIN), the other left to the size; grow BOTH centres it on its anchor (translate -50 %). A node
        /// Godot did not place (a container's child) is not absolutely placed, but where the port's container places
        /// its children itself (a GridContainer's in their cells, a ScrollContainer's at its scroll value).
        /// </summary>
        internal static void AssertPlace(VisualElement e, Dictionary<string, object> props, string what)
        {
            bool placed = false;
            foreach (var key in props.Keys)
                placed |= IsPlace(key);
            if (!placed)
            {
                if (e.hierarchy.parent is UiGrid)
                    return;     // a GridContainer's child: the grid places it in its cell (UiGrid.Sort: absolutely)
                if (InScroll(e))
                    return;     // a ScrollContainer's child: the box places it at its scroll value (UiScroll.PlaceContent)
                Assert.That(e.style.position.keyword == StyleKeyword.Null || e.style.position.value == Position.Relative, Is.True,
                    what + ": laid out by its container, not placed");
                return;
            }
            Assert.That(e.style.position.value, Is.EqualTo(Position.Absolute), what + ": placed by its anchors");
            float N(string key) => props.TryGetValue(key, out var v) ? Golden.F(v) : 0f;
            string G(string key) => props.TryGetValue(key, out var v) ? (string)v : "End";
            AssertAxis(e.style.left, e.style.marginLeft, e.style.right, e.style.marginRight, e.style.width, e.style.minWidth,
                N("anchor_left"), N("anchor_right"), N("offset_left"), N("offset_right"), G("grow_horizontal"), e.style.translate, false,
                what + " across");
            AssertAxis(e.style.top, e.style.marginTop, e.style.bottom, e.style.marginBottom, e.style.height, e.style.minHeight,
                N("anchor_top"), N("anchor_bottom"), N("offset_top"), N("offset_bottom"), G("grow_vertical"), e.style.translate, true,
                what + " down");
        }

        static void AssertAxis(StyleLength start, StyleLength startMargin, StyleLength end, StyleLength endMargin, StyleLength size,
            StyleLength minSize, float a0, float a1, float o0, float o1, string grow, StyleTranslate translate, bool vertical, string what)
        {
            if (a0 != a1)
            {
                AssertEdge(start, startMargin, a0, o0, what + " start");
                AssertEdge(end, endMargin, 1f - a1, -o1, what + " end");
                AssertAuto(size, what + " size (the edges')");
                AssertNoCentring(translate, vertical, what);
                return;
            }
            if (o0 != o1)
            {
                AssertEdge(start, startMargin, a0, o0, what + " start");
                Assert.That(size.keyword, Is.EqualTo(StyleKeyword.Undefined), what + ": a size of its own");
                Assert.That(size.value.unit, Is.EqualTo(LengthUnit.Pixel), what + ": its size in px");
                Assert.That(size.value.value, Is.EqualTo(o1 - o0).Within(EPS), what + ": its size");
                AssertAuto(end, what + " end (the size's)");
                AssertNoCentring(translate, vertical, what);
                if (grow != "End")
                {
                    float min = minSize.keyword == StyleKeyword.Undefined ? minSize.value.value : 0f;
                    Assert.That(min, Is.LessThanOrEqualTo(o1 - o0), what + ": never past its size, so its grow direction (" + grow + ") does not show");
                }
                return;
            }
            switch (grow)
            {
                case "Top":
                case "Left":    // GROW_DIRECTION_BEGIN: it grows from its end edge back
                    AssertAuto(start, what + " start (the content's size)");
                    AssertEdge(end, endMargin, 1f - a1, -o1, what + " end");
                    AssertNoCentring(translate, vertical, what);
                    break;
                case "Both":    // GROW_DIRECTION_BOTH: centred on the anchor
                    AssertEdge(start, startMargin, a0, o0, what + " start");
                    AssertAuto(end, what + " end (the content's size)");
                    var t = translate.value;
                    var along = vertical ? t.y : t.x;
                    Assert.That(translate.keyword, Is.EqualTo(StyleKeyword.Undefined), what + ": centred (translate)");
                    Assert.That(along.unit, Is.EqualTo(LengthUnit.Percent), what + ": centred on its anchor");
                    Assert.That(along.value, Is.EqualTo(-50f), what + ": centred on its anchor");
                    break;
                default:        // GROW_DIRECTION_END
                    AssertEdge(start, startMargin, a0, o0, what + " start");
                    AssertAuto(end, what + " end (the content's size)");
                    AssertNoCentring(translate, vertical, what);
                    break;
            }
        }

        static void AssertEdge(StyleLength edge, StyleLength margin, float share, float offset, string what)
        {
            Assert.That(edge.keyword, Is.EqualTo(StyleKeyword.Undefined), what + " is set");
            float m = margin.keyword == StyleKeyword.Null ? 0f : margin.value.value;
            if (margin.keyword != StyleKeyword.Null)
            {
                Assert.That(margin.keyword, Is.EqualTo(StyleKeyword.Undefined), what + " margin");
                Assert.That(margin.value.unit, Is.EqualTo(LengthUnit.Pixel), what + " margin in px");
            }
            if (edge.value.unit == LengthUnit.Pixel)
            {
                Assert.That(share, Is.EqualTo(0f), what + ": a pixel edge only where the anchor is the parent's own edge");
                Assert.That(edge.value.value + m, Is.EqualTo(offset).Within(EPS), what + ": its offset");
                return;
            }
            Assert.That(edge.value.unit, Is.EqualTo(LengthUnit.Percent), what);
            Assert.That(edge.value.value, Is.EqualTo(share * 100f).Within(EPS), what + ": its anchor");
            Assert.That(m, Is.EqualTo(offset).Within(EPS), what + ": its offset");
        }

        static void AssertAuto(StyleLength edge, string what)
        {
            Assert.That(edge.keyword == StyleKeyword.Null || edge.keyword == StyleKeyword.Auto, Is.True, what + ": not set");
        }

        static void AssertNoCentring(StyleTranslate translate, bool vertical, string what)
        {
            if (translate.keyword != StyleKeyword.Undefined)
                return;
            var along = vertical ? translate.value.y : translate.value.x;
            Assert.That(along.value, Is.EqualTo(0f), what + ": not moved");
        }

        // ------------------------------------------------------------------ the classes

        /// <summary>A Label as Godot built it (as UiKitTests.AssertLabel, with any placement, a StyleBox and a
        /// wrapped label laid out by its container).</summary>
        /// <summary>A RichTextLabel (UiRichText): BBCode on, no scroll bar, its normal font, size and colour.</summary>
        static void AssertRichText(UiRichText r, Dictionary<string, object> props, string what)
        {
            foreach (var pair in props)
            {
                string at = what + " " + pair.Key;
                if (IsPlace(pair.Key) || UiKitTests.ControlProp(r, pair.Key, pair.Value, at))
                    continue;
                switch (pair.Key)
                {
                    case "bbcode_enabled": Assert.That(r.BbcodeEnabled, Is.EqualTo((bool)pair.Value), at); break;
                    case "text": Assert.That(r.Text, Is.EqualTo((string)pair.Value), at); break;
                    case "scroll_active": Assert.That(r.ScrollActive, Is.EqualTo((bool)pair.Value), at); break;
                    case "theme_override_colors/default_color":
                        Assert.That(r.DefaultColor.HasValue, Is.True, at);
                        UiKitTests.AssertColor(r.DefaultColor.Value, pair.Value, at);
                        UiKitTests.AssertColor(r.style.color.value, pair.Value, at + " (the colour it is drawn in)");
                        break;
                    case "theme_override_font_sizes/normal_font_size":
                        Assert.That(r.NormalFontSize, Is.EqualTo(Golden.I(pair.Value)), at);
                        Assert.That(r.style.fontSize.value.value, Is.EqualTo(Golden.F(pair.Value)), at + " (the size it is drawn at)");
                        break;
                    case "theme_override_fonts/normal_font":
                        Assert.That(r.NormalFont, Is.EqualTo((string)Golden.Obj(pair.Value)["kind"]), at);
                        UiKitTests.AssertFont(r, pair.Value, at);
                        break;
                    default: Assert.Fail(at + ": Godot set it, the test does not check it"); break;
                }
            }
            Assert.That(r.enableRichText, Is.True, what + ": its BBCode is shown as rich text");
            Assert.That(r.style.whiteSpace.value, Is.EqualTo(WhiteSpace.Normal), what + ": it wraps (RichTextLabel's autowrap)");
            if (!props.ContainsKey("bbcode_enabled")) Assert.That(r.BbcodeEnabled, Is.False, what + " bbcode_enabled");
            if (!props.ContainsKey("text")) Assert.That(r.Text, Is.EqualTo(""), what + " text");
            UiKitTests.ControlDefaults(r, "RichTextLabel", props, what);
        }

        static void AssertLabel(Label l, Dictionary<string, object> props, string what)
        {
            Assert.That(l.enableRichText, Is.False, what + ": the text is shown as it is");
            foreach (var pair in props)
            {
                string at = what + " " + pair.Key;
                if (IsPlace(pair.Key) || UiKitTests.ControlProp(l, pair.Key, pair.Value, at))
                    continue;
                switch (pair.Key)
                {
                    case "text": Assert.That(l.text, Is.EqualTo((string)pair.Value), at); break;
                    case "theme_override_colors/font_color": UiKitTests.AssertColor(l.style.color.value, pair.Value, at); break;
                    case "theme_override_font_sizes/font_size": Assert.That(l.style.fontSize.value.value, Is.EqualTo(Golden.F(pair.Value)), at); break;
                    case "theme_override_fonts/font": UiKitTests.AssertFont(l, pair.Value, at); break;
                    case "theme_override_colors/font_outline_color": UiKitTests.AssertColor(l.style.unityTextOutlineColor.value, pair.Value, at); break;
                    case "theme_override_constants/outline_size": Assert.That(l.style.unityTextOutlineWidth.value, Is.EqualTo(Golden.F(pair.Value) * UiKit.OUTLINE_SCALE), at); break;
                    case "theme_override_colors/font_shadow_color": UiKitTests.AssertColor(l.style.textShadow.value.color, pair.Value, at); break;
                    case "theme_override_constants/shadow_offset_x": Assert.That(l.style.textShadow.value.offset.x, Is.EqualTo(Golden.F(pair.Value)), at); break;
                    case "theme_override_constants/shadow_offset_y": Assert.That(l.style.textShadow.value.offset.y, Is.EqualTo(Golden.F(pair.Value)), at); break;
                    case "horizontal_alignment":
                    case "vertical_alignment":
                        Assert.That(l.style.unityTextAlign.value, Is.EqualTo(UiKitTests.AnchorOf(props, at)), at);
                        break;
                    case "autowrap_mode":
                        Assert.That((string)pair.Value, Is.EqualTo("Word (Smart)"), at);
                        Assert.That(l.style.whiteSpace.value, Is.EqualTo(WhiteSpace.Normal), at + ": it wraps between words");
                        break;
                    case "modulate": AssertModulate(l, pair.Value, at); break;
                    case "scale": AssertScale(l, pair.Value, at); break;
                    case "pivot_offset": AssertPivot(l, pair.Value, at); break;
                    case "clip_text":
                        Assert.That((bool)pair.Value, Is.True, at);
                        Assert.That(l.style.overflow.value, Is.EqualTo(Overflow.Hidden), at + ": the text is cut at the label's edge");
                        break;
                    case "text_overrun_behavior":
                        // OVERRUN_TRIM_ELLIPSIS (UiKit.Ellipsis): one line, the cut marked "..."
                        Assert.That((string)pair.Value, Is.EqualTo("Ellipsis (6+ Characters)"), at);
                        Assert.That(l.style.textOverflow.value, Is.EqualTo(TextOverflow.Ellipsis), at);
                        Assert.That(l.style.whiteSpace.value, Is.EqualTo(WhiteSpace.NoWrap), at);
                        break;
                    case "theme_override_styles/normal":
                        var box = UiKit.LabelStyle(l);
                        Assert.That(box, Is.Not.Null, at);
                        UiKitTests.AssertStyleBox(box, Golden.Obj(pair.Value), at);
                        UiKitTests.AssertColor(l.style.backgroundColor.value, ((StyleBoxFlat)box).BgColor, at + ": drawn under the text");
                        UiKitTests.AssertLength(l.style.paddingLeft, box.GetMargin(StyleBox.Side.Left), at + " padding left");
                        UiKitTests.AssertLength(l.style.paddingTop, box.GetMargin(StyleBox.Side.Top), at + " padding top");
                        UiKitTests.AssertLength(l.style.paddingRight, box.GetMargin(StyleBox.Side.Right), at + " padding right");
                        UiKitTests.AssertLength(l.style.paddingBottom, box.GetMargin(StyleBox.Side.Bottom), at + " padding bottom");
                        break;
                    default: Assert.Fail(at + ": Godot set it, the test does not check it"); break;
                }
            }
            if (!props.ContainsKey("horizontal_alignment") && !props.ContainsKey("vertical_alignment"))
                Assert.That(l.style.unityTextAlign.keyword == StyleKeyword.Null || l.style.unityTextAlign.value == TextAnchor.UpperLeft, Is.True,
                    what + ": Godot's Left and Top (the root's UpperLeft)");
            if (!props.ContainsKey("autowrap_mode"))
            {
                bool set = l.style.whiteSpace.keyword != StyleKeyword.Null;
                if (l.text.EndsWith(" ", StringComparison.Ordinal))
                    Assert.That(set && l.style.whiteSpace.value == WhiteSpace.Pre, Is.True,
                        what + ": one line, the space at its end kept as Godot's Label keeps it (Pre: NoWrap drops it)");
                else if (l.text.StartsWith(" ", StringComparison.Ordinal))      // (the words behind a link: Pre keeps their first space)
                    Assert.That(!set || l.style.whiteSpace.value == WhiteSpace.NoWrap || l.style.whiteSpace.value == WhiteSpace.Pre, Is.True,
                        what + ": one line");
                else
                    Assert.That(!set || l.style.whiteSpace.value == WhiteSpace.NoWrap, Is.True, what + ": one line");
            }
            if (!props.ContainsKey("theme_override_styles/normal"))
                Assert.That(UiKit.LabelStyle(l), Is.Null, what + ": no StyleBox");
            if (!props.ContainsKey("modulate"))
                Assert.That(l.style.opacity.keyword == StyleKeyword.Null || l.style.opacity.value == 1f, Is.True, what + ": opaque");
            if (!props.ContainsKey("text_overrun_behavior"))
                Assert.That(l.style.textOverflow.keyword == StyleKeyword.Null || l.style.textOverflow.value == TextOverflow.Clip, Is.True, what + ": no ellipsis");
            UiKitTests.ControlDefaults(l, "Label", props, what);
        }

        /// <summary>modulate as the port keeps it: only the alpha, the element's opacity.</summary>
        static void AssertModulate(VisualElement e, object value, string at)
        {
            var mod = Golden.List(value);
            Assert.That(Golden.F(mod[0]) == 1f && Golden.F(mod[1]) == 1f && Golden.F(mod[2]) == 1f, Is.True, at + ": only its alpha (the port's opacity)");
            Assert.That(e.style.opacity.value, Is.EqualTo(Golden.F(mod[3])).Within(EPS), at + ": its opacity");
        }

        /// <summary>Control.scale: the element's scale (from its pivot_offset: AssertPivot).</summary>
        static void AssertScale(VisualElement e, object value, string at)
        {
            var sc = Golden.List(value);
            Assert.That(e.style.scale.keyword, Is.EqualTo(StyleKeyword.Undefined), at + " is set");
            Assert.That(e.style.scale.value.value.x, Is.EqualTo(Golden.F(sc[0])).Within(EPS), at + " x");
            Assert.That(e.style.scale.value.value.y, Is.EqualTo(Golden.F(sc[1])).Within(EPS), at + " y");
        }

        /// <summary>Control.pivot_offset: where the element scales from, its transform-origin in pixels.</summary>
        static void AssertPivot(VisualElement e, object value, string at)
        {
            var pv = Golden.List(value);
            var o = e.style.transformOrigin;
            Assert.That(o.keyword, Is.EqualTo(StyleKeyword.Undefined), at + " is set");
            Assert.That(o.value.x.unit, Is.EqualTo(LengthUnit.Pixel), at + " x in px");
            Assert.That(o.value.y.unit, Is.EqualTo(LengthUnit.Pixel), at + " y in px");
            Assert.That(o.value.x.value, Is.EqualTo(Golden.F(pv[0])).Within(EPS), at + " x");
            Assert.That(o.value.y.value, Is.EqualTo(Golden.F(pv[1])).Within(EPS), at + " y");
        }

        /// <summary>A LineEdit as Godot built it (UiLineEdit): its text, placeholder, limits and theme overrides (and
        /// no other override).</summary>
        static void AssertLineEdit(UiLineEdit le, Dictionary<string, object> props, string what)
        {
            const string COLORS = "theme_override_colors/", STYLES = "theme_override_styles/";
            int colours = 0, boxes = 0;
            foreach (var pair in props)
            {
                string at = what + " " + pair.Key;
                if (IsPlace(pair.Key) || UiKitTests.ControlProp(le, pair.Key, pair.Value, at))
                    continue;
                if (pair.Key.StartsWith(COLORS, StringComparison.Ordinal))
                {
                    string name = pair.Key.Substring(COLORS.Length);
                    Assert.That(le.HasThemeColorOverride(name), Is.True, at);
                    UiKitTests.AssertColor(le.GetThemeColor(name), pair.Value, at);
                    colours++;
                    continue;
                }
                if (pair.Key.StartsWith(STYLES, StringComparison.Ordinal))
                {
                    UiKitTests.AssertStyleBox(le.GetThemeStyleboxOverride(pair.Key.Substring(STYLES.Length)), Golden.Obj(pair.Value), at);
                    boxes++;
                    continue;
                }
                switch (pair.Key)
                {
                    case "text": Assert.That(le.Text, Is.EqualTo((string)pair.Value), at); break;
                    case "placeholder_text": Assert.That(le.PlaceholderText, Is.EqualTo((string)pair.Value), at); break;
                    case "max_length": Assert.That(le.MaxLength, Is.EqualTo(Golden.I(pair.Value)), at); break;
                    case "select_all_on_focus": Assert.That(le.SelectAllOnFocus, Is.EqualTo((bool)pair.Value), at); break;
                    case "editable": Assert.That(le.Editable, Is.EqualTo((bool)pair.Value), at); break;
                    case "theme_override_font_sizes/font_size": Assert.That(le.style.fontSize.value.value, Is.EqualTo(Golden.F(pair.Value)), at); break;
                    case "theme_override_fonts/font":
                        UiKitTests.AssertFont(le, pair.Value, at);
                        Assert.That(le.FontKind, Is.EqualTo((string)Golden.Obj(pair.Value)["kind"]), at);
                        break;
                    default: Assert.Fail(at + ": Godot set it, the test does not check it"); break;
                }
            }
            Assert.That(le.ColorOverrides.Count, Is.EqualTo(colours), what + ": the colour overrides Godot has, no more");
            Assert.That(le.StyleboxOverrides.Count, Is.EqualTo(boxes), what + ": the StyleBox overrides Godot has, no more");
            if (!props.ContainsKey("text")) Assert.That(le.Text, Is.EqualTo(""), what + " text");
            if (!props.ContainsKey("placeholder_text")) Assert.That(le.PlaceholderText, Is.EqualTo(""), what + " placeholder_text");
            if (!props.ContainsKey("max_length")) Assert.That(le.MaxLength, Is.EqualTo(0), what + " max_length");
            if (!props.ContainsKey("select_all_on_focus")) Assert.That(le.SelectAllOnFocus, Is.False, what + " select_all_on_focus");
            if (!props.ContainsKey("editable")) Assert.That(le.Editable, Is.True, what + " editable");
            if (!props.ContainsKey("theme_override_fonts/font")) Assert.That(le.FontKind, Is.Null, what + " font");
            if (!props.ContainsKey("theme_override_font_sizes/font_size"))
                Assert.That(le.style.fontSize.value.value, Is.EqualTo((float)UiLineEdit.DEFAULT_FONT_SIZE), what + " font_size");
            UiKitTests.ControlDefaults(le, "LineEdit", props, what);
        }

        /// <summary>An HSlider as ui.gd builds it (styled_slider, a stepper's slider): its range and value, its StyleBox
        /// and icon overrides and no other, as UiKitTests checks the kit's own.</summary>
        static void AssertSlider(UiSlider s, Dictionary<string, object> props, string what)
        {
            const string STYLES = "theme_override_styles/", ICONS = "theme_override_icons/";
            int boxes = 0, icons = 0;
            foreach (var pair in props)
            {
                string at = what + " " + pair.Key;
                if (IsPlace(pair.Key) || UiKitTests.ControlProp(s, pair.Key, pair.Value, at))
                    continue;
                if (pair.Key.StartsWith(STYLES, StringComparison.Ordinal))
                {
                    var box = s.GetThemeStyleboxOverride(pair.Key.Substring(STYLES.Length));
                    Assert.That(box, Is.Not.Null, at);
                    UiKitTests.AssertStyleBox(box, Golden.Obj(pair.Value), at);
                    boxes++;
                    continue;
                }
                if (pair.Key.StartsWith(ICONS, StringComparison.Ordinal))
                {
                    UiKitTests.AssertImageTexture(s.GetThemeIconOverride(pair.Key.Substring(ICONS.Length)), pair.Value, at);
                    icons++;
                    continue;
                }
                switch (pair.Key)
                {
                    case "value": Assert.That(s.Value, Is.EqualTo(Golden.Num(pair.Value)), at); break;
                    case "min_value": Assert.That(s.MinValue, Is.EqualTo(Golden.Num(pair.Value)), at); break;
                    case "max_value": Assert.That(s.MaxValue, Is.EqualTo(Golden.Num(pair.Value)), at); break;
                    case "step": Assert.That(s.Step, Is.EqualTo(Golden.Num(pair.Value)), at); break;
                    default: Assert.Fail(at + ": Godot set it, the test does not check it"); break;
                }
            }
            Assert.That(s.StyleboxOverrides.Count, Is.EqualTo(boxes), what + ": the StyleBox overrides Godot has, no more");
            Assert.That(s.IconOverrides.Count, Is.EqualTo(icons), what + ": the icon overrides Godot has, no more");
            if (!props.ContainsKey("min_value")) Assert.That(s.MinValue, Is.EqualTo(0.0), what + " min_value");
            if (!props.ContainsKey("max_value")) Assert.That(s.MaxValue, Is.EqualTo(100.0), what + " max_value");
            if (!props.ContainsKey("step")) Assert.That(s.Step, Is.EqualTo(1.0), what + " step");
            if (!props.ContainsKey("value")) Assert.That(s.Value, Is.EqualTo(0.0), what + " value");
            UiKitTests.ControlDefaults(s, "HSlider", props, what);
        }

        /// <summary>Every other class: a plain Control, the box containers, a PanelContainer, a ScrollContainer, a
        /// TextureRect, a ColorRect (blur_shade's too).</summary>
        static void AssertControl(VisualElement e, string cls, Dictionary<string, object> props, string what)
        {
            int boxes = 0;
            foreach (var pair in props)
            {
                string at = what + " " + pair.Key;
                if (IsPlace(pair.Key) || UiKitTests.ControlProp(e, pair.Key, pair.Value, at))
                    continue;
                switch (cls + " " + pair.Key)
                {
                    case "Control modulate":
                    case "PanelContainer modulate":     // (the settings' Free Look row, dimmed while it does nothing)
                        AssertModulate(e, pair.Value, at);
                        break;
                    case "Control process_mode":
                        // PROCESS_MODE_ALWAYS (the settings panel works while a match is paused): the port's screens
                        // are stepped by their owner (Process), never paused with the tree
                        Assert.That((string)pair.Value, Is.EqualTo("Always"), at);
                        break;
                    case "Control pivot_offset": AssertPivot(e, pair.Value, at); break;
                    case "Control clip_contents":
                        Assert.That((bool)pair.Value, Is.True, at);
                        Assert.That(e.style.overflow.value, Is.EqualTo(Overflow.Hidden), at + ": what leaves it is cut");
                        break;
                    case "GridContainer columns": Assert.That(((UiGrid)e).Columns, Is.EqualTo(Golden.I(pair.Value)), at); break;
                    case "GridContainer theme_override_constants/h_separation":
                        Assert.That(((UiGrid)e).HasHSeparationOverride, Is.True, at);
                        Assert.That(((UiGrid)e).HSeparation, Is.EqualTo(Golden.I(pair.Value)), at);
                        break;
                    case "GridContainer theme_override_constants/v_separation":
                        Assert.That(((UiGrid)e).HasVSeparationOverride, Is.True, at);
                        Assert.That(((UiGrid)e).VSeparation, Is.EqualTo(Golden.I(pair.Value)), at);
                        break;
                    case "Panel theme_override_styles/panel":
                        UiKitTests.AssertStyleBox(((UiPanelBox)e).Panel, Golden.Obj(pair.Value), at);
                        break;
                    case "HBoxContainer theme_override_constants/separation":
                    case "VBoxContainer theme_override_constants/separation":
                        Assert.That(((UiBox)e).HasSeparationOverride, Is.True, at);
                        Assert.That(((UiBox)e).Separation, Is.EqualTo(Golden.I(pair.Value)), at);
                        break;
                    case "HBoxContainer alignment":
                    case "VBoxContainer alignment":
                        Assert.That(((UiBox)e).Alignment.ToString(), Is.EqualTo((string)pair.Value), at);
                        break;
                    case "PanelContainer theme_override_styles/panel":
                        var panel = (UiPanel)e;
                        UiKitTests.AssertStyleBox(panel.Panel, Golden.Obj(pair.Value), at);
                        UiKitTests.AssertPadding(panel, at);
                        boxes++;
                        break;
                    case "ScrollContainer scroll_deadzone":
                        // ui.gd drag_scroll: a finger drag that starts on a row scrolls past this many px
                        Assert.That(((UiScroll)e).ScrollDeadzone, Is.EqualTo(Golden.I(pair.Value)), at);
                        break;
                    case "ScrollContainer horizontal_scroll_mode":
                        // the port's UiScroll scrolls only up and down: every Godot screen sets this
                        Assert.That((string)pair.Value, Is.EqualTo("Disabled"), at);
                        break;
                    case "ColorRect color":
                        Assert.That(e, Is.InstanceOf<UiColorRect>(), at);
                        UiKitTests.AssertColor(((UiColorRect)e).Color, pair.Value, at);
                        break;
                    case "ColorRect material": UiKitTests.AssertBlurMaterial(e, pair.Value, at); break;
                    case "TextureRect modulate":
                        UiKitTests.AssertColor(((UiTextureRect)e).Modulate, pair.Value, at);
                        UiKitTests.AssertColor(e.style.unityBackgroundImageTintColor.value, pair.Value, at + " (the tint it is drawn with)");
                        break;
                    case "TextureRect texture":
                    case "TextureRect expand_mode":
                    case "TextureRect stretch_mode":
                    case "TextureRect texture_filter":
                        break;   // below, together (LoadingTests.AssertTextureRect)
                    default: Assert.Fail(at + ": Godot set it, the test does not check it"); break;
                }
            }
            switch (e)
            {
                case UiBox box:
                    if (!props.ContainsKey("theme_override_constants/separation"))
                        Assert.That(box.HasSeparationOverride, Is.False, what + ": the theme's separation (" + UiBox.DEFAULT_SEPARATION + ")");
                    if (!props.ContainsKey("alignment")) Assert.That(box.Alignment, Is.EqualTo(UiBox.AlignmentMode.Begin), what + " alignment");
                    break;
                case UiTextureRect tr:
                    LoadingTests.AssertTextureRect(tr, props, what);
                    if (!props.ContainsKey("modulate")) UiKitTests.AssertColor(tr.Modulate, Color.white, what + " modulate");
                    break;
                case UiColorRect r:
                    if (!props.ContainsKey("color")) UiKitTests.AssertColor(r.Color, Color.white, what + " color");
                    break;
                case UiGrid grid:
                    if (!props.ContainsKey("columns")) Assert.That(grid.Columns, Is.EqualTo(1), what + " columns");
                    if (!props.ContainsKey("theme_override_constants/h_separation")) Assert.That(grid.HasHSeparationOverride, Is.False, what + " h_separation");
                    if (!props.ContainsKey("theme_override_constants/v_separation")) Assert.That(grid.HasVSeparationOverride, Is.False, what + " v_separation");
                    break;
                case UiPanelBox panelBox:
                    if (!props.ContainsKey("theme_override_styles/panel")) Assert.That(panelBox.Panel, Is.Null, what + ": the theme's panel");
                    break;
            }
            if (cls == "Control" && !props.ContainsKey("clip_contents"))
                Assert.That(e.style.overflow.keyword == StyleKeyword.Null || e.style.overflow.value == Overflow.Visible, Is.True, what + ": clip_contents off");
            if (cls == "Control" && !props.ContainsKey("modulate"))
                Assert.That(e.style.opacity.keyword == StyleKeyword.Null || e.style.opacity.value == 1f, Is.True, what + ": opaque");
            UiKitTests.ControlDefaults(e, cls, props, what);
        }
    }
}
