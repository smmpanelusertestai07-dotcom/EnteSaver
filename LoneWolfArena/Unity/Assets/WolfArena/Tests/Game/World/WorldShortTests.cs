// The short way to the picture (Scripts/Game/World/WorldShort.cs), held to the long one, Godot's own maths (MapLook, LobbyLook),
// in numbers: the C# twins of what the shaders do, over every value the 3D buffer can hold; and the shaders' text, which has the
// twins' numbers. And which program each camera draws with: a graphics level's short one, the lobby stage's or the long way.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Game.World;
using WolfArena.Save;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests.World
{
    public class WorldShortTests
    {
        static readonly Vector3 KEY = new Vector3(3.1f, 4f, -2.7f);
        static readonly Color AMBIENT = new Color(0.1f, 0.08f, 0.12f, 1f);

        int mapLevelWas;

        [SetUp]
        public void SetUp()
        {
            Assert.That(LobbyLook.IsOn || MapLook.IsOn, Is.False, "no look is on before a test");
            mapLevelWas = MapLook.Level;
        }

        [TearDown]
        public void TearDown()
        {
            WorldShort.On = true;
            while (LobbyLook.IsOn)
                LobbyLook.Clear();
            while (MapLook.IsOn)
                MapLook.Clear();
            MapLook.SetLevel(mapLevelWas);
        }

        static string S(Vector3 v) => "(" + S(v.x) + ", " + S(v.y) + ", " + S(v.z) + ")";

        static string S(double v) => v.ToString("0.####", CultureInfo.InvariantCulture);

        static Vector3 Hall(Vector3 buffer) => WorldShort.Tone(buffer, WorldShort.HALL, WorldShort.HALL_F, MapLook.ADJUSTMENT_SATURATION, WorldShort.HALL_LEAST);

        static Vector3 Lobby(Vector3 buffer) => WorldShort.Tone(buffer, WorldShort.LOBBY, WorldShort.LOBBY_F, LobbyLookRules.ADJUSTMENT_SATURATION);

        // the most two ways are apart, in steps of 255, over the greys and a cube of colours of the 3D buffer (0 .. 4)
        static void Apart(Func<Vector3, Vector3> longWay, Func<Vector3, Vector3> shortWay, out double greys, out double colours, out string at)
        {
            double worst = 0.0;
            string where = "";
            void Compare(Vector3 buffer)
            {
                Vector3 want = longWay(buffer), got = shortWay(buffer);
                for (int k = 0; k < 3; k++)
                    if (255.0 * Math.Abs(want[k] - got[k]) > worst)
                        (worst, where) = (255.0 * Math.Abs(want[k] - got[k]), S(buffer) + ": " + S(want) + " the long way, " + S(got));
            }
            for (int i = 0; i <= 4000; i++)
                Compare(Vector3.one * (i / 1000f));
            (greys, at) = (worst, "grey " + where);
            float[] steps = new float[31];
            for (int i = 0; i < steps.Length; i++)
                steps[i] = i <= 20 ? i * 0.06f : 1.2f + (i - 20) * 0.28f;
            foreach (float r in steps)
                foreach (float g in steps)
                    foreach (float b in steps)
                        Compare(new Vector3(r, g, b));
            colours = worst;
            at += "; colour " + where;
        }

        /// The last step's curve shows what the long way shows (MapLook.Post, LobbyLook.Post: a white point, a brightness, a
        /// contrast and a saturation of its own each): no grey more than half a step of 255 off, no colour more than one, the
        /// lobby's most vivid ones one and a half. Who changes a look's tone finds its numbers wrong here.
        [Test]
        public void TheLastStep_ShowsWhatTheLongWayShows()
        {
            Apart(MapLook.Post, Hall, out double greys, out double colours, out string at);
            Assert.That(greys, Is.LessThan(0.5), "the map's " + at);
            Assert.That(colours, Is.LessThan(1.0), "the map's " + at);
            Apart(LobbyLook.Post, Lobby, out greys, out colours, out at);
            Assert.That(greys, Is.LessThan(0.5), "the lobby's " + at);
            Assert.That(colours, Is.LessThan(1.5), "the lobby's " + at);
            // each look needs its own: with the map's numbers the lobby would be several steps off
            Apart(LobbyLook.Post, b => WorldShort.Tone(b, WorldShort.HALL, WorldShort.HALL_F, LobbyLookRules.ADJUSTMENT_SATURATION),
                out greys, out _, out _);
            Assert.That(greys, Is.GreaterThan(5.0), "the map's numbers in the lobby");
        }

        /// The finished picture goes through the short curve, and with the switch off through the long way's maths.
        [Test]
        public void TheLastStep_FollowsTheSwitch()
        {
            Assert.That(GlowPass.LastStep, Is.EqualTo(GlowPass.FINISH));
            WorldShort.On = false;
            Assert.That(GlowPass.LastStep, Is.EqualTo(GlowPass.FINISH_LONG));
        }

        /// The way back to linear light: an sRGB target stores what goes in as its number again. Every number the interface has
        /// comes out as itself, and none between two of them is moved by more than half a step.
        [Test]
        public void TheWayBackToLinearLight_KeepsEveryNumber()
        {
            for (int n = 0; n < 256; n++)
                Assert.That(Mathf.RoundToInt(255f * Mathf.LinearToGammaSpace(WorldShort.Linear(n / 255f))), Is.EqualTo(n));
            for (int i = 0; i <= 4096; i++)
            {
                float c = i / 4096f;
                Assert.That(255.0 * Mathf.LinearToGammaSpace(WorldShort.Linear(c)), Is.EqualTo(255.0 * c).Within(0.5), "at " + S(c));
            }
        }

        /// The numbers go with the look that draws, as its tone does.
        [Test]
        public void EachLook_BringsItsNumbers()
        {
            void Has(Vector4 numbers, float f, float saturation, float least, string what)
            {
                Assert.That(Shader.GetGlobalVector(WorldShort.ToneAId), Is.EqualTo(numbers), what);
                Vector4 b = Shader.GetGlobalVector(WorldShort.ToneBId);
                Assert.That(b.x, Is.EqualTo(f), what);
                Assert.That(b.y, Is.EqualTo(saturation), what + ": the saturation");
                Assert.That(b.z, Is.EqualTo(least), what + ": the least");
            }
            MapLook.Apply();
            Has(WorldShort.HALL, WorldShort.HALL_F, MapLook.ADJUSTMENT_SATURATION, WorldShort.HALL_LEAST, "a map");
            LobbyLook.Apply(1, KEY, AMBIENT);
            Has(WorldShort.LOBBY, WorldShort.LOBBY_F, LobbyLookRules.ADJUSTMENT_SATURATION, WorldShort.NO_LEAST, "the lobby over it");
            LobbyLook.Clear();
            Has(WorldShort.HALL, WorldShort.HALL_F, MapLook.ADJUSTMENT_SATURATION, WorldShort.HALL_LEAST, "the map again");
        }

        // ---------------------------------------------------------------- the levels' own programs

        // what a map draws with at each graphics level: EXTREME the long way
        static readonly string[] PROGRAMS = { "_WORLD_LOW", "_WORLD_MEDIUM", "_WORLD_HIGH", "" };

        // the world shaders' programs that are on ("": none, the long way)
        static string Program() => string.Join(" ", new[] { StageLight.KEYWORD }.Concat(WorldShort.KEYWORDS).Where(Shader.IsKeywordEnabled));

        static string Program(Camera camera)
        {
            StageLight.Follow(camera);
            return Program();
        }

        /// One program for each camera, by what draws: the lobby's stage, a map at its graphics level (the small map's camera too),
        /// nothing of either. The first start's warm-up makes the programs of the first match, so it asks the settings: the look's
        /// own level is HIGH until a match sets one, and a phone on LOW would prepare HIGH's programs and make its own in the fight.
        [Test]
        public void EachCamera_HasOneProgram()
        {
            var screen = new GameObject("WorldShortTests screen");
            var warmup = new GameObject("WorldShortTests warm-up");
            var picture = new RenderTexture(16, 16, 16);
            GameState game = AutoGraphicsTests.NewGame();
            Services.Reset();
            Services.Register(game);
            try
            {
                var camera = screen.AddComponent<Camera>();
                var smallMap = new GameObject("small map").AddComponent<Camera>();
                smallMap.transform.SetParent(screen.transform);
                smallMap.targetTexture = picture;
                warmup.AddComponent<ShaderWarmup>();    // (nothing of it runs outside Play mode)
                var boot = new GameObject("camera").AddComponent<Camera>();
                boot.transform.SetParent(warmup.transform);
                boot.targetTexture = picture;

                Assert.That(Program(camera), Is.EqualTo(""), "no look: Unity's own light");
                for (int g = 0; g < 4; g++)
                {
                    game.Settings["graphics"] = (long)g;
                    MapLook.SetLevel(2);                // as the app starts: no match has given the look a level yet
                    MapLook.Apply();                    // the warm-up's map
                    Assert.That(Program(boot), Is.EqualTo(PROGRAMS[g]), "the first start, level " + g);
                    LobbyLook.Apply(g, KEY, AMBIENT);   // the lobby opens while it still draws
                    Assert.That(Program(boot), Is.EqualTo(PROGRAMS[g]), "the first start over the lobby, level " + g);
                    Assert.That(Program(camera), Is.EqualTo(StageLight.KEYWORD), "the lobby, level " + g);
                    LobbyLook.Clear();
                    MapLook.SetLevel(g);                // the first match (ArenaSetup.Apply)
                    Assert.That(Program(camera), Is.EqualTo(PROGRAMS[g]), "the match, level " + g);
                    Assert.That(Program(smallMap), Is.EqualTo(PROGRAMS[g]), "its small map, level " + g);
                    WorldShort.On = false;
                    Assert.That(Program(camera) + Program(boot), Is.EqualTo(""), "the way back, level " + g);
                    WorldShort.On = true;
                    MapLook.Clear();
                    Assert.That(Program(camera), Is.EqualTo(""), "the match has gone");
                }
                smallMap.targetTexture = boot.targetTexture = null;
            }
            finally
            {
                Services.Reset();
                Object.DestroyImmediate(screen);
                Object.DestroyImmediate(warmup);
                Object.DestroyImmediate(picture);
                StageLight.Follow();
            }
        }

        /// The results' hero, filmed over the match he comes from, stands under lamps of his own (a warm one before him, two from
        /// behind), which no short program knows, and whom the hall's sun leaves out, which none asks either: he is drawn the long way
        /// on every level. The small map, the other picture inside the interface, has the match's light.
        [Test]
        public void TheResultsHero_KeepsHisLamps()
        {
            var stage = new GameObject("WorldShortTests pictures");
            var picture = new RenderTexture(16, 16, 16);
            try
            {
                var hero = stage.AddComponent<Camera>();
                var smallMap = new GameObject("small map").AddComponent<Camera>();
                smallMap.transform.SetParent(stage.transform);
                smallMap.orthographic = true;                       // (ArenaMinimap.Photograph)
                hero.targetTexture = smallMap.targetTexture = picture;
                MapLook.Apply();
                MapLook.SetLevel(0);
                Assert.That(Program(hero), Is.EqualTo(PROGRAMS[0]), "a camera that nobody has said to be a picture's");
                GraphicsLevels.DrawsAtItsOwnSize(hero);
                GraphicsLevels.DrawsAtItsOwnSize(smallMap);
                for (int g = 0; g < 4; g++)
                {
                    MapLook.SetLevel(g);
                    Assert.That(Program(hero), Is.EqualTo(""), "the hero, level " + g);
                    Assert.That(Program(smallMap), Is.EqualTo(PROGRAMS[g]), "the small map, level " + g);
                }
                hero.targetTexture = smallMap.targetTexture = null;
            }
            finally
            {
                Object.DestroyImmediate(stage);
                Object.DestroyImmediate(picture);
                StageLight.Follow();
            }
        }

        /// Every shader of a match has the levels' programs, and the three that the lobby's stage has too have them in one set with
        /// its own.
        [Test]
        public void EveryShaderOfAMatch_KnowsThem()
        {
            foreach (string name in new[] { MapMaterials.MapShader, MapMaterials.ContainerShader, CharacterModel.SurfaceShader, "SandBags",
                MapMaterials.BarrierShader, ZoneWall.ShaderName, Effects.EffectShader })
                foreach (string keyword in WorldShort.KEYWORDS)
                    Assert.That(MapMaterials.LoadShader(name).keywordSpace.FindKeyword(keyword).isValid, Is.True, name + " " + keyword);
        }

        // the shaders that a match's picture is made of, nearly all of it (the containers' inside, which few pixels show, has more), and
        // the full sums each of their programs may have (they have one to five)
        static readonly string[] Lit = { MapMaterials.MapShader, CharacterModel.SurfaceShader };
        const int FULL_SUMS = 8;

        // the lines of the finished pixel program that work something out in full numbers (its scratch numbers are u_xlat..., the half
        // ones u_xlat16_...)
        static int FullSums(string code)
        {
            int from = code.IndexOf("#ifdef FRAGMENT", StringComparison.Ordinal);
            return code.Substring(Math.Max(from, 0)).Split('\n').Count(l => Regex.IsMatch(l, @"^\s*u_xlat\d+(\.\w+)? = "));
        }

        /// The levels' programs compile for a phone's graphics, vertex and pixel program together (MapBuilderTests
        /// WorldShaders_CompileForThePhone says why one compile checks both), without a word from the compiler, and hold nothing a level
        /// throws away: no lamps, on LOW no shadow map, and no power but the one of a decal's alpha (World Map) and of the fighters' rim
        /// on HIGH. And they work in half numbers, which cost a phone's graphics chip half of full ones: the full sums are places,
        /// distances and what is on or off, a few lines of each program (FULL_SUMS); one full number in a colour's sum makes a dozen more.
        [Test]
        public void EachLevelsPrograms_CompileForThePhone()
        {
            const string SHADOWS = "_MAIN_LIGHT_SHADOWS_CASCADE _SHADOWS_SOFT_LOW _ADDITIONAL_LIGHTS";
            var problems = new List<string>();
            int compiled = 0;
            foreach (string name in new[] { MapMaterials.MapShader, MapMaterials.ContainerShader, CharacterModel.SurfaceShader, "SandBags",
                MapMaterials.BarrierShader, ZoneWall.ShaderName, Effects.EffectShader })
            {
                ShaderData.Pass pass = ShaderUtil.GetShaderData(MapMaterials.LoadShader(name)).GetSubshader(0).GetPass(0);
                foreach (string keyword in WorldShort.KEYWORDS)
                    foreach (string light in keyword == WorldShort.KEYWORDS[0] ? new[] { "_ADDITIONAL_LIGHTS" } : new[] { SHADOWS, "_ADDITIONAL_LIGHTS" })
                        foreach (ShaderCompilerPlatform platform in new[] { ShaderCompilerPlatform.GLES3x, ShaderCompilerPlatform.Vulkan })
                        {
                            string what = name + " " + keyword + " " + light + " " + platform;
                            ShaderData.VariantCompileInfo info = pass.CompileVariant(ShaderType.Vertex, (light + " " + keyword).Split(' '), platform, BuildTarget.Android);
                            compiled++;
                            foreach (ShaderMessage m in info.Messages)
                                problems.Add(what + ": " + m.message + " " + m.messageDetails + " (" + m.file + ":" + m.line + ")");
                            if (!info.Success || info.ShaderData == null || info.ShaderData.Length == 0)
                                problems.Add(what + ": does not compile");
                            else if (platform == ShaderCompilerPlatform.GLES3x)
                            {
                                string code = Encoding.ASCII.GetString(info.ShaderData);
                                if (code.Contains("_AdditionalLightsPosition"))
                                    problems.Add(what + ": works out lamps");
                                if (light != SHADOWS && code.Contains("_MainLightShadowmapTexture"))
                                    problems.Add(what + ": reads a shadow map that is not there");
                                int powers = code.Split(new[] { "log2(" }, StringSplitOptions.None).Length - 1;
                                if (powers > (name == MapMaterials.MapShader || name == CharacterModel.SurfaceShader && keyword == "_WORLD_HIGH" ? 1 : 0))
                                    problems.Add(what + ": " + powers + " powers");
                                int full = FullSums(code);
                                if (Lit.Contains(name) && full > FULL_SUMS)
                                    problems.Add(what + ": " + full + " sums in full numbers");
                            }
                        }
            }
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
            Assert.That(compiled, Is.EqualTo(7 * (1 + 2 + 2) * 2));
        }

        /// A pixel that MEDIUM's short program writes shows what the long way shows: base and sun each made a value of the 3D buffer,
        /// put together there, and the last step. Nothing more than a step and a half off, and hardly anything more than one.
        [Test]
        public void TheTwoLightsOfAPixel_ShowWhatTheLongWayShows()
        {
            var dice = new System.Random(7);
            Vector3 Any(float most, double bend) => new Vector3((float)Math.Pow(dice.NextDouble(), bend), (float)Math.Pow(dice.NextDouble(), bend),
                (float)Math.Pow(dice.NextDouble(), bend)) * most;
            const int N = 60000;
            int offByOne = 0;
            double worst = 0.0;
            string at = "";
            for (int i = 0; i < N; i++)
            {
                Vector3 light = i % 3 == 0 ? Any(1.5f, 2.0) : i % 3 == 1 ? Any(0.3f, 3.0) : Any(4f, 1.0);
                Vector3 sun = i % 3 == 2 ? Vector3.zero : Any(2.5f, 2.0);
                Vector3 want = MapLook.Post(MapLook.Encode(light) + MapLook.Encode(sun)), got = Hall(WorldShort.Encode(light) + WorldShort.Encode(sun));
                double most = 255.0 * Math.Max(Math.Abs(want.x - got.x), Math.Max(Math.Abs(want.y - got.y), Math.Abs(want.z - got.z)));
                offByOne += most > 1.0 ? 1 : 0;
                if (most > worst)
                    (worst, at) = (most, S(light) + " and the sun " + S(sun) + ": " + S(want) + " the long way, " + S(got));
            }
            Assert.That(worst, Is.LessThan(1.5), at);
            Assert.That(offByOne, Is.LessThan(N / 500), "more than one step off");
            for (int i = 0; i <= 4000; i++)
            {
                Vector3 grey = Vector3.one * (i / 1000f);
                Assert.That(255.0 * MapLook.Post(WorldShort.Encode(grey)).x, Is.EqualTo(255.0 * MapLook.Post(MapLook.Encode(grey)).x).Within(0.1), "a grey of " + S(grey.x));
            }
        }

        /// What the short programs leave out because it does nothing in a map: a power in the haze, an exposure, a brightness, a
        /// weaker shadow. Who changes one of them must put it back into them (WorldLook.hlsl WorldShortOut, WorldLighting.hlsl
        /// WorldShortLit).
        [Test]
        public void WhatTheyLeaveOut_DoesNothing()
        {
            Assert.That(MapLook.FOG_DEPTH_CURVE, Is.EqualTo(1f), "the haze's curve");
            Assert.That(MapLook.TONEMAP_EXPOSURE, Is.EqualTo(1f), "the exposure");
            using (var b = new Built(MapStyle.Of(MapStyle.CARGO_CAGE)))
                Assert.That(b.Map.Sun.shadowStrength, Is.EqualTo(1f), "the sun's shadow");
        }

        /// The fighters' edge light without its power: what the long way gives, within a fiftieth of its colour.
        [Test]
        public void TheEdgeLight_IsTheSame()
        {
            for (int i = 0; i <= 100; i++)
                for (int k = 0; k <= 50; k++)
                {
                    float e = i / 100f, away = k / 50f, metres = Mathf.Lerp(CharacterModel.EDGE_FROM_M, CharacterModel.EDGE_TO_M, away);
                    float cover = WorldShort.EdgeRim(e, away) * Mathf.Lerp(CharacterModel.EDGE_NEAR, CharacterModel.EDGE_FAR, away);
                    Assert.That(cover, Is.EqualTo(CharacterModel.EdgeCover(1f - e, 1f, metres)).Within(0.021), S(e) + " from facing the camera, " + S(metres) + " m away");
                }
        }

        /// The sun's highlight of HIGH's program, worked out without the difference of two numbers close to each other: what URP's own
        /// gives (BRDF.hlsl DirectBRDFSpecular), for the roughness and the ways to look that a surface of a match can have.
        [Test]
        public void TheHighlight_IsTheSame()
        {
            var dice = new System.Random(5);
            float Any() => (float)(dice.NextDouble() * 2.0 - 1.0);
            int bright = 0;
            for (int i = 0; i < 40000; i++)
            {
                Vector3 sun = new Vector3(Any(), Mathf.Abs(Any()), Any()).normalized, camera = new Vector3(Any(), Any(), Any()).normalized;
                Vector3 h = (sun + camera).normalized;
                Vector3 n = (i % 2 == 0 ? new Vector3(Any(), Any(), Any()) : h + 0.2f * new Vector3(Any(), Any(), Any())).normalized;
                if (Vector3.Dot(n, sun) < 0.02f || Vector3.Dot(n, camera) < 0.02f || (sun + camera).magnitude < 0.2f)
                    continue;                                          // (not lit or not seen; the sun from right behind it)
                float roughness = 0.25f + 0.75f * (float)dice.NextDouble();
                double r = roughness * roughness, noh = Math.Max(Vector3.Dot(n, h), 0f), loh = Math.Max(Vector3.Dot(sun, h), 0f);
                double d = noh * noh * (r * r - 1.0) + 1.00001;
                double want = r * r / (d * d * Math.Max(0.1, loh * loh) * (4.0 * r + 2.0));
                Assert.That(WorldShort.Shine(n, sun, camera, roughness), Is.EqualTo(want).Within(want * 0.01 + 1e-4),
                    S(n) + " with the sun at " + S(sun) + ", seen from " + S(camera) + ", roughness " + S(roughness));
                bright += want > 1.0 ? 1 : 0;
            }
            Assert.That(bright, Is.GreaterThan(1000), "highlights among them");
        }

        /// The normal map in fewer steps: Godot's normalize(mix(NORMAL, the mapped normal, normal_map_depth)), mixed in the map's own
        /// space.
        [Test]
        public void TheRelief_IsTheSame()
        {
            var dice = new System.Random(11);
            float Any() => (float)(dice.NextDouble() * 2.0 - 1.0);
            for (int i = 0; i < 2000; i++)
            {
                Vector3 n = new Vector3(Any(), Any(), Any()).normalized, m = new Vector3(Any(), Any(), 0.3f + Mathf.Abs(Any())).normalized;
                Vector3 t = Vector3.Cross(n, new Vector3(Any(), Any(), Any())).normalized;
                float w = i % 2 == 0 ? 1f : -1f, depth = Mathf.Abs(Any());
                Vector3 b = Vector3.Cross(n, t) * w;
                Vector3 want = Vector3.Lerp(n, t * m.x + b * m.y + n * m.z, depth).normalized;
                Vector3 r = m * depth + new Vector3(0f, 0f, 1f - depth);
                Vector3 got = (t * r.x + Vector3.Cross(n, t) * (w * r.y) + n * r.z).normalized;
                Assert.That((want - got).magnitude, Is.LessThan(1e-4f), S(n) + ", " + S(m) + " x " + S(depth));
            }
        }

        /// The shade between a container's ribs with one root: Godot's smoothstep of the slope that map_kit.gd's paint takes from the
        /// normal, for every way a surface can face (and for a normal between two corners, which is a little short).
        [Test]
        public void TheRibsShade_IsTheSame()
        {
            for (int a = 0; a <= 360; a++)
                for (int h = -20; h <= 20; h++)
                    foreach (float length in new[] { 1f, 0.9f })
                    {
                        float y = h / 20f, side = Mathf.Sqrt(1f - y * y);
                        var n = new Vector3(side * Mathf.Cos(a * Mathf.Deg2Rad), y, side * Mathf.Sin(a * Mathf.Deg2Rad));
                        Vector2 xz = new Vector2(n.x + 0.0001f, n.z).normalized;
                        float slope = Mathf.Abs(n.y) > 0.7f ? new Vector2(n.x, n.z).magnitude * 1.6f : Mathf.Min(Mathf.Abs(xz.x), Mathf.Abs(xz.y));
                        float want = Mathf.SmoothStep(0f, 1f, (slope - 0.03f) / (0.3f - 0.03f));
                        n *= length;
                        float all = Vector3.Dot(n, n), flat = n.x * n.x + n.z * n.z, least = Mathf.Min(Mathf.Abs(n.x), Mathf.Abs(n.z));
                        if (Mathf.Abs(n.y * n.y - 0.49f * all) < 1e-3f)
                            continue;                                                          // (on the edge between the two: either)
                        bool top = n.y * n.y > 0.49f * all;
                        float over = top ? 2.56f * flat : least * least, under = top ? all : flat;
                        float got = over / Mathf.Sqrt(Mathf.Max(over * under, 0.0001f));
                        float t = Mathf.Clamp01(got * 3.7037f - 0.111111f);
                        Assert.That(t * t * (3f - 2f * t), Is.EqualTo(want).Within(0.01f), S(n) + ": a slope of " + S(slope));
                    }
        }

        sealed class Built : IDisposable
        {
            readonly GameObject parent = new GameObject("WorldShortTests map");
            readonly IDisposable row;
            public readonly MapBuilder Map;

            public Built(MapStyle style)
            {
                row = GodotRow.Use(style);
                Map = new MapBuilder();
                Map.Build(parent.transform);
            }

            public void Dispose()
            {
                Map.Dispose();
                row.Dispose();
                Object.DestroyImmediate(parent);
            }
        }

        /// The walls have no fill light (its culling mask leaves them out), and a number knows no mask: their materials say so, and
        /// what hangs on a wall and stands on the floor as well has two.
        [Test]
        public void TheFillLight_LeavesTheWallsOut()
        {
            foreach (MapStyle style in new[] { MapStyle.Of(MapStyle.CARGO_CAGE), GodotRow.Row })
                using (var b = new Built(style))
                {
                    int walls = 0, others = 0;
                    foreach (MeshRenderer mr in b.Map.Root.GetComponentsInChildren<MeshRenderer>(true))
                        foreach (Material m in mr.sharedMaterials)
                        {
                            if (m.shader.name != "WolfArena/World Map" && m.shader.name != "WolfArena/World Container")
                                continue;
                            bool wall = mr.gameObject.layer == Layers.Walls;
                            Assert.That(m.GetFloat("_FillLit"), Is.EqualTo(wall ? 0f : 1f), mr.name + ": " + m.name);
                            walls += wall ? 1 : 0;
                            others += wall ? 0 : 1;
                        }
                    Assert.That(walls, Is.GreaterThan(3), "wall materials");
                    Assert.That(others, Is.GreaterThan(20), "the others");
                }
        }

        /// The fill light is a number in a short program, the lamp's own colour and way; the lamp itself is on where the long way draws.
        [Test]
        public void TheFillLight_IsANumberWhereAShortProgramDraws()
        {
            using (var b = new Built(MapStyle.Of(MapStyle.CARGO_CAGE)))
            {
                TheNumbersAre(b.Map.Fill);
                for (int g = 0; g < 4; g++)
                {
                    b.Map.ApplyQuality(g);
                    Assert.That(b.Map.Fill.enabled, Is.EqualTo(PROGRAMS[g] == ""), "the lamp, level " + g);
                    Assert.That(b.Map.Sun.enabled, Is.True, "the sun, level " + g);
                }
                WorldShort.On = false;
                b.Map.ApplyQuality(0);
                Assert.That(b.Map.Fill.enabled, Is.True, "the way back");
            }
        }

        /// Each hall has its own: the second one's is not that of the hall that stood before it (the warm-up's, or an earlier match's).
        [Test]
        public void TheFillLight_IsTheHallsOwn()
        {
            Vector3 before;
            using (var first = new Built(MapStyle.Of(MapStyle.CARGO_CAGE)))
                before = first.Map.Fill.transform.forward;
            var parent = new GameObject("WorldShortTests second hall");
            using (GodotRow.Use(MapStyle.Of(MapStyle.COACH_SHED)))
            {
                var second = new CoachShedBuilder();
                try
                {
                    second.Build(parent.transform);
                    TheNumbersAre(second.Fill);
                    Assert.That(Vector3.Angle(before, second.Fill.transform.forward), Is.GreaterThan(30f), "(it comes from another side)");
                }
                finally
                {
                    second.Dispose();
                    Object.DestroyImmediate(parent);
                }
            }
        }

        // the short programs' numbers are this lamp's
        static void TheNumbersAre(Light fill)
        {
            Vector4 to = Shader.GetGlobalVector(WorldShort.FillDirId), light = Shader.GetGlobalVector(WorldShort.FillLightId);
            Vector3 want = -fill.transform.forward;
            Assert.That(new[] { to.x, to.y, to.z }, Is.EqualTo(new[] { want.x, want.y, want.z }).Within(1e-6f), "towards it");
            Color c = fill.color.linear;
            float e = fill.intensity;
            Assert.That(new[] { light.x, light.y, light.z }, Is.EqualTo(new[] { c.r * e, c.g * e, c.b * e }).Within(1e-6f), "its light");
            Assert.That(light.x + light.y + light.z, Is.GreaterThan(0.01f), "it has some");
        }

        /// The shaders' text has the twins' formulas and numbers.
        [Test]
        public void TheShadersDrawTheSums()
        {
            string curve = File.ReadAllText("Assets/WolfArena/Shaders/ShortCurve.hlsl"), look = File.ReadAllText("Assets/WolfArena/Shaders/WorldLook.hlsl"),
                glow = File.ReadAllText("Assets/WolfArena/Shaders/Resources/Glow.shader"),
                character = File.ReadAllText("Assets/WolfArena/Shaders/Resources/Character.shader"),
                light = File.ReadAllText("Assets/WolfArena/Shaders/WorldLighting.hlsl"),
                container = File.ReadAllText("Assets/WolfArena/Shaders/Resources/WorldContainer.shader");
            Assert.That(curve, Does.Contain("return (c * (c * (c * half(1.88127) + half(0.353982)) + half(0.0602043)) + half(0.000119394)) / (c * half(1.30365) + half(1.0));"));
            Assert.That(look, Does.Contain("half3 c = max((e * (e * _WorldShortA.x + _WorldShortA.y) + _WorldShortA.z)"));
            Assert.That(look, Does.Contain("/ (e * (e * _WorldShortA.w + _WorldShortB.x) + half(1.0)), _WorldShortB.z);"));
            Assert.That(look, Does.Contain("return saturate(grey + (c - grey) * _WorldShortB.y);"));
            Assert.That(glow, Does.Contain("c = WorldShortTone(c + light - c * light * (half(1.0) / _GlowValues.w));"));
            Assert.That(glow, Does.Contain("_GlowEncoded > 0.5 ? c : WorldShortLinear(c)"));
            Assert.That(look, Does.Contain("return max((x * half(3.33885) + s * half(1.42982) - half(0.041466)) / (x * half(0.215418) + s * half(3.51005) + half(1.0)), half(0.0));"));
            Assert.That(character, Does.Contain("return e * lerp(e * e, half(0.62) + half(0.38) * e, farther)"));
            Assert.That(character, Does.Contain("albedo.rgb = max(albedo.rgb, albedo.rgb * half(0.5) + half3(0.018, 0.020, 0.022));"));
            Assert.That(CharacterModel.DARKEST, Is.EqualTo(new Vector3(0.018f, 0.020f, 0.022f)));
            Assert.That(character, Does.Contain("* (pow(away, half(16.0) - half(16.0) * roughness) * (half(1.0) - metallic) * (_Rim * half(PI)));"));
            Assert.That(character, Does.Contain("sunLight += rim * (_MainLightColor.rgb * ((half(1.0) - cover) * (half(1.0) - WorldHaze)));"),
                "the haze takes its part of the sun's rim, as WorldBuffer does the long way");
            Assert.That(light, Does.Contain("relief = relief * depth + half3(0.0, 0.0, half(1.0) - depth);"));
            Assert.That(light, Does.Contain("return normalize(tangentWS.xyz * relief.x + cross(normalWS, tangentWS.xyz) * (tangentWS.w * relief.y) + normalWS * relief.z);"));
            Assert.That(light, Does.Contain("half r = max(roughness * roughness, half(0.0078125));"));
            Assert.That(light, Does.Contain("half3 h = (half3)_MainLightPosition.xyz + viewWS, off = cross(normalWS, h);"));
            Assert.That(light, Does.Contain("half both = dot(h, h), on = r * max(dot(normalWS, h), half(0.0));"));
            Assert.That(light, Does.Contain("half k = r * both / max(dot(off, off) + on * on, half(0.0001));"));
            Assert.That(light, Does.Contain("return min(k * k / ((half(4.0) * r + half(2.0)) * max(half(0.1), half(0.25) * both)), half(1000.0));"));
            Assert.That(container, Does.Contain("half over = top ? half(2.56) * flat : least * least, under = top ? all : flat;"));
            Assert.That(container, Does.Contain("half slope = over * rsqrt(max(over * under, half(0.0001)));"));
            Assert.That(container, Does.Contain("half t = saturate(slope * half(3.7037) - half(0.111111));"));
            Assert.That(container, Does.Contain("float ceilIn = step(0.4, -side.y) * step(1.0, p.y) * step(p.y, 2.53) * step(abs(p.z), 1.167);"),
                "the walk-through container's dark is inside its walls (their outer side lies at 1.167 m or beyond)");
        }
    }
}
