// Social lane, STEP 2d: Assets/WolfArena/Scripts/Net.Protocol/Cloud/Cloud.QuickMatch.cs, ported from scripts/cloud.gd at the
// Godot pin 19eeff1 (Tools/ported_from/social.txt): "QUICK MATCH (NetMatch)" (cloud.gd 2151-2546) as far as the lobby
// goes: the duel challenges and their answers (_dec_blind, _tag, _tagged, _challenge_target, invite, cancel_invite,
// challenge_allowed, invite_text, invite_proven, has_invite, answer_waiting, invite_from, waiting_for,
// waiting_for_id, busy_for_challenge, _decline_waiting, answer, _enter_room, _leave_room), drop_player and forget_me
// (DELETE MY DATA). requests_allowed (2351-2355) came with STEP 2c (Cloud.Cards.cs).
// NOT PORTED, and why (the owner, 5 Dec 22:40 IST: online matches run on the match server, whose matchmaker pairs the
// players; NetMatch.cs and the lane's FIELDLIST say the same):
// - the QUICK MATCH search: seek_start, seek_stop, send_seek, seek_text and _on_seek (and Cloud.Teams.cs's
//   team_seek_start, team_seek_stop and _seek_topic). Nothing here starts a search, so seeking stays false, seek_team
//   0 and quick_seen and _seek_heard empty: a quick challenge goes out only to a listed player (_challenge_target's
//   seeker heard SEEK_UNLISTED_MS is never there), and one that comes in is declined (Cloud.Lobby.cs's OnChallenge
//   and Cloud.Teams.cs, ported as they are). SEEK_KIND, the search's signed kind, is used by nothing here (CATCH-UP
//   guns: the guns lane's "seek3" changes no line of this file).
// - answer()'s "if seeking and seek_team == 0 and not quick: seek_stop()": a friend's challenge taken ends a search
//   that never runs here (STEP 3's seam to the match server ends the server's own).
// - What follows an accepted challenge stays the relay lane's (the room handshake, Cloud.RoomCrypto.cs, STEP 3b): its
//   1 vs 1 "join" is not ported (relay's top, OWNER CHANGE), so a challenge accepted here gives up after
//   JOIN_TIMEOUT_MS (Cloud.Connection.cs's TickRoom) until STEP 3 starts the match on the match server instead.
// The fields they keep (_outgoing, _incoming, _room, _aes, _mac, opponent, session_team ...) are Cloud.cs's. Held to
// the Godot tests by Tests/Net.Protocol/Social/CloudQuickMatchTests.cs (and the challenge halves of the lobby's cases:
// CloudLobbyTests.cs).
// The C# differences:
// - What a challenge says of this phone (its name and outfit) comes from GameState.ProfileToShare(), never Profile: the
//   data lane's carry-over rule 1 (Cloud.Lobby.cs's top).
// - A Cloud made without a GameState (the relay lane's own tests make one) challenges nobody and takes no challenge
//   (DUEL CHALLENGES FROM is the profile's: challenge_allowed is false), and DELETE MY DATA deletes its card and room
//   card only (the requests and chats it would delete are the profile's): the game's Cloud always has one.
// - forget_me waits for a key being made with Task.Wait (Godot: wait_for_task_completion), and calls Restore's reset
//   when App gave it one (Restore is null until then); NetRooms.hub() is NetRooms.Hub().
// - Where Godot would stop the function with a script error on state the code itself keeps (an invite without one of
//   its keys), this reads it with Get and goes on with the empty value; an invite whose "mac" is no key tags with the
//   empty digest, as Godot's hmac_digest gives ("" for an empty key), which a "mac" of "" matches, as in Godot. No
//   invite this code keeps is without its key: _outgoing, _incoming and the room's _mac (while _accept_ms waits) hold
//   the 32 bytes of their room's keys.
// - The calls of later steps (the group invite's answer, leaving and REMOVE in a group, the custom room's close and
//   join: Cloud.Groups.cs and Cloud.Rooms.cs, STEP 3) are the calls not ported yet at the end of this file: each does
//   nothing until the step that ports it deletes its line here. end_session is the relay lane's (Cloud.cs: STEP 3b).
// PER FRAME: nothing here runs every frame (TickInvites, the relay lane's, calls CancelInvite only when a challenge
// times out).
using System;
using System.Collections.Generic;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Save;

namespace WolfArena.Net.Protocol
{
    public sealed partial class Cloud
    {
        // ---------------------------------------------------------------- QUICK MATCH (NetMatch) (cloud.gd 2151-2546)

