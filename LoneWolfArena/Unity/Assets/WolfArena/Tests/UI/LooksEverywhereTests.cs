// People lane: the lists of looks on the screens and on the drawn model are the one table's (Core.Rules/Character/Looks.cs;
// the engine-free lists: Tests/Core.Rules/Character/LooksTests.cs), and each look's body is there as the table says.
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Game;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    public class LooksEverywhereTests
    {
        [Test]
        public void TheWardrobeTheSocialPagesAndTheModelListThisTable()
        {
            Assert.That(CharacterModel.BundleIds, Is.EqualTo(Looks.Ids), "the drawn model's");
            Assert.That(WardrobeRules.OUTFITS.Count, Is.EqualTo(Looks.All.Count));
            Assert.That(WardrobeRules.OUTFIT_COLORS.Count, Is.EqualTo(Looks.All.Count));
            Assert.That(SocialTexts.OUTFIT_NAMES.Count, Is.EqualTo(Looks.All.Count));
            for (int i = 0; i < Looks.All.Count; i++)
            {
                LookInfo l = Looks.All[i];
                Assert.That(WardrobeRules.OUTFITS[i], Is.EqualTo((l.Id, l.Name, l.Rarity, l.Line)));
                Assert.That(WardrobeRules.OutfitInfo(l.Id), Is.EqualTo((l.Name, l.Line)));
                var colour = new Color(l.Color.r, l.Color.g, l.Color.b, 1f);
                Assert.That(WardrobeRules.OutfitColor(l.Id), Is.EqualTo(colour), l.Id);
                Assert.That(SocialTexts.OutfitColor(l.Id), Is.EqualTo(colour), l.Id);
                Assert.That(SocialTexts.OutfitName(l.Id), Is.EqualTo(l.Name));
                Assert.That(SocialTexts.OUTFIT_NAMES[l.Id], Is.EqualTo(l.Name));
                Assert.That(SocialTexts.OutfitId(l.Id), Is.EqualTo(l.Id));
                Assert.That(CharacterModel.BundleId(l.Id), Is.EqualTo(l.Id));
                Assert.That(CharacterModel.BodyOf(l.Id), Is.EqualTo(l.Body), l.Id);
            }
        }

        /// What the pages write and what the model wears for the id of a newer game's look: the look shown for it.
        [Test]
        public void ANewerGamesLookIsWrittenAndWornAsTheLookShownForIt()
        {
            foreach (string id in new[] { "w_later", "m_later" })
            {
                LookInfo shown = Looks.Of(id);
                Assert.That(SocialTexts.OutfitId(id), Is.EqualTo(shown.Id));
                Assert.That(SocialTexts.OutfitName(id), Is.EqualTo(shown.Name));
                Assert.That(SocialTexts.AvatarName(id), Is.EqualTo(shown.Name));
                Assert.That(SocialTexts.OutfitColor(id), Is.EqualTo(WardrobeRules.OUTFIT_COLORS[shown.Id]));
                Assert.That(WardrobeRules.OutfitInfo(id), Is.EqualTo((shown.Name, shown.Line)));
                Assert.That(CharacterModel.BundleId(id), Is.EqualTo(shown.Id));
                Assert.That(CharacterModel.BodyOf(id), Is.EqualTo(shown.Body));
                for (int graphics = 0; graphics <= 3; graphics++)
                    Assert.That(CharacterModel.WornFiles(id, graphics), Is.EqualTo(CharacterModel.WornFiles(shown.Id, graphics)), "what the boot loads");
            }
            foreach (string id in new[] { "xyz", "", new string('a', 200), "w_\u00e9", "<b>" })
            {
                Assert.That(SocialTexts.OutfitName(id), Is.EqualTo("ROOKIE"), id);
                Assert.That(SocialTexts.OutfitColor(id), Is.EqualTo(UiKit.TEXT), id);
                Assert.That(CharacterModel.BundleId(id), Is.EqualTo("default"), id);
            }
        }

        /// The picture of a player's card, wherever a page draws it (Login.AvatarTexture): never an empty frame for a newer look.
        [Test]
        public void ANewerGamesLookAsAProfilePictureIsThePortraitOfTheLookShownForIt()
        {
            Services.Reset();
            try
            {
                Services.Register(new GameState(new FakeFiles(), null, null, null));
                Login.ForgetPictures();
                foreach (string id in new[] { "w_later", "m_later" })
                {
                    Sprite s = Login.AvatarTexture(id);
                    Assert.That(s, Is.Not.Null, id);
                    Assert.That(s, Is.SameAs(Login.AvatarTexture(Looks.Of(id).Id)), id);
                }
                Assert.That(Login.AvatarTexture("xyz"), Is.Null, "no look's id, no picture's: none, as before");
            }
            finally
            {
                Login.ForgetPictures();
                Services.Reset();
            }
        }

        [Test]
        public void EachBodyIsThereWithItsSheetsOpenOrClosedAsTheTableSays()
        {
            var manifest = (GDict)GodotJson.ParseString(Resources.Load<TextAsset>(CharacterModel.BodyDir + "manifest").text);
            var open = new Dictionary<string, bool>();
            foreach (object o in (List<object>)manifest["characters"])
                open.Add(GV.Str(((GDict)o)["key"]), (bool)((GDict)o)["double_sided"]);
            foreach (LookInfo l in Looks.All)
            {
                if (l.Body.Length == 0)
                    continue;
                Assert.That(open.ContainsKey(l.Body), Is.True, l.Id + ": its body " + l.Body);
                Assert.That(l.OpenSheets, Is.EqualTo(open[l.Body]), l.Id + ": open sheets");
                open.Remove(l.Body);
            }
            Assert.That(open.Keys, Is.Empty, "no body without a look that wears it");
        }
    }
}
