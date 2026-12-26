// World lane: scripts/map_builder.gd at the pin 19eeff1 (lanes/world.txt STEP 1d: the layout, every collider, the
// merged meshes, the API arena.gd uses; STEP 1e: the prop sets drawn from their GLBs, the graphics levels; STEP 1f: the
// environment's look, MapLook; STEP 1g: the navigation mesh, MapNavMesh). Goldens/World/map_dump.json, Godot's own build of
// this map read back from its node tree, is what Tests/Game/World/MapBuilderTests.cs compares (nav_dump.json, Godot's bake
// of its navigation mesh, MapNavMeshTests.cs).
// '"CARGO CAGE": an original indoor warehouse duel arena (42 x 30 m hall, 9 m corrugated walls, pitched roof on steel
// trusses with hanging fluorescent tubes). Spawn alcoves sit in the middle of both short walls; the layout has
// 180-degree rotational symmetry (every piece of the west half is repeated rotated about the hall centre), so both
// spawns are equally fair. Gameplay pieces: the high ground is a 40 ft container on each side of an open centre bay
// (8.5 m of bare floor between them, so the safe zone's final 4 m circle at the hall centre is open ground; each
// container has a steel ramp and crate steps on its outer side and blocks every spawn-to-spawn sightline), long
// containers along the long walls, a walk-through container per side, a 2-high stack and a tilted container per
// side, crates, barrels, pallets, a forklift / a tank. Rendering: repeated meshes are MultiMeshes (per-instance
// container colours), static pieces are merged per material (see map_kit.gd); roof, ceiling, trusses and lamps live
// on visual layer 2 so the top-down minimap camera (cull mask 1) sees the floor plan.'
// The port keeps Godot's numbers and maths in Godot space (GodotXform) and converts where a Unity Transform or mesh is
// written (GodotSpace). The Unity tree: Root "Map" under the parent, with the region's MapNavMesh, holds "Navigation" (the
// box colliders the navigation mesh bakes from, as Godot's NavigationRegion3D), "Decor" (the spawn barriers' colliders,
// then the batches "Batch_<name>", then the prop sets "Props_<set>"), "Sun" and "Fill". Every collider is on Layers.World
// (map_builder.gd _body: Fighter.LAYER_WORLD); a renderer is on the Unity layer of its Godot visual layer
// (MapKit.UnityLayer).
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Core.Rules.Map;

namespace WolfArena.Game.World
{
    public sealed class MapBuilder : IGameMap
    {
        public const double HX = 21.0;                 // half length of the hall interior (x)
        public const double HZ = 15.0;                 // half width (z)
        public const double WALL_H = 9.0;
        public const double BAY = 6.0;
        public const double AL_D = 6.0;                // spawn alcove depth beyond the short walls
        public const double AL_HW = 3.0;               // alcove half width
        public const double AL_H = 4.6;                // alcove ceiling
        public const double EAVE_Y = 9.62;             // roof underside at the long walls
        public const double RIDGE_Y = 11.08;           // roof underside at the ridge (z = 0)
        public const double C_H = 2.591;
        public static readonly Vector3 C20 = new Vector3(6.058f, 2.591f, 2.438f);
        public static readonly Vector3 C40 = new Vector3(12.192f, 2.591f, 2.438f);
        public const double CRATE = 1.2;
        public const double BAY_HW = 4.25;             // half width of the open bay at the hall centre (between the containers)
        public const double RAMP_RUN = 4.76;           // horizontal run of the steel ramps up to the container roofs
        public const int LAYER_ROOF = 2;
        public const int LAYER_FX = 4;                 // same bit as CharacterModel.LAYER_ACTORS (not in the minimap)
        /// Corrugated walls, columns and lintels: not in the minimap camera's picture; whether the sun reaches them is the map's
        /// row's (MapStyle.WallsLit: a low sun does not graze their corrugation; Godot's high one did, and left them out).
        public const int LAYER_WALLS = 16;
        public static readonly double[] TRUSS_X = { -15.0, -9.0, -3.0, 3.0, 9.0, 15.0 };

        /// The row of paints this map is built with (MapStyle: one row a map; map_builder.gd kept its own here).
        readonly MapStyle style = MapStyle.Current;

        /// Whether it is a row of our own: then the hall has what the Godot game's has not, the crane, the painted ways and an end in another
        /// colour.
        bool Ours => style.MarksArePainted;

        /// The safe zone's radius through stage 1 and as stage 2 begins: well outside the hall (about 1.12 x its 42 m
        /// long side; the corners are 25.8 m, the spawn alcoves 27.2 m from the centre), so the evenly closing circle
        /// reaches the spawn ends only in roughly the last 35-45 s of stage 2. A tuning from an estimate of the
        /// reference mode (fitted from its minimap, not seen to the end).
        public const double ZONE_START_R = 47.0;
        public const string MAP_NAME = "CARGO CAGE";

        // _build_environment's lights: where they stand, their colours and strengths are the map's row's (MapStyle; the
        // environment is MapLook's). light_specular: the fill's is the row's too
        public const float SUN_SPECULAR = 1.0f;
        // The sun's shadow, Godot's values (shadow_bias, shadow_normal_bias, shadow_blur; directional_shadow_mode
        // PARALLEL_2_SPLITS with split_1 0.22, max_distance 48 m, fade_start 0.8). URP keeps a shadow's reach, its splits,
        // its fade and its map's size in the level's URP asset: ProjectSetup's LevelValues writes these numbers there
        // (MEDIUM up), and arena.gd apply_graphics' map, 2048, 4096 on EXTREME. Godot's biases are in its own units (scaled
        // to its texels differently from URP's), so they and the blur are kept here as data, checked against the dump.
        public const float SUN_SHADOW_BIAS = 0.04f;
        public const float SUN_SHADOW_NORMAL_BIAS = 1.2f;
        public const float SUN_SHADOW_BLUR = 1.2f;
        public const int SUN_SHADOW_SPLITS = 2;
        public const float SUN_SHADOW_SPLIT_1 = 0.22f;
        public const float SUN_SHADOW_MAX_DISTANCE = 48f;
        public const float SUN_SHADOW_FADE_START = 0.8f;

        readonly MapKit kit = new MapKit();
        bool lookOn;
        GodotXform s = GodotXform.Identity;            // current half: identity (west / A) or 180 degrees (east / B)
        int side;
        Transform nav, deco;
        readonly List<GameObject> barrierVis = new List<GameObject>();
        readonly List<BoxCollider> barrierShapes = new List<BoxCollider>();
        readonly List<Collider> barrierBodies = new List<Collider>();
        readonly List<GameObject> minor = new List<GameObject>();
        readonly List<Renderer> small = new List<Renderer>();
        readonly HashSet<(int, int)> bayCols = new HashSet<(int, int)>();   // rounded column positions already placed
        readonly List<Rect> obstacles = new List<Rect>();
        readonly List<Vector3> coverPoints = new List<Vector3>();           // Unity space
        readonly List<Vector3> coverPointsGodot = new List<Vector3>();
        readonly List<BoxCollider> colliders = new List<BoxCollider>();
        Dictionary<string, MeshRenderer> batchRenderers = new Dictionary<string, MeshRenderer>(StringComparer.Ordinal);
        Dictionary<string, MeshRenderer[]> setRenderers = new Dictionary<string, MeshRenderer[]>(StringComparer.Ordinal);

        public GameObject Root { get; private set; }
        /// map_builder.gd `nav`, the NavigationRegion3D: its NavigationMesh and its bake, on Root. Built unbaked, as Godot's:
        /// the arena bakes it after the build (arena.gd: map.nav.bake_finished.connect(_on_nav_baked);
        /// map.nav.bake_navigation_mesh(true)), here Nav.BakeFinished += ...; Nav.Bake(true).
        public MapNavMesh Nav { get; private set; }
        public Light Sun { get; private set; }
        /// map_builder.gd `fill`: the weak shadowless counter-light.
        public Light Fill { get; private set; }
        /// CARGO CAGE is map 1 of the game (Core.Rules.Map.Maps).
        public MapData Data => Maps.Of(Maps.CargoCage);
        public string MapName => MAP_NAME;
        /// Minimap area: the hall interior plus both spawn alcoves (and the wall caps around them). Godot X / Z.
        public Rect MapRect => new Rect((float)(-HX - AL_D - 0.6), (float)(-HZ - 0.6), (float)((HX + AL_D + 0.6) * 2.0),
            (float)((HZ + 0.6) * 2.0));
        /// spawn_a = Vector3(-HX - 2.0, 0, 0), facing +X (into the hall).
        public Vector3 SpawnA => GodotVec.ToUnity(V(-HX - 2.0, 0.0, 0.0));
        public float SpawnAYaw => (float)(-Math.PI * 0.5);
        /// spawn_b = Vector3(HX + 2.0, 0, 0), facing -X.
        public Vector3 SpawnB => GodotVec.ToUnity(V(HX + 2.0, 0.0, 0.0));
        public float SpawnBYaw => (float)(Math.PI * 0.5);
        public Vector3 ZoneCenter => Vector3.zero;
        public float ZoneStartRadius => (float)ZONE_START_R;
        public IReadOnlyList<Rect> Obstacles => obstacles;
        public IReadOnlyList<Vector3> CoverPoints => coverPoints;

        /// The kit (its prop sets and their placements; the batches it built).
        public MapKit Kit => kit;
        /// Every box collider in Godot's order: the navigation region's, then the spawn barriers' (under Decor).
        public IReadOnlyList<BoxCollider> Colliders => colliders;
        /// The cover points in Godot space (as map_builder.gd holds them).
        public IReadOnlyList<Vector3> CoverPointsGodot => coverPointsGodot;
        /// The batches' renderers by batch name (map_kit.gd build_batches()).
        public IReadOnlyDictionary<string, MeshRenderer> Batches => batchRenderers;
        /// The prop sets' renderers by set name, one per part of the set's prop (map_kit.gd build_sets()).
        public IReadOnlyDictionary<string, MeshRenderer[]> Props => setRenderers;

