// search lane (24 Dec): Assets/WolfArena/Scripts/Game/Online/SearchBehind.cs, assembly WolfArena.Game (no engine call in it).
// WARM UP WITH A BOT, THE SEARCH GOES ON (new in Unity: Tools/ported_from/unity_only.txt). While a QUICK MATCH searches, the
// player plays an ordinary practice match against one bot on this phone. This is the search in that time: it takes the
// running QuickSearch out of the lobby's hands as the warm-up begins (Take), goes on asking the match server for the same
// seat (Process), and gives the search back to the next lobby (GiveBack) or its seat to the match's scene (TakeSeat). One
// owner at any moment: the lobby's search side (UI/Screens/Search/LobbyOnline.WarmUp.cs) hands it over and takes it back in
// one call each, and no second search runs beside it. What the player sees of it is UI/Screens/Search/WarmUpScene.cs's.
using System;
using WolfArena.Server;

namespace WolfArena.Game.Online
{
    /// What the search behind a warm-up does.
    public enum BehindState : byte
    {
        /// No warm-up is on.
        Off,
        /// The search goes on.
        Searching,
        /// A seat came: it waits for OPPONENT FOUND and its count, or for the scene that is on its way.
        Found,
        /// The search is over without a seat (STOP SEARCHING, an error, a match begun another way): the warm-up goes on.
        Stopped,
    }

    /// The search behind a warm-up (the file's head).
    public sealed class SearchBehind
    {
        /// The plate offers the warm-up once the search is this old (at once to a player who never finished a match against
        /// people: Searches.NeverMetPeople).
        public const double OFFER_S = 8.0;
        /// Behind a match the search asks this often (the lobby's asks as often as the match server says: 2 s). The server
        /// forgets a waiting player it has not heard for 10 s.
        public const double ASK_S = 4.0;
        /// OPPONENT FOUND counts 3, 2, 1 before the real match's card.
        public const double COUNT_S = 3.0;
        /// How long SEARCH STOPPED stands in the match.
        public const double STOPPED_S = 6.0;
        /// The warm-up's bot is NORMAL at the most (a player's own EASY stays EASY): what a practice match has by default.
        public const long BOT_LEVEL_MAX = 1;

        // the search asks once its wait is over but for a rounding error (MatchSearch): the time left to its ask is compared with
        // this much to spare
        const double SPARE_S = 0.001;

        public const string SEARCHING_TEXT = "SEARCHING ";
        public const string STOPPED_TEXT = "SEARCH STOPPED";

        readonly Action<QuickSearch> onFound, onFailed;
        QuickSearch quick;
        MatchSearch ended;              // the search that failed: the next lobby says why (TakeEnded)
        int matches;                    // the matches begun in this warm-up
        bool next;                      // the match that loads now is one of them (its card said so: CardUp)
        double sinceAskS;               // since the last ask went
        double heldS;                   // the frames' time the search has not been told yet (Process)
        int asks;                       // the search's asks at the last look, and its q: a new one began ASK_S anew
        string q = "";
        double saidS;                   // SEARCH STOPPED has stood so long
        long lineS = -1;                // the whole second `line` says
        string line = "";

        public SearchBehind()
        {
            onFound = _ => State = BehindState.Found;
            onFailed = OnFailed;
        }

        public BehindState State { get; private set; }

        /// A warm-up is on: from WARM UP WITH A BOT until a lobby shows or the real match loads.
        public bool On => State != BehindState.Off;

        /// The search goes on behind the match.
        public bool Searching => State == BehindState.Searching;

        /// The seconds searched, the lobby's counted in (the plate's clock and the line's are one).
        public double Elapsed => quick != null ? quick.Elapsed : 0.0;

        /// The seat that came (Found), else null.
        public MatchSeat Seat => State == BehindState.Found && quick != null ? quick.Search.Seat : null;

        /// What the match's small line says: SEARCHING 0:42, SEARCH STOPPED for STOPPED_S (LineSeen), else nothing. The same
        /// text object until the next second.
        public string Line => State == BehindState.Searching ? line
            : State == BehindState.Stopped && saidS < STOPPED_S ? STOPPED_TEXT : "";

        /// The bot's level in a warm-up for the player's own setting (0 EASY, 1 NORMAL, 2 HARD).
        public static long BotLevel(long setting) => Math.Min(setting, BOT_LEVEL_MAX);

        // ------------------------------------------------------------------------------------- the hand-over

        /// The warm-up begins: the running search is this one's from now on (one that is not running: nothing).
        public void Take(QuickSearch search)
        {
            if (search == null || !search.Searching)
                return;
            End();
            quick = search;
            quick.Found += onFound;
            quick.Failed += onFailed;
            State = BehindState.Searching;
            matches = 0;
            next = false;
            sinceAskS = 0.0;
            heldS = 0.0;
            asks = quick.Search.Asks;
            q = quick.Search.Q;
            lineS = -1;
            Words();
        }

