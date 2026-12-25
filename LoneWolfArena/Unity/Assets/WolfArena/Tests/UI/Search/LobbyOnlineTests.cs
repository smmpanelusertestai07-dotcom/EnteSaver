// matchmake lane, tests only: Assets/WolfArena/Tests/UI/Search/LobbyOnlineTests.cs (EditMode, WolfArena.UI.Tests).
// UI/Screens/Search/LobbyOnline.cs (lobby.gd's search side) on a fake lobby and a fake ticket desk: the routes and
// their texts; tests/quick_check.gd's lone search (the search tab's answers: no popup, the time runs, the X stops it);
// tests/team_lobby_check.gd's _team_search (LONE WOLF DUO: no popup, PLAYERS 1/4, no word of bots, the line the
// estimate or CONNECTING..., no match after 3.5 s with LW_FILL_S=3, the X stops it) and _quick_clears; a seat loading the
// online match (LobbyFriends._on_net_session) and handed to the match scene; UPDATE NEEDED, a ban and the other errors;
// the group's answers from the Cloud; FILL EMPTY PLACES while a code join is pending; every frame's work allocating
// nothing.
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game.Online;
using WolfArena.Net.Protocol;
using WolfArena.Net.Protocol.Match;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    public class LobbyOnlineTests
    {
        TicketDesk desk;
        FakeLobby lobby;
        FakeAudio audio;
        GameState game;
        Cloud cloud;
        UiFonts fonts;
        LobbyOnline online;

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
            online = new LobbyOnline(desk.NewSearch, () => cloud);
        }

        [TearDown]
        public void TearDown()
        {
            BanNotice.ResetForTests();
            Searches.ResetForTests();
            Services.Reset();
            fonts.Dispose();
        }

        /// A Cloud with nothing online (its group set by the test).
        static Cloud NewCloud() => new Cloud(null, null, null, null, null, null);

        /// A group of `n` (ids a, b, ...), led by `leader`, this phone "a".
        static void Group(Cloud c, int n, string leader)
        {
            var members = new List<object>();
            for (int i = 0; i < n; i++)
            {
                var m = new GDict();
                m["id"] = ((char)('a' + i)).ToString();
                m["name"] = "PLAYER " + ((char)('A' + i)).ToString();
                members.Add(m);
            }
            var g = new GDict();
            g["gid"] = "g1";
            g["leader"] = leader;
            g["members"] = members;
            c.Group = g;
            c.MyId = "a";
        }

        string Notice() => lobby.Find("NoticeText")?.text;

        [Test]
        public void QuickMatchShowsTheSearchTabNotAPopupAndTheXStopsIt()
        {
            game.TeamMatch = Searches.OfflineMatch(2, "training", 1, "TESTER", "");
            Assert.That(online.Start(lobby, "quick", 1), Is.EqualTo(""));
            Assert.That(game.TeamMatch.IsEmpty(), Is.True, "_quick_clears: no team match left over");
            Assert.That(lobby.Dialogs.Modal, Is.Null, "no popup of its own");
            Assert.That(online.SearchKind(), Is.EqualTo("quick"));
            Assert.That(online.SearchStatus(), Is.EqualTo("CONNECTING..."), "the match server has not answered yet");
            Assert.That(online.SearchElapsed(), Is.EqualTo(0.0));
            desk.Wait(1);
            for (int i = 0; i < 20; i++)
            {
                online.Process(0.25);
                if (desk.Open > 0)
                    desk.Wait(1);
            }
            Assert.That(online.SearchElapsed(), Is.EqualTo(5.0).Within(1e-9), "the tab's time runs (ALONE_S)");
            Assert.That(online.SearchStatus(), Is.EqualTo(""), "the tab's own ESTIMATED / STILL SEARCHING...");
            online.SearchPlayers(out int found, out int needed);
            Assert.That(found, Is.EqualTo(0));
            Assert.That(needed, Is.EqualTo(0), "no PLAYERS n/N for the 1 vs 1");
            Assert.That(lobby.Loads, Is.Empty, "a lone search pairs with nothing");
            online.CancelSearch();
            Assert.That(online.SearchKind(), Is.EqualTo(""));
            Assert.That(desk.Leaves, Is.EqualTo(1));
        }

        [Test]
        public void QuickMatchWithChallengesFromNobodySaysSoUnderQuickMatch()
        {
            game.Settings["challenges_from"] = GameState.CHALLENGES_NOBODY;
            Assert.That(online.Start(lobby, "quick", 1), Is.EqualTo(""));
            Assert.That(lobby.Find("NoticeText")?.text, Is.EqualTo(QuickSearch.NOBODY_TEXT));
            Assert.That(lobby.Texts(), Does.Contain("QUICK MATCH"));
            Assert.That(online.SearchKind(), Is.EqualTo(""));
            Assert.That(desk.Asks, Is.Empty);
        }

        [Test]
        public void WithoutTheServerOnlinePlayIsNotAvailable()
        {
            var bare = new LobbyOnline(() => null, () => null);
            Assert.That(bare.Start(lobby, "quick", 1), Is.EqualTo(ServerApi.CLOSED_TEXT));
            Assert.That(bare.Start(lobby, "team_search", 2), Is.EqualTo(ServerApi.CLOSED_TEXT));
            Assert.That(bare.SearchKind(), Is.EqualTo(""));
        }

        [Test]
        public void LoneWolfDuoSearchesRealPlayersInTheTabWithNoBots()
        {
            using (new FillSeconds("3"))
            {
                Assert.That(online.Start(lobby, "team_search", 2), Is.EqualTo(""));
                Assert.That(lobby.Dialogs.Modal, Is.Null, "no popup");
                Assert.That(online.SearchKind(), Is.EqualTo("group"));
                online.SearchPlayers(out int found, out int needed);
                Assert.That(found, Is.EqualTo(1));
                Assert.That(needed, Is.EqualTo(4), "PLAYERS 1/4");
                Assert.That(online.SearchStatus(), Is.EqualTo("CONNECTING..."), "(no match server answer yet)");
                Assert.That(online.SearchElapsed(), Is.LessThan(0.0), "the tab counts the group search's time itself");
                Assert.That(desk.Last.Get("mode"), Is.EqualTo((long)MatchMode.Duo));
                desk.Wait(1);
                Assert.That(online.SearchStatus(), Is.EqualTo(""), "the tab's ESTIMATED 0:10");
                for (int i = 0; i < 14; i++)        // 3.5 s: longer than the old LW_FILL_S
                {
                    online.Process(0.25);
                    if (desk.Open > 0)
                        desk.Wait(1);
                }
                Assert.That(lobby.Loads, Is.Empty, "the search loaded no match on its own");
                Assert.That(game.TeamMatch.IsEmpty(), Is.True);
                Assert.That(online.SearchKind(), Is.EqualTo("group"));
                foreach (string t in lobby.Texts())
                    Assert.That(t, Does.Not.Contain("BOT"), "the search mentions bots");
                online.CancelSearch();
                Assert.That(online.SearchKind(), Is.EqualTo(""), "the tab's X stops the search");
                online.SearchPlayers(out found, out needed);
                Assert.That(needed, Is.EqualTo(0));
                Assert.That(desk.Leaves, Is.EqualTo(1));
            }
        }

        [Test]
        public void TheTabCountsThePlayersTheMatchServerHasWaiting()
        {
            online.Start(lobby, "team_search", 4);
            desk.Wait(6);
            online.Process(0.0);
            online.SearchPlayers(out int found, out int needed);
            Assert.That(found, Is.EqualTo(6));
            Assert.That(needed, Is.EqualTo(8), "SQUAD: PLAYERS 6/8");
        }

        [Test]
        public void StartGroupsRefusals()
        {
            Assert.That(online.Start(lobby, "team_search", 3), Is.EqualTo("PICK DUO OR SQUAD"));
            Assert.That(online.Start(lobby, "team_search", 1), Is.EqualTo(""), "a solo's 1 VS 1 is QUICK MATCH");
            cloud = NewCloud();
            cloud.InSession = true;
            Assert.That(online.Start(lobby, "team_search", 2), Is.EqualTo("A MATCH IS ALREADY STARTING"));
            cloud.InSession = false;
            Group(cloud, 2, "b");
            Assert.That(online.Start(lobby, "team_search", 2), Is.EqualTo("ONLY THE LEADER CAN START"));
            Group(cloud, 2, "a");
            Assert.That(online.Start(lobby, "team_search", 1), Is.EqualTo("A GROUP CANNOT PLAY 1 VS 1: EXIT GROUP OR PICK DUO / SQUAD"));
            Assert.That(desk.Asks, Is.Empty);
            Assert.That(online.SearchKind(), Is.EqualTo(""));
        }

        [Test]
        public void FillEmptyPlacesOffSaysOnlyAWholeTeamStarts()
        {
            game.Settings["team_fill"] = false;
            Assert.That(online.Start(lobby, "team_search", 2), Is.EqualTo(
                "FILL EMPTY PLACES is off: no other players join your team, so only a whole team starts (2 players in DUO). Invite more players, or tick FILL EMPTY PLACES in the TEAM box (the team icon on the mode card)."));
            Assert.That(online.Start(lobby, "team_search", 4), Does.Contain("(4 players in SQUAD)"));
            Assert.That(desk.Asks, Is.Empty);
            Assert.That(LobbyOnline.FillNeeded(2, 1), Is.True);
            Assert.That(LobbyOnline.FillNeeded(2, 2), Is.False, "a DUO pair only searches for opponents");
            Assert.That(LobbyOnline.FillNeeded(2, 4), Is.False, "a DUO group of 4 plays 2 VS 2 among itself");
            Assert.That(LobbyOnline.FillNeeded(4, 3), Is.True);
            Assert.That(LobbyOnline.FillNeeded(4, 4), Is.False);
        }

        [Test]
        public void FillEmptyPlacesOffSaysSoWhileACodeJoinIsStillPending()
        {
            // (lobby.gd start_group reads Cloud.in_room: a code sent whose room has not answered yet is no room)
            game.Settings["team_fill"] = false;
            cloud = NewCloud();
            cloud.RoomCode = "123456";
            Assert.That(online.InRoom(), Is.True, "in_room_now counts the code");
            Assert.That(online.Start(lobby, "team_search", 2), Does.StartWith("FILL EMPTY PLACES is off"));
            Assert.That(desk.Asks, Is.Empty);
            Assert.That(online.SearchKind(), Is.EqualTo(""));
        }

        [Test]
        public void ASeatLoadsTheOnlineMatchAndGoesToTheMatchScene()
        {
            online.Start(lobby, "quick", 1);
            MatchSearch searched = online.Quick.Search;
            desk.Seat((int)MatchMode.Solo);
            Assert.That(lobby.Loads, Is.EqualTo(new[] { true }), "the online match loads (close_layers, LOADING)");
            Assert.That(game.TeamMatch.Get("online"), Is.EqualTo(true));
            Assert.That(game.TeamMatch.Get("size"), Is.EqualTo(1L));
            Assert.That(audio.Played, Does.Contain(("match_found", -2.0)));
            Assert.That(desk.Leaves, Is.EqualTo(0));
            Assert.That(online.SearchKind(), Is.EqualTo(""));
            Assert.That(Searches.TakeSeated(), Is.SameAs(searched), "the TeamArenaNet scene plays this seat");
            // back in the lobby: a new search of its own
            lobby.StartDisabled = false;
            online.Start(lobby, "quick", 1);
            Assert.That(online.Quick.Search, Is.Not.SameAs(searched));
            Assert.That(desk.Last.Get("q"), Is.EqualTo("q2"));
        }

        /// net_match.gd's OPPONENT FOUND: <NAME>, then the match card's VS <NAME>: here the seat loads the match at once, so the
        /// card says it; a server that names nobody leaves the card's VS PLAYER.
        [TestCase("PLAYER B", "PLAYER B")]
        [TestCase("josé <b>x</b>", "JOSE BXB")]
        [TestCase("", null)]
        public void AQuickMatchsCardNamesTheOpponent(string said, string shown)
        {
            online.Start(lobby, "quick", 1);
            desk.Answer(new ServerReply
            {
                Ok = true,
                Data = new GDict
                {
                    ["room"] = "room_1", ["slot"] = 0L, ["team"] = 0L, ["mode"] = (long)MatchMode.Solo, ["url"] = TicketDesk.SEAT_URL,
                    ["ticket"] = "payload.mac", ["vs"] = said,
                },
            });
            Assert.That(lobby.Loads, Is.EqualTo(new[] { true }));
            Assert.That(game.TeamMatch.Get("vs"), Is.EqualTo(shown));
        }

        [Test]
        public void ADuoSeatLoadsTheDuoMatch()
        {
            online.Start(lobby, "team_search", 2);
            desk.Seat((int)MatchMode.Duo);
            Assert.That(lobby.Loads, Is.EqualTo(new[] { true }));
            Assert.That(game.TeamMatch.Get("size"), Is.EqualTo(2L));
            Assert.That(game.TeamMatch.Get("mode_id"), Is.EqualTo("duo"));
            Assert.That(online.SearchKind(), Is.EqualTo(""));
            Assert.That(Searches.TakeSeated()?.Seat.Mode, Is.EqualTo((int)MatchMode.Duo));
        }

        [Test]
        public void ASeatWhileAMatchLoadsIsGivenBack()
        {
            online.Start(lobby, "quick", 1);
            lobby.StartDisabled = true;
            desk.Seat((int)MatchMode.Solo);
            Assert.That(lobby.Loads, Is.Empty);
            Assert.That(desk.Leaves, Is.EqualTo(1), "{leave: true}: the seat given up");
            Assert.That(Searches.TakeSeated(), Is.Null);
        }

        [Test]
        public void AnOldVersionShowsUpdateNeeded()
        {
            online.Start(lobby, "quick", 1);
            desk.Fail("version");
            Assert.That(lobby.Root.Q("UpdateNeeded"), Is.Not.Null);
            Assert.That(lobby.Texts(), Does.Contain(ServerApi.UPDATE_TITLE));
            Assert.That(online.SearchKind(), Is.EqualTo(""));
        }

        static GDict PayOrder() => new GDict { ["oid"] = "WA0123456789ABCDEF01234567", ["pack"] = "p10", ["coins"] = 10L, ["inr"] = "10.00", ["ttl"] = 180L };

        /// The PAY page (and its question LEAVE?) is open: QUICK MATCH leaves the queue, its tab stays, and it asks again once the
        /// page is closed.
        [Test]
        public void AQuickMatchWaitsWhileThePayPageIsOpen()
        {
            online.Start(lobby, "quick", 1);
            desk.Wait(1);
            CoinsBuy.OpenPay(lobby.Dialogs, PayOrder());
            int asks = desk.Searches;
            for (int i = 0; i < 40; i++)
                online.Process(1.0);
            Assert.That((desk.Leaves, desk.Searches), Is.EqualTo((1, asks)), "out of the queue, nothing asked");
            Assert.That(online.SearchKind(), Is.EqualTo("quick"), "the search goes on in its tab");
            CoinsBuy.AskLeave(lobby.Dialogs, PayOrder());
            online.Process(1.0);
            Assert.That(desk.Searches, Is.EqualTo(asks), "LEAVE? is the PAY page's own question");
            lobby.Dialogs.CloseModal();
            online.Process(0.25);
            Assert.That(desk.Searches, Is.EqualTo(asks + 1), "asked again");
            desk.Seat((int)MatchMode.Solo);
            Assert.That(lobby.Loads, Is.EqualTo(new[] { true }));
        }

        [Test]
        public void ASearchThatFailsOverThePayPageSaysSoLater()
        {
            online.Start(lobby, "team_search", 2);
            CoinsBuy.OpenPay(lobby.Dialogs, PayOrder());
            VisualElement page = lobby.Dialogs.Modal;
            desk.Fail("bad");
            online.Process(0.25);
            Assert.That(lobby.Dialogs.Modal, Is.SameAs(page), "the PAY page stays");
            lobby.Dialogs.CloseModal();
            online.Process(0.25);
            Assert.That(Notice(), Is.EqualTo(ServerApi.ErrText("bad")));
            lobby.Dialogs.CloseModal();
            online.Process(0.25);
            Assert.That(Notice(), Is.Null, "said once");
        }

        /// A member who is paying: his leader's START takes no QR away, for his phone joins that search once the page is closed.
        [Test]
        public void AMemberWhoPaysFollowsHisLeaderOnceThePageIsClosed()
        {
            cloud = NewCloud();
            Group(cloud, 2, "b");
            online.Attach(lobby);
            CoinsBuy.OpenPay(lobby.Dialogs, PayOrder());
            VisualElement page = lobby.Dialogs.Modal;
            cloud.SearchNeeded = 4;
            for (int i = 0; i < 40; i++)
                online.Process(1.0);
            Assert.That(desk.Searches, Is.EqualTo(0), "nothing asked");
            Assert.That(lobby.Dialogs.Modal, Is.SameAs(page), "the PAY page stays");
            Assert.That(lobby.Loads, Is.Empty);
            lobby.Dialogs.CloseModal();
            online.Process(0.25);
            Assert.That(desk.Searches, Is.EqualTo(1), "the leader still searches: so does this phone now");
        }

        /// A DUO / SQUAD search is stopped first: a pack's tap says so and makes no order.
        [Test]
        public void APackWaitsForTheEndOfATeamSearch()
        {
            LobbyHooks.ResetForTests();
            try
            {
                LobbyHooks.Online = online;
                var api = new ServerApi(null, new FakeClock(), new FakeFiles(), null, new FakeLog());
                api.SetCfg(ServerApi.DefaultCfg());
                Services.Register(api);
                string pack = GV.Str(((GDict)api.Packs()[0])["id"]);
                online.Start(lobby, "team_search", 2);
                CoinsBuy.Start(lobby.Dialogs, pack);
                Assert.That(Notice(), Is.EqualTo(LobbyRules.CANCEL_SEARCH_FIRST));
                Assert.That(lobby.Find("BuyWait"), Is.Null);
                online.CancelSearch();
                CoinsBuy.Start(lobby.Dialogs, pack);
                Assert.That(lobby.Find("BuyWait"), Is.Not.Null, "CREATING ORDER");
                Assert.That(CoinsBuy.Paying(lobby.Dialogs.Modal), Is.True);
            }
            finally
            {
                LobbyHooks.ResetForTests();
            }
        }

        [Test]
        public void ABanShowsTheBanNoticeWhyAndUntilWhen()
        {
            online.Start(lobby, "team_search", 2);
            var d = new GDict();
            d["until"] = 1796000000L;
            d["level"] = 1L;
            d["reason"] = "aim";
            desk.Fail("banned", d);
            BanNotice n = BanNotice.Current;
            Assert.That(n, Is.Not.Null, "the ban notice");
            Assert.That((n.UntilS, n.Level, n.Reason), Is.EqualTo((1796000000L, 1L, "aim")));
            Assert.That(lobby.Root.Q<BanNotice>(), Is.SameAs(n), "over the lobby (the fake's root is in no document)");
            Assert.That(n.Why.text, Is.EqualTo(BanWords.Why("aim")));
            Assert.That(n.Until.text, Is.EqualTo(BanWords.Until(1796000000L)));
            Assert.That(Notice(), Is.Null, "no second notice under it");
            Assert.That(lobby.Dialogs.Modal, Is.Null);
            Assert.That(online.SearchKind(), Is.EqualTo(""));
            Assert.That(BanNotice.Back(), Is.True, "Android back closes it");
            Assert.That(lobby.Root.Q<BanNotice>(), Is.Null);
        }

        [Test]
        public void AQuickMatchBanShowsTheNoticeToo()
        {
            online.Start(lobby, "quick", 1);
            var d = new GDict();
            d["until"] = 0L;
            d["level"] = 4L;
            desk.Fail("banned", d);
            Assert.That(BanNotice.Current, Is.Not.Null);
            Assert.That(BanNotice.Current.Until.text, Is.EqualTo(BanWords.FOR_GOOD));
            Assert.That(BanNotice.Current.Why.text, Is.EqualTo(BanWords.RULES_LINE), "no reason: the rules line");
            Assert.That(Notice(), Is.Null);
        }

        [Test]
        public void AnyOtherErrorSaysWhy()
        {
            online.Start(lobby, "quick", 1);
            desk.Fail("bad");
            Assert.That(Notice(), Is.EqualTo(ServerApi.ErrText("bad")));
            Assert.That(lobby.Texts(), Does.Contain("QUICK MATCH"));
        }

        [Test]
        public void TheLobbyGoneStopsTheSearch()
        {
            online.Start(lobby, "quick", 1);
            online.LobbyGone();
            Assert.That(online.SearchKind(), Is.EqualTo(""));
            Assert.That(desk.Leaves, Is.EqualTo(1));
            Assert.That(online.CurrentLobby, Is.Null);
        }

        [Test]
        public void QuickMatchStopsWhenTheGroupFormsOrAMatchStarts()
        {
            cloud = NewCloud();
            online.Start(lobby, "quick", 1);
            Group(cloud, 2, "a");
            online.Process(0.1);
            Assert.That(online.SearchKind(), Is.EqualTo(""), "joined or made a group: no random 1 vs 1");
            Assert.That(desk.Leaves, Is.EqualTo(1));
            cloud.Group = new GDict();
            online.Start(lobby, "quick", 1);
            cloud.InSession = true;
            online.Process(0.1);
            Assert.That(online.SearchKind(), Is.EqualTo(""), "paired another way: the lobby loads that match");
        }

        [Test]
        public void TheGroupsAnswers()
        {
            Assert.That(online.GroupPlayers(), Is.EqualTo(0));
            Assert.That(online.IsMember(), Is.False);
            Assert.That(online.LeaderName(), Is.EqualTo(""));
            Assert.That(online.InRoom(), Is.False);
            Assert.That(online.Group().IsEmpty(), Is.True);
            cloud = NewCloud();
            Group(cloud, 3, "b");
            Assert.That(online.GroupPlayers(), Is.EqualTo(3));
            Assert.That(online.IsMember(), Is.True);
            Assert.That(online.LeaderName(), Is.EqualTo("PLAYER B"));
            Assert.That(online.Group().Get("gid"), Is.EqualTo("g1"));
            Group(cloud, 3, "a");
            Assert.That(online.IsMember(), Is.False, "the leader");
            cloud.RoomCode = "123456";
            Assert.That(online.InRoom(), Is.True, "hosting a CUSTOM ROOM");
            Assert.That(online.CodeOpen(), Is.False);
            Assert.That(online.CodeRow(lobby, false), Is.Null);
        }

        [Test]
        public void AMembersGroupSearchHasNoCancel()
        {
            // (a member's search is the leader's: CancelSearch leaves it alone)
            online.Start(lobby, "team_search", 2);
            cloud = NewCloud();
            Group(cloud, 2, "b");
            online.CancelSearch();
            Assert.That(online.SearchKind(), Is.EqualTo("group"));
            Assert.That(desk.Leaves, Is.EqualTo(0));
        }

        [Test]
        public void DuelsRefusalsAndTheFriendsToInvite()
        {
            Assert.That(online.Start(lobby, "duel", 1), Is.EqualTo("A DUEL NEEDS A GROUP OF TWO"));
            cloud = NewCloud();
            Group(cloud, 3, "a");
            Assert.That(online.Start(lobby, "duel", 1), Is.EqualTo("A DUEL NEEDS A GROUP OF TWO"));
            Group(cloud, 2, "b");
            Assert.That(online.Start(lobby, "duel", 1), Is.EqualTo("ONLY THE LEADER CAN START"));
            Group(cloud, 2, "a");
            cloud.SessionMulti = true;
            Assert.That(online.Start(lobby, "duel", 1), Is.EqualTo("A MATCH IS ALREADY STARTING"));
            cloud.SessionMulti = false;
            Assert.That(online.Start(lobby, "duel", 1), Is.EqualTo("OFFLINE: THE MATCH NEEDS THE INTERNET"));
            Assert.That(online.DuelWaiting(), Is.False);
            Assert.That(online.Start(lobby, "duel_invite", 1), Is.EqualTo(""));
            Assert.That(lobby.Friends, Is.EqualTo(new[] { "social" }), "the social panel's friends");
            cloud.RoomCode = "123456";
            online.Start(lobby, "duel_invite", 1);
            Assert.That(lobby.Friends[1], Is.EqualTo("friends"), "in a room: FRIENDS");
            Assert.That(desk.Asks, Is.Empty);
        }

        [Test]
        public void TheTeamMatchPopupIsKeptOffStart()
        {
            // (lobby.gd on main: START in LONE WOLF DUO never opens net_team_match.gd's popup)
            online.Start(lobby, "team_search", 2);
            Assert.That(online.TeamMatch, Is.Null);
            Assert.That(lobby.Root.Q("TeamStatus"), Is.Null);
        }

        [Test]
        public void EveryFrameOfASearchAllocatesNothing()
        {
            // Each frame is measured after one run of it (QuietFrame), as main's allocation tests warm theirs. That run's allocations
            // are once per process: Mono's JIT makes a string for each string literal ("ldstr") of a method at its first
            // call, then finds it interned. Counted call by call (GC.Alloc samples), the first group search's first frame
            // has SearchKind 4, SearchStatus 5, SearchPlayers 1 and DuelWaiting 4, each method's number of literals, and
            // the first QUICK MATCH's has QuickSearch.StatusLine's 2. Every later frame has 0, and so has a new search's
            // first frame on the same lobby: nothing is made again per search.
            online.Start(lobby, "team_search", 2);
            desk.Wait(2, 30000);
            online.Process(0.0);
            QuietFrame.AllocatesNothing(GroupSearchFrame, "a frame of a group search");
            online.CancelSearch();
            online.Start(lobby, "quick", 1);
            desk.Wait(1, 30000);
            online.Process(0.0);
            QuietFrame.AllocatesNothing(QuickSearchFrame, "a frame of a QUICK MATCH search");
        }

        /// A frame of the lobby over a group search: the searches' asks, then the search tab's answers.
        void GroupSearchFrame()
        {
            online.Process(0.016);
            online.SearchKind();
            online.SearchStatus();
            online.SearchElapsed();
            online.SearchPlayers(out int f, out int n);
            online.DuelWaiting();
        }

        /// A frame of the lobby over a QUICK MATCH search.
        void QuickSearchFrame()
        {
            online.Process(0.016);
            online.SearchKind();
            online.SearchStatus();
            online.SearchElapsed();
        }
    }
}
