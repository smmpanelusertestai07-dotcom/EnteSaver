// sp-lineup lane (F05), tests only: the lobby stage's look (Scripts/Game/World/LobbyLook.cs), lobby.gd _build_stage's
// environment as the world shaders draw it: the global shader values it gives them (the Filmic tone map at exposure
// 0.95 and white 4, the adjustment, the exponential fog, the ambient colour, the lights' specular) and what each graphics
// level changes (_apply_quality: the 8-bit buffer on LOW, the key light's shadow and so its pass of its own from MEDIUM
// up); how it shares those values with a map's look (MapLook: the look turned on last draws, the other draws again when
// it goes); its C# twin of the shaders' maths with the lobby's values, against numbers worked out apart from the port
// (Godot's formulas in double precision); and the world shaders it changed compiling for the phone with the key light's
// shadow on (_ADDITIONAL_LIGHT_SHADOWS: URP sets it once the level's pipeline asset draws additional lights' shadows).
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Core.Rules;
using WolfArena.Game.World;
using Object = UnityEngine.Object;
using ShaderType = UnityEditor.Rendering.ShaderType;

namespace WolfArena.Game.Tests.World
{
    public class LobbyLookTests
    {
        static readonly Vector3 KEY = new Vector3(3.1f, 4f, -2.7f);
        static readonly Color AMBIENT = new Color(0.1f, 0.08f, 0.12f, 1f);

        int mapLevelWas;
        IDisposable row;

        [SetUp]
        public void SetUp()
        {
            Assert.That(LobbyLook.IsOn || MapLook.IsOn, Is.False, "no look is on before a test");
            mapLevelWas = MapLook.Level;
            row = GodotRow.Use();               // the map's values here are the Godot game's
        }

        [TearDown]
        public void TearDown()
        {
            while (LobbyLook.IsOn)
                LobbyLook.Clear();
            while (MapLook.IsOn)
                MapLook.Clear();
            MapLook.SetLevel(mapLevelWas);
            row.Dispose();
        }

        static Vector4 Global(int id) => Shader.GetGlobalVector(id);

        /// The lobby's values on the world shaders at the graphics level `level`.
        static void AssertLobby(int level, string what)
        {
            Assert.That(Shader.GetGlobalFloat(MapLook.LookOnId), Is.EqualTo(1f), what + ": a look is on");
            Vector3 fog = LobbyLook.FogColor;
            Assert.That(Global(MapLook.FogColorId), Is.EqualTo(new Vector4(fog.x, fog.y, fog.z, 0.0045f)),
                what + ": the fog's colour, w its exponential density");
            Assert.That(Global(MapLook.FogParamsId), Is.EqualTo(Vector4.zero), what + ": no depth fog");
            Assert.That(Global(MapLook.ToneId), Is.EqualTo(new Vector4(0.95f, 1f / MapLook.Filmic(4f), 1f, 0f)),
                what + ": FILMIC, exposure 0.95, white 4.0, brightness 1");
            Assert.That(Global(MapLook.AdjustId), Is.EqualTo(new Vector4(1.1f, 1.18f, 0f, 0f)), what + ": contrast, saturation");
            Assert.That(Global(MapLook.AmbientHorizonId), Is.EqualTo(new Vector4(AMBIENT.r, AMBIENT.g, AMBIENT.b, 0f)),
                what + ": the ambient colour");
            foreach (int id in new[] { MapLook.AmbientBelowId, MapLook.AmbientBelow2Id, MapLook.AmbientAboveId, MapLook.AmbientAbove2Id })
                Assert.That(Global(id), Is.EqualTo(Vector4.zero), what + ": the same ambient from every side (COLOR)");
            Assert.That(Shader.GetGlobalFloat(MapLook.FillSpecularId), Is.EqualTo(0.5f), what + ": light_specular's default");
            Assert.That(Global(StageLight.ShapeId), Is.EqualTo(new Vector4(0.8f, 0.6f, 0.625f, 1f)), what + ": the lamps' own numbers");
            var sky = Shader.GetGlobalTexture(StageLight.SkyId) as Cubemap;
            Assert.That(sky, Is.Not.Null, what + ": the sky its surfaces reflect");
            Assert.That((sky.width, sky.mipmapCount), Is.EqualTo((StageLight.SKY_SIZE, StageLight.SKY_SIZES)));
            StageLight.Follow();
            Assert.That(Shader.IsKeywordEnabled(StageLight.KEYWORD), Is.True, what + ": the stage's own light");
            bool own = level >= 1;
            Assert.That(Global(MapLook.PassesId), Is.EqualTo(new Vector4(own ? 1f : 0f, own ? 0f : 1f, 0f, 0f)),
                what + (own ? ": the key light's pass of its own, no clip" : ": one pass, the 8-bit buffer clips"));
            Assert.That(Shader.GetGlobalFloat(MapLook.LowId), Is.EqualTo(0f), what + ": the short way is for the map's tone alone");
            Assert.That(Global(LobbyLook.OwnLightId), Is.EqualTo(own ? new Vector4(KEY.x, KEY.y, KEY.z, 1f) : Vector4.zero),
                what + (own ? ": the key light (its shadow) has its own pass" : ": no light with a pass of its own"));
        }

