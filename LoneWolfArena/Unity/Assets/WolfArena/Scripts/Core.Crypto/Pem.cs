// WolfArena.Core.Crypto: PEM blocks and their base64 as Godot 4.7.2's mbedtls 3.6 reads and writes them
// (pem.c mbedtls_pem_read_buffer / mbedtls_pem_write_buffer, base64.c). Godot's own spelling is the one it
// writes: "-----BEGIN <label>-----\n", the base64 in lines of 64 characters, each with "\n", then
// "-----END <label>-----\n". Reading takes more (Goldens/Crypto "text", "private_text" and "der" cases): text
// around the block, one space after the header, CRLF, any line length, spaces before a line end, lines of
// spaces only, base64 whose last digit has unused bits set. It refuses a lone CR, a space at a line's start or
// inside it, characters outside base64, "=" anywhere but at the end, and an encrypted block. Internal.
// Ported from Mbed TLS 3.6 (Apache License 2.0, Copyright The Mbed TLS Contributors), changed: rewritten in C#,
// no encrypted blocks. Its notice: Assets/WolfArena/Licences.txt.
using System;
using System.Text;

namespace WolfArena.Core.Crypto
{
    internal static class Pem
    {
        internal enum Found
        {
            Block,      // the block's base64 decoded (mbedtls: 0)
            NoBlock,    // no such block (MBEDTLS_ERR_PEM_NO_HEADER_FOOTER_PRESENT): the loader tries what is next
            Bad,        // the block is there but its content is not (any other error): the loader stops
            Encrypted,  // "Proc-Type: 4,ENCRYPTED" after the header: Godot gives mbedtls no password, so it stops
        }

        const string EncryptedLine = "Proc-Type: 4,ENCRYPTED";

        /// <summary>mbedtls_pem_read_buffer(header, footer, data, no password). `data` is read as C reads a
        /// string: up to its first 0 byte (strstr). The FIRST "-----BEGIN label-----" and the FIRST
        /// "-----END label-----" in it, the footer after the header's start; after the header one space, a CR and
        /// then a LF may follow (the LF must); the base64 is everything from there to the footer.</summary>
        internal static Found Read(byte[] data, string label, out byte[] der)
        {
            der = null;
            byte[] header = Ascii("-----BEGIN " + label + "-----");
            byte[] footer = Ascii("-----END " + label + "-----");
            int limit = Array.IndexOf(data, (byte)0);
            if (limit < 0)
                limit = data.Length;
            int s1 = Find(data, limit, header);
            if (s1 < 0)
                return Found.NoBlock;
            int s2 = Find(data, limit, footer);
            if (s2 < 0 || s2 <= s1)
                return Found.NoBlock;
            s1 += header.Length;
            if (At(data, s1) == ' ')
                s1++;
            if (At(data, s1) == '\r')
                s1++;
            if (At(data, s1) != '\n')
                return Found.NoBlock;
            s1++;
            // (RFC 1421 lines of an encrypted block: mbedtls then wants a password, and Godot passes none.)
            if (s2 - s1 >= EncryptedLine.Length && Starts(data, s1, EncryptedLine))
                return Found.Encrypted;
            if (s1 >= s2)
                return Found.Bad;
            der = Base64Decode(data, s1, s2);
            if (der == null || der.Length == 0)
            {
                der = null;
                return Found.Bad;
            }
            return Found.Block;
        }

        /// <summary>mbedtls_base64_decode of src[start, end): null where mbedtls says "invalid character".
        /// Spaces may stand before a line end (LF or CRLF) and at the very end, never before a digit; "=" only
        /// at the end, at most two; the count of digits and "=" a multiple of 4. The unused bits of the last
        /// digit are not checked (mbedtls ignores them: Goldens/Crypto "base64: the unused bits ...").</summary>
        internal static byte[] Base64Decode(byte[] src, int start, int end)
        {
            int n = 0, equals = 0;
            for (int i = start; i < end; i++)
            {
                bool spaces = false;
                while (i < end && src[i] == ' ')
                {
                    i++;
                    spaces = true;
                }
                if (i == end)
                    break;
                if (end - i >= 2 && src[i] == '\r' && src[i + 1] == '\n')
                    continue;
                if (src[i] == '\n')
                    continue;
                if (spaces)
                    return null;            // a space inside a line
                if (src[i] > 127)
                    return null;
                if (src[i] == '=')
                {
                    if (++equals > 2)
                        return null;
                }
                else
                {
                    if (equals != 0 || DigitValue(src[i]) < 0)
                        return null;
                }
                n++;
            }
            if ((n - equals) % 4 == 1 || n % 4 != 0)
                return null;
            var dst = new byte[n / 4 * 3 - equals];
            int o = 0, digits = 0, eq = 0;
            uint x = 0;
            for (int i = start; i < end; i++)
            {
                byte c = src[i];
                if (c == '\r' || c == '\n' || c == ' ')
                    continue;
                x <<= 6;
                if (c == '=')
                    eq++;
                else
                    x |= (uint)DigitValue(c);
                if (++digits == 4)
                {
                    digits = 0;
                    dst[o++] = (byte)(x >> 16);
                    if (eq <= 1)
                        dst[o++] = (byte)(x >> 8);
                    if (eq <= 0)
                        dst[o++] = (byte)x;
                }
            }
            return dst;
        }

        /// <summary>mbedtls_pem_write_buffer as mbedtls_pk_write_key_pem / _pubkey_pem call it: Godot's text.</summary>
        internal static string Write(string label, byte[] der)
        {
            string b64 = Convert.ToBase64String(der);
            var text = new StringBuilder(b64.Length + b64.Length / 64 + 2 * label.Length + 32);
            text.Append("-----BEGIN ").Append(label).Append("-----\n");
            for (int at = 0; at < b64.Length; at += 64)
                text.Append(b64, at, Math.Min(64, b64.Length - at)).Append('\n');
            text.Append("-----END ").Append(label).Append("-----\n");
            return text.ToString();
        }

        static int DigitValue(byte c)
        {
            if (c >= 'A' && c <= 'Z')
                return c - 'A';
            if (c >= 'a' && c <= 'z')
                return c - 'a' + 26;
            if (c >= '0' && c <= '9')
                return c - '0' + 52;
            if (c == '+')
                return 62;
            if (c == '/')
                return 63;
            return -1;
        }

        static byte[] Ascii(string text)
        {
            var bytes = new byte[text.Length];
            for (int i = 0; i < text.Length; i++)
                bytes[i] = (byte)text[i];
            return bytes;
        }

        /// <summary>C's strstr over data[0, limit): the first place `what` starts, or -1.</summary>
        static int Find(byte[] data, int limit, byte[] what)
        {
            for (int at = 0; at + what.Length <= limit; at++)
            {
                int k = 0;
                while (k < what.Length && data[at + k] == what[k])
                    k++;
                if (k == what.Length)
                    return at;
            }
            return -1;
        }

        static int At(byte[] data, int i) => i < data.Length ? data[i] : 0;

        static bool Starts(byte[] data, int at, string what)
        {
            if (at + what.Length > data.Length)
                return false;
            for (int i = 0; i < what.Length; i++)
            {
                if (data[at + i] != what[i])
                    return false;
            }
            return true;
        }
    }
}
