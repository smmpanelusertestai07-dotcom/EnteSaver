// Relay lane: Assets/WolfArena/Scripts/Net.Protocol/Cloud/Cloud.GroupVoice.cs, ported from scripts/cloud.gd at the
// Godot pin 19eeff1 (Tools/ported_from/relay.txt): the voice of the lobby's groups and custom rooms. STEP 2c ported
// _arena_listens (5376: the connection's _set_away, load_stall and _tick_room ask it). STEP 3d ports the rest: the
// GROUP keys and who counts as GROUP (cloud.gd 4917-5072: _vk_channel, _vk_out, _vk_mate_ids, _vk_sync, _vk_seal,
// _vk_open, _vk_b64, _vk_on, voice_mate, team_line_mates, voice_mates), the group's voice topic (5075-5153:
// voice_group_ready, send_group_voice, _sync_group_voice, _on_group_voice) and who sent a frame there (5156-5320:
// gv_text, _gvk_pk, _gvk_tick, _on_gvk, _gv_tag, _gv_tag_ok). _inbox_take, _inbox_waited and _bucket (5338-5399) are
// the social lane's (Cloud.Lobby.cs, its STEP 2a: the integrator's answer P3), called here.
// THE OWNER CHANGE of 5 Dec 22:40: the match room's traffic is not ported (the match server carries the match; voice
// stays end to end on the relay, design/MATCH_SERVER.txt). So what only a match room does is not here: the match
// voice's hold before a state (_tick_held_voice, _send_held_voice) is the lan lane's (Cloud.MatchRoom.Talk.cs, its
// STEP 4, for the PLAY WITHOUT INTERNET match room), and so is _vk_out's _room_send in a match ("vp" and "vk" in the
// room: RoomSend, which sends nothing for the online Cloud). What reads the match's fields (in_session, session_multi, session_roster, opponent, session_team,
// _multi.left) is ported as it is: those fields stay as cloud.gd starts them, so the answers are the lobby's, and the
// golden holds every branch to Godot's.
// THE C# DIFFERENCES: Godot's runtime errors (a dictionary without the key read, a typed variable given another type,
// `==` between a bool and another type) end the function there and its caller goes on: here the function returns
// at that point (what it did before stays done), never throwing into Process. Godot's Crypto instance (_crypto) is
// GCrypto's static functions. NetVoice's static mic_mode() and speaker_mode() read the Game autoload: here the
// Cloud's GameState (the lobby's defaults for a test's Cloud made without one). The tests replace no function (a C#
// class is sealed): they read what _publish, _subscribe and _unsubscribe sent (the packets in OutQ).
// Held to Godot by CloudGroupVoiceTests (Goldens/Relay/voice.txt, make_voice.gd).
using System;
using System.Collections.Generic;
using System.Globalization;
using WolfArena.Core;
using WolfArena.Core.Crypto;

namespace WolfArena.Net.Protocol
{
    public sealed partial class Cloud
    {
        /// (_arena_listens) Whether the match's arena listens (the 1 vs 1's event_received, an all-human match's
        /// event_from).
        internal bool ArenaListens() => EventReceived != null || EventFrom != null;

        // ---------------------------------------------------------------- the GROUP keys (cloud.gd 4917)

        /// (_vk_channel) The voice channel the GROUP keys belong to: the match room, or the group / room.
        internal string VkChannel()
        {
            if (InSession)
                return "m:" + Room;
            return !Grp.IsEmpty() ? "g:" + VoiceGid() : "";
        }

        /// (_vk_out) A GROUP-key message ("vp", "vk") to the voice channel (the match room, or the group's voice topic).
        internal void VkOut(GDict d)
        {
            if (InSession)
            {
                RoomSend(d);        // (the lan lane: the match room on a Lan's connection; online it sends nothing)
                return;
            }
            if (VoiceGroupReady())
                PublishVoice(d);
        }

