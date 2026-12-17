using System;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Motion;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    /// <summary>
    /// The body rules on the arena's fighters (fighter.gd at integ/fix-godot 09a26717, lane sp-body): the player and the
    /// bot take bodies in the motion world (setup_fighter: LAYER_BODY, bodies_on), so the player never walks into or
    /// through the dummy; a stance needs room (a low roof refuses the buttons, and a jump from prone says so once:
    /// stance_refused); a nudge for room moves the body at once and the drawn body eases over from where it was
    /// (_ease_off: no pop); a lying player fires only once its body has turned over to within PRONE_FIRE_CONE of the aim
    /// (player.gd _try_fire, prone_faces_aim), and a lying bot is drawn the way it lies (body_turn). The rules' numbers
    /// are dotnet's (FighterBodiesTests); these check the fighters run them.
    /// </summary>
    public class FighterBodyWiringTests
    {
        GameObject parent;
        Camera camera;
        GreyboxMap map;
        Arena arena;

        [SetUp]
        public void MakeTheScene()
        {
            parent = new GameObject("FighterBodyWiringTests");
            camera = new GameObject("FighterBodyWiringTests camera", typeof(Camera)).GetComponent<Camera>();
            map = new GreyboxMap();
            arena = Arena.Create(parent.transform, map, GreyboxMap.NewMotionWorld(), camera);
            arena.OnWeaponPicked(Core.Rules.Combat.Weapons.DEFAULT_PICK);
        }

        [TearDown]
        public void RemoveTheScene()
        {
            foreach (var r in parent.GetComponentsInChildren<Renderer>())
                Object.DestroyImmediate(r.sharedMaterial);
            Object.DestroyImmediate(parent);
            Object.DestroyImmediate(camera.gameObject);
        }

        static void Settle(Player p, Bot b = null)
        {
            for (int t = 0; t < 10; t++)
            {
                p.Tick();
                b?.Tick();
            }
        }

        static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        static Vector3 Ahead(double yaw) => GodotSpace.ToUnity(new GVec3((float)-Math.Sin(yaw), 0f, (float)-Math.Cos(yaw)));

        [Test]
        public void TheArenasFightersTakeBodiesInTheMotionWorld()
        {
            FighterMotionState p = arena.Player.Motion, b = arena.Bot.Motion;
            Assert.That(p.BodiesOn, Is.True, "bodies_on");
            Assert.That(b.BodiesOn, Is.True);
            Assert.That(p.BodyId, Is.Not.EqualTo(0), "a body among the world's");
            Assert.That(b.BodyId, Is.Not.EqualTo(0));
            Assert.That(b.BodyId, Is.Not.EqualTo(p.BodyId));
            Assert.That(b.BodyFacesLie, Is.True, "a bot's tick turns its drawn body (not is_player)");
            Assert.That(p.BodyFacesLie, Is.False, "the player's turns in its frames");
        }

        [Test]
        public void ThePlayerWalkingIntoTheDummyStopsAtItsSide()
        {
            Player p = arena.Player;
            Bot b = arena.Bot;
            b.Frozen = true;
            b.Place(map.SpawnA + Vector3.right * 2f);   // 2 m ahead of spawn A, in the alcove's mouth
            Settle(p, b);
            float reach = (float)(2.0 * FighterMotion.StanceRadius(Stance.Stand));
            p.MoveDir = new Vector2(0f, 1f);            // forward: +X, at the dummy
            for (int t = 0; t < 90; t++)
            {
                p.Tick();
                b.Tick();
                Assert.That(Flat(p.transform.position, b.transform.position), Is.GreaterThanOrEqualTo(reach - 0.003f),
                    "tick " + t + ": never inside the dummy");
            }
            Assert.That(p.transform.position.x, Is.LessThan(b.transform.position.x), "never through it");
            Assert.That(Flat(p.transform.position, b.transform.position), Is.LessThan(reach + 0.05f), "walked up to its side");
        }

        [Test]
        public void UnderALowRoofTheButtonsAreRefusedAndAJumpSaysNoRoomOnce()
        {
            Player p = arena.Player;
            Settle(p);
            Assert.That(p.ToggleProne(), Is.True, "room to lie down at spawn A");
            for (int t = 0; t < 40; t++)
                p.Tick();
            GVec3 at = p.Motion.Position;
            int roof = arena.World.AddBox(new GVec3(at.x, 1.1f, at.z), new GVec3(1.5f, 0.1f, 1.5f), 0f);   // its underside 1 m up
            int told = 0;
            p.StanceRefused += _ => told++;
            Assert.That(p.ToggleProne(), Is.False, "no head room to stand (player.gd toggle_prone: the HUD says NO ROOM)");
            Assert.That(p.ToggleCrouch(), Is.False, "nor to crouch");
            Assert.That(told, Is.Zero, "a button's refusal is the toggle's answer, not stance_refused");
            p.DoJump();
            p.Tick();
            Assert.That(p.Stance, Is.EqualTo((int)Stance.Prone), "still lying");
            Assert.That(told, Is.EqualTo(1), "the jump's stand-up refused: stance_refused");
            p.Tick();
            Assert.That(told, Is.EqualTo(1), "that tick only");
            arena.World.RemoveBox(roof);
            Assert.That(p.ToggleProne(), Is.True, "the roof gone: up again");
            Assert.That(p.Stance, Is.EqualTo((int)Stance.Stand));
        }

        [Test]
        public void ANudgeForRoomMovesTheBodyAtOnceAndTheDrawnBodyEasesOver()
        {
            Player p = arena.Player;
            Settle(p);
            GVec3 feet = p.Motion.Position;
            // a wall's face 0.6 m ahead (+X): standing there is fine, but the lying body's head pad (0.37 + 0.28 m ahead)
            // would be 0.05 m in it
            arena.World.AddBox(new GVec3(feet.x + 1.1f, 1.5f, feet.z), new GVec3(0.5f, 1.5f, 2f), 0f);
            Vector3 drawnBefore = p.DrawnPosition(1f);
            Assert.That(p.ToggleProne(), Is.True);
            GVec3 moved = p.Motion.Position - feet;
            double by = Math.Sqrt(moved.x * moved.x + moved.z * moved.z);
            Assert.That(by, Is.GreaterThan(0.01), "nudged back off the wall");
            Assert.That(by, Is.LessThanOrEqualTo(FighterBodies.NUDGE_MAX + 1e-6), "at most NUDGE_MAX");
            Golden.Near(p.transform.localPosition, GodotSpace.ToUnity(p.Motion.Position), 0f, "the node goes with the body at once");
            Golden.Near(p.DrawnPosition(1f), drawnBefore, 1e-5f, "drawn where it was (_ease_off): no pop");
            p.Draw(1f, 1f);                                   // a frame longer than EASE_S
            Assert.That(p.Motion.EaseOff.x == 0f && p.Motion.EaseOff.y == 0f && p.Motion.EaseOff.z == 0f, Is.True, "eased out");
            Golden.Near(p.DrawnPosition(1f), p.transform.position, 1e-5f, "drawn where the body is");
        }

        [Test]
        public void ALyingPlayerFiresOnlyOnceItsBodyHasTurnedOverToTheAim()
        {
            Player p = arena.Player;
            Settle(p);
            p.HoldFire = false;
            p.AssistOn = false;
            Assert.That(p.ToggleProne(), Is.True);
            for (int t = 0; t < 60; t++)
                p.Tick();                                     // the stance's lock runs out
            p.AimYaw = GMath.Wrapf(p.AimYaw + Math.PI, -Math.PI, Math.PI);    // the aim turned round; the body lies as it was
            Assert.That(p.ProneFacesAim(), Is.False);
            int ammo = p.Ammo;
            p.SetFiring(true);
            int ticks = 0;
            while (p.Ammo == ammo && ticks < 90)
            {
                p.Tick();
                ticks++;
            }
            Assert.That(ticks, Is.GreaterThan(30), "no shot while the lying body faces away: it turns over first (PRONE_TURN_RATE)");
            Assert.That(p.Ammo, Is.LessThan(ammo), "the shot goes once the body is within PRONE_FIRE_CONE of the aim");
            Assert.That(Math.Abs(GMath.Wrapf(p.Motion.ProneYaw - p.AimYaw, -Math.PI, Math.PI)),
                Is.LessThanOrEqualTo(FighterBodies.PRONE_FIRE_CONE + 1e-9));
            Assert.That(Math.Abs(p.ProneTwist()), Is.LessThanOrEqualTo(FighterBodies.PRONE_FIRE_CONE), "the chest turns as far as the cone");
        }

        [Test]
        public void ALyingBotIsDrawnTheWayItLies()
        {
            Bot b = arena.Bot;
            b.Frozen = true;
            b.Place(map.SpawnA + Vector3.right * 6f);
            for (int t = 0; t < 10; t++)
                b.Tick();
            Assert.That(b.TakeStance(Stance.Prone), Is.True);
            b.AimYaw = b.AimYaw + 1.0;                        // its aim turns; the lying body follows at PRONE_TURN_RATE
            b.Tick();
            double turn = GMath.Wrapf(b.Motion.ProneYaw - b.AimYaw, -Math.PI, Math.PI);
            Assert.That(b.Motion.BodyTurn, Is.EqualTo(turn), "body_turn: the way it lies, off its aim");
            Assert.That(Math.Abs(turn), Is.GreaterThan(0.5), "it turns over at its own pace");
            Golden.Near(b.Body.forward, Ahead(b.Motion.ProneYaw), 1e-4f, "the drawn body faces the way it lies");
        }
    }
}
