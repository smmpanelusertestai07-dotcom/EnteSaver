// MONSOON BAY as the player sees it: the map file's shapes (about 25,000) joined into pieces of 72 x 72 m, one mesh a piece, and
// pieces of 50 m with the small things (wires, rails, lamps, signs) and the finest (goods, handles, flowers), which are drawn only
// near by. Sides that nobody can see are left out (tools/map/bay/faces.py finds them). The haze ends the view by the graphics level;
// behind it stand the tops of the nine landmarks and a far shore of low hills, so one always knows the way. The evening sun, its
// shadows, the wet and the lamps' light are painted into the ground's picture; clouds pass over it. From MEDIUM up it rains lightly
// and the leaves move. Solid shapes are one collider a piece; what a flood takes away has its own.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Core;
using WolfArena.Core.Rules.Bay;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game.World;

namespace WolfArena.Game.Bay
{
    public sealed class BayWorld : IMapBuilder, IDisposable
    {
        public const float PIECE = 72f, SMALL_PIECE = 50f, SIGHT = 620f;      // SIGHT: how far the far shore is drawn on every level
        public static readonly float[] FAR = { 120f, 180f, 260f, 260f };      // how far one sees on LOW, MEDIUM, HIGH, EXTREME
        public static readonly float[] SMALL = { 34f, 50f, 76f, 96f };        // how far the small things are drawn, to the nearest edge of their piece
        public static readonly float[] FINE = { 8f, 22f, 38f, 58f };          // and the finest, less than half a metre long (goods, handles, flowers)
        static readonly float[] TILE = { 2.4f, 1.1f, 1.4f, 1.8f, 1.7f, 2.6f, 2.4f, 2.2f, 2.6f, 1.8f, 1.7f, 1.15f, 1.6f, 1.2f, 1.2f, 2f, 2.2f, 1.25f };
        const int STAIRS = 16;                               // the grain of stone stairs: only on top of a way up, its sides are plain stone
        // the monsoon's evening: warm mist, slate-blue clouds, one bright band where the low sun stands behind the rain
        static readonly Color Haze = new Color32(0xBF, 0xCA, 0xCA, 255), SkyTop = new Color32(0x6A, 0x8F, 0xAE, 255), Band = new Color32(0xB4, 0x92, 0x58, 255),
            CloudLight = new Color32(0xE4, 0xE4, 0xDA, 255), CloudDark = new Color32(0x71, 0x87, 0x9A, 255);

        sealed class Piece
        {
            public readonly List<Vector3> At = new List<Vector3>(), Normal = new List<Vector3>();
            public readonly List<Color32> Paint = new List<Color32>();
            public readonly List<Vector4> Uv = new List<Vector4>();
            public readonly List<int> Tri = new List<int>();

            public void Clear()
            {
                At.Clear();
                Normal.Clear();
                Paint.Clear();
                Uv.Clear();
                Tri.Clear();
            }
        }

        // a corner as the graphics chip gets it: 28 bytes, where the plain lists would make 44
        [StructLayout(LayoutKind.Sequential)]
        struct Corner
        {
            public Vector3 At;
            public sbyte Nx, Ny, Nz, Nw;
            public Color32 Paint;
            public ushort U, V, Layer, Kind;
        }

