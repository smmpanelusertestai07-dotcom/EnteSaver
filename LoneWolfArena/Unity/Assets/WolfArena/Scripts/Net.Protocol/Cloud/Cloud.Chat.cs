// Social lane, STEP 2b: Assets/WolfArena/Scripts/Net.Protocol/Cloud/Cloud.Chat.cs, ported from scripts/cloud.gd at the Godot
// pin 19eeff1 (Tools/ported_from/social.txt): "friends chat (NetChat)" (cloud.gd 3217-3314): send_friend_chat,
// send_group_chat, _on_gchat, friend_key and _on_friend_chat, over NetChat (Chat/NetChat.cs: a friend's message sealed
// and opened, the friends' messages kept in user://chat.json, the TEAM / ROOM chat kept in memory).
// Their fields (_fchat_ms, _gchat_ms, _inbox_budget, _grp, group, peers, directory, _key, _pk_pem, my_id, _connected) are
// Cloud.cs's, and so are the signals friend_chat_changed and group_chat_changed (FriendChatChanged, GroupChatChanged).
// Held to the Godot tests by Tests/Net.Protocol/Social/CloudChatTests.cs.
// The C# differences:
// - A Cloud made without a GameState (the relay lane's own tests make one: they run the link, not the game) reads no
//   friend's message: what the relay hands over on fm/<me>/<them> (OnFriendChat) is left alone there, neither read nor
//   deleted. The chat screens call the rest on the game's Cloud, which always has one (RegisterNet).
// - THE CARRY-OVER WINDOW (Cloud.Friends.cs's top): while the profile is read-only, a message from a player this phone
//   asked to be friends (friend_out) is not deleted unread as a stranger's: their answer may wait on the relay too
//   (Cloud.Cards.cs's OnWaiting keeps it there then), so the message stays there unread, read at a later connection
//   once the answer has made them a friend here.
// - NetChat reads the rest of the game (is_friend, is_blocked, settings, verify_signed, autotest) through NetChat.Link:
//   the App sets it once GameState and Cloud exist, before the relay can hand over a message (NetChat.cs).
// - Game.* is the GameState; Time.get_ticks_msec() is the IClock's TicksMs, and int(Time.get_unix_time_from_system()) GV.Int
//   of its UnixTime (toward zero, as int() does); String.length() is GStr.Length (code points, as Godot counts them).
// - Where Godot would stop the function with a script error on state the code itself keeps (a group without
//   "members" or "gid", a member without "id", a peer or a card without "pk"), this reads it with Get and goes on with
//   the empty value.
// - What goes to the group's room (_group_send: the room's encryption and sequence, the leader's signature) is
//   Cloud.Seek.cs's (STEP 3): until then GroupSend at the end of this file does nothing, so a TEAM / ROOM line is kept
//   and shown here but reaches no member. Nothing makes a group before STEP 3 either.
using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Net.Protocol
{
    public sealed partial class Cloud
    {
        // ---------------------------------------------------------------- friends chat (NetChat) (cloud.gd 3217-3314)

        /// A chat message to a friend (NetChat): encrypted to their public key, signed, left on the relay
        /// for them (retained: the last unread one waits while they are offline). "" when it went out,
        /// else why not: "OFFLINE", "OFF" (FRIENDS CHAT is off), "NOT A FRIEND", "EMPTY", "WAIT" (one a
        /// second), "NO KEY" (their key is not known yet: it comes with their player card).
        public string SendFriendChat(string id, string text)
        {
            if (!GV.Truthy(game.Settings.Get("friend_chat", true)))
                return "OFF";
            if (!game.IsFriend(id) || game.IsBlocked(id))
                return "NOT A FRIEND";
            if (!Connected || Key == null)
                return "OFFLINE";
            string line = NetChat.Clean(text, NetChat.FRIEND_MAX);
            if (line == "")
                return "EMPTY";
            long now = clock.TicksMs;
            if (FchatMs > 0 && now - FchatMs < NetChat.FRIEND_RATE_MS)
                return "WAIT";
            long ts = Math.Max(GV.Int(clock.UnixTime), NetChat.LastSent(id) + 1);
            GDict d = NetChat.Seal(line, MyId, id, ts, FriendKey(id), Key, PkPem);
            if (d.IsEmpty())
                return "NO KEY";
            FchatMs = now;
            Publish(ROOT + "/fm/" + id + "/" + MyId, GStr.Utf8(GodotJson.Stringify(d)), true);
            NetChat.Add(id, ts, true, line);
            return "";
        }

        /// TEAM / ROOM chat: a line to every member of this phone's group (a custom room is one too) over
        /// the group room's own end-to-end encryption ("gchat" {x: text, ts}); "" when it went, else why not
        /// ("NO GROUP", "OFFLINE", "EMPTY", "WAIT": one a second). Builds before this one ignore "gchat".
        /// [C#: what goes to the room is GroupSend's, Cloud.Seek.cs's: STEP 3 (the top).]
        public string SendGroupChat(string text)
        {
            if (Grp.IsEmpty() || GV.Truthy(Grp.Get("joining", false)))
                return "NO GROUP";
            if (!Connected)
                return "OFFLINE";
            string line = NetChat.Clean(text, NetChat.FRIEND_MAX);
            if (line == "")
                return "EMPTY";
            long now = clock.TicksMs;
            if (GchatMs > 0 && now - GchatMs < NetChat.FRIEND_RATE_MS)
                return "WAIT";
            GchatMs = now;
            long ts = GV.Int(clock.UnixTime);
            GroupSend(new GDict { { "k", "gchat" }, { "x", line }, { "ts", ts } });
            NetChat.GroupAdd(GV.Str(Grp.Get("gid", "")), ts, true, GV.Str(game.Profile.Get("name", "")), line, MyId);
            GroupChatChanged?.Invoke();
            return "";
        }

        /// (_on_gchat) A member's "gchat": cleaned again, at most one a second from each member (the rest dropped).
        internal void OnGchat(string f, GDict d)
        {
            if (!(d.Get("x") is string x) || GStr.Length(x) > NetChat.FRIEND_MAX * 4)
                return;
            string line = NetChat.Clean(x, NetChat.FRIEND_MAX);
            if (line == "" || !Bucket("gc" + f, 1.0, 3.0))
                return;
            string who = "PLAYER";
            if (Group.Get("members") is List<object> members)
            {
                foreach (object o in members)
                {
                    if (o is GDict m && GV.Str(m.Get("id", "")) == f)
                        who = GV.Str(m.Get("name", "PLAYER"));
                }
            }
            NetChat.GroupAdd(GV.Str(Grp.Get("gid", "")), GV.Int(clock.UnixTime), false, who, line, f);
            GroupChatChanged?.Invoke();
        }

        /// A friend's public key: from the lobby, their player card or their last message.
        public string FriendKey(string id)
        {
            if (Peers.Has(id))
                return Peers[id] is GDict p ? GV.Str(p.Get("pk", "")) : "";
            if (Directory.Has(id))
                return Directory[id] is GDict c ? GV.Str(c.Get("pk", "")) : "";
            return NetChat.CachedKey(id);
        }

        /// (_on_friend_chat) A friend's message that waited for this phone (or came now): checked
        /// (NetChat.OpenMessage), kept, and deleted from the relay. From anyone who is not a friend, a blocked player,
        /// or with FRIENDS CHAT off, it is deleted unread. [C#: no GameState, not read (the top); while the profile is
        /// read-only, one from a player this phone asked to be friends stays on the relay unread (the top).]
        internal void OnFriendChat(string from, GDict d)
        {
            if (game == null)
                return;
            if (!game.IsPlayerId(from) || from == MyId)
                return;
            string topic = ROOT + "/fm/" + MyId + "/" + from;
            bool on = GV.Truthy(game.Settings.Get("friend_chat", true));
            if (!game.IsFriend(from) || game.IsBlocked(from) || !on)
            {
                if (on && !game.IsBlocked(from) && FriendOut().Has(from) && !FriendChangesKept())
                    return;                   // [C#] the carry-over window: their answer may still make them a friend
                Publish(topic, Array.Empty<byte>(), true);
                return;
            }
            if (InboxBudget < 1.0)
                return;                       // (it stays on the relay: read at the next connection)
            InboxBudget -= 1.0;
            string line = NetChat.OpenMessage(d, from, MyId, Key, GV.Int(clock.UnixTime), NetChat.LastReceived(from));
            Publish(topic, Array.Empty<byte>(), true);
            if (line == "")
                return;
            NetChat.CacheKey(from, (string)d["pk"]);     // (OpenMessage took only a text pk)
            NetChat.Add(from, GV.Int(d["ts"]), false, line);
            FriendChatChanged?.Invoke(from);
        }

        // ---------------------------------------------------------------- the calls not ported yet

        // What the chat hands to the sections of later steps (the top): each does nothing until the step that ports it
        // deletes its line here. A lane that needs one of them calls this one (no second stub: CS0111).
        // social STEP 3, Cloud.Seek.cs (cloud.gd 6052-6934, where the group room's own send is; Cloud.Groups.cs and
        // Cloud.GroupCode.cs call it too):
        internal void GroupSend(GDict d) { }                                     // _group_send
    }
}
