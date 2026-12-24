// tests only: Assets/WolfArena/Tests/UI/InboxTalkTests.cs (EditMode, WolfArena.UI.Tests).
// A question's talk (new in Unity, OWNER CHANGE 23 Dec): the player's messages on the right, the team's on the left, the oldest
// first and the newest in sight; opening it reads its answer; a reply box while it is not closed, and ASK A NEW ONE after.
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Server;
using static WolfArena.UI.Tests.FakeInboxLink;

namespace WolfArena.UI.Tests
{
    public sealed class InboxTalkTests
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

        static GDict Answered(bool unread = true) => Ticket(9, "payment", "answered", unread, ORDER,
            Me(NOW - 5 * HOUR, "No coins came."), Team(NOW - 4 * HOUR, "Which UTR number?"), Me(NOW - 2 * HOUR, "UTR 123456789012\n\nPlease check."), Team(NOW - HOUR, "They are there now."));

        [Test]
        public void TheTalkShowsWhoSaidWhatAndWhen_TheOldestFirst()
        {
            link.ListSaid = ListOf(4, Answered());
            screen.Talk(9);
            Assert.That(screen.Page.At, Is.EqualTo("#9"));
            Assert.That(screen.Text("SupportTopic"), Is.EqualTo("PAYMENT"));
            Assert.That(screen.Text("SupportState"), Is.EqualTo("ANSWERED"));
            Assert.That(screen.Text("SupportRef"), Is.EqualTo("ORDER WA01...4567"));
            Assert.That(screen.Text("SupportNumber"), Is.EqualTo("QUESTION 9"), "its number, to name it by: the server's own");
            Assert.That(screen.Texts("SupportMsgWords"), Is.EqualTo(new[] { "No coins came.", "Which UTR number?", "UTR 123456789012\n\nPlease check.", "They are there now." }));
            string[] who = { "YOU", "THE TEAM", "YOU", "THE TEAM" }, when = { "TODAY, 2:05 PM", "TODAY, 3:05 PM", "TODAY, 5:05 PM", "TODAY, 6:05 PM" };
            Rect list = screen.Find("SupportTalkRowsScroll").worldBound;
            for (int i = 0; i < 4; i++)
            {
                VisualElement m = screen.Find("SupportMsg_" + i);
                List<string> all = m.Query<Label>().ToList().Select(l => l.text).ToList();
                Assert.That(all[0], Is.EqualTo(who[i]));
                Assert.That(all[1], Is.EqualTo(when[i]));
                Rect words = m.Q("SupportMsgWords").worldBound;
                if (i % 2 == 0)
                    Assert.That(words.xMax, Is.GreaterThan(list.xMax - 60f), "his own at the right");
                else
                    Assert.That(words.x, Is.LessThan(list.x + 60f), "the team's at the left");
            }
        }

        /// <summary>What was typed is text: no markup of UI Toolkit's is read in it, its line breaks stay.</summary>
        [Test]
        public void TheWordsAreShownAsTheyWereTyped()
        {
            link.ListSaid = ListOf(4, Ticket(2, "bug", "open", false, "", Me(NOW - HOUR, "<b>bold</b> <size=99>x\nnext line")));
            screen.Talk(2);
            var words = screen.Modal.Q<Label>("SupportMsgWords");
            Assert.That(words.text, Is.EqualTo("<b>bold</b> <size=99>x\nnext line"));
            Assert.That(words.enableRichText, Is.False);
            Assert.That(words.style.whiteSpace.value, Is.EqualTo(WhiteSpace.PreWrap));
            Assert.That(words.worldBound.height, Is.GreaterThan(36f), "two lines");
            screen.Page.Back();
            Assert.That(screen.Modal.Q<Label>("SupportLast").enableRichText, Is.False);
        }

        /// <summary>A long message wraps inside its bubble, which never gets wider than BUBBLE_W.</summary>
        [Test]
        public void ALongMessageWrapsInItsBubble()
        {
            link.ListSaid = ListOf(4, Ticket(2, "bug", "open", false, "", Me(NOW - HOUR, new string('W', 500)), Me(NOW - MIN, string.Concat(Enumerable.Repeat("words and ", 50)))));
            screen.Talk(2);
            for (int i = 0; i < 2; i++)
            {
                Rect r = screen.Find("SupportMsg_" + i).Q("SupportMsgWords").worldBound;
                Assert.That(r.width, Is.LessThanOrEqualTo(InboxPage.BUBBLE_W + 1f));
                Assert.That(r.height, Is.GreaterThan(100f));
            }
        }

