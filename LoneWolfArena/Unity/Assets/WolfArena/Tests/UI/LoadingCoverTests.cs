// One loading page on two scenes (Loading.Cover.cs): the match card's part of the percent, and the same page again in the match's own
// scene, which goes on from there with what the join has reached (App's NetarenaHooksTests show it over a match).
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;

namespace WolfArena.UI.Tests
{
    public sealed class LoadingCoverTests
    {
        static readonly Vector2 SCREEN = new Vector2(1280f, 720f);

        SmalluiServices services;
        FakeSceneFlow flow;

        [SetUp]
        public void AMatchAboutToBegin()
        {
            services = new SmalluiServices();
            flow = new FakeSceneFlow();
            Services.Register<ISceneFlow>(flow);
            Loading.ForgetTheCardForTests();
        }

        [TearDown]
        public void NothingLeft()
        {
            Loading.ForgetTheCardForTests();
            services.Dispose();
        }

        static GDict Seat(long size, string id, long map = 1) => new GDict { { "size", size }, { "online", true }, { "mode_id", id }, { "map", map } };

        static Loading Card(double seconds)
        {
            Loading card = Loading.StartMatch(new VisualElement(), SCREEN);
            for (int i = 0; i < seconds * 60.0; i++)
                card.Process(1.0 / 60.0);
            return card;
        }

        /// The pictures in the memory, but for the fonts' own pages: those grow with the letters a page writes.
        static List<Texture2D> Pictures()
        {
            var letters = new HashSet<Texture2D>(Resources.FindObjectsOfTypeAll<UnityEngine.TextCore.Text.FontAsset>()
                .SelectMany(f => f.atlasTextures ?? Array.Empty<Texture2D>()));
            return Resources.FindObjectsOfTypeAll<Texture2D>().Where(t => !letters.Contains(t)).ToList();
        }

        static List<string> Words(VisualElement page) => page.Query<Label>().ToList().ConvertAll(l => l.name + ": " + l.text);

        [Test]
        public void TheCardBringsAnOnlineMatchOnlyItsPartOfTheWay()
        {
            services.Game.TeamMatch = Seat(2, "duo");
            Loading card = Card(3.0);
            Assert.That(card.Leaving, Is.True, "as soon as before");
            Assert.That(card.Progress, Is.EqualTo(Loading.CARD_SHARE).Within(1e-3));
            Assert.That(card.Pct.text, Is.EqualTo("59%").Or.EqualTo("60%"));
            services.Game.TeamMatch = new GDict();
            Assert.That(Card(3.0).Progress, Is.EqualTo(1.0).Within(1e-3), "a match on this phone has its whole way under the card");
        }

        [Test]
        public void ThePageStandsAgainAsItWasAndGoesOnStepByStep()
        {
            foreach (string lesson in Loading.TOPIC_KEYS)
            {
                Loading.TopicForTest = lesson;
                Loading card;
                try
                {
                    services.Game.TeamMatch = Seat(4, "squad");
                    card = Card(1.2);
                }
                finally
                {
                    Loading.TopicForTest = "";
                }
                int asked = flow.Calls.Count;
                List<Texture2D> pictures = Pictures();
                Loading cover = Loading.StartCover(new VisualElement(), SCREEN);
                Assert.That(Pictures().Except(pictures).Select(t => t.name + ", " + t.width + " x " + t.height), Is.Empty, "no picture is made for it");
                Assert.That(Words(cover), Is.EqualTo(Words(card)), lesson + ": word for word");
                Assert.That(cover.Topic, Is.EqualTo(lesson));
                double was = card.Progress;
                Assert.That(cover.Progress, Is.EqualTo(was), "the percent stands where it stood");
                for (int step = 0; step < Loading.COVER_STEPS.Count; step++)
                {
                    cover.Reached = step;
                    for (int i = 0; i < 90; i++)
                    {
                        cover.Process(1.0 / 60.0);
                        Assert.That(cover.Progress, Is.GreaterThanOrEqualTo(was), "never back");
                        was = cover.Progress;
                    }
                    Assert.That(was, Is.EqualTo(Loading.COVER_STEPS[step]).Within(1e-3), "step " + step);
                }
                cover.Reached = 0;
                cover.Process(1.0);
                Assert.That(cover.Progress, Is.EqualTo(was), "never back");
                Assert.That(flow.Calls.Count, Is.EqualTo(asked), "the page itself goes nowhere");
            }
        }

        [Test]
        public void AMatchWithoutACardIsReadAnewWithTheFirstLesson()
        {
            services.Game.TeamMatch = Seat(4, "squad");
            Loading other = Card(1.2);
            GDict back = Seat(1, "solo");
            back["vs"] = "RIVAL";
            services.Game.TeamMatch = back;                         // (gone back to: no card of its own)
            Loading cover = Loading.StartCover(new VisualElement(), SCREEN);
            Assert.That(cover.Topic, Is.EqualTo(Loading.FIRST_LESSON));
            Assert.That(cover.Q<Label>("MatchBadge").text.Trim(), Is.EqualTo("1 VS 1"), "not the last card's match: " + other.Q<Label>("MatchBadge").text);
            Assert.That(string.Join("|", Words(cover)), Does.Contain("VS RIVAL"));
            Assert.That(cover.Pct.text, Is.EqualTo("0%"));
            cover.Process(1.0);
            Assert.That(cover.Pct.text, Is.EqualTo("60%"));
        }

        [Test]
        public void AFrameOfThePageAllocatesNothing()
        {
            services.Game.TeamMatch = Seat(2, "duo");
            Loading cover = Loading.StartCover(new VisualElement(), SCREEN);
            cover.Reached = 1;
            for (int i = 0; i < 30; i++)
                cover.Process(1.0 / 60.0);
            QuietFrame.AllocatesNothing(() => cover.Process(0.001), "a frame of the page");
        }
    }
}
