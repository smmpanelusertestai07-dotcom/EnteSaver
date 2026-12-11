// matchmake lane, tests only: Assets/WolfArena/Tests/UI/Search/OnlineMatchSeatedTests.cs (EditMode, WolfArena.UI.Tests).
// Game/Online/OnlineMatch.Seated.cs: the TeamArenaNet scene plays the seat the lobby's search found (Searches.TakeSeated,
// OnlineMatch.BeginSeated) instead of searching again: nothing without a seat (the scene's own search then), the seat's
// url and ticket straight into the match session (here a url no match socket takes: the match fails at once on
// "connect" and gives the seat back with {leave: true}, no new ask), one match an OnlineMatch.
using System;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Game.Online;
using WolfArena.Net.Protocol.Match;
using WolfArena.Server;
using Object = UnityEngine.Object;

namespace WolfArena.UI.Tests
{
    public class OnlineMatchSeatedTests
    {
        /// Sockets the test never expects to be made.
        sealed class NoNet : INetFactory
        {
            public IWebSocketPeer NewWebSocket() => throw new InvalidOperationException("no socket in this test");
            public IUdpPeer NewUdp() => throw new InvalidOperationException("no socket in this test");
        }

        TicketDesk desk;
        GameObject go;

        [SetUp]
        public void SetUp()
        {
            desk = new TicketDesk();
            Searches.ResetForTests();
            go = new GameObject("Online match");
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(go);
            Searches.ResetForTests();
        }

        MatchSearch SeatedSearch(string url)
        {
            MatchSearch s = desk.NewSearch();
            s.Quick((int)MatchMode.Duo, MatchProtocol.Proto, MatchProtocol.Numbers);
            desk.Seat((int)MatchMode.Duo, url);
            Assert.That(s.State, Is.EqualTo(MatchSearchState.Seated));
            return s;
        }

        [Test]
        public void WithoutASeatTheSceneSearchesItself()
        {
            var match = go.AddComponent<OnlineMatch>();
            Assert.That(match.BeginSeated(null, new NoNet(), false), Is.False);
            MatchSearch asking = desk.NewSearch();
            asking.Quick((int)MatchMode.Solo, MatchProtocol.Proto, MatchProtocol.Numbers);
            Assert.That(match.BeginSeated(asking, new NoNet(), false), Is.False, "still asking: no seat");
            Assert.That(match.State, Is.EqualTo(OnlineMatchState.Idle));
            Assert.That(match.Search, Is.Null);
        }

        [Test]
        public void TheSeatGoesStraightToTheMatchSession()
        {
            MatchSearch s = SeatedSearch("http://127.0.0.1:1/match");
            int asks = desk.Searches;
            var match = go.AddComponent<OnlineMatch>();
            int done = 0;
            match.Done += _ => done++;
            Assert.That(match.BeginSeated(s, new NoNet(), false), Is.True);
            Assert.That(match.Search, Is.SameAs(s));
            Assert.That(match.Mode, Is.EqualTo((int)MatchMode.Duo), "the seat's mode");
            Assert.That(match.State, Is.EqualTo(OnlineMatchState.Failed), "not a match url: no socket");
            Assert.That(match.Err, Is.EqualTo("connect"));
            Assert.That(done, Is.EqualTo(1));
            Assert.That(desk.Leaves, Is.EqualTo(1), "the seat given back");
            Assert.That(desk.Searches, Is.EqualTo(asks), "no new ask: the lobby's seat is played");
        }

        [Test]
        public void AnOnlineMatchPlaysOneMatch()
        {
            var match = go.AddComponent<OnlineMatch>();
            match.BeginSeated(SeatedSearch("http://127.0.0.1:1/match"), new NoNet(), false);
            Assert.Throws<InvalidOperationException>(() =>
                match.BeginSeated(SeatedSearch("http://127.0.0.1:1/match"), new NoNet(), false));
        }
    }
}
