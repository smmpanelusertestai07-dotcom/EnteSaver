// The emotes in a match on the match server: the others' on their figures (OnlineFighters.PlayEmote), the player's own on the
// figure this phone draws of him, told to the others (MatchControls.Emote.cs), the camera round at his front meanwhile.
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Net.Protocol.Match;
using WolfArena.Net.Protocol.Tests.Social;
using WolfArena.Save;

namespace WolfArena.Game.Online.Tests
{
    public partial class OnlineFightersTests
    {
        [Test]
        public void AnothersEmotePlaysOnHisFigureOnceItStands()
        {
            others.Add(O(1, 2, -3));
            others.Add(O(2, 5, -5));
            DuoFighting();
            Frame();
            Model(2).Stands = false;
            fighters.PlayEmote(2, Emotes.Clap);
            Frame();
            Assert.That(Model(2).Emote, Is.EqualTo(Emotes.None), "he still gets up");
            Model(2).Stands = true;
            Frame();
            Assert.That(Model(2).Emote, Is.EqualTo(Emotes.Clap));
            Assert.That(Model(1).Emote, Is.EqualTo(Emotes.None));
            fighters.PlayEmote(2, Emotes.None);
            Assert.That(Model(2).Emote, Is.EqualTo(Emotes.None), "he stops it");

            Model(2).Stands = false;
            fighters.PlayEmote(2, Emotes.Wave);
            for (int i = 0; i < 20; i++)
                Frame();
            Model(2).Stands = true;
            Frame();
            Assert.That(Model(2).Emote, Is.EqualTo(Emotes.None), "a second later it is too late for it");

            foreach (int slot in new[] { -1, 0, 3, 9, 999 })
                fighters.PlayEmote(slot, slot == 3 ? 99 : Emotes.Wave);
            Frame();
            for (int slot = 0; slot < 4; slot++)
                Assert.That(Model(slot).Emote, Is.EqualTo(Emotes.None), "seat " + slot);
        }

        /// <summary>The same with the game's own body: as the room's word drives it, it stands, and a step ends the emote.</summary>
        [Test]
        public void TheGamesOwnBodiesMakeThemToo()
        {
            OnlineFighters.ResetSeams();                // (the game's CharacterModel)
            others.Add(O(1, 2, -3));
            others.Add(O(2, 5, -5));
            DuoFighting();
            var his = (CharacterModel)fighters.ModelOf(2);
            var own = (CharacterModel)fighters.ModelOf(0);
            MatchControls controls = arena.Controls;
            controls.Bodies = fighters;
            controls.Tell = e => "";
            double x = 5.0;
            void Go(int frames, double step)
            {
                for (int i = 0; i < frames; i++)
                {
                    x += step;
                    others[1] = O(2, x, -5);
                    controls.Step(0.05f);
                    Frame();
                    his.UpdateSkeleton();
                    own.UpdateSkeleton();
                }
            }

            Go(10, 0.0);
            fighters.PlayEmote(2, Emotes.Dhol);
            Assert.That(controls.PlayEmote(Emotes.RainDance), Is.True, "the player's own");
            Go(10, 0.0);
            Assert.That(his.Emote, Is.EqualTo(Emotes.Dhol), "he stands: it goes on");
            Assert.That(own.Emote, Is.EqualTo(Emotes.RainDance));
            Go(10, 0.2);
            Assert.That(his.Emote, Is.EqualTo(Emotes.None), "he walks: it is over");
            Assert.That(own.Emote, Is.EqualTo(Emotes.RainDance), "the player's goes on");
        }

