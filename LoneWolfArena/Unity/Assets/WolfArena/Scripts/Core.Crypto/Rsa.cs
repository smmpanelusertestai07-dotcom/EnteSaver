// WolfArena.Core.Crypto: the rules of Godot 4.7.2's RSA (modules/mbedtls/crypto_mbedtls.cpp over mbedtls 3.6's
// rsa.c, pk_wrap.c and constant_time.c) that need no private key: the EMSA-PKCS1-v1_5 block a signature signs,
// the public-key operation, signature verification, the padding check of a decrypted block, and whether a private
// key's CRT numbers work. The private-key operation itself is the system's (IRsaBackend, SystemRsa.cs); these
// rules around it make every answer mbedtls's on each runtime the game meets (CoreCLR and OpenSSL under dotnet
// test, Mono in the Unity Editor and under IL2CPP on the phone), proven by Goldens/Crypto. System.Numerics.BigInteger
// (not constant-time) computes with public numbers here (n, e, a signature, a ciphertext); a private key's numbers go
// through it only in CrtKey, once per key and never with an input from outside.
// Ported from the Godot Engine 4.7.2 (MIT, Copyright (c) 2014-present Godot Engine contributors; Copyright (c)
// 2007-2014 Juan Linietsky, Ariel Manzur) and Mbed TLS 3.6 (Apache License 2.0, Copyright The Mbed TLS
// Contributors), changed: rewritten in C#, PKCS#1 v1.5 only. Their notices: Assets/WolfArena/Licences.txt.
using System;
using System.Numerics;

namespace WolfArena.Core.Crypto
{
    internal static class Rsa
    {
        // the hash's OID in a DigestInfo (mbedtls oid.c): MD5, SHA-1, SHA-256
        static readonly byte[] Md5Oid = { 0x2a, 0x86, 0x48, 0x86, 0xf7, 0x0d, 0x02, 0x05 };
        static readonly byte[] Sha1Oid = { 0x2b, 0x0e, 0x03, 0x02, 0x1a };
        static readonly byte[] Sha256Oid = { 0x60, 0x86, 0x48, 0x01, 0x65, 0x03, 0x04, 0x02, 0x01 };

        /// <summary>CryptoMbedTLS::md_type_from_hashtype: a digest's size, 0 for a value that is no hash type.</summary>
        internal static int DigestSize(HashType hash)
        {
            switch (hash)
            {
                case HashType.Md5: return 16;
                case HashType.Sha1: return 20;
                case HashType.Sha256: return 32;
                default: return 0;
            }
        }

        static byte[] Oid(HashType hash) => hash == HashType.Md5 ? Md5Oid : hash == HashType.Sha1 ? Sha1Oid : Sha256Oid;

        /// <summary>rsa_rsassa_pkcs1_v15_encode: 0x00 0x01, 0xFF bytes (8 at least), 0x00, then DigestInfo ::=
        /// SEQUENCE { SEQUENCE { the hash's OID, NULL }, OCTET STRING digest } with one-byte lengths, `k` bytes in
        /// all. Null for a digest that is not the hash's size, or a key too short for it.</summary>
        internal static byte[] SignatureBlock(HashType hash, byte[] digest, int k)
        {
            int size = DigestSize(hash);
            if (size == 0 || digest == null || digest.Length != size)
                return null;
            byte[] oid = Oid(hash);
            int pad = k - (10 + oid.Length + size) - 3;
            if (pad < 8)
                return null;
            var block = new byte[k];
            block[1] = 0x01;
            for (int i = 0; i < pad; i++)
                block[2 + i] = 0xFF;
            int p = 3 + pad;
            block[p++] = 0x30;
            block[p++] = (byte)(0x08 + oid.Length + size);
            block[p++] = 0x30;
            block[p++] = (byte)(0x04 + oid.Length);
            block[p++] = 0x06;
            block[p++] = (byte)oid.Length;
            Buffer.BlockCopy(oid, 0, block, p, oid.Length);
            p += oid.Length;
            block[p++] = 0x05;
            block[p++] = 0x00;
            block[p++] = 0x04;
            block[p++] = (byte)size;
            Buffer.BlockCopy(digest, 0, block, p, size);
            return block;
        }

        /// <summary>Not mbedtls's: the DigestInfo that ends a SignatureBlock of `hash` (10 bytes of DER around the OID
        /// and the digest): what a keeper that pads with EMSA-PKCS1-v1_5 itself signs (CryptoKey.Held).</summary>
        internal static byte[] DigestInfo(byte[] block, HashType hash)
        {
            int size = 10 + Oid(hash).Length + DigestSize(hash);
            var info = new byte[size];
            Buffer.BlockCopy(block, block.Length - size, info, 0, size);
            return info;
        }

