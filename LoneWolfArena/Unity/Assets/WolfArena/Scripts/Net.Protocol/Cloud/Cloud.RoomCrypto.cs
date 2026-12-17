// Relay lane: Assets/WolfArena/Scripts/Net.Protocol/Cloud/Cloud.RoomCrypto.cs, ported from scripts/cloud.gd at the
// Godot pin 19eeff1 (Tools/ported_from/relay.txt), the section "the room (end-to-end encrypted)" (4072-4420), as far
// as the OWNER CHANGE of 5 Dec 22:40 leaves it on the phones (online matches go to the match server):
//   _seal and _unseal (STEP 3a, 3b): the lobby's group rooms (ROOT/g/<gid>: the social lane's _group_packet and
//     _on_group) and their voice (relay STEP 3d) seal and open their packets with them, and the session file's reader
//     (Cloud.SessionFile) opens the file the Godot game left. A sealed packet: version byte 1 | IV (16) |
//     AES-256-CBC of the JSON text (padded as PKCS#7 pads, by the GDScript) | HMAC-SHA256 (32) over all that, with
//     the keys' holders the only ones who can make or open one.
//   end_session (STEP 3b): the connection ends a session with it (Cloud.Connection: the other phone silent too long,
//     "left"; this phone away past its grace, "connection lost"), and so do forget_me (the social lane's) and the
//     scenes that leave a match (the arena, the lobby, the results screen: other lanes').
// NOT PORTED (the match room's own traffic, OWNER CHANGE): _room_send, _room_packet and _on_room (the room's
// handshake, keep-alives, pings, states, events, chat and voice, with the counters they check; _on_publish leaves the
// match room's topic to nobody: Cloud.Mqtt), the rest of the section's match traffic (_on_voice_msg: the 1 vs 1's
// voice frame from the match room or the direct path; send_state, _state_by_relay, states_by_relay and _on_state_msg:
// the fighters' states), and what end_session calls of the match, each left out where it stands with a line saying
// so: the "bye" it says in the match room (_room_send), _multi_reset (the all-human match, the social lane's
// FIELDLIST: session_multi is never true here) and _direct_end (the direct path: Direct stays null).
// The room keys' KDF (_room_key, _code_key) is the social lane's (its FIELDLIST, point 4).
// Held to Godot's answers by CloudRoomCryptoTests (Goldens/Relay/room_crypto.txt, make_room_crypto.gd: the packets
// _seal makes from an IV, for messages of every JSON shape and for keys of the wrong size, what _unseal opens them to,
// and end_session on a phone in each state it tells apart) and CloudSessionFileTests (Goldens/Relay/session_file.txt:
// Godot's sealed files, and packets around plain texts that _seal never makes).
// The C# differences: Seal takes the IV from the tests (the packet Godot's _seal made from it; the game leaves it out:
// 16 random bytes, as _seal draws them). Unseal also says why a packet does not open (the overload with `why`), so a
// session file that does not read is quarantined with its reason (PLAN 2.5b); Godot's _unseal only gives {}.
// end_session passes over a roster entry that is no dictionary (Godot's typed loop stops it there with a script error,
// the session half ended).
using System;
using System.Collections.Generic;
using WolfArena.Core;
using WolfArena.Core.Crypto;

namespace WolfArena.Net.Protocol
{
    public sealed partial class Cloud
    {
        // ---------------------------------------------------------------- the room (cloud.gd 4072-4420)

        // (_room_send and _room_packet, the match room's own packets: not ported, OWNER CHANGE)

        /// (_seal) A sealed room packet (a match room's or a group room's, by the keys): sender `from`, counter `n`,
        /// both written into `d` (the caller's dictionary) as _seal writes them. Keys of the wrong size give what
        /// Godot's give: no ciphertext for an AES key AESContext refuses, no HMAC for an empty HMAC key (and a packet
        /// no _unseal opens).
        /// [C#: `iv` is the tests' (a packet Godot's _seal made from it); the game leaves it out: 16 random bytes.]
        internal byte[] Seal(GDict d, string from, long n, byte[] aes, byte[] mac, byte[] iv = null)
        {
            if (d == null)
                throw new ArgumentNullException(nameof(d));
            d["f"] = from;
            d["n"] = n;
            byte[] text = GStr.Utf8(GodotJson.Stringify(d));
            int pad = 16 - text.Length % 16;
            var plain = new byte[text.Length + pad];
            Buffer.BlockCopy(text, 0, plain, 0, text.Length);
            for (int i = text.Length; i < plain.Length; i++)
                plain[i] = (byte)pad;
            iv ??= GCrypto.GenerateRandomBytes(16);
            var ctx = new AesContext();
            ctx.Start(AesContext.Mode.CbcEncrypt, aes, iv);
            byte[] sealedText = ctx.Update(plain);
            ctx.Finish();
            var body = new byte[1 + iv.Length + sealedText.Length];
            body[0] = 1;
            Buffer.BlockCopy(iv, 0, body, 1, iv.Length);
            Buffer.BlockCopy(sealedText, 0, body, 1 + iv.Length, sealedText.Length);
            byte[] tag = GCrypto.HmacDigest(HashType.Sha256, mac, body);
            var packet = new byte[body.Length + tag.Length];
            Buffer.BlockCopy(body, 0, packet, 0, body.Length);
            Buffer.BlockCopy(tag, 0, packet, body.Length, tag.Length);
            return packet;
        }

        /// (_unseal) A room packet opened with these keys: what it says (with its sender "f" and counter "n"), or {}
        /// when it is not from a holder of the keys or is malformed. The counter is the caller's to check.
        internal GDict Unseal(byte[] msg, byte[] aes, byte[] mac) => Unseal(msg, aes, mac, out _);

