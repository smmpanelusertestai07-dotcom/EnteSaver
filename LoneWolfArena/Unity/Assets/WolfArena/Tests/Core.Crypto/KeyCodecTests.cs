// Godot's RSA key texts (PEM / DER) in C#: KeyCodec, Pem and Der against what Godot 4.7.2 gave at the pin
// (Goldens/Crypto, made by make_crypto.gd): every golden key text reads and is written back to the same
// characters (a player id is the SHA-256 of the public text), the key file CryptoKey.save wrote reads, and
// every other spelling loads or is refused exactly as Godot's loader does it (the "text", "private_text",
// "key_file" and "der" cases). Signing and RSA itself are STEP 1c's (their cases are read there).
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;

namespace WolfArena.Core.Crypto.Tests
{
    [Category("Golden")]
    public class KeyCodecTests
    {
        static string Key(int n, string part) => CryptoGoldens.KeyText("key" + CryptoGoldens.Number(n) + "_" + part);

        static RsaKeyData LoadPrivate(string text) => KeyCodec.ParsePrivate(KeyCodec.TextBuffer(text), out _);

        static RsaKeyData LoadPublic(string text) => KeyCodec.ParsePublic(KeyCodec.TextBuffer(text), out _);

        static string Err(RsaKeyData key) => key != null ? "0" : "1";

        static string Show(string text) => text == null ? "(none)" : text.Length > 60 ? text.Substring(0, 60) + "..." : text;

        [Test]
        public void EveryGoldenPrivateKeyTextReadsAndIsWrittenBackToTheSameText()
        {
            foreach (int n in CryptoGoldens.KeyNumbers)
            {
                string priv = Key(n, "private");
                RsaKeyData key = KeyCodec.ParsePrivate(KeyCodec.TextBuffer(priv), out KeyError why);
                Assert.That(key, Is.Not.Null, "key " + CryptoGoldens.Number(n) + ": " + KeyCodec.Why(why));
                Assert.That(why, Is.EqualTo(KeyError.None));
                Assert.That(key.IsPrivate, Is.True);
                Assert.That(KeyCodec.PrivatePem(key), Is.EqualTo(priv), "key " + CryptoGoldens.Number(n) + "'s private text");
                Assert.That(KeyCodec.PublicPem(key), Is.EqualTo(Key(n, "public")), "key " + CryptoGoldens.Number(n) + "'s public text");
                Assert.That(KeyCodec.PublicPem(key.PublicPart()), Is.EqualTo(Key(n, "public")));
            }
        }

        [Test]
        public void EveryGoldenPublicKeyTextReadsAndIsWrittenBackToTheSameText()
        {
            foreach (int n in CryptoGoldens.KeyNumbers)
            {
                string pk = Key(n, "public");
                RsaKeyData key = KeyCodec.ParsePublic(KeyCodec.TextBuffer(pk), out KeyError why);
                Assert.That(key, Is.Not.Null, "key " + CryptoGoldens.Number(n) + ": " + KeyCodec.Why(why));
                Assert.That(key.IsPrivate, Is.False);
                Assert.That(KeyCodec.PublicPem(key), Is.EqualTo(pk), "key " + CryptoGoldens.Number(n));
                Assert.That(KeyCodec.PrivatePem(key), Is.EqualTo(""), "a public key has no private text");
                // (the public loader takes no private key text, the private loader no public one)
                Assert.That(LoadPrivate(pk), Is.Null);
                Assert.That(LoadPublic(Key(n, "private")), Is.Null);
            }
        }

        [Test]
        public void TheKeyFileCryptoKeySaveWroteIsThePrivateTextAndReads()
        {
            // (cloud.gd _settle_identity: saved.save(_key_path()); _begin_identity: saved.load(_key_path()))
            foreach (int n in CryptoGoldens.KeyNumbers)
            {
                byte[] file = CryptoGoldens.KeyFileBytes("key" + CryptoGoldens.Number(n) + "_saved_file.txt");
                string priv = Key(n, "private");
                Assert.That(file, Is.EqualTo(Encoding.UTF8.GetBytes(priv)), "key " + CryptoGoldens.Number(n) + "'s file is its private text");
                RsaKeyData key = KeyCodec.ParsePrivate(KeyCodec.FileBuffer(file), out KeyError why);
                Assert.That(key, Is.Not.Null, "key " + CryptoGoldens.Number(n) + ": " + KeyCodec.Why(why));
                Assert.That(KeyCodec.PrivatePem(key), Is.EqualTo(priv));
                Assert.That(Encoding.UTF8.GetBytes(KeyCodec.PrivatePem(key)), Is.EqualTo(file), "written again: the same bytes");
            }
        }

