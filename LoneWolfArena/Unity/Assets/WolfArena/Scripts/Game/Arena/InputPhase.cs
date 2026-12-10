using System;
using UnityEngine.LowLevel;
using UnityEngine.PlayerLoop;

namespace WolfArena.Game
{
    /// <summary>
    /// The frame's input phase: a step of Unity's player loop in EarlyUpdate right after the input manager has read the
    /// frame's touches, mouse and keys (EarlyUpdate.UpdateInputManager), so before the frame's physics steps
    /// (FixedUpdate). Godot hands a frame's input events to _input before the frame's physics tick, then runs _process:
    /// a look drag turns the aim the tick moves the body along and the spring arm sweeps along (player.gd
    /// _sync_aim_rig), and a JUMP or CROUCH pressed this frame acts at this frame's tick. A MonoBehaviour's Update runs
    /// after the frame's FixedUpdate steps: what it hands over reaches the movement a tick late and turns the camera
    /// after the spring arm's sweep. The TempTouchDriver hands the player its touches here, as the HUD should when it
    /// binds the player. The handlers run in the order they were added; running them allocates nothing. The step goes
    /// into the player loop with the first handler added.
    /// </summary>
    public static class InputPhase
    {
        static Action handlers;

        /// <summary>The step's type in the player loop (PlayerLoopSystem.type).</summary>
        public struct Step
        {
        }

        /// <summary>Whether the step stands in the current player loop.</summary>
        public static bool Installed => Find(PlayerLoop.GetCurrentPlayerLoop(), out _, out _);

        /// <summary>`handler` runs in every frame's input phase from now on (the step goes into the player loop first).</summary>
        public static void Add(Action handler)
        {
            if (handler == null)
                throw new ArgumentNullException(nameof(handler));
            Install();
            handlers += handler;
        }

        /// <summary>`handler` no longer runs (nothing when it was not added).</summary>
        public static void Remove(Action handler)
        {
            if (handler != null)
                handlers -= handler;
        }

        /// <summary>
        /// Where the step stands in `loop`: the index of its phase (EarlyUpdate) and its own index in that phase's steps.
        /// </summary>
        public static bool Find(PlayerLoopSystem loop, out int phase, out int step)
        {
            PlayerLoopSystem[] phases = loop.subSystemList;
            if (phases != null)
            {
                for (phase = 0; phase < phases.Length; phase++)
                {
                    PlayerLoopSystem[] steps = phases[phase].subSystemList;
                    if (steps == null)
                        continue;
                    for (step = 0; step < steps.Length; step++)
                    {
                        if (steps[step].type == typeof(Step))
                            return true;
                    }
                }
            }
            phase = -1;
            step = -1;
            return false;
        }

        static void Run()
        {
            Action h = handlers;
            if (h != null)
                h();
        }

        // Into EarlyUpdate right after UpdateInputManager (at EarlyUpdate's end if a custom loop lacks it), once.
        static void Install()
        {
            PlayerLoopSystem loop = PlayerLoop.GetCurrentPlayerLoop();
            if (Find(loop, out _, out _))
                return;
            PlayerLoopSystem[] phases = loop.subSystemList;
            for (int i = 0; phases != null && i < phases.Length; i++)
            {
                if (phases[i].type != typeof(EarlyUpdate))
                    continue;
                PlayerLoopSystem[] steps = phases[i].subSystemList ?? Array.Empty<PlayerLoopSystem>();
                int at = steps.Length;
                for (int j = 0; j < steps.Length; j++)
                {
                    if (steps[j].type == typeof(EarlyUpdate.UpdateInputManager))
                    {
                        at = j + 1;
                        break;
                    }
                }
                var list = new PlayerLoopSystem[steps.Length + 1];
                Array.Copy(steps, 0, list, 0, at);
                list[at] = new PlayerLoopSystem { type = typeof(Step), updateDelegate = Run };
                Array.Copy(steps, at, list, at + 1, steps.Length - at);
                phases[i].subSystemList = list;
                loop.subSystemList = phases;
                PlayerLoop.SetPlayerLoop(loop);
                return;
            }
            throw new InvalidOperationException("WolfArena: the player loop has no EarlyUpdate for the input phase");
        }
    }
}
