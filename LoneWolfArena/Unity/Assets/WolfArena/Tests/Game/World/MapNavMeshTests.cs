// World lane (lanes/world.txt STEP 1g): the map's navigation mesh (MapNavMesh, on the map's Root) against Godot's own bake
// of the map, Goldens/World/nav_dump.json (Goldens/World/make_nav_dump.gd, Godot 4.7.2 at the pin; its header says what
// each part holds): the NavigationMesh's settings exactly and the Unity build settings made from them; the sources (the
// boxes under Navigation, never the spawn barriers); the walkable area cell by cell on Godot's 0.25 m voxel grid (cells
// may differ only along Godot's edges); the climb, the step Godot's bake climbs from the hall floor (over the pallet
// stacks); one island (the roofs without a ramp and the stack's top dropped, as Godot's region_min_size drops them); the
// bots' paths (Godot's, or where Godot's search takes a longer way, a shorter one all on Godot's mesh) and closest
// points; the threaded bake and its finished event; the mesh on the navigation map from the bake until the map is
// disposed or disabled.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.TestTools;
using WolfArena.Game.World;
using static WolfArena.Game.Tests.World.WorldJson;

namespace WolfArena.Game.Tests.World
{
    public class MapNavMeshTests
    {
        /// Godot's cell (NavigationMesh.cell_size): its voxels start at the baking box's min corner.
        const double CELL = 0.25;
        /// Two samples of one column are one walking level when their heights differ by less: the two meshes float
        /// differently over the surfaces (Godot's half a metre over the floor and up to 0.75 by the ramps' feet,
        /// Unity's lower), and two levels are at least an agent height (1.75 m) apart.
        const double LEVEL = 1.0;
        /// A cell that differs is an edge cell when Godot's edge at its level is at most this many cells away.
        const int EDGE_CELLS = 2;
        /// How far apart the two meshes' edges may lie at a point: both simplify their contours to within
        /// edge_max_error (1.3) cells of the voxels' edge.
        const double CONTOUR = 1.3 * CELL;
        /// How much farther than the mesh's nearest point an answer may be (m).
        const float NEAREST_WITHIN = 0.05f;

        static Dictionary<string, object> dump;
        GameObject parent;
        MapBuilder map;

        /// (Dump, GodotMesh, Cells and OffGodotsMesh are ShotsMapTests' too: its tour paths against Godot's mesh.)
        internal static Dictionary<string, object> Dump => dump ?? (dump = LoadObject("World", "nav_dump.json"));

        [SetUp]
        public void SetUp()
        {
            NavMesh.RemoveAllNavMeshData();
            parent = new GameObject("MapNavMeshTests");
            map = new MapBuilder();
            map.Build(parent.transform);
        }

        [TearDown]
        public void TearDown()
        {
            map?.Dispose();
            if (parent != null)
                UnityEngine.Object.DestroyImmediate(parent);
            NavMesh.RemoveAllNavMeshData();
        }

        // ---------------------------------------------------------------- helpers

