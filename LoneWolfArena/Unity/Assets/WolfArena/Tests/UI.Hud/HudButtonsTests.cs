// HUD, what a round button says (HUD.Draw.cs, HUD.Touch.cs, HudDraw.Ground): dark glass with a white sign, a sign that is yellow under the
// thumb and while the button is on, and a paler one where there is nothing to do now. Scripted fingers on a 1280 x 720 canvas with the
// default layout, as HudTouchTests; the colours are measured as they are drawn, over the palest floor.
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Save;

namespace WolfArena.UI.Hud.Tests
{
    public sealed class HudButtonsTests
    {
        static readonly CanvasSpace Space = new CanvasSpace(1f, 720f);
        static readonly GVec2 Vs = new GVec2(1280f, 720f);
        const float Frame60 = 1f / 60f;

        /// Half an em a letter: widths without fonts.
        sealed class HalfEm : ITextMetrics
        {
            public float StringWidth(string fontKind, string text, int fontSize) => 0.5f * fontSize * text.Length;
            public float Ascent(string fontKind, int fontSize) => 0.75f * fontSize;
            public float Descent(string fontKind, int fontSize) => 0.25f * fontSize;
        }

        /// The player's own body: on the floor or off it.
        sealed class Body : IFighterView, IHudFighterView
        {
            public bool Up;
            public float Rise;
            public string DisplayName => "P1";
            public bool IsPlayer => true;
            public bool Alive => true;
            public float Hp => 200f;
            public int Team => 0;
            public string PlayerId => "";
            public Vector3 Position => Vector3.zero;
            public float DrawnYawGodot => 0f;
            public float HpMax => 200f;
            public bool Healing => false;
            public float HealLeft => 0f;
            public Vector3 HeadPosition => Vector3.up * 1.6f;
            public Vector3 ChestPosition => Vector3.up * 1.3f;
            public float AimYawGodot => 0f;
            public Vector3 Velocity => new Vector3(0f, Rise, 0f);
            public bool InAir => Up;
        }

        ScriptedTouchSource source;
        HUD hud;
        FakeControls player;
        Body body;

        [SetUp]
        public void SetUp()
        {
            HudLayout.Inset = GVec2.ZERO;
            source = new ScriptedTouchSource();
            hud = HUD.Create(null, source, false);
            hud.Size = new Vector2(1280f, 720f);
            hud.Game = new GameState(new NoFiles(), null, null, null);
            hud.ReloadLayout();
            body = new Body();
            player = new FakeControls { FighterNow = body };
            hud.Bind(player, new FakeArena());
            Frame();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(hud.gameObject);
            HudLayout.Inset = GVec2.ZERO;
        }

        void Frame(float delta = Frame60)
        {
            hud.PollTouches(Space);
            hud.Process(delta);
        }

        GDict Widget(string id) => (GDict)hud.Layout[id];
        double Radius(string id) => HudLayout.Radius(Widget(id), Vs);
        float Solid(string id) => (float)GV.Float(Widget(id)["o"]);

        Vector2 Middle(string id)
        {
            GVec2 c = HudLayout.Center(Widget(id), Vs);
            return new Vector2(c.x, c.y);
        }

        void Down(string id, int finger = 0)
        {
            source.Down(finger, Space.ToScreen(Middle(id)));
            Frame();
        }

        void Up(int finger = 0)
        {
            source.Up(finger);
            Frame();
        }

        // ------------------------------------------------------------------ what is drawn on a button

        List<CanvasCall> All()
        {
            var ci = new RecordingCanvas(new HalfEm());
            hud.DrawOn(ci);
            return ci.Calls;
        }

        static bool Same(Color a, Color b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) < 0.01f;

        List<CanvasCall> Discs(string id) =>
            All().FindAll(c => c.Op == "draw_circle" && Vector2.Distance((Vector2)c["position"], Middle(id)) < 0.5f && (float)c["radius"] > Radius(id) * 0.5);

        List<CanvasCall> Arcs(string id) => All().FindAll(c => c.Op == "draw_arc" && Vector2.Distance((Vector2)c["center"], Middle(id)) < 0.5f);

        CanvasCall Sign(string id) =>
            All().Find(c => c.Op == "draw_texture_rect" && Vector2.Distance(((Rect)c["rect"]).center, Middle(id)) < Radius(id) * 0.25);

        Color Ink(string id) => (Color)Sign(id)["modulate"];

        bool Yellow(string id) => Same(Ink(id), HudDraw.ON_INK);