        [Test]
        public void TheOwnEmotePlaysOnTheOwnFigureAndTheOthersAreTold()
        {
            DuoFighting();
            MatchControls controls = arena.Controls;
            Assert.That(controls.EmotesOn, Is.False, "without his figure");
            Assert.That(controls.PlayEmote(Emotes.Dhol), Is.False);
            var told = new List<int>();
            string answer = "";
            controls.Bodies = fighters;
            controls.Tell = e =>
            {
                told.Add(e);
                return answer;
            };
            void Go(int frames)
            {
                for (int i = 0; i < frames; i++)
                {
                    controls.Step(0.05f);
                    Frame();
                }
            }

            Go(1);
            Assert.That(controls.EmotesOn, Is.True);
            Assert.That(controls.PlayEmote(99), Is.False);
            Assert.That(controls.PlayEmote(Emotes.Dhol), Is.True);
            Assert.That(Model(0).Emote, Is.EqualTo(Emotes.Dhol));
            Go(40);
            Assert.That(controls.Emote, Is.EqualTo(Emotes.Dhol), "it goes on");
            Assert.That(told, Is.EqualTo(new[] { Emotes.Dhol }), "told once");
            controls.MoveDir = new Vector2(0f, -1f);
            Go(1);
            Assert.That(controls.Emote, Is.EqualTo(Emotes.None), "the stick ends it");
            Assert.That(told, Is.EqualTo(new[] { Emotes.Dhol, Emotes.None }), "and they hear that");
            Assert.That(controls.PlayEmote(Emotes.Wave), Is.False, "not while he runs");

            controls.MoveDir = Vector2.zero;
            told.Clear();
            answer = "WAIT";
            Assert.That(controls.PlayEmote(Emotes.Wave), Is.True);
            Go(2);
            Assert.That(told.Count, Is.GreaterThanOrEqualTo(2), "again, while the room says to wait");
            answer = "";
            Go(1);
            int n = told.Count;
            Go(5);
            Assert.That(told.Count, Is.EqualTo(n), "then no more");
            Assert.That(told, Has.All.EqualTo(Emotes.Wave));

            controls.SetFiring(true);
            Assert.That(controls.Emote, Is.EqualTo(Emotes.None), "his gun is back at once");
            Assert.That(controls.PlayEmote(Emotes.Wave), Is.False);
            controls.SetFiring(false);
        }

        [Test]
        public void TheWinnerMakesHisOwnAndTheOthersAreTold()
        {
            var profile = new GameState(new SocialFiles(), new SocialClock(), null, new SocialLog());
            profile.Profile["victory_emote"] = "dhol";
            Services.Register(profile);
            DuoFighting();
            MatchControls controls = arena.Controls;
            var told = new List<int>();
            controls.Bodies = fighters;
            controls.Tell = e =>
            {
                told.Add(e);
                return "";
            };
            void Go(int frames)
            {
                for (int i = 0; i < frames; i++)
                {
                    controls.Step(0.05f);
                    Frame();
                }
            }

            Go(2);
            arena.TellEnded(new MatchEnded { Winner = 0, Reason = ResultReason.RoundsWon, Won = true });
            Go(2);
            Assert.That(controls.WinsWithEmote, Is.True);
            Assert.That(controls.Emote, Is.EqualTo(Emotes.None), "a moment later");
            Go(12);
            Assert.That(controls.Emote, Is.EqualTo(Emotes.Dhol));
            Assert.That(Model(0).Calls, Has.No.Member("PlayVictory"), "in place of the cheer");
            Assert.That(told, Is.EqualTo(new[] { Emotes.Dhol }), "once");
            Go(40);
            Assert.That(controls.EmoteMiddle, Is.GreaterThan(0.9f), "the view is round at his face");
            Assert.That(controls.PlayEmote(Emotes.Wave), Is.False, "the match is over: no other one");
            Assert.That(arena.ResultsOpen, Is.False);
            arena.ShowResults();
            Go(4);
            Assert.That(controls.Emote, Is.EqualTo(Emotes.None), "the results cover him");
            Assert.That(controls.EmoteMiddle, Is.GreaterThan(0.9f), "and the view stays");
            Assert.That(told, Is.EqualTo(new[] { Emotes.Dhol, Emotes.None }));
        }

        [Test]
        public void TheWinnerWhoWantsTheCheerOrIsDownMakesNoEmote()
        {
            DuoFighting();
            MatchControls controls = arena.Controls;
            Assert.That(controls.Win(Emotes.Dhol), Is.False, "without his figure");
            controls.Bodies = fighters;
            Frame();
            Assert.That(controls.Win(Emotes.None), Is.False);
            Assert.That(controls.Win(99), Is.False);
            me.Flags = MeFlags.Alive | MeFlags.OnFloor | MeFlags.Knocked;
            Frame();
            Assert.That(controls.Win(Emotes.Dhol), Is.False, "knocked");
            Assert.That(controls.WinsWithEmote, Is.False);
        }

