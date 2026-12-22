using System.Collections.Generic;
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
    /// "HOW TO PLAY counts the round's kit" and run_tests.gd's HOW TO PLAY under the settings' tabs.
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
        }

        [TearDown]
        public void DropTheServices()
        {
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
                Assert.That(group.Items[i].Text, Is.EqualTo((string)it[2]), at + " text");
            }
        }

        /// <summary>MODES and GROUPS: Godot's texts exactly ({rounds} kept), in Godot's order.</summary>
        [Test]
        public void TheTextsAreGodots()
        {
            AssertGroup(HowToPlay.MODES, G()["MODES"], "MODES");
            var groups = Golden.List(G()["GROUPS"]);
            Assert.That(HowToPlay.GROUPS.Count, Is.EqualTo(groups.Count), "GROUPS: how many");
            for (int i = 0; i < groups.Count; i++)
                AssertGroup(HowToPlay.GROUPS[i], groups[i], "GROUPS " + SmalluiGolden.N(i));
        }

        /// <summary>rounds_text of every title and text, as Godot filled them (Game.ROUNDS_TO_WIN).</summary>
        [Test]
        public void RoundsTextIsGodots()
        {
            var filled = Golden.Obj(G()["rounds_text"]);
            var asked = new HashSet<string>();
            void Add(HowToPlay.Group g)
            {
                foreach (var it in g.Items)
                {
                    asked.Add(it.Title);
                    asked.Add(it.Text);
                }
            }
            Add(HowToPlay.MODES);
            foreach (var g in HowToPlay.GROUPS)
                Add(g);
            Assert.That(asked, Is.EquivalentTo(filled.Keys), "every title and text");
            foreach (var pair in filled)
                Assert.That(HowToPlay.RoundsText(pair.Key), Is.EqualTo((string)pair.Value), pair.Key);
            Assert.That(HowToPlay.RoundsText("first to {rounds}, {rounds} rounds"), Is.EqualTo("first to 5, 5 rounds"), "each one");
        }

        /// <summary>page(): the scroll box, MODES across the top, MOVE &amp; LOOK beside ITEMS and THE MATCH, as Godot
        /// built it.</summary>
        [Test]
        public void ThePageIsGodots()
        {
            var page = HowToPlay.Page();
            ScreenTree.AssertNode(page, Golden.Obj(G()["tree"]), "how_to_play.gd page()");
            Assert.That(page.Q("HowToModes").childCount, Is.EqualTo(HowToPlay.MODES.Items.Count));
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
                Assert.That(half, Is.GreaterThan(480f), "in the settings' 1060 px sheet (Godot's halves are 489 px)");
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
            Assert.That(training.layout.height, Is.GreaterThan(5f * training.resolvedStyle.fontSize), "TRAINING GROUND's text on its 6 lines");
        }
    }
}