        static readonly VertexAttributeDescriptor[] CORNER =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float16, 4)
        };

        public readonly BayMap Map;
        public readonly int[] Slots;                 // each shape's box in the movement's world (-1: none)
        readonly List<UnityEngine.Object> made = new List<UnityEngine.Object>();
        readonly List<(MeshRenderer small, Bounds place, bool fine)> small = new List<(MeshRenderer, Bounds, bool)>();
        readonly float[] cull = new float[32];
        Material land, water, distant, sky, drops;
        BayProps props;                              // the finished things and plants; null: the map shows its own plain ones
        BayGround ground;                            // what a bullet meets
        Func<Collider, int, Ground> groundOf;
        MeshRenderer rain;
        Camera camera;
        float turn;
        int level = 2;
        bool look, indoors;
        static readonly int NearId = Shader.PropertyToID("_Near");

        public BayWorld(BayMap map = null)
        {
            Map = map ?? new BayMap(Bytes("bay"));
            Slots = new int[Map.Shapes.Length];
        }

        /// <summary>What the map is made of, for who reads it beside the game before it is made (names in Resources).</summary>
        public static readonly string[] FILES =
        {
            "Art/map/bay/bay", "Art/map/bay/bay_detail", "Art/map/bay/bay_map", "Art/map/bay/bay_ground", BayProps.FOLDER + "things", BayProps.FOLDER + "stands",
            BayProps.FOLDER + "props", BayProps.FOLDER + "plants", BayProps.FOLDER + "BayProps", "BayWorld", "BayWater", "BaySky", "BayFar", "BayAir", "BayRain", "WaterRipple",
        };

        // a list of numbers; its file leaves the memory at once
        static byte[] Bytes(string name)
        {
            TextAsset file = Resources.Load<TextAsset>("Art/map/bay/" + name)
                ?? throw new InvalidOperationException("WolfArena: the big map's " + name + " is not in this build");
            byte[] all = file.bytes;
            Resources.UnloadAsset(file);
            return all;
        }

        public GameObject Root { get; private set; }
        public Light Sun { get; private set; }
        public Texture2D Picture { get; private set; }           // the map from above, north up
        public Texture2D MapPicture { get; private set; }        // the same with all that stands on it: the small map and the map page
        public string MapName => "MONSOON BAY";
        public Rect MapRect => new Rect(-BayMap.HALF, -BayMap.HALF, 2f * BayMap.HALF, 2f * BayMap.HALF);
        public Vector3 SpawnA => Spot(Map.Landings[7]);
        public float SpawnAYaw => Map.Landings[7].Yaw + Mathf.PI;
        public Vector3 SpawnB => Spot(Map.Landings[2]);
        public float SpawnBYaw => Map.Landings[2].Yaw + Mathf.PI;
        public Vector3 ZoneCenter => Vector3.zero;
        public float ZoneStartRadius => 1000f;
        public IReadOnlyList<Rect> Obstacles => Array.Empty<Rect>();
        public IReadOnlyList<Vector3> CoverPoints => Array.Empty<Vector3>();
        public void SetBarriers(bool on) { }
        public IReadOnlyList<Collider> BarrierBodies() => Array.Empty<Collider>();
        public int Pieces { get; private set; }
        public int Triangles { get; private set; }
        public int Corners { get; private set; }

        public static Vector3 Spot(BaySpot s) => new Vector3(s.X, s.Y + 0.05f, -s.Z);
        static Vector3 U(GVec3 v) => new Vector3(v.x, v.y, -v.z);

        public MotionWorld NewMotionWorld() => Map.NewWorld(Slots);

        /// <summary>The whole map at once.</summary>
        public void Build(Transform parent)
        {
            foreach (float _ in Parts(parent)) { }
        }

        /// <summary>The map made part after part, each as short as it can be: after each how much is done (0..1). Until the last it is not
        /// a map to stand on.</summary>
        public IEnumerable<float> Parts(Transform parent)
        {
            Root = new GameObject("Monsoon Bay") { layer = Layers.World };
            Root.transform.SetParent(parent, false);
            GameMaps.Style(WolfArena.Core.Rules.Map.Maps.First);     // (not the colours of the hall played before)
            MapLook.Apply();
            look = true;
            var sun = new GameObject("Sun") { layer = Layers.World };
            sun.transform.SetParent(Root.transform, false);
            sun.transform.rotation = Quaternion.Euler(42f, 128f, 0f);
            Sun = sun.AddComponent<Light>();
            Sun.type = LightType.Directional;
            Sun.color = new Color(1f, 0.93f, 0.8f);
            Sun.intensity = 0.9f;
            Sun.shadows = LightShadows.None;
            FighterFootShade.Sun = sun.transform.forward;            // (the land takes no shadow: each fighter has a flat one)
            Picture = Resources.Load<Texture2D>("Art/map/bay/bay_ground");
            MapPicture = Resources.Load<Texture2D>("Art/map/bay/bay_map");
            MapPicture.wrapMode = TextureWrapMode.Clamp;             // (past the edge its last colour, never the other bank)
            var grain = new Texture2DArray(256, 256, TILE.Length, TextureFormat.R8, true, true) { name = "Bay grain", wrapMode = TextureWrapMode.Repeat, anisoLevel = 2 };
            yield return 0.02f;
            byte[] px = Bytes("bay_detail");
            for (int i = 0; i < TILE.Length; i++)
                grain.SetPixelData(px, 0, i, (i < STAIRS ? i : i + 1) * 65536);
            grain.Apply(true, true);
            yield return 0.05f;
            land = Made(new Material(Resources.Load<Shader>("BayWorld")) { name = "Bay land" });
            land.SetTexture("_Detail", Made(grain));
            land.SetTexture("_Ground", Picture);
            land.SetVector("_Up", new Vector4(0.58f, 0.66f, 0.76f));             // (the ground picture's shadows hold the same numbers: make_bay.py, SHADE)
            land.SetVector("_Side", new Vector4(0.34f, 0.39f, 0.47f));
            land.SetVector("_Down", new Vector4(0.22f, 0.21f, 0.20f));
            land.SetVector("_Sun", new Vector4(1.15f, 0.99f, 0.76f));
            land.SetVector("_SunWay", -sun.transform.forward);
            water = Made(new Material(Resources.Load<Shader>("BayWater")) { name = "Bay water" });
            water.SetTexture("_Ripple", Resources.Load<Texture2D>("WaterRipple"));
            water.SetVector("_Mud", new Vector4(0.235f, 0.215f, 0.125f));
            water.SetVector("_Deep", new Vector4(0.085f, 0.105f, 0.062f));
            var clouds = new Texture2D(256, 256, TextureFormat.R8, true, true) { name = "Bay clouds", wrapMode = TextureWrapMode.Repeat };
            clouds.SetPixelData(px, 0, 16 * 65536);              // (the picture after the first sixteen grains)
            clouds.Apply(true, true);
            sky = Made(new Material(Resources.Load<Shader>("BaySky")) { name = "Bay sky" });
            sky.SetTexture("_Clouds", Made(clouds));
            sky.SetVector("_Haze", Haze.linear);
            sky.SetVector("_Top", SkyTop.linear);
            sky.SetVector("_Band", Band.linear);
            sky.SetVector("_Light", CloudLight.linear);
            sky.SetVector("_Dark", CloudDark.linear);
            Vector3 toward = -sun.transform.forward;
            toward.y = 0f;
            sky.SetVector("_SunWay", toward.normalized);
            RenderSettings.skybox = sky;
            foreach (Material wet in new[] { land, water })                      // the sky as a puddle, a canal and the river show it: overhead, low down, its clouds, the sun
            {
                wet.SetTexture("_Clouds", clouds);
                float much = wet == land ? 1f : 0.76f;                           // (moving water breaks the picture: it is darker than the sky)
                wet.SetVector("_WetHigh", SkyTop.linear * (0.8f * much));
                wet.SetVector("_WetLow", Haze.linear * (1.12f * much));
                wet.SetVector("_WetCloud", CloudLight.linear * (1.05f * much));
                wet.SetVector("_Glint", new Vector4(0.62f, 0.42f, 0.18f) * much);
            }
            water.SetVector("_SunWay", toward.normalized);
            props = BayProps.Load(Map);
            ground = new BayGround(props);
            Effects.GroundOf = groundOf = ground.Of;
            yield return 0.08f;
            foreach (float done in BuildPieces())
                yield return 0.08f + 0.67f * done;
            BuildWater();
            yield return 0.76f;
            BuildFar();
            yield return 0.78f;
            if (props != null)
                foreach (float done in props.Parts(Root.transform, land))
                    yield return 0.78f + 0.2f * done;
            BayPanes.Build(Root.transform, Map.Houses);
            yield return 0.985f;
            BuildAir(clouds);
            BuildRain();
            Paint();
        }

        T Made<T>(T o) where T : UnityEngine.Object
        {
            made.Add(o);
            return o;
        }

        // ------------------------------------------------------------------ the pieces

        // Two rounds: first which shapes each piece holds, then one piece after the other is put into the same lists. So a phone never
        // holds the whole town twice while it loads.
        IEnumerable<float> BuildPieces()
        {
            int n = (int)(2f * BayMap.HALF / PIECE) + 2;
            var big = new Dictionary<int, List<int>>();
            var little = new Dictionary<int, List<int>>();
            var solid = new Dictionary<int, List<int>>();
            int Wide(float x, float z, bool fine) => (fine ? 10000 : 5000) + (int)((x + 400f) / SMALL_PIECE) + 100 * (int)((z + 400f) / SMALL_PIECE);
            int Key(float x, float z) => Mathf.Clamp((int)((x + BayMap.HALF) / PIECE + 1f), 0, n - 1) + 100 * Mathf.Clamp((int)((z + BayMap.HALF) / PIECE + 1f), 0, n - 1);
            void Note(Dictionary<int, List<int>> d, int key, int i)
            {
                if (!d.TryGetValue(key, out var list))
                    d[key] = list = new List<int>();
                if (list.Count == 0 || list[list.Count - 1] != i)
                    list.Add(i);
            }
            var order = new int[Map.Shapes.Length];
            var top = new float[order.Length];
            for (int i = 0; i < order.Length; i++)
            {
                order[i] = i;
                top[i] = -(Map.Shapes[i].Cy + Map.Shapes[i].Hy);
            }
            Array.Sort(top, order);                              // the highest first: what they hide costs no pixel
            int seen = 0;
            foreach (int i in order)
            {
                if ((++seen & 1023) == 0)
                    yield return 0.1f * seen / order.Length;
                BayShape s = Map.Shapes[i];
                int kept = s.Group > 0 ? -s.Group : Key(s.Cx, s.Cz);                    // what a flood takes away: one piece a group
                if (s.Body(out _, out _, out _, out _, out _))
                    Note(solid, kept, i);
                if ((s.Flags & BayShape.HIDDEN) != 0 || s.Form >= BayForm.Smoke || (props != null && props.Takes(i)))
                    continue;
                if ((s.Flags & BayShape.GROUND) != 0)
                    Ground(s, (x, z) =>
                    {
                        Note(big, s.Group > 0 ? -s.Group : Key(x, z), i);
                        return null;
                    });
                else if ((s.Flags & BayShape.DETAIL) != 0 && s.Group == 0)                // (the small parts of what a flood takes go with it: one draw less for each)
                    Note(little, Wide(s.Cx, s.Cz, (s.Flags & BayShape.LAMP) == 0 && s.Form != BayForm.Wire && Mathf.Max(Mathf.Max(s.Hx, s.Hy), s.Hz) < 0.25f), i);
                else
                    Note(big, kept, i);
            }
            rooms = new Rooms(Map.Houses);
            var p = new Piece();
            void Fill(int key, List<int> shapes)
            {
                p.Clear();
                foreach (int i in shapes)
                {
                    BayShape s = Map.Shapes[i];
                    if ((s.Flags & BayShape.GROUND) != 0)
                    {
                        Ground(s, (x, z) => s.Group > 0 || Key(x, z) == key ? p : null);
                        continue;
                    }
                    int from = p.Uv.Count;
                    Draw(p, s);
                    if ((s.Flags & BayShape.LAMP) != 0)
                        for (int k = from; k < p.Uv.Count; k++)
                            p.Uv[k] += new Vector4(0f, 0f, 0f, 2f);
                }
            }
            float all = big.Count + little.Count + solid.Count, ready = 0f;
            foreach (var part in big)
            {
                Fill(part.Key, part.Value);
                Show("Piece ", part.Key, p);
                yield return 0.1f + 0.9f * ++ready / all;
            }
            foreach (var part in little)
            {
                Fill(part.Key, part.Value);
                bool fine = part.Key >= 10000;
                MeshRenderer r = Show(fine ? "Fine " : "Small ", part.Key, p);
                small.Add((r, r.bounds, fine));
                yield return 0.1f + 0.9f * ++ready / all;
            }
            rooms = null;
            foreach (var part in solid)
            {
                p.Clear();
                var kinds = new List<Ground>(part.Value.Count);
                foreach (int i in part.Value)
                    if (Map.Shapes[i].Body(out var c, out var h, out var x, out var y, out var z))
                    {
                        Box(p, Map.Shapes[i], U(c), h, U(x), U(y), U(z), false);
                        kinds.Add(ground.Of(Map.Shapes[i]));
                    }
                Mesh m = Made(new Mesh { name = "Bay body " + part.Key, indexFormat = IndexFormat.UInt32 });
                m.SetVertices(p.At);
                m.SetTriangles(p.Tri, 0);
                var body = Child("Body " + part.Key).AddComponent<MeshCollider>();
                body.sharedMesh = m;
                ground.Add(body, kinds.ToArray());
                yield return 0.1f + 0.9f * ++ready / all;
            }
        }

        GameObject Child(string name)
        {
            var go = new GameObject(name) { layer = Layers.World };
            go.transform.SetParent(Root.transform, false);
            return go;
        }

        MeshRenderer Show(string name, int key, Piece p)
        {
            Mesh m = Made(new Mesh { name = "Bay " + name + key, indexFormat = p.At.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 });
            int n = p.At.Count;
            var corners = new NativeArray<Corner>(n, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            Vector3 low = n > 0 ? p.At[0] : Vector3.zero, high = low;
            for (int i = 0; i < n; i++)
            {
                low = Vector3.Min(low, p.At[i]);
                high = Vector3.Max(high, p.At[i]);
                Vector3 normal = p.Normal[i];
                Vector4 uv = p.Uv[i];
                corners[i] = new Corner
                {
                    At = p.At[i], Nx = (sbyte)(normal.x * 127f), Ny = (sbyte)(normal.y * 127f), Nz = (sbyte)(normal.z * 127f), Paint = p.Paint[i],
                    U = Mathf.FloatToHalf(uv.x), V = Mathf.FloatToHalf(uv.y), Layer = Mathf.FloatToHalf(uv.z), Kind = Mathf.FloatToHalf(uv.w)
                };
            }
            m.SetVertexBufferParams(n, CORNER);
            m.SetVertexBufferData(corners, 0, 0, n);
            corners.Dispose();
            m.SetTriangles(p.Tri, 0);
            m.bounds = new Bounds((low + high) * 0.5f, high - low);   // (raw corners alone leave it empty: the piece would go out of view with the middle of the map)
            m.UploadMeshData(true);
            Corners += n;
            GameObject go = Child(name + key);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = land;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            Pieces++;
            Triangles += p.Tri.Count / 3;
            return r;
        }

        // which faces look into a room: they are lit by its lamp, warm above and dark at the foot, so a window shines from afar
        sealed class Rooms
        {
            const float CELL = 10f;
            readonly Dictionary<int, List<BayHouse>> near = new Dictionary<int, List<BayHouse>>();
            static int Key(float x, float z) => (int)((x + 400f) / CELL) + 100 * (int)((z + 400f) / CELL);

            public Rooms(BayHouse[] houses)
            {
                foreach (BayHouse h in houses)
                    for (int i = -1; i <= 1; i++)
                        for (int j = -1; j <= 1; j++)
                        {
                            int key = Key(h.X + i * CELL, h.Z + j * CELL);
                            if (!near.TryGetValue(key, out var list))
                                near[key] = list = new List<BayHouse>();
                            list.Add(h);
                        }
            }

            public bool Has(Vector3 p, float up)
            {
                if (!near.TryGetValue(Key(p.x, -p.z), out var list))
                    return false;
                foreach (BayHouse h in list)
                {
                    float x = p.x - h.X, z = -p.z - h.Z, c = Mathf.Cos(h.Yaw), s = Mathf.Sin(h.Yaw), y = p.y - h.Y, high = 3.05f * h.Floors;
                    if (y > -0.1f && y < high + (up < -0.2f ? 1.6f : -0.2f) && Mathf.Abs(x * c - z * s) < h.W * 0.5f - 0.1f && Mathf.Abs(x * s + z * c) < h.D * 0.5f - 0.1f)
                        return true;
                }
                return false;
            }
        }

        static Rooms rooms;

        static void Face(Piece p, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, Color32 paint, float low, float high, int layer, float u, float v, float ground = 0f, float from = 0f)
        {
            if (rooms != null && ground == 0f && rooms.Has((a + b + c + d) * 0.25f + n * 0.06f, n.y))
            {
                paint = new Color32(paint.r, (byte)(paint.g * 0.83f), (byte)(paint.b * 0.60f), 255);
                low *= 0.62f;
                high *= 0.86f;
            }
            int k = p.At.Count;                                  // a, b below, c, d above (b beside a, d beside c)
            p.At.Add(a); p.At.Add(b); p.At.Add(c); p.At.Add(d);
            byte lo = (byte)(low * 255f), hi = (byte)(high * 255f);
            for (int i = 0; i < 4; i++)
            {
                p.Normal.Add(n);
                p.Paint.Add(new Color32(paint.r, paint.g, paint.b, i < 2 ? lo : hi));
                p.Uv.Add(new Vector4((i & 1) == 0 ? 0f : u, i < 2 ? from : v, layer, ground));
            }
            bool right = Vector3.Dot(Vector3.Cross(b - a, c - a), n) > 0f;
            p.Tri.Add(k); p.Tri.Add(right ? k + 1 : k + 2); p.Tri.Add(right ? k + 2 : k + 1);
            if (c == d)                                          // (a gable, the slice of a round end: one triangle)
                return;
            p.Tri.Add(k + 2); p.Tri.Add(right ? k + 1 : k + 3); p.Tri.Add(right ? k + 3 : k + 1);
        }

        static void Box(Piece p, in BayShape s, Vector3 c, GVec3 h, Vector3 x, Vector3 y, Vector3 z, bool shade = true)
        {
            Vector3 X = x * h.x, Y = y * h.y, Z = z * h.z;
            var paint = new Color32(s.R, s.G, s.B, 255);
            int layer = s.Layer;
            float t = TILE[layer], lo = shade && h.y > 0.35f ? 0.62f : 0.9f, v = 2f * h.y / t;
            bool wall = shade && (s.Flags & BayShape.EAVE) != 0, foot = wall && h.y > 0.45f, head = wall && (h.y > 1f || !foot);      // (a wall's piece: its foot stands on the floor, its head carries the roof: those faces nobody sees)
            float cut = head ? 1f - Mathf.Min(0.55f / (2f * h.y), 0.9f) : 1f;                    // (the shadow of the roof: the last half metre darkens upward)
            void Side(Vector3 o, Vector3 w, Vector3 n, float wide)
            {
                Vector3 a = c + o - w, b = c + o + w, m = Y * (2f * cut - 1f);
                if (!head || wide < 0.2f)
                {
                    Face(p, a - Y, b - Y, a + Y, b + Y, n, paint, lo, head ? 0.7f : 1f, layer, 2f * wide / t, v);
                    return;
                }
                Face(p, a - Y, b - Y, a + m, b + m, n, paint, lo, 1f, layer, 2f * wide / t, v * cut);
                Face(p, a + m, b + m, a + Y, b + Y, n, paint, 1f, 0.58f, layer, 2f * wide / t, v, 0f, v * cut);
            }
            int hides = shade ? s.Hides : 0;                     // (what stands on the ground or against a wall: a body's box is whole)
            if ((hides & 1) == 0)
                Side(-Z, X, -z, h.x);
            if ((hides & 2) == 0)
                Side(Z, X, z, h.x);
            if ((hides & 4) == 0)
                Side(-X, Z, -x, h.z);
            if ((hides & 8) == 0)
                Side(X, Z, x, h.z);
            if (!head && (hides & 16) == 0)
                Face(p, c - X + Y - Z, c + X + Y - Z, c - X + Y + Z, c + X + Y + Z, y, paint, 1f, 1f, layer, 2f * h.x / t, 2f * h.z / t);
            if (!foot && (hides & 32) == 0)
                Face(p, c - X - Y - Z, c + X - Y - Z, c - X - Y + Z, c + X - Y + Z, -y, paint, 0.8f, 0.8f, layer, 2f * h.x / t, 2f * h.z / t);
        }

        // a piece of the ground, turned or sloping, cut into lengths of a piece; its top takes the picture of the map from above
        static void Ground(in BayShape s, Func<float, float, Piece> of)
        {
            if (s.Cy + s.Hy < 0.1f)                              // (the river's bed lies under all of it)
                return;
            s.Axes(out var gx, out var gy, out var gz);
            Vector3 x = U(gx), y = U(gy) * s.Hy, z = U(gz) * s.Hz, n = U(gy);
            int parts = Mathf.CeilToInt(2f * s.Hx / PIECE - 0.01f);
            int side = s.Layer == STAIRS ? 10 : s.Layer;
            float h = s.Hx / parts, t = TILE[side], v = 2f * s.Hy / t;
            int top = s.Layer == 6 || s.Layer == 9 ? 7 : s.Layer;        // (earth and straw are grass from above, all else keeps its grain)
            var paint = new Color32(s.R, s.G, s.B, 255);
            bool flat = s.Hx > 19f && s.Hz > 19f;                // the floor under the town: its sides are nowhere seen
            for (int i = 0; i < parts; i++)
            {
                Vector3 c = new Vector3(s.Cx, s.Cy, -s.Cz) + x * (h * (2 * i + 1 - parts)), X = x * h;
                Piece p = of(c.x, -c.z);
                if (p == null)
                    continue;
                if ((s.Hides & 16) == 0)
                    Face(p, c - X + y - z, c + X + y - z, c - X + y + z, c + X + y + z, n, paint, 1f, 1f, top, 2f * h / 2.2f, 2f * s.Hz / 2.2f, 1f);
                if (flat)
                    continue;
                if ((s.Hides & 1) == 0)
                    Face(p, c - X - y - z, c + X - y - z, c - X + y - z, c + X + y - z, -U(gz), paint, 0.6f, 1f, side, 2f * h / t, v);
                if ((s.Flags & BayShape.SLIME) != 0)
                    Slime(p, c - X - y + z, c + X - y + z, 2f * s.Hy, U(gz), paint, side, t);
                else if ((s.Hides & 2) == 0)
                    Face(p, c - X - y + z, c + X - y + z, c - X + y + z, c + X + y + z, U(gz), paint, 0.6f, 1f, side, 2f * h / t, v);
                if (i == 0 && (s.Hides & 4) == 0)
                    Face(p, c - X - y - z, c - X - y + z, c - X + y - z, c - X + y + z, -x, paint, 0.6f, 1f, side, 2f * s.Hz / t, v);
                if (i == parts - 1 && (s.Hides & 8) == 0)
                    Face(p, c + X - y - z, c + X - y + z, c + X + y - z, c + X + y + z, x, paint, 0.6f, 1f, side, 2f * s.Hz / t, v);
            }
        }

        // the side of a dyke that stands in a canal: green slime up to the water's edge and a little over it, in waves along the wall
        static void Slime(Piece p, Vector3 a, Vector3 b, float high, Vector3 n, Color32 paint, int layer, float t)
        {
            var green = new Color32((byte)(paint.r * 0.16f + 38f), (byte)(paint.g * 0.16f + 50f), (byte)(paint.b * 0.16f + 26f), 255);
            var damp = new Color32((byte)(paint.r * 0.66f), (byte)(paint.g * 0.68f), (byte)(paint.b * 0.62f), 255);
            float length = Vector3.Distance(a, b);
            int m = Mathf.CeilToInt(length / 2.9f), k = p.At.Count;
            bool right = Vector3.Dot(Vector3.Cross(b - a, Vector3.up), n) > 0f;
            for (int i = 0; i <= m; i++)
            {
                Vector3 q = Vector3.Lerp(a, b, i / (float)m);
                float e = 1.22f + 0.2f * Mathf.Sin(q.x * 1.1f + q.z * 0.8f) + 0.14f * Mathf.Sin(q.x * 0.5f - q.z * 0.7f), f = e + 0.5f + 0.4f * Mathf.Sin(q.x * 0.33f + q.z * 0.41f);
                for (int row = 0; row < 5; row++)
                {
                    float y = row == 0 ? 0f : row == 1 ? e : row == 2 ? e + 0.22f : row == 3 ? f + 0.22f : high;
                    p.At.Add(q + Vector3.up * y);
                    p.Normal.Add(n);
                    Color32 c = row < 2 ? green : row == 2 ? damp : paint;
                    c.a = (byte)(255f * Mathf.Lerp(0.62f, 1f, y / high));
                    p.Paint.Add(c);
                    p.Uv.Add(new Vector4(length * i / m / t, y / t, layer, 0f));
                    if (i == m || row == 4)
                        continue;
                    int o = k + i * 5 + row;
                    p.Tri.Add(o); p.Tri.Add(right ? o + 5 : o + 1); p.Tri.Add(right ? o + 1 : o + 5);
                    p.Tri.Add(o + 1); p.Tri.Add(right ? o + 5 : o + 6); p.Tri.Add(right ? o + 6 : o + 5);
                }
            }
        }

        static void Draw(Piece p, in BayShape s)
        {
            s.Axes(out var gx, out var gy, out var gz);
            Vector3 c = new Vector3(s.Cx, s.Cy, -s.Cz), x = U(gx), y = U(gy), z = U(gz);
            var paint = new Color32(s.R, s.G, s.B, 255);
            switch (s.Form)
            {
                case BayForm.Prism:                              // the wall under a pitched roof: two triangles
                    for (int e = -1; e <= 1; e += 2)
                    {
                        Vector3 o = c + x * (s.Hx * e) - y * s.Hy, up = o + y * (2f * s.Hy);
                        Face(p, o - z * s.Hz, o + z * s.Hz, up, up, x * e, paint, 0.9f, 1f, s.Layer, 2f * s.Hz / TILE[s.Layer], 2f * s.Hy / TILE[s.Layer]);
                    }
                    break;
                case BayForm.Post:
                    Post(p, s, c - y * s.Hy, c + y * s.Hy, s.Hx, s.Hz, x, z, s.Hx > 1f ? 12 : s.Hx > 0.3f ? 8 : s.Hx > 0.06f ? 5 : s.Hx > 0.025f ? 4 : 3, paint, s.Layer);
                    break;
                case BayForm.Wire:
                {
                    Vector3 b = new Vector3(s.Hx, s.Hy, -s.Hz), last = c, w = Vector3.up * (s.Pitch > 0f ? s.Pitch : 0.035f);
                    for (int i = 1; i <= 4; i++)
                    {
                        float f = i / 4f;
                        Vector3 at = Vector3.Lerp(c, b, f) + Vector3.down * (0.9f * 4f * f * (1f - f)), side = Vector3.Cross(b - c, Vector3.up).normalized;
                        Face(p, last - w, at - w, last + w, at + w, side, paint, 1f, 1f, s.Layer, 1f, 1f);
                        Face(p, last - w, at - w, last + w, at + w, -side, paint, 1f, 1f, s.Layer, 1f, 1f);
                        last = at;
                    }
                    break;
                }
                case BayForm.Sign:                               // a sheet with one side: a panel, a stroke of a letter
                    Face(p, c - x * s.Hx - y * s.Hy, c + x * s.Hx - y * s.Hy, c - x * s.Hx + y * s.Hy, c + x * s.Hx + y * s.Hy, z, paint, 1f, 1f, s.Layer, 2f * s.Hx / TILE[s.Layer], 2f * s.Hy / TILE[s.Layer]);
                    break;
                case BayForm.Palm: Palm(p, s, c); break;
                case BayForm.Tree: Tree(p, s, c); break;
                case BayForm.Banana:
                case BayForm.Bamboo:
                case BayForm.Tuft: Plant(p, s, c); break;
                default: Box(p, s, c, new GVec3(s.Hx, s.Hy, s.Hz), x, y, z); break;
            }
        }

        static void Post(Piece p, in BayShape s, Vector3 a, Vector3 b, float r0, float r1, Vector3 x, Vector3 z, int n, Color32 paint, int layer)
        {
            float t = TILE[layer], long_ = Vector3.Distance(a, b) / t;
            bool lying = Mathf.Abs(s.Pitch) > 1f;                 // (a log, a wheel: both ends are seen, a log's are lighter)
            Color32 end = layer == 13 ? new Color32(0xB4, 0x94, 0x68, 255) : paint;
            for (int i = 0; i < n; i++)
            {
                float f = i * Mathf.PI * 2f / n, g = (i + 1) * Mathf.PI * 2f / n;
                Vector3 d = x * Mathf.Cos(f) + z * Mathf.Sin(f), e = x * Mathf.Cos(g) + z * Mathf.Sin(g), m = (d + e).normalized;
                Face(p, a + d * r0, a + e * r0, b + d * r1, b + e * r1, m, paint, r0 > 0.3f ? 0.72f : 0.85f, 1f, layer, 6.28f * r0 / n / t, long_);
                if (r1 > 0.25f)
                    Face(p, b + d * r1, b + e * r1, b, b, (b - a).normalized, lying ? end : paint, 1f, 1f, layer, 1f, 1f);
                if (layer == 14 && r1 < 0.05f && r0 > 0.5f)       // (an umbrella, seen from below)
                    Face(p, a + d * r0, a + e * r0, b + d * r1, b + e * r1, -m, paint, 0.6f, 0.5f, layer, 1f, 1f);
                if (lying && r0 > 0.25f)
                    Face(p, a + d * r0, a + e * r0, a, a, (a - b).normalized, end, 1f, 1f, layer, 1f, 1f);
            }
        }

        static readonly Color32 Bark = new Color32(0x7A, 0x66, 0x50, 255);

        static float Random(ref uint seed) => ((seed = seed * 1664525u + 1013904223u) >> 8) / 16777216f;

        static void Leaf(Piece p, Vector3 a, Vector3 b, Vector3 across, float w0, float w1, Color32 paint, float low, float high, float sway0, float sway1)
        {
            Vector3 n = Vector3.Cross(across, b - a).normalized;
            if (n.y < 0f)
                n = -n;
            Vector3 lit = (n + Vector3.up).normalized;
            for (int e = 1; e >= -1; e -= 2)
            {
                int k = p.Normal.Count;
                Face(p, a - across * w0, a + across * w0, b - across * w1, b + across * w1, n * e, paint, e > 0 ? low : low * 0.72f, e > 0 ? high : high * 0.72f, 12, 0.6f, 1.4f);
                for (int i = k; i < k + 4; i++)
                {
                    p.Normal[i] = lit;
                    p.Uv[i] += new Vector4(0f, 0f, 0f, i < k + 2 ? -sway0 : -sway1);
                }
            }
        }

        static void Palm(Piece p, in BayShape s, Vector3 at)
        {
            uint seed = (uint)(s.Cx * 91f + s.Cz * 37f + 9000f);
            Vector3 lean = new Vector3(Mathf.Cos(s.Yaw), 0f, Mathf.Sin(s.Yaw)) * (s.Hy * s.Pitch * 2f), mid = at + lean * 0.35f + Vector3.up * (s.Hy * 0.5f), top = at + lean + Vector3.up * s.Hy;
            Post(p, s, at, mid, 0.2f, 0.15f, Vector3.right, Vector3.forward, 5, Bark, 13);
            Post(p, s, mid, top, 0.15f, 0.12f, Vector3.right, Vector3.forward, 5, Bark, 13);
            var paint = new Color32(s.R, s.G, s.B, 255);
            for (int i = 0; i < 9; i++)
            {
                float a = i * 0.698f + Random(ref seed) * 0.4f, up = 0.25f + 0.55f * Random(ref seed);
                Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)), across = new Vector3(-d.z, 0f, d.x), k = top + d * (s.Hx * 0.5f) + Vector3.up * (s.Hx * up * 0.6f);
                Leaf(p, top, k, across, 0.10f, 0.42f, paint, 0.6f, 0.95f, 0.25f, 0.6f);
                Leaf(p, k, top + d * s.Hx + Vector3.down * (s.Hx * (0.75f - up)), across, 0.42f, 0.06f, paint, 0.95f, 1f, 0.6f, 1.3f);
            }
        }

        static void Tree(Piece p, in BayShape s, Vector3 at)
        {
            uint seed = (uint)(s.Cx * 57f + s.Cz * 83f + 9000f);
            Post(p, s, at, at + Vector3.up * (s.Hy * 0.6f), s.Hz * 1.2f, s.Hz * 0.7f, Vector3.right, Vector3.forward, 6, Bark, 13);
            var paint = new Color32(s.R, s.G, s.B, 255);
            for (int b = 0; b < 4; b++)                          // four round heads of leaves
            {
                float a = b * 2.1f + s.Yaw, r = s.Hx * (b == 0 ? 0.72f : 0.5f + 0.12f * Random(ref seed));
                Vector3 m = at + Vector3.up * (s.Hy * (b == 0 ? 0.86f : 0.66f + 0.1f * Random(ref seed))) + (b == 0 ? Vector3.zero : new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (s.Hx * 0.55f));
                const int N = 7;
                int from = p.Uv.Count;
                for (int ring = 0; ring < 4; ring++)
                    for (int i = 0; i < N; i++)
                    {
                        Vector3 At(int j, int k)
                        {
                            float e = -1.2f + j * 0.69f, f = k * Mathf.PI * 2f / N + j * 0.4f, bump = 1f + 0.16f * Mathf.Sin(k * 2.4f + j * 1.7f + b);
                            return new Vector3(Mathf.Cos(e) * Mathf.Cos(f) * bump, Mathf.Sin(e) * 0.72f, Mathf.Cos(e) * Mathf.Sin(f) * bump) * r;
                        }
                        Vector3 v0 = At(ring, i), v1 = At(ring, i + 1), v2 = At(ring + 1, i), v3 = At(ring + 1, i + 1);
                        Face(p, m + v0, m + v1, m + v2, m + v3, (v0 + v1 + v2 + v3).normalized, paint, 0.64f + ring * 0.1f, 0.74f + ring * 0.09f, 12, 1f, 1f);
                    }
                for (int i = from; i < p.Uv.Count; i++)
                    p.Uv[i] += new Vector4(0f, 0f, 0f, -0.5f);
            }
        }

        static void Plant(Piece p, in BayShape s, Vector3 at)
        {
            uint seed = (uint)(s.Cx * 71f + s.Cz * 29f + 9000f);
            var paint = new Color32(s.R, s.G, s.B, 255);
            int n = s.Form == BayForm.Tuft ? 7 : s.Form == BayForm.Banana ? 7 : 9;
            for (int i = 0; i < n; i++)
            {
                float a = i * 6.283f / n + Random(ref seed), r = s.Hx * (0.7f + 0.5f * Random(ref seed)), h = s.Hy * (0.7f + 0.4f * Random(ref seed));
                Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)), across = new Vector3(-d.z, 0f, d.x);
                if (s.Form == BayForm.Tuft)
                    Leaf(p, at + d * (r * 0.35f), at + d * r + Vector3.up * h, across, 0.16f, 0.03f, paint, 0.55f, 1f, 0f, 0.7f);
                else if (s.Form == BayForm.Banana)
                {
                    Vector3 k = at + d * (r * 0.55f) + Vector3.up * h;
                    Leaf(p, at + Vector3.up * (h * 0.35f), k, across, 0.08f, 0.34f, paint, 0.6f, 1f, 0f, 0.5f);
                    Leaf(p, k, at + d * (r * 1.25f) + Vector3.up * (h * 0.72f), across, 0.34f, 0.05f, paint, 1f, 0.9f, 0.5f, 1f);
                }
                else
                {
                    Vector3 foot = at + d * (r * 0.4f), k = foot + d * (r * 0.3f) + Vector3.up * h;
                    Post(p, s, foot, k, 0.05f, 0.035f, Vector3.right, Vector3.forward, 3, new Color32(0x9A, 0x9C, 0x5C, 255), 13);
                    for (int j = 0; j < 3; j++)
                        Leaf(p, Vector3.Lerp(foot, k, 0.55f + j * 0.2f), Vector3.Lerp(foot, k, 0.55f + j * 0.2f) + d * 1.1f + across * (j - 1) * 0.6f + Vector3.up * 0.25f, across, 0.2f, 0.04f, paint, 0.8f, 1f, 0.4f, 1f);
                }
            }
        }

        // ------------------------------------------------------------------ the water, the haze, the distance

        void BuildWater()
        {
            Mesh Of(string name, int kind, float zero)
            {
                var at = new List<Vector3>();
                var tri = new List<int>();
                foreach (BaySheet w in Map.Waters)
                    if (w.Kind == kind)
                    {
                        int k = at.Count;
                        at.Add(U(w.A)); at.Add(U(w.B)); at.Add(U(w.C)); at.Add(U(w.D));
                        bool up = Vector3.Cross(at[k + 1] - at[k], at[k + 2] - at[k]).y > 0f;
                        tri.AddRange(up ? new[] { k, k + 1, k + 2, k, k + 2, k + 3 } : new[] { k, k + 2, k + 1, k, k + 3, k + 2 });
                    }
                for (int i = 0; i < at.Count; i++)
                    at[i] += Vector3.down * zero;
                Mesh m = Made(new Mesh { name = name });
                m.SetVertices(at);
                m.SetTriangles(tri, 0);
                return m;
            }
            Plane("River", 0.75f, Of("River", 1, 0f));
            Plane("Canals", 5f, Of("Canals", 0, 5f));
            Plane("Still water", 0f, Of("Still water", 2, 0f));
        }

        // ------------------------------------------------------------------ what stands behind the haze

        static readonly Color32 Slate = new Color32(0x6A, 0x76, 0x7A, 255), Hill = new Color32(0x55, 0x69, 0x5C, 255), Hill2 = new Color32(0x6B, 0x7F, 0x70, 255);

        // the tops of the landmarks (what stands higher than 14 m) as plain boxes, and two rows of hills round the river
        void BuildFar()
        {
            var p = new Piece();
            foreach (BayShape s in Map.Shapes)
            {
                float top = s.Form == BayForm.Box && s.Pitch == 0f || s.Form == BayForm.Post && s.Pitch == 0f ? s.Cy + s.Hy : 0f, low = Mathf.Max(s.Cy - s.Hy, 13f);
                if (top < 18.5f || top - low < 0.5f || Mathf.Min(s.Hx, s.Hz) < 0.12f && top < 23f || (s.Flags & (BayShape.HIDDEN | BayShape.LEAF)) != 0)
                    continue;
                s.Axes(out var gx, out _, out var gz);
                bool post = s.Form == BayForm.Post;              // (a hand's breadth inside the near one, a square within the circle: that hides it)
                Vector3 X = U(gx) * (s.Hx * (post ? 0.66f : 0.94f)), Z = U(gz) * (post ? s.Hx * 0.66f : s.Hz * 0.94f), a = new Vector3(s.Cx, low, -s.Cz), b = new Vector3(s.Cx, top - 0.05f, -s.Cz);
                float k = post ? s.Hz / Mathf.Max(s.Hx, 0.01f) : 1f;
                for (int e = -1; e <= 1; e += 2)
                {
                    Face(p, a - X + Z * e, a + X + Z * e, b - X * k + Z * (e * k), b + X * k + Z * (e * k), U(gz) * e, Slate, 1f, 1f, 0, 1f, 1f);
                    Face(p, a - Z + X * e, a + Z + X * e, b - Z * k + X * (e * k), b + Z * k + X * (e * k), U(gx) * e, Slate, 1f, 1f, 0, 1f, 1f);
                }
                Face(p, b - X * k - Z * k, b + X * k - Z * k, b - X * k + Z * k, b + X * k + Z * k, Vector3.up, Slate, 1f, 1f, 0, 1f, 1f);
            }
            const int N = 48;
            for (int row = 0; row < 2; row++)
                for (int i = 0; i < N; i++)
                {
                    Vector3 Top(int j, bool foot)
                    {
                        float a = (j % N) * Mathf.PI * 2f / N, r = (row == 0 ? 330f : 430f) + 26f * Mathf.Sin(a * 5f + row), open = Mathf.Min(1f, Mathf.Abs(Mathf.Sin(a * 1.5f + 0.5f + row * 0.9f)) * 2.2f);
                        float high = (row == 0 ? 9f : 24f) + (row == 0 ? 8f : 15f) * (0.5f + 0.5f * Mathf.Sin(a * 7f + 1f + row * 2f)) + 5f * Mathf.Sin(a * 17f + row);
                        return new Vector3(Mathf.Sin(a) * r, foot ? 0f : Mathf.Max(1.5f, high * open), Mathf.Cos(a) * r);
                    }
                    Vector3 c = Top(i, true), d = Top(i + 1, true);
                    Face(p, c, d, Top(i, false), Top(i + 1, false), -(c + d).normalized, row == 0 ? Hill : Hill2, 1f, 1f, 0, 1f, 1f);
                }
            distant = Made(new Material(Resources.Load<Shader>("BayFar")) { name = "Bay far" });
            MeshRenderer m = Show("Far ", 0, p);
            m.sharedMaterial = distant;
            m.gameObject.layer = Layers.Roof;                    // (drawn only, never hit; its own layer: the camera sees it farther than the rest)
        }

        // ------------------------------------------------------------------ what moves by itself

        MeshRenderer Moving(string name, Mesh mesh, Material material)
        {
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2000f);         // (the vertex program moves it: always in view)
            Made(mesh);
            GameObject go = Child(name);
            go.layer = Layers.Roof;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return r;
        }

        // smoke over the chimneys and kitchens (nine puffs each), birds over the roofs
        void BuildAir(Texture2D clouds)
        {
            var at = new List<Vector3>();
            var what = new List<Vector4>();
            var how = new List<Vector4>();
            var paint = new List<Color32>();
            var tri = new List<int>();
            uint seed = 4711;
            foreach (BayShape s in Map.Shapes)
            {
                bool bird = s.Form == BayForm.Birds;
                if (s.Form != BayForm.Smoke && !bird)
                    continue;
                int n = bird ? Mathf.RoundToInt(s.Hz) : 9;
                for (int i = 0; i < n; i++)
                {
                    float turn = bird ? Random(ref seed) : (i + 0.3f * Random(ref seed)) / n;
                    int k = at.Count;
                    for (int c = 0; c < 4; c++)
                    {
                        at.Add(new Vector3(s.Cx, s.Cy, -s.Cz));
                        paint.Add(new Color32(s.R, s.G, s.B, 255));
                        what.Add(bird ? new Vector4(c == 1 ? -1f : c == 2 ? 1f : 0f, c == 0 ? 1f : c == 3 ? -1f : 0.2f, turn, 1f) : new Vector4((c & 1) * 2f - 1f, (c >> 1) * 2f - 1f, turn, 0f));
                        how.Add(bird ? new Vector4(s.Hx, 0f, 0.9f, 7f / s.Hx) : new Vector4(s.Hx, s.Hy, s.Hz, 0.065f));
                    }
                    tri.AddRange(new[] { k, k + 1, k + 3, k, k + 3, k + 2 });
                }
            }
            if (at.Count == 0)
                return;
            var m = new Mesh { name = "Bay air" };
            m.SetVertices(at);
            m.SetColors(paint);
            m.SetUVs(0, what);
            m.SetUVs(1, how);
            m.SetTriangles(tri, 0);
            var air = Made(new Material(Resources.Load<Shader>("BayAir")) { name = "Bay air" });
            air.SetTexture("_Clouds", clouds);
            Moving("Smoke and birds", m, air);
        }

        void BuildRain()
        {
            const int N = 620;
            var at = new Vector3[N * 4];
            var how = new Vector4[N * 4];
            var tri = new int[N * 6];
            uint seed = 901;
            for (int i = 0; i < N; i++)
            {
                var cell = new Vector3(Random(ref seed), Random(ref seed), Random(ref seed));
                float speed = Random(ref seed), strength = 0.5f + 0.5f * Random(ref seed);
                int k = i * 4, t = i * 6;
                for (int c = 0; c < 4; c++)
                {
                    at[k + c] = cell;
                    how[k + c] = new Vector4((c & 1) * 2f - 1f, c >> 1, speed, strength);
                }
                tri[t] = k;
                tri[t + 1] = k + 1;
                tri[t + 2] = k + 3;
                tri[t + 3] = k;
                tri[t + 4] = k + 3;
                tri[t + 5] = k + 2;
            }
            var m = new Mesh { name = "Bay rain" };
            m.SetVertices(at);
            m.SetUVs(0, how);
            m.SetTriangles(tri, 0);
            drops = Made(new Material(Resources.Load<Shader>("BayRain")) { name = "Bay rain" });
            drops.SetVector("_Colour", new Vector4(0.62f, 0.66f, 0.66f, 0.34f));
            drops.SetVector("_Fall", new Vector4(1.7f, -10.5f, 1.1f));
            drops.SetFloat("_Near", 1.2f);
            rain = Moving("Rain", m, drops);
            rain.enabled = level > 0;
        }

        // is this point under a house's roof?
        bool Indoors(Vector3 p)
        {
            foreach (BayHouse h in Map.Houses)
            {
                float x = p.x - h.X, z = -p.z - h.Z, c = Mathf.Cos(h.Yaw), s = Mathf.Sin(h.Yaw);
                if (Mathf.Abs(x * c - z * s) < h.W * 0.5f + 0.4f && Mathf.Abs(x * s + z * c) < h.D * 0.5f + 0.4f && p.y > h.Y && p.y < h.Y + 3.05f * h.Floors)
                    return true;
            }
            return false;
        }

        void Plane(string name, float level, Mesh mesh)
        {
            GameObject go = Child(name);
            go.transform.localPosition = new Vector3(0f, level, 0f);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = water;
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        public void Watch(Camera c)
        {
            camera = c;
            Paint();
        }

        public void ApplyQuality(int g)
        {
            level = Mathf.Clamp(g, 0, 3);
            MapLook.SetLevel(g);
            Sun.shadows = LightShadows.None;                    // (who sets a map's level up puts the halls' shadows on before this)
            props?.ApplyQuality(level);
            Shader.SetGlobalVector("_BayWind", level == 0 ? Vector4.zero : new Vector4(0.12f, 2.1f, 0f, 0f));       // (LOW: the leaves are still)
            if (rain != null)
                rain.enabled = level > 0;
            Paint();
            Near(true);
        }

        // the haze in the sky's colour hides where the view ends
        void Paint()
        {
            float far = FAR[level];
            Color h = Haze.linear;
            Shader.SetGlobalVector(MapLook.FogColorId, new Vector4(h.r, h.g, h.b, 0f));
            Shader.SetGlobalVector(MapLook.FogParamsId, new Vector4(far * 0.28f, 1f / (far * 0.68f), 1f, 1f));
            if (camera == null)
                return;
            camera.farClipPlane = SIGHT;
            for (int i = 0; i < cull.Length; i++)
                cull[i] = i == Layers.Roof ? SIGHT : far;
            camera.layerCullDistances = cull;
        }

        /// <summary>Four times a second: the small things near the camera on, the far ones off.</summary>
        public void Frame(float dt)
        {
            turn -= dt;
            if (turn <= 0f)
                Near(false);
        }

        void Near(bool all)
        {
            turn = 0.25f;
            if (camera == null)
                return;
            Vector3 at = camera.transform.position;
            props?.Near(at);
            for (int i = 0; i < small.Count; i++)
            {
                Bounds b = small[i].place;                       // (to its nearest edge: nothing nearer than that is ever missing)
                float x = Mathf.Max(Mathf.Abs(b.center.x - at.x) - b.extents.x, 0f), z = Mathf.Max(Mathf.Abs(b.center.z - at.z) - b.extents.z, 0f);
                float far = small[i].fine ? FINE[level] : SMALL[level];
                bool on = x * x + z * z < far * far;
                if (small[i].small.enabled != on || all)
                    small[i].small.enabled = on;
            }
            bool under = Indoors(at);
            if (under == indoors)
                return;
            indoors = under;
            drops.SetFloat(NearId, under ? 7f : 1.2f);
        }

        public void Dispose()
        {
            if (look && RenderSettings.skybox == sky)
                RenderSettings.skybox = MapLook.SkyMaterial;     // (MapLook puts the sky back that was there before its own)
            if (look)
                MapLook.Clear();
            look = false;
            if (Effects.GroundOf == groundOf)
                Effects.GroundOf = null;
            FighterFootShade.Sun = Vector3.zero;
            props?.Dispose();
            props = null;
            foreach (UnityEngine.Object o in made)
                if (o != null)
                    UnityEngine.Object.Destroy(o);
            made.Clear();
            if (Root != null)
                UnityEngine.Object.Destroy(Root);
        }
    }

    /// <summary>
    /// The windows of the houses are closed for the camera, and for it alone. The openings have no glass (tools/map/bay/make_bay.py house()),
    /// and with a man outside, his back at a window, the camera's arm hung in the room behind it and showed four walls. In each
    /// opening stand two thin panes, flush with the wall's two faces, so that a window stops the arm where the wall beside it does, whether
    /// he is outside or in. They are trigger boxes on a layer of their own: no shot, throw, body or sight ray meets one, only
    /// PlayerCamera.Arm.cs asks for them, for the picture. The doors stay open: he goes through one with the camera behind him.
    /// </summary>
    public static class BayPanes
    {
        // house()'s numbers: how thick a wall is, a storey with its floor, a window's height over the floor and its half width in the
        // short walls; upstairs the doors' places are openings too, with a sill
        const float WALL = 0.25f, STOREY = 3.05f, SILL = 0.95f, HEAD = 2.05f, SHORT = 0.7f, UP_SILL = 0.9f, UP_HEAD = 2.1f, UP_HALF = 0.8f;
        const float THICK = 0.02f;

        /// <summary>The panes of every house, under `parent`; how many windows were closed.</summary>
        public static int Build(Transform parent, BayHouse[] houses)
        {
            int n = 0;
            var root = new GameObject("Window panes").transform;
            root.SetParent(parent, false);
            foreach (BayHouse h in houses)
            {
                var house = new GameObject("House") { layer = PlayerCamera.PANE_LAYER };
                house.transform.SetParent(root, false);
                house.transform.localPosition = new Vector3(h.X, h.Y, -h.Z);
                house.transform.localRotation = Quaternion.Euler(0f, -h.Yaw * Mathf.Rad2Deg, 0f);
                float at = h.W * 0.25f, half = Mathf.Min(1.4f, at) * 0.5f, side = h.W * 0.5f, front = h.D * 0.5f;
                for (int f = 0; f < h.Floors; f++)
                {
                    float y = f * STOREY;
                    n += Window(house, new Vector3(at, y + SILL, -front), Vector3.forward, half, HEAD - SILL);
                    n += Window(house, new Vector3(-at, y + SILL, front), Vector3.back, half, HEAD - SILL);
                    n += Window(house, new Vector3(-side, y + SILL, 0f), Vector3.right, SHORT, HEAD - SILL);
                    if (f == 0)
                    {
                        n += Window(house, new Vector3(side, y + SILL, 0f), Vector3.left, SHORT, HEAD - SILL);
                        continue;                  // (upstairs that wall has the door to the stairs)
                    }
                    n += Window(house, new Vector3(-at, y + UP_SILL, -front), Vector3.forward, UP_HALF, UP_HEAD - UP_SILL);
                    n += Window(house, new Vector3(at, y + UP_SILL, front), Vector3.back, UP_HALF, UP_HEAD - UP_SILL);
                }
            }
            return n;
        }

        // `foot`: the middle of the opening's sill on the wall's outer face; `inwards` through the wall
        static int Window(GameObject house, Vector3 foot, Vector3 inwards, float half, float high)
        {
            for (int i = 0; i < 2; i++)
            {
                var pane = house.AddComponent<BoxCollider>();
                pane.isTrigger = true;
                pane.center = foot + new Vector3(0f, high * 0.5f, 0f) + inwards * (i == 0 ? THICK * 0.5f : WALL - THICK * 0.5f);
                pane.size = inwards.x != 0f ? new Vector3(THICK, high, half * 2f) : new Vector3(half * 2f, high, THICK);
            }
            return 1;
        }
    }
}