        public void Build(Transform parent)
        {
            if (Root != null)
                throw new InvalidOperationException("WolfArena: MapBuilder.Build runs once");
            Root = new GameObject("Map") { layer = Layers.World };
            Root.transform.SetParent(parent, false);
            // the navigation region: its mesh is baked from every collider under it
            nav = Child("Navigation");
            Nav = Root.AddComponent<MapNavMesh>();
            Nav.Setup(nav, new NavMeshSettings
            {
                ParsedGeometryType = NavMeshSettings.ParsedGeometry.StaticColliders,
                GeometryCollisionMask = 1u,                    // Fighter.LAYER_WORLD
                AgentRadius = 0.5f,
                AgentHeight = 1.75f,
                AgentMaxClimb = 0.25f,
                AgentMaxSlope = 40.0f,
                // Unreachable islands (roofs of containers without a ramp, crate tops) are dropped so the bot never picks
                // a destination it cannot walk to.
                RegionMinSize = 22.0f,
                FilterLowHangingObstacles = true,
                // (no ledge filter: at 0.25 m cells it rejects every slope steeper than ~26 degrees)
                FilterWalkableLowHeightSpans = true,
                FilterBakingAabbPosition = V(-HX - AL_D - 1.0, -1.0, -HZ - 1.0),
                FilterBakingAabbSize = V((HX + AL_D + 1.0) * 2.0, 7.5, (HZ + 1.0) * 2.0),
            });
            deco = Child("Decor");
            BuildEnvironment();
            ConfigureSets();
            Floor();
            RoofAll();
            for (int sd = 0; sd < 2; sd++)
            {
                side = sd;
                s = sd == 0 ? GodotXform.Identity : new GodotXform(GodotBasis.Yaw(Math.PI), Vector3.zero);
                ShellHalf();
                LayoutHalf();
            }
            s = GodotXform.Identity;
            side = 0;
            batchRenderers = kit.BuildBatches(deco);
            setRenderers = kit.BuildSets(deco);
            CollectQualityGroups();
            MakeCoverPoints();
            colliders.AddRange(nav.GetComponentsInChildren<BoxCollider>(true));
            kit.GroupColliders(colliders);           // steel or wood, for the bullets (the rest is concrete)
            colliders.AddRange(barrierShapes);
            foreach (BoxCollider cs in barrierShapes)
                if (!barrierBodies.Contains(cs))
                    barrierBodies.Add(cs);
        }

        /// Destroys what Build made: the tree under Root, and the batch and prop meshes and the materials, which are
        /// made at run time and so are not freed with the GameObjects (Godot frees them with their last reference).
        /// The GLB models stay: they are assets.
        public void Dispose() => Dispose(null);

        /// Dispose, but the materials in `keep` stay (ShaderWarmup.Kept, the shader warm-up's: Godot's kept materials
        /// outlive the map that made them).
        public void Dispose(ICollection<Material> keep)
        {
            foreach (MeshRenderer mr in batchRenderers.Values)
                KillMesh(mr);
            batchRenderers.Clear();
            foreach (MeshRenderer[] part in setRenderers.Values)
                foreach (MeshRenderer mr in part)
                    KillMesh(mr);
            setRenderers.Clear();
            kit.Materials.DestroyAll(keep);
            if (lookOn)
                MapLook.Clear();
            lookOn = false;
            if (Nav != null)
                Nav.Clear();             // off the navigation map now, not at the end of the frame (Destroy in play)
            Kill(Root);
        }

        static void KillMesh(MeshRenderer mr)
        {
            if (mr != null && mr.TryGetComponent(out MeshFilter mf))
                Kill(mf.sharedMesh);
        }

        static void Kill(UnityEngine.Object o)
        {
            if (o == null)
                return;
            if (Application.isPlaying)
                UnityEngine.Object.Destroy(o);
            else
                UnityEngine.Object.DestroyImmediate(o);
        }

        Transform Child(string name)
        {
            var go = new GameObject(name) { layer = Layers.World };
            go.transform.SetParent(Root.transform, false);
            return go.transform;
        }

        static Vector3 V(double x, double y, double z) => new Vector3((float)x, (float)y, (float)z);

        static Vector2 V2(double x, double y) => new Vector2((float)x, (float)y);

        static double Rad(double deg) => deg * (Math.PI / 180.0);

        // ---------------------------------------------------------------- environment / API

        /// _build_environment: the WorldEnvironment (its sky, ambient light, fog, tone map and adjustments: MapLook, on
        /// for every world shader until Dispose; the sky is RenderSettings.skybox, which a camera shows with clearFlags
        /// Skybox) and the two lights, Sun and Fill, as the map's row has them (MapStyle). Where the row keeps the sun off the
        /// walls (Godot's light_cull_mask leaves LAYER_WALLS out), the wall renderers have the materials it does not reach
        /// (MapMaterials.Get sunLit false), and its culling mask says the same. The fill's leaves the walls out always: a light
        /// more on each wall would cost every pixel of it, and the sky's light is enough there.
        void BuildEnvironment()
        {
            MapLook.Apply();
            lookOn = true;
            // One low warm sun: long, soft-coloured container and crate shadows.
            Sun = MakeLight("Sun", style.SunDegrees, style.SunColor, style.SunEnergy, true, style.WallsLit);
            // Weak, shadowless counter-light from the other side, low (daylight bounced off the far walls): faces the
            // sun never reaches keep some direction in their shading, so container ribs and crate edges still read on
            // the shaded sides.
            Fill = MakeLight("Fill", style.FillDegrees, style.FillColor, style.FillEnergy, false, false);
            WorldShort.SetFill(Fill);
            MapLook.SetFillSpecular(style.FillSpecular);     // [sp-lineup] kept for when the map's look draws again after the lobby's
        }

        Light MakeLight(string name, Vector3 rotationDegrees, Color color, float energy, bool shadows, bool walls)
        {
            var go = new GameObject(name) { layer = Layers.World };
            go.transform.SetParent(Root.transform, false);
            var euler = new Vector3((float)Rad(rotationDegrees.x), (float)Rad(rotationDegrees.y), (float)Rad(rotationDegrees.z));
            go.transform.localRotation = GodotBasis.FromEulerYxz(euler).ToUnity();
            var light = go.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = color;
            light.intensity = energy;
            light.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            light.cullingMask = walls ? ~0 : ~(1 << Layers.Walls);
            return light;
        }

        /// "Red spawn barriers during the prep phase: glowing wall + floor strip at both alcove mouths, red tint inside
        /// the alcoves, colliders only while on." Godot switches the shapes with set_deferred, so they change at the
        /// end of the frame; Unity's colliders change at once (a sight check skips them anyway: BarrierBodies()).
        public void SetBarriers(bool on)
        {
            foreach (GameObject n in barrierVis)
                if (n != null)
                    n.SetActive(on);
            foreach (BoxCollider cs in barrierShapes)
                if (cs != null)
                    cs.enabled = on;
        }

        /// "The spawn barriers' bodies, for a sight check that must not count them (they open as the fight starts, but
        /// only with the next physics step)." The same list on every call (made once by Build: a sight check may ask
        /// every frame).
        public IReadOnlyList<Collider> BarrierBodies() => barrierBodies;

        /// [sp-lineup] map_builder.gd apply_quality's soft-shadow filter, which URP keeps with the light: SunShadow.cs sets
        /// this at the game's start and gets the map's sun and the graphics level at each ApplyQuality, to give the light
        /// URP's filter for ArenaLookRules.SunSoftFilter (Low for SOFT_LOW, Medium for SOFT_MEDIUM). Null: nothing done.
        public static Action<Light, int> SunShadowQuality { get; set; }

        /// "Graphics quality 0..3 (LOW..EXTREME): minor decoration hidden on LOW, small props cast shadows on HIGH /
        /// EXTREME only (containers, ramps and the high ground always do; props flat against the walls - roll-up doors,
        /// fire cabinets - and the thin bollards never do: their shadows are hardly visible but cost two draw calls per
        /// part)." The minor decoration: the batches signs, roof_detail, wall_detail; the small props: the sets crate,
        /// barrel, pallet, forklift, tank. The signs stay on LOW where the map's row says so (MapStyle.SignsOnLow: ours does).
        /// Godot's apply_quality also sets the sun's soft-shadow filter (directional_soft_shadow_filter_set_quality:
        /// SOFT_LOW, the Compatibility renderer's 5-tap PCF, below EXTREME; SOFT_MEDIUM, 13 taps, on EXTREME), and arena.gd
        /// turns the sun's shadows on from MEDIUM up: soft from there up in the levels' URP assets (ProjectSetup), and the
        /// filter with the light, SunShadow.cs, to which SunShadowQuality hands the sun and the level.
        /// [sp-lineup] Each level's choice is Core.Rules ArenaLookRules (SunShadow, SunSoftFilter, ShadowAtlas).
        /// The look follows the level too (MapLook.SetLevel): arena.gd's apply_graphics turns the sun's shadows on from
        /// MEDIUM up (Godot then draws the sun in a pass of its own) and the glow off on LOW (its 3D buffer clips at 1.0). On
        /// LOW, without that pass, the sun and the sky's light have the strengths the map's row has for it (MapStyle SunLow, SkyLow).
        /// The fill light is off where a short program draws the level: it has that light as a number (WorldShort.SetFill), and a
        /// second lamp would only be sorted and handed to every object for nothing.
        public void ApplyQuality(int g)
        {
            MapLook.SetLevel(g);
            if (Fill != null)
                Fill.enabled = !WorldShort.Draws(g);
            if (Sun != null)
            {
                Sun.intensity = style.SunEnergy * (MapLook.SunHasItsOwnPass(g) ? 1f : style.SunLow);
                SunShadowQuality?.Invoke(Sun, g);       // [sp-lineup]
            }
            foreach (GameObject n in minor)
                if (n != null)
                    n.SetActive(g >= 1);
            foreach (Renderer gi in small)
                if (gi != null)
                    gi.shadowCastingMode = g >= 2 ? ShadowCastingMode.On : ShadowCastingMode.Off;
        }

        void CollectQualityGroups()
        {
            foreach (string key in new[] { "signs", "roof_detail", "wall_detail" })
                if ((key != "signs" || !style.SignsOnLow) && batchRenderers.TryGetValue(key, out MeshRenderer mr))
                    minor.Add(mr.gameObject);
            foreach (string key in new[] { "crate", "barrel", "pallet", "forklift", "tank" })
                if (setRenderers.TryGetValue(key, out MeshRenderer[] nodes))
                    small.AddRange(nodes);
            foreach (string key in new[] { "bollard", "fire_cabinet", "door" })
                if (setRenderers.TryGetValue(key, out MeshRenderer[] nodes))
                    foreach (MeshRenderer n in nodes)
                        n.shadowCastingMode = ShadowCastingMode.Off;
            foreach (string key in new[] { "barrier", "barrier_fog" })
                if (batchRenderers.TryGetValue(key, out MeshRenderer mr))
                {
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    barrierVis.Add(mr.gameObject);
                }
        }

        // ---------------------------------------------------------------- placement helpers

