// World lane (lanes/world.txt STEP 1f): the map's look (MapLook, the C# twin of Shaders/WorldLook.hlsl and the ambient of
// WorldLighting.hlsl) against Godot's own frames, Goldens/World/look_dump.json (Goldens/World/make_look_dump.gd, Godot
// 4.7.2's Compatibility renderer at the pin; its header says what each part holds): what the frame shows for a scene
// colour (the tone map and the adjustment, grey and coloured), the depth fog, the sky's ambient light on every height of
// normal, the sky behind everything; and that MapBuilder turns the look on for the world shaders and off again.
// Tolerances in bytes of the frame: 1 where Godot draws what the port draws; the glow (a pass of its own, GlowPass, not
// in these sums) may add up to 3 where a channel passes its threshold; the sky 2 (Godot rasterises it on its own pass).
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Game.World;
using static WolfArena.Game.Tests.World.WorldJson;

namespace WolfArena.Game.Tests.World
{
    public class MapLookTests
    {
        IDisposable row;

        /// The golden's own values (what the game ships with: MapStyleTests).
        [SetUp]
        public void SetUp() => row = GodotRow.Use();

        [TearDown]
        public void TearDown() => row.Dispose();

        static Dictionary<string, object> golden;

        static Dictionary<string, object> Golden => golden ?? (golden = LoadObject("World", "look_dump.json"));

        static int Byte(float c) => (int)Math.Floor(Mathf.Clamp01(c) * 255.0 + 0.5);

        static int[] Bytes(Vector3 c) => new[] { Byte(c.x), Byte(c.y), Byte(c.z) };

        static int[] Pixel(object v)
        {
            double[] p = Nums(v);
            return new[] { (int)p[0], (int)p[1], (int)p[2] };
        }

        static string S(int[] p) => "[" + p[0].ToString(CultureInfo.InvariantCulture) + ", "
            + p[1].ToString(CultureInfo.InvariantCulture) + ", " + p[2].ToString(CultureInfo.InvariantCulture) + "]";

        static string S(double v) => v.ToString("R", CultureInfo.InvariantCulture);

        static int Miss(int[] want, int[] got) =>
            Math.Max(Math.Abs(want[0] - got[0]), Math.Max(Math.Abs(want[1] - got[1]), Math.Abs(want[2] - got[2])));

        // ---------------------------------------------------------------- the environment's values

