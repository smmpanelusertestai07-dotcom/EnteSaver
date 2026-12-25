// unity/arena STEP 2b (the TRAINING GROUND on the world lane's map): CARGO CAGE's static colliders, the world lane's
// engine-free table (Core.Rules.Map.MapColliders: Godot's own build of map_builder.gd at the pin, read back), as the
// world fighter.gd's movement steps through, on the phone and on the match server alike.
using System;
using WolfArena.Core.Rules.Map;

namespace WolfArena.Core.Rules.Motion
{
    /// <summary>
    /// The map's boxes as FighterMotion's world: every box of MapColliders on MotionWorld.LayerWorld (map_builder.gd
    /// _body: Fighter.LAYER_WORLD), at its own index (MotionWorld index k is MapColliders.Boxes[k]), with its centre, half
    /// size and three axes as Godot's physics space holds them (single precision: the table's numbers are Godot's floats);
    /// after them the low steps round its pallets (MapSteps, on LayerStep), as the match server's world has them.
    /// The two spawn barriers (MapBox.Barrier) start as Godot builds them, disabled; SetBarriers switches them
    /// (MapBox.Solid). Godot's set_barriers switches the shapes with set_deferred, so a switch counts from the next
    /// physics step: the arena makes it at the start of that step, before the fighters move.
    /// </summary>
    public static class MapWorld
    {
        /// <summary>The boxes of a world Build makes: the map's and their steps.</summary>
        public static int Count => MapColliders.COUNT + MapSteps.Boxes.Length;

        /// <summary>A new world of the map's boxes, the barriers solid when `barriersOn`; without `steps` the map as Godot has it.</summary>
        public static MotionWorld Build(bool barriersOn = false, bool steps = true)
        {
            var world = new MotionWorld();
            Add(world, MapColliders.Boxes, MotionWorld.LayerWorld, barriersOn);
            if (steps)
                Add(world, MapSteps.Boxes, MotionWorld.LayerStep, barriersOn);
            return world;
        }

        static void Add(MotionWorld world, ReadOnlySpan<MapBox> boxes, int layer, bool barriersOn)
        {
            for (int i = 0; i < boxes.Length; i++)
            {
                MapBox b = boxes[i];
                int k = world.AddBox(V(b.Cx, b.Cy, b.Cz), V(b.Hx, b.Hy, b.Hz), V(b.Xx, b.Xy, b.Xz), V(b.Yx, b.Yy, b.Yz),
                    V(b.Zx, b.Zy, b.Zz), layer);
                if (k != b.Index)
                    throw new InvalidOperationException("WolfArena: MapColliders box " + b.Index + " went to the world's slot " + k);
                if (!b.Solid(barriersOn))
                    world.SetSolid(k, false);
            }
        }

        /// <summary>Switches the spawn barriers of a world Build made: solid while `on` (the PREP of every round).</summary>
        public static void SetBarriers(MotionWorld world, bool on)
        {
            if (world == null)
                throw new ArgumentNullException(nameof(world));
            ReadOnlySpan<MapBox> boxes = MapColliders.Boxes;
            for (int i = 0; i < boxes.Length; i++)
                if (boxes[i].Barrier)
                    world.SetSolid(boxes[i].Index, boxes[i].Solid(on));
        }

        /// <summary>Whether the spawn barriers of a world Build made are solid now.</summary>
        public static bool BarriersOn(MotionWorld world)
        {
            if (world == null)
                throw new ArgumentNullException(nameof(world));
            ReadOnlySpan<MapBox> boxes = MapColliders.Boxes;
            for (int i = 0; i < boxes.Length; i++)
                if (boxes[i].Barrier)
                    return world.IsSolid(boxes[i].Index);
            return false;
        }

        static GVec3 V(double x, double y, double z) => new GVec3((float)x, (float)y, (float)z);
    }
}
