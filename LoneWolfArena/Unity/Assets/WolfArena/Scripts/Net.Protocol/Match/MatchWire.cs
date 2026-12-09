// unet lane: Assets/WolfArena/Scripts/Net.Protocol/Match/MatchWire.cs, assembly WolfArena.Net.Protocol
// (engine-free). Protocol v1's scalars on the wire (design/MATCH_SERVER.txt, PROTOCOL V1: GENERAL; the room's
// codec.js Writer.scalar and Reader.scalar on lane/matchsrv at c59ec9c, Tools/ported_from/unet.txt): every number
// little-endian; u8, i8, u16, i16, u32 and f32 are the layouts' kinds (codec.js SIZE); i8 and i16 are two's
// complement, f32 is IEEE 754 single with its bits as they are. Each byte is computed with shifts, so the bytes are
// the same on any machine whatever its own byte order. MatchCodec builds every message from these.
using System;

namespace WolfArena.Net.Protocol.Match
{
    /// Writes and reads one scalar at a byte offset. The caller has checked the room (a writer knows its message's
    /// size before it writes; a reader goes through MatchReader, which checks every read).
    internal static class MatchWire
    {
        public static void PutU8(Span<byte> b, int at, byte v) => b[at] = v;

        public static void PutI8(Span<byte> b, int at, sbyte v) => b[at] = unchecked((byte)v);

        public static void PutU16(Span<byte> b, int at, ushort v)
        {
            b[at] = unchecked((byte)v);
            b[at + 1] = unchecked((byte)(v >> 8));
        }

        public static void PutI16(Span<byte> b, int at, short v) => PutU16(b, at, unchecked((ushort)v));

        public static void PutU32(Span<byte> b, int at, uint v)
        {
            b[at] = unchecked((byte)v);
            b[at + 1] = unchecked((byte)(v >> 8));
            b[at + 2] = unchecked((byte)(v >> 16));
            b[at + 3] = unchecked((byte)(v >> 24));
        }

        /// The float's own 32 bits (no conversion: -0, a NaN's payload and the subnormals stay as they are).
        public static void PutF32(Span<byte> b, int at, float v) => PutU32(b, at, unchecked((uint)BitConverter.SingleToInt32Bits(v)));

        public static byte U8(ReadOnlySpan<byte> b, int at) => b[at];

        public static sbyte I8(ReadOnlySpan<byte> b, int at) => unchecked((sbyte)b[at]);

        public static ushort U16(ReadOnlySpan<byte> b, int at) => (ushort)(b[at] | b[at + 1] << 8);

        public static short I16(ReadOnlySpan<byte> b, int at) => unchecked((short)U16(b, at));

        public static uint U32(ReadOnlySpan<byte> b, int at) =>
            b[at] | (uint)b[at + 1] << 8 | (uint)b[at + 2] << 16 | (uint)b[at + 3] << 24;

        public static float F32(ReadOnlySpan<byte> b, int at) => BitConverter.Int32BitsToSingle(unchecked((int)U32(b, at)));
    }

    /// A cursor over one received message, for a decoder that reads its layout field by field as codec.js's
    /// Reader does. A read that needs bytes past the end gives 0 and marks the reader Past (codec.js: "message too
    /// short"); every later read gives 0 too. The decoder reads on to the layout's end and then asks Exact: nothing
    /// was missing and nothing is left over (codec.js decodeWith: "bytes past the end"). No input makes it throw.
    internal ref struct MatchReader
    {
        readonly ReadOnlySpan<byte> bytes;
        int at;
        bool past;

        public MatchReader(ReadOnlySpan<byte> bytes, int at)
        {
            this.bytes = bytes;
            this.at = at;
            past = at > bytes.Length;
        }

        /// The offset of the next byte to read.
        public int At => at;

        /// A read went past the end: the message is shorter than its layout.
        public bool Past => past;

        /// Every byte of the layout was there and none is left: the message is exactly its layout.
        public bool Exact => !past && at == bytes.Length;

        /// Moves past the next n bytes and gives where they start; -1 when fewer are left (and the reader is Past).
        public int Take(int n)
        {
            if (past || n < 0 || n > bytes.Length - at)
            {
                past = true;
                return -1;
            }
            int start = at;
            at += n;
            return start;
        }

        public byte U8()
        {
            int i = Take(1);
            return i < 0 ? (byte)0 : MatchWire.U8(bytes, i);
        }

        public sbyte I8()
        {
            int i = Take(1);
            return i < 0 ? (sbyte)0 : MatchWire.I8(bytes, i);
        }

        public ushort U16()
        {
            int i = Take(2);
            return i < 0 ? (ushort)0 : MatchWire.U16(bytes, i);
        }

        public short I16()
        {
            int i = Take(2);
            return i < 0 ? (short)0 : MatchWire.I16(bytes, i);
        }

        public uint U32()
        {
            int i = Take(4);
            return i < 0 ? 0u : MatchWire.U32(bytes, i);
        }

        public float F32()
        {
            int i = Take(4);
            return i < 0 ? 0f : MatchWire.F32(bytes, i);
        }

        /// The next n bytes as they are (empty when fewer are left, and the reader is Past).
        public ReadOnlySpan<byte> Bytes(int n)
        {
            int i = Take(n);
            return i < 0 ? ReadOnlySpan<byte>.Empty : bytes.Slice(i, n);
        }
    }
}
