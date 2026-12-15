// EditMode tests of the TouchRouter (hud lane) with scripted fingers (ScriptedTouchSource): hud.gd's per-finger
// ownership (scripts/hud.gd at pin 19eeff1: _input, _on_down / _on_drag / _on_up, the touch table _touches and
// release_all), in Godot's canvas; and the UnityEngine.Input source. The handler "hud" below is hud.gd's _on_down in
// small: FIRE's round button, the dynamic stick's zone (the left 40 % below 0.34 of the height), else the look area;
// "net" is a layer asked first that takes only its own button (HudNet's _input).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace WolfArena.UI.Tests
{
    public class TouchRouterTests
    {
        static readonly Vector2 FireCenter = new Vector2(1100f, 520f);
        const float FireRadius = 70f;
        static readonly Vector2 NetButton = new Vector2(640f, 60f);
        static readonly Vector2 Gear = new Vector2(1230f, 40f);

        /// hud.gd's _on_down in small, logging every call it gets.
        sealed class Hud : ITouchHandler
        {
            readonly string name;
            readonly List<string> log;
            public Vector2 Size = new Vector2(1280f, 720f);
            public bool Accepts = true;              // false: hud.gd's _input returns at once (the editor, no player)
            public TouchRouter ReleasesAllOnGear;     // hud.gd's SETTINGS: release_all() inside _on_down
            public bool RenamesOnDrag;                // writes into the claim on each drag
            public Action OnDown;                     // runs after each down is logged (the finger is taken)
            public Action OnUp;                       // runs after each lift is logged

            public Hud(string name, List<string> log)
            {
                this.name = name;
                this.log = log;
            }

            public bool TouchDown(int index, Vector2 position, ref TouchClaim claim)
            {
                if (!Accepts)
                    return false;
                if (ReleasesAllOnGear != null && (position - Gear).magnitude <= 40f)
                {
                    claim.Kind = "ui";
                    claim.Id = "settings";
                    ReleasesAllOnGear.Release(this);
                }
                else if ((position - FireCenter).magnitude <= FireRadius)
                {
                    claim.Kind = "fire";
                    claim.Id = "fire_r";
                }
                else if (position.x < Size.x * 0.4f && position.y > Size.y * 0.34f)
                {
                    claim.Kind = "joy";
                    claim.Id = "joystick";
                }
                else
                {
                    claim.Kind = "look";
                }
                log.Add(name + " down " + Num(index) + " " + V(position) + " " + claim.Kind);
                OnDown?.Invoke();
                return true;
            }

            public void TouchDrag(int index, Vector2 position, Vector2 relative, ref TouchClaim claim)
            {
                log.Add(name + " drag " + Num(index) + " " + V(position) + " " + V(relative) + " " + claim.Kind);
                if (RenamesOnDrag)
                    claim.Id = "dragged";
            }

            public void TouchUp(int index, bool canceled, TouchClaim claim)
            {
                log.Add(name + " up " + Num(index) + " " + claim.Kind + (canceled ? " canceled" : ""));
                OnUp?.Invoke();
            }
        }

        /// HudNet's _input in small: takes a finger only on its own button.
        sealed class Net : ITouchHandler
        {
            readonly List<string> log;
            public bool Throws;

            public Net(List<string> log)
            {
                this.log = log;
            }

            public bool TouchDown(int index, Vector2 position, ref TouchClaim claim)
            {
                if (Throws)
                    throw new InvalidOperationException("net is broken");
                if ((position - NetButton).magnitude > 50f)
                    return false;
                claim.Kind = "ui";
                claim.Id = "talk";
                log.Add("net down " + Num(index) + " " + V(position));
                return true;
            }

            public void TouchDrag(int index, Vector2 position, Vector2 relative, ref TouchClaim claim)
            {
                log.Add("net drag " + Num(index) + " " + V(position));
            }

            public void TouchUp(int index, bool canceled, TouchClaim claim)
            {
                log.Add("net up " + Num(index) + (canceled ? " canceled" : ""));
            }
        }

        /// Takes every finger and counts, logging nothing (the allocation test).
        sealed class Counter : ITouchHandler
        {
            public int Downs, Drags, Ups;
            public Vector2 Moved;

            public bool TouchDown(int index, Vector2 position, ref TouchClaim claim)
            {
                Downs++;
                claim.Kind = "look";
                return true;
            }

            public void TouchDrag(int index, Vector2 position, Vector2 relative, ref TouchClaim claim)
            {
                Drags++;
                Moved += relative;
            }

            public void TouchUp(int index, bool canceled, TouchClaim claim)
            {
                Ups++;
            }
        }

        List<string> log;
        ScriptedTouchSource source;
        TouchRouter router;
        Hud hud;
        CanvasSpace space;

        [SetUp]
        public void Make()
        {
            log = new List<string>();
            source = new ScriptedTouchSource();
            router = new TouchRouter(source);
            hud = new Hud("hud", log);
            router.Add(hud);
            space = new CanvasSpace(1f, 720f);
        }

        [TearDown]
        public void Free()
        {
            router.Dispose();
        }

        static string Num(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);
        static string V(Vector2 v) => "(" + Num(v.x) + ", " + Num(v.y) + ")";

        /// The screen pixel at a canvas point.
        Vector2 At(float x, float y) => space.ToScreen(new Vector2(x, y));

        void Frame() => router.Update(space);

        void Expect(params string[] lines)
        {
            Assert.That(log, Is.EqualTo(lines), "events:\n  " + string.Join("\n  ", log));
            log.Clear();
        }

        [Test]
        public void AFingerOwnsTheControlItWentDownOnUntilItLifts()
        {
            source.Down(0, At(200f, 500f));          // the stick's zone
            Frame();
            source.Move(0, At(700f, 300f));          // on through the look area ...
            Frame();
            source.Move(0, At(1100f, 520f));         // ... and over FIRE: still the stick's
            Frame();
            source.Up(0);
            Frame();
            Expect("hud down 0 (200, 500) joy",
                "hud drag 0 (700, 300) (500, -200) joy",
                "hud drag 0 (1100, 520) (400, 220) joy",
                "hud up 0 joy");
            source.Down(1, At(1100f, 520f));         // FIRE, for a finger that goes down on it
            Frame();
            source.Move(1, At(300f, 600f));          // dragged into the stick's zone: still FIRE
            Frame();
            Expect("hud down 1 (1100, 520) fire", "hud drag 1 (300, 600) (-800, 80) fire");
            Assert.That(router.TryGetClaim(1, out var fire), Is.True);
            Assert.That(fire.Kind, Is.EqualTo("fire"));
            Assert.That(fire.Id, Is.EqualTo("fire_r"));
            Assert.That(fire.Start, Is.EqualTo(new Vector2(1100f, 520f)), "where it went down (hud.gd's \"start\")");
            Assert.That(fire.Position, Is.EqualTo(new Vector2(300f, 600f)), "where it is (hud.gd's \"pos\")");
            Assert.That(fire.Owner, Is.SameAs(hud));
            Assert.That(router.TryGetClaim(0, out _), Is.False, "a lifted finger is out of the table");
        }

        [Test]
        public void MoveLookAndFireAtTheSameTime()
        {
            source.Down(0, At(200f, 500f));          // the stick
            source.Down(1, At(800f, 200f));          // the look area
            source.Down(2, At(1100f, 520f));         // FIRE
            Frame();
            source.Move(0, At(230f, 480f));
            source.Move(1, At(790f, 215f));
            source.Move(2, At(1110f, 500f));
            Frame();
            source.Move(0, At(260f, 470f));          // FIRE holds still this frame
            source.Move(1, At(760f, 230f));
            Frame();
            source.Up(1);                            // the look finger lifts; the others go on
            source.Move(2, At(1050f, 500f));
            Frame();
            source.Move(0, At(250f, 400f));
            Frame();
            Expect("hud down 0 (200, 500) joy", "hud down 1 (800, 200) look", "hud down 2 (1100, 520) fire",
                "hud drag 0 (230, 480) (30, -20) joy", "hud drag 1 (790, 215) (-10, 15) look",
                "hud drag 2 (1110, 500) (10, -20) fire",
                "hud drag 0 (260, 470) (30, -10) joy", "hud drag 1 (760, 230) (-30, 15) look",
                "hud up 1 look", "hud drag 2 (1050, 500) (-60, 0) fire",
                "hud drag 0 (250, 400) (-10, -70) joy");
            Assert.That(router.ClaimCount, Is.EqualTo(2));
            Assert.That(router.FingerCount, Is.EqualTo(2));
            Assert.That(router.ClaimAt(0).Index, Is.EqualTo(0), "the claims in the order the fingers went down");
            Assert.That(router.ClaimAt(0).Kind, Is.EqualTo("joy"));
            Assert.That(router.ClaimAt(1).Index, Is.EqualTo(2));
            Assert.That(router.ClaimAt(1).Kind, Is.EqualTo("fire"));
            Assert.Throws<ArgumentOutOfRangeException>(() => router.ClaimAt(2));
        }

        [Test]
        public void PositionsAndMovesAreInGodotsCanvas()
        {
            // A 2400 x 1080 phone: project.godot's canvas_items stretch with aspect expand over 1280 x 720 makes one
            // canvas unit 1.5 px, a 1600 x 720 canvas, y down from the top.
            space = CanvasSpace.OfScreen(2400f, 1080f);
            Assert.That(space.Scale, Is.EqualTo(1.5f));
            Assert.That(space.ToCanvas(new Vector2(2400f, 0f)), Is.EqualTo(new Vector2(1600f, 720f)), "the bottom right corner");
            source.Down(0, new Vector2(300f, 1080f - 750f));
            Frame();
            source.Move(0, new Vector2(330f, 1080f - 735f));   // 30 px right, 15 px up
            Frame();
            Expect("hud down 0 (200, 500) joy", "hud drag 0 (220, 490) (20, -10) joy");
            // A 4:3 tablet keeps the width: 2560 x 1920 -> 2 px, a 1280 x 960 canvas.
            var tall = CanvasSpace.OfScreen(2560f, 1920f);
            Assert.That(tall.Scale, Is.EqualTo(2f));
            Assert.That(tall.ToCanvas(new Vector2(2560f, 0f)), Is.EqualTo(new Vector2(1280f, 960f)));
            Assert.That(tall.ToScreen(new Vector2(1280f, 960f)), Is.EqualTo(new Vector2(2560f, 0f)));
            // No screen (batch mode): 1 to 1. A scale of 0 is refused.
            Assert.That(CanvasSpace.OfScreen(0f, 0f).Scale, Is.EqualTo(1f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new CanvasSpace(0f, 720f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new CanvasSpace(float.NaN, 720f));
        }

        [Test]
        public void ADragOnlyWhenTheFingerMoved()
        {
            source.Down(0, At(800f, 300f));
            Frame();
            Frame();                                 // held still: Stationary
            Frame();
            source.Move(0, At(800f, 300f));          // Moved, to where it was
            Frame();
            source.Move(0, At(801f, 300f));
            Frame();
            Expect("hud down 0 (800, 300) look", "hud drag 0 (801, 300) (1, 0) look");
        }

        [Test]
        public void CanceledAndLostFingersLiftAsCanceled()
        {
            source.Down(0, At(200f, 500f));
            source.Down(1, At(800f, 300f));
            source.Down(2, At(1100f, 520f));
            Frame();
            source.Up(0);
            source.Cancel(1);                         // the notification shade
            Frame();
            source.Lose(2);                           // the app lost the focus: no lift at all
            Frame();
            Expect("hud down 0 (200, 500) joy", "hud down 1 (800, 300) look", "hud down 2 (1100, 520) fire",
                "hud up 0 joy", "hud up 1 look canceled", "hud up 2 fire canceled");
            Assert.That(router.ClaimCount, Is.EqualTo(0));
            Assert.That(router.FingerCount, Is.EqualTo(0));
        }

        [Test]
        public void AFingerDownBeforeTheRouterIsLeftAloneUntilItLifts()
        {
            // Two fingers held through a scene change: the source had them before this router's first poll.
            var before = new List<FingerSample>();
            source.Down(3, At(800f, 300f));
            source.Down(4, At(1100f, 520f));
            source.Poll(before);
            source.Up(4);                             // ... one lifts as the router starts
            Frame();
            source.Move(3, At(850f, 300f));
            Frame();
            source.Up(3);
            Frame();
            Expect();
            source.Down(3, At(800f, 300f));           // a new touch on that finger is the router's
            Frame();
            Expect("hud down 3 (800, 300) look");
        }

        [Test]
        public void ATapBetweenTwoPollsStillGoesDownAndUp()
        {
            Frame();
            source.Down(5, At(1100f, 520f));
            source.Up(5);                             // reported Ended only
            Frame();
            Expect("hud down 5 (1100, 520) fire", "hud up 5 fire");
            Assert.That(router.ClaimCount, Is.EqualTo(0));
        }

        [Test]
        public void ANewTouchOnAFingerStillHeldLiftsItFirst()
        {
            source.Down(0, At(800f, 300f));
            Frame();
            source.Down(0, At(200f, 500f));           // the source lost the lift
            Frame();
            Expect("hud down 0 (800, 300) look", "hud up 0 look canceled", "hud down 0 (200, 500) joy");
        }

        [Test]
        public void TheFirstHandlerThatTakesAFingerOwnsIt()
        {
            var net = new Net(log);
            router.AddFirst(net);                     // HudNet's _input runs before the HUD's
            source.Down(0, At(640f, 60f));            // net's button
            source.Down(1, At(800f, 300f));           // elsewhere: net leaves it to the HUD
            Frame();
            source.Move(0, At(800f, 200f));           // net's finger in the look area: still net's
            source.Move(1, At(810f, 300f));
            Frame();
            source.Up(0);
            source.Up(1);
            Frame();
            Expect("net down 0 (640, 60)", "hud down 1 (800, 300) look",
                "net drag 0 (800, 200)", "hud drag 1 (810, 300) (10, 0) look",
                "net up 0", "hud up 1 look");
            // A finger nobody takes (the HUD in the editor): its drags and its lift go nowhere.
            hud.Accepts = false;
            source.Down(2, At(800f, 300f));
            Frame();
            hud.Accepts = true;
            source.Move(2, At(820f, 300f));
            Frame();
            source.Up(2);
            Frame();
            Expect();
            Assert.That(router.FingerCount, Is.EqualTo(0));
        }

        [Test]
        public void ReleaseForgetsAnOwnersFingersLikeReleaseAll()
        {
            var net = new Net(log);
            router.AddFirst(net);
            source.Down(0, At(640f, 60f));
            source.Down(1, At(200f, 500f));
            source.Down(2, At(800f, 300f));
            Frame();
            Expect("net down 0 (640, 60)", "hud down 1 (200, 500) joy", "hud down 2 (800, 300) look");
            router.Release(hud);                      // hud.gd release_all: _touches.clear(), no _on_up
            Assert.That(router.ClaimCount, Is.EqualTo(1));
            Assert.That(router.ClaimAt(0).Owner, Is.SameAs(net), "the other handler keeps its finger");
            Assert.That(router.FingerCount, Is.EqualTo(3), "the fingers are still on the screen");
            source.Move(0, At(650f, 60f));
            source.Move(1, At(210f, 500f));
            source.Move(2, At(810f, 300f));
            Frame();
            source.Up(1);
            source.Up(2);
            Frame();
            Expect("net drag 0 (650, 60)");
            source.Down(1, At(200f, 500f));           // down again: the HUD's again
            Frame();
            Expect("hud down 1 (200, 500) joy");
        }

        [Test]
        public void AReleaseWhileTakingAFingerKeepsThatFingerOut()
        {
            // hud.gd's SETTINGS button: _press puts the finger in _touches, then release_all() clears it with the rest.
            hud.ReleasesAllOnGear = router;
            source.Down(0, At(200f, 500f));
            Frame();
            source.Down(1, At(1230f, 40f));
            Frame();
            source.Move(0, At(220f, 500f));
            source.Move(1, At(1200f, 60f));
            Frame();
            source.Up(0);
            source.Up(1);
            Frame();
            Expect("hud down 0 (200, 500) joy", "hud down 1 (1230, 40) ui");
            Assert.That(router.ClaimCount, Is.EqualTo(0));
        }

        [Test]
        public void WhatTheOwnerWritesInTheClaimStays()
        {
            hud.RenamesOnDrag = true;
            source.Down(0, At(1100f, 520f));
            Frame();
            source.Move(0, At(1090f, 500f));
            Frame();
            Assert.That(router.TryGetClaim(0, out var claim), Is.True);
            Assert.That(claim.Id, Is.EqualTo("dragged"));
            Assert.That(claim.Kind, Is.EqualTo("fire"));
            Assert.That(claim.Index, Is.EqualTo(0));
            Assert.That(claim.Start, Is.EqualTo(new Vector2(1100f, 520f)));
            Assert.That(claim.Position, Is.EqualTo(new Vector2(1090f, 500f)));
        }

        [Test]
        public void ANewSourceLiftsTheOldOnesFingers()
        {
            source.Down(0, At(200f, 500f));
            Frame();
            var next = new ScriptedTouchSource();
            var before = new List<FingerSample>();
            next.Down(7, At(800f, 300f));             // held on the new source already
            next.Poll(before);
            router.SetSource(next);
            Expect("hud down 0 (200, 500) joy", "hud up 0 joy canceled");
            Assert.That(source.Disposed, Is.True, "the old source is let go");
            Assert.That(router.Source, Is.SameAs(next));
            Frame();
            next.Move(7, At(820f, 300f));
            Frame();
            next.Up(7);
            Frame();
            next.Down(8, At(800f, 300f));
            Frame();
            Expect("hud down 8 (800, 300) look");
        }

        [Test]
        public void ASourceSetWhileALostFingerLiftsStartsFresh()
        {
            // The HUD changes the source in its lift of a finger the old source lost (the app lost the focus): the new
            // source's first poll is still a first poll, so a finger it had before the change stays out even when it
            // lifts there (not a tap on FIRE).
            var next = new ScriptedTouchSource();
            next.Down(9, At(1100f, 520f));
            next.Poll(new List<FingerSample>());
            source.Down(0, At(800f, 300f));
            source.Down(1, At(200f, 500f));
            Frame();
            hud.OnUp = () => router.SetSource(next);  // (finger 1's canceled lift asks again: the same source)
            source.Lose(0);
            source.Lose(1);
            Frame();
            hud.OnUp = null;
            Assert.That(router.Source, Is.SameAs(next));
            Assert.That(next.Disposed, Is.False, "the new source stays");
            Assert.That(source.Disposed, Is.True, "the old one is let go");
            next.Up(9);
            Frame();
            Expect("hud down 0 (800, 300) look", "hud down 1 (200, 500) joy",
                "hud up 0 look canceled", "hud up 1 joy canceled");
            Assert.That(router.ClaimCount, Is.EqualTo(0));
            Assert.That(router.FingerCount, Is.EqualTo(0));
            next.Down(9, At(1100f, 520f));            // a new touch there is the router's
            Frame();
            Expect("hud down 9 (1100, 520) fire");
        }

        [Test]
        public void ASourceSetWhileTakingAFingerKeepsNoClaim()
        {
            // The HUD changes the source while it takes a finger: every held finger lifts as canceled, and the finger it
            // took is the old source's, so no claim of it is left behind (a FIRE nobody would ever lift).
            var next = new ScriptedTouchSource();
            source.Down(0, At(200f, 500f));
            Frame();
            hud.OnDown = () => router.SetSource(next);
            source.Down(1, At(1100f, 520f));
            Frame();
            hud.OnDown = null;
            Expect("hud down 0 (200, 500) joy", "hud down 1 (1100, 520) fire", "hud up 0 joy canceled");
            Assert.That(router.ClaimCount, Is.EqualTo(0));
            Assert.That(router.FingerCount, Is.EqualTo(0));
            Assert.That(router.Source, Is.SameAs(next));
            Assert.That(next.Disposed, Is.False);
            Assert.That(source.Disposed, Is.True);
            next.Down(1, At(1100f, 520f));
            Frame();
            next.Up(1);
            Frame();
            Expect("hud down 1 (1100, 520) fire", "hud up 1 fire");
        }

        [Test]
        public void ARemovedHandlerIsAskedNoMore()
        {
            var net = new Net(log);
            router.AddFirst(net);
            source.Down(0, At(640f, 60f));
            source.Down(1, At(800f, 300f));
            Frame();
            router.Remove(net);
            source.Move(0, At(650f, 60f));
            source.Up(1);
            Frame();
            source.Up(0);
            Frame();
            source.Down(2, At(640f, 60f));            // net's button: the HUD's look area now
            Frame();
            Expect("net down 0 (640, 60)", "hud down 1 (800, 300) look", "hud up 1 look", "hud down 2 (640, 60) look");
        }

        [Test]
        public void AHandlerThatThrowsLosesOnlyThatCall()
        {
            var net = new Net(log) { Throws = true };
            router.AddFirst(net);
            LogAssert.Expect(LogType.Exception, new Regex("net is broken"));
            source.Down(0, At(640f, 60f));
            Frame();
            source.Up(0);
            Frame();
            Expect("hud down 0 (640, 60) look", "hud up 0 look");
        }

        [Test]
        public void AFrameAllocatesNothing()
        {
            var counter = new Counter();
            router.Remove(hud);
            router.Add(counter);
            source.Down(0, At(200f, 500f));
            source.Down(1, At(800f, 300f));
            source.Down(2, At(1100f, 520f));
            Frame();
            for (int i = 0; i < 4; i++)
            {
                source.Move(0, At(200f + i, 500f));
                source.Move(1, At(800f, 300f + i));
                source.Move(2, At(1100f - i, 520f));
                Frame();
            }
            Assert.That(counter.Drags, Is.EqualTo(3 * 3), "each finger, each frame it moved (the first moves went nowhere)");
            int step = 10;
            TestDelegate frame = () =>
            {
                step++;
                source.Move(0, At(200f + step, 500f));
                source.Move(1, At(800f, 300f + step));
                source.Move(2, At(1100f - step, 520f));
                Frame();
            };
            // While other threads allocate (in the whole suite, for one: the workers LoginTests' profile leaves making
            // RSA keys), Unity's GC.Alloc recorder, though it counts this thread only, now and then counts an allocation
            // this thread did not make: with a thread allocating, an empty delegate showed one in up to 142 of 300
            // windows. So a frame that shows one is measured again, up to 10 frames: a frame that allocates every time
            // fails, but one that allocates only now and then (a list that grows, work every few frames) may pass. Once
            // LoginTests wait for those workers (cloud.gd waits for its key job when it goes, NOTIFICATION_PREDELETE, and
            // device_restore.gd end_jobs: not ported yet), one frame is measured again.
            var none = ((NUnit.Framework.Constraints.IResolveConstraint)Is.Not.AllocatingGCMemory()).Resolve();
            bool clean = false;
            for (int i = 0; i < 9 && !clean; i++)
                clean = none.ApplyTo(frame).IsSuccess;
            if (!clean)
                Assert.That(frame, Is.Not.AllocatingGCMemory(), "the tenth frame, after 9 that allocated");
            Assert.That(counter.Downs, Is.EqualTo(3));
            Assert.That(counter.Drags, Is.EqualTo(3 * 3 + 3 * (step - 10)));
            Assert.That(counter.Ups, Is.EqualTo(0));
        }

        [Test]
        public void InputTouchSourceReadsUnityEngineInput()
        {
            var touch = new Touch { fingerId = 2, phase = TouchPhase.Moved, position = new Vector2(10.5f, 20.25f) };
            Assert.That(InputTouchSource.Sample(touch), Is.EqualTo(new FingerSample(2, FingerPhase.Moved, new Vector2(10.5f, 20.25f))));
            Assert.That(InputTouchSource.PhaseOf(TouchPhase.Began), Is.EqualTo(FingerPhase.Began));
            Assert.That(InputTouchSource.PhaseOf(TouchPhase.Moved), Is.EqualTo(FingerPhase.Moved));
            Assert.That(InputTouchSource.PhaseOf(TouchPhase.Stationary), Is.EqualTo(FingerPhase.Stationary));
            Assert.That(InputTouchSource.PhaseOf(TouchPhase.Ended), Is.EqualTo(FingerPhase.Ended));
            Assert.That(InputTouchSource.PhaseOf(TouchPhase.Canceled), Is.EqualTo(FingerPhase.Canceled));
            // The Editor has no touchscreen: a poll adds what Input has, nothing.
            var into = new List<FingerSample>();
            using (var input = new InputTouchSource())
                input.Poll(into);
            Assert.That(into.Count, Is.EqualTo(Input.touchCount));
        }
    }
}
