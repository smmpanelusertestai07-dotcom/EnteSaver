// GCrypto.KeyMaker (Scripts/Core.Crypto/KeyMaker.cs, not Godot's): a system that makes the game's RSA keys (an Android
// phone's: Scripts/Net/AndroidRsa.cs), asked by GenerateRsa before the game's own code. Held to Goldens/Crypto
// (make_crypto.gd): a golden key given as the phone's system gives one (an unencrypted PKCS#8 DER) is Godot's key to the
// byte: its private and public texts, its player id, its signatures, what it decrypts. A wrong answer, none, or a maker
// that throws leaves the key to the game's own code; a size GenerateRsa refuses is never asked for; and the maker's
// array, a private key, is overwritten in every case.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;

namespace WolfArena.Core.Crypto.Tests
{
    [Category("Golden")]
    public class KeyMakerTests
    {
        const string BySystem = "^in [0-9]+\\.[0-9][0-9] s by the phone's system$";
        const string ByTheGame = "^in [0-9]+\\.[0-9][0-9] s by the game's own code \\(the phone's system made none that works\\)$";

        /// <summary>A maker that gives `Answer` (a copy, kept in Given) and lists the sizes it was asked for.</summary>
        sealed class Maker : IRsaKeyMaker
        {
            public byte[] Answer, Given;
            public Exception Throws;
            public readonly List<int> Asked = new List<int>();

            public byte[] MakePkcs8(int bits)
            {
                Asked.Add(bits);
                if (Throws != null)
                    throw Throws;
                return Given = (byte[])Answer?.Clone();
            }
        }

        IRsaKeyMaker was;
        Maker maker;

        [SetUp]
        public void SetUp()
        {
            was = GCrypto.KeyMaker;          // (null but on a phone: the golden runner's)
            GCrypto.KeyMaker = maker = new Maker();
        }

        [TearDown]
        public void TearDown() => GCrypto.KeyMaker = was;

        static string Key(int n, string part) => CryptoGoldens.KeyText("key" + CryptoGoldens.Number(n) + "_" + part);

        static RsaKeyData Numbers(int n) => KeyCodec.ParsePrivate(KeyCodec.TextBuffer(Key(n, "private")), out _);

        /// <summary>PrivateKeyInfo ::= SEQUENCE { 0, { rsaEncryption, NULL }, OCTET STRING { RSAPrivateKey } }: what Java's
        /// Key.getEncoded gives for an RSA private key.</summary>
        static byte[] Pkcs8(RsaKeyData key)
        {
            byte[] algorithm = CryptoGoldens.Hex("300d06092a864886f70d0101010500");
            return Der.Tlv(Der.Sequence, Der.Concat(Der.IntegerOf(new byte[0]), algorithm, Der.Tlv(Der.OctetString, KeyCodec.PrivateDer(key))));
        }

        static byte[] Sha256(byte[] data)
        {
            using (SHA256 sha = SHA256.Create())
                return sha.ComputeHash(data);
        }

        static bool Wiped(byte[] array) => array == null || Array.TrueForAll(array, b => b == 0);

