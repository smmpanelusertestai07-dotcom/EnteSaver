// World lane (lanes/world.txt STEP 1d): MapBuilder against Godot's own build of the map, Goldens/World/map_dump.json
// (Goldens/World/make_map_dump.gd, Godot 4.7.2 at the pin; its header says what each part holds), and against the
// engine-free collider table the movement uses (Core.Rules MapColliders): counts by kind, positions and sizes within
// 0.1 mm (the step asks 1 mm), colours within 1/255, the spawns exact; every batch mesh by Godot's per-surface
// fingerprint; the material library's values and the Unity materials made from them; the prop sets' configuration
// and placements (STEP 1e draws them); the lights; the barrier and quality switches; the colliders in the physics
// scene; and the two world shaders compile for the phone (GLES 3 and Vulkan, each program holding both stages).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Core.Rules.Map;
using WolfArena.Game.World;
using static WolfArena.Game.Tests.World.WorldJson;

namespace WolfArena.Game.Tests.World
{
    public class MapBuilderTests
    {
        /// Positions and sizes: 0.1 mm.
        const double MM = 1e-4;
        /// Unit vectors (basis columns, directions).
        const double AXIS = 1e-5;
        const double COLOUR = 1.0 / 255.0;

        static Dictionary<string, object> dump;
        GameObject parent;
        MapBuilder map;

        static Dictionary<string, object> Dump => dump ?? (dump = LoadObject("World", "map_dump.json"));

        static Dictionary<string, object> Counts => Obj(Dump["counts"]);

        [SetUp]
        public void SetUp()
        {
            parent = new GameObject("MapBuilderTests");
            map = new MapBuilder();
            map.Build(parent.transform);
        }

        [TearDown]
        public void TearDown()
        {
            map?.Dispose();
            if (parent != null)
                UnityEngine.Object.DestroyImmediate(parent);
        }

        // ---------------------------------------------------------------- helpers

        static string F(double v) => v.ToString("R", CultureInfo.InvariantCulture);

        static string V(Vector3 v) => "(" + F(v.x) + ", " + F(v.y) + ", " + F(v.z) + ")";

        static string D(double[] a) => "[" + string.Join(", ", a.Select(F)) + "]";

        /// A Godot-space vector of a Unity-space one (GodotSpace: z -> -z), written out so the test does not use the
        /// conversion it checks.
        static Vector3 ToGodot(Vector3 u) => new Vector3(u.x, u.y, -u.z);

        /// The columns of the Godot basis a Unity rotation stands for: S * R * S with S = diag(1, 1, -1).
        static Vector3[] GodotColumns(Quaternion r) =>
            new[] { ToGodot(r * Vector3.right), ToGodot(r * Vector3.up), -ToGodot(r * Vector3.forward) };

        static void Near(List<string> problems, string what, double want, double got, double tol)
        {
            if (!(Math.Abs(want - got) <= tol))
                problems.Add(what + ": Godot " + F(want) + ", Unity " + F(got));
        }

        static void Near(List<string> problems, string what, double[] want, Vector3 got, double tol)
        {
            if (want.Length != 3 || !(Math.Abs(want[0] - got.x) <= tol && Math.Abs(want[1] - got.y) <= tol
                && Math.Abs(want[2] - got.z) <= tol))
                problems.Add(what + ": Godot " + D(want) + ", Unity " + V(got));
        }

        static void NearColumns(List<string> problems, string what, double[] basis, Vector3[] columns, double tol)
        {
            for (int c = 0; c < 3; c++)
                Near(problems, what + " column " + "xyz"[c], new[] { basis[3 * c], basis[3 * c + 1], basis[3 * c + 2] },
                    columns[c], tol);
        }

        static void NearColour(List<string> problems, string what, double[] want, Color got)
        {
            if (want.Length != 4 || !(Math.Abs(want[0] - got.r) <= COLOUR && Math.Abs(want[1] - got.g) <= COLOUR
                && Math.Abs(want[2] - got.b) <= COLOUR && Math.Abs(want[3] - got.a) <= COLOUR))
                problems.Add(what + ": Godot " + D(want) + ", Unity " + got.ToString("F6"));
        }

        static void None(List<string> problems)
        {
            if (problems.Count > 0)
                Assert.Fail(problems.Count + " difference(s) from Godot:\n" + string.Join("\n", problems.Take(60)));
        }

        /// The Unity layer of a renderer on these Godot visual layers (Layers.cs: World 1, Roof 2, Actors 4 (FX), Walls 16).
        static int LayerOf(int godotLayers)
        {
            switch (godotLayers)
            {
                case 1: return Layers.World;
                case 2: return Layers.Roof;
                case 4: return Layers.Actors;
                case 16: return Layers.Walls;
            }
            throw new ArgumentOutOfRangeException(nameof(godotLayers), godotLayers, "no Unity layer");
        }

        Transform Find(string path)
        {
            Transform t = map.Root.transform.Find(path);
            Assert.IsNotNull(t, path + " is not in the map");
            return t;
        }

        // ---------------------------------------------------------------- the tree and the API

        [Test]
        public void Tree_IsGodots()
        {
            Assert.AreSame(parent.transform, map.Root.transform.parent, "the map's root goes under the parent");
            Assert.AreEqual("Map", map.Root.name);
            Assert.AreEqual(Layers.World, map.Root.layer);
            Assert.AreEqual(Vector3.zero, map.Root.transform.localPosition);
            Assert.AreEqual(Quaternion.identity, map.Root.transform.localRotation);
            var children = new List<string>();
            foreach (Transform t in map.Root.transform)
                children.Add(t.name);
            CollectionAssert.AreEqual(new[] { "Navigation", "Decor", "Sun", "Fill" }, children);
            Transform nav = Find("Navigation");
            Assert.AreEqual((int)Num(Counts["colliders_navigation"]), nav.childCount, "bodies under the navigation region");
            foreach (Transform body in nav)
            {
                Assert.AreEqual(1, body.GetComponents<Component>().Length - 1, body.name + ": one collider, nothing else");
                Assert.IsNotNull(body.GetComponent<BoxCollider>(), body.name);
                Assert.AreEqual(0, body.childCount, body.name);
            }
            Dictionary<string, object> byClass = Obj(Counts["by_class"]);
            Assert.AreEqual((int)Num(byClass["StaticBody3D"]), map.Root.GetComponentsInChildren<BoxCollider>(true).Length);
            Assert.AreEqual((int)Num(byClass["MeshInstance3D"]), map.Root.GetComponentsInChildren<MeshRenderer>(true).Length);
            Assert.AreEqual((int)Num(byClass["DirectionalLight3D"]), map.Root.GetComponentsInChildren<Light>(true).Length);
        }

