// room-pages lane, tests only: Assets/WolfArena/Tests/UI/RoomListTests.cs (EditMode, WolfArena.UI.Tests).
// The CUSTOM ROOM list under a finger (room_list.gd fill, row, build_bar, count_down): a room's row stays the same one while
// the other rooms come, go and change; a tap that began on it still joins it; a row that moved, or shows its host's next
// room, is not trusted at once; a finger drags the list from its rows; REFRESH counts to its end on whatever page it stands;
// the ID field takes numbers only; the head's plates (kind_tab). The page is laid out for real, on a panel, and pressed with
// real presses.
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    public sealed class RoomListTests
    {
        static long clock = 10_000_000;       // (REFRESH's countdown outlives a page: each test starts long after the one before)

        FakeRoomsLink link;
        FakeRoomsServer server;
        FakeAudio audio;
        UiFonts fonts;
        GodotWindow window;
        RoomsScreen page;
        string pasted;
        int clipboardReads;

        [SetUp]
        public void SetUp()
        {
            Services.Reset();
            RoomsHooks.ResetForTests();
            fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            audio = new FakeAudio();
            Services.Register<IAudio>(audio);
            clock += 1_000_000;
            link = new FakeRoomsLink();
            server = new FakeRoomsServer();
            pasted = "";
            clipboardReads = 0;
            window = new GodotWindow(fonts);
            page = new RoomsScreen(link, server, new RoomsEnv { Ticks = () => clock, ClipboardGet = () => { clipboardReads++; return pasted; } });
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

        static GDict Room(string code, string host, long filled = 1, long total = 4) => new GDict
        {
            ["code"] = code, ["id"] = host, ["name"] = "ROOM " + code, ["host"] = "HOST " + host, ["size"] = total / 2, ["filled"] = filled,
            ["total"] = total, ["pw"] = false, ["sv"] = 3L, ["playing"] = false, ["rules"] = "FIRST TO 5",
        };

        /// The list page with these rooms on it.
        void Open(params GDict[] rooms)
        {
            link.Listed.AddRange(rooms);
            page.Open("rooms");
            window.LayOut();
        }

        /// The rooms changed: the page follows (RoomsHost, every REFRESH_S).
        void Follow(long ms = 400)
        {
            clock += ms;
            page.Tick();
            window.LayOut();
        }

        VisualElement Row(string code)
        {
            var e = page.Q("PublicRoom_" + code);
            Assert.That(e, Is.Not.Null, "the row of " + code);
            return e;
        }

        /// The rows of the page as they stand, from the top.
        List<string> Rows()
        {
            var names = new List<string>();
            float y = -1f;
            foreach (var e in page.Q("RoomsList").Children())
            {
                names.Add(e.name);
                Assert.That(e.worldBound.y, Is.GreaterThan(y), e.name + " is under the one before");
                y = e.worldBound.y;
            }
            return names;
        }

        static List<string> Words(VisualElement row)
        {
            var art = row.Q<Canvas2D>("RowArt");
            art.Size = art.contentRect.size;                            // (what a repaint does first)
            art.Rebuild();
            var list = new List<string>();
            foreach (var t in art.Geometry.Texts)
                list.Add(t.Text);
            return list;
        }

        /// A side tab, the filter and PAID CUSTOM open the list again (room_list.gd: open): the look-up of a room tapped before ends with
        /// its line, its answer joins nothing; the list itself is not looked for anew.
        [TestCase("RoomsTab_2")]
        [TestCase("RoomsOpenOnly")]
        [TestCase("RoomsKind_paid")]
        public void ATabOpensTheListAgainAndEndsARoomsLookUp(string tab)
        {
            server.HoldCodes = true;
            Open(Room("111111", "h1"));
            Assert.That(link.Calls, Is.EqualTo(new[] { "lobby" }), "the list opened: the relay's lobby asked for");
            link.Calls.Clear();
            page.Flow.JoinPublic("444444", "", new GDict(), new GDict());
            Assert.That(page.NoteText, Is.EqualTo(RoomTexts.LookingAt("444444")));
            page.Q<UiButton>(tab).EmitPressed();
            Assert.That(page.NoteText, Is.EqualTo(""), "its line ended");
            server.CodeAsks[0](true, new List<object>());
            Assert.That(link.Calls, Is.Empty, "and joins nothing; the list is not looked for anew");
            Assert.That(page.Page, Is.EqualTo("rooms"));
        }

        /// The page closed and opened again looks for the rooms again.
        [Test]
        public void TheListOpenedAgainLooksForRoomsAgain()
        {
            Open();
            page.RemoveFromHierarchy();                                 // (the lobby closed it)
            link.Calls.Clear();
            window.Show(page);
            page.Open("rooms");
            Assert.That(link.Calls, Is.EqualTo(new[] { "lobby" }));
        }

        [Test]
        public void ARowStaysWhileOtherRoomsComeGoAndChange()
        {
            Open(Room("111111", "h1"), Room("222222", "h2"), Room("333333", "h3"));
            VisualElement one = Row("111111"), two = Row("222222");
            link.Listed[0]["filled"] = 2L;                              // (a card changed in place, as the hub's do)
            link.Listed[2] = Room("444444", "h4");                      // (the third closed, a new one opened)
            link.Listed.Add(Room("555555", "h5"));
            Follow();
            Assert.That(Rows(), Is.EqualTo(new[] { "PublicRoom_111111", "PublicRoom_222222", "PublicRoom_444444", "PublicRoom_555555" }));
            Assert.That(page.ShownRows, Is.EqualTo(new[] { "111111", "222222", "444444", "555555" }));
            Assert.That(Row("111111"), Is.SameAs(one), "its players changed: the same row");
            Assert.That(Row("222222"), Is.SameAs(two), "nothing of it changed: the same row");
            Assert.That(Words(one), Does.Contain("2 / 4"), "and it says what is true now");
            Assert.That(link.MovedMs, Is.LessThan(clock - 100_000), "no row stands elsewhere");

            link.Listed.Insert(0, link.Listed[1]);                      // (the second is the first now)
            link.Listed.RemoveAt(2);
            Follow();
            Assert.That(Rows(), Is.EqualTo(new[] { "PublicRoom_222222", "PublicRoom_111111", "PublicRoom_444444", "PublicRoom_555555" }));
            Assert.That(Row("111111"), Is.SameAs(one));
            Assert.That(Row("222222"), Is.SameAs(two));
            Assert.That(link.MovedMs, Is.EqualTo(clock), "they changed places");

            link.Listed.Clear();
            Follow();
            Assert.That(Rows(), Is.EqualTo(new[] { "RoomsEmpty" }), "no room is left");
            link.Listed.Add(Room("111111", "h1"));
            Follow();
            Assert.That(Rows(), Is.EqualTo(new[] { "PublicRoom_111111" }), "the empty list's words went with the first room");
        }

        /// The player's finger is on a row's join mark while the list changes round it: letting go joins that room.
        [Test]
        public void ATapJoinsItsRoomWhateverTheOtherRoomsDoMeanwhile([Values] bool touch)
        {
            Open(Room("111111", "h1"), Room("222222", "h2"));
            Vector2 at = page.Q("PublicJoin_222222").worldBound.center;
            Press.Down(page, at, touch);
            link.Listed[0]["filled"] = 3L;
            link.Listed.Add(Room("333333", "h3"));
            Follow();
            Assert.That(Rows().Count, Is.EqualTo(3), "the list followed");
            Press.Up(page, at, touch);
            Assert.That(link.Calls, Does.Contain("join:222222::card"));
        }

        /// The same on the rest of the row: its details open.
        [Test]
        public void ATapOnARowOpensItsDetailsWhateverTheOtherRoomsDoMeanwhile()
        {
            Open(Room("111111", "h1"), Room("222222", "h2"));
            Vector2 at = page.Q("PublicRoomOpen_111111").worldBound.center;
            Press.Down(page, at, true);
            link.Listed.RemoveAt(1);
            link.Listed.Add(Room("333333", "h3"));
            Follow();
            Press.Up(page, at, true);
            Assert.That(page.Q("RoomDetails"), Is.Not.Null);
            Assert.That(link.Calls, Has.None.StartsWith("join:"));
        }

        /// A row above went: this one stands where another was. A tap at once is aimed at that one: it says so and joins nothing
        /// (lobby_friends.gd room_tapped, NetRooms.moved_ms).
        [Test]
        public void ARowThatMovedIsNotTrustedAtOnce()
        {
            Open(Room("111111", "h1"), Room("222222", "h2"));
            VisualElement two = Row("222222");
            link.Listed.RemoveAt(0);
            Follow();
            Assert.That(Row("222222"), Is.SameAs(two));
            Assert.That(link.MovedMs, Is.EqualTo(clock));
            Press.TapOn(page.Q("PublicJoin_222222"), true);
            Assert.That(link.Calls, Has.None.StartsWith("join:"));
            Assert.That(page.NoteText, Is.EqualTo("THE LIST JUST MOVED: TAP THE ROOM AGAIN"));
            clock += 1000;
            Press.TapOn(page.Q("PublicJoin_222222"), true);
            Assert.That(link.Calls, Does.Contain("join:222222::card"));
        }

        /// A host closed its room and opened another: the same row shows the new one, and a tap joins that one.
        [Test]
        public void AHostsNextRoomIsInItsRow()
        {
            Open(Room("111111", "h1"), Room("222222", "h2"));
            VisualElement one = Row("111111");
            link.Listed[0] = Room("999999", "h1");
            Follow();
            Assert.That(Row("999999"), Is.SameAs(one));
            Assert.That(page.Q("PublicRoom_111111"), Is.Null);
            Assert.That(page.ShownRows, Is.EqualTo(new[] { "999999", "222222" }));
            Assert.That(Words(one), Does.Contain("ID:999999"));
            Assert.That(link.MovedMs, Is.EqualTo(clock), "a finger aimed at the room before it");
            clock += 1000;
            Press.TapOn(page.Q("PublicJoin_999999"), true);
            Assert.That(link.Calls, Does.Contain("join:999999::card"));
        }

        /// The rows fill the list: a finger that drags it starts on one of them (ui.gd drag_scroll), and joins nothing.
        [Test]
        public void AFingerDragsTheListFromItsRows()
        {
            for (int i = 0; i < 12; i++)
                link.Listed.Add(Room((100000 + i).ToString(System.Globalization.CultureInfo.InvariantCulture), "h" + i));
            Open();
            var scroll = page.Q<UiScroll>("RoomsScroll");
            scroll.UpdateScrollbars();
            foreach (string from in new[] { "PublicJoin_100002", "PublicRoomOpen_100001" })
            {
                scroll.ScrollVertical = 0f;
                window.LayOut();
                Vector2 at = page.Q(from).worldBound.center;
                Press.Down(page, at, true);
                Assert.That(scroll.Dragging, Is.True, from + " lets the list have the finger");
                scroll.Move(at + new Vector2(0f, -60f));
                scroll.Move(at + new Vector2(0f, -200f));
                Assert.That(scroll.ScrollVertical, Is.GreaterThan(100f), from);
                Press.Up(page, at + new Vector2(0f, -200f), true);
            }
            link.Listed.Add(Room("200000", "h20"));
            Follow();
            scroll.ScrollVertical = float.MaxValue;
            window.LayOut();
            Vector2 late = page.Q("PublicJoin_200000").worldBound.center;
            Press.Down(page, late, true);
            Assert.That(scroll.Dragging, Is.True, "a row that came later too");
            scroll.Move(late + new Vector2(0f, 400f));       // a phone sends a finger's way before it says that it is up
            Press.Up(page, late + new Vector2(0f, 400f), true);
            Assert.That(link.Calls, Has.None.StartsWith("join:"));
            Assert.That(page.Q("RoomDetails"), Is.Null);
        }

        /// What REFRESH shows now: "" (its two arrows) or the seconds left.
        string RefreshShows()
        {
            var b = page.Q<UiButton>("RoomsRefresh");
            var art = b.Q<Canvas2D>("Glyph");
            Assert.That(art, Is.Not.Null, "REFRESH is its drawn mark, no word");
            Assert.That(b.text, Is.EqualTo(""));
            art.Size = art.contentRect.size;
            art.Rebuild();
            Assert.That(art.Geometry.VertexCount + art.Geometry.Texts.Count, Is.GreaterThan(0), "its arrows or its seconds");
            string shown = "";
            foreach (var t in art.Geometry.Texts)
                shown += t.Text;
            Assert.That(b.Disabled, Is.EqualTo(shown != ""), "dimmed while it counts");
            return shown;
        }

        /// REFRESH counts its seconds down to the end whatever page stands meanwhile (another tab, the create page and back), and
        /// refreshes again then (room_list.gd count_down). It stood still for good on a page built after the tap.
        [Test]
        public void RefreshCountsToItsEndWhateverPageStands()
        {
            Open(Room("111111", "h1"));
            Assert.That(RefreshShows(), Is.EqualTo(""));
            page.Q<UiButton>("RoomsRefresh").EmitPressed();
            Assert.That(link.Calls.FindAll(c => c == "refresh").Count, Is.EqualTo(1));
            Assert.That(RefreshShows(), Is.EqualTo("10"));
            Follow(2500);
            Assert.That(RefreshShows(), Is.EqualTo("8"));
            page.Q<UiButton>("RoomsTab_2").EmitPressed();
            window.LayOut();
            Assert.That(RefreshShows(), Is.EqualTo("8"), "the page of another tab");
            Follow(5000);
            Assert.That(RefreshShows(), Is.EqualTo("3"), "counts on there");
            page.Flow.CreatePage(false);
            Follow(1000);
            page.Open("rooms");
            window.LayOut();
            Assert.That(RefreshShows(), Is.EqualTo("2"));
            Follow(1600);
            Assert.That(RefreshShows(), Is.EqualTo(""), "at its end the arrows again");
            page.Q<UiButton>("RoomsRefresh").EmitPressed();
            Assert.That(link.Calls.FindAll(c => c == "refresh").Count, Is.EqualTo(2));
        }

        static void AssertNumber(UiLineEdit le, string name)
        {
            Assert.That(le, Is.Not.Null, name);
            Assert.That(le.keyboardType, Is.EqualTo(TouchScreenKeyboardType.NumberPad), name + " opens the number keyboard");
            Assert.That(le.MaxLength, Is.EqualTo(6), name);
            le.Text = "1a2 34";
            le.EmitTextChanged();
            Assert.That(le.Text, Is.EqualTo("1234"), name + " keeps the digits of what is typed or pasted");
        }

        /// A room's ID and a room's password are numbers: the phone shows the number keyboard for them (it showed the letters), and
        /// nothing else stays in the field (lobby_friends.gd _text_field's digits_only, room_create.gd's PASSWORD).
        [Test]
        public void NumbersAreTypedOnTheNumberKeyboard()
        {
            GDict locked = Room("111111", "h1");
            locked["pw"] = true;
            Open(locked);
            AssertNumber(page.Q<UiLineEdit>("RoomsIdField"), "the list's room ID");
            pasted = "ROOM ID: 48-39-20!";
            page.Q<UiButton>("RoomsPaste").EmitPressed();
            Assert.That(page.Q<UiLineEdit>("RoomsIdField").Text, Is.EqualTo("483920"));
            page.Q<UiButton>("PublicJoin_111111").EmitPressed();
            AssertNumber(page.Q<UiLineEdit>("RoomPinAsk"), "a locked room's password");
            page.Q<UiButton>("RoomPinJoin").EmitPressed();
            Assert.That(link.Calls, Does.Contain("join:111111:1234:card"));
            page.Flow.CreatePage(false);
            AssertNumber(page.Q<UiLineEdit>("RoomPin"), "the own room's password");
            Assert.That(page.Flow.Draft.Pin, Is.EqualTo("1234"), "the draft has it");
        }

        /// Not as in the Godot game, whose PASTE put the first six digits of any text into the field and left the password behind: an
        /// invitation is joined at once, with its password; so is a room's ID alone. The clipboard is read at the tap only.
        [Test]
        public void ACopiedInvitationIsJoinedAtOnce()
        {
            Open(Room("111111", "h1"));
            Assert.That(page.Q<UiButton>("RoomsPaste").text, Is.EqualTo("PASTE"));
            pasted = RoomTexts.InviteText("482913", true, "9044", "https://downloads.example.invalid/v24");
            Follow();
            Assert.That(clipboardReads, Is.EqualTo(0));
            page.Q<UiButton>("RoomsPaste").EmitPressed();
            Assert.That(link.Calls, Does.Contain("join:482913:9044:-"));
            Assert.That(clipboardReads, Is.EqualTo(1));
            link.Calls.Clear();
            page.Open("rooms");
            pasted = "482913";
            page.Q<UiButton>("RoomsPaste").EmitPressed();
            Assert.That(link.Calls, Does.Contain("join:482913::-"), "an ID alone");
            link.Calls.Clear();
            GDict locked = Room("222222", "h2");
            locked["pw"] = true;
            link.Listed.Add(locked);
            page.Open("rooms");
            pasted = RoomTexts.ShareRoom("222222", true, "1234");
            page.Q<UiButton>("RoomsPaste").EmitPressed();
            Assert.That(link.Calls, Does.Contain("join:222222:1234:card"), "a listed room: nobody is asked for the password that came with it");
            link.Calls.Clear();
            page.Open("rooms");
            pasted = RoomTexts.ShareRoom("222222", false, "");
            page.Q<UiButton>("RoomsPaste").EmitPressed();
            Assert.That(link.Calls, Has.None.StartsWith("join:"));
            Assert.That(page.Q<UiLineEdit>("RoomPinAsk"), Is.Not.Null, "none came with it: it is asked for");
        }

        [Test]
        public void ALongerNumberIsNoRoomAndIsNotPasted()
        {
            Open(Room("111111", "h1"));
            foreach (string text in new[] { "+00 12345 67890", "1234567890", "4829", "HELLO", "", null })
            {
                pasted = text;
                page.Q<UiButton>("RoomsPaste").EmitPressed();
                Assert.That(page.Q<Label>("RoomsNote").text, Is.EqualTo(RoomTexts.NOTHING_TO_PASTE), text ?? "null");
                Assert.That(page.Q<UiLineEdit>("RoomsIdField").Text, Is.EqualTo(""), text ?? "null");
            }
            Assert.That(link.Calls, Has.None.StartsWith("join:"));
            pasted = RoomTexts.ShareRoom("111111", true, "1234");
            link.Listed[0]["filled"] = 4L;
            page.Q<UiButton>("RoomsPaste").EmitPressed();
            Assert.That(page.Q<Label>("RoomsNote").text, Is.EqualTo("ROOM 111111 IS FULL"), "what a typed ID would be told");
            Assert.That(link.Calls, Has.None.StartsWith("join:"));
            Assert.That(page.Q<UiLineEdit>("RoomsIdField").Text, Is.EqualTo("111111"), "it stands in the field to try again");
        }

        /// JOIN is a word, not a magnifier, and teal only when it has a whole ID to join.
        [Test]
        public void JoinIsTealOnceAWholeIdStandsInTheField()
        {
            Open(Room("111111", "h1"));
            Color Ground() => ((StyleBoxFlat)page.Q<UiButton>("RoomsJoin").GetThemeStyleboxOverride("normal")).BgColor;
            var field = page.Q<UiLineEdit>("RoomsIdField");
            Assert.That(page.Q<UiButton>("RoomsJoin").text, Is.EqualTo("JOIN"));
            Assert.That(Ground(), Is.Not.EqualTo(UiKit.ACCENT));
            page.Q<UiButton>("RoomsJoin").EmitPressed();
            Assert.That(page.Q<Label>("RoomsNote").text, Is.EqualTo(RoomTexts.ENTER_ID), "before that it says what is missing");
            foreach (var (text, teal) in new[] { ("48291", false), ("482913", true), ("48291", false), ("482913", true) })
            {
                field.Text = text;
                field.EmitTextChanged();
                Assert.That(Ground() == UiKit.ACCENT, Is.EqualTo(teal), text);
            }
            page.Q<UiButton>("RoomsJoin").EmitPressed();
            Assert.That(link.Calls, Does.Contain("join:482913::-"));
        }

        /// A plate over the list: its word at `x` in `ink`, on `plate`.
        void AssertPlate(string name, string word, float w, float x, Color ink, Color plate, bool on)
        {
            var b = page.Q<UiButton>(name);
            Assert.That(b.worldBound.size, Is.EqualTo(new Vector2(w, 56f)), name);
            Assert.That(b.text, Is.EqualTo(""), name + " draws its word");
            Assert.That(UiLayout.GetMeta(b, "on"), Is.EqualTo(on), name);
            var art = b.Q<Canvas2D>("Glyph");
            Assert.That(art, Is.Not.Null, name + " is drawn");
            art.Size = art.contentRect.size;
            art.Rebuild();
            Assert.That(art.Geometry.Texts.Count, Is.EqualTo(1), name);
            var t = art.Geometry.Texts[0];
            Assert.That((t.Text, t.Color, t.FontSize, t.FontKind, t.Position.x), Is.EqualTo((word, ink, 21, "heavy", x)), name);
            Assert.That(art.Geometry.Colors[0], Is.EqualTo(plate), name);
            bool foot = false;
            for (int i = 0; i < art.Geometry.VertexCount; i++)
                foot |= art.Geometry.Colors[i] == UiKit.ACCENT_EDGE && art.Geometry.Positions[i] == new Vector2(0f, 56f);
            Assert.That(foot, Is.EqualTo(on), name + ": its darker foot while its list is shown");
        }

        /// The head over the list (room_list.gd build_head, kind_tab): CUSTOM ROOM and PAID CUSTOM as plates, the one whose list is shown
        /// filled over a darker foot, PAID CUSTOM in gold behind its mark; the count beside them; ALL ROOMS as a field with its caret.
        [Test]
        public void TheHeadLooksAsInTheGame()
        {
            Open(Room("111111", "h1"));
            AssertPlate("RoomsKind_free", "CUSTOM ROOM", 220f, 16f, UiKit.INK, UiKit.ACCENT, true);
            AssertPlate("RoomsKind_paid", "PAID CUSTOM", 250f, 56f, PaidArt.GOLD_HI, RoomsScreen.GOLD_DARK, false);
            var count = page.Q<Label>("RoomsCount");
            Assert.That(count.text, Is.EqualTo("1 OPEN"));
            Assert.That(count.worldBound.center.y, Is.EqualTo(page.Q("RoomsKind_free").worldBound.center.y).Within(1f), "in the middle of the row, as the plates' words");
            var only = page.Q<UiButton>("RoomsOpenOnly");
            Assert.That(only.text, Is.EqualTo("ALL ROOMS"));
            Assert.That(only.worldBound.size, Is.EqualTo(new Vector2(230f, 56f)));
            Assert.That(only.style.unityTextAlign.value, Is.EqualTo(TextAnchor.MiddleLeft), "a field: its caret at its right end");
            only.EmitPressed();
            Assert.That(page.Q<UiButton>("RoomsOpenOnly").text, Is.EqualTo("OPEN ONLY"));

            audio.Played.Clear();
            page.Q<UiButton>("RoomsKind_free").EmitPressed();
            Assert.That(audio.Played, Is.Empty, "its list is shown already");
            page.Q<UiButton>("RoomsKind_paid").EmitPressed();
            window.LayOut();
            Assert.That(audio.Played, Is.EqualTo(new[] { ("ui_select", -6.0) }));
            AssertPlate("RoomsKind_free", "CUSTOM ROOM", 220f, 16f, UiKit.TEXT, UiKit.TAB_DARK, false);
            AssertPlate("RoomsKind_paid", "PAID CUSTOM", 250f, 56f, UiKit.INK, PaidArt.GOLD_HI, true);
        }

        /// A row is its two buttons and one drawing: nothing under the drawing that nobody sees (60 rows can be listed).
        [Test]
        public void ARowIsTwoButtonsAndItsDrawing()
        {
            Open(Room("111111", "h1"));
            VisualElement row = Row("111111");
            Assert.That(row.childCount, Is.EqualTo(3));
            Assert.That(row.Q("PublicRoomOpen_111111").childCount, Is.EqualTo(0));
            Assert.That(row.Q("PublicJoin_111111").childCount, Is.EqualTo(0));
            Assert.That(row.Q<UiButton>("PublicJoin_111111").text, Is.EqualTo(""));
            Assert.That(Words(row), Is.EqualTo(new[] { "CARGO CAGE", "ROOM 111111", "ID:111111", "HOST HOST h1", "LONE WOLF", "FIRST TO 5", "DUO", "1 / 4", "JOIN" }));
        }
    }
}
