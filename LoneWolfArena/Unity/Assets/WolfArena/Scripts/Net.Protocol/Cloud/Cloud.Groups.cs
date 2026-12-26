// Social lane, STEP 3 (the cloud rooms protocol): Assets/WolfArena/Scripts/Net.Protocol/Cloud/Cloud.Groups.cs, ported from
// scripts/cloud.gd on main 25416e0 (its last change 65f9cbc; Tools/ported_from/social.txt): "GROUPS (design/GROUPS.txt)"
// (cloud.gd 5513-5797) but group_start, group_search_stop and _search_begin, and the group room's plumbing at the end of
// "matchmaking (gseek / gmatch)" (6525-7052: _group_send to _on_gstart), with seek_stop (2179) and _mm_stop (6215), the
// two calls of the search they make. A custom room is a group (Cloud.Rooms.cs): its seats, KICK, CLOSE and START go
// through here. Their consts and fields (GROUP_*, group, _grp, _ginv, search_found ...) are Cloud.cs's.
// Held to Godot's answers by Tests/Net.Protocol/Social/CloudRoomsGoldenTests.cs (group_msg_text, room_ctl_text,
// group_invite_text, look_from) and to the Godot tests by CloudGroupsTests.cs and CloudRoomFlowTests.cs (two phones on
// a relay in memory).
// NOT PORTED, and why:
// - group_start, group_search_stop and _search_begin (a group's own START, and the search for the rest of its match:
//   the gseek matchmaking the match server replaces, OWNER CHANGE 5 Dec 22:40): the online lane's search side
//   (LobbyOnline) runs them on the match server, and tells the group as they end in Godot through SendGroupRoster and
//   RaiseGroupChanged (the end of "the search's two calls" below). A custom room's START is room_start (Cloud.Rooms.cs).
// - _multi_enter (the all-human match on the relay, OWNER CHANGE): _group_launch_with and _on_gstart do the rest of what
//   they do (the room's "gstart" goes out, the group says "in_match", a player's join says it started: RoomStartedCode);
//   the match itself is the online lane's (RoomsHooks.TicketStart).
// The C# differences:
// - What this phone says of itself in a group (_me_entry, "ginv", "gjoin", my_look) comes from GameState.ProfileToShare(),
//   never Profile: the data lane's carry-over rule 1 (Cloud.Lobby.cs's top). my_look and look_from, static in Godot
//   (they read Game), read the Cloud's GameState; a Cloud without one looks like a new player's and knows no picture.
// - _group_seq0, static in Godot (the wall clock), reads the Cloud's IClock.
// - CharacterModel.bundle_info(id).id is SaveTables.BundleInfoId; Game.* the GameState; the signals C# events.
// - Whoever is put out of a group or a room takes no key along that still opens it: KickFromGroup changes the keys, and _on_group
//   reads what a player says under former ones only with that player's signature (Cloud.RoomCrypto.cs, NEW KEYS).
// - Where Godot would stop the function with a script error on state the code itself keeps (a group without one of its
//   keys), this reads it with Get and goes on with the empty value; what comes off the wire is checked as Godot checks
//   it before it is used.
// PER FRAME (Cloud.Process: TickGroup while in a group): nothing is allocated on a quiet frame. _grp.beat_t and
// _grp.join_t, which it counts down every frame, are the Cloud's fields GrpBeatT and GrpJoinT (Cloud.cs: a GDict would
// box a double a frame), and GvkTick reads the group's members where they are (VoiceMembersNow). A beat, a roster and
// the voice keys allocate when they go out; while an invite of the leader's waits, its loop takes one GDict enumerator
// a frame (GDict's GetEnumerator is an iterator: CATCH-UP foundation, as Cloud.Connection.cs's peers loop).
using System;
using System.Collections.Generic;
using System.Globalization;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Core.Rules;
using WolfArena.Save;

namespace WolfArena.Net.Protocol
{
    public sealed partial class Cloud
    {
        // ---------------------------------------------------------------- THE HOST IN ANOTHER APP [C#: not in cloud.gd]

        /// Who of the group is in another app, and whether this phone was (Rooms/GroupAway.cs).
        readonly GroupAway away = new GroupAway();

        /// This phone ran no frame with a relay for `gap` ms (its app in the background, or its line gone) and does now. It heard
        /// nobody meanwhile, so the others' silence counts from now on, and the time that a player on the way in still has goes on
        /// where it was. Its own beat goes out at once. (missed: what they said meanwhile is lost, GroupAway.Missed.)
        void CameBack(long now, long gap, bool missed)
        {
            if (missed)
                codeTopic = "";                              // (a new line brings nothing yet: _tick_code listens for the GROUP CODE again)
            if (!Join.IsEmpty())
            {
                Join["t"] = Later(Join["t"], now, gap);      // (a join of a room, or of a team by its code: the same)
                Join["ask_t"] = 0.0;
            }
            if (!Cjoin.IsEmpty())
            {
                Cjoin["t"] = Later(Cjoin["t"], now, gap);
                Cjoin["ask_t"] = 0.0;
            }
            if (Grp.IsEmpty())
                return;
            if (Grp.Has("join_ms"))
                Grp["join_ms"] = Later(Grp["join_ms"], now, gap);
            GrpJoinT = 0.0;
            GDict seen = GrpTable("seen");
            foreach (string id in seen.Keys())
                seen[id] = now;
            GDict invited = GrpTable("invited");
            foreach (string id in invited.Keys())
                invited[id] = Later(invited[id], now, gap);
            Grp["leader_ms"] = now;
            GrpBeatT = 0.0;
            if (missed)
                away.Missed(now);
        }

        /// The tick time `t` moved on by `gap` ms (never past now: it may be this frame's own).
        static long Later(object t, long now, long gap) => Math.Min(now, GV.Int(t) + gap);

        /// The game goes to the background (PauseChanged): the others of the group hear it now, while this phone can still speak. A
        /// host signs it as what only he may say, under a number of its own (_group_packet: "ct", "sn", "hs"), so that the same
        /// words said again count once.
        void SayAway()
        {
            if (!Connected || Grp.IsEmpty() || GV.Truthy(Grp.Get("joining")))
                return;
            if (InRoom() && GV.Str(Group.Get("leader", "")) == MyId)
                Grp["ct"] = "";
            GroupSend(new GDict { { "k", GroupAway.KIND } });
        }

        /// Whether the place of `id` is kept for him now, however long he is silent: he said that he goes to another app, or he may
        /// have said it while this phone had no line.
        bool Kept(string id, long now) =>
            away.Holds(id, now, Peers.Get(id) is GDict p ? Ms(p, "seen", -1) : -1, GROUP_SLOW_TIMEOUT_MS, HoldMs()) || MayBeAway(id, now);

        /// For how long a place is kept here: a room with an entry fee has its own time.
        long HoldMs() => RoomHasFee() ? GroupAway.FEE_HOLD_MS : GroupAway.HOLD_MS;

        /// Whether `id` may be in another app, and his word for it lost: nothing is heard of him since this phone has a line again,
        /// neither in the group nor in the lobby (where one is heard who left the group, or whose group is over).
        bool MayBeAway(string id, long now)
        {
            long heard = id == GV.Str(Group.Get("leader", "")) ? Ms(Grp, "leader_ms", now) : Ms(GrpTable("seen"), id, now);
            if (Peers.Get(id) is GDict p)
                heard = Math.Max(heard, Ms(p, "seen", 0));
            return away.MayBe(id, heard, now, HoldMs());
        }

        /// Whether `id` is shown as away for that.
        bool GuessedAway(string id, long now) => id != MyId && away.Shown(now) && MayBeAway(id, now);

        /// Every frame: no word comes when such a guess begins or ends, so who shows the group (the lobby's places, the team's panel)
        /// hears it from here.
        void FollowGuesses(long now)
        {
            if (!away.LookDue(now))
                return;
            int who = 0, bit = 1;
            foreach (GDict m in GroupList())
            {
                if (GuessedAway(GV.Str(m.Get("id", "")), now))
                    who |= bit;
                bit <<= 1;
            }
            if (away.Guess(who))
                GroupChanged?.Invoke();
        }

        /// Whether the room this phone hosts, sits in or joins has an entry fee that its player paid.
        bool RoomHasFee() => RoomTid != "" || (!Join.IsEmpty() && FeePaid(GV.Str(Join.Get("code", ""))));

        /// Whether this phone's player paid an entry fee for the room `code`.
        bool FeePaid(string code) => away.FeePaid != null && away.FeePaid(code);

