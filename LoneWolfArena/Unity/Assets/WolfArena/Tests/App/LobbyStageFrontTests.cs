// The player's man in the lobby is seen from the front and whole (LobbyStage.Front.cs, not in Godot), with the game's own body: he
// turns to the front when WARDROBE closes, and no hand he raises is cut off by the picture's upper edge.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core.Rules.Character;
using WolfArena.Game;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    public class LobbyStageFrontTests
    {
        const float FRAME = 1f / 60f;

        Func<Transform, ICharacterModel> heroWas;
        float yawWas;
        GameObject parent;
        LobbyStage stage;
        CharacterModel man;

        [SetUp]
        public void SetUp()
        {
            heroWas = LobbyStage.NewHero;
            yawWas = LobbyStage.HeroYaw;
            LobbyStage.HeroYaw = LobbyStage.MODEL_YAW;
            LobbyStage.NewHero = holder =>
            {
                CharacterModel m = CharacterModel.Create(holder, "", false);
                m.PoseChoice = CharacterClips.EASY;
                return m;
            };
            parent = new GameObject("LobbyStageFrontTests");
            var camera = new GameObject("Camera", typeof(Camera)).GetComponent<Camera>();
            camera.transform.SetParent(parent.transform, false);
            camera.aspect = 16f / 9f;
            stage = LobbyStage.Build(parent.transform, camera, "", 0, false);
            man = (CharacterModel)stage.Hero;
        }

        [TearDown]
        public void TearDown()
        {
            man.ReleaseGraph();
            stage.Dispose();
            Object.DestroyImmediate(parent);
            LobbyStage.NewHero = heroWas;
            LobbyStage.HeroYaw = yawWas;
        }

        void Frames(int n, Action<int> each = null)
        {
            for (int i = 0; i < n; i++)
            {
                stage.StepCamera(FRAME);
                stage.StepActs(FRAME);
                man.Animate(FRAME);
                man.EvaluateGraph();
                man.UpdateSkeleton();
                each?.Invoke(i);
            }
        }

        float TopOfHim()
        {
            float top = float.MinValue;
            foreach (Vector3 v in AuraSilhouette.Posed(man, new List<int>()))
                top = Mathf.Max(top, stage.Camera.WorldToViewportPoint(v).y);
            return top;
        }

        /// <summary>His whole dances in the lobby's own view: the camera makes room as his arms go up, all of him stays in the picture,
        /// it does not rock with him, and it is home again when he is done.</summary>
        [Test]
        public void NoHandHeRaisesIsCutOffByThePicturesEdge([Values(Emotes.RainDance, Emotes.Champion, Emotes.Dhol, Emotes.Wave, Emotes.Sixer)] int emote)
        {
            Frames(90);
            Vector3 home = stage.Camera.transform.position;
            Assert.That(stage.Room, Is.EqualTo(0f), "at ease: the view as ever");
            Assert.That(TopOfHim(), Is.LessThan(0.98f));
            Assert.That(stage.PlayEmote(null, emote), Is.True);
            float most = 0f, room = 0f, bare = 0f;
            int turns = 0, way = 0;
            float was = 0f;
            Frames(300, i =>
            {
                room = Mathf.Max(room, stage.Room);
                int now = stage.Room > was ? 1 : stage.Room < was ? -1 : way;
                if (now != way && way != 0)
                    turns++;
                way = now;
                was = stage.Room;
                if (i % 6 != 0)
                    return;
                float top = TopOfHim();
                most = Mathf.Max(most, top);
                // the same body in the view as it was before
                Vector3 at = stage.Camera.transform.position;
                stage.Camera.transform.position = home;
                bare = Mathf.Max(bare, TopOfHim());
                stage.Camera.transform.position = at;
            });
            string what = FormattableString.Invariant($"emote {emote}: his highest at {most:0.000} of the picture, {bare:0.000} without the room, room {room:0.00}, {turns} turns");
            Debug.Log("ROOM " + what);
            Assert.That(most, Is.LessThanOrEqualTo(1.015f), what + ": a finger's width at most, for a moment");
            if (bare < 0.97f)
                Assert.That(room, Is.LessThan(0.35f), what + ": no arm so high, hardly a way");
            Assert.That(turns, Is.LessThanOrEqualTo(3), what + ": it does not rock");
            man.EndEmote();
            int n = 0;
            while (stage.Room > 0f && n++ < 900)            // (an act of his own may ask for it once more)
                Frames(1);
            Assert.That(stage.Room, Is.EqualTo(0f), "home again");
            Assert.That(Vector3.Distance(stage.Camera.transform.position, home), Is.LessThan(1e-4f));
        }

        [Test]
        public void TheWayToAnotherViewStartsWhereTheCameraIsAndEndsInThatView()
        {
            Frames(30);
            stage.PlayEmote(null, Emotes.RainDance);
            int n = 0;
            while (stage.Room < 0.5f && n++ < 600)
                Frames(1);
            Assert.That(stage.Room, Is.GreaterThanOrEqualTo(0.5f), "an arm is up");
            Vector3 at = stage.Camera.transform.position;
            stage.MoveCamera(true);
            Assert.That(stage.Room, Is.EqualTo(0f));
            stage.StepCamera(FRAME);
            Assert.That(Vector3.Distance(at, stage.Camera.transform.position), Is.LessThan(0.2f), "no jump");
            Frames(60);
            Assert.That(Vector3.Distance(stage.Camera.transform.position, stage.CameraToPos), Is.LessThan(1e-3f), "WARDROBE's view as it is");
        }

        [Test]
        public void HeTurnsToTheFrontWhenWardrobeCloses([Values(2.6f, -2.6f, 0.4f, 9f)] float turned)
        {
            Frames(5);
            var wardrobe = new LobbyWardrobeStage(stage);
            wardrobe.MoveCamera(true);
            stage.TurnHero(LobbyStage.MODEL_YAW + turned);
            Frames(40);
            Assert.That(LobbyStage.HeroYaw, Is.EqualTo(LobbyStage.MODEL_YAW + turned), "in WARDROBE he stays as he was turned");
            wardrobe.MoveCamera(false);
            float was = LobbyStage.HeroYaw, all = 0f, most = 0f, first = -1f;
            Frames(Mathf.CeilToInt((float)LobbyStage.FRONT_S * 60f) + 1, _ =>
            {
                float step = Mathf.Abs(LobbyStage.HeroYaw - was);
                if (first < 0f)
                    first = step;
                if (step < 1f)                  // (the last step goes from the way's end to the same angle in the first round)
                    all += step;
                most = Mathf.Max(most, step < 1f ? step : 0f);
                was = LobbyStage.HeroYaw;
            });
            Assert.That(LobbyStage.HeroYaw, Is.EqualTo(LobbyStage.MODEL_YAW), "the front");
            Assert.That(all, Is.LessThanOrEqualTo(Mathf.PI + 0.01f), "the shorter way round");
            Assert.That(first, Is.LessThan(0.25f * most), "a soft start");
        }

        [Test]
        public void AFingerHasItsWay()
        {
            Frames(5);
            stage.TurnHero(LobbyStage.MODEL_YAW + 2f);
            stage.TurnToFront();
            Frames(10);
            float finger = LobbyStage.HeroYaw + 0.3f;
            stage.TurnHero(finger);
            Frames(60);
            Assert.That(LobbyStage.HeroYaw, Is.EqualTo(finger), "he stays where the finger left him");
        }
    }
}