        [Test]
        public void AKeyTheSystemMakesIsGodotsKeyToTheByte()
        {
            foreach (int n in CryptoGoldens.KeyNumbers)
            {
                string say = "key " + CryptoGoldens.Number(n);
                maker.Asked.Clear();
                maker.Answer = Pkcs8(Numbers(n));
                CryptoKey key = GCrypto.GenerateRsa(2048);
                Assert.That(maker.Asked, Is.EqualTo(new[] { 2048 }), say + ": asked once, for the size wanted");
                Assert.That(key, Is.Not.Null, say);
                Assert.That(key.MadeHow, Does.Match(BySystem), say);
                Assert.That(Wiped(maker.Given), Is.True, say + ": the array that brought the private key is overwritten");
                Assert.That(key.IsPublicOnly() || key.IsHeld(), Is.False, say);
                Assert.That(key.SaveToString(), Is.EqualTo(Key(n, "private")), say + ": the key file's text, as CryptoKey.save writes it");
                Assert.That(key.SaveToString(true), Is.EqualTo(Key(n, "public")), say);
                Assert.That(CryptoKeyTests.IdOf(key.SaveToString(true)), Is.EqualTo(CryptoKeyTests.IdOf(Key(n, "public"))), say + ": the player id");
                var failures = new List<string>();
                int count = 0;
                foreach (GoldenCase c in CryptoGoldens.Cases("sign"))
                {
                    if (c.Get("key") != CryptoGoldens.Number(n))
                        continue;
                    count++;
                    byte[] digest = Sha256(Encoding.UTF8.GetBytes(CryptoGoldens.TextOf(c, "text_hex")));
                    if (Convert.ToBase64String(GCrypto.Sign(HashType.Sha256, digest, key)) != c.Get("sig_b64"))
                        failures.Add(say + ", " + c + ": another signature than Godot's");
                }
                foreach (GoldenCase c in CryptoGoldens.Cases("encrypt"))
                {
                    if (c.Get("key") != CryptoGoldens.Number(n) || c.Get("cipher_hex") == "")
                        continue;
                    count++;
                    if (CryptoGoldens.HexOf(GCrypto.Decrypt(key, CryptoGoldens.Hex(c.Get("cipher_hex")))) != c.Get("plain_hex"))
                        failures.Add(say + ", " + c + ": Godot's ciphertext did not open");
                }
                CryptoGoldens.AssertNone(failures, count);
                Assert.That(count, Is.GreaterThan(0), say);
            }
        }

        [Test]
        public void AWrongAnswerLeavesTheKeyToTheGamesOwnCode()
        {
            // a sound 1024-bit key (quick to make), then what is wrong with it, one thing at a time
            GCrypto.KeyMaker = null;
            RsaKeyData good = GCrypto.GenerateRsa(1024).Key;
            GCrypto.KeyMaker = maker;
            maker.Answer = Pkcs8(good);
            Assert.That(GCrypto.GenerateRsa(1024).MadeHow, Does.Match(BySystem), "the sound key is taken");

            byte[] sound = Pkcs8(good);
            RsaKeyData With(Action<RsaKeyData> change)
            {
                var k = new RsaKeyData { N = good.N, E = good.E, D = good.D, P = good.P, Q = good.Q, DP = good.DP, DQ = good.DQ, QP = good.QP };
                change(k);
                return k;
            }
            var wrong = new List<KeyValuePair<string, byte[]>>
            {
                new KeyValuePair<string, byte[]>("no answer", null),
                new KeyValuePair<string, byte[]>("an empty one", new byte[0]),
                new KeyValuePair<string, byte[]>("no DER", Encoding.ASCII.GetBytes("not a key")),
                new KeyValuePair<string, byte[]>("a DER cut short", Cut(sound, sound.Length - 1)),
                new KeyValuePair<string, byte[]>("a byte after the DER", Cut(sound, sound.Length + 1)),
                new KeyValuePair<string, byte[]>("the public key", KeyCodec.PublicDer(good)),
                new KeyValuePair<string, byte[]>("a key of another size", Pkcs8(Numbers(1))),
                new KeyValuePair<string, byte[]>("another public exponent", Pkcs8(With(k => k.E = new byte[] { 3 }))),
                new KeyValuePair<string, byte[]>("another key's modulus", Pkcs8(With(k => k.N = Plus(good.N, 2)))),
                new KeyValuePair<string, byte[]>("a wrong dp", Pkcs8(With(k => k.DP = Plus(good.DP, 2)))),
                new KeyValuePair<string, byte[]>("a wrong dq", Pkcs8(With(k => k.DQ = Plus(good.DQ, 2)))),
                new KeyValuePair<string, byte[]>("a wrong qinv", Pkcs8(With(k => k.QP = Plus(good.QP, 1)))),
                new KeyValuePair<string, byte[]>("a d that is not theirs", Pkcs8(With(k => k.D = Plus(good.D, 2)))),
                new KeyValuePair<string, byte[]>("a p that is not prime", Pkcs8(NotPrime(good))),
            };
            var seen = new HashSet<string>(StringComparer.Ordinal) { CryptoGoldens.HexOf(good.N) };
            foreach (KeyValuePair<string, byte[]> w in wrong)
            {
                maker.Asked.Clear();
                maker.Answer = w.Value;
                CryptoKey key = GCrypto.GenerateRsa(1024);
                Assert.That(maker.Asked, Is.EqualTo(new[] { 1024 }), w.Key);
                Assert.That(key, Is.Not.Null, w.Key + ": a key all the same");
                Assert.That(key.MadeHow, Does.Match(ByTheGame), w.Key);
                Assert.That(seen.Add(CryptoGoldens.HexOf(key.Key.N)), Is.True, w.Key + ": a new key of the game's own");
                Assert.That(Wiped(maker.Given), Is.True, w.Key + ": the answer is overwritten too");
            }
        }

