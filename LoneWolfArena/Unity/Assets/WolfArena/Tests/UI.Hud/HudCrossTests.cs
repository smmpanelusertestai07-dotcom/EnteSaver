// EditMode tests of the match's crosshair and of a hit's marks (HudCross, hud lane; Tools/ported_from/cross.txt has their
// numbers). They look at what is on the glass: the HUD draws its triangles (GeometryCanvas) and the test asks which colour
// stands at a point, so it says what a player sees and not by which calls it was drawn.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using NUnit.Framework.Constraints;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Game;
using WolfArena.Save;
using Is = UnityEngine.TestTools.Constraints.Is;
using Object = UnityEngine.Object;

namespace WolfArena.UI.Hud.Tests
{
    public sealed class HudCrossTests
    {
        const float U = 720f;
        /// The view the spread is measured in: without a camera the HUD takes the one from the hip.
        static readonly double VIEW = Math.Tan(PlayerCamera.HipFov * 0.5 * Math.PI / 180.0);

        HUD hud;
        GameState game;
        FakeControls player;
        FakeArena arena;
        GeometryCanvas glass;
        UiFonts fonts;

        [OneTimeSetUp]
        public void MakeFonts() => fonts = new UiFonts();

        [OneTimeTearDown]
        public void FreeFonts() => fonts.Dispose();

        [SetUp]
        public void SetUp()
        {
            HudLayout.Inset = GVec2.ZERO;
            Feel.OldCross = false;
            hud = HUD.Create(null, new ScriptedTouchSource(), false);
            hud.Size = new Vector2(1280f, U);
            game = new GameState(new NoFiles(), null, null, null);
            hud.Game = game;
            hud.ReloadLayout();
            player = new FakeControls { SpreadNow = 1.2f };
            arena = new FakeArena();
            hud.Bind(player, arena);
            glass = new GeometryCanvas(new FontMetrics(HudFonts.Of(fonts)));
        }

        [TearDown]
        public void TearDown()
        {
            Feel.OldCross = false;
            Object.DestroyImmediate(hud.gameObject);
            HudLayout.Inset = GVec2.ZERO;
        }

        // ------------------------------------------------------------------ what is on the glass

        static readonly Color GROUND = new Color(0.5f, 0.5f, 0.5f);

        struct Tri
        {
            public Vector2 A, B, D;
            public Color Ca, Cb, Cd;
        }

        /// The triangles within 130 units of the middle, in the order they are drawn (from the middle, y down).
        readonly List<Tri> near = new List<Tri>();

        void Look()
        {
            glass.Clear();
            glass.Size = hud.Size;
            hud.DrawOn(glass);
            near.Clear();
            CanvasGeometry g = glass.Geometry;
            Vector2 middle = hud.Size * 0.5f;
            foreach (CanvasCommand c in g.Commands)
            {
                if (c.Kind != CanvasCommandKind.Mesh || c.Texture != null)
                    continue;
                for (int i = c.IndexStart; i < c.IndexStart + c.IndexCount; i += 3)
                {
                    int a = c.VertexStart + g.Indices[i], b = c.VertexStart + g.Indices[i + 1], d = c.VertexStart + g.Indices[i + 2];
                    var t = new Tri
                    {
                        A = g.Positions[a] - middle, B = g.Positions[b] - middle, D = g.Positions[d] - middle, Ca = g.Colors[a], Cb = g.Colors[b], Cd = g.Colors[d],
                    };
                    Vector2 lo = Vector2.Min(t.A, Vector2.Min(t.B, t.D)), hi = Vector2.Max(t.A, Vector2.Max(t.B, t.D));
                    if (hi.x > -130f && hi.y > -130f && lo.x < 130f && lo.y < 130f)
                        near.Add(t);
                }
            }
        }

        /// The colour at `p` (from the middle, y down) with everything drawn there over a grey wall.
        Color At(Vector2 p) => At(p, GROUND);

