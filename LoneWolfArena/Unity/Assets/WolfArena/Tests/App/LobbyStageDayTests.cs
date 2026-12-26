// Tests only (PlayMode, WolfArena.App.Tests): the sunny day in the lobby's yard (App/Scenes/LobbyStage*.cs; Tools/ported_from/look.txt,
// THE LOBBY'S YARD). It rained there and a lamp flickered; now the yard is dry, no lamp is lit, the sun stands high before it, nothing
// large is green or teal, and nothing is allocated for it in a frame.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools.Constraints;
using WolfArena.Game;
using Is = NUnit.Framework.Is;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    public class LobbyStageDayTests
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
            parent = new GameObject("LobbyStageDayTests");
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

        /// Every renderer in the yard, on or off.
        IEnumerable<Renderer> Yard() => stage.Root.GetComponentsInChildren<Renderer>(true);

        /// No layer of rain is left over it, on any level, and no light that only shows in the dark: what is laid over the picture and
        /// added to it (_DstBlend One) is the podium's pool, the rings of a group, the light in the near container and the door's own,
        /// which are off until they are needed or so weak that they are no lamp.
        [Test]
        public void ItIsDry_AndNoLampIsLitByDay([Values(0, 1, 2, 3)] int level)
        {
            stage.SetQuality(level, true);
            foreach (Renderer r in Yard())
            {
                Assert.That(r.name, Does.Not.Contain("Rain").And.Not.Contain("LampGlow").And.Not.Contain("LampStreak").And.Not.Contain("NearGlow"));
                Assert.That(r.sharedMaterial == null || r.sharedMaterial.shader.name != "WolfArena/Lobby Rain", Is.True, r.name);
            }
            Assert.That(Resources.Load<Shader>("LobbyRain"), Is.Null, "and the shader of it does not go into the APK");
            Transform lamp = stage.Backdrop.transform.Find("Lamp");
            var parts = new List<string>();
            foreach (Transform part in lamp)
                parts.Add(part.name);
            Assert.That(parts, Is.EquivalentTo(new[] { "Post", "Arm", "LampHead" }), "a post with an arm and a head");
            Vector4 head = lamp.Find("LampHead").GetComponent<Renderer>().sharedMaterial.GetVector("_BaseColor");
            Assert.That(Mathf.Max(head.x, Mathf.Max(head.y, head.z)), Is.InRange(0.8f, 1f), "white glass that does not shine");
        }

        /// The sun is the day's: high, before the yard, so that the sides he and the camera see are lit; and it is white, a touch warm.
        [Test]
        public void TheSunStandsHighBeforeTheYard()
        {
            Vector3 way = LobbyStage.SUN_TOWARD_GODOT.normalized;
            float high = Mathf.Asin(-way.y) * Mathf.Rad2Deg;
            Assert.That(high, Is.InRange(40f, 65f), "high: " + high);
            Assert.That(way.z, Is.LessThan(-0.3f), "from the camera's side to the yard");
            Color sun = LobbyStage.SUN_COLOR;
            Assert.That(sun.r >= sun.g && sun.g >= sun.b && sun.b > 0.8f * sun.r, Is.True, "white, a touch warm: " + sun);
        }

        /// Nothing large in the yard is green or teal, and no two of the stacks beside each other have one paint.
        [Test]
        public void NothingInTheYardIsGreenOrTeal()
        {
            var large = new List<(string what, Color paint)> { ("the floor", LobbyStage.FLOOR), ("the plate", LobbyStage.PLATE), ("its edge", LobbyStage.PODIUM_EDGE),
                ("the near container", LobbyStage.NEAR_PAINT), ("the drums", LobbyStage.NEAR_DRUM), ("the boards", LobbyStage.NEAR_BOARDS),
                ("the sky", LobbyStage.SKY_TOP), ("the horizon", LobbyStage.SKY_HORIZON), ("the ground's end", LobbyStage.GROUND_HORIZON) };
            foreach (var s in LobbyStage.STACKS)
                large.Add(("the stack at " + s.position, s.color));
            foreach (var (what, paint) in large)
            {
                Color.RGBToHSV(paint, out float hue, out float strong, out float _);
                Assert.That(strong < 0.06f || hue * 360f < 60f || (hue * 360f > 190f && hue * 360f < 260f) || hue * 360f > 340f, Is.True,
                    what + ": hue " + hue * 360f + " saturation " + strong);
            }
            for (int i = 0; i < LobbyStage.STACKS.Length; i++)
                for (int k = 0; k < i; k++)
                {
                    Color a = LobbyStage.STACKS[i].color, b = LobbyStage.STACKS[k].color;
                    Assert.That(Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b), Is.GreaterThan(0.4f), "stacks " + i + " and " + k);
                }
        }

        [Test]
        public void TheYardAllocatesNothingInAFrame()
        {
            for (int i = 0; i < 3000; i++)
                stage.StepYard();                   // (everything it does was done once)
            Assert.That(() =>
            {
                for (int i = 0; i < 1800; i++)
                    stage.StepYard();
            }, ConstraintExtensions.AllocatingGCMemory(Is.Not));
        }
    }
}
