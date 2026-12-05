// CONTRACT (foundation lane): Assets/WolfArena/Scripts/Core/Godot/GodotRuntime.cs
// The Godot behaviour the port leans on, in plain C#. Signatures are fixed; foundation fills the bodies
// (each "=> throw new NotImplementedException()" becomes Godot-exact code with golden tests made by Godot 4.7.2,
// in a file of its own once it is done).
using System;
using System.Collections.Generic;

namespace WolfArena.Core
{
    // GDict, GV, GodotJson and GStr live in their own files beside this one (GDict.cs, GV.cs, GodotJson.cs,
    // GStr.cs with GStrFormat.cs), with the signatures this contract gave them (GStr adds Lpad, Rpad, HexToInt,
    // UriEncode, CEscape, JsonEscape, Chr and UnicodeAt); GodotNumbers.cs and Grisu2.cs hold the number spelling
    // they share, GodotCaseTable.cs GStr's upper / lower case tables.

    /// Godot's maths functions with Godot's exact rules (round half away from zero, fposmod, lerp_angle...).
    public static class GMath
    {
        public const double PI = Math.PI;
        public const double TAU = Math.PI * 2.0;
        public static double Roundf(double x) => throw new NotImplementedException();
        public static long Roundi(double x) => throw new NotImplementedException();
        public static double Floorf(double x) => throw new NotImplementedException();
        public static long Floori(double x) => throw new NotImplementedException();
        public static double Ceilf(double x) => throw new NotImplementedException();
        public static long Ceili(double x) => throw new NotImplementedException();
        public static double Snapped(double x, double step) => throw new NotImplementedException();
        public static double Fmod(double a, double b) => throw new NotImplementedException();
        public static double Fposmod(double a, double b) => throw new NotImplementedException();
        public static long Posmod(long a, long b) => throw new NotImplementedException();
        public static double Wrapf(double v, double min, double max) => throw new NotImplementedException();
        public static long Wrapi(long v, long min, long max) => throw new NotImplementedException();
        public static double Clampf(double v, double lo, double hi) => throw new NotImplementedException();
        public static long Clampi(long v, long lo, long hi) => throw new NotImplementedException();
        public static double Lerp(double a, double b, double t) => throw new NotImplementedException();
        public static double LerpAngle(double from, double to, double t) => throw new NotImplementedException();
        public static double AngleDifference(double from, double to) => throw new NotImplementedException();
        public static double InverseLerp(double a, double b, double v) => throw new NotImplementedException();
        public static double Remap(double v, double istart, double istop, double ostart, double ostop) => throw new NotImplementedException();
        public static double MoveToward(double from, double to, double delta) => throw new NotImplementedException();
        public static double Smoothstep(double from, double to, double x) => throw new NotImplementedException();
        public static double Ease(double x, double curve) => throw new NotImplementedException();
        public static double DegToRad(double d) => throw new NotImplementedException();
        public static double RadToDeg(double r) => throw new NotImplementedException();
        public static double Signf(double x) => throw new NotImplementedException();
        public static long Signi(long x) => throw new NotImplementedException();
        public static bool IsEqualApprox(double a, double b) => throw new NotImplementedException();
        public static bool IsZeroApprox(double a) => throw new NotImplementedException();
    }

    /// Godot's RandomNumberGenerator (PCG32), bit-exact: the same seed gives the same numbers as in Godot.
    public sealed class Pcg32
    {
        public ulong Seed { get => throw new NotImplementedException(); set => throw new NotImplementedException(); }
        public ulong State { get => throw new NotImplementedException(); set => throw new NotImplementedException(); }
        public void Randomize() => throw new NotImplementedException();
        public uint Randi() => throw new NotImplementedException();
        public double Randf() => throw new NotImplementedException();
        public double RandfRange(double from, double to) => throw new NotImplementedException();
        public long RandiRange(long from, long to) => throw new NotImplementedException();
        public double Randfn(double mean = 0.0, double deviation = 1.0) => throw new NotImplementedException();
        public long RandWeighted(double[] weights) => throw new NotImplementedException();
        /// The global randi() / randf() / randi_range() / shuffle() generator (randomized at start).
        public static Pcg32 Global => throw new NotImplementedException();
        public void Shuffle<TItem>(IList<TItem> list) => throw new NotImplementedException();   // Array.shuffle()
    }

    /// Godot's Vector2 / Vector3 (32-bit components) for engine-free code. Coordinates stay in Godot's
    /// convention (right-handed, -Z forward) everywhere engine-free; only WolfArena.Game.GodotSpace converts.
    public struct GVec2
    {
        public float x, y;
        public GVec2(float x, float y) { this.x = x; this.y = y; }
        public static GVec2 operator +(GVec2 a, GVec2 b) => new GVec2(a.x + b.x, a.y + b.y);
        public static GVec2 operator -(GVec2 a, GVec2 b) => new GVec2(a.x - b.x, a.y - b.y);
        public static GVec2 operator *(GVec2 a, float k) => new GVec2(a.x * k, a.y * k);
        public float Length() => throw new NotImplementedException();
        public GVec2 Normalized() => throw new NotImplementedException();
        public float Dot(GVec2 o) => throw new NotImplementedException();
        public float DistanceTo(GVec2 o) => throw new NotImplementedException();
        public float Angle() => throw new NotImplementedException();
        public GVec2 Rotated(float angle) => throw new NotImplementedException();
        public GVec2 Lerp(GVec2 to, float t) => throw new NotImplementedException();
    }

    public struct GVec3
    {
        public float x, y, z;
        public GVec3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static GVec3 operator +(GVec3 a, GVec3 b) => new GVec3(a.x + b.x, a.y + b.y, a.z + b.z);
        public static GVec3 operator -(GVec3 a, GVec3 b) => new GVec3(a.x - b.x, a.y - b.y, a.z - b.z);
        public static GVec3 operator *(GVec3 a, float k) => new GVec3(a.x * k, a.y * k, a.z * k);
        public float Length() => throw new NotImplementedException();
        public GVec3 Normalized() => throw new NotImplementedException();
        public float Dot(GVec3 o) => throw new NotImplementedException();
        public GVec3 Cross(GVec3 o) => throw new NotImplementedException();
        public float DistanceTo(GVec3 o) => throw new NotImplementedException();
        public GVec3 Lerp(GVec3 to, float t) => throw new NotImplementedException();
        public GVec3 Rotated(GVec3 axis, float angle) => throw new NotImplementedException();
    }

    /// Godot's Color (r, g, b, a 0..1) with Color.html / from_string and the helpers the UI code uses.
    public struct GColor
    {
        public float r, g, b, a;
        public GColor(float r, float g, float b, float a = 1f) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public static GColor Html(string rgba) => throw new NotImplementedException();
        public GColor Lerp(GColor to, float t) => throw new NotImplementedException();
        public GColor Darkened(float amount) => throw new NotImplementedException();
        public GColor Lightened(float amount) => throw new NotImplementedException();
        public GColor WithAlpha(float alpha) => new GColor(r, g, b, alpha);
        public string ToHtml(bool withAlpha = true) => throw new NotImplementedException();
    }
}
