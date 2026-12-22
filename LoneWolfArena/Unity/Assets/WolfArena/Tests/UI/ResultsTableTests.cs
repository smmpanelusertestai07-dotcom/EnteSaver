// results_screen.gd's SCOREBOARD (_column_head, _stat_row, _team_cells), laid out in a panel: every number stands under
// its heading, whatever the names and the numbers of its row are.
using System.Collections.Generic;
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

        [SetUp]
        public void RegisterTheServices()
        {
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
            Assert.That(row.Length, Is.EqualTo(6), what + ": six numbers");
            for (int i = 0; i < 6; i++)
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
            // _team_cells in a table 550 wide, 4 px margins: the name keeps its 150 (its 2.3 shares are less), then 1.5 and five times 1 of the rest
            float inner = 550f - 8f, one = (inner - 150f) / 6.5f;
            var want = new float[6];
            for (int i = 0; i < 6; i++)
                want[i] = 4f + 150f + (i == 0 ? one * 0.75f : one * (1.5f + (i - 1) + 0.5f));
            int checkedRows = 0;
            for (int side = 0; side < 2; side++)
            {
                var table = s.Q("TeamTable_" + side);
                float x0 = table.worldBound.xMin;
                var heading = Middles(s.Q("TeamHeader_" + side)[0], x0);
                AssertUnder(want, heading, "the heading of team " + side + ", as Godot shares it", ROUNDED);
                for (int i = 0; i < rows.Count; i++)
                {
                    var row = table.Q("TeamRow_" + i);
                    if (row == null)
                        continue;
                    AssertUnder(heading, Middles(row[0], x0), "team " + side + ", row " + i);
                    var name = row.Q<Label>("Name");
                    Assert.That(name.worldBound.xMax - x0, Is.LessThanOrEqualTo(4f + 150f + 0.01f), "row " + i + ": the name ends before the numbers");
                    checkedRows++;
                }
            }
            Assert.That(checkedRows, Is.EqualTo(size * 2));
        }
    }
}
