// World lane (lanes/world.txt STEP 3, "the zone wall and barrier shaders"): ZoneWall (scripts/arena.gd _build_zone and
// _update_zone_mesh) and the spawn barriers' shader maths (MapMaterials.BarrierColor, scripts/map_kit.gd _barrier_shader)
// against Godot: Goldens/World/zone_dump.json, made by Goldens/World/make_zone_dump.gd with the game's own code at the pin
// and a frame of its renderer (its header says what each part holds). The wall's mesh within 1e-5 m (positions) and 1e-4
// (normals: Godot hands back the packed normals it stores), its UVs within 1e-6 and its triangles exactly; the node and the
// placing as arena.gd makes them; the two shaders' C# twins (ZoneWall.Fragment, MapMaterials.BarrierColor: WorldZone.shader's
// and WorldBarrier.shader's maths) within 1 byte of every sample of Godot's frame, each blended as that frame blends it (in
// the 8-bit screen, over black or white, the shader's colour written out with the renderer's linear_to_srgb).
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Game.World;
using static WolfArena.Game.Tests.World.WorldJson;

namespace WolfArena.Game.Tests.World
{
    public class ZoneWallTests
    {
        /// The SHA-256 of the Godot shader code the port follows (at the pin 19eeff1): a golden made from changed code fails
        /// here until WorldZone.shader / WorldBarrier.shader and their twins follow it.
        const string ZONE_SHADER_SHA256 = "74ba8b07e1f533a71e2946f3db443d4a95f94d1a2007d44841c544af09439b5e";
        const string BARRIER_SHADER_SHA256 = "4a664fe30eebafefadb47b3053949464555890c8b29a4ba860befc387da45075";
        const string BARRIER_FLOOR_SHADER_SHA256 = "4370bc194f4466b773e6cad8c27d910087e0f27646c491d0e927afdc76b0a9c5";

        static Dictionary<string, object> golden;

        static Dictionary<string, object> Golden => golden ?? (golden = LoadObject("World", "zone_dump.json"));

        static Dictionary<string, object> Zone => Obj(Golden["zone"]);

        static Dictionary<string, object> Frame => Obj(Golden["frame"]);

        static string S(double v) => v.ToString("R", CultureInfo.InvariantCulture);

        static string S(int v) => v.ToString(CultureInfo.InvariantCulture);

        static string S(Vector3 v) => "(" + S(v.x) + ", " + S(v.y) + ", " + S(v.z) + ")";

        static Vector3 V3(object o)
        {
            double[] v = Nums(o);
            return new Vector3((float)v[0], (float)v[1], (float)v[2]);
        }

        static void None(List<string> problems)
        {
            if (problems.Count > 0)
                Assert.Fail(S(problems.Count) + " difference(s) from Godot:\n" + string.Join("\n", problems.GetRange(0,
                    Math.Min(problems.Count, 60))));
        }

        // ---------------------------------------------------------------- what the golden was made from

        [Test]
        public void Golden_IsThePinsCode()
        {
            Assert.That(Str(Obj(Golden["meta"])["pin"]), Is.EqualTo("19eeff1"));
            Assert.That(Str(Obj(Golden["meta"])["renderer"]), Does.StartWith("gl_compatibility"), "the game's renderer");
            var zm = Obj(Zone["material"]);
            Assert.That(Str(zm["class"]), Is.EqualTo("ShaderMaterial"));
            Assert.That(Str(zm["render_mode"]), Is.EqualTo(
                "render_mode unshaded, cull_disabled, depth_draw_never, blend_mix, shadows_disabled;"), "the zone's render mode");
            Assert.That(Str(zm["shader_sha256"]), Is.EqualTo(ZONE_SHADER_SHA256), "the zone's shader code (_build_zone)");
            var barrier = Obj(Golden["barrier"]);
            foreach ((string key, string sha) in new[] { ("barrier", BARRIER_SHADER_SHA256), ("barrier_floor", BARRIER_FLOOR_SHADER_SHA256) })
            {
                var b = Obj(barrier[key]);
                Assert.That(Str(b["render_mode"]), Is.EqualTo(
                    "render_mode unshaded, cull_disabled, shadows_disabled, depth_draw_never, blend_add;"), key + "'s render mode");
                Assert.That(Str(b["shader_sha256"]), Is.EqualTo(sha), key + "'s shader code (_barrier_shader)");
            }
        }

