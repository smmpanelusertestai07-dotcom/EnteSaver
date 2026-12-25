// HUD, what a round button says (HUD.Draw.cs, HUD.Touch.cs, HudDraw.Ground): a press under the thumb and its way back to rest, a press that
// did nothing, what is on, and what has nothing to do now. Scripted fingers on a 1280 x 720 canvas with the default layout, as
// HudTouchTests; the colours are measured as they are drawn, over the palest floor.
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

        List<CanvasCall> Discs(string id) =>
            All().FindAll(c => c.Op == "draw_circle" && Vector2.Distance((Vector2)c["position"], Middle(id)) < 0.5f && (float)c["radius"] > Radius(id) * 0.5);

        List<CanvasCall> Arcs(string id) => All().FindAll(c => c.Op == "draw_arc" && Vector2.Distance((Vector2)c["center"], Middle(id)) < 0.5f);

        CanvasCall Sign(string id) =>
            All().Find(c => c.Op == "draw_texture_rect" && Vector2.Distance(((Rect)c["rect"]).center, Middle(id)) < Radius(id) * 0.25);

        static bool Same(Color a, Color b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) < 0.01f;

        /// How strong the cream disc of a press is, of the button's own strength (0: none).
        float Cream(string id)
        {
            CanvasCall c = Discs(id).Find(k => Same((Color)k["color"], UiKit.TEXT));
            return c == null ? 0f : ((Color)c["color"]).a / Solid(id);
        }

        /// The ring outside the disc of a press; null: none.
        CanvasCall Outer(string id, double grown = 1.0) =>
            Arcs(id).Find(k => Mathf.Abs((float)k["radius"] - (float)(Radius(id) * grown + 6.0 + 2.25 * 0.5)) < 0.01f && Mathf.Abs((float)k["width"] - 2.25f) < 0.001f);

        /// The ring of what is on; null: none.
        CanvasCall OnRing(string id) =>
            Arcs(id).Find(k => Same((Color)k["color"], HudDraw.ON_INK) && Mathf.Abs((float)k["radius"] + (float)k["width"] * 0.5f - (float)Radius(id)) < 0.01f);

        // ------------------------------------------------------------------ a press

        /// At once a cream disc with the sign in ink, and a cream ring outside it, 3 of 960 wide and 8 away; it stays so for a tenth of a
        /// second and is back at rest 0.12 s later in three steps, so that a tap paints a button five times and no more.
        [TestCase("swap")]
        [TestCase("jump")]
        [TestCase("medkit")]
        public void APressIsSeenAtOnceAndGoesBackInThreeSteps(string id)
        {
            player.HpNow = 90f;
            float o = Solid(id);
            Assert.That(Cream(id), Is.Zero);
            Assert.That(Outer(id), Is.Null);
            Assert.That(Same((Color)Sign(id)["modulate"], UiKit.INK), Is.False);
            source.Down(0, Space.ToScreen(Middle(id)));
            hud.PollTouches(Space);
            Assert.That(Cream(id), Is.EqualTo(0.8f).Within(0.001f), "at once");
            var ring = (Color)Outer(id)["color"];
            Assert.That(Same(ring, UiKit.TEXT) && Mathf.Abs(ring.a - o) < 0.001f, "the ring outside it: " + ring);
            Assert.That(Same((Color)Sign(id)["modulate"], UiKit.INK), "its sign in ink");
            source.Up(0);
            hud.PollTouches(Space);
            var seen = new List<float> { Cream(id) };
            double left = -1.0, back = -1.0;
            for (int i = 1; i <= 30; i++)
            {
                hud.Process(0.01f);
                float now = Cream(id);
                if (Mathf.Abs(now - seen[seen.Count - 1]) < 0.001f)
                    continue;
                if (left < 0.0)
                    left = i * 0.01;
                back = i * 0.01;
                seen.Add(now);
            }
            Assert.That(seen, Is.EqualTo(new[] { 0.8f, 0.6f, 0.4f, 0.2f, 0f }).Within(0.001f));
            Assert.That(left, Is.InRange(0.099, 0.15), "full for a tenth of a second at least");
            Assert.That(back, Is.InRange(0.21, 0.24), "then at rest");
            Assert.That(Outer(id), Is.Null);
        }

        /// Tapped again on its way back it is full again.
        [Test]
        public void TappedAgainItIsFullAgain()
        {
            Down("swap");
            Up();
            for (int i = 0; i < 10; i++)
                Frame();
            Assert.That(Cream("swap"), Is.InRange(0.1f, 0.7f), "on its way back");
            Down("swap");
            Assert.That(Cream("swap"), Is.EqualTo(0.8f).Within(0.001f));
        }

        /// FIRE grows under the thumb and stays ink: the cream disc is every other button's.
        [Test]
        public void FireStaysInkAndGrows()
        {
            float rest = Discs("fire_r").Max(k => (float)k["radius"]);
            Down("fire_r");
            for (int i = 0; i < 12; i++)
                Frame();
            Assert.That(Cream("fire_r"), Is.Zero);
            Assert.That(Outer("fire_r"), Is.Null);
            Assert.That(Discs("fire_r").Max(k => (float)k["radius"]) / rest, Is.EqualTo(1.22f).Within(0.01f));
        }

        // ------------------------------------------------------------------ a press that did nothing

        [TestCase("reload", "the magazine is full")]
        [TestCase("medkit", "none left")]
        [TestCase("medkit", "his health is full")]
        [TestCase("wall", "none left")]
        [TestCase("grenade", "none left")]
        [TestCase("crouch", "no room for his body")]
        [TestCase("prone", "no room for his body")]
        [TestCase("sprint", "no room to get up")]
        [TestCase("fire_r", "before the round")]
        public void APressThatDidNothingHasAVermilionRing(string id, string why)
        {
            if (why == "none left")
                player.MedkitsNow = player.ShieldsNow = player.GrenadesNow = 0;
            else if (why.StartsWith("no room"))
                player.RoomForStance = false;
            if (id == "sprint")
                player.StanceNow = HudPlayer.CROUCH;
            player.HoldFireNow = why == "before the round";
            Frame();
            source.Down(0, Space.ToScreen(Middle(id)));
            hud.PollTouches(Space);
            var ring = (Color)Outer(id)["color"];
            Assert.That(Same(ring, UiKit.DANGER) && Mathf.Abs(ring.a - Solid(id)) < 0.001f, why + ": " + ring);
            source.Up(0);
            for (int i = 0; i < 20; i++)
                Frame();
            Assert.That(Arcs(id).Exists(k => Same((Color)k["color"], UiKit.DANGER)), Is.False, "it goes with the press");
        }

        [TestCase("reload")]
        [TestCase("medkit")]
        [TestCase("wall")]
        [TestCase("crouch")]
        public void APressThatDidWhatItSaysHasACreamOne(string id)
        {
            player.AmmoNow = 12;
            player.HpNow = 90f;
            Frame();
            Down(id);
            Assert.That(Same((Color)Outer(id)["color"], UiKit.TEXT));
        }

        // ------------------------------------------------------------------ on

        /// What he is in, or has in hand, has a teal ring just inside the edge, 4 of 960 wide, on a disc as dark as FIRE's, and its sign is
        /// teal; no arc of a count beside the ring.
        [TestCase("crouch")]
        [TestCase("prone")]
        [TestCase("scope")]
        [TestCase("wall")]
        [TestCase("grenade")]
        [TestCase("jump")]
        public void WhatIsOnHasATealRing(string id)
        {
            Assert.That(OnRing(id), Is.Null, "off");
            Assert.That(Discs(id).Max(k => ((Color)k["color"]).a), Is.LessThan(0.85f * Solid(id)));
            player.StanceNow = id == "crouch" ? HudPlayer.CROUCH : id == "prone" ? HudPlayer.PRONE : HudPlayer.STAND;
            player.AdsNow = id == "scope";
            player.ReadyItemNow = id == "wall" || id == "grenade" ? id : "";
            body.Up = id == "jump";
            body.Rise = 4.9f;
            Frame();
            CanvasCall ring = OnRing(id);
            Assert.That(ring, Is.Not.Null);
            Assert.That((float)ring["width"], Is.EqualTo(3f));
            Assert.That(((Color)ring["color"]).a, Is.EqualTo(Solid(id)).Within(0.001f));
            Assert.That((float)ring["end_angle"] - (float)ring["start_angle"], Is.EqualTo(Mathf.PI * 2f).Within(0.001f), "closed");
            Assert.That(Discs(id).Select(k => ((Color)k["color"]).a).ToArray(), Is.EqualTo(new[] { 0.92f * Solid(id) }).Within(0.001f), "one dark disc");
            Assert.That(Same((Color)Sign(id)["modulate"], HudDraw.ON_INK), "its sign");
            Assert.That(Arcs(id).Count, Is.EqualTo(2), "the dark hairline and the ring");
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
                return OnRing("jump") != null;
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

        /// The four buttons of the body have a thin cream rim while they are off.
        [TestCase("jump")]
        [TestCase("crouch")]
        [TestCase("prone")]
        [TestCase("sprint")]
        public void TheFourButtonsOfTheBodyHaveACreamRim(string id)
        {
            CanvasCall rim = Arcs(id).Find(k => Same((Color)k["color"], UiKit.TEXT));
            Assert.That(rim, Is.Not.Null);
            Assert.That((float)rim["width"], Is.EqualTo(1.5f).Within(0.001f), "2 of 960");
            Assert.That(((Color)rim["color"]).a, Is.EqualTo(0.5f * Solid(id)).Within(0.001f));
            Assert.That((float)rim["radius"] + 0.75f, Is.EqualTo((float)Radius(id)).Within(0.01f), "inside its edge");
            Assert.That(Arcs("medkit").Exists(k => Same((Color)k["color"], UiKit.TEXT)), Is.False, "no other button has one");
        }

        // ------------------------------------------------------------------ nothing to do now

        /// None left: a stroke through the sign, a red 0 larger than a count is, and no arc.
        [TestCase("medkit")]
        [TestCase("wall")]
        [TestCase("grenade")]
        public void NoneLeftIsStruckThrough(string id)
        {
            float r = (float)Radius(id), o = Solid(id);
            CanvasCall Stroke() => All().Find(c => c.Op == "draw_line" && Same((Color)c["color"], UiKit.TEXT) &&
                Vector2.Distance(((Vector2)c["from"] + (Vector2)c["to"]) * 0.5f, Middle(id)) < 0.5f);
            CanvasCall Number() => All().Find(c => c.Op == "draw_string" && ((Vector2)c["pos"] - Middle(id)).magnitude < r * 1.2f
                && ((string)c["text"]).All(char.IsDigit));
            Assert.That(Stroke(), Is.Null);
            int count = (int)Number()["font_size"];
            Assert.That(Arcs(id).Count, Is.EqualTo(2), "the hairline and the arc of the count");
            player.MedkitsNow = player.ShieldsNow = player.GrenadesNow = 0;
            Frame();
            CanvasCall line = Stroke();
            Assert.That(line, Is.Not.Null);
            Assert.That((float)line["width"], Is.EqualTo(3f), "4 of 960");
            Assert.That(((Color)line["color"]).a, Is.EqualTo(0.5f * o).Within(0.001f));
            Assert.That(((Vector2)line["to"] - (Vector2)line["from"]).magnitude, Is.InRange(r * 1.2f, r * 1.6f), "through all of the sign");
            CanvasCall none = Number();
            Assert.That((string)none["text"], Is.EqualTo("0"));
            Assert.That(Same((Color)none["modulate"], UiKit.DANGER), none.ToString());
            Assert.That((int)none["font_size"], Is.EqualTo((int)(Radius(id) * 0.7)).And.GreaterThan(count));
            Assert.That(Arcs(id).Count, Is.EqualTo(1), "the hairline alone");
            if (id != "medkit")
                return;
            player.HealingNow = true;                           // the last one is under way: not gone yet
            Frame();
            Assert.That(Stroke(), Is.Null);
            Assert.That(Same((Color)Sign(id)["modulate"], HudDraw.ON_INK));
        }

        /// RELOAD's arrow is marigold, as the ticks of the gun's panel are, in the last quarter of the magazine; it stands still.
        [Test]
        public void ReloadsArrowIsMarigoldWhileTheMagazineIsNearlyEmpty()
        {
            Color Arrow(int ammo)
            {
                player.AmmoNow = ammo;
                Frame();
                return (Color)Arcs("reload").Find(k => (float)k["radius"] < Radius("reload") * 0.9)["color"];
            }
            Assert.That(Same(Arrow(8), Color.white));
            Color low = Arrow(7);
            Assert.That(Same(low, UiKit.GOLD), low.ToString());
            Assert.That(Same(Arrow(0), UiKit.GOLD));
            hud.Process(0.4f);
            Assert.That(Arcs("reload").Find(k => (float)k["radius"] < Radius("reload") * 0.9)["color"], Is.EqualTo(low), "it does not beat");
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
            return (disc, Over(disc, (Color)Sign(id)["modulate"]));
        }

        [Test]
        public void APressIsPlainToSeeOnThePalestFloor()
        {
            (Color disc, Color _) = Seen("swap");
            Down("swap");
            (Color pressed, Color sign) = Seen("swap");
            Assert.That(Contrast(pressed, disc), Is.GreaterThanOrEqualTo(3.0), "the disc against itself at rest");
            Assert.That(Contrast(sign, pressed), Is.GreaterThanOrEqualTo(3.0), "the sign on it");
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