        [Test]
        public void Api_IsGodots()
        {
            Dictionary<string, object> api = Obj(Dump["api"]);
            Assert.AreEqual(Str(api["map_name"]), map.MapName);
            // the spawns exact: Godot's numbers through GodotSpace
            foreach ((string key, Vector3 got) in new[] { ("spawn_a", map.SpawnA), ("spawn_b", map.SpawnB), ("zone_center", map.ZoneCenter) })
            {
                double[] g = Nums(api[key]);
                var want = new Vector3((float)g[0], (float)g[1], -(float)g[2]);
                Assert.IsTrue(want.x == got.x && want.y == got.y && want.z == got.z, key + ": " + V(want) + " wanted, " + V(got));
            }
            // The yaws, map_rect and the zone radius exact, in the dump and in the match server's copy
            // (map_colliders.json): both hold Godot's own values in full (map_builder.gd's -PI * 0.5 and PI * 0.5 are
            // doubles), and the phone's are those values made float (IMapBuilder's type), so the server and the phone
            // start a player with the same heading.
            Assert.AreEqual(-Math.PI * 0.5, Num(api["spawn_a_yaw"]), 0.0, "map_dump.json spawn_a_yaw: Godot's -PI * 0.5");
            Assert.AreEqual(Math.PI * 0.5, Num(api["spawn_b_yaw"]), 0.0, "map_dump.json spawn_b_yaw: Godot's PI * 0.5");
            Dictionary<string, object> server = Obj(LoadObject("World", "map_colliders.json")["api"]);
            var problems = new List<string>();
            foreach (Dictionary<string, object> file in new[] { api, server })
            {
                string at = file == api ? "map_dump.json " : "map_colliders.json ";
                if ((float)Num(file["spawn_a_yaw"]) != map.SpawnAYaw || (float)Num(file["spawn_b_yaw"]) != map.SpawnBYaw)
                    problems.Add(at + "yaws " + F(Num(file["spawn_a_yaw"])) + ", " + F(Num(file["spawn_b_yaw"])) + "; Unity "
                        + F(map.SpawnAYaw) + ", " + F(map.SpawnBYaw));
                double[] r = Nums(file["map_rect"]);
                Rect rect = map.MapRect;
                if (r.Length != 4 || (float)r[0] != rect.x || (float)r[1] != rect.y || (float)r[2] != rect.width
                    || (float)r[3] != rect.height)
                    problems.Add(at + "map_rect " + D(r) + "; Unity " + F(rect.x) + ", " + F(rect.y) + ", " + F(rect.width)
                        + ", " + F(rect.height));
                if ((float)Num(file["zone_start_radius"]) != map.ZoneStartRadius)
                    problems.Add(at + "zone_start_radius " + F(Num(file["zone_start_radius"])) + "; Unity "
                        + F(map.ZoneStartRadius));
            }
            None(problems);
            Assert.IsNotNull(map.Sun);
            Assert.AreEqual("Sun", map.Sun.name);
        }

        // ---------------------------------------------------------------- colliders

        [Test]
        public void Colliders_AreGodotsAndTheTables()
        {
            List<object> golden = Arr(Dump["colliders"]);
            IReadOnlyList<BoxCollider> got = map.Colliders;
            Assert.AreEqual(golden.Count, got.Count, "colliders");
            Assert.AreEqual((int)Num(Counts["colliders"]), got.Count);
            Assert.AreEqual(MapColliders.COUNT, got.Count, "MapColliders.COUNT");
            ReadOnlySpan<MapBox> table = MapColliders.Boxes;
            Transform nav = Find("Navigation");
            Transform decor = Find("Decor");
            var problems = new List<string>();
            int disabled = 0, underDecor = 0;
            for (int i = 0; i < got.Count; i++)
            {
                Dictionary<string, object> g = Obj(golden[i]);
                BoxCollider c = got[i];
                string what = "collider " + i.ToString(CultureInfo.InvariantCulture);
                string parentName = Str(g["parent"]);
                if (c.transform.parent != (parentName == "Navigation" ? nav : decor))
                    problems.Add(what + ": under " + c.transform.parent.name + ", Godot: " + parentName);
                if (parentName == "Decor")
                    underDecor++;
                if (c.gameObject.layer != Layers.World)
                    problems.Add(what + ": layer " + LayerMask.LayerToName(c.gameObject.layer) + ", not World");
                if (c.center != Vector3.zero || c.isTrigger || c.transform.localScale != Vector3.one)
                    problems.Add(what + ": centre, trigger or scale is not plain");
                bool off = Bool(g["disabled"]);
                if (off)
                    disabled++;
                if (c.enabled == off)
                    problems.Add(what + ": enabled " + c.enabled + ", Godot disabled " + off);
                Vector3 pos = ToGodot(c.transform.position);
                Vector3[] columns = GodotColumns(c.transform.rotation);
                Near(problems, what + " pos", Nums(g["pos"]), pos, MM);
                Near(problems, what + " size", Nums(g["size"]), c.size, MM);
                NearColumns(problems, what + " basis", Nums(g["basis"]), columns, AXIS);
                // the engine-free table the movement steps against says the same
                MapBox t = table[i];
                if (t.Index != i || t.Barrier != (parentName == "Decor"))
                    problems.Add(what + ": MapColliders index " + t.Index + ", barrier " + t.Barrier);
                Near(problems, what + " MapColliders centre", new[] { t.Cx, t.Cy, t.Cz }, pos, MM);
                Near(problems, what + " MapColliders size", new[] { 2.0 * t.Hx, 2.0 * t.Hy, 2.0 * t.Hz }, c.size, 2.0 * MM);
                NearColumns(problems, what + " MapColliders axes", new[] { t.Xx, t.Xy, t.Xz, t.Yx, t.Yy, t.Yz, t.Zx, t.Zy, t.Zz },
                    columns, AXIS);
                if (t.Solid(false) != c.enabled)
                    problems.Add(what + ": solid with the barriers off " + t.Solid(false) + ", Unity enabled " + c.enabled);
            }
            None(problems);
            Assert.AreEqual((int)Num(Counts["colliders_disabled"]), disabled);
            Assert.AreEqual((int)Num(Counts["colliders_decor"]), underDecor);
            Assert.AreEqual(MapColliders.BARRIER_COUNT, underDecor);
        }

