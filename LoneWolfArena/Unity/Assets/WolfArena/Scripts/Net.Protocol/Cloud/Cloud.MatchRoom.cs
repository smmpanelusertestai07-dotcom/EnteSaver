// The lan lane, STEP 2: Assets/WolfArena/Scripts/Net.Protocol/Cloud/Cloud.MatchRoom.cs, ported from scripts/cloud.gd on
// main (Tools/ported_from/lan.txt): the match room's own traffic, which the relay lane left out (Cloud.RoomCrypto.cs's
// NOT PORTED: OWNER CHANGE of 5 Dec 22:40, online matches go to the match server) and which PLAY WITHOUT INTERNET plays
// over (lan.gd: a Lan is a Cloud whose room runs over the local network). By name: same_numbers (SameGunNumbers, see
// below), _other_numbers, _room_send, _room_packet, _on_room, _on_voice_msg, send_state, _state_by_relay,
// states_by_relay, _on_state_msg, relay_ping, match_ping, compact_state, send_event, app_paused, match_recorded and
// note_match. The talk _on_room hands on (_talk_kind, _on_talk, team_line_open): Cloud.MatchRoom.Talk.cs. With them go
// the room's handshake ("join" every second until "joined"), the keep-alive while a match loads ("ka") and the room
// ping ("pi"), which Cloud.Connection's _tick_room sends, and the "bye" Cloud.RoomCrypto's end_session says: each a
// RoomSend where those files had a line saying it was not ported.
// THE TRANSPORT (the C# difference the rest hangs on): in Godot a Lan overrides _room_send and _leave_room. Unity's
// Cloud is sealed, so the room's transport is an IRoomTransport the Cloud holds (RoomTransport, the port's own field:
// CloudFieldsTests' PortFields); a Lan gives its own Cloud itself. The online Cloud has none, and its RoomSend sends
// nothing (Godot's _publish to ROOT/r/<room>: the online match room stays unported), so the relay behaves as before
// (CloudRoomCryptoTests' EndSessionSendsNothing).
// NOT PORTED (OWNER CHANGE, as in the relay lane's partials; each left out where it stands, with a line saying so): the
// all-human match (_on_multi, _numbers_member, _mk_tag, _live_members and its pairs: session_multi is never true on
// these paths), the direct path (_direct_begin's NetDirect, "dh" / "dc", direct.send_state: Direct stays null) and
// the match resume (_save_resume: no session file is written; a Lan's resume_allowed() is false anyway).
// The C# differences:
//   - same_numbers is Cloud.Rooms.cs's SameNumbers on ulane/social (with NumbersV, the online lane's copy of
//     Weapons.NUMBERS_V): a second one here would be CS0111 at that merge, so this file's is SameGunNumbers
//     (TODO(social): call SameNumbers once merged). numbers_clash (a var main added after the relay's pin 19eeff1) has
//     no field on this branch: what _enter_room and _other_numbers write to it is left out (TODO(relay)); only the
//     online lobby reads it (lobby_friends.gd), never the LAN lobby.
//   - RemoteFighter.STATE_SIZE is the duelnet lane's (Core.Rules' RemotePack.STATE_SIZE, not on this branch): its value
//     is _on_state_msg's own const (no field: CloudFieldsTests holds Cloud to cloud.gd's names; TODO(duelnet)).
//   - Time.get_ticks_msec() and get_unix_time_from_system() are the IClock's; `at := -1` (now) stays -1 (now).
//   - Godot's Arrays and Dictionaries are List<object> and GDict; JSON numbers come as double; an int is a long; a
//     PackedFloat32Array is a float[].
// PER FRAME: SendState runs 20 times a second in a match and makes what Godot makes (the compact state, the room
// message, its JSON and its sealed packet), nothing more.
using System;
using System.Collections.Generic;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;

namespace WolfArena.Net.Protocol
{
    public sealed partial class Cloud
    {
        // ---------------------------------------------------------------- the port's own

        /// The match room's transport: lan.gd's _room_send and _leave_room (a Lan's own Cloud: the Lan); null for the
        /// online Cloud, whose match room is not ported.
        internal IRoomTransport RoomTransport;

        // ---------------------------------------------------------------- the match room (cloud.gd's "the room")

        /// (same_numbers) Whether a room handshake ("join" / "joined") comes from a build with this one's gun numbers:
        /// its "wv" is Weapons.NUMBERS_V (builds up to 1.13.0 say none). A hit is worked out on the shooter's phone and
        /// its armour on the target's (and each bounds the other's reports by its own numbers), so two builds with other
        /// numbers never play each other: over the relay this check, on the local network Lan.PROTOCOL.
        /// [C#: social's Cloud.Rooms.cs names its copy SameNumbers: TODO(social), one of them once merged.]
        static bool SameGunNumbers(GDict d)
        {
            object v = d.Get("wv");
            return GV.IsNum(v) && GV.Int(v) == Weapons.NUMBERS_V;
        }

