using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Game;
using static WolfArena.App.Tests.ArenaGolden;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// PlayMode (unity/arena STEP 1e): the over-the-shoulder camera in the Arena scene's own frame loop against Godot's
    /// (Goldens/Arena/camera.json, made by make_motion.gd at the pin). The player stands still in the hall's middle in
    /// the golden pose's stance, yaw and pitch; after 2.5 s of the game's clock (the rig's lerps settled, as Godot's
    /// pose waited) the camera stands where Godot's stood from the feet, looks the same way, with Godot's field of
    /// view, the spring arm starting at Godot's pivot and as long as Godot's: the poses standing, crouched and prone,
    /// the pitch held at PITCH_MIN and PITCH_MAX, the spring arm pulled in against the floor, aiming down the sight
    /// (ADS_DIST, the gun's ads_fov); with Godot's walls round the feet, the pull-in (the step to the pivot and the
    /// spring arm, the sphere's sweeps against the world's colliders), the own model drawn in all of them, with pixels left out
    /// of what is near the lens (Thinning), and how evenly that comes and goes along a wall; the free look held round and let go. A turn handed over in the frame's input phase reaches
    /// the frame's physics tick, which turns the spring arm to it before it sweeps (player.gd _sync_aim_rig), so a view
    /// flicked toward a wall every frame never draws the camera past the wall's face (and the input phase runs before
    /// every physics step of its frame).
    /// </summary>
    public class ArenaCameraTests
    {
        /// <summary>camera.json's poses: still, the aim and the stance set, at the hip or aiming down the sight.</summary>
        public static readonly string[] Poses =
        {
            "stand_level", "stand_up", "crouch_down", "prone", "pitch_past_min", "spring_on_floor", "ads",
        };

        /// <summary>camera.json's wall poses: the same with the pose's walls round the feet.</summary>
        public static readonly string[] WallPoses = { "wall_right", "wall_behind", "boxed_in", "crouch_turned_corner" };

        // The hall's middle (arena space): open floor all round, as Godot's poses had (CAM_AT, WALL_AT on its stage).
        static readonly Vector3 HallMiddle = Vector3.zero;

        static GDict golden;

        ArenaEntry entry;
        Player player;

        static GDict Golden => golden ??= Load("camera.json");

        // No HUD (ArenaEntry.NewHud null): these tests drive the player themselves (the touch driver, or with it off).
        [TearDown]
        public void TheHudBack()
        {
            Feel.All(false);
            ArenaEntry.NewHud = ArenaEntry.MatchHud;
        }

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
            entry.Driver.enabled = false;
        }

        [UnityTest]
        public IEnumerator TheCameraStandsWhereGodotsDoes([ValueSource(nameof(Poses))] string name)
        {
            Feel.OldView = true;                // (the golden's view is 68 degrees high; its places are the game's)
            var pose = Named(Golden["poses"], name);
            TakePose(pose);
            yield return Still(2.5f);
            Compare(name, pose);
        }

        [UnityTest]
        public IEnumerator TheCameraPullsInFromGodotsWalls([ValueSource(nameof(WallPoses))] string name)
        {
            Feel.OldView = true;
            var pose = Named(Golden["wall_poses"], name);
            Assert.That(pose["ads"], Is.EqualTo(false), name + " is a hip pose");
            player.ResetForRound(HallMiddle, D(pose["yaw"]));
            var walls = new GameObject("CameraWalls");
            Vector3 feet = player.transform.position;
            foreach (object o in L(pose["walls"]))
            {
                // a box on the world's layer, not turned (Godot: its centre from WALL_AT, its size)
                var w = (GDict)o;
                var box = new GameObject("Wall") { layer = Layers.World };
                box.transform.SetParent(walls.transform, false);
                box.transform.position = feet + GodotSpace.ToUnity(G(w["center"]));
                GVec3 size = G(w["size"]);
                box.AddComponent<BoxCollider>().size = new Vector3(size.x, size.y, size.z);
            }
            TakePose(pose);
            yield return Still(2.5f);
            Compare(name, pose);
            // Godot's man was gone with the camera within 0.45 m of his head; here he is drawn, and what is near of him is left out
            float toHead = Vector3.Distance(player.Rig.Camera.transform.position, HitZone.CentreOnModel(player.Model, HitZone.HeadIndex));
            Assert.That(player.ModelVisible, Is.True, name + ": he is always there");
            if (!(bool)pose["model_visible"])
                Assert.That(player.Rig.Own.Share(toHead - 0.13f), Is.LessThanOrEqualTo(Thinning.LEAST + 1e-3f), name + ": his head at the lens");
            Assert.That(((CharacterModel)player.Model).IsThinned, Is.EqualTo(player.Rig.Own.On), name);
            Object.Destroy(walls);
        }

        // He runs along a wall and stands still against it, 0.2 m between his shoulders and the wall, looks round and runs away from it: how
        // many pixels of each part of him are drawn never changes by more than a fifth from one picture to the next, and he is always there.
        [UnityTest]
        public IEnumerator AlongAWallHeIsThinnedAndWholeAgainWithoutAJump([Values("behind", "right", "corner")] string side)
        {
            player.ResetForRound(HallMiddle, 0.0);
            Vector3 feet = player.transform.position;
            var walls = new GameObject("WalkWalls");
            const float gap = 0.4f + 0.2f;                       // half of him and the way to the wall's face
            void Wall(Vector3 at, Vector3 size)
            {
                var box = new GameObject("Wall") { layer = Layers.World };
                box.transform.SetParent(walls.transform, false);
                box.transform.position = feet + at;
                box.AddComponent<BoxCollider>().size = size;
            }
            // from 2 m to the right of where he stands on: a wall behind him, one at his right shoulder, or both
            if (side != "right")
                Wall(new Vector3(6f, 1.5f, -gap - 0.5f), new Vector3(8f, 3f, 1f));
            if (side != "behind")
                Wall(new Vector3(6f + gap + 0.5f, 1.5f, 4f), new Vector3(1f, 3f, 10f));
            var own = (CharacterModel)player.Model;
            var shares = new float[FighterRules.HITBOX_DEFS.Count];
            float most = 0f, least = 1f;
            int pictures = 0, thinned = 0, hidden = 0, apart = 0;
            string at = "";
            // (in the next frame's input phase: all of the picture before stands as it was drawn)
            void Look()
            {
                Transform cam = player.Rig.Camera.transform;
                hidden += player.ModelVisible ? 0 : 1;
                for (int i = 0; i < shares.Length; i++)
                {
                    Vector3 to = HitZone.CentreOnModel(own, i) - cam.position;
                    float share = player.Rig.Own.Share(to.magnitude, Vector3.Cross(to, cam.forward).magnitude);
                    if (pictures > 0 && Mathf.Abs(share - shares[i]) > most)
                    {
                        most = Mathf.Abs(share - shares[i]);
                        at = "part " + i + " in picture " + pictures;
                    }
                    shares[i] = share;
                    least = Mathf.Min(least, share);
                }
                apart += own.IsThinned == player.Rig.Own.On ? 0 : 1;
                thinned += own.IsThinned ? 1 : 0;
                pictures++;
            }
            IPlayerControls controls = player;
            Time.captureDeltaTime = 1f / 30f;                     // (a cheap phone's pictures: the hardest)
            yield return null;
            Action look = Look;
            InputPhase.Add(look);
            try
            {
                foreach ((Vector2 way, float s, double yaw) in new[]
                {
                    (new Vector2(1f, 0f), 1.4f, 0.0), (Vector2.zero, 0.6f, 0.0), (Vector2.zero, 0.5f, 0.6), (Vector2.zero, 0.5f, -0.6),
                    (new Vector2(-1f, 0f), 0.7f, 0.0), (new Vector2(0f, 1f), 0.8f, 0.0),
                })
                {
                    controls.MoveDir = way;
                    for (float t = 0f; t < s; t += Time.deltaTime)
                    {
                        player.AimYaw += (yaw - player.AimYaw) * 0.3;
                        yield return null;
                    }
                }
            }
            finally
            {
                InputPhase.Remove(look);
                Time.captureDeltaTime = 0f;
                controls.MoveDir = Vector2.zero;
                Object.Destroy(walls);
            }
            Debug.Log("WolfArena test: a wall " + side + ": the most of a part of him that came or went in one picture " + Num(most) + " (" + at
                + "), the fewest pixels " + Num(least) + ", thinned in " + GStr.Num(thinned) + " of " + GStr.Num(pictures) + " pictures");
            Assert.That(pictures, Is.GreaterThan(100), "a look at every picture");
            Assert.That(hidden, Is.Zero, "he is always there");
            Assert.That(apart, Is.Zero, "drawn thinned in just the pictures the rig says so");
            Assert.That(thinned, Is.GreaterThan(10), "the wall brought the lens to him");
            Assert.That(most, Is.LessThanOrEqualTo(0.2f), at);
            Assert.That(own.IsThinned, Is.False, "away from it: whole");
        }

        [UnityTest]
        public IEnumerator TheFreeLookTurnsTheCameraRoundAndBack()
        {
            Feel.OldView = true;
            var look = (GDict)Golden["free_look"];
            float viewHeight = F(Golden["viewport_height"]);
            player.ResetForRound(HallMiddle, D(look["yaw"]));
            TakeStance((string)look["stance"]);
            player.AimPitch = D(look["pitch"]);
            player.StartFreeLook();
            var drags = L(look["drags"]);
            var after = L(look["free_after_each"]);
            for (int i = 0; i < drags.Count; i++)
            {
                var drag = L(drags[i]);
                player.AddFreeLook(new Vector2(F(drag[0]), F(drag[1])), viewHeight);
                var free = L(after[i]);
                Assert.That(player.FreeOffset.x, Is.EqualTo(D(free[0])).Within(1e-6), "drag " + i + ": the yaw off the aim");
                Assert.That(player.FreeOffset.y, Is.EqualTo(D(free[1])).Within(1e-6), "drag " + i + ": the pitch off the aim");
            }
            yield return Still(2.5f);
            var held = (GDict)look["held"];
            Compare("free look held", held);
            Assert.That(player.IsFreeLooking(), Is.EqualTo(held["free_looking"]), "held: is_free_looking()");
            Assert.That(player.AimYaw, Is.EqualTo(D(look["aim_yaw"])), "the aim stays");
            Assert.That(player.AimPitch, Is.EqualTo(D(look["aim_pitch"])));
            player.EndFreeLook();
            yield return Still(2.5f);
            var released = (GDict)look["released"];
            Compare("free look let go", released);
            Assert.That(player.IsFreeLooking(), Is.EqualTo(released["free_looking"]), "let go: is_free_looking()");
            Assert.That(player.FreeOffset.magnitude, Is.LessThan(1e-6f), "back behind the shoulder");
        }

        [UnityTest]
        public IEnumerator AFastTurnTowardAWallNeverTakesTheCameraPastItsFace()
        {
            // the player at the hall's middle facing +Z (Godot's yaw 0), a wall 2 m to its left: its face at x = -2
            player.ResetForRound(HallMiddle, 0.0);
            Vector3 feet = player.transform.position;
            var wall = new GameObject("FlickWall") { layer = Layers.World };
            wall.transform.position = feet + new Vector3(-2.5f, 3f, 0f);
            wall.AddComponent<BoxCollider>().size = new Vector3(1f, 6f, 20f);
            float face = feet.x - 2f;
            yield return Still(0.5f);
            Assert.That(player.Camera.transform.position.x, Is.EqualTo(feet.x + PlayerCamera.CAM_SHOULDER).Within(1e-3f),
                "behind the shoulder, the wall beside");
            // every frame's input phase (where the TempTouchDriver hands over a drag) notes where the last frame drew
            // the camera, then flicks the view a quarter round: facing +X the spring arm reaches back through the wall
            int frames = 0, wallSide = 0;
            float nearest = float.PositiveInfinity;
            Action flick = () =>
            {
                float x = player.Camera.transform.position.x;
                nearest = Mathf.Min(nearest, x - face);
                if (x < feet.x - 1f)
                    wallSide++;
                player.AimYaw = frames % 2 == 0 ? -Math.PI * 0.5 : 0.0;
                frames++;
            };
            InputPhase.Add(flick);
            try
            {
                for (int i = 0; i < 60; i++)
                    yield return null;
            }
            finally
            {
                InputPhase.Remove(flick);
                Object.Destroy(wall);
            }
            Debug.Log("WolfArena test: a flick toward a wall: " + GStr.Num(frames) + " frames, the camera at least "
                + Num((nearest - PlayerCamera.CAM_RADIUS) * 1000.0) + " mm clear of the wall (its sphere)");
            Assert.That(frames, Is.GreaterThanOrEqualTo(59), "the input phase ran every frame");
            Assert.That(wallSide, Is.GreaterThan(20), "the camera was drawn on the wall's side, again and again");
            Assert.That(nearest, Is.GreaterThan(PlayerCamera.CAM_RADIUS - 1e-3f),
                "the camera's sphere never past the wall's face (the spring arm swept along the view it is drawn along)");
        }

        [UnityTest]
        public IEnumerator TheInputPhaseComesBeforeEveryPhysicsStepOfItsFrame()
        {
            int inputFrame = -1, steps = 0, late = 0;
            Action note = () => inputFrame = Time.frameCount;
            var probe = player.gameObject.AddComponent<FixedStepProbe>();
            probe.Step = () =>
            {
                steps++;
                if (inputFrame != Time.frameCount)
                    late++;
            };
            InputPhase.Add(note);
            try
            {
                yield return Still(1f);
            }
            finally
            {
                InputPhase.Remove(note);
                Object.Destroy(probe);
            }
            Assert.That(steps, Is.GreaterThan(30), "a second of physics steps");
            Assert.That(late, Is.Zero, "every physics step came after its frame's input phase (Godot: _input, then the tick)");
        }

        /// <summary>Calls Step at each physics step (FixedUpdate).</summary>
        public sealed class FixedStepProbe : MonoBehaviour
        {
            public Action Step;

            void FixedUpdate() => Step?.Invoke();
        }

        // ------------------------------------------------------------------ helpers

        static GDict Named(object list, string name)
        {
            foreach (object o in L(list))
            {
                var d = (GDict)o;
                if (string.Equals((string)d["name"], name, StringComparison.Ordinal))
                    return d;
            }
            throw new KeyNotFoundException("no pose \"" + name + "\" in camera.json");
        }

        // make_motion.gd _pose: a new round at the hall's middle facing the pose's yaw, its stance, its pitch, and
        // aiming down the sight with the gun's ads_fov when the pose does.
        void TakePose(GDict pose)
        {
            player.ResetForRound(HallMiddle, D(pose["yaw"]));
            TakeStance((string)pose["stance"]);
            player.AimPitch = D(pose["pitch"]);
            if ((bool)pose["ads"])
            {
                player.Rig.AdsFov = F(pose["ads_fov"]);
                player.Ads = true;
            }
        }

        // set_stance(stance) through the player's own buttons (reset_for_round left it standing).
        void TakeStance(string stance)
        {
            IPlayerControls controls = player;
            if (stance == "CROUCH")
                controls.ToggleCrouch();
            else if (stance == "PRONE")
                controls.ToggleProne();
            Assert.That(player.Stance, Is.EqualTo(stance == "CROUCH" ? 1 : stance == "PRONE" ? 2 : 0), "the pose's stance");
        }

        // `seconds` of the game's clock, the player standing still.
        static IEnumerator Still(float seconds)
        {
            float start = Time.time;
            while (Time.time - start < seconds)
                yield return null;
        }

        // The camera against Godot's: its place from the feet, its forward and up, its field of view; the spring arm's
        // start (the pivot, in the pitch node's axes: Godot space) and the length its sweep left it.
        void Compare(string name, GDict pose)
        {
            Transform cam = player.Camera.transform;
            Vector3 feet = player.transform.position;
            Vector3 godotOffset = GodotSpace.ToUnity(G(pose["camera"]) - G(pose["feet"]));
            Vector3 offset = cam.position - feet;
            Debug.Log("WolfArena test: camera pose " + name + ": " + Num((offset - godotOffset).magnitude * 1000.0)
                + " mm from Godot's place");
            Near(offset, godotOffset, 1e-4f, name + ": the camera's place from the feet");
            Near(cam.forward, GodotSpace.ToUnity(G(pose["forward"])), 1e-5f, name + ": forward");
            Near(cam.up, GodotSpace.ToUnity(G(pose["up"])), 1e-5f, name + ": up");
            Assert.That(player.Camera.fieldOfView, Is.EqualTo(F(pose["fov"])).Within(1e-4f), name + ": the field of view");
            GVec3 pivot = G(pose["pivot"]);
            Near(player.Rig.Pivot, new Vector3(pivot.x, pivot.y, pivot.z), 1e-5f, name + ": the pivot");
            Assert.That(player.Rig.HitLength, Is.EqualTo(F(pose["hit_length"])).Within(1e-4f), name + ": the spring arm's length");
        }

        static void Near(Vector3 actual, Vector3 expected, float within, string what)
        {
            Assert.That((actual - expected).magnitude, Is.LessThanOrEqualTo(within),
                what + ": " + actual.ToString("F6") + ", expected " + expected.ToString("F6"));
        }
    }
}
