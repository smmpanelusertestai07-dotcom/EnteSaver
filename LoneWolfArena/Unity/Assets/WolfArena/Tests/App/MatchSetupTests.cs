// setup lane, tests only: Assets/WolfArena/Tests/App/MatchSetupTests.cs (PlayMode, WolfArena.App.Tests).
// What arena.gd's _ready does to the game around a match, and _exit_tree undoes, is one step (ArenaSetup) for the offline
// match (Arena) and the online one (OnlineArenaView): every test here runs on both, on the greybox (no session, no room:
// the set-up comes with the match's map, before the room's first word).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Game;
using WolfArena.Game.Online;
using WolfArena.Game.World;
using WolfArena.Save;

namespace WolfArena.App.Tests
{
    public sealed class MatchSetupTests
    {
        GameObject root;
        Camera view;
        GameState game;
        SoundsAround audio;
        StepMap map;
        OnlineArenaView netView;
        MatchSession session;
        int keepQuality;
        float keepScale;
        bool keepLights;
        double keepShare;
        Action<Component> keepWarmUp;

        [SetUp]
        public void ALobbysGame()
        {
            Services.Reset();
            keepQuality = QualitySettings.GetQualityLevel();
            keepScale = GraphicsLevels.Scale3D;
            GraphicsLevels.ShortSide = () => 720;           // (a screen every level's share of is under its lines: Godot's scales)
            keepLights = Effects.LightsEnabled;
            keepShare = Effects.ParticleShare;
            Effects.LightsEnabled = true;                   // Effects' own start: every light, every particle
            Effects.ParticleShare = 1.0;
            keepWarmUp = Arena.WarmUpEffects;
            Arena.WarmUpEffects = null;
            game = new GameState(new NetarenaHooksTests.MemoryStore(), new NetarenaHooksTests.StillClock(), null,
                new NetarenaHooksTests.LinesLog());
            game.LoadAll();
            game.Settings["graphics"] = 2L;
            game.Settings["visual_effects"] = true;
            Services.Register<GameState>(game);
            audio = new SoundsAround();
            Services.Register<IAudio>(audio);
            root = new GameObject("Match set-up (test)");
            view = new GameObject("Match set-up camera (test)", typeof(Camera)).GetComponent<Camera>();
            view.transform.SetParent(root.transform, false);
            map = new StepMap();
            GraphicsLevels.Scale3D = 0.92f;                 // whatever the scene before drew with
        }

        [TearDown]
        public void NothingLeft()
        {
            if (root != null)
                UnityEngine.Object.DestroyImmediate(root);
            Arena.WarmUpEffects = keepWarmUp;
            ArenaMinimap.Draw = ArenaMinimap.Photograph;
            Services.Reset();
            Effects.LightsEnabled = keepLights;
            Effects.ParticleShare = keepShare;
            GraphicsLevels.Scale3D = keepScale;
            GraphicsLevels.ShortSide = GraphicsLevels.TheScreensShortSide;
            ThisPhone.AskTheDevice();
            if (QualitySettings.GetQualityLevel() != keepQuality)
                QualitySettings.SetQualityLevel(keepQuality, true);
        }

        // The match's scene as it opens: arena.gd offline; online the view NetarenaHooks makes on the session, bound.
        GameObject Open(bool online, IHud hud = null)
        {
            if (!online)
                return Arena.Create(root.transform, map, GreyboxMap.NewMotionWorld(), view, hud).gameObject;
            map.Build(root.transform);
            var go = new GameObject("Online match (test)");
            go.transform.SetParent(root.transform, false);
            session = go.AddComponent<MatchSession>();
            session.enabled = false;
            netView = go.AddComponent<OnlineArenaView>();
            netView.enabled = false;
            netView.Session = session;
            netView.Map = map;
            netView.Hud = hud;
            netView.Bind();
            return go;
        }

        static PerfGovernor[] Governors(GameObject match) => match.GetComponentsInChildren<PerfGovernor>(true);