        [Test]
        public void OpeningItReadsTheAnswer_UpToTheNewestShown()
        {
            link.SupportUnread = 1;
            link.ListSaid = ListOf(4, Answered());
            screen.Talk(9);
            Assert.That(link.Read, Is.EqualTo(new[] { "answers 9 " + GStr.Format("%d", NOW - HOUR) }));
            screen.Page.Follow();
            Assert.That(UiLayout.IsVisible(screen.Find("SupportTab").Q("UnreadBadge")), Is.False);
            screen.Page.Back();
            Assert.That(screen.Find("SupportRow_9").Q("SupportNew"), Is.Null, "no longer NEW");
            screen.Tap("SupportRow_9");
            Assert.That(link.Read.Count, Is.EqualTo(1), "read once");
        }

        /// <summary>The team can answer and close in one step: NEW and the count follow the answer, not the state, and a closed
        /// question's answer is read by opening it too.</summary>
        [Test]
        public void AnAnswerThatClosedTheQuestionIsNewUntilItIsRead()
        {
            link.SupportUnread = 1;
            link.ListSaid = ListOf(4, Ticket(9, "account", "closed", true, "", Me(NOW - DAY, "Where is my code?"), Team(NOW - HOUR, "COINS, RESTORE COINS.")));
            screen.Open(InboxPage.SUPPORT);
            Assert.That(screen.Find("SupportRow_9").Q("SupportNew"), Is.Not.Null);
            Assert.That(screen.Text("SupportState"), Is.EqualTo("CLOSED"));
            screen.Tap("SupportRow_9");
            Assert.That(screen.Texts("SupportMsgWords").Last(), Is.EqualTo("COINS, RESTORE COINS."));
            Assert.That(link.Read, Is.EqualTo(new[] { "answers 9 " + GStr.Format("%d", NOW - HOUR) }));
        }

        /// <summary>An answer of the team can be longer than what a player may write, in several paragraphs: all of it is
        /// there.</summary>
        [Test]
        public void ALongAnswerIsShownWhole()
        {
            string part = string.Concat(Enumerable.Repeat("words of the team ", 14)).Trim(), answer = part + "\n\n" + part + "\n\n" + part;
            Assert.That(answer.Length, Is.GreaterThan(SupportRules.WORDS_MAX));
            link.ListSaid = ListOf(4, Ticket(9, "bug", "answered", false, "", Me(NOW - DAY, "I fell through the floor."), Team(NOW - HOUR, answer)));
            screen.Talk(9);
            Assert.That(screen.Texts("SupportMsgWords").Last(), Is.EqualTo(answer));
            var words = screen.Find("SupportMsg_1").Q<Label>("SupportMsgWords");
            Assert.That(words.worldBound.height, Is.GreaterThan(8 * 18f), "its lines and the empty ones between them");
            Assert.That(words.parent.worldBound.yMax, Is.GreaterThanOrEqualTo(words.worldBound.yMax), "its bubble grew with it");
        }

        /// <summary>An answer that comes while the talk is open is shown and read there; what he is typing stays.</summary>
        [Test]
        public void AnAnswerThatComesWhileItIsOpenIsShown()
        {
            GDict[] first = { Me(NOW - 5 * HOUR, "No coins came.") };
            link.ListSaid = ListOf(4, Ticket(9, "payment", "open", false, ORDER, first));
            screen.Talk(9);
            screen.Type("One more thing");
            link.ListSaid = ListOf(4, Ticket(9, "payment", "answered", true, ORDER, first[0], Team(NOW, "They are there now.")));
            link.SupportUnread = 1;
            screen.Page.Follow();
            Assert.That(screen.Texts("SupportMsgWords"), Is.EqualTo(new[] { "No coins came.", "They are there now." }));
            Assert.That(screen.Text("SupportState"), Is.EqualTo("ANSWERED"));
            Assert.That(link.Read, Is.EqualTo(new[] { "answers 9 " + GStr.Format("%d", NOW) }));
            Assert.That(screen.Page.Write.Words.Text, Is.EqualTo("One more thing"));
        }

        [Test]
        public void AReplyGoesIntoTheQuestion_AndWaitsForTheTeamAgain()
        {
            link.ListSaid = ListOf(4, Answered(false));
            link.SentSaid = SentOk(9, 3);
            InboxWrite write = screen.Talk(9);
            Assert.That(write.Words.PlaceholderText, Is.EqualTo("Write to us"));
            screen.Type("Thank you, they came.");
            link.Hold = false;
            link.ListSaid = ListOf(3, Ticket(9, "payment", "open", false, ORDER, Me(NOW - 5 * HOUR, "No coins came."), Team(NOW - HOUR, "They are there now."), Me(NOW, "Thank you, they came.")));
            screen.Tap("SupportSend");
            Assert.That(link.Sent, Is.EqualTo(new[] { "9|payment||Thank you, they came." }), "no new question, and what it is about is known");
            Assert.That(screen.Texts("SupportMsgWords").Last(), Is.EqualTo("Thank you, they came."));
            Assert.That(screen.Text("SupportState"), Is.EqualTo("WAITING FOR US"));
            Assert.That(screen.Text("SupportLine"), Is.EqualTo("WE GOT IT. THE ANSWER COMES HERE WITHIN 7 DAYS."));
            Assert.That(screen.Page.Write.Words.Text, Is.EqualTo(""));
        }

