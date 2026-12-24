// tests only: Assets/WolfArena/Tests/UI/InboxWriteTests.cs (EditMode, WolfArena.UI.Tests).
// Writing to the team (new in Unity, OWNER CHANGE 23 Dec): the box with its counter and SEND, what each answer of the server
// says, that no word is lost when the net fails or the page is left, and the phone's keyboard: it never covers the box or SEND.
// The sentences themselves: SupportRulesTests.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Server;
using static WolfArena.UI.Tests.FakeInboxLink;

namespace WolfArena.UI.Tests
{
    public sealed class InboxWriteTests
    {
        const string WORDS = "I paid 50 rupees and no coins came.";

        InboxScreen screen;
        FakeInboxLink link;
        readonly List<string> toasts = new List<string>();      // what the top of the lobby said ..
        Action toastTap;                                        // .. and what a tap on it does

        [SetUp]
        public void SetUp()
        {
            Use(1280, 720);
            toasts.Clear();
            PillFx.Toast = (lobby, text, caption, onTap, icon, top) =>
            {
                Assert.That(lobby, Is.SameAs(screen.Lobby));
                toasts.Add(text + " | " + caption);
                toastTap = onTap;
            };
        }

        [TearDown]
        public void TearDown()
        {
            PillFx.Toast = null;
            screen.Dispose();
        }

        void Use(int w, int h)
        {
            screen?.Dispose();
            screen = new InboxScreen(w, h);
            link = screen.Link;
        }

        static string Letters(int n) => new string('a', n);

        // ------------------------------------------------------------------ the counter and SEND

        [Test]
        public void SendTakesTenToFiveHundredCharacters_TheCounterSaysHowMany()
        {
            InboxWrite write = screen.Form("bug");
            Assert.That(write.Count.text, Is.EqualTo("0/500"));
            Assert.That(write.Send.Disabled, Is.True);
            foreach (var (n, fits) in new[] { (9, false), (10, true), (500, true), (501, false) })
            {
                screen.Type(Letters(n));
                Assert.That(write.Count.text, Is.EqualTo(GStr.Format("%d/500", (long)n)));
                Assert.That(write.Send.Disabled, Is.EqualTo(!fits), n + " characters");
                UiKitTests.AssertColor(write.Count.style.color.value, n > 500 ? UiKit.BAD : UiKit.TEXT_DIM, n + " characters: the counter's colour");
            }
        }

        /// <summary>Hindi, emoji: a character is what the server counts (a code point), and spaces around the words do not
        /// count.</summary>
        [Test]
        public void HindiAndEmojiCountAsTheServerCountsThem()
        {
            InboxWrite write = screen.Form("bug");
            screen.Type("  \u0928\u092E\u0938\u094D\u0924\u0947 \U0001F64F  ");          // 6 of "namaste", a space, one emoji
            Assert.That(write.Count.text, Is.EqualTo("8/500"));
            Assert.That(write.Send.Disabled, Is.True);
            screen.Type("\u0928\u092E\u0938\u094D\u0924\u0947 \U0001F64F\U0001F64F\U0001F64F");
            Assert.That(write.Count.text, Is.EqualTo("10/500"));
            Assert.That(write.Send.Disabled, Is.False);
            screen.Tap("SupportSend");
            Assert.That(link.Sent, Is.EqualTo(new[] { "0|bug||\u0928\u092E\u0938\u094D\u0924\u0947 \U0001F64F\U0001F64F\U0001F64F" }));
        }

        [Test]
        public void TheBoxTakesSeveralLinesAndShowsThemAsTyped()
        {
            InboxWrite write = screen.Form("bug");
            Assert.That(write.Words.multiline, Is.True);
            Assert.That(UiLayout.HasMeta(write.Words, "no_kb_bar"), Is.True, "the bar with one line of the text stays away");
            Assert.That(write.Words.PlaceholderText, Is.EqualTo("10 to 500 characters, in any language"));
            screen.Type("one two three\nfour five");
            Assert.That(write.Words.Text, Is.EqualTo("one two three\nfour five"));
            Assert.That(write.Words.MaxLength, Is.GreaterThan(SupportRules.WORDS_MAX), "he sees how many are too many instead of losing them");
        }

