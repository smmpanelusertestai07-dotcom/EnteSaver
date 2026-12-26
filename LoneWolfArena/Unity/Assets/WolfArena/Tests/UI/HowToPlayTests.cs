using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core.Rules.Combat;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// smallui STEP 1: scripts/how_to_play.gd (main b2353d6), all of it, against Goldens/UI/smallui_help.json
    /// (make_smallui.gd: Godot 4.7.2's MODES and GROUPS, rounds_text of each text, the page it built), weapons_unit.gd's
    /// "HOW TO PLAY counts the round's kit" and run_tests.gd's HOW TO PLAY under the settings' tabs. Not Godot's: LICENCES at
    /// the page's foot, over texts of the test's own (the game's: Tests/App/LicencesNoticeTests.cs).
    /// </summary>
    public sealed class HowToPlayTests
    {
        static readonly Vector2 VIEW = new Vector2(1280f, 720f);

        SmalluiServices services;

        static Dictionary<string, object> G() => SmalluiGolden.Part("how_to_play");

        [SetUp]
        public void RegisterTheServices()
        {
            services = new SmalluiServices();
            HowToPlay.Notices = null;           // (the app's stay in an Editor that was in play mode before)
        }

        [TearDown]
        public void DropTheServices()
        {
            HowToPlay.Notices = null;
            services.Dispose();
        }

        /// <summary>A golden [title, [[icon, title, text], ...]] is the group, item by item, in Godot's order.</summary>
        static void AssertGroup(HowToPlay.Group group, object golden, string what)
        {
            var g = Golden.List(golden);
            Assert.That(group.Title, Is.EqualTo((string)g[0]), what + " title");
            var items = Golden.List(g[1]);
            Assert.That(group.Items.Count, Is.EqualTo(items.Count), what + ": how many items");
            for (int i = 0; i < items.Count; i++)
            {
                var it = Golden.List(items[i]);
                string at = what + " item " + SmalluiGolden.N(i);
                Assert.That(group.Items[i].Icon, Is.EqualTo((string)it[0]), at + " icon");
                Assert.That(group.Items[i].Title, Is.EqualTo((string)it[1]), at + " title");
                AssertShort(group.Items[i].Text, (string)it[2], at + " text");
            }
        }

        /// <summary>A card's words are this game's own and short: at most 90 letters, and no number that Godot's card does not say too
        /// ({rounds} where he has it).</summary>
        static void AssertShort(string ours, string his, string at)
        {
            Assert.That(HowToPlay.RoundsText(ours).Length, Is.InRange(20, HowToPlay.CARD_LETTERS), at + ": " + ours);
            Assert.That(ours.Contains("{rounds}"), Is.EqualTo(his.Contains("{rounds}")), at);
            foreach (Match number in Regex.Matches(ours, "[0-9]+"))
                Assert.That(Regex.IsMatch(his, "(?<![0-9])" + number.Value + "(?![0-9])"), Is.True, at + ": " + number.Value);
        }

        /// <summary>MODES and GROUPS: Godot's pictures and titles exactly ({rounds} kept), in Godot's order, each with its short
        /// text.</summary>
        [Test]
        public void TheCardsAreGodotsInShort()
        {
            AssertGroup(HowToPlay.MODES, G()["MODES"], "MODES");
            var groups = Golden.List(G()["GROUPS"]);
            Assert.That(HowToPlay.GROUPS.Count, Is.EqualTo(groups.Count), "GROUPS: how many");
            for (int i = 0; i < groups.Count; i++)
                AssertGroup(HowToPlay.GROUPS[i], groups[i], "GROUPS " + SmalluiGolden.N(i));
        }

        /// <summary>rounds_text of every title and of each of Godot's texts, as Godot filled them (Game.ROUNDS_TO_WIN).</summary>
        [Test]
        public void RoundsTextIsGodots()
        {
            var filled = Golden.Obj(G()["rounds_text"]);
            var asked = new HashSet<string>();
            void Add(HowToPlay.Group g)
            {
                foreach (var it in g.Items)
                    asked.Add(it.Title);
            }
            Add(HowToPlay.MODES);
            foreach (var g in HowToPlay.GROUPS)
                Add(g);
            Assert.That(asked, Is.SubsetOf(filled.Keys), "every title");
            foreach (var pair in filled)
                Assert.That(HowToPlay.RoundsText(pair.Key), Is.EqualTo((string)pair.Value), pair.Key);
            Assert.That(HowToPlay.RoundsText("first to {rounds}, {rounds} rounds"), Is.EqualTo("first to 5, 5 rounds"), "each one");
            // a team's match is played to its own number, and each card that says one of the two says both
            Assert.That(HowToPlay.RoundsText("{rounds} or {team}"), Is.EqualTo(SmalluiGolden.N(GameState.ROUNDS_TO_WIN) + " or " + SmalluiGolden.N(TeamRules.TEAM_ROUNDS_TO_WIN)));
            foreach (var g in new List<HowToPlay.Group>(HowToPlay.GROUPS) { HowToPlay.MODES })
                foreach (var it in g.Items)
                    Assert.That(it.Text.Contains("{team}"), Is.EqualTo(it.Text.Contains("{rounds}")), it.Title);
        }

        /// <summary>page(): the scroll box, MODES across the top, MOVE &amp; LOOK beside ITEMS and THE MATCH, as Godot
        /// built it.</summary>
        [Test]
        public void ThePageIsGodots()
        {
            var page = HowToPlay.Page();
            var tree = Golden.Obj(G()["tree"]);
            var shorter = new Dictionary<string, string>();
            void Say(HowToPlay.Group ours, object his)
            {
                var items = Golden.List(Golden.List(his)[1]);
                for (int i = 0; i < items.Count; i++)
                    shorter[HowToPlay.RoundsText((string)Golden.List(items[i])[2])] = HowToPlay.RoundsText(ours.Items[i].Text);
            }
            Say(HowToPlay.MODES, G()["MODES"]);
            var groups = Golden.List(G()["GROUPS"]);
            for (int i = 0; i < groups.Count; i++)
                Say(HowToPlay.GROUPS[i], groups[i]);
            int said = 0;
            tree = Golden.Obj(Words(tree, shorter, ref said));
            Assert.That(said, Is.EqualTo(16), "each card's text stands once on Godot's page");
            ScreenTree.AssertNode(page, tree, "how_to_play.gd page()");
            Assert.That(page.Q("HowToModes").childCount, Is.EqualTo(HowToPlay.MODES.Items.Count));
        }

        /// <summary>Godot's page with this game's words: the golden `node` with each string of `words` as the other one (a copy:
        /// the golden is read once for all tests); `n` counts them.</summary>
        static object Words(object node, Dictionary<string, string> words, ref int n)
        {
            switch (node)
            {
                case string said when words.TryGetValue(said, out string ours):
                    n++;
                    return ours;
                case Dictionary<string, object> d:
                {
                    var copy = new Dictionary<string, object>();
                    foreach (var pair in d)
                        copy[pair.Key] = Words(pair.Value, words, ref n);
                    return copy;
                }
                case List<object> l:
                {
                    var copy = new List<object>();
                    foreach (object under in l)
                        copy.Add(Words(under, words, ref n));
                    return copy;
                }
                default:
                    return node;
            }
        }

        /// <summary>weapons_unit.gd: "HOW TO PLAY counts the round's med kits, shield walls and frags" (Fighter's
        /// START_MEDKITS 2, START_SHIELDS 2, START_GRENADES 1 at the pin: fighter.gd is not in this base) and "gives the
        /// frag's damage and the vest's quarter" (Grenade.MAX_DAMAGE 130).</summary>
        [Test]
        public void TheKitIsSaidAsItIs()
        {
            var items = new Dictionary<string, HowToPlay.Item>();
            foreach (var g in HowToPlay.GROUPS)
                foreach (var it in g.Items)
                    items[it.Icon] = it;
            Assert.That(items["v_medkit"].Title, Does.EndWith("x2"));
            Assert.That(items["v_wall"].Title, Does.EndWith("x2"));
            Assert.That(items["item_grenade"].Title, Does.EndWith("x1"));
            Assert.That(items["item_grenade"].Text.ToLowerInvariant(), Does.Contain("up to 130 damage"));
            Assert.That(items["item_grenade"].Text, Does.Contain("vest stops a quarter"));
            // the sidearm's rounds as the rules have them (weapons.gd "sidearm": mag 17, reserve 34; the text said 12)
            WeaponDef sidearm = Weapons.Def("sidearm");
            Assert.That(sidearm.Reserve, Is.EqualTo(2 * sidearm.Mag), "two spare magazines");
            Assert.That(items["weapon_sidearm"].Text, Does.Contain("WREN 9 sidearm (" + SmalluiGolden.N(sidearm.Mag) + " rounds, two spare magazines"));
        }

        /// <summary>run_tests.gd: "HOW TO PLAY under the tabs: a page with both modes on top; back closes it, not the
        /// settings."</summary>
        [Test]
        public void TheSettingsOpenItAndBackClosesItFirst()
        {
            var lobby = new VisualElement { name = "Lobby" };
            var p = new SettingsPanel();
            p.Ready(VIEW);
            lobby.Add(p);
            ((UiButton)p.Q("HowToPlay")).EmitPressed();
            Assert.That(p.Sheet, Is.Not.Null, "a page over the settings");
            var modes = p.Sheet.Q("HowToModes");
            Assert.That(modes, Is.Not.Null, "HOW TO PLAY opens from the settings with the modes on top");
            Assert.That(modes.childCount, Is.EqualTo(GameState.MODE_NAMES.Count));
            var scroll = p.Sheet.Q("HowToScroll");
            Assert.That(scroll, Is.InstanceOf<UiScroll>(), "the page fills the sheet's body");
            Assert.That(UiLayout.GetSizeFlagsVertical(scroll), Is.EqualTo(UiLayout.SIZE_EXPAND_FILL));
            p.GoBack();
            Assert.That(p.Sheet, Is.Null, "back closes HOW TO PLAY first");
            Assert.That(p.hierarchy.parent, Is.SameAs(lobby), "not the settings");
        }

        /// <summary>Both modes and both columns share the page's width in halves (BoxContainer's EXPAND children) and every
        /// text wraps on its own plate: no line runs out of the page.</summary>
        [Test]
        public void TheModesAndColumnsShareThePagesWidthAndTheTextsWrap()
        {
            using var window = new GodotWindow(services.Fonts);
            var p = new SettingsPanel();
            p.Ready(VIEW);
            window.Show(p);
            p.OpenHelp();
            window.LayOut();
            var body = p.Sheet.Q("HowToScroll").Q<UiBox>();
            var modes = p.Sheet.Q("HowToModes");
            VisualElement columns = body[body.childCount - 1];
            foreach (VisualElement row in new[] { modes, columns })
            {
                Assert.That(row.childCount, Is.EqualTo(2));
                float half = (body.layout.width - 24f) / 2f;
                Assert.That(half, Is.EqualTo(480f).Within(1f), "in the settings' 1060 px sheet, clear of its scroll bar (Godot's halves are 489 px)");
                for (int i = 0; i < 2; i++)
                {
                    Assert.That(row[i].layout.x, Is.EqualTo(i * (half + 24f)).Within(1f), row.name + " " + i);
                    Assert.That(row[i].layout.width, Is.EqualTo(half).Within(1f), row.name + " " + i);
                }
            }
            int texts = 0;
            body.Query<UiPanel>().ForEach(plate =>
            {
                if (!(plate.childCount == 1 && plate[0] is UiBox line && line.childCount == 2))
                    return;                     // (an icon's plate)
                var text = (Label)line[1][1];
                texts++;
                Assert.That(text.worldBound.xMax, Is.LessThanOrEqualTo(plate.worldBound.xMax - 9f), text.text);
                Assert.That(text.worldBound.width, Is.GreaterThanOrEqualTo(380f), text.text);
                Assert.That(plate.worldBound.xMax, Is.LessThanOrEqualTo(body.worldBound.xMax + 1f), text.text);
            });
            Assert.That(texts, Is.EqualTo(16), "2 modes, 7 lines of MOVE & LOOK, 3 of ITEMS, 4 of THE MATCH");
            var training = (Label)modes[0][0][1][1];
            Assert.That(training.layout.height, Is.InRange(1.5f * training.resolvedStyle.fontSize, 3.2f * training.resolvedStyle.fontSize), "two lines, not Godot's six");
        }

        /// <summary>The cards and SHOW stand clear of the scroll bar, at the page's top and at its end.</summary>
        [Test]
        public void NothingOfThePageTouchesItsBar()
        {
            HowToPlay.Notices = Texts;
            using var window = new GodotWindow(services.Fonts);
            var p = new SettingsPanel();
            p.Ready(VIEW);
            window.Show(p);
            p.OpenHelp();
            window.LayOut();
            var page = (UiScroll)p.Sheet.Q("HowToScroll");
            UiScrollBar bar = page.GetVScrollBar();
            Assert.That(bar.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex), "the help is longer than its page");
            Assert.That(page.Q("HowToLicencesShow"), Is.Not.Null);
            foreach (var part in new[] { page.Q("HowToModes")[1], page.Q("HowToLicencesShow"), page.Q("HowToLicences") })
                Assert.That(bar.worldBound.xMin - part.worldBound.xMax, Is.InRange(16f, 40f), part.name);
        }

        // ------------------------------------------------------------------ LICENCES

        static string Lines(string word, int n)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < n; i++)
                sb.Append(i > 0 ? "\n" : "").Append(i % 9 == 8 ? "" : "line " + SmalluiGolden.N(i) + " of the " + word + " licence's text");
            return sb.ToString();
        }

        static List<(string title, string text)> Texts() => new List<(string, string)>
        {
            ("", "THE GAME - made for this test.\n\nENGINE - none."),
            ("First License 1.0", Lines("first", 400)),
            ("Second License", Lines("second", 60)),
        };

        /// <summary>The text under a title's button, its labels joined again.</summary>
        static string Under(UiBox open, UiButton title)
        {
            VisualElement text = open[open.IndexOf(title) + 1];
            Assert.That(text.name, Is.EqualTo("HowToLicenceText"));
            var said = new List<string>();
            foreach (VisualElement l in text.Children())
            {
                said.Add(((Label)l).text);
                Assert.That(((Label)l).text.Length, Is.LessThanOrEqualTo(4000), "one label's letters");
                Assert.That(((Label)l).enableRichText, Is.False, "a < in a licence is a <");
            }
            return string.Join("\n", said);
        }

        /// <summary>LICENCES stands under the help, closed: its texts are asked for only when it is opened.</summary>
        [Test]
        public void TheLicencesStandUnderTheHelpClosed()
        {
            int asked = 0;
            HowToPlay.Notices = () =>
            {
                asked++;
                return Texts();
            };
            var page = HowToPlay.Page();
            var body = page.Q<UiBox>();
            var part = page.Q("HowToLicences");
            Assert.That(part, Is.Not.Null.And.SameAs(body[body.childCount - 1]), "at the foot of the page");
            Assert.That(((UiButton)part.Q("HowToLicencesShow")).text, Is.EqualTo("SHOW"));
            Assert.That(part.Q("HowToLicencesOpen"), Is.Null, "closed");
            Assert.That(asked, Is.EqualTo(0), "no text is loaded with the page");
        }

        /// <summary>SHOW: what the game is made of and a button for each text; a tap on one opens its text under it, whole; a tap
        /// on another closes the first, a second tap on it closes it; HIDE closes them all.</summary>
        [Test]
        public void OneLicenceIsOpenAtATime()
        {
            HowToPlay.Notices = Texts;
            var part = HowToPlay.Page().Q("HowToLicences");
            var show = (UiButton)part.Q("HowToLicencesShow");
            show.EmitPressed();
            Assert.That(show.text, Is.EqualTo("HIDE"));
            var open = (UiBox)part.Q("HowToLicencesOpen");
            Assert.That(open.childCount, Is.EqualTo(3));
            Assert.That(((Label)open[0]).text, Is.EqualTo(Texts()[0].text), "read at once");
            var first = (UiButton)open.Q("HowToLicence0");
            var second = (UiButton)open.Q("HowToLicence1");
            Assert.That(first.text, Is.EqualTo("FIRST LICENSE 1.0"));
            Assert.That(second.text, Is.EqualTo("SECOND LICENSE"));

            first.EmitPressed();
            Assert.That(Under(open, first), Is.EqualTo(Texts()[1].text));
            Assert.That(open[open.IndexOf(first) + 1].childCount, Is.GreaterThan(2), "a long text in more than one label");
            second.EmitPressed();
            Assert.That(Under(open, second), Is.EqualTo(Texts()[2].text));
            Assert.That(open.childCount, Is.EqualTo(4), "the first one's text went");
            second.EmitPressed();
            Assert.That(open.childCount, Is.EqualTo(3), "a second tap closes it");

            show.EmitPressed();
            Assert.That(part.Q("HowToLicencesOpen"), Is.Null);
            Assert.That(show.text, Is.EqualTo("SHOW"));
            show.EmitPressed();
            Assert.That(part.Q("HowToLicencesOpen").childCount, Is.EqualTo(3), "and it opens again");
        }

        /// <summary>In the settings' page: what is opened comes to the top (at the page's foot it would open out of sight), its
        /// lines stay inside the page, and a finger that starts on a button still scrolls.</summary>
        [Test]
        public void AnOpenedLicenceComesToTheTop()
        {
            HowToPlay.Notices = Texts;
            using var window = new GodotWindow(services.Fonts);
            var p = new SettingsPanel();
            p.Ready(VIEW);
            window.Show(p);
            p.OpenHelp();
            EveryPage.Settle(window.Root);
            var scroll = (UiScroll)p.Sheet.Q("HowToScroll");
            Assert.That(scroll.ScrollVertical, Is.EqualTo(0f));
            ((UiButton)p.Sheet.Q("HowToLicencesShow")).EmitPressed();
            EveryPage.Settle(window.Root);
            var second = (UiButton)p.Sheet.Q("HowToLicence1");
            Assert.That(second.worldBound.yMax, Is.LessThanOrEqualTo(scroll.worldBound.yMax + 1f), "SHOW brings all its buttons into sight");
            second.EmitPressed();
            EveryPage.Settle(window.Root);
            Assert.That(second.worldBound.y, Is.EqualTo(scroll.worldBound.y).Within(1.5f));
            var first = (UiButton)p.Sheet.Q("HowToLicence0");
            first.EmitPressed();
            EveryPage.Settle(window.Root);
            Assert.That(first.worldBound.y, Is.EqualTo(scroll.worldBound.y).Within(1.5f), "from the text under it to the one above");
            VisualElement text = p.Sheet.Q("HowToLicenceText");
            float at = text.worldBound.y;
            foreach (VisualElement l in text.Children())
            {
                Assert.That(l.worldBound.y, Is.EqualTo(at).Within(1.5f), "one label right under the other");
                Assert.That(l.worldBound.xMax, Is.LessThanOrEqualTo(scroll.worldBound.xMax));
                at = l.worldBound.yMax;
            }
            foreach (string name in new[] { "HowToLicencesShow", "HowToLicence0", "HowToLicence1" })
                Assert.That(UiLayout.GetMouseFilter(p.Sheet.Q(name)), Is.EqualTo(UiLayout.MOUSE_FILTER_PASS), name);
        }
    }
}