        [Test]
        public void TheHallsSoundPlaysInsteadOfTheLobbysMusicUntilTheMatchIsLeft([Values] bool online)
        {
            GameObject match = Open(online);
            Assert.That(audio.Calls, Is.EqualTo(new[] { "StopMusic", "PlayAmbience match_ambience -16" }), "arena.gd _ready");
            game.EmitSettingsChanged();
            if (online)
            {
                // the room's view comes, and another one after a lost connection: the match is the same one
                for (int i = 0; i < 2; i++)
                {
                    session.Begin(new NoSockets(), "", "");
                    netView.Step();
                    netView.Step();
                }
            }
            Assert.That(audio.Calls.Count, Is.EqualTo(2), "once per match: " + string.Join(", ", audio.Calls));
            UnityEngine.Object.DestroyImmediate(match);
            Assert.That(audio.Calls.Count, Is.EqualTo(3));
            Assert.That(audio.Calls[2], Is.EqualTo("StopAmbience"), "_exit_tree");
        }

        [Test]
        public void TheGraphicsLevelIsSetUpAsTheMatchOpensAndOnEachChange([Values] bool online)
        {
            GameObject match = Open(online);
            AssertLevel(match, 2, 1f, LightShadows.Soft, "HIGH");
            Assert.That(map.Qualities, Is.EqualTo(new[] { 2 }), "map.apply_quality(g)");
            PerfGovernor governor = Governors(match)[0];

            GraphicsLevels.Scale3D = 0.75f;                 // a slow phone's governor lowered it
            game.Settings["sens_general"] = 120L;           // another setting saved in the pause menu
            game.EmitSettingsChanged();
            Assert.That(map.Qualities, Is.EqualTo(new[] { 2 }), "the same level and effects: set up once");
            Assert.That(GraphicsLevels.Scale3D, Is.EqualTo(0.75f), "the governor's scale stays");

            game.Settings["graphics"] = 0L;
            game.EmitSettingsChanged();
            AssertLevel(match, 0, 0.7f, LightShadows.None, "LOW");
            game.Settings["graphics"] = 1L;
            game.EmitSettingsChanged();
            AssertLevel(match, 1, 0.85f, LightShadows.Soft, "MEDIUM");
            game.Settings["graphics"] = 3L;
            game.EmitSettingsChanged();
            AssertLevel(match, 3, 1f, LightShadows.Soft, "EXTREME");
            game.Settings["visual_effects"] = false;
            game.EmitSettingsChanged();
            Assert.That(map.Qualities, Is.EqualTo(new[] { 2, 0, 1, 3, 3 }), "the visual effects changed: set up again");
            Assert.That(Governors(match), Is.EqualTo(new[] { governor }), "one governor all through");
        }

        /// <summary>A level draws a most of lines, whatever the screen: 540, 720, 900 and 1080 along its short side. A phone that
        /// unfolds, or an app beside this one, has them too.</summary>
        [Test]
        public void ASharpScreenGetsNoMorePixelsThanTheLevelDraws([Values] bool online, [Values(1080, 1440)] int shortSide)
        {
            int side = shortSide;
            GraphicsLevels.ShortSide = () => side;
            GameObject match = Open(online);
            AssertLevel(match, 2, 900f / side, LightShadows.Soft, "HIGH");
            foreach ((long level, float lines, LightShadows shadows) in new[]
            {
                (0L, 540f, LightShadows.None), (1L, 720f, LightShadows.Soft), (3L, 1080f, LightShadows.Soft),
            })
            {
                game.Settings["graphics"] = level;
                game.EmitSettingsChanged();
                AssertLevel(match, (int)level, lines / side, shadows, "graphics " + level.ToString(CultureInfo.InvariantCulture));
            }
            side = 1800;
            Assert.That(Governors(match)[0].FollowTheScreen(), Is.True, "unfolded");
            Assert.That(GraphicsLevels.Scale3D, Is.EqualTo(1080f / 1800f), "EXTREME's lines on the larger screen");
        }

