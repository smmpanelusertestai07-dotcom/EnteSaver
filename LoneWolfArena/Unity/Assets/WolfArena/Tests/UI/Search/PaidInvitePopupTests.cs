// matchmake lane, tests only: Assets/WolfArena/Tests/UI/Search/PaidInvitePopupTests.cs (EditMode, WolfArena.UI.Tests).
// UI/Screens/Search/PaidInvitePopup.cs (lobby_coins.gd show_invite and process(lf)'s invites) on a fake lobby: the popup
// as tests/shots_server.gd's paid invite sees it (PaidInvite; InviteJoin, InviteLater and InviteMute each at least 56 px
// high; InvitePool "UP TO 80 DIAMONDS" for an entry of 20 in a DUO room), its words against the Godot game's, MUTE (PAID
// CHALLENGE INVITES off, said in a toast), LATER and JOIN; process(lf)'s order (none over a covered lobby, while busy,
// while paid rooms are closed; none at all once muted). Nothing here talks to a network: the invites are put in the
// ServerApi as GET /v1/lobby would.
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    public class PaidInvitePopupTests
    {
        static readonly string HOST = new string('c', 32);
        FakeLobby lobby;
        FakeAudio audio;
        GameState game;
        UiFonts fonts;
        Cloud cloud;
        ServerApi api;

        [SetUp]
        public void SetUp()
        {
            Services.Reset();
            fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            audio = new FakeAudio();
            Services.Register<IAudio>(audio);
            game = SearchGame.Make();
            game.LoadAll();             // (a running game's settings: MUTE saves them, as lobby_coins.gd's Game.save_settings)
            Services.Register(game);
            lobby = new FakeLobby();
            cloud = new Cloud(null, null, null, null, null, null) { MyId = new string('a', 32) };
            api = new ServerApi(null, new FakeClock(), new FakeFiles(), game, new FakeLog()) { Cloud = cloud };
            Services.Register(api);
        }

        [TearDown]
        public void TearDown()
        {
            Services.Reset();
            fonts.Dispose();
        }

        /// shots_server.gd's invite: NIGHTFOX's FRIDAY BRAWL, DUO, an entry of 20.
        static GDict Card()
        {
            var c = new GDict();
            c["tid"] = "t2";
            c["host"] = HOST;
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

        Label Label(string name) => lobby.Root.Q<Label>(name);

        string WalletText(string name) => lobby.Root.Q(name)?.Q<Label>("Text")?.text;

        UiButton Button(string name) => lobby.Root.Q<UiButton>(name);

        [Test]
        public void TheInviteSaysWhoTheRoomItsSizeTheEntryAndThePool()
        {
            PaidInvitePopup.Show(lobby.Dialogs, Card(), lobby.JoinInvite, lobby.Toast);
            Assert.That(lobby.Root.Q("PaidInvite"), Is.Not.Null, "shots_server: PaidInvite");
            Assert.That(lobby.Texts(), Does.Contain(PaidInvitePopup.TITLE));
            Assert.That(Label("InviteHost").text, Is.EqualTo("NIGHTFOX invites every player online to a paid custom room"));
            Assert.That(Label("InviteRoom").text, Is.EqualTo("FRIDAY BRAWL"));
            Assert.That(Label("InviteSize").text, Is.EqualTo("DUO (2 VS 2)"));
            Assert.That(WalletText("InviteEntry"), Is.EqualTo("20 COINS"));
            Assert.That(WalletText("InvitePool"), Is.EqualTo("UP TO 80 DIAMONDS"), "shots_server: every place's fee at most");
            foreach (string b in new[] { "InviteJoin", "InviteLater", "InviteMute" })
                Assert.That(Button(b).CustomMinimumSize.y, Is.GreaterThanOrEqualTo(56f), "shots_server: " + b + " a finger high");
            Assert.That(audio.Played, Does.Contain(("ui_select", 0.0)));
        }

        [Test]
        public void ACardWithoutNamesSaysAPlayerAndCustomRoom()
        {
            GDict card = Card();
            card.Erase("host_name");
            card.Erase("name");
            card["size"] = 4L;
            PaidInvitePopup.Show(lobby.Dialogs, card, lobby.JoinInvite, lobby.Toast);
            Assert.That(Label("InviteHost").text, Is.EqualTo("A PLAYER invites every player online to a paid custom room"));
            Assert.That(Label("InviteRoom").text, Is.EqualTo("CUSTOM ROOM"));
            Assert.That(Label("InviteSize").text, Is.EqualTo("SQUAD (4 VS 4)"));
            Assert.That(WalletText("InvitePool"), Is.EqualTo("UP TO 160 DIAMONDS"));
        }

        [Test]
        public void MuteTurnsTheInvitesOffAndSaysWhereTheyComeBack()
        {
            PaidInvitePopup.Show(lobby.Dialogs, Card(), lobby.JoinInvite, lobby.Toast);
            Button("InviteMute").EmitPressed();
            Assert.That(game.Settings.Get("paid_invites"), Is.EqualTo(false));
            Assert.That(lobby.Dialogs.Modal, Is.Null);
            Assert.That(lobby.Toasts, Is.EqualTo(new[] { "PAID CHALLENGE INVITES OFF | SETTINGS, ONLINE TURNS THEM ON" }));
            Assert.That(lobby.Joins, Is.Empty);
        }

        [Test]
        public void LaterClosesAndJoinJoinsTheRoom()
        {
            PaidInvitePopup.Show(lobby.Dialogs, Card(), lobby.JoinInvite, lobby.Toast);
            Button("InviteLater").EmitPressed();
            Assert.That(lobby.Dialogs.Modal, Is.Null);
            Assert.That(lobby.Joins, Is.Empty);
            GDict card = Card();
            PaidInvitePopup.Show(lobby.Dialogs, card, lobby.JoinInvite, lobby.Toast);
            Button("InviteJoin").EmitPressed();
            Assert.That(lobby.Dialogs.Modal, Is.Null, "closed first");
            Assert.That(lobby.Joins, Is.EqualTo(new[] { card }), "LobbyFriends.join_invite");
        }

        [Test]
        public void ProcessShowsTheNextInviteOnlyOverAFreeBareLobby()
        {
            Assert.That(PaidInvitePopup.Process(lobby, api, false), Is.False, "no invite");
            api.TakeInvites(new List<object> { Card() });
            Assert.That(api.Invites.Count, Is.EqualTo(1));
            lobby.Covered = true;
            Assert.That(PaidInvitePopup.Process(lobby, api, false), Is.False, "the lobby is not bare");
            lobby.Covered = false;
            Assert.That(PaidInvitePopup.Process(lobby, api, true), Is.False, "busy (a room, a group, a search, a match)");
            Assert.That(api.Invites.Count, Is.EqualTo(1), "kept for later");
            Assert.That(PaidInvitePopup.Process(lobby, api, false), Is.True);
            Assert.That(lobby.Root.Q("PaidInvite"), Is.Not.Null);
            Assert.That(api.Invites.Count, Is.EqualTo(0), "one at a time: taken off the list");
            api.TakeInvites(new List<object> { Card() });
            Assert.That(PaidInvitePopup.Process(lobby, api, false), Is.False, "an invite shown never comes back");
        }

        [Test]
        public void ProcessWaitsWhilePaidRoomsAreClosedAndShowsNoneWhenMuted()
        {
            api.TakeInvites(new List<object> { Card() });
            GDict closed = api.Cfg.Duplicate(true);
            ((GDict)closed["features"])["paid"] = false;
            api.SetCfg(closed);
            Assert.That(PaidInvitePopup.Process(lobby, api, false), Is.False, "paid rooms switched off (ClosedWhy \"paid\")");
            Assert.That(api.Invites.Count, Is.EqualTo(1), "kept for when they open");
            GDict open = api.Cfg.Duplicate(true);
            ((GDict)open["features"])["paid"] = true;
            api.SetCfg(open);
            game.Settings["paid_invites"] = false;
            Assert.That(PaidInvitePopup.Process(lobby, api, false), Is.False, "MUTE: none shows");
            Assert.That(api.Invites.Count, Is.EqualTo(0), "a muted invite never shows: dropped");
            Assert.That(lobby.Root.Q("PaidInvite"), Is.Null);
        }
    }
}
