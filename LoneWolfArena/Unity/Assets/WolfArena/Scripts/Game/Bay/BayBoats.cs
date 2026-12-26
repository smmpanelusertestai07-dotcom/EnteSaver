// How a match on MONSOON BAY begins: everybody comes in over the river in his own small boat, stands in it and looks round for
// ten seconds (nobody shoots, nobody walks), hops from the bow to the dry bank before the stairs, and the boats stay there, each
// with its bow at the bank (BayPlaces.BoatEnd reads the place off the map). A boat is one mesh made here.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Core;
using WolfArena.Core.Rules.Bay;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Game.Bay
{
    /// <summary>The boats of one match.</summary>
    sealed class BayBoats : IDisposable
    {
        const float START = 30f, SEEN = 150f;
        const float STANDS = 0.75f;                               // m before the boat's middle: there he stands
        const float HOP_S = 0.7f, HOP_UP = 0.7f, HOP_MS = 8f;     // the hop: at least so long, so high, at most so fast

        readonly BayMap map;
        readonly float[] ends, hops;                              // of each landing: where its boat comes to rest, how long the hop is
        readonly Transform[] boats;
        readonly Mesh mesh;
        readonly Material wood, paint;

        public BayBoats(BayMap map, MotionWorld world, float river, Transform parent, int count)
        {
            this.map = map;
            ends = new float[map.Landings.Length];
            hops = new float[ends.Length];
            for (int i = 0; i < ends.Length; i++)
            {
                ends[i] = BayPlaces.BoatEnd(map.Landings[i], world, river);
                hops[i] = Mathf.Max(HOP_S, (ends[i] - STANDS - BayPlaces.ASHORE) / HOP_MS);
            }
            mesh = Hull();
            wood = Greybox.NewMaterial("Boat wood", new Color32(0x6E, 0x4E, 0x36, 255), true);
            paint = Greybox.NewMaterial("Boat paint", new Color32(0x0F, 0x8F, 0x86, 255), true);
            boats = new Transform[count];
            for (int i = 0; i < count; i++)
            {
                var go = new GameObject("Boat " + i);
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterials = new[] { wood, paint };
                r.shadowCastingMode = ShadowCastingMode.Off;
                boats[i] = go.transform;
            }
        }

        /// <summary>How far the hop off the boat of a landing has come `t` s after the start: 0 he stands in it, 1 he is ashore.</summary>
        public float Hop(int landing, double t) => Mathf.Clamp01((float)(t - (BayTown.BOATS_S - hops[landing])) / hops[landing]);

        /// <summary>Where a man stands `t` s after the start, the boat of his landing with him.</summary>
        public GVec3 At(int boat, int landing, double t, float water)
        {
            BaySpot l = map.Landings[landing];
            GVec3 way = BayPlaces.Out(l);
            float go = Mathf.Clamp01((float)(t / (BayTown.BOATS_S - hops[landing]))), far = Mathf.Lerp(START, ends[landing], 1f - (1f - go) * (1f - go) * (1f - 0.35f * go));
            float bob = Mathf.Sin((float)t * 1.7f + boat) * 0.045f;
            var at = new GVec3(l.X + way.x * far, water + bob, l.Z + way.z * far);
            Transform b = boats[boat];
            b.localPosition = GodotSpace.ToUnity(at);
            b.localRotation = Quaternion.Euler(Mathf.Sin((float)t * 1.3f + boat) * 1.2f, GodotSpace.YawToUnityDeg(l.Yaw + Mathf.PI), Mathf.Sin((float)t * 1.1f + 2f * boat) * 1.8f);
            var stands = new GVec3(at.x - way.x * STANDS, at.y + 0.22f, at.z - way.z * STANDS);
            float up = Hop(landing, t);
            if (up <= 0f)
                return stands;
            GVec3 p = stands + (BayPlaces.Ashore(l) - stands) * up;
            p.y += Mathf.Sin(up * Mathf.PI) * HOP_UP;
            return p;
        }

        /// <summary>The boats near `eye` are drawn; they lie on the water at the landings, and go under with the shore.</summary>
        public void Look(Vector3 eye, float water)
        {
            for (int i = 0; i < boats.Length; i++)
            {
                Vector3 p = boats[i].localPosition;
                bool near = (p - eye).sqrMagnitude < SEEN * SEEN;
                if (boats[i].gameObject.activeSelf != near)
                    boats[i].gameObject.SetActive(near);
                if (near && Mathf.Abs(p.y - water) > 0.06f)
                    boats[i].localPosition = new Vector3(p.x, water, p.z);
            }
        }

        // a country boat: five ribs from stern to bow, planks inside and out, a painted edge, two thwarts
        static Mesh Hull()
        {
            float[] z = { -2.3f, -1.5f, 0.2f, 1.7f, 2.7f }, half = { 0.42f, 0.78f, 0.85f, 0.6f, 0.05f }, low = { 0.12f, -0.12f, -0.16f, -0.08f, 0.5f }, top = { 0.62f, 0.46f, 0.42f, 0.55f, 0.98f };
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var woodT = new List<int>();
            var paintT = new List<int>();
            void Quad(List<int> to, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                Vector3 up = Vector3.Cross(b - a, c - a).normalized;
                int k = v.Count;
                v.Add(a); v.Add(b); v.Add(c); v.Add(d);
                for (int i = 0; i < 4; i++)
                    n.Add(up);
                to.Add(k); to.Add(k + 1); to.Add(k + 2); to.Add(k); to.Add(k + 2); to.Add(k + 3);
            }
            void Both(List<int> to, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                Quad(to, a, b, c, d);
                Quad(to, d, c, b, a);
            }
            for (int i = 0; i + 1 < z.Length; i++)
                foreach (float s in new[] { -1f, 1f })
                {
                    var a = new Vector3(s * half[i] * 0.55f, low[i], z[i]);
                    var b = new Vector3(s * half[i + 1] * 0.55f, low[i + 1], z[i + 1]);
                    var c = new Vector3(s * half[i + 1], top[i + 1], z[i + 1]);
                    var d = new Vector3(s * half[i], top[i], z[i]);
                    Vector3 rim = new Vector3(0f, -0.13f, 0f);
                    Both(woodT, a, b, c + rim, d + rim);
                    Both(paintT, d + rim, c + rim, c, d);
                    if (s > 0f)
                        Both(woodT, a, b, new Vector3(-b.x, b.y, b.z), new Vector3(-a.x, a.y, a.z));
                }
            Both(woodT, new Vector3(-0.42f, low[0], z[0]), new Vector3(0.42f, low[0], z[0]), new Vector3(0.42f, top[0], z[0]), new Vector3(-0.42f, top[0], z[0]));
            float bow = z[z.Length - 1] + 0.01f;                 // (the post that closes the bow)
            Both(paintT, new Vector3(-0.07f, 0.44f, bow), new Vector3(0.07f, 0.44f, bow), new Vector3(0.07f, 1.04f, bow), new Vector3(-0.07f, 1.04f, bow));
            foreach (float at in new[] { -1.35f, 1.15f })
                Both(woodT, new Vector3(-0.72f, 0.3f, at), new Vector3(-0.72f, 0.3f, at + 0.34f), new Vector3(0.72f, 0.3f, at + 0.34f), new Vector3(0.72f, 0.3f, at));
            var m = new Mesh { name = "Bay boat", subMeshCount = 2 };
            m.SetVertices(v);
            m.SetNormals(n);
            m.SetTriangles(woodT, 0);
            m.SetTriangles(paintT, 1);
            m.RecalculateBounds();
            return m;
        }

        public void Dispose()
        {
            UnityEngine.Object.Destroy(mesh);
            UnityEngine.Object.Destroy(wood);
            UnityEngine.Object.Destroy(paint);
        }
    }

    public sealed partial class BayMatch
    {
        BayBoats boats;

        // everybody in his boat, the boats on their way
        void Boats()
        {
            if (boats == null)
                boats = new BayBoats(World.Map, Motion, (float)Water.Level(BayPlaces.RIVER), transform, BayTown.MEN);
            float water = (float)Water.Level(BayPlaces.RIVER);
            for (int i = 0; i < bodies.Length; i++)
            {
                if (bodies[i] == null)
                    continue;
                BayMan m = Town.Men[i];
                m.At = boats.At(i, m.Landing, Town.Clock, water);
                bodies[i].F.BayCarry(m.At, FighterMotionDt);
            }
            TurnInland();
            Vector3 eye = You.transform.localPosition;
            boats.Look(eye, water);
        }

        double hopFrom, hopSet;
        bool hopHis;

        // in the hop the camera turns to the land; the thumb that moves it has it at once
        void TurnInland()
        {
            double up = boats.Hop(Me.Landing, Town.Clock), now = You.AimYaw;
            if (up <= 0.0)
            {
                hopFrom = hopSet = now;
                hopHis = false;
                return;
            }
            hopHis |= Math.Abs(GMath.AngleDifference(hopSet, now)) > 0.001;
            if (hopHis)
                return;
            double inland = World.Map.Landings[Me.Landing].Yaw + Math.PI;
            You.AimYaw = hopSet = hopFrom + GMath.AngleDifference(hopFrom, inland) * up * up * (3.0 - 2.0 * up);
        }

        const double FighterMotionDt = Core.Rules.Motion.FighterMotion.Dt;

        // the landings: everybody is free
        void Ashore()
        {
            You.Frozen = false;
            for (int i = 1; i < bodies.Length; i++)
                if (bodies[i] != null)
                    bodies[i].Bot.Frozen = false;
            modesIn = 0.0;
            Hud?.ShowCenter("GO", 1.4f, Cream, 84, "FIND A GUN");
        }
    }
}
