// CanvasSum (hud lane): an ICanvas2D that draws nothing and adds up every call it is given, the call's own kind and all of its
// arguments, in their order, into one 64-bit number. Two drawings of a canvas are the same when their numbers are: that is how
// Canvas2D.OnlyWhenChanged knows, without making one point of it, whether the drawing on the glass still holds.
// What goes in, so that nothing a player could see is left out:
//   - the canvas to begin with: its size, its pixels per point, how often it was given fonts;
//   - numbers by their bits (a place moved by a float's last bit counts, and -0 is not 0), whole numbers and switches as they are;
//   - texts letter by letter and their length (none and an empty one are two things), and with each text the font asset its kind
//     stands for now (another language or font set brings another one);
//   - lists of points and colours by their length and what is in them (the HUD fills the same lists again and again);
//   - pictures by their instance id, their size and Unity's own count of their changes (Texture.updateCount); one that is gone as none.
// Each 64-bit word is mixed in by a multiplication, a turn, a multiplication and a shift (Add). Each of them can be undone, so two
// drawings that differ in one word never have one number, and what is swapped, left out or moved comes out as different as chance
// makes it: one in 2^64. Texts are measured with the canvas's own FontMetrics, so a drawing is laid out here as it is when it is painted.
// Nothing is allocated.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.TextCore.Text;

namespace WolfArena.UI
{
    public sealed class CanvasSum : ICanvas2D
    {
        // the calls' own numbers
        const uint RECT = 1, CIRCLE = 2, ARC = 3, LINE = 4, POLYLINE = 5, MULTILINE = 6, COLORED_POLYGON = 7, POLYGON = 8, STRING = 9,
            OUTLINE = 10, TEXTURE = 11, REGION = 12, PLACE_AND_SCALE = 13, PLACE = 14, MATRIX = 15, RESET = 16;

        /// What stands for "none": no list, text or picture has it (their lengths and ids are 32 bits).
        const ulong NONE = ulong.MaxValue;

        /// Two odd 64-bit numbers without a pattern: 2^64 over the golden ratio, and the first digits of pi's fraction.
        const ulong GOLDEN = 0x9E3779B97F4A7C15UL, PI = 0x243F6A8885A308D3UL;

        readonly FontMetrics metrics;
        ulong sum;

        /// `metrics`: the canvas's own (what its texts are measured and drawn with).
        public CanvasSum(FontMetrics metrics)
        {
            this.metrics = metrics ?? throw new ArgumentNullException(nameof(metrics));
        }

        public Vector2 Size { get; private set; }

        /// The number of what was drawn since Begin.
        public ulong Value => sum;

        /// A new drawing on a canvas of `size` canvas units at `pixelsPerPoint`, which was given fonts `fonts` times so far.
        public void Begin(Vector2 size, float pixelsPerPoint, int fonts)
        {
            Size = size;
            sum = PI;
            Add(size);
            Add(Pair(Bits(pixelsPerPoint), fonts));
        }

        // ------------------------------------------------------------------------------------------- adding up

        void Add(ulong word)
        {
            ulong x = sum ^ (word * GOLDEN);
            x = ((x << 29) | (x >> 35)) * PI;
            sum = x ^ (x >> 32);
        }

        static int Bits(float f) => BitConverter.SingleToInt32Bits(f);

        static ulong Pair(int a, int b) => ((ulong)(uint)a << 32) | (uint)b;

        void Add(Vector2 v) => Add(Pair(Bits(v.x), Bits(v.y)));

        void Add(float a, float b) => Add(Pair(Bits(a), Bits(b)));

        void Add(Rect r)
        {
            Add(r.x, r.y);
            Add(r.width, r.height);
        }

        void Add(Color c)
        {
            Add(c.r, c.g);
            Add(c.b, c.a);
        }

        /// A call's first word: its own number, its two switches and its width.
        void Call(uint call, bool filled, bool antialiased, float width)
            => Add(((ulong)(uint)Bits(width) << 32) | call | (filled ? 0x100u : 0u) | (antialiased ? 0x200u : 0u));

        void Add(string text)
        {
            if (text == null)
            {
                Add(NONE);
                return;
            }
            int n = text.Length, i = 0;
            Add((ulong)(uint)n);
            for (; i + 4 <= n; i += 4)
                Add(text[i] | ((ulong)text[i + 1] << 16) | ((ulong)text[i + 2] << 32) | ((ulong)text[i + 3] << 48));
            if (i == n)
                return;
            ulong rest = 0;
            for (int at = 0; i < n; i++, at += 16)
                rest |= (ulong)text[i] << at;
            Add(rest);
        }

        void Add(IReadOnlyList<Vector2> points)
        {
            if (points == null)
            {
                Add(NONE);
                return;
            }
            int n = points.Count;
            Add((ulong)(uint)n);
            // (the two kinds the HUD draws with, each read as it is: a call through the interface for each point costs more)
            if (points is Vector2[] array)
                for (int i = 0; i < n; i++)
                    Add(array[i]);
            else if (points is List<Vector2> list)
                for (int i = 0; i < n; i++)
                    Add(list[i]);
            else
                for (int i = 0; i < n; i++)
                    Add(points[i]);
        }

