// pmatch lane: Assets/WolfArena/Scripts/Game/Online/OnlineCurtain.cs, assembly WolfArena.Game (namespace WolfArena.Game.Online).
// The cover over an online match until there is something to see. The match's scene is up before the match is: the socket is
// still being made, the room's first messages are on their way, the player's model is not there. Without a cover that was half
// a second of an empty gate, then a picture in which he stood with spread arms and no gun. The page before it (the match card,
// UI's Loading) goes with its scene, so the cover belongs to the match: that same page again, its percent going on with what has
// come (Reached), over the HUD too (the app draws it: Show, App's OnlineScreens.Cover).
// THE SCENE'S OWN SEARCH (no seat was handed to it: OnlineMatch.Begin) is under it too, for as long as the player wants it: what
// the lobby's search shows (MATCHING..., the time, an X that leaves it), and with the seat the join.
// WHEN THE JOIN'S GOES, by itself:
//   - once the room's WELCOME, ROSTER, ROUND and the first YOUR STATE are read (MatchView) and the player's own body has been
//     drawn in his outfit (OnlineFighters.OwnReady); the other bodies and the guns' files, made one a frame behind it, may take
//     REST_S longer (AllMade): their long frames are not seen either. But not in a fight (on already as the app is opened again in
//     the middle of a round, or begun meanwhile): there he is shot at, so it goes with his own body, the rest made before his eyes;
//   - DRESS_S after the room's words at the latest, whatever the bodies do (the round's PREP runs behind it, 10 or 15 s);
//   - LIMIT_S after the seat was there at the latest, whatever comes (a socket that never opens is given up after 10 s:
//     MatchSocket.ConnectWaitMs);
//   - at once when the line is lost or the match ends before it began: RECONNECTING..., its count and the end's words
//     (OnlineEnd) are the HUD's; and when the player presses back (Drop: App's NetarenaHooks.Back; before the WELCOME back
//     leaves the match, and the cover stays until the scene goes);
// and it never comes back in this match (a line lost later, a new round: the match goes on under the HUD's own words).
// Nothing here is allocated per frame.
using System;
using UnityEngine;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Game.Online
{
    /// What covers the match's picture now (OnlineCurtain.Now).
    public enum OnlineCover : byte
    {
        None = 0,           // nothing: the match is seen
        Loading = 1,        // the join (LOADING...)
        Search = 2,         // the scene's own search for a seat (MATCHING..., the time, an X)
    }

    /// The cover over an online match until there is something to see (see the file's head). After OnlineFighters, so that it goes
    /// in the very frame whose picture is right.
    [DefaultExecutionOrder(30)]
    public sealed class OnlineCurtain : MonoBehaviour
    {
        /// The longest from the seat on, in s.
        public const double LIMIT_S = 12.0;
        /// The longest from the room's words on (WELCOME, ROSTER, ROUND, YOUR STATE), in s: the player's own model did not come.
        public const double DRESS_S = 3.0;
        /// The other bodies and the guns' files may take this much of it, in s.
        public const double REST_S = 1.5;
        /// A longer frame counts as this one, in s: the scene's first are as long as its loading, and one after the app was in the
        /// background as long as it was away.
        public const double LONGEST_FRAME_S = 0.5;

        /// The match (its state, its session's view).
        public OnlineMatch Match;
        /// The bodies (null: none to wait for).
        public OnlineFighters Fighters;
        /// The match's end (null: only the match's own state is asked).
        public OnlineEnd End;
        /// Draws the cover, or takes it away: told each time Now changes.
        public Action<OnlineCover> Show;

        bool gone;                  // the match was seen once: no cover any more
        double sinceSeat = -1.0, sinceWords = -1.0;     // s (below 0: not yet)

        /// What covers the match now.
        public OnlineCover Now { get; private set; }

        /// The cover has gone for good.
        public bool Gone => gone;

        /// How far the join is: 0 the seat, 1 the server said who the player is (WELCOME), 2 the room's first words are all read, 3 his
        /// own body stands there too. The cover's page shows it (Loading.COVER_STEPS).
        public int Reached { get; private set; }

        void Update() => Step(Time.unscaledDeltaTime);

        /// One frame of `delta` s of real time (Update's; as the scene opens once by hand, so that the cover is in its first
        /// picture): see the file's head.
        public void Step(double delta)
        {
            if (gone || Match == null)
                return;
            switch (Match.State)
            {
                case OnlineMatchState.Idle:
                    return;
                case OnlineMatchState.Searching:
                    Set(OnlineCover.Search);
                    return;
                case OnlineMatchState.Joining:
                case OnlineMatchState.Playing:
                    break;
                default:
                    if (!Match.Left)
                    {
                        Drop();             // (the line lost, no seat, a kick: the HUD says it)
                        return;
                    }
                    break;                  // (the player left while it was up: the scene goes, there is nothing to see)
            }
            if (End != null && End.Kind != OnlineEndKind.None && End.Kind != OnlineEndKind.Left)
            {
                Drop();
                return;
            }
            Set(OnlineCover.Loading);
            delta = Math.Min(delta, LONGEST_FRAME_S);
            sinceSeat = sinceSeat < 0 ? 0 : sinceSeat + delta;
            if (Heard())
                sinceWords = sinceWords < 0 ? 0 : sinceWords + delta;
            Reached = sinceWords < 0 ? Client?.View != null && Client.View.HasWelcome ? 1 : 0 : Fighters == null || Fighters.OwnReady ? 3 : 2;
            if (Seen() || sinceWords >= DRESS_S || sinceSeat >= LIMIT_S)
                Drop();
        }

        /// The match is shown from now on, whatever is still missing (the player pressed back).
        public void Drop()
        {
            gone = true;
            enabled = false;                    // (nothing more to do in this match)
            Set(OnlineCover.None);
        }

        MatchClient Client => Match.Session != null ? Match.Session.Client : null;

        // the room's first words are all read: who the player is, who else is there and what they wear, the round, where he is
        bool Heard()
        {
            MatchClient client = Client;
            MatchView v = client != null ? client.View : null;
            return v != null && v.HasWelcome && v.HasRound && client.Own.Has && v.TryGetPlayer(v.Slot, out _);
        }

        // ... and the picture is right: his body as he is, and the others made (or no more waited for)
        bool Seen() => sinceWords >= 0
            && (Fighters == null || (Fighters.OwnReady && (Fighters.AllMade || sinceWords >= REST_S || Fighting())));

        // the round's fight is on
        bool Fighting()
        {
            MatchClient client = Client;
            return client != null && client.View.HasRound && client.View.Phase == MatchPhase.Fight;
        }

        void Set(OnlineCover cover)
        {
            if (Now == cover)
                return;
            Now = cover;
            Show?.Invoke(cover);
        }
    }
}
