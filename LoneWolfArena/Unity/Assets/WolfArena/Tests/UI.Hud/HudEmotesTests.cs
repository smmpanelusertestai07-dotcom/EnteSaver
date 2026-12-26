// The emotes' button of a match and its wheel (HudEmotes): scripted fingers on a HUD of 1560 x 720 with the default layout
// (as HudTouchTests): held or swiped the wheel opens round the thumb and the field in its direction is played, the middle
// plays nothing, a tap plays the last one again; it stands clear of every control; it is away with the controls, keeps out
// of the way of what is open, and a frame of it allocates nothing.
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Game;
using WolfArena.Save;
using Is = UnityEngine.TestTools.Constraints.Is;
using Object = UnityEngine.Object;

namespace WolfArena.UI.Hud.Tests
{
    public sealed class HudEmotesTests
    {
        static readonly CanvasSpace Space = new CanvasSpace(1f, 720f);
        const float Frame60 = 1f / 60f;

        sealed class Dancer : FakeControls, IPlayerControls
        {
            public bool Has = true, Can = true;
            public readonly List<int> Made = new List<int>();
            bool IPlayerControls.EmotesOn => Has;
            bool IPlayerControls.PlayEmote(int emote)
            {
                if (Can)
                    Made.Add(emote);
                return Can;
            }
        }

        ScriptedTouchSource source;
        HUD hud;
        GameState game;
        Dancer player;

        [SetUp]
        public void SetUp()
        {
            HudLayout.Inset = GVec2.ZERO;
            source = new ScriptedTouchSource();
            hud = HUD.Create(null, source, false);
            hud.Size = new Vector2(1560f, 720f);
            game = new GameState(new NoFiles(), null, null, null);
            hud.Game = game;
            hud.ReloadLayout();
            player = new Dancer();
            hud.Bind(player, new FakeArena());
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(hud.gameObject);
            HudLayout.Inset = GVec2.ZERO;
        }

        void Frame()
        {
            hud.PollTouches(Space);
            hud.Process(Frame60);
        }

        void Frames(double seconds)
        {
            for (int i = (int)(seconds * 60.0 + 0.5); i > 0; i--)
                Frame();
        }

        void Down(Vector2 at) => source.Down(0, Space.ToScreen(at));
        void Move(Vector2 to) => source.Move(0, Space.ToScreen(to));

        void Up()
        {
            source.Up(0);
            Frame();
        }

        Vector2 Way(int field)
        {
            EmoteWheel.Way(field, out double x, out double y);
            return new Vector2((float)x, (float)y);
        }

        [Test]
        public void HeldTheWheelOpensRoundTheThumbAndTheFieldInItsDirectionIsPlayed([NUnit.Framework.Range(0, 7)] int field)
        {
            HudEmotes e = hud.EmoteButton;
            Vector2 at = e.Center();
            Down(at);
            Frame();
            Assert.That(e.Open, Is.False, "not at once");
            Frames(HudEmotes.HOLD_S + 0.05);
            Assert.That(e.Open, Is.True);
            Assert.That(Vector2.Distance(e.Middle, at), Is.LessThan(1f), "round the thumb");
            Move(at + Way(field) * 90f);
            Frame();
            Assert.That(e.Field, Is.EqualTo(field));
            Assert.That(player.Made, Is.Empty, "not before he lets go");
            Up();
            Assert.That(e.Open, Is.False);
            Assert.That(player.Made, Is.EqualTo(new[] { field }), "the game's own order");
        }

        [Test]
        public void ASwipeOpensItAtOnce()
        {
            Vector2 at = hud.EmoteButton.Center();
            Down(at);
            Frame();
            Move(at + new Vector2(80f, 0f));
            Frame();
            Assert.That(hud.EmoteButton.Open, Is.True);
            Up();
            Assert.That(player.Made, Is.EqualTo(new[] { Emotes.Clap }), "to the right is the third field");
        }

        [Test]
        public void LetGoInTheMiddleItPlaysNothing()
        {
            Vector2 at = hud.EmoteButton.Center();
            Down(at);
            Frames(0.4);
            Move(at + Way(3) * 90f);
            Frame();
            Move(at + Way(3) * 20f);
            Frame();
            Assert.That(hud.EmoteButton.Field, Is.EqualTo(Emotes.None));
            Up();
            Assert.That(player.Made, Is.Empty);
        }

        [Test]
        public void ATapPlaysTheLastOneAgain()
        {
            Vector2 at = hud.EmoteButton.Center();
            Down(at);
            Frame();
            Up();
            Down(at);
            Frames(0.3);
            Move(at + Way(5) * 90f);
            Frame();
            Up();
            Down(at + new Vector2(6f, -4f));
            Frame();
            Up();
            Assert.That(player.Made, Is.EqualTo(new[] { Emotes.Wave, Emotes.Dhol, Emotes.Dhol }), "the first of the wheel, the one picked, that one again");
        }

        [Test]
        public void TheFieldsAreAsThePlayerLaidThem()
        {
            game.LayEmote(0, Emotes.Champion);
            Vector2 at = hud.EmoteButton.Center();
            Down(at);
            Frames(0.3);
            Move(at + Way(0) * 90f);
            Frame();
            Up();
            Assert.That(player.Made, Is.EqualTo(new[] { Emotes.Champion }));
        }