        // ------------------------------------------------------------------ sending

        [Test]
        public void AQuestionGoesWithItsTopicAndWhatItIsAbout_ThenItsTalkShows()
        {
            link.Tx = SomeMoney();
            InboxWrite write = screen.Form("payment");
            screen.Tap("SupportPick_1");
            screen.Type("  " + WORDS + "\n");
            screen.Tap("SupportSend");
            Assert.That(link.Sent.Count, Is.EqualTo(1));
            Assert.That(link.Sent[0], Does.StartWith("0|payment|" + ORDER2 + "|"));
            Assert.That(write.Busy, Is.True);
            Assert.That(write.Send.text, Is.EqualTo("SENDING..."));
            Assert.That(write.Send.Disabled, Is.True);
            Assert.That(write.Words.Editable, Is.False, "what is on its way is not changed");
            link.ListSaid = ListOf(4, Ticket(12, "payment", "open", false, ORDER2, Me(NOW, WORDS)));
            link.SentDone(SentOk(12, 4));
            screen.Settle();
            Assert.That(screen.Page.At, Is.EqualTo("#12"), "the question's own talk");
            Assert.That(screen.Texts("SupportMsgWords"), Is.EqualTo(new[] { WORDS }), "as the server keeps it");
            Assert.That(screen.Text("SupportState"), Is.EqualTo("WAITING FOR US"));
            Assert.That(screen.Text("SupportRef"), Is.EqualTo("ORDER WAFE...BA98"));
            Assert.That(screen.Text("SupportLine"), Is.EqualTo("WE GOT IT. THE ANSWER COMES HERE, MOSTLY WITHIN 24 HOURS."));
            Assert.That(screen.Shows("SupportLine"), Is.True);
            UiKitTests.AssertColor(screen.Page.Write.Line.style.color.value, CoinsDraw.GREEN, "it went: green");
            Assert.That(screen.Page.Write.Words.Text, Is.EqualTo(""));
            Assert.That(InboxDrafts.Words("me", "payment"), Is.EqualTo(""), "nothing left to send");
            Assert.That(InboxDrafts.Pick("me", "payment"), Is.EqualTo(""));
            screen.Page.Back();
            Assert.That(screen.Texts("SupportTopic"), Is.EqualTo(new[] { "PAYMENT" }), "and it stands under MY QUESTIONS");
        }

        /// <summary>No net: the words stay in the box, the line says so, and SEND tries again.</summary>
        [Test]
        public void NotSentKeepsTheWordsAndSaysSo()
        {
            link.SentSaid = NotSent("net", 0);
            InboxWrite write = screen.Form("other");
            screen.Type(WORDS);
            screen.Tap("SupportSend");
            Assert.That(write.Words.Text, Is.EqualTo(WORDS));
            Assert.That(write.Busy, Is.False);
            Assert.That(write.Words.Editable, Is.True);
            Assert.That(screen.Text("SupportLine"), Is.EqualTo("NO INTERNET: NOT SENT. YOUR WORDS ARE STILL HERE: TRY AGAIN."));
            Assert.That(screen.Shows("SupportLine"), Is.True, "also after the list was asked for again");
            UiKitTests.AssertColor(write.Line.style.color.value, UiKit.BAD, "it did not go: red");
            Assert.That(write.Send.Disabled, Is.False);
            Assert.That(toasts, Is.Empty, "it is said where he looks, not a second time");
            screen.Type(WORDS + " Please look.");
            Assert.That(screen.Shows("SupportLine"), Is.False, "over once he types on");
            link.SentSaid = SentOk(3, 4);
            screen.Tap("SupportSend");
            Assert.That(link.Sent.Count, Is.EqualTo(2));
            Assert.That(screen.Page.At, Is.EqualTo("#3"));
        }

