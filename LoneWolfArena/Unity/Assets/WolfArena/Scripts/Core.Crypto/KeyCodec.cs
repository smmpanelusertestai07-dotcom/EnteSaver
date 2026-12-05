// WolfArena.Core.Crypto: Godot's RSA key texts, read and written as Godot 4.7.2 does. A player's account IS
// the key file Godot wrote (user://net_identity%s.key: CryptoKey.save of the private key) and the player id is
// the SHA-256 of the public key's PEM text (cloud.gd _use_key), so the text written here must be Godot's to
// the byte, and every text Godot loads must load here (PLAN 2.5: a key that does not load is quarantined, never
// replaced). Godot's CryptoKey (modules/mbedtls/crypto_mbedtls.cpp) gives mbedtls 3.6 the text's UTF-8 with a
// 0 byte after it (load_from_string), or the file's bytes with a 0 byte after them (load), and writes with
// mbedtls_pk_write_key_pem / mbedtls_pk_write_pubkey_pem. This is that path (pkparse.c, rsa.c
// mbedtls_rsa_parse_key / _parse_pubkey / _complete / _check_pubkey, pkwrite.c), proven by Goldens/Crypto.
// RSA keys only: Godot would also load an elliptic-curve key, which this game never makes or reads.
// Internal: CryptoKey and the RSA backend (STEP 1c) are its users.
// Ported from the Godot Engine 4.7.2 (MIT, Copyright (c) 2014-present Godot Engine contributors; Copyright (c)
// 2007-2014 Juan Linietsky, Ariel Manzur) and Mbed TLS 3.6 (Apache License 2.0, Copyright The Mbed TLS
// Contributors), changed: rewritten in C#, RSA keys only. Their notices: Assets/WolfArena/Licences.txt.
using System.Text;

namespace WolfArena.Core.Crypto
{
    /// <summary>An RSA key's numbers as mbedtls keeps them once Godot loaded a key: unsigned big-endian,
    /// without leading 0 bytes. A public key has N and E only.</summary>
    internal sealed class RsaKeyData
    {
        internal byte[] N, E, D, P, Q, DP, DQ, QP;

        internal bool IsPrivate => D != null;

        internal RsaKeyData PublicPart() => new RsaKeyData { N = N, E = E };
    }

    internal static class KeyCodec
    {
        /// <summary>MBEDTLS_MPI_MAX_SIZE: the largest modulus mbedtls takes, in bytes (8192 bits).</summary>
        internal const int MpiMaxSize = 1024;
        /// <summary>RSA_PRV_DER_MAX_BYTES (pkwrite.h): mbedtls_pk_write_key_pem fails on a longer DER, and
        /// save_to_string then gives "" (a loaded key with a 5000-byte p: Goldens/Crypto "der").</summary>
        internal const int PrivateDerMax = 47 + 3 * MpiMaxSize + 5 * (MpiMaxSize / 2 + MpiMaxSize % 2);
        /// <summary>RSA_PUB_DER_MAX_BYTES (pkwrite.h).</summary>
        internal const int PublicDerMax = 38 + 2 * MpiMaxSize;

        internal const string PrivateLabel = "RSA PRIVATE KEY";
        internal const string PublicLabel = "PUBLIC KEY";

        static readonly byte[] RsaOid = { 0x2a, 0x86, 0x48, 0x86, 0xf7, 0x0d, 0x01, 0x01, 0x01 };     // rsaEncryption
        static readonly byte[] EcOid = { 0x2a, 0x86, 0x48, 0xce, 0x3d, 0x02, 0x01 };                // id-ecPublicKey
        static readonly byte[] EcDhOid = { 0x2b, 0x81, 0x04, 0x01, 0x0c };                         // id-ecDH
        // AlgorithmIdentifier { rsaEncryption, NULL }, as mbedtls writes it in a SubjectPublicKeyInfo.
        static readonly byte[] RsaAlgorithm =
            { 0x30, 0x0d, 0x06, 0x09, 0x2a, 0x86, 0x48, 0x86, 0xf7, 0x0d, 0x01, 0x01, 0x01, 0x05, 0x00 };

