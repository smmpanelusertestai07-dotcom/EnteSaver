// sp-start lane: Assets/WolfArena/Scripts/UI/Screens/Search/LobbyOnline.Codes.cs, assembly WolfArena.UI.
// The matches made with known players reach their match on the match server (New in Unity, no Godot source: what the
// Godot room handshake and lobby_friends.gd _on_net_session did; Net.Protocol Cloud.MatchCodes.cs's head says what goes
// on the wire). App/MatchmakeHooks.cs hands the Cloud's CodeRelay events to LobbyOnline:
//   an accepted challenge   ChallengeTaken: the challenger's room (RoomTickets.Challenge: the other player on team 1),
//                           the challenge held for it (Cloud.HoldChallenge: WAITING FOR ... and CANCEL stay, no other
//                           challenge, no timeout). Its code goes to the one who accepted (Cloud.SendMatchCode, in the
//                           challenge's own match room), again every CodeRelay.AGAIN_S while the room waits; once the
//                           room's ticket ends the challenge is let go (Cloud.LeaveChallengeRoom: quietly once its code
//                           went, else called off: the other phone hears it at once, DUEL CANCELLED there). Called off
//                           here meanwhile (CANCEL, BLOCK: no longer Cloud.HoldsChallenge), its ticket stops; the other
//                           phone unable to take the code (ChallengeLeft), its ticket stops with arena.gd's OPPONENT LEFT
//                           notice. A challenge that cannot start here is refused as _on_net_session refused its session
//                           (Cloud.RefuseChallengeRoom: "bye", so the other phone says OPPONENT LEFT, ChallengeLeft
//                           there), and this lobby's notice says why when it is up.
//   the group's DUEL and    the leader's room's code goes to the members in the group's room, the same way.
//   its own match
//   a free CUSTOM ROOM's    the host's ticket's code goes to the room's players in the room's own group message, the same
//   match                   way (DUO, SQUAD and SOLO: Cloud.MatchCodes.cs's head); a player asks for its place on its side of
//                           the room (SOLO: the host on team 0, its player on 1).
//   a code heard            CodeHeard: RoomTickets.Join with it (a challenge's and a DUEL's other side on team 1, a
//                           group member on its own team), once a code; one that cannot be asked for is a notice. A
//                           challenge's code is answered (Cloud.TakeChallengeCode once asked for; RefuseChallengeCode
//                           when it cannot be: the challenger hears it at once, as _on_net_session's
//                           end_session("left")).
//   another version         OtherVersion: a player of another version of the game (lobby_friends.gd _other_version): its
//                           notice over the bare lobby or a custom room's page (whose OK and back lead to that page
//                           again), over any other page only the FRIENDS window's line.
using System;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game.Online;
using WolfArena.Net.Protocol;
using WolfArena.Server;

namespace WolfArena.UI
{
    public sealed partial class LobbyOnline
    {
        /// arena.gd's words when the other phone left before the match began (its session ended while the 1 vs 1 loaded):
        /// the notice under OnlineEnd.OPPONENT_LEFT on either phone of a challenge whose other side could not go on (the
        /// one who accepted could not take the code, or the challenger's lobby could not start the room).
        public const string LEFT_BEFORE = "The other player left before the match began. Nothing was counted.";

        /// lobby_friends.gd _other_version's notice and its line in the FRIENDS window (_net_note).
        public const string ANOTHER_VERSION = "ANOTHER VERSION";
        public const string OTHER_VERSION_TEXT =
            "%s plays another version of the game: the match did not start. Both players need the latest update.";
        public const string OTHER_VERSION_LINE = "%s PLAYS ANOTHER VERSION";

        double codeT;
        string codeSent = "";            // the code the running room ticket sends (again every AGAIN_S)
        string codeTaken = "";           // the code this phone last asked with (the owner sends it again: AGAIN_S)
        string heldRoom = "";            // the match room of the challenge whose room ticket runs

