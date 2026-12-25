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
                Assert.That(l.Id.Length, Is.InRange(1, Looks.ID_MAX), l.Id + ": the match server passes on so many characters");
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
        public void ANewPlayerBeginsAsAWomanOrAManOfOurOwnHalfAndHalf()
        {
            var times = new Dictionary<string, int>(StringComparer.Ordinal);
            for (uint coin = 0; coin < 2; coin++)
                for (uint pick = 0; pick < 12; pick++)
                {
                    LookInfo l = Looks.Find(Looks.First(coin, pick));
                    Assert.That(l, Is.Not.Null);
                    Assert.That(l.Sex, Is.EqualTo(coin == 0 ? Looks.WOMAN : Looks.MAN), l.Id);
                    Assert.That(l.Id, Does.StartWith(l.Sex + "_"), "one of our own people");
                    times[l.Id] = times.TryGetValue(l.Id, out int n) ? n + 1 : 1;
                }
            Assert.That(times.Keys, Is.EquivalentTo(new[] { "w_jugnu", "w_koel", "m_garaj", "m_cheel" }));
            Assert.That(times.Values, Is.All.EqualTo(6), "each as likely as the next");
            Assert.That(Looks.Ids, Does.Contain(Looks.First(uint.MaxValue, uint.MaxValue)), "any number of the game's chance");
        }

        [Test]
        public void OurOwnPeopleAndTheLooksOfPiecesStandWithTheirShouldersInOnThePages()
        {
            // (the four bodies of the Godot game were made for the skeleton's shoulders; what the model does with the number:
            // Tests/Game/Fighters/PagePoseTests.cs)
            foreach (LookInfo l in Looks.All)
            {
                bool slim = l.Id.StartsWith("w_", StringComparison.Ordinal) || l.Id.StartsWith("m_", StringComparison.Ordinal) || l.Body.Length == 0;
                Assert.That(l.ShouldersIn, slim ? Is.InRange(0.025f, 0.04f) : (NUnit.Framework.Constraints.IResolveConstraint)Is.EqualTo(0f),
                    l.Id + ": metres a shoulder; more than 4 cm and the cloth over the collar bone folds");
            }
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

        // ---------------------------------------------------------------- ids this game does not have

        /// Ids of looks a newer game may have: ours begin so.
        internal static readonly string[] NEWER = { "w_later", "m_later", "w_2", "m_night_shift_2", "w_" + new string('a', 22), "m_a" };

        /// Ids that name no look, whoever sends them.
        internal static readonly string[] NONE =
        {
            null, "", " ", "xyz", "Default", "BLAZE", "blaze ", "outfit_2", "w_", "m_", "w", "x_later", "W_LATER", "w_Later", "w-later", " w_later", "w_later ",
            "w_later\n", "w_la ter", "w_<b>", "w_a|b", "w_\u00e9", "w_\u0660", "w_\0", "../w_later", "w_../later", "ww_later", "w__\u200b",
            "w_" + new string('\ud800', 1), "w_" + new string('a', 23), "m_" + new string('a', 200), new string('a', 200), new string('\u20ac', 200),
        };

        [Test]
        public void ALookOnlyANewerGameHasKeepsItsIdAndIsShownAsOurFirstWomanOrMan()
        {
            LookInfo woman = null, man = null;
            foreach (LookInfo l in Looks.All)
            {
                if (woman == null && l.Id.StartsWith("w_", StringComparison.Ordinal))
                    woman = l;
                if (man == null && l.Id.StartsWith("m_", StringComparison.Ordinal))
                    man = l;
            }
            foreach (string id in NEWER)
            {
                Assert.That(Looks.Newer(id), Is.True, id);
                Assert.That(Looks.Find(id), Is.Null, id + " is none of this game's");
                Assert.That(Looks.Keep(id), Is.EqualTo(id), "saved and passed on as it is");
                Assert.That(SaveTables.BundleInfoId(id), Is.EqualTo(id));
                LookInfo shown = (id[0] == 'w' ? woman : man) ?? Looks.All[0];
                Assert.That(Looks.Of(id), Is.SameAs(shown), id);
                Assert.That(Looks.Named(id), Is.SameAs(shown), id);
                Assert.That(CharacterBundles.Id(id), Is.EqualTo(shown.Id), "what the model wears for " + id);
                Assert.That(CharacterBundles.Body(id), Is.EqualTo(shown.Body));
            }
        }

        [Test]
        public void AnIdThatNamesNoLookIsTheFirstLookEverywhere()
        {
            foreach (string id in NONE)
            {
                Assert.That(Looks.Newer(id), Is.False, id);
                Assert.That(Looks.Named(id), Is.Null, id);
                Assert.That(Looks.Of(id), Is.SameAs(Looks.All[0]), id);
                Assert.That(Looks.Keep(id), Is.EqualTo("default"), id);
                Assert.That(SaveTables.BundleInfoId(id), Is.EqualTo("default"), id);
                Assert.That(CharacterBundles.Id(id), Is.EqualTo("default"), id);
                Assert.That(CharacterBundles.Body(id), Is.EqualTo(""), id);
                Assert.That(CharacterBundles.HasAura(id), Is.False, id);
            }
        }

        /// Whoever hears an id keeps it (Keep) and shows what it kept: every phone shows the same for it, however often it was passed on.
        [Test]
        public void WhatIsKeptIsShownAsWhatCameIn()
        {
            foreach (string[] some in new[] { NEWER, NONE, new List<string>(Looks.Ids).ToArray() })
            {
                foreach (string id in some)
                {
                    string kept = Looks.Keep(id);
                    Assert.That(Looks.Of(kept), Is.SameAs(Looks.Of(id)), id);
                    Assert.That(Looks.Keep(kept), Is.EqualTo(kept), id);
                    Assert.That(kept.Length, Is.InRange(1, Looks.ID_MAX), id + ": the match server passes it on whole");
                }
            }
            foreach (string id in Looks.Ids)
            {
                Assert.That(Looks.Newer(id), Is.False, id + " is this game's own");
                Assert.That(id == Looks.All[0].Id || Looks.Of(id).Id == id, Is.True);
            }
        }

        /// The Godot game's looks have ids of their own; every later one begins with w_ or m_ and says so truly.
        [Test]
        public void ANewLooksIdSaysWhetherItIsAWomanOrAMan()
        {
            for (int i = 9; i < Looks.All.Count; i++)
            {
                LookInfo l = Looks.All[i];
                Assert.That(l.Id, Does.StartWith(l.Sex + "_"), l.Id);
                Assert.That(l.Id.Length, Is.InRange(3, Looks.ID_MAX), l.Id);
            }
        }

        /// The people of the flooded town: each has a body of its own that is closed, and the bots of practice wear them too
        /// (HIGH and up, as every look with a body).
        [Test]
        public void ThisGamesOwnPeopleComeAfterTheNineAndTheBotsWearThemToo()
        {
            var own = new List<LookInfo>(Looks.All).GetRange(9, Looks.All.Count - 9);
            Assert.That(own.ConvertAll(l => string.Join(" | ", l.Id, l.Name, l.Sex, l.Body)), Is.EqualTo(new[]
            {
                "w_jugnu | JUGNU | w | jugnu",
                "w_koel | KOEL | w | koel",
                "m_garaj | GARAJ | m | garaj",
                "m_cheel | CHEEL | m | cheel",
            }));
            Assert.That(Looks.Of("w_later").Id, Is.EqualTo("w_jugnu"), "the first woman: shown for a newer game's");
            Assert.That(Looks.Of("m_later").Id, Is.EqualTo("m_garaj"), "and the first man");
            string[] bots = Looks.ForBots(true);
            Assert.That(new List<string>(bots).GetRange(8, bots.Length - 8), Is.EqualTo(own.ConvertAll(l => l.Id)));
            foreach (LookInfo l in own)
            {
                Assert.That(l.OpenSheets, Is.False, l.Id);
                Assert.That(Looks.ForBots(false), Does.Not.Contain(l.Id), l.Id + ": below HIGH no bot wears a body of its own");
                Assert.That(CharacterBundles.HasAura(l.Id), Is.False, l.Id);
            }
        }

        /// The table is where a look names the effect around it: the aura is NIGHT ALPHA's alone, each of the four people of the
        /// flooded town has one of their own, and the other looks have none.
        [Test]
        public void ALookNamesTheEffectAroundIt()
        {
            var effects = new Dictionary<string, string>
            {
                [CharacterBundles.LEGENDARY_ID] = Looks.AURA, ["m_cheel"] = Looks.KITE, ["m_garaj"] = Looks.PUMP,
                ["w_koel"] = Looks.RADIO, ["w_jugnu"] = Looks.LAMPS,
            };
            foreach (LookInfo l in Looks.All)
            {
                Assert.That(l.Effect, Is.EqualTo(effects.TryGetValue(l.Id, out string e) ? e : ""), l.Id);
                Assert.That(CharacterBundles.HasAura(l.Id), Is.EqualTo(l.Effect == Looks.AURA), l.Id);
            }
        }

        /// What the others see of a look in a match is one short line, and only a look with light in its clothes has one. The light
        /// has one of our four colours, and it breathes slowly: under one band a second past any place.
        [Test]
        public void ALookWithLightInItsClothesSaysWhatTheOthersSee()
        {
            foreach (LookInfo l in Looks.All)
            {
                bool lit = l.Glow != null || l.Id == CharacterBundles.LEGENDARY_ID;     // (NIGHT ALPHA's light is his picture's own)
                Assert.That(l.InMatch.Length > 0, Is.EqualTo(lit), l.Id);
                if (lit)
                {
                    Assert.That(l.InMatch, Does.EndWith(".").And.Not.Contain("\n"), l.Id);
                    Assert.That(l.InMatch.Length, Is.LessThanOrEqualTo(48), l.Id + ": one line of the wardrobe");
                }
                Assert.That(Looks.GlowOf(l.Body), Is.SameAs(l.Glow), l.Id + ": found by its body");
                if (l.Glow == null)
                    continue;
                Assert.That(l.Body, Is.Not.Empty, l.Id + ": the picture of its light is a body's");
                Assert.That(Looks.LIGHTS, Does.Contain(l.Glow.Color), l.Id);
                Assert.That(l.Glow.Energy, Is.InRange(0.3f, 3f), l.Id);
                Assert.That(l.Glow.Bands, Is.InRange(0f, 2f), l.Id);
                Assert.That(l.Glow.Speed, Is.InRange(0f, 1f), l.Id);
                Assert.That(l.Glow.Depth, Is.InRange(0f, 1f), l.Id);
            }
            Assert.That(Looks.GlowOf(""), Is.Null);
            Assert.That(Looks.GlowOf(null), Is.Null);
            Assert.That(Looks.GlowOf("nobody"), Is.Null);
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
