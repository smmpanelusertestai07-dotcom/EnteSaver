// Ported from the Godot Engine 4.7.2 (Button and BaseButton: scene/gui/button.cpp, base_button.cpp), MIT: Copyright
// (c) 2014-present Godot Engine contributors (see AUTHORS.md); Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur.
// The notice ships with the game (Assets/WolfArena/Licences.txt, "Godot Engine").
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace WolfArena.UI
{
    /// <summary>
    /// Godot's Button as ui.gd builds it, on UI Toolkit's Button: the theme overrides ui.gd sets (a StyleBox and a
    /// font colour per draw mode, the font, its size) over Godot's default theme (the item a button has no
    /// override of), BaseButton's draw modes (normal, hover, pressed, hover_pressed, disabled) from the pointer,
    /// the `pressed` and `draw` signals, `disabled` and custom_minimum_size. It draws the draw mode's StyleBox
    /// under its text (its padding is that box's content margins), then what the `draw` signal adds (a hero
    /// button's slab), then its children. The focus box is not drawn (ui.gd's buttons take no focus). Ported from
    /// the Godot Engine (MIT): its notice ships as Licences.txt's Godot Engine entry. The dip of a held button is the
    /// game's own (PRESS_SCALE: Tools/ported_from/look.txt, THE FORMS OF THE KIT).
    /// </summary>
    public class UiButton : Button
    {
        /// <summary>BaseButton.DrawMode (Godot's values).</summary>
        public enum DrawMode { Normal = 0, Pressed = 1, Hover = 2, Disabled = 3, HoverPressed = 4 }

        /// <summary>The StyleBox overrides a Button reads ("normal" ... "focus") and its font colour overrides.</summary>
        public static readonly string[] STYLE_NAMES = { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" };

        readonly Dictionary<string, StyleBox> styles = new Dictionary<string, StyleBox>(StringComparer.Ordinal);
        readonly Dictionary<string, Color> colors = new Dictionary<string, Color>(StringComparer.Ordinal);
        readonly Dictionary<string, int> constants = new Dictionary<string, int>(StringComparer.Ordinal);
        Vector2 customMinimumSize;
        bool disabled, buttonPressed, hovering, pressAttempt, pressingInside, releasedInside, clipText, flat, expandIcon;
        int pressPointer = PointerId.invalidPointerId;
        readonly Click click;
        UiButtonGroup group;
        Texture2D icon;
        HorizontalAlignment iconAlignment = HorizontalAlignment.Left;

        static readonly UiMesh boxMesh = new UiMesh();   // a repaint's scratch (the UI runs on one thread)

        /// <summary>Godot 4.7.2's default theme for Button (the game sets no theme): the colours a Button draws its
        /// text and icon with where it has no override of the item (Goldens/UI/ui_kit.json button_theme).</summary>
        public static readonly IReadOnlyDictionary<string, Color> DEFAULT_COLORS = new Dictionary<string, Color>(StringComparer.Ordinal)
        {
            { "font_color", new Color(0.875f, 0.875f, 0.875f, 1f) },
            { "font_hover_color", new Color(0.95f, 0.95f, 0.95f, 1f) },
            { "font_pressed_color", new Color(1f, 1f, 1f, 1f) },
            { "font_hover_pressed_color", new Color(1f, 1f, 1f, 1f) },
            { "font_focus_color", new Color(0.95f, 0.95f, 0.95f, 1f) },
            { "font_disabled_color", new Color(0.875f, 0.875f, 0.875f, 0.5f) },
            { "icon_normal_color", new Color(1f, 1f, 1f, 1f) },
            { "icon_hover_color", new Color(1f, 1f, 1f, 1f) },
            { "icon_pressed_color", new Color(1f, 1f, 1f, 1f) },
            { "icon_hover_pressed_color", new Color(1f, 1f, 1f, 1f) },
            { "icon_focus_color", new Color(1f, 1f, 1f, 1f) },
            { "icon_disabled_color", new Color(1f, 1f, 1f, 0.4f) },
        };

        /// <summary>Godot's default theme: Button icon_disabled_color.</summary>
        public static readonly Color DEFAULT_ICON_DISABLED_COLOR = DEFAULT_COLORS["icon_disabled_color"];

        /// <summary>Godot 4.7.2's default theme for Button: the StyleBoxes a Button draws where it has no override of
        /// the box (the theme has no hover_pressed box; its focus box is not drawn here). Shared by every button, as
        /// the theme's are: not to be changed.</summary>
        public static readonly IReadOnlyDictionary<string, StyleBox> DEFAULT_STYLES = new Dictionary<string, StyleBox>(StringComparer.Ordinal)
        {
            { "normal", DefaultBox(new Color(0.1f, 0.1f, 0.1f, 0.6f)) },
            { "hover", DefaultBox(new Color(0.225f, 0.225f, 0.225f, 0.6f)) },
            { "pressed", DefaultBox(new Color(0f, 0f, 0f, 0.6f)) },
            { "disabled", DefaultBox(new Color(0.1f, 0.1f, 0.1f, 0.3f)) },
        };

        /// <summary>The default theme's Button box: content margins 4, corner radius 3 drawn with 5 segments.</summary>
        static StyleBoxFlat DefaultBox(Color bg)
        {
            var box = new StyleBoxFlat { BgColor = bg, CornerDetail = 5 };
            box.SetCornerRadiusAll(3);
            box.ContentMarginLeft = box.ContentMarginTop = box.ContentMarginRight = box.ContentMarginBottom = 4f;
            return box;
        }

        /// <summary>Godot's `pressed` signal: a tap that ends on the button (UI Toolkit's clicked), or EmitPressed.</summary>
        public event Action Pressed;

        /// <summary>Godot's `toggled(toggled_on)` signal (toggle_mode buttons).</summary>
        public event Action<bool> Toggled;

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
            style.unityTextAlign = TextAnchor.MiddleCenter;   // Button.alignment CENTER, the line in the middle
            var text = generateVisualContent;
            generateVisualContent = PaintStyleBox;    // the StyleBox first, under the text,
            if (text != null) generateVisualContent += text;
            generateVisualContent += PaintDrawSignal; // then the draw signal over both (Godot's order)
            click = new Click(this);
            clickable = click;
            FingerWatch.OnePressPerFinger(this);
            // BaseButton's status from the pointer (trickling down: the Clickable on this element stops the events)
            RegisterCallback<PointerEnterEvent>(_ => { hovering = true; Refresh(); });
            RegisterCallback<PointerLeaveEvent>(_ => { hovering = false; Refresh(); });
            RegisterCallback<PointerDownEvent>(OnPointerDown, TrickleDown.TrickleDown);
            RegisterCallback<PointerMoveEvent>(OnPointerMove, TrickleDown.TrickleDown);
            RegisterCallback<PointerUpEvent>(OnPointerUp, TrickleDown.TrickleDown);
            RegisterCallback<PointerCancelEvent>(OnPointerCancel, TrickleDown.TrickleDown);
            // a scrolling list took the finger over (UiScroll past its dead zone): the press is dropped, as Godot's
            // BaseButton does on NOTIFICATION_SCROLL_BEGIN
            RegisterCallback<PointerCaptureOutEvent>(_ => EndPress());
            RegisterCallback<DetachFromPanelEvent>(_ => LeavePage());
            Refresh();   // the default theme's normal look until overrides come
        }

        /// <summary>UI Toolkit's click (a press and its release on the button), which can be told that its finger is
        /// gone. It is one when the finger was on the button after its last move, as Godot has it (BaseButton's
        /// pressing_inside): a release may come with the place of another finger that is down (FingerWatch), and a tap
        /// was lost while a thumb rested on the screen.</summary>
        sealed class Click : Clickable
        {
            readonly UiButton button;

            public Click(UiButton button) : base(button.EmitPressed) => this.button = button;

            public void Drop() => active = false;

            protected override void ProcessUpEvent(EventBase evt, Vector2 localPosition, int pointerId)
            {
                bool pressed = button.releasedInside && button.enabledInHierarchy;
                button.releasedInside = false;
                ProcessCancelEvent(evt, pointerId);    // the pointer is given back
                if (pressed) Invoke(evt);
            }
        }

        /// <summary>A tap: BaseButton.on_action_event's release inside the button. A toggle_mode button flips its
        /// state first (in a ButtonGroup it stays pressed and the group's other buttons are released), emits
        /// `toggled`, then `pressed` (Godot's order).</summary>
        public void EmitPressed()
        {
            if (ToggleMode)
            {
                buttonPressed = !buttonPressed;
                UnpressGroup();
                Toggled?.Invoke(buttonPressed);
                Refresh();
            }
            Pressed?.Invoke();
        }

        /// <summary>BaseButton.toggle_mode.</summary>
        public bool ToggleMode { get; set; }

        /// <summary>BaseButton.button_group: at most one of its toggle buttons is pressed.</summary>
        public UiButtonGroup ButtonGroup
        {
            get => group;
            set
            {
                group?.Buttons.Remove(this);
                group = value;
                if (value != null && !value.Buttons.Contains(this)) value.Buttons.Add(this);
            }
        }

        /// <summary>BaseButton._unpress_group: a pressed toggle in a group stays pressed (allow_unpress is off) and
        /// releases the group's others.</summary>
        void UnpressGroup()
        {
            if (group == null) return;
            if (ToggleMode && !group.AllowUnpress) buttonPressed = true;
            foreach (var other in group.Buttons)
            {
                if (other == this) continue;
                other.ButtonPressed = false;
            }
        }

        /// <summary>Button.clip_text: the text is cut at the button's edge and does not widen it (the button is as
        /// wide as its custom_minimum_size, or as a container makes it).</summary>
        public bool ClipText
        {
            get => clipText;
            set
            {
                clipText = value;
                style.overflow = value ? Overflow.Hidden : Overflow.Visible;
                if (value) style.width = customMinimumSize.x;
                else style.width = StyleKeyword.Null;
            }
        }

        /// <summary>Button.icon, drawn over the StyleBox and under the text. With a text and icon_alignment LEFT, the
        /// icon and h_separation take their width from the text's room: the text is centred in what is left right
        /// of them (Button's NOTIFICATION_DRAW), and the button's minimum width counts them (get_minimum_size).</summary>
        public Texture2D Icon
        {
            get => icon;
            set
            {
                icon = value;
                Refresh();
            }
        }

        /// <summary>Godot's default theme: Button h_separation (the room between a button's icon and its text).</summary>
        public const int DEFAULT_H_SEPARATION = 4;

        /// <summary>Button.expand_icon: the icon is scaled to fit the button (keeping its shape, at most
        /// icon_max_width wide).</summary>
        public bool ExpandIcon
        {
            get => expandIcon;
            set
            {
                expandIcon = value;
                Refresh();      // (the icon's width is part of the text's padding)
            }
        }

        /// <summary>Button.flat: the draw mode's StyleBox (the theme's too) is not drawn; its content margins still
        /// pad the button.</summary>
        public bool Flat
        {
            get => flat;
            set
            {
                flat = value;
                MarkDirtyRepaint();
            }
        }

        /// <summary>Button.icon_alignment (ui.gd only centres icons).</summary>
        public HorizontalAlignment IconAlignment
        {
            get => iconAlignment;
            set
            {
                iconAlignment = value;
                Refresh();      // (only a left icon takes room from the text)
            }
        }

        /// <summary>HorizontalAlignment (Godot's values).</summary>
        public enum HorizontalAlignment { Left = 0, Center = 1, Right = 2, Fill = 3 }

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
                if (clipText) style.width = value.x;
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
                UiKit.HeroCaptionColor(this);
                Refresh();
            }
        }

        /// <summary>BaseButton.button_pressed (status.pressed: a toggle's state; the kit's buttons are not toggles).</summary>
        public bool ButtonPressed
        {
            get => buttonPressed;
            set
            {
                if (buttonPressed == value) return;
                buttonPressed = value;
                if (value && ToggleMode) UnpressGroup();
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
            seenUntil = 0L;
            Refresh();
        }

        // ------------------------------------------------------------------ the dip under the thumb

        /// <summary>How big a held button is drawn. One wider than PRESS_WIDE (canvas px) moves less, since its edges would go
        /// too far, and one wider than PRESS_STILL (a row across a page, the unseen button round a popup) stands still.</summary>
        public const float PRESS_SCALE = 0.96f, PRESS_SCALE_WIDE = 0.98f, PRESS_WIDE = 300f, PRESS_STILL = 640f;

        /// <summary>How long it takes to go in and to come back, how long the shortest tap shows, and how long a button in a
        /// scrolling list waits with its dip (ms): the list may want the finger.</summary>
        public const long PRESS_IN_MS = 50, PRESS_OUT_MS = 120, PRESS_SEEN_MS = 80, PRESS_LIST_MS = 60;

        float dip, drawnScale = 1f;                 // 0 at rest, 1 all the way in
        long dipAt, dipFrom, seenUntil;             // UiTime.TicksMs: the last step; when it may go in; a tap that is over shows until then
        bool ownPress;                              // the finger is on this button, not on a smaller one that stands in it
        IVisualElementScheduledItem dipping;

        /// <summary>How big it is drawn while it is held: 0, as its width says; 1, it does not move (a row of a list).</summary>
        public float PressScale { get; set; }

        /// <summary>How big it is drawn now (1 at rest).</summary>
        public float DrawnScale => drawnScale;

        /// <summary>Whether it is drawn held: while its finger is on it, and after a tap that was shorter than PRESS_SEEN_MS until
        /// that time is over.</summary>
        public bool LooksHeld => pressAttempt ? pressingInside : seenUntil != 0L && !disabled;

        float HeldScale()
        {
            if (PressScale > 0f) return PressScale;
            float w = layout.width;
            return w > PRESS_STILL ? 1f : w > PRESS_WIDE ? PRESS_SCALE_WIDE : PRESS_SCALE;
        }

        void BeginDip(IEventHandler target)
        {
            ownPress = true;
            bool list = false;
            for (var e = target as VisualElement; e != null && e != this; e = e.hierarchy.parent)
                if (e is UiButton) ownPress = false;
            for (var e = hierarchy.parent; e != null && !list; e = e.hierarchy.parent)
                list = e is UiScroll;
            seenUntil = 0L;
            dipAt = UiTime.TicksMs;
            dipFrom = dipAt + (list ? PRESS_LIST_MS : 0L);
            if (dipping == null) dipping = schedule.Execute(StepDip).Every(0);
            else dipping.Resume();
        }

        /// <summary>The finger came up on the button: a tap. One that was over before the eye saw it is shown a moment longer.</summary>
        void ShowTap()
        {
            long now = UiTime.TicksMs, until = dipFrom + PRESS_SEEN_MS;
            dipFrom = Math.Min(dipFrom, now);
            seenUntil = until > now ? until : 0L;
        }

        /// <summary>A frame of the dip: the button goes in while it looks held and comes back after (the panel calls it from the
        /// press until the button is back; it allocates nothing).</summary>
        public void StepDip()
        {
            long now = UiTime.TicksMs, ms = now - dipAt;
            dipAt = now;
            if (seenUntil != 0L && now >= seenUntil)
            {
                seenUntil = 0L;
                Refresh();
            }
            bool goesIn = LooksHeld && ownPress && now >= dipFrom;
            dip = goesIn ? Math.Min(1f, dip + ms / (float)PRESS_IN_MS) : Math.Max(0f, dip - ms / (float)PRESS_OUT_MS);
            DrawDip();
            if (dip <= 0f && !pressAttempt && seenUntil == 0L) dipping?.Pause();
        }

        void DrawDip()
        {
            float s = dip > 0f ? 1f - (1f - HeldScale()) * dip : 1f;
            if (s == drawnScale) return;
            drawnScale = s;
            if (s == 1f) style.scale = StyleKeyword.Null;
            else style.scale = new Scale(new Vector3(s, s, 1f));
        }

        void EndDip()
        {
            dip = 0f;
            seenUntil = 0L;
            DrawDip();
            dipping?.Pause();
        }

        /// <summary>The place the button takes: all of it, also while it is drawn smaller under the finger (a finger that stands
        /// still on its edge stays on it).</summary>
        public override bool ContainsPoint(Vector2 localPoint)
        {
            if (drawnScale != 1f)
            {
                var middle = layout.size * 0.5f;
                localPoint = middle + (localPoint - middle) * drawnScale;
            }
            return base.ContainsPoint(localPoint);
        }

        // ------------------------------------------------------------------ theme overrides (Control's API)

        public void AddThemeStyleboxOverride(string name, StyleBox box)
        {
            styles[name] = box;
            Refresh();
        }

        public StyleBox GetThemeStyleboxOverride(string name) => styles.TryGetValue(name, out var box) ? box : null;

        /// <summary>Control.has_theme_stylebox: an override, or a box of the default theme.</summary>
        public bool HasThemeStylebox(string name) => styles.ContainsKey(name) || DEFAULT_STYLES.ContainsKey(name);

        /// <summary>Control.get_theme_stylebox: the override, else the default theme's box (null: neither has one).</summary>
        public StyleBox GetThemeStylebox(string name)
        {
            if (styles.TryGetValue(name, out var box)) return box;
            return DEFAULT_STYLES.TryGetValue(name, out var theme) ? theme : null;
        }

        /// <summary>add_theme_color_override(name, color): the font colours of the draw modes, the icon's, and
        /// "font_outline_color" (the text's outline, drawn when "outline_size" is set).</summary>
        public void AddThemeColorOverride(string name, Color color)
        {
            colors[name] = color;
            if (name == "font_outline_color")
                style.unityTextOutlineColor = color;
            Refresh();
        }

        public bool HasThemeColorOverride(string name) => colors.ContainsKey(name);

        /// <summary>Control.get_theme_color: the override, else the default theme's colour (black for an item the
        /// theme has not, as Godot's fallback Color()).</summary>
        public Color GetThemeColor(string name)
        {
            if (colors.TryGetValue(name, out var c)) return c;
            return DEFAULT_COLORS.TryGetValue(name, out var theme) ? theme : new Color(0f, 0f, 0f, 1f);
        }

        public IReadOnlyDictionary<string, Color> ColorOverrides => colors;

        /// <summary>add_theme_constant_override(name, value) ("icon_max_width"; "outline_size": an outline of that
        /// size round the text's glyphs (UiKit.OUTLINE_SCALE), in font_outline_color: Godot's default theme's black until
        /// overridden).</summary>
        public void AddThemeConstantOverride(string name, int value)
        {
            constants[name] = value;
            if (name == "outline_size")
            {
                style.unityTextOutlineWidth = value * UiKit.OUTLINE_SCALE;
                style.unityTextOutlineColor = GetThemeColor("font_outline_color");
            }
            if (name == "h_separation" || name == "icon_max_width")
                Refresh();
            MarkDirtyRepaint();
        }

        public bool HasThemeConstantOverride(string name) => constants.ContainsKey(name);

        public int GetThemeConstantOverride(string name) => constants.TryGetValue(name, out var v) ? v : 0;

        public IReadOnlyDictionary<string, int> ConstantOverrides => constants;

        /// <summary>The colour Button draws its icon with in a draw mode: the mode's icon_*_color (the default
        /// theme's white, 40 % when disabled, where the button has no override of it).</summary>
        public Color IconColorFor(DrawMode mode)
        {
            switch (mode)
            {
                case DrawMode.HoverPressed: return GetThemeColor("icon_hover_pressed_color");
                case DrawMode.Pressed: return GetThemeColor("icon_pressed_color");
                case DrawMode.Hover: return GetThemeColor("icon_hover_color");
                case DrawMode.Disabled: return GetThemeColor("icon_disabled_color");
                default: return GetThemeColor("icon_normal_color");
            }
        }

        /// <summary>Where Button draws its icon for a button of `size` with the draw mode's StyleBox: inside the
        /// StyleBox's content margins; with expand_icon scaled to the content height (keeping its shape, no wider
        /// than the content), then held to icon_max_width; centred (icon_alignment center), else at the left.</summary>
        public Rect IconRect(Vector2 size, DrawMode mode)
        {
            if (icon == null || icon.width <= 0 || icon.height <= 0) return Rect.zero;
            var box = StyleBoxFor(mode);
            float ml = box?.GetMargin(StyleBox.Side.Left) ?? 0f, mt = box?.GetMargin(StyleBox.Side.Top) ?? 0f;
            float mr = box?.GetMargin(StyleBox.Side.Right) ?? 0f, mb = box?.GetMargin(StyleBox.Side.Bottom) ?? 0f;
            var area = new Vector2(size.x - ml - mr, size.y - mt - mb);
            var s = new Vector2(icon.width, icon.height);
            if (ExpandIcon)
            {
                float w = icon.width * area.y / icon.height, h = area.y;
                if (w > area.x)
                {
                    w = area.x;
                    h = icon.height * w / icon.width;
                }
                s = new Vector2(w, h);
            }
            int max = GetThemeConstantOverride("icon_max_width");
            if (max > 0 && s.x > max)
            {
                s.y = s.y * max / s.x;
                s.x = max;
            }
            float x = IconAlignment == HorizontalAlignment.Center ? ml + (area.x - s.x) * 0.5f
                : IconAlignment == HorizontalAlignment.Right ? size.x - mr - s.x : ml;
            float y = mt + (area.y - s.y) * 0.5f;
            return new Rect(x, y, s.x, s.y);
        }

        public IReadOnlyDictionary<string, StyleBox> StyleboxOverrides => styles;

        /// <summary>add_theme_font_override("font", UI.font(kind)).</summary>
        public void AddThemeFontOverride(string kind)
        {
            FontKind = kind;
            UiKit.SetFont(this, kind);
        }

        /// <summary>add_theme_font_size_override("font_size", size).</summary>
        public void AddThemeFontSizeOverride(int size) => style.fontSize = size;

        /// <summary>The StyleBox Button draws in a draw mode (Button::_get_current_stylebox): the mode's box, its
        /// override or else the default theme's; hover_pressed falls back to pressed where neither has a
        /// hover_pressed box.</summary>
        public StyleBox StyleBoxFor(DrawMode mode)
        {
            switch (mode)
            {
                case DrawMode.HoverPressed: return HasThemeStylebox("hover_pressed") ? GetThemeStylebox("hover_pressed") : GetThemeStylebox("pressed");
                case DrawMode.Pressed: return GetThemeStylebox("pressed");
                case DrawMode.Hover: return GetThemeStylebox("hover");
                case DrawMode.Disabled: return GetThemeStylebox("disabled");
                default: return GetThemeStylebox("normal");
            }
        }

        /// <summary>The font colour Button draws its text with in a draw mode: the mode's font_*_color (its
        /// override, else the default theme's; focus is not ported, ui.gd's buttons take none).</summary>
        public Color FontColorFor(DrawMode mode)
        {
            switch (mode)
            {
                case DrawMode.HoverPressed: return GetThemeColor("font_hover_pressed_color");
                case DrawMode.Pressed: return GetThemeColor("font_pressed_color");
                case DrawMode.Hover: return GetThemeColor("font_hover_color");
                case DrawMode.Disabled: return GetThemeColor("font_disabled_color");
                default: return GetThemeColor("font_color");
            }
        }

        // ------------------------------------------------------------------ the pointer

        /// <summary>Whether the phone took the touches away in this frame: its own swipe from the edge, a screenshot with three
        /// fingers (Android's ACTION_CANCEL). The Input System hands that to the UI as a release like any other; the old Input
        /// Manager, which is on as well, keeps the two apart. (A test gives its own phone's.)</summary>
        public static Func<bool> TouchesTaken = () =>
        {
            for (int i = Input.touchCount - 1; i >= 0; i--)
                if (Input.GetTouch(i).phase == TouchPhase.Canceled) return true;
            return false;
        };

        void OnPointerDown(PointerDownEvent e)
        {
            if (disabled || e.button != 0) return;
            if (Held)
            {
                // no press, for nobody who listens to this button: one finger presses it (BaseButton's touch_index), and
                // that one's press comes once more when it begins to move (FingerWatch)
                panel?.focusController?.IgnoreEvent(e);
                e.StopImmediatePropagation();
                return;
            }
            pressAttempt = true;
            pressingInside = true;
            pressPointer = e.pointerId;
            BeginDip(e.target);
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
            if (e.pointerId == pressPointer)
            {
                releasedInside = pressAttempt && pressingInside && InSight() && !TouchesTaken();
                if (releasedInside) ShowTap();
                EndPress();
            }
            else if (Held) e.StopImmediatePropagation();   // another finger's end is not the press's
        }

        void OnPointerCancel(PointerCancelEvent e)
        {
            if (Held && e.pointerId != pressPointer) e.StopImmediatePropagation();
            else EndPress();
        }

        /// <summary>A finger (or the mouse) has the button: its click took the pointer. (A press nobody took, a mouse's with Shift
        /// held, may end without a word to the button.)</summary>
        bool Held => pressAttempt && pressPointer != PointerId.invalidPointerId && this.HasPointerCapture(pressPointer);

        /// <summary>CanvasItem.is_visible_in_tree(), asked when the finger comes up: BaseButton drops a press when the button
        /// or a page around it hides (NOTIFICATION_VISIBILITY_CHANGED), and UI Toolkit tells an element nothing of that; it
        /// leaves it the finger.</summary>
        bool InSight()
        {
            for (VisualElement e = this; e != null; e = e.hierarchy.parent)
                if (UiLayout.Hidden(e)) return false;
            return true;
        }

        /// <summary>BaseButton's NOTIFICATION_EXIT_TREE: off its page a button is neither pressed nor hovered. (An
        /// element that leaves its panel under the finger, a page closed by its button or by a clock, hears neither
        /// that the pointer left it nor that it has it no more: it would come back lit, and take no press.)</summary>
        void LeavePage()
        {
            click.Drop();
            EndDip();
            if (!pressAttempt && !hovering) return;
            hovering = false;
            pressAttempt = false;
            pressingInside = false;
            pressPointer = PointerId.invalidPointerId;
            Refresh();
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

        /// <summary>The draw mode it is drawn in: GetDrawMode, and the held one as long as a tap still shows (LooksHeld).</summary>
        DrawMode ShownMode() => !pressAttempt && LooksHeld ? DrawMode.Pressed : GetDrawMode();

        /// <summary>The draw mode's text colour and padding, and a repaint (Godot's queue_redraw on a status change).</summary>
        void Refresh()
        {
            var mode = ShownMode();
            style.color = FontColorFor(mode);
            ApplyPadding(StyleBoxFor(mode));
            MarkDirtyRepaint();
        }

        /// <summary>The padding is the draw mode's StyleBox's content margins: the game's theme has
        /// align_to_largest_stylebox 0, so Button sizes and lays out its content by its current box (not the
        /// largest over the draw modes).</summary>
        void ApplyPadding(StyleBox box)
        {
            style.paddingLeft = (box?.GetMargin(StyleBox.Side.Left) ?? 0f) + IconRoom(box);
            style.paddingTop = box?.GetMargin(StyleBox.Side.Top) ?? 0f;
            style.paddingRight = box?.GetMargin(StyleBox.Side.Right) ?? 0f;
            style.paddingBottom = box?.GetMargin(StyleBox.Side.Bottom) ?? 0f;
        }

        /// <summary>The width a left icon and h_separation take from the text's room (Button's draw: the icon's
        /// drawn width, then the separation, when the button has a text too); 0 without.</summary>
        public float IconRoom(StyleBox box)
        {
            if (icon == null || IconAlignment != HorizontalAlignment.Left || string.IsNullOrEmpty(text)) return 0f;
            var r = IconRect(new Vector2(icon.width + (box?.GetMinimumSize().x ?? 0f), icon.height + (box?.GetMinimumSize().y ?? 0f)), GetDrawMode());
            int sep = constants.TryGetValue("h_separation", out var v) ? v : DEFAULT_H_SEPARATION;
            return r.width + Mathf.Max(0, sep);
        }

        /// <summary>The StyleBox Button's NOTIFICATION_DRAW draws in a draw mode: StyleBoxFor's, none when flat.</summary>
        public StyleBox DrawnStyleBox(DrawMode mode) => flat ? null : StyleBoxFor(mode);

        void PaintStyleBox(MeshGenerationContext mgc)
        {
            var mode = ShownMode();
            var box = DrawnStyleBox(mode);
            var size = layout.size;
            if (!(size.x > 0f) || !(size.y > 0f)) return;
            box?.Paint(mgc, boxMesh, new Rect(Vector2.zero, size));
            if (icon != null) UiMesh.PaintTexture(mgc, icon, IconRect(size, mode), IconColorFor(mode));
        }

        void PaintDrawSignal(MeshGenerationContext mgc) => Draw?.Invoke(mgc);
    }

    /// <summary>Godot's ButtonGroup: its toggle buttons, at most one pressed (allow_unpress off: tapping the pressed one
    /// keeps it pressed).</summary>
    public sealed class UiButtonGroup
    {
        public readonly List<UiButton> Buttons = new List<UiButton>();

        /// <summary>ButtonGroup.allow_unpress.</summary>
        public bool AllowUnpress;

        /// <summary>ButtonGroup.get_pressed_button.</summary>
        public UiButton GetPressedButton()
        {
            foreach (var b in Buttons) if (b.ButtonPressed) return b;
            return null;
        }
    }

    /// <summary>Godot's PanelContainer as ui.gd builds it: its "panel" StyleBox drawn behind its children, which sit
    /// inside the StyleBox's content margins (the padding) and fill them (SIZE_FILL; a SHRINK_CENTER child keeps its
    /// size in the middle). The panel is as big as its biggest child plus the margins. What its `draw` signal
    /// draws lies over the StyleBox, under the children.</summary>
    public class UiPanel : VisualElement, ISortsChildren
    {
        static readonly UiMesh boxMesh = new UiMesh();
        StyleBox panelBox;

        /// <summary>Godot's `draw` signal: custom drawing over the panel's StyleBox, under its children.</summary>
        public event Action<MeshGenerationContext> Draw;

        public UiPanel()
        {
            generateVisualContent += Paint;
            style.flexShrink = 0f;
            schedule.Execute(Sort).Every(0);
        }

        /// <summary>Control.size: the panel's size on the canvas (once laid out).</summary>
        public Vector2 Size => layout.size;

        /// <summary>add_child: adds and sorts at once.</summary>
        public T AddChild<T>(T child) where T : VisualElement
        {
            Add(child);
            Sort();
            return child;
        }

        /// <summary>Container.fit_child_in_rect for each child: the vertical flags along the panel's column (FILL
        /// grows to the full height), the horizontal ones across it.</summary>
        public void Sort()
        {
            var justify = Justify.FlexStart;
            for (int i = 0; i < childCount; i++)
            {
                var c = this[i];
                int v = UiLayout.GetSizeFlagsVertical(c);
                UiLayout.ApplyFlags(c, (v & UiLayout.SIZE_FILL) != 0 ? UiLayout.SIZE_EXPAND_FILL : v, UiLayout.GetSizeFlagsHorizontal(c));
                if ((v & UiLayout.SIZE_FILL) == 0)
                    justify = (v & UiLayout.SIZE_SHRINK_CENTER) != 0 ? Justify.Center : (v & UiLayout.SIZE_SHRINK_END) != 0 ? Justify.FlexEnd : Justify.FlexStart;
            }
            if (style.justifyContent.keyword != StyleKeyword.Undefined || style.justifyContent.value != justify) style.justifyContent = justify;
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
            var size = layout.size;
            if (!(size.x > 0f) || !(size.y > 0f)) return;
            panelBox?.Paint(mgc, boxMesh, new Rect(Vector2.zero, size));
            Draw?.Invoke(mgc);
        }
    }
}
