// World lane (PLAN 7: tests/shots_map.gd -> world): the map tour's checks of the map itself, tests/shots_map.gd at the
// pin 19eeff1 (its last commit 75872f5), run on the Unity map against Goldens/World/map_tour.json, which
// Goldens/World/make_map_tour.gd made by running the test's OWN functions (_nav_checks, _nav_overlay, _dump_colliders)
// on the game's own map with Godot 4.7.2 (its header says what each part holds). Each Godot function is a [Test] of its
// name in PascalCase (PLAN 7), split where it checks several things:
//   _nav_checks      NavChecks_ZoneCentreIsOpenFloor: the zone's final circle (4 m round zone_center) is open floor and
//                    at most a quarter of the 6 m circle lies in an obstacle's footprint (the test's own sample points;
//                    the counts are Godot's, point for point);
//                    NavChecks_TheTargetsAreReachedFromSpawnA: the bots' path from spawn A to each of the test's 14
//                    targets ends within 1.2 m of it, about as long as Godot's (bay_centre's shorter, on Godot's own
//                    mesh: Godot's search takes a longer way there);
//                    NavChecks_RandomPointsAreReachableFromSpawnA: 60 random points of the mesh, and Godot's own 60, are
//                    reached from spawn A (the path ends within 0.8 m)
//   _nav_overlay     NavOverlay_TheMeshIsOneIsland: the mesh's polygons joined by their shared edges are one island
//   _dump_colliders  DumpColliders_TheCountsAreGodots: the box colliders under Navigation and Decor (and how many are
//                    off), the obstacles and the cover points
// The bots' queries are Unity's NavMesh queries on MapNavMesh's bake (as the arena's bots make them): Godot's
// map_get_path(map, from, to, true) takes both ends to their closest mesh points first (here SamplePosition), then the
// corridor's path (CalculatePath's corners); map_get_random_point(map, 1, false) takes a random polygon of the mesh,
// then a random point in it (here a random triangle of the mesh's triangulation, seeded: the same points every run).
// The two meshes float differently over what they cover (Godot's half a metre over the floor, Unity's lower:
// MapNavMeshTests), so a distance to a Godot point is measured on the floor plan, at its walking level (LEVEL); the
// shorter-path check reads Godot's mesh from Goldens/World/nav_dump.json through MapNavMeshTests' helpers.
// Not here (each needs what this lane does not have yet): run()'s walks (the barrier holds the player in PREP and lets
// him out in FIGHT, the crate steps and the ramp up to the high ground: a fighter, the arena lane's), MAPPERF (draw calls
// and primitives per graphics level within 220 and 250000: frames of a graphics device), the views (frames of a
// graphics device too: STEP 1f's screenshot pair, map_prep_a and map_fight_a, is Goldens/World/make_spawn_pair.py's,
// its golden checked by SpawnPairTests) and _minimap_hotspot (the arena's minimap texture).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using WolfArena.Game.World;
using static WolfArena.Game.Tests.World.GodotChecks;
using static WolfArena.Game.Tests.World.WorldJson;

namespace WolfArena.Game.Tests.World
{
    public class ShotsMapTests
    {
        /// The SHA-256 of tests/shots_map.gd at the pin 19eeff1 (its last commit 75872f5): a golden made from a changed
        /// test fails here until the port follows it.
        const string SHOTS_MAP_GD_SHA256 = "711e03d21f8ac64557e41de7e4f6c789a372488dc57b6b90fdf53f44bfd1b4dd";
        /// _nav_checks: the zone's final circle and the ring round it, and how much of each may lie in an obstacle.
        static readonly (double radius, double limit)[] ZONE = { (4.0, 0.0), (6.0, 0.25) };
        /// _nav_checks: a target is reached when its path ends this close to it; a random point when its path does so.
        const float TARGET_REACH = 1.2f;
        const float RANDOM_REACH = 0.8f;
        const int RANDOM_POINTS = 60;
        /// The seed of this port's random points (make_map_tour.gd's SEED: Godot's generator is not this one, so the
        /// points differ; Godot's own are checked too).
        const int SEED = 19;
        /// One walking level: Unity's mesh is under or over a Godot point by less (MapNavMeshTests.LEVEL).
        const double LEVEL = 1.0;
        /// How much longer or shorter than Godot's a path to a target may be: half a metre, or 3 % of a longer one, as
        /// MapNavMeshTests.TheBotsPathsAreGodots allows (the two meshes float differently and their polygons differ along
        /// the edges; a different way round is more).
        const double PATH_SLACK_M = 0.5;
        const double PATH_SLACK = 0.03;

