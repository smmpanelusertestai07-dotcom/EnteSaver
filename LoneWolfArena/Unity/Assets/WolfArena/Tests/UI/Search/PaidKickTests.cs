// Tests only: Assets/WolfArena/Tests/UI/Search/PaidKickTests.cs (EditMode, WolfArena.UI.Tests).
// KICK in a PAID CUSTOM room on whole phones in memory (PaidPhones: each its own Cloud, game server client and lobby; one stand-in
// for the server; Tools/ported_from/gap_money.txt KICK IN A PAID ROOM): the player is out of both rooms, the fee is back once, and
// he cannot pay his way in again; one who paid and never came is put out too and hears it from the server.
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    public class PaidKickTests
    {
        PaidPhones r;

        [SetUp]
        public void SetUp() => r = new PaidPhones();

        [TearDown]
        public void TearDown() => r.Dispose();

        /// The room page's KICK (RoomsScreen.PutOut): out of the relay's room and of the server's.
        void Kick(string id)
        {
            PaidPhones.Use(r.A);
            r.A.C.KickFromGroup(id);
            r.A.Api.KickPaid(id);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AKickedPlayerIsOutWithTheFeeBack_AndNotLetInAgain(bool theKickIsNotAnswered)
        {
            r.Room(1);
            Assert.That(r.B.On.Coins, Is.EqualTo(80));
            r.A.Line.AnswersLost = theKickIsNotAnswered;
            Kick(r.B.P.Id);
            r.Until(() => r.B.C.RoomNotice != "", "B reads it");
            Assert.That(r.B.C.RoomNotice, Is.EqualTo("THE HOST REMOVED YOU FROM ROOM " + r.Id));
            r.Run(5.0);
            r.A.Line.AnswersLost = false;
            r.Run(5.0);
            Assert.That(r.B.On.St, Is.EqualTo("refunded").Or.EqualTo("left"));
            Assert.That(r.B.On.Coins, Is.EqualTo(100), "the fee is back, once");
            Assert.That(r.B.Api.Coins, Is.EqualTo(100), "its lobby shows it");
            Assert.That(r.B.Api.Paid.IsEmpty(), Is.True);
            string err = null;
            PaidPhones.Use(r.B);
            r.B.Api.JoinChallenge(r.Card(), x => err = x.Err);
            r.Until(() => err != null, "B tries again");
            Assert.That(err, Is.EqualTo("kicked"));
            Assert.That(r.B.On.Coins, Is.EqualTo(100), "and pays nothing");
            Assert.That(r.Desk.State, Is.EqualTo("open"), "the room is open for another player");
        }

        [Test]
        public void OneWhoPaidAndNeverCameIsNamed_PutOut_AndHearsIt()
        {
            r.Room(2);
            r.AddThird();
            PaidPhones.Use(r.C);
            bool paid = false;
            string said = "";
            r.C.Api.PutOut += (code, why) => said = why;
            r.C.Api.JoinChallenge(r.Card(), x => paid = x.Ok);
            r.C.P.C.JoinRoom(r.Id, "");
            r.C.NoRelay = true;                                  // (its relay link went: it never comes into the room)
            r.Relay.Cut(r.C.P);
            r.Until(() => paid, "C paid");
            List<GDict> roll = null;
            PaidPhones.Use(r.A);
            r.A.Api.FetchRoll((ok, l) => roll = l);
            r.Until(() => roll != null, "who paid");
            Assert.That(roll.ConvertAll(p => GV.Str(p["name"])), Is.EqualTo(new[] { "JOINB", "THIRDC" }));
            Kick(r.C.P.Id);
            r.Until(() => said != "", "C hears it from the server", ServerApi.POLL_S + 5.0);
            Assert.That(said, Is.EqualTo("THE HOST REMOVED YOU FROM ROOM " + r.Id + ". YOUR ENTRY FEE IS BACK."));
            Assert.That(r.C.On.Coins, Is.EqualTo(100));
            Assert.That(r.C.Api.Coins, Is.EqualTo(100));
            Assert.That(r.B.On.St, Is.EqualTo("paid"), "B plays on");
        }
    }
}
