// search lane, tests only: Assets/WolfArena/Tests/UI/Search/WarmUpLineTests.cs (EditMode, WolfArena.UI.Tests).
// UI/Screens/Search/WarmUpLine.cs: where the small line SEARCHING 0:42 stands in a match, on 16:9, 20:9 and 21:9 (and a tablet)
// with a camera cutout on either side: under the score strip in the middle with the game's own button layout, and with a layout of
// the player's own, its buttons anywhere and at any size the HUD editor allows, clear of the strip, of every button's touch area, of
// the map, of the weapon panel and of the crosshair; on the top edge while a page covers the match. Its words fit its box in letters
// a third larger than drawn; it takes no touch; it is placed again only when something changed, and its frame allocates nothing.
// (That the strip is the HUD's own and what else the HUD draws there: UI.Hud's WarmUpLineHudTests.)
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game.Online;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    public class WarmUpLineTests
    {
        // 16:9, 20:9, 21:9, and a 4:3 tablet's canvas
        static readonly Vector2[] CANVASES = { new Vector2(1280f, 720f), new Vector2(1600f, 720f), new Vector2(1680f, 720f), new Vector2(1280f, 960f) };
        // the camera cutout left, right, none
        static readonly GVec2[] CUTOUTS = { GVec2.ZERO, new GVec2(58f, 0f), new GVec2(0f, 58f) };

        UiFonts fonts;
        GVec2 insetBefore;

        [SetUp]
        public void SetUp()
        {
            Services.Reset();
            fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            insetBefore = HudLayout.Inset;
            HudLayout.Inset = GVec2.ZERO;
        }

        [TearDown]
        public void TearDown()
        {
            HudLayout.Inset = insetBefore;
            Services.Reset();
            fonts.Dispose();
        }

        static GDict Saved(params (string id, double x, double y, double s, string a)[] widgets)
        {
            var d = new GDict { ["_v"] = HudLayout.VERSION };
            foreach (var w in widgets)
                d[w.id] = new GDict { ["x"] = w.x, ["y"] = w.y, ["s"] = w.s, ["o"] = 0.9, ["a"] = w.a };
            return d;
        }

        // what stands under `r` on a canvas of `vs` (null: nothing), by the HUD's own places: a button's touch circle, the boxes of the
        // map and the weapon panel, the score strip, the crosshair's middle, the screen's edges with the cutout
        static string Under(Rect r, Vector2 vs, GDict lay)
        {
            var g = new GVec2(vs.x, vs.y);
            if (r.x < HudLayout.Inset.x || r.xMax > vs.x - HudLayout.Inset.y || r.y < 0f || r.yMax > vs.y)
                return "the screen's edge";
            if (r.Overlaps(WarmUpLine.Strip(vs)))
                return "the score strip";
            if (r.Contains(vs * 0.5f))
                return "the crosshair";
            foreach (string id in HudLayout.ORDER)
            {
                var w = (GDict)lay[id];
                if (HudLayout.Kind(id) == "button" || HudLayout.Kind(id) == "joy")
                {
                    GVec2 c = HudLayout.Center(w, g);
                    double t = HudLayout.TouchRadius(w, g);
                    double dx = Math.Max(Math.Max(r.x - c.x, c.x - r.xMax), 0.0), dy = Math.Max(Math.Max(r.y - c.y, c.y - r.yMax), 0.0);
                    if (dx * dx + dy * dy < t * t)
                        return id;
                }
                else
                {
                    GRect2 hit = HudLayout.HitRect(id, w, g);
                    if (r.Overlaps(new Rect(hit.position.x, hit.position.y, hit.size.x, hit.size.y)))
                        return id;
                }
            }
            return null;
        }

        [Test]
        public void ItStandsUnderTheScoreStripWithTheGamesOwnButtons()
        {
            foreach (Vector2 vs in CANVASES)
                foreach (GVec2 cutout in CUTOUTS)
                {
                    HudLayout.Inset = cutout;
                    string where = vs + " cutout " + cutout.x + " " + cutout.y;
                    GDict lay = HudLayout.Current(null);
                    Rect r = WarmUpLine.PlaceFor(vs, lay);
                    Assert.That(Under(r, vs, lay), Is.Null, where);
                    Assert.That(r.center.x, Is.EqualTo(vs.x * 0.5f).Within(0.01f), where + ": in the middle");
                    Assert.That(r.y, Is.EqualTo(WarmUpLine.Strip(vs).yMax + WarmUpLine.GAP).Within(0.01f), where + ": right under the strip");
                }
        }

        [Test]
        public void ItIsClearOfEveryButtonWhereverThePlayerPutsThemAndAtEverySize()
        {
            var rng = new System.Random(24122026);
            string[] anchors = { "l", "c", "r" };
            int moved = 0;
            for (int n = 0; n < 600; n++)
            {
                var d = new GDict { ["_v"] = HudLayout.VERSION };
                foreach (string id in HudLayout.ORDER)
                {
                    GVec2 size = HudLayout.SizeRange(id);
                    double k = n % 3 == 0 ? 1.0 : rng.NextDouble();         // (each third layout: every button as large as it goes)
                    // half of the buttons stay about where they are, the others go anywhere
                    var def = (GDict)HudLayout.DEFAULTS[id];
                    bool stays = rng.Next(2) == 0;
                    d[id] = new GDict
                    {
                        ["x"] = stays ? GV.Float(def["x"]) : rng.NextDouble(), ["y"] = stays ? GV.Float(def["y"]) : rng.NextDouble(),
                        ["s"] = size.x + (size.y - size.x) * k, ["o"] = 0.9, ["a"] = stays ? def["a"] : anchors[rng.Next(3)],
                    };
                }
                Vector2 vs = CANVASES[n % CANVASES.Length];
                HudLayout.Inset = CUTOUTS[rng.Next(CUTOUTS.Length)];
                GDict lay = HudLayout.Current(d);
                Rect r = WarmUpLine.PlaceFor(vs, lay);
                Assert.That(Under(r, vs, lay), Is.Null, "layout " + n + " on " + vs + ": at " + r + "\n" + GodotJson.Stringify(d));
                Assert.That(r.size, Is.EqualTo(new Vector2(WarmUpLine.BOX_W, WarmUpLine.BOX_H)));
                if (Mathf.Abs(r.center.x - vs.x * 0.5f) > 0.01f || r.y > 60f)
                    moved++;
            }
            Assert.That(moved, Is.GreaterThan(60), "the layouts did reach its first place");
        }

        [Test]
        public void AButtonOnItsPlaceMovesTheLineAside()
        {
            var vs = new Vector2(1600f, 720f);
            GDict lay = HudLayout.Current(Saved(("fire_l", 0.5, 0.12, 0.17, "c")));
            Rect r = WarmUpLine.PlaceFor(vs, lay);
            Assert.That(Under(r, vs, lay), Is.Null);
            Assert.That(r.y, Is.LessThan(60f), "on the first row still, beside the button");
            Assert.That(Mathf.Abs(r.center.x - 800f), Is.GreaterThan(100f));
            // the whole row under the strip taken: beside the strip itself
            lay = HudLayout.Current(Saved(("fire_l", 0.5, 0.14, 0.2, "c"), ("fire_r", 0.36, 0.17, 0.2, "c"), ("jump", 0.64, 0.17, 0.2, "c"),
                ("crouch", 0.76, 0.17, 0.2, "c"), ("prone", 0.24, 0.17, 0.2, "c")));
            r = WarmUpLine.PlaceFor(vs, lay);
            Assert.That(Under(r, vs, lay), Is.Null);
        }

        [Test]
        public void ItIsPlacedAgainWhenThePhoneTurnsALayoutIsSavedOrAPageOpens()
        {
            var vs = new Vector2(1280f, 720f);
            var line = new WarmUpLine();
            Assert.That(line.style.display.value, Is.EqualTo(DisplayStyle.None), "nothing is said yet");
            line.Say("SEARCHING 0:42");
            Assert.That(UiLayout.IsVisible(line), Is.True);
            line.Place(vs, null, false);
            float top = WarmUpLine.Strip(vs).yMax + WarmUpLine.GAP;
            Assert.That(line.style.top.value.value, Is.EqualTo(top).Within(0.01f));
            Assert.That(line.style.left.value.value, Is.EqualTo(640f - WarmUpLine.BOX_W * 0.5f).Within(0.01f));
            // a layout saved in the HUD editor (GameState puts a new dictionary): FIRE on the line's place now
            GDict saved = Saved(("fire_r", 0.5, 0.12, 0.17, "c"));
            line.Place(vs, saved, false);
            Assert.That(line.style.left.value.value, Is.Not.EqualTo(640f - WarmUpLine.BOX_W * 0.5f).Within(1f), "it went aside");
            // the phone turned: the camera cutout is on the other side, the buttons move, and so may the line
            HudLayout.Inset = new GVec2(80f, 0f);
            line.Place(vs, saved, false);
            GDict lay = HudLayout.Current(saved);
            var now = new Rect(line.style.left.value.value, line.style.top.value.value, line.style.width.value.value, WarmUpLine.BOX_H);
            Assert.That(Under(now, vs, lay), Is.Null, "clear of them again");
            // the pause page or the results: the top edge
            line.Place(vs, saved, true);
            Assert.That(line.style.top.value.value, Is.EqualTo(WarmUpLine.PAGE_TOP));
            Assert.That(line.style.left.value.value + line.style.width.value.value * 0.5f, Is.EqualTo(640f).Within(0.01f));
            line.Place(vs, saved, false);
            Assert.That(line.style.top.value.value, Is.EqualTo(now.y).Within(0.01f), "and back with the match");
            line.Say("");
            Assert.That(UiLayout.IsVisible(line), Is.False);
        }

        [Test]
        public void ItsWordsFitInLettersAThirdLargerAndItTakesNoTouch()
        {
            using (var window = new GodotWindow(fonts))
            {
                var line = new WarmUpLine();
                window.Root.Add(line);
                foreach (string text in new[] { "SEARCHING 0:42", "SEARCHING 120:00", SearchBehind.STOPPED_TEXT })
                    foreach (bool page in new[] { false, true })
                    {
                        line.Say(text);
                        line.Words.style.fontSize = WarmUpLine.FONT * 1.3f;
                        line.Place(new Vector2(1280f, 720f), null, page);
                        window.LayOut();
                        float wide = line.Words.MeasureTextSize(text, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined).x;
                        Assert.That(wide, Is.GreaterThan(80f), text);
                        Rect plate = line.Words.layout;
                        Assert.That(plate.width, Is.EqualTo(wide + WarmUpLine.PLATE * 2f).Within(1.5f), text + ": on a plate a little wider than it is");
                        Assert.That(plate.width, Is.LessThanOrEqualTo(line.layout.width), text + " fits its box");
                        Assert.That(line.Words.worldBound.center.x, Is.EqualTo(640f).Within(1f), text + ": in the middle");
                    }
                line.Query<VisualElement>().ForEach(e => Assert.That(e.pickingMode, Is.EqualTo(PickingMode.Ignore), e.name));
                Assert.That(window.Root.panel.Pick(line.worldBound.center), Is.Not.SameAs(line).And.Not.SameAs(line.Words));
            }
        }

        [Test]
        public void ItsFrameAllocatesNothing()
        {
            var line = new WarmUpLine();
            var vs = new Vector2(1600f, 720f);
            string text = "SEARCHING 0:42";
            line.Say(text);
            line.Place(vs, null, false);
            QuietFrame.AllocatesNothing(() =>
            {
                line.Say(text);
                line.Place(vs, null, false);
            }, "the line's frame");
        }
    }
}