        /// <summary>What CryptoKey.load_from_string gives mbedtls: the text's UTF-8 and a 0 byte (nothing at all
        /// for ""). A lone UTF-16 surrogate becomes U+FFFD, as Godot's String.utf8() writes it.</summary>
        internal static byte[] TextBuffer(string text)
        {
            if (string.IsNullOrEmpty(text))
                return new byte[0];
            byte[] utf8 = Encoding.UTF8.GetBytes(text);
            var buffer = new byte[utf8.Length + 1];
            System.Buffer.BlockCopy(utf8, 0, buffer, 0, utf8.Length);
            return buffer;
        }

        /// <summary>What CryptoKey.load gives mbedtls: the file's bytes and a 0 byte.</summary>
        internal static byte[] FileBuffer(byte[] file)
        {
            var buffer = new byte[file.Length + 1];
            System.Buffer.BlockCopy(file, 0, buffer, 0, file.Length);
            return buffer;
        }

        /// <summary>mbedtls_pk_parse_key (CryptoKeyMbedTLS::_parse_key, no password): an "RSA PRIVATE KEY"
        /// block (PKCS#1), an "EC PRIVATE KEY" block, a "PRIVATE KEY" block (PKCS#8), an "ENCRYPTED PRIVATE KEY"
        /// block, in that order; a block that is there but bad stops it. Without a block: the whole buffer as DER
        /// (PKCS#8, then PKCS#1), which the 0 byte after it always spoils. Null when Godot gives FAILED.</summary>
        internal static RsaKeyData ParsePrivate(byte[] buffer, out KeyError why)
        {
            why = KeyError.Empty;
            if (buffer == null || buffer.Length == 0)
                return null;
            byte[] der;
            switch (ReadPem(buffer, PrivateLabel, out der, out why))
            {
                case Pem.Found.Block:
                    return RsaPrivateKey(der, 0, der.Length, out why);
                case Pem.Found.NoBlock:
                    break;
                default:
                    return null;
            }
            switch (ReadPem(buffer, "EC PRIVATE KEY", out der, out why))
            {
                case Pem.Found.Block:
                    why = KeyError.NotRsa;
                    return null;
                case Pem.Found.NoBlock:
                    break;
                default:
                    return null;
            }
            switch (ReadPem(buffer, "PRIVATE KEY", out der, out why))
            {
                case Pem.Found.Block:
                    return Pkcs8(der, 0, der.Length, out why);
                case Pem.Found.NoBlock:
                    break;
                default:
                    return null;
            }
            switch (ReadPem(buffer, "ENCRYPTED PRIVATE KEY", out der, out why))
            {
                case Pem.Found.Block:
                    why = KeyError.EncryptedKey;
                    return null;
                case Pem.Found.NoBlock:
                    break;
                default:
                    return null;
            }
            RsaKeyData key = Pkcs8(buffer, 0, buffer.Length, out why) ?? RsaPrivateKey(buffer, 0, buffer.Length, out why);
            why = key != null ? KeyError.None : KeyError.NoKey;
            return key;
        }

        /// <summary>mbedtls_pk_parse_public_key: an "RSA PUBLIC KEY" block (PKCS#1), then a "PUBLIC KEY" block
        /// (SubjectPublicKeyInfo); a block that is there but bad stops it. Without a block: the whole buffer as
        /// a PKCS#1 RSAPublicKey, and only if that fails on its very first tag, as a SubjectPublicKeyInfo.
        /// Null when Godot gives FAILED.</summary>
        internal static RsaKeyData ParsePublic(byte[] buffer, out KeyError why)
        {
            why = KeyError.Empty;
            if (buffer == null || buffer.Length == 0)
                return null;
            byte[] der;
            int p = 0;
            switch (ReadPem(buffer, "RSA PUBLIC KEY", out der, out why))
            {
                case Pem.Found.Block:
                    return RsaPublicKey(der, 0, der.Length, out why);
                case Pem.Found.NoBlock:
                    break;
                default:
                    return null;
            }
            switch (ReadPem(buffer, PublicLabel, out der, out why))
            {
                case Pem.Found.Block:
                    return SubjectPublicKey(der, ref p, der.Length, out why);
                case Pem.Found.NoBlock:
                    break;
                default:
                    return null;
            }
            RsaKeyData key = RsaPublicKey(buffer, 0, buffer.Length, out why);
            if (key == null && why == KeyError.UnexpectedTag)
                key = SubjectPublicKey(buffer, ref p, buffer.Length, out why);
            if (key == null)
                why = KeyError.NoKey;
            return key;
        }

