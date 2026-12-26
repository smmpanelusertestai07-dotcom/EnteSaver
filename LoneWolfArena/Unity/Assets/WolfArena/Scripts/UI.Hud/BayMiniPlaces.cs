// The big map's places on the small map (HudMinimap.DrawOn): the ones under water, the ones whose flood is told, a drop at the frame for
// one that lies outside the window, and from a place that is about to flood a dashed line to the nearest dry one.
using UnityEngine;

namespace WolfArena.UI.Hud
{
    internal sealed class BayMiniPlaces
    {
        internal static readonly Color WET = UiColor.WithAlpha(UiKit.MAP_WATER, 0.839f);       // the river's green, deeper (0.84)
        internal const double LAST_S = 10.0;                    // s: from here on the told one's edge goes bright and dim, twice a second
        internal const float DIM = 0.45f, FILL = 0.16f, TOLD_EDGE = 3f, WET_EDGE = 2f, WAY = 2f;
        internal const float EDGE_IN = 14f, DROP = 5.6f;        // the drop at the frame: 10 high
        const float DASH = 7f, GAP = 5f, FROM = 15f;            // of the line to dry ground, minimap units; it begins clear of one's arrow

        readonly Vector2[] four = new Vector2[4], five = new Vector2[5];

        /// `you`: the player (world x, z); `side`: the small map's side; `xf`: from the world to it; `o`: how solid the small map is.
        internal void Draw(ICanvas2D ci, IMapPlaces places, Transform2D xf, Vector2 you, float side, double o)
        {
            if (places == null || o < 0.05)
                return;
            var mid = new Vector2(side, side) * 0.5f;
            Vector2 from = xf.Xform(you), dry = default;
            float near = float.MaxValue;
            for (int i = 0; i < places.Count; i++)
            {
                bool wet = places.Broken(i);
                double left = wet ? -1.0 : places.Told(i);
                places.Corners(i, four);
                Vector2 middle = Vector2.zero;
                for (int c = 0; c < 4; c++)
                {
                    four[c] = five[c] = xf.Xform(four[c]);
                    middle += four[c] * 0.25f;
                }
                five[4] = five[0];
                if (!wet && left < 0.0)
                {
                    float d = (middle - from).sqrMagnitude;
                    if (d < near)
                    {
                        near = d;
                        dry = middle;
                    }
                    continue;
                }
                if (Beyond(mid, side * 0.5f - EDGE_IN))
                {
                    if (!wet)
                        AtTheFrame(ci, middle, mid, side * 0.5f - EDGE_IN, o);
                    continue;
                }
                if (wet)
                {
                    ci.DrawColoredPolygon(four, Solid(WET, WET.a * o));
                    ci.DrawPolyline(five, Solid(UiKit.TEXT, o), WET_EDGE, true);
                    continue;
                }
                bool dim = left <= LAST_S && left * 2.0 % 1.0 < 0.5;
                ci.DrawColoredPolygon(four, Solid(BayMapPage.Marigold, FILL * o));
                ci.DrawPolyline(five, Solid(BayMapPage.Marigold, (dim ? DIM : 1f) * o), TOLD_EDGE, true);
            }
            int yours = places.Yours;
            if (yours >= 0 && near < float.MaxValue && places.Told(yours) >= 0.0)
                Way(ci, from, dry, side, Solid(UiKit.TEXT, o));
        }

        /// The place in `four` has nothing within `half` of `mid`: its nearest point to it is farther (a place holds `mid` or lies round it).
        bool Beyond(Vector2 mid, float half)
        {
            bool inside = true;
            float turn = 0f;
            for (int i = 0; i < 4; i++)
            {
                Vector2 a = four[i], b = four[(i + 1) % 4] - a, to = mid - a;
                float cross = b.x * to.y - b.y * to.x;
                inside &= turn == 0f || cross * turn >= 0f;
                turn = cross != 0f ? cross : turn;
                Vector2 off = a + b * Mathf.Clamp01(Vector2.Dot(to, b) / Mathf.Max(b.sqrMagnitude, 1e-4f)) - mid;
                if (Mathf.Max(Mathf.Abs(off.x), Mathf.Abs(off.y)) <= half)
                    return false;
            }
            return !inside;
        }

        static void AtTheFrame(ICanvas2D ci, Vector2 middle, Vector2 mid, float half, double o)
        {
            Vector2 way = middle - mid;
            Vector2 at = mid + way * (half / Mathf.Max(Mathf.Max(Mathf.Abs(way.x), Mathf.Abs(way.y)), 1e-3f));
            HudNet.Drop(ci, at, DROP, Solid(BayMapPage.Marigold, o), Solid(UiKit.INK, 0.9 * o));
        }

        static void Way(ICanvas2D ci, Vector2 from, Vector2 to, float side, Color color)
        {
            Vector2 way = to - from;
            float whole = Mathf.Min(way.magnitude, side * 1.5f);
            way.Normalize();
            for (float at = FROM; at < whole; at += DASH + GAP)
                ci.DrawLine(from + way * at, from + way * Mathf.Min(at + DASH, whole), color, WAY, true);
        }

        static Color Solid(Color c, double a) => new Color(c.r, c.g, c.b, (float)a);
    }
}
