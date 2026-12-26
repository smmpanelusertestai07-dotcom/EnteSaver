// tests only: Assets/WolfArena/Tests/UI/SharedRowTests.cs (EditMode, WolfArena.UI.Tests).
// Children that share a row in Godot (SIZE_EXPAND_FILL) are equally wide, whatever stands in them: a BoxContainer shares out its
// whole width, UI Toolkit what the texts leave of it unless the child's flexBasis is 0.
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    public class SharedRowTests
    {
        static readonly string[] SCREENS = { "1280x720", "1280x960", "1760x720" };

        static void Open(Action<int, int, EveryPage.Look> all, string screen, EveryPage.Look look)
        {
            string[] s = screen.Split('x');
            all(int.Parse(s[0], CultureInfo.InvariantCulture), int.Parse(s[1], CultureInfo.InvariantCulture), look);
        }

        /// `row`, from the left: each as wide as the others, `gap` between them, from the parent's left side to its right.
        static void AssertShared(string page, float gap, List<Rect> row, Rect parent)
        {
            float wide = (parent.width - gap * (row.Count - 1)) / row.Count;
            for (int i = 0; i < row.Count; i++)
            {
                Assert.That(row[i].width, Is.EqualTo(wide).Within(1f), page + ": the width of number " + (i + 1));
                Assert.That(row[i].x, Is.EqualTo(parent.x + i * (wide + gap)).Within(1f), page + ": the place of number " + (i + 1));
            }
        }

        /// lobby_coins.gd _wallets: 603 px each in Godot at 1280 x 720 (568 and 636 before).
        [Test]
        public void TheCoinsAndTheDiamondsCardAreEquallyWide([ValueSource(nameof(SCREENS))] string screen)
        {
            int pages = 0;
            Open(EveryPage.LobbyAndCoins, screen, (page, root) =>
            {
                if (!page.StartsWith("COINS", StringComparison.Ordinal)) return;
                pages++;
                VisualElement top = root.Q("CoinsTop");
                AssertShared(screen + " " + page, 14f, new List<Rect> { top.Q("CoinsWallet_coins").worldBound, top.Q("CoinsWallet_diamonds").worldBound }, top.worldBound);
            });
            Assert.That(pages, Is.GreaterThan(0));
        }

        /// The PAY page's BACK and CANCEL (220 and 238 before).
        [Test]
        public void TheTwoButtonsOfThePayPageAreEquallyWide([ValueSource(nameof(SCREENS))] string screen)
        {
            int pages = 0;
            Open(EveryPage.LobbyAndCoins, screen, (page, root) =>
            {
                VisualElement row = root.Q("PayButtons");
                if (row == null || !UiLayout.IsVisible(root.Q("PayPage"))) return;      // (paid: the page is hidden)
                pages++;
                AssertShared(screen + " " + page, 12f, new List<Rect> { row.Q("PayBack").worldBound, row.Q("PayCancel").worldBound }, row.worldBound);
            });
            Assert.That(pages, Is.GreaterThan(0));
        }

        /// settings_panel.gd _sub_button: IN-MATCH's five tabs, 199 px each in Godot at 1280 x 720 (150 to 240 before).
        [Test]
        public void TheTabsOfTheSettingsAreEquallyWide([ValueSource(nameof(SCREENS))] string screen)
        {
            int pages = 0;
            Open(EveryPage.Settings, screen, (page, root) =>
            {
                var tabs = new List<Rect>();
                VisualElement row = null;
                root.Query<UiButton>().Where(b => b.name != null && b.name.StartsWith("Sub_", StringComparison.Ordinal)).ForEach(b =>
                {
                    tabs.Add(b.worldBound);
                    row = b.hierarchy.parent;
                });
                if (tabs.Count == 0) return;
                pages++;
                Assert.That(tabs, Has.Count.EqualTo(5), page);
                AssertShared(screen + " " + page, 0f, tabs, row.worldBound);
            });
            Assert.That(pages, Is.GreaterThanOrEqualTo(5));
        }

        /// settings_panel.gd _plate: a slider shares its row with the title and the help line under it, 476 px each in Godot at
        /// 1280 x 720 (300 and 652 before: the help line of Voice was twice as high as it has to be).
        [Test]
        public void ASliderSharesItsRowWithItsHelpLine([ValueSource(nameof(SCREENS))] string screen)
        {
            int pages = 0;
            Open(EveryPage.Settings, screen, (page, root) =>
            {
                VisualElement voice = root.Q("Stepper_vol_voice");
                if (voice == null) return;
                pages++;
                VisualElement row = voice.hierarchy.parent;
                AssertShared(screen + " " + page, 16f, new List<Rect> { row[0].worldBound, voice.worldBound }, row.worldBound);
            });
            Assert.That(pages, Is.GreaterThan(0));
        }

        /// lobby_social.gd open: the lobby's side panel: FRIENDS and RECENT share what the ">" beside them leaves.
        [Test]
        public void TheTabsOfTheSidePanelAreEquallyWide([ValueSource(nameof(SCREENS))] string screen)
        {
            int pages = 0;
            Open(EveryPage.Social, screen, (page, root) =>
            {
                if (!page.StartsWith("SIDE PANEL", StringComparison.Ordinal)) return;
                pages++;
                VisualElement friends = root.Q("SocialTab_friends"), recent = root.Q("SocialTab_recent");
                Rect free = friends.hierarchy.parent.worldBound;
                free.xMin = root.Q("SocialClose").worldBound.xMax;
                AssertShared(screen + " " + page, 0f, new List<Rect> { friends.worldBound, recent.worldBound }, free);
            });
            Assert.That(pages, Is.EqualTo(3));
        }

        /// The REPORT sheet (not in Godot): its reasons stand two in a row, one column under the other.
        [Test]
        public void TheReasonsOfAReportAreEquallyWide([ValueSource(nameof(SCREENS))] string screen)
        {
            int pages = 0;
            Open(EveryPage.MatchScreens, screen, (page, root) =>
            {
                if (!page.StartsWith("REPORT", StringComparison.Ordinal)) return;
                pages++;
                var rows = new List<VisualElement>();
                foreach (KeyValuePair<string, string> reason in ReportRules.REASONS)
                {
                    VisualElement row = root.Q("ReportReason_" + reason.Key).hierarchy.parent;
                    if (!rows.Contains(row)) rows.Add(row);
                }
                Assert.That(rows, Has.Count.EqualTo(3), page);
                foreach (VisualElement row in rows)
                    AssertShared(screen + " " + page + " " + ((UiButton)row[0]).text, 8f, new List<Rect> { row[0].worldBound, row[1].worldBound }, row.worldBound);
            });
            Assert.That(pages, Is.EqualTo(3));
        }

        /// Page 1, beside the hero: ELIMINATIONS, DAMAGE and HEADSHOTS fill the plate, 10 apart, the room left over shared out equally to
        /// the three words. Not as Godot (results_screen.gd _hero_plate: two numbers, equally wide): one of the words is twice another.
        [Test]
        public void TheThreeNumbersBesideTheHeroShareTheRoomTheirWordsLeave([ValueSource(nameof(SCREENS))] string screen)
        {
            int pages = 0;
            Open(EveryPage.MatchScreens, screen, (page, root) =>
            {
                if (!page.StartsWith("RESULTS 1", StringComparison.Ordinal)) return;
                pages++;
                page = screen + " " + page;
                float x = 0f, more = 0f;
                foreach (string number in new[] { "HeroKills", "HeroDamage", "HeroHeadshots" })
                {
                    VisualElement cell = root.Q(number).hierarchy.parent, row = cell.hierarchy.parent;
                    var word = (Label)cell[0];
                    float Wide(Label l) => l.MeasureTextSize(l.text, float.NaN, VisualElement.MeasureMode.Undefined, float.NaN,
                        VisualElement.MeasureMode.Undefined).x;
                    float rest = cell.worldBound.width - Mathf.Max(Wide(word), Wide(root.Q<Label>(number)));
                    if (x == 0f) (x, more) = (row.worldBound.x, rest);
                    Assert.That(cell.worldBound.x, Is.EqualTo(x).Within(1f), page + ": the place of " + word.text);
                    Assert.That(rest, Is.EqualTo(more).Within(1.5f), page + ": the room beside " + word.text);
                    Assert.That(rest, Is.GreaterThan(0f), page + ": " + word.text + " is whole");
                    x = cell.worldBound.xMax + 10f;
                    if (number == "HeroHeadshots")
                        Assert.That(cell.worldBound.xMax, Is.EqualTo(row.worldBound.xMax).Within(1f), page + ": up to the plate's end");
                }
            });
            Assert.That(pages, Is.EqualTo(2));
        }

        /// results_screen.gd _column_head and _stat_row, page 2 of a 1 vs 1: a player's six numbers stand each under its column's
        /// name: from 254 px on 141 each, 4 apart, in Godot on every one of these screens.
        [Test]
        public void TheNumbersOfAPlayerStandUnderTheirColumnsNames([ValueSource(nameof(SCREENS))] string screen)
        {
            int pages = 0;
            Open(EveryPage.MatchScreens, screen, (page, root) =>
            {
                VisualElement table = root.Q("Stats");
                if (table == null || !page.StartsWith("RESULTS 2", StringComparison.Ordinal)) return;
                pages++;
                Rect room = table.worldBound;
                room.xMin += ResultsRules.NAME_W + UiBox.DEFAULT_SEPARATION;
                Assert.That(room.width, Is.EqualTo(866f), page + ": right of the name");
                int lines = 0;
                foreach (VisualElement line in table.Children())
                {
                    if (line.childCount != 1 || line[0].childCount != 1 + ResultsRules.COLUMNS.Length) continue;
                    lines++;
                    var cells = new List<Rect>();
                    for (int i = 1; i < line[0].childCount; i++) cells.Add(line[0][i].worldBound);
                    AssertShared(screen + " " + page + " line " + lines, UiBox.DEFAULT_SEPARATION, cells, room);
                }
                Assert.That(lines, Is.EqualTo(4), page + ": the names and the numbers of both sides");
            });
            Assert.That(pages, Is.EqualTo(2));
        }

        /// results_screen.gd _build_team_tables and _team_cells, page 2 of a DUO and a SQUAD: the two teams 550 px each. Not as Godot
        /// in each line, the columns' names too (six numbers, the name 150): five numbers in larger letters, so the player's name has
        /// 184, and each column is as wide as its longest word in both tables, with what is left over shared alike. Also after a LEFT
        /// mark or the BEST chip, which take their room of the name (in Godot the mark stands before it and moves the line's numbers).
        [Test]
        public void TheNumbersOfATeamStandUnderTheirColumnsNames([ValueSource(nameof(SCREENS))] string screen)
        {
            int pages = 0;
            Open(EveryPage.MatchScreens, screen, (page, root) =>
            {
                VisualElement teams = root.Q("TeamTables");
                if (teams == null) return;
                pages++;
                page = screen + " " + page;
                AssertShared(page, 20f, new List<Rect> { teams[0].worldBound, teams[1].worldBound }, teams.worldBound);
                var words = new float[ResultsRules.TEAM_COLUMNS.Length];
                float all = 0f;
                for (int i = 0; i < words.Length; i++)
                {
                    teams.Query<Label>("Value_" + i).ForEach(l => words[i] = Mathf.Max(words[i], Mathf.Ceil(l.MeasureTextSize(l.text, float.NaN,
                        VisualElement.MeasureMode.Undefined, float.NaN, VisualElement.MeasureMode.Undefined).x) + ResultsScreen.TEAM_WORDS_APART));
                    all += words[i];
                }
                int lines = 0, left = 0, best = 0;
                for (int side = 0; side < 2; side++)
                    foreach (VisualElement line in teams[side].Children())
                    {
                        if (line.Q("Value_0") == null) continue;        // (the side's name)
                        lines++;
                        string what = page + " " + line.name + ": ";
                        Rect name = line.Q("Name").hierarchy.parent.worldBound;
                        bool mark = line.Q("LeftMark") != null, chip = line.Q("Best") != null;
                        if (mark) left++;
                        if (chip) best++;
                        if (!mark && !chip) Assert.That(name.x, Is.EqualTo(line.worldBound.x + 4f).Within(1f), what + "the place of the name");
                        float x = line.worldBound.x + 4f + 184f, over = line.worldBound.xMax - 4f - x - all;
                        Assert.That(name.xMax, Is.EqualTo(x).Within(1f), what + "the end of the name");
                        Assert.That(over, Is.GreaterThanOrEqualTo(0f), what + "there is room for every word");
                        for (int i = 0; i < ResultsRules.TEAM_COLUMNS.Length; i++)
                        {
                            Rect cell = line.Q("Value_" + i).worldBound;
                            float wide = words[i] + over / words.Length;
                            Assert.That(cell.width, Is.EqualTo(wide).Within(1f), what + "the width of " + ResultsRules.TEAM_COLUMNS[i]);
                            Assert.That(cell.x, Is.EqualTo(x).Within(1f), what + "the place of " + ResultsRules.TEAM_COLUMNS[i]);
                            x += wide;
                        }
                    }
                Assert.That(lines, Is.EqualTo(page.Contains("DUO") ? 6 : 10), page + ": two heads and every player");
                Assert.That(left, Is.EqualTo(1), page + ": one of them left");
                Assert.That(best, Is.EqualTo(2), page + ": the best of each side");
            });
            Assert.That(pages, Is.EqualTo(4));
        }
    }
}
