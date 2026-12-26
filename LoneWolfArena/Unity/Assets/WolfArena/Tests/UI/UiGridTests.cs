// UiGrid against Godot's GridContainer: where a laid-out grid puts its children, how wide it makes them and its own
// minimum size: children with a size of their own first, then what the pages put in their tables: texts, boxes, panels and
// buttons, whose size is what they show.
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;

namespace WolfArena.UI.Tests
{
    public sealed class UiGridTests
    {
        GodotLetters fonts;         // (Godot sorted these grids in them)
        GodotWindow window;

        [SetUp]
        public void SetUp()
        {
            Services.Reset();
            fonts = new GodotLetters();
            Services.Register<IUiFonts>(fonts);
            window = new GodotWindow(fonts);
        }

        [TearDown]
        public void TearDown()
        {
            window.Dispose();
            Services.Reset();
            fonts.Dispose();
        }

        /// <summary>A grid of children "WIDTHxHEIGHT" (custom_minimum_size; "*" after one that is SIZE_EXPAND_FILL
        /// across, "-" before a hidden one), at `width` in the window, laid out once: as on the page's first frame.</summary>
        UiGrid Grid(int columns, int hSeparation, int vSeparation, float width, string children)
        {
            var grid = new UiGrid { Columns = columns, HSeparation = hSeparation, VSeparation = vSeparation };
            foreach (string child in children.Split(' '))
            {
                var c = new VisualElement();
                string[] size = child.Trim('-', '*').Split('x');
                UiLayout.SetCustomMinimumSize(c, new Vector2(float.Parse(size[0], CultureInfo.InvariantCulture), float.Parse(size[1], CultureInfo.InvariantCulture)));
                if (child.EndsWith("*", System.StringComparison.Ordinal))
                    UiLayout.SetSizeFlagsHorizontal(c, UiLayout.SIZE_EXPAND_FILL);
                if (child.StartsWith("-", System.StringComparison.Ordinal))
                    UiLayout.SetVisible(c, false);
                grid.AddChild(c);
            }
            grid.style.position = Position.Absolute;
            grid.style.width = width;
            window.Root.Add(grid);
            window.LayOut();
            return grid;
        }

        /// <summary>The shown children as they are laid out: "x,y WIDTHxHEIGHT".</summary>
        static string Cells(UiGrid grid)
        {
            var cells = new List<string>();
            foreach (VisualElement c in grid.Children())
                if (UiLayout.IsVisible(c))
                    cells.Add(string.Format(CultureInfo.InvariantCulture, "{0},{1} {2}x{3}", c.layout.x, c.layout.y, c.layout.width, c.layout.height));
            return string.Join(" | ", cells);
        }

        static string Size(float w, float h) => string.Format(CultureInfo.InvariantCulture, "{0}x{1}", w, h);

