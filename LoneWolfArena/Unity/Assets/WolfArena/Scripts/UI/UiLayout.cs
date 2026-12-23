using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.UIElements;

namespace WolfArena.UI
{
    /// <summary>
    /// The parts of Godot's Control that ui.gd's containers rest on, for any VisualElement: size flags
    /// (size_flags_horizontal / _vertical: how a child of a container fills and expands), the mouse filter,
    /// metadata (set_meta / get_meta) and custom_minimum_size. A Godot container lays its children out by their
    /// minimum sizes and flags; UiBox and UiPanel turn the flags into flexbox styles (Godot never shrinks a child
    /// below its minimum, so their children never shrink).
    /// </summary>
    public static class UiLayout
    {
        // Control.SizeFlags (Godot's values).
        public const int SIZE_SHRINK_BEGIN = 0;
        public const int SIZE_FILL = 1;
        public const int SIZE_EXPAND = 2;
        public const int SIZE_EXPAND_FILL = 3;
        public const int SIZE_SHRINK_CENTER = 4;
        public const int SIZE_SHRINK_END = 8;

        // Control.MouseFilter (Godot's values).
        public const int MOUSE_FILTER_STOP = 0;
        public const int MOUSE_FILTER_PASS = 1;
        public const int MOUSE_FILTER_IGNORE = 2;

        sealed class Data
        {
            public int H = -1, V = -1;      // -1: the class's default
            public int Filter = -1;         // -1: the class's default
            public Dictionary<string, object> Meta;
        }

        static readonly ConditionalWeakTable<VisualElement, Data> data = new ConditionalWeakTable<VisualElement, Data>();

        static Data Of(VisualElement e) => data.GetValue(e, _ => new Data());

        /// <summary>Control.size_flags_horizontal, SIZE_FILL until set but for a VScrollBar (SIZE_SHRINK_BEGIN, as
        /// Godot's).</summary>
        public static int GetSizeFlagsHorizontal(VisualElement e)
        {
            if (data.TryGetValue(e, out var d) && d.H >= 0) return d.H;
            return e is UiScrollBar ? SIZE_SHRINK_BEGIN : SIZE_FILL;
        }

        /// <summary>Control.size_flags_vertical, SIZE_FILL until set but for the classes that set their own in
        /// Godot: a Label is SIZE_SHRINK_CENTER (its line in the middle of a row; a RichTextLabel is not),
        /// an HSlider SIZE_SHRINK_BEGIN.</summary>
        public static int GetSizeFlagsVertical(VisualElement e)
        {
            if (data.TryGetValue(e, out var d) && d.V >= 0) return d.V;
            if (e is Label && !(e is UiRichText)) return SIZE_SHRINK_CENTER;
            if (e is UiSlider) return SIZE_SHRINK_BEGIN;
            return SIZE_FILL;
        }

        public static void SetSizeFlagsHorizontal(VisualElement e, int flags)
        {
            Of(e).H = flags;
            if (e.hierarchy.parent is ISortsChildren c) c.Sort();
        }

        public static void SetSizeFlagsVertical(VisualElement e, int flags)
        {
            Of(e).V = flags;
            if (e.hierarchy.parent is ISortsChildren c) c.Sort();
        }

        /// <summary>Control.mouse_filter: IGNORE is pickingMode Ignore (the element takes no touch, its children
        /// may); STOP (Godot's default for a Control, a Button, a PanelContainer, a slider) keeps a touch from the
        /// controls under it, PASS (a box container's and a scroll container's default) hands it on to its parent
        /// as well: a UiScroll drags only on touches that reach it so (UiKit.DragScroll).</summary>
        public static int GetMouseFilter(VisualElement e)
        {
            if (e.pickingMode == PickingMode.Ignore) return MOUSE_FILTER_IGNORE;
            if (data.TryGetValue(e, out var d) && d.Filter >= 0) return d.Filter;
            return e is UiBox || e is UiGrid || e is UiScroll || e is UiTextureRect || e is UiCenter ? MOUSE_FILTER_PASS : MOUSE_FILTER_STOP;
        }

