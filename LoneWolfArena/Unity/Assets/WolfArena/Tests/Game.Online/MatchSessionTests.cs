// unet lane, tests only: Assets/WolfArena/Tests/Game.Online/MatchSessionTests.cs, assembly WolfArena.Game.Online.Tests
// (PlayMode). MatchSession (STEP 3b) in the engine's own loop against the loopback room (Tests/Net.Protocol/Match:
// MatchLoopback.cs, and MatchLoopbackRoom.cs with its stand-in match), one engine frame for each of the room's at 60 FPS,
// on the test's clock: the join (HELLO, then WELCOME, ROSTER, ROUND and a snapshot) and READY in the LOBBY starting round
// 1, one session frame (Update) per engine frame; the room's spawn resetting the player's input as fighter.gd
// reset_for_round does (the aim to spawn_a_yaw with pitch 0, the ADS, sprint and FIRE held in the lobby let go, standing,
// the gun in hand) and saying so once (RoundReset), and the own capsule standing there facing it, DEEP_BLUE, from the very
// first picture of the new place on, in every round; the enemy's
// capsule, RUST, where the client draws it (the room's path at the render time) facing its yaw; the stick moving the
// fighter on the room and the capsule following each frame, settled on YOUR STATE once it stops; an enemy the room stops
// sending gone from the screen, back when it is sent again; a frag in the air as grenade.gd's model (the GLB's own
// meshes where Godot shows them: Goldens/World/glb_dump.json), gone with its last snapshot, or its olive 0.07 m ball
// when the model is missing; the scene's end closing the socket with no LEAVE; every stance's capsule the body of
// Goldens/Match/motion_vectors.json (body.stances: radius, height, the centre at collider_y), the player's and the
// enemy's; a new match hiding everything of the one before until its room speaks; a frame's drawing allocating nothing.
// Nothing here leaves the machine: the loopback is in memory (no socket, no live server).
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Net.Protocol.Match;
using WolfArena.Net.Protocol.Tests.Match;

namespace WolfArena.Game.Online.Tests
{
    public class MatchSessionTests
    {
        const double FrameMs = 1000.0 / 60;

        // map_builder.gd's colours, as the session draws them, and grenade.gd's fallback ball's
        static readonly Color DeepBlue = new Color32(0x2c, 0x5a, 0xa6, 0xff);
        static readonly Color Rust = new Color32(0xa6, 0x3f, 0x2c, 0xff);
        static readonly Color Olive = new Color(0.25f, 0.3f, 0.2f, 1f);

        // Goldens/World/glb_dump.json as JsonUtility reads what is needed here (make_glb_dump.gd explains each field)
        [Serializable]
        public sealed class GlbDump
        {
            public GlbSurface[] surfaces;
        }

        [Serializable]
        public sealed class GlbSurface
        {
            public string file;
            public double[] aabb;           // position x, y, z, then size x, y, z: Godot's model space, metres
        }

        double now;
        LoopbackNet net;
        LoopbackRoom room;
        MatchSession session;

        [SetUp]
        public void ASessionAndARoomOnTheLoopback()
        {
            now = 0;
            net = new LoopbackNet();
            room = new LoopbackRoom(net) { StartOnReady = true };
            session = new GameObject("Match session (test)").AddComponent<MatchSession>();
            session.Clock = () => now;
            session.AllowLocalWs = true;
            // the loopback room's run is a stand-in of its own (LoopbackRoom.RunSpeed at once, no map): the capsule is
            // drawn on its YOUR STATE as it is (the prediction, the room's own step on the map, is
            // MatchPredictionGoldenTests' and MatchOwnFighterPredictionTests')
            session.Predict = false;
        }