        /// How to ask the game's server's part that (UI/Screens/Social/SocialRooms.cs; until then: none is paid).
        public void AskFeePaid(Func<string, bool> paid) => away.FeePaid = paid;

        /// Whether `f` signed `d` with the key it came in with, or another one that is surely its own: for a word that counts only
        /// when it is proven, from a member whose other words this phone takes unproven still (_member_key).
        bool SignedByItself(string f, string gid, long n, GDict d)
        {
            string pk = LetInKey(f);
            return pk != "" && d.Get("sg") is string sg && Bucket("gM", 40.0, 40.0) && VerifySigned(pk, GroupMsgText(gid, f, n, d), sg);
        }

        // ---------------------------------------------------------------- GROUPS (cloud.gd 5513-5797)

        /// cloud.gd in_group: in a group with at least one other player.
        public bool InGroup() => !Group.IsEmpty() && Group.Get("members") is List<object> m && m.Count > 1;

        /// cloud.gd is_group_leader: true for the group's leader, and for a player in no group (a solo leads itself).
        public bool IsGroupLeader() => Group.IsEmpty() || GV.Str(Group.Get("leader", "")) == MyId;

        /// cloud.gd group_members: [{"id", "name", "bundle", "leader", "me", "team", "slot", "lk"}], the leader first,
        /// then in join order. [C#: and "away": true for one who is in another app now (Rooms/GroupAway.cs; with "guess": true for one
        /// who may be: MayBeAway); no such keys else.]
        public List<object> GroupMembers()
        {
            var list = new List<object>();
            if (Group.IsEmpty())
                return list;
            string leader = GV.Str(Group.Get("leader", ""));
            long now = clock.TicksMs;
            foreach (GDict m in GroupList())
            {
                string id = GV.Str(m.Get("id", ""));
                var row = new GDict
                {
                    { "id", id }, { "name", GV.Str(m.Get("name", "")) }, { "bundle", GV.Str(m.Get("bundle", "")) },
                    { "leader", id == leader }, { "me", id == MyId }, { "team", GV.Int(m.Get("team", 0L)) },
                    { "slot", GV.Int(m.Get("slot", 0L)) }, { "lk", id == MyId ? MyLook() : m.Get("lk", null) ?? new List<object>() },
                };
                if (away.Is(id))
                    row["away"] = true;
                else if (GuessedAway(id, now))
                {
                    row["away"] = true;
                    row["guess"] = true;
                }
                if (id == MyId ? !ReadyNow() : m.Has("rd"))
                    row["ready"] = false;        // [Unity only] (not ready to play: Cloud.Ready.cs)
                list.Add(row);
            }
            return list;
        }

        /// cloud.gd _group_has.
        internal bool GroupHas(string id)
        {
            if (Group.IsEmpty() || !(Group.Get("members") is List<object> members))
                return false;
            foreach (object m in members)
            {
                if (m is GDict d && d.Has("id") && GV.Str(d["id"]) == id)
                    return true;
            }
            return false;
        }

        /// cloud.gd group_invite_text: what a group invite signs: who sends it, to whom, and the wrapped group keys
        /// with the size. `signs`: the invite of a leader that signs what it says in the group's room ("v": 2): it is
        /// part of what is signed, so nobody can take it out of an invite.
        public static string GroupInviteText(string from, string to, string sec, bool signs = false) =>
            (signs ? "ginv2" : "ginv") + "|" + from + "|" + to + "|" + sec;

        /// cloud.gd group_invite_signs: whether a group invite says its leader signs its messages ("v": 2).
        public static bool GroupInviteSigns(GDict d)
        {
            object v = d.Get("v");
            return GV.IsNum(v) && GV.Float(v) >= 2.0;
        }

        /// cloud.gd group_invite_proven: a group invite signed by its sender's key, whose hash is the id it claims.
        public bool GroupInviteProven(GDict d, string from)
        {
            if (!(d.Get("pk") is string pk) || !(d.Get("sig") is string sig) || !(d.Get("sec") is string sec))
                return false;
            return GStr.Length(pk) <= 1200 && from == GStr.Left(GStr.Sha256Text(pk), 32)
                && VerifySigned(pk, GroupInviteText(from, MyId, sec, GroupInviteSigns(d)), sig);
        }

        /// cloud.gd group_invite: the leader (or a solo: the first invite makes the group, this phone its leader)
        /// invites a friend: their public key wraps the group's id and keys and the mode's size (16 + 32 + 32 + 1
        /// bytes), the whole signed. False when it cannot go out: offline, not listed, blocked, already in, the group
        /// full (members and invites waiting), this phone a member but not the leader, or in a match.
        /// [C#: never without a GameState.]
        public bool GroupInvite(string friendId)
        {
            if (!Connected || MyId == "" || Key == null || game == null || InSession || SessionMulti || friendId == MyId
                || !Peers.Has(friendId) || game.IsBlocked(friendId) || !IsGroupLeader() || InRoom())
                return false;
            if (!Group.IsEmpty() && (GroupHas(friendId) || GroupList().Count + GrpTable("invited").Count >= GROUP_MAX))
                return false;
            var pub = new CryptoKey();
            if (pub.LoadFromString(GV.Str((Peers[friendId] as GDict)?.Get("pk", "") ?? ""), true) != CryptoKey.OK)
                return false;
            bool made = Group.IsEmpty();
            if (made)
                GroupCreate(GMath.Clampi(game.TeamSize, 1, 4));
            long size = GV.Int(Group.Get("size", 2L));
            byte[] wrapped = GCrypto.Encrypt(pub, GroupSecret(size == 1 || size == 2 || size == 4 ? size : 2));
            if (wrapped.Length == 0)
            {
                if (made)
                    GroupClose(false);
                return false;
            }
            string secText = GStr.Base64(wrapped);
            CodeKicked.Erase(friendId);
            GrpTable("invited")[friendId] = clock.TicksMs;
            LetIn(friendId, GV.Str((Peers[friendId] as GDict)?.Get("pk", "") ?? ""));
            GDict shared = game.ProfileToShare();
            PublishJson(ROOT + "/u/" + friendId, new GDict
            {
                { "t", "ginv" }, { "from", MyId }, { "name", GV.Str(shared.Get("name", "")) }, { "v", 2L },
                { "bundle", GV.Str(shared.Get("bundle", "")) }, { "sec", secText }, { "pk", PkPem },
                { "sig", Sign(GroupInviteText(MyId, friendId, secText, true)) },
            });
            GroupChanged?.Invoke();
            return true;
        }

        /// cloud.gd _me_entry: this phone in a group's members. [C#: its name and outfit as GameState.ProfileToShare()
        /// says them (the top).]
        GDict MeEntry()
        {
            GDict shared = game?.ProfileToShare() ?? new GDict();
            return new GDict
            {
                { "id", MyId }, { "name", GV.Str(shared.Get("name", "")) }, { "bundle", GV.Str(shared.Get("bundle", "")) },
                { "team", 0L }, { "slot", 0L },
            };
        }

        /// cloud.gd _group_seq0: this phone's counter in a group room starts from the wall clock (ms): never below one
        /// it used before in the same group, so the others never take its packets for replays. [C#: the IClock's.]
        long GroupSeq0() => GV.Int(clock.UnixTime * 1000.0);

        /// cloud.gd _group_create: a new group this phone leads (it signs what it says in the room: "sign").
        internal void GroupCreate(long size)
        {
            SeekStop();                          // (a QUICK MATCH search ends: a group never plays a random 1 vs 1)
            string gid = GStr.HexEncode(GCrypto.GenerateRandomBytes(16));
            Grp = new GDict
            {
                { "gid", gid }, { "aes", GCrypto.GenerateRandomBytes(32) }, { "mac", GCrypto.GenerateRandomBytes(32) },
                { "seq", GroupSeq0() }, { "their", new GDict() }, { "seen", new GDict() }, { "invited", new GDict() },
                { "leader_ms", clock.TicksMs }, { "joining", false }, { "manual", false }, { "sign", true },
            };
            GrpBeatT = 0.0;                      // (_grp.beat_t, _grp.join_t: the Cloud's fields, Cloud.cs)
            GrpJoinT = 0.0;
            Group = new GDict
            {
                { "gid", gid }, { "leader", MyId }, { "members", new List<object> { MeEntry() } }, { "status", "idle" },
                { "mode", "lonewolf" }, { "size", size },
            };
            NetGroup.Arrange(GroupList(), size, false);
            Subscribe(ROOT + "/g/" + gid);
        }

