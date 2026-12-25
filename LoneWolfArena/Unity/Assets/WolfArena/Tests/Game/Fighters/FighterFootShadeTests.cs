// The dark place under everybody's feet (Scripts/Game/Fighters/FighterFootShade.cs): one draw for all of them, where each stands, as wide
// as he is, on a slope as it lies, cut off at an edge, thinner in a jump; none under one who is hidden, out, far away or in the flood.
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Core;
using WolfArena.Game.World;
using WolfArena.Save;
using ToAllocate = UnityEngine.TestTools.Constraints.ConstraintExtensions;

namespace WolfArena.Game.Tests
{
    public sealed class FighterFootShadeTests
    {
        const float DT = 1f / 60f;

        readonly List<CharacterModel> models = new List<CharacterModel>();
        readonly List<Vector3> at = new List<Vector3>();
        readonly List<Vector2> uv = new List<Vector2>(), dark = new List<Vector2>();
        GameObject arena;
        Camera eye;
        FighterFootShade shade;
        int levelWas;

        [SetUp]
        public void MakeTheHall()
        {
            Services.Reset();
            var game = new GameState(new EmptyFiles(), null, null, null);
            game.LoadAll();
            Services.Register(game);
            levelWas = MapLook.Level;
            MapLook.SetLevel(0);
            arena = new GameObject("FighterFootShadeTests");
            Box("Floor", new Vector3(0f, -0.5f, 0f), new Vector3(40f, 1f, 40f));
            eye = new GameObject("eye").AddComponent<Camera>();
            eye.transform.SetParent(arena.transform, false);
            eye.transform.position = new Vector3(0f, 1.5f, -6f);
            eye.enabled = false;
            CharacterModel.DetailCamera = eye;
            shade = FighterFootShade.Under(arena.transform);
        }

        [TearDown]
        public void Remove()
        {
            CharacterModel.DetailCamera = null;
            foreach (CharacterModel m in models)
                if (m != null)
                    m.ReleaseGraph();
            models.Clear();
            Object.DestroyImmediate(arena);
            MapLook.SetLevel(levelWas);
            Services.Reset();
        }

        void Box(string name, Vector3 middle, Vector3 size, Quaternion? turn = null)
        {
            var box = new GameObject(name) { layer = Layers.World };
            box.transform.SetParent(arena.transform, false);
            box.transform.SetPositionAndRotation(middle, turn ?? Quaternion.identity);
            box.AddComponent<BoxCollider>().size = size;
            Physics.SyncTransforms();
        }

        CharacterModel Fighter(Vector3 feet, float yaw = 0f)
        {
            var body = new GameObject("Fighter");
            body.transform.SetParent(arena.transform, false);
            body.transform.SetPositionAndRotation(feet, Quaternion.Euler(0f, yaw, 0f));
            CharacterModel m = CharacterModel.Create(body.transform, "default");
            models.Add(m);
            shade.Follow(m);
            return m;
        }

        static void Pose(CharacterModel m, int stance)
        {
            for (int i = 0; i < 120; i++)
                m.UpdateLocomotion(Vector2.zero, stance, true, DT);
        }

        // the piece of the fighter followed as number `i`: its corners, or null if the picture has none of his
        Vector3[] Piece(int i = 0)
        {
            Mesh mesh = shade.GetComponent<MeshFilter>().sharedMesh;
            mesh.GetVertices(at);
            mesh.GetUVs(0, uv);
            mesh.GetUVs(1, dark);
            return shade.Drawn.enabled && dark[i * 4].y > 0f ? at.GetRange(i * 4, 4).ToArray() : null;
        }

        // how wide and how long it is
        static Vector2 Size(Vector3[] p) => new Vector2((p[3] - p[0]).magnitude, (p[1] - p[0]).magnitude);

