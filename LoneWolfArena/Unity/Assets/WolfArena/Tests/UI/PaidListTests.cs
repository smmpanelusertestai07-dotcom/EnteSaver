// Tests only: Assets/WolfArena/Tests/UI/PaidListTests.cs (EditMode, WolfArena.UI.Tests).
// PAID CUSTOM's list (RoomsScreen.PaidCards.cs; room_list.gd fill_paid, paid_row, draw_paid_row, paid_closed, paid_empty): what a card
// says of its room and the time left on it, a card that stays the same one while the others come, go and change, its JOIN, its VIEW
// DETAILS and the rest of it under a finger, the list dragged from its cards, why it is empty or closed, and the mark that glints
// (PaidMark; prize_banner.gd glint_on). The page is laid out for real, on a panel, and pressed with real presses; the game's server is
// the screens' fake. Nothing here talks to a network.
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    public sealed class PaidListTests
    {
        const long MADE = 1_800_000_000_000;             // when the rooms of these tests were made (the server's clock)

        FakeRoomsLink link;
        FakeRoomsServer server;
        UiFonts fonts;
        GodotWindow window;
        RoomsScreen page;
        PhoneClock now;
        GDict asked;                                     // the room the ENTRY FEE question was asked for (null: not asked)

        /// The phone's clocks.
        sealed class PhoneClock
        {
            public long Ticks = 50_000_000, Unix = MADE;
        }

        [SetUp]
        public void SetUp()
        {
            Services.Reset();
            RoomsHooks.ResetForTests();
            fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(new FakeAudio());
            now = new PhoneClock();
            asked = null;
            link = new FakeRoomsLink();
            server = new FakeRoomsServer();
            window = new GodotWindow(fonts);
            page = new RoomsScreen(link, server, new RoomsEnv { Ticks = () => now.Ticks, UnixMs = () => now.Unix, ConfirmFee = (pc, ok, cancel) => asked = pc });
            window.Show(page);
        }

        [TearDown]
        public void TearDown()
        {
            page.Drop();
            window.Dispose();
            RoomsHooks.ResetForTests();
            Services.Reset();
            fonts.Dispose();
        }

        static GDict Room(string code, long paid = 1, long size = 2, long fee = 20, string rules = "") => new GDict
        {
            ["tid"] = "t" + code, ["code"] = code, ["host"] = "h" + code, ["host_name"] = "HOST " + code, ["name"] = "room " + code, ["fee"] = fee,
            ["size"] = size, ["paid"] = paid, ["total"] = 2 * size, ["pw"] = false, ["rules"] = rules, ["created"] = MADE,
        };

        /// The server's list came: these rooms (a new list each time, as ServerApi makes one). Their hosts are there, each with his room
        /// card on the relay's list: without it a JOIN asks no fee (RoomsFlow.AwaitHost; RoomsFlowTests).
        void Listed(params GDict[] rooms)
        {
            server.Open = new List<object>(rooms);
            link.Listed = new List<GDict>();
            foreach (GDict r in rooms)
                link.Listed.Add(new GDict { ["id"] = r["host"], ["code"] = r["code"], ["name"] = r["name"], ["size"] = r["size"], ["filled"] = 1L, ["total"] = r["total"], ["pw"] = false, ["sv"] = RoomTexts.SIGNS });
        }

        /// PAID CUSTOM with these rooms.
        void Open(params GDict[] rooms)
        {
            Listed(rooms);
            page.Flow.RoomsPaid = true;
            page.Open("rooms");
            window.LayOut();
        }

        /// The page follows (RoomsHost, every REFRESH_S).
        void Follow(long ms = 400)
        {
            now.Ticks += ms;
            now.Unix += ms;
            page.Tick();
            window.LayOut();
        }

        VisualElement Card(string code)
        {
            VisualElement e = page.Q("PaidRoom_" + code);
            Assert.That(e, Is.Not.Null, "the card of " + code);
            return e;
        }

        UiButton Button(string name)
        {
            var b = page.Q<UiButton>(name);
            Assert.That(b, Is.Not.Null, name);
            return b;
        }

        /// The list's children as they stand, from the top.
        List<string> Rows()
        {
            var names = new List<string>();
            float y = -1f;
            foreach (VisualElement e in page.Q("RoomsList").Children())
            {
                names.Add(e.name);
                Assert.That(e.worldBound.y, Is.GreaterThan(y), e.name + " is under the one before");
                y = e.worldBound.y;
            }
            return names;
        }

        static CanvasGeometry Drawn(VisualElement card)
        {
            var art = card.Q<Canvas2D>("PaidArt");
            art.Size = art.contentRect.size;                            // (what a repaint does first)
            art.Rebuild();
            return art.Geometry;
        }

        static List<string> Words(VisualElement card)
        {
            var list = new List<string>();
            foreach (var t in Drawn(card).Texts)
                list.Add(t.Text);
            return list;
        }

        /// A card says its room: name, host, ID and mode, its rules in one line, when it closes, the fee, the prize pool, the players.
        [Test]
        public void ACardSaysItsRoom()
        {
            Open(Room("483920", paid: 3));
            Assert.That(Words(Card("483920")), Is.EqualTo(new[]
            {
                "ROOM 483920", "HOST HOST 483920", "ID:483920  ·  LONE WOLF DUO 2 VS 2", "RULES: CLASSIC", "CLOSES IN 20:00", "ENTRY", "20", "PRIZE POOL UP TO", "80",
                "PLAYERS", "3 / 4",
            }));
            Assert.That(Button("PaidJoin_483920").text, Is.EqualTo("JOIN"));
            Assert.That(Button("PaidDetails_483920").text, Is.EqualTo("VIEW DETAILS"));
            Rect card = Card("483920").worldBound, join = Button("PaidJoin_483920").worldBound, more = Button("PaidDetails_483920").worldBound;
            Assert.That(card.height, Is.EqualTo(RoomsScreen.PAID_ROW_H));
            Assert.That((join.xMin - card.xMax, join.xMax - card.xMax, join.yMin - card.yMin, join.height), Is.EqualTo((-152f, -22f, 11f, 56f)), "JOIN inside the gold frame");
            Assert.That((more.xMin, more.xMax, more.yMin - card.yMin, more.height), Is.EqualTo((join.xMin, join.xMax, 73f, 56f)), "VIEW DETAILS under it");
        }

        /// What is not known is not said: a room without its time, a host without a name, rules nobody can read as a table.
        [Test]
        public void WhatACardDoesNotKnowItDoesNotSay()
        {
            GDict c = Room("483920", rules: "no grenades");
            c.Erase("created");
            c["host_name"] = "";
            Open(c);
            List<string> words = Words(Card("483920"));
            Assert.That(words, Does.Contain("HOST PLAYER"));
            Assert.That(words, Does.Contain("RULES: NO GRENADES"));
            Assert.That(words, Has.None.StartsWith("CLOSES IN"));
        }

        /// The time left goes down on the card while nothing else of it changes; the server's clock counts, not the phone's.
        [Test]
        public void TheTimeLeftGoesDown()
        {
            Open(Room("483920"));
            VisualElement card = Card("483920");
            Assert.That(Words(card), Does.Contain("CLOSES IN 20:00"));
            Follow(1000);
            Assert.That(Words(card), Does.Contain("CLOSES IN 19:59"));
            Follow(200);
            Assert.That(Words(card), Does.Contain("CLOSES IN 19:58"));
            now.Unix = MADE + 20 * 60 * 1000 + 5000;
            Follow();
            Assert.That(Words(card), Does.Contain("CLOSES IN 0:00"));
            Assert.That(Card("483920"), Is.SameAs(card), "one and the same card");
        }

        /// The other rooms come, go and change: a card of a room that is still listed stays the same one, in its place.
        [Test]
        public void ACardStaysWhileOtherRoomsComeGoAndChange()
        {
            Open(Room("111111"), Room("222222"), Room("333333"));
            VisualElement one = Card("111111"), two = Card("222222");
            UiButton join = Button("PaidJoin_222222");
            Listed(Room("111111", paid: 2), Room("222222"), Room("444444"));
            Follow();
            Assert.That(Rows(), Is.EqualTo(new[] { "PaidRoom_111111", "PaidRoom_222222", "PaidRoom_444444" }));
            Assert.That(page.ShownRows, Is.EqualTo(new[] { "111111", "222222", "444444" }));
            Assert.That(Card("111111"), Is.SameAs(one), "its players changed: the same card");
            Assert.That(Words(one), Does.Contain("2 / 4"), "and it says what is true now");
            Assert.That(Card("222222"), Is.SameAs(two));
            Assert.That(Button("PaidJoin_222222"), Is.SameAs(join));
            Listed(Room("222222"), Room("111111", paid: 2), Room("444444"));
            Follow();
            Assert.That(Rows(), Is.EqualTo(new[] { "PaidRoom_222222", "PaidRoom_111111", "PaidRoom_444444" }), "the server's order");
            Assert.That(Card("111111"), Is.SameAs(one));
            Listed();
            Follow();
            Assert.That(Rows(), Is.EqualTo(new[] { "PaidEmpty" }));
            Listed(Room("111111"));
            Follow();
            Assert.That(Rows(), Is.EqualTo(new[] { "PaidRoom_111111" }), "the empty list's words went with the first room");
        }

        /// A finger is down on a card's JOIN while the list changes round it: letting go asks for that room's fee, and nothing is paid yet.
        [Test]
        public void JoinAsksTheFeeOfItsRoomWhateverTheOtherRoomsDoMeanwhile([Values] bool touch)
        {
            Open(Room("111111"), Room("222222", fee: 50));
            Vector2 at = Button("PaidJoin_222222").worldBound.center;
            Press.Down(page, at, touch);
            Listed(Room("111111", paid: 2), Room("222222", fee: 50, paid: 2), Room("333333"));
            Follow();
            Assert.That(Rows().Count, Is.EqualTo(3), "the list followed");
            Press.Up(page, at, touch);
            Assert.That(asked, Is.Not.Null, "the fee is asked for");
            Assert.That((GV.Str(asked["tid"]), GV.Int(asked["fee"]), GV.Int(asked["paid"])), Is.EqualTo(("t222222", 50L, 2L)), "the room as it is now");
            Assert.That(server.Calls, Has.None.StartsWith("pay:"));
            Assert.That(page.Q("RoomDetails"), Is.Null);
        }

        /// The same on VIEW DETAILS and on the rest of the card: the room's details open.
        [Test]
        public void ATapElsewhereOnACardOpensItsDetails([Values("PaidRoomOpen_111111", "PaidDetails_111111")] string on)
        {
            Open(Room("111111"), Room("222222"));
            Rect r = Button(on).worldBound;
            var at = on.StartsWith("PaidRoomOpen", System.StringComparison.Ordinal) ? new Vector2(r.x + 60f, r.center.y) : r.center;      // (on its mark)
            Press.Down(page, at, true);
            Listed(Room("111111", paid: 2), Room("333333"));
            Follow();
            Press.Up(page, at, true);
            Assert.That(page.Q("RoomDetails"), Is.Not.Null);
            Assert.That(page.Q<Label>("DetailsName").text, Is.EqualTo("ROOM 111111"));
            Assert.That(asked, Is.Null, "no fee was asked for");
        }

        /// A full room's JOIN says FULL and does nothing, until somebody leaves it.
        [Test]
        public void AFullRoomsJoinIsOff()
        {
            Open(Room("111111", paid: 4));
            UiButton join = Button("PaidJoin_111111");
            Assert.That((join.text, join.Disabled), Is.EqualTo(("FULL", true)));
            Press.TapOn(join, true);
            Assert.That(asked, Is.Null);
            Listed(Room("111111", paid: 3));
            Follow();
            Assert.That((join.text, join.Disabled), Is.EqualTo(("JOIN", false)));
            Press.TapOn(join, true);
            Assert.That(asked, Is.Not.Null);
        }

        /// The cards fill the list: a finger that drags it starts on one of them (ui.gd drag_scroll), and joins and opens nothing.
        [Test]
        public void AFingerDragsTheListFromItsCards()
        {
            var rooms = new List<GDict>();
            for (int i = 0; i < 8; i++)
                rooms.Add(Room((100000 + i).ToString(CultureInfo.InvariantCulture)));
            Open(rooms.ToArray());
            var scroll = page.Q<UiScroll>("RoomsScroll");
            scroll.UpdateScrollbars();
            foreach (string from in new[] { "PaidRoomOpen_100001", "PaidJoin_100001", "PaidDetails_100001" })
            {
                scroll.ScrollVertical = 0f;
                window.LayOut();
                Vector2 at = Button(from).worldBound.center;
                Press.Down(page, at, true);
                Assert.That(scroll.Dragging, Is.True, from + " lets the list have the finger");
                scroll.Move(at + new Vector2(0f, -60f));
                scroll.Move(at + new Vector2(0f, -200f));
                Assert.That(scroll.ScrollVertical, Is.GreaterThan(100f), from);
                Press.Up(page, at + new Vector2(0f, -200f), true);
            }
            rooms.Add(Room("200000"));
            Listed(rooms.ToArray());
            Follow();
            scroll.ScrollVertical = float.MaxValue;
            window.LayOut();
            Press.Down(page, Button("PaidRoomOpen_200000").worldBound.center, true);
            Assert.That(scroll.Dragging, Is.True, "a card that came later too");
            Press.Up(page, Button("PaidRoomOpen_200000").worldBound.center + new Vector2(0f, 400f), true);
            Assert.That(asked, Is.Null);
            Assert.That(page.Q("RoomDetails"), Is.Null);
        }

        /// While paid rooms are closed the list says so and why, no room is shown or counted and nothing can be tapped; open again: the rooms.
        [Test]
        public void WhilePaidRoomsAreClosedTheListSaysWhy()
        {
            const string WHY = "The game's server is being looked after: back in ten minutes.";
            server.Closed = WHY;
            Open(Room("111111"));
            Assert.That(Rows(), Is.EqualTo(new[] { "PaidClosed" }));
            VisualElement shut = page.Q("PaidClosed");
            Assert.That(shut.worldBound.height, Is.GreaterThanOrEqualTo(300f));
            Assert.That(shut.Q("PaidClosedNote").worldBound.width, Is.EqualTo(620f));
            Assert.That(shut.Q("PaidClosedNote").worldBound.center.x, Is.EqualTo(shut.worldBound.center.x).Within(1f), "in the middle");
            Assert.That(shut.Q("PaidClosedNote").Q<Label>().text, Is.EqualTo(ServerApi.CLOSED_TEXT));
            Assert.That(shut.Q<Label>("ClosedWhy").text, Is.EqualTo(WHY));
            Assert.That(shut.Q<Label>("PaidClosedSub").text, Is.EqualTo("FREE ROOMS STILL WORK ON THE CUSTOM ROOM TAB. YOUR COINS AND DIAMONDS ARE SAFE."));
            Assert.That(shut.Q<UiButton>(), Is.Null);
            Assert.That(page.Q<Label>("RoomsCount").text, Is.EqualTo(""));
            Assert.That(page.ShownRows, Is.Empty);
            server.Closed = "";
            Follow();
            Assert.That(Rows(), Is.EqualTo(new[] { "PaidRoom_111111" }));
        }

        void AssertEmpty(string text, string sub, bool create)
        {
            VisualElement e = page.Q("PaidEmpty");
            Assert.That(e, Is.Not.Null, text);
            Assert.That((e.Q<Label>("EmptyText").text, e.Q<Label>("PaidEmptySub").text), Is.EqualTo((text, sub)));
            Assert.That(e.Q("PaidEmptyCreate") != null, Is.EqualTo(create), text + ": CREATE PAID ROOM");
        }

        /// An empty list says why, and what the player can do about it.
        [Test]
        public void AnEmptyListSaysWhyAndWhatToDo()
        {
            Open();
            AssertEmpty("NO PAID ROOMS RIGHT NOW", "CREATE ONE: EVERY PLAYER ONLINE SEES IT HERE", true);
            Assert.That(page.Q("PaidEmpty").worldBound.height, Is.GreaterThanOrEqualTo(300f));
            Assert.That(page.Q("PaidEmptyCreate").worldBound.size, Is.EqualTo(new Vector2(380f, 72f)));
            server.Reach = false;
            Follow();
            AssertEmpty(ServerApi.NO_ANSWER, "PAID CUSTOM NEEDS THE GAME'S SERVER: FREE ROOMS STILL WORK ON THE CUSTOM ROOM TAB", false);
            server.Reach = true;
            server.FullNow = "THE GAME IS FULL FOR NEW PLAYERS TODAY: TRY AGAIN TOMORROW";
            Follow();
            AssertEmpty(ServerApi.ErrText("server_full"), server.FullNow, false);
            server.FullNow = "";
            Button("RoomsTab_2").EmitPressed();
            window.LayOut();
            AssertEmpty("NO PAID ROOMS RIGHT NOW", "SEE ALL TEAM SIZES, OR CREATE YOURS", true);
            Press.TapOn(page.Q("PaidEmptyCreate"), true);
            Assert.That((page.Page, page.Flow.Draft.Paid), Is.EqualTo(("room", true)), "the form of a paid room");
        }

        /// The rules line gives its place to the time left: it is cut after its last whole word that fits, with "…", and no "·" before it.
        [Test]
        public void TheRulesAreCutAtAWordBeforeTheTime()
        {
            Open(Room("483920", size: 4, rules: "no grenades, no walls, snipers only, and nobody talks to the wolf before the third round; who falls first makes the tea for all of us, "
                + "and who falls last may choose the next gun"));
            CanvasGeometry g = Drawn(Card("483920"));
            TextRun rules = g.Texts.Find(t => t.Text.StartsWith("RULES: ", System.StringComparison.Ordinal)), time = g.Texts.Find(t => t.Text.StartsWith("CLOSES", System.StringComparison.Ordinal));
            string whole = "RULES: " + RoomTexts.RulesLine((GDict)server.Open[0]);
            Assert.That(rules.Text, Does.EndWith("…"));
            string kept = rules.Text.Substring(0, rules.Text.Length - 1);
            Assert.That(whole, Does.StartWith(kept));
            Assert.That(whole.Substring(kept.Length), Does.Match("^[ ·:,;-]"), "after a whole word: " + rules.Text);
            Assert.That(kept, Does.Not.Match("[ ·:,;-]$"));
            Assert.That(time.Text, Is.EqualTo("CLOSES IN 20:00"));
        }

        /// The mark glints in the first part of each 3.5 s and is drawn again only then, and once more after (GlintTicker).
        [Test]
        public void AMarkIsDrawnAgainOnlyWhileItGlints()
        {
            var mark = new PaidMark("PaidMark", 34f);
            Assert.That(mark.Follow(7_000), Is.True, "its glint begins");
            Assert.That(mark.Follow(7_790), Is.True);
            Assert.That(mark.Follow(7_810), Is.True, "over: once more, without it");
            Assert.That(mark.Follow(7_830), Is.False);
            Assert.That(mark.Follow(10_400), Is.False);
            Assert.That(mark.Follow(10_500), Is.True, "the next one");
            mark.Phase = 0.9;
            Assert.That(mark.Follow(11_290), Is.True, "(once more)");
            Assert.That(mark.Follow(11_310), Is.False);
            Assert.That(mark.Follow(13_050), Is.False);
            Assert.That(mark.Follow(13_100), Is.True, "0.9 s ahead of the others");
        }

        /// The cards' marks glint one after the other from the top, whichever room stands there; the tab over the list has the mark too.
        [Test]
        public void TheCardsMarksGlintOneAfterTheOther()
        {
            Open(Room("111111"), Room("222222"), Room("333333"));
            Assert.That(new[] { Card("111111").Q<PaidMark>().Phase, Card("222222").Q<PaidMark>().Phase, Card("333333").Q<PaidMark>().Phase }, Is.EqualTo(new[] { 0.0, 0.9, 1.8 }));
            Listed(Room("333333"), Room("222222"), Room("111111"));
            Follow();
            Assert.That(new[] { Card("333333").Q<PaidMark>().Phase, Card("222222").Q<PaidMark>().Phase, Card("111111").Q<PaidMark>().Phase }, Is.EqualTo(new[] { 0.0, 0.9, 1.8 }));
            Rect card = Card("333333").worldBound, mark = Card("333333").Q<PaidMark>().worldBound;
            Assert.That(Vector2.Distance(mark.center - card.position, new Vector2(70f, 72f)), Is.LessThan(1f), "in the badge");
            Assert.That(Card("333333").Q<PaidMark>().High, Is.EqualTo(88.8f).Within(1e-4f));
            UiButton tab = Button("RoomsKind_paid");
            Assert.That(Vector2.Distance(tab.Q<PaidMark>().worldBound.center - tab.worldBound.position, new Vector2(32f, 28f)), Is.LessThan(1f), "on the tab");
            Assert.That(Button("RoomsKind_free").Q<PaidMark>(), Is.Null);
        }
    }
}
