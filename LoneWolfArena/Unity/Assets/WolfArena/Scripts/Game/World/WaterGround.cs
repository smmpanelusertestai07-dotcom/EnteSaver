// The flood's ground (Tools/ported_from/flood_ring.txt: new in Unity, no Godot source): where a hall's boxes, walls and
// ramps come out of water that lies this high over its floor, seen from above. Made once with the hall from the map's own
// box colliders, a spot every quarter of a metre, as a small picture for the water's surface (Picture, Water.shader): foam
// lies there. And how far the hall's floors go (Farthest): a circle wider than that leaves no water to see.
// Unity space throughout (x, z), heights over the hall's floor (y 0).
using System.Collections.Generic;
using UnityEngine;

namespace WolfArena.Game.World
{
    public sealed class WaterGround
    {
        /// m from one spot to the next.
        public const float CELL = 0.25f;

        /// The picture's ends, m from the line where something comes out of the water: DEEP inside it is 1, NEAR outside 0.
        public const float DEEP = 0.25f;
        public const float NEAR = 0.75f;

        const float FLOOR = 0.1f;            // m: a box whose top is as near to height 0 is one of the hall's floors

        readonly float[] away;               // m from each spot to the nearest such line, less than 0 inside
        Vector2[] corners;                   // the floors' corners
        Texture2D picture;

        /// The part of the floor plan it knows: x and z, metres.
        public Rect Area { get; }
        public int Width { get; }
        public int Height { get; }

        WaterGround(Vector2 min, Vector2 max)
        {
            Vector2 middle = (min + max) * 0.5f, size = max - min;
            Width = Mathf.Max(1, Mathf.CeilToInt(size.x / CELL - 0.01f));
            Height = Mathf.Max(1, Mathf.CeilToInt(size.y / CELL - 0.01f));
            var all = new Vector2(Width * CELL, Height * CELL);
            Area = new Rect(middle - all * 0.5f, all);
            away = new float[Width * Height];
            for (int i = 0; i < away.Length; i++)
                away[i] = NEAR;
        }

        /// The hall of these colliders (MapBuilder.Colliders) with water `level` m over its floors. Barriers that are off do not
        /// count, nor what hangs over the water. `floor`: how far the hall goes (x, z) if none of them is a floor.
        public static WaterGround Of(IReadOnlyList<BoxCollider> colliders, float level, Rect floor)
        {
            var corners = new List<Vector2>();
            int n = colliders?.Count ?? 0;
            for (int i = 0; i < n; i++)
            {
                BoxCollider c = colliders[i];
                if (c == null || !c.enabled)
                    continue;
                Corners(c, out Vector3 low, out Vector3 high);
                if (Mathf.Abs(high.y) <= FLOOR)
                    Corners(corners, low.x, low.z, high.x, high.z);
            }
            if (corners.Count == 0)
                Corners(corners, floor.xMin, floor.yMin, floor.xMax, floor.yMax);
            Vector2 min = corners[0], max = min;
            foreach (Vector2 c in corners)
            {
                min = Vector2.Min(min, c);
                max = Vector2.Max(max, c);
            }
            var g = new WaterGround(min, max) { corners = corners.ToArray() };
            for (int i = 0; i < n; i++)
                if (colliders[i] != null && colliders[i].enabled)
                    g.Add(colliders[i], level);
            return g;
        }

        static void Corners(List<Vector2> into, float x0, float z0, float x1, float z1)
        {
            into.Add(new Vector2(x0, z0));
            into.Add(new Vector2(x0, z1));
            into.Add(new Vector2(x1, z0));
            into.Add(new Vector2(x1, z1));
        }

        /// The box's reach, axis by axis.
        static void Corners(BoxCollider c, out Vector3 low, out Vector3 high)
        {
            Transform t = c.transform;
            Vector3 mid = t.TransformPoint(c.center), half = c.size * 0.5f;
            Vector3 x = t.TransformVector(new Vector3(half.x, 0f, 0f)), y = t.TransformVector(new Vector3(0f, half.y, 0f)),
                z = t.TransformVector(new Vector3(0f, 0f, half.z));
            var reach = new Vector3(Mathf.Abs(x.x) + Mathf.Abs(y.x) + Mathf.Abs(z.x), Mathf.Abs(x.y) + Mathf.Abs(y.y) + Mathf.Abs(z.y),
                Mathf.Abs(x.z) + Mathf.Abs(y.z) + Mathf.Abs(z.z));
            low = mid - reach;
            high = mid + reach;
        }

