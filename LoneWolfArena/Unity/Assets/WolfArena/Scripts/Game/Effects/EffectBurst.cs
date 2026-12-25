// World lane: one particle burst of scripts/effects.gd _burst() at the pin 19eeff1 (lanes/world.txt STEP 3): Godot's
// CPUParticles3D with _burst()'s settings (one shot, explosiveness 1, emission at a point, local_coords off, the given
// direction with spread 55 and flatness 0, initial_velocity_min / max, gravity, scale_amount_min 0.6 / max 1.2,
// particle_flag_align_y, no damping, no angle, no colour ramp: every particle white), simulated on the CPU as Godot
// simulates it and drawn as ONE mesh (Godot draws one MultiMesh). Godot space inside (right-handed, -Z forward); the
// mesh's vertices are written in Unity space (GodotSpace: z -> -z) and the GameObject stays at the origin.
// Godot's simulation (CPUParticles3D::_particles_process, scene/3d/cpu_particles_3d.cpp), for these settings:
//   emission (the first frame): angle1 = (randf * 2 - 1) * spread, angle2 = (randf * 2 - 1) * spread * (1 - flatness)
//     (degrees), the direction (sin a1 cos a2, sin a2, cos a1 cos a2) turned to the burst's direction (binormal
//     UP x direction, Z when the two are parallel; normal binormal x direction), times lerp(velocity_min, velocity_max,
//     randf); the place is where the node is at that first frame; the scale lerp(scale_min, scale_max, randf);
//   every frame (delta): an emitted particle moves by its velocity x delta in its first frame; after it the velocity
//     first gains gravity x delta, then the particle moves; its Y axis follows the velocity (align_y: Z = (X x Y)
//     normalized, then X = (Y x Z) normalized, from an identity basis), every axis times its scale;
//   the burst ends when its time (a sum of the frames' deltas in doubles) passes the lifetime (a double: GDScript's
//     float; every particle goes at once: lifetime_randomness 0).
// The first frame comes at once when the burst is added (Effects.AddBurst): _burst() keeps it from emitting until it
// stands at its place (effects.gd 5406d55), then emitting = true updates it at once (set_emitting at time 0): Godot's
// particles come from the node's place (GodotEmittedAt, which is GodotOrigin; before that fix they came from the
// parent's origin). Goldens/World/fx_frames_60.json and fx_frames_30.json ("place", "probes") hold what Godot draws.
// USED AGAIN (Again): a match's scene keeps its bursts for the next shots (EffectsRunner.Keep), each made for at most Room
// particles: a new burst takes one over with its own settings, from its first frame on as a new one, and makes no object, no
// mesh and no array. Its mesh holds Room boxes, of which it writes and draws only its own Amount.
// PUFFS (Puffs: dust, smoke and fire; the Godot game drew them as boxes too, and big ones looked like panes): such a burst's pieces
// fly as the others, but each is flat, turned to the camera and drawn round by the program (WorldEffect.shader), with an edge that
// is nothing: its mesh holds each corner at its puff's middle, with the puff's radius and how much of it is left (Corner), and the
// eight corners stand close round the puff (CornerUvs), so that a phone draws few empty points. A puff grows from PUFF_FROM to
// PUFF_TO times half its box's length, fast at first, and thins out until nothing is left when the burst's time is over. One mesh
// and one draw as before (Tools/ported_from/own_look.txt).
// STREAKS (Streaks: a hit's sparks; the game's own too): such a burst's pieces fly as the others, but each is a strip along its way,
// turned to the camera about it by the program (WorldEffect.shader's fifth way) and never thinner there than four lines of a picture,
// bright in its middle: a corner stands on its strip's middle line, as far along as its height of the eight says (CornerUvs), with the
// strip's direction in two numbers (Way) where a puff has its size. It burns down: its length goes to nothing with the burst's time.
// WIDE (GodotWide: what a shield wall throws about; the game's own too): the particles start all over an upright plane and not at one
// point: one after the other along its width, so that a few still fill it, each at a height of its own.
// Goldens/World/fx_dump.json "emission" holds Godot's bounds of the velocities for these settings (made by Godot's own
// CPUParticles3D: the direction's formula above is the one whose bounds match, not the older "uniform" one with its
// square root, which Godot 4.7 no longer uses); Tests/Game/World/EffectsTests.cs checks this emission against them.
// Ported from the Godot Engine (scene/3d/cpu_particles_3d.cpp), MIT: Copyright (c) 2014-present Godot Engine contributors
// (see AUTHORS.md); Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur. The notice ships with the game
// (Assets/WolfArena/Licences.txt, "Godot Engine").
using System;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Game.World;

