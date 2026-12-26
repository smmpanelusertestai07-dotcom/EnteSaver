// The bar that calls a player to his cup (Screens/Cups/CupBar.cs), new in Unity (design/CUPS.txt): it is there only while he must
// act, over whatever page is open, and one tap does what it says. EditMode, WolfArena.UI.Tests.
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine.UIElements;
using WolfArena.Save;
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

        [Test]
        public void WhoSignsUpAndClosesThePageAtOnceIsStillCalledToHisCheckIn()
        {
            foreach (CupCard c in screen.Link.ListSaid.List)
                c.Me = "";
            List<CupCard> none = screen.Link.ListSaid.List;
            screen.Link.NowMs = START - 60 * MIN;
            bar = CupBar.Attach(screen.Lobby);
            Look();
            Assert.That(Lists, Is.EqualTo(1), "he is in no cup: nothing is asked by itself any more");
            screen.Open("free_open");
            screen.Link.Hold = true;
            screen.Page.Step(CupsRules.JOIN);
            screen.Lobby.Dialogs.CloseModal();
            Action<CupsAnswer> joined = screen.Link.StepDone;
            joined(FakeCupsLink.Cup("free_in"));
            Assert.That(screen.Page, Is.Null);
            CupBar.Heard(none, screen.Link.NowMs);                     // (a list that was on its way before he signed up)
            screen.Link.Hold = false;
            screen.Link.ListSaid = FakeCupsLink.Cups("list");
            int before = Lists;
            Look();
            Assert.That(Lists, Is.EqualTo(before + 1), "the bar asks once more");
            screen.Link.ListSaid = FakeCupsLink.Cups("list_check");
            screen.Link.NowMs = START - 15 * MIN;
            Look();
            Assert.That((bar.Shown, Head), Is.EqualTo((true, "CHECK IN NOW")));
        }

        [Test]
        public void AListThatComesAfterThePageWasClosedCountsForTheBar()
        {
            bar = CupBar.Attach(screen.Lobby);
            screen.Link.NowMs = START - 12 * MIN;
            screen.Link.Hold = true;
            screen.Open("", FakeCupsLink.FREE);
            Action<CupsAnswer> done = screen.Link.ListDone;
            screen.Lobby.Dialogs.CloseModal();
            CupBar.ResetForTests();
            done(FakeCupsLink.Cups("list_check"));
            Look();
            Assert.That((bar.Shown, Head), Is.EqualTo((true, "CHECK IN NOW")));
        }

        [TestCase("CoinsPage", false)]
        [TestCase("PayPage", false)]
        [TestCase("WithdrawPage", false)]
        [TestCase("", true)]
        public void APageWhereCoinsAreBoughtIsNeverCoveredAndNeverTakenAway(string node, bool paying)
        {
            At("list_check", START - 12 * MIN);
            Assert.That(bar.Shown, Is.True);
            UiBox page = screen.Lobby.Dialogs.OpenPage("COINS", false).body;
            page.AddChild(new VisualElement { name = node });
            if (paying)
                UiLayout.SetMeta(screen.Modal, "paying", true);
            VisualElement open = screen.Modal;
            ((UiButton)Node).EmitPressed();                            // (the bar is still there for a moment)
            Assert.That(screen.Modal, Is.SameAs(open), "the page stays");
            Look();
            Assert.That((bar.Shown, UiLayout.IsVisible(Node)), Is.EqualTo((false, false)));
            screen.Lobby.Dialogs.CloseModal();
            Look();
            Assert.That((bar.Shown, Head), Is.EqualTo((true, "CHECK IN NOW")), "there is still time");
        }

        [Test]
        public void AMatchOfHisOwnChoiceIsAskedAboutOnceWhenHisCupStartsSoon()
        {
            GameState game = screen.Phone.Game;
            game.Mode = "training";
            game.TeamSize = 1;
            At("list_check", START - 9 * MIN);
            foreach (CupCard c in screen.Link.ListSaid.List)
                c.Checked = c.Mine;
            CupBar.Heard(screen.Link.ListSaid.List, screen.Link.NowMs);
            string Asked() => screen.Modal?.Query<Label>().ToList().Select(l => l.text).FirstOrDefault(t => t.EndsWith("PLAY ANYWAY?"));
            screen.Lobby.StartPractice();
            Assert.That(Asked(), Is.EqualTo("YOUR CUP STARTS AT 8:00 PM. PLAY ANYWAY?"));
            Assert.That(game.Practice, Is.False, "nothing starts before his yes");
            screen.Tap("ConfirmCancel");
            Assert.That(screen.Modal, Is.Null);
            screen.Lobby.StartPractice();
            Assert.That(Asked(), Is.Not.Null, "he said no: the next press asks again");
            screen.Tap("ConfirmOk");
            Assert.That((Asked(), game.Practice), Is.EqualTo(((string)null, true)));
            game.Practice = false;
            screen.Lobby.StartButton.Disabled = false;      // (the practice loads: PLAY rests until he is back)
            screen.Lobby.StartPractice();
            Assert.That((Asked(), game.Practice), Is.EqualTo(((string)null, true)), "his yes counts for this cup");
            Assert.That(CupsHooks.FirstTap(), Is.Empty, "on the results too");
        }

        [Test]
        public void OnTheResultsTheFirstTapSaysItAndTheNextOnePlays()
        {
            At("list_check", START - 9 * MIN);
            Assert.That(CupsHooks.FirstTap(), Is.Empty, "not checked in: nothing");
            foreach (CupCard c in screen.Link.ListSaid.List)
                c.Checked = c.Mine;
            CupBar.Heard(screen.Link.ListSaid.List, screen.Link.NowMs);
            Assert.That(CupsHooks.FirstTap(), Is.EqualTo("YOUR CUP STARTS AT 8:00 PM. PLAY ANYWAY? TAP AGAIN."));
            Assert.That(CupsHooks.FirstTap(), Is.Empty);
        }
    }
}
