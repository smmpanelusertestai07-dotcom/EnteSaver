// unet lane: Assets/WolfArena/Scripts/Net.Protocol/Match/MatchQuant.cs, assembly WolfArena.Net.Protocol
// (engine-free). The wire's quantities of protocol v1 (design/MATCH_SERVER.txt "Quantities used below"; the
// room's codec.js `q` on lane/matchsrv at c59ec9c): a game value (metres, radians, seconds, HP) to its wire
// integer and back. The room's JavaScript computes in doubles; so does this, operation for operation in the same
// order, with JavaScript's own rounding (Math.round: the nearest integer, a half toward +infinity), so the phone
// and the room put the same integer on the wire for the same value. Goldens/Match/protocol_v1.json's "quant"
// holds the room's own answers (MatchProtocolTests).
//
// Where JavaScript would put a NaN into a field (its encoder then throws), these give 0: a NaN is a bug in the
// caller, and a match must not stop on it. Infinity is clamped like any number past the range (yaw16 and dir8
// of an infinity are 0, as in JavaScript).
using System;

namespace WolfArena.Net.Protocol.Match
{
    public static class MatchQuant
    {
        const double Tau = Math.PI * 2;
        const double HalfPi = Math.PI / 2;

        /// JavaScript's Math.round: the integer nearest to v, a half going toward +infinity (2.5 -> 3, -2.5 -> -2;
        /// not .NET's Math.Round, which rounds a half to even). NaN stays NaN, an infinity stays itself.
        public static double JsRound(double v)
        {
            double floor = Math.Floor(v);
            // v - floor is exact for every finite v but those in (-0.5, 0), where it may round yet never below
            // the half: so the comparison is JavaScript's for every v. (Math.Floor(v + 0.5) is not: v + 0.5
            // rounds 0.49999999999999994 up to 1.)
            return v - floor >= 0.5 ? floor + 1 : floor;
        }

        /// codec.js clampInt: Math.min(hi, Math.max(lo, Math.round(v))); NaN gives 0.
        static int ClampInt(double v, int lo, int hi)
        {
            double r = JsRound(v);
            if (double.IsNaN(r)) return 0;
            if (r < lo) return lo;
            if (r > hi) return hi;
            return (int)r;
        }

        /// The turn of rad in [0, 1): ((rad % 2 pi) + 2 pi) % 2 pi, over 2 pi (C#'s % on doubles is JavaScript's:
        /// the exact remainder with the dividend's sign).
        static double Turn(double rad) => (((rad % Tau) + Tau) % Tau) / Tau;

        /// yaw16: u16, yaw = v x 2 pi / 65536 (0 .. 2 pi); any angle, wrapped.
        public static ushort Yaw16(double rad)
        {
            double r = JsRound(Turn(rad) * 65536);
            return double.IsNaN(r) ? (ushort)0 : (ushort)((int)r & 0xffff);
        }

        public static double YawOf16(ushort v) => (v * Tau) / 65536;

        /// pitch16: i16, pitch = v x (pi / 2) / 32767, clamped to -32767 .. 32767.
        public static short Pitch16(double rad) => (short)ClampInt((rad * 32767) / HalfPi, -32767, 32767);

        public static double PitchOf16(short v) => (v * HalfPi) / 32767;

        /// pitch8: i8, pitch = v x (pi / 2) / 127 (others only: drawing), clamped to -127 .. 127.
        public static sbyte Pitch8(double rad) => (sbyte)ClampInt((rad * 127) / HalfPi, -127, 127);

        public static double PitchOf8(sbyte v) => (v * HalfPi) / 127;

        /// pos16: i16, 1/64 m: -512 .. +512 m in 1.6 cm steps (positions of others, events).
        public static short Pos16(double metres) => (short)ClampInt(metres * 64, -32768, 32767);

        public static double PosOf16(short v) => v / 64.0;

        /// vel16: i16, 1/64 m/s.
        public static short Vel16(double metresPerSecond) => (short)ClampInt(metresPerSecond * 64, -32768, 32767);

        public static double VelOf16(short v) => v / 64.0;

        /// stick8: i8, -127 .. 127 = -1 .. 1 (-128 is invalid: never sent).
        public static sbyte Stick8(double x) => (sbyte)ClampInt(x * 127, -127, 127);

        /// The stick a byte means; -128 (invalid) reads as -1, as the room reads it.
        public static double StickOf8(sbyte v) => Math.Max((int)v, -127) / 127.0;

        /// n16: i16, a unit vector's component x 32767.
        public static short N16(double c) => (short)ClampInt(c * 32767, -32767, 32767);

        public static double NOf16(short v) => v / 32767.0;

        /// ms16: u16, milliseconds, capped at 65535.
        public static ushort Ms16(double seconds) => (ushort)ClampInt(seconds * 1000, 0, 65535);

        public static double SecondsOf16(ushort v) => v / 1000.0;

        /// hp10: u16, health x 10 (one decimal: the zone and falls take fractions).
        public static ushort Hp10(double hp) => (ushort)ClampInt(hp * 10, 0, 65535);

        public static double HpOf10(ushort v) => v / 10.0;

        /// HURT's direction to the source: u8, yaw x 256 / 2 pi, any angle, wrapped.
        public static byte Dir8(double rad)
        {
            double r = JsRound(Turn(rad) * 256);
            return double.IsNaN(r) ? (byte)0 : (byte)((int)r & 0xff);
        }

        public static double YawOf8(byte v) => (v * Tau) / 256;

        /// ROUND's zone start radius: u16, 1/16 m.
        public static ushort ZoneR16(double metres) => (ushort)ClampInt(metres * 16, 0, 65535);

        public static double ZoneROf16(ushort v) => v / 16.0;
    }
}
