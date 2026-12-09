// unet lane: Assets/WolfArena/Scripts/Net.Protocol/Match/MatchWire.cs, assembly WolfArena.Net.Protocol
// (engine-free). Protocol v1's scalars on the wire (design/MATCH_SERVER.txt, PROTOCOL V1: GENERAL; the room's
// codec.js Writer.scalar and Reader.scalar on lane/matchsrv at c59ec9c, Tools/ported_from/unet.txt): every number
// little-endian; u8, i8, u16, i16, u32 and f32 are the layouts' kinds (codec.js SIZE); i8 and i16 are two's
// complement, f32 is IEEE 754 single with its bits as they are. Each byte is computed with shifts, so the bytes are
// the same on any machine whatever its own byte order. MatchCodec builds every message from these. Also the one
// text kind of the room's messages, str8 (ROSTER's name and outfit: a u8 length, then UTF-8), read and written
// exactly as codec.js's TextDecoder ('utf-8', fatal) and TextEncoder do: MatchUtf8.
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

    /// A cursor writing one message field by field, as codec.js's Writer does, into a buffer the encoder has already
    /// checked: MatchCodec works out a message's exact size (and refuses what codec.js refuses) before it writes a
    /// byte, so a write past the end is a bug in the codec and throws (the span's own check).
    internal ref struct MatchWriter
    {
        readonly Span<byte> bytes;
        int at;

        public MatchWriter(Span<byte> bytes)
        {
            this.bytes = bytes;
            at = 0;
        }

        /// The bytes written so far.
        public int At => at;

        public void U8(byte v) => bytes[at++] = v;

        public void I8(sbyte v) => bytes[at++] = unchecked((byte)v);

        public void U16(ushort v)
        {
            MatchWire.PutU16(bytes, at, v);
            at += 2;
        }

        public void I16(short v)
        {
            MatchWire.PutI16(bytes, at, v);
            at += 2;
        }

        public void U32(uint v)
        {
            MatchWire.PutU32(bytes, at, v);
            at += 4;
        }

        public void F32(float v)
        {
            MatchWire.PutF32(bytes, at, v);
            at += 4;
        }

        /// str8: the text's UTF-8 length in one byte, then its bytes (TextEncoder's; the encoder checked the length).
        public void Str8(string text)
        {
            int n = MatchUtf8.Encode(text, bytes.Slice(at + 1));
            bytes[at] = (byte)n;
            at += 1 + n;
        }
    }

    /// The str8 text of protocol v1 (ROSTER's name and outfit id) as the room's codec.js reads and writes it: new
    /// TextDecoder('utf-8', { fatal: true }) and new TextEncoder(). By hand, not through System.Text.Encoding, so the
    /// rules are the same on dotnet, Mono and IL2CPP (their own UTF-8 coders have not always agreed on what they let
    /// through). JavaScript's strings and C#'s are both UTF-16, so a text decoded here is the room's, code unit for
    /// code unit.
    internal static class MatchUtf8
    {
        /// The longest text TryDecode reads: a str8 of the room's is at most MaxName bytes.
        public const int MaxBytes = MatchProtocol.MaxName;

        /// TextDecoder('utf-8', { fatal: true }).decode(bytes): false when the bytes are not well-formed UTF-8
        /// (Unicode's table 3-7: no overlong form, no surrogate, nothing past U+10FFFF, no sequence cut off or
        /// broken), or when there are more than MaxBytes of them. Else true, and the text, without the one U+FEFF
        /// (a byte order mark) TextDecoder drops from the start of what it decodes (only the first, only at the
        /// start). `same` is given back, and nothing is allocated, when the text is exactly it (a ROSTER sent again
        /// with the same names allocates nothing).
        public static bool TryDecode(ReadOnlySpan<byte> bytes, string same, out string text)
        {
            text = null;
            if (bytes.Length > MaxBytes) return false;
            // A byte gives at most one UTF-16 code unit (four bytes give two): MaxBytes code units are enough.
            Span<char> units = stackalloc char[MaxBytes];
            int n = 0;
            for (int i = 0; i < bytes.Length;)
            {
                int b0 = bytes[i];
                if (b0 < 0x80)
                {
                    units[n++] = (char)b0;
                    i++;
                    continue;
                }
                // The lead byte says how many continuation bytes follow and, for four leads, a narrower range for
                // the first of them (the overlong forms, the surrogates and what lies past U+10FFFF are out).
                int follow, cp, lo = 0x80, hi = 0xbf;
                if (b0 >= 0xc2 && b0 <= 0xdf)
                {
                    follow = 1;
                    cp = b0 & 0x1f;
                }
                else if (b0 >= 0xe0 && b0 <= 0xef)
                {
                    follow = 2;
                    cp = b0 & 0x0f;
                    if (b0 == 0xe0) lo = 0xa0;
                    else if (b0 == 0xed) hi = 0x9f;
                }
                else if (b0 >= 0xf0 && b0 <= 0xf4)
                {
                    follow = 3;
                    cp = b0 & 0x07;
                    if (b0 == 0xf0) lo = 0x90;
                    else if (b0 == 0xf4) hi = 0x8f;
                }
                else
                {
                    return false;   // a continuation byte, 0xc0, 0xc1 or 0xf5 .. 0xff where a character starts
                }
                if (bytes.Length - i - 1 < follow) return false;
                for (int k = 1; k <= follow; k++)
                {
                    int b = bytes[i + k];
                    if (b < lo || b > hi) return false;
                    lo = 0x80;
                    hi = 0xbf;
                    cp = cp << 6 | (b & 0x3f);
                }
                i += 1 + follow;
                if (cp >= 0x10000)
                {
                    cp -= 0x10000;
                    units[n++] = (char)(0xd800 + (cp >> 10));
                    units[n++] = (char)(0xdc00 + (cp & 0x3ff));
                }
                else
                {
                    units[n++] = (char)cp;
                }
            }
            ReadOnlySpan<char> decoded = units.Slice(0, n);
            if (n > 0 && decoded[0] == '\uFEFF') decoded = decoded.Slice(1);
            text = same != null && decoded.SequenceEqual(same.AsSpan()) ? same : new string(decoded);
            return true;
        }

        /// TextEncoder().encode(text).length: what Encode writes. A lone surrogate is U+FFFD's 3 bytes, as
        /// TextEncoder writes it.
        public static int ByteCount(string text)
        {
            int n = 0;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c < 0x80) n += 1;
                else if (c < 0x800) n += 2;
                else if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                {
                    n += 4;
                    i++;
                }
                else n += 3;
            }
            return n;
        }

        /// TextEncoder().encode(text) into dst (ByteCount(text) bytes): a surrogate pair is its character's four
        /// bytes, a lone surrogate U+FFFD's. Gives the bytes written.
        public static int Encode(string text, Span<byte> dst)
        {
            int at = 0;
            for (int i = 0; i < text.Length; i++)
            {
                int cp = text[i];
                if (cp >= 0xd800 && cp <= 0xdfff)
                {
                    if (cp <= 0xdbff && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                        cp = 0x10000 + ((cp - 0xd800) << 10) + (text[++i] - 0xdc00);
                    else
                        cp = 0xfffd;
                }
                if (cp < 0x80)
                {
                    dst[at++] = (byte)cp;
                }
                else if (cp < 0x800)
                {
                    dst[at++] = (byte)(0xc0 | cp >> 6);
                    dst[at++] = (byte)(0x80 | (cp & 0x3f));
                }
                else if (cp < 0x10000)
                {
                    dst[at++] = (byte)(0xe0 | cp >> 12);
                    dst[at++] = (byte)(0x80 | (cp >> 6 & 0x3f));
                    dst[at++] = (byte)(0x80 | (cp & 0x3f));
                }
                else
                {
                    dst[at++] = (byte)(0xf0 | cp >> 18);
                    dst[at++] = (byte)(0x80 | (cp >> 12 & 0x3f));
                    dst[at++] = (byte)(0x80 | (cp >> 6 & 0x3f));
                    dst[at++] = (byte)(0x80 | (cp & 0x3f));
                }
            }
            return at;
        }
    }
}