        /// cloud.gd _on_group_invite: a "ginv" in this phone's inbox. Unsigned, from a blocked player, or not the 81
        /// bytes: ignored. Shown (group_invited) only from a friend this phone takes challenges from (NetMatch.allowed),
        /// while the lobby listens, and when not busy (in a match, in a group or joining one, another group invite
        /// waiting); otherwise declined at once ("dec" with the invite's tag, as a duel's).
        internal void OnGroupInvite(string from, GDict d)
        {
            if (game == null || Key == null || !(d.Get("sec") is string secText) || game.IsBlocked(from) || !GroupInviteProven(d, from))
                return;
            byte[] sec = GCrypto.Decrypt(Key, GStr.FromBase64(secText));
            if (sec.Length != 81 || !(sec[80] == 1 || sec[80] == 2 || sec[80] == 4))
            {
                DecBlind(from);
                return;
            }
            string gid = GStr.HexEncode(Slice(sec, 0, 16));
            var inv = new GDict
            {
                { "id", from }, { "gid", gid }, { "room", gid }, { "aes", Slice(sec, 16, 48) }, { "mac", Slice(sec, 48, 80) },
                { "size", (long)sec[80] },
                { "lpk", GroupInviteSigns(d) ? (string)d["pk"] : "" },     // (the key its leader signs with; "" a build up to 1.11.0)
            };
            bool busy = InSession || SessionMulti || InGroup() || (!Group.IsEmpty() && !IsGroupLeader()) || !Ginv.IsEmpty() || InRoom()
                        || Room != "" || AcceptMs != 0;       // (a duel's room handshake under way: no popup over it)
            if (busy || !game.IsFriend(from) || !NetMatch.Allowed(game, from, MyId) || GroupInvited == null)
            {
                PublishJson(ROOT + "/u/" + from, new GDict { { "t", "dec" }, { "from", MyId }, { "mac", Tag(inv, "dec", MyId) } });
                return;
            }
            string who = d.Get("name") is string name ? game.CleanName(name) : "";
            inv["name"] = who != "" ? who : "PLAYER";
            inv["bundle"] = SaveTables.BundleInfoId(d.Get("bundle") is string bundle ? bundle : "default");
            inv["t"] = clock.TicksMs;
            Ginv = inv;
            GroupInvited?.Invoke((string)inv["name"]);
        }

        /// cloud.gd group_invite_from: who the group invite waiting here comes from: {"id", "name", "bundle"}, {} when
        /// none.
        public GDict GroupInviteFrom() =>
            Ginv.IsEmpty() ? new GDict() : new GDict
            {
                { "id", GV.Str(Ginv.Get("id", "")) }, { "name", GV.Str(Ginv.Get("name", "")) }, { "bundle", GV.Str(Ginv.Get("bundle", "")) },
            };

        /// cloud.gd answer_group_invite: ACCEPT: this phone enters the group's room and says "gjoin" until the leader's
        /// roster has it (no match starts). DECLINE: "dec". A group of one that this phone led (its invite still out)
        /// is dropped for the new one.
        public void AnswerGroupInvite(bool accept)
        {
            if (Ginv.IsEmpty())
                return;
            GDict inv = Ginv;
            Ginv = new GDict();
            if (!accept || InSession || SessionMulti || InGroup())
            {
                PublishJson(ROOT + "/u/" + GV.Str(inv.Get("id", "")), new GDict { { "t", "dec" }, { "from", MyId }, { "mac", Tag(inv, "dec", MyId) } });
                GroupChanged?.Invoke();
                return;
            }
            SeekStop();                          // (the QUICK MATCH search ends: NetMatch sees it and stops)
            MmStop();
            SearchNeeded = 0;
            SearchFound = 0;
            if (JoinWaits())
                LeaveJoin();                     // [C#] (a room's join asks for minutes now: its host would take this player out of the team)
            if (!Group.IsEmpty())
                GroupClose(false);
            long now = clock.TicksMs;
            string gid = GV.Str(inv.Get("gid", ""));
            Grp = new GDict
            {
                { "gid", gid }, { "aes", inv.Get("aes") }, { "mac", inv.Get("mac") }, { "seq", GroupSeq0() }, { "their", new GDict() },
                { "seen", new GDict() }, { "invited", new GDict() },
                { "leader_ms", now }, { "join_ms", now }, { "joining", true }, { "manual", false },
                { "lpk", GV.Str(inv.Get("lpk", "")) },
            };
            GrpBeatT = GROUP_BEAT_S;
            GrpJoinT = 0.0;
            Group = new GDict
            {
                { "gid", gid }, { "leader", inv.Get("id") },
                { "members", new List<object> { new GDict
                    {
                        { "id", inv.Get("id") }, { "name", inv.Get("name") }, { "bundle", inv.Get("bundle") }, { "team", 0L }, { "slot", 0L },
                    } } },
                { "status", "joining" }, { "mode", "lonewolf" }, { "size", GV.Int(inv.Get("size", 2L)) },
            };
            Subscribe(ROOT + "/g/" + gid);
            GroupChanged?.Invoke();
        }

        /// cloud.gd leave_group: EXIT GROUP ("gleave"); the leader's is DISBAND ("gend": everyone leaves).
        public void LeaveGroup()
        {
            if (Group.IsEmpty())
                return;
            GroupClose(true);
            GroupChanged?.Invoke();
        }

        /// The words for a player whom a room's host KICKed (_on_group_msg "gkick"; %s the room's ID).
        static string KickedFmt() => "THE HOST REMOVED YOU FROM ROOM %s";

        /// [C#] Whether `notice` (RoomNotice) says that the host of the room `code` KICKed this player (a paid room's says besides that the fee
        /// is back: Tools/ported_from/gap_money.txt KICK IN A PAID ROOM).
        public static bool SaysKicked(string notice, string code) => string.Equals(notice, GStr.Format(KickedFmt(), code), StringComparison.Ordinal);

        /// cloud.gd kick_from_group: the leader's REMOVE: that member is told ("gkick") and leaves the roster. In a
        /// custom room it is the host's KICK: that id is not let in again while the room is open [C#: also one who paid for the
        /// room and is not in it, or on the way in: Tools/ported_from/gap_money.txt KICK IN A PAID ROOM]. [C#: the others get new
        /// keys at once, NewGroupKeys.]
        public void KickFromGroup(string id)
        {
            if (Group.IsEmpty() || GV.Str(Group.Get("leader", "")) != MyId || id == MyId)
                return;
            if (InRoom() && !string.IsNullOrEmpty(id))
                RoomKicked[id] = true;           // (the room's KICK: not let in again while it is open)
            if (!GroupHas(id))
            {
                if (InRoom())
                {
                    GrpTable("invited").Erase(id);   // (the place kept for one on the way in)
                    if (GrpTable("pks").Has(id))
                        NewGroupKeys(id);            // (who was let in once has the room's keys)
                }
                return;
            }
            CodeKicked[id] = true;               // (nor by the GROUP CODE this run: an invite still can)
            GroupSend(new GDict { { "k", "gkick" }, { "id", id } });
            GrpTable("out")[id] = clock.TicksMs;
            NewGroupKeys(id);
            GroupDrop(id);
        }

        /// cloud.gd set_group_mode: the leader's SELECT MODE pick, shown to the members (their SELECT MODE follows it).
        public void SetGroupMode(string mode, long size, bool duel = false)
        {
            if (Group.IsEmpty() || GV.Str(Group.Get("leader", "")) != MyId || !(size == 1 || size == 2 || size == 4) || InRoom())
                return;                          // (a room keeps the mode its host opened it with)
            Group["mode"] = GStr.Left(mode ?? "", 16);
            Group["duel"] = duel && mode == "lonewolf" && size == 1;     // (DUEL is LONE WOLF SOLO's: the roster's "dl")
            if (GV.Int(Group.Get("size", 2L)) != size)
            {
                Group["size"] = size;
                NetGroup.Arrange(GroupList(), size, GV.Truthy(Grp.Get("manual", false)));
            }
            GroupRoster();
            GroupChanged?.Invoke();
        }

        /// cloud.gd set_group_team: the leader puts a member on a side: team 0 BLUE / 1 ORANGE, slot the roster slot
        /// (-1: the first free one of that team; a slot someone holds swaps the two). Teams may be uneven, a slot may
        /// stay empty (never a bot). Echoed to everyone in "groster". False when it cannot be.
        public bool SetGroupTeam(string memberId, long team, long slot = -1)
        {
            if (Group.IsEmpty() || GV.Str(Group.Get("leader", "")) != MyId
                || !NetGroup.Move(GroupList(), memberId, team, slot, GV.Int(Group.Get("size", 2L))))
                return false;
            Grp["manual"] = true;
            GroupRoster();
            GroupChanged?.Invoke();
            return true;
        }

