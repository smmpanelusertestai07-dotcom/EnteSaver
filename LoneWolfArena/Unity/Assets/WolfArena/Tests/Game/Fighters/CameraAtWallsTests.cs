// Looks lane: the picture's own arm (PlayerCamera.Arm.cs) and what is left out of one's own man (Thinning), at the places
// where a player lost sight of himself: out of the door of the own yard along its right side, with the back to a wall, in the
// corner of a hall, in the open container and out of it, and firing beside a crate. Each is walked on the map's own colliders,
// picture by picture; the camera that hung at the end of the aim's arm (HitLength: the Godot game's, unchanged for the shots) is
// measured in the same walk, so the numbers written out are BEFORE and AFTER. And the view of who watches (PlayerCamera.Out.cs)
// at such places: behind the watched man, far enough from him, never in a wall and never in bags.
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game.World;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    public class CameraAtWallsTests
    {
        // the walks: seconds, the place on the map's ground (Godot's x and z), the way he looks (degrees: 0 = +x, 90 = +z)
        static readonly (string Name, float[][] Way)[] PLACES =
        {
            ("out of the door, along its right side", new[]
            {
                new[] { 0f, -25.5f, 1.6f, 0f }, new[] { 0.75f, -21.4f, 2.3f, 0f }, new[] { 1f, -20.1f, 2.6f, 25f },
                new[] { 1.3f, -19.6f, 3.9f, 80f }, new[] { 2.1f, -19.6f, 8.2f, 90f }, new[] { 2.8f, -19.6f, 8.2f, 90f },
            }),
            ("back to a wall", new[]
            {
                new[] { 0f, 0f, -11f, 90f }, new[] { 0.8f, 0f, -14.5f, 90f }, new[] { 1.6f, 0f, -14.5f, 90f },
                new[] { 2.2f, 2.5f, -14.5f, 90f }, new[] { 2.6f, 2.5f, -13f, 60f },
            }),
            ("the corner of a hall", new[]
            {
                new[] { 0f, -17.5f, -9f, 45f }, new[] { 0.8f, -20.4f, -11.5f, 45f }, new[] { 1.4f, -20.4f, -11.5f, 45f },
                new[] { 1.8f, -20.4f, -11.5f, 0f }, new[] { 2.2f, -20.4f, -11.5f, 90f }, new[] { 3f, -17f, -9f, 60f },
            }),
            ("in the open container", new[]
            {
                new[] { 0f, -14f, -8.7f, 0f }, new[] { 1f, -9.5f, -8.7f, 0f }, new[] { 1.4f, -9.5f, -8.7f, 90f },
                new[] { 1.9f, -9.5f, -8.7f, 90f }, new[] { 2.3f, -9.5f, -8.7f, 180f }, new[] { 3f, -9.5f, -8.7f, 180f },
            }),
            ("out of the container and round it", new[]
            {
                new[] { 0f, -9.5f, -8.7f, 0f }, new[] { 0.75f, -5.55f, -8.7f, 0f }, new[] { 1.05f, -5.3f, -7.4f, 90f },
                new[] { 1.5f, -5.3f, -6.6f, 100f }, new[] { 1.9f, -5.3f, -6.6f, 180f },
            }),
            ("firing beside a crate", new[]
            {
                new[] { 0f, -13.2f, -3f, 180f }, new[] { 0.5f, -14.2f, -0.6f, 180f }, new[] { 1f, -14.2f, -0.6f, 180f },
                new[] { 1.5f, -14.2f, -1.6f, 150f }, new[] { 2f, -14.2f, -1.6f, 90f }, new[] { 2.6f, -14.2f, 1.6f, 90f },
            }),
        };

        // what a walk showed of one camera
        struct Seen
        {
            public float In, Out;          // the longest way in and out in one picture (m)
            public float Between;          // the longest a wall stood between him and the camera (s)
            public int BetweenStill;       // ... and the pictures of it while he stood still
            public float Gone;             // how long he was not drawn (s)
            public float Head;             // the most of the picture's height his head took while he stood still, by its pixels
            public float Full;             // the longest it took more than 0.18 of it (s)
            public float Jump;             // the most that came or went of a part of him in one picture (0..1)
            public float Nearest;
            float last, between, full;
            bool any;

            public void Picture(float arm, bool wall, bool still, bool gone, float share, float d, float dt)
            {
                if (any)
                {
                    In = Mathf.Max(In, last - arm);
                    Out = Mathf.Max(Out, arm - last);
                }
                any = true;
                last = arm;
                between = wall ? between + dt : 0f;
                Between = Mathf.Max(Between, between);
                if (wall && still)
                    BetweenStill++;
                if (gone)
                    Gone += dt;
                float head = share * 0.26f / (2f * d * Mathf.Tan((float)PlayerCamera.HipFov * 0.5f * Mathf.Deg2Rad));
                if (still)
                    Head = Mathf.Max(Head, head);
                full = head > 0.18f ? full + dt : 0f;
                Full = Mathf.Max(Full, full);
                Nearest = any ? Mathf.Min(Nearest <= 0f ? d : Nearest, d) : d;
            }

            public override string ToString() => string.Format(CultureInfo.InvariantCulture,
                "in {0:0.00} m, out {1:0.00} m a picture; a wall between {2:0} ms ({3} pictures standing still); gone {4:0} ms; "
                + "head {5:0} % of the height, over 18 % for {7:0} ms; most in one picture {8:0} %; nearest {6:0.00} m", In, Out, Between * 1000f,
                BetweenStill, Gone * 1000f, Head * 100f, Nearest, Full * 1000f, Jump * 100f);
        }

        GameObject scene;
        MapBuilder map;
        readonly List<GameObject> made = new List<GameObject>();

        [OneTimeSetUp]
        public void BuildTheMap()
        {
            scene = new GameObject("CameraAtWallsTests");
            map = new MapBuilder();
            map.Build(scene.transform);
            map.SetBarriers(false);
            Physics.SyncTransforms();
        }

        [OneTimeTearDown]
        public void TakeTheMapDown()
        {
            map?.Dispose();
            Object.DestroyImmediate(scene);
        }

        [TearDown]
        public void CleanUp()
        {
            foreach (CharacterModel m in men)
                if (m != null)
                    m.ReleaseGraph();
            men.Clear();
            foreach (GameObject go in made)
                if (go != null)
                    Object.DestroyImmediate(go);
            made.Clear();
            if (scene != null)
                scene.SetActive(true);
            Physics.SyncTransforms();
        }

        PlayerCamera NewRig(bool online)
        {
            var go = new GameObject("CameraAtWallsTests camera", typeof(Camera));
            made.Add(go);
            return new PlayerCamera(go.GetComponent<Camera>()) { RoomRig = online };
        }

        // one picture: online the frame's view and then its sweep, offline the spring's own sweep first (Player.Draw)
        static void Picture(PlayerCamera rig, Vector3 feet, double yaw, double pitch, bool ads, float dt)
        {
            if (!rig.RoomRig && rig.NeedsSweep(yaw, pitch))
            {
                rig.SyncAim(yaw, pitch);
                rig.ProcessSpring();
            }
            rig.Follow(feet, PlayerCamera.CAM_HEIGHT, yaw, pitch, Stance.Stand, ads, dt);
            if (rig.RoomRig)
                rig.SweepNow();
        }

        static Vector3 HeadOf(Vector3 feet) => feet + Vector3.up * (PlayerCamera.CAM_HEIGHT + 0.06f);

        // does something stand between the arm's start and `arm` m along it?
        static bool Between(PlayerCamera rig, float arm)
        {
            rig.CameraRay(out Vector3 end, out Vector3 forward);
            return arm > 0.03f && Physics.Raycast(end + forward * rig.HitLength, -forward, arm - 0.02f, Layers.CamMask);
        }

        // where the camera hung before: at the end of the aim's arm
        static Vector3 EndOfTheAimsArm(PlayerCamera rig)
        {
            rig.CameraRay(out Vector3 end, out _);
            return end;
        }

        static float[] At(float[][] way, float t)
        {
            for (int i = 1; i < way.Length; i++)
                if (t <= way[i][0])
                {
                    float k = (t - way[i - 1][0]) / (way[i][0] - way[i - 1][0]);
                    var at = new float[4];
                    for (int c = 0; c < 4; c++)
                        at[c] = Mathf.Lerp(way[i - 1][c], way[i][c], k);
                    return at;
                }
            return way[way.Length - 1];
        }

        static double Yaw(float ground) => -(90.0 + ground) * Math.PI / 180.0;

        [Test]
        public void AtTheBadPlacesThePictureNeitherJumpsNorLosesHim([Values(30, 60)] int pictures, [Values(false, true)] bool online)
        {
            float dt = 1f / pictures;
            foreach ((string name, float[][] way) in PLACES)
            {
                PlayerCamera rig = NewRig(online);
                Seen before = default, after = default;
                bool goneBefore = false;
                float stood = 0f;
                Vector3 was = Vector3.zero;
                float yawWas = 0f;
                CharacterModel man = Man();
                var parts = new float[FighterRules.HITBOX_DEFS.Count];
                for (int i = 0; i * dt <= way[way.Length - 1][0] + 1e-4f; i++)
                {
                    float[] at = At(way, i * dt);
                    var feet = new Vector3(at[1], 0f, -at[2]);
                    Picture(rig, feet, Yaw(at[3]), 0.0, false, dt);
                    stood = i > 0 && feet == was && at[3] == yawWas ? stood + dt : 0f;
                    was = feet;
                    yawWas = at[3];
                    bool still = stood > 0.15f;
                    Vector3 head = HeadOf(feet);
                    float d = Vector3.Distance(rig.Camera.transform.position, head);
                    man.transform.SetPositionAndRotation(feet, Quaternion.Euler(0f, GodotSpace.YawToUnityDeg((float)Yaw(at[3])), 0f));
                    Assert.That(rig.UpdateFade(head, rig.ShoulderIn && HitZone.CoversCrosshair(man, rig.Camera.transform, head,
                        rig.Own.OnLine > 0f ? 2f * Player.COVER_GAP : Player.COVER_GAP), man), Is.False, name + ": never gone");
                    after.Jump = Mathf.Max(after.Jump, Parts(rig, man, parts, i > 0));
                    after.Picture(rig.DrawnLength, Between(rig, rig.DrawnLength), still, false, rig.Own.Share(Mathf.Max(d - 0.13f, 0f)), d, dt);
                    // the camera as it hung before: at the end of the aim's arm
                    float dBefore = Vector3.Distance(EndOfTheAimsArm(rig), head);
                    goneBefore = dBefore < (goneBefore ? 0.5f : 0.45f);
                    before.Picture(rig.HitLength, Between(rig, rig.HitLength), still, goneBefore, goneBefore ? 0f : 1f, dBefore, dt);
                }
                string what = name + ", " + pictures + " pictures a second" + (online ? ", online" : "");
                TestContext.WriteLine(what + "\n  BEFORE " + before + "\n  AFTER  " + after);
                // the whole arm is in within ARM_IN_S (0.07 s), out in a soft swing: at 30 pictures half of it in one at most
                Assert.That(after.In, Is.LessThan(PlayerCamera.CAM_DIST * dt / PlayerCamera.ARM_IN_S + 0.01f), what + ": in");
                Assert.That(after.Out, Is.LessThan(pictures == 30 ? 1.1f : 0.45f), what + ": out");
                Assert.That(after.Between, Is.LessThan(2f / 30f + 0.001f), what + ": a wall between for more than two pictures of 1/30 s");
                Assert.That(after.BetweenStill, Is.Zero, what + ": a wall between, standing still");
                Assert.That(after.Head, Is.LessThan(0.18f), what + ": his head in the picture");
                Assert.That(after.Full, Is.LessThan(0.18f), what + ": his head before it is thinned");
                Assert.That(after.Jump, Is.LessThan(0.2f), what + ": nothing of him comes or goes within a picture");
            }
        }

        // one's own man, who goes where the walk says
        CharacterModel Man()
        {
            var go = new GameObject("CameraAtWallsTests man");
            made.Add(go);
            CharacterModel m = CharacterModel.Create(go.transform, "default");
            men.Add(m);
            m.EquipWeapon("weapon_ar");
            return m;
        }

        readonly List<CharacterModel> men = new List<CharacterModel>();

        // how many pixels of each part of him are drawn now; the most that one of them changed since the picture before
        static float Parts(PlayerCamera rig, CharacterModel man, float[] parts, bool any)
        {
            Transform cam = rig.Camera.transform;
            float most = 0f;
            for (int i = 0; i < parts.Length; i++)
            {
                Vector3 to = HitZone.CentreOnModel(man, i) - cam.position;
                float share = rig.Own.Share(to.magnitude, Vector3.Cross(to, cam.forward).magnitude);
                if (any)
                    most = Mathf.Max(most, Mathf.Abs(share - parts[i]));
                parts[i] = share;
            }
            return most;
        }

        // a box standing on the ground (Unity's places)
        GameObject Box(Vector3 centre, Vector3 size, int layer = Layers.World)
        {
            var go = new GameObject("CameraAtWallsTests box") { layer = layer };
            made.Add(go);
            go.transform.position = centre;
            go.AddComponent<BoxCollider>().size = size;
            Physics.SyncTransforms();
            return go;
        }

        // he runs `speed` m/s to the right (+x) past what stands behind him, looking along +z; the shortest arm he sees
        float ShortestArmPast(bool online, float from, float to, float speed)
        {
            const float dt = 1f / 60f;
            PlayerCamera rig = NewRig(online);
            float shortest = float.MaxValue;
            for (float x = from; x <= to; x += speed * dt)
            {
                Picture(rig, new Vector3(x, 0f, 0f), 0.0, 0.0, false, dt);
                shortest = Mathf.Min(shortest, rig.DrawnLength);
            }
            return shortest;
        }

        // what stands on the crosshair's line between the lens and him: how much of the picture's width it takes at the crosshair's height (a
        // phone's picture, 20 : 9), how near to the lens it is, and whether both its ends are in the picture (a post, not a wall)
        static (float Share, float Metres, bool Post) OnTheLine(PlayerCamera rig)
        {
            const int SIDE = 40;
            Transform cam = rig.Camera.transform;
            Vector3 lens = cam.position, ahead = cam.forward, across = cam.right * (Mathf.Tan(rig.Camera.fieldOfView * 0.5f * Mathf.Deg2Rad) * 20f / 9f / SIDE);
            float metres = float.MaxValue;
            bool Hit(int i)
            {
                if (!Physics.Raycast(lens, (ahead + across * i).normalized, out RaycastHit hit, 5f, Layers.CamMask))
                    return false;
                float deep = Vector3.Dot(hit.point - lens, ahead);
                if (deep > rig.DrawnLength - 0.05f)
                    return false;
                metres = Mathf.Min(metres, deep);
                return true;
            }
            if (!Hit(0))
                return (0f, metres, false);
            int left = 1, right = 1;
            while (left <= SIDE && Hit(-left))
                left++;
            while (right <= SIDE && Hit(right))
                right++;
            return ((left + right - 1f) / (2f * SIDE + 1f), metres, left <= SIDE && right <= SIDE);
        }

        // The gate of the own yard has a column at each side. He runs past it both ways, looking into the hall, so near that the columns come
        // between him and the camera, or just far enough that they do not. A column let pass takes a sixth of the picture's width at most
        // and is not near the lens; the wall behind it has the camera before it as soon as any other.
        [Test]
        public void PastTheGatesColumnsThePictureStaysFree([Values(30, 60)] int pictures, [Values(false, true)] bool online)
        {
            float dt = 1f / pictures, widest = 0f, nearest = float.MaxValue, longest = 0f;
            string where = "", near = "", wall = "";
            int asked = 0;
            foreach (float speed in new[] { 5.6f, 2.6f })
                foreach (int way in new[] { 1, -1 })
                    for (float x = -20.2f; x < -17.2f; x += 0.15f)
                    {
                        PlayerCamera rig = null;
                        float arm = 0f, behind = 0f;
                        for (float z = -6.5f; z <= 6.5f; z += speed * dt)
                        {
                            var feet = new Vector3(x, 0f, z * way);
                            if (Physics.CheckSphere(feet + Vector3.up * 0.5f, 0.36f, Layers.CamMask) || Physics.CheckSphere(feet + Vector3.up * 1.5f, 0.36f, Layers.CamMask))
                            {
                                rig = null;            // (something stands there: he starts anew behind it)
                                continue;
                            }
                            rig ??= NewRig(online);
                            Picture(rig, feet, Yaw(0f), 0.0, false, dt);
                            asked++;
                            (float share, float metres, bool post) = OnTheLine(rig);
                            string at = $"x {x:0.00}, z {z * way:0.00}, {speed} m/s, the arm {rig.DrawnLength:0.00} m after {arm:0.00}, {share * 100f:0} % at {metres:0.00} m";
                            arm = rig.DrawnLength;
                            behind = share > 0f && !post ? behind + dt : 0f;
                            if (behind > longest)
                                (longest, wall) = (behind, at);
                            if (post && share > widest)
                                (widest, where) = (share, at);
                            if (post && metres < nearest)
                                (nearest, near) = (metres, at);
                        }
                    }
            TestContext.WriteLine($"{pictures} pictures{(online ? ", online" : "")}, {asked} of them: a column at most {widest * 100f:0} % of the width: {where}; nearest: {near}; a wall between for {longest * 1000f:0} ms: {wall}");
            Assert.That(widest, Is.LessThanOrEqualTo(PlayerCamera.FILLS + 0.03f), where);
            Assert.That(nearest, Is.GreaterThan(PlayerCamera.NEAR_LENS - 0.1f), near);
            Assert.That(longest, Is.LessThanOrEqualTo(PlayerCamera.ARM_IN_S + dt), wall);
        }

        [Test]
        public void WhatOnlyPassesDoesNotPullTheCameraIn([Values(false, true)] bool online)
        {
            scene.SetActive(false);                // (these stand alone)
            // a post 0.2 m thick, 1.2 m behind him: at a run and at a walk
            GameObject post = Box(new Vector3(3f, 1.5f, -1.2f), new Vector3(0.2f, 3f, 0.2f));
            Assert.That(ShortestArmPast(online, 0f, 6f, 5.6f), Is.EqualTo(PlayerCamera.CAM_DIST).Within(1e-3), "a post, at a run");
            Assert.That(ShortestArmPast(online, 0f, 6f, 2.5f), Is.EqualTo(PlayerCamera.CAM_DIST).Within(1e-3), "a post, at a walk");
            // he stops with it on the line of his aim: it is in the way now
            PlayerCamera rig = NewRig(online);
            const float dt = 1f / 60f;
            float x = 1f;
            for (int i = 0; i < 300; i++)
            {
                x = Mathf.Min(x + 5.6f * dt, 3f - PlayerCamera.CAM_SHOULDER);
                Picture(rig, new Vector3(x, 0f, 0f), 0.0, 0.0, false, dt);
                Assert.That(rig.DrawnLength, i < 21 ? Is.GreaterThan(PlayerCamera.CAM_DIST - 0.25f) : Is.LessThan(PlayerCamera.CAM_DIST + 1e-3f), "picture " + i);
            }
            Assert.That(rig.DrawnLength, Is.LessThan(1.2f), "stood behind the post: in front of it");
            Object.DestroyImmediate(post);
            // a wall 3 m long is a wall
            Box(new Vector3(4.5f, 1.5f, -1.2f), new Vector3(3f, 3f, 0.2f));
            Assert.That(ShortestArmPast(online, 0f, 6f, 5.6f), Is.LessThan(1.2f), "a wall");
        }

        // A crate or a barrel behind him is lower than the camera: it hides his legs, and the camera stays where it is, while he runs
        // at it backwards and while he stands with his back to it. `up`: the pitch he looks along.
        [TestCase(1.2f, PlayerCamera.CAM_HEIGHT, 0.0)]
        [TestCase(1.2f, PlayerCamera.CAM_HEIGHT, 5.0)]
        [TestCase(1.2f, PlayerCamera.CAM_HEIGHT, -10.0)]
        [TestCase(0.9f, PlayerCamera.CAM_HEIGHT, 11.0)]
        [TestCase(1.2f, FighterMotion.CROUCH_EYE + 0.02, 0.0)]
        [TestCase(1.2f, FighterMotion.CROUCH_EYE + 0.02, -8.0)]
        [TestCase(0.9f, FighterMotion.CROUCH_EYE + 0.02, 5.0)]
        public void LowCoverBehindHimLeavesTheCameraWhereItIs(float high, double eyes, double up)
        {
            scene.SetActive(false);
            Box(new Vector3(0.3f, high * 0.5f, -3.6f), new Vector3(1.2f, high, 1.2f));     // (its front is at z = -3)
            const float dt = 1f / 60f;
            foreach (bool online in new[] { false, true })
            {
                PlayerCamera rig = NewRig(online);
                for (int i = -60; i < 110; i++)    // (the first second: the rig comes to his eyes)
                {
                    var feet = new Vector3(0f, 0f, Mathf.Clamp(2.5f - 4.6f * dt * i, -2.55f, 2.5f));
                    if (!online && rig.NeedsSweep(0.0, up * Mathf.Deg2Rad))
                    {
                        rig.SyncAim(0.0, up * Mathf.Deg2Rad);
                        rig.ProcessSpring();
                    }
                    rig.Follow(feet, eyes, 0.0, up * Mathf.Deg2Rad, Stance.Stand, false, dt);
                    if (online)
                        rig.SweepNow();
                    if (i < 0)
                        continue;
                    Assert.That(rig.DrawnLength, Is.EqualTo(PlayerCamera.CAM_DIST).Within(0.02f), (online ? "online, " : "") + "at " + feet.z);
                    Assert.That(rig.UpdateFade(feet + Vector3.up * ((float)eyes + 0.06f), rig.ShoulderIn), Is.False);
                    Assert.That(rig.Own.On, Is.False, "whole, in his own colours");
                }
            }
        }

        [Test]
        public void AWallStepsBetweenAndTheCameraIsInFrontOfItInSevenHundredthsOfASecond([Values(false, true)] bool online)
        {
            scene.SetActive(false);
            Box(new Vector3(0f, 1.5f, -1.3f), new Vector3(20f, 3f, 0.2f));
            GameObject wall = made[made.Count - 1];
            wall.SetActive(false);
            Physics.SyncTransforms();
            const float dt = 1f / 100f;
            PlayerCamera rig = NewRig(online);
            for (int i = 0; i < 10; i++)
                Picture(rig, Vector3.zero, 0.0, 0.0, false, dt);
            Assert.That(rig.DrawnLength, Is.EqualTo(PlayerCamera.CAM_DIST).Within(1e-4f));
            wall.SetActive(true);
            Physics.SyncTransforms();
            float last = rig.DrawnLength;
            for (int i = 1; i <= 7; i++)
            {
                Picture(rig, Vector3.zero, 0.0, 0.0, false, dt);
                Assert.That(last - rig.DrawnLength, Is.InRange(0f, PlayerCamera.CAM_DIST * 0.15f), "in even steps, picture " + i);
                last = rig.DrawnLength;
            }
            Assert.That(rig.Camera.transform.position.z, Is.GreaterThan(-1.2f), "in front of the wall's face");
            float rest = rig.DrawnLength;
            Assert.That(rest, Is.EqualTo(rig.HitLength).Within(0.1f), "where the aim's arm ends");
            // away with it: out again, soft at both ends, within a quarter of a second
            wall.SetActive(false);
            Physics.SyncTransforms();
            float widest = 0f, first = 0f;
            for (int i = 1; i <= 25; i++)
            {
                float before = rig.DrawnLength;
                Picture(rig, Vector3.zero, 0.0, 0.0, false, dt);
                float step = rig.DrawnLength - before;
                Assert.That(step, Is.GreaterThanOrEqualTo(0f));
                widest = Mathf.Max(widest, step);
                if (i == 1)
                    first = step;
            }
            Assert.That(first, Is.LessThan(widest * 0.5f), "a soft start");
            Assert.That(rig.DrawnLength, Is.GreaterThan(rest + 0.97f * (PlayerCamera.CAM_DIST - rest)), "out within 0.25 s");
            // no time passes (the pause menu): the picture stands
            float stands = rig.DrawnLength;
            Picture(rig, Vector3.zero, 0.0, 0.0, false, 0f);
            Assert.That(rig.DrawnLength, Is.EqualTo(stands));
        }

        [Test]
        public void ACutIsAtRestAtOnce([Values(false, true)] bool online)
        {
            scene.SetActive(false);
            Box(new Vector3(30f, 1.5f, -1.3f), new Vector3(10f, 3f, 0.2f));
            PlayerCamera rig = NewRig(online);
            Picture(rig, new Vector3(30f, 0f, 0f), 0.0, 0.0, false, 1f / 60f);
            Assert.That(rig.Camera.transform.position.z, Is.GreaterThan(-1.2f), "the first picture");
            Picture(rig, Vector3.zero, 0.0, 0.0, false, 1f / 60f);
            Assert.That(rig.DrawnLength, Is.EqualTo(PlayerCamera.CAM_DIST).Within(1e-3f), "a new round's place: the whole arm at once");
            Picture(rig, new Vector3(30f, 0f, 0f), 0.0, 0.0, false, 1f / 60f);
            Picture(rig, new Vector3(30f, 0f, 0f), 0.0, 0.0, false, 1f / 60f);
            Assert.That(rig.Camera.transform.position.z, Is.GreaterThan(-1.2f), "and back at the wall");
        }

        [Test]
        public void TheNearerTheCameraTheFewerOfHisPixels()
        {
            PlayerCamera rig = NewRig(false);
            Transform cam = rig.Camera.transform;
            var head = new Vector3(2f, 1.6f, -3f);
            // (another place altogether each time: he is as he should be there at once)
            float Head(float d, bool covers = false)
            {
                rig.Follow(new Vector3(d * 50f, 0f, 0f), PlayerCamera.CAM_HEIGHT, 0.0, 0.0, Stance.Stand, false, 1f / 60f);
                cam.position = head + new Vector3(0f, 0f, -d);
                Assert.That(rig.UpdateFade(head, covers), Is.False, "never gone, at " + d);
                return rig.Own.Share(d - 0.13f);
            }
            Assert.That(Head(3.2f), Is.EqualTo(1f));
            Assert.That(rig.Own.On, Is.False, "far enough: his own materials");
            Assert.That(Head(1.35f), Is.EqualTo(1f), "whole down to a step away");
            float last = 1f;
            for (float d = 1.25f; d > 0.5f; d -= 0.1f)
            {
                float now = Head(d);
                Assert.That(now, Is.LessThanOrEqualTo(last).And.GreaterThanOrEqualTo(Thinning.LEAST - 1e-4f), "at " + d);
                last = now;
            }
            Assert.That(last, Is.EqualTo(Thinning.LEAST).Within(1e-3f));
            Assert.That(Head(0.15f), Is.LessThan(0.05f), "the lens in his head: no view from inside it");
            Assert.That(rig.Own.Share(0.9f), Is.GreaterThan(0.6f), "... but his hands and his gun before it");
            // on the crosshair's line he is thinned there at any distance; not when he is out of the round
            Head(3.2f, true);
            Assert.That(rig.Own.On, Is.True);
            Assert.That(rig.Own.Share(3.1f, 0.05f), Is.EqualTo(Thinning.LEAST).Within(1e-3f));
            Assert.That(rig.Own.Share(3.1f, 0.4f), Is.EqualTo(1f));
            Head(3.2f);                            // (he stands where he stood: no cut any more)
            rig.Scoped = true;
            Assert.That(rig.UpdateFade(head), Is.True, "in the scope: not at all");
            rig.Scoped = false;
            Assert.That(rig.UpdateFade(head), Is.False);
            Assert.That(rig.Own.Share(3.1f), Is.LessThan(0.7f), "out of it: he comes in softly");
        }

        [Test]
        public void OnlyAWallAtTheShoulderBringsHimToTheCrosshair()
        {
            scene.SetActive(false);
            PlayerCamera rig = NewRig(false);
            for (int i = 0; i < 30; i++)
                Picture(rig, Vector3.zero, 0.0, 0.0, i > 15, 1f / 60f);
            for (int i = 0; i < 60; i++)
                Picture(rig, Vector3.zero, 0.0, 0.0, false, 1f / 60f);
            Assert.That(rig.ShoulderIn, Is.False, "in the open");
            Box(new Vector3(0.65f, 1.5f, 0f), new Vector3(0.4f, 3f, 10f));
            Picture(rig, Vector3.zero, 0.0, 0.0, false, 1f / 60f);
            Assert.That(rig.ShoulderIn, Is.True, "a wall at the right shoulder");
        }

        [Test]
        public void APictureAtAWallAllocatesNothing([Values(false, true)] bool online)
        {
            const float dt = 1f / 60f;
            float[][] way = PLACES[0].Way;
            PlayerCamera rig = NewRig(online);
            CharacterModel man = Man();
            void Walk()
            {
                float t = 0f;
                for (int i = 0; i < 170; i++, t += dt)
                {
                    int k = 1;
                    while (k < way.Length - 1 && t > way[k][0])
                        k++;
                    float s = Mathf.Clamp01((t - way[k - 1][0]) / (way[k][0] - way[k - 1][0]));
                    var feet = new Vector3(Mathf.Lerp(way[k - 1][1], way[k][1], s), 0f, -Mathf.Lerp(way[k - 1][2], way[k][2], s));
                    Picture(rig, feet, Yaw(Mathf.Lerp(way[k - 1][3], way[k][3], s)), 0.0, false, dt);
                    man.transform.position = feet;
                    rig.UpdateFade(HeadOf(feet), rig.ShoulderIn, man);
                    man.SetThinned(rig.Own);
                }
            }
            QuietFrame.AllocatesNothing(Walk, "a walk along the walls");
        }

        // ---- a window closed for the camera alone (Game/Bay/BayPanes) ----

        // a wall behind him with an opening from 0.95 to 2.05 m, 1.4 m wide, its two panes in it
        void WallWithAWindow()
        {
            scene.SetActive(false);
            Box(new Vector3(-10.7f, 1.5f, -1.325f), new Vector3(20f, 3f, 0.25f));
            Box(new Vector3(10.7f, 1.5f, -1.325f), new Vector3(20f, 3f, 0.25f));
            Box(new Vector3(0f, 0.475f, -1.325f), new Vector3(1.4f, 0.95f, 0.25f));
            Box(new Vector3(0f, 2.525f, -1.325f), new Vector3(1.4f, 0.95f, 0.25f));
            foreach (float z in new[] { -1.21f, -1.44f })
            {
                BoxCollider pane = Box(new Vector3(0f, 1.5f, z), new Vector3(1.4f, 1.1f, 0.02f)).GetComponent<BoxCollider>();
                pane.isTrigger = true;
                pane.gameObject.layer = PlayerCamera.PANE_LAYER;
            }
            Physics.SyncTransforms();
        }

        [Test]
        public void AWindowBehindHimIsAWallForTheCameraAndForNothingElse([Values(false, true)] bool online)
        {
            WallWithAWindow();
            PlayerCamera rig = NewRig(online);
            for (int i = 0; i < 30; i++)
                Picture(rig, new Vector3(-4f, 0f, 0f), 0.0, 0.0, false, 1f / 60f);
            float wall = rig.DrawnLength;
            Assert.That(wall, Is.InRange(0.7f, 1.2f));
            // along the wall and past the window, at a run, with his back to it
            float least = float.MaxValue, most = 0f, shot = 0f;
            for (float x = -4f; x < 4f; x += 5.6f / 60f)
            {
                Picture(rig, new Vector3(x, 0f, 0f), 0.0, 0.0, false, 1f / 60f);
                least = Mathf.Min(least, rig.DrawnLength);
                most = Mathf.Max(most, rig.DrawnLength);
                shot = Mathf.Max(shot, rig.HitLength);
            }
            TestContext.WriteLine($"the arm from {least:0.00} to {most:0.00} m; the shot's line up to {shot:0.00} m");
            Assert.That(least, Is.GreaterThan(wall - 0.05f));
            Assert.That(most, Is.LessThan(wall + 0.05f), "the lens stays on his side of the wall");
            Assert.That(shot, Is.EqualTo(PlayerCamera.CAM_DIST).Within(1e-3f), "the aim's own arm goes through the window as ever");
            // ... and for one who watches him
            Watch(rig, new Vector3(-PlayerCamera.CAM_SHOULDER, 0f, 0f), 0.0, 1.5f, true, () =>
                Assert.That(rig.Camera.transform.position.z, Is.GreaterThan(-1.2f), "out here with him"));
            Assert.That(rig.DrawnLength, Is.GreaterThanOrEqualTo(PlayerCamera.WATCH_ROOM));
        }

        // ---- nearer behind him who crouches or lies ----

        static void Down(PlayerCamera rig, Stance stance, float s, float dt, double pitch = 0.0, bool ads = false, Action each = null)
        {
            double eyes = FighterMotion.EyeHeight(stance) + 0.02;
            for (int i = 0; i * dt < s - 1e-4f; i++)
            {
                if (!rig.RoomRig)
                    rig.ProcessSpring();
                rig.Follow(Vector3.zero, eyes, 0.0, pitch, stance, ads, dt);
                if (rig.RoomRig)
                    rig.SweepNow();
                each?.Invoke();
            }
        }

        [Test]
        public void WhoCrouchesOrLiesIsSeenFromNearerAlongTheVeryLineOfHisShot([Values(Stance.Crouch, Stance.Prone)] Stance stance,
            [Values(false, true)] bool online)
        {
            scene.SetActive(false);
            PlayerCamera rig = NewRig(online);
            Down(rig, Stance.Stand, 1f, 1f / 60f);
            Assert.That(rig.DrawnLength, Is.EqualTo(PlayerCamera.CAM_DIST).Within(1e-3f));
            Down(rig, stance, 1.5f, 1f / 60f);
            float arm = (float)PlayerCamera.SpringFor(stance == Stance.Prone);
            Assert.That(rig.DrawnLength, Is.EqualTo(stance == Stance.Crouch ? 2.95f : 2.6f).Within(1e-3f));
            // the shot's way is the arm's, as long as ever
            Assert.That(rig.HitLength, Is.EqualTo(arm).Within(1e-3f));
            rig.CameraRay(out Vector3 end, out Vector3 forward);
            Transform lens = rig.Camera.transform;
            Assert.That(Vector3.Distance(lens.position, end), Is.EqualTo(arm - rig.DrawnLength).Within(1e-3f), "only the lens is nearer");
            Assert.That(Vector3.Cross(lens.position - end, forward).magnitude, Is.LessThan(1e-4f), "on the same line");
            Assert.That(Vector3.Angle(lens.forward, forward), Is.LessThan(0.05f));
            // down a sight he is seen as from standing; and up again
            Down(rig, stance, 1.5f, 1f / 60f, 0.0, true);
            Assert.That(rig.DrawnLength, Is.EqualTo((float)PlayerCamera.SpringFor(stance == Stance.Prone, true, false)).Within(1e-3f), "a sight");
            Down(rig, Stance.Stand, 1.5f, 1f / 60f);
            Assert.That(rig.DrawnLength, Is.EqualTo(PlayerCamera.CAM_DIST).Within(1e-3f), "up again");
        }

        [Test]
        public void TheLensIsNearerWithinATenthOfASecond([Values(30, 60, 120)] int pictures)
        {
            scene.SetActive(false);
            PlayerCamera rig = NewRig(false);
            float dt = 1f / pictures, last = PlayerCamera.CAM_DIST, most = 0f, took = 0f, t = 0f;
            Down(rig, Stance.Stand, 1f, dt);
            Down(rig, Stance.Crouch, 0.5f, dt, 0.0, false, () =>
            {
                t += dt;
                most = Mathf.Max(most, last - rig.DrawnLength);
                last = rig.DrawnLength;
                if (took == 0f && PlayerCamera.CAM_DIST - last >= 0.9f * PlayerCamera.CROUCH_NEARER)
                    took = t;
            });
            Assert.That(took, Is.InRange(0.05f, 0.135f), "nine tenths of the way (30 pictures a second: with the fourth)");
            Assert.That(most, Is.LessThan(0.57f * PlayerCamera.CROUCH_NEARER), "no jump");
        }

        [Test]
        public void WithAWallAtHisBackTheCrouchMovesNothing([Values(Stance.Crouch, Stance.Prone)] Stance stance, [Values(false, true)] bool online)
        {
            scene.SetActive(false);
            Box(new Vector3(0f, 4.5f, -1.4f), new Vector3(40f, 9f, 0.4f));
            PlayerCamera rig = NewRig(online);
            Down(rig, Stance.Stand, 1f, 1f / 60f);
            float arm = rig.DrawnLength;
            Assert.That(arm, Is.InRange(0.8f, 1.2f));
            Down(rig, stance, 1f, 1f / 60f, 0.0, false, () => Assert.That(rig.DrawnLength, Is.EqualTo(arm).Within(0.01f)));
            // ... and up again, and down once more for a look down the sight: its arm is shorter by itself
            Down(rig, Stance.Stand, 1f, 1f / 60f, 0.0, false, () => Assert.That(rig.DrawnLength, Is.EqualTo(arm).Within(0.01f)));
            Down(rig, Stance.Stand, 1f, 1f / 60f, 0.0, true, () => Assert.That(rig.DrawnLength, Is.EqualTo(arm).Within(0.03f)));
        }

        [Test]
        public void HisFeetStayInThePicture()
        {
            // crouched, the view 2.45 m behind him: level they stand just over the picture's lower edge, looking down well above it
            scene.SetActive(false);
            foreach ((double pitch, float most) in new[] { (0.0, 0.99f), (-20.0, 0.93f) })
            {
                PlayerCamera rig = NewRig(false);
                Down(rig, Stance.Crouch, 1.5f, 1f / 60f, pitch * Mathf.Deg2Rad);
                Transform lens = rig.Camera.transform;
                Vector3 to = Quaternion.Inverse(lens.rotation) * (Vector3.zero - lens.position);
                float down = 0.5f - 0.5f * to.y / to.z / Mathf.Tan(rig.Camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
                TestContext.WriteLine($"looking {pitch}: his feet at {down:0.000} of the height");
                Assert.That(down, Is.LessThan(most), "looking " + pitch);
            }
        }

        // ---- the view of who watches (PlayerCamera.Out.cs) hangs on the same arm ----

        const float DT = 1f / 30f;
        const double EYE = 1.6;

        // the watched man stands at `feet` and looks along `yaw` (Godot radians) for `s` seconds; every picture of it is asked `each`
        static void Watch(PlayerCamera rig, Vector3 feet, double yaw, float s, bool cut, Action each = null)
        {
            for (int i = 0; i * DT < s; i++)
            {
                rig.Out(feet, EYE, yaw, 0.0, true, cut && i == 0, true, DT);
                each?.Invoke();
            }
        }

        static void SeesHim(PlayerCamera rig, Vector3 feet, string what)
        {
            Vector3 lens = rig.Camera.transform.position, head = feet + Vector3.up * (float)EYE;
            Assert.That(Physics.CheckSphere(lens, 0.06f, Layers.CamMask), Is.False, what + ": the lens is in the open, at " + lens);
            Assert.That(Physics.Linecast(head, lens, Layers.CamMask), Is.False, what + ": nothing between his head and the lens");
        }

        // the most room there is for a ball at his head in any direction that is not steep
        static float Room(Vector3 feet)
        {
            float most = 0f;
            Vector3 from = feet + Vector3.up * (float)EYE;
            for (int a = 0; a < 360; a += 15)
                for (int up = 0; up <= 45; up += 15)
                {
                    Vector3 way = Quaternion.Euler(-up, a, 0f) * Vector3.forward;
                    most = Mathf.Max(most, Physics.SphereCast(from, 0.2f, way, out RaycastHit hit, 4f, Layers.CamMask) ? hit.distance : 4f);
                }
            return most;
        }

        [Test]
        public void TheWatchedManWithHisBackToAWallOrToBagsIsSeenFromFarEnough([Values(false, true)] bool online,
            [Values(2f, 9f)] float high, [Values(0.05f, 0.3f, 1f)] float gap)
        {
            scene.SetActive(false);
            int layer = high < 3f ? Layers.Shield : Layers.World;
            Box(new Vector3(0f, high * 0.5f, -0.4f - gap - 0.2f), new Vector3(high < 3f ? 3.5f : 40f, high, 0.4f), layer);
            PlayerCamera rig = NewRig(online);
            Watch(rig, Vector3.zero, 0.0, 0.01f, true);
            SeesHim(rig, Vector3.zero, "the cut");
            Assert.That(rig.DrawnLength, Is.GreaterThanOrEqualTo(PlayerCamera.WATCH_ROOM), "with the first picture");
            Vector3 at = rig.Camera.transform.position;
            Quaternion turn = rig.Camera.transform.rotation;
            Watch(rig, Vector3.zero, 0.0, 2f, false, () =>
            {
                Assert.That(Vector3.Distance(rig.Camera.transform.position, at), Is.LessThan(0.01f), "then it is still");
                Assert.That(Quaternion.Angle(rig.Camera.transform.rotation, turn), Is.LessThan(0.2f));
            });
        }

        [Test]
        public void TheWatchedManWalksBackToAWallAndTheViewSwingsOverCalmly([Values(30, 60)] int pictures, [Values(false, true)] bool online)
        {
            float dt = 1f / pictures;
            scene.SetActive(false);
            Box(new Vector3(0f, 4.5f, -3f), new Vector3(40f, 9f, 0.4f));
            PlayerCamera rig = NewRig(online);
            Watch(rig, new Vector3(0f, 0f, 4f), 0.0, 0.5f, true);
            Assert.That(rig.DrawnLength, Is.EqualTo(PlayerCamera.CAM_DIST).Within(1e-3f), "room: behind his shoulder");
            Vector3 at = rig.Camera.transform.position;
            Quaternion turn = rig.Camera.transform.rotation;
            float z = 4f, step = 0f, swing = 0f, shut = 0f, longest = 0f;
            for (int i = 0; i * dt < 5f; i++)
            {
                z = Mathf.Max(z - 3.6f * dt, -2.35f);
                var feet = new Vector3(0f, 0f, z);
                rig.Out(feet, EYE, 0.0, 0.0, true, false, true, dt);
                SeesHim(rig, feet, "at " + z);
                step = Mathf.Max(step, Vector3.Distance(rig.Camera.transform.position, at));
                swing = Mathf.Max(swing, Quaternion.Angle(rig.Camera.transform.rotation, turn));
                at = rig.Camera.transform.position;
                turn = rig.Camera.transform.rotation;
                shut = rig.DrawnLength < PlayerCamera.WATCH_ROOM ? shut + dt : 0f;
                longest = Mathf.Max(longest, shut);
            }
            TestContext.WriteLine($"{pictures} pictures a second{(online ? ", online" : "")}: at most {step:0.00} m and {swing:0.0} degrees a picture; nearer than {PlayerCamera.WATCH_ROOM} m for {longest:0.00} s");
            Assert.That(step, Is.LessThan(0.4f), "no jump");
            Assert.That(swing, Is.LessThan(pictures == 30 ? 12f : 6.5f));
            Assert.That(longest, Is.LessThan(0.62f));
            Assert.That(rig.DrawnLength, Is.GreaterThanOrEqualTo(PlayerCamera.WATCH_ROOM));
            // and away from it again: behind his shoulder
            Watch(rig, new Vector3(0f, 0f, 3f), 0.0, 2f, false);
            Assert.That(Vector3.Angle(rig.Camera.transform.forward, Quaternion.Euler(6f, 0f, 0f) * Vector3.forward), Is.LessThan(0.5f), "along his aim again");
        }

        [Test]
        public void AlongARowOfPillarsTheViewDoesNotSwingToAndFro([Values(false, true)] bool online)
        {
            const float Dt = 1f / 60f;
            scene.SetActive(false);
            for (int i = -6; i <= 6; i++)
                Box(new Vector3(i * 2.4f, 1.5f, -1.1f), new Vector3(1.2f, 3f, 0.3f));
            PlayerCamera rig = NewRig(online);
            Watch(rig, new Vector3(-12f, 0f, 0f), 0.0, 0.5f, true);
            Vector3 aim = Quaternion.Euler(6f, 0f, 0f) * Vector3.forward;
            float was = Vector3.Angle(rig.Camera.transform.forward, aim), since = 0f, most = 0f;
            int goes = 0, swings = 0;
            for (float t = 0f; t < 6f; t += Dt)
            {
                rig.Out(new Vector3(-12f + 4f * t, 0f, 0f), EYE, 0.0, 0.0, true, false, true, Dt);
                float off = Vector3.Angle(rig.Camera.transform.forward, aim);
                int now = off > was + 0.1f ? 1 : off < was - 0.1f ? -1 : goes;
                if (now != goes)
                {
                    if (goes > 0)
                        Assert.That(t - since, Is.GreaterThan(0.48f), "it comes back at once, after " + t + " s");
                    goes = now;
                    since = t;
                    swings++;
                }
                was = off;
                most = Mathf.Max(most, off);
            }
            TestContext.WriteLine($"{swings} swings in 6 s, up to {most:0} degrees");
            Assert.That(swings, Is.InRange(1, 3), "it looks past the pillars, and stays there");
        }

        // (Godot's x and z, how high, where to look: the ground's degrees, 0 = +x, 90 = +z)
        static readonly (string Name, float X, float Y, float Z)[] STANDS =
        {
            ("in the open container, at its closed end", -11.6f, 0.12f, -8.7f), ("in its middle", -9.2f, 0.12f, -8.7f),
            ("at its mouth", -6.6f, 0.12f, -8.7f), ("on the ramp", -8.6f, 1.55f, 2.75f),
            ("high on the ramp, under the roof's edge", -7.2f, 2.3f, 2.75f), ("on the container's roof", -5.5f, 2.6f, 0f),
            ("between the crates", -9.9f, 0f, -4f), ("in the corner of the hall", -20.4f, 0f, -11.5f), ("in the gate", -21.3f, 0f, 2.4f),
        };

        [Test]
        public void WhereverTheWatchedManStandsHeIsSeen([Values(false, true)] bool online)
        {
            foreach ((string name, float x, float y, float z) in STANDS)
            {
                var feet = new Vector3(x, y, -z);
                float room = Room(feet);
                for (int a = 0; a < 360; a += 45)
                {
                    PlayerCamera rig = NewRig(online);
                    double yaw = -(90.0 + a) * Math.PI / 180.0;
                    Watch(rig, feet, yaw, 1f, true, () => SeesHim(rig, feet, name + ", looking " + a));
                    TestContext.WriteLine($"{name}, looking {a}: {rig.DrawnLength:0.00} m away (room {room:0.00})");
                    Assert.That(rig.DrawnLength, Is.GreaterThanOrEqualTo(Mathf.Min(PlayerCamera.WATCH_ROOM, room - 0.35f)), name + ", looking " + a);
                    Object.DestroyImmediate(rig.Camera.gameObject);
                }
            }
        }

        [Test]
        public void TheWatchedManGoesRoundACornerAndTheCameraDoesNotGoThroughIt([Values(false, true)] bool online)
        {
            // from behind the open container round its corner, at a run
            PlayerCamera rig = NewRig(online);
            var way = new[] { new Vector3(-5.3f, 0f, 11.4f), new Vector3(-5.3f, 0f, 6.4f), new Vector3(-11f, 0f, 6.4f) };
            Watch(rig, way[0], Math.PI, 0.5f, true);
            for (int leg = 0; leg < 2; leg++)
                for (float t = 0f; t < 1f; t += 5.6f * DT / Vector3.Distance(way[leg], way[leg + 1]))
                {
                    Vector3 feet = Vector3.Lerp(way[leg], way[leg + 1], t);
                    rig.Out(feet, EYE, leg == 0 ? Math.PI : Math.PI * 0.5, 0.0, true, false, true, DT);
                    Assert.That(Physics.CheckSphere(rig.Camera.transform.position, 0.06f, Layers.CamMask), Is.False, "the lens is in the open at " + feet);
                }
        }

        [Test]
        public void AnotherManToWatchIsOneCutAndThenStill([Values(false, true)] bool online)
        {
            PlayerCamera rig = NewRig(online);
            Watch(rig, new Vector3(-9.2f, 0.12f, 8.7f), 0.0, 0.7f, true);
            var other = new Vector3(0f, 0f, 4f);
            Watch(rig, other, 1.2, 0.01f, true);
            Vector3 at = rig.Camera.transform.position;
            Quaternion turn = rig.Camera.transform.rotation;
            Assert.That(rig.DrawnLength, Is.EqualTo(PlayerCamera.CAM_DIST).Within(1e-3f));
            Watch(rig, other, 1.2, 1f, false, () =>
            {
                Assert.That(Vector3.Distance(rig.Camera.transform.position, at), Is.LessThan(1e-3f));
                Assert.That(Quaternion.Angle(rig.Camera.transform.rotation, turn), Is.LessThan(0.01f));
            });
        }

        [Test]
        public void WhoIsNearTheLensIsThinnedAndWholeInOnesOwnViewAgain()
        {
            scene.SetActive(false);
            PlayerCamera rig = NewRig(true);
            CharacterModel Man(Vector3 at)
            {
                var go = new GameObject("CameraAtWallsTests man");
                made.Add(go);
                go.transform.position = at;
                CharacterModel m = CharacterModel.Create(go.transform, "default");
                men.Add(m);
                return m;
            }
            Watch(rig, Vector3.zero, 0.0, 0.1f, true);
            Vector3 lens = rig.Camera.transform.position;
            CharacterModel passes = Man(new Vector3(lens.x, 0f, lens.z + 0.8f)), far = Man(new Vector3(6f, 0f, 6f));
            Material[] own = passes.BodyRenderer.sharedMaterials;
            for (int i = 0; i < 20; i++)
            {
                rig.Out(Vector3.zero, EYE, 0.0, 0.0, true, false, true, DT);
                rig.ThinWatched(passes);
                rig.ThinWatched(far);
            }
            Assert.That(passes.IsThinned, Is.True);
            Assert.That(passes.BodyRenderer.sharedMaterial.shader.name, Is.EqualTo("WolfArena/Thinned"));
            Assert.That(far.IsThinned, Is.False);
            QuietFrame.AllocatesNothing(() =>
            {
                for (int i = 0; i < 30; i++)
                {
                    rig.Out(Vector3.zero, EYE, 0.0, 0.0, true, false, true, DT);
                    rig.ThinWatched(passes);
                    rig.ThinWatched(far);
                }
            }, "a picture of who watches");
            rig.Follow(Vector3.zero, PlayerCamera.CAM_HEIGHT, 0.0, 0.0, Stance.Stand, false, DT);
            Assert.That(rig.OutView, Is.False);
            rig.ThinWatched(passes);
            Assert.That(passes.IsThinned, Is.False);
            Assert.That(passes.BodyRenderer.sharedMaterials, Is.EqualTo(own), "his own materials");
        }
    }
}