        /// (_vk_mate_ids) The teammates (voice_mate) of the channel now.
        internal List<string> VkMateIds()
        {
            var ids = new List<string>();
            if (InSession && !SessionMulti)
            {
                ids.Add(GV.Str(Opponent.Get("id", "")));
            }
            else if (InSession)
            {
                // [sp-talk] in a match's talk room, a seat LEFT for good (the match server's ROSTER; a KICKed player's
                // too) is no mate for the GROUP key: _vk_sync then makes a new one for the teammates left (Godot's
                // all-human match keeps its LEFT members here: its relay room's members that left were gone from it)
                var left = InMatchTalk() ? Multi.Get("left") as GDict : null;
                foreach (object o in SessionRoster)
                {
                    if (!(o is GDict e))
                        return new List<string>();     // (a roster entry that is no Dictionary: Godot's error)
                    string id = GV.Str(e.Get("id", ""));
                    if (!(left != null && left.Has(id)))
                        ids.Add(id);
                }
            }
            else if (!Group.IsEmpty())
            {
                if (!VoiceMembers(out List<GDict> members))
                    return new List<string>();
                foreach (GDict m in members)
                    ids.Add(GV.Str(m["id"]));
            }
            var mates = new List<string>();
            foreach (string id in ids)
            {
                if (id != "" && VoiceMate(id))
                    mates.Add(id);
            }
            return mates;
        }

        /// (_vk_sync) This phone's GROUP key for the channel now (a new one in a new channel, or when a teammate is
        /// one no more), given to every teammate whose public key is known.
        internal void VkSync()
        {
            string ch = VkChannel();
            var mates = new GDict();
            foreach (string id in VkMateIds())
                mates[id] = true;
            bool fresh = GV.Str(Vk.Get("ch", "")) != ch;
            if (!(Vk.Get("mates", new GDict()) is GDict before))
                return;     // ((_vk.mates as Dictionary): null, iterated: Godot's error)
            foreach (string id in before.Keys())
            {
                if (!mates.Has(id))
                    fresh = true;
            }
            if (fresh)
            {
                byte[] raw = GCrypto.GenerateRandomBytes(64);
                Vk = new GDict
                {
                    ["aes"] = Slice(raw, 0, 32), ["mac"] = Slice(raw, 32, 64), ["raw"] = raw, ["ch"] = ch, ["mates"] = new GDict(),
                    ["given"] = new GDict(),
                };
                if (GV.Str(Vpks.Get("ch", "")) != ch)
                    Vpks = new GDict { ["ch"] = ch };
                VkOut(new GDict { ["k"] = "vp", ["pk"] = PkPem });     // (the teammates answer with theirs)
            }
            Vk["mates"] = mates;
            long now = clock.TicksMs;
            foreach (string id in mates.Keys())
            {
                if (!(Vk.Get("given") is GDict given))
                    return;     // (_vk.given missing, or no Dictionary: Godot's error)
                if (given.Has(id))
                    continue;
                string pem = GV.Str(Vpks.Get(id, ""));
                if (pem == "")
                {
                    if (!((Peers.Has(id) ? Peers[id] : Directory.Get(id, new GDict())) is GDict known))
                        return;     // (null.get(...): Godot's error)
                    pem = GV.Str(known.Get("pk", ""));
                }
                if (pem == "" || GStr.Left(GStr.Sha256Text(pem), 32) != id)
                {
                    if (!IsIntable(Vk.Get("asked", -100000L)))
                        return;     // (int() of it: Godot's error)
                    if (now - GV.Int(Vk.Get("asked", -100000L)) > 3000)
                    {
                        Vk["asked"] = now;                    // (a teammate who came later: it answers with its key)
                        VkOut(new GDict { ["k"] = "vp", ["pk"] = PkPem });
                    }
                    continue;
                }
                var pub = new CryptoKey();
                if (pub.LoadFromString(pem, true) != CryptoKey.OK)
                    continue;
                if (!(Vk.Get("raw") is byte[] vkRaw))
                    return;     // (_vk.raw missing, or no PackedByteArray: Godot's error)
                VkOut(new GDict { ["k"] = "vk", ["to"] = id, ["s"] = GStr.Base64(GCrypto.Encrypt(pub, vkRaw)), ["v"] = 2L });   // (v 2: takes TEAM lines)
                given[id] = true;
            }
        }