        [Test]
        public void AMakerThatThrowsLeavesTheKeyToTheGamesOwnCode()
        {
            maker.Throws = new InvalidOperationException("Java threw");
            CryptoKey key = GCrypto.GenerateRsa(1024);
            Assert.That(key, Is.Not.Null);
            Assert.That(key.MadeHow, Does.Match(ByTheGame), "and its words go nowhere");
            byte[] digest = Sha256(Encoding.UTF8.GetBytes("WA1"));
            Assert.That(GCrypto.Verify(HashType.Sha256, digest, GCrypto.Sign(HashType.Sha256, digest, key), key), Is.True, "a working key");
        }

        [Test]
        public void ASizeGodotRefusesIsNeverAskedFor()
        {
            maker.Answer = Pkcs8(Numbers(1));
            foreach (int bits in new[] { -2048, 0, 512, 1022, 2047, 8194 })
                Assert.That(GCrypto.GenerateRsa(bits), Is.Null, bits.ToString(CultureInfo.InvariantCulture));
            Assert.That(maker.Asked, Is.Empty);
        }

        /// <summary>`length` of the array's bytes (0 bytes after it when it is shorter).</summary>
        static byte[] Cut(byte[] from, int length)
        {
            var to = new byte[length];
            Buffer.BlockCopy(from, 0, to, 0, Math.Min(length, from.Length));
            return to;
        }

        static byte[] Plus(byte[] number, int n) => Bytes(Rsa.Unsigned(number) + n);

        static byte[] Bytes(BigInteger n) => Rsa.Trimmed(Rsa.BigEndian(n, 256));

        /// <summary>`good` with a p that is not prime and every other number worked out for it, so that only a signature
        /// shows it (the CRT numbers fit, the texts load): p of the same size, e and p - 1 without a common factor, n of
        /// the same size.</summary>
        static RsaKeyData NotPrime(RsaKeyData good)
        {
            BigInteger q = Rsa.Unsigned(good.Q), e = Rsa.Unsigned(good.E), p = Rsa.Unsigned(good.P);
            while (true)
            {
                p -= 2;
                BigInteger p1 = p - 1, q1 = q - 1;
                bool prime = BigInteger.ModPow(3, p1, p).IsOne;
                if (prime || !BigInteger.GreatestCommonDivisor(e, p1).IsOne || !BigInteger.GreatestCommonDivisor(p, q).IsOne)
                    continue;
                BigInteger lcm = p1 / BigInteger.GreatestCommonDivisor(p1, q1) * q1, d = Inverse(e, lcm);
                var k = new RsaKeyData
                {
                    N = Bytes(p * q), E = good.E, D = Bytes(d), P = Bytes(p), Q = good.Q, DP = Bytes(d % p1), DQ = Bytes(d % q1), QP = Bytes(Inverse(q, p)),
                };
                Assert.That(k.N.Length == good.N.Length && Rsa.CrtWorks(k) && KeyCodec.ParsePrivate(Pkcs8(k), out _) != null, Is.True,
                    "a key only its signature shows to be wrong");
                return k;
            }
        }

        /// <summary>a^-1 mod m (extended Euclid).</summary>
        static BigInteger Inverse(BigInteger a, BigInteger m)
        {
            BigInteger r0 = m, r1 = a % m, t0 = 0, t1 = 1;
            while (!r1.IsZero)
            {
                BigInteger quotient = r0 / r1;
                (r0, r1) = (r1, r0 - quotient * r1);
                (t0, t1) = (t1, t0 - quotient * t1);
            }
            return t0.Sign < 0 ? t0 + m : t0;
        }
    }
}
