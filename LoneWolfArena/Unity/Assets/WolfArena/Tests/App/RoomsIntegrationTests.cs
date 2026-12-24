// unity/sp-coins, tests only: Assets/WolfArena/Tests/App/RoomsIntegrationTests.cs (PlayMode, WolfArena.App.Tests).
// F12 through the app's own hooks (App/RoomsIntegration.cs Install, as the game installs them before its first scene):
// a PAID CHALLENGE INVITE over the lobby (lobby_coins.gd process's invites and show_invite: PaidInvitePopup over the
// lobby as the search side asks it, SearchLobby) and its JOIN, which is lobby_friends.gd join_invite: SearchLobby.JoinPaid
// (RoomsIntegration's JoinPaidInvite), its MakeSides, RoomsHost.JoinInvite, then RoomsFlow.JoinInvite. The lobby's
// CUSTOM ROOM list opens on its PAID CUSTOM tab and the card's ENTRY FEE is asked (the coins lane's question,
// CoinsPopups.ConfirmFee, in the list's place); the phone's back gives the PAID list again with nothing paid or joined.
// With the server's paid switch off (W03: hidden, not greyed) no invite shows, and the JOIN of one shown before the
// switch turned opens the free list instead. F04 the same way: COINS' DIAMONDS side over the lobby (lobby_coins.gd
// _win_hint) shows PAID CUSTOM while the paid rooms do, and it opens the lobby's PAID CUSTOM list in the COINS page's place
// (CoinsPage.OpenPaidCustom, RoomsIntegration's). The game's server is a ServerApi with no transport and the relay's rooms
// side a Cloud made here (with the social classes' links over it, as NetHost.CloudService installs them), whose key
// lookup never ends: no socket is opened, no call is sent, nothing leaves the machine.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game.World;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.Server;
using WolfArena.UI;

namespace WolfArena.App.Tests
{
    public class RoomsIntegrationTests
    {
        UiFonts fonts;
        StillClock clock;
        TestLines log;
        NetarenaHooksTests.MemoryStore files;
        GameState game;
        ServerApi api;
        Cloud cloud;
        IRoomsLink link;
        bool installed;
        IRoomsLink linkWas;
        IRoomsServer serverWas;
        Func<string> ticketWas;
        NetRooms.ILink roomsLinkWas;
        LobbyHooksKept lobbyHooksWere;

        [SetUp]
        public void TheAppsRoomHooksOverAServerWithNoTransport()
        {
            installed = SearchLobby.JoinPaid != null;           // (RoomsIntegration's, installed before the first scene)
            linkWas = RoomsHooks.Link;
            serverWas = RoomsHooks.Server;
            ticketWas = RoomsHooks.TicketStart;
            roomsLinkWas = NetRooms.Link;
            lobbyHooksWere = new LobbyHooksKept();
            RoomsIntegration.ResetForTests();
            LobbyHooks.ResetForTests();         // (only the rooms' hooks: no other integration's runs in the lobby made here)
            RoomsHooks.Link = null;
            RoomsHooks.Server = null;
            CoinsPopups.ForgetPaidSwitch();
            GameScenes.SceneIn = null;
            GameScenes.PendingNotice = null;
            GameMarks.ResetForTests();
            Loading.TopicForTest = "rounds";
            Services.Reset();
            fonts = new UiFonts();
            clock = new StillClock { TicksUs = 50_000_000 };
            log = new TestLines();
            files = new NetarenaHooksTests.MemoryStore();
            game = new GameState(files, clock, null, log);
            game.LoadAll();
            foreach (var pair in GameState.DEFAULT_SETTINGS)
                game.Settings[pair.Key] = pair.Value;
            foreach (var pair in GameState.FIXED_SETTINGS)
                game.Settings[pair.Key] = pair.Value;
            game.Profile["name"] = "NEO WOLF 7";
            game.Profile["name_set"] = true;
            Services.Register<IUiFonts>(fonts);
            Services.Register<IClock>(clock);
            Services.Register<ILog>(log);
            Services.Register<IFileStore>(files);
            Services.Register<GameState>(game);
            Services.Register<ISceneFlow>(new NetarenaHooksTests.ArenaFlow());
            Services.Register<AutoGraphics>(new AutoGraphics(game, null, () => 1) { Autotest = "unit" });
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
            api = new ServerApi(null, clock, files, game, log);     // (no transport: a call is answered "net")
            api.SetCfg(ServerApi.DefaultCfg());                     // (its settings came: every money part is on)
            Services.Register(api);
            // the relay's rooms side as social's SocialRooms.Link sets it (RoomsIntegration's MakeSides keeps one set
            // before): a Cloud that is online and whose key lookup never ends, so it opens no socket
            cloud = new Cloud(null, clock, null, null, null, null) { MyId = "a", Status = "online", Restore = new LookupRunning() };
            api.Cloud = cloud;
            NetRooms.Link = new SocialLinks(game, () => cloud);  // (the social classes' Game and Cloud: NetHost.CloudService)
            link = SocialRooms.Link(cloud, api);
            RoomsHooks.Link = link;
            RoomsIntegration.Install();
        }

