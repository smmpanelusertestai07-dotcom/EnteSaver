// MONSOON BAY against real players, the search for a seat (no Godot source): QUICK MATCH's search (QuickSearch) for the match
// server's mode of up to twenty on their own, on the big map alone. The match server begins a match at once with enough
// people, with fewer after a minute, and says "few" when even those did not come (server/match/src/core/matchmaker.js _formBay).
// So the player always has a way on: the match against bots is offered after OFFER_S and whenever the search ended.
using System;
using WolfArena.Core;
using WolfArena.Core.Rules.Bay;
using WolfArena.Net.Protocol.Match;
using WolfArena.Server;

namespace WolfArena.Game.Online
{
    public sealed class BaySearch : QuickSearch
    {
        /// s searched before the match against bots is offered beside the search, and so long without any answer of the match server.
        public const double OFFER_S = 20.0, OFFER_ALONE_S = 6.0;
        /// The match server's word for too few people within its minute.
        public const string FEW = "few";

        public BaySearch(MatchSearch search) : base(search, MatchMode.Br, BayOnline.MAPS)
        {
        }

        /// How many wait for a match there, this player too, as the match server said last; 0 before its first answer.
        public int Waiting => Search.Lobby.Get("waiting") is object n && GV.IsNum(n) ? (int)Math.Clamp(GV.Int(n), 1L, BayOnline.PLACES) : 0;

        /// Whether the match against bots is offered beside the search now.
        public bool OffersBots => Searching && Elapsed >= (Search.Lobby.IsEmpty() ? OFFER_ALONE_S : OFFER_S);

        /// Why the search ended without a seat (Search.Err; FEW too for a seat in another match, which went back).
        public string Why => Search.Err.Length != 0 ? Search.Err : FEW;

        // a match server that has not got the big map open seats this ask in the hall
        protected override bool Takes(MatchSeat seat) => seat.Mode == (int)MatchMode.Br && seat.Map == BayOnline.MAP;
    }
}
