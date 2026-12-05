// Godot's AESContext, HashingContext, HMACContext and the rest of its Crypto in C# (STEP 1d): AesContext,
// HashingContext, HmacContext, GCrypto.HmacDigest, ConstantTimeCompare and GenerateRandomBytes against what
// Godot 4.7.2 gave at the pin (Goldens/Crypto, made by make_crypto.gd). Each "aes", "hash" and "hmac" case drives
// one context call by call (op1, op2, ...: start, update, iv, finish) and every answer must be Godot's: the bytes,
// the IV state after CBC, and the error codes and empty arrays Godot gives on misuse (a wrong key or IV size, a
// call before start, a second start, an input that is not whole blocks, MD5 or an empty key for HMAC).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;

namespace WolfArena.Core.Crypto.Tests
{
    [Category("Golden")]
    public class AesHashHmacTests
    {
        static int Int(string text) => int.Parse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);

        static string Hex(byte[] bytes) => bytes == null ? "(null)" : CryptoGoldens.HexOf(bytes);

        /// <summary>A case's op1, op2, ... fields in order, each split at its colons (hex has none).</summary>
        static List<string[]> Ops(GoldenCase c)
        {
            var ops = new List<string[]>();
            for (int i = 1; c.Has("op" + CryptoGoldens.Number(i)); i++)
                ops.Add(c.Get("op" + CryptoGoldens.Number(i)).Split(':'));
            Assert.That(ops, Is.Not.Empty, c + " has no op1");
            return ops;
        }

        static void Expect(List<string> failures, GoldenCase c, int op, string what, string got, string godot)
        {
            if (got != godot)
                failures.Add(c + " op" + CryptoGoldens.Number(op) + " " + what + ": " + got + ", Godot " + godot);
        }

        [Test]
        public void AesContextAnswersEveryCallAsGodot()
        {
            // ECB and CBC, AES-128 and AES-256, in one update or several; the IV state after each CBC update and
            // after finish; a key of 24 or 0 bytes, an IV of 15 or 17 bytes or none, a mode out of range, start
            // twice, update before start, an update that is not whole blocks, start again after finish
            var failures = new List<string>();
            List<GoldenCase> all = CryptoGoldens.Cases("aes");
            Assert.That(all.Count, Is.GreaterThanOrEqualTo(25));
            foreach (GoldenCase c in all)
            {
                var ctx = new AesContext();
                List<string[]> ops = Ops(c);
                for (int i = 0; i < ops.Count; i++)
                {
                    string[] op = ops[i];
                    switch (op[0])
                    {
                        case "start":
                            int err = ctx.Start((AesContext.Mode)Int(op[1]), CryptoGoldens.Hex(op[2]), CryptoGoldens.Hex(op[3]));
                            Expect(failures, c, i + 1, "start", CryptoGoldens.Number(err), op[4]);
                            break;
                        case "update":
                            Expect(failures, c, i + 1, "update", Hex(ctx.Update(CryptoGoldens.Hex(op[1]))), op[2]);
                            break;
                        case "iv":
                            Expect(failures, c, i + 1, "iv state", Hex(ctx.GetIvState()), op[1]);
                            break;
                        case "finish":
                            ctx.Finish();
                            break;
                        default:
                            Assert.Fail(c + ": unknown op " + op[0]);
                            break;
                    }
                }
            }
            CryptoGoldens.AssertNone(failures, all.Count);
        }

