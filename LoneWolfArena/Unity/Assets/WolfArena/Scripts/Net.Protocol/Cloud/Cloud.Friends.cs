// Social lane, STEP 2b: Assets/WolfArena/Scripts/Net.Protocol/Cloud/Cloud.Friends.cs, ported from scripts/cloud.gd at the
// Godot pin 19eeff1 (Tools/ported_from/social.txt): "friends" (cloud.gd 2801-2880): request_friend, friend_asked,
// withdraw_request, _send_withdrawals, answer_friend and _became_friends.
// What they keep is the profile's (Game.profile friend_in, which Cloud.cs reads as FriendRequests, friend_out and
// withdrawn: GameState's) and Cloud.cs's (peers, directory, _connected, my_id); the signal friends_changed is Cloud.cs's
// FriendsChanged. Held to the Godot tests by Tests/Net.Protocol/Social/CloudFriendsTests.cs.
// The C# differences:
// - A Cloud made without a GameState (the relay lane's own tests make one: they run the link, not the game) has no
//   friends: the relay's CONNACK, which calls SendWithdrawals, finds nothing to send there. The rest is called by the
//   game's screens, on the game's Cloud, which always has one (RegisterNet).
// - Game.profile.friend_out and withdrawn are the dictionary and the list GameState keeps there (DEFAULT_PROFILE; a
//   file's are sanitized as it loads), read as Cloud.cs reads friend_in; Game.* is the GameState, and
//   int(Time.get_unix_time_from_system()) is GV.Int of the IClock's UnixTime (toward zero, as int() does).
// - Where Godot would stop the function with a script error on state the code itself keeps (a peer, a card or a
//   request without its name, an entry of "withdrawn" that is not text), this reads it with Get and goes on with the
//   empty value, or leaves that entry out.
// - The signed request and answer themselves ("frq" / "fra": _publish_waiting, waiting_msg) and what takes them
//   (_on_waiting) are Cloud.Cards.cs's.
// - THE CARRY-OVER WINDOW (PLAN 2.5b, c; Godot has no such state): while GameState.ProfileReadOnly (a profile.json that
//   did not read or verify, or is newer than this build, kept read-only: Game.save_profile() writes nothing), what a
//   friend request changes here is lost at the next start, while what it sends or deletes on the relay is not: the
//   other phone would count this player a friend (and its messages be deleted unread here after a restart), or the
//   request or answer the relay kept for this phone would be gone. So request_friend and answer_friend change nothing
//   then (FriendChangesKept; answer_friend's own reason offline: its delete on the relay would be lost), and what
//   waits on the relay stays there, read again at each connection until the profile can be saved: the requests and
//   answers (Cloud.Cards.cs's OnWaiting) and a message from a player this phone asked (Cloud.Chat.cs's OnFriendChat:
//   their answer may be one of those). withdraw_request (blocking, drop_player) still takes this phone's own request
//   off the relay at once, as the player asked: after a restart it shows as asked again, and nothing of anyone else's
//   is lost.
using System;
using System.Collections.Generic;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.Net.Protocol
{
    public sealed partial class Cloud
    {
        // ---------------------------------------------------------------- friends (cloud.gd 2801-2880)

        /// Asks a player to be friends, online or not: the signed request waits for them as a retained
        /// message (and goes straight to a phone that is online right now, older versions included).
        /// [C#: the request goes out in PublishWaiting, Cloud.Cards.cs's; none while the profile is read-only (the
        /// top: after a restart its answer would find no request here), nor without a GameState.]
        public bool RequestFriend(string peerId)
        {
            if (!FriendChangesKept())
                return false;
            if (!Connected || peerId == MyId || !game.IsPlayerId(peerId) || game.IsFriend(peerId))
                return false;
            if (!Peers.Has(peerId) && !Directory.Has(peerId))
                return false;
            GDict asked = FriendOut();
            if (!asked.Has(peerId) && asked.Count >= GameState.MAX_REQUESTS)
                return false;
            object seen = Peers.Has(peerId) ? Peers[peerId] : Directory[peerId];
            string who = seen is GDict s ? GV.Str(s.Get("name", "")) : "";
            asked[peerId] = new GDict { { "name", who }, { "t", GV.Int(clock.UnixTime) } };
            Withdrawn().Remove(peerId);     // a new request: no older one to delete any more
            game.SaveProfile();
            PublishWaiting("frq", peerId);
            FriendsChanged?.Invoke();
            return true;
        }

        public bool FriendAsked(string peerId) => FriendOut().Has(peerId);

        /// Takes back a friend request this phone sent (blocking that player, drop_player): no longer
        /// waiting for an answer here, and its retained copy on the relay is deleted, so it does not
        /// reach them later (a phone that is offline gets it when it comes back). Offline the delete waits
        /// in the profile ("withdrawn", kept over a restart) and goes out as soon as the relay answers
        /// again (CONNACK). notify: raises FriendsChanged (a caller that redraws its own list passes
        /// false: the signal would also pop up a friend request that is still waiting to be seen).
        public void WithdrawRequest(string to, bool notify = true)
        {
            if (!game.IsPlayerId(to))
                return;
            FriendOut().Erase(to);
            List<object> owed = Withdrawn();
            if (!owed.Contains(to))
                owed.Add(to);
            while (owed.Count > GameState.MAX_REQUESTS)
                owed.RemoveAt(0);
            SendWithdrawals();
            game.SaveProfile();
            if (notify)
                FriendsChanged?.Invoke();
        }

        /// (_send_withdrawals) Deletes the retained copies of the friend requests taken back (profile "withdrawn")
        /// once connected; the list is then empty (the caller saves the profile). [C#: no GameState, nothing to send
        /// (the top).]
        internal void SendWithdrawals()
        {
            if (game == null)
                return;
            List<object> owed = Withdrawn();
            if (!Connected || MyId == "" || owed.Count == 0)
                return;
            foreach (object to in owed)
            {
                if (to is string id)
                    Publish(ROOT + "/fr/" + id + "/" + MyId, Array.Empty<byte>(), true);
            }
            owed.Clear();
        }

        /// ACCEPT / DECLINE of a friend request: online only (the FRIENDS tab greys them out otherwise),
        /// as the answer deletes the waiting request on the relay; offline that delete would be lost and
        /// a declined request would come back with the next connection. [C#: not while the profile is read-only
        /// either (the top): the answer would be lost at the next start, and the request on the relay with it.]
        public void AnswerFriend(string peerId, bool accept)
        {
            if (!FriendRequests.Has(peerId) || !Connected || !FriendChangesKept())
                return;
            GDict req = FriendRequests[peerId] as GDict ?? new GDict();
            FriendRequests.Erase(peerId);
            game.SaveProfile();
            Publish(ROOT + "/fr/" + MyId + "/" + peerId, Array.Empty<byte>(), true);     // the waiting request is answered
            if (accept)
            {
                game.AddFriend(peerId, GV.Str(req.Get("name", "")));
                PublishWaiting("fra", peerId);
            }
            FriendsChanged?.Invoke();
        }

        /// (_became_friends) A friend request this phone sent was accepted (their "fra": _on_waiting, Cloud.Cards.cs).
        internal void BecameFriends(string id, string friendName)
        {
            FriendOut().Erase(id);
            game.AddFriend(id, friendName != "" ? friendName : "PLAYER");      // (saves the profile)
            FriendsChanged?.Invoke();
        }

        /// [C#] Whether what friend requests change here is kept over a restart: false while the profile is read-only
        /// (GameState.ProfileReadOnly: the carry-over window, the top) and without a GameState. While it is false the
        /// friends' screens (STEP 4) grey ADD FRIEND, ACCEPT and DECLINE out, as they do offline, beside the carry-over
        /// notice.
        public bool FriendChangesKept() => game != null && !game.ProfileReadOnly;

        /// [C#] The relay's copy of a friend request or answer that waited for this phone, read: deleted there
        /// (retained, empty), unless the profile cannot keep what it did (FriendChangesKept: the top); then it stays
        /// on the relay and is read again at the next connection.
        void TakenOffRelay(string topic)
        {
            if (FriendChangesKept())
                Publish(topic, Array.Empty<byte>(), true);
        }

        /// [C#] Game.profile.friend_out: the friend requests this phone sent and nobody answered yet (id -> {"name",
        /// "t"}).
        GDict FriendOut() => (GDict)game.Profile["friend_out"];

        /// [C#] Game.profile.withdrawn: the ids of the requests taken back whose copies on the relay are still to be
        /// deleted (SendWithdrawals), oldest first.
        List<object> Withdrawn() => (List<object>)game.Profile["withdrawn"];
    }
}