namespace WolfArena.Game
{
    public sealed class EffectBurst
    {
        /// _burst()'s fixed settings.
        public const float SPREAD = 55f;
        public const float SCALE_MIN = 0.6f;
        public const float SCALE_MAX = 1.2f;
        /// A puff's radius at the first and the last of its time, in halves of its box's length (PUFFS).
        public const float PUFF_FROM = 0.6f;
        public const float PUFF_TO = 1.15f;
        /// How far a streak may be drawn beside its middle line (m): how wide it is there is the program's to say.
        public const float STREAK_REACH = 0.1f;
        /// The indices of a box's twelve triangles, and of a puff's six.
        const int BOX = 36, PUFF = 18;

        public readonly GameObject Node;
        /// The most particles it can be made again for (the arrays' and the mesh's size).
        public readonly int Room;
        public int Amount { get; private set; }
        public double Lifetime { get; private set; }
        public Vector3 Size { get; private set; }               // the particle box (Godot BoxMesh size)
        public Vector3 GodotOrigin { get; private set; }
        /// Where its particles come from (Godot space): where the node is when it emits, its own place (above).
        public Vector3 GodotEmittedAt { get; private set; }
        public Vector3 GodotDirection { get; private set; }
        public float VelocityMin { get; private set; }
        public float VelocityMax { get; private set; }
        public Vector3 GodotGravity { get; private set; }
        public Material Material { get; private set; }
        /// Its particles are soft puffs and no boxes (PUFFS).
        public bool Puffs { get; private set; }
        /// Puffs that are thick at first and soon thin (a cloud's: LeftOf).
        public bool Thins { get; internal set; }
        /// Its particles are streaks along their way, as long as the box is high (STREAKS).
        public bool Streaks { get; private set; }
        /// How far from GodotEmittedAt they start (WIDE; Godot space): x and z half the plane's width along it, y half its height;
        /// zero: all of them there.
        public Vector3 GodotWide { get; private set; }

        /// A corner as the mesh holds it (Unity space): a box's where it is; a puff's at the puff's middle, with its radius and how
        /// much of it is left (1 .. 0); a streak's on its middle line, with its direction (Way).
        struct Corner
        {
            public Vector3 At;
            public Vector2 Puff;
        }

        /// Godot space, one entry per particle.
        readonly Vector3[] pos, vel, axisX;
        readonly float[] scale;
        readonly Corner[] verts;
        readonly Mesh mesh;
        readonly MeshRenderer renderer;
        int drawn;                                  // the particles the mesh's submesh draws
        bool drawnPuffs;                            // and as what
        double time;
        bool emitted;

        /// Put by for the next burst when its time is over (EffectsRunner.Keep), or null: freed then.
        internal Action Rest;

        /// It begins so long after it was made, s (an explosion's smoke, after its fire).
        public double Wait { get; internal set; }

        /// How much less than it would each of its pieces flies along the burst's own direction (0: as it does, 1: not at all): they go
        /// out to its sides (OWN).
        public float Fan { get; internal set; }

        /// Made outside the physics step (Godot: during the process, which passes by a node added while it runs):
        /// the runner's next tick leaves it out once (EffectsRunner.Tick).
        internal bool SkipTick;

        /// The burst's time since its first frame (Godot's `time` of the emitter), in seconds.
        public double Time => time;
        /// Whether its particles still show (Godot: until the emitter's time passes the lifetime).
        public bool Showing => renderer != null && renderer.enabled;
        public Mesh Mesh => mesh;

        /// A CPUParticles3D with _burst()'s fixed settings (Effects.Burst gives the rest: the amount already shared out,
        /// initial_velocity_min / max, the particle box, the lifetime, gravity's Y), emitted on its first Step at
        /// godotEmitAt; godotPos (its node's place), godotDir and godotEmitAt in Godot space.
        public EffectBurst(Transform parent, Vector3 godotPos, Vector3 godotDir, Material material, int amount,
            float velocityMin, float velocityMax, Vector3 box, double life, float gravity, Vector3 godotEmitAt, bool puffs = false,
            Vector3 godotWide = default, bool streaks = false)
            : this(parent, amount)
        {
            Again(godotPos, godotDir, material, amount, velocityMin, velocityMax, box, life, gravity, godotEmitAt, puffs, godotWide, streaks);
        }