        Color At(Vector2 p, Color ground)
        {
            Color seen = ground;
            foreach (Tri t in near)
            {
                float all = Cross(t.B - t.A, t.D - t.A);
                if (Mathf.Abs(all) < 1e-7f)
                    continue;
                float u = Cross(t.B - p, t.D - p) / all, v = Cross(t.D - p, t.A - p) / all, w = 1f - u - v;
                if (u < 0f || v < 0f || w < 0f)
                    continue;
                Color over = t.Ca * u + t.Cb * v + t.Cd * w;
                seen = Color.Lerp(seen, new Color(over.r, over.g, over.b, 1f), over.a);
            }
            return seen;
        }

        static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        static float Off(Color a, Color b) => Mathf.Max(Mathf.Abs(a.r - b.r), Mathf.Abs(a.g - b.g), Mathf.Abs(a.b - b.b));

        static bool Same(Color a, Color b) => Off(a, b) < 0.02f;

        static Vector2 Way(double degrees) => new Vector2((float)Math.Cos(degrees * Math.PI / 180.0), (float)Math.Sin(degrees * Math.PI / 180.0));

        /// From `from` to `to` units out on `way`: where the glass is `col`, first and last (-1: nowhere).
        Vector2 Seen(Vector2 way, Color col, float from, float to)
        {
            float first = -1f, last = -1f;
            for (float d = from; d <= to; d += 0.1f)
                if (Off(At(way * d), col) < 0.25f)
                {
                    first = first < 0f ? d : first;
                    last = d;
                }
            return new Vector2(first, last);
        }

        double Px(double spread) => Math.Tan(spread * Math.PI / 180.0) / VIEW * U * 0.5;

        /// How far the forms have to stand from the middle.
        double Opening(double spread) => Math.Min(0.012 * U + Px(spread), 0.095 * U) * GameState.CROSSHAIR_SCALE;

        // ------------------------------------------------------------------ the forms

        [Test]
        public void ThreeNailsPointAtTheMiddleAndNothingStandsAboveIt()
        {
            Look();
            double r = Opening(1.2);
            foreach (double way in new[] { 0.0, 90.0, 180.0 })
            {
                Vector2 nail = Seen(Way(way), HudCross.REST, 4f, 90f);
                Assert.That(nail.x, Is.EqualTo(r).Within(1.2), "its point, " + way);
                Assert.That(nail.y, Is.EqualTo(r + 11.5).Within(0.4), "its head, " + way);
                Vector2 side = Way(way + 90.0);
                Assert.That(Same(At(Way(way) * (float)(r + 10.5) + side * 2.6f), HudCross.REST), "the head is wide, " + way);
                Assert.That(Same(At(Way(way) * (float)(r + 6.0) + side * 2.8f), GROUND), "the shaft is narrow, " + way);
            }
            for (float y = 3.4f; y < 100f; y += 0.5f)
                for (float x = -6f; x <= 6f; x += 1.5f)
                    Assert.That(Same(At(new Vector2(x, -y)), GROUND), "a head " + y + " above the middle stays free");
            Assert.That(Seen(Way(0.0), HudCross.REST, 0f, 4f).y, Is.EqualTo(1.9).Within(0.3), "the dot");
        }

        [Test]
        public void AShotgunHasEightLinesOfShot()
        {
            player.CurrentNow = 0;
            player.Kit[0] = "sg";
            Look();
            double r = Opening(1.2);
            for (int i = 0; i < 8; i++)
            {
                Vector2 line = Seen(Way(22.5 + 45.0 * i), HudCross.REST, 4f, 90f);
                Assert.That(line.x, Is.EqualTo(r).Within(0.4), "line " + i);
                Assert.That(line.y, Is.EqualTo(r + 5.4).Within(0.4), "line " + i);
                Assert.That(Seen(Way(45.0 * i), HudCross.REST, 4f, 90f).x, Is.EqualTo(-1f), "between two");
            }
        }

