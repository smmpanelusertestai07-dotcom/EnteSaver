// room-pages lane, tests only: Assets/WolfArena/Tests/UI/RoomPagesLayoutTests.cs (EditMode, WolfArena.UI.Tests).
// Where the parts of the CUSTOM ROOM pages stand, against the numbers of the Godot game's own pages (lobby_dialogs.gd
// open_page, ui.gd page_corner, room_page.gd): on the smallest screen the UI tests use (1280 x 720), the widest (1600 x 720), a
// tablet's (1280 x 960) and beside a camera cutout. On each of them nothing that is tapped lies over anything else that is, or
// outside the screen, and all of it is big enough for a finger. The pages are laid out for real, on a panel.
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;

namespace WolfArena.UI.Tests
{
    public sealed class RoomPagesLayoutTests
    {
        const float NEAR = 0.6f;            // (UI Toolkit rounds a place to the pixel)

        RoomPhones room;

        [SetUp]
        public void SetUp() => room = new RoomPhones();

        [TearDown]
        public void TearDown()
        {
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
            room.Dispose();
        }

        /// width, height, the cutout's margin at the left and at the right.
        static readonly object[] SCREENS =
        {
            new object[] { 1280, 720, 0f, 0f }, new object[] { 1600, 720, 0f, 0f }, new object[] { 1600, 720, 58f, 0f },
            new object[] { 1600, 720, 0f, 58f }, new object[] { 1280, 960, 0f, 0f },
        };

        /// The page on a screen of `w` x `h`; the width the page itself has, where it starts.
        (VisualElement root, float x, float width) Show(PhoneLobby l, int w, int h, float left, float right)
        {
            UiKit.MarginsForTest = new Vector2(left, right);
            room.Window(l.Dialogs.Root, w, h);
            return (l.Dialogs.Root, left, w - left - right);
        }

        static void At(VisualElement root, string name, float x0, float y0, float x1, float y1)
        {
            var e = root.Q(name);
            Assert.That(e, Is.Not.Null, name + " is there");
            Rect r = e.worldBound;
            string at = name + " at " + r + ", not " + Rect.MinMaxRect(x0, y0, x1, y1);
            Assert.That(r.xMin, Is.EqualTo(x0).Within(NEAR), at);
            Assert.That(r.yMin, Is.EqualTo(y0).Within(NEAR), at);
            Assert.That(r.xMax, Is.EqualTo(x1).Within(NEAR), at);
            Assert.That(r.yMax, Is.EqualTo(y1).Within(NEAR), at);
        }

        /// Shown: neither it nor anything it is in is hidden.
        static bool Seen(VisualElement e)
        {
            for (; e != null; e = e.parent)
                if (!UiLayout.IsVisible(e))
                    return false;
            return true;
        }

        /// Everything on the page that is tapped: on the screen, 56 px each way, none over another.
        static void AssertTaps(VisualElement root, int w, int h)
        {
            var all = new List<VisualElement>();
            root.Query<VisualElement>().Where(e => (e is UiButton || e is UiLineEdit) && Seen(e)).ForEach(all.Add);
            Assert.That(all.Count, Is.GreaterThan(3));
            var screen = new Rect(-NEAR, -NEAR, w + NEAR * 2f, h + NEAR * 2f);
            for (int i = 0; i < all.Count; i++)
            {
                Rect r = all[i].worldBound;
                string what = all[i].name + " " + r;
                Assert.That(screen.Contains(r.min) && screen.Contains(r.max), Is.True, what + " is on the screen");
                Assert.That(r.width >= UiKit.TOUCH_MIN - NEAR && r.height >= UiKit.TOUCH_MIN - NEAR, Is.True, what + " is big enough for a finger");
                for (int k = i + 1; k < all.Count; k++)
                {
                    Rect o = all[k].worldBound;
                    float over = Mathf.Min(r.xMax, o.xMax) - Mathf.Max(r.xMin, o.xMin), down = Mathf.Min(r.yMax, o.yMax) - Mathf.Max(r.yMin, o.yMin);
                    if (all[i].name.StartsWith("RoomStart", System.StringComparison.Ordinal) && all[k].name.StartsWith("RoomStart", System.StringComparison.Ordinal))
                        continue;               // (RoomStartWhy lies over the dimmed START on purpose)
                    Assert.That(over > NEAR && down > NEAR, Is.False, what + " and " + all[k].name + " " + o + " do not lie over each other");
                }
            }
        }

