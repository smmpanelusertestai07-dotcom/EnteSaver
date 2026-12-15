// Social lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Social/CloudRoomsGoldenTests.cs (NUnit; dotnet and Unity).
// Cloud.Rooms.cs ("custom rooms", cloud.gd 3331-4138 on main) held to Godot's own answers (make_social.gd at the pin
// 19eeff1, Godot 4.7.2: these functions are main's but for room_answer_text's "wv", which main added after the pin with
// -1 for none, as these cases have it): cloud_social.txt's rules_from 7 (a room's rules from untrusted data: nothing, an
// empty dictionary, an array, a text, an older host's four rules, every rule off its choices or of another type, an
// unknown key), room_answer_text 4 (what a host signs in its answer to a join ask), answer_counter 13 (the host's
// counter "hn" off the wire) and room_ctl_text 3 (what a host signs of its roster, KICK, CLOSE and START). What main
// added (the "wv" of the answers, same_numbers, answer_other_numbers) and the asks and answers as they go on the wire
// are CloudRoomsMainGoldenTests' (rooms_main.txt, made at main by make_rooms.gd).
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

        /// room_answer_text: args [kind, code, to, an, full, sec, hn].
        [Test]
        public void WhatAHostSignsInItsAnswerIsGodots()
        {
            Assert.That(SocialGolden.Check(FILE, "room_answer_text", c => Cloud.RoomAnswerText((string)c.Args[0], (string)c.Args[1],
                (string)c.Args[2], (string)c.Args[3], (bool)c.Args[4], (string)c.Args[5], (long)c.Args[6])), Is.EqualTo(4));
        }

        [Test]
        public void TheHostsCounterOffTheWireIsGodots()
        {
            Assert.That(SocialGolden.Check(FILE, "answer_counter", c => Cloud.AnswerCounter(SocialGolden.ToGodot(c.Args[0]))), Is.EqualTo(13));
        }

        [Test]
        public void WhatAHostSignsOfItsRoomsControlsIsGodots()
        {
            Assert.That(SocialGolden.Check(FILE, "room_ctl_text", c => Cloud.RoomCtlText((string)c.Args[0], (long)c.Args[1], (string)c.Args[2])),
                Is.EqualTo(3));
        }
    }
}