        public static void SetMouseFilter(VisualElement e, int filter)
        {
            e.pickingMode = filter == MOUSE_FILTER_IGNORE ? PickingMode.Ignore : PickingMode.Position;
            if (filter != MOUSE_FILTER_IGNORE) Of(e).Filter = filter;
        }

        /// <summary>CanvasItem.visible = on: shown, or display none (no room in its container, no drawing, no touches);
        /// its container places its children again at once.</summary>
        public static void SetVisible(VisualElement e, bool on)
        {
            var d = on ? DisplayStyle.Flex : DisplayStyle.None;
            if (e.style.display.keyword == StyleKeyword.Undefined && e.style.display.value == d) return;
            e.style.display = d;
            if (e.hierarchy.parent is ISortsChildren c) c.Sort();
        }

        /// <summary>CanvasItem.visible: false once SetVisible hid it (display none).</summary>
        public static bool IsVisible(VisualElement e) => !(e.style.display.keyword == StyleKeyword.Undefined && e.style.display.value == DisplayStyle.None);

        /// <summary>Marks an element that stands for one of Godot's CanvasLayers (a layer of its own over a UI, as the
        /// lobby's SearchLayer and the match loading's layer) but sits in the same UI Toolkit parent as the Controls it
        /// is drawn over, as a later child. It is no Control: Godot's checks for "a visible Control put on top of me"
        /// (`get_child(i) as Control` is null for a CanvasLayer) pass it by (IsCanvasLayer: SettingsPanel.Covered).
        /// `layer` is its CanvasLayer.layer (KeepCanvasLayers).</summary>
        public static void MarkCanvasLayer(VisualElement e, int layer = 1) => SetMeta(e, CanvasLayerMeta, layer);

        /// <summary>True for an element MarkCanvasLayer marked.</summary>
        public static bool IsCanvasLayer(VisualElement e) => HasMeta(e, CanvasLayerMeta);

        /// <summary>CanvasLayer.layer of an element MarkCanvasLayer marked; 0 for a Control (the canvas under every layer).</summary>
        public static int CanvasLayer(VisualElement e) => GetMeta(e, CanvasLayerMeta) is int layer ? layer : 0;

        /// <summary>
        /// Godot draws a CanvasLayer over every lower one and over the plain canvas, whenever it was added, and asks it
        /// first about a touch. Here a later child is over an earlier one, so what is added to `parent` while one of its
        /// layers is up covers it: this puts the layers back over the other children, by their numbers (equal ones keep
        /// their order). Run each frame by a parent with such layers, and by who shows something on one; while the order
        /// is right it only looks and allocates nothing.
        /// </summary>
        public static void KeepCanvasLayers(VisualElement parent)
        {
            int n = parent.childCount, over = int.MaxValue;
            bool right = true;
            for (int i = n - 1; i >= 0 && right; i--)
            {
                int layer = CanvasLayer(parent[i]);
                right = layer <= over;
                over = layer;
            }
            if (right)
                return;
            // the lowest layer to the front, then the next one over it ...
            for (int done = 0; ; )
            {
                int next = int.MaxValue;
                for (int i = 0; i < n; i++)
                {
                    int layer = CanvasLayer(parent[i]);
                    if (layer > done && layer < next)
                        next = layer;
                }
                if (next == int.MaxValue)
                    return;
                for (int i = 0, left = n; left > 0; left--)
                {
                    if (CanvasLayer(parent[i]) == next)
                        parent[i].BringToFront();       // (the next child is at `i` now)
                    else
                        i++;
                }
                done = next;
            }
        }

        const string CanvasLayerMeta = "wa_canvas_layer";

        /// <summary>Object.set_meta(name, value).</summary>
        public static void SetMeta(VisualElement e, string name, object value)
        {
            var d = Of(e);
            d.Meta ??= new Dictionary<string, object>(StringComparer.Ordinal);
            d.Meta[name] = value;
        }

