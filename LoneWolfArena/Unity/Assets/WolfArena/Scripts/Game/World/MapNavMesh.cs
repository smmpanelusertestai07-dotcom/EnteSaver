// World lane: the arena map's navigation mesh (lanes/world.txt STEP 1g). map_builder.gd build() makes the
// NavigationRegion3D "Navigation" with its NavigationMesh and puts every box collider the mesh is baked from under it
// (the spawn barriers' go under Decor: "the navmesh is baked with the mouth open"); arena.gd bakes it right after the
// build, on a thread (map.nav.bake_navigation_mesh(true)), and on bake_finished takes the navigation map and lets the
// bot walk (bot.nav_ready). The bots use it through bot.gd's NavigationAgent3D and arena.gd closest_nav_point and
// random_nav_point. MapNavMesh, on the map's Root (IMapBuilder.Root), is that region and its bake.
// Goldens/World/nav_dump.json, Godot's own bake of this map, is what Tests/Game/World/MapNavMeshTests.cs compares.
// Not the AI Navigation package's NavMeshSurface: it bakes with an agent type of the project's settings (the only one,
// Humanoid: radius 0.5, height 2, climb 0.75, slope 45; Godot's agent is 0.5, 1.75, 0.25, 40) and collects its
// sources itself. It calls the engine's NavMeshBuilder (UnityEngine.AI, the built-in module com.unity.modules.ai),
// which this component calls directly with Godot's values (Godot's cell as its voxel; as its climb the step Godot's
// bake really climbs: NavMeshSettings.UnityClimb says why), the colliders under Navigation and Godot's baking box.
// The result is the same engine NavMeshData: NavMeshAgent, NavMesh.CalculatePath, SamplePosition and Raycast use
// it. It is made for agent type 0 (Humanoid), so the queries without a filter find it.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace WolfArena.Game.World
{
    /// Godot's NavigationMesh resource as far as its bake reads it: map_builder.gd build() sets some values, the rest are
    /// Godot 4.7.2's defaults (Goldens/World/nav_dump.json "settings" holds them all). Godot space, metres, degrees.
    public sealed class NavMeshSettings
    {
        /// NavigationMesh.ParsedGeometryType.
        public enum ParsedGeometry { MeshInstances = 0, StaticColliders = 1, Both = 2 }

        /// NavigationMesh.SourceGeometryMode.
        public enum SourceGeometry { RootNodeChildren = 0, GroupsWithChildren = 1, GroupsExplicit = 2 }

        public ParsedGeometry ParsedGeometryType = ParsedGeometry.MeshInstances;
        /// Godot collision layer bits of the bodies the bake parses.
        public uint GeometryCollisionMask = 0xFFFFFFFFu;
        public SourceGeometry SourceGeometryMode = SourceGeometry.RootNodeChildren;
        public float CellSize = 0.25f;
        public float CellHeight = 0.25f;
        public float BorderSize = 0f;
        public float AgentRadius = 0.5f;
        public float AgentHeight = 1.5f;
        public float AgentMaxClimb = 0.25f;
        public float AgentMaxSlope = 45f;
        /// In cells, squared by the bake: an island of fewer cells is dropped.
        public float RegionMinSize = 2f;
        public float RegionMergeSize = 20f;
        public float EdgeMaxLength = 0f;
        public float EdgeMaxError = 1.3f;
        public float VerticesPerPolygon = 6f;
        public float DetailSampleDistance = 6f;
        public float DetailSampleMaxError = 1f;
        public bool FilterLowHangingObstacles;
        public bool FilterLedgeSpans;
        public bool FilterWalkableLowHeightSpans;
        /// filter_baking_aabb (position = its min corner, size) and filter_baking_aabb_offset, Godot space.
        public Vector3 FilterBakingAabbPosition;
        public Vector3 FilterBakingAabbSize;
        public Vector3 FilterBakingAabbOffset;
        /// NavigationMesh.SamplePartitionType: 0 watershed (Godot's default; Unity's builder partitions its own way).
        public int SamplePartitionType;

        /// Godot's collision bits and their Unity layers (Layers.cs: fighter.gd LAYER_WORLD 1, LAYER_BODY 2, LAYER_HITBOX
        /// 4, LAYER_SHIELD 8, grenade 16).
        static readonly (uint bit, int layer)[] GodotLayers =
            { (1u, Layers.World), (2u, Layers.Body), (4u, Layers.Hitbox), (8u, Layers.Shield), (16u, Layers.Grenade) };

        /// The Unity layer mask of GeometryCollisionMask (Godot's default, every bit: every layer).
        public int UnityLayerMask()
        {
            if (GeometryCollisionMask == 0xFFFFFFFFu)
                return ~0;
            int mask = 0;
            uint left = GeometryCollisionMask;
            foreach ((uint bit, int layer) in GodotLayers)
                if ((left & bit) != 0)
                {
                    mask |= 1 << layer;
                    left &= ~bit;
                }
            if (left != 0)
                throw new NotSupportedException("WolfArena: no Unity layer for the Godot collision bits " + left);
            return mask;
        }

        /// The step Unity's builder climbs: the one Godot's bake climbs from the hall floor. Godot climbs from one
        /// voxel top to the next when their cells (of cell_height) differ by at most floor(agent_max_climb /
        /// cell_height), here 1, and it puts a top that lies exactly on a cell boundary into the cell above: its mesh
        /// is a cell over a top's cell, so the 2.591 m roofs (in the cell up to 2.75) have it at 3.0, but the hall floor
        /// (y = 0, four cells over the baking box's bottom at -1) has it two cells over it, at 0.5 (Goldens/World/
        /// nav_dump.json mesh.floor_y). From that floor Godot climbs every step below (1 + 1) cells, 0.5 m, not
        /// agent_max_climb's 0.25 m: its mesh walks over every pallet stack (0.144, 0.288 and 0.432 m high) and no
        /// barrel (0.9). Unity's builder climbs by height: with 0.25 m it would carve the 2- and 3-high stacks out of
        /// the floor. Ported as Godot bakes it (MapNavMeshTests: cell by cell and on the stacks).
        public float UnityClimb() => (Mathf.Floor(AgentMaxClimb / CellHeight) + 1f) * CellHeight;

        /// The voxel size Unity bakes with: Godot's cell size, so that its voxels are Godot's (from the baking box's
        /// corner: the margin the agent's radius erodes and the gaps it closes are Godot's), halved only while Unity
        /// would not walk the agent's slope with its climb. Unity's builder always filters ledges, and its ledge filter
        /// rejects a slope steeper than atan(climb / (2 voxels)): 45 degrees at Godot's 0.25 m cell with the 0.5 m
        /// climb (UnityClimb), over the agent's 40, so the cell stays Godot's. (With Godot's 0.25 m climb it would be
        /// 26.6 degrees, under the 28.6-degree ramps up to the high ground: Godot leaves its own ledge filter off, "at
        /// 0.25 m cells it rejects every slope steeper than ~26 degrees".)
        public float UnityVoxelSize()
        {
            float v = CellSize;
            float climb = UnityClimb();
            while (!FilterLedgeSpans && Mathf.Atan(climb / (2f * v)) * Mathf.Rad2Deg < AgentMaxSlope && v > CellSize / 16f)
                v *= 0.5f;
            return v;
        }

        /// Unity's build settings from these, for agent type 0: Godot's agent (radius, height, slope; as the climb the
        /// step Godot climbs, UnityClimb), the voxel size (UnityVoxelSize), and Godot's smallest island (Godot squares
        /// region_min_size into cells: 22 -> 484 cells, 30.25 m2 at its 0.25 m cells) as Unity's minimum region area,
        /// in m2; `tileVoxels` is the tile size (Unity always builds in tiles). Not Unity's to set (its builder keeps
        /// its own): cell_height (Unity's voxel height follows the voxel size), region_merge_size, edge_max_length,
        /// edge_max_error, vertices_per_polygon (Unity's are 6 too), the detail mesh, border_size and the filters; the
        /// golden test proves the walkable area Godot's cell by cell.
        public NavMeshBuildSettings ToUnity(int tileVoxels) => new NavMeshBuildSettings
        {
            agentTypeID = 0,
            agentRadius = AgentRadius,
            agentHeight = AgentHeight,
            agentClimb = UnityClimb(),
            agentSlope = AgentMaxSlope,
            ledgeDropHeight = 0f,
            maxJumpAcrossDistance = 0f,
            minRegionArea = RegionMinSize * RegionMinSize * CellSize * CellSize,
            overrideVoxelSize = true,
            voxelSize = UnityVoxelSize(),
            overrideTileSize = true,
            tileSize = tileVoxels,
            maxJobWorkers = 0,
            preserveTilesOutsideBounds = false,
            buildHeightMesh = false,
        };
    }

    /// map_builder.gd's NavigationRegion3D "Navigation" with its NavigationMesh, on the map's Root: Bake is the region's
    /// bake_navigation_mesh, BakeFinished its bake_finished. The mesh is on the navigation map (NavMesh's queries see
    /// it) from the first bake while this component is enabled, as a region is while it is in the tree; Clear, or
    /// destroying the component (Dispose of the map, the scene's unload), takes it off.
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class MapNavMesh : MonoBehaviour
    {
        /// Godot's NavigationServer error for a bake while the mesh is baking.
        public const string ALREADY_BAKING = "NavigationMesh is already baking. Wait for current bake to finish.";

        /// How high Godot's mesh floats over the hall floor (Goldens/World/nav_dump.json mesh.floor_y; arena.gd
        /// dummy_spot: "the navigation mesh floats above it"): two cells, as the floor is in the cell above it
        /// (NavMeshSettings.UnityClimb). Unity's mesh floats less (MapNavMeshTests prints how much). bot.gd's
        /// NavigationAgent3D measures path_desired_distance (0.7) and target_desired_distance (0.9) in 3D from the bot's
        /// feet to Godot's points, so a port of those checks measures from this height over the floor, not from Unity's
        /// mesh.
        public const float GODOT_FLOOR_LIFT = 0.5f;

        static readonly List<NavMeshBuildMarkup> NoMarkups = new List<NavMeshBuildMarkup>();

        NavMeshData data;
        NavMeshDataInstance instance;
        AsyncOperation op;

        /// The navigation mesh's settings (Godot's NavigationMesh).
        public NavMeshSettings Settings { get; private set; }

        /// The region: the Transform whose colliders the mesh is baked from ("Navigation").
        public Transform Region { get; private set; }

        /// The baked mesh (null before the first bake).
        public NavMeshData Data => data;

        /// A bake has finished since Setup.
        public bool Baked { get; private set; }

        /// A threaded bake is running.
        public bool Baking => op != null && !op.isDone;

        /// The region's bake_finished: raised on the main thread when a bake has finished, at once by a bake on the
        /// main thread, at a later frame by a threaded one.
        public event Action BakeFinished;

        /// `region` holds the colliders the mesh is baked from; `settings` is the NavigationMesh (map_builder.gd build()).
        public void Setup(Transform region, NavMeshSettings settings)
        {
            if (region == null)
                throw new ArgumentNullException(nameof(region));
            Region = region;
            Settings = settings ?? throw new ArgumentNullException(nameof(settings));
        }

        /// bake_navigation_mesh(on_thread): parses the sources here, on the main thread (as Godot does), then bakes, on
        /// the job threads when `onThread`, and raises BakeFinished. A bake while one runs is refused with Godot's error.
        public void Bake(bool onThread = true)
        {
            if (Settings == null)
                throw new InvalidOperationException("WolfArena: MapNavMesh.Bake before Setup");
            if (Baking)
            {
                Debug.LogError("WolfArena: " + ALREADY_BAKING);
                return;
            }
            List<NavMeshBuildSource> sources = CollectSources();
            NavMeshBuildSettings settings = BuildSettings();
            Bounds bounds = LocalBounds;
            if (data == null)
                data = new NavMeshData(settings.agentTypeID) { name = "Navigation", hideFlags = HideFlags.DontSave };
            data.position = DataPosition;
            data.rotation = DataRotation;
            if (!instance.valid && isActiveAndEnabled)
                instance = NavMesh.AddNavMeshData(data);
            if (onThread)
            {
                op = NavMeshBuilder.UpdateNavMeshDataAsync(data, settings, sources, bounds);
                op.completed += Done;
                return;
            }
            if (!NavMeshBuilder.UpdateNavMeshData(data, settings, sources, bounds))
                Debug.LogError("WolfArena: the navigation mesh did not bake (" + sources.Count + " sources)");
            Finish();
        }

        /// What the bake parses (Godot: NavigationServer3D.parse_source_geometry_data on the region): the static
        /// colliders under the region on the geometry mask's layers, the region's children as Godot's
        /// SOURCE_GEOMETRY_ROOT_NODE_CHILDREN; a disabled collider is not parsed.
        public List<NavMeshBuildSource> CollectSources()
        {
            if (Settings.ParsedGeometryType != NavMeshSettings.ParsedGeometry.StaticColliders
                || Settings.SourceGeometryMode != NavMeshSettings.SourceGeometry.RootNodeChildren)
                throw new NotSupportedException("WolfArena: the map's navigation mesh bakes from the static colliders under its region");
            var sources = new List<NavMeshBuildSource>();
            NavMeshBuilder.CollectSources(Region, Settings.UnityLayerMask(), NavMeshCollectGeometry.PhysicsColliders, 0,
                NoMarkups, sources);
            return sources;
        }

        /// Unity's build settings: Settings.ToUnity with one tile for the whole baking box. Godot bakes the box as one
        /// mesh and drops every small island; Unity keeps an island that touches a tile's edge (its pruning cannot see
        /// the next tile), so a tile edge across the hall would keep the roofs over it.
        public NavMeshBuildSettings BuildSettings()
        {
            Vector3 size = Settings.FilterBakingAabbSize;
            float voxel = Settings.UnityVoxelSize();
            int tile = 16;
            while (tile * voxel <= Mathf.Max(size.x, size.z) && tile < 1024)
                tile *= 2;
            return Settings.ToUnity(tile);
        }

        /// The baking box in the mesh's own space: from its origin (the box's min corner, DataPosition), so the box is one
        /// tile and the voxels lie on Godot's grid (Godot's cells start at the box's min corner).
        public Bounds LocalBounds
        {
            get
            {
                Vector3 size = Settings.FilterBakingAabbSize;
                return new Bounds(size * 0.5f, size);
            }
        }

        /// Where the mesh's space starts: the Unity-space min corner of Godot's baking box (and its offset), in the
        /// region's parent space (the map's Root).
        public Vector3 DataPosition
        {
            get
            {
                Vector3 p = Settings.FilterBakingAabbPosition + Settings.FilterBakingAabbOffset;
                Vector3 s = Settings.FilterBakingAabbSize;
                var corner = new Vector3(p.x, p.y, -(p.z + s.z));      // GodotSpace: z -> -z, so the min corner's z is -max z
                Transform frame = Region.parent;
                return frame != null ? frame.TransformPoint(corner) : corner;
            }
        }

        public Quaternion DataRotation => Region.parent != null ? Region.parent.rotation : Quaternion.identity;

        /// Takes the mesh off the navigation map and frees it (a running bake is cancelled).
        public void Clear()
        {
            if (instance.valid)
                instance.Remove();
            instance = default;
            if (data == null)
                return;
            if (Baking)
                NavMeshBuilder.Cancel(data);
            op = null;
            if (Application.isPlaying)
                Destroy(data);
            else
                DestroyImmediate(data);
            data = null;
            Baked = false;
        }

        void Done(AsyncOperation finished)
        {
            if (this == null || finished != op)
                return;          // cleared or destroyed while it baked
            Finish();
        }

        void Finish()
        {
            op = null;
            Baked = true;
            BakeFinished?.Invoke();
        }

        void OnEnable()
        {
            if (data != null && !instance.valid)
                instance = NavMesh.AddNavMeshData(data);
        }

        void OnDisable()
        {
            if (instance.valid)
                instance.Remove();
            instance = default;
        }

        void OnDestroy() => Clear();
    }
}