        // ---------------------------------------------------------------- the wall

        [Test]
        public void Values_AreBuildZones()
        {
            var mesh = Obj(Zone["mesh"]);
            Assert.That(Str(mesh["class"]), Is.EqualTo("CylinderMesh"));
            Assert.That(Num(mesh["top_radius"]), Is.EqualTo(ZoneWall.RADIUS), "top_radius");
            Assert.That(Num(mesh["bottom_radius"]), Is.EqualTo(ZoneWall.RADIUS), "bottom_radius");
            Assert.That(Num(mesh["height"]), Is.EqualTo(ZoneWall.HEIGHT), "height");
            Assert.That(Num(mesh["radial_segments"]), Is.EqualTo(ZoneWall.RADIAL_SEGMENTS), "radial_segments");
            Assert.That(Num(mesh["rings"]), Is.EqualTo(ZoneWall.RINGS), "rings");
            Assert.That(Bool(mesh["cap_top"]), Is.EqualTo(ZoneWall.CAPS), "cap_top");
            Assert.That(Bool(mesh["cap_bottom"]), Is.EqualTo(ZoneWall.CAPS), "cap_bottom");
            double[] tint = Nums(Obj(Zone["material"])["tint"]);
            for (int k = 0; k < 4; k++)
                Assert.That(ZoneWall.TINT[k], Is.EqualTo(tint[k]).Within(1e-6), "tint[" + S(k) + "]");
        }

        /// Godot's CylinderMesh of _build_zone, vertex for vertex in Godot's order (positions and normals back through
        /// GodotSpace, V back from Unity's 1 - V), and its triangles index for index.
        [Test]
        public void Mesh_IsBuildZonesCylinderMesh()
        {
            Mesh m = ZoneWall.MakeMesh();
            try
            {
                var arrays = Obj(Zone["arrays"]);
                List<object> verts = Arr(arrays["vertices"]);
                Assert.AreEqual(verts.Count, m.vertexCount, "vertices");
                Vector3[] pos = m.vertices;
                Vector3[] nrm = m.normals;
                Vector2[] uv = m.uv;
                var problems = new List<string>();
                double worstPos = 0, worstNrm = 0, worstUv = 0;
                for (int i = 0; i < verts.Count; i++)
                {
                    double[] g = Nums(verts[i]);
                    Vector3 p = GodotVec.ToGodot(pos[i]);
                    Vector3 n = GodotVec.ToGodot(nrm[i]);
                    double dp = Math.Max(Math.Abs(p.x - g[0]), Math.Max(Math.Abs(p.y - g[1]), Math.Abs(p.z - g[2])));
                    double dn = Math.Max(Math.Abs(n.x - g[3]), Math.Max(Math.Abs(n.y - g[4]), Math.Abs(n.z - g[5])));
                    double du = Math.Max(Math.Abs(uv[i].x - g[6]), Math.Abs(1.0 - uv[i].y - g[7]));
                    worstPos = Math.Max(worstPos, dp);
                    worstNrm = Math.Max(worstNrm, dn);
                    worstUv = Math.Max(worstUv, du);
                    if (dp > 1e-5 || dn > 1e-4 || du > 1e-6)
                        problems.Add("vertex " + S(i) + ": " + S(p) + " n " + S(n) + " uv (" + S(uv[i].x) + ", "
                            + S(1.0 - uv[i].y) + "), Godot " + string.Join(", ", Array.ConvertAll(g, S)));
                }
                List<object> idx = Arr(arrays["indices"]);
                int[] tris = m.triangles;
                if (tris.Length != idx.Count)
                    problems.Add("indices: " + S(tris.Length) + ", Godot " + S(idx.Count));
                else
                    for (int i = 0; i < tris.Length; i++)
                        if (tris[i] != (int)Num(idx[i]))
                        {
                            problems.Add("index " + S(i) + ": " + S(tris[i]) + ", Godot " + S((int)Num(idx[i])));
                            break;
                        }
                None(problems);
                TestContext.WriteLine("zone wall mesh: " + S(verts.Count) + " vertices, " + S(idx.Count / 3)
                    + " triangles; worst position " + S(worstPos) + " m, normal " + S(worstNrm) + ", UV " + S(worstUv));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(m);
            }
        }