        /// Transform in the current half (the west half is authored; the east half is rotated 180 deg).
        GodotXform Xf(Vector3 pos, double yawDeg = 0.0) => s * new GodotXform(GodotBasis.Yaw(Rad(yawDeg)), pos);

        Vector3 P(Vector3 pos) => s * pos;

        Vector3 Dir(Vector3 v) => s.Basis * v;

        BoxCollider Body(GodotXform xf, Vector3 size, Transform parent = null)
        {
            var body = new GameObject("Collider") { layer = Layers.World };
            body.transform.SetParent(parent != null ? parent : nav, false);
            body.transform.localPosition = GodotVec.ToUnity(xf.Origin);
            body.transform.localRotation = xf.Basis.ToUnity();
            var cs = body.AddComponent<BoxCollider>();
            cs.size = size;
            return cs;
        }

        /// "Box collider (centre transform, already in world space) on the world layer, parented under the navigation
        /// region so the navmesh bakes from it; footprint -> obstacles."
        void Collider(Vector3 size, GodotXform xf, bool footprint = true)
        {
            Body(xf, size);
            if (footprint)
                Footprint(size, xf);
        }

        void Footprint(Vector3 size, GodotXform xf)
        {
            // rotated boxes: the AABB of the rotated box corners on the floor plane
            Vector3 h = size * 0.5f;
            var mn = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            var mx = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            foreach (float sx in Signs)
                foreach (float sy in Signs)
                    foreach (float sz in Signs)
                    {
                        Vector3 c = xf * new Vector3(h.x * sx, h.y * sy, h.z * sz);
                        mn = new Vector2(Math.Min(mn.x, c.x), Math.Min(mn.y, c.z));
                        mx = new Vector2(Math.Max(mx.x, c.x), Math.Max(mx.y, c.z));
                    }
            obstacles.Add(new Rect(mn, mx - mn));
        }

        static readonly float[] Signs = { -1f, 1f };

        // ---------------------------------------------------------------- prop sets (MultiMeshes)

        static KeyValuePair<string, string>[] O(params string[] pairs)
        {
            var o = new KeyValuePair<string, string>[pairs.Length / 2];
            for (int i = 0; i < o.Length; i++)
                o[i] = new KeyValuePair<string, string>(pairs[2 * i], pairs[2 * i + 1]);
            return o;
        }

        static MapKit.FallbackPart B(string mat, double sx, double sy, double sz, double cx, double cy, double cz) =>
            MapKit.FallbackPart.Box(mat, V(sx, sy, sz), V(cx, cy, cz));

        static MapKit.FallbackPart Cyl(string mat, double r, double length, double cx, double cy, double cz, string axis) =>
            MapKit.FallbackPart.Cyl(mat, (float)r, (float)length, V(cx, cy, cz), axis);

        static MapKit.FallbackPart Sph(string mat, double r, double cx, double cy, double cz, double kx, double ky, double kz) =>
            MapKit.FallbackPart.Sph(mat, (float)r, V(cx, cy, cz), V(kx, ky, kz));

        void ConfigureSets()
        {
            KeyValuePair<string, string>[] cont = O("paint", "paint", "metal", "metal_dark", "rubber", "rubber", "wood", "wood_floor");
            kit.SetConfig("c40", "container_40", cont, 1, 1, true);
            kit.SetFallback("c40", MapKit.FallbackPart.Box("paint", C40, V(0, C_H * 0.5, 0)));
            kit.SetConfig("c20", "container", cont, 1, 1, true);
            kit.SetFallback("c20", MapKit.FallbackPart.Box("paint", C20, V(0, C_H * 0.5, 0)));
            // the walk-through container gets the finer paint (its walls are seen from close up inside) and a darker
            // inside (see _container_material in map_kit.gd)
            kit.SetConfig("copen", "container_open", O("paint", "paint_fine", "metal", "metal_dark", "rubber", "rubber", "wood", "wood_open"), 1, 1, true);
            kit.SetFallback("copen", B("paint", 6.058, 0.12, 2.438, 0, 2.53, 0), B("paint", 6.058, 2.591, 0.07, 0, 1.3, -1.18),
                B("paint", 6.058, 2.591, 0.07, 0, 1.3, 1.18), B("wood_floor", 6.0, 0.12, 2.3, 0, 0.06, 0));
            kit.SetConfig("crate", "crate", O("wooddark", "crate_dark", "wood", "crate"), 1);
            kit.SetFallback("crate", B("crate", CRATE, CRATE, CRATE, 0, CRATE * 0.5, 0));
            kit.SetConfig("bay", "wall_bay", O("walllower", "wall_lower", "wallupper", "wall_upper", "steel", "steel", "frame", "frame", "glass", "window"), 0, LAYER_WALLS, Ours);
            kit.SetFallback("bay", B("wall_lower", 6.0, 2.6, 0.25, 0, 1.3, 0), B("wall_upper", 6.0, 6.4, 0.25, 0, 5.8, 0));
            kit.SetConfig("column", "wall_column", O("steel", "steel"), 0, LAYER_WALLS);
            kit.SetFallback("column", B("steel", 0.32, 9.0, 0.32, 0, 4.5, 0));
            kit.SetConfig("door", "rollup_door", O("shutter", "shutter", "steel", "steel", "yellow", style.DoorBand, "black", "black"), 1);
            kit.SetFallback("door", B("shutter", 4.4, 5.0, 0.12, 0, 2.5, -0.12), B("steel", 5.0, 0.6, 0.45, 0, 5.3, -0.22));
            kit.SetConfig("truss", "roof_truss", O("truss", "truss"), 0, LAYER_ROOF);
            kit.SetFallback("truss", B("truss", 30.0, 0.17, 0.17, 0, 0.085, 0), B("truss", 30.0, 0.15, 0.15, 0, 1.2, 0),
                B("truss", 0.15, 2.0, 0.15, 0, 1.0, 0));
            kit.SetConfig("lamps", "lamp_tube", O("lamphousing", "lamp_housing", "steel", "steel", "lamp", "lamp"), 0, LAYER_ROOF);
            kit.SetFallback("lamps", B("steel", 0.02, 1.12, 0.02, -0.55, -0.56, 0), B("steel", 0.02, 1.12, 0.02, 0.55, -0.56, 0),
                B("lamp_housing", 1.4, 0.08, 0.26, 0, -1.16, 0), B("lamp", 1.32, 0.04, 0.16, 0, -1.215, 0));
            kit.SetConfig("barrel", "barrel", O("paint", "barrel_paint", "metal", "metal"), 1, 1, true);
            kit.SetFallback("barrel", B("barrel_paint", 0.585, 0.88, 0.585, 0, 0.44, 0));
            kit.SetConfig("pallet", "pallet", O("wooddark", "pallet_dark", "wood", "pallet"), 1);
            kit.SetFallback("pallet", B("pallet", 1.2, 0.144, 0.8, 0, 0.072, 0));
            kit.SetConfig("bollard", "bollard", O("yellow", "yellow", "black", "black"), 1);
            kit.SetFallback("bollard", B("yellow", 0.16, 1.1, 0.16, 0, 0.55, 0));
            kit.SetConfig("fire_cabinet", "fire_cabinet", O("redpaint", "red_paint", "glass", "glass_small", "metal", "metal", "black", "black"), 1);
            kit.SetFallback("fire_cabinet", B("red_paint", 0.75, 0.95, 0.22, 0, 1.375, -0.11), B("red_paint", 0.17, 0.5, 0.17, 0.58, 0.25, -0.14));
            kit.SetConfig("forklift", "forklift", O("paint", "fork_body", "body", "fork_body", "yellow", "fork_body", "metal", "metal_dark",
                "steel", "metal_dark", "rubber", "rubber", "tire", "rubber", "black", "black", "glass", "glass_small", "seat", "black"), 1);
            kit.SetFallback("forklift",
                B("fork_body", 1.15, 0.55, 2.0, 0, 0.55, 0.15), B("fork_body", 1.15, 0.75, 0.55, 0, 0.95, 0.95),
                Cyl("fork_body", 0.3, 1.15, 0, 1.32, 1.0, "x"),
                B("black", 0.5, 0.14, 0.5, 0, 1.2, 0.35), B("black", 0.5, 0.5, 0.1, 0, 1.5, 0.62),
                B("black", 0.07, 1.3, 0.07, -0.52, 1.5, -0.35), B("black", 0.07, 1.3, 0.07, 0.52, 1.5, -0.35),
                B("black", 0.07, 1.0, 0.07, -0.52, 1.65, 0.78), B("black", 0.07, 1.0, 0.07, 0.52, 1.65, 0.78),
                B("black", 1.12, 0.06, 1.25, 0, 2.17, 0.22), Cyl("black", 0.17, 0.04, 0, 1.48, -0.12, "y"),
                B("metal_dark", 0.1, 2.3, 0.12, -0.36, 1.18, -1.0), B("metal_dark", 0.1, 2.3, 0.12, 0.36, 1.18, -1.0),
                B("metal_dark", 0.82, 0.08, 0.1, 0, 2.25, -1.0), B("metal_dark", 0.9, 0.42, 0.08, 0, 0.45, -1.1),
                B("metal_dark", 0.12, 0.05, 1.1, -0.25, 0.08, -1.65), B("metal_dark", 0.12, 0.05, 1.1, 0.25, 0.08, -1.65),
                Cyl("rubber", 0.3, 0.24, -0.5, 0.3, -0.6, "x"), Cyl("rubber", 0.3, 0.24, 0.5, 0.3, -0.6, "x"),
                Cyl("rubber", 0.25, 0.22, -0.5, 0.25, 0.8, "x"), Cyl("rubber", 0.25, 0.22, 0.5, 0.25, 0.8, "x"),
                Cyl("yellow", 0.06, 0.1, 0, 2.25, 0.7, "y"));
            kit.SetConfig("tank", "tank", O("tank", "tank", "body", "tank", "paint", "tank", "metal", "metal_dark", "steel", "metal_dark",
                "frame", "metal_dark", "yellow", "yellow", "black", "black", "red", "red_paint"), 1);
            kit.SetFallback("tank",
                Cyl("tank", 0.85, 2.7, 0, 1.3, 0, "x"), Sph("tank", 0.85, -1.35, 1.3, 0, 0.42, 1, 1),
                Sph("tank", 0.85, 1.35, 1.3, 0, 0.42, 1, 1), Cyl("metal_dark", 0.87, 0.08, -0.7, 1.3, 0, "x"),
                Cyl("metal_dark", 0.87, 0.08, 0.7, 1.3, 0, "x"),
                B("metal_dark", 0.3, 0.55, 1.4, -0.9, 0.27, 0), B("metal_dark", 0.3, 0.55, 1.4, 0.9, 0.27, 0),
                Cyl("tank", 0.24, 0.3, 0.3, 2.18, 0, "y"), Cyl("metal_dark", 0.27, 0.05, 0.3, 2.33, 0, "y"),
                Cyl("yellow", 0.06, 0.9, -1.1, 0.45, 0.55, "y"), Cyl("red_paint", 0.11, 0.06, -1.1, 0.9, 0.55, "y"),
                B("metal_dark", 0.05, 2.2, 0.05, 1.75, 1.1, -0.22), B("metal_dark", 0.05, 2.2, 0.05, 1.75, 1.1, 0.22),
                B("metal_dark", 0.04, 0.04, 0.44, 1.75, 0.5, 0), B("metal_dark", 0.04, 0.04, 0.44, 1.75, 0.9, 0),
                B("metal_dark", 0.04, 0.04, 0.44, 1.75, 1.3, 0), B("metal_dark", 0.04, 0.04, 0.44, 1.75, 1.7, 0),
                B("yellow", 0.6, 0.04, 0.03, 0.0, 1.3, 0.86));
        }

