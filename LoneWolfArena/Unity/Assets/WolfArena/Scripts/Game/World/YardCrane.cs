// lane models: Assets/WolfArena/Scripts/Game/World/YardCrane.cs, assembly WolfArena.Game: the travelling crane under CARGO CAGE's roof,
// this game's own (the Godot game's hall has none). It is looks alone: no collider, nothing on the small map (the roof's layer), and it
// hangs so high that nobody's view from one container's roof to the other's goes through it.
using UnityEngine;

namespace WolfArena.Game.World
{
    /// A marigold beam across the hall on two rails along the walls, a bottle green hoist under it, a vermilion block and a hook on two
    /// ropes over the middle bay. One mesh in one paint that takes its colours from its corners: one draw call, on every level of the
    /// graphics. What only a near eye sees, the rails' brackets and the hoist's hanging cable, goes with the small detail of the roof,
    /// which LOW leaves out. Metres in the hall's own space (x along it, y up, z across), as MapBuilder's.
    static class YardCrane
    {
        public const string BATCH = "crane";
        const string PAINT = "barrel_paint", DETAIL = "roof_detail", IRONWORK = "purlin";

        /// The middle of the beam over the floor, half its length, half its width and half its height.
        const float Y = 7.9f, HALF = 14f, WIDE = 0.275f, HIGH = 0.35f;
        /// Where along the beam the hoist stands, and how high its block hangs.
        const float HOIST_Z = 2.5f, BLOCK_Y = 5.62f;
        /// The rails' height and how far they are from the hall's middle line; from one stiffener of the beam to the next.
        const float RAIL_Y = 6.94f, RAIL_Z = 14.1f, PANEL = 2f;

        static readonly Color Marigold = Rgb(240, 162, 28), Worn = Rgb(207, 196, 171), Green = Rgb(85, 105, 92), Vermilion = Rgb(232, 69, 44),
            Steel = Rgb(110, 125, 118), Iron = Rgb(75, 88, 82), Rope = Rgb(44, 49, 48);

        /// How light each panel of the beam is: old paint, touched up now and then.
        static readonly float[] Panels = { 0.93f, 1f, 0.96f, 1.02f, 0.94f, 1f, 0.97f, 0.92f, 1f, 0.95f, 1.01f, 0.94f };

        // the faces nobody can see are not made
        static readonly string[] NoTop = { "+y" }, NoTopNoEnds = { "+y", "+z", "-z" }, NoTopNoFoot = { "+y", "-y" }, Sides = { "+y", "-y", "+z", "-z" };

        public static void Build(MapKit kit)
        {
            Beam(kit);
            foreach (float end in new[] { -1f, 1f })
                Rail(kit, end);
            Hoist(kit);
        }

        static void Beam(MapKit kit)
        {
            float middle = Panels.Length * PANEL, tip = HALF - middle * 0.5f;
            for (int i = 0; i < Panels.Length; i++)
                Box(kit, 0f, Y, (i + 0.5f) * PANEL - middle * 0.5f, WIDE * 2f, HIGH * 2f, PANEL, Marigold * Panels[i], Sides);
            for (int i = 0; i <= Panels.Length; i++)            // the stiffeners, a hand's breadth of shade on each side
                foreach (float side in new[] { -1f, 1f })
                    Box(kit, side * WIDE, Y, i * PANEL - middle * 0.5f, 0.03f, HIGH * 1.8f, 0.07f, Marigold * 0.74f,
                        new[] { "+y", "-y", "+z", "-z", side > 0f ? "-x" : "+x" });
            foreach (float end in new[] { -1f, 1f })            // both tips are worn to the old cream
                Box(kit, 0f, Y, end * (HALF - tip * 0.5f), WIDE * 2f, HIGH * 2f, tip, Worn * 0.92f, NoTop);
            foreach (float edge in new[] { -1f, 1f })           // the flanges the hoist rolls on
                Box(kit, 0f, Y + edge * (HIGH + 0.025f), 0f, 0.74f, 0.05f, HALF * 2f - 0.8f, Marigold * 0.84f, NoTopNoEnds);
        }

        // what the beam rests on at one side of the hall: a carriage on two wheels, and the rail along the wall
        static void Rail(MapKit kit, float end)
        {
            Box(kit, 0f, 7.5f, end * RAIL_Z, 2.6f, 0.46f, 0.36f, Green, NoTop);
            foreach (float x in new[] { -1f, 1f })
                Box(kit, x, 7.2f, end * RAIL_Z, 0.32f, 0.2f, 0.14f, Iron, NoTop);
            Box(kit, 0f, RAIL_Y, end * RAIL_Z, (float)MapBuilder.HX * 2f - 0.4f, 0.3f, 0.2f, Steel, new[] { "+y", "+x", "-x", end > 0f ? "+z" : "-z" });
            foreach (double x in MapBuilder.TRUSS_X)
                kit.Box(DETAIL, IRONWORK, new Vector3(0.22f, 0.34f, 0.4f), At((float)x, RAIL_Y - 0.06f, end * (RAIL_Z + 0.28f)), 1.0, NoTopNoEnds);
        }

