// WARDROBE's shade and its eye (App/Scenes/LobbyStage.InMatch.cs) on the lobby's own stage with the app's own hero: while WARDROBE is
// open the yard has a part of its light and his lamps all of theirs; for the eye he turns round once in a dark hall without the
// lobby's aura; afterwards, or cut short, every light is what it was.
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

        /// <summary>The camera's frames, as LobbyEntry runs them, for so long; WARDROBE's own with them while it is open.</summary>
        void CameraFrames(double seconds)
        {
            for (double t = 0.0; t < seconds - 1e-9; t += FRAME)
            {
                stage.StepCamera(FRAME);
                if (stage.CameraOnWardrobe)
                    w.Step(FRAME);
            }
        }

        /// <summary>The yard's part of Light() is `share` of what it was, his lamps are all as they were.</summary>
        void Shaded(float[] was, float share, string what)
        {
            float[] now = Light();
            for (int i = 0; i < stage.Lights.Length; i++)
                Assert.That(now[i], Is.EqualTo(was[i]), what + ": his lamp " + i);
            for (int i = stage.Lights.Length; i < was.Length - PAINTED; i++)
                Assert.That(now[i], Is.EqualTo(share * was[i]).Within(1e-4f), what + ": the yard's light " + (i - stage.Lights.Length));
            for (int i = was.Length - PAINTED; i < was.Length; i++)
                Assert.That(now[i], Is.EqualTo(Mathf.Pow(share, 1f / 2.2f) * was[i]).Within(1e-4f), what + ": the sky, the card behind the yard");
        }

        [Test]
        public void WhileWardrobeIsOpenTheYardLiesInShadeAndHeInHisLight()
        {
            float[] was = Light();
            w.MoveCamera(true);
            Assert.That(Light(), Is.EqualTo(was), "no jump");
            CameraFrames(0.2);
            Assert.That(Light()[stage.Lights.Length], Is.InRange(LobbyStage.WARD_YARD * was[stage.Lights.Length], 0.97f * was[stage.Lights.Length]), "softly");
            CameraFrames(LobbyStage.CAM_MOVE_S - 0.2 + FRAME);
            Assert.That(stage.CameraMoving, Is.False);
            Shaded(was, LobbyStage.WARD_YARD, "there with the camera");
            Assert.That(stage.Aura.Shown, Is.True, "NIGHT ALPHA's aura is there");
            Assert.That(stage.InMatchOn, Is.False, "an outfit's effect too (LookFx)");
            // the nearer views change nothing of it
            w.MoveCloser(true);
            CameraFrames(0.2);
            Shaded(was, LobbyStage.WARD_YARD, "on the way to the closer view");
            w.MoveToShoes();
            CameraFrames(0.6);
            Shaded(was, LobbyStage.WARD_YARD, "at his shoes");
            // another graphics level writes the lobby's look again: still in the shade
            stage.SetQuality(0, true);
            Shaded(was, LobbyStage.WARD_YARD, "on LOW");
            stage.SetQuality(2, true);
            stage.TakeTheLook();
            Shaded(was, LobbyStage.WARD_YARD, "the look taken again");
            // home: all of it
            w.MoveCamera(false);
            CameraFrames(LobbyStage.CAM_MOVE_S + FRAME);
            Assert.That(Light(), Is.EqualTo(was), "every light as it was");
            Assert.That(stage.YardShade, Is.EqualTo(0.0));
            CameraFrames(0.5);
            Assert.That(Light(), Is.EqualTo(was));
        }

        [Test]
        public void TheEyeGoesFromTheShadeIntoTheDarkAndBackIntoTheShade()
        {
            float[] was = Light();
            w.MoveCamera(true);
            CameraFrames(0.6);
            w.ShowInMatch(true);
            CameraFrames(1.5);
            float[] dark = Light();
            for (int i = 0; i < stage.Lights.Length; i++)
                Assert.That(dark[i], Is.EqualTo(LobbyStage.DARK_LAMPS * was[i]).Within(1e-4f), "lamp " + i);
            Assert.That(dark[stage.Lights.Length], Is.EqualTo(LobbyStage.DARK_YARD * was[stage.Lights.Length]).Within(1e-4f), "the yard");
            Assert.That(stage.Aura.Shown, Is.False);
            CameraFrames(1.6);
            Assert.That(stage.InMatchOn, Is.False);
            Shaded(was, LobbyStage.WARD_YARD, "after the turn");
            Assert.That(stage.Aura.Shown, Is.True);
            // cut short by a finger: the shade at once
            w.ShowInMatch(true);
            CameraFrames(1.0);
            w.ShowInMatch(false);
            Shaded(was, LobbyStage.WARD_YARD, "cut short");
            w.MoveCamera(false);
            CameraFrames(0.6);
            Assert.That(Light(), Is.EqualTo(was), "home");
        }

        [Test]
        public void WhoLeavesHalfWayFindsTheLobbysLight([Values(0.1, 0.3)] double after)
        {
            float[] was = Light();
            // on the way in, and in again on the way out
            w.MoveCamera(true);
            CameraFrames(after);
            w.MoveCamera(false);
            CameraFrames(0.15);
            w.MoveCamera(true);
            CameraFrames(after);
            w.MoveCamera(false);
            CameraFrames(0.6);
            Assert.That(Light(), Is.EqualTo(was), "left on the way in");
            // in the middle of the turn (Wardrobe.Close: the eye ends, the camera goes home)
            w.MoveCamera(true);
            CameraFrames(after);
            w.ShowInMatch(true);
            CameraFrames(after);
            w.ShowInMatch(false);
            w.MoveCamera(false);
            CameraFrames(0.6);
            Assert.That(Light(), Is.EqualTo(was), "left in the turn");
            Assert.That(stage.Aura.Shown, Is.True);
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
                Assert.That(now[i], Is.GreaterThan(0f).And.LessThan(0.6f * was[i]), "the sky, the card behind the yard");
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