        void Add(IReadOnlyList<Color> colors)
        {
            if (colors == null)
            {
                Add(NONE);
                return;
            }
            int n = colors.Count;
            Add((ulong)(uint)n);
            for (int i = 0; i < n; i++)
                Add(colors[i]);
        }

        void Add(Texture texture)
        {
            if (texture == null)
            {
                Add(NONE);
                return;
            }
            Add(Pair(texture.GetInstanceID(), (int)texture.updateCount));
            Add(Pair(texture.width, texture.height));
        }

        void AddText(uint call, string fontKind, Vector2 pos, string text, HAlign align, float width, int fontSize, int outlineSize, Color color)
        {
            Call(call, false, false, width);
            Add(Pair((int)align, fontSize));
            Add(pos);
            Add(color);
            FontAsset font = metrics.Font(fontKind);
            Add(Pair(font != null ? font.GetInstanceID() : 0, outlineSize));
            Add(fontKind);
            Add(text);
        }

        // ---------------------------------------------------------------------------------- ICanvas2D: the calls

        public void DrawRect(Rect rect, Color color, bool filled = true, float width = -1f, bool antialiased = false)
        {
            Call(RECT, filled, antialiased, width);
            Add(rect);
            Add(color);
        }

        public void DrawCircle(Vector2 center, float radius, Color color, bool filled = true, float width = -1f, bool antialiased = false)
        {
            Call(CIRCLE, filled, antialiased, width);
            Add(center);
            Add(radius, 0f);
            Add(color);
        }

        public void DrawArc(Vector2 center, float radius, float startAngle, float endAngle, int pointCount, Color color, float width = -1f, bool antialiased = false)
        {
            Call(ARC, false, antialiased, width);
            Add(center);
            Add(Pair(Bits(radius), pointCount));
            Add(startAngle, endAngle);
            Add(color);
        }

        public void DrawLine(Vector2 from, Vector2 to, Color color, float width = -1f, bool antialiased = false)
        {
            Call(LINE, false, antialiased, width);
            Add(from);
            Add(to);
            Add(color);
        }

        public void DrawPolyline(IReadOnlyList<Vector2> points, Color color, float width = -1f, bool antialiased = false)
        {
            Call(POLYLINE, false, antialiased, width);
            Add(points);
            Add(color);
        }

        public void DrawMultiline(IReadOnlyList<Vector2> points, Color color, float width = -1f, bool antialiased = false)
        {
            Call(MULTILINE, false, antialiased, width);
            Add(points);
            Add(color);
        }

        public void DrawColoredPolygon(IReadOnlyList<Vector2> points, Color color)
        {
            Add(COLORED_POLYGON);
            Add(points);
            Add(color);
        }

        public void DrawPolygon(IReadOnlyList<Vector2> points, IReadOnlyList<Color> colors)
        {
            Add(POLYGON);
            Add(points);
            Add(colors);
        }

        public void DrawString(string fontKind, Vector2 pos, string text, HAlign align, float width, int fontSize, Color color)
            => AddText(STRING, fontKind, pos, text, align, width, fontSize, 0, color);

        public void DrawStringOutline(string fontKind, Vector2 pos, string text, HAlign align, float width, int fontSize, int outlineSize, Color color)
            => AddText(OUTLINE, fontKind, pos, text, align, width, fontSize, outlineSize, color);

        public void DrawTextureRect(Texture texture, Rect rect, Color modulate)
        {
            Add(TEXTURE);
            Add(texture);
            Add(rect);
            Add(modulate);
        }

        public void DrawTextureRectRegion(Texture texture, Rect rect, Rect srcRect, Color modulate)
        {
            Add(REGION);
            Add(texture);
            Add(rect);
            Add(srcRect);
            Add(modulate);
        }

        public void DrawSetTransform(Vector2 position, float rotation, Vector2 scale)
        {
            Call(PLACE_AND_SCALE, false, false, rotation);
            Add(position);
            Add(scale);
        }

        public void DrawSetTransform(Vector2 position, float rotation = 0f)
        {
            Call(PLACE, false, false, rotation);
            Add(position);
        }

        public void DrawSetTransformMatrix(Transform2D transform)
        {
            Add(MATRIX);
            Add(transform.X);
            Add(transform.Y);
            Add(transform.Origin);
        }

        public void ResetTransform() => Add(RESET);

        // ------------------------------------------------------------------- ICanvas2D: what a drawing asks about its texts

        public float StringWidth(string fontKind, string text, int fontSize)
            => string.IsNullOrEmpty(text) ? 0f : metrics.StringWidth(fontKind, text, fontSize);

        public float FontAscent(string fontKind, int fontSize) => metrics.Ascent(fontKind, fontSize);

        public float FontDescent(string fontKind, int fontSize) => metrics.Descent(fontKind, fontSize);
    }
}
