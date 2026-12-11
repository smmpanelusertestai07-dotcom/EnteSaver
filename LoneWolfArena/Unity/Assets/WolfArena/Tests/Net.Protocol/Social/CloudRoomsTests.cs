// Social lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Social/CloudRoomsTests.cs (NUnit; dotnet and Unity).
// Cloud.Rooms.cs ("custom rooms", cloud.gd 3314-4072 at the pin 19eeff1) held to the Godot game's own tests: so far
// tests/room_rules_unit.gd's Cloud.rules_from check, since the round-4 catch-up (its RoomRules checks are the
// foundation lane's RoomRulesTests). STEP 3 adds the custom rooms' checks as it ports them. Not [Category("Golden")]:
// no value is checked against a golden (CloudRoomsGoldenTests.cs reads cloud_social.txt's).
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Net.Protocol.Tests.Relay;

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

        // cloud.gd joining_code / room_started_code / join_card (the rooms lane's: the room screens' hook).
        [Test]
        public void JoiningCode_RoomStartedCode_JoinCard()
        {
            var clock = new FakeClock { TicksUs = 1000L * 1000 * 1000 };
            var p = new LobbyPhone(clock, 1);
            Assert.That(p.C.JoiningCode(), Is.EqualTo(""), "no join: no code");
            Assert.That(p.C.RoomStartedCode(), Is.EqualTo(""));
            Assert.That(p.C.JoinCard().IsEmpty(), Is.True, "no host: no card");
            p.C.Join["code"] = "123456";
            p.C.Join["host"] = "hostid";
            p.C.Join["pk"] = "PEM";
            Assert.That(p.C.JoiningCode(), Is.EqualTo("123456"));
            Assert.That(p.C.RoomStartedCode(), Is.EqualTo(""), "a join the START did not come for");
            GDict card = p.C.JoinCard();
            Assert.That(GV.Str(card.Get("id", "")) == "hostid" && GV.Str(card.Get("pk", "")) == "PEM" && GV.Str(card.Get("code", "")) == "123456"
                && GV.Int(card.Get("sv", 0L)) == NetRooms.SIGNS, Is.True, "the card the join was made at");
            p.C.Join["started"] = true;
            Assert.That(p.C.RoomStartedCode(), Is.EqualTo("123456"), "the join that START came for");
            p.C.Join = new GDict();
            p.C.LeftRoom = new GDict { ["j"] = new GDict { ["code"] = "654321", ["started"] = true }, ["ms"] = clock.TicksMs };
            Assert.That(p.C.RoomStartedCode(), Is.EqualTo("654321"), "the room its host closed for that match a moment ago");
            clock.TicksUs += 9000L * 1000;
            Assert.That(p.C.RoomStartedCode(), Is.EqualTo("654321"), "still inside room_keep's window");
            clock.TicksUs += 2000L * 1000;
            Assert.That(p.C.RoomStartedCode(), Is.EqualTo(""), "past it");
        }
    }
}
