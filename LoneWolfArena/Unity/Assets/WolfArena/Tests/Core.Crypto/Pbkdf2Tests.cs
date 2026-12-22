// PBKDF2-HMAC-SHA256 (Scripts/Core.Crypto/Pbkdf2.cs): DeviceRestore's keys, whose bytes must never change (the look-up id
// and the keys of every copy the game's server holds come from them). Held to the vectors others published, to HMAC after
// HMAC (GCrypto.HmacDigest each round: how Godot's pbkdf2_sha256 makes them) for every length of key and salt around
// SHA-256's blocks, and to what it promises: the arrays it is given stay as they are, and a round leaves no garbage (that
// one test is no golden one: the golden runner's phone counts no bytes).
// Godot's own answers: Tests/Server/ServerRestoreGoldenTests (pbkdf2_sha256 and derive, Goldens/Server/restore.json).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using NUnit.Framework;

namespace WolfArena.Core.Crypto.Tests
{
    public class Pbkdf2Tests
    {
        static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);

        static string I(long n) => n.ToString(CultureInfo.InvariantCulture);

        /// <summary>RFC 8018's formula by the book: every round an HMAC of its own.</summary>
        static byte[] HmacAfterHmac(byte[] password, byte[] salt, long rounds)
        {
            var block = new byte[salt.Length + 4];
            Buffer.BlockCopy(salt, 0, block, 0, salt.Length);
            block[block.Length - 1] = 1;
            byte[] u = GCrypto.HmacDigest(HashType.Sha256, password, block);
            var t = (byte[])u.Clone();
            for (long round = 1; round < rounds; round++)
            {
                u = GCrypto.HmacDigest(HashType.Sha256, password, u);
                for (int i = 0; i < t.Length; i++)
                    t[i] ^= u[i];
            }
            return t;
        }

        /// <summary>`length` bytes that are all different for a while and differ from one `seed` to another.</summary>
        static byte[] Some(int length, int seed)
        {
            var bytes = new byte[length];
            for (int i = 0; i < length; i++)
                bytes[i] = (byte)(i * 73 + seed * 151 + (i >> 3) * 29 + 0x80);
            return bytes;
        }

        [Test, Category("Golden")]
        public void ThePublishedVectors()
        {
            // RFC 7914, 11 (the first 32 of its 64 bytes: the first block), and RFC 6070's inputs with SHA-256
            var vectors = new (string Password, string Salt, long Rounds, string Bytes)[]
            {
                ("passwd", "salt", 1, "55ac046e56e3089fec1691c22544b605f94185216dde0465e68b9d57c20dacbc"),
                ("Password", "NaCl", 80000, "4ddcd8f60b98be21830cee5ef22701f9641a4418d04c0414aeff08876b34ab56"),
                ("password", "salt", 1, "120fb6cffcf8b32c43e7225256c4f837a86548c92ccc35480805987cb70be17b"),
                ("password", "salt", 2, "ae4d0c95af6b46d32d0adff928f06dd02a303f8ef3c251dfd6e2d85a95474c43"),
                ("password", "salt", 4096, "c5e478d59288c841aa530db6845c4c8d962893a001ce4e11a4963873aa98134a"),
                ("passwordPASSWORDpassword", "saltSALTsaltSALTsaltSALTsaltSALTsalt", 4096,
                    "348c89dbcbd32b2f32d814b8116e84cf2b17347ebc1800181c4e2a1fb8dd53e1"),
                ("pass\0word", "sa\0lt", 4096, "89b69d0516f829893c696226650a86878c029ac13ee276509d5ae58b6466a724"),
            };
            foreach (var v in vectors)
                Assert.That(CryptoGoldens.HexOf(Pbkdf2.HmacSha256(Utf8(v.Password), Utf8(v.Salt), v.Rounds)), Is.EqualTo(v.Bytes),
                    v.Password.Replace('\0', '0') + ", " + v.Salt.Replace('\0', '0') + ", " + I(v.Rounds));
        }

