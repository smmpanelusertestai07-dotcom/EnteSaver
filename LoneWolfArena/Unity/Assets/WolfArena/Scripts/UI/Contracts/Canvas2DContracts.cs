// CONTRACT (owner: the hud lane): Assets/WolfArena/Scripts/UI/Contracts/Canvas2DContracts.cs, assembly
// WolfArena.UI (engine-facing).
// ICanvas2D = Godot's CanvasItem draw_* calls in Godot's 2D space (pixels of the 1280 x 720 design canvas,
// y down, angles in radians, the Godot argument order), so every _draw() of hud*.gd / ui.gd / lobby*.gd ports
// line by line. The hud lane implements it on UI Toolkit (Scripts/UI/Canvas/Canvas2D.cs, a VisualElement whose
// generateVisualContent hands the geometry layer's own triangles to MeshGenerationContext.Allocate, icons as
// textured quads, and its text to MeshGenerationContext.DrawText) over an engine-light geometry layer that
// RecordingCanvas tests without a graphics device (PLAN 7).
// v1 + hud STEP 1b (members added by the mirror rule; every v1 call compiles as it did): DrawRect and
// DrawCircle take Godot 4.7's `antialiased`; DrawMultiline (draw_multiline); DrawSetTransform(position,
// rotation = 0) (draw_set_transform's defaults); DrawSetTransformMatrix (draw_set_transform_matrix, with
// Transform2D of Scripts/UI/Canvas). What each call draws, as Godot 4.7.2 draws it: Scripts/UI/Canvas/GeometryCanvas.cs.
// + hud STEP 1e: FontAscent / FontDescent (Font.get_ascent / get_descent of the kind's font, as StringWidth is
// get_string_size(...).x): hud_draw.gd's text() centres a line on them.
using System.Collections.Generic;
using UnityEngine;

namespace WolfArena.UI
{
    public enum HAlign { Left = 0, Center = 1, Right = 2 }   // Godot HORIZONTAL_ALIGNMENT_* values

    public interface ICanvas2D
    {
        Vector2 Size { get; }
        void DrawRect(Rect rect, Color color, bool filled = true, float width = -1f, bool antialiased = false);
        void DrawCircle(Vector2 center, float radius, Color color, bool filled = true, float width = -1f, bool antialiased = false);
        void DrawArc(Vector2 center, float radius, float startAngle, float endAngle, int pointCount, Color color, float width = -1f, bool antialiased = false);
        void DrawLine(Vector2 from, Vector2 to, Color color, float width = -1f, bool antialiased = false);
        void DrawPolyline(IReadOnlyList<Vector2> points, Color color, float width = -1f, bool antialiased = false);
        /// Godot's draw_multiline: a line of its own for each pair of points.
        void DrawMultiline(IReadOnlyList<Vector2> points, Color color, float width = -1f, bool antialiased = false);
        void DrawColoredPolygon(IReadOnlyList<Vector2> points, Color color);
        void DrawPolygon(IReadOnlyList<Vector2> points, IReadOnlyList<Color> colors);
        void DrawString(string fontKind, Vector2 pos, string text, HAlign align, float width, int fontSize, Color color);
        void DrawStringOutline(string fontKind, Vector2 pos, string text, HAlign align, float width, int fontSize, int outlineSize, Color color);
        float StringWidth(string fontKind, string text, int fontSize);
        /// Godot's Font.get_ascent(font_size) of the kind's font: how far its ascent line is above the baseline.
        float FontAscent(string fontKind, int fontSize);
        /// Godot's Font.get_descent(font_size) of the kind's font: how far its descent line is below the baseline.
        float FontDescent(string fontKind, int fontSize);
        void DrawTextureRect(Texture texture, Rect rect, Color modulate);
        void DrawTextureRectRegion(Texture texture, Rect rect, Rect srcRect, Color modulate);
        /// Godot's draw_set_transform(position, rotation, scale) = Transform2D(rotation, scale, 0, position): the
        /// scale works along the drawing's own axes, before the rotation. It replaces the transform before it.
        void DrawSetTransform(Vector2 position, float rotation, Vector2 scale);
        /// draw_set_transform(position, rotation = 0.0) with the scale (1, 1).
        void DrawSetTransform(Vector2 position, float rotation = 0f);
        /// Godot's draw_set_transform_matrix.
        void DrawSetTransformMatrix(Transform2D transform);
        void ResetTransform();
    }
}