        [TearDown]
        public void TheHooksAsTheRunHadThem()
        {
            RoomsIntegration.ResetForTests();
            LobbyHooks.ResetForTests();
            CoinsPopups.ForgetPaidSwitch();
            RoomsHooks.Link = linkWas;
            RoomsHooks.Server = serverWas;
            RoomsHooks.TicketStart = ticketWas;
            NetRooms.Link = roomsLinkWas;
            if (installed)
                RoomsIntegration.Install();     // (the app's hooks as the run had them)
            lobbyHooksWere?.SetBack();
            lobbyHooksWere = null;
            GameScenes.SceneIn = null;
            GameScenes.PendingNotice = null;
            GameMarks.ResetForTests();
            Loading.TopicForTest = "";
            Services.Reset();
            fonts?.Dispose();
            fonts = null;
        }

        static Lobby NewLobby()
        {
            var l = new Lobby();
            l.Ready(new Vector2(1280f, 720f));
            return l;
        }

        /// tests/shots_server.gd's paid invite (as the UI tests' PaidInvitePopupTests.Card): NIGHTFOX's FRIDAY BRAWL, DUO,
        /// an entry of 20, two of its four places paid.
        static GDict PaidInvite()
        {
            var c = new GDict();
            c["tid"] = "t2";
            c["host"] = new string('c', 32);
            c["host_name"] = "nightfox";
            c["name"] = "Friday Brawl";
            c["code"] = "424242";
            c["fee"] = 20L;
            c["size"] = 2L;
            c["paid"] = 2L;
            c["total"] = 4L;
            c["pw"] = false;
            c["invited"] = 0L;
            return c;
        }

        /// The room card of the paid room's host on the relay's list, as NetRooms keeps one it heard.
        void HearTheHostOf(GDict paid)
        {
            var e = new GDict();
            foreach (string k in new[] { "name", "code", "size", "total", "pw" })
                e[k] = paid[k];
            e["id"] = paid["host"];
            e["host"] = paid["host_name"];
            e["filled"] = paid["paid"];
            e["rules"] = "";
            e["sv"] = NetRooms.SIGNS;
            e["ts"] = 1L;
            e["seen"] = clock.TicksMs;
            NetRooms.Hub().Cards[GV.Str(paid["host"])] = e;
        }

        static string Caption(UiButton b) => UiKit.Child(b, "Caption") is Label cap ? cap.text : b.text;

        static string LineText(VisualElement line) => ((Label)UiKit.Child(line, "Text")).text;

        static RoomsScreen ListShown(Lobby view)
        {
            VisualElement m = view.Dialogs.Modal;
            Assert.That(m, Is.Not.Null, "a page over the lobby");
            var s = m.Q<RoomsScreen>("RoomsScreen");
            Assert.That(s, Is.Not.Null, "the room screens");
            return s;
        }

