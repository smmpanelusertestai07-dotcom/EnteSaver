// The lan lane, STEP 2: Assets/WolfArena/Scripts/Net.Protocol/Cloud/IRoomTransport.cs. What a Cloud's match room goes
// over when it is not the relay. In Godot a Lan extends Cloud and overrides two of its functions: _room_send (the
// room's messages go on the TCP connection to the other phone, never to the relay) and _leave_room (Cloud's, then the
// connection closes and the Lan is offline). Unity's Cloud is sealed: a Lan holds its own Cloud and gives it itself as
// that room's transport (Cloud.RoomTransport, Cloud.MatchRoom.cs). The online Cloud has none: its match room is not
// ported (OWNER CHANGE of 5 Dec 22:40, online matches go to the match server), so there nothing goes out, as before.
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
    }
}