        [Test]
        public void TheGamesSessionPredictsThePlayersOwnFighterOnTheMap()
        {
            var fresh = new GameObject("Match session (predicting)").AddComponent<MatchSession>();
            try
            {
                Assert.That(fresh.Predict, Is.True, "the game's default");
                Assert.That(fresh.Begin(new LoopbackNet(), "", ""), Is.EqualTo(MatchConnect.BadUrl));
                MatchPrediction p = fresh.Client.Own.Prediction;
                Assert.That(p, Is.Not.Null, "the own fighter is predicted");
                Assert.That(p.OnTheMap, Is.True);
                Assert.That(p.Predicting, Is.False, "nothing to predict from yet");
                Assert.That(session.Begin(new LoopbackNet(), "", ""), Is.EqualTo(MatchConnect.BadUrl));
                Assert.That(session.Client.Own.Prediction, Is.Null, "a test's session that turned it off");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(fresh.gameObject);
            }
        }

        [TearDown]
        public void NoSessionLeft()
        {
            if (session != null) UnityEngine.Object.DestroyImmediate(session.gameObject);
        }

        /// Engine frames at 60 FPS for `ms` of the test's clock: the room's loop at the frame's time, then the engine's
        /// frame (the session's Update at that same time), then `each`.
        IEnumerator Run(double ms, Action each = null)
        {
            int frames = (int)Math.Round(ms / FrameMs);
            for (int i = 0; i < frames; i++)
            {
                now += FrameMs;
                room.Pump(now);
                yield return null;
                each?.Invoke();
            }
        }

        static void Near(Vector3 actual, Vector3 expected, float within, string what)
        {
            Assert.That(Vector3.Distance(actual, expected), Is.LessThanOrEqualTo(within),
                what + ": " + actual.ToString("F5") + ", not " + expected.ToString("F5"));
        }

        static Vector3 Feet(double x, double y, double z) => GodotSpace.ToUnity(new GVec3((float)x, (float)y, (float)z));

        // the colour a capsule is drawn with, against the same colour through the same material path (the project's
        // colour space converts both alike)
        static void Drawn(Transform t, Color colour, string what)
        {
            Material reference = Greybox.NewMaterial("reference", colour, true);
            try
            {
                Color want = reference.GetColor("_BaseColor");
                Color got = t.GetComponent<MeshRenderer>().sharedMaterial.GetColor("_BaseColor");
                Assert.That(Mathf.Abs(got.r - want.r) + Mathf.Abs(got.g - want.g) + Mathf.Abs(got.b - want.b), Is.LessThan(1e-4f), what);
            }
            finally
            {
                UnityEngine.Object.Destroy(reference);
            }
        }