        /// <summary>Object.has_meta(name).</summary>
        public static bool HasMeta(VisualElement e, string name) => data.TryGetValue(e, out var d) && d.Meta != null && d.Meta.ContainsKey(name);

        /// <summary>Object.get_meta(name, default).</summary>
        public static object GetMeta(VisualElement e, string name, object def = null)
        {
            return data.TryGetValue(e, out var d) && d.Meta != null && d.Meta.TryGetValue(name, out var v) ? v : def;
        }

        /// <summary>Control.custom_minimum_size: the element is never smaller than this.</summary>
        public static void SetCustomMinimumSize(VisualElement e, Vector2 size)
        {
            e.style.minWidth = size.x;
            e.style.minHeight = size.y;
        }

        /// <summary>The flex styles a child of a container gets from its size flags: `main` the flags along the
        /// container's direction (EXPAND: it takes a share of the room left), `cross` the flags across it (FILL:
        /// as wide as the container; SHRINK_*: its own size, at the start, centre or end). Sets only what changed
        /// (a repaint or layout is not asked for nothing).</summary>
        internal static void ApplyFlags(VisualElement child, int main, int cross)
        {
            float grow = (main & SIZE_EXPAND) != 0 ? 1f : 0f;
            if (child.style.flexGrow.keyword != StyleKeyword.Undefined || child.style.flexGrow.value != grow) child.style.flexGrow = grow;
            if (child.style.flexShrink.keyword != StyleKeyword.Undefined || child.style.flexShrink.value != 0f) child.style.flexShrink = 0f;
            Align align = (cross & SIZE_FILL) != 0 ? Align.Stretch
                : (cross & SIZE_SHRINK_CENTER) != 0 ? Align.Center
                : (cross & SIZE_SHRINK_END) != 0 ? Align.FlexEnd : Align.FlexStart;
            if (child.style.alignSelf.keyword != StyleKeyword.Undefined || child.style.alignSelf.value != align) child.style.alignSelf = align;
        }

        /// <summary>True when an inline length style is already `px` pixels.</summary>
        internal static bool Is(StyleLength current, float px)
        {
            return current.keyword == StyleKeyword.Undefined && current.value.unit == LengthUnit.Pixel && current.value.value == px;
        }

        /// <summary>display: none, inline or from a style sheet.</summary>
        internal static bool Hidden(VisualElement e)
        {
            var d = e.style.display;
            if (d.keyword == StyleKeyword.Undefined) return d.value == DisplayStyle.None;
            return e.panel != null && e.resolvedStyle.display == DisplayStyle.None;
        }
    }

    /// <summary>A Godot Container: it places its children itself (NOTIFICATION_SORT_CHILDREN).</summary>
    public interface ISortsChildren
    {
        /// <summary>Applies the container's rules to its children as they are now.</summary>
        void Sort();
    }

    /// <summary>
    /// Godot's HBoxContainer / VBoxContainer as ui.gd uses them: the children in a row (or a column) at their
    /// minimum sizes, `Separation` pixels apart (the "separation" theme constant: 4 in Godot's default theme), the
    /// room left shared by the children whose main-axis size flag has EXPAND, each child filling the cross axis
    /// (SIZE_FILL) or kept at its size (SHRINK_BEGIN / CENTER / END), and the whole group placed at the start,
    /// centre or end (`Alignment`) when nothing expands. Hidden children (display none) take no room and no
    /// separation. Children added later (Add) are sorted before the next layout: the box checks them every frame
    /// while it is shown (nothing is allocated), as Godot sorts a container when a child joins it; AddChild sorts
    /// at once.
    /// </summary>
    public class UiBox : VisualElement, ISortsChildren
    {
        /// <summary>Godot's default theme: BoxContainer separation.</summary>
        public const int DEFAULT_SEPARATION = 4;

        /// <summary>BoxContainer.AlignmentMode.</summary>
        public enum AlignmentMode { Begin = 0, Center = 1, End = 2 }