        /// (_dec_blind) The answer to a proven invite whose keys do not open here (S-19): the same "dec" a busy
        /// phone sends, its tag under keys nobody has. A wrong ciphertext and a right one are answered alike, so
        /// the answers tell the sender nothing about this phone's key.
        internal void DecBlind(string to)
        {
            var junk = new GDict { { "room", GStr.HexEncode(GCrypto.GenerateRandomBytes(16)) }, { "mac", GCrypto.GenerateRandomBytes(32) } };
            PublishJson(ROOT + "/u/" + to, new GDict { { "t", "dec" }, { "from", MyId }, { "mac", Tag(junk, "dec", MyId) } });
        }

        /// (_tag) Proof that the sender holds an invite's keys: an HMAC over what it says, the room and its id.
        internal string Tag(GDict inv, string what, string sender) =>
            GStr.HexEncode(GCrypto.HmacDigest(HashType.Sha256, inv.Get("mac") as byte[] ?? Array.Empty<byte>(),
                GStr.Utf8(what + GV.Str(inv.Get("room", "")) + sender)));

        /// (_tagged) Whether `d` carries the tag of `inv`'s keys over `what` from `sender`.
        internal bool Tagged(GDict d, GDict inv, string what, string sender) =>
            d.Get("mac") is string mac && GCrypto.ConstantTimeCompare(GStr.Utf8(Tag(inv, what, sender)), GStr.Utf8(mac));

        /// (_challenge_target) Who a challenge to `peer_id` goes to: {"name", "bundle", "pk"}, {} when it cannot
        /// go out. A listed player; for a QUICK MATCH challenge also a seeker this search has heard for
        /// SEEK_UNLISTED_MS while its lobby announce was not taken (the places for strangers are full, or
        /// one of the two clocks is further off than the announce allows): its signed "seek" proves its
        /// key, so the search does not hang on the list. Such an opponent reads PLAYER here.
        internal GDict ChallengeTarget(string peerId, bool quick)
        {
            if (Peers.Has(peerId))
                return Peers[peerId] as GDict ?? new GDict();
            GDict heard = SeekHeard.Get(peerId) as GDict ?? new GDict();
            if (quick && Seeking && !heard.IsEmpty() && clock.TicksMs - GV.Int(heard.Get("ms0", 0L)) > SEEK_UNLISTED_MS)
                return new GDict { { "name", "PLAYER" }, { "bundle", "default" }, { "pk", GV.Str(heard.Get("pk", "")) } };
            return new GDict();
        }

        /// Challenges a listed player: its public key wraps a fresh room name and the room's keys. A
        /// QUICK MATCH challenge (extra "quick") never goes out while a challenge or a group invite waits
        /// for this player's answer (answer_waiting): the popup's ACCEPT would enter the friend's room over
        /// it and leave the stranger waiting alone. [C#: `extra` null is {}; never without a GameState (the top).]
        public bool Invite(string peerId, GDict extra = null)
        {
            extra ??= new GDict();
            bool quick = GV.Truthy(extra.Get("quick", false));
            GDict info = ChallengeTarget(peerId, quick);
            if (game == null || InSession || SessionMulti || !Outgoing.IsEmpty() || info.IsEmpty() || !Connected)
                return false;
            if (quick && AnswerWaiting())
                return false;
            var pub = new CryptoKey();
            if (pub.LoadFromString(GV.Str(info.Get("pk", "")), true) != CryptoKey.OK)
                return false;
            byte[] sec = GCrypto.GenerateRandomBytes(80);
            byte[] wrapped = GCrypto.Encrypt(pub, sec);
            if (wrapped.Length == 0)
                return false;
            Outgoing = new GDict
            {
                { "id", peerId }, { "name", info.Get("name", "") }, { "bundle", info.Get("bundle", "") }, { "room", GStr.HexEncode(Slice(sec, 0, 16)) },
                { "aes", Slice(sec, 16, 48) }, { "mac", Slice(sec, 48, 80) }, { "t", clock.TicksMs }, { "quick", quick },
            };
            IsHost = true;
            SessionRules = new GDict();
            SessionTeam = new GDict();
            EnterRoom(Outgoing);
            string secText = GStr.Base64(wrapped);
            GDict shared = game.ProfileToShare();
            var msg = new GDict
            {
                { "t", "inv" }, { "from", MyId }, { "name", GV.Str(shared.Get("name", "")) }, { "bundle", GV.Str(shared.Get("bundle", "")) },
                { "sec", secText }, { "pk", PkPem }, { "sig", Sign(InviteText(MyId, peerId, secText)) },
            };
            msg.Merge(extra);
            PublishJson(ROOT + "/u/" + peerId, msg);
            return true;
        }

