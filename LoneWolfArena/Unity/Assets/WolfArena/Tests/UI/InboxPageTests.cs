// tests only: Assets/WolfArena/Tests/UI/InboxPageTests.cs (EditMode, WolfArena.UI.Tests).
// The page INBOX and SUPPORT (new in Unity, OWNER CHANGE 23 Dec), its first pages: what the tabs show of what the server says,
// which messages are said to be read, where a tap leads, which topics there are, and what the page says while it loads, without a
// net, for a closed account and while the owner has a part switched off. Writing is InboxWriteTests', a question's talk
// InboxTalkTests', the places InboxLayoutTests'. How the server's words are cleaned: NotesRulesTests, SupportRulesTests.
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Server;
using static WolfArena.UI.Tests.FakeInboxLink;

namespace WolfArena.UI.Tests
{
    public sealed class InboxPageTests
    {
        InboxScreen screen;
        FakeInboxLink link;

        [SetUp]
        public void SetUp()
        {
            screen = new InboxScreen();
            link = screen.Link;
        }

        [TearDown]
        public void TearDown() => screen.Dispose();

        /// Five messages, two of them unread (`read`: the server has them as read by now).
        static NotesAnswer SomeNotes(bool read = false) => NotesOf(9, 3,
            Note("n8", "Room started", "NIGHT ROOM has begun.", "room:" + ROOM, NOW - 2 * HOUR, read),
            Note("n9", "Withdrawal paid", "100 diamonds went to your UPI ID.", "tx", NOW - HOUR, read),
            Note("c3", "New version", "Update the game.", "update", NOW - DAY),
            Note("n5", "Coins added", "50 coins.", "coins", NOW - 2 * DAY),
            Note("c1", "Hello", "Welcome.", "inbox", NOW - 400 * DAY));

        // ------------------------------------------------------------------ INBOX

        [Test]
        public void MessagesComeNewestFirstWithTheirDayInIndiasClock_WhatIsUnreadIsMarked()
        {
            link.InboxUnread = 2;
            link.NotesSaid = SomeNotes();
            screen.Open();
            Assert.That(screen.Page.Tab, Is.EqualTo(InboxPage.INBOX));
            Assert.That(screen.Text("PageTitle"), Is.EqualTo("INBOX"));
            Assert.That(screen.Texts("InboxTitle"), Is.EqualTo(new[] { "Withdrawal paid", "Room started", "New version", "Coins added", "Hello" }));
            Assert.That(screen.Texts("InboxBody")[0], Is.EqualTo("100 diamonds went to your UPI ID."));
            Assert.That(screen.Texts("InboxWhen"), Is.EqualTo(new[]
            {
                "TODAY, 6:05 PM", "TODAY, 5:05 PM", "YESTERDAY, 7:05 PM", "13 DEC, 7:05 PM", "10 NOV 2025, 7:05 PM",
            }));
            for (int i = 0; i < 5; i++)
                Assert.That(screen.Find("InboxRow_" + i).Q("InboxNew") != null, Is.EqualTo(i < 2), "NEW on row " + i);
            Assert.That(screen.Text("InboxKeep"), Is.EqualTo("Messages stay here for 30 days."));
        }

        /// <summary>The count of the lobby goes once they were shown, up to the newest one of THIS list: one that came since stays
        /// unread. While he looks at them the marks stay.</summary>
        [Test]
        public void WhatWasShownIsRead_UpToTheNewestOfTheList()
        {
            link.InboxUnread = 2;
            link.NotesSaid = SomeNotes();
            screen.Open();
            Assert.That(link.Read, Is.EqualTo(new[] { "notes 9 3" }));
            screen.Page.Follow();
            Assert.That(screen.Find("InboxTab").Q("UnreadBadge"), Is.Not.Null);
            Assert.That(screen.Shows("UnreadBadge"), Is.False, "the tab's red count is gone");
            Assert.That(screen.Find("InboxRow_0").Q("InboxNew"), Is.Not.Null, "he still sees which were new");
            link.NotesSaid = NotesOf(9, 3, Note("n9", "Withdrawal paid", "100 diamonds.", "tx", NOW - HOUR));
            screen.Tap("InboxTab");
            Assert.That(link.NotesAsked, Is.EqualTo(2), "the tab opened again asks again");
            Assert.That(screen.Find("InboxRow_0").Q("InboxNew"), Is.Null);
            Assert.That(link.Read.Count, Is.EqualTo(1), "nothing unread: nothing to say");
        }

