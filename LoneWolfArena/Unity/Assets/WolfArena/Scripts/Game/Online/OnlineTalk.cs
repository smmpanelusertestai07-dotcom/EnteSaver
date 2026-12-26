// netarena lane: Assets/WolfArena/Scripts/Game/Online/OnlineTalk.cs, assembly WolfArena.Game (namespace WolfArena.Game.Online).
// The talk of a match on the match server: what hud_net.gd sends and hears through Game.session in a match (cloud.gd's
// send_chat, send_quick, send_sticker, send_marker, live_markers, voice_mate, voice_mates, team_line_mates, chat_from and
// sticker_from), for the HUD's IHudNetLink (OnlineNetView passes its talk here).
// WHO HEARS WHAT is the Godot game's in one match (the owner's answer: the same reach, sealing and rate rules as its
// match room; cloud.gd):
//   ALL chat, quick chat to all, stickers, voice on ALL   every player of the match: the other team and the 1 vs 1's
//                                                          opponent too (send_chat, send_quick, send_sticker, send_voice:
//                                                          "chat" and "vo" to the room; _on_room and _multi_take hear
//                                                          them from anyone in it)
//   TEAM chat, team quick chat, markers, voice on GROUP   the match's teammates only, a stranger on the team too
//                                                          (voice_mate: the same team in session_roster; nobody in a 1 vs
//                                                          1 duel: "NO TEAM"), sealed with each sender's GROUP key
//                                                          ("tc", "tq", "tm", "vg": _vk_seal, team_line_open)
// with the CHAT setting, the blocked players, NetChat.clean and the RATE_S and MARKER_EVERY_MS buckets on both sides.
// The phones of a match on the match server share no relay room (the match's room is the match server's), so the talk
// takes one: the relay match room keyed by the server match (IMatchTalkRoom: the Cloud's side, CloudTalkRoom [sp-talk]), its members
// the match's seats. Its name and keys come from the server room's id (MatchTalkKeys), which the match's seats (and the
// servers) know: the relay sees a hash of it, never the id; the team lines are end to end on top (GROUP keys). Those
// keys only open the room: Godot's match room keys are random and reach each player wrapped in its card key (cloud.gd
// _mm_offer's "gmatch"), so the Cloud's side re-keys the same way once the seats' ids are told (see IMatchTalkRoom).
// HOW IT RUNS (NetarenaHooks puts it on the match): the room entered at the match's WELCOME and first ROSTER (cloud.gd _multi_enter and
// _multi_start: the name, the keys, a team's size and the seats as session_roster's dictionaries {"slot", "id", "name",
// "bundle", "team", "left"}: this phone's own id on its seat, on the others the ids the room heard, "" before), the seats
// again on each ROSTER (a seat LEFT for good: _multi.left), kept through a RECONNECT (the same server room), left for
// good with the scene (arena.gd's leave_session at _exit_tree) or on the way out (QUIT MATCH, LOBBY, PLAY AGAIN: Leave).
// The ids the room hears on the seats are the match's PlayerIdOf (IdOf: the HUD's names on chat lines, ADD FRIEND).
// No room (none registered: App's TalkHooks registers the Cloud's [sp-talk]), none entered yet or left: cloud.gd's answers out of a session
// (every send "OFF": the HUD's CHAT IS OFF; no mates, no TEAM lines, no markers).
// Voice: a group's mates already talk on NetVoice's "group" channel while the Cloud is in no session (NetVoice.Channel,
// Cloud.SendGroupVoice); once the room puts the Cloud in its session, NetVoice's "match" channel (lan's) takes the
// match's voice through it, ALL to everyone and GROUP to the teammates, as net_voice.gd channel() does in a session.
// Positions: the HUD's are Unity's, the room's Godot's (GodotSpace both ways). Allocates nothing per frame: the seats'
// list is made on a WELCOME or a ROSTER only, the markers come through a list kept here.
using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Game.Online
{
    /// <summary>
    /// The relay match room of a match on the match server (see the file's head): the Cloud's session in it, as cloud.gd
    /// runs an all-human match's room, by cloud.gd's names. [sp-talk] The Cloud's (CloudTalkRoom over Net.Protocol's
    /// Cloud.MatchTalk.cs, registered in Services by App's TalkHooks): lan's Cloud.MatchRoom and Cloud.MatchRoom.Talk with
    /// an entry for a match the match server runs (_multi_enter and _multi_start with no host, no state, no resume file
    /// and no direct paths), _multi_take's talk kinds and "vp" / "vk", and the seats' ids (each phone claims its own seat
    /// in the room until the match server's ROSTER says them: an owner question). The keys Enter gets open the room (any
    /// holder of the server room id can make them); Godot's sealing (the owner's answer) wants the room's lines under
    /// keys only the players hold: once the seats' ids are told, the lowest live slot sends new random keys wrapped in
    /// each seat's card key, as cloud.gd _mm_offer's "gmatch" does (which also proves each id told). Read every frame
    /// (InSession, IdOf, LiveMarkers, VoiceMate, VoiceMates, TeamLineMates): those allocate nothing.
    /// </summary>
    public interface IMatchTalkRoom
    {
        /// _multi_enter(room, aes, mac, size, roster) and _multi_start: the Cloud's session in the relay room `room`
        /// (ROOT/r/room) sealed with `aes` and `mac`, `size` a team's players, `roster` the match's seats.
        void Enter(string room, byte[] aes, byte[] mac, long size, List<object> roster);
        /// The match's seats again (a ROSTER): session_roster, and the seats LEFT for good (_multi.left).
        void Roster(List<object> roster);
        /// end_session("left") for the room: out of it, its keys and markers dropped.
        void Leave();
        /// in_session: in the room (from Enter until Leave, while the Cloud keeps it).
        bool InSession { get; }
        /// The player id heard on roster slot `slot` ("" none yet).
        string IdOf(long slot);
        /// send_chat(text, team_only): "" when it went out, else why not ("WAIT", "OFF", "EMPTY", "NO TEAM", "OLD TEAM").
        string SendChat(string text, bool teamOnly = false);
        /// send_quick(id, team_only): the same answers.
        string SendQuick(long id, bool teamOnly = false);
        /// send_sticker(id): "" when it went out, else "WAIT", "OFF" or "EMPTY".
        string SendSticker(long id);
        /// send_marker(pos) (Godot's space): "" when placed, else "WAIT", "OFF" or "NO TEAM".
        string SendMarker(GVec3 pos);
        /// live_markers(): the teammates' markers still live (Godot's space), into `into` (cleared first).
        void LiveMarkers(List<KeyValuePair<string, GVec3>> into);
        /// voice_mate(id), voice_mates(), team_line_mates().
        bool VoiceMate(string id);
        long VoiceMates();
        (long Mates, long Takers) TeamLineMates();
        /// chat_from(text, from_id, team_only) and sticker_from(id, from_id).
        event Action<string, string, bool> ChatFrom;
        event Action<long, string> StickerFrom;
        /// Cloud.SendEmote(e): an emote of this phone's player to everyone in the match (Emotes.None: he stops one that goes
        /// on): "" when it went, else "WAIT", "OFF" or "EMPTY".
        string SendEmote(long e) => OnlineNetView.OFF;
        /// Cloud.EmoteFrom(e, from_id): another player's.
        event Action<int, string> EmoteFrom { add { } remove { } }
    }

    /// <summary>
    /// The talk room's name and keys from the server match's room id (the seat's MatchSeat.Room): HMAC-SHA256 under the
    /// id's UTF-8 of "talk room" (its first 16 bytes in hex: a room's name as cloud.gd makes one), "talk aes" and "talk
    /// mac" (32 bytes each, as a room's keys: the first ones, see IMatchTalkRoom). No id: "" and empty keys.
    /// </summary>
    public static class MatchTalkKeys
    {
        public static string Room(string roomId)
        {
            byte[] h = Derive(roomId, "talk room");
            return h.Length < 16 ? "" : GStr.HexEncode(h).Substring(0, 32);
        }

        public static byte[] Aes(string roomId) => Derive(roomId, "talk aes");

        public static byte[] Mac(string roomId) => Derive(roomId, "talk mac");

        static byte[] Derive(string roomId, string what) =>
            string.IsNullOrEmpty(roomId) ? Array.Empty<byte>() : GCrypto.HmacDigest(HashType.Sha256, GStr.Utf8(roomId), GStr.Utf8(what));
    }

    /// The talk of the match it is on (see the file's head).
    [DefaultExecutionOrder(20)]                  // (after the match's view, 10: this frame's WELCOME and ROSTER)
    public sealed class OnlineTalk : MonoBehaviour
    {
        const int Ids = 256;                     // a slot is one byte

        /// The match's view (its WELCOME and ROSTER).
        public OnlineArenaView Arena;
        /// The HUD's session: what the room hears goes to it (OnlineNetView.HearChat, HearSticker).
        public OnlineNetView Net;
        /// The server match's room id (NetarenaHooks: the seat's; "" none yet).
        public Func<string> ServerRoom;

        IMatchTalkRoom room;
        IMatchTalkRoom heardFrom;
        string entered = "";
        bool done;
        int seatsVersion;
        readonly string[] ids = new string[Ids];
        readonly List<KeyValuePair<string, GVec3>> marks = new List<KeyValuePair<string, GVec3>>();
        Action<string, string, bool> onChat;
        Action<long, string> onSticker;
        Action<int, string> onEmote;

        /// The room (unset: Services' IMatchTalkRoom, the Cloud's: CloudTalkRoom [sp-talk]; none: no talk).
        public IMatchTalkRoom Room
        {
            get
            {
                if (room == null && Services.TryGet(out IMatchTalkRoom r))
                    room = r;
                return room;
            }
            set => room = value;
        }

        /// The server room whose talk room this phone is in ("" none).
        public string Entered => entered;

        /// In the talk room (cloud.gd's in_session, for the talk).
        public bool InSession
        {
            get
            {
                IMatchTalkRoom r = room;
                return entered.Length > 0 && r != null && r.InSession;
            }
        }

        /// Grows each time the ids heard on the seats change (OnlineNetView makes its roster again).
        public int IdsVersion { get; private set; }

        void Awake()
        {
            onChat = OnChat;
            onSticker = OnSticker;
            onEmote = OnEmote;
        }

        void Update() => Step();

        /// The frame: the room entered at the match's WELCOME and first ROSTER, the seats again on a ROSTER, the ids heard on them.
        public void Step()
        {
            if (done)
                return;
            IMatchTalkRoom r = Room;
            if (r == null)
                return;
            string server = ServerRoom != null ? ServerRoom() ?? "" : "";
            if (entered.Length > 0 && server.Length > 0 && !string.Equals(server, entered, StringComparison.Ordinal))
                Out();                           // (another server match: its own talk room)
            OnlineArenaView a = Arena;
            MatchView v = a != null ? a.View : null;
            if (v == null || !v.HasWelcome)
                return;                          // (before the WELCOME, or a RECONNECT's new socket: the room stays)
            if (entered.Length == 0)
            {
                if (server.Length == 0 || v.RosterCount == 0)
                    return;                      // [sp-talk] (the seats come with the first ROSTER: the match server sends it
                                                 // right after the WELCOME, but a frame can come between the two)
                Enter(r, a, v, server);
            }
            else if (a.RosterVersion != seatsVersion)
            {
                seatsVersion = a.RosterVersion;
                r.Roster(Seats(v));
            }
            Heard(r, v);
        }

        void Enter(IMatchTalkRoom r, OnlineArenaView a, MatchView v, string server)
        {
            if (!ReferenceEquals(heardFrom, r))
            {
                Unhear();
                onChat ??= OnChat;
                onSticker ??= OnSticker;
                onEmote ??= OnEmote;
                r.ChatFrom += onChat;
                r.StickerFrom += onSticker;
                r.EmoteFrom += onEmote;
                heardFrom = r;
            }
            entered = server;
            seatsVersion = a.RosterVersion;
            r.Enter(MatchTalkKeys.Room(server), MatchTalkKeys.Aes(server), MatchTalkKeys.Mac(server), TeamSize(v.Mode), Seats(v));
        }

        // session_roster's dictionaries for the match's seats (made on a WELCOME or a ROSTER only); [sp-talk] "me" marks this
        // phone's own seat (the room claims it with the Cloud's id even when the HUD's session had none yet)
        List<object> Seats(MatchView v)
        {
            var seats = new List<object>(v.RosterCount);
            string me = Net != null ? Net.MyId : "";
            for (int i = 0; i < v.RosterCount; i++)
            {
                ref readonly MatchRosterPlayer p = ref v.Player(i);
                seats.Add(new GDict
                {
                    { "slot", (long)p.Slot }, { "id", p.Slot == v.Slot ? me : ids[p.Slot] ?? "" }, { "name", p.Name ?? "" },
                    { "bundle", p.Outfit ?? "" }, { "team", (long)p.Team }, { "left", (p.Flags & RosterFlags.Left) != 0 },
                    { "me", p.Slot == v.Slot },     // [sp-talk] this phone's seat, whatever id the Cloud has by then
                });
            }
            return seats;
        }

        // the ids the room heard on the seats, kept for IdOf (IdsVersion grows when one changed). A seat's id stays once
        // heard, after its player left the room too (team_arena.gd's _enemy_id, kept from _setup: the results' "enemy_id");
        // only the way out of the room (Out) forgets them.
        void Heard(IMatchTalkRoom r, MatchView v)
        {
            bool changed = false;
            for (int i = 0; i < v.RosterCount; i++)
            {
                int s = v.Player(i).Slot;
                string id = s == v.Slot ? "" : r.IdOf(s) ?? "";
                if (id.Length == 0)
                    continue;
                if (!string.Equals(ids[s] ?? "", id, StringComparison.Ordinal))
                {
                    ids[s] = id;
                    changed = true;
                }
            }
            if (changed)
                IdsVersion++;
        }

        /// The player id the room heard on roster slot `slot` ("" not known; this phone's own is the Cloud's): the
        /// match's PlayerIdOf.
        public string IdOf(int slot) => (uint)slot < Ids ? ids[slot] ?? "" : "";

        /// Out of the room for good (the way out of the match: QUIT MATCH, LOBBY, PLAY AGAIN; the scene gone): arena.gd's
        /// leave_session, end_session("left"). Never in again in this scene.
        public void Leave()
        {
            done = true;
            Out();
        }

        void Out()
        {
            Unhear();
            if (entered.Length > 0)
            {
                entered = "";
                room?.Leave();
            }
            bool had = false;
            for (int i = 0; i < Ids; i++)
            {
                if (ids[i] == null)
                    continue;
                had |= ids[i].Length > 0;
                ids[i] = null;
            }
            if (had)
                IdsVersion++;
            marks.Clear();
        }

        void Unhear()
        {
            if (heardFrom == null)
                return;
            heardFrom.ChatFrom -= onChat;
            heardFrom.StickerFrom -= onSticker;
            heardFrom.EmoteFrom -= onEmote;
            heardFrom = null;
        }

        void OnDestroy()
        {
            Leave();
            if (Net != null && ReferenceEquals(Net.Talk, this))
                Net.Talk = null;
        }

        void OnChat(string text, string fromId, bool teamOnly) => Net?.HearChat(text, fromId, teamOnly);

        void OnSticker(long id, string fromId) => Net?.HearSticker(id, fromId);

        /// A player of the match, on seat `slot`, makes emote `e` (Emotes.None: he stops): (slot, e).
        public event Action<int, int> EmoteSeen;

        void OnEmote(int e, string fromId)
        {
            for (int s = 0; s < Ids; s++)
            {
                if (ids[s] != null && ids[s].Length > 0 && string.Equals(ids[s], fromId, StringComparison.Ordinal))
                {
                    EmoteSeen?.Invoke(s, e);
                    return;
                }
            }
        }

        /// This phone's player makes emote `e` in the match (Emotes.None: he stops one that goes on), for everyone in it.
        public string SendEmote(int e) => InSession ? room.SendEmote(e) : OnlineNetView.OFF;

        static long TeamSize(MatchMode mode) => mode == MatchMode.Squad ? 4 : mode == MatchMode.Duo ? 2 : 1;

        // ------------------------------------------------------------------ the HUD's calls (IHudNetLink's talk)

        public string SendChat(string text, bool teamOnly = false) => InSession ? room.SendChat(text, teamOnly) : OnlineNetView.OFF;

        public string SendQuick(long id, bool teamOnly = false) => InSession ? room.SendQuick(id, teamOnly) : OnlineNetView.OFF;

        public string SendSticker(long id) => InSession ? room.SendSticker(id) : OnlineNetView.OFF;

        /// send_marker at the HUD's point (Unity's space; the room's is Godot's).
        public string SendMarker(Vector3 pos) => InSession ? room.SendMarker(GodotSpace.ToGodot(pos)) : OnlineNetView.OFF;

        /// live_markers() into the HUD's list (cleared first), in Unity's space: no new list.
        public void LiveMarkers(List<KeyValuePair<string, Vector3>> into)
        {
            if (into == null)
                return;
            into.Clear();
            if (!InSession)
                return;
            marks.Clear();
            room.LiveMarkers(marks);
            for (int i = 0; i < marks.Count; i++)
                into.Add(new KeyValuePair<string, Vector3>(marks[i].Key, GodotSpace.ToUnity(marks[i].Value)));
            marks.Clear();
        }

        public bool VoiceMate(string id) => InSession && room.VoiceMate(id);

        public long VoiceMates() => InSession ? room.VoiceMates() : 0;

        public (long Mates, long Takers) TeamLineMates() => InSession ? room.TeamLineMates() : (0, 0);
    }
}