        // grenade.gd's MODEL drawn at a frag's place: the imported GLB's own meshes under it, turned by GlbTurn, on the
        // World layer with no collider, and where Godot shows it: grenade.glb's surfaces' boxes (Goldens/World/
        // glb_dump.json, Godot's import at the pin), in Godot's model space, around the frag's place
        static void GrenadeModelAt(Transform frag, Vector3 at)
        {
            GameObject prefab = Resources.Load<GameObject>(MatchSession.FragModel);
            Assert.That(prefab, Is.Not.Null, "Resources/Art/props/grenade.glb, imported by glTFast");
            Assert.That(frag.childCount, Is.EqualTo(1));
            Transform model = frag.GetChild(0);
            Assert.That(Quaternion.Angle(model.localRotation, GodotSpace.GlbTurn), Is.LessThan(0.01f), "GodotSpace.GlbTurn");
            Near(model.localPosition, Vector3.zero, 0f, "the GLB's origin at the ball's centre, as grenade.gd's add_child");
            Near(model.localScale, Vector3.one, 0f, "the GLB's own size");
            MeshFilter[] want = prefab.GetComponentsInChildren<MeshFilter>(true);
            MeshFilter[] got = model.GetComponentsInChildren<MeshFilter>(true);
            Assert.That(got.Length, Is.EqualTo(want.Length));
            Assert.That(got.Length, Is.GreaterThan(0));
            for (int i = 0; i < got.Length; i++) Assert.That(got[i].sharedMesh, Is.SameAs(want[i].sharedMesh), "the GLB's own mesh " + want[i].name);
            foreach (Transform part in frag.GetComponentsInChildren<Transform>(true))
                Assert.That(part.gameObject.layer, Is.EqualTo(Layers.World), part.name + ": Godot's visual layer 1");
            Assert.That(frag.GetComponentsInChildren<Collider>(true), Is.Empty, "no collider: the room's frag is the one that bounces");
            foreach (Renderer r in frag.GetComponentsInChildren<Renderer>(true))
                foreach (Material m in r.sharedMaterials)
                    Assert.That(m.shader.name, Is.EqualTo("WolfArena/World Map"), m.name + ": the world's shader (the glow's buffer)");

            // Godot's box of the model: the union of its surfaces' (rounded to 1e-6 in the golden)
            string goldens = null;
            for (var d = new DirectoryInfo(Directory.GetCurrentDirectory()); d != null && goldens == null; d = d.Parent)
                if (File.Exists(Path.Combine(d.FullName, "Goldens", "World", "glb_dump.json"))) goldens = Path.Combine(d.FullName, "Goldens");
            Assert.That(goldens, Is.Not.Null, "Goldens/World/glb_dump.json above " + Directory.GetCurrentDirectory());
            var dump = JsonUtility.FromJson<GlbDump>(File.ReadAllText(Path.Combine(goldens, "World", "glb_dump.json"), Encoding.UTF8));
            var gMin = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            Vector3 gMax = -gMin;
            int surfaces = 0;
            foreach (GlbSurface sf in dump.surfaces)
            {
                if (sf.file != "grenade.glb") continue;
                surfaces++;
                var lo = new Vector3((float)sf.aabb[0], (float)sf.aabb[1], (float)sf.aabb[2]);
                Vector3 hi = lo + new Vector3((float)sf.aabb[3], (float)sf.aabb[4], (float)sf.aabb[5]);
                gMin = Vector3.Min(gMin, lo);
                gMax = Vector3.Max(gMax, hi);
            }
            Assert.That(surfaces, Is.EqualTo(2), "grenade.glb's two surfaces (GrenadeBody, Metal)");
            // in Unity space around the frag's place: x and y as Godot's, z mirrored (GodotSpace)
            var wantMin = new Vector3(at.x + gMin.x, at.y + gMin.y, at.z - gMax.z);
            var wantMax = new Vector3(at.x + gMax.x, at.y + gMax.y, at.z - gMin.z);
            var dMin = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            Vector3 dMax = -dMin;
            foreach (MeshFilter mf in got)
            {
                Bounds b = mf.sharedMesh.bounds;
                Matrix4x4 m = mf.transform.localToWorldMatrix;
                for (int corner = 0; corner < 8; corner++)
                {
                    var p = new Vector3((corner & 1) == 0 ? b.min.x : b.max.x, (corner & 2) == 0 ? b.min.y : b.max.y, (corner & 4) == 0 ? b.min.z : b.max.z);
                    Vector3 w = m.MultiplyPoint3x4(p);
                    dMin = Vector3.Min(dMin, w);
                    dMax = Vector3.Max(dMax, w);
                }
            }
            Near(dMin, wantMin, 1e-4f, "the drawn model's lowest corner where Godot shows it");
            Near(dMax, wantMax, 1e-4f, "and its highest");
        }

        static void Honest(LoopbackRoom room, MatchClient c)
        {
            Assert.That(room.Kicks, Is.Empty, "never kicked");
            Assert.That(room.Early + room.Duplicates, Is.EqualTo(0), "never an early or a duplicate tick");
            Assert.That(room.Dropped, Is.EqualTo(0), "never short of a token in the room's bucket");
            Assert.That(c.Socket.RefusedMessages + c.Socket.SendsRefused + c.Socket.SendsFailed + c.Socket.InputsRefused, Is.EqualTo(0));
        }