        [Test]
        public void ATapGoesWhereTheMessageLeads_OnlyWhereTheGameHasThePage()
        {
            link.NoPage.Add(NoteGo.Coins);
            link.NotesSaid = SomeNotes();
            screen.Open();
            bool[] leads = { true, true, true, false, false };      // (the coins page is hidden now; "inbox" leads nowhere)
            for (int i = 0; i < leads.Length; i++)
                Assert.That(screen.Find("InboxRow_" + i).Q("Chevron") != null, Is.EqualTo(leads[i]), "a chevron on row " + i);
            for (int i = 0; i < leads.Length; i++)
            {
                screen.Phone.Clock.Ms += 5000;                      // (a second tap at once is taken as the same one)
                screen.Tap("InboxRow_" + i);
            }
            Assert.That(link.Followed, Is.EqualTo(new[] { NoteGo.Transactions, NoteGo.Room, NoteGo.Update }));
        }

        [Test]
        public void ItLoads_ThenItIsEmpty_InPlainWords()
        {
            link.Hold = true;
            screen.Open();
            Assert.That(screen.Text("PageLine"), Is.EqualTo("LOADING..."));
            link.NotesDone(NotesOf(0, 0));
            Assert.That(screen.Find("PageLine"), Is.Null);
            Assert.That(screen.Text("EmptyText"), Is.EqualTo("NO MESSAGES YET."));
            Assert.That(screen.Text("EmptySub"), Is.EqualTo("When something happens with your coins, withdrawals or paid rooms, or the team has news, it comes here."));
            Assert.That(link.Read, Is.Empty);
        }

        /// <summary>The owner's rule: a money part that is switched off is hidden, and nothing speaks of it.</summary>
        [Test]
        public void WhileMoneyIsHiddenTheEmptyInboxDoesNotSpeakOfIt()
        {
            link.MoneyShown = false;
            screen.Open();
            Assert.That(screen.Text("EmptySub"), Is.EqualTo("When the team has news for you, it comes here."));
        }

        [Test]
        public void WithoutANetItSaysSoAndTryAgainAsksAgain()
        {
            link.NotesSaid = NoNotes("net", 0);
            screen.Open();
            Assert.That(screen.Text("EmptyText"), Is.EqualTo("NO INTERNET: YOUR MESSAGES COULD NOT BE LOADED."));
            link.NotesSaid = SomeNotes();
            screen.Tap("EmptyLink");
            Assert.That(link.NotesAsked, Is.EqualTo(2));
            Assert.That(screen.Texts("InboxTitle").Count, Is.EqualTo(5));
        }

        /// <summary>A list he has read stays on the page when a later look finds no net.</summary>
        [Test]
        public void AListOnceReadStaysWhenTheNetGoes()
        {
            link.NotesSaid = SomeNotes();
            screen.Open();
            link.NotesSaid = NoNotes("net", 0);
            screen.Tap("SupportTab");
            screen.Tap("InboxTab");
            Assert.That(link.NotesAsked, Is.EqualTo(2));
            Assert.That(screen.Texts("InboxTitle").Count, Is.EqualTo(5));
        }

        [Test]
        public void AMessageThatComesWhileTheTabIsOpenIsShown()
        {
            link.NotesSaid = SomeNotes();
            screen.Open();
            link.InboxUnread = 1;                   // (the lobby's poll)
            link.NotesSaid = NotesOf(10, 3, Note("n10", "Prize won", "18 diamonds.", "coins", NOW, false));
            screen.Page.Follow();
            Assert.That(screen.Texts("InboxTitle"), Is.EqualTo(new[] { "Prize won" }));
            Assert.That(link.Read, Is.EqualTo(new[] { "notes 9 3", "notes 10 3" }));
        }