        [Test]
        public void EverybodyHasHis_AndAllOfThemAreOneDraw()
        {
            for (int i = 0; i < 8; i++)
                Fighter(new Vector3(-7f + 2f * i, 0f, 3f), 30f * i);
            shade.Frame(DT);
            Assert.That(shade.Shown, Is.EqualTo(8));
            Assert.That(arena.GetComponentsInChildren<FighterFootShade>().Length, Is.EqualTo(1));
            Assert.That(FighterFootShade.Under(arena.transform), Is.SameAs(shade), "the same one for the next fighter");
            Assert.That(shade.GetComponents<Renderer>().Length, Is.EqualTo(1));
            Assert.That(shade.Drawn.sharedMaterials.Length, Is.EqualTo(1));
            Assert.That(shade.GetComponent<MeshFilter>().sharedMesh.subMeshCount, Is.EqualTo(1));
            Assert.That(shade.Drawn.shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off));
            Material m = shade.Drawn.sharedMaterial;
            Assert.That(m.GetFloat("_ZTest"), Is.EqualTo((float)CompareFunction.LessEqual), "behind a crate it is not seen");
            Assert.That(m.renderQueue, Is.LessThan((int)RenderQueue.Transparent), "under everything else one sees through");
            for (int i = 0; i < 8; i++)
            {
                Vector3[] p = Piece(i);
                Vector3 middle = (p[0] + p[2]) * 0.5f;
                Assert.That((middle - new Vector3(-7f + 2f * i, FighterFootShade.LIFT, 3f)).magnitude, Is.LessThan(1e-3f), "under number " + i);
                Assert.That((Size(p) - FighterFootShade.STANDS).magnitude, Is.LessThan(0.02f), "as wide as number " + i);
                Assert.That(Vector3.Angle(p[1] - p[0], models[i].transform.forward), Is.LessThan(0.1f), "turned as he is");
                Assert.That(shade.GetComponent<MeshFilter>().sharedMesh.bounds.Contains(middle), "inside the bounds");
                Assert.That(Vector3.Cross(p[1] - p[0], p[2] - p[0]).y, Is.GreaterThan(0f), "its face up");
            }
        }

        [Test]
        public void ItIsAsBigAsHeIsLow_AndLiesAlongHimWhenHeLies()
        {
            CharacterModel m = Fighter(Vector3.zero, 40f);
            foreach ((int stance, Vector2 size) in new[] { (1, FighterFootShade.CROUCHES), (2, FighterFootShade.LIES), (0, FighterFootShade.STANDS) })
            {
                Pose(m, stance);
                shade.Frame(DT);
                Vector3[] p = Piece();
                Assert.That((Size(p) - size).magnitude, Is.LessThan(0.03f), "stance " + stance + ": " + Size(p).ToString("F2"));
                Assert.That(Vector3.Angle(p[1] - p[0], Quaternion.Euler(0f, 40f, 0f) * Vector3.forward), Is.LessThan(1f));
            }
        }

        [Test]
        public void NoneUnderOneWhoIsHiddenOutOrFar()
        {
            CharacterModel m = Fighter(Vector3.zero);
            shade.Frame(DT);
            Assert.That(shade.Shown, Is.EqualTo(1));
            m.SetVisible(false);
            shade.Frame(DT);
            Assert.That(shade.Shown == 0 && !shade.Drawn.enabled, "through a sight, and with the camera at his head");
            m.SetVisible(true);
            shade.Frame(DT);
            Assert.That(shade.Shown, Is.EqualTo(1), "back at once");
            m.transform.parent.gameObject.SetActive(false);
            shade.Frame(DT);
            Assert.That(shade.Shown, Is.EqualTo(0), "not in the round");
            m.transform.parent.gameObject.SetActive(true);
            eye.transform.position = new Vector3(0f, 1.5f, -43f);
            shade.Frame(DT);
            Assert.That(shade.Shown, Is.EqualTo(0), "too far to see it");
            eye.transform.position = new Vector3(0f, 1.5f, -6f);
            m.PlayDeath();
            for (int i = 0; i < 20; i++)
                shade.Frame(DT);
            Assert.That(shade.Shown, Is.EqualTo(0), "out");
            m.Revive();
            for (int i = 0; i < 20; i++)
                shade.Frame(DT);
            Assert.That(Piece() != null && Mathf.Abs(dark[0].y - FighterFootShade.DARK[0]) < 1e-3f, "in the next round he has it again");
            m.ReleaseGraph();
            Object.DestroyImmediate(m.transform.parent.gameObject);
            shade.Frame(DT);
            Assert.That(shade.Shown == 0 && !shade.Drawn.enabled, "gone with him");
            Fighter(new Vector3(2f, 0f, 0f));
            shade.Frame(DT);
            Assert.That(shade.Shown, Is.EqualTo(1), "his place is free for the next one");
        }

        [Test]
        public void NoneInTheFlood()
        {
            CharacterModel m = Fighter(new Vector3(5f, 0f, 0f));
            Box("Crate", new Vector3(8f, 0.5f, 0f), Vector3.one * 2f);
            Fighter(new Vector3(8f, 1.5f, 0f));
            ZoneWall flood = ZoneWall.Build(arena.transform);
            try
            {
                shade.Frame(DT);
                Assert.That(shade.Shown, Is.EqualTo(2), "there is none yet");
                flood.Visible = true;
                flood.Place(Vector3.zero, 3f);
                flood.Water.Place(Vector3.zero, 3f);
                flood.Water.Drawn = true;
                Assert.That(WaterSurface.Now, Is.SameAs(flood.Water));
                shade.Frame(DT);
                Assert.That(Piece(0) == null && Piece(1) != null, "in it none, on a crate over it his");
                m.transform.parent.position = new Vector3(1f, 0f, 0f);
                shade.Frame(DT);
                Assert.That(Piece(0) != null, "inside the dry circle");
            }
            finally
            {
                flood.Dispose();
            }
            Assert.That(WaterSurface.Now, Is.Null);
        }

