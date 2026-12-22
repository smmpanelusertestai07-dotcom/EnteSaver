// WolfArena.Core.Crypto, not Godot's: PBKDF2-HMAC-SHA256 (RFC 8018) with a 32-byte result, for its one use in the game:
// DeviceRestore's keys, 100,000 rounds, which a new player's PLAYER ID waits for (the look-up of the phone's copy). The
// bytes are those of HMAC after HMAC, as Godot's pbkdf2_sha256 makes them (Crypto.hmac_digest each round) and the port
// did: the rounds, and so what a guess costs somebody else, are the same. Only the work each round is less:
//   - a new HMAC object each round hashes the key's two pads again, four SHA-256 blocks where two do, and leaves garbage
//     (45 MiB in all, and the collector stops the game's threads for it). Here the pads' states are worked out once
//     (RFC 2104, 4: "implementation note") and a round is the two blocks that are left: about a quarter of the time in
//     the Editor's Mono, on whose class library the phone's build runs too, and no garbage;
//   - .NET's Rfc2898DeriveBytes keeps one HMAC object, but Mono's is hardly faster than the old way (measured);
//   - Java's PBKDF2WithHmacSHA256 (SecretKeyFactory) takes the password as characters and hashes their UTF-8: other bytes
//     for a password that is 32 raw bytes (the restore's is a SHA-256), so another look-up id than the copy's on the
//     server; its 8-bit form is not on every phone the game runs on.
// The SHA-256 block function is FIPS 180-4's, in time that does not depend on the data; the first HMAC (the salt's) is
// GCrypto's, so a key HMAC refuses is refused here too. What a round keeps is overwritten at the end.
// Tests: Tests/Core.Crypto/Pbkdf2Tests (published vectors, every length of key and salt against GCrypto.HmacDigest round
// by round), Tests/Server/ServerRestoreGoldenTests (Godot's answers).
using System;

namespace WolfArena.Core.Crypto
{
    public static class Pbkdf2
    {
        /// <summary>FIPS 180-4, 4.2.2: SHA-256's constants.</summary>
        static readonly uint[] K =
        {
            0x428a2f98, 0x71374491, 0xb5c0fbcf, 0xe9b5dba5, 0x3956c25b, 0x59f111f1, 0x923f82a4, 0xab1c5ed5,
            0xd807aa98, 0x12835b01, 0x243185be, 0x550c7dc3, 0x72be5d74, 0x80deb1fe, 0x9bdc06a7, 0xc19bf174,
            0xe49b69c1, 0xefbe4786, 0x0fc19dc6, 0x240ca1cc, 0x2de92c6f, 0x4a7484aa, 0x5cb0a9dc, 0x76f988da,
            0x983e5152, 0xa831c66d, 0xb00327c8, 0xbf597fc7, 0xc6e00bf3, 0xd5a79147, 0x06ca6351, 0x14292967,
            0x27b70a85, 0x2e1b2138, 0x4d2c6dfc, 0x53380d13, 0x650a7354, 0x766a0abb, 0x81c2c92e, 0x92722c85,
            0xa2bfe8a1, 0xa81a664b, 0xc24b8b70, 0xc76c51a3, 0xd192e819, 0xd6990624, 0xf40e3585, 0x106aa070,
            0x19a4c116, 0x1e376c08, 0x2748774c, 0x34b0bcb5, 0x391c0cb3, 0x4ed8aa4a, 0x5b9cca4f, 0x682e6ff3,
            0x748f82ee, 0x78a5636f, 0x84c87814, 0x8cc70208, 0x90befffa, 0xa4506ceb, 0xbef9a3f7, 0xc67178f2,
        };

        /// <summary>FIPS 180-4, 5.3.3: SHA-256's first state.</summary>
        static readonly uint[] First =
        {
            0x6a09e667, 0xbb67ae85, 0x3c6ef372, 0xa54ff53a, 0x510e527f, 0x9b05688c, 0x1f83d9ab, 0x5be0cd19,
        };