        /// <summary>The expected ones are Godot 4.7.2's own: a GridContainer of the same children, sized and sorted
        /// headless.</summary>
        [TestCase(2, 12, 6, 711f, "0x42* 0x42* 0x42* 0x42*", "12x90", "0,0 350x42 | 362,0 349x42 | 0,48 350x42 | 362,48 349x42",
            TestName = "TwoColumnsShareTheWidth_TheOddPixelIsTheFirstOnes")]
        [TestCase(2, 12, 6, 712f, "0x42* 0x42* 0x42*", "12x90", "0,0 350x42 | 362,0 350x42 | 0,48 350x42",
            TestName = "TwoColumns_TheLastRowsOneChildKeepsItsColumn")]
        [TestCase(3, 12, 12, 800f, "0x80* 0x80* 0x80* 0x80* 0x80* 0x80*", "24x172",
            "0,0 259x80 | 271,0 259x80 | 542,0 258x80 | 0,92 259x80 | 271,92 259x80 | 542,92 258x80", TestName = "ThreeColumnsShareTheWidth")]
        [TestCase(4, 12, 12, 1183f, "0x236* 0x236* 0x236* 0x236*", "36x236", "0,0 287x236 | 299,0 287x236 | 598,0 287x236 | 897,0 286x236",
            TestName = "FourColumnsShareTheWidth")]
        [TestCase(3, 10, 4, 500f, "100x20 50x20* 60x20 40x30 10x10 70x5", "240x54",
            "0,0 100x20 | 110,0 310x20 | 430,0 70x20 | 0,24 100x30 | 110,24 310x30 | 430,24 70x30",
            TestName = "FixedColumnsKeepTheirMinimum_TheExpandingOneTakesTheRest")]
        [TestCase(3, 10, 4, 500f, "300x20* 10x20* 20x20*", "350x20", "0,0 300x20 | 310,0 90x20 | 410,0 90x20",
            TestName = "AColumnOverItsShareKeepsItsMinimum_TheOthersShareTheRest")]
        [TestCase(3, 10, 4, 500f, "300x20* 170x20* 20x20*", "510x20", "0,0 300x20 | 310,0 170x20 | 490,0 20x20",
            TestName = "NoColumnIsUnderItsMinimum_TheGridGrows")]
        [TestCase(3, 10, 4, 100f, "300x20* 300x20* 20x20", "640x20", "0,0 300x20 | 310,0 300x20 | 620,0 20x20",
            TestName = "AGridTooNarrowForItsMinimumsKeepsThem")]
        [TestCase(2, 12, 6, 712f, "0x42* -900x99* 0x42* 0x42*", "12x90", "0,0 350x42 | 362,0 350x42 | 0,48 350x42",
            TestName = "AHiddenChildTakesNoCell")]
        [TestCase(2, 12, 6, 712f, "100x42 -50x42* 60x42", "172x42", "0,0 100x42 | 112,0 60x42",
            TestName = "AHiddenExpandingChildExpandsNoColumn")]
        [TestCase(4, 12, 6, 712f, "0x42* 0x42*", "12x42", "0,0 175x42 | 187,0 175x42", TestName = "TheEmptyColumnsTakeTheirShare")]
        [TestCase(4, 12, 6, 712f, "50x42 60x42*", "122x42", "0,0 50x42 | 62,0 217x42", TestName = "TheEmptyColumnsShareWithTheExpandingOne")]
        [TestCase(4, 12, 6, 712f, "50x42 60x42", "122x42", "0,0 50x42 | 62,0 60x42", TestName = "WithNoExpandingChildEveryColumnIsItsMinimum")]
        public void TheCellsAreGodots(int columns, int hSeparation, int vSeparation, float width, string children, string minimum, string cells)
        {
            UiGrid grid = Grid(columns, hSeparation, vSeparation, width, children);
            Assert.That(Cells(grid), Is.EqualTo(cells));
            Assert.That(Size(grid.style.minWidth.value.value, grid.style.minHeight.value.value), Is.EqualTo(minimum), "the grid's own minimum");
            Assert.That(Size(grid.layout.width, grid.layout.height), Is.EqualTo(Size(Mathf.Max(width, grid.style.minWidth.value.value),
                grid.style.minHeight.value.value)), "the grid's size");
        }

        [Test]
        public void AWidthThatChangesLaterIsShared()
        {
            UiGrid grid = Grid(2, 12, 6, 711f, "0x42* 0x42* 0x42*");
            grid.style.width = 500f;
            window.LayOut();
            Assert.That(Cells(grid), Is.EqualTo("0,0 244x42 | 256,0 244x42 | 0,48 244x42"), "in the layout that changed it");
            grid.style.width = 20f;
            window.LayOut();
            Assert.That(Cells(grid), Is.EqualTo("0,0 4x42 | 16,0 4x42 | 0,48 4x42"));
        }

        /// <summary>As the pages have it: in a column that gives it its width.</summary>
        [Test]
        public void AGridInAColumnSharesTheColumnsWidth()
        {
            var column = new UiBox(true);
            var grid = new UiGrid { Columns = 3, HSeparation = 12, VSeparation = 12 };
            for (int i = 0; i < 3; i++)
            {
                var c = new VisualElement();
                UiLayout.SetCustomMinimumSize(c, new Vector2(0f, 80f));
                UiLayout.SetSizeFlagsHorizontal(c, UiLayout.SIZE_EXPAND_FILL);
                grid.Add(c);
            }
            column.AddChild(grid);
            column.style.position = Position.Absolute;
            column.style.width = 800f;
            window.Root.Add(column);
            window.LayOut();
            Assert.That(Cells(grid), Is.EqualTo("0,0 259x80 | 271,0 259x80 | 542,0 258x80"));
            Assert.That(column.layout.height, Is.EqualTo(80f));
        }