        /// The map's values at the graphics level `level`, its fill's specular 0.2.
        static void AssertMap(int level, string what)
        {
            Assert.That(Shader.GetGlobalFloat(MapLook.LookOnId), Is.EqualTo(1f), what + ": a look is on");
            Vector3 fog = MapLook.FogColor;
            Assert.That(Global(MapLook.FogColorId), Is.EqualTo(new Vector4(fog.x, fog.y, fog.z, 0f)), what + ": the map's fog");
            Assert.That(Global(MapLook.FogParamsId), Is.EqualTo(new Vector4(38f, 1f / 37f, 1f, 0.35f)), what + ": its depth fog");
            Assert.That(Global(MapLook.ToneId), Is.EqualTo(new Vector4(1f, 1f / MapLook.Filmic(6f), 1f, MapStyle.Current.Depth)), what + ": its tone");
            Assert.That(Global(MapLook.AdjustId), Is.EqualTo(new Vector4(1.06f, 1.18f, 0f, 0f)), what + ": its adjustment");
            Assert.That((Vector3)Global(MapLook.AmbientBelowId), Is.EqualTo(MapLook.AMBIENT_BELOW_1), what + ": the sky's ambient");
            Assert.That(Shader.GetGlobalFloat(MapLook.FillSpecularId), Is.EqualTo(0.2f), what + ": its fill's specular");
            StageLight.Follow();
            Assert.That(Shader.IsKeywordEnabled(StageLight.KEYWORD), Is.False, what + ": a match has none of the stage's light");
            bool own = level >= 1;
            Assert.That(Global(MapLook.PassesId), Is.EqualTo(new Vector4(own ? 1f : 0f, own ? 0f : 1f, 0f, 0f)), what + ": its passes");
            Assert.That(Shader.GetGlobalFloat(MapLook.LowId), Is.EqualTo(own ? 0f : 1f), what + ": the short way through the tone on LOW");
            Assert.That(Global(LobbyLook.OwnLightId), Is.EqualTo(Vector4.zero), what + ": only the sun has a pass of its own");
        }

