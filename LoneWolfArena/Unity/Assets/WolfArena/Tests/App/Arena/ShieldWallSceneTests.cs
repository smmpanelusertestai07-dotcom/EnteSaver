using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game;
using static WolfArena.App.Tests.ArenaGolden;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// PlayMode (unity/arena STEP 2a): a shield wall put down in the Arena scene's TRAINING GROUND, in the engine's own
    /// frame loop. It rises over FORM_TIME in its frames (its Update: shield_wall.gd's _process and its tween), the
    /// sight checks' and the camera's rays meet it, and the player walking into it stops at its hollow face; broken
    /// (take_bullet to 0 HP) it goes at the end of that frame (queue_free: Object.Destroy) and its going takes its boxes
    /// out of the movement's world (OnDestroy, which only PlayMode sends), its ice with it, so the player walks on
    /// through where it stood. The touch driver is off: the inputs go in through IPlayerControls.
    /// </summary>
    public class ShieldWallSceneTests
    {
        // The hall's middle (arena space), facing Godot's -Z (Unity's +Z): clear of the walls for the walks here.
        static readonly Vector3 HallMiddle = Vector3.zero;
        const float WallAhead = 3f;

        ArenaEntry entry;

        // No HUD (ArenaEntry.NewHud null): these tests drive the player themselves (the touch driver, or with it off).
        [TearDown]
        public void TheHudBack() => ArenaEntry.NewHud = ArenaEntry.MatchHud;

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
            if (entry.Driver != null)
                entry.Driver.enabled = false;
        }

        [UnityTest]
        public IEnumerator AWallStopsTheWalkUntilItBreaks()
        {
            var arena = entry.Arena;
            var player = arena.Player;
            IPlayerControls controls = player;
            player.ResetForRound(HallMiddle, 0.0);
            for (int i = 0; i < Settle; i++)
                yield return new WaitForFixedUpdate();
            Assert.That(player.Motion.OnFloor, Is.True, "settled on the floor");
            Assert.That(ShieldWall.InPlay, Is.Empty, "no wall yet");

            // put down WallAhead m along the aim, facing along it (deploy_shield: the hollow toward the thrower)
            Vector3 ahead = Vector3.forward;
            var wall = ShieldWall.Place(arena.transform, arena.World, HallMiddle + ahead * WallAhead, ahead);
            Assert.That(ShieldWall.InPlay, Is.EqualTo(new[] { wall }));
            var boxes = new int[3];
            for (int k = 0; k < 3; k++)
                boxes[k] = wall.MotionBoxes[k];
            Material ice = wall.Material;
            Assert.That(wall.Visual.localScale.y, Is.EqualTo(ShieldWall.FORM_FROM), "0.04 of its height as it is put down");

            // its frames raise it: white while it forms, set by FORM_TIME
            float up = 0f;
            while (up < 0.5f)
            {
                yield return null;
                up += Time.deltaTime;
            }
            Assert.That(wall.Form, Is.EqualTo(1.0), "formed");
            Assert.That(wall.Visual.localScale.y, Is.EqualTo(1f), "the tween's final value");
            Assert.That(wall.Life, Is.LessThan(ShieldWall.LIFETIME - 0.45).And.GreaterThan(ShieldWall.LIFETIME - 5.0), "its life runs");
            Assert.That(ice.GetFloat("_Flash"), Is.Zero, "the white of its forming gone");

            // the sight checks and the camera meet it (its colliders on Layers.Shield, in the physics scene)
            Vector3 eye = player.transform.position + Vector3.up * (float)FighterMotion.EYE_HEIGHT;
            float face = WallAhead - (float)((ShieldWall.THICK + 0.06) * 0.5);
            Assert.That(Physics.Raycast(eye, ahead, out RaycastHit hit, 10f, Arena.MASK_SIGHT), Is.True, "MASK_SIGHT");
            Assert.That(hit.collider, Is.SameAs(wall.Shapes[1]));
            Assert.That(hit.distance, Is.EqualTo(face).Within(1e-3f), "at its hollow face");
            Assert.That(Physics.Raycast(eye, ahead, out hit, 10f, Layers.CamMask), Is.True, "the camera's CAM_MASK");
            Assert.That(hit.collider, Is.SameAs(wall.Shapes[1]));

            // the player runs into its hollow and stops at it
            controls.MoveDir = new Vector2(0f, 1f);
            for (int i = 0; i < TicksPerSecond; i++)
                yield return new WaitForFixedUpdate();
            float stopped = player.transform.localPosition.z;
            Assert.That(stopped, Is.GreaterThan(face - (float)FighterMotion.StanceRadius(Stance.Stand) - 0.05f), "it ran up to the wall");
            Assert.That(stopped, Is.LessThan(face - (float)FighterMotion.StanceRadius(Stance.Stand) + 0.01f), "and stopped at its face");
            Assert.That(Math.Abs(player.transform.localPosition.x), Is.LessThan(0.01f), "in the hollow's middle");

            // broken: it goes at the end of the frame, its boxes and its ice with it
            controls.MoveDir = Vector2.zero;
            wall.TakeBullet(ShieldWall.MAX_HP);
            Assert.That(wall.Queued, Is.True);
            Assert.That(wall != null, Is.True, "it stands until the frame's end, as Godot's node does");
            yield return null;
            Assert.That(wall == null, Is.True, "Object.Destroy at the frame's end");
            Assert.That(ShieldWall.InPlay, Is.Empty, "out of the shield_walls group");
            foreach (int box in boxes)
                Assert.Throws<ArgumentException>(() => arena.World.IsSolid(box), "its box " + box + " left the movement's world");
            Physics.SyncTransforms();
            Assert.That(Physics.Raycast(eye, ahead, 10f, 1 << Layers.Shield), Is.False, "nothing on the shield layer");

            // the walk goes on through where it stood
            controls.MoveDir = new Vector2(0f, 1f);
            for (int i = 0; i < TicksPerSecond; i++)
                yield return new WaitForFixedUpdate();
            Assert.That(player.transform.localPosition.z, Is.GreaterThan(WallAhead + 1f), "through the wall's place");
            // (its OnDestroy destroyed its own ice: gone by now, frames after)
            Assert.That(ice == null, Is.True, "its ice went with it");
        }

        [UnityTest]
        public IEnumerator AWallMeltsAwayAtTheEndOfItsLife()
        {
            var arena = entry.Arena;
            var wall = ShieldWall.Place(arena.transform, arena.World, new Vector3(4f, 0f, -3f), Vector3.left);
            int first = wall.MotionBoxes[0];
            yield return null;
            // its last 1.5 s fade it; at 0 it goes (a test steps its life on, as the frames would)
            Assert.That(wall.Life, Is.LessThan(ShieldWall.LIFETIME), "its frame ran its life down");
            wall.Process(wall.Life - 0.75);
            Assert.That(wall.Life, Is.EqualTo(0.75).Within(1e-9), "0.75 s left");
            Assert.That(wall.Material.GetFloat("_Fade"), Is.EqualTo(0.5f).Within(1e-6f), "half faded with 0.75 s left");
            Assert.That(wall.Queued, Is.False);
            wall.Process(1.0);
            Assert.That(wall.Queued, Is.True, "melted away");
            yield return null;
            Assert.That(wall == null, Is.True);
            Assert.Throws<ArgumentException>(() => arena.World.IsSolid(first));
            // the next wall takes its slots again
            var next = ShieldWall.Place(arena.transform, arena.World, new Vector3(4f, 0f, -3f), Vector3.left);
            Assert.That(next.MotionBoxes, Is.EquivalentTo(new[] { first, first + 1, first + 2 }), "the freed slots");
            Assert.That(ShieldWall.InPlay, Is.EqualTo(new[] { next }));
        }
    }
}