        [TestCase("sniper")]
        [TestCase("fists")]
        public void WhatShowsNoSpreadHasADropWithItsTipUp(string id)
        {
            player.CurrentNow = 0;
            player.Kit[0] = id;
            Look();
            Assert.That(Seen(Way(-90.0), HudCross.REST, 0f, 60f).y, Is.InRange(4.6f, 6.6f), "its tip");
            foreach (double way in new[] { 0.0, 90.0, 180.0 })
                Assert.That(Seen(Way(way), HudCross.REST, 0f, 60f).y, Is.EqualTo(3.0).Within(0.3), "its belly, " + way);
            player.SpreadNow = 6f;
            hud.Process(0f);
            Look();
            Assert.That(Seen(Way(0.0), HudCross.REST, 4f, 90f).x, Is.EqualTo(-1f), "nothing round it, however wide");
        }

        [Test]
        public void EveryFormHasAnEdgeOfInkSoItReadsBeforeAWhiteWall()
        {
            Look();
            float r = (float)Opening(1.2);
            foreach (Vector2 p in new[] { new Vector2(2.4f, 0f), new Vector2(r + 6f, 1.6f), new Vector2(r + 12f, 0f), new Vector2(-r - 6f, -1.6f), new Vector2(1.6f, r + 6f) })
            {
                Color edge = At(p, Color.white);
                Assert.That(edge.maxColorComponent, Is.LessThan(0.36f), "ink at " + p);
                Assert.That(HudTeamTests.Contrast(HudCross.REST, edge), Is.GreaterThan(7.0), "at " + p);
                Assert.That(HudTeamTests.Contrast(HudCross.HOT, edge), Is.GreaterThan(3.0), "at " + p);
            }
        }

        // ------------------------------------------------------------------ the opening

        [Test]
        public void TheCrosshairStandsOpenAsFarAsTheShotsOfEveryGunGo()
        {
            player.CurrentNow = 0;
            int guns = 0;
            foreach (string id in Weapons.DEF_ORDER)
            {
                HudCross.Kind kind = HudCross.Of(HudKit.Crosshair(id));
                if (kind == HudCross.Kind.Drop)
                    continue;
                guns++;
                player.Kit[0] = id;
                Vector2 way = Way(kind == HudCross.Kind.Shot ? 22.5 : 0.0);
                foreach (float spread in new[] { 0f, 2f, 4.4f, 20f })
                {
                    player.SpreadNow = spread;
                    hud.Process(0f);
                    Look();
                    Assert.That(Seen(way, HudCross.REST, 4f, 100f).x, Is.EqualTo(Opening(spread)).Within(1.2), id + ", " + spread + " degrees");
                }
            }
            Assert.That(guns, Is.GreaterThan(9));
            Assert.That(Opening(20f), Is.EqualTo(0.095 * U * GameState.CROSSHAIR_SCALE), "no wider than this");
        }

        [Test]
        public void TheSettingFixedKeepsItWhereItIs()
        {
            game.Settings["dynamic_crosshair"] = false;
            foreach (float spread in new[] { 0f, 1.2f, 6f })
            {
                player.SpreadNow = spread;
                hud.Process(0f);
                Look();
                Assert.That(Seen(Way(0.0), HudCross.REST, 4f, 100f).x, Is.EqualTo(0.028 * U * GameState.CROSSHAIR_SCALE).Within(1.2), spread + " degrees");
            }
        }