        [Test]
        public void GoldenKeysHaveGodotsDerSizesLengthsAndHashes()
        {
            List<GoldenCase> keys = CryptoGoldens.Cases("key");
            Assert.That(keys.Count, Is.EqualTo(3));
            using (SHA256 sha = SHA256.Create())
            {
                foreach (GoldenCase c in keys)
                {
                    int n = int.Parse(c.Get("key"), System.Globalization.CultureInfo.InvariantCulture);
                    RsaKeyData key = LoadPrivate(Key(n, "private"));
                    string pk = KeyCodec.PublicPem(key);
                    string priv = KeyCodec.PrivatePem(key);
                    Assert.That(CryptoGoldens.Number(pk.Length), Is.EqualTo(c.Get("public_len")), c.ToString());
                    Assert.That(CryptoGoldens.Number(priv.Length), Is.EqualTo(c.Get("private_len")), c.ToString());
                    Assert.That(CryptoGoldens.HexOf(sha.ComputeHash(Encoding.UTF8.GetBytes(pk))), Is.EqualTo(c.Get("public_sha256")));
                    Assert.That(CryptoGoldens.HexOf(sha.ComputeHash(Encoding.UTF8.GetBytes(priv))), Is.EqualTo(c.Get("private_sha256")));
                    // the player id: the public text's SHA-256, its first 32 hex digits (cloud.gd _use_key)
                    Assert.That(c.Get("public_sha256").Substring(0, 32), Is.EqualTo(c.Get("id")));
                    Assert.That(DerSizes(KeyCodec.PrivateDer(key)), Is.EqualTo(c.Get("der_sizes")), c + " (version, n, e, d, p, q, dp, dq, qinv)");
                }
            }
        }

        /// <summary>The content sizes of the INTEGERs of an RSAPrivateKey, comma-separated.</summary>
        static string DerSizes(byte[] der)
        {
            int p = 0;
            Assert.That(Der.GetTag(der, ref p, der.Length, Der.Sequence, out int len), Is.EqualTo(KeyError.None));
            Assert.That(p + len, Is.EqualTo(der.Length));
            var sizes = new List<string>();
            while (p < der.Length)
            {
                Assert.That(Der.GetTag(der, ref p, der.Length, Der.Integer, out len), Is.EqualTo(KeyError.None));
                sizes.Add(CryptoGoldens.Number(len));
                p += len;
            }
            return string.Join(",", sizes);
        }

        [Test]
        public void PublicKeyTextsLoadAsGodotLoadsThem()
        {
            // net_security_unit.gd's key texts and more: CRLF, other line lengths, text around the block,
            // PK_LEN off by one, a BOM, other exponents and moduli, PKCS#1, the _fake text, long texts
            var failures = new List<string>();
            List<GoldenCase> all = CryptoGoldens.Cases("text");
            foreach (GoldenCase c in all)
            {
                string text = CryptoGoldens.TextOf(c, "text_hex");
                RsaKeyData pub = LoadPublic(text);
                Check(failures, c, "load_public_err", Err(pub));
                if (pub != null)
                    CheckText(failures, c, "saves_public", KeyCodec.PublicPem(pub), text);
                Check(failures, c, "load_private_err", Err(LoadPrivate(text)));
            }
            CryptoGoldens.AssertNone(failures, all.Count);
        }

