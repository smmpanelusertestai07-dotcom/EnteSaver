// MONSOON BAY's finished things and plants on the screen (made and placed by LoneWolfArena/tools/map/bay/props): the landmark of each
// place, carts, stalls, boats, sacks, and the palms, reeds and rice round them. BayWorld builds the ground and the houses and leaves
// out the shapes that have a finished form here.
// HOW IT STAYS LIGHT. Every thing has three forms. At hand its whole form, from a small stock of renderers that move to the nearest
// things; from there its far form, all things of a cell drawn as one; beyond that a few cards, a quarter of the map drawn as one with
// the far forms of the plants. What is as small as grass (reeds, stones) has one form, drawn by fields, and ends where the grass ends.
// The corners know the middle of their own thing, so the picture chip itself leaves out what another form shows (BayProps.shader,
// _BayEye), and four times a second is enough for the rest. LOW has no whole forms: there the stock shows the far forms of the
// nearest things and the cards begin right behind them.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Core;
using WolfArena.Core.Rules.Bay;

namespace WolfArena.Game.Bay
{
    public sealed class BayProps : IDisposable
    {
        internal const string FOLDER = "Art/map/bay/props/";

        // by level: LOW, MEDIUM, HIGH, EXTREME, in m from the thing's middle (a big thing reaches up to four times as far)
        public static readonly float[] HAND = { 24f, 13f, 19f, 27f };         // the form at hand: on LOW the far one, else the whole one
        public static readonly float[] CARD = { 0f, 42f, 56f, 74f };          // from here on its cards (LOW: where the form at hand ends)
        public static readonly float[] PLANT = { 0f, 17f, 25f, 36f };         // the whole form of a palm or a tree
        public static readonly float[] SMALL = { 40f, 55f, 75f, 100f };       // rice, reeds, grass, lotus and stones: nothing beyond

        public const int STOCK = 24;                                         // forms at hand at the same time
        const float CELL = 50f, FIELD = 80f, QUARTER = 200f, ALL = 1000f;    // what stands side by side is drawn as one, m: things, small plants, what is far away, landmarks
        const float SPAN = 64f, WIDE = 210f;                                 // a mesh's corners are kept as parts of this, m: a cell, the whole map

        /// <summary>One corner, twenty bytes: the place (and how far the wind moves it), the light side (and how much farther its
        /// distances reach, below 0 for a plant), the place in the picture, the middle of its thing on the map.</summary>
        [StructLayout(LayoutKind.Sequential)]
        struct Corner
        {
            public short X, Y, Z, Sway;
            public sbyte Nx, Ny, Nz, Reach;
            public ushort U, V, Mx, Mz;
        }