        /// CANCEL: the challenge or team invite this phone sent is called off ("can", tagged, unless tell is
        /// false), and outside a session its room is left and its team cleared.
        public void CancelInvite(bool tell = true)
        {
            if (Outgoing.IsEmpty())
                return;
            if (tell)
                PublishJson(ROOT + "/u/" + GV.Str(Outgoing.Get("id", "")), new GDict { { "t", "can" }, { "from", MyId }, { "mac", Tag(Outgoing, "can", MyId) } });
            Outgoing = new GDict();
            if (!InSession)
            {
                SessionTeam = new GDict();
                LeaveRoom();
            }
        }

        /// DUEL CHALLENGES FROM (setting challenges_from): may this challenge (`d`, from `from`) be shown?
        /// Everyone, friends only or nobody; the rest are declined at once (the challenger reads
        /// DECLINED), so a player who wants quiet is never interrupted. Every challenge must prove its
        /// sender (invite_proven: every build signs its challenges), so nobody challenges under another
        /// player's id or name, a friend's or anyone's, and BLOCK holds. A challenge from the custom room this
        /// phone asked to join is not one of these: it starts the match it asked for. [C#: nobody's without a
        /// GameState (the top).]
        public bool ChallengeAllowed(string from, GDict d)
        {
            if (!InviteProven(d, from))
                return false;        // whoever may challenge: only a challenge that proves its sender
            if (game == null)
                return false;
            long whoMay = GV.Int(game.Settings.Get("challenges_from", GameState.CHALLENGES_EVERYONE));
            if (whoMay == GameState.CHALLENGES_EVERYONE)
                return true;
            return whoMay == GameState.CHALLENGES_FRIENDS && game.IsFriend(from);
        }

        /// What a challenge signs: who sends it, to whom, and the wrapped room keys: "inv|%s|%s|%s".
        public static string InviteText(string from, string to, string sec) => "inv|" + from + "|" + to + "|" + sec;

        /// A challenge signed by its sender's key, whose hash is the id it claims (builds before this one
        /// sign none: they reach a player whose challenges are open to everyone).
        public bool InviteProven(GDict d, string from)
        {
            if (!(d.Get("pk") is string pk) || !(d.Get("sig") is string sig) || !(d.Get("sec") is string sec))
                return false;
            return GStr.Length(pk) <= 1200 && from == GStr.Left(GStr.Sha256Text(pk), 32)
                && VerifySigned(pk, InviteText(from, MyId, sec), sig);
        }

        public bool HasInvite() => !Incoming.IsEmpty();

        /// True while a duel challenge, a TEAM INVITE or a GROUP INVITE waits for this player's answer (a
        /// popup is up): QUICK MATCH neither challenges nor takes a quick challenge meanwhile (NetMatch).
        public bool AnswerWaiting() => !Incoming.IsEmpty() || !Ginv.IsEmpty();

        /// Who the challenge waiting for an answer here comes from: {"id", "name", "team"} ({} when none);
        /// "team" is {} for a duel, {"size", "coop"} for a TEAM INVITE.
        public GDict InviteFrom()
        {
            if (Incoming.IsEmpty())
                return new GDict();
            return new GDict
            {
                { "id", GV.Str(Incoming.Get("id", "")) }, { "name", GV.Str(Incoming.Get("name", "")) },
                { "team", (Incoming.Get("team") as GDict ?? new GDict()).Duplicate() },
            };
        }

        public string WaitingFor() => GV.Str(Outgoing.Get("name", ""));

        /// The id of the player this phone's challenge or team invite waits for ("" when none).
        public string WaitingForId() => GV.Str(Outgoing.Get("id", ""));

        /// Blocking a player (LobbyProfile, before Game.block) ends what is going on with them here: the
        /// challenge this phone sent them (they could still accept it and start the match) is called
        /// off, theirs waiting for an answer is dropped unanswered (like any challenge from a blocked
        /// player), they lose their seat in the custom room this phone hosts, and the friend request it
        /// sent them is taken back (withdraw_request; no friends_changed: the caller redraws its list).
        /// From then on their challenges, answers, requests and room messages are ignored
        /// (Game.is_blocked). [C#: no friend request to take back without a GameState (the top).]
        public void DropPlayer(string id)
        {
            if (GV.Str(Outgoing.Get("id", "")) == id && !InSession)
                CancelInvite();
            if (GV.Str(Incoming.Get("id", "")) == id)
            {
                Incoming = new GDict();
                InviteCancelled?.Invoke();
            }
            if (GV.Str(RoomGuest.Get("id", "")) == id)
            {
                RoomGuest = new GDict();
                RoomChanged?.Invoke();
            }
            if (game != null && FriendAsked(id))
                WithdrawRequest(id, false);
            if (GV.Str(Ginv.Get("id", "")) == id)
            {
                Ginv = new GDict();
                GroupChanged?.Invoke();
            }
            if (!Group.IsEmpty() && GroupHas(id))
            {
                if (GV.Str(Group.Get("leader", "")) == id)
                    LeaveGroup();              // (the group's leader blocked: this phone leaves it)
                else if (IsGroupLeader())
                    KickFromGroup(id);
            }
        }

