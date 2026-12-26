// tests only: Assets/WolfArena/Tests/UI/Search/CupsMatchTests.cs (EditMode, WolfArena.UI.Tests).
// The door of a cup's match (UI/Screens/Cups/CupsMatch.cs, new in Unity: design/CUPS.txt) on a fake ticket desk: the ask with the
// match's id, the seat that loads the match, what stops it, who may not come, and what the page hears of its end. Nothing here
// talks to a network.
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Game.Online;
using WolfArena.Net.Protocol;
using WolfArena.Net.Protocol.Match;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    public sealed class CupsMatchTests
    {
        const string GID = "0123456789abcdef";

        UiFonts fonts;
        TicketDesk desk;
        FakeLobby lobby;
        Cloud cloud;
        LobbyOnline online;
        readonly List<string> ended = new List<string>();

        [SetUp]
        public void SetUp()
        {
            Services.Reset();
            Searches.ResetForTests();
            RoomTickets.ResetForTests();
            BanNotice.ResetForTests();
            fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(new FakeAudio());
            Services.Register(SearchGame.Make());
            desk = new TicketDesk();
            lobby = new FakeLobby();
            cloud = null;
            online = new LobbyOnline(desk.NewSearch, () => cloud);
            RoomTickets.Online = online;
            ended.Clear();
            LobbyOnline.CupEnded = (err, why) => ended.Add(err + " | " + why);
        }

        [TearDown]
        public void TearDown()
        {
            LobbyOnline.CupEnded = null;
            BanNotice.ResetForTests();
            RoomTickets.ResetForTests();
            RoomsHooks.ResetForTests();
            Searches.ResetForTests();
            Services.Reset();
            fonts.Dispose();
        }

        [Test]
        public void ItAsksWithTheMatchsIdUntilTheSeatIsThere_AndTheMatchLoads()
        {
            Assert.That(online.StartCup(GID, "P2", 120), Is.EqualTo(RoomTickets.NOT_READY), "no lobby to load the match");
            online.Attach(lobby);
            Assert.That(online.StartCup(GID, "P2", 120), Is.Empty);
            GDict ask = desk.Last;
            Assert.That(ask.Keys().Cast<string>().OrderBy(k => k, System.StringComparer.Ordinal), Is.EqualTo(new[] { "app", "cup", "maps", "numbers", "outfit", "proto", "q", "tid" }));
            Assert.That(ask["maps"], Is.EqualTo(WolfArena.Core.Rules.Map.Maps.Ids.Select(id => (object)(long)id).ToList()), "the halls this game has");
            Assert.That(ask["tid"], Is.EqualTo(GID));
            Assert.That(ask["cup"], Is.EqualTo(true));
            Assert.That(online.AtCup(GID) && !online.AtCup("fedcba9876543210"));
            Assert.That(online.StartCup(GID, "P2", 120), Is.Empty, "it runs already");
            Assert.That(desk.Asks.Count, Is.EqualTo(1));
            desk.Wait(1, 2000);
            online.Process(2.1);
            Assert.That(desk.Asks.Count, Is.EqualTo(2));
            lobby.StartDisabled = true;             // (START is greyed while it runs)
            desk.Seat((int)MatchMode.Solo);
            Assert.That(lobby.Loads, Is.EqualTo(new[] { true }));
            Assert.That(desk.Leaves, Is.EqualTo(0));
            Assert.That(online.AtCup(GID), Is.False);
            Assert.That(ended, Is.Empty);
        }

        [Test]
        public void StopEndsTheAsk_TheMatchStands()
        {
            online.Attach(lobby);
            online.StartCup(GID, "P2", 120);
            desk.Wait(1, 2000);
            online.StopCup();
            Assert.That(online.AtCup(GID), Is.False);
            online.Process(3.0);
            Assert.That(desk.Asks.Count, Is.EqualTo(1));
            Assert.That(desk.Leaves, Is.EqualTo(0), "no place is given back");
            Assert.That(online.StartCup(GID, "P2", 60), Is.Empty, "and he can come again");
            Assert.That(desk.Asks.Count, Is.EqualTo(2));
        }

        [Test]
        public void APlayerInATeamOrARoomLeavesItFirst()
        {
            online.Attach(lobby);
            cloud = new Cloud(null, null, null, null, null, null);
            cloud.Group["gid"] = "g1";
            cloud.Group["leader"] = "a";
            cloud.Group["size"] = 2L;
            cloud.Group["members"] = new List<object> { new GDict { ["id"] = "a", ["name"] = "A" }, new GDict { ["id"] = "b", ["name"] = "B" } };
            Assert.That(online.StartCup(GID, "P2", 120), Is.EqualTo(LobbyOnline.CUP_GROUP));
            Assert.That(desk.Asks, Is.Empty);
        }

        [Test]
        public void WhyItEndedIsThePagesToSay_AMatchThatIsOverIsNoFailure()
        {
            online.Attach(lobby);
            online.StartCup(GID, "P2", 120);
            desk.Fail("state");
            online.StartCup(GID, "P2", 120);
            desk.Fail("late");                      // (a cup of teams: his team began without him)
            online.StartCup(GID, "P2", 120);
            desk.Fail("player");
            Assert.That(ended, Is.EqualTo(new[] { "state | ", "late | ", "player | " + Searches.FailText("player") }));
            Assert.That(lobby.Dialogs.Modal, Is.Null, "no window over the page");
        }

        [Test]
        public void AFriendsRoomDoesNotTakeHimOutOfIt()
        {
            online.Attach(lobby);
            online.StartCup(GID, "P2", 120);
            Assert.That(online.JoinRoom("duel", "777777", 1, "B"), Is.EqualTo(TeamSearch.STARTING_TEXT));
            Assert.That(online.AtCup(GID), Is.True);
        }
    }
}
