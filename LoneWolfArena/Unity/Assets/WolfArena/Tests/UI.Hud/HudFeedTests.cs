// lane growth: Assets/WolfArena/Tests/UI.Hud/HudFeedTests.cs, assembly WolfArena.UI.Hud.Tests: what is read when somebody goes down
// (HUD.Feed.cs): two names with the gun's picture between them, a drop behind it for a headshot, and WATCHING over the health line.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Save;
using WolfArena.UI.Hud;

namespace WolfArena.UI.Hud.Tests
{
    public class HudFeedTests
    {
        sealed class HalfEm : ITextMetrics
        {
            public float StringWidth(string fontKind, string text, int fontSize) => 0.5f * fontSize * text.Length;
            public float Ascent(string fontKind, int fontSize) => 0.75f * fontSize;
            public float Descent(string fontKind, int fontSize) => 0.25f * fontSize;
        }

        sealed class OutControls : FakeControls, IHudPlayerView
        {
            public FakeFighter Watching;
            public GDict Carried = new GDict();
            public IFighterView SpectatingNow() => Watching;
            public GDict KitAtDeath => Carried;
            public double LastShotTime => -99.0;
            public bool CanSee(Vector3 point) => true;
            public Vector3[] GrenadeArc() => new Vector3[0];
            public Vector3 ArcNormal => Vector3.up;
        }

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

        const string GUN = "weapon_ar";
        HUD hud;
        GameState game;
        OutControls player;
        FakeArena arena;
        Func<long> framesBefore;

        [SetUp]
        public void SetUp()
        {
            HudLayout.Inset = GVec2.ZERO;
            framesBefore = HUD.PhysicsFrames;
            HUD.PhysicsFrames = () => 100;
            hud = HUD.Create(null, new ScriptedTouchSource(), false);
            hud.Size = new Vector2(1280f, 720f);
            game = new GameState(new NoFiles(), null, null, null);
            hud.Game = game;
            hud.ReloadLayout();
            player = new OutControls();
            arena = new FakeArena();
            hud.Bind(player, arena);
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(hud.gameObject);
            HUD.PhysicsFrames = framesBefore;
            HudLayout.Inset = GVec2.ZERO;
        }

        List<CanvasCall> Drawn()
        {
            var canvas = new RecordingCanvas(new HalfEm());
            hud.DrawOn(canvas);
            return canvas.Calls;
        }

        static CanvasCall Word(List<CanvasCall> calls, string text) => calls.Find(c => c.Op == "draw_string" && (string)c["text"] == text);
        static float Left(CanvasCall word) => ((Vector2)word["pos"]).x;
        static float Right(CanvasCall word) => Left(word) + 0.5f * (int)word["font_size"] * ((string)word["text"]).Length;
        static bool OnTheLine(float y) => Mathf.Abs(y - 720f * (float)HUD.FEED_Y_SOLO) < 20f;
        static CanvasCall Gun(List<CanvasCall> calls) => calls.Find(c => c.Op == "draw_texture_rect" && c["texture"] is Texture t && t != null && t.name == GUN
            && OnTheLine(((Rect)c["rect"]).center.y));
        static bool Red(CanvasCall c) => c.Op == "draw_circle" && c["color"] is Color k && Mathf.Abs(k.r - UiKit.DANGER.r) + Mathf.Abs(k.g - UiKit.DANGER.g)
            + Mathf.Abs(k.b - UiKit.DANGER.b) < 0.03f && OnTheLine(((Vector2)c["position"]).y);

        [TestCase(true)]
        [TestCase(false)]
        public void AKillIsTwoNamesWithTheGunsPictureBetweenThem(bool team)
        {
            if (team)
                hud.AddTeamFeed("RAVI", true, "BOT REX", false, "AR", GUN, false, true);
            else
                hud.AddKillFeed("RAVI", "BOT REX", "AR", GUN, false, true);
            hud.Process(0.6f);
            List<CanvasCall> calls = Drawn();
            CanvasCall killer = Word(calls, "RAVI"), victim = Word(calls, "BOT REX"), gun = Gun(calls);
            Assert.That(killer != null && victim != null && gun != null, Is.True, "a name, the gun, a name");
            Rect r = (Rect)gun["rect"];
            Assert.That(r.xMin, Is.GreaterThan(Right(killer)), "right of the one who did it");
            Assert.That(r.xMax, Is.LessThan(Left(victim)), "left of the one who is down");
            Assert.That(Mathf.Max(r.width / 60f, r.height / (40f / 1.5f)), Is.EqualTo(1f).Within(0.02f), "90 px of 1080 lines, or as high as the line");
            Assert.That(calls.Exists(c => c.Op == "draw_string" && ((string)c["text"]).Contains("(")), Is.False, "no brackets");
            Assert.That(calls.Exists(c => c.Op == "draw_string" && ((string)c["text"]).StartsWith("Eliminated", StringComparison.Ordinal)), Is.False, "no verb");
            Assert.That(calls.Exists(Red), Is.False, "no drop without a headshot");
        }

