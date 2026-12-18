// World lane: the clock of scripts/effects.gd's effects in one scene (lanes/world.txt STEP 3). Godot runs them on its
// scene tree: _free_after's SceneTreeTimer (create_timer(seconds, false): it stops while the tree is paused), the tweens
// of the hit splash and the explosion (create_tween: likewise), the CPUParticles3D bursts (their internal process) and
// the bullet holes' Timer (1 s, autostart: _clear_old_holes). Here one EffectsRunner per scene holds them all and
// steps them with the game's scaled time (the pause is Time.timeScale 0, PerfGovernor's too). Every effect is a child
// of the runner's GameObject "Effects", a root object of the scene the effect was made for (Godot's current scene), so
// the scene's unload frees them as Godot's scene change does. Tests step it with Tick.
// Godot's frame (Main::iteration, SceneTree::process): the physics steps (the game's _physics_process: FixedUpdate),
// then the nodes' process (the game's _process: Update; with it the particles' and the Timer node's internal
// process), then SceneTree::process_timers, then SceneTree::process_tweens, then the queued frees, then the draw.
// Each of the three lists is stepped oldest first, and what is added while one is stepped waits for the next frame
// (process_timers and process_tweens stop at the list's last element as it was; the nodes' process works on a copy
// of its node list). So the runner ticks after every game script of the frame: in LateUpdate, at the latest execution
// order (ORDER), in that order: the bursts, the holes' Timer (Timer::_notification), the timers, the tweens
// (Tween::step, PropertyTweener::start, PropertyTweener::step). Goldens/World/fx_frames_60.json and
// fx_frames_30.json hold Godot's frames (make_fx_frames.gd); Tests/Game/World/EffectFramesTests.cs replays them.
// Ported from the Godot Engine (main/main.cpp, scene/main/scene_tree.cpp, scene/main/timer.cpp,
// scene/animation/tween.cpp), MIT: Copyright (c) 2014-present Godot Engine contributors (see AUTHORS.md); Copyright (c)
// 2007-2014 Juan Linietsky, Ariel Manzur. The notice ships with the game (Assets/WolfArena/Licences.txt, "Godot
// Engine").
using System;
using System.Collections.Generic;
using UnityEngine;

namespace WolfArena.Game
{
    [DisallowMultipleComponent]
    [AddComponentMenu("")]
    [DefaultExecutionOrder(ORDER)]
    public sealed class EffectsRunner : MonoBehaviour
    {
        /// The runner's execution order: after every game script (the scene tree steps its timers and tweens after
        /// every node's process; App.Pump, Godot's autoloads first, is -10000).
        public const int ORDER = 10000;

        /// A node freed after a time (_free_after's SceneTreeTimer: time_left counted down by each frame's delta in
        /// doubles, timeout at <= 0), and what else goes with it (Then), or null.
        sealed class Timed
        {
            public GameObject Node;
            public double Left;
            public Action Then;
        }

        /// A tween on one node: PropertyTweeners of one delay and one duration (Length), run together, then the
        /// callback chained after them (Done, or null). Godot's Tween::step: each tweener's elapsed time gains the
        /// frame's delta; a PropertyTweener takes its start value from the node at the tween's first step (Start; with
        /// a delay, when the delay has passed); while the time past the delay is under the duration it sets the eased
        /// value, then the final one; the callback runs in that same step only if time is left over, else at the next.
        public sealed class Tween
        {
            public GameObject Node;
            public double Elapsed, Delay, Length;
            public Action Start;                  // the start values, or null
            public Action<float> Apply;           // k: the linear progress 0 .. 1
            public Action Done;                   // the callback after the tweeners, or null
            public bool Finished;
            internal bool Started, TweenersDone;

            /// Tween.kill(): it steps no more and its callback never runs (process_tweens drops it).
            public void Kill() => Finished = true;
        }

        readonly List<Timed> timed = new List<Timed>();
        readonly List<EffectBurst> bursts = new List<EffectBurst>();
        readonly List<Tween> tweens = new List<Tween>();
        double processDelta;

        // the bullet holes of this scene (effects.gd's static _hole_mmi, _hole_born, _hole_next: one layer per scene)
        internal GameObject HoleNode;
        internal Mesh HoleMesh;
        internal readonly Matrix4x4[] HoleSlots = new Matrix4x4[Effects.MAX_HOLES];
        internal readonly long[] HoleBorn = new long[Effects.MAX_HOLES];
        internal int HoleNext;
        internal double HoleLeft;                 // the holes' Timer's time_left
        internal Vector3[] HoleVerts;
        internal Vector3[] HoleNormals;

        // the hit splash's sprites (effects.gd's static _splash, _splash_next) and each one's last tween (its
        // "splash_tween" meta: hit_splash kills it when the sprite is taken again)
        internal readonly List<GameObject> Splash = new List<GameObject>();
        internal readonly Dictionary<GameObject, Tween> SplashTweens = new Dictionary<GameObject, Tween>();
        internal int SplashNext;

        /// The nodes it frees after a time, the bursts and tweens it steps (tests).
        public int TimedCount => timed.Count;
        public IReadOnlyList<EffectBurst> Bursts => bursts;
        public int TweenCount => tweens.Count;

