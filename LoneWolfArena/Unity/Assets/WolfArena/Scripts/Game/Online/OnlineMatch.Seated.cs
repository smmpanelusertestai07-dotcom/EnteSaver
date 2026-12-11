// matchmake lane: Assets/WolfArena/Scripts/Game/Online/OnlineMatch.Seated.cs, assembly WolfArena.Game (namespace
// WolfArena.Game.Online). The online match of a seat the lobby's search found (Searches.Hand: QUICK MATCH, DUO / SQUAD):
// TeamArenaNetEntry plays it with BeginSeated instead of a search of its own (OnlineMatch.Begin). The search goes on
// with the match: Leave gives the seat up through it ({leave: true}), a reconnect asks it again (MatchSearch.Again).
using System;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.Game.Online
{
    public sealed partial class OnlineMatch
    {
        /// Plays the seat `search` found in the lobby (Searches.TakeSeated) with the game's sockets: false, and nothing
        /// done, without one (null, or a search with no seat): the scene's own search then (Begin). ws:// to 127.0.0.1
        /// only from a local test server's seat, as Begin.
        public bool BeginSeated(MatchSearch search, INetFactory net) =>
            BeginSeated(search, net, ServerConfig.IsTestServer(ServerApi.BaseUrl()));

        /// BeginSeated with the local socket rule given (the tests').
        public bool BeginSeated(MatchSearch search, INetFactory net, bool allowLocalWs)
        {
            if (search == null || search.State != MatchSearchState.Seated || search.Seat == null)
                return false;
            if (State != OnlineMatchState.Idle) throw new InvalidOperationException("WolfArena: an OnlineMatch plays one match");
            Search = search;
            this.net = net ?? throw new ArgumentNullException(nameof(net));
            this.allowLocalWs = allowLocalWs;
            Mode = search.Seat.Mode;
            Session = GetComponent<MatchSession>();
            if (Session == null)
                Session = gameObject.AddComponent<MatchSession>();
            Search.Seated += OnSeated;
            Search.Failed += OnSearchFailed;
            State = OnlineMatchState.Searching;
            Debug.Log("WolfArena: online: the seat found in the lobby (mode " + Mode.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")");
            OnSeated(search.Seat);
            return true;
        }
    }
}
