using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// ARE YOU 18 OR OLDER? before a room with an entry fee (RoomsFlow; Tools/ported_from/gap_doors.txt ARE YOU 18 OR OLDER), on the
    /// room screens' fakes: every way into one (the PAID list, an invitation, a typed room ID, a room this phone sits in, CREATE), both
    /// answers, and the server's own no to a fee, a new room and a START. The question itself, and what YES sends:
    /// Coins/AdultCoinsPagesTests.cs.
    /// </summary>
    public sealed class AdultRoomsTests
    {
        const string WORDS = "ONLY FOR PLAYERS OF 18 OR OLDER";

        FakeRoomsLink link;
        FakeRoomsServer server;
        RecordingView view;
        RoomsFlow flow;
        GDict room;
        bool shown;

        [SetUp]
        public void Make()
        {
            link = new FakeRoomsLink();
            server = new FakeRoomsServer();
            view = new RecordingView();
            shown = true;
            flow = new RoomsFlow(link, server, new RoomsEnv { Ticks = () => 1000000, PlayerName = () => "ANNA", Shown = () => shown }, view);
            room = new GDict
            {
                ["tid"] = "t1", ["code"] = "424242", ["host"] = "h1", ["fee"] = 20L, ["size"] = 1L, ["paid"] = 1L, ["total"] = 2L, ["name"] = "PAID", ["pw"] = false, ["rules"] = "",
            };
            server.Open.Add(room);
            link.Listed.Add(new GDict { ["code"] = "424242", ["id"] = "h1", ["name"] = "PAID", ["host"] = "HOST", ["size"] = 1L, ["filled"] = 1L, ["total"] = 2L, ["pw"] = false, ["sv"] = 3L });
        }

        static readonly string[] WAYS = { "the PAID list", "an invitation", "a typed room ID", "the room it sits in" };

        void Go(string way)
        {
            switch (way)
            {
                case "the PAID list":
                    flow.JoinPaid(room);
                    return;
                case "an invitation":
                    flow.JoinInvite(room);
                    return;
                case "a typed room ID":
                    flow.JoinById("424242");
                    return;
                default:
                    flow.PayInRoom(room);
                    return;
            }
        }

        static string PageOf(string way) => way == "the room it sits in" ? "room" : "rooms";

        int Count(string line) => view.Log.FindAll(l => l == line).Count;

        string Last() => view.Log[view.Log.Count - 1];

        /// <summary>The server took the YES: nothing is asked any more.</summary>
        void Yes()
        {
            server.AdultAsked = false;
            server.NextJoin = server.NextCreate = server.NextStart = new ServerReply { Ok = true };
            view.LastYes();
        }

        static ServerReply No() => new ServerReply { Err = ServerApi.ADULT_ERR, Code = 403, Data = new GDict { ["what"] = "paid" } };

        [Test]
        public void EveryWayIntoAPaidRoomAsksBeforeTheFeeAndYesGoesOnToIt([ValueSource(nameof(WAYS))] string way)
        {
            server.AdultAsked = true;
            Go(way);
            Assert.That(Last(), Is.EqualTo("adult"), string.Join(" | ", view.Log));
            Assert.That(Count("fee:20"), Is.EqualTo(0), "no fee is asked for yet");
            Yes();
            Assert.That(Last(), Is.EqualTo("fee:20"), "straight to the ENTRY FEE");
            Assert.That(server.Calls, Has.None.StartsWith("pay:"));
            view.LastOk();
            Assert.That(server.Calls, Does.Contain("pay:t1"));
            Assert.That(Last(), Is.EqualTo("page:room"), "and into the room");
            Assert.That(Count("adult"), Is.EqualTo(1), "asked once");
        }

        [Test]
        public void NoGoesBackPaysNothingAndTheNextTimeItIsAskedAgain([ValueSource(nameof(WAYS))] string way)
        {
            server.AdultAsked = true;
            for (int time = 1; time <= 2; time++)
            {
                Go(way);
                Assert.That(Count("adult"), Is.EqualTo(time));
                view.LastNo();
                Assert.That(Last(), Is.EqualTo("page:" + PageOf(way)));
                Assert.That(flow.Page, Is.EqualTo(PageOf(way)));
            }
            Assert.That(server.Calls, Has.None.StartsWith("pay:"));
            Assert.That(link.Calls, Has.None.StartsWith("join:"));
        }

        [Test]
        public void WithNothingToAskEveryWayIsAsItWas([ValueSource(nameof(WAYS))] string way)
        {
            Go(way);
            Assert.That(Last(), Is.EqualTo("fee:20"));
            Assert.That(Count("adult"), Is.EqualTo(0));
        }

        [Test]
        public void AFreeRoomNeverAsks()
        {
            server.AdultAsked = true;
            server.Open.Clear();
            flow.JoinById("424242");
            Assert.That(link.Calls, Does.Contain("join:424242::card"));
            flow.CreatePage(false);
            flow.CreateRoom();
            Assert.That(link.Calls, Has.Some.StartsWith("open:"));
            Assert.That(Count("adult"), Is.EqualTo(0));
        }

        [Test]
        public void TheHostWhoWentWhileItWasAskedGetsNoFee()
        {
            server.AdultAsked = true;
            flow.JoinPaid(room);
            link.Listed.Clear();
            Yes();
            view.LastOk();
            Assert.That(server.Calls, Has.None.StartsWith("pay:"));
            Assert.That(Last(), Is.EqualTo("note:LOOKING AT ROOM 424242..."));
        }

        [Test]
        public void CreateAsksBeforeTheRoomIsMadeAndYesMakesIt()
        {
            server.AdultAsked = true;
            flow.CreatePage(true);
            flow.Draft.SetFee(50);
            flow.Draft.Pin = "4321";
            flow.CreateRoom();
            Assert.That(Last(), Is.EqualTo("adult"));
            view.LastNo();
            Assert.That(Last(), Is.EqualTo("page:room"), "NO: the form again");
            Assert.That(server.Calls, Is.Empty);
            flow.CreateRoom();
            Assert.That(Count("adult"), Is.EqualTo(2), "asked again");
            Yes();
            Assert.That(server.Calls, Is.EqualTo(new[] { "create:654321:50" }), "the room of the form");
            Assert.That(link.Calls, Has.Some.StartsWith("open:4321:654321:1:True"));
            Assert.That(Last(), Is.EqualTo("page:room"));
        }

        [Test]
        public void FromAGroupTheTwoQuestionsComeOnceEach()
        {
            server.AdultAsked = true;
            link.Group = true;
            flow.CreatePage(true);
            flow.CreateRoom();
            Assert.That(Last(), Is.EqualTo("leavegroup:False"));
            view.LastThen();
            Assert.That(Last(), Is.EqualTo("adult"));
            Yes();
            Assert.That(server.Calls, Has.Some.StartsWith("create:"));
            Assert.That(view.Log.FindAll(l => l.StartsWith("leavegroup", StringComparison.Ordinal)).Count, Is.EqualTo(1));
        }

        // ------------------------------------------------------------------ the server's own no

        [Test]
        public void AFeeTheServerRefusesForItIsPaidAfterYesWithoutBeingAskedAgain([ValueSource(nameof(WAYS))] string way)
        {
            server.NextJoin = No();
            Go(way);
            view.LastOk();
            Assert.That(server.Calls, Does.Contain("pay:t1"));
            Assert.That(Last(), Is.EqualTo("adult"), string.Join(" | ", view.Log));
            Assert.That(link.Calls, Has.None.StartsWith("join:"), "not in the room yet");
            Yes();
            Assert.That(server.Calls.FindAll(c => c == "pay:t1").Count, Is.EqualTo(2));
            Assert.That(Count("fee:20"), Is.EqualTo(1), "he agreed to the fee already");
            Assert.That(Last(), Is.EqualTo("page:room"));
        }

        [Test]
        public void ItsNoGoesBackToThePage([ValueSource(nameof(WAYS))] string way)
        {
            server.NextJoin = No();
            Go(way);
            view.LastOk();
            view.LastNo();
            Assert.That(Last(), Is.EqualTo("page:" + PageOf(way)));
            Assert.That(server.Calls.FindAll(c => c == "pay:t1").Count, Is.EqualTo(1));
        }

        [Test]
        public void ANewRoomTheServerRefusesForItIsMadeAfterYes()
        {
            server.NextCreate = No();
            flow.CreatePage(true);
            flow.Draft.SetFee(50);
            flow.CreateRoom();
            Assert.That(Last(), Is.EqualTo("adult"));
            Assert.That(link.Calls, Has.None.StartsWith("open:"), "no room without its challenge");
            Yes();
            Assert.That(server.Calls, Is.EqualTo(new[] { "create:654321:50", "create:654321:50" }));
            Assert.That(link.Calls, Has.Some.StartsWith("open:"));
        }

        [Test]
        public void AStartTheServerRefusesForItGoesAfterYes()
        {
            server.RoomPaidNow = new GDict { ["fee"] = 20L, ["size"] = 1L, ["role"] = "host" };
            server.PaidNow = new GDict { ["fee"] = 20L };
            server.NextStart = No();
            flow.Page = "room";
            var states = new List<bool>();
            flow.Start(states.Add);
            Assert.That(view.Log, Is.EqualTo(new[] { "adult" }));
            Assert.That(states, Is.EqualTo(new[] { true, false }), "START can be tapped again, whatever he answers");
            view.LastNo();
            Assert.That(Last(), Is.EqualTo("page:room"));
            Assert.That(link.Calls, Is.Empty);
            Yes();
            Assert.That(server.Calls, Is.EqualTo(new[] { "start_challenge:2", "start_challenge:2" }));
            Assert.That(link.Calls, Is.EqualTo(new[] { "start" }), "the match begins");
        }

        [Test]
        public void WithThePageGoneItIsSaidInWordsAndNothingIsAsked()
        {
            server.NextJoin = No();
            server.Defer = true;
            flow.JoinPaid(room);
            view.LastOk();
            shown = false;                       // (the player closed the page while the server answered)
            server.Pending[0](null);
            Assert.That(Last(), Is.EqualTo("notice:PAID CHALLENGE:" + WORDS));
            Assert.That(Count("adult"), Is.EqualTo(0));
        }

        [Test]
        public void UnderAPopupOfThePageItIsSaidInWordsToo()
        {
            server.NextJoin = No();
            server.Defer = true;
            flow.JoinPaid(room);
            view.LastOk();
            view.Asking = true;
            server.Pending[0](null);
            Assert.That(Last(), Is.EqualTo("notice:PAID CHALLENGE:" + WORDS));
            Assert.That(Count("adult"), Is.EqualTo(0));
        }
    }
}
