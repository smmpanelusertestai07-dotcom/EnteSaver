// Social lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Social/CloudRoomsTests.cs (NUnit; dotnet and Unity).
// Cloud.Rooms.cs ("custom rooms", cloud.gd 3314-4072 at the pin 19eeff1) held to the Godot game's own tests: so far
// tests/room_rules_unit.gd's Cloud.rules_from check, since the round-4 catch-up (its RoomRules checks are the
// foundation lane's RoomRulesTests). STEP 3 adds the custom rooms' checks as it ports them. Not [Category("Golden")]:
// no value is checked against a golden (CloudRoomsGoldenTests.cs reads cloud_social.txt's).
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Net.Protocol.Tests.Social
{
    public class CloudRoomsTests
    {
        // tests/room_rules_unit.gd ec25bb8 _clean, its Cloud check (1 of its 2; the other, RoomRules.sanitize's own, is
        // the foundation lane's RoomRulesTests): an older host (1.8.0) sends only its four rules.
        [Test]
        public void Clean_RoomRulesUnit()
        {
            var older = new GDict { { "rounds", 3L }, { "ammo", true } };
            Assert.That(GV.Equal(Cloud.RulesFrom(older).Get("hp"), 200L) && GV.Int(Cloud.RulesFrom(older).Get("rounds")) == 3, Is.True,
                "room rules: Cloud.rules_from reads an older host's four rules, the others at their defaults");
        }
    }
}
