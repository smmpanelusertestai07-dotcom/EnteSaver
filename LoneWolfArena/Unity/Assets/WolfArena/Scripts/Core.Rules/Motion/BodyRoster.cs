using System;
using System.Collections.Generic;

namespace WolfArena.Core.Rules.Motion
{
    /// <summary>
    /// The fighters' bodies in a MotionWorld, as fighter.gd's body rules see the "fighters" group (_all_fighters,
    /// _other_bodies, parts(), ahead_motion()): each fighter moving through the world takes an id once (Add) and its
    /// body is published after every change (FighterMotion does so after each step, stance change and reset: Publish);
    /// the other fighters' rules read it from here, as Godot's read each other's nodes. Ids start at 1 (0: none).
    /// One roster serves one thread, as its world does.
    /// </summary>
    public sealed class BodyRoster
    {
        internal BodyEntry[] Entries = new BodyEntry[9];   // [0] unused: id 0 is no body
        internal int Top = 1;                               // the highest id given + 1

        /// <summary>
        /// fighter.gd _tick_s(): the physics ticks' clock (s) the standoffs run on (the physics frames over 60). The
        /// arena counts it on; a test sets it.
        /// </summary>
        public double Now;

        // The engine's view of the bodies: Godot moves a CharacterBody3D (a kinematic body) in the physics server at
        // the next physics step, so a body's move_and_slide meets the others where the last step left them, the ones
        // that moved this tick too. Frame: the tick now (begun by PhysicsFrame, or by a body that steps again); each
        // body's SteppedFrame, and where its last two steps ended (EnginePos, EnginePrev).
        internal int Frame;
        long physicsFrames = -1;    // (the last frame PhysicsFrame was told: -1 never)

        /// <summary>
        /// Physics frame `frames` is on (Godot's Engine.get_physics_frames(): the game's physics ticks counted from its
        /// start). The first call in a frame begins the roster's tick: a body that dies from here on stays on the
        /// fighters' layer to the tick's end (OnBodyLayer, as die()'s set_deferred), and the engine has the bodies
        /// where their last step left them (EngineAt); and the standoffs' clock moves to it (Now: fighter.gd _tick_s(),
        /// the frames over 60). The fighters tell it before anything of their tick and before a death takes a body
        /// off, so a death at the tick's start (the arena's zone, before any fighter's step) is that tick's. A roster
        /// never told takes a body that steps again for the next tick's start.
        /// </summary>
        public void PhysicsFrame(long frames)
        {
            if (frames == physicsFrames)
                return;
            physicsFrames = frames;
            Frame++;
            Now = frames / 60.0;
        }

        /// <summary>FighterMotion.Step of body `id` begins (the tick's first step of it: a new tick if it stepped in this one).</summary>
        internal void StepBegins(int id)
        {
            BodyEntry e = Entry(id);
            if (e == null)
                return;
            if (e.SteppedFrame == Frame)
                Frame++;
            e.SteppedFrame = Frame;
            e.EnginePrev = e.EnginePos;
            e.EngineBasisPrev = e.EngineBasis;
        }

        /// <summary>FighterMotion.Step of body `id` ended with its feet at `at` and its body's `basis` (FighterMotion.BasisOf:
        /// the transform the physics step gives the body).</summary>
        internal void StepEnds(int id, V3 at, in GodotBasis basis)
        {
            BodyEntry e = Entry(id);
            if (e == null)
                return;
            e.EnginePos = at;
            e.EngineBasis = basis;
        }

        /// <summary>Where the engine has body `e` now: where its last step before this tick left it (a body that never
        /// steps here, the other phone's: where it is).</summary>
        internal V3 EngineAt(BodyEntry e) =>
            e.SteppedFrame < 0 ? e.Pos : e.SteppedFrame == Frame ? e.EnginePrev : e.EnginePos;

        /// <summary>The basis the engine has body `e` at now, as EngineAt: the one its capsule is tested through (an
        /// upright capsule's numbers, not its shape, change with it; a body that never steps here: turned to its aim).</summary>
        internal GodotBasis EngineBasisOf(BodyEntry e) =>
            e.SteppedFrame < 0 ? GodotBasis.FromYaw(e.Yaw) : e.SteppedFrame == Frame ? e.EngineBasisPrev : e.EngineBasis;

        /// <summary>
        /// Whether the engine still has body `e` on the fighters' layer, with the fighters and the walls in its own mask:
        /// alive, or dead since this physics frame began. fighter.gd die() takes both down with set_deferred
        /// ("collision_layer", 0 and "collision_mask", LAYER_WORLD), which Godot applies at the end of the physics
        /// frame it died in (SceneTree::physics_process flushes its message queue after every node's _physics_process),
        /// so for the rest of that tick a body that died is met, and meets the others, as a living one; then it meets
        /// the map alone and nothing meets it.
        /// </summary>
        internal bool OnBodyLayer(BodyEntry e) => e.Alive || e.DiedFrame == Frame;

