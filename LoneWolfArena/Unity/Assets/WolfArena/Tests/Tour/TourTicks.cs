// The qa lane (STEP 2): Godot's physics_frame for the tours (scripts/autotest.gd, pin f469903: `await
// get_tree().physics_frame`, which _run_sim and _run_aim await tick by tick). Godot emits it at the start of a physics
// tick, before the nodes' _physics_process and the physics step: a tour that resumes there sets what that tick reads
// (an aim, the stick's move, a bot's place) and reads what the last tick left. Unity's WaitForFixedUpdate resumes a
// coroutine after the tick's FixedUpdate and its physics step instead, with the frame's Update between it and the next
// tick: a HUD that writes the stick's move every frame (hud.gd _update_movement does, in _process; the port's HUD and
// its TempTouchDriver too) takes the tour's move back before the next tick reads it. TourTicks drives a tour's
// coroutine (TourDriver.Drive) so that a physics frame resumes it at the next tick's start: AutoTour calls
// TickStarted from a step at the start of Unity's FixedUpdate phase (AutoTour.Ticks.cs). Every other yield goes to
// Unity as before: a frame (null), the end of a frame, a scene's load. Engine-free: Unity compiles it into
// WolfArena.Tour.Tests, dotnet into Dotnet/WolfArena.Tour.Tests (TourTicksTests).
using System;
using System.Collections;
using System.Runtime.ExceptionServices;

namespace WolfArena.Tour.Tests
{
    public sealed class TourTicks
    {
        readonly IEnumerator drive;
        readonly Func<object, bool> isTick;
        object current;
        bool alive = true;
        bool started;
        ExceptionDispatchInfo failure;

        /// <summary>`drive`: the tour's coroutine (TourDriver.Drive()). `isTick`: whether a yield of it is a physics
        /// frame (AutoTour: a WaitForFixedUpdate, AutoTour.PhysicsFrame).</summary>
        public TourTicks(IEnumerator drive, Func<object, bool> isTick)
        {
            this.drive = drive ?? throw new ArgumentNullException(nameof(drive));
            this.isTick = isTick ?? throw new ArgumentNullException(nameof(isTick));
        }

        /// <summary>The tour waits for the next physics tick's start.</summary>
        public bool WaitingForTick { get; private set; }

        /// <summary>The tour's coroutine has ended (or failed).</summary>
        public bool Finished => !alive;

        /// <summary>
        /// A physics tick starts, before its scripts run: a tour waiting for it goes on, up to its next yield (another
        /// physics frame waits for the tick after this one, also within the same frame). Nothing otherwise.
        /// </summary>
        public void TickStarted()
        {
            if (!WaitingForTick || !alive)
                return;
            WaitingForTick = false;
            Advance();
        }

        /// <summary>
        /// The coroutine Unity runs (the harness yields it). While the tour waits for a tick it waits frame by frame
        /// (the ticks' starts move it on); a frame's wait the tour reached at a tick's start ends with that frame (its
        /// Update has run, as Godot's process_frame comes after the frame's ticks); any other yield is Unity's.
        /// </summary>
        public IEnumerator Run()
        {
            if (started)
                throw new InvalidOperationException("TourTicks runs once");
            started = true;
            Advance();
            while (alive)
            {
                if (WaitingForTick)
                {
                    yield return null;
                    if (!WaitingForTick && alive && current == null)
                        Advance();
                    continue;
                }
                yield return current;
                Advance();
            }
            failure?.Throw();
        }

        void Advance()
        {
            try
            {
                alive = drive.MoveNext();
            }
            catch (Exception e)
            {
                // (TourDriver keeps a tour's own exceptions in; this is the driver's own failure)
                alive = false;
                failure = ExceptionDispatchInfo.Capture(e);
            }
            current = alive ? drive.Current : null;
            WaitingForTick = alive && isTick(current);
        }
    }
}