        [Test]
        public void Colliders_StandInThePhysicsScene()
        {
            Physics.SyncTransforms();
            int world = 1 << Layers.World;
            // the floor under both spawns: its top is y = 0
            foreach (Vector3 spawn in new[] { map.SpawnA, map.SpawnB })
            {
                Assert.IsTrue(Physics.Raycast(spawn + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 5f, world,
                    QueryTriggerInteraction.Ignore), "no floor under " + V(spawn));
                Assert.AreEqual(0f, hit.point.y, 1e-4f, "floor height under " + V(spawn));
            }
            // spawn A's alcove mouth: the barrier (x = -20.9 +- 0.15) blocks only while it is on
            Vector3 from = map.SpawnA + Vector3.up;
            Assert.IsFalse(Physics.Raycast(from, Vector3.right, 3f, world, QueryTriggerInteraction.Ignore), "barriers off");
            map.SetBarriers(true);
            Physics.SyncTransforms();
            Assert.IsTrue(Physics.Raycast(from, Vector3.right, out RaycastHit wall, 3f, world, QueryTriggerInteraction.Ignore),
                "barriers on");
            Assert.AreEqual(-21.05f, wall.point.x, 1e-4f);
            CollectionAssert.Contains(map.BarrierBodies().ToList(), wall.collider);
            map.SetBarriers(false);
            Physics.SyncTransforms();
            Assert.IsFalse(Physics.Raycast(from, Vector3.right, 3f, world, QueryTriggerInteraction.Ignore), "barriers off again");
            // a crate stack on the open floor of the west half (crates at (-15.3, -0.6) and (-15.3, 0.6))
            Assert.IsTrue(Physics.Raycast(new Vector3(-15.3f, 5f, 0.6f), Vector3.down, out RaycastHit crate, 6f, world,
                QueryTriggerInteraction.Ignore));
            Assert.AreEqual(2.4f, crate.point.y, 1e-4f, "two crates high");
        }

        [Test]
        public void Barriers_SwitchAsGodots()
        {
            Dictionary<string, object> b = Obj(Dump["barriers"]);
            List<object> vis = Arr(b["vis"]);
            var visuals = vis.Select(v => Find(Str(v)).gameObject).ToList();
            IReadOnlyList<Collider> bodies = map.BarrierBodies();
            Assert.AreEqual(Arr(b["barrier_bodies"]).Count, bodies.Count);
            for (int k = 0; k < bodies.Count; k++)
            {
                Assert.AreSame(map.Colliders[map.Colliders.Count - bodies.Count + k], bodies[k], "the barriers are the last colliders");
                Assert.AreSame(Find("Decor"), bodies[k].transform.parent, "a barrier body is under Decor");
            }
            void Check(string state)
            {
                Dictionary<string, object> s = Obj(b[state]);
                List<object> visible = Arr(s["visible"]);
                List<object> off = Arr(s["disabled"]);
                for (int k = 0; k < visuals.Count; k++)
                    Assert.AreEqual(Bool(visible[k]), visuals[k].activeSelf, state + ": " + visuals[k].name + " visible");
                for (int k = 0; k < bodies.Count; k++)
                    Assert.AreEqual(!Bool(off[k]), bodies[k].enabled, state + ": barrier body " + k + " enabled");
            }
            Check("after_build");
            map.SetBarriers(true);
            Check("on");
            map.SetBarriers(false);
            Check("off");
        }

        // ---------------------------------------------------------------- AI helpers

        [Test]
        public void Obstacles_AreGodots()
        {
            List<object> golden = Arr(Dump["obstacles"]);
            Assert.AreEqual(golden.Count, map.Obstacles.Count);
            Assert.AreEqual((int)Num(Counts["obstacles"]), map.Obstacles.Count);
            var problems = new List<string>();
            for (int i = 0; i < golden.Count; i++)
            {
                double[] r = Nums(golden[i]);
                Rect o = map.Obstacles[i];
                string what = "obstacle " + i.ToString(CultureInfo.InvariantCulture);
                Near(problems, what + " x", r[0], o.x, MM);
                Near(problems, what + " z", r[1], o.y, MM);
                Near(problems, what + " width", r[2], o.width, MM);
                Near(problems, what + " depth", r[3], o.height, MM);
            }
            None(problems);
        }

        [Test]
        public void CoverPoints_AreGodots()
        {
            List<object> golden = Arr(Dump["cover_points"]);
            Assert.AreEqual(golden.Count, map.CoverPoints.Count);
            Assert.AreEqual((int)Num(Counts["cover_points"]), map.CoverPoints.Count);
            var problems = new List<string>();
            for (int i = 0; i < golden.Count; i++)
            {
                // CoverPoints are Unity positions
                Near(problems, "cover point " + i.ToString(CultureInfo.InvariantCulture), Nums(golden[i]),
                    ToGodot(map.CoverPoints[i]), MM);
            }
            None(problems);
        }

        // ---------------------------------------------------------------- batches

