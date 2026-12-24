// search lane, tests only: Assets/WolfArena/Tests/UI/Search/LobbyWarmUpTests.cs (EditMode, WolfArena.UI.Tests).
// UI/Screens/Search/LobbyOnline.WarmUp.cs on a fake lobby and the fake ticket desk: when WARM UP WITH A BOT is offered (after
// 8 s, at once to a player who never finished a match against people; never over a popup, for a group, a challenge that waits, a
// room, or while something loads), what its tap does, and who has the search in every moment after it: behind the match, in the next
// lobby (its clock, its q, its X), a seat that comes in the warm-up's loading card, with the way to the lobby already
// taken, or on the way itself; why it ended, said by the lobby (UPDATE NEEDED, the ban, no server); a challenge that
// waits as the lobby goes, a group, a match begun another way.
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game.Online;
using WolfArena.Net.Protocol;
using WolfArena.Net.Protocol.Match;
using WolfArena.Net.Protocol.Tests.Social;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    public class LobbyWarmUpTests
    {
        TicketDesk desk;
        FakeLobby lobby;
        FakeAudio audio;
        GameState game;
        Cloud cloud;
        UiFonts fonts;
        LobbyOnline online;
        MemRelay relay;                  // the relay in memory, with this phone and a friend's (TwoPhones)
        MemRelay.Phone friend, me;

        [SetUp]
        public void SetUp()
        {
            Services.Reset();
            Searches.ResetForTests();
            BanNotice.ResetForTests();
            fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            audio = new FakeAudio();
            Services.Register<IAudio>(audio);
            game = SearchGame.Make();
            Services.Register(game);
            desk = new TicketDesk();
            lobby = new FakeLobby();
            cloud = null;
            relay = null;
            online = new LobbyOnline(desk.NewSearch, () => cloud);
        }

        [TearDown]
        public void TearDown()
        {
            if (relay != null)
                ChallengePhones.Forget();
            BanNotice.ResetForTests();
            Searches.ResetForTests();
            Services.Reset();
            fonts.Dispose();
        }

        /// This player has finished a match against people.
        void MetPeople()
        {
            game.CountMatch("lonewolf");
            game.RecordMatch(new GDict { ["mode_id"] = "lonewolf", ["won"] = true, ["enemy"] = "RAVEN" });
        }

        /// LONE WOLF SOLO's START on `l`, the first ask answered "wait".
        void Search(ISearchLobby l)
        {
            Assert.That(online.Start(l, "quick", 1), Is.EqualTo(""));
            desk.Wait(1, 2000);
        }

        /// `seconds` of frames, each ask answered "wait" at once.
        void Run(double seconds)
        {
            for (double t = 0.0; t < seconds - 1e-9; t += 0.1)
            {
                online.Process(0.1);
                if (desk.Open > 0)
                    desk.Wait(1, 2000);
            }
        }

        /// Frames until the next ask is out.
        void UntilAsked()
        {
            for (int i = 0; i < 200 && desk.Open == 0; i++)
                online.Process(0.1);
            Assert.That(desk.Open, Is.EqualTo(1), "an ask is out");
        }

        /// The search in the warm-up's match: its lobby is gone.
        void InTheWarmUp()
        {
            Search(lobby);
            online.WarmUp();
            Assert.That(online.Behind.Searching, Is.True);
            online.LobbyGone();
            Assert.That(online.CurrentLobby, Is.Null);
        }

        string Notice(FakeLobby l) => l.Find("NoticeText")?.text;

        /// This phone and a friend's, both online (whole Clouds on the relay in memory).
        void TwoPhones()
        {
            ChallengePhones.Fresh();
            (relay, friend, me) = ChallengePhones.TwoPhones();
            cloud = me.C;
        }

        // ------------------------------------------------------------------------------------- the offer

        [Test]
        public void TheWarmUpIsOfferedAfterEightSeconds()
        {
            MetPeople();
            Assert.That(online.OffersWarmUp, Is.False, "nothing searches");
            Search(lobby);
            Assert.That(online.OffersWarmUp, Is.False);
            Run(7.8);
            Assert.That(online.OffersWarmUp, Is.False, "not yet");
            Run(0.4);
            Assert.That(online.OffersWarmUp, Is.True);
            Run(60.0);
            Assert.That(online.OffersWarmUp, Is.True, "it stays until it is taken");
            Assert.That(lobby.Loads, Is.Empty, "nothing starts by itself");
            online.CancelSearch();
            Assert.That(online.OffersWarmUp, Is.False, "CANCEL as ever");
        }

        [Test]
        public void APlayerWhoNeverFinishedAMatchAgainstPeopleIsOfferedItAtOnce()
        {
            Search(lobby);
            Assert.That(online.OffersWarmUp, Is.True);
        }

        [Test]
        public void TheOfferWaitsForWhatIsOpenOverTheLobby()
        {
            Search(lobby);
            lobby.Dialogs.Notice("YOUR NAME", "...");                 // (the first start's name box, any popup or page)
            Assert.That(online.OffersWarmUp, Is.False);
            online.WarmUp();
            Assert.That(lobby.Loads, Is.Empty, "and its tap does nothing");
            lobby.Dialogs.CloseModal();
            Assert.That(online.OffersWarmUp, Is.True);
            lobby.Covered = true;                                     // (a panel or a window of the lobby's own)
            Assert.That(online.OffersWarmUp, Is.False);
            lobby.Covered = false;
            lobby.StartDisabled = true;                               // (a match loads)
            Assert.That(online.OffersWarmUp, Is.False);
        }

        [Test]
        public void OnlyTheQuickMatchIsOfferedAWarmUp()
        {
            Assert.That(online.Start(lobby, "team_search", 2), Is.EqualTo(""));
            desk.Wait(1);
            Run(20.0);
            Assert.That(online.SearchKind(), Is.EqualTo("group"));
            Assert.That(online.OffersWarmUp, Is.False, "a DUO search has none");
            online.WarmUp();
            Assert.That(lobby.Loads, Is.Empty);
            Assert.That(online.Behind.On, Is.False);
        }

        [Test]
        public void AChallengeThatWaitsForAnAnswerHidesTheOffer()
        {
            TwoPhones();
            Search(lobby);
            Assert.That(online.OffersWarmUp, Is.True);
            ChallengePhones.Challenge(relay, friend, me);
            Assert.That(cloud.AnswerWaiting(), Is.True);
            online.Process(0.1);
            Assert.That(online.Quick.Held, Is.True);
            Assert.That(online.OffersWarmUp, Is.False);
        }

        // ------------------------------------------------------------------------------------- the tap

        [Test]
        public void WarmUpWithABotLoadsAPracticeMatchAndTheSearchGoesOn()
        {
            Search(lobby);
            Run(3.0);
            string q = online.Quick.Search.Q;
            game.Practice = true;
            game.TeamMatch = Searches.OfflineMatch(2, "training", 1, "TESTER", "");
            online.WarmUp();
            Assert.That(lobby.Loads, Is.EqualTo(new[] { false }), "a match on this phone, loaded as START loads it");
            Assert.That(game.Practice, Is.False, "against a bot, not the target dummy");
            Assert.That(game.TeamMatch.IsEmpty(), Is.True, "1 against 1");
            Assert.That(online.Quick, Is.Null, "the lobby has it no more");
            Assert.That(online.Behind.Searching, Is.True, "one owner: the search behind the match");
            Assert.That(online.SearchKind(), Is.EqualTo("quick"));
            Assert.That(online.SearchElapsed(), Is.EqualTo(3.0).Within(1e-6));
            online.LobbyGone();                                        // (the match's scene comes)
            Assert.That(desk.Leaves, Is.EqualTo(0), "the lobby's going does not end it");
            int before = desk.Searches;
            Run(20.0);
            Assert.That(desk.Searches - before, Is.InRange(4, 6), "asked about every 4 s");
            Assert.That(desk.Last.Get("q"), Is.EqualTo(q), "the same search");
            Assert.That(online.Behind.Line, Is.EqualTo("SEARCHING 0:23"));
            online.WarmUp();
            Assert.That(lobby.Loads.Count, Is.EqualTo(1), "a second tap does nothing");
        }

        [Test]
        public void WhenNoMatchMayLoadTheSearchStaysTheLobbys()
        {
            var held = new HeldLobby();
            Search(held);
            online.WarmUp();                                          // (a paid match holds this phone: its notice, nothing loads)
            Assert.That(held.Asked, Is.EqualTo(1));
            Assert.That(online.Behind.On, Is.False);
            Assert.That(online.Quick, Is.Not.Null);
            Assert.That(online.Quick.Searching, Is.True);
            Assert.That(desk.Leaves, Is.EqualTo(0));
            UntilAsked();
            desk.Seat((int)MatchMode.Solo);
            Assert.That(held.Online, Is.EqualTo(1), "its seat loads the match as ever");
        }

        /// A lobby on which no match on this phone may load (Lobby.LoadMatch(false) with ServerApi.LocalMatchWhy).
        sealed class HeldLobby : ISearchLobby
        {
            public int Asked, Online;

            public HeldLobby()
            {
                Root = new VisualElement { name = "Lobby" };
                Dialogs = new CoinsFrame(Root);
            }

            public VisualElement Root { get; }
            public IPopupFrame Dialogs { get; }
            public bool StartDisabled { get; private set; }

            public void LoadMatch(bool online)
            {
                if (online)
                {
                    StartDisabled = true;
                    Online++;
                }
                else
                    Asked++;
            }

            public void UpdateStartGate() { }
            public void OpenFriends(string kind) { }
            public bool Bare => true;
            public bool Uncovered => true;
            public bool Leaving => false;
            public void JoinInvite(GDict card) { }
            public void Toast(string text, string caption) { }
        }

        // ------------------------------------------------------------------------------------- back in the lobby

        [Test]
        public void BackInTheLobbyTheSearchGoesOnAsIfItHadNeverBeenLeft()
        {
            InTheWarmUp();
            Run(41.0);
            string q = desk.Last.Get("q") as string;
            var next = new FakeLobby();
            Assert.That(online.SearchKind(), Is.EqualTo("quick"), "the new lobby's plate shows it before the lobby is even served");
            Assert.That(online.SearchElapsed(), Is.EqualTo(41.0).Within(0.11));
            online.Attach(next);
            Assert.That(online.Behind.On, Is.False, "the lobby has it again");
            Assert.That(online.Quick.Searching, Is.True);
            Assert.That(online.SearchElapsed(), Is.EqualTo(41.0).Within(0.11), "with its clock");
            Assert.That(Notice(next), Is.Null);
            Assert.That(next.Loads, Is.Empty);
            int before = desk.Searches;
            Run(10.0);
            Assert.That(desk.Searches - before, Is.InRange(4, 6), "every 2 s again, as the match server says");
            Assert.That(desk.Last.Get("q"), Is.EqualTo(q));
            Assert.That(online.OffersWarmUp, Is.True, "and the warm-up is offered again");
            Assert.That(desk.Leaves, Is.EqualTo(0));
            online.CancelSearch();
            Assert.That(online.SearchKind(), Is.EqualTo(""));
            Assert.That(desk.Leaves, Is.EqualTo(1), "CANCEL there ends it");
        }

        [Test]
        public void TheSeatOfASearchThatCameBackLoadsTheMatchFromTheLobby()
        {
            InTheWarmUp();
            Run(12.0);
            var next = new FakeLobby();
            online.Attach(next);
            UntilAsked();
            desk.Seat((int)MatchMode.Solo);
            Assert.That(next.Loads, Is.EqualTo(new[] { true }));
            Assert.That(Searches.TakeSeated(), Is.Not.Null);
        }

        [Test]
        public void CancelBeforeTheLobbyIsServedEndsTheSearchToo()
        {
            InTheWarmUp();
            Run(12.0);
            online.CancelSearch();
            Assert.That(desk.Leaves, Is.EqualTo(1));
            Assert.That(online.SearchKind(), Is.EqualTo(""));
            var next = new FakeLobby();
            online.Attach(next);
            Assert.That(next.Dialogs.Modal, Is.Null, "the player's own wish: nothing to say");
            Assert.That(online.Behind.On, Is.False);
        }

        [Test]
        public void StopSearchingInTheWarmUpLeavesALobbyWithoutASearch()
        {
            InTheWarmUp();
            Run(12.0);
            online.Behind.Stop();
            Assert.That(desk.Leaves, Is.EqualTo(1));
            var next = new FakeLobby();
            online.Attach(next);
            Assert.That(online.SearchKind(), Is.EqualTo(""));
            Assert.That(next.Dialogs.Modal, Is.Null);
            Search(next);
            Assert.That(online.SearchElapsed(), Is.EqualTo(0.0), "START begins a new one");
        }

        // ------------------------------------------------------------------------------------- the seat

        [Test]
        public void ASeatInTheWarmUpsLoadingCardLoadsTheRealMatchInItsPlace()
        {
            Search(lobby);
            online.WarmUp();
            UntilAsked();
            MatchSearch s = null;
            desk.Seat((int)MatchMode.Solo);
            online.Process(0.016);
            Assert.That(lobby.Loads, Is.EqualTo(new[] { false, true }), "the real match's card in the warm-up's place");
            Assert.That(game.TeamMatch.Get("online"), Is.EqualTo(true));
            Assert.That(game.TeamMatch.Get("size"), Is.EqualTo(1L));
            Assert.That(audio.Played.FindAll(p => p.name == "match_found").Count, Is.EqualTo(1));
            s = Searches.TakeSeated();
            Assert.That(s, Is.Not.Null, "the match's scene has the seat");
            Assert.That(online.Behind.On, Is.False);
            for (int i = 0; i < 20; i++)
                online.Process(0.1);
            online.LobbyGone();
            Assert.That(lobby.Loads.Count, Is.EqualTo(2), "once");
            Assert.That(desk.Leaves, Is.EqualTo(0), "the seat is kept");
        }

        [Test]
        public void ASeatWhileTheWarmUpsSceneIsOnItsWayWaitsForIt()
        {
            Search(lobby);
            online.WarmUp();
            lobby.Leaving = true;                                     // (its card asked for the scene: nothing loads here any more)
            UntilAsked();
            desk.Seat((int)MatchMode.Solo);
            for (int i = 0; i < 5; i++)
                online.Process(0.016);
            Assert.That(lobby.Loads, Is.EqualTo(new[] { false }));
            Assert.That(online.Behind.State, Is.EqualTo(BehindState.Found));
            online.LobbyGone();
            Assert.That(desk.Leaves, Is.EqualTo(0));
            // the warm-up's scene is up: OPPONENT FOUND there, then PlaySeat
            Assert.That(online.PlaySeat(), Is.True);
            Assert.That(game.Online, Is.True);
            Assert.That(game.TeamMatch.Get("online"), Is.EqualTo(true));
            Assert.That(Searches.TakeSeated(), Is.Not.Null);
            Assert.That(online.PlaySeat(), Is.False, "once");
        }

        [Test]
        public void ASeatWithTheAppOnItsWayToAnotherSceneWaits()
        {
            bool loading = false;
            online.SceneOnItsWay = () => loading;
            Search(lobby);
            online.WarmUp();
            loading = true;
            UntilAsked();
            desk.Seat((int)MatchMode.Solo);
            online.Process(0.016);
            Assert.That(lobby.Loads, Is.EqualTo(new[] { false }), "one load at a time");
            loading = false;
            online.Process(0.016);
            Assert.That(lobby.Loads, Is.EqualTo(new[] { false, true }));
        }

        [Test]
        public void ASeatOnTheWayBackToTheLobbyIsPlayedFromTheLobby()
        {
            InTheWarmUp();
            UntilAsked();
            desk.Seat((int)MatchMode.Solo);                           // (in the same frame as BACK, or while the lobby loads)
            online.Process(0.016);
            Assert.That(online.Behind.State, Is.EqualTo(BehindState.Found));
            Assert.That(audio.Played.FindAll(p => p.name == "match_found").Count, Is.EqualTo(0));
            var next = new FakeLobby();
            online.Attach(next);
            Assert.That(next.Loads, Is.EqualTo(new[] { true }), "never lost, never twice");
            Assert.That(audio.Played.FindAll(p => p.name == "match_found").Count, Is.EqualTo(1));
            Assert.That(Searches.TakeSeated(), Is.Not.Null);
            Assert.That(desk.Leaves, Is.EqualTo(0));
            Assert.That(online.Behind.On, Is.False);
        }

        [Test]
        public void TheSeatOfTheQuickMatchIsKnownAsLongAsItsMatchIsOn()
        {
            // (a match of it that never began is searched again: App/NetarenaHooks.cs)
            Search(lobby);
            UntilAsked();
            desk.Seat((int)MatchMode.Solo);
            MatchSearch first = Searches.TakeSeated();
            Assert.That(first, Is.Not.Null);
            Assert.That(online.QuickSeat, Is.SameAs(first), "from the lobby");

            var next = new FakeLobby();
            online.Attach(next);
            Search(next);
            online.WarmUp();
            online.LobbyGone();
            UntilAsked();
            desk.Seat((int)MatchMode.Solo);
            Assert.That(online.PlaySeat(), Is.True);
            MatchSearch second = Searches.TakeSeated();
            Assert.That(second, Is.Not.Null.And.Not.SameAs(first));
            Assert.That(online.QuickSeat, Is.SameAs(second), "from a warm-up");

            var third = new FakeLobby();
            online.Attach(third);
            Assert.That(online.Start(third, "team_search", 2), Is.EqualTo(""));
            desk.Seat((int)MatchMode.Duo);
            Assert.That(third.Loads, Is.EqualTo(new[] { true }));
            Assert.That(online.QuickSeat, Is.Null, "a DUO search's is none");
        }

        // ------------------------------------------------------------------------------------- why it ended

        [Test]
        public void AnUpdateNeededIsSaidInTheLobbyAfterwards()
        {
            InTheWarmUp();
            UntilAsked();
            desk.Fail("version");
            Assert.That(online.Behind.Line, Is.EqualTo("SEARCH STOPPED"));
            Assert.That(online.SearchKind(), Is.EqualTo(""));
            var next = new FakeLobby();
            online.Attach(next);
            Assert.That(next.Root.Q("UpdateNeeded"), Is.Not.Null);
            Assert.That(next.Texts(), Does.Contain(ServerApi.UPDATE_TITLE));
        }

        [Test]
        public void ABanIsSaidInTheLobbyAfterwards()
        {
            InTheWarmUp();
            UntilAsked();
            desk.Fail("banned", new GDict { ["until"] = 0L, ["level"] = 3L, ["reason"] = "aim" });
            Assert.That(online.Behind.Line, Is.EqualTo("SEARCH STOPPED"));
            var next = new FakeLobby();
            online.Attach(next);
            Assert.That(BanNotice.Current, Is.Not.Null, "why, and until when");
            Assert.That(BanNotice.Current.Reason, Is.EqualTo("aim"));
            Assert.That(Notice(next), Is.Null, "no second notice under it");
        }

        [TestCase("maintenance")]
        [TestCase("closed")]
        [TestCase("integrity")]
        public void AnyOtherReasonIsTheNoticeOfAQuickMatch(string err)
        {
            InTheWarmUp();
            UntilAsked();
            desk.Fail(err);
            var next = new FakeLobby();
            online.Attach(next);
            Assert.That(next.Texts(), Does.Contain(QuickSearch.TITLE));
            Assert.That(Notice(next), Is.EqualTo(Searches.FailText(err)));
            var third = new FakeLobby();
            online.Attach(third);
            Assert.That(third.Dialogs.Modal, Is.Null, "said once");
        }

        [Test]
        public void AServerThatStaysAwayIsSaidInTheLobbyAfterwards()
        {
            InTheWarmUp();
            for (int i = 0; i < 1200 && online.Behind.Searching; i++)
            {
                online.Process(0.1);
                if (desk.Open > 0)
                    desk.Fail("net");
            }
            Assert.That(online.Behind.Line, Is.EqualTo("SEARCH STOPPED"));
            var next = new FakeLobby();
            online.Attach(next);
            Assert.That(Notice(next), Is.EqualTo(ServerApi.NO_ANSWER));
        }

        [Test]
        public void ASearchThatFailsUnderTheLoadingCardIsSaidInTheLobbyToo()
        {
            Search(lobby);
            online.WarmUp();
            UntilAsked();
            desk.Fail("version");
            online.Process(0.1);
            Assert.That(lobby.Dialogs.Modal, Is.Null, "nothing over the card of the match that loads");
            Assert.That(lobby.Loads, Is.EqualTo(new[] { false }), "which goes on");
            online.LobbyGone();
            Assert.That(online.Behind.On, Is.True);
            Assert.That(online.Behind.Line, Is.EqualTo("SEARCH STOPPED"), "said in the match, once it is in sight");
            var next = new FakeLobby();
            online.Attach(next);
            Assert.That(next.Root.Q("UpdateNeeded"), Is.Not.Null, "and why in the lobby after it");
        }

        // ------------------------------------------------------------------------------------- other people

        [Test]
        public void AChallengeThatStillWaitsAsTheLobbyGoesIsAnsweredNoAndTheSearchGoesOn()
        {
            TwoPhones();
            var answers = new List<bool>();
            friend.C.InviteAnswered += (accepted, _) => answers.Add(accepted);
            Search(lobby);
            online.WarmUp();
            ChallengePhones.Challenge(relay, friend, me);             // (its popup came under the loading card)
            int before = desk.Searches;
            Run(1.0);
            Assert.That(cloud.AnswerWaiting(), Is.True, "while the lobby is there it waits");
            online.LobbyGone();
            Run(9.0);
            Assert.That(cloud.AnswerWaiting(), Is.False, "nobody can answer it in a match");
            Assert.That(online.Behind.Searching, Is.True);
            Assert.That(desk.Leaves, Is.EqualTo(0), "the search did not wait for it");
            Assert.That(desk.Searches, Is.GreaterThan(before + 1));
            relay.Run(2.0);
            Assert.That(answers, Is.EqualTo(new[] { false }), "the friend hears the no at once, not after 25 s");
        }

        [Test]
        public void AChallengeThatComesInTheWarmUpIsAnsweredNoAsInEveryMatch()
        {
            TwoPhones();
            var answers = new List<bool>();
            friend.C.InviteAnswered += (accepted, _) => answers.Add(accepted);
            InTheWarmUp();                                            // (no lobby listens: Cloud.Invited is null)
            Run(5.0);
            Assert.That(friend.C.Invite(me.Id), Is.True);
            relay.Run(2.0);
            Run(5.2);
            Assert.That(answers, Is.EqualTo(new[] { false }));
            Assert.That(online.Behind.Searching, Is.True, "the search goes on");
            Assert.That(online.Behind.Line, Is.EqualTo("SEARCHING 0:10"));
            Assert.That(desk.Leaves, Is.EqualTo(0));
        }

        [Test]
        public void TheSearchStopsWhenAMatchBeganAnotherWay()
        {
            cloud = new Cloud(null, null, null, null, null, null);
            InTheWarmUp();
            Run(5.0);
            cloud.InSession = true;
            Run(0.2);
            Assert.That(online.Behind.State, Is.EqualTo(BehindState.Stopped));
            Assert.That(desk.Leaves, Is.EqualTo(1));
            Assert.That(online.Behind.Line, Is.EqualTo("SEARCH STOPPED"), "said, never a silent dead line");
        }

        [Test]
        public void TheSearchStopsWhenAFriendCameIntoTheGroup()
        {
            cloud = new Cloud(null, null, null, null, null, null);
            InTheWarmUp();
            Run(5.0);
            var members = new List<object>();
            foreach (string id in new[] { "a", "b" })
                members.Add(new GDict { ["id"] = id, ["name"] = "PLAYER " + id });
            cloud.MyId = "a";
            cloud.Group = new GDict { ["gid"] = "g1", ["leader"] = "a", ["members"] = members };
            Assert.That(cloud.InGroup(), Is.True);
            Run(0.2);
            Assert.That(online.Behind.State, Is.EqualTo(BehindState.Stopped), "a group never plays 1 against 1");
            Assert.That(desk.Leaves, Is.EqualTo(1));
        }

        // ------------------------------------------------------------------------------------- every frame

        [Test]
        public void AFrameOfTheWarmUpAllocatesNothing()
        {
            cloud = new Cloud(null, null, null, null, null, null);
            Assert.That(online.Start(lobby, "quick", 1), Is.EqualTo(""));
            desk.Wait(1, 30000);
            QuietFrame.AllocatesNothing(() =>
            {
                online.Process(0.001);
                _ = online.OffersWarmUp;
            }, "a frame of the search with its offer");
            online.WarmUp();
            online.LobbyGone();
            online.Process(0.1);
            QuietFrame.AllocatesNothing(() =>
            {
                online.Process(0.001);
                online.SearchKind();
                online.SearchElapsed();
                online.SearchStatus();
            }, "a frame of the search behind a warm-up");
        }
    }
}
