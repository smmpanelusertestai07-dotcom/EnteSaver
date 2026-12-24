// WARDROBE's eye (App/Scenes/LobbyStage.InMatch.cs) on the lobby's own stage with the app's own hero: he turns round once in a
// dark hall without the lobby's aura, and afterwards, or cut short, every light is what it was.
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
    public class WardrobeInMatchTests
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
            parent = new GameObject("WardrobeInMatchTests");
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

        void Frames(double seconds)
        {
            for (double t = 0.0; t < seconds - 1e-9; t += FRAME)
                w.Step(FRAME);
        }

        /// <summary>Of Light(): the last ones, on colours not yet linear.</summary>
        const int PAINTED = 3;

        /// <summary>Every number the light in the hall has: the lamps', the sun's, the ambient light's, the haze's, the sky's, that of the
        /// painted card behind the yard with its clouds, and of the wolf on the wall.</summary>
        float[] Light()
        {
            var of = new float[stage.Lights.Length + 3 + PAINTED];
            for (int i = 0; i < stage.Lights.Length; i++)
                of[i] = stage.Lights[i].intensity;
            of[of.Length - 6] = stage.Sun.intensity;
            of[of.Length - 5] = Shader.GetGlobalVector(MapLook.AmbientHorizonId).x;
            of[of.Length - 4] = Shader.GetGlobalVector(MapLook.FogColorId).y;
            of[of.Length - 3] = stage.Sky.GetVector("_Curves").z;
            of[of.Length - 2] = stage.Backdrop.transform.Find("Skyline").GetComponent<Renderer>().sharedMaterial.GetVector("_BaseColor").x;
            of[of.Length - 1] = stage.Backdrop.transform.Find("YardEmblem").GetComponent<Renderer>().sharedMaterial.GetVector("_BaseColor").x;
            return of;
        }

        [Test]
        public void HeTurnsRoundOnceInTheDarkWithoutTheAuraAndThenAllIsAsBefore()
        {
            LobbyStage.HeroYaw = 1.25f;
            stage.TurnHero(1.25f);
            float[] was = Light();
            w.ShowInMatch(true);
            Assert.That(Light(), Is.EqualTo(was), "no jump");
            Frames(0.1);
            float[] soon = Light();
            Assert.That(soon[0], Is.InRange(LobbyStage.DARK_LAMPS * was[0], 0.95f * was[0]), "it gets dark softly");
            Frames(1.4);
            float[] now = Light();
            for (int i = 0; i < stage.Lights.Length; i++)
                Assert.That(now[i], Is.EqualTo(LobbyStage.DARK_LAMPS * was[i]).Within(1e-4f), "lamp " + i);
            for (int i = stage.Lights.Length; i < was.Length - PAINTED; i++)
                Assert.That(now[i], Is.EqualTo(LobbyStage.DARK_YARD * was[i]).Within(1e-4f), "the yard's light " + (i - stage.Lights.Length));
            for (int i = was.Length - PAINTED; i < was.Length; i++)
                Assert.That(now[i], Is.GreaterThan(0f).And.LessThan(0.6f * was[i]), "the sky, the card behind the yard, the wolf on the wall");
            Assert.That(stage.Aura.Shown, Is.False, "nobody has the aura in a match");
            Assert.That(LobbyStage.HeroYaw, Is.EqualTo(1.25f + Mathf.PI).Within(0.05f), "half way round after half the time");
            Frames(1.6);
            Assert.That(stage.InMatchOn, Is.False);
            Assert.That(LobbyStage.HeroYaw, Is.EqualTo(1.25f), "as he stood");
            Assert.That(Light(), Is.EqualTo(was).Within(1e-5f), "all the light is back");
            Assert.That(stage.Aura.Shown, Is.True, "and the lobby's aura");
            Frames(1.0);
            Assert.That(LobbyStage.HeroYaw, Is.EqualTo(1.25f), "once");
        }

        [Test]
        public void CutShortTheLightIsBackAtOnceAndHeStaysAsHeIsTurned()
        {
            float[] was = Light();
            w.ShowInMatch(true);
            Frames(1.0);
            float yaw = LobbyStage.HeroYaw;
            Assert.That(yaw, Is.GreaterThan(LobbyStage.MODEL_YAW + 0.5f));
            w.ShowInMatch(false);
            Assert.That(Light(), Is.EqualTo(was).Within(1e-5f));
            Assert.That(stage.Aura.Shown, Is.True);
            Frames(1.0);
            Assert.That(LobbyStage.HeroYaw, Is.EqualTo(yaw));
            Assert.That(Light(), Is.EqualTo(was).Within(1e-5f));

            // asked for twice: the light is still the hall's own afterwards
            w.ShowInMatch(true);
            Frames(0.2);
            w.ShowInMatch(true);
            Frames(WardrobeRules.EYE_S + LobbyStage.DARK_S);
            Assert.That(Light(), Is.EqualTo(was).Within(1e-5f));
            Assert.That(LobbyStage.HeroYaw, Is.GreaterThan(yaw - 1e-3f).And.LessThan(yaw + 0.4f));

            // an outfit without the aura gets none from it
            w.Wear("blaze");
            w.ShowInMatch(true);
            Frames(WardrobeRules.EYE_S + LobbyStage.DARK_S);
            Assert.That(stage.Aura.Shown, Is.False);
            Assert.That(stage.InMatchOn, Is.False);
        }
    }
}