        [Test]
        public void APaidInvitesJoinOpensThePaidCustomListAndAsksItsEntryFee()
        {
            Assert.That(SearchLobby.JoinPaid, Is.Not.Null, "Install: an invite's JOIN goes to the room screens");
            Assert.That(CoinsPage.PaidCustomShown, Is.Not.Null, "Install: the paid rooms' switch (W03) is the game's server's");
            Lobby view = NewLobby();
            var side = new SearchLobby(view);
            api.TakeInvites(new List<object> { PaidInvite() });
            Assert.That(side.Bare, Is.True, "the server's paid switch on: the bare lobby takes a paid invite");
            Assert.That(PaidInvitePopup.Process(side, api, false), Is.True, "the invite over the bare lobby");
            VisualElement popup = view.Dialogs.Modal?.Q("PaidInvite");
            Assert.That(popup, Is.Not.Null, "PAID CHALLENGE INVITE");
            Assert.That(RoomsHooks.Server, Is.Null, "(nobody made the room screens' server side yet)");

            popup.Q<UiButton>("InviteJoin").EmitPressed();

            Assert.That(RoomsHooks.Server, Is.InstanceOf<ServerRoomsAdapter>(), "MakeSides: the game's server for the room screens");
            Assert.That(RoomsHooks.Link, Is.SameAs(link), "the relay's side set before is kept");
            RoomsScreen s = RoomsHost.Screen;
            Assert.That(s, Is.Not.Null, "JOIN: the room screens made for this lobby");
            Assert.That(RoomsHost.Owner, Is.SameAs(view));
            Assert.That(s.Page, Is.EqualTo("rooms"), "the CUSTOM ROOM list");
            Assert.That(s.Flow.RoomsPaid, Is.True, "on its PAID CUSTOM tab");
            Assert.That(ListShown(view), Is.SameAs(s), "its host's room card is looked for first: the list has just begun to listen");
            Assert.That(s.NoteText, Is.EqualTo(RoomTexts.LookingAt("424242")));
            HearTheHostOf(PaidInvite());
            s.Tick();
            VisualElement q = view.Dialogs.Modal;
            Assert.That(q, Is.Not.Null, "the card's ENTRY FEE asked first");
            Assert.That(q.Q("PaidInvite"), Is.Null, "the invite closed first");
            Assert.That(q.Q<RoomsScreen>("RoomsScreen"), Is.Null, "the question in the list's place: one popup stack");
            Assert.That(q.Q<Label>("Title").text, Is.EqualTo(CoinsTexts.FEE_TITLE));
            Assert.That(LineText(q.Q("FeeHead")), Is.EqualTo(CoinsTexts.FeeHead(20)), "ENTRY FEE 20 COINS");
            Assert.That(LineText(q.Q("FeePool")), Is.EqualTo(CoinsTexts.FeePool(20, 2)), "PRIZE POOL UP TO 80 DIAMONDS");
            Assert.That(q.Q<Label>("FeeText").text, Does.StartWith(CoinsTexts.FEE_RULES));
            Assert.That(q.Q<Label>("FeeLine").text, Does.StartWith("FRIDAY BRAWL"), "the invite's room");
            Assert.That(Caption(q.Q<UiButton>("ConfirmOk")), Is.EqualTo(CoinsTexts.JoinFor(20)));
            Assert.That(view.Query("Modal").ToList().Count, Is.EqualTo(1));

            view.GoBack();
            Assert.That(ListShown(view), Is.SameAs(s), "the phone's back: the list again");
            Assert.That(s.Page, Is.EqualTo("rooms"));
            Assert.That(s.Flow.RoomsPaid, Is.True, "still its PAID CUSTOM tab");
            Assert.That(s.Q<UiButton>("RoomsKind_paid"), Is.Not.Null, "PAID CUSTOM shows");
            Assert.That(s.Q<UiButton>("RoomsCreate").text, Is.EqualTo("CREATE PAID"));
            Assert.That(cloud.JoinState, Is.EqualTo(""), "no room joined");
            Assert.That(api.Paid.IsEmpty(), Is.True, "no fee paid");
        }

