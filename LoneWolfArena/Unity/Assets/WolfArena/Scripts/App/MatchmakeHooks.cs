// matchmake lane: Assets/WolfArena/Scripts/App/MatchmakeHooks.cs, assembly WolfArena.App. The lane's hooks (never
// AppRoot.cs): the lobby's search side (UI/Screens/Search/LobbyOnline.cs), one for the app, its Process in App's Pump
// (the searches ask the match server every frame they are due, as Godot's NetMatch and Cloud processed); the room
// tickets (RoomTickets.cs): THE ONE TICKET HOOK of the room screens (RoomsHooks.TicketStart) and the other lanes' entry
// points (RoomTickets.Online).
// The Process goes into the Pump when a scene loads (the Bootstrap's first: after AppRoot.Start added the services'
// steps, so it runs after them each frame, as Godot's lobby processed after its autoloads), and again at every load
// (Pump.Add keeps one): a test's Pump.ResetForTests forgets it only until the next scene loads.
// The lobby (unity/sp-start): the search side is the lobby's online lane (LobbyHooks.Online: START's QUICK MATCH, DUEL
// and DUO / SQUAD search the match server, LobbyOnline.Lobby.cs). Each lobby shown (LobbyHooks.BackInLobby, once its
// controls are built: the Pump runs before the scene's scripts, as SocialIntegration builds its screens) is the one the
// search side serves (LobbyOnline.Serve) and hears the Cloud's group_changed (Lobby.OnGroupChanged: a member's mode card
// follows its leader's, START's place follows the group) until it leaves its panel, once at once for a group from before
// it: lobby_friends.gd on_lobby_ready's _connect_net (cloud.group_changed.connect(lobby.on_group_changed);
// lobby.on_group_changed.call_deferred()).
// A match made with known players (unity/sp-start, Net.Protocol Cloud.MatchCodes.cs): the Cloud's CodeRelay says an
// online challenge of this phone's was accepted (the search side makes its room: LobbyOnline.ChallengeTaken), that a
// match's room code came for this phone (it asks for its place: LobbyOnline.CodeHeard) and that the other phone of a
// challenge left before its match began (the one who accepted could not take the code, or the challenger's lobby could
// not start the room: LobbyOnline.ChallengeLeft stops a room ticket held for it and says OPPONENT LEFT).
// PLAY AGAIN TOGETHER after a group's match (Game/Online/OnlineRematch.cs: GroupMatch, GroupsMatch here: the match's
// seat was the lobby group's own, LobbyOnline.GroupSeat, and the group still holds this phone): the group goes back to
// its lobby, and the next lobby served presses its leader's START again (AgainTogether); a member's lobby follows the
// leader's search or takes its room's code as ever (results_screen.gd team_again_offered: the group stays together in
// the lobby and its leader starts again from there).
using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game.Online;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.UI;

namespace WolfArena.App
{
    /// The matchmake lane's hooks into the app.
    public static class MatchmakeHooks
    {
        /// The lobby's search side (one for the app).
        public static LobbyOnline Online { get; private set; }

        static readonly Action<double> step = Step;
        static readonly Action groupChanged = OnGroupChanged;
        static readonly EventCallback<DetachFromPanelEvent> detached = OnDetached;
        static readonly Action<Cloud, string, string> taken = OnChallengeTaken;
        static readonly Action<Cloud, string, string, string> codeHeard = OnCodeHeard;
        static readonly Action<Cloud, string, string> challengeLeft = OnChallengeLeft;
        static readonly Action<Cloud, string, string, string, string> otherVersion = OnOtherVersion;
        // (a seat that comes behind a warm-up while a scene is on its way waits for it: LobbyOnline.WarmUp.cs)
        static readonly Func<bool> sceneOnItsWay = () => Services.TryGet<ISceneFlow>(out var flow) && flow is SceneFlow f && f.OnItsWay;

        static Lobby waiting;           // a lobby in its Ready (BackInLobby): served once its controls are built
        static Lobby served;            // the lobby served, hearing the Cloud's group_changed
        static bool servedOnPanel;      // it was seen on its panel (off it again: gone, as its DetachFromPanelEvent says)
        static Cloud heard;             // the Cloud whose group_changed it hears (null: none made yet)
        static bool again;              // PLAY AGAIN TOGETHER: the next lobby served presses its leader's START

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook() => Install();

        /// The hooks, with a new search side for the app (a second play in one Editor session: the new side only; a test
        /// that reset the lobby's hooks sets them again with this). `newSearch`: where the side's searches and room
        /// tickets ask (a test's ticket desk; null: the game's ServerApi, POST /v1/match/ticket).
        public static void Install(Func<WolfArena.Server.MatchSearch> newSearch = null)
        {
            Pump.Remove(step);
            Leave();
            waiting = null;
            Online = new LobbyOnline(newSearch) { SceneOnItsWay = sceneOnItsWay };
            RoomTickets.Online = Online;
            RoomsHooks.TicketStart = Online.TicketStart;
            LobbyHooks.Online = Online;
            LobbyHooks.BackInLobby -= OnBackInLobby;
            LobbyHooks.BackInLobby += OnBackInLobby;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            CodeRelay.ChallengeTaken -= taken;
            CodeRelay.ChallengeTaken += taken;
            CodeRelay.CodeHeard -= codeHeard;
            CodeRelay.CodeHeard += codeHeard;
            CodeRelay.ChallengeLeft -= challengeLeft;
            CodeRelay.ChallengeLeft += challengeLeft;
            CodeRelay.OtherVersion -= otherVersion;
            CodeRelay.OtherVersion += otherVersion;
            OnlineRematch.GroupMatch = GroupsMatch;
            again = false;
        }