        [Test]
        public void PrivateKeyTextsLoadAsGodotLoadsThem()
        {
            var failures = new List<string>();
            List<GoldenCase> all = CryptoGoldens.Cases("private_text");
            foreach (GoldenCase c in all)
            {
                string text = CryptoGoldens.TextOf(c, "text_hex");
                RsaKeyData key = LoadPrivate(text);
                Check(failures, c, "load_private_err", Err(key));
                if (key != null)
                {
                    CheckText(failures, c, "saves_private", KeyCodec.PrivatePem(key), text);
                    CheckText(failures, c, "saves_public", KeyCodec.PublicPem(key), text);
                }
                Check(failures, c, "load_public_err", Err(LoadPublic(text)));
            }
            CryptoGoldens.AssertNone(failures, all.Count);
        }

        [Test]
        public void KeyFilesLoadAsCryptoKeyLoadReadsThem()
        {
            // the file's bytes and a 0 byte: a BOM or other bytes before the header are passed over, a 0 byte
            // before it hides it (C's strstr), a file that is only DER never loads (the 0 byte after it)
            var failures = new List<string>();
            int count = 0;
            foreach (GoldenCase c in CryptoGoldens.Cases("key_file"))
            {
                if (!c.Has("bytes_hex"))
                    continue;           // ("no file": CryptoKey.load's own answer, STEP 1c)
                count++;
                RsaKeyData key = KeyCodec.ParsePrivate(KeyCodec.FileBuffer(CryptoGoldens.Hex(c.Get("bytes_hex"))), out _);
                Check(failures, c, "err", Err(key));
                if (key != null)
                    CheckText(failures, c, "saves_public", KeyCodec.PublicPem(key), null);
            }
            // CryptoKey.load(path, true): the public loader's DER path (a SubjectPublicKeyInfo is tried only
            // after the RSAPublicKey parse failed on its first tag, so a DER file never loads)
            foreach (GoldenCase c in CryptoGoldens.Cases("key_file_public"))
            {
                count++;
                RsaKeyData key = KeyCodec.ParsePublic(KeyCodec.FileBuffer(CryptoGoldens.Hex(c.Get("bytes_hex"))), out _);
                Check(failures, c, "err", Err(key));
                if (key != null)
                    CheckText(failures, c, "saves_public", KeyCodec.PublicPem(key), null);
            }
            Assert.That(count, Is.GreaterThanOrEqualTo(16));
            CryptoGoldens.AssertNone(failures, count);
        }

        [Test]
        public void DerAndPemSpellingsLoadAsGodotLoadsThem()
        {
            // the edges of mbedtls's reading: lengths, INTEGER forms, the algorithm's parameters, bytes after a
            // structure, base64 padding and spaces, encrypted blocks, the RSA number checks, the largest key
            var failures = new List<string>();
            List<GoldenCase> all = CryptoGoldens.Cases("der");
            Assert.That(all.Count, Is.GreaterThanOrEqualTo(60));
            foreach (GoldenCase c in all)
            {
                string text = CryptoGoldens.TextOf(c, "text_hex");
                RsaKeyData pub = LoadPublic(text);
                Check(failures, c, "load_public_err", Err(pub));
                if (pub != null)
                    CheckText(failures, c, "saves_public", KeyCodec.PublicPem(pub), text);
                RsaKeyData key = LoadPrivate(text);
                Check(failures, c, "load_private_err", Err(key));
                if (key != null)
                {
                    CheckText(failures, c, "saves_private", KeyCodec.PrivatePem(key), text);
                    CheckText(failures, c, "saves_public_of_private", KeyCodec.PublicPem(key), text);
                }
            }
            CryptoGoldens.AssertNone(failures, all.Count);
        }

        static readonly string[] IntNames = { "version", "n", "e", "d", "p", "q", "dp", "dq", "qinv" };
        static readonly byte[] RsaAlg = CryptoGoldens.Hex("300d06092a864886f70d0101010500");    // rsaEncryption, NULL