        /// _build_zone's node: hidden, no shadow, on the actors' layer (Godot visual layer 4, CharacterModel.LAYER_ACTORS:
        /// Layers.Actors), the zone's shader with Godot's tint, drawn with the transparent surfaces.
        [Test]
        public void Build_IsBuildZonesNode()
        {
            var parent = new GameObject("Arena");
            ZoneWall w = ZoneWall.Build(parent.transform);
            try
            {
                var node = Obj(Zone["node"]);
                GameObject g = w.Root;
                Assert.That(g.name, Is.EqualTo("ZoneWall"));
                Assert.That(g.transform.parent, Is.SameAs(parent.transform), "under the arena");
                Assert.That((int)Num(node["layers"]), Is.EqualTo(4), "Godot's visual layer: LAYER_ACTORS");
                Assert.That(g.layer, Is.EqualTo(Layers.Actors), "layer");
                Assert.That(g.activeSelf, Is.EqualTo(Bool(node["visible"])), "visible");
                Assert.That(w.Visible, Is.False, "Visible");
                MeshRenderer r = g.GetComponent<MeshRenderer>();
                Assert.That(r, Is.SameAs(w.Renderer));
                Assert.That((int)Num(node["cast_shadow"]), Is.EqualTo(0), "Godot: SHADOW_CASTING_SETTING_OFF");
                Assert.That(r.shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off), "shadows");
                Assert.That(r.receiveShadows, Is.False, "receives shadows");
                Material mat = r.sharedMaterial;
                Assert.That(mat.shader.name, Is.EqualTo("WolfArena/World Zone"));
                Assert.That(mat.renderQueue, Is.EqualTo((int)RenderQueue.Transparent), "render queue");
                Assert.That(mat.GetVector(ZoneWall.TintId), Is.EqualTo(ZoneWall.TINT), "_Tint, sRGB as the shader code sees it");
                Assert.That(g.GetComponent<MeshFilter>().sharedMesh.vertexCount, Is.EqualTo(Arr(Obj(Zone["arrays"])["vertices"]).Count));
                w.Visible = true;
                Assert.That(g.activeSelf && w.Visible, Is.True, "shown");
                w.Visible = false;
                Assert.That(g.activeSelf || w.Visible, Is.False, "hidden again");
            }
            finally
            {
                w.Dispose();
                UnityEngine.Object.DestroyImmediate(parent);
            }
        }

        /// _update_zone_mesh: the wall scaled to the zone's radius across and standing 6 m over its centre, as Godot placed
        /// it for each zone of the golden.
        [Test]
        public void Place_IsUpdateZoneMesh()
        {
            var parent = new GameObject("Arena");
            ZoneWall w = ZoneWall.Build(parent.transform);
            try
            {
                var problems = new List<string>();
                foreach (object e in Arr(Zone["update"]))
                {
                    var u = Obj(e);
                    w.Place(GodotVec.ToUnity(V3(u["zone_center"])), (float)Num(u["zone_radius"]));
                    Vector3 scale = w.Root.transform.localScale;
                    Vector3 at = GodotVec.ToGodot(w.Root.transform.position);
                    if (scale != V3(u["scale"]))
                        problems.Add("zone " + S(V3(u["zone_center"])) + " r " + S(Num(u["zone_radius"])) + ": scale " + S(scale)
                            + ", Godot " + S(V3(u["scale"])));
                    if ((at - V3(u["position"])).magnitude > 1e-6f)
                        problems.Add("zone " + S(V3(u["zone_center"])) + " r " + S(Num(u["zone_radius"])) + ": at " + S(at)
                            + ", Godot " + S(V3(u["position"])));
                }
                None(problems);
            }
            finally
            {
                w.Dispose();
                UnityEngine.Object.DestroyImmediate(parent);
            }
        }