        int separation = DEFAULT_SEPARATION;
        AlignmentMode alignment = AlignmentMode.Begin;
        bool separationSet;

        public UiBox(bool vertical)
        {
            Vertical = vertical;
            style.flexDirection = vertical ? FlexDirection.Column : FlexDirection.Row;
            style.flexShrink = 0f;
            schedule.Execute(Sort).Every(0);
        }

        /// <summary>A VBoxContainer (true) or an HBoxContainer (false).</summary>
        public bool Vertical { get; }

        /// <summary>add_theme_constant_override("separation", n): pixels between the children (may be negative).</summary>
        public int Separation
        {
            get => separation;
            set
            {
                separation = value;
                separationSet = true;
                Sort();
            }
        }

        /// <summary>True once "separation" was overridden (ui.gd's boxes all set it).</summary>
        public bool HasSeparationOverride => separationSet;

        /// <summary>BoxContainer.alignment.</summary>
        public AlignmentMode Alignment
        {
            get => alignment;
            set
            {
                alignment = value;
                style.justifyContent = value == AlignmentMode.Center ? Justify.Center : value == AlignmentMode.End ? Justify.FlexEnd : Justify.FlexStart;
            }
        }

        /// <summary>add_child: adds and sorts at once.</summary>
        public T AddChild<T>(T child) where T : VisualElement
        {
            Add(child);
            Sort();
            return child;
        }

        /// <summary>The separation before each shown child but the first, and each child's flags as flex styles.</summary>
        public void Sort()
        {
            bool first = true;
            for (int i = 0; i < childCount; i++)
            {
                var c = this[i];
                int h = UiLayout.GetSizeFlagsHorizontal(c), v = UiLayout.GetSizeFlagsVertical(c);
                UiLayout.ApplyFlags(c, Vertical ? v : h, Vertical ? h : v);
                bool shown = !UiLayout.Hidden(c);
                float before = shown && !first ? separation : 0f;
                if (shown) first = false;
                if (Vertical)
                {
                    if (!UiLayout.Is(c.style.marginTop, before)) c.style.marginTop = before;
                }
                else if (!UiLayout.Is(c.style.marginLeft, before)) c.style.marginLeft = before;
            }
        }
    }

    /// <summary>Godot's TextureRect as ui.gd makes it: expand_mode IGNORE_SIZE (only its custom minimum size
    /// counts, not the texture's), a stretch mode (StretchMode: icon()'s KEEP_ASPECT_CENTERED, the whole texture
    /// as big as fits in the middle, until set) and `Modulate` as the texture's tint. The texture's own filter
    /// draws it (the UI images' mipmaps: UiImport).</summary>
    public class UiTextureRect : VisualElement
    {
        // TextureRect.StretchMode (Godot's values; the modes ui.gd and loading.gd use).
        public const int STRETCH_SCALE = 0;
        public const int STRETCH_KEEP_ASPECT = 4;
        public const int STRETCH_KEEP_ASPECT_CENTERED = 5;
        public const int STRETCH_KEEP_ASPECT_COVERED = 6;

        Texture2D texture;
        Sprite art;
        Color modulate = Color.white;
        int stretchMode = -1;

        public UiTextureRect()
        {
            StretchMode = STRETCH_KEEP_ASPECT_CENTERED;
            style.backgroundRepeat = new BackgroundRepeat(Repeat.NoRepeat, Repeat.NoRepeat);
        }