        /// The top bar all the pages share: this phone's banner strip at the left, the title and the X at the right.
        static void AssertTopBar(VisualElement root, string head, float x, float w, float titleW)
        {
            At(root, head, x + 8f, 6f, x + 348f, 66f);
            At(root, "RoomsClose", x + w - 64f, 4f, x + w - 4f, 64f);
            At(root, "RoomsTitle", x + w - titleW, 4f, x + w - 84f, 64f);
        }

        [TestCaseSource(nameof(SCREENS))]
        public void TheRoomsPageStandsAsInTheGame(int w, int h, float left, float right)
        {
            room.OpenAlone(4);
            (VisualElement a, float x, float pw) = Show(room.LobbyOf(room.A), w, h, left, right);
            float mid = x + pw * 0.35f;
            for (int players = 1; players <= 2; players++)
            {
                AssertTopBar(a, "RoomHead", x, pw, 600f);
                At(a, "RoomInfo", x + 8f, 72f, mid - 6f, 502f);
                At(a, "RoomChatBox", x + 8f, 510f, mid - 6f, 712f);
                At(a, "RoomChat", x + 8f, 656f, mid - 6f, 712f);
                At(a, "RoomPlayers", mid + 10f, 72f, x + pw - 8f, 562f);
                At(a, "RoomVoice", mid + 26f, 610f, mid + 152f, 666f);
                At(a, "RoomInvite", x + pw - 218f, 570f, x + pw - 8f, 626f);
                At(a, "RoomStart", x + pw - 308f, h - 86f, x + pw - 8f, h - 8f);
                if (players == 1)
                    At(a, "RoomStartWhy", x + pw - 308f, h - 86f, x + pw - 8f, h - 8f);     // (START is dimmed)
                AssertTaps(a, w, h);
                AssertInside(a, "RoomInfo");
                AssertInside(a, "RoomPlayers");
                if (players == 2)
                    break;
                room.Join(room.B, 2);
                ScreenTree.LayOut(a);
            }

            (VisualElement b, float bx, float bw) = Show(room.LobbyOf(room.B), w, h, left, right);
            At(b, "RoomWait", bx + bw - 308f, h - 86f, bx + bw - 8f, h - 8f);
            Assert.That(b.Q("RoomStart"), Is.Null, "a player has the status in START's place");
            AssertTaps(b, w, h);
        }

        /// What a panel shows fits in it.
        static void AssertInside(VisualElement root, string panel)
        {
            Rect p = root.Q(panel).worldBound;
            root.Q(panel).Query<Label>().ForEach(l =>
            {
                if (!Seen(l) || l.text == "")
                    return;
                Rect r = l.worldBound;
                Assert.That(r.xMin >= p.xMin - NEAR && r.xMax <= p.xMax + NEAR && r.yMin >= p.yMin - NEAR && r.yMax <= p.yMax + NEAR, Is.True,
                    panel + " " + p + " holds \"" + l.text + "\" " + r);
            });
        }

        /// The arrow under the four rules unfolds the others over the chat box: every one of them readable, no tap through them.
        [TestCaseSource(nameof(SCREENS))]
        public void TheUnfoldedRulesLieOverTheChatBox(int w, int h, float left, float right)
        {
            room.OpenRoom(4);
            PhoneLobby a = room.LobbyOf(room.A);
            (VisualElement root, float x, float pw) = Show(a, w, h, left, right);
            var values = new List<string>();
            root.Query<Label>().Where(l => l.name.StartsWith("RuleValue_", System.StringComparison.Ordinal)).ForEach(l => values.Add(l.name));
            Assert.That(values, Is.EqualTo(new[] { "RuleValue_rounds", "RuleValue_hp", "RuleValue_speed", "RuleValue_jump" }));
            a.Tap("RoomRulesMore");
            ScreenTree.LayOut(root);
            At(root, "RoomRulesAll", x + 8f, 496f, x + pw * 0.35f - 6f, 712f);
            AssertInside(root, "RoomRulesAll");
            Assert.That(root.Query<Label>().Where(l => l.name.StartsWith("RuleValue_", System.StringComparison.Ordinal)).ToList().Count, Is.EqualTo(11));
            VisualElement hit = Press.Picked(root, root.Q("RoomChat").worldBound.center);
            Assert.That(hit == root.Q("RoomRulesAll") || root.Q("RoomRulesAll").Contains(hit), Is.True, "over the reply bar");
            a.Tap("RoomRulesMore");
            Assert.That(root.Q("RoomRulesAll"), Is.Null);
        }