        [Test]
        public void Dispose_FreesTheWallItsMeshAndMaterial()
        {
            var parent = new GameObject("Arena");
            try
            {
                ZoneWall w = ZoneWall.Build(parent.transform);
                GameObject g = w.Root;
                Mesh mesh = g.GetComponent<MeshFilter>().sharedMesh;
                Material mat = g.GetComponent<MeshRenderer>().sharedMaterial;
                w.Dispose();
                Assert.That(g == null, "the wall is destroyed");
                Assert.That(mesh == null, "its mesh is destroyed");
                Assert.That(mat == null, "its material is destroyed");
                Assert.That(w.Root, Is.Null);
                Assert.That(w.Visible, Is.False);
                w.Visible = true;            // (nothing to show: no throw)
                w.Dispose();                 // (twice: no throw)
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(parent);
            }
        }

        // ---------------------------------------------------------------- the shaders against Godot's frame

        /// The byte the golden's frame shows for a shader colour (linear, before the fog and the tone: the frame has
        /// neither) at `alpha` over a background of `bg` (0 black, 1 white): the renderer's linear_to_srgb writes the colour
        /// out, the GPU blends it in the 8-bit screen.
        static int[] FramePixel(Vector3 color, float alpha, float bg)
        {
            var px = new int[3];
            for (int k = 0; k < 3; k++)
            {
                double s = Math.Min(Math.Max(MapLook.LinearToSrgb(color[k]), 0.0), 1.0);
                double c = Math.Min(Math.Max(alpha * s + (1.0 - alpha) * bg, 0.0), 1.0);
                px[k] = (int)Math.Floor(c * 255.0 + 0.5);
            }
            return px;
        }

        delegate void Shade(string patch, Vector2 uv, float time, out Vector3 color, out float alpha);

        static void AgainstFrame(string[] patches, Shade shade)
        {
            float time = (float)Num(Frame["time"]);
            var problems = new List<string>();
            int compared = 0, exact = 0, worst = 0;
            foreach (string name in patches)
            {
                var p = Obj(Frame[name]);
                float bg = Str(p["background"]) == "white" ? 1f : 0f;
                foreach (object e in Arr(p["samples"]))
                {
                    double[] s = Nums(e);
                    var uv = new Vector2((float)s[0], (float)s[1]);
                    shade(name, uv, time, out Vector3 color, out float alpha);
                    int[] want = FramePixel(color, alpha, bg);
                    int miss = 0;
                    for (int k = 0; k < 3; k++)
                        miss = Math.Max(miss, Math.Abs(want[k] - (int)s[2 + k]));
                    compared++;
                    exact += miss == 0 ? 1 : 0;
                    worst = Math.Max(worst, miss);
                    if (miss > 1)
                        problems.Add(name + " uv (" + S(s[0]) + ", " + S(s[1]) + "): the twin gives [" + S(want[0]) + ", "
                            + S(want[1]) + ", " + S(want[2]) + "], Godot's frame [" + S((int)s[2]) + ", " + S((int)s[3]) + ", "
                            + S((int)s[4]) + "]");
                }
            }
            Assert.That(compared, Is.GreaterThan(0), "samples");
            TestContext.WriteLine(string.Join(", ", patches) + ": " + S(compared) + " samples at TIME " + S(time) + ", "
                + S(exact) + " exact, worst " + S(worst) + " byte(s)");
            None(problems);
        }

        /// _build_zone's shader (ZoneWall.Fragment, WorldZone.shader's twin) over black and over white: its colour and its
        /// alpha, the stripes, their fade and the time they move with.
        [Test]
        public void ZoneShader_IsGodotsFrame()
        {
            AgainstFrame(new[] { "zone_black", "zone_white" },
                (string patch, Vector2 uv, float time, out Vector3 color, out float alpha) =>
                    ZoneWall.Fragment(uv, time, out color, out alpha));
        }

        /// map_kit.gd _barrier_shader's two shaders (MapMaterials.BarrierColor, WorldBarrier.shader's twin), added over
        /// black: the wall's bands, grid and base glow, the floor strip's edge and pulse, in Godot's colours and strengths (its
        /// row: the game's own are MapStyle's).
        [Test]
        public void BarrierShaders_AreGodotsFrame()
        {
            using (GodotRow.Use())
                AgainstFrame(new[] { "barrier_wall", "barrier_floor" },
                    (string patch, Vector2 uv, float time, out Vector3 color, out float alpha) =>
                    {
                        color = MapMaterials.BarrierColor(patch == "barrier_floor", uv, time);
                        alpha = 1f;
                    });
        }
    }
}
