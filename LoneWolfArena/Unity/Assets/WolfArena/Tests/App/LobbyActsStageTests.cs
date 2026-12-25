// The living lobby on its stage (LobbyStage.Acts.cs, not in Godot), with the game's own bodies: his own emotes are among his acts and end
// when he is turned or a page opens; a friend who comes waves and the player's man looks at him; a tap on a friend is answered by the
// friend alone.
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using WolfArena.Core.Rules.Character;
using WolfArena.Game;

namespace WolfArena.App.Tests
{
    public class LobbyActsStageTests
    {
        System.Func<Transform, ICharacterModel> heroWas;
        System.Func<Transform, string, ICharacterModel> memberWas;
        float yawWas;
        GameObject parent;
        LobbyStage stage;

        [SetUp]
        public void SetUp()
        {
            heroWas = LobbyStage.NewHero;
            memberWas = LobbyStage.NewMember;
            yawWas = LobbyStage.HeroYaw;
            LobbyStage.HeroYaw = LobbyStage.MODEL_YAW;
            LobbyStage.NewHero = holder => Man(holder, "");
            LobbyStage.NewMember = Man;
            parent = new GameObject("LobbyActsStageTests");
            var camera = new GameObject("Camera", typeof(Camera)).GetComponent<Camera>();
            camera.transform.SetParent(parent.transform, false);
            camera.aspect = 16f / 9f;
            stage = LobbyStage.Build(parent.transform, camera, "", 0, false);
        }

        static ICharacterModel Man(Transform holder, string bundle)
        {
            CharacterModel m = CharacterModel.Create(holder, bundle, false);
            m.PoseChoice = CharacterClips.EASY;
            return m;
        }

        [TearDown]
        public void TearDown()
        {
            stage.Dispose();
            Object.DestroyImmediate(parent);
            LobbyStage.NewHero = heroWas;
            LobbyStage.NewMember = memberWas;
            LobbyStage.HeroYaw = yawWas;
        }

        IEnumerator Frames(float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                stage.StepLineup(Time.deltaTime, true);
                stage.StepActs(Time.deltaTime);
                yield return null;
            }
        }

        CharacterModel Hero => (CharacterModel)stage.Hero;

        CharacterModel Friend(int slot) => stage.GroupView.transform.Find("GroupModel_" + (slot + 1)).GetComponentInChildren<CharacterModel>();

        void Row(params (string id, int slot, string bundle)[] others)
        {
            stage.ShowMembers(new List<(string id, int slot, string bundle)>(others));
            stage.SyncLineup(stage.MemberCount > 0, true);
        }

        [UnityTest]
        public IEnumerator HisOwnEmoteGoesOverHisStandAndEndsWhenHeIsTurnedOrAPageOpens()
        {
            yield return Frames(0.2f);
            Assert.That(Hero.Playback.Current, Is.EqualTo(CharacterClips.LobbyEasy), "he stands at ease");
            Assert.That(Hero.Playback.Make(Emotes.RainDance), Is.True);
            yield return Frames(0.3f);
            Assert.That(Hero.Emote, Is.EqualTo(Emotes.RainDance));
            stage.EndOwnAct();
            yield return Frames(0.4f);
            Assert.That(Hero.Emote, Is.EqualTo(Emotes.None));
            Assert.That(Hero.EmoteShown, Is.False);
            // one the player picked goes on
            Assert.That(stage.PlayEmote(null, Emotes.Dhol), Is.True);
            yield return Frames(0.2f);
            stage.EndOwnAct();
            yield return Frames(0.2f);
            Assert.That(Hero.Emote, Is.EqualTo(Emotes.Dhol));
            Assert.That(Hero.Playback.Busy, Is.True, "and he begins nothing of his own over it");
        }

        [UnityTest]
        public IEnumerator AFriendWhoComesWavesAndThePlayersManLooksAtHim()
        {
            yield return Frames(0.1f);
            Row(("a", 0, ""));
            yield return Frames(0.2f);
            Assert.That(Friend(0).Emote, Is.EqualTo(Emotes.None), "he is still coming");
            Assert.That(Mathf.Abs((float)Hero.Playback.Look), Is.GreaterThan(0.3f), "the head turns at once");
            float side = Vector3.SignedAngle(Hero.transform.forward, Friend(0).transform.position - Hero.transform.position, Vector3.up);
            Assert.That(Mathf.Sign((float)Hero.Playback.Look), Is.EqualTo(-Mathf.Sign(side)), "to where he stands");
            Assert.That(Hero.Playback.Acting, Is.False, "his head alone");
            yield return Frames(0.4f);
            Assert.That(Friend(0).Emote, Is.EqualTo(Emotes.Wave));
        }

        [UnityTest]
        public IEnumerator ATapOnAFriendIsAnsweredByHimAlone()
        {
            Row(("a", 0, ""), ("b", 1, ""));
            yield return Frames(3.5f);
            Vector3 chest = stage.Camera.WorldToScreenPoint(Friend(1).transform.position + Vector3.up * 1.2f);
            Assert.That(stage.OnHero(chest), Is.False);
            Assert.That(stage.TouchMember(chest), Is.True);
            yield return Frames(0.2f);
            Assert.That(Friend(1).Emote != Emotes.None || Friend(1).Playback.Acting, Is.True, "he answers");
            Assert.That(Hero.Playback.Acting, Is.False);
            Assert.That(stage.TouchMember(new Vector2(1f, 1f)), Is.False, "nobody stands in the corner");
        }
    }
}
