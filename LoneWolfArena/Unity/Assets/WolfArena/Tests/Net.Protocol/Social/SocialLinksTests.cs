// Social lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Social/SocialLinksTests.cs (NUnit; dotnet and Unity).
// SocialLinks (Net.Protocol/Rooms/SocialLinks.cs): the app's links of NetRooms, NetGroup, NetChat and NetMatch answer
// from the game's GameState and Cloud as Godot's globals do (Game.is_friend, is_blocked, clean_name, clean_text,
// settings; Game.cloud.peers; Cloud.is_room_code, verify_signed), and Install / Uninstall leave a link a test set.
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Net.Protocol.Tests.Relay;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.Social
{
    [Category("Golden")]
    public class SocialLinksTests
    {
        [SetUp]
        public void Fresh()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            SocialLinks.Uninstall();
            NetRooms.Frames = null;
            NetRooms.Link = null;
            NetGroup.Link = null;
            NetChat.Link = null;
            NetMatch.Link = null;
        }

        [TearDown]
        public void Forget() => Fresh();

        static GameState Game(FakeClock clock)
        {
            var log = new RecordingLog();
            var game = new GameState(new MemoryFileStore(), clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            game.LoadAll();
            return game;
        }

        [Test]
        public void Install_SetsTheLinksNotSetYet_UninstallTakesBackOnlyItsOwn()
        {
            var clock = new FakeClock { TicksUs = 1000L * 1000 * 1000 };
            var mine = new TestSocialLink();
            NetChat.Link = mine;                // (a test's own link)
            SocialLinks links = SocialLinks.Install(Game(clock), () => null);
            Assert.That(NetRooms.Link, Is.SameAs(links));
            Assert.That(NetGroup.Link, Is.SameAs(links));
            Assert.That(NetMatch.Link, Is.SameAs(links));
            Assert.That(NetChat.Link, Is.SameAs(mine), "a link that is set stays");
            var later = new TestSocialLink();
            NetGroup.Link = later;
            SocialLinks.Uninstall();
            Assert.That(NetRooms.Link, Is.Null);
            Assert.That(NetMatch.Link, Is.Null);
            Assert.That(NetGroup.Link, Is.SameAs(later), "a link set since stays");
            Assert.That(NetChat.Link, Is.SameAs(mine));
            SocialLinks.Uninstall();            // (twice: nothing more)
            Assert.That(NetGroup.Link, Is.SameAs(later));
        }

        /// The app's frame count goes to NetRooms (its process runs once a frame of it: Godot's
        /// Engine.get_process_frames()) where none is set; Uninstall takes back only its own.
        [Test]
        public void Install_GivesNetRoomsTheFrameCount_UninstallTakesItBack()
        {
            var clock = new FakeClock { TicksUs = 1000L * 1000 * 1000 };
            System.Func<long> frames = () => 7;
            SocialLinks.Install(Game(clock), () => null, frames);
            Assert.That(NetRooms.Frames, Is.SameAs(frames));
            SocialLinks.Uninstall();
            Assert.That(NetRooms.Frames, Is.Null, "taken back with the links");
            System.Func<long> mine = () => 3;
            NetRooms.Frames = mine;             // (a test's own)
            SocialLinks.Install(Game(clock), () => null, frames);
            Assert.That(NetRooms.Frames, Is.SameAs(mine), "a frame count that is set stays");
            SocialLinks.Uninstall();
            Assert.That(NetRooms.Frames, Is.SameAs(mine), "and is not taken back");
            SocialLinks.Install(Game(clock), () => null);
            Assert.That(NetRooms.Frames, Is.SameAs(mine), "none given: nothing changes");
        }

        [Test]
        public void TheLinksAnswerFromTheGameAndItsCloud()
        {
            var clock = new FakeClock { TicksUs = 1000L * 1000 * 1000 };
            GameState game = Game(clock);
            Cloud cloud = null;
            var links = new SocialLinks(game, () => cloud);
            const string friend = "0123456789abcdef0123456789abcdef";
            const string pest = "fedcba9876543210fedcba9876543210";
            game.AddFriend(friend, "PAL");
            game.Block(pest, "PEST");
            Assert.That(links.IsFriend(friend), Is.True);
            Assert.That(links.IsFriend(pest), Is.False);
            Assert.That(links.IsBlocked(pest), Is.True);
            Assert.That(links.IsBlocked(friend), Is.False);
            Assert.That(links.IsPeer(friend), Is.False, "no Cloud yet: nobody is seen");
            cloud = new Cloud(new FakeNetFactory(), clock, new MemoryFileStore(), game, new FakeServerLink(), new RecordingLog());
            cloud.Peers[friend] = new GDict { { "name", "PAL" } };
            Assert.That(links.IsPeer(friend), Is.True, "Game.cloud.peers");
            Assert.That(links.IsPeer(pest), Is.False);
            Assert.That(links.IsPeer(null), Is.False);
            Assert.That(links.CleanName("  josé müller the third  "), Is.EqualTo(game.CleanName("  josé müller the third  ")));
            Assert.That(links.CleanText("ab#c d", 3), Is.EqualTo(game.CleanText("ab#c d", 3)));
            Assert.That(links.IsRoomCode("123456"), Is.True);
            Assert.That(links.IsRoomCode("12345"), Is.False);
            Assert.That(links.VerifySigned("", "text", ""), Is.False);
            Assert.That(links.Settings, Is.SameAs(game.Settings));
            Assert.That(links.Autotest, Is.EqualTo(""));
        }
    }
}