        /// DELETE MY DATA (SettingsAccount): asks the relay to delete what this phone's id left there or
        /// has waiting there (an empty retained message deletes a kept one): its player card, the friend
        /// requests and answers it sent and the ones waiting for it, and the last chat message to and from
        /// each friend; then it leaves the relay (DISCONNECT after them on the same link, which this node
        /// keeps polling until the relay closes it) and forgets the key and the id here, ending whatever
        /// was going on (a challenge either way, a custom room, a session). The caller deletes the key file
        /// with the other saves; the next guest profile makes a new key. Returns whether the relay was
        /// told: offline, other phones stop listing the card CARD_MAX_AGE_S after it was last refreshed.
        public bool ForgetMe()
        {
            DropStoreKeygen();                 // [C#, the usec lane: a key the phone's key store makes is not waited for]
            if (Keygen != null)
            {
                try
                {
                    Keygen.Wait();             // a key still being made is never saved
                }
                catch (AggregateException)
                {
                    // (a worker that ended without its key: there is nothing to forget of it)
                }
                Keygen = null;
                while (KeygenOut.TryDequeue(out _))
                {
                }
            }
            Made = null;
            Restore?.Reset();
            if (InSession)
                EndSession("left");
            CancelInvite();
            Answer(false);
            AnswerGroupInvite(false);
            LeaveGroup();
            if (Room != "")
                LeaveRoom();
            CloseRoom();
            LeaveJoin();
            bool told = Connected && MyId != "";
            if (told)
            {
                if (WantLobby)
                    SayBye();                  // (off the others' lobby lists at once)
                var gone = new GDict { { ROOT + "/p/" + MyId, true }, { ROOT + "/rm/" + MyId, true } };     // (the room card: NetRooms)
                if (game != null)
                {
                    GDict p = game.Profile;
                    var asked = new List<object>();
                    if (p.Get("friend_out") is GDict friendOut)
                        asked.AddRange(friendOut.Keys());
                    if (p.Get("withdrawn") is List<object> withdrawn)
                        asked.AddRange(withdrawn);
                    foreach (object id in asked)
                    {
                        if (!(id is string to))
                            continue;
                        gone[ROOT + "/fr/" + to + "/" + MyId] = true;
                        gone[ROOT + "/fa/" + MyId + "/" + to] = true;
                    }
                    if (p.Get("friend_in") is GDict friendIn)
                    {
                        foreach (string from in friendIn.Keys())
                            gone[ROOT + "/fr/" + MyId + "/" + from] = true;
                    }
                    if (p.Get("friends") is GDict friends)
                    {
                        foreach (string friend in friends.Keys())
                        {
                            gone[ROOT + "/fa/" + friend + "/" + MyId] = true;
                            gone[ROOT + "/fm/" + friend + "/" + MyId] = true;
                            gone[ROOT + "/fm/" + MyId + "/" + friend] = true;
                        }
                    }
                }
                foreach (string topic in gone.Keys())
                    Publish(topic, Array.Empty<byte>(), true);
                SendPacket(new byte[] { 0xE0, 0x00 });
                ByeAfterFlush = true;          // (the link closes once all of it is out, at the relay's pace: _flush)
                ConnectT = 0.0;
            }
            else if (Ws != null)
            {
                Ws.Close();
                Ws = null;
            }
            Connected = false;
            WantLobby = false;
            Peers.Clear();
            HiKnown.Clear();
            HiNew.Clear();
            Directory.Clear();
            DirWants.Clear();
            RoomsWants.Clear();
            NetRooms.Hub().Reset();
            RoomAgain = new GDict();           // (no room to come back to: room_resume)
            LeftRoom = new GDict();
            DirQueue.Clear();
            Key = null;
            PkPem = "";
            MyId = "";
            CardSig = "";
            CardTs = 0;
            RelayRtt = -1;
            Status = "offline";
            return told;
        }

