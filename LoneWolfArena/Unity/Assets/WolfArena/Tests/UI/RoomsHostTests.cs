using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game.Online;
using WolfArena.Game.World;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// The lobby's CUSTOM ROOM pages as a player opens them (RoomsHost: lobby_friends.gd open's rooms part, process, _update_rooms_badge,
    /// on_lobby_ready's _back_to_room) over the room screens' fakes: CUSTOM ROOM opens the room screens instead of the stand-in, a
    /// player in a room gets that room, the page follows the live rooms, SELECT MODE counts the open rooms, a START that did not go is
    /// given back, and the room comes back after its match. Nothing here talks to a relay or a server.
    /// </summary>
    public sealed class RoomsHostTests
    {
        static readonly Vector2 VIEW = new Vector2(1280f, 720f);

        UiFonts fonts;
        GameState game;
        FakeLog log;
        FakeClock clock;
        FakeRoomsLink link;
        FakeRoomsServer server;

        [SetUp]
        public void RegisterTheServices()
        {
            Services.Reset();
            LobbyHooks.ResetForTests();
            RoomsHooks.ResetForTests();
            RoomTickets.ResetForTests();
            RoomsHost.ResetForTests();
            GameScenes.SceneIn = null;
            GameScenes.PendingNotice = null;
            CarryOver.ResetForTests();
            fonts = new UiFonts();
            log = new FakeLog();
            clock = new FakeClock { Ms = 1000 };
            var files = new FakeFiles();
            game = new GameState(files, clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            game.AfterDeleteMyData();
            foreach (var pair in GameState.DEFAULT_SETTINGS) game.Settings[pair.Key] = pair.Value;
            foreach (var pair in GameState.FIXED_SETTINGS) game.Settings[pair.Key] = pair.Value;
            var profile = GameState.DefaultProfile();
            profile["name"] = "NEO WOLF 7";
            profile["name_set"] = true;
            game.Profile = profile;
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(new FakeAudio());
            Services.Register<ILog>(log);
            Services.Register<IClock>(clock);
            Services.Register<GameState>(game);
            Services.Register<ISceneFlow>(new FakeSceneFlow());
            Services.Register<AutoGraphics>(new AutoGraphics(game, null, () => 1) { Autotest = "unit" });
            GameMarks.ResetForTests();
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
            Loading.TopicForTest = "rounds";
            link = new FakeRoomsLink();
            server = new FakeRoomsServer();
            RoomsHooks.Link = link;
            RoomsHooks.Server = server;
            LobbyHooks.OpenRooms = RoomsHost.Open;      // (App/RoomsIntegration.cs's Install)
            RoomsHost.Hook();
        }

        [TearDown]
        public void DropTheServices()
        {
            RoomsHost.ResetForTests();
            RoomTickets.ResetForTests();
            RoomsHooks.ResetForTests();
            GameScenes.SceneIn = null;
            GameScenes.PendingNotice = null;
            Loading.TopicForTest = "";
            LobbyHooks.ResetForTests();
            GameMarks.ResetForTests();
            CarryOver.ResetForTests();
            Services.Reset();
            fonts.Dispose();
        }

        static Lobby Make()
        {
            var view = new Lobby();
            view.Ready(VIEW);
            return view;
        }

        /// <summary>The room screens open over the lobby (not the stand-in page).</summary>
        static RoomsScreen Shown(Lobby view)
        {
            Assert.That(view.Dialogs.Modal, Is.Not.Null, "a page over the lobby");
            Assert.That(view.Dialogs.Modal.Q<Label>("StubNote"), Is.Null, "not the stand-in page");
            var s = view.Dialogs.Modal.Q<RoomsScreen>("RoomsScreen");
            Assert.That(s, Is.Not.Null, "the room screens");
            return s;
        }

        static GDict Room(string code, string id = "h1", long filled = 1, long total = 2) => new GDict
        {
            ["code"] = code, ["id"] = id, ["name"] = "ROOM " + code, ["host"] = "HOST", ["size"] = 1L, ["filled"] = filled, ["total"] = total,
            ["pw"] = false, ["sv"] = 3L, ["playing"] = false, ["rules"] = "FIRST TO 5",
        };

        void InMyRoom()
        {
            link.RoomCode = "123456";
            link.InRoomNow = true;
        }

        // ------------------------------------------------------------------ open

        [Test]
        public void CustomRoomOpensTheRoomScreensInsteadOfTheStandIn()
        {
            var view = Make();
            view.OpenFriends("rooms");
            RoomsScreen s = Shown(view);
            Assert.That(s.Page, Is.EqualTo("rooms"));
            Assert.That(s.Flow.Page, Is.EqualTo("rooms"));
            Assert.That(s.Q<Label>("RoomsTitle").text, Is.EqualTo("CUSTOM ROOM"));
            Assert.That(UiLayout.HasMeta(view.Dialogs.Modal, "rooms_live"), Is.True, "the live room list while the page is open");
            Assert.That(link.Calls, Does.Contain("lobby"), "the relay's lobby asked for");
            Assert.That(server.Calls, Does.Contain("fetch_open:False"), "the PAID rooms read (their rows marked)");
            Assert.That(s.Q("RoomsIdField"), Is.Not.Null, "a room's ID can be typed");
            Assert.That(s.Q<UiButton>("RoomsQuick"), Is.Not.Null, "QUICK JOIN");
            Assert.That(s.Q<UiButton>("RoomsCreate"), Is.Not.Null, "CREATE");
            Assert.That(s.Q<UiButton>("RoomsOpenOnly"), Is.Not.Null, "OPEN ONLY / ALL ROOMS");
            Assert.That(s.Q<UiButton>("RoomsTab_0"), Is.Not.Null, "the team size tabs");
            view.GoBack();
            Assert.That(view.Dialogs.Modal, Is.Null, "Android back: the list's own X, back to the lobby");
        }

        static bool OnModes(Lobby view) => view.Dialogs.Modal != null && UiLayout.HasMeta(view.Dialogs.Modal, "mode_page");

        static void Way(Lobby view) => view.Dialogs.Modal.Q<UiButton>("ModeWay_rooms").EmitPressed();

        /// <summary>CUSTOM ROOM opened on the mode page: its X and the phone's back lead there again, from the create form over the
        /// list; opened from the lobby they lead to the lobby.</summary>
        [Test]
        public void CustomRoomOpenedFromTheModePageGoesBackThere()
        {
            var view = Make();
            view.Dialogs.SelectMode();
            Way(view);
            RoomsScreen s = Shown(view);
            view.GoBack();
            Assert.That(OnModes(view), Is.True, "back: the mode page");
            Way(view);
            s.Q<UiButton>("RoomsClose").EmitPressed();
            Assert.That(OnModes(view), Is.True, "its X too");
            Way(view);
            s.Q<UiButton>("RoomsCreate").EmitPressed();
            Assert.That(s.Page, Is.EqualTo("room"));
            view.GoBack();
            Assert.That(Shown(view).Page, Is.EqualTo("rooms"), "the form's back is the list");
            view.GoBack();
            Assert.That(OnModes(view), Is.True);
            view.GoBack();
            Assert.That(view.Dialogs.Modal, Is.Null, "and the lobby");
            view.OpenFriends("rooms");
            view.GoBack();
            Assert.That(view.Dialogs.Modal, Is.Null, "opened from the lobby: the lobby");
        }

        /// <summary>A question in the page's place (the ENTRY FEE) does not forget where the page was opened.</summary>
        [Test]
        public void AQuestionInBetweenKeepsTheWayBackToTheModePage()
        {
            var view = Make();
            CoinsServer();
            GDict pc = PaidRoom("444444", 20);
            server.Open.Add(pc);
            view.Dialogs.SelectMode();
            Way(view);
            RoomsScreen s = Shown(view);
            s.Flow.JoinPaid(pc);
            Assert.That(view.Dialogs.Modal.Q("FeeHead"), Is.Not.Null, "the coins lane's question");
            view.GoBack();
            Assert.That(Shown(view).Page, Is.EqualTo("rooms"), "the list again");
            view.GoBack();
            Assert.That(OnModes(view), Is.True);
        }

        [Test]
        public void WithoutTheRelayOrTheServerTheStandInStays()
        {
            RoomsHooks.Link = null;
            var view = Make();
            view.OpenFriends("rooms");
            Assert.That(view.Dialogs.Modal.Q<Label>("StubNote"), Is.Not.Null);
            Assert.That(RoomsHost.Screen, Is.Null);
        }

        [Test]
        public void InARoomCustomRoomIsThatRoomAndItsXAsksFirst()
        {
            InMyRoom();
            var view = Make();
            view.OpenFriends("rooms");
            RoomsScreen s = Shown(view);
            Assert.That(s.Page, Is.EqualTo("room"));
            Assert.That(s.Q<Label>("RoomId").text, Is.EqualTo("ID  123456"));
            Assert.That(s.Q<UiButton>("RoomStart"), Is.Not.Null, "the host's START");
            Assert.That(server.Calls, Does.Not.Contain("fetch_open:False"), "a host's own page reads no PAID rooms");
            Assert.That(link.Calls, Does.Contain("lobby"));
            view.GoBack();
            Assert.That(s.PopupOpen, Is.True, "back asks first: CLOSE THIS ROOM?");
            Assert.That(s.Q<Label>("Title").text, Is.EqualTo(RoomTexts.LEAVE_HOST_TITLE));
            Assert.That(view.Dialogs.Modal, Is.Not.Null, "the room stays");
            Assert.That(link.Calls, Does.Not.Contain("close"));
        }

        [Test]
        public void APlayersRoomPageReadsThePaidRoomsForItsEntryChip()
        {
            link.JoinState = "in";
            link.InRoomNow = true;
            var view = Make();
            view.OpenRoomPage();
            Assert.That(Shown(view).Page, Is.EqualTo("room"));
            Assert.That(server.Calls, Does.Contain("fetch_open:False"));
            Assert.That(Shown(view).Q("RoomWait"), Is.Not.Null, "a player waits for the host's START");
        }

        [Test]
        public void AJoinThatEndedIsLetGoAndTheListStartsClean()
        {
            link.JoinState = "wrong";
            var view = Make();
            view.OpenFriends("rooms");
            Assert.That(link.Calls, Does.Contain("leave"));
            Assert.That(Shown(view).Page, Is.EqualTo("rooms"));
        }

        [Test]
        public void AVersionTheServerNoLongerTakesGetsUpdateNeededNotTheList()
        {
            server.Update = true;
            var view = Make();
            view.OpenFriends("rooms");
            Assert.That(view.Dialogs.Modal.Q("UpdateNeeded"), Is.Not.Null);
            Assert.That(view.Dialogs.Modal.Q<RoomsScreen>(), Is.Null);
            InMyRoom();
            view.OpenFriends("rooms");
            Assert.That(Shown(view).Page, Is.EqualTo("room"), "the room this phone hosts still opens");
        }

        [Test]
        public void TheLobbyKeepsOneScreenWithItsTabsAndAnotherLobbyGetsItsOwn()
        {
            var view = Make();
            view.OpenFriends("rooms");
            RoomsScreen s = Shown(view);
            s.Flow.RoomsSize = 2;
            view.GoBack();
            view.OpenFriends("rooms");
            Assert.That(Shown(view), Is.SameAs(s), "one screen per lobby");
            Assert.That(s.Flow.RoomsSize, Is.EqualTo(2), "its team size kept, as LobbyFriends keeps it");
            Assert.That(s.Hearing, Is.True);
            var other = Make();
            other.OpenFriends("rooms");
            Assert.That(Shown(other), Is.Not.SameAs(s), "another lobby: a screen of its own");
            Assert.That(s.Hearing, Is.False, "the old one let go");
            RoomsHost.Leave(other);
            Assert.That(RoomsHost.Screen, Is.Null, "the lobby left: its screen goes");
        }

        // ------------------------------------------------------------------ the room tab (lobby.gd)

        [Test]
        public void TheRoomTabShowsInARoomOverTheBareLobbyAndLeadsBackToIt()
        {
            var view = Make();
            view.Process(1.0 / 60.0);
            Assert.That(view.RoomTab, Is.Not.Null);
            Assert.That(view.RoomTab.parent, Is.SameAs(view.Search.parent), "beside the search tab, on its layer");
            Assert.That(UiLayout.IsVisible(view.RoomTab), Is.False, "out of a room: none");
            float wide = LobbyRules.NoticeW(null);
            Assert.That(view.NoticeLine.style.width.value.value, Is.EqualTo(wide).Within(0.01f));
            link.RoomCode = "123456";
            view.Process(1.0 / 60.0);
            Assert.That(UiLayout.IsVisible(view.RoomTab), Is.True);
            Assert.That(view.RoomTab.text, Is.EqualTo("IN ROOM"), "the room open, its group not there yet");
            float left = VIEW.x * 0.5f - RoomTab.TAB_W * 0.5f + LobbyRules.TabShift(VIEW.x, RoomTab.TAB_W);
            Assert.That(view.NoticeLine.style.width.value.value, Is.EqualTo(LobbyRules.NoticeW(new[] { left })).Within(0.01f),
                "the notice line stops short of the tab (keep_tabs_clear)");
            link.InRoomNow = true;
            view.Process(1.0 / 60.0);
            Assert.That(view.RoomTab.text, Is.EqualTo("IN ROOM 2/2"), "the players in it and its places (SOLO: 2)");
            link.Size = 4;
            link.MembersNow.Add(new GDict { ["id"] = "p3", ["team"] = 0L, ["slot"] = 1L });
            view.Process(1.0 / 60.0);
            Assert.That(view.RoomTab.text, Is.EqualTo("IN ROOM 3/8"), "SQUAD: 4 a side");
            view.RoomTab.EmitPressed();
            Assert.That(Shown(view).Page, Is.EqualTo("room"), "a tap: the room's page");
            view.Process(1.0 / 60.0);
            Assert.That(UiLayout.IsVisible(view.RoomTab), Is.False, "hidden while a page is open over the lobby");
            Assert.That(view.NoticeLine.style.width.value.value, Is.EqualTo(wide).Within(0.01f));
            view.Dialogs.CloseModal();
            view.Process(1.0 / 60.0);
            Assert.That(UiLayout.IsVisible(view.RoomTab), Is.True, "back over the bare lobby");
            link.RoomCode = "";
            link.InRoomNow = false;
            view.Process(1.0 / 60.0);
            Assert.That(UiLayout.IsVisible(view.RoomTab), Is.False, "the room left: gone");
        }

        [Test]
        public void TheRoomTabTextIsLobbyGdsRoomTabText()
        {
            Assert.That(RoomTab.RoomTabText(null), Is.EqualTo(""));
            Assert.That(RoomTab.InRoomNow(link), Is.False);
            Assert.That(RoomTab.RoomTabText(link), Is.EqualTo(""));
            link.JoinState = "asking";
            Assert.That(RoomTab.InRoomNow(link), Is.False, "on the way into a room: not in it yet");
            link.InRoomNow = true;
            link.Size = 2;
            Assert.That(RoomTab.RoomTabText(link), Is.EqualTo("IN ROOM 2/4"), "a player in a DUO room");
        }

        // ------------------------------------------------------------------ every frame

        [Test]
        public void TheListFollowsTheLiveRoomsEveryRefresh()
        {
            var view = Make();
            view.OpenFriends("rooms");
            RoomsScreen s = Shown(view);
            Assert.That(s.ShownRows, Is.Empty);
            link.Listed.Add(Room("111111"));
            RoomsHost.Process(view, RoomsHost.REFRESH_S * 0.5);
            Assert.That(s.ShownRows, Is.Empty, "not before the refresh is due (the fake sends no signal)");
            RoomsHost.Process(view, RoomsHost.REFRESH_S * 0.6);
            Assert.That(s.ShownRows, Is.EqualTo(new[] { "111111" }), "a room that opened shows");
            view.Dialogs.CloseModal();
            link.Listed.Clear();
            RoomsHost.Process(view, RoomsHost.REFRESH_S);
            Assert.That(s.ShownRows, Is.EqualTo(new[] { "111111" }), "a page that is not open is not followed");
        }

        /// <summary>The empty list of a phone that is not online says what the phone waits for (IRoomsLink.OfflineLine), each time from
        /// the next refresh on: CONNECTING... while it really connects, no internet, a test build (not as Godot, whose list says
        /// CONNECTING... all the time); online again, the rooms' own words.</summary>
        [Test]
        public void TheEmptyListSaysWhyThePhoneIsOffline()
        {
            link.Online = false;
            var view = Make();
            view.OpenFriends("rooms");
            RoomsScreen s = Shown(view);
            Label Line() => s.Q("RoomsEmpty").Q<Label>("EmptyText");
            Assert.That(Line().text, Is.EqualTo("CONNECTING..."), "it really connects");
            foreach (string why in new[] { "NO INTERNET: RETRYING... TRAINING STILL WORKS", "CONNECTING...", LiveRelayGate.TEST_BUILD_LINE })
            {
                link.OfflineLine = why;
                RoomsHost.Process(view, RoomsHost.REFRESH_S * 1.1);
                Assert.That(Line().text, Is.EqualTo(why));
                Assert.That(Line().style.whiteSpace.value, Is.EqualTo(WhiteSpace.Normal), "a long line wraps");
                Assert.That(s.Q("RoomsEmptyCreate"), Is.Null, "no CREATE ROOM under it: nobody would see the room");
            }
            link.Online = true;
            RoomsHost.Process(view, RoomsHost.REFRESH_S * 1.1);
            Assert.That(Line().text, Is.EqualTo("NO OPEN ROOMS RIGHT NOW"), "online: never the offline line");
            Assert.That(s.Q<UiButton>("RoomsEmptyCreate"), Is.Not.Null, "CREATE ROOM");
        }

        /// <summary>lobby_friends.gd _refresh_friends' status line on the other room pages: while the phone is offline it says what
        /// the phone waits for (cloud.gd offline_line), over the page's note, which shows again once the phone is online: the create
        /// form, the PAID list and a join that ended on the page's status line, the room's page on its RoomNote (Godot's status
        /// line there). A join asked without internet waits for as long as there is none: that line says why.</summary>
        [Test]
        public void EveryOtherRoomPageSaysWhyThePhoneIsOffline()
        {
            const string WHY = "NO INTERNET: RETRYING... TRAINING STILL WORKS";
            link.OfflineLine = WHY;
            var view = Make();
            view.OpenFriends("rooms");
            RoomsScreen s = Shown(view);
            void Online(bool yes)
            {
                link.Online = yes;
                RoomsHost.Process(view, RoomsHost.REFRESH_S * 1.1);
            }
            void StatusLineSaysIt(string what)
            {
                Assert.That(s.NoteText, Is.EqualTo(""), what);
                Online(false);
                Assert.That(s.NoteText, Is.EqualTo(WHY), what);
                s.Note("A NOTE");
                Assert.That(s.NoteText, Is.EqualTo(WHY), what + ": over a note");
                Online(true);
                Assert.That(s.NoteText, Is.EqualTo("A NOTE"), what + ": online again");
            }
            s.Flow.CreatePage(false);
            StatusLineSaysIt("the create form");
            s.Flow.RoomsPaid = true;
            s.Open("rooms");
            StatusLineSaysIt("the paid list");
            link.JoinState = "full";
            s.Open("room");
            Assert.That(s.JoinEndedShown, Is.True);
            StatusLineSaysIt("a join that ended");

            link.Online = false;
            link.JoinState = "asking";
            link.Joining = "444444";
            s.Open("room");
            Label Of(string label) => s.Q<Label>(label);
            Assert.That(Of("RoomStatus").text, Is.EqualTo("JOINING ROOM 444444..."), "a join under way");
            Assert.That(Of("RoomNote").text, Is.EqualTo(WHY), "from its first frame");
            Assert.That(Of("RoomNote").style.whiteSpace.value, Is.EqualTo(WhiteSpace.Normal), "a long line wraps");
            Assert.That(s.NoteText, Is.EqualTo(""), "said once");
            Online(true);
            Assert.That(Of("RoomNote").text, Is.EqualTo(""), "online: only the join");

            s.Flow.RoomsPaid = false;
            link.JoinState = "";
            s.Open("rooms");
            Online(false);
            Assert.That(s.Q("RoomsEmpty").Q<Label>("EmptyText").text, Is.EqualTo(WHY));
            Assert.That(s.NoteText, Is.EqualTo(""), "the free list says it itself, once");
        }

        /// <summary>lobby_friends.gd open: a page that opens again starts with no note (_net_note), after a popup over it too (Godot
        /// opens the page again then), so a LOOKING AT ROOM... whose answer is dropped (_look_holds) does not stay for ever.</summary>
        [Test]
        public void APagesNoteEndsWhenThePageOpensAgainOrAPopupOverItCloses()
        {
            server.HoldCodes = true;
            var view = Make();
            view.OpenFriends("rooms");
            RoomsScreen s = Shown(view);
            void LookAtARoom()
            {
                s.Flow.JoinPublic("444444", "", new GDict(), new GDict());
                Assert.That(s.NoteText, Is.EqualTo(RoomTexts.LookingAt("444444")));
            }
            LookAtARoom();
            s.Flow.CreatePage(false);
            Assert.That(s.NoteText, Is.EqualTo(""), "another page");
            s.Open("rooms");
            LookAtARoom();
            s.Notice("A POPUP", "OVER THE PAGE");
            Assert.That(s.NoteText, Is.EqualTo(RoomTexts.LookingAt("444444")), "under the popup");
            s.Q("Notice").Q<UiButton>("NoticeOk").EmitPressed();
            Assert.That(s.NoteText, Is.EqualTo(""), "the popup closed");
            LookAtARoom();
            s.Q<UiButton>("RoomsTab_2").EmitPressed();
            Assert.That(s.NoteText, Is.EqualTo(""), "a tab opens the list again (room_list.gd: open)");
            foreach (var answer in server.CodeAsks)
                answer(true, new List<object>());
            Assert.That(s.NoteText, Is.EqualTo(""));
            Assert.That(link.Calls, Has.None.StartsWith("join:"), "every answer dropped");
        }

        /// <summary>room_details.gd: VIEW DETAILS is a sheet in the page's own modal, not a page or popup in its place (_page_id stays): the
        /// page's note goes on under it and after it (PAYING THE ENTRY FEE... while the server answers), and so does a room's look-up
        /// (LOOKING AT ROOM...), whose answer joins the room, with the sheet open too.</summary>
        [Test]
        public void ViewDetailsEndsNeitherThePagesNoteNorItsLookUp()
        {
            server.HoldCodes = true;
            link.Listed.Add(Room("111111"));
            var view = Make();
            CoinsServer();
            view.OpenFriends("rooms");
            RoomsScreen s = Shown(view);
            void Details(string note)
            {
                s.Q<UiButton>("PublicRoomOpen_111111").EmitPressed();
                Assert.That(s.Q("RoomDetails"), Is.Not.Null);
                Assert.That(s.NoteText, Is.EqualTo(note), "under the sheet");
            }
            void CloseDetails(string note)
            {
                s.Q<UiButton>("DetailsClose").EmitPressed();
                Assert.That(s.PopupOpen, Is.False);
                Assert.That(s.NoteText, Is.EqualTo(note), "the sheet closed");
            }
            string looking = RoomTexts.LookingAt("444444");
            s.Flow.JoinPublic("444444", "", new GDict(), new GDict());
            Details(looking);
            CloseDetails(looking);
            server.CodeAsks[0](true, new List<object>());
            Assert.That(link.Calls, Does.Contain("join:444444::-"), "the answer after the sheet");
            link.Calls.Clear();
            s.Open("rooms");
            s.Flow.JoinPublic("444444", "", new GDict(), new GDict());
            Details(looking);
            server.CodeAsks[1](true, new List<object>());
            Assert.That(link.Calls, Does.Contain("join:444444::-"), "the answer under the sheet");
            Assert.That(s.PopupOpen, Is.False, "the room's page in its place");
            Assert.That(s.Page, Is.EqualTo("room"));

            s.Open("rooms");
            server.Defer = true;
            s.Flow.JoinPaid(PaidRoom("555555", 20));
            view.Dialogs.Modal.Q<UiButton>("ConfirmOk").EmitPressed();
            Details(RoomTexts.PAYING);
            CloseDetails(RoomTexts.PAYING);
        }

        [Test]
        public void SelectModeCountsTheOpenRoomsOnItsFirstFrameAndFollowsThem()
        {
            link.Listed.Add(Room("111111"));
            link.Listed.Add(Room("222222", "h2", 2, 2));        // (full: not open)
            var view = Make();
            view.Dialogs.SelectMode();
            VisualElement m = view.Dialogs.Modal;
            Assert.That(UiLayout.HasMeta(m, "mode_page"), Is.True);
            RoomsHost.Process(view, 0.0);
            Assert.That(UiLayout.HasMeta(m, "rooms_live"), Is.True, "the live room list while SELECT MODE is open");
            Assert.That(m.Q<Label>("RoomsOpenText").text, Is.EqualTo("1 OPEN"));
            link.Listed.Add(Room("333333", "h3"));
            RoomsHost.Process(view, RoomsHost.BADGE_S * 0.5);
            Assert.That(m.Q<Label>("RoomsOpenText").text, Is.EqualTo("1 OPEN"), "every BADGE_S");
            RoomsHost.Process(view, RoomsHost.BADGE_S * 0.6);
            Assert.That(m.Q<Label>("RoomsOpenText").text, Is.EqualTo("2 OPEN"));
            link.Online = false;
            RoomsHost.Process(view, RoomsHost.BADGE_S);
            Assert.That(m.Q<Label>("RoomsOpenText").text, Is.EqualTo(""), "the relay not up: none");
        }

        [Test]
        public void AStartThatDidNotGoGivesStartBack()
        {
            InMyRoom();
            var view = Make();
            view.OpenFriends("room");
            RoomsScreen s = Shown(view);
            UiButton start = s.Q<UiButton>("RoomStart");
            Assert.That(start.Disabled, Is.False, "two players, one on each side: it can start");
            start.EmitPressed();
            Assert.That(link.Calls, Does.Contain("start"), "the room's START asked (Cloud.room_start: the ticket's hook)");
            Assert.That(s.StartGoing, Is.True);
            Assert.That(start.Disabled, Is.True);
            Assert.That(start.text, Is.EqualTo("STARTING"));
            Assert.That(s.Q<Label>("RoomStatus").text, Is.EqualTo("STARTING..."));
            RoomsHost.TicketEnded("group", "");
            Assert.That(s.StartGoing, Is.True, "another match's end: not the room's");
            RoomsHost.TicketEnded("room", RoomTickets.BOTH_TEAMS);
            Assert.That(s.StartGoing, Is.False);
            Assert.That(start.Disabled, Is.False, "START again");
            Assert.That(start.text, Is.EqualTo("START"));
            Assert.That(s.Q<Label>("RoomStatus").text, Is.EqualTo("READY: TAP START"));
        }

        [Test]
        public void AStartThatDidNotGoWhileThePageWasClosedIsGivenBackToo()
        {
            InMyRoom();
            var view = Make();
            view.OpenFriends("room");
            RoomsScreen s = Shown(view);
            s.Q<UiButton>("RoomStart").EmitPressed();
            view.Dialogs.CloseModal();
            RoomsHost.TicketEnded("paid", "");
            Assert.That(s.StartGoing, Is.False);
            view.OpenRoomPage();
            Assert.That(Shown(view).Q<UiButton>("RoomStart").Disabled, Is.False);
        }

        [Test]
        public void TheMatchServersNoToTheRoomsTicketReachesThePageThroughRoomTicketsEnded()
        {
            InMyRoom();
            var view = Make();
            view.OpenFriends("room");
            RoomsScreen s = Shown(view);
            UiButton start = s.Q<UiButton>("RoomStart");
            start.EmitPressed();
            Assert.That(s.StartGoing, Is.True);
            // The START's ticket on the online lane's side (RoomsHooks.TicketStart: LobbyOnline's), which the match
            // server turns down: RoomTickets.Ended, which RoomsHost.Hook listens to.
            var desk = new TicketDesk();
            var cloud = new Cloud(null, null, null, null, null, null) { MyId = "a", Status = "online", RoomCode = "777777" };
            cloud.Group = new GDict
            {
                ["gid"] = "g1", ["leader"] = "a", ["size"] = 2L, ["members"] = new List<object>
                {
                    new GDict { ["id"] = "a", ["name"] = "NEO WOLF 7", ["team"] = 0L, ["slot"] = 0L },
                    new GDict { ["id"] = "b", ["name"] = "PLAYER B", ["team"] = 1L, ["slot"] = 2L },
                },
            };
            var online = new LobbyOnline(desk.NewSearch, () => cloud);
            online.Attach(new FakeLobby());
            Assert.That(online.TicketStart(), Is.EqualTo(""), "a real ticket");
            desk.Answer(new ServerReply { Ok = false, Err = "sides" });
            Assert.That(s.StartGoing, Is.False, "the match server said no: START back");
            Assert.That(start.Disabled, Is.False);
            Assert.That(start.text, Is.EqualTo("START"));
        }

        // ------------------------------------------------------------------ back from a match

        [Test]
        public void BackFromTheRoomsMatchItsPageOpensOnceTheNoticeInFrontCloses()
        {
            var view = Make();
            view.Dialogs.Notice("CUSTOM ROOM", "THE MATCH WAS CALLED OFF");
            InMyRoom();
            RoomsHost.LobbyReady(view, true);
            RoomsHost.Process(view, 0.0);
            Assert.That(view.Dialogs.Modal.Q<RoomsScreen>(), Is.Null, "the notice first");
            view.Dialogs.CloseModal();
            Assert.That(view.Dialogs.Modal, Is.Null, "(deferred: not in the close itself)");
            RoomsHost.Process(view, 0.0);
            Assert.That(Shown(view).Page, Is.EqualTo("room"));
        }

        [Test]
        public void BackFromTheRoomsMatchWithNothingInFrontItsPageOpens()
        {
            link.JoinState = "asking";
            var view = Make();
            RoomsHost.LobbyReady(view, true);
            Assert.That(view.Dialogs.Modal, Is.Null, "(call_deferred)");
            RoomsHost.Process(view, 0.0);
            Assert.That(Shown(view).Page, Is.EqualTo("room"), "a player waits to be let in again");
        }

        /// <summary>Back in the room after its paid match (IRoomsLink.RoomWasPaid): its page says once, to its host and to a player who is on
        /// his way in again, that it is free now.</summary>
        [TestCase(true)]
        [TestCase(false)]
        public void BackFromAPaidMatchTheRoomSaysOnceThatItIsFree(bool host)
        {
            if (host)
                InMyRoom();
            else
                link.JoinState = "asking";
            link.WasPaid = true;
            var view = Make();
            RoomsHost.LobbyReady(view, true);
            RoomsHost.Process(view, 0.0);
            RoomsScreen s = Shown(view);
            Assert.That(s.Page, Is.EqualTo("room"));
            Assert.That(s.Q("Notice").Q<Label>("NoticeText").text,
                Is.EqualTo("THE PAID MATCH IS OVER. THIS ROOM IS FREE NOW: NO COINS, NO PRIZE. FOR COINS THE HOST CREATES A NEW PAID ROOM."));
            s.Q("Notice").Q<UiButton>("NoticeOk").EmitPressed();
            Assert.That((s.PopupOpen, link.WasPaid), Is.EqualTo((false, false)));
            view.OpenRoomPage();
            Assert.That(Shown(view).PopupOpen, Is.False, "once");
        }

        [Test]
        public void NoRoomToComeBackToOpensNothing()
        {
            var view = Make();
            RoomsHost.LobbyReady(view, false);
            RoomsHost.Process(view, 0.0);
            Assert.That(view.Dialogs.Modal, Is.Null);
            RoomsHost.LobbyReady(view, true);           // (resumed, but the room went meanwhile)
            RoomsHost.Process(view, 0.0);
            Assert.That(view.Dialogs.Modal, Is.Null);
        }

        // ------------------------------------------------------------------ W03: the paid rooms hidden, not greyed

        static string HelpOf(RoomsScreen s) => (string)UiLayout.GetMeta(s.Q<UiButton>("Help"), "help");

        /// <summary>
        /// W03 (the owner's rule: a money part switched off is hidden, not greyed): while the paid rooms are hidden
        /// (IRoomsServer.PaidShown false) the list has no PAID CUSTOM tab and its guide does not name one, and COINS' PAID CUSTOM
        /// opens the free list; the page follows the switch at its refresh: on, the tab comes; off again, it goes, and a PAID list
        /// that was open turns into the free one.
        /// </summary>
        [Test]
        public void WhileThePaidRoomsAreHiddenTheListHasNoPaidCustomTabAndFollowsTheSwitch()
        {
            server.PaidOn = false;
            var view = Make();
            RoomsHost.OpenPaid(view);
            RoomsScreen s = Shown(view);
            Assert.That(s.Page, Is.EqualTo("rooms"));
            Assert.That(s.Q<UiButton>("RoomsKind_paid"), Is.Null, "no PAID CUSTOM tab");
            Assert.That(s.Q<UiButton>("RoomsKind_free"), Is.Not.Null);
            Assert.That(s.Flow.RoomsPaid, Is.False, "COINS' PAID CUSTOM: the free list");
            Assert.That(s.Q<UiButton>("RoomsQuick"), Is.Not.Null, "the free list's QUICK JOIN");
            Assert.That(s.Q<UiButton>("RoomsCreate").text, Is.EqualTo("CREATE"));
            Assert.That(HelpOf(s), Is.EqualTo(RoomTexts.FREE_HELP_ROOMS), "the guide names no PAID CUSTOM tab");
            server.PaidOn = true;
            RoomsHost.Process(view, RoomsHost.REFRESH_S);
            Assert.That(s.Q<UiButton>("RoomsKind_paid"), Is.Not.Null, "the paid switch on: PAID CUSTOM shows");
            Assert.That(HelpOf(s), Is.EqualTo(RoomTexts.FREE_HELP));
            s.Q<UiButton>("RoomsKind_paid").EmitPressed();
            Assert.That(s.Flow.RoomsPaid, Is.True);
            Assert.That(s.Q<UiButton>("RoomsCreate").text, Is.EqualTo("CREATE PAID"));
            server.PaidOn = false;
            RoomsHost.Process(view, RoomsHost.REFRESH_S);
            Assert.That(s.Q<UiButton>("RoomsKind_paid"), Is.Null, "off again: the tab goes");
            Assert.That(s.Flow.RoomsPaid, Is.False, "the PAID list turned into the free one");
            Assert.That(s.Q<UiButton>("RoomsCreate").text, Is.EqualTo("CREATE"));
            Assert.That(s.Q("PaidEmpty"), Is.Null);
        }

        /// <summary>W03: on the PAID CUSTOM tab while paid rooms are closed (a maintenance: the tab stays and its list says why) CREATE
        /// PAID is hidden, not greyed as room_list.gd greys it; once they are open again it shows.</summary>
        [Test]
        public void WhilePaidRoomsAreClosedCreatePaidIsHiddenNotGreyed()
        {
            server.Closed = "THE GAME'S SERVER IS IN MAINTENANCE";
            var view = Make();
            RoomsHost.OpenPaid(view);
            RoomsScreen s = Shown(view);
            Assert.That(s.Flow.RoomsPaid, Is.True, "the paid rooms show: their tab");
            Assert.That(s.Q("PaidClosed"), Is.Not.Null, "the list says why");
            UiButton create = s.Q<UiButton>("RoomsCreate");
            Assert.That(UiLayout.IsVisible(create), Is.False, "CREATE PAID hidden");
            Assert.That(create.Disabled, Is.False, "not greyed");
            server.Closed = "";
            RoomsHost.Process(view, RoomsHost.REFRESH_S);
            create = s.Q<UiButton>("RoomsCreate");
            Assert.That(UiLayout.IsVisible(create), Is.True, "open again: CREATE PAID");
            Assert.That(create.text, Is.EqualTo("CREATE PAID"));
            Assert.That(s.Q("PaidClosed"), Is.Null);
        }

        /// <summary>W03: a room page shows no ENTRY chip (TAP TO PAY), INVITE ALL ONLINE or fee line while the paid rooms are hidden,
        /// even for a paid room; once they show, its ENTRY chip is there.</summary>
        [Test]
        public void WhileThePaidRoomsAreHiddenARoomPageShowsNoEntryChip()
        {
            InMyRoom();
            server.RoomPaidNow = new GDict { ["fee"] = 20L, ["size"] = 1L, ["role"] = "host", ["tid"] = "t1" };
            server.PaidOn = false;
            var view = Make();
            view.OpenFriends("rooms");
            RoomsScreen s = Shown(view);
            Assert.That(s.Page, Is.EqualTo("room"));
            Assert.That(s.PaidStateNow().IsEmpty(), Is.True, "a free room to this phone");
            Assert.That(UiLayout.IsVisible(s.Q<UiButton>("RoomPaid")), Is.False, "no ENTRY chip");
            Assert.That(UiLayout.IsVisible(s.Q<UiButton>("RoomInviteAll")), Is.False, "no INVITE ALL ONLINE");
            Assert.That(UiLayout.IsVisible(s.Q("RoomFeeWhen")), Is.False, "no fee line");
            server.PaidOn = true;
            RoomsHost.Process(view, RoomsHost.REFRESH_S);
            Assert.That(UiLayout.IsVisible(s.Q<UiButton>("RoomPaid")), Is.True, "shown: the room's ENTRY chip");
            Assert.That(UiLayout.IsVisible(s.Q("RoomFeeWhen")), Is.True, "the host's fee line");
        }

        /// <summary>INVITE ALL ONLINE says INVITING... until the server answered, whatever the page shows again meanwhile, then INVITED; after
        /// a no it can be tapped again.</summary>
        [Test]
        public void InviteAllSaysInvitingUntilTheAnswer()
        {
            InMyRoom();
            server.RoomPaidNow = new GDict { ["fee"] = 20L, ["size"] = 1L, ["role"] = "host", ["tid"] = "t1" };
            server.HoldInvites = true;
            server.NextInvite = new ServerReply { Ok = false, Err = "net" };
            var view = Make();
            view.OpenFriends("rooms");
            RoomsScreen s = Shown(view);
            UiButton Invite() => s.Q<UiButton>("RoomInviteAll");
            Assert.That((Invite().text, Invite().Disabled), Is.EqualTo(("INVITE ALL ONLINE", false)));
            Invite().EmitPressed();
            for (int i = 0; i < 5; i++)
            {
                Assert.That((Invite().text, Invite().Disabled), Is.EqualTo(("INVITING...", true)), "look " + i);
                RoomsHost.Process(view, RoomsHost.REFRESH_S);
            }
            server.Invites[0]();
            Assert.That((Invite().text, Invite().Disabled), Is.EqualTo(("INVITE ALL ONLINE", false)), "a no: again");
            server.NextInvite = new ServerReply { Ok = true };
            Invite().EmitPressed();
            RoomsHost.Process(view, RoomsHost.REFRESH_S);
            Assert.That(Invite().text, Is.EqualTo("INVITING..."));
            server.Invites[1]();
            Assert.That((Invite().text, Invite().Disabled), Is.EqualTo(("INVITED", true)));
            RoomsHost.Process(view, RoomsHost.REFRESH_S);
            Assert.That((Invite().text, Invite().Disabled), Is.EqualTo(("INVITED", true)), "it stays so");
            Assert.That(server.Calls.FindAll(c => c == "invite_all").Count, Is.EqualTo(2));
        }

        // ------------------------------------------------------------------ the room's page as this phone is now (review R1)

        /// <summary>A first run's restore look-up under way (IRestoreLink.Busy): the Cloud begins no key and no link then, so
        /// start_lobby connects to nothing in these tests.</summary>
        sealed class LookingUp : IRestoreLink
        {
            public bool Enabled() => true;
            public bool Busy() => true;
            public void BeginLookup(ICloudLink cloud) { }
            public GDict TakeCopy() => null;
            public void Apply(GDict fields, GDict profile, bool look = true) { }
            public void Settled(string id, GDict copy = null) { }
            public void Tick(double delta, ICloudLink cloud) { }
            public void Stop() { }
            public void Reset() { }
            public void Forget(ICloudLink cloud, System.Action<bool> done) { }
            public void SendOwed() { }
            public List<string> GoneIds() => new List<string>();
        }

        /// <summary>The room screens over the game's own Cloud (SocialRooms.Link, as App/RoomsIntegration.cs sets RoomsHooks.Link):
        /// its rooms open, are joined, left and closed on this phone; with no relay nothing is sent.</summary>
        Cloud OwnCloudRooms()
        {
            var cloud = new Cloud(null, clock, null, null, null, null) { MyId = "a", Status = "online", Restore = new LookingUp() };
            RoomsHooks.Link = SocialRooms.Link(cloud);
            return cloud;
        }

        List<string> Errors() => log.Lines.FindAll(line => line.StartsWith("ERROR", System.StringComparison.Ordinal));

        /// <summary>
        /// Review R1 (A): a player who asked to join a room, left it (X, LEAVE) and then makes a room (CREATE, CREATE ROOM) gets
        /// the host's page, built for a host (lobby_friends.gd _on_room_changed: open("room") for this phone's own room); nothing of
        /// the player's page is followed any more, then or at the page's refresh. Over the game's own Cloud.
        /// </summary>
        [Test]
        public void APlayerWhoLeftARoomAndCreatesOneGetsTheHostsPage()
        {
            Cloud cloud = OwnCloudRooms();
            var view = Make();
            view.OpenFriends("rooms");
            RoomsScreen s = Shown(view);
            s.Flow.JoinNow("654321", "", new GDict(), false);
            Assert.That(cloud.JoinState, Is.EqualTo("asking"), "(asking the room's host)");
            Assert.That(s.Page, Is.EqualTo("room"));
            Assert.That(s.RoomPageRole, Is.EqualTo("player"));
            Assert.That(s.Q("RoomWait"), Is.Not.Null, "a player waits for the host's START");
            s.Q<UiButton>("RoomsClose").EmitPressed();
            Assert.That(s.Q<Label>("Title").text, Is.EqualTo(RoomTexts.LEAVE_PLAYER_TITLE));
            s.Q<UiButton>("ConfirmOk").EmitPressed();
            Assert.That(cloud.JoinState, Is.EqualTo(""), "LEAVE: the join let go");
            Assert.That(s.Page, Is.EqualTo("rooms"));
            s.Q<UiButton>("RoomsCreate").EmitPressed();
            Assert.That(s.Page, Is.EqualTo("room"));
            Assert.That(s.RoomPageRole, Is.EqualTo(""), "the create form");
            s.Q<UiButton>("RoomCreate").EmitPressed();
            Assert.That(cloud.RoomCode, Is.Not.EqualTo(""), "CREATE ROOM: the room opened on this phone");
            Assert.That(s.RoomPageRole, Is.EqualTo("host"));
            Assert.That(s.Q<UiButton>("RoomStart"), Is.Not.Null, "the host's START");
            Assert.That(s.Q("RoomFeeWhen"), Is.Not.Null, "the host's fee line");
            Assert.That(s.Q("RoomWait"), Is.Null, "no player's line");
            for (int i = 0; i < 3; i++)
                RoomsHost.Process(view, RoomsHost.REFRESH_S);
            Assert.That(s.RoomPageRole, Is.EqualTo("host"), "followed at its refresh");
            Assert.That(s.Q<UiButton>("RoomStart").text, Is.EqualTo("START"));
            Assert.That(Errors(), Is.Empty);
        }

        /// <summary>Review R1 (B): a host who closed the room (X, CLOSE ROOM) and opened the create form (CREATE) keeps the form
        /// while the page is followed every REFRESH_S: no part of the host's page is left to follow, and no room's page comes
        /// without a room (the create form is never redrawn by the room). Over the game's own Cloud.</summary>
        [Test]
        public void AHostWhoClosedTheRoomKeepsTheCreateFormWhileThePageIsFollowed()
        {
            Cloud cloud = OwnCloudRooms();
            var view = Make();
            view.OpenFriends("rooms");
            RoomsScreen s = Shown(view);
            s.Q<UiButton>("RoomsCreate").EmitPressed();
            s.Q<UiButton>("RoomCreate").EmitPressed();
            Assert.That(cloud.RoomCode, Is.Not.EqualTo(""), "(the room is open)");
            Assert.That(cloud.InRoom(), Is.True, "(a room is its own group, this phone its host)");
            Assert.That(s.RoomPageRole, Is.EqualTo("host"));
            s.Q<UiButton>("RoomsClose").EmitPressed();
            Assert.That(s.Q<Label>("Title").text, Is.EqualTo(RoomTexts.LEAVE_HOST_TITLE));
            s.Q<UiButton>("ConfirmOk").EmitPressed();
            Assert.That(cloud.RoomCode, Is.EqualTo(""), "CLOSE ROOM: closed");
            Assert.That(cloud.InRoom(), Is.False);
            Assert.That(s.Page, Is.EqualTo("rooms"));
            s.Q<UiButton>("RoomsCreate").EmitPressed();
            Assert.That(s.RoomPageRole, Is.EqualTo(""), "the create form");
            for (int i = 0; i < 4; i++)
                RoomsHost.Process(view, RoomsHost.REFRESH_S);
            Assert.That(s.Page, Is.EqualTo("room"));
            Assert.That(s.RoomPageRole, Is.EqualTo(""), "the create form stays");
            Assert.That(s.Q<UiButton>("RoomCreate"), Is.Not.Null);
            Assert.That(Errors(), Is.Empty);
        }

        /// <summary>A room's page built again (closed, then the room tab or CUSTOM ROOM again) shows its places again, the roster
        /// unchanged since the page before (room_page.gd build: SlotPanel.show_slots on each new page).</summary>
        [Test]
        public void ARoomsPageOpenedAgainShowsItsPlacesAgain()
        {
            InMyRoom();
            var view = Make();
            view.OpenRoomPage();
            Assert.That(Shown(view).Q("Slot_1_0"), Is.Not.Null, "the room's places");
            view.Dialogs.CloseModal();
            view.OpenRoomPage();
            RoomsScreen s = Shown(view);
            Assert.That(s.Q("Slot_0_0"), Is.Not.Null, "built again: its places again");
            Assert.That(s.Q("Slot_1_0"), Is.Not.Null);
        }

        /// <summary>CHANGE PLACE? answered once the room's START went: the match keeps the places START had (Cloud.RoomTake refuses),
        /// so the page says that a match is starting, not that the place it shows empty is taken.</summary>
        [Test]
        public void APlaceAskedForOnceTheStartWentSaysThatTheMatchIsStarting()
        {
            link.JoinState = "in";
            link.InRoomNow = true;
            link.Size = 2;
            var view = Make();
            view.OpenRoomPage();
            RoomsScreen s = Shown(view);
            s.Q<SlotPanel>().OnSlot(1, 1);
            Assert.That(s.PopupOpen, Is.True, "(CHANGE PLACE? over the page)");
            link.StartingNow = true;                    // (the host's START came while the question was open)
            link.TakeAnswer = false;
            s.Q<UiButton>("ConfirmOk").EmitPressed();
            Assert.That(link.Calls, Does.Contain("take:1:1"));
            Assert.That(s.NoteText, Is.EqualTo(TeamSearch.STARTING_TEXT));

            link.StartingNow = false;                   // (no START: somebody else took it meanwhile)
            s.Q<SlotPanel>().OnSlot(1, 1);
            s.Q<UiButton>("ConfirmOk").EmitPressed();
            Assert.That(s.NoteText, Is.EqualTo(RoomTexts.PLACE_TAKEN));
        }

        /// <summary>A player's page becomes the host's when this phone hosts the room now (the room's ID came to it: a host's
        /// room_changed), and a host's the player's (lobby_friends.gd _on_room_changed: open("room") again); a question over
        /// the page keeps it until it is answered (RoomPage.asking).</summary>
        [Test]
        public void TheRoomsPageIsBuiltAgainForWhatThisPhoneIsInTheRoomNow()
        {
            link.JoinState = "in";
            link.InRoomNow = true;
            var view = Make();
            view.OpenRoomPage();
            RoomsScreen s = Shown(view);
            Assert.That(s.RoomPageRole, Is.EqualTo("player"));
            link.RoomCode = "123456";
            link.JoinState = "";
            s.Q<UiButton>("RoomsClose").EmitPressed();
            Assert.That(s.PopupOpen, Is.True, "(CLOSE THIS ROOM? over the page)");
            link.Fire();
            Assert.That(s.PopupOpen, Is.True, "the question stays");
            Assert.That(s.RoomPageRole, Is.EqualTo("player"), "not built under the question");
            s.Back();
            Assert.That(s.PopupOpen, Is.False, "STAY");
            RoomsHost.Process(view, RoomsHost.REFRESH_S);
            Assert.That(s.RoomPageRole, Is.EqualTo("host"), "its next refresh: the host's page");
            Assert.That(s.Q<UiButton>("RoomStart"), Is.Not.Null);
            Assert.That(s.Q("RoomWait"), Is.Null);
            link.RoomCode = "";
            link.JoinState = "in";
            link.Fire();
            Assert.That(s.RoomPageRole, Is.EqualTo("player"), "a player again: the player's page");
            Assert.That(s.Q<UiButton>("RoomStart"), Is.Null);
            Assert.That(s.Q("RoomWait"), Is.Not.Null);
        }

        /// <summary>Review round 3, R1 (lobby_friends.gd _on_room_changed and _on_room_group_changed: open("room") at each
        /// room_changed and group_changed): a player's page built while the join was still asking (no rules, no group yet:
        /// CUSTOM ROOM, SOLO, CLASSIC, today's rule table) is built again once the host let the player in: the roster brought the
        /// room's rules first (Cloud.joined_rules: room_changed) and its team size after them (group_changed: the page's next
        /// refresh), so the page shows the room's own name as its title, DUO and CUSTOM on its mode line and the host's rules in
        /// its table; a question over the page keeps it until it closed (RoomPage.asking).</summary>
        [Test]
        public void AJoinTheHostLetInShowsTheRoomsOwnNameTeamSizeAndRules()
        {
            var view = Make();
            view.OpenFriends("rooms");
            RoomsScreen s = Shown(view);
            link.Joining = "246810";
            link.JoinState = "asking";                  // (Cloud.join_room: asking the room's host)
            s.Flow.JoinNow("246810", "", new GDict(), false);
            Assert.That(link.Calls, Does.Contain("join:246810::-"));
            Assert.That(s.RoomPageRole, Is.EqualTo("player"), "the join's page");
            Assert.That(s.Q<Label>("RoomsTitle").text, Is.EqualTo("CUSTOM ROOM"), "no rules yet");
            Assert.That(s.Q<Label>("RoomMode").text, Is.EqualTo("LONE WOLF  ·  SOLO  ·  CLASSIC"));
            Assert.That(s.Q<Label>("RuleValue_rounds").text, Is.EqualTo("5"));
            Assert.That(s.Q<Label>("RoomId").text, Is.EqualTo("ID  246810"));

            link.JoinState = "in";
            link.InRoomNow = true;
            link.JoinedRules = new GDict { ["name"] = "MINE", ["rounds"] = 3L, ["hp"] = 100L };
            link.Fire();                                // (the host's roster: its rules, room_changed; the group still SOLO)
            Assert.That(s.Q<Label>("RoomsTitle").text, Is.EqualTo("MINE"), "the room's own name");
            Assert.That(s.Q<Label>("RoomMode").text, Is.EqualTo("LONE WOLF  ·  SOLO  ·  CUSTOM"));
            Assert.That(s.Q<Label>("RuleValue_rounds").text, Is.EqualTo("3"), "the host's rules");
            Assert.That(s.Q<Label>("RuleValue_hp").text, Is.EqualTo("100"));
            Assert.That(s.RoomPageRole, Is.EqualTo("player"));

            link.Size = 2;                              // (the same roster's team size: group_changed, no room_changed)
            RoomsHost.Process(view, RoomsHost.REFRESH_S);
            Assert.That(s.Q<Label>("RoomMode").text, Is.EqualTo("LONE WOLF  ·  DUO  ·  CUSTOM"), "its team size at the next refresh");
            Assert.That(s.Q("Slot_1_1"), Is.Not.Null, "DUO's places");
            Assert.That(s.Q<Label>("RoomCount").text, Is.EqualTo("2/4"));

            s.Q<UiButton>("RoomsClose").EmitPressed();  // (a question over the page: LEAVE THIS ROOM?)
            Assert.That(s.PopupOpen, Is.True);
            link.JoinedRules = new GDict { ["name"] = "MINE", ["rounds"] = 7L, ["hp"] = 100L };
            link.Fire();
            Assert.That(s.PopupOpen, Is.True, "the question stays");
            Assert.That(s.Q<Label>("RuleValue_rounds").text, Is.EqualTo("3"), "not built under the question");
            s.Back();                                   // (STAY)
            Assert.That(s.PopupOpen, Is.False);
            RoomsHost.Process(view, RoomsHost.REFRESH_S);
            Assert.That(s.Q<Label>("RuleValue_rounds").text, Is.EqualTo("7 (MAX 9 ROUNDS)"), "built at the refresh after it closed");
            Assert.That(s.Q<Label>("RoomsTitle").text, Is.EqualTo("MINE"));
        }

        /// <summary>The create form opened after a join that ended (WRONG PASSWORD: its page, then BACK TO THE ROOMS) stays at the
        /// page's refresh: the create form is never redrawn by the room or the join (lobby_friends.gd _on_room_changed).</summary>
        [Test]
        public void TheCreateFormStaysAfterAJoinThatEnded()
        {
            link.JoinState = "asking";
            var view = Make();
            view.OpenRoomPage();
            RoomsScreen s = Shown(view);
            Assert.That(s.RoomPageRole, Is.EqualTo("player"));
            link.JoinState = "wrong";
            link.Fire();
            Assert.That(s.JoinEndedShown, Is.True, "the join ended: its page");
            s.Q<UiButton>("JoinBack").EmitPressed();
            Assert.That(s.Page, Is.EqualTo("rooms"), "BACK TO THE ROOMS: the list");
            s.Q<UiButton>("RoomsCreate").EmitPressed();
            Assert.That(s.Page, Is.EqualTo("room"));
            Assert.That(s.RoomPageRole, Is.EqualTo(""), "the create form");
            for (int i = 0; i < 3; i++)
                RoomsHost.Process(view, RoomsHost.REFRESH_S);
            Assert.That(s.Page, Is.EqualTo("room"), "the create form stays");
            Assert.That(s.Q<UiButton>("RoomCreate"), Is.Not.Null);
        }

        /// <summary>
        /// lobby_friends.gd _build_room_tab, a join that ended: on the way into a room (its page built while asking) the host's
        /// WRONG PASSWORD gives the "room" page of that join: CUSTOM ROOM, YOUR ROOM, the line why (JoinState), BACK TO THE ROOMS
        /// and TRY ANOTHER PASSWORD; the refresh keeps it. TRY ANOTHER PASSWORD lets the join go and asks ROOM PASSWORD again for
        /// that room, whose JOIN joins it with the new password.
        /// </summary>
        [Test]
        public void AWrongPasswordHasItsPageWithTryAnotherPassword()
        {
            link.JoinState = "asking";
            link.Joining = "246810";
            link.Locked = true;                         // (one was typed)
            var view = Make();
            view.OpenRoomPage();
            RoomsScreen s = Shown(view);
            Assert.That(s.RoomPageRole, Is.EqualTo("player"));
            link.JoinState = "wrong";
            link.Fire();
            Assert.That(s.Page, Is.EqualTo("room"));
            Assert.That(s.JoinEndedShown, Is.True);
            Assert.That(s.RoomPageRole, Is.EqualTo(""), "not the room's page");
            Assert.That(s.Q<Label>("RoomsTitle").text, Is.EqualTo("CUSTOM ROOM"));
            Assert.That(s.Q<Label>("JoinState").text, Is.EqualTo("WRONG PASSWORD FOR ROOM 246810"));
            Assert.That(s.Q<UiButton>("JoinBack").text, Is.EqualTo("BACK TO THE ROOMS"));
            Assert.That(s.Q<UiButton>("JoinRetry").text, Is.EqualTo("TRY ANOTHER PASSWORD"));
            Assert.That(s.Q<UiButton>("RoomCreate"), Is.Null, "not the create form");
            for (int i = 0; i < 3; i++)
                RoomsHost.Process(view, RoomsHost.REFRESH_S);
            Assert.That(s.JoinEndedShown, Is.True, "the refresh keeps it");
            Assert.That(link.Calls, Has.No.Member("leave"));
            s.Q<UiButton>("JoinRetry").EmitPressed();
            Assert.That(link.Calls, Has.Member("leave"), "the join let go");
            Assert.That(s.PopupOpen, Is.True, "ROOM PASSWORD again");
            Assert.That(s.Q("RoomPinAsk"), Is.Not.Null);
            s.Q<UiLineEdit>("RoomPinAsk").Text = "4321";
            s.Q<UiButton>("RoomPinJoin").EmitPressed();
            Assert.That(link.Calls, Has.Member("join:246810:4321:-"), "the same room joined with the new password");
        }

        /// <summary>The same answer to a join that brought no password: the room has one, and its page asks for it (not in Godot).</summary>
        [Test]
        public void ARoomThatHasAPasswordSaysSoToWhoTypedNone()
        {
            link.JoinState = "wrong";
            link.Joining = "246810";
            var view = Make();
            view.OpenRoomPage();
            RoomsScreen s = Shown(view);
            Assert.That(s.JoinEndedShown, Is.True);
            Assert.That(s.Q<Label>("JoinState").text, Is.EqualTo("ROOM 246810 HAS A PASSWORD: ASK ITS HOST"));
            Assert.That((s.Q<UiButton>("JoinBack").text, s.Q<UiButton>("JoinRetry").text), Is.EqualTo(("BACK TO THE ROOMS", "TYPE THE PASSWORD")));
            s.Q<UiButton>("JoinRetry").EmitPressed();
            Assert.That((s.PopupOpen, s.Q("PinMaybe") == null), Is.EqualTo((true, true)), "ROOM PASSWORD, which wants one now");
            s.Q<UiButton>("RoomPinJoin").EmitPressed();
            Assert.That(link.Calls, Has.None.StartsWith("join:"), "not with an empty field");
            s.Q<UiLineEdit>("RoomPinAsk").Text = "4321";
            s.Q<UiButton>("RoomPinJoin").EmitPressed();
            Assert.That(link.Calls, Has.Member("join:246810:4321:-"));
        }

        /// <summary>lobby_friends.gd _build_room_tab, a join that ended other than by a wrong password (FULL, NOT FOUND, CLOSED,
        /// another version), as the room's page opens (open("room"): the lobby's ROOM, _back_to_room_now after a match): the line
        /// why and BACK TO THE ROOMS only, not the create form. BACK TO THE ROOMS lets the join go and shows the list; the page's X
        /// closes CUSTOM ROOM (no on_back), the join kept until CUSTOM ROOM opens again, whose list starts clean.</summary>
        [Test]
        public void AJoinThatEndedOtherwiseHasItsLineAndBackToTheRooms()
        {
            link.JoinState = "full";
            link.Joining = "135790";
            var view = Make();
            view.OpenRoomPage();
            RoomsScreen s = Shown(view);
            Assert.That(s.JoinEndedShown, Is.True);
            Assert.That(s.Q<Label>("JoinState").text, Is.EqualTo("ROOM 135790 IS FULL"));
            Assert.That(s.Q<UiButton>("JoinRetry"), Is.Null, "no TRY ANOTHER PASSWORD");
            Assert.That(s.Q<UiButton>("RoomCreate"), Is.Null, "not the create form");
            s.Q<UiButton>("JoinBack").EmitPressed();
            Assert.That(link.Calls, Has.Member("leave"));
            Assert.That(s.Page, Is.EqualTo("rooms"));
            Assert.That(s.JoinEndedShown, Is.False);

            link.Calls.Clear();
            link.JoinState = "closed";
            link.Joining = "135790";
            view.OpenRoomPage();
            s = Shown(view);
            Assert.That(s.Q<Label>("JoinState").text, Is.EqualTo("ROOM 135790 WAS CLOSED BY ITS HOST"));
            s.Back();                                   // (the page's X)
            Assert.That(view.Dialogs.Modal, Is.Null, "X closes CUSTOM ROOM");
            Assert.That(link.Calls, Has.No.Member("leave"), "the join kept");
            view.OpenFriends("rooms");
            Assert.That(link.Calls, Has.Member("leave"), "CUSTOM ROOM again: the list starts clean");
            Assert.That(Shown(view).Page, Is.EqualTo("rooms"));
        }

        // ------------------------------------------------------------------ out of a room: the lobby says why (review R2)

        /// <summary>lobby_friends.gd _on_room_changed's notice: out of a room (KICK, its host closed it or is gone:
        /// Cloud.room_notice) the lobby in view says why once, in a CUSTOM ROOM notice, with no room page open; the lobby
        /// heard the room from its LobbyReady on, and after it left it hears nothing (the reason kept for the next one).</summary>
        [Test]
        public void ARoomLeftUnderTheBareLobbyIsSaidOnceInACustomRoomNotice()
        {
            var view = Make();
            RoomsHost.LobbyReady(view, false);
            Assert.That(RoomsHost.HeardBy, Is.SameAs(view), "the lobby hears the room while it lives (_connect_net)");
            link.RoomNotice = "THE HOST REMOVED YOU FROM ROOM 123456";
            link.Fire();
            VisualElement n = view.Dialogs.Modal;
            Assert.That(n, Is.Not.Null, "the lobby says why");
            Assert.That(n.Q<Label>("Title").text, Is.EqualTo("CUSTOM ROOM"));
            Assert.That(n.Q<Label>("NoticeText").text, Is.EqualTo("THE HOST REMOVED YOU FROM ROOM 123456"));
            Assert.That(link.RoomNotice, Is.EqualTo(""), "said once: Cloud.room_notice cleared");
            Assert.That(RoomsHost.Screen, Is.Null, "no room screens for it");
            n.Q<UiButton>("NoticeOk").EmitPressed();
            Assert.That(view.Dialogs.Modal, Is.Null, "OK: the bare lobby again");
            link.Fire();
            Assert.That(view.Dialogs.Modal, Is.Null, "not said again");
            RoomsHost.Leave(view);
            Assert.That(RoomsHost.HeardBy, Is.Null, "the lobby left: not heard (_disconnect_net)");
            link.RoomNotice = "THE ROOM WAS CLOSED";
            link.Fire();
            Assert.That(view.Dialogs.Modal, Is.Null);
            Assert.That(link.RoomNotice, Is.EqualTo("THE ROOM WAS CLOSED"), "kept for the lobby that shows next");
        }

        /// <summary>A KICK out of the room this phone's player paid for: the relay's notice says that the fee is back too; another
        /// room's (a free one), and that of a paid match which has started, as it is.</summary>
        [Test]
        public void AKickOutOfAPaidRoomSaysThatTheFeeIsBack()
        {
            var view = Make();
            RoomsHost.LobbyReady(view, false);
            server.PaidNow = new GDict { ["tid"] = "t1", ["code"] = "123456", ["role"] = "player", ["fee"] = 20L };
            link.RoomNotice = "THE HOST REMOVED YOU FROM ROOM 123456";
            link.Fire();
            Assert.That(view.Dialogs.Modal.Q<Label>("NoticeText").text, Is.EqualTo("THE HOST REMOVED YOU FROM ROOM 123456. YOUR ENTRY FEE IS BACK."));
            view.Dialogs.CloseModal();
            link.RoomNotice = "THE HOST REMOVED YOU FROM ROOM 654321";
            link.Fire();
            Assert.That(view.Dialogs.Modal.Q<Label>("NoticeText").text, Is.EqualTo("THE HOST REMOVED YOU FROM ROOM 654321"));
            view.Dialogs.CloseModal();
            server.StartKnownNow = true;
            link.RoomNotice = "THE HOST REMOVED YOU FROM ROOM 123456";
            link.Fire();
            Assert.That(view.Dialogs.Modal.Q<Label>("NoticeText").text, Is.EqualTo("THE HOST REMOVED YOU FROM ROOM 123456"), "its match has started: the fee is in it");
        }

        /// <summary>The two notices of a room that is over say to whoever paid for it that the fee comes back; not once its match has
        /// started, not to its host, whose fee is taken at START, and not of another room.</summary>
        [TestCase("THE HOST CLOSED ROOM 123456")]
        [TestCase("THE HOST OF ROOM 123456 LEFT")]
        public void APaidRoomThatIsOverSaysThatTheFeeComesBack(string why)
        {
            var view = Make();
            RoomsHost.LobbyReady(view, false);
            string Said(string role, string code, bool started)
            {
                server.PaidNow = new GDict { ["tid"] = "t1", ["code"] = code, ["role"] = role, ["fee"] = 20L };
                server.StartKnownNow = started;
                link.RoomNotice = why;
                link.Fire();
                string text = view.Dialogs.Modal.Q<Label>("NoticeText").text;
                view.Dialogs.CloseModal();
                return text;
            }
            Assert.That(Said("player", "123456", false), Is.EqualTo(why + ". YOUR ENTRY FEE COMES BACK BY ITSELF."));
            Assert.That(Said("player", "123456", true), Is.EqualTo(why));
            Assert.That(Said("player", "654321", false), Is.EqualTo(why));
            Assert.That(Said("host", "123456", false), Is.EqualTo(why));
        }

        /// <summary>The question at the X of a paid room's page says that the fee comes back, before its START only.</summary>
        [Test]
        public void LeavingAPaidRoomSaysThatTheFeeComesBack()
        {
            link.JoinState = "in";
            link.Joining = "123456";
            link.InRoomNow = true;
            server.PaidNow = server.RoomPaidNow = new GDict { ["tid"] = "t1", ["code"] = "123456", ["role"] = "player", ["fee"] = 20L, ["size"] = 1L };
            var view = Make();
            view.OpenRoomPage();
            RoomsScreen s = Shown(view);
            s.Q<UiButton>("RoomsClose").EmitPressed();
            Assert.That(s.Q<Label>("ConfirmText").text, Is.EqualTo("You leave the room. You can join it again while it is open.\nYOUR ENTRY FEE COMES BACK BY ITSELF."));
            s.Q<UiButton>("ConfirmCancel").EmitPressed();
            server.StartKnownNow = true;
            s.Q<UiButton>("RoomsClose").EmitPressed();
            Assert.That(s.Q<Label>("ConfirmText").text, Is.EqualTo("You leave the room. You can join it again while it is open."));
        }

        /// <summary>A join that failed once its fee was paid says that the fee comes back, also when the challenge was let go meanwhile and the
        /// page is built again; a later join of the same room with no fee says nothing of one.</summary>
        [Test]
        public void AJoinThatFailedAfterItsFeeWasPaidSaysThatItComesBack()
        {
            link.JoinState = "asking";
            link.Joining = "135790";
            server.PaidNow = new GDict { ["tid"] = "t1", ["code"] = "135790", ["role"] = "player", ["fee"] = 20L };
            var view = Make();
            view.OpenRoomPage();
            RoomsScreen s = Shown(view);
            link.JoinState = "full";
            link.Fire();
            Assert.That(s.Q<Label>("JoinState").text, Is.EqualTo("ROOM 135790 IS FULL"));
            Assert.That(s.Q<Label>("JoinFee").text, Is.EqualTo("YOUR ENTRY FEE COMES BACK BY ITSELF."));
            server.PaidNow = new GDict();
            view.OpenRoomPage();
            Assert.That(Shown(view).Q<Label>("JoinFee"), Is.Not.Null, "(ServerApi.FollowPaid let it go)");

            link.JoinState = "asking";
            view.OpenRoomPage();
            link.JoinState = "full";
            link.Fire();
            Assert.That(Shown(view).JoinEndedShown, Is.True);
            Assert.That(Shown(view).Q<Label>("JoinFee"), Is.Null, "a free one");
        }

        /// <summary>A paid room's page shows how long the room stays open, to its host and to a player: the server is asked once when it closes
        /// (its card's own time until it answers). A free room has no such chip.</summary>
        [TestCase(true)]
        [TestCase(false)]
        public void APaidRoomsPageShowsHowLongItStaysOpen(bool host)
        {
            if (host)
                InMyRoom();
            else
            {
                link.JoinState = "in";
                link.Joining = "123456";
                link.InRoomNow = true;
            }
            var view = Make();
            view.OpenRoomPage();
            RoomsScreen s = Shown(view);
            Assert.That(UiLayout.IsVisible(s.Q("RoomLeft")), Is.False, "a free room");
            long Now() => System.DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            server.RoomPaidNow = new GDict { ["tid"] = "t1", ["code"] = "123456", ["role"] = host ? "host" : "player", ["fee"] = 20L, ["size"] = 1L };
            RoomsHost.Process(view, RoomsHost.REFRESH_S);
            Assert.That(UiLayout.IsVisible(s.Q("RoomLeft")), Is.False, "not known: not shown");
            Assert.That(server.PageAsks, Is.EqualTo(new[] { "t1" }));
            server.PageNow = new GDict { ["state"] = "open", ["deadline"] = Now() + 750000 };
            for (int i = 0; i < 40; i++)
            {
                clock.Ms += 400;
                RoomsHost.Process(view, RoomsHost.REFRESH_S);
            }
            Assert.That(UiLayout.IsVisible(s.Q("RoomLeft")), Is.True);
            Assert.That(s.Q<Label>("RoomLeftText").text, Does.Match("^CLOSES IN 12:[0-3][0-9]$"));
            Assert.That(server.PageAsks, Is.EqualTo(new[] { "t1", "t1" }), "asked again once, until it answered");
            server.RoomPaidNow = new GDict();
            RoomsHost.Process(view, RoomsHost.REFRESH_S);
            Assert.That(UiLayout.IsVisible(s.Q("RoomLeft")), Is.False, "its START went, or it is a free one now");
        }

        /// <summary>The game's server says that this phone's player is out of the paid room (IRoomsServer.PutOut) while the relay's
        /// room does not know: the phone leaves it and the lobby says why, over the room's page too, whose OK leads to the list.</summary>
        [TestCase(true)]
        [TestCase(false)]
        public void TheServersWordThatHeIsOutEndsTheRoomHereAndIsSaid(bool onThePage)
        {
            link.JoinState = "in";
            link.Joining = "123456";
            link.InRoomNow = true;
            var view = Make();
            RoomsHost.LobbyReady(view, false);
            if (onThePage)
                view.OpenRoomPage();
            server.TellPutOut("123456", "THE HOST REMOVED YOU FROM ROOM 123456. YOUR ENTRY FEE IS BACK.");
            Assert.That(link.Calls, Has.Member("leave"), "the relay's room is left");
            VisualElement n = view.Dialogs.Modal;
            Assert.That(n.Q<Label>("Title").text + ": " + n.Q<Label>("NoticeText").text, Is.EqualTo("CUSTOM ROOM: THE HOST REMOVED YOU FROM ROOM 123456. YOUR ENTRY FEE IS BACK."));
            Assert.That(link.RoomNotice, Is.EqualTo(""), "said once");
            link.InRoomNow = false;
            n.Q<UiButton>("NoticeOk").EmitPressed();
            if (onThePage)
                Assert.That(Shown(view).Page, Is.EqualTo("rooms"), "OK: the list of rooms");
            else
                Assert.That(view.Dialogs.Modal, Is.Null, "OK: the bare lobby again");
            RoomsHost.Leave(view);
            server.TellPutOut("123456", "AGAIN");
            Assert.That(view.Dialogs.Modal == null || onThePage, Is.True, "a lobby that left hears nothing");
        }

        /// <summary>A host whose paid room the server closed (its time was over): the room is closed here too.</summary>
        [Test]
        public void TheServersWordThatAHostsRoomIsOverClosesIt()
        {
            link.RoomCode = "123456";
            link.InRoomNow = true;
            var view = Make();
            RoomsHost.LobbyReady(view, false);
            server.TellPutOut("123456", "ROOM 123456 IS CLOSED. EVERY ENTRY FEE IS BACK.");
            Assert.That(link.Calls, Has.Member("close"));
            Assert.That(view.Dialogs.Modal.Q<Label>("NoticeText").text, Is.EqualTo("ROOM 123456 IS CLOSED. EVERY ENTRY FEE IS BACK."));
        }

        /// <summary>_on_room_changed's notice over the room's own page: said by the lobby (not the page), and its OK and Android
        /// back lead to the list of rooms; the live room list is followed meanwhile (its meta rooms_live).</summary>
        [Test]
        public void ARoomLeftWhileItsPageIsOpenIsSaidAndOkOrBackLeadToTheList()
        {
            link.JoinState = "in";
            link.InRoomNow = true;
            var view = Make();
            view.OpenRoomPage();
            Assert.That(Shown(view).Page, Is.EqualTo("room"));
            link.JoinState = "";
            link.InRoomNow = false;
            link.RoomNotice = "THE HOST REMOVED YOU FROM ROOM 123456";
            link.Fire();
            VisualElement n = view.Dialogs.Modal;
            Assert.That(n.Q<Label>("NoticeText").text, Is.EqualTo("THE HOST REMOVED YOU FROM ROOM 123456"));
            Assert.That(n.Q<Label>("Title").text, Is.EqualTo("CUSTOM ROOM"));
            Assert.That(n.Q<RoomsScreen>(), Is.Null, "the lobby's notice, over the page");
            Assert.That(UiLayout.HasMeta(n, "rooms_live"), Is.True, "the live room list followed meanwhile");
            Assert.That(link.RoomNotice, Is.EqualTo(""));
            n.Q<UiButton>("NoticeOk").EmitPressed();
            Assert.That(Shown(view).Page, Is.EqualTo("rooms"), "OK: the list of rooms");
            link.JoinState = "in";
            link.InRoomNow = true;
            view.OpenRoomPage();
            Assert.That(Shown(view).Page, Is.EqualTo("room"));
            link.JoinState = "";
            link.InRoomNow = false;
            link.RoomNotice = "THE ROOM WAS CLOSED";
            link.Fire();
            Assert.That(view.Dialogs.Modal.Q<Label>("NoticeText").text, Is.EqualTo("THE ROOM WAS CLOSED"));
            view.GoBack();
            Assert.That(Shown(view).Page, Is.EqualTo("rooms"), "Android back: the list of rooms");
        }

        // ------------------------------------------------------------------ the room tab every frame (review R3)

        /// <summary>lobby.gd _follow_room runs every frame: over a room of the game's own Cloud the room tab follows it allocating
        /// nothing while its count stays (CloudRoomsLink.GroupSize: group.get("size", 1) read with no boxed default).</summary>
        [Test]
        public void TheRoomTabFollowsARoomOfTheGamesOwnCloudWithoutAllocating()
        {
            Cloud cloud = OwnCloudRooms();
            cloud.OpenRoom("", new GDict(), "", 2, false);
            IRoomsLink rooms = RoomsHooks.Link;
            Assert.That(rooms.GroupSize(), Is.EqualTo(2L), "(a DUO room)");
            var tab = new RoomTab(null);
            Assert.That(tab.Follow(rooms, true), Is.True, "(shown)");
            Assert.That(tab.text, Is.EqualTo("IN ROOM 1/4"), "this phone alone in its DUO room");
            QuietFrame.AllocatesNothing(() => { for (int i = 0; i < 1000; i++) tab.Follow(rooms, true); }, "1000 frames in the room");
            cloud.Group = new GDict { ["room"] = cloud.RoomCode };
            Assert.That(rooms.GroupSize(), Is.EqualTo(1L), "a group with no size: 1");
        }

        // ------------------------------------------------------------------ the paid entry popups: the coins lane's one copy (F10)

        /// <summary>The game's server the coins lane's popups read (its wallets not known yet: no fee is stopped), with no
        /// network.</summary>
        void CoinsServer() => Services.Register(new ServerApi(null, clock, new FakeFiles(), game, log));

        static GDict PaidCard(string code, long fee) => new GDict
        {
            ["tid"] = "t" + code, ["code"] = code, ["host"] = "p" + code, ["fee"] = fee, ["size"] = 1L, ["paid"] = 1L, ["total"] = 2L,
            ["name"] = "PAID " + code, ["pw"] = false, ["rules"] = "",
        };

        /// <summary>A paid room whose host is there: his room card is on the relay's list.</summary>
        GDict PaidRoom(string code, long fee)
        {
            GDict pc = PaidCard(code, fee);
            link.Listed.Add(Room(code, GV.Str(pc["host"])));
            return pc;
        }

        /// <summary>JOIN on a PAID CUSTOM card whose host has no room card on the list (not as Godot: Tools/ported_from/gap_money.txt):
        /// the page's line looks for him a moment, then a popup waits for him, with CANCEL, and after three minutes the line says what to
        /// do; no ENTRY FEE question, nothing paid or joined. His card come meanwhile, the question opens by itself (the page's
        /// refresh: RoomsHost.Process, RoomsChanged).</summary>
        [Test]
        public void APaidRoomWhoseHostIsNotThereIsSaidOnThePageAndAsksNoFee()
        {
            var view = Make();
            CoinsServer();
            GDict pc = PaidCard("444444", 20);
            server.Open.Add(pc);
            view.OpenFriends("rooms");
            RoomsScreen s = Shown(view);
            s.Flow.JoinPaid(pc);
            RoomsHost.Process(view, RoomsHost.REFRESH_S);
            Assert.That(s.NoteText, Is.EqualTo(RoomTexts.LookingAt("444444")));
            void Wait()
            {
                clock.Ms += RoomsFlow.HOST_WAIT_MS;
                RoomsHost.Process(view, RoomsHost.REFRESH_S);
                Assert.That(Shown(view), Is.SameAs(s), "the page stays: no ENTRY FEE question");
                Assert.That(s.Q("HostWait"), Is.Not.Null, "the popup that waits");
                Assert.That(s.Q("HostWait").Q<Label>("Title").text, Is.EqualTo("WAITING FOR THE HOST TO COME BACK"));
                Assert.That(s.Q("HostWait").Q<UiButton>("ConfirmCancel").text, Is.EqualTo("CANCEL"));
            }
            Wait();
            for (int i = 0; i < 180; i++)
            {
                clock.Ms += 1000;
                RoomsHost.Process(view, RoomsHost.REFRESH_S);
            }
            Assert.That(s.PopupOpen, Is.False, "three minutes: over");
            Assert.That(s.NoteText, Is.EqualTo(RoomTexts.NO_HOST));

            s.Flow.JoinPaid(pc);
            Wait();
            s.Q("HostWait").Q<UiButton>("ConfirmCancel").EmitPressed();
            Assert.That((s.PopupOpen, s.NoteText), Is.EqualTo((false, "")), "CANCEL");
            RoomsHost.Process(view, RoomsHost.REFRESH_S);
            Assert.That(s.PopupOpen, Is.False);

            s.Flow.JoinPaid(pc);
            Wait();
            PaidRoom("444444", 20);
            link.Fire();
            Assert.That(view.Dialogs.Modal.Q("FeeHead"), Is.Not.Null, "his card came: the question");
            Assert.That(server.Calls, Has.None.StartsWith("pay:"));
            Assert.That(link.Calls, Has.None.StartsWith("join:"));
        }

        /// <summary>A paid room's JOIN on a phone that is offline itself says what the phone waits for (RoomsFlow.AwaitHost), only as long as
        /// it does: online again the line goes, on the paid list and on the free one (a typed ID), whose status line has no other.</summary>
        [Test]
        public void TheOfflineLineOfAPaidJoinGoesOnceThePhoneIsOnlineAgain()
        {
            var view = Make();
            CoinsServer();
            view.OpenFriends("rooms");
            RoomsScreen s = Shown(view);
            foreach (bool paidList in new[] { true, false })
            {
                s.Flow.RoomsPaid = paidList;
                s.Open("rooms");
                link.Online = false;
                link.OfflineLine = "CONNECTING...";
                s.Flow.JoinPaid(PaidCard("444444", 20));
                Assert.That(s.NoteText, Is.EqualTo("CONNECTING..."), "paid list " + paidList);
                link.OfflineLine = "NO INTERNET: RETRYING... TRAINING STILL WORKS";
                RoomsHost.Process(view, RoomsHost.REFRESH_S * 1.1);
                Assert.That(s.NoteText, Is.EqualTo(link.OfflineLine), "what it waits for now, paid list " + paidList);
                link.Online = true;
                RoomsHost.Process(view, RoomsHost.REFRESH_S * 1.1);
                Assert.That(s.NoteText, Is.EqualTo(""), "online again, paid list " + paidList);

                link.Online = false;
                s.Flow.JoinPaid(PaidCard("444444", 20));
                s.Open("rooms");
                Assert.That(s.NoteText, Is.EqualTo(paidList ? link.OfflineLine : ""), "the page opened again has no note, paid list " + paidList);
                link.Online = true;
            }
        }

        /// <summary>
        /// audit_money F10 (lobby_friends.gd _pay_entry: LobbyCoins.confirm_fee(lobby, ...)): a PAID CUSTOM room's JOIN asks its
        /// ENTRY FEE with the coins lane's question (FeeHead, FeePool, FeeText, FeeLine: the one that follows the wallets) in the
        /// lobby's own frame, in the CUSTOM ROOM page's place; the phone's back and CANCEL open the list again with nothing paid;
        /// JOIN FOR n opens the list again, says PAYING THE ENTRY FEE..., pays, and once the server took the fee the room is joined.
        /// </summary>
        [Test]
        public void APaidRoomsEntryFeeIsTheCoinsLanesQuestionInTheLobbysFrame()
        {
            var view = Make();
            CoinsServer();
            GDict pc = PaidRoom("444444", 20);
            server.Open.Add(pc);
            view.OpenFriends("rooms");
            RoomsScreen s = Shown(view);
            s.Flow.JoinPaid(pc);
            VisualElement q = view.Dialogs.Modal;
            Assert.That(q, Is.Not.Null);
            Assert.That(q.Q<RoomsScreen>("RoomsScreen"), Is.Null, "the question takes the page's place: one popup stack");
            Assert.That(q.Q<Label>("Title").text, Is.EqualTo(CoinsTexts.FEE_TITLE));
            Assert.That(q.Q("FeeHead"), Is.Not.Null, "the coins lane's question (its coin line)");
            Assert.That(q.Q("FeePool"), Is.Not.Null);
            Assert.That(q.Q<Label>("FeeText").text, Does.StartWith(CoinsTexts.FEE_RULES));
            Assert.That(q.Q<Label>("FeeLine").text, Does.StartWith("PAID 444444"));
            Assert.That(UiLayout.HasMeta(q, "rooms_live"), Is.True, "the list behind it stays live");
            Assert.That(view.Query("Modal").ToList().Count, Is.EqualTo(1));

            view.GoBack();
            Assert.That(Shown(view), Is.SameAs(s), "the phone's back: the list again");
            Assert.That(s.Page, Is.EqualTo("rooms"));
            Assert.That(UiLayout.HasMeta(view.Dialogs.Modal, "rooms_live"), Is.True);
            s.Flow.JoinPaid(pc);
            view.Dialogs.Modal.Q<UiButton>("ConfirmCancel").EmitPressed();
            Assert.That(Shown(view).Page, Is.EqualTo("rooms"), "CANCEL: the list again");
            Assert.That(server.Calls, Has.None.StartsWith("pay:"), "nothing paid");
            Assert.That(link.Calls, Has.None.StartsWith("join:"), "no room joined");

            server.Defer = true;                    // (the server answers later)
            s.Flow.JoinPaid(pc);
            view.Dialogs.Modal.Q<UiButton>("ConfirmOk").EmitPressed();
            Assert.That(Shown(view), Is.SameAs(s), "JOIN FOR 20: the list again");
            Assert.That(s.NoteText, Is.EqualTo(RoomTexts.PAYING));
            Assert.That(server.Calls, Does.Contain("pay:t444444"));
            Assert.That(link.Calls, Has.None.StartsWith("join:"), "not before the fee is taken");
            server.Pending[0](null);
            Assert.That(link.Calls, Does.Contain("join:444444::card"), "the fee taken: the room joined");
            Assert.That(Shown(view).Page, Is.EqualTo("room"));
        }

        /// <summary>A server that takes every call (POST /v1/adult: the player's YES).</summary>
        sealed class TakesAll : IHttp
        {
            public readonly List<string> Sent = new List<string>();

            public void Send(HttpReq req, System.Action<HttpResp> done)
            {
                Sent.Add(req.Method + " " + req.Url.Substring(ServerApi.BaseUrl().Length));
                done(new HttpResp { Code = 200, Body = System.Text.Encoding.UTF8.GetBytes("{\"ok\":true}") });
            }
        }

        /// <summary>The game's server, whose owner has asked that paid rooms are for players of 18 or older.</summary>
        ServerApi AdultServer(TakesAll http)
        {
            var api = new ServerApi(http, clock, new FakeFiles(), game, log) { Cloud = new MoneyPhone() };
            api.SetCfg(ServerApi.CleanCfg(new GDict { ["adult_only"] = true }));
            Services.Register(api);
            return api;
        }

        /// <summary>The question in the lobby's own frame, in the page's place, with the list behind it live.</summary>
        static VisualElement AdultAsked(Lobby view)
        {
            VisualElement q = view.Dialogs.Modal;
            Assert.That(q?.Q("AdultAsk"), Is.Not.Null, "ARE YOU 18 OR OLDER?");
            Assert.That(q.Q<Label>("Title").text, Is.EqualTo(CoinsTexts.ADULT_ASK));
            Assert.That(q.Q<Label>("AdultWhy").text, Is.EqualTo(CoinsTexts.AdultWhy("paid")));
            Assert.That(q.Q<RoomsScreen>("RoomsScreen"), Is.Null, "one popup stack");
            Assert.That(UiLayout.HasMeta(q, "rooms_live"), Is.True, "the list behind it stays live");
            Assert.That(view.Query("Modal").ToList().Count, Is.EqualTo(1));
            return q;
        }

        /// <summary>ARE YOU 18 OR OLDER? (Tools/ported_from/gap_doors.txt) before a PAID CUSTOM room's JOIN (RoomsHost.EnvFor's AskAdult): the
        /// coins lane's question in the lobby's own frame; NO and the phone's back open the list again with nothing sent; YES goes to the
        /// server and leads to the ENTRY FEE.</summary>
        [Test]
        public void APaidRoomAsksForEighteenFirstInTheLobbysFrame()
        {
            var view = Make();
            var http = new TakesAll();
            ServerApi api = AdultServer(http);
            var real = new ServerRoomsAdapter(api);
            server.AdultAsked = real.AsksAdult();
            Assert.That(server.AdultAsked, Is.True);
            GDict pc = PaidRoom("444444", 20);
            server.Open.Add(pc);
            view.OpenFriends("rooms");
            RoomsScreen s = Shown(view);
            s.Flow.JoinPaid(pc);
            AdultAsked(view).Q<UiButton>("AdultNo").EmitPressed();
            Assert.That(Shown(view), Is.SameAs(s), "NO: the list again");
            s.Flow.JoinPaid(pc);
            AdultAsked(view);
            view.GoBack();
            Assert.That(Shown(view).Page, Is.EqualTo("rooms"), "the phone's back: the list again");
            Assert.That(http.Sent, Has.None.EqualTo("POST /v1/adult"));

            s.Flow.JoinPaid(pc);
            VisualElement q = AdultAsked(view);
            server.AdultAsked = false;              // (as the adapter says once the server has it: below)
            q.Q<UiButton>("AdultYes").EmitPressed();
            Assert.That(http.Sent, Has.Exactly(1).EqualTo("POST /v1/adult"));
            Assert.That(real.AsksAdult(), Is.False);
            Assert.That(view.Dialogs.Modal.Q("FeeHead"), Is.Not.Null, "YES: the ENTRY FEE, with no second JOIN");
            Assert.That(server.Calls, Has.None.StartsWith("pay:"));
            view.Dialogs.Modal.Q<UiButton>("ConfirmOk").EmitPressed();
            Assert.That(server.Calls, Does.Contain("pay:t444444"));
            Assert.That(Shown(view).Page, Is.EqualTo("room"));
        }

        /// <summary>INVITE ALL ONLINE the server refuses because it has no YES of this account (403 "adult"): the question in the page's
        /// place; NO: the room's page, to be tapped again; YES: the invites go with no second tap.</summary>
        [Test]
        public void InviteAllAsksForEighteenWhenTheServerDoes()
        {
            InMyRoom();
            server.RoomPaidNow = new GDict { ["fee"] = 20L, ["size"] = 1L, ["role"] = "host", ["tid"] = "t1" };
            server.NextInvite = new ServerReply { Err = ServerApi.ADULT_ERR, Code = 403 };
            var view = Make();
            var http = new TakesAll();
            AdultServer(http);
            view.OpenFriends("rooms");
            UiButton Invite() => Shown(view).Q<UiButton>("RoomInviteAll");
            Invite().EmitPressed();
            AdultAsked(view).Q<UiButton>("AdultNo").EmitPressed();
            Assert.That((Shown(view).Page, Invite().text, Invite().Disabled), Is.EqualTo(("room", "INVITE ALL ONLINE", false)), "NO: the room's page");
            Assert.That(http.Sent, Has.None.EqualTo("POST /v1/adult"));
            Invite().EmitPressed();
            VisualElement q = AdultAsked(view);
            server.NextInvite = new ServerReply { Ok = true };
            q.Q<UiButton>("AdultYes").EmitPressed();
            Assert.That(http.Sent, Has.Exactly(1).EqualTo("POST /v1/adult"));
            Assert.That((Shown(view).Page, Invite().text), Is.EqualTo(("room", "INVITED")));
            Assert.That(server.Calls.FindAll(c => c == "invite_all").Count, Is.EqualTo(3));
        }

        /// <summary>audit_money F10 (lobby_friends.gd join_paid: LobbyCoins.not_enough): a PAID CUSTOM room's JOIN with too few
        /// coins gives the coins lane's NOT ENOUGH COINS in the lobby's own frame; CANCEL opens the list again; ADD COINS opens
        /// COINS in the same stack.</summary>
        [Test]
        public void TooFewCoinsForAPaidRoomIsTheCoinsLanesNotEnoughInTheLobbysFrame()
        {
            var view = Make();
            CoinsServer();
            server.Total = 5;
            GDict pc = PaidRoom("444444", 20);
            view.OpenFriends("rooms");
            RoomsScreen s = Shown(view);
            s.Flow.JoinPaid(pc);
            VisualElement q = view.Dialogs.Modal;
            Assert.That(q.Q("NoCoins"), Is.Not.Null, "NOT ENOUGH COINS");
            Assert.That(q.Q("NoCoinsHaveCoins"), Is.Not.Null, "the coins lane's (its coin line)");
            Assert.That(q.Q<Label>("NoCoinsText").text, Is.EqualTo(CoinsTexts.NotEnoughText(20)));
            Assert.That(q.Q<RoomsScreen>("RoomsScreen"), Is.Null, "in the page's place");
            q.Q<UiButton>("ConfirmCancel").EmitPressed();
            Assert.That(Shown(view), Is.SameAs(s), "CANCEL: the list again");
            Assert.That(s.Page, Is.EqualTo("rooms"));
            s.Flow.JoinPaid(pc);
            view.Dialogs.Modal.Q<UiButton>("NoCoinsAdd").EmitPressed();
            Assert.That(view.Dialogs.Modal?.Q("CoinsPage"), Is.Not.Null, "ADD COINS: the COINS page, in the lobby's stack");
            Assert.That(view.Query("Modal").ToList().Count, Is.EqualTo(1));
            Assert.That(server.Calls, Has.None.StartsWith("pay:"));
        }

        /// <summary>audit_money F10 on the room's page (lobby_friends.gd pay_in_room: _pay_entry back to "room"): a player in a paid
        /// room whose fee is not paid is asked it in the page's place; the phone's back brings the room's page again (its PAID rooms
        /// read again, as open("room") does).</summary>
        [Test]
        public void ThePaidRoomsFeeAskedFromItsPageGoesBackToThatPage()
        {
            link.JoinState = "in";
            link.InRoomNow = true;
            var view = Make();
            CoinsServer();
            view.OpenFriends("rooms");
            RoomsScreen s = Shown(view);
            Assert.That(s.RoomPageRole, Is.EqualTo("player"));
            int reads = server.Calls.FindAll(c => c == "fetch_open:False").Count;
            s.Flow.PayInRoom(PaidCard("444444", 20));
            Assert.That(view.Dialogs.Modal.Q("FeeHead"), Is.Not.Null, "the coins lane's question");
            view.GoBack();
            Assert.That(Shown(view), Is.SameAs(s));
            Assert.That(s.Page, Is.EqualTo("room"), "the room's page again");
            Assert.That(s.RoomPageRole, Is.EqualTo("player"));
            Assert.That(server.Calls.FindAll(c => c == "fetch_open:False").Count, Is.EqualTo(reads + 1), "its ENTRY read again");
            Assert.That(server.Calls, Has.None.StartsWith("pay:"));
        }

        /// <summary>Review round 3, R2 (lobby_friends.gd _on_room_changed's on_rooms: _net_kind in ["room", "rooms"] and the
        /// modal's meta rooms_live): a room gone while the ENTRY FEE question is up in its page's place (the coins lane's popup
        /// in the lobby's frame, its meta rooms_live: lobby_coins.gd confirm_fee) is said over the lobby, and its OK and the
        /// phone's back lead to the list of rooms, not to the bare lobby; nothing is paid.</summary>
        [Test]
        public void ARoomGoneWhileItsEntryFeeIsAskedIsSaidAndOkOrBackLeadToTheList()
        {
            link.JoinState = "in";
            link.InRoomNow = true;
            var view = Make();
            CoinsServer();
            view.OpenFriends("rooms");
            Assert.That(Shown(view).RoomPageRole, Is.EqualTo("player"));
            Assert.That(RoomsHost.RoomsKindOn(view), Is.True, "(_net_kind: the room)");
            Shown(view).Flow.PayInRoom(PaidCard("444444", 20));
            Assert.That(view.Dialogs.Modal.Q("FeeHead"), Is.Not.Null, "the ENTRY FEE question in the page's place");
            Assert.That(view.Dialogs.Modal.Q<RoomsScreen>(), Is.Null);
            link.JoinState = "";
            link.InRoomNow = false;
            link.RoomNotice = "THE HOST REMOVED YOU FROM ROOM 444444";
            link.Fire();
            VisualElement n = view.Dialogs.Modal;
            Assert.That(n.Q<Label>("Title").text, Is.EqualTo("CUSTOM ROOM"));
            Assert.That(n.Q<Label>("NoticeText").text, Is.EqualTo("THE HOST REMOVED YOU FROM ROOM 444444"));
            Assert.That(n.Q("FeeHead"), Is.Null, "the notice in the question's place");
            Assert.That(UiLayout.HasMeta(n, "rooms_live"), Is.True, "the live room list followed meanwhile");
            n.Q<UiButton>("NoticeOk").EmitPressed();
            Assert.That(Shown(view).Page, Is.EqualTo("rooms"), "OK: the list of rooms, not the bare lobby");

            link.JoinState = "in";
            link.InRoomNow = true;
            view.OpenRoomPage();
            Shown(view).Flow.PayInRoom(PaidCard("444444", 20));
            Assert.That(view.Dialogs.Modal.Q("FeeHead"), Is.Not.Null);
            link.JoinState = "";
            link.InRoomNow = false;
            link.RoomNotice = "THE ROOM WAS CLOSED";
            link.Fire();
            Assert.That(view.Dialogs.Modal.Q<Label>("NoticeText").text, Is.EqualTo("THE ROOM WAS CLOSED"));
            view.GoBack();
            Assert.That(Shown(view).Page, Is.EqualTo("rooms"), "the phone's back: the list of rooms");
            Assert.That(server.Calls, Has.None.StartsWith("pay:"), "nothing paid");
        }

        /// <summary>on_rooms asks the kind of page lobby_friends.gd opened last (_net_kind), not the page on screen: after the
        /// CUSTOM ROOM page closed, a room gone while SELECT MODE is open (its meta rooms_live) still leads to the list; over
        /// the bare lobby it is a plain notice.</summary>
        [Test]
        public void ARoomGoneOverSelectModeAfterCustomRoomLeadsToTheList()
        {
            var view = Make();
            view.OpenFriends("rooms");
            Shown(view).Q<UiButton>("RoomsClose").EmitPressed();
            Assert.That(view.Dialogs.Modal, Is.Null, "the list's X: the lobby");
            Assert.That(RoomsHost.RoomsKindOn(view), Is.True, "(_net_kind stays the rooms')");
            view.Dialogs.SelectMode();
            RoomsHost.Process(view, 0.0);
            Assert.That(UiLayout.HasMeta(view.Dialogs.Modal, "rooms_live"), Is.True, "(SELECT MODE follows the live rooms)");
            link.RoomNotice = "THE HOST OF ROOM 123456 LEFT";
            link.Fire();
            Assert.That(view.Dialogs.Modal.Q<Label>("NoticeText").text, Is.EqualTo("THE HOST OF ROOM 123456 LEFT"));
            view.Dialogs.Modal.Q<UiButton>("NoticeOk").EmitPressed();
            Assert.That(Shown(view).Page, Is.EqualTo("rooms"), "OK: the list of rooms");

            Shown(view).Q<UiButton>("RoomsClose").EmitPressed();
            link.RoomNotice = "THE ROOM WAS CLOSED";
            link.Fire();
            Assert.That(view.Dialogs.Modal.Q<Label>("NoticeText").text, Is.EqualTo("THE ROOM WAS CLOSED"));
            view.Dialogs.Modal.Q<UiButton>("NoticeOk").EmitPressed();
            Assert.That(view.Dialogs.Modal, Is.Null, "over the bare lobby: OK closes it");

            view.OpenFriends("friends");                // (another LobbyFriends page: _net_kind "friends")
            Assert.That(RoomsHost.RoomsKindOn(view), Is.False);
            view.Dialogs.CloseModal();
            view.Dialogs.SelectMode();
            RoomsHost.Process(view, 0.0);
            link.RoomNotice = "THE HOST OF ROOM 123456 LEFT";
            link.Fire();
            Assert.That(view.Dialogs.Modal.Q<Label>("NoticeText").text, Is.EqualTo("THE HOST OF ROOM 123456 LEFT"));
            view.Dialogs.Modal.Q<UiButton>("NoticeOk").EmitPressed();
            Assert.That(view.Dialogs.Modal, Is.Null, "after FRIENDS a plain notice: OK closes it");
            view.OpenFriends("rooms");
            Assert.That(RoomsHost.RoomsKindOn(view), Is.True, "CUSTOM ROOM again");
        }

        /// <summary>Review round 3, R3 (lobby_friends.gd _create_paid and _pay_entry: "if not is_instance_valid(lobby) or not
        /// lobby.is_inside_tree(): return"): the paid answers of a lobby that left (RoomsHost.Leave: on_lobby_exit) are dropped: a
        /// paid room made after the player closed the page and the lobby went opens no room on the relay, an entry fee taken
        /// joins none, and no screen is made again for the dead lobby nor the room heard for it.</summary>
        [Test]
        public void ThePaidAnswersOfALobbyThatLeftAreDropped()
        {
            var view = Make();
            CoinsServer();
            server.Defer = true;
            view.OpenFriends("rooms");
            RoomsScreen s = Shown(view);
            s.Flow.CreatePage(true);
            s.Flow.Draft.SetFee(20);
            s.Flow.CreateRoom();
            Assert.That(server.Calls, Does.Contain("create:654321:20"));
            Assert.That(s.NoteText, Is.EqualTo(RoomTexts.CREATING_PAID));
            Assert.That(RoomsHost.LobbyUp(view), Is.True);
            view.GoBack();                              // (the create form's X: the list)
            view.GoBack();                              // (the list's X: the lobby)
            Assert.That(view.Dialogs.Modal, Is.Null);
            RoomsHost.Leave(view);                      // (START of a quick match: the lobby's scene unloaded)
            Assert.That(RoomsHost.LobbyUp(view), Is.False);
            server.PaidNow = new GDict { ["tid"] = "tNEW" };
            server.Pending[0](null);
            Assert.That(link.Calls, Has.None.StartsWith("open:"), "no room opens on the relay");
            Assert.That(link.RoomTid, Is.EqualTo(""));
            Assert.That(RoomsHost.Screen, Is.Null, "no screen made again for the dead lobby");
            Assert.That(RoomsHost.HeardBy, Is.Null, "the room not heard for it");
            Assert.That(view.Dialogs.Modal, Is.Null);

            var next = Make();                          // (the next lobby: an entry fee paid, then it leaves too)
            server.PaidNow = new GDict();
            GDict pc = PaidRoom("444444", 20);
            server.Open.Add(pc);
            next.OpenFriends("rooms");
            Shown(next).Flow.JoinPaid(pc);
            next.Dialogs.Modal.Q<UiButton>("ConfirmOk").EmitPressed();
            Assert.That(server.Calls, Does.Contain("pay:t444444"));
            RoomsHost.Leave(next);
            server.Pending[1](null);
            Assert.That(link.Calls, Has.None.StartsWith("join:"), "no room joined (the fee comes back by itself)");
            Assert.That(RoomsHost.Screen, Is.Null);
            Assert.That(RoomsHost.HeardBy, Is.Null);
            Assert.That(next.Q<Label>("NoticeText"), Is.Null, "no notice over it");
        }

        /// <summary>lobby_friends.gd _look_holds: the server's answer about a room tapped (LOOKING AT ROOM...) goes on only while the
        /// page that asked is open: after the page's X it is dropped, so no ENTRY FEE question comes up over the lobby later and
        /// nothing is joined.</summary>
        [Test]
        public void ARoomsAnswerAfterThePageClosedAsksNoFeeOverTheLobby()
        {
            var view = Make();
            CoinsServer();
            server.HoldCodes = true;
            view.OpenFriends("rooms");
            RoomsScreen s = Shown(view);
            s.Flow.JoinPublic("444444", "", new GDict(), new GDict());
            Assert.That(s.NoteText, Is.EqualTo(RoomTexts.LookingAt("444444")));
            Assert.That(server.CodeAsks.Count, Is.EqualTo(1));
            view.GoBack();
            Assert.That(view.Dialogs.Modal, Is.Null, "the list's X: the lobby");
            server.CodeAsks[0](true, new List<object> { PaidCard("444444", 20) });
            Assert.That(view.Dialogs.Modal, Is.Null, "the answer dropped: no ENTRY FEE question over the lobby");
            Assert.That(link.Calls, Has.None.StartsWith("join:"), "nothing joined");

            // the same answer while the page is open goes on: the fee is asked
            view.OpenFriends("rooms");
            s.Flow.JoinPublic("444444", "", new GDict(), new GDict());
            server.CodeAsks[1](true, new List<object> { PaidRoom("444444", 20) });
            Assert.That(view.Dialogs.Modal?.Q("FeeHead"), Is.Not.Null);
        }

        /// <summary>lobby_friends.gd _paid_error: the server's no to an entry fee is said on the page that asked while it is open
        /// (its status line), else in a PAID CHALLENGE notice over the lobby (the page closed while the server answered).</summary>
        [Test]
        public void AFeeTheServerRefusedIsSaidOnThePageOrOverTheLobbyOnceThePageClosed()
        {
            var view = Make();
            CoinsServer();
            GDict pc = PaidRoom("444444", 20);
            server.NextJoin = new ServerReply { Ok = false, Err = "busy" };
            server.Defer = true;
            view.OpenFriends("rooms");
            RoomsScreen s = Shown(view);
            s.Flow.JoinPaid(pc);
            view.Dialogs.Modal.Q<UiButton>("ConfirmOk").EmitPressed();
            server.Pending[0](null);
            Assert.That(Shown(view), Is.SameAs(s));
            Assert.That(s.NoteText, Is.EqualTo(ServerApi.ErrText("busy")), "the page open: its status line");
            Assert.That(s.PopupOpen, Is.False);

            s.Flow.JoinPaid(pc);
            view.Dialogs.Modal.Q<UiButton>("ConfirmOk").EmitPressed();
            Assert.That(s.NoteText, Is.EqualTo(RoomTexts.PAYING));
            view.GoBack();                          // the list's X while the server answers
            Assert.That(view.Dialogs.Modal, Is.Null);
            server.Pending[1](null);
            Assert.That(view.Dialogs.Modal, Is.Not.Null, "a notice over the lobby");
            Assert.That(view.Dialogs.Modal.Q<Label>("Title").text, Is.EqualTo("PAID CHALLENGE"));
            Assert.That(view.Dialogs.Modal.Q<Label>("NoticeText").text, Is.EqualTo(ServerApi.ErrText("busy")));
            Assert.That(link.Calls, Has.None.StartsWith("join:"), "no room joined");
        }

        /// <summary>lobby_friends.gd _paid_error and room_details.gd: the server's no to an entry fee that comes while a popup is over the
        /// page (ROOM PASSWORD of another room tapped meanwhile) is a PAID CHALLENGE notice (a line on the status line would go
        /// with the popup, never read); under VIEW DETAILS, a sheet of the page, it is that line, which stays after it.</summary>
        [Test]
        public void AFeeRefusedUnderAPopupIsANoticeAndUnderViewDetailsItsLineStays()
        {
            var view = Make();
            CoinsServer();
            string why = ServerApi.ErrText("busy");
            server.NextJoin = new ServerReply { Ok = false, Err = "busy" };
            server.Defer = true;
            link.Listed.Add(Room("111111"));
            GDict pc = PaidRoom("444444", 20);
            view.OpenFriends("rooms");
            RoomsScreen s = Shown(view);
            void Pay()
            {
                s.Flow.JoinPaid(pc);
                view.Dialogs.Modal.Q<UiButton>("ConfirmOk").EmitPressed();
                Assert.That(s.NoteText, Is.EqualTo(RoomTexts.PAYING));
            }
            Pay();
            s.AskPin("222222", "LOCKED", false, new GDict(), new GDict());
            Assert.That(s.Asking, Is.True);
            server.Pending[0](null);
            Assert.That(s.Q("Notice")?.Q<Label>("NoticeText").text, Is.EqualTo(why));
            s.Q("Notice").Q<UiButton>("NoticeOk").EmitPressed();
            Assert.That(s.Asking, Is.False);

            Pay();
            s.Q<UiButton>("PublicRoomOpen_111111").EmitPressed();
            Assert.That(s.PopupOpen && !s.Asking, Is.True, "VIEW DETAILS");
            server.Pending[1](null);
            Assert.That(s.Q("Notice"), Is.Null);
            Assert.That(s.NoteText, Is.EqualTo(why), "under the sheet");
            s.Q<UiButton>("DetailsClose").EmitPressed();
            Assert.That(s.NoteText, Is.EqualTo(why), "and once it closed");
        }

        /// <summary>[sp-coins] The paid rooms across apps (not in Godot): a paid room of the other version of the game refused by the
        /// server (409 "other_app") is a PAID CHALLENGE popup over the open page, with its words and one OK that leaves the page as
        /// it was; its status line says it too. No room is joined.</summary>
        [Test]
        public void APaidRoomOfTheOtherAppIsSaidInAPopupOverThePage()
        {
            var view = Make();
            CoinsServer();
            GDict pc = PaidRoom("444444", 20);
            server.NextJoin = new ServerReply { Ok = false, Err = ServerApi.OTHER_APP, Code = 409 };
            view.OpenFriends("rooms");
            RoomsScreen s = Shown(view);
            s.Flow.JoinPaid(pc);
            view.Dialogs.Modal.Q<UiButton>("ConfirmOk").EmitPressed();
            Assert.That(Shown(view), Is.SameAs(s), "the page that asked stays");
            Assert.That(s.NoteText, Is.EqualTo(ServerApi.OTHER_APP_TEXT), "its status line");
            Assert.That(s.parent, Is.SameAs(view.Dialogs.Modal), "(the page back in the fee question's place)");
            Assert.That(s.PopupOpen, Is.True, "a popup over the page");
            VisualElement n = s.Q("Notice");
            Assert.That(n, Is.Not.Null);
            Assert.That(n.Q<Label>("Title").text, Is.EqualTo("PAID CHALLENGE"));
            Assert.That(n.Q<Label>("NoticeText").text, Is.EqualTo(ServerApi.OTHER_APP_TEXT));
            n.Q<UiButton>("NoticeOk").EmitPressed();
            Assert.That(s.PopupOpen, Is.False, "OK closes it");
            Assert.That(Shown(view), Is.SameAs(s));
            Assert.That(link.Calls, Has.None.StartsWith("join:"), "no room joined");
        }
    }

    /// <summary>
    /// Review R4: the lobby's room tab is not drawn over the social lane's PROFILE (lobby.gd _follow_room asks
    /// profile_ui.layer == null, as lobby_coins.gd lobby_bare does): PROFILE is a layer of its own on the lobby
    /// (SocialProfile.Open), not one of the lobby's pages (Dialogs.Modal).
    /// </summary>
    public sealed class RoomTabUnderProfileTests
    {
        SocialTestKit kit;
        Lobby view;
        SocialLobby social;

        [SetUp]
        public void Fresh()
        {
            kit = new SocialTestKit();
            LobbyHooks.ResetForTests();
            RoomsHooks.ResetForTests();
            RoomsHost.ResetForTests();
            GameScenes.SceneIn = null;
            GameScenes.PendingNotice = null;
            GameMarks.ResetForTests();
            Loading.TopicForTest = "rounds";
            foreach (var pair in GameState.FIXED_SETTINGS)
                kit.Game.Settings[pair.Key] = pair.Value;
            Services.Register<ISceneFlow>(new FakeSceneFlow());
            Services.Register<AutoGraphics>(new AutoGraphics(kit.Game, null, () => 1) { Autotest = "unit" });
            RoomsHooks.Link = new FakeRoomsLink { RoomCode = "123456", InRoomNow = true };
            view = new Lobby();
            view.Ready(new Vector2(1280f, 720f));
            LobbyHooks.OpenProfile = SocialOnLobby.OpenProfile;
            kit.Env.Env.ShowLobby = null;       // (the lobby's own: LobbyEnv fills each hook left null)
            social = SocialOnLobby.Build(view, kit.Game, kit.Link, kit.Env.Env);
        }

        [TearDown]
        public void Drop()
        {
            SocialOnLobby.Leave(social);
            social = null;
            RoomsHost.ResetForTests();
            RoomsHooks.ResetForTests();
            LobbyHooks.ResetForTests();
            GameMarks.ResetForTests();
            Loading.TopicForTest = "";
            kit.Dispose();
        }

        [Test]
        public void TheRoomTabIsNotDrawnOverProfile()
        {
            view.Process(1.0 / 60.0);
            Assert.That(UiLayout.IsVisible(view.RoomTab), Is.True, "in a room over the bare lobby: IN ROOM");
            view.OpenProfile();
            Assert.That(social.Profile.Layer, Is.Not.Null, "PROFILE: the social lane's layer");
            Assert.That(view.Dialogs.Modal, Is.Null, "(not a page of the lobby's own)");
            Assert.That(view.ProfileOpen(), Is.True);
            Assert.That(view.Bare(), Is.False, "lobby_bare: PROFILE is over the lobby");
            view.Process(1.0 / 60.0);
            Assert.That(UiLayout.IsVisible(view.RoomTab), Is.False, "_follow_room: no room tab over PROFILE");
            social.Profile.Close();
            Assert.That(view.ProfileOpen(), Is.False);
            Assert.That(view.Bare(), Is.True);
            view.Process(1.0 / 60.0);
            Assert.That(UiLayout.IsVisible(view.RoomTab), Is.True, "PROFILE closed: the tab again");
        }
    }
}
