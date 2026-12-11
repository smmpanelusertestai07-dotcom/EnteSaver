// Chars lane: scripts/body_fit_modifier.gd, what a bundle's body wears fitted to the clips (only while a body is worn;
// after the aim's bend and both hands on the gun, before the gun is placed): the shoes on the floor (each shoe stands
// for itself as the farthest of its vertices in 26 directions, worked out once per body: a foot whose lowest point is
// under the model's floor goes up by that much, the knee bending to reach it, the hip and the foot's own turn kept) and
// the gun carried clear of the cargo pockets (carried low or in a heal, the right arm swings out by CARRY_OUT, eased in
// and out, never in the aim pose outside a heal). Heights are the model's (the rig's root scene: the lean turns them as
// it turns Godot's skeleton). Like the aim's bend, it leaves bone_position (the hit zones) alone. Per frame a few bones'
// math, nothing allocated.
using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using WolfArena.Core.Rules.Character;

namespace WolfArena.Game
{
    public sealed partial class CharacterModel
    {
        public const float SOLE_SINK = 0.006f;        // how far below the floor a sole may go before its foot is lifted
        public const float FOOT_HIGH = 0.25f;         // a foot whose ankle is this far above the floor is not checked
        public const float CARRY_OUT = 0.06f;         // how far the right hand swings out, the gun carried low or in a heal
        public const float HAND_RATE = 8f;            // how fast the swing comes and goes (per second)
        public const float SHOE_REACH = 0.35f;        // how far from its ankle a shoe's vertex may be
        /// <summary>SOLE_BONES: the bones that carry a shoe.</summary>
        public static readonly string[] SoleBones = { "foot_l", "ball_l", "foot_r", "ball_r" };

        // _fits: each body's shoe points, worked out once for the session
        static readonly Dictionary<string, Soles> soleCache = new Dictionary<string, Soles>(StringComparer.Ordinal);

        /// <summary>A body's shoe points: side 0 (left) From[0]..From[1], side 1 From[1]..From[2], each in its foot's space and
        /// its toes', with the toes' share of the two.</summary>
        sealed class Soles
        {
            public readonly int[] From = new int[3];
            public Vector3[] Foot, Ball;
            public float[] Toe;
        }

        bool fitOn;
        Soles soles;
        Transform thighL, calfL, thighR, calfR, upperarmL, upperarmR, handR;
        float carryW;

        /// <summary>How much of the carry's swing out is on (BodyFitModifier._carry_w).</summary>
        public float CarryOut => carryW;

        /// <summary>Whether the body fit runs (a body worn on a rig with the bones it needs).</summary>
        public bool Fitting => fitOn;

        // setup(): the bones and the body's measures (from the cache, or worked out now)
        void SetupFit(Look worn)
        {
            thighL = Bone("thigh_l");
            calfL = Bone("calf_l");
            thighR = Bone("thigh_r");
            calfR = Bone("calf_r");
            upperarmL = Bone("upperarm_l");
            upperarmR = Bone("upperarm_r");
            handR = Bone("hand_r");
            if (!soleCache.TryGetValue(worn.Key, out soles))
            {
                soles = SolesOf(worn);
                soleCache[worn.Key] = soles;
            }
            carryW = 0f;
            fitOn = thighL != null && calfL != null && footL != null && thighR != null && calfR != null && footR != null
                && upperarmL != null && upperarmR != null && handR != null;
        }

        // _process_modification_with_delta(): the feet, then the arm's swing
        void FitBody(float delta)
        {
            if (!fitOn)
                return;
            FitFeet();
            // the arm only while the gun is in the hands and shown: not dead, not a throw, not the fists, the victory or
            // the lobby
            CharacterLocomotion loco = Locomotion;
            bool shown = !loco.Dead && loco.WeaponId.Length > 0 && weapon != null && weaponShown;
            float low = shown
                ? Mathf.Clamp((float)Math.Max(loco.Carry * (1.0 - loco.SprintAmount), loco.HealAmount), 0f, 1f) : 0f;
            carryW = Mathf.MoveTowards(carryW, low, delta * HAND_RATE);
            if (shown)
            {
                carryW = Math.Min(carryW, low);      // back to the aim no slower than the arms go
                if (loco.ArmsUp() && !loco.Healing)
                    carryW = 0f;                     // the aim pose: where a shot leaves
            }
            if (carryW > 0.001f)
            {
                Vector3 up = rootScene.up;
                Vector3 outward = upperarmR.position - upperarmL.position;      // (the left shoulder to the right one)
                outward -= up * (Vector3.Dot(outward, up) / up.sqrMagnitude);
                if (outward.sqrMagnitude > 1e-8f)
                    Swing(upperarmR, handR, outward.normalized * (CARRY_OUT * carryW));
            }
        }