        [UnityTest]
        public IEnumerator TheEnginesLoopRunsTheMatchAndTheCapsulesStandWhereTheRoomSays()
        {
            int resets = 0;
            session.RoundReset += () => resets++;
            Assert.That(session.Begin(net, LoopbackRoom.Url, LoopbackRoom.Ticket), Is.EqualTo(MatchConnect.Ok));
            // in the lobby the player holds ADS, sprint and FIRE, crouches and has the sidearm out: the room steps it so
            session.Wish.Held = (ushort)(MatchButtons.Ads | MatchButtons.Sprint | MatchButtons.Fire);
            session.Wish.Stance = (byte)MatchStance.Crouch;
            session.Wish.Hand = (byte)MatchKit.Side;
            yield return Run(500);
            Assert.That(room.Stepped.Buttons, Is.EqualTo((ushort)(MatchButtons.Ads | MatchButtons.Sprint | MatchButtons.Fire)));
            Assert.That(room.Stepped.Stance, Is.EqualTo((byte)MatchStance.Crouch));
            Assert.That(room.Stepped.Hand, Is.EqualTo((byte)MatchKit.Side));
            Assert.That(resets, Is.EqualTo(0), "no round yet");
            session.Ready(true);
            yield return Run(1000);
            MatchClient c = session.Client;

            // the join, and READY in the LOBBY: round 1 began
            Assert.That(room.Hellos, Is.EqualTo(1));
            Assert.That(net.Last.Sent[0][0], Is.EqualTo(ClientMsg.Hello), "HELLO first");
            Assert.That(c.View.HasWelcome && c.View.HasRound && c.View.HasMe, Is.True, "WELCOME, ROUND and YOUR STATE taken");
            Assert.That(room.Readies, Is.EqualTo(1), "READY 1, once");
            Assert.That(room.RoundsSent, Is.GreaterThanOrEqualTo(2), "the LOBBY's ROUND, then round 1's");
            Assert.That(room.Inputs, Is.GreaterThan(30), "INPUTs from the engine's loop");
            long frames = session.Frames, clientFrames = c.Frames;
            yield return Run(500);
            Assert.That(session.Frames - frames, Is.EqualTo(30), "one session frame per engine frame");
            Assert.That(c.Frames - clientFrames, Is.EqualTo(30), "and one client frame in each");

            // the room put the fighter at its spawn: the player's input reset for the round (fighter.gd reset_for_round),
            // the aim turned to the side's spawn yaw, pitch 0, and the room steps it so
            Assert.That(session.Wish.Yaw, Is.EqualTo(MatchClient.CargoSpawnAYaw));
            Assert.That(session.Wish.Pitch, Is.EqualTo(0.0));
            Assert.That(session.Wish.Held, Is.EqualTo((ushort)0), "ads, sprinting and firing off");
            Assert.That(session.Wish.Stance, Is.EqualTo((byte)MatchStance.Stand), "set_stance(STAND)");
            Assert.That(session.Wish.Hand, Is.EqualTo((byte)MatchKit.Gun), "set_loadout: the round's gun");
            Assert.That(c.RoundResets, Is.EqualTo(1));
            Assert.That(c.RoundResetPending, Is.False, "taken by the session for the player's input");
            Assert.That(resets, Is.EqualTo(1), "RoundReset told the controls once");
            Assert.That(room.Stepped.Yaw, Is.EqualTo(MatchQuant.Yaw16(MatchClient.CargoSpawnAYaw)), "the room steps that look");
            Assert.That(room.Stepped.Buttons, Is.EqualTo((ushort)0), "with nothing held");
            Assert.That(room.Stepped.Stance, Is.EqualTo((byte)MatchStance.Stand));
            Assert.That(room.Stepped.Hand, Is.EqualTo((byte)MatchKit.Gun));

            // the own capsule: at the spawn's feet, standing, facing the look (+X), DEEP_BLUE
            Transform me = session.Me;
            Assert.That(me, Is.Not.Null);
            Assert.That(me.gameObject.activeSelf, Is.True);
            Assert.That(me.parent, Is.SameAs(session.transform));
            Assert.That(me.gameObject.layer, Is.EqualTo(Layers.Actors));
            Assert.That(me.TryGetComponent(out Collider _), Is.False, "no collider: the room decides every hit");
            MatchGoldenStance stand = MatchGoldens.BodyStances()[0];
            Assert.That(stand.Stance, Is.EqualTo(MatchStance.Stand));
            Near(me.position, new Vector3(-23f, (float)stand.ColliderY, 0f), 1e-5f, "spawn_a, the capsule's centre at collider_y");
            Assert.That(Quaternion.Angle(me.rotation, Quaternion.Euler(0f, 90f, 0f)), Is.LessThan(0.01f), "facing +X: spawn_a_yaw");
            Near(me.localScale, new Vector3((float)(2 * stand.Radius), (float)(stand.Height / 2), (float)(2 * stand.Radius)), 1e-6f,
                "standing: fighter.gd's capsule (motion_vectors.json's STAND, radius 0.36, height 1.8)");
            Drawn(me, DeepBlue, "the player DEEP_BLUE");

            // the enemy in slot 1, where the client draws it: the room's path at the render time, facing +Z (yaw PI/2)
            Assert.That(c.Others.TryGet(1, out MatchShownFighter shown), Is.True);
            Transform enemy = session.OtherOf(1);
            Assert.That(enemy, Is.Not.Null);
            Assert.That(enemy.gameObject.activeSelf, Is.True);
            Near(enemy.position, Feet(shown.X, shown.Y, shown.Z) + new Vector3(0f, 0.9f, 0f), 1e-5f, "the client's drawing");
            double rt = c.Others.RenderTick;
            Near(enemy.position, new Vector3((float)(8 + 2 * Math.Sin(rt / 60.0)), 0.9f, 4f), 0.02f, "the room's path at the render time");
            Assert.That(Quaternion.Angle(enemy.rotation, Quaternion.Euler(0f, -90f, 0f)), Is.LessThan(0.01f), "yaw PI/2");
            Drawn(enemy, Rust, "an enemy RUST");
            Assert.That(session.OtherOf(0), Is.Null, "the player's own slot is never an other");

            // the stick: the room moves the fighter, the capsule follows on every frame, settled once it stops
            double from = room.MeX;
            double bound = LoopbackRoom.RunSpeed * MatchOwnFighter.SmoothMs / 1000;
            int behind = 0;
            session.Wish.MoveY = 1;
            yield return Run(1000, () =>
            {
                Assert.That(session.Me.position.x, Is.EqualTo((float)c.Own.X).Within(1e-5f), "where the client shows it, this frame");
                Assert.That(c.Own.TruthX - c.Own.X, Is.LessThanOrEqualTo(bound + 1e-3), "never more than 100 ms of RUN behind");
                if (c.Own.X < c.Own.TruthX) behind++;
            });
            session.Wish.MoveY = 0;
            yield return Run(600);
            Assert.That(room.MeX - from, Is.EqualTo(LoopbackRoom.RunSpeed).Within(4 * LoopbackRoom.RunSpeed / 60),
                "a second of RUN on the room (give or take the edges' ticks)");
            Assert.That(behind, Is.GreaterThan(40), "the drawing smoothed the room's steps");
            Assert.That(c.Own.X, Is.EqualTo((double)(float)room.MeX), "settled on YOUR STATE");
            Near(me.position, Feet(room.MeX, room.MeY, room.MeZ) + new Vector3(0f, 0.9f, 0f), 1e-5f, "the capsule there");
            Assert.That(Quaternion.Angle(me.rotation, Quaternion.Euler(0f, 90f, 0f)), Is.LessThan(0.01f));

            // an enemy the room stops sending: not drawn (never guessed); sent again: drawn again, the same capsule
            room.OtherShown = false;
            yield return Run(500);
            Assert.That(c.Others.TryGet(1, out _), Is.False);
            Assert.That(enemy.gameObject.activeSelf, Is.False, "not drawn");
            room.OtherShown = true;
            yield return Run(300);
            Assert.That(enemy.gameObject.activeSelf, Is.True, "drawn again");
            Assert.That(session.OtherOf(1), Is.SameAs(enemy));

            // a frag in the air: grenade.gd's model where the client draws it; gone with its last snapshot
            Assert.That(session.FragOf(LoopbackRoom.FragId), Is.Null);
            room.FragShown = true;
            yield return Run(300);
            Assert.That(c.Others.FragCount, Is.EqualTo(1));
            MatchShownFrag f = c.Others.Frag(0);
            Transform frag = session.FragOf(LoopbackRoom.FragId);
            Assert.That(frag, Is.Not.Null);
            Assert.That(frag.gameObject.activeSelf, Is.True);
            Assert.That(frag.parent, Is.SameAs(session.transform));
            Near(frag.position, Feet(f.X, f.Y, f.Z), 1e-5f, "the client's drawing");
            GrenadeModelAt(frag, Feet(f.X, f.Y, f.Z));
            room.FragShown = false;
            yield return Run(300);
            Assert.That(c.Others.FragCount, Is.EqualTo(0));
            Assert.That(frag.gameObject.activeSelf, Is.False, "gone");
            Assert.That(resets, Is.EqualTo(1), "one round, one reset");
            Honest(room, c);

            // the scene ends: the socket closed here, no LEAVE (the slot waits for a reconnect)
            LoopbackLink link = net.Last;
            UnityEngine.Object.Destroy(session.gameObject);
            yield return null;
            Assert.That(link.PhoneClosed, Is.True, "the socket closed");
            room.Pump(now + FrameMs);
            Assert.That(room.Leaves, Is.EqualTo(0), "no LEAVE");
            Assert.That(room.PhoneGone, Is.EqualTo(1), "the room heard the close");
            Assert.That(room.Kicks, Is.Empty);
        }