        /// <summary>
        /// OnBodyLayer for the step of body `id` now (after its StepBegins); a body of no roster: whether it is alive.
        /// </summary>
        internal bool OnBodyLayer(int id, bool alive)
        {
            BodyEntry e = Entry(id);
            return e == null ? alive : OnBodyLayer(e);
        }

        /// <summary>A new body's id (alive, standing, at the origin until its first Publish).</summary>
        public int Add()
        {
            int id = 1;
            while (id < Top && Entries[id] != null && Entries[id].Used)
                id++;
            if (id >= Entries.Length)
                Array.Resize(ref Entries, Entries.Length * 2);
            if (Entries[id] == null)
                Entries[id] = new BodyEntry();
            BodyEntry e = Entries[id];
            e.Reset();
            e.Used = true;
            e.Id = id;
            // fighter.gd _apart_from: a fixed side per fighter for one right on top of another (its instance id)
            e.Salt = id * 1999 + 7;
            if (id >= Top)
                Top = id + 1;
            return id;
        }

        /// <summary>Takes body `id` out (a fighter freed): the others never meet it again.</summary>
        public void Remove(int id)
        {
            BodyEntry e = Entry(id);
            if (e != null)
                e.Reset();
        }

        /// <summary>Whether `id` is a body of this roster.</summary>
        public bool Has(int id) => Entry(id) != null;

        /// <summary>
        /// The body of state `s` as it is now (its id, s.BodyId; none: nothing): where its feet are, its stance, the way
        /// a lying body lies and its lean, alive (the dead are no solids: fighter.gd die() takes the body off its layer).
        /// </summary>
        public void Publish(in FighterMotionState s)
        {
            BodyEntry e = Entry(s.BodyId);
            if (e == null)
                return;
            if (!s.Alive && e.Alive)
                e.DiedFrame = Frame;    // (off the fighters' layer at the end of this physics frame: OnBodyLayer)
            else if (s.Alive)
                e.DiedFrame = -1;       // (reset_for_round: on it again at once)
            e.Alive = s.Alive;
            e.Stance = s.Stance;
            e.Pos = V3.From(s.Position);
            e.ProneYaw = s.ProneYaw;
            e.Tilt = V3.From(s.ProneTilt);
            e.Yaw = (float)s.AimYaw;
            if (!e.HasEngine)
            {
                // (a body's first place goes to the physics server at once: first_time_kinematic)
                e.EnginePos = e.Pos;
                e.EnginePrev = e.Pos;
                e.EngineBasis = FighterMotion.BasisOf(s);
                e.EngineBasisPrev = e.EngineBasis;
                e.HasEngine = true;
            }
            // (the pads are on only while it lies with bodies_on: set_stance poses them each time; a lying body never
            // posed here gets them now)
            if (s.Stance != Stance.Prone || !s.BodiesOn)
                e.Pads = 0;
            else if (e.Pads == 0)
                e.Pads = FighterBodies.PosePads(s, e.PadLocal);
        }

        /// <summary>
        /// fighter.gd _pose_pads() of the body of state `s`: its prone pads (shapes of the body) where the lying body is,
        /// in the body's own space, as the engine has them from now on (a shape's transform goes to the physics server
        /// at once; the body's own transform only at its step: EngineAt, EngineBasisOf).
        /// </summary>
        public void PosePads(in FighterMotionState s)
        {
            BodyEntry e = Entry(s.BodyId);
            if (e != null)
                e.Pads = FighterBodies.PosePads(s, e.PadLocal);
        }

        /// <summary>
        /// fighter.gd ahead_motion() of body `id` (the other phone's fighter, RemoteFighter): where its phone has it now,
        /// its newest state's feet, its flat movement (m/s) and for how long (s) it is carried on from.
        /// </summary>
        public void SetAhead(int id, GVec3 newest, GVec3 velocity, double seconds)
        {
            BodyEntry e = Entry(id);
            if (e == null)
                return;
            e.HasAhead = true;
            e.AheadPos = V3.From(newest);
            e.AheadVel = V3.From(velocity);
            e.AheadT = seconds;
        }

        /// <summary>Body `id` is where it is (fighter.gd ahead_motion() empty: a fighter run here).</summary>
        public void ClearAhead(int id)
        {
            BodyEntry e = Entry(id);
            if (e != null)
                e.HasAhead = false;
        }

        /// <summary>
        /// fighter.gd _placed_by_net(): body `id` is put where another phone's states say (RemoteFighter): it takes any
        /// stance where it is, and the fighters run here keep clear of it.
        /// </summary>
        public void SetPlacedByNet(int id, bool on)
        {
            BodyEntry e = Entry(id);
            if (e != null)
                e.PlacedByNet = on;
        }

        internal BodyEntry Entry(int id)
        {
            if (id <= 0 || id >= Top)
                return null;
            BodyEntry e = Entries[id];
            return e != null && e.Used ? e : null;
        }
    }

