using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// UiMesh.Paint hands UI Toolkit every triangle clockwise on the screen (y down): UI Toolkit culls a triangle that
    /// turns the other way, while Godot's canvas draws either winding. StyleBoxFlat.draw's fill and ring turn
    /// counter-clockwise, so until Paint turned them every box of a UiPanel and a UiButton (the popups' bodies, the
    /// buttons' plates, a text field's) was missing on the screen (the lobby's shot), while ear-clipped polygons
    /// (draw_colored_polygon) and textures showed. Paint's first step is UiMesh.TurnClockwise (per triangle:
    /// TurnTriangle), which these tests run: PaintOrder is that step on a copy.
    /// </summary>
    public class UiMeshPaintTests
    {
        static void AssertPaintedClockwise(UiMesh mesh, string what)
        {
            List<Vector2> p = mesh.Points;
            List<int> idx = mesh.Indices;
            int[] o = UiMesh.PaintOrder(p, idx);
            Assert.That(o.Length, Is.EqualTo(idx.Count), what);
            for (int i = 0; i < o.Length; i += 3)
            {
                Assert.That(UiMesh.Clockwise(p[o[i]], p[o[i + 1]], p[o[i + 2]]), Is.True, what + ": triangle " + i / 3);
                Assert.That(o[i], Is.EqualTo(idx[i]), what + ": its first corner first");
                CollectionAssert.AreEquivalent(new[] { idx[i], idx[i + 1], idx[i + 2] }, new[] { o[i], o[i + 1], o[i + 2] },
                    what + ": the same corners");
            }
        }

        static int CounterClockwise(UiMesh mesh)
        {
            int n = 0;
            for (int i = 0; i + 2 < mesh.Indices.Count; i += 3)
                if (!UiMesh.Clockwise(mesh.Points[mesh.Indices[i]], mesh.Points[mesh.Indices[i + 1]], mesh.Points[mesh.Indices[i + 2]]))
                    n++;
            return n;
        }

        [Test]
        public void AStyleBoxFlatsFillAndRingArePaintedClockwise()
        {
            // UiKit.PopupBody's box: a fill with a 1 px ring on three sides (no anti-aliasing)
            var body = UiKit.Box(new Color(0.094f, 0.082f, 0.11f, 0.97f), 0, 0, Color.clear, 26f);
            body.BorderWidthLeft = 1;
            body.BorderWidthRight = 1;
            body.BorderWidthBottom = 1;
            body.BorderColor = new Color(1f, 1f, 1f, 0.1f);
            var mesh = new UiMesh();
            body.Draw(mesh, new Rect(0f, 0f, 640f, 230f));
            Assert.That(CounterClockwise(mesh), Is.GreaterThan(0), "Godot's triangles: UI Toolkit would cull these");
            AssertPaintedClockwise(mesh, "the popup body");

            // a chamfered button plate (UiKit.Chamfer: cut corners, anti-aliased fringe)
            var plate = UiKit.Chamfer(UiKit.ACCENT, 10, 0, Color.clear, 8f);
            mesh.Clear();
            plate.Draw(mesh, new Rect(0f, 0f, 170f, 56f));
            Assert.That(CounterClockwise(mesh), Is.GreaterThan(0));
            AssertPaintedClockwise(mesh, "the chamfered plate");
        }

        [Test]
        public void PaintsStepTurnsTheTrianglesInPlaceAndAllocatesNothing()
        {
            var body = UiKit.Box(new Color(0.094f, 0.082f, 0.11f, 0.97f), 0, 1, new Color(1f, 1f, 1f, 0.1f), 26f);
            var mesh = new UiMesh();
            body.Draw(mesh, new Rect(0f, 0f, 640f, 230f));
            int[] want = UiMesh.PaintOrder(mesh.Points, mesh.Indices);
            Assert.That(CounterClockwise(mesh), Is.GreaterThan(0));
            UiMesh.TurnClockwise(mesh.Points, mesh.Indices);
            Assert.That(CounterClockwise(mesh), Is.EqualTo(0), "every triangle clockwise once Paint's step ran");
            Assert.That(mesh.Indices.ToArray(), Is.EqualTo(want), "the same order as PaintOrder");
            Assert.That(() => UiMesh.TurnClockwise(mesh.Points, mesh.Indices),
                UnityEngine.TestTools.Constraints.ConstraintExtensions.AllocatingGCMemory(Is.Not), "a repaint allocates nothing");
            Assert.That(mesh.Indices.ToArray(), Is.EqualTo(want), "a clockwise mesh stays as it is");
        }

        [Test]
        public void APolygonsEarsAreAlreadyClockwiseAndKeepTheirOrder()
        {
            var mesh = new UiMesh();
            // either winding in: Triangulate takes it round the same way
            mesh.AddColoredPolygon(new[] { new Vector2(0f, 0f), new Vector2(40f, 0f), new Vector2(40f, 30f), new Vector2(20f, 12f), new Vector2(0f, 30f) }, Color.white);
            mesh.AddColoredPolygon(new[] { new Vector2(0f, 60f), new Vector2(40f, 60f), new Vector2(40f, 30f), new Vector2(20f, 12f), new Vector2(0f, 30f) }, Color.white);
            Assert.That(mesh.Indices.Count, Is.EqualTo(18));
            Assert.That(CounterClockwise(mesh), Is.EqualTo(0));
            Assert.That(UiMesh.PaintOrder(mesh.Points, mesh.Indices), Is.EqualTo(mesh.Indices.ToArray()), "nothing to turn");
        }
    }
}
