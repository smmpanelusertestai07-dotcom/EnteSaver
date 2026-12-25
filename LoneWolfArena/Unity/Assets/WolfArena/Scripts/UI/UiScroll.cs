// Ported from the Godot Engine 4.7.2 (ScrollContainer and ScrollBar: scene/gui/scroll_container.cpp,
// scroll_bar.cpp), MIT: Copyright (c) 2014-present Godot Engine contributors (see AUTHORS.md); Copyright (c)
// 2007-2014 Juan Linietsky, Ariel Manzur. The notice ships with the game (Assets/WolfArena/Licences.txt, "Godot
// Engine").
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.UIElements;

namespace WolfArena.UI
{
    /// <summary>
    /// Godot's ScrollContainer (scene/gui/scroll_container.cpp) as ui.gd's screens use it: a vertical list
    /// (horizontal_scroll_mode DISABLED, as every Godot screen sets it), its content clipped to it and moved up by
    /// the scroll value, and a VScrollBar (UiScrollBar) at the right edge when the content is taller than the
    /// container (vertical_scroll_mode AUTO; SHOW_ALWAYS, SHOW_NEVER, RESERVE, DISABLED as Godot's). The content
    /// is as tall as it needs (a child's vertical EXPAND is not taken: no Godot list sets it) and as wide as the
    /// container less the bar when its horizontal size flags EXPAND, else its own width. The container's own size
    /// comes from its parent (ui.gd's lists are always sized by their box or anchors).
    /// A finger drag scrolls it as Godot's touch scrolling does: a touch that reaches the container (every control
    /// on its way PASSes it on, UiKit.DragScroll) starts a drag, and the container knows of that finger until it is
    /// up, whoever took it (FingerWatch); once it has moved more than
    /// `ScrollDeadzone` px down or up the list follows it (the press of the button under the finger is dropped:
    /// the container takes the pointer, NOTIFICATION_SCROLL_BEGIN); on release it glides on at the finger's last
    /// speed, slowing by 1000 px/s each second, measured and moved once a frame (Step). A mouse
    /// drag scrolls it too (Godot drags only where a touch screen is, and project.godot's emulate_touch_from_mouse
    /// makes the mouse one); a wheel notch moves it an eighth of a page. Ported from the Godot Engine (MIT): its
    /// notice ships as Licences.txt's Godot Engine entry.
    /// </summary>
    public class UiScroll : VisualElement
    {
        /// <summary>ScrollContainer.ScrollMode (Godot's values).</summary>
        public enum ScrollMode { Disabled = 0, Auto = 1, ShowAlways = 2, ShowNever = 3, Reserve = 4 }

        /// <summary>The glide's slowing (scroll_container.cpp: 1000 px/s each second).</summary>
        public const float DECELERATION = 1000f;

        /// <summary>Seconds a frame counts for at most, as in the Godot game (main.cpp: max_physics_steps_per_frame, 6 of 1/60 s):
        /// a glide goes on from where it was when the app comes back from the background.</summary>
        const float LONGEST_FRAME = 0.1f;

        readonly VisualElement viewport;
        readonly UiScrollBar vbar;
        ScrollMode verticalMode = ScrollMode.Auto;

        // ScrollContainer's touch drag
        bool dragTouching, dragTouchingDeaccel, beyondDeadzone;
        Vector2 dragSpeed, dragAccum, lastDragAccum, dragFrom, lastPointer;
        float timeSinceMotion;
        int dragPointer = PointerId.invalidPointerId;
        readonly FingerWatch finger;

        readonly List<VisualElement> measured = new List<VisualElement>(1);     // the content whose size is followed (Follow)
        readonly EventCallback<GeometryChangedEvent> onSize;

        /// <summary>Godot's `scroll_started` / `scroll_ended` signals (a drag past the dead zone, and its end).</summary>
        public event Action ScrollStarted, ScrollEnded;

        public UiScroll()
        {
            style.overflow = Overflow.Hidden;
            style.flexShrink = 0f;
            viewport = new VisualElement { name = "ScrollViewport" };
            UiKit.FullRect(viewport);
            viewport.style.overflow = Overflow.Hidden;
            UiLayout.SetMouseFilter(viewport, UiLayout.MOUSE_FILTER_PASS);
            hierarchy.Add(viewport);
            vbar = new UiScrollBar { name = "_v_scroll" };
            vbar.ValueChanged += _ => PlaceContent();
            hierarchy.Add(vbar);
            onSize = _ => UpdateScrollbars();
            RegisterCallback(onSize);
            finger = new FingerWatch(this, Move, OnFingerEnded);
            FingerWatch.OnePressPerFinger(this);
            RegisterCallback<PointerDownEvent>(OnPointerDown, TrickleDown.TrickleDown);
            RegisterCallback<WheelEvent>(OnWheel);
            schedule.Execute(Tick).Every(0);
        }