        /// <summary>A match whose pictures stay too slow says so on its HUD in the break between two rounds, then goes one graphics
        /// level down with everything that hangs on it (SlowPictures, PerfGovernor, AutoGraphics).</summary>
        [Test]
        public void AMatchTooSlowForItsLevelSaysSoAndGoesDownInTheBreak([Values] bool online)
        {
            game.Settings["graphics_auto"] = false;
            Services.Register(new AutoGraphics(game));
            var hud = new NetarenaHooksTests.MatchHud();
            GameObject match = Open(online, hud);
            PerfGovernor governor = Governors(match)[0];
            void Play(ArenaPhase phase, double seconds)
            {
                for (double t = 0.0; t < seconds; t += 0.05)
                    governor.Process(0.05, (int)phase, 60, 60.0);            // 20 pictures a second, whatever is drawn
            }
            hud.Words.Clear();
            Play(ArenaPhase.Fight, 60.0);
            Assert.That(GV.Int(game.Settings["graphics"]), Is.EqualTo(2), "never in a fight");
            Assert.That(hud.Words, Is.Empty);
            Play(ArenaPhase.Break, SlowPictures.LOWER_AT - 0.5);
            Assert.That(hud.Words, Is.EqualTo(new[] { "ShowCenter GRAPHICS GO DOWN TO MEDIUM|HIGH IS TOO SLOW ON THIS PHONE" }));
            Assert.That(GV.Int(game.Settings["graphics"]), Is.EqualTo(2), "the line first");
            Play(ArenaPhase.Break, 1.0);                                  // (behind the page with the two scores)
            AssertLevel(match, 1, 0.85f, LightShadows.Soft, "MEDIUM");
            Assert.That(game.GraphicsPick, Is.EqualTo(2), "the player's own is kept for the next start");
            Play(ArenaPhase.Fight, 60.0);
            Play(ArenaPhase.Break, 10.0);
            Assert.That(GV.Int(game.Settings["graphics"]), Is.EqualTo(1), "one step a match");
            Assert.That(hud.Words.Count, Is.EqualTo(1));
        }

        /// <summary>EXTREME's big shadow map only on a phone with the memory and the graphics chip for it; the match gone, each
        /// asset has its own again.</summary>
        [TestCase(true, 7400, "Adreno (TM) 740", 4096)]
        [TestCase(true, 3700, "Adreno (TM) 740", 2048)]
        [TestCase(false, 7400, "Mali-G57 MC2", 2048)]
        public void ExtremesBigShadowIsForThePhonesThatHoldIt(bool online, int memoryMb, string gpu, int texels)
        {
            ThisPhone.Mobile = () => true;
            ThisPhone.MemoryMb = () => memoryMb;
            ThisPhone.Gpu = () => gpu;
            GameObject match = Open(online);
            Assert.That(GraphicsLevels.SunShadowMap, Is.EqualTo(2048), "HIGH");
            game.Settings["graphics"] = 3L;
            game.EmitSettingsChanged();
            Assert.That(GraphicsLevels.SunShadowMap, Is.EqualTo(texels), "EXTREME");
            UnityEngine.Object.DestroyImmediate(match);
            Assert.That(GraphicsLevels.SunShadowMap, Is.EqualTo(0), "the match gone");
        }

        [Test]
        public void TheGovernorHoldsThroughTheMatchAndLowersItsScale([Values] bool online)
        {
            game.Settings["graphics"] = 1L;
            PerfGovernor governor = Governors(Open(online))[0];
            Assert.That(governor.Dynamic, Is.True, "a match's: dynamic resolution");
            float lowest = GraphicsLevels.Scale3D;
            for (int i = 0; i < 200; i++)
            {
                governor.Process(0.05, (int)ArenaPhase.Fight, 60, 60.0);     // 20 FPS for ten seconds
                lowest = Mathf.Min(lowest, GraphicsLevels.Scale3D);
            }
            Assert.That(lowest, Is.LessThan(0.85f), "fewer pixels on a slow phone");
        }

        /// <summary>arena.gd apply_graphics: 2x MSAA from HIGH up, on the asset that draws the match. A GPU without 2 draws 4,
        /// never none, also with the dynamic resolution at work and after a change of the level.</summary>
        [Test]
        public void HighAndExtremeHaveSmoothEdgesAlsoOnAGpuWithoutTwoSamples([Values] bool online, [Values] bool gpuHasTwo)
        {
            Func<RenderTextureDescriptor, int> gpu = GraphicsLevels.GpuSamples;
            GraphicsLevels.GpuSamples = target => target.msaaSamples == 2 && !gpuHasTwo ? 1 : target.msaaSamples;
            try
            {
                int two = gpuHasTwo ? 2 : 4;
                PerfGovernor governor = Governors(Open(online))[0];
                Assert.That(DrawnMsaa(), Is.EqualTo(two), "HIGH");
                for (int i = 0; i < 100; i++)
                    governor.Process(0.05, (int)ArenaPhase.Fight, 60, 60.0);
                Assert.That(GraphicsLevels.Scale3D, Is.LessThan(1f));
                Assert.That(DrawnMsaa(), Is.EqualTo(two), "HIGH, the 3D view smaller on a slow phone");
                foreach ((long level, int want) in new[] { (0L, 1), (3L, two), (1L, 1), (2L, two) })
                {
                    game.Settings["graphics"] = level;
                    game.EmitSettingsChanged();
                    Assert.That(DrawnMsaa(), Is.EqualTo(want), "graphics " + level.ToString(CultureInfo.InvariantCulture));
                }
            }
            finally
            {
                GraphicsLevels.GpuSamples = gpu;
                GraphicsLevels.Msaa = 0;                    // each level's asset its own again
            }
            Assert.That(DrawnMsaa(), Is.EqualTo(2), "the project's own, given back");
        }