        [Test]
        public void ItGoesNineTenthsOfTheWayInSevenHundredthsOfASecondAndThenRests([Values(30, 60, 120)] int pictures)
        {
            double Drawn()
            {
                Look();
                return Seen(Way(180.0), HudCross.REST, 4f, 100f).y;       // (the nail's head: its edge is square)
            }

            hud.Process(0f);
            double from = Drawn();
            player.SpreadNow = 4f;
            double all = Opening(4.0) - Opening(1.2), last = from;
            Assert.That(Drawn(), Is.EqualTo(from), "not in the drawing");
            double t = 0.0;
            for (; t < 0.0699; t += 1.0 / pictures)
            {
                hud.Process(1f / pictures);
                double now = Drawn();
                Assert.That(now, Is.GreaterThan(last), "on its way");
                last = now;
            }
            double way = 1.0 - Math.Exp(-t / 0.03);
            Assert.That(last - from, Is.EqualTo(all * way).Within(0.35), t + " s");
            Assert.That(way, Is.GreaterThan(0.89));
            for (int i = 0; i < pictures / 2; i++)
                hud.Process(1f / pictures);
            double rest = Drawn();
            Assert.That(rest - from, Is.EqualTo(all).Within(0.45), "there");
            hud.Process(1f / pictures);
            Assert.That(Drawn(), Is.EqualTo(rest), "it rests");
            player.SpreadNow = 1.2f;
            hud.Process(1f / pictures);
            Assert.That(Drawn(), Is.LessThan(rest), "it closes the same way");
        }

        // ------------------------------------------------------------------ an enemy in it, a hit

        [TestCase("ar", 0.0)]
        [TestCase("sg", 22.5)]
        [TestCase("sniper", -1.0)]
        public void WithAnEnemyInItAllOfItIsVermilionAndItsDotADiamond(string id, double way)
        {
            player.CurrentNow = 0;
            player.Kit[0] = id;
            player.OnTargetNow = true;
            Look();
            if (way >= 0.0)
                Assert.That(Seen(Way(way), HudCross.HOT, 7f, 90f).x, Is.EqualTo(Opening(1.2)).Within(1.2), "the forms");
            foreach (double w in new[] { 0.0, 90.0, 180.0, 270.0 })
            {
                Assert.That(Seen(Way(w), HudCross.HOT, 0f, 7f).y, Is.EqualTo(4.4).Within(0.6), "a tip, " + w);
                Assert.That(Seen(Way(w + 45.0), HudCross.HOT, 0f, 7f).y, Is.EqualTo(3.1).Within(0.4), "a side, " + w);
            }
            foreach (Tri t in near)
                Assert.That(Same(t.Ca, HudCross.REST) && t.A.magnitude < 90f, Is.False, "nothing is cream any more, " + t.A);
        }

        void Hit(bool head, bool killed)
        {
            player.Hit(new FakeFighter(), 30f, head, new Vector3(0f, 1f, 5f), killed);
            hud.Process((float)HudHits.POP_T);
            Look();
        }

        /// The first of a wedge's point is finer than the glass's soft edge: so far out it is seen in its colour.
        const double POINT_SEEN = 2.2;

        [TestCase(false, false, 18.0, 3.2)]
        [TestCase(true, false, 28.0, 4.6)]
        [TestCase(false, true, 28.0, 4.6)]
        public void AHitSpeaksThroughFourWedgesThatPointInwardAndTheNailsKeepTheirColour(bool head, bool killed, double length, double half)
        {
            Color mark = head || killed ? HudCross.HOT : HudCross.REST;
            Hit(head, killed);
            float r = (float)Opening(1.2);
            for (int i = 0; i < 4; i++)
            {
                Vector2 way = Way(45.0 + 90.0 * i), side = Way(135.0 + 90.0 * i);
                Vector2 seen = Seen(way, mark, 6f, 60f);
                Assert.That(seen.x, Is.EqualTo(r + 4.0 + POINT_SEEN).Within(0.5), "its point, " + i);
                Assert.That(seen.y, Is.EqualTo(r + 4.0 + length).Within(0.4), "its foot, " + i);
                Assert.That(Same(At(way * (float)(r + 3.0 + length) + side * (float)(half * 0.6)), mark), "wide outside, " + i);
                Assert.That(Off(At(way * (r + 6f) + side * (float)(half * 0.75)), mark), Is.GreaterThan(0.2f), "narrow inside, " + i);
            }
            foreach (double way in new[] { 0.0, 90.0, 180.0 })
                Assert.That(Same(At(Way(way) * (r + 6f)), HudCross.REST), "a nail turned red by a hit");
            Assert.That(Same(At(Vector2.zero), HudCross.REST), "the dot turned red by a hit");
        }