        [Test]
        public void TheLook_GivesTheWorldShadersTheStagesEnvironment_PerLevel()
        {
            LobbyLook.Apply(1, KEY, AMBIENT);
            Assert.That(LobbyLook.IsOn, Is.True);
            Assert.That((LobbyLook.Level, LobbyLook.KeyLight, LobbyLook.Ambient), Is.EqualTo((1, KEY, AMBIENT)));
            AssertLobby(1, "MEDIUM");
            LobbyLook.SetLevel(0);
            AssertLobby(0, "LOW");
            LobbyLook.SetLevel(3);
            AssertLobby(3, "EXTREME");
            LobbyLook.SetLevel(2);
            AssertLobby(2, "HIGH");
            LobbyLook.SetLevel(-4);
            Assert.That(LobbyLook.Level, Is.EqualTo(0), "below LOW is LOW");
            LobbyLook.SetLevel(9);
            Assert.That(LobbyLook.Level, Is.EqualTo(3), "above EXTREME is EXTREME");

            LobbyLook.Clear();
            Assert.That(LobbyLook.IsOn, Is.False);
            Assert.That(Shader.GetGlobalFloat(MapLook.LookOnId), Is.EqualTo(0f), "no look: the colours as they are");
            Assert.That(Global(LobbyLook.OwnLightId), Is.EqualTo(Vector4.zero));
            Assert.That(Global(MapLook.FogColorId).w, Is.EqualTo(0f), "no exponential fog");
            LobbyLook.Clear();
            Assert.That(LobbyLook.IsOn || Shader.GetGlobalFloat(MapLook.LookOnId) != 0f, Is.False, "a Clear with none on changes nothing");
        }

        [Test]
        public void TwoStages_KeepTheLookOnUntilTheLastGoes()
        {
            LobbyLook.Apply(2, KEY, AMBIENT);
            LobbyLook.Apply(2, KEY, AMBIENT);
            LobbyLook.Clear();
            Assert.That(LobbyLook.IsOn, Is.True, "one stage is still built");
            AssertLobby(2, "one stage left");
            LobbyLook.Clear();
            Assert.That(LobbyLook.IsOn, Is.False);
            Assert.That(Shader.GetGlobalFloat(MapLook.LookOnId), Is.EqualTo(0f));
        }

        /// The shader warm-up's map can outlive the boot screen into the lobby, and an arena's map is built before the
        /// lobby's scene has gone: the look turned on last draws, the other draws again when it goes, each level and the
        /// map's fill specular kept meanwhile.
        [Test]
        public void ALobbyAndAMap_ShareTheLook_TheOneTurnedOnLastDraws()
        {
            MapLook.Apply();                        // the warm-up's map
            MapLook.SetLevel(2);
            MapLook.SetFillSpecular(0.2f);
            AssertMap(2, "the map alone");
            LobbyLook.Apply(2, KEY, AMBIENT);       // the lobby's stage over it
            AssertLobby(2, "the lobby over the map");
            MapLook.SetLevel(0);
            MapLook.SetFillSpecular(0.2f);
            AssertLobby(2, "the map's level and fill change under the lobby");
            MapLook.Clear();                        // the warm-up's map goes
            Assert.That(MapLook.IsOn, Is.False);
            AssertLobby(2, "the map gone, the lobby stays");

            MapLook.Apply();                        // the arena's map, built before the lobby's scene has gone
            AssertMap(0, "a map over the lobby (the level it was given meanwhile)");
            LobbyLook.SetLevel(1);
            AssertMap(0, "the lobby's level changes under the map");
            LobbyLook.Clear();                      // the lobby goes
            AssertMap(0, "the lobby gone, the map stays");

            LobbyLook.Apply(0, KEY, AMBIENT);       // back in the lobby, the arena's map still there
            AssertLobby(0, "the lobby over the map again");
            LobbyLook.SetLevel(2);
            AssertLobby(2, "the lobby's level changes while it draws");
            MapLook.Clear();
            AssertLobby(2, "the map gone again");
            LobbyLook.Clear();
            Assert.That(Shader.GetGlobalFloat(MapLook.LookOnId), Is.EqualTo(0f), "both gone: no look");
        }

