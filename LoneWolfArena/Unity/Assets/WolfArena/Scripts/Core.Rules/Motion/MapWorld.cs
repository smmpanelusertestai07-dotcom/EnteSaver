// unity/arena STEP 2b (the TRAINING GROUND on the world lane's map): a map's static colliders, the engine-free table it
// has in Core.Rules.Map.Maps (CARGO CAGE's: MapColliders, Godot's own build of map_builder.gd at the pin, read back), as
// the world fighter.gd's movement steps through, on the phone and on the match server alike.
using System;
using WolfArena.Core.Rules.Map;

namespace WolfArena.Core.Rules.Motion
{
    /// <summary>
    /// A map's boxes as FighterMotion's world: every box of the map (MapData.Boxes) on MotionWorld.LayerWorld
    /// (map_builder.gd _body: Fighter.LAYER_WORLD), at its own index (MotionWorld index k is Boxes[k]), with its centre, half
    /// size and three axes as Godot's physics space holds them (single precision: the table's numbers are Godot's floats);
    /// after them the low steps round its pallets (MapData.Steps, on LayerStep), as the match server's world has them.
    /// The world says whose boxes they are (MotionWorld.Map). The map's spawn barriers (MapBox.Barrier) start as Godot builds
    /// them, disabled; SetBarriers switches them (MapBox.Solid). Godot's set_barriers switches the shapes with set_deferred, so
    /// a switch counts from the next physics step: the arena makes it at the start of that step, before the fighters move.
    /// </summary>
    public static class MapWorld
    {
        /// <summary>The boxes of the first map's world as Build makes it: the map's and their steps.</summary>
        public static int Count => CountOf(Maps.Of(Maps.First));

        /// <summary>The boxes of `map`'s world as Build makes it: the map's and their steps.</summary>
        public static int CountOf(MapData map) => map.Boxes.Length + map.Steps.Length;

        /// <summary>A new world of the first map's boxes (CARGO CAGE's), the barriers solid when `barriersOn`; without `steps` the map as Godot has it.</summary>
        public static MotionWorld Build(bool barriersOn = false, bool steps = true) => Build(Maps.Of(Maps.First), barriersOn, steps);

        /// <summary>A new world of `map`'s boxes, the barriers solid when `barriersOn`; without `steps` its boxes alone.</summary>
        public static MotionWorld Build(MapData map, bool barriersOn = false, bool steps = true)
        {
            if (map == null)
                throw new ArgumentNullException(nameof(map));
            var world = new MotionWorld { Map = map.Id };
            Add(world, map, map.Boxes, MotionWorld.LayerWorld, barriersOn);
            if (steps)
                Add(world, map, map.Steps, MotionWorld.LayerStep, barriersOn);
            return world;
        }

        static void Add(MotionWorld world, MapData map, ReadOnlySpan<MapBox> boxes, int layer, bool barriersOn)
        {
            for (int i = 0; i < boxes.Length; i++)
            {
                MapBox b = boxes[i];
                int k = world.AddBox(V(b.Cx, b.Cy, b.Cz), V(b.Hx, b.Hy, b.Hz), V(b.Xx, b.Xy, b.Xz), V(b.Yx, b.Yy, b.Yz),
                    V(b.Zx, b.Zy, b.Zz), layer);
                if (k != b.Index)
                    throw new InvalidOperationException("WolfArena: " + map.Name + ": box " + b.Index + " went to the world's slot " + k);
                if (!b.Solid(barriersOn))
                    world.SetSolid(k, false);
            }
        }

        /// <summary>Switches the spawn barriers of a world Build made: solid while `on` (the PREP of every round).</summary>
        public static void SetBarriers(MotionWorld world, bool on)
        {
            ReadOnlySpan<int> barriers = BarriersOf(world);
            for (int i = 0; i < barriers.Length; i++)
                world.SetSolid(barriers[i], on);
        }

        /// <summary>Whether the spawn barriers of a world Build made are solid now.</summary>
        public static bool BarriersOn(MotionWorld world)
        {
            ReadOnlySpan<int> barriers = BarriersOf(world);
            return barriers.Length > 0 && world.IsSolid(barriers[0]);
        }

        // the world's own map's barriers (none: a world Build did not make)
        static ReadOnlySpan<int> BarriersOf(MotionWorld world)
        {
            if (world == null)
                throw new ArgumentNullException(nameof(world));
            MapData map = Maps.Of(world.Map);
            return map != null ? map.Barriers : default;
        }

        static GVec3 V(double x, double y, double z) => new GVec3((float)x, (float)y, (float)z);
    }
}