        /// The node, the mesh and the arrays of a burst of up to `room` particles (Again gives it its settings).
        internal EffectBurst(Transform parent, int room)
        {
            Room = room;
            pos = new Vector3[room];
            vel = new Vector3[room];
            axisX = new Vector3[room];
            scale = new float[room];
            verts = new Corner[room * 8];
            Node = new GameObject("Burst") { layer = Layers.World };       // Godot's visual layer 1, its default
            if (parent != null)
                Node.transform.SetParent(parent, false);
            mesh = new Mesh { name = "Burst" };
            mesh.MarkDynamic();
            // (stream 0: Corner, written every frame; stream 1: the corners' UVs, which never change)
            mesh.SetVertexBufferParams(verts.Length,
                new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2, 1),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 2));
            mesh.SetVertexBufferData(verts, 0, 0, verts.Length, 0, Quietly);
            mesh.SetVertexBufferData(CornerUvs(verts.Length), 0, 0, verts.Length, 1, Quietly);
            // every particle's box, and after them every particle's puff, a fan over the same eight corners
            var tris = new ushort[room * (BOX + PUFF)];
            for (int i = 0; i < room; i++)
            {
                for (int k = 0; k < BOX; k++)
                    tris[i * BOX + k] = (ushort)(i * 8 + BoxTris[k]);
                for (int k = 0; k < PUFF; k++)
                    tris[room * BOX + i * PUFF + k] = (ushort)(i * 8 + (k % 3 == 0 ? 0 : k / 3 + k % 3));
            }
            mesh.SetIndexBufferParams(tris.Length, IndexFormat.UInt16);
            mesh.SetIndexBufferData(tris, 0, 0, tris.Length, Quietly);
            mesh.subMeshCount = 1;
            Draw(room, false);
            Node.AddComponent<MeshFilter>().sharedMesh = mesh;
            renderer = Node.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.enabled = false;
        }

        /// The indices never change, and Step asks for the bounds.
        const MeshUpdateFlags Quietly = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices
            | MeshUpdateFlags.DontResetBoneBounds;

        // the mesh draws the first `amount` of its boxes, or of its puffs
        void Draw(int amount, bool puffs)
        {
            if (drawn == amount && drawnPuffs == puffs)
                return;
            drawn = amount;
            drawnPuffs = puffs;
            mesh.SetSubMesh(0, new SubMeshDescriptor(puffs ? Room * BOX : 0, amount * (puffs ? PUFF : BOX)) { vertexCount = amount * 8 }, Quietly);
        }

        static Vector2[] cornerUvs = new Vector2[0];

        // the UVs of a mesh of `count` corners at least: each eight stand round a puff (0 .. 1 is its width), every side touching it
        static Vector2[] CornerUvs(int count)
        {
            if (cornerUvs.Length < count)
            {
                cornerUvs = new Vector2[count];
                float reach = 0.5f / Mathf.Cos(Mathf.PI / 8f);
                for (int i = 0; i < count; i++)
                {
                    float angle = (i % 8 + 0.5f) * Mathf.PI / 4f;
                    cornerUvs[i] = new Vector2(0.5f + reach * Mathf.Cos(angle), 0.5f + reach * Mathf.Sin(angle));
                }
            }
            return cornerUvs;
        }

        /// A new burst of these settings on this one's node (the constructor's parameters; at most Room particles): as made
        /// now, it emits on its next Step.
        internal void Again(Vector3 godotPos, Vector3 godotDir, Material material, int amount, float velocityMin,
            float velocityMax, Vector3 box, double life, float gravity, Vector3 godotEmitAt, bool puffs = false, Vector3 godotWide = default,
            bool streaks = false)
        {
            Amount = amount;
            Puffs = puffs;
            Streaks = streaks;
            Thins = false;
            GodotWide = godotWide;
            Lifetime = life;
            Size = box;
            GodotOrigin = godotPos;
            GodotEmittedAt = godotEmitAt;
            GodotDirection = godotDir;
            VelocityMin = velocityMin;
            VelocityMax = velocityMax;
            GodotGravity = new Vector3(0f, gravity, 0f);
            Material = material;
            time = 0.0;
            Wait = 0.0;
            Fan = 0f;
            emitted = false;
            SkipTick = false;
            Draw(amount, puffs || streaks);
            renderer.sharedMaterial = material;
            renderer.enabled = false;
        }

        /// The particles' emission (Godot's restart of each particle), with rng giving randf.
        public void Emit(Func<float> rng)
        {
            Vector3 dir = GodotDirection.sqrMagnitude > 0f ? GodotDirection.normalized : new Vector3(0f, 0f, 1f);
            Vector3 binormal = Vector3.Cross(new Vector3(0f, 1f, 0f), dir);
            if (binormal.sqrMagnitude < 0.00000001f)
                binormal = new Vector3(0f, 0f, 1f);       // the direction is parallel to Y: Z is the binormal
            binormal = binormal.normalized;
            Vector3 normal = Vector3.Cross(binormal, dir);
            bool wide = GodotWide != Vector3.zero;
            for (int i = 0; i < Amount; i++)
            {
                float a1 = (rng() * 2f - 1f) * SPREAD * Mathf.Deg2Rad;
                float a2 = (rng() * 2f - 1f) * SPREAD * Mathf.Deg2Rad;      // flatness 0
                var spread = new Vector3(Mathf.Sin(a1) * Mathf.Cos(a2), Mathf.Sin(a2), Mathf.Cos(a1) * Mathf.Cos(a2));
                Vector3 d = binormal * spread.x + normal * spread.y + dir * spread.z;
                if (Fan > 0f)
                    d = (d - dir * (Vector3.Dot(d, dir) * Fan)).normalized;
                vel[i] = d * Mathf.Lerp(VelocityMin, VelocityMax, rng());
                pos[i] = GodotEmittedAt;
                if (wide)
                {
                    float along = (i + rng()) / Amount * 2f - 1f;
                    pos[i] += new Vector3(GodotWide.x * along, GodotWide.y * (rng() * 2f - 1f), GodotWide.z * along);
                }
                axisX[i] = new Vector3(1f, 0f, 0f);
                scale[i] = Mathf.Lerp(SCALE_MIN, SCALE_MAX, rng());
            }
            emitted = true;
        }

        /// The velocity of particle i (Godot space), for tests.
        public Vector3 GodotVelocity(int i) => vel[i];

        /// The place of particle i (Godot space), for tests.
        public Vector3 GodotPosition(int i) => pos[i];

        /// One frame of `delta` seconds (Godot's _particles_process with that delta). Emits on the first frame.
        public void Step(double delta, Func<float> rng)
        {
            if (renderer == null)
                return;
            if (Wait > 0.0)
            {
                Wait -= delta;
                return;
            }
            bool first = !emitted;
            if (first)
                Emit(rng);
            time += delta;
            if (time > Lifetime)
            {
                // the emitter's cycle ends: a one-shot burst stops and every particle goes
                renderer.enabled = false;
                return;
            }
            float d = (float)delta;           // Godot: Vector3 * double, in real_t
            Vector3 gravity = GodotGravity * d;
            Vector3 low = Vector3.positiveInfinity, high = Vector3.negativeInfinity;
            if (Puffs)
                StepPuffs(d, first ? Vector3.zero : gravity, ref low, ref high);
            else if (Streaks)
                StepStreaks(d, first ? Vector3.zero : gravity, ref low, ref high);
            int boxes = Puffs || Streaks ? 0 : Amount;
            for (int i = 0; i < boxes; i++)
            {
                if (!first)
                    vel[i] += gravity;
                // align_y: the Y axis along the velocity, X kept as near as it was
                Vector3 y = vel[i].sqrMagnitude > 0f ? vel[i].normalized : new Vector3(0f, 1f, 0f);
                Vector3 x = axisX[i];
                Vector3 z;
                if (y == x)
                {
                    x = Vector3.Cross(y, new Vector3(0f, 0f, 1f)).normalized;
                    z = Vector3.Cross(x, y).normalized;
                }
                else
                {
                    z = Vector3.Cross(x, y).normalized;
                    x = Vector3.Cross(y, z).normalized;
                }
                axisX[i] = x;
                pos[i] += vel[i] * d;
                float s = scale[i];
                Vector3 hx = x * (s * Size.x * 0.5f), hy = y * (s * Size.y * 0.5f), hz = z * (s * Size.z * 0.5f);
                Vector3 o = pos[i];
                int v = i * 8;
                for (int c = 0; c < 8; c++)
                {
                    Vector3 g = o + ((c & 1) != 0 ? hx : -hx) + ((c & 2) != 0 ? hy : -hy) + ((c & 4) != 0 ? hz : -hz);
                    verts[v + c].At = g = new Vector3(g.x, g.y, -g.z);
                    low = Vector3.Min(low, g);
                    high = Vector3.Max(high, g);
                }
            }
            mesh.SetVertexBufferData(verts, 0, 0, Amount * 8, 0, Quietly);
            // of the pieces it draws alone (Mesh.RecalculateBounds takes every vertex: those of the burst before it too)
            var bounds = new Bounds();
            bounds.SetMinMax(low, high);
            mesh.bounds = bounds;
            renderer.enabled = true;
        }

        /// How much of a puff is left at `age` of its time (0 .. 1).
        public static float LeftOf(float age, bool thins) => thins ? (1f - age) * (1f - age) : 1f - age * age;

        // the puffs of this frame (PUFFS)
        void StepPuffs(float d, Vector3 gravity, ref Vector3 low, ref Vector3 high)
        {
            float age = (float)(time / Lifetime), left = 1f - age;
            float radius = Size.z * 0.5f * Mathf.Lerp(PUFF_FROM, PUFF_TO, 1f - left * left);
            var corner = new Corner { Puff = new Vector2(0f, LeftOf(age, Thins)) };
            for (int i = 0; i < Amount; i++)
            {
                vel[i] += gravity;
                pos[i] += vel[i] * d;
                corner.At = new Vector3(pos[i].x, pos[i].y, -pos[i].z);
                corner.Puff.x = radius * scale[i];
                for (int c = 0; c < 8; c++)
                    verts[i * 8 + c] = corner;
                Vector3 reach = Vector3.one * corner.Puff.x;
                low = Vector3.Min(low, corner.At - reach);
                high = Vector3.Max(high, corner.At + reach);
            }
        }

        // the streaks of this frame (STREAKS)
        void StepStreaks(float d, Vector3 gravity, ref Vector3 low, ref Vector3 high)
        {
            float age = (float)(time / Lifetime), half = Size.y * 0.5f * (1f - age * age);
            Vector3 reach = Vector3.one * STREAK_REACH;
            for (int i = 0; i < Amount; i++)
            {
                vel[i] += gravity;
                pos[i] += vel[i] * d;
                Vector3 way = GodotVec.ToUnity(vel[i]).normalized, at = GodotVec.ToUnity(pos[i]), end = way * (half * scale[i]);
                var corner = new Corner { Puff = Way(way) };
                for (int c = 0; c < 8; c++)
                {
                    corner.At = at + end * (cornerUvs[c].y * 2f - 1f);
                    verts[i * 8 + c] = corner;
                }
                low = Vector3.Min(low, Vector3.Min(at - end, at + end) - reach);
                high = Vector3.Max(high, Vector3.Max(at - end, at + end) + reach);
            }
        }

        /// A direction in two numbers (an octahedron laid flat), as a streak's corners carry it; WorldEffect.shader opens it again (WayOf).
        public static Vector2 Way(Vector3 d)
        {
            d /= Mathf.Max(Mathf.Abs(d.x) + Mathf.Abs(d.y) + Mathf.Abs(d.z), 1e-6f);
            return d.z >= 0f ? new Vector2(d.x, d.y)
                : new Vector2((1f - Mathf.Abs(d.y)) * (d.x >= 0f ? 1f : -1f), (1f - Mathf.Abs(d.x)) * (d.y >= 0f ? 1f : -1f));
        }

        /// The direction Way wrote, WorldEffect.shader's C# twin.
        public static Vector3 WayOf(Vector2 w)
        {
            var d = new Vector3(w.x, w.y, 1f - Mathf.Abs(w.x) - Mathf.Abs(w.y));
            if (d.z < 0f)
                d = new Vector3((1f - Mathf.Abs(w.y)) * (w.x >= 0f ? 1f : -1f), (1f - Mathf.Abs(w.x)) * (w.y >= 0f ? 1f : -1f), d.z);
            return d.normalized;
        }

        /// The twelve triangles of a box whose corner c is at (c & 1 ? +x : -x, c & 2 ? +y : -y, c & 4 ? +z : -z)
        /// (the material draws both faces).
        static readonly int[] BoxTris =
        {
            0, 2, 3, 0, 3, 1,   4, 5, 7, 4, 7, 6,   0, 1, 5, 0, 5, 4,
            2, 6, 7, 2, 7, 3,   0, 4, 6, 0, 6, 2,   1, 3, 7, 1, 7, 5,
        };

        /// Frees the mesh (the GameObject is freed by its timer: Effects.FreeAfter).
        public void Dispose()
        {
            if (mesh != null)
                Effects.Free(mesh);
        }
    }
}