        /// <summary>
        /// The lowest point of a shoe (side 0 left, 1 right) above the model's floor now (m), +infinity without a body or
        /// with its foot this frame too high to be checked.
        /// </summary>
        public float LowestSole(int side)
        {
            if (!fitOn || soles == null)
                return float.PositiveInfinity;
            Matrix4x4 toModel = rootScene.worldToLocalMatrix;
            Transform foot = side == 0 ? footL : footR;
            Transform ball = side == 0 ? ballL : ballR;
            if (foot == null || ball == null || Height(toModel, foot.position) > FOOT_HIGH)
                return float.PositiveInfinity;
            return Lowest(toModel, foot, ball, side);
        }

        // _feet(): a foot whose shoe is under the model's floor (any part of it) goes up by that much
        void FitFeet()
        {
            Matrix4x4 toModel = rootScene.worldToLocalMatrix;
            for (int side = 0; side < 2; side++)
            {
                Transform foot = side == 0 ? footL : footR;
                Transform ball = side == 0 ? ballL : ballR;
                if (ball == null || Height(toModel, foot.position) > FOOT_HIGH)
                    continue;
                float low = Lowest(toModel, foot, ball, side);
                if (!float.IsInfinity(low) && -SOLE_SINK - low > 0.0005f)
                    Reach(side == 0 ? thighL : thighR, side == 0 ? calfL : calfR, foot, rootScene.up * (-SOLE_SINK - low));
            }
        }

        float Lowest(Matrix4x4 toModel, Transform foot, Transform ball, int side)
        {
            Matrix4x4 f = toModel * foot.localToWorldMatrix;
            Matrix4x4 b = toModel * ball.localToWorldMatrix;
            float low = float.PositiveInfinity;
            for (int i = soles.From[side]; i < soles.From[side + 1]; i++)
            {
                float hf = f.MultiplyPoint3x4(soles.Foot[i]).y;
                float hb = b.MultiplyPoint3x4(soles.Ball[i]).y;
                low = Math.Min(low, hf + (hb - hf) * soles.Toe[i]);
            }
            return low;
        }

        static float Height(Matrix4x4 toModel, Vector3 p) => toModel.MultiplyPoint3x4(p).y;

        // _reach(): moves c's origin, the end of the chain a-b-c, by `move` (world): a and b bend (b stays in the plane it
        // bends in now), c keeps its global turn; out of reach, as far as it goes
        static void Reach(Transform a, Transform b, Transform c, Vector3 move)
        {
            Vector3 s = a.position, e = b.position, w = c.position;
            float la = Vector3.Distance(s, e), lb = Vector3.Distance(e, w);
            Vector3 to = w + move - s;
            if (to.sqrMagnitude < 1e-10f || la < 1e-5f || lb < 1e-5f)
                return;
            float dist = Mathf.Clamp(to.magnitude, Math.Abs(la - lb) + 1e-4f, (la + lb) * 0.9995f);
            Vector3 dir = to.normalized;
            Vector3 se = e - s;
            Vector3 side = se - dir * Vector3.Dot(se, dir);
            if (side.sqrMagnitude < 1e-12f)
                return;
            side.Normalize();
            float x = (la * la - lb * lb + dist * dist) / (2f * dist);
            Vector3 e2 = s + dir * x + side * Mathf.Sqrt(Math.Max(la * la - x * x, 0f));
            Vector3 w2 = s + dir * dist;
            Quaternion r1 = Quaternion.FromToRotation(se.normalized, (e2 - s).normalized);
            Quaternion r2 = Quaternion.FromToRotation((r1 * (w - e)).normalized, (w2 - e2).normalized);
            Quaternion gc = c.rotation;
            Quaternion ga = a.rotation, gb = b.rotation;
            a.rotation = r1 * ga;
            b.rotation = r2 * r1 * gb;
            c.rotation = gc;
        }

