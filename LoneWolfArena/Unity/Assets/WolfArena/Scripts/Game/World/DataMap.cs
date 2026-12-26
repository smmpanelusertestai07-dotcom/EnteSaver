// The mapslot lane: a map of the game built from its own data (Core.Rules.Map.MapData): the solid boxes, the spawn barriers,
// the ground the bots' navigation mesh bakes from, the bots' cover points, the lights and the look of the air are made here
// from the data alone, so what a fighter runs into, on the phone and on the match server, is one list. What the map looks
// like is its own (Picture). CARGO CAGE is older than this class: MapBuilder builds it as the Godot game did.
// Godot space (GodotXform) as everywhere in the map code; converted where a Unity Transform or mesh is written.
using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Map;

namespace WolfArena.Game.World
{
    public abstract class DataMap : IGameMap
    {
        // a bot's body on the navigation mesh, as the first arena's (MapBuilder.Build): it walks up a ramp, never over a step
        const float AgentRadius = 0.5f, AgentHeight = 1.75f, AgentClimb = 0.2f, AgentSlope = 40f;
        /// An island of the mesh under so many cells, squared, is dropped (22: 30.25 m2).
        const float RegionMinSize = 22f;

        /// The materials' keys of the spawn barrier (MapMaterials' library).
        const string BARRIER = "barrier", BARRIER_FLOOR = "barrier_floor", BARRIER_FOG = "barrier_fog";

        // the bots' cover points: how far off a cover, how far apart along it, how much room a body needs there, and how high a
        // cover stands at least (a crouching fighter's height)
        const double CoverOff = 0.95, CoverStep = 2.0, CoverRoom = 0.45, CoverTall = 1.75, CoverLeast = 0.9;
        // m: how far a cover goes on past the one behind it, and how much of it lies on the slant before him, at least
        const double CoverPast = 0.1, CoverSlant = 0.05;

        readonly MapKit kit = new MapKit();
        readonly List<BoxCollider> colliders = new List<BoxCollider>();
        readonly List<BoxCollider> barrierShapes = new List<BoxCollider>();
        readonly List<Collider> barrierBodies = new List<Collider>();
        readonly List<GameObject> barrierVis = new List<GameObject>();
        readonly List<Vector3> coverPoints = new List<Vector3>();
        readonly Rect[] obstacles;
        Dictionary<string, MeshRenderer> batches = new Dictionary<string, MeshRenderer>(StringComparer.Ordinal);
        Dictionary<string, MeshRenderer[]> props = new Dictionary<string, MeshRenderer[]>(StringComparer.Ordinal);
        bool lookOn;

        protected DataMap(MapData data)
        {
            Data = data ?? throw new ArgumentNullException(nameof(data));
            obstacles = new Rect[data.Obstacles.Length];
            for (int i = 0; i < obstacles.Length; i++)
                obstacles[i] = RectOf(data.Obstacles[i]);
        }

        static Rect RectOf(GRect2 r) => new Rect(r.position.x, r.position.y, r.size.x, r.size.y);

        // ---------------------------------------------------------------- the map (IGameMap)

        // the row of the look the map is built with
        readonly MapStyle style = MapStyle.Current;

        public MapData Data { get; }
        public GameObject Root { get; private set; }
        /// The navigation mesh's region, on Root (the arena bakes it after the build).
        public MapNavMesh Nav { get; private set; }
        public Light Sun { get; private set; }
        /// The weak light from the other side, without shadows.
        public Light Fill { get; private set; }
        public string MapName => Data.Name;
        public Rect MapRect => RectOf(Data.Rect);
        public Vector3 SpawnA => GodotSpace.ToUnity(Data.SpawnA);
        public float SpawnAYaw => (float)Data.SpawnAYaw;
        public Vector3 SpawnB => GodotSpace.ToUnity(Data.SpawnB);
        public float SpawnBYaw => (float)Data.SpawnBYaw;
        public Vector3 ZoneCenter => GodotSpace.ToUnity(Data.ZoneCenter);
        public float ZoneStartRadius => Data.ZoneStartRadius;
        public IReadOnlyList<Rect> Obstacles => obstacles;
        public IReadOnlyList<Vector3> CoverPoints => coverPoints;
        /// The batches' renderers by their name (Kit).
        public IReadOnlyDictionary<string, MeshRenderer> Batches => batches;
        public IReadOnlyDictionary<string, MeshRenderer[]> Props => props;
        /// Every solid box in the data's order (Data.Boxes): the hall's and, last, the spawn barriers'.
        public IReadOnlyList<BoxCollider> Colliders => colliders;

