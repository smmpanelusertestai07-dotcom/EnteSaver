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
// KEPT FOR THE NEXT SHOT (Keep). Godot makes every effect's nodes when it shows and frees them after (queue_free), and so does
// a runner nobody told to keep them. In a match that was a hitch on a cheap phone at every blast: some twenty objects and
// sixteen meshes made in one frame, the same number destroyed half a second later, their managed halves garbage. So a match's
// runner (Effects.WarmUp, while the match loads) has as many of each kind ready as a hard fight shows at once, switches one on
// for an effect and off again when its time is over: the same node in the same frames as before, by the same timers. More than
// that are made when they are needed, and kept too.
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
        /// doubles, timeout at <= 0), and what else goes with it (Then), or null; or no node, and only what is done then.
        struct Timed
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
            public float To;                      // the end value of one that runs again and again (Effects.NewSplash)
            public bool Finished;
            internal bool Started, TweenersDone;
        }

        /// The kinds of nodes an effect shows for a moment (the bursts aside: EffectBurst).
        internal enum Kind
        {
            Tracer, Flash, MuzzleLight, ExplosionLight, BlastLight, Burn,
        }

        /// One of them: its node, what an effect sets on it, and its tween (the explosion's light, its light on the floor and its mark there).
        internal sealed class Piece
        {
            public GameObject Node;
            public Transform At;
            public MeshFilter Filter;
            public MeshRenderer Renderer;       // a flash's, a trail's
            public Light Light;
            public Tween Tween;
            public Action Rest;                 // its time is over: switched off and kept for the next one, or freed
            // a flash: whose muzzle it is at (none: Place), where it goes from there, its width, its luck (0 to 1: how it is turned), how
            // long and in how many pictures it was seen; a trail: from Place all the way along Dir, Size metres
            public ICharacterModel Gun;
            public bool Seen;                   // at the muzzle as it is drawn (another's gun)
            public Vector3 Place, Dir;
            public float Size, Luck;
            public double Age;
            public int Pictures;
        }

        /// The bursts kept: up to so many particles, and how many of each (an impact's two of 7 and 4, a blast's cloud of 10, a hit's 6
        /// or 10, a wall's 8 .. 46, an explosion's 1 .. 16: whatever the graphics level leaves of them, so a level changed in a fight
        /// makes nothing new). An impact's two are there for 0.42 and 0.65 s, a shotgun's nine for 0.42 and its cloud for 1 s: a rifle
        /// fired as fast as it goes has half a dozen of them on the wall at once, an MP40 or a shotgun sixteen; the eight guns of a
        /// SQUAD match at once some 100. A blast on somebody is eight of the middle size for 0.4 s: two such at once, and a grenade.
        static readonly int[] BurstRoom = { 8, 16, 48 };
        static readonly int[] BurstsReady = { 112, 32, 2 };
        /// How many of each Kind are ready. (Flashes: one for each of a SQUAD match's eight guns, and one more for each of four
        /// MP40s: at 15 shots a second the next one is lit in the picture in which the one before goes out.)
        static readonly int[] PiecesReady = { 32, 12, 8, 1, 2, 3 };

        readonly List<Timed> timed = new List<Timed>();
        readonly List<EffectBurst> bursts = new List<EffectBurst>();
        readonly List<Tween> tweens = new List<Tween>();
        readonly List<Piece> flashes = new List<Piece>(16), trails = new List<Piece>(64);
        double processDelta;

        // what waits for the next effect (KEPT FOR THE NEXT SHOT): by Kind, and the bursts by their room
        readonly List<Piece>[] resting = NewLists<Piece>(PiecesReady.Length);
        readonly List<EffectBurst>[] restingBursts = NewLists<EffectBurst>(3);
        /// impact_sound()'s sound by what was hit (a collider's name is a new string each time it is asked for).
        internal readonly Dictionary<int, string> ImpactNames = new Dictionary<int, string>();
        /// The shotguns' clouds in the air (Effects.BlastCloud): one that is over, or was taken for another effect, is a free place.
        internal readonly EffectBurst[] Clouds = new EffectBurst[Effects.CLOUDS];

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

        /// Whether it keeps its effects' nodes for the next ones (Keep).
        public bool Keeps { get; private set; }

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
            foreach (List<EffectBurst> kept in restingBursts)
            {
                for (int i = 0; i < kept.Count; i++)
                    kept[i].Dispose();
                kept.Clear();
            }
            if (HoleMesh != null)
                Effects.Free(HoleMesh);
            HoleMesh = null;
            Effects.Forget(this);
        }

        internal void FreeAfter(GameObject node, double seconds, Action then = null) =>
            timed.Add(new Timed { Node = node, Left = seconds, Then = then });

        /// `then` in `seconds`, as a node is freed (a Piece's or a burst's Rest).
        internal void After(double seconds, Action then) => timed.Add(new Timed { Left = seconds, Then = then });

        internal void Add(EffectBurst b) => bursts.Add(b);

        /// Runs a tween from its start, as one made now (the newest). One that still runs is dropped first (Tween.kill(): it
        /// writes nothing more and its callback never runs).
        internal void Run(Tween t)
        {
            tweens.Remove(t);
            t.Elapsed = 0.0;
            t.Finished = t.Started = t.TweenersDone = false;
            tweens.Add(t);
        }

        // ------------------------------------------------------------------ kept for the next shot

        /// From now on every node of an effect waits here for the next one when its time is over; a match's worth of each kind
        /// is made at once, switched off (Effects.WarmUp: while the match loads).
        public void Keep()
        {
            if (Keeps)
                return;
            Keeps = true;
            Effects.LoadTextures();
            timed.Capacity = Math.Max(timed.Capacity, 256);
            bursts.Capacity = Math.Max(bursts.Capacity, 192);
            tweens.Capacity = Math.Max(tweens.Capacity, 16);
            for (int k = 0; k < PiecesReady.Length; k++)
            {
                resting[k].Capacity = PiecesReady[k] * 2;
                for (int i = 0; i < PiecesReady[k]; i++)
                    PutBy((Kind)k, Effects.NewPiece(this, (Kind)k));
            }
            for (int k = 0; k < BurstRoom.Length; k++)
            {
                restingBursts[k].Capacity = BurstsReady[k] * 2;
                for (int i = 0; i < BurstsReady[k]; i++)
                    PutBy(k, NewBurst(k));
            }
            while (Splash.Count < Effects.SPLASH_POOL && Effects.GlowTex != null)
                Effects.NewSplash(this);
        }

        /// A node of a kind to show now, on the default layer (its time over: After its Rest).
        internal Piece Take(Kind kind)
        {
            List<Piece> kept = resting[(int)kind];
            while (kept.Count > 0)
            {
                Piece p = kept[kept.Count - 1];
                kept.RemoveAt(kept.Count - 1);
                if (p.Node == null)
                    continue;
                if (p.Node.layer != Layers.World)
                    Effects.SetLayers(p.At, Layers.World);      // (Effects.WarmUp put it on the actors')
                p.Node.SetActive(true);
                return p;
            }
            return Effects.NewPiece(this, kind);
        }

        /// A piece's time is over.
        internal void PutBy(Kind kind, Piece p)
        {
            if (p.Node == null)
                return;
            if (!Keeps)
            {
                Effects.Free(p.Node);
                return;
            }
            p.Node.SetActive(false);
            resting[(int)kind].Add(p);
        }

        /// A kept burst for `amount` particles, or null when this runner keeps none of that size (its settings: Again).
        internal EffectBurst TakeBurst(int amount)
        {
            if (!Keeps)
                return null;
            int k = 0;
            while (k < BurstRoom.Length && BurstRoom[k] < amount)
                k++;
            if (k == BurstRoom.Length)
                return null;
            List<EffectBurst> kept = restingBursts[k];
            while (kept.Count > 0)
            {
                EffectBurst b = kept[kept.Count - 1];
                kept.RemoveAt(kept.Count - 1);
                if (b.Node == null)
                    continue;
                if (b.Node.layer != Layers.World)
                    b.Node.layer = Layers.World;
                b.Node.SetActive(true);
                return b;
            }
            return NewBurst(k);
        }

        EffectBurst NewBurst(int size)
        {
            var b = new EffectBurst(transform, BurstRoom[size]);
            b.Rest = () => PutBy(size, b);
            return b;
        }

        void PutBy(int size, EffectBurst b)
        {
            bursts.Remove(b);
            if (b.Node == null)
            {
                b.Dispose();
                return;
            }
            b.Node.SetActive(false);
            restingBursts[size].Add(b);
        }

        static List<T>[] NewLists<T>(int n)
        {
            var all = new List<T>[n];
            for (int i = 0; i < n; i++)
                all[i] = new List<T>();
            return all;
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
            StepFlashes(delta);
            StepTrails(delta);
        }

        /// A bullet's trail, as new.
        internal Piece TakeTrail()
        {
            Piece p = Take(Kind.Tracer);
            p.Age = 0.0;
            p.Pictures = 0;
            trails.Add(p);
            return p;
        }

        /// The bullets' trails of this frame, likewise: Effects.TRAIL_S and TRAIL_PICTURES, each picture farther along the shot.
        void StepTrails(double delta)
        {
            int n = trails.Count, w = 0;
            for (int i = 0; i < n; i++)
            {
                Piece p = trails[i];
                if (p.Node == null)
                    continue;
                if (p.Pictures > 0)
                    p.Age += delta;
                if (p.Pictures >= Effects.TRAIL_PICTURES && p.Age >= Effects.TRAIL_S)
                {
                    p.Rest();
                    continue;
                }
                p.Pictures++;
                Effects.DrawTrail(p);
                trails[w++] = p;
            }
            Compact(trails, n, w);
        }

        /// A flash for a shot of `gun` (null: nobody's), as new: the one still at its muzzle, else one that waited.
        internal Piece TakeFlash(ICharacterModel gun)
        {
            Piece p = null;
            for (int i = 0; i < flashes.Count && p == null; i++)
                if (gun != null && ReferenceEquals(flashes[i].Gun, gun) && flashes[i].Node != null)
                    p = flashes[i];
            if (p == null)
            {
                p = Take(Kind.Flash);
                flashes.Add(p);
            }
            p.Gun = gun;
            p.Age = 0.0;
            p.Pictures = 0;
            return p;
        }

        /// The flashes of this frame, after everything else in it has moved: one made in it is seen from its start on
        /// (Effects.FLASH_S), at the muzzle where the gun is drawn now.
        void StepFlashes(double delta)
        {
            int n = flashes.Count, w = 0;
            for (int i = 0; i < n; i++)
            {
                Piece p = flashes[i];
                if (p.Node == null)
                    continue;
                if (p.Pictures > 0)
                    p.Age += delta;
                if (p.Pictures >= Effects.FLASH_PICTURES && p.Age >= Effects.FLASH_S)
                {
                    p.Gun = null;
                    p.Rest();
                    continue;
                }
                p.Pictures++;
                if (p.Gun is UnityEngine.Object o && o == null)
                    p.Gun = null;                 // (its fighter is gone: it stays where it was)
                if (p.Gun != null)
                    p.Place = p.Seen && p.Gun is CharacterModel m && m.Weapon != null ? m.Weapon.TransformPoint(m.MuzzleLocal) : p.Gun.MuzzlePosition();
                Effects.DrawFlash(p, p.Place);
                flashes[w++] = p;
            }
            Compact(flashes, n, w);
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
