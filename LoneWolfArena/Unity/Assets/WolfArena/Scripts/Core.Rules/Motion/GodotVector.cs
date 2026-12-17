// The parts of Godot 4.7's Vector3 and Math the movement port needs (core/math/vector3.h, math_funcs.h), in
// single precision (real_t = float) as the engine computes them, so the port's rounding follows the engine's.
// Godot Engine: Copyright (c) 2014-present Godot Engine contributors; Copyright (c) 2007-2014 Juan Linietsky,
// Ariel Manzur. MIT licence (Assets/WolfArena/Licences.txt, "Godot Engine").
using System;

namespace WolfArena.Core.Rules.Motion
{
    /// <summary>Godot's Vector3 (real_t = float): the same operations in the same order as the engine.</summary>
    internal struct V3
    {
        public float x, y, z;

        public V3(float x, float y, float z)
        {
            this.x = x;
            this.y = y;
            this.z = z;
        }

        public static readonly V3 Zero = new V3(0f, 0f, 0f);
        public static readonly V3 Up = new V3(0f, 1f, 0f);

        public float this[int i]
        {
            get => i == 0 ? x : i == 1 ? y : z;
            set
            {
                if (i == 0)
                    x = value;
                else if (i == 1)
                    y = value;
                else
                    z = value;
            }
        }

        public static V3 operator +(V3 a, V3 b) => new V3(a.x + b.x, a.y + b.y, a.z + b.z);
        public static V3 operator -(V3 a, V3 b) => new V3(a.x - b.x, a.y - b.y, a.z - b.z);
        public static V3 operator -(V3 a) => new V3(-a.x, -a.y, -a.z);
        public static V3 operator *(V3 a, float k) => new V3(a.x * k, a.y * k, a.z * k);
        public static V3 operator *(float k, V3 a) => new V3(a.x * k, a.y * k, a.z * k);
        public static V3 operator /(V3 a, float k) => new V3(a.x / k, a.y / k, a.z / k);

        /// <summary>Vector3 == (exact, as the engine compares).</summary>
        public bool Same(V3 o) => x == o.x && y == o.y && z == o.z;

        public float Dot(V3 o) => x * o.x + y * o.y + z * o.z;

        public V3 Cross(V3 o) => new V3(y * o.z - z * o.y, z * o.x - x * o.z, x * o.y - y * o.x);

        public float LengthSquared()
        {
            float x2 = x * x, y2 = y * y, z2 = z * z;
            return x2 + y2 + z2;
        }

        public float Length()
        {
            float x2 = x * x, y2 = y * y, z2 = z * z;
            return MathF.Sqrt(x2 + y2 + z2);
        }

        /// <summary>normalized(): (0, 0, 0) for a zero or non-finite vector.</summary>
        public V3 Normalized()
        {
            if (!(IsFinite(x) && IsFinite(y) && IsFinite(z)))
                return Zero;
            float l = LengthSquared();
            if (l == 0f)
                return Zero;
            l = MathF.Sqrt(l);
            return new V3(x / l, y / l, z / l);
        }

        public V3 Slide(V3 n) => this - n * Dot(n);

        public V3 Abs() => new V3(MathF.Abs(x), MathF.Abs(y), MathF.Abs(z));

        public bool IsZeroApprox() => GodotMath.IsZeroApprox(x) && GodotMath.IsZeroApprox(y) && GodotMath.IsZeroApprox(z);

        public bool IsEqualApprox(V3 o) =>
            GodotMath.IsEqualApprox(x, o.x) && GodotMath.IsEqualApprox(y, o.y) && GodotMath.IsEqualApprox(z, o.z);

        static bool IsFinite(float f) => !float.IsNaN(f) && !float.IsInfinity(f);

        public GVec3 ToG() => new GVec3(x, y, z);

        public static V3 From(GVec3 v) => new V3(v.x, v.y, v.z);
    }

