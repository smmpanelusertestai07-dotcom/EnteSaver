// sp-start lane: Assets/WolfArena/Scripts/Net.Protocol/Cloud/Cloud.MatchCodes.cs, assembly WolfArena.Net.Protocol
// (engine-free). New in Unity, no Godot source: the OWNER CHANGE of 5 Dec 22:40 put the online matches on the match
// server (design/MATCH_SERVER.txt TICKETS), so a match made with known players starts in a room on that server, and the
// room's code goes to the other phones in place of what the Godot game said to them before its relay match began:
//   an accepted challenge   cloud.gd: "acc" (_on_inbox), then the match room's "join" / "joined" every second
//                           (_tick_room, _on_room) and start_session. Here the challenger's phone hears "acc"
//                           (CodeRelay.ChallengeTaken: Cloud.Lobby.cs), its search side makes the room
//                           (RoomTickets.Challenge) and the room's code goes to the one who accepted in the challenge's
//                           own match room (ROOT/r/<room>, sealed as _room_packet seals: only these two phones hold its
//                           keys), again every CodeRelay.AGAIN_S while the room waits (as "join" went every second). The
//                           challenge stays the challenger's (_outgoing, "held": WAITING FOR ..., CANCEL, no other
//                           challenge, no INVITE_TIMEOUT_MS) until its room ticket ends, as Godot kept _outgoing until
//                           "joined" started the match. A challenger's lobby that cannot start the room
//                           (RefuseChallengeRoom: a match loading there, as lobby_friends.gd _on_net_session refused the
//                           session with end_session("left")) says "bye" in the room: the one who accepted, still
//                           waiting there, leaves it and its lobby says OPPONENT LEFT (CodeRelay.ChallengeLeft), as
//                           arena.gd did when the session ended before the 1 vs 1 began. The phone that accepted hears
//                           the code (CodeRelay.CodeHeard) and its lobby takes it (TakeChallengeCode: the wait over, the
//                           room left; it asks for its place, RoomTickets.Join on team 1) or cannot (RefuseChallengeCode:
//                           a match loading there, _on_net_session's refusal again): the challenger then hears "bye" in
//                           the room at once (CodeRelay.ChallengeLeft: its room ticket stops, OPPONENT LEFT).
//   the group's own match   _group_launch_with's "gstart" (the relay match room's name and keys, to the members). Here
//   and the group's DUEL    the code of the leader's room on the match server goes in the group's room as GROUP_KIND
//                           (_group_send: the group's keys, the leader's signature where the group signs); each member
//                           asks with it (CodeRelay.CodeHeard). group_duel's "gd" challenge is not sent: the DUEL's
//                           room is the leader's (UI LobbyOnline.GroupDuel).
//   a CUSTOM ROOM's match   room_start's match: DUO / SQUAD "gstart" with the relay match room's keys (_group_launch_with),
//                           SOLO the room's own 1 vs 1 challenge ("rc": start_room_match). Here the code of the host's room on
//                           the match server goes as GROUP_KIND (kind "room") in the room's own group message, sealed with
//                           the room's keys and signed by its host as all that only a host may say (ROOM_SIGNED's way:
//                           IsRoomSigned; bound to this room and to a counter that only goes up), again every AGAIN_S while
//                           the host's room waits. A player takes it only from its room's host, proven by that signature, only
//                           while it sits in that room and no match of its runs (OnGroupCode); it is the room's START too, for
//                           a phone that missed "gstart". SOLO starts the same way (RoomSoloStart: "gstart" of size 1, no
//                           roster: the room holds two): no challenge between the two phones, so nothing on either can end as
//                           DUEL CANCELLED or OPPONENT LEFT while the room's match loads. The Godot game (1.12, 1.13, 1.14.1)
//                           has no such kind: it counts the message as the host's sign of life and does nothing with it, and it
//                           drops a "gstart" of size 1 (NetGroup.roster_from); no match of the two games together starts
//                           (Cloud.Apps.cs). THE HOST CLOSED ROOM after the START waits for the lobby (HeldRoomNotice).
// ANOTHER VERSION (_other_numbers, _numbers_member, numbers_clash): the code says its room's version, the gun numbers ("wv",
// as "join" said them) and the match protocol ("pv"). A phone with other ones does not ask (the match server refuses it):
// it answers that it plays another version (a challenge: the match room's "bye"; a group or room: GROUP_KIND "other" to the
// leader) and both lobbies say so (CodeRelay.OtherVersion). A build from before says none: only the match server tells it
// (409 "version": UPDATE NEEDED there), and the other phone waits in vain as before.
// Cloud.cs's contract stays whole: no signal, const or var that cloud.gd lacks (CloudFieldsTests); the events and kinds
// are CodeRelay's. The online Cloud's match room still carries nothing else (Cloud.MatchRoom.cs: a Lan's room does).
using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Net.Protocol
{
    /// The match server's room code on its way to the other phones of a match (the file's head): what the Cloud heard,
    /// for the lobby's search side (App/MatchmakeHooks.cs listens).
    public static class CodeRelay
    {
        /// The challenge's match-room message with the code: {k: ROOM_KIND, code}.
        public const string ROOM_KIND = "mcode";
        /// The leader's group message with its match's code: {k: GROUP_KIND, kind: "group" | "duel", code}; a custom room's
        /// host's: kind ROOM ("room"), signed as the host's other words.
        public const string GROUP_KIND = "gcode";
        /// A custom room's kind: its host's room ticket's, and its code's (RoomTicket.Kind "room").
        public const string ROOM = "room";
        /// GROUP_KIND's kind of a member's answer to its leader's code: it plays another version (OtherVersion).
        public const string OTHER = "other";
        /// A code goes again this often while its room waits for its players (a phone away for a moment hears it then).
        public const double AGAIN_S = 1.0;

        /// An online challenge this phone sent was accepted ("acc"): the Cloud, the player's id, its name.
        public static event Action<Cloud, string, string> ChallengeTaken;
        /// A match's code came for this phone: the Cloud, the kind ("challenge", "duel", "group", "room"), the code, the name of
        /// the player whose phone sent it. A challenge's code waits for the lobby's answer: Cloud.TakeChallengeCode or
        /// Cloud.RefuseChallengeCode (nobody answers: the phone that accepted gives up after JOIN_TIMEOUT_MS, DUEL
        /// CANCELLED there).
        public static event Action<Cloud, string, string, string> CodeHeard;
        /// The other phone of a challenge left before its match began (its sealed "bye" in the challenge's match room):
        /// the Cloud, the challenge's match room, that player's name. On the challenger's phone the player who accepted
        /// could not take the code (Cloud.RefuseChallengeCode); on the phone that accepted the challenger's lobby could
        /// not start the room (Cloud.RefuseChallengeRoom). The challenge is over here already (_outgoing empty, the
        /// room left): the lobby stops a room ticket it held for it and says OPPONENT LEFT.
        public static event Action<Cloud, string, string> ChallengeLeft;

        /// A phone of this match plays another version of the game (cloud.gd numbers_clash): the Cloud, the match's kind
        /// ("challenge", "group", "duel", ROOM; "" a member's answer to its leader), the code this phone was given and does not
        /// take ("" none), that player's id and its name.
        public static event Action<Cloud, string, string, string, string> OtherVersion;
        /// Tests: a Cloud's gun numbers where they are not NumbersV() (two builds of the game on one relay).
        public static Func<Cloud, long> NumbersForTest;

        public static void TellTaken(Cloud c, string id, string name) => ChallengeTaken?.Invoke(c, id, name);

        public static void TellHeard(Cloud c, string kind, string code, string from) => CodeHeard?.Invoke(c, kind, code, from);

        public static void TellLeft(Cloud c, string room, string name) => ChallengeLeft?.Invoke(c, room, name);

        public static void TellOther(Cloud c, string kind, string code, string id, string name) =>
            OtherVersion?.Invoke(c, kind, code, id, name);

        /// Whether a room ticket of `kind` has its code sent here: an accepted challenge, the group's DUEL, its own match, a
        /// free custom room's match (a paid one's players ask with the challenge's tid: no code).
        public static bool Carries(string kind) =>
            string.Equals(kind, "challenge", StringComparison.Ordinal) || string.Equals(kind, "duel", StringComparison.Ordinal)
            || string.Equals(kind, "group", StringComparison.Ordinal) || string.Equals(kind, ROOM, StringComparison.Ordinal);

        /// A room's code on the match server: 6 digits (the UI's RoomTicket.IsCode, the TICKETS contract).
        public static bool IsCode(string s)
        {
            if (s == null || s.Length != 6)
                return false;
            foreach (char ch in s)
                if (ch < '0' || ch > '9')
                    return false;
            return true;
        }

        /// Tests: nobody listens.
        public static void ResetForTests()
        {
            ChallengeTaken = null;
            CodeHeard = null;
            ChallengeLeft = null;
            OtherVersion = null;
            NumbersForTest = null;
        }
    }

    public sealed partial class Cloud
    {
        /// "acc" for this phone's challenge (Cloud.Lobby.cs, after Godot's own work): on the online Cloud a 1 vs 1
        /// challenge's match is the match server's, so its wait starts again (the code needs the time the room handshake
        /// had: _tick_invites) and the lobby hears it, once: an "acc" again for a challenge the lobby holds (a relay's
        /// replay) starts no second room. A Lan's room (RoomTransport), a team invite and a QUICK MATCH challenge go on
        /// as in Godot.
        internal void ChallengeTakenOnline(string from)
        {
            if (RoomTransport != null || !SessionTeam.IsEmpty() || GV.Truthy(Outgoing.Get("quick")) || GV.Truthy(Outgoing.Get("held")))
                return;
            Outgoing["t"] = clock.TicksMs;
            CodeRelay.TellTaken(this, from, GV.Str(Outgoing.Get("name", "")));
        }

        /// The match room of this phone's challenge ("" none): the lobby's search side holds it while its room waits.
        public string ChallengeRoomName() => Room;

        /// The lobby's room ticket for this phone's accepted challenge started (LobbyOnline.ChallengeTaken): the challenge
        /// stays this phone's one challenge until that ticket ends (LeaveChallengeRoom), as _outgoing stayed until the
        /// room's "joined": WAITING FOR ... and its CANCEL go on showing (WaitingFor, WaitingForId), no other challenge
        /// or invite goes out (Invite, TeamInvite: _outgoing is not empty), and INVITE_TIMEOUT_MS does not end it
        /// (TickInvites; the ticket ends by itself). Outgoing "held".
        public void HoldChallenge()
        {
            if (Room != "" && GV.Truthy(Outgoing.Get("took")) && GV.Str(Outgoing.Get("room", "")) == Room)
                Outgoing["held"] = true;
        }

        /// The lobby cannot start the room of this phone's accepted challenge (LobbyOnline.ChallengeTaken: no lobby, a
        /// match loading there or START greyed, another room starting, no match server): lobby_friends.gd
        /// _on_net_session refused the session that "joined" had started with end_session("left"), whose "bye" (sealed
        /// in the match room) the one who accepted hears at once (its lobby says arena.gd's OPPONENT LEFT:
        /// CodeRelay.ChallengeLeft there), and whose _outgoing = {}, session_team = {} and _leave_room() end the
        /// challenge here. No "can" goes (that would read DUEL CANCELLED there). A challenge whose room is not its
        /// accepted one (no "acc" yet, a Lan's room) is called off as before (cancel_invite).
        public void RefuseChallengeRoom()
        {
            if (InSession || RoomTransport != null || Room == "" || !GV.Truthy(Outgoing.Get("took"))
                || GV.Str(Outgoing.Get("room", "")) != Room)
            {
                CancelInvite();
                return;
            }
            Publish(ROOT + "/r/" + Room, RoomPacket(MatchVersion(new GDict { { "k", "ev" }, { "e", "bye" }, { "d", new List<object>() } })));
            Outgoing = new GDict();
            SessionTeam = new GDict();
            LeaveRoom();
        }

        /// Whether the challenge whose match room is `room` is still this phone's: its room not left, not called off
        /// (CANCEL, BLOCK: cancel_invite; the other phone's "bye").
        public bool HoldsChallenge(string room) =>
            !string.IsNullOrEmpty(room) && Room == room && GV.Str(Outgoing.Get("room", "")) == room;

        /// The code of the match server's room this phone made for `kind` goes to its other phones: an accepted
        /// challenge's in its match room (the challenge stays held: Outgoing "sent", the code that went, so its end
        /// calls nothing off: LeaveChallengeRoom), the group's own match's and the group's DUEL's in the group's room
        /// (its leader only; never in a custom room), a custom room's in that room (its host only: GroupPacket signs it).
        /// False when it did not go out (offline, not this phone's to send, no such room).
        public bool SendMatchCode(string kind, string code)
        {
            if (!CodeRelay.IsCode(code) || !Connected || RoomTransport != null)
                return false;
            if (string.Equals(kind, "challenge", StringComparison.Ordinal))
            {
                if (Room == "" || InSession || !IsHost || GV.Str(Opponent.Get("id", "")) == "")
                    return false;
                Publish(ROOT + "/r/" + Room, RoomPacket(MatchVersion(new GDict { { "k", CodeRelay.ROOM_KIND }, { "code", code } })));
                if (GV.Str(Outgoing.Get("room", "")) == Room)
                    Outgoing["sent"] = code;
                return true;
            }
            bool ofRoom = string.Equals(kind, CodeRelay.ROOM, StringComparison.Ordinal);
            if ((ofRoom || string.Equals(kind, "group", StringComparison.Ordinal) || string.Equals(kind, "duel", StringComparison.Ordinal))
                && (ofRoom ? InRoom() : InGroup() && !InRoom()) && GV.Str(Group.Get("leader", "")) == MyId)
            {
                GroupSend(MatchVersion(new GDict { { "k", CodeRelay.GROUP_KIND }, { "kind", kind }, { "code", code } }));
                return true;
            }
            return false;
        }

        /// `d` with this build's match version: the gun numbers and the match server's protocol (the head: ANOTHER VERSION).
        GDict MatchVersion(GDict d)
        {
            d["wv"] = MatchNumbers();
            d["pv"] = (long)global::WolfArena.Net.Protocol.Match.MatchProtocol.Proto;
            return d;
        }

        long MatchNumbers() => CodeRelay.NumbersForTest != null ? CodeRelay.NumbersForTest(this) : NumbersV();

        /// Whether `d` names another match version than this build's (one that says none does not).
        bool OtherMatchVersion(GDict d) =>
            (d.Has("wv") && !IsNumber(d["wv"], MatchNumbers()))
            || (d.Has("pv") && !IsNumber(d["pv"], global::WolfArena.Net.Protocol.Match.MatchProtocol.Proto));

        static bool IsNumber(object v, long n) => GV.IsNum(v) && GV.Int(v) == n;

        /// The room ticket of the challenge whose match room is `room` ended (seated, given up, stopped): outside a match
        /// the challenge is over and its room left. One whose code went out ends quietly (the other phone's ticket ends
        /// with the room's: no "can"); one whose code never went is called off (cancel_invite: the other phone, still
        /// waiting in the room, hears it at once: DUEL CANCELLED there).
        public void LeaveChallengeRoom(string room)
        {
            if (string.IsNullOrEmpty(room) || Room != room || InSession || AcceptMs > 0)
                return;
            if (GV.Str(Outgoing.Get("room", "")) != room)
                LeaveRoom();
            else if (Outgoing.Get("sent") is string)
            {
                Outgoing = new GDict();
                SessionTeam = new GDict();
                LeaveRoom();
            }
            else
                CancelInvite();
        }

        /// The lobby asks for its place with the challenge's code (LobbyOnline.CodeHeard: RoomTickets.Join): the wait of
        /// the phone that accepted is over and the match room left (no DUEL CANCELLED after JOIN_TIMEOUT_MS: the room
        /// ticket says it if the match does not start). Nothing without a challenge accepted here waiting.
        public void TakeChallengeCode()
        {
            if (AcceptMs > 0 && !InSession && RoomTransport == null)
                LeaveRoom();
        }

        /// The lobby cannot take the challenge's code now (no lobby, or a match loading there: lobby_friends.gd
        /// _on_net_session's refusals): the challenger hears it in the match room at once ("bye", sealed, as
        /// end_session("left") told the other phone: its room ticket stops, OPPONENT LEFT there), and this phone leaves
        /// the room with no DUEL CANCELLED of its own (its other match goes on). Nothing without a challenge accepted
        /// here waiting.
        public void RefuseChallengeCode()
        {
            if (AcceptMs <= 0 || InSession || RoomTransport != null || Room == "")
                return;
            Publish(ROOT + "/r/" + Room, RoomPacket(MatchVersion(new GDict { { "k", "ev" }, { "e", "bye" }, { "d", new List<object>() } })));
            LeaveRoom();
        }

        /// A packet in the challenge's match room on the online Cloud (Cloud.Mqtt.cs; the rest of _on_room is a Lan's),
        /// from the other phone only, each counter once:
        ///   the phone that accepted, waiting  the challenger's code (never from a player blocked meanwhile): its lobby
        ///                                     hears it (CodeRelay.CodeHeard) and answers (TakeChallengeCode,
        ///                                     RefuseChallengeCode); "bye" from the challenger, whose lobby could not
        ///                                     start the room (RefuseChallengeRoom): the wait is over and the room
        ///                                     left with no DUEL CANCELLED, the lobby told (CodeRelay.ChallengeLeft:
        ///                                     OPPONENT LEFT, as _on_room's "bye" ended the session the 1 vs 1 loaded)
        ///   the challenger, its "acc" heard   "bye" from the one who accepted (RefuseChallengeCode): the challenge is
        ///                                     over (no "can": they left), the room left, the lobby told
        ///                                     (CodeRelay.ChallengeLeft)
        internal void OnMatchRoomCode(byte[] payload)
        {
            if (InSession || RoomTransport != null)
                return;
            bool waits = AcceptMs > 0;
            if (!waits && !(GV.Truthy(Outgoing.Get("took")) && GV.Str(Outgoing.Get("room", "")) == Room))
                return;
            GDict d = Unseal(payload, Aes, Mac);
            if (d.IsEmpty())
                return;
            string opp = GV.Str(Opponent.Get("id", ""));
            long n = GV.Int(d.Get("n", 0L));
            if (opp == "" || GV.Str(d.Get("f", "")) != opp || n <= TheirSeq)
                return;
            TheirSeq = n;
            string kind = GV.Str(d.Get("k", ""));
            string who = GV.Str(Opponent.Get("name", "PLAYER"));
            if (kind == "ev" && GV.Str(d.Get("e", "")) == "bye")
            {
                string room = Room;
                if (!waits)
                {
                    Outgoing = new GDict();
                    SessionTeam = new GDict();
                }
                LeaveRoom();
                if (OtherMatchVersion(d))
                    CodeRelay.TellOther(this, "challenge", "", opp, who);
                else
                    CodeRelay.TellLeft(this, room, who);
                return;
            }
            if (!waits || kind != CodeRelay.ROOM_KIND || !(d.Get("code") is string code) || !CodeRelay.IsCode(code)
                || (game != null && game.IsBlocked(opp)))
                return;
            if (OtherMatchVersion(d))
            {
                Publish(ROOT + "/r/" + Room,
                    RoomPacket(MatchVersion(new GDict { { "k", "ev" }, { "e", "bye" }, { "d", new List<object>() } })));
                LeaveRoom();
                CodeRelay.TellOther(this, "challenge", code, opp, who);
                return;
            }
            CodeRelay.TellHeard(this, "challenge", code, who);
        }

        /// GROUP_KIND from the group's leader (OnGroup: a member's phone): the code of the leader's room for the group's
        /// own match or its DUEL, or for the match of the custom room this phone sits in; the lobby hears it. A room's
        /// kind counts only in a room, only `proven` (its host's signature over it, with this room's id and the host's
        /// counter: RoomCtl) and only once this phone's join is through; the group's two never in a room; none in a match.
        internal void OnGroupCode(GDict d, bool proven)
        {
            string kind = GV.Str(d.Get("kind", ""));
            bool ofRoom = kind == CodeRelay.ROOM;
            if ((!ofRoom && kind != "group" && kind != "duel") || !(d.Get("code") is string code) || !CodeRelay.IsCode(code)
                || ofRoom != InRoom() || InSession || SessionMulti)
                return;
            bool other = OtherMatchVersion(d);
            if (ofRoom)
            {
                if (!proven || JoinState != "in" || GV.Truthy(Grp.Get("joining", false)))
                    return;
                if (!other && (!GV.Truthy(Join.Get("started", false)) || GV.Str(Group.Get("status", "")) != "in_match"))
                    RoomStartCame();             // (its "gstart" never got here: a phone away for a moment)
            }
            string leader = GV.Str(Group.Get("leader", ""));
            string name = "";
            foreach (GDict m in GroupList())
            {
                if (GV.Str(m.Get("id", "")) == leader)
                    name = GV.Str(m.Get("name", ""));
            }
            if (other)
            {
                GroupSend(MatchVersion(new GDict { { "k", CodeRelay.GROUP_KIND }, { "kind", CodeRelay.OTHER } }));
                CodeRelay.TellOther(this, kind, code, leader, name);
                return;
            }
            CodeRelay.TellHeard(this, kind, code, name);
        }

        /// GROUP_KIND to this phone, the group's leader or the room's host, from the member `f` (OnGroup): "other", it plays
        /// another version than this phone's match (_numbers_member: it is LEFT from the start), the lobby hears it.
        internal void OnGroupOther(string f, GDict d)
        {
            if (GV.Str(d.Get("kind", "")) != CodeRelay.OTHER || !OtherMatchVersion(d) || InSession || SessionMulti)
                return;
            foreach (GDict m in GroupList())
            {
                if (GV.Str(m.Get("id", "")) == f)
                {
                    CodeRelay.TellOther(this, "", "", f, GV.Str(m.Get("name", "")));
                    return;
                }
            }
        }

        // ---------------------------------------------------------------- a custom room's START

        /// The host's START of a SOLO room (RoomStart; start_room_match's challenge "rc" in the Godot game, the head): its
        /// player hears it as a DUO's or SQUAD's players hear theirs, "gstart" from the host, signed, here with the size
        /// alone, and the roster says "in_match"; the match itself is the match server's (its code: SendMatchCode; a paid
        /// room's: the challenge's tid).
        void RoomSoloStart()
        {
            MmStop();
            SearchNeeded = 0;
            SearchFound = 0;
            Group["status"] = "in_match";
            GroupSend(new GDict { { "k", "gstart" }, { "size", 1L } });
            GroupRoster();
            GroupChanged?.Invoke();
        }

        /// Whether this room's START went, its match not here yet: the group says "in_match", which stands for the session_multi
        /// that _multi_enter set as the START went (never set here). The match is the one of the players and places START had:
        /// nobody new comes into a DUO / SQUAD room (OnGjoin, as in _on_gjoin) and no place changes (OnGslot, RoomTake: Godot's
        /// match kept the roster of its "gstart"; here each phone asks for its side as the room shows it).
        bool RoomStarted() => InRoom() && GV.Str(Group.Get("status", "")) == "in_match";

        /// Whether the host's "gstart" is this SOLO room's START (RoomSoloStart's): OnGstart.
        bool IsRoomSoloStart(GDict d) =>
            InRoom() && !Join.IsEmpty() && !InSession && !SessionMulti && GV.IsNum(d.Get("size")) && GV.Int(d["size"]) == 1
            && GV.Int(Group.Get("size", 2L)) == 1;

        /// This phone's room started (OnGstart's own work once its checks passed): no search goes on, the group says
        /// "in_match", the join that START came for (RoomStartedCode, RoomKeep).
        void RoomStartCame()
        {
            SeekStop();
            MmStop();
            SearchNeeded = 0;
            SearchFound = 0;
            Group["status"] = "in_match";
            if (InRoom() && !Join.IsEmpty())
                Join["started"] = true;          // (the room's START: room_keep knows its close from a plain CLOSE ROOM)
            GroupChanged?.Invoke();
        }

        /// The host's roster of this room (OnGroster, signed): "in_match" is its START, for a phone that missed "gstart" (a
        /// paid room sends no code), and "idle" says that START did not go (the host's lobby: GroupMatchOver) or is over:
        /// the join is a plain one again (Godot's left "started" on the join: the next CLOSE ROOM then said nothing).
        void RoomStatusCame(string status)
        {
            if (!InRoom() || Join.IsEmpty())
                return;
            if (status == "in_match")
                Join["started"] = true;
            else if (status == "idle")
                Join.Erase("started");
        }

        /// What the match of the room this phone sits in needs once its host closed that room for it (RoomGone, before the
        /// group and its rules go): the room's rules (Godot kept them as its START came: _multi_enter's session_rules), this
        /// phone's side in it and its host's name. Here the host closes the room as its own seat comes, mostly before this
        /// phone's seat.
        void KeepForItsMatch()
        {
            LeftRoom["rules"] = JoinedRules.Duplicate(true);
            LeftRoom["team"] = RoomTeam();
            string leader = GV.Str(Group.Get("leader", ""));
            foreach (GDict m in GroupList())
            {
                if (GV.Str(m.Get("id", "")) == leader)
                    LeftRoom["host"] = GV.Str(m.Get("name", ""));
            }
        }

        /// The custom room `code` as its host closed it for the match its START began, with this phone's seat still to come:
        /// {"rules", "host" (the host's name) ...}; {} for a room this phone is still in, left itself or was put out of.
        public GDict RoomClosedForMatch(string code) =>
            !string.IsNullOrEmpty(code) && LeftRoom.Has("rules") && LeftRoom.Get("j") is GDict j && GV.Str(j.Get("code", "")) == code
                ? LeftRoom : new GDict();

        /// THE HOST CLOSED ROOM that came after the room's START (RoomGone; "" none). _room_gone says nothing while the
        /// match the START began goes on (session_multi, set as the START came); here that match is on its way from the match
        /// server and the host closes its room as soon as its own seat comes, up to a ticket's next ask before this phone's
        /// seat: whether the match came, only the lobby knows (LobbyOnline.FollowRoomEnd).
        public string HeldRoomNotice() => LeftRoom.Get("say") as string ?? "";

        /// The lobby's answer to HeldRoomNotice: `say` (this phone's match did not come) says it as _room_gone does
        /// (RoomNotice, RoomChanged); else it is forgotten.
        public void SayRoomNotice(bool say)
        {
            string text = HeldRoomNotice();
            if (text == "")
                return;
            LeftRoom.Erase("say");
            if (!say || InSession || SessionMulti)
                return;
            RoomNotice = text;
            RoomChanged?.Invoke();
        }
    }
}
