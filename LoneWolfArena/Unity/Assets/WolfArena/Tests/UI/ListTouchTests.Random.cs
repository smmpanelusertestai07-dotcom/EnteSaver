using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// Two fingers that do whatever two fingers may, by the roll of a die (always the same one): they go down on
    /// anything, wobble, drag, flick, cross each other, come up in any order or are taken away, while the page under
    /// them closes, hides, is built anew, switches a button off or opens a pop-up, a cover over it goes at the press, or
    /// the app loses the focus. What the buttons then report is what Godot's would (Hand: BaseButton's press_attempt and
    /// pressing_inside, ui.gd on_tap, ScrollContainer's dead zone and its glide), no list moves that no finger dragged,
    /// and after each gesture nothing is held, nothing is lit, no finger is remembered and the next tap is one press of
    /// the button under it.
    /// </summary>
    public partial class ListTouchTests
    {
        const int GESTURES = 100;    // for each seed

        /// <summary>One finger, as Godot sees it.</summary>
        sealed class Hand
        {
            public bool Down;
            public Vector2 From, At;
            public UiButton On;          // the button that has its press (null: none, or no more)
            public bool Inside;          // it was on that button after its last move
            public UiScroll Of;          // the list that follows it (null: none, or a list that has another finger)
            public bool Moved, Scrolls;  // it moved on that list, and past the dead zone
            public bool Bar;             // it is on a list's scroll bar
            public bool Line;            // the tapped line has its press
        }

        sealed class Page
        {
            public UiScroll Below, Above;
            public UiPanel Popup, Line;
            public UiButton Close;
            public VisualElement[] Rows;
            public readonly List<UiButton> All = new List<UiButton>();
        }

        static IList OpenWatches() => (IList)typeof(UiScroll).Assembly.GetType("WolfArena.UI.FingerWatch", true)
            .GetField("open", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);

        Page APageWithEverything()
        {
            var p = new Page { Rows = Buttons(16) };
            foreach (var r in p.Rows)
                p.All.Add((UiButton)r);
            p.Line = new UiPanel { name = "Line" };
            p.Line.style.height = 56f;
            UiKit.OnTap(p.Line, () => log.Add("Line"), 0);
            var slider = UiKit.StyledSlider(50.0, 0.0, 100.0);
            slider.name = "Slider";
            slider.style.height = 56f;
            var field = new UiLineEdit { name = "Field", Text = "typed" };
            UiLayout.SetCustomMinimumSize(field, new Vector2(0f, 56f));
            field.style.height = 56f;
            var plate = new UiPanel { name = "Plate" };
            plate.style.height = 56f;
            foreach (var (row, with) in new (int, VisualElement)[] { (1, p.Line), (3, slider), (5, field), (8, plate) })
            {
                p.All.Remove((UiButton)p.Rows[row]);
                p.Rows[row] = with;
            }
            p.Below = List(PLACE, p.Rows);
            p.Below.name = "Below";
            root.Add(p.Below);
            foreach (var b in Buttons(3, "FREE "))
            {
                Placed(b, 720f, 100f + 90f * p.All.FindAll(o => o.name.StartsWith("FREE ", StringComparison.Ordinal)).Count, 300f, 70f);
                p.All.Add((UiButton)b);
            }
            var alone = Placed(UiKit.StyledSlider(50.0, 0.0, 100.0), 720f, 400f, 300f, 50f);
            alone.name = "FreeSlider";
            p.Popup = new UiPanel { name = "Popup" };
            p.Popup.style.position = Position.Absolute;
            p.Popup.style.left = 60f;
            p.Popup.style.top = 40f;
            p.Popup.style.width = 580f;
            p.Popup.style.height = 520f;
            var over = Buttons(16, "OVER ");
            foreach (var b in over)
                p.All.Add((UiButton)b);
            p.Above = List(new Rect(40f, 90f, 500f, 400f), over);
            p.Above.name = "Above";
            p.Popup.Add(p.Above);
            p.Close = (UiButton)Buttons(1, "CLOSE ")[0];
            p.Close.style.position = Position.Absolute;
            p.Close.style.left = 440f;
            p.Close.style.top = 10f;
            p.Close.style.width = 120f;
            p.Close.Pressed += () => p.Popup.RemoveFromHierarchy();
            p.All.Add(p.Close);
            p.Popup.Add(p.Close);
            Show(p.Below);
            return p;
        }

        static T Around<T>(VisualElement e) where T : VisualElement
        {
            for (; e != null; e = e.hierarchy.parent)
                if (e is T t)
                    return t;
            return null;
        }

        static bool Shown(VisualElement e)
        {
            if (e.panel == null)
                return false;
            for (; e != null; e = e.hierarchy.parent)
                if (!UiLayout.IsVisible(e))
                    return false;
            return true;
        }

        [Test]
        public void WhateverTwoFingersDoNothingIsHeldAndTheNextTapCounts([NUnit.Framework.Range(1, 10)] int seed)
        {
            var dice = new System.Random(seed);
            var p = APageWithEverything();
            var hands = new[] { new Hand(), new Hand() };
            var said = new List<string>();      // the gesture in words
            var expected = new List<string>();
            var watches = OpenWatches();
            var free = new HashSet<UiScroll>(); // the lists that may move in this gesture
            var places = new Dictionary<UiScroll, float>();

            string Told() => "seed " + seed.ToString(CultureInfo.InvariantCulture) + ": " + string.Join("; ", said);
            string P(Vector2 v) => "(" + v.x.ToString("0", CultureInfo.InvariantCulture) + ", " + v.y.ToString("0", CultureInfo.InvariantCulture) + ")";
            int Roll(int n) => dice.Next(n);
            phone.EveryFrame = () =>
            {
                p.Below.PhysicsStep(TICK);
                p.Above.PhysicsStep(TICK);
            };

            // ---- what Godot makes of it
            void Pressed(int f, Vector2 at)
            {
                var h = hands[f];
                var other = hands[1 - f];
                h.Down = true;
                h.From = h.At = at;
                h.On = null;
                h.Of = null;
                h.Line = h.Moved = h.Scrolls = false;
                var picked = root.panel.Pick(at);
                var b = Around<UiButton>(picked);
                if (b != null && !b.Disabled && !(other.Down && other.On == b))
                {
                    h.On = b;
                    h.Inside = true;
                }
                if (picked != null && Around<UiPanel>(picked) == p.Line && Around<UiButton>(picked) == null)
                {
                    h.Line = true;
                    other.Line = false;         // (on_tap keeps the last finger's place)
                }
                var list = Around<UiScroll>(picked);
                h.Bar = Around<UiScrollBar>(picked) != null;
                if (h.Bar)
                    free.Add(list);
                else if (list != null && Around<UiLineEdit>(picked) == null && !(other.Down && other.Of == list))
                    h.Of = list;
            }

            void Moved(int f, Vector2 to)
            {
                var h = hands[f];
                if (to == h.At)
                    return;                     // (nobody is told of a finger that rests)
                h.At = to;
                if (h.On != null)
                    h.Inside = h.On.panel != null && h.On.worldBound.Contains(to);
                h.Moved = h.Of != null;
                if (h.Of != null && !h.Scrolls && Mathf.Abs(to.y - h.From.y) > UiKit.SCROLL_DEADZONE)
                {
                    h.Scrolls = true;
                    free.Add(h.Of);
                    // NOTIFICATION_SCROLL_BEGIN, once, to all that is in the list
                    foreach (var o in hands)
                        if (o.On != null && Around<UiScroll>(o.On) == h.Of)
                            o.On = null;
                    h.Line = false;
                }
            }

            void Ended(int f, bool cameUp, bool taken = false)
            {
                var h = hands[f];
                if (cameUp && !taken && h.On != null && h.Inside)
                    expected.Add(h.On.name);
                if (cameUp && h.Line && Vector2.Distance(h.From, h.At) < UiKit.SCROLL_DEADZONE)
                    expected.Add("Line");       // (on_tap takes a touch that is taken away for one that came up)
                if (cameUp && h.Moved)
                    free.Add(h.Of);             // (Godot's list glides on from a wobble's speed as well)
                h.Down = h.Line = false;
                h.On = null;
                h.Of = null;
            }

            // a button that is off the page or hidden has no press (BaseButton's EXIT_TREE and VISIBILITY_CHANGED); a line
            // that is hidden still hears its finger's end (the viewport's touch_focus)
            void Gone()
            {
                foreach (var h in hands)
                {
                    if (h.On != null && (h.On.Disabled || !Shown(h.On)))
                        h.On = null;
                    if (h.Line && p.Line.panel == null)
                        h.Line = false;
                    if (h.Of != null && h.Of.panel == null)
                        h.Of = null;
                }
            }

            Vector2 Somewhere()
            {
                if (Roll(5) == 0)
                    return new Vector2(Roll(1200) + 40, Roll(640) + 40);
                var on = new List<VisualElement>();
                root.Query<VisualElement>().ForEach(e =>
                {
                    if ((e is UiButton || e is UiSlider || e is UiScrollBar || e is UiLineEdit || e == p.Line || e.name == "Plate") && Shown(e))
                    {
                        var c = e.worldBound.center;
                        var hit = root.panel.Pick(c);
                        if (hit != null && (hit == e || e.Contains(hit)))
                            on.Add(e);
                    }
                });
                var r = on[Roll(on.Count)].worldBound;
                return new Vector2(Mathf.Round(r.xMin + 3f + (float)dice.NextDouble() * (r.width - 6f)), Mathf.Round(r.yMin + 3f + (float)dice.NextDouble() * (r.height - 6f)));
            }

            // two fingers are never as near as this (FingerWatch.FINGER: a release has the place of the last one that moved)
            bool Near(Vector2 at, int other) => hands[other].Down && Vector2.Distance(at, hands[other].At) < 50f;

            Vector2 Next(int f)
            {
                var h = hands[f];
                int far = Roll(3) == 0 ? 160 : 6;
                var to = h.At + new Vector2(Roll(2 * far + 1) - far, Roll(2 * far + 1) - far);
                to = new Vector2(Mathf.Clamp(Mathf.Round(to.x), 5f, 1275f), Mathf.Clamp(Mathf.Round(to.y), 5f, 715f));
                if (Mathf.Abs(Mathf.Abs(to.y - h.From.y) - UiKit.SCROLL_DEADZONE) < 1f)
                    to.y = h.From.y;           // (the dead zone's edge itself: ADragScrollsTheListAndPressesNothing)
                return Near(to, 1 - f) ? h.At : to;
            }

            void Move(int f, bool frame = true)
            {
                var to = Next(f);
                said.Add("finger " + f + " to " + P(to));
                Moved(f, to);
                phone.Move(to, f, frame);
            }

            void Check(string when)
            {
                Assert.That(log, Is.EqualTo(expected), "what was pressed " + when + ", " + Told());
                foreach (var at in places)
                    if (!free.Contains(at.Key))
                        Assert.That(at.Key.ScrollVertical, Is.EqualTo(at.Value), "no finger dragged " + at.Key.name + " " + when + ", " + Told());
            }

            void Up(int f)
            {
                Ended(f, true);
                phone.Up(f);
                Gone();                         // (what it pressed may have closed the pop-up)
            }

            Vector2 Glide(UiScroll list)
            {
                for (int i = 0; i < 2000 && list.Dragging; i++)
                    list.PhysicsStep(TICK);
                Assert.That(list.Dragging, Is.False, list.name + " has a finger or glides for ever, " + Told());
                return new Vector2(0f, list.ScrollVertical);
            }

            phone.TapOn(p.All[0]);
            log.Clear();
            for (int g = 0; g < GESTURES; g++)
            {
                said.Clear();
                expected.Clear();
                log.Clear();
                said.Add("gesture " + g.ToString(CultureInfo.InvariantCulture) + (p.Popup.panel != null ? " with the pop-up" : ""));
                free.Clear();
                foreach (var list in new[] { p.Below, p.Above })
                {
                    places[list] = list.ScrollVertical;
                    if (list.Dragging)
                        free.Add(list);         // it glides on
                }
                int steps = 2 + Roll(9);
                for (int s = 0; s < steps; s++)
                {
                    int f = Roll(2);
                    var h = hands[f];
                    int what = Roll(20);
                    if (!h.Down)
                    {
                        if (hands[1 - f].Down && Roll(2) == 0)
                            continue;
                        var at = Somewhere();
                        if (Near(at, 1 - f))
                            continue;
                        if (Roll(8) == 0)
                        {
                            var cover = Placed(new VisualElement { name = "a cover that goes at the press" }, 0f, 0f, 1280f, 720f);
                            cover.RegisterCallback<PointerDownEvent>(_ => cover.RemoveFromHierarchy());
                            ScreenTree.LayOut(root);
                        }
                        said.Add("finger " + f + " down at " + P(at) + " on " + (Around<UiButton>(root.panel.Pick(at))?.name ?? root.panel.Pick(at)?.name ?? "nothing"));
                        Pressed(f, at);
                        phone.Down(at, f);
                    }
                    else if (what < 9)
                    {
                        Move(f);
                    }
                    else if (what < 11 && hands[1 - f].Down && !h.Bar && !h.Scrolls)
                    {
                        // (both in one frame: not when the first one's move takes the second one's button along)
                        Move(f, false);
                        Move(1 - f);
                    }
                    else if (what < 15)
                    {
                        said.Add("finger " + f + " up");
                        Up(f);
                    }
                    else if (what == 15)
                    {
                        said.Add("finger " + f + " taken away");
                        Ended(f, true, taken: true);
                        phone.Cancel(f);
                        Gone();
                    }
                    else if (what == 16)
                    {
                        said.Add("the app loses the focus");
                        Ended(0, false);
                        Ended(1, false);
                        phone.LoseTheFocus();
                        phone.GetTheFocus();
                    }
                    else
                    {
                        var list = p.Popup.panel != null && Roll(2) == 0 ? p.Above : p.Below;
                        switch (Roll(5))
                        {
                            case 0:
                                said.Add(list.name + " leaves the page");
                                list.RemoveFromHierarchy();
                                break;
                            case 1:
                                said.Add(list.name + " hides");
                                UiLayout.SetVisible(list, false);
                                free.Add(list);     // (a hidden list has no height: it is back at its top)
                                break;
                            case 2:
                                if (h.On == null)
                                    continue;
                                said.Add(h.On.name + " is switched off");
                                h.On.Disabled = true;
                                break;
                            case 3:
                                if (h.On == null || Around<UiScroll>(h.On) == null)
                                    continue;
                                said.Add(h.On.name + " is taken out of the list");
                                free.Add(Around<UiScroll>(h.On));
                                h.On.RemoveFromHierarchy();
                                break;
                            default:
                                if (p.Popup.panel != null)
                                    continue;
                                said.Add("the pop-up opens");
                                root.Add(p.Popup);
                                Show(p.Below, p.Above);
                                break;
                        }
                        Gone();
                        phone.Frame();
                    }
                    Check("in the gesture");
                }
                foreach (int f in Roll(2) == 0 ? new[] { 0, 1 } : new[] { 1, 0 })
                {
                    if (!hands[f].Down)
                        continue;
                    said.Add("finger " + f + " up at last");
                    Up(f);
                }
                Check("at the gesture's end");

                // nothing is left of it
                Assert.That(watches.Count, Is.EqualTo(0), "a finger is followed that is up, " + Told());
                for (int id = 0; id < PointerId.maxPointers; id++)
                    Assert.That(root.panel.GetCapturingElement(id), Is.Null, "pointer " + id + " is held, " + Told());
                foreach (var b in p.All)
                {
                    b.Disabled = false;
                    Assert.That((b.IsPressed(), b.IsHovered(), b.GetDrawMode()), Is.EqualTo((false, false, UiButton.DrawMode.Normal)), b.name + " is lit, " + Told());
                }
                foreach (var list in new[] { p.Below, p.Above })
                    Assert.That(list.GetVScrollBar().Dragging, Is.False, list.name + "'s grip is held, " + Told());
                root.Query<UiSlider>().ForEach(sl => Assert.That((sl.Dragging, sl.Highlighted), Is.EqualTo((false, false)), sl.name + " is held, " + Told()));

                // the page as it was
                if (p.Below.panel == null)
                    root.Insert(0, p.Below);
                if (p.Above.parent == null)
                    p.Popup.Insert(0, p.Above);
                UiLayout.SetVisible(p.Below, true);
                UiLayout.SetVisible(p.Above, true);
                foreach (var b in p.All)
                {
                    if (b.parent != null)
                        continue;
                    var list = b.name.StartsWith("ROW", StringComparison.Ordinal) ? p.Below : p.Above;
                    ((UiBox)list[0]).AddChild(b);
                }
                Show(p.Below, p.Above);
                Check("when all is over");
                if (Roll(4) == 0 && p.Popup.panel != null)
                    p.Popup.RemoveFromHierarchy();
                if (Roll(5) == 0 && (p.Below.Dragging || p.Above.Dragging))
                    continue;                  // the next gesture begins while a list glides
                Glide(p.Below);
                Glide(p.Above);
                Show(p.Below, p.Above);

                // the next tap
                var place = (p.Below.ScrollVertical, p.Above.ScrollVertical);
                var seen = p.All.FindAll(b =>
                {
                    if (!Shown(b))
                        return false;
                    var hit = root.panel.Pick(b.worldBound.center);
                    return hit != null && (hit == b || b.Contains(hit));
                });
                Assert.That(seen.Count, Is.GreaterThan(3), "buttons in view");
                var next = seen[Roll(seen.Count)];
                log.Clear();
                said.Add("a tap on " + next.name);
                var on = next.worldBound.center;
                phone.Down(on);
                if (Roll(2) == 0)
                    phone.Move(on + new Vector2(Roll(9) - 4, Roll(9) - 4));
                phone.Up();
                Assert.That(log, Is.EqualTo(new[] { next.name }), "the next tap, " + Told());
                Assert.That((p.Below.ScrollVertical, p.Above.ScrollVertical), Is.EqualTo(place), "no list moves under it, " + Told());
                Assert.That(watches.Count, Is.EqualTo(0), "its finger is up, " + Told());
                if (p.Popup.panel == null)
                    Show(p.Below);
            }
        }
    }
}
