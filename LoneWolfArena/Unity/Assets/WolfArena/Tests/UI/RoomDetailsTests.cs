// room-pages lane, tests only: Assets/WolfArena/Tests/UI/RoomDetailsTests.cs (EditMode, WolfArena.UI.Tests).
// VIEW DETAILS (room_details.gd): a tap anywhere outside the sheet closes it, as its X and Android back do; it stands as in the
// game on the smallest and the widest screen, with every rule of a full SQUAD room readable; it follows the room while it is
// read; JOIN closes it and joins. Laid out for real, on a panel, and pressed with real presses.
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    public sealed class RoomDetailsTests
    {
        const float NEAR = 0.6f;            // (UI Toolkit rounds a place to the pixel)

        FakeRoomsLink link;
        FakeRoomsServer server;
        FakeAudio audio;
        UiFonts fonts;
        GodotWindow window;
        RoomsScreen page;
        long clock;

        [SetUp]
        public void SetUp()
        {
            Services.Reset();
            RoomsHooks.ResetForTests();
            fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            audio = new FakeAudio();
            Services.Register<IAudio>(audio);
            link = new FakeRoomsLink();
            server = new FakeRoomsServer();
            clock = 5_000_000;
            page = new RoomsScreen(link, server, new RoomsEnv { Ticks = () => clock });
        }

        [TearDown]
        public void TearDown()
        {
            page.Drop();
            window?.Dispose();
            window = null;
            RoomsHooks.ResetForTests();
            Services.Reset();
            fonts.Dispose();
        }

        static GDict Room(long size, long filled, GDict rules = null) => new GDict
        {
            ["code"] = "483920", ["id"] = "h7", ["name"] = "neo wolf den", ["host"] = "NEO WOLF 7", ["size"] = size, ["filled"] = filled,
            ["total"] = 2 * size, ["pw"] = false, ["sv"] = 3L, ["playing"] = false, ["rules"] = "FIRST TO 5", ["full_rules"] = rules ?? RoomRules.Classic(size),
        };

        /// The list with one room, its details open, on a screen of `w` x `h`.
        VisualElement Open(GDict room, int w = UiRoot.VIEWPORT_WIDTH, int h = UiRoot.VIEWPORT_HEIGHT)
        {
            window ??= new GodotWindow(fonts, w, h);
            window.Show(page);
            link.Listed.Clear();
            link.Listed.Add(room);
            page.Open("rooms");
            page.Q<UiButton>("PublicRoomOpen_" + GV.Str(room["code"])).EmitPressed();
            window.LayOut();
            Assert.That(page.Q("RoomDetails"), Is.Not.Null);
            return page.Q("RoomDetails");
        }

        VisualElement Sheet
        {
            get
            {
                var e = page.Q("DetailsPanel");
                Assert.That(e, Is.Not.Null, "the sheet");
                return e;
            }
        }

        string Word(string name)
        {
            var l = page.Q<Label>(name);
            Assert.That(l, Is.Not.Null, name + " is there");
            return l.text;
        }

        /// A finger anywhere on the dimmed page closes the sheet, and presses nothing of the page under it; on the sheet itself it does not.
        [Test]
        public void ATapOutsideTheSheetClosesIt([Values] bool touch)
        {
            Open(Room(1, 1));
            Rect sheet = Sheet.worldBound;
            Press.Tap(page, sheet.center, touch);
            Press.Tap(page, page.Q("DetailsRules").worldBound.center, touch);
            Press.Tap(page, page.Q("DetailsName").worldBound.center, touch);
            Assert.That(page.Q("RoomDetails"), Is.Not.Null, "a tap on the sheet keeps it");
            long size = page.Flow.RoomsSize;
            foreach (Vector2 at in new[] { new Vector2(sheet.xMin - 12f, sheet.center.y), page.Q("RoomsTab_2").worldBound.center + new Vector2(-60f, 0f),
                page.Q("RoomsCreate").worldBound.center, new Vector2(sheet.center.x, sheet.yMin - 12f) })
            {
                audio.Played.Clear();
                Open(Room(1, 1));
                audio.Played.Clear();
                Assert.That(Sheet.worldBound.Contains(at), Is.False, at + " is outside the sheet");
                Press.Tap(page, at, touch);
                Assert.That(page.Q("RoomDetails"), Is.Null, "a tap at " + at + " closes it");
                Assert.That(audio.Played.Count, Is.EqualTo(1));
                Assert.That(audio.Played[0].Item1, Is.EqualTo("ui_click"));
            }
            Assert.That(page.Flow.RoomsSize, Is.EqualTo(size), "no tab was pressed");
            Assert.That(page.Page, Is.EqualTo("rooms"), "nor CREATE");
            Assert.That(link.Calls, Has.None.StartsWith("join:"));
        }

        [Test]
        public void TheXAndAndroidBackCloseIt()
        {
            Open(Room(1, 1));
            page.Q<UiButton>("DetailsClose").EmitPressed();
            Assert.That(page.Q("RoomDetails"), Is.Null);
            Open(Room(1, 1));
            page.Back();
            Assert.That(page.Q("RoomDetails"), Is.Null);
            Assert.That(page.Page, Is.EqualTo("rooms"), "the list stands");
        }

        /// VIEW DETAILS is a sheet of the page (room_details.gd adds it to the page's own modal), not a page or a popup in its place: the
        /// page's line stays under it and after it, and the look-up of a room tapped before goes on: its answer joins the room, with
        /// the sheet still open too.
        [Test]
        public void ItEndsNeitherThePagesLineNorARoomsLookUp([Values] bool open)
        {
            server.HoldCodes = true;
            Open(Room(1, 1));
            page.Back();
            string line = RoomTexts.LookingAt("444444");
            page.Flow.JoinPublic("444444", "", new GDict(), new GDict());
            page.Q<UiButton>("PublicRoomOpen_483920").EmitPressed();
            Assert.That(page.Q("RoomDetails"), Is.Not.Null);
            Assert.That(page.NoteText, Is.EqualTo(line), "under the sheet");
            if (!open)
                page.Back();
            Assert.That(page.NoteText, Is.EqualTo(line));
            server.CodeAsks[0](true, new List<object>());
            Assert.That(link.Calls, Does.Contain("join:444444::-"));
            Assert.That(page.Q("RoomDetails"), Is.Null, "the room's page in its place");
            Assert.That(page.Page, Is.EqualTo("room"));
        }

        static readonly object[] SCREENS = { new object[] { 1280, 720 }, new object[] { 1600, 720 }, new object[] { 1280, 960 } };

        /// A full SQUAD room with rules of its own and the widest names, the most a free room's sheet shows: in the middle, all of it on
        /// the screen and inside the sheet, nothing over anything else.
        [TestCaseSource(nameof(SCREENS))]
        public void TheSheetStandsAsInTheGame(int w, int h)
        {
            GDict rules = RoomRules.Classic(4);
            rules["hp"] = 100L;
            GDict e = Room(4, 8, rules);
            e["pw"] = true;
            e["name"] = "THE LONGEST NAME OF A ROOM A PLAYER CAN TYPE HERE";
            e["host"] = new string('W', GameState.NAME_MAX);
            Open(e, w, h);
            Rect p = Sheet.worldBound;
            Assert.That(p.width, Is.EqualTo(Mathf.Min(1180f, w - 64f)).Within(NEAR));
            Assert.That(p.center.x, Is.EqualTo(w * 0.5f).Within(1f));
            Assert.That(p.center.y, Is.EqualTo(h * 0.5f).Within(1f));
            Assert.That(p.yMin, Is.GreaterThanOrEqualTo(0f), "all of it on the screen");
            // (ui.gd box: its margin at the sides, 0.6 of it over and under)
            var inside = Rect.MinMaxRect(p.xMin + 22f - NEAR, p.yMin + 13.2f - NEAR, p.xMax - 22f + NEAR, p.yMax - 13.2f + NEAR);
            var shown = new List<VisualElement>();
            Sheet.Query<VisualElement>().Where(v => (v is Label l && l.text != "") || v is UiButton).ForEach(v =>
            {
                for (VisualElement up = v; up != Sheet; up = up.parent)
                    if (!UiLayout.IsVisible(up) || (up != v && up is UiButton))
                        return;                 // (hidden, or a button's own word)
                shown.Add(v);
            });
            Assert.That(shown.Count, Is.GreaterThan(40), "eight places and eleven rules among them");
            for (int i = 0; i < shown.Count; i++)
            {
                Rect r = shown[i].worldBound;
                string what = shown[i].name + " \"" + (shown[i] as Label)?.text + "\" " + r;
                Assert.That(r.xMin >= inside.xMin && r.xMax <= inside.xMax && r.yMin >= inside.yMin && r.yMax <= inside.yMax, Is.True, what + " is in " + inside);
                for (int k = i + 1; k < shown.Count; k++)
                {
                    Rect o = shown[k].worldBound;
                    float over = Mathf.Min(r.xMax, o.xMax) - Mathf.Max(r.xMin, o.xMin), down = Mathf.Min(r.yMax, o.yMax) - Mathf.Max(r.yMin, o.yMin);
                    Assert.That(over > NEAR && down > NEAR, Is.False, what + " and " + shown[k].name + " " + o + " do not lie over each other");
                }
            }
            Rect map = page.Q("DetailsMap").worldBound;
            Assert.That(map.size, Is.EqualTo(new Vector2(260f, 128f)));
            Assert.That(map.x, Is.EqualTo(p.x + 22f).Within(NEAR));
            Assert.That(page.Q("DetailsFree").worldBound.x, Is.EqualTo(map.xMax + 26f).Within(NEAR), "the entry's column");
            Rect players = page.Q("DetailsPlayers").worldBound;
            Assert.That(players.x, Is.EqualTo(map.xMax + 26f + 320f + 26f).Within(NEAR));
            Assert.That(players.xMax, Is.EqualTo(p.xMax - 22f).Within(NEAR));
            Rect join = page.Q("DetailsJoin").worldBound;
            Assert.That(join.width, Is.EqualTo(330f).Within(NEAR));
            Assert.That(join.height, Is.EqualTo(64f).Within(NEAR));
            Assert.That(join.xMax, Is.EqualTo(p.xMax - 22f).Within(NEAR));
            Rect x = page.Q("DetailsClose").worldBound;
            Assert.That(x.width >= 56f - NEAR && x.height >= 56f - NEAR, Is.True, "X is big enough for a finger");
            for (int i = 0; i < 8; i++)
                Assert.That(page.Q("DetailsSlot_" + i).worldBound.height, Is.EqualTo(38f).Within(NEAR));
            VisualElement first = page.Q("DetailsSlot_0");
            Assert.That(first.Q("Host").worldBound.xMax, Is.EqualTo(first.worldBound.xMax - 10f).Within(NEAR), "the host's mark at the end of its place, the name cut before it");
        }

        /// Every part of a free room, in Godot's words and colours.
        [Test]
        public void TheSheetSaysAllAboutARoom()
        {
            GDict rules = RoomRules.Classic(2);
            rules["hp"] = 100L;
            GDict e = Room(2, 2, rules);
            e["pw"] = true;
            Open(e);
            Assert.That(Word("DetailsName"), Is.EqualTo("NEO WOLF DEN"));
            Assert.That(Word("DetailsIdHost"), Is.EqualTo("ROOM ID 483920   ·   HOST NEO WOLF 7"));
            Assert.That(Word("DetailsState"), Is.EqualTo("OPEN"));
            Assert.That(page.Q<Label>("DetailsState").style.color.value, Is.EqualTo(new Color(0.38f, 0.86f, 0.44f)), "green");
            Assert.That(Word("DetailsMode"), Is.EqualTo("LONE WOLF"));
            Assert.That(Word("DetailsSize"), Is.EqualTo("DUO  ·  2 VS 2"));
            Assert.That(Word("DetailsPassword"), Is.EqualTo("YES"));
            Assert.That(page.Q("DetailsLock"), Is.Not.Null, "with its padlock");
            Assert.That(Word("DetailsFree"), Is.EqualTo("FREE"));
            Assert.That(Word("DetailsFreeNote"), Is.EqualTo("No entry fee and no prize: just the match."));
            Assert.That(Word("DetailsCount"), Is.EqualTo("2 / 4"));
            var names = new List<string>();
            for (int i = 0; i < 4; i++)
            {
                VisualElement place = page.Q("DetailsSlot_" + i);
                names.Add(place.Q<Label>("Name").text + (UiLayout.IsVisible(place.Q("Host")) ? " " + place.Q<Label>("Host").text : ""));
            }
            Assert.That(names, Is.EqualTo(new[] { "NEO WOLF 7 HOST", "PLAYER", "OPEN", "OPEN" }));
            Assert.That(page.Q("DetailsSlot_2").Q<Label>("Name").style.color.value, Is.EqualTo(new Color(1f, 1f, 1f, 0.38f)), "a free place, dim");
            Assert.That(Word("DetailsRulesHint"), Is.EqualTo("YELLOW: CHANGED FROM CLASSIC"));
            Assert.That(page.Query<Label>().Where(l => l.name.StartsWith("RuleValue_", System.StringComparison.Ordinal)).ToList().Count, Is.EqualTo(11));
            Assert.That(Word("RuleValue_hp"), Is.EqualTo("100"));
            Assert.That(page.Q<Label>("RuleValue_hp").style.color.value, Is.EqualTo(UiKit.ACCENT));
            Assert.That(Word("DetailsNote"), Is.EqualTo("The host's password is asked when you join."));
            Assert.That(JoinShows(), Is.EqualTo("JOIN"));
        }

        /// What the JOIN button shows: its face while it can be pressed, else the state's words.
        string JoinShows()
        {
            var b = page.Q<UiButton>("DetailsJoin");
            VisualElement face = b.Q("JoinFace");
            Assert.That(face, Is.Not.Null, "JOIN's face");
            Assert.That(UiLayout.IsVisible(face), Is.EqualTo(!b.Disabled));
            if (b.Disabled)
                return b.text;
            Assert.That(b.text, Is.EqualTo(""));
            string words = "";
            face.Query<Label>().ForEach(l => words += UiLayout.IsVisible(l) ? (words == "" ? "" : " ") + l.text : "");
            return words;
        }

        /// Its sheet follows the room each second: players that come, a match that starts, the room closed.
        [Test]
        public void TheSheetFollowsItsRoom()
        {
            Open(Room(1, 1));
            link.Listed[0]["filled"] = 2L;
            page.DetailsTick();
            Assert.That(page.DetailsState, Is.EqualTo("full"));
            Assert.That(Word("DetailsCount"), Is.EqualTo("2 / 2"));
            Assert.That(Word("DetailsState"), Is.EqualTo("ROOM FULL"));
            Assert.That(page.Q<Label>("DetailsState").style.color.value, Is.EqualTo(UiColor.Lightened(UiKit.BAD, 0.3f)));
            Assert.That(page.Q<UiButton>("DetailsJoin").Disabled, Is.True);
            Assert.That(JoinShows(), Is.EqualTo("ROOM FULL"));
            Assert.That(Word("DetailsNote"), Is.EqualTo("Every place is taken. If one frees up, JOIN opens again."));
            link.Listed[0]["playing"] = true;
            page.DetailsTick();
            Assert.That(Word("DetailsState"), Is.EqualTo("PLAYING A MATCH"));
            Assert.That(page.Q<Label>("DetailsState").style.color.value, Is.EqualTo(RoomsScreen.PLAYING_GOLD));
            link.Listed.Clear();
            page.DetailsTick();
            Assert.That(Word("DetailsState"), Is.EqualTo("ROOM CLOSED"));
        }

        /// While the paid rooms do not show, a free room's sheet says nothing of an entry fee, and its players stand right beside the map;
        /// the open sheet has it as soon as they show (the server's settings came).
        [Test]
        public void AFreeRoomsSheetNamesNoEntryFeeWhileThePaidRoomsDoNotShow()
        {
            List<string> Fee()
            {
                window.LayOut();
                return new PageTexts(Sheet).All.ConvertAll(t => t.Text).FindAll(t => t == "ENTRY FEE" || t == "FREE" || t == RoomTexts.FREE_NOTE);
            }
            server.PaidOn = false;
            Open(Room(4, 7));
            Assert.That(Fee(), Is.Empty);
            Rect map = page.Q("DetailsMap").worldBound, players = page.Q("DetailsPlayers").worldBound;
            Assert.That(players.x, Is.EqualTo(map.xMax + 26f).Within(NEAR), "no empty column between them");
            Assert.That(players.xMax, Is.EqualTo(Sheet.worldBound.xMax - 22f).Within(NEAR));
            server.PaidOn = true;
            page.DetailsTick();
            Assert.That(Fee(), Is.EqualTo(new[] { "ENTRY FEE", "FREE", RoomTexts.FREE_NOTE }));
            Assert.That(page.Q("DetailsPlayers").worldBound.x, Is.EqualTo(map.xMax + 26f + 320f + 26f).Within(NEAR), "the columns as in the game");
        }

        static GDict Paid(long size, long paid, long fee) => new GDict
        {
            ["tid"] = "t1", ["code"] = "483920", ["host"] = "h7", ["host_name"] = "NEO WOLF 7", ["fee"] = fee, ["size"] = size, ["paid"] = paid,
            ["total"] = 2 * size, ["name"] = "gold den", ["pw"] = false, ["rules"] = "",
        };

        /// A PAID CUSTOM room's sheet has its money parts in the same places, and even a SQUAD's fits the smallest screen (its X and JOIN
        /// lay off it).
        [Test]
        public void APaidRoomsSheetFitsTheScreen([Values(1L, 4L)] long size)
        {
            window = new GodotWindow(fonts);
            window.Show(page);
            server.CoinsNow = server.Total = 100;
            server.Open.Add(Paid(size, 1, 10));
            page.Flow.RoomsPaid = true;
            page.Open("rooms");
            page.Q<UiButton>("PaidDetails_483920").EmitPressed();
            window.LayOut();
            Rect p = Sheet.worldBound;
            Assert.That(p.yMin >= 0f && p.yMax <= 720f, Is.True, p + ": all of it on the screen");
            Assert.That(Word("DetailsName"), Is.EqualTo("GOLD DEN"));
            Assert.That(page.Q("DetailsFree"), Is.Null);
            foreach (string part in new[] { "DetailsMark", "DetailsEntry", "DetailsPoolHead", "DetailsPool", "DetailsShare", "DetailsRefund", "DetailsWallet",
                "DetailsNote", "DetailsClose", "DetailsJoin" })
            {
                Assert.That(page.Q(part), Is.Not.Null, part);
                Rect r = page.Q(part).worldBound;
                Assert.That(r.xMin >= p.xMin && r.xMax <= p.xMax && r.yMin >= p.yMin && r.yMax <= p.yMax, Is.True, part + " " + r + " is on the sheet " + p);
            }
            Assert.That(page.Q("DetailsEntry").Q<Label>("Text").text, Is.EqualTo("10 COINS"));
            Assert.That(page.Q("DetailsEntry").worldBound.x, Is.EqualTo(p.x + 22f + 260f + 26f).Within(NEAR));
            Assert.That(page.Q("DetailsPool").Q<Label>("Text").text, Is.EqualTo((size * 20) + " DIAMONDS"));
            Assert.That(page.Q("DetailsCoins").Q<Label>("Text").text, Is.EqualTo("100 COINS"));
            Assert.That(JoinShows(), Is.EqualTo("JOIN FOR 10"));
        }

        /// `n` seconds of the open sheet (its look at the room once a second).
        void Seconds(int n)
        {
            for (int i = 0; i < n; i++)
            {
                clock += 1000;
                page.DetailsTick();
            }
        }

        /// The server's page of a paid room is asked for every 8 s, and once at once when a new list says that the room is gone or that its
        /// players changed. (A room that was gone was asked for every second.)
        [Test]
        public void APaidRoomsPageIsAskedForAtOnceOnlyWhenTheListSaysSo()
        {
            window = new GodotWindow(fonts);
            window.Show(page);
            server.Open = new List<object> { Paid(2, 1, 10) };
            server.PageNow = new GDict { ["state"] = "open", ["deadline"] = 0L, ["paid"] = 1L, ["names"] = new List<object>(), ["host_in"] = true, ["pot"] = 40L };
            page.Flow.RoomsPaid = true;
            page.Open("rooms");
            page.Q<UiButton>("PaidDetails_483920").EmitPressed();
            page.DetailsTick();
            Assert.That(server.PageAsks, Is.EqualTo(new[] { "t1" }), "asked for as the sheet opens");
            Seconds(7);
            Assert.That(server.PageAsks.Count, Is.EqualTo(1));
            Seconds(1);
            Assert.That(server.PageAsks.Count, Is.EqualTo(2), "every 8 s");
            server.Open = new List<object>();
            Seconds(1);
            Assert.That(server.PageAsks.Count, Is.EqualTo(3), "gone from the list: at once");
            Assert.That(page.DetailsState, Is.EqualTo("open"), "its page says that it is open: the list is the older one");
            Seconds(7);
            Assert.That(server.PageAsks.Count, Is.EqualTo(3), "and not every second");
            Seconds(1);
            Assert.That(server.PageAsks.Count, Is.EqualTo(4));
            server.Open = new List<object> { Paid(2, 2, 10) };
            server.PageNow["paid"] = 2L;
            Seconds(1);
            Assert.That(server.PageAsks.Count, Is.EqualTo(5), "its players changed: at once");
            Assert.That(Word("DetailsCount"), Is.EqualTo("2 / 4"));
            Seconds(3);
            Assert.That(server.PageAsks.Count, Is.EqualTo(5));
        }

        /// Another paid room of the same host, or one that took the same number, is not the one on the sheet: that one is gone.
        [Test]
        public void AHostsNextPaidRoomIsNotTheOneOnTheSheet()
        {
            window = new GodotWindow(fonts);
            window.Show(page);
            server.Open = new List<object> { Paid(1, 1, 10) };
            page.Flow.RoomsPaid = true;
            page.Open("rooms");
            page.Q<UiButton>("PaidDetails_483920").EmitPressed();
            page.DetailsTick();
            GDict next = Paid(1, 2, 50);
            next["tid"] = "t2";
            server.Open = new List<object> { next };
            server.PageNow = new GDict { ["state"] = "gone" };
            Seconds(1);
            Assert.That(page.Q("DetailsEntry").Q<Label>("Text").text, Is.EqualTo("10 COINS"));
            Assert.That(Word("DetailsState"), Is.EqualTo("ROOM CLOSED"));
            Assert.That(page.Q<UiButton>("DetailsJoin").Disabled, Is.True);
            Assert.That(server.PageAsks, Is.EqualTo(new[] { "t1", "t1" }));
            Seconds(20);
            Assert.That(server.PageAsks.Count, Is.EqualTo(2), "known: not asked for again");
        }

        /// Too few coins: the note says how many are missing, in red (room_details.gd _show).
        [Test]
        public void TooFewCoinsAreSaidInRed()
        {
            window = new GodotWindow(fonts);
            window.Show(page);
            server.CoinsNow = server.Total = 4;
            server.Open.Add(Paid(1, 1, 10));
            page.Flow.RoomsPaid = true;
            page.Open("rooms");
            page.Q<UiButton>("PaidDetails_483920").EmitPressed();
            Assert.That(Word("DetailsNote"), Is.EqualTo("You need 6 more coins to join: add coins on the COINS page."));
            Assert.That(page.Q<Label>("DetailsNote").style.color.value, Is.EqualTo(UiColor.Lightened(UiKit.BAD, 0.3f)));
        }

        [Test]
        public void JoinClosesTheSheetAndJoins()
        {
            Open(Room(1, 1));
            page.Q<UiButton>("DetailsJoin").EmitPressed();
            Assert.That(page.Q("RoomDetails"), Is.Null);
            Assert.That(link.Calls, Does.Contain("join:483920::card"));
        }
    }
}
