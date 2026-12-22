// loading.gd gradient_text_material: a big title's two-colour fade (results_screen.gd: VICTORY, DEFEAT, DRAW, INVALID).
//   Godot      a canvas_item shader on the label colours every pixel of the letters' fill, mix(top, bottom,
//              smoothstep(0.25, 0.8, y / height)), y down from the label's top edge; the dark outline and the shadow
//              keep their colours.
//   here       UI Toolkit draws a letter as one quad and blends the tints of its four corners over it (the fill's only:
//              the outline and the shadow have colours of their own). So the corners get the straight ramp nearest to
//              Godot's curve (least squares) between the letters' top and bottom edges: the same two colours and the
//              same fade, a channel at most 0.12 off at a letter's edge. Set as the text's mesh is made, not per frame.
//              The label's own colour is multiplied over it: white, as Godot's label is.
using Unity.Collections;
using UnityEngine;
using UnityEngine.UIElements;

namespace WolfArena.UI
{
    public sealed class GradientText
    {
        /// <summary>The shader's smoothstep: where the fade begins and ends, in parts of `height`.</summary>
        public const float FADE_FROM = 0.25f;
        public const float FADE_TO = 0.8f;

        readonly Color top, bottom;
        readonly float start, slope;

        /// <summary>A label's letters fading from `top` to `bottom` over `height` px of it (gradient_text_material); the letters
        /// reach from `from` to `to` px below the label's top edge.</summary>
        public static Label Set(Label l, Color top, Color bottom, float height, float from, float to)
        {
            l.PostProcessTextVertices = new GradientText(top, bottom, height, from, to).Paint;
            return l;
        }

        public GradientText(Color top, Color bottom, float height, float from, float to)
        {
            this.top = top;
            this.bottom = bottom;
            const int STEPS = 32;
            float middle = (from + to) * 0.5f, mean = 0f, part = 0f, whole = 0f;
            for (int i = 0; i <= STEPS; i++)
            {
                float y = Mathf.Lerp(from, to, i / (float)STEPS), m = Mix(y, height);
                mean += m / (STEPS + 1);
                part += (y - middle) * m;
                whole += (y - middle) * (y - middle);
            }
            slope = part / whole;
            start = mean - slope * middle;
        }

        /// <summary>The shader's mix of the two colours (0 the first, 1 the second), `y` px below the label's top edge.</summary>
        public static float Mix(float y, float height)
        {
            float t = Mathf.Clamp01((Mathf.Clamp01(y / height) - FADE_FROM) / (FADE_TO - FADE_FROM));
            return t * t * (3f - 2f * t);
        }

        /// <summary>The ramp's colour `y` px below the label's top edge (above and below the letters it goes on, so that it is straight
        /// between a quad's corners, which lie a little outside its letter).</summary>
        public Color At(float y) => Color.LerpUnclamped(top, bottom, start + slope * y);

        void Paint(TextElement.GlyphsEnumerable glyphs)
        {
            foreach (TextElement.Glyph glyph in glyphs) Paint(glyph.vertices);
        }

        /// <summary>One letter's corners tinted, their alpha kept.</summary>
        public void Paint(NativeSlice<Vertex> corners)
        {
            for (int i = 0; i < corners.Length; i++)
            {
                Vertex v = corners[i];
                Color32 c = At(v.position.y);           // (each channel held within 0 to 1)
                c.a = v.tint.a;
                v.tint = c;
                corners[i] = v;
            }
        }
    }
}
