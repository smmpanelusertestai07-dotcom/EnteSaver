// Tests only: Assets/WolfArena/Tests/UI/Search/PaidSeatTests.cs (EditMode, WolfArena.UI.Tests).
// The START of a PAID CUSTOM room and the seats of its match (UI's RoomTickets.cs, Server's ServerApi.Seat.cs;
// Tools/ported_from/gap_money.txt THE SEAT OF A STARTED PAID MATCH) on whole phones in memory (PaidPhones): its fees are in the
// match once it has started, so every player of the START comes to its seat whatever its net or the room did meanwhile.
using System;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    public class PaidSeatTests
    {
        PaidPhones r;

        [SetUp]
        public void SetUp() => r = new PaidPhones();

        [TearDown]
        public void TearDown() => r.Dispose();

        static bool Loaded(PaidPhones.Phone p) => p.Lobby.Loads.Count == 1 && p.Lobby.Loads[0];

        void InThePaidMatch(PaidPhones.Phone p)
        {
            Assert.That(p.Lobby.Loads, Is.EqualTo(new[] { true }), p.P.Name + " loads one match, online");
            Assert.That(p.Api.PaidMatchNow() && p.Api.ResultDue(), Is.True, p.P.Name + "'s match is its challenge's: its beats, its prize banner, its result");
            Assert.That(p.Api.PaidResult, Is.InstanceOf<RefereeResult>());
            Assert.That(GV.Str(p.Api.Paid["tid"]), Is.EqualTo(PaidDesk.TID));
            Assert.That(GV.Int(p.Api.Paid["fee"]), Is.EqualTo(PaidDesk.FEE));
        }

        [TestCase(1)]
        [TestCase(2)]
        public void AStartSeatsBothPhones(long size)
        {
            r.Room(size);
            Assert.That(r.Start(), Is.EqualTo(""));
            r.Until(() => Loaded(r.A) && Loaded(r.B), "both load the paid match");
            InThePaidMatch(r.A);
            InThePaidMatch(r.B);
            Assert.That(r.Desk.Said, Does.Not.Contain("A unseat").And.Not.Contain("B unseat").And.Not.Contain("B leave"));
            Assert.That(PaidPhones.Notice(r.A) + PaidPhones.Notice(r.B), Is.EqualTo(""));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ThePlayersNetIsAwayFor25SecondsAsTheRoomStarts_ItGetsItsSeat(bool heardTheStart)
        {
            r.Room(1, new GDict { ["rounds"] = 7L });
            if (!heardTheStart)
                r.Net(r.B, false);
            Assert.That(r.Start(), Is.EqualTo(""));
            if (heardTheStart)
            {
                r.Until(() => r.B.C.RoomStartedCode() != "", "the START reaches B");
                r.Net(r.B, false);
            }
            r.Run(25.0);
            Assert.That(r.B.Lobby.Loads, Is.Empty);
            r.Net(r.B, true);
            r.Until(() => Loaded(r.B) && Loaded(r.A), "B is back: both load the match", 15.0);
            InThePaidMatch(r.B);
            Assert.That(GV.Int(r.B.P.Game.RoomRules.Get("rounds", 0L)), Is.EqualTo(7), "by the room's rules");
            Assert.That(r.B.On.St, Is.EqualTo("in"), "its fee is in the match it plays");
        }

        [Test]
        public void ASeatTwelveSecondsAfterTheHostsIsStillThePaidMatch()
        {
            // The host is seated first and closes its room for the match; the player's seat comes when nothing on its phone knows
            // the room any more.
            r.Room(1, new GDict { ["rounds"] = 3L });
            Assert.That(r.Start(), Is.EqualTo(""));
            r.Until(() => r.B.C.RoomStartedCode() != "", "the START reaches B");
            r.B.Line.AnswersLost = true;            // (its asks are heard, their answers never arrive)
            r.Until(() => Loaded(r.A), "the host's match");
            r.Run(12.0);
            Assert.That(r.B.C.RoomStartedCode() + r.B.C.JoinState, Is.EqualTo(""), "B's phone knows of no room");
            Assert.That(r.B.Lobby.Loads, Is.Empty);
            r.B.Line.AnswersLost = false;
            r.Until(() => Loaded(r.B), "B's own seat", 12.0);
            InThePaidMatch(r.B);
            Assert.That(GV.Int(r.B.P.Game.RoomRules.Get("rounds", 0L)), Is.EqualTo(3));
            Assert.That(r.Desk.Said, Does.Not.Contain("B leave"), "no way out was tried while the seat was due");
        }

        [TestCase("full")]
        [TestCase("match_off")]
        public void APassingErrorIsAskedAgainAFewSecondsLater(string err)
        {
            r.Room(1);
            r.Desk.TicketErr = err;
            Assert.That(r.Start(), Is.EqualTo(""));
            r.Run(35.0);
            int asks = r.Desk.Times("B ticket");
            Assert.That(asks, Is.InRange(8, 14), "again and again, 4 s apart at the most");
            Assert.That(PaidPhones.Notice(r.A) + PaidPhones.Notice(r.B), Is.EqualTo(""), "nobody is told that it failed while the seat is due");
            r.Desk.TicketErr = "";
            double s = r.Until(() => Loaded(r.A) && Loaded(r.B), "both are seated", 10.0);
            Assert.That(s, Is.LessThan(7.0));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ALobbyShownAnewAsksForTheSeatAgain(bool theHost)
        {
            r.Room(1);
            r.Desk.TicketErr = "full";              // (no seat yet)
            Assert.That(r.Start(), Is.EqualTo(""));
            PaidPhones.Phone p = theHost ? r.A : r.B;
            r.Until(() => p.Online.RoomBusy(), "it asks for its seat");
            r.AwayFromTheLobby(p, 3.0);
            r.Desk.TicketErr = "";
            Assert.That(r.Desk.Said, Does.Not.Contain(p.P.Name + " unseat"), "its place is not given back: its fee is in the match");
            r.Until(() => Loaded(r.A) && Loaded(r.B), "the next lobby asks for it", 12.0);
            InThePaidMatch(r.A);
            InThePaidMatch(r.B);
        }

        [Test]
        public void AStartedRoomNobodyCouldPlayIsLetGo_AndStartAgainSaysWhy()
        {
            r.Room(1);
            r.B.P.Stopped = true;                   // (B's app is closed as the room starts)
            Assert.That(r.Start(), Is.EqualTo(""));
            r.Run(55.0);
            Assert.That(PaidPhones.Notice(r.A), Is.EqualTo(""), "the host waits for its player");
            r.Until(() => PaidPhones.Notice(r.A) != "", "then it reads that there is no match", 25.0);
            Assert.That(PaidPhones.Notice(r.A), Does.StartWith("CANNOT START: ").And.EndWith("\nIF NOBODY PLAYED IT, EVERY ENTRY FEE COMES BACK BY ITSELF."));
            Assert.That(r.Desk.State, Is.EqualTo("refunded"), "the server gave every fee back");
            Assert.That(r.A.Api.SeatLeft(), Is.EqualTo(0.0));
            r.A.Lobby.Dialogs.CloseModal();
            if (r.A.C.RoomCode != "")
                Assert.That(r.Start(), Is.EqualTo("state"), "START again asks the server first: that match is over");
            PaidPhones.Use(r.A);
            r.A.C.CloseRoom();
            r.Run(1.0);
            Assert.That(r.A.Api.Paid.IsEmpty(), Is.True, "out of it: no invite waits for it any more");
        }

        [Test]
        public void APlayerWhoCameInDuringTheStartReadsThatItsFeeIsBack()
        {
            // C paid and came in while the host's START was on its way: the server took the players of the tap and gave C's fee back,
            // and the room's START reaches C's phone all the same
            r.Room(2);
            System.Collections.Generic.List<object> tapped = r.InRoom();
            r.Third();
            Assert.That(r.Start(tapped), Is.EqualTo(""));
            r.Until(() => PaidPhones.Notice(r.C) != "", "C reads why it does not play");
            Assert.That(PaidPhones.Notice(r.C), Is.EqualTo("CUSTOM ROOM: THIS PAID MATCH STARTED WITHOUT YOU: YOUR ENTRY FEE IS BACK."));
            Assert.That(r.C.On.St + " " + r.C.On.Coins, Is.EqualTo("refunded 100"));
            r.Until(() => Loaded(r.A) && Loaded(r.B), "the others play");
            InThePaidMatch(r.A);
            InThePaidMatch(r.B);
            r.C.Lobby.Dialogs.CloseModal();
            r.Run(20.0);
            Assert.That(r.C.Lobby.Loads, Is.Empty);
            Assert.That(r.C.Api.Paid.IsEmpty(), Is.True, "it holds no room any more");
        }

        [Test]
        public void ASecondStartSeatsThePlayersOfTheFirst()
        {
            // the first START's match could not begin here (this phone's own ticket was refused); the host taps START again
            r.Room(1);
            string said = null;
            PaidPhones.Use(r.A);
            r.A.Api.StartChallenge(ServerApi.RosterFrom((System.Collections.Generic.List<object>)r.A.C.Group["members"], 1), x => said = x.Err);
            r.Until(() => said != null, "the server took the players");
            Assert.That(said, Is.EqualTo(""));
            r.Run(5.0);
            Assert.That(r.A.Api.RoomPaid(r.A.C).IsEmpty() && !r.A.Api.RoomPaidAgain(r.A.C).IsEmpty(), Is.True, "START sends /start again");
            Assert.That(r.Start(), Is.EqualTo(""));
            Assert.That(r.Desk.Times("A start"), Is.EqualTo(2));
            r.Until(() => Loaded(r.A) && Loaded(r.B), "both play");
            InThePaidMatch(r.A);
            InThePaidMatch(r.B);
        }
    }
}