        /// (_other_numbers) A 1 vs 1's other phone has other gun numbers: no match. Before one starts, this phone says
        /// "bye" (an older build that took this phone's "join" already loads its match: it ends it, nothing counted),
        /// leaves the room and tells its player: the challenger as a challenge that did not go through
        /// (invite_answered), the one who accepted as a duel that did not start (invite_failed). A match under way stays
        /// as it is (its handshake was this build's).
        internal void OtherNumbers()
        {
            if (InSession)
                return;
            string who = GV.Str(Opponent.Get("name", "PLAYER"));
            // (numbers_clash = who: no such field on this branch, TODO(relay); only the online lobby reads it)
            RoomSend(new GDict { ["k"] = "ev", ["e"] = "bye", ["d"] = new List<object>() });
            if (!Outgoing.IsEmpty())
            {
                CancelInvite(true);
                InviteUnanswered = false;
                InviteAnswered?.Invoke(false, who);
            }
            else
            {
                LeaveRoom();
                InviteFailed?.Invoke(who);
            }
        }

        // (_numbers_member: an all-human match's member with other gun numbers: the all-human match is not ported,
        // OWNER CHANGE)

        /// (_room_send) The room's message goes out: on the room's transport (a Lan's connection); without one,
        /// nowhere (Godot publishes it on ROOT/r/<room>: the online match room is not ported, OWNER CHANGE).
        internal void RoomSend(GDict d)
        {
            if (Room == "")
                return;
            RoomTransport?.RoomSend(d);
        }

        /// (_room_packet) A room message as it goes out: version byte, IV, the AES-256-CBC of the JSON (with this
        /// phone's id and the next counter), then the HMAC-SHA256 over all of that.
        internal byte[] RoomPacket(GDict d)
        {
            Seq += 1;
            // (_seq_kept > 0 and _seq >= _seq_kept - 100: _save_resume(): the match resume is not ported, OWNER CHANGE)
            // (session_multi: _mk_tag(d, _seq): the all-human match is not ported, OWNER CHANGE)
            return Seal(d, MyId, Seq, Aes, Mac);
        }

