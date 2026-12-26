// Tests only: Assets/WolfArena/Tests/Game.Online/OnlineCameraTests.cs, assembly WolfArena.Game.Online.Tests (PlayMode).
// OnlineCamera, the living player's own view in an online match: the middle of the picture (the crosshair) lies on the
// line the room shoots along. The room's line is Goldens/Match/aim_rig.json, made by the match server's own aimRig
// (Goldens/Match/aim_rig.mjs), for standing, crouched and lying x the hip, a sight and the sniper's scope x the pitch x
// the recoil, in the open, with a wall close behind, at the right shoulder and under a low roof.
// THE EXPECTED DIFFERENCE. The camera's place ALONG that line may differ and changes no shot: behind the pivot the room
// casts one ray and stops CAM_RADIUS + 0.08 m short of the wall, the phone also sweeps the camera's ball (player.gd's
// SpringArm3D, in steps of 1/256 of the arm), which a wall or a floor met at a slant stops sooner. So the phone's camera
// is never behind the room's, and with nothing near, and at a wall met squarely, it is in the same place.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game.World;
using WolfArena.Net.Protocol.Match;
using WolfArena.Net.Protocol.Tests.Match;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Online.Tests
{
    public class OnlineCameraTests
    {
        const double Deg = Math.PI / 180.0;
        const float Frame = 1f / 60f;

        readonly OtherColliders others = new OtherColliders();
        GameObject scene;
        OnlineCamera eye;

        [SetUp]
        public void ACameraOfItsOwn()
        {
            Services.Reset();
            others.PutAside();
            scene = new GameObject("Online camera (test)");
            eye = scene.AddComponent<OnlineCamera>();
            eye.enabled = false;                    // (the tests step it)
            var view = new GameObject("view (test)", typeof(Camera));
            view.transform.SetParent(scene.transform, false);
            eye.ViewCamera = view.GetComponent<Camera>();
        }

        [TearDown]
        public void NothingLeft()
        {
            Object.DestroyImmediate(scene);
            others.PutBack();
            Services.Reset();
        }

        // ------------------------------------------------------------------ the room's line

        static double D(object o) => Convert.ToDouble(o, CultureInfo.InvariantCulture);

        // the golden's columns
        static class Col
        {
            public const int World = 0, Stance = 1, Gun = 2, Ads = 3, X = 4, Yaw = 7, Pitch = 8, RecoilPitch = 9, RecoilYaw = 10,
                Camera = 11, Dir = 17, Scoped = 20;
        }

        // the golden's boxes of world `w` as the map's colliders (Godot's space to Unity's: Z mirrored)
        GameObject Build(Dictionary<string, object> world)
        {
            var root = new GameObject((string)world["name"]);
            root.transform.SetParent(scene.transform, false);
            foreach (object b in MatchVectors.Arr(world["boxes"]))
            {
                var v = MatchVectors.Arr(b);
                var box = new GameObject("box", typeof(BoxCollider)) { layer = Layers.World };
                box.transform.SetParent(root.transform, false);
                box.transform.position = new Vector3((float)D(v[0]), (float)D(v[1]), -(float)D(v[2]));
                box.GetComponent<BoxCollider>().size = new Vector3((float)D(v[3]), (float)D(v[4]), (float)D(v[5])) * 2f;
            }
            Physics.SyncTransforms();
            return root;
        }

        [Test]
        public void TheCrosshairLiesOnTheLineTheRoomShootsAlong()
        {
            var golden = MatchVectors.Obj(MatchVectors.Load("aim_rig.json"));
            var worlds = MatchVectors.Arr(golden["worlds"]);
            Assert.That(PlayerCamera.PITCH_MIN, Is.EqualTo((float)D(golden["pitch_min"])));
            Assert.That(PlayerCamera.PITCH_MAX, Is.EqualTo((float)D(golden["pitch_max"])));
            GameObject built = null;
            int at = -1, rows = 0, nearer = 0;
            double worstOff = 0, worstTurn = 0;
            foreach (object o in MatchVectors.Arr(golden["rows"]))
            {
                var r = MatchVectors.Arr(o);
                int world = (int)D(r[Col.World]);
                if (world != at)
                {
                    if (built != null) Object.DestroyImmediate(built);
                    built = Build(MatchVectors.Obj(worlds[world]));
                    at = world;
                }
                var stance = (MatchStance)(int)D(r[Col.Stance]);
                OnlineGun gun = OnlineGuns.Of((int)D(r[Col.Gun]));
                bool ads = D(r[Col.Ads]) > 0;
                string what = (string)MatchVectors.Obj(worlds[world])["name"] + ", " + stance + ", " + gun.Name + (ads ? " aiming" : " from the hip")
                    + ", yaw " + D(r[Col.Yaw]).ToString(CultureInfo.InvariantCulture) + ", pitch " + D(r[Col.Pitch]).ToString(CultureInfo.InvariantCulture)
                    + ", recoil " + D(r[Col.RecoilPitch]).ToString(CultureInfo.InvariantCulture);
                eye.Cut();
                eye.Show(new GVec3((float)D(r[Col.X]), (float)D(r[Col.X + 1]), (float)D(r[Col.X + 2])), stance, D(r[Col.Yaw]) * Deg, D(r[Col.Pitch]) * Deg,
                    D(r[Col.RecoilYaw]) * Deg, D(r[Col.RecoilPitch]) * Deg, ads, gun, Frame);
                Transform cam = eye.ViewCamera.transform;
                Vector3 stands = cam.position;
                Assert.That(eye.Rig.Sighted, Is.EqualTo(ads && gun.Scope2x), what);
                if (eye.Rig.Sighted)
                {
                    // (a 2x sight's picture is taken at the gun, further along the line; the aim's own camera is where the room has it)
                    eye.Rig.CameraRay(out Vector3 aims, out _);
                    Assert.That(Vector3.Cross(cam.position - aims, cam.forward).magnitude, Is.LessThan(0.001f), what + ": beside the aim's line");
                    Assert.That(eye.Rig.DrawnLength, Is.LessThan(PlayerCamera.SCOPE_DIST + 0.001f), what);
                    stands = aims;
                }
                var room = new Vector3((float)D(r[Col.Camera]), (float)D(r[Col.Camera + 1]), -(float)D(r[Col.Camera + 2]));
                var line = new Vector3((float)D(r[Col.Dir]), (float)D(r[Col.Dir + 1]), -(float)D(r[Col.Dir + 2]));
                // the crosshair's line passes where the room's does (1 mm), along it (0.2 mrad: 1 cm at 50 m)
                Vector3 d = stands - room;
                float ahead = Vector3.Dot(d, line);
                double off = (d - line * ahead).magnitude, turn = Vector3.Cross(cam.forward, line).magnitude;
                worstOff = Math.Max(worstOff, off);
                worstTurn = Math.Max(worstTurn, turn);
                Assert.That(off, Is.LessThan(0.001), what + ": the crosshair's line passes " + off + " m beside the room's");
                Assert.That(turn, Is.LessThan(2e-4), what + ": the view's turn");
                Assert.That(Vector3.Dot(cam.forward, line), Is.GreaterThan(0f), what);
                // never behind the room's camera; the same place in the open and at a wall met squarely, but for the step nearer behind
                // one who crouches or lies
                Assert.That(ahead, Is.GreaterThan(-0.001f), what + ": behind the room's camera");
                float low = ads ? 0f : stance == MatchStance.Crouch ? PlayerCamera.CROUCH_NEARER : stance == MatchStance.Prone ? PlayerCamera.PRONE_NEARER : 0f;
                if (ahead > low + 0.02f)
                    nearer++;
                bool square = D(r[Col.Yaw]) == 0 && D(r[Col.Pitch]) == 0 && D(r[Col.RecoilPitch]) == 0;
                if (square)
                    Assert.That(ahead, Is.LessThan(low + 0.02f), what + ": the same place");
                if (square && (string)MatchVectors.Obj(worlds[world])["name"] == "open")
                    Assert.That(ahead, Is.EqualTo(low).Within(0.001f), what + ": nearer by his stance's step");
                Assert.That(eye.Rig.Scoped, Is.EqualTo(D(r[Col.Scoped]) > 0), what);
                Assert.That(eye.ViewCamera.fieldOfView, Is.EqualTo((float)(ads ? PlayerCamera.SightFov(gun.AdsFov) : PlayerCamera.HipFov)).Within(1e-3f),
                    what + ": the zoom");
                rows++;
            }
            Assert.That(rows, Is.EqualTo(2160));
            TestContext.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "{0} cases: at most {1:0.0000} m beside the room's line and {2:0.000000} rad off it; {3} with the camera nearer (a slanted wall or floor)",
                rows, worstOff, worstTurn, nearer));
        }

        /// The same on the phone's own CARGO CAGE (MapBuilder's colliders) with shield walls up (ShieldWall's), where a fighter
        /// gets to: Goldens/Match/aim_rig_map.json, the room's rig on the room's map. A collider one of the two has and the
        /// other has not, or one that stands elsewhere, pulls the crosshair off the shot's line here.
        [Test]
        public void OnTheMapsOwnWallsTheCrosshairLiesOnTheRoomsLineToo()
        {
            var golden = MatchVectors.Obj(MatchVectors.Load("aim_rig_map.json"));
            var map = new MapBuilder();
            map.Build(scene.transform);
            map.SetBarriers(false);
            try
            {
                // (ShieldWall.Place; its movement world is of an assembly these tests do not name)
                MethodInfo place = typeof(ShieldWall).GetMethod("Place");
                object motion = Activator.CreateInstance(place.GetParameters()[1].ParameterType);
                foreach (object o in MatchVectors.Arr(golden["walls"]))
                {
                    var w = MatchVectors.Arr(o);
                    double yaw = D(w[3]);
                    place.Invoke(null, new[] { scene.transform, motion, new Vector3((float)D(w[0]), (float)D(w[1]), -(float)D(w[2])),
                        GodotSpace.ToUnity(new GVec3((float)-Math.Sin(yaw), 0f, (float)-Math.Cos(yaw))) });
                }
                Physics.SyncTransforms();
                int rows = 0, pulled = 0, off = 0;
                double worstOff = 0, worstTurn = 0;
                string worst = "";
                foreach (object o in MatchVectors.Arr(golden["rows"]))
                {
                    var r = MatchVectors.Arr(o);
                    OnlineGun gun = OnlineGuns.Of((int)D(r[1]));
                    eye.Cut();
                    eye.Show(new GVec3((float)D(r[3]), (float)D(r[4]), (float)D(r[5])), (MatchStance)(int)D(r[0]), D(r[6]) * Deg, D(r[7]) * Deg,
                        D(r[9]) * Deg, D(r[8]) * Deg, D(r[2]) > 0, gun, Frame);
                    Transform cam = eye.ViewCamera.transform;
                    var room = new Vector3((float)D(r[10]), (float)D(r[11]), -(float)D(r[12]));
                    var line = new Vector3((float)D(r[13]), (float)D(r[14]), -(float)D(r[15]));
                    Vector3 d = cam.position - room;
                    float ahead = Vector3.Dot(d, line);
                    double beside = (d - line * ahead).magnitude;
                    worstTurn = Math.Max(worstTurn, Vector3.Cross(cam.forward, line).magnitude);
                    if (beside > worstOff)
                    {
                        worstOff = beside;
                        worst = "row " + rows + " (" + string.Join(", ", r.ConvertAll(v => D(v).ToString(CultureInfo.InvariantCulture))) + ")";
                    }
                    if (beside > 0.002)
                        off++;
                    if (D(r[16]) < 0.999)
                        pulled++;
                    Assert.That(ahead, Is.GreaterThan(-0.002f), "row " + rows + ": behind the room's camera, in a wall");
                    rows++;
                }
                string all = string.Format(CultureInfo.InvariantCulture, "{0} places, a wall at the shoulder in {1}: at most {2:0.0000} m beside the "
                    + "room's line and {3:0.000000} rad off it, {4} over 2 mm; the worst: {5}", rows, pulled, worstOff, worstTurn, off, worst);
                TestContext.WriteLine(all);
                Assert.That(rows, Is.EqualTo(1500));
                Assert.That(pulled, Is.GreaterThan(200));
                Assert.That(worstOff, Is.LessThan(0.002), all);
                Assert.That(worstTurn, Is.LessThan(2e-4), all);
            }
            finally
            {
                map.Dispose();
            }
        }

        /// While a man crouches, lies down or gets up again his eye is on its way: the phone's own count of it is the room's,
        /// and at every tick of it the crosshair and the line the phone draws his shot along both lie on the room's line.
        [Test]
        public void ThroughAChangeOfTheStanceTheCrosshairAndTheShotStayOnTheRoomsLine()
        {
            var golden = MatchVectors.Obj(MatchVectors.Load("aim_rig.json"));
            GameObject built = Build(MatchVectors.Obj(MatchVectors.Arr(golden["worlds"])[0]));
            var state = new FighterMotionState();
            double worst = 0, worstShot = 0, worstEye = 0;
            int rows = 0;
            foreach (object o in MatchVectors.Arr(golden["changes"]))
            {
                var r = MatchVectors.Arr(o);
                OnlineGun gun = OnlineGuns.Of((int)D(r[0]));
                bool ads = D(r[1]) > 0;
                var stance = (MatchStance)(int)D(r[3]);
                int tick = (int)D(r[4]);
                var feet = new GVec3((float)D(r[6]), (float)D(r[7]), (float)D(r[8]));
                double yaw = D(r[9]) * Deg, pitch = D(r[10]) * Deg;
                if (tick == 1)
                {
                    if ((int)D(r[2]) == 0 && stance == MatchStance.Crouch)
                        state.Eye = FighterMotion.EYE_HEIGHT;      // (the next man: he has only stood so far; else the eye goes on from the change before)
                    state.Stance = (Stance)(int)stance;
                    eye.Cut();
                }
                FighterMotion.EaseEye(ref state);
                worstEye = Math.Max(worstEye, Math.Abs(state.Eye - D(r[5])));
                eye.Show(feet, state.Eye, stance, yaw, pitch, 0, 0, ads, gun, tick == 1 ? Frame : 0.5f);
                Transform cam = eye.ViewCamera.transform;
                var room = new Vector3((float)D(r[11]), (float)D(r[12]), -(float)D(r[13]));
                var line = new Vector3((float)D(r[17]), (float)D(r[18]), -(float)D(r[19]));
                worst = Math.Max(worst, Beside(cam.position - room, line));
                Assert.That(Vector3.Angle(cam.forward, line), Is.LessThan(0.05f));
                var shot = new MatchShotLine { At = feet, Eye = state.Eye, Yaw = yaw, Pitch = pitch, Ads = ads };
                Assert.That(eye.ShotLine(in shot, out Vector3 from, out Vector3 along), Is.True);
                worstShot = Math.Max(worstShot, Beside(from - room, line));
                Assert.That(Vector3.Angle(along, line), Is.LessThan(0.05f));
                rows++;
            }
            Object.DestroyImmediate(built);
            Assert.That(rows, Is.EqualTo(3 * 2 * 6 * 30));
            Assert.That(worstEye, Is.LessThan(2e-6), "the eye's height itself");
            Assert.That(worst, Is.LessThan(0.01), "the crosshair beside the room's line (m)");
            Assert.That(worstShot, Is.LessThan(0.01), "the phone's own shot beside it (m)");
        }

        static double Beside(Vector3 d, Vector3 line) => (d - line * Vector3.Dot(d, line)).magnitude;

        // ------------------------------------------------------------------ the frame

        [Test]
        public void AStanceAndASightEaseInAndACutStandsThereAtOnce()
        {
            GVec3 feet = new GVec3(3f, 0f, -4f);
            OnlineGun sniper = OnlineGuns.Of("sniper");
            eye.Show(feet, MatchStance.Stand, 0, 0, 0, 0, false, sniper, Frame);
            Transform cam = eye.ViewCamera.transform;
            Assert.That(cam.position.y, Is.EqualTo(1.62f).Within(1e-4f), "the first frame: at rest at once");
            eye.Show(feet, 1.45, MatchStance.Crouch, 0, 0, 0, 0, false, sniper, Frame);
            Assert.That(cam.position.y, Is.EqualTo(1.67f).Within(1e-4f), "as high as the eye is on its way down (MatchOwnFighter.Eye), at once");
            for (int i = 0; i < 60; i++)
                eye.Show(feet, MatchStance.Crouch, 0, 0, 0, 0, true, sniper, Frame);
            Assert.That(cam.position.y, Is.EqualTo(1.14f).Within(1e-3f), "the crouched eye, through the scope");
            Assert.That(eye.ViewCamera.fieldOfView, Is.EqualTo(12f).Within(0.01f), "zoomed in");
            Assert.That(Vector3.Distance(cam.position, new Vector3(3f, 1.14f, 4f)), Is.LessThan(0.06f), "first person");
            eye.Show(feet, MatchStance.Stand, 0, 0, 0, 0, false, sniper, Frame);
            Assert.That(eye.ViewCamera.fieldOfView, Is.InRange(15f, 40f), "and out again smoothly");
            eye.Cut();
            eye.Show(new GVec3(10f, 0f, 0f), MatchStance.Stand, 0, 0, 0, 0, false, sniper, Frame);
            Assert.That(Vector3.Distance(cam.position, new Vector3(10.48f, 1.62f, -3f)), Is.LessThan(1e-3f), "a cut: at once");
            Assert.That(eye.ViewCamera.fieldOfView, Is.EqualTo(60f).Within(1e-3f));
        }

        // A match on the loopback room (MatchSessionTests): the view follows the session's own fighter, the wish's aim, the
        // free look round it and YOUR STATE's stance.
        [UnityTest]
        public IEnumerator TheViewFollowsTheOwnFighterTheAimTheFreeLookAndTheStance()
        {
            double now = 0;
            var net = new LoopbackNet();
            var room = new LoopbackRoom(net) { StartOnReady = true };
            var session = scene.AddComponent<MatchSession>();
            session.Clock = () => now;
            session.AllowLocalWs = true;
            session.Predict = false;
            var controls = scene.AddComponent<MatchControls>();
            controls.Session = session;
            controls.ViewCamera = eye.ViewCamera;
            eye.Session = session;
            eye.Controls = controls;
            eye.enabled = true;
            Transform cam = eye.ViewCamera.transform;
            cam.position = new Vector3(0f, 50f, 0f);
            yield return null;
            Assert.That(cam.position.y, Is.EqualTo(50f), "nothing before YOUR STATE");
            Assert.That(session.Begin(net, LoopbackRoom.Url, LoopbackRoom.Ticket), Is.EqualTo(MatchConnect.Ok));
            session.Ready(true);
            for (int i = 0; i < 120; i++)
            {
                now += 1000.0 / 60;
                room.Pump(now);
                yield return null;
            }
            MatchOwnFighter own = session.Client.Own;
            Assert.That(own.Has, Is.True);
            session.Wish.Yaw = 0.7;
            session.Wish.Pitch = -0.2;
            yield return null;
            AtRest(cam, own, 1.60, 0.7, -0.2);

            // the eye button's free look turns this view and not the aim, and eases back once it is let go
            controls.StartFreeLook();
            controls.AddFreeLook(new Vector2(-300f, 60f), 1080f);
            float round = controls.FreeYaw, down = controls.FreePitch;
            Assert.That(round, Is.GreaterThan(0.3f));
            Assert.That(down, Is.LessThan(-0.02f));
            yield return null;
            AtRest(cam, own, 1.60, 0.7 + round, -0.2 + down);
            Assert.That(session.Wish.Yaw, Is.EqualTo(0.7), "the aim stays");
            controls.EndFreeLook();
            float until = Time.realtimeSinceStartup + 20f;      // (it eases by the frames' real time, and a frame here may be of any length)
            while (Mathf.Abs(controls.FreeYaw) > 1e-5f && Time.realtimeSinceStartup < until)
                yield return null;
            yield return null;
            AtRest(cam, own, 1.60, 0.7, -0.2);

            room.MeStance = MatchStance.Crouch;
            for (int i = 0; i < 90; i++)
            {
                now += 1000.0 / 60;
                room.Pump(now);
                yield return null;
            }
            Assert.That(own.Stance, Is.EqualTo(MatchStance.Crouch));
            eye.Step(10f);
            AtRest(cam, own, 1.12, 0.7, -0.2, PlayerCamera.CROUCH_NEARER);
        }

        // The room's recoil on the view: YOUR STATE's word for it, smoothed, on top of the aim; the shake of the own shots and
        // of a blast, drawn only and gone in a moment.
        [UnityTest]
        public IEnumerator TheRoomsRecoilTurnsTheViewAndAShotAndABlastShakeIt()
        {
            double now = 0;
            var net = new LoopbackNet();
            var room = new LoopbackRoom(net) { StartOnReady = true };
            var session = scene.AddComponent<MatchSession>();
            session.Clock = () => now;
            session.AllowLocalWs = true;
            session.Predict = false;
            var controls = scene.AddComponent<MatchControls>();
            controls.Session = session;
            controls.ViewCamera = eye.ViewCamera;
            eye.Session = session;
            eye.Controls = controls;
            Assert.That(controls.Eye, Is.SameAs(eye));
            Assert.That(eye.AimLine(out _, out _), Is.False, "no view yet");
            Transform cam = eye.ViewCamera.transform;
            Assert.That(session.Begin(net, LoopbackRoom.Url, LoopbackRoom.Ticket), Is.EqualTo(MatchConnect.Ok));
            session.Ready(true);
            for (int i = 0; i < 90; i++)
            {
                now += 1000.0 / 60;
                room.Pump(now);
                yield return null;
            }
            session.Wish.Yaw = -Math.PI / 2;
            session.Wish.Pitch = 0.1;
            MatchOwnFighter own = session.Client.Own;
            eye.Step(Frame);
            AtRest(cam, own, 1.60, -Math.PI / 2, 0.1);

            MatchSelf kicked = own.Me;
            kicked.RecoilPitchDeg = 2.5;
            kicked.RecoilYawDeg = -0.4;
            own.OnSnapshot(in kicked, now);
            eye.Step(Frame);
            AtRest(cam, own, 1.60, -Math.PI / 2, 0.1);
            own.Advance(now + MatchOwnFighter.RecoilSmoothMs / 2);
            eye.Step(Frame);
            AtRest(cam, own, 1.60, -Math.PI / 2 - 0.2 * Deg, 0.1 + 1.25 * Deg);
            own.Advance(now + MatchOwnFighter.RecoilSmoothMs);
            // the assist's line of this moment is the one the frame then draws
            Assert.That(eye.AimLine(out Vector3 from, out Vector3 along), Is.True);
            eye.Step(Frame);
            AtRest(cam, own, 1.60, -Math.PI / 2 - 0.4 * Deg, 0.1 + 2.5 * Deg);
            Assert.That(Vector3.Angle(along, cam.forward), Is.LessThan(0.01f));
            Assert.That(Vector3.Cross(from - cam.position, along).magnitude, Is.LessThan(0.001f));
            Assert.That(session.Wish.Pitch, Is.EqualTo(0.1), "the aim is sent as it was");

            // the shotgun's shot, the rifle's, and no more than 0.7 of them; a blast 5 m away, one 30 m away
            Assert.That(eye.Shake, Is.EqualTo(0));
            controls.OwnShot(MatchProtocol.WeaponIds.IndexOf("sg"), 1.0);
            Assert.That(eye.Shake, Is.EqualTo(0.35).Within(1e-9));
            controls.OwnShot(MatchProtocol.WeaponIds.IndexOf("ar"), 1.1);
            Assert.That(eye.Shake, Is.EqualTo(0.45).Within(1e-9));
            for (int i = 0; i < 4; i++)
                controls.OwnShot(MatchProtocol.WeaponIds.IndexOf("ar"), 1.2);
            Assert.That(eye.Shake, Is.EqualTo(0.7).Within(1e-9));
            var boom = new MatchBoom { X = own.X + 30, Y = own.Y, Z = own.Z };
            eye.TellBoom(in boom);
            Assert.That(eye.Shake, Is.EqualTo(0.7).Within(1e-9), "too far");
            boom.X = own.X + 5;
            eye.TellBoom(in boom);
            Assert.That(eye.Shake, Is.EqualTo(1.5).Within(1e-9), "0.8 more, 1.5 at most");
            double pitch = session.Wish.Pitch;          // (the shots' own share of the kick is in the aim)
            float most = 0f;
            for (int i = 0; i < 30; i++)
            {
                eye.Step(Frame);
                most = Mathf.Max(most, Vector3.Angle(cam.forward, Forward(-Math.PI / 2 - 0.4 * Deg, pitch + 2.5 * Deg)));
            }
            Assert.That(most, Is.InRange(0.02f, 0.64f), "up to 0.3 of it each way");
            for (int i = 0; i < 10; i++)
                eye.Step(Frame);
            Assert.That(eye.Shake, Is.EqualTo(0), "gone 0.6 s later");
            AtRest(cam, own, 1.60, -Math.PI / 2 - 0.4 * Deg, pitch + 2.5 * Deg);
        }

        // A running fighter on a screen of 120 Hz: the view and the place the own model is drawn at move in every frame, by
        // the time that passed (MatchOwnFighterBetweenTicksTests has the rules; here the game's own components and order).
        [UnityTest]
        public IEnumerator TheViewMovesInEveryFrameBetweenTwoInputTicks()
        {
            double now = 0;
            var net = new LoopbackNet();
            var room = new LoopbackRoom(net) { StartOnReady = true };
            var session = scene.AddComponent<MatchSession>();
            session.Clock = () => now;
            session.AllowLocalWs = true;
            eye.Session = session;
            eye.enabled = true;
            Transform cam = eye.ViewCamera.transform;
            Assert.That(session.Begin(net, LoopbackRoom.Url, LoopbackRoom.Ticket), Is.EqualTo(MatchConnect.Ok));
            session.Ready(true);
            int still = 0, moved = 0, whole = 0;
            var drawn = scene.AddComponent<AfterTheView>();
            drawn.Session = session;
            double truth = double.NaN;
            Vector3 at = Vector3.zero;
            for (int i = 0; i < 480; i++)
            {
                now += 1000.0 / 120;
                room.Pump(now);
                session.Wish.MoveY = room.Phase == MatchPhase.Fight ? 1 : 0;
                session.Wish.Yaw = -Math.PI / 2;    // (out of the spawn room into the map, its barrier down)
                yield return null;
                MatchOwnFighter own = session.Client.Own;
                if (!own.Predicted || own.Vx < 0.5)
                {
                    at = Vector3.zero;
                    truth = double.NaN;
                    continue;
                }
                if (at != Vector3.zero)
                {
                    if (Vector3.Distance(cam.position, at) < 0.001f) still++;
                    else moved++;
                    if (own.TruthX == truth) whole++;
                }
                at = cam.position;
                truth = own.TruthX;
            }
            TestContext.WriteLine(moved + " frames moved, " + still + " stood still; no new input tick in " + whole);
            Assert.That(moved, Is.GreaterThan(20));
            Assert.That(whole, Is.GreaterThan(moved / 3), "every other frame of a 120 Hz screen has no input tick");
            Assert.That(still, Is.LessThanOrEqualTo(1));
            Assert.That(drawn.Differs, Is.EqualTo(0), "the model's place is the view's");
        }

        // whoever draws the own fighter (OnlineFighters' order) reads the place the view then stands at
        [DefaultExecutionOrder(20)]
        sealed class AfterTheView : MonoBehaviour
        {
            public MatchSession Session;
            public int Differs;
            double x;

            void Update()
            {
                if (Session.Client != null) x = Session.Client.Own.X;
            }

            void LateUpdate()
            {
                if (Session.Client != null && Session.Client.Own.X != x) Differs++;
            }
        }

        // the hip's view at rest: over the fighter's feet, `eyes` up, 0.48 to the right and 3 back, higher over his eyes and `nearer` less where he is low
        static void AtRest(Transform cam, MatchOwnFighter own, double eyes, double yaw, double pitch, float nearer = 0f)
        {
            Vector3 forward = Forward(yaw, pitch);
            var right = new Vector3((float)Math.Cos(yaw), 0f, (float)Math.Sin(yaw));
            Vector3 up = Vector3.Cross(forward, right);
            Vector3 want = new Vector3((float)own.X, (float)(own.Y + eyes + 0.02), -(float)own.Z) + right * 0.48f
                + up * (float)PlayerCamera.Raise(eyes) - forward * (3f - nearer);
            Assert.That(Vector3.Distance(cam.position, want), Is.LessThan(0.002f), cam.position.ToString("F4") + ", not " + want.ToString("F4"));
            Assert.That(Vector3.Angle(cam.forward, forward), Is.LessThan(0.02f));
        }

        // the aim's forward (Godot's radians), Unity space
        static Vector3 Forward(double yaw, double pitch) =>
            new Vector3((float)(-Math.Sin(yaw) * Math.Cos(pitch)), (float)Math.Sin(pitch), (float)(Math.Cos(yaw) * Math.Cos(pitch)));

        [Test]
        public void AFrameAllocatesNothing()
        {
            Build(MatchVectors.Obj(MatchVectors.Arr(MatchVectors.Obj(MatchVectors.Load("aim_rig.json"))["worlds"])[1]));
            OnlineGun gun = OnlineGuns.Of("ar");
            for (int i = 0; i < 3; i++)
                eye.Show(new GVec3(0f, 0f, 0f), MatchStance.Stand, 0.1, 0.1, 0, 0, true, gun, Frame);
            QuietFrame.AllocatesNothing(() =>
            {
                eye.Show(new GVec3(0.1f, 0f, 0f), MatchStance.Crouch, 0.2, 0.1, 0.01, 0.02, false, gun, Frame);
                eye.Show(new GVec3(0f, 0f, 0f), MatchStance.Stand, 0.1, 0.1, 0, 0, true, gun, Frame);
            }, "a frame that crouches out of the aim, and one back");
        }
    }
}