        /// <summary>TextureRect.stretch_mode: SCALE stretches the texture over the rect; KEEP_ASPECT fits it whole
        /// at the top left, KEEP_ASPECT_CENTERED in the middle; KEEP_ASPECT_COVERED covers the rect, cut evenly at
        /// the sides that overflow (the key art).</summary>
        public int StretchMode
        {
            get => stretchMode;
            set
            {
                if (value != STRETCH_SCALE && value != STRETCH_KEEP_ASPECT && value != STRETCH_KEEP_ASPECT_CENTERED
                    && value != STRETCH_KEEP_ASPECT_COVERED)
                    throw new ArgumentOutOfRangeException(nameof(value), "a stretch mode the port does not draw: " + value);
                stretchMode = value;
                style.backgroundSize = value == STRETCH_SCALE
                    ? new BackgroundSize(Length.Percent(100f), Length.Percent(100f))
                    : new BackgroundSize(value == STRETCH_KEEP_ASPECT_COVERED ? BackgroundSizeType.Cover : BackgroundSizeType.Contain);
                var at = value == STRETCH_KEEP_ASPECT_CENTERED || value == STRETCH_KEEP_ASPECT_COVERED
                    ? BackgroundPositionKeyword.Center : BackgroundPositionKeyword.Left;
                style.backgroundPositionX = new BackgroundPosition(at);
                style.backgroundPositionY = new BackgroundPosition(at == BackgroundPositionKeyword.Left ? BackgroundPositionKeyword.Top : at);
            }
        }

        /// <summary>TextureRect.texture (null: nothing drawn).</summary>
        public Texture2D Texture
        {
            get => texture;
            set
            {
                texture = value;
                art = null;
                gradient = null;
                style.backgroundImage = value != null ? new StyleBackground(value) : new StyleBackground(StyleKeyword.None);
            }
        }

        /// <summary>TextureRect.texture as a Sprite: a part of a texture (Godot's AtlasTexture: login.gd's outfit
        /// portraits) or a whole one (Login.AvatarTexture's art), drawn as its part fits the stretch mode; Texture is
        /// then the sprite's texture (null: nothing drawn).</summary>
        public Sprite Art
        {
            get => art;
            set
            {
                texture = value != null ? value.texture : null;
                art = value;
                gradient = null;
                style.backgroundImage = value != null ? new StyleBackground(value) : new StyleBackground(StyleKeyword.None);
            }
        }

        GradientTexture2D gradient;

        /// <summary>TextureRect.texture when it is a GradientTexture2D (ui.gd gradient_rect): the texture is its
        /// pixels; null for any other texture.</summary>
        public GradientTexture2D Gradient
        {
            get => gradient;
            set
            {
                Texture = value?.Texture;
                gradient = value;
            }
        }

        /// <summary>CanvasItem.modulate (white until set).</summary>
        public Color Modulate
        {
            get => modulate;
            set
            {
                modulate = value;
                style.unityBackgroundImageTintColor = value;
            }
        }
    }

    /// <summary>Godot's ColorRect: a rectangle of one colour (mouse_filter STOP: it takes the touches on it).</summary>
    public class UiColorRect : VisualElement
    {
        Color color = Color.white;

        public UiColorRect()
        {
            style.backgroundColor = color;
        }

        /// <summary>ColorRect.color (white until set, as Godot's).</summary>
        public Color Color
        {
            get => color;
            set
            {
                color = value;
                style.backgroundColor = value;
            }
        }
    }

    /// <summary>Godot's CenterContainer as settings_panel.gd's questions use it: its children at their own size
    /// (their minimum size: they never stretch) in its middle (use_top_left off). It takes no touches itself
    /// (a Container's MOUSE_FILTER_PASS).</summary>
    public class UiCenter : VisualElement
    {
        public UiCenter()
        {
            style.justifyContent = Justify.Center;
            style.alignItems = Align.Center;
        }
    }

    /// <summary>
    /// Godot's RichTextLabel as settings_panel.gd's PreviewText makes it: BBCode on (BbcodeEnabled; the one tag
    /// the game writes, [color=#rrggbb]...[/color], becomes UI Toolkit's rich text; any other text is shown as it
    /// is), no scroll bar (scroll_active false: what does not fit is cut at its edge), wrapped between words
    /// (RichTextLabel's default autowrap), its lines one under the other with nothing between them (its theme's
    /// line_separation is 0; the 3 px of a Label are in the fonts' line height: UiFonts.LINE_ROOM), its theme's
    /// normal_font, normal_font_size and default_color as overrides (NormalFont, NormalFontSize, DefaultColor).
    /// Text is the BBCode as set; text is what is shown.
    /// </summary>
    public class UiRichText : Label
    {
        string bbcode = "";

