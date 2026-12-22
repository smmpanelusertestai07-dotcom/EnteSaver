// Looks lane, tests only: when the glow draws (Scripts/Game/World/GlowPass.cs: from MEDIUM up in the lobby and on a map,
// one switch, only the camera that fills the screen and the warm-ups'), with which values, that its shader compiles for
// the phone, and that every shader the 3D world is drawn with writes into Godot's 3D buffer while the glow is on (one that
// did not would shine four times too bright). What it draws: Tests/Core.Rules/GlowRulesTests.cs compares the same sums
// with Godot's frames; the Editor of the tests has no renderer.
using System;
using System.Collections.Generic;
using System.Linq;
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
using ShaderType = UnityEditor.Rendering.ShaderType;

namespace WolfArena.Game.Tests.World
{
    public class GlowPassTests
    {
        static readonly ShaderCompilerPlatform[] PhoneApis = { ShaderCompilerPlatform.Vulkan, ShaderCompilerPlatform.GLES3x };
        readonly List<Object> made = new List<Object>();
        Camera camera;
        int mapLevelWas;

        [SetUp]
        public void SetUp()
        {
            Assert.That(LobbyLook.IsOn || MapLook.IsOn, Is.False, "no look is on before a test");
            Assert.That(GlowPass.Enabled, Is.True, "the glow is on in the game");
            mapLevelWas = MapLook.Level;
            camera = Made(new GameObject("GlowPassTests camera")).AddComponent<Camera>();
        }

        [TearDown]
        public void TearDown()
        {
            GlowPass.Enabled = true;
            while (LobbyLook.IsOn)
                LobbyLook.Clear();
            while (MapLook.IsOn)
                MapLook.Clear();
            MapLook.SetLevel(mapLevelWas);
            foreach (Object o in made)
                Object.DestroyImmediate(o);
            made.Clear();
        }

        T Made<T>(T o) where T : Object
        {
            made.Add(o);
            return o;
        }

        static void Lobby(int level) => LobbyLook.Apply(level, Vector3.up, Color.grey);

        [Test]
        public void NothingGlowsWithoutALook()
        {
            for (int g = 0; g < 4; g++)
            {
                MapLook.SetLevel(g);
                Assert.That(GlowPass.Wanted(camera), Is.False, "level " + g);
            }
        }

        [Test]
        public void TheLobbyGlowsFromMediumUp_AndOneSwitchTurnsItOff()
        {
            Lobby(0);
            for (int g = 0; g < 4; g++)
            {
                LobbyLook.SetLevel(g);
                Assert.That(GlowPass.Wanted(camera), Is.EqualTo(g >= 1), "glow_enabled = g >= 1, level " + g);
                GlowPass.Enabled = false;
                Assert.That(GlowPass.Wanted(camera), Is.False, "switched off, level " + g);
                GlowPass.Enabled = true;
            }
            Vector4 v = GlowPass.Values;
            Assert.That((v.x, v.y, v.z), Is.EqualTo((1f, 0.06f, 0.55f)), "glow_hdr_threshold, glow_bloom, glow_intensity");
            Assert.That(v.w, Is.EqualTo(1.8247963).Within(1e-5), "tonemap_white 4.0 as sRGB");
        }

        [Test]
        public void AMapGlowsFromMediumUp_AndOneSwitchTurnsItOff()
        {
            MapLook.Apply();
            for (int g = 0; g < 4; g++)
            {
                MapLook.SetLevel(g);
                Assert.That(GlowPass.Wanted(camera), Is.EqualTo(g >= 1), "glow_enabled = g >= 1, level " + g);
                GlowPass.Enabled = false;
                Assert.That(GlowPass.Wanted(camera), Is.False, "switched off, level " + g);
                GlowPass.Enabled = true;
            }
            Vector4 v = GlowPass.Values;
            Assert.That((v.x, v.y, v.z), Is.EqualTo((1.05f, 0f, 0.55f)), "glow_hdr_threshold, glow_bloom, glow_intensity");
            Assert.That(v.w, Is.EqualTo(2.1707795).Within(1e-5), "tonemap_white 6.0 as sRGB");
            Assert.That(ArenaLookRules.TONEMAP_WHITE, Is.EqualTo(MapLook.TONEMAP_WHITE), "one white point");
        }

        [Test]
        public void TheLookThatDrawsHasItsOwnGlow()
        {
            MapLook.Apply();
            MapLook.SetLevel(0);
            Lobby(2);
            Assert.That(GlowPass.Wanted(camera), Is.True, "the lobby on HIGH draws over a map on LOW");
            Assert.That(GlowPass.Values.y, Is.EqualTo(LobbyLookRules.GLOW_BLOOM));
            LobbyLook.Clear();
            Assert.That(GlowPass.Wanted(camera), Is.False, "the map again, on LOW");
            Assert.That(GlowPass.Values.y, Is.EqualTo(ArenaLookRules.GLOW_BLOOM));
        }

