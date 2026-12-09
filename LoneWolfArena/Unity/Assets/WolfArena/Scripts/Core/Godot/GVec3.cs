// Godot 4.7.2's Vector3 in plain C#: three 32-bit float components (Godot's real_t) and Godot's own formulas, bit
// for bit: checked against Goldens/Core/vector.json (made by Godot itself with Goldens/Core/make_core.gd). Ported
// from Godot's core/math/vector3.h, vector3.cpp and basis.cpp (rotated() goes through Basis(axis, angle)).
//
// Godot Engine: MIT licence, Copyright (c) 2014-present Godot Engine contributors, (c) 2007-2014 Juan
// Linietsky, Ariel Manzur.
//
// FLOAT32: see GodotReal.cs (each operation one float32 rounding, cast back to float at every step; the C
// library's sinf / cosf / atan2f). A GDScript float (a double) narrows to float32 where Godot narrows it; the
// caller casts it ((float)angle), and casts its own float arithmetic too ((float)(a * b)), or Unity's Mono may pass
// the unrounded double in.
//
// NOT FINITE. normalized() and direction_to() of a vector with an infinity or a NaN give (0, 0, 0) and warn as
// Godot does ("Vector3 cannot be normalized, ..."; Godot's debug builds print it, its release builds do not; the
// port sends it to the game's log).
//
// RELEASE FORMULAS. Godot's debug builds (MATH_CHECKS) refuse an axis or a normal that is not normalized:
// rotated(axis, angle) then returns the vector unchanged and slide(n) returns (0, 0, 0), each with an error. Its
// release builds, which the players run, use the formulas whatever the axis; so does the port, without an error.
//
// == is Godot's (each component exactly: 0.0 == -0.0, a NaN is never equal); Equals and GetHashCode are C#'s
// (a NaN equals a NaN), so a vector works as a dictionary key.
using System;

namespace WolfArena.Core
{
    /// Godot's Vector3 (32-bit components) for engine-free code. Coordinates stay in Godot's convention
    /// (right-handed, -Z forward) everywhere engine-free; only WolfArena.Game.GodotSpace converts.
    public struct GVec3 : IEquatable<GVec3>
    {
        public float x, y, z;

        public GVec3(float x, float y, float z)
        {
            this.x = x;
            this.y = y;
            this.z = z;
        }

        public static readonly GVec3 ZERO = new GVec3(0f, 0f, 0f);
        public static readonly GVec3 ONE = new GVec3(1f, 1f, 1f);
        public static readonly GVec3 INF = new GVec3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
        public static readonly GVec3 LEFT = new GVec3(-1f, 0f, 0f);
        public static readonly GVec3 RIGHT = new GVec3(1f, 0f, 0f);
        public static readonly GVec3 UP = new GVec3(0f, 1f, 0f);
        public static readonly GVec3 DOWN = new GVec3(0f, -1f, 0f);
        public static readonly GVec3 FORWARD = new GVec3(0f, 0f, -1f);
        public static readonly GVec3 BACK = new GVec3(0f, 0f, 1f);

        /// v[0] is x, v[1] y, v[2] z (another index throws, where GDScript stops with "Out of bounds").
        public float this[int axis]
        {
            get
            {
                switch (axis)
                {
                    case 0: return x;
                    case 1: return y;
                    case 2: return z;
                    default: throw new ArgumentOutOfRangeException(nameof(axis), "a Vector3 has the axes 0, 1 and 2");
                }
            }
            set
            {
                switch (axis)
                {
                    case 0: x = value; break;
                    case 1: y = value; break;
                    case 2: z = value; break;
                    default: throw new ArgumentOutOfRangeException(nameof(axis), "a Vector3 has the axes 0, 1 and 2");
                }
            }
        }

        // --- operators (component by component) ----------------------------------------------------------------