        /// <summary>The page is opened before the lobby's next look at the counts: the list itself brings the new one (ServerApi sets
        /// it, then hands the list over). That is no news: nothing is asked for twice, and NEW stays while he looks.</summary>
        [Test]
        public void ACountThatComesWithTheListIsNoNews()
        {
            link.Hold = link.ReadLater = true;
            screen.Open(InboxPage.INBOX);
            link.InboxUnread = 2;
            link.NotesDone(SomeNotes());
            Assert.That(link.Read, Is.EqualTo(new[] { "notes 9 3" }));
            link.InboxUnread = 0;                               // (the server has them as read now)
            screen.Page.Follow();
            Assert.That(link.NotesAsked, Is.EqualTo(1), "the messages");
            AssertNew(2);
            screen.Page.Show(InboxPage.SUPPORT);
            link.SupportUnread = 1;
            link.ListDone(ListOf(4, Ticket(9, "payment", "answered", true, ORDER, Me(NOW - HOUR, "No coins came."), Team(NOW, "They are there now."))));
            Assert.That(link.ListAsked, Is.EqualTo(1), "the questions");
            Assert.That(screen.Find("SupportRow_9").Q("SupportNew"), Is.Not.Null);
        }

        /// <summary>A slow net, and he looks at SUPPORT meanwhile: the messages come unseen. Once they show, what is new stays marked
        /// until he leaves them, also when the server, asked again, has it as read by then.</summary>
        [Test]
        public void MessagesThatCameWhileHeWasAtTheOtherTabKeepTheirMarks()
        {
            link.Hold = true;
            screen.Open(InboxPage.INBOX);
            screen.Tap("SupportTab");
            link.NotesDone(SomeNotes());
            Assert.That(link.Read, Is.Empty, "he has not seen them");
            screen.Tap("InboxTab");
            Assert.That(link.Read, Is.EqualTo(new[] { "notes 9 3" }));
            AssertNew(2);
            link.NotesDone(SomeNotes(true));
            screen.Settle();
            AssertNew(2);
            screen.Tap("SupportTab");
            screen.Tap("InboxTab");
            AssertNew(0);
        }

        /// The first `n` messages are marked NEW, no other.
        void AssertNew(int n)
        {
            for (int i = 0; i < 5; i++)
                Assert.That(screen.Find("InboxRow_" + i).Q("InboxNew") != null, Is.EqualTo(i < n), "NEW on row " + i);
        }

        [Test]
        public void ItsWordsAreShownAsTheyAre_NotAsMarkup()
        {
            link.NotesSaid = NotesOf(1, 0, Note("n1", "<b>Hi</b>", "<size=90>big</size>", "", NOW - HOUR));
            screen.Open();
            Assert.That(screen.Text("InboxTitle"), Is.EqualTo("<b>Hi</b>"));
            foreach (string name in new[] { "InboxTitle", "InboxBody" })
                Assert.That(screen.Modal.Q<Label>(name).enableRichText, Is.False, name);
        }

        // ------------------------------------------------------------------ the tabs

        [Test]
        public void ItOpensAtTheTabWithSomethingUnread()
        {
            link.InboxUnread = 0;
            link.SupportUnread = 2;
            Assert.That(screen.Open().Tab, Is.EqualTo(InboxPage.SUPPORT));
            link.InboxUnread = 1;
            Assert.That(screen.Open().Tab, Is.EqualTo(InboxPage.INBOX), "both: INBOX first");
            Assert.That(screen.Open(InboxPage.SUPPORT).Tab, Is.EqualTo(InboxPage.SUPPORT), "as asked for");
        }