        // The samples of the URP asset that draws now (this assembly has no URP reference: msaaSampleCount by name).
        static int DrawnMsaa()
        {
            object asset = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
            return (int)asset.GetType().GetProperty("msaaSampleCount").GetValue(asset);
        }

        [Test]
        public void TheVisualEffectsSwitchAndLowsFewerSparksCountInTheMatch([Values] bool online)
        {
            GameObject match = Open(online);
            Assert.That(Effects.LightsEnabled, Is.False, "HIGH: no lights on shots, with VISUAL EFFECTS on too");
            Assert.That(Effects.ParticleShare, Is.EqualTo(1.0), "every spark");
            foreach ((long level, bool on, bool lights, double share) in new[]
            {
                (2L, false, false, 0.5), (3L, true, true, 1.0), (2L, true, false, 1.0), (3L, false, false, 0.5),
                (1L, true, false, 1.0), (0L, true, false, 0.5), (0L, false, false, 0.25),
            })
            {
                game.Settings["graphics"] = level;
                game.Settings["visual_effects"] = on;
                game.EmitSettingsChanged();
                string what = "graphics " + level.ToString(CultureInfo.InvariantCulture) + (on ? " with" : " without") + " VISUAL EFFECTS";
                Assert.That(Effects.LightsEnabled, Is.EqualTo(lights), what + ": lights on shots");
                Assert.That(Effects.ParticleShare, Is.EqualTo(share), what + ": the share of sparks");
            }
            UnityEngine.Object.DestroyImmediate(match);
            Assert.That(Effects.LightsEnabled, Is.True, "left: as before the match");
            Assert.That(Effects.ParticleShare, Is.EqualTo(1.0));
        }

        // (no graphics in a batch run: the picture itself is a graphics run's; here that each match has it drawn, once)
        [UnityTest]
        public IEnumerator TheMinimapsPictureIsDrawnOnceForTheMatch([Values] bool online)
        {
            var asked = new List<(Transform ground, Rect rect)>();
            Texture2D picture = null;
            IEnumerator Drawn(Transform ground, Rect rect, Action<Texture2D> done)
            {
                asked.Add((ground, rect));
                yield return null;
                picture = new Texture2D(4, 2);
                done(picture);
            }
            ArenaMinimap.Draw = Drawn;
            GameObject match = Open(online);
            var arena = match.GetComponent<IArenaView>();
            Assert.That(arena.MinimapTexture, Is.Null, "null for the first frames");
            for (int i = 0; i < 3; i++)
                yield return null;
            Assert.That(picture != null, Is.True);
            Assert.That(arena.MinimapTexture, Is.SameAs(picture), "minimap_texture: the HUD's minimap");
            Assert.That(asked.Count, Is.EqualTo(1));
            Assert.That(asked[0].ground, Is.SameAs(map.Root.transform), "the map drawn");
            Assert.That(asked[0].rect, Is.EqualTo(map.MapRect));
            game.Settings["graphics"] = 0L;
            game.EmitSettingsChanged();
            yield return null;
            Assert.That(asked.Count, Is.EqualTo(1), "once a match");
            UnityEngine.Object.DestroyImmediate(match);
            yield return null;
            Assert.That(picture == null, Is.True, "freed with the match");
        }

        [Test]
        public void LeavingTheMatchPutsBackWhatItSetUp([Values] bool online)
        {
            GameObject match = Open(online);
            game.Settings["graphics"] = 0L;
            game.EmitSettingsChanged();
            Assert.That(GraphicsLevels.Scale3D, Is.EqualTo(0.7f));
            UnityEngine.Object.DestroyImmediate(match);
            Assert.That(GraphicsLevels.Scale3D, Is.EqualTo(0.92f), "the 3D scale of the scene before");
            Assert.That(root.GetComponentsInChildren<PerfGovernor>(true), Is.Empty, "no governor left behind");
            int n = map.Qualities.Count;
            game.Settings["graphics"] = 3L;
            game.EmitSettingsChanged();
            Assert.That(map.Qualities.Count, Is.EqualTo(n), "the settings followed no more");
            Assert.That(GraphicsLevels.Scale3D, Is.EqualTo(0.92f));
            Assert.That(QualitySettings.GetQualityLevel(), Is.EqualTo(0));
        }