        /// <summary>mbedtls_rsa_public: input ^ e mod n, as many bytes as the modulus; null unless the input has
        /// that many bytes and is below n.</summary>
        internal static byte[] PublicOp(RsaKeyData key, byte[] input)
        {
            int k = key.N.Length;
            if (input == null || input.Length != k || !Below(input, key.N))
                return null;
            return BigEndian(BigInteger.ModPow(Unsigned(input), Unsigned(key.E), Unsigned(key.N)), k);
        }

        /// <summary>rsa_verify_wrap and mbedtls_rsa_rsassa_pkcs1_v15_verify: a signature of exactly the modulus's
        /// size (a byte more is MBEDTLS_ERR_PK_SIG_LEN_MISMATCH: false too), below n, whose public-key operation is
        /// exactly SignatureBlock (mbedtls compares the whole block: no other spelling of it passes).</summary>
        internal static bool Verify(RsaKeyData key, HashType hash, byte[] digest, byte[] signature)
        {
            byte[] want = SignatureBlock(hash, digest, key.N.Length);
            if (want == null)
                return false;
            byte[] got = PublicOp(key, signature);
            return got != null && Same(got, want);
        }

        /// <summary>mbedtls_ct_rsaes_pkcs1_v15_unpadding, and as it does, without a branch on the block's bytes
        /// until the end (Bleichenbacher): 0x00 0x02, at least 8 bytes that are not 0, a 0, then the message.
        /// Null when the block is not that.</summary>
        internal static byte[] EncryptionMessage(byte[] block)
        {
            int k = block.Length;
            int bad = block[0] | (block[1] ^ 0x02);
            int done = 0, padCount = 0;
            for (int i = 2; i < k; i++)
            {
                done |= ((block[i] - 1) >> 31) & 1;        // 1 from the first 0 byte on
                padCount += done ^ 1;
            }
            bad |= done ^ 1;                                // no 0 byte: padding only
            bad |= ((padCount - 8) >> 31) & 1;              // fewer than 8 padding bytes
            if (bad != 0)
                return null;
            var message = new byte[k - padCount - 3];
            Buffer.BlockCopy(block, padCount + 3, message, 0, message.Length);
            return message;
        }

        /// <summary>Whether mbedtls_rsa_private answers with this key. It computes with p, q, dp, dq and qinv (CRT;
        /// never d) and checks its answer with e and n before giving it (a glitch check), so a key whose CRT
        /// numbers do not belong to its n and e loads and saves, but never signs or decrypts (Goldens/Crypto
        /// "private_text": a changed p or qinv signs nothing, a changed d signs as before). With p and q prime (as
        /// in every key a library makes) the CRT answer is right for every input when p q = n, e dp = 1 mod
        /// (p - 1), e dq = 1 mod (q - 1) and q qinv = 1 mod p, and wrong for nearly every input when one of them
        /// fails. Checked here, once per key, because a system library may mend such a key instead (OpenSSL
        /// recomputes a wrong CRT answer with d).</summary>
        internal static bool CrtWorks(RsaKeyData key)
        {
            if (key == null || !key.IsPrivate)
                return false;
            BigInteger p = Unsigned(key.P), q = Unsigned(key.Q), e = Unsigned(key.E);
            if (p <= BigInteger.One || q <= BigInteger.One)
                return false;
            return p * q == Unsigned(key.N)
                && BigInteger.Remainder(e * Unsigned(key.DP), p - BigInteger.One).IsOne
                && BigInteger.Remainder(e * Unsigned(key.DQ), q - BigInteger.One).IsOne
                && BigInteger.Remainder(q * Unsigned(key.QP), p).IsOne;
        }