        /// <summary>The content goes in the clipped viewport (Add / childCount see only the content, as Godot's
        /// get_children leaves the scroll bars out).</summary>
        public override VisualElement contentContainer => viewport;

        /// <summary>ScrollContainer.get_v_scroll_bar.</summary>
        public UiScrollBar GetVScrollBar() => vbar;

        /// <summary>ScrollContainer.scroll_deadzone: px a finger moves before the list scrolls (0 by default,
        /// gui/common/default_scroll_deadzone; ui.gd's drag_scroll makes it SCROLL_DEADZONE).</summary>
        public int ScrollDeadzone { get; set; }

        /// <summary>ScrollContainer.vertical_scroll_mode.</summary>
        public ScrollMode VerticalScrollMode
        {
            get => verticalMode;
            set
            {
                verticalMode = value;
                UpdateScrollbars();
            }
        }

        /// <summary>ScrollContainer.scroll_vertical: how far the content is moved up.</summary>
        public float ScrollVertical
        {
            get => (float)vbar.Value;
            set
            {
                UpdateScrollbars();
                vbar.Value = value;
            }
        }

        /// <summary>True while a finger drags the list or it glides on after one.</summary>
        public bool Dragging => dragTouching;

        // ------------------------------------------------------------------ layout (update_scrollbars, _reposition_children)

        /// <summary>The content's height: the tallest child's (ScrollContainer's largest_child_min_size).</summary>
        float ContentHeight()
        {
            float h = 0f;
            for (int i = 0; i < viewport.childCount; i++)
            {
                var c = viewport[i];
                if (UiLayout.Hidden(c)) continue;
                float ch = c.layout.height;
                if (!float.IsNaN(ch) && ch > h) h = ch;
            }
            return h;
        }

        /// <summary>The bar's shown or not, its range (the content's height) and page (the container's), and the
        /// value kept inside them; then the content placed.</summary>
        public void UpdateScrollbars()
        {
            float height = layout.height, content = ContentHeight();
            if (float.IsNaN(height)) height = 0f;
            bool shown = verticalMode == ScrollMode.ShowAlways
                || ((verticalMode == ScrollMode.Auto || verticalMode == ScrollMode.Reserve) && content > height);
            var display = shown ? DisplayStyle.Flex : DisplayStyle.None;
            if (vbar.style.display.keyword != StyleKeyword.Undefined || vbar.style.display.value != display) vbar.style.display = display;
            float barWidth = vbar.GetCombinedMinimumSize().x;
            if (!UiLayout.Is(vbar.style.width, barWidth)) vbar.style.width = barWidth;
            float reserve = shown || verticalMode == ScrollMode.Reserve ? barWidth : 0f;
            if (!UiLayout.Is(viewport.style.right, reserve)) viewport.style.right = reserve;
            vbar.SetRange(content, height);
            PlaceContent();
        }

        /// <summary>Each child at the top-left moved up by the scroll value; as wide as the viewport when its
        /// horizontal size flags EXPAND.</summary>
        void PlaceContent()
        {
            float top = -(float)vbar.Value;
            Follow();
            for (int i = 0; i < viewport.childCount; i++)
            {
                var c = viewport[i];
                if (c.style.position.keyword != StyleKeyword.Undefined || c.style.position.value != Position.Absolute) c.style.position = Position.Absolute;
                if (c.style.flexShrink.keyword != StyleKeyword.Undefined || c.style.flexShrink.value != 0f) c.style.flexShrink = 0f;
                if (!UiLayout.Is(c.style.left, 0f)) c.style.left = 0f;
                if (!UiLayout.Is(c.style.top, top)) c.style.top = top;
                bool expand = (UiLayout.GetSizeFlagsHorizontal(c) & UiLayout.SIZE_EXPAND) != 0;
                if (expand)
                {
                    if (!UiLayout.Is(c.style.right, 0f)) c.style.right = 0f;
                }
                else if (c.style.right.keyword != StyleKeyword.Null) c.style.right = StyleKeyword.Null;
            }
        }

        /// <summary>The bar and its lane follow the content's size (and the container's own) as soon as the layout knows it, in the frame
        /// it changes, not only in the next one (Tick): a page whose rows were built again never shows the bar of the page before.</summary>
        void Follow()
        {
            for (int i = measured.Count - 1; i >= 0; i--)
                if (measured[i].hierarchy.parent != viewport)
                {
                    measured[i].UnregisterCallback(onSize);
                    measured.RemoveAt(i);
                }
            for (int i = 0; i < viewport.childCount; i++)
                if (!measured.Contains(viewport[i]))
                {
                    measured.Add(viewport[i]);
                    viewport[i].RegisterCallback(onSize);
                }
        }