        [Test]
        public void Batches_AreGodots()
        {
            List<object> golden = Arr(Dump["batches"]);
            Assert.AreEqual((int)Num(Counts["batches"]), golden.Count);
            Assert.AreEqual(golden.Count, map.Batches.Count);
            MeshRenderer[] renderers = Find("Decor").GetComponentsInChildren<MeshRenderer>(true);
            Assert.AreEqual(golden.Count, renderers.Length, "one renderer per batch");
            var problems = new List<string>();
            for (int i = 0; i < golden.Count; i++)
            {
                Dictionary<string, object> g = Obj(golden[i]);
                string batch = Str(g["batch"]);
                MeshRenderer mr = renderers[i];
                if (!map.Batches.TryGetValue(batch, out MeshRenderer byName) || byName != mr)
                    problems.Add("batch " + batch + ": not the " + i + ". renderer under Decor (" + mr.name + ")");
                if (Str(g["node"]) != "Decor/" + mr.name)
                    problems.Add("batch " + batch + ": node " + mr.name + ", Godot " + Str(g["node"]));
                int layer = LayerOf((int)Num(g["layers"]));
                if (mr.gameObject.layer != layer)
                    problems.Add("batch " + batch + ": layer " + LayerMask.LayerToName(mr.gameObject.layer) + ", wanted "
                        + LayerMask.LayerToName(layer));
                var shadow = (int)Num(g["cast_shadow"]) == 1 ? ShadowCastingMode.On : ShadowCastingMode.Off;
                if (mr.shadowCastingMode != shadow)
                    problems.Add("batch " + batch + ": shadows " + mr.shadowCastingMode + ", wanted " + shadow);
                if (mr.gameObject.activeSelf != Bool(g["visible"]))
                    problems.Add("batch " + batch + ": visible " + mr.gameObject.activeSelf);
                string[] mats = Arr(g["mats"]).Select(Str).ToArray();
                string[] have = mr.sharedMaterials.Select(m => m == null ? "(none)" : m.name).ToArray();
                if (!mats.SequenceEqual(have))
                    problems.Add("batch " + batch + ": materials " + string.Join(",", have) + ", Godot " + string.Join(",", mats));
                Mesh mesh = mr.GetComponent<MeshFilter>().sharedMesh;
                if (mesh == null || mesh.subMeshCount != mats.Length)
                    problems.Add("batch " + batch + ": " + (mesh == null ? 0 : mesh.subMeshCount) + " submeshes");
                if (mr.transform.localPosition != Vector3.zero || mr.transform.localRotation != Quaternion.identity)
                    problems.Add("batch " + batch + ": not at the origin");
            }
            None(problems);
        }

        /// Godot's per-surface fingerprint (make_map_dump.gd _surface_stats) of every batch surface, from the Unity
        /// meshes read back into Godot space: vertex, index and triangle counts, the AABB, the triangle area and the
        /// sums of the positions, the squared positions, the normals, the UVs and the colours. Godot stores normals
        /// octahedral (about 3e-5 per component) and colours as 8 bits (truncated), the tolerances say so.
        [Test]
        public void BatchSurfaces_AreGodots()
        {
            List<object> golden = Arr(Dump["batch_surfaces"]);
            Assert.AreEqual((int)Num(Counts["batch_surfaces"]), golden.Count);
            var problems = new List<string>();
            long verts = 0, tris = 0, surfaces = 0;
            foreach (MeshRenderer mr in map.Batches.Values)
                surfaces += mr.GetComponent<MeshFilter>().sharedMesh.subMeshCount;
            Assert.AreEqual(golden.Count, surfaces, "surfaces");
            foreach (object o in golden)
            {
                Dictionary<string, object> g = Obj(o);
                string batch = Str(g["batch"]);
                int si = (int)Num(g["surface"]);
                string what = batch + "/" + si.ToString(CultureInfo.InvariantCulture) + " (" + Str(g["mat"]) + ")";
                MeshRenderer mr = map.Batches[batch];
                if (mr.sharedMaterials[si].name != Str(g["mat"]))
                    problems.Add(what + ": material " + mr.sharedMaterials[si].name);
                Mesh mesh = mr.GetComponent<MeshFilter>().sharedMesh;
                SubMeshDescriptor sm = mesh.GetSubMesh(si);
                int[] t = mesh.GetTriangles(si);
                Vector3[] pos = mesh.vertices;
                Vector3[] nrm = mesh.normals;
                Vector2[] uv = mesh.uv;
                Color[] col = mesh.colors;
                int n = sm.vertexCount, first = sm.firstVertex;
                verts += n;
                tris += t.Length / 3;
                if (n != (int)Num(g["verts"]))
                    problems.Add(what + ": " + n + " vertices, Godot " + Num(g["verts"]));
                int indices = (int)Num(g["indices"]);
                if (indices == 0)
                {
                    // a non-indexed Godot surface: every corner its own vertex, in order
                    bool inOrder = t.Length == n;
                    for (int k = 0; inOrder && k < t.Length; k++)
                        inOrder = t[k] == first + k;
                    if (!inOrder)
                        problems.Add(what + ": not one vertex per corner in order");
                }
                else if (t.Length != indices)
                {
                    problems.Add(what + ": " + t.Length + " indices, Godot " + indices);
                }
                if (t.Length / 3 != (int)Num(g["tris"]))
                    problems.Add(what + ": " + t.Length / 3 + " triangles, Godot " + Num(g["tris"]));
                double area = 0.0;
                for (int k = 0; k + 2 < t.Length; k += 3)
                {
                    Vector3 a = ToGodot(pos[t[k]]), b = ToGodot(pos[t[k + 1]]), c = ToGodot(pos[t[k + 2]]);
                    double ux = (double)b.x - a.x, uy = (double)b.y - a.y, uz = (double)b.z - a.z;
                    double vx = (double)c.x - a.x, vy = (double)c.y - a.y, vz = (double)c.z - a.z;
                    double cx = uy * vz - uz * vy, cy = uz * vx - ux * vz, cz = ux * vy - uy * vx;
                    area += 0.5 * Math.Sqrt(cx * cx + cy * cy + cz * cz);
                }
                Near(problems, what + " area", Num(g["area"]), area, 1e-5 * Math.Abs(area) + 1e-5);
                var mn = new Vector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
                var mx = new Vector3(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);
                double[] s = new double[3], q = new double[3], sa = new double[3], sn = new double[3];
                double[] su = new double[2], sua = new double[2], sc = new double[4];
                bool frontFacing = true;
                for (int k = first; k < first + n; k++)
                {
                    Vector3 p = ToGodot(pos[k]);
                    mn = Vector3.Min(mn, p);
                    mx = Vector3.Max(mx, p);
                    Vector3 nn = ToGodot(nrm[k]);
                    for (int c = 0; c < 3; c++)
                    {
                        s[c] += p[c];
                        q[c] += (double)p[c] * p[c];
                        sa[c] += Math.Abs(p[c]);
                        sn[c] += nn[c];
                    }
                    // Godot's UV: V runs down the image
                    double gu = uv[k].x, gv = 1.0 - (double)uv[k].y;
                    su[0] += gu;
                    su[1] += gv;
                    sua[0] += Math.Abs(gu);
                    sua[1] += Math.Abs(gv);
                    if (col.Length > 0)
                    {
                        // Godot keeps a vertex colour in 8 bits per channel (truncated)
                        Color cc = col[k];
                        sc[0] += Math.Floor(Math.Min(1.0, Math.Max(0.0, cc.r)) * 255.0) / 255.0;
                        sc[1] += Math.Floor(Math.Min(1.0, Math.Max(0.0, cc.g)) * 255.0) / 255.0;
                        sc[2] += Math.Floor(Math.Min(1.0, Math.Max(0.0, cc.b)) * 255.0) / 255.0;
                        sc[3] += Math.Floor(Math.Min(1.0, Math.Max(0.0, cc.a)) * 255.0) / 255.0;
                    }
                }
                // every triangle's front face (clockwise, as both engines take it) is on its normal's side
                for (int k = 0; frontFacing && k + 2 < t.Length; k += 3)
                {
                    Vector3 a = pos[t[k]], b = pos[t[k + 1]], c = pos[t[k + 2]];
                    Vector3 face = Vector3.Cross(b - a, c - a);
                    Vector3 vn = nrm[t[k]] + nrm[t[k + 1]] + nrm[t[k + 2]];
                    // Unity's front face is clockwise seen from the front: (b - a) x (c - a) points out of it
                    frontFacing = face.sqrMagnitude < 1e-12f || Vector3.Dot(face, vn) > 0f;
                }
                if (!frontFacing)
                    problems.Add(what + ": a triangle faces away from its normal");
                double[] box = Nums(g["aabb"]);
                Near(problems, what + " aabb position", new[] { box[0], box[1], box[2] }, mn, MM);
                Near(problems, what + " aabb size", new[] { box[3], box[4], box[5] }, mx - mn, MM);
                double[] wantPos = Nums(g["sum_pos"]), wantPos2 = Nums(g["sum_pos2"]), wantNrm = Nums(g["sum_nrm"]);
                for (int c = 0; c < 3; c++)
                {
                    string axis = " " + "xyz"[c];
                    Near(problems, what + " sum_pos" + axis, wantPos[c], s[c], 1e-6 * sa[c] + 1e-4);
                    Near(problems, what + " sum_pos2" + axis, wantPos2[c], q[c], 2e-6 * q[c] + 1e-4);
                    Near(problems, what + " sum_nrm" + axis, wantNrm[c], sn[c], 4e-5 * n + 1e-4);
                }
                double[] wantUv = Nums(g["sum_uv"]);
                for (int c = 0; c < 2; c++)
                    Near(problems, what + " sum_uv " + "uv"[c], wantUv[c], su[c], 1e-6 * sua[c] + 1e-4);
                if (g.TryGetValue("sum_col", out object wantCol))
                {
                    if (col.Length == 0)
                    {
                        problems.Add(what + ": no vertex colours");
                    }
                    else
                    {
                        double[] wc = Nums(wantCol);
                        for (int c = 0; c < 4; c++)
                            Near(problems, what + " sum_col " + "rgba"[c], wc[c], sc[c], 5e-4);
                    }
                }
            }
            None(problems);
            Assert.AreEqual((long)Num(Counts["batch_vertices"]), verts, "batch vertices");
            Assert.AreEqual((long)Num(Counts["batch_triangles"]), tris, "batch triangles");
        }

