// tests only: Assets/WolfArena/Tests/UI/Coins/LargeLettersPageTextTests.cs (EditMode, WolfArena.UI.Tests).
// The pages a player reads about his coins, his recovery code and what he says yes to, in letters larger than the game draws them
// (the app has no setting for the size of its texts): each text is still whole, inside its box and on no other one, on a 16:9, a
// 20:9 and a 21:9 screen. The pages come from the tests' own tour (EveryPage); PageTextTests reads them in their own size.
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine.UIElements;

namespace WolfArena.UI.Tests
{
    public class LargeLettersPageTextTests
    {
        static readonly string[] SCREENS = { "1280x720", "1600x720", "1680x720" };

        /// How much larger than drawn.
        const float LARGER = 1.3f;

        /// The pages of the tour it reads.
        static readonly string[] LOBBY_PAGES =
        {
            "RESTORE", "YOUR NEW CODE", "COINS, moved to another phone", "THE CODE BY ITSELF", "THE CODE BY ITSELF, none kept",
            "ARE YOU 18 OR OLDER, buy", "ARE YOU 18 OR OLDER, withdraw", "ARE YOU 18 OR OLDER, paid", "ARE YOU 18 OR OLDER, no answer",
        };
        static readonly string[] SETTINGS_PAGES = { "SETTINGS code", "SETTINGS delete, moved to another phone" };

        /// Every text under `root` LARGER times its size, once (`larger`: those that are already, a popup the tour looks at again), and
        /// the page laid out again.
        static void Enlarge(VisualElement root, HashSet<Label> larger)
        {
            var sizes = new List<KeyValuePair<Label, float>>();
            root.Query<Label>().ForEach(l =>
            {
                if (larger.Add(l))
                    sizes.Add(new KeyValuePair<Label, float>(l, l.resolvedStyle.fontSize));
            });
            foreach (KeyValuePair<Label, float> l in sizes)
                l.Key.style.fontSize = l.Value * LARGER;
            EveryPage.Settle(root);
        }

        static void Read(Action<int, int, EveryPage.Look> tour, string screen, string[] pages, Func<VisualElement, VisualElement> part)
        {
            string[] size = screen.Split('x');
            var left = new List<string>(pages);
            var larger = new HashSet<Label>();
            tour(int.Parse(size[0], CultureInfo.InvariantCulture), int.Parse(size[1], CultureInfo.InvariantCulture), (page, root) =>
            {
                if (!left.Remove(page))
                    return;
                VisualElement box = part(root);
                Assert.That(box, Is.Not.Null, page);
                Enlarge(box, larger);
                Assert.That(new PageTexts(box).Faults(), Is.Empty, screen + " " + page + ", in larger letters");
            });
            Assert.That(left, Is.Empty, "the tour shows each of them");
        }

        [Test]
        public void TheCoinsPagesWordsFitInLargerLettersToo([ValueSource(nameof(SCREENS))] string screen) =>
            Read(EveryPage.LobbyAndCoins, screen, LOBBY_PAGES, root => root);

        [Test]
        public void TheSettingsQuestionsWordsFitInLargerLettersToo([ValueSource(nameof(SCREENS))] string screen) =>
            Read(EveryPage.Settings, screen, SETTINGS_PAGES, root => ((SettingsPanel)root).Question);
    }
}