        [UnityTest]
        public IEnumerator TheFirstPictureOfEveryRoundLooksWhereTheRoundBegins()
        {
            // the frame that reads the room's spawn draws the spawn's look already (the aim, which the camera draws too, and
            // the own body's turn): never one picture of the new place with the look of before
            int told = 0, round = 0, pictures = 0;
            session.RoundReset += () => told++;
            Assert.That(session.Begin(net, LoopbackRoom.Url, LoopbackRoom.Ticket), Is.EqualTo(MatchConnect.Ok));
            yield return Run(500);
            void LooksRight()
            {
                if (session.Client.RoundResets < round) return;
                Assert.That(session.Client.RoundResets, Is.EqualTo(round));
                Assert.That(session.Client.Own.Has, Is.True);
                Assert.That(session.Wish.Yaw, Is.EqualTo(MatchClient.CargoSpawnAYaw), "round " + round + ", picture " + pictures + ": the aim");
                Assert.That(session.Wish.Pitch, Is.EqualTo(0.0), "round " + round + ", picture " + pictures + ": level");
                Assert.That(told, Is.EqualTo(round), "the controls and the camera told by then, once a round");
                Assert.That(session.Client.RoundResetPending, Is.False);
                Assert.That(session.Me.gameObject.activeSelf, Is.True);
                Assert.That(Quaternion.Angle(session.Me.rotation, Quaternion.Euler(0f, 90f, 0f)), Is.LessThan(0.01f),
                    "round " + round + ", picture " + pictures + ": the body faces spawn_a_yaw");
                pictures++;
            }

            // round 1: the lobby's look is elsewhere
            round = 1;
            session.Wish.Yaw = 2.0;
            session.Wish.Pitch = 0.3;
            session.Ready(true);
            yield return Run(1000, LooksRight);
            Assert.That(pictures, Is.GreaterThan(30), "round 1 was drawn");

            // the next one: the fight's look is elsewhere
            session.Wish.Yaw = -1.1;
            session.Wish.Pitch = -0.2;
            room.EndRound();
            yield return Run(300);
            Assert.That(session.Wish.Yaw, Is.EqualTo(-1.1), "the look stays the player's until the round begins");
            round = 2;
            pictures = 0;
            room.StartRound();
            yield return Run(500, LooksRight);
            Assert.That(pictures, Is.GreaterThan(20), "round 2 was drawn");
            Honest(room, session.Client);
        }