        // ---------------------------------------------------------------- what a map brings

        /// The map's look: its geometry in the kit's batches, or models under `deco`.
        protected abstract void Picture(MapKit kit, Transform deco);

        /// What a bullet hears box `index` as: "metal", "wood", or "" (concrete) (ImpactGroup).
        protected virtual string SoundOf(int index) => "";

        /// Whether somebody walks on top of box `index` (a floor, a platform): the bots' cover points stand there.
        protected abstract bool IsGround(int index);

        /// Where the bots may hide besides the obstacles, Godot X / Z (walls inside the hall).
        protected virtual IReadOnlyList<Rect> MoreCovers() => Array.Empty<Rect>();

        /// The top of the bots' navigation mesh (m): no mesh is made higher up.
        protected abstract float NavTop { get; }

        /// More of a map's own at a graphics level, and as it is destroyed.
        protected virtual void OnQuality(int g) { }
        protected virtual void OnDispose(ICollection<Material> keep) { }

        // ---------------------------------------------------------------- the build

        public void Build(Transform parent)
        {
            if (Root != null)
                throw new InvalidOperationException("WolfArena: a map is built once");
            Root = new GameObject("Map") { layer = Layers.World };
            Root.transform.SetParent(parent, false);
            Transform nav = Child("Navigation");
            Nav = Root.AddComponent<MapNavMesh>();
            Nav.Setup(nav, NavSettings());
            Transform deco = Child("Decor");
            Air();
            Solids(nav, deco);
            Picture(kit, deco);
            BarrierGlow();
            batches = kit.BuildBatches(deco);
            props = kit.BuildSets(deco);
            foreach (string key in new[] { BARRIER, BARRIER_FOG })
                if (batches.TryGetValue(key, out MeshRenderer mr))
                    barrierVis.Add(mr.gameObject);
            Covers();
        }

        Transform Child(string name)
        {
            var go = new GameObject(name) { layer = Layers.World };
            go.transform.SetParent(Root.transform, false);
            return go.transform;
        }

        /// The navigation mesh's settings: the first arena's agent, but it climbs no step (nothing in a map of this kind is
        /// lower than a jump), over the ground the map covers and no higher than NavTop.
        NavMeshSettings NavSettings()
        {
            Rect r = MapRect;
            float x = Mathf.Ceil(Mathf.Max(-r.x, r.xMax)), z = Mathf.Ceil(Mathf.Max(-r.y, r.yMax));
            return new NavMeshSettings
            {
                ParsedGeometryType = NavMeshSettings.ParsedGeometry.StaticColliders,
                GeometryCollisionMask = 1u,
                AgentRadius = AgentRadius,
                AgentHeight = AgentHeight,
                AgentMaxClimb = AgentClimb,
                AgentMaxSlope = AgentSlope,
                RegionMinSize = RegionMinSize,
                FilterLowHangingObstacles = true,
                FilterWalkableLowHeightSpans = true,
                FilterBakingAabbPosition = new Vector3(-x, -1f, -z),
                FilterBakingAabbSize = new Vector3(x * 2f, NavTop + 1f, z * 2f),
            };
        }

        // the sky, the air and the two lights, as the map's row has them (MapStyle; MapBuilder's _build_environment)
        void Air()
        {
            MapLook.Apply();
            lookOn = true;
            Sun = MakeLight("Sun", style.SunDegrees, style.SunColor, style.SunEnergy, LightShadows.Soft, style.WallsLit);
            Fill = MakeLight("Fill", style.FillDegrees, style.FillColor, style.FillEnergy, LightShadows.None, false);
            WorldShort.SetFill(Fill);           // (LOW to HIGH have it as numbers: this hall's, not those of the one before it)
            MapLook.SetFillSpecular(style.FillSpecular);
        }

