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
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Game.World;
using WolfArena.Save;
using Object = UnityEngine.Object;
using ShaderType = UnityEditor.Rendering.ShaderType;
// (UnityEngine.Experimental.Rendering has a ShaderWarmup of its own: Unity's experimental shader prewarm API)
using ShaderWarmup = WolfArena.Game.World.ShaderWarmup;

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
            Assert.That(GlowPass.FORMATS[0], Is.EqualTo(GraphicsFormat.A2B10G10R10_UNormPack32),
                "RGB10_A2, as Godot's: 32 bits a pixel, no more than the frame without the glow");
        }

        // ---------------------------------------------------------------- does this phone draw it?

        const GraphicsFormat TEN = GraphicsFormat.A2B10G10R10_UNormPack32, TEN_TURNED = GraphicsFormat.A2R10G10B10_UNormPack32,
            FLOATS = GraphicsFormat.B10G11R11_UFloatPack32;

        /// <summary>A phone for GlowPass.Choose: which formats Unity says it can draw into and blend in (`render`, `blend`), and
        /// what the trial of each says (none: it works). Unity's word on a smooth read is always no, as it is for every
        /// picture that only the GPU writes. What was tried goes to `tried`.</summary>
        static GraphicsFormat Choose(GraphicsFormat[] render, GraphicsFormat[] blend, Dictionary<GraphicsFormat, string> wrong,
            List<(GraphicsFormat, int)> tried, List<string> lines)
        {
            var says = GlowPass.UnitySays;
            var trial = GlowPass.Trial;
            try
            {
                GlowPass.UnitySays = (f, usage) => usage == GraphicsFormatUsage.Render ? render.Contains(f)
                    : usage == GraphicsFormatUsage.Blend && blend.Contains(f);
                GlowPass.Trial = (f, samples) =>
                {
                    tried?.Add((f, samples));
                    return wrong != null && wrong.TryGetValue(f, out string why) ? why : null;
                };
                return GlowPass.Choose(lines != null ? lines.Add : (Action<string>)(_ => { }));
            }
            finally
            {
                GlowPass.UnitySays = says;
                GlowPass.Trial = trial;
            }
        }

        /// <summary>The phone test of 22 Dec (a GPU whose driver draws into, blends and smoothly reads both ten-bit formats):
        /// "no glow: no ten-bit picture to draw into", at every level, for the whole run. Unity's word on a smooth read is
        /// about pictures from files; it says no to every picture only the GPU writes, its own HDR frame too.</summary>
        [Test]
        public void ATenBitPictureThatUnityCallsUnreadableIsTriedAndTaken()
        {
            var tried = new List<(GraphicsFormat, int)>();
            GraphicsFormat[] both = { TEN, FLOATS };
            Assert.That(Choose(both, both, null, tried, null), Is.EqualTo(TEN));
            Assert.That(tried, Is.EqualTo(new[] { (TEN, GraphicsLevels.Samples(ArenaLookRules.Msaa(2))) }),
                "one trial, with the samples a match on HIGH draws with; none for what is not needed");
        }

        [Test]
        public void TheFirstPictureThatReallyWorksIsTaken_AndNoneThatCannotBeMadeIsTried()
        {
            GraphicsFormat[] none = new GraphicsFormat[0], all = { TEN, TEN_TURNED, FLOATS };
            GraphicsFormat view = GraphicsLevels.ViewTarget(1, 1, 1).graphicsFormat;
            var bad = "came out black";
            Dictionary<GraphicsFormat, string> Bad(params GraphicsFormat[] f) => f.ToDictionary(k => k, k => bad);
            var table = new (string what, GraphicsFormat[] render, GraphicsFormat[] blend, Dictionary<GraphicsFormat, string> wrong,
                GraphicsFormat want, GraphicsFormat[] tries)[]
            {
                ("all of them", all, all, null, TEN, new[] { TEN }),
                ("ten bits only the other way round", new[] { TEN_TURNED, FLOATS }, all, null, TEN_TURNED, new[] { TEN_TURNED }),
                ("no ten bits: the floats of the engine's own HDR frame", new[] { FLOATS }, all, null, FLOATS, new[] { FLOATS }),
                ("ten bits that come out wrong", all, all, Bad(TEN), TEN_TURNED, new[] { TEN, view, TEN_TURNED }),
                ("... both of them", all, all, Bad(TEN, TEN_TURNED), FLOATS, new[] { TEN, view, TEN_TURNED, FLOATS }),
                ("Unity's no to a blend, which works", all, none, null, TEN, new[] { TEN }),
                ("none works", all, all, Bad(all), GraphicsFormat.None, new[] { TEN, view, TEN_TURNED, FLOATS }),
                ("none can be made", none, all, null, GraphicsFormat.None, none),
                ("the trial fails in what the view itself is drawn in: Unity's word counts", all, all, Bad(TEN, TEN_TURNED, FLOATS, view),
                    TEN, new[] { TEN, view }),
                ("... and its no to a blend with it", all, new[] { FLOATS }, Bad(TEN, TEN_TURNED, FLOATS, view), FLOATS,
                    new[] { TEN, view, TEN_TURNED, FLOATS }),
            };
            foreach (var row in table)
            {
                var tried = new List<(GraphicsFormat format, int samples)>();
                GraphicsFormat got = Choose(row.render, row.blend, row.wrong, tried, null);
                // (an Editor may try its sixteen bits after the phone's: they cannot be made here)
                Assert.That(got, Is.EqualTo(row.want), row.what);
                Assert.That(tried.Select(t => t.format), Is.EqualTo(row.tries), row.what + ": what was tried");
            }
        }

        /// <summary>A target with fewer samples than the depth it is drawn with is an error in every frame, so a format that has not
        /// each count of the view's own is no candidate.</summary>
        [Test]
        public void APictureWithoutTheViewsSamplesIsNotTaken()
        {
            Func<RenderTextureDescriptor, int> gpu = GraphicsLevels.GpuSamples;
            try
            {
                GraphicsLevels.GpuSamples = d => d.graphicsFormat == TEN || d.msaaSamples == 2 ? 1 : d.msaaSamples;
                var tried = new List<(GraphicsFormat, int)>();
                GraphicsFormat[] both = { TEN, FLOATS };
                Assert.That(Choose(both, both, null, tried, null), Is.EqualTo(FLOATS));
                Assert.That(tried, Is.EqualTo(new[] { (FLOATS, 4) }), "a GPU without 2 samples: 4");
            }
            finally
            {
                GraphicsLevels.GpuSamples = gpu;
            }
        }

        /// <summary>One start on a phone tells everything: a line for each picture the glow could be kept in, with what Unity was
        /// asked and said, what the trial saw, and what was chosen.</summary>
        [Test]
        public void TheLogHasOneLineForEachPicture()
        {
            var lines = new List<string>();
            GraphicsFormat[] can = { TEN, FLOATS };
            string samples = GraphicsLevels.Samples(ArenaLookRules.Msaa(2)) == 1 ? "1 sample" : "2 samples";
            Choose(can, can, new Dictionary<GraphicsFormat, string> { { TEN, "came out as (1 2 3)" } }, null, lines);
            Assert.That(lines.Take(3), Is.EqualTo(new[]
            {
                "WolfArena: glow picture A2B10G10R10_UNormPack32 (4 bytes a pixel): Unity says draw yes, blend yes, smooth read no; "
                    + "the view's samples yes; tried with " + samples + ": came out as (1 2 3): no",
                "WolfArena: glow picture A2R10G10B10_UNormPack32 (4 bytes a pixel): Unity says draw no, blend no, smooth read no; "
                    + "it cannot be made: no",
                "WolfArena: glow picture B10G11R11_UFloatPack32 (4 bytes a pixel): Unity says draw yes, blend yes, smooth read no; "
                    + "the view's samples yes; tried with " + samples + ": works: CHOSEN",
            }));
            lines.Clear();
            Choose(can, can, null, null, lines);
            Assert.That(lines[0], Does.EndWith(": works: CHOSEN"));
            Assert.That(lines[2], Does.EndWith("smooth read no; not needed"));
            Assert.That(lines, Has.Count.EqualTo(GlowPass.FORMATS.Length), "one line each");
        }

        /// <summary>The glow costs a phone's memory no more a pixel than the frame without it: four bytes, whichever of the three
        /// it gets.</summary>
        [Test]
        public void NoPictureOfAPhonesGlowCostsMoreThanTheFrameWithoutIt()
        {
            uint frame = GraphicsFormatUtility.GetBlockSize(GraphicsLevels.ViewTarget(1, 1, 1).graphicsFormat);
            Assert.That(frame, Is.EqualTo(4));
            Assert.That(GlowPass.FORMATS.Take(3), Is.EqualTo(new[] { TEN, TEN_TURNED, FLOATS }), "a phone's (a computer has two more)");
            Assert.That(GlowPass.FORMATS.Take(3).Select(GraphicsFormatUtility.GetBlockSize), Has.All.EqualTo(frame));
        }

        /// <summary>What the trial's picture must look like, in bytes: the left half as drawn, the middle half of each side (the smooth
        /// read), the right half blended. Anything else is said with its numbers.</summary>
        [Test]
        public void TheTrialSeesABlendASmoothReadAndColoursInTheirPlace()
        {
            Color32 left = new Color32(64, 128, 32, 255), middle = new Color32(112, 96, 56, 255), right = new Color32(159, 64, 80, 255);
            Assert.That(GlowPass.Wrong(new[] { left, middle, right }), Is.Null);
            Assert.That(GlowPass.Wrong(new[] { new Color32(62, 130, 33, 0), new Color32(115, 93, 58, 0), new Color32(160, 62, 83, 0) }), Is.Null,
                "rounded, its alpha as it likes");
            Assert.That(GlowPass.Wrong(new[] { left, right, right }), Is.EqualTo(
                "came out as (64 128 32) (159 64 80) (159 64 80), not (64 128 32) (112 96 56) (159 64 80)"), "read without smoothing");
            Assert.That(GlowPass.Wrong(new[] { left, new Color32(96, 64, 48, 255), new Color32(128, 0, 64, 255) }), Is.Not.Null, "not blended");
            Assert.That(GlowPass.Wrong(new[] { new Color32(32, 128, 64, 255), new Color32(56, 96, 112, 255), new Color32(80, 64, 159, 255) }),
                Is.Not.Null, "red and blue changed places");
            Assert.That(GlowPass.Wrong(new Color32[3]), Is.Not.Null, "nothing drawn");
        }

        /// <summary>The trial itself, on the GPU these tests run on: a phone's (the test app), or none (the Editor without a
        /// renderer, which draws nothing: the trial must not say that it works).</summary>
        [Test]
        public void TheTrialSaysTheTruthOnThisDevice()
        {
            int samples = GraphicsLevels.Samples(ArenaLookRules.Msaa(2));
            string view = GlowPass.Try(GraphicsLevels.ViewTarget(1, 1, 1).graphicsFormat, samples);
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Assert.That(view, Is.Not.Null.And.Not.Empty, "nothing is drawn here");
                return;
            }
            Assert.That(view, Is.Null, "what the view itself is drawn in");
            Assert.That(GlowPass.FORMATS.Where(f => SystemInfo.IsFormatSupported(f, GraphicsFormatUsage.Render)).Select(f => GlowPass.Try(f, samples)),
                Has.Some.Null, "at least one picture for the glow");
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
            Assert.That(Enumerable.Range(0, sub.PassCount).Select(i => sub.GetPass(i).Name), Is.EqualTo(new[] { "Filter", "Down", "Up", "Finish", "FinishLong" }));
            Assert.That(new[] { GlowPass.FILTER, GlowPass.DOWN, GlowPass.UP, GlowPass.FINISH, GlowPass.FINISH_LONG }, Is.EqualTo(new[] { 0, 1, 2, 3, 4 }));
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
                string source = System.IO.File.ReadAllText(path);
                for (int i = 0; i < sub.PassCount; i++)
                {
                    ShaderData.Pass pass = sub.GetPass(i);
                    string light = pass.FindTagValue(new ShaderTagId("LightMode")).name ?? "";
                    if (light.Equals("ShadowCaster", StringComparison.OrdinalIgnoreCase) || light.StartsWith("Depth", StringComparison.OrdinalIgnoreCase)
                        || WritesNoColour(source, pass.Name))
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

        /// The pass says ColorMask 0 (OwnChalk's first: only the depth of the man one looks through). Its state stands between its name and its
        /// program.
        static bool WritesNoColour(string source, string pass)
        {
            int from = source.IndexOf("Name \"" + pass + "\"", StringComparison.Ordinal);
            int to = from < 0 ? -1 : source.IndexOf("HLSLPROGRAM", from, StringComparison.Ordinal);
            return to > from && System.Text.RegularExpressions.Regex.IsMatch(source.Substring(from, to - from), @"\bColorMask\s+0\b");
        }

        static string Messages(ShaderMessage[] messages) => messages == null || messages.Length == 0 ? "no messages"
            : string.Join(" ", messages.Select(m => m.severity + " " + m.message + " (" + m.file + ":" + m.line + ")"));
    }
}
