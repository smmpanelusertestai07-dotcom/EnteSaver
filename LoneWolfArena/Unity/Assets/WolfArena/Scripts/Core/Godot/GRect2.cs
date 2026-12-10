// Godot 4.7.2's Rect2 in plain C#: a position and a size of two 32-bit float components each (Godot's real_t),
// with the members the engine-free ports use so far, Godot's own formulas: checked against Goldens/Rules/
// round_rules.json's zone_start_for rows (made by Godot itself with Goldens/Rules/make_rules.gd: has_area() decides
// there, on sizes that are zero, -0.0, negative, NaN, infinite and tiny), arena_rules.json's zone_final_for rows
// (grow() and has_point() decide there, on obstacles whose grown edges lie exactly on the spot tried: the start
// edge holds it, the end edge does not) and GRect2Tests. Ported from Godot's core/math/rect2.h.
//
// Godot Engine: MIT licence, Copyright (c) 2014-present Godot Engine contributors, (c) 2007-2014 Juan
// Linietsky, Ariel Manzur.
//
// A Rect2 with a negative size is no error in Godot's release builds, which the players run: has_area() is false
// then, as for a zero or a NaN side, and has_point() answers by the same comparisons. Its debug builds print an
// error from has_point() for a negative size (not ported: the port is the release build). A member added here gets
// golden rows made by Godot first (PLAN 3.5).
//
// == is Godot's (each component exactly: 0.0 == -0.0, a NaN is never equal); Equals and GetHashCode are C#'s
// (a NaN equals a NaN), as GVec2's.
using System;

namespace WolfArena.Core
{
    /// Godot's Rect2 (32-bit components) for engine-free code: `position` and `size` in Godot's 2D convention (or,
    /// for a map's footprint, Godot's X / Z as the game's map_rect keeps it).
    public struct GRect2 : IEquatable<GRect2>
    {
        public GVec2 position, size;

        public GRect2(GVec2 position, GVec2 size)
        {
            this.position = position;
            this.size = size;
        }

        /// Rect2(x, y, width, height). A GDScript float argument narrows to float32 here, as Godot's constructor
        /// narrows it: the caller casts ((float)-27.6, not the literal -27.6f, which can round differently).
        public GRect2(float x, float y, float width, float height)
        {
            position = new GVec2(x, y);
            size = new GVec2(width, height);
        }

        /// has_area(): both sides of the size greater than 0 (a negative, zero, -0.0 or NaN side has none).
        public bool HasArea() => size.x > 0f && size.y > 0f;

        /// grow(amount): `amount` more on every side (the position moves back by it, the size grows by twice it), in
        /// float32 as Godot's grow_by. A GDScript float narrows to float32 here, as Godot's argument narrows it.
        public GRect2 Grow(float amount) => new GRect2(
            new GVec2((float)(position.x - amount), (float)(position.y - amount)),
            new GVec2((float)(size.x + (float)(amount * 2f)), (float)(size.y + (float)(amount * 2f))));

        /// has_point(p): p is not before the position and before its end (position + size, in float32) on both axes;
        /// the start edge is inside, the end edge outside, and a NaN anywhere is inside (each comparison false).
        public bool HasPoint(GVec2 p)
        {
            if (p.x < position.x)
                return false;
            if (p.y < position.y)
                return false;
            if (p.x >= (float)(position.x + size.x))
                return false;
            if (p.y >= (float)(position.y + size.y))
                return false;
            return true;
        }

        public static bool operator ==(GRect2 a, GRect2 b) => a.position == b.position && a.size == b.size;
        public static bool operator !=(GRect2 a, GRect2 b) => !(a == b);

        public bool Equals(GRect2 other) => position.Equals(other.position) && size.Equals(other.size);
        public override bool Equals(object obj) => obj is GRect2 other && Equals(other);
        public override int GetHashCode() => unchecked(position.GetHashCode() * 397 ^ size.GetHashCode());
    }
}