        [Test]
        public void WhileTheInboxIsSwitchedOffItHasNoTab()
        {
            link.InboxUnread = -1;
            screen.Open(InboxPage.INBOX);
            Assert.That(screen.Page.Tab, Is.EqualTo(InboxPage.SUPPORT));
            Assert.That(screen.Shows("InboxTab"), Is.False);
            Assert.That(screen.Shows("SupportTab"), Is.True);
            Assert.That(link.NotesAsked, Is.Zero);
        }

        /// <summary>The lobby's poll did not know it yet: the server's answer to the page takes the tab away.</summary>
        [Test]
        public void SwitchedOffWhileItIsOpenTheTabGoes()
        {
            link.NotesSaid = NoNotes("off", 404);
            screen.Open(InboxPage.INBOX);
            Assert.That(screen.Page.Tab, Is.EqualTo(InboxPage.SUPPORT));
            link.InboxUnread = 0;
            link.NotesSaid = SomeNotes();
            screen.Open(InboxPage.INBOX);
            link.InboxUnread = -1;
            screen.Page.Follow();
            Assert.That(screen.Page.Tab, Is.EqualTo(InboxPage.SUPPORT));
            Assert.That(screen.Shows("InboxTab"), Is.False);
        }

        [Test]
        public void EachTabHasItsRedCount()
        {
            link.InboxUnread = 10;
            link.SupportUnread = 1;
            link.Hold = true;
            screen.Open();
            Label a = screen.Find("InboxTab").Q<Label>("UnreadBadge"), b = screen.Find("SupportTab").Q<Label>("UnreadBadge");
            Assert.That(a.text, Is.EqualTo("9+"));
            Assert.That(b.text, Is.EqualTo("1"));
            foreach (Label l in new[] { a, b })
            {
                Assert.That(UiLayout.IsVisible(l), Is.True);
                Assert.That(l.parent.worldBound.Contains(l.worldBound.min) && l.parent.worldBound.Contains(l.worldBound.max), Is.True, "in its tab");
            }
            link.SupportUnread = 0;
            screen.Page.Follow();
            Assert.That(UiLayout.IsVisible(b), Is.False);
        }

        [Test]
        public void FollowingTheCountsAllocatesNothing()
        {
            link.InboxUnread = 3;
            screen.Open();
            QuietFrame.AllocatesNothing(() => screen.Page.Follow(), "the page's look at the counts");
        }

        // ------------------------------------------------------------------ SUPPORT's first page

        [Test]
        public void WhileSupportIsSwitchedOffItSaysThatItOpensSoon()
        {
            link.SupportUnread = -1;
            link.ListSaid = NoList("off", 404);
            screen.Open(InboxPage.SUPPORT);
            Assert.That(screen.Text("EmptyText"), Is.EqualTo("SUPPORT OPENS SOON."));
            Assert.That(screen.Text("EmptySub"), Is.EqualTo("Then you can write to us here and read our answer."));
            Assert.That(screen.Find("EmptyLink"), Is.Null, "nothing to try again");
            Assert.That(screen.Find("SupportTopic_payment"), Is.Null);
            AssertComplaintsFoot();
        }

        /// <summary>The test-world build with money: nobody answers there, so the page says whom to tell when coins do not come.</summary>
        [Test]
        public void ATestAppWithMoneySaysWhomToTell()
        {
            link.SupportUnread = -1;
            link.ListSaid = NoList("off", 404);
            CoinsTexts.TestMoney = true;
            try
            {
                screen.Open(InboxPage.SUPPORT);
                Assert.That(screen.Text("EmptyText"), Is.EqualTo("TEST APP: TELL THE PERSON WHO GAVE YOU THE APP."));
                Assert.That(screen.Text("EmptySub"), Is.EqualTo("Did you pay? Keep the UTR number."));
                AssertComplaintsFoot();
            }
            finally
            {
                CoinsTexts.TestMoney = false;
            }
        }