        [UnityTest]
        public IEnumerator AFragWithoutItsModelIsGrenadeGdsOliveBall()
        {
            session.FragModelPath = "Art/props/no grenade here";
            Assert.That(session.Begin(net, LoopbackRoom.Url, LoopbackRoom.Ticket), Is.EqualTo(MatchConnect.Ok));
            session.Ready(true);
            room.FragShown = true;
            yield return Run(1500);
            MatchShownFrag f = session.Client.Others.Frag(0);
            Transform frag = session.FragOf(LoopbackRoom.FragId);
            Assert.That(frag.gameObject.activeSelf, Is.True);
            Assert.That(frag.childCount, Is.EqualTo(1));
            Transform ball = frag.GetChild(0);
            Near(ball.position, Feet(f.X, f.Y, f.Z), 1e-5f, "the ball's centre at the frag's place");
            Near(ball.localScale, new Vector3(0.14f, 0.14f, 0.14f), 1e-6f, "SphereMesh radius 0.07, height 0.14");
            Near(ball.GetComponent<MeshFilter>().sharedMesh.bounds.size, Vector3.one, 1e-4f, "on Unity's sphere, 1 m wide");
            Drawn(ball, Olive, "grenade.gd's Color(0.25, 0.3, 0.2)");
            Assert.That(ball.gameObject.layer, Is.EqualTo(Layers.World));
            Assert.That(frag.GetComponentsInChildren<Collider>(true), Is.Empty);
            Assert.That(room.Kicks, Is.Empty);
        }