        [Test]
        public void AesCbcInManyUpdatesIsOneCbc()
        {
            // (the goldens' data is 64 bytes: here 4 KB in updates of 16 to 1024 bytes, both key sizes, against the
            // system's own CBC; the IV state is the last ciphertext block, encrypting and decrypting)
            var random = new Random(1764950400);
            foreach (int keySize in new[] { 16, 32 })
            {
                var key = new byte[keySize];
                var iv = new byte[16];
                var data = new byte[4096];
                random.NextBytes(key);
                random.NextBytes(iv);
                random.NextBytes(data);
                byte[] expected = SystemCbc(key, iv, data);
                var enc = new AesContext();
                var dec = new AesContext();
                Assert.That(enc.Start(AesContext.Mode.CbcEncrypt, key, iv), Is.EqualTo(AesContext.OK));
                Assert.That(dec.Start(AesContext.Mode.CbcDecrypt, key, iv), Is.EqualTo(AesContext.OK));
                var cipher = new List<byte>();
                var plain = new List<byte>();
                for (int at = 0; at < data.Length;)
                {
                    int size = Math.Min(16 * random.Next(1, 65), data.Length - at);
                    var part = new byte[size];
                    Buffer.BlockCopy(data, at, part, 0, size);
                    byte[] sealedPart = enc.Update(part);
                    Assert.That(sealedPart.Length, Is.EqualTo(size));
                    Assert.That(Hex(enc.GetIvState()), Is.EqualTo(Hex(Slice(sealedPart, size - 16, 16))), "the IV state after encrypting");
                    cipher.AddRange(sealedPart);
                    plain.AddRange(dec.Update(sealedPart));
                    Assert.That(Hex(dec.GetIvState()), Is.EqualTo(Hex(Slice(sealedPart, size - 16, 16))), "the IV state after decrypting");
                    at += size;
                }
                enc.Finish();
                dec.Finish();
                Assert.That(Hex(cipher.ToArray()), Is.EqualTo(Hex(expected)), "AES-" + CryptoGoldens.Number(keySize * 8) + " CBC");
                Assert.That(Hex(plain.ToArray()), Is.EqualTo(Hex(data)), "decrypted again");
                Assert.That(enc.GetIvState(), Is.Empty, "no IV state after finish");
            }
        }

        static byte[] Slice(byte[] bytes, int at, int size)
        {
            var part = new byte[size];
            Buffer.BlockCopy(bytes, at, part, 0, size);
            return part;
        }

        static byte[] SystemCbc(byte[] key, byte[] iv, byte[] data)
        {
            using (Aes aes = Aes.Create())
            {
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.None;
                using (ICryptoTransform t = aes.CreateEncryptor(key, iv))
                    return t.TransformFinalBlock(data, 0, data.Length);
            }
        }

        [Test]
        public void HashingContextAnswersEveryCallAsGodot()
        {
            // MD5, SHA-1 and SHA-256 of abc, of nothing, of 1000 bytes at once and in parts of 1, 63, 64, 65 and 807;
            // update or finish before start, an empty update, start twice, finish twice, start again after finish, a
            // hash type out of range
            var failures = new List<string>();
            List<GoldenCase> all = CryptoGoldens.Cases("hash");
            Assert.That(all.Count, Is.GreaterThanOrEqualTo(19));
            foreach (GoldenCase c in all)
            {
                var ctx = new HashingContext();
                List<string[]> ops = Ops(c);
                for (int i = 0; i < ops.Count; i++)
                {
                    string[] op = ops[i];
                    switch (op[0])
                    {
                        case "start":
                            Expect(failures, c, i + 1, "start", CryptoGoldens.Number(ctx.Start((HashType)Int(op[1]))), op[2]);
                            break;
                        case "update":
                            Expect(failures, c, i + 1, "update", CryptoGoldens.Number(ctx.Update(CryptoGoldens.Hex(op[1]))), op[2]);
                            break;
                        case "finish":
                            Expect(failures, c, i + 1, "finish", Hex(ctx.Finish()), op[1]);
                            break;
                        default:
                            Assert.Fail(c + ": unknown op " + op[0]);
                            break;
                    }
                }
            }
            CryptoGoldens.AssertNone(failures, all.Count);
        }

        [Test]
        public void HashesOfTextsAreGodots()
        {
            // (String.md5_text / sha1_text / sha256_text hash the text's UTF-8: "", "abc" and a text with Devanagari
            // and a wolf face; the _buffer forms are the digests, the _text forms their lower-case hex)
            var failures = new List<string>();
            List<GoldenCase> all = CryptoGoldens.Cases("hash_text");
            foreach (GoldenCase c in all)
            {
                byte[] utf8 = Encoding.UTF8.GetBytes(CryptoGoldens.TextOf(c, "text_hex"));
                string[] names = { "md5", "sha1", "sha256" };
                for (int t = 0; t < names.Length; t++)
                {
                    var ctx = new HashingContext();
                    Assert.That(ctx.Start((HashType)t), Is.EqualTo(HashingContext.OK));
                    if (utf8.Length > 0)
                        Assert.That(ctx.Update(utf8), Is.EqualTo(HashingContext.OK));
                    string digest = Hex(ctx.Finish());
                    if (digest != c.Get(names[t] + "_buffer_hex") || digest != c.Get(names[t] + "_text"))
                        failures.Add(c + " " + names[t] + ": " + digest + ", Godot " + c.Get(names[t] + "_buffer_hex"));
                }
            }
            CryptoGoldens.AssertNone(failures, all.Count);
        }

