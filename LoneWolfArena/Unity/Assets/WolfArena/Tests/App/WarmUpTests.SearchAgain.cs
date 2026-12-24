// search lane, tests only: Assets/WolfArena/Tests/App/WarmUpTests.SearchAgain.cs (PlayMode, WolfArena.App.Tests).
// The same scenes and the same desk (WarmUpTests.cs) for a QUICK MATCH whose opponent left before the first fight, found from the lobby
// or behind a warm-up: back in the lobby it is searched again by itself, and the notice says so. What ends count for it: SearchAgainTests.
using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game.Online;
using WolfArena.Net.Protocol.Match;
using WolfArena.UI;

namespace WolfArena.App.Tests
{
    public partial class WarmUpTests
    {
        [UnityTest, Timeout(300000)]
        public IEnumerator AMatchTheOpponentLeftBeforeItsFirstFightIsSearchedAgain([Values(false, true)] bool afterAWarmUp)
        {
            Lobby lobby = null;
            if (afterAWarmUp)
            {
                yield return WarmUp(l => lobby = l);
                yield return InTheArena(null, _ => { });
                reply = Seat;
            }
            else
            {
                reply = Seat;
                Services.Get<ISceneFlow>().GotoLobby();
                yield return TheLobby(null, l => lobby = l);
                lobby.StartButton.EmitPressed();
                mine = MatchmakeHooks.Online.Quick.Search;
            }
            TeamArenaNetEntry entry = null;
            yield return TheRealMatch(e => entry = e);
            reply = Nobody;
            OnlineMatch match = entry.Match;
            var room = new QuickRoom(net.Last);
            room.Peer.Open();
            yield return Until(() => room.Peer.Out.Count > 0, "HELLO", 5f);
            room.InTheFirstPrep();
            yield return Until(() => match.State == OnlineMatchState.Playing && match.Session.Client.View.HasRound, "the room's first PREP", 5f);
            int before = Searched().Count;
            room.Result(ResultReason.OtherSideLeft);
            var end = match.GetComponent<OnlineEnd>();
            yield return Until(() => end.Kind == OnlineEndKind.OtherLeft, "the other side left", 5f);
            Assert.That(NetarenaHooks.SearchesAgain(end), Is.True);
            Assert.That(matchHud.Words, Has.Member("ShowCenter OPPONENT LEFT|THE MATCH DID NOT START"));
            Lobby back = null;
            yield return TheLobby(lobby, l => back = l);
            yield return Until(() => Searched().Count > before, "START goes by itself", 5f);
            GDict ask = Searched()[before];
            Assert.That(ask.Get("mode"), Is.EqualTo((long)MatchMode.Solo), "a 1 VS 1 again");
            Assert.That(ask.Get("q"), Is.Not.EqualTo("q1"), "a new search");
            Assert.That(ask.Has("group"), Is.False);
            Assert.That(Lobby.SearchKind(), Is.EqualTo("quick"));
            Assert.That(back.Dialogs.Modal, Is.Not.Null, "the notice");
            Assert.That(back.Dialogs.Modal.Query<Label>().ToList().Exists(l => l.text.EndsWith(" Searching again.", StringComparison.Ordinal)), Is.True,
                "says that it searches again");
            yield return null;
            yield return null;
            Assert.That(UiLayout.IsVisible(back.MatchingPlate), Is.True, "MATCHING... under it");
            Assert.That(Offer(back) == null || !Seen(Offer(back)), Is.True, "the offer waits until the notice is closed");
            back.Dialogs.CloseModal();
            yield return Until(() => Offer(back) != null && Seen(Offer(back)), "then it is there", 5f);
            foreach (GDict one in Searched().GetRange(before, Searched().Count - before))
                Assert.That(one.Get("q"), Is.EqualTo(ask.Get("q")), "one search");
            NothingCounted();
        }
    }
}