        /// (_vk_seal) A voice frame sealed under this phone's GROUP key: IV, AES-256-CBC, HMAC-SHA256 (over the sender
        /// too). [C#: `iv` is the tests'; the game leaves it out: 16 random bytes.]
        internal byte[] VkSeal(byte[] frame, byte[] iv = null)
        {
            frame ??= Array.Empty<byte>();
            int pad = 16 - frame.Length % 16;
            var plain = new byte[frame.Length + pad];
            Buffer.BlockCopy(frame, 0, plain, 0, frame.Length);
            for (int i = frame.Length; i < plain.Length; i++)
                plain[i] = (byte)pad;
            iv ??= GCrypto.GenerateRandomBytes(16);
            var ctx = new AesContext();
            ctx.Start(AesContext.Mode.CbcEncrypt, Vk.Get("aes") as byte[], iv);
            byte[] body = Joined(iv, ctx.Update(plain));
            ctx.Finish();
            return Joined(body, GCrypto.HmacDigest(HashType.Sha256, Vk.Get("mac") as byte[], Joined(GStr.Utf8(MyId), body)));
        }

        /// (_vk_open) A teammate's GROUP frame opened with the key it gave this phone; empty when there is none or it
        /// does not fit.
        internal byte[] VkOpen(object a, string from)
        {
            if (!(Vkeys.Get(from, new GDict()) is GDict key))
                return Array.Empty<byte>();     // (a typed Dictionary given another type: Godot's error)
            if (!(a is string text) || GStr.Length(text) > NetVoice.MAX_B64 + 120 || key.IsEmpty())
                return Array.Empty<byte>();
            if (!key.Has("ch") || GV.Str(key["ch"]) != VkChannel())
                return Array.Empty<byte>();
            byte[] raw = GStr.FromBase64(text);
            if (raw.Length < 16 + 16 + 32 || (raw.Length - 48) % 16 != 0)
                return Array.Empty<byte>();
            byte[] body = Slice(raw, 0, raw.Length - 32);
            if (!key.Has("mac") || !GCrypto.ConstantTimeCompare(
                    GCrypto.HmacDigest(HashType.Sha256, key["mac"] as byte[], Joined(GStr.Utf8(from), body)), Slice(raw, raw.Length - 32, raw.Length)))
                return Array.Empty<byte>();
            if (!key.Has("aes"))
                return Array.Empty<byte>();
            var ctx = new AesContext();
            ctx.Start(AesContext.Mode.CbcDecrypt, key["aes"] as byte[], Slice(body, 0, 16));
            byte[] plain = ctx.Update(Slice(body, 16, body.Length));
            ctx.Finish();
            int pad = plain.Length > 0 ? plain[plain.Length - 1] : 0;
            if (pad < 1 || pad > 16)
                return Array.Empty<byte>();
            return Slice(plain, 0, plain.Length - pad);
        }

        /// (_vk_b64) A teammate's GROUP frame ("vg", or a room's "gv" with "g") as the base64 of a plain frame; null
        /// from anyone else (only a teammate's key is held here anyway).
        internal object VkB64(object a, string from, bool mate)
        {
            if (!mate)
                return null;
            return GStr.Base64(VkOpen(a, from));
        }

        /// (_vk_on) "vp" (a player's public key in the voice channel: a teammate gets this phone's GROUP key, and a
        /// newcomer hears this phone's own) and "vk" (a teammate's GROUP key, RSA to this phone's key).
        internal void VkOn(GDict d, string from)
        {
            string ch = VkChannel();
            if (ch == "" || from == MyId)
                return;
            string k = GV.Str(d.Get("k", ""));
            if (k == "vp")
            {
                if (!(d.Get("pk") is string pem) || GStr.Length(pem) > 1200 || GStr.Left(GStr.Sha256Text(pem), 32) != from)
                    return;
                if (GV.Str(Vpks.Get("ch", "")) != ch)
                    Vpks = new GDict { ["ch"] = ch };
                bool known = Vpks.Has(from);
                Vpks[from] = pem;
                if (!known)
                    VkOut(new GDict { ["k"] = "vp", ["pk"] = PkPem });
                if (GV.Str(Vk.Get("ch", "")) == ch)
                {
                    if (!(Vk.Get("given") is GDict given))
                        return;     // ((_vk.given as Dictionary).erase: Godot's error)
                    given.Erase(from);                    // (it may have come back without the key)
                    VkSync();
                }
            }
            else if (k == "vk" && GV.Str(d.Get("to", "")) == MyId && d.Get("s") is string s && GStr.Length(s) < 1000 && Key != null
                     && VoiceMate(from))
            {
                byte[] raw = GCrypto.Decrypt(Key, GStr.FromBase64(s));
                if (raw.Length == 64)
                {
                    object v = d.Get("v");
                    Vkeys[from] = new GDict
                    {
                        ["aes"] = Slice(raw, 0, 32), ["mac"] = Slice(raw, 32, 64), ["ch"] = ch,
                        ["v2"] = (v is double || v is long) && GV.Float(v) >= 2.0,
                    };
                }
            }
        }

