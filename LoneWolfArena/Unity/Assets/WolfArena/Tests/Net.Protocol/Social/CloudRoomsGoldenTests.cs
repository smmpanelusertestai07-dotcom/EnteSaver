// Social lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Social/CloudRoomsGoldenTests.cs (NUnit; dotnet and Unity).
// Cloud.Rooms.cs ("custom rooms", cloud.gd 3314-4072 at the pin 19eeff1) held to Godot's own answers (make_social.gd,
// Godot 4.7.2): cloud_social.txt's rules_from 7 (a room's rules from untrusted data: nothing, an empty dictionary, an
// array, a text, an older host's four rules, every rule off its choices or of another type, an unknown key), since the
// round-4 catch-up. STEP 3 adds the custom rooms' signed texts (room_answer_text, answer_counter, room_ctl_text: they
// wait in CloudLobbyGoldenTests.WAITING) as it ports them.
// [Category("Golden")]: plain .NET and files under Goldens/ only.
using NUnit.Framework;

namespace WolfArena.Net.Protocol.Tests.Social
{
    [Category("Golden")]
    public class CloudRoomsGoldenTests
    {
        const string FILE = "cloud_social.txt";

        /// rules_from: a room's rules from untrusted data, each value one of its choices or the default, in DEFAULTS'
        /// order (RoomRules.sanitize: the foundation lane's Core.Rules RoomRules.Sanitize). A gun id is weapons.gd's
        /// at the pin (SaveTables.PICKABLE: CATCH-UP guns).
        [Test]
        public void ARoomsRulesFromUntrustedDataAreWhatGodotKeeps()
        {
            Assert.That(SocialGolden.Check(FILE, "rules_from", c => SocialGolden.FromGodot(Cloud.RulesFrom(SocialGolden.ToGodot(c.Args[0])))),
                Is.EqualTo(7));
        }
    }
}