        public static GVec3 operator +(GVec3 a, GVec3 b) =>
            new GVec3((float)(a.x + b.x), (float)(a.y + b.y), (float)(a.z + b.z));
        public static GVec3 operator -(GVec3 a, GVec3 b) =>
            new GVec3((float)(a.x - b.x), (float)(a.y - b.y), (float)(a.z - b.z));
        public static GVec3 operator -(GVec3 a) => new GVec3(-a.x, -a.y, -a.z);
        public static GVec3 operator *(GVec3 a, GVec3 b) =>
            new GVec3((float)(a.x * b.x), (float)(a.y * b.y), (float)(a.z * b.z));
        public static GVec3 operator *(GVec3 a, float k) =>
            new GVec3((float)(a.x * k), (float)(a.y * k), (float)(a.z * k));
        public static GVec3 operator *(float k, GVec3 a) =>
            new GVec3((float)(a.x * k), (float)(a.y * k), (float)(a.z * k));
        public static GVec3 operator /(GVec3 a, GVec3 b) =>
            new GVec3((float)(a.x / b.x), (float)(a.y / b.y), (float)(a.z / b.z));
        public static GVec3 operator /(GVec3 a, float k) =>
            new GVec3((float)(a.x / k), (float)(a.y / k), (float)(a.z / k));
        public static bool operator ==(GVec3 a, GVec3 b) => a.x == b.x && a.y == b.y && a.z == b.z;
        public static bool operator !=(GVec3 a, GVec3 b) => a.x != b.x || a.y != b.y || a.z != b.z;

        public bool Equals(GVec3 other) => x.Equals(other.x) && y.Equals(other.y) && z.Equals(other.z);
        public override bool Equals(object obj) => obj is GVec3 other && Equals(other);
        public override int GetHashCode() => unchecked((x.GetHashCode() * 397 ^ y.GetHashCode()) * 397 ^ z.GetHashCode());

        // --- length and direction ------------------------------------------------------------------------------

        public float Length() => (float)MathF.Sqrt(LengthSquared());

        public float LengthSquared() => (float)((float)((float)(x * x) + (float)(y * y)) + (float)(z * z));

        /// normalized(): this divided by its length; (0, 0, 0) for a zero length and, with Godot's warning, for a
        /// vector that is not finite.
        public GVec3 Normalized()
        {
            if (!IsFinite())
            {
                GodotLog.Warn("Vector3 cannot be normalized, the elements must be finite. Making (0, 0, 0) as a fallback.");
                return new GVec3(0f, 0f, 0f);
            }
            float l = LengthSquared();
            if (l == 0f) return new GVec3(0f, 0f, 0f);
            l = (float)MathF.Sqrt(l);
            return new GVec3((float)(x / l), (float)(y / l), (float)(z / l));
        }

        /// is_normalized(): the squared length within UNIT_EPSILON (0.001) of 1.
        public bool IsNormalized() => GodotReal.IsEqualApprox(LengthSquared(), 1f, GodotReal.UNIT_EPSILON);

        /// limit_length(len): shortened to len when longer (len 1 when not given).
        public GVec3 LimitLength(float length = 1f)
        {
            float l = Length();
            GVec3 v = this;
            if (l > 0f && length < l)
            {
                v /= l;
                v *= length;
            }
            return v;
        }

        public float Dot(GVec3 o) => (float)((float)((float)(x * o.x) + (float)(y * o.y)) + (float)(z * o.z));

        public GVec3 Cross(GVec3 o) => new GVec3(
            (float)((float)(y * o.z) - (float)(z * o.y)),
            (float)((float)(z * o.x) - (float)(x * o.z)),
            (float)((float)(x * o.y) - (float)(y * o.x)));

        public float DistanceTo(GVec3 o) => (o - this).Length();

        public float DistanceSquaredTo(GVec3 o) => (o - this).LengthSquared();

        /// direction_to(to): (to - this) normalized (with normalized()'s warning when not finite).
        public GVec3 DirectionTo(GVec3 to) =>
            new GVec3((float)(to.x - x), (float)(to.y - y), (float)(to.z - z)).Normalized();

        /// angle_to(to): atan2(|cross(to)|, dot(to)), 0 to PI.
        public float AngleTo(GVec3 to) => (float)MathF.Atan2(Cross(to).Length(), Dot(to));

        /// signed_angle_to(to, axis): angle_to's angle, negative when cross(to) points against axis.
        public float SignedAngleTo(GVec3 to, GVec3 axis)
        {
            GVec3 crossTo = Cross(to);
            float unsignedAngle = (float)MathF.Atan2(crossTo.Length(), Dot(to));
            float sign = crossTo.Dot(axis);
            return sign < 0f ? -unsignedAngle : unsignedAngle;
        }