        [Test]
        public void AChildThatStartsToExpandOrHidesIsFollowed()
        {
            UiGrid grid = Grid(2, 12, 6, 712f, "100x42 60x42");
            UiLayout.SetSizeFlagsHorizontal(grid[1], UiLayout.SIZE_EXPAND_FILL);
            window.LayOut();
            Assert.That(Cells(grid), Is.EqualTo("0,0 100x42 | 112,0 600x42"));
            UiLayout.SetVisible(grid[0], false);
            window.LayOut();
            Assert.That(Cells(grid), Is.EqualTo("0,0 356x42"), "the expanding child and the empty column share the width");
        }

        // ------------------------------------------------------------------ texts: a child's minimum is what it shows

        const int EXPAND = UiLayout.SIZE_EXPAND_FILL;
        const string RUPEE = "\u20b9";
        const string LONG = "The friend's phone has an older version of the game: both need the same version to play together.";

        /// <summary>ui.gd label(text, size, colour, kind) with a custom_minimum_size and its size flags.</summary>
        static Label Text(string text, int size, string kind, float minW = 0f, float minH = 0f, int across = UiLayout.SIZE_FILL, int down = -1)
        {
            Label l = UiKit.Label(text, size, Color.white, kind);
            if (minW > 0f || minH > 0f) UiLayout.SetCustomMinimumSize(l, new Vector2(minW, minH));
            if (across != UiLayout.SIZE_FILL) UiLayout.SetSizeFlagsHorizontal(l, across);
            if (down >= 0) UiLayout.SetSizeFlagsVertical(l, down);
            return l;
        }

        /// <summary>autowrap_mode WORD_SMART.</summary>
        static Label Wrapped(Label l)
        {
            l.style.whiteSpace = WhiteSpace.Normal;
            return l;
        }

        /// <summary>A grid of these children in the window, laid out once (`width` 0: as wide as it has to be).</summary>
        UiGrid Table(int columns, int hSeparation, int vSeparation, float width, params VisualElement[] children)
        {
            var grid = new UiGrid { Columns = columns, HSeparation = hSeparation, VSeparation = vSeparation };
            foreach (VisualElement c in children) grid.AddChild(c);
            grid.style.position = Position.Absolute;
            if (width > 0f) grid.style.width = width;
            window.Root.Add(grid);
            window.LayOut();
            return grid;
        }

        /// <summary>How much wider than Godot's a "heavy" text of ours is, in whole pixels: the caps keep more room after each
        /// letter (GodotLetters.CAPS_SPACING, his embolden / 64 em), so that they do not run together on a phone.</summary>
        static float Caps(string text, int size) =>
            Mathf.Round(text.Length * (GodotLetters.CAPS_SPACING - GodotLetters.HIS_CAPS_SPACING) / 100f * size);