        [Test]
        public void ItIsThinnerInAJump_AndWeakerWhereTheSunHasAShadow()
        {
            CharacterModel m = Fighter(Vector3.zero);
            foreach ((int level, float want) in new[] { (0, 0.55f), (1, 0.35f), (2, 0.35f), (3, 0.35f) })
            {
                MapLook.SetLevel(level);
                m.transform.parent.position = Vector3.zero;
                shade.Frame(DT);
                Assert.That(Piece(), Is.Not.Null);
                Assert.That(dark[0].y, Is.EqualTo(want).Within(1e-3f), "level " + level);
                m.transform.parent.position = new Vector3(0f, 0.6f, 0f);
                shade.Frame(DT);
                Vector3[] p = Piece();
                Assert.That(dark[0].y, Is.EqualTo(want * 0.5f).Within(1e-3f), "half way up");
                Assert.That(p[0].y, Is.EqualTo(FighterFootShade.LIFT).Within(1e-4f), "it stays on the ground");
            }
            m.transform.parent.position = new Vector3(0f, 1.25f, 0f);
            shade.Frame(DT);
            Assert.That(shade.Shown, Is.EqualTo(0));
        }

        [Test]
        public void ItLiesOnARamp_AndEndsWhereACrateDoes()
        {
            Quaternion slope = Quaternion.Euler(-20f, 0f, 0f);
            Box("Ramp", new Vector3(-10f, 1f, 0f), new Vector3(3f, 0.2f, 8f), slope);
            Vector3 up = slope * Vector3.up;
            CharacterModel on = Fighter(new Vector3(-10f, 1f, 0f) + up * 0.1f, 90f);
            shade.Frame(DT);
            Vector3[] p = Piece();
            Vector3 face = Vector3.Cross(p[1] - p[0], p[2] - p[0]).normalized;
            Assert.That(Vector3.Angle(face, up), Is.LessThan(0.5f), "tilted with it");
            foreach (Vector3 c in p)
                Assert.That(Vector3.Dot(c - on.transform.position, up), Is.EqualTo(FighterFootShade.LIFT).Within(5e-3f), "a centimetre over it");

            Box("Crate", new Vector3(10f, 0.5f, 0f), Vector3.one);
            CharacterModel edge = Fighter(new Vector3(10.4f, 1f, 0f));
            shade.Frame(DT);
            p = Piece(1);
            Assert.That(p[2].x, Is.EqualTo(10.5f).Within(2e-3f), "to his right it ends with the crate");
            Assert.That(p[0].x, Is.EqualTo(10.4f - FighterFootShade.STANDS.x * 0.5f).Within(2e-3f), "to his left it is whole");
            Assert.That(uv[6].x, Is.EqualTo(0.5f + 0.5f * 0.1f / (FighterFootShade.STANDS.x * 0.5f)).Within(1e-2f), "and is cut there, not pressed together");
            Box("Crate beside it", new Vector3(11f, 0.5f, 0f), Vector3.one);
            for (int i = 0; i < 3; i++)
                shade.Frame(DT);
            Assert.That(Piece(1)[2].x, Is.EqualTo(10.4f + FighterFootShade.STANDS.x * 0.5f).Within(2e-3f), "over two crates side by side it goes on");
            Assert.That(edge.Visible);
        }

        [Test]
        public void APictureOfThemMakesNoMemory()
        {
            for (int i = 0; i < 4; i++)
                Fighter(new Vector3(-3f + 2f * i, 0f, 3f));
            shade.Frame(DT);
            Assert.That(() => shade.Frame(DT), ToAllocate.AllocatingGCMemory(Is.Not));
            Assert.That(shade.Shown, Is.EqualTo(4));
        }

        [Test]
        public void TheProgramDrawsItRoundAndFlat()
        {
            string text = File.ReadAllText(Path.Combine(Application.dataPath, "WolfArena/Shaders/Resources/WorldEffect.shader"));
            Assert.That(shade.Drawn.sharedMaterial.GetFloat("_Billboard"), Is.EqualTo(6f));
            Assert.That(text, Does.Contain("if (_Billboard < 0.5 || _Billboard > 5.5)"), "its corners stay where they are");
            Assert.That(text, Does.Contain("if ((_Billboard > 1.5 && _Billboard < 2.5) || _Billboard > 5.5)"), "whole in its middle, nothing at its edge");
            Assert.That(text, Does.Contain("if (_Billboard > 3.5 && _Billboard < 5.5)"), "and it is no trail");
        }
    }
}
