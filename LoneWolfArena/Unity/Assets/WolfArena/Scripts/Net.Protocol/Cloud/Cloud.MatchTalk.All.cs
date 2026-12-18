// sp-talk lane: Assets/WolfArena/Scripts/Net.Protocol/Cloud/Cloud.MatchTalk.All.cs, assembly WolfArena.Net.Protocol (engine-free).
// TALK TO EVERYONE IN A MATCH'S TALK ROOM WHILE TALK WITH STRANGERS IS OFF (Unity only; Core.Rules' TalkReach, owner question
// Q15). Godot's ALL (cloud.gd send_chat, send_quick and send_sticker to everyone: "chat"; send_voice: "vo") reaches every
// player of the match. A stranger is a player who is neither a teammate nor in this phone's lobby group, and a 1 vs 1's
// opponent; with STRANGERS off, talk to everyone goes out only while NO STRANGER PLAYS (NoStrangerInTalk: a team match,
// and every seat but this phone's has a claimed id that is a teammate's or a group mate's; a seat with no id yet, a
// contested one and a seat LEFT for good count too, so one unknown seat keeps it off), and then as Godot's ALL does, to
// everyone in the match, with one difference: the room's own keys come from the server room id (OnlineTalk's
// MatchTalkKeys), which the servers know too, so what goes to everyone is sealed again under this phone's ALL KEY, a
// random key given to each player of the match alone (RSA to the player's key, as the GROUP key goes: "ak"), as each
// sender's GROUP key seals its TEAM lines. Kinds: "ac" (a chat line, quick phrase or sticker: {"x", "i", "stk"} as
// Godot's "chat" carries them, sealed) and "ao" (a voice frame, sealed). A phone takes them only while it sees no
// stranger either, from a teammate or a group mate. The key goes again to a player who says "vp" (it may not have known
// this phone when the first came), a new one to everyone once one of them LEFT for good (a KICK too) or a stranger is
// seen (an unknown or contested seat), and none goes while one plays. Plain "chat", "qc", "stk" and "vo" (the room's
// keys alone) stay off until STRANGERS goes on. Per frame (TalkToAll, NoStrangerInTalk, AkTick with nothing due)
// nothing is allocated.
// Tests: CloudMatchTalkTests (WithNoStrangerTalkToEveryoneReachesEveryPlayerSealed, AStrangerInTheMatchKeepsTalkToEveryoneOff,
// AOneVsOneKeepsTalkToEveryoneOffWithAGroupMate, WhatTheMatchHudReadsEveryFrameMakesNothing).
using System;
using System.Collections.Generic;
using WolfArena.Core;
using WolfArena.Core.Crypto;

namespace WolfArena.Net.Protocol
{
    public sealed partial class Cloud
    {
        /// This phone's ALL key in the match's talk room: "aes", "mac", "raw" and "given" (the players it went to); empty:
        /// none (no talk to everyone now).
        internal GDict Ak = new GDict();
        /// The players' ALL keys given to this phone: id -> {"aes", "mac"}.
        internal GDict Akeys = new GDict();
        long akT = -100000;

        // the ALL keys of a new talk room (EnterMatchTalk, MultiReset)
        void AkReset()
        {
            Ak = new GDict();
            Akeys = new GDict();
            akT = -100000;
        }

        /// Whether talk to everyone in this match's talk room is sealed under the ALL keys (strangers' talk off: Q15).
        internal bool AllSealed()
        {
            bool strangers = Core.Rules.Net.TalkReach.STRANGERS;   // (a local: the const alone would make code unreachable)
            return !strangers && InMatchTalk();
        }

        /// Whether no stranger plays in this match's talk room (see the file's head). Allocates nothing.
        public bool NoStrangerInTalk()
        {
            if (!InMatchTalk() || GV.Int(SessionTeam.Get("size", MatchTalkRoom.NoSlot)) < 2
                || !(Multi.Get("seats") is List<object> seats) || !(Multi.Get("claims") is GDict claims))
                return false;
            long mine = GV.Int(Multi.Get("mine", MatchTalkRoom.NoSlot));
            if (mine < 0 || seats.Count < 2)
                return false;
            long myTeam = -1;
            for (int i = 0; i < seats.Count; i++)
            {
                if (seats[i] is GDict e && GV.Int(e["slot"]) == mine)
                    myTeam = GV.Int(e.Get("team", MatchTalkRoom.NoSlot));
            }
            for (int i = 0; i < seats.Count; i++)
            {
                if (!(seats[i] is GDict e))
                    return false;
                long slot = GV.Int(e["slot"]);
                if (slot == mine)
                    continue;
                string id = GV.Str(claims.Get(MatchTalkRoom.SlotKey(slot), ""));
                if (id == "")
                    return false;                     // (no id yet, or contested: who sits there is not known)
                if (myTeam >= 0 && GV.Int(e.Get("team", MatchTalkRoom.NoSlot)) == myTeam)
                    continue;                         // a teammate
                if (!GroupHas(id))
                    return false;                     // neither a teammate nor a group mate: a stranger
            }
            return true;
        }

