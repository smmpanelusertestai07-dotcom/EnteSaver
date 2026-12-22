// UiGrid against Godot's GridContainer: where a laid-out grid puts its children, how wide it makes them and its own
// minimum size.
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace WolfArena.UI.Tests
{
    public sealed class UiGridTests
    {
        UiFonts fonts;
        GodotWindow window;

        [SetUp]
        public void SetUp()
        {
            fonts = new UiFonts();
            window = new GodotWindow(fonts);
        }

        [TearDown]
        public void TearDown()
        {
            window.Dispose();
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

        [Test]
        public void AFrameAllocatesNothing()
        {
            UiGrid grid = Grid(3, 10, 4, 500f, "300x20* 10x20* 20x20*");
            QuietFrame.AllocatesNothing(grid.Sort, "the grid's Sort");
        }
    }
}