        /// (voice_mate) Whether that match or group player counts as GROUP for voice: the same team in a DUO / SQUAD
        /// match or a custom room's places, anyone in a lobby group, nobody in a 1 vs 1.
        public bool VoiceMate(string id)
        {
            if (id == MyId)
                return false;
            if (InSession)
            {
                if (!SessionMulti)
                {
                    // (a two-phone DUO / SQUAD over the 1 vs 1 session: in co-op the other phone is a teammate)
                    return id == GV.Str(Opponent.Get("id", "")) && GV.Truthy(SessionTeam.Get("coop", false));
                }
                // [sp-talk] Godot's `sides` without a dictionary made (the match HUD asks every frame): an id's last entry counts
                long theirSide = 0, mySide = 0;
                bool hasTheirs = false, hasMine = false;
                foreach (object o in SessionRoster)
                {
                    if (!(o is GDict e) || !IsIntable(e.Get("team", MatchTalkRoom.NoSlot)))
                        return false;     // (a roster entry that is no Dictionary, int() of its team: Godot's error)
                    string at = GV.Str(e.Get("id", ""));
                    long team = GV.Int(e.Get("team", MatchTalkRoom.NoSlot));
                    if (at == id)
                    {
                        theirSide = team;
                        hasTheirs = true;
                    }
                    if (at == MyId)
                    {
                        mySide = team;
                        hasMine = true;
                    }
                }
                return hasTheirs && hasMine && theirSide == mySide;
            }
            if (Group.IsEmpty() || !GroupHas(id))
                return false;
            if (!InRoom())
                return true;
            if (!VoiceMembers(out List<GDict> members))
                return false;
            var teams = new Dictionary<string, long>(StringComparer.Ordinal);
            foreach (GDict m in members)
            {
                if (!IsIntable(m.Get("team", -1L)))
                    return false;
                teams[GV.Str(m["id"])] = GV.Int(m.Get("team", -1L));
            }
            return (teams.TryGetValue(id, out long side) ? side : -2) == (teams.TryGetValue(MyId, out long mine) ? mine : -3);
        }

        /// (team_line_mates) The live teammates in the match and how many of them take TEAM lines ("tc", "tq", "tm"):
        /// builds from 1.10 say "v": 2 in the GROUP key they give ("vk"); 1.9.1 drops those kinds. [n, takers]
        public (long Mates, long Takers) TeamLineMates()
        {
            if (InSession && SessionMulti)
                return TeamLineMatesInRoom();     // [sp-talk] (the match HUD asks every frame: nothing made)
            string ch = VkChannel();
            long n = 0, ok = 0;
            foreach (string id in VkMateIds())
            {
                if (InSession && SessionMulti && Multi.Get("left", new GDict()) is GDict left && left.Has(id))
                    continue;
                n += 1;
                if (!(Vkeys.Get(id, new GDict()) is GDict k))
                    return (0, 0);     // (a typed Dictionary given another type: Godot's error)
                if (GV.Truthy(k.Get("v2", false)) && GV.Str(k.Get("ch", "")) == ch)
                    ok += 1;
            }
            return (n, ok);
        }

        /// [sp-talk] team_line_mates in a match room (the talk room's: Cloud.MatchTalk.cs) as the lines above count it
        /// (_vk_mate_ids over session_roster, _multi.left, _vkeys' "v2" for the channel "m:" + room), with no list,
        /// dictionary or text made.
        (long Mates, long Takers) TeamLineMatesInRoom()
        {
            long n = 0, ok = 0;
            var left = Multi.Get("left") as GDict;
            foreach (object o in SessionRoster)
            {
                if (!(o is GDict e))
                    return (0, 0);     // (_vk_mate_ids: a roster entry that is no Dictionary, no mates)
                string id = GV.Str(e.Get("id", ""));
                if (id == "" || !VoiceMate(id) || (left != null && left.Has(id)))
                    continue;
                n += 1;
                object kv = Vkeys.Get(id);
                if (kv == null)
                    continue;          // (_vkeys.get(id, {}): no key from it yet)
                if (!(kv is GDict k))
                    return (0, 0);     // (a typed Dictionary given another type: Godot's error)
                if (GV.Truthy(k.Get("v2")) && RoomChannel(GV.Str(k.Get("ch", ""))))
                    ok += 1;
            }
            return (n, ok);
        }