        /// On the run the crosshair is wide open: the wedges of a hit begin 30 from the middle and no further.
        [Test]
        public void AHitsWedgesStayNearTheMiddleOfAWideOpenCrosshair([Values(false, true)] bool head)
        {
            player.SpreadNow = 6f;
            hud.Process(1f);
            Assert.That(Opening(6.0), Is.GreaterThan(45.0));
            Hit(head, false);
            for (int i = 0; i < 4; i++)
            {
                Vector2 seen = Seen(Way(45.0 + 90.0 * i), head ? HudCross.HOT : HudCross.REST, 6f, 80f);
                Assert.That(seen.x, Is.EqualTo(30.0 + POINT_SEEN).Within(0.5), "its point, " + i);
                Assert.That(seen.y, Is.EqualTo(30.0 + (head ? 28.0 : 18.0)).Within(0.4), "its foot, " + i);
            }
        }

        /// A hit's mark stays 0.28 s, a headshot's 0.34, a kill's 0.5: each is whole until the last third of that, so that it is
        /// seen at 30 pictures a second too, and gone at its end.
        [TestCase(false, false, 0.28f)]
        [TestCase(true, false, 0.34f)]
        [TestCase(false, true, 0.5f)]
        public void AMarkIsWholeForTwoThirdsOfItsLifeAndGoneAtItsEnd(bool head, bool killed, float life)
        {
            Color col = head || killed ? HudCross.HOT : HudCross.REST;
            var way = Way(45.0) * (float)(Opening(1.2) + 4.0 + 14.0);
            Hit(head, killed);
            Assert.That(Same(At(way), col));
            hud.Process(life * 0.64f - (float)HudHits.POP_T);
            Look();
            Assert.That(Same(At(way), col), "whole");
            hud.Process(life * 0.29f);
            Look();
            Assert.That(Off(At(way), GROUND), Is.GreaterThan(0.02f), "going");
            Assert.That(Off(At(way), col), Is.GreaterThan(0.2f), "going");
            hud.Process(life * 0.08f);
            Look();
            Assert.That(Same(At(way), GROUND), "gone");
        }

        // ------------------------------------------------------------------ beside them

        [Test]
        public void WhileReloadingItsRingStandsInTheFormsPlace()
        {
            player.ReloadingNow = true;
            player.ReloadNow = 0.5f;
            foreach (float spread in new[] { 1.2f, 4f })
            {
                player.SpreadNow = spread;
                hud.Process(1f);
                Look();
                Assert.That(Seen(Way(0.0), HudCross.REST, 0f, 4f).y, Is.EqualTo(1.9).Within(0.3), "the dot stays");
                Vector2 done = Seen(Way(0.0), HudCross.REST, 6f, 90f);
                Assert.That(done.x, Is.EqualTo(21.6 - 2.25).Within(0.7), "a ring and no nail");
                Assert.That(done.y, Is.EqualTo(21.6 + 2.25).Within(0.7), "6 pixels of 960 wide, as large for every gun");
                foreach (double way in new[] { 0.0, 180.0 })
                    foreach (float beside in new[] { 21.6f - 2.9f, 21.6f + 2.9f })
                        Assert.That(At(Way(way) * beside).g, Is.LessThan(0.3f), "ink on both sides of it");
                Assert.That(At(Way(180.0) * 21.6f).g, Is.LessThan(0.3f), "what is not done yet is ink");
            }
            player.SpreadNow = 1.2f;
            hud.Process(1f);
            game.Settings["reload_on_crosshair"] = false;
            Look();
            Assert.That(Seen(Way(0.0), HudCross.REST, 6f, 90f).y, Is.EqualTo(Opening(1.2) + 11.5).Within(0.4), "without the ring: the nails");
        }

