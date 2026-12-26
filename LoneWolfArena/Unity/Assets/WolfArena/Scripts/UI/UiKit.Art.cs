// Ported from the Godot Engine 4.7.2 (GradientTexture2D, in this file: scene/resources/gradient_texture.cpp,
// gradient.h, core/math/geometry_2d.h), MIT: Copyright (c) 2014-present Godot Engine contributors (see AUTHORS.md);
// Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur. The notice ships with the game
// (Assets/WolfArena/Licences.txt, "Godot Engine").
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace WolfArena.UI
{
    /// <summary>
    /// scripts/ui.gd (pin 19eeff1) cover and gradient_rect, the art screens' backdrops (LOADING's key art and its
    /// shades), Control's anchors and offsets, which loading.gd places its screen with, and the popups' fade in.
    /// </summary>
    public static partial class UiKit
    {
        /// <summary>ui.gd cover: full-screen art (KEEP_ASPECT_COVERED: it covers the screen, cut evenly at the sides
        /// that overflow) that lets touches through.</summary>
        public static UiTextureRect Cover(Texture2D tex)
        {
            var t = new UiTextureRect();
            t.Texture = tex;
            t.StretchMode = UiTextureRect.STRETCH_KEEP_ASPECT_COVERED;
            t.pickingMode = PickingMode.Ignore;
            FullRect(t);
            return t;
        }

        static readonly List<GradientTexture2D> ramps = new List<GradientTexture2D>();

        /// <summary>
        /// ui.gd gradient_rect: a vertical (or horizontal) colour ramp, overlays that darken art. `stops` are
        /// (offset, colour) pairs in order. Godot draws a GradientTexture2D of 4 x 64 (64 x 4 across) stretched over
        /// the rect (STRETCH_SCALE); so does the port (GradientTexture2D, the same pixels). It lets touches through;
        /// the caller places it (full_rect or anchors). A page that is built again has the ramp's picture of before.
        /// </summary>
        public static UiTextureRect GradientRect(IReadOnlyList<(float offset, Color color)> stops, bool horizontal = false)
        {
            var offsets = new float[stops.Count];
            var colors = new Color[stops.Count];
            for (int i = 0; i < stops.Count; i++)
            {
                offsets[i] = stops[i].offset;
                colors[i] = stops[i].color;
            }
            int wide = horizontal ? 64 : 4;
            GradientTexture2D gt = ramps.Find(r => r.Width == wide && r.Offsets.AsSpan().SequenceEqual(offsets) && r.Colors.AsSpan().SequenceEqual(colors));
            if (gt == null)
                ramps.Add(gt = new GradientTexture2D(offsets, colors, wide, horizontal ? 4 : 64,
                    Vector2.zero, horizontal ? new Vector2(1f, 0f) : new Vector2(0f, 1f)));
            var t = new UiTextureRect();
            t.Gradient = gt;
            t.StretchMode = UiTextureRect.STRETCH_SCALE;
            t.pickingMode = PickingMode.Ignore;
            return t;
        }

        /// <summary>
        /// A Control's anchors and offsets (anchor_* and offset_*) for an element of a full-screen parent: each
        /// edge sits at its anchor's share of the parent's width (left, right) or height (top, bottom), moved by
        /// its offset in canvas pixels, as Godot places a Control (position = anchor x parent size + offset). Done
        /// with UI Toolkit's absolute position in percent and the offset as a margin (an absolute element's margin
        /// moves its edge; the right and bottom ones count inwards, so they are the offsets' negatives). Along an
        /// axis whose two anchors are the same and whose offsets are not, the control has a size of its own (the
        /// offsets' difference, whatever the parent's size): there the start edge and that size are set and the
        /// end edge is left free, and past its minimum size it grows to the right or down, as Godot's
        /// GROW_DIRECTION_END. (UI Toolkit's layout clamps an absolute element held by both edges to its minimum
        /// size before it takes the margins off: a button 340 px wide with a minimum width of 340 would come out
        /// 680 px wide.)
        /// </summary>
        public static void Anchor(VisualElement c, float anchorLeft, float anchorTop, float anchorRight, float anchorBottom,
            float offsetLeft = 0f, float offsetTop = 0f, float offsetRight = 0f, float offsetBottom = 0f)
        {
            c.style.position = Position.Absolute;
            c.style.left = Length.Percent(anchorLeft * 100f);
            c.style.top = Length.Percent(anchorTop * 100f);
            c.style.marginLeft = offsetLeft;
            c.style.marginTop = offsetTop;
            if (anchorLeft == anchorRight && offsetLeft != offsetRight)
            {
                c.style.width = offsetRight - offsetLeft;
                c.style.right = StyleKeyword.Null;
                c.style.marginRight = StyleKeyword.Null;
            }
            else
            {
                c.style.width = StyleKeyword.Null;
                c.style.right = Length.Percent((1f - anchorRight) * 100f);
                c.style.marginRight = -offsetRight;
            }
            if (anchorTop == anchorBottom && offsetTop != offsetBottom)
            {
                c.style.height = offsetBottom - offsetTop;
                c.style.bottom = StyleKeyword.Null;
                c.style.marginBottom = StyleKeyword.Null;
            }
            else
            {
                c.style.height = StyleKeyword.Null;
                c.style.bottom = Length.Percent((1f - anchorBottom) * 100f);
                c.style.marginBottom = -offsetBottom;
            }
        }

        /// <summary>
        /// How the game's popups open (lobby_dialogs.gd open_modal and quit_popup, login.gd _open_doc, the settings
        /// panel's sheets: modulate.a = 0, then create_tween().tween_property(c, "modulate:a", 1.0, seconds), linear):
        /// `c` and everything in it start clear and fade in over `seconds`, after `delay` seconds (a tween_interval
        /// first: login.gd's guest step). Done by UI Toolkit (a linear opacity transition, started once the element
        /// is first laid out so it runs from 0); nothing runs each frame.
        /// </summary>
        public static void FadeIn(VisualElement c, float seconds, float delay = 0f)
        {
            Fade(c, 0f, 1f, seconds, delay);
        }

        /// <summary>The other way (login.gd's Fade: a ColorRect over the screen whose color:a is tweened from 1 to 0
        /// over `seconds`, linear): `c` starts opaque and fades out, the same way as FadeIn.</summary>
        public static void FadeOut(VisualElement c, float seconds)
        {
            Fade(c, 1f, 0f, seconds, 0f);
        }

        static void Fade(VisualElement c, float from, float to, float seconds, float delay)
        {
            c.style.opacity = from;
            c.style.transitionProperty = new List<StylePropertyName> { new StylePropertyName("opacity") };
            c.style.transitionDuration = new List<TimeValue> { new TimeValue(seconds, TimeUnit.Second) };
            c.style.transitionTimingFunction = new List<EasingFunction> { new EasingFunction(EasingMode.Linear) };
            c.style.transitionDelay = new List<TimeValue> { new TimeValue(delay, TimeUnit.Second) };
            EventCallback<GeometryChangedEvent> start = null;
            start = _ =>
            {
                c.UnregisterCallback(start);
                c.style.opacity = to;
            };
            c.RegisterCallback(start);
        }
    }

    /// <summary>
    /// Godot's GradientTexture2D as ui.gd gradient_rect and radial_glow make it: a Gradient (its stops in order,
    /// interpolated linearly in the colours' own sRGB numbers: Godot's defaults) filled linearly from FillFrom to
    /// FillTo (FILL_LINEAR) or round FillFrom out to FillTo's distance (FILL_RADIAL: Radial) over Width x Height
    /// 8-bit pixels (use_hdr false), no repeat. Pixels() are Godot's (update_now: each pixel's
    /// offset, its colour, each channel rounded to a byte); Texture is them on the GPU, filtered
    /// linearly and clamped as Godot's canvas draws it. Ported from the Godot Engine (MIT): its notice ships as
    /// Licences.txt's Godot Engine entry.
    /// </summary>
    public sealed class GradientTexture2D
    {
        public readonly float[] Offsets;
        public readonly Color[] Colors;
        public readonly int Width;
        public readonly int Height;
        public readonly Vector2 FillFrom;
        public readonly Vector2 FillTo;
        public readonly bool Radial;
        Texture2D texture;

        public GradientTexture2D(float[] offsets, Color[] colors, int width, int height, Vector2 fillFrom, Vector2 fillTo,
            bool radial = false)
        {
            if (offsets == null || colors == null || offsets.Length != colors.Length)
                throw new ArgumentException("a gradient needs one colour per offset");
            if (width < 1 || height < 1)
                throw new ArgumentOutOfRangeException(nameof(width), "a gradient texture has at least one pixel");
            Offsets = offsets;
            Colors = colors;
            Width = width;
            Height = height;
            FillFrom = fillFrom;
            FillTo = fillTo;
            Radial = radial;
        }

        /// <summary>The pixels on the GPU (made at the first use; Unity's rows go up, Godot's down). It stays readable
        /// (a few KB) so the pixels can be read back.</summary>
        public Texture2D Texture
        {
            get
            {
                if (texture != null) return texture;
                var rows = Pixels();
                var flipped = new Color32[rows.Length];
                for (int y = 0; y < Height; y++)
                    Array.Copy(rows, y * Width, flipped, (Height - 1 - y) * Width, Width);
                texture = new Texture2D(Width, Height, TextureFormat.RGBA32, false)
                {
                    name = "gradient",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                };
                texture.SetPixels32(flipped);
                texture.Apply(false, false);
                return texture;
            }
        }

        /// <summary>The pixels as Godot's update_now makes them, row by row from the top.</summary>
        public Color32[] Pixels()
        {
            var px = new Color32[Width * Height];
            for (int y = 0; y < Height; y++)
            {
                for (int x = 0; x < Width; x++)
                    px[y * Width + x] = Rgba8(ColorAt(Offsets, Colors, OffsetAt(x, y)));
            }
            return px;
        }

        /// <summary>_get_gradient_offset_at without repeat: for FILL_LINEAR the pixel's place along the fill line
        /// (0 at FillFrom, 1 at FillTo), for FILL_RADIAL its distance from FillFrom over FillTo's; clamped.</summary>
        public float OffsetAt(int x, int y)
        {
            if (FillTo == FillFrom) return 0f;
            var pos = new Vector2(Width > 1 ? (float)x / (Width - 1) : 0f, Height > 1 ? (float)y / (Height - 1) : 0f);
            if (Radial)
            {
                var d = pos - FillFrom;
                var r = FillTo - FillFrom;
                float radial = Mathf.Sqrt(d.x * d.x + d.y * d.y) / Mathf.Sqrt(r.x * r.x + r.y * r.y);
                return radial < 0f ? 0f : radial > 1f ? 1f : radial;
            }
            // Geometry2D::get_closest_point_to_segment_uncapped
            var n = FillTo - FillFrom;
            var p = pos - FillFrom;
            float l2 = n.x * n.x + n.y * n.y;
            var closest = l2 < 1e-20f ? FillFrom : FillFrom + n * ((n.x * p.x + n.y * p.y) / l2);
            var along = closest - FillFrom;
            float ofs = Mathf.Sqrt(along.x * along.x + along.y * along.y) / Mathf.Sqrt(l2);
            if (along.x * n.x + along.y * n.y < 0f) ofs = -ofs;
            return ofs < 0f ? 0f : ofs > 1f ? 1f : ofs;
        }

        /// <summary>Gradient::get_color_at_offset (linear, sRGB): the colour at `offset`, found by Godot's binary
        /// search over the stops; before the first stop the first colour, after the last the last.</summary>
        public static Color ColorAt(IReadOnlyList<float> offsets, IReadOnlyList<Color> colors, float offset)
        {
            int n = offsets.Count;
            if (n == 0) return new Color(0f, 0f, 0f, 1f);
            int low = 0, high = n - 1, middle = 0;
            while (low <= high)
            {
                middle = (low + high) / 2;
                if (offsets[middle] > offset) high = middle - 1;
                else if (offsets[middle] < offset) low = middle + 1;
                else return colors[middle];
            }
            if (offsets[middle] > offset) middle--;
            int first = middle, second = middle + 1;
            if (second >= n) return colors[n - 1];
            if (first < 0) return colors[0];
            float w = (offset - offsets[first]) / (offsets[second] - offsets[first]);
            Color a = colors[first], b = colors[second];
            return new Color(a.r + (b.r - a.r) * w, a.g + (b.g - a.g) * w, a.b + (b.b - a.b) * w, a.a + (b.a - a.a) * w);
        }

        /// <summary>A colour as Godot 4.7.2's GradientTexture2D stores it in its 8-bit image: each channel v * 255 in
        /// float32, rounded half away from zero (Color.to_rgba32's Math::round), clamped. (Read back from Godot's
        /// own Image: 0.85 -> 217, 0.7 -> 179; a cut would give 216 and 178.)</summary>
        static Color32 Rgba8(Color c) => new Color32(Byte8(c.r), Byte8(c.g), Byte8(c.b), Byte8(c.a));

        static byte Byte8(float v)
        {
            float p = (float)(v * 255f);    // float32, as Godot's r * 255.0f
            double r = Math.Round((double)p, MidpointRounding.AwayFromZero);
            return (byte)(r < 0.0 ? 0.0 : r > 255.0 ? 255.0 : r);
        }
    }
}
