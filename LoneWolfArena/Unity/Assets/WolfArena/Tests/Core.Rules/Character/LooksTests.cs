// People lane: the one table of the looks (Core.Rules/Character/Looks.cs): what every line of it must hold, that the Godot
// game's nine are in it word for word (Goldens/Save/wardrobe_save.json has their ids and order, Goldens/Team/team.json the
// bots of a linked match), and that the engine-free lists read it. The screens' and the model's: Tests/UI/LooksEverywhereTests.cs.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Core.Rules.Combat;

namespace WolfArena.Core.Rules.Tests
{
    [Category("Golden")]
    public class LooksTests
    {
        [Test]
        public void EveryLookHasAnIdANameALineAColourAWordAndASex()
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (LookInfo l in Looks.All)
            {
                Assert.That(ids.Add(l.Id), Is.True, l.Id + " is there once");
                Assert.That(l.Id.Length, Is.InRange(1, 24), l.Id + ": the match server keeps 24 characters of it");
                foreach (char c in l.Id)
                    Assert.That((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_', Is.True, l.Id + ": small letters, digits and _");
                Assert.That(names.Add(l.Name), Is.True, l.Name + " is one look's name");
                Assert.That(l.Name, Is.EqualTo(GStr.ToUpper(l.Name)).And.Not.Empty, l.Id);
                Assert.That(l.Line, Does.EndWith(".").And.Not.Contain("\n"), l.Id);
                Assert.That(l.Line.Length, Is.LessThanOrEqualTo(48), l.Id + ": one line of the wardrobe");
                Assert.That(Looks.RARITIES, Does.Contain(l.Rarity), l.Id);
                Assert.That(l.Sex == Looks.WOMAN || l.Sex == Looks.MAN, Is.True, l.Id);
                foreach (float part in new[] { l.Color.r, l.Color.g, l.Color.b })
                    Assert.That(part, Is.InRange(0f, 1f), l.Id);
                Assert.That(l.Color.a, Is.EqualTo(1f), l.Id);
                Assert.That(l.Body != null && (l.Body.Length > 0 || !l.OpenSheets), Is.True, l.Id + ": open sheets are a body's");
                Assert.That(Looks.Find(l.Id), Is.SameAs(l));
                Assert.That(Looks.Of(l.Id), Is.SameAs(l));
            }
            Assert.That(Looks.Ids, Is.EqualTo(new List<LookInfo>(Looks.All).ConvertAll(l => l.Id)));
        }

        [Test]
        public void TheGodotGamesNineAreTheFirstInItsOrderWithItsWords()
        {
            var golden = (GoldenObject)GoldenJson.Load("Save", "wardrobe_save.json");
            var theirs = (List<object>)golden["CharacterModel.BUNDLE_INFO.id"];
            Assert.That(new List<string>(Looks.Ids).GetRange(0, theirs.Count), Is.EqualTo(theirs), "character_model.gd BUNDLE_INFO");
            var lines = new List<string>();
            foreach (LookInfo l in Looks.All)
                if (lines.Count < theirs.Count)
                    lines.Add(string.Join(" | ", l.Id, l.Name, l.Rarity, l.Line, l.Body));
            Assert.That(lines, Is.EqualTo(new[]
            {
                "default | ROOKIE | common | The classic starter look. | ",
                "desert | DESERT FOX | rare | Sun-baked tactical gear. | ",
                "neon | NEON STRIKER | epic | Street style with a cyan edge. | ",
                "shadow | SHADOW OPS | epic | Silent black-ops kit. | ",
                "royal | ROYAL GOLD | legendary | White and gold. Pure flex. | ",
                "wolf | NIGHT ALPHA | legendary | Black and neon blue. A spirit wolf at your back. | hero_75",
                "blaze | BLAZE RUNNER | epic | White hood, orange fire. Always first in. | orange",
                "phantom | VOID PHANTOM | legendary | Silver hair, a dark visor, a violet glow. | purple",
                "strike | GOLD STRIKE | epic | Black cap, gold lightning. Fast and loud. | yellow",
            }));
            var colours = new Dictionary<string, GColor>(StringComparer.Ordinal)
            {
                { "default", new GColor(0.80f, 0.82f, 0.86f) }, { "desert", new GColor(0.88f, 0.67f, 0.38f) },
                { "neon", new GColor(0.22f, 0.86f, 0.96f) }, { "shadow", new GColor(0.92f, 0.33f, 0.30f) },
                { "royal", new GColor(1f, 0.74f, 0.18f) }, { "wolf", new GColor(0.20f, 0.56f, 1f) },
                { "blaze", new GColor(1f, 0.52f, 0.12f) }, { "phantom", new GColor(0.70f, 0.36f, 1f) },
                { "strike", new GColor(1f, 0.85f, 0.12f) },
            };
            foreach (KeyValuePair<string, GColor> c in colours)
                Assert.That(Looks.Of(c.Key).Color, Is.EqualTo(c.Value), "lobby_wardrobe.gd OUTFIT_COLORS: " + c.Key);
            foreach (string id in colours.Keys)
                Assert.That(Looks.Of(id).Sex, Is.EqualTo(Looks.MAN), id);
        }

        [Test]
        public void TheEngineFreeListsAreThisTable()
        {
            Assert.That(CharacterBundles.Ids, Is.EqualTo(Looks.Ids), "the drawn model's");
            Assert.That(SaveTables.BUNDLE_INFO_IDS, Is.EqualTo(Looks.Ids), "the save's");
            foreach (LookInfo l in Looks.All)
            {
                Assert.That(CharacterBundles.Id(l.Id), Is.EqualTo(l.Id));
                Assert.That(CharacterBundles.Body(l.Id), Is.EqualTo(l.Body));
                Assert.That(SaveTables.BundleInfoId(l.Id), Is.EqualTo(l.Id));
            }
        }

        [Test]
        public void TheBotsPlacesAreARowFromOneAndNightAlphaIsNoBots()
        {
            var places = new List<int>();
            foreach (LookInfo l in Looks.All)
                if (l.BotPlace != 0)
                    places.Add(l.BotPlace);
            places.Sort();
            for (int i = 0; i < places.Count; i++)
                Assert.That(places[i], Is.EqualTo(i + 1), "every place once, none left out");
            Assert.That(Looks.Of(CharacterBundles.LEGENDARY_ID).BotPlace, Is.Zero, "the look with the aura is the players' own");
            string[] all = Looks.ForBots(true), pieces = Looks.ForBots(false);
            Assert.That(new List<string>(all).GetRange(0, 8), Is.EqualTo(new[] { "desert", "neon", "shadow", "royal", "default", "blaze", "phantom", "strike" }),
                "character_model.gd BOT_BUNDLES");
            Assert.That(pieces, Is.EqualTo(new[] { "desert", "neon", "shadow", "royal", "default" }));
            Assert.That(new List<string>(all).GetRange(0, pieces.Length), Is.EqualTo(pieces), "those without a body of their own come first");
            Assert.That(CharacterBundles.BotBundles, Is.EqualTo(all));
            var team = (GoldenObject)((GoldenObject)GoldenJson.Load("Team", "team.json"))["constants"];
            Assert.That(TeamRules.BOT_OUTFITS, Is.EqualTo((List<object>)team["BOT_OUTFITS"]), "two linked phones pick from the same list: it stays Godot's");
        }

        [Test]
        public void TheTableCannotBeChanged()
        {
            Assert.Throws<NotSupportedException>(() => ((IList<LookInfo>)Looks.All)[0] = null);
            Assert.Throws<NotSupportedException>(() => ((IList<string>)Looks.Ids)[0] = "x");
            string[] mine = Looks.ForBots(true);
            mine[0] = "x";
            Assert.That(Looks.ForBots(true)[0], Is.EqualTo("desert"), "a list of the caller's own");
        }
    }
}
