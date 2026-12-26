// online lane: Assets/WolfArena/Scripts/Game/Online/OnlineMatch.cs, assembly WolfArena.Game (namespace WolfArena.Game.Online).
// An online team match on the match server, on the engine's side, from the seat to the end (design/MATCH_SERVER.txt
// TICKETS, MATCHMAKING, ROOM LIFECYCLE): the seat first (MatchSearch, Scripts/Server/MatchSearch.cs: wa-api's
// POST /v1/match/ticket through the game's signed ServerApi), then the match on it (MatchSession: the socket to the
// seat's url with its ticket, READY as soon as the player is in, the player's input, the capsules), and its end (the
// room ends the socket: a KICK, the match over, or the line lost). The Godot game has no such flow (its online team
// matches were phone to phone, team_arena_net.gd over the Cloud relay): this is the design's phone side, and
// TeamArenaNetEntry (App) runs it when the TeamArenaNet scene loads, as game.gd's arena_scene opens team_arena_net for
// an online team_match.
//
// HOW IT IS USED (the scene's entry; the tests):
//   Begin(api, net, mode)      a quick match of `mode` (MatchMode: Duo for a team of 2, Squad for 4: ModeFor), with
//                              this build's protocol and numbers (MatchProtocol.Proto, Numbers) and in the player's outfit
//                              (Searches.Outfit), as the lobby's searches ask: the first ask goes at once; the seat's socket
//                              comes from `net` (the game's INetFactory)
//   State                      Searching, Joining (the socket is being made, HELLO, no WELCOME yet), Playing, then Over
//                              (the socket ended: End, Kick) or Failed (the search failed: Err, the search's word)
//   Session                    the match as it is drawn (MatchSession: its Wish is the player's input, its Client the
//                              match as the phone knows it)
//   Leave()                    leaving for good: LEAVE in a match (in a match it counts as a quit), then the socket
//                              closes here (MatchSocket.Leave: End Closed; the room ends the slot on its side), and
//                              {leave: true} to wa-api (out of the queue and the seat)
//   Done                       told once, Over or Failed
// Open(game, flow, size) is the way in from the lobby: game.gd's team_match for an online team match, then the scene
// flow's goto_arena, which opens the TeamArenaNet scene (GameScenes.ArenaScene).
// ws:// to 127.0.0.1 (MatchSocket.AllowLocalWs) is allowed only when the game's server is itself on this machine
// (ServerConfig.IsTestServer of ServerApi.BaseUrl(): LW_SERVER_URL, read in the Editor and under dotnet only; never in a
// phone's build; without it ServerConfig.DeadUrl, where no seat comes from): the local match stack's seats
// (Goldens/Match/local_match.mjs) are ws://127.0.0.1.
// THE TICKET goes from the seat into MatchSession.Begin and nowhere else (it is a secret for its 120 s): the log has
// the seat's text without it (MatchSeat.ToString).
// The way back after a lost line or a host's restart is OnlineMatch.Reconnect.cs; after the app itself was closed,
// OnlineMatch.Resume.cs (the seat on disk without its ticket: Server/MatchResume.cs; the lobby's REJOINING MATCH...
// hands the seat found again to the scene: BeginResumed).
using System;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Net.Protocol.Match;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.Game.Online
{
    /// Where an online match is (OnlineMatch.State).
    public enum OnlineMatchState : byte
    {
        Idle = 0,               // not begun
        Searching = 1,          // asking wa-api for a seat
        Joining = 2,            // seated: the socket is being made, HELLO sent, no WELCOME yet
        Playing = 3,            // WELCOME came: the match is on (the lobby, the rounds)
        Over = 4,               // the socket ended (End, Kick), or the player left before a seat
        Failed = 5,             // no seat (Err: the search's word), or a seat whose socket could not be made
    }

    /// An online team match on the match server (see the file's head).
    public sealed partial class OnlineMatch : MonoBehaviour
    {
        INetFactory net;
        bool allowLocalWs;
        bool told;

        public OnlineMatchState State { get; private set; }
        /// The search for the seat (null before Begin).
        public MatchSearch Search { get; private set; }
        /// The match drawn (null before Begin): on this object.
        public MatchSession Session { get; private set; }
        /// The mode asked for (MatchMode).
        public int Mode { get; private set; }
        /// Why it failed: the search's word (wa-api's err, or "net"), or "connect" (the seat's socket was not made).
        public string Err { get; private set; } = "";
        /// How the socket ended (Over), and the room's KICK reason when it was a KICK.
        public MatchSocketEnd End { get; private set; }
        public MatchKick Kick { get; private set; }
        /// The player left (Leave).
        public bool Left { get; private set; }

        /// Told once: Over or Failed.
        public event Action<OnlineMatch> Done;

        /// Into an online team match of teams of `size` (2 or 4), as the lobby goes into one: game.gd's team_match
        /// {size, online, mode_id}, then goto_arena (SceneFlow opens TeamArenaNet for it: GameScenes.ArenaScene).
        public static void Open(GameState game, ISceneFlow flow, int size)
        {
            if (game == null) throw new ArgumentNullException(nameof(game));
            if (flow == null) throw new ArgumentNullException(nameof(flow));
            var teamMatch = new GDict();
            teamMatch["size"] = size >= 4 ? 4L : 2L;
            teamMatch["online"] = true;
            teamMatch["mode_id"] = size >= 4 ? "squad" : "duo";
            game.TeamMatch = teamMatch;
            flow.GotoArena();
        }

        /// The quick match mode for game.gd's team_match (GameState.TeamMatch): SQUAD for teams of 4, else DUO.
        public static int ModeFor(GDict teamMatch)
        {
            long size = teamMatch != null ? GV.Int(teamMatch.Get("size", 2L)) : 2L;
            return size >= 4 ? (int)MatchMode.Squad : (int)MatchMode.Duo;
        }

        /// A quick match of `mode` through the game's ServerApi; ws:// to 127.0.0.1 only from a local test server's seat.
        public void Begin(ServerApi api, INetFactory net, int mode)
        {
            if (api == null) throw new ArgumentNullException(nameof(api));
            Begin(new MatchSearch(api), net, mode, ServerConfig.IsTestServer(ServerApi.BaseUrl()));
        }

        /// A quick match of `mode` whose asks go through `search` (Begin's own: the game's ServerApi).
        public void Begin(MatchSearch search, INetFactory net, int mode, bool allowLocalWs)
        {
            if (State != OnlineMatchState.Idle) throw new InvalidOperationException("WolfArena: an OnlineMatch plays one match");
            Search = search ?? throw new ArgumentNullException(nameof(search));
            this.net = net ?? throw new ArgumentNullException(nameof(net));
            this.allowLocalWs = allowLocalWs;
            Mode = mode;
            Session = GetComponent<MatchSession>();
            if (Session == null)
                Session = gameObject.AddComponent<MatchSession>();
            Search.Seated += OnSeated;
            Search.Failed += OnSearchFailed;
            State = OnlineMatchState.Searching;
            Debug.Log("WolfArena: online: asking for a seat (mode " + mode.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")");
            Search.Quick(mode, MatchProtocol.Proto, MatchProtocol.Numbers, null, Searches.Outfit(Services.TryGet(out GameState game) ? game : null));
        }

        /// Leaving for good (the file's head). Before a seat: the match is Over at once.
        public void Leave()
        {
            if (State == OnlineMatchState.Idle || State == OnlineMatchState.Over || State == OnlineMatchState.Failed)
                return;
            Left = true;
            ClearSeat();                        // (out for good: no way back after a restart either)
            Search.Leave();
            if (State == OnlineMatchState.Searching)
            {
                Finish(OnlineMatchState.Over);
                return;
            }
            Session.Leave();                 // LEAVE, then the socket closes here (End Closed): Over at the next Step
        }

        void Update() => Step(Time.unscaledDeltaTime);

        /// One frame of `delta` seconds (Update's real time): the search's next ask, then the socket's end.
        public void Step(double delta)
        {
            if (FinishPending())
                return;                         // (a rejoin lost before its seat: OnlineMatch.Resume.cs)
            if (State == OnlineMatchState.Searching)
            {
                Search.Process(delta);
                return;
            }
            if (State != OnlineMatchState.Joining && State != OnlineMatchState.Playing)
                return;
            MatchClient client = Session.Client;
            if (State == OnlineMatchState.Joining && client.View.HasWelcome)
                State = OnlineMatchState.Playing;
            KeepSeat(client, delta);
            if (client.Socket.State == MatchSocketState.Closed)
            {
                End = client.Socket.End;
                Kick = client.Socket.Kick;
                Debug.Log("WolfArena: online: the match socket ended: " + End + (End == MatchSocketEnd.Kicked ? " (" + Kick + ")" : ""));
                Finish(OnlineMatchState.Over);
            }
        }

        void OnSeated(MatchSeat seat)
        {
            if (State != OnlineMatchState.Searching || !ResumedSeat(seat))
                return;
            Debug.Log("WolfArena: online: " + seat);
            Session.AllowLocalWs = allowLocalWs;
            MatchConnect made = Session.Begin(net, seat.Url, seat.Ticket);
            if (made != MatchConnect.Ok)
            {
                Err = "connect";
                Debug.LogWarning("WolfArena: online: the match socket was not made: " + made);
                Search.Leave();
                Finish(OnlineMatchState.Failed);
                return;
            }
            Session.Ready(true);                // the scene is up: READY goes in the room's LOBBY
            State = OnlineMatchState.Joining;
            SaveSeat(seat);
        }

        void OnSearchFailed(string err)
        {
            if (State != OnlineMatchState.Searching)
                return;
            Err = err;
            Debug.LogWarning("WolfArena: online: no seat: " + err);
            Finish(OnlineMatchState.Failed);
        }

        void Finish(OnlineMatchState state)
        {
            State = state;
            if (OverForGood)
                ClearSeat();
            if (told)
                return;
            told = true;
            Done?.Invoke(this);
        }

        void OnDestroy()
        {
            // the scene ends: a search still asking stops here (the socket is MatchSession's: it closes it)
            if (State == OnlineMatchState.Searching)
                Search.Leave();
        }
    }
}
