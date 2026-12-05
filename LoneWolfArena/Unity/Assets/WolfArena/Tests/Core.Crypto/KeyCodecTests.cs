// Godot's RSA key texts (PEM / DER) in C#: KeyCodec, Pem and Der against what Godot 4.7.2 gave at the pin
// (Goldens/Crypto, made by make_crypto.gd): every golden key text reads and is written back to the same
// characters (a player id is the SHA-256 of the public text), the key file CryptoKey.save wrote reads, and
// every other spelling loads or is refused exactly as Godot's loader does it (the "text", "private_text",
// "key_file" and "der" cases). Signing and RSA itself are STEP 1c's (their cases are read there).
using System.Collections.Generic;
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
            Assert.That(KeyCodec.TextBuffer("\ud800"), Is.EqualTo(new byte[] { 0xef, 0xbf, 0xbd, 0 }), "a lone surrogate is U+FFFD");
            Assert.That(KeyCodec.FileBuffer(new byte[] { 1, 2 }), Is.EqualTo(new byte[] { 1, 2, 0 }));
            Assert.That(KeyCodec.ParsePrivate(KeyCodec.TextBuffer(""), out KeyError why), Is.Null);
            Assert.That(why, Is.EqualTo(KeyError.Empty));
        }

        static void Check(List<string> failures, GoldenCase c, string field, string got)
        {
            string want = c.Get(field);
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