        // ---------------------------------------------------------------- the group's room (cloud.gd 6525-7052)

        /// cloud.gd _group_send: a message into the group's room. The LEADER of a group signs every one ("sg" over
        /// group_msg_text: the group, this phone, the packet's counter and all it says): the room's keys are shared by
        /// every member and a packet names its own sender, so without it any member could speak as the leader (a new
        /// roster, REMOVE, DISBAND, a START into a match of its own). A custom room's host signs what only it may say
        /// in its own way (ROOM_SIGNED, _group_packet). [C#: `under`: former keys of the group, for one who has no others.]
        internal void GroupSend(GDict d, GDict under = null)
        {
            if (Grp.IsEmpty())
                return;
            Publish(ROOT + "/g/" + GV.Str(Grp.Get("gid", "")), GroupPacket(d, under));
        }

        /// cloud.gd _group_packet: a message to this phone's group as it goes out: this phone's next counter, sealed
        /// with the group's keys [C#: or with `under`, GroupSend's].
        internal byte[] GroupPacket(GDict d, GDict under = null)
        {
            long seq = GV.Int(Grp.Get("seq", 0L)) + 1;
            Grp["seq"] = seq;
            d["bt"] = 1L;                        // (this version's: it beats slowly with phones that say so too, group_beat_s)
            MarkApp(d);                          // [sp-e2e] "app": "unity", inside what is signed (Cloud.Apps.cs)
            string gid = GV.Str(Grp.Get("gid", ""));
            string k = GV.Str(d.Get("k", ""));
            if (Key != null && !InRoom() && GV.Truthy(Grp.Get("sign", false)))
            {
                // A group's leader (not a room's host: below) signs all it says ("sg", group_msg_text).
                d["sg"] = Sign(GroupMsgText(gid, MyId, seq, d));
            }
            else if (Key != null && InRoom() && GV.Str(Group.Get("leader", "")) == MyId && IsRoomSigned(k))
            {
                // What only a room's host may say goes out signed (the message as text "ct", its number "sn",
                // "hs" over room_ctl_text): every player in the room holds the same room keys, so without it any of
                // them could send a roster, a KICK, CLOSE or START in the host's name. The same message again (the
                // roster every GROUP_BEAT_S) keeps its number and signature: one signature per change, not per beat.
                // A 1.10.x phone reads the plain fields as before.
                string ct = GodotJson.Stringify(d);
                if (ct != GV.Str(Grp.Get("ct", "")))
                {
                    Grp["ct"] = ct;
                    Grp["sn"] = seq;
                    Grp["hs"] = Sign(RoomCtlText(gid, seq, ct));
                }
                d["ct"] = ct;
                d["sn"] = GV.Int(Grp["sn"]);
                d["hs"] = GV.Str(Grp["hs"]);
                d.Erase("lk");      // (the seats' looks ride in the signed text only: the phones that read them read that)
            }
            else if (Key != null && (GV.Str(Group.Get("leader", "")) != MyId || k == "gvk" || k == GroupKeys.KIND))
            {
                // A member signs what it says too (with its own key, the same text): no other member can say it in
                // its name (EXIT GROUP for it, a huge counter that silences it, its chat). A room's player signs this
                // way, once, all it says (its join, beat, leave, place change, chat line): its host checks it under
                // the key it asked in with, the other players under the one they know (_on_group); a 1.11.0 host
                // reads the plain fields. A room's host signs its voice keys ("gvk") this way [C#: and new keys].
                d["sg"] = Sign(GroupMsgText(gid, MyId, seq, d));
            }
            under ??= Grp;
            return Seal(d, MyId, seq, under.Get("aes") as byte[], under.Get("mac") as byte[]);
        }

        /// cloud.gd _member_key: the key a member of this phone's group signs what it says with (_group_packet), as
        /// this phone knows it: from a signed message of its here before, or from its signed lobby announce (the build
        /// that signs the one signs the other). "" for a member of a build up to 1.11.0, or one this phone never heard
        /// announce: its messages count unproven, as before. (A friend listed from an unsigned announce,
        /// _old_friend_hello, has "ts" 0: a build that signs none of this.)
        internal string MemberKey(string f)
        {
            string known = GV.Str((Grp.Get("msk", new GDict()) as GDict)?.Get(f, "") ?? "");
            if (known != "")
                return known;
            if (Peers.Get(f, new GDict()) is GDict p && IsIntable(p.Get("ts", 0L)) && GV.Int(p.Get("ts", 0L)) > 0
                && p.Get("pk") is string pk && GStr.Left(GStr.Sha256Text(pk), 32) == f)
                return pk;
            return "";
        }

        /// cloud.gd group_msg_text: what a signature over a group room message covers: the group, the sender, the
        /// packet's counter (a recorded one is of no use: counters only go up) and everything the message says, as
        /// its JSON reads once parsed (the same text on both phones).
        public static string GroupMsgText(string gid, string from, long n, GDict d)
        {
            GDict body = d.Duplicate();
            body.Erase("sg");
            body.Erase("f");
            body.Erase("n");
            return "grp|" + gid + "|" + from + "|" + n.ToString(CultureInfo.InvariantCulture) + "|"
                   + GodotJson.Stringify(GodotJson.ParseString(GodotJson.Stringify(body)));
        }

        /// cloud.gd _group_roster: the leader's roster: the truth for every member.
        internal void GroupRoster()
        {
            if (Group.IsEmpty() || GV.Str(Group.Get("leader", "")) != MyId)
                return;
            GroupSend(RosterMsg());
        }

        /// cloud.gd _roster_msg: the leader's "groster" as it goes out: the members, mode, size, status and, out of a
        /// room, the GROUP CODE with the switch JOIN BY CODE ("cj"), inside the group room's encryption.
        internal GDict RosterMsg()
        {
            var msg = new GDict
            {
                { "k", "groster" }, { "members", NetGroup.PackMembers(GroupList()) }, { "mode", GV.Str(Group.Get("mode", "")) },
                { "size", GV.Int(Group.Get("size", 2L)) }, { "status", GV.Str(Group.Get("status", "")) }, { "found", SearchFound },
            };
            if (!InRoom())
            {
                msg["code"] = GroupCode();       // (inside the group room's encryption: only members read it)
                msg["cj"] = CodeJoin;
                msg["dl"] = GV.Truthy(Group.Get("duel", false)) ? 1L : 0L;    // the leader's DUEL (1.12; older builds read DUEL from the size)
                if (NotReady() is List<object> nr)
                    msg["nr"] = nr;              // [Unity only] who is not ready (Cloud.Ready.cs; other builds ignore it)
            }
            else
            {
                msg["rr"] = Core.Rules.RoomRules.Text(RoomRules);   // the room's rules for its players (older builds ignore it)
                msg["ra"] = 1L;                  // this host opens the room again after its match (room_resume)
                msg["lk"] = RoomLooks();         // each player's banner, picture and level (older builds ignore it)
                msg["pb"] = RoomPublic ? 1L : 0L;   // whether the room is listed (its page's PUBLIC / PRIVATE; older builds ignore it)
                msg["wv"] = NumbersV();          // the host's gun numbers (older builds ignore it): _on_groster
            }
            return msg;
        }

        /// cloud.gd my_look: this phone's look on a room's seat: [picture, banner, level] (Game.avatar_ids,
        /// Game.BANNERS, 1..CARD_LEVEL_MAX): names of the game's own pictures and banners and a number, nothing else.
        /// [C#: an instance's (Godot's is static, it reads Game): GameState.ProfileToShare()'s; a new player's without
        /// a GameState.]
        public List<object> MyLook()
        {
            GDict p = game?.ProfileToShare();
            if (p == null)
                return new List<object> { GV.Str(GameState.DEFAULT_PROFILE["avatar"]), GV.Str(GameState.DEFAULT_PROFILE["banner"]), 1L };
            return new List<object>
            {
                GV.Str(p.Get("avatar", "")), GV.Str(p.Get("banner", "")),
                GMath.Clampi(1 + GV.Int(p.Get("xp", 0L)) / GameState.XP_PER_LEVEL, 1, CARD_LEVEL_MAX),
            };
        }