        /// The boot's warm-up draws the match's map and fighters, and the lobby opens while it still does: its draws keep the
        /// match's variants of the world shaders (a program made for the lobby's is of no use in a match).
        [Test]
        public void TheBootsWarmUp_KeepsTheMatchsLight_OnceTheLobbyIsOpen()
        {
            var screen = new GameObject("LobbyLookTests screen");
            var warmup = new GameObject("LobbyLookTests warm-up");
            var picture = new RenderTexture(16, 16, 16);
            try
            {
                var lobbyCamera = screen.AddComponent<Camera>();
                warmup.AddComponent<ShaderWarmup>();    // (nothing of it runs outside Play mode)
                var inside = new GameObject("camera");
                inside.transform.SetParent(warmup.transform);
                var warm = inside.AddComponent<Camera>();
                warm.targetTexture = picture;
                MapLook.Apply();                        // the warm-up's map
                StageLight.Follow(warm);
                Assert.That(Shader.IsKeywordEnabled(StageLight.KEYWORD), Is.False, "on the boot screen");
                LobbyLook.Apply(2, KEY, AMBIENT);       // the lobby's stage over it
                StageLight.Follow(lobbyCamera);
                Assert.That(Shader.IsKeywordEnabled(StageLight.KEYWORD), Is.True, "the lobby's own camera");
                StageLight.Follow(warm);
                Assert.That(Shader.IsKeywordEnabled(StageLight.KEYWORD), Is.False, "the warm-up's, over the lobby");
                warm.targetTexture = null;
            }
            finally
            {
                Object.DestroyImmediate(screen);
                Object.DestroyImmediate(warmup);
                Object.DestroyImmediate(picture);
            }
        }

        /// The C# twin of WorldLook.hlsl with the lobby's values (the shaders do the same per fragment), against Godot's
        /// formulas worked out apart from the port in double precision.
        [Test]
        public void TheTwin_ShowsWhatGodotsFormulasGive()
        {
            const float E = 2e-5f;
            Assert.That(1f / MapLook.Filmic(LobbyLookRules.TONEMAP_WHITE), Is.EqualTo(1.2011038f).Within(E), "1 / filmic(white 4)");
            Vector3 fog = LobbyLook.FogColor;
            Assert.That(new[] { fog.x, fog.y, fog.z }, Is.EqualTo(new[] { 0.2140411f, 0.3931231f, 0.4769998f }).Within(E),
                "the haze (0.50, 0.66, 0.72) made linear (our evening's blue air: Tools/ported_from/look.txt, THE LOBBY'S YARD)");
            Vector3 zero = Vector3.zero;
            Vector3 Grey(float v) => new Vector3(v, v, v);
            void Same(Vector3 got, Vector3 want, string what) =>
                Assert.That(new[] { got.x, got.y, got.z }, Is.EqualTo(new[] { want.x, want.y, want.z }).Within(E), what);

            Same(LobbyLook.Display(Grey(0.2f), zero, 0f, 1), Grey(0.5124578f), "a 0.2 grey next to the camera");
            Same(LobbyLook.Display(Grey(0.2f), zero, 0f, 0), Grey(0.5124578f), "the same on LOW (nothing clips)");
            Same(LobbyLook.Display(new Vector3(0.6f, 0.3f, 0.1f), zero, 0f, 1), new Vector3(0.8096170f, 0.6172938f, 0.3130716f),
                "a warm colour: the contrast and the saturation");
            // the key light in a pass of its own (MEDIUM up) shows much brighter than in the base pass (LOW)
            Same(LobbyLook.Buffer(Grey(0.15f), Grey(0.4f), 0f, 1), Grey(1.0634195f), "0.15 lit and a 0.4 key: the buffer, two passes");
            Same(LobbyLook.Display(Grey(0.15f), Grey(0.4f), 0f, 1), Grey(0.9105067f), "the same shown");
            Same(LobbyLook.Buffer(Grey(0.15f), Grey(0.4f), 0f, 0), Grey(0.7499862f), "LOW: one pass");
            Same(LobbyLook.Display(Grey(0.15f), Grey(0.4f), 0f, 0), Grey(0.7552830f), "LOW shown");
            // without the glow (LOW) the 8-bit buffer clips at 1.0; from MEDIUM up it keeps more for the tone map
            Same(LobbyLook.Buffer(Grey(3f), zero, 0f, 1), Grey(1.5771916f), "a bright 3.0's buffer, MEDIUM");
            Same(LobbyLook.Buffer(Grey(3f), zero, 0f, 0), Grey(1f), "LOW: clipped");
            Same(LobbyLook.Display(Grey(3f), zero, 0f, 0), Grey(0.8865526f), "LOW shown");
            Same(LobbyLook.Display(Grey(3f), zero, 0f, 1), Grey(1f), "MEDIUM shown: white");
            // the exponential fog: 8.6 % at 20 m, toward its cool colour; the key light's pass fades with it
            Assert.That(LobbyLookRules.FogAmount(20f), Is.EqualTo(0.0860688f).Within(1e-6f));
            Same(LobbyLook.Display(Grey(0.2f), zero, 20f, 1), new Vector3(0.5112850f, 0.5324409f, 0.5418739f), "a 0.2 grey 20 m away");
            Same(LobbyLook.Display(Grey(0.15f), Grey(0.4f), 20f, 1), new Vector3(0.9026982f, 0.9108277f, 0.9143872f),
                "0.15 lit and a 0.4 key, 20 m away");
        }