        // ------------------------------------------------------------------ the touch drag (gui_input)

        /// <summary>True when a touch on `target` reaches the container: no control between them STOPs it, and none is a
        /// text field, which keeps a press to itself (line_edit.cpp accepts it: its text is marked by the finger, a glide
        /// goes on under it).</summary>
        bool Reaches(VisualElement target)
        {
            for (var e = target; e != null && e != this; e = e.hierarchy.parent)
                if (e is UiLineEdit || UiLayout.GetMouseFilter(e) == UiLayout.MOUSE_FILTER_STOP) return false;
            return true;
        }

        void OnPointerDown(PointerDownEvent e)
        {
            if (e.button != 0) return;
            if (finger.Pointer != PointerId.invalidPointerId) return;   // one finger drags
            if (!Reaches(e.target as VisualElement)) return;
            Press(e.pointerId, e.position);
            finger.Follow(e.pointerId, e.position);
        }

        /// <summary>The finger's end: it came up (the list may glide on), or it is gone without coming up (a touch the
        /// phone took away, the app in the background, the list off its page): the list stays where it is.</summary>
        void OnFingerEnded(bool cameUp)
        {
            if (cameUp)
            {
                Release();
                return;
            }
            LetGo();
            CancelDrag();
        }

        /// <summary>The list has no finger any more: a pointer it took is given back.</summary>
        void LetGo()
        {
            if (dragPointer != PointerId.invalidPointerId && panel != null && this.HasPointerCapture(dragPointer)) this.ReleasePointer(dragPointer);
            dragPointer = PointerId.invalidPointerId;
        }

        /// <summary>A finger (pointer `id`) went down at `at` (panel pixels) on the list.</summary>
        public void Press(int id, Vector2 at)
        {
            if (dragTouching) CancelDrag();   // a touch stops a glide
            dragPointer = id;
            lastPointer = at;
            dragSpeed = Vector2.zero;
            dragAccum = Vector2.zero;
            lastDragAccum = Vector2.zero;
            dragFrom = new Vector2(0f, (float)vbar.Value);
            dragTouching = true;
            dragTouchingDeaccel = false;
            beyondDeadzone = false;
            timeSinceMotion = 0f;
        }

        /// <summary>The finger moved to `at`.</summary>
        public void Move(Vector2 at)
        {
            Vector2 motion = at - lastPointer;
            lastPointer = at;
            if (!dragTouching || dragTouchingDeaccel) return;
            dragAccum -= motion;
            bool vEnabled = verticalMode != ScrollMode.Disabled;
            if (beyondDeadzone || (vEnabled && Mathf.Abs(dragAccum.y) > ScrollDeadzone))
            {
                if (!beyondDeadzone)
                {
                    // NOTIFICATION_SCROLL_BEGIN: the list takes the finger; the button holding it drops its press. A
                    // slider does not listen to that (slider.cpp): it keeps the finger, and the list goes along
                    if (dragPointer != PointerId.invalidPointerId && panel != null && !(panel.GetCapturingElement(dragPointer) is UiSlider))
                        this.CapturePointer(dragPointer);
                    DropOtherPresses();
                    ScrollStarted?.Invoke();
                    beyondDeadzone = true;
                    dragAccum = -motion;   // smooth scrolling once past the dead zone
                }
                Vector2 diff = dragFrom + dragAccum;
                dragAccum.x = 0f;          // horizontal scrolling is disabled
                if (vEnabled) vbar.ScrollTo(diff.y);
                else dragAccum.y = 0f;
                timeSinceMotion = 0f;
            }
        }

        /// <summary>NOTIFICATION_SCROLL_BEGIN goes to all that is in the list: a button there that another finger holds drops
        /// its press as well.</summary>
        void DropOtherPresses()
        {
            for (int id = 0; id < PointerId.maxPointers && panel != null; id++)
                if (id != dragPointer && panel.GetCapturingElement(id) is UiButton b && Contains(b)) b.ReleasePointer(id);
        }

        /// <summary>The finger came up: the list glides on at its last speed, or stops.</summary>
        public void Release()
        {
            LetGo();
            if (!dragTouching) return;
            if (dragSpeed == Vector2.zero) CancelDrag();
            else dragTouchingDeaccel = true;
        }

        /// <summary>ScrollContainer._cancel_drag.</summary>
        void CancelDrag()
        {
            dragTouchingDeaccel = false;
            dragTouching = false;
            dragSpeed = Vector2.zero;
            dragAccum = Vector2.zero;
            lastDragAccum = Vector2.zero;
            dragFrom = Vector2.zero;
            if (beyondDeadzone)
            {
                ScrollEnded?.Invoke();
                beyondDeadzone = false;
            }
        }

