// Chars lane, PlayMode: what the TRAINING GROUND's fighters look like (CharacterModel.Look.cs, CharacterModel.BodyFit.cs)
// in the engine's own frame loop: the enemy outline on the bot and never on the player, in the setting's colour
// (arena.gd apply_outlines); a bundle's own body worn instead of its outfit (bundle_body.gd), its maps and its glow
// (lit from MEDIUM, set_glow); the body's shoes kept on the floor in every stance and the gun carried clear of the
// thigh (body_fit_modifier.gd), and no allocation per frame with a body on.
using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Character;
using WolfArena.Game;
using WolfArena.Game.World;
using WolfArena.Core.Rules.Motion;
using static WolfArena.App.Tests.ArenaGolden;
using Object = UnityEngine.Object;
using MotionStance = WolfArena.Core.Rules.Motion.Stance;

namespace WolfArena.App.Tests
{
    public class ArenaCharacterLookTests
    {
        // (recorded at the speeds of that day: these runs are played at them; the game's own: FighterSpeedsTests)
        IDisposable speeds;

        [OneTimeSetUp]
        public void AtTheSpeedsOfTheRecording() => speeds = FighterMotion.Speeds(4.6, 5.5, 1.6, 0.7, 0.7);

        [OneTimeTearDown]
        public void BackToTheGamesSpeeds() => speeds.Dispose();

        static readonly Vector3 HallMiddle = Vector3.zero;

        ArenaEntry entry;
        Player player;
        CharacterModel model;

