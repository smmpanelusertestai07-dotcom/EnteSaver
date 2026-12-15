// The lan lane, STEP 2: Assets/WolfArena/Scripts/Net.Protocol/Cloud/IRoomTransport.cs. What a Cloud's match room goes
// over when it is not the relay. In Godot a Lan extends Cloud and overrides two of its functions: _room_send (the
// room's messages go on the TCP connection to the other phone, never to the relay) and _leave_room (Cloud's, then the
// connection closes and the Lan is offline). Unity's Cloud is sealed: a Lan holds its own Cloud and gives it itself as
// that room's transport (Cloud.RoomTransport, Cloud.MatchRoom.cs). The online Cloud has none: its match room is not
// ported (OWNER CHANGE of 5 Dec 22:40, online matches go to the match server), so there nothing goes out, as before.
// The Lan's override of resume_allowed (false: no session file) is the transport's too, so the Lan's own Cloud answers
// it as Godot's Lan does (Cloud.ResumeAllowed asks its transport; the online Cloud, with none, answers true).
using WolfArena.Core;

namespace WolfArena.Net.Protocol
{
    /// The transport of a Cloud's match room (lan.gd's overrides of Cloud).
    internal interface IRoomTransport
    {
        /// (lan.gd _room_send) The room message `d` goes out on this transport, sealed (Cloud.RoomPacket), or not at
        /// all (no room, no connection, or the pairing not taken yet).
        void RoomSend(GDict d);

        /// (lan.gd _leave_room, after super._leave_room()) The room is left: the transport's part (the connection
        /// closed, what it held dropped, the Lan offline).
        void LeftRoom();

        /// (lan.gd resume_allowed) Whether the room's sessions can be entered again after a restart: a Lan's never (it
        /// keeps no session file), so its Cloud never reads, quarantines or writes the online match's file.
        bool ResumeAllowed();
    }
}