        [UnityTest]
        public IEnumerator EveryStancesCapsuleIsTheBodyOfTheMotionGoldens()
        {
            MatchGoldenStance[] stances = MatchGoldens.BodyStances();
            Assert.That(stances.Length, Is.EqualTo(3), "STAND, CROUCH, PRONE");
            Assert.That(session.Begin(net, LoopbackRoom.Url, LoopbackRoom.Ticket), Is.EqualTo(MatchConnect.Ok));
            session.Ready(true);
            yield return Run(1500);
            MatchClient c = session.Client;
            foreach (MatchGoldenStance g in stances)
            {
                // fighter.gd's CapsuleShape3D for the stance, as Godot made it (float32 numbers: exact)
                MatchSession.Body(g.Stance, out float radius, out float height);
                Assert.That((double)radius, Is.EqualTo(g.Radius), g.Name + ": the capsule's radius");
                Assert.That((double)height, Is.EqualTo(g.Height), g.Name + ": its height");
                Assert.That(g.ColliderY, Is.EqualTo((double)(height * 0.5f)), g.Name + ": its centre half its height above the feet");

                // drawn so, the player's and the enemy's, as the room's snapshots give their stances
                room.MeStance = g.Stance;
                room.OtherStance = g.Stance;
                yield return Run(400);
                Assert.That(c.Own.Me.Stance, Is.EqualTo(g.Stance));
                Assert.That(c.Others.TryGet(1, out MatchShownFighter shown), Is.True);
                Assert.That(shown.Stance, Is.EqualTo(g.Stance));
                var body = new Vector3((float)(2 * g.Radius), (float)(g.Height / 2), (float)(2 * g.Radius));
                var centre = new Vector3(0f, (float)g.ColliderY, 0f);
                Near(session.Me.position, Feet(c.Own.X, c.Own.Y, c.Own.Z) + centre, 1e-5f, g.Name + ": the player's centre at collider_y");
                Near(session.Me.localScale, body, 1e-6f, g.Name + ": the built-in capsule (1 m wide, 2 m tall) made the body");
                Transform enemy = session.OtherOf(1);
                Near(enemy.position, Feet(shown.X, shown.Y, shown.Z) + centre, 1e-5f, g.Name + ": the enemy's centre at collider_y");
                Near(enemy.localScale, body, 1e-6f, g.Name + ": the enemy's body");
            }
            Honest(room, c);
        }

