// The qa lane (STEP 2): the unit tests of TourTicks, Godot's physics_frame for the tours: a physics frame resumes the
// tour at the next tick's start (before the tick's scripts, so what it sets is what that tick reads, whatever the
// frame's Update wrote since), a frame's wait reached there ends with that frame, every other yield is Unity's.
// Unity's frames are played here by FrameLoop: each frame its ticks (a tick's start, then its scripts), then Update,
// then the coroutines that wait for a frame, then the end of the frame. Engine-free: dotnet runs them
// (Dotnet/WolfArena.Tour.Tests), Unity too (WolfArena.Tour.Tests).
using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;

namespace WolfArena.Tour.Tests
{
    public class TourTicksTests
    {
        static readonly object Tick = new object();
        static readonly object EndOfFrame = new object();

        /// <summary>Unity's frames for a coroutine Unity runs (the harness's TourTicks.Run()).</summary>
        sealed class FrameLoop
        {
            readonly TourTicks ticks;
            readonly IEnumerator outer;
            object waitingOn;
            public bool Done;
            public string Where = "start";
            public int Frame;

            /// <summary>Called in each tick after its start (the tick's scripts: the fighters' FixedUpdate).</summary>
            public Action TickScripts = () => { };

            /// <summary>Called in each frame's Update.</summary>
            public Action Update = () => { };

            public FrameLoop(TourTicks ticks)
            {
                this.ticks = ticks;
                outer = ticks.Run();
                Step();                              // StartCoroutine: up to the first yield
            }

            void Step()
            {
                if (outer.MoveNext())
                    waitingOn = outer.Current;
                else
                    Done = true;
            }

            public void RunFrame(int tickCount)
            {
                Frame += 1;
                for (int i = 1; i <= tickCount; i++)
                {
                    Where = "frame " + Frame + " tick " + i;
                    ticks.TickStarted();
                    TickScripts();
                }
                Where = "frame " + Frame + " update";
                Update();
                if (!Done && waitingOn == null)
                    Step();
                Where = "frame " + Frame + " end";
                if (!Done && ReferenceEquals(waitingOn, EndOfFrame))
                    Step();
            }
        }

        static TourTicks Ticks(IEnumerator tour) =>
            new TourTicks(new TourDriver(tour, _ => { }).Drive(), y => ReferenceEquals(y, Tick));

        [Test]
        public void APhysicsFrameResumesAtTheNextTicksStartAndAFrameEndsWithItsUpdate()
        {
            var log = new List<string>();
            FrameLoop loop = null;
            IEnumerator Tour()
            {
                log.Add("start at " + loop?.Where);
                yield return Tick;
                log.Add("tick 1 at " + loop.Where);
                yield return Tick;
                log.Add("tick 2 at " + loop.Where);
                yield return null;
                log.Add("frame at " + loop.Where);
                yield return EndOfFrame;
                log.Add("drawn at " + loop.Where);
            }
            loop = new FrameLoop(Ticks(Tour()));
            loop.RunFrame(2);
            Assert.That(log, Is.EqualTo(new[]
            {
                "start at ", "tick 1 at frame 1 tick 1", "tick 2 at frame 1 tick 2", "frame at frame 1 update",
                "drawn at frame 1 end",
            }));
            Assert.That(loop.Done, Is.True);
        }

        [Test]
        public void WhatTheTourSetsAtATicksStartIsWhatTheTickReadsWhateverTheFramesUpdateWrote()
        {
            // hud.gd _update_movement: the stick's move, zero, every frame; the tour sets its own each tick.
            double move = 0.0;
            var read = new List<double>();
            IEnumerator Tour()
            {
                for (int i = 0; i < 6; i++)
                {
                    yield return Tick;
                    move = 1.0;
                }
            }
            var loop = new FrameLoop(Ticks(Tour())) { TickScripts = () => read.Add(move), Update = () => move = 0.0 };
            for (int f = 0; f < 3; f++)
                loop.RunFrame(f == 1 ? 3 : 1);
            Assert.That(read, Is.EqualTo(new[] { 1.0, 1.0, 1.0, 1.0, 1.0 }));
        }

        [Test]
        public void FramesWithoutATickKeepTheTourWaiting()
        {
            var log = new List<string>();
            FrameLoop loop = null;
            IEnumerator Tour()
            {
                yield return Tick;
                log.Add("tick at " + loop.Where);
            }
            loop = new FrameLoop(Ticks(Tour()));
            loop.RunFrame(0);
            loop.RunFrame(0);
            Assert.That(log, Is.Empty);
            loop.RunFrame(1);
            Assert.That(log, Is.EqualTo(new[] { "tick at frame 3 tick 1" }));
            loop.RunFrame(0);
            Assert.That(loop.Done, Is.True);
        }

        [Test]
        public void TheOtherWaitsAreUnitysAsBefore()
        {
            var log = new List<string>();
            FrameLoop loop = null;
            IEnumerator Wait(int frames)
            {
                for (int i = 0; i < frames; i++)
                    yield return null;
            }
            IEnumerator Tour()
            {
                yield return Wait(2);                // an awaited helper: TourDriver runs it
                log.Add("waited at " + loop.Where);
                yield return EndOfFrame;
                log.Add("drawn at " + loop.Where);
                yield return Tick;
                log.Add("tick at " + loop.Where);
            }
            loop = new FrameLoop(Ticks(Tour()));
            for (int f = 0; f < 4; f++)
                loop.RunFrame(1);
            Assert.That(log, Is.EqualTo(new[] { "waited at frame 2 update", "drawn at frame 2 end", "tick at frame 3 tick 1" }));
        }

        [Test]
        public void ATourThatEndsAtATicksStartEndsTheRun()
        {
            var ticks = Ticks(TourOfTicks(1));
            var loop = new FrameLoop(ticks);
            Assert.That(ticks.WaitingForTick, Is.True);
            loop.RunFrame(1);
            Assert.That(ticks.Finished, Is.True);
            Assert.That(ticks.WaitingForTick, Is.False);
            Assert.That(loop.Done, Is.True, "the coroutine ends at its next wake");
            ticks.TickStarted();                     // (nothing: the tour is over)
        }

        static IEnumerator TourOfTicks(int n)
        {
            for (int i = 0; i < n; i++)
                yield return Tick;
        }

        sealed class Throwing : IEnumerator
        {
            int calls;
            public object Current => Tick;
            public bool MoveNext()
            {
                calls += 1;
                if (calls > 1)
                    throw new InvalidOperationException("the driver broke");
                return true;
            }
            public void Reset()
            {
            }
        }

        [Test]
        public void TheDriversOwnFailureComesOutOfTheRun()
        {
            var ticks = new TourTicks(new Throwing(), y => ReferenceEquals(y, Tick));
            IEnumerator run = ticks.Run();
            Assert.That(run.MoveNext(), Is.True);
            Assert.DoesNotThrow(() => ticks.TickStarted(), "never into the player loop");
            Assert.That(ticks.Finished, Is.True);
            var e = Assert.Throws<InvalidOperationException>(() => run.MoveNext());
            Assert.That(e.Message, Is.EqualTo("the driver broke"));
        }

        [Test]
        public void ATourTicksRunsOnce()
        {
            var ticks = Ticks(TourOfTicks(1));
            ticks.Run().MoveNext();
            Assert.Throws<InvalidOperationException>(() => ticks.Run().MoveNext());
            Assert.Throws<ArgumentNullException>(() => new TourTicks(null, y => true));
            Assert.Throws<ArgumentNullException>(() => new TourTicks(TourOfTicks(1), null));
        }
    }
}