        /// <summary>One frame of NOTIFICATION_INTERNAL_PROCESS, `delta` seconds long: while the finger is down the speed is
        /// taken in the frame of the press, in every frame it moves the list in, and in every one once 0.1 s have gone by
        /// without that; the glide after it is up. So a finger that is down for a moment and never leaves the dead zone
        /// throws the list only by what it moved in the very frame of its press.</summary>
        public void Step(float delta)
        {
            if (!dragTouching || delta <= 0f) return;
            if (dragTouchingDeaccel)
            {
                float y = (float)vbar.Value + dragSpeed.y * delta;
                bool turnoffV = false;
                if (y < 0f)
                {
                    y = 0f;
                    turnoffV = true;
                }
                float end = (float)(vbar.MaxValue - vbar.Page);
                if (y > end)
                {
                    y = end;
                    turnoffV = true;
                }
                if (verticalMode != ScrollMode.Disabled) vbar.ScrollTo(y);
                // the horizontal speed is always 0 here (horizontal scrolling is disabled): its axis is off
                float sgnY = dragSpeed.y < 0f ? -1f : 1f;
                float valY = Mathf.Abs(dragSpeed.y) - DECELERATION * delta;
                if (valY < 0f) turnoffV = true;
                dragSpeed = new Vector2(0f, sgnY * valY);
                if (turnoffV) CancelDrag();
            }
            else
            {
                if (timeSinceMotion == 0f || timeSinceMotion > 0.1f)
                {
                    Vector2 diff = dragAccum - lastDragAccum;
                    lastDragAccum = dragAccum;
                    dragSpeed = diff / delta;
                }
                timeSinceMotion += delta;
            }
        }

        void OnWheel(WheelEvent e)
        {
            if (verticalMode == ScrollMode.Disabled || e.delta.y == 0f) return;
            double before = vbar.Value;
            vbar.Scroll(Math.Sign(e.delta.y) * vbar.Page / 8.0);
            if (vbar.Value != before) e.StopPropagation();
        }

        // ------------------------------------------------------------------ every frame

        void Tick()
        {
            UpdateScrollbars();
            Step(Mathf.Min(Time.unscaledDeltaTime, LONGEST_FRAME));   // (the match stands still under the pause menu's lists)
        }
    }

    /// <summary>
    /// A finger (one pointer of UI Toolkit's) from its press to its end, whoever has it. In Godot a finger's moves and
    /// its release go to the control it was put down on and, from it, to every control around that passes them on,
    /// wherever the finger is by then. UI Toolkit sends the events of a pointer that an element took (a button, a
    /// slider and a text field take the finger that presses them) to that element alone: the list around it hears
    /// nothing more, not even that the finger is up. So this listens at the panel's root, where the events of a
    /// pointer nobody took pass and every change of who has it, and at the element that has it.
    /// It ends once: the finger came up, or it is gone without that: the touch was taken away, the app lost the focus,
    /// the owner left its panel, or the pointer comes along with no button held (the move to its place that a phone
    /// sends before every new press).
    /// And its press is one press: the Input System reports a touch as pressed once more when it begins to move, on
    /// whatever lies under it by then. That one goes nowhere (OnePressPerFinger: on the whole panel).
    /// </summary>
    sealed class FingerWatch
    {
        /// <summary>Canvas pixels no two fingers are ever as near as (a finger is some 90 wide on a phone).</summary>
        const float FINGER = 48f;

        static readonly List<FingerWatch> open = new List<FingerWatch>();   // the fingers followed now

        readonly VisualElement owner;
        readonly Action<Vector2> moved;
        readonly Action<bool> ended;
        readonly EventCallback<PointerDownEvent> onDown;
        readonly EventCallback<PointerMoveEvent> onMove;
        readonly EventCallback<PointerUpEvent> onUp;
        readonly EventCallback<PointerCancelEvent> onCancel;
        readonly EventCallback<PointerCaptureEvent> onTaken;
        readonly EventCallback<PointerCaptureOutEvent> onGivenBack;
        readonly EventCallback<DetachFromPanelEvent> onDetach, onPressedGone;
        VisualElement root, holder, pressed;

        static FingerWatch() => Application.focusChanged += OnAppFocus;

        /// <summary>For `owner`: `moved(at)` when the finger moved to `at` (the panel's pixels), `ended(true)` when it
        /// came up, `ended(false)` when it is gone without that (null: nobody asks).</summary>
        public FingerWatch(VisualElement owner, Action<Vector2> moved, Action<bool> ended)
        {
            this.owner = owner;
            this.moved = moved;
            this.ended = ended;
            onDown = OnDownAgain;
            onMove = OnMove;
            onUp = OnUp;
            onCancel = e => { if (e.pointerId == Pointer) End(false); };
            onTaken = e => { if (e.pointerId == Pointer) HeldBy(e.target as VisualElement); };
            onGivenBack = e => { if (e.pointerId == Pointer && e.target == holder) HeldBy(null); };
            onDetach = _ => End(false);
            onPressedGone = _ => { if (root.panel.GetCapturingElement(Pointer) == null) root.CapturePointer(Pointer); };
        }

