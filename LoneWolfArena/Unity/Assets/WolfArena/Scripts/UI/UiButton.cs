using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace WolfArena.UI
{
    /// <summary>
    /// Godot's Button as ui.gd builds it, on UI Toolkit's Button: the theme overrides ui.gd sets (a StyleBox and a
    /// font colour per draw mode, the font, its size), BaseButton's draw modes (normal, hover, pressed,
    /// hover_pressed, disabled) from the pointer, the `pressed` and `draw` signals, `disabled` and
    /// custom_minimum_size. It draws the draw mode's StyleBox under its text (its padding is the StyleBoxes'
    /// content margins), then what the `draw` signal adds (a hero button's slab), then its children.
    /// </summary>
    public class UiButton : Button
    {
        /// <summary>BaseButton.DrawMode (Godot's values).</summary>
        public enum DrawMode { Normal = 0, Pressed = 1, Hover = 2, Disabled = 3, HoverPressed = 4 }

        /// <summary>The StyleBox overrides a Button reads ("normal" ... "focus") and its font colour overrides.</summary>
        public static readonly string[] STYLE_NAMES = { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" };

        readonly Dictionary<string, StyleBox> styles = new Dictionary<string, StyleBox>(StringComparer.Ordinal);
        readonly Dictionary<string, Color> colors = new Dictionary<string, Color>(StringComparer.Ordinal);
        Vector2 customMinimumSize;
        bool disabled, buttonPressed, hovering, pressAttempt, pressingInside;
        int pressPointer = PointerId.invalidPointerId;

        static readonly UiMesh boxMesh = new UiMesh();   // a repaint's scratch (the UI runs on one thread)

        /// <summary>Godot's `pressed` signal: a tap that ends on the button (UI Toolkit's clicked), or EmitPressed.</summary>
        public event Action Pressed;

        /// <summary>Godot's `draw` signal: custom drawing over the button's StyleBox and text, under its children.</summary>
        public event Action<MeshGenerationContext> Draw;

        /// <summary>The kind of font ui.gd gave the button (font(kind)), or null.</summary>
        public string FontKind { get; private set; }

        /// <summary>hero_button's meta "style" ("primary", "light", "dark"); null on other buttons.</summary>
        public string HeroStyle;

        /// <summary>hero_button's meta "t0": when it was made (seconds of Time.get_ticks_msec), the sweep's start.</summary>
        public double T0;

        public UiButton()
        {
            enableRichText = false;    // a Godot Button shows its text as it is (a name with "<b>" is not markup)
            var text = generateVisualContent;
            generateVisualContent = PaintStyleBox;    // the StyleBox first, under the text,
            if (text != null) generateVisualContent += text;
            generateVisualContent += PaintDrawSignal; // then the draw signal over both (Godot's order)
            clicked += EmitPressed;
            // BaseButton's status from the pointer (trickling down: the Clickable on this element stops the events)
            RegisterCallback<PointerEnterEvent>(_ => { hovering = true; Refresh(); });
            RegisterCallback<PointerLeaveEvent>(_ => { hovering = false; Refresh(); });
            RegisterCallback<PointerDownEvent>(OnPointerDown, TrickleDown.TrickleDown);
            RegisterCallback<PointerMoveEvent>(OnPointerMove, TrickleDown.TrickleDown);
            RegisterCallback<PointerUpEvent>(OnPointerUp, TrickleDown.TrickleDown);
            RegisterCallback<PointerCancelEvent>(_ => EndPress(), TrickleDown.TrickleDown);
        }

        /// <summary>Emits `pressed` (BaseButton.pressed.emit()).</summary>
        public void EmitPressed() => Pressed?.Invoke();

        /// <summary>Control.size: the button's size on the canvas (once laid out).</summary>
        public Vector2 Size => layout.size;

        /// <summary>Control.custom_minimum_size.</summary>
        public Vector2 CustomMinimumSize
        {
            get => customMinimumSize;
            set
            {
                customMinimumSize = value;
                style.minWidth = value.x;
                style.minHeight = value.y;
            }
        }

        /// <summary>BaseButton.disabled: no taps, the "disabled" StyleBox and font_disabled_color.</summary>
        public bool Disabled
        {
            get => disabled;
            set
            {
                if (disabled == value) return;
                disabled = value;
                SetEnabled(!value);
                if (value) EndPress();
                Refresh();
            }
        }

        /// <summary>BaseButton.button_pressed (status.pressed: a toggle's state; the kit's buttons are not toggles).</summary>
        public bool ButtonPressed
        {
            get => buttonPressed;
            set
            {
                buttonPressed = value;
                Refresh();
            }
        }

        /// <summary>BaseButton.is_pressed(): a button that is no toggle is pressed while a finger holds it.</summary>
        public bool IsPressed() => pressAttempt;

        /// <summary>BaseButton.is_hovered().</summary>
        public bool IsHovered() => hovering;

        /// <summary>BaseButton.get_draw_mode() (keep_pressed_outside off).</summary>
        public DrawMode GetDrawMode()
        {
            if (disabled) return DrawMode.Disabled;
            if (!pressAttempt && hovering) return buttonPressed ? DrawMode.HoverPressed : DrawMode.Hover;
            bool pressing = pressAttempt ? pressingInside : buttonPressed;
            if (pressAttempt && buttonPressed) pressing = !pressing;
            return pressing ? DrawMode.Pressed : DrawMode.Normal;
        }

        /// <summary>For tests and drivers without a pointer: sets BaseButton's status as the pointer would.</summary>
        public void SetPointerStatus(bool hovered, bool held, bool heldInside)
        {
            hovering = hovered;
            pressAttempt = held;
            pressingInside = held && heldInside;
            Refresh();
        }

        // ------------------------------------------------------------------ theme overrides (Control's API)

        public void AddThemeStyleboxOverride(string name, StyleBox box)
        {
            styles[name] = box;
            ApplyPadding();
            MarkDirtyRepaint();
        }

        public StyleBox GetThemeStyleboxOverride(string name) => styles.TryGetValue(name, out var box) ? box : null;

        public void AddThemeColorOverride(string name, Color color)
        {
            colors[name] = color;
            Refresh();
        }

        public bool HasThemeColorOverride(string name) => colors.ContainsKey(name);

        public Color GetThemeColorOverride(string name) => colors.TryGetValue(name, out var c) ? c : UiTheme.DEFAULT_FONT_COLOR;

        public IReadOnlyDictionary<string, Color> ColorOverrides => colors;

        public IReadOnlyDictionary<string, StyleBox> StyleboxOverrides => styles;

        /// <summary>add_theme_font_override("font", UI.font(kind)).</summary>
        public void AddThemeFontOverride(string kind)
        {
            FontKind = kind;
            UiKit.SetFont(this, kind);
        }

        /// <summary>add_theme_font_size_override("font_size", size).</summary>
        public void AddThemeFontSizeOverride(int size) => style.fontSize = size;

        /// <summary>The StyleBox Button draws in a draw mode (Button::_notification NOTIFICATION_DRAW).</summary>
        public StyleBox StyleBoxFor(DrawMode mode)
        {
            switch (mode)
            {
                case DrawMode.HoverPressed: return GetThemeStyleboxOverride("hover_pressed") ?? GetThemeStyleboxOverride("pressed") ?? GetThemeStyleboxOverride("normal");
                case DrawMode.Pressed: return GetThemeStyleboxOverride("pressed") ?? GetThemeStyleboxOverride("normal");
                case DrawMode.Hover: return GetThemeStyleboxOverride("hover") ?? GetThemeStyleboxOverride("normal");
                case DrawMode.Disabled: return GetThemeStyleboxOverride("disabled") ?? GetThemeStyleboxOverride("normal");
                default: return GetThemeStyleboxOverride("normal");
            }
        }

        /// <summary>The font colour Button draws its text with in a draw mode.</summary>
        public Color FontColorFor(DrawMode mode)
        {
            string name;
            switch (mode)
            {
                case DrawMode.HoverPressed: name = HasThemeColorOverride("font_hover_pressed_color") ? "font_hover_pressed_color" : "font_pressed_color"; break;
                case DrawMode.Pressed: name = "font_pressed_color"; break;
                case DrawMode.Hover: name = "font_hover_color"; break;
                case DrawMode.Disabled: name = "font_disabled_color"; break;
                default: name = "font_color"; break;
            }
            return HasThemeColorOverride(name) ? colors[name] : GetThemeColorOverride("font_color");
        }

        // ------------------------------------------------------------------ the pointer

        void OnPointerDown(PointerDownEvent e)
        {
            if (disabled || e.button != 0) return;
            pressAttempt = true;
            pressingInside = true;
            pressPointer = e.pointerId;
            Refresh();
        }

        void OnPointerMove(PointerMoveEvent e)
        {
            if (!pressAttempt || e.pointerId != pressPointer) return;
            bool inside = ContainsPoint(this.WorldToLocal(e.position));
            if (inside == pressingInside) return;
            pressingInside = inside;
            Refresh();
        }

        void OnPointerUp(PointerUpEvent e)
        {
            if (e.pointerId == pressPointer) EndPress();
        }

        void EndPress()
        {
            if (!pressAttempt) return;
            pressAttempt = false;
            pressingInside = false;
            pressPointer = PointerId.invalidPointerId;
            Refresh();
        }

        // ------------------------------------------------------------------ drawing

        /// <summary>The text colour of the draw mode and a repaint (Godot's queue_redraw on a status change).</summary>
        void Refresh()
        {
            style.color = FontColorFor(GetDrawMode());
            MarkDirtyRepaint();
        }

        /// <summary>The padding is the StyleBoxes' content margins (Button::_get_largest_stylebox_size: the largest
        /// of each side over the draw modes).</summary>
        void ApplyPadding()
        {
            float l = 0f, t = 0f, r = 0f, b = 0f;
            foreach (var box in styles.Values)
            {
                if (box == null) continue;
                l = Mathf.Max(l, box.GetMargin(StyleBox.Side.Left));
                t = Mathf.Max(t, box.GetMargin(StyleBox.Side.Top));
                r = Mathf.Max(r, box.GetMargin(StyleBox.Side.Right));
                b = Mathf.Max(b, box.GetMargin(StyleBox.Side.Bottom));
            }
            style.paddingLeft = l;
            style.paddingTop = t;
            style.paddingRight = r;
            style.paddingBottom = b;
        }

        void PaintStyleBox(MeshGenerationContext mgc)
        {
            var box = StyleBoxFor(GetDrawMode());
            if (box == null) return;
            var size = layout.size;
            if (!(size.x > 0f) || !(size.y > 0f)) return;
            box.Draw(boxMesh, new Rect(Vector2.zero, size));
            boxMesh.Paint(mgc);
        }

        void PaintDrawSignal(MeshGenerationContext mgc) => Draw?.Invoke(mgc);
    }

    /// <summary>Godot's PanelContainer as ui.gd builds it: its "panel" StyleBox drawn behind its children, which sit
    /// inside the StyleBox's content margins (the padding).</summary>
    public class UiPanel : VisualElement
    {
        static readonly UiMesh boxMesh = new UiMesh();
        StyleBox panelBox;

        public UiPanel()
        {
            generateVisualContent += Paint;
        }

        /// <summary>The "panel" StyleBox override.</summary>
        public StyleBox Panel
        {
            get => panelBox;
            set
            {
                panelBox = value;
                UiKit.SetPadding(this, value);
                MarkDirtyRepaint();
            }
        }

        /// <summary>add_theme_stylebox_override("panel", box).</summary>
        public void AddThemeStyleboxOverride(string name, StyleBox box)
        {
            if (name == "panel") Panel = box;
        }

        void Paint(MeshGenerationContext mgc)
        {
            if (panelBox == null) return;
            var size = layout.size;
            if (!(size.x > 0f) || !(size.y > 0f)) return;
            panelBox.Draw(boxMesh, new Rect(Vector2.zero, size));
            boxMesh.Paint(mgc);
        }
    }
}