        static Dictionary<string, object> golden;

        static Dictionary<string, object> Golden => golden ?? (golden = LoadObject("World", "map_tour.json"));

        GameObject parent;
        MapBuilder map;

        [SetUp]
        public void SetUp()
        {
            NavMesh.RemoveAllNavMeshData();
            parent = new GameObject("ShotsMapTests");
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

        static double Length(Vector3[] pts)
        {
            double sum = 0.0;
            for (int i = 1; i < pts.Length; i++)
                sum += Vector3.Distance(pts[i - 1], pts[i]);
            return sum;
        }

        /// Spawn A's closest point on the mesh: where map_get_path starts a path from mb.spawn_a.
        Vector3 Start()
        {
            Assert.IsTrue(NavMesh.SamplePosition(map.SpawnA, out NavMeshHit start, 10f, NavMesh.AllAreas), "spawn A's closest mesh point");
            return start.position;
        }

        // ---------------------------------------------------------------- the golden

        [Test]
        public void Golden_IsTheTestsOwnRunAtThePin()
        {
            Dictionary<string, object> meta = Obj(Golden["meta"]);
            Assert.AreEqual("19eeff1", Str(meta["pin"]), "the pin the golden was made at");
            Assert.That(Str(meta["godot"]), Does.StartWith("4.7.2"), "Godot's version");
            Assert.AreEqual(SHOTS_MAP_GD_SHA256, Str(Obj(meta["sources_sha256"])["tests/shots_map.gd"]),
                "the golden was made from another shots_map.gd: port what changed, then update SHOTS_MAP_GD_SHA256");
            Assert.AreEqual((double)SEED, Num(meta["seed"]), "make_map_tour.gd's SEED");
            // the test's own verdict on Godot's map: every check passed, and its lines say so
            Assert.AreEqual(0.0, Num(Obj(Golden["verdict"])["fails"]), "shots_map.gd's fails on Godot's map");
            List<string> lines = Arr(Golden["lines"]).Select(Str).ToList();
            Assert.AreEqual(20, lines.Count, "the lines _nav_checks, _nav_overlay and _dump_colliders print");
            CollectionAssert.IsEmpty(lines.Where(l => l.Contains("FAIL")).ToList(), "no FAIL line");
            Assert.AreEqual(ZONE.Length, Arr(Golden["zone"]).Count, "the golden's circles");
            for (int i = 0; i < ZONE.Length; i++)
            {
                Dictionary<string, object> z = Obj(Arr(Golden["zone"])[i]);
                Assert.AreEqual(ZONE[i].radius, Num(z["radius"]), "circle " + i);
                Assert.AreEqual(ZONE[i].limit, Num(z["limit"]), "circle " + i + "'s limit");
            }
            Assert.AreEqual(14, Arr(Golden["paths"]).Count, "the test's 14 targets");
            Assert.AreEqual((double)RANDOM_POINTS, Num(Obj(Golden["random"])["count"]), "the test's random points");
        }

        // ---------------------------------------------------------------- _nav_checks

        /// "The safe zone ends as a 4 m circle around zone_center: that must be open floor (no obstacle footprint), and so
        /// should most of the 6 m ring around it." The test's own grid (81 x 81 points over the circle's square, those
        /// inside radius - 0.05: "a wall touching the edge is fine") in Godot's single-precision Vector2 and Rect2
        /// (has_point: the left and top edges in, the right and bottom out, as Unity's Rect.Contains).
        [Test]
        public void NavChecks_ZoneCentreIsOpenFloor()
        {
            GodotChecks.All(() =>
            {
                Vector3 zc = ToGodot(map.ZoneCenter);
                var c = new Vector2(zc.x, zc.z);
                Check(c == Vector2.zero, "zone_center is the hall's centre (" + V(zc) + ")");
                for (int i = 0; i < ZONE.Length; i++)
                {
                    (double rad, double limit) = ZONE[i];
                    Dictionary<string, object> want = Obj(Arr(Golden["zone"])[i]);
                    (int inside, int blocked) = Circle(c, rad, map.Obstacles);
                    double frac = blocked / (double)Math.Max(inside, 1);
                    string line = "zone centre r=" + F(rad) + " m: obstacles cover " + (frac * 100.0).ToString("0.0", CultureInfo.InvariantCulture)
                        + " % of the circle (" + blocked + " of " + inside + " points; Godot " + F(Num(want["blocked"])) + " of "
                        + F(Num(want["inside"])) + ")";
                    TestContext.WriteLine(line);
                    Debug.Log("WolfArena: " + line);
                    Check(inside == (int)Num(want["inside"]), line + ": the circle's points are Godot's");
                    Check(blocked == (int)Num(want["blocked"]), line + ": the points in an obstacle are Godot's");
                    Check(frac <= limit, line + ": at most " + F(limit * 100.0) + " %");
                }
            });
        }

        /// _nav_checks' loop: the points of the 81 x 81 grid inside the circle, and how many of them are in an obstacle's
        /// footprint. Godot's float (real_t) arithmetic: Vector2(ix, iz) * (rad / 40.0) and c + that in single precision,
        /// distance_to a single-precision square root, compared with the double rad - 0.05.
        static (int inside, int blocked) Circle(Vector2 c, double rad, IReadOnlyList<Rect> obstacles)
        {
            float step = (float)(rad / 40.0);
            int inside = 0, blocked = 0;
            for (int ix = -40; ix <= 40; ix++)
                for (int iz = -40; iz <= 40; iz++)
                {
                    var q = new Vector2((float)(c.x + (float)(ix * step)), (float)(c.y + (float)(iz * step)));
                    float dx = (float)(q.x - c.x), dy = (float)(q.y - c.y);
                    float d = (float)Math.Sqrt((float)((float)(dx * dx) + (float)(dy * dy)));
                    if (d > rad - 0.05)
                        continue;
                    inside++;
                    for (int k = 0; k < obstacles.Count; k++)
                        if (HasPoint(obstacles[k], q))
                        {
                            blocked++;
                            break;
                        }
                }
            return (inside, blocked);
        }

        /// Rect2.has_point (single precision).
        static bool HasPoint(Rect r, Vector2 p) =>
            !(p.x < r.x) && !(p.y < r.y) && !(p.x >= (float)(r.x + r.width)) && !(p.y >= (float)(r.y + r.height));

        /// The path from spawn A (map_get_path(nav_map, mb.spawn_a, to, true)) to each of the test's targets: it has more
        /// than one point and ends within 1.2 m of the target ("MAPNAV OK <target> path_points=.. length=.. end=.."), and
        /// it is about as long as Godot's, or shorter on Godot's own mesh where Godot's search takes a longer way
        /// (MapNavMeshTests.TheBotsPathsAreGodots: Godot's search is not always the shortest).
        [Test]
        public void NavChecks_TheTargetsAreReachedFromSpawnA()
        {
            map.Nav.Bake(false);
            Vector3 start = Start();
            var path = new NavMeshPath();
            double[] box = Nums(Obj(MapNavMeshTests.Dump["settings"])["filter_baking_aabb"]);
            (List<Vector3> gv, List<int[]> gp) = MapNavMeshTests.GodotMesh();
            Dictionary<(int, int), List<double>> godotMesh = MapNavMeshTests.Cells(gv, gp, box[0], box[2]);
            var shorter = new List<string>();
            var lengths = new Dictionary<string, (double godot, double unity)>(StringComparer.Ordinal);
            var targets = new Dictionary<string, Vector3>(StringComparer.Ordinal);
            GodotChecks.All(() =>
            {
                foreach (object o in Arr(Golden["paths"]))
                {
                    Dictionary<string, object> p = Obj(o);
                    string key = Str(p["key"]);
                    Check(ToUnity(Nums(p["from"])) == map.SpawnA, key + ": Godot's path starts at mb.spawn_a, the map's spawn A");
                    Vector3 to = ToUnity(Nums(p["to"]));
                    targets[key] = to;
                    if (!NavMesh.SamplePosition(to, out NavMeshHit goal, 10f, NavMesh.AllAreas))
                    {
                        Check(false, key + ": no mesh point within 10 m of " + V(ToGodot(to)) + " (Godot space)");
                        continue;
                    }
                    bool found = NavMesh.CalculatePath(start, goal.position, NavMesh.AllAreas, path);
                    Vector3[] corners = found ? path.corners : new Vector3[0];
                    Vector3 end = corners.Length > 0 ? corners[corners.Length - 1] : Vector3.positiveInfinity;
                    bool ok = corners.Length > 1 && Vector3.Distance(end, to) < TARGET_REACH;
                    double want = Num(p["length"]), got = Length(corners);
                    lengths[key] = (want, got);
                    string line = key + " path_points=" + corners.Length + " length=" + F(got) + " end=" + V(ToGodot(end))
                        + " (Godot space; " + path.status + "); Godot: " + Arr(p["points"]).Count + " points, " + F(want) + " m";
                    TestContext.WriteLine((ok ? "OK " : "FAIL ") + line + "; Unity's corners (Godot space): "
                        + string.Join(" ", corners.Select(c => V(ToGodot(c)))));
                    Debug.Log("WolfArena: tour path " + line);
                    Check(Bool(p["ok"]), key + ": Godot reaches it");
                    Check(ok, key + ": not reached (the end within " + F(TARGET_REACH) + " m): " + line);
                    if (Math.Abs(got - want) <= Math.Max(PATH_SLACK_M, PATH_SLACK * want))
                        continue;
                    // a shorter way that is all on Godot's mesh is one Godot's search did not take; anything else is a
                    // difference of the meshes
                    Vector3? off = got < want ? MapNavMeshTests.OffGodotsMesh(godotMesh, box[0], box[2], corners) : null;
                    if (got < want && off == null)
                        shorter.Add(key);
                    else
                        Check(false, key + ": the length differs from Godot's" + (off != null ? " (off Godot's mesh at " + V(off.Value) + ")" : "")
                            + ": " + line + "; Unity's corners (Godot space): " + string.Join(" ", corners.Select(c => V(ToGodot(c)))));
                }
            });
            // Godot's path to bay_centre (the zone's centre) goes round the west high ground's north end, through the open
            // container's lane: 30.3 m, 0.8 m longer than its own path to bay_south and the 4.5 m on across the open bay
            // (the zone's open centre, above), the mirror of nav_dump.json's spawn_b -> zone_center. Unity's takes that
            // way by the bay's south side, 2 m shorter than Godot's; it is the one path that differs.
            const string LONGER = "bay_centre", SIDE = "bay_south";
            double south = lengths[SIDE].godot + Vector3.Distance(targets[SIDE], targets[LONGER]);
            Assert.Greater(lengths[LONGER].godot - south, 0.5, "Godot's own way by " + SIDE + " is shorter");
            Assert.LessOrEqual(lengths[LONGER].unity, south, "Unity's " + LONGER + " takes the way by " + SIDE);
            CollectionAssert.AreEqual(new[] { LONGER }, shorter, "the paths shorter in Unity (on Godot's mesh)");
        }

        /// "Random navmesh points must all be reachable from spawn A": 60 points of Unity's mesh (a random triangle, a
        /// random point in it), the path to each ending within 0.8 m of it; and Godot's 60 (the golden's): the path to each
        /// one's closest point on Unity's mesh ends within the same 0.8 m of it, on the floor plan at its walking level.
        [Test]
        public void NavChecks_RandomPointsAreReachableFromSpawnA()
        {
            map.Nav.Bake(false);
            Vector3 start = Start();
            NavMeshTriangulation t = NavMesh.CalculateTriangulation();
            int triangles = t.indices.Length / 3;
            Assert.Greater(triangles, 0, "a mesh");
            var path = new NavMeshPath();
            var rnd = new System.Random(SEED);
            GodotChecks.All(() =>
            {
                int bad = 0;
                for (int i = 0; i < RANDOM_POINTS; i++)
                {
                    int k = rnd.Next(triangles) * 3;
                    Vector3 a = t.vertices[t.indices[k]], b = t.vertices[t.indices[k + 1]], c = t.vertices[t.indices[k + 2]];
                    float s = Mathf.Sqrt((float)rnd.NextDouble()), w = (float)rnd.NextDouble();
                    Vector3 rp = (1f - s) * a + s * (1f - w) * b + s * w * c;
                    Vector3[] corners = NavMesh.CalculatePath(start, rp, NavMesh.AllAreas, path) ? path.corners : new Vector3[0];
                    if (corners.Length == 0 || Vector3.Distance(corners[corners.Length - 1], rp) > RANDOM_REACH)
                    {
                        bad++;
                        Check(false, "unreachable random point " + V(ToGodot(rp)) + " (Godot space; " + (corners.Length == 0 ? "no path"
                            : path.status + ", the path ends at " + V(ToGodot(corners[corners.Length - 1]))) + ")");
                    }
                }
                TestContext.WriteLine("random points unreachable=" + bad + "/" + RANDOM_POINTS);
                Debug.Log("WolfArena: tour random points unreachable=" + bad + "/" + RANDOM_POINTS);
                Dictionary<string, object> g = Obj(Golden["random"]);
                Check(Num(g["unreachable_printed"]) == 0 && Num(g["unreachable"]) == 0, "Godot reaches all its random points");
                // Godot's own points: the path to each one's closest point on Unity's mesh ends within the test's 0.8 m
                // of it, measured on the floor plan at its walking level (the meshes float differently over the floor)
                int godotBad = 0;
                double farthest = 0.0;
                foreach (object o in Arr(g["points"]))
                {
                    Vector3 gp = ToUnity(Nums(Obj(o)["point"]));
                    string what = "Godot's random point " + V(ToGodot(gp)) + " (Godot space)";
                    bool onMesh = NavMesh.SamplePosition(gp, out NavMeshHit on, (float)LEVEL, NavMesh.AllAreas);
                    bool found = onMesh && NavMesh.CalculatePath(start, on.position, NavMesh.AllAreas, path);
                    Vector3[] corners = found ? path.corners : new Vector3[0];
                    Vector3 end = corners.Length > 0 ? corners[corners.Length - 1] : Vector3.positiveInfinity;
                    if (corners.Length == 0 || path.status != NavMeshPathStatus.PathComplete || Flat(end, gp) > RANDOM_REACH
                        || Math.Abs(end.y - gp.y) >= LEVEL)
                    {
                        godotBad++;
                        // (the path's status is the last query's unless this point's own path was found)
                        string why = !onMesh ? "no mesh within " + F(LEVEL) + " m"
                            : "Unity's closest mesh point " + V(ToGodot(on.position)) + "; " + (corners.Length == 0 ? "no path"
                                : path.status + ", the path ends at " + V(ToGodot(end)) + ", " + F(Flat(end, gp)) + " m from it on the floor plan");
                        Check(false, what + ": unreachable (" + why + ")");
                        continue;
                    }
                    farthest = Math.Max(farthest, Flat(end, gp));
                }
                string line = "Godot's random points unreachable on Unity's mesh=" + godotBad + "/" + Arr(g["points"]).Count
                    + " (the farthest path end " + F(farthest) + " m from its point, on the floor plan)";
                TestContext.WriteLine(line);
                Debug.Log("WolfArena: tour " + line);
            });
        }

        // ---------------------------------------------------------------- _nav_overlay

        /// "MAPNAV islands=1": the mesh's polygons joined by their shared edges (here the triangulation's triangles, by
        /// their vertex positions to the millimetre) are one island, as Godot's; each island's area is printed (Godot
        /// prints its own).
        [Test]
        public void NavOverlay_TheMeshIsOneIsland()
        {
            map.Nav.Bake(false);
            NavMeshTriangulation t = NavMesh.CalculateTriangulation();
            int n = t.indices.Length / 3;
            Assert.Greater(n, 0, "a mesh");
            var ids = new Dictionary<(long, long, long), int>();
            var vid = new int[t.vertices.Length];
            for (int i = 0; i < t.vertices.Length; i++)
            {
                Vector3 v = t.vertices[i];
                var key = ((long)Math.Round(v.x * 1000.0), (long)Math.Round(v.y * 1000.0), (long)Math.Round(v.z * 1000.0));
                if (!ids.TryGetValue(key, out int id))
                    ids[key] = id = ids.Count;
                vid[i] = id;
            }
            var parents = Enumerable.Range(0, n).ToArray();
            var owner = new Dictionary<(int, int), int>();
            for (int tri = 0; tri < n; tri++)
                for (int k = 0; k < 3; k++)
                {
                    int a = vid[t.indices[tri * 3 + k]], c = vid[t.indices[tri * 3 + (k + 1) % 3]];
                    var edge = (Math.Min(a, c), Math.Max(a, c));
                    if (owner.TryGetValue(edge, out int other))
                    {
                        int ra = Find(parents, tri), rb = Find(parents, other);
                        if (ra != rb)
                            parents[ra] = rb;
                    }
                    else
                        owner[edge] = tri;
                }
            var area = new Dictionary<int, double>();
            for (int tri = 0; tri < n; tri++)
            {
                int r = Find(parents, tri);
                Vector3 a = t.vertices[t.indices[tri * 3]], b = t.vertices[t.indices[tri * 3 + 1]], c = t.vertices[t.indices[tri * 3 + 2]];
                area[r] = (area.TryGetValue(r, out double sum) ? sum : 0.0) + 0.5 * Vector3.Cross(b - a, c - a).magnitude;
            }
            List<object> godot = Arr(Golden["islands"]);
            string line = "islands=" + area.Count + " triangles=" + n + " area=" + string.Join(", ", area.Values.OrderByDescending(x => x).Select(x => F(x) + " m2"))
                + "; Godot: islands=" + godot.Count + " area=" + string.Join(", ", godot.Select(o => F(Num(Obj(o)["area"])) + " m2"));
            TestContext.WriteLine(line);
            Debug.Log("WolfArena: tour " + line);
            Assert.AreEqual(1, godot.Count, "Godot's mesh is one island");
            Assert.AreEqual(godot.Count, area.Count, "one island, as Godot's: " + line);
        }

        static int Find(int[] parents, int i)
        {
            while (parents[i] != i)
            {
                parents[i] = parents[parents[i]];
                i = parents[i];
            }
            return i;
        }

        // ---------------------------------------------------------------- _dump_colliders

        /// "colliders=141 obstacles=62 cover_points=328": every box collider under the navigation region and Decor (the
        /// spawn barriers' two are there, off until the arena's PREP), the obstacles and the cover points.
        [Test]
        public void DumpColliders_TheCountsAreGodots()
        {
            Dictionary<string, object> want = Obj(Golden["colliders"]);
            var boxes = new List<BoxCollider>();
            foreach (string name in new[] { "Navigation", "Decor" })
            {
                Transform root = map.Root.transform.Find(name);
                Assert.IsNotNull(root, "the map's " + name);
                boxes.AddRange(root.GetComponentsInChildren<BoxCollider>(true));
            }
            GodotChecks.All(() =>
            {
                Check(boxes.Count == (int)Num(want["boxes"]), "box colliders: " + boxes.Count + ", Godot " + F(Num(want["boxes"])));
                int off = boxes.Count(b => !b.enabled);
                Check(off == (int)Num(want["disabled"]), "box colliders off: " + off + ", Godot " + F(Num(want["disabled"])));
                Check(map.Obstacles.Count == (int)Num(want["obstacles"]), "obstacles: " + map.Obstacles.Count + ", Godot " + F(Num(want["obstacles"])));
                Check(map.CoverPoints.Count == (int)Num(want["cover_points"]),
                    "cover points: " + map.CoverPoints.Count + ", Godot " + F(Num(want["cover_points"])));
                Check(boxes.Count == map.Colliders.Count && boxes.All(b => map.Colliders.Contains(b)), "MapBuilder.Colliders holds them all");
            });
        }
    }
}
