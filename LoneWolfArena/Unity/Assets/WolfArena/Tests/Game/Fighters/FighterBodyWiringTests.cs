using System;
using System.Linq;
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
        public void ADeadBotLiesWhereItFellAndThePlayerWalksOverIt()
        {
            // fighter.gd die(): off LAYER_BODY, its collision_mask the map alone: the bot's tick still steps the dead body
            // every physics tick, and the player walking into it never shoves it, it walks on over where it lies
            Player p = arena.Player;
            Bot b = arena.Bot;
            b.Frozen = true;
            b.Place(map.SpawnA + Vector3.right * 2f);   // 2 m ahead of spawn A, in the alcove's mouth
            Settle(p, b);
            float reach = (float)(2.0 * FighterMotion.StanceRadius(Stance.Stand));
            p.MoveDir = new Vector2(0f, 1f);            // forward: +X, at the bot
            for (int t = 0; t < 60; t++)
            {
                p.Tick();
                b.Tick();
            }
            Assert.That(Flat(p.transform.position, b.transform.position), Is.LessThan(reach + 0.05f), "held at its side");
            b.Die(null);
            Assert.That(b.IsAlive, Is.False);
            p.Frozen = false;                           // (the round's end froze the player: it walks on here)
            p.MoveDir = new Vector2(0f, 1f);
            Vector3 fell = b.transform.position;
            for (int t = 0; t < 60; t++)
            {
                p.Tick();
                b.Tick();
                Assert.That(b.transform.position, Is.EqualTo(fell), "tick " + t + ": the body lies where it fell");
            }
            Assert.That(p.transform.position.x, Is.GreaterThan(fell.x + 0.3f), "the player walked on over where it lies");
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

        // tests/collide_check.gd _lie_down: the walls gone, the player standing at `at` (Godot space) facing `yaw`, then
        // lying down there (the stance's lock run out); true when it lies
        bool LieDown(Player p, GVec3 at, double yaw)
        {
            foreach (ShieldWall w in ShieldWall.InPlay.ToArray())
                Object.DestroyImmediate(w.gameObject);
            if (p.Stance == (int)Stance.Prone)
                p.ToggleProne();
            p.Place(GodotSpace.ToUnity(at));
            p.AimYaw = yaw;
            p.AimPitch = 0.0;
            for (int t = 0; t < 10; t++)
                p.Tick();
            bool down = p.ToggleProne();
            for (int t = 0; t < 40; t++)
                p.Tick();
            return down && p.Stance == (int)Stance.Prone;
        }

        static GVec3 Along(double yaw) => new GVec3((float)-Math.Sin(yaw), 0f, (float)-Math.Cos(yaw));

        [TestCase(-0.9, 1.0)]
        [TestCase(-0.6, 1.0)]
        [TestCase(-0.3, 1.0)]
        [TestCase(-0.9, 0.75)]
        [TestCase(-0.6, 0.75)]
        [TestCase(-0.3, 0.75)]
        public void AQuickWallNeverLandsOnTheThrowersOwnLyingLegs(double pitch, double back)
        {
            // tests/collide_check.gd "wall" (fighter.gd shield_spot, 96693997): lying along yaw 0, the aim swung back over
            // the legs (the lying body turns at PRONE_TURN_RATE, slower than the aim), looking down: QUICK WALL stands past
            // the legs, along the aim, and the player is never in it nor moved by it
            Player p = arena.Player;
            p.HoldFire = false;
            arena.Bot.Place(GodotSpace.ToUnity(new GVec3(15f, 0f, 10f)));    // the dummy out of the way
            Assert.That(LieDown(p, new GVec3(0f, 0f, 5f), 0.0), Is.True, "lying in the open hall");
            p.SetShields(3);
            double aim = Math.PI * back;
            GVec3 before = p.Motion.Position;
            p.AimYaw = aim;
            p.AimPitch = pitch;
            double least = FighterBodies.WallLeast(arena.World, p.Motion, Along(aim));
            if (back == 1.0)
                Assert.That(least, Is.GreaterThan(p.WallDistance()), "straight back, looking down: it would land on the legs");
            int walls = ShieldWall.InPlay.Count;
            Assert.That(p.QuickWall(), Is.True);
            Assert.That(ShieldWall.InPlay.Count, Is.EqualTo(walls + 1));
            ShieldWall wall = ShieldWall.InPlay[ShieldWall.InPlay.Count - 1];
            for (int t = 0; t < 30; t++)
                p.Tick();
            GVec3 put = GodotSpace.ToGodot(wall.transform.position) - before;
            double outAlong = put.x * Along(aim).x + put.z * Along(aim).z;
            Assert.That(outAlong, Is.EqualTo(Math.Max(p.WallDistance(), least)).Within(1e-4),
                "along the aim, wall_distance() out or past the legs' pad (the open hall: nothing in the way)");
            Assert.That(outAlong, Is.GreaterThan(0.9));
            GVec3 moved = p.Motion.Position - before;
            Assert.That(Math.Sqrt(moved.x * moved.x + moved.z * moved.z), Is.LessThan(0.002), "the player never moved by it");
            Assert.That(p.Shields, Is.EqualTo(2));
        }

        [Test]
        public void WithTheLyingLegsToAWallThereIsNoRoomForAQuickWall()
        {
            // tests/collide_check.gd "wall": the hall's north wall (its face at z -14.92) 1.3 m behind the feet: the legs
            // reach 1.21 m, no room past them: no wall, none spent, nothing moved
            Player p = arena.Player;
            p.HoldFire = false;
            arena.Bot.Place(GodotSpace.ToUnity(new GVec3(15f, 0f, 10f)));
            Assert.That(LieDown(p, new GVec3(-3f, 0f, -14.92f + 1.3f), Math.PI), Is.True, "lying, the legs to the wall");
            p.SetShields(3);
            GVec3 start = p.Motion.Position;
            p.AimYaw = 0.0;                                   // back at the wall, over the legs
            p.AimPitch = -0.6;
            int walls = ShieldWall.InPlay.Count;
            Assert.That(p.ShieldSpot(p.AimForward(), (float)p.WallDistance(), out _, out _), Is.False, "no ghost either");
            int refused = 0;
            p.WallRefused += () => refused++;
            Assert.That(p.QuickWall(), Is.False);
            Assert.That(refused, Is.EqualTo(1), "the HUD is told");
            Assert.That(ShieldWall.InPlay.Count, Is.EqualTo(walls), "no wall");
            Assert.That(p.Shields, Is.EqualTo(3), "none spent");
            for (int t = 0; t < 10; t++)
                p.Tick();
            GVec3 went = p.Motion.Position - start;
            Assert.That(Math.Sqrt(went.x * went.x + went.z * went.z), Is.LessThan(0.002), "nothing moved");
        }

        [Test]
        public void AQuickWallStopsInFrontOfAFighterAndIsNeverPutInsideOne()
        {
            // fighter.gd shield_spot (214088be): never inside a fighter of any team: nearer, in front of one in the way;
            // none when one is so close that the wall would stand in their body (the charge kept)
            Player p = arena.Player;
            Bot b = arena.Bot;
            p.HoldFire = false;
            b.Frozen = true;
            p.Place(GodotSpace.ToUnity(new GVec3(0f, 0f, 5f)));
            p.AimYaw = 0.0;                                   // facing -Z
            p.AimPitch = 0.0;                                 // wall_distance 2.2 m
            b.Place(GodotSpace.ToUnity(new GVec3(0f, 0f, 3.2f)));      // the dummy standing 1.8 m ahead
            Settle(p, b);
            p.SetShields(3);
            Assert.That(p.ShieldSpot(p.AimForward(), (float)p.WallDistance(), out Vector3 spot, out _), Is.True);
            double reach = (ShieldWallBoxes.THICK + 0.06) * 0.5 + FighterMotion.STAND_RADIUS + 0.05;
            double gap = p.Motion.Position.z - b.Motion.Position.z;
            Assert.That(GodotSpace.ToGodot(spot).z, Is.EqualTo(p.Motion.Position.z - (gap - reach)).Within(1e-3),
                "its middle in front of the dummy's body, not 2.2 m out in it");
            Assert.That(p.QuickWall(), Is.True);
            Assert.That(p.Shields, Is.EqualTo(2));
            for (int t = 0; t < 10; t++)
            {
                p.Tick();
                b.Tick();
            }
            Assert.That(Math.Abs(b.Motion.Position.z - 3.2f), Is.LessThan(0.002), "the dummy never shoved by it");
            foreach (ShieldWall w in ShieldWall.InPlay.ToArray())
                Object.DestroyImmediate(w.gameObject);
            b.Place(GodotSpace.ToUnity(new GVec3(0f, 0f, 3.8f)));      // 1.2 m ahead: no room for a wall
            Settle(p, b);
            Assert.That(p.QuickWall(), Is.False, "no wall");
            Assert.That(p.Shields, Is.EqualTo(2), "none spent");
        }

        [Test]
        public void ALyingBotShootsOnlyWithItsLyingBodyWithinTheConeOfItsAim()
        {
            // fighter.gd perform_shot (8246fdb1, the player's and the bots'): a bot's burst (Bot.Fight) goes through it
            Bot b = arena.Bot;
            b.Frozen = true;
            b.HoldFire = false;
            b.SetLoadout(Core.Rules.Combat.Weapons.DEFAULT_PICK);
            b.Place(map.SpawnA + Vector3.right * 6f);
            for (int t = 0; t < 10; t++)
                b.Tick();
            Assert.That(b.TakeStance(Stance.Prone), Is.True);
            for (int t = 0; t < 60; t++)
                b.Tick();                                     // the stance's lock runs out; it lies along its aim
            double lie = b.Motion.ProneYaw;
            b.AimYaw = GMath.Wrapf(lie + 1.5, -Math.PI, Math.PI);   // the aim swung 1.5 rad off; the lying body not yet
            Assert.That(b.ProneFacesAim(), Is.False);
            var w = b.Weapon();
            w.Cooldown = 0.0;
            int ammo = w.Ammo;
            Assert.That(b.PerformShot(b.EyePosition(), b.AimForward()), Is.False, "no shot 1.5 rad off the lying body");
            Assert.That(w.Ammo, Is.EqualTo(ammo), "no round gone");
            b.AimYaw = GMath.Wrapf(lie + FighterBodies.PRONE_FIRE_CONE - 0.05, -Math.PI, Math.PI);
            Assert.That(b.ProneFacesAim(), Is.True);
            Assert.That(b.PerformShot(b.EyePosition(), b.AimForward()), Is.True, "within PRONE_FIRE_CONE: the shot goes");
            Assert.That(w.Ammo, Is.EqualTo(ammo - 1));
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