        /// A lobby shows again: the search as it runs, its clock and its place in the server's queue kept (null: none runs).
        /// The warm-up is over.
        public QuickSearch GiveBack()
        {
            QuickSearch s = State == BehindState.Searching ? quick : null;
            if (s != null)
            {
                Let();
                next = false;
            }
            return s;
        }

        /// The seat that came, for the match's scene, once (null: none). The warm-up is over.
        public MatchSearch TakeSeat()
        {
            MatchSearch s = State == BehindState.Found ? quick.Search : null;
            if (s != null)
            {
                Let();
                next = false;
            }
            return s;
        }

        /// The search that failed, once: the lobby after the warm-up says why (null: none, or the player stopped it).
        public MatchSearch TakeEnded()
        {
            MatchSearch s = ended;
            ended = null;
            return s;
        }

        /// STOP SEARCHING, or a match begun another way: out of the match server's queue. The warm-up goes on.
        public void Stop()
        {
            if (State != BehindState.Searching)
                return;
            QuickSearch s = quick;
            Let();
            s.Stop();
            State = BehindState.Stopped;
            saidS = 0.0;
        }

        /// The warm-up is over: what nobody took is given up on the server too (a search still running, a seat).
        public void End()
        {
            QuickSearch s = quick;
            BehindState was = State;
            Let();
            ended = null;
            next = false;
            if (was == BehindState.Searching)
                s.Stop();
            else if (was == BehindState.Found)
                s.Search.Leave();
        }

        // this one has no search any more, and no warm-up is on
        void Let()
        {
            if (quick != null)
            {
                quick.Found -= onFound;
                quick.Failed -= onFailed;
                quick = null;
            }
            State = BehindState.Off;
        }

        void OnFailed(QuickSearch s)
        {
            Let();
            ended = s.Search;
            State = BehindState.Stopped;
            saidS = 0.0;
        }

        // ------------------------------------------------------------------------------------- the match over it

        /// Whether a match against the bot that loads now is a warm-up, which counts for nothing. The one WARM UP WITH A BOT
        /// loads always is; the ones after it (PLAY AGAIN on its results) only while the search goes on: after SEARCH STOPPED
        /// they are practice matches like any other.
        bool Next => next || (State != BehindState.Off && !(State == BehindState.Stopped && matches > 0));

        /// A match's card goes up (Loading): whether it loads a warm-up. What the card says stays so for its match, also when the
        /// search ends under it.
        public bool CardUp()
        {
            next = Next;
            return next;
        }

        /// The match is being built (once a match): whether it is a warm-up.
        public bool BeginMatch()
        {
            bool warm = Next;
            next = false;
            if (warm)
                matches++;
            return warm;
        }

        /// The line was in sight for a frame of `delta` seconds: SEARCH STOPPED goes after STOPPED_S of them.
        public void LineSeen(double delta)
        {
            if (State == BehindState.Stopped && saidS < STOPPED_S)
                saidS += Math.Min(delta, 0.25);         // (a long frame, the app back from the background: it was not seen meanwhile)
        }

        // ------------------------------------------------------------------------------------- every frame

        /// The search's frame: its clock, and its next ask ASK_S after the one before. The match server's wait answer asks for
        /// the next ask sooner (retry_ms): the frames' time is held back from the search until ASK_S are over. An answer that
        /// failed on the way is asked again as soon as the search itself would (MatchSearch's own waits). Allocates nothing but
        /// for an ask and a new second's words.
        public void Process(double delta)
        {
            if (State != BehindState.Searching)
                return;
            if (quick.Held)
                quick.AnswerWaiting(false);             // (it waited for an answer in the lobby: nobody answers in a match)
            MatchSearch s = quick.Search;
            if (s.Asks != asks || !ReferenceEquals(s.Q, q))
            {
                asks = s.Asks;
                q = s.Q;
                sinceAskS = 0.0;
            }
            sinceAskS += delta;
            heldS += delta;
            bool early = s.State == MatchSearchState.Waiting && s.Err.Length == 0 && s.WaitS <= heldS + SPARE_S
                && sinceAskS < ASK_S - SPARE_S;
            double told = early ? 0.0 : heldS;
            if (!early)
                heldS = 0.0;
            quick.Process(delta, told);
            if (State == BehindState.Searching)
                Words();
        }

        void Words()
        {
            long s = (long)Math.Max(Elapsed, 0.0);
            if (s == lineS)
                return;
            lineS = s;
            line = SEARCHING_TEXT + Searches.ClockText(s);
        }
    }
}