        /// cloud.gd look_from: a look off the wire (a "gjoin"'s, a roster's): [picture, banner, level] with the level
        /// in range. A picture or banner this game does not know (a newer game's, or anything else) becomes the
        /// default one and the rest of the look is kept, so only the game's own names are ever kept or passed on. []
        /// when it is not such a look at all. [C#: an instance's (Game.avatar_ids() is the GameState's); without a
        /// GameState no picture is known; the portrait of a newer game's look keeps its id: GameState.KeepAvatar.]
        public List<object> LookFrom(object v)
        {
            if (!(v is List<object> a) || a.Count != 3)
                return new List<object>();
            if (!(a[0] is string pic) || !(a[1] is string banner) || !GV.IsNum(a[2])
                || GV.Float(a[2]) != (double)GV.Int(a[2]) || GV.Int(a[2]) < 1 || GV.Int(a[2]) > CARD_LEVEL_MAX)
                return new List<object>();
            return new List<object>
            {
                GameState.KeepAvatar(game != null ? pic : null),
                GameState.BANNERS.Contains(banner) ? banner : GV.Str(GameState.DEFAULT_PROFILE["banner"]), GV.Int(a[2]),
            };
        }

        /// cloud.gd room_looks: the room's looks for its roster: {id: [picture, banner, level]}, this host's own and
        /// each player's that said it ("gjoin"; an older player's is left out: its seat shows the defaults).
        public GDict RoomLooks()
        {
            var looks = new GDict();
            foreach (GDict m in GroupList())
            {
                string id = GV.Str(m.Get("id", ""));
                if (id == MyId)
                    looks[MyId] = MyLook();
                else if (m.Get("lk") is List<object> lk && lk.Count > 0)
                    looks[id] = lk;
            }
            return looks;
        }

        /// cloud.gd _group_close: leaves the group here (tell: "gleave", the leader's "gend") and forgets its keys.
        internal void GroupClose(bool tell)
        {
            notReadyIn = "";                     // [Unity only] (into the next team he comes ready: Cloud.Ready.cs)
            if (CodeState == "in" && GV.Truthy(Grp.Get("joining", false)))
                CodeState = "failed";            // a join by code the leader never let in (it started a match, filled up...)
            if (!Grp.IsEmpty())
            {
                if (tell)
                    GroupSend(GV.Str(Group.Get("leader", "")) == MyId ? new GDict { { "k", "gend" } } : new GDict { { "k", "gleave" } });
                if (Connected)
                    Unsubscribe(ROOT + "/g/" + GV.Str(Grp.Get("gid", "")));
            }
            MmStop();
            Grp = new GDict();
            GrpBeatT = 0.0;
            GrpJoinT = 0.0;
            away.Clear();
            Group = new GDict();
            JoinedRules = new GDict();
            HostReopens = false;
            SearchFound = 0;
            SearchNeeded = 0;
        }

        /// cloud.gd _group_drop: the leader drops a member (EXIT GROUP, REMOVE, silent too long): the others hear the
        /// new roster.
        internal void GroupDrop(string id)
        {
            away.Back(id);
            List<object> members = GroupList();
            for (int i = 0; i < members.Count; i++)
            {
                if (members[i] is GDict m && GV.Str(m.Get("id", "")) == id)
                {
                    members.RemoveAt(i);
                    break;
                }
            }
            NetGroup.Arrange(members, GV.Int(Group.Get("size", 2L)), GV.Truthy(Grp.Get("manual", false)), InRoom());
            if (SearchNeeded > 0)
                SearchFound = members.Count;
            if (GV.Str(RoomGuest.Get("id", "")) == id)
            {
                RoomGuest = new GDict();
                RoomChanged?.Invoke();
            }
            GroupRoster();
            GroupChanged?.Invoke();
        }

        /// cloud.gd _on_group: a packet in the group's room (only its members are heard, and a "gjoin" from an id the
        /// leader invited; a blocked player never). [C#: under former keys of the group: FormerCounts.]
        internal void OnGroup(byte[] payload)
        {
            GDict d = Unseal(payload, Grp.Get("aes") as byte[], Grp.Get("mac") as byte[]);
            GDict former = null;
            if (d.IsEmpty())
            {
                d = UnsealFormer(payload, out former);
                if (d.IsEmpty())
                    return;
            }
            string f = GV.Str(d["f"]);
            string k = GV.Str(d.Get("k", ""));
            if (f == MyId || (game != null && game.IsBlocked(f)))
                return;
            string leader = GV.Str(Group.Get("leader", ""));
            if (!GroupHas(f) && !(leader == MyId && k == "gjoin" && GrpTable("invited").Has(f)))
            {
                if (former != null && leader == MyId)
                    StillThere(f, former);
                return;                          // only members, and a "gjoin" from an id the leader invited
            }
            if (former != null && !FormerCounts(d, f, former))
                return;
            long n = GV.Int(d["n"]);
            string gid = GV.Str(Grp.Get("gid", ""));
            string hostPk = GV.Str(Grp.Get("host_pk", ""));
            bool proven = false;
            if (hostPk != "" && f == leader && leader != MyId && IsRoomSigned(k))
            {
                // The room's host proved its key when it let this phone in (_on_room_answer): its roster, KICK,
                // CLOSE and START count only with its signature and a counter of their own, so no other player in
                // the room can say them, send an old one again, or use up the host's counter.
                d = RoomCtl(d, k, hostPk);
                if (d.IsEmpty())
                    return;
                proven = true;
            }
            else
            {
                GDict their = GrpTable("their");
                if (n <= GV.Int(their.Get(f, -1L)))
                    return;                      // replayed
                // A group's leader that signs (its invite or its code answer said so, with its key): whatever comes
                // under its id counts only with its signature, checked before the counter moves (a made-up packet
                // with a huge counter would otherwise silence the real leader).
                string lpk = GV.Str(Grp.Get("lpk", ""));
                string pkF = leader == MyId && InRoom() ? GV.Str((Grp.Get("signers", new GDict()) as GDict)?.Get(f, "") ?? "") : "";
                if (lpk != "" && f == leader)
                {
                    if (!(d.Get("sg") is string sg) || !Bucket("gL", 20.0, 20.0) || !VerifySigned(lpk, GroupMsgText(gid, f, n, d), sg))
                        return;
                    proven = true;
                }
                else if (f != leader && (pkF != "" || MemberKey(f) != ""))
                {
                    // A member that signs: the same, with its own key (no member speaks as another member). (At a
                    // room's host, a player of this version, _on_room_ask, says all it says with this "sg" under the
                    // key it asked in with: nothing unsigned counts, and a message in its name neither speaks for it
                    // nor silences it with a huge counter.)
                    string mpk = pkF != "" ? pkF : MemberKey(f);
                    if (!(d.Get("sg") is string sg) || !Bucket("gM", 40.0, 40.0) || !VerifySigned(mpk, GroupMsgText(gid, f, n, d), sg))
                        return;
                    if (!Grp.Has("msk"))
                        Grp["msk"] = new GDict();
                    GrpTable("msk")[f] = mpk;
                    proven = true;
                }
                else if (f == leader && ((hostPk != "" && k == "gvk") || k == GroupKeys.KIND))
                {
                    // A room's host signs its voice keys as members do (its other messages as before). [C#: and new keys: a
                    // player who was let in without its key checks them with the one they come with, whose hash is its id.]
                    string lead = hostPk != "" ? hostPk : KeyOf(d.Get("pk"), f);
                    if (!(d.Get("sg") is string sg) || !Bucket("gM", 40.0, 40.0) || !VerifySigned(lead, GroupMsgText(gid, f, n, d), sg))
                        return;
                    proven = true;
                }
                if (!Bucket("g" + f, GROUP_RATE, 12.0))
                    return;
                their[f] = n;
            }
            long now = clock.TicksMs;
            // [C#] Somebody goes to another app: his own word, or it counts for nothing, and each counts once (a room's host has
            // the number of his signed message, _room_ctl, which may come again).
            bool goes = k == GroupAway.KIND;
            long number = hostPk != "" && f == leader ? GV.Int(Grp.Get("ctl_n", -1L)) : n;
            if (goes && (!(proven || SignedByItself(f, gid, n, d)) || !away.IsNews(f, number)))
                return;
            GrpTable("seen")[f] = now;
            if (d.Has("bt"))
            {
                if (!Grp.Has("slow"))
                    Grp["slow"] = new GDict();
                GrpTable("slow")[f] = true;      // (a phone of this version: group_beat_s, _group_timeout_ms)
            }
            HeardApp(f, GroupApps.IsUnityApp(d));    // [sp-e2e] this port's phone or the Godot game's (Cloud.Apps.cs)
            bool sure = f != leader || proven || hostPk == "";    // (what comes as the host's without his signature may be another's)
            if (f == leader && sure)
            {
                if (GV.Truthy(Grp.Get("joining")) && Kept(leader, now))
                    Grp["join_ms"] = now;        // (this phone waits to be let in, and he is back only now: his time for it begins)
                Grp["leader_ms"] = now;
            }
            if (goes)
                away.Went(f, now, number);
            bool shown = goes || (sure && away.Back(f));
            switch (k)
            {
                case "gjoin":
                    if (leader == MyId)
                        OnGjoin(f, d);
                    break;
                case "groster":
                    if (f == leader && leader != MyId && !LeaderOfOtherApp(d))    // [sp-e2e] a Godot leader: left (Cloud.Apps.cs)
                        OnGroster(d);
                    break;
                case "gleave":
                    if (leader == MyId)
                        GroupDrop(f);
                    break;
                case "gbeat":                    // [Unity only] (Cloud.Ready.cs)
                    if (leader == MyId)
                        HeardBeat(f, d);
                    break;
                case BELL_KIND:
                    OnBell(f, d);
                    break;
                case "gkick":
                    if (f == leader && GV.Str(d.Get("id", "")) == MyId)
                    {
                        if (InRoom())
                            RoomGone(KickedFmt());
                        else
                        {
                            away.Shut(GV.Str(Group.Get("code", "")));
                            GroupClose(false);
                            GroupChanged?.Invoke();
                        }
                    }
                    break;
                case "gend":
                    if (f == leader)
                    {
                        if (InRoom())
                            RoomGone("THE HOST CLOSED ROOM %s");
                        else
                        {
                            GroupClose(false);
                            GroupChanged?.Invoke();
                        }
                    }
                    break;
                case "gstart":
                    if (f == leader && leader != MyId)
                        OnGstart(d);
                    break;
                case CodeRelay.GROUP_KIND:      // (sp-start: the leader's match server room code, Cloud.MatchCodes.cs)
                    if (f == leader && leader != MyId)
                        OnGroupCode(d, proven);
                    else if (leader == MyId)
                        OnGroupOther(f, d);
                    break;
                case "gslot":
                    if (leader == MyId && InRoom())
                        OnGslot(f, d);
                    break;
                case "gchat":
                    OnGchat(f, d);
                    break;
                case GROUP_EMOTE_KIND:
                    OnEmote(d, f, true);         // (Cloud.Emotes.cs)
                    break;
                case "gvk":
                    if (proven)
                        OnGvk(f, d);
                    break;
                case GroupKeys.KIND:             // [C#: Cloud.RoomCrypto.cs]
                    if (f == leader && leader != MyId && proven)
                        OnGroupKeys(d);
                    break;
            }
            if (shown)
                GroupChanged?.Invoke();          // (his AWAY comes, or goes)
        }

