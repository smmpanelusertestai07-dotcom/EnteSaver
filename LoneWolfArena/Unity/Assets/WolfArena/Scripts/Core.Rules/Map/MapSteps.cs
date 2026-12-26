// The steps round the map's low things, as the match server has them (server/match/src/core/steps.js, the same boxes to
// the bit: Goldens/Match/map_steps.json holds both). Engine-free.
using System;
using System.Collections.Generic;

namespace WolfArena.Core.Rules.Map
{
    /// <summary>
    /// Low steps round the low things of the map (a pallet, two pallets on each other). The engine's own movement (GodotBody,
    /// Godot's move_and_slide) climbs an edge up to 0.128 m: a capsule of 0.36 m meets a higher one steeper than its steepest
    /// floor, a wall, and a run ended dead at a pallet 0.144 or 0.288 m high, where only a jump went on. So the world the
    /// fighters move in (MapWorld) has, round every level box on the floor between LEAST and MOST high, broad low steps that
    /// lead up to its top on all four sides: no higher than RISE each and RUN deep. They are under a fighter's feet alone
    /// (MotionWorld.LayerStep): no shot, view, grenade, push or lying body meets them. The movement stays Godot's to the bit
    /// (its recorded runs are on the map without them), a higher thing still wants a jump, and nothing is drawn: at a run a
    /// step's height goes by in two or three ticks.
    /// </summary>
    public static class MapSteps
    {
        /// <summary>A step's height, at most (0.128 m is what the movement climbs).</summary>
        public const double RISE = 0.1;
        /// <summary>A step's depth: with RISE a slope of 30 degrees under the capsule.</summary>
        public const double RUN = 0.17;
        /// <summary>Lower things are walked over as they are.</summary>
        public const double LEAST = 0.1286;
        /// <summary>Higher things are jumped on.</summary>
        public const double MOST = 0.4;

        /// <summary>The steps of MapColliders' boxes (the first map's; every map's own: MapData.Steps): the lowest and broadest of a thing first.</summary>
        public static ReadOnlySpan<MapBox> Boxes => BOXES;

        static readonly MapBox[] BOXES = Of(MapColliders.Boxes);

        /// <summary>The steps of these boxes, numbered on from them.</summary>
        public static MapBox[] Of(ReadOnlySpan<MapBox> boxes)
        {
            var steps = new List<MapBox>();
            foreach (MapBox b in boxes)
            {
                // (in Godot's own floats, as the server's table has them)
                double cy = (float)b.Cy, hx = (float)b.Hx, hy = (float)b.Hy, hz = (float)b.Hz;
                double high = hy * 2.0, foot = cy - hy;
                if (b.Barrier || b.Yy < 0.9999 || Math.Abs(foot) > 0.01 || high <= LEAST || high > MOST)
                    continue;
                int n = (int)Math.Ceiling(high / RISE - 1e-6);
                for (int k = 1; k < n; k++)
                {
                    double top = high * k / n, wide = RUN * (n - k);
                    steps.Add(new MapBox(boxes.Length + steps.Count, b.Cx, (float)(foot + top * 0.5), b.Cz,
                        (float)(hx + wide), (float)(top * 0.5), (float)(hz + wide),
                        b.Xx, b.Xy, b.Xz, b.Yx, b.Yy, b.Yz, b.Zx, b.Zy, b.Zz, b.Yaw, false, false));
                }
            }
            return steps.ToArray();
        }
    }
}
