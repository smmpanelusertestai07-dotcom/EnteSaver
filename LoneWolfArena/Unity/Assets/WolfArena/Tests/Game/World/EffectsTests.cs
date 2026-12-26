// World lane (lanes/world.txt STEP 3, "effects.gd"): the port of scripts/effects.gd (Scripts/Game/Effects: Effects.cs,
// EffectBurst.cs, EffectsRunner.cs, ImpactGroup.cs; Shaders/Resources/WorldEffect.shader) against Godot:
// Goldens/World/fx_dump.json, made by Goldens/World/make_fx_dump.gd with the game's own effects.gd at the pin, every
// frame 1 ms of game time, and a frame of its renderer (its header says what each part holds). Each function's nodes
// (meshes, materials, placements within 1e-4, Godot's layers and shadows), their lifetimes to the millisecond (the
// runner ticked 1 ms at a time; Freed says where Godot's timer runs a frame over), the bursts' settings and the bounds
// Godot's own particles fill (the port's emission and motion, 4000 particles a probe), the bullet holes (the ring,
// every slot, the clearing rule, the texture byte for byte), the hit splash's pool and tween, the explosion's ball and
// light, impact_kind()'s table, warm_up(), and the effect shader's C# twin (Effects.Fragment) against every sample of
// Godot's frame (and the texels of the PNGs it reads against Godot's import's). Not checked: eliminated()'s
// ELIMINATED tag (not drawn yet: Effects.cs says why) and the random parts (a muzzle flash's roll, each particle's draw).
// Each on a runner that makes and frees its nodes as Godot does, and on one that keeps them, as a match's (kept:
// EffectsRunner.Keep, where a node freed is one switched off; EffectPoolTests holds what is Unity's own there).
// When each effect shows at the game's frame rates, made where the game makes it: EffectFramesTests.cs.
// Ported Godot tests: tests/run_tests.gd's effects block (configure), tests/anim_check.gd _check_bullet_holes and
// tests/hud_feedback_unit.gd _test_impact_kind.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools.Constraints;
using WolfArena.Game.World;
using static WolfArena.Game.Tests.World.GodotChecks;
using static WolfArena.Game.Tests.World.WorldJson;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace WolfArena.Game.Tests.World
{
    public class EffectsTests
    {
        /// The SHA-256 of scripts/effects.gd at 524c5cd (its last commit 16bbdca: the pin 19eeff1's file with its four
        /// fixes, sp-fixnow): a golden made from changed code fails here until the port follows it.
        const string EFFECTS_GD_SHA256 = "b4ef432234523b44555f40cdea8fb87674940c766c56370b1d0231f4bfef013a";

        /// The golden's frame of game time (a double, as Godot's delta: the port counts its timers, tweens and bursts
        /// down in the same doubles).
        const double DT = 0.001;

        static Dictionary<string, object> golden;

        static Dictionary<string, object> Golden => golden ?? (golden = LoadObject("World", "fx_dump.json"));

        GameObject ctx;
        Func<float> keepRandf;
        Func<long> keepTicks;
        Func<GameObject> keepExtra;
        Func<bool> keepInPhysics;
        double keepLastDelta;
        bool keepLights;
        double keepShare;
        System.Random random;
        long now;

        [SetUp]
        public void SetUp()
        {
            keepRandf = Effects.Randf;
            keepTicks = Effects.TicksMsec;
            keepExtra = Effects.WarmUpExtra;
            keepInPhysics = Effects.InPhysics;
            keepLastDelta = Effects.LastFrameDelta;
            keepLights = Effects.LightsEnabled;
            keepShare = Effects.ParticleShare;
            random = new System.Random(19);
            Effects.Randf = () => (float)random.NextDouble();
            now = 1000000;
            Effects.TicksMsec = () => now;
            Effects.WarmUpExtra = null;
            // the effects are made as in a frame's process (make_fx_dump.gd's frames are 1 ms)
            Effects.InPhysics = () => false;
            Effects.LastFrameDelta = DT;
            Effects.Configure(3, true);
            ctx = new GameObject("Ctx");
        }

        [TearDown]
        public void TearDown()
        {
            foreach (EffectsRunner r in UnityEngine.Object.FindObjectsByType<EffectsRunner>(FindObjectsInactive.Include,
                FindObjectsSortMode.None))
            {
                r.Release();
                UnityEngine.Object.DestroyImmediate(r.gameObject);
            }
            UnityEngine.Object.DestroyImmediate(ctx);
            Effects.Randf = keepRandf;
            Effects.TicksMsec = keepTicks;
            Effects.WarmUpExtra = keepExtra;
            Effects.InPhysics = keepInPhysics;
            Effects.LastFrameDelta = keepLastDelta;
            Effects.LightsEnabled = keepLights;
            Effects.ParticleShare = keepShare;
        }

        // ---------------------------------------------------------------- helpers

        EffectsRunner Runner => Effects.Scene(ctx.transform);

        /// The scene's runner, `kept`: one that keeps its nodes (a match's).
        EffectsRunner RunnerThat(bool kept)
        {
            EffectsRunner r = Runner;
            if (kept)
                r.Keep();
            return r;
        }

        static string S(double v) => v.ToString("R", CultureInfo.InvariantCulture);

        static string S(int v) => v.ToString(CultureInfo.InvariantCulture);

        static string S(Vector3 v) => "(" + S(v.x) + ", " + S(v.y) + ", " + S(v.z) + ")";

        static Vector3 V3(object o)
        {
            double[] a = Nums(o);
            return new Vector3((float)a[0], (float)a[1], (float)a[2]);
        }

        /// A Godot point or direction of the golden, in Unity space.
        static Vector3 U(object o) => GodotVec.ToUnity(V3(o));

        static Vector3 U(float x, float y, float z) => GodotVec.ToUnity(new Vector3(x, y, z));

        static Color Col(object o)
        {
            double[] a = Nums(o);
            return new Color((float)a[0], (float)a[1], (float)a[2], a.Length > 3 ? (float)a[3] : 1f);
        }

        /// A golden Transform3D (basis columns and origin) as the Unity matrix of the same placement.
        static Matrix4x4 Xform(object o)
        {
            Dictionary<string, object> x = Obj(o);
            return Effects.ToUnityMatrix(GodotBasis.FromColumns(V3(x["x"]), V3(x["y"]), V3(x["z"])), V3(x["origin"]));
        }

        static void NearV(Vector3 a, Vector3 b, string what, double eps = 1e-4) =>
            Check((a - b).magnitude <= eps, what + ": " + S(a) + ", Godot's " + S(b));

        static void NearM(Matrix4x4 a, Matrix4x4 b, string what, double eps = 1e-4)
        {
            float worst = 0f;
            for (int i = 0; i < 16; i++)
                worst = Math.Max(worst, Math.Abs(a[i] - b[i]));
            Check(worst <= eps, what + ": " + S(worst) + " off Godot's matrix\n" + a + "Godot's:\n" + b);
        }

        /// Godot's visual layers as the port's layer: 1 the default (Layers.World, which the minimap sees), 4 the actors.
        static int LayerOf(object godotLayers) => (int)Num(godotLayers) == 4 ? Layers.Actors : Layers.World;

        /// Whether a node is there: not freed, and not one a runner keeps, switched off.
        static bool There(GameObject g) => g != null && g.activeSelf;

        /// The runner's children that are there.
        static List<GameObject> Nodes(EffectsRunner r) =>
            r.transform.Cast<Transform>().Select(t => t.gameObject).Where(There).ToList();

        /// What a call added: the runner's children that are there now and were not among `before`.
        static List<GameObject> Added(EffectsRunner r, List<GameObject> before) => Nodes(r).Where(g => !before.Contains(g)).ToList();

        /// Ticks of 1 ms until each node is freed, in seconds (as make_fx_dump.gd _lifetimes counts Godot's frames).
        static double[] Lives(EffectsRunner r, IList<GameObject> nodes, int cap = 3000)
        {
            var lives = Enumerable.Repeat(-1.0, nodes.Count).ToArray();
            int left = nodes.Count;
            for (int f = 1; f <= cap && left > 0; f++)
            {
                r.Tick(DT);
                for (int i = 0; i < nodes.Count; i++)
                    if (lives[i] < 0.0 && !There(nodes[i]))
                    {
                        lives[i] = Math.Round(f * 0.001, 6);
                        left--;
                    }
            }
            return lives;
        }

        /// When a node goes against Godot's, to the 1 ms frame. Godot's SceneTreeTimer counts time_left down by each
        /// frame's delta in doubles and fires at time_left <= 0: at 1 ms frames 1.1, 1.2, 1.7 and 1.8 s keep a residue
        /// of about 1e-16 s for one frame more (fx_dump.json's 1.101 s; 0.42 and 0.65 s fire on time); a tween's
        /// callback waits a frame when its tweeners end with no time left over. The port counts the same doubles the
        /// same way (EffectsRunner), so its node goes on Godot's very frame.
        static void Freed(double got, double want, string what) =>
            Check(Math.Abs(want - got) < 1e-6, what + ": freed after " + S(got) + " s, Godot's " + S(want) + " s");

        /// A golden mesh key's size (the golden's "meshes": "box(x, y, z)" or "quad(x, y)").
        static Vector3 MeshSize(string key)
        {
            foreach (object e in Arr(Golden["meshes"]))
            {
                Dictionary<string, object> m = Obj(e);
                if (Str(m["key"]) != key)
                    continue;
                double[] a = Nums(m["size"]);
                return new Vector3((float)a[0], (float)a[1], a.Length > 2 ? (float)a[2] : 0f);
            }
            throw new InvalidDataException("no mesh " + key + " in the golden");
        }

        static Dictionary<string, object> GoldenMaterial(string key)
        {
            foreach (object e in Arr(Golden["materials"]))
                if (Str(Obj(e)["key"]) == key)
                    return Obj(e);
            throw new InvalidDataException("no material " + key + " in the golden");
        }

        /// The port's _mat() material for a golden key (made from the golden's values; its name is the key it computes).
        static Material PortMaterial(string key)
        {
            Dictionary<string, object> g = GoldenMaterial(key);
            Effects.LoadTextures();
            string path = g["texture"] as string;
            Texture2D tex = path == null ? null : path == "res://assets/textures/muzzle_flash.png" ? Effects.MuzzleTex
                : path == "res://assets/textures/glow.png" ? Effects.GlowTex : null;
            return Effects.Mat(Col(g["albedo"]), (int)Num(g["blend_mode"]) == 1, tex, (int)Num(g["billboard_mode"]) == 1);
        }

        /// A PNG's texels (RGBA, Godot's rows: the top row first).
        static Color32[] PngTexels(string path, out int width, out int height)
        {
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                Assert.IsTrue(t.LoadImage(File.ReadAllBytes(path)), "decode " + Path.GetFileName(path));
                width = t.width;
                height = t.height;
                Color32[] up = t.GetPixels32();
                var down = new Color32[up.Length];
                for (int y = 0; y < height; y++)
                    Array.Copy(up, (height - 1 - y) * width, down, y * width, width);
                return down;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(t);
            }
        }

        // ---------------------------------------------------------------- the golden, the constants, configure()

        [Test]
        public void Golden_IsTheGamesEffectsAtThePin()
        {
            Dictionary<string, object> meta = Obj(Golden["meta"]);
            Assert.AreEqual("524c5cd", Str(meta["pin"]), "the commit the golden was made at");
            Assert.That(Str(meta["godot"]), Does.StartWith("4.7.2"), "Godot's version");
            Assert.AreEqual(0.001, Num(meta["frame_s"]), 1e-12, "1 ms a frame");
            Assert.AreEqual(EFFECTS_GD_SHA256, Str(Obj(meta["sources_sha256"])["scripts/effects.gd"]),
                "the golden was made from another effects.gd: port what changed, then update EFFECTS_GD_SHA256");
        }

        [Test]
        public void Constants_AreGodots()
        {
            Dictionary<string, object> c = Obj(Golden["constants"]);
            All(() =>
            {
                Check(Effects.MAX_HOLES == (int)Num(c["MAX_HOLES"]), "MAX_HOLES");
                Near(Effects.HOLE_LIFE_S, Num(c["HOLE_LIFE_S"]), "HOLE_LIFE_S", 1e-9);
                Dictionary<string, object> hidden = Obj(c["HIDDEN_HOLE"]);
                Check(V3(hidden["x"]) == Vector3.zero && V3(hidden["y"]) == Vector3.zero && V3(hidden["z"]) == Vector3.zero,
                    "HIDDEN_HOLE: no size");
                NearV(Effects.HIDDEN_HOLE_ORIGIN, V3(hidden["origin"]), "HIDDEN_HOLE's origin (the same in both spaces)", 0.0);
                Check(Effects.IMPACT_GAP_MS == (int)Num(c["IMPACT_GAP_MS"]), "IMPACT_GAP_MS");
                Near(Effects.ELIMINATED_S, Num(c["ELIMINATED_S"]), "ELIMINATED_S", 1e-9);
            });
        }

        [Test]
        public void Configure_IsGodotsTable()
        {
            All(() =>
            {
                foreach (object e in Arr(Golden["configure"]))
                {
                    Dictionary<string, object> r = Obj(e);
                    int level = (int)Num(r["level"]);
                    bool full = Bool(r["full"]);
                    Effects.Configure(level, full);
                    string what = "configure(" + S(level) + ", " + (full ? "true" : "false") + ")";
                    // (Unity's own, Tools/ported_from/world.txt: the lights are EXTREME's alone; Godot's table has them on HIGH too)
                    Check(Effects.LightsEnabled == (Bool(r["lights_enabled"]) && level != 2), what + ": lights");
                    Near(Effects.ParticleShare, Num(r["particle_share"]), what + ": particle share", 1e-9);
                }
            });
        }

        /// tests/run_tests.gd's effects checks (in its settings test), all five.
        [Test]
        public void Configure_RunTestsChecks()
        {
            All(() =>
            {
                Effects.Configure(3, true);
                Check(Effects.LightsEnabled && Math.Abs(Effects.ParticleShare - 1.0) < 1e-6, "EXTREME with effects: lights and every particle");
                Effects.Configure(2, true);
                Check(!Effects.LightsEnabled && Math.Abs(Effects.ParticleShare - 1.0) < 1e-6, "HIGH with effects: every particle, no lights");
                Effects.Configure(1, true);
                Check(!Effects.LightsEnabled && Math.Abs(Effects.ParticleShare - 1.0) < 1e-6, "MEDIUM: no lights");
                Effects.Configure(0, true);
                Check(!Effects.LightsEnabled && Math.Abs(Effects.ParticleShare - 0.5) < 1e-6, "LOW: half the particles");
                Effects.Configure(3, false);
                Check(!Effects.LightsEnabled && Math.Abs(Effects.ParticleShare - 0.5) < 1e-6, "effects off: no lights, half the particles");
                Effects.Configure(0, false);
                Check(Math.Abs(Effects.ParticleShare - 0.25) < 1e-6, "LOW with the effects off: a quarter");
            });
        }

        // ---------------------------------------------------------------- materials and meshes

        [Test]
        public void Materials_AreGodots()
        {
            All(() =>
            {
                foreach (object e in Arr(Golden["materials"]))
                {
                    Dictionary<string, object> g = Obj(e);
                    string key = Str(g["key"]);
                    // the values the effect shader stands for, the same in every _mat() material
                    Check((int)Num(g["shading_mode"]) == 0 && (int)Num(g["transparency"]) == 1 && (int)Num(g["cull_mode"]) == 2
                        && (int)Num(g["depth_draw_mode"]) == 0 && !Bool(g["no_depth_test"]) && (int)Num(g["render_priority"]) == 0
                        && Bool(g["vertex_color_use_as_albedo"]) && V3(g["uv1_scale"]) == Vector3.one,
                        key + ": unshaded, alpha, both faces, no depth writes, the vertex colour as albedo, the UV as it is");
                    Check((int)Num(g["billboard_mode"]) == 0 || Bool(g["billboard_keep_scale"]), key + ": a billboard keeps its scale");
                    Material m = PortMaterial(key);
                    Check(m.name == key, "the port's key " + m.name + ", Godot's " + key);
                    Check(m.shader.name == "WolfArena/World Effect", key + ": the shader " + m.shader.name);
                    Vector4 b = m.GetVector("_BaseColor");
                    Color want = Col(g["albedo"]);
                    Check(b == new Vector4(want.r, want.g, want.b, want.a), key + ": albedo_color as written");
                    Check(Effects.Adds(m) == ((int)Num(g["blend_mode"]) == 1), key + ": the blend");
                    Check((m.GetFloat("_Billboard") > 0.5f) == ((int)Num(g["billboard_mode"]) == 1), key + ": the billboard");
                    Check((int)m.GetFloat("_ZTest") == (int)CompareFunction.LessEqual, key + ": depth tested");
                    Check(m.renderQueue == (int)RenderQueue.Transparent, key + ": a transparent surface");
                    Texture t = m.GetTexture("_BaseMap");
                    Check(g["texture"] == null ? t == Texture2D.whiteTexture : t != null && t == Effects.MuzzleTex,
                        key + ": the texture");
                }
            });
        }

        [Test]
        public void Meshes_AreGodots()
        {
            All(() =>
            {
                foreach (object e in Arr(Golden["meshes"]))
                {
                    Dictionary<string, object> g = Obj(e);
                    string key = Str(g["key"]);
                    double[] size = Nums(g["size"]);
                    if (Str(g["class"]) == "BoxMesh")
                    {
                        var want = new Vector3((float)size[0], (float)size[1], (float)size[2]);
                        Mesh box = Effects.Box(want);
                        NearV(box.bounds.size, want, key + ": its size", 1e-6);
                        NearV(box.bounds.center, Vector3.zero, key + ": centred", 1e-7);
                        Check(box.vertexCount == 8 && box.triangles.Length == 36, key + ": a box");
                    }
                    else
                    {
                        Check((int)Num(g["orientation"]) == 2 && V3(g["center_offset"]) == Vector3.zero, key + ": FACE_Z, centred");
                        Mesh quad = Effects.Quad(new Vector2((float)size[0], (float)size[1]));
                        NearV(quad.bounds.size, new Vector3((float)size[0], (float)size[1], 0f), key + ": its size", 1e-6);
                        // FACE_Z: facing Godot's +Z, Unity's -Z (Vector3.back)
                        Check(quad.normals.All(n => n == Vector3.back), key + ": facing Godot's +Z");
                        Vector3[] v = quad.vertices;
                        int[] t = quad.triangles;
                        Vector3 face = Vector3.Cross(v[t[1]] - v[t[0]], v[t[2]] - v[t[0]]);
                        Check(face.z < 0f, key + ": its front (clockwise in Unity) seen from Godot's +Z (Unity's -Z)");
                    }
                }
            });
        }

        // ---------------------------------------------------------------- tracer, muzzle flash

        /// A shot's trail where Godot shows one, and none where it shows none: on its layer, without a shadow. What is drawn of it
        /// is the game's own (Tools/ported_from/own_look.txt; the tests below).
        [Test]
        public void Tracer_IsWhereGodotsIs([Values] bool kept)
        {
            EffectsRunner r = RunnerThat(kept);
            All(() =>
            {
                int n = 0;
                foreach (object e in Arr(Golden["tracer"]))
                {
                    Dictionary<string, object> s = Obj(e);
                    string what = "tracer " + S(n++);
                    List<GameObject> first = Nodes(r);
                    Effects.Tracer(ctx.transform, U(s["from"]), U(s["to"]));
                    List<GameObject> made = Added(r, first);
                    if (s["made"] == null)
                    {
                        Check(made.Count == 0, what + ": a shot under 0.6 m makes none");
                        continue;
                    }
                    Dictionary<string, object> m = Obj(s["made"]);
                    Check(made.Count == 1 && made[0].name == "Tracer", what + ": one node");
                    if (made.Count != 1)
                        continue;
                    MeshRenderer mr = made[0].GetComponent<MeshRenderer>();
                    Check(mr.shadowCastingMode == ShadowCastingMode.Off && (int)Num(m["cast_shadow"]) == 0, what + ": no shadow");
                    Check(made[0].layer == LayerOf(m["layers"]), what + ": the layer");
                    Lives(r, made);
                }
            });
        }

        /// A bullet's trail lies along its shot, whichever way that goes; it ends near the hit in every picture, and where it begins
        /// runs after the bullet.
        [Test]
        public void Tracer_RunsAlongTheShot([Values] bool kept)
        {
            EffectsRunner r = RunnerThat(kept);
            All(() =>
            {
                var from = new Vector3(1f, 1.4f, -2f);
                foreach (Vector3 way in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back, Vector3.up, Vector3.down,
                    new Vector3(3f, 0.4f, -2f), new Vector3(-1f, -0.2f, 1f) })
                    foreach (float far in new[] { 2f, 24f })
                    {
                        Vector3 dir = way.normalized;
                        string what = "a shot of " + S(far) + " m along " + S(dir);
                        List<GameObject> before = Nodes(r);
                        Effects.Tracer(ctx.transform, from, from + dir * far);
                        List<GameObject> made = Added(r, before);
                        Check(made.Count == 1, what + ": one node");
                        if (made.Count != 1)
                            continue;
                        Transform t = made[0].transform;
                        float begun = -1f, shown = 2f;
                        foreach (float want in new[] { 0.08f, 0.45f, 0.72f })       // (at 30 pictures a second)
                        {
                            r.Tick(1.0 / 30.0);
                            Vector3 a = t.TransformPoint(0f, 0f, -0.5f) - from, b = t.TransformPoint(0f, 0f, 0.5f) - from;
                            float begins = Vector3.Dot(a, dir) / far;
                            Near(begins, want, what + ": where it begins", 0.01);
                            Near(Vector3.Dot(b, dir) / far, 0.97, what + ": where it ends", 1e-3);
                            Check((a - dir * (begins * far)).magnitude < 1e-3f && (b - dir * (0.97f * far)).magnitude < 1e-2f, what + ": on its line");
                            Check(begins > begun && t.localScale.x < shown, what + ": it goes on, and fades");
                            begun = begins;
                            shown = t.localScale.x;
                        }
                        r.Tick(1.0 / 30.0);
                        Check(!There(made[0]), what + ": over");
                    }
            });
        }

        /// It is seen in three pictures at least however many the phone shows a second, and for a tenth of a second at most where
        /// they come fast; shots that come faster than they go are all there.
        [Test]
        public void Tracer_IsSeenInThreePicturesAtLeast([Values] bool kept)
        {
            EffectsRunner r = RunnerThat(kept);
            foreach (int fps in new[] { 15, 20, 24, 30, 45, 60, 90, 120, 144 })
            {
                double frame = 1.0 / fps;
                r.Tick(frame);
                List<GameObject> before = Nodes(r);
                for (int k = 0; k < 40; k++)
                    Effects.Tracer(ctx.transform, Vector3.zero, new Vector3(k, 0f, 30f), k % 2 == 1);
                List<GameObject> made = Added(r, before);
                Assert.That(made.Count, Is.EqualTo(40), "forty at once, more than are kept ready");
                int pictures = 0;
                float shown = 0f;
                while (pictures < 60)
                {
                    r.Tick(frame);                     // (the end of a frame: what is there now is in its picture)
                    if (!There(made[0]))
                        break;
                    pictures++;
                    shown = made[0].transform.localScale.x;
                    Assert.That(made.All(There), Is.True, "all of them");
                }
                Assert.That(pictures, Is.GreaterThanOrEqualTo(3), fps + " pictures a second");
                Assert.That(shown, Is.GreaterThan(0.2f), fps + ": to be seen in its last one");
                if (fps >= 30)
                    Assert.That(pictures * frame, Is.InRange(0.089, 0.1125), fps + ": how long");
            }
        }

        /// Drawn over the picture and not added to it (it shows on a pale floor), a foe's with another edge; as wide as 3 to 7 lines of
        /// a picture 960 high, however far it is.
        [Test]
        public void Tracer_ShowsOnEveryGround_AndAFoesIsRed()
        {
            EffectsRunner r = RunnerThat(true);
            void Over()
            {
                for (int k = 0; k < 12; k++)
                    r.Tick(1.0 / 60.0);
            }

            Vector4 Edge(bool foe)
            {
                List<GameObject> before = Nodes(r);
                Effects.Tracer(ctx.transform, Vector3.zero, Vector3.forward * 9f, foe);
                Material m = Added(r, before).Single().GetComponent<MeshRenderer>().sharedMaterial;
                Assert.That(Effects.Adds(m), Is.False);
                Assert.That(m.GetFloat("_Billboard"), Is.EqualTo(4f));
                Assert.That((Color)m.GetVector("_BaseColor"), Is.EqualTo(Effects.TRAIL_CORE));
                return m.GetVector("_Modulate");
            }

            for (int k = 0; k < 2; k++)             // (a node that showed one's own shows a foe's next)
            {
                Assert.That((Color)Edge(true), Is.EqualTo(Effects.TRAIL_FOE));
                Over();
                Assert.That((Color)Edge(false), Is.EqualTo(Effects.TRAIL_EDGE));
                Over();
            }
            float half = Mathf.Tan(30f * Mathf.Deg2Rad);
            foreach (float ahead in new[] { 0.5f, 2f, 5f, 12f, 40f, 90f })
                Assert.That(Effects.TrailDrawn(ahead, half) / (2f * half * ahead) * 960f, Is.InRange(2.99f, 7.01f), ahead + " m before the camera");
        }

        [Test]
        public void Tracer_AllocatesNothing()
        {
            EffectsRunner r = RunnerThat(true);
            void Shots()
            {
                for (int shot = 0; shot < 12; shot++)
                {
                    Effects.Tracer(ctx.transform, Vector3.zero, new Vector3(shot, 1f, 20f), shot % 3 == 0);
                    r.Tick(1.0 / 60.0);
                }
                for (int k = 0; k < 8; k++)
                    r.Tick(1.0 / 60.0);
            }
            Shots();
            Assert.That(Shots, Is.Not.AllocatingGCMemory());
        }

        /// What is drawn of a flash is the game's own (Tools/ported_from/own_look.txt; MuzzleFlashTests): one star of its picture and not
        /// four, by the gun's kind, turned and seen longer. Its place, its layer and its light are Godot's.
        [Test]
        public void MuzzleFlash_IsWhereGodotsIs_WithItsLight([Values] bool kept)
        {
            EffectsRunner r = RunnerThat(kept);
            Effects.LoadTextures();
            Assert.IsNotNull(Effects.MuzzleTex, "Resources/Art/Textures/muzzle_flash");
            All(() =>
            {
                int n = 0;
                foreach (object e in Arr(Golden["muzzle"]))
                {
                    Dictionary<string, object> c = Obj(e);
                    string what = "muzzle flash " + S(n++);
                    Effects.LightsEnabled = Bool(c["lights"]);
                    List<GameObject> first = Nodes(r);
                    Effects.MuzzleFlash(ctx.transform, U(c["pos"]), U(c["dir"]), Bool(c["big"]) ? Effects.Flash.Big : Effects.Flash.Middle);
                    List<GameObject> made = Added(r, first);
                    List<object> nodes = Arr(c["nodes"]);
                    Check(made.Count == nodes.Count, what + ": " + S(made.Count) + " nodes, Godot's " + S(nodes.Count));
                    if (made.Count != nodes.Count)
                        continue;
                    for (int i = 0; i < nodes.Count; i++)
                    {
                        Dictionary<string, object> g = Obj(nodes[i]);
                        GameObject go = made[i];
                        NearV(go.transform.position, U(g["position"]), what + " " + Str(g["class"]) + ": its place", 1e-5);
                        Check(go.layer == LayerOf(g["layers"]), what + ": the layer");
                        if (Str(g["class"]) == "MeshInstance3D")
                        {
                            MeshRenderer mr = go.GetComponent<MeshRenderer>();
                            Check(mr != null && mr.shadowCastingMode == ShadowCastingMode.Off, what + ": no shadow");
                            // its turn is about its own front: Godot's basis Z stays as it was (Unity: minus its forward)
                            NearV(-go.transform.forward, U(g["roll_axis"]), what + ": turned about its front");
                        }
                        else
                        {
                            Light l = go.GetComponent<Light>();
                            Check(l != null && l.type == LightType.Point, what + ": a point light");
                            if (l == null)
                                continue;
                            Color want = Col(g["color"]);
                            Check(Math.Abs(l.color.r - want.r) < 1e-6 && Math.Abs(l.color.g - want.g) < 1e-6 && Math.Abs(l.color.b - want.b) < 1e-6,
                                what + ": the light's colour");
                            Near(l.intensity, Num(g["energy"]), what + ": the light's energy", 1e-6);
                            Near(l.range, Num(g["range"]), what + ": the light's range", 1e-6);
                            Check(l.shadows == LightShadows.None && !Bool(g["shadow"]), what + ": no shadow");
                        }
                    }
                    double[] life = Lives(r, made);
                    for (int i = 0; i < nodes.Count; i++)
                        if (Str(Obj(nodes[i])["class"]) != "MeshInstance3D")
                            Freed(life[i], Num(Obj(nodes[i])["life_s"]), what + " node " + S(i));
                }
            });
        }

        // ---------------------------------------------------------------- bursts

        /// The bursts whose look is the game's own and not Godot's (Tools/ported_from/own_look.txt): what a shield wall of sand
        /// bags throws about and what a bullet throws up off concrete (nothing stands in the test's scene), all drawn over what is behind
        /// them; dust is soft puffs where Godot's is boxes. By call, burst by burst, the material: PUFFS is Godot's own, as puffs.
        /// Everything else of them is Godot's: how many, how fast, how big, how long. (An explosion is the game's own as a whole:
        /// AnExplosion_FlashesBurnsSmokesAndLeavesAMark.)
        static readonly Dictionary<string, string[]> OwnMaterials = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["impact"] = new[] { Boxes(Effects.CHIP), Puffs(Effects.DUST) },
            ["impact_floor"] = new[] { Boxes(Effects.CHIP), Puffs(Effects.DUST) },
            ["shield_hit"] = new[] { Boxes(Effects.SAND) },
            ["shield_break"] = new[] { Boxes(Effects.JUTE), Puffs(Effects.DUST) },
            ["shield_form"] = new[] { Boxes(Effects.WATER), Boxes(Effects.WATER), Boxes(Effects.WATER), Puffs(Effects.DUST) },
        };

        static string Boxes(Color color, bool adds = false) => Effects.MatKey(color, adds, null, false);

        static string Puffs(Color color) => Boxes(color) + Effects.PUFFS;

        static bool IsSoft(string call, int i) => OwnMaterials.TryGetValue(call, out string[] own) && own[i].EndsWith(Effects.PUFFS, StringComparison.Ordinal);

        /// The material of a call's burst number i: Godot's, or the game's own.
        static string BurstMaterial(string call, int i, string godots)
        {
            if (!OwnMaterials.TryGetValue(call, out string[] own))
                return godots;
            return own[i] == Effects.PUFFS ? godots + own[i] : own[i];
        }

        [Test]
        public void TheShieldWall_ThrowsSandDustAndWater_NoFrost()
        {
            All(() =>
            {
                foreach (Color c in new[] { Effects.SAND, Effects.JUTE, Effects.DUST })
                    Check(c.r > c.g && c.g > c.b && c.r < 0.8f, Effects.ToHtml(c) + ": sand, jute and dust are warm, and not white");
                Color w = Effects.WATER;
                Check(w.g >= w.b && w.b - w.r < 0.08f && w.g < 0.85f, Effects.ToHtml(w) + ": muddy water, not pale blue");
                Dictionary<string, object> bursts = Obj(Golden["bursts"]);
                foreach (object e in Arr(bursts["calls"]))
                    if (OwnMaterials.TryGetValue(Str(Obj(e)["call"]), out string[] own))
                        Check(own.Length == Arr(Obj(e)["bursts"]).Count, Str(Obj(e)["call"]) + ": a look for each burst");
            });
        }

        /// What a bullet throws up is what it hit: off steel Godot's sparks alone, off wood splinters and sawdust, off anything
        /// else chips and dust; only the sparks are light.
        [Test]
        public void ABullet_ThrowsUpWhatItHits()
        {
            EffectsRunner r = Runner;
            var props = new List<GameObject>();
            try
            {
                foreach (string kind in new[] { "metal", "wood", "" })
                {
                    GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    props.Add(cube);
                    cube.layer = Layers.World;
                    cube.transform.position = new Vector3(4f * props.Count, 1f, 5f);
                    if (kind != "")
                        ImpactGroup.Add(cube, kind);
                }
                Physics.SyncTransforms();
                All(() =>
                {
                    var want = new[]
                    {
                        new[] { Boxes(Effects.SPARK, true) },
                        new[] { Boxes(Effects.SPLINTER), Puffs(Effects.SAWDUST) },
                        new[] { Boxes(Effects.CHIP), Puffs(Effects.DUST) },
                    };
                    for (int i = 0; i < props.Count; i++)
                    {
                        int first = r.Bursts.Count;
                        Effects.Impact(ctx.transform, props[i].transform.position + new Vector3(0f, 0.2f, -0.5f), Vector3.back);
                        string[] got = r.Bursts.Skip(first).Select(b => b.Material.name).ToArray();
                        Check(got.SequenceEqual(want[i]), "cube " + S(i) + ": " + string.Join(", ", got) + ", wanted " + string.Join(", ", want[i]));
                    }
                    foreach (Color c in new[] { Effects.CHIP, Effects.SPLINTER, Effects.SAWDUST })
                        Check(c.r >= c.g && c.g > c.b && c.r < 0.8f, Effects.ToHtml(c) + ": stone and wood are warm, and not white");
                });
            }
            finally
            {
                foreach (GameObject p in props)
                    UnityEngine.Object.DestroyImmediate(p);
            }
        }

        /// A blast of pellets is one thing on a wall: a few chips and a hole for each pellet and, in the middle of them, one cloud of dust
        /// for all (off steel a little grey smoke); half as much of it on LOW. What went past the wall's edge moves it nowhere, and no more
        /// than two clouds are in the air at once.
        [Test]
        public void ABlast_IsOneCloudAndAFewChipsAPellet()
        {
            EffectsRunner r = Runner;
            var props = new List<GameObject>();
            try
            {
                foreach (string kind in new[] { "metal", "wood", "" })
                {
                    GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    props.Add(cube);
                    cube.layer = Layers.World;
                    cube.transform.position = new Vector3(4f * props.Count, 1f, 5f);
                    if (kind != "")
                        ImpactGroup.Add(cube, kind);
                }
                Physics.SyncTransforms();
                var looks = new (string chips, string cloud, int puffs)[]
                {
                    (Boxes(Effects.SPARK, true), Puffs(Effects.CLOUD_GREY), 4), (Boxes(Effects.SPLINTER), Puffs(Effects.CLOUD_WOOD), 10),
                    (Boxes(Effects.CHIP), Puffs(Effects.CLOUD_STONE), 10),
                };
                void Over()
                {
                    for (int f = 0; f < 90; f++)
                        r.Tick(1.0 / 60.0);
                }
                All(() =>
                {
                    foreach (double share in new[] { 1.0, 0.5 })
                    {
                        Effects.ParticleShare = share;
                        for (int i = 0; i < props.Count; i++)
                        {
                            string what = "cube " + S(i) + ", share " + S(share) + ": ";
                            int first = r.Bursts.Count, hole = r.NextHole;
                            Vector3 face = props[i].transform.position + Vector3.back * 0.5f, middle = Vector3.zero;
                            var blast = new Effects.Blast();
                            for (int k = 0; k < 8; k++)
                            {
                                Vector3 at = face + new Vector3(0.1f * (k % 3), 0.05f * k, 0f);
                                Effects.Impact(ctx.transform, at, Vector3.back, default, true);
                                blast.Add(at, Vector3.back);
                                middle += at / 8f;
                            }
                            blast.Add(face + Vector3.forward * 6f, Vector3.back);           // (one that went past it)
                            blast.Add(face + Vector3.up * 0.4f, Vector3.up);                // (one on its top)
                            blast.Cloud(ctx.transform);
                            List<EffectBurst> made = r.Bursts.Skip(first).ToList();
                            int holes = (r.NextHole - hole + Effects.MAX_HOLES) % Effects.MAX_HOLES;
                            Check(made.Count == 9 && holes == 8, what + S(made.Count) + " bursts, " + S(holes) + " holes");
                            Check(made.Take(8).All(b => !b.Puffs && b.Amount == (share == 1.0 ? 3 : 2) && b.Material.name == looks[i].chips), what + "the chips");
                            EffectBurst cloud = made[8];
                            Check(cloud.Puffs && cloud.Thins && cloud.Amount == (int)(looks[i].puffs * share) && cloud.Material.name == looks[i].cloud,
                                what + "the cloud: " + S(cloud.Amount) + " of " + cloud.Material.name);
                            NearV(GodotVec.ToUnity(cloud.GodotEmittedAt), middle + Vector3.back * 0.08f, what + "in their middle", 1e-3);
                            Over();
                            Check(!cloud.Showing && r.Bursts.Count == first, what + "over");
                        }
                    }
                    Effects.ParticleShare = 1.0;
                    for (int again = 0; again < 2; again++)
                    {
                        int first = r.Bursts.Count;
                        for (int k = 0; k < 4; k++)
                            Effects.BlastCloud(ctx.transform, new Vector3(0.4f * k, 1f, 9f), Vector3.back, new Vector3(0.4f * k, 1f, 9f));
                        Check(r.Bursts.Count == first + 2, "four blasts at once: " + S(r.Bursts.Count - first) + " clouds");
                        Over();
                    }
                    Effects.Impact(ctx.transform, new Vector3(0f, 1f, 9f), Vector3.back);
                    Check(r.Bursts.All(b => !b.Thins), "a rifle's dust is as it was");
                });
            }
            finally
            {
                foreach (GameObject p in props)
                    UnityEngine.Object.DestroyImmediate(p);
            }
        }

        /// A blast's cloud is thick for a moment and soon lets one see through: after a third of a second its thickest place hides less than
        /// two thirds of who stands behind it, after 0.45 s less than half (on the average of twenty clouds).
        [Test]
        public void ACloud_HidesNobodyForAThirdOfASecond()
        {
            EffectsRunner r = Runner;
            const int Clouds = 20, Side = 13;
            var puff = new List<Vector2>();
            All(() =>
            {
                foreach ((int frames, float most) in new[] { (20, 0.667f), (27, 0.5f) })
                {
                    var hidden = new float[Side * Side];
                    for (int c = 0; c < Clouds; c++)
                    {
                        int first = r.Bursts.Count;
                        Effects.BlastCloud(ctx.transform, new Vector3(0f, 1f, 9f), Vector3.back, new Vector3(0f, 1f, 9f));
                        EffectBurst b = r.Bursts[first];
                        for (int f = 0; f < frames; f++)
                            r.Tick(1.0 / 60.0);
                        b.Mesh.GetUVs(1, puff);
                        Vector3[] at = b.Mesh.vertices;
                        for (int i = 0; i < hidden.Length; i++)
                        {
                            var place = new Vector2(0.1f * (i % Side - Side / 2), 1f + 0.1f * (i / Side - Side / 2));
                            float through = 1f;
                            for (int k = 0; k < b.Amount; k++)
                            {
                                // (as the program draws a puff: WorldEffect.shader)
                                float soft = Mathf.Max(0f, 1f - ((Vector2)at[k * 8] - place).sqrMagnitude / (puff[k * 8].x * puff[k * 8].x));
                                through *= 1f - Effects.CLOUD_STONE.a * puff[k * 8].y * soft * soft;
                            }
                            hidden[i] += (1f - through) / Clouds;
                        }
                        for (int f = 0; f < 90; f++)
                            r.Tick(1.0 / 60.0);
                    }
                    Check(hidden.Max() < most && hidden.Max() > 0.05f, "after " + S(frames) + " pictures its thickest place hides " + S(hidden.Max()));
                }
            });
        }

        /// Dust, smoke and fire have no edges: each piece is a round puff that faces the camera (the program moves its eight corners out
        /// from its middle), grows, and thins out until nothing of it is left when its time is over, where a box went from one
        /// picture to the next. Its corners stand close round it: none of it is cut off, and a phone draws little that is empty.
        /// What is solid stays a box.
        [Test]
        public void DustSmokeAndFire_AreSoftPuffsThatGrowAndThinOut([Values] bool kept)
        {
            EffectsRunner r = RunnerThat(kept);
            var puff = new List<Vector2>();
            var uv = new List<Vector2>();
            All(() =>
            {
                foreach ((string call, int soft) in OwnMaterials.Keys.SelectMany(c => Enumerable.Range(0, OwnMaterials[c].Length)
                    .Where(i => IsSoft(c, i)).Select(i => (c, i))))
                {
                    int first = r.Bursts.Count;
                    Call(call);
                    List<EffectBurst> made = r.Bursts.Skip(first).ToList();
                    for (int i = 0; i < made.Count; i++)
                        Check(made[i].Puffs == IsSoft(call, i) && (int)made[i].Mesh.GetIndexCount(0) == made[i].Amount * (IsSoft(call, i) ? 18 : 36)
                            && made[i].Material.GetFloat("_Billboard") > 1.5f == IsSoft(call, i),
                            call + " burst " + S(i) + ": " + (IsSoft(call, i) ? "puffs, six triangles each" : "boxes"));
                    EffectBurst b = made[soft];
                    b.Mesh.GetUVs(0, uv);
                    int[] drawn = b.Mesh.GetIndices(0);
                    for (int k = 0; k < drawn.Length; k++)
                        Check(drawn[k] / 8 == k / 18, call + ": a puff is drawn by its own corners");
                    foreach (int of in new[] { 0, b.Amount - 1 })
                    {
                        // (from its middle, its radius 1)
                        Vector2 Out(int corner) => uv[of * 8 + corner % 8] * 2f - Vector2.one;
                        float area = 0f;
                        for (int k = of * 18; k < of * 18 + 18; k += 3)
                        {
                            Vector2 p = Out(drawn[k]), q = Out(drawn[k + 1]) - p, s = Out(drawn[k + 2]) - p;
                            area += Mathf.Abs(q.x * s.y - q.y * s.x) / 2f;
                        }
                        for (int c = 0; c < 8; c++)
                            Check(Mathf.Abs(((Out(c) + Out(c + 1)) / 2f).magnitude - 1f) < 1e-4f, call + ": the side after corner " + S(c) + " touches it");
                        Check(Mathf.Abs(area - 3.3137f) < 1e-3f, call + ": all of it is drawn, once: " + S(area));
                    }
                    const double frame = 1.0 / 60.0;
                    r.Tick(frame);                          // (made in a frame's process: that frame's tick passes it by)
                    float start = 0f, size = 0f, left = 1.0001f;
                    for (int frames = 0; b.Showing; frames++)
                    {
                        b.Mesh.GetUVs(1, puff);
                        Vector3[] at = b.Mesh.vertices;
                        Bounds box = b.Mesh.bounds;
                        if (frames == 0)
                        {
                            start = puff[0].x;
                            Check(puff[0].y > 0.99f, call + ": whole at first");
                        }
                        Check(puff[0].x > size && puff[0].y < left, call + " frame " + S(frames) + ": wider and thinner than before");
                        size = puff[0].x;
                        left = puff[0].y;
                        bool middles = true, within = true;
                        for (int k = 0; k < b.Amount * 8; k++)
                        {
                            Vector3 middle = GodotVec.ToUnity(b.GodotPosition(k / 8)), reach = Vector3.one * (puff[k].x - 1e-4f);
                            middles &= at[k] == middle && puff[k].x == puff[k / 8 * 8].x && puff[k].x > 0f && puff[k].y == left;
                            within &= box.Contains(middle - reach) && box.Contains(middle + reach);
                        }
                        Check(middles, call + " frame " + S(frames) + ": every corner at its puff's middle, with its radius");
                        Check(within, call + " frame " + S(frames) + ": all of it within the bounds");
                        r.Tick(frame);
                    }
                    double last = 1.0 - frame / b.Lifetime;
                    Check(left <= 1.0 - last * last + 1e-4, call + ": as good as gone in its last picture, " + S(left) + " is left");
                    Check(size > 1.6f * start, call + ": grown from " + S(start) + " to " + S(size));
                    for (int k = 0; k < 120; k++)
                        r.Tick(frame);                      // (its timer: freed or kept; the call's other bursts too)
                    Check(r.Bursts.Count == first, call + ": the runner let its bursts go");
                }
            });
        }

        /// A wall of sand bags comes up and breaks all along its width: its dust and its torn jute start all over it, evenly from one
        /// end to the other however few there are, where the Godot game's came out of one point in its middle. Everything else still
        /// starts at its burst's place.
        [Test]
        public void AWallsDustAndJute_StartAllAlongIt([Values(0, 3)] int level)
        {
            Effects.Configure(level, true);
            EffectsRunner r = Runner;
            Quaternion turned = GodotBasis.FromAxisAngle(Vector3.up, 0.7).ToUnity();
            Vector3 at = U(3f, 0f, -5f), along = turned * Vector3.right, through = turned * Vector3.forward;
            All(() =>
            {
                for (int k = 0; k < 2; k++)
                {
                    int first = r.Bursts.Count;
                    if (k == 0)
                        Effects.ShieldBreak(ctx.transform, at, turned);
                    else
                        Effects.ShieldForm(ctx.transform, at, turned);
                    foreach (EffectBurst b in r.Bursts.Skip(first))
                    {
                        string what = (k == 0 ? "break: " : "form: ") + b.Material.name + ": ";
                        Vector3 place = GodotVec.ToUnity(b.GodotOrigin);
                        // (the frame it was made in has moved each piece on its way already)
                        List<Vector3> starts = Enumerable.Range(0, b.Amount)
                            .Select(i => GodotVec.ToUnity(b.GodotPosition(i) - b.GodotVelocity(i) * (float)b.Time)).ToList();
                        if (b.Material.name == Boxes(Effects.WATER))
                        {
                            Check(starts.All(p => (p - place).magnitude < 1e-4f), what + "from its place");
                            continue;
                        }
                        List<float> side = starts.Select(p => Vector3.Dot(p - at, along)).ToList();
                        Check(side.Min() < -0.7f && side.Max() > 0.7f && side.Min() > -1.51f && side.Max() < 1.51f,
                            what + "from " + S(side.Min()) + " to " + S(side.Max()) + " m along the wall");
                        // (each in its own stretch of it: none crowds the middle)
                        side.Sort();
                        Check(Enumerable.Range(1, side.Count - 1).All(i => side[i] - side[i - 1] < 2f * 3f / side.Count + 1e-4f), what + "evenly");
                        Check(starts.All(p => Math.Abs(Vector3.Dot(p - place, through)) < 1e-4f), what + "in its plane");
                        Check(starts.All(p => p.y > 0f && p.y < 2f), what + "between the floor and its top");
                    }
                    for (int f = 0; f < 90; f++)
                        r.Tick(1.0 / 60.0);
                }
            });
        }

        /// The program draws a puff as the burst counts on: moved out in view space by its radius, its edge at nothing and its middle
        /// whole (Effects.PuffAlpha, its C# twin), times what is left of it.
        [Test]
        public void ThePuffsProgram_IsItsTwin()
        {
            string text = File.ReadAllText(Path.Combine(Application.dataPath, "WolfArena/Shaders/Resources/WorldEffect.shader"));
            Assert.That(text, Does.Match(@"if \(_Billboard > 1\.5\)\s*\{[^}]*input\.uv \* 2\.0 - 1\.0\) \* \(near > 0\.0 \? input\.puff\.x : 0\.0\);"), "out from the middle by the radius");
            string none = Effects.PUFF_NEAR_NONE.ToString("0.0", CultureInfo.InvariantCulture), all = Effects.PUFF_NEAR_ALL.ToString("0.0", CultureInfo.InvariantCulture);
            Assert.That(text, Does.Contain("float near = saturate((-positionVS.z - " + none + ") / (" + all + " - " + none + "));"), "thinner close before the camera");
            Assert.That(text, Does.Contain("output.left *= near;"), "and less of it is left there");
            Assert.That(text, Does.Match(@"float soft = saturate\(1\.0 - dot\(p, p\)\);\s*albedo\.a \*= soft \* soft \* input\.left;"), "soft to the edge, and thinner");
            Assert.That(Effects.PuffAlpha(new Vector2(0.5f, 0.5f)), Is.EqualTo(1f), "the middle");
            Assert.That(Effects.PuffAlpha(new Vector2(1f, 0.5f)), Is.Zero, "the edge");
            Assert.That(Effects.PuffAlpha(new Vector2(0f, 0f)), Is.Zero, "outside it");
            Assert.That(Effects.PuffAlpha(new Vector2(0.75f, 0.5f)), Is.EqualTo(0.5625f).Within(1e-6f), "half way");
            Assert.That(Effects.PuffNear(0.6f), Is.Zero, "nothing of it before the camera's glass");
            Assert.That(Effects.PuffNear(1.05f), Is.EqualTo(0.5f).Within(1e-5f), "half of it at a metre");
            Assert.That(Effects.PuffNear(1.5f), Is.EqualTo(1f).Within(1e-5f), "all of it from there on");
        }

        /// make_fx_dump.gd _bursts()'s calls, made with the port (Unity space).
        void Call(string name)
        {
            Transform c = ctx.transform;
            switch (name)
            {
                case "impact": Effects.Impact(c, U(1f, 1.2f, -3f), U(0f, 0f, 1f)); break;
                case "impact_floor": Effects.Impact(c, U(2f, 0f, -1f), U(0f, 1f, 0f)); break;
                case "hit_spark": Effects.HitSpark(c, U(0f, 1.3f, -5f), U(0.6f, 0f, 0.8f), false); break;
                case "hit_spark_head": Effects.HitSpark(c, U(0f, 1.7f, -5f), U(0f, 0f, 1f), true); break;
                case "shield_hit": Effects.ShieldHit(c, U(3f, 1f, -2f), U(-1f, 0f, 0f)); break;
                case "shield_break": Effects.ShieldBreak(c, U(3f, 0f, -2f)); break;
                case "shield_form":
                    // Transform3D(Basis(Vector3.UP, 0.7), Vector3(4, 0, -6))
                    Effects.ShieldForm(c, U(4f, 0f, -6f), GodotBasis.FromAxisAngle(Vector3.up, 0.7).ToUnity());
                    break;
                case "explosion": Effects.Explosion(c, U(-3f, 0.2f, -8f)); break;
                case "eliminated": Effects.Eliminated(c, U(5f, 0f, -9f)); break;
                default: throw new InvalidDataException("an unknown call " + name);
            }
        }

        [Test]
        public void Bursts_AreGodots([Values] bool kept)
        {
            EffectsRunner r = RunnerThat(kept);
            All(() =>
            {
                Dictionary<string, object> bursts = Obj(Golden["bursts"]);
                foreach (object e in Arr(bursts["calls"]))
                {
                    Dictionary<string, object> call = Obj(e);
                    string name = Str(call["call"]);
                    if (name == "explosion")
                        continue;
                    int first = r.Bursts.Count;
                    Call(name);
                    List<EffectBurst> made = r.Bursts.Skip(first).ToList();
                    List<object> want = Arr(call["bursts"]);
                    Check(made.Count == want.Count, name + ": " + S(made.Count) + " bursts, Godot's " + S(want.Count));
                    if (made.Count != want.Count)
                        continue;
                    for (int i = 0; i < want.Count; i++)
                    {
                        Dictionary<string, object> g = Obj(want[i]);
                        EffectBurst b = made[i];
                        string what = name + " burst " + S(i);
                        // the settings EffectBurst simulates, fixed by _burst()
                        Check(Bool(g["one_shot"]) && Num(g["explosiveness"]) == 1.0 && Num(g["randomness"]) == 0.0
                            && Num(g["lifetime_randomness"]) == 0.0 && !Bool(g["local_coords"]) && (int)Num(g["fixed_fps"]) == 0
                            && Num(g["flatness"]) == 0.0 && Bool(g["align_y"]) && !Bool(g["rotate_y"]) && !Bool(g["disable_z"])
                            && Nums(g["damping"]).All(d => d == 0.0) && Nums(g["angle"]).All(d => d == 0.0)
                            && (int)Num(g["emission_shape"]) == 0 && Col(g["color"]) == Color.white && Bool(g["emitting"]),
                            what + ": the settings EffectBurst simulates");
                        bool streaks = name.StartsWith("hit_spark", StringComparison.Ordinal);       // (the game's own: AHit_ThrowsStreaks)
                        Check(b.Streaks == streaks, what + ": streaks");
                        if (!streaks)
                        {
                            Check(b.Amount == (int)Num(g["amount"]), what + ": amount " + S(b.Amount) + ", Godot's " + S((int)Num(g["amount"])));
                            Near(b.Lifetime, Num(g["lifetime"]), what + ": lifetime", 1e-6);
                            NearV(b.Size, MeshSize(Str(g["mesh"])), what + ": the particle " + Str(g["mesh"]), 1e-6);
                            string material = BurstMaterial(name, i, Str(g["material"]));
                            Check(b.Material.name == material, what + ": the material " + b.Material.name + ", wanted " + material);
                        }
                        NearV(b.GodotDirection, V3(g["direction"]), what + ": direction", 1e-5);
                        Near(EffectBurst.SPREAD, Num(g["spread"]), what + ": spread", 1e-9);
                        double[] v = Nums(g["velocity"]), sc = Nums(g["scale"]);
                        if (!streaks)
                        {
                            Near(b.VelocityMin, v[0], what + ": initial_velocity_min", 1e-5);
                            Near(b.VelocityMax, v[1], what + ": initial_velocity_max", 1e-5);
                        }
                        Near(EffectBurst.SCALE_MIN, sc[0], what + ": scale_amount_min", 1e-6);
                        Near(EffectBurst.SCALE_MAX, sc[1], what + ": scale_amount_max", 1e-6);
                        NearV(b.GodotGravity, V3(g["gravity"]), what + ": gravity", 1e-6);
                        NearV(b.GodotOrigin, V3(g["position"]), what + ": its place", 1e-5);
                        Check(b.Node.layer == LayerOf(g["layers"]), what + ": the layer");
                        Check(b.Node.GetComponent<MeshRenderer>().shadowCastingMode == ShadowCastingMode.Off, what + ": no shadow");
                    }
                    double[] life = Lives(r, made.Select(b => b.Node).ToList());
                    for (int i = 0; i < want.Count; i++)
                        Freed(life[i], name.StartsWith("hit_spark", StringComparison.Ordinal) ? Effects.STREAK_S + 0.2 : Num(Obj(want[i])["life_s"]),
                            name + " burst " + S(i));
                    r.Tick(DT);
                    Check(r.Bursts.Count == first, name + ": the runner let its bursts go");
                }
                // each burst's size at particle_share 1, 0.5 and 0.25 (roundi: halves away from zero; 2 at least)
                double[] shares = { 1.0, 0.5, 0.25 };
                foreach (object e in Arr(bursts["amounts"]))
                {
                    double[] row = Nums(e);
                    for (int k = 0; k < 3; k++)
                    {
                        Effects.ParticleShare = shares[k];
                        EffectBurst b = Effects.Burst(r, Vector3.zero, Vector3.up, Color.white, (int)row[0], 1f, 0.05f, 0.1f);
                        Check(b.Amount == (int)row[k + 1], S((int)row[0]) + " particles at " + S(shares[k]) + ": " + S(b.Amount)
                            + ", Godot's " + S((int)row[k + 1]));
                        Effects.Free(b.Node);
                    }
                }
                Effects.ParticleShare = 1.0;
                r.Tick(DT);
            });
        }

        /// The port's particles against the bounds Godot's own CPUParticles3D fills with _burst()'s settings: per probe
        /// 4000 particles stepped 1 ms at a time, and the box around every particle's box (Godot's capture_aabb holds
        /// them) at frames 100 and 250; the difference over the 0.15 s between cancels where the box sits and the
        /// particles' own size, and leaves the bounds of the velocities (with gravity, its pull too). The extremes of
        /// 4000 random particles change from draw to draw (Godot's draws are seeded, the port's too): in 200 pairs of
        /// draws of the emission's formula the two were up to 0.02 m/s apart at 1 m/s, and up to 0.35 m/s on the probe at
        /// 2.5 .. 5 m/s (its low upward and its sideways bounds need three random numbers to line up), so within 0.03
        /// and 0.35 there; a wrong speed range (velocity_min or _max alone) moves a bound by 0.7 m/s or more.
        [Test]
        public void Emission_FillsGodotsBounds()
        {
            EffectsRunner r = Runner;
            Material mat = Effects.Mat(Color.white);
            All(() =>
            {
                foreach (object e in Arr(Golden["emission"]))
                {
                    Dictionary<string, object> p = Obj(e);
                    string probe = Str(p["probe"]);
                    double[] v = Nums(p["velocity"]);
                    // emitted where it stands, as Godot's (make_fx_dump.gd, as _burst(): emitting once placed)
                    var b = new EffectBurst(r.transform, V3(p["origin"]), V3(p["direction"]), mat, (int)Num(p["amount"]),
                        (float)v[0], (float)v[1], new Vector3(0.01f, 0.01f, 0.03f), 10.0, (float)Num(p["gravity"]),
                        V3(p["origin"]));
                    var rng = new System.Random(4000);
                    Func<float> randf = () => (float)rng.NextDouble();
                    var lo = new Dictionary<int, Vector3>();
                    var hi = new Dictionary<int, Vector3>();
                    for (int f = 1; f <= 250; f++)
                    {
                        b.Step(DT, randf);
                        if (f != 100 && f != 250)
                            continue;
                        Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
                        foreach (Vector3 u in b.Mesh.vertices)
                        {
                            Vector3 g = GodotVec.ToGodot(u);
                            min = Vector3.Min(min, g);
                            max = Vector3.Max(max, g);
                        }
                        lo[f] = min;
                        hi[f] = max;
                    }
                    var rows = new Dictionary<int, (Vector3 lo, Vector3 hi)>();
                    foreach (object row in Arr(p["aabb"]))
                    {
                        List<object> a = Arr(row);
                        rows[(int)Num(a[0])] = (V3(a[1]), V3(a[2]));
                    }
                    Vector3 wantLo = (rows[250].lo - rows[100].lo) / 0.15f, wantHi = (rows[250].hi - rows[100].hi) / 0.15f;
                    Vector3 gotLo = (lo[250] - lo[100]) / 0.15f, gotHi = (hi[250] - hi[100]) / 0.15f;
                    double tol = probe == "speeds" ? 0.35 : 0.03;
                    for (int k = 0; k < 3; k++)
                    {
                        Near(gotLo[k], wantLo[k], probe + ": the low bound on axis " + S(k), tol);
                        Near(gotHi[k], wantHi[k], probe + ": the high bound on axis " + S(k), tol);
                    }
                    b.Dispose();
                    UnityEngine.Object.DestroyImmediate(b.Node);
                }
            });
        }

        // ---------------------------------------------------------------- bullet holes

        [Test]
        public void BulletHoles_AreGodots()
        {
            Dictionary<string, object> h = Obj(Golden["holes"]);
            EffectsRunner r = Runner;
            foreach (object e in Arr(h["impacts"]))
            {
                List<object> a = Arr(e);
                Effects.Impact(ctx.transform, U(a[0]), U(a[1]));
            }
            All(() =>
            {
                GameObject layer = r.Holes;
                Check(layer != null && layer.name == Str(h["name"]) && layer.transform.parent == r.transform,
                    "one layer \"BulletHoles\" under the scene's runner");
                if (layer == null)
                    return;
                Check(layer.layer == LayerOf(h["layers"]), "the holes' layer");
                MeshRenderer mr = layer.GetComponent<MeshRenderer>();
                Check(mr.shadowCastingMode == ShadowCastingMode.Off && (int)Num(h["cast_shadow"]) == 0, "no shadow");
                Check((int)Num(h["instance_count"]) == Effects.MAX_HOLES, "MAX_HOLES slots");
                Check(Effects.HoleCount(ctx.transform) == (int)Num(h["hole_count"]), "hole_count() " + S(Effects.HoleCount(ctx.transform)));
                Check(r.NextHole == (int)Num(h["next"]), "the next slot " + S(r.NextHole) + ", Godot's " + S((int)Num(h["next"])));
                // every slot, and the quad drawn there (Godot's QuadMesh of 0.07 m under the slot's transform)
                Vector3 quad = MeshSize(Str(h["mesh"]));
                Vector3[] verts = layer.GetComponent<MeshFilter>().sharedMesh.vertices;
                List<object> slots = Arr(h["slots"]);
                for (int i = 0; i < slots.Count; i++)
                {
                    NearM(r.HoleSlot(i), Xform(slots[i]), "slot " + S(i), 1e-5);
                    Dictionary<string, object> x = Obj(slots[i]);
                    Vector3 o = V3(x["origin"]), bx = V3(x["x"]), by = V3(x["y"]);
                    var corners = new[] { new Vector2(-1f, 1f), new Vector2(1f, 1f), new Vector2(1f, -1f), new Vector2(-1f, -1f) };
                    for (int c = 0; c < 4; c++)
                        NearV(verts[i * 4 + c], GodotVec.ToUnity(o + bx * (corners[c].x * quad.x * 0.5f) + by * (corners[c].y * quad.y * 0.5f)),
                            "slot " + S(i) + " corner " + S(c), 1e-5);
                }
                // the material: a StandardMaterial3D lit like the surface, alpha, roughness 1 (the map's shader)
                Dictionary<string, object> gm = Obj(h["material"]);
                Material m = mr.sharedMaterial;
                Check(m.shader.name == MapMaterials.LoadShader(MapMaterials.MapShader).name, "the map's shader");
                Check((int)Num(gm["shading_mode"]) == 1 && m.GetFloat("_Unshaded") == 0f, "lit");
                Check((int)Num(gm["transparency"]) == 1 && m.renderQueue == (int)RenderQueue.Transparent
                    && (int)m.GetFloat("_DstBlend") == (int)BlendMode.OneMinusSrcAlpha && m.GetFloat("_ZWrite") == 0f, "alpha, no depth writes");
                Check((int)Num(gm["cull_mode"]) == 0 && (int)m.GetFloat("_Cull") == (int)CullMode.Back, "its back culled");
                Near(m.GetFloat("_Roughness"), Num(gm["roughness"]), "roughness", 1e-6);
                Near(m.GetFloat("_Metallic"), Num(gm["metallic"]), "metallic", 1e-6);
                Near(m.GetFloat("_Specular"), Num(gm["specular"]), "specular", 1e-6);
                Color albedo = Col(gm["albedo"]);
                Check((Color)m.GetVector("_BaseColor") == albedo, "albedo white");
                // the texture, drawn in code: every byte, its mipmaps too
                Dictionary<string, object> gt = Obj(h["texture"]);
                var tex = m.GetTexture("_BaseMap") as Texture2D;
                Check(tex != null && tex.width == (int)Num(gt["width"]) && tex.height == (int)Num(gt["height"]), "the texture's size");
                Check(tex != null && tex.mipmapCount == (int)Num(gt["mipmaps"]) + 1, "its mipmaps");
                Check(tex != null && tex.format == TextureFormat.RGBA32 && (int)Num(gt["format"]) == 5, "RGBA, 8 bits a channel");
                Check(tex != null && tex.filterMode == FilterMode.Trilinear && (int)Num(gm["texture_filter"]) == 3, "linear, between mipmaps too");
                Check(tex != null && tex.isDataSRGB, "sRGB, as an albedo texture");
                string hex = string.Concat(Effects.HoleTextureBytes().Select(b => b.ToString("x2", CultureInfo.InvariantCulture)));
                Check(hex == Str(gt["hex"]), "the texture's bytes (" + S(hex.Length / 2) + " bytes, Godot's " + S(Str(gt["hex"]).Length / 2) + ")");
                Check(Math.Abs(Num(Obj(h["timer"])["wait_time"]) - 1.0) < 1e-9 && !Bool(Obj(h["timer"])["one_shot"]), "a repeating 1 s timer");
            });
        }

        /// _clear_old_holes(): hole 3 aged as the golden ages it (the others new): cleared or kept as Godot; the rule's
        /// edge as effects.gd writes it (older than HOLE_LIFE_S: 12000 ms kept, 12001 cleared); the runner's 1 s timer.
        [Test]
        public void BulletHoles_ClearAsGodot()
        {
            Dictionary<string, object> h = Obj(Golden["holes"]);
            EffectsRunner r = Runner;
            void AgeHole3(long age)
            {
                for (int k = 0; k < Effects.MAX_HOLES; k++)
                {
                    long born = r.Holes != null && r.NextHole == 3 ? now - age : now;
                    Effects.TicksMsec = () => born;
                    Effects.Impact(ctx.transform, U(0.1f * k, 1f, -3f), U(0f, 0f, 1f));
                }
                Effects.TicksMsec = () => now;
            }
            List<int> Cleared()
            {
                var gone = new List<int>();
                for (int i = 0; i < Effects.MAX_HOLES; i++)
                    if (r.HoleSlot(i).m13 == Effects.HIDDEN_HOLE_ORIGIN.y && r.HoleSlot(i).GetColumn(0) == Vector4.zero)
                        gone.Add(i);
                return gone;
            }
            All(() =>
            {
                foreach (object e in Arr(h["clear"]))
                {
                    Dictionary<string, object> c = Obj(e);
                    long age = (long)Num(c["age_ms"]);
                    AgeHole3(age);
                    Effects.ClearOldHoles(r);
                    List<int> want = Arr(c["cleared"]).Select(x => (int)Num(x)).ToList();
                    Check(Cleared().SequenceEqual(want), "hole 3 " + S(age) + " ms old: cleared [" + string.Join(", ", Cleared())
                        + "], Godot's [" + string.Join(", ", want) + "]");
                    Check(Effects.HoleCount(ctx.transform) == (int)Num(c["hole_count"]), "hole_count() with hole 3 " + S(age) + " ms old");
                    if (want.Contains(3))
                        NearM(r.HoleSlot(3), Xform(c["slot3"]), "slot 3 emptied (HIDDEN_HOLE) at " + S(age) + " ms", 1e-5);
                }
                AgeHole3(12000);
                Effects.ClearOldHoles(r);
                Check(Cleared().Count == 0, "12000 ms old: kept (more than HOLE_LIFE_S goes)");
                AgeHole3(12001);
                Effects.ClearOldHoles(r);
                Check(Cleared().SequenceEqual(new[] { 3 }), "12001 ms old: cleared");
                // the Timer: every second of game time (not before)
                AgeHole3(13000);
                r.Tick(0.999f);
                int before = Effects.HoleCount(ctx.transform);
                r.Tick(0.002f);
                Check(before == Effects.MAX_HOLES && Effects.HoleCount(ctx.transform) == Effects.MAX_HOLES - 1,
                    "the runner clears the old holes once a second (" + S(before) + " before the second, "
                    + S(Effects.HoleCount(ctx.transform)) + " after)");
            });
        }

        /// tests/anim_check.gd _check_bullet_holes: the bullet holes are one layer (one draw call), the newest MAX_HOLES
        /// kept, no hole a node of its own.
        [Test]
        public void BulletHoles_ShareOneLayer()
        {
            for (int i = 0; i < Effects.MAX_HOLES + 15; i++)
                Effects.Impact(ctx.transform, ctx.transform.position + new Vector3(0.1f * i, 1.0f, 3.0f), U(0f, 0f, 1f));
            EffectsRunner r = Runner;
            int layers = 0, single = 0;
            Material hole = Effects.HoleMaterial();
            foreach (Transform c in r.transform)
            {
                layers += c.name.StartsWith("BulletHoles", StringComparison.Ordinal) ? 1 : 0;
                var mr = c.GetComponent<MeshRenderer>();
                single += mr != null && mr.sharedMaterial == hole && c.gameObject != r.Holes ? 1 : 0;
            }
            Assert.IsTrue(layers == 1 && single == 0 && Effects.HoleCount(ctx.transform) == Effects.MAX_HOLES,
                "bullet holes share one mesh, the newest " + S(Effects.MAX_HOLES) + " kept (" + S(layers) + " layers, " + S(single)
                + " alone, " + S(Effects.HoleCount(ctx.transform)) + " holes)");
            Assert.AreEqual(Effects.MAX_HOLES * 4, r.Holes.GetComponent<MeshFilter>().sharedMesh.vertexCount, "one quad a slot");
        }

        // ---------------------------------------------------------------- the hit splash

        /// The player's own hit is a soft round glow and no red blot: marigold on a body, vermilion on a head, 50 to 95 cm wide in a
        /// sixth of a second and whole for the first third of it, over everything (as the Godot game's sprite), one of eight sprites in
        /// turn: a shotgun has as many pellets.
        [Test]
        public void HitSplash_IsAGlow([Values] bool kept)
        {
            Dictionary<string, object> sprite = Obj(Obj(Golden["splash"])["sprite"]);
            Assert.That(WolfArena.Core.Rules.Combat.Weapons.DEFS.Values.Max(w => w.Pellets), Is.LessThanOrEqualTo(Effects.SPLASH_POOL), "a sprite for each pellet of a shot");
            EffectsRunner r = RunnerThat(kept);
            All(() =>
            {
                // the pool: two more splashes than sprites, the sprite each uses (by its place)
                var used = new List<GameObject>();
                var order = new List<int>();
                for (int i = 0; i < Effects.SPLASH_POOL + 2; i++)
                {
                    Vector3 at = U(0.1f * i, 1.2f, -4f);
                    Effects.HitSplash(ctx.transform, at, i % 2 == 1);
                    GameObject sp = null;
                    foreach (Transform c in r.transform)
                        if (c.name == "HitSplash" && (c.position - at).magnitude < 1e-5f)
                            sp = c.gameObject;
                    Check(sp != null, "splash " + S(i) + " used a sprite");
                    if (sp == null)
                        continue;
                    if (!used.Contains(sp))
                        used.Add(sp);
                    order.Add(used.IndexOf(sp));
                }
                Check(order.SequenceEqual(Enumerable.Range(0, Effects.SPLASH_POOL + 2).Select(i => i % Effects.SPLASH_POOL)), "the sprites in turn: ["
                    + string.Join(", ", order) + "]");
                // the sprite: a billboard, unshaded, no depth test, after the other transparent surfaces (render_priority 2), mixed, no
                // shadow, as Godot's; its picture is the glow, white, so that its colour is the hit's
                MeshRenderer mr = used[0].GetComponent<MeshRenderer>();
                Material m = mr.sharedMaterial;
                Check(m.GetTexture("_BaseMap") == Effects.GlowTex && Effects.GlowTex != null, "the glow's picture");
                Check(Num(sprite["billboard"]) == 1 && m.GetFloat("_Billboard") == 1f, "a billboard");
                Check(!Bool(sprite["shaded"]) && m.shader.name == "WolfArena/World Effect", "unshaded");
                Check(Bool(sprite["no_depth_test"]) && (int)m.GetFloat("_ZTest") == (int)CompareFunction.Always, "no depth test");
                Check(m.renderQueue == (int)RenderQueue.Transparent + (int)Num(sprite["render_priority"]), "render_priority 2");
                Check(Bool(sprite["transparent"]) && !Effects.Adds(m), "mixed (alpha)");
                Check(mr.shadowCastingMode == ShadowCastingMode.Off && used[0].layer == LayerOf(sprite["layers"]), "no shadow, the layer");
                // body and head, from the first to the last (the runner's steps are 1 ms)
                foreach (bool head in new[] { false, true })
                {
                    Vector3 at = U(head ? 3f : 2f, 1.2f, -4f);
                    Effects.HitSplash(ctx.transform, at, head);
                    GameObject sp = used.First(u => (u.transform.position - at).magnitude < 1e-5f);
                    float Wide() => sp.GetComponent<MeshFilter>().sharedMesh.bounds.size.x * sp.transform.lossyScale.x;
                    Color c = Effects.Modulate(sp), want = head ? Effects.HEAD_EDGE : Effects.HIT_EDGE;
                    Near(Wide(), 0.5, "its first width", 1e-4);
                    Check(sp.activeSelf && Mathf.Abs(c.r - want.r) + Mathf.Abs(c.g - want.g) + Mathf.Abs(c.b - want.b) < 1e-4f && c.a == 1f, "its colour " + c);
                    for (int f = 0; f < 50; f++)
                        r.Tick(DT);
                    Near(Effects.Modulate(sp).a, 1.0, "all of it is left after a third of its time", 1e-3);
                    for (int f = 0; f < 30; f++)
                        r.Tick(DT);
                    Near(Wide(), 0.5 + 0.45 * 0.75, "half way", 5e-3);
                    Near(Effects.Modulate(sp).a, 0.865, "a little less of it", 0.02);
                    for (int f = 0; f < 79; f++)
                        r.Tick(DT);
                    Check(sp.activeSelf && Effects.Modulate(sp).a < 0.01f, "seen to its end");
                    Near(Wide(), 0.95, "its last width", 5e-3);
                    for (int f = 0; f < 3; f++)
                        r.Tick(DT);
                    Check(!sp.activeSelf, "gone after 0.16 s");
                }
            });
        }

        /// A hit on somebody throws long bright streaks and no small red bits: ten off a body with a marigold edge, fourteen off a head with
        /// a vermilion one, both with a cream middle, drawn over the picture and not added to it; on LOW, which draws half of a burst, eight
        /// and ten. Most of them fly across his way of looking and not at him. Only the player's own hit has the glow.
        [Test]
        public void AHit_ThrowsStreaks([Values] bool kept)
        {
            EffectsRunner r = RunnerThat(kept);
            int across = 0, thrown = 0;
            All(() =>
            {
                foreach (double share in new[] { 1.0, 0.5 })
                    foreach (bool head in new[] { false, true })
                    {
                        Effects.ParticleShare = share;
                        string what = (head ? "a head's" : "a body's") + " at " + S(share);
                        int first = r.Bursts.Count;
                        Effects.HitSpark(ctx.transform, U(0f, 1.3f, -5f), U(0f, 0f, 1f), head, false);
                        Check(r.Bursts.Count == first + 1 && !r.SplashSprites.Any(s => s.activeSelf), what + ": one burst, no glow");
                        EffectBurst b = r.Bursts[first];
                        Check(b.Streaks && !b.Puffs && b.Amount == (share == 1.0 ? head ? 14 : 10 : head ? 10 : 8), what + ": " + S(b.Amount) + " streaks");
                        Check(b.Size == new Vector3(0.02f, 0.26f, 0.02f) && b.Lifetime == 0.19 && b.VelocityMax == 5f, what + ": thin, long, fast, short");
                        Material m = b.Material;
                        Vector4 core = m.GetVector("_BaseColor"), edge = m.GetVector("_Modulate");
                        Color want = head ? Effects.HEAD_EDGE : Effects.HIT_EDGE;
                        Check(!Effects.Adds(m) && m.GetFloat("_Billboard") == 5f && (int)m.GetFloat("_ZTest") == (int)CompareFunction.LessEqual, what + ": drawn over, behind walls not");
                        Check((core - (Vector4)Effects.STREAK_CORE).magnitude < 1e-5f && (edge - (Vector4)want).magnitude < 1e-5f, what + ": its colours " + core + " " + edge);
                        // every streak lies along its way, its corners on its middle line, and it burns down
                        var at = new List<Vector3>();
                        var way = new List<Vector2>();
                        float Longest()
                        {
                            float longest = 0f;
                            b.Mesh.GetVertices(at);
                            b.Mesh.GetUVs(1, way);
                            for (int i = 0; i < b.Amount; i++)
                            {
                                Vector3 fly = GodotVec.ToUnity(b.GodotVelocity(i)).normalized, middle = GodotVec.ToUnity(b.GodotPosition(i));
                                for (int c = i * 8; c < i * 8 + 8; c++)
                                {
                                    Check((EffectBurst.WayOf(way[c]) - fly).magnitude < 1e-3f, what + ": streak " + S(i) + " knows its way");
                                    Check(Vector3.Cross(at[c] - middle, fly).magnitude < 1e-4f, what + ": streak " + S(i) + " lies along it");
                                    longest = Mathf.Max(longest, 2f * (at[c] - middle).magnitude);
                                }
                                Check(b.Mesh.bounds.Contains(middle), what + ": inside its bounds");
                            }
                            return longest;
                        }
                        float new_ = Longest();
                        for (int i = 0; i < b.Amount; i++, thrown++)
                            if (Mathf.Abs(GodotVec.ToUnity(b.GodotVelocity(i)).normalized.z) < 0.6f)
                                across++;
                        for (int f = 0; f < 120; f++)
                            r.Tick(DT);
                        float old = Longest();
                        Check(new_ > 0.156f && new_ < 0.32f && old < 0.7f * new_, what + ": " + S(new_) + " m long at first, then " + S(old));
                        for (int f = 0; f < 80; f++)
                            r.Tick(DT);
                        Check(!b.Showing, what + ": over");
                        for (int f = 0; f < 220; f++)
                            r.Tick(DT);
                    }
                Check(thrown == 42 && across > 28, S(across) + " of " + S(thrown) + " fly across his way of looking");
                Effects.ParticleShare = 1.0;
                Effects.HitSpark(ctx.transform, U(0f, 1.3f, -5f), U(0f, 0f, 1f), false, true);
                Check(r.SplashSprites.Count(s => s.activeSelf) == 1, "the player's own hit has its glow");
                Check(r.Bursts[r.Bursts.Count - 1].Material.renderQueue > r.SplashSprites[0].GetComponent<MeshRenderer>().sharedMaterial.renderQueue, "and its streaks fly over it");
            });
        }

        /// Every direction comes back out of the two numbers a streak's corner has for it; and the program opens them and turns the
        /// strip to the camera as counted on, never thinner than four lines of a picture 960 high.
        [Test]
        public void TheStreaksProgram_KnowsTheirWay()
        {
            var rng = new System.Random(5);
            for (int i = 0; i < 2000; i++)
            {
                var d = new Vector3((float)rng.NextDouble() * 2f - 1f, (float)rng.NextDouble() * 2f - 1f, i % 9 == 0 ? 0f : (float)rng.NextDouble() * 2f - 1f);
                if (d.magnitude < 0.01f)
                    continue;
                Assert.That((EffectBurst.WayOf(EffectBurst.Way(d)) - d.normalized).magnitude, Is.LessThan(1e-4f), d.ToString("F4"));
            }
            foreach (Vector3 d in new[] { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back })
                Assert.That((EffectBurst.WayOf(EffectBurst.Way(d)) - d).magnitude, Is.LessThan(1e-5f), d.ToString());
            string text = File.ReadAllText(Path.Combine(Application.dataPath, "WolfArena/Shaders/Resources/WorldEffect.shader"));
            Assert.That(text, Does.Contain("float3 way = float3(input.puff, 1.0 - abs(input.puff.x) - abs(input.puff.y));"));
            Assert.That(text, Does.Contain("way.xy = (1.0 - abs(way.yx)) * float2(way.x < 0.0 ? -1.0 : 1.0, way.y < 0.0 ? -1.0 : 1.0);"));
            Assert.That(text, Does.Contain("max(" + Effects.STREAK_WIDE.ToString("0.000", CultureInfo.InvariantCulture) + ", "
                + Effects.STREAK_LEAST_PX.ToString("0.0", CultureInfo.InvariantCulture) + " * px)"), "how wide");
        }

        // ---------------------------------------------------------------- explosion, impact_kind, warm_up

        /// An explosion in its order: a flash (its light on the floor and a white ball), fire and sparks with it, smoke as the fire goes; a
        /// dark mark stays on the floor and goes in its last second. Fewer pieces than the Godot game's 78, and on LOW half of the fire
        /// and the sparks, with eight puffs of smoke.
        [Test]
        public void AnExplosion_FlashesBurnsSmokesAndLeavesAMark([Values] bool kept)
        {
            EffectsRunner r = RunnerThat(kept);
            GameObject floor = Slab(new Vector3(0f, -0.5f, 5f), new Vector3(20f, 1f, 20f));
            try
            {
                All(() =>
                {
                    foreach (double share in new[] { 1.0, 0.5 })
                    {
                        Effects.ParticleShare = share;
                        int first = r.Bursts.Count;
                        List<GameObject> before = Nodes(r);
                        Effects.Explosion(ctx.transform, new Vector3(1f, 0.1f, 5f));
                        List<EffectBurst> b = r.Bursts.Skip(first).ToList();
                        Check(b.Select(x => x.Amount).SequenceEqual(share == 1.0 ? new[] { 1, 14, 14, 12, 8 } : new[] { 1, 7, 7, 8, 4 }),
                            "at " + S(share) + ": " + string.Join(", ", b.Select(x => x.Amount)) + " pieces");
                        Check(b.Sum(x => x.Amount) < 78 * share, "fewer than there were");
                        EffectBurst ball = b[0], flame = b[1], fire = b[2], smoke = b[3], sparks = b[4];
                        Check(b.Take(4).All(x => x.Puffs) && sparks.Streaks && b.All(x => !Effects.Adds(x.Material)), "soft puffs and streaks, drawn over the picture");
                        int[] drawn = new[] { smoke, flame, fire, ball, sparks }.Select(x => x.Material.renderQueue).ToArray();
                        Check(drawn.Zip(drawn.Skip(1), (x, y) => x < y).All(x => x), "the white ball over the fire, the fire over the smoke, the sparks over all: " + string.Join(", ", drawn));
                        // what a phone has to paint for it: less than for the 40, 20 and 18 puffs it was
                        double paint = b.Take(4).Sum(x => x.Amount * (double)x.Size.x * x.Size.x), was = (40 * 0.12 * 0.12 + 20 * 0.25 * 0.25 + 18 * 0.6 * 0.6) * share;
                        Check(paint < was, "less to paint: " + S(Math.Round(paint, 2)) + ", it was " + S(Math.Round(was, 2)));
                        List<GameObject> made = Added(r, before);
                        GameObject lit = made.FirstOrDefault(g => g.name == "BlastLight"), burn = made.FirstOrDefault(g => g.name == "Burn");
                        Check(lit != null && burn != null, "a light on the floor and a mark");
                        if (lit == null || burn == null)
                            return;
                        foreach ((GameObject g, float wide) in new[] { (lit, Effects.BLAST_LIGHT_M), (burn, Effects.BURN_M) })
                        {
                            Bounds at = g.GetComponent<MeshRenderer>().bounds;
                            Check(Mathf.Abs(at.center.y - 0.012f) < 1e-4f && at.size.y < 1e-3f && Mathf.Abs(at.center.x - 1f) < 0.1f * wide, g.name + ": flat on the floor under it");
                            Check(g.transform.localScale.x == wide && at.size.x > 0.85f * wide && at.size.x < 1.5f * wide, g.name + ": " + S(at.size.x) + " m wide");
                        }
                        Check(Effects.Adds(lit.GetComponent<MeshRenderer>().sharedMaterial) && !Effects.Adds(burn.GetComponent<MeshRenderer>().sharedMaterial), "light, and dark");
                        double t = 0.0;
                        void To(double s)
                        {
                            while (t < s - 1e-9)
                            {
                                r.Tick(DT);
                                t += DT;
                            }
                        }
                        bool Seen(GameObject g) => g != null && g.activeSelf;
                        To(0.05);
                        Check(Seen(lit) && ball.Showing && flame.Showing && fire.Showing && sparks.Showing && !smoke.Showing, "first the flash and the fire, no smoke yet");
                        To(0.09);
                        Check(!Seen(lit) && ball.Showing, "the light on the floor is a flash");
                        To(0.19);
                        Check(!ball.Showing && flame.Showing && smoke.Showing, "then the ball is gone and the smoke comes");
                        To(0.55);
                        Check(!flame.Showing && !fire.Showing && !sparks.Showing && smoke.Showing, "then there is smoke alone");
                        To(1.5);
                        Check(!smoke.Showing && Seen(burn), "then the mark alone");
                        while (t < 10.8)
                        {
                            r.Tick(0.05);
                            t += 0.05;
                        }
                        Check(Seen(burn) && Effects.Modulate(burn).a > 0.99f, "for ten seconds and more");
                        for (int i = 0; i < 14; i++, t += 0.05)
                            r.Tick(0.05);
                        Check(Seen(burn) && Effects.Modulate(burn).a < 0.7f, "and then it goes");
                        for (int i = 0; i < 20; i++)
                            r.Tick(0.05);
                        Check(!Seen(burn) && r.Bursts.Count == first, "all of it is over");
                    }
                });
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(floor);
            }
        }

        /// The mark is no wider than what it lies on, and there is none of an explosion in the air; that lights the floor under it all the
        /// same, if it is not too high over it.
        [Test]
        public void ItsMark_StaysOnWhatItLiesOn()
        {
            EffectsRunner r = Runner;
            GameObject floor = Slab(new Vector3(0f, -0.5f, 5f), new Vector3(20f, 1f, 20f)), crate = Slab(new Vector3(4f, 0.6f, 5f), Vector3.one * 1.2f),
                rail = Slab(new Vector3(-4f, 0.6f, 5f), new Vector3(0.2f, 1.2f, 3f));
            try
            {
                All(() =>
                {
                    foreach ((Vector3 at, float mark, bool lit, string what) in new[]
                    {
                        (new Vector3(4.2f, 1.3f, 5f), 0.8f, true, "on a crate"), (new Vector3(-4f, 1.3f, 5f), 0f, true, "on a rail"),
                        (new Vector3(0f, 2f, 5f), 0f, true, "in the air"), (new Vector3(0f, 5f, 5f), 0f, false, "high in the air"),
                    })
                    {
                        List<GameObject> before = Nodes(r);
                        Effects.Explosion(ctx.transform, at);
                        List<GameObject> made = Added(r, before);
                        GameObject burn = made.FirstOrDefault(g => g.name == "Burn");
                        Near(burn != null ? burn.transform.localScale.x : 0f, mark, what + ": how wide its mark is", 1e-3);
                        Check(made.Any(g => g.name == "BlastLight") == lit, what + ": its light on the floor");
                    }
                });
            }
            finally
            {
                foreach (GameObject g in new[] { floor, crate, rail })
                    UnityEngine.Object.DestroyImmediate(g);
            }
        }

        /// The flood is water: a bullet into it throws up drops and a splash where it goes in, and no dust, and leaves no hole; the shots of
        /// a fast gun make one splash in 70 ms. An explosion throws it up high and leaves no mark. On a crate over it all is as on dry
        /// ground.
        [Test]
        public void TheFlood_IsHitAsWater()
        {
            EffectsRunner r = Runner;
            GameObject floor = Slab(new Vector3(0f, -0.5f, 0f), new Vector3(40f, 1f, 30f));
            WaterSurface water = WaterSurface.Build(r.transform, WaterGround.Of(null, WaterSurface.LEVEL, new Rect(-20f, -15f, 40f, 30f)));
            try
            {
                water.Place(Vector3.zero, 3f);
                water.Drawn = true;
                float[] Splashes()
                {
                    water.Frame(0.001f);
                    return Shader.GetGlobalVectorArray(WaterSurface.SpotsId).Skip(WaterSurface.PEOPLE).Where(s => s.w > 0f).Select(s => s.w / 0.3f).ToArray();
                }
                All(() =>
                {
                    int first = r.Bursts.Count, hole = r.NextHole;
                    Effects.Impact(ctx.transform, new Vector3(1f, 0f, 0f), Vector3.up, new Vector3(-9f, 1.3f, 0f));
                    Check(r.NextHole == hole + 1 && r.Bursts.Count == first + 2 && Splashes().Length == 0, "inside the dry circle: chips, dust and a hole");
                    foreach (double share in new[] { 1.0, 0.5 })
                    {
                        Effects.ParticleShare = share;
                        first = r.Bursts.Count;
                        now += 1000;
                        Effects.Impact(ctx.transform, new Vector3(10f, 0f, 0f), Vector3.up, new Vector3(-3f, 1.3f, 0f));
                        Check(r.NextHole == hole + 1 && r.Bursts.Count == first + 1, "in the flood: no hole, no dust");
                        EffectBurst drops = r.Bursts[first];
                        Check(drops.Puffs && drops.Amount == (share == 1.0 ? 5 : 4) && drops.Material.name == Puffs(Effects.WATER), "drops: " + S(drops.Amount));
                        Check(drops.Size.x >= 0.12f && drops.VelocityMax > 3f, "big and high enough to be seen from ten metres");
                        NearV(GodotVec.ToUnity(drops.GodotEmittedAt), new Vector3(10f - 13f * WaterSurface.LEVEL / 1.3f, WaterSurface.LEVEL, 0f), "where the shot goes in", 1e-3);
                    }
                    Effects.ParticleShare = 1.0;
                    float[] seen = Splashes();
                    Check(seen.Length == 2 && seen.All(s => Mathf.Abs(s - Effects.SHOT_SPLASH) < 1e-3f), "a small splash for each of the two: " + string.Join(", ", seen));
                    now += 1000;
                    for (int i = 0; i < 4; i++, now += 35)
                        Effects.Impact(ctx.transform, new Vector3(8f + i, 0f, 0f), Vector3.up);
                    Check(Splashes().Length == 3 + 1, "four shots in a tenth of a second: two splashes more, " + S(Splashes().Length));
                    NearV(GodotVec.ToUnity(r.Bursts[r.Bursts.Count - 1].GodotEmittedAt), new Vector3(11f, WaterSurface.LEVEL, 0f), "no shot known: straight up", 1e-4);

                    first = r.Bursts.Count;
                    List<GameObject> before = Nodes(r);
                    Effects.Explosion(ctx.transform, new Vector3(12f, 0.05f, 4f));
                    List<EffectBurst> b = r.Bursts.Skip(first).ToList();
                    Check(b[0].Material.name == Puffs(Effects.WATER) && b.Sum(x => x.Amount) < 78, "it throws up water: " + S(b.Sum(x => x.Amount)) + " pieces in all");
                    Check(b.Count(x => x.Material.renderQueue > b[0].Material.renderQueue) == 2, "over the fire, under the white ball and the sparks");
                    List<GameObject> made = Added(r, before);
                    Check(made.All(g => g.name != "Burn") && made.Any(g => g.name == "BlastLight" && Mathf.Abs(g.transform.position.y - WaterSurface.LEVEL - 0.012f) < 1e-4f),
                        "no mark, and its light on the water");
                    Check(Splashes().Any(s => Mathf.Abs(s - Effects.BLAST_SPLASH) < 1e-3f), "and a big splash");
                });
            }
            finally
            {
                water.Dispose();
                UnityEngine.Object.DestroyImmediate(floor);
            }
        }

        static GameObject Slab(Vector3 middle, Vector3 size)
        {
            var g = new GameObject("Slab") { layer = Layers.World };
            g.transform.position = middle;
            g.AddComponent<BoxCollider>().size = size;
            Physics.SyncTransforms();
            return g;
        }

        [Test]
        public void ExplosionsLight_IsGodots([Values] bool kept)
        {
            Dictionary<string, object> x = Obj(Golden["explosion"]);
            EffectsRunner r = RunnerThat(kept);
            List<GameObject> first = Nodes(r);
            Effects.Explosion(ctx.transform, U(-3f, 0.2f, -8f));
            GameObject light = Added(r, first).FirstOrDefault(g => g.name == "ExplosionLight");
            Assert.IsNotNull(light, "the light (lights on)");
            All(() =>
            {
                Dictionary<string, object> gl = Obj(x["light"]);
                Light l = light.GetComponent<Light>();
                Color lc = Col(gl["color"]);
                Check(l.type == LightType.Point && Math.Abs(l.color.r - lc.r) < 1e-6 && Math.Abs(l.color.g - lc.g) < 1e-6
                    && Math.Abs(l.color.b - lc.b) < 1e-6, "the light's colour");
                Near(l.range, Num(gl["range"]), "the light's range", 1e-6);
                Check(l.shadows == LightShadows.None && !Bool(gl["shadow"]), "the light: no shadow");
                NearV(light.transform.position, U(gl["position"]), "the light's place", 1e-5);
                int frame = 0;
                double lightLife = -1.0;
                foreach (object e in Arr(x["samples"]))
                {
                    List<object> a = Arr(e);
                    double t = Num(a[0]);
                    while (frame * 0.001 < t - 1e-9)
                    {
                        r.Tick(DT);
                        frame++;
                        if (lightLife < 0.0 && !There(light))
                            lightLife = Math.Round(frame * 0.001, 6);
                    }
                    string what = "at " + S(t) + " s";
                    Check(There(light) == (a[3] != null), what + ": the light " + (There(light) ? "there" : "gone"));
                    if (There(light) && a[3] != null)
                        Near(light.GetComponent<Light>().intensity, Num(a[3]), what + ": the light's energy", 1e-4);
                }
                Freed(lightLife, Num(gl["life_s"]), "the light");
            });
        }

        [Test]
        public void ImpactKind_IsGodots()
        {
            All(() =>
            {
                foreach (object e in Arr(Golden["impact_kind"]))
                {
                    List<object> c = Arr(e);
                    string want = Str(c[3]);
                    if (c[0] == null)
                    {
                        Check(Effects.ImpactKind(null) == want, "null: " + want);
                        continue;
                    }
                    string name = Str(c[0]), parentName = Str(c[1]), group = Str(c[2]);
                    var n = new GameObject(name);
                    GameObject parent = null;
                    if (parentName != "")
                    {
                        parent = new GameObject(parentName);
                        n.transform.SetParent(parent.transform, false);
                    }
                    if (group != "")
                        ImpactGroup.Add(name == "Node" && parentName == "Parent" ? parent : n, group);
                    string what = name + (parentName != "" ? " under " + parentName : "") + (group != "" ? " in " + group : "");
                    Check(Effects.ImpactKind(n) == want, what + ": " + Effects.ImpactKind(n) + ", Godot's " + want);
                    Check(Effects.ImpactKind(n.transform) == want, what + " (its collider): " + want);
                    UnityEngine.Object.DestroyImmediate(parent != null ? parent : n);
                }
            });
        }

        /// tests/hud_feedback_unit.gd _test_impact_kind.
        [Test]
        public void ImpactKind_HudFeedbackChecks()
        {
            var a = new GameObject("Container_3");
            var b = new GameObject("Crate_1");
            var c = new GameObject("WallNorth");
            var g = new GameObject("Node3D");
            ImpactGroup.Add(g, "wood");
            try
            {
                Assert.IsTrue(Effects.ImpactKind(a) == "metal" && Effects.ImpactKind(b) == "wood" && Effects.ImpactKind(c) == "concrete"
                    && Effects.ImpactKind(g) == "wood" && Effects.ImpactKind(null) == "concrete", "impact sounds: metal, wood, concrete");
            }
            finally
            {
                foreach (GameObject o in new[] { a, b, c, g })
                    UnityEngine.Object.DestroyImmediate(o);
            }
        }

        [Test]
        public void WarmUp_IsGodots()
        {
            Dictionary<string, object> w = Obj(Golden["warm_up"]);
            Effects.LoadTextures();
            EffectsRunner r = Runner;
            List<GameObject> first = Nodes(r);
            Effects.WarmUp(ctx.transform);
            List<GameObject> made = Added(r, first);
            All(() =>
            {
                // what Godot's warm_up() adds, by kind (the shield wall's node aside: WarmUpExtra, the arena lane's)
                List<Dictionary<string, object>> nodes = Arr(w["nodes"]).Select(Obj).ToList();
                int Godot(string cls) => nodes.Count(n => Str(n["class"]) == cls);
                int wallNodes = nodes.Count(n => Arr(n["visual_children"]).Count > 0);
                GameObject cam = made.FirstOrDefault(g => g.GetComponent<Camera>() != null);
                List<GameObject> effects = made.Where(g => g != cam).ToList();
                int bursts = effects.Count(g => g.name == "Burst"), lights = effects.Count(g => g.GetComponent<Light>() != null);
                // (the explosion is the game's own: five bursts where Godot's is three, and two flat pieces on the floor for its ball; and so
                // is a blast's cloud)
                int meshes = effects.Count(g => g.name == "Tracer" || g.name == "MuzzleFlash" || g.name == "BlastLight" || g.name == "Burn") - 1;
                Check(bursts == Godot("CPUParticles3D") + 2 + 1, "bursts " + S(bursts) + ", Godot's " + S(Godot("CPUParticles3D")));
                Check(lights == Godot("OmniLight3D"), "lights " + S(lights) + ", Godot's " + S(Godot("OmniLight3D")));
                Check(meshes == Godot("MeshInstance3D") - wallNodes, "meshes " + S(meshes) + ", Godot's " + S(Godot("MeshInstance3D") - wallNodes)
                    + " (and the shield wall)");
                Check(effects.Count(g => g.name == "BulletHoles") == Godot("MultiMeshInstance3D"), "the holes' layer");
                Check(effects.Count(g => g.name == "HitSplash") == Godot("Sprite3D"), "the splash");
                Check(effects.Count == bursts + lights + meshes + 1 + Godot("MultiMeshInstance3D") + Godot("Sprite3D"), "nothing else");
                // every one on the actors' layer, which the minimap skips
                foreach (GameObject g in effects)
                    foreach (Transform t in g.GetComponentsInChildren<Transform>(true))
                        Check(t.gameObject.layer == LayerOf(nodes[0]["layers"]), g.name + "/" + t.name + ": the actors' layer");
                // the camera: 64 x 64, the actors' layer only, 6 m behind and 1 m over, looking at the effects
                Check(cam != null, "the warm-up camera");
                if (cam == null)
                    return;
                Camera c = cam.GetComponent<Camera>();
                Dictionary<string, object> gc = Obj(w["camera"]), vp = Obj(w["viewport"]);
                Check(c.cullingMask == 1 << LayerOf(gc["cull_mask"]), "it sees the actors' layer only");
                double[] size = Nums(vp["size"]);
                Check(c.targetTexture != null && c.targetTexture.width == (int)size[0] && c.targetTexture.height == (int)size[1],
                    "its 64 x 64 target");
                Dictionary<string, object> x = Obj(gc["xform"]);
                NearV(cam.transform.position, U(x["origin"]), "the camera's place", 1e-4);
                NearV(cam.transform.forward, GodotVec.ToUnity(-V3(x["z"])), "the camera's look", 1e-4);
                NearV(cam.transform.up, GodotVec.ToUnity(V3(x["y"])), "the camera's up", 1e-4);
                double[] life = Lives(r, new List<GameObject> { cam });
                Freed(life[0], Num(vp["life_s"]), "the camera");
            });
        }

        /// A run without a GPU (the Null device: these tests and the machines that build) has no programs to make: the camera is
        /// there and draws nothing. It drew for 0.6 s into a texture whose samples that device does not make, an error of URP's in
        /// every one of those frames, in whatever test had them.
        [Test]
        public void WarmUp_DrawsOnlyWhereThereIsAGpu()
        {
            EffectsRunner r = Runner;
            Effects.WarmUp(ctx.transform);
            Camera cam = r.GetComponentInChildren<Camera>(true);
            Assert.That(cam, Is.Not.Null, "the warm-up camera");
            Assert.That(cam.enabled, Is.EqualTo(SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null));
        }

        // ---------------------------------------------------------------- the effect shader against Godot's frame

        /// The byte Godot's frame shows for the shader's colour (Effects.Fragment: linear, before the fog and the tone:
        /// the frame has neither): written out with the renderer's linear_to_srgb, blended by the GPU in the 8-bit
        /// screen over the background (ADD: alpha x colour + background; MIX: alpha x colour + (1 - alpha) x background).
        static int[] FramePixel(Vector4 frag, bool adds, double[] bg)
        {
            var px = new int[3];
            for (int k = 0; k < 3; k++)
            {
                double s = Math.Min(Math.Max(MapLook.LinearToSrgb(frag[k]), 0.0), 1.0);
                double b = bg[k] / 255.0;
                double c = adds ? frag.w * s + b : frag.w * s + (1.0 - frag.w) * b;
                px[k] = (int)Math.Floor(Math.Min(Math.Max(c, 0.0), 1.0) * 255.0 + 0.5);
            }
            return px;
        }

        /// Every sample of Godot's frame from the port's materials and the effect shader's C# twin: the tracer added
        /// over black and grey, the impact dust, the explosion ball (at its start: its own material's alpha 0.7, and
        /// Godot's frame draws its transparency 0.5 as nothing), the muzzle flash's texture and the hit
        /// splash (mixed, its modulate) at one texel a pixel, each texel read from the PNG the port imports (the splash:
        /// the hud lane's copy; until the project has it, the texel Godot's import made, which the golden holds). Within
        /// 1 byte. The muzzle flash's picture is the game's own (Tools/art/make_pictures.py), so its samples are drawn with the
        /// texels of Godot's import, which the golden holds. The splash's PNG against Godot's import: the same alpha, and the
        /// same colour wherever alpha is 20 or more.
        [Test]
        public void EffectShader_IsGodotsFrame()
        {
            Dictionary<string, object> frame = Obj(Golden["frame"]);
            string splashPng = Path.Combine(Application.dataPath, "WolfArena/Resources/Art/Hud/v_splat.png");
            int sw = 0, sh = 0;
            Color32[] splash = File.Exists(splashPng) ? PngTexels(splashPng, out sw, out sh) : null;
            // the program's sums for Godot's ball and for a sprite with Godot's splash on it (the game's own have another look)
            EffectsRunner r = Runner;
            Effects.HitSplash(ctx.transform, Vector3.zero, false);
            GameObject sp = r.transform.Cast<Transform>().First(c => c.name == "HitSplash").gameObject;
            Material splashMat = sp.GetComponent<MeshRenderer>().sharedMaterial;
            var problems = new List<string>();
            int compared = 0, exact = 0, worst = 0, pngTexels = 0, godotTexels = 0;
            foreach (string name in Keys(frame))
            {
                Dictionary<string, object> p = Obj(frame[name]);
                string key = Str(p["material"]);
                bool sprite = key == "Sprite3D";
                Material m = sprite ? splashMat : PortMaterial(key);
                Color modulate = sprite ? Col(p["modulate"]) : Color.white;
                Color godotModulate = Col(p["modulate"]);
                if (Math.Abs(modulate.r - godotModulate.r) > 1e-5 || Math.Abs(modulate.g - godotModulate.g) > 1e-5
                    || Math.Abs(modulate.b - godotModulate.b) > 1e-5 || Math.Abs(modulate.a - godotModulate.a) > 1e-5)
                    problems.Add(name + ": the port's instance colour " + modulate + ", what Godot draws " + godotModulate);
                if (Effects.Adds(m) != (Str(p["blend"]) == "add"))
                    problems.Add(name + ": the blend");
                string texture = p["texture"] as string;
                Color32[] texels = texture == null || !sprite ? null : splash;
                int tw = sw, th = sh;
                double[] bg = Nums(p["background"]);
                const int tolerance = 1;
                foreach (object e in Arr(p["samples"]))
                {
                    double[] s = Nums(e);
                    Color texel = Color.white;
                    if (texture != null)
                    {
                        // [u, v, r, g, b] and the texel of Godot's import [r, g, b, a]
                        var godotTexel = new Color32((byte)s[5], (byte)s[6], (byte)s[7], (byte)s[8]);
                        texel = godotTexel;
                        if (texels != null)
                        {
                            int tx = (int)Math.Floor(s[0] * tw), ty = (int)Math.Floor(s[1] * th);
                            Color32 t = texels[ty * tw + tx];
                            texel = t;
                            pngTexels++;
                            if (t.a != godotTexel.a || (t.a >= 20 && (t.r != godotTexel.r || t.g != godotTexel.g || t.b != godotTexel.b)))
                                problems.Add(name + " uv (" + S(s[0]) + ", " + S(s[1]) + "): the PNG's texel " + t
                                    + ", Godot's import's " + godotTexel);
                        }
                        else
                            godotTexels++;
                    }
                    int[] want = FramePixel(Effects.Fragment(m, texel, modulate), Effects.Adds(m), bg);
                    int miss = 0;
                    for (int k = 0; k < 3; k++)
                        miss = Math.Max(miss, Math.Abs(want[k] - (int)s[2 + k]));
                    compared++;
                    exact += miss == 0 ? 1 : 0;
                    worst = Math.Max(worst, miss);
                    if (miss > tolerance)
                        problems.Add(name + " uv (" + S(s[0]) + ", " + S(s[1]) + "): the twin gives [" + S(want[0]) + ", " + S(want[1])
                            + ", " + S(want[2]) + "], Godot's frame [" + S((int)s[2]) + ", " + S((int)s[3]) + ", " + S((int)s[4]) + "]");
                }
            }
            Assert.That(compared, Is.GreaterThan(1000), "samples");
            TestContext.WriteLine(S(compared) + " samples, " + S(exact) + " exact, worst " + S(worst) + " byte(s); texels: "
                + S(pngTexels) + " from the port's PNG, " + S(godotTexels) + " from Godot's import");
            Assert.IsEmpty(problems, string.Join("\n", problems.Take(40)));
        }
    }
}