        [Test]
        public void WithTheServersPaidSwitchOffNoInviteShowsAndAnOldOnesJoinOpensTheFreeList()
        {
            GDict c = api.Cfg.Duplicate(true);
            ((GDict)c["features"])["paid"] = false;
            api.SetCfg(c);
            Lobby view = NewLobby();
            var side = new SearchLobby(view);
            api.TakeInvites(new List<object> { PaidInvite() });
            Assert.That(view.Bare(), Is.True, "nothing open over the lobby");
            Assert.That(side.Bare, Is.False, "the paid rooms hidden (W03): never bare for a paid invite");
            Assert.That(PaidInvitePopup.Process(side, api, false), Is.False);
            Assert.That(view.Dialogs.Modal, Is.Null, "no PAID CHALLENGE INVITE");
            Assert.That(api.Invites.Count, Is.EqualTo(1), "kept for when they show");

            // an invite shown before the switch turned: its JOIN opens the free list, no fee asked
            PaidInvitePopup.Show(view.Dialogs, PaidInvite(), side.JoinInvite, side.Toast);
            view.Dialogs.Modal.Q<UiButton>("InviteJoin").EmitPressed();
            RoomsScreen s = ListShown(view);
            Assert.That(s, Is.SameAs(RoomsHost.Screen));
            Assert.That(s.Page, Is.EqualTo("rooms"));
            Assert.That(s.Flow.RoomsPaid, Is.False, "the free list");
            Assert.That(s.Q<UiButton>("RoomsKind_paid"), Is.Null, "no PAID CUSTOM tab");
            Assert.That(view.Dialogs.Modal.Q("FeeHead"), Is.Null, "no ENTRY FEE question");
            Assert.That(api.Paid.IsEmpty(), Is.True);
        }

        /// F04: COINS opened on its DIAMONDS side in the lobby's popup stack (as the app's IntegrationHooks opens it: one
        /// LobbyDialogs) shows WIN DIAMONDS IN PAID CUSTOM ROOMS while the server's paid switch is on; its PAID CUSTOM opens the
        /// CUSTOM ROOM list of the lobby in view on its PAID CUSTOM tab, in the COINS page's place.
        [Test]
        public void TheDiamondsSidesPaidCustomOpensThePaidListOfTheLobbyInView()
        {
            Assert.That(CoinsPage.OpenPaidCustom, Is.Not.Null, "Install: PAID CUSTOM goes to the room screens");
            Lobby view = NewLobby();            // (its Ready: the lobby in view, RoomsIntegration's BackInLobby)
            CoinsPage.Open(view.Dialogs, "win");
            Assert.That(CoinsPage.PageFocus, Is.EqualTo("win"));
            VisualElement hint = view.Q("CoinsWinHint");
            Assert.That(hint, Is.Not.Null, "the DIAMONDS side's hint");
            Assert.That(UiLayout.IsVisible(hint), Is.True, "the server's paid switch on: the hint shows");
            Assert.That(((Label)hint.Q("CoinsWinHintText")).text, Is.EqualTo(CoinsTexts.WIN_HINT));
            Assert.That(RoomsHooks.Server, Is.Null, "(nobody made the room screens' server side yet)");

            hint.Q<UiButton>("CoinsPaidGo").EmitPressed();

            Assert.That(RoomsHooks.Server, Is.InstanceOf<ServerRoomsAdapter>(), "MakeSides: the game's server for the room screens");
            RoomsScreen s = ListShown(view);
            Assert.That(s, Is.SameAs(RoomsHost.Screen));
            Assert.That(RoomsHost.Owner, Is.SameAs(view));
            Assert.That(s.Page, Is.EqualTo("rooms"), "the CUSTOM ROOM list");
            Assert.That(s.Flow.RoomsPaid, Is.True, "on its PAID CUSTOM tab");
            Assert.That(s.Q<UiButton>("RoomsKind_paid"), Is.Not.Null);
            Assert.That(s.Q<UiButton>("RoomsCreate").text, Is.EqualTo("CREATE PAID"));
            Assert.That(view.Q("CoinsPage"), Is.Null, "in the COINS page's place: one popup stack");
            Assert.That(view.Query("Modal").ToList().Count, Is.EqualTo(1));
        }