        void Add(BoxCollider c, float level)
        {
            Corners(c, out Vector3 low, out Vector3 high);
            if (low.y >= level || high.y <= level + 0.02f)
                return;                                    // it hangs over the water or lies under it
            Transform t = c.transform;
            Vector3 size = t.lossyScale, mid = t.TransformPoint(c.center);
            Vector3 half = Vector3.Scale(c.size * 0.5f, new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z)));
            Quaternion back = Quaternion.Inverse(t.rotation);
            Vector3 up = back * Vector3.up;
            bool upright = Mathf.Abs(up.y) > 0.999f;
            int x0 = Mathf.Max(0, Mathf.FloorToInt((low.x - NEAR - Area.xMin) / CELL)), x1 = Mathf.Min(Width - 1, Mathf.CeilToInt((high.x + NEAR - Area.xMin) / CELL));
            int z0 = Mathf.Max(0, Mathf.FloorToInt((low.z - NEAR - Area.yMin) / CELL)), z1 = Mathf.Min(Height - 1, Mathf.CeilToInt((high.z + NEAR - Area.yMin) / CELL));
            for (int j = z0; j <= z1; j++)
                for (int i = x0; i <= x1; i++)
                {
                    // the spot on the water, in the box's own space
                    Vector3 p = back * (new Vector3(Area.xMin + (i + 0.5f) * CELL, level, Area.yMin + (j + 0.5f) * CELL) - mid);
                    float dx = Mathf.Abs(p.x) - half.x, dz = Mathf.Abs(p.z) - half.z;
                    if (!upright)
                    {
                        // a ramp or a leaning board: across its own top and bottom too, as far as the water's plane goes that way
                        float dy = (Mathf.Abs(p.y) - half.y) / Mathf.Max(Mathf.Sqrt(1f - up.y * up.y), 0.05f);
                        dx = Mathf.Max(dx, dy);
                    }
                    float ox = Mathf.Max(dx, 0f), oz = Mathf.Max(dz, 0f);
                    float d = dx > 0f || dz > 0f ? Mathf.Sqrt(ox * ox + oz * oz) : Mathf.Max(dx, dz);
                    int at = j * Width + i;
                    if (d < away[at])
                        away[at] = d;
                }
        }

        /// m from the spot nearest to x, z to the line where something comes out of the water (NEAR: farther), less than 0 inside it.
        public float Away(float x, float z) => away[Mathf.Clamp(Mathf.FloorToInt((z - Area.yMin) / CELL), 0, Height - 1) * Width
            + Mathf.Clamp(Mathf.FloorToInt((x - Area.xMin) / CELL), 0, Width - 1)];

        /// m from this place of the floor plan to the farthest corner of the hall's floors.
        public float Farthest(float x, float z)
        {
            float most = 0f;
            for (int i = 0; i < corners.Length; i++)
            {
                float dx = corners[i].x - x, dz = corners[i].y - z;
                most = Mathf.Max(most, dx * dx + dz * dz);
            }
            return Mathf.Sqrt(most);
        }

        /// Water.shader's _Ground, one number a spot: how near that line is, 1 DEEP inside to 0 NEAR outside. Made once; it is
        /// this object's (Dispose).
        public Texture2D Picture()
        {
            if (picture != null)
                return picture;
            var bytes = new byte[Width * Height];
            for (int i = 0; i < bytes.Length; i++)
                bytes[i] = (byte)Mathf.RoundToInt(Mathf.Clamp01((NEAR - away[i]) / (NEAR + DEEP)) * 255f);
            picture = new Texture2D(Width, Height, TextureFormat.R8, false, true)
            {
                name = "WaterGround", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave,
            };
            picture.SetPixelData(bytes, 0);
            picture.Apply(false, !Application.isEditor);
            return picture;
        }

        /// Frees the picture.
        public void Dispose()
        {
            if (picture == null)
                return;
            if (Application.isPlaying)
                Object.Destroy(picture);
            else
                Object.DestroyImmediate(picture);
            picture = null;
        }
    }
}
