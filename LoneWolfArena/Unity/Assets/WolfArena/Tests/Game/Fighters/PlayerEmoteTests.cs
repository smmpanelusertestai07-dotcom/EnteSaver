// The player's own emotes (Player.Emote.cs) and the camera round him (EmoteLook): he makes one when he stands with nothing in
// his hands to do, from a crouch too; a press a moment too early waits; his thumbs end it at once; his place, his aim and
// his facing stay; the camera goes slowly to his face, the thumb takes it over, and a shot finds it behind him.
using System;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Core.Rules.Motion;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    public sealed class PlayerEmoteTests
    {
        const float Dt = 1f / 60f;

        GameObject parent;
        Camera camera;
        Player player;
        CharacterModel body;
        MotionWorld world;
        Func<double> clock;
        static double starts;
        double now;

        [SetUp]
        public void MakeThePlayer()
        {
            Services.Reset();
            clock = FighterBase.Clock;
            now = starts += 100.0;
            FighterBase.Clock = () => now;
            parent = new GameObject(nameof(PlayerEmoteTests));
            camera = new GameObject(nameof(PlayerEmoteTests) + " camera", typeof(Camera)).GetComponent<Camera>();
            world = new MotionWorld();
            world.AddBox(new GVec3(0f, -0.5f, 0f), new GVec3(40f, 0.5f, 40f), 0f);     // a floor, its top at y = 0
            player = Player.Create(parent.transform, camera, world);
            body = player.GetComponentInChildren<CharacterModel>(true);
            Assert.That(body, Is.Not.Null, "the character model");
            Go(0.5);
        }

        [TearDown]
        public void RemoveThePlayer()
        {
            body.ReleaseGraph();
            foreach (var r in parent.GetComponentsInChildren<Renderer>())
                Object.DestroyImmediate(r.sharedMaterial);
            Object.DestroyImmediate(parent);
            Object.DestroyImmediate(camera.gameObject);
            FighterBase.Clock = clock;
            Services.Reset();
        }

        void Go(double seconds)
        {
            for (int k = (int)Math.Round(seconds / Dt); k > 0; k--)
            {
                now += Dt;
                player.Tick();
                player.SpringTick();
                player.Draw(1f, Dt);
                body.Animate(Dt);
                body.EvaluateGraph();
                body.UpdateSkeleton();
            }
        }

        // where the camera hangs round him: 0 behind him, 180 before his face (degrees)
        float Round()
        {
            Vector3 to = camera.transform.position - player.transform.position;
            to.y = 0f;
            return Vector3.Angle(-body.transform.forward, to);
        }

        [Test]
        public void HeMakesOneAndNothingOfHimChangesButThePicture()
        {
            Vector3 stood = player.transform.position, faced = body.transform.forward;
            double yaw = player.AimYaw, pitch = player.AimPitch;
            int begun = -1;
            player.EmoteBegan += e => begun = e;
            Assert.That(player.PlayEmote(Emotes.Dhol), Is.True);
            Assert.That(player.Emote, Is.EqualTo(Emotes.Dhol), "at once");
            Assert.That(begun, Is.EqualTo(Emotes.Dhol));
            Go(7.0);
            Assert.That(player.Emote, Is.EqualTo(Emotes.Dhol), "a dance goes on");
            Assert.That(Vector3.Distance(player.transform.position, stood), Is.LessThan(0.001f));
            Assert.That(Vector3.Angle(body.transform.forward, faced), Is.LessThan(0.01f));
            Assert.That(player.AimYaw, Is.EqualTo(yaw));
            Assert.That(player.AimPitch, Is.EqualTo(pitch));
        }

        [Test]
        public void TheCameraGoesSlowlyToHisFaceAndBackBehindHim()
        {
            Assert.That(Round(), Is.LessThan(25f), "over his shoulder");
            player.PlayEmote(Emotes.RainDance);
            float last = Round(), fastest = 0f;
            for (int k = 0; k < 150; k++)
            {
                Go(Dt);
                fastest = Mathf.Max(fastest, Mathf.Abs(Round() - last) / Dt);
                last = Round();
            }
            Assert.That(last, Is.InRange(140f, 172f), "before his face, a little to the side");
            Assert.That(fastest, Is.LessThan(260f), "degrees a second: a walk round him, no whip");
            Vector3 middle = camera.WorldToViewportPoint(player.transform.position + Vector3.up);
            Assert.That(middle.x, Is.EqualTo(0.5f).Within(0.03f), "he stands in the middle of the picture");
            Assert.That(camera.WorldToViewportPoint(player.transform.position).y, Is.InRange(0.03f, 0.4f), "his feet are in it");
            Assert.That(camera.WorldToViewportPoint(player.transform.position + Vector3.up * 2.35f).y, Is.LessThan(0.97f), "and his hands over his head");
            player.EndEmote();
            Go(1.5);
            Assert.That(Round(), Is.LessThan(25f), "behind him again");
            Assert.That(player.IsFreeLooking(), Is.False);
        }

        [Test]
        public void TheThumbLooksRoundHimAndHisAimStays()
        {
            double yaw = player.AimYaw, pitch = player.AimPitch;
            player.PlayEmote(Emotes.Dhol);
            Go(0.4);
            player.LookBegin();
            for (int k = 0; k < 20; k++)
            {
                player.AddLook(new Vector2(-8f, 1f), false, 720f);
                Go(Dt);
            }
            player.LookEnd();
            float put = Round();
            Go(1.5);
            Assert.That(Round(), Is.EqualTo(put).Within(1.5f), "it stays where the thumb left it (he moves to the middle of the picture meanwhile)");
            Assert.That(player.AimYaw, Is.EqualTo(yaw));
            Assert.That(player.AimPitch, Is.EqualTo(pitch));
            Assert.That(player.Emote, Is.EqualTo(Emotes.Dhol), "looking round him does not end it");
        }

        [Test]
        public void FireEndsItAndTheShotGoesWhereHeAims()
        {
            player.PlayEmote(Emotes.Dhol);
            Go(2.0);
            Assert.That(Round(), Is.GreaterThan(130f));
            player.SetFiring(true);
            Go(Dt);
            Assert.That(player.Emote, Is.EqualTo(Emotes.None));
            player.ShotRay(out _, out Vector3 way);
            Assert.That(Vector3.Angle(way, body.transform.forward), Is.LessThan(6f), "along his aim, not the camera's way of a moment ago");
            player.SetFiring(false);
        }

        [Test]
        public void ASightLooksWhereHeAimsAtOnce()
        {
            player.PlayEmote(Emotes.Dhol);
            Go(2.0);
            Assert.That(player.IsFreeLooking(), Is.True, "the view is round at his face");
            player.ToggleAds();
            Assert.That(player.Ads, Is.True);
            Assert.That(player.IsFreeLooking(), Is.False, "no slow way back through the sight");
            Go(Dt);
            Assert.That(player.IsFreeLooking(), Is.False);
        }

        [Test]
        public void WhatHisThumbsDoNextEndsIt()
        {
            void Ends(string what, Action act, Action over)
            {
                Assert.That(player.PlayEmote(Emotes.Dhol), Is.True, what + ": he stands there before");
                Go(1.6);
                Assert.That(player.Emote, Is.EqualTo(Emotes.Dhol), what);
                act();
                Go(2.0 * Dt);
                Assert.That(player.Emote, Is.EqualTo(Emotes.None), what);
                over();
                Go(1.6);
            }
            Ends("the stick", () => player.MoveDir = new Vector2(0f, 1f), () => player.MoveDir = Vector2.zero);
            Ends("a jump", player.DoJump, () => { });
            Ends("a crouch", () => player.ToggleCrouch(), () => player.ToggleCrouch());
            Ends("a sight", player.ToggleAds, player.ToggleAds);
        }

        [Test]
        public void FromACrouchHeStandsUpForIt()
        {
            player.ToggleCrouch();
            Go(0.5);
            Assert.That(player.PlayEmote(Emotes.Wave), Is.True);
            Go(0.3);
            Assert.That(player.Emote, Is.EqualTo(Emotes.Wave));
            Assert.That(((IPlayerControls)player).Stance, Is.EqualTo(0), "he stands");
        }

        [Test]
        public void ItIsRefusedWhileHeRunsOrLies()
        {
            player.MoveDir = new Vector2(0f, 1f);
            Go(0.5);
            Assert.That(player.PlayEmote(Emotes.Wave), Is.False, "he runs");
            player.MoveDir = Vector2.zero;
            Assert.That(player.PlayEmote(Emotes.Wave), Is.True, "his thumb is off the stick");
            Go(0.5);
            Assert.That(player.Emote, Is.EqualTo(Emotes.Wave), "and he makes it once his last step is done");
            Go(3.0);
            player.ToggleProne();
            Go(1.0);
            Assert.That(player.PlayEmote(Emotes.Wave), Is.False, "he lies");
        }

        [Test]
        public void HeWinsTheMatchWithHisEmoteSeenFromTheFront()
        {
            int begun = Emotes.None;
            player.EmoteBegan += e => begun = e;
            player.Win(Emotes.Dhol);
            Assert.That(player.VictoryCam && player.WinsWithEmote, Is.True);
            double yaw = player.AimYaw;
            Go(WinnersEmote.AFTER - 3.0 * Dt);
            player.LookBegin();
            player.AddLook(new Vector2(60f, 0f), false, 720f);
            player.LookEnd();
            Assert.That(player.Emote, Is.EqualTo(Emotes.None), "the last shot is seen first");
            Assert.That(Round(), Is.LessThan(25f), "from where he fired it");
            Assert.That(player.AimYaw, Is.EqualTo(yaw), "no thumb turns the view any more");
            Go(5.0 * Dt);
            Assert.That(player.Emote, Is.EqualTo(Emotes.Dhol));
            Assert.That(begun, Is.EqualTo(Emotes.Dhol));
            Go(2.2);
            Assert.That(Round(), Is.InRange(140f, 172f), "before his face");
            Assert.That(player.PlayEmote(Emotes.Wave), Is.False, "the match is over: no other one");
            Go(3.0);
            Assert.That(player.Emote, Is.EqualTo(Emotes.Dhol), "as long as he is seen");
            player.EndEmote();
            Go(1.0);
            Assert.That(player.Emote, Is.EqualTo(Emotes.None));
            Assert.That(Round(), Is.InRange(140f, 172f), "the view stays there");
            player.ResetForRound(Vector3.zero, 0.0);
            Go(0.5);
            Assert.That(player.WinsWithEmote || player.VictoryCam, Is.False);
            Assert.That(Round(), Is.LessThan(25f), "the next match: behind him");
        }

        [Test]
        public void TheWinnerStandsUpForIt([Values(true, false)] bool lies)
        {
            if (lies)
                player.ToggleProne();
            else
                player.ToggleCrouch();
            Go(1.2);
            player.Win(Emotes.Dhol);
            Go(WinnersEmote.LATEST + 0.1);
            Assert.That(player.Emote, Is.EqualTo(Emotes.Dhol));
            Assert.That(((IPlayerControls)player).Stance, Is.EqualTo(0), "he stands");
        }

        [Test]
        public void WithoutAnEmoteOrTimeForItTheWinnerCheers()
        {
            player.Win(Emotes.None);
            Assert.That(player.WinsWithEmote, Is.False);
            Assert.That(body.Playback.Current, Is.EqualTo(CharacterClips.Victory), "at once, as ever");
            Go(1.5);
            Assert.That(Round(), Is.LessThan(25f), "and the view holds");

            player.ResetForRound(new Vector3(0f, 400f, 0f), 0.0);
            Go(0.1);
            player.Win(Emotes.Dhol);
            Go(WinnersEmote.LATEST - 0.2);
            Assert.That(player.WinsWithEmote, Is.True, "he falls, and may still land");
            Go(0.4);
            Assert.That(player.WinsWithEmote, Is.False);
            Assert.That(player.Emote, Is.EqualTo(Emotes.None));
            Assert.That(body.Playback.Current, Is.EqualTo(CharacterClips.Victory));
        }

        [Test]
        public void AWinnerWhoIsDownPlaysNothing()
        {
            player.TakeDamage(9999.0, "fall", null, player.transform.position, "fall");
            Assert.That(player.IsAlive && !player.Knocked, Is.False, "down");
            player.Win(Emotes.Dhol);
            Go(1.0);
            Assert.That(player.WinsWithEmote, Is.False);
            Assert.That(player.Emote, Is.EqualTo(Emotes.None));
            Assert.That(body.Playback.Current, Is.Not.EqualTo(CharacterClips.Victory));
        }

        [Test]
        public void WithAWallBeforeHimTheViewStaysBehindTheWinner()
        {
            world.AddBox(new GVec3(0f, 1.5f, -1.3f), new GVec3(3f, 1.5f, 0.2f), 0f);
            // (the same wall for the view, which feels for its room in the engine's own world)
            var wall = new GameObject("wall");
            wall.transform.SetParent(parent.transform, false);
            wall.layer = Layers.World;
            wall.transform.position = new Vector3(0f, 1.5f, 1.3f);
            wall.AddComponent<BoxCollider>().size = new Vector3(6f, 3f, 0.4f);
            Physics.SyncTransforms();
            player.Win(Emotes.Dhol);
            Go(2.0);
            Assert.That(player.Emote, Is.EqualTo(Emotes.Dhol), "he makes it all the same");
            Assert.That(Round(), Is.LessThan(25f));
        }

        [Test]
        public void TheNextOneWaitsUntilTheLastIsOldEnough()
        {
            int begun = 0;
            player.EmoteBegan += _ => begun++;
            player.PlayEmote(Emotes.Wave);
            Go(0.2);
            Assert.That(player.PlayEmote(Emotes.Clap), Is.True);
            Go(0.5);
            Assert.That(player.Emote, Is.EqualTo(Emotes.Wave), "not yet");
            Go(1.0);
            Assert.That(player.Emote, Is.EqualTo(Emotes.Clap));
            Assert.That(begun, Is.EqualTo(2));
        }
    }
}