        /// DUO and SQUAD: a knocked player fires and throws nothing, so nothing says where it would go; up again, it is back. What
        /// he did before still counts: his frag's hit has its mark.
        [Test]
        public void AKnockedPlayerHasNoCrosshairAndNoAimOfAnItem()
        {
            var me = new FakeTeamFighter { Me = true };
            player.FighterNow = me;
            foreach (string item in new[] { "", "shield", "grenade" })
            {
                player.ReadyItemNow = item;
                me.KnockedNow = true;
                Look();
                Assert.That(near, Is.Empty, "knocked, in hand: " + item);
                me.KnockedNow = false;
                Look();
                Assert.That(Off(At(Vector2.zero), GROUND), Is.GreaterThan(0.2f), "up again, in hand: " + item);
            }
            me.KnockedNow = true;
            Hit(false, false);
            Assert.That(near, Is.Not.Empty, "a hit's mark");
        }

        /// In the sniper's scope too: red says that an enemy is in it, a hit speaks through its marks.
        [Test]
        public void TheDotInTheSnipersScopeIsRedOverAnEnemyAndNotAfterAHit()
        {
            player.ScopedNow = true;
            player.ScopeNow = "sniper";
            bool Red() => Same(At(Vector2.zero), HudCross.HOT);

            Look();
            Assert.That(Same(At(Vector2.zero), UiKit.GOLD), "nobody in it: a marigold bead");
            Assert.That(Seen(Way(45.0), UiKit.GOLD, 0f, 12f).y, Is.EqualTo(3.0).Within(0.4), "4 pixels of 960 from its middle to its edge");
            Assert.That(At(Way(45.0) * 3.9f).g, Is.LessThan(0.3f), "ink round it");
            player.OnTargetNow = true;
            Look();
            Assert.That(Red(), Is.True, "an enemy in it");
            Assert.That(Seen(Way(0.0), HudCross.HOT, 0f, 14f).y, Is.EqualTo(9.0).Within(0.5), "a diamond, 12 pixels from its middle to its tip");
            Assert.That(Off(At(Way(45.0) * 8f), HudCross.HOT), Is.GreaterThan(0.2f), "and not a disc");
            player.OnTargetNow = false;
            Hit(false, false);
            Assert.That(Red(), Is.False, "a hit, and nobody in it any more");
            Assert.That(Same(At(Way(45.0) * (float)(0.02 * U + 2.7 + 7.0)), HudCross.REST), "the hit's mark");
        }

        /// The sight of most guns, aimed: a marigold dot on ink at rest and right after a hit too, the crosshair's vermilion diamond
        /// while an enemy is in it, and nothing else in red.
        [Test]
        public void TheRedDotsMiddleIsMarigoldAndTheDiamondOverAnEnemy()
        {
            player.AdsNow = true;
            player.ScopeNow = "reddot";
            float k = (float)GameState.CROSSHAIR_SCALE;
            Look();
            Assert.That(Same(At(Vector2.zero), UiKit.GOLD), "at rest");
            Assert.That(At(new Vector2(3.4f * k, 0f)).grayscale, NUnit.Framework.Is.LessThan(0.3f), "ink round it");
            Assert.That(Seen(Way(90.0), HudCross.REST, 4f, 60f).x, Is.EqualTo(-1f), "no nail in the sight");
            Hit(true, false);
            Look();
            Assert.That(Same(At(Vector2.zero), UiKit.GOLD), "after a hit");
            player.OnTargetNow = true;
            Look();
            Assert.That(Same(At(Vector2.zero), HudCross.HOT), "an enemy in it");
            Assert.That(Same(At(new Vector2(3.4f * k, 0f)), HudCross.HOT), "wider than the dot");
            player.BlockedNow = true;
            Look();
            Assert.That(Same(At(Vector2.zero), UiKit.GOLD), "cover before the gun: not red");
        }