        /// CodeRelay.ChallengeTaken: the player this phone challenged accepted. Its room on the match server starts
        /// (StartChallenge); when it cannot (no lobby here or a match loading on it, as lobby_friends.gd _on_net_session
        /// refused a 1 vs 1 then; a match starting; the server closed) the challenge ends as that refusal ended its
        /// session (Cloud.RefuseChallengeRoom: end_session("left")'s "bye", so the one who accepted reads arena.gd's
        /// OPPONENT LEFT, not DUEL CANCELLED) and this lobby's notice says why. "" when it goes.
        public string ChallengeTaken(Cloud c, string id, string name)
        {
            if (c == null || !ReferenceEquals(c, cloudOf()))
                return "";
            string other = string.IsNullOrEmpty(name) ? RoomTickets.OTHER_PLAYER : name;
            string why = lobby == null || matchLoading || lobby.StartDisabled ? RoomTickets.NOT_READY : StartChallenge(other);
            if (why.Length == 0)
            {
                heldRoom = c.ChallengeRoomName();
                c.HoldChallenge();
                return "";
            }
            c.RefuseChallengeRoom();
            ISearchLobby l = lobby;
            if (l != null && l.Dialogs != null && !l.StartDisabled)
                l.Dialogs.Notice(RoomTickets.DUEL_CANCELLED, why);
            return why;
        }

        /// CodeRelay.CodeHeard: a match's code for this phone (`kind` "challenge", "duel", "group" or "room", `from` the name
        /// of the player whose phone sent it): this phone asks for its place (RoomTickets.Join), once a code. Not with no
        /// lobby here or a match loading on it, nor a 1 vs 1 while START is greyed (_on_net_session's refusals: the seat
        /// would be given back): the owner's phone says a group's and a room's again, so a lobby that is back takes it then.
        /// A custom room's only while this phone sits in one (the Cloud has checked which: OnGroupCode), never in the room of
        /// its paid challenge (InPaidRoom). A challenge's code is answered: taken once asked for (the wait over), else refused
        /// (the challenger hears it at once, as end_session("left") told it). "" when it asks (or had asked), else why not (a
        /// notice when the lobby is up).
        public string CodeHeard(Cloud c, string kind, string code, string from)
        {
            if (c == null || !ReferenceEquals(c, cloudOf()) || !CodeRelay.Carries(kind))
                return "";
            if (string.Equals(code, codeTaken, StringComparison.Ordinal))
                return "";
            bool challenge = string.Equals(kind, "challenge", StringComparison.Ordinal);
            bool group = string.Equals(kind, "group", StringComparison.Ordinal);
            bool ofRoom = string.Equals(kind, CodeRelay.ROOM, StringComparison.Ordinal);
            if (ofRoom && (!c.InRoom() || InPaidRoom(c)))
                return "";
            int size = c.Group.IsEmpty() ? 1 : (int)GV.Int(c.Group.Get("size", 1L));
            if (lobby == null || matchLoading || (lobby.StartDisabled && !group && !(ofRoom && size > 1)))
            {
                if (challenge)
                    c.RefuseChallengeCode();
                return RoomTickets.NOT_READY;
            }
            codeTaken = code ?? "";
            string why = JoinRoom(kind, code, group || ofRoom ? -1 : 1, string.IsNullOrEmpty(from) ? RoomTickets.OTHER_PLAYER : from);
            if (challenge)
            {
                if (why.Length == 0)
                    c.TakeChallengeCode();
                else
                    c.RefuseChallengeCode();
            }
            ISearchLobby l = lobby;
            if (why.Length != 0 && l.Dialogs != null && !l.StartDisabled)
                l.Dialogs.Notice(group ? TeamTitle(size) : ofRoom ? RoomTickets.CUSTOM_ROOM : RoomTickets.DUEL_CANCELLED, why);
            return why;
        }

        // the room this phone is in is its paid challenge's: its match comes with the challenge's own ask alone ({tid}:
        // FollowPaidStart), whatever code is said there (this game's hosts say none: CodeRelay.Carries)
        static bool InPaidRoom(Cloud c)
        {
            if (!Services.TryGet(out ServerApi api) || api.Paid.IsEmpty())
                return false;
            string code = c.JoiningCode();
            return code.Length != 0 && string.Equals(api.Paid.Get("code") as string, code, StringComparison.Ordinal);
        }

