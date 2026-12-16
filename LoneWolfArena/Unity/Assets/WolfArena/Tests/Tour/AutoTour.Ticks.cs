// The qa lane (STEP 2): the tours' coroutines under TourTicks (Godot's physics_frame, TourTicks.cs): a step at the
// start of Unity's FixedUpdate phase, before the tick's FixedUpdate scripts (the arena's and the fighters' ticks) and
// its physics step, moves a tour that awaits a physics frame on. One tour runs at a time; the step does nothing
// without one. The step stays in the player loop once in (as the game's InputPhase does).
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.PlayerLoop;

namespace WolfArena.Tour.Tests
{
    public sealed partial class AutoTour
    {
        /// <summary>A tour's coroutine (TourDriver.Drive) with Godot's physics_frame: a WaitForFixedUpdate it yields
        /// (PhysicsFrame) resumes it at the next tick's start.</summary>
        static IEnumerator DriveTicks(TourDriver driver)
        {
            var ticks = new TourTicks(driver.Drive(), y => y is WaitForFixedUpdate);
            TickStart.Install();
            TickStart.Tour = ticks;
            try
            {
                yield return ticks.Run();
            }
            finally
            {
                if (ReferenceEquals(TickStart.Tour, ticks))
                    TickStart.Tour = null;
            }
        }

        /// <summary>The step at the start of each physics tick (Unity's FixedUpdate phase runs once a tick).</summary>
        static class TickStart
        {
            /// <summary>The tour that runs now (null: none; Close lets go of a run cut short).</summary>
            public static TourTicks Tour;

            /// <summary>The step's type in the player loop.</summary>
            public struct Step
            {
            }

            static void Run()
            {
                TourTicks t = Tour;
                if (t != null)
                    t.TickStarted();
            }

            static bool Find(PlayerLoopSystem loop)
            {
                PlayerLoopSystem[] phases = loop.subSystemList;
                for (int i = 0; phases != null && i < phases.Length; i++)
                {
                    PlayerLoopSystem[] steps = phases[i].subSystemList;
                    for (int j = 0; steps != null && j < steps.Length; j++)
                        if (steps[j].type == typeof(Step))
                            return true;
                }
                return false;
            }

            /// <summary>Into the FixedUpdate phase as its first step, once.</summary>
            public static void Install()
            {
                PlayerLoopSystem loop = PlayerLoop.GetCurrentPlayerLoop();
                if (Find(loop))
                    return;
                PlayerLoopSystem[] phases = loop.subSystemList;
                for (int i = 0; phases != null && i < phases.Length; i++)
                {
                    if (phases[i].type != typeof(FixedUpdate))
                        continue;
                    PlayerLoopSystem[] steps = phases[i].subSystemList ?? Array.Empty<PlayerLoopSystem>();
                    var list = new PlayerLoopSystem[steps.Length + 1];
                    list[0] = new PlayerLoopSystem { type = typeof(Step), updateDelegate = Run };
                    Array.Copy(steps, 0, list, 1, steps.Length);
                    phases[i].subSystemList = list;
                    loop.subSystemList = phases;
                    PlayerLoop.SetPlayerLoop(loop);
                    return;
                }
                throw new InvalidOperationException("WolfArena: the player loop has no FixedUpdate phase for the tours' physics frames");
            }
        }
    }
}
