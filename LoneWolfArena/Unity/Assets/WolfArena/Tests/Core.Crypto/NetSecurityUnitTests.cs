// tests/net_security_unit.gd's crypto cases (STEP 1d), at the crypto level: what its checks of key texts, player
// ids, signatures and sealed packets stand on, with Godot's own keys and packets (Goldens/Crypto, made by
// make_crypto.gd at the pin 19eeff1). The Cloud half of those cases (key_text_ok and verify_signed themselves, the
// lobby's list, the friend search by ID, _seal / _unseal and the counters) comes with Cloud.Identity (STEP 2b),
// Cloud.RoomCrypto (STEP 3b) and the social lane's ports of the same file.
using System;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;

namespace WolfArena.Core.Crypto.Tests
{
    [Category("Golden")]
    public class NetSecurityUnitTests
    {
        const string Head = "-----BEGIN PUBLIC KEY-----\n";
        const string Foot = "-----END PUBLIC KEY-----\n";

        static string Key(int n, string part) => CryptoGoldens.KeyText("key" + CryptoGoldens.Number(n) + "_" + part);

        static byte[] Sha256(byte[] data)
        {
            var ctx = new HashingContext();
            Assert.That(ctx.Start(HashType.Sha256), Is.EqualTo(HashingContext.OK));
            if (data.Length > 0)
                Assert.That(ctx.Update(data), Is.EqualTo(HashingContext.OK));
            return ctx.Finish();
        }

        /// <summary>cloud.gd _use_key: a player id is the first 32 hex digits of the SHA-256 of a public key's text.</summary>
        static string IdOf(string text) => CryptoGoldens.HexOf(Sha256(Encoding.UTF8.GetBytes(text))).Substring(0, 32);

        /// <summary>cloud.gd _sign: base64 of sign(HASH_SHA256, text.sha256_buffer(), key).</summary>
        static string SignText(CryptoKey key, string text) =>
            Convert.ToBase64String(GCrypto.Sign(HashType.Sha256, Sha256(Encoding.UTF8.GetBytes(text)), key));

        /// <summary>What cloud.gd verify_signed does after its text checks: the text loaded as a public key, the
        /// signature checked against the SHA-256 of `text`.</summary>
        static bool Verifies(CryptoKey pub, string text, string sig) =>
            GCrypto.Verify(HashType.Sha256, Sha256(Encoding.UTF8.GetBytes(text)), Convert.FromBase64String(sig), pub);

        /// <summary>Godot's String.to_lower on an ASCII text.</summary>
        static string AsciiLower(string text)
        {
            var lower = new StringBuilder(text.Length);
            foreach (char ch in text)
                lower.Append(ch >= 'A' && ch <= 'Z' ? (char)(ch + 32) : ch);
            return lower.ToString();
        }

        static string Repeat(string text, int times)
        {
            var all = new StringBuilder(text.Length * times);
            for (int i = 0; i < times; i++)
                all.Append(text);
            return all.ToString();
        }

        /// <summary>The "text" golden whose text is `text`: what Godot's loader did with it.</summary>
        static GoldenCase TextCase(string text)
        {
            string hex = CryptoGoldens.HexOf(Encoding.UTF8.GetBytes(text));
            foreach (GoldenCase c in CryptoGoldens.Cases("text"))
            {
                if (c.Get("text_hex") == hex)
                    return c;
            }
            Assert.Fail("no \"text\" golden has this text: " + text.Replace("\n", "\\n"));
            return null;
        }

