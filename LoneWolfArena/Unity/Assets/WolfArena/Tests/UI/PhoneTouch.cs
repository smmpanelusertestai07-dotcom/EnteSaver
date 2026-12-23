using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// Fingers on the app's panel, sent the whole way a phone's fingers take to it (Press starts at the last step): a
    /// touchscreen of the Input System (its test fixture's: the machine's own devices stay out of it), then the Input
    /// System's provider for the UI (InputSystemProvider: with activeInputHandler 2 it is the one that feeds the panels
    /// in the app, not the old Input Manager), then UI Toolkit's event system, which picks the panel and sends it the
    /// events, then the panel's own dispatch (to the element that took the pointer, else to the one under the finger).
    /// What it sends for a touch, and Press does not (ListTouchTests.WhatAPhoneSendsForATouch): every touch after the
    /// first one comes as a MOVE to its place with no button held and then, in the same frame, as the press; its first
    /// move is followed by its press once more; a finger has the lowest free pointer, so one finger after another is
    /// always the same pointer.
    /// An EditMode test runs no player loop, so Frame does its work for one frame: the Input System's update, the
    /// provider's, the event system's and the panel's layout. Unity's own parts of it are internal: they are found by
    /// name, and a Unity that has them no more fails here.
    /// </summary>
    sealed class PhoneTouch : IDisposable
    {
        const BindingFlags ANY = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        readonly VisualElement page;
        readonly InputTestFixture input = new InputTestFixture();
        readonly Type eventProvider;
        readonly object events, provider, providerBefore, always;
        readonly PropertyInfo ready;
        readonly MethodInfo updateProvider, updateEvents, focusChanged;
        readonly bool readyBefore;
        readonly Func<bool> takenBefore;
        readonly int[] touchIds = new int[10];         // a finger that is down -> the phone's number for this touch
        readonly Vector2[] places = new Vector2[10];   // where it is (the panel's pixels)
        int touches;
        bool over, taken;
        Mouse mouse;

        /// <summary>What else the app does in a frame (a list's physics tick).</summary>
        public Action EveryFrame;

        /// <summary>A phone with `page` on its screen.</summary>
        public PhoneTouch(VisualElement page)
        {
            this.page = page;
            Assert.That(page.panel, Is.Not.Null, page.name + " is on a panel");
            var ui = typeof(VisualElement).Assembly;
            var runtime = ui.GetType("UnityEngine.UIElements.UIElementsRuntimeUtility", true);
            events = runtime.GetProperty("defaultEventSystem", ANY).GetValue(null);
            ready = events.GetType().GetProperty("isInputReady", ANY);
            updateEvents = events.GetType().GetMethod("Update", ANY);
            always = Enum.Parse(updateEvents.GetParameters()[0].ParameterType, "Always");
            eventProvider = Type.GetType("UnityEngine.InputForUI.EventProvider, UnityEngine.InputForUIModule", true);
            focusChanged = typeof(Application).GetMethod("InvokeFocusChanged", ANY);
            Assert.That(focusChanged, Is.Not.Null, "Application.InvokeFocusChanged");
            // the event system lets go of the machine's input before the fixture puts it away
            readyBefore = (bool)ready.GetValue(events);
            ready.SetValue(events, false);
            events.GetType().GetMethod("Reset", ANY).Invoke(events, null);
            input.Setup();
            providerBefore = eventProvider.GetProperty("provider", ANY).GetValue(null);
            // the app's start (InputSystemProvider's RuntimeInitializeOnLoadMethod): its class puts itself in the
            // Input Manager's place when the project uses the Input System
            var fromInputSystem = Type.GetType("UnityEngine.InputSystem.Plugins.InputForUI.InputSystemProvider, Unity.InputSystem.ForUI", true);
            RuntimeHelpers.RunClassConstructor(fromInputSystem.TypeHandle);
            provider = eventProvider.GetProperty("provider", ANY).GetValue(null);
            Assert.That(provider.GetType(), Is.EqualTo(fromInputSystem), "the provider that feeds the panels in the app");
            updateProvider = fromInputSystem.GetMethod("Update", ANY);
            InputSystem.AddDevice<Touchscreen>();
            // no finger left on the panels by a test before this one
            ui.GetType("UnityEngine.UIElements.PointerDeviceState", true).GetMethod("Reset", ANY).Invoke(null, null);
            typeof(PointerCaptureHelper).GetMethod("ResetPointerDispatchState", ANY).Invoke(null, new object[] { page.panel });
            ready.SetValue(events, true);
            takenBefore = UiButton.TouchesTaken;
            UiButton.TouchesTaken = () => taken;
            ScreenTree.LayOut(page);
        }

        public void Dispose()
        {
            if (over)
                return;
            over = true;
            UiButton.TouchesTaken = takenBefore;
            // a test that failed half-way has its fingers down: the app's panel would wait for their end
            for (int i = 0; i < touchIds.Length && page.panel != null; i++)
                if (touchIds[i] != 0)
                    Up(i);
            // the provider's own actions (it throws them away with Destroy, which an EditMode test may not)
            var actionsField = provider.GetType().GetField("m_DefaultInputActions", ANY);
            var actions = (DefaultInputActions)actionsField.GetValue(provider);
            actionsField.SetValue(provider, null);
            ready.SetValue(events, false);
            if (actions != null)
                UnityEngine.Object.DestroyImmediate(actions.asset);
            input.TearDown();
            eventProvider.GetMethod("SetInputSystemProvider", ANY).Invoke(null, new[] { providerBefore });
            ready.SetValue(events, readyBefore);
        }

        /// <summary>One frame of the app.</summary>
        public void Frame()
        {
            InputSystem.Update();
            updateProvider.Invoke(provider, null);    // (EventProvider.NotifyUpdate does it in play mode)
            updateEvents.Invoke(events, new[] { always });
            EveryFrame?.Invoke();
            ScreenTree.LayOut(page);
        }

        public void Frames(int n)
        {
            for (int i = 0; i < n; i++)
                Frame();
        }

        /// <summary>The screen's pixel (from its bottom left, as the phone's touches come here) of the panel's `at`.</summary>
        Vector2 ScreenOf(Vector2 at)
        {
            float canvasPerPixel = RuntimePanelUtils.ScreenToPanel(page.panel, new Vector2(1000f, 1000f)).x / 1000f;
            return new Vector2(at.x / canvasPerPixel, Screen.height - at.y / canvasPerPixel);
        }

        // ------------------------------------------------------------------ fingers (places in the panel's pixels)

        /// <summary>A finger goes down at `at`, and a frame.</summary>
        public void Down(Vector2 at, int finger = 0)
        {
            Assert.That(touchIds[finger], Is.EqualTo(0), "finger " + finger + " is up");
            touchIds[finger] = ++touches;
            places[finger] = at;
            input.BeginTouch(touchIds[finger], ScreenOf(at), queueEventOnly: true);
            Frame();
        }

        /// <summary>The finger moves to `at`, and a frame (`frame` off: another finger moves in the same one).</summary>
        public void Move(Vector2 at, int finger = 0, bool frame = true)
        {
            var from = ScreenOf(places[finger]);
            places[finger] = at;
            input.MoveTouch(touchIds[finger], ScreenOf(at), ScreenOf(at) - from, queueEventOnly: true);
            if (frame)
                Frame();
        }

        /// <summary>The finger comes up where it is, and a frame.</summary>
        public void Up(int finger = 0)
        {
            input.EndTouch(touchIds[finger], ScreenOf(places[finger]), queueEventOnly: true);
            touchIds[finger] = 0;
            Frame();
        }

        /// <summary>The phone takes the touch away (a gesture of the system's), and a frame. (`frame` off: another one goes
        /// in the same one.) The old Input Manager, which no test can feed, says so on a phone: here UiButton.TouchesTaken.</summary>
        public void Cancel(int finger = 0, bool frame = true)
        {
            input.CancelTouch(touchIds[finger], ScreenOf(places[finger]), queueEventOnly: true);
            touchIds[finger] = 0;
            if (!frame)
                return;
            taken = true;
            Frame();
            taken = false;
        }

        /// <summary>A tap at `at`: down, `held` frames, up, and a frame more.</summary>
        public void Tap(Vector2 at, int held = 2)
        {
            Down(at);
            Frames(held);
            Up();
            Frame();
        }

        /// <summary>A tap in the middle of `e`, which lies on top there.</summary>
        public void TapOn(VisualElement e, int held = 2) => Tap(On(e), held);

        /// <summary>The middle of `e`, checked to be `e`'s (or a part of it).</summary>
        public static Vector2 On(VisualElement e)
        {
            var at = e.worldBound.center;
            var picked = e.panel.Pick(at);
            Assert.That(picked != null && (picked == e || e.Contains(picked)), Is.True,
                e.name + ": a finger at " + at + " is on it (" + (picked?.name ?? "nothing") + ")");
            return at;
        }

        /// <summary>The finger moves from where it is to `to` in `steps` frames.</summary>
        public void Slide(Vector2 to, int steps, int finger = 0)
        {
            var from = places[finger];
            for (int i = 1; i <= steps; i++)
                Move(Vector2.Lerp(from, to, i / (float)steps), finger);
        }

        // ------------------------------------------------------------------ the app goes away and comes back

        /// <summary>The app loses the focus with its fingers down: they are lifted meanwhile, and the UI is not told.</summary>
        public void LoseTheFocus()
        {
            focusChanged.Invoke(null, new object[] { false });
            for (int i = 0; i < touchIds.Length; i++)
            {
                if (touchIds[i] == 0)
                    continue;
                // the touch ends in the Input System, but the UI's provider has forgotten it
                input.EndTouch(touchIds[i], ScreenOf(places[i]), queueEventOnly: true);
                touchIds[i] = 0;
            }
            InputSystem.Update();
            provider.GetType().GetMethod("OnFocusChanged", ANY).Invoke(provider, new object[] { false });
        }

        public void GetTheFocus() => focusChanged.Invoke(null, new object[] { true });

        // ------------------------------------------------------------------ the phone's back

        /// <summary>The phone's back, where it comes to the app as a key: Unity hands it to the Input System as Escape, on a
        /// keyboard it makes for the first one, pressed and let go between two frames; and a frame.</summary>
        public void Back()
        {
            var keyboard = Keyboard.current ?? InputSystem.AddDevice<Keyboard>();
            input.Press(keyboard.escapeKey, queueEventOnly: true);
            input.Release(keyboard.escapeKey, queueEventOnly: true);
            Frame();
        }

        // ------------------------------------------------------------------ a mouse

        Mouse TheMouse => mouse ??= InputSystem.AddDevice<Mouse>();

        public void MouseTo(Vector2 at)
        {
            input.Move(TheMouse.position, ScreenOf(at), queueEventOnly: true);
            Frame();
        }

        public void MouseDown()
        {
            input.Press(TheMouse.leftButton, queueEventOnly: true);
            Frame();
        }

        public void MouseUp()
        {
            input.Release(TheMouse.leftButton, queueEventOnly: true);
            Frame();
        }
    }
}