        // whether `ch` is _vk_channel() in a session ("m:" + room), with no text made
        bool RoomChannel(string ch) =>
            ch.Length == Room.Length + 2 && ch.StartsWith("m:", StringComparison.Ordinal)
            && string.CompareOrdinal(ch, 2, Room, 0, Room.Length) == 0;

        /// (voice_mates) How many players count as GROUP for voice (voice_mate) in the match, or else the group.
        public long VoiceMates()
        {
            long n = 0;
            if (InSession && !SessionMulti)
            {
                n = VoiceMate(GV.Str(Opponent.Get("id", ""))) ? 1 : 0;
            }
            else if (InSession)
            {
                var left = Multi.Get("left") as GDict;     // [sp-talk] (no dictionary made a frame: none is Godot's {} here)
                foreach (object o in SessionRoster)
                {
                    if (!(o is GDict e))
                        return 0;
                    string id = GV.Str(e.Get("id", ""));
                    if (VoiceMate(id) && !(left != null && left.Has(id)))
                        n += 1;
                }
            }
            else if (!Group.IsEmpty())
            {
                if (!VoiceMembers(out List<GDict> members))
                    return 0;
                foreach (GDict m in members)
                {
                    if (VoiceMate(GV.Str(m["id"])))
                        n += 1;
                }
            }
            return n;
        }

        // ---------------------------------------------------------------- the group's voice topic (cloud.gd 5075)

        /// (voice_group_ready) A lobby group or custom room this phone is in, with someone else, on a live relay:
        /// voice goes there.
        public bool VoiceGroupReady() => Connected && InGroup() && !GV.Truthy(Grp.Get("joining", false));

        /// (send_group_voice) One voice frame to the group or room (its own topic, ROOT/g/<gid>/v, inside the group's
        /// encryption; builds before 1.9 never subscribe to it). group_only: only the own side of a room. While the
        /// link stalls (relay_stalled) the frame is dropped.
        public bool SendGroupVoice(byte[] frame, bool groupOnly = false)
        {
            if (!VoiceGroupReady() || !NetVoice.FrameOk(frame))
                return false;
            if (RelayStalled(clock.TicksMs))
            {
                RelayStallDrops += 1;           // (late by the stall: no use)
                return false;
            }
            var d = new GDict { ["k"] = "gv", ["a"] = GStr.Base64(frame) };
            if (groupOnly)
            {
                VkSync();
                d = new GDict { ["k"] = "gv", ["g"] = true, ["s"] = GStr.Base64(VkSeal(frame)) };
            }
            PublishVoice(d);
            return true;
        }

        /// The group's voice topic gets `d` under this phone's next counter, with its tags (_gv_tag), sealed with the
        /// group's keys: the last three lines of send_group_voice and _vk_out.
        void PublishVoice(GDict d)
        {
            if (!IsIntable(Grp.Get("seq")))
                return;     // (int(_grp.seq) of a missing key: Godot's error)
            long seq = GV.Int(Grp["seq"]) + 1;
            Grp["seq"] = seq;
            GvTag(d, seq);
            Publish(ROOT + "/g/" + VoiceGid() + "/v", Seal(d, MyId, seq, Grp.Get("aes") as byte[], Grp.Get("mac") as byte[]));
        }

        /// (_sync_group_voice) The group's voice topic is listened to while this phone is in a group with the SPEAKER
        /// on (and left at once when it goes OFF: the relay then sends nothing).
        internal void SyncGroupVoice()
        {
            string want = "";
            if (Connected && !Grp.IsEmpty() && (SpeakerModeNow() != NetVoice.OFF || MicModeNow() == NetVoice.GROUP) && !InSession)
                want = ROOT + "/g/" + VoiceGid() + "/v";
            if (!Connected)
                GvTopic = "";
            if (want == GvTopic)
                return;
            if (GvTopic != "" && Connected)
                Unsubscribe(GvTopic);
            GvTopic = want;
            if (want != "")
                Subscribe(want);
        }

