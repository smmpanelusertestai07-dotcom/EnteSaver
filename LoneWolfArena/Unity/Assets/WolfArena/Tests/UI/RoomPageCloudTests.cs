// room-pages lane, tests only: Assets/WolfArena/Tests/UI/RoomPageCloudTests.cs (EditMode, WolfArena.UI.Tests).
// Who is who on a CUSTOM ROOM's page, over the game's own Cloud on phones joined through a relay in memory (RoomPhones):
// the host's mark on the host's seat, the own name in yellow, each player's picture, banner and level, on the host's page
// and on the players'. (The fakes of the other rooms tests hand the page finished answers: what the real link leaves out
// does not show there.)
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Net.Protocol.Tests.Social;

namespace WolfArena.UI.Tests
{
    public sealed class RoomPageCloudTests
    {
        RoomPhones room;

        [SetUp]
        public void SetUp()
        {
            room = new RoomPhones();
            RoomPhones.Look(room.A, "howler", "aurora", 12);
            RoomPhones.Look(room.B, "visor", "hive", 7);
        }

        [TearDown]
        public void TearDown() => room.Dispose();

        /// One seat of a page: whose, with the host's mark or not, as the own row or another's, and its look.
        static void AssertSeat(RoomsScreen s, int team, int place, string name, bool host, bool me, string avatar, string banner, long level, string what)
        {
            PlayerBanner b = RoomPhones.Seat(s, team, place);
            Assert.That(b, Is.Not.Null, what + ": a player sits there");
            Assert.That(b.NameLabel.text, Is.EqualTo(name), what);
            Assert.That(b.Q("HostTag") != null, Is.EqualTo(host), what + ": the host's mark");
            Assert.That(b.NameLabel.style.color.value, Is.EqualTo(me ? UiKit.ACCENT : UiKit.TEXT), what + ": the own name in yellow, another's white");
            Assert.That(b.Look.Avatar, Is.EqualTo(avatar), what + ": the picture");
            Assert.That(b.Look.Banner, Is.EqualTo(banner), what + ": the banner");
            Assert.That(b.Look.Level, Is.EqualTo(level), what + ": the level");
        }

        [Test]
        public void TheHostsPageShowsItsMarkItsOwnNameInYellowAndEveryPicture()
        {
            room.OpenRoom(1);
            RoomsScreen s = room.Page(room.A);
            AssertSeat(s, 0, 0, "LEADA", true, true, "howler", "aurora", 12, "the host's own seat");
            AssertSeat(s, 1, 0, "JOINB", false, false, "visor", "hive", 7, "the other player's");
        }

        [Test]
        public void APlayersPageShowsTheHostsMarkAndItsOwnNameInYellow()
        {
            room.OpenRoom(1);
            RoomsScreen s = room.Page(room.B);
            AssertSeat(s, 0, 0, "LEADA", true, false, "howler", "aurora", 12, "the host's seat");
            AssertSeat(s, 1, 0, "JOINB", false, true, "visor", "hive", 7, "the own seat");
            Assert.That(s.Q<Label>("RoomCount").text, Is.EqualTo("2/2"));
        }

        /// A page that is open while the room changes: a player comes, changes their look, one leaves, one the phone blocked
        /// stays the player they are, and the marks stay where they belong.
        [Test]
        public void ThePageFollowsWhoComesLeavesAndIsBlocked()
        {
            MemRelay.Phone c = room.Third();
            RoomPhones.Look(c, "claw_mark", "scope", 3);
            room.OpenRoom(2);
            RoomsScreen host = room.Page(room.A), player = room.Page(room.B);
            Assert.That(host.Q<Label>("RoomCount").text, Is.EqualTo("2/4"));
            room.Join(c, 3);
            room.Run(0.5);
            (int t, int i) = RoomPhones.PlaceOf(host, "THIRDC");
            AssertSeat(host, t, i, "THIRDC", false, false, "claw_mark", "scope", 3, "the one who came, on the host's page");
            AssertSeat(player, t, i, "THIRDC", false, false, "claw_mark", "scope", 3, "... and on a player's");
            AssertSeat(player, 0, 0, "LEADA", true, false, "howler", "aurora", 12, "the host keeps its mark");
            RoomsScreen third = room.Page(c);
            AssertSeat(third, t, i, "THIRDC", false, true, "claw_mark", "scope", 3, "the one who came sees itself in yellow");

            // blocked: this phone hears nothing of them any more, but they sit in the room as the host's list says
            room.B.Game.Block(c.Id, "THIRDC");
            room.Run(2.0);
            AssertSeat(player, t, i, "THIRDC", false, false, "claw_mark", "scope", 3, "a blocked player's seat");
            AssertSeat(player, 1, 0, "JOINB", false, true, "visor", "hive", 7, "the own seat");

            c.C.LeaveJoin();
            room.Until(() => RoomPhones.Count(room.A.C) == 2 && RoomPhones.Count(room.B.C) == 2, "the third player's EXIT reaches both");
            Assert.That(RoomPhones.Seat(host, t, i), Is.Null, "its place is empty again");
            Assert.That(RoomPhones.Seat(player, t, i), Is.Null);
            AssertSeat(host, 0, 0, "LEADA", true, true, "howler", "aurora", 12, "the host's own seat");
            AssertSeat(player, 0, 0, "LEADA", true, false, "howler", "aurora", 12, "the host's seat on the player's page");
            Assert.That(host.Q<Label>("RoomCount").text, Is.EqualTo("2/4"));
        }