        /// The list and the create page: the side tabs' column and the page's own (lobby_dialogs.gd open_page's numbers).
        [TestCaseSource(nameof(SCREENS))]
        public void TheListAndTheCreatePageStandAsInTheGame(int w, int h, float left, float right)
        {
            PhoneLobby a = room.LobbyOf(room.A);
            (VisualElement root, float x, float pw) = Show(a, w, h, left, right);
            foreach (string page in new[] { "rooms", "create room", "create game" })
            {
                a.Open("rooms");
                if (page != "rooms")
                {
                    a.Rooms.Flow.CreatePage(false);
                    if (page == "create game")
                        a.Tap("RoomPage_game");
                }
                ScreenTree.LayOut(root);
                AssertTopBar(root, "PageHead", x, pw, 420f);
                Rect tabs = root.Q("PageTabs").worldBound;
                At(root, "PageTabs", x + 8f, 92f, x + pw * 0.16f - 6f, tabs.yMax);
                Assert.That(tabs.yMax, Is.InRange(150f, h - 14f), page + ": the tabs under each other");
                At(root, "PageBody", x + pw * 0.16f + 18f, 76f, x + pw - 22f, h - 14f);
                if (page == "rooms")
                    AssertList(root, x + pw * 0.16f + 18f, x + pw - 22f, h - 14f, w, h);
                else
                    At(root, "RoomCreate", (x + pw * 0.16f + 18f + x + pw - 22f) * 0.5f - 150f, h - 74f, (x + pw * 0.16f + 18f + x + pw - 22f) * 0.5f + 150f, h - 14f);
            }
        }

        /// The list's head row and its bottom bar between x0 and x1, the bar down to y1 (room_list.gd build_head, build_bar).
        static void AssertList(VisualElement root, float x0, float x1, float y1, int w, int h)
        {
            At(root, "RoomsKind_free", x0, 76f, x0 + 220f, 132f);
            At(root, "RoomsKind_paid", x0 + 230f, 76f, x0 + 480f, 132f);
            At(root, "RoomsOpenOnly", x1 - 230f, 76f, x1, 132f);
            At(root, "RoomsRefresh", x0, y1 - 56f, x0 + 56f, y1);
            // (not as Godot: PASTE and JOIN are words, 100 and 110 wide, not two squares; the field gave them 30 of its 330)
            At(root, "RoomsIdField", x0 + 64f, y1 - 56f, x0 + 364f, y1);
            At(root, "RoomsPaste", x0 + 372f, y1 - 56f, x0 + 472f, y1);
            At(root, "RoomsJoin", x0 + 480f, y1 - 56f, x0 + 590f, y1);
            At(root, "RoomsQuick", x1 - 418f, y1 - 56f, x1 - 218f, y1);
            At(root, "RoomsCreate", x1 - 210f, y1 - 56f, x1, y1);
            AssertTaps(root, w, h);
        }

        /// ROOM PASSWORD, typed in, stands at the top of the screen (lobby_friends.gd _ask_room_pin): the phone's keyboard comes up over
        /// the lower half, the field and JOIN stay in sight. Its X and back lead to the list, as the page the flow is on too.
        [TestCaseSource(nameof(SCREENS))]
        public void TheRoomPasswordIsAskedOverThePhonesKeyboard(int w, int h, float left, float right)
        {
            PhoneLobby a = room.LobbyOf(room.A);
            (VisualElement root, _, _) = Show(a, w, h, left, right);
            a.Open("rooms");
            a.Rooms.AskPin("483920", "WOLF DEN", true, new GDict(), new GDict());       // (with every line it can have)
            ScreenTree.LayOut(root);
            Assert.That(a.Title, Is.EqualTo("ROOM PASSWORD"));
            At(root, "Frame", w * 0.5f - 310f, 18f, w * 0.5f + 310f, root.Q("Frame").worldBound.yMax);
            foreach (string part in new[] { "RoomPinAsk", "RoomPinJoin" })
                Assert.That(root.Q(part).worldBound.yMax, Is.LessThan(h * 0.5f), part + " over the keyboard");
            Assert.That(root.Q("RoomPinAsk").worldBound.width, Is.EqualTo(620f - 2f * 26f).Within(NEAR));
            a.Rooms.Flow.Page = "room";
            a.Tap("Close");
            Assert.That((a.Rooms.PopupOpen, a.Rooms.Page, a.Rooms.Flow.Page), Is.EqualTo((false, "rooms", "rooms")));
        }

