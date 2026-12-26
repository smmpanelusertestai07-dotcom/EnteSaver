// MONSOON BAY's water as it is seen: the river, the canals and the nine places are flat planes that stand at BayWater's levels;
// a gate, a bank, a bridge or the loose crates sink and are gone when their time comes, for the eye, the body and the bullet.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Core;
using WolfArena.Core.Rules.Bay;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Game.Bay
{
    public sealed class BayWaterView : IDisposable
    {
        const float SINK_S = 1.4f, SINK_M = 6f;

        struct Going { public Transform What; public float Age; }

        readonly BayWorld world;
        readonly BayWater water;
        readonly MotionWorld motion;
        readonly Transform river, shore, between, canals;
        readonly Transform[] places = new Transform[BayPlaces.FIELDS];
        readonly GVec2[][] corners;
        readonly bool[] gone;
        readonly List<Going> going = new List<Going>(32);
        readonly List<Mesh> made = new List<Mesh>();

        public BayWaterView(BayWorld world, BayWater water, MotionWorld motion)
        {
            this.world = world;
            this.water = water;
            this.motion = motion;
            gone = new bool[world.Map.Groups.Length];
            river = world.Root.transform.Find("River");
            canals = world.Root.transform.Find("Canals");
            Material look = river.GetComponent<MeshRenderer>().sharedMaterial;
            GVec2[][] c = corners = new GVec2[BayPlaces.FIELDS][];
            for (int f = 0; f < c.Length; f++)
                c[f] = BayPlaces.Corners(world.Map, f);
            var at = new List<Vector3>();
            for (int f = 0; f < c.Length; f++)
            {
                if (f % 3 < 2)
                    Four(at, c[f][1], c[f + 1][0], c[f + 1][3], c[f][2]);
                if (f < 6)
                    Four(at, c[f][3], c[f][2], c[f + 3][1], c[f + 3][0]);
                if (f % 3 < 2 && f < 6)
                    Four(at, c[f][2], c[f + 1][3], c[f + 4][0], c[f + 3][1]);
            }
            between = Plane("Water between", at, look);
            at.Clear();
            GVec2[] line = BayPlaces.Outline(world.Map);
            for (int i = 0; i < line.Length; i++)
            {
                GVec2 a = line[i], b = line[(i + 1) % line.Length];
                Four(at, new GVec2(a.x * 1.2f, a.y * 1.2f), new GVec2(b.x * 1.2f, b.y * 1.2f), b, a);
            }
            shore = Plane("Water on the shore", at, look);
            for (int f = 0; f < places.Length; f++)
            {
                at.Clear();
                Four(at, c[f][0], c[f][1], c[f][2], c[f][3]);
                places[f] = Plane("Water in place " + f, at, look);
                places[f].gameObject.SetActive(false);
            }
            Frame(0f);
        }

        /// <summary>A place's four corners (x, z of the map), clockwise from the north-west.</summary>
        public GVec2[] Corners(int field) => corners[field];

        // four corners (x, z of the map), clockwise from above
        static void Four(List<Vector3> at, GVec2 a, GVec2 b, GVec2 c, GVec2 d)
        {
            at.Add(new Vector3(a.x, 0f, -a.y)); at.Add(new Vector3(b.x, 0f, -b.y)); at.Add(new Vector3(c.x, 0f, -c.y)); at.Add(new Vector3(d.x, 0f, -d.y));
        }

        Transform Plane(string name, List<Vector3> at, Material look)
        {
            var tri = new int[at.Count / 4 * 6];
            for (int q = 0, i = 0; q < at.Count; q += 4)
            {
                bool up = Vector3.Cross(at[q + 1] - at[q], at[q + 2] - at[q]).y > 0f;
                tri[i++] = q; tri[i++] = up ? q + 1 : q + 2; tri[i++] = up ? q + 2 : q + 1;
                tri[i++] = q; tri[i++] = up ? q + 2 : q + 3; tri[i++] = up ? q + 3 : q + 2;
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(at);
            mesh.SetTriangles(tri, 0);
            mesh.UploadMeshData(true);
            made.Add(mesh);
            var go = new GameObject(name) { layer = Layers.World };
            go.transform.SetParent(world.Root.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = look;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go.transform;
        }

        /// <summary>The planes at their levels, and what sinks a little deeper.</summary>
        public void Frame(float dt)
        {
            Stand(river, water.Level(BayPlaces.RIVER));
            Stand(shore, water.Level(BayPlaces.RIVER));
            Stand(between, water.Level(BayPlaces.CANALS));
            bool over = canals == null || water.Level(BayPlaces.CANALS) > BayWater.CANAL + 0.01f;
            if (between.gameObject.activeSelf != over)           // (until the river comes in the map's own canals are seen: they run out into it)
            {
                between.gameObject.SetActive(over);
                if (canals != null)
                    canals.gameObject.SetActive(!over);
            }
            for (int f = 0; f < places.Length; f++)
            {
                bool wet = water.Broken(f);
                if (places[f].gameObject.activeSelf != wet)
                    places[f].gameObject.SetActive(wet);
                if (wet)
                    Stand(places[f], water.Level(f));
            }
            for (int i = going.Count - 1; i >= 0; i--)
            {
                Going g = going[i];
                g.Age += dt;
                if (g.Age >= SINK_S)
                {
                    g.What.gameObject.SetActive(false);
                    going.RemoveAt(i);
                    continue;
                }
                float s = g.Age / SINK_S;
                g.What.localPosition = new Vector3(0f, -SINK_M * s * s, 0f);
                going[i] = g;
            }
        }

        static void Stand(Transform plane, float y)
        {
            Vector3 p = plane.localPosition;
            if (Mathf.Abs(p.y - y) < 0.002f)
                return;
            p.y = y;
            plane.localPosition = p;
        }

        /// <summary>Takes away what the clock says is gone: at once for bodies and bullets, sinking for the eye. True: something went.</summary>
        public bool TakeAway()
        {
            bool any = false;
            for (int g = 1; g < gone.Length; g++)
            {
                if (gone[g] || !water.Gone(g))
                    continue;
                gone[g] = any = true;
                BayShape[] shapes = world.Map.Shapes;
                for (int i = 0; i < shapes.Length; i++)
                    if (shapes[i].Group == g && world.Slots[i] >= 0)
                        motion.SetSolid(world.Slots[i], false);
                Transform body = world.Root.transform.Find("Body " + -g);
                if (body != null)
                    body.gameObject.SetActive(false);
                Sink("Piece " + -g);
                Sink("Small " + -g);
            }
            return any;
        }

        void Sink(string name)
        {
            Transform t = world.Root.transform.Find(name);
            if (t != null)
                going.Add(new Going { What = t });
        }

        public void Dispose()
        {
            foreach (Mesh m in made)
                if (m != null)
                    UnityEngine.Object.Destroy(m);
            made.Clear();
        }
    }
}
