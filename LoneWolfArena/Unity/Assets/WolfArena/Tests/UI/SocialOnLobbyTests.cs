using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game.World;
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
            Assert.That(UiLayout.IsVisible(social.Voice), Is.True, "the voice pill shows under the hero");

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
            Assert.That(view.ProfileOpen(), Is.True);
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
