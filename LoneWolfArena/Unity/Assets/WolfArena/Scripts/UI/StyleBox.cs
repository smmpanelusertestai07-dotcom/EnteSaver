// Ported from the Godot Engine 4.7.2 (StyleBoxFlat and StyleBox: scene/resources/style_box_flat.cpp, style_box.cpp),
// MIT: Copyright (c) 2014-present Godot Engine contributors (see AUTHORS.md); Copyright (c) 2007-2014 Juan
// Linietsky, Ariel Manzur. The notice ships with the game (Assets/WolfArena/Licences.txt, "Godot Engine").
using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace WolfArena.UI
{
    /// <summary>
    /// Godot's StyleBox (the part ui.gd uses): what a control draws behind its content, and the content margins it
    /// keeps around that content (UI Toolkit: the element's padding). UI Toolkit's own background, border and
    /// border-radius cannot draw ui.gd's look (45-degree cut corners: a StyleBoxFlat with corner_detail 1; a skew;
    /// a border on one side only), so the kit's controls draw their StyleBox themselves (UiButton, UiPanel), with
    /// Godot's own geometry (StyleBoxFlat.Draw).
    /// </summary>
    public abstract class StyleBox
    {
        /// <summary>Godot's Side enum (SIDE_LEFT ... SIDE_BOTTOM), the index of the per-side arrays.</summary>
        public enum Side { Left = 0, Top = 1, Right = 2, Bottom = 3 }

        /// <summary>content_margin_left / _top / _right / _bottom: -1 = not set (GetMargin then gives the style's own
        /// margin: a StyleBoxFlat's border width).</summary>
        public float ContentMarginLeft = -1f, ContentMarginTop = -1f, ContentMarginRight = -1f, ContentMarginBottom = -1f;

        public float GetContentMargin(Side side)
        {
            switch (side)
            {
                case Side.Left: return ContentMarginLeft;
                case Side.Top: return ContentMarginTop;
                case Side.Right: return ContentMarginRight;
                default: return ContentMarginBottom;
            }
        }

        /// <summary>StyleBox.get_margin: the content margin, or the style's own margin when it is not set.</summary>
        public float GetMargin(Side side)
        {
            float m = GetContentMargin(side);
            return m >= 0f ? m : GetStyleMargin(side);
        }

        protected virtual float GetStyleMargin(Side side) => 0f;

        /// <summary>StyleBox.get_minimum_size: the margins of both sides, across and down.</summary>
        public Vector2 GetMinimumSize()
        {
            return new Vector2(GetMargin(Side.Left) + GetMargin(Side.Right), GetMargin(Side.Top) + GetMargin(Side.Bottom));
        }

        /// <summary>Resource.duplicate(): a copy with every property.</summary>
        public StyleBox Duplicate() => (StyleBox)MemberwiseClone();

        /// <summary>StyleBox.draw: adds what the box draws for a control of `rect` (its local pixels) to `mesh`.</summary>
        public virtual void Draw(UiMesh mesh, Rect rect) { }

        /// <summary>The box painted into a control's content (UiButton's and UiPanel's, under all else of it): Draw's
        /// triangles, over `scratch` (the caller's, empty before and after); a box with a picture paints that.</summary>
        public virtual void Paint(MeshGenerationContext mgc, UiMesh scratch, Rect rect)
        {
            Draw(scratch, rect);
            scratch.Paint(mgc);
        }
    }

    /// <summary>Godot's StyleBoxEmpty: draws nothing, keeps no margin.</summary>
    public sealed class StyleBoxEmpty : StyleBox
    {
    }

    /// <summary>Godot's StyleBoxTexture as the game uses it: a part of a picture stretched over the control, under its text
    /// (texture, region_rect, modulate_color, the content margins; no texture margins, no tiling). Drawn by the controls that
    /// paint their box with StyleBox.Paint (UiButton, UiPanel).</summary>
    public sealed class StyleBoxTexture : StyleBox
    {
        public Texture Texture;
        /// <summary>region_rect, as UI Toolkit reads a picture: 0..1 of the texture, v up (Login.UvOf).</summary>
        public Rect Region = new Rect(0f, 0f, 1f, 1f);
        public Color ModulateColor = Color.white;

        public override void Paint(MeshGenerationContext mgc, UiMesh scratch, Rect rect) =>
            UiMesh.PaintTexture(mgc, Texture, rect, ModulateColor, Region);
    }

    /// <summary>
    /// Godot 4.7's StyleBoxFlat, ported with its draw geometry (scene/resources/style_box_flat.cpp: adapt_values,
    /// set_inner_corner_radius, draw_rounded_rectangle, draw): a rectangle with a corner radius per corner drawn
    /// with corner_detail segments (1 = ui.gd's straight 45-degree cut), a border width per side, a skew, and
    /// Godot's 1 px anti-aliasing fringe as vertex alpha. The shadow and expand margins are not ported (ui.gd
    /// sets neither). Ported from the Godot Engine (MIT): its notice ships as Licences.txt's Godot Engine entry.
    /// </summary>
    public sealed class StyleBoxFlat : StyleBox
    {
        // Godot's defaults (ClassDB.class_get_property_default_value): a golden lists only what differs.
        public static readonly Color DEFAULT_BG_COLOR = new Color(0.6f, 0.6f, 0.6f, 1f);
        public static readonly Color DEFAULT_BORDER_COLOR = new Color(0.8f, 0.8f, 0.8f, 1f);
        public const int DEFAULT_CORNER_DETAIL = 8;

        public Color BgColor = DEFAULT_BG_COLOR;
        public bool DrawCenter = true;
        /// <summary>skew: the x shift of the top edge against the bottom, a fraction of the height (and y alike).</summary>
        public Vector2 Skew = Vector2.zero;
        public int BorderWidthLeft, BorderWidthTop, BorderWidthRight, BorderWidthBottom;
        public Color BorderColor = DEFAULT_BORDER_COLOR;
        public bool BorderBlend;
        public int CornerRadiusTopLeft, CornerRadiusTopRight, CornerRadiusBottomRight, CornerRadiusBottomLeft;
        public int CornerDetail = DEFAULT_CORNER_DETAIL;
        public bool AntiAliasing = true;
        public float AntiAliasingSize = 1f;

        public void SetCornerRadiusAll(int radius)
        {
            CornerRadiusTopLeft = CornerRadiusTopRight = CornerRadiusBottomRight = CornerRadiusBottomLeft = radius;
        }

        public void SetBorderWidthAll(int width)
        {
            BorderWidthLeft = BorderWidthTop = BorderWidthRight = BorderWidthBottom = width;
        }

        public int GetBorderWidth(Side side)
        {
            switch (side)
            {
                case Side.Left: return BorderWidthLeft;
                case Side.Top: return BorderWidthTop;
                case Side.Right: return BorderWidthRight;
                default: return BorderWidthBottom;
            }
        }

        /// <summary>StyleBoxFlat.get_style_margin: the border width of the side.</summary>
        protected override float GetStyleMargin(Side side) => GetBorderWidth(side);

        // Godot's corner indices (CORNER_TOP_LEFT ... CORNER_BOTTOM_LEFT).
        const int TL = 0, TR = 1, BR = 2, BL = 3;
        const int LEFT = 0, TOP = 1, RIGHT = 2, BOTTOM = 3;

        // The draw's scratch (the UI runs on one thread; a repaint allocates nothing).
        static readonly float[] borderW = new float[4], cornerR = new float[4];
        static readonly float[] adaptedBorder = new float[4], adaptedCorner = new float[4];
        static readonly float[] ringRadius = new float[4], innerRadius = new float[4];
        static readonly float[] aaBorderW = new float[4], aaBorderHalf = new float[4], aaFillW = new float[4], aaFillHalf = new float[4];
        static readonly Vector2[] outerCenters = new Vector2[4], innerCenters = new Vector2[4];

        /// <summary>StyleBoxFlat.draw for a control of `rect`: the triangles and vertex colours Godot gives the
        /// canvas (canvas_item_add_triangle_array), in the same order.</summary>
        public override void Draw(UiMesh mesh, Rect rect)
        {
            bool drawBorder = BorderWidthLeft > 0 || BorderWidthTop > 0 || BorderWidthRight > 0 || BorderWidthBottom > 0;
            if (!drawBorder && !DrawCenter) return;   // (the shadow is not ported)
            Rect styleRect = rect;
            if (IsZeroApprox(styleRect.width) || IsZeroApprox(styleRect.height)) return;

            borderW[LEFT] = BorderWidthLeft;
            borderW[TOP] = BorderWidthTop;
            borderW[RIGHT] = BorderWidthRight;
            borderW[BOTTOM] = BorderWidthBottom;
            cornerR[TL] = CornerRadiusTopLeft;
            cornerR[TR] = CornerRadiusTopRight;
            cornerR[BR] = CornerRadiusBottomRight;
            cornerR[BL] = CornerRadiusBottomLeft;

            bool roundedCorners = cornerR[0] > 0 || cornerR[1] > 0 || cornerR[2] > 0 || cornerR[3] > 0;
            // Only enable antialiasing if it is actually needed. This improves performance
            // and maximizes sharpness for non-skewed StyleBoxes with sharp corners.
            bool aaOn = (roundedCorners || !(IsZeroApprox(Skew.x) && IsZeroApprox(Skew.y))) && AntiAliasing;
            bool blendOn = BorderBlend && drawBorder;

            var borderColorAlpha = new Color(BorderColor.r, BorderColor.g, BorderColor.b, 0f);
            var borderColorBlend = DrawCenter ? BgColor : borderColorAlpha;
            var borderColorInner = blendOn ? borderColorBlend : BorderColor;

            // Adapt borders (prevent weird overlapping/glitchy drawings).
            float width = Mathf.Max(styleRect.width, 0f);
            float height = Mathf.Max(styleRect.height, 0f);
            for (int i = 0; i < 4; i++) adaptedBorder[i] = 1000000f;
            AdaptValues(TOP, BOTTOM, adaptedBorder, borderW, height, height, height);
            AdaptValues(LEFT, RIGHT, adaptedBorder, borderW, width, width, width);

            // Adapt corners (prevent weird overlapping/glitchy drawings).
            for (int i = 0; i < 4; i++) adaptedCorner[i] = 1000000f;
            AdaptValues(TR, BR, adaptedCorner, cornerR, height, height - adaptedBorder[BOTTOM], height - adaptedBorder[TOP]);
            AdaptValues(TL, BL, adaptedCorner, cornerR, height, height - adaptedBorder[BOTTOM], height - adaptedBorder[TOP]);
            AdaptValues(TL, TR, adaptedCorner, cornerR, width, width - adaptedBorder[RIGHT], width - adaptedBorder[LEFT]);
            AdaptValues(BL, BR, adaptedCorner, cornerR, width, width - adaptedBorder[RIGHT], width - adaptedBorder[LEFT]);

            Rect infillRect = Grow(styleRect, -adaptedBorder[LEFT], -adaptedBorder[TOP], -adaptedBorder[RIGHT], -adaptedBorder[BOTTOM]);

            Rect borderStyleRect = styleRect;
            if (aaOn)
            {
                for (int i = 0; i < 4; i++)
                    if (borderW[i] > 0) borderStyleRect = GrowSide(borderStyleRect, i, -AntiAliasingSize);
            }

            // Create border (no AA).
            if (drawBorder && !aaOn)
                RoundedRect(mesh, borderStyleRect, adaptedCorner, borderStyleRect, infillRect, borderColorInner, BorderColor, CornerDetail, Skew, false);

            // Create infill (no AA).
            if (DrawCenter && (!aaOn || blendOn))
                RoundedRect(mesh, borderStyleRect, adaptedCorner, infillRect, infillRect, BgColor, BgColor, CornerDetail, Skew, true);

            if (!aaOn) return;

            float aa = AntiAliasingSize;
            for (int i = 0; i < 4; i++)
            {
                bool bordered = drawBorder && borderW[i] > 0;
                aaBorderW[i] = bordered ? aa : 0f;
                aaBorderHalf[i] = bordered ? aa * 0.5f : 0f;
                aaFillW[i] = bordered ? 0f : aa;
                aaFillHalf[i] = bordered ? 0f : aa * 0.5f;
            }

            if (DrawCenter)
            {
                // Infill rect, transparent side of antialiasing gradient (base infill rect enlarged by AA size)
                Rect infillAaTransparent = Grow(infillRect, aaFillHalf[LEFT], aaFillHalf[TOP], aaFillHalf[RIGHT], aaFillHalf[BOTTOM]);
                // Infill rect, opaque side of antialiasing gradient (base infill rect shrunk by AA size)
                Rect infillAaOpaque = Grow(infillAaTransparent, -aaFillW[LEFT], -aaFillW[TOP], -aaFillW[RIGHT], -aaFillW[BOTTOM]);
                if (!blendOn)
                {
                    // Create center fill, not antialiased yet
                    RoundedRect(mesh, borderStyleRect, adaptedCorner, infillAaOpaque, infillAaOpaque, BgColor, BgColor, CornerDetail, Skew, true);
                }
                if (!blendOn || !drawBorder)
                {
                    var alphaBg = new Color(BgColor.r, BgColor.g, BgColor.b, 0f);
                    // Add antialiasing on the center fill
                    RoundedRect(mesh, borderStyleRect, adaptedCorner, infillAaTransparent, infillAaOpaque, BgColor, alphaBg, CornerDetail, Skew, false);
                }
            }

            if (drawBorder)
            {
                // Inner border rect, fully-opaque side of AA gradient (base inner rect enlarged by AA size)
                Rect infillAaOpaque = Grow(infillRect, aaBorderHalf[LEFT], aaBorderHalf[TOP], aaBorderHalf[RIGHT], aaBorderHalf[BOTTOM]);
                // Inner border rect, transparent side of AA gradient (base inner rect shrunk by AA size)
                Rect infillAaTransparent = Grow(infillAaOpaque, -aaBorderW[LEFT], -aaBorderW[TOP], -aaBorderW[RIGHT], -aaBorderW[BOTTOM]);
                // Outer border rect, transparent side of AA gradient (base outer rect enlarged by AA size)
                Rect styleAaTransparent = Grow(styleRect, aaBorderHalf[LEFT], aaBorderHalf[TOP], aaBorderHalf[RIGHT], aaBorderHalf[BOTTOM]);
                // Outer border rect, fully-opaque side of AA gradient (base outer rect shrunk by AA size)
                Rect styleAaOpaque = Grow(styleAaTransparent, -aaBorderW[LEFT], -aaBorderW[TOP], -aaBorderW[RIGHT], -aaBorderW[BOTTOM]);

                // Create border.
                RoundedRect(mesh, borderStyleRect, adaptedCorner, styleAaOpaque, blendOn ? infillRect : infillAaOpaque,
                    borderColorInner, BorderColor, CornerDetail, Skew, false);
                if (!blendOn)
                {
                    // Add antialiasing on the ring inner border
                    RoundedRect(mesh, borderStyleRect, adaptedCorner, infillAaOpaque, infillAaTransparent, borderColorBlend, BorderColor, CornerDetail, Skew, false);
                }
                // Add antialiasing on the ring outer border
                RoundedRect(mesh, borderStyleRect, adaptedCorner, styleAaTransparent, styleAaOpaque, BorderColor, borderColorAlpha, CornerDetail, Skew, false);
            }
        }

        /// <summary>The box's outline for a control of `rect` with no border and no anti-aliasing: its corner points
        /// clockwise from the top-left corner's left end (corner_detail + 1 points a corner), skewed. ui.gd's
        /// chamfer_points draws the same outline for corner_detail 1.</summary>
        public int Outline(Rect rect, Vector2[] into)
        {
            for (int i = 0; i < 4; i++) borderW[i] = 0f;
            cornerR[TL] = CornerRadiusTopLeft;
            cornerR[TR] = CornerRadiusTopRight;
            cornerR[BR] = CornerRadiusBottomRight;
            cornerR[BL] = CornerRadiusBottomLeft;
            for (int i = 0; i < 4; i++) adaptedCorner[i] = 1000000f;
            float w = Mathf.Max(rect.width, 0f), h = Mathf.Max(rect.height, 0f);
            AdaptValues(TR, BR, adaptedCorner, cornerR, h, h, h);
            AdaptValues(TL, BL, adaptedCorner, cornerR, h, h, h);
            AdaptValues(TL, TR, adaptedCorner, cornerR, w, w, w);
            AdaptValues(BL, BR, adaptedCorner, cornerR, w, w, w);
            var scratch = new UiMesh();
            RoundedRect(scratch, rect, adaptedCorner, rect, rect, BgColor, BgColor, CornerDetail, Skew, true);
            int n = Math.Min(scratch.Points.Count, into.Length);
            for (int i = 0; i < n; i++) into[i] = scratch.Points[i];
            return scratch.Points.Count;
        }

        /// <summary>style_box_flat.cpp adapt_values: two opposite values that do not fit `width` together are scaled
        /// down to fit; each is at most its max.</summary>
        static void AdaptValues(int a, int b, float[] adapted, float[] values, float width, float maxA, float maxB)
        {
            if (values[a] + values[b] > width)
            {
                float factor = width / (values[a] + values[b]);
                float newValue = values[a] * factor;
                if (newValue < adapted[a]) adapted[a] = newValue;
                newValue = values[b] * factor;
                if (newValue < adapted[b]) adapted[b] = newValue;
            }
            else
            {
                adapted[a] = Mathf.Min(values[a], adapted[a]);
                adapted[b] = Mathf.Min(values[b], adapted[b]);
            }
            adapted[a] = Mathf.Min(maxA, adapted[a]);
            adapted[b] = Mathf.Min(maxB, adapted[b]);
        }

        /// <summary>style_box_flat.cpp set_inner_corner_radius: a corner inside a border is smaller by the border.</summary>
        static void InnerCornerRadius(Rect styleRect, Rect innerRect, float[] cornerRadius, float[] inner)
        {
            float borderLeft = innerRect.x - styleRect.x;
            float borderTop = innerRect.y - styleRect.y;
            float borderRight = styleRect.width - innerRect.width - borderLeft;
            float borderBottom = styleRect.height - innerRect.height - borderTop;
            inner[TL] = Mathf.Max(cornerRadius[TL] - Mathf.Min(borderTop, borderLeft), 0f);
            inner[TR] = Mathf.Max(cornerRadius[TR] - Mathf.Min(borderTop, borderRight), 0f);
            inner[BR] = Mathf.Max(cornerRadius[BR] - Mathf.Min(borderBottom, borderRight), 0f);
            inner[BL] = Mathf.Max(cornerRadius[BL] - Mathf.Min(borderBottom, borderLeft), 0f);
        }

        /// <summary>style_box_flat.cpp draw_rounded_rectangle: a filled rounded rectangle (inner points only), or a
        /// ring between ringRect (outer, outerColor) and innerRect (inner, innerColor).</summary>
        static void RoundedRect(UiMesh mesh, Rect styleRect, float[] cornerRadius, Rect ringRect, Rect innerRect,
            Color innerColor, Color outerColor, int cornerDetail, Vector2 skew, bool isFilled)
        {
            int vertOffset = mesh.Points.Count;
            int detail = cornerRadius[0] == 0f && cornerRadius[1] == 0f && cornerRadius[2] == 0f && cornerRadius[3] == 0f ? 1 : cornerDetail;
            if (detail < 1) detail = 1;
            bool drawBorder = !isFilled;

            InnerCornerRadius(styleRect, ringRect, cornerRadius, ringRadius);
            // Corner radius center points.
            outerCenters[TL] = new Vector2(ringRect.x + ringRadius[TL], ringRect.y + ringRadius[TL]);
            outerCenters[TR] = new Vector2(ringRect.x + ringRect.width - ringRadius[TR], ringRect.y + ringRadius[TR]);
            outerCenters[BR] = new Vector2(ringRect.x + ringRect.width - ringRadius[BR], ringRect.y + ringRect.height - ringRadius[BR]);
            outerCenters[BL] = new Vector2(ringRect.x + ringRadius[BL], ringRect.y + ringRect.height - ringRadius[BL]);

            InnerCornerRadius(styleRect, innerRect, cornerRadius, innerRadius);
            innerCenters[TL] = new Vector2(innerRect.x + innerRadius[TL], innerRect.y + innerRadius[TL]);
            innerCenters[TR] = new Vector2(innerRect.x + innerRect.width - innerRadius[TR], innerRect.y + innerRadius[TR]);
            innerCenters[BR] = new Vector2(innerRect.x + innerRect.width - innerRadius[BR], innerRect.y + innerRect.height - innerRadius[BR]);
            innerCenters[BL] = new Vector2(innerRect.x + innerRadius[BL], innerRect.y + innerRect.height - innerRadius[BL]);

            // Calculate the vertices (each corner from its start to its end, clockwise from the top-left).
            float quarterArc = (float)(Math.PI / 2.0);
            Vector2 center = styleRect.center;
            for (int corner = 0; corner < 4; corner++)
            {
                for (int d = 0; d <= detail; d++)
                {
                    float angle = (float)((corner + d / (double)detail) * quarterArc + Math.PI);
                    float cos = Mathf.Cos(angle), sin = Mathf.Sin(angle);
                    float x = innerRadius[corner] * cos + innerCenters[corner].x;
                    float y = innerRadius[corner] * sin + innerCenters[corner].y;
                    mesh.AddVertex(new Vector2(x - skew.x * (y - center.y), y - skew.y * (x - center.x)), innerColor);
                    if (drawBorder)
                    {
                        x = ringRadius[corner] * cos + outerCenters[corner].x;
                        y = ringRadius[corner] * sin + outerCenters[corner].y;
                        mesh.AddVertex(new Vector2(x - skew.x * (y - center.y), y - skew.y * (x - center.x)), outerColor);
                    }
                }
            }

            int ringVertCount = 4 * (detail + 1);
            if (drawBorder)
            {
                // The ring: inner and outer points alternate; two triangles between each pair and the next.
                int vertCount = ringVertCount * 2;
                for (int i = 0; i < vertCount; i++)
                    mesh.AddTriangle(vertOffset + i, vertOffset + (i + 2) % vertCount, vertOffset + (i + 1) % vertCount);
            }
            else
            {
                // Compute the triangles pattern to draw the rounded rectangle.
                // Consists of vertical stripes of two triangles each.
                int stripes = ringVertCount / 2 - 1;
                int last = ringVertCount - 1;
                for (int i = 0; i < stripes; i++)
                {
                    mesh.AddTriangle(vertOffset + i, vertOffset + last - i - 1, vertOffset + i + 1);
                    mesh.AddTriangle(vertOffset + i, vertOffset + last - i, vertOffset + last - 1 - i);
                }
            }
        }

        /// <summary>Rect2.grow_individual.</summary>
        static Rect Grow(Rect r, float left, float top, float right, float bottom)
        {
            return new Rect(r.x - left, r.y - top, r.width + left + right, r.height + top + bottom);
        }

        /// <summary>Rect2.grow_side.</summary>
        static Rect GrowSide(Rect r, int side, float amount)
        {
            return Grow(r, side == LEFT ? amount : 0f, side == TOP ? amount : 0f, side == RIGHT ? amount : 0f, side == BOTTOM ? amount : 0f);
        }

        /// <summary>Math::is_zero_approx (CMP_EPSILON 0.00001).</summary>
        static bool IsZeroApprox(float v) => Mathf.Abs(v) < 0.00001f;
    }
}
