// The flat shadow the sun gives a fighter on the big map (Scripts/Game/Fighters/FighterFootShade.Sun.cs): from MEDIUM up one beside each,
// in the draw of the soft places under their feet; as long as he is high, along the sun's way, half as dark in the shade of a wall,
// shorter where the ground ends, on shallow water and none in deep; none in the hall.
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Game.World;
using WolfArena.Save;
using ToAllocate = UnityEngine.TestTools.Constraints.ConstraintExtensions;

namespace WolfArena.Game.Tests
{
    public sealed class FighterSunShadeTests
    {
        const float DT = 1f / 60f;
        static readonly Vector3 SUN = Quaternion.Euler(42f, 128f, 0f) * Vector3.forward, WAY = new Vector3(SUN.x, 0f, SUN.z).normalized;

        readonly List<CharacterModel> models = new List<CharacterModel>();
        readonly List<Vector3> at = new List<Vector3>();
        readonly List<Vector2> dark = new List<Vector2>();
        GameObject arena;
        Camera eye;
        FighterFootShade shade;
        int levelWas;

        [SetUp]
        public void MakeTheGround()
        {
            Services.Reset();
            var game = new GameState(new EmptyFiles(), null, null, null);
            game.LoadAll();
            Services.Register(game);
            levelWas = MapLook.Level;
            MapLook.SetLevel(2);
            arena = new GameObject("FighterSunShadeTests");
            Box("Floor", new Vector3(0f, -0.5f, 0f), new Vector3(60f, 1f, 60f));
            eye = new GameObject("eye").AddComponent<Camera>();
            eye.transform.SetParent(arena.transform, false);
            eye.transform.position = new Vector3(0f, 1.5f, -6f);
            eye.enabled = false;
            CharacterModel.DetailCamera = eye;
            shade = FighterFootShade.Under(arena.transform);
            FighterFootShade.Sun = SUN;
        }

        [TearDown]
        public void Remove()
        {
            FighterFootShade.Sun = Vector3.zero;
            Effects.WaterHeight = null;
            CharacterModel.DetailCamera = null;
            foreach (CharacterModel m in models)
                if (m != null)
                    m.ReleaseGraph();
            models.Clear();
            Object.DestroyImmediate(arena);
            MapLook.SetLevel(levelWas);
            Services.Reset();
        }

        GameObject Box(string name, Vector3 middle, Vector3 size)
        {
            var box = new GameObject(name) { layer = Layers.World };
            box.transform.SetParent(arena.transform, false);
            box.transform.position = middle;
            box.AddComponent<BoxCollider>().size = size;
            Physics.SyncTransforms();
            return box;
        }

        CharacterModel Fighter(Vector3 feet)
        {
            var body = new GameObject("Fighter");
            body.transform.SetParent(arena.transform, false);
            body.transform.position = feet;
            CharacterModel m = CharacterModel.Create(body.transform, "default");
            models.Add(m);
            shade.Follow(m);
            return m;
        }

        // the shadow of the fighter followed as number `i`: the middle of its two ends and how dark each is; null: he has none
        (Vector3 foot, Vector3 head, float feet, float top)? Piece(int i = 0)
        {
            Mesh mesh = shade.GetComponent<MeshFilter>().sharedMesh;
            mesh.GetVertices(at);
            mesh.GetUVs(1, dark);
            int c = at.Count / 2 + i * 4;
            if (!shade.Drawn.enabled || dark[c].y == 0f)
                return null;
            return ((at[c] + at[c + 3]) * 0.5f, (at[c + 1] + at[c + 2]) * 0.5f, -dark[c].y, -dark[c + 1].y);
        }

        void Pictures(int n)
        {
            for (int i = 0; i < n; i++)
                shade.Frame(DT);
        }

        [Test]
        public void FromMediumUpEachHasOneInTheSameDraw()
        {
            for (int i = 0; i < 8; i++)
                Fighter(new Vector3(-7f + 2f * i, 0f, 3f));
            foreach (int level in new[] { 0, 1, 2, 3 })
            {
                MapLook.SetLevel(level);
                Pictures(4);
                Assert.That(shade.Shown, Is.EqualTo(8));
                Assert.That(shade.SunShown, Is.EqualTo(level > 0 ? 8 : 0), "level " + level);
                Assert.That(shade.GetComponents<Renderer>().Length == 1 && shade.Drawn.sharedMaterials.Length == 1 && shade.GetComponent<MeshFilter>().sharedMesh.subMeshCount == 1, "one draw");
                for (int i = 0; i < 8; i++)
                {
                    var p = Piece(i);
                    Assert.That(p.HasValue, Is.EqualTo(level > 0));
                    if (!p.HasValue)
                        continue;
                    var feet = new Vector3(-7f + 2f * i, FighterFootShade.LIFT, 3f);
                    Assert.That((p.Value.foot - feet).magnitude, Is.LessThan(1e-3f), "it begins at his feet");
                    Assert.That((p.Value.head - feet - WAY * FighterFootShade.SUN_STANDS).magnitude, Is.LessThan(1e-2f), "and goes the way of the light");
                    Assert.That(p.Value.feet, Is.EqualTo(FighterFootShade.SUN_FEET).Within(1e-3f));
                    Assert.That(p.Value.top, Is.EqualTo(FighterFootShade.SUN_HEAD).Within(1e-3f));
                    Assert.That(shade.GetComponent<MeshFilter>().sharedMesh.bounds.Contains(p.Value.head), "inside the bounds");
                }
            }
            FighterFootShade.Sun = Vector3.zero;
            Pictures(2);
            Assert.That(shade.Shown == 8 && shade.SunShown == 0 && Piece() == null, "in the hall the sun draws them itself");
        }

