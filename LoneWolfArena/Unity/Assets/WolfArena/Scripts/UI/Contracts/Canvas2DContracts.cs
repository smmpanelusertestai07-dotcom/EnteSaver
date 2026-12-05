// CONTRACT (owner: the hud lane): Assets/WolfArena/Scripts/UI/Contracts/Canvas2DContracts.cs, assembly
// WolfArena.UI (engine-facing).
// ICanvas2D = Godot's CanvasItem draw_* calls in Godot's 2D space (pixels of the 1280 x 720 design canvas,
// y down, angles in radians, the Godot argument order), so every _draw() of hud*.gd / ui.gd / lobby*.gd ports
// line by line. The hud lane implements it on UI Toolkit (VisualElement.generateVisualContent: Painter2D for
// shapes and arcs, MeshGenerationContext.DrawText for text, textured quads for icons) over an engine-light
// geometry layer that RecordingCanvas tests without a graphics device (PLAN 7).
using System.Collections.Generic;
using UnityEngine;

namespace WolfArena.UI
{
    public enum HAlign { Left = 0, Center = 1, Right = 2 }   // Godot HORIZONTAL_ALIGNMENT_* values

    public interface ICanvas2D
    {
        Vector2 Size { get; }
        void DrawRect(Rect rect, Color color, bool filled = true, float width = -1f);
        void DrawCircle(Vector2 center, float radius, Color color, bool filled = true, float width = -1f);
        void DrawArc(Vector2 center, float radius, float startAngle, float endAngle, int pointCount, Color color, float width = -1f, bool antialiased = false);
        void DrawLine(Vector2 from, Vector2 to, Color color, float width = -1f, bool antialiased = false);
        void DrawPolyline(IReadOnlyList<Vector2> points, Color color, float width = -1f, bool antialiased = false);
        void DrawColoredPolygon(IReadOnlyList<Vector2> points, Color color);
        void DrawPolygon(IReadOnlyList<Vector2> points, IReadOnlyList<Color> colors);
        void DrawString(string fontKind, Vector2 pos, string text, HAlign align, float width, int fontSize, Color color);
        void DrawStringOutline(string fontKind, Vector2 pos, string text, HAlign align, float width, int fontSize, int outlineSize, Color color);
        float StringWidth(string fontKind, string text, int fontSize);
        void DrawTextureRect(Texture texture, Rect rect, Color modulate);
        void DrawTextureRectRegion(Texture texture, Rect rect, Rect srcRect, Color modulate);
        void DrawSetTransform(Vector2 position, float rotation, Vector2 scale);
        void ResetTransform();
    }
}