    /// <summary>One body of the roster: what the others see of it, and the body rules' own memory of the others.</summary>
    internal sealed class BodyEntry
    {
        public bool Used, Alive, PlacedByNet;
        public int Id, Salt;
        public Stance Stance;
        public V3 Pos;
        public double ProneYaw;
        public V3 Tilt;
        public bool HasAhead;
        public V3 AheadPos, AheadVel;
        public double AheadT;
        public bool HasEngine;
        public int SteppedFrame = -1;
        public int DiedFrame = -1;              // (the physics frame it died in: BodyRoster.OnBodyLayer; -1 alive)
        public V3 EnginePos, EnginePrev;
        public float Yaw;                       // (the body's turn as published: aim_yaw)
        internal GodotBasis EngineBasis = GodotBasis.Identity, EngineBasisPrev = GodotBasis.Identity;
        // its prone pads as the engine has them (PosePads): how many (0 or 3) and their places in the body's own space
        public int Pads;
        internal readonly V3[] PadLocal = new V3[3];

        // fighter.gd _touch_side (each body it touches, by id; one held back by its body on its way: -id), _held_ahead
        // and _standoff
        public Dictionary<int, V3> TouchSide = new Dictionary<int, V3>(8);
        public Dictionary<int, V3> SidesNext = new Dictionary<int, V3>(8);
        public readonly Dictionary<int, double> HeldAhead = new Dictionary<int, double>(8);
        public readonly Dictionary<int, Standoff> Standoffs = new Dictionary<int, Standoff>(8);

        public void Reset()
        {
            Used = false;
            Alive = true;
            PlacedByNet = false;
            Stance = Stance.Stand;
            Pos = V3.Zero;
            ProneYaw = 0.0;
            Tilt = V3.Zero;
            HasAhead = false;
            HasEngine = false;
            SteppedFrame = -1;
            DiedFrame = -1;
            EnginePos = V3.Zero;
            EnginePrev = V3.Zero;
            Yaw = 0f;
            EngineBasis = GodotBasis.Identity;
            EngineBasisPrev = GodotBasis.Identity;
            Pads = 0;
            TouchSide.Clear();
            SidesNext.Clear();
            HeldAhead.Clear();
            Standoffs.Clear();
        }
    }

    /// <summary>fighter.gd _standoff's entry: where they meet (the other's feet), until when (s), the flat way from the other to this body.</summary>
    internal struct Standoff
    {
        public V3 Meet;
        public double Until;
        public V3 U;
    }

    /// <summary>A body's solid parts (fighter.gd _parts): the capsule's axis, then a lying body's pads, each [end, end, radius].</summary>
    internal sealed class PartList
    {
        public const int Max = 4;
        public readonly V3[] A = new V3[Max], B = new V3[Max];
        public readonly double[] R = new double[Max];
        public int Count;

        public void Add(V3 a, V3 b, double r)
        {
            A[Count] = a;
            B[Count] = b;
            R[Count] = r;
            Count++;
        }
    }

    /// <summary>Overlaps found: the way out (unit) and the depth of each (fighter.gd's [out, depth] arrays).</summary>
    internal sealed class OverlapList
    {
        public V3[] Out = new V3[32];
        public double[] Depth = new double[32];
        public int Count;

        public void Add(V3 o, double depth)
        {
            if (Count == Out.Length)
            {
                Array.Resize(ref Out, Count * 2);
                Array.Resize(ref Depth, Count * 2);
            }
            Out[Count] = o;
            Depth[Count] = depth;
            Count++;
        }

        /// <summary>The deepest's index (fighter.gd _deepest_in: the first of the deepest), -1 if none.</summary>
        public int Deepest()
        {
            int best = -1;
            for (int i = 0; i < Count; i++)
            {
                if (best < 0 || Depth[i] > Depth[best])
                    best = i;
            }
            return best;
        }

        public double DeepestDepth(double none = 0.0)
        {
            double d = none;
            for (int i = 0; i < Count; i++)
                d = Math.Max(d, Depth[i]);
            return d;
        }
    }

    /// <summary>One of _keep_apart's solids: [fighter, its parts, ahead, coming].</summary>
    internal sealed class Solid
    {
        public BodyEntry F;
        public readonly PartList Parts = new PartList();
        public bool Ahead, Coming;
    }

    /// <summary>The body rules' scratch (a world serves one thread): nothing is allocated on a tick once it has grown.</summary>
    internal sealed class BodyScratch
    {
        public readonly PartList Mine = new PartList(), Start = new PartList(), Probe = new PartList(), Theirs = new PartList(),
            Pads = new PartList();
        public readonly OverlapList Found = new OverlapList(), Room = new OverlapList();
        public BodyEntry[] Near = new BodyEntry[8];
        public Solid[] Solids = new Solid[8];
        public double[] Was = new double[8];
        public bool[] Through = new bool[8];
        public readonly HashSet<int> Ids = new HashSet<int>();
        public int[] Stale = new int[8];

        public Solid SolidAt(int i)
        {
            if (i >= Solids.Length)
            {
                Array.Resize(ref Solids, Solids.Length * 2);
                Array.Resize(ref Was, Solids.Length);
                Array.Resize(ref Through, Solids.Length);
            }
            return Solids[i] ?? (Solids[i] = new Solid());
        }
    }
}
