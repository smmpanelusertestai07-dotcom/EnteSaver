using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Net.Protocol;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    /// <summary>The CUSTOM ROOM screens' wiring and money drawings: the rooms version, the per-frame allocations of the prize banner
    /// and which result a room match settles by.</summary>
    public sealed class RoomsTests
    {
        /// <summary>A canvas that draws nothing (allocations of the drawing code alone).</summary>
        sealed class NullCanvas : ICanvas2D
        {
            public Vector2 Size => new Vector2(260f, 44f);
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
            public float StringWidth(string fontKind, string text, int fontSize) => text.Length * fontSize * 0.5f;
            public float FontAscent(string fontKind, int fontSize) => fontSize * 0.8f;
            public float FontDescent(string fontKind, int fontSize) => fontSize * 0.2f;
            public void DrawTextureRect(Texture texture, Rect rect, Color modulate) { }
            public void DrawTextureRectRegion(Texture texture, Rect rect, Rect srcRect, Color modulate) { }
            public void DrawSetTransform(Vector2 position, float rotation, Vector2 scale) { }
            public void DrawSetTransform(Vector2 position, float rotation = 0f) { }
            public void DrawSetTransformMatrix(Transform2D transform) { }
            public void ResetTransform() { }
        }

        [SetUp]
        public void Services_() => Services.Reset();

        [TearDown]
        public void Drop()
        {
            RoomsHooks.ResetForTests();
            Services.Reset();
        }

        [Test]
        public void RoomsVersion_IsTheRelaysCards()
        {
            Assert.That(RoomTexts.SIGNS, Is.EqualTo(NetRooms.SIGNS), "the room list's old-version test and the cards' sv are one number");
            Assert.That(NetRooms.SIGNS, Is.EqualTo(3L));
        }

        [Test]
        public void PrizeBanner_Draws_100_Frames_Without_Allocating()
        {
            var ci = new NullCanvas();
            var cache = new PrizeBanner.DrawCache();
            var size = new Vector2(PrizeBanner.W, PrizeBanner.H);
            PrizeInfo n = PrizeBannerRules.Numbers(new GDict { ["fee"] = 20L, ["size"] = 2L });
            for (int i = 0; i < 400; i++)                                  // (warm up: the first frames build the caches and JIT)
                PrizeBanner.Draw(ci, size, n, i * 0.016, cache);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++)
                PrizeBanner.Draw(ci, size, n, 6.5 + i * 0.016, cache);     // (the shine passes, the count is done)
            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.EqualTo(0L));
            before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++)
                PrizeBanner.Draw(ci, size, n, 0.2 + i * 0.016, cache);     // (the shine runs, the count counts up)
            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.LessThan(100L * 32L), "only the counted number's text, once a new number");
        }

        [Test]
        public void PrizeBanner_Position_Rounds_Half_Away_From_Zero()
        {
            // 1281 wide: (1281 - W) / 2 is a .5: Godot's roundf goes up, Mathf.Round (banker's) went down
            float w = PrizeBanner.W;
            Vector2 p = PrizeBanner.PositionFor(new Vector2(w + 101f, 720f), 720f);
            Assert.That(p.x, Is.EqualTo(51f));
        }

        [Test]
        public void ClipConvex_Buffers_Equal_The_List_Version()
        {
            var rect = new[] { new Vector2(0, 0), new Vector2(100, 0), new Vector2(100, 40), new Vector2(0, 40) };
            var half = new[] { new Vector2(90, 0), new Vector2(130, 0), new Vector2(130, 40), new Vector2(90, 40) };
            var o = new List<Vector2>();
            PaidArt.ClipConvex(half, rect, o, new List<Vector2>());
            Assert.That(o, Is.EqualTo(PaidArt.ClipConvex(half, rect)));
            Assert.That(o.Count, Is.EqualTo(4));
        }

        [Test]
        public void TicketStart_Selects_Referee_For_A_Paid_Room_And_Gives_It_Back()
        {
            var api = new ServerApi(null, new FakeClock(), null, null, null);
            Assert.That(api.PaidResult, Is.InstanceOf<PhoneVotes>());
            Assert.That(RoomsHooks.StartMatch(api, true), Does.Contain("NOT READY"), "no ticket client yet: nothing starts, the votes stay");
            Assert.That(api.PaidResult, Is.InstanceOf<PhoneVotes>());
            IPaidResult during = null;
            RoomsHooks.TicketStart = () => { during = api.PaidResult; return ""; };
            Assert.That(RoomsHooks.StartMatch(api, true), Is.EqualTo(""));
            Assert.That(during, Is.InstanceOf<RefereeResult>(), "the ticket match is settled by the match server: no vote of this phone");
            Assert.That(api.PaidResult, Is.InstanceOf<RefereeResult>());
            RoomsHooks.EndMatch(api);
            Assert.That(api.PaidResult, Is.InstanceOf<PhoneVotes>());
            RoomsHooks.TicketStart = () => "CANNOT START";
            Assert.That(RoomsHooks.StartMatch(api, true), Is.EqualTo("CANNOT START"));
            Assert.That(api.PaidResult, Is.InstanceOf<PhoneVotes>(), "a start that failed leaves the votes");
            RoomsHooks.TicketStart = () => { during = api.PaidResult; return ""; };
            RoomsHooks.StartMatch(api, false);
            Assert.That(during, Is.InstanceOf<PhoneVotes>(), "a free room has no result to settle");
        }
    }
}