        /// <summary>The foot of SUPPORT says who answers complaints, as the PRIVACY POLICY names him; it lies inside the page and below
        /// everything else of it. Its words: SupportRules.Complaints.</summary>
        void AssertComplaintsFoot()
        {
            var foot = (Label)screen.Find("SupportComplaints");
            Assert.That(foot, Is.Not.Null, "the foot");
            Assert.That(foot.text, Is.EqualTo(SupportRules.Complaints(Login.Officer(), CoinsTexts.CONTACT)));
            Assert.That(foot.text, Does.StartWith("COMPLAINTS: ").And.Contain(", GRIEVANCE OFFICER"));
            Rect page = screen.Modal.worldBound, at = foot.worldBound;
            Assert.That(at.xMin >= page.xMin && at.xMax <= page.xMax + 0.6f, Is.True, "in the page: " + at);
            var above = (VisualElement)screen.Find("EmptyText") ?? screen.Find("SupportTopic_other");
            Assert.That(at.yMin, Is.GreaterThanOrEqualTo(above.worldBound.yMax - 0.6f), "under the rest");
        }

        [TestCase("blocked", "THIS ACCOUNT IS BLOCKED.")]
        [TestCase("closed", CoinsTexts.MOVED_TEXT)]
        public void AnAccountThatCannotWriteIsToldWhy(string err, string says)
        {
            link.ListSaid = NoList(err, 403);
            screen.Open(InboxPage.SUPPORT);
            Assert.That(screen.Text("EmptyText"), Is.EqualTo(says));
            Assert.That(screen.Find("SupportTopic_other"), Is.Null);
            AssertComplaintsFoot();
        }

        [Test]
        public void TheEightTopicsStandUnderMyQuestions()
        {
            link.ListSaid = ListOf(5, Ticket(3, "bug", "open", false, "", Me(NOW - HOUR, "I fell through the floor.")));
            screen.Open(InboxPage.SUPPORT);
            Assert.That(screen.Text("PageTitle"), Is.EqualTo("SUPPORT"));
            Assert.That(screen.Texts("TopicWords"), Is.EqualTo(new[] { "PAYMENT", "WITHDRAWAL", "PAID ROOM", "ACCOUNT", "BUG", "MY DATA & PRIVACY", "IDEA", "SOMETHING ELSE" }));
            Assert.That(screen.Find("SupportRow_3").worldBound.yMax, Is.LessThan(screen.Find("SupportTopic_payment").worldBound.y));
            Assert.That(Heads(), Is.EqualTo(new[] { "MY QUESTIONS", "HOW CAN WE HELP?" }));
            AssertComplaintsFoot();
        }

        [Test]
        public void WithoutAQuestionYetTheTopicsStandAlone()
        {
            screen.Open(InboxPage.SUPPORT);
            Assert.That(Heads(), Is.EqualTo(new[] { "HOW CAN WE HELP?" }));
        }

        List<string> Heads() => screen.Modal.Query<Label>().ToList().Select(l => l.text).Where(t => t == SupportRules.MINE || t == SupportRules.TOPICS_HEAD).ToList();

        /// <summary>The owner's rule: a money part that is switched off is hidden. But a player who bought, withdrew or played for
        /// coins before can ask about it at any time.</summary>
        [Test]
        public void WhileMoneyIsHiddenItsTopicsAreThereOnlyForAPlayerWhoHasSomethingOfIt()
        {
            link.MoneyShown = false;
            screen.Open(InboxPage.SUPPORT);
            string[] free = { "ACCOUNT", "BUG", "MY DATA & PRIVACY", "IDEA", "SOMETHING ELSE" };
            Assert.That(screen.Texts("TopicWords"), Is.EqualTo(free));
            Assert.That(screen.Find("SupportTopic_other").worldBound.width, Is.EqualTo(screen.Find("SupportTopic_account").worldBound.width).Within(1f),
                "a last row that is not full has tiles like the others");
            Assert.That(link.MoneyAsked, Is.EqualTo(1));
            link.Tx = SomeMoney();
            screen.Open(InboxPage.SUPPORT);
            Assert.That(screen.Texts("TopicWords"), Is.EqualTo(new[] { "PAYMENT", "WITHDRAWAL", "PAID ROOM" }.Concat(free)));
            link.MoneyShown = true;
            link.MoneyAsked = 0;
            screen.Open(InboxPage.SUPPORT);
            Assert.That(link.MoneyAsked, Is.Zero, "while money shows nothing is asked for before a topic is open");
        }

