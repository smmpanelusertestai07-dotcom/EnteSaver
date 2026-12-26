// results_screen.gd's SCOREBOARD (_column_head, _stat_row, _team_cells), laid out in a panel: every number stands under
// its heading, whatever the names and the numbers of its row are.
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// Godot's HBoxContainer shares a row's width among its EXPAND children by their stretch ratios alone (an item keeps
    /// its minimum when that is more than its share): the heading's cells and those of every row below it are the same.
    /// UI Toolkit's flex-grow shares only what the texts leave, so a long name or a big number pushed its row's numbers
    /// off their headings. The names here are the widest a player can have (14 letters), the numbers bigger than any
    /// match gives.
    /// </summary>
    public sealed class ResultsTableTests
    {
        const string WIDEST = "WWWWWWWWWWWWWW", USUAL = "NEO WOLF 7";

        UiFonts fonts;
        FakeLog log;
        FakeClock clock;
        GameState game;
        GameObject host;
        VisualElement page;

        long startXp;

        [SetUp]
        public void RegisterTheServices()
        {
            startXp = 0L;
            Services.Reset();
            CarryOver.ResetForTests();
            fonts = new UiFonts();
            log = new FakeLog();
            clock = new FakeClock { Ms = 1000 };
            game = new GameState(new FakeFiles(), clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            game.AfterDeleteMyData();
            foreach (var pair in GameState.DEFAULT_SETTINGS) game.Settings[pair.Key] = pair.Value;
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(new FakeAudio());
            Services.Register<ILog>(log);
            Services.Register<IClock>(clock);
            Services.Register<GameState>(game);
            Services.Register<IPlatform>(new FakePlatform { RefreshRate = 60f });
            Services.Register<ISceneFlow>(new FakeSceneFlow());
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
            ResultsScreen.HeroFactory = () => null;
        }

        [TearDown]
        public void DropTheServices()
        {
            ResultsScreen.HeroFactory = () => new ModelHeroView();
            if (host != null)
                Object.DestroyImmediate(host);
            host = null;
            CarryOver.ResetForTests();
            Services.Reset();
            fonts.Dispose();
        }

        static GDict Result(bool team, long size) => new GDict
        {
            { "won", true }, { "draw", false }, { "invalid", false }, { "kills", 19L }, { "damage", 99999L }, { "headshots", 99L },
            { "accuracy", 100.0 }, { "time", 5999.0 }, { "xp", 250L }, { "enemy", "Viper" }, { "mode", "LONE WOLF" },
            { "mode_id", team ? "squad" : "lonewolf" }, { "map", "CARGO CAGE" }, { "weapon", "M4" }, { "score_player", 3L }, { "score_bot", 1L },
            { "hp_left", 200L }, { "difficulty", "NORMAL" }, { "taken", 140L }, { "deaths", 19L }, { "assists", 9L },
            { "enemy_id", "" }, { "local", false }, { "opponent_left", false }, { "team", team }, { "team_size", size },
        };

        static GDict Player(string name, bool me, bool ally, bool big, string status = "", bool bot = false) => new GDict
        {
            { "me", me }, { "ally", ally }, { "name", name }, { "bot", bot }, { "status", status },
            { "kills", big ? 28L : 1L }, { "deaths", big ? 12L : 0L }, { "assists", big ? 19L : 0L }, { "damage", big ? 99999L : 7L },
            { "knocks", big ? 99L : 0L }, { "revives", big ? 99L : 1L }, { "headshots", big ? 99L : 1L }, { "accuracy", big ? 100L : 1L },
            { "hp", big ? 200L : 0L },
        };

        /// <summary>The screen's SCOREBOARD page on a screen `width` wide (the canvas is 720 high).</summary>
        ResultsScreen Scoreboard(GDict r, float width, List<GDict> rows, string myName)
        {
            var profile = GameState.DefaultProfile();
            profile["name"] = myName;
            profile["name_set"] = true;
            profile["xp"] = startXp;
            game.Profile = profile;
            host = new GameObject("Host");
            page = new VisualElement { name = "Page" };
            page.style.position = Position.Absolute;
            page.style.left = 0f;
            page.style.top = 0f;
            page.style.width = width;
            page.style.height = 720f;
            UiRoot.Create(host.transform, fonts).rootVisualElement.Add(page);
            var s = new ResultsScreen { Scoreboard = () => rows };
            page.Add(s);
            s.Setup(r, null, new Vector2(width, 720f));
            s.ShowPage(2);
            for (int i = 0; i < 3; i++)
                ScreenTree.LayOut(page);
            return s;
        }

        /// <summary>The middles of a row's cells after its first one (the name's), from the table's left edge.</summary>
        static float[] Middles(VisualElement cells, float left)
        {
            var x = new List<float>();
            for (int i = 0; i < cells.childCount; i++)
                if (cells[i] is Label l && l.style.unityTextAlign.value == TextAnchor.MiddleCenter && l.text != "NAME")
                    x.Add(l.worldBound.center.x - left);
            return x.ToArray();
        }

        static void AssertUnder(float[] heading, float[] row, string what, float within = 0.6f)
        {
            Assert.That(row.Length, Is.EqualTo(heading.Length), what + ": a number under each heading");
            for (int i = 0; i < heading.Length; i++)
                Assert.That(row[i], Is.EqualTo(heading[i]).Within(within), what + ": number " + i + " under its heading");
        }

        const float ROUNDED = 1.01f;      // (both engines put a cell on whole pixels)

        static readonly float[] WIDTHS = { 1280f, 1600f, 1680f };      // 16:9, 20:9, 21:9

        [Test]
        public void SoloNumbersStandUnderTheirHeadings([ValueSource(nameof(WIDTHS))] float width, [Values(WIDEST, USUAL)] string mine, [Values("Viper", "wwwwwwwwwwwwww")] string theirs,
            [Values(false, true)] bool left)
        {
            var r = Result(false, 1L);
            r["opponent_left"] = left;
            var rows = new List<GDict> { Player(mine, true, true, true), Player(theirs, false, false, false) };
            var s = Scoreboard(r, width, rows, mine);
            var table = s.Q("Stats");
            Assert.That(table.layout.width, Is.EqualTo(1120f), "_layout_table");
            float x0 = table.worldBound.xMin;
            // _column_head: NAME_W, then six equal shares of the rest, 4 px between them
            var want = new float[6];
            float cell = (1120f - ResultsRules.NAME_W - 6f * 4f) / 6f;
            for (int i = 0; i < 6; i++)
                want[i] = ResultsRules.NAME_W + 4f + i * (cell + 4f) + cell * 0.5f;
            var heads = new List<VisualElement>();
            table.Query<Label>().Where(l => l.text == "NAME").ForEach(l => heads.Add(l.parent));
            Assert.That(heads.Count, Is.EqualTo(2), "a heading over each of the two rows");
            foreach (var h in heads)
                AssertUnder(want, Middles(h, x0), "the heading, as Godot shares it", ROUNDED);
            foreach (string name in new[] { "YourRow", "EnemyRow" })
            {
                var row = s.Q(name);
                AssertUnder(Middles(heads[0], x0), Middles(row[0], x0), name);
                var who = row[0][0];
                Assert.That(who.layout.width, Is.EqualTo(ResultsRules.NAME_W).Within(0.01f), name + ": the name's box keeps its width");
                who.Query<Label>().ForEach(l => Assert.That(l.worldBound.xMax, Is.LessThanOrEqualTo(who.worldBound.xMax + 0.01f), name + ": " + l.text + " stays in it"));
            }
            if (!left)
                Assert.That(NameOf(s.Q("EnemyRow")).layout.width, Is.EqualTo(168f), "pname.custom_minimum_size");
            Assert.That(NameOf(s.Q("YourRow")).layout.width, Is.EqualTo(168f), "pname.custom_minimum_size");
        }

        // ------------------------------------------------------------------ page 1

        ResultsScreen FirstPage(GDict r, float width, List<GDict> rows, string myName)
        {
            var s = Scoreboard(r, width, rows, myName);
            s.ShowPage(1);
            for (int i = 0; i < 3; i++)
                ScreenTree.LayOut(page);
            return s;
        }

        static Rect At(VisualElement e) => e.worldBound;

        /// The rounds hang at both sides of the word, the note under the word's line; the plate stands beside the hero, never on him, and
        /// every word on it is whole; under it the best of the team; all of it clear of the medal, the status line and the buttons.
        [Test]
        public void TheFirstPageHasTheRoundsBesideTheWordAndTheNumbersBesideTheHero([Values(1280f, 1606f, 1680f)] float width, [Values(false, true)] bool team)
        {
            var r = Result(team, 4L);
            r["opponent_left"] = true;
            r["damage"] = 9999L;
            var rows = new List<GDict> { Player(WIDEST, true, true, true), Player("mate", false, true, false), Player("foe", false, false, false) };
            var s = FirstPage(r, width, rows, WIDEST);
            Rect score = At(s.Q("PageScore")), line = At(s.Q("Tagline")), note = At(s.Q("OpponentLeft")), plate = At(s.Q("HeroPlate"));
            Assert.That(score.center.x, Is.EqualTo(width * 0.5f).Within(2.5f), "(a pixel of the Editor's own view is more than one unit)");
            Assert.That(score.yMax, Is.LessThanOrEqualTo(line.yMin), "beside the word, over its line");
            Assert.That(note.yMin, Is.GreaterThanOrEqualTo(line.yMax), "the note under that line");
            for (int i = 0; i < 2; i++)
            {
                Rect tile = At(s.Q("PageTile_" + i));
                Assert.That(tile.width, Is.EqualTo(ResultsScreen.TILE).Within(2f));
                Assert.That(tile.height, Is.EqualTo(tile.width).Within(2f), "a square");
                Assert.That(At(s.Q("PageRounds_" + i)).center.x, Is.EqualTo(tile.center.x).Within(2f), "its number in the middle");
            }
            Assert.That(At(s.Q("PageTile_1")).xMin - At(s.Q("PageTile_0")).xMax, Is.EqualTo(2f * ResultsScreen.TILE_IN).Within(4f), "his own first, the word between them");
            // the hero's picture is as wide as four fifths of its height, in the middle; he himself fills less than half of that
            Assert.That(plate.xMin, Is.GreaterThan(width * 0.5f + 720f * 0.79f * 0.8f * 0.25f), "beside him");
            Assert.That(plate.xMax, Is.LessThan(width * 0.86f));
            Assert.That(plate.yMin, Is.GreaterThan(At(s.Q("Medal")).yMax), "under the medal");
            s.Q("HeroPlate").Query<Label>().ForEach(l =>
            {
                if (l.name == "HeroName") return;                      // (a long name ends in dots)
                Assert.That(WordWidth(l), Is.LessThanOrEqualTo(l.layout.width + 0.5f), l.text + " is whole");
                Assert.That(At(l).xMax, Is.LessThanOrEqualTo(plate.xMax + 0.5f), l.text);
                Assert.That(At(l).yMax, Is.LessThanOrEqualTo(plate.yMax + 4f), l.text);
            });
            Assert.That(At(s.Q("HeroName")).width, Is.GreaterThan(130f), "room for his name");
            Rect low = plate;
            if (team)
            {
                low = At(s.Q("TeamBest"));
                Assert.That(low.yMin, Is.GreaterThanOrEqualTo(plate.yMax), "under his plate");
                Assert.That((low.xMin, low.xMax), Is.EqualTo((plate.xMin, plate.xMax)));
                Assert.That(s.Q<Label>("TeamBestName").text, Is.EqualTo("OF THE TEAM: YOU"));
            }
            Assert.That(low.yMax, Is.LessThan(720f * 0.81f), "over the line above the buttons");
        }

        /// The band of a new level lies over the whole row of the XP, and not over the badge.
        [Test]
        public void TheBandOfANewLevelCoversTheXp([Values(1280f, 1606f)] float width)
        {
            var r = Result(false, 1L);
            r["headshots"] = 4L;
            game.LastResult = r;
            startXp = 600L;                                            // 350 before the match's 250, 600 now: level 1 to 2
            var s = FirstPage(r, width, new List<GDict> { Player("ME", true, true, true) }, "ME");
            var band = s.Q("LevelBand");
            Assert.That(band, Is.Not.Null);
            UiLayout.SetVisible(band, true);
            for (int i = 0; i < 3; i++)
                ScreenTree.LayOut(page);
            Rect b = At(band), xp = At(s.Q("XpRow"));
            Assert.That(b.xMin <= xp.xMin && b.xMax >= xp.xMax && b.yMin <= xp.yMin + 2f && b.yMax >= xp.yMax, Is.True, b + " over " + xp);
            Assert.That(At(s.Q("Honour")).yMax, Is.LessThanOrEqualTo(b.yMin + 1f), "the badge stays free");
            Assert.That(b.yMax, Is.LessThanOrEqualTo(720f));
            Assert.That(At(s.Q("LevelBandText")).center.y, Is.EqualTo(b.center.y).Within(3f));
        }

        static float WordWidth(Label l) => l.MeasureTextSize(l.text, float.NaN, VisualElement.MeasureMode.Undefined, float.NaN, VisualElement.MeasureMode.Undefined).x;

        static Label NameOf(VisualElement row) => (Label)row[0][0][row[0][0].childCount - 1][0];

        [Test]
        public void TeamNumbersStandUnderTheirHeadings([ValueSource(nameof(WIDTHS))] float width, [Values(2, 4)] int size)
        {
            var rows = new List<GDict>
            {
                Player(WIDEST, true, true, true), Player("mate", false, true, false, bot: true), Player("wwwwwwwwwwwwww", false, false, true), Player("foe", false, false, false, "left"),
            };
            if (size == 4)
                rows.AddRange(new[]
                {
                    Player("iiiiiiiiiiiiii", false, true, true), Player(WIDEST, false, true, false, "left"), Player(WIDEST, false, false, true, "left"), Player("x", false, false, true, bot: true),
                });
            var s = Scoreboard(Result(true, size), width, rows, WIDEST);
            Assert.That(s.Q("TeamTables").layout.width, Is.EqualTo(1120f), "_layout_table");
            // a table 550 wide, 4 px margins: the name keeps its width, each of the five columns is as wide as its heading or its longest
            // number (whatever the letters are), and what is left over they share alike. (Fixed shares, as before, cut a longer word.)
            const float NAME = ResultsScreen.TEAM_NAME_W;
            var words = new float[5];
            for (int i = 0; i < 5; i++)
                s.Q("TeamTables").Query<Label>("Value_" + i).ForEach(l => words[i] = Mathf.Max(words[i], Mathf.Ceil(WordWidth(l)) + ResultsScreen.TEAM_WORDS_APART));
            float over = 550f - 8f - NAME - words.Sum(), from = 4f + NAME;
            Assert.That(over, Is.GreaterThanOrEqualTo(0f), "there is room for the name and every word");
            var want = new float[5];
            for (int i = 0; i < 5; i++)
            {
                float wide = words[i] + over / 5f;
                want[i] = from + wide * 0.5f;
                from += wide;
            }
            int checkedRows = 0;
            for (int side = 0; side < 2; side++)
            {
                var table = s.Q("TeamTable_" + side);
                float x0 = table.worldBound.xMin;
                var heading = Middles(s.Q("TeamHeader_" + side)[0], x0);
                AssertUnder(want, heading, "the heading of team " + side + ", words of " + string.Join(" ", words) + ", columns of "
                    + string.Join(" ", s.Q("TeamHeader_" + side).Query<Label>().ToList().Select(l => l.layout.width)), ROUNDED);
                s.Q("TeamHeader_" + side).Query<Label>().ForEach(l =>
                    Assert.That(WordWidth(l), Is.LessThanOrEqualTo(l.layout.width + 0.5f), l.text + " fits its column"));
                for (int i = 0; i < rows.Count; i++)
                {
                    var row = table.Q("TeamRow_" + i);
                    if (row == null)
                        continue;
                    AssertUnder(heading, Middles(row[0], x0), "team " + side + ", row " + i);
                    var name = row.Q<Label>("Name");
                    Assert.That(name.worldBound.xMax - x0, Is.LessThanOrEqualTo(4f + NAME + 0.01f), "row " + i + ": the name ends before the numbers");
                    Assert.That(name.layout.width, Is.GreaterThan(100f), "row " + i + ": and has room beside its mark");
                    row.Query<Label>().ForEach(l => Assert.That(l == name || WordWidth(l) <= l.layout.width + 0.5f, Is.True, "row " + i + ": " + l.text + " is whole"));
                    checkedRows++;
                }
            }
            Assert.That(checkedRows, Is.EqualTo(size * 2));
        }
    }
}
