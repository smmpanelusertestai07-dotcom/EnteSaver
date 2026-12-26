// Chars lane STEP 1, PlayMode: the TRAINING GROUND's player drawn as the character (character_model.gd) in the
// engine's own frame loop.
using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game;
using WolfArena.Game.World;
using static WolfArena.App.Tests.ArenaGolden;
using Object = UnityEngine.Object;
using T = WolfArena.Core.Rules.Character.CharacterAnimTree;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// PlayMode (chars lane STEP 1): the Arena scene's player is the character model, character.glb wearing the
    /// profile's outfit (one renderer, the character's shader), its Animator playing the tree's clips through the
    /// Playables graph in the engine's frame loop, one physics tick a frame (Time.captureDeltaTime), the inputs through
    /// IPlayerControls with the touch driver off. Standing, the pose is the idle's (the legs, the spine, the head) and, the hands emptied,
    /// fists_idle's (the arms: the fists are out as with Godot's empty_hands) at the tree's times, bone by bone as
    /// AnimationClip.SampleAnimation poses a second copy of the GLB; a full run plays runx_fwd the same way, its legs
    /// striding; a light push walks on a blend of the idle and the run.
    /// </summary>
    public class ArenaCharacterSceneTests
    {
        // (recorded at the speeds of that day: these runs are played at them; the game's own: FighterSpeedsTests)
        IDisposable speeds;

        [OneTimeSetUp]
        public void AtTheSpeedsOfTheRecording() => speeds = FighterMotion.Speeds(4.6, 5.5, 1.6, 0.7, 0.7);

        [OneTimeTearDown]
        public void BackToTheGamesSpeeds() => speeds.Dispose();

        // the open centre bay: a second and more of a run from here at the golden run's yaw stays clear (ArenaSceneTests)
        static readonly Vector3 HallMiddle = Vector3.zero;
        const float Degrees = 0.5f;

        // bones the base (the stance spaces) poses alone, and bones of the fists' layer (FIST_BONES)
        static readonly string[] BaseBones =
        {
            "pelvis", "spine_01", "spine_03", "neck_01", "head", "clavicle_l", "thigh_l", "calf_l", "foot_l", "thigh_r",
            "calf_r", "foot_r",
        };
        static readonly string[] ArmBones = { "upperarm_l", "lowerarm_l", "hand_l", "upperarm_r", "lowerarm_r", "hand_r" };

        static GDict golden;

        ArenaEntry entry;
        Player player;
        GameObject reference;

        static GDict Golden => golden ??= Load("motion_vectors.json");

        // No HUD (ArenaEntry.NewHud null): these tests drive the player themselves, and the HUD's joystick would set
        // move_dir each frame (HUD.UpdateMovement) over theirs.
        [UnitySetUp]
        public IEnumerator LoadTheArenaScene()
        {
            ArenaEntry.NewHud = null;
            Assert.That(SceneEntry.EntryFor(SceneNames.Arena), Is.EqualTo(typeof(ArenaEntry)), "the Arena scene's entry");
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
        }

        [TearDown]
        public void FreeTheClock()
        {
            Time.captureDeltaTime = 0f;
            ArenaEntry.NewHud = ArenaEntry.MatchHud;
            if (reference != null)
                Object.Destroy(reference);
            reference = null;
        }

        [UnityTest]
        public IEnumerator ThePlayerIsDrawnAsTheCharacterInTheProfilesOutfit()
        {
            CharacterModel model = player.Model;
            Assert.That(model, Is.Not.Null, "character.glb is in Resources/Art/character: the model, not the capsule");
            Assert.That(player.Body, Is.SameAs(model.transform), "the drawn body");
            Assert.That(model.transform.parent, Is.SameAs(player.transform));
            Assert.That(model.Bundle, Is.EqualTo(CharacterModel.BundleId(Player.ProfileBundle())), "the profile's bundle");
            Assert.That(model.Animator, Is.Not.Null, "the GLB's Animator");
            // one renderer draws what the model wears, skinned to the rig
            Assert.That(model.GetComponentsInChildren<SkinnedMeshRenderer>(true), Has.Length.EqualTo(1), "one skinned mesh");
            SkinnedMeshRenderer body = model.BodyRenderer;
            Assert.That(model.Renderers, Has.Count.EqualTo(1));
            Assert.That(model.Renderers[0], Is.SameAs(body));
            Assert.That(body.gameObject.layer, Is.EqualTo(Layers.Actors), "LAYER_ACTORS");
            Assert.That(body.enabled, Is.True);
            Assert.That(body.bones, Has.Length.GreaterThan(40), "the rig's bones");
            Shader surface = MapMaterials.LoadShader(CharacterModel.SurfaceShader);
            foreach (Material m in body.sharedMaterials)
                Assert.That(m.shader, Is.SameAs(surface), m.name + ": the character's shader (_fix_materials)");
            Assert.That(model.Shows("Body_Feet"), Is.False, "every outfit's footwear encloses the feet");
            if (model.BodyKey.Length == 0)
            {
                Assert.That(model.Shows("Body_Head") && model.Shows("Eyes") && model.Shows("Eyelashes"), Is.True,
                    "the head and the face (base_meshes always_on)");
                Assert.That(model.Worn, Has.Count.InRange(8, 22), "the body, the face, the hair and the outfit's pieces");
            }
            else
                Assert.That(model.Worn, Is.EqualTo(new[] { CharacterModel.BodyPrefix + model.BodyKey }), "a body of its own");
            if (model.Bundle == "default")
            {
                Assert.That(model.Shows("Outfit_default_Top") && model.Shows("Outfit_default_Shorts"), Is.True, "ROOKIE");
                Assert.That(model.Shows("Hair_Default") && model.Shows("Body_LegsLower"), Is.True, "ROOKIE");
                Assert.That(model.Shows("Outfit_desert_Cap"), Is.False, "another bundle's piece");
                Assert.That(model.Worn, Has.Count.EqualTo(14), "ROOKIE: 7 body parts, 3 of the face, the hair, 3 pieces");
            }
            Assert.That(Camera.main.cullingMask & (1 << Layers.Actors), Is.Not.Zero, "the camera draws the actors");
            for (int i = 0; i < 5 && !model.Animating; i++)
                yield return null;
            Assert.That(model.Animating, Is.True, "the graph plays from the model's first frame");
            yield return null;
            Assert.That(Vector3.Distance(player.Body.position, player.transform.position), Is.LessThan(1e-3f),
                "standing still, the model's origin at the feet");
            Assert.That(model.Visible, Is.True, "seen from behind the shoulder");
        }

        [UnityTest]
        public IEnumerator StandingThePoseIsTheIdlesAtTheTreesTime()
        {
            player.ResetForRound(HallMiddle, D(Run(Golden, "run")["yaw"]));
            player.Model.EmptyHands();          // (empty_hands: the fists out, as before a pick round's pick)
            for (int i = 0; i < 40; i++)
                yield return null;
            CharacterModel model = player.Model;
            T tree = model.Locomotion.Tree;
            Assert.That(tree.ClipWeight(T.Idle), Is.EqualTo(1f).Within(1e-4f), "the idle has the whole base");
            Assert.That(tree.LayerWeight(T.LayerFists), Is.EqualTo(1f), "no gun in the hands: the fists are out");
            Assert.That(tree.ClipWeight(T.FistsRest), Is.EqualTo(1f).Within(1e-4f), "at rest: fists_idle");
            double idle = tree.ClipTime(T.Idle);
            double fists = PlayedTime(tree, T.FistsRest);
            // (the times above are this frame's: the Animator posed the bones with them after the Updates)
            yield return null;
            Assert.That(tree.ClipTime(T.Idle), Is.EqualTo(GMath.Fposmod(idle + Time.deltaTime, tree.ClipLength(T.Idle)))
                .Within(1e-5), "the idle runs on, a frame's time");
            AssertPose(model, "fists_idle", fists, ArmBones);
            // (the drawn legs stand a little wider than the clip's: CharacterModel.Weight.cs, WeightTests; here the clip's pose)
            model.EvaluateGraph();
            AssertPose(model, "idle", tree.ClipTime(T.Idle), BaseBones);
            CharacterWeight w = model.Locomotion.Weight;
            Assert.That(Math.Abs(w.LeanForward) + Math.Abs(w.LeanRight) + Math.Abs(w.TiltForward) + Math.Abs(w.TiltRight),
                Is.EqualTo(0.0).Within(1e-6), "no lean standing");
        }

        // the AK47: it makes nobody faster or slower, as Godot's recorded runs, which are without a gun
        void AGunOfNoWeight()
        {
            player.SetLoadout("ak");
            Assert.That(Core.Rules.Combat.Weapons.Def("ak").Move, Is.EqualTo(1.0));
        }

        [UnityTest]
        public IEnumerator AFullRunPlaysTheRunWithTheLegsStriding()
        {
            AGunOfNoWeight();
            player.ResetForRound(HallMiddle, D(Run(Golden, "run")["yaw"]));
            for (int i = 0; i < Settle; i++)
                yield return null;
            player.MoveDir = new Vector2(0f, 1f);
            for (int i = 0; i < 36; i++)
                yield return null;
            CharacterModel model = player.Model;
            T tree = model.Locomotion.Tree;
            Assert.That(model.Locomotion.Speed, Is.EqualTo(FighterMotion.RUN_SPEED).Within(0.05), "running at RUN_SPEED");
            Assert.That(tree.ClipWeight(T.RunFwd), Is.GreaterThan(0.99f), "runx_fwd has the base");
            Assert.That(tree.LocoScale, Is.EqualTo(FighterMotion.RUN_SPEED / CharacterGait.RUNX_AUTHORED).Within(0.01),
                "the cycle at the run's pace (4.6 / 5 m/s)");
            // (the pose of the clips now, before the weight on it: he leans into the run)
            double run = tree.ClipTime(T.RunFwd);
            model.EvaluateGraph();
            AssertPose(model, "runx_fwd", run, new[] { "pelvis", "thigh_l", "calf_l", "thigh_r", "calf_r", "spine_01" }, 1.5f);
            // a whole stride (runx_fwd's 0.6 s at 0.92): the feet pass each other along the way the model faces
            float most = float.MinValue, least = float.MaxValue;
            Transform footL = model.Bone("foot_l"), footR = model.Bone("foot_r");
            for (int i = 0; i < 40; i++)
            {
                yield return null;
                float d = Vector3.Dot(footL.position - footR.position, model.transform.forward);
                most = Math.Max(most, d);
                least = Math.Min(least, d);
            }
            Assert.That(most, Is.GreaterThan(0.2f), "the left foot ahead");
            Assert.That(least, Is.LessThan(-0.2f), "the right foot ahead");
            CharacterWeight w = model.Locomotion.Weight;
            Assert.That(w.LeanForward, Is.InRange(CharacterWeight.RUN_LEAN * CharacterWeight.AIM_LEAN - 0.01, CharacterWeight.RUN_LEAN + 0.01),
                "forward from the hips (less while the gun is up)");
            Assert.That(Math.Abs(w.LeanRight) + Math.Abs(w.TiltRight), Is.EqualTo(0.0).Within(2e-3), "no lean to a side running straight");
            player.MoveDir = Vector2.zero;
        }

        [UnityTest]
        public IEnumerator ALightPushWalksOnABlendOfTheIdleAndTheRun()
        {
            AGunOfNoWeight();
            player.ResetForRound(HallMiddle, D(Run(Golden, "run")["yaw"]));
            for (int i = 0; i < Settle; i++)
                yield return null;
            player.MoveDir = new Vector2(0f, 0.4f);         // make_motion.gd's walk: WALK_SPEED x 0.4 / 0.45
            for (int i = 0; i < 60; i++)
                yield return null;
            player.MoveDir = Vector2.zero;
            CharacterModel model = player.Model;
            T tree = model.Locomotion.Tree;
            double speed = FighterMotion.WALK_SPEED * 0.4 / 0.45;
            Assert.That(model.Locomotion.Speed, Is.EqualTo(speed).Within(0.05), "walking");
            float run = (float)(speed / (FighterMotion.RUN_SPEED * CharacterGait.FULL_BLEND));
            Assert.That(tree.ClipWeight(T.RunFwd), Is.EqualTo(run).Within(0.02f), "the run's share: the gait weight");
            Assert.That(tree.ClipWeight(T.Idle), Is.EqualTo(1f - run).Within(0.02f), "the idle's share");
            Assert.That(tree.LocoScale, Is.EqualTo(2.76 / 5.0).Within(0.01), "the cycles at the full-weight speed's pace");
            double idle = tree.ClipTime(T.Idle), runTime = tree.ClipTime(T.RunFwd);
            yield return null;
            Assert.That(tree.ClipTime(T.Idle), Is.Not.EqualTo(idle), "the idle runs");
            Assert.That(tree.ClipTime(T.RunFwd), Is.Not.EqualTo(runTime), "the run runs");
        }

        // The time the graph plays a clip at (CharacterModel.Animate: a clip that plays once holds just short of its end).
        static double PlayedTime(T tree, int clip)
        {
            double t = tree.ClipTime(clip);
            return tree.Loops(clip) ? t : Math.Min(t, Math.Max(0.0, tree.ClipLength(clip) - 1e-4));
        }

        // The model's bones posed as `clip` poses a fresh copy of the GLB at `time`, within `degrees`.
        void AssertPose(CharacterModel model, string clip, double time, string[] boneNames, float degrees = Degrees)
        {
            AnimationClip c = CharacterModel.Clip(clip);
            Assert.That(c, Is.Not.Null, clip + " in the character's GLBs");
            if (reference == null)
            {
                reference = Object.Instantiate(Resources.Load<GameObject>(CharacterModel.GlbPath));
                reference.name = "ArenaCharacterSceneTests reference";
                reference.transform.position = new Vector3(0f, -100f, 0f);
            }
            c.SampleAnimation(reference, (float)time);
            foreach (string bone in boneNames)
            {
                Transform want = Find(reference.transform, bone);
                Transform got = model.Bone(bone);
                Assert.That(want, Is.Not.Null, bone + " in the GLB");
                Assert.That(got, Is.Not.Null, bone + " in the model");
                Assert.That(Quaternion.Angle(got.localRotation, want.localRotation), Is.LessThan(degrees),
                    clip + " at " + GStr.Num(time, 3) + " s: " + bone + "'s rotation (degrees off)");
                Assert.That(Vector3.Distance(got.localPosition, want.localPosition), Is.LessThan(0.002f),
                    clip + " at " + GStr.Num(time, 3) + " s: " + bone + "'s position (m off)");
            }
        }

        static Transform Find(Transform t, string name)
        {
            if (string.Equals(t.name, name, StringComparison.Ordinal))
                return t;
            for (int i = 0; i < t.childCount; i++)
            {
                Transform found = Find(t.GetChild(i), name);
                if (found != null)
                    return found;
            }
            return null;
        }
    }
}