        [Test]
        public void Values_AreTheGoldensEnvironment()
        {
            var env = Obj(Golden["environment"]);
            var sky = Obj(env["sky"]);
            var problems = new List<string>();
            void Same(string what, double godot, double port)
            {
                if (Math.Abs(godot - port) > 1e-6)
                    problems.Add(what + ": Godot " + S(godot) + ", MapLook " + S(port));
            }
            void SameColor(string what, object godot, Vector3 port)
            {
                double[] g = Nums(godot);
                Same(what + ".r", g[0], port.x);
                Same(what + ".g", g[1], port.y);
                Same(what + ".b", g[2], port.z);
            }
            SameColor("background_color", env["background_color"], MapLook.BACKGROUND_COLOR);
            Same("ambient_light_energy", Num(env["ambient_light_energy"]), MapLook.AMBIENT_LIGHT_ENERGY);
            Same("ambient_light_sky_contribution", Num(env["ambient_light_sky_contribution"]), 1.0);
            Same("tonemap_mode (FILMIC)", Num(env["tonemap_mode"]), 2.0);
            Same("tonemap_exposure", Num(env["tonemap_exposure"]), MapLook.TONEMAP_EXPOSURE);
            Same("tonemap_white", Num(env["tonemap_white"]), MapLook.TONEMAP_WHITE);
            Same("adjustment_enabled", Bool(env["adjustment_enabled"]) ? 1 : 0, 1);
            Same("adjustment_brightness", Num(env["adjustment_brightness"]), MapLook.ADJUSTMENT_BRIGHTNESS);
            Same("adjustment_contrast", Num(env["adjustment_contrast"]), MapLook.ADJUSTMENT_CONTRAST);
            Same("adjustment_saturation", Num(env["adjustment_saturation"]), MapLook.ADJUSTMENT_SATURATION);
            Same("fog_enabled", Bool(env["fog_enabled"]) ? 1 : 0, 1);
            Same("fog_mode (DEPTH)", Num(env["fog_mode"]), 1.0);
            SameColor("fog_light_color", env["fog_light_color"], MapLook.FOG_LIGHT_COLOR);
            Same("fog_light_energy", Num(env["fog_light_energy"]), MapLook.FOG_LIGHT_ENERGY);
            Same("fog_density", Num(env["fog_density"]), MapLook.FOG_DENSITY);
            Same("fog_depth_begin", Num(env["fog_depth_begin"]), MapLook.FOG_DEPTH_BEGIN);
            Same("fog_depth_end", Num(env["fog_depth_end"]), MapLook.FOG_DEPTH_END);
            Same("fog_depth_curve", Num(env["fog_depth_curve"]), MapLook.FOG_DEPTH_CURVE);
            // what the port does not draw because Godot's values make it nothing
            Same("fog_sun_scatter", Num(env["fog_sun_scatter"]), 0.0);
            Same("fog_aerial_perspective", Num(env["fog_aerial_perspective"]), 0.0);
            Same("fog_sky_affect", Num(env["fog_sky_affect"]), 0.0);
            Same("fog_height_density", Num(env["fog_height_density"]), 0.0);
            Same("reflected_light_source (DISABLED)", Num(env["reflected_light_source"]), 1.0);
            SameColor("sky_top_color", sky["sky_top_color"], MapLook.SKY_TOP_COLOR);
            SameColor("sky_horizon_color", sky["sky_horizon_color"], MapLook.SKY_HORIZON_COLOR);
            SameColor("ground_horizon_color", sky["ground_horizon_color"], MapLook.GROUND_HORIZON_COLOR);
            SameColor("ground_bottom_color", sky["ground_bottom_color"], MapLook.GROUND_BOTTOM_COLOR);
            Same("sky_curve", Num(sky["sky_curve"]), MapLook.SKY_CURVE);
            Same("ground_curve", Num(sky["ground_curve"]), MapLook.GROUND_CURVE);
            Same("sky energy", Num(sky["sky_energy_multiplier"]) * Num(sky["energy_multiplier"]), MapLook.SKY_ENERGY);
            Same("ground_energy_multiplier", Num(sky["ground_energy_multiplier"]), 1.0);
            Same("sun_angle_max (no sun disc)", Num(sky["sun_angle_max"]), 0.0);
            Assert.That(Str(Obj(Golden["meta"])["pin"]), Is.EqualTo("19eeff1"));
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
        }

        // ---------------------------------------------------------------- what a pixel shows

        /// LOW's short way through the tone (WorldLook.hlsl WorldOutputLow and its twin LowDisplay) shows what the long way
        /// shows where the buffer clips at 1.0: every grey and a grid of colours, from black to over-bright, at most a byte
        /// off and a quarter on average, the byte the sRGB target makes of its linear value. With the maps' own values: the short way
        /// is fitted to them (their depth), not to the Godot game's.
        [Test]
        public void LowsShortWay_ShowsTheSame()
        {
            MapStyle.Current = MapStyle.Of(MapStyle.CARGO_CAGE);        // (TearDown puts back what was)
            double worst = 0.0, sum = 0.0;
            int n = 0;
            string at = "";
            void Compare(Vector3 light)
            {
                Vector3 want = MapLook.Post(Vector3.Min(MapLook.Encode(light), Vector3.one)), got = MapLook.LowDisplay(light);
                for (int k = 0; k < 3; k++)
                {
                    double off = Math.Abs(255.0 * want[k] - 255.0 * Mathf.LinearToGammaSpace(MapLook.LowLinear(got[k])));
                    n++;
                    sum += off;
                    if (off > worst)
                        (worst, at) = (off, light.ToString("F4") + ": " + S(255.0 * want[k]) + " by the long way");
                }
            }
            for (int i = 0; i <= 2000; i++)
            {
                float v = i / 2000f;
                Compare(Vector3.one * (v * v));
            }
            for (int r = 0; r <= 16; r++)
                for (int g = 0; g <= 16; g++)
                    for (int b = 0; b <= 16; b++)
                        Compare(new Vector3(r * r, g * g, b * b) / 230f);
            Assert.That(worst, Is.LessThan(1.0), at);
            Assert.That(sum / n, Is.LessThan(0.3), "on average");
        }

