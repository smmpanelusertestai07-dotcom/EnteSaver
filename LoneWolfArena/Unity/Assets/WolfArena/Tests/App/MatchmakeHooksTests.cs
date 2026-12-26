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
using WolfArena.Save;
using WolfArena.Server;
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
    /// serves nothing and the Cloud no longer calls it (_disconnect_net). PLAY AGAIN TOGETHER after a group's match: the
    /// next lobby served presses its leader's START again, a member's lobby only follows; it is offered only after the
    /// group's own match (where the seat came from, LobbyOnline.GroupSeat: UI LobbyMatchCodeTests; here the group's own
    /// match's and its DUEL's seat taken from the leader's room code), never after a match a grouped player played with
    /// someone else. The frames are stepped by the test (no Pump).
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

        static string ModalTitle(Lobby view)
        {
            var m = view.Dialogs.Modal;
            if (m == null)
                return null;
            var t = m.Q<Label>("PageTitle") ?? m.Q<Label>("Title");
            return t?.text;
        }

        /// <summary>A Cloud online with this phone "a" in a DUO group of two led by `leader` (a clock for the lobby's ping
        /// chip, which asks an online Cloud each half second; no relay).</summary>
        static Cloud DuoGroup(string leader)
        {
            var cloud = new Cloud(null, new NetarenaHooksTests.StillClock(), null, null, null, null);
            cloud.MyId = "a";
            cloud.Status = "online";
            cloud.Group = Group("lonewolf", 2L);
            cloud.Group["leader"] = leader;
            return cloud;
        }

        [UnityTest]
        public IEnumerator PlayAgainTogetherPressesTheLeadersStartAgainInItsNextLobby()
        {
            game.Mode = "lonewolf";
            game.SetTeamType("duo");
            Services.Register(DuoGroup("a"));
            MatchmakeHooks.AgainTogether();             // (PLAY AGAIN TOGETHER on the group's results: NetarenaHooks)
            Lobby view = null;
            yield return OpenTheLobby(l => view = l);
            Assert.That(view.Dialogs.Modal, Is.Null);
            MatchmakeHooks.Step(0.016);
            Assert.That(MatchmakeHooks.Served, Is.SameAs(view));
            // the leader's START again: the group's DUO search, which needs the match server (none in this test: its notice)
            Assert.That(game.Mode + " " + game.TeamSize, Is.EqualTo("lonewolf 2"), "the leader's own pick, the group's");
            Assert.That(ModalTitle(view), Is.EqualTo("LONE WOLF DUO"), "START went again on the leader's lobby");
            view.Dialogs.CloseModal();
            MatchmakeHooks.Step(0.016);
            Assert.That(view.Dialogs.Modal, Is.Null, "once");
        }

        [UnityTest]
        public IEnumerator PlayAgainTogetherOnAMembersPhoneOnlyOpensItsLobby()
        {
            Services.Register(DuoGroup("b"));
            MatchmakeHooks.AgainTogether();
            Lobby view = null;
            yield return OpenTheLobby(l => view = l);
            MatchmakeHooks.Step(0.016);
            Assert.That(MatchmakeHooks.Served, Is.SameAs(view));
            Assert.That(view.Dialogs.Modal, Is.Null, "a member's START is its leader's: it follows from its lobby");
            Assert.That(view.StartButton.Disabled, Is.False, "nothing started");
            var cloud = Services.Get<Cloud>();
            cloud.Group = new GDict();
            cloud.RaiseGroupChanged();
            Assert.That(game.Mode, Is.EqualTo(GameState.DEFAULT_MODE), "own pick back (nothing left over for the next test)");
        }

        /// <summary>A search seated (wa-api's seat answered at once), as a lobby search hands it to the match.</summary>
        static MatchSearch SeatedSearch()
        {
            Action<ServerReply> answer = null;
            var s = new MatchSearch((body, done) =>
            {
                if (!GV.Truthy(body.Get("leave", false)))
                    answer = done;
            }, () => "q1");
            s.Quick((int)WolfArena.Net.Protocol.Match.MatchMode.Solo, WolfArena.Net.Protocol.Match.MatchProtocol.Proto,
                WolfArena.Net.Protocol.Match.MatchProtocol.Numbers);
            var seat = new GDict();
            seat["room"] = "room_1";
            seat["slot"] = 0L;
            seat["team"] = 0L;
            seat["mode"] = 1L;
            seat["url"] = "http://127.0.0.1:1/match";      // (no match socket takes it: the match fails at once, offline)
            seat["ticket"] = "payload.mac";
            answer(new ServerReply { Ok = true, Data = seat });
            Assert.That(s.State, Is.EqualTo(MatchSearchState.Seated));
            return s;
        }

        /// <summary>No sockets in this test.</summary>
        sealed class NoNet : INetFactory
        {
            public IWebSocketPeer NewWebSocket() => throw new InvalidOperationException("no socket in this test");
            public IUdpPeer NewUdp() => throw new InvalidOperationException("no socket in this test");
        }

        [Test]
        public void AGroupedPlayersMatchWithSomeoneElseIsPlayAgainAlone()
        {
            Services.Register(DuoGroup("a"));               // (the leader of a lobby group of two)
            Assert.That(MatchmakeHooks.InLobbyGroup(), Is.True);
            var go = new GameObject("MatchmakeHooksTests match");
            try
            {
                var match = go.AddComponent<OnlineMatch>();
                Assert.That(match.BeginSeated(SeatedSearch(), new NoNet(), false), Is.True);
                Assert.That(match.Search, Is.Not.Null);
                // its seat was not the group's (a DUEL 1 VS 1 challenge with a friend outside the group, a QUICK MATCH)
                Assert.That(MatchmakeHooks.Online.GroupSeat, Is.Not.SameAs(match.Search));
                Assert.That(MatchmakeHooks.GroupsMatch(match), Is.False, "not the group's match");
                Assert.That(new OnlineRematch(match).Together, Is.False, "PLAY AGAIN alone, though the player is in a group");
                Assert.That(MatchmakeHooks.GroupsMatch(null), Is.False);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        /// <summary>A lobby of the search side's with no scene: its LoadMatch only greys START (no match scene loads).</summary>
        internal sealed class StubLobby : ISearchLobby
        {
            public readonly List<bool> Loads = new List<bool>();

            public StubLobby()
            {
                Root = new VisualElement { name = "Lobby" };
                Dialogs = new CoinsFrame(Root);
            }

            public VisualElement Root { get; }
            public IPopupFrame Dialogs { get; }
            public bool StartDisabled { get; private set; }

            public void LoadMatch(bool online)
            {
                StartDisabled = true;
                Loads.Add(online);
            }

            public void UpdateStartGate() { }
            public void OpenFriends(string kind) { }
            public bool Bare => Dialogs.Modal == null;
            public bool Uncovered => Bare;
            public bool Leaving => false;
            public void JoinInvite(GDict card) { }
            public void Toast(string text, string caption) { }
        }

        [Test]
        public void TheGroupsOwnMatchAndItsDuelArePlayAgainTogether()
        {
            var asks = new List<GDict>();
            var answers = new List<Action<ServerReply>>();
            MatchmakeHooks.Install(() => new MatchSearch((body, done) =>      // (the match server's ticket desk)
            {
                asks.Add(body);
                if (!GV.Truthy(body.Get("leave", false)))
                    answers.Add(done);
            }, () => "q1"));
            Cloud cloud = DuoGroup("b");                    // (this phone "a", a member of B's lobby group of two)
            Services.Register(cloud);
            foreach (string kind in new[] { "group", "duel" })
            {
                var lobby = new StubLobby();                // (a lobby shown anew: back from the last match)
                MatchmakeHooks.Online.Attach(lobby);
                asks.Clear();
                answers.Clear();
                // the leader's room code reaches this phone (CodeRelay.CodeHeard): its ticket asks with it
                string code = kind == "group" ? "444444" : "555555";
                Assert.That(MatchmakeHooks.Online.CodeHeard(cloud, kind, code, "PLAYER B"), Is.EqualTo(""), kind);
                Assert.That(asks.Count, Is.EqualTo(1), kind);
                Assert.That(asks[0].Get("code"), Is.EqualTo(code), kind);
                Assert.That(asks[0].Get("team"), Is.EqualTo(kind == "duel" ? 1L : 0L), kind + ": a DUEL's other side, a member's own team");
                var seat = new GDict();
                seat["room"] = "room_1";
                seat["slot"] = 1L;
                seat["team"] = kind == "duel" ? 1L : 0L;
                seat["mode"] = kind == "duel" ? 1L : 2L;
                seat["url"] = "http://127.0.0.1:1/match";  // (no match socket takes it: the match fails at once, offline)
                seat["ticket"] = "payload.mac";
                answers[0](new ServerReply { Ok = true, Data = seat });
                Assert.That(lobby.Loads, Is.EqualTo(new[] { true }), kind + ": the seat loads the online match");
                MatchSearch played = Searches.TakeSeated();
                Assert.That(played, Is.Not.Null, kind);
                Assert.That(MatchmakeHooks.Online.GroupSeat, Is.SameAs(played), kind + ": the group's own seat");
                var go = new GameObject("MatchmakeHooksTests group match");
                try
                {
                    var match = go.AddComponent<OnlineMatch>();
                    Assert.That(match.BeginSeated(played, new NoNet(), false), Is.True, kind);
                    Assert.That(MatchmakeHooks.GroupsMatch(match), Is.True, kind + ": the group's match");
                    Assert.That(new OnlineRematch(match).Together, Is.True, kind + ": PLAY AGAIN TOGETHER");
                    GDict group = cloud.Group;
                    cloud.Group = new GDict();              // (out of the group when the results show)
                    Assert.That(MatchmakeHooks.GroupsMatch(match), Is.False, kind + ": no group holds this phone now");
                    Assert.That(new OnlineRematch(match).Together, Is.False, kind);
                    cloud.Group = group;
                }
                finally
                {
                    Object.DestroyImmediate(go);
                }
            }
        }

        [UnityTest]
        public IEnumerator PlayAgainTogetherNeverStartsAnOfflineMatch()
        {
            Services.Register(DuoGroup("a"));               // (the leader, its mode card on TRAINING GROUND)
            MatchmakeHooks.AgainTogether();
            Lobby view = null;
            yield return OpenTheLobby(l => view = l);
            MatchmakeHooks.Step(0.016);
            Assert.That(game.Mode, Is.EqualTo(GameState.DEFAULT_MODE));
            Assert.That(view.StartButton.Disabled, Is.False, "no TRAINING GROUND match in its place");
            Assert.That(view.Dialogs.Modal, Is.Null);
        }
    }
}