        /// <summary>PBKDF2-HMAC-SHA256(password, salt, rounds) with a 32-byte result (one block); fewer than 1 round is 1.
        /// A password HMAC refuses (an empty one: GCrypto.HmacDigest) gives 32 zero bytes, as Godot's script. Slow when
        /// `rounds` is: for a worker thread.</summary>
        public static byte[] HmacSha256(byte[] password, byte[] salt, long rounds)
        {
            password ??= new byte[0];
            salt ??= new byte[0];
            var output = new byte[32];
            var block = new byte[salt.Length + 4];
            Buffer.BlockCopy(salt, 0, block, 0, salt.Length);
            block[block.Length - 1] = 1;                        // (INT(1), big-endian: the first and only block)
            byte[] digest = GCrypto.HmacDigest(HashType.Sha256, password, block);
            if (digest.Length != 32)
                return output;
            byte[] key = password.Length <= 64 ? password : Hashed(password);      // (RFC 2104: a key longer than a block is hashed first)
            var w = new uint[64];
            var inner = new uint[8];
            var outer = new uint[8];
            Pad(key, 0x36, inner, w);
            Pad(key, 0x5c, outer, w);
            var u = new uint[8];                                // (the round's HMAC)
            var t = new uint[8];                                // (all of them, XORed)
            for (int i = 0; i < 8; i++)
                t[i] = u[i] = ((uint)digest[4 * i] << 24) | ((uint)digest[4 * i + 1] << 16) | ((uint)digest[4 * i + 2] << 8) | digest[4 * i + 3];
            for (long round = 1; round < rounds; round++)
            {
                HashOfDigest(inner, u, w);
                HashOfDigest(outer, u, w);
                for (int i = 0; i < 8; i++)
                    t[i] ^= u[i];
            }
            for (int i = 0; i < 8; i++)
            {
                output[4 * i] = (byte)(t[i] >> 24);
                output[4 * i + 1] = (byte)(t[i] >> 16);
                output[4 * i + 2] = (byte)(t[i] >> 8);
                output[4 * i + 3] = (byte)t[i];
            }
            if (key != password)
                Array.Clear(key, 0, key.Length);
            Array.Clear(digest, 0, digest.Length);
            foreach (uint[] words in new[] { w, inner, outer, u, t })
                Array.Clear(words, 0, words.Length);
            return output;
        }

        static byte[] Hashed(byte[] data)
        {
            var hash = new HashingContext();
            hash.Start(HashType.Sha256);
            hash.Update(data);
            return hash.Finish();
        }

        /// <summary>The state after the key's block with the HMAC pad `pad` in every byte (0x36 inner, 0x5c outer).</summary>
        static void Pad(byte[] key, uint pad, uint[] state, uint[] w)
        {
            for (int i = 0; i < 16; i++)
            {
                uint word = 0;
                for (int at = 4 * i; at < 4 * i + 4; at++)
                    word = (word << 8) | ((at < key.Length ? key[at] : 0u) ^ pad);
                w[i] = word;
            }
            Compress(First, w, state);
        }

        /// <summary>digest = SHA-256 of (the pad's block, then `digest`), from the state after that block: one more block, the
        /// 32 bytes, SHA-256's padding and the length of the 96 bytes in bits.</summary>
        static void HashOfDigest(uint[] pad, uint[] digest, uint[] w)
        {
            for (int i = 0; i < 8; i++)
                w[i] = digest[i];
            w[8] = 0x80000000;
            for (int i = 9; i < 15; i++)
                w[i] = 0;
            w[15] = (64 + 32) * 8;
            Compress(pad, w, digest);
        }

        /// <summary>FIPS 180-4, 6.2.2: the state after the block w[0..15] from the state `from`, into `to`. w holds the
        /// whole message schedule after it.</summary>
        static void Compress(uint[] from, uint[] w, uint[] to)
        {
            for (int i = 16; i < 64; i++)
            {
                uint x = w[i - 15], y = w[i - 2];
                w[i] = w[i - 16] + w[i - 7] + (((x >> 7) | (x << 25)) ^ ((x >> 18) | (x << 14)) ^ (x >> 3))
                    + (((y >> 17) | (y << 15)) ^ ((y >> 19) | (y << 13)) ^ (y >> 10));
            }
            uint a = from[0], b = from[1], c = from[2], d = from[3], e = from[4], f = from[5], g = from[6], h = from[7];
            for (int i = 0; i < 64; i++)
            {
                uint t1 = h + (((e >> 6) | (e << 26)) ^ ((e >> 11) | (e << 21)) ^ ((e >> 25) | (e << 7))) + ((e & f) ^ (~e & g)) + K[i] + w[i];
                uint t2 = (((a >> 2) | (a << 30)) ^ ((a >> 13) | (a << 19)) ^ ((a >> 22) | (a << 10))) + ((a & b) ^ (a & c) ^ (b & c));
                h = g;
                g = f;
                f = e;
                e = d + t1;
                d = c;
                c = b;
                b = a;
                a = t1 + t2;
            }
            to[0] = from[0] + a;
            to[1] = from[1] + b;
            to[2] = from[2] + c;
            to[3] = from[3] + d;
            to[4] = from[4] + e;
            to[5] = from[5] + f;
            to[6] = from[6] + g;
            to[7] = from[7] + h;
        }
    }
}