        /// <summary>The key as mbedtls_rsa_private computes with it, in the form a system library takes: null when
        /// its CRT numbers do not work (CrtWorks: it signs and decrypts nothing); otherwise its n, e, p and q, its
        /// dp, dq and qinv reduced (mod p - 1, q - 1, p), and a d that agrees with them. mbedtls never reads d there
        /// (a key with a changed d signs as before), while the system libraries check it: OpenSSL refuses a key
        /// whose d e is not 1 mod lcm(p - 1, q - 1) ("d e not congruent to 1"), Mono one whose dp is not d mod
        /// (p - 1). Such a d is replaced by e^-1 mod lcm(p - 1, q - 1), the d mbedtls_rsa_gen_key writes: the
        /// private-key operation gives the same answers for every input as the key itself does in Godot.</summary>
        internal static RsaKeyData CrtKey(RsaKeyData key)
        {
            if (!CrtWorks(key))
                return null;
            BigInteger p = Unsigned(key.P), q = Unsigned(key.Q), d = Unsigned(key.D);
            BigInteger p1 = p - BigInteger.One, q1 = q - BigInteger.One;
            BigInteger dp = BigInteger.Remainder(Unsigned(key.DP), p1), dq = BigInteger.Remainder(Unsigned(key.DQ), q1);
            if (BigInteger.Remainder(d, p1) != dp || BigInteger.Remainder(d, q1) != dq)
                d = Inverse(Unsigned(key.E), p1 / BigInteger.GreatestCommonDivisor(p1, q1) * q1);
            int k = key.N.Length;
            return new RsaKeyData
            {
                N = key.N, E = key.E, P = key.P, Q = key.Q,
                D = Trimmed(BigEndian(d, k)), DP = Trimmed(BigEndian(dp, k)), DQ = Trimmed(BigEndian(dq, k)),
                QP = Trimmed(BigEndian(BigInteger.Remainder(Unsigned(key.QP), p), k)),
            };
        }

        /// <summary>a^-1 mod m (extended Euclid), for a and m with no common factor (CrtKey's e and lcm(p - 1,
        /// q - 1): e dp = 1 mod (p - 1) and e dq = 1 mod (q - 1) say so).</summary>
        static BigInteger Inverse(BigInteger a, BigInteger m)
        {
            BigInteger r0 = m, r1 = BigInteger.Remainder(a, m), t0 = BigInteger.Zero, t1 = BigInteger.One;
            while (!r1.IsZero)
            {
                BigInteger quotient = BigInteger.DivRem(r0, r1, out BigInteger r2);
                r0 = r1;
                r1 = r2;
                BigInteger t2 = t0 - quotient * t1;
                t0 = t1;
                t1 = t2;
            }
            return t0.Sign < 0 ? t0 + m : t0;
        }

        /// <summary>Whether `value` (as many big-endian bytes as `modulus`) is below it.</summary>
        internal static bool Below(byte[] value, byte[] modulus)
        {
            if (value.Length != modulus.Length)
                return value.Length < modulus.Length;
            for (int i = 0; i < value.Length; i++)
            {
                if (value[i] != modulus[i])
                    return value[i] < modulus[i];
            }
            return false;
        }

        /// <summary>The same bytes, compared in a time that depends only on their length.</summary>
        internal static bool Same(byte[] a, byte[] b)
        {
            if (a.Length != b.Length)
                return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++)
                diff |= a[i] ^ b[i];
            return diff == 0;
        }

        /// <summary>An unsigned big-endian number (RsaKeyData's form).</summary>
        internal static BigInteger Unsigned(byte[] bigEndian)
        {
            var little = new byte[bigEndian.Length + 1];      // (a 0 byte on top: never negative)
            for (int i = 0; i < bigEndian.Length; i++)
                little[i] = bigEndian[bigEndian.Length - 1 - i];
            return new BigInteger(little);
        }

        /// <summary>A number below 256^size as exactly `size` big-endian bytes.</summary>
        internal static byte[] BigEndian(BigInteger value, int size)
        {
            byte[] little = value.ToByteArray();             // little-endian two's complement, maybe with a 0 on top
            var big = new byte[size];
            for (int i = 0; i < little.Length && i < size; i++)
                big[size - 1 - i] = little[i];
            return big;
        }

        /// <summary>A number's big-endian bytes without the 0 bytes in front (RsaKeyData's form).</summary>
        internal static byte[] Trimmed(byte[] bigEndian)
        {
            if (bigEndian == null)
                return null;
            int at = 0;
            while (at < bigEndian.Length && bigEndian[at] == 0)
                at++;
            var trimmed = new byte[bigEndian.Length - at];
            Buffer.BlockCopy(bigEndian, at, trimmed, 0, trimmed.Length);
            return trimmed;
        }

        /// <summary>A number's big-endian bytes with 0 bytes in front up to `size` (left as it is when longer).</summary>
        internal static byte[] Padded(byte[] bigEndian, int size)
        {
            if (bigEndian.Length >= size)
                return bigEndian;
            var padded = new byte[size];
            Buffer.BlockCopy(bigEndian, 0, padded, size - bigEndian.Length, bigEndian.Length);
            return padded;
        }
    }
}