        /// <summary>The DER of a SubjectPublicKeyInfo (mbedtls_pk_write_pubkey_der): SEQUENCE { rsaEncryption
        /// NULL, BIT STRING { SEQUENCE { n, e } } }. Null without a key.</summary>
        internal static byte[] PublicDer(RsaKeyData key)
        {
            if (key == null || IsZero(key.N) || IsZero(key.E))
                return null;
            byte[] rsa = Der.Tlv(Der.Sequence, Der.Concat(Der.IntegerOf(key.N), Der.IntegerOf(key.E)));
            byte[] bits = Der.Tlv(Der.BitString, Der.Concat(new byte[] { 0 }, rsa));
            byte[] der = Der.Tlv(Der.Sequence, Der.Concat(RsaAlgorithm, bits));
            return der.Length > PublicDerMax ? null : der;
        }

        /// <summary>The DER of an RSAPrivateKey (mbedtls_rsa_write_key): SEQUENCE { 0, n, e, d, p, q, dp, dq, qinv }.
        /// Null for a public key (mbedtls_rsa_export_crt: not a private key) or one too long to write.</summary>
        internal static byte[] PrivateDer(RsaKeyData key)
        {
            if (key == null || IsZero(key.N) || IsZero(key.E) || IsZero(key.D) || IsZero(key.P) || IsZero(key.Q))
                return null;
            byte[] der = Der.Tlv(Der.Sequence, Der.Concat(Der.IntegerOf(new byte[0]), Der.IntegerOf(key.N),
                Der.IntegerOf(key.E), Der.IntegerOf(key.D), Der.IntegerOf(key.P), Der.IntegerOf(key.Q),
                Der.IntegerOf(key.DP ?? new byte[0]), Der.IntegerOf(key.DQ ?? new byte[0]),
                Der.IntegerOf(key.QP ?? new byte[0])));
            return der.Length > PrivateDerMax ? null : der;
        }

        /// <summary>CryptoKey.save_to_string(true): Godot's "PUBLIC KEY" text, or "" when there is none.</summary>
        internal static string PublicPem(RsaKeyData key)
        {
            byte[] der = PublicDer(key);
            return der == null ? "" : Pem.Write(PublicLabel, der);
        }

        /// <summary>CryptoKey.save_to_string(false): Godot's "RSA PRIVATE KEY" text, or "" when there is none
        /// (a public key, or a key too long to write).</summary>
        internal static string PrivatePem(RsaKeyData key)
        {
            byte[] der = PrivateDer(key);
            return der == null ? "" : Pem.Write(PrivateLabel, der);
        }

        /// <summary>Words for the log line of a key that did not load.</summary>
        internal static string Why(KeyError error)
        {
            switch (error)
            {
                case KeyError.None: return "ok";
                case KeyError.Empty: return "empty";
                case KeyError.NoKey: return "no key block (PEM) and no DER key";
                case KeyError.PemBad: return "the key block's base64 is bad or empty";
                case KeyError.PemEncrypted: return "an encrypted key block (Proc-Type: 4,ENCRYPTED)";
                case KeyError.EncryptedKey: return "an encrypted PKCS#8 key (ENCRYPTED PRIVATE KEY)";
                case KeyError.OutOfData: return "DER: cut short";
                case KeyError.UnexpectedTag: return "DER: an unexpected tag";
                case KeyError.InvalidLength: return "DER: a bad length or INTEGER";
                case KeyError.LengthMismatch: return "DER: bytes left over";
                case KeyError.InvalidData: return "DER: a bad BIT STRING";
                case KeyError.NumberTooLong: return "DER: a number longer than mbedtls reads";
                case KeyError.BadVersion: return "a version other than 0";
                case KeyError.UnknownAlgorithm: return "not an RSA key (algorithm)";
                case KeyError.BadNumbers: return "the RSA numbers fail mbedtls's checks";
                case KeyError.NotRsa: return "an elliptic-curve key (only RSA keys are read)";
                default: return "unknown";
            }
        }

