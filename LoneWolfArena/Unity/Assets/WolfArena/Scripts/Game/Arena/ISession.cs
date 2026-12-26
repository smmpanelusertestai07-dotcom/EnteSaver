// duelnet lane (STEP 2): Game.session as scripts/arena.gd (and the match HUD's hud_net.gd) read and call it on main
// (50e2852): the 1 vs 1's session with the other phone (cloud.gd's members by the mirror rule: snake_case ->
// PascalCase, the same parameters and answers). In Unity the only such session is PLAY WITHOUT INTERNET's (lan.gd's
// Lan, which extends Cloud: resume_allowed() false, link_tag() "LOCAL"); the online 1 vs 1 plays on the match server
// (the unet and netarena lanes), whose arena never reads this. The lan lane's Cloud match room (send_state,
// send_event, match_ping, the keep-alive, the silence and AWAY) is one through App's LanArenaSession (LanSession's
// members over a Lan's Cloud), which its LAN lobby puts in Arena.GameSession (game.gd: Game.session = lan:
// LanHooks.SetSession) with GameState.Online before the Arena scene loads; the tests' loopback session
// (Tests/Game/Arena/LoopbackSession.cs) is another.
using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Game
{
    /// <summary>
    /// The session of a 1 vs 1 between two phones as the arena uses it (cloud.gd): who hosts, the other player, the
    /// events and states both ways, the end of the session, AWAY and the rejoin, the match's seed, the session file's
    /// note (the app closed in a match: cloud.gd note_match, match_recorded; never on the LAN, which cannot be resumed),
    /// and what the match HUD shows of the link (match_ping, link_tag, the chat, quick chat and stickers). Events carry
    /// JSON-shaped data (GDict, List&lt;object&gt;, string, bool, long or double): the other phone's arrive as its JSON
    /// gives them (every number a double). SendEvent and SendState read their data before they return: the caller may
    /// reuse it. Nothing is sent once the session is over (InSession false).
    /// </summary>
    public interface ISession
    {
        /// <summary>in_session: this phone is in a match session with the other phone.</summary>
        bool InSession { get; }

        /// <summary>is_host: this phone hosts the match (it decides each round; the guest starts at the other end).</summary>
        bool IsHost { get; }

        /// <summary>Game.local_match(): the session is PLAY WITHOUT INTERNET's (session is Lan): " · LOCAL", LOCAL results.</summary>
        bool Local { get; }

        /// <summary>my_id: this phone's player id.</summary>
        string MyId { get; }

        /// <summary>opponent: the other player {"id", "name", "bundle"}.</summary>
        GDict Opponent { get; }

        /// <summary>
        /// queue: the events heard before the arena listened ([kind, data] pairs, at most 32: cloud.gd MAX_QUEUED); the
        /// arena takes them as it starts listening and clears it.
        /// </summary>
        List<object> Queue { get; }

        /// <summary>resumed: the session was entered again from the file after a restart (never on the LAN).</summary>
        bool Resumed { get; }

        /// <summary>resume_note: the arena's note on the match the file kept ({"counted", "mine", "theirs", "round", "picks", ...}).</summary>
        GDict ResumeNote { get; }

        /// <summary>last_end_reason: why the last session ended, "left" or "connection lost".</summary>
        string LastEndReason { get; }

        /// <summary>rejoin_notice: what the end of a rejoin said ([title, line]), [] for any other end.</summary>
        List<object> RejoinNotice { get; }

        /// <summary>state_interval: seconds between two states this phone sends (0.05: 20 a second).</summary>
        double StateInterval { get; }

        /// <summary>last_state_sent_ms: the other phone's clock on the state just received (-1: an older build sent none).</summary>
        long LastStateSentMs { get; }

        /// <summary>peer_rtt: the round trip to the other phone (ms), -1 until it answered.</summary>
        long PeerRtt { get; }

        /// <summary>relay_rtt: this phone's round trip to the relay (ms), -1 until measured (the LAN has none).</summary>
        long RelayRtt { get; }

        /// <summary>signal event_received(kind, data): an event of the other phone's arena.</summary>
        event Action<string, List<object>> EventReceived;

        /// <summary>signal state_received(state): the other phone's player's state (RemoteFighter.STATE_SIZE floats).</summary>
        event Action<float[]> StateReceived;

        /// <summary>signal session_ended(reason): "left" (the other phone said bye, or went silent past the grace) or "connection lost".</summary>
        event Action<string> SessionEnded;

        /// <summary>signal peer_away_changed(id, away): the other player went silent (AWAY) or was heard again.</summary>
        event Action<string, bool> PeerAwayChanged;

        /// <summary>send_event(kind, data): an event to the other phone's arena (data null: []).</summary>
        void SendEvent(string kind, List<object> data = null);

        /// <summary>send_state(s): this phone's player's state; false when it did not go out.</summary>
        bool SendState(float[] state);

        /// <summary>end_session(reason): the session is over for this phone ("bye" to the other phone).</summary>
        void EndSession(string reason = "left");

        /// <summary>rejoining(): this phone is back from an absence and waits for the other phone's word ("sync").</summary>
        bool Rejoining();

        /// <summary>rejoined(): the other phone's word came.</summary>
        void Rejoined();

        /// <summary>match_seed(what): a number both phones of this match get, and nobody else (the zone's spot each round).</summary>
        long MatchSeed(string what);

        /// <summary>note_match(counted, mine, theirs, mode, round_on, picks, mode_id): the arena's note in the session file.</summary>
        void NoteMatch(bool counted, long mine, long theirs, string mode, long roundOn = 0, string picks = "", string modeId = "lonewolf");

        /// <summary>match_recorded(): the match's result is in the profile: the file goes and is not written again.</summary>
        void MatchRecorded();

        /// <summary>app_paused(): the app is in the background now (the arena leaving the tree then keeps the session).</summary>
        bool AppPaused();

        /// <summary>resume_allowed(): the session can be entered again after a restart (Lan: no).</summary>
        bool ResumeAllowed();

        /// <summary>match_ping(): the round trip of the path the match state takes (ms), -1 when not measured.</summary>
        long MatchPing();

        /// <summary>link_tag(): the tag under the match HUD's ping: "DIRECT" or "RELAY" (Lan: "LOCAL").</summary>
        string LinkTag();

        /// <summary>signal chat_from(text, from_id, team_only): a chat line of the other player.</summary>
        event Action<string, string, bool> ChatFrom;

        /// <summary>signal sticker_from(id, from_id): a sticker (NetChat.STICKERS id) of the other player.</summary>
        event Action<long, string> StickerFrom;

        /// <summary>An emote of the other player's (this game's own; Emotes.None: he stops one that goes on), from_id.</summary>
        event Action<int, string> EmoteFrom { add { } remove { } }

        /// <summary>This phone's player makes one: "" when it went out, else "WAIT", "OFF" or "EMPTY".</summary>
        string SendEmote(long emote) => "OFF";

        /// <summary>send_chat(text, team_only): "" when it went out, else why not ("WAIT", "OFF", "EMPTY", "NO TEAM").</summary>
        string SendChat(string text, bool teamOnly = false);

        /// <summary>send_quick(id, team_only): a quick phrase by id, the same answers.</summary>
        string SendQuick(long id, bool teamOnly = false);

        /// <summary>send_sticker(id): "" when it went out, else "WAIT", "OFF" or "EMPTY".</summary>
        string SendSticker(long id);
    }
}
