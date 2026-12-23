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
// Goldens/World/fx_dump.json "emission" holds Godot's bounds of the velocities for these settings (made by Godot's own
// CPUParticles3D: the direction's formula above is the one whose bounds match, not the older "uniform" one with its
// square root, which Godot 4.7 no longer uses); Tests/Game/World/EffectsTests.cs checks this emission against them.
// Ported from the Godot Engine (scene/3d/cpu_particles_3d.cpp), MIT: Copyright (c) 2014-present Godot Engine contributors
// (see AUTHORS.md); Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur. The notice ships with the game
// (Assets/WolfArena/Licences.txt, "Godot Engine").
using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace WolfArena.Game
{
    public sealed class EffectBurst
    {
        /// _burst()'s fixed settings.
        public const float SPREAD = 55f;
        public const float SCALE_MIN = 0.6f;
        public const float SCALE_MAX = 1.2f;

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

        /// Godot space, one entry per particle.
        readonly Vector3[] pos, vel, axisX;
        readonly float[] scale;
        readonly Vector3[] verts;
        readonly Mesh mesh;
        readonly MeshRenderer renderer;
        int drawn;                                  // the boxes the mesh's submesh draws
        double time;
        bool emitted;

        /// Put by for the next burst when its time is over (EffectsRunner.Keep), or null: freed then.
        internal Action Rest;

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
            float velocityMin, float velocityMax, Vector3 box, double life, float gravity, Vector3 godotEmitAt)
            : this(parent, amount)
        {
            Again(godotPos, godotDir, material, amount, velocityMin, velocityMax, box, life, gravity, godotEmitAt);
        }

        /// The node, the mesh and the arrays of a burst of up to `room` particles (Again gives it its settings).
        internal EffectBurst(Transform parent, int room)
        {
            Room = room;
            pos = new Vector3[room];
            vel = new Vector3[room];
            axisX = new Vector3[room];
            scale = new float[room];
            verts = new Vector3[room * 8];
            Node = new GameObject("Burst") { layer = Layers.World };       // Godot's visual layer 1, its default
            if (parent != null)
                Node.transform.SetParent(parent, false);
            mesh = new Mesh { name = "Burst" };
            mesh.MarkDynamic();
            mesh.SetVertexBufferParams(verts.Length, new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3));
            mesh.SetVertexBufferData(verts, 0, 0, verts.Length, 0, Quietly);
            var tris = new ushort[room * 36];
            for (int i = 0; i < room; i++)
                for (int k = 0; k < 36; k++)
                    tris[i * 36 + k] = (ushort)(i * 8 + BoxTris[k]);
            mesh.SetIndexBufferParams(tris.Length, IndexFormat.UInt16);
            mesh.SetIndexBufferData(tris, 0, 0, tris.Length, Quietly);
            mesh.subMeshCount = 1;
            Draw(room);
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

        // the mesh draws the first `amount` of its boxes
        void Draw(int amount)
        {
            if (drawn == amount)
                return;
            drawn = amount;
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, amount * 36) { vertexCount = amount * 8 }, Quietly);
        }

        /// A new burst of these settings on this one's node (the constructor's parameters; at most Room particles): as made
        /// now, it emits on its next Step.
        internal void Again(Vector3 godotPos, Vector3 godotDir, Material material, int amount, float velocityMin,
            float velocityMax, Vector3 box, double life, float gravity, Vector3 godotEmitAt)
        {
            Amount = amount;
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
            emitted = false;
            SkipTick = false;
            Draw(amount);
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
            for (int i = 0; i < Amount; i++)
            {
                float a1 = (rng() * 2f - 1f) * SPREAD * Mathf.Deg2Rad;
                float a2 = (rng() * 2f - 1f) * SPREAD * Mathf.Deg2Rad;      // flatness 0
                var spread = new Vector3(Mathf.Sin(a1) * Mathf.Cos(a2), Mathf.Sin(a2), Mathf.Cos(a1) * Mathf.Cos(a2));
                Vector3 d = binormal * spread.x + normal * spread.y + dir * spread.z;
                vel[i] = d * Mathf.Lerp(VelocityMin, VelocityMax, rng());
                pos[i] = GodotEmittedAt;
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
            for (int i = 0; i < Amount; i++)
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
                    verts[v + c] = g = new Vector3(g.x, g.y, -g.z);
                    low = Vector3.Min(low, g);
                    high = Vector3.Max(high, g);
                }
            }
            mesh.SetVertexBufferData(verts, 0, 0, Amount * 8, 0, Quietly);
            // of the boxes it draws alone (Mesh.RecalculateBounds takes every vertex: those of the burst before it too)
            var bounds = new Bounds();
            bounds.SetMinMax(low, high);
            mesh.bounds = bounds;
            renderer.enabled = true;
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
