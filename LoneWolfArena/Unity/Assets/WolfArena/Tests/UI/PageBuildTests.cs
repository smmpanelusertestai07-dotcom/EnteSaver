// tests only: Assets/WolfArena/Tests/UI/PageBuildTests.cs (EditMode, WolfArena.UI.Tests).
// What it costs to open a page. Unity writes a warning, with the whole stack, for what a page does before it is on a panel
// (a text that is measured there has no screen to be measured for), and on a phone the 138 of CREATE ROOM > GAME were a
// standstill of 80 ms at every tap. So no page of the app (EveryPage, on a 16:9, a 4:3 and a 22:9 screen) writes one while
// it is built, and its tables, whose texts are measured when it comes to the panel, stand in their places from its first
// picture on.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace WolfArena.UI.Tests
{
    public class PageBuildTests
    {
        static readonly Dictionary<string, Action<int, int, EveryPage.Look>> ALL = new Dictionary<string, Action<int, int, EveryPage.Look>>
        {
            ["the login and the wardrobe"] = EveryPage.LoginAndWardrobe, ["the lobby and the coins"] = EveryPage.LobbyAndCoins,
            ["the settings"] = EveryPage.Settings, ["the friends"] = EveryPage.Social, ["the inbox"] = EveryPage.Inbox,
            ["the cups"] = EveryPage.Cups,
            ["the match"] = EveryPage.MatchScreens, ["the rooms"] = EveryPage.Rooms,
        };

        static IEnumerable<string> Pages => ALL.Keys;

        static readonly string[] SCREENS = { "1280x720", "1280x960", "1760x720" };

        static void Open(string pages, string screen, EveryPage.Look look)
        {
            string[] s = screen.Split('x');
            ALL[pages](int.Parse(s[0], CultureInfo.InvariantCulture), int.Parse(s[1], CultureInfo.InvariantCulture), look);
        }

        [Test]
        public void NoPageWritesAWarningWhileItIsBuilt([ValueSource(nameof(Pages))] string pages, [ValueSource(nameof(SCREENS))] string screen)
        {
            var warned = new List<string>();        // "page: N times what"
            var since = new List<string>();         // the lines written since the page before
            void Hear(string line, string stack, LogType type)
            {
                if (type != LogType.Log)
                    since.Add(line);
            }
            int built = 0;
            Application.logMessageReceived += Hear;
            try
            {
                Open(pages, screen, (page, root) =>
                {
                    built++;
                    warned.AddRange(since.GroupBy(line => line).Select(same => page + ": " + same.Count() + " times " + same.Key));
                    since.Clear();
                });
            }
            finally
            {
                Application.logMessageReceived -= Hear;
            }
            Assert.That(built, Is.GreaterThan(5));
            Assert.That(warned, Is.Empty);
        }

        static bool Shown(VisualElement e)
        {
            for (; e != null; e = e.hierarchy.parent)
                if (!UiLayout.IsVisible(e)) return false;
            return true;
        }

        /// The shown cells of a page's tables, where they stand on the screen.
        static List<(string cell, Rect at)> Cells(VisualElement root)
        {
            var cells = new List<(string, Rect)>();
            int n = 0;
            root.Query<UiGrid>().ForEach(grid =>
            {
                n++;
                for (int i = 0; i < grid.childCount; i++)
                    if (Shown(grid[i]))
                        cells.Add(("table " + n + " " + grid.name + ", " + i + " " + grid[i].name, grid[i].worldBound));
            });
            return cells;
        }

        /// The pages whose tables do move after the first picture, each with the reason.
        static readonly Dictionary<string, string> KNOWN = new Dictionary<string, string>
        {
            ["PROFILE career"] = "it is longer than its page: the scroll's bar comes a frame later and takes its 8 pixels from the two columns",
        };

        // these have no table of the kind that measures its texts (UiGrid): the cups' rows have their widths from the start
        static readonly string[] NO_TABLES = { "the settings", "the match", "the inbox", "the cups" };

        [Test]
        public void ItsTablesStandInTheirPlacesFromTheFirstPictureOn(
            [ValueSource(nameof(Pages))] string pages, [ValueSource(nameof(SCREENS))] string screen)
        {
            var first = new List<(string cell, Rect at)>();
            var moved = new List<string>();
            int seen = 0;
            EveryPage.AtFirst = (page, root) => first = Cells(root);
            try
            {
                Open(pages, screen, (page, root) =>
                {
                    List<(string cell, Rect at)> then = Cells(root);
                    Assert.That(then.Count, Is.EqualTo(first.Count), page);
                    for (int i = 0; i < then.Count; i++, seen++)
                    {
                        Rect a = first[i].at, b = then[i].at;
                        if (Mathf.Max(Mathf.Abs(a.x - b.x), Mathf.Abs(a.y - b.y), Mathf.Abs(a.width - b.width), Mathf.Abs(a.height - b.height)) > 0.5f && !KNOWN.ContainsKey(page))
                            moved.Add(page + ": " + then[i].cell + " " + a + " -> " + b);
                    }
                });
            }
            finally
            {
                EveryPage.AtFirst = null;
            }
            Assert.That(moved, Is.Empty);
            if (Array.IndexOf(NO_TABLES, pages) < 0)
                Assert.That(seen, Is.GreaterThan(10), "it has tables");
        }
    }
}
