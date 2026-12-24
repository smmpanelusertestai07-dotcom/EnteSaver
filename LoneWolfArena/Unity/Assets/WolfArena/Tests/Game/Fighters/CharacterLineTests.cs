// Settings lane: the thin line round an enemy (Scripts/Game/Fighters/CharacterModel.Line.cs): how near he must be, a sight's zoom, the
// setting, what is made before the fight, and that the program counts as the code does. Who has it in a match: ArenaSensesTests
// (out, knocked, watched, the setting) and OnlineFightersTests.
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
    public sealed class CharacterLineTests
    {
        readonly List<CharacterModel> models = new List<CharacterModel>();
        GameObject stage;
        RenderTexture view;
        Camera eye;
        GameState game;

        [SetUp]
        public void MakeTheView()
        {
            Services.Reset();
            game = new GameState(new EmptyFiles(), null, null, null);
            game.LoadAll();
            Services.Register(game);
            stage = new GameObject("CharacterLineTests");
            view = new RenderTexture(1280, 720, 24);
            eye = new GameObject("eye").AddComponent<Camera>();
            eye.transform.SetParent(stage.transform, false);
            eye.targetTexture = view;
            eye.fieldOfView = 60f;
            CharacterModel.DetailCamera = eye;
        }

        [TearDown]
        public void Remove()
        {
            CharacterModel.DetailCamera = null;
            foreach (CharacterModel m in models)
                if (m != null)
                    m.ReleaseGraph();
            models.Clear();
            eye.targetTexture = null;
            Object.DestroyImmediate(stage);
            Object.DestroyImmediate(view);
            Services.Reset();
        }

        CharacterModel Enemy(string bundle)
        {
            CharacterModel m = CharacterModel.Create(stage.transform, bundle);
            models.Add(m);
            At(m, 5f);
            m.SetOutline(true);
            return m;
        }

        // whether he has it `away` metres ahead of the camera, `side` metres beside the middle of the picture
        bool At(CharacterModel m, float away, float side = 0f)
        {
            eye.transform.position = m.transform.position + new Vector3(-side, 1.2f, -away);
            m.UpdateDetail();
            return m.Outlined;
        }

        [Test]
        public void HeHasItNearAndNotFarAndDoesNotFlickerAtTheEdge()
        {
            CharacterModel m = Enemy("wolf");
            foreach ((float away, bool has, string why) in new[]
            {
                (5f, true, "near"), (18f, true, "thin, still there"), (21.5f, true, "nothing to see of it any more, the hull still on"),
                (22.5f, false, "off"), (21.5f, false, "a step back changes nothing"), (20.2f, true, "on again before it can be seen"),
                (60f, false, "far"),
            })
                Assert.That(At(m, away), Is.EqualTo(has), away + " m: " + why);
            Assert.That(CharacterModel.LINE_ON_M, Is.GreaterThan(CharacterModel.LINE_GONE_M + 0.4f), "it comes on while its width is nothing");
            Assert.That(CharacterModel.LINE_OFF_M, Is.GreaterThan(CharacterModel.LINE_ON_M + 1f));
        }

        [Test]
        public void ItCountsHisSizeOnTheScreen()
        {
            CharacterModel m = Enemy("neon");
            At(m, 40f);
            Assert.That(m.Outlined, Is.False);
            eye.fieldOfView = 2f * Mathf.Rad2Deg * Mathf.Atan(Mathf.Tan(30f * Mathf.Deg2Rad) / 2f);
            Assert.That(At(m, 40f), Is.True, "through a sight that doubles him, 40 m look like 20");
            Assert.That(At(m, 46f), Is.False);
            eye.fieldOfView = 60f;
            Assert.That(At(m, 19f, 19f), Is.True, "beside the middle he is drawn as large as in it: 19 m ahead, whatever the way round");
        }

        [Test]
        public void WithoutTheSettingNothingMarksHimAndTheWarmUpDrawsItAnyway()
        {
            game.Settings[CharacterModel.LINE_SETTING] = false;
            CharacterModel m = Enemy("wolf"), warm = Enemy("wolf");
            Assert.That(m.Outlined, Is.False);
            Assert.That(m.Side, Is.EqualTo(FighterSide.Enemy));
            Assert.That(m.BodyRenderer.sharedMaterials, Has.Length.EqualTo(1), "no hull: not one draw more");
            Assert.That(m.BodyRenderer.sharedMaterials[0].GetFloat("_StencilPass"), Is.EqualTo((float)StencilOp.Keep));
            warm.KeepLine();
            Assert.That(At(warm, 3f), Is.True, "the warm-up's: its program is ready before it is switched on");
        }

        [Test]
        public void ItComesAndGoesInAFightWithoutMakingAnything()
        {
            foreach (string bundle in new[] { "wolf", "default" })
            {
                CharacterModel m = Enemy(bundle);
                int materials = Resources.FindObjectsOfTypeAll<Material>().Length;
                At(m, 60f);
                At(m, 5f);
                Assert.That(Resources.FindObjectsOfTypeAll<Material>().Length, Is.EqualTo(materials), bundle + ": both sets were made with his side");
                Vector3 near = m.transform.position + new Vector3(0f, 1.2f, -5f), far = near - new Vector3(0f, 0f, 55f);
                Assert.That(() =>
                {
                    for (int i = 0; i < 40; i++)
                    {
                        eye.transform.position = i % 2 == 0 ? near : far;
                        m.UpdateDetail();
                    }
                }, ToAllocate.AllocatingGCMemory(Is.Not), bundle);
            }
        }

        /// The program thins the line out between the same metres, and takes the same zoom off (its numbers stand in it).
        [Test]
        public void TheProgramCountsAsTheCodeDoes()
        {
            string text = File.ReadAllText("Assets/WolfArena/Shaders/Resources/CharacterOutline.shader");
            Assert.That(text, Does.Contain("saturate((" + CharacterModel.LINE_GONE_M.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                + " - away) / " + (CharacterModel.LINE_GONE_M - CharacterModel.LINE_WHOLE_M).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + ")"));
            Assert.That(text, Does.Contain("_m11) / 1.7320508"), "1 at 60 degrees");
            Material line = CharacterModel.OutlineMaterial();
            Assert.That(line.renderQueue, Is.EqualTo(CharacterModel.OUTLINE_QUEUE));
            Assert.That(CharacterModel.OUTLINE_QUEUE, Is.GreaterThan((int)RenderQueue.GeometryLast).And.LessThan((int)RenderQueue.Transparent),
                "smoke, sparks and water are drawn over it");
            Assert.That((Vector4)CharacterModel.OUTLINE_COLOR, Is.EqualTo(line.GetVector("_Color")));
        }
    }
}
