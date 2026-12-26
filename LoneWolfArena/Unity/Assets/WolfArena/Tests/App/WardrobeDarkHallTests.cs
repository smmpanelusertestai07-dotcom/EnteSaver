// The vault's hall (App/Scenes/LobbyStage.DarkHall.cs) on the lobby's own stage with the app's own hero: the yard gets dark with the
// camera's way to it, the lamps on him stay, and afterwards, or left half way, every light is what it was.
using System;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Game.World;
using WolfArena.Save;
using WolfArena.UI;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    public class WardrobeDarkHallTests
    {
        const double FRAME = 1.0 / 60.0;

        Func<Transform, ICharacterModel> heroWas;
        float yawWas;
        Material skyWas;
        bool fogWas;
        AmbientMode ambientModeWas;
        Color ambientWas;
        SphericalHarmonicsL2 probeWas;
        GameObject parent;
        LobbyStage stage;
        LobbyWardrobeStage w;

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
            LobbyStage.NewHero = IntegrationHooks.NewLobbyHero;
            LobbyStage.HeroYaw = LobbyStage.MODEL_YAW;
            parent = new GameObject("WardrobeDarkHallTests");
            stage = LobbyStage.Build(parent.transform, null, "wolf", 2, true);
            w = new LobbyWardrobeStage(stage);
            stage.DressStage();
            Assert.That(stage.Aura != null && stage.Aura.Shown, Is.True, "NIGHT ALPHA in the lobby: the aura");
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
            Services.Reset();
        }

        void Go(double seconds)
        {
            for (double t = 0.0; t < seconds - 1e-9; t += FRAME)
                stage.StepCamera(FRAME);
        }

        /// <summary>Of Light(): the last ones, on colours not yet linear.</summary>
        const int PAINTED = 2;

        /// <summary>Every number the light in the hall has: the lamps', the sun's, the ambient light's, the haze's, the sky's, that of the
        /// painted card behind the yard with its clouds.</summary>
        float[] Light()
        {
            var of = new float[stage.Lights.Length + 3 + PAINTED];
            for (int i = 0; i < stage.Lights.Length; i++)
                of[i] = stage.Lights[i].intensity;
            of[of.Length - 5] = stage.Sun.intensity;
            of[of.Length - 4] = Shader.GetGlobalVector(MapLook.AmbientHorizonId).x;
            of[of.Length - 3] = Shader.GetGlobalVector(MapLook.FogColorId).y;
            of[of.Length - 2] = stage.Sky.GetVector("_Curves").z;
            of[of.Length - 1] = stage.Backdrop.transform.Find("Skyline").GetComponent<Renderer>().sharedMaterial.GetVector("_BaseColor").x;
            return of;
        }

        [Test]
        public void TheYardGetsDarkAsTheVaultOpensAndIsAsBeforeAfterwards()
        {
            float[] was = Light();
            Renderer rain = stage.RainFar.GetComponent<Renderer>();
            float yaw = LobbyStage.HeroYaw;
            w.MoveCamera(true);
            Assert.That(Light(), Is.EqualTo(was), "no jump");
            Go(0.1);
            float sun = was[was.Length - 5];
            Assert.That(stage.Sun.intensity, Is.InRange(LobbyStage.DARK_YARD * sun, 0.95f * sun), "it gets dark softly");
            Go(LobbyStage.CAM_MOVE_S);
            Assert.That(stage.Darkness, Is.EqualTo(1.0));
            float[] now = Light();
            for (int i = 0; i < stage.Lights.Length; i++)
                Assert.That(now[i], Is.EqualTo(was[i]), "the lamps on him stay: lamp " + i);
            for (int i = stage.Lights.Length; i < was.Length - PAINTED; i++)
                Assert.That(now[i], Is.EqualTo(LobbyStage.DARK_YARD * was[i]).Within(1e-4f), "the yard's light " + (i - stage.Lights.Length));
            for (int i = was.Length - PAINTED; i < was.Length; i++)
                Assert.That(now[i], Is.GreaterThan(0f).And.LessThan(0.5f * was[i]), "the sky, the card behind the yard");
            Assert.That(stage.Aura.Shown, Is.True, "his outfit's own show stays");
            Assert.That(LobbyStage.HeroYaw, Is.EqualTo(yaw), "he stands as he stood");
            Assert.That(rain.enabled, Is.False, "it does not rain in the hall");
            w.MoveCamera(false);
            Go(2.0 * LobbyStage.CAM_MOVE_S);
            Assert.That(stage.Darkness, Is.EqualTo(0.0));
            Assert.That(Light(), Is.EqualTo(was).Within(1e-5f), "all the light is back");
            Assert.That(rain.enabled, Is.True);
        }

        /// Opened and closed in one breath: the light is the yard's own afterwards.
        [Test]
        public void LeftHalfWayTheLightComesBackToo()
        {
            float[] was = Light();
            for (int turn = 0; turn < 3; turn++)
            {
                w.MoveCamera(true);
                Go(0.2);
                w.MoveCamera(false);
                Go(0.1);
            }
            Assert.That(stage.Darkness, Is.GreaterThan(0.0));
            Go(1.0);
            Assert.That(stage.Darkness, Is.EqualTo(0.0));
            Assert.That(Light(), Is.EqualTo(was).Within(1e-5f));
        }
    }
}