        Light MakeLight(string name, Vector3 degrees, Color color, float energy, LightShadows shadows, bool walls)
        {
            Transform at = Child(name);
            at.localRotation = GodotBasis.FromEulerYxz(degrees * Mathf.Deg2Rad).ToUnity();
            var light = at.gameObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = color;
            light.intensity = energy;
            light.shadows = shadows;
            light.cullingMask = walls ? ~0 : ~(1 << Layers.Walls);
            return light;
        }

        /// Where box b stands.
        protected static GodotXform Place(in MapBox b) => new GodotXform(GodotBasis.FromColumns(
            new Vector3((float)b.Xx, (float)b.Xy, (float)b.Xz), new Vector3((float)b.Yx, (float)b.Yy, (float)b.Yz),
            new Vector3((float)b.Zx, (float)b.Zy, (float)b.Zz)), new Vector3((float)b.Cx, (float)b.Cy, (float)b.Cz));

        /// Its whole size.
        protected static Vector3 Size(in MapBox b) => new Vector3((float)(b.Hx * 2.0), (float)(b.Hy * 2.0), (float)(b.Hz * 2.0));

        // a collider for every box; the barriers' stand beside the region, off: the mesh is baked with the mouths open
        void Solids(Transform nav, Transform deco)
        {
            foreach (MapBox b in Data.Boxes)
            {
                GodotXform at = Place(b);
                var body = new GameObject("Collider") { layer = Layers.World };
                body.transform.SetParent(b.Barrier ? deco : nav, false);
                body.transform.localPosition = GodotVec.ToUnity(at.Origin);
                body.transform.localRotation = at.Basis.ToUnity();
                var shape = body.AddComponent<BoxCollider>();
                shape.size = Size(b);
                colliders.Add(shape);
                string sound = b.Barrier ? "" : SoundOf(b.Index);
                if (sound.Length > 0)
                    ImpactGroup.Add(body, sound);
                if (!b.Barrier)
                    continue;
                shape.enabled = false;
                barrierShapes.Add(shape);
                barrierBodies.Add(shape);
            }
        }

        /// The barriers as the first arena shows them: a glowing wall and a strip on the floor at the mouth, and a tint in the
        /// start room behind it. (A barrier stands across x; its start room lies outside the hall.)
        void BarrierGlow()
        {
            kit.BatchConfig(BARRIER, MapBuilder.LAYER_FX, false);
            kit.BatchConfig(BARRIER_FOG, MapBuilder.LAYER_FX, false);
            var unit = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
            foreach (int i in Data.Barriers)
            {
                MapBox b = Data.Boxes[i];
                float side = Mathf.Sign((float)b.Cx);                       // (-1: side A's, at -x)
                float x = side * (Data.HX - 0.02f), z = (float)b.Cz, half = (float)b.Hz, top = (float)(b.Cy + b.Hy) - 0.3f;
                float z0 = z + side * half, z1 = z - side * half;           // (the picture's left and right, seen from the hall)
                kit.Quad(BARRIER, BARRIER, new[] { new Vector3(x, 0f, z0), new Vector3(x, 0f, z1), new Vector3(x, top, z1), new Vector3(x, top, z0) },
                    unit, new Vector3(-side, 0f, 0f));
                kit.Quad(BARRIER, BARRIER_FLOOR, new[] { new Vector3(x + side * 0.25f, 0.02f, z0), new Vector3(x + side * 0.25f, 0.02f, z1),
                    new Vector3(x - side * 0.25f, 0.02f, z1), new Vector3(x - side * 0.25f, 0.02f, z0) }, unit, Vector3.up);
                float deep = StartDepth;
                kit.Box(BARRIER_FOG, BARRIER_FOG, new Vector3(deep - 0.1f, (float)(b.Cy + b.Hy) - 0.1f, half * 2f - 0.1f),
                    new GodotXform(GodotBasis.Identity, new Vector3(side * (Data.HX + deep * 0.5f + 0.02f), (float)(b.Cy + b.Hy) * 0.5f, z)));
            }
        }