        [Test]
        public void NumbersLongerThanMbedtlsReadsAreRefusedAsGodotRefusesThem()
        {
            // mbedtls_mpi_read_binary sizes a number from its whole INTEGER content, leading 0 bytes counted, and
            // refuses more than MBEDTLS_MPI_MAX_LIMBS limbs: with Godot's 64-bit limbs a key whose n, e, d or qinv
            // has 80,001 bytes that way does not load, whatever its value; 80,000 bytes load and sign
            // (Goldens/Crypto "der_long": each text made again by its recipe, the same text as its SHA-256 shows)
            var failures = new List<string>();
            List<GoldenCase> all = CryptoGoldens.Cases("der_long");
            Assert.That(all.Count, Is.GreaterThanOrEqualTo(14));
            int refused = 0;
            using (SHA256 sha = SHA256.Create())
            {
                byte[] digest = sha.ComputeHash(Encoding.UTF8.GetBytes("der_long"));
                var key1 = new CryptoKey();
                Assert.That(key1.LoadFromString(Key(1, "public"), true), Is.EqualTo(CryptoKey.OK));
                foreach (GoldenCase c in all)
                {
                    int size = int.Parse(c.Get("size"), CultureInfo.InvariantCulture);
                    string label = c.Get("label");
                    string text = LongText(label, c.Get("int"), size);
                    Check(failures, c, "text_len", CryptoGoldens.Number(text.Length));
                    Check(failures, c, "text_sha256", CryptoGoldens.HexOf(sha.ComputeHash(Encoding.UTF8.GetBytes(text))));
                    // (Godot made these with 64-bit limbs; where this runtime's limbs would be 32 bits, Godot's are
                    // too on that phone, and a number past Der.MpiReadMax fails there as well)
                    bool tooLong = size > Der.MpiReadMax;
                    bool isPublic = label.EndsWith("PUBLIC KEY", System.StringComparison.Ordinal);
                    RsaKeyData pub = KeyCodec.ParsePublic(KeyCodec.TextBuffer(text), out KeyError whyPublic);
                    Check(failures, c, "load_public_err", Err(pub), tooLong ? "1" : null);
                    if (pub != null)
                        CheckText(failures, c, "saves_public", KeyCodec.PublicPem(pub), text);
                    RsaKeyData key = KeyCodec.ParsePrivate(KeyCodec.TextBuffer(text), out KeyError whyPrivate);
                    Check(failures, c, "load_private_err", Err(key), tooLong ? "1" : null);
                    if (key != null)
                    {
                        CheckText(failures, c, "saves_private", KeyCodec.PrivatePem(key), text);
                        CheckText(failures, c, "saves_public_of_private", KeyCodec.PublicPem(key), text);
                        var k = new CryptoKey();
                        Assert.That(k.LoadFromString(text), Is.EqualTo(CryptoKey.OK), c.ToString());
                        byte[] sig = GCrypto.Sign(HashType.Sha256, digest, k);
                        Check(failures, c, "signs", sig.Length > 0 && GCrypto.Verify(HashType.Sha256, digest, sig, key1) ? "true" : "false");
                    }
                    // refused for the right reason: the number's size, by the loader the block is for
                    KeyError why = isPublic ? whyPublic : whyPrivate;
                    if ((isPublic ? pub : key) == null)
                    {
                        refused++;
                        if (why != KeyError.NumberTooLong)
                            failures.Add(c + ": refused as \"" + KeyCodec.Why(why) + "\", not for the number's size");
                    }
                }
            }
            CryptoGoldens.AssertNone(failures, all.Count);
            Assert.That(refused, Is.GreaterThanOrEqualTo(8), "the 80,001-byte cases are refused");
        }

        [Test]
        public void ANumberIsReadUpToMbedtlsLimitWithItsLeadingZeroBytesCounted()
        {
            // MBEDTLS_MPI_MAX_LIMBS (10000) limbs of mbedtls_mpi_uint: 8 bytes in a 64-bit build, 4 in a 32-bit one
            Assert.That(Der.MpiReadMaxFor(8), Is.EqualTo(80000));
            Assert.That(Der.MpiReadMaxFor(4), Is.EqualTo(40000));
            Assert.That(Der.MpiReadMax, Is.EqualTo(System.IntPtr.Size >= 8 ? 80000 : 40000));
            foreach (int size in new[] { Der.MpiReadMax, Der.MpiReadMax + 1 })
            {
                // the number 1 after size - 1 zero bytes
                var content = new byte[size];
                content[size - 1] = 1;
                byte[] integer = Der.Tlv(Der.Integer, content);
                int p = 0;
                KeyError err = Der.GetMpi(integer, ref p, integer.Length, out byte[] value);
                if (size <= Der.MpiReadMax)
                {
                    Assert.That(err, Is.EqualTo(KeyError.None), CryptoGoldens.Number(size) + " bytes");
                    Assert.That(value, Is.EqualTo(new byte[] { 1 }));
                    Assert.That(p, Is.EqualTo(integer.Length));
                }
                else
                {
                    Assert.That(err, Is.EqualTo(KeyError.NumberTooLong), CryptoGoldens.Number(size) + " bytes");
                    Assert.That(value, Is.Null);
                }
            }
        }