        /// <summary>mbedtls_pem_read_buffer as pk_parse_key calls it: only on a buffer that ends with its 0 byte
        /// ("Avoid calling mbedtls_pem_read_buffer() on non-null-terminated string").</summary>
        static Pem.Found ReadPem(byte[] buffer, string label, out byte[] der, out KeyError why)
        {
            der = null;
            why = KeyError.None;
            if (buffer[buffer.Length - 1] != 0)
                return Pem.Found.NoBlock;
            Pem.Found found = Pem.Read(buffer, label, out der);
            if (found == Pem.Found.Bad)
                why = KeyError.PemBad;
            else if (found == Pem.Found.Encrypted)
                why = KeyError.PemEncrypted;
            return found;
        }

        /// <summary>mbedtls_rsa_parse_key: RSAPrivateKey ::= SEQUENCE { version 0, n, e, d, p, q, dp, dq, qinv }
        /// filling b[start, end) exactly (no otherPrimeInfos); every number non-zero; then rsa_complete and
        /// rsa_check_pubkey. d, dp, dq and qinv are kept as they are (mbedtls does not check them against p
        /// and q: a key with a wrong one loads, and then cannot sign: Goldens/Crypto "private_text").</summary>
        static RsaKeyData RsaPrivateKey(byte[] b, int start, int end, out KeyError why)
        {
            int p = start;
            why = Der.GetTag(b, ref p, end, Der.Sequence, out int len);
            if (why != KeyError.None)
                return null;
            if (end != p + len)
            {
                why = KeyError.LengthMismatch;
                return null;
            }
            why = Der.GetInt(b, ref p, end, out int version);
            if (why != KeyError.None)
                return null;
            if (version != 0)
            {
                why = KeyError.BadVersion;
                return null;
            }
            var v = new byte[8][];
            for (int i = 0; i < v.Length; i++)
            {
                why = Der.GetMpi(b, ref p, end, out v[i]);
                if (why != KeyError.None)
                    return null;
                if (v[i].Length == 0)           // (asn1_get_nonzero_mpi)
                {
                    why = KeyError.BadNumbers;
                    return null;
                }
            }
            var key = new RsaKeyData { N = v[0], E = v[1], D = v[2], P = v[3], Q = v[4], DP = v[5], DQ = v[6], QP = v[7] };
            why = CheckNumbers(key);
            if (why != KeyError.None)
                return null;
            if (p != end)
            {
                why = KeyError.LengthMismatch;
                return null;
            }
            return key;
        }

        /// <summary>mbedtls_rsa_parse_pubkey: RSAPublicKey ::= SEQUENCE { n, e } filling b[start, end) exactly;
        /// the INTEGERs read as unsigned numbers; then rsa_complete and rsa_check_pubkey.</summary>
        static RsaKeyData RsaPublicKey(byte[] b, int start, int end, out KeyError why)
        {
            int p = start;
            why = Der.GetTag(b, ref p, end, Der.Sequence, out int len);
            if (why != KeyError.None)
                return null;
            if (end != p + len)
            {
                why = KeyError.LengthMismatch;
                return null;
            }
            why = Der.GetMpi(b, ref p, end, out byte[] n);
            if (why != KeyError.None)
                return null;
            why = Der.GetMpi(b, ref p, end, out byte[] e);
            if (why != KeyError.None)
                return null;
            var key = new RsaKeyData { N = n, E = e };
            why = CheckNumbers(key);
            if (why != KeyError.None)
                return null;
            if (p != end)
            {
                why = KeyError.LengthMismatch;
                return null;
            }
            return key;
        }

        /// <summary>mbedtls_pk_parse_subpubkey: SubjectPublicKeyInfo ::= SEQUENCE { AlgorithmIdentifier,
        /// BIT STRING }. Bytes after its SEQUENCE are not looked at (Goldens/Crypto "der": "SPKI: bytes after its
        /// SEQUENCE" loads); inside it nothing may follow the BIT STRING, nor the RSAPublicKey inside that.</summary>
        static RsaKeyData SubjectPublicKey(byte[] b, ref int p, int end, out KeyError why)
        {
            why = Der.GetTag(b, ref p, end, Der.Sequence, out int len);
            if (why != KeyError.None)
                return null;
            end = p + len;
            why = Algorithm(b, ref p, end);
            if (why != KeyError.None)
                return null;
            why = Der.GetBitStringNull(b, ref p, end, out len);
            if (why != KeyError.None)
                return null;
            if (p + len != end)
            {
                why = KeyError.LengthMismatch;
                return null;
            }
            RsaKeyData key = RsaPublicKey(b, p, end, out why);
            if (key != null)
                p = end;
            return key;
        }

