// Tests only: Assets/WolfArena/Tests/UI/RoomAbsentTests.cs (EditMode, WolfArena.UI.Tests).
// KICK in a PAID room as its host sees it (RoomsScreen.Absent.cs; Tools/ported_from/gap_money.txt KICK IN A PAID ROOM): the bar
// under the seats that names who paid and is not in the room, each of them put out from there, and the KICK of a seat, which goes to
// the game's server too. Over the game's own Cloud on phones joined through a relay in memory (RoomPhones); the game's server is
// the screens' fake. Nothing here talks to a network.
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Net.Protocol.Tests.Social;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    public sealed class RoomAbsentTests
    {
        const string LATE = "abababababababababababababababab", LATER = "cdcdcdcdcdcdcdcdcdcdcdcdcdcdcdcd";
        RoomPhones room;

        [SetUp]
        public void SetUp() => room = new RoomPhones();

        [TearDown]
        public void TearDown() => room.Dispose();

        static GDict Paid(string id, string name) => new GDict { ["id"] = id, ["name"] = name };

        /// A hosts a paid room of `size` with B in it; `paid` have paid for it (its host's own entry is never said).
        PhoneLobby Host(long size, params GDict[] paid)
        {
            room.OpenRoom(size);
            room.Server.RoomPaidNow = new GDict { ["tid"] = "t1", ["role"] = "host", ["fee"] = 20L, ["size"] = size, ["code"] = room.Code };
            room.Server.RollNow = new List<GDict>(paid);
            return room.LobbyOf(room.A);
        }

        static string Bar(PhoneLobby l)
        {
            var b = l.Find<UiButton>("RoomAbsent");
            Assert.That(b, Is.Not.Null, "the host's page has the bar");
            return b.style.display.value == DisplayStyle.None ? "" : l.Find<Label>("RoomAbsentText").text;
        }

        void Wait(double seconds)
        {
            for (double t = 0; t < seconds; t += RoomsHost.REFRESH_S)
                room.Run(RoomsHost.REFRESH_S);
        }

        [Test]
        public void WhoPaidAndIsNotInTheRoomIsNamedAndPutOut()
        {
            PhoneLobby l = Host(2, Paid(room.B.Id, "JOINB"), Paid(LATE, "LATE"));
            Assert.That(Bar(l), Is.EqualTo(""), "one who just paid is on the way in");
            Wait(RoomTexts.ABSENT_AFTER_MS / 1000.0 + 1.0);
            Assert.That(Bar(l), Is.EqualTo("PAID, NOT IN THE ROOM YET: LATE"), "B sits in the room");
            l.Tap("RoomAbsent");
            Assert.That(l.Title, Is.EqualTo("KICK PLAYER?"));
            Assert.That(l.Find<Label>("ConfirmText").text, Is.EqualTo("Put LATE out of the room? They cannot come back into it. Their entry fee goes back to them."));
            Assert.That(room.Server.Calls, Has.None.StartsWith("kick_paid"), "asked first");
            l.Tap("ConfirmOk");
            Assert.That(room.Server.Calls, Has.Member("kick_paid:" + LATE));
            Assert.That(Bar(l), Is.EqualTo(""));
            Wait(20.0);
            Assert.That(Bar(l), Is.EqualTo(""), "not named again, whatever the server's list says meanwhile");
        }

        [Test]
        public void SeveralOfThemAreAListEachWithItsKick()
        {
            PhoneLobby l = Host(2, Paid(LATE, "LATE"), Paid(room.B.Id, "JOINB"), Paid(LATER, "LATER"));
            Wait(RoomTexts.ABSENT_AFTER_MS / 1000.0 + 1.0);
            Assert.That(Bar(l), Is.EqualTo("PAID, NOT IN THE ROOM YET: LATE, LATER"));
            l.Tap("RoomAbsent");
            Assert.That(l.Title, Is.EqualTo(RoomTexts.ABSENT_TITLE));
            Assert.That(l.Find<Label>("AbsentName_0").text + "," + l.Find<Label>("AbsentName_1").text, Is.EqualTo("LATE,LATER"));
            l.Tap("AbsentKick_1");
            l.Tap("ConfirmOk");
            Assert.That(room.Server.Calls.FindAll(c => c.StartsWith("kick_paid", System.StringComparison.Ordinal)), Is.EqualTo(new[] { "kick_paid:" + LATER }));
            Assert.That(Bar(l), Is.EqualTo("PAID, NOT IN THE ROOM YET: LATE"), "the other one still is");
        }

        [Test]
        public void OnePutOutBeforeTheyCameIsNotLetIn()
        {
            MemRelay.Phone c = room.Third();
            PhoneLobby l = Host(2, Paid(room.B.Id, "JOINB"), Paid(c.Id, "THIRDC"));
            Wait(RoomTexts.ABSENT_AFTER_MS / 1000.0 + 1.0);
            l.Tap("RoomAbsent");
            l.Tap("ConfirmOk");
            c.C.JoinRoom(room.Code, RoomPhones.PIN);
            Wait(12.0);
            Assert.That(c.C.InRoom(), Is.False, "KICKed: the room does not open for them");
            Assert.That(RoomPhones.Count(room.A.C), Is.EqualTo(2));
        }

        [Test]
        public void ASeatsKickGoesToTheGamesServerToo()
        {
            PhoneLobby l = Host(1, Paid(room.B.Id, "JOINB"));
            l.Rooms.SeatTapped(room.B.Id);
            l.Tap("SeatKick");
            Assert.That(l.Find<Label>("ConfirmText").text, Does.EndWith("Their entry fee goes back to them."));
            l.Tap("ConfirmOk");
            Assert.That(room.Server.Calls, Has.Member("kick_paid:" + room.B.Id));
            room.Until(() => !room.B.C.InRoom(), "B is out of the room");
            Assert.That(room.B.C.RoomNotice, Is.EqualTo("THE HOST REMOVED YOU FROM ROOM " + room.Code));
            Wait(10.0);
            Assert.That(Bar(l), Is.EqualTo(""), "put out: not one who is still to come");
        }

        [Test]
        public void AFreeRoomAndAPlayersPageAskNothing()
        {
            room.OpenRoom(1);
            PhoneLobby host = room.LobbyOf(room.A), player = room.LobbyOf(room.B);
            Wait(10.0);
            Assert.That(room.Server.RollAsks, Is.EqualTo(0));
            Assert.That(Bar(host), Is.EqualTo(""));
            Assert.That(player.Find<UiButton>("RoomAbsent"), Is.Null);
            host.Rooms.SeatTapped(room.B.Id);
            host.Tap("SeatKick");
            Assert.That(host.Find<Label>("ConfirmText").text, Is.EqualTo("Put JOINB out of the room? They cannot come back into it."), "Godot's question");
            host.Tap("ConfirmOk");
            Assert.That(room.Server.Calls, Has.None.StartsWith("kick_paid"));
        }

        [Test]
        public void TheServerIsAskedEveryFewSecondsWhileThePageShows_AndNoMoreOnceTheRoomStarted()
        {
            PhoneLobby l = Host(1);
            Wait(1.0);
            Assert.That(room.Server.RollAsks, Is.EqualTo(1), "as the page opens");
            Wait(RoomTexts.POLL_S * 3.0);
            Assert.That(room.Server.RollAsks, Is.InRange(3, 4));
            room.Server.RollNow = null;                     // (no answer: what it said last stays)
            Wait(RoomTexts.POLL_S);
            room.Server.RoomPaidNow = new GDict();          // (its START went)
            Wait(1.0);
            int asks = room.Server.RollAsks;
            Wait(RoomTexts.POLL_S * 2.0);
            Assert.That(room.Server.RollAsks, Is.EqualTo(asks));
            Assert.That(Bar(l), Is.EqualTo(""));
        }
    }
}
