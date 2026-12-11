// Social lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Social/CloudGroupsGoldenTests.cs (NUnit; dotnet and Unity).
// Cloud.Groups.cs and Cloud.GroupCode.cs (cloud.gd's GROUPS and GROUP CODE sections; on main as at the pin 19eeff1 for
// these functions) held to Godot's own answers (make_social.gd, Godot 4.7.2, cloud_social.txt): a group invite's signed
// text and which invites sign it (group_invite_text 6, group_invite_signs 12), the group room's signed message text
// (group_msg_text 4), a room seat's look from the profile and off the wire (my_look 5, look_from 14) and the GROUP CODE's
// bucket topic, test and display (code_topic, is_group_code, code_display: 11 each).
// [Category("Golden")]: plain .NET and files under Goldens/ only.
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Net.Protocol.Tests.Relay;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.Social
{
    [Category("Golden")]
    public class CloudGroupsGoldenTests
    {
        const string FILE = "cloud_social.txt";

        [SetUp]
        public void Fresh()
        {
            Services.Reset();
            CarryOver.ResetForTests();
        }

        [TearDown]
        public void Forget()
        {
            Services.Reset();
            CarryOver.ResetForTests();
        }

        /// A Cloud on a new install's GameState (Godot's _fresh_game: the default profile and settings).
        static Cloud NewCloud(out GameState game)
        {
            var clock = new FakeClock { TicksUs = 1000L * 1000 * 1000 };
            var log = new RecordingLog();
            var files = new MemoryFileStore();
            game = new GameState(files, clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            game.LoadAll();
            return new Cloud(new FakeNetFactory(), clock, files, game, new FakeServerLink(), log);
        }

        [Test]
        public void AGroupInvitesSignedTextIsGodots()
        {
            Assert.That(SocialGolden.Check(FILE, "group_invite_text", c => Cloud.GroupInviteText(
                (string)c.Args[0], (string)c.Args[1], (string)c.Args[2], (bool)c.Args[3])), Is.EqualTo(6));
        }

        [Test]
        public void WhichInvitesSignTheirTextIsGodots()
        {
            Assert.That(SocialGolden.Check(FILE, "group_invite_signs", c => Cloud.GroupInviteSigns((GDict)SocialGolden.ToGodot(c.Args[0]))),
                Is.EqualTo(12));
        }

        [Test]
        public void TheGroupRoomsSignedMessageTextIsGodots()
        {
            Assert.That(SocialGolden.Check(FILE, "group_msg_text", c => Cloud.GroupMsgText((string)c.Args[0], (string)c.Args[1],
                (long)c.Args[2], (GDict)SocialGolden.ToGodot(c.Args[3]))), Is.EqualTo(4));
        }

        /// my_look: args [avatar, banner, xp] put in a new install's profile (make_social.gd: G.profile.avatar = ...).
        [Test]
        public void ARoomSeatsLookFromTheProfileIsGodots()
        {
            Assert.That(SocialGolden.Check(FILE, "my_look", c =>
            {
                Cloud cloud = NewCloud(out GameState game);
                game.Profile["avatar"] = c.Args[0];
                game.Profile["banner"] = c.Args[1];
                game.Profile["xp"] = c.Args[2];
                return cloud.MyLook();
            }), Is.EqualTo(5));
        }

        [Test]
        public void ALookOffTheWireIsGodots()
        {
            Cloud cloud = NewCloud(out GameState _);
            Assert.That(SocialGolden.Check(FILE, "look_from", c => cloud.LookFrom(SocialGolden.ToGodot(c.Args[0]))), Is.EqualTo(14));
        }

        [Test]
        public void TheGroupCodesTopicTestAndDisplayAreGodots()
        {
            Assert.That(SocialGolden.Check(FILE, "code_topic", c => Cloud.CodeTopic((string)c.Args[0])), Is.EqualTo(11));
            Assert.That(SocialGolden.Check(FILE, "is_group_code", c => Cloud.IsGroupCode((string)c.Args[0])), Is.EqualTo(11));
            Assert.That(SocialGolden.Check(FILE, "code_display", c => Cloud.CodeDisplay((string)c.Args[0])), Is.EqualTo(11));
        }
    }
}