        /// F04 with the server's paid switch off (W03: hidden, not greyed): the DIAMONDS side has no PAID CUSTOM hint.
        [Test]
        public void WithTheServersPaidSwitchOffTheDiamondsSideHasNoPaidCustom()
        {
            GDict c = api.Cfg.Duplicate(true);
            ((GDict)c["features"])["paid"] = false;
            api.SetCfg(c);
            Lobby view = NewLobby();
            CoinsPage.Open(view.Dialogs, "win");
            Assert.That(CoinsPage.PageFocus, Is.EqualTo("win"));
            VisualElement hint = view.Q("CoinsWinHint");
            Assert.That(hint == null || !UiLayout.IsVisible(hint), Is.True, "hidden, not greyed");
            Assert.That(CoinsPage.WinHintShown(), Is.False);
            Assert.That(RoomsHost.Screen, Is.Null, "no room screens made");
        }

        /// Every lobby hook as the run had it (the other App integrations' too), set back after the test.
        sealed class LobbyHooksKept
        {
            readonly Action<Lobby, string> openCoins = LobbyHooks.OpenCoins, openFriends = LobbyHooks.OpenFriends,
                openRooms = LobbyHooks.OpenRooms, openInbox = LobbyHooks.OpenInbox;
            readonly Action<Lobby> backInLobby = LobbyHooks.BackInLobby, openWardrobe = LobbyHooks.OpenWardrobe,
                openProfile = LobbyHooks.OpenProfile, serverFull = LobbyHooks.ServerFull, wearAura = LobbyHooks.WearAura,
                openLocal = LobbyHooks.OpenLocal;
            readonly Func<Lobby, bool> profileOpen = LobbyHooks.ProfileOpen;
            readonly Action<Lobby> closeProfile = LobbyHooks.CloseProfile;
            readonly Func<string, VisualElement> helpContent = LobbyHooks.HelpContent;
            readonly ILobbyOnline online = LobbyHooks.Online;
            readonly Action<Lobby, bool> bareLobby = LobbyHooks.BareLobby;

            public void SetBack()
            {
                LobbyHooks.OpenCoins = openCoins;
                LobbyHooks.OpenFriends = openFriends;
                LobbyHooks.OpenRooms = openRooms;
                LobbyHooks.OpenInbox = openInbox;
                LobbyHooks.BackInLobby = backInLobby;
                LobbyHooks.OpenWardrobe = openWardrobe;
                LobbyHooks.OpenProfile = openProfile;
                LobbyHooks.ProfileOpen = profileOpen;
                LobbyHooks.CloseProfile = closeProfile;
                LobbyHooks.ServerFull = serverFull;
                LobbyHooks.WearAura = wearAura;
                LobbyHooks.OpenLocal = openLocal;
                LobbyHooks.HelpContent = helpContent;
                LobbyHooks.Online = online;
                LobbyHooks.BareLobby = bareLobby;
            }
        }

        /// A key lookup that never ends (IRestoreLink.Busy): the Cloud makes no key and opens no socket.
        internal sealed class LookupRunning : IRestoreLink
        {
            public bool Enabled() => true;
            public bool Busy() => true;
            public void BeginLookup(ICloudLink c) { }
            public GDict TakeCopy() => null;
            public void Apply(GDict fields, GDict profile, bool look = true) { }
            public void Settled(string id, GDict copy = null) { }
            public void Tick(double delta, ICloudLink c) { }
            public void Stop() { }
            public void Reset() { }
            public void Forget(ICloudLink c, Action<bool> done) { }
            public void SendOwed() { }
            public List<string> GoneIds() => new List<string>();
        }
    }
}
