// Ported from the Godot Engine 4.7.2 (Range and Slider: scene/gui/range.cpp, slider.cpp), MIT: Copyright (c)
// 2014-present Godot Engine contributors (see AUTHORS.md); Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur. The
// notice ships with the game (Assets/WolfArena/Licences.txt, "Godot Engine").
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace WolfArena.UI
{
    /// <summary>
    /// Godot's HSlider (Range + Slider, horizontal; scene/gui/range.cpp, slider.cpp) as ui.gd's styled_slider uses
    /// it. Range: min_value, max_value, step and value; a new value is rounded to the nearest step from min_value
    /// (halves away from zero, Godot's round) and clamped, and value_changed is emitted only when it changed.
    /// Slider: drawn as Godot draws it, the "slider" StyleBox as the track (its minimum height, in the middle), the
    /// "grabber_area" StyleBox from the left edge to the grip's middle, the "grabber" icon at the value (the
    /// "_highlight" pair of both while the pointer is over the slider); a press puts the grip's middle under the
    /// finger (value_changed once, as Godot), a drag moves it by the finger's motion, a release ends the drag.
    /// focus_mode is NONE (ui.gd's sliders never take focus) and the mouse wheel does not move it (a phone has
    /// none). Ported from the Godot Engine (MIT): its notice ships as Licences.txt's Godot Engine entry.
    /// </summary>
    public class UiSlider : VisualElement
    {
        readonly Dictionary<string, StyleBox> styles = new Dictionary<string, StyleBox>(StringComparer.Ordinal);
        readonly Dictionary<string, Texture2D> icons = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
        double min, max = 100.0, step = 1.0, value;
        Vector2 customMinimumSize;
        bool mouseInside, grabActive;
        double grabPos, grabUValue;
        int grabPointer = PointerId.invalidPointerId;

        static readonly UiMesh boxMesh = new UiMesh();   // a repaint's scratch (the UI runs on one thread)

        /// <summary>Range's `value_changed(value)` signal.</summary>
        public event Action<double> ValueChanged;

        public UiSlider()
        {
            style.flexShrink = 0f;
            generateVisualContent += Paint;
            RegisterCallback<PointerEnterEvent>(_ => SetMouseInside(true));
            RegisterCallback<PointerLeaveEvent>(_ => SetMouseInside(false));
            RegisterCallback<PointerDownEvent>(OnPointerDown);
            RegisterCallback<PointerMoveEvent>(OnPointerMove);
            RegisterCallback<PointerUpEvent>(OnPointerUp);
            RegisterCallback<PointerCaptureOutEvent>(_ => EndGrab());
            // slider.cpp's NOTIFICATION_EXIT_TREE. (No word comes of the finger's end to a slider that is off its page: it
            // would come back held, and take no finger any more.)
            RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                EndGrab();
                SetMouseInside(false);
            });
            UpdateMinimumSize();
        }

        // ------------------------------------------------------------------ Range

        /// <summary>Range.min_value (max_value is raised to it; the value is set again).</summary>
        public double MinValue
        {
            get => min;
            set
            {
                if (min == value) return;
                min = value;
                max = Math.Max(max, min);
                SetValue(this.value);
            }
        }

        /// <summary>Range.max_value (never below min_value; the value is set again).</summary>
        public double MaxValue
        {
            get => max;
            set
            {
                double m = Math.Max(value, min);
                if (max == m) return;
                max = m;
                SetValue(this.value);
            }
        }

        /// <summary>Range.step (1 by default; 0: no rounding).</summary>
        public double Step
        {
            get => step;
            set => step = value;
        }

        /// <summary>Range.value: set_value (rounded, clamped, value_changed when it changed).</summary>
        public double Value
        {
            get => value;
            set => SetValue(value);
        }

        void SetValue(double v)
        {
            double before = value;
            SetValueNoSignal(v);
            if (value != before) EmitValueChanged();
        }

        /// <summary>Range.set_value_no_signal (_set_value_no_signal): the value set (rounded, clamped) without
        /// value_changed.</summary>
        public void SetValueNoSignal(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return;   // Math::is_finite
            if (step > 0.0) v = Math.Round((v - min) / step, MidpointRounding.AwayFromZero) * step + min;
            if (v > max) v = max;   // allow_greater off (page 0)
            if (v < min) v = min;   // allow_lesser off
            if (value == v) return;
            value = v;
            MarkDirtyRepaint();
        }

        void EmitValueChanged()
        {
            MarkDirtyRepaint();
            ValueChanged?.Invoke(value);
        }

        /// <summary>Range.get_as_ratio: where the value lies between min and max (1 when they are equal).</summary>
        public double GetAsRatio()
        {
            if (IsEqualApprox(max, min)) return 1.0;
            double v = value < min ? min : value > max ? max : value;
            return (v - min) / (max - min);
        }

        /// <summary>Range.set_as_ratio: the value at a ratio between min and max, on a step.</summary>
        public void SetAsRatio(double ratio)
        {
            double percent = (max - min) * ratio;
            double v = step > 0.0 ? Math.Round(percent / step, MidpointRounding.AwayFromZero) * step + min : percent + min;
            v = v < min ? min : v > max ? max : v;
            SetValue(v);
        }

        static bool IsEqualApprox(double a, double b)
        {
            if (a == b) return true;
            double tolerance = 0.00001 * Math.Abs(a);
            if (tolerance < 0.00001) tolerance = 0.00001;
            return Math.Abs(a - b) < tolerance;
        }

        // ------------------------------------------------------------------ theme overrides, sizes

        /// <summary>add_theme_stylebox_override: "slider", "grabber_area", "grabber_area_highlight".</summary>
        public void AddThemeStyleboxOverride(string name, StyleBox box)
        {
            styles[name] = box;
            UpdateMinimumSize();
            MarkDirtyRepaint();
        }

        public StyleBox GetThemeStyleboxOverride(string name) => styles.TryGetValue(name, out var b) ? b : null;

        public IReadOnlyDictionary<string, StyleBox> StyleboxOverrides => styles;

        /// <summary>add_theme_icon_override: "grabber", "grabber_highlight".</summary>
        public void AddThemeIconOverride(string name, Texture2D icon)
        {
            icons[name] = icon;
            UpdateMinimumSize();
            MarkDirtyRepaint();
        }

        public Texture2D GetThemeIconOverride(string name) => icons.TryGetValue(name, out var t) ? t : null;

        public IReadOnlyDictionary<string, Texture2D> IconOverrides => icons;

        /// <summary>Control.custom_minimum_size.</summary>
        public Vector2 CustomMinimumSize
        {
            get => customMinimumSize;
            set
            {
                customMinimumSize = value;
                UpdateMinimumSize();
            }
        }

        /// <summary>Slider.get_minimum_size: the track's minimum width; the taller of the track and the grip.</summary>
        public Vector2 GetMinimumSize()
        {
            var ss = GetThemeStyleboxOverride("slider")?.GetMinimumSize() ?? Vector2.zero;
            var grabber = GetThemeIconOverride("grabber");
            float rh = grabber != null ? grabber.height : 0f;
            return new Vector2((int)ss.x, Mathf.Max((int)ss.y, rh));
        }

        void UpdateMinimumSize()
        {
            var own = GetMinimumSize();
            style.minWidth = Mathf.Max(customMinimumSize.x, own.x);
            style.minHeight = Mathf.Max(customMinimumSize.y, own.y);
        }

        /// <summary>Control.size: the slider's size on the canvas (once laid out).</summary>
        public Vector2 Size => layout.size;

        /// <summary>True while the pointer is over the slider (Slider's mouse_inside: the highlight look).</summary>
        public bool Highlighted => mouseInside;

        void SetMouseInside(bool inside)
        {
            if (mouseInside == inside) return;
            mouseInside = inside;
            MarkDirtyRepaint();
        }

        // ------------------------------------------------------------------ drawing (Slider NOTIFICATION_DRAW)

        Texture2D Grabber => GetThemeIconOverride(mouseInside ? "grabber_highlight" : "grabber");

        /// <summary>The track's rect for a slider of `size` (Godot's Size2i: whole pixels).</summary>
        public RectInt TrackRect(Vector2 size)
        {
            int w = (int)size.x, h = (int)size.y;
            int widget = (int)(GetThemeStyleboxOverride("slider")?.GetMinimumSize().y ?? 0f);
            return new RectInt(0, (h - widget) / 2, w, widget);
        }

        /// <summary>The grabber area's rect: from the left edge to the grip's middle.</summary>
        public RectInt FillRect(Vector2 size)
        {
            var track = TrackRect(size);
            var grabber = Grabber;
            double gw = grabber != null ? grabber.width : 0.0;
            double areasize = (int)size.x - gw;
            double ratio = GetAsRatio();
            if (double.IsNaN(ratio)) ratio = 0.0;
            return new RectInt(0, track.y, (int)(areasize * ratio + gw / 2.0), track.height);
        }

        /// <summary>Where the grip's top-left corner is drawn.</summary>
        public Vector2Int GrabberPosition(Vector2 size)
        {
            var grabber = Grabber;
            double gw = grabber != null ? grabber.width : 0.0, gh = grabber != null ? grabber.height : 0.0;
            int w = (int)size.x, h = (int)size.y;
            double areasize = w - gw;
            double ratio = GetAsRatio();
            if (double.IsNaN(ratio)) ratio = 0.0;
            return new Vector2Int((int)(ratio * areasize), (int)(h / 2 - gh / 2.0));
        }

        void Paint(MeshGenerationContext mgc)
        {
            var size = layout.size;
            if (!(size.x > 0f) || !(size.y > 0f)) return;
            var track = TrackRect(size);
            var trackBox = GetThemeStyleboxOverride("slider");
            if (trackBox != null)
            {
                trackBox.Draw(boxMesh, new Rect(track.x, track.y, track.width, track.height));
                boxMesh.Paint(mgc);
            }
            var areaBox = GetThemeStyleboxOverride(mouseInside ? "grabber_area_highlight" : "grabber_area");
            if (areaBox != null)
            {
                var fill = FillRect(size);
                areaBox.Draw(boxMesh, new Rect(fill.x, fill.y, fill.width, fill.height));
                boxMesh.Paint(mgc);
            }
            var grabber = Grabber;
            if (grabber != null)
            {
                var at = GrabberPosition(size);
                UiMesh.PaintTexture(mgc, grabber, new Rect(at.x, at.y, grabber.width, grabber.height), Color.white);
            }
        }

        // ------------------------------------------------------------------ the pointer (Slider gui_input)

        /// <summary>A press at `x` (the slider's local pixels) on a slider `width` wide: the grip's middle jumps
        /// there (value_changed once), and a drag begins.</summary>
        public void GrabAt(float x, float width)
        {
            grabPos = x;
            var grabber = Grabber;
            double gw = grabber != null ? grabber.width : 0.0;
            double room = width - gw;
            SetValueNoSignal(AsRatioValue((grabPos - gw / 2.0) / room));
            grabActive = true;
            grabUValue = GetAsRatio();
            EmitValueChanged();   // Range._notify_shared_value_changed: emitted even when the value stayed
        }

        /// <summary>The finger moved to `x` while held: the value follows its motion since the press.</summary>
        public void DragTo(float x, float width)
        {
            if (!grabActive) return;
            var grabber = GetThemeIconOverride("grabber_highlight");
            double motion = x - grabPos;
            double areasize = (int)width - (grabber != null ? grabber.width : 0);
            if (areasize <= 0.0) return;
            SetAsRatio(grabUValue + motion / areasize);
        }

        /// <summary>The finger came up.</summary>
        public void EndGrab()
        {
            grabActive = false;
            if (grabPointer != PointerId.invalidPointerId && panel != null && this.HasPointerCapture(grabPointer)) this.ReleasePointer(grabPointer);
            grabPointer = PointerId.invalidPointerId;
        }

        /// <summary>True while a press drags the grip.</summary>
        public bool Dragging => grabActive;

        /// <summary>set_as_ratio's value without setting it.</summary>
        double AsRatioValue(double ratio)
        {
            double percent = (max - min) * ratio;
            double v = step > 0.0 ? Math.Round(percent / step, MidpointRounding.AwayFromZero) * step + min : percent + min;
            return v < min ? min : v > max ? max : v;
        }

        void OnPointerDown(PointerDownEvent e)
        {
            if (e.button != 0 || grabActive) return;
            grabPointer = e.pointerId;
            this.CapturePointer(e.pointerId);
            GrabAt(e.localPosition.x, layout.width);
        }

        void OnPointerMove(PointerMoveEvent e)
        {
            if (!grabActive || e.pointerId != grabPointer) return;
            DragTo(this.WorldToLocal(e.position).x, layout.width);
        }

        void OnPointerUp(PointerUpEvent e)
        {
            if (e.pointerId != grabPointer) return;
            EndGrab();
        }
    }
}