        // whether `id` is no stranger in this match: a teammate or a group mate, in a team match
        bool NoStrangerId(string id) =>
            id != "" && GV.Int(SessionTeam.Get("size", MatchTalkRoom.NoSlot)) >= 2 && (VoiceMate(id) || GroupHas(id));

        /// Every CLAIM_ANSWER_MS in the talk room (TickMatchTalk): this phone's ALL key made while no stranger plays and
        /// given to each player that does not have it yet (not one LEFT for good); dropped once a stranger is seen.
        /// Allocates nothing unless a key is made or goes out.
        internal void AkTick(long now, bool force = false)
        {
            if (!AllSealed() || (!force && now - akT < MatchTalkRoom.CLAIM_ANSWER_MS))
                return;
            akT = now;
            if (!NoStrangerInTalk())
            {
                if (!Ak.IsEmpty())
                    Ak = new GDict();                 // (a stranger seen: the next key is a new one)
                return;
            }
            if (Ak.IsEmpty())
            {
                byte[] raw = GCrypto.GenerateRandomBytes(64);
                Ak = new GDict { ["aes"] = Slice(raw, 0, 32), ["mac"] = Slice(raw, 32, 64), ["raw"] = raw, ["given"] = new GDict() };
            }
            var given = (GDict)Ak["given"];
            var seats = (List<object>)Multi["seats"];
            var claims = (GDict)Multi["claims"];
            long mine = GV.Int(Multi.Get("mine", MatchTalkRoom.NoSlot));
            for (int i = 0; i < seats.Count; i++)
            {
                var e = (GDict)seats[i];
                long slot = GV.Int(e["slot"]);
                if (slot == mine || GV.Truthy(e.Get("left")))
                    continue;
                string id = GV.Str(claims.Get(MatchTalkRoom.SlotKey(slot), ""));
                if (id == "" || given.Has(id))
                    continue;
                string pem = MkMemberPk(id);
                var pub = new CryptoKey();
                if (pem == "" || pub.LoadFromString(pem, true) != CryptoKey.OK)
                    continue;
                RoomSend(new GDict { ["k"] = "ak", ["to"] = id, ["s"] = GStr.Base64(GCrypto.Encrypt(pub, (byte[])Ak["raw"])) });
                given[id] = true;
            }
        }

        /// The talk room's roster changed (TalkRosterBuild): a player that holds this phone's ALL key and LEFT for good (a
        /// KICK too) gets no more of it: a new one for the others.
        internal void AkRosterChanged()
        {
            if (Ak.IsEmpty() || !(Ak.Get("given") is GDict given) || !(Multi.Get("left") is GDict left))
                return;
            foreach (string id in given.Keys())
            {
                if (left.Has(id))
                {
                    Ak = new GDict();
                    akT = -100000;
                    return;
                }
            }
        }

        /// A player said "vp" (it came, or came back, maybe before it knew this phone): this phone's ALL key goes to it again.
        internal void AkAsked(string f)
        {
            if (Ak.Get("given") is GDict given && given.Has(f))
            {
                given.Erase(f);
                akT = -100000;
            }
        }

        /// "ak": a player's ALL key, RSA to this phone's key; taken from a teammate or a group mate only.
        internal void AkOn(GDict d, string f)
        {
            if (GV.Str(d.Get("to", "")) != MyId || !(d.Get("s") is string s) || GStr.Length(s) >= 1000 || Key == null
                || !NoStrangerId(f))
                return;
            byte[] raw = GCrypto.Decrypt(Key, GStr.FromBase64(s));
            if (raw.Length == 64)
                Akeys[f] = new GDict { ["aes"] = Slice(raw, 0, 32), ["mac"] = Slice(raw, 32, 64) };
        }