        static void Hoist(MapKit kit)
        {
            const float Z = HOIST_Z, FOOT = Y - HIGH - 0.05f;
            Box(kit, 0f, FOOT - 0.3f, Z, 1.2f, 0.56f, 1f, Green, NoTop);
            foreach (float side in new[] { -1f, 1f })
                Box(kit, side * 0.43f, FOOT + 0.1f, Z, 0.06f, 0.5f, 0.8f, Green * 0.84f);
            Round(kit, new Vector3(0f, FOOT - 0.58f, Z), Vector3.right, Vector3.up, 0.2f, 1.36f, 8, Iron);
            Box(kit, 0.78f, FOOT - 0.3f, Z, 0.36f, 0.34f, 0.5f, Iron, NoTop);
            float drum = FOOT - 0.7f, block = BLOCK_Y + 0.25f;
            foreach (float side in new[] { -1f, 1f })
                Box(kit, side * 0.17f, (drum + block) * 0.5f, Z, 0.035f, drum - block, 0.035f, Rope, NoTopNoFoot);
            Box(kit, 0f, BLOCK_Y, Z, 0.5f, 0.5f, 0.24f, Vermilion);
            Round(kit, new Vector3(0f, BLOCK_Y + 0.06f, Z), Vector3.forward, Vector3.up, 0.1f, 0.3f, 6, Iron);
            // the hook: a short shank and five pieces of a round, open to the left
            Box(kit, 0f, BLOCK_Y - 0.32f, Z, 0.07f, 0.16f, 0.07f, Iron, NoTopNoFoot);
            const float R = 0.13f;
            float cy = BLOCK_Y - 0.4f - R;
            for (int i = 0; i < 5; i++)
            {
                float a = (90f - 52f * (i + 0.5f)) * Mathf.Deg2Rad;
                kit.Box(BATCH, PAINT, new Vector3(0.05f, 0.14f, 0.06f), new GodotXform(GodotBasis.FromAxisAngle(new Vector3(0f, 0f, 1f), a),
                    new Vector3(Mathf.Cos(a) * R, cy + Mathf.Sin(a) * R, Z)), 1.0, null, Iron);
            }
            // the cable that follows the hoist, in loops under the beam's edge
            const int LOOPS = 6, BITS = 4;
            float from = Z + 0.6f, step = (HALF - 1.8f - from) / LOOPS;
            for (int i = 0; i < LOOPS * BITS; i++)
            {
                Vector3 a = Loop(from, step, i, BITS), b = Loop(from, step, i + 1, BITS), up = Vector3.up * 0.03f;
                foreach (float side in new[] { -1f, 1f })
                    kit.Quad(DETAIL, IRONWORK, new[] { a, b, b + up, a + up }, new Vector2[4], new Vector3(side, 0f, 0f));
            }
        }

        static Vector3 Loop(float from, float step, int bit, int bits)
        {
            float t = bit % bits / (float)bits;
            return new Vector3(0.39f, Y - HIGH - 0.06f - 1.8f * t * (1f - t), from + step * (bit / bits + t));
        }

        static Color Rgb(int r, int g, int b) => new Color(r / 255f, g / 255f, b / 255f);

        static GodotXform At(float x, float y, float z) => new GodotXform(GodotBasis.Identity, new Vector3(x, y, z));

        static void Box(MapKit kit, float x, float y, float z, float sx, float sy, float sz, Color paint, string[] skip = null)
        {
            paint.a = 1f;                                       // (a paint made darker by a number has less of that too)
            kit.Box(BATCH, PAINT, new Vector3(sx, sy, sz), At(x, y, z), 1.0, skip, paint);
        }

        // a round bar round `along` (one of the axes; `up` another), its middle at c
        static void Round(MapKit kit, Vector3 c, Vector3 along, Vector3 up, float radius, float length, int sides, Color paint)
        {
            Vector3 across = Vector3.Cross(along, up), half = along * (length * 0.5f);
            Vector3 Rim(float k) => (up * Mathf.Cos(k * 2f * Mathf.PI / sides) + across * Mathf.Sin(k * 2f * Mathf.PI / sides)) * radius;
            for (int i = 0; i < sides; i++)
            {
                Vector3 a = Rim(i), b = Rim(i + 1);
                kit.Quad(BATCH, PAINT, new[] { c + a - half, c + b - half, c + b + half, c + a + half }, new Vector2[4], Rim(i + 0.5f).normalized, paint);
                foreach (float end in new[] { -1f, 1f })
                    kit.Tri(BATCH, PAINT, c + half * end, c + half * end + a, c + half * end + b, Vector2.zero, Vector2.zero, Vector2.zero, along * end, paint);
            }
        }
    }
}
