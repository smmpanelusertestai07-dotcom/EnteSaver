// The bar that calls a player to his cup (Screens/Cups/CupBar.cs), new in Unity (design/CUPS.txt): it is there only while he must
// act, over whatever page is open, and one tap does what it says. EditMode, WolfArena.UI.Tests.
using System;
using System.Linq;
using NUnit.Framework;
using UnityEngine.UIElements;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    public sealed class CupBarTests
    {
        const long START = FakeCupsLink.START, MIN = FakeCupsLink.MIN;
        CupsScreen screen;
        CupBar bar;

        [SetUp]
        public void SetUp() => screen = new CupsScreen();

        [TearDown]
        public void TearDown() => screen.Dispose();

        VisualElement Node => screen.Lobby.Q(CupBar.NAME);
        string Head => screen.Lobby.Q<Label>("CupBarHead").text;
        int Lists => screen.Link.Asked.Count(x => x == "list");

        void At(string moment, long now)
        {
            screen.Link.ListSaid = FakeCupsLink.Cups(moment);
            screen.Link.NowMs = now;
            bar = CupBar.Attach(screen.Lobby);
            Look();
        }

        void Look()
        {
            bar.Follow();
            screen.Settle();
        }

        [Test]
        public void ItComesWhenHisCheckInOpens_AndOneTapChecksHimIn()
        {
            At("list", START - 60 * MIN);
            Assert.That((bar.Shown, UiLayout.IsVisible(Node)), Is.EqualTo((false, false)), "nothing to do yet");
            screen.Link.ListSaid = FakeCupsLink.Cups("list_check");
            screen.Link.NowMs = START - 15 * MIN;
            Look();
            Assert.That((bar.Shown, UiLayout.IsVisible(Node), Head), Is.EqualTo((true, true, "CHECK IN NOW")));
            Assert.That(CupBar.Attach(screen.Lobby), Is.SameAs(bar), "one bar for a lobby");
            screen.Lobby.Dialogs.OpenPage("ANOTHER PAGE", false);
            Look();
            VisualElement parent = Node.hierarchy.parent;
            Assert.That(parent.hierarchy[parent.hierarchy.childCount - 1], Is.SameAs(Node), "over the page that opened after it");
            screen.Link.Said[""] = FakeCupsLink.Cup("free_check");
            screen.Link.Said[CupsRules.CHECK_IN] = FakeCupsLink.Cup("free_checked");
            Press.TapOn(Node, true);
            screen.Settle();
            Assert.That(screen.Page.Cid, Is.EqualTo(FakeCupsLink.FREE));
            Assert.That(screen.Link.Asked, Does.Contain(CupsRules.CHECK_IN));
            Assert.That(screen.Text("CupHead"), Is.EqualTo("CHECKED IN"));
            Look();
            Assert.That(bar.Shown, Is.False, "that cup's own page says it");
        }

        [Test]
        public void AMatchThatIsCalledIsOneTapAway()
        {
            At("list_run", START + 1000);
            Assert.That((bar.Shown, Head, bar.Call.Urgent), Is.EqualTo((true, "YOUR MATCH: P7", false)));
            screen.Link.NowMs = bar.Call.Until;
            Look();
            Assert.That(bar.Call.Urgent, Is.True, "the last minute");
            screen.Link.Said[""] = FakeCupsLink.Cup("paid_won");
            Press.TapOn(Node, true);
            screen.Settle();
            Assert.That(screen.Link.Asked.Last(x => x.StartsWith("door", StringComparison.Ordinal)), Does.StartWith("door P4"));
        }

        [Test]
        public void WhoIsInNoCupIsAskedForOnceAndNeverAgain_ACupOfHisIsAskedForAsItNeeds()
        {
            screen.Link.On = false;
            At("list", START - 60 * MIN);
            Assert.That(Lists, Is.EqualTo(0), "no cups on this server");
            screen.Link.On = true;
            foreach (CupCard c in screen.Link.ListSaid.List)
                c.Me = "";
            Look();
            screen.Link.NowMs += 30 * MIN;
            Look();
            Assert.That(Lists, Is.EqualTo(1));
            CupBar.ResetForTests();
            At("list", START - 60 * MIN);
            screen.Link.NowMs += 29000;
            Look();
            Assert.That(Lists, Is.EqualTo(2));
            screen.Link.NowMs += 1000;
            Look();
            Assert.That(Lists, Is.EqualTo(3), "every half minute");
        }

        /// <summary>A line of the INBOX about a cup (that its check-in is open, that he won it) leads to that cup's own page.</summary>
        [Test]
        public void ANoteAboutACupOpensThatCup()
        {
            var inbox = new GameInboxLink();
            Assert.That(NotesRules.GoOf("cup:" + FakeCupsLink.PAID, out string id), Is.EqualTo(NoteGo.Cup));
            Assert.That(inbox.Leads(NoteGo.Cup), Is.True);
            screen.Link.Said[""] = FakeCupsLink.Cup("paid_won");
            inbox.Follow(screen.Lobby, NoteGo.Cup, id);
            screen.Settle();
            Assert.That(screen.Page.Cid, Is.EqualTo(FakeCupsLink.PAID));
            screen.Link.On = false;
            Assert.That(inbox.Leads(NoteGo.Cup), Is.False, "no cups on this server: the line leads nowhere");
        }

        [Test]
        public void WhileNothingChangesNothingIsAllocated()
        {
            At("list_run", START + 1000);
            bar.Follow();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 200; i++)
                bar.Follow();
            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.EqualTo(0));
        }
    }
}