        [Test]
        public void KeyTexts()
        {
            // net_security_unit.gd _key_texts: one key, one id. A player id is the hash of the key's TEXT, and
            // Godot's loader takes the same key in many spellings, each with its own hash: the crypto alone cannot
            // tell them apart (each verifies the key's signatures), which is why cloud.gd takes only the one
            // spelling the engine writes (key_text_ok, STEP 2b).
            string pk = Key(1, "public");
            var real = new CryptoKey();
            Assert.That(real.LoadFromString(Key(1, "private")), Is.EqualTo(CryptoKey.OK));
            Assert.That(real.SaveToString(true), Is.EqualTo(pk), "_use_key: the public text is the one the key writes");
            string id = IdOf(pk);
            Assert.That(id, Is.EqualTo(CryptoGoldens.Cases("key")[0].Get("id")), "key 1's player id");
            const string text = "anything";
            string sig = SignText(real, text);

            // "a key's text as the game writes it is taken"
            var pub = new CryptoKey();
            Assert.That(pub.LoadFromString(pk, true), Is.EqualTo(CryptoKey.OK));
            Assert.That(Verifies(pub, text, sig), Is.True, "a key's text as the game writes it is taken");

            // "the same key in any other spelling is nobody's identity": the test's own spellings
            string body = pk.Substring(Head.Length, pk.Length - Head.Length - Foot.Length);
            string oneLine = body.Replace("\n", "");
            var shortLines = new StringBuilder();
            for (int i = 0; i < oneLine.Length; i += 32)
                shortLines.Append(oneLine.Substring(i, Math.Min(32, oneLine.Length - i))).Append('\n');
            var spellings = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["text before the header"] = "note 1\n" + pk,
                ["text after the footer"] = pk + "note 1\n",
                ["blank lines at the end"] = pk + "\n\n",
                ["no last newline"] = pk.Substring(0, pk.Length - 1),
                ["CRLF line ends"] = pk.Replace("\n", "\r\n"),
                ["one long line"] = Head + oneLine + "\n" + Foot,
                ["lines of 32"] = Head + shortLines + Foot,
                ["spaces at line ends"] = pk.Replace("\n", " \n"),
                ["another exponent's end"] = pk.Replace("IDAQAB\n", "IDAQAD\n"),
            };
            var failures = new List<string>();
            int sameKey = 0;
            foreach (KeyValuePair<string, string> spelling in spellings)
            {
                string how = spelling.Key, other = spelling.Value;
                Assert.That(other, Is.Not.EqualTo(pk), how);
                GoldenCase godot = TextCase(other);
                var key = new CryptoKey();
                int err = key.LoadFromString(other, true);
                if (CryptoGoldens.Number(err) != godot.Get("load_public_err"))
                    failures.Add(how + ": load " + CryptoGoldens.Number(err) + ", Godot " + godot.Get("load_public_err"));
                if (IdOf(other) == id)
                    failures.Add(how + ": the same id as the game's own text");
                if (err != CryptoKey.OK)
                    continue;
                string written = key.SaveToString(true);
                if (written != CryptoGoldens.Expected(godot, "saves_public", other))
                    failures.Add(how + ": the key writes another text than Godot's");
                // (the same key, whatever the spelling: its written text and its signatures are the real key's)
                bool same = written == pk;
                if (same)
                    sameKey++;
                if (Verifies(key, text, sig) != same)
                    failures.Add(how + ": verify " + (same ? "refuses the same key's signature" : "takes another key's"));
            }
            CryptoGoldens.AssertNone(failures, spellings.Count);
            Assert.That(sameKey, Is.GreaterThanOrEqualTo(6), "the loader takes the same key in most spellings");

            // "nor is a text that only has a key's length"
            foreach (string notAKey in new[] { Repeat("x", 451), "", AsciiLower(pk) })
                Assert.That(new CryptoKey().LoadFromString(notAKey, true), Is.EqualTo(CryptoKey.FAILED),
                    "a text that only has a key's length: " + notAKey.Substring(0, Math.Min(20, notAKey.Length)));

            // "a made-up text in a key's form passes the cheap test and no signature check" (_fake("nobody"): a
            // key's fixed start and end around made-up bytes: it loads, and is nobody's key)
            GoldenCase fake = CryptoGoldens.Cases("text").Find(c => c.Name.StartsWith("a made-up text", StringComparison.Ordinal));
            Assert.That(fake, Is.Not.Null, "the _fake golden");
            string madeUp = CryptoGoldens.TextOf(fake, "text_hex");
            var nobody = new CryptoKey();
            Assert.That(nobody.LoadFromString(madeUp, true), Is.EqualTo(CryptoKey.OK), "the made-up text loads as a key");
            Assert.That(nobody.SaveToString(true), Is.EqualTo(madeUp), "in the engine's own spelling");
            Assert.That(Verifies(nobody, text, sig), Is.False, "a made-up key checks no signature");
        }

