// less-memory lane, tests only (EditMode, WolfArena.UI.Hud.Tests): what the match's HUD holds in memory and what a frame of it
// makes. The minimap's picture is there once: the arena's own, adjusted in its own pixels as Godot's adjust_bcs does, with
// mipmaps, sent to the GPU and then given up by the CPU (before: the arena's picture and the HUD's copy of it, each on the
// CPU too). A frame of the HUD in a fight allocates nothing, the opacity of every widget included.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.TestTools.Constraints;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Save;
using Is = UnityEngine.TestTools.Constraints.Is;
using Object = UnityEngine.Object;

namespace WolfArena.UI.Hud.Tests
{
    public sealed class HudMemoryTests
    {
        const float FRAME = 1f / 60f;

        /// The arena's minimap picture on CARGO CAGE: 512 px high, as wide as the map's 55.2 x 31.2 m ask for.
        const int WIDE = 906, HIGH = ArenaMinimap.HEIGHT;

        sealed class HalfEm : ITextMetrics
        {
            public float StringWidth(string fontKind, string text, int fontSize) => 0.5f * fontSize * text.Length;
            public float Ascent(string fontKind, int fontSize) => 0.75f * fontSize;
            public float Descent(string fontKind, int fontSize) => 0.25f * fontSize;
        }

        /// The arena with a minimap picture of its own (IArenaView.MinimapTexture).
        sealed class PictureArena : FakeArena, IArenaView
        {
            public Texture Picture;
            Texture IArenaView.MinimapTexture => Picture;
        }

        /// A canvas that keeps nothing: what a frame of the drawing itself costs (a RecordingCanvas allocates its records).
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

        HUD hud;
        GameState game;
        readonly List<Object> made = new List<Object>();

        [SetUp]
        public void SetUp()
        {
            HudLayout.Inset = GVec2.ZERO;
            hud = HUD.Create(null, new ScriptedTouchSource(), false);
            hud.Size = new Vector2(1280f, 720f);
            game = new GameState(new NoFiles(), null, null, null);
            hud.Game = game;
            hud.ReloadLayout();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(hud.gameObject);
            foreach (Object o in made)
                if (o != null)
                    Object.DestroyImmediate(o);
            made.Clear();
            HudLayout.Inset = GVec2.ZERO;
        }

        // ------------------------------------------------------------------ the minimap's picture

        /// The arena's picture as ArenaMinimap makes it, no two neighbours alike.
        Texture2D ArenasPicture(int w, int h)
        {
            Texture2D t = ArenaMinimap.NewImage(w, h);
            made.Add(t);
            var px = new Color32[w * h];
            for (int i = 0; i < px.Length; i++)
                px[i] = new Color32((byte)(i * 7), (byte)(i * 13 + 40), (byte)(i / w), 255);
            t.SetPixels32(px);
            return t;
        }

        /// The picture `map` draws the floor plan with (null: none).
        static Texture Drawn(HudMinimap map)
        {
            var canvas = new RecordingCanvas(new HalfEm());
            map.DrawOn(canvas);
            return (Texture)canvas.Calls.FirstOrDefault(c => c.Op == "draw_texture_rect_region")?["texture"];
        }

        static string Mib(long bytes) => (bytes / 1048576.0).ToString("0.00", CultureInfo.InvariantCulture) + " MiB";