        static readonly object[] ANSWERS =
        {
            new object[] { "off", 404, "SUPPORT OPENS SOON. TRY AGAIN ANOTHER DAY." },
            new object[] { "bad", 400, "THIS MESSAGE COULD NOT BE SENT. CHANGE THE WORDS AND TRY AGAIN." },
            new object[] { "support_day", 429, "NO MORE MESSAGES TODAY. WRITE AGAIN TOMORROW." },
            new object[] { "support_open", 409, "YOUR OTHER QUESTIONS STILL WAIT FOR US. ADD TO ONE OF THEM, OR WAIT FOR THE ANSWER." },
            new object[] { "support_closed", 409, "THIS QUESTION IS CLOSED. ASK A NEW ONE." },
            new object[] { "support_full", 503, "TOO MANY PLAYERS WROTE TO US TODAY. TRY AGAIN TOMORROW." },
        };

        [TestCaseSource(nameof(ANSWERS))]
        public void EveryRefusalHasItsPlainWords(string err, int code, string says)
        {
            link.SentSaid = NotSent(err, code);
            InboxWrite write = screen.Form("other");
            screen.Type(WORDS);
            screen.Tap("SupportSend");
            Assert.That(screen.Text("SupportLine"), Is.EqualTo(says));
            Assert.That(screen.Shows("SupportLine"), Is.True);
            Assert.That(write.Words.Text, Is.EqualTo(WORDS), "his words stay");
            Assert.That(link.ListAsked, Is.EqualTo(2), "what the server has now is asked for");
        }

        /// <summary>Two of his questions wait already, or the day's messages are gone: the page says so before he types.</summary>
        [Test]
        public void WhatCannotBeSentIsSaidBeforeHeTypes()
        {
            GDict a = Ticket(1, "bug", "open", false, "", Me(NOW - HOUR, "The first one.")), b = Ticket(2, "idea", "open", false, "", Me(NOW - 2 * HOUR, "The second one."));
            link.ListSaid = ListOf(3, a, b);
            InboxWrite write = screen.Form("other");
            Assert.That(write.Words.Editable, Is.False);
            Assert.That(screen.Text("SupportLine"), Is.EqualTo("YOUR OTHER QUESTIONS STILL WAIT FOR US. ADD TO ONE OF THEM, OR WAIT FOR THE ANSWER."));
            Assert.That(screen.Shows("SupportLine"), Is.True);
            Assert.That(screen.Talk(1).Words.Editable, Is.True, "he can add to one of them");
            Assert.That(screen.Shows("SupportLine"), Is.False);
            link.ListSaid = ListOf(0, a);
            Assert.That(screen.Form("other").Words.Editable, Is.False);
            Assert.That(screen.Text("SupportLine"), Is.EqualTo("NO MORE MESSAGES TODAY. WRITE AGAIN TOMORROW."));
            Assert.That(screen.Talk(1).Words.Editable, Is.False);
            Assert.That(screen.Text("SupportLine"), Is.EqualTo("NO MORE MESSAGES TODAY. WRITE AGAIN TOMORROW."));
        }

        /// <summary>The day's last message went: the line says so, and the empty box says why there is no next one.</summary>
        [Test]
        public void AfterTheDaysLastMessageBothAreSaid()
        {
            link.ListSaid = ListOf(1, Ticket(1, "bug", "answered", false, "", Me(NOW - HOUR, "The first one."), Team(NOW - MIN, "Which map?")));
            screen.Talk(1);
            screen.Type("It was Cargo Cage.");
            link.SentSaid = SentOk(1, 0);
            link.ListSaid = ListOf(0, Ticket(1, "bug", "open", false, "", Me(NOW - HOUR, "The first one."), Team(NOW - MIN, "Which map?"), Me(NOW, "It was Cargo Cage.")));
            screen.Tap("SupportSend");
            Assert.That(screen.Text("SupportLine"), Is.EqualTo("WE GOT IT. THE ANSWER COMES HERE, MOSTLY WITHIN 24 HOURS."));
            Assert.That(screen.Page.Write.Words.Editable, Is.False);
            Assert.That(screen.Page.Write.Words.PlaceholderText, Is.EqualTo("NO MORE MESSAGES TODAY. WRITE AGAIN TOMORROW."));
        }

        // ------------------------------------------------------------------ no word is lost