        /// (_on_group_voice) A group member's voice frame: a member's, not replayed, at most NetVoice.MAX_FRAMES_S a
        /// second, a GROUP one only from the own side.
        internal void OnGroupVoice(byte[] payload)
        {
            if (Grp.IsEmpty())
                return;
            GDict d = Unseal(payload, Grp.Get("aes") as byte[], Grp.Get("mac") as byte[]);
            string k = GV.Str(d.Get("k", ""));
            if (d.IsEmpty() || (k != "gv" && k != "vp" && k != "vk"))
                return;
            string f = GV.Str(d["f"]);
            if (f == MyId || (game != null && game.IsBlocked(f)) || !GroupHas(f))
                return;
            if (!(Grp.Get("vtheir", new GDict()) is GDict seen) || !d.Has("n"))
                return;     // (a typed Dictionary given another type, int(d.n) without "n": Godot's error)
            long n = GV.Int(d["n"]);
            if (!IsIntable(seen.Get(f, -1L)) || n <= GV.Int(seen.Get(f, -1L)))
                return;
            if (!(Grp.Get("vi", new GDict()) is GDict tagKeys) || !(tagKeys.Get(f, Array.Empty<byte>()) is byte[] vk))
                return;     // (null.get, or a typed PackedByteArray given another type: Godot's error)
            if (vk.Length > 0 && !GvTagOk(d, f, n, vk))
                return;                       // not from f: another member speaking (or silencing f) in its name
            seen[f] = n;
            Grp["vtheir"] = seen;
            if (k != "gv")
            {
                if (Bucket("gk" + f, 2.0, 6.0))
                    VkOn(d, f);
                return;
            }
            object a = d.Get("a");
            bool mate = VoiceMate(f);
            object g = d.Get("g");
            if (g != null && !(g is bool))
                return;     // (d.get("g") == true: `==` between a bool and another type, Godot's error)
            if (g is bool gb && gb)
                a = VkB64(d.Get("s"), f, mate);    // (the own side's key only)
            if (!(a is string text) || GStr.Length(text) > NetVoice.MAX_B64
                || !Bucket("gv" + f, NetVoice.MAX_FRAMES_S, NetVoice.MAX_FRAMES_S))
                return;
            byte[] frame = GStr.FromBase64(text);
            if (NetVoice.FrameOk(frame))
                VoiceFrom?.Invoke(frame, f, mate);
        }

        // ---------------------------------------------------------------- the group's voice topic: who sent it (cloud.gd 5193)
        // The group's voice topic (ROOT/g/<gid>/v) is sealed with the group's keys, which every member holds,
        // and a frame names its own sender: without more, any member could speak in another's name there, or
        // silence it with one frame carrying a huge counter. So each member of this build gives every other
        // member whose key it knows a key of their own pair (32 random bytes, RSA-wrapped to that member's key)
        // in a "gvk" {"w": {id: wrap}} in the group room, signed as everything it says there (_group_packet; a
        // room's host signs its "gvk" too), and puts "gt" on whatever it sends on the voice topic: for each
        // member it gave a key, the first 2 bytes of that member's id and 6 bytes of HMAC-SHA256 under that
        // pair's key over gv_text. A member that holds a sender's key takes nothing under its id there without
        // its tag, checked before the counter moves. A member of a build up to 1.11.0 sends no "gvk" and no
        // tags: its frames count as before; it ignores both.

        /// (gv_text) What a voice-topic tag covers: the group, the sender, the counter and the message without "gt",
        /// "f" and "n", as its JSON reads once parsed (`parsed`: it was; the same text on both phones).
        public static string GvText(string gid, string from, long n, GDict d, bool parsed)
        {
            GDict body = d.Duplicate();
            body.Erase("gt");
            body.Erase("f");
            body.Erase("n");
            string text = parsed ? GodotJson.Stringify(body) : GodotJson.Stringify(GodotJson.ParseString(GodotJson.Stringify(body)));
            return "gv|" + gid + "|" + from + "|" + n.ToString(CultureInfo.InvariantCulture) + "|" + text;
        }

