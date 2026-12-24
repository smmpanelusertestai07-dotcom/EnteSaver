// tests only: Assets/WolfArena/Tests/UI/InboxLayoutTests.cs (EditMode, WolfArena.UI.Tests).
// Where the parts of the page INBOX and SUPPORT stand: on a 16:9, a 20:9 (also beside a camera cutout) and a 4:3 screen nothing
// that is tapped lies over anything else that is or outside the screen, all of it is big enough for a finger, and what the page
// says stands in its place. The pages are laid out for real, on a panel. (Every text of them: PageTextTests, by EveryPage.)
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Server;
using static WolfArena.UI.Tests.FakeInboxLink;

namespace WolfArena.UI.Tests
{
    public sealed class InboxLayoutTests
    {
        const float NEAR = 0.6f;            // (UI Toolkit rounds a place to the pixel)

        InboxScreen screen;

        [TearDown]
        public void TearDown() => screen?.Dispose();

        /// width, height, the cutout's margin at the left and at the right.
        static readonly object[] SCREENS =
        {
            new object[] { 1280, 720, 0f, 0f }, new object[] { 1600, 720, 0f, 0f }, new object[] { 1600, 720, 58f, 0f },
            new object[] { 1600, 720, 0f, 58f }, new object[] { 1280, 960, 0f, 0f },
        };

        static bool Seen(VisualElement e)
        {
            for (; e != null; e = e.hierarchy.parent)
                if (!UiLayout.IsVisible(e))
                    return false;
            return true;
        }

        /// Everything on the page that is tapped: on the screen (beside the cutout), 56 px each way, none over another. A list's
        /// rows are looked at where they are in its view.
        void AssertTaps(string page, int w, int h, float left, float right, int least)
        {
            VisualElement root = screen.Modal;
            var all = new List<(string name, Rect at)>();
            root.Query<VisualElement>().Where(e => (e is UiButton || e is UiLineEdit) && Seen(e)).ForEach(e =>
            {
                Rect r = e.worldBound;
                var list = e.GetFirstAncestorOfType<UiScroll>();
                if (list != null && (r.yMax > list.worldBound.yMax + NEAR || r.y < list.worldBound.y - NEAR))
                    return;                 // (scrolled away)
                all.Add((page + ": " + e.name, r));
            });
            Assert.That(all.Count, Is.GreaterThanOrEqualTo(least), page);
            var place = Rect.MinMaxRect(left - NEAR, -NEAR, w - right + NEAR, h + NEAR);
            for (int i = 0; i < all.Count; i++)
            {
                Rect r = all[i].at;
                Assert.That(place.Contains(r.min) && place.Contains(r.max), Is.True, all[i].name + " " + r + " is on the screen");
                Assert.That(r.width >= UiKit.TOUCH_MIN - NEAR && r.height >= UiKit.TOUCH_MIN - NEAR, Is.True, all[i].name + " " + r + " is big enough for a finger");
                for (int k = i + 1; k < all.Count; k++)
                {
                    Rect o = all[k].at;
                    float over = Mathf.Min(r.xMax, o.xMax) - Mathf.Max(r.xMin, o.xMin), down = Mathf.Min(r.yMax, o.yMax) - Mathf.Max(r.yMin, o.yMin);
                    Assert.That(over > NEAR && down > NEAR, Is.False, all[i].name + " " + r + " and " + all[k].name + " " + o + " do not lie over each other");
                }
            }
        }

        [TestCaseSource(nameof(SCREENS))]
        public void EveryPageOfItStandsClear(int w, int h, float left, float right)
        {
            screen = new InboxScreen(w, h);
            FakeInboxLink link = screen.Link;
            UiKit.MarginsForTest = new Vector2(left, right);
            link.InboxUnread = 3;
            link.SupportUnread = 1;
            link.Tx = SomeMoney();
            link.NotesSaid = NotesOf(2, 0, Note("n2", "Withdrawal paid", "100 diamonds.", "tx", NOW - HOUR, false), Note("n1", "Hello", "Welcome.", "", NOW - DAY));
            link.ListSaid = ListOf(3, Ticket(9, "payment", "answered", true, ORDER, Me(NOW - HOUR, "No coins came."), Team(NOW - MIN, "They are there.")),
                Ticket(7, "room", "closed", false, ROOM, Me(NOW - DAY, "Is my fee back?")));
            screen.Open(InboxPage.INBOX);
            AssertTaps("INBOX", w, h, left, right, 3);
            Rect row = screen.Find("InboxRow_0").worldBound;
            Assert.That(row.height, Is.GreaterThanOrEqualTo(UiKit.TOUCH_MIN), "a message is a tap too");
            Assert.That(row.xMax, Is.LessThanOrEqualTo(w - right));
            screen.Tap("SupportTab");
            AssertTaps("SUPPORT", w, h, left, right, 3 + 2 + 8);
            screen.Tap("SupportTopic_payment");
            AssertTaps("a topic", w, h, left, right, 3 + 2 + 2);
            Assert.That(screen.Find("SupportWrite").worldBound.x, Is.GreaterThan(screen.Find("SupportAbout").worldBound.xMax), "the box beside what helps");
            screen.Page.Back();
            screen.Tap("SupportRow_9");
            AssertTaps("a talk", w, h, left, right, 3 + 2);
            Assert.That(screen.Find("SupportWrite").worldBound.y, Is.GreaterThanOrEqualTo(screen.Find("SupportTalkRowsScroll").worldBound.yMax));
            Assert.That(screen.Find("SupportAlong").worldBound.yMax, Is.LessThanOrEqualTo(h));
            screen.Page.Back();
            screen.Tap("SupportRow_7");
            AssertTaps("a closed talk", w, h, left, right, 3 + 1);
        }

