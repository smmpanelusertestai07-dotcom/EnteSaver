// Ported from the Godot Engine 4.7.2 (Tween and run_equation: scene/animation/tween.cpp, easing_equations.h), MIT:
// Copyright (c) 2014-present Godot Engine contributors (see AUTHORS.md); Copyright (c) 2007-2014 Juan Linietsky,
// Ariel Manzur. The engine's easing equations are Robert Penner's Easing Functions, MIT: Copyright (c) 2001 Robert
// Penner. The notice ships with the game (Assets/WolfArena/Licences.txt, "Godot Engine").
using System;
using System.Collections.Generic;

namespace WolfArena.UI
{
    /// <summary>
    /// Godot's Tween as the screens' create_tween() use it: property tweeners (a duration, a delay, a transition
    /// and an ease), tween_interval and tween_callback, run one after another or together (set_parallel). A screen
    /// keeps its tweens in a UiTweens and steps them once a frame with the frame's delta, after its own frame code,
    /// where Godot's SceneTree processes its tweens (process_tweens, after the nodes' _process). As Godot's
    /// (scene/animation/tween.cpp, the Godot Engine 4.7.2, MIT: Licences.txt's Godot Engine entry): a step ends when
    /// all its tweeners have, and the time a frame has left over goes on to the next step; a property tweener takes
    /// the value it starts from when its step starts, and again when its delay is over; it lands exactly on the
    /// final value; a callback runs once, when it is reached. Values are interpolated as Godot's run_equation does
    /// (real_t: float). Nothing is allocated once a tween is built.
    /// </summary>
    public sealed class UiTween
    {
        /// <summary>Tween.TransitionType and EaseType: the pairs the screens use.</summary>
        public enum Ease { Linear, BackOut }

        sealed class Tweener
        {
            public int Kind;                 // 0 property, 1 interval, 2 callback
            public Func<float> Get;
            public Action<float> Set;
            public float Final, Initial, Delta;
            public double Duration, Delay, Elapsed;
            public Ease Ease;
            public bool ContinueDelayed, Finished;
            public Action Call;
        }

        readonly List<List<Tweener>> steps = new List<List<Tweener>>();
        bool parallel, started, killed, done;
        int current;
        double total;

        /// <summary>Tween.set_parallel: the tweeners added from now on run together with the one before them.</summary>
        public UiTween SetParallel(bool on = true)
        {
            parallel = on;
            return this;
        }

        /// <summary>tween_property(target, property, final, duration).set_delay(delay).set_trans(..).set_ease(..):
        /// `get` reads the property, `set` writes it.</summary>
        public UiTween Property(Func<float> get, Action<float> set, float final, double duration, double delay = 0.0, Ease ease = Ease.Linear)
        {
            return Add(new Tweener { Kind = 0, Get = get, Set = set, Final = final, Duration = duration, Delay = delay, Ease = ease });
        }

        /// <summary>tween_interval(seconds): a step that only waits.</summary>
        public UiTween Interval(double seconds) => Add(new Tweener { Kind = 1, Duration = seconds });

        /// <summary>tween_callback(call): `call` once, when the tween reaches it.</summary>
        public UiTween Callback(Action call) => Add(new Tweener { Kind = 2, Call = call });

        UiTween Add(Tweener t)
        {
            if (parallel && steps.Count > 0)
                steps[steps.Count - 1].Add(t);
            else
                steps.Add(new List<Tweener> { t });
            return this;
        }

        /// <summary>Tween.is_valid(): not killed and not finished.</summary>
        public bool IsValid => !killed && !done;

        /// <summary>Tween.kill(): it stops where it is (nothing more is set or called).</summary>
        public void Kill() => killed = true;

        /// <summary>Tween.get_total_elapsed_time().</summary>
        public double TotalElapsed => total;