        [Test]
        public void SealedPacketLayout()
        {
            // cloud.gd _seal / _unseal, the layout of every room and group packet (net_security_unit.gd's group and
            // team cases send them: _group_leader, _group_members, _group_voice, _pong_per_sender, _team_*):
            // 0x01 | IV (16) | AES-256-CBC of the JSON padded to whole blocks (1 to 16 bytes, each the pad's size) |
            // HMAC-SHA256 with the room's mac key of everything before it. Godot's packets open here step by step as
            // _unseal opens them; from the same IV the C# makes Godot's packet byte for byte; any bit changed, or
            // another room's mac key, fails the HMAC before anything is decrypted.
            var failures = new List<string>();
            List<GoldenCase> all = CryptoGoldens.Cases("seal");
            Assert.That(all.Count, Is.GreaterThanOrEqualTo(6));
            var pads = new HashSet<int>();
            foreach (GoldenCase c in all)
            {
                byte[] aes = CryptoGoldens.Hex(c.Get("aes_hex"));
                byte[] mac = CryptoGoldens.Hex(c.Get("mac_hex"));
                byte[] plain = CryptoGoldens.Hex(c.Get("plain_hex"));
                byte[] packet = CryptoGoldens.Hex(c.Get("packet_hex"));
                int pad = 16 - plain.Length % 16;
                pads.Add(pad);
                // (JSON.stringify sorts the keys: the sender "f" and the counter "n" _seal put in are among them)
                string json = Encoding.UTF8.GetString(plain);
                string n = "\"n\":" + c.Get("n");
                if (!json.Contains("\"f\":\"" + c.Get("from") + "\"") || !(json.Contains(n + ",") || json.EndsWith(n + "}", StringComparison.Ordinal)))
                    failures.Add(c + ": the JSON does not name its sender and counter");
                if (packet.Length != 1 + 16 + plain.Length + pad + 32 || packet[0] != 1)
                {
                    failures.Add(c + ": " + CryptoGoldens.Number(packet.Length) + " bytes, not 0x01 | IV | CBC | HMAC");
                    continue;
                }
                byte[] iv = Part(packet, 1, 16);
                byte[] body = Part(packet, 0, packet.Length - 32);
                byte[] tag = Part(packet, packet.Length - 32, 32);

                // _unseal: the HMAC first (in constant time), then AES-256-CBC from the IV after the version byte
                if (!GCrypto.ConstantTimeCompare(GCrypto.HmacDigest(HashType.Sha256, mac, body), tag))
                    failures.Add(c + ": its HMAC does not check");
                var ctx = new AesContext();
                Assert.That(ctx.Start(AesContext.Mode.CbcDecrypt, aes, iv), Is.EqualTo(AesContext.OK));
                byte[] opened = ctx.Update(Part(packet, 17, packet.Length - 17 - 32));
                ctx.Finish();
                byte[] padded = Padded(plain);
                if (CryptoGoldens.HexOf(opened) != CryptoGoldens.HexOf(padded))
                    failures.Add(c + ": it opens to something else");

                // _seal from the same IV: Godot's packet byte for byte
                Assert.That(ctx.Start(AesContext.Mode.CbcEncrypt, aes, iv), Is.EqualTo(AesContext.OK));
                var made = new List<byte> { 1 };
                made.AddRange(iv);
                made.AddRange(ctx.Update(padded));
                ctx.Finish();
                made.AddRange(GCrypto.HmacDigest(HashType.Sha256, mac, made.ToArray()));
                if (CryptoGoldens.HexOf(made.ToArray()) != c.Get("packet_hex"))
                    failures.Add(c + ": sealed again from its IV, not Godot's packet");

                // a bit changed anywhere (the version byte, the IV, the ciphertext, the HMAC), another room's mac key:
                // the HMAC does not check (_unseal drops it: "not from a phone that holds this room's keys")
                foreach (int at in new[] { 0, 1, 16, 17, packet.Length - 33, packet.Length - 32, packet.Length - 1 })
                {
                    byte[] changed = (byte[])packet.Clone();
                    changed[at] ^= 0x01;
                    if (GCrypto.ConstantTimeCompare(GCrypto.HmacDigest(HashType.Sha256, mac, Part(changed, 0, changed.Length - 32)),
                            Part(changed, changed.Length - 32, 32)))
                        failures.Add(c + ": a bit changed at byte " + CryptoGoldens.Number(at) + " still checks");
                }
                byte[] otherMac = (byte[])mac.Clone();
                otherMac[0] ^= 0x80;
                if (GCrypto.ConstantTimeCompare(GCrypto.HmacDigest(HashType.Sha256, otherMac, body), tag))
                    failures.Add(c + ": another mac key checks it");
            }
            CryptoGoldens.AssertNone(failures, all.Count);
            Assert.That(pads, Has.Member(16).And.Member(1), "a whole block of padding and one byte of it");
        }

        static byte[] Part(byte[] bytes, int at, int size)
        {
            var part = new byte[size];
            Buffer.BlockCopy(bytes, at, part, 0, size);
            return part;
        }

        /// <summary>cloud.gd _seal's padding: 16 - size % 16 bytes (1 to 16), each of that value.</summary>
        static byte[] Padded(byte[] plain)
        {
            int pad = 16 - plain.Length % 16;
            var padded = new byte[plain.Length + pad];
            Buffer.BlockCopy(plain, 0, padded, 0, plain.Length);
            for (int i = plain.Length; i < padded.Length; i++)
                padded[i] = (byte)pad;
            return padded;
        }
    }
}
