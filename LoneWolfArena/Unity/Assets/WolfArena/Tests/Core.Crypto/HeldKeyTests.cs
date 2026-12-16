// CryptoKey.Held (Scripts/Core.Crypto/HeldKey.cs): a key whose private part a keeper holds (the phone's key store)
// signs and decrypts as Godot's key file does, against Goldens/Crypto (make_crypto.gd): every signature Godot's bytes,
// every ciphertext Godot made decrypts, every refusal Godot's empty answer. The keeper here does what Android Keystore
// does with such a key (NONEwithRSA: EMSA-PKCS1-v1_5 padding of the bytes it is given, nothing of its own added; and
// RSA/ECB/PKCS1Padding), with the golden key's private numbers and System.Numerics, never through GCrypto.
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
    public class HeldKeyTests
    {
        /// <summary>The DER that starts every SHA-256 DigestInfo (then the 32 bytes of the digest).</summary>
        const string Sha256InfoHead = "3031300d060960864801650304020105000420";

        /// <summary>A key store's key: EMSA-PKCS1-v1_5 over what it is given (at most k - 11 bytes), the private exponent;
        /// the private exponent, then PKCS#1 v1.5 type 2's padding check. Signed and Decrypted list what it was asked;
        /// Answer, when set, replaces its signature.</summary>
        sealed class StoreKeeper : IHeldRsaKey
        {
            readonly BigInteger n, d;
            readonly int k;
            public readonly List<byte[]> Signed = new List<byte[]>();
            public readonly List<byte[]> Decrypted = new List<byte[]>();
            public Func<byte[], byte[]> Answer;

            public StoreKeeper(RsaKeyData key)
            {
                n = Rsa.Unsigned(key.N);
                d = Rsa.Unsigned(key.D);
                k = key.N.Length;
            }

            public byte[] SignDigestInfo(byte[] digestInfo)
            {
                Signed.Add(digestInfo);
                if (digestInfo == null || digestInfo.Length > k - 11)
                    return null;
                var block = new byte[k];
                block[1] = 0x01;
                for (int i = 2; i < k - digestInfo.Length - 1; i++)
                    block[i] = 0xFF;
                Buffer.BlockCopy(digestInfo, 0, block, k - digestInfo.Length, digestInfo.Length);
                byte[] signature = Rsa.BigEndian(BigInteger.ModPow(Rsa.Unsigned(block), d, n), k);
                return Answer != null ? Answer(signature) : signature;
            }

            public byte[] DecryptPkcs1(byte[] cipher)
            {
                Decrypted.Add(cipher);
                byte[] block = Rsa.BigEndian(BigInteger.ModPow(Rsa.Unsigned(cipher), d, n), k);
                if (block[0] != 0 || block[1] != 2)
                    return null;
                int zero = 2;
                while (zero < k && block[zero] != 0)
                    zero++;
                if (zero == k || zero < 10)
                    return null;              // no 0 after the padding, or fewer than 8 padding bytes
                var message = new byte[k - zero - 1];
                Buffer.BlockCopy(block, zero + 1, message, 0, message.Length);
                return message;
            }
        }

        /// <summary>A keeper that fails in the middle of an operation (a key store that throws).</summary>
        sealed class ThrowingKeeper : IHeldRsaKey
        {
            public byte[] SignDigestInfo(byte[] digestInfo) => throw new InvalidOperationException("the key store failed");

            public byte[] DecryptPkcs1(byte[] cipher) => throw new InvalidOperationException("the key store failed");
        }

        static string Key(int n, string part) => CryptoGoldens.KeyText("key" + CryptoGoldens.Number(n) + "_" + part);

        static int Int(GoldenCase c, string field) => int.Parse(c.Get(field), CultureInfo.InvariantCulture);

        /// <summary>Golden key n's numbers (only the keeper is given them).</summary>
        static RsaKeyData Numbers(int n)
        {
            RsaKeyData key = KeyCodec.ParsePrivate(KeyCodec.TextBuffer(Key(n, "private")), out _);
            Assert.That(key, Is.Not.Null, "key " + CryptoGoldens.Number(n));
            return key;
        }

        /// <summary>Golden key n kept by `keeper`, made from the public key's DER as a key store gives it.</summary>
        static CryptoKey HeldKey(int n, IHeldRsaKey keeper)
        {
            CryptoKey key = CryptoKey.Held(KeyCodec.PublicDer(Numbers(n)), keeper);
            Assert.That(key, Is.Not.Null, "key " + CryptoGoldens.Number(n) + " held");
            return key;
        }

        static CryptoKey PublicKey(int n)
        {
            var key = new CryptoKey();
            Assert.That(key.LoadFromString(Key(n, "public"), true), Is.EqualTo(CryptoKey.OK));
            return key;
        }

        static CryptoKey PrivateKey(int n)
        {
            var key = new CryptoKey();
            Assert.That(key.LoadFromString(Key(n, "private")), Is.EqualTo(CryptoKey.OK));
            return key;
        }

        static byte[] Sha256(byte[] data)
        {
            using (SHA256 sha = SHA256.Create())
                return sha.ComputeHash(data);
        }

        static string Hex(byte[] bytes) => bytes == null ? "(null)" : CryptoGoldens.HexOf(bytes);

        [Test]
        public void AHeldKeySignsEveryTextAsGodotsKeyFileDoes()
        {
            // cloud.gd _sign: the relay login's text, a server request's, a card's, unicode, long, empty; the key store
            // is given exactly the SHA-256 DigestInfo of the text's digest, once
            var failures = new List<string>();
            List<GoldenCase> all = CryptoGoldens.Cases("sign");
            foreach (GoldenCase c in all)
            {
                int n = Int(c, "key");
                var keeper = new StoreKeeper(Numbers(n));
                byte[] digest = Sha256(Encoding.UTF8.GetBytes(CryptoGoldens.TextOf(c, "text_hex")));
                string got = Convert.ToBase64String(GCrypto.Sign(HashType.Sha256, digest, HeldKey(n, keeper)));
                if (got != c.Get("sig_b64"))
                    failures.Add(c + " key " + c.Get("key") + ": " + got.Substring(0, Math.Min(24, got.Length)) + "..., Godot "
                        + c.Get("sig_b64").Substring(0, 24) + "...");
                if (keeper.Signed.Count != 1 || Hex(keeper.Signed[0]) != Sha256InfoHead + Hex(digest))
                    failures.Add(c + ": the key store was given " + CryptoGoldens.Number(keeper.Signed.Count) + " DigestInfos, not this one");
            }
            CryptoGoldens.AssertNone(failures, all.Count);
        }

        [Test]
        public void AHeldKeyAnswersEveryHashAndEveryBadInputAsGodot()
        {
            // MD5, SHA-1 and SHA-256 digests sign as Godot's; a public-only key, a digest of the wrong size, an unknown
            // hash give nothing, and the key store is never asked then
            var failures = new List<string>();
            List<GoldenCase> all = CryptoGoldens.Cases("sign_digest");
            foreach (GoldenCase c in all)
            {
                int n = Int(c, "key");
                var keeper = new StoreKeeper(Numbers(n));
                CryptoKey key = c.Get("key_kind") == "public" ? PublicKey(n) : HeldKey(n, keeper);
                byte[] sig = GCrypto.Sign((HashType)Int(c, "hash"), CryptoGoldens.Hex(c.Get("digest_hex")), key);
                if (Hex(sig) != c.Get("sig_hex"))
                    failures.Add(c + ": " + Hex(sig) + ", Godot " + c.Get("sig_hex"));
                if (c.Get("sig_hex") == "" && keeper.Signed.Count != 0)
                    failures.Add(c + ": the key store was asked");
            }
            CryptoGoldens.AssertNone(failures, all.Count);
        }

        [Test]
        public void AHeldKeyDecryptsGodotsCiphertextsAndRefusesWhatGodotRefuses()
        {
            // (cloud.gd seals a room's or a group's secret with this phone's public key; the key store opens it)
            var failures = new List<string>();
            int count = 0;
            foreach (GoldenCase c in CryptoGoldens.Cases("encrypt"))
            {
                if (c.Get("cipher_hex") == "")
                    continue;              // (more than 245 bytes: Godot made no ciphertext)
                count++;
                int n = Int(c, "key");
                byte[] got = GCrypto.Decrypt(HeldKey(n, new StoreKeeper(Numbers(n))), CryptoGoldens.Hex(c.Get("cipher_hex")));
                if (Hex(got) != c.Get("plain_hex"))
                    failures.Add(c + ": decrypted to " + Hex(got) + ", Godot's plaintext " + c.Get("plain_hex"));
            }
            Assert.That(count, Is.GreaterThanOrEqualTo(10));
            // a public key, a bit flipped, a byte more or less, zeros, another key's ciphertext, nothing: empty (a
            // ciphertext of another size never reaches the key store)
            foreach (GoldenCase c in CryptoGoldens.Cases("decrypt"))
            {
                count++;
                int n = Int(c, "key");
                var keeper = new StoreKeeper(Numbers(n));
                CryptoKey key = c.Get("key_kind") == "public" ? PublicKey(n) : HeldKey(n, keeper);
                byte[] cipher = CryptoGoldens.Hex(c.Get("cipher_hex"));
                byte[] got = GCrypto.Decrypt(key, cipher);
                if (Hex(got) != c.Get("plain_hex"))
                    failures.Add(c + ": " + Hex(got) + ", Godot " + c.Get("plain_hex"));
                if (cipher.Length != 256 && keeper.Decrypted.Count != 0)
                    failures.Add(c + ": the key store was asked");
            }
            CryptoGoldens.AssertNone(failures, count);
        }

        [Test]
        public void AHeldKeyIsGodotsPublicKeyAndHasNoPrivateText()
        {
            foreach (int n in CryptoGoldens.KeyNumbers)
            {
                string say = "key " + CryptoGoldens.Number(n);
                var keeper = new StoreKeeper(Numbers(n));
                foreach (CryptoKey held in new[] { HeldKey(n, keeper), CryptoKey.Held(Key(n, "public"), keeper) })
                {
                    Assert.That(held.SaveToString(true), Is.EqualTo(Key(n, "public")), say + ": Godot's public text (the player id's)");
                    Assert.That(held.SaveToString(false), Is.EqualTo(""), say + ": no private text");
                    Assert.That(held.IsPublicOnly(), Is.False, say);
                    Assert.That(held.IsHeld(), Is.True, say);
                    Assert.That(held.Keeper, Is.SameAs(keeper), say);
                    // its public part as any key's: it verifies the key file's signatures, and what is encrypted with it
                    // the key file decrypts
                    byte[] digest = Sha256(Encoding.UTF8.GetBytes("WA1"));
                    Assert.That(GCrypto.Verify(HashType.Sha256, digest, GCrypto.Sign(HashType.Sha256, digest, PrivateKey(n)), held), Is.True, say);
                    byte[] plain = Encoding.UTF8.GetBytes("a room's secret");
                    Assert.That(GCrypto.Decrypt(PrivateKey(n), GCrypto.Encrypt(held, plain)), Is.EqualTo(plain), say);
                    Assert.That(GCrypto.Decrypt(held, GCrypto.Encrypt(PublicKey(n), plain)), Is.EqualTo(plain), say);
                    // like Godot's CryptoKey, one that holds a key takes no other
                    Assert.That(held.LoadFromString(Key(n, "public"), true), Is.EqualTo(CryptoKey.FAILED), say);
                    Assert.That(held.IsHeld() && held.SaveToString(true) == Key(n, "public"), Is.True, say + ": still the held key");
                }
            }
            Assert.That(PrivateKey(1).IsHeld(), Is.False, "a key file's key is no held key");
            Assert.That(PrivateKey(1).Keeper, Is.Null);
            var some = new StoreKeeper(Numbers(1));
            Assert.That(CryptoKey.Held(KeyCodec.PublicDer(Numbers(1)), null), Is.Null, "no keeper");
            Assert.That(CryptoKey.Held((byte[])null, some), Is.Null, "no public key");
            Assert.That(CryptoKey.Held(new byte[0], some), Is.Null);
            Assert.That(CryptoKey.Held(Encoding.ASCII.GetBytes("not a key"), some), Is.Null, "a public key that does not load");
            Assert.That(CryptoKey.Held("", some), Is.Null);
        }

        [Test]
        public void AKeeperThatFailsOrAnswersWronglyGivesNothing()
        {
            byte[] digest = Sha256(Encoding.UTF8.GetBytes("a server request"));
            var keeper = new StoreKeeper(Numbers(1));
            CryptoKey held = HeldKey(1, keeper);
            Assert.That(GCrypto.Sign(HashType.Sha256, digest, held), Has.Length.EqualTo(256), "it signs");

            keeper.Answer = _ => null;
            Assert.That(GCrypto.Sign(HashType.Sha256, digest, held), Is.Empty, "no signature");
            keeper.Answer = s => { var cut = new byte[255]; Buffer.BlockCopy(s, 1, cut, 0, 255); return cut; };
            Assert.That(GCrypto.Sign(HashType.Sha256, digest, held), Is.Empty, "a signature a byte short");
            keeper.Answer = s => { s[100] ^= 1; return s; };
            Assert.That(GCrypto.Sign(HashType.Sha256, digest, held), Is.Empty, "a signature that does not verify");
            keeper.Answer = null;

            // a store whose key under the alias is another key: its signature does not verify with the account's
            CryptoKey another = HeldKey(1, new StoreKeeper(Numbers(2)));
            Assert.That(GCrypto.Sign(HashType.Sha256, digest, another), Is.Empty, "another key's signature");
            Assert.That(GCrypto.Decrypt(another, GCrypto.Encrypt(PublicKey(1), new byte[] { 1, 2, 3 })), Is.Empty,
                "another key's decryption");

            CryptoKey throwing = HeldKey(1, new ThrowingKeeper());
            Assert.That(GCrypto.Sign(HashType.Sha256, digest, throwing), Is.Empty, "a keeper that throws");
            Assert.That(GCrypto.Decrypt(throwing, GCrypto.Encrypt(PublicKey(1), new byte[] { 1, 2, 3 })), Is.Empty);

            // the n itself (not below n): refused before the keeper is asked, as mbedtls refuses it
            int before = keeper.Decrypted.Count;
            Assert.That(GCrypto.Decrypt(held, Numbers(1).N), Is.Empty);
            Assert.That(keeper.Decrypted.Count, Is.EqualTo(before), "the key store is not asked");
        }
    }
}
