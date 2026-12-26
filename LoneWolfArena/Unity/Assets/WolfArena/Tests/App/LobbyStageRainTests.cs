// lobby2 lane, tests only (PlayMode, WolfArena.App.Tests): the rain in the lobby's yard (App/Scenes/LobbyStage.Rain.cs, not in
// the Godot game): two layers of streaks, one draw each; LOW has the far one alone, VISUAL EFFECTS off drops both; a streak
// is longer than its way between two pictures of a lobby at rest; the lamp flickers once in 20 to 40 s, never faster than
// three times a second, and is as bright as built after it; nothing is allocated for it in a frame.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools.Constraints;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Game.World;
using Is = NUnit.Framework.Is;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    public class LobbyStageRainTests
    {
        Func<Transform, ICharacterModel> heroWas;
        Material skyWas;
        bool fogWas;
        AmbientMode ambientModeWas;
        Color ambientWas;
        SphericalHarmonicsL2 probeWas;
        GameObject parent;
        LobbyStage stage;

        [SetUp]
        public void SetUp()
        {
            heroWas = LobbyStage.NewHero;
            skyWas = RenderSettings.skybox;
            fogWas = RenderSettings.fog;
            ambientModeWas = RenderSettings.ambientMode;
            ambientWas = RenderSettings.ambientLight;
            probeWas = RenderSettings.ambientProbe;
            LobbyStage.NewHero = null;
            parent = new GameObject("LobbyStageRainTests");
            stage = LobbyStage.Build(parent.transform, null, "", 1, true);
        }

        [TearDown]
        public void TearDown()
        {
            stage?.Dispose();
            stage = null;
            Object.DestroyImmediate(parent);
            RenderSettings.skybox = skyWas;
            RenderSettings.fog = fogWas;
            RenderSettings.ambientMode = ambientModeWas;
            RenderSettings.ambientLight = ambientWas;
            RenderSettings.ambientProbe = probeWas;
            LobbyStage.NewHero = heroWas;
        }

        void AssertLayers(bool far, bool near, string what)
        {
            Assert.That(stage.RainFar.activeSelf, Is.EqualTo(far), what + ": the far layer");
            Assert.That(stage.RainNear.activeSelf, Is.EqualTo(near), what + ": the near layer, the rings and the drops");
        }

        [Test]
        public void ItRainsFarAndNear_OnLowFarAlone_AndNotWithoutVisualEffects()
        {
            AssertLayers(true, true, "MEDIUM");
            stage.SetQuality(0, true);
            AssertLayers(true, false, "LOW");
            stage.SetQuality(3, true);
            AssertLayers(true, true, "EXTREME");
            stage.SetQuality(3, false);
            AssertLayers(false, false, "VISUAL EFFECTS off");
        }

        [Test]
        public void ALayerIsOneSmallMeshThatItsShaderMoves()
        {
            int triangles = 0;
            foreach (GameObject layer in new[] { stage.RainFar, stage.RainNear })
            {
                Assert.That(layer.transform.childCount, Is.Zero, layer.name + ": one renderer");
                var r = layer.GetComponent<MeshRenderer>();
                Mesh mesh = layer.GetComponent<MeshFilter>().sharedMesh;
                Assert.That(r.sharedMaterials.Length, Is.EqualTo(1), layer.name + ": one draw");
                Assert.That(r.sharedMaterial.shader.name, Is.EqualTo("WolfArena/Lobby Rain"));
                Assert.That(r.sharedMaterial.shader.isSupported, Is.True);
                Assert.That(r.sharedMaterial.passCount, Is.EqualTo(1));
                Assert.That(r.shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off));
                Assert.That(mesh.isReadable, Is.False, "no second copy in the memory");
                triangles += (int)mesh.GetIndexCount(0) / 3;
            }
            Assert.That(triangles, Is.EqualTo(2 * (LobbyStage.RAIN_FAR + LobbyStage.RAIN_NEAR + LobbyStage.RAIN_RINGS + LobbyStage.RAIN_DROPS)));
            Assert.That(triangles, Is.LessThan(800));
        }

        /// The lobby nobody touches is drawn every second frame (LobbyEntry.WakeUp).
        [Test]
        public void AStreakIsLongerThanItsWayBetweenTwoPicturesAt30()
        {
            Assert.That(LobbyStage.RAIN_FAR_LENGTH * 0.8f, Is.GreaterThan(LobbyStage.RAIN_FAR_SPEED / 30f), "far");
            Assert.That(LobbyStage.RAIN_NEAR_LENGTH * 0.8f, Is.GreaterThan(LobbyStage.RAIN_NEAR_SPEED / 30f), "near");
        }

        Material LampPart(string name) => stage.Backdrop.transform.Find("Lamp/" + name).GetComponent<MeshRenderer>().sharedMaterial;

        [Test]
        public void TheLampFlickersOnceIn20To40Seconds()
        {
            string[] parts = { "LampHead", "LampGlow", "LampStreak" };
            var built = new List<Vector4>();
            foreach (string part in parts)
                built.Add(LampPart(part).GetVector("_BaseColor"));
            const float STEP = 1f / 60f;
            var dims = new List<float>();
            bool dark = false;
            for (int i = 0; i < 60 * 300; i++)
            {
                stage.StepYard(STEP);
                bool now = stage.LampLight < 1f;
                if (now && !dark)
                    dims.Add(i * STEP);
                dark = now;
                for (int k = 0; k < parts.Length; k++)
                    Assert.That(LampPart(parts[k]).GetVector("_BaseColor"), Is.EqualTo(built[k] * stage.LampLight), parts[k]);
            }
            Assert.That(dims.Count, Is.GreaterThanOrEqualTo(2 * (300 / 42)), "in 300 s");
            int times = 0;
            for (int i = 0; i < dims.Count; i++)
            {
                float since = i == 0 ? dims[0] : dims[i] - dims[i - 1];
                Assert.That(i == 0 || since > 1f / 3f, Is.True, "never faster than three times a second: " + since + " s");
                if (i > 0 && since < 1f)
                    continue;       // (the second dip of one flicker)
                times++;
                Assert.That(since, Is.InRange(LobbyStage.FLICKER_MIN_S - 1f, LobbyStage.FLICKER_MAX_S + 1f), "flicker " + times);
            }
            Assert.That(times, Is.InRange(300 / 41, 300 / 20));
        }

        [Test]
        public void TheLampStandsStillWithoutTheRain()
        {
            stage.SetQuality(1, false);
            for (int i = 0; i < 60 * 60; i++)
            {
                stage.StepYard(1f / 30f);
                Assert.That(stage.LampLight, Is.EqualTo(1f));
            }
        }

        [Test]
        public void TheYardAllocatesNothingInAFrame()
        {
            for (int i = 0; i < 3000; i++)
                stage.StepYard(1f / 30f);       // (everything it does was done once)
            Assert.That(() =>
            {
                for (int i = 0; i < 1800; i++)
                    stage.StepYard(1f / 30f);
            }, ConstraintExtensions.AllocatingGCMemory(Is.Not));
        }
    }
}