        [UnityTest]
        public IEnumerator ANewMatchShowsNothingOfTheOneBeforeUntilItsRoomSpeaks()
        {
            Assert.That(session.Begin(net, LoopbackRoom.Url, LoopbackRoom.Ticket), Is.EqualTo(MatchConnect.Ok));
            session.Ready(true);
            room.FragShown = true;
            yield return Run(1500);
            Transform me = session.Me, enemy = session.OtherOf(1), ball = session.FragOf(LoopbackRoom.FragId);
            Assert.That(me.gameObject.activeSelf && enemy.gameObject.activeSelf && ball.gameObject.activeSelf, Is.True);
            LoopbackLink first = net.Last;
            session.Wish.MoveX = 0.5;
            session.Wish.Held = MatchButtons.Ads;

            Assert.That(session.Begin(net, LoopbackRoom.Url, LoopbackRoom.Ticket), Is.EqualTo(MatchConnect.Ok));
            Assert.That(first.PhoneClosed, Is.True, "the match before's socket closed");
            Assert.That(net.Links.Count, Is.EqualTo(2), "a new socket");
            Assert.That(me.gameObject.activeSelf || enemy.gameObject.activeSelf || ball.gameObject.activeSelf, Is.False,
                "nothing of the match before on the screen");
            Assert.That(session.Wish.MoveX, Is.EqualTo(0.0), "nor in the input");
            Assert.That(session.Wish.Held, Is.EqualTo((ushort)0));
            Assert.That(session.Client.View.HasWelcome, Is.False);

            yield return Run(500);
            Assert.That(room.Welcomes, Is.EqualTo(2));
            Assert.That(session.Me, Is.SameAs(me), "the same capsules, drawn again");
            Assert.That(me.gameObject.activeSelf && enemy.gameObject.activeSelf && ball.gameObject.activeSelf, Is.True);
            Assert.That(session.Client.Own.Cuts, Is.EqualTo(1), "the new socket's first YOUR STATE: a cut");
            Near(me.position, Feet(room.MeX, room.MeY, room.MeZ) + new Vector3(0f, 0.9f, 0f), 1e-5f, "where the room has it");
            Assert.That(room.Kicks, Is.Empty);
        }

        [UnityTest]
        public IEnumerator AFramesDrawingAllocatesNothing()
        {
            Assert.That(session.Begin(net, LoopbackRoom.Url, LoopbackRoom.Ticket), Is.EqualTo(MatchConnect.Ok));
            session.Ready(true);
            room.FragShown = true;
            yield return Run(1500);
            Assert.That(session.Me.gameObject.activeSelf, Is.True);
            Assert.That(session.OtherOf(1).gameObject.activeSelf, Is.True);
            Assert.That(session.FragOf(LoopbackRoom.FragId).gameObject.activeSelf, Is.True);
            QuietFrame.AllocatesNothing(() =>
            {
                for (int i = 0; i < 1000; i++) session.Draw();
            }, "1000 drawings of the player, the enemy and the frag");
        }
    }
}