        [Test]
        public void OnlyTheScreensCameraGlows_AndTheWarmUpsDrawsIntoTheSameTarget()
        {
            Lobby(1);
            Assert.That(GlowPass.Wanted(camera), Is.True);
            var picture = Made(new RenderTexture(16, 16, 16));
            camera.targetTexture = picture;
            Assert.That(GlowPass.Wanted(camera), Is.False, "the minimap, the results' hero: a picture of its own");
            camera.targetTexture = null;
            camera.cameraType = CameraType.Preview;
            Assert.That(GlowPass.Wanted(camera), Is.False, "the Editor's previews");

            // ShaderWarmup.cs: its camera sits under it and draws into a texture
            var warmup = Made(new GameObject("warm-up"));
            warmup.AddComponent<ShaderWarmup>();        // (nothing of it runs outside Play mode)
            var inside = new GameObject("camera");
            inside.transform.SetParent(warmup.transform);
            var warmCamera = inside.AddComponent<Camera>();
            warmCamera.targetTexture = picture;
            Assert.That(GlowPass.Wanted(warmCamera), Is.True, "a phone's program belongs to the kind of target it draws into");
            warmCamera.targetTexture = null;
        }

        [Test]
        public void TheBootsWarmUpDrawsIntoTheFirstMatchsTarget()
        {
            var warmup = Made(new GameObject("warm-up"));
            warmup.AddComponent<ShaderWarmup>();        // (nothing of it runs outside Play mode)
            var inside = new GameObject("camera");
            inside.transform.SetParent(warmup.transform);
            var warm = inside.AddComponent<Camera>();
            warm.targetTexture = Made(new RenderTexture(16, 16, 16));
            var game = new GameState(new EmptyFiles(), null, null, new MatchLog());
            Services.Register(game);
            try
            {
                MapLook.Apply();                        // the warm-up's map
                for (int g = 0; g < 4; g++)
                {
                    game.Settings["graphics"] = (long)g;
                    MapLook.SetLevel(2);                // as the app starts: no match has given the look a level yet
                    bool boot = GlowPass.Wanted(warm);
                    Lobby(g);                           // the lobby opens while the warm-up still draws
                    bool lobby = GlowPass.Wanted(warm);
                    LobbyLook.Clear();
                    MapLook.SetLevel(g);                // the first match (ArenaSetup.Apply)
                    bool match = GlowPass.Wanted(camera);
                    Assert.That((boot, lobby), Is.EqualTo((match, match)), "on the boot screen and over the lobby, level " + g);
                }
            }
            finally
            {
                Services.Reset();
                warm.targetTexture = null;
            }
        }

        [Test]
        public void TheEffectsWarmUpDrawsIntoTheMatchsTarget()
        {
            // Effects.WarmUp (a match's prep phase): every effect once before a camera of its own, into a small texture
            MapLook.Apply();
            var ctx = Made(new GameObject("GlowPassTests ctx"));
            EffectsRunner effects = Effects.Scene(ctx.transform);
            try
            {
                Effects.WarmUp(ctx.transform);
                var warm = effects.GetComponentInChildren<Camera>();
                Assert.That(warm != null && warm.targetTexture != null, Is.True, "the warm-up's camera and its texture");
                Made(warm.targetTexture);
                for (int g = 0; g < 4; g++)
                {
                    MapLook.SetLevel(g);
                    Assert.That(GlowPass.Wanted(warm), Is.EqualTo(GlowPass.Wanted(camera)), "as the match's camera, level " + g);
                }
            }
            finally
            {
                effects.Release();
                Object.DestroyImmediate(effects.gameObject);        // (before its texture: TearDown)
            }
        }

        /// <summary>On Vulkan a GPU program is made for a target's formats and samples: the warm-up's texture has those of the
        /// match's view at the level the match plays on (2 samples from HIGH up, 4 on a chip that has no 2), or the first shot
        /// makes its programs again, in the fight.</summary>
        [Test]
        public void TheEffectsWarmUpsTextureHasTheMatchsFormatsAndSamples([Values(0, 1, 2, 3)] int level, [Values(2, 4)] int fewest)
        {
            Func<RenderTextureDescriptor, int> gpu = GraphicsLevels.GpuSamples;
            var ctx = Made(new GameObject("GlowPassTests ctx"));
            EffectsRunner effects = Effects.Scene(ctx.transform);
            try
            {
                GraphicsLevels.GpuSamples = target => target.msaaSamples >= fewest ? target.msaaSamples : 1;
                MapLook.Apply();
                MapLook.SetLevel(level);                // (ArenaSetup.Begin: before the warm-up)
                RenderTextureDescriptor view = GraphicsLevels.ViewTarget(64, 64, ArenaLookRules.Msaa(level));
                Assert.That(view.msaaSamples, Is.EqualTo(level < 2 ? 1 : fewest), "the match's view");
                Effects.WarmUp(ctx.transform);
                RenderTexture warm = Made(effects.GetComponentInChildren<Camera>().targetTexture);
                Assert.That(warm.antiAliasing, Is.EqualTo(view.msaaSamples), "samples");
                Assert.That(warm.graphicsFormat, Is.EqualTo(view.graphicsFormat), "the colour's format");
                Assert.That(warm.depthStencilFormat, Is.EqualTo(view.depthStencilFormat), "the depth's format");
                Assert.That((warm.width, warm.height), Is.EqualTo((64, 64)));
            }
            finally
            {
                GraphicsLevels.GpuSamples = gpu;
                effects.Release();
                Object.DestroyImmediate(effects.gameObject);        // (before its texture: TearDown)
            }
        }

