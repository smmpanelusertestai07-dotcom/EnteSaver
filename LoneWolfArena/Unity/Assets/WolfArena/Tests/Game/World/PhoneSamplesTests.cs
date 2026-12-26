// What a phone draws that does not hold the level picked on it (Core.Rules PhoneHolds, Game/World/ThisPhone.cs): HIGH's program for
// EXTREME, and a match without smooth edges, the same in each of the places that must agree on it: the picture itself
// (GraphicsLevels), the glow, the programs made at the first start and the effects' warm-up. On Vulkan a program is made for the
// number of samples: one place with another number, and the first fight makes them all again.
using System;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Game.World;
using WolfArena.Save;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests.World
{
    public class PhoneSamplesTests
    {
        int levelWas;
        Func<UniversalRenderPipelineAsset> gamePipeline;
        Func<RenderTextureDescriptor, int> gameGpuSamples;
        Func<bool> gameTextures, gameScreen, gameTakesAView;
        UniversalRenderPipelineAsset high;

        [SetUp]
        public void SetUp()
        {
            Assert.That(LobbyLook.IsOn || MapLook.IsOn, Is.False, "no look is on before a test");
            levelWas = MapLook.Level;
            gamePipeline = GraphicsLevels.Pipeline;
            gameGpuSamples = GraphicsLevels.GpuSamples;
            gameTextures = GraphicsLevels.TexturesKeepSamples;
            gameScreen = GraphicsLevels.ScreenKeepsSamples;
            gameTakesAView = GraphicsLevels.ScreenTakesAView;
            GraphicsLevels.GpuSamples = target => target.msaaSamples;
            high = ScriptableObject.CreateInstance<UniversalRenderPipelineAsset>();
            high.msaaSampleCount = 2;
            GraphicsLevels.Pipeline = () => high;
            GraphicsLevels.Msaa = 0;
        }

        [TearDown]
        public void TearDown()
        {
            ThisPhone.AskTheDevice();
            GraphicsLevels.RestoreMsaa();
            GraphicsLevels.RestoreRenderScales();
            GraphicsLevels.Pipeline = gamePipeline;
            GraphicsLevels.GpuSamples = gameGpuSamples;
            GraphicsLevels.TexturesKeepSamples = gameTextures;
            GraphicsLevels.ScreenKeepsSamples = gameScreen;
            GraphicsLevels.ScreenTakesAView = gameTakesAView;
            GraphicsLevels.ShortSide = GraphicsLevels.TheScreensShortSide;
            while (MapLook.IsOn)
                MapLook.Clear();
            MapLook.SetLevel(levelWas);
            StageLight.Follow();
            Object.DestroyImmediate(high);
        }

        static void Phone(int memoryMb, string gpu)
        {
            ThisPhone.Mobile = () => true;
            ThisPhone.MemoryMb = () => memoryMb;
            ThisPhone.Gpu = () => gpu;
            ThisPhone.Chip = () => "";
        }

        // a phone sold with 4 GB; one with 8 and the same chip; one with 8 and a strong chip
        static readonly (int memoryMb, string gpu, int samples, int extreme)[] PHONES =
        {
            (3700, "Mali-G52", 1, 2),
            (7600, "Mali-G57 MC2", 2, 2),
            (7600, "Adreno (TM) 740", 2, 3),
        };

        /// The match's own picture: no smooth edges on the phone with 4 GB, whoever sets what last: the match its level's scale, the
        /// lobby its own samples and none as it goes. The others keep the level's. As play ends the asset has its own again.
        [Test]
        public void AMatchHasTheSmoothEdgesThatThePhoneHolds()
        {
            foreach (var phone in PHONES)
            {
                Phone(phone.memoryMb, phone.gpu);
                GraphicsLevels.ApplyRenderScale();                  // (a match sets its level)
                Assert.That(high.msaaSampleCount, Is.EqualTo(phone.samples), phone + ": a match");
                GraphicsLevels.Msaa = 4;                            // (the lobby, whose stage is small)
                Assert.That(high.msaaSampleCount, Is.EqualTo(4), phone + ": the lobby");
                GraphicsLevels.Msaa = 0;                            // (it goes, before or after the match has come)
                Assert.That(high.msaaSampleCount, Is.EqualTo(phone.samples), phone + ": the match after it");
                GraphicsLevels.RestoreMsaa();
                Assert.That(high.msaaSampleCount, Is.EqualTo(2), phone + ": the asset's own again");
            }
        }

        /// The number that the effects' warm-up and the glow take is the match's: asked as the level is set, not in a frame.
        [Test]
        public void TheLooksSamplesAreThePhones()
        {
            foreach (var phone in PHONES)
            {
                Phone(phone.memoryMb, phone.gpu);
                for (int g = 0; g < ArenaLookRules.LEVELS; g++)
                {
                    MapLook.SetLevel(g);
                    Assert.That(MapLook.Samples, Is.EqualTo(g < 2 ? 1 : phone.samples), phone + ", level " + g);
                }
                int asked = 0;
                Func<int> memory = ThisPhone.MemoryMb;
                ThisPhone.MemoryMb = () => { asked++; return memory(); };
                Assert.That(MapLook.Samples + MapLook.Samples, Is.EqualTo(2 * phone.samples));
                Assert.That(asked, Is.Zero, "the phone is not asked again in a frame");
            }
        }

        /// The first start makes the programs of the match that comes: EXTREME's own only where it is drawn, else HIGH's.
        [Test]
        public void TheFirstStartMakesTheProgramsThatThePhoneDraws()
        {
            var warmup = new GameObject("PhoneSamplesTests warm-up");
            var picture = new RenderTexture(16, 16, 16);
            GameState game = AutoGraphicsTests.NewGame();
            Services.Reset();
            Services.Register(game);
            try
            {
                warmup.AddComponent<ShaderWarmup>();                // (nothing of it runs outside Play mode)
                var boot = new GameObject("camera").AddComponent<Camera>();
                boot.transform.SetParent(warmup.transform);
                boot.targetTexture = picture;
                MapLook.SetLevel(2);                                // (as the app starts: no match has given the look a level yet)
                MapLook.Apply();
                game.Settings["graphics"] = 3L;
                foreach (var phone in PHONES)
                {
                    Phone(phone.memoryMb, phone.gpu);
                    StageLight.Follow(boot);
                    Assert.That(Shader.IsKeywordEnabled("_WORLD_HIGH"), Is.EqualTo(phone.extreme == 2), phone + ": EXTREME picked");
                }
                boot.targetTexture = null;
            }
            finally
            {
                Services.Reset();
                Object.DestroyImmediate(warmup);
                Object.DestroyImmediate(picture);
            }
        }

        /// On an older phone whose edges are smooth only in the screen's own buffer, the glow would cost a level its smooth edges, so
        /// HIGH has none of it there. A phone that draws HIGH without them loses nothing, and has its glow: in the match and in the
        /// programs of the first start.
        [Test]
        public void AMatchWithoutSmoothEdgesHasItsGlowOnEveryPhone()
        {
            GraphicsLevels.TexturesKeepSamples = () => false;
            GraphicsLevels.ScreenKeepsSamples = () => true;
            GraphicsLevels.ScreenTakesAView = () => true;
            GraphicsLevels.ShortSide = () => 900;                   // (HIGH draws every pixel of such a screen)
            var go = new GameObject("PhoneSamplesTests camera");
            try
            {
                var camera = go.AddComponent<Camera>();
                MapLook.Apply();
                foreach (var phone in PHONES)
                {
                    Phone(phone.memoryMb, phone.gpu);
                    MapLook.SetLevel(2);
                    Assert.That(GlowPass.Wanted(camera), Is.EqualTo(phone.samples == 1), phone + "");
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