        // ---------------------------------------------------------------- materials

        [Test]
        public void MaterialLibrary_IsGodots()
        {
            Dictionary<string, object> golden = Obj(Dump["materials"]);
            Assert.AreEqual((int)Num(Counts["materials"]), golden.Count);
            var problems = new List<string>();
            foreach (string key in Keys(Dump["materials"]))
            {
                Dictionary<string, object> g = Obj(golden[key]);
                if (!MapMaterials.Defs.TryGetValue(key, out MapMaterialDef d))
                {
                    problems.Add(key + ": not in MapMaterials.Defs");
                    continue;
                }
                string cls = Str(g["class"]);
                if (d.Class != cls)
                    problems.Add(key + ": class " + d.Class + ", Godot " + cls);
                if (cls == "ShaderMaterial")
                {
                    if (d.Shader != Str(g["shader"]))
                        problems.Add(key + ": shader " + d.Shader + ", Godot " + Str(g["shader"]));
                    Dictionary<string, object> p = Obj(g["params"]);
                    if (d.Shader != "container")
                    {
                        if (p.Count != 0)
                            problems.Add(key + ": Godot has parameters");
                        continue;
                    }
                    if (d.ContainerTexture != Str(p["albedo_tex"]))
                        problems.Add(key + ": albedo_tex " + d.ContainerTexture);
                    NearColour(problems, key + " tint", Nums(p["tint"]), d.Tint);
                    double[] us = Nums(p["uv_scale"]), uo = Nums(p["uv_offset"]);
                    Near(problems, key + " uv_scale x", us[0], d.UvScale.x, 1e-6);
                    Near(problems, key + " uv_scale y", us[1], d.UvScale.y, 1e-6);
                    Near(problems, key + " uv_offset x", uo[0], d.UvOffset.x, 1e-6);
                    Near(problems, key + " uv_offset y", uo[1], d.UvOffset.y, 1e-6);
                    if (d.InstanceColors != Bool(p["instance_colors"]) || d.OpenInside != Bool(p["open_inside"]))
                        problems.Add(key + ": instance_colors / open_inside");
                    Near(problems, key + " roughness_value", Num(p["roughness_value"]), d.Roughness, 1e-6);
                    Near(problems, key + " metallic_value", Num(p["metallic_value"]), d.Metallic, 1e-6);
                    Near(problems, key + " specular_value", Num(p["specular_value"]), d.Specular, 1e-6);
                    Near(problems, key + " rib", Num(p["rib"]), d.Rib, 1e-6);
                    continue;
                }
                NearColour(problems, key + " albedo_color", Nums(g["albedo_color"]), d.Albedo);
                if (!Equals(g["albedo_texture"], d.AlbedoTexture))
                    problems.Add(key + ": albedo_texture " + d.AlbedoTexture + ", Godot " + g["albedo_texture"]);
                Near(problems, key + " roughness", Num(g["roughness"]), d.Roughness, 1e-6);
                Near(problems, key + " metallic", Num(g["metallic"]), d.Metallic, 1e-6);
                Near(problems, key + " metallic_specular", Num(g["metallic_specular"]), d.Specular, 1e-6);
                if (Bool(g["normal_enabled"]) != (d.NormalTexture != null) || !Equals(g["normal_texture"], d.NormalTexture))
                    problems.Add(key + ": normal map " + d.NormalTexture + ", Godot " + g["normal_texture"]);
                Near(problems, key + " normal_scale", Num(g["normal_scale"]), d.NormalScale, 1e-6);
                if (Bool(g["emission_enabled"]) != d.EmissionEnabled)
                    problems.Add(key + ": emission_enabled " + d.EmissionEnabled);
                NearColour(problems, key + " emission", Nums(g["emission"]), new Color(d.Emission.r, d.Emission.g, d.Emission.b, 1f));
                Near(problems, key + " emission_energy_multiplier", Num(g["emission_energy_multiplier"]), d.EmissionEnergy, 1e-6);
                Near(problems, key + " uv1_scale", Nums(g["uv1_scale"]), d.Uv1Scale, 1e-6);
                Near(problems, key + " uv1_offset", Nums(g["uv1_offset"]), d.Uv1Offset, 1e-6);
                Near(problems, key + " alpha_scissor_threshold", Num(g["alpha_scissor_threshold"]), d.AlphaScissor, 1e-6);
                var ints = new (string name, int got)[]
                {
                    ("transparency", d.Transparency), ("shading_mode", d.ShadingMode), ("cull_mode", d.CullMode),
                    ("depth_draw_mode", d.DepthDrawMode), ("texture_filter", d.TextureFilter),
                };
                foreach ((string name, int value) in ints)
                    if ((int)Num(g[name]) != value)
                        problems.Add(key + ": " + name + " " + value + ", Godot " + Num(g[name]));
                var flags = new (string name, bool got)[]
                {
                    ("vertex_color_use_as_albedo", d.VertexColorAsAlbedo), ("vertex_color_is_srgb", d.VertexColorIsSrgb),
                    ("disable_receive_shadows", d.DisableReceiveShadows),
                };
                foreach ((string name, bool value) in flags)
                    if (Bool(g[name]) != value)
                        problems.Add(key + ": " + name + " " + value);
            }
            None(problems);
        }

