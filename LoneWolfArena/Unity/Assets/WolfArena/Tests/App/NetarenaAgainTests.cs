using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game.Online;
using WolfArena.Net.Protocol;
using WolfArena.Net.Protocol.Match;
using WolfArena.Save;
using WolfArena.Server;
using WolfArena.UI;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// PlayMode (pmatch lane): PLAY AGAIN alone after an online match (App/NetarenaHooks.cs NetarenaAgain) in the lobby it goes back
    /// to, as the app runs it: the Lobby scene through SceneFlow, served by MatchmakeHooks, its search side asking a ticket desk of
    /// the test (nothing leaves the machine). The lobby's own START goes by itself, once, for what was just played: the ask has the
    /// player's outfit, the search tab shows the time and an X that ends it, the mode card shows what is searched. A player who is
    /// in a custom room or in a lobby group of two or more finds only his lobby, and a lobby that comes much later starts nothing.
    /// Where the button leads (the old room left, the lobby opened): NetarenaHooksTests. The steps of App's Pump are the test's.
    /// </summary>
    public class NetarenaAgainTests
    {
        const float SceneWaitS = 20f;
        const string OUTFIT = "desert";

        string folder;
        GameState game;
        bool installed;
        readonly List<GDict> asks = new List<GDict>();

        static void ResetServices()
        {
            Services.Reset();
            AppRoot.ResetForTests();
            Pump.ResetForTests();
        }

        [SetUp]
        public void OnlyTheTestsServices()
        {
            installed = LobbyHooks.Online != null && ReferenceEquals(LobbyHooks.Online, MatchmakeHooks.Online);
            ResetServices();
            NetarenaAgain.Forget();
            UiServices.Register();
            folder = PlatformTestKit.NewFolder();
            game = new GameState(new FileStore(folder, new Log()), null, null, null);
            game.LoadAll();
            game.Profile["name"] = "TESTER";
            game.Profile["name_set"] = true;
            game.Profile["bundle"] = OUTFIT;
            Services.Register(game);
            Services.Register<ISceneFlow>(new SceneFlow());
            asks.Clear();
            MatchmakeHooks.Install(() => new MatchSearch((body, done) => asks.Add(body), () => "q1"));
        }

        [UnityTearDown]
        public IEnumerator LeaveAnEmptyScene()
        {
            Scene was = SceneManager.GetActiveScene();
            if (was.IsValid() && was.isLoaded && Array.IndexOf(SceneNames.All, was.name) >= 0)
            {
                SceneManager.SetActiveScene(SceneManager.CreateScene("NetarenaAgainTests.Empty "
                    + Time.frameCount.ToString(CultureInfo.InvariantCulture)));
                yield return SceneManager.UnloadSceneAsync(was);
            }
            NetarenaAgain.Forget();
            MatchmakeHooks.ResetForTests();
            if (installed)
                MatchmakeHooks.Install();       // (the app's hooks as the run had them)
            ResetServices();
            if (folder != null)
                PlatformTestKit.RemoveFolder(folder);
            folder = null;
        }

        static IEnumerator OpenTheLobby(Action<Lobby> found)
        {
            Services.Get<ISceneFlow>().GotoLobby();
            float until = Time.realtimeSinceStartup + SceneWaitS;
            LobbyEntry lobby;
            while ((lobby = Object.FindAnyObjectByType<LobbyEntry>()) == null || lobby.View == null)
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), "SceneFlow.GotoLobby opens the lobby");
                yield return null;
            }
            found(lobby.View);
        }

        // a frame of App's Pump: the lobby served (MatchmakeHooks), then its START
        static void Frame(double delta = 0.016)
        {
            MatchmakeHooks.Step(delta);
            NetarenaAgain.Step(delta);
        }

        // the asks that were searches (not {leave: true})
        List<GDict> Searched() => asks.FindAll(a => !GV.Truthy(a.Get("leave", false)));

        [UnityTest]
        public IEnumerator TheNextLobbysStartGoesByItselfForWhatWasPlayed(
            [Values((int)MatchMode.Solo, (int)MatchMode.Duo, (int)MatchMode.Squad)] int mode)
        {
            Assert.That(game.Mode, Is.EqualTo(GameState.DEFAULT_MODE), "the card is on another mode (the match was a friend's challenge)");
            NetarenaAgain.Ask(mode);
            Frame();
            Assert.That(asks, Is.Empty, "no lobby yet");
            Lobby view = null;
            yield return OpenTheLobby(l => view = l);
            Frame();
            Assert.That(MatchmakeHooks.Served, Is.SameAs(view));
            Assert.That(Searched().Count, Is.EqualTo(1), "START went");
            GDict ask = Searched()[0];
            Assert.That(ask.Get("mode"), Is.EqualTo((long)mode), "for the mode just played");
            Assert.That(ask.Get("outfit"), Is.EqualTo(OUTFIT), "in the player's own clothes");
            Assert.That(ask.Has("group"), Is.False, "alone");
            Assert.That(view.Dialogs.Modal, Is.Null, "no window over the lobby");
            Assert.That(game.Mode + " " + game.TeamSize, Is.EqualTo("lonewolf " + Searches.SizeOf(mode)), "the mode card shows what is searched");
            Assert.That(game.Duel, Is.False);
            Assert.That(view.ModeName.text, Is.EqualTo("LONE WOLF"));
            Assert.That(NetarenaAgain.Size, Is.EqualTo(0), "once");

            yield return null;                  // (the lobby's own frame)
            yield return null;
            Assert.That(view.Search.IsShown, Is.True, "the lobby's search tab");
            Assert.That(view.Search.Timer.text, Does.Match("^0:0[0-9]$"), "the time");
            Assert.That(UiLayout.IsVisible(view.Search.Cancel), Is.True, "and the X");
            Assert.That(UiLayout.IsVisible(view.MatchingPlate), Is.True, "MATCHING... in START's place");
            view.Search.Cancel.EmitPressed();
            Assert.That(Lobby.SearchKind(), Is.EqualTo(""), "the X ends it");
            Assert.That(GV.Truthy(asks[asks.Count - 1].Get("leave", false)), Is.True, "out of the queue");
            for (int i = 0; i < 5; i++)
                Frame();
            Assert.That(Searched().Count, Is.EqualTo(1), "and it does not start again");
        }

        static Cloud Grouped(string leader)
        {
            var members = new List<object>();
            foreach (string id in new[] { leader, leader == "a" ? "b" : "a" })
                members.Add(new GDict { { "id", id }, { "name", "PLAYER " + id }, { "bundle", "" }, { "team", 0L }, { "slot", (long)members.Count } });
            var cloud = new Cloud(null, new NetarenaHooksTests.StillClock(), null, null, null, null);
            cloud.MyId = "a";
            cloud.Status = "online";
            cloud.Group = new GDict { { "gid", "g1" }, { "leader", leader }, { "members", members }, { "mode", "lonewolf" }, { "size", 2L } };
            return cloud;
        }

        [UnityTest]
        public IEnumerator InALobbyGroupNothingStartsAlone([Values("a", "b")] string leader)
        {
            // (a match with someone outside the group: PLAY AGAIN alone. The next START is the group's, when its leader wants it)
            Services.Register(Grouped(leader));
            NetarenaAgain.Ask((int)MatchMode.Duo);
            Lobby view = null;
            yield return OpenTheLobby(l => view = l);
            for (int i = 0; i < 3; i++)
                Frame();
            Assert.That(MatchmakeHooks.Served, Is.SameAs(view));
            Assert.That(asks, Is.Empty);
            Assert.That(view.Dialogs.Modal, Is.Null);
            Assert.That(NetarenaAgain.Size, Is.EqualTo(0), "forgotten: not later either");
        }

        [UnityTest]
        public IEnumerator ALobbyThatComesMuchLaterStartsNothing()
        {
            NetarenaAgain.Ask((int)MatchMode.Solo);
            for (double t = 0; t < NetarenaAgain.WAIT_S - 1; t += 1)
                Frame(1);
            Assert.That(NetarenaAgain.Size, Is.EqualTo(1), "a slow phone's lobby is waited for");
            Frame(2);
            Assert.That(NetarenaAgain.Size, Is.EqualTo(0));
            Lobby view = null;
            yield return OpenTheLobby(l => view = l);
            Frame();
            Assert.That(MatchmakeHooks.Served, Is.SameAs(view));
            Assert.That(asks, Is.Empty);
        }
    }
}