        /// cloud.gd _room_ctl: a signed message of this room's host (ROOM_SIGNED), opened: what its "ct" says, or {}
        /// when the signature is not the host's, its number "sn" is older than the last one's, or "ct" is another kind
        /// of message than the plain one. The last message once more (same number, same text: the roster's beat)
        /// counts without a second check of its signature.
        internal GDict RoomCtl(GDict d, string k, string hostPk)
        {
            object sn = d.Get("sn");
            if (!(d.Get("ct") is string ct) || !(d.Get("hs") is string hs) || !GV.IsNum(sn))
                return new GDict();
            long last = GV.Int(Grp.Get("ctl_n", -1L));
            long n = GV.Int(sn);
            if (n < last || (n == last && ct != GV.Str(Grp.Get("ctl_ct", ""))))
                return new GDict();
            string gid = GV.Str(Grp.Get("gid", ""));
            if (n > last && (!Bucket("gs" + gid, 4.0, 12.0) || !VerifySigned(hostPk, RoomCtlText(gid, n, ct), hs)))
                return new GDict();
            if (!(GodotJson.ParseString(ct) is GDict inner) || GV.Str(inner.Get("k", "")) != k)
                return new GDict();
            Grp["ctl_n"] = n;
            Grp["ctl_ct"] = ct;
            return inner;
        }

        /// cloud.gd _on_gslot: the room's host: a player taps an empty place ("gslot" {"t": team, "s": the roster
        /// slot}); a place someone holds, or one that is not that team's, changes nothing.
        void OnGslot(string f, GDict d)
        {
            object t = d.Get("t");
            object s = d.Get("s");
            if (RoomStarted() || !NetGroup.Whole(t) || !NetGroup.Whole(s) || Math.Abs(GV.Float(t)) > 8.0 || Math.Abs(GV.Float(s)) > 64.0)
                return;
            if (NetGroup.TakeEmpty(GroupList(), f, GV.Int(t), GV.Int(s), GV.Int(Group.Get("size", 2L))))
            {
                GroupRoster();
                GroupChanged?.Invoke();
            }
        }

        /// [C#] A player's name and outfit as its own signed announce says them now (TakeHello; this phone's own: SendHello), put into the
        /// group's list when they changed. Godot's group shows what each one wore when it came in for as long as the group lasts: who
        /// changed the outfit after that stood there in the old one on every other phone. No message of its own: a changed look is
        /// announced CARD_CHANGE_S later anyway, signed with the player's own key, and a group's members are always heard (PeerRank).
        /// The leader's list is the one its roster and its matches begin from, so the leader tells the others at once.
        internal void GroupLook(string id, string who, string bundle)
        {
            if (Group.IsEmpty() || !(Group.Get("members") is List<object> members))
                return;
            foreach (object o in members)
            {
                if (!(o is GDict m) || GV.Str(m.Get("id", "")) != id)
                    continue;
                if (PutLook(m, who, bundle))
                {
                    GroupChanged?.Invoke();
                    if (!GV.Truthy(Grp.Get("joining", false)))
                        GroupRoster();           // (the leader's only)
                }
                return;
            }
        }

        /// [C#] A member's entry of a leader's roster: what this phone heard of that player signed stands (a leader of another version keeps
        /// the outfit of the join in its list: without this the outfit would change back with each of its rosters).
        void KeepSignedLook(GDict m)
        {
            if (m != null && Peers.Get(GV.Str(m.Get("id", ""))) is GDict p && GV.Int(p.Get("ts", 0L)) > 0)
                PutLook(m, GV.Str(p.Get("name", "")), GV.Str(p.Get("bundle", "")));
        }

        /// Whether the entry's name or outfit was another one (one that holds neither is left as it is).
        static bool PutLook(GDict m, string who, string bundle)
        {
            if (who == "" || bundle == "" || !(m.Get("name") is string name) || !(m.Get("bundle") is string worn)
                || (name == who && worn == bundle))
                return false;
            m["name"] = who;
            m["bundle"] = bundle;
            return true;
        }

        /// cloud.gd _on_gjoin: the leader: an invited player joins (a new member gets its default side or the first
        /// free slot); a member that says it again gets the roster again.
        internal void OnGjoin(string f, GDict d)
        {
            List<object> members = GroupList();
            bool room = InRoom();
            long size = GV.Int(Group.Get("size", 2L));
            if (!GroupHas(f))
            {
                // (RoomStarted: a DUO / SQUAD room's START is for the players in it then. A SOLO room's one player may still be
                // on its way in: START needs its ask alone, and nobody else has a place there)
                if (members.Count >= NetGroup.Cap(size, room) || InSession || SessionMulti || (size > 1 && RoomStarted()))
                    return;
                GrpTable("invited").Erase(f);
                string who = d.Get("name") is string name && game != null ? game.CleanName(name) : "";
                string b = SaveTables.BundleInfoId(d.Get("bundle") is string bundle ? bundle : "default");
                members.Add(new GDict
                {
                    { "id", f }, { "name", who != "" ? who : "PLAYER" }, { "bundle", b },
                    { "team", room ? NetGroup.RoomSide(members) : -1L }, { "slot", -1L },
                });
                NetGroup.Arrange(members, size, GV.Truthy(Grp.Get("manual", false)), room);
                if (SearchNeeded > 0)
                    SearchFound = members.Count;
                GroupChanged?.Invoke();
            }
            List<object> lk = LookFrom(d.Get("lk"));
            if (room && lk.Count > 0)
            {
                foreach (object o in members)
                {
                    if (o is GDict m && GV.Str(m.Get("id", "")) == f && !SameLook(m.Get("lk"), lk))
                    {
                        m["lk"] = lk;            // (the player's banner, picture and level on its seat)
                        GroupChanged?.Invoke();
                    }
                }
            }
            GroupRoster();
        }