        /// The marks are the page's own check of who it is, not the order of the list: after a change of places the mark and
        /// the yellow name go with their players.
        [Test]
        public void AfterAChangeOfPlacesTheMarksGoWithTheirPlayers()
        {
            room.OpenRoom(2);
            RoomsScreen host = room.Page(room.A), player = room.Page(room.B);
            Assert.That(room.A.C.RoomTake(1, 1), Is.True, "the host takes ORANGE's second place");
            room.Run(0.5);
            Assert.That(RoomPhones.Seat(host, 0, 0), Is.Null, "the host's first place is empty");
            AssertSeat(host, 1, 1, "LEADA", true, true, "howler", "aurora", 12, "the host in its new place");
            AssertSeat(player, 1, 1, "LEADA", true, false, "howler", "aurora", 12, "... and on the player's page");
            AssertSeat(player, 1, 0, "JOINB", false, true, "visor", "hive", 7, "the player where it was");
        }

        /// The host is seated in the match first and closes its room for it: a player's page that is open keeps STARTING... and
        /// who plays until its own seat comes (the lobby then loads the match), and only a match that never comes ends it.
        [TestCase(1)]
        [TestCase(2)]
        public void APlayersPageKeepsTheRoomWhileItsOwnSeatIsStillToCome(long size)
        {
            room.OpenRoom(size);
            RoomsScreen s = room.Page(room.B);
            string count = GStr.Format("2/%d", 2 * size);
            Assert.That(room.A.C.RoomStartWith(() => ""), Is.EqualTo(""), "the host's START");
            room.Until(() => room.B.C.RoomStarting(), "the START reaches B");
            Assert.That(s.Q<Label>("RoomStatus").text + ", " + s.Q<Label>("RoomWait").text, Is.EqualTo("STARTING..., STARTING..."));
            room.A.C.CloseRoom();
            room.Until(() => !room.B.C.InRoom(), "A closed its room for the match");
            Assert.That(room.B.C.HeldRoomNotice(), Is.Not.EqualTo(""), "nothing is said while the seat may come");
            room.Run(2.0);
            Assert.That(s.Q<Label>("RoomStatus").text + ", " + s.Q<Label>("RoomWait").text, Is.EqualTo("STARTING..., STARTING..."));
            Assert.That(s.Q<Label>("RoomCount").text, Is.EqualTo(count));
            AssertSeat(s, 0, 0, "LEADA", true, false, "howler", "aurora", 12, "the host's seat");
            AssertSeat(s, 1, 0, "JOINB", false, true, "visor", "hive", 7, "the own seat");
            room.B.C.SayRoomNotice(true);                           // (no match came: the lobby says so)
            room.Follow();
            Assert.That(room.B.C.RoomNotice, Is.EqualTo("THE HOST CLOSED ROOM " + room.Code));
        }

        /// A player of an older version says no look: its seat has the game's own first picture, and the mark all the same.
        [Test]
        public void ALookThatComesLaterIsDrawnWhenItComes()
        {
            room.OpenRoom(1);
            RoomsScreen s = room.Page(room.A);
            RoomPhones.Look(room.A, "toxic", "champion", 40);        // (the host changed its picture while the page is open)
            room.Run(0.5);
            AssertSeat(s, 0, 0, "LEADA", true, true, "toxic", "champion", 40, "the host's own seat, its new picture");
            AssertSeat(s, 1, 0, "JOINB", false, false, "visor", "hive", 7, "the other player's");
        }
    }
}
