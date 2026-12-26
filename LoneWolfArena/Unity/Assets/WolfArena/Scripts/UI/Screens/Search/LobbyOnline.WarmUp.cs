// search lane (24 Dec): Assets/WolfArena/Scripts/UI/Screens/Search/LobbyOnline.WarmUp.cs, assembly WolfArena.UI.
// WARM UP WITH A BOT, THE SEARCH GOES ON (new in Unity: Tools/ported_from/unity_only.txt), the lobby's side of it: when the
// search plate offers it (WarmUpOffer draws the button), what its tap does (an ordinary practice match loads and the
// running QUICK MATCH goes to SearchBehind), the search's frame while no lobby holds it, and what the next lobby gets back:
// the search with its clock, the seat that came on the way, or why the search ended. A seat goes to the match's scene by
// the same steps from here, from the warm-up's scene (WarmUpScene) and from a lobby that searched by itself (ToTheMatch).
using System;
using WolfArena.Core;
using WolfArena.Game.Online;
using WolfArena.Net.Protocol;
using WolfArena.Net.Protocol.Match;
using WolfArena.Server;

namespace WolfArena.UI
{
    public sealed partial class LobbyOnline
    {
        /// The search behind a warm-up (Off: none is on).
        public SearchBehind Behind { get; } = new SearchBehind();

        /// Whether the app is on its way to another scene (App/MatchmakeHooks.cs: SceneFlow.OnItsWay; null: never). A seat that
        /// comes meanwhile waits for that scene.
        public Func<bool> SceneOnItsWay;

        /// The search whose seat went to a match last (Searches.Hand) when it was this phone's own QUICK MATCH, from the lobby
        /// or from a warm-up; null when it was a DUO / SQUAD search's. (Another seat, a challenge's or a room's, is another search.) A
        /// match of it that never began is searched again (App/NetarenaHooks.cs).
        public MatchSearch QuickSeat { get; private set; }

        bool newToPeople;                // the player whose search began never finished a match against people
        WarmUpOffer offer;               // the offer on the lobby's search plate (null: no lobby, or one without a plate)

        /// Whether the search plate offers the warm-up: a QUICK MATCH of this lobby searches (never a group's search, a room, a
        /// challenge), nothing is open over the lobby (its first start's name box comes first) and nothing loads; from
        /// SearchBehind.OFFER_S on, at once for a player who never finished a match against people. Allocates nothing.
        public bool OffersWarmUp => quick != null && quick.Searching && !quick.Held && (newToPeople || quick.Elapsed >= SearchBehind.OFFER_S)
            && lobby != null && !lobby.StartDisabled && lobby.Uncovered;

        /// WARM UP WITH A BOT was tapped: the practice match against the bot loads as START loads it, and the search goes on
        /// behind it. Nothing changes when no match may load on this phone now (a paid match holds it: its notice is up).
        public void WarmUp()
        {
            if (!OffersWarmUp)
                return;
            ISearchLobby l = lobby;
            var game = Game;
            if (game != null)
            {
                game.Practice = false;
                game.TeamMatch = new GDict();
            }
            QuickSearch q = quick;
            LetQuick();
            Behind.Take(q);
            l.LoadMatch(false);
            if (!l.StartDisabled)
                TakeBack();
        }

        /// The search's frame behind a warm-up. It stops as a lobby's does when a match began another way or the player is in a
        /// group or a room now. An invite or a challenge that still waited as the lobby went is answered no, as one that comes in
        /// a match is (Cloud): nobody can answer it there, and it would hold the search. A seat that comes while the warm-up's own card
        /// is still up over the lobby loads the real match there, its card in the warm-up's place.
        void ProcessBehind(Cloud c, double delta)
        {
            if (!Behind.On)
                return;
            if (Behind.Searching)
            {
                if ((c != null && (c.InSession || c.InGroup())) || RoomBusy())
                    Behind.Stop();
                else
                {
                    if (lobby == null && c != null && c.AnswerWaiting())
                    {
                        c.Answer(false);
                        c.AnswerGroupInvite(false);
                    }
                    Behind.Process(delta);
                }
            }
            if (Behind.State == BehindState.Found && lobby != null && lobby.StartDisabled && !lobby.Leaving && !OnItsWay())
                PlayFromLobby();
        }

        internal bool OnItsWay() => SceneOnItsWay != null && SceneOnItsWay();

        /// A lobby shows again (NewLobby), or no warm-up loaded after all: the search is the lobby's as if it had never been away,
        /// a seat that came on the way loads its match from here, and a search that failed says why.
        void TakeBack()
        {
            if (!Behind.On)
                return;
            QuickSearch q = Behind.GiveBack();
            if (q != null)
            {
                LetQuick();
                quick = q;
                quick.Found += onQuickFound;
                quick.Failed += onQuickFailed;
                return;
            }
            if (Behind.State == BehindState.Found)
            {
                PlayFromLobby();
                return;
            }
            MatchSearch failed = Behind.TakeEnded();
            Behind.End();
            if (failed != null)
                OnFailed(failed, QuickSearch.TITLE);
        }

        void PlayFromLobby()
        {
            MatchSearch s = Behind.TakeSeat();
            if (s == null)
                return;
            ToTheMatch(s);
            UiKit.Play("match_found", FOUND_DB);
            matchLoading = true;
            lobby.LoadMatch(true);
        }

        /// OPPONENT FOUND has counted down over the warm-up (WarmUpScene): its seat goes to the match's scene, which that scene's
        /// match card opens. False when there is no seat.
        public bool PlaySeat()
        {
            MatchSearch s = Behind.TakeSeat();
            if (s == null)
                return false;
            ToTheMatch(s);
            var game = Game;
            if (game != null)
                game.Online = true;
            return true;
        }

        // LobbyFriends._on_net_session for the match server's seat, the same for every search: the online team match
        // (Searches.SeatMatch) and the seat handed to the TeamArenaNet scene, which the match card opens (LoadMatch(true))
        void ToTheMatch(MatchSearch s, bool groups = false)
        {
            var game = Game;
            if (game != null)
            {
                game.TeamMatch = Searches.SeatMatch(s.Seat, game.CleanName(s.Seat.Vs));     // (the card's VS <NAME>)
                game.RoomRules = new GDict();           // (Game.room_rules: a quick match's are none)
            }
            GroupSeat = groups ? s : null;
            QuickSeat = s.Seat.Mode == (int)MatchMode.Solo ? s : null;
            Searches.Hand(s);
        }

        // the QUICK MATCH search is not this lobby's any more (the match's, or SearchBehind's)
        void LetQuick()
        {
            if (quick == null)
                return;
            quick.Found -= onQuickFound;
            quick.Failed -= onQuickFailed;
            quick = null;
        }
    }
}