        public UiRichText()
        {
            enableRichText = true;
            BbcodeEnabled = true;
            style.whiteSpace = WhiteSpace.Normal;
            style.overflow = Overflow.Hidden;
        }

        /// <summary>RichTextLabel.bbcode_enabled.</summary>
        public bool BbcodeEnabled { get; set; }

        /// <summary>RichTextLabel.scroll_active (false: no scroll bar, the text is cut at the label's edge).</summary>
        public bool ScrollActive => false;

        /// <summary>The "normal_font" override's kind (UiKit.FONT_FILES; null: the theme's).</summary>
        public string NormalFont { get; private set; }

        /// <summary>The "normal_font_size" override (0: the theme's).</summary>
        public int NormalFontSize { get; private set; }

        /// <summary>The "default_color" override (null: the theme's).</summary>
        public Color? DefaultColor { get; private set; }

        /// <summary>add_theme_font_override("normal_font", UI.font(kind)).</summary>
        public void SetNormalFont(string kind)
        {
            NormalFont = kind;
            UiKit.SetFont(this, kind);
            Text = bbcode;                                    // (its lines are as high as this font's)
        }

        /// <summary>add_theme_font_size_override("normal_font_size", size).</summary>
        public void SetNormalFontSize(int size)
        {
            NormalFontSize = size;
            style.fontSize = size;
        }

        /// <summary>add_theme_color_override("default_color", c).</summary>
        public void SetDefaultColor(Color c)
        {
            DefaultColor = c;
            style.color = c;
        }

        /// <summary>RichTextLabel.text: the BBCode (with BbcodeEnabled), shown as UiRichText.Markup makes it.</summary>
        public string Text
        {
            get => bbcode;
            set
            {
                bbcode = value ?? "";
                text = bbcode.Length == 0 ? "" : LineHeight(NormalFont) + (BbcodeEnabled ? Markup(bbcode) : Escape(bbcode));
            }
        }

        /// <summary>The tag that makes a font's lines as high as its ascent and descent.</summary>
        static string LineHeight(string kind)
        {
            var face = UiKit.Fonts.FontAsset(kind ?? "bold").faceInfo;
            return "<line-height=" + ((face.ascentLine - face.descentLine) / face.pointSize).ToString("0.####", CultureInfo.InvariantCulture) + "em>";
        }

        /// <summary>The BBCode as UI Toolkit's rich text: [color=#rrggbb] and [/color] become its colour tags;
        /// every other character is shown as it is ('&lt;' escaped: UI Toolkit would read it as a tag).</summary>
        public static string Markup(string bb)
        {
            var b = new System.Text.StringBuilder(bb.Length + 16);
            int i = 0;
            while (i < bb.Length)
            {
                if (string.CompareOrdinal(bb, i, "[color=#", 0, 8) == 0)
                {
                    int end = bb.IndexOf(']', i + 8);
                    if (end > 0 && IsHex(bb, i + 8, end))
                    {
                        b.Append("<color=#").Append(bb, i + 8, end - i - 8).Append('>');
                        i = end + 1;
                        continue;
                    }
                }
                if (string.CompareOrdinal(bb, i, "[/color]", 0, 8) == 0)
                {
                    b.Append("</color>");
                    i += 8;
                    continue;
                }
                if (bb[i] == '<') b.Append("<noparse><</noparse>");
                else b.Append(bb[i]);
                i++;
            }
            return b.ToString();
        }

        static string Escape(string t) => t.Replace("<", "<noparse><</noparse>");

        static bool IsHex(string s, int from, int to)
        {
            int n = to - from;
            if (n != 6 && n != 8) return false;
            for (int i = from; i < to; i++)
            {
                char c = s[i];
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F'))) return false;
            }
            return true;
        }
    }
}