        // _swing(): turns a so that c (down its chain) moves by `move` (world), the chain held as it is
        static void Swing(Transform a, Transform c, Vector3 move)
        {
            Vector3 v = c.position - a.position;
            if (v.sqrMagnitude < 1e-10f)
                return;
            a.rotation = Quaternion.FromToRotation(v.normalized, (v + move).normalized) * a.rotation;
        }

        // _soles(): of the vertices the body's skin gives mostly (half or more) to a foot's two bones, the farthest in each
        // of the 26 directions of a cube's faces, edges and corners, among those of each bone (a quarter of the vertex or
        // more on it) in that bone's own space; each vertex once, with its place in both bones' spaces and the toes' share
        static Soles SolesOf(Look l)
        {
            var result = new Soles();
            var foot = new List<Vector3>();
            var ball = new List<Vector3>();
            var toes = new List<float>();
            Mesh mesh = l.Mesh;
            var verts = new List<Vector3>();
            mesh.GetVertices(verts);
            NativeArray<byte> per = mesh.GetBonesPerVertex();
            NativeArray<BoneWeight1> weights = mesh.GetAllBoneWeights();
            Matrix4x4[] binds = mesh.bindposes;
            bool ok = verts.Count > 0 && per.Length == verts.Count;
            var start = new int[ok ? verts.Count : 0];
            for (int v = 1; v < start.Length; v++)
                start[v] = start[v - 1] + per[v - 1];
            var bind = new int[SoleBones.Length];
            for (int j = 0; j < SoleBones.Length; j++)
                bind[j] = Array.IndexOf(l.Bones, SoleBones[j]);
            var dirs = new List<Vector3>();
            for (int x = -1; x <= 1; x++)
                for (int y = -1; y <= 1; y++)
                    for (int z = -1; z <= 1; z++)
                        if (x != 0 || y != 0 || z != 0)
                            dirs.Add(new Vector3(x, y, z).normalized);
            for (int side = 0; side < 2; side++)
            {
                int bf = bind[side * 2], bb = bind[side * 2 + 1];
                var vs = new List<int>();
                var share = new List<float>();
                if (ok && bf >= 0 && bb >= 0 && bf < binds.Length && bb < binds.Length)
                {
                    Vector3 ankle = binds[bf].inverse.MultiplyPoint3x4(Vector3.zero);
                    for (int v = 0; v < verts.Count; v++)
                    {
                        if ((verts[v] - ankle).sqrMagnitude > SHOE_REACH * SHOE_REACH)
                            continue;
                        float wf = 0f, wb = 0f;
                        for (int k = 0; k < per[v]; k++)
                        {
                            BoneWeight1 w = weights[start[v] + k];
                            if (w.boneIndex == bf)
                                wf += w.weight;
                            else if (w.boneIndex == bb)
                                wb += w.weight;
                        }
                        if (wf + wb >= 0.5f)
                        {
                            vs.Add(v);
                            share.Add(wb / (wf + wb));
                        }
                    }
                }
                Matrix4x4 invF = bf >= 0 && bf < binds.Length ? binds[bf] : Matrix4x4.identity;
                Matrix4x4 invB = bb >= 0 && bb < binds.Length ? binds[bb] : Matrix4x4.identity;
                var pf = new List<Vector3>();
                var pb = new List<Vector3>();
                foreach (int v in vs)
                {
                    pf.Add(invF.MultiplyPoint3x4(verts[v]));
                    pb.Add(invB.MultiplyPoint3x4(verts[v]));
                }
                var picked = new HashSet<int>();
                for (int onToes = 0; onToes < 2; onToes++)
                {
                    List<Vector3> pts = onToes == 1 ? pb : pf;
                    foreach (Vector3 d in dirs)
                    {
                        int far = -1;
                        float fd = float.NegativeInfinity;
                        for (int i = 0; i < vs.Count; i++)
                        {
                            if ((onToes == 1 ? share[i] : 1f - share[i]) < 0.25f)
                                continue;
                            float dd = Vector3.Dot(pts[i], d);
                            if (dd > fd)
                            {
                                fd = dd;
                                far = i;
                            }
                        }
                        if (far >= 0 && picked.Add(far))
                        {
                            foot.Add(pf[far]);
                            ball.Add(pb[far]);
                            toes.Add(share[far]);
                        }
                    }
                }
                result.From[side + 1] = foot.Count;
            }
            result.Foot = foot.ToArray();
            result.Ball = ball.ToArray();
            result.Toe = toes.ToArray();
            return result;
        }
    }
}
