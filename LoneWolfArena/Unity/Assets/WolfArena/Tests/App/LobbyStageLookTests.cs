// sp-lineup lane (F05), tests only (PlayMode, WolfArena.App.Tests): the lobby stage's look as lobby.gd has it, on the
// stage (App/Scenes/LobbyStage.cs): Build turns the stage's environment on for the world shaders (LobbyLook: the
// exponential fog, the Filmic tone map, the adjustment, the ambient colour) with the key light as the light of a pass of
// its own, SetQuality follows _apply_quality (LOW: no key shadow, one pass, the 8-bit buffer; from MEDIUM up the key
// light's soft shadow and its pass), what Godot keeps out of the fog stays out (disable_fog: the additive glows, the
// motes, the skyline card; not the floor, the podium's edge, the emblem), and Dispose turns the look off again. The hero
// is the capsule stand-in (LobbyStage.NewHero left null).
using System;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Game;
using WolfArena.Game.World;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    public class LobbyStageLookTests
    {
        Func<Transform, ICharacterModel> heroWas;
        Func<Transform, string, ICharacterModel> memberWas;
        float yawWas;
        Material skyWas;
        bool fogWas;
        AmbientMode ambientModeWas;
        Color ambientWas;
        SphericalHarmonicsL2 probeWas;
        GameObject parent;
        Camera camera;
        LobbyStage stage;
        bool lobbyWas, mapWas;      // a look an earlier test of a full run left on (its lobby's or its map's scene)

        [SetUp]
        public void SetUp()
        {
            lobbyWas = LobbyLook.IsOn;
            mapWas = MapLook.IsOn;
            heroWas = LobbyStage.NewHero;
            memberWas = LobbyStage.NewMember;
            yawWas = LobbyStage.HeroYaw;
            skyWas = RenderSettings.skybox;
            fogWas = RenderSettings.fog;
            ambientModeWas = RenderSettings.ambientMode;
            ambientWas = RenderSettings.ambientLight;
            probeWas = RenderSettings.ambientProbe;
            LobbyStage.NewHero = null;
            LobbyStage.NewMember = null;
            parent = new GameObject("LobbyStageLookTests");
            camera = new GameObject("LookCamera", typeof(Camera)).GetComponent<Camera>();
            camera.transform.SetParent(parent.transform, false);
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
            LobbyStage.NewMember = memberWas;
            LobbyStage.HeroYaw = yawWas;
        }

        void Build(int graphics) => stage = LobbyStage.Build(parent.transform, camera, "", graphics, true);

        Light Key => stage.Lights[0];

        /// The stage's look at the graphics level `g`: the key light's shadow, its pass of its own and the buffer.
        void AssertLevel(int g, string what)
        {
            bool from = g >= 1;
            Assert.That(Key.name, Is.EqualTo("KeyLight"), what);
            Assert.That(Key.shadows, Is.EqualTo(from ? LightShadows.Soft : LightShadows.None),
                what + ": key_light.shadow_enabled = g >= 1");
            Vector3 p = Key.transform.position;
            Assert.That(Shader.GetGlobalVector(LobbyLook.OwnLightId), Is.EqualTo(from ? new Vector4(p.x, p.y, p.z, 1f) : Vector4.zero),
                what + ": the key light, with its shadow, has a pass of its own");
            Assert.That(Shader.GetGlobalVector(MapLook.PassesId), Is.EqualTo(new Vector4(from ? 1f : 0f, from ? 0f : 1f, 0f, 0f)),
                what + ": the passes and the buffer");
            foreach (Light other in new[] { stage.Lights[1], stage.Lights[2], stage.Lights[3], stage.Lights[4], stage.Sun })
                Assert.That(other.shadows, Is.EqualTo(LightShadows.None), what + ": " + other.name + " casts none");
        }

        [Test]
        public void TheStage_TurnsItsEnvironmentOn_AndItFollowsTheLevel()
        {
            Build(2);
            Assert.That(LobbyLook.IsOn, Is.True, "the stage's environment draws");
            Assert.That(Shader.GetGlobalFloat(MapLook.LookOnId), Is.EqualTo(1f));
            Assert.That(Shader.GetGlobalVector(MapLook.FogColorId).w, Is.EqualTo(LobbyLookRules.FOG_DENSITY), "the exponential fog");
            Assert.That(Shader.GetGlobalVector(MapLook.ToneId).x, Is.EqualTo(LobbyLookRules.TONEMAP_EXPOSURE), "the tone map");
            Color a = LobbyStage.AmbientLinear;
            Assert.That(Shader.GetGlobalVector(MapLook.AmbientHorizonId), Is.EqualTo(new Vector4(a.r, a.g, a.b, 0f)),
                "the ambient colour (0.58, 0.5, 0.62) made linear at energy 0.34");
            Assert.That(LobbyLook.KeyLight, Is.EqualTo(Key.transform.position));
            AssertLevel(2, "HIGH");
            stage.SetQuality(0, true);
            AssertLevel(0, "LOW");
            Assert.That(stage.Motes.gameObject.activeSelf, Is.False, "LOW drops the motes");
            stage.SetQuality(1, true);
            AssertLevel(1, "MEDIUM");
            Assert.That(stage.Motes.gameObject.activeSelf, Is.True, "the motes from MEDIUM up");
            stage.SetQuality(3, false);
            AssertLevel(3, "EXTREME");
            Assert.That(stage.Motes.gameObject.activeSelf, Is.False, "VISUAL EFFECTS off drops the motes");

            stage.Dispose();
            Assert.That(LobbyLook.IsOn, Is.EqualTo(lobbyWas), "the stage gone, its look gone");
            Assert.That(Shader.GetGlobalFloat(MapLook.LookOnId), Is.EqualTo(lobbyWas || mapWas ? 1f : 0f),
                "no look, or the one still on (a map's draws again)");
            if (!lobbyWas)
                Assert.That(Shader.GetGlobalVector(LobbyLook.OwnLightId), Is.EqualTo(Vector4.zero), "no light of a pass of its own");
            stage.Dispose();
            Assert.That(LobbyLook.IsOn, Is.EqualTo(lobbyWas), "a second Dispose changes nothing");
        }

        [Test]
        public void TheStageStartsAtItsLevel()
        {
            Build(0);
            AssertLevel(0, "built on LOW");
        }

        /// The key light's shadow is the hero's, on himself and on the podium. None lies on the floor in Godot: it looks a
        /// lamp's shadow up from a surface's corners, each lifted off it by a share of its distance to the lamp, and the
        /// floor is one plane of 240 m (its corners, 170 m away, are lifted 1.6 m on a computer and 3.3 m on a phone, over
        /// all that casts one). So the podium, whose shadow could lie on the floor alone, has no pass for it.
        [Test]
        public void TheKeyLightsShadowIsTheHerosOnThePodium()
        {
            Build(1);
            Transform root = stage.Root.transform;
            Assert.That(root.Find("Hero").GetComponentInChildren<Renderer>().shadowCastingMode, Is.EqualTo(ShadowCastingMode.On), "the hero");
            Assert.That(root.Find("HexPodium/Podium").GetComponent<Renderer>().sharedMaterial.GetFloat("_ReceiveShadows"), Is.EqualTo(1f),
                "his shadow lies on the podium");
            Assert.That(root.Find("Floor").GetComponent<Renderer>().sharedMaterial.GetFloat("_ReceiveShadows"), Is.EqualTo(0f),
                "and not on the floor");
            foreach (string flat in new[] { "Floor", "HexPodium/Podium", "HexPodium/PodiumPool", "Backdrop/Skyline", "Motes" })
                Assert.That(root.Find(flat).GetComponent<Renderer>().shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off), flat);
        }

        /// The podium's plate as Godot's own mesh has it (CylinderMesh 1.0 / 1.1 / 0.24 of 6 segments, printed by the
        /// engine): its corners before and after the turn of PI / 6, its sides' normals, which look away from its middle at
        /// every corner (the light runs softly round the edges), and the plate's picture, which is laid on it before the
        /// turn (uv1_triplanar: x and z from above, uv1_scale 1.3) and so is turned with it.
        [Test]
        public void ThePodiumsPlateIsGodots()
        {
            Build(0);
            Mesh m = stage.Root.transform.Find("HexPodium/Podium").GetComponent<MeshFilter>().sharedMesh;
            float[,] corners =                  // own x, z | turned x, z
            {
                { 0f, 1f, 0.5f, 0.866025f }, { 0.866025f, 0.5f, 1f, 0f }, { 0.866025f, -0.5f, 0.5f, -0.866025f },
                { 0f, -1f, -0.5f, -0.866025f }, { -0.866025f, -0.5f, -1f, 0f }, { -0.866025f, 0.5f, -0.5f, 0.866025f },
            };
            const float UP = 0.384623f, OUT = 0.923074f;
            Vector3[] v = m.vertices, n = m.normals;
            Vector2[] uv = m.uv;
            for (int k = 0; k < 6; k++)
            {
                float x = corners[k, 2], z = corners[k, 3];
                Vector3 at = GodotSpace.ToUnity(new GVec3(x, 0.12f, z)), away = GodotSpace.ToUnity(new GVec3(x * OUT, UP, z * OUT));
                int tops = 0, sides = 0;
                for (int i = 0; i < v.Length; i++)
                {
                    if (Vector3.Distance(v[i], at) > 1e-3f)
                        continue;
                    if (n[i].y > 0.99f)
                    {
                        tops++;
                        // (a picture's row 0 is its top in Godot and its foot in Unity: v = 1 - Godot's)
                        var laid = new Vector2(corners[k, 0] * 1.3f, 1f - corners[k, 1] * 1.3f);
                        Assert.That(Mathf.Repeat(uv[i].x - laid.x + 0.5f, 1f), Is.EqualTo(0.5f).Within(1e-3f), "corner " + k + ": u");
                        Assert.That(Mathf.Repeat(uv[i].y - laid.y + 0.5f, 1f), Is.EqualTo(0.5f).Within(1e-3f), "corner " + k + ": v");
                    }
                    else
                    {
                        sides++;
                        Assert.That(Vector3.Distance(n[i], away), Is.LessThan(1e-3f), "corner " + k + ": its side's normal " + n[i]);
                    }
                }
                Assert.That(tops, Is.EqualTo(1), "corner " + k + " of the top");
                Assert.That(sides, Is.GreaterThan(0), "corner " + k + " of the sides");
            }
        }

        static float NoFog(Renderer r) => r.sharedMaterial.GetFloat("_NoFog");

        [Test]
        public void WhatGodotKeepsOutOfTheFog_IsOutOfIt()
        {
            Build(2);
            Transform root = stage.Root.transform;
            Transform hex = root.Find("HexPodium");
            Assert.That(NoFog(root.Find("Floor").GetComponent<MeshRenderer>()), Is.EqualTo(0f), "the floor is fogged");
            Assert.That(NoFog(hex.Find("Podium").GetComponent<MeshRenderer>()), Is.EqualTo(0f), "the podium is fogged");
            Assert.That(NoFog(hex.Find("PodiumEdge").GetComponent<MeshRenderer>()), Is.EqualTo(0f),
                "the edge: _unshaded, not additive");
            Transform pool = hex.Find("PodiumPool");
            if (pool != null)
                Assert.That(NoFog(pool.GetComponent<MeshRenderer>()), Is.EqualTo(1f), "the light pool: additive, disable_fog");
            Assert.That(NoFog(stage.Motes.GetComponent<ParticleSystemRenderer>()), Is.EqualTo(1f), "the motes: additive");
            Transform skyline = stage.Backdrop.transform.Find("Skyline");
            if (skyline != null)
                Assert.That(NoFog(skyline.GetComponent<MeshRenderer>()), Is.EqualTo(1f), "the skyline card: its haze is painted in");
            Transform emblem = stage.Backdrop.transform.Find("YardEmblem");
            if (emblem != null)
                Assert.That(NoFog(emblem.GetComponent<MeshRenderer>()), Is.EqualTo(0f), "the emblem (a Sprite3D) is fogged");
            Transform platform = stage.LineUp.transform.Find("Platform_1");
            Assert.That(NoFog(platform.Find("Ring").GetComponent<MeshRenderer>()), Is.EqualTo(1f), "a line-up ring: additive");
            Assert.That(NoFog(platform.Find("Disc").GetComponent<MeshRenderer>()), Is.EqualTo(0f), "a line-up disc is fogged");
        }
    }
}
