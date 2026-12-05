// FontMetrics (hud lane): the text sizes Canvas2D measures and draws with, from IUiFonts' FontAssets, as TextCore lays
// a line out for MeshGenerationContext.DrawText (Unity 6000.3's TextGenerator, read from its code): DrawText draws
// at round(size x scaledPixelsPerPoint) device pixels and scales the glyphs back to points, so a size's effective
// value is that rounded one over the scale; a line is the sum of its glyphs' advances at that size (TextCore also
// applies the font's "kern" pairs where the dynamic asset has loaded them: a fraction of a pixel a pair, not counted
// here); the top-left alignment puts the baseline the face's ascent line below the position DrawText is given (the
// generator's TopLeft anchor is the rect's top minus the line's ascender, y flipped for UI Toolkit). Godot's own
// sizes (Font.get_string_size, get_ascent) differ from these by FreeType's hinting and rounding: Canvas2D centres
// text on what is drawn.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.TextCore.Text;

namespace WolfArena.UI
{
    public sealed class FontMetrics : ITextMetrics
    {
        /// The fonts by UI.font kind.
        public IUiFonts Fonts { get; set; }

        /// Device pixels per canvas unit (the panel's scaledPixelsPerPoint): DrawText's sizes are whole device pixels.
        public float PixelsPerPoint { get; set; } = 1f;

        readonly uint[] one = new uint[1];
        readonly Dictionary<FontAsset, HashSet<uint>> missing = new Dictionary<FontAsset, HashSet<uint>>();

        public FontMetrics(IUiFonts fonts = null)
        {
            Fonts = fonts;
        }

        /// The kind's font asset (null without fonts).
        public FontAsset Font(string kind) => Fonts?.FontAsset(kind);

        /// ITextMetrics: the width of `text` in the kind's font at `fontSize`, as DrawText draws it.
        public float StringWidth(string fontKind, string text, int fontSize)
        {
            return Width(Font(fontKind), text, fontSize);
        }

        /// The size DrawText is given for `size` canvas units: whole device pixels.
        public float DrawSize(float size)
        {
            return Mathf.Round(size * Ppp);
        }

        /// The size text of `size` canvas units comes out at: DrawSize in canvas units.
        public float EffectiveSize(float size)
        {
            float ppp = Ppp;
            return Mathf.Round(size * ppp) / ppp;
        }

        /// How far the baseline is below the top DrawText is given (the face's ascent line at the effective size).
        public float Ascent(FontAsset font, float size)
        {
            var face = font.faceInfo;
            return face.ascentLine * Scale(face, size);
        }

        /// How far the face's descent line is below the baseline.
        public float Descent(FontAsset font, float size)
        {
            var face = font.faceInfo;
            return -face.descentLine * Scale(face, size);
        }

        public float Width(FontAsset font, string text, float size)
        {
            return text == null ? 0f : Width(font, text, 0, text.Length, size);
        }

        /// The width of text[start .. start + count - 1]: the sum of its glyphs' advances at the effective size.
        /// A dynamic font asset adds a glyph it does not have yet (as DrawText would); one the font lacks counts 0.
        public float Width(FontAsset font, string text, int start, int count, float size)
        {
            if (font == null || text == null || count <= 0)
                return 0f;
            var table = font.characterLookupTable;
            float sum = 0f;
            for (int i = start, end = start + count; i < end; i++)
            {
                uint cp = text[i];
                if (char.IsHighSurrogate(text[i]) && i + 1 < end && char.IsLowSurrogate(text[i + 1]))
                {
                    cp = (uint)char.ConvertToUtf32(text[i], text[i + 1]);
                    i++;
                }
                if (!table.TryGetValue(cp, out var ch) && !TryAdd(font, cp, out ch))
                    continue;
                sum += ch.glyph.metrics.horizontalAdvance * ch.glyph.scale * ch.scale;
                table = font.characterLookupTable;
            }
            return sum * Scale(font.faceInfo, size);
        }

        /// Whether the font draws the character (adding it to a dynamic asset).
        public bool HasGlyph(FontAsset font, char c)
        {
            return font != null && (font.characterLookupTable.ContainsKey(c) || TryAdd(font, c, out _));
        }

        bool TryAdd(FontAsset font, uint cp, out Character ch)
        {
            ch = null;
            if (!missing.TryGetValue(font, out var lacks))
            {
                lacks = new HashSet<uint>();
                missing[font] = lacks;
            }
            if (lacks.Contains(cp))
                return false;
            one[0] = cp;
            if (font.TryAddCharacters(one) && font.characterLookupTable.TryGetValue(cp, out ch))
                return true;
            lacks.Add(cp);     // asked once: a character the font lacks is not looked for every frame
            return false;
        }

        float Scale(UnityEngine.TextCore.FaceInfo face, float size)
        {
            return face.pointSize > 0 ? EffectiveSize(size) / face.pointSize * face.scale : 0f;
        }

        float Ppp => PixelsPerPoint > 0f ? PixelsPerPoint : 1f;
    }
}