        /// The Unity materials of the batches: the world shaders with the library's values (and every texture there).
        [Test]
        public void BatchMaterials_HoldTheLibrarysValues()
        {
            var problems = new List<string>();
            int count = 0;
            foreach (MeshRenderer mr in map.Batches.Values)
            {
                bool sunLit = mr.gameObject.layer != Layers.Walls;
                foreach (Material m in mr.sharedMaterials)
                {
                    count++;
                    MapMaterialDef d = MapMaterials.Defs[m.name];
                    string what = mr.name + "/" + m.name;
                    if (d.Class == "ShaderMaterial")
                    {
                        if (m.shader.name != "WolfArena/World Barrier")
                            problems.Add(what + ": shader " + m.shader.name);
                        else if (m.GetFloat("_Strip") != (d.Shader == "barrier_floor" ? 1f : 0f))
                            problems.Add(what + ": _Strip " + m.GetFloat("_Strip"));
                        continue;
                    }
                    if (m.shader.name != "WolfArena/World Map")
                    {
                        problems.Add(what + ": shader " + m.shader.name);
                        continue;
                    }
                    Color c = m.GetColor("_BaseColor");
                    NearColour(problems, what + " _BaseColor", new double[] { d.Albedo.r, d.Albedo.g, d.Albedo.b, d.Albedo.a }, c);
                    Texture albedo = m.GetTexture("_BaseMap");
                    if ((albedo == null ? null : albedo.name) != d.AlbedoTexture)
                        problems.Add(what + ": albedo texture " + (albedo == null ? "none" : albedo.name) + ", wanted " + d.AlbedoTexture);
                    Vector2 scale = m.GetTextureScale("_BaseMap"), offset = m.GetTextureOffset("_BaseMap");
                    if (scale != new Vector2(d.Uv1Scale.x, d.Uv1Scale.y)
                        || offset != new Vector2(d.Uv1Offset.x, 1f - d.Uv1Offset.y - d.Uv1Scale.y))
                        problems.Add(what + ": UV scale " + scale + " offset " + offset);
                    Texture normal = m.GetTexture("_BumpMap");
                    if ((normal == null ? null : normal.name) != d.NormalTexture)
                        problems.Add(what + ": normal map " + (normal == null ? "none" : normal.name) + ", wanted " + d.NormalTexture);
                    var floats = new (string name, float want)[]
                    {
                        ("_BumpScale", d.NormalTexture != null ? d.NormalScale : 0f), ("_Roughness", d.Roughness),
                        ("_Metallic", d.Metallic), ("_Specular", d.Specular), ("_UseVertexColor", d.VertexColorAsAlbedo ? 1f : 0f),
                        ("_VertexColorSrgb", d.VertexColorIsSrgb ? 1f : 0f), ("_Unshaded", d.ShadingMode == 0 ? 1f : 0f),
                        ("_ReceiveShadows", d.DisableReceiveShadows ? 0f : 1f), ("_SunLit", sunLit ? 1f : 0f),
                        ("_AlphaClip", d.Transparency == 2 ? 1f : 0f), ("_Cutoff", d.AlphaScissor),
                        ("_Cull", d.CullMode == 2 ? (float)CullMode.Off : d.CullMode == 1 ? (float)CullMode.Front : (float)CullMode.Back),
                        ("_SrcBlend", d.Transparency == 1 ? (float)BlendMode.SrcAlpha : (float)BlendMode.One),
                        ("_DstBlend", d.Transparency == 1 ? (float)BlendMode.OneMinusSrcAlpha : (float)BlendMode.Zero),
                        ("_ZWrite", d.DepthDrawMode == 1 || (d.DepthDrawMode == 0 && d.Transparency != 1) ? 1f : 0f),
                    };
                    foreach ((string name, float want) in floats)
                        if (m.GetFloat(name) != want)
                            problems.Add(what + ": " + name + " " + F(m.GetFloat(name)) + ", wanted " + F(want));
                    Color e = d.EmissionEnabled ? d.Emission.linear * d.EmissionEnergy : Color.black;
                    Vector4 ge = m.GetVector("_Emission");
                    if (Mathf.Abs(ge.x - e.r) > 1e-6f || Mathf.Abs(ge.y - e.g) > 1e-6f || Mathf.Abs(ge.z - e.b) > 1e-6f)
                        problems.Add(what + ": _Emission " + ge);
                    int queue = d.Transparency == 1 ? (int)RenderQueue.Transparent
                        : d.Transparency == 2 ? (int)RenderQueue.AlphaTest : (int)RenderQueue.Geometry;
                    if (m.renderQueue != queue)
                        problems.Add(what + ": render queue " + m.renderQueue + ", wanted " + queue);
                    if (m.GetShaderPassEnabled("ShadowCaster") == (d.Transparency == 1))
                        problems.Add(what + ": shadow caster pass " + m.GetShaderPassEnabled("ShadowCaster"));
                }
            }
            None(problems);
            Assert.AreEqual((int)Num(Counts["batch_surfaces"]), count, "one material per batch surface");
        }