        /// How deep a start room is behind its barrier (m).
        protected abstract float StartDepth { get; }

        // ---------------------------------------------------------------- the bots' cover points

        // Points beside every cover, on each ground there (the floor, a platform) where a body has room and something to hide
        // behind (an obstacle may be a ramp, or a floor one stands on). The bots look at the first 40 within their reach
        // (Bot.FindCover), so neighbours in the list lie far apart in the hall.
        void Covers()
        {
            var found = new List<Vector3>();
            foreach (Rect r in obstacles)
                Around(r, found);
            foreach (Rect r in MoreCovers())
                Around(r, found);
            int step = Stride(found.Count);
            for (int i = 0, at = 0; i < found.Count; i++, at = (at + step) % found.Count)
                coverPoints.Add(GodotVec.ToUnity(found[at]));
        }

        void Around(Rect r, List<Vector3> into)
        {
            double x0 = r.x - CoverOff, x1 = r.xMax + CoverOff, z0 = r.y - CoverOff, z1 = r.yMax + CoverOff;
            int nx = Math.Max(1, (int)(r.width / CoverStep)), nz = Math.Max(1, (int)(r.height / CoverStep));
            for (int i = 0; i <= nx; i++)
            {
                double x = r.x + (r.xMax - (double)r.x) * i / nx;
                Stand(x, z0, into);
                Stand(x, z1, into);
            }
            for (int i = 0; i <= nz; i++)
            {
                double z = r.y + (r.yMax - (double)r.y) * i / nz;
                Stand(x0, z, into);
                Stand(x1, z, into);
            }
        }

        void Stand(double x, double z, List<Vector3> into)
        {
            for (int k = 0; k < Data.Boxes.Length; k++)
            {
                MapBox g = Data.Boxes[k];
                double top = g.Cy + g.Hy;
                if (!IsGround(k) || Math.Abs(x - g.Cx) > g.Hx || Math.Abs(z - g.Cz) > g.Hz || !HasRoom(x, top, z) || !Hides(x, top, z))
                    continue;
                var p = new Vector3((float)x, (float)top, (float)z);
                bool known = false;
                foreach (Vector3 q in into)
                    known |= (q - p).sqrMagnitude < 0.25f;
                if (!known)
                    into.Add(p);
            }
        }

        // whether a bot's body stands free at (x, y, z), with floor under all of it
        bool HasRoom(double x, double y, double z)
        {
            foreach (MapBox b in Data.Boxes)
            {
                double ex = Reach(b.Xx, b.Yx, b.Zx, b), ey = Reach(b.Xy, b.Yy, b.Zy, b), ez = Reach(b.Xz, b.Yz, b.Zz, b);
                if (Math.Abs(x - b.Cx) < ex + CoverRoom && Math.Abs(z - b.Cz) < ez + CoverRoom && b.Cy + ey > y + 0.01 && b.Cy - ey < y + CoverTall)
                    return false;
            }
            foreach (double sx in Corners)
                foreach (double sz in Corners)
                {
                    bool floor = false;
                    for (int k = 0; k < Data.Boxes.Length && !floor; k++)
                    {
                        MapBox g = Data.Boxes[k];
                        floor = IsGround(k) && Math.Abs(g.Cy + g.Hy - y) < 0.01 && Math.Abs(x + sx - g.Cx) <= g.Hx && Math.Abs(z + sz - g.Cz) <= g.Hz;
                    }
                    if (!floor)
                        return false;
                }
            return true;
        }

        static readonly double[] Corners = { -0.3, 0.3 };