        [Test]
        public void APhoneKeepsTheBufferInTenBits()
        {
            Assert.That(GlowPass.FORMATS[0], Is.EqualTo(UnityEngine.Experimental.Rendering.GraphicsFormat.A2B10G10R10_UNormPack32),
                "RGB10_A2, as Godot's: 32 bits a pixel, no more than the frame without the glow");
        }

        [Test]
        public void AClearColourIsKeptAsTheBufferKeepsIt()
        {
            Color c = GlowPass.Stored(new Color(1f, 0.0031308f, 0f, 0f), 1f);
            Assert.That(c.r, Is.EqualTo(0.25f).Within(1e-5), "white: 1.0 of 4.0");
            Assert.That(c.g, Is.EqualTo(0.25f * 0.04045f).Within(1e-4));
            Assert.That(c.b, Is.EqualTo(0f));
            Assert.That(c.a, Is.EqualTo(1f));
        }

        [Test]
        public void TheGlowsShader_CompilesForThePhone()
        {
            var shader = Resources.Load<Shader>(GlowPass.SHADER);
            Assert.That(shader, Is.Not.Null, "Resources/" + GlowPass.SHADER + ".shader ships");
            Assert.That(ShaderUtil.ShaderHasError(shader), Is.False, Messages(ShaderUtil.GetShaderMessages(shader)));
            // (Unity gives every shader its four of stereo pictures)
            Assert.That(shader.keywordSpace.keywordNames.Where(k => k.IndexOf("STEREO", StringComparison.Ordinal) < 0), Is.Empty,
                "no variants: nothing a build could leave out");
            ShaderData.Subshader sub = ShaderUtil.GetShaderData(shader).GetSubshader(0);
            Assert.That(Enumerable.Range(0, sub.PassCount).Select(i => sub.GetPass(i).Name), Is.EqualTo(new[] { "Filter", "Down", "Up", "Finish" }));
            Assert.That(new[] { GlowPass.FILTER, GlowPass.DOWN, GlowPass.UP, GlowPass.FINISH }, Is.EqualTo(new[] { 0, 1, 2, 3 }));
            for (int i = 0; i < sub.PassCount; i++)
                foreach (ShaderCompilerPlatform api in PhoneApis)
                    foreach (ShaderType stage in new[] { ShaderType.Vertex, ShaderType.Fragment })
                    {
                        ShaderData.VariantCompileInfo info = sub.GetPass(i).CompileVariant(stage, new string[0], api, BuildTarget.Android);
                        Assert.That(info.Success, Is.True, sub.GetPass(i).Name + " " + stage + " " + api + ": " + Messages(info.Messages));
                    }
        }

        [Test]
        public void EveryShaderOfTheWorld_WritesIntoTheGlowsBuffer()
        {
            // (UiComposite is the interface's, over the camera's picture; the glow's own reads the buffer)
            var others = new HashSet<string> { "UiComposite", "Glow" };
            var problems = new List<string>();
            int drawn = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Shader", new[] { "Assets/WolfArena" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (others.Contains(System.IO.Path.GetFileNameWithoutExtension(path)))
                    continue;
                ShaderData.Subshader sub = ShaderUtil.GetShaderData(AssetDatabase.LoadAssetAtPath<Shader>(path)).GetSubshader(0);
                for (int i = 0; i < sub.PassCount; i++)
                {
                    ShaderData.Pass pass = sub.GetPass(i);
                    string light = pass.FindTagValue(new ShaderTagId("LightMode")).name ?? "";
                    if (light.Equals("ShadowCaster", StringComparison.OrdinalIgnoreCase) || light.StartsWith("Depth", StringComparison.OrdinalIgnoreCase))
                        continue;
                    ShaderData.VariantCompileInfo info = pass.CompileVariant(ShaderType.Fragment, new string[0], ShaderCompilerPlatform.Vulkan,
                        BuildTarget.Android, true);
                    drawn++;
                    if (!info.Success)
                        problems.Add(path + " " + pass.Name + ": " + Messages(info.Messages));
                    else if (!info.ConstantBuffers.SelectMany(b => b.Fields).Any(f => f.Name == "_WorldGlow"))
                        problems.Add(path + " " + pass.Name + ": writes the same colour with the glow on (WorldLook.hlsl WorldWrite)");
                }
            }
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
            Assert.That(drawn, Is.GreaterThanOrEqualTo(12), "every shader of the world");
        }

        static string Messages(ShaderMessage[] messages) => messages == null || messages.Length == 0 ? "no messages"
            : string.Join(" ", messages.Select(m => m.severity + " " + m.message + " (" + m.file + ":" + m.line + ")"));
    }
}