        /// <summary>The shown children stand where Godot 4.7.2's do ("x,y WIDTHxHEIGHT" each, and the grid's minimum size: a
        /// GridContainer of the same children in the same fonts, sorted headless). Down to the pixel; across to
        /// `across` pixels, because UI Toolkit rounds the letters' widths in its own way. `wider`: how much more each column
        /// takes here than in Godot (Caps), less than 0 for an expanding one that gives it: the columns after it move by as
        /// much, a child as wide as its column goes with it, and a smaller one keeps its width and its place in the column.</summary>
        static void CellsAre(UiGrid grid, string minimum, string godots, float across = 1f, float down = 0f, string when = "", float[] wider = null)
        {
            wider ??= new float[grid.Columns];
            Assert.That(wider.Length, Is.EqualTo(grid.Columns), "one number for each column");
            string all = when + ": " + Cells(grid) + " (Godot: " + godots + "; columns wider by " + string.Join(" ", System.Array.ConvertAll(wider,
                w => w.ToString(CultureInfo.InvariantCulture))) + ")";
            var cells = new List<VisualElement>();
            foreach (VisualElement c in grid.Children())
                if (UiLayout.IsVisible(c)) cells.Add(c);
            string[] each = godots.Split(new[] { " | " }, System.StringSplitOptions.None);
            Assert.That(cells.Count, Is.EqualTo(each.Length), all);
            var his = new Rect[each.Length];
            var left = new float[grid.Columns];             // (Godot's columns: from the first child's left to the last one's right)
            var right = new float[grid.Columns];
            for (int c = 0; c < left.Length; c++) left[c] = float.MaxValue;
            for (int i = 0; i < each.Length; i++)
            {
                string[] n = each[i].Split(',', ' ', 'x');
                float N(int j) => float.Parse(n[j], CultureInfo.InvariantCulture);
                his[i] = new Rect(N(0), N(1), N(2), N(3));
                int c = i % grid.Columns;
                left[c] = Mathf.Min(left[c], his[i].x);
                right[c] = Mathf.Max(right[c], his[i].xMax);
            }
            for (int i = 0; i < each.Length; i++)
            {
                int c = i % grid.Columns;
                float moved = 0f, free = right[c] - left[c] - his[i].width;
                for (int k = 0; k < c; k++) moved += wider[k];
                float x = his[i].x + moved + (free > 0f ? wider[c] * (his[i].x - left[c]) / free : 0f);
                float width = his[i].width + (free > 0f ? 0f : wider[c]);
                Rect r = cells[i].layout;
                Assert.That(r.x, Is.EqualTo(x).Within(across), "x of " + i + " of " + all);
                Assert.That(r.y, Is.EqualTo(his[i].y).Within(down), "y of " + i + " of " + all);
                Assert.That(r.width, Is.EqualTo(width).Within(across), "width of " + i + " of " + all);
                Assert.That(r.height, Is.EqualTo(his[i].height).Within(down), "height of " + i + " of " + all);
            }
            string[] m = minimum.Split('x');
            float more = 0f;
            foreach (float w in wider) more += Mathf.Max(0f, w);        // (what an expanding column gives is no part of its minimum)
            Assert.That(grid.style.minWidth.value.value, Is.EqualTo(float.Parse(m[0], CultureInfo.InvariantCulture) + more).Within(2f * across), "the grid's own minimum across, " + all);
            Assert.That(grid.style.minHeight.value.value, Is.EqualTo(float.Parse(m[1], CultureInfo.InvariantCulture)).Within(down), "the grid's own minimum down, " + all);
            Assert.That(grid.layout.height, Is.EqualTo(grid.style.minHeight.value.value), "the grid's height, " + all);
            for (int i = 0; i < cells.Count; i++)
                for (int j = 0; j < i; j++)
                    Assert.That(cells[i].layout.Overlaps(cells[j].layout), Is.False, j + " and " + i + " lie on each other, " + all);
        }

        /// <summary>The PAID CHALLENGE INVITE's table (lobby_wallets.gd): keys without any size of their own and values with
        /// only a width, two of them cut at the edge.</summary>
        [Test]
        public void EveryTextHasItsOwnLine()
        {
            UiGrid grid = Table(2, 24, 6, 0f,
                Text("ROOM", 17, "bold"), UiKit.Ellipsis(Text("FRIDAY BRAWL", 19, "heavy", 420f)),
                Text("TEAM SIZE", 17, "bold"), UiKit.Ellipsis(Text("DUO (2 VS 2)", 19, "heavy", 420f)),
                Text("ENTRY", 17, "bold"), Text("20 COINS", 19, "heavy"),
                Text("PRIZE POOL", 17, "bold"), Text("UP TO 80 DIAMONDS", 19, "heavy"));
            CellsAre(grid, "524x114", "0,1 80x22 | 104,0 420x24 | 0,31 80x22 | 104,30 420x24 | 0,61 80x22 | 104,60 420x24 | 0,91 80x22 | 104,90 420x24");
        }

        /// <summary>Every font of the game in other sizes and lengths, digits, the rupee sign (Godot gives a text with one in
        /// the heavy font a pixel more down).</summary>
        [Test]
        public void LabelsOfOtherFontsSizesAndLengths()
        {
            UiGrid grid = Table(3, 12, 4, 0f,
                Text("A", 14, "semi"), Text("SHADOWHUNTER77", 22, "title"), Text("1 234 567 890", 21, "number"),
                Text("REQUEST ID", 17, "bold"), Text("100 DIAMONDS  =  " + RUPEE + "50", 19, "heavy"), Text(RUPEE, 30, "number"),
                Text("WWWWWWWWWWWWWW", 15, "bold"), Text("i", 34, "heavy"), Text("name@bank", 16, "italic"));
            CellsAre(grid, "427x125", "0,6 170x19 | 182,2 134x27 | 328,0 99x31 | 0,46 170x22 | 182,44 134x25 | 328,35 99x44"
                + " | 0,94 170x20 | 182,83 134x42 | 328,94 99x20", 2f, 1f, wider: new[] { 0f, Caps("100 DIAMONDS  =  " + RUPEE + "50", 19), 0f });
        }

