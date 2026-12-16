using System;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// Real presses on a live panel: the events a finger (a touch) or the mouse sends, dispatched through the panel's
    /// root by their position, so the panel picks the element under the pointer and the press goes where the runtime's
    /// input sends it: the root's trickle down (UiFocus), the element's own callbacks (a button's press and click), the
    /// focus controller. A call that only names its target (EmitPressed, a targeted SendEvent) skips the pick.
    /// </summary>
    static class Press
    {
        /// <summary>A press at `at` (panel pixels) and its release there; `held` runs while the pointer is down (the
        /// app's frames under a finger).</summary>
        public static void Tap(VisualElement onPanel, Vector2 at, bool touch, Action held = null)
        {
            Down(onPanel, at, touch);
            held?.Invoke();
            Up(onPanel, at, touch);
        }

        /// <summary>A tap in the middle of `e` (laid out), which the press lands on (`e` or a part of it).</summary>
        public static void TapOn(VisualElement e, bool touch, Action held = null)
        {
            var at = e.worldBound.center;
            var picked = Picked(e, at);
            Assert.That(picked != null && (picked == e || e.Contains(picked)), Is.True,
                e.name + ": the press lands on it (" + (picked?.name ?? "nothing") + " at " + at + ")");
            Tap(e, at, touch, held);
        }

        public static void Down(VisualElement onPanel, Vector2 at, bool touch) =>
            Send(onPanel, touch ? Finger(at, TouchPhase.Began) : Mouse(EventType.MouseDown, at));

        public static void Up(VisualElement onPanel, Vector2 at, bool touch) =>
            Send(onPanel, touch ? Finger(at, TouchPhase.Ended) : Mouse(EventType.MouseUp, at));

        /// <summary>The element a press at `at` lands on (the panel's pick; null: none).</summary>
        public static VisualElement Picked(VisualElement onPanel, Vector2 at) => onPanel.panel.Pick(at);

        static void Send(VisualElement onPanel, EventBase e)
        {
            Assert.That(onPanel.panel, Is.Not.Null, onPanel.name + " is on a panel");
            using (e)
                onPanel.panel.visualTree.SendEvent(e);
        }

        static EventBase Mouse(EventType type, Vector2 at)
        {
            var ev = new Event { type = type, button = 0, mousePosition = at };
            return type == EventType.MouseDown ? (EventBase)PointerDownEvent.GetPooled(ev) : PointerUpEvent.GetPooled(ev);
        }

        /// <summary>A finger at `at`: UI Toolkit takes a touch's height from the screen's bottom (it turns y into
        /// Screen.height - y), so the touch is given the height that comes out as `at`.</summary>
        static EventBase Finger(Vector2 at, TouchPhase phase)
        {
            var e = MakeFinger(at, phase);
            float y = ((IPointerEvent)e).position.y;
            if (Mathf.Approximately(y, at.y))
                return e;
            e.Dispose();
            e = MakeFinger(new Vector2(at.x, y), phase);
            Assert.That(((IPointerEvent)e).position.y, Is.EqualTo(at.y).Within(0.01f), "the finger's height on the panel");
            return e;
        }

        static EventBase MakeFinger(Vector2 p, TouchPhase phase)
        {
            var t = new Touch
            {
                fingerId = 0, position = p, rawPosition = p, phase = phase, tapCount = 1, pressure = 1f, maximumPossiblePressure = 1f,
                type = TouchType.Direct,
            };
            return phase == TouchPhase.Began ? (EventBase)PointerDownEvent.GetPooled(t, EventModifiers.None) : PointerUpEvent.GetPooled(t, EventModifiers.None);
        }
    }
}