        /// rotated(axis, angle): Basis(axis, angle).xform(this), Rodrigues' rotation matrix as Godot builds it
        /// (Basis::set_axis_angle), then each row's dot with this. The axis should be normalized (see RELEASE
        /// FORMULAS above).
        public GVec3 Rotated(GVec3 axis, float angle)
        {
            float ax2 = (float)(axis.x * axis.x), ay2 = (float)(axis.y * axis.y), az2 = (float)(axis.z * axis.z);
            float cosine = (float)MathF.Cos(angle);
            float r00 = (float)(ax2 + (float)(cosine * (float)(1f - ax2)));
            float r11 = (float)(ay2 + (float)(cosine * (float)(1f - ay2)));
            float r22 = (float)(az2 + (float)(cosine * (float)(1f - az2)));
            float sine = (float)MathF.Sin(angle);
            float t = (float)(1f - cosine);
            float xyzt = (float)((float)(axis.x * axis.y) * t);
            float zyxs = (float)(axis.z * sine);
            float r01 = (float)(xyzt - zyxs);
            float r10 = (float)(xyzt + zyxs);
            xyzt = (float)((float)(axis.x * axis.z) * t);
            zyxs = (float)(axis.y * sine);
            float r02 = (float)(xyzt + zyxs);
            float r20 = (float)(xyzt - zyxs);
            xyzt = (float)((float)(axis.y * axis.z) * t);
            zyxs = (float)(axis.x * sine);
            float r12 = (float)(xyzt - zyxs);
            float r21 = (float)(xyzt + zyxs);
            // xform: each row's dot with this
            return new GVec3(
                new GVec3(r00, r01, r02).Dot(this),
                new GVec3(r10, r11, r12).Dot(this),
                new GVec3(r20, r21, r22).Dot(this));
        }

        /// slide(n): this without its part along the plane normal n, this - n * dot(n) (n should be normalized: see
        /// RELEASE FORMULAS above).
        public GVec3 Slide(GVec3 normal) => this - normal * Dot(normal);

        // --- interpolation -------------------------------------------------------------------------------------

        /// lerp(to, t): each component from + (to - from) * t.
        public GVec3 Lerp(GVec3 to, float t) =>
            new GVec3(GodotReal.Lerp(x, to.x, t), GodotReal.Lerp(y, to.y, t), GodotReal.Lerp(z, to.z, t));

        /// move_toward(to, delta): to when it is within delta (or closer than CMP_EPSILON), else delta along the way.
        public GVec3 MoveToward(GVec3 to, float delta)
        {
            GVec3 vd = to - this;
            float len = vd.Length();
            return len <= delta || len < GodotReal.CMP_EPSILON ? to : this + vd / len * delta;
        }

        // --- per component -------------------------------------------------------------------------------------

        public bool IsFinite() => float.IsFinite(x) && float.IsFinite(y) && float.IsFinite(z);

        public bool IsZeroApprox() => GodotReal.IsZeroApprox(x) && GodotReal.IsZeroApprox(y) && GodotReal.IsZeroApprox(z);

        /// is_equal_approx(o): each component is_equal_approx (a tolerance relative to this one's component).
        public bool IsEqualApprox(GVec3 o) =>
            GodotReal.IsEqualApprox(x, o.x) && GodotReal.IsEqualApprox(y, o.y) && GodotReal.IsEqualApprox(z, o.z);

        public GVec3 Abs() => new GVec3(GodotReal.Abs(x), GodotReal.Abs(y), GodotReal.Abs(z));

        public GVec3 Round() => new GVec3(GodotReal.Round(x), GodotReal.Round(y), GodotReal.Round(z));

        public GVec3 Sign() => new GVec3(GodotReal.Sign(x), GodotReal.Sign(y), GodotReal.Sign(z));

        public GVec3 Clamp(GVec3 min, GVec3 max) =>
            new GVec3(GodotReal.Clamp(x, min.x, max.x), GodotReal.Clamp(y, min.y, max.y), GodotReal.Clamp(z, min.z, max.z));

        public GVec3 Min(GVec3 o) => new GVec3(GodotReal.Min(x, o.x), GodotReal.Min(y, o.y), GodotReal.Min(z, o.z));

        public GVec3 Max(GVec3 o) => new GVec3(GodotReal.Max(x, o.x), GodotReal.Max(y, o.y), GodotReal.Max(z, o.z));
    }
}