        /// A lobby group (not a custom room's) holds this phone.
        public static bool InLobbyGroup() => Services.TryGet(out Cloud c) && c != null && c.InGroup() && !c.InRoom();

        /// PLAY AGAIN TOGETHER after `match` (OnlineRematch.Together): its seat came from this phone's lobby group (the
        /// group's DUO / SQUAD search, its DUEL or its own match: LobbyOnline.GroupSeat) and a lobby group still holds
        /// this phone. A match played with others (a challenge, QUICK MATCH, a solo's search, also the one PLAY AGAIN starts
        /// in the lobby, a room) is PLAY AGAIN alone, whatever group the player is in when the results show.
        public static bool GroupsMatch(OnlineMatch match) =>
            match != null && match.Search != null && Online != null && ReferenceEquals(match.Search, Online.GroupSeat) && InLobbyGroup();

        /// PLAY AGAIN TOGETHER was pressed (App/NetarenaHooks.cs): the next lobby served starts again if this phone
        /// leads its group then.
        public static void AgainTogether() => again = true;

        static void OnChallengeTaken(Cloud c, string id, string name) => Online?.ChallengeTaken(c, id, name);

        static void OnCodeHeard(Cloud c, string kind, string code, string from) => Online?.CodeHeard(c, kind, code, from);

        static void OnOtherVersion(Cloud c, string kind, string code, string id, string name) =>
            Online?.OtherVersion(c, kind, code, id, name);

        static void OnChallengeLeft(Cloud c, string room, string name) => Online?.ChallengeLeft(c, room, name);

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Pump.Add(step);

        static void OnBackInLobby(Lobby l)
        {
            waiting = l;
            Pump.Add(step);                     // (once: Pump.Add keeps one of each)
        }

        /// Every frame (App's Pump): the lobby shown served once its controls are built, then the search side's Process.
        /// Allocates nothing (a lobby served and the Cloud heard once each).
        public static void Step(double delta)
        {
            FollowTheLobby();
            Online?.Process(delta);
        }

        /// The lobby served (null: none, or it left its panel).
        public static Lobby Served => served;

        static void FollowTheLobby()
        {
            if (waiting != null && waiting.MainUi != null)
            {
                Lobby l = waiting;
                waiting = null;
                Leave();
                served = l;
                l.RegisterCallback(detached);
                Online?.Serve(l);
            }
            if (served == null)
                return;
            if (served.panel != null)
                servedOnPanel = true;
            else if (servedOnPanel)
            {
                Leave();
                return;
            }
            if (heard == null && Services.TryGet(out Cloud c) && c != null)
            {
                heard = c;
                c.GroupChanged += groupChanged;
                served.OnGroupChanged();        // (_connect_net's call_deferred: a group from before this lobby)
            }
            if (again)
            {
                again = false;                  // (once, in the first lobby served after it: its group heard first)
                if (StartsTogether())
                    served.PressStart();        // (the leader's START again: the members' lobbies follow it)
            }
        }

        // PLAY AGAIN TOGETHER's START in the lobby served: this phone leads a lobby group of two or more, and its START
        // plays online (a LONE WOLF match, never a TRAINING GROUND one in its place)
        static bool StartsTogether()
        {
            if (heard == null || Online == null || Online.IsMember() || Online.InRoom() || !Services.TryGet(out GameState g) || g == null)
                return false;
            int n = Online.GroupPlayers();
            return n > 1 && LobbyRules.IsOnlineRoute(LobbyRules.StartRoute(g.Mode, g.TeamSize, GameState.TEAMS_ONLINE, n, g.Duel));
        }

        // cloud.group_changed -> lobby.on_group_changed
        static void OnGroupChanged()
        {
            if (served != null && served.MainUi != null)
                served.OnGroupChanged();
        }

        static void OnDetached(DetachFromPanelEvent e)
        {
            if (served != null && e.target == served)
                Leave();
        }

        // lobby_friends.gd _disconnect_net's group_changed: the lobby gone, the Cloud (which outlives it) no longer calls it
        static void Leave()
        {
            if (heard != null)
                heard.GroupChanged -= groupChanged;
            heard = null;
            served?.UnregisterCallback(detached);
            served = null;
            servedOnPanel = false;
        }

        /// Tests: the lobby let go and the lobby's hooks taken back (LobbyHooks.ResetForTests resets the rest); Install
        /// sets them again.
        public static void ResetForTests()
        {
            Leave();
            waiting = null;
            LobbyHooks.BackInLobby -= OnBackInLobby;
            CodeRelay.ChallengeTaken -= taken;
            CodeRelay.CodeHeard -= codeHeard;
            CodeRelay.ChallengeLeft -= challengeLeft;
            CodeRelay.OtherVersion -= otherVersion;
            OnlineRematch.GroupMatch = null;
            again = false;
            if (ReferenceEquals(LobbyHooks.Online, Online))
                LobbyHooks.Online = null;
            Pump.Remove(step);
        }
    }
}