        /// <summary>A der_long case's text as make_crypto.gd _der_long_cases makes it: key 1's private key's
        /// INTEGERs, the one named `which` after leading 0 bytes up to `size` bytes, in the block `label`.</summary>
        static string LongText(string label, string which, int size)
        {
            Assert.That(Pem.Read(KeyCodec.TextBuffer(Key(1, "private")), KeyCodec.PrivateLabel, out byte[] der), Is.EqualTo(Pem.Found.Block));
            List<byte[]> ints = IntegerContents(der);
            int at = System.Array.IndexOf(IntNames, which);
            Assert.That(at, Is.GreaterThanOrEqualTo(0), which);
            var padded = new byte[size];
            System.Buffer.BlockCopy(ints[at], 0, padded, size - ints[at].Length, ints[at].Length);
            ints[at] = padded;
            byte[] rsaPublic = Der.Concat(Der.Tlv(Der.Integer, ints[1]), Der.Tlv(Der.Integer, ints[2]));
            var all = new List<byte[]>();
            foreach (byte[] v in ints)
                all.Add(Der.Tlv(Der.Integer, v));
            byte[] rsaPrivate = Der.Tlv(Der.Sequence, Der.Concat(all.ToArray()));
            switch (label)
            {
                case "RSA PUBLIC KEY":
                    return Pem.Write(label, Der.Tlv(Der.Sequence, rsaPublic));
                case "PUBLIC KEY":
                    return Pem.Write(label, Der.Tlv(Der.Sequence, Der.Concat(RsaAlg,
                        Der.Tlv(Der.BitString, Der.Concat(new byte[] { 0 }, Der.Tlv(Der.Sequence, rsaPublic))))));
                case "RSA PRIVATE KEY":
                    return Pem.Write(label, rsaPrivate);
                case "PRIVATE KEY":
                    return Pem.Write(label, Der.Tlv(Der.Sequence, Der.Concat(CryptoGoldens.Hex("020100"), RsaAlg,
                        Der.Tlv(Der.OctetString, rsaPrivate))));
                default:
                    Assert.Fail("unknown block " + label);
                    return null;
            }
        }

        /// <summary>The contents of the INTEGERs of an RSAPrivateKey, as its DER has them.</summary>
        static List<byte[]> IntegerContents(byte[] der)
        {
            int p = 0;
            Assert.That(Der.GetTag(der, ref p, der.Length, Der.Sequence, out int len), Is.EqualTo(KeyError.None));
            var ints = new List<byte[]>();
            while (p < der.Length)
            {
                Assert.That(Der.GetTag(der, ref p, der.Length, Der.Integer, out len), Is.EqualTo(KeyError.None));
                var v = new byte[len];
                System.Buffer.BlockCopy(der, p, v, 0, len);
                ints.Add(v);
                p += len;
            }
            return ints;
        }

        [Test]
        public void WrittenTextsHaveGodotsShape()
        {
            // mbedtls_pem_write_buffer: the header line, base64 in lines of 64 (the last one shorter), LF only,
            // a LF after the footer too
            string pk = KeyCodec.PublicPem(LoadPublic(Key(1, "public")));
            string[] lines = pk.Split('\n');
            Assert.That(lines[0], Is.EqualTo("-----BEGIN PUBLIC KEY-----"));
            Assert.That(lines[lines.Length - 2], Is.EqualTo("-----END PUBLIC KEY-----"));
            Assert.That(lines[lines.Length - 1], Is.EqualTo(""), "a line end after the footer");
            for (int i = 1; i < lines.Length - 3; i++)
                Assert.That(lines[i].Length, Is.EqualTo(64), "line " + CryptoGoldens.Number(i));
            Assert.That(lines[lines.Length - 3].Length, Is.InRange(1, 64));
            Assert.That(pk.IndexOf('\r'), Is.EqualTo(-1));
            Assert.That(pk.Length, Is.EqualTo(451), "cloud.gd PK_LEN");
            string priv = KeyCodec.PrivatePem(LoadPrivate(Key(1, "private")));
            Assert.That(priv.StartsWith("-----BEGIN RSA PRIVATE KEY-----\nMII", System.StringComparison.Ordinal), Is.True);
            Assert.That(priv.EndsWith("\n-----END RSA PRIVATE KEY-----\n", System.StringComparison.Ordinal), Is.True);
        }

