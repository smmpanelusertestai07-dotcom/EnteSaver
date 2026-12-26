// MONSOON BAY against real players, the lobby's side of it (no Godot source: Tools/ported_from/unity_only.txt). While the
// server says that it is open (ServerApi.BayOpen), the mode page's MONSOON BAY searches for a seat on the big map (BaySearch):
// the search tab counts who waits, n OF 20, and after a while the plate under it offers the match against bots (WarmUpOffer).
// A search that ends without a match always offers that one too: nobody stands before a closed door. Everybody plays alone there: a
// team's leader is told so first. Closed, MONSOON BAY is the match against bots at once, as Lobby.StartBay starts it.
using System;
using WolfArena.Core;
using WolfArena.Game.Bay;
using WolfArena.Game.Online;
using WolfArena.Net.Protocol;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// <summary>What the lobby asks of its online half about MONSOON BAY (LobbyHooks.Online, where it has it).</summary>
    public interface IBayOnline
    {
        /// <summary>Whether MONSOON BAY looks for real players now.</summary>
        bool BayOpen { get; }

        /// <summary>MONSOON BAY was tapped and nothing on this phone stands in its way: the search for real players.</summary>
        void StartBay(Lobby lobby);
    }

    public sealed partial class LobbyOnline : IBayOnline
    {
        public const string BOTS_NOW = "PLAY WITH BOTS NOW";
        public const string OR_WAIT = "OR WAIT FOR REAL PLAYERS";
        public const string FEW_TEXT = "There are not enough real players right now. Do you want to play against bots?";
        public const string ALONE_TEXT = "Everybody plays alone in MONSOON BAY. Your team stays in the lobby.";
        public const string NOBODY_THERE = "Your setting DUEL CHALLENGES FROM is NOBODY, so you meet no other players. Do you want to play against bots?";

        BaySearch bay;
        Action<QuickSearch> onBayFound, onBayFailed;

        /// The search for MONSOON BAY (null before the first, and after its seat went to the match).
        public BaySearch Bay => bay;

        static string BayTitle => LobbyRules.BAY_WAY.text;

        bool BaySearching => bay != null && bay.Searching;

        /// (A version the server takes no more plays there against bots, as while it is closed.)
        public bool BayOpen => Services.TryGet(out ServerApi api) && api.BayOpen() && !api.UpdateNeeded();

        void IBayOnline.StartBay(Lobby l) => StartBay(SearchSide(l));

        /// MONSOON BAY for the lobby `l`: a team's leader is told first that everybody plays alone there.
        public void StartBay(ISearchLobby l)
        {
            Attach(l);
            if (GroupPlayers() > 1)
                l?.Dialogs?.Confirm(BayTitle, ALONE_TEXT, LobbyRules.PLAY, SearchBay);
            else
                SearchBay();
        }

        void SearchBay()
        {
            if (lobby == null || lobby.StartDisabled || SearchKind().Length != 0)
                return;
            var game = Game;
            if (game != null)
                game.TeamMatch = new GDict();
            if (bay == null)
            {
                MatchSearch s = newSearch();
                if (s == null)
                {
                    OfferBots(lobby, ServerApi.CLOSED_TEXT);
                    return;
                }
                onBayFound = onBayFound ?? (q => OnFound(q.Search));
                onBayFailed = onBayFailed ?? (q => OnFailed(q.Search, BayTitle));
                bay = new BaySearch(s);
                bay.Found += onBayFound;
                bay.Failed += onBayFailed;
            }
            bay.Start(game);
            lobby.UpdateStartGate();
        }

        // Its frame. It stops, as a QUICK MATCH's does, when a match began another way; also when the player became a member of a
        // team (its leader picks what they play) or a room's.
        void ProcessBay(Cloud c, double delta)
        {
            if (!BaySearching)
                return;
            if ((c != null && c.InSession) || IsMember() || RoomBusy())
            {
                bay.Stop();
                return;
            }
            bay.AnswerWaiting(AnswerOut(c));
            bay.Process(delta);
        }

        /// Whether the search plate offers the match against bots now. Allocates nothing.
        public bool OffersBots => bay != null && !bay.Held && bay.OffersBots && lobby != null && !lobby.StartDisabled && lobby.Uncovered;

        /// PLAY WITH BOTS NOW: the search stops, the match against bots starts.
        public void PlayWithBots()
        {
            bay?.Cancel();
            ISearchLobby l = lobby;
            if (l == null || l.StartDisabled)
                return;
            string why = Services.TryGet(out ServerApi api) ? api.LocalMatchWhy() : "";
            if (why.Length != 0)
            {
                l.Dialogs?.Notice(ServerApi.PAID_MATCH_TITLE, why);
                return;
            }
            var game = Game;
            if (game != null)
                game.Practice = false;
            BayStart.Go();
            l.LoadMatch(false);
        }

        void OfferBots(ISearchLobby l, string why) => l.Dialogs?.Confirm(BayTitle, why, BOTS_NOW, PlayWithBots);

        // why the search for MONSOON BAY ended without a match, with the way on
        void SayNoMatch(ISearchLobby l)
        {
            string why = bay.Why;
            OfferBots(l, string.Equals(why, BaySearch.FEW, StringComparison.Ordinal) ? FEW_TEXT
                : string.Equals(why, "nobody", StringComparison.Ordinal) ? NOBODY_THERE : Searches.FailText(why));
        }

        // its search is the match's now
        void LetBay()
        {
            if (bay == null)
                return;
            bay.Found -= onBayFound;
            bay.Failed -= onBayFailed;
            bay = null;
        }
    }
}
