// Godot 4.7.2's Vector2 in plain C#: two 32-bit float components (Godot's real_t) and Godot's own formulas, bit for
// bit: checked against Goldens/Core/vector.json (made by Godot itself with Goldens/Core/make_core.gd). Ported from
// Godot's core/math/vector2.h and vector2.cpp.
//
// Godot Engine: MIT licence, Copyright (c) 2014-present Godot Engine contributors, (c) 2007-2014 Juan
// Linietsky, Ariel Manzur.
//
// FLOAT32: see GodotReal.cs (each operation one float32 rounding, cast back to float at every step; the C
// library's sinf / cosf / atan2f). A GDScript float (a double) narrows to float32 where Godot narrows it: an angle,
// a weight, a length or a scale passed to a Vector2 method or operator; the caller casts it ((float)weight), and
// casts its own float arithmetic too ((float)(a * b)), or Unity's Mono may pass the unrounded double in.
//
// NOT FINITE. normalized() and direction_to() of a vector with an infinity or a NaN give (0, 0) and warn as Godot
// does ("Vector2 cannot be normalized, ..."; Godot's debug builds print it, its release builds do not; the port
// sends it to the game's log). A vector whose squared length overflows float32 (finite, length INF) normalizes
// to (0, 0) without a warning, and one whose squared length underflows to 0 gives (0, 0) too: the goldens'
// edge rows.
//
// == is Godot's (each component exactly: 0.0 == -0.0, a NaN is never equal); Equals and GetHashCode are C#'s
// (a NaN equals a NaN), so a vector works as a dictionary key.
using System;

namespace WolfArena.Core
{
    /// Godot's Vector2 (32-bit components) for engine-free code. Coordinates stay in Godot's convention (2D: y
    /// goes down, UP is (0, -1)).
    public struct GVec2 : IEquatable<GVec2>
    {
        public float x, y;

        public GVec2(float x, float y)
        {
            this.x = x;
            this.y = y;
        }

        public static readonly GVec2 ZERO = new GVec2(0f, 0f);
        public static readonly GVec2 ONE = new GVec2(1f, 1f);
        public static readonly GVec2 INF = new GVec2(float.PositiveInfinity, float.PositiveInfinity);
        public static readonly GVec2 LEFT = new GVec2(-1f, 0f);
        public static readonly GVec2 RIGHT = new GVec2(1f, 0f);
        public static readonly GVec2 UP = new GVec2(0f, -1f);
        public static readonly GVec2 DOWN = new GVec2(0f, 1f);

        /// v[0] is x, v[1] is y (another index throws, where GDScript stops with "Out of bounds").
        public float this[int axis]
        {
            get
            {
                switch (axis)
                {
                    case 0: return x;
                    case 1: return y;
                    default: throw new ArgumentOutOfRangeException(nameof(axis), "a Vector2 has the axes 0 and 1");
                }
            }
            set
            {
                switch (axis)
                {
                    case 0: x = value; break;
                    case 1: y = value; break;
                    default: throw new ArgumentOutOfRangeException(nameof(axis), "a Vector2 has the axes 0 and 1");
                }
            }
        }

        // --- operators (component by component) ----------------------------------------------------------------

        public static GVec2 operator +(GVec2 a, GVec2 b) => new GVec2((float)(a.x + b.x), (float)(a.y + b.y));
        public static GVec2 operator -(GVec2 a, GVec2 b) => new GVec2((float)(a.x - b.x), (float)(a.y - b.y));
        public static GVec2 operator -(GVec2 a) => new GVec2(-a.x, -a.y);
        public static GVec2 operator *(GVec2 a, GVec2 b) => new GVec2((float)(a.x * b.x), (float)(a.y * b.y));
        public static GVec2 operator *(GVec2 a, float k) => new GVec2((float)(a.x * k), (float)(a.y * k));
        public static GVec2 operator *(float k, GVec2 a) => new GVec2((float)(a.x * k), (float)(a.y * k));
        public static GVec2 operator /(GVec2 a, GVec2 b) => new GVec2((float)(a.x / b.x), (float)(a.y / b.y));
        public static GVec2 operator /(GVec2 a, float k) => new GVec2((float)(a.x / k), (float)(a.y / k));
        public static bool operator ==(GVec2 a, GVec2 b) => a.x == b.x && a.y == b.y;
        public static bool operator !=(GVec2 a, GVec2 b) => a.x != b.x || a.y != b.y;

        public bool Equals(GVec2 other) => x.Equals(other.x) && y.Equals(other.y);
        public override bool Equals(object obj) => obj is GVec2 other && Equals(other);
        public override int GetHashCode() => unchecked(x.GetHashCode() * 397 ^ y.GetHashCode());

        // --- length and direction ------------------------------------------------------------------------------

        public float Length() => (float)MathF.Sqrt(LengthSquared());

        public float LengthSquared() => (float)((float)(x * x) + (float)(y * y));