        /// <summary>A name of 24 of the widest letters makes its column as wide as it is; one that is cut at its edge asks for
        /// its own size only and takes the column's.</summary>
        [Test]
        public void AVeryLongNameWidensItsColumn()
        {
            UiGrid grid = Table(2, 20, 6, 400f,
                Text("ROOM", 17, "bold"), Text("WWWWWWWWWWWWWW WWWWWWWWW", 19, "heavy"),
                Text("ROOM", 17, "bold"), UiKit.Ellipsis(Text("WWWWWWWWWWWWWW WWWWWWWWW", 19, "heavy", 100f)));
            CellsAre(grid, "313x54", "0,1 41x22 | 61,0 252x24 | 0,31 41x22 | 61,30 252x24", 3f,
                wider: new[] { 0f, Caps("WWWWWWWWWWWWWW WWWWWWWWW", 19) });
        }

        /// <summary>A text that wraps is as high as its lines at the width it gets, in an expanding column and with a width of
        /// its own.</summary>
        [Test]
        public void AWrappedTextIsAsHighAsItsLines()
        {
            UiGrid grid = Table(2, 10, 6, 500f,
                Text("WHY", 17, "bold"), Wrapped(Text(LONG, 16, "semi", 0f, 0f, EXPAND)),
                Text("AND", 17, "bold"), Wrapped(Text("one two three", 16, "semi", 0f, 0f, EXPAND)));
            CellsAre(grid, "44x73", "0,11 33x22 | 43,0 457x45 | 0,51 33x22 | 43,51 457x21");
            grid.style.width = 300f;                        // (narrower: more lines, in the same layout)
            window.LayOut();
            CellsAre(grid, "44x97", "0,23 33x22 | 43,0 257x69 | 0,75 33x22 | 43,75 257x21", when: "narrower");
            grid.RemoveFromHierarchy();
            grid = Table(2, 10, 6, 0f,
                Wrapped(Text("one two three four five six seven", 16, "semi", 120f)), Text("A", 17, "bold"),
                Text("B", 17, "bold"), Wrapped(Text("one", 16, "semi", 60f)));
            CellsAre(grid, "190x73", "0,0 120x45 | 130,11 60x22 | 0,51 120x22 | 130,51 60x21", when: "a width of its own");
        }

        /// <summary>A child with no size and nothing to show takes a cell and asks for nothing.</summary>
        [Test]
        public void AChildWithoutAnyMinimumTakesItsCell()
        {
            UiGrid grid = Table(3, 8, 8, 0f,
                Text("LEFT", 17, "bold"), new VisualElement(), Text("RIGHT", 17, "bold"),
                new VisualElement(), Text("MID", 24, "heavy"), new VisualElement());
            CellsAre(grid, "116x60", "0,0 31x22 | 39,0 28x22 | 75,0 41x22 | 0,30 31x30 | 39,30 28x30 | 75,30 41x30");
        }

        /// <summary>The room page's rules (rooms_ui.gd): keys that are cut at the edge share what their values leave.</summary>
        [Test]
        public void CutTextsShareWhatTheirValuesLeave()
        {
            Label Value(string text)
            {
                Label l = Text(text, 15, "heavy");
                l.style.unityTextAlign = TextAnchor.UpperRight;
                return l;
            }
            Label Key(string text) => UiKit.Ellipsis(Text(text, 14, "heavy", 0f, 0f, EXPAND));
            UiGrid grid = Table(4, 10, 2, 420f, Key("ROUNDS TO WIN"), Value("5"), Key("HP"), Value("200"), Key("MOVEMENT SPEED"), Value("100%"),
                Key("JUMP HEIGHT"), Value("NORMAL"), Key("GUN"), Value("ONE GUN"));
            CellsAre(grid, "111x61", "0,0 156x18 | 166,0 40x19 | 216,0 155x18 | 381,0 39x19 | 0,21 156x18 | 166,21 40x19 | 216,21 155x18 | 381,21 39x19"
                + " | 0,42 156x18 | 166,42 40x19", 2f);
        }