        [Test]
        public void MyQuestionsShowTheirStateInWords_TheNewestChangeFirst()
        {
            link.SupportUnread = 1;
            link.ListSaid = ListOf(3,
                Ticket(6, "privacy", "closed", false, "", Me(NOW - 9 * DAY, "What do you keep?"), Team(NOW - 8 * DAY, "Your ID.")),
                Ticket(8, "bug", "open", false, "", Me(NOW - 3 * HOUR, "I fell\nthrough the floor.")),
                Ticket(9, "payment", "answered", true, ORDER, Me(NOW - 5 * HOUR, "No coins came."), Team(NOW - HOUR, "They are there now.")));
            screen.Open(InboxPage.SUPPORT);
            Assert.That(screen.Texts("SupportTopic"), Is.EqualTo(new[] { "PAYMENT", "BUG", "MY DATA & PRIVACY" }));
            Assert.That(screen.Texts("SupportState"), Is.EqualTo(new[] { "ANSWERED", "WAITING FOR US", "CLOSED" }));
            Assert.That(screen.Texts("SupportLast"), Is.EqualTo(new[] { "THE TEAM: They are there now.", "YOU: I fell through the floor.", "THE TEAM: Your ID." }));
            Assert.That(screen.Texts("SupportWhen"), Is.EqualTo(new[] { "TODAY, 6:05 PM", "TODAY, 4:05 PM", "7 DEC, 7:05 PM" }));
            Assert.That(screen.Find("SupportRow_9").Q("SupportNew"), Is.Not.Null);
            Assert.That(screen.Find("SupportRow_8").Q("SupportNew"), Is.Null);
            UiKitTests.AssertColor(InboxDraw.StateColor("answered"), CoinsDraw.GREEN, "ANSWERED: green");
            UiKitTests.AssertColor(InboxDraw.StateColor("open"), UiKit.ACCENT_LINE, "WAITING FOR US: light teal");
            UiKitTests.AssertColor(InboxDraw.StateColor("closed"), UiKit.TEXT_DIM, "CLOSED: grey");
            Assert.That(link.Read, Is.Empty, "an answer is read when its talk is opened, not in the list");
        }

        [Test]
        public void ThreeQuestionsShow_TheRestAfterShowAll()
        {
            var many = new List<WolfArena.Core.GDict>();
            for (int i = 1; i <= 5; i++)
                many.Add(Ticket(i, "bug", "closed", false, "", Me(NOW - i * DAY, "One of my questions.")));
            link.ListSaid = ListOf(5, many.ToArray());
            screen.Open(InboxPage.SUPPORT);
            Assert.That(screen.Texts("SupportTopic").Count, Is.EqualTo(3));
            Assert.That(screen.Modal.Q<UiButton>("SupportAll").text + (UiKit.Child(screen.Modal.Q<UiButton>("SupportAll"), "Caption") as Label)?.text, Does.Contain("SHOW ALL 5"));
            screen.Tap("SupportAll");
            Assert.That(screen.Texts("SupportTopic").Count, Is.EqualTo(5));
            Assert.That(screen.Find("SupportAll"), Is.Null);
        }

        /// <summary>The questions could not be read: the topics still help, and he can write (a message says itself whether it
        /// went).</summary>
        [Test]
        public void WithoutANetTheTopicsStayAndTryAgainAsksAgain()
        {
            link.ListSaid = NoList("net", 0);
            screen.Open(InboxPage.SUPPORT);
            Assert.That(screen.Text("PageLine"), Is.EqualTo("NO INTERNET: YOUR QUESTIONS COULD NOT BE LOADED."));
            Assert.That(screen.Texts("TopicWords").Count, Is.EqualTo(8));
            link.ListSaid = ListOf(5, Ticket(3, "bug", "open", false, "", Me(NOW - HOUR, "I fell through the floor.")));
            screen.Tap("SupportAgain");
            Assert.That(link.ListAsked, Is.EqualTo(2));
            Assert.That(screen.Find("PageLine"), Is.Null);
            Assert.That(screen.Find("SupportRow_3"), Is.Not.Null);
        }

