// Chars lane, PlayMode: the TRAINING GROUND's fighters as character_model.gd draws them through its states, in the
// engine's own frame loop: the gun in both hands along the aim (the hold IK's knuckles and palm on their marks), the
// chest bent with the aim's pitch (bone_position reading the pose from before the modifiers), the reload and the heal
// (the gun follows the hand, the medkit in the left), the swap (the new gun at the clip's lowest point, the old one on
// the back), the fists, the death and the revive, the victory and the lobby (the clips outside the tree), the bot drawn
// as the character in a bot's outfit, and no allocation per frame.
using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Game;
using WolfArena.Game.World;
using WolfArena.Core.Rules.Motion;
using static WolfArena.App.Tests.ArenaGolden;
using Object = UnityEngine.Object;
using C = WolfArena.Core.Rules.Character.CharacterClips;
using FighterMotion = WolfArena.Core.Rules.Motion.FighterMotion;
using MotionStance = WolfArena.Core.Rules.Motion.Stance;
using T = WolfArena.Core.Rules.Character.CharacterAnimTree;

namespace WolfArena.App.Tests
{
    public class ArenaCharacterStatesTests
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

        // Long enough that the prep never ends during a test (the wall-clock waits below run many frames of captured time):
        // the fight's start would give both fighters the round's gun (arena.gd _start_fight: the pick, set_loadout) over
        // a swap under test.
        const double HOLD_THE_PREP = 1e6;

        // No HUD (ArenaEntry.NewHud null): these tests drive the model themselves, and the HUD's weapon pick would land
        // the round's gun when its timer runs out.
        [UnitySetUp]
        public IEnumerator LoadTheArenaScene()
        {
            ArenaEntry.NewHud = null;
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
            entry.Arena.PrepLeft = HOLD_THE_PREP;
            Time.captureDeltaTime = Time.fixedDeltaTime;
            model = player.Model;
            Assert.That(model, Is.Not.Null, "the character model");
            player.ResetForRound(HallMiddle, D(Run(Load("motion_vectors.json"), "run")["yaw"]));
        }

        [TearDown]
        public void FreeTheClock()
        {
            Time.captureDeltaTime = 0f;
            ArenaEntry.NewHud = ArenaEntry.MatchHud;
        }

        static IEnumerator Frames(int n)
        {
            for (int i = 0; i < n; i++)
                yield return null;
        }