        // whether a box of the hall hides who crouches at (x, y, z): one high enough, before him or on the slant before him (the very
        // end of a wall and a post beside him hide nobody); no ramp, and not the hall's own walls (everybody in the hall sees who
        // stands at them)
        bool Hides(double x, double y, double z)
        {
            foreach (MapBox b in Data.Boxes)
            {
                double ex = Reach(b.Xx, b.Yx, b.Zx, b), ey = Reach(b.Xy, b.Yy, b.Zy, b), ez = Reach(b.Xz, b.Yz, b.Zz, b);
                if (b.Yy < 0.9999 || b.Cy - ey > y + CoverLeast || b.Cy + ey < y + CoverLeast
                    || Math.Abs(b.Cx) + ex > Data.HX + 0.05 || Math.Abs(b.Cz) + ez > Data.HZ + 0.05)
                    continue;
                // how far it is to its near side and to its far one, each way (below 0: he stands within its length)
                double nx = Math.Abs(x - b.Cx) - ex, nz = Math.Abs(z - b.Cz) - ez, fx = nx + ex * 2.0, fz = nz + ez * 2.0;
                double dx = Math.Max(0.0, nx), dz = Math.Max(0.0, nz);
                if (dx * dx + dz * dz > (CoverOff + 0.1) * (CoverOff + 0.1))
                    continue;
                if ((nz <= -CoverPast && nx > 0.0) || (nx <= -CoverPast && nz > 0.0) || Math.Max(nx, nz) <= Math.Min(fx, fz) - CoverSlant)
                    return true;
            }
            return false;
        }

        // how far box b reaches from its centre along a world axis whose parts in the box's own axes are x, y, z
        static double Reach(double x, double y, double z, in MapBox b) => Math.Abs(x) * b.Hx + Math.Abs(y) * b.Hy + Math.Abs(z) * b.Hz;

        // a step through a list of n that meets every place once and jumps far each time (about 0.618 of the list)
        static int Stride(int n)
        {
            int step = Math.Max(1, (int)(n * 0.6180339887));
            while (Common(step, n) > 1)
                step++;
            return step;
        }

        static int Common(int a, int b) => b == 0 ? a : Common(b, a % b);

        // ---------------------------------------------------------------- the match's calls

        public void SetBarriers(bool on)
        {
            foreach (GameObject n in barrierVis)
                if (n != null)
                    n.SetActive(on);
            foreach (BoxCollider shape in barrierShapes)
                if (shape != null)
                    shape.enabled = on;
        }

        public IReadOnlyList<Collider> BarrierBodies() => barrierBodies;

        public void ApplyQuality(int g)
        {
            MapLook.SetLevel(g);
            if (Fill != null)
                Fill.enabled = !WorldShort.Draws(g);            // (MapBuilder.ApplyQuality: a short program has its light as a number)
            if (Sun != null)
            {
                Sun.intensity = style.SunEnergy * (MapLook.SunHasItsOwnPass(g) ? 1f : style.SunLow);
                MapBuilder.SunShadowQuality?.Invoke(Sun, g);
            }
            OnQuality(g);
        }

        // ---------------------------------------------------------------- the end

        public void Dispose() => Dispose(null);

        public void Dispose(ICollection<Material> keep)
        {
            foreach (MeshRenderer mr in batches.Values)
                KillMesh(mr);
            batches.Clear();
            foreach (MeshRenderer[] part in props.Values)
                foreach (MeshRenderer mr in part)
                    KillMesh(mr);
            props.Clear();
            OnDispose(keep);
            kit.Materials.DestroyAll(keep);
            if (lookOn)
                MapLook.Clear();
            lookOn = false;
            if (Nav != null)
                Nav.Clear();
            Kill(Root);
        }

        static void KillMesh(MeshRenderer mr)
        {
            if (mr != null && mr.TryGetComponent(out MeshFilter mf))
                Kill(mf.sharedMesh);
        }

        /// Destroys what the map made at run time.
        protected static void Kill(UnityEngine.Object o)
        {
            if (o == null)
                return;
            if (Application.isPlaying)
                UnityEngine.Object.Destroy(o);
            else
                UnityEngine.Object.DestroyImmediate(o);
        }
    }
}
