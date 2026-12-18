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
// A custom room's code is the rooms lane's (RoomTickets' TODO(social)): nothing here sends it, and a group that is a
// custom room never takes GROUP_KIND.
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
        /// The leader's group message with its match's code: {k: GROUP_KIND, kind: "group" | "duel", code}.
        public const string GROUP_KIND = "gcode";
        /// A code goes again this often while its room waits for its players (a phone away for a moment hears it then).
        public const double AGAIN_S = 1.0;

        /// An online challenge this phone sent was accepted ("acc"): the Cloud, the player's id, its name.
        public static event Action<Cloud, string, string> ChallengeTaken;
        /// A match's code came for this phone: the Cloud, the kind ("challenge", "duel", "group"), the code, the name of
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

        public static void TellTaken(Cloud c, string id, string name) => ChallengeTaken?.Invoke(c, id, name);

        public static void TellHeard(Cloud c, string kind, string code, string from) => CodeHeard?.Invoke(c, kind, code, from);

        public static void TellLeft(Cloud c, string room, string name) => ChallengeLeft?.Invoke(c, room, name);

        /// Whether a room ticket of `kind` has its code sent here: an accepted challenge, the group's DUEL, its own match.
        public static bool Carries(string kind) =>
            string.Equals(kind, "challenge", StringComparison.Ordinal) || string.Equals(kind, "duel", StringComparison.Ordinal)
            || string.Equals(kind, "group", StringComparison.Ordinal);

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
            Publish(ROOT + "/r/" + Room, RoomPacket(new GDict { { "k", "ev" }, { "e", "bye" }, { "d", new List<object>() } }));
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
        /// (its leader only; never a custom room's). False when it did not go out (offline, not this phone's to send,
        /// no such room).
        public bool SendMatchCode(string kind, string code)
        {
            if (!CodeRelay.IsCode(code) || !Connected || RoomTransport != null)
                return false;
            if (string.Equals(kind, "challenge", StringComparison.Ordinal))
            {
                if (Room == "" || InSession || !IsHost || GV.Str(Opponent.Get("id", "")) == "")
                    return false;
                Publish(ROOT + "/r/" + Room, RoomPacket(new GDict { { "k", CodeRelay.ROOM_KIND }, { "code", code } }));
                if (GV.Str(Outgoing.Get("room", "")) == Room)
                    Outgoing["sent"] = code;
                return true;
            }
            if ((string.Equals(kind, "group", StringComparison.Ordinal) || string.Equals(kind, "duel", StringComparison.Ordinal))
                && InGroup() && !InRoom() && GV.Str(Group.Get("leader", "")) == MyId)
            {
                GroupSend(new GDict { { "k", CodeRelay.GROUP_KIND }, { "kind", kind }, { "code", code } });
                return true;
            }
            return false;
        }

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
            Publish(ROOT + "/r/" + Room, RoomPacket(new GDict { { "k", "ev" }, { "e", "bye" }, { "d", new List<object>() } }));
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
                CodeRelay.TellLeft(this, room, who);
                return;
            }
            if (!waits || kind != CodeRelay.ROOM_KIND || !(d.Get("code") is string code) || !CodeRelay.IsCode(code)
                || (game != null && game.IsBlocked(opp)))
                return;
            CodeRelay.TellHeard(this, "challenge", code, who);
        }

        /// GROUP_KIND from the group's leader (OnGroup: a member's phone): the code of the leader's room for the group's
        /// own match or its DUEL; the lobby hears it. Not in a custom room (its START is the rooms lane's) nor a match.
        internal void OnGroupCode(GDict d)
        {
            string kind = GV.Str(d.Get("kind", ""));
            if ((kind != "group" && kind != "duel") || !(d.Get("code") is string code) || !CodeRelay.IsCode(code)
                || InRoom() || InSession || SessionMulti)
                return;
            string leader = GV.Str(Group.Get("leader", ""));
            string name = "";
            foreach (GDict m in GroupList())
            {
                if (GV.Str(m.Get("id", "")) == leader)
                    name = GV.Str(m.Get("name", ""));
            }
            CodeRelay.TellHeard(this, kind, code, name);
        }
    }
}
