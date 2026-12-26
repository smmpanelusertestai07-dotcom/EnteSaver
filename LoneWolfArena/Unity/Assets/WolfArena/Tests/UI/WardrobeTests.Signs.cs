// The signs on WARDROBE's cards, this game's own: a spark in marigold for a look with an effect, and NEW for the four people of this
// version, for a week or until their card was opened once.
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    public partial class WardrobeTests
    {
        const long DAY = 86400L;

        /// <summary>The cards that say NEW now, by their ids.</summary>
        static string[] New() => Looks.All.Select(l => l.Id).Where(NewLooks.Is).ToArray();

        void At(long unixTime) => clock.Us = (unixTime - 1_700_000_000L) * 1_000_000L;

        [Test]
        public void TheFourPeopleAreNewForAWeekAndUntilTheirCardWasOpened()
        {
            Services.Register<IFileStore>(files);
            At(1_800_000_000L);
            NewLooks.Start();
            Assert.That(New(), Is.EquivalentTo(new[] { "w_jugnu", "w_koel", "m_garaj", "m_cheel" }));
            var (_, w) = Open();
            Item(w, "Bundle_w_koel").EmitPressed();
            Item(w, "Bundle_blaze").EmitPressed();
            Assert.That(New(), Is.EquivalentTo(new[] { "w_jugnu", "m_garaj", "m_cheel" }), "opened: gone");
            // the next start of the game, six days later
            At(1_800_000_000L + 6 * DAY);
            NewLooks.Start();
            Assert.That(New(), Is.EquivalentTo(new[] { "w_jugnu", "m_garaj", "m_cheel" }), "gone for good");
            At(1_800_000_000L + 7 * DAY);
            Assert.That(New(), Is.Empty, "a week after the first start");
            NewLooks.Start();
            Assert.That(New(), Is.Empty);
            // a clock that stood wrong at the first start: the week begins when it is right
            At(1_700_000_000L);
            NewLooks.Start();
            Assert.That(New(), Is.EquivalentTo(new[] { "w_jugnu", "m_garaj", "m_cheel" }));
            At(1_700_000_000L + 8 * DAY);
            Assert.That(New(), Is.Empty);
        }

        [Test]
        public void DeleteMyDataTakesTheListOfNewLooks()
        {
            Services.Register<IFileStore>(files);
            At(1_800_000_000L);
            NewLooks.Start();
            NewLooks.Open("w_koel");
            Assert.That(files.Exists(NewLooks.PATH), Is.True);
            SettingsAccount.EraseFiles(files);
            Assert.That(files.Exists(NewLooks.PATH) || files.Exists(NewLooks.PATH + ".bak"), Is.False);
            NewLooks.Start();
            Assert.That(New().Length, Is.EqualTo(4), "a new player");
        }

        [Test]
        public void AFileThatDoesNotReadOrNoneAtAllDoesNoHarm()
        {
            Services.Register<IFileStore>(files);
            At(1_800_000_000L);
            files.WriteText(NewLooks.PATH, "{\"since\": \"soon\", \"opened\": 7}");
            NewLooks.Start();
            Assert.That(New().Length, Is.EqualTo(4));
            files.WriteText(NewLooks.PATH, "not a file of ours");
            NewLooks.Start();
            Assert.That(New().Length, Is.EqualTo(4));
            Services.Reset();
            NewLooks.Start();
            Assert.That(New(), Is.Empty, "no clock, no files: nothing is new");
        }

        [Test]
        public void NewIsSmallAndStandsInTheCardsUpperCorner()
        {
            var ci = new RecordingCanvas { Size = WardrobeRules.CARD_SIZE };
            Wardrobe.DrawNew(ci);
            Assert.That(ci.Calls.Where(c => c.Op == "draw_string").Select(c => c["text"]), Is.EqualTo(new object[] { "NEW" }));
            var shapes = ci.Calls.Where(c => c.Op == "draw_colored_polygon").ToArray();
            foreach (Vector2 p in shapes.SelectMany(c => (Vector2[])c["points"]))
            {
                Assert.That(p.y, Is.InRange(0f, 40f), "at the top");
                Assert.That(p.x, Is.InRange(0f, 60f), "in the corner, his face free");
            }
            Assert.That(ci.Calls.Count, Is.EqualTo(shapes.Length + 1), "nothing else");
        }

        /// A card says nothing: his clothes are its picture, the name stands once, in the strip under the list.
        [Test]
        public void ACardHasNoWordOnIt()
        {
            var ci = new RecordingCanvas { Size = WardrobeRules.CARD_SIZE };
            Wardrobe.DrawCard(ci, Color.white, null, null, true, true, false);
            Wardrobe.DrawCard(ci, Color.white, null, null, false, false, false);
            Assert.That(ci.Calls.Any(c => c.Op == "draw_string"), Is.False);
        }
    }
}
