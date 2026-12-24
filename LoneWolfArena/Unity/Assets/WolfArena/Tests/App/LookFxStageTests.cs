// The lobby's stage and what an outfit of this game's own does on it (App/Scenes/LobbyStage.Dress.cs DressStage, Game/World/
// LookFx.cs), dressed as the lobby and the WARDROBE dress it (LobbyWardrobeStage.Wear): when an entrance plays and when not, the
// plate in the look's colour and back again, NIGHT ALPHA's aura as it was, the settings followed. What a show itself may do:
// Tests/Game/World/LookFxTests.cs.
using System;
using System.Collections;
using System.Reflection;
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
    public class LookFxStageTests
    {
        const string OURS = "m_cheel", OTHER = "neon", NIGHT_ALPHA = CharacterBundles.LEGENDARY_ID;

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
            skyWas = RenderSettings.skybox;
            fogWas = RenderSettings.fog;
            ambientModeWas = RenderSettings.ambientMode;
            ambientWas = RenderSettings.ambientLight;
            probeWas = RenderSettings.ambientProbe;
            Services.Reset();
            game = new GameState(new EmptyFiles(), null, null, null);
            game.Settings["graphics"] = 2L;
            game.Settings["visual_effects"] = true;
            Services.Register(game);
            LobbyStage.NewHero = null;
            LobbyStage.HeroYaw = LobbyStage.MODEL_YAW;
            LobbyStage.NobodyDressedYet();
            parent = new GameObject(nameof(LookFxStageTests));
        }

        [TearDown]
        public void TearDown()
        {
            Drop();
            Object.DestroyImmediate(parent);
            RenderSettings.skybox = skyWas;
            RenderSettings.fog = fogWas;
            RenderSettings.ambientMode = ambientModeWas;
            RenderSettings.ambientLight = ambientWas;
            RenderSettings.ambientProbe = probeWas;
            LobbyStage.NewHero = heroWas;
            LobbyStage.HeroYaw = yawWas;
            LobbyStage.NobodyDressedYet();
            Services.Reset();
        }

        void Drop()
        {
            if (stage == null)
                return;
            foreach (LobbyAuraQuality f in parent.GetComponentsInChildren<LobbyAuraQuality>(true))
                f.Stop();
            if (stage.Aura != null)
                stage.Aura.Release();
            if (stage.Fx != null)
                stage.Fx.Release();
            if (stage.Hero is CharacterModel m && m != null)
                m.ReleaseGraph();
            stage.Dispose();
            stage = null;
        }

        // a lobby opens: its stage, and the hero dressed as Lobby.Ready does it
        LobbyWardrobeStage Open(string look, Camera camera = null)
        {
            stage = LobbyStage.Build(parent.transform, camera, look, 2, true);
            stage.DressStage();
            return new LobbyWardrobeStage(stage);
        }

        static Color Albedo(MeshRenderer r) => r.sharedMaterial.GetVector("_BaseColor");

        void Run(float seconds)
        {
            for (int i = 0; i < Mathf.RoundToInt(seconds * 60f); i++)
                stage.Fx.Step(1f / 60f);
        }

        [Test]
        public void TheAppsFirstLobbyPlaysTheEntranceAndALobbyComeBackToDoesNot()
        {
            Open(OURS);
            Assert.That(stage.Fx, Is.Not.Null);
            Assert.That(stage.Fx.Playing, Is.True, "the first lobby since the app started");
            Drop();
            Open(OURS);
            Assert.That(stage.Fx.Playing, Is.False, "after a match");
            Assert.That(stage.Fx.At, Is.EqualTo(LookFx.REST_S), "its rest, at once");
        }

        [Test]
        public void ALookThatWasNotOnHimPlaysItsEntranceOnceAndTheSameAgainDoesNot()
        {
            LobbyWardrobeStage w = Open(OTHER);
            Assert.That(stage.Fx, Is.Null, "nothing made for a look that does nothing");
            w.Wear(OURS);
            Assert.That(stage.Fx.Playing, Is.True);
            Run(1f);
            float at = stage.Fx.At;
            w.Wear(OURS);
            Assert.That(stage.Fx.At, Is.EqualTo(at), "EQUIP on the look he has on: it does not begin again");
            Run(LookFx.ENTRANCE_S);
            w.Wear(OURS);
            Assert.That(stage.Fx.Playing, Is.False);
            LookFx fx = stage.Fx;
            w.Wear(OTHER);
            Assert.That(fx.Show, Is.Null);
            w.Wear(OURS);
            Assert.That(stage.Fx, Is.SameAs(fx), "none made twice");
            Assert.That(fx.Playing, Is.True, "looked at once more, it plays once more");
        }

        [Test]
        public void AThumbThatTurnsHimEndsTheEntranceAtOnce()
        {
            Open(OURS);
            Run(0.5f);
            Assert.That(stage.Fx.Playing, Is.True);
            var asleep = new GameObject("LobbyEntry");      // (not awake: it builds no lobby, only its own way for a drag is used)
            asleep.SetActive(false);
            asleep.transform.SetParent(parent.transform, false);
            LobbyEntry entry = asleep.AddComponent<LobbyEntry>();
            typeof(LobbyEntry).GetProperty(nameof(LobbyEntry.Stage)).SetValue(entry, stage);
            MethodInfo turn = typeof(LobbyEntry).GetMethod("Turn", BindingFlags.Instance | BindingFlags.NonPublic);
            float yaw = LobbyStage.HeroYaw;
            turn.Invoke(entry, new object[] { 0f });
            Run(LookFx.CUT_S + 0.05f);
            Assert.That(stage.Fx.Playing, Is.True, "a thumb that lies still turns nothing and ends nothing");
            turn.Invoke(entry, new object[] { 40f });
            Assert.That(LobbyStage.HeroYaw, Is.Not.EqualTo(yaw), "he turns");
            Run(LookFx.CUT_S + 0.05f);
            Assert.That(stage.Fx.Playing, Is.False);
        }

        [Test]
        public void ClosingTheWardrobePutsHisOwnLookOnWithoutAnEntrance()
        {
            LobbyWardrobeStage w = Open(OURS);
            Run(LookFx.ENTRANCE_S + 0.1f);
            stage.MoveCamera(true);
            w.Wear(OTHER);
            w.Wear(OURS);                       // (Wardrobe.Close: the saved look, then the camera's way back)
            stage.MoveCamera(false);
            Run(LookFx.CUT_S + 0.1f);
            Assert.That(stage.Fx.Playing, Is.False);
            Assert.That(stage.Fx.At, Is.GreaterThanOrEqualTo(LookFx.REST_S));
        }

        [Test]
        public void ThePlateTakesTheLooksColourAndEveryOtherLookHasTheStagesOrItsAuras()
        {
            LobbyWardrobeStage w = Open(OTHER);
            Color edge = Albedo(stage.PodiumEdge), pool = Albedo(stage.PodiumPool), rim = stage.RimLight2().color;
            float strength = stage.RimLight2().intensity;
            w.Wear(OURS);
            Run(6f);
            Color plate = LookFx.ShowOf(Looks.Of(OURS).Effect).Plate, now = Albedo(stage.PodiumEdge);
            Assert.That(now.r / now.b, Is.EqualTo(plate.r / plate.b).Within(0.05f), "the edge in the look's colour");
            Assert.That(now, Is.Not.EqualTo(edge));
            Assert.That(Albedo(stage.PodiumPool).a, Is.EqualTo(LookFx.POOL_ALPHA).Within(0.1f));
            w.Wear(NIGHT_ALPHA);
            Assert.That(Albedo(stage.PodiumEdge), Is.EqualTo(LobbyAura.EDGE_COLOR), "NIGHT ALPHA's cyan as it was");
            Assert.That(Albedo(stage.PodiumPool), Is.EqualTo(LobbyAura.POOL_COLOR));
            Assert.That(stage.RimLight2().color, Is.EqualTo(LobbyAura.RIM_COLOR));
            Assert.That(stage.RimLight2().intensity, Is.EqualTo(strength));
            Assert.That(stage.Aura.Shown, Is.True);
            w.Wear(OURS);
            Assert.That(stage.Aura.Shown, Is.False);
            w.Wear(OTHER);
            Assert.That(Albedo(stage.PodiumEdge), Is.EqualTo(edge), "the stage's own again");
            Assert.That(Albedo(stage.PodiumPool), Is.EqualTo(pool));
            Assert.That(stage.RimLight2().color, Is.EqualTo(rim));
            Assert.That(stage.RimLight2().intensity, Is.EqualTo(strength));
        }

        [Test]
        public void ItFollowsTheSettingsWhileItLives()
        {
            Open(OURS);
            Run(1f);
            Assert.That(stage.Fx.Pieces.enabled, Is.True);
            game.Settings["graphics"] = 0L;
            game.EmitSettingsChanged();
            Assert.That(stage.Fx.Pieces.enabled, Is.False, "LOW: the light alone");
            game.Settings["graphics"] = 3L;
            game.Settings["visual_effects"] = false;
            game.EmitSettingsChanged();
            Assert.That(stage.Fx.Pieces.enabled, Is.False, "VISUAL EFFECTS off");
            game.Settings["visual_effects"] = true;
            game.EmitSettingsChanged();
            Assert.That(stage.Fx.Pieces.enabled, Is.True);
        }

        [Test]
        public void TheEyeOfWardrobeLeavesHisClothesLightAloneAndGivesAllOfItBack()
        {
            LobbyWardrobeStage w = Open(OTHER);
            Color edgeWas = Albedo(stage.PodiumEdge);
            w.Wear(OURS);
            Run(LookFx.REST_S);
            Color edge = Albedo(stage.PodiumEdge);
            float behind = stage.RimLight2().intensity;
            Assert.That(edge, Is.Not.EqualTo(edgeWas));
            w.ShowInMatch(true);
            for (int i = 0; i < 60; i++)
            {
                w.Step(1.0 / 60.0);
                stage.Fx.Step(1f / 60f);
            }
            Assert.That(stage.InMatchOn, Is.True);
            Assert.That(stage.Fx.Pieces.enabled || stage.Fx.Shadow.enabled, Is.False);
            Assert.That(Albedo(stage.PodiumEdge), Is.EqualTo(edgeWas), "the plate is the hall's");
            Assert.That(stage.RimLight2().intensity, Is.LessThan(0.5f * behind), "the lamp behind him is dark with the others");
            for (int i = 0; i < 240; i++)
            {
                w.Step(1.0 / 60.0);
                stage.Fx.Step(1f / 60f);
            }
            Assert.That(stage.InMatchOn, Is.False);
            Assert.That(Albedo(stage.PodiumEdge).r, Is.EqualTo(edge.r).Within(0.1f));
            Assert.That(stage.RimLight2().intensity, Is.EqualTo(behind).Within(0.05f * behind));
        }

        [UnityTest]
        public IEnumerator OnTheRealHeroItRunsByItselfAndStandsWhileNobodySeesTheStage()
        {
            LobbyStage.NewHero = IntegrationHooks.NewLobbyHero;
            var eye = new GameObject("Camera");
            eye.transform.SetParent(parent.transform, false);
            LobbyWardrobeStage w = Open(OTHER, eye.AddComponent<Camera>());
            w.Wear(OURS);
            var model = (CharacterModel)stage.Hero;
            for (int i = 0; i < 12; i++)
                yield return null;
            Assert.That(stage.Fx.At, Is.GreaterThan(0f), "its own frames");
            Assert.That(model.BodyRenderer.HasPropertyBlock(), Is.True, "his clothes' light");
            Assert.That(stage.Fx.Frame.Head.y, Is.InRange(1.45f, 1.85f), "his head, from his own bones");
            Assert.That(stage.Fx.Frame.HandLeft.x, Is.LessThan(stage.Fx.Frame.HandRight.x));
            stage.Camera.enabled = false;               // (a page over the stage: LobbyEntry.Cover)
            float at = stage.Fx.At;
            yield return null;
            yield return null;
            Assert.That(stage.Fx.At, Is.EqualTo(at), "nobody sees it: the time stands");
            stage.Camera.enabled = true;
            w.Wear(OTHER);
            Assert.That(model.BodyRenderer.HasPropertyBlock(), Is.False);
        }
    }
}
