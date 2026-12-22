// EditMode tests of a canvas's colours as UI Toolkit draws them: Canvas2D's own drawing step (generateVisualContent) with a
// MeshGenerationContext like a repaint's, and the tints of the vertices it leaves for the renderer. A text's come through
// TextCore, which turns them from sRGB to linear once too often behind MeshGenerationContext.DrawText (Canvas2D.TextTint):
// the HUD's yellow (255, 213, 54) was (255, 169, 9) on the screen, an orange; every other piece of the canvas (shapes,
// icons, gradients, plates) goes to the renderer as it is. UI Toolkit keeps the context's constructor to itself, so it is
// made by reflection here: a Unity that makes it otherwise fails these tests, and the tint is to be looked at again then.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using NUnit.Framework;
using Unity.Collections;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;

namespace WolfArena.UI.Tests
{
    public class Canvas2DColourTests
    {
        const BindingFlags ANY = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        UiFonts fonts;
        GodotWindow window;

        [SetUp]
        public void Open()
        {
            Services.Reset();
            fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            window = new GodotWindow(fonts);
        }

        [TearDown]
        public void Close()
        {
            window.Dispose();
            Services.Reset();
            fonts.Dispose();
        }

        /// One piece as the renderer gets it: its vertices' tints, and whether it is a text (a font's atlas).
        struct Piece
        {
            public bool Text;
            public Color32[] Tints;
        }

        static Type Engine(string type) => typeof(VisualElement).Assembly.GetType("UnityEngine.UIElements." + type, true);

        static object New(string type, params object[] args) => Activator.CreateInstance(Engine(type), ANY, null, args, CultureInfo.InvariantCulture);

        static object Get(object of, string field) => of.GetType().GetField(field, ANY).GetValue(of);

        /// What a repaint of `e` leaves for the renderer, in drawing order.
        static List<Piece> Repaint(VisualElement e)
        {
            object recorder = New("UIR.EntryRecorder", New("UIR.EntryPool", 1024)), parent = New("UIR.Entry"), memory = New("UIR.TempMeshAllocatorImpl");
            object later = New("UIR.MeshGenerationDeferrer"), nodes = New("MeshGenerationNodeManager", recorder);
            var mgc = (MeshGenerationContext)New("MeshGenerationContext", New("UIR.MeshWriteDataPool"), recorder, memory, later, nodes);
            try
            {
                typeof(MeshGenerationContext).GetMethod("Begin", ANY).Invoke(mgc, new[] { parent, e, null });
                // (the engine's own call of an element's drawing step: its vector painter draws nowhere else)
                Engine("UIR.BaseElementBuilder").GetMethod("InvokeGenerateVisualContent", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { mgc });
                var pieces = new List<Piece>();
                for (object at = Get(parent, "firstChild"); at != null; at = Get(at, "nextSibling"))
                {
                    var vertices = (NativeSlice<Vertex>)Get(at, "vertices");
                    var tints = new Color32[vertices.Length];
                    for (int i = 0; i < tints.Length; i++) tints[i] = vertices[i].tint;
                    pieces.Add(new Piece { Text = Get(at, "type").ToString().IndexOf("Text", StringComparison.Ordinal) >= 0, Tints = tints });
                }
                return pieces;
            }
            finally
            {
                typeof(MeshGenerationContext).GetMethod("Dispose", ANY, null, Type.EmptyTypes, null).Invoke(mgc, null);
                foreach (object own in new[] { nodes, later, memory }) ((IDisposable)own).Dispose();
            }
        }

        List<Piece> Draw(Action<ICanvas2D> draw)
        {
            var c = new Canvas2D(fonts);
            c.Draw += draw;
            window.Root.Clear();
            window.Show(c);
            return Repaint(c);
        }

        /// `got` is `want` within what a text's way there rounds off (alpha is not touched).
        static void AssertTint(Color32 got, Color32 want, string what, int near)
        {
            string both = what + ": " + got + " for " + want;
            Assert.That((int)got.r, Is.EqualTo(want.r).Within(near), both);
            Assert.That((int)got.g, Is.EqualTo(want.g).Within(near), both);
            Assert.That((int)got.b, Is.EqualTo(want.b).Within(near), both);
            Assert.That(got.a, Is.EqualTo(want.a), both);
        }

        static void Say(ICanvas2D ci, string text, Color color, float y = 40f) => ci.DrawString("bold", new Vector2(10f, y), text, HAlign.Left, -1f, 24, color);

        [Test]
        public void AColouredTextIsDrawnInItsColour()
        {
            foreach (Color color in new Color[]
            {
                UiKit.ACCENT, UiKit.TEXT_DIM, UiKit.BAD, UiKit.TEXT, Color.white, Color.black, new Color32(255, 213, 54, 255),
                new Color(0.4f, 0.75f, 1f), new Color(1f, 1f, 1f, 0.4f), new Color(1f, 0.83f, 0.21f, 0.5f), new Color(0.6f, 0.6f, 0.6f, 0.25f),
            })
            {
                List<Piece> pieces = Draw(ci => Say(ci, "OBJECTIVE: 5", color));
                Assert.That(pieces, Has.Count.EqualTo(1), "one piece");
                Assert.That(pieces[0].Tints.Length, Is.GreaterThanOrEqualTo(4 * 11), "four corners a letter");
                foreach (Color32 tint in pieces[0].Tints) AssertTint(tint, color, "a text", 1);
            }
        }