        [UnitySetUp]
        public IEnumerator LoadTheArenaScene()
        {
            yield return SceneManager.LoadSceneAsync(SceneNames.Arena, LoadSceneMode.Single);
            float until = Time.realtimeSinceStartup + 10f;
            while (true)
            {
                entry = Object.FindAnyObjectByType<ArenaEntry>();
                if (entry != null && entry.Arena != null)
                    break;
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), "ArenaEntry builds the TRAINING GROUND");
                yield return null;
            }
            player = entry.Arena.Player;
            if (entry.Driver != null)
                entry.Driver.enabled = false;
            Time.captureDeltaTime = Time.fixedDeltaTime;
            model = player.Model;
            Assert.That(model, Is.Not.Null, "the character model");
            player.ResetForRound(HallMiddle, D(Run(Load("motion_vectors.json"), "run")["yaw"]));
        }

        [TearDown]
        public void FreeTheClock()
        {
            Time.captureDeltaTime = 0f;
            CharacterModel.SetOutlineColor(0);              // the one red since 1.14 (settings v12 dropped outline_color) [sp-release]
        }

        static IEnumerator Frames(int n)
        {
            for (int i = 0; i < n; i++)
                yield return null;
        }

        static Shader Surface => MapMaterials.LoadShader(CharacterModel.SurfaceShader);

        static void SameColour(Vector4 got, GColor want, string what)
        {
            Assert.That(got.x, Is.EqualTo(want.r).Within(1e-6f), what + " r");
            Assert.That(got.y, Is.EqualTo(want.g).Within(1e-6f), what + " g");
            Assert.That(got.z, Is.EqualTo(want.b).Within(1e-6f), what + " b");
        }

        [UnityTest]
        public IEnumerator TheBotIsOutlinedInTheSettingsColourAndThePlayerIsNot()
        {
            yield return null;
            CharacterModel bot = entry.Arena.Bot.Model;
            Assert.That(bot, Is.Not.Null, "the bot's character model");
            Assert.Throws<System.Collections.Generic.KeyNotFoundException>(() => Arena.Setting("enemy_outline"),
                "ENEMY OUTLINE: no setting since 1.14 (settings v12): always on [sp-release]");
            Assert.That(bot.Outlined, Is.True, "the other side's fighter");
            Assert.That(model.Outlined, Is.False, "never the player's own");
            Material outline = CharacterModel.OutlineMaterial();
            Assert.That(outline.shader, Is.SameAs(MapMaterials.LoadShader(CharacterModel.OutlineShader)));
            Assert.That(outline.renderQueue, Is.EqualTo((int)RenderQueue.Transparent), "Godot's alpha pass: after the opaque");
            Assert.That(outline.GetFloat("_WidthPx"), Is.EqualTo(CharacterModel.OUTLINE_PX));
            SameColour(outline.GetVector("_Color"), SaveTables.OUTLINE_COLORS[0], "outline_color 0: RED");
            Material[] mats = bot.BodyRenderer.sharedMaterials;
            Mesh mesh = bot.BodyRenderer.sharedMesh;
            Assert.That(mats[mats.Length - 1], Is.SameAs(outline), "the hull last");
            Assert.That(mats, Has.Length.EqualTo(bot.BodyKey.Length > 0 ? 2 : mesh.subMeshCount),
                "an outfit: its hull's submesh; a body: its one surface drawn again");
            for (int i = 0; i < mats.Length - 1; i++)
            {
                Assert.That(mats[i].shader, Is.SameAs(Surface), mats[i].name);
                Assert.That(mats[i].GetFloat("_StencilPass"), Is.EqualTo((float)StencilOp.Replace),
                    mats[i].name + ": the silhouette marked (OUTLINE_STENCIL)");
            }
            Material[] own = model.BodyRenderer.sharedMaterials;
            Assert.That(own, Has.Length.EqualTo(model.BodyRenderer.sharedMesh.subMeshCount - (model.BodyKey.Length == 0 ? 1 : 0)),
                "the player's: no hull drawn");
            foreach (Material m in own)
            {
                Assert.That(m, Is.Not.SameAs(outline), m.name);
                Assert.That(m.GetFloat("_StencilPass"), Is.EqualTo((float)StencilOp.Keep), m.name + ": no mark");
            }
            // set_outline_color: every enemy's at once, clamped into the table
            CharacterModel.SetOutlineColor(2);
            SameColour(outline.GetVector("_Color"), SaveTables.OUTLINE_COLORS[2], "outline_color 2: PURPLE");
            CharacterModel.SetOutlineColor(99);
            SameColour(outline.GetVector("_Color"), SaveTables.OUTLINE_COLORS[SaveTables.OUTLINE_COLORS.Count - 1], "clamped");
            // apply_outlines sets no colour (arena.gd on main: settings v12 dropped outline_color; one red since 1.14)
            entry.Arena.ApplyOutlines();
            SameColour(outline.GetVector("_Color"), SaveTables.OUTLINE_COLORS[SaveTables.OUTLINE_COLORS.Count - 1],
                "apply_outlines: no setting's colour");
            CharacterModel.SetOutlineColor(0);
            bot.SetOutline(false);
            Assert.That(bot.BodyRenderer.sharedMaterials, Has.None.SameAs(outline), "off: no hull");
            Assert.That(bot.BodyRenderer.sharedMaterials[0].GetFloat("_StencilPass"), Is.EqualTo((float)StencilOp.Keep));
            entry.Arena.ApplyOutlines();
            Assert.That(bot.Outlined, Is.True, "apply_outlines puts it back");
        }

        [UnityTest]
        public IEnumerator ABundleWithABodyWearsItInsteadOfItsOutfit()
        {
            model.ApplyBundle("wolf");
            Assert.That(model.Bundle, Is.EqualTo("wolf"));
            Assert.That(model.BodyKey, Is.EqualTo("hero_75"), "NIGHT ALPHA's body");
            Assert.That(model.Worn, Is.EqualTo(new[] { "Char_hero_75" }));
            Assert.That(model.Shows("Char_hero_75"), Is.True);
            Assert.That(model.Shows("Body_Head") || model.Shows("Outfit_wolf_Hood"), Is.False, "character.glb's meshes all off");
            Assert.That(model.Fitting, Is.True, "the body's fit runs");
            SkinnedMeshRenderer r = model.BodyRenderer;
            Assert.That(model.GetComponentsInChildren<SkinnedMeshRenderer>(true), Has.Length.EqualTo(1), "still one renderer");
            Assert.That(r.sharedMesh.vertexCount, Is.EqualTo(15631), "manifest.json: hero_75's vertices");
            Assert.That(r.bones, Has.Length.EqualTo(53));
            foreach (Transform bone in r.bones)
                Assert.That(bone != null && bone.IsChildOf(model.RootScene), Is.True, "its joints on our skeleton, by name");
            Material m = r.sharedMaterials[0];
            Assert.That(r.sharedMaterials, Has.Length.EqualTo(1));
            Assert.That(m.shader, Is.SameAs(Surface));
            Assert.That(m.GetTexture("_BaseMap").name, Is.EqualTo("hero_75_albedo"));
            Assert.That(m.GetTexture("_BumpMap").name, Is.EqualTo("hero_75_normal"));
            Assert.That(m.GetTexture("_OrmMap").name, Is.EqualTo("hero_75_orm"));
            Assert.That(m.GetFloat("_BumpScale"), Is.EqualTo(1f), "the normal map at its depth");
            Assert.That(m.GetFloat("_Metallic"), Is.EqualTo(1f), "the GLB's factors (the ORM map scales them)");
            Assert.That(m.GetFloat("_Roughness"), Is.EqualTo(1f));
            Assert.That(m.GetFloat("_Rim"), Is.EqualTo(0f), "a body's own material: no rim");
            Assert.That(m.GetFloat("_Cull"), Is.EqualTo((float)CullMode.Back), "double_sided false");
            // the glow: lit from MEDIUM (a new install's level)
            Assert.That(CharacterModel.GlowWanted(), Is.True);
            Assert.That(model.Glowing, Is.True);
            Assert.That(m.GetTexture("_EmissionMap").name, Is.EqualTo("hero_75_glow"));
            Assert.That(m.GetFloat("_EmissionEnergy"), Is.EqualTo(1.6f).Within(1e-6f), "the entry's energy");
            model.SetGlow(false);
            Assert.That(r.sharedMaterials[0].GetTexture("_EmissionMap"), Is.Null, "put out (LOW)");
            model.SetGlow(true);
            Assert.That(r.sharedMaterials[0].GetTexture("_EmissionMap"), Is.Not.Null, "lit again");
            // outlined: the body's one surface drawn again with the hull's material
            model.SetOutline(true);
            Assert.That(r.sharedMaterials, Has.Length.EqualTo(2));
            Assert.That(r.sharedMaterials[1], Is.SameAs(CharacterModel.OutlineMaterial()));
            model.SetOutline(false);
            yield return Frames(3);
            Assert.That(r.enabled, Is.True);
            // BLAZE RUNNER: its own body, two-sided, the albedo alone
            model.ApplyBundle("blaze");
            Assert.That(model.BodyKey, Is.EqualTo("orange"));
            m = r.sharedMaterials[0];
            Assert.That(m.GetTexture("_BaseMap").name, Is.EqualTo("orange_albedo"));
            Assert.That(m.GetFloat("_Cull"), Is.EqualTo((float)CullMode.Off), "double_sided");
            Assert.That(m.GetFloat("_Roughness"), Is.EqualTo(0.8f).Within(1e-6f));
            Assert.That(m.GetFloat("_Metallic"), Is.EqualTo(0f));
            Assert.That(m.GetTexture("_EmissionMap"), Is.Null, "no glow map");
            Assert.That(m.GetFloat("_BumpScale"), Is.EqualTo(0f), "no normal map");
            // an outfit of character.glb again: the body taken off
            model.ApplyBundle("desert");
            Assert.That(model.BodyKey, Is.EqualTo(""));
            Assert.That(model.Fitting, Is.False);
            Assert.That(model.Shows("Outfit_desert_Cap") && model.Shows("Body_Head"), Is.True);
            Assert.That(r.sharedMaterials[0].shader, Is.SameAs(Surface));
            yield return Frames(3);
        }

        [UnityTest]
        public IEnumerator TheBodysShoesStayOnTheFloorInEveryStance()
        {
            var still = new GVec2(0f, 0f);
            foreach (string bundle in new[] { "wolf", "blaze", "phantom", "strike", "w_jugnu", "w_koel", "m_garaj", "m_cheel" })
            {
                model.ApplyBundle(bundle);
                Assert.That(model.Fitting, Is.True, bundle);
                int checkedFeet = 0;
                foreach (MotionStance stance in new[] { MotionStance.Crouch, MotionStance.Prone, MotionStance.Stand })
                {
                    for (int i = 0; i < 150; i++)
                    {
                        model.Tick(still, stance, true, false, false, 1.0 / 60.0);
                        model.Animate(1f / 60f);
                        model.EvaluateGraph();
                        model.UpdateSkeleton();
                    }
                    for (int side = 0; side < 2; side++)
                    {
                        float low = model.LowestSole(side);
                        if (float.IsInfinity(low))
                            continue;       // (its ankle over FOOT_HIGH: not checked)
                        checkedFeet++;
                        Assert.That(low, Is.GreaterThanOrEqualTo(-CharacterModel.SOLE_SINK - 1e-3f),
                            bundle + " " + stance + ": the lowest point of shoe " + side + " (m above the floor)");
                    }
                }
                Assert.That(checkedFeet, Is.GreaterThanOrEqualTo(4), bundle + ": the feet on the floor were checked");
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator TheGunCarriedLowSwingsTheRightArmOutAndTheAimTakesItBack()
        {
            model.ApplyBundle("blaze");
            // (the gun stays up READY_HOLD s of the wall clock after a raise: a new round's, a shot's)
            float until = Time.realtimeSinceStartup + (float)CharacterGait.READY_HOLD + 0.5f;
            while (Time.realtimeSinceStartup < until)
                yield return null;
            yield return Frames(60);
            Assert.That(model.WeaponShown, Is.True, "the round's gun in the hands");
            Assert.That(model.Locomotion.Carry, Is.GreaterThan(0.9), "carried low (no shot, no aim)");
            Assert.That(model.CarryOut, Is.GreaterThan(0.9f), "the arm out, eased in at HAND_RATE");
            model.RaiseGun();
            yield return Frames(30);
            Assert.That(model.ArmsUp(), Is.True);
            Assert.That(model.CarryOut, Is.EqualTo(0f), "the aim pose: where a shot leaves");
            model.ApplyBundle("default");
            Assert.That(model.CarryOut, Is.EqualTo(0f));
        }

        [UnityTest]
        public IEnumerator AFrameWithABodyOnAllocatesNothing()
        {
            model.ApplyBundle("wolf");
            yield return Frames(30);
            var still = new GVec2(0f, 0f);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 60; i++)
            {
                model.Tick(still, i < 30 ? MotionStance.Stand : MotionStance.Crouch, true, false, false, 1.0 / 60.0);
                model.Animate(1f / 60f);
                model.EvaluateGraph();
                model.UpdateSkeleton();
                model.LowestSole(0);
            }
            long after = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(after - before, Is.EqualTo(0L), "bytes allocated by 60 ticks and frames of a model with a body on");
        }
    }
}