        // ---------------------------------------------------------------- floor

        void Floor()
        {
            kit.BatchConfig("floor", 1, false);
            // hall + both alcoves (slab joints every 4 m, centred on the hall)
            var rects = new[]
            {
                new Rect((float)(-HX - 0.3), (float)(-HZ - 0.3), (float)(HX * 2.0 + 0.6), (float)(HZ * 2.0 + 0.6)),
                new Rect((float)(-HX - AL_D - 0.3), (float)(-AL_HW - 0.3), (float)(AL_D + 0.1), (float)(AL_HW * 2.0 + 0.6)),
                new Rect((float)(HX + 0.2), (float)(-AL_HW - 0.3), (float)(AL_D + 0.1), (float)(AL_HW * 2.0 + 0.6)),
            };
            foreach (Rect r in rects)
            {
                float ex = r.x + r.width, ey = r.y + r.height;     // Rect2.end
                var pts = new[] { new Vector3(r.x, 0f, r.y), new Vector3(ex, 0f, r.y), new Vector3(ex, 0f, ey), new Vector3(r.x, 0f, ey) };
                var uvs = new Vector2[4];
                for (int i = 0; i < 4; i++)
                    uvs[i] = new Vector2(pts[i].x, pts[i].z) / 4f + new Vector2(0.5f, 0.5f);
                kit.Quad("floor", "floor", pts, uvs, Vector3.up);
            }
            // dark ground around the building: only the top-down minimap camera ever sees it
            double g = 70.0;
            kit.Quad("floor", "void", new[] { V(-g, -0.06, -g), V(g, -0.06, -g), V(g, -0.06, g), V(-g, -0.06, g) },
                new[] { Vector2.zero, Vector2.one, Vector2.one, Vector2.zero }, Vector3.up);
            // floor colliders only inside the building (no navmesh outside the walls)
            Collider(V(HX * 2.0 + 1.4, 2.0, HZ * 2.0 + 1.4), new GodotXform(GodotBasis.Identity, V(0, -1, 0)), false);
            foreach (double sx in new[] { -1.0, 1.0 })
                Collider(V(AL_D + 0.8, 2.0, AL_HW * 2.0 + 1.4), new GodotXform(GodotBasis.Identity, V(sx * (HX + AL_D * 0.5), -1, 0)), false);
        }

        /// "Flat floor decal (hatched pad, hazard strip, painted line) in the current half: centre `c` in authored
        /// (west-half) coordinates, `size` in metres, turned `yaw_deg` about Y, `uv_scale` texture repeats per metre on
        /// each side, `y` above the floor."
        void Decal(string matKey, Vector3 c, Vector2 size, double yawDeg, Vector2 uvScale, double y = 0.012)
        {
            GodotBasis b = GodotBasis.Yaw(Rad(yawDeg));
            double hx = size.x * 0.5;
            double hz = size.y * 0.5;
            var loc = new[] { V(-hx, 0, -hz), V(hx, 0, -hz), V(hx, 0, hz), V(-hx, 0, hz) };
            var pts = new Vector3[4];
            for (int i = 0; i < 4; i++)
                pts[i] = P(c + b * loc[i] + V(0, y, 0));
            var uvs = new[]
            {
                V2(0, 0), V2(size.x * uvScale.x, 0), V2(size.x * uvScale.x, size.y * uvScale.y), V2(0, size.y * uvScale.y),
            };
            kit.Quad("floor", matKey, pts, uvs, Vector3.up);
        }

        void HatchPad(Vector3 c, Vector2 size)
        {
            // the hatch texture is one framed pad: stretch it over the whole rectangle
            GodotBasis b = GodotBasis.Identity;
            double hx = size.x * 0.5;
            double hz = size.y * 0.5;
            var loc = new[] { V(-hx, 0, -hz), V(hx, 0, -hz), V(hx, 0, hz), V(-hx, 0, hz) };
            var pts = new Vector3[4];
            for (int i = 0; i < 4; i++)
                pts[i] = P(c + b * loc[i] + V(0, 0.01, 0));
            kit.Quad("floor", "hatch", pts, new[] { V2(0, 0), V2(1, 0), V2(1, 1), V2(0, 1) }, Vector3.up,
                style.MarksArePainted ? Color.white : (Color?)null);
        }

        void HazardStrip(Vector3 a, Vector3 b, double width = 0.45)
        {
            Vector3 d = b - a;
            double length = d.magnitude;
            double yaw = Math.Atan2(-d.z, d.x) * (180.0 / Math.PI);
            Decal("hazard", (a + b) * 0.5f, V2(length, width), yaw, Vector2.one, 0.014);
        }

        void DashedLine(Vector3 a, Vector3 b, double dash = 1.0, double gap = 0.7, double width = 0.12)
        {
            Vector3 d = b - a;
            double length = d.magnitude;
            Vector3 dir = d / (float)length;
            double yaw = Math.Atan2(-dir.z, dir.x) * (180.0 / Math.PI);
            double t = 0.0;
            while (t < length - 0.05)
            {
                double e = Math.Min(t + dash, length);
                Decal("line_paint", a + dir * (float)((t + e) * 0.5), V2(e - t, width), yaw, Vector2.one, 0.011);
                t = e + gap;
            }
        }

        static readonly int[][] AoCorners = { new[] { 0, 0 }, new[] { 1, 0 }, new[] { 1, 1 }, new[] { 0, 1 } };

        /// "Soft contact shadow around a rectangular footprint (authored coords, yaw in degrees): a 9-slice of the
        /// contact-shadow cell of floor_decals.png, margin m wide, strength 0..1."
        void Ao(Vector3 c, Vector2 size, double yawDeg, double m = 0.55, double strength = 0.75)
        {
            GodotBasis b = GodotBasis.Yaw(Rad(yawDeg));
            double[] xs = { -size.x * 0.5 - m, -size.x * 0.5, size.x * 0.5, size.x * 0.5 + m };
            double[] zs = { -size.y * 0.5 - m, -size.y * 0.5, size.y * 0.5, size.y * 0.5 + m };
            double[] us = { 0.0, 0.25, 0.25, 0.5 };
            var col = new Color(1f, 1f, 1f, (float)strength);
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++)
                {
                    if (i == 1 && j == 1)
                        continue;           // under the object: never visible
                    var pts = new Vector3[4];
                    var uvs = new Vector2[4];
                    for (int k = 0; k < 4; k++)
                    {
                        int ki = i + AoCorners[k][0], kj = j + AoCorners[k][1];
                        pts[k] = P(c + b * V(xs[ki], 0, zs[kj]) + V(0, 0.007, 0));
                        uvs[k] = V2(us[ki], us[kj]);
                    }
                    kit.Quad("floor", "decals", pts, uvs, Vector3.up, col);
                }
        }

        /// "Darkening strip along a wall base: a/b on the wall line, n = inward normal (authored coords)."
        void AoStrip(Vector3 a, Vector3 b, Vector3 n, double width = 0.8, double strength = 0.55)
        {
            Vector3 y = V(0, 0.006, 0);
            var pts = new[] { P(a + y), P(b + y), P(b + n * (float)width + y), P(a + n * (float)width + y) };
            kit.Quad("floor", "decals", pts, new[] { V2(0.25, 0.25), V2(0.25, 0.25), V2(0.0, 0.25), V2(0.0, 0.25) },
                Vector3.up, new Color(1f, 1f, 1f, (float)strength));
        }

        /// "Floor overlay from the decal atlas: cell 1 oil stain, 2 grime, 3 tyre marks."
        void Stain(int cell, Vector3 c, Vector2 size, double yawDeg, double strength = 1.0)
        {
            GodotBasis b = GodotBasis.Yaw(Rad(yawDeg));
            double u0 = (cell % 2) * 0.5;
            double v0 = (cell / 2) * 0.5;
            double hx = size.x * 0.5;
            double hz = size.y * 0.5;
            var loc = new[] { V(-hx, 0, -hz), V(hx, 0, -hz), V(hx, 0, hz), V(-hx, 0, hz) };
            var pts = new Vector3[4];
            for (int i = 0; i < 4; i++)
                pts[i] = P(c + b * loc[i] + V(0, 0.008, 0));
            var uvs = new[] { V2(u0, v0), V2(u0 + 0.5, v0), V2(u0 + 0.5, v0 + 0.5), V2(u0, v0 + 0.5) };
            kit.Quad("floor", "decals", pts, uvs, Vector3.up, new Color(1f, 1f, 1f, (float)strength));
        }

        // ---------------------------------------------------------------- hall shell (per half)