        /// (_gvk_pk) A group member's public key to wrap a voice key to: any text this phone holds whose hash is the
        /// member's id (only that member can open the wrap); "" when none.
        internal string GvkPk(string id)
        {
            bool lead = id == GV.Str(Group.Get("leader", ""));
            if (!(Peers.Get(id, new GDict()) is GDict peer) || !(Directory.Get(id, new GDict()) is GDict listed))
                return "";     // ((x as Dictionary).get: null.get, Godot's error)
            object[] texts =
            {
                MemberKey(id), peer.Get("pk", ""), listed.Get("pk", ""), Vpks.Get(id, ""),
                lead ? Grp.Get("lpk", "") : "", lead ? Grp.Get("host_pk", "") : "",
            };
            foreach (object pem in texts)
            {
                if (pem is string text && text != "" && GStr.Left(GStr.Sha256Text(text), 32) == id && KeyTextOk(text))
                    return text;
            }
            return "";
        }

        /// (_gvk_tick) Every frame in a group (let in): a key for each member whose key this phone knows and gave none
        /// yet, and this phone's "gvk" when that changed (at most two a second) and every GVK_EVERY_MS for GVK_FOR_MS
        /// after (a message sent before a member listened is lost).
        internal void GvkTick(long now)
        {
            if (Key == null)
                return;
            if (!Grp.Has("vo"))
            {
                Grp["vo"] = new GDict();
                Grp["vw"] = new GDict();
                Grp["vt"] = -100000L;
                Grp["v0"] = -100000L;
                Grp["vd"] = false;
            }
            List<object> members = null;
            if (!(Grp["vo"] is GDict vo) || !(Grp.Get("vw") is GDict vw) || (members = VoiceMembersNow()) == null)
                return;     // (a typed Dictionary given another type, or no group.members: Godot's error)
            foreach (object o in members)
            {
                var m = (GDict)o;
                string id = GV.Str(m["id"]);
                if (id == MyId || vo.Has(id))
                    continue;
                string pem = GvkPk(id);
                var pub = new CryptoKey();
                if (pem == "" || pub.LoadFromString(pem, true) != CryptoKey.OK)
                    continue;
                byte[] k = GCrypto.GenerateRandomBytes(32);
                vo[id] = k;
                vw[id] = GStr.Base64(GCrypto.Encrypt(pub, k));
                Grp["vd"] = true;
                Grp["v0"] = now;
            }
            if (!IsIntable(Grp.Get("vt")) || !IsIntable(Grp.Get("v0")))
                return;     // (int() of a missing key: Godot's error)
            long vt = GV.Int(Grp["vt"]), v0 = GV.Int(Grp["v0"]);
            bool due = (GV.Truthy(Grp.Get("vd")) && now - vt >= 500) || (now - v0 <= GVK_FOR_MS && now - vt >= GVK_EVERY_MS);
            if (vw.IsEmpty() || !due)
                return;
            Grp["vd"] = false;
            Grp["vt"] = now;
            var w = new GDict();
            foreach (object o in members)
            {
                string id = GV.Str(((GDict)o)["id"]);
                if (vw.Has(id))
                    w[id] = vw[id];
            }
            if (!w.IsEmpty())
                GroupSend(new GDict { ["k"] = "gvk", ["w"] = w });
        }

        /// (_on_gvk) A member's proven "gvk": its key for its tags to this phone (decrypted once per new wrap). No wrap
        /// for this phone (it does not know this phone's key) means its frames count unproven, as before.
        internal void OnGvk(string f, GDict d)
        {
            if (!(d.Get("w") is GDict w) || w.Count > MK_MAX_W)
                return;
            if (!Grp.Has("vi"))
            {
                Grp["vi"] = new GDict();
                Grp["vwi"] = new GDict();
            }
            if (!(Grp["vi"] is GDict vi) || !(Grp.Get("vwi") is GDict vwi))
                return;     // ((_grp.vwi as Dictionary): null, Godot's error)
            if (!(w.Get(MyId) is string mine) || GStr.Length(mine) > 400)
            {
                vi.Erase(f);
                vwi.Erase(f);
                return;
            }
            if (mine == GV.Str(vwi.Get(f, "")) || !Bucket("gvk" + f, 1.0, 3.0))
                return;                       // (its same key again: no decrypt)
            byte[] k = GCrypto.Decrypt(Key, GStr.FromBase64(mine));
            if (k.Length == 32)
            {
                vi[f] = k;
                vwi[f] = mine;
            }
        }