        /// <summary>The pointer followed now, or PointerId.invalidPointerId.</summary>
        public int Pointer { get; private set; } = PointerId.invalidPointerId;

        /// <summary>Where the finger is: where it went down, where it moved to, where it came up.</summary>
        public Vector2 At { get; private set; }

        /// <summary>The finger `pointer` went down at `where` on the owner (from its PointerDownEvent).</summary>
        public void Follow(int pointer, Vector2 where) => Follow(owner.panel, pointer, where);

        void Follow(IPanel panel, int pointer, Vector2 where)
        {
            Stop();
            if (panel == null) return;
            Pointer = pointer;
            At = where;
            root = panel.visualTree;
            root.RegisterCallback(onDown, TrickleDown.TrickleDown);
            root.RegisterCallback(onMove, TrickleDown.TrickleDown);
            root.RegisterCallback(onUp, TrickleDown.TrickleDown);
            root.RegisterCallback(onCancel, TrickleDown.TrickleDown);
            root.RegisterCallback(onTaken, TrickleDown.TrickleDown);
            root.RegisterCallback(onGivenBack, TrickleDown.TrickleDown);
            owner?.RegisterCallback(onDetach);
            open.Add(this);
            HeldBy(panel.GetCapturingElement(pointer) as VisualElement);
        }

        /// <summary>The finger is followed no more (its end is not told).</summary>
        public void Stop()
        {
            if (Pointer == PointerId.invalidPointerId) return;
            if (pressed != null)
            {
                pressed.UnregisterCallback(onPressedGone);
                if (root.panel != null && root.HasPointerCapture(Pointer)) root.ReleasePointer(Pointer);
                pressed = null;
            }
            Pointer = PointerId.invalidPointerId;
            HeldBy(null);
            root.UnregisterCallback(onDown, TrickleDown.TrickleDown);
            root.UnregisterCallback(onMove, TrickleDown.TrickleDown);
            root.UnregisterCallback(onUp, TrickleDown.TrickleDown);
            root.UnregisterCallback(onCancel, TrickleDown.TrickleDown);
            root.UnregisterCallback(onTaken, TrickleDown.TrickleDown);
            root.UnregisterCallback(onGivenBack, TrickleDown.TrickleDown);
            owner?.UnregisterCallback(onDetach);
            root = null;
            open.Remove(this);
        }

        void End(bool cameUp)
        {
            if (Pointer == PointerId.invalidPointerId) return;
            Stop();
            ended?.Invoke(cameUp);
        }

        /// <summary>The finger went down on `element`. If that leaves the panel while the finger is down (a pop-up that a
        /// press beside it closes, a page that goes) and no other element has the finger, the root takes it until it is up:
        /// in Godot such a finger is nobody's either. UI Toolkit would give its release to the element that is gone (it
        /// keeps what the press came upon, when no move came before it, until the pointer moves), and that calls nobody: the
        /// finger seemed to be down still, and the next press on the very same spot was taken for this one once more.</summary>
        void WentDownOn(VisualElement element)
        {
            if (element == null || element == root) return;
            pressed = element;
            pressed.RegisterCallback(onPressedGone);
        }

        /// <summary>`element` took the pointer (null: nobody has it): from now on only it gets the finger's events.</summary>
        void HeldBy(VisualElement element)
        {
            if (element == root) element = null;
            if (element == holder) return;
            if (holder != null)
            {
                holder.UnregisterCallback(onDown, TrickleDown.TrickleDown);
                holder.UnregisterCallback(onMove, TrickleDown.TrickleDown);
                holder.UnregisterCallback(onUp, TrickleDown.TrickleDown);
                holder.UnregisterCallback(onCancel, TrickleDown.TrickleDown);
            }
            holder = element;
            if (holder != null)
            {
                holder.RegisterCallback(onDown, TrickleDown.TrickleDown);
                holder.RegisterCallback(onMove, TrickleDown.TrickleDown);
                holder.RegisterCallback(onUp, TrickleDown.TrickleDown);
                holder.RegisterCallback(onCancel, TrickleDown.TrickleDown);
            }
        }

        void OnMove(PointerMoveEvent e)
        {
            if (e.pointerId != Pointer) return;
            if ((e.pressedButtons & 1) == 0)
            {
                End(false);
                return;
            }
            At = e.position;
            moved?.Invoke(At);
        }