        /// cloud.gd _on_groster: a member: the leader's roster (checked by NetGroup.members_from) replaces what this
        /// phone had. Without this phone in it the leader dropped it (unless it is still joining).
        internal void OnGroster(GDict d)
        {
            long size = GV.IsNum(d.Get("size")) ? GV.Int(d["size"]) : 2;
            if (!(size == 1 || size == 2 || size == 4))
                return;
            if (InRoom() && !SameNumbers(d))
            {
                // (a second line behind the answer's "wv" that let this phone in: a room's host whose roster says
                // other gun numbers, or none, is another version's; its match would never start here)
                RoomGone("ROOM %s: ITS HOST PLAYS ANOTHER VERSION");
                return;
            }
            List<object> list = NetGroup.MembersFrom(d.Get("members"), GV.Str(Group.Get("leader", "")), size, InRoom());
            if (list.Count == 0)
                return;
            bool mine = false;
            foreach (object o in list)
                mine = mine || (o is GDict m && GV.Str(m.Get("id", "")) == MyId);
            foreach (object o in list)
                KeepSignedLook(o as GDict);
            if (!mine)
            {
                if (GV.Truthy(Grp.Get("joining", false)))
                {
                }
                else if (InRoom())
                    RoomGone("YOU ARE NO LONGER IN ROOM %s");
                else
                {
                    GroupClose(false);
                    GroupChanged?.Invoke();
                }
                return;
            }
            string gStatus = d.Get("status") is string st ? st : "idle";
            if (!(gStatus == "idle" || gStatus == "searching" || gStatus == "starting" || gStatus == "in_match"))
                gStatus = "idle";
            string mode = d.Get("mode") is string md ? GStr.Left(md, 16) : "lonewolf";
            string before = GroupState();
            if (GV.Truthy(Grp.Get("joining", false)) && CodeState == "in")
                CodeState = "";                  // the join by code is done: in the group
            Grp["joining"] = false;
            if (d.Get("code") is string gc && IsGroupCode(gc))
                Group["code"] = gc;
            away.LetIn(GV.Str(Group.Get(InRoom() ? "room" : "code", "")));
            Group["code_join"] = d.Get("cj") is bool cj && cj;
            string rulesBefore = GodotJson.Stringify(JoinedRules);
            if (InRoom() && d.Get("rr") is string rrText)
            {
                GDict rr = Core.Rules.RoomRules.Parse(rrText);
                if (!rr.IsEmpty())
                    JoinedRules = rr;
            }
            if (GodotJson.Stringify(JoinedRules) != rulesBefore)
                RoomChanged?.Invoke();
            HostReopens = InRoom() && GV.IsNum(d.Get("ra"));
            if (InRoom() && GV.IsNum(d.Get("pb")))
                JoinedPublic = GV.Int(d["pb"]) == 1 ? 1 : 0;
            if (InRoom() && d.Get("lk") is GDict looks)
            {
                foreach (object o in list)
                {
                    if (!(o is GDict m))
                        continue;
                    List<object> lk = LookFrom(looks.Get(GV.Str(m.Get("id", ""))));
                    if (lk.Count > 0)
                        m["lk"] = lk;
                }
            }
            if (!InRoom())
                TakeNotReady(d.Get("nr"), list);
            Group["members"] = list;
            away.KeepOnly(GroupHas);
            Group["status"] = gStatus;
            RoomStatusCame(gStatus);             // [C#: Cloud.MatchCodes.cs]
            Group["mode"] = mode;
            Group["size"] = size;
            object dl = d.Get("dl");
            if (GV.IsNum(dl) && !InRoom())
                Group["duel"] = GV.Int(dl) == 1 && mode == "lonewolf" && size == 1;
            else
                Group.Erase("duel");             // (a leader up to 1.11.0 says nothing: its members read DUEL from the size, Lobby.member_duel)
            SearchNeeded = gStatus == "searching" && (size == 2 || size == 4) ? 2 * size : 0;
            object found = d.Get("found");
            SearchFound = SearchNeeded > 0 ? GMath.Clampi(GV.IsNum(found) ? GV.Int(found) : list.Count, list.Count, SearchNeeded) : 0;
            if (GroupState() != before)
                GroupChanged?.Invoke();
        }

        /// cloud.gd _tick_group: every frame while in a group: "gjoin" until in, the beats, the silent dropped,
        /// invites expired. A join the leader has not let in within JOIN_TIMEOUT_MS of its start (_grp.join_ms)
        /// fails, however often the leader's rosters (without this phone) still arrive. [C#: while he is in another app that
        /// time does not run out: Kept.]
        internal void TickGroup(double delta, long now)
        {
            string leader = GV.Str(Group.Get("leader", ""));
            if (GV.Truthy(Grp.Get("joining")))
            {
                GrpJoinT -= delta;
                if (GrpJoinT <= 0.0)
                {
                    GrpJoinT = GROUP_JOIN_S;
                    GDict shared = game?.ProfileToShare() ?? new GDict();
                    var gj = new GDict { { "k", "gjoin" }, { "name", GV.Str(shared.Get("name", "")) }, { "bundle", GV.Str(shared.Get("bundle", "")) } };
                    if (InRoom())
                        gj["lk"] = MyLook();     // (the room's seats show it; builds before 1.12 ignore it)
                    GroupSend(gj);
                }
                if (now - Ms(Grp, "join_ms", now) > JOIN_TIMEOUT_MS && !Kept(leader, now))
                {
                    if (InRoom())
                        RoomGone("ROOM %s DID NOT LET YOU IN");
                    else
                    {
                        GroupClose(false);       // the leader never let this phone in
                        GroupChanged?.Invoke();
                    }
                }
                return;
            }
            GrpBeatT -= delta;
            if (GrpBeatT <= 0.0)
            {
                GrpBeatT = GroupBeatS();
                if (leader == MyId)
                    GroupRoster();
                else
                    GroupSend(Beat());
            }
            GvkTick(now);
            FollowGuesses(now);
            if (leader != MyId)
            {
                if (now - Ms(Grp, "leader_ms", now) > GroupTimeoutMs(leader) && !Kept(leader, now))
                {
                    if (InRoom())
                        RoomGone("THE HOST OF ROOM %s LEFT");
                    else
                    {
                        GroupClose(false);       // the leader is gone: so is the group
                        GroupChanged?.Invoke();
                    }
                }
                return;
            }
            List<string> gone = null;
            GDict seen = GrpTable("seen");
            foreach (GDict m in GroupList())
            {
                string id = GV.Str(m.Get("id", ""));
                if (id != MyId && now - Ms(seen, id, now) > GroupTimeoutMs(id) && !Kept(id, now))
                    (gone ??= new List<string>()).Add(id);
            }
            if (gone != null)
            {
                foreach (string id in gone)
                    GroupDrop(id);
            }
            GDict pending = GrpTable("invited");
            if (!pending.IsEmpty())
            {
                List<string> expired = null;
                foreach (KeyValuePair<string, object> e in pending)
                {
                    if (now - GV.Int(e.Value) > INVITE_TIMEOUT_MS)
                        (expired ??= new List<string>()).Add(e.Key);
                }
                if (expired != null)
                {
                    foreach (string id in expired)
                    {
                        pending.Erase(id);
                        if (GV.Str(RoomGuest.Get("id", "")) == id && !GroupHas(id))
                        {
                            RoomGuest = new GDict();    // [C#] (he never came in: the 1 vs 1's place is free again)
                            RoomChanged?.Invoke();
                        }
                        GroupChanged?.Invoke();
                    }
                }
            }
            if (GroupList().Count <= 1 && pending.IsEmpty() && SearchNeeded == 0 && !InRoom())
            {
                GroupClose(false);               // nobody joined and no invite waits: no group (a room stays open)
                GroupChanged?.Invoke();
            }
        }

        /// cloud.gd group_beat_s: the beat this phone keeps in its group: GROUP_SLOW_BEAT_S when every phone that
        /// watches it said "bt" (this version's: the leader for a member, every other member for the leader), else
        /// GROUP_BEAT_S.
        public double GroupBeatS()
        {
            if (Grp.IsEmpty() || !Grp.Has("slow"))
                return GROUP_BEAT_S;
            GDict slow = GrpTable("slow");
            string leader = GV.Str(Group.Get("leader", ""));
            if (leader != MyId)
                return slow.Has(leader) ? GROUP_SLOW_BEAT_S : GROUP_BEAT_S;
            foreach (GDict m in GroupList())
            {
                string id = GV.Str(m.Get("id", ""));
                if (id != MyId && !slow.Has(id))
                    return GROUP_BEAT_S;
            }
            return GROUP_SLOW_BEAT_S;
        }