        /// The bullet holes (tests): the layer's node, the slot the next hole takes, each slot's placement (Unity space;
        /// an empty slot: no size, 1000 m below).
        public GameObject Holes => HoleNode;
        public int NextHole => HoleNext;
        public Matrix4x4 HoleSlot(int i) => HoleSlots[i];
        /// The hit splash's pool sprites, in the pool's order (tests).
        public IReadOnlyList<GameObject> SplashSprites => Splash;

        /// Godot's get_process_delta_time() during a frame's physics step: the last frame's delta (a frame's own comes
        /// with its process): the delta of the runner's last tick (before its first, the last one any runner ticked
        /// with: Effects.LastFrameDelta). Tests set it.
        public double ProcessDelta
        {
            get => processDelta > 0.0 ? processDelta : Effects.LastFrameDelta;
            set => processDelta = value;
        }

        void LateUpdate() => Tick(Time.deltaTime);

        void OnDestroy() => Release();

        /// Frees the meshes it made and forgets it (OnDestroy; tests in the Editor's edit mode, where OnDestroy does
        /// not run, call it before they destroy the runner).
        public void Release()
        {
            for (int i = 0; i < bursts.Count; i++)
                bursts[i].Dispose();
            bursts.Clear();
            if (HoleMesh != null)
                Effects.Free(HoleMesh);
            HoleMesh = null;
            Effects.Forget(this);
        }

        internal void FreeAfter(GameObject node, double seconds, Action then = null) =>
            timed.Add(new Timed { Node = node, Left = seconds, Then = then });

        internal void Add(EffectBurst b) => bursts.Add(b);

        internal Tween Add(Tween t)
        {
            tweens.Add(t);
            return t;
        }

        /// One frame of `delta` seconds of game time (0 while paused: nothing moves): Godot's process of the scene's
        /// particles and the holes' Timer, then its timers, then its tweens (the header says why in that order).
        public void Tick(double delta)
        {
            if (delta <= 0.0)
                return;
            processDelta = delta;
            Effects.LastFrameDelta = delta;
            StepBursts(delta);
            if (HoleNode != null)
            {
                // the Timer (wait_time 1 s, autostart): Timer::_notification counts time_left down and at < 0 adds
                // wait_time back and times out (_clear_old_holes)
                HoleLeft -= delta;
                if (HoleLeft < 0.0)
                {
                    HoleLeft += 1.0;
                    Effects.ClearOldHoles(this);
                }
            }
            StepTimers(delta);
            StepTweens(delta);
        }

        /// The particles' internal process, oldest first: a burst made outside the physics step was passed by in the
        /// frame it was made (EffectBurst.SkipTick); a burst whose node is gone goes.
        void StepBursts(double delta)
        {
            int n = bursts.Count, w = 0;
            for (int i = 0; i < n; i++)
            {
                EffectBurst b = bursts[i];
                if (b.Node == null)
                {
                    b.Dispose();
                    continue;
                }
                if (b.SkipTick)
                    b.SkipTick = false;
                else
                    b.Step(delta, Effects.Randf);
                bursts[w++] = b;
            }
            Compact(bursts, n, w);
        }

        /// process_timers: oldest first; a timer added during the pass waits for the next frame.
        void StepTimers(double delta)
        {
            int n = timed.Count, w = 0;
            for (int i = 0; i < n; i++)
            {
                Timed t = timed[i];
                if (t.Node == null && t.Then == null)
                    continue;                     // its node went some other way: nothing left to do
                t.Left -= delta;
                if (t.Left <= 0.0)
                {
                    // timeout: queue_free (freed at the end of the frame, as Effects.Free's Destroy)
                    t.Then?.Invoke();
                    Effects.Free(t.Node);
                    continue;
                }
                timed[w++] = t;
            }
            Compact(timed, n, w);
        }

        /// process_tweens: oldest first (of two tweens on one node the newer writes last); a tween added during the
        /// pass waits for the next frame. A tween goes with its node (a bound tween dies with it).
        void StepTweens(double delta)
        {
            int n = tweens.Count, w = 0;
            for (int i = 0; i < n; i++)
            {
                Tween t = tweens[i];
                if (t.Node == null || t.Finished)
                    continue;
                if (StepTween(t, delta))
                    tweens[w++] = t;
            }
            Compact(tweens, n, w);
        }

        /// One step of a tween (Tween::step for its shape); false once it has ended.
        static bool StepTween(Tween t, double delta)
        {
            if (t.TweenersDone)
            {
                // the callback, waiting since the step that ended the tweeners left no time over
                End(t);
                return false;
            }
            bool first = !t.Started;
            t.Started = true;
            double before = t.Elapsed - t.Delay;
            t.Elapsed += delta;
            double run = t.Elapsed - t.Delay;
            if (run < 0.0)
                return true;
            if (t.Delay > 0.0 ? before < 0.0 : first)
                t.Start?.Invoke();
            if (run < t.Length)
            {
                t.Apply?.Invoke((float)(run / t.Length));
                return true;
            }
            t.Apply?.Invoke(1f);
            t.TweenersDone = true;
            if (run - t.Length > 0.0 || t.Done == null)
            {
                End(t);
                return false;
            }
            return true;
        }

        static void End(Tween t)
        {
            t.Finished = true;
            t.Done?.Invoke();
        }

        /// Keeps the w survivors of a list's first n entries and moves the entries added since (from n on) after them.
        static void Compact<T>(List<T> list, int n, int w)
        {
            for (int i = n; i < list.Count; i++)
                list[w++] = list[i];
            if (w < list.Count)
                list.RemoveRange(w, list.Count - w);
        }
    }
}
