// lane growth: Assets/WolfArena/Tests/UI/WordSizeTests.cs, assembly WolfArena.UI.Tests: a word that is there to be read is at least 17 units
// high on every page of the menus (Tools/ported_from/growth.txt). The pages that still hold smaller ones are named here with how many they
// hold: a number may only get smaller, and a new page starts without any.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;

namespace WolfArena.UI.Tests
{
    public class WordSizeTests
    {
        const int FLOOR = 17;

        /// The pages with words under it, and how many: take one down when a page is repaired.
        static readonly Dictionary<string, int> Smaller = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["CoinsAccount.cs"] = 4, ["CoinsBuy.cs"] = 1, ["CoinsDraw.cs"] = 1, ["CoinsPage.cs"] = 9, ["CoinsPopups.cs"] = 2,
            ["CoinsTx.cs"] = 3, ["CoinsWithdraw.cs"] = 2, ["CupsDraw.cs"] = 15, ["CupsPage.cs"] = 1, ["GunBars.cs"] = 1,
            ["GunsPage.cs"] = 1, ["HowToPlay.cs"] = 3, ["HudEditor.cs"] = 1, ["Loading.cs"] = 3, ["Lobby.Chat.cs"] = 1, ["Lobby.cs"] = 1,
            ["LobbyDialogs.cs"] = 3, ["LobbyLan.cs"] = 1, ["LobbyPlate.cs"] = 1, ["LobbyWallets.cs"] = 1, ["Login.Profile.cs"] = 2,
            ["Login.cs"] = 1, ["ModeHelp.cs"] = 15, ["ModePage.cs"] = 1, ["PrizeBanner.cs"] = 1, ["RoomsScreen.PaidCards.cs"] = 7,
            ["SearchTab.cs"] = 2, ["SettingsAccount.cs"] = 1, ["SocialChat.cs"] = 1, ["Wardrobe.cs"] = 1, ["WardrobeEmotes.cs"] = 1,
            ["WarmUpOffer.cs"] = 1,
        };

        static readonly Regex Call = new Regex(
            @"\b(?:UiKit|SocialKit)\.(?:Button|Label|Wrapped|Section|LinkButton)\(|(?<![\w.])(?:Wrapped|Quiet|Text|Word|Line|CentredLabel)\("
            + @"|\bHudDraw\.Text\(|\.DrawString\(|\.(?:SideTab|TopTab)\(|FontSizeOverride\(");
        static readonly Regex Set = new Regex(@"\b(?:int size|int fontSize|fontSize) = (\d+)\b");
        static readonly Regex Number = new Regex(@"(?<![\w.])\d+(?![\w.])");