        [Test]
        public void ASightLooksWhereHeAimsAtOnceAlsoWhileTheViewIsStillOnItsWayBack()
        {
            DuoFighting();
            MatchControls controls = arena.Controls;
            controls.Bodies = fighters;
            void Go(int frames)
            {
                for (int i = 0; i < frames; i++)
                {
                    controls.Step(0.05f);
                    Frame();
                }
            }
            Go(1);
            Assert.That(controls.PlayEmote(Emotes.Dhol), Is.True);
            Go(40);
            Assert.That(controls.FreeYaw, Is.GreaterThan(2f), "the view is round at his face");
            controls.ToggleAds();
            Assert.That(controls.Ads, Is.True);
            Assert.That(controls.FreeYaw, Is.EqualTo(0f), "behind him with the sight");
            Go(1);
            Assert.That(controls.IsFreeLooking(), Is.False);
            controls.ToggleAds();

            Assert.That(controls.PlayEmote(Emotes.Dhol), Is.True);
            Go(40);
            controls.EndEmote();
            Go(2);
            Assert.That(controls.FreeYaw, Is.GreaterThan(0.5f), "on its way back");
            controls.ToggleAds();
            Assert.That(controls.FreeYaw, Is.EqualTo(0f));
        }

        [Test]
        public void OneSoonAfterAnotherWaitsItsTimeAndACrouchedManGetsUp()
        {
            DuoFighting();
            MatchControls controls = arena.Controls;
            controls.Bodies = fighters;
            controls.Step(0.05f);
            Assert.That(controls.PlayEmote(Emotes.Clap), Is.True);
            Assert.That(controls.PlayEmote(Emotes.Salute), Is.True);
            Assert.That(controls.Emote, Is.EqualTo(Emotes.Clap), "one in 1.5 s");
            double s = 0.0;
            while (controls.Emote == Emotes.Clap && s < 3.0)
            {
                controls.Step(0.05f);
                Frame();
                s += 0.05;
            }
            Assert.That(s, Is.EqualTo(Emotes.GAP).Within(0.11));
            Assert.That(controls.Emote, Is.EqualTo(Emotes.Salute));

            controls.ToggleCrouch();
            controls.Step(0.05f);
            Assert.That(controls.Emote, Is.EqualTo(Emotes.None), "down he goes");
            for (int i = 0; i < 40; i++)
            {
                controls.Step(0.05f);
                Frame();
            }
            Assert.That(controls.PlayEmote(Emotes.Wave), Is.True);
            Assert.That((MatchStance)session.Wish.Stance, Is.EqualTo(MatchStance.Stand), "up for it");
        }

        [Test]
        public void TheCameraGoesRoundToHisFrontAndComesBack()
        {
            DuoFighting();
            MatchControls controls = arena.Controls;
            controls.Bodies = fighters;
            controls.Step(0.05f);
            double aim = session.Wish.Yaw;
            controls.PlayEmote(Emotes.Dhol);
            for (int i = 0; i < 60; i++)
                controls.Step(0.05f);
            Assert.That(Mathf.Abs(controls.FreeYaw), Is.GreaterThan(2.2f), "round at his front");
            Assert.That(controls.EmoteMiddle, Is.GreaterThan(0.8f), "he is in the middle of the picture");
            Assert.That(session.Wish.Yaw, Is.EqualTo(aim), "his aim stays");
            float before = controls.FreeYaw;
            controls.AddLook(new Vector2(60f, 0f), false, 720f);
            controls.Step(0.05f);
            Assert.That(controls.FreeYaw, Is.Not.EqualTo(before).Within(0.02f), "the thumb takes it round him");
            Assert.That(session.Wish.Yaw, Is.EqualTo(aim));
            controls.EndEmote();
            for (int i = 0; i < 60; i++)
                controls.Step(0.05f);
            Assert.That(controls.FreeYaw, Is.EqualTo(0f).Within(0.02f), "behind his shoulder again");
            Assert.That(controls.EmoteMiddle, Is.EqualTo(0f).Within(0.02f));
        }
    }
}