        /// "One wall run along a straight line: bays (MultiMesh), a collider, a white top cap for the minimap. a/b are
        /// the run ends ON the inner wall line, n = inward normal (all authored coords)." end: a wall at the hall's short end or round the
        /// start there: the lower part of ours is brick at the second one, river green at the first and along the hall, so that one look
        /// says which way one faces.
        void WallRun(Vector3 a, Vector3 b, Vector3 n, bool end = false)
        {
            Color paint = !Ours ? Color.white : end && side == 1 ? style.BoxBrick : style.WallLower;
            double length = Vector3.Distance(a, b);
            Vector3 along = (b - a) / (float)length;
            Vector3 wa = P(a);
            Vector3 wb = P(b);
            Vector3 wn = Dir(n);
            Vector3 wal = Dir(along);
            double yaw = Math.Atan2(-wn.x, -wn.z);       // bay front (-Z) faces the hall
            GodotBasis basis = GodotBasis.Yaw(yaw);
            long bays = (long)Math.Round(length / BAY, MidpointRounding.AwayFromZero);
            for (long i = 0; i < bays; i++)
                kit.Add("bay", new GodotXform(basis, wa + wal * (float)(BAY * (i + 0.5)) - wn * 0.045f), paint);
            // collider: inner face 0.08 in front of the cladding crests, 0.7 thick
            Vector3 mid = (wa + wb) * 0.5f + wn * (float)(0.08 - 0.35) + V(0, WALL_H * 0.5, 0);
            GodotBasis cb = GodotBasis.Yaw(yaw);
            Collider(V(length + 0.1, WALL_H, 0.7), new GodotXform(cb, mid), false);
            // soft darkening of the floor along the wall base
            AoStrip(a, b, n, 0.9, 0.5);
            // white cap on top of the wall: the minimap's outline
            kit.BatchConfig("caps", 1, false);
            kit.Box("caps", "white_cap", V(length + 0.5, 0.06, 0.5),
                new GodotXform(cb, (wa + wb) * 0.5f - wn * 0.06f + V(0, WALL_H + 0.03, 0)), 1.0, new[] { "-x", "+x", "-z", "+z", "-y" });
        }

        void Column(Vector3 pos, double yawDeg)
        {
            Vector3 w = P(pos);
            (int, int) key = ((int)Math.Round(w.x * 10.0, MidpointRounding.AwayFromZero),
                (int)Math.Round(w.z * 10.0, MidpointRounding.AwayFromZero));
            if (!bayCols.Add(key))
                return;
            GodotXform xf = Xf(pos, yawDeg);
            kit.Add("column", xf);
            Collider(V(0.4, WALL_H, 0.42), new GodotXform(xf.Basis, xf.Origin + V(0, WALL_H * 0.5, 0)), false);
        }

        void ShellHalf()
        {
            // The west half authors the whole north wall (the 180-degree copy becomes the south wall) and the west short
            // wall with its alcove (the copy becomes the east wall + alcove B).
            WallRun(V(-HX, 0, -HZ), V(HX, 0, -HZ), V(0, 0, 1));
            // short wall (west) with the alcove opening in the middle bay
            WallRun(V(-HX, 0, -HZ), V(-HX, 0, -AL_HW), V(1, 0, 0), true);
            WallRun(V(-HX, 0, AL_HW), V(-HX, 0, HZ), V(1, 0, 0), true);
            // spawn alcove: back + two sides
            WallRun(V(-HX - AL_D, 0, -AL_HW), V(-HX - AL_D, 0, AL_HW), V(1, 0, 0), true);
            WallRun(V(-HX - AL_D, 0, -AL_HW), V(-HX, 0, -AL_HW), V(0, 0, 1), true);
            WallRun(V(-HX - AL_D, 0, AL_HW), V(-HX, 0, AL_HW), V(0, 0, -1), true);
            // columns at the bay joints (in front of the wall, flanges toward the hall)
            double off = 0.24;
            for (int i = 0; i < 8; i++)
            {
                double x = -HX + BAY * i;
                x += i == 0 ? off : (i == 7 ? -off : 0.0);
                Column(V(x, 0, -HZ + off), 180.0);
            }
            foreach (double z in new[] { -HZ + BAY, -AL_HW - off, AL_HW + off, HZ - BAY })
                Column(V(-HX + off, 0, z), -90.0);
            Column(V(-HX - AL_D + off, 0, -AL_HW + off), -90.0);
            Column(V(-HX - AL_D + off, 0, AL_HW - off), -90.0);
            // lintel above the alcove mouth + header beam with a gauge board (Godot's: hazard stripes) + alcove ceiling (layer 2)
            kit.BatchConfig("shell", LAYER_WALLS, false);
            Vector3 lintel = V(0.25, WALL_H - AL_H, AL_HW * 2.0 + 0.5);
            kit.Box("shell", "header", lintel, Xf(V(-HX - 0.08, AL_H + lintel.y * 0.5, 0)), 1.0, new[] { "-x" });
            kit.Box("shell", style.GateBeam, V(0.36, 0.32, AL_HW * 2.0 + 0.4), Xf(V(-HX + 0.06, AL_H - 0.12, 0)), 1.0);
            kit.BatchConfig("ceiling", LAYER_ROOF, false);
            kit.Box("ceiling", "roof", V(AL_D + 0.2, 0.15, AL_HW * 2.0 + 0.3), Xf(V(-HX - AL_D * 0.5, AL_H + 0.075, 0)), 0.5);
            // flush ceiling lights in the alcove
            foreach (double z in new[] { -1.4, 1.4 })
            {
                kit.Box("ceiling", "lamp_housing", V(1.5, 0.06, 0.3), Xf(V(-HX - AL_D * 0.5, AL_H - 0.03, z)), 1.0, new[] { "+y" });
                kit.Box("ceiling", "lamp", V(1.36, 0.03, 0.18), Xf(V(-HX - AL_D * 0.5, AL_H - 0.065, z)), 1.0, new[] { "+y" });
            }
            Collider(V(AL_D + 0.4, 0.3, AL_HW * 2.0 + 0.4), Xf(V(-HX - AL_D * 0.5, AL_H + 0.15, 0)), false);
            Collider(V(0.4, WALL_H - AL_H, AL_HW * 2.0 + 0.4), Xf(V(-HX - 0.1, AL_H + (WALL_H - AL_H) * 0.5, 0)), false);
            // spawn barrier (prep phase): glowing wall + floor strip at the mouth, red tint inside
            BarrierHalf();
            // roll-up door on the north wall, fire cabinets
            WallProp("door", V(-6.0, 0, -HZ), V(0, 0, 1));
            Collider(V(5.0, 5.6, 0.5), Xf(V(-6.0, 2.8, -HZ + 0.25)), false);
            WallProp("fire_cabinet", V(-HX, 0, -7.4), V(1, 0, 0));
            Collider(V(0.3, 1.0, 0.8), Xf(V(-HX + 0.15, 1.38, -7.4)), false);
            WallProp("fire_cabinet", V(-12.9, 0, -HZ), V(0, 0, 1));
            Collider(V(0.8, 1.0, 0.3), Xf(V(-12.9, 1.38, -HZ + 0.15)), false);
            WallDetails();
            // signs: area letter over the alcove (ours is read from the other end of the hall), SAFE inside, chevrons toward the exit
            Sign(side == 0 ? 0 : 1, V(-HX + 0.1, Ours ? 6.8 : 6.7, 0), V(1, 0, 0), Ours ? 3.2 : 2.0);
            Sign(7, V(-HX - AL_D + 0.08, 3.0, 0), V(1, 0, 0), 1.5);
            Sign(6, V(-HX - 1.6, 1.45, -AL_HW + 0.08), V(0, 0, 1), 0.75);
            Sign(6, V(-HX - 1.6, 1.45, AL_HW - 0.08), V(0, 0, -1), 0.75, true);
            Sign(side == 0 ? 2 : 3, V(-12.0, 4.1, -HZ + 0.1), V(0, 0, 1), 1.5);
            Sign(4, V(-HX + 0.1, 2.0, 9.0 - 1.0), V(1, 0, 0), 0.9);
            // the hall's number: on the shutter (between the top of the container before it and the door's beam, so it is whole to
            // who stands in the hall), and on the wall three bays further
            WallNumber(V(-6.0, 3.85, -HZ + 0.15), V(0, 0, 1), 2.0);
            WallNumber(V(12.0, 4.5, -HZ + 0.1), V(0, 0, 1), 2.4);
        }