        [Test, Category("Golden")]
        public void EveryLengthOfKeyAndSaltIsHmacAfterHmac()
        {
            // keys around SHA-256's 32-byte digest and 64-byte block (a longer key is hashed first), salts around the
            // places where the first HMAC's last block spills over (the block number's 4 bytes come after the salt)
            int[] keys = { 1, 2, 3, 4, 5, 31, 32, 33, 55, 56, 63, 64, 65, 127, 128, 129, 200 };
            int[] salts = { 0, 1, 21, 47, 48, 51, 52, 53, 59, 60, 61, 64, 115, 116, 150 };
            var failures = new List<string>();
            int count = 0;
            foreach (int k in keys)
            {
                foreach (int s in salts)
                {
                    byte[] password = Some(k, k + s), salt = Some(s, k * 3 + s + 1);
                    foreach (long rounds in new long[] { 1, 2, 3, 7 })
                    {
                        count++;
                        if (CryptoGoldens.HexOf(Pbkdf2.HmacSha256(password, salt, rounds)) != CryptoGoldens.HexOf(HmacAfterHmac(password, salt, rounds)))
                            failures.Add("a key of " + I(k) + " bytes, a salt of " + I(s) + ", " + I(rounds) + " rounds");
                    }
                    Assert.That(password, Is.EqualTo(Some(k, k + s)), "the password's array is the caller's: as it was");
                    Assert.That(salt, Is.EqualTo(Some(s, k * 3 + s + 1)), "and the salt's");
                }
            }
            CryptoGoldens.AssertNone(failures, count);
        }

        [Test, Category("Golden")]
        public void TheOddInputsAreAsBefore()
        {
            byte[] password = Some(32, 5), salt = Some(21, 6);
            string one = CryptoGoldens.HexOf(HmacAfterHmac(password, salt, 1));
            foreach (long rounds in new long[] { 0, -1, long.MinValue })
                Assert.That(CryptoGoldens.HexOf(Pbkdf2.HmacSha256(password, salt, rounds)), Is.EqualTo(one), I(rounds) + " rounds are 1");
            string zeros = new string('0', 64);
            foreach (long rounds in new long[] { 1, 2, 1000 })
            {
                Assert.That(CryptoGoldens.HexOf(Pbkdf2.HmacSha256(new byte[0], salt, rounds)), Is.EqualTo(zeros), "an empty key: HMAC refuses it, as Godot's");
                Assert.That(CryptoGoldens.HexOf(Pbkdf2.HmacSha256(null, salt, rounds)), Is.EqualTo(zeros));
            }
            Assert.That(Pbkdf2.HmacSha256(password, null, 3), Is.EqualTo(Pbkdf2.HmacSha256(password, new byte[0], 3)), "no salt: an empty one");
        }

        /// <summary>The bytes `body` allocates on this thread, the second time it runs (0 where the runtime counts no
        /// thread's bytes: Unity's Mono).</summary>
        static long Allocated(Action body)
        {
            body();
            long before = GC.GetAllocatedBytesForCurrentThread();
            body();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        [Test]
        public void ARoundLeavesNoGarbage()
        {
            // (a new HMAC object each round left 45 MiB for the restore's 100,000: the collector stops the game for it)
            byte[] password = Some(32, 1), salt = Some(21, 2);
            Action one = () => Pbkdf2.HmacSha256(password, salt, 1), all = () => Pbkdf2.HmacSha256(password, salt, 100000);
            if (Allocated(() => GC.KeepAlive(new byte[4096])) >= 4096)
            {
                Assert.That(Allocated(all), Is.EqualTo(Allocated(one)), "bytes: 100,000 rounds make what 1 makes");
                return;
            }
            // (Unity's Mono: the collections then; the old way's 100,000 rounds brought 48 of them)
            int before = GC.CollectionCount(0);
            all();
            Assert.That(GC.CollectionCount(0) - before, Is.LessThan(5), "100,000 rounds bring no collection of their own");
        }
    }
}