        [Test]
        public void AnOnlineMatchWithoutItsMapSetsNothingUp()
        {
            var go = new GameObject("Online match without a map (test)");
            go.transform.SetParent(root.transform, false);
            netView = go.AddComponent<OnlineArenaView>();
            netView.enabled = false;
            netView.Session = go.AddComponent<MatchSession>();
            netView.Bind();
            Assert.That(audio.Calls, Is.Empty);
            Assert.That(GraphicsLevels.Scale3D, Is.EqualTo(0.92f));
            UnityEngine.Object.DestroyImmediate(go);
            Assert.That(audio.Calls, Is.Empty, "and takes nothing back");
        }

        void AssertLevel(GameObject match, int level, float scale, LightShadows shadows, string what)
        {
            Assert.That(QualitySettings.GetQualityLevel(), Is.EqualTo(level), what + ": the quality level (its MSAA, its shadow map)");
            Assert.That(GraphicsLevels.Scale3D, Is.EqualTo(scale), what + ": the 3D scale");
            Assert.That(map.Sun.shadows, Is.EqualTo(shadows), what + ": the sun's shadows");
            Assert.That(map.Qualities[map.Qualities.Count - 1], Is.EqualTo(level), what + ": the map's quality");
            PerfGovernor[] governors = Governors(match);
            Assert.That(governors.Length, Is.EqualTo(1), what + ": the match's governor");
            Assert.That(governors[0].Ceiling, Is.EqualTo((double)scale), what + ": the governor's ceiling");
        }

        /// <summary>The greybox, recording map.apply_quality's levels.</summary>
        sealed class StepMap : IMapBuilder
        {
            readonly GreyboxMap inner = new GreyboxMap();
            public readonly List<int> Qualities = new List<int>();

            public void Build(Transform p) => inner.Build(p);
            public GameObject Root => inner.Root;
            public Light Sun => inner.Sun;
            public string MapName => inner.MapName;
            public Rect MapRect => inner.MapRect;
            public Vector3 SpawnA => inner.SpawnA;
            public float SpawnAYaw => inner.SpawnAYaw;
            public Vector3 SpawnB => inner.SpawnB;
            public float SpawnBYaw => inner.SpawnBYaw;
            public Vector3 ZoneCenter => inner.ZoneCenter;
            public float ZoneStartRadius => inner.ZoneStartRadius;
            public IReadOnlyList<Rect> Obstacles => inner.Obstacles;
            public IReadOnlyList<Vector3> CoverPoints => inner.CoverPoints;
            public void SetBarriers(bool on) => inner.SetBarriers(on);
            public IReadOnlyList<Collider> BarrierBodies() => inner.BarrierBodies();
            public void ApplyQuality(int g) => Qualities.Add(g);
        }

        /// <summary>autoload/audio.gd's music and ambience as a match calls them (its other sounds are not this test's).</summary>
        sealed class SoundsAround : IAudio
        {
            public readonly List<string> Calls = new List<string>();

            public void Play(string soundName, double volumeDb = 0.0, double pitch = 1.0) { }
            public void PlayAt(string soundName, GVec3 godotPos, double volumeDb = 0.0, double pitch = 1.0, double maxDistance = 90.0) { }
            public void PlayMusic(string soundName, double volumeDb = -3.0) => Calls.Add("PlayMusic " + soundName);
            public void StopMusic() => Calls.Add("StopMusic");
            public void DuckMusic(double db) { }

            public void PlayAmbience(string soundName, double volumeDb = -10.0) =>
                Calls.Add("PlayAmbience " + soundName + " " + volumeDb.ToString(CultureInfo.InvariantCulture));

            public void StopAmbience() => Calls.Add("StopAmbience");
        }

        /// <summary>No sockets: the session's client is made with a url no socket is opened for.</summary>
        sealed class NoSockets : INetFactory
        {
            public IWebSocketPeer NewWebSocket() => throw new InvalidOperationException("WolfArena: no sockets in this test");
            public IUdpPeer NewUdp() => throw new InvalidOperationException("WolfArena: no sockets in this test");
        }
    }
}