        // The swap's equip time runs on the wall clock (Time.get_ticks_msec), not on the captured frame time.
        static IEnumerator WallSeconds(float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < until)
                yield return null;
        }

        [UnityTest]
        public IEnumerator TheGunSitsInBothHandsAlongTheAim()
        {
            Assert.That(model.WeaponId, Is.EqualTo(CharacterModel.GunModel(Player.GunPick())), "set_loadout(pick)");
            Assert.That(model.BackModel, Is.EqualTo(model.WeaponId), "back_model: the round's gun");
            Transform gun = model.Weapon;
            Assert.That(gun, Is.Not.Null);
            Assert.That(gun.name, Is.EqualTo("Weapon"));
            Shader map = MapMaterials.LoadShader(MapMaterials.MapShader);
            foreach (Renderer r in gun.GetComponentsInChildren<Renderer>(true))
            {
                Assert.That(r.gameObject.layer, Is.EqualTo(Layers.Actors), r.name);
                Assert.That(r.shadowCastingMode, Is.EqualTo(ShadowCastingMode.On), r.name + " casts a shadow");
                Assert.That(r.sharedMaterial.shader, Is.SameAs(map), r.name + ": the map's shader");
            }
            Assert.That(model.SupportLocal.HasValue, Is.True, "the gun model's LeftHand marker");
            player.AimPitch = 0.3;
            model.RaiseGun();
            yield return Frames(30);
            Assert.That(model.WeaponShown && gun.gameObject.activeInHierarchy, Is.True);
            Assert.That(model.Locomotion.HoldWeight, Is.EqualTo(1.0), "both hands on it (8/s)");
            Assert.That(model.ArmsUp(), Is.True);
            Vector3 aim = CharacterModel.AimForward(player.AimYaw, 0.3);
            Assert.That(Vector3.Angle(gun.forward, aim), Is.LessThan(0.5f), "the gun along the aim");
            Assert.That(model.HoldErrorRight, Is.LessThan(0.01f), "the firing hand's knuckles on the grip");
            Assert.That(model.HoldErrorLeft, Is.LessThan(0.01f), "the support palm on the LeftHand marker");
            Assert.That(Vector3.Distance(model.Bone("hand_r").position, gun.position), Is.LessThan(0.12f), "the grip in the right hand");
            Assert.That(Vector3.Distance(model.Bone("hand_l").position, gun.TransformPoint(model.SupportLocal.Value)),
                Is.LessThan(0.12f), "the left hand at the handguard");
            Vector3 muzzle = model.MuzzlePosition();
            Assert.That(Vector3.Distance(muzzle, gun.TransformPoint(model.MuzzleLocal)), Is.LessThan(1e-4f), "arms up: the gun's muzzle");
            Assert.That(Vector3.Dot(muzzle - model.BonePosition("spine3"), model.transform.forward), Is.GreaterThan(0.3f),
                "in front of the chest");
            Assert.That(model.HolsterShown, Is.False, "the round's gun is in the hands, not on the back");
        }

        [UnityTest]
        public IEnumerator AimingUpBendsTheChestOverTheClipsPose()
        {
            player.AimPitch = 0.8;
            model.RaiseGun();
            yield return Frames(20);
            Assert.That(model.AimPitch, Is.EqualTo(0.8).Within(1e-6), "set_aim each tick");
            Vector3 live = model.Bone("head").position;
            Vector3 clip = model.BonePosition("head");
            Assert.That(Vector3.Distance(live, clip), Is.GreaterThan(0.03f), "the modifier bends the chest");
            Assert.That(Vector3.Dot(live - clip, model.transform.forward), Is.LessThan(-0.01f), "looking up: the head goes back");
            Assert.That(model.HeadUp().y, Is.GreaterThan(0.8f), "the clip's head, upright");
            player.AimPitch = -0.8;
            yield return Frames(10);
            live = model.Bone("head").position;
            clip = model.BonePosition("head");
            Assert.That(Vector3.Dot(live - clip, model.transform.forward), Is.GreaterThan(0.01f), "looking down: the head comes forward");
            model.SetAim(2f, Vector3.forward);
            Assert.That(model.AimPitch, Is.EqualTo(1.1).Within(1e-6), "clamped");
            player.AimPitch = 0.0;
        }

        [UnityTest]
        public IEnumerator AReloadAndAHealMoveTheGunWithTheHandAndShowTheKit()
        {
            T tree = model.Locomotion.Tree;
            model.RaiseGun();
            yield return Frames(10);
            model.PlayReload(2f);
            yield return Frames(24);
            Assert.That(tree.ShotActive(T.ShotReload), Is.True, "the reload plays");
            Assert.That(model.Locomotion.Loading.On, Is.True);
            Assert.That(model.Locomotion.Loading.Placed, Is.GreaterThan(0.9), "the gun before him where his hands load it");
            Assert.That(model.Locomotion.HoldWeight, Is.EqualTo(1.0), "his hands have it all the time");
            Assert.That(model.Kit, Is.Null, "built on the first heal");
            model.PlayHeal(true);
            yield return Frames(30);
            Transform kit = model.Kit;
            Assert.That(kit, Is.Not.Null, "medkit.glb in the left hand");
            Assert.That(kit.parent, Is.SameAs(model.Bone("hand_l")), "on the hand bone (BoneAttachment3D)");
            Assert.That(model.KitShown && kit.gameObject.activeInHierarchy, Is.True);
            foreach (Renderer r in kit.GetComponentsInChildren<Renderer>(true))
            {
                Assert.That(r.gameObject.layer, Is.EqualTo(Layers.Actors));
                Assert.That(r.shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off), "no shadow");
            }
            Assert.That(tree.ShotActive(T.ShotReload), Is.False, "the heal ends the reload");
            Assert.That(model.Locomotion.HealAmount, Is.EqualTo(1.0));
            Assert.That(tree.LayerWeight(T.LayerHeal), Is.EqualTo(1f));
            model.PlayHeal(false);
            Assert.That(model.KitShown || kit.gameObject.activeSelf, Is.False, "put away");
        }

        [UnityTest]
        public IEnumerator ASwapShowsTheNewGunOnceTheRoundsGunIsOnTheBack()
        {
            string first = model.WeaponId;
            Assert.That(first, Is.Not.EqualTo("weapon_pistol"), "(a pick other than the pistol: the default AR)");
            model.PlaySwap("weapon_pistol", 0.6f);
            yield return null;
            Assert.That(model.WeaponId, Is.EqualTo(first), "not before the first one is on the back");
            yield return WallSeconds(1.2f);
            Assert.That(model.WeaponId, Is.EqualTo("weapon_pistol"));
            Assert.That(model.Weapon.GetChild(0).name, Does.StartWith("weapon_pistol"));
            Assert.That(model.Holster, Is.Not.Null, "the round's gun on the back");
            Assert.That(model.HolsterShown && model.Holster.gameObject.activeInHierarchy, Is.True);
            Assert.That(Vector3.Dot(model.Holster.position - model.BonePosition("spine3"), model.transform.forward),
                Is.LessThan(-0.1f), "behind the chest");
            foreach (Renderer r in model.Holster.GetComponentsInChildren<Renderer>(true))
                Assert.That(r.shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off), "no shadow from the back");
            model.PlaySwap(first, 0.6f);
            yield return WallSeconds(1.2f);
            Assert.That(model.WeaponId, Is.EqualTo(first));
            Assert.That(model.Holster, Is.Null, "the round's gun back in the hands");
        }

        [UnityTest]
        public IEnumerator EmptyHandsBringTheFistsOut()
        {
            model.EmptyHands();
            Assert.That(model.Weapon, Is.Null);
            Assert.That(model.Holster, Is.Null, "nothing on the back either");
            Assert.That(model.WeaponId, Is.EqualTo(""));
            yield return Frames(30);
            Assert.That(model.Locomotion.Tree.LayerWeight(T.LayerFists), Is.EqualTo(1f));
            Assert.That(model.Locomotion.HoldWeight, Is.EqualTo(0.0));
            Vector3 muzzle = model.MuzzlePosition();
            Assert.That(Vector3.Distance(muzzle, model.BonePosition("hand_r")), Is.LessThan(0.5f), "the fist's reach");
        }

        [UnityTest]
        public IEnumerator AFighterWhoIsOutFallsAndAReviveGivesTheBodyBack()
        {
            yield return Frames(5);
            float feet = player.transform.position.y;
            Assert.That(model.BonePosition("head").y - feet, Is.GreaterThan(1.4f), "standing");
            model.PlayDeath();
            Assert.That(model.Fall, Is.Not.Null, "let go from the pose he had (FallTests); the Godot game's one death clip is not played");
            Assert.That(model.Locomotion.TreeActive, Is.False);
            Assert.That(model.WeaponShown, Is.True, "the gun falls with him");
            yield return null;
            Assert.That(model.BonePosition("head").y - feet, Is.GreaterThan(1.3f), "no jump to a first frame of anything");
            yield return Frames(150);
            Assert.That(model.Fall.Still, Is.True, "he lies");
            Assert.That(model.BonePosition("head").y - feet, Is.LessThan(0.45f), "on the ground");
            Assert.That(model.Weapon.position.y - feet, Is.LessThan(0.25f), "and his gun beside him");
            model.Revive();
            Assert.That(model.Fall, Is.Null);
            Assert.That(model.Playback.Enabled, Is.False);
            Assert.That(model.Locomotion.TreeActive, Is.True);
            yield return Frames(20);
            Assert.That(model.BonePosition("head").y - feet, Is.GreaterThan(1.4f), "on its feet");
            Assert.That(model.WeaponShown, Is.True, "the gun back in the hands");
        }

        [UnityTest]
        public IEnumerator TheVictoryAndTheLobbyTakeTheBodyAndPutTheGunAway()
        {
            model.PlayVictory("victory_pose");
            Assert.That(model.Playback.Current, Is.EqualTo(C.VictoryPose));
            Assert.That(model.Locomotion.ShowWeapon, Is.False);
            Assert.That(model.Locomotion.TreeActive, Is.False);
            yield return Frames(10);
            Assert.That(model.WeaponShown, Is.False);
            Assert.That(model.Playback.Weight(C.VictoryPose), Is.EqualTo(1f));
            model.PlayVictory("nope");
            Assert.That(model.Playback.Current, Is.EqualTo(C.Victory), "an unknown clip: the cheer");
            model.PoseChoice = "";
            model.PlayLobby();
            Assert.That(model.Playback.InLobby, Is.True);
            Assert.That(model.Playback.Current, Is.EqualTo(C.LobbyIdle));
            yield return Frames(30);
            Assert.That(model.Playback.Weight(C.LobbyIdle), Is.EqualTo(1f).Within(1e-5f), "faded in over 0.2 s");
            Assert.That(model.WeaponShown || model.HolsterShown, Is.False);
            model.Revive();
            Assert.That(model.Playback.InLobby, Is.False);
            Assert.That(model.Twist, Is.EqualTo(0.0));
            Assert.That(model.Locomotion.ShowWeapon, Is.True);
            model.RaiseGun();
            yield return Frames(10);
            Assert.That(model.WeaponShown, Is.True);
        }

        /// <summary>
        /// The bot is the character in a bot's outfit; through the prep of a pick round it holds no gun (arena.gd
        /// _start_prep: await_pick, model.empty_hands), and the fight's start gives it the round's gun, the player's too
        /// (_start_fight: the preselected pick, set_loadout).
        /// </summary>
        [UnityTest]
        public IEnumerator TheBotIsTheCharacterInABotsOutfitWithTheRoundsGun()
        {
            Arena arena = entry.Arena;
            Bot bot = arena.Bot;
            CharacterModel botModel = bot.Model;
            Assert.That(botModel, Is.Not.Null);
            Assert.That(bot.Body, Is.SameAs(botModel.transform));
            Assert.That(botModel.transform.parent, Is.SameAs(bot.transform));
            Assert.That(CharacterBundles.BotBundlesFor((int)Player.Setting("graphics", 1.0)), Does.Contain(botModel.Bundle),
                "BundleBody.pick_bot_bundle");
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Prep));
            Assert.That(bot.AwaitingPick, Is.True, "the prep of a pick round: await_pick");
            Assert.That(botModel.WeaponId, Is.EqualTo(""), "no gun until the pick (empty_hands)");
            Assert.That(botModel.Holster, Is.Null, "none on the back either");
            // drawn only, FighterMotion moves it as data: its only colliders are the hit zones the shots ask for
            Assert.That(botModel.GetComponentsInChildren<Collider>(), Is.Empty, "drawn only");
            foreach (Collider zone in bot.GetComponentsInChildren<Collider>())
            {
                Assert.That(zone.isTrigger, Is.True, zone.name + ": a hit zone, not a body");
                Assert.That(zone.gameObject.layer, Is.EqualTo(Layers.Hitbox), zone.name);
            }
            yield return Frames(5);
            Assert.That(botModel.Animating, Is.True);
            Assert.That(Vector3.Distance(botModel.transform.position, bot.transform.position), Is.LessThan(1e-3f), "at its feet");
            arena.PrepLeft = 0.5 * FighterMotion.Dt;
            for (int i = 0; i < 10 && arena.Phase == ArenaPhase.Prep; i++)
                yield return new WaitForFixedUpdate();
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight));
            Assert.That(bot.AwaitingPick, Is.False);
            Assert.That(botModel.WeaponId, Is.EqualTo(CharacterModel.GunModel(Player.GunPick())), "the round's gun");
            Assert.That(model.WeaponId, Is.EqualTo(botModel.WeaponId), "both get the same gun");
        }

        [UnityTest]
        public IEnumerator AFrameOfTheModelAllocatesNothing()
        {
            model.RaiseGun();
            yield return Frames(5);
            model.PlaySwap("weapon_pistol", 0.6f);
            yield return WallSeconds(1f);          // (the swapped gun taken: no equip due in the ticks below)
            Assert.That(model.WeaponId, Is.EqualTo("weapon_pistol"));
            var still = new GVec2(0f, 0f);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 60; i++)
            {
                model.Tick(still, MotionStance.Stand, true, false, false, 1.0 / 60.0);
                model.Animate(1f / 60f);
                model.EvaluateGraph();
                model.UpdateSkeleton();
                model.MuzzlePosition();
                model.BonePosition("head");
            }
            long after = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(after - before, Is.EqualTo(0L), "bytes allocated by 60 ticks and frames of the model");
            // the lobby's frames (play_lobby: _process's gestures, cheers and looks round)
            model.PlayLobby(true);
            yield return Frames(5);
            before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 60; i++)
            {
                model.Animate(1f / 60f);
                model.EvaluateGraph();
                model.UpdateSkeleton();
            }
            after = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(after - before, Is.EqualTo(0L), "bytes allocated by 60 lobby frames of the model");
        }
    }
}