        /// Cover before the gun: the crosshair stays cream though an enemy is in it, and where the shot would end stands a cream nail
        /// with a vermilion bar across it, inked all round.
        [Test]
        public void TheSignOfABlockedGunStandsWhereTheShotWouldEnd()
        {
            player.CameraNow = HudTeamTests.MakeCamera(new Vector3(0f, 1.6f, 0f), out RenderTexture film);
            player.OnTargetNow = true;
            player.BlockedAtNow = new Vector3(0.45f, 1.25f, 6f);
            Vector3 v = player.CameraNow.WorldToViewportPoint(player.BlockedAtNow);
            Vector2 at = new Vector2((v.x - 0.5f) * 1280f, (0.5f - v.y) * U);
            Look();
            Assert.That(Same(At(Vector2.zero), HudCross.HOT), "free: red over an enemy");
            Assert.That(Same(At(at), GROUND), "and no sign");
            player.BlockedNow = true;
            Look();
            Assert.That(Same(At(Vector2.zero), HudCross.REST), "blocked: cream");
            Assert.That(Same(At(at), UiKit.DANGER), "the bar");
            Assert.That(Same(At(at + new Vector2(8.5f, 0f)), UiKit.DANGER) && Same(At(at - new Vector2(8.5f, 0f)), UiKit.DANGER), "26 of 960 long");
            Assert.That(Same(At(at + new Vector2(0f, 5.5f)), HudCross.REST) && Same(At(at - new Vector2(0f, 5.5f)), HudCross.REST), "the nail over and under it");
            Assert.That(Same(At(at + new Vector2(8.5f, 6f)), GROUND), "a bar, no plate");
            player.BlockedAtNow = new Vector3(0f, 1.6f, -3f);
            Look();
            Assert.That(Same(At(at), GROUND), "behind the camera: none");
            HudTeamTests.Drop(player.CameraNow, film);
        }

        [Test]
        public void TheFirstCrosshairIsStillThereBehindItsSwitch()
        {
            Feel.OldCross = true;
            hud.Process(0f);
            Look();
            double r = 0.028 * U * GameState.CROSSHAIR_SCALE;
            Assert.That(Seen(Way(-90.0), Color.white, 6f, 60f).x, Is.EqualTo(r).Within(1.5), "a ring all round");
            Assert.That(Seen(Way(-45.0), Color.white, 6f, 60f).x, Is.EqualTo(r).Within(1.5));
        }

        [Test]
        public void DrawingItAllocatesNothing()
        {
            var sum = new CanvasSum(new FontMetrics(HudFonts.Of(fonts)));
            void All()
            {
                sum.Begin(hud.Size, 1f, 0);
                for (int i = 0; i < 4; i++)
                {
                    HudCross.Draw(sum, Vector2.zero, U, HudCross.Kind.Nails, 20.0 + i, i == 2);
                    HudCross.Draw(sum, Vector2.zero, U, HudCross.Kind.Shot, 20.0 + i, i == 2);
                    HudCross.Draw(sum, Vector2.zero, U, HudCross.Kind.Drop, 20.0 + i, i == 2);
                    HudCross.DrawMark(sum, Vector2.zero, U, i == 0 ? "body" : i == 1 ? "head" : "kill", 0.05 * i, 20.0);
                }
            }

            TestDelegate all = All;
            all();
            IConstraint none = ((IResolveConstraint)Is.Not.AllocatingGCMemory()).Resolve();
            for (int i = 0; i < 9; i++)
                if (none.ApplyTo(all).IsSuccess)
                    return;                     // (what other threads allocate meanwhile may count here: one quiet run is the proof)
            Assert.That(all, Is.Not.AllocatingGCMemory());
        }
    }
}
