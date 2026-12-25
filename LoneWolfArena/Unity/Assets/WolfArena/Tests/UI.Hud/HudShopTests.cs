using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Shop;
using WolfArena.Game;
using WolfArena.Save;

namespace WolfArena.UI.Hud.Tests
{
    /// <summary>GUN COUNTER's page (HudShop) over a counter of its own: a tap buys, a second one gives back, a mate's gun, READY;
    /// every card on the screen and none over another, wide and narrow; big enough for a thumb.</summary>
    public class HudShopTests
    {
        sealed class Table : IShopTable
        {
            public readonly List<int> Orders = new List<int>();
            public bool ShopOpen { get; set; } = true;
            public double ShopLeft { get; set; } = 9.0;
            public ShopCounter Shop { get; } = new ShopCounter(new[] { 0, 0, 0, 0, 1, 1, 1, 1 });
            public int ShopMe => 1;
            public int ShopRound { get; set; } = 2;
            public string ShopName(int slot) => "MATE";

            public void ShopOrder(int code)
            {
                Orders.Add(code);
                Shop.Order(ShopMe, code);
            }
        }

        Table table;
        HudShop page;
        VisualElement over;

        [SetUp]
        public void OpenTheCounter()
        {
            table = new Table();
            table.Shop.Begin(2, 1, 0, 4);
            table.Shop.Man(1).Points = 3000;
            over = new VisualElement();
            page = HudShop.AttachTo(over, table);
            page.Look();
            page.LayOut(new Vector2(1600f, 720f));
        }

        [TearDown]
        public void NoCutout() => HudLayout.Inset = GVec2.ZERO;

        static int Gun(string id) => ShopPlans.Number(id);

        void Tap(int code) => page.Tap(page.BoxOf(code).center);

        [Test]
        public void ItIsOpenWhileTheCounterIs()
        {
            Assert.That(page.Open, Is.True);
            table.ShopOpen = false;
            page.Look();
            Assert.That(page.Open, Is.False);
            Tap(Gun("ak"));
            Assert.That(table.Orders, Is.Empty, "a tap when it is closed asks for nothing");
        }

        [Test]
        public void OneTapBuysASecondOneGivesBack()
        {
            Tap(Gun("ak"));
            Assert.That(table.Shop.Man(1).Gun, Is.EqualTo(Gun("ak")));
            Assert.That(table.Shop.Man(1).Points, Is.EqualTo(1000));
            Tap(Gun("ak"));
            Assert.That(table.Shop.Man(1).Points, Is.EqualTo(3000));
            Tap(ShopRules.HELMET);
            Tap(ShopRules.VEST);
            Tap(ShopRules.VEST_FULL);
            Assert.That(table.Shop.Man(1).Points, Is.EqualTo(3000 - 500 - 1200));
        }

        [Test]
        public void WhatIsTooDearIsNotAskedFor()
        {
            table.Shop.Man(1).Points = 300;
            Tap(Gun("ak"));
            Assert.That(table.Orders, Is.Empty);
            Tap(ShopRules.BAGS);
            Assert.That(table.Orders, Is.EqualTo(new[] { ShopRules.BAGS }));
        }

        [Test]
        public void AGunIsLaidDownForAMateAndAMatesGunIsTaken()
        {
            Tap(ShopRules.LAY);
            Assert.That(table.Orders, Is.Empty, "there is no gun to lay down");
            Tap(Gun("smg"));
            Tap(ShopRules.LAY);
            Assert.That(table.Shop.Man(1).Laid, Is.True);
            table.Shop.Man(2).Gun = Gun("ak");
            Tap(ShopRules.TAKE + 2);
            Assert.That(table.Shop.Man(1).Gun, Is.EqualTo(Gun("smg")), "his gun does not lie there");
            table.Shop.Order(2, ShopRules.LAY);
            Tap(ShopRules.TAKE + 2);
            Assert.That(table.Shop.Man(1).Gun, Is.EqualTo(Gun("ak")));
        }

        [Test]
        public void ReadyAndNotReady()
        {
            Tap(ShopRules.READY);
            Assert.That(table.Shop.Man(1).Ready, Is.True);
            Tap(ShopRules.READY);
            Assert.That(table.Shop.Man(1).Ready, Is.False);
        }

        [TestCase(1605f, 720f)]
        [TestCase(1600f, 720f)]
        [TestCase(1280f, 720f)]
        [TestCase(1280f, 960f)]
        public void EveryCardIsOnTheScreenAndLargeEnoughForAThumb(float w, float h)
        {
            page.LayOut(new Vector2(w, h));
            var screen = new Rect(0f, 0f, w, h);
            var boxes = new List<Rect>();
            for (int g = 0; g < Weapons.PICKABLE.Count; g++)
                boxes.Add(page.BoxOf(g));
            for (int c = ShopRules.VEST; c <= ShopRules.KITS; c++)
                boxes.Add(page.BoxOf(c));
            boxes.Add(page.BoxOf(ShopRules.READY));
            boxes.Add(page.BoxOf(ShopRules.LAY));
            foreach (int mate in new[] { 0, 2, 3 })
                boxes.Add(page.BoxOf(ShopRules.TAKE + mate));
            for (int i = 0; i < boxes.Count; i++)
            {
                Assert.That(boxes[i].width, Is.GreaterThan(h / 720f * 110f), i + " wide enough");
                Assert.That(boxes[i].height, Is.GreaterThan(h / 720f * 80f), i + " high enough");
                Assert.That(screen.Contains(boxes[i].min) && screen.Contains(boxes[i].max), Is.True, i + " on the screen");
                for (int k = 0; k < i; k++)
                    Assert.That(boxes[i].Overlaps(boxes[k]), Is.False, i + " over " + k);
            }
        }

        [Test]
        public void TheColumnsStandClearOfTheCamerasCutout()
        {
            HudLayout.Inset = new GVec2(70f, 0f);
            page.LayOut(new Vector2(1600f, 720f));
            Assert.That(page.BoxOf(Gun("pistol")).xMin, Is.GreaterThan(70f));
            HudLayout.Inset = new GVec2(0f, 70f);           // (the phone turned over)
            page.LayOut(new Vector2(1600f, 720f));
            Assert.That(page.BoxOf(Gun("pistol")).xMin, Is.LessThan(70f));
            Assert.That(page.BoxOf(ShopRules.READY).xMax, Is.LessThan(1530f));
        }
    }
}