        /// <summary>Keys with a size of their own beside values without one (the room page as it was first).</summary>
        [Test]
        public void ATextLowerThanItsRowStandsInItsMiddle()
        {
            UiGrid grid = Table(2, 4, 4, 0f,
                Text("ROUNDS TO WIN", 14, "heavy", 190f, 28f), Text("FIRST TO 5", 15, "heavy"),
                Text("HP", 14, "heavy", 190f, 28f), Text("200", 15, "heavy"),
                Text("MOVEMENT SPEED", 14, "heavy", 190f, 28f), Text("100%", 15, "heavy"));
            CellsAre(grid, "243x92", "0,0 190x28 | 194,4 49x19 | 0,32 190x28 | 194,36 49x19 | 0,64 190x28 | 194,68 49x19",
                wider: new[] { 0f, Caps("FIRST TO 5", 15) });
        }

        [Test]
        public void AChildSmallerThanItsCellStandsByItsSizeFlags()
        {
            const int BEGIN = UiLayout.SIZE_SHRINK_BEGIN, CENTER = UiLayout.SIZE_SHRINK_CENTER, END = UiLayout.SIZE_SHRINK_END, FILL = UiLayout.SIZE_FILL;
            Label Tall() => Text("TALL", 34, "heavy");
            UiGrid grid = Table(2, 6, 6, 300f, Tall(), Text("begin", 14, "bold", 0f, 0f, BEGIN, BEGIN), Tall(), Text("fill", 14, "bold", 0f, 0f, FILL, FILL),
                Tall(), Text("center", 14, "bold", 0f, 0f, CENTER, CENTER), Tall(), Text("end", 14, "bold", 0f, 0f, END, END),
                Tall(), Text("a much longer text", 14, "bold", 0f, 0f, EXPAND));
            CellsAre(grid, "164x234", "0,0 49x42 | 55,0 33x19 | 0,48 49x42 | 55,48 245x42 | 0,96 49x42 | 159,107 37x19 | 0,144 49x42 | 278,167 22x19"
                + " | 0,192 49x42 | 55,203 245x19", 2f, wider: new[] { Caps("TALL", 34), -Caps("TALL", 34) });
        }

        /// <summary>CREATE ROOM > GAME's YES / NO rules (rooms_ui.gd): rows without a size of their own.</summary>
        [Test]
        public void ARowOfButtonsIsAsLargeAsWhatStandsInIt()
        {
            UiBox YesNo(string text)
            {
                var row = new UiBox(false) { Separation = 10 };
                row.AddChild(Text(text, 15, "heavy", 230f, 48f));
                row.AddChild(new UiButton { CustomMinimumSize = new Vector2(34f, 34f) });
                foreach (string answer in new[] { "YES", "NO" }) row.AddChild(UiKit.Button(answer, 17, "dark", new Vector2(100f, 48f)));
                return row;
            }
            UiGrid grid = Table(2, 24, 6, 0f, YesNo("FRIENDLY FIRE"), YesNo("GRENADES"), YesNo("HEADSHOTS ONLY"));
            CellsAre(grid, "1012x102", "0,0 494x48 | 518,0 494x48 | 0,54 494x48", 0f);
        }

        /// <summary>A column of two texts, a panel with margins, a button, a grid in the grid and a row with a hidden text in it.</summary>
        [Test]
        public void ABoxAPanelAButtonAndAGridAreAsLargeAsWhatTheyShow()
        {
            var column = new UiBox(true) { Separation = 3 };
            column.AddChild(Text("KILLS", 14, "bold"));
            column.AddChild(Text("1234", 24, "number"));
            var panel = new UiPanel();
            panel.AddThemeStyleboxOverride("panel", UiKit.Box(Color.black, 8, 0, Color.white, 12f));
            panel.AddChild(Text("IN A PANEL", 17, "bold"));
            var inner = new UiGrid { Columns = 2 };
            foreach (string t in new[] { "a", "bb", "ccc", "dddd" }) inner.AddChild(Text(t, 20, "heavy"));
            var row = new UiBox(false) { Separation = 4 };
            row.AddChild(Text("SEEN", 15, "bold"));
            Label hidden = Text("NOT SEEN", 15, "bold");
            row.AddChild(hidden);
            UiLayout.SetVisible(hidden, false);
            row.AddChild(Text("SEEN", 15, "bold"));
            UiGrid grid = Table(3, 5, 5, 0f, column, panel, UiKit.Button("A BUTTON WITH A LONG TEXT", 18, "dark", new Vector2(60f, 40f)), inner, row);
            CellsAre(grid, "403x114", "0,0 62x57 | 67,0 100x57 | 172,0 231x57 | 0,62 62x52 | 67,62 100x52", 2f);
        }

