// Tests only: Assets/WolfArena/Tests/Game.Online/OnlineWallGhostTests.cs, assembly WolfArena.Game.Online.Tests (PlayMode).
// THE SEE-THROUGH WALL ONLINE (OnlineWallGhost, shown by MatchControls while a shield wall is in hand; player.gd
// _update_item_preview): it stands where the room will put the wall (MatchWallSpot; its rule against the match server's
// own is MatchWallSpotTests, engine-free): here on the match's own fighter, the map's colliders, the other fighter as it
// is drawn, and only while the wall is in hand.
using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Net.Protocol.Match;
using WolfArena.Net.Protocol.Tests.Match;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Online.Tests
{
    public class OnlineWallGhostTests
    {
        const double Deg = Math.PI / 180.0;

        GameObject scene;
        double now;
        LoopbackRoom room;
        MatchSession session;
        MatchControls controls;

        readonly OtherColliders others = new OtherColliders();

        [SetUp]
        public void AMatchOnTheLoopbackRoom()
        {
            Services.Reset();
            others.PutAside();
            now = 0;
            scene = new GameObject("Wall ghost (test)");
            session = scene.AddComponent<MatchSession>();
            session.Clock = () => now;
            session.AllowLocalWs = true;
            controls = scene.AddComponent<MatchControls>();
            controls.Session = session;
        }

        [TearDown]
        public void NothingLeft()
        {
            Object.DestroyImmediate(scene);
            others.PutBack();
            Services.Reset();
        }

        IEnumerator Go(int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                now += 1000.0 / 60;
                room.Pump(now);
                yield return null;
            }
        }

        // the wall in hand, as WALL takes it with QUICK WALL off (a setting: no GameState here)
        void TakeTheWall()
        {
            typeof(MatchControls).GetMethod("TakeItem", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(controls, new object[] { "wall" });
            Assert.That(controls.ReadyItem, Is.EqualTo("wall"));
        }

        [UnityTest]
        public IEnumerator TheWallInHandShowsWhereTheRoomWillPutIt()
        {
            var net = new LoopbackNet();
            room = new LoopbackRoom(net) { StartOnReady = true, SpawnX = 0, SpawnZ = 0, OtherShown = false };
            Assert.That(session.Begin(net, LoopbackRoom.Url, LoopbackRoom.Ticket), Is.EqualTo(MatchConnect.Ok));
            session.Ready(true);
            yield return Go(120);
            Assert.That(room.Phase, Is.EqualTo(MatchPhase.Fight));
            Assert.That(controls.WallGhost.Shown, Is.False);
            MatchSelf me = session.Client.Own.Me;
            me.Walls = 2;
            controls.StateOverride = me;
            session.Wish.Yaw = 0.4;
            session.Wish.Pitch = 0;
            yield return Go(2);
            Assert.That(controls.WallGhost.Shown, Is.False, "none in hand");

            TakeTheWall();
            yield return Go(1);
            At(2.2, 0.4, "2.2 m ahead, looking level");
            Renderer drawn = controls.WallGhost.Place.GetComponent<MeshRenderer>();
            Assert.That(drawn.sharedMaterial, Is.SameAs(ShieldWall.GhostMaterial()));
            Assert.That(drawn.shadowCastingMode, Is.EqualTo(UnityEngine.Rendering.ShadowCastingMode.Off));
            Assert.That(controls.WallGhost.Place.gameObject.layer, Is.EqualTo(Layers.Actors));

            session.Wish.Yaw = -1.2;
            session.Wish.Pitch = 16 * Deg;
            yield return Go(1);
            At(3.0, -1.2, "farther looking up, along the aim of this frame");

            // a wall of the map 2 m ahead: 0.7 m short of it
            var wall = new GameObject("wall (test)", typeof(BoxCollider)) { layer = Layers.World };
            wall.transform.SetParent(scene.transform, false);
            wall.transform.rotation = Quaternion.LookRotation(Ahead(-1.2), Vector3.up);
            wall.transform.position = Feet() + Ahead(-1.2) * 2.5f + Vector3.up;
            wall.GetComponent<BoxCollider>().size = new Vector3(4f, 4f, 1f);
            Physics.SyncTransforms();
            yield return Go(1);
            At(1.3, -1.2, "short of the wall");
            wall.SetActive(false);

            for (int i = 0; i < 3; i++)
                yield return Go(1);
            QuietFrame.AllocatesNothing(() => controls.WallGhost.Show(true, session.Client, 0.3, 0.1, scene.transform), "a frame of the wall's ghost");

            controls.SetFiring(true);
            controls.SetFiring(false);          // put down: its ghost waits for the room's
            yield return Go(1);
            Assert.That(controls.ReadyItem, Is.EqualTo(""));
            Assert.That(controls.WallGhost.Shown && controls.WallGhost.Waits, Is.True);
        }

        // QUICK WALL: the ghost stands there in the same picture and stays, whatever the aim does, until the room's wall is up or
        // no answer comes; a second tap asks for no second wall; with no place nothing is sent
        [UnityTest]
        public IEnumerator AQuickWallStandsWhereItWasAskedForUntilTheRoomsOwnComes()
        {
            var net = new LoopbackNet();
            room = new LoopbackRoom(net) { StartOnReady = true, SpawnX = 0, SpawnZ = 0, OtherShown = false };
            Assert.That(session.Begin(net, LoopbackRoom.Url, LoopbackRoom.Ticket), Is.EqualTo(MatchConnect.Ok));
            session.Ready(true);
            yield return Go(120);
            MatchSelf me = session.Client.Own.Me;
            me.Walls = 2;
            controls.StateOverride = me;
            var presses = new System.Collections.Generic.List<ushort>();
            int refused = 0;
            controls.Pressed += presses.Add;
            controls.WallRefused += () => refused++;
            session.Wish.Yaw = 0.4;
            session.Wish.Pitch = 0;
            yield return Go(1);

            controls.UseShield();
            At(2.2, 0.4, "in the very picture of the tap");
            Vector3 stood = controls.WallGhost.Place.position;
            session.Wish.Yaw = 1.7;
            controls.UseShield();
            yield return Go(2);
            Assert.That(controls.WallGhost.Place.position, Is.EqualTo(stood), "it does not follow the aim");
            Assert.That(presses, Is.EqualTo(new[] { MatchButtons.Wall }), "asked once");
            controls.WallGhost.Came(stood + new Vector3(9f, 0f, 0f));
            Assert.That(controls.WallGhost.Shown, Is.True, "another man's wall");
            controls.WallGhost.Came(stood + new Vector3(0.1f, 0f, 0f));
            Assert.That(controls.WallGhost.Shown || controls.WallGhost.Waits, Is.False, "the room's stands there now");

            controls.UseShield();
            controls.WallGhost.Wait(OnlineWallGhost.WAIT_S - 0.05);
            Assert.That(controls.WallGhost.Shown, Is.True);
            controls.WallGhost.Wait(0.06);
            Assert.That(controls.WallGhost.Shown, Is.False, "no answer: it goes");
            Assert.That(presses.Count, Is.EqualTo(2));
            Assert.That(refused, Is.Zero);

            // lying with his legs to a wall of the hall, and looking back at it: they need the room there is
            controls.ToggleProne();
            room.MeStance = me.Stance = MatchStance.Prone;
            controls.StateOverride = me;
            yield return Go(60);
            Assert.That((session.Client.Own.Stance, session.Client.Own.Predicted), Is.EqualTo((MatchStance.Prone, true)));
            double back = session.Client.Own.Prediction.BodyYaw + Math.PI;
            var wall = new GameObject("wall (test)", typeof(BoxCollider)) { layer = Layers.World };
            wall.transform.SetParent(scene.transform, false);
            wall.transform.rotation = Quaternion.LookRotation(Ahead(back), Vector3.up);
            wall.transform.position = Feet() + Ahead(back) * 1.8f + Vector3.up;
            wall.GetComponent<BoxCollider>().size = new Vector3(4f, 4f, 1f);
            Physics.SyncTransforms();
            session.Wish.Yaw = back;
            controls.UseShield();
            Assert.That(refused, Is.EqualTo(1), "a wall of the hall at his feet: no place");
            Assert.That(presses.Count, Is.EqualTo(2), "nothing is sent");
            Assert.That(controls.WallGhost.Shown, Is.False);
        }

        // the other fighter in the way, 2 m ahead of this one as it is drawn: the wall comes in front of it
        [UnityTest]
        public IEnumerator AFighterInTheWayBringsItNearer()
        {
            var net = new LoopbackNet();
            room = new LoopbackRoom(net) { StartOnReady = true, SpawnX = 8, SpawnZ = -2 };      // (it walks along z -4, x 6 to 10)
            session.Predict = false;            // (where the room has it: the map has a box there)
            Assert.That(session.Begin(net, LoopbackRoom.Url, LoopbackRoom.Ticket), Is.EqualTo(MatchConnect.Ok));
            session.Ready(true);
            yield return Go(120);
            MatchSelf me = session.Client.Own.Me;
            me.Walls = 1;
            controls.StateOverride = me;
            TakeTheWall();
            int nearer = 0, free = 0;
            for (int i = 0; i < 400; i++)
            {
                session.Wish.Yaw = 0;           // toward -Z
                session.Wish.Pitch = 0;
                yield return Go(1);
                Assert.That(session.Client.Others.TryGet(1, out MatchShownFighter foe), Is.True);
                Assert.That(controls.WallGhost.Shown, Is.True);
                float d = Vector3.Distance(controls.WallGhost.Place.position, Feet());
                if (Math.Abs(foe.X - 8) < 0.3)
                {
                    Assert.That(d, Is.InRange(1.0f, 1.6f), "in front of it");
                    nearer++;
                }
                else
                    free++;
            }
            Assert.That(nearer, Is.GreaterThan(10));
            Assert.That(free, Is.GreaterThan(10));
        }

        Vector3 Feet()
        {
            MatchOwnFighter own = session.Client.Own;
            return GodotSpace.ToUnity(new GVec3((float)own.X, (float)own.Y, (float)own.Z));
        }

        static Vector3 Ahead(double yaw) => GodotSpace.ToUnity(new GVec3((float)-Math.Sin(yaw), 0f, (float)-Math.Cos(yaw)));

        void At(double dist, double yaw, string what)
        {
            Assert.That(controls.WallGhost.Shown, Is.True, what);
            Transform ghost = controls.WallGhost.Place;
            Assert.That(Vector3.Distance(ghost.position, Feet() + Ahead(yaw) * (float)dist), Is.LessThan(1e-3f), what);
            Assert.That(Vector3.Angle(ghost.forward, Ahead(yaw)), Is.LessThan(0.05f), what);
        }
    }
}
