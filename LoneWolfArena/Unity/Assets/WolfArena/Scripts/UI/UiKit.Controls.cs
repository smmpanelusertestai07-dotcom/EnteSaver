using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.UI
{
    /// <summary>
    /// scripts/ui.gd (pin 19eeff1) part 2, function by function: segmented, slider, styled_slider, stepper,
    /// _step_button, _knob_texture, row, plate_row, section, help_button, show_tooltip, style_scroll, drag_scroll,
    /// icon, glyph_button, close_button, blur_shade, draw_hazard, popup_header and popup_body. Godot's containers
    /// are UiBox / UiPanel, its ScrollContainer UiScroll, its HSlider UiSlider; what ui.gd draws in a `draw` signal
    /// is drawn by the Draw* functions here into a PolyCanvas (the same calls, so tests compare them).
    /// </summary>
    public static partial class UiKit
    {
        /// <summary>show_tooltip's CanvasLayer.layer: over everything (the tooltip goes on the panel's root,
        /// after every scene's UI).</summary>
        public const int TOOLTIP_LAYER = 90;

        static readonly PolyCanvas drawCanvas = new PolyCanvas();   // the draw signals' scratch (one thread)

        /// <summary>str(int(v)): the value cut toward zero, in invariant digits.</summary>
        public static string IntText(double v) => ((long)v).ToString(CultureInfo.InvariantCulture);

        static double Clampf(double v, double lo, double hi) => v < lo ? lo : v > hi ? hi : v;

        // ------------------------------------------------------------------ segmented

        /// <summary>
        /// ui.gd segmented: segmented choice: a dark strip with a thin border, one plate (its first option has the
        /// house cut); the selected option is a cream slab with ink text. Toggle buttons in one ButtonGroup (one is
        /// always pressed); a tap plays "ui_select" and calls `onChange` with the option's index.
        /// </summary>
        public static UiBox Segmented(IReadOnlyList<string> options, int selected, Action<int> onChange, int size = 18, float minW = 92f)
        {
            var h = new UiBox(false);
            h.Separation = 2;
            var group = new UiButtonGroup();
            for (int i = 0; i < options.Count; i++)
            {
                var b = new UiButton();
                b.text = options[i];
                b.ToggleMode = true;
                b.ButtonGroup = group;
                b.ButtonPressed = i == selected;
                b.focusable = false;
                b.CustomMinimumSize = new Vector2(minW, TOUCH_MIN);
                b.ClipText = true;
                b.AddThemeFontOverride("bold");
                b.AddThemeFontSizeOverride(size);
                var corners = i == 0 ? HOUSE_CUT : new string[0];
                var normal = Chamfer(new Color(0f, 0f, 0f, 0.72f), 6, 1, UiColor.WithAlpha(Palette.Line, 0.18f), 8f, corners);
                var hover = (StyleBoxFlat)normal.Duplicate();
                hover.BgColor = UiColor.WithAlpha(Palette.Line, 0.08f);
                var on = Chamfer(LIGHT, 6, 1, LIGHT, 8f, corners);
                b.AddThemeStyleboxOverride("normal", normal);
                b.AddThemeStyleboxOverride("hover", hover);
                b.AddThemeStyleboxOverride("pressed", on);
                b.AddThemeStyleboxOverride("hover_pressed", on);
                b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
                b.AddThemeColorOverride("font_color", TEXT);
                b.AddThemeColorOverride("font_hover_color", TEXT);
                b.AddThemeColorOverride("font_pressed_color", INK);
                b.AddThemeColorOverride("font_hover_pressed_color", Palette.White);
                int idx = i;
                b.Pressed += () =>
                {
                    Play("ui_select", -6.0);
                    onChange?.Invoke(idx);
                };
                h.AddChild(b);
            }
            return h;
        }

        // ------------------------------------------------------------------ slider, styled_slider, stepper

        /// <summary>ui.gd slider: a styled slider (280 x 44) and its whole value in light teal digits on the right;
        /// `onChange` gets each new value.</summary>
        public static UiBox Slider(double value, double minV, double maxV, Action<double> onChange)
        {
            var h = new UiBox(false);
            h.Separation = 12;
            var s = StyledSlider(value, minV, maxV);
            s.CustomMinimumSize = new Vector2(280f, 44f);
            var v = Label(IntText(value), 22, Palette.White, "number");
            UiLayout.SetCustomMinimumSize(v, new Vector2(54f, 0f));
            v.style.unityTextAlign = TextAnchor.MiddleRight;   // horizontal RIGHT, vertical CENTER
            s.ValueChanged += val =>
            {
                v.text = IntText(val);
                onChange?.Invoke(val);
            };
            h.AddChild(s);
            h.AddChild(v);
            return h;
        }

        /// <summary>ui.gd styled_slider: HSlider in the kit's look: dark track, teal fill, white grip (whole
        /// steps; it takes the row's room and sits in its middle).</summary>
        public static UiSlider StyledSlider(double value, double minV, double maxV)
        {
            var s = new UiSlider();
            s.MinValue = minV;
            s.MaxValue = maxV;
            s.Step = 1.0;
            s.Value = value;
            UiLayout.SetSizeFlagsHorizontal(s, UiLayout.SIZE_EXPAND_FILL);
            UiLayout.SetSizeFlagsVertical(s, UiLayout.SIZE_SHRINK_CENTER);
            s.focusable = false;
            var track = Box(UiColor.WithAlpha(Palette.Line, 0.16f), 2, 0, Color.clear, 0f);
            track.ContentMarginTop = 3f;
            track.ContentMarginBottom = 3f;
            var fill = Box(Palette.White, 2, 0, Color.clear, 0f);
            fill.ContentMarginTop = 3f;
            fill.ContentMarginBottom = 3f;
            s.AddThemeStyleboxOverride("slider", track);
            s.AddThemeStyleboxOverride("grabber_area", fill);
            s.AddThemeStyleboxOverride("grabber_area_highlight", fill);
            s.AddThemeIconOverride("grabber", KnobTexture(Color.white));
            s.AddThemeIconOverride("grabber_highlight", KnobTexture(Palette.White));
            return s;
        }

        /// <summary>ui.gd stepper: value, [-], slider, [+] in one row (the sensitivity rows). The slider is the
        /// "slider" meta of the returned box so presets can move it.</summary>
        public static UiBox Stepper(double value, double minV, double maxV, Action<double> onChange, double step = 1.0)
        {
            var h = new UiBox(false);
            h.Separation = 10;
            var v = Label(IntText(value), 24, TEXT, "number");
            UiLayout.SetCustomMinimumSize(v, new Vector2(52f, 0f));
            v.style.unityTextAlign = TextAnchor.MiddleRight;
            var s = StyledSlider(value, minV, maxV);
            s.CustomMinimumSize = new Vector2(200f, 40f);
            var minus = StepButton("-");
            var plus = StepButton("+");
            minus.Pressed += () => s.Value = Clampf(s.Value - step, minV, maxV);
            plus.Pressed += () => s.Value = Clampf(s.Value + step, minV, maxV);
            s.ValueChanged += val =>
            {
                v.text = IntText(val);
                onChange?.Invoke(val);
            };
            h.AddChild(v);
            h.AddChild(minus);
            h.AddChild(s);
            h.AddChild(plus);
            UiLayout.SetMeta(h, "slider", s);
            return h;
        }

        /// <summary>ui.gd _step_button: a cream square [-] / [+] (teal while held) that plays "ui_click".</summary>
        static UiButton StepButton(string t)
        {
            var b = new UiButton();
            b.text = t;
            b.focusable = false;
            b.CustomMinimumSize = new Vector2(TOUCH_MIN, TOUCH_MIN);
            b.AddThemeFontOverride("bold");
            b.AddThemeFontSizeOverride(26);
            b.AddThemeStyleboxOverride("normal", Box(LIGHT, 2, 0, Color.clear, 0f));
            b.AddThemeStyleboxOverride("hover", Box(new Color(1f, 1f, 1f), 2, 0, Color.clear, 0f));
            b.AddThemeStyleboxOverride("pressed", Box(ACCENT, 2, 0, Color.clear, 0f));
            b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            b.AddThemeColorOverride("font_color", Palette.White);
            b.AddThemeColorOverride("font_hover_color", Palette.White);
            b.AddThemeColorOverride("font_pressed_color", INK);
            b.Pressed += () => Play("ui_click", -8.0);
            return b;
        }

        // ------------------------------------------------------------------ _knob_texture

        public const int KNOB_WIDTH = 16, KNOB_HEIGHT = 30;
        static readonly Dictionary<string, Texture2D> knobs = new Dictionary<string, Texture2D>(StringComparer.Ordinal);

        /// <summary>ui.gd _knob_texture: the slider grip, a slab of `c` with two grey grip lines, cached per colour
        /// (Color.to_html). Made once per colour, filtered as Godot's canvas draws it (linear); its 2 KB of pixels stay
        /// readable (the tests compare them with Godot's).</summary>
        public static Texture2D KnobTexture(Color c)
        {
            string key = ToHtml(c);
            if (knobs.TryGetValue(key, out var found) && found != null) return found;
            var rows = KnobImage(c);
            var pixels = new Color32[rows.Length];
            for (int y = 0; y < KNOB_HEIGHT; y++)   // Godot's rows go down, a texture's up
                Array.Copy(rows, y * KNOB_WIDTH, pixels, (KNOB_HEIGHT - 1 - y) * KNOB_WIDTH, KNOB_WIDTH);
            var t = new Texture2D(KNOB_WIDTH, KNOB_HEIGHT, TextureFormat.RGBA32, false)
            {
                name = "knob " + key,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            t.SetPixels32(pixels);
            t.Apply(false, false);
            knobs[key] = t;
            return t;
        }

        /// <summary>The grip's pixels as _knob_texture sets them (Image.set_pixel on RGBA8), Godot's rows from the
        /// top: transparent round it, half-transparent corner pixels, two grip lines of Color(0.45, 0.45, 0.45).</summary>
        public static Color32[] KnobImage(Color c)
        {
            const int w = KNOB_WIDTH, hh = KNOB_HEIGHT;
            var img = new Color32[w * hh];
            var line = UiColor.WithAlpha(Palette.Line, 0.62f);
            for (int y = 0; y < hh; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    bool inside = x >= 1 && x <= w - 2 && y >= 2 && y <= hh - 3;
                    bool edge = (x == 1 || x == w - 2) && (y == 2 || y == hh - 3);
                    if (inside && !edge)
                    {
                        var col = c;
                        if ((y == hh / 2 - 3 || y == hh / 2 + 2) && x >= 4 && x <= w - 5) col = line;
                        img[y * w + x] = Rgba8(col);
                    }
                    else if (inside)
                    {
                        img[y * w + x] = Rgba8(UiColor.WithAlpha(c, 0.5f));
                    }
                }
            }
            return img;
        }

        /// <summary>Image.set_pixel on RGBA8: each channel uint8_t(CLAMP(v * 255.0, 0, 255)), cut, not rounded.</summary>
        static Color32 Rgba8(Color c) => new Color32(Byte8(c.r), Byte8(c.g), Byte8(c.b), Byte8(c.a));

        static byte Byte8(float v)
        {
            double d = v * 255.0;
            return (byte)(d < 0.0 ? 0.0 : d > 255.0 ? 255.0 : d);
        }

        /// <summary>Color.to_html(): "rrggbbaa" in lower-case hex, each channel round(v * 255) (halves away from zero).</summary>
        public static string ToHtml(Color c)
        {
            return Hex2(c.r) + Hex2(c.g) + Hex2(c.b) + Hex2(c.a);
        }

        static string Hex2(float v)
        {
            int n = (int)Math.Round(v * 255f, MidpointRounding.AwayFromZero);
            n = n < 0 ? 0 : n > 255 ? 255 : n;
            return n.ToString("x2", CultureInfo.InvariantCulture);
        }

        // ------------------------------------------------------------------ row, plate_row, section

        /// <summary>ui.gd row: a title (semi, 21 px, `titleW` wide, in the row's middle) and the control taking the
        /// rest of the row.</summary>
        public static UiBox Row(string title, VisualElement control, float titleW = 270f)
        {
            var h = new UiBox(false);
            h.Separation = 16;
            var l = Label(title, 21, TEXT, "semi");
            UiLayout.SetCustomMinimumSize(l, new Vector2(titleW, 0f));
            l.style.unityTextAlign = TextAnchor.MiddleLeft;   // vertical_alignment CENTER
            UiLayout.SetSizeFlagsVertical(l, UiLayout.SIZE_SHRINK_CENTER);
            h.AddChild(l);
            UiLayout.SetSizeFlagsHorizontal(control, UiLayout.SIZE_EXPAND_FILL);
            h.AddChild(control);
            return h;
        }

        /// <summary>ui.gd plate_row: a setting row on its own dark plate: title (and an optional dim note under it,
        /// wrapped at `titleW`) on the left, the control on the right.</summary>
        public static UiPanel PlateRow(string title, VisualElement control, string note = "", float titleW = 300f)
        {
            var p = new UiPanel();
            var st = Chamfer(ROW, 6, 0, Color.clear, 14f);
            st.ContentMarginTop = 6f;
            st.ContentMarginBottom = 6f;
            p.AddThemeStyleboxOverride("panel", st);
            UiLayout.SetCustomMinimumSize(p, new Vector2(0f, 54f));
            var h = new UiBox(false);
            h.Separation = 16;
            p.AddChild(h);
            var v = new UiBox(true);
            v.Separation = -2;
            UiLayout.SetCustomMinimumSize(v, new Vector2(titleW, 0f));
            v.Alignment = UiBox.AlignmentMode.Center;
            UiLayout.SetSizeFlagsVertical(v, UiLayout.SIZE_FILL);
            v.AddChild(Label(title, 21, TEXT, "bold"));
            if (!string.IsNullOrEmpty(note))
            {
                var n = Label(note, 18, TEXT_DIM, "semi");
                n.style.whiteSpace = WhiteSpace.Normal;          // autowrap_mode WORD_SMART
                UiLayout.SetCustomMinimumSize(n, new Vector2(titleW, 0f));
                n.style.width = titleW;                          // a wrapped Label is as wide as its minimum
                v.AddChild(n);
            }
            h.AddChild(v);
            UiLayout.SetSizeFlagsHorizontal(control, UiLayout.SIZE_EXPAND_FILL);
            UiLayout.SetSizeFlagsVertical(control, UiLayout.SIZE_SHRINK_CENTER);
            h.AddChild(control);
            return p;
        }

        /// <summary>ui.gd section: section header: a thin teal bar, then the title in cream bold caps.</summary>
        public static UiBox Section(string title, int size = 20)
        {
            var h = new UiBox(false);
            h.Separation = 10;
            var bar = new UiColorRect { Color = UiColor.WithAlpha(Palette.Line, 0.34f) };
            UiLayout.SetCustomMinimumSize(bar, new Vector2(4f, (float)(size * 0.95)));
            UiLayout.SetSizeFlagsVertical(bar, UiLayout.SIZE_SHRINK_CENTER);
            bar.pickingMode = PickingMode.Ignore;
            h.AddChild(bar);
            var l = Label(GStr.ToUpper(title), size, TEXT, "bold");
            l.style.unityTextAlign = TextAnchor.MiddleLeft;
            h.AddChild(l);
            h.pickingMode = PickingMode.Ignore;
            return h;
        }

        // ------------------------------------------------------------------ help_button, show_tooltip

        /// <summary>
        /// ui.gd help_button: a small "?" square beside a section title (node "Help"): a tap shows `text` in a
        /// tooltip (a dark box with a thin teal border) under it; a tap anywhere closes it. The touch area is
        /// TOUCH_MIN square, the square drawn `size`; the "?" (HudDraw.text in Godot) is a child Label "Glyph",
        /// heavy, 0.6 of the square, in its middle.
        /// </summary>
        public static UiButton HelpButton(string text, float size = 36f)
        {
            var b = new UiButton();
            b.name = "Help";
            b.focusable = false;
            b.CustomMinimumSize = new Vector2(TOUCH_MIN, TOUCH_MIN);   // the touch area; the square drawn is `size`
            UiLayout.SetSizeFlagsVertical(b, UiLayout.SIZE_SHRINK_CENTER);
            foreach (var st in new[] { "normal", "hover", "pressed", "hover_pressed", "focus" })
                b.AddThemeStyleboxOverride(st, new StyleBoxEmpty());
            var glyph = Label("?", (int)(size * 0.6), TEXT, "heavy");
            glyph.name = "Glyph";
            FullRect(glyph);
            glyph.style.unityTextAlign = TextAnchor.MiddleCenter;
            b.Add(glyph);
            b.Draw += mgc =>
            {
                DrawHelp(b, drawCanvas, b.Size, size);
                drawCanvas.Paint(mgc);
            };
            UiLayout.SetMeta(b, "help", text);
            b.Pressed += () =>
            {
                Play("ui_click", -4.0);
                ShowTooltip(b, text);
            };
            return b;
        }

        /// <summary>help_button's draw: the square (teal while held, lighter under the pointer) and its 1 px border
        /// (light teal while held).</summary>
        public static void DrawHelp(UiButton b, PolyCanvas ci, Vector2 buttonSize, float size)
        {
            var r = new Rect((buttonSize - new Vector2(size, size)) * 0.5f, new Vector2(size, size));
            bool on = b.IsPressed();
            ci.DrawRect(r, on ? UiColor.WithAlpha(ACCENT, 0.35f) : UiColor.WithAlpha(b.IsHovered() ? UiColor.Lightened(CARD, 0.1f) : CARD, 0.95f));
            ci.DrawRect(r, on ? ACCENT_LINE : UiColor.WithAlpha(Palette.Line, 0.18f), false, 1f);
        }

        /// <summary>
        /// ui.gd show_tooltip: the tooltip of a "?" (help_button) under `at`, on its own layer over everything
        /// (node "HelpTip", on the panel's root after every scene's UI); a tap anywhere closes it, and it goes
        /// when `at` leaves the screen. The text ("HelpTipText", semi 17 px) wraps at 420 px in a dark box with a
        /// teal border, placed by TooltipPosition once its size is known.
        /// </summary>
        public static VisualElement ShowTooltip(VisualElement at, string text)
        {
            var layer = new VisualElement { name = "HelpTip" };
            FullRect(layer);
            layer.pickingMode = PickingMode.Ignore;   // a CanvasLayer takes no touch itself
            var catcher = FullRect(new VisualElement());
            catcher.pickingMode = PickingMode.Position;   // MOUSE_FILTER_STOP
            catcher.RegisterCallback<PointerDownEvent>(e =>
            {
                layer.RemoveFromHierarchy();
                e.StopPropagation();
            });
            layer.Add(catcher);
            var tip = new UiPanel();
            tip.AddThemeStyleboxOverride("panel", Box(UiColor.WithAlpha(PAGE_BOTTOM, 0.88f), 0, 1, UiColor.WithAlpha(Palette.Line, 0.34f), 14f));
            tip.pickingMode = PickingMode.Ignore;
            tip.style.position = Position.Absolute;
            tip.style.visibility = Visibility.Hidden;   // shown once placed
            var l = Label(text, 17, TEXT, "semi");
            l.name = "HelpTipText";
            l.style.whiteSpace = WhiteSpace.Normal;     // autowrap_mode WORD_SMART
            UiLayout.SetCustomMinimumSize(l, new Vector2(420f, 0f));
            l.style.width = 420f;                       // a wrapped Label is as wide as its minimum
            tip.AddChild(l);
            catcher.Add(tip);
            tip.RegisterCallback<GeometryChangedEvent>(_ => PlaceTooltip(at, tip));
            at.panel?.visualTree.Add(layer);
            EventCallback<DetachFromPanelEvent> gone = null;
            gone = _ =>
            {
                at.UnregisterCallback(gone);
                layer.RemoveFromHierarchy();
            };
            at.RegisterCallback(gone);
            return layer;
        }

        /// <summary>Android back while a "?"'s tooltip is open: it closes, as with a tap (true: there was one, and nothing under it
        /// is asked).</summary>
        public static bool CloseTooltip(IPanel panel)
        {
            var top = panel?.visualTree;
            for (int i = top == null ? -1 : top.childCount - 1; i >= 0; i--)
            {
                if (!string.Equals(top[i].name, "HelpTip", StringComparison.Ordinal))
                    continue;
                top[i].RemoveFromHierarchy();
                return true;
            }
            return false;
        }

        static void PlaceTooltip(VisualElement at, UiPanel tip)
        {
            var root = tip.panel?.visualTree;
            if (root == null) return;
            var pos = TooltipPosition(at.worldBound, root.layout.size, tip.layout.size);
            if (!UiLayout.Is(tip.style.left, pos.x)) tip.style.left = pos.x;
            if (!UiLayout.Is(tip.style.top, pos.y)) tip.style.top = pos.y;
            tip.style.visibility = Visibility.Visible;
        }

        /// <summary>show_tooltip's placement: under `at` (its rect on the canvas), kept 8 px inside the canvas
        /// (`viewport`); above it when it does not fit below.</summary>
        public static Vector2 TooltipPosition(Rect at, Vector2 viewport, Vector2 tipSize)
        {
            double lo = 8.0, hi = viewport.x - tipSize.x - 8.0;
            double x = at.x < lo ? lo : at.x > hi ? hi : at.x;   // clampf
            double below = at.yMax + 6.0;
            double y = below + tipSize.y < viewport.y - 8.0 ? below : Math.Max(8.0, at.y - tipSize.y - 6.0);
            return new Vector2((float)x, (float)y);
        }

        // ------------------------------------------------------------------ style_scroll, drag_scroll

        /// <summary>ui.gd style_scroll: thin scrollbar in the kit's look (dark track, light grip that turns teal
        /// when dragged), 8 px wide.</summary>
        public static void StyleScroll(UiScroll sc)
        {
            var bar = sc.GetVScrollBar();
            var track = Box(UiColor.WithAlpha(Palette.Line, 0.04f), 2, 0, Color.clear, 0f);
            track.ContentMarginLeft = 3f;
            track.ContentMarginRight = 3f;
            var grip = Box(UiColor.WithAlpha(Palette.Line, 0.42f), 2, 0, Color.clear, 0f);
            var gripHi = Box(UiColor.WithAlpha(Palette.Line, 0.62f), 2, 0, Color.clear, 0f);
            var gripOn = Box(ACCENT, 2, 0, Color.clear, 0f);
            bar.AddThemeStyleboxOverride("scroll", track);
            bar.AddThemeStyleboxOverride("scroll_focus", track);
            bar.AddThemeStyleboxOverride("grabber", grip);
            bar.AddThemeStyleboxOverride("grabber_highlight", gripHi);
            bar.AddThemeStyleboxOverride("grabber_pressed", gripOn);
            bar.CustomMinimumSize = new Vector2(8f, 0f);
        }

        /// <summary>
        /// ui.gd drag_scroll: a finger drag scrolls `sc` wherever it starts on its rows. Buttons and plates keep a
        /// touch to themselves (MOUSE_FILTER_STOP), so only the gaps between rows would scroll: every such control
        /// under `content` passes the touch on to `sc` too. A tap still presses the button under it; once the
        /// finger moves SCROLL_DEADZONE px the list scrolls and that press is dropped. Call it again whenever the
        /// rows are built again.
        /// </summary>
        public static void DragScroll(UiScroll sc, VisualElement content)
        {
            sc.ScrollDeadzone = SCROLL_DEADZONE;
            PassTouches(content);
        }

        /// <summary>find_children("*", "Control", true, false): every control below `parent`, STOP made PASS.</summary>
        static void PassTouches(VisualElement parent)
        {
            for (int i = 0; i < parent.childCount; i++)
            {
                var c = parent[i];
                if (UiLayout.GetMouseFilter(c) == UiLayout.MOUSE_FILTER_STOP) UiLayout.SetMouseFilter(c, UiLayout.MOUSE_FILTER_PASS);
                PassTouches(c);
            }
        }

        // ------------------------------------------------------------------ icon, glyph_button, close_button

        /// <summary>ui.gd icon: a white glyph from assets/ui/icons/ (tinted), fitted into `size` px; it lets
        /// touches through.</summary>
        public static UiTextureRect Icon(string iconName, float size = 28f, Color? tint = null)
        {
            var t = new UiTextureRect();
            t.Texture = IconTexture(iconName);
            UiLayout.SetCustomMinimumSize(t, new Vector2(size, size));
            t.Modulate = tint ?? TEXT;
            t.pickingMode = PickingMode.Ignore;
            return t;
        }

        /// <summary>ui.gd glyph_button: a small square glyph button (top-bar settings, close): dark translucent
        /// tile, cream glyph (light teal while held); falls back to `fallbackText` when the icon file is
        /// missing.</summary>
        public static UiButton GlyphButton(string iconName, float size = 48f, string fallbackText = "")
        {
            var b = new UiButton();
            b.CustomMinimumSize = new Vector2(size, size);
            b.focusable = false;
            var tex = IconTexture(iconName);
            if (tex != null)
            {
                b.Icon = tex;
                b.ExpandIcon = true;
                b.IconAlignment = UiButton.HorizontalAlignment.Center;
                b.AddThemeConstantOverride("icon_max_width", (int)(size * 0.62));
            }
            else
            {
                b.text = fallbackText;
                b.AddThemeFontOverride("bold");
                b.AddThemeFontSizeOverride((int)(size * 0.42));
            }
            b.AddThemeStyleboxOverride("normal", Chamfer(new Color(0f, 0f, 0f, 0.72f), 6, 1, UiColor.WithAlpha(Palette.Line, 0.18f), 6f));
            b.AddThemeStyleboxOverride("hover", Chamfer(UiColor.WithAlpha(Palette.Line, 0.13f), 6, 1, UiColor.WithAlpha(Palette.Line, 0.18f), 6f));
            b.AddThemeStyleboxOverride("pressed", Chamfer(UiColor.WithAlpha(ACCENT, 0.35f), 6, 1, ACCENT, 6f));
            b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            b.AddThemeColorOverride("icon_normal_color", TEXT);
            b.AddThemeColorOverride("icon_hover_color", Color.white);
            b.AddThemeColorOverride("icon_pressed_color", ACCENT_LINE);
            b.Pressed += () => Play("ui_click", -4.0);
            return b;
        }

        /// <summary>ui.gd close_button: close button: a square dark plate with the house cut and a drawn X (the caller
        /// names it "Close"); a tap plays "ui_back".</summary>
        public static UiButton CloseButton(float size = 52f)
        {
            var b = new UiButton();
            b.CustomMinimumSize = new Vector2(size, size);
            b.focusable = false;
            b.AddThemeStyleboxOverride("normal", Chamfer(UiColor.WithAlpha(PAGE_BOTTOM, 0.84f), 10, 1, UiColor.WithAlpha(Palette.Line, 0.18f), 0f));
            b.AddThemeStyleboxOverride("hover", Chamfer(UiColor.WithAlpha(CARD, 0.92f), 10, 1, UiColor.WithAlpha(Palette.Line, 0.34f), 0f));
            b.AddThemeStyleboxOverride("pressed", Chamfer(UiColor.WithAlpha(ACCENT, 0.4f), 10, 1, ACCENT, 0f));
            b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            b.Draw += mgc =>
            {
                DrawCloseX(drawCanvas, b.Size);
                drawCanvas.Paint(mgc);
            };
            b.Pressed += () => Play("ui_back", -4.0);
            return b;
        }

        /// <summary>close_button's draw for a button of `s`: the X (2.5 px lines, 0.22 of the width from the
        /// middle).</summary>
        public static void DrawCloseX(PolyCanvas ci, Vector2 s)
        {
            var c = s * 0.5f;
            float r = s.x * 0.22f;
            ci.DrawLine(c - new Vector2(r, r), c + new Vector2(r, r), TEXT, 2.5f, true);
            ci.DrawLine(c + new Vector2(-r, r), c + new Vector2(r, -r), TEXT, 2.5f, true);
        }

        // ------------------------------------------------------------------ blur_shade

        /// <summary>int(Game.settings.get("graphics", 1)): the graphics level (0 LOW .. 3 EXTREME) blur_shade
        /// looks at; the data lane's GameState when it is registered, else 1. Tests set their own.</summary>
        public static Func<long> GraphicsLevel = DefaultGraphicsLevel;

        static long DefaultGraphicsLevel()
        {
            return Services.TryGet<GameState>(out var game) ? GV.Int(game.Settings.Get("graphics", 1L)) : 1L;
        }

        /// <summary>
        /// ui.gd blur_shade: the shade behind a popup or a page over the lobby: the screen under it blurred and
        /// darkened to about half (UiBlurShade, node "BlurShade": keep = clampf(1 - dim * 0.7, 0.2, 0.8)), or at
        /// LOW graphics the plain black shade (`dim` its alpha, node "Shade"). It takes the touches on it.
        /// </summary>
        public static VisualElement BlurShade(float dim = 0.72f)
        {
            if (GraphicsLevel() <= 0)
            {
                var r = new UiColorRect { name = "Shade", Color = new Color(0f, 0f, 0f, dim) };
                r.pickingMode = PickingMode.Position;
                return r;
            }
            float keep = (float)Clampf(1.0 - dim * 0.7, 0.2, 0.8);
            var shade = new UiBlurShade(keep);
            shade.pickingMode = PickingMode.Position;
            return shade;
        }

        // ------------------------------------------------------------------ draw_tick_corner, draw_hazard

        /// <summary>ui.gd draw_tick_corner: a teal corner triangle with an ink tick (selected / equipped marker) for a
        /// card of `card_size`, placed in its bottom-right corner.</summary>
        public static void DrawTickCorner(PolyCanvas ci, Vector2 cardSize, float s = 30f)
        {
            var e = cardSize;
            tick3[0] = new Vector2(e.x, e.y - s);
            tick3[1] = e;
            tick3[2] = new Vector2(e.x - s, e.y);
            ci.DrawColoredPolygon(tick3, ACCENT);
            var a = new Vector2(e.x - s * 0.40f, e.y - s * 0.22f);
            tick3[0] = a + new Vector2(-s * 0.16f, -s * 0.14f);
            tick3[1] = a;
            tick3[2] = a + new Vector2(s * 0.26f, -s * 0.34f);
            ci.DrawPolyline(tick3, Palette.OnAccent, Mathf.Max(2f, s * 0.08f), true);
        }

        static readonly Vector2[] tick3 = new Vector2[3];   // (the canvas copies the points: reused)

        /// <summary>
        /// The house sign wherever a page ported ui.gd's draw_hazard: thin wave lines in `col` over `bg` (light teal over
        /// deep ink when not given; a clear bg puts them straight onto what is below), a wave five times `stripe` long. A
        /// strip gets one line along it, an upright one an upright line, a larger rect rows of them. A page that asks for
        /// the accent gets its light tone: the accent itself is too dark for a thin line.
        /// </summary>
        public static void DrawHazard(PolyCanvas ci, Rect r, float stripe = 8f, Color? col = null, Color? bg = null)
        {
            Color c = WaveColor(col), b = bg ?? UiColor.WithAlpha(PAGE_BOTTOM, 0.88f);
            if (b.a > 0f) ci.DrawRect(r, b);
            for (int i = 0, rows = WaveRows(r); i < rows; i++)
            {
                WaveRow(r, i, rows, stripe);
                ci.DrawPolyline(wave, c, WAVE_WIDTH, true);
            }
        }

        /// <summary>The same on the HUD's canvas.</summary>
        public static void DrawHazard(ICanvas2D ci, Rect r, float stripe = 8f, Color? col = null, Color? bg = null)
        {
            Color c = WaveColor(col), b = bg ?? UiColor.WithAlpha(PAGE_BOTTOM, 0.88f);
            if (b.a > 0f) ci.DrawRect(r, b);
            for (int i = 0, rows = WaveRows(r); i < rows; i++)
            {
                WaveRow(r, i, rows, stripe);
                ci.DrawPolyline(wave, c, WAVE_WIDTH, true);
            }
        }

        static Color WaveColor(Color? asked) => asked is Color c && c != ACCENT ? c : ACCENT_LINE;

        /// <summary>How thick the house sign's line is, and how far apart its rows are in a larger rect.</summary>
        const float WAVE_WIDTH = 1.5f, WAVE_ROW = 12f;

        static int WaveRows(Rect r) => Mathf.Max(1, (int)(Mathf.Min(r.width, r.height) / WAVE_ROW));

        /// <summary>The wave line number `row` of `rows` in `r`, into `wave`.</summary>
        static void WaveRow(Rect r, int row, int rows, float stripe)
        {
            bool upright = r.height > r.width;
            double from = upright ? r.y : r.x, to = upright ? r.yMax : r.xMax;
            double band = (upright ? r.width : r.height) / (double)rows, middle = (upright ? r.x : r.y) + band * (row + 0.5);
            WavePoints(wave, from, to, middle, Math.Min(Math.Max(0.0, (band - WAVE_WIDTH) * 0.5), 3.0), stripe * 5.0);
            if (!upright) return;
            for (int i = 0; i < wave.Count; i++) wave[i] = new Vector2(wave[i].y, wave[i].x);
        }

        // ------------------------------------------------------------------ popup_header, popup_body

        /// <summary>
        /// ui.gd popup_header: a popup's header: a dark card strip ("Strip") with the house cut and the title in cream
        /// caps ("Title"), standing in the body's ink with a light wave line between them, and the close X on a deeper
        /// tile at the right end (the tile is a Button named "Close": connect its Pressed).
        /// </summary>
        public static UiBox PopupHeader(string title, int size = 26, float height = 56f)
        {
            var h = new UiBox(false);
            h.Separation = 0;
            UiLayout.SetCustomMinimumSize(h, new Vector2(0f, height));
            var strip = new VisualElement { name = "Strip" };
            UiLayout.SetSizeFlagsHorizontal(strip, UiLayout.SIZE_EXPAND_FILL);
            strip.pickingMode = PickingMode.Ignore;
            strip.generateVisualContent += mgc =>
            {
                DrawPopupStrip(drawCanvas, strip.layout.size);
                drawCanvas.Paint(mgc);
            };
            h.AddChild(strip);
            var t = Label(GStr.ToUpper(title), size, TEXT, "bold");
            t.name = "Title";
            FullRect(t);
            t.style.left = 26f;      // offset_left = 26
            t.style.bottom = 6f;     // offset_bottom = -6
            t.style.unityTextAlign = TextAnchor.MiddleLeft;
            strip.Add(t);
            var close = new UiButton { name = "Close" };
            close.CustomMinimumSize = new Vector2(height + 4f, height);
            close.focusable = false;
            close.AddThemeStyleboxOverride("normal", Box(PAGE_BOTTOM, 0, 0, Color.clear, 0f));
            close.AddThemeStyleboxOverride("hover", Box(UiColor.Lightened(CARD, 0.08f), 0, 0, Color.clear, 0f));
            close.AddThemeStyleboxOverride("pressed", Box(UiColor.WithAlpha(ACCENT, 0.45f), 0, 0, Color.clear, 0f));
            close.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            close.Draw += mgc =>
            {
                DrawPopupClose(drawCanvas, close.Size);
                drawCanvas.Paint(mgc);
            };
            close.Pressed += () => Play("ui_back", -4.0);
            h.AddChild(close);
            return h;
        }

        /// <summary>The popup header's cut, and how much of its foot stands in the body's ink.</summary>
        const float STRIP_CUT = 14f, STRIP_WATER = 7f;
        static readonly Vector2[] stripPlate = new Vector2[5];
        static readonly List<Vector2> stripWater = new List<Vector2>(WAVE_STEPS * WAVES_MAX + 3);

        /// <summary>popup_header's strip, `s` its size: the card with its cut, the body's ink at its foot, the wave line on
        /// it.</summary>
        public static void DrawPopupStrip(PolyCanvas ci, Vector2 s)
        {
            HeroPoints(new Rect(Vector2.zero, s), STRIP_CUT, stripPlate);
            ci.DrawColoredPolygon(stripPlate, CARD);
            WavePoints(wave, 0.0, s.x, s.y - STRIP_WATER, 2.5, 48.0);
            stripWater.Clear();
            stripWater.AddRange(wave);
            stripWater.Add(s);
            stripWater.Add(new Vector2(0f, s.y));
            ci.DrawColoredPolygon(stripWater, PAGE_TOP);
            ci.DrawPolyline(wave, ACCENT_LINE, 2f, true);
        }

        /// <summary>popup_header's close tile, `s` its size: the X.</summary>
        public static void DrawPopupClose(PolyCanvas ci, Vector2 s)
        {
            var c = s * 0.5f;
            float r = s.y * 0.2f;
            ci.DrawLine(c - new Vector2(r, r), c + new Vector2(r, r), TEXT, 3f, true);
            ci.DrawLine(c + new Vector2(-r, r), c + new Vector2(r, -r), TEXT, 3f, true);
        }

        /// <summary>ui.gd popup_body: the ink body under a popup_header, flush with it: a faint border on three sides.
        /// Add the content to the returned panel.</summary>
        public static UiPanel PopupBody()
        {
            var body = new UiPanel();
            var st = Box(UiColor.WithAlpha(PAGE_TOP, 0.97f), 0, 0, Color.clear, 26f);
            st.BorderWidthLeft = 1;
            st.BorderWidthRight = 1;
            st.BorderWidthBottom = 1;
            st.BorderColor = UiColor.WithAlpha(Palette.Line, 0.09f);
            st.ContentMarginTop = 18f;
            st.ContentMarginBottom = 22f;
            body.AddThemeStyleboxOverride("panel", st);
            return body;
        }
    }
}
