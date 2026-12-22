using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using PointerType = UnityEngine.UIElements.PointerType;

namespace WolfArena.UI
{
    /// <summary>scripts/ui.gd (pin 19eeff1) SCROLL_DEADZONE and on_tap: a tap on a list row that is no Button.</summary>
    public static partial class UiKit
    {
        /// <summary>How far (canvas px) a finger moves on a scrolling list before the touch becomes a scroll: a
        /// smaller wobble is still a tap on the button under it (with no dead zone a 3 px wobble turned a tap into
        /// a fling).</summary>
        public const int SCROLL_DEADZONE = 12;

        /// <summary>on_tap's 250 ms: one tap the engine reports twice (as a touch and as a mouse press) runs once.</summary>
        public const int TAP_REPEAT_MS = 250;

        /// <summary>
        /// ui.gd on_tap: a tap on `control` (a row of a scrolling list that is no Button): `action` runs when the
        /// finger comes UP, and only if it moved less than SCROLL_DEADZONE (a drag scrolls the list). The engine
        /// doubles a touch as a mouse press: one tap runs the action once. (Godot hands the release to the
        /// control that got the press, and from a control in the row that passes it on, a slider, to the row as well:
        /// here the row takes the pointer when no one else holds it and follows the finger to its end when one does
        /// (FingerWatch), and forgets the press when a scrolling list takes the pointer over.) `repeatMs`: how long after
        /// the action another tap is taken as the same one (on_tap's TAP_REPEAT_MS; 0 for a tap whose action may run
        /// twice, as settings_panel.gd _prow's row tap, which has no such wait of its own).
        /// </summary>
        public static void OnTap(VisualElement control, Action action, int repeatMs = TAP_REPEAT_MS)
        {
            var tap = new Tap(action, repeatMs);
            var touch = new TapFinger(control, tap, "touch");
            var mouse = new TapFinger(control, tap, "mouse");
            control.RegisterCallback<PointerDownEvent>(e =>
            {
                string kind = KindOf(e.pointerType, e.button);
                if (kind != null) (kind == "touch" ? touch : mouse).Down(e.pointerId, e.position);
            });
        }

        /// <summary>on_tap's press of one kind on `control`, from its finger's press to that finger's end.</summary>
        sealed class TapFinger
        {
            readonly VisualElement control;
            readonly Tap tap;
            readonly string kind;
            readonly FingerWatch finger;
            int pointer = PointerId.invalidPointerId;

            public TapFinger(VisualElement control, Tap tap, string kind)
            {
                this.control = control;
                this.tap = tap;
                this.kind = kind;
                finger = new FingerWatch(control, null, OnEnded);
                control.RegisterCallback<PointerCaptureOutEvent>(e =>
                {
                    // the pointer went to another element (a list that scrolls): this press is no tap
                    if (e.pointerId != finger.Pointer) return;
                    finger.Stop();
                    tap.Forget(kind);
                });
            }

            /// <summary>A finger went down on the row. (on_tap keeps one place for each kind: the last finger's.)</summary>
            public void Down(int id, Vector2 at)
            {
                tap.Press(kind, at);
                pointer = id;
                finger.Follow(id, at);
                var panel = control.panel;
                if (panel != null && panel.GetCapturingElement(id) == null) control.CapturePointer(id);
            }

            void OnEnded(bool cameUp)
            {
                if (control.panel != null && control.HasPointerCapture(pointer)) control.ReleasePointer(pointer);
                if (cameUp) tap.Release(kind, finger.At);
                else tap.Forget(kind);
            }
        }

        /// <summary>on_tap's two kinds of press: "mouse" (the left button; a pen as Godot's mouse) and "touch";
        /// null for anything else.</summary>
        public static string KindOf(string pointerType, int button)
        {
            if (pointerType == PointerType.touch) return "touch";
            if ((pointerType == PointerType.mouse || pointerType == PointerType.pen) && button == 0) return "mouse";
            return null;
        }

        /// <summary>on_tap's state for one control: where each kind of press went down, when the action ran last.</summary>
        public sealed class Tap
        {
            readonly Action action;
            readonly int repeatMs;
            readonly Dictionary<string, Vector2> down = new Dictionary<string, Vector2>(StringComparer.Ordinal);
            long last = -1000;   // when the action ran last (ticks ms)

            /// <summary>`repeatMs` 0: every release that is a tap runs the action.</summary>
            public Tap(Action action, int repeatMs = TAP_REPEAT_MS)
            {
                this.action = action;
                this.repeatMs = repeatMs;
            }

            /// <summary>A press of `kind` at `at` (canvas px).</summary>
            public void Press(string kind, Vector2 at) => down[kind] = at;

            /// <summary>A release of `kind` at `at`: the action, when this kind went down here, moved less than
            /// SCROLL_DEADZONE, and the action did not run in the last repeatMs (TAP_REPEAT_MS).</summary>
            public void Release(string kind, Vector2 at)
            {
                if (!down.TryGetValue(kind, out var from)) return;
                float moved = Vector2.Distance(at, from);
                down.Remove(kind);
                long now = UiTime.TicksMs;
                if (moved < SCROLL_DEADZONE && (repeatMs <= 0 || now - last > repeatMs))
                {
                    last = now;
                    action();
                }
            }

            /// <summary>The press of `kind` ended without a release here.</summary>
            public void Forget(string kind) => down.Remove(kind);
        }
    }
}
