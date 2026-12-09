// Godot 4.7.2's maths on real_t, its 32-bit float (Godot's Vector2, Vector3 and Color components), for GVec2,
// GVec3 and GColor: the float overloads of Math::is_equal_approx, is_zero_approx, lerp, abs and round, the
// SIGN / MIN / MAX / CLAMP templates and C's float -> int conversion, bit for bit (Goldens/Core/vector.json and
// color.json, made by Godot itself with Goldens/Core/make_core.gd). Ported from Godot's core/math/math_funcs.h,
// core/math/math_defs.h and core/typedefs.h.
//
// Godot Engine: MIT licence, Copyright (c) 2014-present Godot Engine contributors, (c) 2007-2014 Juan
// Linietsky, Ariel Manzur.
//
// FLOAT32. Every operation here and in GVec2 / GVec3 / GColor is one IEEE float32 operation, as Godot's are
// (its official builds do not fuse a * b + c into one rounding on x86-64, where the goldens are made), so every
// float step is cast back to float, MathF results included: C# lets a runtime keep a float intermediate in more
// precision, and Unity's Mono (the Editor's runtime: EditMode, PlayMode, Play in the Editor) keeps it in double,
// where .NET and IL2CPP round each step. An explicit cast is the one thing C# promises rounds to float32, and a
// double rounded once to float32 is the float32 answer of +, -, *, / and sqrt (a double holds more than twice
// float32's bits), so (float)((float)(x * x) + (float)(y * y)) is Godot's x * x + y * y on every runtime, its
// overflows to INF included. GVecTests.EveryStepIsRoundedToFloat32 checks it; Core.Tests' EditMode run (Mono) is
// the run that catches a missing cast, as .NET and IL2CPP round each step anyway. MathF.Sqrt is IEEE's correctly
// rounded square root, as C's sqrtf; MathF.Sin, Cos and Atan2 call the C library's sinf, cosf and atan2f (.NET,
// Unity's Mono and IL2CPP alike), as Godot's Math::sin, cos and atan2 do, so they give what Godot gives on the same
// machine. MathF.Abs and MathF.Round are not used: Godot's abs clears the sign bit (NaN included) and its round is
// C's roundf (halfway cases away from zero), which these spell out.
using System;

namespace WolfArena.Core
{
    internal static class GodotReal
    {
        /// (real_t)CMP_EPSILON: the tolerance of is_equal_approx and is_zero_approx on floats.
        internal const float CMP_EPSILON = 0.00001f;

        /// (real_t)UNIT_EPSILON: is_normalized's tolerance on the squared length (0.001 in Godot's builds; only a
        /// PRECISE_MATH_CHECKS build has 0.00001).
        internal const float UNIT_EPSILON = 0.001f;

        /// Math::is_equal_approx(float, float): equal, or closer than CMP_EPSILON times |a| (CMP_EPSILON at the
        /// least). Not symmetric: the tolerance comes from the first argument.
        internal static bool IsEqualApprox(float a, float b)
        {
            // (exact equality first: infinities)
            if (a == b) return true;
            float tolerance = (float)(CMP_EPSILON * Abs(a));
            if (tolerance < CMP_EPSILON) tolerance = CMP_EPSILON;
            return Abs((float)(a - b)) < tolerance;
        }

        /// Math::is_equal_approx(float, float, tolerance).
        internal static bool IsEqualApprox(float a, float b, float tolerance)
        {
            if (a == b) return true;
            return Abs((float)(a - b)) < tolerance;
        }

        /// Math::is_zero_approx(float).
        internal static bool IsZeroApprox(float s) => Abs(s) < CMP_EPSILON;

        /// Math::lerp(float, float, float): from + (to - from) * weight.
        internal static float Lerp(float from, float to, float weight) =>
            (float)(from + (float)((float)(to - from) * weight));

        /// Math::abs(float): the sign bit cleared (-0.0 gives 0.0, a NaN stays a NaN).
        internal static float Abs(float x) => BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(x) & 0x7FFFFFFF);

        /// Math::round(float), C's roundf: halfway cases away from zero, -0.0 for the negatives that round to zero.
        /// (A float widens to a double exactly and its rounded value is a float again.)
        internal static float Round(float x) => (float)GMath.Roundf(x);

        /// SIGN(x): 1, -1 or 0 (0.0 for a NaN and for -0.0).
        internal static float Sign(float x) => x > 0f ? 1f : (x < 0f ? -1f : 0f);

        /// MIN(a, b): a < b ? a : b (so b when either is NaN).
        internal static float Min(float a, float b) => a < b ? a : b;

        /// MAX(a, b): a > b ? a : b (so b when either is NaN).
        internal static float Max(float a, float b) => a > b ? a : b;

        /// CLAMP(a, min, max): a < min ? min : (a > max ? max : a) (a NaN stays).
        internal static float Clamp(float a, float min, float max) => a < min ? min : (a > max ? max : a);

        /// C's float -> int conversion as Godot's x86-64 build makes it (cvttss2si): toward zero; NaN and values
        /// outside int32 give INT_MIN. (C++ leaves those undefined and an ARM build saturates; the port keeps the
        /// x86-64 answer everywhere, as GMath does for int64.)
        internal static int ToInt32(float x)
        {
            if (!(x >= -2147483648f && x < 2147483648f)) return int.MinValue;
            return (int)x;
        }
    }
}