        [Test]
        public void Base64IsReadAsMbedtlsReadsIt()
        {
            Assert.That(Decode("TWFu"), Is.EqualTo("4d616e"));
            Assert.That(Decode("TWE="), Is.EqualTo("4d61"));
            Assert.That(Decode("TQ=="), Is.EqualTo("4d"));
            Assert.That(Decode("TR=="), Is.EqualTo("4d"), "the last digit's unused bits are not checked");
            Assert.That(Decode("TW\nFu\r\n"), Is.EqualTo("4d616e"), "LF and CRLF line ends");
            Assert.That(Decode("TWFu  \n  "), Is.EqualTo("4d616e"), "spaces before a line end and at the very end");
            Assert.That(Decode(""), Is.EqualTo(""));
            Assert.That(Decode("TW Fu"), Is.Null, "a space inside a line");
            Assert.That(Decode("TWFu\n TWFu"), Is.Null, "a space at a line's start");
            Assert.That(Decode("TW\rFu"), Is.Null, "a CR without its LF");
            Assert.That(Decode("TWF"), Is.Null, "not a multiple of 4");
            Assert.That(Decode("TQ==TWFu"), Is.Null, "'=' before the end");
            Assert.That(Decode("T==="), Is.Null, "three '='");
            Assert.That(Decode("TW-u"), Is.Null, "the URL-safe alphabet");
            Assert.That(Decode("TW\tu"), Is.Null, "a tab");
        }

        static string Decode(string b64)
        {
            byte[] src = Encoding.UTF8.GetBytes(b64);
            byte[] bytes = Pem.Base64Decode(src, 0, src.Length);
            return bytes == null ? null : CryptoGoldens.HexOf(bytes);
        }

        [Test]
        public void TheTextGoesToTheLoaderAsGodotsUtf8AndAZeroByte()
        {
            // (CryptoKeyMbedTLS::load_from_string: p_string_key.utf8(), its size counting the 0 at its end)
            Assert.That(KeyCodec.TextBuffer(""), Is.Empty);
            Assert.That(KeyCodec.TextBuffer("a"), Is.EqualTo(new byte[] { 0x61, 0 }));
            Assert.That(KeyCodec.TextBuffer("é\U0001F43A"), Is.EqualTo(new byte[] { 0xc3, 0xa9, 0xf0, 0x9f, 0x90, 0xba, 0 }));
            Assert.That(KeyCodec.TextBuffer(new string('\ud800', 1)), Is.EqualTo(new byte[] { 0xef, 0xbf, 0xbd, 0 }), "a lone surrogate is U+FFFD");
            Assert.That(KeyCodec.FileBuffer(new byte[] { 1, 2 }), Is.EqualTo(new byte[] { 1, 2, 0 }));
            Assert.That(KeyCodec.ParsePrivate(KeyCodec.TextBuffer(""), out KeyError why), Is.Null);
            Assert.That(why, Is.EqualTo(KeyError.Empty));
        }

        static void Check(List<string> failures, GoldenCase c, string field, string got, string want = null)
        {
            want = want ?? c.Get(field);
            if (want == null)
                failures.Add(c + ": no field " + field);
            else if (want != got)
                failures.Add(c + ": " + field + " " + got + ", Godot " + want);
        }

        static void CheckText(List<string> failures, GoldenCase c, string field, string got, string input)
        {
            string want = CryptoGoldens.Expected(c, field, input);
            if (want == null)
                failures.Add(c + ": no field " + field);
            else if (want != got)
                failures.Add(c + ": " + field + " is " + Show(got) + ", Godot wrote " + Show(want));
        }
    }
}