        [Test]
        public void ThePageLeftByMistakeKeepsHisWords_ForThisAccountAndWhileTheGameRuns()
        {
            link.Tx = SomeMoney();
            screen.Form("payment");
            screen.Tap("SupportPick_0");
            screen.Type(WORDS);
            screen.Page.Back();
            screen.Lobby.Dialogs.CloseModal();
            InboxWrite write = screen.Form("payment");
            Assert.That(write.Words.Text, Is.EqualTo(WORDS));
            Assert.That(write.Pick, Is.EqualTo(ORDER));
            Assert.That(write.Send.Disabled, Is.False);
            Assert.That(screen.Form("bug").Words.Text, Is.EqualTo(""), "another topic has its own");
            Assert.That(screen.Phone.Files.Files.Values, Has.None.Matches<byte[]>(b => System.Text.Encoding.UTF8.GetString(b).Contains("rupees")), "never on disk");
            link.MyId = "another";
            Assert.That(screen.Form("payment").Words.Text, Is.EqualTo(""), "another account starts with none");
            screen.Type("My own words here.");
            link.MyId = "me";
            Assert.That(screen.Form("payment").Words.Text, Is.EqualTo(""), "and leaves none of the first one's");
        }

        /// <summary>It went while he had closed the page: it is not there again when he comes back.</summary>
        [Test]
        public void WhatWentWhileThePageWasClosedIsNotThereAgain()
        {
            screen.Form("idea");
            screen.Type(WORDS);
            screen.Tap("SupportSend");
            screen.Lobby.Dialogs.CloseModal();
            link.SentDone(SentOk(4, 4));
            Assert.That(screen.Modal, Is.Null);
            Assert.That(screen.Form("idea").Words.Text, Is.EqualTo(""));
        }

        // ------------------------------------------------------------------ he does not wait for the answer

        /// SEND in IDEA, then back to SUPPORT's first page, or (`closed`) out of the page and in again.
        void SendAndLeave(bool closed)
        {
            screen.Form("idea");
            screen.Type(WORDS);
            screen.Tap("SupportSend");
            if (!closed)
            {
                screen.Page.Back();
                return;
            }
            screen.Lobby.Dialogs.CloseModal();
            screen.Open(InboxPage.SUPPORT);
        }

