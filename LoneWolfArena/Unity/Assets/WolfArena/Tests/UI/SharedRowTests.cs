// tests only: Assets/WolfArena/Tests/UI/SharedRowTests.cs (EditMode, WolfArena.UI.Tests).
// Children that share a row in Godot (SIZE_EXPAND_FILL) are equally wide, whatever stands in them: a BoxContainer shares out its
// whole width, UI Toolkit what the texts leave of it unless the child's flexBasis is 0.
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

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
    }
}