        /// What a button is drawn on: its discs and everything round them.
        string Ground(string id) => string.Join("\n", Discs(id).Concat(Arcs(id)).Select(c => c.ToString()));

        // ------------------------------------------------------------------ a press

        /// At once a yellow sign, for a tenth of a second at least; the glass under it stays as it was, and so does the sign's size.
        [TestCase("swap")]
        [TestCase("jump")]
        [TestCase("medkit")]
        public void UnderTheThumbTheSignIsYellow(string id)
        {
            player.HpNow = 90f;
            string rest = Ground(id);
            var size = (Rect)Sign(id)["rect"];
            Assert.That(Yellow(id), Is.False);
            source.Down(0, Space.ToScreen(Middle(id)));
            hud.PollTouches(Space);
            Assert.That(Yellow(id), Is.True, "at once");
            Assert.That(Ink(id).a, Is.EqualTo(Solid(id)).Within(0.001f));
            Assert.That(Ground(id), Is.EqualTo(rest), "nothing else changes");
            Assert.That((Rect)Sign(id)["rect"], Is.EqualTo(size));
            source.Up(0);
            hud.PollTouches(Space);
            double back = -1.0;
            for (int i = 1; i <= 30 && back < 0.0; i++)
            {
                hud.Process(0.01f);
                if (!Yellow(id))
                    back = i * 0.01;
            }
            Assert.That(back, Is.InRange(0.099, 0.13));
            Assert.That(Ground(id), Is.EqualTo(rest));
        }

        /// FIRE grows under the thumb and keeps its colours; its band and its dots stay where they are.
        [Test]
        public void FireGrowsAndKeepsItsColours()
        {
            float rest = Discs("fire_r").Max(k => (float)k["radius"]);
            Color ink = Ink("fire_r");
            CanvasCall Dots() => All().FindLast(c => c.Op == "draw_multiline" && ((IReadOnlyList<Vector2>)c["points"]).Count == 112);
            string dots = Dots().ToString();
            Down("fire_r");
            for (int i = 0; i < 12; i++)
                Frame();
            Assert.That(Ink("fire_r"), Is.EqualTo(ink));
            Assert.That(Discs("fire_r").Max(k => (float)k["radius"]) / rest, Is.EqualTo(1.22f).Within(0.01f));
            Assert.That(Dots().ToString(), Is.EqualTo(dots));
        }

        /// A press that does nothing is not answered: the sign stays as it was.
        [TestCase("reload", "the magazine is full")]
        [TestCase("medkit", "none left")]
        [TestCase("wall", "none left")]
        [TestCase("grenade", "none left")]
        [TestCase("fire_r", "before the round")]
        public void APressThatDoesNothingIsNotAnswered(string id, string why)
        {
            if (why == "none left")
                player.MedkitsNow = player.ShieldsNow = player.GrenadesNow = 0;
            player.HoldFireNow = why == "before the round";
            Frame();
            string rest = Ground(id);
            Color ink = Ink(id);
            source.Down(0, Space.ToScreen(Middle(id)));
            hud.PollTouches(Space);
            Assert.That(Ink(id), Is.EqualTo(ink), why);
            Assert.That(Ground(id), Is.EqualTo(rest), why);
        }

        // ------------------------------------------------------------------ on

        /// What he is in, or has in hand, has a yellow sign; the glass, its rings and its count stay as they are.
        [TestCase("crouch")]
        [TestCase("prone")]
        [TestCase("scope")]
        [TestCase("wall")]
        [TestCase("grenade")]
        [TestCase("jump")]
        public void WhatIsOnHasAYellowSignAndNothingElse(string id)
        {
            string rest = Ground(id);
            List<string> Words() => All().FindAll(c => c.Op == "draw_string" && ((Vector2)c["pos"] - Middle(id)).magnitude < Radius(id) * 1.2f)
                .Select(c => c.ToString()).ToList();
            List<string> words = id == "scope" || id == "wall" || id == "grenade" ? Words() : null;
            Assert.That(Yellow(id), Is.False, "off");
            player.StanceNow = id == "crouch" ? HudPlayer.CROUCH : id == "prone" ? HudPlayer.PRONE : HudPlayer.STAND;
            player.AdsNow = id == "scope";
            body.Up = id == "jump";
            body.Rise = 4.9f;
            if (id == "wall" || id == "grenade")
                player.ReadyItemNow = id;
            Frame();
            Assert.That(Yellow(id), Is.True);
            Assert.That(Ground(id), Is.EqualTo(rest));
            if (words != null)
                Assert.That(Words(), Is.EqualTo(words), "its count, or what it magnifies, stays white");
        }