        /// <summary>pk_parse_key_pkcs8_unencrypted_der: PrivateKeyInfo ::= SEQUENCE { version 0,
        /// AlgorithmIdentifier, OCTET STRING { RSAPrivateKey } }, the key ending exactly where b[start, end)
        /// ends (no attributes, nothing after the SEQUENCE: Goldens/Crypto "der").</summary>
        static RsaKeyData Pkcs8(byte[] b, int start, int end, out KeyError why)
        {
            int p = start;
            why = Der.GetTag(b, ref p, end, Der.Sequence, out int len);
            if (why != KeyError.None)
                return null;
            int seqEnd = p + len;
            why = Der.GetInt(b, ref p, seqEnd, out int version);
            if (why != KeyError.None)
                return null;
            if (version != 0)
            {
                why = KeyError.BadVersion;
                return null;
            }
            why = Algorithm(b, ref p, seqEnd);
            if (why != KeyError.None)
                return null;
            why = Der.GetTag(b, ref p, seqEnd, Der.OctetString, out len);
            if (why != KeyError.None)
                return null;
            if (len < 1)
            {
                why = KeyError.OutOfData;
                return null;
            }
            RsaKeyData key = RsaPrivateKey(b, p, p + len, out why);
            if (key == null)
                return null;
            if (p + len != end)
            {
                why = KeyError.LengthMismatch;
                return null;
            }
            return key;
        }

        /// <summary>pk_get_pk_alg for the RSA keys this game has: rsaEncryption with no parameters or an empty
        /// NULL. An elliptic-curve algorithm is NotRsa (Godot would go on to read an EC key), any other unknown.</summary>
        static KeyError Algorithm(byte[] b, ref int p, int end)
        {
            KeyError err = Der.GetAlg(b, ref p, end, out int oidAt, out int oidLen, out int paramTag, out int paramLen);
            if (err != KeyError.None)
                return err;
            if (Der.SameBytes(b, oidAt, oidLen, RsaOid))
                return (paramTag != Der.Null && paramTag != 0) || paramLen != 0 ? KeyError.UnknownAlgorithm : KeyError.None;
            if (Der.SameBytes(b, oidAt, oidLen, EcOid) || Der.SameBytes(b, oidAt, oidLen, EcDhOid))
                return KeyError.NotRsa;
            return KeyError.UnknownAlgorithm;
        }

        /// <summary>mbedtls_rsa_complete, rsa_check_context and mbedtls_rsa_check_pubkey on a key that has all its
        /// numbers (a private key) or n and e only: n odd, at least 128 bits and at most MBEDTLS_MPI_MAX_SIZE
        /// bytes; e odd, at least 3 and below n; p and q odd; none of them 0.</summary>
        static KeyError CheckNumbers(RsaKeyData key)
        {
            if (IsZero(key.N) || IsZero(key.E))
                return KeyError.BadNumbers;
            if (key.N.Length > MpiMaxSize || !IsOdd(key.N) || BitLength(key.N) < 128)
                return KeyError.BadNumbers;
            if (!IsOdd(key.E) || BitLength(key.E) < 2 || Compare(key.E, key.N) >= 0)
                return KeyError.BadNumbers;
            if (key.IsPrivate)
            {
                if (IsZero(key.D) || IsZero(key.DP) || IsZero(key.DQ) || IsZero(key.QP))
                    return KeyError.BadNumbers;
                if (!IsOdd(key.P) || !IsOdd(key.Q))
                    return KeyError.BadNumbers;
            }
            return KeyError.None;
        }

        // (magnitudes: no leading 0 bytes, so the longer one is the larger)
        static bool IsZero(byte[] m) => m == null || m.Length == 0;

        static bool IsOdd(byte[] m) => m != null && m.Length > 0 && (m[m.Length - 1] & 1) != 0;

        static int BitLength(byte[] m)
        {
            if (m.Length == 0)
                return 0;
            int bits = 0;
            for (int top = m[0]; top != 0; top >>= 1)
                bits++;
            return (m.Length - 1) * 8 + bits;
        }

        static int Compare(byte[] a, byte[] b)
        {
            if (a.Length != b.Length)
                return a.Length < b.Length ? -1 : 1;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i])
                    return a[i] < b[i] ? -1 : 1;
            }
            return 0;
        }
    }
}