        /// The shaders the lobby's look changed (the world map's, the containers', the fighters') compile for the phone's
        /// APIs with the key light's shadow on and off (MapBuilderTests and CharacterLookTests compile their other
        /// variants, LobbyAuraTests the aura's; MapBuilderTests.WorldShaders_CompileForThePhone says why the vertex
        /// stage's compile checks both stages).
        [Test]
        public void TheLitShaders_CompileForThePhone_WithTheKeyLightsShadow()
        {
            string[][] keywordSets =
            {
                new[] { "_ADDITIONAL_LIGHTS" },
                new[] { "_ADDITIONAL_LIGHTS", "_ADDITIONAL_LIGHT_SHADOWS", "_SHADOWS_SOFT" },
                new[] { "_MAIN_LIGHT_SHADOWS", "_SHADOWS_SOFT_LOW", "_ADDITIONAL_LIGHTS", "_ADDITIONAL_LIGHT_SHADOWS" },
                new[] { StageLight.KEYWORD, "_ADDITIONAL_LIGHTS" },
                new[] { StageLight.KEYWORD, "_ADDITIONAL_LIGHTS", "_ADDITIONAL_LIGHT_SHADOWS", "_SHADOWS_SOFT" },
            };
            var problems = new List<string>();
            int compiled = 0;
            foreach (string name in new[] { MapMaterials.MapShader, MapMaterials.ContainerShader, CharacterModel.SurfaceShader })
            {
                Shader shader = MapMaterials.LoadShader(name);
                Assert.That(shader, Is.Not.Null, name);
                if (ShaderUtil.ShaderHasError(shader))
                    foreach (ShaderMessage m in ShaderUtil.GetShaderMessages(shader))
                        problems.Add(name + ": " + m.message);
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
                                ShaderData.VariantCompileInfo info = pass.CompileVariant(ShaderType.Vertex, keywords, platform,
                                    BuildTarget.Android);
                                compiled++;
                                string what = name + " pass " + pass.Name + " " + platform + " [" + string.Join(" ", keywords) + "]";
                                if (!info.Success)
                                    problems.Add(what + ": does not compile");
                                foreach (ShaderMessage m in info.Messages)
                                    if (m.severity == ShaderCompilerMessageSeverity.Error)
                                        problems.Add(what + ": " + m.message + " " + m.messageDetails + " (" + m.file + ":" + m.line + ")");
                                if (info.ShaderData == null || info.ShaderData.Length == 0)
                                    problems.Add(what + ": no code");
                            }
                    }
                }
            }
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
            Assert.That(compiled, Is.GreaterThanOrEqualTo(3 * 2 * 3), "variants compiled");
        }
    }
}
