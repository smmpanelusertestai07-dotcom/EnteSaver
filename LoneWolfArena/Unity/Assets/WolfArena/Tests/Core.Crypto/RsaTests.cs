// Godot's RSA calls in C# (STEP 1c): Crypto.sign / verify / encrypt / decrypt / generate_rsa as GCrypto over the
// system's RSA, against what Godot 4.7.2 gave at the pin (Goldens/Crypto, made by make_crypto.gd). PKCS#1 v1.5
// signatures are deterministic, so every C# signature must be Godot's bytes; Godot's ciphertexts (random padding)
// must decrypt; and every refusal (a wrong digest size, a public key, a broken private key, a bad ciphertext)
// must be Godot's empty answer.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace WolfArena.Core.Crypto.Tests
{
    [Category("Golden")]
    public class RsaTests
    {
        static string Key(int n, string part) => CryptoGoldens.KeyText("key" + CryptoGoldens.Number(n) + "_" + part);

        static int Int(GoldenCase c, string field) => int.Parse(c.Get(field), CultureInfo.InvariantCulture);

        static readonly Dictionary<string, CryptoKey> Loaded = new Dictionary<string, CryptoKey>(StringComparer.Ordinal);

        /// <summary>Golden key n as the case's key_kind says: "private" (its private text) or "public" (its
        /// public text, public only: how other players' keys are loaded).</summary>
        static CryptoKey KeyOf(GoldenCase c) => Load(Int(c, "key"), c.Get("key_kind") ?? "private");

        static CryptoKey Load(int n, string kind)
        {
            string name = CryptoGoldens.Number(n) + kind;
            if (!Loaded.TryGetValue(name, out CryptoKey key))
            {
                key = new CryptoKey();
                bool pub = kind == "public";
                Assert.That(key.LoadFromString(Key(n, pub ? "public" : "private"), pub), Is.EqualTo(CryptoKey.OK), name);
                Loaded[name] = key;
            }
            return key;
        }

        static byte[] Sha256(byte[] data)
        {
            using (SHA256 sha = SHA256.Create())
                return sha.ComputeHash(data);
        }

        /// <summary>cloud.gd _sign / _sign_with: base64 of crypto.sign(HASH_SHA256, text.sha256_buffer(), key).</summary>
        static string SignText(CryptoKey key, string text) =>
            Convert.ToBase64String(GCrypto.Sign(HashType.Sha256, Sha256(Encoding.UTF8.GetBytes(text)), key));

        static string Hex(byte[] bytes) => bytes == null ? "(null)" : CryptoGoldens.HexOf(bytes);

        [Test]
        public void SignaturesAreGodotsBytes()
        {
            // every key, every text: the relay login's, a server request's, a card's, unicode, long, empty
            var failures = new List<string>();
            List<GoldenCase> all = CryptoGoldens.Cases("sign");
            Assert.That(all.Count, Is.GreaterThanOrEqualTo(21));
            foreach (GoldenCase c in all)
            {
                string got = SignText(KeyOf(c), CryptoGoldens.TextOf(c, "text_hex"));
                if (got != c.Get("sig_b64"))
                    failures.Add(c + " key " + c.Get("key") + ": " + got.Substring(0, Math.Min(24, got.Length)) + "..., Godot "
                        + c.Get("sig_b64").Substring(0, 24) + "...");
            }
            CryptoGoldens.AssertNone(failures, all.Count);
        }

        [Test]
        public void SignAnswersEveryHashAndEveryBadInputAsGodot()
        {
            // MD5, SHA-1 and SHA-256 digests; a public-only key, a digest of the wrong size, an unknown hash: empty
            var failures = new List<string>();
            List<GoldenCase> all = CryptoGoldens.Cases("sign_digest");
            foreach (GoldenCase c in all)
            {
                byte[] sig = GCrypto.Sign((HashType)Int(c, "hash"), CryptoGoldens.Hex(c.Get("digest_hex")), KeyOf(c));
                if (Hex(sig) != c.Get("sig_hex"))
                    failures.Add(c + ": " + Hex(sig) + ", Godot " + c.Get("sig_hex"));
            }
            CryptoGoldens.AssertNone(failures, all.Count);
        }

        [Test]
        public void APrivateKeyWithAWrongNumberSignsAsGodotsDoes()
        {
            // mbedtls signs with p, q, dp, dq and qinv (CRT) and checks the signature before it gives it: a changed
            // d signs as before, a changed p or qinv gives nothing (the key still loads and saves as it was read)
            var failures = new List<string>();
            int count = 0;
            foreach (GoldenCase c in CryptoGoldens.Cases("private_text"))
            {
                if (!c.Has("sig_b64"))
                    continue;
                count++;
                var key = new CryptoKey();
                string text = CryptoGoldens.TextOf(c, "text_hex");
                Assert.That(key.LoadFromString(text), Is.EqualTo(CryptoKey.OK), c.ToString());
                string got = SignText(key, "anything");
                if (got != c.Get("sig_b64"))
                    failures.Add(c + ": \"" + got + "\", Godot \"" + c.Get("sig_b64") + "\"");
            }
            Assert.That(count, Is.GreaterThanOrEqualTo(12));
            CryptoGoldens.AssertNone(failures, count);
        }

        [Test]
        public void VerifyAnswersAsGodot()
        {
            // good with the public or the private key; another key, a bit flipped, a byte more or less, another
            // digest or hash, an unknown hash: false
            var failures = new List<string>();
            List<GoldenCase> all = CryptoGoldens.Cases("verify");
            foreach (GoldenCase c in all)
            {
                bool ok = GCrypto.Verify((HashType)Int(c, "hash"), CryptoGoldens.Hex(c.Get("digest_hex")),
                    CryptoGoldens.Hex(c.Get("sig_hex")), KeyOf(c));
                if ((ok ? "true" : "false") != c.Get("ok"))
                    failures.Add(c + ": " + (ok ? "true" : "false") + ", Godot " + c.Get("ok"));
            }
            CryptoGoldens.AssertNone(failures, all.Count);
        }

        [Test]
        public void GodotsCiphertextsDecrypt()
        {
            // (cloud.gd seals a room's or a group's secret for a player with its public key; that player decrypts)
            var failures = new List<string>();
            List<GoldenCase> all = CryptoGoldens.Cases("encrypt");
            Assert.That(all.Count, Is.EqualTo(18));
            foreach (GoldenCase c in all)
            {
                byte[] plain = CryptoGoldens.Hex(c.Get("plain_hex"));
                string cipher = c.Get("cipher_hex");
                if (cipher == "")
                {
                    // more than 245 bytes for a 2048-bit key: Godot made nothing, nor may the C#
                    byte[] none = GCrypto.Encrypt(Load(Int(c, "key"), "public"), plain);
                    if (none.Length != 0)
                        failures.Add(c + ": encrypted " + CryptoGoldens.Number(plain.Length) + " bytes, Godot gave nothing");
                    continue;
                }
                byte[] got = GCrypto.Decrypt(Load(Int(c, "key"), "private"), CryptoGoldens.Hex(cipher));
                if (Hex(got) != c.Get("plain_hex"))
                    failures.Add(c + ": decrypted to " + Hex(got) + ", Godot's plaintext " + c.Get("plain_hex"));
            }
            CryptoGoldens.AssertNone(failures, all.Count);
        }

        [Test]
        public void DecryptRefusesWhatGodotRefuses()
        {
            // a public key, a bit flipped, a byte more or less, zeros, another key's ciphertext, nothing: empty
            var failures = new List<string>();
            List<GoldenCase> all = CryptoGoldens.Cases("decrypt");
            foreach (GoldenCase c in all)
            {
                byte[] got = GCrypto.Decrypt(KeyOf(c), CryptoGoldens.Hex(c.Get("cipher_hex")));
                if (Hex(got) != c.Get("plain_hex"))
                    failures.Add(c + ": " + Hex(got) + ", Godot " + c.Get("plain_hex"));
            }
            CryptoGoldens.AssertNone(failures, all.Count);
        }

        /// <summary>A 256-byte block: `head` (its first bytes), padding bytes that are not 0 up to `separator`, a 0
        /// there (none for -1), then the message's bytes, which end the block.</summary>
        static byte[] Block(byte[] head, int separator, int messageLength)
        {
            var block = new byte[256];
            for (int i = 0; i < block.Length; i++)
                block[i] = (byte)(0x11 + i % 200);
            Buffer.BlockCopy(head, 0, block, 0, head.Length);
            if (separator >= 0)
                block[separator] = 0;
            for (int i = 256 - messageLength; i < 256; i++)
                block[i] = (byte)('a' + i % 26);
            return block;
        }

        [Test]
        public void DecryptReadsThePaddingAsMbedtlsDoes()
        {
            // mbedtls_ct_rsaes_pkcs1_v15_unpadding: 0x00 0x02, at least 8 bytes that are not 0, a 0, the message to
            // the end. Godot's encrypt never makes another block, so these come from mbedtls's rules, made here with
            // key 1's bare public-key operation. Mono's own PKCS#1 code (the Editor, IL2CPP) would take the block
            // with a 0 among the first 8 padding bytes (it looks for the 0 from byte 10 on): there Rsa reads them.
            byte[] type2 = { 0x00, 0x02 };
            var blocks = new[]
            {
                new { Name = "the shortest padding (8 bytes)", Block = Block(type2, 10, 245), Message = 245 },
                new { Name = "a long padding", Block = Block(type2, 250, 5), Message = 5 },
                new { Name = "7 padding bytes", Block = Block(type2, 9, 246), Message = -1 },
                new { Name = "a 0 among the first 8 padding bytes", Block = Block(new byte[] { 0x00, 0x02, 0x11, 0x12, 0x13, 0x00 }, 200, 55), Message = -1 },
                new { Name = "no 0 after the padding", Block = Block(type2, -1, 0), Message = -1 },
                new { Name = "block type 1", Block = Block(new byte[] { 0x00, 0x01 }, 200, 55), Message = -1 },
                new { Name = "a first byte that is not 0", Block = Block(new byte[] { 0x01, 0x02 }, 200, 55), Message = -1 },
            };
            RsaKeyData pub = Load(1, "public").Key;
            var failures = new List<string>();
            foreach (var b in blocks)
            {
                byte[] want = b.Message < 0 ? null : new byte[b.Message];
                if (want != null)
                    Buffer.BlockCopy(b.Block, 256 - b.Message, want, 0, b.Message);
                byte[] read = Rsa.EncryptionMessage(b.Block);
                if (Hex(read) != Hex(want))
                    failures.Add(b.Name + ": Rsa read " + Hex(read) + ", mbedtls " + Hex(want));
                byte[] cipher = Rsa.PublicOp(pub, b.Block);
                byte[] got = GCrypto.Decrypt(Load(1, "private"), cipher);
                if (Hex(got) != Hex(want ?? new byte[0]))
                    failures.Add(b.Name + ": decrypted to " + Hex(got) + ", mbedtls " + Hex(want ?? new byte[0]));
            }
            Assert.That(Rsa.EncryptionMessage(Block(type2, 255, 0)), Is.Empty, "a 0 last: an empty message");
            CryptoGoldens.AssertNone(failures, blocks.Length);
            // which private-key operation this runtime gave (Mono: the bare one, so Rsa's rules are the ones used)
            TestContext.WriteLine("[LoneWolf] RSA private-key operation: "
                + (SystemRsa.BareOperation ? "RSA.DecryptValue, Rsa's padding rules" : "the system's PKCS#1 v1.5 (SignHash, Decrypt)"));
            if (Type.GetType("Mono.Runtime") != null)
                Assert.That(SystemRsa.BareOperation, Is.True, "Mono has RSA.DecryptValue");
        }

        [Test]
        public void EncryptMakesWhatDecryptReads()
        {
            // PKCS#1 v1.5 with random padding: a new ciphertext each time, the key's size (256 bytes), at most
            // 245 bytes in; a public-only key and a private key encrypt alike (with the public part)
            GoldenCase size = CryptoGoldens.Cases("encrypt_size")[0];
            byte[] empty = GCrypto.Encrypt(Load(1, "public"), new byte[0]);
            Assert.That(CryptoGoldens.Number(empty.Length), Is.EqualTo(size.Get("cipher_size")), "an empty plaintext");
            Assert.That(GCrypto.Decrypt(Load(1, "private"), empty), Is.Empty);
            foreach (int n in CryptoGoldens.KeyNumbers)
            {
                foreach (int length in new[] { 1, 32, 80, 245 })
                {
                    var plain = new byte[length];
                    for (int i = 0; i < length; i++)
                        plain[i] = (byte)(i * 7 + n);
                    byte[] a = GCrypto.Encrypt(Load(n, "public"), plain);
                    byte[] b = GCrypto.Encrypt(Load(n, "private"), plain);
                    Assert.That(a.Length, Is.EqualTo(256));
                    Assert.That(b.Length, Is.EqualTo(256));
                    Assert.That(a, Is.Not.EqualTo(b), "random padding");
                    Assert.That(GCrypto.Decrypt(Load(n, "private"), a), Is.EqualTo(plain));
                    Assert.That(GCrypto.Decrypt(Load(n, "private"), b), Is.EqualTo(plain));
                    Assert.That(GCrypto.Decrypt(Load(n == 1 ? 2 : 1, "private"), a), Is.Empty, "another key");
                }
                Assert.That(GCrypto.Encrypt(Load(n, "public"), new byte[246]), Is.Empty, "246 bytes");
            }
            Assert.That(GCrypto.Encrypt(Load(1, "public"), null).Length, Is.EqualTo(256), "null: no bytes");
        }

        [Test]
        public void WithoutAKeyNothingIsMadeOrTrusted()
        {
            byte[] digest = Sha256(Encoding.UTF8.GetBytes("anything"));
            byte[] sig = GCrypto.Sign(HashType.Sha256, digest, Load(1, "private"));
            foreach (CryptoKey none in new[] { null, new CryptoKey() })
            {
                Assert.That(GCrypto.Sign(HashType.Sha256, digest, none), Is.Empty);
                Assert.That(GCrypto.Verify(HashType.Sha256, digest, sig, none), Is.False);
                Assert.That(GCrypto.Encrypt(none, new byte[] { 1 }), Is.Empty);
                Assert.That(GCrypto.Decrypt(none, sig), Is.Empty);
            }
            Assert.That(GCrypto.Sign(HashType.Sha256, null, Load(1, "private")), Is.Empty);
            Assert.That(GCrypto.Verify(HashType.Sha256, digest, null, Load(1, "public")), Is.False);
            Assert.That(GCrypto.Decrypt(Load(1, "private"), null), Is.Empty);
            // a CryptoKey emptied by a second load (not public only, holding nothing)
            var emptied = new CryptoKey();
            Assert.That(emptied.LoadFromString(Key(1, "private")), Is.EqualTo(CryptoKey.OK));
            Assert.That(emptied.LoadFromString(Key(2, "private")), Is.EqualTo(CryptoKey.FAILED));
            Assert.That(emptied.IsPublicOnly(), Is.False);
            Assert.That(GCrypto.Sign(HashType.Sha256, digest, emptied), Is.Empty);
            Assert.That(GCrypto.Verify(HashType.Sha256, digest, sig, emptied), Is.False);
        }

        // cloud.gd PK_PATTERN at the pin (key_text_ok: one spelling of an RSA-2048 key with e 65537)
        const string PkPattern = "^-----BEGIN PUBLIC KEY-----\\nMIIBIjANBgkqhkiG9w0BAQEFAAOCAQ8AMIIBCgKCAQEA[g-z0-9+/][A-Za-z0-9+/]{19}\\n"
            + "(?:[A-Za-z0-9+/]{64}\\n){5}[A-Za-z0-9+/][Qw]IDAQAB\\n-----END PUBLIC KEY-----\\n\\z";

        [Test]
        public void GenerateRsaMakesAKeyAsGodotsDoes()
        {
            // (cloud.gd _make_key: Crypto.new().generate_rsa(2048) on a worker thread, a first run's account key)
            GoldenCase g = CryptoGoldens.Cases("generate")[0];
            var clock = Stopwatch.StartNew();
            CryptoKey key = GCrypto.GenerateRsa(Int(g, "bits"));
            long ms = clock.ElapsedMilliseconds;
            TestContext.WriteLine("[LoneWolf] golden GenerateRsa(2048) took " + ms.ToString(CultureInfo.InvariantCulture) + " ms");
            TestContext.Progress.WriteLine("GenerateRsa(2048) took " + ms.ToString(CultureInfo.InvariantCulture) + " ms");
            Assert.That(key, Is.Not.Null);
            Assert.That(key.MadeHow, Does.Match("^in [0-9]+\\.[0-9][0-9] s by (the game's own code|the phone's system)$"),
                "for the log's line (not Godot's; the phone's system: only where it set GCrypto.KeyMaker)");
            Assert.That(key.IsPublicOnly() ? "true" : "false", Is.EqualTo(g.Get("public_only")));
            string pk = key.SaveToString(true);
            Assert.That(CryptoGoldens.Number(pk.Length), Is.EqualTo(g.Get("public_len")), "cloud.gd PK_LEN");
            Assert.That(Regex.IsMatch(pk, PkPattern, RegexOptions.CultureInvariant) ? "true" : "false", Is.EqualTo(g.Get("text_ok")),
                "cloud.gd key_text_ok: every Godot player takes this key\n" + pk);
            RsaKeyData data = key.Key;
            Assert.That(CryptoGoldens.HexOf(data.E), Is.EqualTo(g.Get("e_hex")));
            Assert.That(CryptoGoldens.Number(data.N.Length), Is.EqualTo(g.Get("modulus_bytes")));
            Assert.That((data.N[0] & 0x80) != 0 ? "true" : "false", Is.EqualTo(g.Get("modulus_top_bit")));
            Assert.That((data.N[data.N.Length - 1] & 1) == 1 ? "true" : "false", Is.EqualTo(g.Get("modulus_odd")));
            // its texts load again (as the key file would) and give the same key; it signs, verifies and decrypts
            string priv = key.SaveToString();
            var again = new CryptoKey();
            Assert.That(again.LoadFromString(priv), Is.EqualTo(CryptoKey.OK), priv);
            Assert.That(again.MadeHow, Is.EqualTo(""), "loaded, not made");
            Assert.That(again.SaveToString(), Is.EqualTo(priv));
            Assert.That(again.SaveToString(true), Is.EqualTo(pk));
            var pub = new CryptoKey();
            Assert.That(pub.LoadFromString(pk, true), Is.EqualTo(CryptoKey.OK));
            byte[] digest = Sha256(Encoding.UTF8.GetBytes("WA1\nRELAY\n/mqtt\n0\n"));
            byte[] sig = GCrypto.Sign(HashType.Sha256, digest, again);
            Assert.That(sig.Length, Is.EqualTo(256));
            Assert.That(GCrypto.Sign(HashType.Sha256, digest, key), Is.EqualTo(sig), "PKCS#1 v1.5: the same signature");
            Assert.That(GCrypto.Verify(HashType.Sha256, digest, sig, pub), Is.True);
            Assert.That(GCrypto.Verify(HashType.Sha256, digest, sig, Load(1, "public")), Is.False);
            byte[] secret = Encoding.UTF8.GetBytes("a room's secret");
            Assert.That(GCrypto.Decrypt(again, GCrypto.Encrypt(pub, secret)), Is.EqualTo(secret));
            // and it is a new key every time
            Assert.That(CryptoKeyTests.IdOf(pk), Is.Not.EqualTo(CryptoKeyTests.IdOf(Key(1, "public"))));
        }

        [Test]
        public void GenerateRsaRefusesTheSizesGodotRefuses()
        {
            // mbedtls_rsa_gen_key: an even number of bits, MBEDTLS_RSA_GEN_KEY_MIN_BITS (1024) at least
            var failures = new List<string>();
            List<GoldenCase> all = CryptoGoldens.Cases("generate_size");
            foreach (GoldenCase c in all)
            {
                CryptoKey key = GCrypto.GenerateRsa(Int(c, "bits"));
                if ((key != null ? "true" : "false") != c.Get("made"))
                {
                    failures.Add(c + ": made " + (key != null ? "a key" : "nothing") + ", Godot made=" + c.Get("made"));
                    continue;
                }
                if (key == null)
                    continue;
                if (CryptoGoldens.HexOf(key.Key.E) != c.Get("e_hex") || CryptoGoldens.Number(key.Key.N.Length) != c.Get("modulus_bytes"))
                    failures.Add(c + ": e " + CryptoGoldens.HexOf(key.Key.E) + ", a modulus of " + CryptoGoldens.Number(key.Key.N.Length)
                        + " bytes");
            }
            CryptoGoldens.AssertNone(failures, all.Count);
            // (not Godot's: above MBEDTLS_MPI_MAX_BITS no key is made: Godot could neither load nor save one)
            Assert.That(GCrypto.GenerateRsa(8194), Is.Null);
        }
    }
}