    /// <summary>
    /// Godot's Basis (real_t = float), its rows as the engine keeps them: the body's own basis, which the collision
    /// tests take the capsule through (core/math/basis.h, basis.cpp: xform, xform_inv, invert, from_euler).
    /// </summary>
    internal readonly struct GodotBasis
    {
        public readonly V3 R0, R1, R2;

        public GodotBasis(V3 r0, V3 r1, V3 r2)
        {
            R0 = r0;
            R1 = r1;
            R2 = r2;
        }

        public static readonly GodotBasis Identity = new GodotBasis(new V3(1f, 0f, 0f), new V3(0f, 1f, 0f), new V3(0f, 0f, 1f));

        /// <summary>
        /// A Node3D's basis after rotation.y = yaw (with no turn about X or Z and a unit scale): Basis::from_euler's
        /// Y rotation, rows (cos, 0, sin), (0, 1, 0), (-sin, 0, cos), the angle a float as the node keeps it.
        /// </summary>
        public static GodotBasis FromYaw(float yaw)
        {
            float c = MathF.Cos(yaw), s = MathF.Sin(yaw);
            return new GodotBasis(new V3(c, 0f, s), new V3(0f, 1f, 0f), new V3(-s, 0f, c));
        }

        /// <summary>
        /// A Node3D's basis after rotation.y = yaw with the scale (sx, 1, sz) it read back from its basis before
        /// (Basis::set_euler_scale: from_euler's Y rotation times the scale's diagonal): rows (cos * sx, 0, sin * sz),
        /// (0, 1, 0), (-sin * sx, 0, cos * sz).
        /// </summary>
        public static GodotBasis FromYawScaled(float yaw, float sx, float sz)
        {
            float c = MathF.Cos(yaw), s = MathF.Sin(yaw);
            return new GodotBasis(new V3(c * sx, 0f, s * sz), new V3(0f, 1f, 0f), new V3(-s * sx, 0f, c * sz));
        }

        /// <summary>Basis::get_scale's x and z of a basis turned about Y (its determinant positive): the lengths of
        /// its first and last columns.</summary>
        public void ScaleXZ(out float sx, out float sz)
        {
            sx = new V3(R0.x, R1.x, R2.x).Length();
            sz = new V3(R0.z, R1.z, R2.z).Length();
        }

        /// <summary>Basis::orthonormalized (orthonormalize: Gram-Schmidt over the columns x, y, z in turn).</summary>
        public GodotBasis Orthonormalized()
        {
            V3 x = new V3(R0.x, R1.x, R2.x), y = new V3(R0.y, R1.y, R2.y), z = new V3(R0.z, R1.z, R2.z);
            x = x.Normalized();
            y = (y - x * x.Dot(y)).Normalized();
            z = (z - x * x.Dot(z) - y * y.Dot(z)).Normalized();
            return new GodotBasis(new V3(x.x, y.x, z.x), new V3(x.y, y.y, z.y), new V3(x.z, y.z, z.z));
        }

        /// <summary>Basis * Basis (operator*: each row of a with b's tdotx, tdoty and tdotz).</summary>
        public static GodotBasis Mul(in GodotBasis a, in GodotBasis b) => new GodotBasis(
            new V3(b.R0.x * a.R0.x + b.R1.x * a.R0.y + b.R2.x * a.R0.z, b.R0.y * a.R0.x + b.R1.y * a.R0.y + b.R2.y * a.R0.z, b.R0.z * a.R0.x + b.R1.z * a.R0.y + b.R2.z * a.R0.z),
            new V3(b.R0.x * a.R1.x + b.R1.x * a.R1.y + b.R2.x * a.R1.z, b.R0.y * a.R1.x + b.R1.y * a.R1.y + b.R2.y * a.R1.z, b.R0.z * a.R1.x + b.R1.z * a.R1.y + b.R2.z * a.R1.z),
            new V3(b.R0.x * a.R2.x + b.R1.x * a.R2.y + b.R2.x * a.R2.z, b.R0.y * a.R2.x + b.R1.y * a.R2.y + b.R2.y * a.R2.z, b.R0.z * a.R2.x + b.R1.z * a.R2.y + b.R2.z * a.R2.z));

        /// <summary>Basis::xform: the rows dotted with v.</summary>
        public V3 Xform(V3 v) => new V3(R0.Dot(v), R1.Dot(v), R2.Dot(v));

        /// <summary>Basis::get_column(1): the basis' y axis.</summary>
        public V3 Column1() => new V3(R0.y, R1.y, R2.y);

        /// <summary>Basis::xform_inv: the columns dotted with v (the transpose's xform).</summary>
        public V3 XformInv(V3 v) => new V3(
            R0.x * v.x + R1.x * v.y + R2.x * v.z,
            R0.y * v.x + R1.y * v.y + R2.y * v.z,
            R0.z * v.x + R1.z * v.y + R2.z * v.z);

        /// <summary>Basis::inverse (invert: the cofactors over the determinant), as Transform3D::affine_inverse takes it.</summary>
        public GodotBasis Inverse()
        {
            float co0 = Cofac(R1, 1, R2, 2), co1 = Cofac(R1, 2, R2, 0), co2 = Cofac(R1, 0, R2, 1);
            float det = R0.x * co0 + R0.y * co1 + R0.z * co2;
            if (det == 0f)
                throw new InvalidOperationException("a singular basis has no inverse");
            float s = 1.0f / det;
            return new GodotBasis(
                new V3(co0 * s, Cofac(R0, 2, R2, 1) * s, Cofac(R0, 1, R1, 2) * s),
                new V3(co1 * s, Cofac(R0, 0, R2, 2) * s, Cofac(R0, 2, R1, 0) * s),
                new V3(co2 * s, Cofac(R0, 1, R2, 0) * s, Cofac(R0, 0, R1, 1) * s));
        }

        // cofac(row1, col1, row2, col2) = rows[row1][col1] * rows[row2][col2] - rows[row1][col2] * rows[row2][col1]
        static float Cofac(V3 row1, int col1, V3 row2, int col2) => row1[col1] * row2[col2] - row1[col2] * row2[col1];
    }

    /// <summary>Godot's Math functions with the engine's rules.</summary>
    internal static class GodotMath
    {
        public const double CMP_EPSILON = 0.00001;

        /// <summary>Math::acos: clamped to [-1, 1] first.</summary>
        public static float Acos(float x) => x < -1f ? (float)Math.PI : x > 1f ? 0f : MathF.Acos(x);

        public static bool IsZeroApprox(float s) => MathF.Abs(s) < (float)CMP_EPSILON;

        public static bool IsEqualApprox(float a, float b)
        {
            if (a == b)
                return true;
            float tolerance = (float)CMP_EPSILON * MathF.Abs(a);
            if (tolerance < (float)CMP_EPSILON)
                tolerance = (float)CMP_EPSILON;
            return MathF.Abs(a - b) < tolerance;
        }

        /// <summary>@GlobalScope.move_toward (GDScript's floats are doubles; SIGN of NaN is +1 as in Godot).</summary>
        public static double MoveToward(double from, double to, double delta)
        {
            double d = to - from;
            return Math.Abs(d) <= delta ? to : from + (d == 0.0 ? 0.0 : d < 0.0 ? -1.0 : 1.0) * delta;
        }
    }
}