        /// Whether a duel challenge or team invite coming in now is declined at once: in a match, a
        /// challenge going out or waiting here, or a room handshake under way (a challenge accepted here,
        /// a QUICK MATCH one included, before the first "join" starts the session).
        public bool BusyForChallenge() =>
            InSession || SessionMulti || Room != "" || AcceptMs != 0 || !Outgoing.IsEmpty() || !Incoming.IsEmpty();

        /// (_decline_waiting) A session starts: a challenge and a group invite still waiting here are declined
        /// now, so their senders hear it at once instead of after INVITE_TIMEOUT_MS (the popup closes:
        /// invite_cancelled, group_changed).
        internal void DeclineWaiting()
        {
            if (!Incoming.IsEmpty())
            {
                GDict inv = Incoming;
                Incoming = new GDict();
                PublishJson(ROOT + "/u/" + GV.Str(inv.Get("id", "")), new GDict { { "t", "dec" }, { "from", MyId }, { "mac", Tag(inv, "dec", MyId) } });
                InviteCancelled?.Invoke();
            }
            if (!Ginv.IsEmpty())
            {
                GDict g = Ginv;
                Ginv = new GDict();
                PublishJson(ROOT + "/u/" + GV.Str(g.Get("id", "")), new GDict { { "t", "dec" }, { "from", MyId }, { "mac", Tag(g, "dec", MyId) } });
                GroupChanged?.Invoke();
            }
        }

        /// ACCEPT / DECLINE of the challenge waiting here: DECLINE says "dec"; ACCEPT enters its room as the
        /// guest with the rules given (a custom room's; {} a plain duel) and says "acc", and the room handshake
        /// follows (_accept_ms). [C#: rules null is {}. The search's seek_stop is not ported (the top).]
        public void Answer(bool accept, GDict rules = null)
        {
            if (Incoming.IsEmpty())
                return;
            GDict inv = Incoming;
            Incoming = new GDict();
            if (!accept)
            {
                PublishJson(ROOT + "/u/" + GV.Str(inv.Get("id", "")), new GDict { { "t", "dec" }, { "from", MyId }, { "mac", Tag(inv, "dec", MyId) } });
                return;
            }
            IsHost = false;
            SessionRules = rules ?? new GDict();
            SessionTeam = (inv.Get("team") as GDict ?? new GDict()).Duplicate();
            EnterRoom(inv);
            AcceptMs = clock.TicksMs;
            PublishJson(ROOT + "/u/" + GV.Str(inv.Get("id", "")), new GDict { { "t", "acc" }, { "from", MyId }, { "mac", Tag(inv, "acc", MyId) } });
        }

        /// (_enter_room) This phone listens to the challenge's room (ROOT/r/<room>) with its keys, its counters
        /// new.
        internal void EnterRoom(GDict info)
        {
            Opponent = new GDict { { "id", info.Get("id", "") }, { "name", info.Get("name", "") }, { "bundle", info.Get("bundle", "") } };
            Room = GV.Str(info.Get("room", ""));
            Aes = info.Get("aes") as byte[] ?? Array.Empty<byte>();
            Mac = info.Get("mac") as byte[] ?? Array.Empty<byte>();
            Seq = 0;
            TheirSeq = -1;
            JoinT = 0.0;
            LastHeard = clock.TicksMs;
            Subscribe(ROOT + "/r/" + Room);
        }

        /// (_leave_room) ... and stops: the room's keys and the opponent are forgotten.
        internal void LeaveRoom()
        {
            if (Room != "")
                Unsubscribe(ROOT + "/r/" + Room);
            Room = "";
            VoiceHeld = new GDict();
            AcceptMs = 0;
            Aes = Array.Empty<byte>();
            Mac = Array.Empty<byte>();
            Opponent = new GDict();
        }

        // ---------------------------------------------------------------- the calls not ported yet

        // What DELETE MY DATA and drop_player hand to the sections of later steps: each does nothing until the step
        // that ports it deletes its line here. A lane that needs one of them calls this one (no second stub: CS0111).
        // social STEP 3, Cloud.Groups.cs:
        public void AnswerGroupInvite(bool accept) { }                           // answer_group_invite
        public void LeaveGroup() { }                                             // leave_group
        public bool IsGroupLeader() => false;                                    // is_group_leader
        public void KickFromGroup(string id) { }                                 // kick_from_group
        // social STEP 3, Cloud.Rooms.cs:
        public void CloseRoom() { }                                              // close_room
        public void LeaveJoin() { }                                              // leave_join
    }
}
