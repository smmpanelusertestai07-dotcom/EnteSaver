// RedrawPhase (hud lane): the moment of a frame at which the canvases that are painted only when their drawing changed are
// asked for it (Canvas2D.OnlyWhenChanged): a step of Unity's player loop of its own, the first of PostLateUpdate: after every
// script's LateUpdate and before UI Toolkit paints its panels, which it does later in that phase (measured: an element asked
// here is painted in the same frame).
// The HUD asks for a redraw in its Update, as hud.gd's _process calls queue_redraw(). Its drawings show where the fighters are
// on the screen (names, damage numbers, the minimap), and the camera and the bodies reach their places of this frame only in
// LateUpdate; without OnlyWhenChanged a drawing is made when UI Toolkit paints, after all of that. Asked in Update, a canvas
// would compare the glass with the camera of the frame before, and what moves would come a frame late.
// Outside play mode (the EditMode tests) there is no such moment: a canvas is asked at once.
// Running it allocates nothing.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.PlayerLoop;

namespace WolfArena.UI
{
    public static class RedrawPhase
    {
        /// The step's type in the player loop (PlayerLoopSystem.type).
        public struct Step
        {
        }

        static readonly List<Canvas2D> asked = new List<Canvas2D>(64);
        static int askedFrame = -1;

        /// Whether the step stands in the current player loop.
        public static bool Installed => Has(PlayerLoop.GetCurrentPlayerLoop());

        /// `canvas` is asked whether its drawing changed before this frame is painted (once, however often this is called).
        internal static void Ask(Canvas2D canvas)
        {
            if (Application.isPlaying)
                Ask(canvas, Time.frameCount);
            else
                canvas.PaintIfChanged();
        }

        /// The same in the game's frame `frame` (Time.frameCount; the tests count their own).
        public static void Ask(Canvas2D canvas, int frame)
        {
            if (frame != askedFrame)
            {
                // The first in this frame. Whoever asked in a frame before must have been answered: if not, the step is not in
                // the loop (none yet, or somebody put a loop without it in its place), and the glass would stand still for good.
                if (askedFrame < 0 || asked.Count > 0)
                {
                    Answer();
                    Install();
                }
                askedFrame = frame;
            }
            if (canvas.Asked)
                return;
            canvas.Asked = true;
            asked.Add(canvas);
        }

        /// Every canvas that asked since the last time is answered now.
        static void Answer()
        {
            for (int i = 0; i < asked.Count; i++)
            {
                Canvas2D canvas = asked[i];
                canvas.Asked = false;
                canvas.PaintIfChanged();
            }
            asked.Clear();
        }

        static void Install()
        {
            PlayerLoopSystem loop = PlayerLoop.GetCurrentPlayerLoop();
            if (!Has(loop))
                PlayerLoop.SetPlayerLoop(With(loop));
        }

        /// `loop` with the step in its place, once; a loop without PostLateUpdate as it is (the canvases then go on being
        /// answered a frame late, Ask).
        public static PlayerLoopSystem With(PlayerLoopSystem loop)
        {
            PlayerLoopSystem[] phases = loop.subSystemList;
            int at = Array.FindIndex(phases ?? Array.Empty<PlayerLoopSystem>(), p => p.type == typeof(PostLateUpdate));
            if (at < 0 || Has(loop))
                return loop;
            PlayerLoopSystem[] steps = phases[at].subSystemList ?? Array.Empty<PlayerLoopSystem>();
            var list = new PlayerLoopSystem[steps.Length + 1];
            list[0] = new PlayerLoopSystem { type = typeof(Step), updateDelegate = Answer };
            Array.Copy(steps, 0, list, 1, steps.Length);
            phases = (PlayerLoopSystem[])phases.Clone();
            phases[at].subSystemList = list;
            loop.subSystemList = phases;
            return loop;
        }

        static bool Has(PlayerLoopSystem loop)
        {
            foreach (PlayerLoopSystem phase in loop.subSystemList ?? Array.Empty<PlayerLoopSystem>())
                foreach (PlayerLoopSystem step in phase.subSystemList ?? Array.Empty<PlayerLoopSystem>())
                    if (step.type == typeof(Step))
                        return true;
            return false;
        }
    }
}
