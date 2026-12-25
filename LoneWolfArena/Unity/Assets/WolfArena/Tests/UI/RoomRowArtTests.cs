using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// smallui STEP 2: room_list.gd draw_row, fit and draw_lock (main b2353d6), with lobby_team.gd's draw_flag and
    /// lobby_coins.gd's draw_coin and draw_gem, against Goldens/UI/smallui_help.json's room_row (make_smallui.gd: Godot
    /// 4.7.2 ran the game's own draw_row for rooms open, pressed, full, of an older version, playing, with a password and
    /// long texts, of each team size, PAID and with the map, and fit() on given texts), and the art over the row's two
    /// buttons (RoomsScreen.ArtOver: both flat, one canvas on top; the list's own row: RoomListTests).
    /// </summary>
    public sealed class RoomRowArtTests
    {
        SmalluiServices services;
        readonly List<Object> made = new List<Object>();

        static Dictionary<string, object> G() => SmalluiGolden.Part("room_row");

        [SetUp]
        public void RegisterTheServices()
        {
            services = new SmalluiServices();
        }

        [TearDown]
        public void DropTheServices()
        {
            foreach (var o in made)
                Object.DestroyImmediate(o);
            made.Clear();
            services.Dispose();
        }

        /// <summary>A picture as Godot's of that name and size (the drawing reads only those).</summary>
        Texture2D Picture(string name, object size)
        {
            Vector2 s = CanvasGolden.V(size);
            var t = new Texture2D((int)s.x, (int)s.y) { name = name };
            made.Add(t);
            return t;
        }

        static GDict Card(object golden)
        {
            var e = new GDict();
            foreach (var kv in Golden.Obj(golden))
                e[kv.Key] = kv.Value;           // (JSON numbers as doubles: GV reads them as Godot's int() does)
            return e;
        }

        static void AssertColor(Color mine, object godot, string what)
        {
            Color g = CanvasGolden.C(godot);
            Assert.That(new[] { mine.r, mine.g, mine.b, mine.a }, Is.EqualTo(new[] { g.r, g.g, g.b, g.a }).Within(SmalluiGolden.TOLERANCE), what);
        }

        [Test]
        public void TheRowsLookIsGodots()
        {
            var c = Golden.Obj(G()["constants"]);
            Assert.That(RoomsScreen.PIC_W, Is.EqualTo(Golden.F(c["PIC_W"])), "PIC_W");
            Assert.That(RoomsScreen.ROW_H, Is.EqualTo(Golden.F(c["ROW_H"])), "ROW_H");
            Assert.That(RoomsScreen.JOIN_W, Is.EqualTo(Golden.F(c["JOIN_W"])), "JOIN_W: the join mark's part of the row");
            AssertColor(RoomsScreen.PLATE_A, c["PLATE_A"], "PLATE_A");
            AssertColor(RoomsScreen.PLATE_B, c["PLATE_B"], "PLATE_B");
            AssertColor(RoomsScreen.PLAYING_GOLD, c["PLAYING_GOLD"], "PLAYING_GOLD");
            Assert.That(WolfArena.Server.RoomTexts.MAP_NAME, Is.EqualTo((string)c["MAP_NAME"]), "MAP_NAME");
        }

        /// <summary>fit(): a text that fits is kept; else cut a character at a time (code points) until it fits with
        /// "...", never below one character, its edges stripped before the "...".</summary>
        [Test]
        public void FitIsGodots()
        {
            var ci = SmalluiGolden.Canvas(new Vector2(100f, 100f));
            var cases = Golden.List(G()["fit"]);
            Assert.That(cases.Count, Is.EqualTo(10));
            foreach (var o in cases)
            {
                var f = Golden.List(o);
                string t = (string)f[0];
                Assert.That(RoomsScreen.Fit(ci, t, Golden.Num(f[1]), Golden.I(f[2]), (string)f[3]), Is.EqualTo((string)f[4]),
                    "fit(\"" + t + "\", " + Golden.F(f[1]) + ")");
            }
        }

        [Test]
        public void EachRowDrawsWhatGodotDrew()
        {
            Texture2D map = Picture("mode_lonewolf", G()["map_size"]);
            Texture2D people = Picture("v_player", G()["people_size"]);
            var draws = Golden.List(G()["row_draw"]);
            Assert.That(draws.Count, Is.EqualTo(13));
            foreach (var o in draws)
            {
                var c = Golden.Obj(o);
                var size = CanvasGolden.V(c["size"]);
                var rec = SmalluiGolden.Canvas(size);
                RoomsScreen.DrawRow(rec, size, Card(c["room"]), (bool)c["map"] ? map : null, people, Card(c["paid"]), (bool)c["pressed"]);
                SmalluiGolden.AssertCalls(rec.Calls, c["calls"], "draw_row, " + (string)c["case"] + ", at " + size);
            }
        }

        /// <summary>The pictures the row draws are Godot's size once imported (the map's tile is cut by its size).</summary>
        [Test]
        public void TheRowsPicturesAreGodotsSize()
        {
            Texture2D people = UiKit.IconTexture("v_player");
            Assert.That(people, Is.Not.Null, "v_player");
            Assert.That(new Vector2(people.width, people.height), Is.EqualTo(CanvasGolden.V(G()["people_size"])), "v_player's size");
            Texture2D map = UiKit.Texture("mode_lonewolf.jpg");
            Assert.That(map, Is.Not.Null, "mode_lonewolf.jpg (Resources/Art/UI)");
            Assert.That(new Vector2(map.width, map.height), Is.EqualTo(CanvasGolden.V(G()["map_size"])), "mode_lonewolf.jpg's size");
        }

        static GDict Room(bool full = false) => new GDict
        {
            ["name"] = "NEO WOLF DEN", ["code"] = "483920", ["id"] = "h7", ["host"] = "NEO WOLF 7", ["rules"] = "NO GRENADES",
            ["size"] = 1L, ["filled"] = full ? 2L : 1L, ["total"] = 2L, ["pw"] = false, ["sv"] = 3L,
        };

        static List<string> Texts(Canvas2D art)
        {
            var list = new List<string>();
            foreach (var t in art.Geometry.Texts)
                list.Add(t.Text);
            return list;
        }

        /// <summary>The row has two buttons for the taps (a tap on the join mark joins, elsewhere the details), drawn as nothing
        /// (Godot's StyleBoxEmpty); the art over them takes no touch.</summary>
        [Test]
        public void TheArtGoesOverTheRowsButtons()
        {
            var row = new VisualElement();
            var main = new UiButton { name = "PublicRoomOpen_483920" };
            row.Add(main);
            var joinMark = new UiButton { name = "PublicJoin_483920" };
            row.Add(joinMark);
            GDict card = Room();
            Canvas2D art = RoomsScreen.ArtOver(row, main, joinMark, () => card, () => new GDict());
            Assert.That(main.Flat && joinMark.Flat, Is.True, "both buttons flat");
            Assert.That(row.IndexOf(art), Is.EqualTo(row.childCount - 1), "the art is the row's last child: over both buttons");
            Assert.That(art.name, Is.EqualTo("RowArt"));
            Assert.That(art.pickingMode, Is.EqualTo(PickingMode.Ignore), "the taps go to the buttons under it");
            Assert.That(art.style.position.value, Is.EqualTo(Position.Absolute), "over the whole row");
            art.Size = new Vector2(1000f, RoomsScreen.ROW_H);
            art.Rebuild();
            Assert.That(Texts(art), Is.EqualTo(new[] { "CARGO CAGE", "NEO WOLF DEN", "ID:483920", "HOST NEO WOLF 7", "LONE WOLF",
                "NO GRENADES", "SOLO", "1 / 2" }), "draw_row's texts, in its order");
            card = Room(true);
            art.Rebuild();
            Assert.That(Texts(art), Does.Contain("2 / 2"), "drawn again: the room as it is then");
            GDict rules = RoomRules.Classic(1);
            rules[RoomRules.MAP] = 2L;
            card["full_rules"] = rules;
            art.Rebuild();
            Assert.That(Texts(art)[0], Is.EqualTo("COACH SHED"), "the hall its host picked");
        }

        /// <summary>While a finger holds either button the row is drawn a little lighter (draw_row's is_pressed); a full
        /// row is not.</summary>
        [Test]
        public void AHeldRowIsDrawnLighter()
        {
            foreach (bool full in new[] { false, true })
            {
                var row = new VisualElement();
                var main = new UiButton();
                var joinMark = new UiButton();
                row.Add(main);
                row.Add(joinMark);
                GDict card = Room(full), paid = new GDict();
                Canvas2D art = RoomsScreen.ArtOver(row, main, joinMark, () => card, () => paid);
                art.Size = new Vector2(1000f, RoomsScreen.ROW_H);
                art.Rebuild();
                int free = art.Geometry.VertexCount;
                foreach (UiButton held in new[] { main, joinMark })
                {
                    held.SetPointerStatus(true, true, true);
                    art.Rebuild();
                    if (full)
                        Assert.That(art.Geometry.VertexCount, Is.EqualTo(free), "a full row is not lit");
                    else
                        Assert.That(art.Geometry.VertexCount, Is.GreaterThan(free), "held: the light over the row");
                    held.SetPointerStatus(false, false, false);
                    art.Rebuild();
                    Assert.That(art.Geometry.VertexCount, Is.EqualTo(free), "let go: as before");
                }
            }
        }

        /// <summary>A row's drawing makes no shapes' buffers once warm (it is drawn again on each press): only its few
        /// texts (the ID, HOST and n / total lines) and the card's read values, as Godot's draw_row.</summary>
        [Test]
        public void ARowsShapesAreNotAllocatedPerDraw()
        {
            var ops = new NullCanvas();
            GDict e = Room();
            var paid = new GDict();
            for (int i = 0; i < 3; i++)
                RoomsScreen.DrawRow(ops, ops.Size, e, null, null, paid, false);
            long before = System.GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 20; i++)
                RoomsScreen.DrawRow(ops, ops.Size, e, null, null, paid, i % 2 == 0);
            Assert.That(System.GC.GetAllocatedBytesForCurrentThread() - before, Is.LessThan(20L * 800L));
        }

        /// <summary>A canvas that draws nothing (the drawing code's own allocations), measuring without allocating.</summary>
        sealed class NullCanvas : ICanvas2D
        {
            public Vector2 Size => new Vector2(1000f, 88f);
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
    }
}
