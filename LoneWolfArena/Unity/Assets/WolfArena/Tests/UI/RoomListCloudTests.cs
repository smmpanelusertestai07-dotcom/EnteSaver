// room-pages lane, tests only: Assets/WolfArena/Tests/UI/RoomListCloudTests.cs (EditMode, WolfArena.UI.Tests).
// The CUSTOM ROOM list over the REAL link: phones on the relay in memory (RoomPhones), each with its own Cloud. The one list
// of rooms (NetRooms) hears the cards the hosts say, as in the game: a room another phone opened is on the list, its row
// stays while its players come, a tap on it joins it, and it goes when the host closes the room.
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Net.Protocol;
using WolfArena.Net.Protocol.Tests.Social;

namespace WolfArena.UI.Tests
{
    public sealed class RoomListCloudTests
    {
        RoomPhones room;
        PhoneLobby b;

        [SetUp]
        public void SetUp()
        {
            room = new RoomPhones();
            b = room.LobbyOf(room.B);
            room.Window(b.Dialogs.Root);
            b.Open("rooms");
            room.B.C.StartRooms("lobby");           // (the lobby listens to the cards while the list is open: SocialRooms.Follow)
            Cards(0.3);
        }

        [TearDown]
        public void TearDown()
        {
            NetRooms.Hub().Stop(room.A.C);
            NetRooms.Hub().Reset();
            room.Dispose();
        }

        /// Frames in which the host's phone (A) says its room's card as its lobby does; then the pages follow.
        void Cards(double seconds)
        {
            for (double t = 0; t < seconds; t += 0.05)
            {
                NetRooms.Hub().Process(0.05, room.A.C, room.Relay.Clock.TicksMs);
                room.Relay.Frame(0.05);
            }
            room.Follow();
        }

        VisualElement Row(string code) => b.Find<VisualElement>("PublicRoom_" + code);

        static List<string> Words(VisualElement row)
        {
            var art = row.Q<Canvas2D>("RowArt");
            art.Size = art.contentRect.size;                // (what a repaint does first)
            art.Rebuild();
            var list = new List<string>();
            foreach (var t in art.Geometry.Texts)
                list.Add(t.Text);
            return list;
        }

        [Test]
        public void ARoomOfAnotherPhoneIsOnTheListUntilItsHostClosesIt()
        {
            Assert.That(b.Rooms.ShownRows, Is.Empty);
            string code = room.A.C.OpenRoom("", new GDict(), "", 2, true);
            Cards(2.0);
            Assert.That(b.Rooms.ShownRows, Is.EqualTo(new[] { code }));
            VisualElement row = Row(code);
            Assert.That(Words(row), Has.Some.Contains(code));
            Assert.That(Words(row), Has.Some.Contains("LEADA"));
            Assert.That(Words(row), Does.Contain("1 / 4"));

            MemRelay.Phone c = room.Third();
            c.C.JoinRoom(code, "");
            room.Until(() => c.C.InRoom() && RoomPhones.Count(room.A.C) == 2, "C in the room");
            Cards(2.0);
            Assert.That(Row(code), Is.SameAs(row), "a player came: the same row");
            Assert.That(Words(row), Does.Contain("2 / 4"));

            room.A.C.CloseRoom();
            Cards(2.0);
            Assert.That(b.Rooms.ShownRows, Is.Empty);
            Assert.That(Row(code), Is.Null);
            Assert.That(b.Find<VisualElement>("RoomsEmpty"), Is.Not.Null);
        }

        string Empty()
        {
            var l = b.Find<Label>("EmptyText");
            Assert.That(l, Is.Not.Null, "the list is empty and says why");
            return l.text;
        }

        /// The relay was away and is back: its rooms come anew, from nothing, so the empty list says that it looks for them again, and only
        /// then that there are none (it said at once that there were none).
        [Test]
        public void OnceTheRelayIsBackTheRoomsAreLookedForAgain()
        {
            Cards(2.5);
            Assert.That(Empty(), Is.EqualTo("NO OPEN ROOMS RIGHT NOW"));
            room.Relay.Cut(room.B);
            Cards(0.2);
            Assert.That(room.B.C.Status, Is.Not.EqualTo("online"));
            Assert.That(Empty(), Is.EqualTo(room.B.C.OfflineLine()));
            for (int i = 0; i < 1200 && room.B.C.Status != "online"; i++)
            {
                if (room.B.Ws.State == WsState.Connecting)
                    room.B.Ws.State = WsState.Open;
                room.Relay.Frame(0.05);
            }
            Assert.That(room.B.C.Status, Is.EqualTo("online"), "the relay is back");
            room.Follow();
            Assert.That(Empty(), Is.EqualTo("LOOKING FOR ROOMS..."));
            Cards(2.5);
            Assert.That(Empty(), Is.EqualTo("NO OPEN ROOMS RIGHT NOW"));
        }

        [Test]
        public void ATapOnItsRowJoinsIt()
        {
            string code = room.A.C.OpenRoom("", new GDict(), "", 2, true);
            Cards(2.0);
            b.Tap("PublicJoin_" + code);
            room.Until(() => room.B.C.JoinState == "in" && room.B.C.InRoom() && RoomPhones.Count(room.B.C) == 2, "B in the room");
            Assert.That(b.Find<VisualElement>("RoomPlayers"), Is.Not.Null, "the room's page");
            Assert.That(RoomPhones.PlaceOf(b.Rooms, "LEADA"), Is.EqualTo((0, 0)));
            Assert.That(RoomPhones.PlaceOf(b.Rooms, "JOINB"), Is.EqualTo((1, 0)));
        }
    }
}
