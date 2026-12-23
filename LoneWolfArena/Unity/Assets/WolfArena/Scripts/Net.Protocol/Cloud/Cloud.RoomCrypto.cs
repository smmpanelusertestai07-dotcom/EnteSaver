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
// THIS PORT ONLY, at the end: NEW KEYS for a group or a room when its leader puts somebody out (GroupKeys;
// Tools/ported_from/gap_social.txt A ROOM CHANGES ITS KEYS). Tests: CloudRoomFlowTests, CloudGroupCodeTests.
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
    /// A group's new keys on their way (Cloud's NEW KEYS below). Cloud's own declarations stay cloud.gd's (CloudFieldsTests).
    static class GroupKeys
    {
        /// The leader's message with them: {"g": their number in the group's life (1, 2, ...), "w": {id: the 32 + 32 bytes wrapped for
        /// that player's key}, "pk": the leader's key}, signed as it signs its other messages ("sg").
        internal const string KIND = "gkey";
        /// How many former pairs a phone keeps: who has not heard of a change speaks under one of them.
        internal const int KEPT = 4;
        /// What a player who was put out says for this long was on its way then: he is not told once more for it.
        internal const long AGAIN_MS = 2000;
    }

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

        // ---------------------------------------------------------------- NEW KEYS [C#: not in cloud.gd]
        // A group's keys (a custom room is a group) are made with it, and everyone who is let in gets them; in the Godot game they
        // stay for its life. Here they change when the leader puts somebody out (KickFromGroup: REMOVE, a room's KICK, BLOCK), also
        // one who was let in and is not in the list (DropPlayer: a BLOCK of a player who has gone, or is on the way in): the
        // leader makes new ones and says them once, under the ones so far, wrapped for each player who is in or on the way in,
        // and what is said from then on is sealed with them. Nobody has to be there at that moment: a phone keeps the former keys,
        // and what still comes under them counts with its sender's own signature alone (a line that was on its way), and gets a
        // player who has missed the change the new ones, from the leader, under the keys that player has. In _grp: "kg" the
        // keys' number (none: 0), "old" the former pairs, the last one first; the leader's "pks" (id -> the key a player was let
        // in with), "wraps" (id -> the keys of now, wrapped for it) and "out" (id -> when it was put out).

        /// The leader lets `id` in, whose public key is `pk` (an invite, the group's code, a room's password): new keys are
        /// wrapped for it.
        void LetIn(string id, string pk) => GrpTable("pks")[id] = pk;

        /// New keys for this phone's group, which `put` (going, or gone) does not get. The caller's roster, if there is one, goes
        /// out under them.
        void NewGroupKeys(string put)
        {
            byte[] keys = GCrypto.GenerateRandomBytes(64);
            var wraps = new GDict();
            foreach (GDict m in GroupList())
            {
                string id = GV.Str(m.Get("id", ""));
                if (id != put)
                    WrapGroupKeys(wraps, id, keys);
            }
            foreach (string id in GrpTable("invited").Keys())
            {
                if (id != put)
                    WrapGroupKeys(wraps, id, keys);
            }
            GrpTable("pks").Erase(put);
            long number = GV.Int(Grp.Get("kg", 0L)) + 1;
            if (!wraps.IsEmpty())
                GroupSend(GroupKeysMsg(number, wraps));
            TakeGroupKeys(keys, number);
            Grp["wraps"] = wraps;
        }

        /// `keys` for the player `id` into `wraps` (nothing for this phone, or for one whose public key it does not have).
        void WrapGroupKeys(GDict wraps, string id, byte[] keys)
        {
            if (id == MyId)
                return;
            string pk = LetInKey(id);
            var pub = new CryptoKey();
            if (pk == "" || pub.LoadFromString(pk, true) != CryptoKey.OK)
                return;
            byte[] wrap = GCrypto.Encrypt(pub, keys);
            if (wrap.Length > 0)
                wraps[id] = GStr.Base64(wrap);
        }

        string LetInKey(string id)
        {
            string pk = GV.Str(GrpTable("pks").Get(id, ""));
            return pk != "" ? pk : GvkPk(id);
        }

        internal GDict GroupKeysMsg(long number, GDict wraps) =>
            new GDict { { "k", GroupKeys.KIND }, { "g", number }, { "w", wraps }, { "pk", PkPem } };

        /// The group's keys from now on; the ones so far are its last former pair.
        void TakeGroupKeys(byte[] keys, long number)
        {
            List<object> old = Grp.Get("old") as List<object> ?? new List<object>();
            old.Insert(0, new GDict { { "aes", Grp.Get("aes") }, { "mac", Grp.Get("mac") } });
            if (old.Count > GroupKeys.KEPT)
                old.RemoveAt(old.Count - 1);
            Grp["old"] = old;
            Grp["aes"] = Slice(keys, 0, 32);
            Grp["mac"] = Slice(keys, 32, 64);
            Grp["kg"] = number;
        }

        /// The leader's new keys, its signature checked (OnGroup): taken once each, never an older pair than this phone has. Its
        /// beat (on the way in: its ask) goes out under them at once.
        void OnGroupKeys(GDict d)
        {
            long number = AnswerCounter(d.Get("g"));
            if (Key == null || number <= GV.Int(Grp.Get("kg", 0L)) || !(d.Get("w") is GDict w) || w.Count > MK_MAX_W
                || !(w.Get(MyId) is string mine) || GStr.Length(mine) > 400 || !Bucket("gkey", 1.0, 4.0))
                return;
            byte[] keys = GCrypto.Decrypt(Key, GStr.FromBase64(mine));
            if (keys.Length != 64)
                return;
            TakeGroupKeys(keys, number);
            GrpBeatT = 0.0;
            GrpJoinT = 0.0;
        }

        /// A packet in the group's room that the keys of now do not open: opened with a former pair (`keys`), or {}. A member who
        /// hears one that none opens has perhaps missed new keys: its beat, at once, asks its leader for them.
        GDict UnsealFormer(byte[] payload, out GDict keys)
        {
            if (Grp.Get("old") is List<object> old)
            {
                foreach (object o in old)
                {
                    keys = (GDict)o;
                    GDict d = Unseal(payload, keys.Get("aes") as byte[], keys.Get("mac") as byte[]);
                    if (!d.IsEmpty())
                        return d;
                }
            }
            keys = null;
            if (GV.Str(Group.Get("leader", "")) != MyId && Bucket("gbeat", 0.3, 1.0))
                GrpBeatT = 0.0;
            return new GDict();
        }

        /// Whether what `f` (a member, or one on the way in) said under the former `keys` counts: signed by that player, and not
        /// heard before. The leader gives `f` the keys of now again, under those, and the roster behind them. (The leader's own
        /// words under former keys are those, for another player.) These signatures are checked on a budget of their own ("gF"):
        /// however much comes under former keys, what the members say under the keys of now is checked as ever ("gM": OnGroup).
        bool FormerCounts(GDict d, string f, GDict keys)
        {
            bool leads = GV.Str(Group.Get("leader", "")) == MyId;
            if (!leads && f == GV.Str(Group.Get("leader", "")))
                return false;
            long n = GV.Int(d["n"]);
            if (n <= GV.Int(GrpTable("their").Get(f, -1L)) || !(d.Get("sg") is string sg) || !Bucket("gF", 20.0, 20.0)
                || !VerifySigned(leads ? LetInKey(f) : MemberKey(f), GroupMsgText(GV.Str(Grp.Get("gid", "")), f, n, d), sg))
                return false;
            if (leads && Bucket("gkey" + f, 0.5, 2.0))
            {
                GDict wraps = GrpTable("wraps");
                if (!wraps.Has(f))
                    WrapGroupKeys(wraps, f, Joined(Grp.Get("aes") as byte[], Grp.Get("mac") as byte[]));
                if (wraps.Has(f))
                {
                    GroupSend(GroupKeysMsg(GV.Int(Grp.Get("kg", 0L)), new GDict { { f, wraps[f] } }), keys);
                    GroupRoster();
                }
            }
            return true;
        }

        /// The leader hears `f`, whom it put out, under the former `keys`: a while after that, so `f` was away when it was told, and
        /// it is told again.
        void StillThere(string f, GDict keys)
        {
            if (GrpTable("out").Get(f) is long ms && clock.TicksMs - ms > GroupKeys.AGAIN_MS && Bucket("gout" + f, 0.2, 1.0))
                GroupSend(new GDict { { "k", "gkick" }, { "id", f } }, keys);
        }

        /// A public key as text off the wire, when it is the player `id`'s (its hash is the id); else "".
        static string KeyOf(object pk, string id) =>
            pk is string text && KeyTextOk(text) && GStr.Left(GStr.Sha256Text(text), 32) == id ? text : "";

        /// Whether `d` is `from`'s "dec" to this group's invite: tagged with the keys the invite brought, the group's of now or
        /// former ones.
        bool GroupInviteDeclined(GDict d, string from)
        {
            object gid = Grp.Get("gid");
            if (Tagged(d, new GDict { { "mac", Grp.Get("mac") }, { "room", gid } }, "dec", from))
                return true;
            if (Grp.Get("old") is List<object> old)
            {
                foreach (object o in old)
                {
                    if (Tagged(d, new GDict { { "mac", ((GDict)o).Get("mac") }, { "room", gid } }, "dec", from))
                        return true;
                }
            }
            return false;
        }
    }
}
