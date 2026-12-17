using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.UI;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// PlayMode (unity/sp-start): App/MatchmakeHooks.cs's lobby half as the app runs it. The search side is the lobby's
    /// online lane (LobbyHooks.Online: START's QUICK MATCH, DUEL and DUO / SQUAD search the match server); the Lobby scene's
    /// lobby (game.gd goto_lobby through SceneFlow) is the one it serves once its controls are built, and the lobby hears
    /// the Cloud's group_changed (lobby_friends.gd _connect_net): a member's mode card takes its leader's choice at once
    /// (a group from before the lobby) and as the group changes, its own pick back out of the group; the lobby gone, it
    /// serves nothing and the Cloud no longer calls it (_disconnect_net). The frames are stepped by the test (no Pump).
    /// </summary>
    public class MatchmakeHooksTests
    {
        const float SceneWaitS = 20f;

        string folder;
        GameState game;
        bool installed;

        // Services has no single Unregister: the tests' reset (PLAN 2.2), as ArenaStartFlowTests'.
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
            UiServices.Register();
            folder = PlatformTestKit.NewFolder();
            game = new GameState(new FileStore(folder, new Log()), null, null, null);
            game.LoadAll();
            game.Profile["name"] = "TESTER";
            game.Profile["name_set"] = true;
            Services.Register(game);
            Services.Register<ISceneFlow>(new SceneFlow());
            MatchmakeHooks.Install();
        }

        [UnityTearDown]
        public IEnumerator LeaveAnEmptyScene()
        {
            Scene was = SceneManager.GetActiveScene();
            if (was.IsValid() && was.isLoaded && Array.IndexOf(SceneNames.All, was.name) >= 0)
            {
                SceneManager.SetActiveScene(SceneManager.CreateScene("MatchmakeHooksTests.Empty "
                    + Time.frameCount.ToString(CultureInfo.InvariantCulture)));
                yield return SceneManager.UnloadSceneAsync(was);
            }
            MatchmakeHooks.ResetForTests();
            if (installed)
                MatchmakeHooks.Install();       // (the app's hooks as the run had them)
            ResetServices();
            if (folder != null)
                PlatformTestKit.RemoveFolder(folder);
            folder = null;
        }

        /// <summary>game.gd goto_lobby (SceneFlow.GotoLobby), then its screen.</summary>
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

        /// <summary>A group of two, this phone "a", led by B, who picked `mode` with teams of `size`.</summary>
        static GDict Group(string mode, long size)
        {
            var members = new List<object>();
            foreach (string id in new[] { "b", "a" })
            {
                var m = new GDict();
                m["id"] = id;
                m["name"] = id == "b" ? "PLAYER B" : "TESTER";
                m["bundle"] = "";               // (the roster's outfit, team and place: NetGroup.PackMembers)
                m["team"] = 0L;
                m["slot"] = (long)members.Count;
                members.Add(m);
            }
            var g = new GDict();
            g["gid"] = "g1";
            g["leader"] = "b";
            g["members"] = members;
            g["mode"] = mode;
            g["size"] = size;
            return g;
        }

        [UnityTest]
        public IEnumerator TheLobbyShownIsServedAndItsModeCardFollowsTheGroup()
        {
            Assert.That(LobbyHooks.Online, Is.SameAs(MatchmakeHooks.Online), "START's online routes go to the search side");
            Assert.That(game.Mode, Is.EqualTo(GameState.DEFAULT_MODE));
            var cloud = new Cloud(null, null, null, null, null, null);
            cloud.MyId = "a";
            cloud.Group = Group("lonewolf", 2L);            // (a group from before this lobby)
            Services.Register(cloud);
            Lobby view = null;
            yield return OpenTheLobby(l => view = l);
            Assert.That(MatchmakeHooks.Served, Is.Null, "served once the frame comes");
            MatchmakeHooks.Step(0.016);
            Assert.That(MatchmakeHooks.Served, Is.SameAs(view), "the lobby shown is served");
            Assert.That(MatchmakeHooks.Online.ServedLobby, Is.SameAs(view), "the search side's lobby (a member's search, a seat)");
            Assert.That(game.Mode, Is.EqualTo("lonewolf"), "_connect_net's on_group_changed: the leader's mode at once");
            Assert.That(game.TeamSize, Is.EqualTo(2));
            Assert.That(view.ModeName.text, Is.EqualTo("LONE WOLF"));
            Assert.That(LobbyHooks.Online.IsMember(), Is.True, "a member of B's group");
            // the leader picks SQUAD: the Cloud's group_changed
            cloud.Group["size"] = 4L;
            cloud.RaiseGroupChanged();
            Assert.That(game.TeamSize, Is.EqualTo(4), "the member's card follows the leader's pick");
            // out of the group: this player's own pick again
            cloud.Group = new GDict();
            cloud.RaiseGroupChanged();
            Assert.That(game.Mode, Is.EqualTo(GameState.DEFAULT_MODE), "its own mode back");
            Assert.That(game.TeamSize, Is.EqualTo(1));
            // the lobby gone: nothing served, the Cloud no longer calls it
            Scene lobbyScene = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(SceneManager.CreateScene("MatchmakeHooksTests.Away"));
            yield return SceneManager.UnloadSceneAsync(lobbyScene);
            MatchmakeHooks.Step(0.016);
            Assert.That(MatchmakeHooks.Served, Is.Null, "_disconnect_net: the lobby gone");
            Assert.That(MatchmakeHooks.Online.ServedLobby, Is.Null, "the search side's lobby gone (LobbyGone)");
            cloud.Group = Group("lonewolf", 4L);
            cloud.RaiseGroupChanged();
            Assert.That(game.Mode, Is.EqualTo(GameState.DEFAULT_MODE), "a lobby gone hears no group");
            Assert.That(game.TeamSize, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator WithNoCloudYetTheLobbyHearsItOnceItIsMade()
        {
            Lobby view = null;
            yield return OpenTheLobby(l => view = l);
            MatchmakeHooks.Step(0.016);
            Assert.That(MatchmakeHooks.Served, Is.SameAs(view));
            Assert.That(game.Mode, Is.EqualTo(GameState.DEFAULT_MODE), "no Cloud, no group");
            var cloud = new Cloud(null, null, null, null, null, null);
            cloud.MyId = "a";
            cloud.Group = Group("lonewolf", 2L);
            Services.Register(cloud);                       // (Game.cloud_service(): made after the lobby showed)
            MatchmakeHooks.Step(0.016);
            Assert.That(game.Mode, Is.EqualTo("lonewolf"), "heard once it is made, with the group it has");
            cloud.Group = new GDict();
            cloud.RaiseGroupChanged();
            Assert.That(game.Mode, Is.EqualTo(GameState.DEFAULT_MODE), "own pick back (nothing left over for the next test)");
        }
    }
}