        // ------------------------------------------------------------------ a topic

        /// <summary>Each topic says first what helps at once, and what goes along with the words.</summary>
        [Test]
        public void ATopicSaysWhatHelpsAtOnce()
        {
            foreach (KeyValuePair<string, string> t in SupportRules.TOPICS)
            {
                screen.Open(InboxPage.SUPPORT);
                screen.Tap("SupportTopic_" + t.Key);
                Assert.That(screen.Page.At, Is.EqualTo(t.Key));
                Assert.That(screen.Texts("SupportHelpLine"), Is.EqualTo(SupportRules.HelpOf(t.Key)), t.Key);
                Assert.That(screen.Texts("SupportHelpLine").Count, Is.InRange(2, 3), t.Key);
                Assert.That(screen.Find("SupportWordsHead").Q<Label>().text, Is.EqualTo(SupportRules.WordsHeadOf(t.Key)), t.Key + ": the box asks for what it is about");
                Assert.That(screen.Text("SupportAlong"), Is.EqualTo("We also get your player ID, the game's version and your phone's model. An AI assistant helps us answer."), t.Key);
                Assert.That(screen.Find("SupportPicks") != null, Is.EqualTo(t.Key == "payment" || t.Key == "withdraw" || t.Key == "room"), t.Key + ": a list to pick from");
            }
        }

        [Test]
        public void OneOfHisOwnOrdersCanBePicked_ASecondTapLetsItGo()
        {
            link.Tx = SomeMoney();
            InboxWrite write = screen.Form("payment");
            Assert.That(screen.Texts("SupportPickTitle"), Is.EqualTo(new[] { "₹50 FOR 50 COINS", "₹10 FOR 10 COINS" }));
            Assert.That(write.Pick, Is.EqualTo(""), "none is fine too");
            screen.Tap("SupportPick_1");
            Assert.That(write.Pick, Is.EqualTo(ORDER2));
            AssertPicked(1);
            screen.Tap("SupportPick_0");
            Assert.That(write.Pick, Is.EqualTo(ORDER));
            AssertPicked(0);
            screen.Tap("SupportPick_0");
            Assert.That(write.Pick, Is.EqualTo(""));
            AssertPicked(-1);
            // what he picked is still picked when he comes back
            screen.Tap("SupportPick_1");
            screen.Page.Back();
            screen.Tap("SupportTopic_payment");
            Assert.That(screen.Page.Write.Pick, Is.EqualTo(ORDER2));
            AssertPicked(1);
        }

        void AssertPicked(int row)
        {
            for (int i = 0; i < 2; i++)
            {
                var box = (StyleBoxFlat)screen.Modal.Q<UiButton>("SupportPick_" + i).GetThemeStylebox("normal");
                Assert.That(box.BorderWidthTop > 0, Is.EqualTo(i == row), "row " + i + " has the picked one's frame");
            }
        }

        [TestCase("withdraw", "100 DIAMONDS", WITHDRAWAL)]
        [TestCase("room", "NIGHT ROOM", ROOM)]
        public void SoCanAWithdrawalAndAPaidRoom(string topic, string title, string id)
        {
            link.Tx = SomeMoney();
            InboxWrite write = screen.Form(topic);
            Assert.That(screen.Texts("SupportPickTitle"), Is.EqualTo(new[] { title }));
            screen.Tap("SupportPick_0");
            Assert.That(write.Pick, Is.EqualTo(id));
        }

