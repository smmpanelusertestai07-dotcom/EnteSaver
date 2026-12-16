// Social lane: Assets/WolfArena/Scripts/Net.Protocol/Cloud/Cloud.Rooms.cs, ported from scripts/cloud.gd at the Godot
// pin 19eeff1 (Tools/ported_from/social.txt): "custom rooms" (cloud.gd 3314-4072). So far only rules_from, since the
// round-4 catch-up (the foundation lane's RoomRules is in): a room's rules read from untrusted data. STEP 3 ports the
// rest of the section here (a room made, listed and closed, the join, its asks, answers and controls), and as it ports
// each one deletes its stub at the end of Cloud.Lobby.cs (_room_host_says, _on_room_answer) and Cloud.QuickMatch.cs
// (close_room, leave_join). Their consts and fields (RoomCode, RoomPin, RoomPublic, RoomRules, JoinedRules, JoinState,
// Join ...) are Cloud.cs's. Held to Godot's answers by Tests/Net.Protocol/Social/CloudRoomsGoldenTests.cs and to the
// Godot tests by CloudRoomsTests.cs.
// The C# differences:
// - RoomRules.sanitize is the foundation lane's Core.Rules RoomRules.Sanitize, named with its namespace: inside Cloud,
//   RoomRules is Cloud's own room_rules (Cloud.cs). Its gun ids are weapons.gd's at the pin (SaveTables.PICKABLE:
//   CATCH-UP guns, the foundation lane's).
using WolfArena.Core;

namespace WolfArena.Net.Protocol
{
    public sealed partial class Cloud
    {
        // ---------------------------------------------------------------- custom rooms

        /// cloud.gd rules_from: a room's rules from untrusted data: known keys only, values in range (RoomRules.sanitize:
        /// today's four keys as before, and this build's other rules). _on_inbox reads with it the rules the host of the
        /// room this phone joined starts the match with (an older host sends only its four); in Godot create_room and
        /// the session restore call it too (STEP 3; the restore is the relay lane's).
        public static GDict RulesFrom(object v) => Core.Rules.RoomRules.Sanitize(v);
    }
}