        /// cloud.gd _group_timeout_ms: how long the phone `id` may be silent in this group before it has left:
        /// GROUP_SLOW_TIMEOUT_MS for one that said "bt" (it beats slowly), else GROUP_TIMEOUT_MS.
        internal long GroupTimeoutMs(string id) =>
            Grp.Has("slow") && GrpTable("slow").Has(id) ? GROUP_SLOW_TIMEOUT_MS : GROUP_TIMEOUT_MS;

        /// cloud.gd _group_launch: the leader starts the group's own match: a fresh match room and keys (inside the
        /// group room's encryption only) and the roster from the sides; everyone joins it, the leader hosts.
        internal void GroupLaunch(long size) =>
            GroupLaunchWith(size, NetGroup.MatchRoster(GroupList()), GStr.HexEncode(GCrypto.GenerateRandomBytes(16)),
                GCrypto.GenerateRandomBytes(32), GCrypto.GenerateRandomBytes(32), MyId);

        /// cloud.gd _group_launch_with: this unit goes into a match (its own, or one matchmaking made, hosted by
        /// `hostId`): the members hear "gstart" in the group room, then this phone enters the match room. [C#: that
        /// match room is the all-human match on the relay, _multi_enter: not ported (the top); the match is the online
        /// lane's (RoomsHooks.TicketStart).]
        internal void GroupLaunchWith(long size, List<object> roster, string room, byte[] aes, byte[] mac, string hostId)
        {
            MmStop();
            SearchNeeded = 0;
            SearchFound = 0;
            if (!Group.IsEmpty())
            {
                Group["status"] = "in_match";
                GroupSend(new GDict
                {
                    { "k", "gstart" }, { "room", room }, { "aes", GStr.Base64(aes) }, { "mac", GStr.Base64(mac) }, { "size", size },
                    { "roster", NetGroup.PackRoster(roster) }, { "host", hostId },
                });
                GroupRoster();
            }
            // (_multi_enter(room, aes, mac, size, roster, host_id): the all-human match on the relay is not ported,
            // OWNER CHANGE)
            GroupChanged?.Invoke();
        }

        /// cloud.gd _on_gstart: a member: the leader's START. Its roster must hold this phone, the leader, and members
        /// only. [C#: what follows it on the relay, _multi_enter, is not ported (the top): the room's join says it
        /// started (RoomStartedCode) and the group "in_match", for the online lane's match.]
        void OnGstart(GDict d)
        {
            if (IsRoomSoloStart(d))
            {
                RoomStartCame();                 // [C#: a SOLO room's START, Cloud.MatchCodes.cs]
                return;
            }
            if (InSession || SessionMulti || !(d.Get("room") is string room) || !(d.Get("aes") is string aesText)
                || !(d.Get("mac") is string macText) || !GV.IsNum(d.Get("size")))
                return;
            byte[] aes = GStr.FromBase64(aesText);
            byte[] mac = GStr.FromBase64(macText);
            long size = GV.Int(d["size"]);
            List<object> roster = NetGroup.RosterFrom(d.Get("roster"), size);
            if (!IsIdText(room) || aes.Length != 32 || mac.Length != 32 || roster.Count == 0)      // (room: the topic r/<room>)
                return;
            // Only the leader sends it (inside the group's encryption): the group's own match, or one that
            // matchmaking made, hosted by "host" (the leader, or another unit's leader); it holds the whole group.
            object hostV = d.Get("host", Group.Get("leader"));
            string host = hostV is string h ? h : "";
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (object o in roster)
            {
                if (o is GDict e)
                    ids.Add(GV.Str(e.Get("id", "")));
            }
            if (!ids.Contains(MyId) || !ids.Contains(GV.Str(Group.Get("leader", ""))) || !ids.Contains(host))
                return;
            foreach (GDict m in GroupList())
            {
                if (!ids.Contains(GV.Str(m.Get("id", ""))))
                    return;
            }
            RoomStartCame();
            // (_multi_enter(room, aes, mac, size, roster, host): the all-human match on the relay is not ported, OWNER
            // CHANGE)
        }

        // ---------------------------------------------------------------- the search's two calls

        /// cloud.gd seek_stop (2179): the QUICK MATCH search ends. [C#: nothing here starts one (Cloud.QuickMatch.cs's
        /// top: seeking stays false), so there is no topic to leave; the state is cleared as Godot clears it.]
        internal void SeekStop()
        {
            Seeking = false;
            SeekTeam = 0;
            QuickSeen.Clear();
            SeekHeard.Clear();
        }

        /// cloud.gd _mm_stop (6215): the gseek matchmaking ends (its topic left). [C#: nothing here begins it (the
        /// top: the match server's matchmaker), so _mm stays {}; ported as it is.]
        internal void MmStop()
        {
            if (Mm.IsEmpty())
                return;
            if (Connected)
                Unsubscribe(ROOT + "/mm/g" + GV.Int(Mm.Get("size", 2L)).ToString(CultureInfo.InvariantCulture));
            Mm = new GDict();
        }

        /// cloud.gd _group_roster, for the search side: the online lane's LobbyOnline runs the search for the rest of a
        /// match on the match server (in place of _mm_begin / _mm_tick / _mm_stop's gseek) and does what _search_begin,
        /// _mm_tick's PLAYERS n, group_search_stop and _multi_reset do to group.status, search_needed and search_found
        /// itself; each of those then sends the leader's roster, so the members' status and PLAYERS n/N follow at once
        /// (OnGroster). Nothing on a member's phone or in no group (as _group_roster).
        public void SendGroupRoster() => GroupRoster();

        /// group_changed.emit(), for the same search side (after its roster, or alone where Godot emits it alone:
        /// _search_begin in no group, group_search_stop with nothing to tell the members).
        public void RaiseGroupChanged() => GroupChanged?.Invoke();

        // ---------------------------------------------------------------- the port's helpers

        /// group.members as a list (a new empty one when there is none).
        List<object> GroupList() => Group.Get("members") as List<object> ?? new List<object>();

        /// One of _grp's dictionaries ("their", "seen", "invited", "msk", "slow", "signers"): made when missing (Godot
        /// has them from the group's start; "msk", "slow" and "signers" are made where they are first written). [C#: and
        /// "pks", "out" and "wraps", Cloud.RoomCrypto.cs's.]
        GDict GrpTable(string key)
        {
            if (Grp.Get(key) is GDict t)
                return t;
            t = new GDict();
            Grp[key] = t;
            return t;
        }

        /// The group's id, keys and size (16 + 32 + 32 + 1 bytes), as a group invite and a room's YES wrap them.
        byte[] GroupSecret(long size)
        {
            byte[] gid = GStr.HexDecode(GV.Str(Grp.Get("gid", "")));
            byte[] aes = Grp.Get("aes") as byte[] ?? Array.Empty<byte>();
            byte[] mac = Grp.Get("mac") as byte[] ?? Array.Empty<byte>();
            var sec = new byte[gid.Length + aes.Length + mac.Length + 1];
            Buffer.BlockCopy(gid, 0, sec, 0, gid.Length);
            Buffer.BlockCopy(aes, 0, sec, gid.Length, aes.Length);
            Buffer.BlockCopy(mac, 0, sec, gid.Length + aes.Length, mac.Length);
            sec[sec.Length - 1] = (byte)size;
            return sec;
        }

        /// int(d.get(key, def)) of a tick time (ms), without boxing the default (TickGroup: every frame).
        static long Ms(GDict d, string key, long def) => d.TryGetValue(key, out object v) && v != null ? GV.Int(v) : def;

        /// `k in ROOM_SIGNED`, and [C#: no kinds of cloud.gd's] the room's match server code (CodeRelay.GROUP_KIND) and the host's
        /// word that he goes to another app (GroupAway.KIND).
        static bool IsRoomSigned(string k)
        {
            if (k == CodeRelay.GROUP_KIND || k == GroupAway.KIND)
                return true;
            foreach (string s in ROOM_SIGNED)
            {
                if (s == k)
                    return true;
            }
            return false;
        }

        /// `m.get("lk", []) == lk` for two looks (Godot's == of two arrays: their items alike, types and all).
        static bool SameLook(object had, List<object> lk) => had is List<object> a && GV.Equal(a, lk);

        /// What _on_groster compares before and after: the group as its members see it (Godot's JSON.stringify of
        /// [members, status, mode, size, search_found, search_needed, code, code_join, duel]).
        string GroupState() => GodotJson.Stringify(new List<object>
        {
            Group.Get("members"), Group.Get("status"), Group.Get("mode"), Group.Get("size"), SearchFound, SearchNeeded,
            Group.Get("code", ""), Group.Get("code_join", false), Group.Get("duel"),
        });
    }
}