        /// <summary>A message he has read starts where one he has not does.</summary>
        [Test]
        public void ReadAndUnreadMessagesStandInOneLine()
        {
            screen = new InboxScreen();
            screen.Link.NotesSaid = NotesOf(2, 0, Note("n2", "New one", "Text.", "", NOW - HOUR, false), Note("n1", "Old one", "Text.", "", NOW - DAY));
            screen.Open(InboxPage.INBOX);
            Rect a = screen.Find("InboxRow_0").Q("InboxTitle").worldBound, b = screen.Find("InboxRow_1").Q("InboxTitle").worldBound;
            Assert.That(a.x, Is.EqualTo(b.x).Within(NEAR));
        }

        /// <summary>The longest title and text the server sends, in the widest letters and without a space: NEW, the time and the arrow
        /// keep their places beside them.</summary>
        [TestCase(1280, 720)]
        [TestCase(1600, 720)]
        public void TheLongestHeadOfAQuestionStaysOnThePage(int w, int h)
        {
            screen = new InboxScreen(w, h);
            string longest = SupportRules.TOPICS[0].Key;
            foreach (KeyValuePair<string, string> t in SupportRules.TOPICS)
                if (SupportRules.TopicWord(t.Key).Length > SupportRules.TopicWord(longest).Length)
                    longest = t.Key;
            screen.Link.ListSaid = ListOf(3, Ticket(1234567, longest, "open", false, "WD0123456789ABCDEF", Me(NOW - HOUR, "Hello.")));
            screen.Talk(1234567);
            Rect head = screen.Find("SupportTalkHead").worldBound, about = screen.Find("SupportRef").worldBound, number = screen.Find("SupportNumber").worldBound;
            Assert.That(screen.Text("SupportNumber"), Is.EqualTo("QUESTION 1234567"));
            Assert.That(number.xMin, Is.GreaterThan(about.xMax), "beside what it is about");
            Assert.That(number.xMax, Is.LessThanOrEqualTo(head.xMax), "and on the page");
        }

        [TestCase(1280, 720)]
        [TestCase(1600, 720)]
        public void TheLongestMessageStaysInItsRow(int w, int h)
        {
            screen = new InboxScreen(w, h);
            screen.Link.NotesSaid = NotesOf(2, 0, Note("n2", new string('W', NotesRules.TITLE_MAX), new string('W', NotesRules.BODY_MAX), "tx", NOW - 400 * DAY, false));
            screen.Open(InboxPage.INBOX);
            VisualElement row = screen.Find("InboxRow_0");
            Rect all = row.worldBound, title = row.Q("InboxTitle").worldBound, mark = row.Q("InboxNew").worldBound, body = row.Q("InboxBody").worldBound, when = row.Q("InboxWhen").worldBound;
            Assert.That(mark.x, Is.GreaterThanOrEqualTo(title.xMax - NEAR), "NEW beside the title");
            Assert.That(mark.xMax, Is.LessThanOrEqualTo(when.x + NEAR), "and before the time");
            Assert.That(body.xMax, Is.LessThanOrEqualTo(when.x + NEAR), "the text too");
            Assert.That(body.yMax, Is.LessThanOrEqualTo(all.yMax + NEAR), "all its lines in the row");
            Assert.That(row.Q("Chevron").worldBound.xMax, Is.LessThanOrEqualTo(all.xMax + NEAR), "the arrow too");
            Assert.That(all.xMax, Is.LessThanOrEqualTo(w));
        }

        /// <summary>What a row says stands at its left (a button's own words stand in its middle).</summary>
        [Test]
        public void ARowsWordsStandAtItsLeft()
        {
            screen = new InboxScreen();
            screen.Link.Tx = SomeMoney();
            screen.Link.ListSaid = ListOf(3, Ticket(9, "payment", "answered", false, ORDER, Me(NOW - HOUR, "No."), Team(NOW - MIN, "Ok.")));
            screen.Open(InboxPage.SUPPORT);
            foreach (string name in new[] { "SupportLast", "TopicWords" })
                Assert.That(screen.Modal.Q<Label>(name).resolvedStyle.unityTextAlign, Is.EqualTo(TextAnchor.MiddleLeft), name);
            screen.Tap("SupportTopic_payment");
            Assert.That(screen.Modal.Q<Label>("SupportPickTitle").resolvedStyle.unityTextAlign, Is.EqualTo(TextAnchor.MiddleLeft));
        }
    }
}