        [Test]
        public void WhenHeCannotAWordSaysSo()
        {
            player.Can = false;
            Vector2 at = hud.EmoteButton.Center();
            Assert.That(hud.EmoteButton.Note, Is.Empty);
            Down(at);
            Frame();
            Up();
            Assert.That(hud.EmoteButton.Note, Is.EqualTo("STAND STILL FIRST"));
            Frames(HudEmotes.NOTE_S + 0.1);
            Assert.That(hud.EmoteButton.Note, Is.Empty);
        }

        [TestCase(1280f)]
        [TestCase(1560f)]
        [TestCase(1600f)]
        public void ItStandsClearOfEveryControl(float width)
        {
            hud.Size = new Vector2(width, 720f);
            var vs = new GVec2(width, 720f);
            HudEmotes e = hud.EmoteButton;
            Vector2 c = e.Center();
            float r = (float)HudLayout.Radius((GDict)hud.Layout["quickchat"], vs);
            foreach (string id in HudLayout.ORDER.Concat(HudLayout.NET))
            {
                var w = (GDict)hud.Layout[id];
                Rect box = Of(HudLayout.HitRect(id, w, vs));
                bool round = HudLayout.Kind(id) == "button";
                float gap = round ? Vector2.Distance(c, box.center) - (float)HudLayout.Radius(w, vs) : Vector2.Distance(c, new Vector2(Mathf.Clamp(c.x, box.xMin, box.xMax), Mathf.Clamp(c.y, box.yMin, box.yMax)));
                Assert.That(gap - r, Is.GreaterThan(3f), id + " on a screen " + width + " wide");
            }
            Assert.That(c.x - width * 0.5f, Is.GreaterThan(120f), "and of the crosshair");
        }

        static Rect Of(GRect2 r) => new Rect(r.position.x, r.position.y, r.size.x, r.size.y);

        [Test]
        public void AtTheEdgeOfTheScreenAllOfTheWheelIsOnIt()
        {
            ((GDict)hud.Layout["quickchat"])["x"] = 0.93;
            ((GDict)hud.Layout["quickchat"])["y"] = 0.08;
            HudEmotes e = hud.EmoteButton;
            Vector2 at = e.Center();
            Assert.That(at.x, Is.InRange(30f, 1530f));
            Down(at);
            Frames(0.3);
            Assume.That(e.Open, Is.True);
            Assert.That(e.Middle.x, Is.InRange(e.WheelRadius, 1560f - e.WheelRadius));
            Assert.That(e.Middle.y, Is.InRange(e.WheelRadius, 720f - e.WheelRadius));
            Up();
        }

        [Test]
        public void ItIsAwayWithoutThemAndWithHimDown()
        {
            Vector2 at = hud.EmoteButton.Center();
            var ci = new RecordingCanvas();
            hud.EmoteButton.DrawOn(ci);
            Assert.That(ci.Calls, Is.Not.Empty);
            Down(at);
            Frames(0.3);
            Assert.That(hud.EmoteButton.Open, Is.True);
            player.AliveNow = false;
            Frame();
            Assert.That(hud.EmoteButton.Open, Is.False, "he fell");
            Move(at + Way(1) * 90f);
            Up();
            Assert.That(player.Made, Is.Empty);
            ci.Clear();
            hud.EmoteButton.DrawOn(ci);
            Assert.That(ci.Calls, Is.Empty);
            player.AliveNow = true;
            player.Has = false;
            hud.EmoteButton.DrawOn(ci);
            Assert.That(ci.Calls, Is.Empty, "a player without emotes");
            Down(at);
            Frame();
            Up();
            Assert.That(player.Made, Is.Empty);
        }

        [Test]
        public void TheOpenWheelShowsItsEightAndTheChosenOne()
        {
            Vector2 at = hud.EmoteButton.Center();
            Down(at);
            Frames(0.3);
            Move(at + Way(6) * 90f);
            Frame();
            var ci = new RecordingCanvas();
            hud.EmoteButton.DrawOn(ci);
            string all = string.Join("\n", ci.Calls.Select(c => c.ToString()));
            int[] wheel = EmoteWheel.Read("");
            for (int e = 0; e < Emotes.Count; e++)
                Assert.That(all.Contains(Emotes.Name(e)), Is.EqualTo(System.Array.IndexOf(wheel, e) >= 0), Emotes.Name(e));
            foreach (int e in wheel)
            {
                Texture2D picture = EmoteWheelDraw.Picture(e);
                Assert.That(picture, Is.Not.Null, EmoteWheelDraw.PictureName(e));
                Assert.That(ci.Calls.Count(c => c.Values.Any(a => ReferenceEquals(a, picture))), Is.EqualTo(1), Emotes.Name(e));
            }
            Up();
            Assert.That(player.Made, Is.EqualTo(new[] { Emotes.RainDance }));
        }

        [Test]
        public void AFrameOfItAllocatesNothing()
        {
            Vector2 at = hud.EmoteButton.Center();
            var ci = new Blind();
            HudEmotes e = hud.EmoteButton;
            Down(at);
            Frames(0.3);
            Move(at + Way(2) * 90f);
            Frame();
            Assume.That(e.Open, Is.True);
            e.DrawOn(ci);
            Assert.That(() => { e.Tick(0.016); e.DrawOn(ci); e.QueueRedraw(); }, Is.Not.AllocatingGCMemory(), "open");
            Up();
            e.DrawOn(ci);
            Assert.That(() => { e.Tick(0.016); e.DrawOn(ci); e.QueueRedraw(); }, Is.Not.AllocatingGCMemory(), "closed");
        }

        /// A canvas that keeps nothing.
        sealed class Blind : ICanvas2D
        {
            public Vector2 Size { get; set; } = new Vector2(1560f, 720f);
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
    }
}