        [Test]
        public void AHeadshotHasADropBehindTheGun()
        {
            hud.AddKillFeed("RAVI", "BOT REX", "AR", GUN, true, false);
            hud.Process(0.6f);
            List<CanvasCall> calls = Drawn();
            int drop = calls.FindIndex(Red), gun = calls.IndexOf(Gun(calls));
            Assert.That(drop, Is.GreaterThanOrEqualTo(0));
            Assert.That(gun, Is.GreaterThan(drop), "the gun lies over it");
            Assert.That(((Vector2)calls[drop]["position"]).x, Is.EqualTo(((Rect)calls[gun]["rect"]).center.x).Within(0.6f));
        }

        [Test]
        public void WhatHasNoGunIsSaidInWords()
        {
            hud.AddKillFeed("ZONE", "RAVI", "", "", false, false);
            hud.Process(0.6f);
            Assert.That(Word(Drawn(), "Eliminated  "), Is.Not.Null, "the flood");
            hud.AddTeamFeed("RAVI", true, "BOT REX", false, "AR", GUN, false, true, "KNOCKED");
            hud.Process(0.6f);
            Assert.That(Word(Drawn(), "Knocked  "), Is.Not.Null, "down is not out");
        }

        [Test]
        public void TwoLongNamesStayWithinTheLine()
        {
            string longest = new string('W', 24);
            hud.AddTeamFeed(longest, true, longest, false, "AR", GUN, true, false);
            hud.Process(0.6f);
            List<CanvasCall> names = Drawn().FindAll(c => c.Op == "draw_string" && (string)c["text"] == longest);
            Assert.That(names.Count, Is.EqualTo(2));
            Assert.That(Left(names[0]), Is.GreaterThan(1280f * 0.5f - (1280f * 0.5f - 0.52f * 720f) - 1f), "beside the buttons of both thumbs");
            Assert.That(Right(names[1]), Is.LessThan(1280f - 0.52f * 720f + 1f));
        }

        [Test]
        public void WhoeverIsOutReadsWatchingOverTheHealthLine()
        {
            player.AliveNow = false;
            player.Watching = new FakeFighter { Name = "BOT REX" };
            player.Carried = new GDict { ["walls"] = 2L, ["frags"] = 1L, ["medkits"] = 0L };
            List<CanvasCall> calls = Drawn();
            Rect strip = HUD.WatchStrip(hud.Size, 720.0);
            Assert.That((strip.width, strip.height), Is.EqualTo((280f, 56f / 1.5f)).Using<(float, float)>((a, b) =>
                Mathf.Abs(a.Item1 - b.Item1) + Mathf.Abs(a.Item2 - b.Item2) < 0.1f ? 0 : 1), "420 x 56 px of 1080 lines");
            Assert.That(strip.center.x, Is.EqualTo(640f).Within(0.1f));
            CanvasCall watching = Word(calls, "WATCHING "), name = Word(calls, "BOT REX");
            Assert.That(watching != null && name != null, Is.True);
            Assert.That(Left(watching), Is.GreaterThan(strip.xMin));
            Assert.That(Right(watching), Is.LessThanOrEqualTo(Left(name) + 0.6f));
            Assert.That(Right(name), Is.LessThan(strip.xMax));
            Assert.That(strip.yMax, Is.LessThan(720f * 0.948f - 0.03f * 720f), "over the health line");
            Assert.That(calls.Exists(c => c.Op == "draw_string" && (string)c["text"] == "x2" && Left(c) > strip.xMax
                && ((Vector2)c["pos"]).y > strip.yMin && ((Vector2)c["pos"]).y < strip.yMax + 10f), Is.True, "what he still had stands beside it");
            Assert.That(Word(calls, "SPECTATING"), Is.Null);
        }

        [Test]
        public void ItIsDrawnWithoutMakingAnything()
        {
            hud.AddKillFeed("RAVI", "BOT REX", "AR", GUN, true, true);
            hud.Process(0.6f);
            player.AliveNow = false;
            player.Watching = new FakeFighter { Name = "BOT REX" };
            arena.PhaseNow = 2;
            arena.EliminatedByNow = new GDict { ["cause"] = "gun", ["name"] = "bot rex", ["gun"] = "AR", ["gun_id"] = "ar", ["damage"] = 180L, ["hp"] = 34L };
            var canvas = new NullCanvas();
            QuietFrame.AllocatesNothing(() => hud.DrawOn(canvas), "the feed, the card and the strip");
        }
    }
}
