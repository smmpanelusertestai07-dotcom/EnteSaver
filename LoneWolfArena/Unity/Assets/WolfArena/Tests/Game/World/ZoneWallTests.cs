// The closing zone as the game draws it (ZoneWall: the flood round the zone's circle) and the spawn barriers' shader maths
// (MapMaterials.BarrierColor, scripts/map_kit.gd _barrier_shader). The circle is Godot's: where scripts/arena.gd
// _update_zone_mesh put its wall of light (Goldens/World/zone_dump.json, made by Goldens/World/make_zone_dump.gd with the game's own
// code at the pin and a frame of its renderer; that wall's own mesh and colours are in it too and nothing reads them: the flood is
// ours, Tools/ported_from/flood_ring.txt). The barriers' C# twin (WorldBarrier.shader's maths) within 1 byte of every sample of
// Godot's frame, each blended as that frame blends it (in the 8-bit screen, over black or white, the shader's colour written out
// with the renderer's linear_to_srgb).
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
        /// here until WorldBarrier.shader and its twin follow it.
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
            var barrier = Obj(Golden["barrier"]);
            foreach ((string key, string sha) in new[] { ("barrier", BARRIER_SHADER_SHA256), ("barrier_floor", BARRIER_FLOOR_SHADER_SHA256) })
            {
                var b = Obj(barrier[key]);
                Assert.That(Str(b["render_mode"]), Is.EqualTo(
                    "render_mode unshaded, cull_disabled, shadows_disabled, depth_draw_never, blend_add;"), key + "'s render mode");
                Assert.That(Str(b["shader_sha256"]), Is.EqualTo(sha), key + "'s shader code (_barrier_shader)");
            }
        }

        // ---------------------------------------------------------------- the flood

        GameObject parent;
        MapBuilder map;
        ZoneWall flood;

        /// A hall with its flood, as the arena makes them; the first pictures, which make the shaders' programs, are over.
        ZoneWall Flood()
        {
            parent = new GameObject("Arena");
            map = new MapBuilder();
            map.Build(parent.transform);
            flood = ZoneWall.Build(parent.transform, map);
            return flood;
        }

        [TearDown]
        public void TearDown()
        {
            flood?.Dispose();
            map?.Dispose();
            UnityEngine.Object.DestroyImmediate(parent);
            flood = null;
            map = null;
        }

        static void Pictures(ZoneWall w, int n = ZoneWall.WARM_FRAMES)
        {
            for (int i = 0; i < n; i++)
                w.Frame(1f / 60f);
        }

        static Vector4 Circle(ZoneWall w) => w.Water.Surface.sharedMaterial.GetVector(WaterSurface.PlaceId);

        /// _build_zone's node: hidden, under the arena, on the actors' layer (Godot visual layer 4, CharacterModel.LAYER_ACTORS:
        /// Layers.Actors), without a shadow.
        [Test]
        public void Build_IsBuildZonesNode()
        {
            ZoneWall w = Flood();
            var node = Obj(Zone["node"]);
            Assert.That(w.Root.name, Is.EqualTo("ZoneWall"));
            Assert.That(w.Root.transform.parent, Is.SameAs(parent.transform), "under the arena");
            Assert.That((int)Num(node["layers"]), Is.EqualTo(4), "Godot's visual layer: LAYER_ACTORS");
            Assert.That((int)Num(node["cast_shadow"]), Is.EqualTo(0), "Godot: SHADOW_CASTING_SETTING_OFF");
            Assert.That(Bool(node["visible"]), Is.EqualTo(w.Visible), "visible");
            foreach (Renderer r in w.Root.GetComponentsInChildren<Renderer>(true))
            {
                Assert.That(r.gameObject.layer, Is.EqualTo(Layers.Actors), "layer");
                Assert.That(r.shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off), "shadows");
            }
            w.Visible = true;
            Assert.That(w.Visible, Is.True, "shown");
            w.Visible = false;
            Assert.That(w.Visible || w.Water.Drawn, Is.False, "hidden again");
        }

        /// _update_zone_mesh: the water begins on the zone's own circle, round the middle and at the radius of each zone of the golden.
        [Test]
        public void Place_IsUpdateZoneMesh()
        {
            ZoneWall w = Flood();
            w.Visible = true;
            int wet = 0;
            foreach (object e in Arr(Zone["update"]))
            {
                var u = Obj(e);
                Vector3 center = GodotVec.ToUnity(V3(u["zone_center"]));
                float radius = (float)Num(u["zone_radius"]);
                w.Place(center, radius);
                Pictures(w);
                Assert.That((w.Center, w.Radius), Is.EqualTo((center, radius)));
                if (!w.AnyWater)
                    continue;
                wet++;
                Assert.That(w.Water.Drawn, Is.True);
                Assert.That(Circle(w), Is.EqualTo(new Vector4(center.x, center.z, radius, center.y)), "radius " + S(radius));
            }
            Assert.That(wet, Is.GreaterThan(1), "zones that leave some of the hall in the water");
        }

        /// The rule's first seconds, the target dummy (a zone of 999 m, not shown) and a room whose zone never closes: no water, and
        /// nothing drawn. A circle that shrinks into the hall brings it, one that is wide again takes it away.
        [Test]
        public void WhileTheCircleHoldsTheWholeHall_NothingIsDrawn()
        {
            ZoneWall w = Flood();
            Assert.That(w.Water.Drawn, Is.False);
            for (int i = 0; i < ZoneWall.WARM_FRAMES; i++)
            {
                w.Frame(1f / 60f);
                Assert.That(w.Water.Drawn, Is.True, "drawn once at the load, so that the phone has made its programs before the fight");
                Assert.That(Circle(w).z, Is.GreaterThan(500f), "and nowhere near the hall");
            }
            w.Visible = true;
            w.Place(Vector3.zero, map.ZoneStartRadius);
            Pictures(w);
            Assert.That(w.AnyWater || w.Water.Drawn, Is.False, "the first circle");
            w.Place(Vector3.zero, 24f);
            Pictures(w, 1);
            Assert.That(w.AnyWater && w.Water.Drawn, Is.True, "it comes in from the hall's ends");
            w.Place(Vector3.zero, map.ZoneStartRadius);
            Pictures(w, 1);
            Assert.That(w.Water.Drawn, Is.False, "the next round");
            w.Visible = false;
            w.Place(Vector3.zero, 5f);
            Pictures(w, 1);
            Assert.That(w.AnyWater || w.Water.Drawn, Is.False, "not shown: none");
        }

        /// Another graphics level: the phone makes the water's programs for it at once, and it keeps its colour: the hall's sun is
        /// another one on LOW, the water is not.
        [Test]
        public void AnotherGraphicsLevel_TheSameWaterAndItsPrograms()
        {
            ZoneWall w = Flood();
            try
            {
                map.ApplyQuality(2);
                Pictures(w, 6);
                Vector4 high = w.Water.Surface.sharedMaterial.GetVector("_Mud");
                float sun = map.Sun.intensity;
                Assert.That(w.Water.Drawn, Is.False);
                map.ApplyQuality(0);
                Assert.That(map.Sun.intensity, Is.GreaterThan(sun * 1.5f), "the hall's own sun on LOW");
                w.Frame(0f);
                Assert.That(w.Water.Drawn, Is.True, "drawn once, nowhere near the hall");
                Vector4 low = w.Water.Surface.sharedMaterial.GetVector("_Mud");
                Assert.That((high - low).magnitude, Is.LessThan(1e-4f), "one colour for everybody");
                Assert.That(high.x, Is.InRange(0.1f, 0.4f));
            }
            finally
            {
                map.ApplyQuality(2);
            }
        }

        [Test]
        public void AFrameAllocatesNothing()
        {
            ZoneWall w = Flood();
            w.Visible = true;
            float radius = 20f;
            void OnePicture()
            {
                w.Place(Vector3.zero, radius -= 0.01f);
                w.Frame(1f / 60f);
            }
            OnePicture();
            QuietFrame.AllocatesNothing(OnePicture, "a picture of the flood that closes in");
        }

        [Test]
        public void Dispose_FreesTheFlood()
        {
            ZoneWall w = Flood();
            GameObject g = w.Root;
            Mesh mesh = w.Water.Foam.GetComponent<MeshFilter>().sharedMesh;
            Material mat = w.Water.Foam.sharedMaterial;
            w.Dispose();
            Assert.That(g == null && mesh == null && mat == null, Is.True, "it, its meshes and its materials are destroyed");
            Assert.That(w.Root, Is.Null);
            Assert.That(w.Visible, Is.False);
            w.Visible = true;            // (nothing to show: no throw)
            w.Place(Vector3.zero, 3f);
            w.Frame(0.1f);
            w.Dispose();                 // (twice: no throw)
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