        [Test]
        public void EveryLevelOfATextsColourComesThrough()
        {
            for (int from = 0; from < 256; from += 32)
            {
                int first = from;
                List<Piece> pieces = Draw(ci =>
                {
                    for (int v = first; v < first + 32; v++) Say(ci, "I", new Color32((byte)v, (byte)(255 - v), (byte)(v / 2), (byte)v), v);
                });
                // (a text no one can see, alpha 0, may be left out)
                int skipped = first == 0 && pieces.Count == 31 ? 1 : 0;
                Assert.That(pieces, Has.Count.EqualTo(32 - skipped));
                for (int i = 0; i < pieces.Count; i++)
                {
                    int v = first + skipped + i;
                    foreach (Color32 tint in pieces[i].Tints) AssertTint(tint, new Color32((byte)v, (byte)(255 - v), (byte)(v / 2), (byte)v), "level " + v, 1);
                }
            }
        }

        [Test]
        public void AnOutlineAndAShadowKeepTheirColoursUnderTheText()
        {
            var shade = new Color(0.1f, 0.05f, 0.3f, 0.8f);
            List<Piece> pieces = Draw(ci =>
            {
                ci.DrawStringOutline("bold", new Vector2(10f, 40f), "TEN", HAlign.Left, -1f, 24, 8, shade);
                Say(ci, "TEN", UiKit.ACCENT);
            });
            Assert.That(pieces, Has.Count.EqualTo(Canvas2D.OUTLINE_STEPS + 1));
            for (int i = 0; i < pieces.Count; i++)
                foreach (Color32 tint in pieces[i].Tints) AssertTint(tint, i < Canvas2D.OUTLINE_STEPS ? shade : UiKit.ACCENT, "copy " + i, 1);
        }

        /// The settings' picture tiles write their captions themselves: yellow on the one that is picked.
        [Test]
        public void TheCaptionOfAPictureTileIsDrawnInItsColour()
        {
            int picked = 0, others = 0;
            EveryPage.Settings(UiRoot.VIEWPORT_WIDTH, UiRoot.VIEWPORT_HEIGHT, (page, root) =>
            {
                if (page != "SETTINGS DISPLAY") return;
                foreach (UiButton tile in root.Query<UiButton>().Where(b => b.ToggleMode && string.IsNullOrEmpty(b.text) && !string.IsNullOrEmpty(b.tooltip)).ToList())
                {
                    // (the button's own text is empty)
                    List<Piece> captions = Repaint(tile).FindAll(p => p.Text && p.Tints.Length >= 4 * tile.tooltip.Replace(" ", "").Length);
                    Assert.That(captions, Has.Count.EqualTo(1), tile.tooltip);
                    foreach (Color32 tint in captions[0].Tints) AssertTint(tint, tile.ButtonPressed ? UiKit.ACCENT : UiKit.TEXT, tile.tooltip, 1);
                    if (tile.ButtonPressed) picked++;
                    else others++;
                }
            });
            Assert.That(picked, Is.EqualTo(2), "GRAPHICS and MINIMAP: a tile that is picked");
            Assert.That(others, Is.GreaterThanOrEqualTo(2), "and the ones that are not");
        }

        [Test]
        public void ShapesIconsAndGradientsAreHandedOverAsTheyAre()
        {
            var icon = new Texture2D(4, 4);
            try
            {
                Canvas2D canvas = null;
                List<Piece> pieces = Draw(ci =>
                {
                    canvas = (Canvas2D)ci;
                    ci.DrawRect(new Rect(10f, 10f, 80f, 30f), UiKit.ACCENT);
                    ci.DrawRect(new Rect(10f, 50f, 80f, 30f), new Color(0.2f, 0.5f, 0.9f, 0.5f), false, 2f);
                    ci.DrawCircle(new Vector2(150f, 40f), 20f, new Color(0.9f, 0.2f, 0.1f, 0.7f), true, -1f, true);
                    ci.DrawLine(new Vector2(200f, 10f), new Vector2(260f, 60f), new Color(0.3f, 0.3f, 0.3f), 3f, true);
                    ci.DrawPolygon(new[] { new Vector2(300f, 10f), new Vector2(380f, 10f), new Vector2(380f, 60f), new Vector2(300f, 60f) },
                        new Color[] { UiKit.ACCENT, UiKit.BAD, new Color(0f, 0f, 0f, 0f), new Color(0.5f, 0.6f, 0.7f, 0.3f) });
                    ci.DrawTextureRect(icon, new Rect(400f, 10f, 32f, 32f), new Color(1f, 0.83f, 0.21f, 0.6f));
                    Say(ci, "TEN", UiKit.ACCENT, 100f);
                });
                CanvasGeometry g = canvas.Geometry;
                Assert.That(pieces, Has.Count.EqualTo(g.Commands.Count));
                int shapes = 0;
                for (int i = 0; i < pieces.Count; i++)
                {
                    CanvasCommand c = g.Commands[i];
                    if (c.Kind != CanvasCommandKind.Mesh) continue;
                    shapes++;
                    Assert.That(pieces[i].Tints, Has.Length.EqualTo(c.VertexCount));
                    for (int v = 0; v < c.VertexCount; v++) AssertTint(pieces[i].Tints[v], g.Colors[c.VertexStart + v], "shape " + i, 0);
                }
                Assert.That(shapes, Is.GreaterThanOrEqualTo(2), "a filled shape and an icon at least");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(icon);
            }
        }
    }
}
