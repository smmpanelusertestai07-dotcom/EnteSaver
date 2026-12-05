// World lane (lanes/world.txt, OWNER CHANGE 5 Dec 22:40 IST): the map's static colliders as engine-free data, for
// the movement the phone and the match server share (FighterMotion, Core.Rules) and for the server's own copy
// (Goldens/World/map_colliders.json, the same numbers). MapColliders holds the table, generated from the Godot
// dump; this file is the record it is made of. Unity colliders stay for the camera, effects and visuals.
namespace WolfArena.Core.Rules.Map
{
    /// One box collider of the map, as Godot builds it: map_builder.gd _body() makes a StaticBody3D on
    /// Fighter.LAYER_WORLD (collision mask 0) holding one CollisionShape3D with a BoxShape3D; _collider() puts it
    /// under the navigation region, _barrier_half() under Decor. Godot space: right-handed, +Y up, -Z forward,
    /// metres, radians (GodotSpace converts where a Unity Transform is read or written).
    /// A point p is inside the box when |dot(p - centre, axis)| <= half along each of its three own axes
    /// (X = (Xx, Xy, Xz), Y = (Yx, Yy, Yz), Z = (Zx, Zy, Zz): the columns of the box's Godot basis, unit length,
    /// at right angles).
    public readonly struct MapBox
    {
        /// The box's place in Goldens/World/map_dump.json "colliders": the order Godot made them.
        public readonly int Index;
        /// The centre (the collision shape's global origin).
        public readonly double Cx, Cy, Cz;
        /// Half the BoxShape3D's size, along the box's own X, Y and Z axes.
        public readonly double Hx, Hy, Hz;
        /// The box's own X axis in Godot space (its basis' x column).
        public readonly double Xx, Xy, Xz;
        /// The box's own Y axis (its basis' y column); (0, 1, 0) unless Tilted.
        public readonly double Yx, Yy, Yz;
        /// The box's own Z axis (its basis' z column); level for every box of this map, ramps included.
        public readonly double Zx, Zy, Zz;
        /// The box's heading about +Y in radians, atan2(Zx, Zz) (in -PI..PI). An untilted box is exactly
        /// Basis(Vector3.UP, Yaw): X = (cos, 0, -sin), Z = (sin, 0, cos).
        public readonly double Yaw;
        /// The box leans (a ramp, the leaning container): its axes are not a turn about +Y only, so Yaw alone does
        /// not place it; use the axes.
        public readonly bool Tilted;
        /// A spawn barrier (map_builder.gd _barrier_half: one box at each spawn alcove's mouth). It is solid only
        /// while the barriers are on; see Solid.
        public readonly bool Barrier;

        public MapBox(int index, double cx, double cy, double cz, double hx, double hy, double hz,
            double xx, double xy, double xz, double yx, double yy, double yz, double zx, double zy, double zz,
            double yaw, bool tilted, bool barrier)
        {
            Index = index;
            Cx = cx; Cy = cy; Cz = cz;
            Hx = hx; Hy = hy; Hz = hz;
            Xx = xx; Xy = xy; Xz = xz;
            Yx = yx; Yy = yy; Yz = yz;
            Zx = zx; Zy = zy; Zz = zz;
            Yaw = yaw;
            Tilted = tilted;
            Barrier = barrier;
        }

        /// Whether the box blocks movement now. Every box always does, except the two spawn barriers: Godot builds
        /// them disabled, and they block only while the barriers are on, which is the PREP phase of every round
        /// (arena.gd and team_arena.gd: _start_prep() calls map.set_barriers(true), _start_fight() calls
        /// map.set_barriers(false)). set_barriers() changes the shapes with set_deferred("disabled", ...), so a
        /// switch counts from the next physics step. A sight check skips the barriers whatever their state
        /// (map_builder.gd barrier_bodies(); arena.gd dummy_spot()).
        public bool Solid(bool barriersOn) => barriersOn || !Barrier;
    }
}
