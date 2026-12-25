// netarena lane: Assets/WolfArena/Scripts/Game/Online/OnlineEnd.cs, assembly WolfArena.Game (namespace WolfArena.Game.Online).
// The end of an online match on the match server and the ways back: what arena.gd and team_arena_net.gd do once the
// session ends (_on_net_ended, _end_as_ended, _process's END: the results after results_delay, or back to the lobby
// 2.6 s after the words of a match called off), with the room's own ends (design/MATCH_SERVER.txt KICK, RESULT,
// RECONNECT, TICKETS).
// WHO TELLS THE END: OnlineMatch.HoldEnd (NetarenaHooks, when the match's screens are attached) keeps OnlineMatch's
// Done from being told as the socket ends (TeamArenaNetEntry would go back after its OVER_S), and each frame (after
// OnlineMatch's own) this:
//   - runs the way back of a lost line (OnlineMatch.StepRejoin: the same seat's ticket within the room's 30 s, a fresh
//     one from wa-api when the room refuses it; the HUD's RECONNECTING... meanwhile);
//   - once the match is over for good, says what ended it (Kind: KindOf) as the Godot game says it, records it as
//     arena.gd does, and goes on: the results (a RESULT read: the room decided it, or the other side left), back to the
//     lobby after the words (a match called off, the line lost for good, the room's refusals), or Done told at once
//     (the player left, no seat: TeamArenaNetEntry goes back its own way).
// THE ENDS (Kind), the words (OnlineArenaView's HUD) and the record:
//   Result       RESULT, the rounds won or the other side left: the band and OPPONENT LEFT / YOU WIN are
//                OnlineArenaView.TellEnded's; the results open after results_delay (RoundRules.results_at of the band;
//                RESULTS_DELAY_VOID_S for a match that does not count), recorded first (_record_decided)
//   OtherLeft    RESULT, the other side left before the first fight began here (the room ends it from the first PREP):
//                team_arena_net.gd's OPPONENT LEFT "THE MATCH DID NOT START", nothing recorded, the notice "<the
//                opponent, or the other team> left before the match began. Nothing was counted.", back after the words
//                (new in Unity: also when the only other player of this phone's own QUICK MATCH has left while the room still
//                waits for its players: NobodyComes, App/NetarenaHooks.cs)
//   CalledOff    RESULT VOID (nobody came, everyone away, a restart that could not resume) or KICK RESTARTED: counted,
//                _end_as_ended("MATCH CALLED OFF"): ENDED, no win, no loss ("THE MATCH ENDED"); not counted, "THE MATCH DID
//                NOT START" and nothing recorded
//   Lost         the line lost and the way back closed (not back within the room's 30 s, its refusal on the way back:
//                LEFT once the slot is out, the tickets refused), REPLACED (another socket took the slot),
//                and a match rejoined after the app was closed that did not come back (OnlineMatch.RejoinLost: its seat
//                never came to the scene, or another room's; or the room's refusal before its WELCOME): arena.gd's
//                CONNECTION LOST (UI.BAD) "THE MATCH COUNTS AS LEFT" (record_left: LEFT, a defeat; a rejoin's from its
//                saved note) or "THE MATCH DID NOT START"; the lobby's notice as cloud.gd's rejoin_notice says it once a
//                way back was tried (a lost line's, or the rejoin's), as arena.gd's otherwise
//   EndedAway    KICK ROOM_CLOSED for a counted match: the room decided it and closed while this phone was away, so the
//                phone does not know who won: THE MATCH ENDED "WHILE YOU WERE AWAY", recorded as ENDED (no win, no loss),
//                never as LEFT
//   Update       KICK BAD_VERSION, BAD_NUMBERS: ServerApi's UPDATE NEEDED, its text the lobby's notice
//   RoomFull     KICK ROOM_FULL, ROOM_CLOSED before the match was counted: room_details.gd's ROOM FULL, ROOM CLOSED
//   RoomClosed
//   Banned       a KICK that bans (BAD_MESSAGE, TOO_BIG, FLOOD, IMPOSSIBLE): arena.gd _on_tampered's INTEGRITY CHECK FAILED
//                "this match will not count (<why>)"; a counted match's results after RESULTS_DELAY_VOID_S (INVALID,
//                nothing recorded), else back to the lobby after the words
//   Tampered     this phone's guard found something (Guard.Tampered; or before this match: it says each reason once a
//                session): arena.gd _on_tampered, the words and the ways of Banned with the guard's reason ("signature",
//                "speed", "memory"). The room is left at once, so the other side wins it (in the Godot game this phone's
//                player stood still there until its results were left). A match decided already only does not count.
//   Left         the player left (back: a counted match recorded as LEFT, as QUIT MATCH records it): Done told
//                (TeamArenaNetEntry's way back)
//   NoSeat       the scene's own search ended without a seat: NO MATCH FOUND "THE MATCH DID NOT START", the reason as the
//                lobby's searches say it (Searches.FailText, BannedText; ServerApi's UPDATE NEEDED for a version the server no
//                longer takes) the lobby's notice, and Done told: back on the entry's way
// Back to the lobby is the app's (Back: NetarenaHooks, game.gd goto_lobby's team_match cleared); none set (the tests),
// the scene stays and WentBack says it went. Leaving (the app leaves the scene itself: QUIT MATCH, the results' LOBBY or
// PLAY AGAIN) stops all of it.
// THE NOTICE (game.gd match_notice: [title, text] the lobby explains once, lobby_friends.gd): MatchNotice here is the
// app's one, Arena.MatchNotice (Arena.Net.cs: the 1 vs 1 between phones says its own ends there); the lobby shows it
// once and empties it as it opens (unity/sp-start: UI's GameScenes.TakePendingNotice, which Lobby.Ready shows:
// lobby_friends.gd on_lobby_ready).
// New words (the Godot game has none for a match the room calls off, for one that could not start, nor for a search that ends in
// the match's scene): CALLED_OFF ("MATCH CALLED OFF"), NOT_STARTED_NOTICE ("The match could not start. Nothing was counted."),
// NO_MATCH ("NO MATCH FOUND"), WHILE_AWAY ("WHILE YOU WERE AWAY") and ENDED_AWAY_NOTICE.
// A CUP'S MATCH AND A PAID ROOM'S (Stake, new in Unity) are settled by the game's server, whatever this phone counted: an early
// end of a cup's match says CUP_NOTICE ("THE CUP DECIDES THIS MATCH. LOOK AT YOUR CUP."), a paid room's leaves out "Nothing was
// counted." (the lobby adds the PAID MATCH line under it: Lobby.SayPaidEnd).
using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Net.Protocol.Match;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.Game.Online
{
    /// What ended an online match (OnlineEnd.Kind; see OnlineEnd.cs's head).
    public enum OnlineEndKind : byte
    {
        None = 0,           // not over (or the way back is open)
        Result = 1,         // RESULT: the rounds won, or the other side left
        CalledOff = 2,      // RESULT VOID, KICK RESTARTED
        Lost = 3,           // the line lost for good, REPLACED, the way back refused
        Update = 4,         // KICK BAD_VERSION, BAD_NUMBERS
        RoomFull = 5,       // KICK ROOM_FULL before the match was counted
        RoomClosed = 6,     // KICK ROOM_CLOSED before the match was counted
        Banned = 7,         // a KICK that bans
        Left = 8,           // the player left
        NoSeat = 9,         // the search found no seat
        OtherLeft = 10,     // RESULT, the other side left, before the first fight began here
        Tampered = 11,      // this phone's guard found something (arena.gd _on_tampered)
        EndedAway = 12,     // KICK ROOM_CLOSED once the match was counted: it ended while this phone was away
    }

    /// What goes with an online match besides the match itself: a cup's match, a paid room's entry.
    public enum MatchStake : byte
    {
        None = 0,
        Cup = 1,
        Entry = 2,
    }

    /// The end of the online match and the ways back (see the file's head).
    [DefaultExecutionOrder(5)]
    public sealed class OnlineEnd : MonoBehaviour
    {
        /// arena.gd's _called_off wait: the words, then the lobby.
        public const float CALLED_OFF_S = 2.6f;
        /// _on_tampered's words stay this long; a match not counted goes back after them.
        public const float INVALID_S = 3.0f;
        /// The title of a match the room called off (new: see the file's head).
        public const string CALLED_OFF = "MATCH CALLED OFF";
        /// The lobby's notice for a match that could not start (new: see the file's head).
        public const string NOT_STARTED_NOTICE = "The match could not start." + NOTHING_COUNTED;
        /// What a notice of a match not counted on this phone ends with.
        public const string NOTHING_COUNTED = " Nothing was counted.";
        /// Under the words and in the lobby's notice of a cup's match that ended early (new: see the file's head).
        public const string CUP_DECIDES = "THE CUP DECIDES THIS MATCH";
        public const string CUP_NOTICE = "THE CUP DECIDES THIS MATCH. LOOK AT YOUR CUP.";
        /// The title of a search that ended without a seat (new: see the file's head).
        public const string NO_MATCH = "NO MATCH FOUND";
        /// arena.gd's sub-lines under the words.
        public const string COUNTS_AS_LEFT = "THE MATCH COUNTS AS LEFT";
        public const string DID_NOT_START = "THE MATCH DID NOT START";
        public const string MATCH_ENDED = "THE MATCH ENDED";
        /// Under MATCH_ENDED, and the lobby's notice, for a match that was over before this phone was back (new: see the file's head).
        public const string WHILE_AWAY = "WHILE YOU WERE AWAY";
        public const string ENDED_AWAY_NOTICE = "The match ended while you were away. In your profile it counts as ENDED: no win, no loss.";
        /// team_arena_net.gd's title when the other side left.
        public const string OPPONENT_LEFT = "OPPONENT LEFT";

        /// game.gd's match_notice: [title, text] for the lobby, the app's one (Arena.MatchNotice: see the file's head).
        public static List<object> MatchNotice
        {
            get => global::WolfArena.Game.Arena.MatchNotice;
            set => global::WolfArena.Game.Arena.MatchNotice = value;
        }

        /// The match (OnlineMatch.HoldEnd is called when it is set: NetarenaHooks).
        public OnlineMatch Match;
        /// The match's view: its HUD, its records, its results.
        public OnlineArenaView Arena;
        /// Back to the lobby after a match called off (NetarenaHooks: game.gd goto_lobby); null: the scene stays.
        public Action Back;
        /// The session's clock in ms (MatchSession.Clock's; null: real time, as MatchSession's).
        public Func<double> Clock;
        /// What goes with this match (NetarenaHooks; null: nothing ever): its early end is told by who settles it.
        public Func<MatchStake> Stake;
        /// Whether nobody comes any more though the room still waits for its players (null: never asked): OtherLeft then (the
        /// file's head).
        public Func<bool> NobodyComes;

        double endT;
        bool wentBack, told;
        Guard guard;                    // heard since the first Step (null: none)
        bool guardHeard;
        string tampered = "";           // what it found

        /// What ended the match (None while it is on, or while the way back is open).
        public OnlineEndKind Kind { get; private set; }
        /// Seconds since the end was known.
        public double EndTime => endT;
        /// The scene went back to the lobby (Back called, or due with none set).
        public bool WentBack => wentBack;
        /// The app leaves the scene itself (QUIT MATCH, the results' LOBBY or PLAY AGAIN): nothing more happens here.
        public bool Leaving { get; set; }

        void Update() => Step(Time.unscaledDeltaTime);

        void OnDestroy()
        {
            if (guard != null)
                guard.Tampered -= OnTampered;
            guard = null;
        }

        /// One frame of `delta` seconds of real time (Update's; the tests may call it): the way back of a lost line, then
        /// the end once it is known (see the file's head).
        public void Step(double delta)
        {
            OnlineMatch m = Match;
            if (m == null || Leaving)
                return;
            if (!guardHeard)
                HearGuard();
            m.StepRejoin(delta, Now());
            if (Kind == OnlineEndKind.None)
            {
                Kind = KindNow();
                if (Kind == OnlineEndKind.None)
                    return;
                endT = 0;
                Begin(Kind);
                return;
            }
            endT += delta;
            OnlineArenaView a = Arena;
            switch (Kind)
            {
                case OnlineEndKind.Result:
                    if (a != null && !a.ResultsOpen && endT > a.ResultsDelay())
                        a.ShowResults();
                    break;
                case OnlineEndKind.Banned:
                case OnlineEndKind.Tampered:
                    if (a != null && a.Counted)
                    {
                        if (!a.ResultsOpen && endT > a.ResultsDelay())
                            a.ShowResults();
                    }
                    else if (endT > INVALID_S)
                        GoBack();
                    break;
                case OnlineEndKind.Left:
                case OnlineEndKind.NoSeat:
                    break;
                default:
                    if (endT > CALLED_OFF_S)
                        GoBack();
                    break;
            }
        }

        // arena.gd _ready: Guard.tampered.connect(_on_tampered), and what it found before this match
        void HearGuard()
        {
            guardHeard = true;
            if (!Services.TryGet(out guard))
                return;
            guard.Tampered += OnTampered;
            foreach (string reason in global::WolfArena.Game.Arena.TamperReasons)
            {
                if (guard.Flags.Contains(reason))
                {
                    OnTampered(reason);
                    break;
                }
            }
        }

        // arena.gd _on_tampered(reason): the match ends here and does not count; one decided whose result is not recorded yet
        // does not count either (any other end is recorded by now)
        void OnTampered(string reason)
        {
            if (Match == null || Leaving)
                return;
            if (Kind == OnlineEndKind.Result && Arena != null)
                Arena.Invalidate(reason);
            if (Kind != OnlineEndKind.None)
                return;
            tampered = reason;
            Kind = OnlineEndKind.Tampered;
            endT = 0;
            Begin(Kind);
        }

        double Now()
        {
            if (Clock != null)
                return Clock();
            MatchSession s = Match != null ? Match.Session : null;
            return s != null && s.Clock != null ? s.Clock() : Time.realtimeSinceStartupAsDouble * 1000.0;
        }

        // the end as the match stands now (None: on, or the way back open)
        OnlineEndKind KindNow()
        {
            OnlineMatch m = Match;
            MatchClient c = m.Session != null ? m.Session.Client : null;
            MatchView v = c != null ? c.View : null;
            bool ended = v != null && v.HasEnded;
            switch (m.State)
            {
                case OnlineMatchState.Idle:
                case OnlineMatchState.Searching:
                    return OnlineEndKind.None;
                case OnlineMatchState.Joining:
                case OnlineMatchState.Playing:
                    // the room's RESULT is read with the socket still open (it closes it 10 s later)
                    if (!ended)
                        return NobodyComes != null && NobodyComes() ? OnlineEndKind.OtherLeft : OnlineEndKind.None;
                    break;
                default:
                    if (!m.OverForGood)
                        return OnlineEndKind.None;
                    break;
            }
            // (a rejoin lost before its seat failed too, but it is the line lost: CONNECTION LOST, never NoSeat's quiet end)
            return KindOf(m.Left, m.State == OnlineMatchState.Failed && !m.RejoinLost, ended, ended ? v.End.Reason : ResultReason.RoundsWon,
                m.End, m.Kick, Arena != null && Arena.Counted);
        }

        /// What ended a match that is over for good (see the file's head): the player `left`, the search `failed` (no seat),
        /// the room's RESULT read (`ended`, its `reason`), else how its last socket ended (`end`, the room's `kick`), the
        /// match `counted` or not (its first fight began here).
        public static OnlineEndKind KindOf(bool left, bool failed, bool ended, ResultReason reason, MatchSocketEnd end, MatchKick kick,
            bool counted)
        {
            if (ended)
            {
                if (reason == ResultReason.Void)
                    return OnlineEndKind.CalledOff;
                if (reason == ResultReason.OtherSideLeft && !counted)
                    return left ? OnlineEndKind.Left : OnlineEndKind.OtherLeft;
                return OnlineEndKind.Result;
            }
            if (left)
                return OnlineEndKind.Left;
            if (failed)
                return OnlineEndKind.NoSeat;
            if (end == MatchSocketEnd.Kicked)
            {
                if (kick == MatchKick.Restarted)
                    return OnlineEndKind.CalledOff;
                if (kick == MatchKick.BadVersion || kick == MatchKick.BadNumbers)
                    return OnlineEndKind.Update;
                if (MatchProtocol.IsBanReason(kick))
                    return OnlineEndKind.Banned;
                if (!counted && kick == MatchKick.RoomFull)
                    return OnlineEndKind.RoomFull;
                if (kick == MatchKick.RoomClosed)
                    return counted ? OnlineEndKind.EndedAway : OnlineEndKind.RoomClosed;
            }
            return OnlineEndKind.Lost;
        }

        /// _on_tampered's reason for a KICK that bans: its protocol word.
        public static string BanWord(MatchKick kick)
        {
            switch (kick)
            {
                case MatchKick.BadMessage: return "bad message";
                case MatchKick.TooBig: return "too big";
                case MatchKick.Flood: return "flood";
                case MatchKick.Impossible: return "impossible";
            }
            return "kick";
        }

        // the end known: its words, its record, its notice (see the file's head)
        void Begin(OnlineEndKind kind)
        {
            OnlineMatch m = Match;
            OnlineArenaView a = Arena;
            bool counted = a != null && a.Counted;
            bool counts = counted && !(a != null && a.Invalid);
            Debug.Log("WolfArena: online: the match ended: " + kind + " (" + m.End + (m.End == MatchSocketEnd.Kicked ? " " + m.Kick : "")
                + (counted ? ", counted" : "") + ")");
            switch (kind)
            {
                case OnlineEndKind.Result:
                    break;                  // (the band is TellEnded's; the results follow)
                case OnlineEndKind.CalledOff:
                    CallOff();
                    if (counts)
                    {
                        // _end_as_ended(title)
                        a.RecordEnded();
                        Early(CALLED_OFF, Color.white, MATCH_ENDED, CALLED_OFF + " - THE MATCH ENDED. It counts as ENDED: no win, no loss.");
                    }
                    else
                        Early(CALLED_OFF, Color.white, DID_NOT_START, NOT_STARTED_NOTICE);
                    break;
                case OnlineEndKind.EndedAway:
                    CallOff();
                    a?.RecordEnded();
                    Say(MATCH_ENDED, Color.white, WHILE_AWAY);
                    Notice(MATCH_ENDED, ENDED_AWAY_NOTICE);
                    break;
                case OnlineEndKind.Lost:
                    // arena.gd _on_net_ended("connection lost"), or cloud.gd's rejoin_notice once a way back was tried
                    CallOff();
                    a?.RecordLeft();
                    string lost = m.LinesLost > 0 || Rejoin(m)
                        ? counts ? "The match could not be rejoined in time: it counts as LEFT (a defeat)."
                            : "The match could not be rejoined in time." + NOTHING_COUNTED
                        : counts ? "The connection was lost: the match counts as LEFT (a defeat)."
                            : "The connection was lost before the match began." + NOTHING_COUNTED;
                    Early("CONNECTION LOST", OnlineArenaView.BAD, counts ? COUNTS_AS_LEFT : DID_NOT_START, lost);
                    break;
                case OnlineEndKind.Update:
                    CallOff();
                    Say(ServerApi.UPDATE_TITLE, OnlineArenaView.BAD, DID_NOT_START);
                    Notice(ServerApi.UPDATE_TITLE, ServerApi.UPDATE_TEXT);
                    break;
                case OnlineEndKind.RoomFull:
                case OnlineEndKind.RoomClosed:
                    CallOff();
                    string title = kind == OnlineEndKind.RoomFull ? "ROOM FULL" : "ROOM CLOSED";
                    Early(title, Color.white, DID_NOT_START, NOT_STARTED_NOTICE);
                    break;
                case OnlineEndKind.Banned:
                case OnlineEndKind.Tampered:
                    if (a != null)
                    {
                        a.Invalidate(kind == OnlineEndKind.Banned ? BanWord(m.Kick) : tampered);
                        if (!counted)
                            a.CalledOff = true;
                    }
                    if (kind == OnlineEndKind.Tampered)
                        m.Quit();           // (out of the room for good: the other side wins there)
                    break;
                case OnlineEndKind.OtherLeft:
                    // team_arena_net.gd _on_net_ended("left") before _counted: arena.gd's called off (nothing recorded),
                    // its OPPONENT LEFT words and notice
                    CallOff();
                    Early(OPPONENT_LEFT, Color.white, DID_NOT_START,
                        (a != null ? a.OtherSideName : "PLAYER") + " left before the match began." + NOTHING_COUNTED);
                    break;
                case OnlineEndKind.Left:
                    a?.RecordLeft();        // (record_left: a counted match left counts as LEFT; once, QUIT MATCH's first)
                    Tell();
                    break;
                case OnlineEndKind.NoSeat:
                    CallOff();
                    bool old = string.Equals(m.Err, "version", StringComparison.Ordinal);
                    string none = old ? ServerApi.UPDATE_TITLE : NO_MATCH;
                    Say(none, OnlineArenaView.BAD, DID_NOT_START);
                    Notice(none, old ? ServerApi.UPDATE_TEXT : string.Equals(m.Err, "banned", StringComparison.Ordinal)
                        ? Searches.BannedText(m.Search.BanUntil) : Searches.FailText(m.Err));
                    Tell();
                    break;
            }
        }

        /// The lobby's notice of a match that ended early, its `text` as every match has it: what a cup settles says so, a paid
        /// room's never says that nothing was counted.
        public static string Settled(string text, MatchStake stake) =>
            stake == MatchStake.Cup ? CUP_NOTICE : stake == MatchStake.Entry ? text.Replace(NOTHING_COUNTED, "") : text;

        MatchStake StakeNow() => Stake != null ? Stake() : MatchStake.None;

        // an early end: its words over the HUD and the lobby's notice (Settled)
        void Early(string title, Color color, string sub, string text)
        {
            MatchStake stake = StakeNow();
            Say(title, color, stake == MatchStake.Cup ? CUP_DECIDES : sub);
            Notice(title, Settled(text, stake));
        }

        // a match rejoined after the app was closed that never came back into the room (cloud.gd's rejoin_notice): its seat
        // never came to the scene, or the room refused it before its WELCOME
        static bool Rejoin(OnlineMatch m)
        {
            if (m.RejoinLost)
                return true;
            MatchClient c = m.Resumed != null && m.Session != null ? m.Session.Client : null;
            return m.Resumed != null && (c == null || !c.View.HasWelcome);
        }

        // _called_off: no result to show; the pause closes, the HUD lets go
        void CallOff()
        {
            OnlineArenaView a = Arena;
            if (a == null)
                return;
            a.CalledOff = true;
            a.ClosePause();
            if (a.Hud != null)
            {
                a.Hud.MatchOver = true;
                a.Hud.ReleaseAll();
            }
        }

        // arena.gd's words over the HUD: 2.6 s, size 80
        void Say(string title, Color color, string sub)
        {
            IHud hud = Arena != null ? Arena.Hud : null;
            hud?.ShowCenter(title, CALLED_OFF_S, color, 80, sub);
        }

        static void Notice(string title, string text) => MatchNotice = new List<object> { title, text };

        // Done told now (held since HoldEnd): TeamArenaNetEntry goes back its own way
        void Tell()
        {
            if (told)
                return;
            told = true;
            Match?.TellEnd();
        }

        // game.gd goto_lobby, once
        void GoBack()
        {
            if (wentBack)
                return;
            wentBack = true;
            Leaving = true;
            Back?.Invoke();
        }
    }
}