        [Test]
        public void ItIsAsLongAsHeIsHigh()
        {
            CharacterModel m = Fighter(Vector3.zero);
            foreach ((int stance, float wide) in new[] { (1, FighterFootShade.SUN_CROUCHES), (2, FighterFootShade.SUN_LIES), (0, FighterFootShade.SUN_STANDS) })
            {
                for (int i = 0; i < 120; i++)
                    m.UpdateLocomotion(Vector2.zero, stance, true, DT);
                Pictures(60);
                var p = Piece();
                Assert.That(p.HasValue, "stance " + stance);
                Assert.That((p.Value.head - p.Value.foot).magnitude, Is.EqualTo(wide).Within(0.03f), "stance " + stance);
            }
        }

        [Test]
        public void InTheShadeOfAWallItIsHalfAsDark()
        {
            Fighter(Vector3.zero);
            Pictures(30);
            Assert.That(Piece().Value.feet, Is.EqualTo(FighterFootShade.SUN_FEET).Within(1e-3f));
            GameObject wall = Box("Wall", -WAY * 3f + Vector3.up * 3f, new Vector3(6f, 6f, 1f));
            wall.transform.rotation = Quaternion.LookRotation(WAY);
            Physics.SyncTransforms();
            Pictures(30);
            Assert.That(Piece().Value.feet, Is.EqualTo(FighterFootShade.SUN_FEET * FighterFootShade.SUN_SHADED).Within(1e-3f), "between him and the sun");
            wall.transform.position = WAY * 3f + Vector3.up * 3f;
            Physics.SyncTransforms();
            Pictures(30);
            Assert.That(Piece().Value.feet, Is.EqualTo(FighterFootShade.SUN_FEET).Within(1e-3f), "behind him it takes no light");
        }

        [Test]
        public void ItEndsWhereTheGroundDoes()
        {
            Box("Crate", new Vector3(20f, 0.5f, 0f), new Vector3(2f, 1f, 2f));
            Fighter(new Vector3(20f, 1f, 0f));
            eye.transform.position = new Vector3(20f, 2.5f, -6f);
            Pictures(4);
            var p = Piece();
            float length = (p.Value.head - p.Value.foot).magnitude;
            Assert.That(length, Is.InRange(0.5f, 1.3f), "not out into the air beside the crate");
            Assert.That(p.Value.head.y, Is.EqualTo(1f + FighterFootShade.LIFT).Within(0.02f));
        }

        [Test]
        public void ItLiesOnShallowWaterAndIsGoneInDeep()
        {
            Fighter(Vector3.zero);
            Effects.WaterHeight = _ => float.NaN;
            Pictures(4);
            Assert.That(Piece().Value.head.y, Is.EqualTo(FighterFootShade.LIFT).Within(1e-3f), "dry");
            Effects.WaterHeight = _ => 0.3f;
            Pictures(4);
            Assert.That(Piece().Value.head.y, Is.EqualTo(0.3f + FighterFootShade.LIFT).Within(1e-3f), "on the water, not on its bed");
            Effects.WaterHeight = _ => 0.6f;
            Pictures(4);
            Assert.That(shade.SunShown == 0 && Piece() == null, "over his knees");
        }

        [Test]
        public void InAJumpItMovesOffAndThins()
        {
            CharacterModel m = Fighter(Vector3.zero);
            Pictures(4);
            m.transform.parent.position = new Vector3(0f, 0.6f, 0f);
            Pictures(1);
            var p = Piece();
            Assert.That(p.Value.feet, Is.LessThan(FighterFootShade.SUN_FEET * 0.6f));
            Assert.That(Vector3.Dot(p.Value.foot, WAY), Is.EqualTo(0.6f * new Vector2(SUN.x, SUN.z).magnitude / -SUN.y).Within(0.02f), "the sun throws it farther");
            Assert.That(p.Value.foot.y, Is.EqualTo(FighterFootShade.LIFT).Within(1e-3f), "on the ground");
        }

        [Test]
        public void APictureOfThemMakesNoMemory()
        {
            for (int i = 0; i < 4; i++)
                Fighter(new Vector3(-3f + 2f * i, 0f, 3f));
            Pictures(4);
            Assert.That(() => shade.Frame(DT), ToAllocate.AllocatingGCMemory(Is.Not));
            Assert.That(shade.SunShown, Is.EqualTo(4));
        }

        [Test]
        public void TheProgramKnowsItsOutline()
        {
            string text = File.ReadAllText(Path.Combine(Application.dataPath, "WolfArena/Shaders/Resources/WorldEffect.shader"));
            Assert.That(text, Does.Contain("if (input.left < 0.0)"));
            Assert.That(text, Does.Contain("abs(p.x) * 0.36"), "FighterFootShade.SUN_HALF");
            Assert.That(FighterFootShade.SUN_HALF, Is.EqualTo(0.36f));
            Assert.That(text, Does.Contain("(0.54 - y) * 1.9"), "FighterFootShade.SUN_STANDS");
            Assert.That(FighterFootShade.SUN_STANDS, Is.EqualTo(1.9f));
        }
    }
}
