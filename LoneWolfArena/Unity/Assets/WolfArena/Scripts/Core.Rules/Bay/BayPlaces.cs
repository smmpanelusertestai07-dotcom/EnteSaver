// The nine places of MONSOON BAY as the match asks for them: which place a point lies in, its four corners on the crest of its
// wall, the middle of its gate. All that knows the places' shape stands here and nowhere else in the match.
using System;

namespace WolfArena.Core.Rules.Bay
{
    public static class BayPlaces
    {
        public const int FIELDS = 9, CANALS = 9, RIVER = 10;      // a region: a place 0..8, the canals between them, the river
        const float HALF = 42.2f;                                 // the crest of a place's wall, m from its middle

        /// <summary>The place 0..8 whose walls a point lies in, else -1.</summary>
        public static int FieldAt(BayMap m, float x, float z)
        {
            for (int i = 0; i < m.Places.Length; i++)
                if (m.Places[i].Field >= 0 && Math.Abs(x - m.Places[i].X) < HALF && Math.Abs(z - m.Places[i].Z) < HALF)
                    return m.Places[i].Field;
            return -1;
        }

        public static BayPlace Of(BayMap m, int field)
        {
            for (int i = 0; i < m.Places.Length; i++)
                if (m.Places[i].Field == field)
                    return m.Places[i];
            throw new ArgumentOutOfRangeException(nameof(field));
        }

        /// <summary>Its four corners (x, z), clockwise from the north-west.</summary>
        public static GVec2[] Corners(BayMap m, int field)
        {
            BayPlace p = Of(m, field);
            return new[] { new GVec2(p.X - HALF, p.Z - HALF), new GVec2(p.X + HALF, p.Z - HALF), new GVec2(p.X + HALF, p.Z + HALF), new GVec2(p.X - HALF, p.Z + HALF) };
        }

        /// <summary>The middle of its gate (x, z).</summary>
        public static GVec2 Gate(BayMap m, int field)
        {
            BayPlace p = Of(m, field);
            char side = string.IsNullOrEmpty(p.Gate) ? 'N' : p.Gate[0];
            return new GVec2(p.X + (side == 'E' ? HALF : side == 'W' ? -HALF : 0f), p.Z + (side == 'S' ? HALF : side == 'N' ? -HALF : 0f));
        }

        // round all nine: field and corner (0 north-west, 1 north-east, 2 south-east, 3 south-west), clockwise
        static readonly int[] ROUND = { 0, 0, 0, 1, 1, 0, 1, 1, 2, 0, 2, 1, 2, 2, 5, 1, 5, 2, 8, 1, 8, 2, 8, 3, 7, 2, 7, 3, 6, 2, 6, 3, 6, 0, 3, 3, 3, 0, 0, 3 };

        /// <summary>The line round all nine places: outside it is the river, inside it, between the places, the canals.</summary>
        public static GVec2[] Outline(BayMap m)
        {
            var corners = new GVec2[FIELDS][];
            for (int f = 0; f < FIELDS; f++)
                corners[f] = Corners(m, f);
            var line = new GVec2[ROUND.Length / 2];
            for (int i = 0; i < line.Length; i++)
                line[i] = corners[ROUND[2 * i]][ROUND[2 * i + 1]];
            return line;
        }

        public static bool Inside(GVec2[] line, float x, float z)
        {
            bool inside = false;
            for (int i = 0, j = line.Length - 1; i < line.Length; j = i++)
                if (line[i].y > z != line[j].y > z && x < (line[j].x - line[i].x) * (z - line[i].y) / (line[j].y - line[i].y) + line[i].x)
                    inside = !inside;
            return inside;
        }
    }
}