        /// CodeRelay.ChallengeLeft: the other phone of a challenge left before its match began, its "bye" in the
        /// challenge's match room `matchRoom`: on the challenger's phone the player who accepted could not take the code
        /// (Cloud.RefuseChallengeCode: the room ticket held for that room stops), on the phone that accepted the
        /// challenger's lobby could not start the room (Cloud.RefuseChallengeRoom: no ticket here yet). The challenge
        /// is over on the Cloud already; the notice says it as arena.gd did when the session ended before the 1 vs 1
        /// began (OPPONENT LEFT, LEFT_BEFORE). "" when it was not this lobby's challenge (another Cloud, another room
        /// than the one held), else the notice's text.
        public string ChallengeLeft(Cloud c, string matchRoom, string name)
        {
            if (c == null || !ReferenceEquals(c, cloudOf()) || string.IsNullOrEmpty(matchRoom))
                return "";
            if (heldRoom.Length != 0)
            {
                if (!string.Equals(matchRoom, heldRoom, StringComparison.Ordinal))
                    return "";
                heldRoom = "";
                RoomTicket t = room;
                if (t != null && t.Running && t.Owner && string.Equals(t.Kind, "challenge", StringComparison.Ordinal))
                {
                    t.Stop();
                    ForgetRoom();
                }
            }
            ISearchLobby l = lobby;
            if (l != null && l.Dialogs != null && !l.StartDisabled)
                l.Dialogs.Notice(OnlineEnd.OPPONENT_LEFT, LEFT_BEFORE);
            return LEFT_BEFORE;
        }

        /// CodeRelay.OtherVersion (lobby_friends.gd _other_version): `name` (`id`) plays another version of the game than this
        /// phone. Its `code` was not taken here (said once a code, however often the owner sends it); a challenge's other
        /// phone said so in the match room (the challenge is over on the Cloud: its ticket stops, as ChallengeLeft's); or a
        /// group's member did to its leader, a room's to its host: the ticket stops with nobody else to come, else the match
        /// starts without that player (_numbers_member). The notice's text, "" when nothing is said (SayOtherVersion: how the
        /// lobby says it over what is open there).
        public string OtherVersion(Cloud c, string kind, string code, string id, string name)
        {
            if (c == null || !ReferenceEquals(c, cloudOf()))
                return "";
            string ended = "";
            bool asked = false;                          // (this phone's own challenge: its player hears a no)
            if (!string.IsNullOrEmpty(code))
            {
                if (string.Equals(code, codeTaken, StringComparison.Ordinal))
                    return "";
                codeTaken = code;
            }
            else
            {
                RoomTicket t = room;
                bool challenge = string.Equals(kind, "challenge", StringComparison.Ordinal);
                bool mine = t != null && t.Running && t.Owner && challenge == string.Equals(t.Kind, "challenge", StringComparison.Ordinal);
                if (!challenge && !(mine && t.OtherVersion(id, name)))
                    return "";
                asked = challenge && (mine || heldRoom.Length != 0);
                heldRoom = "";
                if (mine)
                {
                    ended = t.Kind;
                    t.Stop();
                    ForgetRoom();
                    duelWith = "";
                    GroupMatchOver(c);
                }
            }
            string text = OtherVersionText(name);
            if (ended.Length != 0)
                RoomTickets.TellEnded(ended, text);
            SayOtherVersion(name, text, asked);
            return text;
        }

        static string OtherVersionText(string name) =>
            GStr.Format(OTHER_VERSION_TEXT, string.IsNullOrEmpty(name) ? RoomTickets.OTHER_PLAYER : name);

