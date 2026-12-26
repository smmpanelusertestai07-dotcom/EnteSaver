// Wardrobe lane (STEP 2): lobby.gd _dress_stage on main (63d87e2) as tests/bundle_unit.gd _lobby_stage checks it, on the
// Unity lobby's stage (App/Scenes/LobbyStage.Wardrobe.cs DressStage, through LobbyWardrobeStage.Wear as lobby.wear(id)
// dresses it): no aura for an outfit without one (the amber podium, the warm rim light); NIGHT ALPHA's aura on the hero,
// the podium's edge, its light pool and the warm rim light in cyan; another outfit hides it and brings the amber back;
// worn again, the same aura (none made twice); an unknown outfit: ROOKIE's, no aura; the aura following the settings'
// graphics level and VISUAL EFFECTS (lobby.gd _apply_quality on settings_changed: LobbyAuraQuality). The hero is the
// capsule standing in (its outfit as given) but in the last test, which has the chars lane's model
// (IntegrationHooks.NewLobbyHero) play its clips frame by frame: the outline round STAND TALL follows them, and
// has_aura goes with the outfit.
using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Game;
using WolfArena.Game.World;
using WolfArena.Save;
using WolfArena.UI;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    public class LobbyAuraStageTests
    {
        /// <summary>A user folder with nothing in it and nothing written (a new install's GameState).</summary>
        sealed class EmptyFiles : IFileStore
        {
            public string Root => "";
            public string Abs(string userPath) => userPath;
            public bool Exists(string userPath) => false;
            public string ReadText(string userPath) => null;
            public byte[] ReadBytes(string userPath) => null;
            public bool WriteText(string userPath, string text) => false;
            public bool WriteBytes(string userPath, byte[] data) => false;
            public bool Rename(string fromUserPath, string toUserPath) => false;
            public bool Remove(string userPath) => false;
            public string[] List(string userDirPath) => Array.Empty<string>();
        }

        Func<Transform, ICharacterModel> heroWas;
        float yawWas;
        Action<Lobby> wearWas;
        Material skyWas;
        bool fogWas;
        AmbientMode ambientModeWas;
        Color ambientWas;
        SphericalHarmonicsL2 probeWas;
        GameState game;
        GameObject parent;
        LobbyStage stage;

        [SetUp]
        public void SetUp()
        {
            heroWas = LobbyStage.NewHero;
            yawWas = LobbyStage.HeroYaw;
            wearWas = LobbyHooks.WearAura;
            skyWas = RenderSettings.skybox;
            fogWas = RenderSettings.fog;
            ambientModeWas = RenderSettings.ambientMode;
            ambientWas = RenderSettings.ambientLight;
            probeWas = RenderSettings.ambientProbe;
            Services.Reset();
            game = new GameState(new EmptyFiles(), null, null, null);
            game.Settings["graphics"] = 2L;              // (bundle_unit's: graphics 2, visual_effects on)
            game.Settings["visual_effects"] = true;
            Services.Register(game);
            LobbyStage.NewHero = null;
            LobbyStage.HeroYaw = LobbyStage.MODEL_YAW;
            parent = new GameObject("LobbyAuraStageTests");
        }

        [TearDown]
        public void TearDown()
        {
            if (stage != null)
            {
                if (stage.Aura != null)
                {
                    var follow = stage.Aura.GetComponent<LobbyAuraQuality>();
                    if (follow != null)
                        follow.Stop();
                    stage.Aura.Release();
                }
                if (stage.Hero is CharacterModel m && m != null)
                    m.ReleaseGraph();
                stage.Dispose();
            }
            stage = null;
            Object.DestroyImmediate(parent);
            RenderSettings.skybox = skyWas;
            RenderSettings.fog = fogWas;
            RenderSettings.ambientMode = ambientModeWas;
            RenderSettings.ambientLight = ambientWas;
            RenderSettings.ambientProbe = probeWas;
            LobbyStage.NewHero = heroWas;
            LobbyStage.HeroYaw = yawWas;
            LobbyHooks.WearAura = wearWas;
            Services.Reset();
        }

        static bool Cyan(Color c) => c.r < 0.5f && c.g > 0.75f && c.b > 0.9f;

        // albedo_color as LobbyStage tints it (sRGB, as written)
        static Color Albedo(MeshRenderer r)
        {
            Vector4 v = r.sharedMaterial.GetVector("_BaseColor");
            return new Color(v.x, v.y, v.z, v.w);
        }

        LobbyWardrobeStage Build(string bundle)
        {
            stage = LobbyStage.Build(parent.transform, null, bundle, 2, true);
            return new LobbyWardrobeStage(stage);
        }

        [Test]
        public void TheWardrobeHooksDressTheStageAtTheLobbysStart()
        {
            WardrobeHooks.Install();
            Assert.That(LobbyHooks.WearAura, Is.EqualTo((Action<Lobby>)WardrobeHooks.Dress), "lobby.gd _dress_stage in _ready");
            Assert.DoesNotThrow(() => WardrobeHooks.Dress(null));
            Assert.DoesNotThrow(() => WardrobeHooks.Dress(new Lobby()), "a lobby with no scene (a test's) has no stage");
        }

        [Test]
        public void NightAlphasAuraTurnsTheStageCyanAndAnotherOutfitBringsItsOwnColoursBack()
        {
            LobbyWardrobeStage w = Build("");
            MeshRenderer edge = stage.PodiumEdge, pool = stage.PodiumPool;
            Light rim2 = stage.RimLight2();
            Assert.That(edge, Is.Not.Null, "podium_edge");
            Assert.That(pool, Is.Not.Null, "podium_pool");
            Assert.That(rim2, Is.Not.Null, "RimLight2");

            w.Wear("neon");
            Assert.That(stage.Aura == null && Albedo(edge) == LobbyStage.PODIUM_EDGE && Albedo(pool) == LobbyStage.PODIUM_POOL
                && rim2.color == LobbyStage.RIM2_COLOR, Is.True, "no aura for an outfit without one: the stage's own podium and warm rim light");

            w.Wear(CharacterBundles.LEGENDARY_ID);
            LobbyAura aura = stage.Aura;
            Assert.That(aura, Is.Not.Null, "NIGHT ALPHA: its aura");
            Assert.That(aura.transform.parent, Is.SameAs(stage.Hero.Root.transform), "on the hero");
            Assert.That(aura.Shown, Is.True);
            Assert.That(Albedo(edge) == LobbyAura.EDGE_COLOR && Albedo(pool) == LobbyAura.POOL_COLOR && rim2.color == LobbyAura.RIM_COLOR
                && Cyan(LobbyAura.EDGE_COLOR) && Cyan(LobbyAura.POOL_COLOR) && Cyan(LobbyAura.RIM_COLOR), Is.True,
                "the podium's edge, its light pool and the warm rim light turn cyan");
            Assert.That(aura.Animated && aura.EmbersOn, Is.True, "made with the settings' MEDIUM up: it moves, embers rise");
            Assert.That(aura.GetComponent<LobbyAuraQuality>(), Is.Not.Null, "it follows the settings");

            w.Wear("royal");
            Assert.That(!aura.Shown && !aura.EmbersOn && Albedo(edge) == LobbyStage.PODIUM_EDGE
                && Albedo(pool) == LobbyStage.PODIUM_POOL && rim2.color == LobbyStage.RIM2_COLOR, Is.True,
                "another outfit: the aura hidden, the amber back");

            w.Wear(CharacterBundles.LEGENDARY_ID);
            Assert.That(stage.Aura, Is.SameAs(aura), "worn again: the same aura back");
            Assert.That(aura.Shown && aura.EmbersOn, Is.True);
            Assert.That(stage.Hero.Root.GetComponentsInChildren<LobbyAura>(true), Has.Length.EqualTo(1), "none made twice");

            w.Wear("nobody_knows_this_one");
            Assert.That(CharacterBundles.Id("nobody_knows_this_one"), Is.EqualTo("default"), "an unknown outfit: ROOKIE");
            Assert.That(aura.Shown, Is.False, "an unknown outfit: no aura");
            Assert.That(Albedo(edge), Is.EqualTo(LobbyStage.PODIUM_EDGE));
        }

        [Test]
        public void TheLobbyStartsInNightAlphaWithItsAura()
        {
            Build(CharacterBundles.LEGENDARY_ID);
            Assert.That(stage.Aura, Is.Null, "made by _dress_stage, not before");
            stage.DressStage();
            Assert.That(stage.Aura, Is.Not.Null);
            Assert.That(stage.Aura.Shown, Is.True);
            Assert.That(Albedo(stage.PodiumEdge), Is.EqualTo(LobbyAura.EDGE_COLOR));
            Assert.That(stage.RimLight2().color, Is.EqualTo(LobbyAura.RIM_COLOR));
            Assert.That(stage.Aura.QuadSize(1), Is.EqualTo(LobbyAura.LAYERS[1].Size), "the hero alone: the wolf as it is");
            stage.DressStage();
            Assert.That(stage.Hero.Root.GetComponentsInChildren<LobbyAura>(true), Has.Length.EqualTo(1), "dressed again: the same one");
        }

        [Test]
        public void TheAuraFollowsTheGraphicsLevelAndVisualEffects()
        {
            LobbyWardrobeStage w = Build("");
            game.Settings["graphics"] = 0L;
            w.Wear(CharacterBundles.LEGENDARY_ID);
            LobbyAura aura = stage.Aura;
            Assert.That(aura.Animated || aura.EmbersOn, Is.False, "made on LOW: still, no embers");
            game.Settings["graphics"] = 2L;
            game.EmitSettingsChanged();
            Assert.That(aura.Animated && aura.EmbersOn, Is.True, "MEDIUM up after settings_changed");
            game.Settings["visual_effects"] = false;
            game.EmitSettingsChanged();
            Assert.That(aura.Animated || aura.EmbersOn, Is.False, "VISUAL EFFECTS off");
            game.Settings["visual_effects"] = true;
            game.Settings["graphics"] = 3L;
            game.EmitSettingsChanged();
            Assert.That(aura.Animated && aura.EmbersOn, Is.True, "ULTRA");
            aura.GetComponent<LobbyAuraQuality>().Stop();
            game.Settings["graphics"] = 0L;
            game.EmitSettingsChanged();
            Assert.That(aura.Animated, Is.True, "stopped: it no longer follows");
        }

        [UnityTest]
        public IEnumerator TheOutlineFollowsTheClipsTheHeroPlays()
        {
            LobbyStage.NewHero = IntegrationHooks.NewLobbyHero;
            LobbyWardrobeStage w = Build(CharacterBundles.LEGENDARY_ID);
            var m = stage.Hero as CharacterModel;
            Assert.That(m, Is.Not.Null, "the chars lane's model (the character's GLB)");
            Assert.That(m.Bundle, Is.EqualTo(CharacterBundles.LEGENDARY_ID));
            Assert.That(m.PoseChoice, Is.EqualTo(CharacterClips.STANCE), "a new profile's lobby pose: STAND TALL");
            stage.DressStage();
            LobbyAura aura = stage.Aura;
            Material mat = aura.QuadMaterial(0);
            Assert.That(aura.enabled, Is.True, "it follows the clip he plays");
            Assert.That(aura.OutlineOn && mat.GetFloat("_Outline") == 1f, Is.True, "STAND TALL: the outline at once");

            IEnumerator Frames(float seconds)
            {
                float until = Time.time + seconds;
                while (Time.time < until)
                    yield return null;
                yield return null;
            }

            yield return Frames(0.1f);
            Assert.That(mat.GetFloat("_Outline"), Is.EqualTo(1f), "it holds while he stands tall");
            m.PoseChoice = "lobby_hip";
            m.PlayLobby(true);
            yield return null;
            yield return null;
            Assert.That(aura.OutlineOn, Is.False, "another clip: fading out");
            yield return Frames(LobbyAura.OUTLINE_FADE + 0.15f);
            Assert.That(mat.GetFloat("_Outline"), Is.EqualTo(0f), "gone in the idle");
            Assert.That(aura.Fading, Is.False);
            w.PlayVictory("victory_pose");
            yield return null;
            yield return null;
            Assert.That(aura.OutlineOn, Is.False, "in a VICTORY POSE");
            m.PoseChoice = CharacterClips.STANCE;
            m.PlayLobby(true);
            yield return Frames(LobbyAura.OUTLINE_FADE + 0.15f);
            Assert.That(aura.OutlineOn && mat.GetFloat("_Outline") == 1f, Is.True, "STAND TALL again: back");

            w.Wear("neon");
            Assert.That(m.HasAura(), Is.False);
            Assert.That(aura.Shown, Is.False);
            w.Wear(CharacterBundles.LEGENDARY_ID);
            Assert.That(m.HasAura(), Is.True, "NIGHT ALPHA has the aura (has_aura)");
            Assert.That(stage.Aura, Is.SameAs(aura));
            Assert.That(aura.Shown, Is.True);
        }
    }
}