        /// <summary>Tween.step / custom_step(delta): false once it is over (finished or killed).</summary>
        public bool Step(double delta)
        {
            if (killed || done)
                return false;
            if (!started)
            {
                if (steps.Count == 0)
                {
                    done = true;
                    return false;
                }
                started = true;
                StartStep(0);
            }
            total += delta;
            double rem = delta;
            while (rem > 0.0 && !killed && !done)
            {
                bool active = false;
                double left = rem;
                foreach (var t in steps[current])
                {
                    double d = rem;
                    active |= StepTweener(t, ref d);
                    left = Math.Min(d, left);
                }
                rem = left;
                if (!active)
                {
                    current++;
                    if (current >= steps.Count)
                    {
                        done = true;
                        return false;
                    }
                    StartStep(current);
                }
            }
            return !done && !killed;
        }

        void StartStep(int i)
        {
            current = i;
            foreach (var t in steps[i])
            {
                t.Elapsed = 0.0;
                t.Finished = false;
                if (t.Kind != 0)
                    continue;
                t.Initial = t.Get();
                t.Delta = t.Final - t.Initial;
                t.ContinueDelayed = t.Delay > 0.0;
            }
        }

        bool StepTweener(Tweener t, ref double delta)
        {
            if (t.Finished)
                return false;
            t.Elapsed += delta;
            switch (t.Kind)
            {
                case 1:   // IntervalTweener
                    if (t.Elapsed < t.Duration)
                    {
                        delta = 0.0;
                        return true;
                    }
                    delta = t.Elapsed - t.Duration;
                    t.Finished = true;
                    return false;
                case 2:   // CallbackTweener (no delay)
                    t.Call?.Invoke();
                    delta = t.Elapsed;
                    t.Finished = true;
                    return false;
            }
            if (t.Elapsed < t.Delay)
            {
                delta = 0.0;
                return true;
            }
            if (t.ContinueDelayed)
            {
                t.Initial = t.Get();
                t.Delta = t.Final - t.Initial;
                t.ContinueDelayed = false;
            }
            double time = Math.Min(t.Elapsed - t.Delay, t.Duration);
            if (time < t.Duration)
            {
                t.Set(Run(t.Ease, (float)time, t.Initial, t.Delta, (float)t.Duration));
                delta = 0.0;
                return true;
            }
            t.Set(t.Final);
            delta = t.Elapsed - t.Delay - t.Duration;
            t.Finished = true;
            return false;
        }

        /// <summary>Godot's run_equation (scene/animation/easing_equations.h: Robert Penner's Easing Functions, MIT,
        /// Copyright (c) 2001 Robert Penner, as the engine credits them; Licences.txt's Godot Engine entry) for the
        /// screens' pairs: `b` the start value, `c` the change, `t` the time into a tweener of `d` seconds.</summary>
        public static float Run(Ease ease, float t, float b, float c, float d)
        {
            switch (ease)
            {
                case Ease.BackOut:
                {
                    // back::out
                    float s = 1.70158f;
                    t = t / d - 1f;
                    return c * (t * t * ((s + 1f) * t + s) + 1f) + b;
                }
                default:
                    // linear::in (Godot's linear ignores the ease)
                    return c * t / d + b;
            }
        }
    }

    /// <summary>A screen's running tweens (the SceneTree's tween list for one screen): Create makes one, Step steps
    /// them all with the frame's delta (Godot's process_tweens) and drops the finished and killed ones.</summary>
    public sealed class UiTweens
    {
        readonly List<UiTween> running = new List<UiTween>();

        /// <summary>create_tween().</summary>
        public UiTween Create()
        {
            var t = new UiTween();
            running.Add(t);
            return t;
        }

        /// <summary>How many tweens are still running.</summary>
        public int Count => running.Count;

        /// <summary>The tween i (0: the oldest still running).</summary>
        public UiTween this[int i] => running[i];

        /// <summary>One frame of `delta` seconds for every tween, oldest first (tweens a callback makes wait for the
        /// next frame).</summary>
        public void Step(double delta)
        {
            int n = running.Count;
            for (int i = 0; i < n && i < running.Count; i++)
            {
                if (!running[i].Step(delta))
                {
                    running.RemoveAt(i);
                    i--;
                    n--;
                }
            }
        }

        /// <summary>Kills every running tween.</summary>
        public void KillAll()
        {
            foreach (var t in running)
                t.Kill();
            running.Clear();
        }
    }
}