        void OnUp(PointerUpEvent e)
        {
            if (e.pointerId != Pointer) return;
            // The Input System gives a release the place of the finger that moved last: with two fingers down that may
            // be the other one's. This one is where it was last heard of.
            Vector2 where = e.position;
            if ((where - At).sqrMagnitude < FINGER * FINGER) At = where;
            End(true);
        }

        /// <summary>The followed finger's press once more: no press, and the focus stays where it is (a field that is
        /// typed in keeps the phone's keyboard).</summary>
        void OnDownAgain(PointerDownEvent e)
        {
            if (e.pointerId != Pointer) return;
            (e.currentTarget as VisualElement)?.panel?.focusController?.IgnoreEvent(e);
            e.StopImmediatePropagation();
        }

        // ------------------------------------------------------------------ one press per finger, on a whole panel

        static readonly ConditionalWeakTable<VisualElement, object> panels = new ConditionalWeakTable<VisualElement, object>();
        static readonly EventCallback<AttachToPanelEvent> onAttach = e => WatchPanel(e.destinationPanel);
        static readonly EventCallback<PointerDownEvent> onPress = OnPress;
        static readonly FingerWatch[] touches = new FingerWatch[PointerId.touchPointerCount];

        /// <summary>On the panel `element` is on, now or once it comes to one, a finger's press counts once, whatever it is
        /// on: a tap that closed a pop-up would press the button under it as well, a press on a scroll bar's groove would
        /// move two pages and a tap in a field would mark the word there. (Every button, list and field asks for it; a
        /// panel is watched once.)</summary>
        public static void OnePressPerFinger(VisualElement element)
        {
            element.RegisterCallback(onAttach);
            WatchPanel(element.panel);
        }

        static void WatchPanel(IPanel panel)
        {
            var root = panel?.visualTree;
            if (root == null || panels.TryGetValue(root, out _)) return;
            panels.Add(root, null);
            root.RegisterCallback(onPress, TrickleDown.TrickleDown);
        }

        static void OnPress(PointerDownEvent e)
        {
            int touch = e.pointerId - PointerId.touchPointerIdBase;
            if (touch < 0 || touch >= touches.Length) return;   // a mouse presses once
            var finger = touches[touch] ??= new FingerWatch(null, null, null);
            var panel = (e.currentTarget as VisualElement)?.panel;
            if (finger.Pointer == e.pointerId && finger.root == panel?.visualTree)
            {
                finger.OnDownAgain(e);
                return;
            }
            finger.Follow(panel, e.pointerId, e.position);
            finger.WentDownOn(e.target as VisualElement);
        }

        // ------------------------------------------------------------------ the app loses the focus

        /// <summary>No word comes of the fingers that are down when the app loses the focus (Unity drops them), and UI
        /// Toolkit would hand the next touch to whatever had the last one: that tap was lost. So each of them ends
        /// here as a touch the phone takes away does, for everything that knows of it: a PointerCancelEvent. (Godot
        /// lets go of the pressed control here too, with a release: the port presses nothing.)</summary>
        static void OnAppFocus(bool has)
        {
            if (has) return;
            foreach (var document in UnityEngine.Object.FindObjectsByType<UIDocument>(FindObjectsSortMode.None))
            {
                var panel = document.rootVisualElement?.panel;
                if (panel == null) continue;
                for (int pointer = 0; pointer < PointerId.maxPointers; pointer++)
                {
                    if (panel.GetCapturingElement(pointer) is VisualElement element && element.panel == panel)
                        Cancel(panel, pointer, element.worldBound.center);
                }
            }
            while (open.Count > 0)   // and those nobody took
            {
                var watch = open[open.Count - 1];
                if (watch.root.panel != null) Cancel(watch.root.panel, watch.Pointer, watch.At);
                watch.End(false);
            }
        }

        static void Cancel(IPanel panel, int pointer, Vector2 where)
        {
            var touch = new Touch { fingerId = pointer - PointerId.touchPointerIdBase, phase = TouchPhase.Canceled, position = where, rawPosition = where };
            using (var e = PointerCancelEvent.GetPooled(touch))
                panel.visualTree.SendEvent(e);
        }
    }

    /// <summary>
    /// Godot's VScrollBar (scene/gui/scroll_bar.cpp) as a ScrollContainer has it: a Range (step 0) of the content's
    /// height with the container's height as its page; drawn as its "scroll" StyleBox over the whole bar and its
    /// "grabber" StyleBox (page / range of the bar's length, at the value; "grabber_highlight" under the pointer,
    /// "grabber_pressed" while dragged). A press on the grip drags it, a press above or below it moves a page.
    /// Without StyleBoxes it keeps the sizes of Godot's default theme (an 8 px bar, an 8 px grip at least) and
    /// draws nothing.
    /// </summary>
    public class UiScrollBar : VisualElement
    {
        /// <summary>Godot's default theme: the minimum sizes of VScrollBar's "scroll" and "grabber" StyleBoxes.</summary>
        public static readonly Vector2 DEFAULT_SCROLL_MIN = new Vector2(8f, 0f), DEFAULT_GRABBER_MIN = new Vector2(8f, 8f);