        [Test]
        public void NoPageHasMoreSmallWordsThanItsNumber()
        {
            string dir = Path.Combine(Application.dataPath, "WolfArena", "Scripts", "UI", "Screens");
            string[] files = Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories);
            Assert.That(files.Length, Is.GreaterThan(100));
            var wrong = new List<string>();
            foreach (string file in files.OrderBy(f => f, StringComparer.Ordinal))
            {
                string name = Path.GetFileName(file);
                List<string> found = Small(File.ReadAllText(file));
                Smaller.TryGetValue(name, out int most);
                if (found.Count > most)
                    wrong.Add(name + ": " + found.Count.ToString(CultureInfo.InvariantCulture) + " (at most " + most.ToString(CultureInfo.InvariantCulture)
                        + "): " + string.Join(" | ", found));
            }
            Assert.That(wrong, Is.Empty, "words under 17 units: make them larger");
            Assert.That(Smaller.Keys.Where(k => !files.Any(f => Path.GetFileName(f) == k)), Is.Empty, "a page of the list that is gone");
        }

        [Test]
        public void TheSearchSeesEveryWayASizeIsWritten()
        {
            Assert.That(Small("UiKit.Label(\"A, 12\", 16, UiKit.TEXT);").Count, Is.EqualTo(1));
            Assert.That(Small("UiKit.Label(F(a, 12), 17, UiKit.TEXT);").Count, Is.Zero, "the size is the second argument, whatever stands in the first");
            Assert.That(Small("UiKit.Button(\"OK\", 20, \"dark\", new Vector2(14f, 12));").Count, Is.Zero, "a place is no size");
            Assert.That(Small("HudDraw.Text(ci, t, new Vector2(3, 4), full ? 17 : 13, c, 1, 0);").Count, Is.EqualTo(1), "either of two");
            Assert.That(Small("SocialKit.Wrapped(t, 15, c, \"semi\"); b.AddThemeFontSizeOverride(16); l.style.fontSize = 12;").Count, Is.EqualTo(3));
            Assert.That(Small("v.AddChild(Text(line, 16, c)); Word(\"A\", 12, c); UiKit.Section(H, 16);").Count, Is.EqualTo(3), "a page's own helpers");
            Assert.That(Small("ci.DrawString(\"bold\", c, t, HAlign.Center, 22f, 14, w); UiKit.SideTab(t, true, 16, s);").Count, Is.EqualTo(2));
            Assert.That(Small("// UiKit.Label(t, 12, c)\nstatic Label Dim(string t, int size = 15)").Count, Is.EqualTo(1), "a comment is no word");
        }

        /// The long words of the pages in the letters and the places they have there.
        [Test]
        public void TheLongestWordsFitTheirPlaces()
        {
            var fonts = new UiFonts();
            Services.Reset();
            Services.Register<IUiFonts>(fonts);
            try
            {
                float Wide(string kind, string text, int size) => UiKit.StringWidth(kind, text, size);
                Assert.That(Wide("bold", "COPY", 17), Is.LessThanOrEqualTo(UiKit.TOUCH_MIN + 16f - 24f), "COPY beside the team's code");
                Assert.That(Wide("bold", "LV 100", 19), Is.LessThanOrEqualTo(52f), "the lobby's player card, before the XP line");
                float tab = 1280f * SocialDialogs.PAGE_TAB_W - 14f - 32f;                      // a side tab's room for its word (UiKit.StyleSideTab)
                foreach (string word in new[] { "TEAM", "SIZES", "SQUAD", "ROOM", "GAME", "FRIENDS", "PLAYERS", "REQUESTS (99)" })
                    Assert.That(Wide(UiKit.TAB_FONT, word, 19), Is.LessThanOrEqualTo(tab), word);
                foreach (string[] t in SocialTexts.PROFILE_TABS)
                    Assert.That(Wide(UiKit.TAB_FONT, t[1], 22), Is.LessThanOrEqualTo(SocialTexts.TAB_W - 32f), t[1]);
                foreach (var m in SettingsPanel.MENU)
                    Assert.That(Wide(UiKit.TAB_FONT, m.caption, 22), Is.LessThanOrEqualTo(SettingsPanel.MENU_W - 16f - 32f), m.caption);
                foreach (var c in GunWords.CLASSES)
                    Assert.That(Wide(UiKit.TAB_FONT, c.word, 20), Is.LessThanOrEqualTo(GunsLayout.TAB_W - 32f), c.word);
                foreach (string title in new[] { "CUSTOM ROOM", "SETTINGS", "PROFILE", "FRIENDS" })
                    Assert.That(Wide(UiKit.TAB_FONT, title, UiKit.PAGE_TITLE), Is.LessThanOrEqualTo(280f), title);
            }
            finally
            {
                Services.Reset();
                fonts.Dispose();
            }
        }

        /// The sizes under the floor written in a C# file (its comments and the texts in quotes left out).
        static List<string> Small(string code)
        {
            code = Bare(code);
            var found = new List<string>();
            foreach (Match m in Call.Matches(code))
            {
                int which = Place(m.Value);
                List<string> args = Args(code, m.Index + m.Length);
                if (args.Count > which && Number.Matches(args[which]).Cast<Match>().Any(n => Int(n.Value) < FLOOR))
                    found.Add(m.Value + string.Join(",", args.Take(which + 1)));
            }
            foreach (Match m in Set.Matches(code))
                if (Int(m.Groups[1].Value) < FLOOR)
                    found.Add(m.Value);
            return found;
        }

        // where the size stands among the arguments
        static int Place(string call) =>
            call.StartsWith("HudDraw", StringComparison.Ordinal) ? 3 : call.StartsWith("FontSize", StringComparison.Ordinal) ? 0
            : call.StartsWith(".Draw", StringComparison.Ordinal) ? 5 : call.StartsWith(".", StringComparison.Ordinal) ? 2 : 1;

        static int Int(string s) => int.Parse(s, CultureInfo.InvariantCulture);

        static string Bare(string code)
        {
            var kept = new StringBuilder();
            for (int i = 0; i < code.Length; i++)
            {
                char c = code[i];
                if (c == '/' && i + 1 < code.Length && code[i + 1] == '/')
                {
                    while (i < code.Length && code[i] != '\n')
                        i++;
                    kept.Append('\n');
                    continue;
                }
                kept.Append(c);
                if (c != '"')
                    continue;
                for (i++; i < code.Length && code[i] != '"' && code[i] != '\n'; i++)
                    if (code[i] == '\\')
                        i++;
                kept.Append('"');
            }
            return kept.ToString();
        }

        /// The arguments of a call from behind its bracket on.
        static List<string> Args(string code, int at)
        {
            var args = new List<string>();
            int depth = 0, start = at;
            for (int i = at; i < code.Length; i++)
            {
                char c = code[i];
                if (c == '(' || c == '[' || c == '{')
                    depth++;
                else if (c == ')' || c == ']' || c == '}')
                {
                    if (depth-- > 0)
                        continue;
                    args.Add(code.Substring(start, i - start));
                    break;
                }
                else if (c == ',' && depth == 0)
                {
                    args.Add(code.Substring(start, i - start));
                    start = i + 1;
                }
            }
            return args;
        }
    }
}