        /// What goes to everyone ({"x", "i", "stk"} as Godot's "chat" carries them), sealed under this phone's ALL key:
        /// "ac". False when there is no key (a stranger plays).
        internal bool AllOut(GDict line)
        {
            AkTick(clock.TicksMs, Ak.IsEmpty());      // (a key at once when the first line goes)
            if (Ak.IsEmpty())
                return false;
            RoomSend(new GDict { ["k"] = "ac", ["s"] = GStr.Base64(AkSeal(GStr.Utf8(GodotJson.Stringify(line)))) });
            return true;
        }

        /// A voice frame to everyone, sealed under this phone's ALL key: "ao" (null: no key).
        internal GDict AllVoice(byte[] frame)
        {
            AkTick(clock.TicksMs, Ak.IsEmpty());
            return Ak.IsEmpty() ? null : new GDict { ["k"] = "ao", ["s"] = GStr.Base64(AkSeal(frame)) };
        }

        /// "ac" from `f`, opened: the "chat" packet Godot would have sent ({"k": "chat", "x", "i", "stk"}), or null (no
        /// key from f, a stranger, not this phone's time to take talk to everyone, or it does not open).
        internal GDict AllLine(GDict d, string f)
        {
            if (!TalkToAll() || !NoStrangerId(f))
                return null;
            byte[] plain = AkOpen(d.Get("s"), f, NetChat.MATCH_MAX * 16 + 200);
            if (plain.Length == 0 || !(GodotJson.ParseString(GStr.FromUtf8(plain)) is GDict line))
                return null;
            var chat = new GDict { ["k"] = "chat", ["x"] = line.Get("x", "") };
            if (line.Has("i"))
                chat["i"] = line["i"];
            if (line.Has("stk"))
                chat["stk"] = line["stk"];
            return chat;
        }

        /// "ao" from `f`, opened: the frame as base64 (what "vo" carries), or null.
        internal object AllFrame(GDict d, string f)
        {
            if (!TalkToAll() || !NoStrangerId(f))
                return null;
            byte[] frame = AkOpen(d.Get("s"), f, NetVoice.MAX_B64 + 120);
            return frame.Length == 0 ? null : GStr.Base64(frame);
        }

        // VkSeal's sealing (IV, AES-256-CBC, HMAC-SHA256 over the sender too) under this phone's ALL key
        byte[] AkSeal(byte[] plain)
        {
            plain ??= Array.Empty<byte>();
            int pad = 16 - plain.Length % 16;
            var padded = new byte[plain.Length + pad];
            Buffer.BlockCopy(plain, 0, padded, 0, plain.Length);
            for (int i = plain.Length; i < padded.Length; i++)
                padded[i] = (byte)pad;
            byte[] iv = GCrypto.GenerateRandomBytes(16);
            var ctx = new AesContext();
            ctx.Start(AesContext.Mode.CbcEncrypt, Ak["aes"] as byte[], iv);
            byte[] body = Joined(iv, ctx.Update(padded));
            ctx.Finish();
            return Joined(body, GCrypto.HmacDigest(HashType.Sha256, Ak["mac"] as byte[], Joined(GStr.Utf8(MyId), body)));
        }

        // VkOpen's opening with `f`'s ALL key; empty when there is none or it does not fit (at most `most` base64 characters)
        byte[] AkOpen(object a, string f, long most)
        {
            if (!(Akeys.Get(f) is GDict key) || !(a is string text) || GStr.Length(text) > most
                || !(key.Get("aes") is byte[] aes) || !(key.Get("mac") is byte[] mac))
                return Array.Empty<byte>();
            byte[] raw = GStr.FromBase64(text);
            if (raw.Length < 16 + 16 + 32 || (raw.Length - 48) % 16 != 0)
                return Array.Empty<byte>();
            byte[] body = Slice(raw, 0, raw.Length - 32);
            if (!GCrypto.ConstantTimeCompare(GCrypto.HmacDigest(HashType.Sha256, mac, Joined(GStr.Utf8(f), body)), Slice(raw, raw.Length - 32, raw.Length)))
                return Array.Empty<byte>();
            var ctx = new AesContext();
            ctx.Start(AesContext.Mode.CbcDecrypt, aes, Slice(body, 0, 16));
            byte[] plain = ctx.Update(Slice(body, 16, body.Length));
            ctx.Finish();
            int pad = plain.Length > 0 ? plain[plain.Length - 1] : 0;
            if (pad < 1 || pad > 16)
                return Array.Empty<byte>();
            return Slice(plain, 0, plain.Length - pad);
        }
    }
}