        static string F(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

        static string V(Vector3 v) => "(" + F(v.x) + ", " + F(v.y) + ", " + F(v.z) + ")";

        /// Godot space <-> Unity space (GodotSpace: z -> -z), written out so the test does not use the conversion it checks.
        static Vector3 ToUnity(double[] g) => new Vector3((float)g[0], (float)g[1], (float)-g[2]);

        static Vector3 ToGodot(Vector3 u) => new Vector3(u.x, u.y, -u.z);

        static double Flat(Vector3 a, Vector3 b) => Math.Sqrt((a.x - b.x) * (a.x - b.x) + (a.z - b.z) * (a.z - b.z));

        static double Length(IReadOnlyList<Vector3> pts)
        {
            double sum = 0.0;
            for (int i = 1; i < pts.Count; i++)
                sum += Vector3.Distance(pts[i - 1], pts[i]);
            return sum;
        }

        static void None(List<string> problems, string what)
        {
            if (problems.Count > 0)
                Assert.Fail(problems.Count + " " + what + ":\n" + string.Join("\n", problems.Take(40)));
        }

        /// Godot's baked mesh from the golden, Godot space: its vertices and polygons.
        internal static (List<Vector3> verts, List<int[]> polys) GodotMesh()
        {
            var verts = Arr(Dump["vertices"]).Select(v => { double[] a = Nums(v); return new Vector3((float)a[0], (float)a[1], (float)a[2]); }).ToList();
            var polys = Arr(Dump["polygons"]).Select(p => Nums(p).Select(i => (int)i).ToArray()).ToList();
            return (verts, polys);
        }

        /// Unity's mesh on the navigation map, in Godot space, as triangles.
        static (List<Vector3> verts, List<int[]> polys) UnityMesh()
        {
            NavMeshTriangulation t = NavMesh.CalculateTriangulation();
            var verts = t.vertices.Select(ToGodot).ToList();
            var polys = new List<int[]>();
            for (int k = 0; k + 2 < t.indices.Length; k += 3)
                polys.Add(new[] { t.indices[k], t.indices[k + 1], t.indices[k + 2] });
            return (verts, polys);
        }

        static double Area(List<Vector3> verts, List<int[]> polys)
        {
            double sum = 0.0;
            foreach (int[] p in polys)
                for (int k = 1; k + 1 < p.Length; k++)
                    sum += Vector3.Cross(verts[p[k]] - verts[p[0]], verts[p[k + 1]] - verts[p[0]]).magnitude * 0.5;
            return sum;
        }

        /// The walking levels of a mesh at the centres of Godot's cells (the grid of the baking box, from its min corner,
        /// Godot X / Z): cell -> the mesh's heights there (one per level).
        internal static Dictionary<(int, int), List<double>> Cells(List<Vector3> verts, List<int[]> polys, double x0, double z0)
        {
            var cells = new Dictionary<(int, int), List<double>>();
            foreach (int[] p in polys)
                for (int k = 1; k + 1 < p.Length; k++)
                {
                    Vector3 a = verts[p[0]], b = verts[p[k]], c = verts[p[k + 1]];
                    double d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                    if (Math.Abs(d) < 1e-9)
                        continue;
                    int i0 = (int)Math.Floor((Math.Min(a.x, Math.Min(b.x, c.x)) - x0) / CELL - 0.5);
                    int i1 = (int)Math.Ceiling((Math.Max(a.x, Math.Max(b.x, c.x)) - x0) / CELL - 0.5);
                    int j0 = (int)Math.Floor((Math.Min(a.z, Math.Min(b.z, c.z)) - z0) / CELL - 0.5);
                    int j1 = (int)Math.Ceiling((Math.Max(a.z, Math.Max(b.z, c.z)) - z0) / CELL - 0.5);
                    for (int i = i0; i <= i1; i++)
                        for (int j = j0; j <= j1; j++)
                        {
                            double px = x0 + (i + 0.5) * CELL, pz = z0 + (j + 0.5) * CELL;
                            double w1 = ((b.z - c.z) * (px - c.x) + (c.x - b.x) * (pz - c.z)) / d;
                            double w2 = ((c.z - a.z) * (px - c.x) + (a.x - c.x) * (pz - c.z)) / d;
                            double w3 = 1.0 - w1 - w2;
                            if (w1 < -1e-7 || w2 < -1e-7 || w3 < -1e-7)
                                continue;
                            double h = w1 * a.y + w2 * b.y + w3 * c.y;
                            if (!cells.TryGetValue((i, j), out List<double> hs))
                                cells[(i, j)] = hs = new List<double>();
                            if (!hs.Any(e => Math.Abs(e - h) < LEVEL))
                                hs.Add(h);
                        }
                }
            return cells;
        }

        static bool Has(Dictionary<(int, int), List<double>> cells, (int, int) at, double h, double tol) =>
            cells.TryGetValue(at, out List<double> hs) && hs.Any(e => Math.Abs(e - h) <= tol);

        /// The golden's closest point record of the probe `name`.
        static Dictionary<string, object> Closest(string name) =>
            Arr(Dump["closest"]).Select(o => Obj(o)).Single(c => Str(c["name"]) == name);

        // ---------------------------------------------------------------- the settings

        [Test]
        public void TheSettingsAreGodotsNavigationMesh()
        {
            Dictionary<string, object> want = Obj(Dump["settings"]);
            NavMeshSettings nm = map.Nav.Settings;
            double[] aabb = Nums(want["filter_baking_aabb"]);
            double[] offset = Nums(want["filter_baking_aabb_offset"]);
            var got = new Dictionary<string, double>(StringComparer.Ordinal)
            {
                ["geometry_parsed_geometry_type"] = (int)nm.ParsedGeometryType,
                ["geometry_collision_mask"] = nm.GeometryCollisionMask,
                ["geometry_source_geometry_mode"] = (int)nm.SourceGeometryMode,
                ["cell_size"] = nm.CellSize,
                ["cell_height"] = nm.CellHeight,
                ["border_size"] = nm.BorderSize,
                ["agent_radius"] = nm.AgentRadius,
                ["agent_height"] = nm.AgentHeight,
                ["agent_max_climb"] = nm.AgentMaxClimb,
                ["agent_max_slope"] = nm.AgentMaxSlope,
                ["region_min_size"] = nm.RegionMinSize,
                ["region_merge_size"] = nm.RegionMergeSize,
                ["edge_max_length"] = nm.EdgeMaxLength,
                ["edge_max_error"] = nm.EdgeMaxError,
                ["vertices_per_polygon"] = nm.VerticesPerPolygon,
                ["detail_sample_distance"] = nm.DetailSampleDistance,
                ["detail_sample_max_error"] = nm.DetailSampleMaxError,
                ["sample_partition_type"] = nm.SamplePartitionType,
            };
            var problems = new List<string>();
            foreach (KeyValuePair<string, double> kv in got)
                if (!(Math.Abs(Num(want[kv.Key]) - kv.Value) <= 1e-6))
                    problems.Add(kv.Key + ": Godot " + F(Num(want[kv.Key])) + ", Unity " + F(kv.Value));
            foreach ((string key, bool value) in new[] { ("filter_low_hanging_obstacles", nm.FilterLowHangingObstacles),
                ("filter_ledge_spans", nm.FilterLedgeSpans), ("filter_walkable_low_height_spans", nm.FilterWalkableLowHeightSpans) })
                if (Bool(want[key]) != value)
                    problems.Add(key + ": Godot " + Bool(want[key]) + ", Unity " + value);
            Vector3 p = nm.FilterBakingAabbPosition, s = nm.FilterBakingAabbSize, o = nm.FilterBakingAabbOffset;
            double[] mine = { p.x, p.y, p.z, s.x, s.y, s.z };
            for (int i = 0; i < 6; i++)
                if (!(Math.Abs(aabb[i] - mine[i]) <= 1e-6))
                    problems.Add("filter_baking_aabb[" + i + "]: Godot " + F(aabb[i]) + ", Unity " + F(mine[i]));
            if (offset[0] != o.x || offset[1] != o.y || offset[2] != o.z)
                problems.Add("filter_baking_aabb_offset: Unity " + V(o));
            Assert.AreEqual(got.Count + 5, want.Count, "every setting of the golden is compared");
            // the map golden's NavigationMesh is the same one
            Dictionary<string, object> mapNav = Obj(LoadObject("World", "map_dump.json")["navigation"]);
            foreach (string key in want.Keys)
                if (mapNav.ContainsKey(key) && !SameJson(mapNav[key], want[key]))
                    problems.Add("map_dump.json navigation." + key + " differs from nav_dump.json's");
            None(problems, "setting(s) differ from Godot's");
            Assert.AreEqual(1 << Layers.World, nm.UnityLayerMask(), "Fighter.LAYER_WORLD is the World layer");
            Dictionary<string, object> mesh = Obj(Dump["mesh"]);
            Assert.AreEqual(Num(mesh["floor_y_min"]), MapNavMesh.GODOT_FLOOR_LIFT, 1e-6, "Godot's mesh over the hall floor");
            Assert.AreEqual(Num(mesh["floor_y_max"]), MapNavMesh.GODOT_FLOOR_LIFT, 1e-6, "Godot's mesh over the hall floor");
        }

        static bool SameJson(object a, object b)
        {
            if (a is List<object> la && b is List<object> lb)
                return la.Count == lb.Count && la.Zip(lb, SameJson).All(x => x);
            return Equals(a, b);
        }

        [Test]
        public void TheUnityBuildSettingsTakeGodotsAgentCellAndIslandSize()
        {
            NavMeshBuildSettings s = map.Nav.BuildSettings();
            Assert.AreEqual(0, s.agentTypeID, "agent type 0: the queries without a filter find the mesh");
            Assert.AreEqual(0.5f, s.agentRadius);
            Assert.AreEqual(1.75f, s.agentHeight);
            Assert.AreEqual(0.5f, s.agentClimb, "the step Godot climbs from the hall floor (NavMeshSettings.UnityClimb)");
            Assert.AreEqual(40f, s.agentSlope);
            Assert.IsTrue(s.overrideVoxelSize);
            // Godot's cell: with the 0.5 m climb Unity's ledge filter (Godot's is off) walks slopes up to 45 degrees
            // (the ramps are 28.6); the report below is Unity's own check of that
            Assert.AreEqual(0.25f, s.voxelSize, "Godot's cell size (NavMeshSettings.UnityVoxelSize)");
            Assert.AreEqual(22f * 22f * 0.25f * 0.25f, s.minRegionArea, 1e-6, "region_min_size 22: 484 cells of 0.25 m");
            Assert.AreEqual(0f, s.ledgeDropHeight);
            Assert.AreEqual(0f, s.maxJumpAcrossDistance);
            Assert.IsFalse(s.buildHeightMesh);
            // the baking box is one tile, from the mesh's origin at the box's min corner (Godot's voxel grid)
            Bounds local = map.Nav.LocalBounds;
            Assert.AreEqual(Vector3.zero, local.min);
            Assert.AreEqual(new Vector3(56f, 7.5f, 32f), local.size);
            Assert.IsTrue(s.overrideTileSize);
            Assert.Greater(s.tileSize * s.voxelSize, Mathf.Max(local.size.x, local.size.z), "one tile holds the box");
            Assert.AreEqual(new Vector3(-28f, -1f, -16f), map.Nav.DataPosition, "Godot's AABB (-28, -1, -16) + (56, 7.5, 32) in Unity space");
            string[] report = s.ValidationReport(new Bounds(map.Nav.DataPosition + local.center, local.size));
            Assert.IsEmpty(report, "Unity's check of the settings: " + string.Join("; ", report));
        }

        // ---------------------------------------------------------------- the sources

        [Test]
        public void TheBakeReadsTheCollidersUnderNavigationOnly()
        {
            map.SetBarriers(true);         // the prep phase's barriers are under Decor: never in the mesh, even when on
            List<NavMeshBuildSource> sources = map.Nav.CollectSources();
            Dictionary<string, object> src = Obj(Dump["source"]);
            Assert.AreEqual((int)Num(src["bodies_parsed"]), sources.Count, "Godot parses " + Num(src["bodies_parsed"]) + " bodies");
            Assert.AreEqual(12 * sources.Count, (int)Num(src["triangles"]), "Godot's are boxes too (12 triangles each)");
            Transform region = map.Root.transform.Find("Navigation");
            Assert.AreSame(region, map.Nav.Region);
            Assert.AreEqual(region.GetComponentsInChildren<BoxCollider>(true).Length, sources.Count);
            var barriers = new HashSet<Collider>(map.BarrierBodies());
            Assert.AreEqual(2, barriers.Count);
            var problems = new List<string>();
            foreach (NavMeshBuildSource s in sources)
            {
                var box = s.component as BoxCollider;
                if (s.shape != NavMeshBuildSourceShape.Box || box == null || !box.transform.IsChildOf(region) || barriers.Contains(box))
                {
                    problems.Add("source " + s.shape + " " + (s.component != null ? s.component.name : "(none)"));
                    continue;
                }
                Matrix4x4 want = box.transform.localToWorldMatrix * Matrix4x4.Translate(box.center);
                for (int i = 0; i < 16; i++)
                    if (Math.Abs(want[i] - s.transform[i]) > 1e-5f)
                    {
                        problems.Add("source transform of " + box.name);
                        break;
                    }
                if ((s.size - box.size).magnitude > 1e-4f || s.area != 0)
                    problems.Add("source of " + box.name + ": size " + V(s.size) + " (the box " + V(box.size) + "), area " + s.area);
            }
            None(problems, "source(s) are not the region's boxes");
        }

        // ---------------------------------------------------------------- the mesh

        [Test]
        public void TheMeshIsOnTheNavigationMapFromTheBakeUntilDisposeOrDisable()
        {
            Vector3 spawn = map.SpawnA;
            Assert.AreSame(map.Nav, map.Root.GetComponent<MapNavMesh>(), "on Root, where an IMapBuilder's user finds it");
            Assert.IsFalse(map.Nav.Baked);
            Assert.IsFalse(NavMesh.SamplePosition(spawn, out _, 2f, NavMesh.AllAreas), "nothing before the bake: the arena bakes after the build");
            map.Nav.Bake(false);
            Assert.IsTrue(map.Nav.Baked);
            Assert.IsTrue(NavMesh.SamplePosition(spawn, out _, 2f, NavMesh.AllAreas), "the spawn is on the mesh");
            map.Root.SetActive(false);
            Assert.IsFalse(NavMesh.SamplePosition(spawn, out _, 2f, NavMesh.AllAreas), "off the map while the map is inactive (a region out of the tree)");
            map.Root.SetActive(true);
            Assert.IsTrue(NavMesh.SamplePosition(spawn, out _, 2f, NavMesh.AllAreas), "back on");
            map.Dispose();
            map = null;
            Assert.IsFalse(NavMesh.SamplePosition(spawn, out _, 2f, NavMesh.AllAreas), "Dispose takes the mesh off the navigation map");
        }

        [Test]
        public void TheWalkableAreaIsGodotsCellByCell()
        {
            map.Nav.Bake(false);
            (List<Vector3> gv, List<int[]> gp) = GodotMesh();
            (List<Vector3> uv, List<int[]> up) = UnityMesh();
            double[] box = Nums(Obj(Dump["settings"])["filter_baking_aabb"]);
            Dictionary<(int, int), List<double>> godot = Cells(gv, gp, box[0], box[2]);
            Dictionary<(int, int), List<double>> unity = Cells(uv, up, box[0], box[2]);
            int godotSamples = godot.Values.Sum(l => l.Count), unitySamples = unity.Values.Sum(l => l.Count);
            int missing = 0, extra = 0;
            var problems = new List<string>();
            var lift = new List<double>();
            foreach (KeyValuePair<(int, int), List<double>> kv in godot)
                foreach (double h in kv.Value)
                {
                    if (Has(unity, kv.Key, h, LEVEL))
                    {
                        lift.Add(unity[kv.Key].First(e => Math.Abs(e - h) <= LEVEL) - h);
                        continue;
                    }
                    missing++;
                    if (!NearEdge(godot, kv.Key, h, wantInside: false))
                        problems.Add("Godot walks cell " + kv.Key + " at " + F(h) + " m, Unity does not (not at Godot's edge)");
                }
            foreach (KeyValuePair<(int, int), List<double>> kv in unity)
                foreach (double h in kv.Value)
                {
                    if (Has(godot, kv.Key, h, LEVEL))
                        continue;
                    extra++;
                    if (!NearEdge(godot, kv.Key, h, wantInside: true))
                        problems.Add("Unity walks cell " + kv.Key + " at " + F(h) + " m, Godot does not (not at Godot's edge)");
                }
            double godotArea = Num(Obj(Dump["mesh"])["area"]), unityArea = Area(uv, up);
            (int edge, int rim) = EdgeAndRim(godot);
            string stats = "cells: Godot " + godotSamples + " (its edge " + edge + ", the rim outside it " + rim + "), Unity "
                + unitySamples + ", only Godot " + missing + ", only Unity " + extra + "; area: Godot " + F(godotArea)
                + " m2, Unity " + F(unityArea) + " m2; Unity's mesh over Godot's: "
                + (lift.Count > 0 ? F(lift.Min()) + " .. " + F(lift.Max()) + " m (mean " + F(lift.Average()) + ")" : "no common cell");
            TestContext.WriteLine(stats);
            Debug.Log("WolfArena: navigation mesh vs Godot's: " + stats);
            None(problems, "cell(s) differ away from Godot's edges (" + stats + ")");
            // and Godot's edge is mostly Unity's to the cell: an edge moved by a cell all round would differ on all of
            // Godot's edge cells (or the rim just outside them), a local difference of the two contours on a few
            Assert.Less(missing, edge / 2, "Unity walks most of Godot's edge cells (" + stats + ")");
            Assert.Less(extra, rim / 2, "Unity walks little of the rim outside Godot's edge (" + stats + ")");
            Assert.AreEqual(godotArea, unityArea, godotArea * 0.03, "the area within 3 % (" + stats + ")");
        }

        /// Godot's edge cells (a cell it walks next to one it does not walk at that level) and its rim (a cell it does
        /// not walk at a level next to one it walks there), side by side.
        static (int edge, int rim) EdgeAndRim(Dictionary<(int, int), List<double>> godot)
        {
            var sides = new[] { (1, 0), (-1, 0), (0, 1), (0, -1) };
            var rim = new Dictionary<(int, int), List<double>>();
            int edge = 0;
            foreach (KeyValuePair<(int, int), List<double>> kv in godot)
                foreach (double h in kv.Value)
                {
                    bool onEdge = false;
                    foreach ((int di, int dj) in sides)
                    {
                        (int, int) n = (kv.Key.Item1 + di, kv.Key.Item2 + dj);
                        if (Has(godot, n, h, LEVEL))
                            continue;
                        onEdge = true;
                        if (!rim.TryGetValue(n, out List<double> hs))
                            rim[n] = hs = new List<double>();
                        if (!hs.Any(e => Math.Abs(e - h) < LEVEL))
                            hs.Add(h);
                    }
                    if (onEdge)
                        edge++;
                }
            return (edge, rim.Values.Sum(l => l.Count));
        }

        /// Whether Godot's mesh edge at height `h` is within EDGE_CELLS of `at`: a cell there that Godot walks at that level
        /// (wantInside, for a cell only Unity walks) or one it does not (for a cell only Godot walks).
        static bool NearEdge(Dictionary<(int, int), List<double>> godot, (int, int) at, double h, bool wantInside)
        {
            for (int di = -EDGE_CELLS; di <= EDGE_CELLS; di++)
                for (int dj = -EDGE_CELLS; dj <= EDGE_CELLS; dj++)
                {
                    if (di == 0 && dj == 0)
                        continue;
                    bool inside = Has(godot, (at.Item1 + di, at.Item2 + dj), h, LEVEL);
                    if (inside == wantInside)
                        return true;
                }
            return false;
        }

        [Test]
        public void TheClimbIsTheStepGodotClimbsFromTheHallFloor()
        {
            // Godot's mesh is a cell over a top's cell: the high ground's roofs (C_H, in the cell up to 2.75) have it
            // at 3.0. The hall floor (y = 0) lies exactly on a cell boundary, four cells over the baking box's bottom,
            // and Godot puts it in the cell above: its mesh is two cells over it, not one.
            Dictionary<string, object> settings = Obj(Dump["settings"]);
            double cell = Num(settings["cell_height"]), bottom = Nums(settings["filter_baking_aabb"])[1];
            Assert.AreEqual(4.0, (0.0 - bottom) / cell, 1e-9, "the hall floor is on a cell boundary");
            Assert.AreEqual(2.0 * cell, Num(Obj(Dump["mesh"])["floor_y_min"]), 1e-6, "Godot's mesh two cells over the floor");
            foreach (string roof in new[] { "high_ground_a_roof", "high_ground_b_roof" })
                Assert.AreEqual(bottom + (Math.Ceiling((MapBuilder.C_H - bottom) / cell) + 1.0) * cell,
                    Nums(Closest(roof)["closest"])[1], 1e-6, roof + ": Godot's mesh a cell over the roof's cell");
            // so Godot climbs from the floor (in one cell, agent_max_climb / cell_height) to every top below two cells
            Assert.AreEqual(0.25, Num(settings["agent_max_climb"]), 1e-9);
            Assert.AreEqual(2.0 * cell, map.Nav.Settings.UnityClimb(), 1e-6, "Unity climbs the step Godot climbs from the floor");
            // the pallet stacks, the 2- and 3-high ones higher than agent_max_climb (0.288 and 0.432 m), are under
            // Godot's mesh and Unity's
            map.Nav.Bake(false);
            var problems = new List<string>();
            foreach (string name in new[] { "pallets_1_a", "pallets_2_a", "pallets_3_a" })
            {
                Dictionary<string, object> c = Closest(name);
                Vector3 p = ToUnity(Nums(c["pos"]));
                if (Flat(p, ToUnity(Nums(c["closest"]))) > 0.01)
                    problems.Add(name + ": not on Godot's mesh");
                if (!NavMesh.SamplePosition(p, out NavMeshHit hit, 1f, NavMesh.AllAreas) || Flat(p, hit.position) > 0.05)
                    problems.Add(name + ": not on Unity's mesh (" + (hit.hit ? "nearest " + V(ToGodot(hit.position)) : "nothing")
                        + " in Godot space)");
            }
            None(problems, "pallet stack(s) not walked");
        }

        [Test]
        public void EveryPartOfTheMeshIsReachableAndTheUnreachableTopsAreDropped()
        {
            Assert.AreEqual(1, Arr(Dump["islands"]).Count, "Godot's mesh is one island");
            map.Nav.Bake(false);
            Assert.IsTrue(NavMesh.SamplePosition(map.SpawnA, out NavMeshHit start, 2f, NavMesh.AllAreas));
            NavMeshTriangulation t = NavMesh.CalculateTriangulation();
            Assert.Greater(t.indices.Length, 0, "a mesh");
            var path = new NavMeshPath();
            var problems = new List<string>();
            for (int k = 0; k + 2 < t.indices.Length; k += 3)
            {
                Vector3 c = (t.vertices[t.indices[k]] + t.vertices[t.indices[k + 1]] + t.vertices[t.indices[k + 2]]) / 3f;
                if (!NavMesh.CalculatePath(start.position, c, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete)
                    problems.Add("triangle " + (k / 3) + " at " + V(ToGodot(c)) + " (Godot space): " + path.status);
            }
            None(problems, "part(s) of the mesh the spawn cannot reach (Godot drops every unreachable island)");
            // the roofs without a ramp (the long containers', across the hall's middle line x = 0) and the stack's top
            foreach (object o in Arr(Dump["closest"]))
            {
                Dictionary<string, object> c = Obj(o);
                string name = Str(c["name"]);
                if (name != "long_container_a_roof" && name != "long_container_b_roof" && name != "stack_a_top")
                    continue;
                Assert.IsFalse(NavMesh.SamplePosition(ToUnity(Nums(c["pos"])), out NavMeshHit hit, 0.6f, NavMesh.AllAreas),
                    name + " is dropped in Godot, but Unity's mesh is at " + V(hit.position));
            }
        }

        [Test]
        public void TheBotsPathsAreGodots()
        {
            map.Nav.Bake(false);
            double[] box = Nums(Obj(Dump["settings"])["filter_baking_aabb"]);
            (List<Vector3> gv, List<int[]> gp) = GodotMesh();
            Dictionary<(int, int), List<double>> godot = Cells(gv, gp, box[0], box[2]);
            var problems = new List<string>();
            var shorter = new List<string>();
            var lengths = new Dictionary<string, (double godot, double unity)>(StringComparer.Ordinal);
            var path = new NavMeshPath();
            foreach (object o in Arr(Dump["paths"]))
            {
                Dictionary<string, object> p = Obj(o);
                string what = Str(p["from"]) + " -> " + Str(p["to"]);
                // map_get_path: both ends go to their closest points on the mesh first
                Assert.IsTrue(NavMesh.SamplePosition(ToUnity(Nums(p["from_pos"])), out NavMeshHit a, 10f, NavMesh.AllAreas), what);
                Assert.IsTrue(NavMesh.SamplePosition(ToUnity(Nums(p["to_pos"])), out NavMeshHit b, 10f, NavMesh.AllAreas), what);
                Vector3 goal = ToUnity(Nums(p["goal"]));
                if (Flat(goal, b.position) > CONTOUR)
                    problems.Add(what + ": the goal on the mesh: Godot " + V(goal) + ", Unity " + V(b.position));
                bool ok = NavMesh.CalculatePath(a.position, b.position, NavMesh.AllAreas, path);
                bool reached = ok && path.status == NavMeshPathStatus.PathComplete;
                if (reached != Bool(p["reached"]))
                {
                    problems.Add(what + ": Godot " + (Bool(p["reached"]) ? "reaches" : "does not reach") + " the goal, Unity " + path.status);
                    continue;
                }
                double want = Num(p["length"]), got = Length(path.corners);
                lengths[what] = (want, got);
                string line = what + ": Godot " + F(want) + " m (" + Arr(p["points"]).Count + " points), Unity " + F(got) + " m ("
                    + path.corners.Length + " corners)";
                TestContext.WriteLine(line);
                Debug.Log("WolfArena: path " + line);
                if (Math.Abs(want - got) <= Math.Max(0.5, want * 0.03))
                    continue;
                // a shorter way that is all on Godot's mesh is one Godot's search did not take; anything else is a
                // difference of the meshes
                Vector3? off = got < want ? OffGodotsMesh(godot, box[0], box[2], path.corners) : null;
                if (got < want && off == null)
                    shorter.Add(what);
                else
                    problems.Add(line + (off != null ? "; off Godot's mesh at " + V(off.Value) : "") + "; Unity's corners (Godot space): "
                        + string.Join(" ", path.corners.Select(c => V(ToGodot(c)))));
            }
            None(problems, "path(s) differ from Godot's");
            // Godot's search is not always the shortest: its spawn_b -> zone_center goes north of the east high
            // ground, through the open container, 2 m longer than its own two legs by the high ground's south end, the
            // way Unity's takes. The arena's bots (Unity's NavMesh queries) take the shorter way there; that is the one
            // path that differs.
            const string LONGER = "spawn_b -> zone_center";
            double south = lengths["spawn_b -> high_ground_b_south"].godot + lengths["high_ground_b_south -> zone_center"].godot;
            Assert.Greater(lengths[LONGER].godot - south, 1.0, "Godot's own legs by the south end are shorter");
            Assert.AreEqual(south, lengths[LONGER].unity, 0.5, "Unity's " + LONGER + " is Godot's way by the south end");
            CollectionAssert.AreEqual(new[] { LONGER }, shorter, "the paths shorter in Unity (on Godot's mesh)");
        }

        /// The first point along `corners` (Unity space, every 0.1 m) that is off Godot's mesh, in Godot space: in no
        /// cell Godot walks at that level and next to none (its edges and Unity's may differ by a cell); null if none.
        internal static Vector3? OffGodotsMesh(Dictionary<(int, int), List<double>> godot, double x0, double z0, Vector3[] corners)
        {
            for (int k = 1; k < corners.Length; k++)
            {
                Vector3 a = ToGodot(corners[k - 1]), b = ToGodot(corners[k]);
                int steps = Math.Max(1, (int)Math.Ceiling(Vector3.Distance(a, b) / 0.1));
                for (int s = 0; s <= steps; s++)
                {
                    Vector3 q = Vector3.Lerp(a, b, s / (float)steps);
                    int i = (int)Math.Floor((q.x - x0) / CELL), j = (int)Math.Floor((q.z - z0) / CELL);
                    bool on = false;
                    for (int di = -1; di <= 1 && !on; di++)
                        for (int dj = -1; dj <= 1 && !on; dj++)
                            on = Has(godot, (i + di, j + dj), q.y, LEVEL);
                    if (!on)
                        return q;
                }
            }
            return null;
        }

        [Test]
        public void TheClosestPointsAreGodots()
        {
            map.Nav.Bake(false);
            var problems = new List<string>();
            foreach (object o in Arr(Dump["closest"]))
            {
                Dictionary<string, object> c = Obj(o);
                string name = Str(c["name"]);
                Vector3 want = ToUnity(Nums(c["closest"]));
                if (!Arena.ClosestOnMesh(ToUnity(Nums(c["pos"])), out NavMeshHit hit, out _))
                {
                    problems.Add(name + ": no mesh point within " + F(Arena.NAV_REACH) + " m");
                    continue;
                }
                string line = name + ": Godot " + V(ToGodot(want)) + ", Unity " + V(ToGodot(hit.position)) + " (Godot space)";
                TestContext.WriteLine(line);
                Debug.Log("WolfArena: closest " + line);
                if (Flat(want, hit.position) > CONTOUR || Math.Abs(want.y - hit.position.y) > LEVEL)
                    problems.Add(line);
            }
            None(problems, "closest point(s) differ from Godot's (arena.gd closest_nav_point)");
        }

        /// The nearest point of Godot's mesh to a place (map_get_closest_point: every polygon asked), Godot space.
        sealed class GodotNearest
        {
            readonly List<Bounds> boxes = new List<Bounds>();
            readonly List<Vector3[]> triangles = new List<Vector3[]>();

            public GodotNearest()
            {
                (List<Vector3> verts, List<int[]> polys) = GodotMesh();
                foreach (int[] p in polys)
                    for (int k = 1; k + 1 < p.Length; k++)
                    {
                        var t = new[] { verts[p[0]], verts[p[k]], verts[p[k + 1]] };
                        var box = new Bounds(t[0], Vector3.zero);
                        box.Encapsulate(t[1]);
                        box.Encapsulate(t[2]);
                        triangles.Add(t);
                        boxes.Add(box);
                    }
            }

            public Vector3 To(Vector3 p)
            {
                float best = float.PositiveInfinity;
                Vector3 at = p;
                for (int i = 0; i < triangles.Count; i++)
                {
                    if (boxes[i].SqrDistance(p) >= best)
                        continue;
                    Vector3 c = OnTriangle(p, triangles[i][0], triangles[i][1], triangles[i][2]);
                    if ((c - p).sqrMagnitude < best)
                    {
                        best = (c - p).sqrMagnitude;
                        at = c;
                    }
                }
                return at;
            }

            /// The triangle's point nearest to `p`: a corner, a point of an edge, or `p` straight onto its plane.
            static Vector3 OnTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
            {
                Vector3 ab = b - a, ac = c - a, ap = p - a, bp = p - b, cp = p - c;
                float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
                if (d1 <= 0f && d2 <= 0f)
                    return a;
                float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
                if (d3 >= 0f && d4 <= d3)
                    return b;
                float vc = d1 * d4 - d3 * d2;
                if (vc <= 0f && d1 >= 0f && d3 <= 0f)
                    return a + ab * (d1 / (d1 - d3));
                float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
                if (d6 >= 0f && d5 <= d6)
                    return c;
                float vb = d5 * d2 - d1 * d6;
                if (vb <= 0f && d2 >= 0f && d6 <= 0f)
                    return a + ac * (d2 / (d2 - d6));
                float va = d3 * d6 - d5 * d4;
                if (va <= 0f && d4 >= d3 && d5 >= d6)
                    return b + (c - b) * ((d4 - d3) / (d4 - d3 + d5 - d6));
                float sum = va + vb + vc;
                return a + ab * (vb / sum) + ac * (vc / sum);
            }
        }

        /// <summary>
        /// Every half metre of the hall, on its floor (where the closing zone's spots are), in a jump and at the height of the
        /// high ground's roof: what the arena answers is the nearest point of the mesh, as Godot's map_get_closest_point is
        /// (a look that reaches less far finds nothing); and it costs a few looks at the mesh. NavMesh.SamplePosition asked
        /// for 64 m at once answers 140 of the floor's spots with a roof.
        /// Against Godot's own mesh: on the floor every spot is answered on Godot's level, and no answer is farther than the
        /// two meshes' edges lie apart (in a jump some spots are as near to a roof as to the floor). At the roof's height only
        /// Godot's mesh has the top crate of the high grounds' steps (1 m beside the roof), so there an answer can be a metre
        /// farther than Godot's.
        /// </summary>
        [TestCase(0f, 0.5, 0, 2.5)]
        [TestCase(1.1f, 0.5, 40, 3.2)]
        [TestCase(2.6f, 1.5, 100, 4.0)]
        public void TheClosestPointIsTheNearestAllOverTheHall(float height, double fartherAtMost, int otherLevelAtMost, double looksAtMost)
        {
            map.Nav.Bake(false);
            var godot = new GodotNearest();
            Vector3 lift = Vector3.up * (MapNavMesh.GODOT_FLOOR_LIFT - Arena.NAV_FLOOR_LIFT);
            var problems = new List<string>();
            int spots = 0, otherLevel = 0, total = 0, worst = 0;
            double farthest = 0.0;
            for (float x = -27.5f; x < 27.6f; x += 0.5f)
                for (float z = -15.5f; z < 15.6f; z += 0.5f)
                {
                    var p = new Vector3(x, height, z);
                    spots++;
                    Assert.IsTrue(Arena.ClosestOnMesh(new Vector3(x, height, -z), out NavMeshHit hit, out int looks), "a point for " + V(p));
                    total += looks;
                    worst = Math.Max(worst, looks);
                    // both meshes measured alike: Unity's as high over the floor as Godot's is
                    Vector3 at = ToGodot(hit.position) + lift, want = godot.To(p), got = godot.To(at);
                    double farther = Vector3.Distance(p, got) - Vector3.Distance(p, want);
                    farthest = Math.Max(farthest, farther);
                    float less = Vector3.Distance(p, at) - NEAREST_WITHIN;
                    if (less > 0f && NavMesh.SamplePosition(new Vector3(x, height - lift.y, -z), out NavMeshHit nearer, less, NavMesh.AllAreas))
                        problems.Add(V(p) + ": the answer " + V(at) + ", nearer lies " + V(ToGodot(nearer.position) + lift) + " (Godot space)");
                    if (farther > fartherAtMost)
                        problems.Add(V(p) + ": the answer " + V(at) + ", Godot's " + V(want) + " (Godot space), " + F(farther) + " m farther");
                    if (Math.Abs(want.y - got.y) > LEVEL)
                        otherLevel++;
                }
            double mean = total / (double)spots;
            string stats = "the closest point of " + spots + " spots " + F(height) + " m up: at most " + F(farthest) + " m farther than Godot's; "
                + otherLevel + " on another level than Godot's; looks at the mesh: " + F(mean) + " a spot, at most " + worst;
            TestContext.WriteLine(stats);
            Debug.Log("WolfArena: " + stats);
            None(problems, "closest point(s) not the nearest (" + stats + ")");
            Assert.LessOrEqual(otherLevel, otherLevelAtMost, stats);
            Assert.LessOrEqual(worst, 6, stats);
            Assert.LessOrEqual(mean, looksAtMost, stats);
        }

        // ---------------------------------------------------------------- the threaded bake

        [UnityTest]
        public IEnumerator TheThreadedBakeFinishesOnTheMainThreadWithTheSameMesh()
        {
            int finished = 0, thread = -1, main = Thread.CurrentThread.ManagedThreadId;
            map.Nav.BakeFinished += () =>
            {
                finished++;
                thread = Thread.CurrentThread.ManagedThreadId;
            };
            map.Nav.Bake(true);
            Assert.IsTrue(map.Nav.Baking);
            Assert.AreEqual(0, finished, "bake_finished comes when the bake is done, not from the call");
            LogAssert.Expect(LogType.Error, "WolfArena: " + MapNavMesh.ALREADY_BAKING);
            map.Nav.Bake(true);            // refused, as Godot refuses a second bake of a baking mesh
            float until = Time.realtimeSinceStartup + 30f;
            while (!map.Nav.Baked && Time.realtimeSinceStartup < until)
                yield return null;
            Assert.IsTrue(map.Nav.Baked, "the threaded bake finished within 30 s");
            Assert.IsFalse(map.Nav.Baking);
            Assert.AreEqual(1, finished);
            Assert.AreEqual(main, thread, "on the main thread");
            NavMeshTriangulation threaded = NavMesh.CalculateTriangulation();
            map.Nav.Bake(false);
            Assert.AreEqual(2, finished);
            NavMeshTriangulation direct = NavMesh.CalculateTriangulation();
            Assert.Greater(direct.indices.Length, 0);
            CollectionAssert.AreEqual(direct.vertices, threaded.vertices, "the threaded bake makes the main thread's mesh");
            CollectionAssert.AreEqual(direct.indices, threaded.indices);
        }
    }
}