        static readonly VertexAttributeDescriptor[] LAYOUT =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.SNorm16, 4),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.UNorm16, 2),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.UNorm16, 2),
        };

        /// <summary>The light of the land, so that a thing and the house beside it stand in the same evening.</summary>
        public static readonly string[] LIGHT = { "_Up", "_Side", "_Down", "_Sun", "_SunWay" };
        static readonly int EyeId = Shader.PropertyToID("_BayEye"), RangeId = Shader.PropertyToID("_Range");

        /// <summary>What is drawn as one: a kind of form and the things of one cell.</summary>
        sealed class Lot
        {
            public readonly List<int> Stands = new List<int>();
            public int Corners, Triangles;
        }

        enum Set { ThingFar, Landmark, Wide, Plant, Grass, Stone }

        struct Shown
        {
            public MeshRenderer Renderer;
            public Set Set;
            public float X, Z, Reach, Times;                                 // its middle, how far its things stand from there, the reach of the biggest
        }

        public readonly BayPropList List;
        public readonly BayStands Stands;
        readonly bool[] taken, here;                 // by shape of the map; by stand
        readonly float[] reach;                      // by stand: 1 for a small thing, up to 4 for a landmark
        readonly List<Shown> shown = new List<Shown>();
        readonly List<UnityEngine.Object> made = new List<UnityEngine.Object>();
        readonly List<int> things = new List<int>(); // the stands that have a form at hand
        readonly Mesh[,] hand;                       // by form (0 whole, 1 far) and thing, made when a level first shows it
        readonly MeshRenderer[] stock = new MeshRenderer[STOCK];
        readonly MeshFilter[] stockMesh = new MeshFilter[STOCK];
        readonly int[] holds = new int[STOCK];       // which stand a renderer of the stock shows, -1: none
        readonly int[] slotOf;                       // by stand: its place in the stock, -1: none
        readonly int[] nearest = new int[STOCK + 1];
        readonly float[] nearestAt = new float[STOCK + 1];
        Material far, landmark, wide, plant, small, stone, handThing;
        GameObject root;
        int level = 2;
        float handTo;                                // how far the forms at hand reach this time

        BayProps(BayMap map, BayPropList list, BayStands stands)
        {
            List = list;
            Stands = stands;
            taken = stands.Taken(map);
            here = stands.Here(map, list);
            reach = new float[stands.All.Length];
            slotOf = new int[reach.Length];
            hand = new Mesh[2, list.Things.Length];
            for (int i = 0; i < reach.Length; i++)
            {
                BayStand s = stands.All[i];
                BayThing t = list.Things[s.Thing];
                float size = Mathf.Max(Mathf.Max((t.MaxX - t.MinX) * s.SizeX, (t.MaxZ - t.MinZ) * s.SizeZ), (t.MaxY - t.MinY) * s.SizeY);
                reach[i] = t.Plant ? 1f : Mathf.Clamp(size / 3.2f, 1f, 4f);
                slotOf[i] = -1;
                if (!t.Plant && here[i] && !OneForm(t))
                    things.Add(i);
            }
            Array.Fill(holds, -1);
        }

        /// <summary>The things for this map; null when there are none or when their list was made for another shape of it (then the
        /// map shows its own plain ones; LoneWolfArena/tools/map/bay/props/place.py makes the list again).</summary>
        public static BayProps Load(BayMap map)
        {
            var list = Resources.Load<TextAsset>(FOLDER + "things");
            var stands = Resources.Load<TextAsset>(FOLDER + "stands");
            if (list == null || stands == null)
                return null;
            var s = new BayStands(stands.bytes);
            if (s.MapKey != BayStands.Key(map))
            {
                Debug.LogWarning("WolfArena: the bay's things were placed for another map, run tools/map/bay/props/place.py");
                return null;
            }
            var all = new BayProps(map, new BayPropList(list.bytes), s);
            Resources.UnloadAsset(list);                                     // (both are read: their files leave the memory)
            Resources.UnloadAsset(stands);
            return all;
        }

        /// <summary>Whether a finished form is drawn in place of this shape of the map.</summary>
        public bool Takes(int shape) => taken[shape];

        /// <summary>Whether this stand is drawn (a solid thing only when the map holds its body).</summary>
        public bool IsHere(int stand) => here[stand];

        /// <summary>All of them at once.</summary>
        public void Build(Transform parent, Material land)
        {
            foreach (float _ in Parts(parent, land)) { }
        }

        /// <summary>One lot of things after the other: after each how much is done (0..1).</summary>
        public IEnumerable<float> Parts(Transform parent, Material land)
        {
            root = new GameObject("Things") { layer = Layers.World };
            root.transform.SetParent(parent, false);
            var paint = Resources.Load<Texture2D>(FOLDER + "props");
            var leaves = Resources.Load<Texture2D>(FOLDER + "plants");
            Material Of(string name, bool cut)
            {
                var m = new Material(Resources.Load<Shader>(FOLDER + "BayProps")) { name = name, renderQueue = cut ? (int)RenderQueue.AlphaTest : (int)RenderQueue.Geometry };
                made.Add(m);
                m.mainTexture = cut ? leaves : paint;
                m.SetFloat("_Cull", (float)(cut ? CullMode.Off : CullMode.Back));
                if (cut)
                    m.EnableKeyword("_LEAVES");
                foreach (string v in LIGHT)
                    if (land.HasVector(v))
                        m.SetVector(v, land.GetVector(v));
                return m;
            }
            far = Of("Bay things", false);
            landmark = Of("Bay landmarks", false);
            handThing = Of("Bay things at hand", false);
            wide = Of("Bay far plants", true);
            plant = Of("Bay plants", true);
            small = Of("Bay grass", true);
            stone = Of("Bay stones", false);
            var lots = new Dictionary<int, Lot>[6];
            for (int i = 0; i < lots.Length; i++)
                lots[i] = new Dictionary<int, Lot>();
            void Add(Set set, int stand, float cell, in BayThingForm f)
            {
                BayStand s = Stands.All[stand];
                int key = (int)((s.X + 400f) / cell) + 1000 * (int)((s.Z + 400f) / cell);
                if (!lots[(int)set].TryGetValue(key, out Lot lot))
                    lots[(int)set][key] = lot = new Lot();
                lot.Stands.Add(stand);
                lot.Corners += f.Corners;
                lot.Triangles += f.Triangles;
            }
            for (int i = 0; i < here.Length; i++)
            {
                if (!here[i])
                    continue;
                BayThing t = List.Things[Stands.All[i].Thing];
                if (OneForm(t))
                    Add(t.Plant ? Set.Grass : Set.Stone, i, FIELD, t.Near);
                else if (!t.Plant && t.Afar.Triangles == 0)
                    Add(Set.Landmark, i, ALL, t.Far);
                else if (!t.Plant)
                {
                    Add(Set.ThingFar, i, CELL, t.Far);
                    Add(Set.Wide, i, QUARTER, t.Afar);
                }
                else
                {
                    Add(Set.Plant, i, CELL, t.Near);
                    Add(Set.Wide, i, QUARTER, t.Far);
                }
            }
            float all = 0f, ready = 0f;
            foreach (var set in lots)
                all += set.Count;
            yield return 0.02f;
            var corners = new NativeArray<Corner>(0, Allocator.Persistent);  // (they live over several pictures)
            var numbers = new NativeArray<int>(0, Allocator.Persistent);
            try
            {
                for (int set = 0; set < lots.Length; set++)
                    foreach (var lot in lots[set])
                    {
                        Show((Set)set, lot.Key, lot.Value, ref corners, ref numbers);
                        yield return 0.02f + 0.96f * ++ready / all;
                    }
            }
            finally
            {
                corners.Dispose();
                numbers.Dispose();
            }
            for (int i = 0; i < STOCK; i++)
            {
                stock[i] = Renderer("At hand " + i, handThing);
                stockMesh[i] = stock[i].GetComponent<MeshFilter>();
                stock[i].enabled = false;
            }
            ApplyQuality(level);
        }

        // what is as small as grass
        static bool OneForm(BayThing t) => t.Near.Triangles == t.Far.Triangles;
        BayThingForm Form(Set set, BayThing t) => set == Set.Wide ? (t.Plant ? t.Far : t.Afar) : set == Set.Plant || set == Set.Grass || set == Set.Stone ? t.Near : t.Far;

        MeshRenderer Renderer(string name, Material m)
        {
            var go = new GameObject(name) { layer = Layers.World };
            go.transform.SetParent(root.transform, false);
            go.AddComponent<MeshFilter>();
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return r;
        }

        void Show(Set set, int key, Lot lot, ref NativeArray<Corner> corners, ref NativeArray<int> numbers)
        {
            float x0 = float.MaxValue, z0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
            foreach (int i in lot.Stands)
            {
                BayStand s = Stands.All[i];
                x0 = Mathf.Min(x0, s.X);
                x1 = Mathf.Max(x1, s.X);
                z0 = Mathf.Min(z0, -s.Z);
                z1 = Mathf.Max(z1, -s.Z);
                y0 = Mathf.Min(y0, s.Y);
            }
            var at = new Vector3((x0 + x1) * 0.5f, y0, (z0 + z1) * 0.5f);
            MeshRenderer r = Renderer(set + " " + key, set == Set.ThingFar ? far : set == Set.Landmark ? landmark : set == Set.Wide ? wide : set == Set.Plant ? plant : set == Set.Stone ? stone : small);
            r.transform.localPosition = at;
            float span = set == Set.Landmark || set == Set.Wide ? WIDE : SPAN;
            r.transform.localScale = new Vector3(span, span, span);
            Room(ref corners, lot.Corners);
            Room(ref numbers, lot.Triangles * 3);
            int c = 0, n = 0;
            float most = 0f, times = 1f;
            foreach (int i in lot.Stands)
            {
                BayThingForm f = Form(set, List.Things[Stands.All[i].Thing]);
                Put(corners, ref c, numbers, ref n, f, Stands.All[i], at, span, reach[i], List.Things[Stands.All[i].Thing].Plant);
                most = Mathf.Max(most, Mathf.Sqrt((Stands.All[i].X - at.x) * (Stands.All[i].X - at.x) + (-Stands.All[i].Z - at.z) * (-Stands.All[i].Z - at.z)));
                times = Mathf.Max(times, reach[i]);
            }
            r.GetComponent<MeshFilter>().sharedMesh = Made(r.name, corners, c, numbers, n);
            shown.Add(new Shown { Renderer = r, Set = set, X = at.x, Z = at.z, Reach = most, Times = times });
        }

        static void Room<T>(ref NativeArray<T> a, int n) where T : struct
        {
            if (a.Length >= n)
                return;
            a.Dispose();
            a = new NativeArray<T>(n + n / 4, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
        }

        // one form of one thing into the lists, turned and set where it stands, seen from `at`
        void Put(NativeArray<Corner> corners, ref int c, NativeArray<int> numbers, ref int n, in BayThingForm f, in BayStand s, Vector3 at, float span, float far, bool isPlant)
        {
            float cos = Mathf.Cos(s.Yaw), sin = Mathf.Sin(s.Yaw), k = 32767f / span;
            var mx = (ushort)Mathf.RoundToInt((s.X + BayMap.HALF) / (2f * BayMap.HALF) * 65535f);
            var mz = (ushort)Mathf.RoundToInt((-s.Z + BayMap.HALF) / (2f * BayMap.HALF) * 65535f);
            int part = Mathf.RoundToInt((far - 1f) / 3f * 127f);
            var reached = (sbyte)(isPlant ? -Mathf.Max(part, 1) : part);
            int first = c;
            for (int i = 0; i < f.Corners; i++)
            {
                List.Corner(f, i, out GVec3 p, out GVec3 l, out byte sway, out ushort u, out ushort v);
                float x = p.x * s.SizeX, z = p.z * s.SizeZ;
                corners[c++] = new Corner
                {
                    X = Short((s.X + x * cos - z * sin - at.x) * k), Y = Short((s.Y + p.y * s.SizeY - at.y) * k), Z = Short((-s.Z + x * sin + z * cos - at.z) * k),
                    Sway = (short)(isPlant ? sway * 128 : 0), Nx = (sbyte)Mathf.RoundToInt((l.x * cos - l.z * sin) * 127f), Ny = (sbyte)Mathf.RoundToInt(l.y * 127f),
                    Nz = (sbyte)Mathf.RoundToInt((l.x * sin + l.z * cos) * 127f), Reach = reached, U = u, V = v, Mx = mx, Mz = mz,
                };
            }
            for (int i = 0; i < f.Triangles * 3; i++)
                numbers[n++] = first + List.Index(f, i);
        }

        static short Short(float v) => (short)Mathf.RoundToInt(Mathf.Clamp(v, -32767f, 32767f));

        Mesh Made(string name, NativeArray<Corner> corners, int c, NativeArray<int> numbers, int n)
        {
            var m = new Mesh { name = "Bay " + name };
            made.Add(m);
            var min = new Vector3(short.MaxValue, short.MaxValue, short.MaxValue);
            Vector3 max = -min;
            for (int i = 0; i < c; i++)
            {
                var p = new Vector3(corners[i].X, corners[i].Y, corners[i].Z);
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
            }
            const MeshUpdateFlags QUIET = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers;
            m.SetVertexBufferParams(c, LAYOUT);
            m.SetVertexBufferData(corners, 0, 0, c, 0, QUIET);
            if (c > 65535)
            {
                m.SetIndexBufferParams(n, IndexFormat.UInt32);
                m.SetIndexBufferData(numbers, 0, 0, n, QUIET);
            }
            else
            {
                var few = new NativeArray<ushort>(n, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
                for (int i = 0; i < n; i++)
                    few[i] = (ushort)numbers[i];
                m.SetIndexBufferParams(n, IndexFormat.UInt16);
                m.SetIndexBufferData(few, 0, 0, n, QUIET);
                few.Dispose();
            }
            m.subMeshCount = 1;
            var room = new Bounds();
            room.SetMinMax(min / 32767f, max / 32767f);
            m.SetSubMesh(0, new SubMeshDescriptor(0, n) { vertexCount = c, bounds = room }, QUIET);
            m.bounds = room;
            m.UploadMeshData(true);
            return m;
        }

        /// <summary>LOW, MEDIUM, HIGH, EXTREME: how far each form reaches.</summary>
        public void ApplyQuality(int g)
        {
            level = Mathf.Clamp(g, 0, 3);
            if (root == null)
                return;
            for (int k = 0; k < STOCK; k++)
                Free(k);
            foreach (int i in things)
                if (AtHand(i))
                    Hand(Stands.All[i].Thing);
            float none = 1e9f, tree = PLANT[level];
            handThing.SetVector(RangeId, new Vector4(0f, 0f, none));
            plant.SetVector(RangeId, new Vector4(0f, 0f, tree));
            small.SetVector(RangeId, new Vector4(0f, 0f, SMALL[level]));
            stone.SetVector(RangeId, new Vector4(0f, 0f, SMALL[level]));
            Reach(0f);
        }

        // where one form ends and the next begins; the forms at hand end at `to`
        void Reach(float to)
        {
            handTo = to;
            float card = level == 0 ? to : CARD[level];
            far.SetVector(RangeId, new Vector4(to, 0f, card));
            wide.SetVector(RangeId, new Vector4(card, PLANT[level], 1e9f));
            landmark.SetVector(RangeId, new Vector4(level == 0 ? 0f : to, 0f, 1e9f));
        }

        // whether a thing is shown by the stock when it is near: on LOW a landmark's far form is there anyway
        bool AtHand(int stand) => level > 0 || List.Things[Stands.All[stand].Thing].Afar.Triangles > 0;

        // the form at hand of a thing as a mesh of its own, round its foot
        Mesh Hand(int thing)
        {
            int form = level == 0 ? 1 : 0;
            if (hand[form, thing] != null)
                return hand[form, thing];
            BayThingForm f = form == 0 ? List.Things[thing].Near : List.Things[thing].Far;
            var corners = new NativeArray<Corner>(f.Corners, Allocator.Temp);
            var numbers = new NativeArray<int>(f.Triangles * 3, Allocator.Temp);
            int c = 0, n = 0;
            Put(corners, ref c, numbers, ref n, f, new BayStand { SizeX = 1f, SizeY = 1f, SizeZ = 1f }, Vector3.zero, SPAN, 1f, false);
            hand[form, thing] = Made(List.Things[thing].Name, corners, c, numbers, n);
            corners.Dispose();
            numbers.Dispose();
            return hand[form, thing];
        }

        /// <summary>Four times a second, from where the camera is: the nearest things get their whole form, what is out of sight
        /// costs nothing.</summary>
        public void Near(Vector3 eye)
        {
            if (root == null)
                return;
            Shader.SetGlobalVector(EyeId, new Vector4(eye.x, eye.z, 0f, 0f));
            float to = Stock(eye.x, eye.z);
            if (to != handTo)
                Reach(to);
            for (int i = 0; i < shown.Count; i++)
            {
                Shown s = shown[i];
                float end = s.Set == Set.ThingFar ? CARD[level] * s.Times : s.Set == Set.Plant ? PLANT[level] : s.Set == Set.Grass || s.Set == Set.Stone ? SMALL[level] : 1e6f;
                float dx = s.X - eye.x, dz = s.Z - eye.z, r = end + s.Reach;
                bool on = end > 0f && dx * dx + dz * dz < r * r;
                if (s.Renderer.enabled != on)
                    s.Renderer.enabled = on;
            }
        }

        // the stock of forms at hand moves to the nearest things; the answer: how far they reach now
        float Stock(float x, float z)
        {
            float to = HAND[level];
            int n = 0;
            foreach (int i in things)
            {
                BayStand s = Stands.All[i];
                float mx = Middle(s.X) - x, mz = Middle(-s.Z) - z, d = Mathf.Sqrt(mx * mx + mz * mz) / Reached(i);
                if (d >= to || (n > STOCK && d >= nearestAt[STOCK]) || !AtHand(i))
                    continue;
                int k = Mathf.Min(n, STOCK);
                for (; k > 0 && nearestAt[k - 1] > d; k--)
                {
                    nearestAt[k] = nearestAt[k - 1];
                    nearest[k] = nearest[k - 1];
                }
                nearestAt[k] = d;
                nearest[k] = i;
                n = Mathf.Min(n + 1, STOCK + 1);
            }
            if (n > STOCK)
            {
                n = STOCK;                                                   // more than the stock holds: the forms at hand reach less far this time
                to = nearestAt[STOCK];
            }
            for (int k = 0; k < STOCK; k++)
                if (holds[k] >= 0 && !Among(holds[k], n))
                    Free(k);
            int free = 0;
            for (int k = 0; k < n; k++)
            {
                int i = nearest[k];
                if (slotOf[i] >= 0)
                    continue;
                while (holds[free] >= 0)
                    free++;
                BayStand s = Stands.All[i];
                holds[free] = i;
                slotOf[i] = free;
                stockMesh[free].sharedMesh = Hand(s.Thing);
                Transform t = stock[free].transform;
                t.localPosition = new Vector3(s.X, s.Y, -s.Z);
                t.localRotation = Quaternion.Euler(0f, -s.Yaw * Mathf.Rad2Deg, 0f);
                t.localScale = new Vector3(s.SizeX * SPAN, s.SizeY * SPAN, s.SizeZ * SPAN);
                stock[free].enabled = true;
            }
            return to;
        }

        void Free(int k)
        {
            if (holds[k] < 0)
                return;
            slotOf[holds[k]] = -1;
            holds[k] = -1;
            stock[k].enabled = false;
        }

        bool Among(int stand, int n)
        {
            for (int k = 0; k < n; k++)
                if (nearest[k] == stand)
                    return true;
            return false;
        }

        // the numbers as the corners carry them, so that both sides of the change see the same distance
        static float Middle(float v) => Mathf.RoundToInt((v + BayMap.HALF) / (2f * BayMap.HALF) * 65535f) / 65535f * 400f - 200f;
        float Reached(int stand) => 1f + 3f * (Mathf.RoundToInt((reach[stand] - 1f) / 3f * 127f) / 127f);

        public void Dispose()
        {
            foreach (UnityEngine.Object o in made)
                if (o != null)
                    UnityEngine.Object.Destroy(o);
            made.Clear();
            if (root != null)
                UnityEngine.Object.Destroy(root);
            root = null;
        }
    }
}