        /// JUMP is on from the take-off to the landing, not when he steps off an edge.
        [Test]
        public void JumpIsOnFromTheTakeOffToTheLanding()
        {
            bool On(bool up, float rise)
            {
                body.Up = up;
                body.Rise = rise;
                Frame();
                return Yellow("jump");
            }
            Assert.That(On(false, 0f), Is.False, "on the floor");
            Assert.That(On(true, 4.6f), Is.True, "he took off");
            Assert.That(On(true, 0.2f), Is.True, "at the top");
            Assert.That(On(true, -5f), Is.True, "on his way down");
            Assert.That(On(false, 0f), Is.False, "landed");
            Assert.That(On(true, -0.3f), Is.False, "a step off an edge");
            Assert.That(On(true, -6f), Is.False);
            Assert.That(On(false, 0f), Is.False);
            Assert.That(On(true, 4.6f), Is.True);
            player.AliveNow = false;
            Frame();
            player.AliveNow = true;
            Assert.That(On(true, -2f), Is.False, "out of the round and in again: no jump of his");
        }

        /// RUN is on while he runs by himself; a run that the stick asks for shows at the stick.
        [Test]
        public void RunIsYellowWhileHeRunsByHimself()
        {
            player.SprintingNow = true;
            Frame();
            Assert.That(Yellow("sprint"), Is.False, "the stick's run");
            Down("sprint");
            Up();
            for (int i = 0; i < 20; i++)
                Frame();
            Assert.That(Yellow("sprint"), Is.True, "RUN was tapped");
        }

        // ------------------------------------------------------------------ what it stands on

        /// One flat black disc and a dark hairline: no rim, no ring, no plate.
        [TestCase("jump")]
        [TestCase("crouch")]
        [TestCase("prone")]
        [TestCase("sprint")]
        [TestCase("scope")]
        [TestCase("reload")]
        [TestCase("settings")]
        public void AButtonIsOneDarkDisc(string id)
        {
            player.AmmoNow = 5;
            Frame();
            CanvasCall disc = Discs(id).Single();
            Assert.That(Same((Color)disc["color"], Color.black), disc.ToString());
            Assert.That((float)disc["radius"], Is.EqualTo((float)Radius(id)).Within(0.01f));
            List<CanvasCall> rims = Arcs(id).FindAll(k => (float)k["radius"] > Radius(id) * 0.9);
            Assert.That(rims.Count, Is.EqualTo(1), "the hairline");
            Assert.That(Same((Color)rims[0]["color"], Color.black));
        }

        /// A medkit's and a frag's: a faint ring, its left quarter bright.
        [TestCase("medkit")]
        [TestCase("grenade")]
        public void AnItemHasAFaintRingAndABrightQuarter(string id)
        {
            List<CanvasCall> white = Arcs(id).FindAll(k => Same((Color)k["color"], Color.white));
            Assert.That(white.Count, Is.EqualTo(2));
            Assert.That(((Color)white[0]["color"]).a, Is.LessThan(0.4f * Solid(id)));
            Assert.That((float)white[0]["end_angle"] - (float)white[0]["start_angle"], Is.EqualTo(Mathf.PI * 2f).Within(0.001f), "all round");
            float a = (float)white[1]["start_angle"], b = (float)white[1]["end_angle"];
            Assert.That(((Color)white[1]["color"]).a, Is.GreaterThan(0.9f * Solid(id)));
            Assert.That((b - a) * Mathf.Rad2Deg, Is.EqualTo(82f).Within(0.5f));
            Assert.That((a + b) * 0.5f, Is.EqualTo(Mathf.PI).Within(0.01f), "at the left");
        }

        /// The wall's: a darker disc inside the glass, and four small marks between the two that point outwards.
        [Test]
        public void TheWallHasADiscInItsDisc()
        {
            List<CanvasCall> discs = Discs("wall");
            Assert.That(discs.Count, Is.EqualTo(2));
            float r = (float)Radius("wall"), inner = (float)discs[1]["radius"];
            Assert.That(inner / r, Is.EqualTo(0.78f).Within(0.01f));
            List<CanvasCall> marks = All().FindAll(c => c.Op == "draw_colored_polygon" && ((Vector2[])c["points"]).Length == 3
                && Vector2.Distance(((Vector2[])c["points"])[0], Middle("wall")) < r);
            Assert.That(marks.Count, Is.EqualTo(4));
            foreach (CanvasCall m in marks)
            {
                float[] far = ((Vector2[])m["points"]).Select(q => Vector2.Distance(q, Middle("wall"))).ToArray();
                Assert.That(far.Min(), Is.GreaterThan(inner));
                Assert.That(far.Max(), Is.LessThan(r).And.EqualTo(far[0]), "its point is outside");
            }
            Assert.That(Arcs("wall").Exists(k => Same((Color)k["color"], Color.white)), Is.False, "no ring");
        }