        /// What is asked and said over the pages opens and looks as in the game (lobby_dialogs.gd open_modal, confirm, notice; over the room's
        /// page room_page.gd over, ask, tell: the room dimmed behind, not gone).
        [Test]
        public void WhatIsAskedOverThePagesOpensAsInTheGame()
        {
            PhoneLobby a = room.LobbyOf(room.A);
            a.Open("rooms");
            a.Rooms.AskPin("483920", "", false, new GDict(), new GDict());
            AssertOpens(a, "ROOM PASSWORD", 0.72f, 0.15f);
            int left = 0, back = 0;
            a.Rooms.AskLeaveGroup(true, () => left++, () => back++);
            AssertOpens(a, "LEAVE YOUR GROUP?", 0.72f, 0.15f);
            Assert.That(a.Find<Label>("ConfirmText").style.fontSize.value.value, Is.EqualTo(20f));
            Assert.That(a.Find<UiButton>("ConfirmOk").CustomMinimumSize, Is.EqualTo(new Vector2(210f, 56f)));
            a.Tap("ConfirmCancel");
            Assert.That((left, back), Is.EqualTo((0, 1)));
            a.Rooms.AskLeaveGroup(true, () => left++, () => back++);
            a.Tap("ConfirmOk");
            Assert.That((left, back), Is.EqualTo((1, 1)));
            a.Rooms.Notice("PAID CHALLENGE", "WORDS");
            AssertOpens(a, "PAID CHALLENGE", 0.72f, 0.15f);
            Assert.That(a.Find<Label>("NoticeText").style.fontSize.value.value, Is.EqualTo(21f));
            a.Tap("NoticeOk");

            room.OpenAlone(2);
            a.Open("room");
            a.Tap("RoomStartWhy");
            AssertOpens(a, "NOT YET", 0.6f, 0.12f);
            Assert.That(a.Find<Label>("NoticeText").style.fontSize.value.value, Is.EqualTo(21f));
            a.Tap("NoticeOk");
            a.Tap("RoomsClose");
            AssertOpens(a, "CLOSE THIS ROOM?", 0.6f, 0.12f);
        }

        /// The popup that is open now: its title, how dark the page is behind it, how long it fades in.
        static void AssertOpens(PhoneLobby l, string title, float dim, float seconds)
        {
            Assert.That(l.Title, Is.EqualTo(title));
            VisualElement popup = l.Find<VisualElement>("Frame").parent;
            Assert.That(((UiBlurShade)popup[0]).Keep, Is.EqualTo(((UiBlurShade)UiKit.BlurShade(dim)).Keep), title + ": the page behind it");
            Assert.That(popup.style.opacity.value, Is.EqualTo(0f), title + " fades in");
            Assert.That(popup.style.transitionDuration.value, Is.EqualTo(new List<TimeValue> { new TimeValue(seconds, TimeUnit.Second) }), title);
        }

        /// A join that ended (WRONG PASSWORD, FULL ...) has the whole width: no side tabs.
        [Test]
        public void AJoinThatEndedHasThePagesWholeWidth()
        {
            room.OpenAlone(1);
            room.B.C.JoinRoom(room.Code, "9999");
            room.Until(() => room.B.C.JoinState == "wrong", "the host says no");
            (VisualElement b, float x, float pw) = Show(room.LobbyOf(room.B), 1280, 720, 0f, 0f);
            Assert.That(b.Q<Label>("JoinState").text, Is.EqualTo("WRONG PASSWORD FOR ROOM " + room.Code));
            AssertTopBar(b, "PageHead", x, pw, 420f);
            At(b, "PageBody", 22f, 76f, 1280f - 22f, 706f);
            Assert.That(b.Q("PageTabs"), Is.Null);
        }

        /// The dimmed START says why at a tap of a finger (it used to say nothing: a disabled button takes no tap).
        [Test]
        public void ATapOnTheDimmedStartSaysWhy()
        {
            room.OpenAlone(2);
            PhoneLobby a = room.LobbyOf(room.A);
            Show(a, 1280, 720, 0f, 0f);
            var start = a.Find<UiButton>("RoomStart");
            Assert.That(start.Disabled, Is.True);
            Press.Tap(a.Dialogs.Root, start.worldBound.center, true);
            Assert.That(a.Rooms.PopupOpen, Is.True);
            Assert.That(a.Title, Is.EqualTo("NOT YET"));
            Assert.That(a.Find<Label>("NoticeText").text, Is.EqualTo("NOT ENOUGH PLAYERS (1/2)"));
            a.Tap("NoticeOk");
            room.Join(room.B, 2);
            ScreenTree.LayOut(a.Dialogs.Root);
            Assert.That(a.Find<UiButton>("RoomStart").Disabled, Is.False);
            Assert.That(Seen(a.Find<UiButton>("RoomStartWhy")), Is.False, "START itself takes the tap");
        }
    }
}
