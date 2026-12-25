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
            public string ShopName(int slot) => slot == 2 ? new string('W', GameState.NAME_MAX) : "MATE";      // (the widest there is)

            public int ShopYes { get; set; }
            public int ShopNo { get; set; }
            public bool Late;                       // (online: the room's word comes later)

            public void ShopOrder(int code)
            {
                Orders.Add(code);
                if (Shop.Order(ShopMe, code) && !Late)
                    ShopYes++;
            }
        }

        sealed class Ear : IAudio
        {
            public readonly List<string> All = new List<string>();
            public void Play(string soundName, double volumeDb, double pitch) => All.Add(GStr.Format("%s %d", soundName, (long)volumeDb));
            public void PlayAt(string soundName, GVec3 godotPos, double volumeDb, double pitch, double maxDistance) { }
            public void PlayMusic(string soundName, double volumeDb) { }
            public void StopMusic() { }
            public void DuckMusic(double db) { }
            public void PlayAmbience(string soundName, double volumeDb) { }
            public void StopAmbience() { }
        }

        /// A canvas that keeps nothing.
        sealed class NullCanvas : ICanvas2D
        {
            public Vector2 Size { get; set; } = new Vector2(1280f, 720f);
            public void DrawRect(Rect rect, Color color, bool filled = true, float width = -1f, bool antialiased = false) { }
            public void DrawCircle(Vector2 center, float radius, Color color, bool filled = true, float width = -1f, bool antialiased = false) { }
            public void DrawArc(Vector2 center, float radius, float startAngle, float endAngle, int pointCount, Color color, float width = -1f, bool antialiased = false) { }
            public void DrawLine(Vector2 from, Vector2 to, Color color, float width = -1f, bool antialiased = false) { }
            public void DrawPolyline(IReadOnlyList<Vector2> points, Color color, float width = -1f, bool antialiased = false) { }
            public void DrawMultiline(IReadOnlyList<Vector2> points, Color color, float width = -1f, bool antialiased = false) { }
            public void DrawColoredPolygon(IReadOnlyList<Vector2> points, Color color) { }
            public void DrawPolygon(IReadOnlyList<Vector2> points, IReadOnlyList<Color> colors) { }
            public void DrawString(string fontKind, Vector2 pos, string text, HAlign align, float width, int fontSize, Color color) { }
            public void DrawStringOutline(string fontKind, Vector2 pos, string text, HAlign align, float width, int fontSize, int outlineSize, Color color) { }
            public float StringWidth(string fontKind, string text, int fontSize) => 0.5f * fontSize * (text?.Length ?? 0);
            public float FontAscent(string fontKind, int fontSize) => 0.75f * fontSize;
            public float FontDescent(string fontKind, int fontSize) => 0.25f * fontSize;
            public void DrawTextureRect(Texture texture, Rect rect, Color modulate) { }
            public void DrawTextureRectRegion(Texture texture, Rect rect, Rect srcRect, Color modulate) { }
            public void DrawSetTransform(Vector2 position, float rotation, Vector2 scale) { }
            public void DrawSetTransform(Vector2 position, float rotation = 0f) { }
            public void DrawSetTransformMatrix(Transform2D transform) { }
            public void ResetTransform() { }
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

        /// Bought, refused and READY sound each its own way; an order the room refuses later never sounds bought.
        [Test]
        public void TheCounterAnswersWithASoundOfItsOwn()
        {
            var ear = new Ear();
            Services.Reset();
            Services.Register<IAudio>(ear);
            try
            {
                table.Shop.Man(1).Points = 2100;
                Tap(Gun("ak"));
                Tap(Gun("ak"));
                Assert.That(ear.All, Is.EqualTo(new[] { "shop_buy -4" }), "two taps in one moment: once");
                ear.All.Clear();
                Tap(Gun("sniper"));
                Assert.That(ear.All, Is.EqualTo(new[] { "shop_no -6" }), "too dear");
                ear.All.Clear();
                Tap(ShopRules.READY);
                Tap(ShopRules.READY);
                Assert.That(ear.All, Is.EqualTo(new[] { "ui_select -6", "ui_select -6" }), "ready, and not ready");
                ear.All.Clear();

                table.Late = true;
                Tap(ShopRules.READY);
                page.Look();
                Assert.That(ear.All, Is.Empty, "the room has not answered");
                table.ShopYes++;
                page.Look();
                page.Look();
                Assert.That(ear.All, Is.EqualTo(new[] { "ui_select -6" }));
                ear.All.Clear();
                Tap(ShopRules.HELMET);
                table.ShopNo++;
                page.Look();
                page.Look();
                Assert.That(ear.All, Is.EqualTo(new[] { "shop_no -6" }), "refused: that alone");
                ear.All.Clear();
                table.ShopOpen = false;
                table.ShopYes++;
                table.ShopNo++;
                page.Look();
                Assert.That(ear.All, Is.Empty, "the fight has begun");
            }
            finally
            {
                Services.Reset();
            }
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

        /// While it is open nothing is allocated: not for its look at the counter, not for drawing it, its clock and its tab.
        [Test]
        public void AFrameOfItAllocatesNothing()
        {
            Tap(Gun("ak"));
            Tap(ShopRules.VEST);
            var layers = new List<Canvas2D>();
            foreach (VisualElement e in over.Children())
                layers.Add((Canvas2D)e);
            foreach (VisualElement e in page.Page.Children())
                layers.Add((Canvas2D)e);
            Assert.That(layers.Count, Is.EqualTo(3));
            var ci = new NullCanvas();

            void Frame()
            {
                page.Look();
                for (int i = 0; i < layers.Count; i++)
                    layers[i].DrawTo(ci);
            }

            for (table.ShopLeft = ShopRules.BUY_S; table.ShopLeft > 0.0; table.ShopLeft -= 0.25)
                Frame();                    // (each second's number is made once)
            QuietFrame.AllocatesNothing(Frame, "the counter's page");
        }

        /// A finger on the open page is the page's alone: the match's buttons under it hear nothing, also when the counter closes
        /// before it lifts. The next finger is the match's again.
        [Test]
        public void TheMatchsButtonsUnderThePageHearNothing()
        {
            var space = new CanvasSpace(1f, 720f);
            var fingers = new ScriptedTouchSource();
            HUD hud = HUD.Create(null, fingers, false);
            try
            {
                var player = new FakeControls();
                hud.Size = new Vector2(1280f, 720f);
                hud.Game = new GameState(new NoFiles(), null, null, null);
                hud.ReloadLayout();
                hud.Bind(player, new FakeArena());
                page = HudShop.AttachTo(over, table, hud);
                page.Look();
                page.LayOut(hud.Size);

                void Frame()
                {
                    hud.PollTouches(space);
                    hud.Process(1f / 60f);
                }

                Vector2 At(string id)
                {
                    GVec2 c = HudLayout.Center((GDict)hud.Layout[id], new GVec2(1280f, 720f));
                    return space.ToScreen(new Vector2(c.x, c.y));
                }

                Frame();
                player.Log.Clear();
                string[] under = { "fire_r", "settings", "reload", "jump", "joystick" };
                for (int i = 0; i < under.Length; i++)
                {
                    fingers.Down(i, At(under[i]));
                    Frame();
                    Assert.That(hud.Router.TryGetClaim(i, out TouchClaim held) && ReferenceEquals(held.Owner, page), Is.True, under[i]);
                }
                table.ShopOpen = false;
                page.Look();
                Assert.That(page.Open, Is.False);
                fingers.Move(0, space.ToScreen(new Vector2(700f, 300f)));
                Frame();
                for (int i = 0; i < under.Length; i++)
                    fingers.Up(i);
                Frame();
                Assert.That(player.Log, Is.Empty);
                fingers.Down(7, At("fire_r"));
                Frame();
                Assert.That(player.Log, Is.Not.Empty, "the match has its fingers back");
            }
            finally
            {
                Object.DestroyImmediate(hud.gameObject);
            }
        }

        /// Drawn with the game's own fonts: every word is on the screen, none stands on another one or on a picture, and what
        /// begins on a card, a plate or a button ends on it.
        [TestCase(1920f, 860f)]
        [TestCase(1600f, 720f)]
        [TestCase(1280f, 720f)]
        [TestCase(1280f, 960f)]
        public void EveryWordStandsInItsOwnPlace(float w, float h)
        {
            using (var fonts = new UiFonts())
            {
                Services.Register<IUiFonts>(fonts);
                try
                {
                    page = HudShop.AttachTo(over, table);
                    page.Look();
                    page.LayOut(new Vector2(w, h));
                    Words(w, h, "3,000 points");
                    table.Shop.Man(2).Gun = Gun("sniper");
                    table.Shop.Order(2, ShopRules.LAY);
                    table.Shop.Man(3).Ready = true;
                    Tap(Gun("smg"));
                    Tap(ShopRules.VEST);
                    Tap(ShopRules.HELMET);
                    Tap(ShopRules.LAY);
                    Tap(ShopRules.READY);
                    Words(w, h, "bought, laid down, READY");
                    ShopMan me = table.Shop.Man(1);
                    me.Vest = me.VestOld = 2;
                    me.VestPaid = 0;
                    me.GotRound = ShopRules.WIN;
                    me.GotKills = 5 * ShopRules.KILL;
                    me.Points = ShopRules.MOST;
                    table.ShopRound = 5;
                    page.Look();
                    Words(w, h, "a won round, the most points");
                }
                finally
                {
                    Services.Reset();
                }
            }
        }

        void Words(float w, float h, string state)
        {
            var canvas = (Canvas2D)page.Page;
            var ci = new RecordingCanvas(canvas.Metrics) { Size = new Vector2(w, h) };
            canvas.DrawTo(ci);
            foreach (VisualElement e in canvas.Children())
                ((Canvas2D)e).DrawTo(ci);
            var places = new List<Rect> { page.BoxOf(ShopRules.READY), page.BoxOf(ShopRules.LAY) };
            for (int g = 0; g < Weapons.PICKABLE.Count; g++)
                places.Add(page.BoxOf(g));
            for (int c = ShopRules.VEST; c <= ShopRules.KITS; c++)
                places.Add(page.BoxOf(c));
            foreach (int mate in new[] { 0, 2, 3 })
                places.Add(page.BoxOf(ShopRules.TAKE + mate));
            var words = new List<(string Text, Rect At)>();
            var pictures = new List<Rect>();
            foreach (CanvasCall c in ci.Calls)
            {
                if (c.Op == "draw_texture_rect")
                    pictures.Add((Rect)c["rect"]);
                if (c.Op != "draw_string")
                    continue;
                string text = (string)c["text"], kind = (string)c["font"];
                int size = (int)c["font_size"];
                var pos = (Vector2)c["pos"];
                float high = 0.7f * size;                                  // (capitals and figures)
                words.Add((text, new Rect(pos.x, pos.y - high, ci.StringWidth(kind, text, size), high)));
            }
            Assert.That(words.Count, Is.GreaterThan(50), state);
            for (int i = 0; i < words.Count; i++)
            {
                Rect a = words[i].At;
                string what = state + ": " + words[i].Text + " " + a;
                Assert.That(a.width, Is.GreaterThan(1f), what);
                Assert.That(a.xMin >= 0f && a.xMax <= w && a.yMin >= 0f && a.yMax <= h, Is.True, what + " on the screen");
                foreach (Rect p in places)
                    if (p.Contains(a.center))
                        Assert.That(a.xMin >= p.xMin + 2f && a.xMax <= p.xMax - 2f && a.yMin >= p.yMin && a.yMax <= p.yMax, Is.True, what + " in " + p);
                foreach (Rect p in pictures)
                    Assert.That(a.Overlaps(p), Is.False, what + " over the picture " + p);
                for (int k = 0; k < i; k++)
                    Assert.That(a.Overlaps(words[k].At), Is.False, what + " over " + words[k].Text + " " + words[k].At);
            }
        }

        /// The hints of a player's first matches stand at the buttons under the page: their time runs once he can read them.
        [Test]
        public void TheMatchsHintsWaitUnderThePage()
        {
            HUD hud = HUD.Create(null, new ScriptedTouchSource(), false);
            try
            {
                hud.Size = new Vector2(1280f, 720f);
                hud.Game = new GameState(new NoFiles(), null, null, null);
                hud.ReloadLayout();
                hud.Bind(new FakeControls(), new FakeArena());
                hud.TipsTime = 9f;
                page = HudShop.AttachTo(over, table, hud);

                void Seconds(int s)
                {
                    for (int i = 0; i < s * 60; i++)
                    {
                        hud.Process(1f / 60f);
                        page.Look();
                    }
                }

                page.Look();
                Seconds(3);
                Assert.That(hud.TipsTime, Is.EqualTo(9f).Within(0.05f), "nobody can read them now");
                table.ShopOpen = false;
                Seconds(3);
                Assert.That(hud.TipsTime, Is.EqualTo(6f).Within(0.1f));
            }
            finally
            {
                Object.DestroyImmediate(hud.gameObject);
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