        /// normalized(): this divided by its length; (0, 0) for a zero length and, with Godot's warning, for a
        /// vector that is not finite.
        public GVec2 Normalized()
        {
            if (!IsFinite())
            {
                GodotLog.Warn("Vector2 cannot be normalized, the elements must be finite. Making (0, 0) as a fallback.");
                return new GVec2(0f, 0f);
            }
            float l = LengthSquared();
            if (l == 0f) return new GVec2(0f, 0f);
            l = (float)MathF.Sqrt(l);
            return new GVec2((float)(x / l), (float)(y / l));
        }

        /// is_normalized(): the squared length within UNIT_EPSILON (0.001) of 1.
        public bool IsNormalized() => GodotReal.IsEqualApprox(LengthSquared(), 1f, GodotReal.UNIT_EPSILON);

        /// limit_length(len): shortened to len when longer (len 1 when not given).
        public GVec2 LimitLength(float length = 1f)
        {
            float l = Length();
            GVec2 v = this;
            if (l > 0f && length < l)
            {
                v /= l;
                v *= length;
            }
            return v;
        }

        public float Dot(GVec2 o) => (float)((float)(x * o.x) + (float)(y * o.y));

        /// cross(o): the z of the 3D cross product, x * o.y - y * o.x.
        public float Cross(GVec2 o) => (float)((float)(x * o.y) - (float)(y * o.x));

        public float DistanceTo(GVec2 o) => (float)MathF.Sqrt(DistanceSquaredTo(o));

        /// distance_squared_to(o): (x - o.x)^2 + (y - o.y)^2.
        public float DistanceSquaredTo(GVec2 o)
        {
            float dx = (float)(x - o.x);
            float dy = (float)(y - o.y);
            return (float)((float)(dx * dx) + (float)(dy * dy));
        }

        /// direction_to(to): (to - this) normalized (with normalized()'s warning when not finite).
        public GVec2 DirectionTo(GVec2 to) => new GVec2((float)(to.x - x), (float)(to.y - y)).Normalized();

        /// angle(): atan2(y, x), the angle from the +x axis.
        public float Angle() => (float)MathF.Atan2(y, x);

        /// angle_to(o): atan2(cross(o), dot(o)).
        public float AngleTo(GVec2 o) => (float)MathF.Atan2(Cross(o), Dot(o));

        /// Vector2.from_angle(angle): (cos(angle), sin(angle)).
        public static GVec2 FromAngle(float angle) => new GVec2((float)MathF.Cos(angle), (float)MathF.Sin(angle));

        public GVec2 Rotated(float angle)
        {
            float sine = (float)MathF.Sin(angle);
            float cosi = (float)MathF.Cos(angle);
            return new GVec2(
                (float)((float)(x * cosi) - (float)(y * sine)),
                (float)((float)(x * sine) + (float)(y * cosi)));
        }

        /// orthogonal(): (y, -x), turned 90 degrees counter-clockwise (in a y-down 2D view).
        public GVec2 Orthogonal() => new GVec2(y, -x);

        // --- interpolation -------------------------------------------------------------------------------------

        /// lerp(to, t): each component from + (to - from) * t.
        public GVec2 Lerp(GVec2 to, float t) => new GVec2(GodotReal.Lerp(x, to.x, t), GodotReal.Lerp(y, to.y, t));

        /// move_toward(to, delta): to when it is within delta (or closer than CMP_EPSILON), else delta along the way.
        public GVec2 MoveToward(GVec2 to, float delta)
        {
            GVec2 vd = to - this;
            float len = vd.Length();
            return len <= delta || len < GodotReal.CMP_EPSILON ? to : this + vd / len * delta;
        }

        // --- per component -------------------------------------------------------------------------------------

        public bool IsFinite() => float.IsFinite(x) && float.IsFinite(y);

        public bool IsZeroApprox() => GodotReal.IsZeroApprox(x) && GodotReal.IsZeroApprox(y);

        /// is_equal_approx(o): each component is_equal_approx (a tolerance relative to this one's component).
        public bool IsEqualApprox(GVec2 o) => GodotReal.IsEqualApprox(x, o.x) && GodotReal.IsEqualApprox(y, o.y);

        public GVec2 Abs() => new GVec2(GodotReal.Abs(x), GodotReal.Abs(y));

        public GVec2 Round() => new GVec2(GodotReal.Round(x), GodotReal.Round(y));

        public GVec2 Sign() => new GVec2(GodotReal.Sign(x), GodotReal.Sign(y));

        public GVec2 Clamp(GVec2 min, GVec2 max) => new GVec2(GodotReal.Clamp(x, min.x, max.x), GodotReal.Clamp(y, min.y, max.y));

        public GVec2 Min(GVec2 o) => new GVec2(GodotReal.Min(x, o.x), GodotReal.Min(y, o.y));

        public GVec2 Max(GVec2 o) => new GVec2(GodotReal.Max(x, o.x), GodotReal.Max(y, o.y));
    }
}