        /// A texture's colour as the shaders get its sRGB value back (WorldTexelSrgb): every byte within 0.7 of itself.
        [Test]
        public void ATexturesBytes_ComeBack()
        {
            for (int b = 0; b < 256; b++)
                Assert.That(255.0 * MapLook.TexelSrgb(Mathf.GammaToLinearSpace(b / 255f)), Is.EqualTo((double)b).Within(0.7), "byte " + b);
        }

        /// The shader has the twin's numbers.
        [Test]
        public void TheShortWay_IsTheShadersToo()
        {
            string look = System.IO.File.ReadAllText("Assets/WolfArena/Shaders/WorldLook.hlsl");
            foreach (string line in new[]
            {
                "half3 c = max(s * (half(4.76172) * s + half(0.22171)) - half(0.03578), half(0.0)) / (s * (half(3.82017) * s + half(0.80437)) + half(1.0));",
                "c = saturate(c * saturation + (c.r + c.g + c.b) * ((half(1.0) - saturation) * half(0.333333)));",
                "return c * (c * (c * (c * (c * half(0.39368) - half(0.90669)) + half(1.12663)) + half(0.3318)) + half(0.06304));",
                "c = 1.06 * PositivePow(max(c, 0.0), _WorldTone.w);",
                "return s * (s * (s * half(74.882) + half(20.5001)) - half(0.0527)) / (s * (s * half(84.3097) + half(9.7737)) + half(1.0));",
            })
                Assert.That(look, Does.Contain(line));
        }