        // ------------------------------------------------------------------ nothing to do now

        /// None left: a paler sign and a red 0 where the count was.
        [TestCase("medkit")]
        [TestCase("wall")]
        [TestCase("grenade")]
        public void NoneLeftIsAPaleSignAndARedNought(string id)
        {
            float r = (float)Radius(id), o = Solid(id);
            CanvasCall Number() => All().Find(c => c.Op == "draw_string" && ((Vector2)c["pos"] - Middle(id)).magnitude < r * 1.2f
                && ((string)c["text"]).All(char.IsDigit));
            Assert.That(Same((Color)Number()["modulate"], Color.white));
            player.MedkitsNow = player.ShieldsNow = player.GrenadesNow = 0;
            Frame();
            CanvasCall none = Number();
            Assert.That((string)none["text"], Is.EqualTo("0"));
            Assert.That(((Color)none["modulate"]).g, Is.LessThan(0.5f), "red");
            Assert.That(Ink(id).a, Is.EqualTo((float)HUD.OFF_GLYPH * o).Within(0.001f));
            Assert.That(All().Exists(c => c.Op == "draw_line" && Vector2.Distance(((Vector2)c["from"] + (Vector2)c["to"]) * 0.5f, Middle(id)) < 0.5f), Is.False,
                "nothing through it");
            if (id != "medkit")
                return;
            player.HealingNow = true;                           // the last one is under way: not gone yet
            Frame();
            Assert.That(Yellow(id), Is.True);
        }

        // ------------------------------------------------------------------ how plain it is to see

        static readonly Color Floor = new Color(155f / 255f, 146f / 255f, 131f / 255f);

        static double Contrast(Color a, Color b)
        {
            double x = 0.2126 * a.r + 0.7152 * a.g + 0.0722 * a.b + 0.05, y = 0.2126 * b.r + 0.7152 * b.g + 0.0722 * b.b + 0.05;
            return System.Math.Max(x, y) / System.Math.Min(x, y);
        }

        static Color Over(Color ground, Color paint) => Color.Lerp(ground, UiColor.WithAlpha(paint, 1f).linear, paint.a);

        /// The button's middle over the palest floor, in linear light as a match is drawn, and its sign on that.
        (Color disc, Color sign) Seen(string id)
        {
            Color disc = Discs(id).Aggregate(Floor.linear, (under, c) => Over(under, (Color)c["color"]));
            return (disc, Over(disc, Ink(id)));
        }

        /// The floor keeps three quarters of its brightness under a button, half of it under FIRE, and a sign reads on both, white and yellow.
        [Test]
        public void TheGlassLetsTheFloorThroughAndTheSignReads()
        {
            foreach ((string id, float least, float most) in new[] { ("jump", 0.7f, 0.8f), ("scope", 0.7f, 0.8f), ("fire_r", 0.5f, 0.58f), ("wall", 0.55f, 0.62f) })
            {
                (Color disc, Color sign) = Seen(id);
                Assert.That(disc.gamma.grayscale / Floor.grayscale, Is.InRange(least, most), id);
                Assert.That(Contrast(sign, disc), Is.GreaterThanOrEqualTo(4.5), id);
            }
            player.StanceNow = HudPlayer.CROUCH;
            Frame();
            (Color under, Color yellow) = Seen("crouch");
            Assert.That(Contrast(yellow, under), Is.GreaterThanOrEqualTo(3.5), "a yellow one");
        }

        [Test]
        public void WhatWorksStandsOutTwiceAsMuchAsWhatDoesNot()
        {
            foreach (string id in new[] { "medkit", "wall", "grenade" })
            {
                player.MedkitsNow = player.ShieldsNow = player.GrenadesNow = 1;
                Frame();
                (Color disc, Color sign) = Seen(id);
                double works = Contrast(sign, disc);
                player.MedkitsNow = player.ShieldsNow = player.GrenadesNow = 0;
                Frame();
                (disc, sign) = Seen(id);
                double none = Contrast(sign, disc);
                Assert.That(none, Is.GreaterThanOrEqualTo(2.0), id + ": still plain to see");
                Assert.That(works / none, Is.GreaterThanOrEqualTo(2.0), id + ": " + works + " against " + none);
            }
        }
    }
}
