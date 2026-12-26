// The nine places of MONSOON BAY as the match asks for them: which place a point lies in, its four corners on the crest of its
// wall, the middle of its gate. All that knows the places' shape stands here and nowhere else in the match.
using System;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Core.Rules.Bay
{
    public static class BayPlaces
    {
        public const int FIELDS = 9, CANALS = 9, RIVER = 10;      // a region: a place 0..8, the canals between them, the river

        /// <summary>The place 0..8 whose walls a point lies in, else -1.</summary>
        public static int FieldAt(BayMap m, float x, float z) => m.FieldAt(x, z);

        public static BayPlace Of(BayMap m, int field)
        {
            for (int i = 0; i < m.Places.Length; i++)
                if (m.Places[i].Field == field)
                    return m.Places[i];
            throw new ArgumentOutOfRangeException(nameof(field));
        }

        /// <summary>Its four corners on the crest of its wall (x, z), clockwise from the north-west.</summary>
        public static GVec2[] Corners(BayMap m, int field) => Of(m, field).Corners;

        /// <summary>The middle of its gate (x, z).</summary>
        public static GVec2 Gate(BayMap m, int field)
        {
            BayPlace p = Of(m, field);
            return new GVec2(p.GateX, p.GateZ);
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

        // ------------------------------------------------------------------ the shore at a landing

        public const float ASHORE = 0.4f;                         // m before the landing's middle: there one stands after the hop off his boat
        public const float BOW = 2.7f, STERN = 2.3f, BEAM = 0.8f;  // the boat before and behind its middle, and to each side

        /// <summary>The way out over the water from a landing.</summary>
        public static GVec3 Out(BaySpot l) => new GVec3(-MathF.Sin(l.Yaw), 0f, -MathF.Cos(l.Yaw));

        /// <summary>Where one stands when he has hopped off his boat: on the dry bank, looking inland.</summary>
        public static GVec3 Ashore(BaySpot l)
        {
            GVec3 way = Out(l);
            return new GVec3(l.X + way.x * ASHORE, l.Y + 0.05f, l.Z + way.z * ASHORE);
        }

        /// <summary>How far out from the landing the middle of its boat comes to rest: as near as its hull touches no ground, stair or
        /// pier, whatever the map has there (`river`: the water's height).</summary>
        public static float BoatEnd(BaySpot l, MotionWorld world, float river)
        {
            GVec3 way = Out(l);
            float far = BOW + 1f;
            while (far < BOW + 12f && HullHits(l, way, far, world, river))
                far += 0.25f;
            return far;
        }

        // m along a way until the map's edge: beyond it stands only the wall that nobody sees
        static float ToEdge(float at, float way) => Math.Abs(way) < 0.001f ? 99f : ((way > 0f ? BayMap.HALF : -BayMap.HALF) - at) / way - 0.6f;

        static bool HullHits(BaySpot l, GVec3 way, float far, MotionWorld world, float river)
        {
            for (int side = -2; side <= 2; side++)
                for (int up = 0; up < 3; up++)
                {
                    float x = l.X + way.z * side * 0.5f * BEAM, z = l.Z - way.x * side * 0.5f * BEAM, y = river + 0.02f + up * 0.45f;
                    float a = Math.Min(far + STERN, Math.Min(ToEdge(x, way.x), ToEdge(z, way.z))), b = far - BOW - 0.05f;
                    if (a <= b)
                        continue;
                    GVec3 stern = new GVec3(x + way.x * a, y, z + way.z * a), bow = new GVec3(x + way.x * b, y, z + way.z * b);
                    if (world.RayHits(stern, bow, MotionWorld.LayerWorld) || world.RayHits(bow, stern, MotionWorld.LayerWorld))
                        return true;
                }
            return false;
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