        /// What this lobby shows of it, as lobby_friends.gd does: `asked`, this phone's own challenge, comes as a no
        /// (_on_net_answered: the TEAM's invite popup reads DECLINED), any other as a match that never got going
        /// (_on_net_invite_failed: the popup of the challenge taken here, CONNECTING, gives way); then _other_version: the
        /// FRIENDS window's line, and the notice when nothing is open or over a custom room's page (NoticeOverRooms). Any other
        /// page or popup stays as the player has it. Nothing while a match loads.
        void SayOtherVersion(string name, string text, bool asked)
        {
            ISearchLobby l = lobby;
            if (l == null || l.Dialogs == null || l.StartDisabled)
                return;
            string who = string.IsNullOrEmpty(name) ? RoomTickets.OTHER_PLAYER : name;
            SocialLobby social = SocialHooks.Current;
            if (asked)
                social?.Env.InviteAnswered?.Invoke(false, who);
            else if (l.Dialogs.Modal?.Q<UiButton>("AcceptButton") != null)
                l.Dialogs.CloseModal();
            social?.Friends.Note(GStr.Format(OTHER_VERSION_LINE, who));
            VisualElement open = l.Dialogs.Modal;
            // (the results' stand-in lobby, RematchLobby, is its own popup: it reads the title)
            if (open == null || ReferenceEquals(open, l.Root) || OverRooms(open))
                NoticeOverRooms(l.Dialogs, ANOTHER_VERSION, text);
        }

        // lobby_friends.gd's on_rooms: CUSTOM ROOM was the lobby's last page of its kind (_net_kind in ["room", "rooms"]) and
        // what is open (`open`) carries the live room list (its meta "rooms_live"): the room's page, the list, a question there
        bool OverRooms(VisualElement open) =>
            open != null && RoomsHost.RoomsKindOn(ServedLobby) && UiLayout.HasMeta(open, "rooms_live");

        /// A notice whose OK and back lead to the custom room's page (or the list) it came over again, the live room list
        /// going on under it; over anything else they close it.
        void NoticeOverRooms(IPopupFrame dialogs, string title, string text)
        {
            bool onRooms = OverRooms(dialogs.Modal);
            Lobby served = ServedLobby;
            string page = RoomsHost.Screen?.Page ?? "rooms";
            dialogs.Notice(title, text);
            if (!onRooms)
                return;
            Action back = () => RoomsHost.OpenAgain(served, page);
            UiLayout.SetMeta(dialogs.Modal, "rooms_live", true);
            dialogs.OnBack = back;
            if (dialogs.Modal.Q<UiButton>("NoticeOk") is UiButton ok)
                ok.Pressed += back;
        }

        /// Every frame, after the room ticket's: a challenge called off here while its room ticket runs (CANCEL, BLOCK:
        /// the Cloud no longer holds it) stops that ticket; the code of this phone's room for an accepted challenge, the
        /// group's DUEL, its own match or a custom room's goes out at once and every AGAIN_S while the room waits for its
        /// players; the challenge is let go once its ticket ended. Allocates nothing on a frame that sends nothing.
        void ProcessCodes(Cloud c, double delta)
        {
            RoomTicket t = room;
            if (heldRoom.Length != 0 && c != null && t != null && t.Running && t.Owner
                && string.Equals(t.Kind, "challenge", StringComparison.Ordinal) && !c.HoldsChallenge(heldRoom))
            {
                heldRoom = "";                              // (called off: the other phone heard "can", or hears its
                t.Stop();                                   // ticket end as the room goes: DUEL CANCELLED there)
                ForgetRoom();
                t = null;
            }
            bool waits = c != null && t != null && t.Running && t.Owner && !t.Starting && t.Code.Length != 0 && CodeRelay.Carries(t.Kind);
            if (waits)
            {
                codeT -= delta;
                if (!string.Equals(t.Code, codeSent, StringComparison.Ordinal) || codeT <= 0.0)
                {
                    codeSent = t.Code;
                    codeT = CodeRelay.AGAIN_S;
                    bool mine = !string.Equals(t.Kind, "challenge", StringComparison.Ordinal)
                        || (heldRoom.Length != 0 && c.HoldsChallenge(heldRoom));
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