        /// (_on_room) A packet from the match room: opened with the room's keys, from the other phone only, each
        /// counter once (the relay, and a Lan's TCP connection, keep one sender's messages in order).
        internal void OnRoom(byte[] msg)
        {
            GDict d = Unseal(msg, Aes, Mac);
            if (d.IsEmpty())
                return;
            if (SessionMulti)
                return;                      // (_on_multi(d): the all-human match is not ported, OWNER CHANGE)
            string opp = GV.Str(Opponent.Get("id", ""));
            if (GV.Str(d.Get("f", "")) != opp)
                return;                      // our own message coming back, or someone else's
            object n = d.Get("n", 0L);
            if (GV.Int(n) <= TheirSeq)
                return;                      // replayed (the relay keeps one sender's messages in order)
            TheirSeq = GV.Int(n);
            LastHeard = clock.TicksMs;
            Present(LastHeard);              // (this phone is back in the match: it hears the other one)
            string kind = GV.Str(d.Get("k", ""));
            kind = TalkKind(d, kind);
            if (InSession && !IsLoadKind(kind))
            {
                // (a phone that comes back after a restart says "ka" while its arena loads, and offers its direct
                // link: its fighter stays frozen here, and can be hit, until the arena is up)
                LastLive = LastHeard;
                SetAway(opp, false);
            }
            switch (kind)
            {
                case "join":
                case "joined":
                    // Each side says "join" every second until the other answers (a message sent before the other
                    // phone subscribed is lost); "joined" is the answer. No match starts with a player blocked
                    // meanwhile (drop_player has normally left their room already), nor with a build whose gun
                    // numbers are not this one's (same_numbers, _other_numbers).
                    if (game != null && game.IsBlocked(opp))
                        return;
                    if (!SameGunNumbers(d))
                    {
                        OtherNumbers();
                        return;
                    }
                    if (kind == "join")
                        RoomSend(new GDict { ["k"] = "joined", ["wv"] = (long)Weapons.NUMBERS_V });
                    Outgoing = new GDict();
                    if (!InSession)
                        StartSession();
                    break;
                case "st":
                    if (OnStateMsg(d))
                        RelayStatesIn += 1;
                    break;
                case "dh":
                case "dc":
                    // (in_session and direct != null: the other phone's direct path, its hello and candidates: the
                    // direct path is not ported, OWNER CHANGE: Direct stays null, so nothing is done)
                    break;
                case "ka":
                    PeerKaMs = LastHeard;
                    break;
                case "pi":
                {
                    // The other phone measures its round trip: answered at once (not a flood of answers).
                    object i = d.Get("i");
                    if (InSession && GV.IsNum(i) && PongBudget >= 1.0 && ArenaListens())
                    {
                        PongBudget -= 1.0;
                        RoomSend(new GDict { ["k"] = "po", ["i"] = GV.Int(i) });
                    }
                    break;
                }
                case "po":
                {
                    object i = d.Get("i");
                    if (GV.IsNum(i) && PeerPings.TryGetValue(GV.Int(i), out long sent))
                    {
                        PeerRtt = NetPing.Smooth(PeerRtt, clock.TicksMs - sent);
                        PeerPings.Remove(GV.Int(i));
                    }
                    break;
                }
                case "qc":
                case "tq":
                case "stk":
                case "tm":
                    if (InSession)
                        OnTalk(d, opp);
                    break;
                case "chat":
                case "tc":
                {
                    // A chat line: only with CHAT on, never from a blocked player, at most one per NetChat.RATE_S (a
                    // short burst of two), cleaned and cut to NetChat.MATCH_MAX. A TEAM line ("tc") only from a co-op
                    // teammate, opened with its GROUP key.
                    object x = kind == "chat" ? d.Get("x") : TeamLineOpen(d.Get("s"), opp);
                    if (!InSession || !(x is string text) || !ChatOn() || (game != null && game.IsBlocked(opp)))
                        return;
                    long now = clock.TicksMs;
                    double tokens = Math.Min(2.0, GV.Float(ChatIn[0]) + (now - GV.Int(ChatIn[1])) / 1000.0 / NetChat.RATE_S);
                    ChatIn = new List<object> { tokens >= 1.0 ? tokens - 1.0 : tokens, now };
                    string line = NetChat.Clean(GStr.Left(text, (int)(NetChat.MATCH_MAX * 4)), NetChat.MATCH_MAX);
                    if (tokens >= 1.0 && line != "")
                    {
                        ChatReceived?.Invoke(line);
                        ChatFrom?.Invoke(line, opp, kind == "tc");
                    }
                    break;
                }
                case "vp":
                case "vk":
                    if (InSession)
                        VkOn(d, opp);
                    break;
                case "vo":
                case "vg":
                    OnVoiceMsg(d);
                    break;
                case "ev":
                {
                    object ev = d.Get("e", "");
                    object data = d.Get("d", new List<object>());
                    if (!InSession || !(ev is string e) || !(data is List<object> list) || list.Count > 16)
                        return;
                    foreach (object v in list)
                    {
                        GV.T t = GV.TypeOf(v);
                        if (t != GV.T.Float && t != GV.T.Int && t != GV.T.String && t != GV.T.Bool)
                            return;
                    }
                    if (e == "bye")
                        EndSession("left", true);
                    else if (EventReceived == null)
                    {
                        if (Queue.Count < MAX_QUEUED)          // (only "ready" comes before the arena listens)
                            Queue.Add(new List<object> { e, list });
                    }
                    else
                        EventReceived.Invoke(e, list);
                    break;
                }
            }
        }

        /// The handshake's first "join" / "joined" of a room: the session starts (what _on_room does then, in its
        /// order).
        void StartSession()
        {
            InSession = true;
            ResetAway();
            AcceptMs = 0;
            SessionMs = clock.TicksMs;
            KeepT = 0.0;
            PeerRtt = -1;
            PeerPingT = 0.0;
            PeerPings.Clear();
            LastState = new List<object>();
            ChatIn = new List<object> { 2.0, clock.TicksMs };
            ChatOutMs = 0;
            Queue.Clear();
            // _direct_begin(): its NetDirect is not ported (OWNER CHANGE: Direct stays null; a Lan's direct_allowed()
            // is false anyway), what it resets of the session is: _direct_end()'s flags, then the states' counters.
            DirectPeer = false;
            DirectVoice = false;
            StateInT = -1;
            RelayStatesOut = 0;
            RelayStatesIn = 0;
            Resumed = false;
            ResumeNote = new GDict();
            ResumeOff = false;
            InMatchUnix = clock.UnixTime;
            // (_save_resume(): the match resume is not ported, OWNER CHANGE; a Lan keeps no session file anyway)
            DeclineWaiting();
            if (VoiceMates() > 0)
                VkSync();            // (the co-op mate gets this phone's GROUP key: it learns TEAM lines go)
            SessionStarted?.Invoke(IsHost);
        }