        /// <summary>A text that changes while the page is open, one that goes, comes back or is removed, and another font size:
        /// the cells follow in the layout of the same frame.</summary>
        [Test]
        public void TheCellsFollowATextThatChanges()
        {
            Label entry = Text("20 COINS", 19, "heavy"), key = Text("PRIZE POOL", 17, "bold"), pool = Text("UP TO 80 DIAMONDS", 19, "heavy");
            UiGrid grid = Table(2, 24, 6, 0f, Text("ENTRY", 17, "bold"), entry, key, pool, Text("STATE", 17, "bold"), Text("WAITING", 19, "heavy"));
            CellsAre(grid, "220x84", "0,1 80x22 | 104,0 116x24 | 0,31 80x22 | 104,30 116x24 | 0,61 80x22 | 104,60 116x24", when: "at first",
                wider: new[] { 0f, Caps("UP TO 80 DIAMONDS", 19) });
            pool.text = "UP TO 1600 DIAMONDS FOR EVERY WINNER";
            window.LayOut();
            CellsAre(grid, "350x84", "0,1 80x22 | 104,0 246x24 | 0,31 80x22 | 104,30 246x24 | 0,61 80x22 | 104,60 246x24", 2f, when: "a longer text",
                wider: new[] { 0f, Caps("UP TO 1600 DIAMONDS FOR EVERY WINNER", 19) });
            pool.text = "NONE";
            window.LayOut();
            float[] coins = { 0f, Caps("20 COINS", 19) };       // (the widest of the values from here on)
            CellsAre(grid, "158x84", "0,1 80x22 | 104,0 54x24 | 0,31 80x22 | 104,30 54x24 | 0,61 80x22 | 104,60 54x24", when: "a shorter one", wider: coins);
            UiLayout.SetVisible(key, false);
            UiLayout.SetVisible(pool, false);
            window.LayOut();
            CellsAre(grid, "122x54", "0,1 44x22 | 68,0 54x24 | 0,31 44x22 | 68,30 54x24", when: "a row hidden", wider: coins);
            UiLayout.SetVisible(key, true);
            UiLayout.SetVisible(pool, true);
            window.LayOut();
            CellsAre(grid, "158x84", "0,1 80x22 | 104,0 54x24 | 0,31 80x22 | 104,30 54x24 | 0,61 80x22 | 104,60 54x24", when: "shown again", wider: coins);
            grid.RemoveAt(5);
            grid.RemoveAt(4);
            entry.style.fontSize = 34;
            grid.Sort();                                    // (the frame's own: a test's panel runs no scheduler)
            window.LayOut();
            CellsAre(grid, "199x72", "0,10 80x22 | 104,0 95x42 | 0,49 80x22 | 104,48 95x24", when: "the last row removed, a larger font",
                wider: new[] { 0f, Caps("20 COINS", 34) });
            entry.text = "";
            window.LayOut();
            CellsAre(grid, "136x72", "0,10 80x22 | 104,0 32x42 | 0,49 80x22 | 104,48 32x24", when: "an empty text keeps its line",
                wider: new[] { 0f, Caps("NONE", 19) });
        }

        /// <summary>A text that arrives in a row of the grid, not in the grid itself.</summary>
        [Test]
        public void TheCellsFollowATextInARow()
        {
            var row = new UiBox(false) { Separation = 10 };
            Label name = Text("A", 17, "bold");
            row.AddChild(name);
            UiGrid grid = Table(2, 4, 4, 0f, row, Text("B", 17, "bold"));
            float at = grid[1].layout.x;
            name.text = "SHADOWHUNTER77";
            window.LayOut();
            Assert.That(grid[1].layout.x, Is.EqualTo(row.layout.xMax + 4f), Cells(grid));
            Assert.That(grid[1].layout.x, Is.GreaterThan(at + 60f), Cells(grid));
            Assert.That(name.layout.width, Is.LessThanOrEqualTo(row.layout.width), "the row holds its text");
            row.AddChild(Text("LATER", 17, "bold"));
            grid.Sort();                                    // (the frame's own)
            window.LayOut();
            Assert.That(row[1].worldBound.xMax, Is.LessThanOrEqualTo(row.worldBound.xMax + 0.5f), Cells(grid));
            Assert.That(grid[1].layout.x, Is.EqualTo(row.layout.xMax + 4f), Cells(grid));
        }