        /// The floor lies at a slant wherever one looks, and the graphics levels without a slant filter (their
        /// QualitySettings) read its picture a little finer than its far side asks for: at least half a mip level, and from three
        /// metres on never finer than one pixel across it, which would flicker. The levels with the filter read it as it is.
        [Test]
        public void TheFloor_IsSharperWhereThereIsNoSlantFilter()
        {
            var settings = new UnityEditor.SerializedObject(UnityEditor.AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset")[0]);
            UnityEditor.SerializedProperty levels = settings.FindProperty("m_QualitySettings");
            Assert.That(levels.arraySize, Is.EqualTo(MapLook.SLANT_MIP.Length));
            int before = MapLook.Level;
            var parent = new GameObject("MapLookTests");
            var map = new MapBuilder();
            try
            {
                map.Build(parent.transform);
                for (int level = 0; level < levels.arraySize; level++)
                {
                    bool filter = levels.GetArrayElementAtIndex(level).FindPropertyRelative("anisotropicTextures").intValue != 0;
                    map.ApplyQuality(level);
                    float finer = Shader.GetGlobalFloat(MapLook.SlantMipId);
                    Assert.That(finer, Is.EqualTo(MapLook.SLANT_MIP[level]));
                    if (filter)
                    {
                        Assert.That(finer, Is.Zero, "level " + level + " has the filter");
                        continue;
                    }
                    Assert.That(finer, Is.LessThanOrEqualTo(-0.5f), "level " + level);
                    // the camera 2 m up; one pixel covers the slant's (distance / height) times more of the floor along the view than across it
                    for (float d = 3f; d <= 30f; d += 0.5f)
                        Assert.That(Mathf.Log(Mathf.Sqrt(d * d + 4f) / 2f, 2f) + finer, Is.GreaterThanOrEqualTo(0f), "level " + level + ", " + d + " m away");
                }
                foreach (string key in new[] { "floor", "crate", "wall_upper", "diamond" })
                    Assert.That(map.Kit.Materials.Get(key).GetFloat("_Slanted"), Is.EqualTo(key == "floor" ? 1f : 0f), key);
            }
            finally
            {
                map.Dispose();
                MapLook.SetLevel(before);
                UnityEngine.Object.DestroyImmediate(parent);
            }
        }

        /// The grey and coloured patches of the golden (unshaded, 10 m away: no fog) under the game's environment: the
        /// frame's bytes for the scene colour v. Within 1 byte where no channel passes the glow's threshold; above it the
        /// glow, which the port does not draw, adds at most 3 (Godot is never darker than the port there).
        [Test]
        public void Display_IsGodotsFrame()
        {
            var problems = new List<string>();
            int compared = 0, exact = 0, worst = 0;
            var rows = new List<(Vector3 v, int[] pixel)>();
            foreach (object e in Arr(Golden["transfer"]))
            {
                var o = Obj(e);
                float g = (float)Num(o["v"]);
                rows.Add((new Vector3(g, g, g), Pixel(o["pixel"])));
            }
            foreach (object e in Arr(Golden["transfer_rgb"]))
            {
                var o = Obj(e);
                double[] v = Nums(o["v"]);
                rows.Add((new Vector3((float)v[0], (float)v[1], (float)v[2]), Pixel(o["pixel"])));
            }
            foreach ((Vector3 v, int[] want) in rows)
            {
                int[] got = Bytes(MapLook.Display(v));
                int miss = Miss(want, got);
                bool glows = Mathf.Max(v.x, Mathf.Max(v.y, v.z)) > MapLook.GLOW_HDR_THRESHOLD;
                compared++;
                if (miss == 0)
                    exact++;
                worst = Math.Max(worst, miss);
                if (!glows && miss > 1)
                    problems.Add("v " + v.ToString("F3", CultureInfo.InvariantCulture) + ": Godot " + S(want) + ", port " + S(got));
                if (glows && (miss > 3 || want[0] < got[0] - 1 || want[1] < got[1] - 1 || want[2] < got[2] - 1))
                    problems.Add("v " + v.ToString("F3", CultureInfo.InvariantCulture) + " (glows): Godot " + S(want) + ", port " + S(got));
            }
            Assert.That(compared, Is.EqualTo(36));
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
            TestContext.WriteLine("display: " + compared + " patches, " + exact + " exact, worst " + worst + " byte(s)");
        }

        /// Without its glow the Compatibility renderer clips the scene at 1.0 (an 8-bit 3D buffer); with it (the game) it
        /// does not, so the port's tone map sees values above 1.0: v = 1.5 shows brighter than v = 1.0, as in the game.
        [Test]
        public void Display_KeepsTheSceneAboveOne_AsTheGlowOnRendererDoes()
        {
            var noGlow = Arr(Golden["no_glow"]);
            var transfer = Arr(Golden["transfer"]);
            int one = -1, oneAndAHalf = -1;
            for (int i = 0; i < transfer.Count; i++)
            {
                double v = Num(Obj(transfer[i])["v"]);
                if (v == 1.0)
                    one = i;
                if (v == 1.5)
                    oneAndAHalf = i;
            }
            Assert.That(Pixel(noGlow[oneAndAHalf]), Is.EqualTo(Pixel(noGlow[one])), "the golden: no glow clips at 1.0");
            int[] game = Pixel(Obj(transfer[oneAndAHalf])["pixel"]);
            Assert.That(game[1], Is.GreaterThan(Pixel(Obj(transfer[one])["pixel"])[1]), "the golden: the game does not");
            Assert.That(Bytes(MapLook.Display(new Vector3(1.5f, 1.5f, 1.5f))), Is.EqualTo(game));
        }

        // ---------------------------------------------------------------- fog, ambient, sky

        /// Black and white patches at 20 to 90 m under the map's fog (the golden draws them with no tone map or
        /// adjustment, so the renderer skips its post pass: the frame is Godot's linear_to_srgb of the fogged colour).
        [Test]
        public void Fog_IsGodots()
        {
            var problems = new List<string>();
            int n = 0;
            foreach (object e in Arr(Golden["fog"]))
            {
                var o = Obj(e);
                float d = (float)Num(o["d"]);
                Vector3 v = Bool(o["white"]) ? Vector3.one : Vector3.zero;
                Vector3 f = MapLook.Fog(v, d);
                int[] got = { Byte(MapLook.LinearToSrgb(f.x)), Byte(MapLook.LinearToSrgb(f.y)), Byte(MapLook.LinearToSrgb(f.z)) };
                int[] want = Pixel(o["pixel"]);
                if (Miss(want, got) > 1)
                    problems.Add(S(d) + " m " + (Bool(o["white"]) ? "white" : "black") + ": Godot " + S(want) + ", port " + S(got));
                n++;
            }
            Assert.That(n, Is.EqualTo(18));
            Assert.That(MapLook.FogAmount(MapLook.FOG_DEPTH_BEGIN), Is.EqualTo(0f), "no fog before 38 m");
            Assert.That(MapLook.FogAmount(200f), Is.EqualTo(MapLook.FOG_DENSITY).Within(1e-6), "0.35 at most");
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
        }

        /// A white sphere lit only by the environment's ambient light (no tone map or adjustment: the frame is Godot's
        /// linear_to_srgb of the ambient), on 77 normals from straight down to straight up and round the horizon.
        [Test]
        public void Ambient_IsGodotsSkyLight()
        {
            var problems = new List<string>();
            int n = 0, worst = 0;
            foreach (object e in Arr(Golden["ambient"]))
            {
                var o = Obj(e);
                double[] normal = Nums(o["n"]);
                Vector3 a = MapLook.Ambient((float)normal[1]);
                int[] got = { Byte(MapLook.LinearToSrgb(a.x)), Byte(MapLook.LinearToSrgb(a.y)), Byte(MapLook.LinearToSrgb(a.z)) };
                int[] want = Pixel(o["pixel"]);
                int miss = Miss(want, got);
                worst = Math.Max(worst, miss);
                if (miss > 1)
                    problems.Add("n.y " + S(normal[1]) + ": Godot " + S(want) + ", port " + S(got));
                n++;
            }
            Assert.That(n, Is.EqualTo(77));
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
            TestContext.WriteLine("ambient: " + n + " normals, worst " + worst + " byte(s)");
        }

        /// What the game draws behind everything (its fog on: the sky), the middle column of a 640 x 360 frame seen by a
        /// camera at the origin looking along -Z with Camera3D's vertical fov of 75 degrees.
        [Test]
        public void Sky_IsWhatGodotDrawsBehindEverything()
        {
            var problems = new List<string>();
            double halfTan = Math.Tan(75.0 * Math.PI / 360.0);
            int n = 0;
            foreach (object e in Arr(Golden["sky_column"]))
            {
                List<object> row = Arr(e);
                double y = 1.0 - 2.0 * (Num(row[0]) + 0.5) / 360.0;
                double up = y * halfTan;
                float height = (float)(up / Math.Sqrt(1.0 + up * up));
                int[] got = Bytes(MapLook.Display(MapLook.Sky(height)));
                int[] want = Pixel(row[1]);
                if (Miss(want, got) > 2)
                    problems.Add("row " + S(Num(row[0])) + " (height " + S(height) + "): Godot " + S(want) + ", port " + S(got));
                n++;
            }
            Assert.That(n, Is.EqualTo(18));
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
        }

        // ---------------------------------------------------------------- on and off

        /// MapBuilder.Build turns the look on for every world shader (the global values the shaders read, the sky as the
        /// skybox, URP's fog off) and Dispose turns it off and gives the scene its skybox and fog back; two maps keep it on
        /// until the last is disposed.
        [Test]
        public void MapBuilder_TurnsTheLookOnAndOff()
        {
            Material skybox = RenderSettings.skybox;
            bool fog = RenderSettings.fog;
            var parentA = new GameObject("MapLookTests A");
            var parentB = new GameObject("MapLookTests B");
            var a = new MapBuilder();
            var b = new MapBuilder();
            try
            {
                Assert.That(MapLook.IsOn, Is.False);
                a.Build(parentA.transform);
                Assert.That(MapLook.IsOn, Is.True);
                Assert.That(Shader.GetGlobalFloat(MapLook.LookOnId), Is.EqualTo(1f));
                Vector3 fc = MapLook.FogColor;
                Assert.That(Shader.GetGlobalVector(MapLook.FogColorId), Is.EqualTo(new Vector4(fc.x, fc.y, fc.z, 0f)));
                Assert.That(Shader.GetGlobalVector(MapLook.FogParamsId),
                    Is.EqualTo(new Vector4(38f, 1f / 37f, 1f, 0.35f)));
                Assert.That(Shader.GetGlobalVector(MapLook.ToneId),
                    Is.EqualTo(new Vector4(1f, 1f / MapLook.Filmic(6f), 1f, 0f)));
                Assert.That(Shader.GetGlobalVector(MapLook.AdjustId), Is.EqualTo(new Vector4(1.06f, 1.18f, 0f, 0f)));
                Assert.That((Vector3)Shader.GetGlobalVector(MapLook.AmbientHorizonId), Is.EqualTo(MapLook.AMBIENT_HORIZON));
                Assert.That((Vector3)Shader.GetGlobalVector(MapLook.AmbientBelowId), Is.EqualTo(MapLook.AMBIENT_BELOW_1));
                Assert.That((Vector3)Shader.GetGlobalVector(MapLook.AmbientBelow2Id), Is.EqualTo(MapLook.AMBIENT_BELOW_2));
                Assert.That((Vector3)Shader.GetGlobalVector(MapLook.AmbientAboveId), Is.EqualTo(MapLook.AMBIENT_ABOVE_1));
                Assert.That((Vector3)Shader.GetGlobalVector(MapLook.AmbientAbove2Id), Is.EqualTo(MapLook.AMBIENT_ABOVE_2));
                Assert.That(RenderSettings.skybox, Is.SameAs(MapLook.SkyMaterial));
                Assert.That(RenderSettings.skybox.shader.name, Is.EqualTo("WolfArena/World Sky"));
                Material sky = RenderSettings.skybox;
                Assert.That((Vector3)sky.GetVector("_SkyTop"), Is.EqualTo(MapLook.SKY_TOP_COLOR));
                Assert.That((Vector3)sky.GetVector("_SkyHorizon"), Is.EqualTo(MapLook.SKY_HORIZON_COLOR));
                Assert.That((Vector3)sky.GetVector("_GroundHorizon"), Is.EqualTo(MapLook.GROUND_HORIZON_COLOR));
                Assert.That((Vector3)sky.GetVector("_GroundBottom"), Is.EqualTo(MapLook.GROUND_BOTTOM_COLOR));
                Vector4 curves = sky.GetVector("_Curves");
                Assert.That(curves.x, Is.EqualTo(4f).Within(1e-5f), "the sky's power: 0.6 / sky_curve");
                Assert.That(curves.y, Is.EqualTo(30f).Within(1e-4f), "the ground's power: 0.6 / ground_curve");
                Assert.That(curves.z, Is.EqualTo(MapLook.SKY_ENERGY), "the sky's energy");
                Assert.That(RenderSettings.fog, Is.False);

                b.Build(parentB.transform);
                b.Dispose();
                Assert.That(MapLook.IsOn, Is.True, "a's map is still built");
                Assert.That(Shader.GetGlobalFloat(MapLook.LookOnId), Is.EqualTo(1f));

                a.Dispose();
                Assert.That(MapLook.IsOn, Is.False);
                Assert.That(Shader.GetGlobalFloat(MapLook.LookOnId), Is.EqualTo(0f));
                Assert.That(Shader.GetGlobalVector(MapLook.FogParamsId), Is.EqualTo(Vector4.zero));
                Assert.That(RenderSettings.skybox, Is.SameAs(skybox));
                Assert.That(RenderSettings.fog, Is.EqualTo(fog));
                a.Dispose();
                Assert.That(MapLook.IsOn, Is.False, "a second Dispose changes nothing");
            }
            finally
            {
                a.Dispose();
                b.Dispose();
                UnityEngine.Object.DestroyImmediate(parentA);
                UnityEngine.Object.DestroyImmediate(parentB);
                RenderSettings.skybox = skybox;
                RenderSettings.fog = fog;
            }
        }
    }
}