        /// LOAD_KINDS.has(kind): what a phone whose arena is still loading says.
        static bool IsLoadKind(string kind)
        {
            for (int i = 0; i < LOAD_KINDS.Count; i++)
            {
                if (LOAD_KINDS[i] == kind)
                    return true;
            }
            return false;
        }

        /// bool(Game.settings.get("chat", true)) (a check's Cloud without a GameState: on).
        bool ChatOn() => game == null || GV.Truthy(game.Settings.Get("chat", true));

        /// (_on_voice_msg) The 1 vs 1's voice frame (the room's or the direct path's). Voice (NetVoice, "vo": to
        /// everyone; "vg" to teammates only, under the sender's GROUP key: a co-op DUO's other phone, never a 1 vs 1's
        /// opponent): with the SPEAKER on here, never from a blocked player, at most NetVoice.MAX_FRAMES_S frames a
        /// second, each a frame NetVoice can play.
        internal void OnVoiceMsg(GDict d)
        {
            string kind = GV.Str(d.Get("k", ""));
            string opp = GV.Str(Opponent.Get("id", ""));
            bool mate = VoiceMate(opp);
            object a = kind == "vo" ? d.Get("a") : VkB64(d.Get("s"), opp, mate);
            if (!InSession || (kind != "vo" && kind != "vg") || !(a is string text) || GStr.Length(text) > NetVoice.MAX_B64
                || (kind == "vg" && !mate) || (game != null && NetVoice.SpeakerMode(game) == NetVoice.OFF)
                || (game != null && game.IsBlocked(opp)))
                return;
            long now = clock.TicksMs;
            double tokens = Math.Min(NetVoice.MAX_FRAMES_S,
                GV.Float(VoiceIn[0]) + (now - GV.Int(VoiceIn[1])) / 1000.0 * NetVoice.MAX_FRAMES_S);
            VoiceIn = new List<object> { tokens >= 1.0 ? tokens - 1.0 : tokens, now };
            byte[] frame = GStr.FromBase64(text);
            if (tokens >= 1.0 && NetVoice.FrameOk(frame))
            {
                VoiceReceived?.Invoke(frame);
                VoiceFrom?.Invoke(frame, opp, mate);
            }
        }

        // ---------------------------------------------------------------- the fighters' states

        /// (send_state) The fighter's state (RemoteFighter.pack) in short numbers: whole values as integers, the
        /// position to the centimetre, angles to a thousandth of a radian, HP to a tenth; "t" is this phone's clock
        /// (the other phone draws the fighter from it). A state like the last one goes out once more (so the other
        /// phone sees it stand still) and then only every STATE_IDLE_MS. At most one state goes out a millisecond: a
        /// slow frame runs several physics steps back to back, and a second state with the same "t" would be thrown
        /// away on the other phone (it takes only a newer "t", _on_state_msg), so it is not sent at all. Returns
        /// whether it went out (or was dropped for a stalled link: _state_by_relay). at: the time (ms; tests, default
        /// now).
        public bool SendState(float[] s, long at = -1)
        {
            if (!InSession)
                return false;
            List<object> a = CompactState(s);
            long now = at >= 0 ? at : clock.TicksMs;
            if (now <= StateMs)
                return false;
            if (GV.Equal(a, LastState))
            {
                SameN += 1;
                if (SameN > 1 && now - StateMs < STATE_IDLE_MS)
                    return false;
            }
            else
            {
                SameN = 0;
                LastState = a;
            }
            StateMs = now;
            // (session_multi: through every pair that is up: the all-human match is not ported; direct != null and
            // direct.can_send(now): the direct path is not ported, Direct stays null. OWNER CHANGE)
            StateByRelay(a, now);
            // (_send_held_voice(now), right after the state: the voice's hold is the lan lane's STEP 4,
            // Cloud.MatchRoom.Talk.cs; until then no frame is held)
            return true;
        }

        /// (_state_by_relay) A state through the room; while the relay's link stalls (relay_stalled) it is dropped,
        /// and the next one goes as a new one once the link moves (not held back as a state like the last).
        internal void StateByRelay(List<object> a, long now)
        {
            if (RelayStalled(now))
            {
                RelayStallDrops += 1;
                LastState = new List<object>();
                return;
            }
            RelayStatesOut += 1;
            RoomSend(new GDict { ["k"] = "st", ["s"] = a, ["t"] = now });
        }