        [Test]
        public void TheMinimapsPictureIsInMemoryOnceAndGivenUpByTheCpu()
        {
            Texture2D picture = ArenasPicture(WIDE, HIGH);
            Assert.That(picture.mipmapCount, Is.GreaterThan(1), "drawn about 2.5 times smaller than it was rendered: with mipmaps, as Godot's");
            var arena = new PictureArena { Picture = picture };
            hud.Bind(new FakeControls(), arena);
            var map = new HudMinimap();
            map.Bind(hud, arena);
            map.Place(new Rect(16f, 12f, 190f, 190f), 1.0);
            Assert.That(Drawn(map), Is.SameAs(picture), "the arena's own picture is drawn: no copy of it");
            Assert.That(picture.isReadable, Is.False, "on the GPU alone");
            Assert.That(picture.filterMode, Is.EqualTo(FilterMode.Trilinear), "TEXTURE_FILTER_LINEAR_WITH_MIPMAPS");
            Assert.That(picture.wrapMode, Is.EqualTo(TextureWrapMode.Clamp));
            long now = Profiler.GetRuntimeMemorySizeLong(picture), flat = WIDE * HIGH * 4L;
            Assert.That(now, Is.EqualTo(flat * 4 / 3).Within(1).Percent, "one picture with its mipmaps");
            // (before: the render and the HUD's copy of it with mipmaps, each on the GPU and on the CPU. Unity's count in an
            // Editor that draws nothing has a texture's one half only, whichever it has.)
            TestContext.WriteLine("the minimap's pictures: " + Mib(2 * flat + 2 * flat * 4 / 3) + " before, " + Mib(now) + " now");

            // A HUD made anew in the same match finds it ready: drawn as it is, once more.
            var again = new HudMinimap();
            again.Bind(hud, arena);
            again.Place(new Rect(16f, 12f, 190f, 190f), 1.0);
            Assert.That(Drawn(again), Is.SameAs(picture));

            // It is the arena's, who frees it with the match.
            again.Dispose();
            map.Dispose();
            Assert.That(picture != null, Is.True, "a HUD that goes leaves it");
        }

        [Test]
        public void ThePictureIsAdjustedInItsOwnPixels()
        {
            // As AdjustBcs gives them (HudInfoTests holds that to Godot's own output), for the arena's format and for one a
            // picture could have beside it.
            foreach (TextureFormat format in new[] { TextureFormat.RGBA32, TextureFormat.RGB24 })
            {
                var picture = new Texture2D(16, 8, format, true);
                made.Add(picture);
                var px = new Color32[16 * 8];
                for (int i = 0; i < px.Length; i++)
                    px[i] = new Color32((byte)(i * 2), (byte)(255 - i), (byte)(i * 5), 255);
                picture.SetPixels32(px);
                HudMinimap.Adjust(picture);
                HudMinimap.AdjustBcs(px, 0.85f, 1.15f, 1.25f);
                for (int i = 0; i < px.Length; i++)
                    px[i] = HudMinimap.Over(px[i], new Color32(0x6B, 0x7F, 0x70, 255), 0.35f);     // the veil (HudMinimapPlanTests: the covers)
                Assert.That(picture.GetPixels32(), Is.EqualTo(px), format.ToString());
            }
        }

        [Test]
        public void WithoutAPictureTheObstaclesStandInAndAFreedPictureIsNotDrawn()
        {
            var arena = new PictureArena();
            hud.Bind(new FakeControls(), arena);
            var map = new HudMinimap();
            map.Bind(hud, arena);
            map.Place(new Rect(16f, 12f, 190f, 190f), 1.0);
            Assert.That(Drawn(map), Is.Null, "the first frames: not drawn yet");
            Texture2D picture = ArenasPicture(8, 4);
            arena.Picture = picture;
            Assert.That(Drawn(map), Is.SameAs(picture));
            Object.DestroyImmediate(picture);
            Assert.That(Drawn(map), Is.Null, "freed by the arena");
            arena.Picture = null;
            Assert.That(Drawn(map), Is.Null);
            map.Dispose();
        }

        // ------------------------------------------------------------------ a frame

        [Test]
        public void AFrameOfTheHudInAFightAllocatesNothing()
        {
            var player = new FakeKitControls();
            var arena = new FakeArena { PhaseNow = 1, ScorePlayerNow = 1, ScoreBotNow = 2, BotNow = new FakeFighter() };
            hud.Bind(player, arena);
            // a half see-through FIRE, and a button without a word on it (solid): both kinds of entry are read
            GDict fire = ((GDict)hud.Layout["fire_r"]).Duplicate(), jump = ((GDict)hud.Layout["jump"]).Duplicate();
            fire["o"] = 0.5;
            jump.Erase("o");
            hud.Layout["fire_r"] = fire;
            hud.Layout["jump"] = jump;
            var canvas = new NullCanvas();
            void Frames(int n)
            {
                for (int i = 0; i < n; i++)
                {
                    hud.Process(FRAME);
                    hud.DrawOn(canvas);
                    hud.Net.Tick(FRAME);
                    hud.Net.DrawOn(canvas);
                }
            }
            Frames(10);                 // (the first frames make each text and icon once)
            Assert.That(() => Frames(60), Is.Not.AllocatingGCMemory(), "60 frames of the fight's HUD: the step, the drawing of every widget");
        }
    }
}
