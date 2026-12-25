// room-pages lane, tests only: Assets/WolfArena/Tests/UI/RoomCreatePageTests.cs (EditMode, WolfArena.UI.Tests).
// The CUSTOM ROOM create page (room_create.gd, lobby_friends.gd open and redraw_room): a choice far down keeps the page where the
// finger was; its head says ROOM SETTINGS or GAME SETTINGS and explains the page; an option's controls look and stand as in the
// game; a finger drags the page from an option. Laid out for real, on a panel, and pressed with real presses.
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    public sealed class RoomCreatePageTests
    {
        const float NEAR = 0.6f;            // (UI Toolkit rounds a place to the pixel)

        FakeRoomsLink link;
        FakeRoomsServer server;
        UiFonts fonts;
        GodotWindow window;
        RoomsScreen page;

        [SetUp]
        public void SetUp()
        {
            Services.Reset();
            RoomsHooks.ResetForTests();
            fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(new FakeAudio());
            link = new FakeRoomsLink();
            server = new FakeRoomsServer();
            page = new RoomsScreen(link, server, new RoomsEnv { Ticks = () => 1000, PlayerName = () => "NEO WOLF" });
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

        /// The create page's tab `tab` ("room" or "game") on a screen of `w` x `h`.
        void Open(string tab, int w = UiRoot.VIEWPORT_WIDTH, int h = UiRoot.VIEWPORT_HEIGHT, bool paid = false)
        {
            window ??= new GodotWindow(fonts, w, h);
            window.Show(page);
            page.Flow.CreatePage(paid);
            if (tab == "game")
                page.Q<UiButton>("RoomPage_game").EmitPressed();
            window.LayOut();
        }

        UiScroll Scroll => page.Q<UiScroll>("RoomCreateScroll");

        /// A finger scrolled to the end of a PAID room's options (the longest page) and taps the last one: the page is built again and
        /// stands where it stood.
        [Test]
        public void AChoiceKeepsThePageWhereItIsScrolledTo()
        {
            Open("room", paid: true);
            UiScroll before = Scroll;
            before.ScrollVertical = 10000f;
            window.LayOut();
            float at = before.ScrollVertical;
            Assert.That(at, Is.GreaterThan(20f), "the options are longer than the page");
            Rect was = page.Q("RoomMode_4").worldBound;
            Assert.That(before.worldBound.Contains(was.center), Is.True, "the last choice is in sight");

            Press.TapOn(page.Q("RoomMode_4"), true);
            window.LayOut();
            Assert.That(Scroll, Is.Not.SameAs(before), "the page is built again");
            Assert.That(UiLayout.GetMeta(page.Q("RoomMode_4"), "on"), Is.EqualTo(true), "the choice is taken");
            Assert.That(Scroll.ScrollVertical, Is.EqualTo(at).Within(NEAR), "at the place it was scrolled to");
            Assert.That(page.Q("RoomMode_4").worldBound.y, Is.EqualTo(was.y).Within(NEAR), "under the finger");

            // from then on the player scrolls it: nothing that is laid out later pulls it back
            page.Tick();
            Scroll.ScrollVertical = 0f;
            page.Q("RoomCreatePage").style.paddingBottom = 20f;
            window.LayOut();
            Assert.That(Scroll.ScrollVertical, Is.EqualTo(0f));
        }

        /// A page that opens anew is not thrown to where the one before stood.
        [Test]
        public void ANewCreatePageStartsAtItsTop()
        {
            Open("room", paid: true);
            Scroll.ScrollVertical = 10000f;
            window.LayOut();
            Assert.That(Scroll.ScrollVertical, Is.GreaterThan(20f));
            page.Open("rooms");
            page.Flow.CreatePage(true);
            window.LayOut();
            Assert.That(Scroll.ScrollVertical, Is.EqualTo(0f));
        }

        /// The options fill the page: a finger that drags it starts on one of them (ui.gd drag_scroll) and chooses nothing.
        [Test]
        public void AFingerDragsThePageFromItsOptions()
        {
            Open("room", paid: true);
            long fee = page.Flow.Draft.FeeShown;
            string other = "RoomFee_" + (fee == 10 ? 20 : 10);
            Vector2 at = page.Q(other).worldBound.center;
            Scroll.UpdateScrollbars();
            Press.Down(page, at, true);
            Assert.That(Scroll.Dragging, Is.True, "the option lets the page have the finger");
            Scroll.Move(at + new Vector2(0f, -40f));
            Scroll.Move(at + new Vector2(0f, -90f));
            Assert.That(Scroll.ScrollVertical, Is.GreaterThan(10f));
            Press.Up(page, at + new Vector2(0f, -90f), true);
            Assert.That(page.Flow.Draft.FeeShown, Is.EqualTo(fee), "nothing was chosen");
        }

        List<string> Named(string prefix)
        {
            var names = new List<string>();
            foreach (VisualElement e in page.Query<VisualElement>().Where(v => v.name != null && v.name.StartsWith(prefix, System.StringComparison.Ordinal)).ToList())
                names.Add(e.name);
            return names;
        }

        /// The owner takes a team size of the paid rooms away, or changes the fees: a PAID room's form offers only what the server takes
        /// (a free room's every size), and follows the change while it is open: where it stood, with the choice kept while it is still
        /// offered and a line that says so when it is not (lobby_friends.gd _on_config_changed).
        [Test]
        public void ThePaidFormFollowsWhatTheServerOffers()
        {
            server.SizeList = new List<object> { 1L, 2L };
            Open("room");
            Assert.That(Named("RoomMode_"), Is.EqualTo(new[] { "RoomMode_1", "RoomMode_2", "RoomMode_4" }), "a free room: every size");
            Open("room", paid: true);
            Assert.That(Named("RoomMode_"), Is.EqualTo(new[] { "RoomMode_1", "RoomMode_2" }), "a paid one: the sizes offered");
            Assert.That(Named("RoomFee_"), Is.EqualTo(new[] { "RoomFee_5", "RoomFee_10", "RoomFee_20", "RoomFee_50" }));
            page.Flow.Draft.SetFee(20);
            page.Flow.Draft.SetSize(2);
            page.Note("SOMETHING THE PLAYER READS");
            Scroll.ScrollVertical = 10000f;
            window.LayOut();
            float at = Scroll.ScrollVertical;
            Assert.That(at, Is.GreaterThan(20f));

            // the settings came again, the same: nothing is drawn anew
            UiScroll before = Scroll;
            server.TellConfig();
            Assert.That(Scroll, Is.SameAs(before));

            // other fees, the one picked still among them
            server.FeeList = new List<object> { 20L, 100L };
            server.TellConfig();
            window.LayOut();
            Assert.That(Named("RoomFee_"), Is.EqualTo(new[] { "RoomFee_20", "RoomFee_100" }));
            Assert.That(page.Flow.Draft.Fee, Is.EqualTo(20));
            Assert.That(page.NoteText, Is.EqualTo("SOMETHING THE PLAYER READS"), "nothing was taken from him");
            Assert.That(Scroll.ScrollVertical, Is.EqualTo(at).Within(NEAR), "where it stood");

            // the fee picked is gone
            server.FeeList = new List<object> { 5L, 10L };
            server.TellConfig();
            Assert.That(page.Flow.Draft.Fee, Is.EqualTo(10));
            Assert.That(UiLayout.GetMeta(page.Q("RoomFee_10"), "on"), Is.EqualTo(true));
            Assert.That(page.NoteText, Is.EqualTo(ServerApi.FEE_GONE_TEXT));

            // the team size picked is gone
            server.SizeList = new List<object> { 1L };
            server.TellConfig();
            Assert.That(Named("RoomMode_"), Is.EqualTo(new[] { "RoomMode_1" }));
            Assert.That(page.Flow.Draft.Size, Is.EqualTo(1));
            Assert.That(page.NoteText, Is.EqualTo(ServerApi.SIZE_OFF_TEXT));

            // a question over the form keeps its place; a free room's form does not change
            page.Flow.CreatePage(true);
            page.AskPin("123456", "ROOM", false, new GDict(), new GDict());
            VisualElement question = page.Q("Modal");
            server.FeeList = new List<object> { 50L };
            server.TellConfig();
            Assert.That(page.Q("Modal"), Is.SameAs(question));
            page.Flow.CreatePage(false);
            before = Scroll;
            server.FeeList = new List<object> { 5L };
            server.SizeList = new List<object> { 2L };
            server.TellConfig();
            Assert.That(Scroll, Is.SameAs(before));
        }

        [Test]
        public void TheHeadNamesThePageAndExplainsIt()
        {
            foreach (string tab in new[] { "room", "game" })
            {
                Open(tab);
                VisualElement head = page.Q("RoomCreateHead");
                Assert.That(head, Is.Not.Null, "a head over the options");
                Assert.That(head.Q<Label>().text, Is.EqualTo(tab == "game" ? "GAME SETTINGS" : "ROOM SETTINGS"));
                Assert.That(UiLayout.GetMeta(head.Q<UiButton>("Help"), "help"), Is.EqualTo(RoomTexts.CREATE_HELP), "its ? explains the page");
                Assert.That(head.worldBound.yMax, Is.LessThanOrEqualTo(Scroll.worldBound.yMin), "over the options, not scrolled with them");
            }
        }

        static void At(VisualElement root, string name, float x0, float y0, float w, float h)
        {
            var e = root.Q(name);
            Assert.That(e, Is.Not.Null, name + " is there");
            Rect r = e.worldBound;
            string at = name + " at " + r + ", not " + new Rect(x0, y0, w, h);
            Assert.That(r.xMin, Is.EqualTo(x0).Within(NEAR), at);
            Assert.That(r.yMin, Is.EqualTo(y0).Within(NEAR), at);
            Assert.That(r.width, Is.EqualTo(w).Within(NEAR), at);
            Assert.That(r.height, Is.EqualTo(h).Within(NEAR), at);
        }

        /// The options stand in Godot's columns (LABEL_W 170, 12 between; its fields 520 wide, a dropdown 190, the map 190 x 96), each
        /// row as high as its highest control (56 with a choice or a "?", else 48).
        [TestCase(1280, 720)]
        [TestCase(1600, 720)]
        [TestCase(1280, 960)]
        public void TheOptionsStandAsInTheGame(int w, int h)
        {
            Open("room", w, h);
            Rect form = page.Q("RoomCreatePage").worldBound;
            float x = form.x + 182f, y = form.y;
            At(page, "RoomPublic_yes", x, y, page.Q("RoomPublic_yes").worldBound.width, 56f);
            Assert.That(page.Q("RoomPublic_no").worldBound.x, Is.EqualTo(page.Q("RoomPublic_yes").worldBound.xMax + 26f).Within(NEAR));
            Rect line = page.Q("RoomTypeLine").worldBound;
            Assert.That(line.position, Is.EqualTo(new Vector2(x, y + 64f)).Using<Vector2>((a, b) => (a - b).magnitude < 1f ? 0 : 1));
            y = line.yMax + 8f;
            At(page, "RoomName", x, y, 520f, 48f);
            At(page, "RoomPin", x, y + 56f, 520f, 48f);
            At(page, "RoomGameMode", x, y + 112f, 520f, 56f);
            At(page, "RoomHelp_mode", x + 532f, y + 112f, 56f, 56f);
            At(page, "RoomMap_1", x, y + 176f, 190f, 96f);
            At(page, "RoomMap_2", x + 200f, y + 176f, 190f, 96f);
            At(page, "RoomMode_1", x, y + 280f, page.Q("RoomMode_1").worldBound.width, 56f);
            At(page, "RoomPlayers", x, y + 344f, 520f, 48f);
            foreach (string n in new[] { "RoomMode_1", "RoomMode_2", "RoomMode_4", "RoomPublic_yes", "RoomPublic_no" })
                Assert.That(page.Q(n).worldBound.width, Is.GreaterThanOrEqualTo(56f), n + " is wide enough for a finger");
            page.Q<UiButton>("RoomPage_game").EmitPressed();
            window.LayOut();
            form = page.Q("RoomCreatePage").worldBound;
            At(page, "RoomPreset_classic", form.x, form.y, 200f, 48f);
            At(page, "RoomPreset_custom", form.x + 212f, form.y, 200f, 48f);
            float fields = page.Q("Rule_rounds").worldBound.y;
            At(page, "Rule_rounds", form.x + 182f, fields, 190f, 48f);
            At(page, "Rule_hp", form.x + 566f, fields, 190f, 48f);
            At(page, "Rule_speed", form.x + 182f, fields + 56f, 190f, 48f);
            foreach (VisualElement e in page.Query<VisualElement>().Where(v => v is UiButton || v is UiLineEdit).ToList())
                Assert.That(e.worldBound.xMax, Is.LessThanOrEqualTo(w + NEAR), e.name + " is on the screen");
        }

        static Vector2[] Points(Canvas2D art)
        {
            art.Rebuild();
            var p = new Vector2[art.Geometry.VertexCount];
            System.Array.Copy(art.Geometry.Positions, p, p.Length);
            return p;
        }

        /// A PAID room's fees end with the PAID CUSTOM mark (the cup and its coin), before their "?" (room_create.gd RoomFeeMark).
        [Test]
        public void ThePaidMarkStandsBehindTheFees()
        {
            Open("room");
            Assert.That(page.Q("RoomFeeMark"), Is.Null, "not on a free room's form");
            Open("room", paid: true);
            Rect last = page.Q("RoomFee_50").worldBound;
            At(page, "RoomFeeMark", last.xMax + 14f, last.y, 40f, 56f);
            At(page, "RoomHelp_fee", last.xMax + 66f, last.y, 56f, 56f);
            var art = page.Q("RoomFeeMark").Q<Canvas2D>();
            art.Size = art.contentRect.size;
            var godots = new Canvas2D { Size = new Vector2(40f, 56f) };
            godots.Draw += ci => PaidArt.DrawPaidIcon(ci, new Vector2(20f, 28f), 32f);
            Vector2[] drawn = Points(art);
            Assert.That(drawn, Is.Not.Empty);
            Assert.That(drawn, Is.EqualTo(Points(godots)));
        }

        static PolyCanvas.Op[] Drawn(System.Action<PolyCanvas> draw)
        {
            var c = new PolyCanvas();
            draw(c);
            return c.Ops.ToArray();
        }

        /// The host picks the hall by its picture: every hall of the game is there with its name, the room's own ticked; the room's
        /// rules say it. A paid room is played in the first, which every version has.
        [Test]
        public void TheHostPicksTheHallByItsPicture()
        {
            Open("room");
            string Word(string tile)
            {
                var art = page.Q(tile).Q<Canvas2D>("MapArt");
                art.Size = new Vector2(190f, 96f);
                art.Rebuild();
                Assert.That(art.Geometry.Texts.Count, Is.EqualTo(1), tile);
                return art.Geometry.Texts[0].Text;
            }
            (object, object) On() => (UiLayout.GetMeta(page.Q("RoomMap_1"), "on", false), UiLayout.GetMeta(page.Q("RoomMap_2"), "on", false));
            Assert.That(Named("RoomMap_"), Is.EqualTo(new[] { "RoomMap_1", "RoomMap_2" }));
            Assert.That((Word("RoomMap_1"), Word("RoomMap_2")), Is.EqualTo(("CARGO CAGE", "COACH SHED")));
            Assert.That(On(), Is.EqualTo(((object)true, (object)false)), "the first, till another is picked");
            Assert.That(page.Flow.Draft.RulesFor("ME").Has(RoomRules.MAP), Is.False);
            page.Q<UiButton>("RoomMap_2").EmitPressed();
            window.LayOut();
            Assert.That(On(), Is.EqualTo(((object)false, (object)true)));
            Assert.That(page.Flow.Draft.RulesFor("ME")[RoomRules.MAP], Is.EqualTo(2L), "said in the rules the room opens with");
            foreach (string tile in new[] { "RoomMap_1", "RoomMap_2" })
                Assert.That(page.Q(tile).worldBound.xMax, Is.LessThan(page.Q("RoomHelp_mode").worldBound.xMax + 1f), tile + " stands in the form");
            page.Flow.CreatePage(true);
            window.LayOut();
            Assert.That(Named("RoomMap_"), Is.EqualTo(new[] { "RoomMap_1" }), "a paid room");
            Assert.That(page.Flow.Draft.RulesFor("ME").Has(RoomRules.MAP), Is.False);
        }

        /// A choice is a notched tag before its word, yellow when it is the one chosen (room_create.gd radio); a dropdown has its caret
        /// (field), a value that cannot change is greyed; the map is its picture with its name (_map_tile).
        [Test]
        public void TheControlsLookAsInTheGame()
        {
            Open("room");
            var yes = page.Q<UiButton>("RoomPublic_yes");
            var no = page.Q<UiButton>("RoomPublic_no");
            Assert.That(yes.text, Is.EqualTo("PUBLIC"), "the word alone: the choice is drawn");
            Assert.That(UiLayout.GetMeta(yes, "on"), Is.EqualTo(true));
            Assert.That(UiLayout.GetMeta(no, "on"), Is.EqualTo(false));
            Assert.That(yes.GetThemeColor("font_color"), Is.EqualTo(UiKit.TEXT));
            Assert.That(no.GetThemeColor("font_color"), Is.EqualTo(UiKit.TEXT_DIM));
            PolyCanvas.Op[] tag = Drawn(c => RoomsScreen.DrawTag(c, new Vector2(120f, 56f), true));
            Assert.That(tag.Length, Is.EqualTo(1));
            Assert.That((tag[0].Kind, tag[0].Count, tag[0].Color), Is.EqualTo((PolyCanvas.OpKind.ColoredPolygon, 5, UiKit.ACCENT)));
            tag = Drawn(c => RoomsScreen.DrawTag(c, new Vector2(120f, 56f), false));
            Assert.That(tag.Length, Is.EqualTo(1));
            Assert.That((tag[0].Kind, tag[0].Count, tag[0].Width), Is.EqualTo((PolyCanvas.OpKind.Polyline, 6, 1.5f)));
            Assert.That(page.Q<UiButton>("RoomMode_1").text, Is.EqualTo("SOLO (1 VS 1)"));
            Assert.That(page.Q<UiButton>("RoomGameMode").Disabled, Is.True, "LONE WOLF: the only mode");
            Assert.That(page.Q<UiButton>("RoomGameMode").text, Is.EqualTo("LONE WOLF"));
            PolyCanvas.Op[] caret = Drawn(c => RoomsScreen.DrawCaret(c, new Vector2(520f, 48f), false));
            Assert.That(caret.Length, Is.EqualTo(2), "its square and caret");
            Assert.That((caret[0].Kind, caret[0].Color), Is.EqualTo((PolyCanvas.OpKind.Rect, new Color(0.45f, 0.45f, 0.47f))), "greyed");
            Assert.That((caret[1].Kind, caret[1].Color), Is.EqualTo((PolyCanvas.OpKind.ColoredPolygon, UiKit.INK)));
            Assert.That(Drawn(c => RoomsScreen.DrawCaret(c, new Vector2(190f, 48f), true))[0].Color, Is.EqualTo(new Color(0.86f, 0.86f, 0.86f)));
            Assert.That(page.Q<UiButton>("RoomPlayers").text, Is.EqualTo("2"));
            var map = page.Q("RoomMap").Q<Canvas2D>("MapArt");
            Assert.That(map, Is.Not.Null, "the map is drawn");
            map.Size = map.contentRect.size;
            map.Rebuild();
            var words = new List<string>();
            foreach (var t in map.Geometry.Texts)
                words.Add(t.Text);
            Assert.That(words, Is.EqualTo(new[] { "CARGO CAGE" }));
            page.Q<UiButton>("RoomPage_game").EmitPressed();
            window.LayOut();
            Assert.That(page.Q<UiButton>("Rule_rounds").Disabled, Is.False);
        }
    }
}