        /// <summary>The topic opened again while its message is still on its way: the box says SENDING... as before, so that he does
        /// not send it twice, and the answer comes to the page that is open by then.</summary>
        [TestCase(false)]
        [TestCase(true)]
        public void OpenedAgainWhileItIsOnItsWayTheBoxStillSaysSo(bool closed)
        {
            SendAndLeave(closed);
            screen.Tap("SupportTopic_bug");
            Assert.That(screen.Page.Write.Busy, Is.False, "another topic's box is free");
            screen.Page.Back();
            screen.Tap("SupportTopic_idea");
            InboxWrite write = screen.Page.Write;
            Assert.That(write.Busy, Is.True);
            Assert.That(write.Words.Text, Is.EqualTo(WORDS));
            Assert.That(write.Words.Editable, Is.False);
            Assert.That(write.Send.text, Is.EqualTo("SENDING..."));
            Assert.That(write.Send.Disabled, Is.True);
            link.ListSaid = ListOf(4, Ticket(4, "idea", "open", false, "", Me(NOW, WORDS)));
            link.SentDone(SentOk(4, 4));
            screen.Settle();
            Assert.That(screen.Page.At, Is.EqualTo("#4"));
            Assert.That(screen.Text("SupportLine"), Is.EqualTo("WE GOT IT. THE ANSWER COMES HERE, MOSTLY WITHIN 24 HOURS."));
            Assert.That((screen.Page.Write.Busy, screen.Page.Write.Words.Text), Is.EqualTo((false, "")));
            Assert.That(link.Sent.Count, Is.EqualTo(1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void OnTheFirstPageMyQuestionsHasItOnceItWent(bool closed)
        {
            SendAndLeave(closed);
            Assert.That(screen.Find("SupportRow_4"), Is.Null);
            link.Hold = true;                                   // (the server's own list takes longer)
            link.SentDone(SentOk(4, 4));
            screen.Settle();
            Assert.That(screen.Texts("SupportTopic"), Is.EqualTo(new[] { "IDEA" }));
            Assert.That(screen.Texts("SupportLast"), Is.EqualTo(new[] { "YOU: " + WORDS }));
            Assert.That(link.ListDone, Is.Not.Null, "and that list is asked for");
            Assert.That(toasts, Is.Empty);
        }

        /// <summary>It did not go, and he looks at something else by then: the top of the lobby says so. A tap there opens his words
        /// again, with the reason under them until he changes them.</summary>
        [TestCase("the first page")]
        [TestCase("another topic")]
        [TestCase("INBOX")]
        [TestCase("the lobby")]
        public void ThatItDidNotGoIsSaidWhereverHeIs(string at)
        {
            SendAndLeave(false);
            if (at == "another topic")
                screen.Tap("SupportTopic_bug");
            else if (at == "INBOX")
                screen.Tap("InboxTab");
            else if (at == "the lobby")
                screen.Lobby.Dialogs.CloseModal();
            link.SentDone(NotSent("net", 0));
            Assert.That(toasts, Is.EqualTo(new[] { "YOUR MESSAGE TO THE TEAM WAS NOT SENT | TAP TO SEE IT" }));
            Assert.That(UiKit.StringWidth("semi", SupportRules.NOT_SENT_NOTE, 20) + UiKit.StringWidth("bold", SupportRules.NOT_SENT_TAP, 14), Is.LessThan(SocialKit.TOAST_W - 90f), "(there is room for all of it)");
            toastTap();
            screen.Settle();
            InboxPage page = InboxPage.Of(screen.Lobby);
            Assert.That(page.At, Is.EqualTo("idea"));
            Assert.That((page.Write.Words.Text, page.Write.Busy, page.Write.Send.Disabled), Is.EqualTo((WORDS, false, false)));
            Assert.That(screen.Text("SupportLine"), Is.EqualTo("NO INTERNET: NOT SENT. YOUR WORDS ARE STILL HERE: TRY AGAIN."));
            Assert.That(screen.Shows("SupportLine"), Is.True);
            page.Write.Words.Text = WORDS + " Please look.";
            page.Write.Words.EmitTextChanged();
            Assert.That(screen.Shows("SupportLine"), Is.False);
        }

        /// <summary>The same for a reply: the tap opens its question's talk.</summary>
        [Test]
        public void AReplyThatDidNotGoIsSaidTooAndItsTalkOpensAgain()
        {
            link.ListSaid = ListOf(4, Ticket(7, "bug", "answered", false, "", Me(NOW - HOUR, "I fell through the floor."), Team(NOW - MIN, "Which map?")));
            screen.Talk(7);
            screen.Type("It was Cargo Cage.");
            screen.Tap("SupportSend");
            screen.Page.Back();
            screen.Tap("SupportRow_7");
            Assert.That(screen.Page.Write.Busy, Is.True);
            screen.Page.Back();
            link.SentDone(NotSent("slow", 429));
            Assert.That(toasts.Count, Is.EqualTo(1));
            toastTap();
            screen.Settle();
            Assert.That(screen.Page.At, Is.EqualTo("#7"));
            Assert.That(screen.Page.Write.Words.Text, Is.EqualTo("It was Cargo Cage."));
            Assert.That(screen.Text("SupportLine"), Is.EqualTo("NOT SENT. YOUR WORDS ARE STILL HERE: TRY AGAIN LATER."));
        }

        /// <summary>His message had gone, only the answer to it was lost. He sends it again: the server keeps it once, and once it stands
        /// in the talk.</summary>
        [Test]
        public void SentAgainAfterALostAnswerItStandsThereOnce()
        {
            screen.Form("idea");
            screen.Type(WORDS);
            screen.Tap("SupportSend");
            link.ListSaid = ListOf(4, Ticket(4, "idea", "open", false, "", Me(NOW, WORDS)));
            link.SentDone(NotSent("net", 0));
            screen.Settle();
            screen.Tap("SupportSend");
            link.Hold = true;
            link.SentDone(SentOk(4, 4));
            screen.Settle();
            Assert.That(screen.Page.At, Is.EqualTo("#4"));
            Assert.That(screen.Texts("SupportMsgWords"), Is.EqualTo(new[] { WORDS }));
        }

        // ------------------------------------------------------------------ the phone's keyboard

        /// <summary>The phone's keyboard, which the box opens with its text when it gets the focus.</summary>
        sealed class Keys : IPhoneKeys
        {
            public Keys(UiLineEdit field)
            {
                field.FakeKeys = this;
                field.RegisterCallback<FocusInEvent>(_ =>
                {
                    Status = TouchScreenKeyboard.Status.Visible;
                    Text = field.Text;
                }, TrickleDown.TrickleDown);
            }

            public string Text { get; set; } = "";
            public int Limit { get; set; }
            public TouchScreenKeyboard.Status Status { get; private set; } = TouchScreenKeyboard.Status.Done;
            public void Close() => Status = TouchScreenKeyboard.Status.Done;
        }

        /// width, height, the keyboard's height (canvas pixels): about half of the screen and the highest ones.
        static readonly object[] KEYBOARDS =
        {
            new object[] { 1280, 720, 340 }, new object[] { 1280, 720, 430 }, new object[] { 1280, 720, 520 }, new object[] { 1280, 720, 560 },
            new object[] { 1600, 720, 340 }, new object[] { 1600, 720, 430 }, new object[] { 1600, 720, 520 }, new object[] { 1600, 720, 560 },
        };

        [TestCaseSource(nameof(KEYBOARDS))]
        public void TheKeyboardNeverCoversTheBoxOrSend(int w, int h, int keyboard)
        {
            Use(w, h);
            link.ListSaid = ListOf(4, Ticket(7, "bug", "answered", false, "", Me(NOW - HOUR, "I fell through the floor."), Team(NOW - MIN, "Which map?")));
            foreach (bool talk in new[] { false, true })
            {
                InboxWrite write = talk ? screen.Talk(7) : screen.Form("payment");
                string what = (talk ? "a talk" : "a new question") + " at " + w + "x" + h + ", keyboard " + keyboard;
                var keys = new Keys(write.Words);
                screen.Type(WORDS);
                Rect was = write.Words.worldBound, sendWas = write.Send.worldBound;
                write.Words.Focus();
                write.FollowKeys();
                Assert.That(write.Typing, Is.False, what + ": no keyboard yet");
                KeyboardLift.FakeHeight = keyboard;
                write.FollowKeys();
                screen.Settle();
                write.FollowKeys();             // (the next look: the box stands at the top now)
                screen.Settle();
                Assert.That(write.Typing, Is.True, what);
                Rect box = write.Words.worldBound, send = write.Send.worldBound;
                float keysTop = h - keyboard;
                Assert.That(box.y, Is.GreaterThanOrEqualTo(64f), what + ": the box is under the page's head");
                Assert.That(box.yMax, Is.LessThanOrEqualTo(keysTop), what + ": the box ends over the keyboard");
                Assert.That(send.yMax, Is.LessThanOrEqualTo(keysTop), what + ": SEND too");
                Assert.That(box.height, Is.GreaterThanOrEqualTo(UiKit.TOUCH_MIN), what + ": a line and more of the words");
                Assert.That(send.height, Is.GreaterThanOrEqualTo(UiKit.TOUCH_MIN), what);
                Assert.That(Press.Picked(screen.Lobby, send.center), Is.SameAs(write.Send), what + ": SEND can be tapped");
                Assert.That(screen.Shows("SupportAlong"), Is.False, what + ": only the box and SEND show");
                Assert.That(screen.Shows(talk ? "SupportTalkRows" : "SupportAbout"), Is.False, what);
                // OK puts it away: the page is as it was, no word lost
                keys.Text = WORDS + " Look!";
                KeyboardLift.FakeHeight = 0;
                write.PutKeysAway();
                screen.Settle();
                Assert.That(keys.Status, Is.EqualTo(TouchScreenKeyboard.Status.Done), what);
                Assert.That(write.Words.Text, Is.EqualTo(WORDS + " Look!"), what + ": the letters typed last too");
                Assert.That(write.Typing, Is.False, what);
                Assert.That(write.Words.worldBound, Is.EqualTo(was), what);
                Assert.That(write.Send.worldBound, Is.EqualTo(sendWas), what);
                Assert.That(screen.Shows(talk ? "SupportTalkRows" : "SupportAbout"), Is.True, what);
                KeyboardLift.FakeHeight = -1;
            }
        }

        /// <summary>The phone's back closes the keyboard: the typing is over, so that the next tap opens it again.</summary>
        [Test]
        public void TheKeyboardClosedByThePhonesBackEndsTheTyping()
        {
            InboxWrite write = screen.Form("bug");
            var keys = new Keys(write.Words);
            write.Words.Focus();
            KeyboardLift.FakeHeight = 400;
            write.FollowKeys();
            Assert.That(write.Typing, Is.True);
            keys.Text = WORDS;
            KeyboardLift.FakeHeight = 0;
            write.FollowKeys();
            Assert.That(write.Typing, Is.False);
            Assert.That(write.Words.HasFocus, Is.False);
            Assert.That(write.Words.Text, Is.EqualTo(WORDS));
            Assert.That(screen.Page.At, Is.EqualTo("bug"), "he is still on the page");
        }

        /// <summary>Back while the keyboard is up puts that away first.</summary>
        [Test]
        public void BackWhileHeTypesOnlyPutsTheKeyboardAway()
        {
            InboxWrite write = screen.Form("bug");
            var keys = new Keys(write.Words);
            write.Words.Focus();
            KeyboardLift.FakeHeight = 400;
            write.FollowKeys();
            keys.Text = WORDS;
            screen.Lobby.GoBack();
            Assert.That(screen.Page.At, Is.EqualTo("bug"));
            Assert.That(write.Typing, Is.False);
            Assert.That(write.Words.Text, Is.EqualTo(WORDS));
            KeyboardLift.FakeHeight = 0;
            screen.Lobby.GoBack();
            Assert.That(screen.Page.At, Is.EqualTo(""));
        }

        [Test]
        public void SendPutsTheKeyboardAwayWithTheLastLetters()
        {
            InboxWrite write = screen.Form("bug");
            var keys = new Keys(write.Words);
            write.Words.Focus();
            KeyboardLift.FakeHeight = 400;
            write.FollowKeys();
            screen.Type(WORDS);
            keys.Text = WORDS + "..";
            write.FollowKeys();
            screen.Settle();
            screen.Tap("SupportSend");
            Assert.That(link.Sent, Is.EqualTo(new[] { "0|bug||" + WORDS + ".." }));
            Assert.That(write.Words.HasFocus, Is.False);
            Assert.That(keys.Status, Is.EqualTo(TouchScreenKeyboard.Status.Done));
        }

        /// <summary>The keyboard's height comes in the phone's pixels; the page is drawn in canvas pixels.</summary>
        [Test]
        public void TheBoxIsAsHighAsThereIsRoom()
        {
            Assert.That(InboxWrite.TypingH(720f, 430f, 76f), Is.EqualTo(720f - 430f - 8f - 76f));
            Assert.That(InboxWrite.TypingH(720f, 200f, 76f), Is.EqualTo(InboxWrite.FORM_H), "no higher than on the page itself");
            Assert.That(InboxWrite.TypingH(720f, 650f, 76f), Is.EqualTo(UiKit.TOUCH_MIN), "never lower than a finger needs");
        }

        [Test]
        public void FollowingTheKeyboardAllocatesNothing()
        {
            InboxWrite write = screen.Form("bug");
            var keys = new Keys(write.Words);
            write.Words.Focus();
            KeyboardLift.FakeHeight = 400;
            write.FollowKeys();
            screen.Settle();
            write.FollowKeys();
            QuietFrame.AllocatesNothing(() => write.FollowKeys(), "the box's look at the keyboard");
            Assert.That(keys.Status, Is.EqualTo(TouchScreenKeyboard.Status.Visible));
        }
    }
}