        /// [C#: _unseal, and `why` it gives {} (null when it opened).]
        internal GDict Unseal(byte[] msg, byte[] aes, byte[] mac, out string why)
        {
            msg ??= Array.Empty<byte>();
            if ((aes?.Length ?? 0) != 32 || (mac?.Length ?? 0) != 32)
                return Unopened("the keys are not 32 bytes each", out why);
            if (msg.Length < 1 + 16 + 16 + 32 || msg[0] != 1 || (msg.Length - 49) % 16 != 0)
                return Unopened("it is no sealed packet (" + GV.Str((long)msg.Length) + (msg.Length == 1 ? " byte" : " bytes")
                                + (msg.Length > 0 ? ", version byte " + GV.Str((long)msg[0]) : "") + ")", out why);
            byte[] body = Slice(msg, 0, msg.Length - 32);
            if (!GCrypto.ConstantTimeCompare(GCrypto.HmacDigest(HashType.Sha256, mac, body), Slice(msg, msg.Length - 32, msg.Length)))
                return Unopened("its HMAC is not these keys' (sealed with other keys, or changed since)", out why);   // not from a phone that holds this room's keys
            var ctx = new AesContext();
            ctx.Start(AesContext.Mode.CbcDecrypt, aes, Slice(body, 1, 17));
            byte[] plain = ctx.Update(Slice(body, 17, body.Length));
            ctx.Finish();
            int pad = plain.Length > 0 ? plain[plain.Length - 1] : 0;
            if (pad < 1 || pad > 16)
                return Unopened("its padding (" + GV.Str((long)pad) + ") is not 1 to 16", out why);
            object d = GodotJson.ParseString(GStr.FromUtf8(Slice(plain, 0, plain.Length - pad)));
            if (!(d is GDict dict) || !(dict.Get("f") is string))
                return Unopened("it holds no message with its sender", out why);
            GV.T n = GV.TypeOf(dict.Get("n", 0L));
            if (n != GV.T.Float && n != GV.T.Int)
                return Unopened("its counter is not a number", out why);
            why = null;
            return dict;
        }

        static GDict Unopened(string reason, out string why)
        {
            why = reason;
            return new GDict();
        }

        // (_on_room and _on_voice_msg, the match room's traffic and the 1 vs 1's voice frame: not ported, OWNER CHANGE)

        /// (end_session) Ends the match's session: "left" (the other phone said bye, `theirs`, or went silent, or this
        /// one leaves the arena) or "connection lost" (this phone lost the relay or was away too long). A session
        /// entered from the file whose arena is not up yet: this phone's own end (LEAVE MATCH, lost again) puts a
        /// counted match into the profile as LEFT; the other phone's "bye" meanwhile (it quit, or lost its own link: a
        /// LEFT for it) never does. In an all-human match that is the host's (`theirs`: it quit or fell silent): the
        /// match ENDED, counted as ENDED (no win, no loss) when its first fight began. Whatever ends it, resumed and
        /// resume_note are cleared after (rejoin_notice keeps what the rejoin's end said, [] for any other end).
        public void EndSession(string reason = "left", bool theirs = false)
        {
            bool was = InSession;
            if (InSession)
            {
                RoomSend(new GDict { ["k"] = "ev", ["e"] = "bye", ["d"] = new List<object>() });   // (Cloud.MatchRoom)
                LastEndReason = reason;
                RejoinNotice = new List<object>();
                if (Resumed && !ArenaListens())
                {
                    // (entered from the file, ended before its arena was up)
                    bool counted = GV.Truthy(ResumeNote.Get("counted", false));
                    if (theirs && SessionMulti)
                    {
                        string host = "THE HOST";
                        foreach (object entry in SessionRoster)
                        {
                            if (entry is GDict e && GV.Str(e.Get("id", "")) == SessionHostId)
                                host = GV.Str(e.Get("name", host));
                        }
                        RecordResumeLeft(true);
                        RejoinNotice = new List<object>
                        {
                            "THE HOST LEFT", host + " left while you were rejoining - THE MATCH ENDED. "
                                             + (counted ? "It counts as ENDED: no win, no loss." : "Nothing was counted."),
                        };
                    }
                    else if (theirs)
                    {
                        RejoinNotice = new List<object>
                        {
                            "OPPONENT LEFT", GV.Str(Opponent.Get("name", "PLAYER"))
                                             + " left the match while you were rejoining: it does not count as a defeat.",
                        };
                    }
                    else
                    {
                        RecordResumeLeft();
                        RejoinNotice = reason == "left" ? new List<object>() : new List<object>
                        {
                            "CONNECTION LOST", counted ? "The match could not be rejoined in time: it counts as LEFT (a defeat)."
                                : "The match could not be rejoined in time. Nothing was counted.",
                        };
                    }
                }
            }
            InSession = false;
            Resumed = false;
            ResumeNote = new GDict();
            ResumeEmit = false;
            ResumeWait = false;
            ClearResume();
            ResetAway();
            SessionTeam = new GDict();
            Markers = new GDict();
            if (SessionMulti)
                MultiReset();                // [sp-talk] (_multi_reset: a match's talk room, Cloud.MatchTalk.cs)
            PeerRtt = -1;
            PeerPings.Clear();
            Outgoing = new GDict();
            // (_direct_end(): the direct path is not ported, OWNER CHANGE: Direct stays null)
            LeaveRoom();
            if (was)
                SessionEnded?.Invoke(reason);
        }

        // (send_state, _state_by_relay, states_by_relay and _on_state_msg, the fighters' states in a match: the lan
        // lane's Cloud.MatchRoom.cs)
    }
}
