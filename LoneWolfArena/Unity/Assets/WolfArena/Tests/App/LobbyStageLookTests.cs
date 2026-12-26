// sp-lineup lane (F05), tests only (PlayMode, WolfArena.App.Tests): the lobby stage's look as lobby.gd has it, on the
// stage (App/Scenes/LobbyStage.cs): Build turns the stage's environment on for the world shaders (LobbyLook: the
// exponential fog, the Filmic tone map, the adjustment, the ambient colour) with the key light as the light of a pass of
// its own, SetQuality follows _apply_quality (LOW: no key shadow, one pass, the 8-bit buffer; from MEDIUM up the key
// light's soft shadow and its pass), what Godot keeps out of the fog stays out (disable_fog: the additive glows, the
// motes, the skyline card; not the floor, the podium's edge), and Dispose turns the look off again. The hero
// is the capsule stand-in (LobbyStage.NewHero left null).
using System;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Game;
using WolfArena.Game.World;
using WolfArena.UI;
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
                "the ambient colour made linear at its energy");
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
            foreach (string flat in new[] { "Floor", "HexPodium/Podium", "HexPodium/PodiumPool", "Backdrop/Skyline", "Motes",
                "Backdrop/StackShadows", "Backdrop/Lamp/LampGlow", "Backdrop/Lamp/LampStreak" })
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
            Assert.That(stage.Backdrop.transform.Find("YardEmblem"), Is.Null, "no emblem behind the hero's hand");
            Transform platform = stage.LineUp.transform.Find("Platform_1");
            Assert.That(NoFog(platform.Find("Ring").GetComponent<MeshRenderer>()), Is.EqualTo(1f), "a line-up ring: additive");
            Assert.That(NoFog(platform.Find("Disc").GetComponent<MeshRenderer>()), Is.EqualTo(0f), "a line-up disc is fogged");
            Transform lamp = stage.Backdrop.transform.Find("Lamp");
            Assert.That(NoFog(lamp.Find("LampGlow").GetComponent<MeshRenderer>()), Is.EqualTo(1f), "the lamp's glow: additive");
            Assert.That(NoFog(lamp.Find("LampStreak").GetComponent<MeshRenderer>()), Is.EqualTo(1f), "its light on the ground: additive");
            Assert.That(NoFog(stage.Backdrop.transform.Find("StackShadows").GetComponent<MeshRenderer>()), Is.EqualTo(0f), "the shadows are fogged");
        }

        // ------------------------------------------------------------------ the game's own yard (Tools/ported_from/look.txt)

        // how well `words` read on `ground` (WCAG's measure, 1 to 21)
        static float PaletteContrast(Color words, Color ground)
        {
            float L(Color c) => 0.2126f * c.linear.r + 0.7152f * c.linear.g + 0.0722f * c.linear.b;
            return (L(words) + 0.05f) / (L(ground) + 0.05f);
        }

        static (float hue, float strong, float bright) Hsv(Color c)
        {
            Color.RGBToHSV(c, out float h, out float s, out float v);
            return (h * 360f, s, v);
        }

        /// A yard on a clear evening of the monsoon: a deep blue sky over one warm band, cool shade, the air blue and light, the sun and
        /// its rim warm; the ground wet with the sky's blue in it, the stacks in strong paint, each its own, so that the first picture
        /// of the game has colour. Nothing on the stage is in the menus' teal: that is PLAY's.
        [Test]
        public void TheYardIsAMonsoonsYard()
        {
            Color top = LobbyStage.SKY_TOP, band = LobbyStage.SKY_HORIZON, shade = LobbyStage.AMBIENT, sun = LobbyStage.SUN_COLOR;
            Assert.That(Hsv(top).hue, Is.InRange(195f, 215f), "a deep blue sky, no evening purple");
            Assert.That(Hsv(top).strong, Is.InRange(0.35f, 0.55f), "... blue, not grey");
            Assert.That(PaletteContrast(UiKit.TEXT, top), Is.GreaterThan(4.5f), "... dark enough for the words along the screen's upper edge");
            Assert.That(Hsv(band).hue, Is.InRange(20f, 40f), "a warm band over the horizon");
            Assert.That(band.grayscale, Is.GreaterThan(top.grayscale * 1.5f), "... the brightest part of the sky");
            Assert.That(shade.b > shade.r && shade.g > shade.r, Is.True, "the shade is cool");
            Assert.That(sun.r > sun.g && sun.g > sun.b, Is.True, "the sun is warm");
            Assert.That(Hsv(new Color(LobbyLookRules.FOG_R, LobbyLookRules.FOG_G, LobbyLookRules.FOG_B)).hue, Is.InRange(160f, 210f), "the haze is cool");
            Assert.That(Hsv(band).strong, Is.GreaterThan(0.5f), "... an evening's, not a pale one");
            var seen = new System.Collections.Generic.HashSet<Color>();
            int painted = 0;
            foreach (var s in LobbyStage.STACKS)
            {
                Assert.That(Hsv(s.color).strong, Is.LessThan(0.72f), "a worn paint: " + s.color);
                Assert.That(seen.Add(s.color), Is.True, "each stack its own: " + s.color);
                Assert.That(s.position.y, Is.EqualTo(0f), "on the ground, none on another: the sky is over the hero");
                painted += Hsv(s.color).strong > 0.5f ? 1 : 0;
            }
            Assert.That(painted, Is.GreaterThanOrEqualTo(3), "three of them have a colour in the rain");
            Assert.That(Hsv(LobbyStage.FLOOR).hue, Is.InRange(190f, 215f), "the wet ground has the sky's blue in it");
            Assert.That(Hsv(LobbyStage.FLOOR).strong, Is.LessThan(0.4f), "... and is no water");
            Assert.That(LobbyStage.AMBIENT_ENERGY, Is.InRange(0.4f, 0.5f), "the shaded side of a stack still shows its paint");
            Assert.That(Hsv(LobbyStage.PODIUM_EDGE).strong, Is.LessThan(0.2f), "the podium's edge is quiet");
            Assert.That(Hsv(LobbyStage.PLUS_COLOR).strong, Is.LessThan(0.2f), "and so is the plus over an empty place");
            Assert.That(LobbyStage.PLUS_COLOR.a, Is.EqualTo(0.85f));
        }

        /// The boxes stand on the ground: under each stack that is not on another lies its own soft shadow, dark up to its foot and
        /// gone a little beyond it.
        [Test]
        public void EveryStackOnTheGroundLiesOnItsShadow()
        {
            Build(1);
            Mesh shadows = stage.Backdrop.transform.Find("StackShadows").GetComponent<MeshFilter>().sharedMesh;
            Vector3[] v = shadows.vertices;
            Color[] c = shadows.colors;
            int at = 0;
            for (int i = 0; i < LobbyStage.STACKS.Length; i++)
            {
                if (LobbyStage.STACKS[i].position.y > 0.01f)
                    continue;
                Transform stack = stage.Backdrop.transform.Find("Stack_" + i);
                Bounds foot = stack.GetComponentInChildren<MeshFilter>().sharedMesh.bounds;
                for (int k = 0; k < 4; k++)
                {
                    Vector3 inner = stack.InverseTransformPoint(v[at + k]), outer = stack.InverseTransformPoint(v[at + 4 + k]);
                    Assert.That(Mathf.Abs(inner.x), Is.EqualTo(foot.extents.x).Within(0.12f), "Stack_" + i + ": the shadow is as long as it");
                    Assert.That(Mathf.Abs(inner.z), Is.EqualTo(foot.extents.z).Within(0.12f), "Stack_" + i + ": and as deep");
                    Assert.That(inner.y, Is.InRange(0.001f, 0.05f), "Stack_" + i + ": just over the ground");
                    Assert.That(Mathf.Abs(outer.x) - Mathf.Abs(inner.x), Is.EqualTo(LobbyStage.STACK_SHADOW).Within(0.01f));
                    Assert.That(Mathf.Abs(outer.z) - Mathf.Abs(inner.z), Is.EqualTo(LobbyStage.STACK_SHADOW).Within(0.01f));
                    Assert.That(c[at + k].a, Is.GreaterThan(0.6f), "dark under it");
                    Assert.That(c[at + 4 + k].a, Is.EqualTo(0f), "gone at its edge");
                }
                at += 8;
            }
            Assert.That(at, Is.EqualTo(v.Length), "a shadow for every stack on the ground and no other");
        }

        /// The hero's podium stands on the ground too: a thin quiet line round a dull plate a little lighter than the ground (dark
        /// shoes and the shade under them are seen on it), and a soft shadow round its foot, which goes with it when a group's
        /// platforms take its place.
        [Test]
        public void ThePodiumIsADullPlateWithAThinLineOnItsShadow()
        {
            Build(1);
            Transform hex = stage.Root.transform.Find("HexPodium");
            Assert.That(LobbyStage.PLATE.grayscale, Is.InRange(LobbyStage.FLOOR.grayscale * 1.05f, LobbyStage.FLOOR.grayscale * 1.4f), "a little lighter than the ground");
            Material steel = hex.Find("Podium").GetComponent<Renderer>().sharedMaterial;
            Assert.That(steel.GetFloat("_Roughness"), Is.GreaterThanOrEqualTo(0.5f), "dull: no white glare at his feet");
            Assert.That(steel.GetFloat("_Metallic"), Is.LessThan(0.5f), "... and not a mirror");
            Bounds plate = hex.Find("Podium").GetComponent<MeshFilter>().sharedMesh.bounds;
            Transform edge = hex.Find("PodiumEdge");
            Bounds line = edge.GetComponent<MeshFilter>().sharedMesh.bounds;
            Assert.That(line.size.y, Is.LessThan(0.02f), "a thin line");
            Assert.That(edge.localPosition.y + line.max.y, Is.LessThan(LobbyStage.PODIUM_TOP), "under the plate's top");
            Assert.That(edge.localPosition.y + line.min.y, Is.GreaterThan(LobbyStage.PODIUM_TOP * 0.85f));
            Mesh shadow = hex.Find("PodiumShadow").GetComponent<MeshFilter>().sharedMesh;
            Vector3[] v = shadow.vertices;
            Color[] c = shadow.colors;
            float foot = plate.extents.x;
            for (int i = 0; i < v.Length; i++)
            {
                Assert.That(v[i].y, Is.InRange(0.001f, 0.05f), "just over the ground");
                float far = new Vector2(v[i].x, v[i].z).magnitude;
                if (i % 2 == 0)
                {
                    Assert.That(far, Is.LessThan(foot), "it starts under the foot");
                    Assert.That(c[i].a, Is.GreaterThan(0.6f), "dark there");
                }
                else
                {
                    Assert.That(far, Is.EqualTo(foot + LobbyStage.PODIUM_SHADOW).Within(0.01f));
                    Assert.That(c[i].a, Is.EqualTo(0f), "gone at its edge");
                }
            }
            int[] t = shadow.triangles;
            for (int i = 0; i < t.Length; i += 3)
                Assert.That(Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]).y, Is.GreaterThan(0f), "its face looks up");
        }

        // a figure whose feet the test moves
        sealed class Walker : ICharacterModel
        {
            public readonly Transform At;
            public readonly Vector3[] Joints = { new Vector3(-0.15f, 0.09f, 0f), new Vector3(-0.17f, 0.02f, 0.14f), new Vector3(0.15f, 0.09f, 0f), new Vector3(0.17f, 0.02f, 0.14f) };

            public Walker(Transform at) => At = at;
            public Vector3 BonePosition(string role) =>
                At.TransformPoint(Joints[role == "foot_l" ? 0 : role == "ball_l" ? 1 : role == "foot_r" ? 2 : 3]);

            public GameObject Root => At.gameObject;
            public void Setup(string bundleId, bool withWeapon = true) { }
            public void ApplyBundle(string bundleId) { }
            public void SetOutline(bool on) { }
            public void SetGlow(bool on) { }
            public void UpdateLocomotion(Vector2 v, int stance, bool onFloor, float delta) { }
            public bool GunUp() => false;
            public void RaiseGun() { }
            public bool StandingUp() => false;
            public float LandDip() => 0f;
            public void SetAim(float pitch, Vector3 aimDir) { }
            public void OnFire() { }
            public void OnPunch() { }
            public void OnJump() { }
            public void PlayReload(float seconds) { }
            public void PlayHeal(bool on) { }
            public void PlaySwap(string modelName, float seconds) { }
            public void PlayHit() { }
            public void PlayThrow() { }
            public void PlayDeath() { }
            public void Revive() { }
            public void PlayVictory(string clip = "victory") { }
            public void PlayLobby(bool cheer = false) { }
            public Vector3 HeadUp() => Vector3.up;
            public void EmptyHands() { }
            public void EquipWeapon(string modelName) { }
            public Vector3 MuzzlePosition() => At.position;
            public bool ArmsUp() => false;
            public void PlaceGun() { }
        }

        /// Everybody on the stage has a soft shade under each shoe: dark in the middle, nothing at its edge, as long as a shoe and
        /// half as wide, turned as the foot is. It goes with the foot and is gone when the foot is ten centimetres up.
        [Test]
        public void ASoftShadeLiesUnderEveryShoeAndGoesWithTheFoot([Values(0, 2)] int level)
        {
            Walker hero = null, friend = null;
            LobbyStage.NewHero = at => hero = new Walker(at);
            LobbyStage.NewMember = (at, look) => friend = new Walker(at);
            Build(level);
            var part = stage.Root.transform.Find("ShoeShades");
            Mesh mesh = part.GetComponent<MeshFilter>().sharedMesh;
            void Step() => stage.StepYard(1f / 60f);
            (Vector3 at, float dark) Shade(int shoe) => (mesh.vertices[shoe * LobbyStage.SHOE_POINTS], mesh.colors[shoe * LobbyStage.SHOE_POINTS].a);

            Step();
            Assert.That(part.gameObject.activeInHierarchy, Is.True, "on every level");
            for (int shoe = 0; shoe < 2; shoe++)
            {
                Vector3 ankle = part.InverseTransformPoint(hero.BonePosition(shoe == 0 ? "foot_l" : "foot_r"));
                Vector3 ball = part.InverseTransformPoint(hero.BonePosition(shoe == 0 ? "ball_l" : "ball_r"));
                var (at, dark) = Shade(shoe);
                Assert.That(dark, Is.EqualTo(LobbyStage.SHOE_COLOR.a).Within(1e-3f), "dark under a foot that stands");
                Assert.That(at.y, Is.EqualTo(LobbyStage.PODIUM_TOP + LobbyStage.SHOE_Y).Within(1e-4f), "on the plate");
                Assert.That(new Vector2(at.x - (ankle.x + ball.x) * 0.5f, at.z - (ankle.z + ball.z) * 0.5f).magnitude, Is.LessThan(0.03f), "under the shoe's middle");
                Vector3 along = new Vector3(ball.x - ankle.x, 0f, ball.z - ankle.z).normalized;
                float far = 0f, wide = 0f;
                Vector3[] v = mesh.vertices;
                Color[] c = mesh.colors;
                for (int i = 1; i < LobbyStage.SHOE_POINTS; i++)
                {
                    int k = shoe * LobbyStage.SHOE_POINTS + i;
                    Vector3 d = v[k] - at;
                    far = Mathf.Max(far, Mathf.Abs(Vector3.Dot(d, along)));
                    wide = Mathf.Max(wide, Vector3.Cross(d, along).magnitude);
                    if (i > LobbyStage.SHOE_RIM)
                        Assert.That(c[k].a, Is.EqualTo(0f), "gone at its edge");
                    else
                        Assert.That(c[k].a, Is.InRange(0.1f, LobbyStage.SHOE_COLOR.a - 0.01f), "softer outward");
                }
                Assert.That(far * 2f, Is.EqualTo(LobbyStage.SHOE_SHADE.x).Within(1e-3f), "as long as a shoe");
                Assert.That(wide * 2f, Is.EqualTo(LobbyStage.SHOE_SHADE.y).Within(1e-3f), "and half as wide");
            }
            int[] t = mesh.triangles;
            Vector3[] p = mesh.vertices;
            for (int i = 0; i < LobbyStage.SHOE_RIM * 9; i += 3)
                Assert.That(Vector3.Cross(p[t[i + 1]] - p[t[i]], p[t[i + 2]] - p[t[i]]).y, Is.GreaterThan(0f), "its face looks up");

            // a step: the left foot goes up and forward
            for (int k = 0; k < 2; k++)
                hero.Joints[k] += new Vector3(0f, 0.09f, 0.1f);
            Vector3 was = Shade(0).at;
            Step();
            Assert.That(Shade(0).dark, Is.InRange(0.01f, LobbyStage.SHOE_COLOR.a * 0.6f), "paler as it goes up");
            Assert.That(Vector3.Distance(Shade(0).at, was), Is.EqualTo(0.1f).Within(1e-3f), "and it goes with the foot");
            Assert.That(Shade(1).dark, Is.EqualTo(LobbyStage.SHOE_COLOR.a).Within(1e-3f), "the other foot stands");
            for (int k = 0; k < 2; k++)
                hero.Joints[k] += new Vector3(0f, 0.06f, 0f);
            Step();
            Assert.That(Shade(0).dark, Is.EqualTo(0f), "gone when the foot is up");

            // a friend beside him has his own two
            Assert.That(Shade(2).dark, Is.EqualTo(0f), "nobody else is there");
            stage.ShowMembers(new System.Collections.Generic.List<(string id, int slot, string bundle)> { ("a", 0, "") });
            stage.SyncLineup(true, true);
            for (int i = 0; i < 60; i++)
                stage.StepLineup(1.0 / 30.0, true);
            Assert.That(friend, Is.Not.Null);
            Step();
            Assert.That(Shade(2).dark > 0.5f && Shade(3).dark > 0.5f, Is.True, "a friend's shoes too");
            Assert.That(Shade(2).at.y, Is.EqualTo(LineupRules.LINEUP_TOP + LobbyStage.SHOE_Y).Within(1e-3f), "on his own plate");
        }

        /// The yard's one lamp hangs over the ground, and the wet ground gives it back in the line from its foot to the camera.
        [Test]
        public void TheLampsLightRunsTowardTheCameraOnTheWetGround()
        {
            Build(1);
            Transform lamp = stage.Backdrop.transform.Find("Lamp"), streak = lamp.Find("LampStreak");
            Vector3 head = lamp.Find("LampHead").position;
            Assert.That(head.y, Is.InRange(4f, 6f));
            Assert.That(streak.position.y, Is.InRange(0.005f, 0.05f), "on the ground");
            Vector3 eye = GodotSpace.ToUnity(new GVec3(0f, 0f, LobbyStage.CAM_DIST)), foot = new Vector3(head.x, 0f, head.z);
            Vector3 way = eye - foot, along = streak.position - foot;
            along.y = 0f;
            Assert.That(Vector3.Angle(way, along), Is.LessThan(0.5f), "it starts under the lamp");
            Assert.That(Vector3.Angle(way, streak.forward), Is.LessThan(0.5f), "and runs toward the camera");
            Assert.That(along.magnitude + LobbyStage.LAMP_STREAK.y * 0.5f, Is.LessThan(way.magnitude - 2f), "it ends before the podium");
        }
    }
}