        /// The hall's number (MapStyle.NumberPaint) on a wall or a shutter: centre c, facing n, its height in metres (470 of the
        /// picture's 512 pixels). It is part of the floor marks' picture and drawn with them, on every graphics level: no
        /// material and no draw call more.
        void WallNumber(Vector3 c, Vector3 n, double height)
        {
            if (!style.NumberPaint.HasValue)
                return;
            Vector3 wn = Dir(n).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, wn).normalized;    // viewer's right when facing it
            Vector3 wc = P(c);
            float hs = (float)(height * 0.5 * 512.0 / 470.0);
            var pts = new[]
            {
                wc - right * hs + Vector3.up * hs, wc + right * hs + Vector3.up * hs, wc + right * hs - Vector3.up * hs,
                wc - right * hs - Vector3.up * hs,
            };
            kit.Quad("floor", "hatch", pts, new[] { V2(1, 0), V2(2, 0), V2(2, 1), V2(1, 1) }, wn, style.NumberPaint);
        }

        /// "Pipes, conduits, electrical boxes and lamps on the walls (visual only)."
        void WallDetails()
        {
            kit.BatchConfig("wall_detail", LAYER_WALLS, false);
            var pipe = new GodotCylinder
            {
                TopRadius = 0.07f, BottomRadius = 0.07f, Height = (float)(HX * 2.0), RadialSegments = 8, Rings = 1,
                CapTop = false, CapBottom = false,
            };
            // red sprinkler main under the eave of the north wall (+ hangers)
            kit.Prim("wall_detail", "pipe_red", pipe,
                s * new GodotXform(GodotBasis.FromAxisAngle(new Vector3(0f, 0f, 1f), Math.PI * 0.5), V(0, 8.3, -HZ + 0.34)));
            for (int i = 0; i < 15; i++)
            {
                double x = -HX + 1.5 + i * 3.0;
                kit.Box("wall_detail", "steel", V(0.05, 0.3, 0.3), s * new GodotXform(GodotBasis.Identity, V(x, 8.45, -HZ + 0.2)));
            }
            // grey conduit above the girt on the short wall, a box beside the alcove and its feed
            var con = new GodotCylinder
            {
                TopRadius = 0.035f, BottomRadius = 0.035f, Height = (float)(HZ - AL_HW - 0.6), RadialSegments = 6, Rings = 1,
            };
            foreach (double zs in new[] { -1.0, 1.0 })
            {
                double zc = zs * (AL_HW + 0.3 + con.Height * 0.5);
                kit.Prim("wall_detail", "conduit", con,
                    s * new GodotXform(GodotBasis.FromAxisAngle(new Vector3(1f, 0f, 0f), Math.PI * 0.5), V(-HX + 0.16, 3.05, zc)));
            }
            kit.Box("wall_detail", "elec_box", V(0.24, 0.85, 0.62), Xf(V(-HX + 0.14, 1.55, -4.9)));
            kit.Box("wall_detail", "frame", V(0.05, 0.12, 0.5), Xf(V(-HX + 0.27, 1.75, -4.9)));
            var feed = new GodotCylinder { TopRadius = 0.03f, BottomRadius = 0.03f, Height = 1.12f, RadialSegments = 6, Rings = 1 };
            kit.Prim("wall_detail", "conduit", feed, s * new GodotXform(GodotBasis.Identity, V(-HX + 0.14, 2.5, -4.9)));
            kit.Box("wall_detail", "elec_box", V(0.5, 0.7, 0.22), Xf(V(-2.35, 1.6, -HZ + 0.13)));
            // warm wall lamps on the lintel of the spawn door
            foreach (double z in new[] { -2.3, 2.3 })
            {
                kit.Box("wall_detail", "frame", V(0.14, 0.2, 0.44), Xf(V(-HX + 0.03, 5.25, z)));
                kit.Box("wall_detail", "lamp_warm", V(0.03, 0.13, 0.36), Xf(V(-HX + 0.11, 5.25, z)));
            }
        }

        /// "Wall-mounted prop (door / fire cabinet): origin on the wall line, front toward the hall."
        void WallProp(string setName, Vector3 pos, Vector3 n)
        {
            Vector3 wn = Dir(n);
            double yaw = Math.Atan2(-wn.x, -wn.z);
            kit.Add(setName, new GodotXform(GodotBasis.Yaw(yaw), P(pos)));
        }

        /// "Sign from the 4x2 atlas (0 A, 1 B, 2 "1", 3 "2", 4 warning, 5 arrow, 6 chevrons, 7 SAFE) on a wall: centre
        /// c, facing n, size in metres. flip mirrors it horizontally."
        void Sign(int cell, Vector3 c, Vector3 n, double size, bool flip = false)
        {
            kit.BatchConfig("signs", 1, false);
            Vector3 wn = Dir(n).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, wn).normalized;    // viewer's right when facing the sign
            Vector3 wc = P(c);
            float hs = (float)(size * 0.5);
            double u0 = (cell % 4) * 0.25;
            double v0 = (cell / 4) * 0.5;
            double ul = u0 + (flip ? 0.25 : 0.0);
            double ur = u0 + (flip ? 0.0 : 0.25);
            var pts = new[]
            {
                wc - right * hs + Vector3.up * hs, wc + right * hs + Vector3.up * hs, wc + right * hs - Vector3.up * hs,
                wc - right * hs - Vector3.up * hs,
            };
            var uvs = new[] { V2(ul, v0), V2(ur, v0), V2(ur, v0 + 0.5), V2(ul, v0 + 0.5) };
            kit.Quad("signs", "signs", pts, uvs, wn);
        }

        void FloorSign(int cell, Vector3 c, double size, double yawDeg)
        {
            kit.BatchConfig("signs", 1, false);
            GodotBasis b = s.Basis * GodotBasis.Yaw(Rad(yawDeg));
            Vector3 wc = P(c) + V(0, 0.013, 0);
            double hs = size * 0.5;
            double u0 = (cell % 4) * 0.25;
            double v0 = (cell / 4) * 0.5;
            var pts = new[] { wc + b * V(-hs, 0, -hs), wc + b * V(hs, 0, -hs), wc + b * V(hs, 0, hs), wc + b * V(-hs, 0, hs) };
            var uvs = new[] { V2(u0, v0), V2(u0 + 0.25, v0), V2(u0 + 0.25, v0 + 0.5), V2(u0, v0 + 0.5) };
            kit.Quad("signs", "signs", pts, uvs, Vector3.up);
        }

        void BarrierHalf()
        {
            kit.BatchConfig("barrier", LAYER_FX, false);
            double x = -HX + 0.02;
            double h = AL_H - 0.3;
            var pts = new[] { P(V(x, 0, -AL_HW)), P(V(x, 0, AL_HW)), P(V(x, h, AL_HW)), P(V(x, h, -AL_HW)) };
            var unit = new[] { V2(0, 0), V2(1, 0), V2(1, 1), V2(0, 1) };
            kit.Quad("barrier", "barrier", pts, unit, Dir(V(1, 0, 0)));
            var s0 = new[]
            {
                P(V(x - 0.25, 0.02, -AL_HW)), P(V(x - 0.25, 0.02, AL_HW)), P(V(x + 0.25, 0.02, AL_HW)), P(V(x + 0.25, 0.02, -AL_HW)),
            };
            kit.Quad("barrier", "barrier_floor", s0, unit, Vector3.up);
            // red tint volume filling the alcove (inside faces seen from the spawn)
            kit.BatchConfig("barrier_fog", LAYER_FX, false);
            kit.Box("barrier_fog", "barrier_fog", V(AL_D - 0.1, AL_H - 0.1, AL_HW * 2.0 - 0.1), Xf(V(-HX - AL_D * 0.5 - 0.02, AL_H * 0.5, 0)));
            // collider (not under the navigation region: the navmesh is baked with the mouth open)
            BoxCollider cs = Body(Xf(V(-HX + 0.1, AL_H * 0.5, 0)), V(0.3, AL_H, AL_HW * 2.0), deco);
            cs.enabled = false;
            barrierShapes.Add(cs);
        }

        // ---------------------------------------------------------------- roof (both halves at once)

        static double RoofY(double z) => RIDGE_Y - (Math.Abs(z) / HZ) * (RIDGE_Y - EAVE_Y);

        void RoofAll()
        {
            kit.BatchConfig("roof", LAYER_ROOF, false);
            double xa = -HX - 0.3;
            double xb = HX + 0.3;
            foreach (double sg in new[] { -1.0, 1.0 })
            {
                double ze = sg * (HZ + 0.3);
                double ye = RoofY(HZ + 0.3);
                var pts = new[] { V(xa, ye, ze), V(xb, ye, ze), V(xb, RIDGE_Y, 0), V(xa, RIDGE_Y, 0) };
                Vector3 slope = V(0, RIDGE_Y - ye, -ze).normalized;
                Vector3 n = Vector3.Cross(new Vector3(1f, 0f, 0f), slope).normalized;
                if (n.y > 0f)
                    n = -n;
                double sl = Vector2.Distance(V2(0, ze), Vector2.zero);
                kit.Quad("roof", "roof", pts, new[] { V2(xa * 0.5, sl * 0.5), V2(xb * 0.5, sl * 0.5), V2(xb * 0.5, 0), V2(xa * 0.5, 0) }, n);
                // filler between the wall top and the eave along the long walls
                double zf = sg * (HZ - 0.02);
                var fp = new[] { V(-HX, WALL_H - 0.05, zf), V(HX, WALL_H - 0.05, zf), V(HX, EAVE_Y + 0.05, zf), V(-HX, EAVE_Y + 0.05, zf) };
                double v0 = RIDGE_Y - WALL_H + 0.05;
                double v1 = RIDGE_Y - EAVE_Y - 0.05;
                kit.Quad("roof", "header", fp, new[] { V2(-HX, v0), V2(HX, v0), V2(HX, v1), V2(-HX, v1) }, V(0, 0, -sg));
            }
            // gables above the short walls
            foreach (double sg in new[] { -1.0, 1.0 })
            {
                double xg = sg * (HX - 0.02);
                Vector3 n = V(-sg, 0, 0);
                var r = new[] { V(xg, WALL_H - 0.05, -HZ), V(xg, WALL_H - 0.05, HZ), V(xg, EAVE_Y, HZ), V(xg, EAVE_Y, -HZ) };
                double va = RIDGE_Y - WALL_H + 0.05;
                double vb = RIDGE_Y - EAVE_Y;
                kit.Quad("roof", "header", r, new[] { V2(-HZ, va), V2(HZ, va), V2(HZ, vb), V2(-HZ, vb) }, n);
                kit.Tri("roof", "header", V(xg, EAVE_Y, -HZ), V(xg, EAVE_Y, HZ), V(xg, RIDGE_Y + 0.05, 0), V2(-HZ, vb), V2(HZ, vb),
                    V2(0, 0), n);
            }
            // trusses on the column lines, purlins and a ridge beam
            foreach (double x in TRUSS_X)
                kit.Add("truss", new GodotXform(GodotBasis.Yaw(Math.PI * 0.5), V(x, WALL_H, 0)));
            kit.BatchConfig("roof_detail", LAYER_ROOF, false);
            foreach (double z in new[] { -13.0, -10.0, -7.0, -4.0, -1.0, 1.0, 4.0, 7.0, 10.0, 13.0, 0.0 })
            {
                double y = RoofY(z) - 0.1;
                kit.Box("roof_detail", "purlin", V(HX * 2.0, 0.18, 0.12), new GodotXform(GodotBasis.Identity, V(0, y, z)), 1.0, new[] { "+y" });
            }
            // fluorescent tubes hanging from the truss bottom chords
            foreach (double x in TRUSS_X)
                foreach (double z in new[] { -10.5, -4.5, 4.5, 10.5 })
                    kit.Add("lamps", new GodotXform(GodotBasis.Identity, V(x, WALL_H, z)));
            if (Ours)
            {
                kit.BatchConfig(YardCrane.BATCH, LAYER_ROOF, false);
                YardCrane.Build(kit);
            }
        }

        // ---------------------------------------------------------------- layout (per half)

        GodotXform Container(string setName, Vector3 pos, double yawDeg, Color color, bool footprint = true)
        {
            GodotXform xf = Xf(pos, yawDeg);
            kit.Add(setName, xf, color);
            Vector3 size = setName == "c40" ? C40 : C20;
            if (pos.y < 0.5f)
                Ao(pos, V2(size.x + 0.05, size.z + (setName == "copen" ? 0.3 : 0.05)), yawDeg, 0.75, 0.8);
            if (setName == "copen")
            {
                OpenContainerColliders(xf);
                if (footprint)
                {
                    // the two side walls only: the inside is a walkway
                    foreach (double zs in new[] { -1.0, 1.0 })
                        Footprint(V(6.058, C_H, 0.25), xf * new GodotXform(GodotBasis.Identity, V(0, C_H * 0.5, zs * 1.2)));
                }
            }
            else
            {
                Collider(size, xf * new GodotXform(GodotBasis.Identity, V(0, C_H * 0.5, 0)), footprint);
            }
            return xf;
        }

        [Serializable]
        sealed class CollisionBoxes
        {
            public CollisionBox[] collision_boxes;
        }

        [Serializable]
        sealed class CollisionBox
        {
            public float[] center;
            public float[] size;
        }

        /// The open container's colliders from its file (Resources/Art/props/container_open_colliders.json, beside its
        /// GLB as Godot's assets/props), or Godot's own four boxes when the file is missing.
        void OpenContainerColliders(GodotXform xf)
        {
            CollisionBox[] boxes = null;
            var file = Resources.Load<TextAsset>(MapKit.PROPS + "container_open_colliders");
            if (file != null)
            {
                CollisionBoxes data = JsonUtility.FromJson<CollisionBoxes>(file.text);
                if (data != null && data.collision_boxes != null)
                    boxes = data.collision_boxes;
            }
            if (boxes == null || boxes.Length == 0)
                boxes = new[]
                {
                    new CollisionBox { center = new[] { 0f, 1.2955f, -1.1845f }, size = new[] { 6.058f, 2.591f, 0.069f } },
                    new CollisionBox { center = new[] { 0f, 1.2955f, 1.1845f }, size = new[] { 6.058f, 2.591f, 0.069f } },
                    new CollisionBox { center = new[] { 0f, 2.5305f, 0f }, size = new[] { 6.058f, 0.121f, 2.3f } },
                    new CollisionBox { center = new[] { 0f, 0.06f, 0f }, size = new[] { 6.058f, 0.12f, 2.3f } },
                };
            foreach (CollisionBox b in boxes)
            {
                var size = new Vector3(b.size[0], b.size[1], b.size[2]);
                // thin sheet walls get a 0.2 m collider (no tunnelling, clean navmesh edges)
                if (size.z < 0.2f && size.y > 1.0f)
                    size.z = 0.2f;
                Collider(size, xf * new GodotXform(GodotBasis.Identity, new Vector3(b.center[0], b.center[1], b.center[2])), false);
            }
        }

        /// "Crates: cells = [[x, z, levels, yaw], ...] -> crate instances + one collider per stack." A cell may add the
        /// height of its floor (y0).
        void Crates(params double[][] cells)
        {
            foreach (double[] cell in cells)
            {
                double x = cell[0];
                double z = cell[1];
                int lv = (int)cell[2];
                double yaw = cell.Length > 3 ? cell[3] : 0.0;
                double y0 = cell.Length > 4 ? cell[4] : 0.0;
                for (int i = 0; i < lv; i++)
                    kit.Add("crate", Xf(V(x, y0 + CRATE * i, z), yaw + (i == 0 ? 0.0 : (i % 2 == 1 ? 4.0 : -3.0))));
                Collider(V(CRATE, CRATE * lv, CRATE), Xf(V(x, y0 + CRATE * lv * 0.5, z), yaw), y0 < 0.5);
                if (y0 < 0.5)
                    Ao(V(x, 0, z), V2(CRATE, CRATE), yaw, 0.38 + 0.08 * lv, 0.75);
            }
        }

        void Barrels(params double[][] spots)
        {
            for (int i = 0; i < spots.Length; i++)
            {
                double[] sp = spots[i];
                Color col = style.Barrels[(sp.Length > 2 ? (int)sp[2] : i) % style.Barrels.Length];
                kit.Add("barrel", Xf(V(sp[0], 0, sp[1]), i * 47.0), col);
                Ao(V(sp[0], 0, sp[1]), V2(0.45, 0.45), 0.0, 0.3, 0.6);
                Collider(V(0.6, 0.9, 0.6), Xf(V(sp[0], 0.45, sp[1])), true);
            }
        }

        void Pallets(double x, double z, int n, double yaw = 0.0)
        {
            for (int i = 0; i < n; i++)
                kit.Add("pallet", Xf(V(x, 0.144 * i, z), yaw + (i % 2 == 1 ? 6.0 : 0.0)));
            Collider(V(1.2, 0.144 * n, 0.8), Xf(V(x, 0.072 * n, z), yaw), true);
            Ao(V(x, 0, z), V2(1.15, 0.75), yaw, 0.22, 0.55);
        }

        void Bollard(double x, double z)
        {
            kit.Add("bollard", Xf(V(x, 0, z)));
            Collider(V(0.2, 1.1, 0.2), Xf(V(x, 0.55, z)), false);
        }

        /// "Steel ramp from the floor (bottom edge centre `a`) up to `b` (top edge centre), 2.4 m wide: diamond-plate
        /// deck, hazard-striped side plates, one thick box collider under the deck."
        void Ramp(Vector3 a, Vector3 b, double width = 2.4)
        {
            kit.BatchConfig("ramps", 1, true);
            Vector3 wa = P(a);
            Vector3 wb = P(b);
            Vector3 d = (wb - wa).normalized;
            Vector3 horiz = new Vector3(d.x, 0f, d.z).normalized;
            Vector3 sideV = Vector3.Cross(Vector3.up, horiz).normalized;
            Vector3 n = Vector3.Cross(d, sideV).normalized;
            if (n.y < 0f)
                n = -n;
            double length = Vector3.Distance(wa, wb);
            float hw = (float)(width * 0.5);
            // deck (top surface flush with the collider)
            var deck = new[] { wa - sideV * hw, wa + sideV * hw, wb + sideV * hw, wb - sideV * hw };
            kit.Quad("ramps", "diamond", deck, new[] { V2(0, length), V2(width, length), V2(width, 0), V2(0, 0) }, n);
            RampPaint(wa, d, sideV, n, length, width);
            // side plates (vertical triangles from the floor to the deck edge) + a top rail strip
            foreach (double sg in new[] { -1.0, 1.0 })
            {
                Vector3 o = sideV * (float)(hw * sg);
                Vector3 foot = new Vector3(wb.x, 0f, wb.z) + o;
                double run = Vector2.Distance(new Vector2(wa.x, wa.z), new Vector2(wb.x, wb.z));
                kit.Tri("ramps", "ramp_side", wa + o, foot, wb + o, V2(0, 0.6), V2(run, 0.6), V2(run, 0.6 - b.y), sideV * (float)sg);
                kit.Quad("ramps", "steel",
                    new[] { wa + o + n * 0.06f, wb + o + n * 0.06f, wb + o + sideV * (float)(0.05 * sg), wa + o + sideV * (float)(0.05 * sg) },
                    new[] { V2(0, 0), V2(length, 0), V2(length, 0.1), V2(0, 0.1) }, (sideV * (float)sg + n).normalized);
            }
            // kick plate at the bottom edge
            kit.Quad("ramps", "steel", new[] { wa - sideV * hw, wa + sideV * hw, wa + sideV * hw + n * 0.06f, wa - sideV * hw + n * 0.06f },
                new[] { V2(0, 0), V2(width, 0), V2(width, 0.06), V2(0, 0.06) }, -horiz);
            // collider: 3.2 m thick box whose top face is the deck; extended 0.6 m past the bottom edge
            double t = 3.2;
            double ext = 0.6;
            GodotBasis basis = GodotBasis.FromColumns(d, n, Vector3.Cross(d, n));
            Vector3 centre = wa + d * (float)((length - ext) * 0.5) - n * (float)(t * 0.5);
            ImpactGroup.Add(Body(new GodotXform(basis, centre), V(length + ext, t, width)).gameObject, "metal");
            // footprint = the visible ramp's floor rectangle
            Vector3 p0 = wa - sideV * hw;
            Vector3 p1 = wa + sideV * hw;
            Vector3 p2 = new Vector3(wb.x, 0f, wb.z) + sideV * hw;
            Vector3 p3 = new Vector3(wb.x, 0f, wb.z) - sideV * hw;
            var mn = new Vector2(Math.Min(Math.Min(p0.x, p1.x), Math.Min(p2.x, p3.x)), Math.Min(Math.Min(p0.z, p1.z), Math.Min(p2.z, p3.z)));
            var mx = new Vector2(Math.Max(Math.Max(p0.x, p1.x), Math.Max(p2.x, p3.x)), Math.Max(Math.Max(p0.z, p1.z), Math.Max(p2.z, p3.z)));
            obstacles.Add(new Rect(mn, mx - mn));
        }

        /// Bars across a ramp, evenly from its foot to its top, and how wide one is, metres.
        const int RAMP_BARS = 6;
        const double RAMP_BAR = 0.06;

        /// The line along each long side, metres wide, and how far from the deck's edge it stays.
        const double RAMP_LINE = 0.10, RAMP_EDGE = 0.02;

        /// Where the floor marks' picture is nothing but paint (inside the number's stroke).
        static readonly Vector2[] PAINT_UV = { new Vector2(1.625f, 0.531f), new Vector2(1.641f, 0.531f), new Vector2(1.641f, 0.547f), new Vector2(1.625f, 0.547f) };

        /// What is painted on a ramp's deck (MapStyle.RampTread, RampLine): the bars and the two lines, a centimetre over the plate, from
        /// its foot (bottom edge centre `foot`) along `up`. Drawn with the floor's marks: no material and no draw call more.
        void RampPaint(Vector3 foot, Vector3 up, Vector3 across, Vector3 n, double length, double width)
        {
            void Paint(double from, double to, double left, double right, Color paint)
            {
                Vector3 o = foot + n * 0.01f;
                Vector3 low = up * (float)from, high = up * (float)to, l = across * (float)left, r = across * (float)right;
                kit.Quad("floor", "hatch", new[] { o + high + l, o + high + r, o + low + r, o + low + l }, PAINT_UV, n, paint);
            }
            double side = width * 0.5 - RAMP_EDGE, inner = side - RAMP_LINE;
            if (style.RampTread.HasValue)
                for (int i = 0; i < RAMP_BARS; i++)
                {
                    double at = length * (i + 0.5) / RAMP_BARS;
                    Paint(at - RAMP_BAR * 0.5, at + RAMP_BAR * 0.5, -inner, inner, style.RampTread.Value);
                }
            if (style.RampLine.HasValue)
                foreach (double sg in new[] { -1.0, 1.0 })
                    Paint(0.0, length, sg < 0.0 ? -side : inner, sg < 0.0 ? -inner : side, style.RampLine.Value);
        }

        /// "20 ft container leaning lengthwise: low end on the floor at `low` (bottom edge centre), long axis toward
        /// `toward` (horizontal), tilted by `deg`. A second box fills the wedge underneath."
        void Tilted(Vector3 low, Vector3 toward, double deg, Color color)
        {
            double a = Rad(deg);
            Vector3 h = Dir(toward).normalized;
            Vector3 d = (h * (float)Math.Cos(a) + Vector3.up * (float)Math.Sin(a)).normalized;
            Vector3 sideV = Vector3.Cross(Vector3.up, h).normalized;
            Vector3 n = Vector3.Cross(d, sideV).normalized;
            if (n.y < 0f)
                n = -n;
            GodotBasis basis = GodotBasis.FromColumns(d, n, Vector3.Cross(d, n));
            Vector3 origin = P(low) + d * (float)(C20.x * 0.5);
            kit.Add("c20", new GodotXform(basis, origin), color);
            Collider(C20, new GodotXform(basis, origin + n * (float)(C_H * 0.5)), true);
            Body(new GodotXform(basis, origin - n * 1.5f), new Vector3(C20.x, 3.0f, C20.z));
        }

        void LayoutHalf()
        {
            bool west = side == 0;
            // ---- central high ground: a 40 ft container (long axis across the hall) on this side of the open centre
            // bay; steel ramp + crate steps up its outer face, a crate as cover on its roof
            double cx = -(BAY_HW + C40.z * 0.5);
            double outer = cx - C40.z * 0.5;
            Container("c40", V(cx, 0, 0), 90.0, west ? style.BoxRiver : style.BoxRiver2);
            Ramp(V(outer - RAMP_RUN, 0, 2.75), V(outer, C_H, 2.75));
            Ao(V(outer - RAMP_RUN * 0.5, 0, 2.75), V2(RAMP_RUN, 2.4), 0.0, 0.5, 0.6);
            HazardStrip(V(outer - RAMP_RUN - 0.25, 0, 1.55), V(outer - RAMP_RUN - 0.25, 0, 3.95), 0.5);
            Crates(new[] { outer - CRATE * 0.5, -4.7, 2, 0.0 }, new[] { outer - CRATE * 1.5, -4.7, 1, 0.0 });
            Crates(new[] { -BAY_HW - CRATE * 0.5, -5.4, 1, 0.0, C_H });        // cover on the roof (bay side, far end)
            Barrels(new[] { outer - 0.45, -0.35, 1 }, new[] { outer - 0.5, 0.3, 0 }, new[] { outer - 1.1, 0.0, 2 });   // low cover by the wall
            // the bay itself stays bare floor: dashed guide lines along both container bases
            DashedLine(V(-BAY_HW + 0.45, 0, -5.6), V(-BAY_HW + 0.45, 0, 5.6));
            // ---- long container along the south wall, walk-through container in the north-west
            Container("c40", V(-4.4, 0, HZ - 1.75), 0.0, west ? style.BoxBottle : style.BoxBrick);
            Container("copen", V(-9.2, 0, -8.7), 0.0, west ? style.BoxClay : style.BoxClay2);
            // ---- north-west corner: 2-high stack of 20 ft containers on a hatched pad
            Container("c20", V(-17.2, 0, -HZ + 1.75), 0.0, west ? style.BoxBrick : style.BoxBottle);
            Container("c20", V(-17.0, C_H, -HZ + 1.8), 2.0, style.BoxCream, false);
            Collider(V(6.2, C_H, 2.5), Xf(V(-17.1, C_H * 1.5, -HZ + 1.77)), false);
            HatchPad(V(-17.9, 0, -8.9), V2(4.6, 4.2));
            Pallets(-20.3, -10.2, 3, 90.0);
            Pallets(-17.6, -8.0, 1, 15.0);
            Barrels(new[] { -20.25, -6.1, 0 }, new[] { -20.2, -5.45, 0 }, new[] { -19.6, -5.8, 1.0 });
            // ---- south-west: support container + tilted container, forklift (east: tank) by the wall
            Container("c20", V(-17.4, 0, HZ - 1.75), 0.0, west ? style.BoxRiver : style.BoxClay);
            Tilted(V(-15.9, 0, 6.95), V(0, 0, 1), 27.0, west ? style.BoxBrick : style.BoxCream);
            Ao(V(-15.9, 0, 9.65), V2(2.44, 5.4), 0.0, 0.7, 0.7);
            if (west)
                kit.Add("forklift", Xf(V(-11.95, 0, 13.2), 90.0));
            else
                kit.Add("tank", Xf(V(-12.4, 0, 13.2), 0.0));
            // collider reaches the wall: no closed slot behind the vehicle
            Collider(V(3.5, 2.4, 2.4), Xf(V(-12.4, 1.2, 13.7)), true);
            Ao(V(-12.4, 0, 13.4), V2(3.3, 1.9), 0.0, 0.5, 0.7);
            HatchPad(V(-18.9, 0, 8.9), V2(3.4, 4.4));
            Pallets(-20.3, 8.4, 2, 90.0);
            Bollard(-14.0, 11.5);
            Bollard(-10.8, 11.5);
            Barrels(new[] { -3.2, 11.45, 2 }, new[] { -2.55, 11.6, 1.0 });
            Crates(new[] { -9.3, 8.6, 2, 0.0 }, new[] { -8.1, 8.6, 1, 0.0 });
            // ---- spawn approach
            Crates(new[] { -15.3, -0.6, 2, 0.0 }, new[] { -15.3, 0.6, 1, 0.0 });
            Crates(new[] { -10.6, -2.9, 1, 0.0 }, new[] { -10.6, -1.7, 1, 0.0 });
            Barrels(new[] { -1.05, -9.05, 0 }, new[] { -0.4, -8.95, 2.0 });          // low cover mid-lane (lane stays > 2.4 m)
            Pallets(-9.6, 5.8, 2, 0.0);
            foreach (double z in new[] { -3.75, 3.75 })
                Bollard(-HX + 0.55, z);
            HazardStrip(V(-HX + 0.25, 0, -AL_HW), V(-HX + 0.25, 0, AL_HW), 0.5);
            FloorSign(west ? 0 : 1, V(-18.3, 0, 0), 2.0, -90.0);
            // ---- floor wear
            Stain(1, V(-12.6, 0, -4.4), V2(1.6, 1.6), 20.0, 0.9);
            Stain(1, V(-6.2, 0, 6.4), V2(1.1, 1.1), 70.0, 0.8);
            Stain(1, V(-17.2, 0, 3.9), V2(0.9, 0.9), 140.0, 0.8);
            Stain(2, V(-19.4, 0, 12.0), V2(2.6, 2.6), 0.0, 1.0);
            Stain(2, V(-4.2, 0, -11.0), V2(2.4, 2.4), 45.0, 0.9);
            Stain(2, V(-14.0, 0, -6.2), V2(2.2, 2.2), 10.0, 0.8);
            Stain(3, V(-9.0, 0, 10.2), V2(3.8, 1.7), 12.0, 0.9);
            Stain(3, V(-3.4, 0, -7.7), V2(4.2, 1.8), -8.0, 0.75);
            // ---- lane markings
            DashedLine(V(-13.0, 0, -6.4), V(-3.6, 0, -6.4));
            DashedLine(V(-13.0, 0, 6.4), V(-8.0, 0, 6.4));
            DashedLine(V(-19.6, 0, -4.6), V(-19.6, 0, 4.6));
            if (Ours)
                Ways();
        }

        /// How wide a painted way is, and how high over the floor its paint lies, metres.
        public const double WAY_WIDE = 1.8, WAY_Y = 0.008;

        /// The lengths of paint a way is made of from the end of the hall to its middle, and the worn gap after each, metres.
        static readonly double[] WAY_RUNS = { 4.9, 4.5, 5.2, 4.85 }, WAY_GAPS = { 0.35, 0.25, 0.45, 0.0 };

        /// The ways painted on the floor, round the containers in the middle: one along each side of the hall and one across before each
        /// start (floor_way.png: a whole length of it is one picture, turned so that no two in a row look the same).
        void Ways()
        {
            foreach (double z in new[] { -6.4, 6.4 })
            {
                double x = -19.6 - WAY_WIDE * 0.5;
                for (int i = 0; i < WAY_RUNS.Length; i++)
                {
                    Way(V(x, WAY_Y, z), V(x + WAY_RUNS[i], WAY_Y, z), i + (z > 0.0 ? 1 : 0));
                    x += WAY_RUNS[i] + WAY_GAPS[i];
                }
            }
            Way(V(-19.6, WAY_Y, -5.5), V(-19.6, WAY_Y, -0.2), 1);
            Way(V(-19.6, WAY_Y, 0.2), V(-19.6, WAY_Y, 5.5), 2);
        }

        void Way(Vector3 a, Vector3 b, int turn)
        {
            Vector3 wa = P(a), wb = P(b), across = Vector3.Cross(Vector3.up, wb - wa).normalized * (float)(WAY_WIDE * 0.5);
            float from = turn & 1, left = (turn >> 1) & 1;
            kit.Quad("floor", MapMaterials.WAY, new[] { wa - across, wb - across, wb + across, wa + across },
                new[] { V2(from, left), V2(1f - from, left), V2(1f - from, 1f - left), V2(from, 1f - left) }, Vector3.up);
        }

        // ---------------------------------------------------------------- AI helpers

        void MakeCoverPoints()
        {
            foreach (Rect rect in obstacles)
            {
                var pts = new List<Vector3>();
                double margin = 0.95;
                double x0 = rect.x - margin;
                double x1 = rect.xMax + margin;
                double z0 = rect.y - margin;
                double z1 = rect.yMax + margin;
                int nx = Math.Max(1, (int)(rect.width / 2.0));
                int nz = Math.Max(1, (int)(rect.height / 2.0));
                for (int i = 0; i < nx + 1; i++)
                {
                    double x = Lerp(rect.x, rect.xMax, (double)i / nx);
                    pts.Add(V(x, 0, z0));
                    pts.Add(V(x, 0, z1));
                }
                for (int j = 0; j < nz + 1; j++)
                {
                    double z = Lerp(rect.y, rect.yMax, (double)j / nz);
                    pts.Add(V(x0, 0, z));
                    pts.Add(V(x1, 0, z));
                }
                foreach (Vector3 p in pts)
                {
                    if (Math.Abs((double)p.x) > HX - 0.8 || Math.Abs((double)p.z) > HZ - 0.8)
                        continue;
                    bool inside = false;
                    foreach (Rect other in obstacles)
                        if (GrowHasPoint(other, 0.45f, new Vector2(p.x, p.z)))
                        {
                            inside = true;
                            break;
                        }
                    if (!inside)
                    {
                        coverPointsGodot.Add(p);
                        coverPoints.Add(GodotVec.ToUnity(p));
                    }
                }
            }
        }

        static double Lerp(double from, double to, double weight) => from + (to - from) * weight;

        /// Rect2.grow(amount).has_point(point), in Godot's real_t (float) arithmetic: the right and bottom edges are out.
        static bool GrowHasPoint(Rect r, float amount, Vector2 p)
        {
            float px = r.x - amount, py = r.y - amount;
            float sx = r.width + amount * 2f, sy = r.height + amount * 2f;
            if (p.x < px || p.y < py)
                return false;
            if (p.x >= px + sx || p.y >= py + sy)
                return false;
            return true;
        }
    }
}
