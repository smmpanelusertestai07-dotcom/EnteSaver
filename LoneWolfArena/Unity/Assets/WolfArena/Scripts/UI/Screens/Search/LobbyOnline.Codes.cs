// sp-start lane: Assets/WolfArena/Scripts/UI/Screens/Search/LobbyOnline.Codes.cs, assembly WolfArena.UI.
// The matches made with known players reach their match on the match server (New in Unity, no Godot source: what the
// Godot room handshake and lobby_friends.gd _on_net_session did; Net.Protocol Cloud.MatchCodes.cs's head says what goes
// on the wire). App/MatchmakeHooks.cs hands the Cloud's CodeRelay events to LobbyOnline:
//   an accepted challenge   ChallengeTaken: the challenger's room (RoomTickets.Challenge: the other player on team 1).
//                           Its code goes to the one who accepted (Cloud.SendMatchCode, in the challenge's own match
//                           room), again every CodeRelay.AGAIN_S while the room waits; once the room's ticket ends the
//                           challenge's room is left, or the challenge called off when its code never went out (the
//                           other phone hears it at once: DUEL CANCELLED there). A challenge that cannot start here is
//                           called off with the reason as its notice.
//   the group's DUEL and    the leader's room's code goes to the members in the group's room, the same way.
//   its own match
//   a code heard            CodeHeard: RoomTickets.Join with it (a challenge's and a DUEL's other side on team 1, a
//                           group member on its own team), once a code; one that cannot be asked for is a notice.
// A custom room's code is the rooms lane's (RoomTickets' TODO(social)).
using System;
using WolfArena.Core;
using WolfArena.Net.Protocol;

namespace WolfArena.UI
{
    public sealed partial class LobbyOnline
    {
        double codeT;
        string codeSent = "";            // the code the running room ticket sends (again every AGAIN_S)
        string codeTaken = "";           // the code this phone last asked with (the owner sends it again: AGAIN_S)
        string heldRoom = "";            // the match room of the challenge whose room ticket runs

        /// CodeRelay.ChallengeTaken: the player this phone challenged accepted. Its room on the match server starts
        /// (StartChallenge); when it cannot (no lobby here or a match loading on it, as _on_net_session refused a 1 vs 1
        /// then; a match starting; the server closed) the challenge is called off and the notice says why. "" when it
        /// goes.
        public string ChallengeTaken(Cloud c, string id, string name)
        {
            if (c == null || !ReferenceEquals(c, cloudOf()))
                return "";
            string other = string.IsNullOrEmpty(name) ? RoomTickets.OTHER_PLAYER : name;
            string why = lobby == null || matchLoading || lobby.StartDisabled ? RoomTickets.NOT_READY : StartChallenge(other);
            if (why.Length == 0)
            {
                heldRoom = c.ChallengeRoomName();
                return "";
            }
            c.CancelInvite();
            ISearchLobby l = lobby;
            if (l != null && l.Dialogs != null && !l.StartDisabled)
                l.Dialogs.Notice(RoomTickets.DUEL_CANCELLED, why);
            return why;
        }

        /// CodeRelay.CodeHeard: a match's code for this phone (`kind` "challenge", "duel" or "group", `from` the name of
        /// the player whose phone sent it): this phone asks for its place (RoomTickets.Join), once a code. Not with no
        /// lobby here or a match loading on it, nor a 1 vs 1 while START is greyed (_on_net_session's refusals: the seat
        /// would be given back). "" when it asks (or had asked), else why not (a notice when the lobby is up).
        public string CodeHeard(Cloud c, string kind, string code, string from)
        {
            if (c == null || !ReferenceEquals(c, cloudOf()) || !CodeRelay.Carries(kind))
                return "";
            if (string.Equals(code, codeTaken, StringComparison.Ordinal))
                return "";
            bool group = string.Equals(kind, "group", StringComparison.Ordinal);
            if (lobby == null || matchLoading || (lobby.StartDisabled && !group))
                return RoomTickets.NOT_READY;
            codeTaken = code ?? "";
            string why = JoinRoom(kind, code, group ? -1 : 1, string.IsNullOrEmpty(from) ? RoomTickets.OTHER_PLAYER : from);
            ISearchLobby l = lobby;
            if (why.Length != 0 && l.Dialogs != null && !l.StartDisabled)
            {
                int size = c.Group.IsEmpty() ? 1 : (int)GV.Int(c.Group.Get("size", 1L));
                l.Dialogs.Notice(group ? TeamTitle(size) : RoomTickets.DUEL_CANCELLED, why);
            }
            return why;
        }

        /// Every frame, after the room ticket's: the code of this phone's room for an accepted challenge, the group's
        /// DUEL or its own match goes out at once and every AGAIN_S while the room waits for its players; the challenge's
        /// match room is let go once its ticket ended. Allocates nothing on a frame that sends nothing.
        void ProcessCodes(Cloud c, double delta)
        {
            RoomTicket t = room;
            bool waits = c != null && t != null && t.Running && t.Owner && !t.Starting && t.Code.Length != 0 && CodeRelay.Carries(t.Kind);
            if (waits)
            {
                codeT -= delta;
                if (!string.Equals(t.Code, codeSent, StringComparison.Ordinal) || codeT <= 0.0)
                {
                    codeSent = t.Code;
                    codeT = CodeRelay.AGAIN_S;
                    bool mine = !string.Equals(t.Kind, "challenge", StringComparison.Ordinal)
                        || (heldRoom.Length != 0 && string.Equals(c.ChallengeRoomName(), heldRoom, StringComparison.Ordinal));
                    if (mine)
                        c.SendMatchCode(t.Kind, t.Code);     // (offline: it goes again after AGAIN_S)
                }
            }
            else if (codeSent.Length != 0)
                codeSent = "";
            if (heldRoom.Length != 0 && (t == null || !t.Running || !string.Equals(t.Kind, "challenge", StringComparison.Ordinal)))
            {
                c?.LeaveChallengeRoom(heldRoom);
                heldRoom = "";
            }
        }
    }
}