        static uint Version(VisualElement e)
        {
            // (every change of a style or a layout raises it)
            object panel = e.panel;
            return (uint)panel.GetType().GetProperty("version", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public
                | System.Reflection.BindingFlags.NonPublic).GetValue(panel);
        }

        UiGrid TextsOfEveryKind() => Table(2, 10, 6, 500f,
            Text("WHY", 17, "bold"), Wrapped(Text(LONG, 16, "semi", 0f, 0f, EXPAND)),
            UiKit.Ellipsis(Text("SHADOWHUNTER77", 19, "heavy", 60f)), UiKit.Button("A BUTTON", 18, "dark", new Vector2(60f, 40f)));

        /// <summary>A page is built before it is on a panel, where no text can be measured for the screen (UI Toolkit warns of
        /// each, with its stack): its grids wait, and measure each text once when they come there. The first layout then has
        /// all in its place, as every test here lays out such a grid once.</summary>
        [Test]
        public void AGridMeasuresNothingBeforeItIsOnAPanel_ThenEachTextOnce()
        {
            var warned = new List<string>();
            void Hear(string line, string stack, LogType type)
            {
                if (type != LogType.Log) warned.Add(line);
            }
            Application.logMessageReceived += Hear;
            try
            {
                var inner = new UiGrid { Columns = 2 };
                inner.AddChild(Text("A", 14, "bold"));
                inner.AddChild(Text("LONGER", 14, "bold"));
                var row = new UiBox(false) { Separation = 10 };
                row.AddChild(Text("IN A ROW", 17, "bold"));
                var grid = new UiGrid { Columns = 2, HSeparation = 10, VSeparation = 6 };
                foreach (VisualElement c in new VisualElement[] { Text("WHY", 17, "bold"), row, UiKit.Button("A BUTTON", 18, "dark", new Vector2(60f, 40f)), inner })
                    grid.AddChild(c);
                UiLayout.SetSizeFlagsHorizontal(grid[0], UiLayout.SIZE_SHRINK_END);
                UiLayout.SetVisible(grid[0], false);
                UiLayout.SetVisible(grid[0], true);
                grid.Sort();
                Assert.That(grid.TextsMeasured + inner.TextsMeasured, Is.EqualTo(0), "it is on no panel");
                grid.style.position = Position.Absolute;
                window.Root.Add(grid);
                Assert.That(grid.TextsMeasured + inner.TextsMeasured, Is.EqualTo(5), "it came to the panel");
                float wide = grid.style.minWidth.value.value;
                window.LayOut();
                Assert.That(grid.layout.width, Is.EqualTo(wide), "as wide as it said then");
                Assert.That(grid.TextsMeasured + inner.TextsMeasured, Is.EqualTo(5), "each text once");
                Assert.That(warned, Is.Empty);
            }
            finally
            {
                Application.logMessageReceived -= Hear;
            }
        }

        [Test]
        public void AFrameInWhichNothingChangedDoesNoLayoutWork()
        {
            UiGrid grid = TextsOfEveryKind();
            window.LayOut();
            int laidOut = 0;
            foreach (VisualElement c in grid.Children())
                c.RegisterCallback<GeometryChangedEvent>(_ => laidOut++);
            uint version = Version(grid);
            int measured = grid.TextsMeasured;
            for (int frame = 0; frame < 5; frame++) grid.Sort();
            Assert.That(Version(grid), Is.EqualTo(version), "no style of the panel changed");
            window.LayOut();
            Assert.That(laidOut, Is.EqualTo(0), "no child was laid out again");
            Assert.That(grid.TextsMeasured, Is.EqualTo(measured), "no text was measured again");
            ((Label)grid[0]).text = "WHO";
            window.LayOut();
            Assert.That(grid.TextsMeasured, Is.EqualTo(measured + 1), "a text that changed: that one only");
        }

        [Test]
        public void AFrameAllocatesNothing()
        {
            UiGrid grid = Grid(3, 10, 4, 500f, "300x20* 10x20* 20x20*");
            QuietFrame.AllocatesNothing(grid.Sort, "the grid's Sort");
            grid = TextsOfEveryKind();
            QuietFrame.AllocatesNothing(grid.Sort, "the Sort of a grid of texts");
        }
    }
}