        [Test]
        public void AClosedQuestionHasNoBox_ButANewOneCanBeAsked()
        {
            link.ListSaid = ListOf(4, Ticket(7, "room", "closed", false, ROOM, Me(NOW - 2 * DAY, "Is my fee back?"), Team(NOW - DAY, "Yes, it is.")));
            Assert.That(screen.Talk(7), Is.Null, "nowhere to write");
            Assert.That(screen.Find("SupportWords"), Is.Null);
            Assert.That(screen.Text("SupportClosedLine"), Is.EqualTo("THIS QUESTION IS CLOSED."));
            Assert.That(screen.Text("SupportKeep"), Is.EqualTo("A closed question is deleted after 90 days."));
            screen.Tap("SupportAskNew");
            Assert.That(screen.Page.At, Is.EqualTo("room"), "a new one of the same topic");
            Assert.That(screen.Page.Write.Words.Text, Is.EqualTo(""));
        }

        /// <summary>The question was closed while he typed: the server says so, and his words go on into the new one, about the same
        /// thing.</summary>
        [Test]
        public void ClosedWhileHeTyped_HisWordsGoOnIntoANewQuestion()
        {
            link.Tx = SomeMoney();
            link.ListSaid = ListOf(4, Answered(false));
            link.SentSaid = NotSent("support_closed", 409);
            screen.Talk(9);
            screen.Type("Now they are gone again.");
            link.ListSaid = ListOf(4, Ticket(9, "payment", "closed", false, ORDER, Me(NOW - 5 * HOUR, "No coins came."), Team(NOW - HOUR, "They are there now.")));
            screen.Tap("SupportSend");
            Assert.That(screen.Text("SupportState"), Is.EqualTo("CLOSED"));
            Assert.That(screen.Page.Write, Is.Null);
            screen.Tap("SupportAskNew");
            Assert.That(screen.Page.At, Is.EqualTo("payment"));
            Assert.That(screen.Page.Write.Words.Text, Is.EqualTo("Now they are gone again."));
            Assert.That(screen.Page.Write.Pick, Is.EqualTo(ORDER));
            link.SentSaid = SentOk(10, 3);
            screen.Tap("SupportSend");
            Assert.That(link.Sent.Last(), Is.EqualTo("0|payment|" + ORDER + "|Now they are gone again."));
        }

        /// <summary>The question is not there any more (the server deleted it): back to the first page, his words wait in its
        /// topic.</summary>
        [Test]
        public void AQuestionThatIsGoneTakesHimBackWithoutLosingHisWords()
        {
            link.ListSaid = ListOf(4, Answered(false));
            screen.Talk(9);
            screen.Type("Now they are gone again.");
            link.ListSaid = ListOf(4);
            link.SupportUnread = 1;
            screen.Page.Follow();
            Assert.That(screen.Page.At, Is.EqualTo(""));
            Assert.That(screen.Find("SupportRow_9"), Is.Null);
            Assert.That(screen.Form("payment").Words.Text, Is.EqualTo("Now they are gone again."));
        }

        /// <summary>The newest message is in sight when a long talk opens.</summary>
        [Test]
        public void ALongTalkOpensAtItsEnd()
        {
            var msgs = new GDict[20];
            for (int i = 0; i < 20; i++)
                msgs[i] = i % 2 == 0 ? Me(NOW - (40 - i) * MIN, "Question number " + i + ".") : Team(NOW - (40 - i) * MIN, "Answer number " + i + ".");
            link.ListSaid = ListOf(4, Ticket(2, "other", "answered", false, "", msgs));
            screen.Talk(2);
            var scroll = screen.Modal.Q<UiScroll>("SupportTalkRowsScroll");
            scroll.ScrollVertical = 1e9f;       // (the page does so for three frames; a test's panel runs no scheduler)
            screen.Settle();
            Rect view = scroll.worldBound, last = screen.Find("SupportMsg_19").worldBound;
            Assert.That(last.yMax, Is.LessThanOrEqualTo(view.yMax + 1f));
            Assert.That(last.y, Is.GreaterThan(view.y));
            Assert.That(screen.Find("SupportMsg_0").worldBound.yMax, Is.LessThan(view.y), "the oldest is scrolled away");
        }
    }
}