        /// (states_by_relay) Whether this phone's states go through the room now: the 1 vs 1's without its direct
        /// path up.
        public bool StatesByRelay(long now)
        {
            // (session_multi: while any live member's pair is down: the all-human match is not ported, OWNER CHANGE)
            return true;                     // not (direct != null and direct.can_send(now)): Direct stays null
        }

        /// (_on_state_msg) A state from the other phone (the room's "st"): STATE_SIZE numbers and the sender's clock
        /// "t". One older than the newest taken is dropped. Returns whether it was taken (the arena then applies its
        /// own limits).
        internal bool OnStateMsg(GDict d)
        {
            const int STATE_SIZE = 10;       // RemoteFighter.STATE_SIZE (TODO(duelnet): RemotePack.STATE_SIZE once merged)
            object s = d.Get("s", null);
            if (!InSession || !(s is List<object> list) || list.Count != STATE_SIZE)
                return false;
            var state = new float[STATE_SIZE];
            for (int i = 0; i < STATE_SIZE; i++)
            {
                GV.T t = GV.TypeOf(list[i]);
                if (t != GV.T.Float && t != GV.T.Int)
                    return false;
                state[i] = (float)GV.Float(list[i]);
            }
            object tv = d.Get("t");
            long sent = GV.IsNum(tv) && Finite(GV.Float(tv)) ? GV.Int(tv) : -1;
            if (sent >= 0)
            {
                if (sent <= StateInT)
                    return false;
                StateInT = sent;
            }
            LastStateSentMs = sent;
            StateReceived?.Invoke(state);
            return true;
        }

        static bool Finite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);

        // ---------------------------------------------------------------- the match HUD's ping

        /// (relay_ping) The relay's round trip while this phone is connected to it, else -1. (An offline match shows
        /// no ping: HudNet.ping_shown.)
        public long RelayPing() => Connected ? RelayRtt : -1;

        /// (match_ping) The match HUD's ping: the round trip of the path the match state takes. A 1 vs 1: the room
        /// ping (NetPing), through the relay or a Lan's connection.
        public long MatchPing()
        {
            // (direct_up() and direct.rtt >= 0: the direct path's round trip: not ported, Direct stays null)
            long relayed = NetPing.MatchMs(PeerRtt, RelayRtt, Status == "online");
            // (session_multi with pairs: the slowest path the state takes: the all-human match is not ported, OWNER
            // CHANGE)
            return relayed;
        }

        /// (compact_state) A state's numbers as they go out: the position (0-2) to 0.01, the next two (the angles) to
        /// 0.001, the rest to 0.1; a whole value below 1e9 as an int (its JSON has no ".0").
        public static List<object> CompactState(float[] s)
        {
            var a = new List<object>(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                double v = GMath.Snapped(s[i], i < 3 ? 0.01 : (i < 5 ? 0.001 : 0.1));
                if (v == Math.Floor(v) && Math.Abs(v) < 1.0e9)
                    a.Add((long)v);
                else
                    a.Add(v);
            }
            return a;
        }

        // ---------------------------------------------------------------- events, the arena's note

        /// (send_event) An event of the match to the other phone ("ready", hits, rounds, ...). A "tk" (a fighter's
        /// tick) is dropped while the relay's link stalls. at: the time (ms; tests, default now).
        public void SendEvent(string kind, List<object> data = null, long at = -1)
        {
            if (!InSession)
                return;
            if (kind == "tk" && RelayStalled(at >= 0 ? at : clock.TicksMs))
            {
                RelayStallDrops += 1;
                return;
            }
            RoomSend(new GDict { ["k"] = "ev", ["e"] = kind, ["d"] = data ?? new List<object>() });
        }

        /// (app_paused) Whether the app is in the background now.
        public bool AppPaused() => PausedUnix > 0.0;

        /// (match_recorded) The arena put this session's result into the profile: no session file for it any more.
        public void MatchRecorded()
        {
            ResumeOff = true;
            ClearResume();
        }

        /// (note_match) The arena's note on its match, kept in the file: whether it was counted, the score (this
        /// phone's rounds, the other's) and the mode's name (a LEFT recorded without the arena needs them), the round
        /// to play on (0: unknown) and the picks (RoundRules.picks_text).
        public void NoteMatch(bool counted, long mine, long theirs, string mode, long roundOn = 0, string picks = "",
            string modeId = "lonewolf")
        {
            ResumeNote = new GDict
            {
                ["counted"] = counted, ["mine"] = mine, ["theirs"] = theirs, ["mode"] = mode, ["round"] = roundOn,
                ["picks"] = picks, ["mode_id"] = modeId,
            };
            // (_save_resume(): the match resume is not ported, OWNER CHANGE; a Lan keeps no session file anyway)
        }
    }
}