        [Test]
        public void HmacContextAnswersEveryCallAsGodot()
        {
            // SHA-256 and SHA-1 in two parts, keys of 1, 32 and 200 bytes, finish with no update; MD5, an empty key
            // or update, a call before start, start twice, finish twice, a hash type out of range
            var failures = new List<string>();
            List<GoldenCase> all = CryptoGoldens.Cases("hmac");
            Assert.That(all.Count, Is.GreaterThanOrEqualTo(14));
            foreach (GoldenCase c in all)
            {
                var ctx = new HmacContext();
                List<string[]> ops = Ops(c);
                for (int i = 0; i < ops.Count; i++)
                {
                    string[] op = ops[i];
                    switch (op[0])
                    {
                        case "start":
                            int err = ctx.Start((HashType)Int(op[1]), CryptoGoldens.Hex(op[2]));
                            Expect(failures, c, i + 1, "start", CryptoGoldens.Number(err), op[3]);
                            break;
                        case "update":
                            Expect(failures, c, i + 1, "update", CryptoGoldens.Number(ctx.Update(CryptoGoldens.Hex(op[1]))), op[2]);
                            break;
                        case "finish":
                            Expect(failures, c, i + 1, "finish", Hex(ctx.Finish()), op[1]);
                            break;
                        default:
                            Assert.Fail(c + ": unknown op " + op[0]);
                            break;
                    }
                }
            }
            CryptoGoldens.AssertNone(failures, all.Count);
        }

        [Test]
        public void HmacDigestIsGodots()
        {
            // SHA-256 with keys of 1 (cloud.gd's echo tag without a room key), 32, 64, 65 and 200 bytes; SHA-1; MD5, an
            // empty key, an empty message and a hash type out of range give nothing
            var failures = new List<string>();
            List<GoldenCase> all = CryptoGoldens.Cases("hmac_digest");
            Assert.That(all.Count, Is.GreaterThanOrEqualTo(10));
            foreach (GoldenCase c in all)
            {
                byte[] got = GCrypto.HmacDigest((HashType)Int(c.Get("hash")), CryptoGoldens.Hex(c.Get("key_hex")),
                    CryptoGoldens.Hex(c.Get("msg_hex")));
                if (Hex(got) != c.Get("out_hex"))
                    failures.Add(c + ": " + Hex(got) + ", Godot " + c.Get("out_hex"));
            }
            CryptoGoldens.AssertNone(failures, all.Count);
        }

        [Test]
        public void RandomBytesHaveGodotsSizesAndDiffer()
        {
            // (only the count is Godot's to compare: 0, 1, 16, 32, 80 and 4096 bytes, nothing for -1)
            var failures = new List<string>();
            List<GoldenCase> all = CryptoGoldens.Cases("random");
            foreach (GoldenCase c in all)
            {
                byte[] got = GCrypto.GenerateRandomBytes(Int(c.Get("size")));
                if (got == null || CryptoGoldens.Number(got.Length) != c.Get("out_size"))
                    failures.Add(c + ": " + (got == null ? "null" : CryptoGoldens.Number(got.Length)) + " bytes, Godot " + c.Get("out_size"));
            }
            CryptoGoldens.AssertNone(failures, all.Count);
            Assert.That(Hex(GCrypto.GenerateRandomBytes(16)), Is.Not.EqualTo(Hex(GCrypto.GenerateRandomBytes(16))),
                "the same 16 bytes twice");
            // (a cryptographic generator: every byte value turns up in 64 KB, no value more than twice as often as it should)
            var counts = new int[256];
            foreach (byte b in GCrypto.GenerateRandomBytes(65536))
                counts[b]++;
            foreach (int n in counts)
                Assert.That(n, Is.InRange(128, 512), "a byte value's count in 65536 random bytes");
        }

        [Test]
        public void ConstantTimeCompareAnswersAsGodot()
        {
            // equal; the first or the last bit differs; shorter, longer; both empty; empty and one byte
            var failures = new List<string>();
            List<GoldenCase> all = CryptoGoldens.Cases("ctc");
            foreach (GoldenCase c in all)
            {
                bool ok = GCrypto.ConstantTimeCompare(CryptoGoldens.Hex(c.Get("a_hex")), CryptoGoldens.Hex(c.Get("b_hex")));
                if ((ok ? "true" : "false") != c.Get("ok"))
                    failures.Add(c + ": " + (ok ? "true" : "false") + ", Godot " + c.Get("ok"));
            }
            CryptoGoldens.AssertNone(failures, all.Count);
        }
    }
}
