// tests only: Assets/WolfArena/Tests/UI/MatchCardTests.cs (EditMode, WolfArena.UI.Tests).
// The match's own card on the loading screen (loading.gd _build_match) in a live panel, beside where Godot 4.7 puts it:
// MatchCard, MatchChips, each chip and MatchDesc of main's loading.gd, read with get_global_rect in a headless run at
// 1280 x 720 and 1600 x 720 (the same on both: it stands on the left).
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    public sealed class MatchCardTests
    {
        const string LONG = "WWWWWWWWWWWWWW";     // the longest name a player can have, in the widest letter (NAME_MAX)

        // Godot's card for each match: its height, each chip's words, x, width and row, the lines of the sentence under them
        static readonly (string match, float height, (string words, float x, float width, int row)[] chips, int lines)[] GODOT =
        {
            ("training", 100f, new[] { ("FIRST TO 5", 60f, 75f, 0), ("1 VS BOT", 139f, 64f, 0), ("BOT: NORMAL", 207f, 92f, 0) }, 1),
            ("dummy", 100f, new[] { ("TARGET DUMMY", 60f, 105f, 0), ("ENDLESS HP", 169f, 86f, 0), ("NO ZONE", 259f, 65f, 0) }, 1),
            ("squad training", 154f, new[] { ("FIRST TO 4", 60f, 76f, 0), ("4 VS 4", 140f, 53f, 0), ("VS BOTS", 197f, 64f, 0), ("BOT: NORMAL", 60f, 92f, 1) }, 2),
            ("squad, nobody found", 133f, new[] { ("FIRST TO 4", 60f, 76f, 0), ("4 VS 4", 140f, 53f, 0), ("VS BOTS", 197f, 64f, 0), ("BOT: NORMAL", 60f, 92f, 1) }, 1),
            ("duo with a friend", 154f, new[] { ("FIRST TO 4", 60f, 76f, 0), ("2 VS 2", 140f, 51f, 0), ("WITH " + LONG + " VS BOTS", 60f, 257f, 1) }, 2),
            ("duo against one", 154f, new[] { ("FIRST TO 4", 60f, 76f, 0), ("2 VS 2", 140f, 51f, 0), ("VS " + LONG, 60f, 193f, 1) }, 2),
        };
        const float CARD_X = 48f, CARD_W = 304f, INSIDE_X = 60f, INSIDE_W = 280f, ROW = 32f;     // (a chip's 28 px and the 4 under it)

        UiFonts fonts;
        GameState game;

        [SetUp]
        public void SetUp()
        {
            Services.Reset();
            fonts = new UiFonts();
            var clock = new FakeClock();
            var log = new FakeLog();
            Services.Register<IUiFonts>(fonts);
            Services.Register<IClock>(clock);
            Services.Register<ILog>(log);
            game = new GameState(new FakeFiles(), clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            game.AfterDeleteMyData();
            Services.Register(game);
            Loading.Session = null;
            Loading.DelayForTest = 0.0;
            Loading.TopicForTest = "rounds";
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
        }

        [TearDown]
        public void TearDown()
        {
            Loading.TopicForTest = "";
            Loading.Session = null;
            Services.Reset();
            fonts.Dispose();
        }

        // ------------------------------------------------------------------------------------- its place

        void Load(string match)
        {
            game.Practice = match == "dummy";
            GDict Team(long team, string name) => new GDict { ["slot"] = team * 2 + 1, ["team"] = team, ["bot"] = false, ["name"] = name };
            GDict Online(GDict other) => new GDict
            {
                ["size"] = 2L, ["online"] = true, ["mode_id"] = "duo", ["my_slot"] = 0L,
                ["roster"] = new List<object> { new GDict { ["slot"] = 0L, ["team"] = 0L, ["bot"] = false, ["name"] = "ME" }, other },
            };
            game.TeamMatch = match == "squad training" ? LobbyRules.OfflineMatch(4, "training", 1, "ME", "")
                : match == "squad, nobody found" ? LobbyRules.OfflineMatch(4, "squad", 1, "ME", "")
                : match == "duo with a friend" ? Online(Team(0, LONG)) : match == "duo against one" ? Online(Team(1, LONG)) : new GDict();
        }

        static Loading Show(GodotWindow window, int w)
        {
            var over = new VisualElement();
            window.Show(over);
            Loading card = Loading.StartMatch(over, new Vector2(w, 720f));
            window.LayOut();
            return card;
        }

        [TestCase(1280)]
        [TestCase(1600)]
        public void TheCardAndItsChipsStandWhereGodotPutsThem(int w)
        {
            var wrong = new StringBuilder();
            foreach (var g in GODOT)
            {
                Load(g.match);
                using var window = new GodotWindow(fonts, w, 720);
                Loading l = Show(window, w);
                void Near(string what, float got, float godots, float within = 1.5f)
                {
                    if (Mathf.Abs(got - godots) > within)
                        wrong.AppendLine(g.match + ": " + what + " " + got + ", Godot's " + godots);
                }
                Rect card = l.Q("MatchCard").worldBound, desc = l.Q("MatchDesc").worldBound, box = l.Q("MatchChips").worldBound;
                Near("the card's x", card.x, CARD_X);
                Near("the card's width", card.width, CARD_W);
                Near("the card's height", card.height, g.height, 6f);         // (the two engines' line heights: 1 to 3 px a line)
                var chips = new List<VisualElement>(l.Q("MatchChips").Children());
                Assert.That(chips.Count, Is.EqualTo(g.chips.Length), g.match);
                for (int i = 0; i < chips.Count; i++)
                {
                    Rect r = chips[i].worldBound;
                    Assert.That(chips[i].Q<Label>().text, Is.EqualTo(g.chips[i].words), g.match);
                    Near(g.chips[i].words + "'s x", r.x, g.chips[i].x);
                    Near(g.chips[i].words + "'s width", r.width, g.chips[i].width);
                    Near(g.chips[i].words + "'s y under the first row", r.y - box.y, g.chips[i].row * ROW);
                }
                Near("the sentence's x", desc.x, INSIDE_X);
                Near("the sentence's width", desc.width, INSIDE_W);
                Near("the sentence's y under the first row", desc.y - box.y, (g.chips[g.chips.Length - 1].row + 1) * ROW);
                Near("the sentence's height", desc.height, g.lines == 1 ? 19f : 41f, 6f);
                float diagram = l.Q("TeachCard").worldBound.x;
                if (card.xMax > diagram)
                    wrong.AppendLine(g.match + ": the card lies " + (card.xMax - diagram) + " px over the diagram");
            }
            Assert.That(wrong.ToString(), Is.EqualTo(""));
        }
    }
}
