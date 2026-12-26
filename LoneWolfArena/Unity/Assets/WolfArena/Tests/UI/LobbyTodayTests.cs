// EditMode tests of the lobby's TODAY card (LobbyToday.cs over Save/DayBoard.cs): it stands under the player card where nothing else
// is, says the day's task and how far it is, ticks the days played, and has nothing to claim: a tap opens the mode page.
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game.World;
using WolfArena.Net.Protocol.Tests.Social;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    public sealed class LobbyTodayTests
    {
        const double MONDAY = 1767587400.0;         // Monday 5 January 2026, 10:00 in India

        UiFonts fonts;
        FakeClock clock;
        GameState game;

        [SetUp]
        public void RegisterTheServices()
        {
            Services.Reset();
            LobbyHooks.ResetForTests();
            LobbyHooks.Today = true;                    // (the app's)
            GameScenes.SceneIn = null;
            GameScenes.PendingNotice = null;
            CarryOver.ResetForTests();
            fonts = new UiFonts();
            var log = new FakeLog();
            clock = new FakeClock();
            Day(0);
            game = new GameState(new FakeFiles(), clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            game.AfterDeleteMyData();
            foreach (var pair in GameState.DEFAULT_SETTINGS) game.Settings[pair.Key] = pair.Value;
            foreach (var pair in GameState.FIXED_SETTINGS) game.Settings[pair.Key] = pair.Value;
            var profile = GameState.DefaultProfile();
            profile["name"] = "Asha";
            profile["name_set"] = true;
            game.Profile = profile;
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(new FakeAudio());
            Services.Register<ILog>(log);
            Services.Register<IClock>(clock);
            Services.Register<GameState>(game);
            Services.Register<ISceneFlow>(new FakeSceneFlow());
            Services.Register<AutoGraphics>(new AutoGraphics(game, null, () => 1) { Autotest = "unit" });
            GameMarks.ResetForTests();
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
        }

        [TearDown]
        public void DropTheServices()
        {
            LobbyHooks.ResetForTests();
            GameMarks.ResetForTests();
            CarryOver.ResetForTests();
            Services.Reset();
            fonts.Dispose();
        }

        // `days` after that Monday (FakeClock counts from 1.7e9).
        void Day(int days) => clock.Ms = (long)((MONDAY + days * 86400.0 - 1.7e9) * 1000.0);

        static bool Seen(VisualElement e)
        {
            for (; e != null; e = e.hierarchy.parent)
                if (!UiLayout.IsVisible(e))
                    return false;
            return true;
        }

        static Lobby Make(float wide = 1280f)
        {
            var view = new Lobby();
            view.Ready(new Vector2(wide, 720f));
            return view;
        }

        static LobbyToday Card(Lobby view) => (LobbyToday)view.Q("TodayCard");

        RecordingCanvas Picture(LobbyToday card)
        {
            var c = card.Tile.Q<Canvas2D>();
            var ci = new RecordingCanvas(new PlainMetrics()) { Size = new Vector2(LobbyToday.W, LobbyToday.H) };
            c.DrawTo(ci);
            return ci;
        }

        sealed class PlainMetrics : ITextMetrics
        {
            public float StringWidth(string kind, string text, int size) => 0.55f * size * (text?.Length ?? 0);
            public float Ascent(string kind, int size) => 0.95f * size;
            public float Descent(string kind, int size) => 0.25f * size;
        }

        List<string> Words(LobbyToday card) => Picture(card).Calls.Where(c => c.Op == "draw_string").Select(c => (string)c["text"]).ToList();

        static GDict Match(long rounds = 0) => new GDict
        {
            ["mode_id"] = "lonewolf", ["kills"] = 0L, ["damage"] = 0L, ["score_player"] = rounds, ["score_bot"] = 0L, ["headshots"] = 0L,
            ["won"] = false, ["xp"] = 0L, ["enemy"] = "Rex", ["enemy_id"] = "",
        };

        [Test]
        public void OnlyTheAppHasIt()
        {
            Assert.That(Card(Make()), Is.Not.Null);
            LobbyHooks.Today = false;
            Assert.That(Card(Make()), Is.Null);
        }

        [Test]
        public void ItSaysTheTaskWhatItGivesAndHowFarItIs()
        {
            var card = Card(Make());
            Assert.That(Words(card), Is.EquivalentTo(new[] { "TODAY", "+150 XP", "WIN 1 ROUND", "0 / 1", "0 / 4 DAYS", "+500 XP" }));
            game.RecordMatch(Match(1));
            card.Follow();
            Assert.That(Words(card), Is.EquivalentTo(new[] { "TODAY", "+150 XP", LobbyToday.DONE, "1 / 4 DAYS", "+500 XP" }), "done, and nothing to claim");
        }

        [Test]
        public void EachDayPlayedIsATealSquareAndTodayHasTheMarigoldEdge()
        {
            var card = Card(Make());
            for (int d = 0; d < 5; d += 2)
            {
                Day(d);
                card.Follow();
                game.RecordMatch(Match());
            }
            card.Follow();
            var rects = Picture(card).Calls.Where(c => c.Op == "draw_rect").ToList();
            Assert.That(rects.Count(c => (Color)c["color"] == UiKit.ACCENT && ((Rect)c["rect"]).height > 15f), Is.EqualTo(3), "Monday, Wednesday, Friday");
            var today = rects.Where(c => (Color)c["color"] == UiKit.GOLD && !(bool)c["filled"]).ToList();
            Assert.That(today.Count, Is.EqualTo(1));
            Assert.That(card.Shown.Today, Is.EqualTo(4));
            Assert.That(Words(card), Does.Contain("3 / 4 DAYS"));
        }

        [Test]
        public void ItLooksAgainAfterMidnight()
        {
            var card = Card(Make());
            game.RecordMatch(Match(1));
            card.Follow();
            Day(1);
            card.Follow();
            Assert.That(Words(card), Does.Not.Contain(LobbyToday.DONE));
            Assert.That(card.Shown.Have, Is.Zero);
        }

        [Test]
        public void ATapOpensTheModePage()
        {
            var view = Make();
            Assert.That(view.Dialogs.Modal, Is.Null, "nothing opens by itself");
            Card(view).Tile.EmitPressed();
            Assert.That(view.Dialogs.Modal, Is.Not.Null);
            Assert.That(view.Dialogs.Modal.Q("ModeWays"), Is.Not.Null);
        }

        [Test]
        public void ItCoversNothingAndNothingCoversIt([Values(1280f, 1600f, 1607f)] float wide)
        {
            using var window = new GodotWindow(fonts, (int)wide, 720);
            var view = window.Show(Make(wide));
            window.LayOut();
            Rect card = Card(view).worldBound;
            Assert.That(card.width, Is.EqualTo(LobbyToday.W).Within(1f));
            var others = new List<string>();
            view.Query<UiButton>().ForEach(b =>
            {
                if (b.name != "TodayTile" && Seen(b) && b.worldBound.width > 0f && b.worldBound.Overlaps(card))
                    others.Add(b.name + " " + b.worldBound);
            });
            Assert.That(others, Is.Empty, string.Join(", ", others));
            Assert.That(view.Q("PlayerCard").worldBound.yMax, Is.LessThanOrEqualTo(card.yMin));
        }

        /// The player card above it: the frame of his level stands round the picture where the teal border was.
        [Test]
        public void ThePlayerCardShowsTheFrameOfHisLevel()
        {
            List<CanvasCall> Drawn(Lobby view)
            {
                var ci = new RecordingCanvas(new PlainMetrics()) { Size = new Vector2(300f, 62f) };
                view.PlayerCard.Q<Canvas2D>().DrawTo(ci);
                return ci.Calls;
            }
            bool Border(List<CanvasCall> calls) => calls.Any(c => c.Op == "draw_rect" && !(bool)c["filled"]);
            List<CanvasCall> Frame(List<CanvasCall> calls) =>
                calls.Where(c => c.Has("texture") && ReferenceEquals(c["texture"], UiKit.Texture(LevelFrame.SHEET))).ToList();
            LobbyHooks.LevelFrames = true;
            Lobby young = Make();
            Assert.That((Border(Drawn(young)), Frame(Drawn(young)).Count), Is.EqualTo((true, 0)), "level 1");
            game.Profile["xp"] = 500L * 9;
            young.RefreshPlayerCard();
            List<CanvasCall> frame = Frame(Drawn(young));
            Assert.That((Border(Drawn(young)), frame.Count), Is.EqualTo((false, 1)), "level 10");
            var at = (Rect)frame[0]["rect"];
            Assert.That(at.xMin >= 0f && at.yMin >= 0f && at.yMax <= 62f, Is.True, "inside the card: " + at);
            Rect open = LevelFrame.Opening(at);
            Assert.That(open.center.x, Is.EqualTo(34f).Within(0.2f), "round the picture");
            Assert.That(open.width, Is.EqualTo(46f).Within(0.2f));
        }

        [Test]
        public void LookingAtTheProfileAllocatesNothing()
        {
            var card = Card(Make());
            card.Follow();
            QuietFrame.AllocatesNothing(() => { for (int i = 0; i < 20; i++) card.Follow(); }, "ten seconds of the lobby's TODAY");
        }
    }
}