        enum Highlight { None, Range }

        readonly Dictionary<string, StyleBox> styles = new Dictionary<string, StyleBox>(StringComparer.Ordinal);
        double max = 100.0, page, value;
        Vector2 customMinimumSize;
        Highlight highlight;
        bool dragActive;
        double dragPosAtClick, dragValueAtClick;
        int dragPointer = PointerId.invalidPointerId;

        static readonly UiMesh boxMesh = new UiMesh();

        /// <summary>Range's `value_changed(value)` signal.</summary>
        public event Action<double> ValueChanged;

        public UiScrollBar()
        {
            style.position = Position.Absolute;
            style.right = 0f;
            style.top = 0f;
            style.bottom = 0f;
            generateVisualContent += Paint;
            RegisterCallback<PointerDownEvent>(OnPointerDown);
            RegisterCallback<PointerMoveEvent>(OnPointerMove);
            RegisterCallback<PointerUpEvent>(OnPointerUp);
            RegisterCallback<PointerLeaveEvent>(_ => SetHighlight(Highlight.None));
            RegisterCallback<PointerCaptureOutEvent>(_ => EndDrag());
            // off its page it has no finger: no word comes of that finger's end, and the grip would take no other one
            RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                EndDrag();
                SetHighlight(Highlight.None);
            });
        }

        // ------------------------------------------------------------------ Range (min 0, step 0)

        public double MaxValue => max;
        public double Page => page;
        public double Value
        {
            get => value;
            set => SetValue(value);
        }

        /// <summary>ScrollBar.scroll_to.</summary>
        public void ScrollTo(double v) => SetValue(v);

        /// <summary>ScrollBar.scroll: the value moved by `amount`.</summary>
        public void Scroll(double amount) => SetValue(value + amount);

        /// <summary>set_max and set_page (the page held inside the range), then the value set again.</summary>
        public void SetRange(double newMax, double newPage)
        {
            newMax = Math.Max(newMax, 0.0);
            newPage = newPage < 0.0 ? 0.0 : newPage > newMax ? newMax : newPage;
            if (newMax == max && newPage == page) return;
            max = newMax;
            page = newPage;
            SetValue(value);
            MarkDirtyRepaint();
        }

        void SetValue(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return;   // Math::is_finite
            if (v > max - page) v = max - page;   // allow_greater off
            if (v < 0.0) v = 0.0;                 // allow_lesser off
            if (v == value) return;
            value = v;
            MarkDirtyRepaint();
            ValueChanged?.Invoke(value);
        }

        /// <summary>Range.get_as_ratio.</summary>
        public double GetAsRatio()
        {
            if (Math.Abs(max) < 0.00001) return 1.0;   // is_equal_approx(max, 0)
            double v = value < 0.0 ? 0.0 : value > max ? max : value;
            return v / max;
        }

        // ------------------------------------------------------------------ theme overrides, sizes

        /// <summary>add_theme_stylebox_override: "scroll", "scroll_focus", "grabber", "grabber_highlight",
        /// "grabber_pressed".</summary>
        public void AddThemeStyleboxOverride(string name, StyleBox box)
        {
            styles[name] = box;
            MarkDirtyRepaint();
        }

        public StyleBox GetThemeStyleboxOverride(string name) => styles.TryGetValue(name, out var b) ? b : null;

        public IReadOnlyDictionary<string, StyleBox> StyleboxOverrides => styles;

        /// <summary>Control.custom_minimum_size.</summary>
        public Vector2 CustomMinimumSize
        {
            get => customMinimumSize;
            set => customMinimumSize = value;
        }

        Vector2 ScrollMin => GetThemeStyleboxOverride("scroll")?.GetMinimumSize() ?? DEFAULT_SCROLL_MIN;

        /// <summary>ScrollBar.get_grabber_min_size (vertical).</summary>
        public double GrabberMinSize => GetThemeStyleboxOverride("grabber")?.GetMinimumSize().y ?? DEFAULT_GRABBER_MIN.y;

        /// <summary>ScrollBar.get_minimum_size with the custom minimum size (get_combined_minimum_size).</summary>
        public Vector2 GetCombinedMinimumSize()
        {
            var bg = ScrollMin;
            var own = new Vector2(bg.x, bg.y + (float)GrabberMinSize);
            return new Vector2(Mathf.Max(own.x, customMinimumSize.x), Mathf.Max(own.y, customMinimumSize.y));
        }

        /// <summary>ScrollBar.get_area_size: the length the grip moves along.</summary>
        public double AreaSize(float length) => length - ScrollMin.y - GrabberMinSize;

        /// <summary>ScrollBar.get_grabber_size.</summary>
        public double GrabberSize(float length)
        {
            if (max <= 0.0) return 0.0;
            return page / max * AreaSize(length) + GrabberMinSize;
        }

        /// <summary>ScrollBar.get_grabber_offset.</summary>
        public double GrabberOffset(float length) => AreaSize(length) * GetAsRatio();

        /// <summary>Where the grip is drawn on a bar of `size`.</summary>
        public Rect GrabberRect(Vector2 size)
        {
            var bg = GetThemeStyleboxOverride("scroll");
            float top = (float)GrabberOffset(size.y) + (bg?.GetMargin(StyleBox.Side.Top) ?? 0f);
            return new Rect(0f, top, size.x, (float)GrabberSize(size.y));
        }

        /// <summary>True while the grip is dragged.</summary>
        public bool Dragging => dragActive;

        /// <summary>The grip's look now: pressed while dragged, highlight under the pointer, else normal.</summary>
        public string GrabberStyleName => dragActive ? "grabber_pressed" : highlight == Highlight.Range ? "grabber_highlight" : "grabber";

        void Paint(MeshGenerationContext mgc)
        {
            var size = layout.size;
            if (!(size.x > 0f) || !(size.y > 0f)) return;
            var bg = GetThemeStyleboxOverride("scroll");
            if (bg != null)
            {
                bg.Draw(boxMesh, new Rect(Vector2.zero, size));
                boxMesh.Paint(mgc);
            }
            var grabber = GetThemeStyleboxOverride(GrabberStyleName);
            if (grabber != null)
            {
                grabber.Draw(boxMesh, GrabberRect(size));
                boxMesh.Paint(mgc);
            }
        }

        // ------------------------------------------------------------------ the pointer (ScrollBar gui_input)

        /// <summary>A press at `y` (the bar's local pixels) on a bar `length` long: on the grip a drag, above or
        /// below it a page.</summary>
        public void PressAt(float y, float length)
        {
            double grabberOfs = GrabberOffset(length), grabberSize = GrabberSize(length);
            double ofs = y;
            if (ofs < grabberOfs)
            {
                double change = page != 0.0 ? page : max / 16.0;
                ScrollTo(Clamp(value - change, 0.0, max - page));
                return;
            }
            ofs -= grabberOfs;
            if (ofs < grabberSize)
            {
                dragActive = true;
                dragPosAtClick = grabberOfs + ofs;
                dragValueAtClick = GetAsRatio();
                MarkDirtyRepaint();
                return;
            }
            double down = page != 0.0 ? page : max / 16.0;
            ScrollTo(Clamp(value + down, 0.0, max - page));
        }

        /// <summary>The pointer moved to `y` while the grip is dragged.</summary>
        public void DragTo(float y, float length)
        {
            if (!dragActive) return;
            double area = AreaSize(length);
            double diff = (y - dragPosAtClick) / area;
            // Range.set_as_ratio (min 0, step 0)
            SetValue(Clamp(max * (dragValueAtClick + diff), 0.0, max));
        }

        public void EndDrag()
        {
            if (!dragActive) return;
            dragActive = false;
            if (dragPointer != PointerId.invalidPointerId && panel != null && this.HasPointerCapture(dragPointer)) this.ReleasePointer(dragPointer);
            dragPointer = PointerId.invalidPointerId;
            MarkDirtyRepaint();
        }

        static double Clamp(double v, double lo, double hi) => v < lo ? lo : v > hi ? hi : v;

        void SetHighlight(Highlight h)
        {
            if (highlight == h) return;
            highlight = h;
            MarkDirtyRepaint();
        }

        void OnPointerDown(PointerDownEvent e)
        {
            if (e.button != 0) return;
            e.StopPropagation();   // a ScrollBar takes every touch on it
            if (dragActive) return;   // one finger drags the grip
            PressAt(e.localPosition.y, layout.height);
            if (dragActive)
            {
                dragPointer = e.pointerId;
                this.CapturePointer(e.pointerId);
            }
        }

        void OnPointerMove(PointerMoveEvent e)
        {
            if (dragActive)
            {
                if (e.pointerId == dragPointer) DragTo(this.WorldToLocal(e.position).y, layout.height);
                return;
            }
            SetHighlight(Highlight.Range);
        }

        void OnPointerUp(PointerUpEvent e)
        {
            if (e.pointerId == dragPointer) EndDrag();
        }
    }
}
