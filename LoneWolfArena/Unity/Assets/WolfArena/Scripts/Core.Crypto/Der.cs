// WolfArena.Core.Crypto: DER as Godot 4.7.2 reads and writes it. Godot's CryptoKey (modules/mbedtls/
// crypto_mbedtls.cpp) hands key texts to mbedtls 3.6; this is the part of its asn1parse.c and asn1write.c that
// RSA keys use, rule for rule, with bignum.c's limit on a number's size, so a text Godot takes is taken here and
// one it refuses is refused here (Goldens/Crypto: the "der", "der_long", "text", "private_text" and "key_file"
// cases). Internal: KeyCodec is its user.
// Ported from Mbed TLS 3.6 (Apache License 2.0, Copyright The Mbed TLS Contributors), changed: rewritten in C#,
// RSA keys only. Its notice: Assets/WolfArena/Licences.txt.
using System;

namespace WolfArena.Core.Crypto
{
    /// <summary>Why a key text did not load: the mbedtls error it stands for (for the log line that names a
    /// file which did not load; Godot itself only says "Error parsing key").</summary>
    internal enum KeyError
    {
        None = 0,
        Empty,              // MBEDTLS_ERR_PK_KEY_INVALID_FORMAT: no bytes at all
        NoKey,              // MBEDTLS_ERR_PK_KEY_INVALID_FORMAT: no PEM block of a key, and not a DER key either
        PemBad,             // MBEDTLS_ERR_PEM_INVALID_DATA / BAD_INPUT_DATA: a block whose base64 is bad or empty
        PemEncrypted,       // MBEDTLS_ERR_PEM_PASSWORD_REQUIRED: a block marked "Proc-Type: 4,ENCRYPTED" (no password)
        EncryptedKey,       // MBEDTLS_ERR_PK_PASSWORD_REQUIRED: an "ENCRYPTED PRIVATE KEY" block (PKCS#8; no password)
        OutOfData,          // MBEDTLS_ERR_ASN1_OUT_OF_DATA
        UnexpectedTag,      // MBEDTLS_ERR_ASN1_UNEXPECTED_TAG
        InvalidLength,      // MBEDTLS_ERR_ASN1_INVALID_LENGTH
        LengthMismatch,     // MBEDTLS_ERR_ASN1_LENGTH_MISMATCH
        InvalidData,        // MBEDTLS_ERR_ASN1_INVALID_DATA
        NumberTooLong,      // MBEDTLS_ERR_MPI_ALLOC_FAILED: an INTEGER longer than mbedtls_mpi_read_binary reads (Der.MpiReadMax)
        BadVersion,         // a version other than 0 (MBEDTLS_ERR_RSA_BAD_INPUT_DATA, PK_KEY_INVALID_VERSION)
        UnknownAlgorithm,   // MBEDTLS_ERR_PK_UNKNOWN_PK_ALG / PK_INVALID_ALG
        BadNumbers,         // MBEDTLS_ERR_RSA_BAD_INPUT_DATA / KEY_CHECK_FAILED (rsa_complete, rsa_check_pubkey)
        NotRsa,             // an elliptic-curve key: Godot would load one, but this game only ever has RSA keys
    }

    /// <summary>mbedtls's DER reading (asn1parse.c) and writing (asn1write.c), for RSA keys.</summary>
    internal static class Der
    {
        internal const byte Integer = 0x02, BitString = 0x03, OctetString = 0x04, Null = 0x05, Oid = 0x06,
            Sequence = 0x30;

        /// <summary>MBEDTLS_MPI_MAX_LIMBS (bignum.h): the most limbs a number may have.</summary>
        internal const int MpiMaxLimbs = 10000;

        /// <summary>The longest INTEGER content mbedtls_mpi_read_binary reads, leading 0 bytes counted (it sizes
        /// the number from the whole content; mbedtls_mpi_grow refuses more than MpiMaxLimbs limbs), for the
        /// limbs of Godot's build on this phone: both games ship arm64-v8a and armeabi-v7a, and a phone runs the
        /// same one of the two for both (its 64-bit one where it has one), so this runtime's pointer size is
        /// that build's limb size.</summary>
        internal static readonly int MpiReadMax = MpiReadMaxFor(IntPtr.Size >= 8 ? 8 : 4);

