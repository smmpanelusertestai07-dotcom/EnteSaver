using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game.World;
using WolfArena.Net.Protocol;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// The lobby's social screens on main's Lobby (UI/Screens/Social/SocialOnLobby.cs, the integration's wiring; the
    /// social lane's review, finding 1): FRIENDS and PROFILE open the social lane's pages once the screens are built
    /// (a stand-in page before and after), the popups are the lobby's own (LobbySocialDialogs over LobbyDialogs), the
    /// search tab stays on top, the voice pill shows under the hero, and the screens go with the lobby.
    /// </summary>
    public sealed class SocialOnLobbyTests
    {
        SocialTestKit kit;
        Lobby view;
        SocialLobby social;

        [SetUp]
        public void Fresh()
        {
            kit = new SocialTestKit();
            LobbyHooks.ResetForTests();
            GameScenes.SceneIn = null;
            GameScenes.PendingNotice = null;
            GameMarks.ResetForTests();
            Loading.TopicForTest = "rounds";
            foreach (var pair in GameState.FIXED_SETTINGS)
                kit.Game.Settings[pair.Key] = pair.Value;
            Services.Register<ISceneFlow>(new FakeSceneFlow());
            Services.Register<AutoGraphics>(new AutoGraphics(kit.Game, null, () => 1) { Autotest = "unit" });
            view = new Lobby();
            view.Ready(new Vector2(1280f, 720f));
            LobbyHooks.OpenFriends = SocialOnLobby.OpenFriends;
            LobbyHooks.OpenProfile = SocialOnLobby.OpenProfile;
        }

        [TearDown]
        public void Drop()
        {
            SocialOnLobby.Leave(social);
            social = null;
            LobbyHooks.ResetForTests();
            GameMarks.ResetForTests();
            Loading.TopicForTest = "";
            kit.Dispose();
        }

        string OpenTitle() => view.Dialogs.Modal?.Q<Label>("PageTitle")?.text;

        bool StubOpen() => view.Dialogs.Modal != null && view.Dialogs.Modal.Q<Label>("StubNote") != null;

        [Test]
        public void FriendsAndProfile_AreTheSocialScreens_WhileTheyAreUp()
        {
            view.OpenFriends("online");
            Assert.That(StubOpen(), Is.True, "no social screens yet: FRIENDS is the stand-in page");
            view.Dialogs.CloseModal();
            view.OpenProfile();
            Assert.That(StubOpen(), Is.True, "... and PROFILE");
            view.Dialogs.CloseModal();

            kit.Env.Env.ShowLobby = null;       // (the lobby's own, as the app's env leaves it: LobbyEnv fills each hook left null)
            social = SocialOnLobby.Build(view, kit.Game, kit.Link, kit.Env.Env);
            Assert.That(SocialHooks.Current, Is.SameAs(social));
            Assert.That(view.IndexOf(view.SearchLayer), Is.EqualTo(view.childCount - 1), "the search tab stays on top");
            Assert.That(social.Dialogs.Root, Is.SameAs(view), "the lobby's own layers");

            view.OpenFriends("online");
            Assert.That(StubOpen(), Is.False, "FRIENDS is the social lane's page");
            Assert.That(OpenTitle(), Is.EqualTo("FRIENDS"));
            Assert.That(social.Friends.Kind, Is.EqualTo("online"));
            Assert.That(social.Dialogs.Modal, Is.SameAs(view.Dialogs.Modal), "in the lobby's popup stack");
            view.Dialogs.CloseModal();

            view.OpenProfile();
            Assert.That(social.Profile.Layer, Is.Not.Null, "PROFILE is the social lane's");
            Assert.That(UiLayout.IsVisible(view.MainUi), Is.False, "the lobby's controls hide under PROFILE");
            social.Profile.Close();
            Assert.That(UiLayout.IsVisible(view.MainUi), Is.True);

            social.Process(0.016);
            Assert.That(social.Voice, Is.Not.Null);
            Assert.That(UiLayout.IsVisible(social.Voice), Is.False, "alone: nobody to talk to, no voice pill");

            SocialOnLobby.Leave(social);
            Assert.That(SocialHooks.Current, Is.Null, "the screens go with the lobby");
            social = null;
            view.OpenFriends("online");
            Assert.That(StubOpen(), Is.True, "the stand-in page again");
        }

        [Test]
        public void AndroidBackOverProfile_ClosesIt_AndThenAsksBeforeQuitting()
        {
            // lobby.gd _notification: "elif profile_ui.layer: profile_ui.close()" (the audit's F19: back over PROFILE asked
            // to quit), through the hooks App's SocialIntegration sets (LobbyHooks.ProfileOpen / CloseProfile)
            LobbyHooks.ProfileOpen = SocialOnLobby.ProfileOpen;
            LobbyHooks.CloseProfile = SocialOnLobby.CloseProfile;
            Assert.That(SocialOnLobby.ProfileOpen(view), Is.False, "no social screens: no PROFILE layer");
            kit.Env.Env.ShowLobby = null;
            social = SocialOnLobby.Build(view, kit.Game, kit.Link, kit.Env.Env);
            int quits = 0;
            view.QuitGame = () => quits++;
            view.OpenProfile();
            Assert.That(social.Profile.Layer, Is.Not.Null);
            Assert.That(SocialOnLobby.ProfileOpen(view), Is.True);
            Assert.That(SocialOnLobby.ProfileOpen(new Lobby()), Is.False, "another lobby has no PROFILE open");
            view.GoBack();
            Assert.That(social.Profile.Layer, Is.Null, "back closes PROFILE");
            Assert.That(UiLayout.IsVisible(view.MainUi), Is.True, "the lobby's controls come back");
            Assert.That(view.Dialogs.Modal, Is.Null, "nothing asked");
            view.GoBack();
            Assert.That(view.Dialogs.Modal?.name, Is.EqualTo("QuitDialog"), "then back asks before quitting");
            Assert.That(quits, Is.EqualTo(0));
            view.Dialogs.Modal.Q<UiButton>("QuitCancel").EmitPressed();
            SocialOnLobby.CloseProfile(view);       // (nothing open: nothing happens)
            Assert.That(view.Dialogs.Modal, Is.Null);
        }

        [Test]
        public void AMatchFoundClosesProfile_AndTheHeroIsNotTurnedUnderIt()
        {
            // lobby.gd close_layers: "if profile_ui.layer: profile_ui.close()"; _modal_open: "or profile_ui.layer != null"
            LobbyHooks.ProfileOpen = SocialOnLobby.ProfileOpen;
            LobbyHooks.CloseProfile = SocialOnLobby.CloseProfile;
            kit.Env.Env.ShowLobby = null;
            social = SocialOnLobby.Build(view, kit.Game, kit.Link, kit.Env.Env);
            Assert.That(view.ModalOpen(), Is.False);
            view.OpenProfile();
            Assert.That(view.ModalOpen(), Is.True, "a drag over PROFILE turns nobody");
            view.CloseLayers();
            Assert.That(social.Profile.Layer, Is.Null, "the match loads in its place");
            Assert.That(UiLayout.IsVisible(view.MainUi), Is.True);
            Assert.That(view.ModalOpen(), Is.False);

            // an online match found while PROFILE is open (LoadMatch: every window closed first)
            view.OpenProfile();
            view.LoadMatch(true);
            Assert.That(social.Profile.Layer, Is.Null, "no PROFILE under the match card");
            Assert.That(view.Match, Is.Not.Null);
        }

        [Test]
        public void AndroidBackOverSettings_ClosesIt_WhileANoticeAndAnAskStandOverIt()
        {
            // lobby_net.gd toast and ask_toast put their notices on the lobby's NoticeLayer (a CanvasLayer, layer 20) and
            // AskLayer (layer 21); settings_panel.gd covered() counts only a later sibling that is a Control, so back over
            // SETTINGS still closes the panel while a chat line, a friend request, a GROUP CODE ask or +N COINS ADDED shows
            // (and after it went: the full-screen layers stay). Before, the layers covered the panel and back asked to quit
            // (the audit's F19).
            kit.Env.Env.ShowLobby = null;
            social = SocialOnLobby.Build(view, kit.Game, kit.Link, kit.Env.Env);
            int quits = 0;
            view.QuitGame = () => quits++;
            view.SettingsButton.EmitPressed();
            var sp = view.FindSettings();
            Assert.That(sp, Is.Not.Null, "SETTINGS is open");
            int taps = 0, accepts = 0, declines = 0;
            social.Toast("ZORA: GG", "CHAT", () => taps++);
            social.Group.AskToast("ZORA WANTS TO JOIN", 30.0, () => accepts++, () => declines++);
            view.Process(1.0 / 60.0);
            social.Process(1.0 / 60.0);
            VisualElement notices = UiKit.Child(view, "NoticeLayer"), asks = UiKit.Child(view, "AskLayer");
            Assert.That(notices, Is.Not.Null, "the notice's layer");
            Assert.That(asks, Is.Not.Null, "the ask's layer");
            Assert.That(view.IndexOf(notices), Is.GreaterThan(view.IndexOf(sp)), "the notice is over the panel");
            Assert.That(view.IndexOf(asks), Is.GreaterThan(view.IndexOf(sp)), "and the ask");
            Assert.That(UiLayout.IsCanvasLayer(notices) && UiLayout.IsCanvasLayer(asks), Is.True, "both stand for Godot's CanvasLayers");
            Assert.That(sp.Covered(), Is.False, "neither covers the panel");
            view.GoBack();
            Assert.That(view.FindSettings(), Is.Null, "back closes SETTINGS");
            Assert.That(view.Dialogs.Modal, Is.Null, "and asks nothing");
            Assert.That(quits + taps + accepts + declines, Is.EqualTo(0), "the notice and the ask are left as they are");
            Assert.That(view.Q<UiButton>("LobbyToast"), Is.Not.Null);
            Assert.That(view.Q("AskToast"), Is.Not.Null);

            // the notice and the ask gone, their full-screen layers stay on the lobby: SETTINGS opened again (under them
            // or over them) is still closed by back
            social.ToastSlot.Drop();
            view.Q<UiButton>("AskDecline").EmitPressed();
            Assert.That(declines, Is.EqualTo(1));
            view.SettingsButton.EmitPressed();
            sp = view.FindSettings();
            Assert.That(sp, Is.Not.Null);
            social.Toast("+50 COINS ADDED", "COINS", () => { });     // (BringToFront: the layer over the panel again)
            Assert.That(view.IndexOf(UiKit.Child(view, "NoticeLayer")), Is.GreaterThan(view.IndexOf(sp)));
            view.GoBack();
            Assert.That(view.FindSettings(), Is.Null, "back closes SETTINGS again");
            Assert.That(view.Dialogs.Modal, Is.Null);
            view.GoBack();
            Assert.That(view.Dialogs.Modal?.name, Is.EqualTo("QuitDialog"), "with nothing open, back asks before quitting");
            Assert.That(quits, Is.EqualTo(0));
            view.Dialogs.Modal.Q<UiButton>("QuitCancel").EmitPressed();
        }

        /// <summary>A popup on the lobby with a button over all of it: what a tap beside the notices lands on.</summary>
        void OpenPopup(System.Action tapped)
        {
            view.Dialogs.OpenModal("DUEL");
            var all = new UiButton { name = "PopupUnderTheNotices", focusable = false };
            UiKit.FullRect(all);
            view.Dialogs.Modal.Add(all);
            all.Pressed += tapped;
        }

        /// <summary>
        /// lobby_net.gd puts a notice (a chat line, +N COINS ADDED) on a CanvasLayer 20 and an ask (a player at the door:
        /// ACCEPT and DECLINE, 30 seconds, then it is a no) on a CanvasLayer 21: over the lobby's popups whenever those
        /// open, and a touch goes to what is on top. Before, a popup that opened while one was up covered it: the player
        /// could not answer in time.
        /// </summary>
        [Test]
        public void ANoticeAndAnAskStayOverThePopupThatOpensMeanwhile_AndTakeTheirTaps([Values] bool touch)
        {
            kit.Env.Env.ShowLobby = null;
            social = SocialOnLobby.Build(view, kit.Game, kit.Link, kit.Env.Env);
            using var window = new GodotWindow(kit.Fonts);
            window.Show(view);
            int accepts = 0, declines = 0, opened = 0, under = 0;
            void Frame(double delta)
            {
                view.Process(delta);
                social.Process(delta);
                window.LayOut();
            }

            social.Group.AskToast("ZORA WANTS TO JOIN", 30.0, () => accepts++, () => declines++);
            OpenPopup(() => under++);
            Frame(1.0 / 60.0);
            Press.TapOn(view.Q<UiButton>("AskAccept"), touch);
            Assert.That((accepts, declines, under), Is.EqualTo((1, 0, 0)), "ACCEPT is tapped, not the popup under it");
            Assert.That(view.Dialogs.Modal, Is.Not.Null, "which stays open");
            Frame(1.0 / 60.0);
            Press.Tap(view, new Vector2(640f, 42f), touch);
            Assert.That(under, Is.EqualTo(1), "the ask answered, its place is the popup's again");

            social.Toast("ZORA: GG", "CHAT", () => opened++);
            OpenPopup(() => under++);
            Frame(0.3);                                 // (it has slid down)
            Press.Tap(view, new Vector2(640f, 400f), touch);
            Assert.That((opened, under), Is.EqualTo((0, 2)), "beside the notice a tap is the popup's");
            Press.TapOn(view.Q<UiButton>("LobbyToast"), touch);
            Assert.That((opened, under), Is.EqualTo((1, 2)), "on the notice it opens what the notice is about");
        }

        /// <summary>The names of the lobby's canvas layers from the lowest to the one on top, which come after (over) every
        /// other child.</summary>
        string LayersOver()
        {
            var names = new List<string>();
            foreach (VisualElement c in view.Children())
            {
                if (UiLayout.IsCanvasLayer(c))
                    names.Add(c.name);
                else
                    Assert.That(names, Is.Empty, c.name + " lies over a canvas layer");
            }
            return string.Join(" ", names);
        }

        [Test]
        public void AWindowThatIsOpenAlreadyLiesOverTheArrowTheTeamBarAndTheVoicePill()
        {
            // back from a custom room's match: the room's page is there before the social screens are built
            kit.Env.Env.ShowLobby = null;
            VisualElement window = view.Dialogs.Host(new VisualElement { name = "RoomPage" });
            social = SocialOnLobby.Build(view, kit.Game, kit.Link, kit.Env.Env);
            Assert.That(social.Panel.Arrow.parent, Is.SameAs(social.Panel.Edge), "the arrow stands at the edge, on the lobby's dock");
            var plates = new VisualElement[] { social.Panel.Edge, social.Team.Bar, social.Voice };
            foreach (VisualElement plate in plates)
            {
                Assert.That(plate.parent, Is.SameAs(view), plate.name);
                Assert.That(view.IndexOf(plate), Is.LessThan(view.IndexOf(window)), plate.name + " under the open page");
                Assert.That(view.IndexOf(plate), Is.GreaterThan(view.IndexOf(view.MainUi)), plate.name + " over the lobby");
            }
            social.Process(0.016);
            view.Process(1.0 / 60.0);
            Assert.That(view.IndexOf(social.Voice), Is.LessThan(view.IndexOf(window)), "and it stays there");

            // the page closed: all three can be pressed again, nothing of the lobby lies over them
            view.Dialogs.CloseModal();
            foreach (VisualElement plate in plates)
                Assert.That(view.IndexOf(plate), Is.GreaterThan(view.IndexOf(view.MainUi)), plate.name);
            view.Dialogs.Notice("DUEL", "x");
            Assert.That(view.IndexOf(social.Voice), Is.LessThan(view.IndexOf(view.Dialogs.Modal)), "a later window as always");
        }

        [Test]
        public void TheLobbysLayersLieInGodotsOrder_WhateverComesWhen()
        {
            // the search tab 2 (ui.layer + 1), the notices 20, the asks 21, START's match card 100 (loading.gd)
            kit.Env.Env.ShowLobby = null;
            social = SocialOnLobby.Build(view, kit.Game, kit.Link, kit.Env.Env);
            social.Group.AskToast("ZORA WANTS TO JOIN", 30.0, () => { }, () => { });
            social.Toast("+50 COINS ADDED", "COINS", () => { });
            Assert.That(LayersOver(), Is.EqualTo("SearchLayer NoticeLayer AskLayer"), "a notice comes under an ask, at once");
            view.Dialogs.Notice("DUEL", "x");
            social.Toast("+60 COINS ADDED", "COINS", () => { });
            Assert.That(LayersOver(), Is.EqualTo("SearchLayer NoticeLayer AskLayer"), "over a popup, at once");
            view.SettingsButton.EmitPressed();
            view.Process(1.0 / 60.0);
            Assert.That(LayersOver(), Is.EqualTo("SearchLayer NoticeLayer AskLayer"), "SETTINGS opens under them");
            QuietFrame.AllocatesNothing(() => UiLayout.KeepCanvasLayers(view), "a frame with the layers in order");

            view.LoadMatch();
            Assert.That(view.Match, Is.Not.Null);
            social.Group.AskToast("YUKI WANTS TO JOIN", 30.0, () => { }, () => { });
            Assert.That(LayersOver(), Is.EqualTo("SearchLayer NoticeLayer AskLayer MatchLoading"), "an ask comes under the match card, at once");
            view.Dialogs.Notice("DUEL", "y");
            view.Process(1.0 / 60.0);
            Assert.That(LayersOver(), Is.EqualTo("SearchLayer NoticeLayer AskLayer MatchLoading"), "and a popup under all of them");
        }

        [Test]
        public void LayersOfOneNumberKeepTheirOrder()
        {
            var root = new VisualElement();
            foreach (var (name, layer) in new[] { ("five", 5), ("a", 3), ("popup", 0), ("b", 3), ("page", 0), ("one", 1) })
            {
                var e = new VisualElement { name = name };
                if (layer > 0)
                    UiLayout.MarkCanvasLayer(e, layer);
                Assert.That(UiLayout.CanvasLayer(e), Is.EqualTo(layer));
                root.Add(e);
            }
            UiLayout.KeepCanvasLayers(root);
            var names = new List<string>();
            foreach (VisualElement c in root.Children())
                names.Add(c.name);
            Assert.That(names, Is.EqualTo(new[] { "popup", "page", "one", "a", "b", "five" }));
            UiLayout.KeepCanvasLayers(new VisualElement());     // (nothing in it: nothing to do)
        }

        /// <summary>DeviceRestore as the lobby reaches it (Game.cloud_service().restore: Cloud.Restore): only its notice
        /// matters here.</summary>
        sealed class FakeRestore : IRestoreLink, IRestoreNotice
        {
            public bool Notice { get; set; }
            public bool Enabled() => true;
            public bool Busy() => false;
            public void BeginLookup(ICloudLink cloud) { }
            public GDict TakeCopy() => new GDict();
            public void Apply(GDict fields, GDict profile, bool look = true) { }
            public void Settled(string id, GDict copy = null) { }
            public void Tick(double delta, ICloudLink cloud) { }
            public void Stop() { }
            public void Reset() { }
            public void Forget(ICloudLink cloud, System.Action<bool> done) { }
            public void SendOwed() { }
            public List<string> GoneIds() => new List<string>();
        }

        UiButton Toast() => view.Q<UiButton>("LobbyToast");

        /// <summary>The game's Cloud (SocialEnv.CloudService: Game.cloud_service()) with `back` as its restore.</summary>
        void GiveCloud(FakeRestore back)
        {
            var cloud = new Cloud(null, null, null, null, null, null) { Restore = back };
            kit.Env.Env.CloudService = () => cloud;
            kit.Env.Env.ShowLobby = null;
        }

        [Test]
        public void ProgressThatCameBack_IsWelcomedOnce_AsTheLobbyComesUp()
        {
            // lobby_friends.gd on_lobby_ready: "if Game.cloud_service().restore.notice: _say_welcome_back.call_deferred()";
            // _say_welcome_back: the notice set false, Game.mark("welcome back"), LobbyNet.toast(lobby, "WELCOME BACK",
            // "YOUR PROGRESS WAS RESTORED", func() -> void: pass). (DeviceRestore's _take_late gives progress back with
            // the lobby open: Cloud.progress_back opens the lobby again, and that lobby says it.)
            var back = new FakeRestore { Notice = true };
            GiveCloud(back);
            social = SocialOnLobby.Build(view, kit.Game, kit.Link, kit.Env.Env);
            Assert.That(Toast(), Is.Null, "call_deferred: not in on_lobby_ready itself");
            Assert.That(back.Notice, Is.True);
            social.Process(0.016);
            UiButton toast = Toast();
            Assert.That(toast, Is.Not.Null, "WELCOME BACK, quietly: a toast");
            Assert.That(toast.Q<Label>("ToastText").text, Is.EqualTo("WELCOME BACK"));
            Assert.That(toast.Q<Label>("ToastCaption").text, Is.EqualTo("NAME, LOOK AND LEVEL ARE BACK. COINS: TYPE YOUR RECOVERY CODE"), "(Godot's: YOUR PROGRESS WAS RESTORED)");
            Assert.That(UiKit.StringWidth("semi", "WELCOME BACK", 20) + UiKit.StringWidth("bold", toast.Q<Label>("ToastCaption").text, 14), Is.LessThan(SocialKit.TOAST_W - 38f - 24f - 28f), "both whole in the toast");
            Assert.That(back.Notice, Is.False, "restore.notice = false: once");
            Assert.That(GameMarks.Marked("welcome back"), Is.EqualTo(Guard.MarksLogged()), "Game.mark(\"welcome back\") where marks are logged");
            Assert.That(view.Dialogs.Modal, Is.Null, "no popup to close");
            toast.EmitPressed();
            Assert.That(Toast(), Is.Null, "a tap only closes it");
            social.Process(0.016);
            Assert.That(Toast(), Is.Null, "said once");
            // the next lobby (back from a match) has nothing more to say
            SocialOnLobby.Leave(social);
            social = SocialOnLobby.Build(view, kit.Game, kit.Link, kit.Env.Env);
            social.Process(0.016);
            Assert.That(Toast(), Is.Null);
        }

        [Test]
        public void WelcomeBack_WaitsForALobbyThatIsUp_AndTheLoginsWelcomeIsNotSaidTwice()
        {
            // _say_welcome_back asks `back.notice and is_instance_valid(lobby) and lobby.is_inside_tree()`: a lobby that
            // went before its deferred call says nothing and the notice waits for the next one
            var back = new FakeRestore { Notice = true };
            GiveCloud(back);
            social = SocialOnLobby.Build(view, kit.Game, kit.Link, kit.Env.Env);
            SocialOnLobby.Leave(social);
            social.SayWelcomeBack();
            Assert.That(back.Notice, Is.True, "the lobby that went said nothing");
            Assert.That(GameMarks.Marked("welcome back"), Is.False);
            social = SocialOnLobby.Build(view, kit.Game, kit.Link, kit.Env.Env);
            social.Process(0.016);
            Assert.That(Toast()?.Q<Label>("ToastText").text, Is.EqualTo("WELCOME BACK"), "the next lobby says it");
            Assert.That(back.Notice, Is.False);
            SocialOnLobby.Leave(social);
            // login.gd _welcome_back said it (notice false before the lobby): the lobby does not say it again
            GameMarks.ResetForTests();
            social = SocialOnLobby.Build(view, kit.Game, kit.Link, kit.Env.Env);
            social.Process(0.016);
            Assert.That(Toast(), Is.Null);
            Assert.That(GameMarks.Marked("welcome back"), Is.False);
            // no Cloud (or none given its restore yet): nothing to say, nothing breaks
            SocialOnLobby.Leave(social);
            kit.Env.Env.CloudService = () => new Cloud(null, null, null, null, null, null);
            social = SocialOnLobby.Build(view, kit.Game, kit.Link, kit.Env.Env);
            social.Process(0.016);
            Assert.That(Toast(), Is.Null);
        }

        [Test]
        public void PlayWithoutInternet_OpensNothingWhileItIsHidden()
        {
            // lobby_friends.gd open("local") from the social screens (SocialEnv.OpenOther): in Godot the stand-in page
            // until the lan lane's page is hooked in (LobbyHooks.OpenLocal: App's LanHooks.Install), then that page over
            // this lobby. Not as Godot (OWNER CHANGE 15 Dec): while LobbyRules.LAN_SHOWN is off it opens nothing, hook or
            // not, as Lobby.OpenFriends("local"); the other kinds still go their way.
            Assert.That(LobbyRules.LAN_SHOWN, Is.False, "hidden until the LAN lane's U3 turns it on");
            SocialOnLobby.OpenOther(view, "local");
            Assert.That(view.Dialogs.Modal, Is.Null, "no LAN page, no stand-in page");
            var got = new List<Lobby>();
            LobbyHooks.OpenLocal = l => got.Add(l);
            SocialOnLobby.OpenOther(view, "local");
            Assert.That(got, Is.Empty, "the lan lane's hook is not called");
            Assert.That(view.Dialogs.Modal, Is.Null, "nothing open");
            SocialOnLobby.OpenOther(view, "rooms");
            Assert.That(got, Is.Empty, "CUSTOM ROOM is not the LAN page");
            Assert.That(OpenTitle(), Is.EqualTo("CUSTOM ROOM"), "its stand-in page while the rooms' hook is not in");
        }

        /// <summary>[Unity only] JOIN on an invitation in a friend's chat (SocialChat.Ticket.cs): the CUSTOM ROOM list, then that
        /// room with the password that came along. Who sits in a room already gets his own room's page, as with CUSTOM ROOM.</summary>
        [Test]
        public void JoinOnAnInvitation_GoesToItsRoomWithItsPassword()
        {
            var rooms = new FakeRoomsLink();
            RoomsHooks.Link = rooms;
            RoomsHooks.Server = new FakeRoomsServer { PaidOn = false };
            LobbyHooks.OpenRooms = RoomsHost.Open;
            try
            {
                social = SocialOnLobby.Build(view, kit.Game, kit.Link, kit.Env.Env);
                kit.Env.Env.JoinRoom("482913", "1234");
                Assert.That(rooms.Calls, Does.Contain("join:482913:1234:-"));
                rooms.Calls.Clear();
                kit.Env.Env.JoinRoom("482913", "");
                Assert.That(rooms.Calls, Does.Contain("join:482913::-"), "no password came along");

                rooms.Calls.Clear();
                rooms.RoomCode = "111111";
                rooms.InRoomNow = true;
                kit.Env.Env.JoinRoom("482913", "1234");
                Assert.That(RoomsHost.Screen.Page, Is.EqualTo("room"));
                Assert.That(rooms.Calls, Has.None.StartsWith("join:"), "he sits in a room already");
            }
            finally
            {
                RoomsHost.ResetForTests();
                RoomsHooks.ResetForTests();
                RoomTickets.ResetForTests();
            }
        }

        [Test]
        public void TheAdapter_IsTheLobbysPopupStack()
        {
            var d = new LobbySocialDialogs(view);
            int closed = 0;
            d.ModalClosed += () => closed++;
            SocialPage page = d.OpenPage("FRIENDS");
            Assert.That(page.tabs != null && page.foot != null && page.body != null && page.title != null, Is.True, "open_page's parts");
            Assert.That(d.Modal, Is.SameAs(view.Dialogs.Modal));
            bool backed = false;
            d.OnBack = () => backed = true;
            Assert.That(view.Dialogs.OnBack, Is.Not.Null, "the popup's own way back is the lobby's");
            d.Back();
            Assert.That(backed, Is.True);
            d.CloseModal();
            Assert.That(d.Modal, Is.Null);
            Assert.That(closed, Is.GreaterThanOrEqualTo(1), "modal_closed is the lobby's");
            var list = new List<string>();
            d.Confirm("SURE?", "TEXT", "YES", () => list.Add("ok"));
            Assert.That(d.Modal, Is.Not.Null, "a question in the lobby's stack");
            d.CloseModal();
        }
    }
}