        /// Both world shaders are in Resources (so they ship) and compile for the phone's graphics APIs, every pass,
        /// with the graphics levels' keywords; uwrun's Editor runs without a GPU (-nographics), so nothing else compiles
        /// them for GLES 3 or Vulkan before a phone would draw the map magenta. On both APIs Unity compiles a pass's
        /// vertex and fragment programs together and the vertex-stage compile returns both (GLES 3: one GLSL text with
        /// an "#ifdef VERTEX" and an "#ifdef FRAGMENT" part; Vulkan: one blob with two SMOL-V modules, the two stages'
        /// SPIR-V); the fragment-stage compile returns no code. So the vertex-stage compile is the one that checks the
        /// fragment code (lighting, normal maps, alpha clip, fog: an error planted in WorldBarrier's Frag fails it on
        /// both APIs), and every program it returns must hold both stages: a Unity that compiled them apart would fail
        /// here rather than leave the fragment code unchecked.
        [Test]
        public void WorldShaders_CompileForThePhone()
        {
            string[][] keywordSets =
            {
                Array.Empty<string>(),
                new[] { "_MAIN_LIGHT_SHADOWS_CASCADE", "_SHADOWS_SOFT_MEDIUM", "_ADDITIONAL_LIGHTS", "FOG_LINEAR" },
                new[] { "_MAIN_LIGHT_SHADOWS", "_SHADOWS_SOFT", "_CASTING_PUNCTUAL_LIGHT_SHADOW", "FOG_EXP2" },
            };
            var problems = new List<string>();
            int compiled = 0;
            foreach (string name in new[] { MapMaterials.MapShader, MapMaterials.BarrierShader })
            {
                Shader shader = MapMaterials.LoadShader(name);
                if (ShaderUtil.ShaderHasError(shader))
                    problems.Add(name + ": " + string.Join("; ", ShaderUtil.GetShaderMessages(shader).Select(m => m.message)));
                ShaderData data = ShaderUtil.GetShaderData(shader);
                for (int si = 0; si < data.SubshaderCount; si++)
                {
                    ShaderData.Subshader sub = data.GetSubshader(si);
                    for (int pi = 0; pi < sub.PassCount; pi++)
                    {
                        ShaderData.Pass pass = sub.GetPass(pi);
                        foreach (ShaderCompilerPlatform platform in new[] { ShaderCompilerPlatform.GLES3x, ShaderCompilerPlatform.Vulkan })
                            foreach (string[] keywords in keywordSets)
                            {
                                ShaderData.VariantCompileInfo info = pass.CompileVariant(ShaderType.Vertex, keywords, platform, BuildTarget.Android);
                                compiled++;
                                string what = name + " pass " + pass.Name + " " + platform + " [" + string.Join(" ", keywords) + "]";
                                if (!info.Success)
                                    problems.Add(what + ": does not compile");
                                foreach (ShaderMessage m in info.Messages)
                                    if (m.severity == ShaderCompilerMessageSeverity.Error)
                                        problems.Add(what + ": " + m.message + " " + m.messageDetails + " (" + m.file + ":" + m.line + ")");
                                if (info.ShaderData == null || info.ShaderData.Length == 0)
                                    problems.Add(what + ": no code");
                                else if (!HoldsBothStages(platform, info.ShaderData))
                                    problems.Add(what + ": the program does not hold both stages (GLES 3: \"#ifdef VERTEX\" and "
                                        + "\"#ifdef FRAGMENT\"; Vulkan: two SMOL-V modules); compile the fragment stage too");
                            }
                    }
                }
            }
            None(problems);
            Assert.AreEqual(3 * 2 * 3 + 1 * 2 * 3, compiled, "variants compiled (World Map: 3 passes, World Barrier: 1)");
        }

        /// Whether a vertex-stage program holds the fragment stage as well (WorldShaders_CompileForThePhone says why):
        /// GLES 3's GLSL text has both parts; Vulkan's blob has two SMOL-V modules, each starting with SMOL-V's magic
        /// ("SMOL" as a little-endian uint32: the bytes "LOMS").
        static bool HoldsBothStages(ShaderCompilerPlatform platform, byte[] code)
        {
            string text = Encoding.ASCII.GetString(code);
            if (platform == ShaderCompilerPlatform.GLES3x)
                return text.Contains("#ifdef VERTEX") && text.Contains("#ifdef FRAGMENT");
            int modules = 0;
            for (int at = text.IndexOf("LOMS", StringComparison.Ordinal); at >= 0; at = text.IndexOf("LOMS", at + 4, StringComparison.Ordinal))
                modules++;
            return modules == 2;
        }

        // ---------------------------------------------------------------- prop sets (drawn in STEP 1e)