        /// <summary>MpiMaxLimbs limbs of `limbBytes` bytes: 80,000 bytes with the 64-bit limbs of a 64-bit build
        /// (arm64-v8a, the x86_64 editor that made Goldens/Crypto "der_long"), 40,000 with the 32-bit limbs
        /// bignum.h picks for 32-bit ARM (armeabi-v7a; from mbedtls's source: no 32-bit Godot made a golden).</summary>
        internal static int MpiReadMaxFor(int limbBytes) => MpiMaxLimbs * limbBytes;

        /// <summary>mbedtls_asn1_get_len: the short form, or 0x81..0x84 and that many bytes, which need not be
        /// the shortest; 0x80 (indefinite) and longer forms are refused, so is a length past `end`.</summary>
        internal static KeyError GetLen(byte[] b, ref int p, int end, out int len)
        {
            len = 0;
            if (end - p < 1)
                return KeyError.OutOfData;
            long l;
            if ((b[p] & 0x80) == 0)
            {
                l = b[p++];
            }
            else
            {
                int n = b[p] & 0x7F;
                if (n == 0 || n > 4)
                    return KeyError.InvalidLength;
                if (end - p <= n)
                    return KeyError.OutOfData;
                p++;
                l = 0;
                while (n-- > 0)
                    l = (l << 8) | b[p++];
            }
            if (l > end - p)
                return KeyError.OutOfData;
            len = (int)l;
            return KeyError.None;
        }

        /// <summary>mbedtls_asn1_get_tag: the tag byte, then its length; `p` ends at the content.</summary>
        internal static KeyError GetTag(byte[] b, ref int p, int end, byte tag, out int len)
        {
            len = 0;
            if (end - p < 1)
                return KeyError.OutOfData;
            if (b[p] != tag)
                return KeyError.UnexpectedTag;
            p++;
            return GetLen(b, ref p, end, out len);
        }

        /// <summary>mbedtls_asn1_get_int: a small INTEGER (a key's version). Empty or negative is refused;
        /// leading 0 bytes are skipped (02 02 00 00 is 0); more than fits in an int is refused.</summary>
        internal static KeyError GetInt(byte[] b, ref int p, int end, out int value)
        {
            value = 0;
            KeyError err = GetTag(b, ref p, end, Integer, out int len);
            if (err != KeyError.None)
                return err;
            // (0 is 02 01 00, never 02 00; "This is a cryptography library. Reject negative integers.")
            if (len == 0 || (b[p] & 0x80) != 0)
                return KeyError.InvalidLength;
            while (len > 0 && b[p] == 0)
            {
                p++;
                len--;
            }
            if (len > 4 || (len == 4 && (b[p] & 0x80) != 0))
                return KeyError.InvalidLength;
            while (len-- > 0)
                value = (value << 8) | b[p++];
            return KeyError.None;
        }

        /// <summary>mbedtls_asn1_get_mpi (and mbedtls_rsa_import_raw, which reads a public key's n and e the same
        /// way): an INTEGER's bytes read as an UNSIGNED number (mbedtls_mpi_read_binary: a "negative" INTEGER is
        /// read as its bytes' value), without its leading 0 bytes (0: an empty array). A content longer than
        /// MpiReadMax is refused whatever its value, leading 0 bytes counted (Goldens/Crypto "der_long").</summary>
        internal static KeyError GetMpi(byte[] b, ref int p, int end, out byte[] value)
        {
            value = null;
            KeyError err = GetTag(b, ref p, end, Integer, out int len);
            if (err != KeyError.None)
                return err;
            if (len > MpiReadMax)
                return KeyError.NumberTooLong;
            value = Magnitude(b, p, len);
            p += len;
            return KeyError.None;
        }

        /// <summary>The unsigned big-endian number in b[at, at + len) without its leading 0 bytes.</summary>
        internal static byte[] Magnitude(byte[] b, int at, int len)
        {
            int skip = 0;
            while (skip < len && b[at + skip] == 0)
                skip++;
            var m = new byte[len - skip];
            Buffer.BlockCopy(b, at + skip, m, 0, m.Length);
            return m;
        }

