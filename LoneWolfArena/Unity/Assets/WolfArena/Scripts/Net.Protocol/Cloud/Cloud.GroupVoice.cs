// Relay lane: Assets/WolfArena/Scripts/Net.Protocol/Cloud/Cloud.GroupVoice.cs, ported from scripts/cloud.gd at the
// Godot pin 19eeff1 (Tools/ported_from/relay.txt), its group voice range (cloud.gd 5193-5399). STEP 2c ported
// _arena_listens (5376: the connection's _set_away, load_stall and _tick_room ask it); relay's voice step (STEP 3d)
// ports the rest of the range (the GROUP keys: _gvk_tick, _on_gvk, ...; and _inbox_take, _inbox_waited and _bucket
// unless the integrator gives those three to the social lane: its FIELDLIST, proposal P3).
// The C# difference: a signal's get_connections() not empty -> its event is not null (inside the class).
namespace WolfArena.Net.Protocol
{
    public sealed partial class Cloud
    {
        /// (_arena_listens) Whether the match's arena listens (the 1 vs 1's event_received, an all-human match's
        /// event_from).
        internal bool ArenaListens() => EventReceived != null || EventFrom != null;
    }
}