        /// (_gv_tag) This phone's tags on what it sends on the group's voice topic (none while it gave no key).
        internal void GvTag(GDict d, long n)
        {
            d.Erase("gt");
            if (!(Grp.Get("vo", new GDict()) is GDict vo))
                return;     // (a typed Dictionary given another type: Godot's error)
            if (vo.IsEmpty())
                return;
            byte[] text = GStr.Utf8(GvText(VoiceGid(), MyId, n, d, false));
            var tags = new List<byte>();
            foreach (string id in vo.Keys())
            {
                tags.AddRange(GStr.HexDecode(GStr.Left(id, 4)));
                tags.AddRange(Slice(GCrypto.HmacDigest(HashType.Sha256, vo[id] as byte[], text), 0, 6));
            }
            d["gt"] = GStr.Base64(tags.ToArray());
        }

        /// (_gv_tag_ok) True when `d` (from `f`, its counter `n`) carries the tag f's key for this phone makes.
        internal bool GvTagOk(GDict d, string f, long n, byte[] key)
        {
            if (!(d.Get("gt") is string gt) || GStr.Length(gt) > 160)
                return false;
            byte[] tags = GStr.FromBase64(gt);
            if (tags.Length == 0 || tags.Length % 8 != 0)
                return false;
            byte[] me = GStr.HexDecode(GStr.Left(MyId, 4));
            byte[] want = Slice(GCrypto.HmacDigest(HashType.Sha256, key, GStr.Utf8(GvText(VoiceGid(), f, n, d, true))), 0, 6);
            for (int at = 0; at < tags.Length; at += 8)
            {
                if (SameBytes(Slice(tags, at, at + 2), me) && GCrypto.ConstantTimeCompare(want, Slice(tags, at + 2, at + 8)))
                    return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- the port's helpers

        /// String(_grp.gid) (social's group code gives every group its gid; "" without one).
        string VoiceGid() => GV.Str(Grp.Get("gid", ""));

        /// group.members as the Dictionaries it holds: false where Godot's `for m: Dictionary in group.members`
        /// and its String(m.id) error (no "members", an entry that is no Dictionary or has no "id").
        bool VoiceMembers(out List<GDict> members)
        {
            members = new List<GDict>();
            if (!(Group.Get("members") is List<object> list))
                return false;
            foreach (object o in list)
            {
                if (!(o is GDict m) || !m.Has("id"))
                    return false;
                members.Add(m);
            }
            return true;
        }

        /// VoiceMembers' check without its copy, for GvkTick (every frame in a group: AGENTS.txt, nothing allocated a
        /// frame): group.members when each is a Dictionary with an "id", else null (Godot's error in `for m: Dictionary`).
        List<object> VoiceMembersNow()
        {
            if (!(Group.Get("members") is List<object> list))
                return null;
            foreach (object o in list)
            {
                if (!(o is GDict m) || !m.Has("id"))
                    return null;
            }
            return list;
        }

        /// Whether int(v) is no error in Godot (a number, a bool or a String; not null, an array or a dictionary).
        static bool IsIntable(object v) => GV.IsNum(v) || v is bool || v is string;

        /// NetVoice.speaker_mode() and mic_mode() (Game.settings): the Cloud's GameState; the defaults (ALL, OFF) for a
        /// test's Cloud made without one.
        int SpeakerModeNow() => game != null ? NetVoice.SpeakerMode(game) : NetVoice.ALL;

        int MicModeNow() => game != null ? NetVoice.MicMode(game) : NetVoice.OFF;

        static byte[] Joined(byte[] a, byte[] b)
        {
            a ??= Array.Empty<byte>();
            b ??= Array.Empty<byte>();
            var all = new byte[a.Length + b.Length];
            Buffer.BlockCopy(a, 0, all, 0, a.Length);
            Buffer.BlockCopy(b, 0, all, a.Length, b.Length);
            return all;
        }

        static bool SameBytes(byte[] a, byte[] b)
        {
            if (a.Length != b.Length)
                return false;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i])
                    return false;
            }
            return true;
        }
    }
}