        /// <summary>mbedtls_asn1_get_alg: AlgorithmIdentifier ::= SEQUENCE { OID, parameters OPTIONAL }. Gives
        /// where the OID's content is, and the parameters' tag and length (tag 0 and length 0: none).</summary>
        internal static KeyError GetAlg(byte[] b, ref int p, int end, out int oidAt, out int oidLen,
            out int paramTag, out int paramLen)
        {
            oidAt = oidLen = paramTag = paramLen = 0;
            KeyError err = GetTag(b, ref p, end, Sequence, out int len);
            if (err != KeyError.None)
                return err;
            if (end - p < 1)
                return KeyError.OutOfData;
            end = p + len;
            err = GetTag(b, ref p, end, Oid, out oidLen);
            if (err != KeyError.None)
                return err;
            oidAt = p;
            p += oidLen;
            if (p == end)
                return KeyError.None;
            paramTag = b[p++];
            err = GetLen(b, ref p, end, out paramLen);
            if (err != KeyError.None)
                return err;
            p += paramLen;
            return p != end ? KeyError.LengthMismatch : KeyError.None;
        }

        /// <summary>mbedtls_asn1_get_bitstring_null: a BIT STRING whose first (unused bits) byte is 0; `p` ends
        /// after that byte and `len` is what follows it.</summary>
        internal static KeyError GetBitStringNull(byte[] b, ref int p, int end, out int len)
        {
            KeyError err = GetTag(b, ref p, end, BitString, out len);
            if (err != KeyError.None)
                return err;
            if (len == 0)
                return KeyError.InvalidData;
            len--;
            if (b[p] != 0)
                return KeyError.InvalidData;
            p++;
            return KeyError.None;
        }

        /// <summary>A DER element as mbedtls writes one: the tag, the shortest length (mbedtls_asn1_write_len),
        /// the content.</summary>
        internal static byte[] Tlv(byte tag, byte[] content)
        {
            int n = content.Length;
            int lenBytes = n < 0x80 ? 1 : n < 0x100 ? 2 : n < 0x10000 ? 3 : n < 0x1000000 ? 4 : 5;
            var tlv = new byte[1 + lenBytes + n];
            tlv[0] = tag;
            if (lenBytes == 1)
            {
                tlv[1] = (byte)n;
            }
            else
            {
                tlv[1] = (byte)(0x80 + lenBytes - 1);
                for (int i = 0; i < lenBytes - 1; i++)
                    tlv[2 + i] = (byte)(n >> (8 * (lenBytes - 2 - i)));
            }
            Buffer.BlockCopy(content, 0, tlv, 1 + lenBytes, n);
            return tlv;
        }

        /// <summary>mbedtls_asn1_write_mpi: an INTEGER of an unsigned number, in its shortest form with a 0 byte
        /// first when the top bit is set (0 is 02 01 00).</summary>
        internal static byte[] IntegerOf(byte[] magnitude)
        {
            int skip = 0;
            while (skip < magnitude.Length && magnitude[skip] == 0)
                skip++;
            int size = magnitude.Length - skip;
            bool sign = size == 0 || (magnitude[skip] & 0x80) != 0;
            var content = new byte[size + (sign ? 1 : 0)];
            Buffer.BlockCopy(magnitude, skip, content, sign ? 1 : 0, size);
            return Tlv(Integer, content);
        }

        internal static byte[] Concat(params byte[][] parts)
        {
            int size = 0;
            foreach (byte[] part in parts)
                size += part.Length;
            var all = new byte[size];
            int at = 0;
            foreach (byte[] part in parts)
            {
                Buffer.BlockCopy(part, 0, all, at, part.Length);
                at += part.Length;
            }
            return all;
        }

        internal static bool SameBytes(byte[] b, int at, int len, byte[] want)
        {
            if (len != want.Length || at < 0 || at + len > b.Length)
                return false;
            for (int i = 0; i < len; i++)
            {
                if (b[at + i] != want[i])
                    return false;
            }
            return true;
        }
    }
}