        [Test]
        public void PropSets_AreGodots()
        {
            List<object> golden = Arr(Dump["sets"]);
            IReadOnlyList<MapKit.PropSet> sets = map.Kit.Sets;
            Assert.AreEqual(golden.Count, sets.Count, "sets");
            var problems = new List<string>();
            Dictionary<string, object> placements = Obj(Counts["set_instances"]);
            for (int i = 0; i < golden.Count; i++)
            {
                Dictionary<string, object> g = Obj(golden[i]);
                MapKit.PropSet s = sets[i];
                string what = "set " + Str(g["set"]);
                if (s.Name != Str(g["set"]) || s.File != Str(g["file"]))
                    problems.Add(what + ": " + s.Name + " from " + s.File + ", Godot from " + Str(g["file"]));
                if (s.Shadow != (int)Num(g["shadow"]) || s.Layers != (int)Num(g["layers"]) || s.ColorsOn != Bool(g["colors_on"]))
                    problems.Add(what + ": shadow " + s.Shadow + ", layers " + s.Layers + ", colours " + s.ColorsOn);
                IReadOnlyList<string> keys = Keys(g["overrides"]);
                Dictionary<string, object> ov = Obj(g["overrides"]);
                if (keys.Count != s.Overrides.Length)
                    problems.Add(what + ": " + s.Overrides.Length + " overrides, Godot " + keys.Count);
                for (int k = 0; k < Math.Min(keys.Count, s.Overrides.Length); k++)
                    if (s.Overrides[k].Key != keys[k] || s.Overrides[k].Value != Str(ov[keys[k]]))
                        problems.Add(what + ": override " + k + " " + s.Overrides[k].Key + " -> " + s.Overrides[k].Value);
                if (s.Xforms.Count != (int)Num(g["placements"]) || s.Xforms.Count != (int)Num(placements[s.Name]))
                    problems.Add(what + ": " + s.Xforms.Count + " placements, Godot " + Num(g["placements"]));
                List<object> fallback = Arr(g["fallback"]);
                if (fallback.Count != s.Fallback.Length)
                {
                    problems.Add(what + ": " + s.Fallback.Length + " fallback parts, Godot " + fallback.Count);
                    continue;
                }
                for (int k = 0; k < fallback.Count; k++)
                {
                    List<object> f = Arr(fallback[k]);
                    MapKit.FallbackPart p = s.Fallback[k];
                    string part = what + " fallback " + k;
                    if (p.Mat != Str(f[0]))
                        problems.Add(part + ": material " + p.Mat + ", Godot " + Str(f[0]));
                    if (f[1] is string kind && kind == "cyl")
                    {
                        if (p.Kind != MapKit.FallbackKind.Cylinder || p.Axis != Str(f[5]))
                            problems.Add(part + ": not a cylinder along " + Str(f[5]));
                        Near(problems, part + " radius", Num(f[2]), p.Radius, 1e-6);
                        Near(problems, part + " length", Num(f[3]), p.Length, 1e-6);
                        Near(problems, part + " centre", Nums(f[4]), p.Centre, 1e-6);
                    }
                    else if (f[1] is string kind2 && kind2 == "sph")
                    {
                        if (p.Kind != MapKit.FallbackKind.Sphere)
                            problems.Add(part + ": not a sphere");
                        Near(problems, part + " radius", Num(f[2]), p.Radius, 1e-6);
                        Near(problems, part + " centre", Nums(f[3]), p.Centre, 1e-6);
                        Near(problems, part + " scale", Nums(f[4]), p.Scale, 1e-6);
                    }
                    else
                    {
                        if (p.Kind != MapKit.FallbackKind.Box)
                            problems.Add(part + ": not a box");
                        Near(problems, part + " size", Nums(f[1]), p.Size, 1e-6);
                        Near(problems, part + " centre", Nums(f[2]), p.Centre, 1e-6);
                    }
                }
            }
            // every placement: the transform and the colour
            List<object> instances = Arr(Dump["set_instances"]);
            Assert.AreEqual((int)Num(Counts["set_instances_total"]), instances.Count);
            Assert.AreEqual(instances.Count, sets.Sum(s => s.Xforms.Count), "placements");
            foreach (object o in instances)
            {
                Dictionary<string, object> g = Obj(o);
                MapKit.PropSet s = map.Kit.FindSet(Str(g["set"]));
                int i = (int)Num(g["i"]);
                string what = Str(g["set"]) + " " + i.ToString(CultureInfo.InvariantCulture);
                GodotXform xf = s.Xforms[i];
                Near(problems, what + " pos", Nums(g["pos"]), xf.Origin, MM);
                NearColumns(problems, what + " basis", Nums(g["basis"]), new[] { xf.Basis.X, xf.Basis.Y, xf.Basis.Z }, AXIS);
                NearColour(problems, what + " colour", Nums(g["color"]), s.Colors[i]);
            }
            None(problems);
        }

        // ---------------------------------------------------------------- lights and quality

        [Test]
        public void Lights_AreGodots()
        {
            var problems = new List<string>();
            foreach (object o in Arr(Dump["lights"]))
            {
                Dictionary<string, object> g = Obj(o);
                string node = Str(g["node"]);
                Light light = Find(node).GetComponent<Light>();
                Assert.IsNotNull(light, node);
                Assert.AreEqual(LightType.Directional, light.type, node);
                // a directional light shines along its forward: Godot's -Z
                Near(problems, node + " direction", Nums(g["direction"]), ToGodot(light.transform.forward), AXIS);
                NearColumns(problems, node + " basis", Nums(g["basis"]), GodotColumns(light.transform.rotation), AXIS);
                NearColour(problems, node + " colour", Nums(g["light_color"]), light.color);
                Near(problems, node + " energy", Num(g["light_energy"]), light.intensity, 1e-6);
                if (Bool(g["shadow_enabled"]) != (light.shadows != LightShadows.None))
                    problems.Add(node + ": shadows " + light.shadows);
                // the cull mask leaves the walls out (LAYER_WALLS 16) and nothing else of the map's layers
                int mask = (int)Num(g["light_cull_mask"]);
                foreach (int godot in new[] { 1, 2, 4, 16 })
                    if (((mask & godot) != 0) != ((light.cullingMask & (1 << LayerOf(godot))) != 0))
                        problems.Add(node + ": culling mask " + light.cullingMask + " for Godot layer " + godot);
            }
            None(problems);
            Assert.AreSame(map.Sun, Find("Sun").GetComponent<Light>());
            Assert.AreSame(map.Fill, Find("Fill").GetComponent<Light>());
        }

        [Test]
        public void Quality_HidesTheMinorDecorationOnLow()
        {
            Dictionary<string, object> golden = Obj(Dump["quality"]);
            for (int level = 0; level <= 3; level++)
            {
                map.ApplyQuality(level);
                Dictionary<string, object> q = Obj(golden[level.ToString(CultureInfo.InvariantCulture)]);
                Dictionary<string, object> minor = Obj(q["minor_visible"]);
                foreach (string path in Keys(q["minor_visible"]))
                    Assert.AreEqual(Bool(minor[path]), Find(path).gameObject.activeSelf, "level " + level + ": " + path);
            }
        }
    }
}
