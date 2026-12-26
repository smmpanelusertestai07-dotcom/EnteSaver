// The match card of MONSOON BAY against real players (UI/Screens/Loading/Loading.Bay.cs): the page of the match against bots, but
// nothing of bots on it, and the same page again over the match.
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game.Online;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    public sealed class LoadingBayTests
    {
        static readonly Vector2 SCREEN = new Vector2(1280f, 720f);
        SmalluiServices services;

        [SetUp]
        public void ASeatOnTheBigMap()
        {
            services = new SmalluiServices();
            Services.Register<ISceneFlow>(new FakeSceneFlow());
            Loading.ForgetTheCardForTests();
            services.Game.TeamMatch = Searches.SeatMatch(new MatchSeat { Room = "q-bay", Slot = 7, Team = 7, Mode = 4, Map = 3 });
        }

        [TearDown]
        public void NothingLeft()
        {
            Loading.ForgetTheCardForTests();
            services.Dispose();
        }

        static List<string> Words(VisualElement page) => page.Query<Label>().ToList().ConvertAll(l => l.text);

        [Test]
        public void TheCardSaysWhatAwaitsHimThere()
        {
            Loading card = Loading.StartMatch(new VisualElement(), SCREEN);
            List<string> words = Words(card);
            Assert.That(card.Q<Label>("MatchArena").text, Is.EqualTo("MONSOON BAY"));
            Assert.That(card.Q<Label>("MatchMode").text, Is.EqualTo(Loading.BAY_LINE));
            foreach (string chip in new[] { "UP TO 20 PLAYERS", "9 MINUTES", "ONLINE" })
                Assert.That(words, Does.Contain(chip));
            Assert.That(string.Join("|", words), Does.Not.Contain("FIRST TO").And.Not.Contain("1 VS 1").And.Not.Contain("LONE WOLF").And.Not.Contain("BOT"));
            Assert.That(card.Topic, Is.EqualTo(Loading.BAY_TOPIC), "no lesson about rounds or the ring, which are not there");
        }

        [Test]
        public void EachMatchHasItsNextTipAndThePageOverTheMatchIsTheSame()
        {
            var tips = new HashSet<string>();
            for (int i = 0; i < Loading.BAY_TIPS.Count; i++)
            {
                Loading card = Loading.StartMatch(new VisualElement(), SCREEN);
                string tip = Words(card).Find(w => Loading.BAY_TIPS.Contains(w));
                Assert.That(tip, Is.Not.Null);
                tips.Add(tip);
                Assert.That(Words(Loading.StartCover(new VisualElement(), SCREEN)), Is.EqualTo(Words(card)), "word for word");
            }
            Assert.That(tips.Count, Is.EqualTo(Loading.BAY_TIPS.Count));
            Loading.ForgetTheCardForTests();
            Loading back = Loading.StartCover(new VisualElement(), SCREEN);        // (gone back to after the app was opened again)
            Assert.That((back.Q<Label>("MatchArena").text, back.Topic), Is.EqualTo(("MONSOON BAY", Loading.BAY_TOPIC)));
        }
    }
}