        [Test]
        public void ThePicksLoad_AndNoneIsSaidInWords()
        {
            link.Hold = true;
            screen.Open(InboxPage.SUPPORT);
            link.ListDone(ListOf(5));
            screen.Page.ShowForm("payment");
            Assert.That(screen.Text("SupportPickLine"), Is.EqualTo("LOADING..."));
            link.MoneyDone(new List<object>());
            Assert.That(screen.Text("SupportPickLine"), Is.EqualTo("No orders on this account."));
        }

        /// <summary>TRANSACTIONS could not be read: the list says that, not that he has none. An order this phone itself began is there
        /// all the same.</summary>
        [Test]
        public void AListToPickFromThatCouldNotBeReadSaysSo()
        {
            link.TxRead = false;
            screen.Form("payment");
            Assert.That(screen.Text("SupportPickLine"), Is.EqualTo("The list could not be loaded. You can write to us without it."));
            link.Tx = SomeMoney();
            screen.Form("payment");
            Assert.That(screen.Texts("SupportPickTitle").Count, Is.EqualTo(2));
            Assert.That(screen.Text("SupportPickLine"), Is.EqualTo("The rest of the list could not be loaded."));
            link.TxRead = true;
            screen.Page.Back();
            screen.Tap("SupportTopic_payment");
            Assert.That(screen.Find("SupportPickLine"), Is.Null, "the topic opened again asks again");
        }

        /// <summary>While money is hidden its topics are there for a player who has something of it: also when that is known only at a
        /// second try.</summary>
        [Test]
        public void WhileMoneyIsHiddenTryAgainAlsoAsksWhatHeHas()
        {
            link.MoneyShown = false;
            link.TxRead = false;
            link.ListSaid = NoList("net", 0);
            screen.Open(InboxPage.SUPPORT);
            Assert.That(screen.Find("SupportTopic_payment"), Is.Null);
            Assert.That(link.MoneyAsked, Is.EqualTo(1), "asked once, not again and again");
            link.TxRead = true;
            link.Tx = SomeMoney();
            link.ListSaid = ListOf(5);
            screen.Tap("SupportAgain");
            Assert.That(screen.Find("SupportTopic_payment"), Is.Not.Null);
        }

        // ------------------------------------------------------------------ back, and answers that come late

        [Test]
        public void BackGoesToTheFirstPageThenCloses()
        {
            screen.Open(InboxPage.SUPPORT);
            screen.Tap("SupportTopic_idea");
            Assert.That(screen.Page.At, Is.EqualTo("idea"));
            screen.Lobby.GoBack();                          // Android's back
            Assert.That(screen.Page.At, Is.EqualTo(""));
            Assert.That(screen.Find("SupportTopic_idea"), Is.Not.Null);
            Assert.That(InboxPage.Of(screen.Lobby), Is.SameAs(screen.Page));
            screen.Lobby.GoBack();
            Assert.That(screen.Modal, Is.Null);
            Assert.That(InboxPage.Of(screen.Lobby), Is.Null);
        }

        [Test]
        public void AnAnswerThatComesAfterThePageWasClosedChangesNothing()
        {
            link.Hold = true;
            screen.Open(InboxPage.INBOX);
            screen.Page.Show(InboxPage.SUPPORT);
            screen.Page.ShowForm("payment");
            screen.Lobby.Dialogs.CloseModal();
            screen.Lobby.Dialogs.Notice("DUEL", "x");
            VisualElement other = screen.Modal;
            link.NotesDone(SomeNotes());
            link.ListDone(ListOf(5));
            link.MoneyDone(SomeMoney());
            Assert.That(screen.Modal, Is.SameAs(other));
            Assert.That(link.Read, Is.Empty, "what was not shown is not read");
        }

        /// <summary>The lobby went (a match begins) with the page still open on it: nobody sees what comes then.</summary>
        [Test]
        public void WhatComesAfterTheLobbyWentIsNotRead()
        {
            link.Hold = true;
            screen.Open(InboxPage.INBOX);
            screen.Lobby.RemoveFromHierarchy();
            link.NotesDone(SomeNotes());
            Assert.That(link.Read, Is.Empty);
        }
    }
}
